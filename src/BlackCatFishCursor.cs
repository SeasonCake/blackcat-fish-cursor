using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BlackCat {
    internal static class Program {
        [STAThread]
        static int Main(string[] args) {
            // Keep this path ahead of all user32 calls, timers, icons, settings and exit hooks.
            if (args.Length!=0 && args[0]!="--watch" && args[0]!="--native" && args[0]!="--quit") {
                if (args.Length!=2 || (args[0]!="--render-demo" && args[0]!="--render-motion")) return 2;
                try {
                    if (args[0]=="--render-demo") Demo.Run(args[1]);
                    else Demo.Frames(args[1]);
                    return 0;
                }
                catch (Exception e) {
                    try { File.WriteAllText(Path.Combine(args[1],"demo-error.txt"),e.ToString()); } catch {}
                    return 1;
                }
            }
            // Helpers must load the same size as the tray on a scaled desktop.
            Win.Dpi();
            if (args.Length>0 && args[0]=="--watch") return ExitWatch.Run(args);
            if (args.Length==1 && (args[0]=="--native" || args[0]=="--quit")) {
                bool quit=args[0]=="--quit";
                bool running=false;
                try {
                    using(var signal=EventWaitHandle.OpenExisting(quit ? Live.QuitName : Live.NativeName))
                        running=signal.Set();
                } catch(WaitHandleCannotBeOpenedException) {}
                if(quit)return 0;
                bool restored=CursorSlots.Reload();
                if(running)return restored ? 0 : 1;
                // Restore first, even if an installation is read-only or damaged.
                try {
                    Settings options=Settings.Load();options.Mode=1;options.Save();
                } catch(Exception e){Error(e);return 1;}
            } else if(args.Length!=0) return 2;
            bool first;
            using (Mutex instance=new Mutex(true,ExitWatch.Single,out first)) {
                if (!first) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                try {
                    using (Art art=new Art())
                    using (Live live=new Live(art)) {
                        Application.ApplicationExit+=delegate { live.Stop(); };
                        AppDomain.CurrentDomain.ProcessExit+=delegate { live.Stop(); };
                        AppDomain.CurrentDomain.UnhandledException+=delegate { live.Stop(); };
                        SystemEvents.SessionEnding+=delegate { live.Stop(); };
                        Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e) {
                            live.Stop(); Error(e.Exception); Application.Exit();
                        };
                        using (Tray tray=new Tray(live)) Application.Run(tray);
                    }
                } catch (Exception e) { Error(e); return 1; }
                finally { instance.ReleaseMutex(); }
            }
            return 0;
        }
        internal static void Error(Exception e) {
            MessageBox.Show(e.Message+"\n光标异常时，请尝试注销后重新登录。",
                "黑猫小鱼干",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }

    // The renderer owns the overlay window and its pump. Tray menus, file pickers
    // and dragging the settings dialog cannot stall the frame pump.
    internal sealed class Live : IDisposable {
        readonly object gate=new object();
        readonly CursorSlots slots=new CursorSlots();
        readonly ExitWatch watcher=new ExitWatch();
        readonly ResumeDelay delay=new ResumeDelay();
        internal const string NativeName=@"Local\BlackCatFishCursor.Native";
        internal const string QuitName=@"Local\BlackCatFishCursor.Quit";
        readonly EventWaitHandle native=new EventWaitHandle(false,EventResetMode.AutoReset,NativeName);
        readonly EventWaitHandle quit=new EventWaitHandle(false,EventResetMode.AutoReset,QuitName);
        readonly DesktopGuard guard=new DesktopGuard();
        readonly Art art;
        readonly Motion motion;
        readonly EventWaitHandle pause=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\BlackCatFishCursor.Pause");
        readonly Thread thread;
        Settings current;
        bool stopped;
        int mode=-1;
        public Action<Exception> Failed;
        public Action Paused;
        public Action<bool> NativeMode;
        public Action Quit;

        public Live(Art library) {
            art=library; motion=new Motion(art);
            thread=new Thread(Loop);
            thread.Name="BlackCat overlay";
            thread.IsBackground=true;
            thread.SetApartmentState(ApartmentState.STA);
        }
        public void Start(Settings s) {
            // Recover any stale in-memory roles left by pre-fix versions.
            Apply(s,null,true);
            thread.Start();
        }
        void ResetDisplay(int next,bool force) {
            restoring=!slots.TryRestore(force);
            if(!restoring && next!=0)watcher.Dispose();
            delay.Reset();motion.Reset();guard.Reset();mode=next;
        }
        bool restoring;
        double retryAfter;
        public void Apply(Settings s,Sprite custom,bool restore) {
            lock(gate) {
                if(stopped) { if(custom!=null)custom.Dispose();return; }
                if(custom!=null)art.SetCustom(custom);
                if(restore || mode!=s.Mode)ResetDisplay(s.Mode,restore);
                current=s.Copy();
            }
        }
        void BackToNative(bool fault) {
            current=current.Copy();current.Mode=1;
            ResetDisplay(1,true);
            var notify=NativeMode;if(notify!=null)notify(fault);
        }
        public void Stop() {
            lock(gate) {
                stopped=true;
                if(slots.TryRestore(false))watcher.Dispose();
            }
        }

        void Loop() {
            bool timer=Win.timeBeginPeriod(1)==0;
            try {
                using (Layer layer=new Layer(Stop)) {
                    var watch=Stopwatch.StartNew();
                    double last=watch.Elapsed.TotalSeconds, due=last, idle=last;
                    V oldPoint=new V();
                    string oldRole=null;
                    bool oldDown=false;
                    Settings prior=null;
                    while (true) {
                        Application.DoEvents();
                        double now=watch.Elapsed.TotalSeconds;
                        if (due>now) {
                            uint wait=(uint)Math.Max(1,Math.Round((due-now)*1000));
                            Win.MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,wait,0x04ff,4);
                            continue;
                        }
                        double dt=now-last;
                        last=now;
                        int hz=90;
                        lock (gate) {
                            if (stopped) break;
                            if (quit.WaitOne(0)) {
                                var exit=Quit;if(exit!=null)exit();
                                break;
                            }
                            if (native.WaitOne(0))BackToNative(false);
                            if (pause.WaitOne(0)) {
                                current=current.Copy();current.Mode=2;ResetDisplay(2,true);
                                var onPaused=Paused;if(onPaused!=null)onPaused();
                            }
                            if(restoring && now>=retryAfter) {
                                restoring=!slots.TryRestore(false);
                                retryAfter=now+.25;
                                if(!restoring && mode!=0)watcher.Dispose();
                            }
                            V point=new V();string role="arrow";int id=0;
                            CursorRead read=mode==2 || restoring ? CursorRead.DesktopBlocked :
                                slots.Read(mode==1,now,out point,out role,out id);
                            bool blocked=read!=CursorRead.Ok || guard.ShouldYield(layer,layer.Visible,point);
                            if(!delay.CanDraw(blocked,now)) {
                                // Do not treat an access denial on desktop switching as success.
                                if(!restoring && slots.IsDirty && !slots.TryRestore(false)) {
                                    restoring=true;retryAfter=now+.25;
                                }
                                layer.Clear();motion.Reset();oldRole=null;hz=mode==2 ? 16 : 30;
                            } else {
                                bool down=(Win.GetAsyncKeyState(1)&0x8000)!=0;
                                if ((point-oldPoint).Length>0 || role!=oldRole || down!=oldDown || current!=prior) idle=now;
                                oldPoint=point;oldRole=role;oldDown=down;prior=current;
                                motion.Step(current,point,role,down,dt);
                                if(mode==0 && (!watcher.Ready() || !slots.Present(id,motion,current,now))) {
                                    BackToNative(true);
                                    layer.Clear();oldRole=null;
                                } else {
                                    layer.Paint(motion,current);
                                }
                                if (now-idle>1) hz=60;
                            }
                        }
                        due=Math.Max(due+1.0/hz,now+.001);
                    }
                }
            } catch (Exception e) {
                Stop();
                var onFailed=Failed; if (onFailed!=null) onFailed(e);
            } finally {
                Stop();
                if (timer) Win.timeEndPeriod(1);
            }
        }
        public void Dispose() {
            Stop();
            if (thread.IsAlive) thread.Join();
            pause.Dispose();native.Dispose();quit.Dispose();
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
