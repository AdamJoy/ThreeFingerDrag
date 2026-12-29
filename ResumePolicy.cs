using System;

namespace TouchpadMonitor {
    // UI-thread-only state machine; no Windows API calls, timers or input injection.
    [Flags]
    internal enum ResumeBlock { None=0, Sleep=1, Locked=2, Disconnected=4 }
    internal sealed class ResumePolicy {
        internal const long SettleMs=900, RetryMs=500, TimeoutMs=30000;
        internal ResumeBlock Blocks { get; private set; }
        internal bool Pending { get; private set; }
        private long next,deadline;
        internal bool Blocked { get { return Blocks!=ResumeBlock.None; } }
        internal void Pause(ResumeBlock block,bool wasEnabled,bool optedIn) {
            Blocks|=block;
            if(!optedIn) Cancel();
            else if(wasEnabled) Pending=true;
            next=deadline=0;
        }
        internal void Wake(ResumeBlock block,long now) {
            bool wasBlocked=Blocked;
            Blocks&=~block;
            if(wasBlocked&&!Blocked&&Pending) { next=now+SettleMs; deadline=now+TimeoutMs; }
        }
        internal void Defer(long now) {
            if(Pending&&!Blocked) next=Math.Max(next,now+SettleMs);
        }
        internal bool Due(long now) { return Pending&&!Blocked&&now>=next; }
        internal bool Expired(long now) { return Pending&&!Blocked&&deadline>0&&now>=deadline; }
        internal void Retry(long now) { next=now+RetryMs; }
        internal void Cancel() { Pending=false; next=deadline=0; }
        internal static void SelfTest() {
            var p=new ResumePolicy();
            p.Pause(ResumeBlock.Locked,true,true);
            p.Pause(ResumeBlock.Sleep,false,true);
            p.Wake(ResumeBlock.Sleep,1000);
            Check(p.Pending&&!p.Due(2000),"sleep wake while locked");
            p.Wake(ResumeBlock.Locked,2000);
            Check(!p.Due(2899)&&p.Due(2900),"unlock settles");
            p.Wake(ResumeBlock.Sleep,2900);
            Check(p.Due(2900),"duplicate wake does not postpone");
            p.Retry(2900); Check(!p.Due(3399)&&p.Due(3400),"bounded retry interval");
            p.Defer(3400); Check(!p.Due(4299)&&p.Due(4300),"display/device transition defers");
            Check(p.Expired(32000),"timeout");
            p.Cancel(); Check(!p.Due(40000),"manual stop cancels");
            p.Pause(ResumeBlock.Sleep,false,true);
            p.Wake(ResumeBlock.Sleep,50000); Check(!p.Pending,"previously disabled stays disabled");
            p.Pause(ResumeBlock.Locked,true,false);
            p.Wake(ResumeBlock.Locked,60000); Check(!p.Pending,"option off");
            p.Pause(ResumeBlock.Sleep,true,true); p.Cancel();
            p.Wake(ResumeBlock.Sleep,70000); Check(!p.Pending,"emergency stop during sleep");
            p.Pause(ResumeBlock.Disconnected,true,true);
            p.Pause(ResumeBlock.Locked,false,true);
            p.Wake(ResumeBlock.Locked,80000);
            Check(!p.Due(90000),"disconnected remains blocked");
            p.Wake(ResumeBlock.Disconnected,90000);
            Check(p.Due(90900),"connect and unlock");
            p.Pause(ResumeBlock.Sleep,false,true);
            Check(p.Pending&&!p.Due(100000),"second sleep preserves pending");
        }
        private static void Check(bool ok,string name) {
            if(!ok) throw new InvalidOperationException("Auto-resume self-test failed: "+name);
        }
    }
}
