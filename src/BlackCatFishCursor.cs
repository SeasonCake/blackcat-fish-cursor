using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BlackCat {
    internal static class Program {
        [STAThread]
        static int Main(string[] args) {
            // Offline renders must never open the live instance's mutex or events.
            string flag=args.Length==0 ? "" : args[0];
            if(flag=="--render-demo" || flag=="--render-motion") {
                if(args.Length!=2)return 2;
                try {
                    if(flag=="--render-demo")Demo.Run(args[1]);
                    else Demo.Frames(args[1]);
                    return 0;
                } catch(Exception e) {
                    try { File.WriteAllText(Path.Combine(args[1],"demo-error.txt"),e.ToString()); } catch {}
                    return 1;
                }
            }
            if(flag=="--watch")return ExitWatch.Run(args);
            if(args.Length>1 || (args.Length==1 && flag!="--native" && flag!="--quit" && flag!="--startup"))return 2;
            Win.Dpi();
            if(flag=="--quit") { Signal(Live.QuitName,false);return 0; }
            using(var instance=new Mutex(false,ExitWatch.Single)) {
                bool owner;
                try { owner=instance.WaitOne(0); }
                catch(AbandonedMutexException) { owner=true; }
                if(!owner) {
                    if(flag=="--startup")return 0;
                    if(flag=="--native") {
                        bool sent=Signal(Live.NativeName,true);
                        return CursorSlots.Reload() && sent ? 0 : 1;
                    }
                    Signal(Live.ShowName,true);
                    return 0;
                }
                try {
                    DiagLog.Start(Settings.Home,Application.ExecutablePath,flag);
                    Settings initial=null;
                    if(flag=="--native") {
                        CursorSlots.Reload();
                        initial=Settings.Load();
                        initial.PreferredMode=1;initial.MarkDirty();
                        initial.Save();
                    }
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    using(var live=new Live()) {
                        Application.ApplicationExit+=delegate { live.Stop(); };
                        AppDomain.CurrentDomain.ProcessExit+=delegate { live.Stop(); };
                        AppDomain.CurrentDomain.UnhandledException+=delegate { live.Stop(); };
                        Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e) {
                            live.Stop();Error(e.Exception);Application.Exit();
                        };
                        using(var tray=new Tray(live,flag=="--startup",initial))Application.Run(tray);
                    }
                } catch(Exception e) {
                    DiagLog.Write("startup failed "+e.GetType().Name);
                    if(flag!="--startup")Error(e);
                    return 1;
                } finally { instance.ReleaseMutex(); }
            }
            return 0;
        }
        static bool Signal(string name,bool retry) {
            for(int i=0;i<(retry ? 30 : 1);i++) {
                try {
                    using(var signal=EventWaitHandle.OpenExisting(name)) {
                        if(name!=Live.ShowName)return signal.Set();
                        Win.AllowSetForegroundWindow(-1);
                        EventWaitHandle ack;
                        if(!EventWaitHandle.TryOpenExisting(Live.ShowAckName,out ack))return signal.Set();
                        using(ack) {
                            ack.Reset();signal.Set();
                            return ack.WaitOne(650);
                        }
                    }
                } catch(WaitHandleCannotBeOpenedException) { if(retry)Thread.Sleep(30); }
            }
            return false;
        }
        internal static void Error(Exception e) {
            MessageBox.Show(e.Message+"\n光标异常时，请尝试注销后重新登录。",
                "黑猫小鱼干",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }

    // All snapshots and sprite ownership travel in one direction, in FIFO order.
    internal sealed class Live : IDisposable {
        const string Prefix=@"Local\BlackCatFishCursor.";
        internal const string NativeName=Prefix+"Native",QuitName=Prefix+"Quit",
            ShowName=Prefix+"ShowSettings",ShowAckName=Prefix+"ShowSettingsAck";
        readonly EventWaitHandle native=Signal("Native"),quit=Signal("Quit"),pause=Signal("Pause"),
            resume=Signal("Resume"),pauseAck=Signal("PauseAck"),showAck=Signal("ShowSettingsAck"),show=Signal("ShowSettings");
        static EventWaitHandle Signal(string name) {
            return new EventWaitHandle(false,EventResetMode.AutoReset,Prefix+name);
        }
        sealed class Command {
            internal Settings Options;
            internal Sprite Custom;
            internal bool Fallback;
            internal long Epoch;
            internal Intent Action;
            internal int Message;
            internal IntPtr Param;
        }
        readonly object gate=new object();
        readonly Queue<Command> pending=new Queue<Command>();
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly Thread thread;
        volatile bool stopped;
        bool started;
        long epoch;
        internal Action<Exception> Failed;
        internal Action<RuntimeStatus> Changed;
        internal Action<long> NativeRequested;
        internal Action ShowSettings,Quit;

        public Live() {
            thread=new Thread(Loop) { Name="BlackCat overlay",IsBackground=true };
            thread.SetApartmentState(ApartmentState.STA);
        }
        public void Start() {
            SystemEvents.SessionSwitch+=SessionSwitch;
            SystemEvents.PowerModeChanged+=PowerChanged;
            SystemEvents.DisplaySettingsChanged+=DisplayChanged;
            thread.Start();started=true;
        }
        void SessionSwitch(object sender,SessionSwitchEventArgs e) {
            if(e.Reason==SessionSwitchReason.SessionLock)Notify(Lifecycle.Lock,IntPtr.Zero);
            if(e.Reason==SessionSwitchReason.SessionUnlock)Notify(Lifecycle.Unlock,IntPtr.Zero);
        }
        void PowerChanged(object sender,PowerModeChangedEventArgs e) {
            if(e.Mode==PowerModes.Suspend)Notify(Lifecycle.Suspend,IntPtr.Zero);
            if(e.Mode==PowerModes.Resume)Notify(Lifecycle.Resume,IntPtr.Zero);
        }
        void DisplayChanged(object sender,EventArgs e) { Notify(Lifecycle.Display,IntPtr.Zero); }
        internal void Notify(int message,IntPtr param) {
            Enqueue(new Command { Action=Intent.Lifecycle,Message=message,Param=param });
        }
        internal long Apply(Settings s,Sprite custom,bool fallback,Intent action) {
            return Enqueue(new Command { Options=s.Copy(),Custom=custom,Fallback=fallback,Action=action });
        }
        long Enqueue(Command command) {
            lock(gate) {
                if(!stopped) {
                    if(command.Action!=Intent.Lifecycle)command.Epoch=++epoch;
                    pending.Enqueue(command);
                    wake.Set();
                    return epoch;
                }
            }
            if(command.Custom!=null)command.Custom.Dispose();
            return -1;
        }
        Command Next() { lock(gate)return pending.Count==0 ? null : pending.Dequeue(); }
        public void Stop() {
            lock(gate) {
                if(stopped)return;
                stopped=true;wake.Set();
            }
        }
        void Loop() {
            try {
                using(var art=new Art())
                using(var renderer=new RenderLoop(this,art))renderer.Run();
            } catch(Exception ex) {
                DiagLog.Write("render stopped "+ex.GetType().Name);
                var onFailed=Failed;
                if(!stopped && onFailed!=null)onFailed(ex);
            } finally {
                Stop();CloseHandles();
            }
        }
        void CloseHandles() {
            Command c;
            while((c=Next())!=null)if(c.Custom!=null)c.Custom.Dispose();
            foreach(var h in new WaitHandle[]{wake,pause,resume,pauseAck,native,quit,show,showAck})h.Dispose();
        }
        internal void AcknowledgeShow() {
            lock(gate)if(!stopped)showAck.Set();
        }
        public void Dispose() {
            Stop();
            SystemEvents.SessionSwitch-=SessionSwitch;
            SystemEvents.PowerModeChanged-=PowerChanged;
            SystemEvents.DisplaySettingsChanged-=DisplayChanged;
            // The renderer owns all resources until it exits, even after a join timeout.
            if(!started)CloseHandles();
            else if(!thread.Join(3000))DiagLog.Write("render shutdown timeout");
        }

        sealed class RenderLoop : IDisposable {
            readonly Live live;
            readonly Art art;
            readonly Motion motion;
            readonly CursorSlots slots=new CursorSlots();
            readonly ExitWatch watcher=new ExitWatch();
            readonly RecoveryOwner owner=new RecoveryOwner();
            readonly DesktopGuard guard=new DesktopGuard();
            readonly ModeState state=new ModeState();
            readonly ResumeDelay delay=new ResumeDelay();
            readonly Stopwatch clock=Stopwatch.StartNew();
            readonly Backoff restoreRetry=new Backoff();
            Layer layer;
            Settings options,frame;
            RuntimeStatus prior;
            bool initialized,restoring,ackPending,timer,input;
            double last,due,idle,blockedAt=-1,nextSignals;
            string oldRole;
            V oldPoint;
            bool oldDown;
            internal RenderLoop(Live host,Art library) {
                live=host;art=library;motion=new Motion(art);
            }

            void ResetMotion() {
                motion.Reset();delay.Reset();guard.Reset();slots.Invalidate();
                oldRole=null;last=clock.Elapsed.TotalSeconds;frame=null;
            }
            void Restore(bool force,double now) {
                restoring=!slots.TryRestore(force);
                if(restoring)restoreRetry.Fail(now);
                else restoreRetry.Reset();
            }
            void Suspend(bool force,double now) {
                if(layer!=null)layer.Clear();
                Restore(force,now);
                if(!restoring)watcher.Dispose();
                ResetMotion();
            }
            void CommandReceived(Command cmd,double now) {
                if(cmd.Action==Intent.Lifecycle) {
                    bool before=state.Session.Suspended;
                    state.Session.Handle(cmd.Message,cmd.Param);
                    if(!before && state.Session.Suspended)Suspend(false,now);
                    if(state.Session.Rebuild) {
                        state.Session.Rebuild=false;
                        Suspend(false,now);DropLayer();
                        state.LayerRetry.Reset();state.CursorRetry.Reset();
                    }
                    return;
                }
                if(cmd.Custom!=null)art.SetCustom(cmd.Custom);
                if(cmd.Options!=null)options=cmd.Options;
                if(cmd.Action==Intent.Native) {
                    options=options.Copy();options.PreferredMode=1;
                }
                state.Apply(cmd.Epoch,options.PreferredMode,cmd.Action,
                    cmd.Options==null ? state.CustomCharmFallback : cmd.Fallback);
                frame=null;
                if(cmd.Action!=Intent.Update) {
                    Suspend(cmd.Action==Intent.Pause || cmd.Action==Intent.Native,now);
                    ackPending=cmd.Action==Intent.Pause;
                }
                if(cmd.Action==Intent.Native) {
                    var onNative=live.NativeRequested;
                    if(onNative!=null)onNative(cmd.Epoch);
                }
            }
            void ReadSignals() {
                if(live.quit.WaitOne(0)) { live.Stop();var q=live.Quit;if(q!=null)q();return; }
                if(live.show.WaitOne(0)) { var s=live.ShowSettings;if(s!=null)s(); }
                if(live.native.WaitOne(0))live.Enqueue(new Command { Action=Intent.Native });
                if(live.pause.WaitOne(0))live.Enqueue(new Command { Action=Intent.Pause });
                if(live.resume.WaitOne(0))live.Enqueue(new Command { Action=Intent.Resume });
            }
            void Publish(double now) {
                var status=state.Status(watcher.State,restoring || !initialized,now<state.CursorRetry.Due);
                if(prior!=null && prior.Epoch==status.Epoch && prior.Reason==status.Reason &&
                   prior.EffectiveMode==status.EffectiveMode)return;
                if(prior==null || prior.PreferredMode!=status.PreferredMode || prior.Reason!=status.Reason ||
                   prior.EffectiveMode!=status.EffectiveMode || prior.CustomCharmFallback!=status.CustomCharmFallback)
                    DiagLog.Write("preferred="+status.PreferredMode+" effective="+status.EffectiveMode+
                        " reason="+status.Reason+" customFallback="+status.CustomCharmFallback);
                prior=status;
                var onChanged=live.Changed;
                if(onChanged!=null)onChanged(status);
            }
            void DropLayer() {
                if(layer!=null) { layer.Dispose();layer=null; }
            }
            void LayerFailed(double now) {
                if(layer!=null)layer.Clear();
                state.LayerFailed(now,slots);
                restoring=slots.IsDirty;
                if(restoring)restoreRetry.Fail(now);
                DropLayer();ResetMotion();
            }
            bool EnsureLayer(double now) {
                if(layer!=null)return true;
                if(now<state.LayerRetry.Due)return false;
                try {
                    layer=new Layer(live.Notify,delegate { input=true; });
                    return true;
                } catch(Exception e) {
                    var error=e as System.ComponentModel.Win32Exception;
                    DiagLog.Write("layer creation failed "+(error==null ? e.GetType().Name : error.NativeErrorCode.ToString()));
                    LayerFailed(now);return false;
                }
            }
            int Tick(double now) {
                if(!initialized && now>=restoreRetry.Due) {
                    initialized=owner.Start(slots);
                    restoring=!initialized;
                    if(restoring)restoreRetry.Fail(now);else restoreRetry.Reset();
                } else if(initialized && restoring && now>=restoreRetry.Due)Restore(false,now);
                if(!initialized || restoring)return Blocked(now);
                bool wantsCat=PointerMode.HasCat(state.PreferredMode);
                if(!wantsCat || state.Paused) {
                    if(watcher.State!=WatchState.Stopped)watcher.Dispose();
                }
                if(state.Paused) {
                    DropLayer();
                    if(ackPending) { live.pauseAck.Set();ackPending=false; }
                    return Blocked(now);
                }
                bool elastic=wantsCat && watcher.Poll(now,slots);
                if(!elastic && slots.IsDirty) {
                    restoring=true;restoreRetry.Fail(now);
                    return Blocked(now);
                }
                int mode=state.RenderMode(elastic && now>=state.CursorRetry.Due);
                if(mode==PointerMode.NativeOnly || !EnsureLayer(now))return Blocked(now);
                if(frame==null || frame.Mode!=mode) {
                    frame=options.ForRender(mode,state.CustomCharmFallback);
                    idle=now;
                }
                V point;string role;int id;
                CursorRead read=slots.Read(mode==PointerMode.CharmOnly,now,out point,out role,out id);
                bool blocked=read!=CursorRead.Ok || guard.ShouldYield(layer,layer.Visible,point);
                if(!delay.CanDraw(blocked,now)) {
                    if(slots.IsDirty)Restore(false,now);
                    return Blocked(now);
                }

                blockedAt=-1;
                bool down=(Win.GetAsyncKeyState(Win.GetSystemMetrics(23)!=0 ? 2 : 1)&0x8000)!=0;
                if((point-oldPoint).Length>0 || role!=oldRole || down!=oldDown)idle=now;
                oldPoint=point;oldRole=role;oldDown=down;
                motion.Step(frame,point,role,down,now-last);last=now;
                // Prove that the surface can be presented before the first role write.
                if(!layer.Paint(motion,frame)) { LayerFailed(now);return Blocked(now); }
                state.LayerPresented();
                if(PointerMode.HasCat(mode)) {
                    // Surface creation / GDI can take time. Recheck the guardian at the write boundary.
                    if(!watcher.Poll(clock.Elapsed.TotalSeconds,slots)) {
                        restoring=slots.IsDirty;
                        if(restoring)restoreRetry.Fail(now);
                        return Blocked(now);
                    }
                    if(!state.PresentCursor(slots,id,motion,frame,now)) {
                        restoring=slots.IsDirty;
                        if(restoring)restoreRetry.Fail(now);
                        layer.Clear();ResetMotion();
                    }
                }
                int hz=now-idle<.45 || motion.Stars.Count!=0 ? 90 :
                    now-idle>1.5 && motion.Settled ? 24 : 60;
                Timer(hz>=60);
                return hz;
            }
            int Blocked(double now) {
                if(layer!=null)layer.Clear();
                motion.Reset();last=now;oldRole=null;
                if(blockedAt<0)blockedAt=now;
                if(state.Paused || now-blockedAt>=1)Timer(false);
                return state.Paused ? 16 : 30;
            }
            void Timer(bool needed) {
                if(needed && !timer)timer=Win.timeBeginPeriod(1)==0;
                else if(!needed && timer) { Win.timeEndPeriod(1);timer=false; }
            }
            internal void Run() {
                IntPtr handle=live.wake.SafeWaitHandle.DangerousGetHandle();
                while(!live.stopped) {
                    Application.DoEvents();
                    double now=clock.Elapsed.TotalSeconds;
                    if(now>=nextSignals) {
                        ReadSignals();nextSignals=now+.01;
                    }
                    Command cmd;
                    while(!live.stopped && (cmd=live.Next())!=null) {
                        CommandReceived(cmd,now);
                        due=now;
                    }
                    if(state.Session.Stopping) { live.Stop();var q=live.Quit;if(q!=null)q(); }
                    if(live.stopped)break;
                    if(input) {
                        input=false;
                        if(blockedAt<0)due=Math.Min(due,last+1.0/90);
                    }
                    if(now<due) {
                        uint wait=(uint)Math.Max(1,Math.Round((due-now)*1000));
                        Win.MsgWaitForMultipleObjectsEx(1,ref handle,wait,0x04ff,4);
                        continue;
                    }
                    int hz=Tick(now);
                    Publish(now);
                    due=Math.Max(due+1.0/hz,now+.001);
                }
            }
            public void Dispose() {
                Timer(false);
                if(layer!=null)layer.Clear();
                for(int attempt=0;attempt<3;attempt++) {
                    if(slots.TryRestore(false)) { watcher.Dispose();break; }
                    if(attempt<2)Thread.Sleep(60);
                }
                // Leave the exact-parent helper armed if Windows still denies SPI.
                owner.Dispose();
                DropLayer();
            }
        }
    }

    internal sealed class ResumeDelay {
        double clearAt;
        public void Reset(){clearAt=0;}
        public bool CanDraw(bool blocked,double now) {
            if(blocked){clearAt=now+.18;return false;}
            return now>=clearAt;
        }
    }
}
