// Offline only. No Live, Tray, Layer, real Startup directory or system cursor writes.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace BlackCat {
    internal static class ReliabilityTests {
        static void Check(bool condition,string message) {
            if(!condition)throw new Exception(message);
        }
        internal static void Run(Art art) {
            string dir=Path.Combine(Settings.Home,"check-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try {
                SettingsTests(dir,art);
                ModeStateTests();
                CatOnlyTests(dir,art);
                StartupTests(dir);
                ExitWatchTests(art);
                DesktopGuardTests();
                CursorSlotsTests(art);
                LifecycleTests(art);
                LayoutTests();
                DiagTests(dir);
            } finally {
                foreach(string path in Directory.GetFiles(dir))File.Delete(path);
                Directory.Delete(dir);
            }
        }
        static void SettingsTests(string dir,Art art) {
            string file=Path.Combine(dir,"settings.ini");
            Settings s=Settings.Load(file);
            Check(s.Loaded==LoadStatus.Defaults && s.Save() && !File.Exists(file),"clean defaults");
            s.MarkDirty();Check(s.Save() && !s.Dirty,"first atomic write");
            string original=File.ReadAllText(file);
            s.PreferredMode=2;
            Check(s.Save() && !File.Exists(file+".bak") && File.ReadAllText(file)==original,"dirty only");
            s.MarkDirty();Check(s.Save() && File.ReadAllText(file+".bak")==original,"backup");
            Check(Settings.Load(file).PreferredMode==2,"round trip");
            File.WriteAllText(file,"[BlackCat]\r\nMode=1");
            s=Settings.Load(file);
            Check(s.Loaded==LoadStatus.Backup && s.PreferredMode==0 && !s.Dirty &&
                File.ReadAllText(file+".corrupt")==File.ReadAllText(file),"truncated primary");
            s.Charm=2;s.CustomPng=Path.Combine(dir,"private=charm.png");s.MarkDirty();
            Check(s.Save() && File.ReadAllText(file+".bak")==original,"do not rotate corrupt primary");
            s=Settings.Load(file);
            bool fallback;
            Check(Art.LoadCharm(s,out fallback)==null && fallback,"missing PNG");
            var motion=new Motion(art);
            motion.Step(s.ForRender(1,fallback),new V(),"arrow",false,.01);
            Check(motion.Fish==art["dried_fish"] && s.Charm==2 && s.CustomPng.EndsWith("private=charm.png") &&
                !s.Dirty && Settings.Load(file).CustomPng==s.CustomPng,"custom path preserved");
            using(new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None)) {
                Check(Settings.Load(file).Loaded==LoadStatus.Backup,"locked primary load");
                s.Style=1;s.MarkDirty();
                Check(!s.Save() && s.Saved==SaveStatus.Failed && s.Dirty,"locked primary save");
            }
            Check(Directory.GetFiles(dir,"*.tmp").Length==0 && s.Save() && !s.Dirty,"save retry cleanup");
            s.PreferredMode=1;s.Style=2;s.Charm=2;s.CursorSize=80;s.CharmSize=60;s.Length=72;s.Strength=1.4;s.Sparkles=false;
            s.ResetEffects();
            Check(s.PreferredMode==1 && s.Charm==2 && s.CustomPng.EndsWith("private=charm.png") &&
                s.Style==0 && s.CursorSize==56 && s.CharmSize==44 && s.Length==48 &&
                Math.Abs(s.Strength-1)<1e-6 && s.Sparkles,"reset effects preserves mode and charm");
            File.Delete(file);
            Check(Settings.Load(file).Loaded==LoadStatus.Backup,"missing primary");
            File.WriteAllText(file+".bak","bad");
            Check(Settings.Load(file).Loaded==LoadStatus.Damaged,"damaged backup");
            Console.WriteLine("SettingsTests OK");
        }
        static void ModeStateTests() {
            var state=new ModeState();
            state.Apply(1,0,Intent.Select,false);
            var first=state.Status(WatchState.Starting,false,false);
            Check(first.PreferredMode==0 && first.EffectiveMode==1 && first.Reason==FallbackReason.WatcherStarting,"boot");
            Check(state.Status(WatchState.Lost,false,false).EffectiveMode==1 && state.PreferredMode==0,"lost");
            Check(state.Status(WatchState.Ready,false,true).Reason==FallbackReason.CursorDenied &&
                state.Status(WatchState.Ready,false,false).EffectiveMode==0,"denied and recovered");
            state.Apply(2,0,Intent.Pause,false);
            state.Apply(1,1,Intent.Native,false);
            Check(!first.Accepts(2) && state.TempPaused && state.Paused &&
                state.Status(WatchState.Stopped,false,false).Reason==FallbackReason.TempPaused,"stale callback or temporary pause");
            state.Apply(3,0,Intent.Update,true);
            Check(state.TempPaused && state.PreferredMode==0 && state.CustomCharmFallback,"edit while paused");
            state.Apply(4,0,Intent.Resume,false);
            Check(!state.Paused && state.PreferredMode==0,"temporary resume");
            state.Apply(5,2,Intent.Select,false);
            state.Apply(6,2,Intent.Resume,false);
            Check(!state.TempPaused && state.Paused && state.Status(WatchState.Stopped,false,false).EffectiveMode==2,"explicit pause");
            var retry=new Backoff();
            double now=0;
            foreach(int delay in new[]{1,2,4,8,15,15}) {
                retry.Fail(now);Check(retry.Due==now+delay,"backoff");now=retry.Due;
            }
            Console.WriteLine("ModeStateTests OK");
        }
        static void CatOnlyTests(string dir,Art art) {
            Check(Tray.Modes.Length==4 && Tray.ModeIds.Length==4,"tray choices");
            int[] expected={0,3,1,2};
            string path=Path.Combine(dir,"cat-only.ini");
            var s=Settings.Load(path);
            s.CustomPng=Path.Combine(dir,"unavailable.png");s.Charm=2;s.Length=77;
            for(int i=0;i<expected.Length;i++) {
                s.PreferredMode=Tray.ModeIds[i];s.MarkDirty();
                Check(s.Save(),"mode save");
                s=Settings.Load(path);
                Check(s.Loaded==LoadStatus.Loaded && s.PreferredMode==expected[i] &&
                      s.Charm==2 && s.Length==77 && s.CustomPng.EndsWith("unavailable.png"),"mode round trip "+i);
            }
            File.WriteAllText(path,File.ReadAllText(path).Replace("Mode=2","Mode=99"));
            Check(Settings.Load(path).PreferredMode==PointerMode.Paused,"unknown mode stays paused");
            var state=new ModeState();
            state.Apply(1,3,Intent.Select,true);
            var status=state.Status(WatchState.Ready,false,false);
            Check(status.Text=="仅弹性黑猫" && status.EffectiveMode==3 && !status.Retry,"cat status");
            Check(state.Status(WatchState.Lost,false,false).EffectiveMode==PointerMode.NativeOnly &&
                  state.Status(WatchState.Ready,false,true).EffectiveMode==PointerMode.NativeOnly,"no fallback fish");
            state.Apply(2,3,Intent.Pause,true);
            Check(state.Paused && state.Status(WatchState.Ready,false,false).EffectiveMode==2,"cat pause");
            state.Apply(3,3,Intent.Resume,true);
            Check(!state.Paused && state.RenderMode(true)==3,"cat resume");
            state.Apply(4,0,Intent.Select,true);
            Check(state.Status(WatchState.Ready,false,false).CustomCharmFallback,"restore PNG warning");
            var both=new Settings();
            var normal=new Motion(art);
            var cat=new Motion(art);
            var slots=MockSlots(delegate { return true; });
            s.Mode=3;
            using(var canvas=new Bitmap(440,440))
            using(var g=Graphics.FromImage(canvas))
            using(var renderer=new Renderer()) {
                for(int style=0;style<3;style++) {
                    both.Style=s.Style=style;
                    normal.Reset();cat.Reset();
                    for(int t=0;t<90;t++) {
                        var point=new V(-1250+t*3,270);
                        bool down=t>=20 && t<30;
                        normal.Step(both,point,"arrow",down,1.0/90);
                        cat.Step(s,point,"arrow",down,1.0/90);
                        Check(cat.Fish==null && cat.Cursor==normal.Cursor &&
                              (cat.Head.Map(cat.Cursor.Hot)-point).Length<1e-6 &&
                              (cat.Head.X-normal.Head.X).Length<1e-6 && (cat.Head.Y-normal.Head.Y).Length<1e-6,
                              "unchanged cat physics");
                        if(t==20)Check(cat.Stars.Count==6,"click sparkles");
                    }
                    Check(cat.Stars.Count==0 && slots.Present(32512,cat,s,style+1),"cat cursor role");
                    g.Clear(Color.Transparent);
                    renderer.Paint(g,cat,s,cat.WindowOrigin(),1,false);
                    for(int y=0;y<canvas.Height;y++)for(int x=0;x<canvas.Width;x++)
                        Check(canvas.GetPixel(x,y).A==0,"unexpected charm, ring or cord");
                }
                s.Sparkles=false;
                cat.Step(s,new V(-983,270),"arrow",true,.01);
                Check(cat.Stars.Count==0,"stars disabled");
                cat.Step(both,new V(-983,270),"arrow",false,.01);
                Check(cat.Fish==art["dried_fish"] && (cat.Pendant.Map(cat.Fish.Anchor)-cat.Rope[Motion.N-1]).Length<1e-6,
                      "rope restored after cat-only");
            }
            Check(slots.TryRestore(true),"restore cat roles");
            Console.WriteLine("CatOnlyTests OK (modes, recovery, 3 styles, hotspot, empty overlay, sparkles)");
        }
        static void StartupTests(string dir) {
            string legacy=null;
            byte[] policy=null;
            Func<string,StartupManager> manager=delegate(string exe) {
                return new StartupManager(dir,exe,delegate { return legacy; },delegate { return policy; },delegate { legacy=null; });
            };
            string target=Application.ExecutablePath;
            var startup=manager(target);
            Check(startup.Inspect().State==StartupState.Disabled,"startup disabled");
            legacy="old.exe --startup";
            Check(startup.Inspect().State==StartupState.EnabledOtherPath,"legacy only");
            var old=manager(Path.Combine(dir,"old.exe"));
            old.Enable();
            var other=startup.Inspect();
            Check(other.State==StartupState.EnabledOtherPath && other.Target.EndsWith("old.exe") && legacy==null,"migration");
            legacy="duplicate";
            startup.Enable();
            var info=startup.Inspect();
            Check(info.State==StartupState.EnabledCurrent && info.Target==target && info.Arguments=="--startup" &&
                info.WorkingDirectory.TrimEnd('\\')==Settings.Home.TrimEnd('\\') && info.Icon==target &&
                info.IconIndex==0 && info.Description=="黑猫小鱼干" && legacy==null,"shortcut fields");
            policy=new byte[]{3,0,0};
            startup.Enable();
            Check(startup.Inspect().State==StartupState.DisabledByWindows && policy[0]==3,"Task Manager block");
            policy[0]=2;
            Check(startup.Inspect().State==StartupState.EnabledCurrent && StartupManager.Blocked(new byte[]{7}) &&
                !StartupManager.Blocked(new byte[0]) && !StartupManager.Blocked(null),"StartupApproved parity");
            legacy="duplicate";startup.Disable();
            Check(legacy==null && startup.Inspect().State==StartupState.Disabled,"startup disabled and deduplicated");
            Console.WriteLine("StartupTests OK (isolated COM shortcut, mock registry)");
        }
        sealed class Probe : IWatchAttempt {
            public bool Ready { get;set; }
            public bool Exited { get;set; }
            public bool Closed;
            public void Dispose() { Closed=true; }
        }
        static CursorSlots MockSlots(Func<bool> restore) {
            return new CursorSlots(delegate(int id,IntPtr handle) { return Win.DestroyCursor(handle); },restore);
        }
        static void Dirty(CursorSlots slots,Art art) {
            var motion=new Motion(art);
            Settings s=new Settings();
            motion.Step(s,new V(),"arrow",false,.01);
            Check(slots.Present(32512,motion,s,0) && slots.IsDirty,"dirty test fixture");
        }
        static void ParentBinding() {
            using(var proc=Process.GetCurrentProcess()) {
                IntPtr handle=Win.OpenProcess(0x00101000,false,(uint)proc.Id);
                try {
                    long ticks=proc.StartTime.ToUniversalTime().Ticks;
                    Check(ExitWatch.MatchesParent(handle,null) && ExitWatch.MatchesParent(handle,ticks) &&
                        !ExitWatch.MatchesParent(handle,ticks+1),"native handle binding");
                } finally { Win.CloseHandle(handle); }
            }
        }
        // tools\test-native.ps1 runs a copy through a junction. Like ExitWatch, the copy
        // starts a helper from its own launch path, and the helper verifies its parent.
        internal static int Linked(string[] args) {
            if(args.Length==3) {
                IntPtr parent=Win.OpenProcess(0x00101000,false,UInt32.Parse(args[1]));
                if(parent==IntPtr.Zero)return 3;
                try { return ExitWatch.MatchesParent(parent,Int64.Parse(args[2])) ? 0 : 3; }
                finally { Win.CloseHandle(parent); }
            }
            ParentBinding();
            using(var self=Process.GetCurrentProcess()) {
                Check(!String.Equals(ExitWatch.ImagePath(self.Handle),Application.ExecutablePath,
                    StringComparison.OrdinalIgnoreCase),"junction launch path was not reproduced");
                var info=new ProcessStartInfo(Application.ExecutablePath,
                    "--parent "+self.Id+" "+self.StartTime.ToUniversalTime().Ticks) { UseShellExecute=false,CreateNoWindow=true };
                using(var helper=Process.Start(info))
                    Check(helper.WaitForExit(10000) && helper.ExitCode==0,"helper rejected a parent launched through a junction");
            }
            Console.WriteLine("Junction parent binding OK");
            return 0;
        }
        static void ExitWatchTests(Art art) {
            ParentBinding();
            int starts=0,restores=0;
            Probe probe=null;
            var slots=MockSlots(delegate { restores++;return restores>1; });
            using(var watch=new ExitWatch(delegate {
                Check(!slots.IsDirty,"rearmed before restoring");
                starts++;return probe=new Probe();
            })) {
                Check(watch.State==WatchState.Stopped && !watch.Poll(0,slots) && watch.State==WatchState.Starting,"starting");
                probe.Ready=true;
                Check(watch.Poll(.1,slots) && watch.State==WatchState.Ready,"ready");
                Dirty(slots,art);probe.Exited=true;
                Check(!watch.Poll(1,slots) && watch.State==WatchState.Lost && restores==1 && probe.Closed,"restore immediately");
                Check(!watch.Poll(2,slots) && watch.State==WatchState.Recovering && starts==1,"blocked rearm");
                Check(slots.TryRestore(false) && !watch.Poll(3,slots) && starts==2,"rearm after restore");
                Check(!watch.Poll(14.99,slots) && watch.State==WatchState.Starting,"boot patience");
                Check(!watch.Poll(15,slots) && probe.Closed && watch.State==WatchState.Lost,"timeout");
                var status=new ModeState().Status(watch.State,false,false);
                Check(status.PreferredMode==0 && status.EffectiveMode==1,"timeout safe mode");
                Check(!watch.Poll(16,slots) && starts==2,"backoff after timeout");
            }
            using(var watch=new ExitWatch(delegate { throw new IOException(); }))
                Check(!watch.Poll(0,slots) && watch.State==WatchState.Lost,"spawn error");
            Console.WriteLine("ExitWatchTests OK");
        }
        static void DesktopGuardTests() {
            var guard=new DesktopGuard();
            DesktopGuard.ProcInfo info;
            guard.Remember(99,new DesktopGuard.ProcInfo { Created=10,Expires=5 });
            Check(guard.Cached(99,10,4,out info) && !guard.Cached(99,10,5,out info) &&
                !guard.Cached(99,11,1,out info),"TTL / PID reuse");
            guard.Reset();Check(!guard.Cached(99,10,1,out info),"cache reset");
            var rect=new Win.Rect { Left=-1920,Top=0,Right=0,Bottom=1080 };
            Check(!DesktopGuard.CoversPointer(rect,300,500) && DesktopGuard.CoversPointer(rect,24,500),"monitor overlap");
            Console.WriteLine("DesktopGuardTests OK");
        }
        static void CursorSlotsTests(Art art) {
            int writes=0;
            var slots=new CursorSlots(delegate(int id,IntPtr p) { writes++;return Win.DestroyCursor(p); },delegate { return true; });
            var motion=new Motion(art);
            var options=new Settings();
            slots.RefreshHandles(delegate(int id) { return (IntPtr)id; });
            foreach(int id in new[]{32512,32649,32513,32514,32650,32648,32644,32645,32642,32643,32646,32515,32516}) {
                motion.Step(options,new V(),CursorSlots.Role(id),false,.02);
                Check(slots.Present(id,motion,options,0),"role "+id);
            }
            Check(slots.DirtyCount==13 && slots.Present(32516,motion,options,1) && writes==13,"multi-role");
            slots.RefreshHandles(delegate(int id) { return (IntPtr)(id==32516 ? 42 : id); });
            Check(slots.DirtyCount==12 && slots.Present(32516,motion,options,2) && writes==14,"external refresh");
            slots.RefreshHandles(delegate(int id) { return (IntPtr)(id+100); });
            Check(!slots.IsDirty,"new scheme refresh");
            Check(slots.Present(32516,motion,options,3) && writes==15 && slots.TryRestore(false) &&
                slots.DirtyCount==0,"restore dirty roles");
            var denied=MockSlots(delegate { return false; });
            Dirty(denied,art);
            Check(!denied.TryRestore(true) && denied.IsDirty && denied.DirtyCount==1,"restore denial");
            Console.WriteLine("CursorSlotsTests OK (13 roles)");
        }
        static void LifecycleTests(Art art) {
            var state=new ModeState();
            state.Session.Handle(0x11,IntPtr.Zero);
            Check(state.Paused && !state.Session.Stopping &&
                state.Status(WatchState.Ready,false,false).Reason==FallbackReason.SessionEnding,"reversible query");
            state.Session.Handle(0x16,IntPtr.Zero);
            Check(!state.Paused && state.Session.Rebuild && !state.Session.Stopping,"cancel shutdown");
            state.Session.Handle(Lifecycle.Lock,IntPtr.Zero);
            state.Session.Handle(Lifecycle.Suspend,IntPtr.Zero);
            state.Session.Handle(Lifecycle.Unlock,IntPtr.Zero);
            Check(state.Paused,"still suspended");
            state.Session.Handle(Lifecycle.Resume,IntPtr.Zero);
            Check(!state.Paused,"power resume");
            var slots=MockSlots(delegate { return true; });
            Dirty(slots,art);
            state.LayerFailed(3,slots);
            Check(!slots.IsDirty && state.LayerRetry.Due==4 && state.LayerRecovering && !state.Session.Stopping &&
                state.Status(WatchState.Ready,false,false).Reason==FallbackReason.LayerRecovering && state.PreferredMode==0,"layer failure");
            state.LayerPresented();
            Check(!state.LayerRecovering && state.LayerRetry.Due==0 &&
                state.Status(WatchState.Ready,false,false).EffectiveMode==0,"layer resumed");
            int writes=0,restores=0;
            var flaky=new CursorSlots(delegate(int id,IntPtr h) { return ++writes>1 && Win.DestroyCursor(h); },
                delegate { restores++;return true; });
            var settings=new Settings();
            var motion=new Motion(art);
            motion.Step(settings,new V(),"arrow",false,.01);
            Check(!state.PresentCursor(flaky,32512,motion,settings,4) && restores==1 && state.CursorRetry.Due==5 &&
                state.Status(WatchState.Ready,false,true).EffectiveMode==1 && !settings.Dirty &&
                settings.PreferredMode==0 && state.PreferredMode==0,"cursor failure preserves preference");
            Check(state.PresentCursor(flaky,32512,motion,settings,5) && state.CursorRetry.Due==0 &&
                flaky.TryRestore(false),"cursor automatic retry");
            state.Session.Handle(0x11,IntPtr.Zero);state.Session.Handle(0x16,new IntPtr(1));
            Check(state.Session.Stopping,"final shutdown");
            Check(Motion.ConstraintPasses(1)==6 && Motion.ConstraintPasses(100)==10,"rope adaptation");
            Console.WriteLine("LifecycleTests OK");
        }
        static void LayoutTests() {
            // No Show(), message loop, icon, real startup lookup, or Live instance.
            using(var form=new SettingsWindow(null,null)) {
                var status=new RuntimeStatus(1,0,1,FallbackReason.WatcherStarting,true);
                var startup=new StartupInfo { State=StartupState.DisabledByWindows };
                var options=new Settings { PreferredMode=1 };
                var work=new Rectangle(0,0,2560,1368);
                foreach(int dpi in new[]{96,120,144,144,168,192}) {
                    form.Sync(options,status,startup);
                    form.LayoutAt(dpi,work);
                    Control page=form.Controls[0];
                    Check(work.Contains(form.Bounds) && form.ClientSize.Width>=page.Width &&
                          form.ClientSize.Height>=page.Height,"layout fits "+dpi);
                    int sliders=0;
                    foreach(Control control in page.Controls) {
                        if(control is TrackBar) {
                            Check(control.Enabled==(sliders==1 || sliders==2),"fish mode sliders");
                            sliders++;
                        }
                    }
                    Check(sliders==4,"slider count");
                    options.PreferredMode=PointerMode.CatOnly;
                    form.Sync(options,new RuntimeStatus(2,3,3,FallbackReason.None,false),startup);
                    int boxes=0;
                    sliders=0;
                    foreach(Control control in page.Controls) {
                        var combo=control as ComboBox;
                        if(combo!=null) {
                            if(boxes==0)Check(combo.Text=="仅弹性黑猫","cat mode selected");
                            Check(combo.Enabled==(boxes!=2),"cat dropdowns");boxes++;
                        }
                        if(control is TrackBar) {
                            Check(control.Enabled==(sliders==0 || sliders==3),"cat sliders");sliders++;
                        }
                    }
                    Check(boxes==3,"dropdown count");
                    options.PreferredMode=1;
                    CheckText(page,dpi);
                    CheckFontsLive(page);
                    if(dpi==144)Console.WriteLine("150% 2560x1440 offline client {0}x{1}",page.Width,page.Height);
                }
                var left=new Rectangle(-1920,0,1920,1040);
                Check(left.Contains(SettingsWindow.Clamp(new Rectangle(2400,900,850,980),left)),"dual monitor clamp");
            }
            Console.WriteLine("LayoutTests OK (100-200%)");
        }
        static void CheckText(Control parent,int dpi) {
            foreach(Control control in parent.Controls) {
                Check(parent.ClientRectangle.Contains(control.Bounds),"layout bounds "+control.Text);
                if(control is Label || control is ButtonBase || control is ComboBox) {
                    var combo=control as ComboBox;
                    string text=combo==null ? control.Text : Tray.Modes[Array.IndexOf(Tray.ModeIds,PointerMode.CharmOnly)];
                    Size size=TextRenderer.MeasureText(text,control.Font,Size.Empty,
                        TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
                    int extra=combo!=null || control is CheckBox ? 32 : 10;
                    Check(size.Width+extra*dpi/96<=control.Width && size.Height<=control.Height,
                        "text clipping "+dpi+" "+text+" "+size+" in "+control.Size);
                }
                CheckText(control,dpi);
            }
        }
        static void CheckFontsLive(Control parent) {
            Check(parent.Font!=null && parent.Font.Height>0,"disposed font on "+parent.Name);
            foreach(Control control in parent.Controls) {
                Check(control.Font!=null && control.Font.Height>0,"disposed font on "+control.Text);
                IntPtr hfont=control.Font.ToHfont();
                Check(hfont!=IntPtr.Zero,"invalid hfont on "+control.Text);
                Win.DeleteObject(hfont);
                CheckFontsLive(control);
            }
        }
        static void DiagTests(string dir) {
            DiagLog.Start(dir,Application.ExecutablePath,"--startup");
            string first=File.ReadAllText(DiagLog.FileName);
            Check(first.Contains("exe="+Path.GetFileName(Application.ExecutablePath)) && !first.Contains(dir) &&
                !first.Contains(":\\"),"diag log omits full path");
            File.WriteAllText(DiagLog.FileName,new string('a',65530));
            DiagLog.Write("watcher ready ms=10");
            Check(File.Exists(DiagLog.FileName+".prev") && new FileInfo(DiagLog.FileName).Length<65536,"rotation");
            Console.WriteLine("DiagTests OK");
        }
    }
}
