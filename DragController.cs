using System;
using System.Collections.Generic;
using System.Linq;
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
            int size=Marshal.SizeOf(typeof(Input));
            if(size!=(IntPtr.Size==8?40:28)) { error="Invalid INPUT struct size"; return false; }
            var item=new Input{Type=0,Mouse=new MouseInput{Dx=x,Dy=y,Flags=flags,ExtraInfo=new UIntPtr(0x54464432u)}};
            if(SendInput(1,new[]{item},size)==1) { error=""; return true; }
            error="SendInput failed (Windows error "+Marshal.GetLastWin32Error()+"). Check target app permissions.";
            return false;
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

    internal enum DragState { Disabled, Idle, Ready, Dragging, ReleasePending, WaitForLift }

    // The state machine is independent of Windows APIs; synthetic tests use a fake mouse.
    internal sealed class DragController {
        private readonly IMouseOutput mouse;
        private readonly Action<string> log;
        private readonly Dictionary<uint,PointD> previous=new Dictionary<uint,PointD>();
        private double readyX,readyY;
        private readonly MotionFilter filter=new MotionFilter();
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
            previous.Clear(); readyX=readyY=0; filter.Reset();
        }
        internal bool Enable(long now) {
            if(owned) return false;
            Enabled=true; lastFrame=now; previousArrival=-1; lastScan=null; TimingSamples=BurstFrames=LongGaps=ScanSamples=0; ArrivalTotal=ScanTotal=MaxArrival=0; ClearMotion(); Change(DragState.Idle,"Ready for three fingers."); return true;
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
            Failures++; string description=operation+": "+mouse.Error;
            Disable(description,now);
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
            Tick(now);
            if(!Enabled) return;
            double dt=FrameInterval(scan,now);
            lastFrame=now;
            if(contacts.Any(c=>!c.Tip.HasValue)) { Lock("Incomplete contact data.",now); return; }
            var active=contacts.Where(c=>c.Tip==true).ToList();
            int n=active.Count;
            if(State==DragState.WaitForLift) {
                if(n==0) Finish("All fingers lifted.",now);
                return;
            }
            if(n>3) { Lock("Four or more fingers; lift all fingers.",now); return; }
            if(n<3) {
                previous.Clear(); readyX=readyY=0; filter.Reset();
                if(owned) {
                    if(DelayMs==0) Finish("Fingers lifted.",now);
                    else if(State!=DragState.ReleasePending) { releaseAt=now+DelayMs; Change(DragState.ReleasePending,"Waiting for fingers to return."); }
                } else if(State!=DragState.Idle) Finish("Waiting for three fingers.",now);
                return;
            }
            if(active.Select(c=>c.Id).Distinct().Count()!=3 || active.Any(c=>!c.X.HasValue || !c.Y.HasValue || c.Confidence==false)) {
                Lock("Invalid coordinates or uncertain contact; lift all fingers.",now); return;
            }
            var current=active.ToDictionary(c=>c.Id,c=>new PointD(c.X.Value*scale,c.Y.Value*scale));
            if(State==DragState.ReleasePending && owned) {
                if(!mouse.Reanchor()) { Failed("Cursor reanchor failed",now); return; }
                filter.Reset(); Anchor(current); Change(DragState.Dragging,"Resumed; new baseline."); return;
            }
            if(State==DragState.Idle) {
                Anchor(current); Change(DragState.Ready,"Three fingers; waiting for movement."); return;
            }
            if(previous.Count!=3 || !current.Keys.All(id=>previous.ContainsKey(id))) {
                // ID changes are a new baseline, not a drag jump.
                Anchor(current); readyX=readyY=0; filter.Reset(); return;
            }
            double dx=current.Keys.Average(id=>current[id].X-previous[id].X);
            double dy=current.Keys.Average(id=>current[id].Y-previous[id].Y);
            Anchor(current);
            if(Math.Abs(dx)>550 || Math.Abs(dy)>550) { readyX=readyY=0; filter.Reset(); log("Ignored abrupt coordinate jump"); return; }
            if(State==DragState.Ready) {
                readyX+=dx; readyY+=dy;
                if(Math.Sqrt(readyX*readyX+readyY*readyY)<Threshold) return;
                if(mouse.Busy) { Lock("Physical mouse button already held; lift all fingers.",now); return; }
                if(!mouse.Down()) { Failed("Mouse DOWN failed",now); return; }
                owned=true; Starts++; log("Mouse DOWN"); Change(DragState.Dragging,"Dragging");
                dx=readyX; dy=readyY; readyX=readyY=0;
            }
            if(State!=DragState.Dragging || !owned) return;
            int ix,iy; filter.Step(dx*Gain,dy*Gain,dt,Mode,out ix,out iy);
            if(ix==0 && iy==0) return;
            if(!mouse.Move(ix,iy)) { Failed("Mouse MOVE failed",now); return; }
            Moves++;
        }
        private void Anchor(Dictionary<uint,PointD> current) {
            previous.Clear(); foreach(var p in current) previous.Add(p.Key,p.Value);
        }
    }

    public static class DragSelfTest {
        private sealed class FakeMouse : IMouseOutput {
            internal int Downs,Ups,Moves,DX,DY;
            internal bool Held,Existing,FailDown,FailMove,FailUp;
            public bool Busy { get { return Existing || Held; } }
            public string Error { get { return "simulated failure"; } }
            public bool Reanchor() { return true; }
            public bool Down() { if(FailDown) return false; Held=true; Downs++; return true; }
            public bool Up() { if(FailUp) return false; Held=false; Ups++; return true; }
            public bool Move(int x,int y) { if(FailMove) return false; Moves++; DX+=x; DY+=y; return true; }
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
        public static string Run() {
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
            m=new FakeMouse{FailDown=true}; d=Start(m); Check(!d.Enabled && m.Ups==0,"down failure");
            m=new FakeMouse{FailMove=true}; d=Start(m); Check(!d.Enabled && !m.Held && m.Ups==1,"move failure");
            m=new FakeMouse(); d=Start(m); m.FailUp=true; d.Disable("test",30); Check(d.ButtonOwned && !d.Enabled,"up failure keeps ownership");
            m.FailUp=false; d.Tick(130); Check(!d.ButtonOwned && !m.Held,"retry release");
            m=new FakeMouse(); d=Start(m); d.DelayMs=0; d.Frame(Contacts(2,150),1,30); Check(!m.Held,"zero delay");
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
            return "Gesture and motion self-tests passed (fake mouse, no real input injected).";
        }
    }
}
