using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace TouchpadMonitor {
    // UI-thread only; no background I/O, no forced collection, no per-input allocations.
    internal sealed class PerformanceProbe {
        private const int MaxSamples=120;
        private const long PeriodMs=60000;
        private readonly Queue<string> history=new Queue<string>(MaxSamples);
        private string first;
        private long lastSample;
        private long rawCount,rawTicks,rawMax,rawOver7,rawOver16;
        [DllImport("user32.dll")]
        private static extern uint GetGuiResources(IntPtr process,uint flags);
        internal static int TimerCadence(bool fast,bool resumePending,bool visible) {
            return fast||resumePending?25:(visible?100:250);
        }
        internal void RecordRaw(long elapsedTicks) {
            if(elapsedTicks<0) return;
            rawCount++; rawTicks+=elapsedTicks;
            if(elapsedTicks>rawMax) rawMax=elapsedTicks;
            if(elapsedTicks>Stopwatch.Frequency*0.007) rawOver7++;
            if(elapsedTicks>Stopwatch.Frequency*0.016) rawOver16++;
        }
        private string Timing() {
            double factor=1000.0/Stopwatch.Frequency;
            return String.Format(CultureInfo.InvariantCulture,
                "WM_INPUT calls={0} avg_ms={1:F3} max_ms={2:F3} over7ms={3} over16ms={4}",
                rawCount,rawCount==0?0:rawTicks*factor/rawCount,rawMax*factor,rawOver7,rawOver16);
        }
        private string Snapshot(long now,long reports,int moves,int rawBytes,int packetBytes) {
            string proc="process counters unavailable";
            try {
                using(var p=Process.GetCurrentProcess()) {
                    p.Refresh();
                    proc=String.Format(CultureInfo.InvariantCulture,
                        "private_bytes={0} working_set_bytes={1} handles={2} threads={3}",
                        p.PrivateMemorySize64,p.WorkingSet64,p.HandleCount,p.Threads.Count);
                    try { proc+=" GDI_objects="+GetGuiResources(p.Handle,0)+" USER_objects="+GetGuiResources(p.Handle,1); }
                    catch(Exception) { proc+=" GUI_objects=N/A"; }
                }
            } catch(Exception) {}
            return String.Format(CultureInfo.InvariantCulture,
                "elapsed_s={0:F1} reports={1} moves={2} managed_bytes_est={3} GC0={4} GC1={5} GC2={6} raw_buffer_bytes={7} packet_buffer_bytes={8} | {9} | {10}",
                now/1000.0,reports,moves,GC.GetTotalMemory(false),GC.CollectionCount(0),GC.CollectionCount(1),
                GC.CollectionCount(2),rawBytes,packetBytes,proc,Timing());
        }
        internal void SampleIfDue(long now,long reports,int moves,int rawBytes,int packetBytes) {
            if(first!=null && now-lastSample<PeriodMs) return;
            string line=Snapshot(now,reports,moves,rawBytes,packetBytes);
            if(first==null) first=line;
            else {
                if(history.Count>=MaxSamples) history.Dequeue();
                history.Enqueue(line);
            }
            lastSample=now;
            rawCount=rawTicks=rawMax=rawOver7=rawOver16=0;
        }
        internal string Report(long now,long reports,int moves,int rawBytes,int packetBytes,int timerMs) {
            var sb=new StringBuilder();
            sb.AppendLine("Performance timeline (startup + latest 120 samples (about one minute apart, deferred during gestures) + pre-save snapshot; memory/GC/handles are process totals; WM_INPUT timing is per sample interval).");
            sb.AppendLine("WM_INPUT durations include parsing, gesture processing and diagnostics, not queue delay or OS rendering. GUI counts 0 can mean unavailable.");
            sb.AppendLine("Idle timer: 100ms visible / 250ms hidden; 25ms during gesture, held button/retry or pending auto-resume. Pre-save timer="+timerMs+"ms.");
            if(first!=null) sb.AppendLine("Initial: "+first);
            foreach(string line in history) sb.AppendLine("Sample: "+line);
            sb.AppendLine("Pre-save: "+Snapshot(now,reports,moves,rawBytes,packetBytes));
            return sb.ToString();
        }
        internal static void SelfTest() {
            if(TimerCadence(true,false,false)!=25 || TimerCadence(false,true,false)!=25 ||
                TimerCadence(false,false,true)!=100 || TimerCadence(false,false,false)!=250)
                throw new InvalidOperationException("Timer cadence test failed");
            var p=new PerformanceProbe();
            p.RecordRaw(0); p.RecordRaw(Stopwatch.Frequency);
            if(p.rawCount!=2 || p.rawOver7!=1 || p.rawOver16!=1 || p.rawMax!=Stopwatch.Frequency ||
                p.rawTicks!=Stopwatch.Frequency)
                throw new InvalidOperationException("Performance counters test failed");
        }
    }
}
