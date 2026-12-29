using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Runtime.InteropServices;

namespace TouchpadMonitor {
    internal interface IMouseOutput {
        bool Busy { get; }
        bool Down();
        bool Move(int x, int y);
        bool Reanchor();
        bool Up();
        string Error { get; }
    }

    internal sealed class WindowsMouse : IMouseOutput {
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput {
            public int Dx, Dy;
            public uint MouseData, Flags, Time;
            public UIntPtr ExtraInfo;
        }
        // With MOUSEINPUT (largest INPUT union member), native size is 40 on x64 and 28 on x86.
        [StructLayout(LayoutKind.Sequential)]
        private struct Input { public uint Type; public MouseInput Mouse; }
        [DllImport("user32.dll",SetLastError=true)]
        private static extern uint SendInput(uint count, Input[] input, int size);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [StructLayout(LayoutKind.Sequential)] private struct Point { public int X,Y; }
        [DllImport("user32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll",SetLastError=true)]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        internal bool PixelMode=true, NoCoalesce=true;
        private int left,top,width,height,targetX,targetY;
        private bool anchored;
        private readonly Input[] sendBuffer=new Input[1];
        private static readonly int InputSize=Marshal.SizeOf(typeof(Input));
        private IntPtr EnterDpi() {
            try {
                IntPtr old=SetThreadDpiAwarenessContext(new IntPtr(-4)); // per-monitor v2 (Windows 10 1703+)
                return old!=IntPtr.Zero?old:SetThreadDpiAwarenessContext(new IntPtr(-3));
            } catch(EntryPointNotFoundException) { return IntPtr.Zero; }
        }
        private void LeaveDpi(IntPtr old) { if(old!=IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
        public bool Reanchor() {
            anchored=false;
            if(!PixelMode) return true;
            IntPtr old=EnterDpi();
            if(old==IntPtr.Zero) { error="Pixel mode needs per-monitor DPI support. Try Legacy mode."; return false; }
            try {
                Point p;
                left=GetSystemMetrics(76); top=GetSystemMetrics(77);
                width=GetSystemMetrics(78); height=GetSystemMetrics(79);
                if(width<2 || height<2 || !GetCursorPos(out p)) { error="Cannot read cursor or desktop bounds."; return false; }
                targetX=Math.Max(left,Math.Min(left+width-1,p.X));
                targetY=Math.Max(top,Math.Min(top+height-1,p.Y)); anchored=true; return true;
            } finally { LeaveDpi(old); }
        }
        // Map the centre of a physical pixel to 16-bit absolute virtual-desktop space.
        internal static int NormalizePixel(int position,int origin,int size) {
            if(size<=0) return 0;
            double pixel=Math.Max(0,Math.Min(size-1,(long)position-origin));
            return (int)Math.Min(65535,Math.Floor((pixel+0.5)*65536.0/size));
        }
        private bool swapped;
        private string error="";
        public string Error { get { return error; } }
        public bool Busy { get { return (GetAsyncKeyState(1)&0x8000)!=0 || (GetAsyncKeyState(2)&0x8000)!=0; } }
        private bool Emit(uint flags,int x,int y) {
            int size=InputSize;
            if(size!=(IntPtr.Size==8?40:28)) { error="Invalid INPUT struct size"; return false; }
            sendBuffer[0]=new Input{Type=0,Mouse=new MouseInput{Dx=x,Dy=y,Flags=flags,ExtraInfo=new UIntPtr(0x54464432u)}};
            if(SendInput(1,sendBuffer,size)==1) { error=""; return true; }
            error="SendInput failed (Windows error "+Marshal.GetLastWin32Error()+"). Check target app permissions.";
            return false;
        }
        internal string CursorSnapshot() {
            IntPtr old=IntPtr.Zero;
            try {
                old=EnterDpi();
                if(old==IntPtr.Zero) return "NA";
                Point p;
                if(!GetCursorPos(out p)) return "NA";
                return p.X+","+p.Y+(PixelMode&&anchored?" target="+targetX+","+targetY:" target=NA");
            } catch { return "NA"; }
            finally { if(old!=IntPtr.Zero) LeaveDpi(old); }
        }
        public bool Down() {
            if(!Reanchor()) return false;
            swapped=GetSystemMetrics(23)!=0; return Emit(swapped?8u:2u,0,0);
        }
        public bool Move(int x,int y) {
            if(x==0 && y==0) return true;
            uint flag=1u|(NoCoalesce?0x2000u:0u);
            if(!PixelMode) return Emit(flag,x,y);
            if(!anchored && !Reanchor()) return false;
            // WM_DISPLAYCHANGE disables the controller; the next drag re-reads physical bounds.
            targetX=(int)Math.Max(left,Math.Min((long)left+width-1,(long)targetX+x));
            targetY=(int)Math.Max(top,Math.Min((long)top+height-1,(long)targetY+y));
            return Emit(flag|0x8000u|0x4000u,NormalizePixel(targetX,left,width),NormalizePixel(targetY,top,height));
        }
        public bool Up() { anchored=false; return Emit(swapped?16u:4u,0,0); }
    }

    internal enum MotionMode { Balanced, Direct, Smooth, Legacy }
    internal sealed class MotionFilter {
        private double pendingX,pendingY;
        internal void Reset() { pendingX=pendingY=0; }
        internal void Step(double dx,double dy,double dt,MotionMode mode,out int x,out int y) {
            pendingX+=dx; pendingY+=dy;
            if(mode==MotionMode.Legacy || mode==MotionMode.Direct) {
                x=(int)Math.Truncate(pendingX); y=(int)Math.Truncate(pendingY);
            } else {
                // Low-pass the accumulated displacement rather than dropping samples.
                // Higher speed reduces smoothing; cap pending lag in screen pixels.
                double tau=mode==MotionMode.Smooth?13.0:6.0;
                dt=Math.Max(1.0,Math.Min(30.0,dt));
                double speed=Math.Sqrt(dx*dx+dy*dy)/dt;
                double alpha=1-Math.Exp(-dt/(tau/(1+0.8*speed)));
                double cap=mode==MotionMode.Smooth?7.0:3.0;
                double length=Math.Sqrt(pendingX*pendingX+pendingY*pendingY);
                if(length>cap) alpha=Math.Max(alpha,1-cap/length);
                if(dx==0 && dy==0) alpha=1; // no multi-frame tail at rest
                x=(int)Math.Round(pendingX*alpha,MidpointRounding.ToEven);
                y=(int)Math.Round(pendingY*alpha,MidpointRounding.ToEven);
                // Rounding of tiny pending residuals must not create oscillation.
                if(dx==0 && dy==0 && Math.Abs(pendingX)<0.5) x=0;
                if(dx==0 && dy==0 && Math.Abs(pendingY)<0.5) y=0;
            }
            pendingX-=x; pendingY-=y;
        }
    }

    // Avoid replaying the activation threshold as a single large mouse move.
    // A short ramp deliberately consumes some initial distance, never queues a catch-up burst.
    internal sealed class StartRamp {
        internal const double DurationMs=28.0, FirstMaxPixels=4.0;
        private double elapsed=DurationMs;
        internal void Reset() { elapsed=DurationMs; }
        internal void Begin(ref double x,ref double y,double thresholdPixels) {
            double len=Math.Sqrt(x*x+y*y);
            double distance=Math.Max(0,len-thresholdPixels);
            double keep=len>0?Math.Min(distance,FirstMaxPixels)/len:0;
            x*=keep; y*=keep; elapsed=0;
        }
        internal void Apply(ref double x,ref double y,double dt) {
            if(elapsed>=DurationMs) return;
            // Stopping early cancels the ramp; no movement is generated on its own.
            if(x==0 && y==0) { Reset(); return; }
            elapsed=Math.Min(DurationMs,elapsed+Math.Max(1,Math.Min(30,dt)));
            double multiplier=0.45+0.55*elapsed/DurationMs;
            x*=multiplier; y*=multiplier;
        }
    }

    internal enum DragState { Disabled, Idle, Ready, Dragging, ReleasePending, WaitForLift }

    // Opt-in, bounded recording around a successful mouse DOWN or drag RESUME.
    // No file writes or UI updates in the input loop.
    internal sealed class OnsetTrace {
        internal const int PreMs=200,PostMs=250,MaxPre=128,MaxRows=256,MaxGestures=12;
        internal sealed class Row {
            internal long Time;
            internal bool Start, Resume, ResumeMotion;
            internal string Before,After,Contacts,CursorBefore,CursorAfter,Motion="NA";
            internal uint? Scan;
            internal double Dt,Scale;
            internal string Format(long origin) {
                return String.Format(CultureInfo.InvariantCulture,
                    "t={0,5}ms scan={1} dt={2:F2} scale={3:F5} {4}->{5} {6} {7} cursor_before={8} cursor_after={9}{10}",
                    Time-origin,Scan.HasValue?Scan.Value.ToString(CultureInfo.InvariantCulture):"NA",Dt,Scale,Before,After,Contacts,Motion,CursorBefore,CursorAfter,Start?" DOWN":Resume?" RESUME":ResumeMotion?" RESUME_MOTION":"");
            }
        }
        private sealed class Capture {
            internal long Origin, End;
            internal string Event;
            internal readonly List<Row> Rows=new List<Row>();
        }
        private readonly Queue<Row> pre=new Queue<Row>();
        private readonly Queue<Capture> captures=new Queue<Capture>();
        private Capture active;
        internal bool Enabled;
        internal int Count { get { return captures.Count; } }
        internal void Reset() { pre.Clear(); captures.Clear(); active=null; }
        internal bool ShouldSample(long now,DragState state) {
            if(!Enabled) return false;
            if(active!=null && now>active.End) active=null;
            // Keep a short rolling pre-history, including the last moving frames before lift.
            // This extra sampling is strictly opt-in; normal input processing is unchanged.
            return state!=DragState.Disabled;
        }
        internal void Record(Row row) {
            if(!Enabled) return;
            while(pre.Count>0&&(row.Time-pre.Peek().Time>PreMs||pre.Count>=MaxPre)) pre.Dequeue();
            // If fingers settle for >250ms, retain a second capture centered on actual motion.
            if(row.Start||row.Resume||(row.ResumeMotion&&(active==null||row.Time>active.End||active.Rows.Count>=MaxRows))) {
                active=new Capture{Origin=row.Time,End=row.Time+PostMs,Event=row.Start?"DOWN":row.Resume?"RESUME":"RESUME_MOTION"};
                active.Rows.AddRange(pre);
                captures.Enqueue(active);
                while(captures.Count>MaxGestures) captures.Dequeue();
                pre.Clear();
            }
            if(active!=null && row.ResumeMotion) active.End=Math.Max(active.End,row.Time+PostMs);
            if(active!=null&&row.Time<=active.End&&active.Rows.Count<MaxRows) active.Rows.Add(row);
            pre.Enqueue(row);
        }
        internal IEnumerable<string> Lines() {
            int i=0;
            foreach(var capture in captures) {
                yield return "Gesture "+(++i)+" | frames="+capture.Rows.Count+" | event="+capture.Event;
                foreach(var row in capture.Rows) yield return row.Format(capture.Origin);
            }
        }
    }

    // Experimental narrowly scoped workaround for the 04F3:31C0 v2 trace.
    // Full burst rule is retained; mixed bursts also allow one or two quantized contacts
    // when the remaining contact(s) corroborate the corrected velocity.
    // Work on deltas, not absolute coordinates; never replay the removed displacement.
    internal sealed class XAxisCorrection {
        internal const int OnsetMs=250;
        internal int CorrectedFrames { get; private set; }
        internal int Bursts { get; private set; }
        internal int MixedFrames { get; private set; }
        internal int MixedContacts { get; private set; }
        // Bits correspond to x1/x2/x3 in the current frame, not persistent contact IDs.
        internal int LastMask { get; private set; }
        internal bool LastMixed { get; private set; }
        private double previousVelocity;
        private int streak,burstFrames;
        private bool blocked;
        internal void ResetState() { previousVelocity=0; streak=burstFrames=0; blocked=false; LastMask=0; LastMixed=false; }
        internal void ResetSession() { ResetState(); CorrectedFrames=Bursts=MixedFrames=MixedContacts=0; }
        private static bool Quantized(double value,int direction) {
            return direction*value>=48 && value==Math.Truncate(value) && value%8==0;
        }
        // Mixed x8: look for a unique subset of quantized deltas that, divided by 8,
        // agrees with the unscaled peers and recent velocity. No arrays/allocations.
        // Do not initiate a mixed correction with an edge-clipped or stationary peer.
        private static int MixedMask(double x1,double x2,double x3,int direction,double dt,double previousVelocity) {
            int q=(Quantized(x1,direction)?1:0)|(Quantized(x2,direction)?2:0)|(Quantized(x3,direction)?4:0);
            if(q==0) return 0;
            int found=0;
            for(int mask=1;mask<7;mask++) {
                if((mask&q)!=mask) continue;
                double a=direction*x1/((mask&1)!=0?8.0:1.0);
                double b=direction*x2/((mask&2)!=0?8.0:1.0);
                double c=direction*x3/((mask&4)!=0?8.0:1.0);
                double lo=Math.Min(a,Math.Min(b,c)), hi=Math.Max(a,Math.Max(b,c));
                if(lo<6 || hi>lo*1.75) continue;
                // Unscaled peers must be in the same direction and approximately the
                // same speed as the normalized candidates; also check scan-time velocity.
                double relative=(a+b+c)/(3*dt*Math.Abs(previousVelocity));
                if(relative<0.55 || relative>2.2) continue;
                if(found!=0) return 0; // ambiguous classification: do not guess
                found=mask;
            }
            return found;
        }
        internal double Apply(double rawX,double rawY,double dt,double x1,double x2,double x3,bool validTiming,bool edge1=false,bool edge2=false,bool edge3=false) {
            LastMask=0; LastMixed=false;
            if(!validTiming || dt<4 || dt>12) { ResetState(); return rawX; }
            int direction=Math.Sign(rawX);
            double velocity=rawX/dt;
            double ratio=previousVelocity==0?0:velocity/previousVelocity;
            bool signature=direction!=0 && Math.Abs(rawX)>=64 && Math.Abs(rawX)<=550 &&
                Math.Abs(rawX)>=6*Math.Abs(rawY);
            bool q1=Quantized(x1,direction), q2=Quantized(x2,direction), q3=Quantized(x3,direction);
            bool strict=q1&&q2&&q3;
            // Only an already confirmed burst can tolerate a clipped contact.
            bool clipped=(q1||q2||q3) &&
                (q1||(edge1&&direction*x1>=0)) &&
                (q2||(edge2&&direction*x2>=0)) &&
                (q3||(edge3&&direction*x3>=0));
            bool newBurst=burstFrames==0 && streak>=2 && Math.Abs(previousVelocity)>=0.75 && ratio>=5.5 && ratio<=14;
            bool continuing=burstFrames>0 && burstFrames<12 && ratio>=3 && ratio<=18;
            double result=rawX;
            int mixed=0;
            // Evaluate mixed before full: a legitimate unscaled peer may itself be an
            // integer multiple of eight. Keep the full rule's timing, direction and
            // burst safety limits, but do not require a fivefold *mean* jump.
            if(!blocked && !edge1 && !edge2 && !edge3 && direction!=0 &&
                Math.Abs(rawX)>=24 && Math.Abs(rawX)<=550 && Math.Abs(rawX)>=6*Math.Abs(rawY) &&
                Math.Sign(previousVelocity)==direction && Math.Abs(previousVelocity)>=0.75 &&
                ((burstFrames==0 && streak>=2)||(burstFrames>0 && burstFrames<12))) {
                mixed=MixedMask(x1,x2,x3,direction,dt,previousVelocity);
            }
            if(mixed!=0) {
                if(burstFrames==0) Bursts++;
                burstFrames++;
                result=(x1/((mixed&1)!=0?8.0:1.0)+x2/((mixed&2)!=0?8.0:1.0)+x3/((mixed&4)!=0?8.0:1.0))/3.0;
                LastMask=mixed; LastMixed=true; MixedFrames++;
                MixedContacts+=((mixed&1)!=0?1:0)+((mixed&2)!=0?1:0)+((mixed&4)!=0?1:0);
                CorrectedFrames++;
            } else if(!blocked && signature && ((newBurst&&strict)||(continuing&&(strict||clipped)))) {
                if(burstFrames==0) Bursts++;
                burstFrames++;
                result=rawX/8.0;
                LastMask=7;
                CorrectedFrames++;
            } else {
                if(burstFrames>=12) blocked=true;
                burstFrames=0;
            }
            double correctedVelocity=result/dt;
            if(direction!=0 && Math.Sign(previousVelocity)==direction) streak=Math.Min(3,streak+1);
            else streak=direction==0?0:1;
            previousVelocity=correctedVelocity;
            return result;
        }
    }

    // The state machine is independent of Windows APIs; synthetic tests use a fake mouse.
    internal sealed class DragController {
        private readonly IMouseOutput mouse;
        private readonly Action<string> log;
        private readonly Dictionary<uint,PointD> previous=new Dictionary<uint,PointD>(3);
        private readonly Dictionary<uint,PointD> current=new Dictionary<uint,PointD>(3);
        private readonly List<Contact> active=new List<Contact>(3);
        // All frame processing is synchronous on the UI thread. Do not retain borrowed contact buffers.
        internal bool NeedsFastTick { get { return owned || State==DragState.Ready || State==DragState.Dragging || State==DragState.ReleasePending; } }
        private double readyX,readyY;
        private readonly MotionFilter filter=new MotionFilter();
        private readonly StartRamp startRamp=new StartRamp();
        internal bool SoftStart=true;
        // UI enables this only on the matching device and modern motion modes.
        internal bool XCorrectionEnabled;
        internal readonly XAxisCorrection XCorrection=new XAxisCorrection();
        private long onsetAt=-1;
        // A resumed drag owns the same button but starts a new motion segment.
        // Start correction timing at the FIRST nonzero displacement, not while fingers settle.
        private bool resumeMotionPending;
        internal int Resumes { get; private set; }
        internal readonly OnsetTrace Trace=new OnsetTrace();
        private OnsetTrace.Row traceRow;
        internal int RecoveredGestures;
        private uint? lastScan;
        private long previousArrival=-1;
        internal MotionMode Mode=MotionMode.Smooth;
        internal long TimingSamples, BurstFrames, LongGaps, ScanSamples;
        internal double ArrivalTotal, ScanTotal, MaxArrival;
        internal double AvgScan { get { return ScanSamples==0?0:ScanTotal/ScanSamples; } }
        internal double AvgArrival { get { return TimingSamples==0?0:ArrivalTotal/TimingSamples; } }
        private double FrameInterval(uint? scan,long now) {
            double dt=7;
            if(previousArrival>=0) {
                double gap=now-previousArrival;
                if(gap<=1000) { TimingSamples++; ArrivalTotal+=gap; MaxArrival=Math.Max(MaxArrival,gap); if(gap<=1) BurstFrames++; if(gap>25) LongGaps++; }
                if(gap>0 && gap<=30) dt=gap;
            }
            if(scan.HasValue && lastScan.HasValue && scan.Value<=65535 && lastScan.Value<=65535) {
                uint ticks=(scan.Value+65536u-lastScan.Value)%65536u;
                double measured=ticks*0.1; // Precision Touchpad Scan Time unit: 100 microseconds
                if(measured>=1 && measured<=30) { dt=measured; ScanSamples++; ScanTotal+=dt; }
            }
            previousArrival=now; lastScan=scan; return dt;
        }
        private long lastFrame,releaseAt,nextRetry;
        private bool owned;
        internal bool Enabled { get; private set; }
        internal bool ButtonOwned { get { return owned; } }
        internal DragState State { get; private set; }
        internal string Note { get; private set; }
        internal double Gain=0.55;
        internal int DelayMs=110;
        internal double Threshold=18;
        internal const int WatchdogMs=800;
        internal int Starts,Ends,Moves,Failures;
        internal DragController(IMouseOutput output,Action<string> logger) {
            mouse=output; log=logger; State=DragState.Disabled; Note="Enable after turning off Windows three-finger gestures.";
        }
        private struct PointD {
            internal double X,Y;
            internal PointD(double x,double y) { X=x;Y=y; }
        }
        private void Change(DragState state,string why) {
            if(State!=state || Note!=why) log(state+": "+why);
            State=state; Note=why;
        }
        private void ClearMotion() {
            previous.Clear(); readyX=readyY=0; filter.Reset(); startRamp.Reset(); XCorrection.ResetState(); onsetAt=-1; resumeMotionPending=false;
        }
        internal bool Enable(long now,bool requireLift=false) {
            if(owned) return false;
            Enabled=true; Trace.Reset(); XCorrection.ResetSession(); lastFrame=now; previousArrival=-1; lastScan=null; TimingSamples=BurstFrames=LongGaps=ScanSamples=0; ArrivalTotal=ScanTotal=MaxArrival=0; ClearMotion(); Change(requireLift?DragState.WaitForLift:DragState.Idle,requireLift?"Auto-resumed; lift all fingers once.":"Ready for three fingers."); return true;
        }
        internal void Disable(string why,long now) {
            Enabled=false; ClearMotion(); Release(now); Change(DragState.Disabled,owned?why+"; release retry pending":why);
        }
        private bool Release(long now) {
            if(!owned) return true;
            if(mouse.Up()) { owned=false; Ends++; log("Mouse UP"); return true; }
            Failures++; nextRetry=now+100; log("Mouse UP failed: "+mouse.Error);
            Enabled=false; return false;
        }
        private void Lock(string why,long now) {
            ClearMotion(); Release(now); Change(Enabled?DragState.WaitForLift:DragState.Disabled,why);
        }
        private void Finish(string why,long now) {
            ClearMotion(); Release(now); Change(Enabled?DragState.Idle:DragState.Disabled,why);
        }
        private void Failed(string operation,long now) {
            Failures++;
            string description=operation+": "+mouse.Error;
            // Never repeat a failed injection while the same fingers are down.
            // Release if we own a button; only rearm after a real all-up frame.
            CancelGesture(description,now);
        }
        internal void CancelGesture(string why,long now) {
            if(!Enabled) return;
            bool alreadyWaiting=State==DragState.WaitForLift;
            Lock(why+"; lift all fingers.",now);
            if(Enabled && !alreadyWaiting) RecoveredGestures++;
        }
        internal void Tick(long now) {
            if(!Enabled) {
                if(owned && now>=nextRetry) {
                    if(Release(now)) Change(DragState.Disabled,"Mouse released; re-enable manually.");
                }
                return;
            }
            if(State==DragState.ReleasePending && now>=releaseAt) { Finish("Released after grace period.",now); return; }
            if((State==DragState.Ready || State==DragState.Dragging) && now-lastFrame>=WatchdogMs) {
                // No reports: release, then require a lifted-finger frame before rearming.
                Lock("No complete frame for 800 ms; lift all fingers.",now);
            }
        }
        // Called only for complete HID frames from the selected touchpad.
        internal void Frame(IList<Contact> contacts,double scale,long now,uint? scan=null) {
            if(!Enabled) return;
            if(!Trace.ShouldSample(now,State)) { FrameCore(contacts,scale,now,scan); return; }
            // A cursor snapshot after SendInput is only an observation, not an acknowledgement.
            // The next frame's before snapshot is useful for detecting queued/native movement.
            try {
                var win=mouse as WindowsMouse;
                traceRow=new OnsetTrace.Row{Time=now,Scale=scale,Scan=scan,Before=State.ToString(),
                    Contacts="n="+contacts.Count(c=>c.Tip==true)+" ["+String.Join(";",contacts.Where(c=>c.Tip==true).Select(c=>c.Id+":"+c.X+","+c.Y).ToArray())+"]",
                    CursorBefore=win==null?"NA":win.CursorSnapshot()};
                try { FrameCore(contacts,scale,now,scan); }
                finally {
                    traceRow.After=State.ToString();
                    traceRow.CursorAfter=win==null?"NA":win.CursorSnapshot();
                    Trace.Record(traceRow);
                }
            } finally { traceRow=null; }
        }
        private void FrameCore(IList<Contact> contacts,double scale,long now,uint? scan) {
            if(!Enabled) return;
            Tick(now);
            if(!Enabled) return;
            long priorScanSamples=ScanSamples,priorArrival=previousArrival;
            double dt=FrameInterval(scan,now);
            bool validCorrectionTiming=ScanSamples>priorScanSamples && priorArrival>=0 && now-priorArrival>=0 && now-priorArrival<=35;
            if(traceRow!=null) traceRow.Dt=dt;
            lastFrame=now;
            // Check all tips before deciding the gesture (even if there are four or more).
            active.Clear();
            int n=0;
            for(int i=0;i<contacts.Count;i++) {
                Contact c=contacts[i];
                if(!c.Tip.HasValue) { Lock("Incomplete contact data.",now); return; }
                if(c.Tip==true) { n++; if(n<=3) active.Add(c); }
            }
            if(State==DragState.WaitForLift) {
                if(n==0) Finish("All fingers lifted.",now);
                return;
            }
            if(n>3) { Lock("Four or more fingers; lift all fingers.",now); return; }
            if(n<3) {
                ClearMotion();
                if(owned) {
                    if(DelayMs==0) Finish("Fingers lifted.",now);
                    else if(State!=DragState.ReleasePending) { releaseAt=now+DelayMs; Change(DragState.ReleasePending,"Waiting for fingers to return."); }
                } else if(State!=DragState.Idle) Finish("Waiting for three fingers.",now);
                return;
            }
            current.Clear();
            for(int i=0;i<3;i++) {
                Contact c=active[i];
                if(current.ContainsKey(c.Id)||!c.X.HasValue||!c.Y.HasValue||c.Confidence==false) {
                    Lock("Invalid coordinates or uncertain contact; lift all fingers.",now); return;
                }
                current.Add(c.Id,new PointD(c.X.Value*scale,c.Y.Value*scale));
            }
            if(State==DragState.ReleasePending && owned) {
                if(!mouse.Reanchor()) { Failed("Cursor reanchor failed",now); return; }
                // Never emit a move or another DOWN on the baseline frame.
                ClearMotion();
                Anchor(current);
                resumeMotionPending=true;
                if(traceRow!=null) {
                    traceRow.Resume=true;
                    traceRow.Motion="baseline reset; remaining_grace_ms="+(releaseAt-now);
                }
                releaseAt=0; Resumes++;
                Change(DragState.Dragging,"Resumed; new baseline; motion onset rearmed."); return;
            }
            if(State==DragState.Idle) {
                XCorrection.ResetState(); onsetAt=-1; Anchor(current); Change(DragState.Ready,"Three fingers; waiting for movement."); return;
            }
            if(previous.Count!=3 || !previous.ContainsKey(active[0].Id) ||
                !previous.ContainsKey(active[1].Id) || !previous.ContainsKey(active[2].Id)) {
                // ID changes are a new baseline, not a drag jump.
                Anchor(current); readyX=readyY=0; filter.Reset(); startRamp.Reset(); XCorrection.ResetState(); return;
            }
            // Preserve the same contact order, deltas and arithmetic as v0.4.5.
            double dx=0,dy=0;
            foreach(var pair in current) {
                PointD old=previous[pair.Key];
                dx+=pair.Value.X-old.X;
                dy+=pair.Value.Y-old.Y;
            }
            dx/=3; dy/=3;
            if(traceRow!=null) traceRow.Motion=String.Format(CultureInfo.InvariantCulture,"raw_scaled={0:F2},{1:F2}",dx,dy);
            if(Math.Abs(dx)>550 || Math.Abs(dy)>550) {
                Anchor(current); readyX=readyY=0; filter.Reset(); startRamp.Reset(); XCorrection.ResetState(); log("Ignored abrupt coordinate jump"); return;
            }
            bool resumingMotion=State==DragState.Dragging && owned && resumeMotionPending && (dx!=0 || dy!=0);
            if(resumingMotion) {
                onsetAt=now;
                resumeMotionPending=false;
                if(traceRow!=null) { traceRow.ResumeMotion=true; traceRow.Motion+=" resume_motion_start"; }
            }
            if(XCorrectionEnabled && Mode!=MotionMode.Legacy && Math.Abs(scale-1.0)<0.000001 &&
                (State==DragState.Ready||(State==DragState.Dragging&&onsetAt>=0&&now-onsetAt<=XAxisCorrection.OnsetMs))) {
                double x1=current[active[0].Id].X-previous[active[0].Id].X;
                double x2=current[active[1].Id].X-previous[active[1].Id].X;
                double x3=current[active[2].Id].X-previous[active[2].Id].X;
                int priorBursts=XCorrection.Bursts;
                double original=dx;
                // Only the matching 04F3:31C0 profile reaches this path (logical X 0..3880).
                double edgeX=dx>0?3880:0;
                dx=XCorrection.Apply(dx,dy,dt,x1,x2,x3,validCorrectionTiming,
                    current[active[0].Id].X==edgeX,current[active[1].Id].X==edgeX,current[active[2].Id].X==edgeX);
                if(XCorrection.Bursts!=priorBursts) log("X-axis correction: x8 burst detected");
                if(traceRow!=null) {
                    traceRow.Motion+=String.Format(CultureInfo.InvariantCulture," corrected={0:F2},{1:F2} xfix={2} x_contacts={3}:{4:F2},{5}:{6:F2},{7}:{8:F2} xfix_mask={9} xfix_kind={10}",
                        dx,dy,dx!=original?"applied":"pass",active[0].Id,x1,active[1].Id,x2,active[2].Id,x3,
                        XCorrection.LastMask,XCorrection.LastMixed?"mixed":XCorrection.LastMask==7?"full_or_edge":"none");
                }
            } else if(traceRow!=null) {
                traceRow.Motion+=String.Format(CultureInfo.InvariantCulture," corrected={0:F2},{1:F2} xfix=off",dx,dy);
            }
            // Retain the raw position as the next baseline, even when displacement was corrected.
            Anchor(current);
            bool starting=false;
            if(State==DragState.Ready) {
                readyX+=dx; readyY+=dy;
                if(traceRow!=null) traceRow.Motion+=String.Format(CultureInfo.InvariantCulture," accumulated={0:F2},{1:F2}",readyX,readyY);
                if(Math.Sqrt(readyX*readyX+readyY*readyY)<Threshold) return;
                if(mouse.Busy) { Lock("Physical mouse button already held; lift all fingers.",now); return; }
                if(!mouse.Down()) { Failed("Mouse DOWN failed",now); return; }
                owned=true; Starts++; onsetAt=now; if(traceRow!=null) traceRow.Start=true; log("Mouse DOWN"); Change(DragState.Dragging,"Dragging");
                dx=readyX; dy=readyY; readyX=readyY=0; starting=true;
            }
            if(State!=DragState.Dragging || !owned) return;
            double pixelX=dx*Gain,pixelY=dy*Gain;
            if(SoftStart && Mode!=MotionMode.Legacy) {
                if(starting) startRamp.Begin(ref pixelX,ref pixelY,Threshold*Gain);
                else if(resumingMotion) startRamp.Begin(ref pixelX,ref pixelY,0);
                else startRamp.Apply(ref pixelX,ref pixelY,dt);
            }
            int ix,iy; filter.Step(pixelX,pixelY,dt,Mode,out ix,out iy);
            if(traceRow!=null) traceRow.Motion+=String.Format(CultureInfo.InvariantCulture," filter_in={0:F2},{1:F2} out={2},{3}",pixelX,pixelY,ix,iy);
            if(ix==0 && iy==0) return;
            if(!mouse.Move(ix,iy)) { if(traceRow!=null) traceRow.Motion+=" sent=false"; Failed("Mouse MOVE failed",now); return; }
            if(traceRow!=null) traceRow.Motion+=" sent=true";
            Moves++;
        }
        private void Anchor(Dictionary<uint,PointD> current) {
            previous.Clear(); foreach(var p in current) previous.Add(p.Key,p.Value);
        }
    }

    public static class DragSelfTest {
        private sealed class FakeMouse : IMouseOutput {
            internal int Downs,Ups,Moves,DX,DY,LastDX,LastDY,Reanchors;
            internal bool Held,Existing,FailDown,FailMove,FailUp,FailReanchor;
            public bool Busy { get { return Existing || Held; } }
            public string Error { get { return "simulated failure"; } }
            public bool Reanchor() { Reanchors++; return !FailReanchor; }
            public bool Down() { if(FailDown) return false; Held=true; Downs++; return true; }
            public bool Up() { if(FailUp) return false; Held=false; Ups++; return true; }
            public bool Move(int x,int y) { if(FailMove) return false; Moves++; DX+=x; DY+=y; LastDX=x; LastDY=y; return true; }
        }
        private static void Check(bool pass,string test) { if(!pass) throw new InvalidOperationException("Self-test failed: "+test); }
        private static List<Contact> Contacts(int count,int x,int idOffset=0) {
            return Enumerable.Range(0,count).Select(i=>new Contact{Id=(uint)(i+idOffset),X=(uint)(x+100*i),Y=(uint)(400+80*i),Tip=true,Confidence=true}).ToList();
        }
        private static DragController Start(FakeMouse mouse) {
            var d=new DragController(mouse,delegate(string s){}); d.Enable(0);
            d.Frame(Contacts(3,100),1,10); d.Frame(Contacts(3,140),1,20);
            return d;
        }
        public static string Run(bool stress=false) {
            var m=new FakeMouse(); var d=new DragController(m,delegate(string s){});
            d.Frame(Contacts(3,100),1,0); Check(m.Downs==0,"disabled");
            d.Enable(0); d.Frame(Contacts(2,100),1,1); d.Frame(Contacts(2,180),1,2);
            Check(m.Downs==0,"two fingers ignored");
            d.Frame(Contacts(3,100),1,10); d.Frame(Contacts(3,105),1,15);
            Check(m.Downs==0,"threshold");
            d.Frame(Contacts(3,150),1,20); Check(m.Downs==1 && m.Held && m.DX>0,"start and move");
            d.Frame(Contacts(3,600,4),1,30); Check(m.DX<100,"ID replacement does not jump");
            d.Frame(Contacts(0,0),1,40); Check(m.Held && d.State==DragState.ReleasePending,"grace");
            d.Frame(Contacts(3,1500),1,100); Check(m.Downs==1 && m.Held && m.DX<100,"resume without jump");
            d.Frame(Contacts(0,0),1,110); d.Tick(220); Check(!m.Held && m.Ups==1,"release deadline");
            m=new FakeMouse(); d=Start(m); d.Frame(Contacts(4,150),1,30); Check(!m.Held && d.State==DragState.WaitForLift,"four-finger cancellation");
            d.Frame(Contacts(3,600),1,40); Check(m.Downs==1,"locked until lift");
            d.Frame(Contacts(0,0),1,50); d.Frame(Contacts(3,100),1,60); d.Frame(Contacts(3,160),1,70);
            Check(m.Downs==2,"rearm after lift");
            d.Tick(870); Check(!m.Held && d.State==DragState.WaitForLift,"watchdog release");
            m=new FakeMouse(); d=Start(m); d.Disable("test",30); Check(!m.Held && !d.Enabled && m.Ups==1,"emergency stop");
            m=new FakeMouse{Existing=true}; d=Start(m); Check(m.Downs==0 && !d.ButtonOwned,"do not grab held mouse");
            m=new FakeMouse{FailDown=true}; d=Start(m); Check(d.Enabled && d.State==DragState.WaitForLift && m.Ups==0,"down failure waits for lift");
            m.FailDown=false; d.Frame(Contacts(3,190),1,30); Check(m.Downs==0,"no retry on same gesture");
            d.Frame(Contacts(0,0),1,40); d.Frame(Contacts(3,100),1,50); d.Frame(Contacts(3,140),1,60);
            Check(d.Enabled&&m.Held&&m.Downs==1,"next gesture recovers");
            m=new FakeMouse{FailMove=true}; d=Start(m); Check(d.Enabled && d.State==DragState.WaitForLift && !m.Held && m.Ups==1,"move failure releases and waits");
            m=new FakeMouse(); d=Start(m); m.FailUp=true; d.Disable("test",30); Check(d.ButtonOwned && !d.Enabled,"up failure keeps ownership");
            m.FailUp=false; d.Tick(130); Check(!d.ButtonOwned && !m.Held,"retry release");
            m=new FakeMouse(); d=Start(m); d.DelayMs=0; d.Frame(Contacts(2,150),1,30); Check(!m.Held,"zero delay");
            m=new FakeMouse(); d=new DragController(m,delegate(string q){});
            d.Mode=MotionMode.Direct; d.Enable(0); d.Frame(Contacts(3,100),1,10,100);
            d.Frame(Contacts(3,200),1,17,170); Check(m.Downs==1&&m.LastDX<=4&&m.LastDX>0,"fast initial displacement limited");
            for(int i=1;i<=4;i++) d.Frame(Contacts(3,200+i*100),1,17+7*i,(uint)(170+70*i));
            Check(Math.Abs(m.LastDX-55)<=1,"ramp ends at 28 ms");
            d.Frame(Contacts(3,600),1,52,520); d.Frame(Contacts(3,700),1,59,590);
            Check(Math.Abs(m.LastDX-55)<=1,"no ramp after a pause");
            d.Disable("test",60);
            m=new FakeMouse(); d=new DragController(m,delegate(string q){}); d.Mode=MotionMode.Direct; d.SoftStart=false;
            d.Enable(0); d.Frame(Contacts(3,100),1,10); d.Frame(Contacts(3,200),1,17);
            Check(m.LastDX==55,"soft start off preserves previous motion");
            d.Disable("test",20);
            m=new FakeMouse(); d=new DragController(m,delegate(string q){});
            d.Enable(0); d.Frame(Contacts(3,300),1,10); d.Frame(Contacts(3,200),1,17);
            Check(m.LastDX<0&&m.LastDX>=-4&&m.LastDY==0,"default Smooth left start limited");
            d.Frame(Contacts(3,200),1,24); int before=m.DX;
            d.Frame(Contacts(3,100),1,31);
            Check(m.DX-before<=-48,"pause during onset returns to normal Smooth");
            d.Disable("test",32);
            m=new FakeMouse(); d=Start(m); d.CancelGesture("test incomplete HID frame",30);
            Check(!m.Held&&d.Enabled&&d.State==DragState.WaitForLift,"incomplete frame releases");
            d.Frame(Contacts(3,200),1,40); Check(m.Downs==1,"incomplete frame requires lift");
            d.Frame(Contacts(0,0),1,50); d.Frame(Contacts(3,100),1,60); d.Frame(Contacts(3,140),1,70);
            Check(m.Downs==2&&m.Held,"incomplete frame rearm");
            d.Disable("test",80);
            m=new FakeMouse(); d=Start(m); m.FailMove=true; m.FailUp=true;
            d.Frame(Contacts(3,240),1,30);
            Check(!d.Enabled&&d.ButtonOwned,"failed recovery release remains disabled");
            m.FailUp=false; d.Tick(130);
            Check(!d.Enabled&&!d.ButtonOwned,"retry up never reenables");
            var f=new MotionFilter(); int x,y, totalX=0;
            for(int i=0;i<100;i++) { f.Step(0.25,0,7,MotionMode.Balanced,out x,out y); totalX+=x; Check(y==0,"no axis drift"); }
            f.Step(0,0,7,MotionMode.Balanced,out x,out y); totalX+=x;
            Check(Math.Abs(totalX-25)<=1,"fractional displacement conserved");
            f.Reset(); f.Step(35,0,7,MotionMode.Balanced,out x,out y); Check(x>=30 && x<=35,"bounded lag");
            f.Reset(); f.Step(0,0,7,MotionMode.Smooth,out x,out y); Check(x==0&&y==0,"filter reset");
            f.Reset(); f.Step(-4.5,2.5,7,MotionMode.Legacy,out x,out y); Check(x==-4&&y==2,"legacy behavior");
            Check(WindowsMouse.NormalizePixel(-1920,-1920,3840)>=0 && WindowsMouse.NormalizePixel(1919,-1920,3840)<=65535,"virtual bounds");
            int px=WindowsMouse.NormalizePixel(123,0,1920);
            Check((int)Math.Floor(px*1920.0/65536)==123,"pixel mapping");
            m=new FakeMouse(); d=new DragController(m,delegate(string q){}); d.Enable(0);
            d.Frame(Contacts(3,100),1,10,65515); d.Frame(Contacts(3,140),1,10,49);
            Check(d.ScanSamples==1&&Math.Abs(d.AvgScan-7)<0.01&&d.BurstFrames==1,"scan rollover and batched arrival");
            d.Disable("test",20);
            var aMouse=new FakeMouse(); var bMouse=new FakeMouse();
            var aDrag=new DragController(aMouse,delegate(string q){});
            var bDrag=new DragController(bMouse,delegate(string q){});
            bDrag.Trace.Enabled=true;
            aDrag.Enable(0); bDrag.Enable(0);
            for(int i=0;i<50;i++) {
                var cs=Contacts(3,100+i*30);
                aDrag.Frame(cs,1,i*7,(uint)(i*70)); bDrag.Frame(cs,1,i*7,(uint)(i*70));
            }
            Check(aMouse.DX==bMouse.DX&&aMouse.DY==bMouse.DY&&aMouse.Moves==bMouse.Moves&&aMouse.Downs==bMouse.Downs,"trace leaves motion unchanged");
            Check(bDrag.Trace.Count==1&&bDrag.Trace.Lines().Any(line=>line.Contains(" DOWN")),"trace captures onset");
            Check(!bDrag.Trace.Lines().Any(line=>line.Contains("t=  252ms")),"trace ends after 250ms");
            var trace=new OnsetTrace{Enabled=true};
            for(int i=0;i<20;i++) trace.Record(new OnsetTrace.Row{Start=true,Time=i*1000,Before="Ready"});
            Check(trace.Count==OnsetTrace.MaxGestures,"trace bounded gesture count");
            trace.Reset(); Check(trace.Count==0,"trace reset");
            var corrector=new XAxisCorrection();
            Check(corrector.Apply(13,0,7,12,13,14,true)==13,"xfix normal motion unmodified");
            Check(corrector.Apply(15,0,7,14,15,16,true)==15,"xfix normal history");
            Check(corrector.Apply(120,1,7,120,112,128,true)==15,"xfix burst entry");
            Check(corrector.Apply(128,1,8,128,120,136,true)==16,"xfix burst continuation");
            Check(corrector.Apply(16,1,8,15,16,17,true)==16,"xfix normal exit");
            Check(corrector.CorrectedFrames==2&&corrector.Bursts==1,"xfix counters");
            corrector.ResetSession();
            corrector.Apply(-13,0,7,-12,-13,-14,true);
            corrector.Apply(-15,0,7,-14,-15,-16,true);
            Check(corrector.Apply(-120,1,7,-120,-112,-128,true)==-15,"xfix left direction");
            corrector.ResetSession();
            corrector.Apply(13,0,7,12,13,14,true);
            corrector.Apply(15,0,7,14,15,16,true);
            Check(corrector.Apply(120,0,7,119,120,121,true)==120,"xfix nonquantized rapid movement");
            corrector.ResetSession();
            corrector.Apply(13,0,7,12,13,14,true);
            corrector.Apply(15,0,7,14,15,16,true);
            Check(corrector.Apply(120,50,7,120,112,128,true)==120,"xfix diagonal movement");
            corrector.ResetSession();
            corrector.Apply(13,0,7,12,13,14,true);
            corrector.Apply(15,0,7,14,15,16,true);
            Check(corrector.Apply(120,0,7,120,112,128,false)==120,"xfix invalid scan interval");
            corrector.ResetSession();
            Check(corrector.Apply(120,0,7,120,112,128,true)==120,"xfix lacks baseline");
            // Regression: the old 320 cap missed high-speed x8 bursts.
            corrector.ResetSession();
            corrector.Apply(32,0,7,31,32,33,true);
            corrector.Apply(41,0,7,40,41,42,true);
            Check(Math.Abs(corrector.Apply(469.3333333333,2,7,448,472,488,true)-58.6666666666625)<0.001,"xfix high-speed entry");
            Check(corrector.Apply(448,0,7,448,440,456,true)==56,"xfix high-speed continuation");
            Check(Math.Abs(corrector.Apply(253.3333333333,0,7,392,0,368,true,false,true,false)-31.6666666666625)<0.001,"xfix edge-clipped continuation");
            Check(corrector.Apply(168,0,7,336,0,168,true,false,true,true)==21,"xfix two edge contacts");
            corrector.ResetSession();
            corrector.Apply(-30,0,7,-31,-30,-29,true);
            corrector.Apply(-39,0,7,-40,-39,-38,true);
            Check(corrector.Apply(-360,0,7,-352,-360,-368,true)==-45,"xfix high-speed left entry");
            Check(corrector.Apply(-288,0,7,-320,-304,-240,true)==-36,"xfix left continuation");
            Check(corrector.Apply(-160,0,7,-240,0,-240,true,false,true,false)==-20,"xfix left edge");
            corrector.ResetSession();
            corrector.Apply(30,0,7,29,30,31,true);
            corrector.Apply(40,0,7,39,40,41,true);
            Check(corrector.Apply(320,0,7,480,0,480,true,false,true,false)==320,"xfix edge cannot initiate burst");
            corrector.ResetSession();
            corrector.Apply(30,0,7,29,30,31,true);
            corrector.Apply(40,0,7,39,40,41,true);
            Check(corrector.Apply(320,0,7,320,312,328,true)==40,"xfix entry at prior cap");
            Check(corrector.Apply(384,0,7,384,376,392,true)==48,"xfix crosses prior cap");
            Check(corrector.Apply(240,0,7,360,0,360,true)==240,"xfix nonedge stalled contact rejected");
            // v0.4.8 exact five-frame mixed X burst from v0.4.7 Report, Gesture 12.
            // Test both directions; the subsequent subset loop tests every contact position.
            foreach(int direction in new[]{1,-1}) {
                corrector.ResetSession();
                corrector.Apply(direction*13.3333333333,-4,7,direction*11,direction*14,direction*15,true);
                corrector.Apply(direction*18.3333333333,-4,8,direction*17,direction*23,direction*15,true);
                int[,] fixture={{23,208,160,8},{27,192,184,8},{23,152,160,7},{19,144,192,8},{16,160,208,7}};
                for(int i=0;i<5;i++) {
                    double a=direction*fixture[i,0], b=direction*fixture[i,1], c=direction*fixture[i,2];
                    double expected=(a+b/8+c/8)/3;
                    double actual=corrector.Apply((a+b+c)/3,-4,fixture[i,3],a,b,c,true);
                    Check(Math.Abs(actual-expected)<0.0001&&corrector.LastMask==6&&corrector.LastMixed,"mixed report frame "+i);
                }
                Check(corrector.MixedFrames==5&&corrector.MixedContacts==10&&corrector.CorrectedFrames==5&&corrector.Bursts==1,"mixed report counters");
                Check(Math.Abs(corrector.Apply(direction*17.6666666667,-3,8,direction*15,direction*18,direction*20,true)-direction*17.6666666667)<0.0001&&corrector.LastMask==0,"mixed burst returns immediately to normal");
            }
            foreach(int mask in new[]{1,2,3,4,5,6}) {
                corrector.ResetSession();
                corrector.Apply(18,0,8,17,18,19,true);
                corrector.Apply(20,0,8,19,20,21,true);
                double a=(mask&1)!=0?160:20, b=(mask&2)!=0?168:21, c=(mask&4)!=0?152:19;
                Check(corrector.Apply((a+b+c)/3,0,8,a,b,c,true)==20&&corrector.LastMask==mask,"mixed subset "+mask);
                Check(corrector.Apply(160,0,8,160,160,160,true)==20&&corrector.LastMask==7,"mixed to full");
                Check(corrector.Apply((a+b+c)/3,0,8,a,b,c,true)==20&&corrector.LastMask==mask,"full to mixed");
            }
            corrector.ResetSession();
            corrector.Apply(48,0,8,47,48,49,true);
            corrector.Apply(56,0,8,55,56,57,true);
            Check(corrector.Apply((56.0+448+448)/3,0,8,56,448,448,true)==56&&corrector.LastMask==6,"quantized normal peer preserved");
            corrector.ResetSession();
            corrector.Apply(18,0,8,17,18,19,true); corrector.Apply(20,0,8,19,20,21,true);
            Check(corrector.Apply(124,0,8,20,175,177,true)==124&&corrector.LastMask==0,"nonquantized disagreement not guessed");
            corrector.ResetSession();
            corrector.Apply(18,0,8,17,18,19,true); corrector.Apply(20,0,8,19,20,21,true);
            Check(corrector.Apply(120,50,8,20,160,180,true)==120&&corrector.LastMask==0,"mixed diagonal rejected");
            corrector.ResetSession();
            Check(corrector.Apply(120,0,8,24,168,168,true)==120&&corrector.LastMask==0,"mixed needs motion history");
            corrector.ResetSession();
            corrector.Apply(18,0,8,17,18,19,true); corrector.Apply(20,0,8,19,20,21,true);
            Check(corrector.Apply(120,0,8,24,168,168,false)==120&&corrector.LastMask==0,"mixed invalid timing rejected");
            corrector.ResetSession();
            corrector.Apply(18,0,8,17,18,19,true); corrector.Apply(20,0,8,19,20,21,true);
            Check(corrector.Apply(120,0,8,24,168,168,true,true,false,false)==120&&corrector.LastMask==0,"edge cannot initiate mixed");
            corrector.ResetSession();
            corrector.Apply(18,0,8,17,18,19,true); corrector.Apply(20,0,8,19,20,21,true);
            Check(corrector.Apply(100,0,8,-20,160,160,true)==100&&corrector.LastMask==0,"opposite direction peer rejected");
            corrector.ResetSession();
            corrector.Apply(18,0,8,17,18,19,true); corrector.Apply(20,0,8,19,20,21,true);
            for(int k=0;k<12;k++) Check(corrector.Apply(113.3333333333,0,8,20,160,160,true)==20,"mixed bounded burst frame");
            Check(corrector.Apply(113.3333333333,0,8,20,160,160,true)>100&&corrector.LastMask==0,"mixed burst limit preserved");
            corrector.ResetState();
            Check(corrector.Apply(113.3333333333,0,8,20,160,160,true)>100&&corrector.LastMask==0,"mixed reset drops old motion history");
            // End-to-end fake mouse test: use raw position increments; after the burst
            // the next raw anchor must not cause a reverse or catch-up jump.
            var fixMouse=new FakeMouse();
            var fixDrag=new DragController(fixMouse,delegate(string msg){});
            fixDrag.XCorrectionEnabled=true; fixDrag.Mode=MotionMode.Direct; fixDrag.SoftStart=false; fixDrag.Gain=1; fixDrag.Threshold=5;
            fixDrag.Enable(0);
            fixDrag.Frame(Contacts(3,100),1,0,100);
            fixDrag.Frame(Contacts(3,113),1,7,170);
            fixDrag.Frame(Contacts(3,128),1,14,240);
            fixDrag.Frame(Contacts(3,248),1,21,310);
            Check(fixMouse.LastDX==15&&fixDrag.XCorrection.CorrectedFrames==1,"xfix controller applies before gain");
            fixDrag.Frame(Contacts(3,264),1,28,380);
            Check(fixMouse.LastDX==16,"xfix raw baseline preserved");
            fixDrag.Disable("test",29);
            // v0.4.7 regression: the correction window was disabled after resuming a held drag.
            // Test either direction, a long grace period, fingers settling beyond the old onset window,
            // and the same x8 signature as the original device trace, without a new DOWN.
            foreach(int direction in new[]{1,-1}) {
                var rMouse=new FakeMouse();
                var r=new DragController(rMouse,delegate(string msg){});
                r.XCorrectionEnabled=true; r.Mode=MotionMode.Direct; r.SoftStart=false; r.Gain=1;
                r.Threshold=5; r.DelayMs=1000; r.Trace.Enabled=true; r.Enable(0);
                r.Frame(Contacts(3,1200),1,0,100);
                r.Frame(Contacts(3,1210),1,7,170);
                r.Frame(Contacts(0,0),1,20,300);
                r.Tick(900);
                int beforeResume=rMouse.DX;
                r.Frame(Contacts(3,1800,4),1,950,9600);
                Check(rMouse.Held&&rMouse.Downs==1&&rMouse.Reanchors==1&&rMouse.DX==beforeResume&&r.Resumes==1,"long grace resume baseline only");
                for(int i=1;i<=40;i++) r.Frame(Contacts(3,1800,4),1,950+i*7,(uint)(9600+i*70));
                Check(rMouse.DX==beforeResume,"stationary resume does not move");
                int pos=1800;
                pos+=direction*13; r.Frame(Contacts(3,pos,4),1,1237,12470);
                pos+=direction*15; r.Frame(Contacts(3,pos,4),1,1244,12540);
                pos+=direction*120; r.Frame(Contacts(3,pos,4),1,1251,12610);
                Check(rMouse.LastDX==direction*15&&r.XCorrection.CorrectedFrames==1,"xfix rearmed after resumed motion");
                pos+=direction*128; r.Frame(Contacts(3,pos,4),1,1258,12680);
                Check(rMouse.LastDX==direction*16,"resumed xfix continuation");
                pos+=direction*16; r.Frame(Contacts(3,pos,4),1,1265,12750);
                Check(rMouse.LastDX==direction*16,"resumed raw anchor preserved");
                // Same raw baseline, two contacts now report an x8 delta while one does not.
                var mixedContacts=Contacts(3,pos,4);
                for(int k=0;k<3;k++) {
                    Contact c=mixedContacts[k];
                    c.X=(uint)((int)c.X.Value+direction*(k==0?16:128));
                    mixedContacts[k]=c;
                }
                r.Frame(mixedContacts,1,1272,12820);
                Check(rMouse.LastDX==direction*16&&r.XCorrection.LastMask==6&&r.XCorrection.MixedFrames==1&&rMouse.Downs==1,"resumed mixed xfix and one DOWN");
                r.Frame(Contacts(0,0),1,1279,12890);
                r.Tick(2278); Check(rMouse.Held,"1000ms grace holds until deadline");
                r.Tick(2279); Check(!rMouse.Held&&rMouse.Downs==1&&rMouse.Ups==1,"1000ms deadline releases once");
                Check(r.Trace.Lines().Any(line=>line.EndsWith(" RESUME")),"trace records resume event");
                Check(r.Trace.Lines().Any(line=>line.EndsWith(" RESUME_MOTION"))&&r.Trace.Lines().Any(line=>line.Contains("xfix=applied")),"trace captures delayed resumed motion and correction");
            }
            // Re-arm Soft Start on first nonzero resumed move, no activation threshold or delayed replay.
            foreach(MotionMode resumedMode in new[]{MotionMode.Direct,MotionMode.Smooth,MotionMode.Balanced,MotionMode.Legacy}) {
                var rMouse=new FakeMouse(); var r=Start(rMouse); r.Mode=resumedMode;
                r.Gain=1; r.DelayMs=350; r.Trace.Enabled=true;
                r.Frame(Contacts(0,0),1,30);
                int beforeResume=rMouse.DX;
                r.Frame(Contacts(3,900),1,300);
                r.Frame(Contacts(3,900),1,307);
                r.Frame(Contacts(3,1000),1,314);
                int first=rMouse.DX-beforeResume;
                Check(resumedMode==MotionMode.Legacy?first==100:first>0&&first<=4,"resumed soft-start respects mode");
                for(int i=1;i<=5;i++) r.Frame(Contacts(3,1000+i*100),1,314+i*7);
                Check(Math.Abs(rMouse.LastDX-100)<=3,"resumed ramp returns to full gain");
                Check(rMouse.Downs==1&&rMouse.Ups==0,"resume retains button");
                r.Disable("test",360);
                Check(rMouse.Ups==1&&!rMouse.Held,"resume stop releases once");
            }
            // Repeated clutching: every new baseline discards previous motion; one button pair.
            m=new FakeMouse(); d=new DragController(m,delegate(string msg){});
            d.Mode=MotionMode.Direct; d.SoftStart=false; d.Gain=1; d.DelayMs=1000; d.Enable(0);
            d.Frame(Contacts(3,100),1,0); d.Frame(Contacts(3,140),1,7);
            long repeatedNow=7;
            for(int i=0;i<20;i++) {
                d.Frame(Contacts(0,0),1,repeatedNow+=7);
                d.Tick(repeatedNow+800);
                int prior=m.DX;
                d.Frame(Contacts(3,800+i*20,i%2*3),1,repeatedNow+=850);
                Check(m.Held&&m.DX==prior,"repeated resume has no baseline jump");
                d.Frame(Contacts(3,820+i*20,i%2*3),1,repeatedNow+=7);
                Check(m.LastDX==20,"repeated resume uses fresh delta");
            }
            d.Disable("test",repeatedNow+1);
            Check(m.Downs==1&&m.Ups==1&&d.Resumes==20&&m.DX==440,"repeated clutch one button pair");
            // A late return must never silently extend an expired grace period.
            m=new FakeMouse(); d=Start(m); d.DelayMs=1000;
            d.Frame(Contacts(0,0),1,30); d.Frame(Contacts(3,600),1,1030);
            Check(m.Ups==1&&m.Downs==1&&!m.Held&&d.State==DragState.Ready&&d.Resumes==0,"expired return starts new ready gesture");
            d.Frame(Contacts(3,700),1,1037); Check(m.Downs==2&&m.Held,"new gesture after expired grace"); d.Disable("test",1040);
            m=new FakeMouse(); d=Start(m); d.DelayMs=350;
            d.Frame(Contacts(0,0),1,30); m.FailReanchor=true; d.Frame(Contacts(3,600),1,300);
            Check(!m.Held&&m.Ups==1&&d.State==DragState.WaitForLift,"failed resume reanchor releases safely");
            // No change in injected motion when the trace checkbox is enabled.
            foreach(bool traceEnabled in new[]{false,true}) {
                var rMouse=new FakeMouse(); var r=new DragController(rMouse,delegate(string msg){});
                r.Mode=MotionMode.Direct; r.Gain=1; r.SoftStart=false; r.DelayMs=350; r.Trace.Enabled=traceEnabled; r.Enable(0);
                r.Frame(Contacts(3,100),1,0); r.Frame(Contacts(3,140),1,7);
                r.Frame(Contacts(0,0),1,14); r.Frame(Contacts(3,900),1,280); r.Frame(Contacts(3,915),1,287);
                Check(rMouse.DX==55&&rMouse.Downs==1&&rMouse.Moves==2,"trace and soft-start off preserve resume motion");
                r.Disable("test",300);
            }
            var resumeMouse=new FakeMouse();
            var resumeDrag=new DragController(resumeMouse,delegate(string msg){});
            resumeDrag.Enable(0,true);
            resumeDrag.Frame(Contacts(3,100),1,7,100);
            resumeDrag.Frame(Contacts(3,250),1,14,170);
            Check(resumeMouse.Downs==0&&resumeDrag.State==DragState.WaitForLift,"auto-resume held fingers cannot drag");
            resumeDrag.Frame(Contacts(0,0),1,21,240);
            resumeDrag.Frame(Contacts(3,100),1,28,310);
            resumeDrag.Frame(Contacts(3,150),1,35,380);
            Check(resumeMouse.Downs==1&&resumeDrag.ButtonOwned,"auto-resume fresh gesture");
            resumeDrag.Disable("test",36);
            Check(!resumeMouse.Held,"auto-resume releases");
            // Exercise reusable frame state across 20,000 gestures, including changing ID order.
            if(stress) {
                var stressMouse=new FakeMouse();
                var stressDrag=new DragController(stressMouse,delegate(string msg){});
                stressDrag.Mode=MotionMode.Direct; stressDrag.SoftStart=false; stressDrag.Gain=1;
                stressDrag.Threshold=5; stressDrag.DelayMs=0; stressDrag.Enable(0);
                var borrowed=Contacts(3,100);
                long stressNow=0;
                for(int cycle=0;cycle<20000;cycle++) {
                    borrowed.Clear();
                    for(int k=0;k<3;k++) borrowed.Add(new Contact{Id=(uint)k,X=(uint)(100+k*100),Y=400,Tip=true,Confidence=true});
                    stressDrag.Frame(borrowed,1,stressNow+=7);
                    Check(stressDrag.NeedsFastTick,"ready uses fast timer");
                    borrowed.Reverse();
                    for(int k=0;k<3;k++) { Contact c=borrowed[k]; c.X=c.X.Value+20; borrowed[k]=c; }
                    stressDrag.Frame(borrowed,1,stressNow+=7);
                    Check(stressMouse.LastDX==20&&stressMouse.LastDY==0&&stressMouse.Held,"reused frame preserves delta");
                    borrowed.Clear(); stressDrag.Frame(borrowed,1,stressNow+=7);
                    Check(!stressMouse.Held&&!stressDrag.NeedsFastTick,"release returns idle timer");
                }
                Check(stressMouse.Downs==20000&&stressMouse.Ups==20000&&stressMouse.DX==400000,"long-running frame reuse");
            }
            return "Gesture and motion self-tests passed (fake mouse, no real input injected).";
        }
    }
}
