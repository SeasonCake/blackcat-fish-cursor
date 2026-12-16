using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BlackCat {
    internal enum WatchState { Stopped, Starting, Ready, Lost, Recovering }

    internal sealed class Backoff {
        double seconds=1;
        internal double Due { get; private set; }
        internal void Fail(double now) { Due=now+seconds;seconds=Math.Min(15,seconds*2); }
        internal void Reset() { Due=0;seconds=1; }
    }

    internal interface IWatchAttempt : IDisposable {
        bool Exited { get; }
        bool Ready { get; }
    }

    // Only the render thread owns the state machine. Even Process.Start (which can
    // stall during antivirus checks) runs on a worker, without holding a UI lock.
    internal sealed class ExitWatch : IDisposable {
        internal const string Single=@"Local\BlackCatFishCursor.Single";
        const string Prefix=@"Local\BlackCatFishCursor.Watch.";
        readonly Func<IWatchAttempt> spawn;
        readonly Backoff backoff=new Backoff();
        IWatchAttempt attempt;
        double started;
        internal WatchState State { get; private set; }
        public ExitWatch() : this(delegate { return new Attempt(); }) {}
        internal ExitWatch(Func<IWatchAttempt> start) { spawn=start; }

        public bool Poll(double now,CursorSlots slots) {
            if(State==WatchState.Lost)State=WatchState.Recovering;
            if(attempt==null) {
                if(slots.IsDirty || now<backoff.Due)return false;
                started=now;
                try { attempt=spawn();State=WatchState.Starting; }
                catch(Exception) { return Lost(now,slots); }
            }
            if(attempt.Exited || (State==WatchState.Starting && now-started>=12))
                return Lost(now,slots);
            if(State==WatchState.Starting && attempt.Ready) {
                if(attempt.Exited)return Lost(now,slots);
                State=WatchState.Ready;
                DiagLog.Write("watcher ready ms="+(int)((now-started)*1000));
            }
            if(State==WatchState.Ready && now-started>15)backoff.Reset();
            return State==WatchState.Ready;
        }
        bool Lost(double now,CursorSlots slots) {
            if(slots.IsDirty)slots.TryRestore(true);
            State=WatchState.Lost;
            if(attempt!=null)attempt.Dispose();
            attempt=null;
            backoff.Fail(now);
            DiagLog.Write("watcher lost or timed out");
            return false;
        }
        public void Dispose() {
            if(attempt!=null)attempt.Dispose();
            attempt=null;State=WatchState.Stopped;backoff.Reset();
        }

        sealed class Attempt : IWatchAttempt {
            readonly string key=Guid.NewGuid().ToString("N");
            readonly EventWaitHandle cancel,ready;
            readonly object gate=new object();
            Process process;
            bool closed;
            volatile bool failed;
            public Attempt() {
                cancel=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+key+".Cancel");
                try {
                    ready=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+key+".Ready");
                    if(!ThreadPool.QueueUserWorkItem(Launch))failed=true;
                } catch { Dispose();throw; }
            }
            void Launch(object unused) {
                try {
                    using(var self=Process.GetCurrentProcess()) {
                        long created,exit,kernel,user;
                        long ticks=Win.GetProcessTimes(self.Handle,out created,out exit,out kernel,out user) ?
                            DateTime.FromFileTimeUtc(created).Ticks : self.StartTime.ToUniversalTime().Ticks;
                        string args=String.Format(CultureInfo.InvariantCulture,"--watch {0} {1} {2}",
                            self.Id,key,ticks);
                        var info=new ProcessStartInfo(Application.ExecutablePath,args) {
                            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
                        };
                        var p=Process.Start(info);
                        if(p==null) { failed=true;return; }
                        lock(gate) {
                            if(closed)p.Dispose();
                            else process=p;
                        }
                    }
                } catch(Exception e) {
                    failed=true;
                    var error=e as System.ComponentModel.Win32Exception;
                    DiagLog.Write("watch spawn failed "+(error==null ? e.GetType().Name : error.NativeErrorCode.ToString()));
                }
            }
            [DllImport("kernel32.dll")]
            static extern uint WaitForSingleObject(IntPtr handle,uint timeout);
            public bool Exited {
                get {
                    Process p;
                    lock(gate)p=process;
                    try { return failed || (p!=null && WaitForSingleObject(p.Handle,0)!=258); }
                    catch(Exception) { return true; }
                }
            }
            public bool Ready { get { lock(gate)return process!=null && ready.WaitOne(0); } }
            public void Dispose() {
                lock(gate) {
                    if(closed)return;
                    closed=true;
                    if(cancel!=null) { cancel.Set();cancel.Dispose(); }
                    if(ready!=null)ready.Dispose();
                    if(process!=null)process.Dispose();
                }
            }
        }

        internal static string ImagePath(IntPtr handle) {
            var path=new StringBuilder(32768);
            uint length=(uint)path.Capacity;
            return Win.QueryFullProcessImageName(handle,0,path,ref length) ? path.ToString(0,(int)length) : null;
        }
        internal static bool MatchesParent(IntPtr handle,long? expected) {
            string parent=ImagePath(handle),self=ImagePath(new IntPtr(-1));
            if(parent==null || self==null || !String.Equals(parent,self,StringComparison.OrdinalIgnoreCase))return false;
            long created,exit,kernel,user;
            return !expected.HasValue || (Win.GetProcessTimes(handle,out created,out exit,out kernel,out user) &&
                DateTime.FromFileTimeUtc(created).Ticks==expected.Value);
        }
        internal static int Run(string[] args) {
            uint id;Guid key;long ticks=0;
            if((args.Length!=3 && args.Length!=4) || !UInt32.TryParse(args[1],out id) ||
               !Guid.TryParseExact(args[2],"N",out key) ||
               (args.Length==4 && !Int64.TryParse(args[3],NumberStyles.None,CultureInfo.InvariantCulture,out ticks)))return 2;
            IntPtr parent=Win.OpenProcess(0x00101000,false,id);
            if(parent==IntPtr.Zero)return 3;
            try {
                string name=Prefix+key.ToString("N");
                if(!MatchesParent(parent,args.Length==4 ? (long?)ticks : null))return 3;
                using(var cancel=EventWaitHandle.OpenExisting(name+".Cancel"))
                using(var ready=EventWaitHandle.OpenExisting(name+".Ready")) {
                    var handles=new[]{parent,cancel.SafeWaitHandle.DangerousGetHandle()};
                    if(cancel.WaitOne(0))return 0;
                    ready.Set();
                    uint result=Win.WaitForMultipleObjects(2,handles,false,UInt32.MaxValue);
                    if(result==1 || cancel.WaitOne(0))return 0;
                    if(result!=0)return 1;
                }
            } catch(Exception) { return 1; }
            finally { Win.CloseHandle(parent); }
            return RecoveryOwner.Recover();
        }
    }

    // Serialize a dead parent's restore with the new renderer's initial restore.
    // Single is never held by a helper. Only a successful reload announces takeover.
    internal sealed class RecoveryOwner : IDisposable {
        const string Active=@"Local\BlackCatFishCursor.Active";
        readonly Mutex gate=new Mutex(false,@"Local\BlackCatFishCursor.RestoreLock");
        EventWaitHandle active;
        bool Enter() {
            try { return gate.WaitOne(0); }
            catch(AbandonedMutexException) { return true; }
        }
        internal bool Start(CursorSlots slots) {
            if(!Enter())return false;
            try {
                if(!slots.TryRestore(true))return false;
                active=new EventWaitHandle(true,EventResetMode.ManualReset,Active);
                active.Set();
                return true;
            } finally { gate.ReleaseMutex(); }
        }
        internal static int Recover() {
            using(var owner=new RecoveryOwner()) {
                for(int n=0;n<60;n++) {
                    if(owner.Enter()) {
                        try {
                            try {
                                using(var next=EventWaitHandle.OpenExisting(Active))
                                    if(next.WaitOne(0))return 0;
                            } catch(WaitHandleCannotBeOpenedException) {}
                            if(CursorSlots.Reload())return 0;
                        } finally { owner.gate.ReleaseMutex(); }
                    }
                    Thread.Sleep(500);
                }
            }
            return 1;
        }
        public void Dispose() {
            if(active!=null)active.Dispose();
            gate.Dispose();
        }
    }
}
