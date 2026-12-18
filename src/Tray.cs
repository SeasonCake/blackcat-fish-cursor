using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace BlackCat {
    internal sealed class TrayWindow : NativeWindow, IDisposable {
        readonly int taskbar=Win.RegisterWindowMessage("TaskbarCreated");
        readonly Action refresh;
        readonly Live live;
        public TrayWindow(Live host,Action reassert) {
            live=host;refresh=reassert;
            // A hidden top-level window receives Explorer's broadcast. HWND_MESSAGE does not.
            CreateHandle(new CreateParams { Style=unchecked((int)0x80000000),ExStyle=0x80 });
        }
        protected override void WndProc(ref Message m) {
            if((taskbar!=0 && m.Msg==taskbar) || m.Msg==0x2e0 || m.Msg==Lifecycle.Display)refresh();
            if(m.Msg==Lifecycle.QueryEnd || m.Msg==Lifecycle.End) {
                live.Notify(m.Msg,m.WParam);
                if(m.Msg==Lifecycle.QueryEnd) { m.Result=new IntPtr(1);return; }
            }
            base.WndProc(ref m);
        }
        public void Dispose() { DestroyHandle(); }
    }

    internal sealed class Tray : ApplicationContext {
        internal static readonly string[] Modes={"弹性黑猫 + 挂小鱼干","仅弹性黑猫","仅挂小鱼干（保留原生光标）","暂停"};
        internal static readonly int[] ModeIds={PointerMode.Combined,PointerMode.CatOnly,PointerMode.CharmOnly,PointerMode.Paused};
        internal static readonly string[] Styles={"果冻拉伸","Q弹微倾","随向旋转"};
        internal static readonly string[] Charms={"金黄小鱼干","迷你鱼骨头","浏览自定义 PNG…"};
        internal Settings Options;
        readonly NotifyIcon icon=new NotifyIcon();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly Timer saveTimer=new Timer(),refreshTimer=new Timer { Interval=400 },boot=new Timer { Interval=2000 };
        readonly Control dispatcher=new Control();
        readonly Live live;
        readonly Icon mascot;
        readonly TrayWindow listener;
        readonly StartupManager startup=new StartupManager();
        readonly ToolStripMenuItem[] modes,styles,charms;
        readonly ToolStripMenuItem fx,header,login,retry,styleMenu,charmMenu;
        readonly Font menuFont=new Font("Microsoft YaHei UI",9.5f),bold=new Font("Microsoft YaHei UI",9.5f,FontStyle.Bold);
        SettingsWindow window;
        volatile bool closing;
        bool fallback;
        long epoch;
        RuntimeStatus status;
        StartupInfo startupInfo=new StartupInfo();

        public Tray(Live runtime,bool quietLaunch,Settings initial=null) {
            live=runtime;
            Options=initial ?? Settings.Load();
            IntPtr hwnd=dispatcher.Handle;
            DiagLog.Write("settings "+Options.Loaded);
            mascot=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            icon.Icon=mascot;
            menu.Font=menuFont;
            menu.ShowImageMargin=false;menu.ShowCheckMargin=true;
            header=new ToolStripMenuItem { Enabled=false };
            menu.Items.Add(header);
            menu.Items.Add("打开设置",null,delegate { ShowSettings(); }).Font=bold;
            menu.Items.Add(new ToolStripSeparator());
            modes=Group(menu.Items,Modes,ChooseMode);
            menu.Items.Add(new ToolStripSeparator());
            styleMenu=Sub("弹性风格");
            charmMenu=Sub("切换挂件");
            styles=Group(styleMenu.DropDownItems,Styles,ChooseStyle);
            charms=Group(charmMenu.DropDownItems,Charms,ChooseCharm);
            fx=new ToolStripMenuItem("点击星光特效",null,delegate { Sparkles(!Options.Sparkles); });
            menu.Items.Add(fx);
            menu.Items.Add(new ToolStripSeparator());
            login=new ToolStripMenuItem("开机自动启动",null,delegate { ToggleStartup(false); });
            menu.Items.Add(login);
            retry=new ToolStripMenuItem("重新尝试弹性模式",null,delegate { Retry(); });
            menu.Items.Add(retry);
            menu.Items.Add("立即还原系统光标",null,delegate { Restore(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出",null,delegate { ExitThread(); });
            menu.Opening+=delegate { CheckStartup(); };
            icon.ContextMenuStrip=menu;
            icon.MouseUp+=delegate(object sender,MouseEventArgs e) { if(e.Button==MouseButtons.Left)ShowSettings(); };
            icon.MouseDoubleClick+=delegate(object sender,MouseEventArgs e) { if(e.Button==MouseButtons.Left)ShowSettings(); };
            saveTimer.Tick+=delegate { Save(); };
            refreshTimer.Tick+=delegate { refreshTimer.Stop();Reassert(); };
            listener=new TrayWindow(live,delegate { refreshTimer.Stop();refreshTimer.Start(); });
            // Explorer may not exist yet at logon. Visible alone only describes
            // the managed icon, so retry registration once when the shell is ready.
            bool waitingForShell=quietLaunch || !ShellReady();
            boot.Tick+=delegate {
                if(!ShellReady())waitingForShell=true;
                else if(waitingForShell || !icon.Visible) { Reassert();waitingForShell=false; }
                if(boot.Interval==2000)boot.Interval=4000;else boot.Stop();
            };
            live.Failed=delegate(Exception e) { Post(delegate { Program.Error(e);ExitThread(); }); };
            live.Changed=delegate(RuntimeStatus value) { Post(delegate {
                if(!value.Accepts(epoch))return;
                epoch=value.Epoch;status=value;Refresh();
            }); };
            live.NativeRequested=delegate(long version) { Post(delegate {
                if(version<epoch)return;
                epoch=version;Options.PreferredMode=1;Options.MarkDirty();Save();
            }); };
            live.ShowSettings=delegate { Post(delegate { Reassert();ShowSettings();live.AcknowledgeShow(); }); };
            live.Quit=delegate { Post(delegate { ExitThread(); }); };
            Sprite sprite=Art.LoadCharm(Options,out fallback);
            startupInfo=startup.Inspect();
            epoch=live.Apply(Options,sprite,fallback,Intent.Select);
            Refresh();
            icon.Visible=true;boot.Start();
            if(Options.Dirty) {
                Tip("设置未保存","请检查目录的写入权限，程序将自动重试。");
                saveTimer.Interval=3000;saveTimer.Start();
            } else if(fallback && PointerMode.HasCharm(Options.PreferredMode))Tip("暂用金黄小鱼干","自定义 PNG 暂时无法读取，已保留原路径。可在设置中重试。");
            live.Start();
        }
        void Tip(string title,string text) {
            icon.ShowBalloonTip(4000,title,text,ToolTipIcon.Info);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr FindWindow(string className,string title);
        static bool ShellReady() { return FindWindow("Shell_TrayWnd",null)!=IntPtr.Zero; }
        void Reassert() {
            if(closing)return;
            icon.Visible=false;icon.Visible=true;
        }
        void Post(Action callback) {
            if(closing || !dispatcher.IsHandleCreated)return;
            try { dispatcher.BeginInvoke((Action)delegate { if(!closing)callback(); }); }
            catch(InvalidOperationException) {}
        }
        ToolStripMenuItem Sub(string title) {
            var parent=new ToolStripMenuItem(title);
            menu.Items.Add(parent);
            return parent;
        }
        static ToolStripMenuItem[] Group(ToolStripItemCollection parent,string[] names,Action<int> choose) {
            var group=new ToolStripMenuItem[names.Length];
            for(int i=0;i<names.Length;i++) {
                int n=i;
                group[i]=new ToolStripMenuItem(names[i],null,delegate { choose(n); });
                parent.Add(group[i]);
            }
            return group;
        }
        internal void CheckStartup() {
            startupInfo=startup.Inspect();
            Refresh();
        }
        internal void ToggleStartup(bool repair) {
            try {
                var current=startup.Inspect();
                if(current.State==StartupState.DisabledByWindows)
                    Tip("Windows 已禁用自启","请在任务管理器的「启动应用」中启用黑猫小鱼干。");
                else if(current.State==StartupState.EnabledCurrent && !repair)startup.Disable();
                else startup.Enable();
            } catch(Exception) { Tip("无法更新自启","请检查启动文件夹的写入权限。"); }
            CheckStartup();
        }
        internal void ChooseMode(int index) {
            int selected=ModeIds[index];
            bool dirty=Options.PreferredMode!=selected;
            Options.PreferredMode=selected;
            Apply(Intent.Select,null,dirty);
        }
        internal void ChooseStyle(int index) {
            if(index==Options.Style)return;
            Options.Style=index;Change();
        }
        internal void Sparkles(bool state) { Options.Sparkles=state;Change(); }
        internal void ChooseCharm(int index) {
            if(index!=2) {
                if(index==Options.Charm)return;
                Options.Charm=index;fallback=false;Change();return;
            }
            using(var dialog=new OpenFileDialog { Title="选择挂件",Filter="PNG 图片|*.png",RestoreDirectory=true }) {
                if(dialog.ShowDialog(window!=null && !window.IsDisposed && window.Visible ? window : null)==DialogResult.OK) {
                    try {
                        Sprite next=Art.ReadCharm(dialog.FileName);
                        Options.CustomPng=dialog.FileName;
                        Options.Charm=2;fallback=false;
                        Apply(Intent.Update,next,true);
                    } catch(Exception ex) {
                        MessageBox.Show("无法加载这张图片。\n"+ex.Message,"黑猫小鱼干");
                    }
                }
            }
            Refresh();
        }
        internal void Defaults() { Options.ResetEffects();Apply(Intent.Update,null,true); }
        internal void Restore() { Apply(Intent.Pause,null,false); }
        internal void Retry() {
            Sprite custom=fallback ? Art.LoadCharm(Options,out fallback) : null;
            Apply(Intent.Retry,custom,false);
        }
        internal void Change() { Apply(Intent.Update,null,true); }
        void Apply(Intent intent,Sprite sprite,bool dirty) {
            epoch=live.Apply(Options,sprite,fallback,intent);
            if(dirty) {
                Options.MarkDirty();
                saveTimer.Stop();saveTimer.Interval=350;saveTimer.Start();
            }
            Refresh();
        }
        void Save() {
            saveTimer.Stop();
            bool warn=Options.Saved!=SaveStatus.Failed;
            if(Options.Dirty && !Options.Save() && !closing) {
                if(warn)Tip("设置未保存","请检查目录的写入权限，程序将自动重试。");
                saveTimer.Interval=3000;saveTimer.Start();
            }
            if(!closing)Refresh();
        }
        internal static string SaveText(Settings options) {
            if(options.Saved==SaveStatus.Pending)return "保存中…";
            if(options.Saved==SaveStatus.Failed)return "保存失败（将重试）";
            if(options.Loaded==LoadStatus.Backup)return "配置已从备份恢复";
            if(options.Loaded==LoadStatus.Damaged)return "配置损坏，暂用默认参数";
            if(options.Loaded==LoadStatus.Defaults)return "使用默认参数";
            return "已自动保存";
        }
        void Refresh() {
            for(int i=0;i<modes.Length;i++)modes[i].Checked=Options.PreferredMode==ModeIds[i];
            styleMenu.Enabled=PointerMode.HasCat(Options.PreferredMode);
            charmMenu.Enabled=Options.PreferredMode!=PointerMode.CatOnly;
            for(int i=0;i<styles.Length;i++)styles[i].Checked=Options.Style==i;
            for(int i=0;i<charms.Length;i++)charms[i].Checked=Options.Charm==i;
            fx.Checked=Options.Sparkles;
            login.Checked=startupInfo.State==StartupState.EnabledCurrent || startupInfo.State==StartupState.EnabledOtherPath;
            login.ToolTipText=startupInfo.State==StartupState.EnabledOtherPath ? "点击修复自启路径  "+startupInfo.Target :
                startupInfo.State==StartupState.DisabledByWindows ? "请在任务管理器中启用" : "";
            retry.Visible=status!=null && status.Retry;
            string text=status==null ? "正在启动" : status.Text;
            header.Text="● "+text;
            string tip="黑猫小鱼干 · "+text;
            icon.Text=tip.Substring(0,Math.Min(63,tip.Length));
            if(window!=null && !window.IsDisposed)window.Sync(Options,status,startupInfo);
        }
        void ShowSettings() {
            if(window==null || window.IsDisposed)window=new SettingsWindow(this,mascot);
            CheckStartup();
            if(window.WindowState==FormWindowState.Minimized)window.WindowState=FormWindowState.Normal;
            if(!window.Visible)window.Show();
            window.FitScreen();window.BringToFront();window.Activate();
            Win.SetForegroundWindow(window.Handle);
        }
        protected override void ExitThreadCore() {
            live.Stop();base.ExitThreadCore();
        }
        protected override void Dispose(bool disposing) {
            if(disposing && !closing) {
                closing=true;live.Stop();
                if(Options.Dirty)Save();
                icon.Visible=false;
                if(window!=null)window.Dispose();
                listener.Dispose();refreshTimer.Dispose();boot.Dispose();saveTimer.Dispose();
                icon.Dispose();mascot.Dispose();menu.Dispose();dispatcher.Dispose();
                menuFont.Dispose();bold.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class SettingsWindow : Form {
        readonly Tray tray;
        readonly Panel page=new Panel();
        readonly ComboBox mode,style,charm;
        readonly TrackBar[] bars=new TrackBar[4];
        readonly Label[] values=new Label[4],titles=new Label[4];
        readonly CheckBox stars,login;
        readonly Label status,saved,note,heading,subtitle,styleLabel,charmLabel;
        readonly Button retry,repair;
        readonly LinkLabel log;
        readonly ToolTip hints=new ToolTip();
        readonly Bitmap bannerLogo;
        readonly Color ink=Color.FromArgb(41,36,43);
        readonly System.Collections.Generic.Dictionary<Control,Rectangle> layout=
            new System.Collections.Generic.Dictionary<Control,Rectangle>();
        Font normal,small,large;
        int fontDpi;
        bool syncing,repairNeeded;
        const int Wide=568,Tall=622;

        public SettingsWindow(Tray owner,Icon mascot) {
            tray=owner;
            SuspendLayout();
            Text="黑猫小鱼干 · 设置";Icon=mascot;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
            BackColor=Color.FromArgb(250,249,247);ForeColor=ink;
            AutoScaleMode=AutoScaleMode.None;
            AutoScroll=true;
            ClientSize=new Size(Wide,Tall);
            page.BackColor=BackColor;page.ForeColor=ForeColor;
            page.Size=ClientSize;Controls.Add(page);
            var banner=Place(new Panel { BackColor=ink },0,0,Wide,80);
            using(Image original=Image.FromFile(Path.Combine(Settings.Home,"assets","sprites","person.png")))
                bannerLogo=new Bitmap(original);
            Place(new PictureBox { Image=bannerLogo,SizeMode=PictureBoxSizeMode.Zoom },20,8,64,64,banner);
            heading=Caption("黑猫 × 小鱼干",98,7,410,36,banner);
            heading.ForeColor=Color.White;
            subtitle=Caption("调整即时生效，关闭窗口后继续在托盘运行。",100,43,445,26,banner);
            subtitle.ForeColor=Color.FromArgb(255,204,113);
            var strip=Place(new Panel { BackColor=Color.FromArgb(255,241,211) },0,80,Wide,58);
            status=Caption("",24,3,405,28,strip);
            saved=Caption("",25,29,404,24,strip);
            saved.ForeColor=Color.FromArgb(102,80,63);
            retry=ActionButton("立即重试",436,11,108,36,delegate { tray.Retry(); },false,strip);
            Caption("模式",24,154,112);
            mode=Choice(154,Tray.Modes,delegate(int n) { tray.ChooseMode(n); });
            styleLabel=Caption("弹性风格",24,195,112);
            style=Choice(195,Tray.Styles,delegate(int n) { tray.ChooseStyle(n); });
            charmLabel=Caption("挂件",24,236,112);
            charm=Choice(236,Tray.Charms,delegate(int n) { tray.ChooseCharm(n); });

            string[] names={"光标大小","挂件大小","绳子长度","弹性强度"};
            int[] min={36,28,24,0},max={96,72,96,15};
            for(int i=0;i<4;i++) {
                int y=278+i*39;
                titles[i]=Caption(names[i],24,y,114);
                values[i]=Caption("",459,y,85);
                values[i].TextAlign=ContentAlignment.MiddleRight;
                bars[i]=Place(new TrackBar { Minimum=min[i],Maximum=max[i],TickStyle=TickStyle.None,
                    AutoSize=false,SmallChange=1,LargeChange=3 },139,y+1,314,32);
                bars[i].ValueChanged+=Slide;
            }
            stars=Place(new CheckBox { Text="点击星光特效" },25,434,232,34);
            stars.CheckedChanged+=delegate { if(!syncing)tray.Sparkles(stars.Checked); };
            login=Place(new CheckBox { Text="开机自动启动",AutoCheck=false },291,434,245,34);
            login.Click+=delegate { tray.ToggleStartup(false); };
            note=Caption("",24,474,382,34);
            note.AutoEllipsis=true;note.ForeColor=Color.FromArgb(94,84,83);
            repair=ActionButton("修复自启路径",408,474,136,34,delegate { tray.ToggleStartup(true); },false);
            Link("托盘图标设置",24,delegate { Open("ms-settings:taskbar"); });
            log=Link("诊断日志",174,delegate { Open(DiagLog.FileName); });
            ActionButton("恢复默认参数",24,558,151,42,delegate { tray.Defaults(); },false);
            ActionButton("立即还原系统光标",187,558,191,42,delegate { tray.Restore(); },false);
            ActionButton("隐藏到托盘",390,558,154,42,Hide,true);
            ResumeLayout(true);
            Activated+=delegate { tray.CheckStartup(); };
        }

        T Place<T>(T child,int x,int y,int w,int h,Control parent=null) where T:Control {
            layout[child]=child.Bounds=new Rectangle(x,y,w,h);
            (parent ?? page).Controls.Add(child);
            return child;
        }
        Label Caption(string text,int x,int y,int width,int height=30,Control parent=null) {
            return Place(new Label { Text=text,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false },
                x,y,width,height,parent);
        }
        ComboBox Choice(int y,string[] names,Action<int> choose) {
            var box=Place(new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList },144,y,400,32);
            box.Items.AddRange(names);
            box.SelectionChangeCommitted+=delegate { if(!syncing)choose(box.SelectedIndex); };
            return box;
        }
        Button ActionButton(string title,int x,int y,int width,int height,Action fn,bool primary,Control parent=null) {
            var b=Place(new Button { Text=title,FlatStyle=FlatStyle.Flat,
                BackColor=primary ? Color.FromArgb(255,196,80) : Color.White },x,y,width,height,parent);
            b.FlatAppearance.BorderColor=primary ? b.BackColor : Color.FromArgb(219,214,208);
            b.Click+=delegate { fn(); };return b;
        }
        LinkLabel Link(string text,int x,Action click) {
            var link=Place(new LinkLabel { Text=text,LinkColor=Color.FromArgb(105,74,48),
                LinkBehavior=LinkBehavior.HoverUnderline,TextAlign=ContentAlignment.MiddleLeft },x,513,140,32);
            link.LinkClicked+=delegate { click(); };return link;
        }
        void Open(string path) {
            try { using(Process.Start(new ProcessStartInfo(path) { UseShellExecute=true })) {} }
            catch(Exception) { MessageBox.Show(this,"无法打开，请检查系统设置或日志文件。","黑猫小鱼干"); }
        }
        void Slide(object sender,EventArgs e) {
            if(syncing)return;
            Settings s=tray.Options;
            s.CursorSize=bars[0].Value;s.CharmSize=bars[1].Value;
            s.Length=bars[2].Value;s.Strength=bars[3].Value*.1;
            tray.Change();
        }
        internal void Sync(Settings s,RuntimeStatus current,StartupInfo startup) {
            syncing=true;
            try {
                mode.SelectedIndex=Array.IndexOf(Tray.ModeIds,s.PreferredMode);style.SelectedIndex=s.Style;charm.SelectedIndex=s.Charm;
                style.Enabled=styleLabel.Enabled=PointerMode.HasCat(s.PreferredMode);
                charm.Enabled=charmLabel.Enabled=s.PreferredMode!=PointerMode.CatOnly;
                stars.Checked=s.Sparkles;
                bars[0].Value=s.CursorSize;bars[1].Value=s.CharmSize;
                bars[2].Value=s.Length;bars[3].Value=(int)Math.Round(s.Strength*10);
                for(int i=0;i<4;i++) {
                    values[i].Text=i==3 ? s.Strength.ToString("0.0") : bars[i].Value+" px";
                    bars[i].Enabled=values[i].Enabled=titles[i].Enabled=(i==1 || i==2) ? charm.Enabled : style.Enabled;
                }
                status.Text="● "+(current==null ? "正在启动" : current.Text);
                saved.Text=Tray.SaveText(s);
                retry.Visible=current!=null && current.Retry;
                login.Checked=startup.State==StartupState.EnabledCurrent || startup.State==StartupState.EnabledOtherPath;
                repair.Visible=repairNeeded=startup.State==StartupState.EnabledOtherPath;
                switch(startup.State) {
                    case StartupState.DisabledByWindows: note.Text="Windows 已禁用，请到任务管理器的「启动应用」中启用。";break;
                    case StartupState.EnabledOtherPath: note.Text="自启路径需更新  "+startup.Target;break;
                    case StartupState.EnabledCurrent: note.Text="登录 Windows 时自动启动，已有实例时保持安静。";break;
                    case StartupState.Unavailable: note.Text="无法读取自启状态，请检查权限。";break;
                    default: note.Text="登录 Windows 时不自动启动。";break;
                }
                note.Width=(int)Math.Round((repairNeeded ? 382 : 520)*page.Width/(double)Wide);
                hints.SetToolTip(note,note.Text);
                log.Enabled=File.Exists(DiagLog.FileName);
            } finally { syncing=false; }
        }

        // Recompute from 96-DPI bounds, never from the last monitor's rounded pixels.
        internal static Rectangle Clamp(Rectangle window,Rectangle area) {
            window.Width=Math.Min(window.Width,area.Width);
            window.Height=Math.Min(window.Height,area.Height);
            window.X=Math.Max(area.Left,Math.Min(window.Left,area.Right-window.Width));
            window.Y=Math.Max(area.Top,Math.Min(window.Top,area.Bottom-window.Height));
            return window;
        }
        internal void LayoutAt(int dpi,Rectangle area) {
            float scale=dpi/96f;
            SuspendLayout();page.SuspendLayout();
            Font prior=null,priorSmall=null,priorLarge=null;
            if(dpi!=fontDpi || normal==null) {
                prior=normal;priorSmall=small;priorLarge=large;
                normal=new Font("Microsoft YaHei UI",14*scale,GraphicsUnit.Pixel);
                small=new Font("Microsoft YaHei UI",13*scale,GraphicsUnit.Pixel);
                large=new Font("Microsoft YaHei UI",21*scale,FontStyle.Bold,GraphicsUnit.Pixel);
                page.Font=normal;heading.Font=large;subtitle.Font=saved.Font=note.Font=small;
                fontDpi=dpi;
            }
            AutoScrollPosition=Point.Empty;
            foreach(var pair in layout) {
                Rectangle r=pair.Value;
                pair.Key.Bounds=Rectangle.Round(new RectangleF(r.X*scale,r.Y*scale,r.Width*scale,r.Height*scale));
            }
            page.Size=new Size((int)Math.Round(Wide*scale),(int)Math.Round(Tall*scale));
            if(!repairNeeded)note.Width=(int)Math.Round(520*scale);
            ClientSize=page.Size;
            Rectangle target=Bounds;
            if(target.Height>area.Height)target.Width+=(int)Math.Ceiling(20*scale);
            Bounds=Clamp(target,area);
            page.ResumeLayout(true);ResumeLayout(true);
            DisposeFonts(prior,priorSmall,priorLarge);
        }
        public void FitScreen() {
            if(!IsHandleCreated || WindowState!=FormWindowState.Normal)return;
            int dpi;
            try { dpi=(int)GetDpiForWindow(Handle); }
            catch(EntryPointNotFoundException) { using(var g=CreateGraphics())dpi=(int)g.DpiX; }
            LayoutAt(dpi>0 ? dpi : 96,Screen.FromControl(this).WorkingArea);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);
        protected override void OnLoad(EventArgs e) { base.OnLoad(e);FitScreen(); }
        protected override void WndProc(ref Message m) {
            base.WndProc(ref m);
            if((m.Msg==0x2e0 || m.Msg==Lifecycle.Display) && IsHandleCreated && !IsDisposed)
                BeginInvoke((Action)delegate { if(!IsDisposed)FitScreen(); });
        }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            if(e.CloseReason==CloseReason.UserClosing) { e.Cancel=true;Hide();return; }
            base.OnFormClosing(e);
        }
        static void DisposeFonts(params Font[] fonts) {
            foreach(Font font in fonts)if(font!=null)font.Dispose();
        }
        protected override void Dispose(bool disposing) {
            base.Dispose(disposing);
            if(disposing) {
                if(bannerLogo!=null)bannerLogo.Dispose();
                hints.Dispose();DisposeFonts(normal,small,large);
            }
        }
    }
}
