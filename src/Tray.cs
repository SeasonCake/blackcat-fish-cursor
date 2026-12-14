using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace BlackCat {
    internal sealed class Tray : ApplicationContext {
        internal static readonly string[] Modes={"弹性黑猫 + 挂小鱼干","仅挂小鱼干（保留原生光标）","暂停"};
        internal static readonly string[] Styles={"果冻拉伸","Q弹微倾","随向旋转"};
        internal static readonly string[] Charms={"金黄小鱼干","迷你鱼骨头","浏览自定义 PNG…"};
        internal Settings Options=Settings.Load();
        readonly NotifyIcon icon=new NotifyIcon();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly Timer saveTimer=new Timer {Interval=350};
        readonly Control dispatcher=new Control();
        readonly Live live;
        readonly Icon mascot;
        ToolStripMenuItem[] modes,styles,charms;
        ToolStripMenuItem fx;
        SettingsWindow window;
        bool closing,warned;

        public Tray(Live runtime) {
            live=runtime;
            IntPtr hwnd=dispatcher.Handle;
            mascot=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            icon.Icon=mascot;
            menu.Font=new Font("Microsoft YaHei UI",9.5f);
            menu.ShowImageMargin=false; menu.ShowCheckMargin=true;
            menu.Items.Add("打开设置",null,delegate { ShowSettings(); });
            menu.Items.Add(new ToolStripSeparator());
            modes=Group(menu.Items,Modes,ChooseMode);
            menu.Items.Add(new ToolStripSeparator());
            styles=Group(Sub("弹性风格"),Styles,ChooseStyle);
            charms=Group(Sub("切换挂件"),Charms,ChooseCharm);
            fx=new ToolStripMenuItem("点击星光特效",null,delegate { Sparkles(!Options.Sparkles); });
            menu.Items.Add(fx);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("立即还原系统光标",null,delegate { Restore(); });
            menu.Items.Add("退出",null,delegate { ExitThread(); });
            icon.ContextMenuStrip=menu;
            icon.DoubleClick+=delegate { ShowSettings(); };
            saveTimer.Tick+=delegate { Save(); };
            live.Failed=delegate(Exception e) { Post(delegate { Program.Error(e); ExitThread(); }); };
            live.Paused=delegate { Post(delegate { ChooseMode(2); }); };
            if (Options.Charm==2) {
                try { live.Apply(Options,Art.ReadCharm(Options.CustomPng),false); }
                catch (Exception) {
                    Options.Charm=0;
                    MessageBox.Show("未能读取自定义挂件，已改用金黄小鱼干。请在设置中重新选择 PNG。","黑猫小鱼干");
                }
            }
            Refresh();
            icon.Visible=true;
            live.NativeMode=delegate(bool fault) { Post(delegate {
                ChooseMode(1);Save();
                if(fault) icon.ShowBalloonTip(3000,"已保留原生指针","弹性光标暂不可用，小鱼干继续运行。",ToolTipIcon.Info);
            }); };
            live.Quit=delegate { Post(delegate { ExitThread(); }); };
            live.Start(Options);
            Save();
        }
        void Post(Action callback) {
            if (!closing && dispatcher.IsHandleCreated) {
                try { dispatcher.BeginInvoke(callback); } catch (InvalidOperationException) {}
            }
        }
        ToolStripItemCollection Sub(string title) {
            ToolStripMenuItem parent=new ToolStripMenuItem(title);
            menu.Items.Add(parent);
            return parent.DropDownItems;
        }
        static ToolStripMenuItem[] Group(ToolStripItemCollection parent,string[] names,Action<int> choose) {
            var group=new ToolStripMenuItem[names.Length];
            for (int i=0;i<names.Length;i++) {
                int n=i;
                group[i]=new ToolStripMenuItem(names[i],null,delegate { choose(n); });
                parent.Add(group[i]);
            }
            return group;
        }
        internal void ChooseMode(int index) { Options.Mode=index; Change(); }
        internal void ChooseStyle(int index) { Options.Style=index; Change(); }
        internal void Sparkles(bool state) { Options.Sparkles=state; Change(); }
        internal void ChooseCharm(int index) {
            if (index!=2) { Options.Charm=index; Change(); return; }
            using (var dialog=new OpenFileDialog {Title="选择挂件",Filter="PNG 图片|*.png",RestoreDirectory=true}) {
                if (dialog.ShowDialog(window!=null && !window.IsDisposed && window.Visible ? window : null)==DialogResult.OK) {
                    try {
                        Sprite next=Art.ReadCharm(dialog.FileName);
                        Options.CustomPng=dialog.FileName;
                        Options.Charm=2;
                        Change(next);
                    } catch (Exception ex) {
                        MessageBox.Show("无法加载这张图片。\n"+ex.Message,"黑猫小鱼干");
                    }
                }
            }
            Refresh();
        }
        internal void Defaults() { Options=new Settings(); Change(); }
        internal void Restore() { Options.Mode=2; Change(null,true); }
        internal void Change(Sprite custom=null,bool restore=false) {
            live.Apply(Options,custom,restore);
            Refresh();
            saveTimer.Stop(); saveTimer.Start();
        }
        void Save() {
            saveTimer.Stop();
            try { Options.Save(); }
            catch (Exception e) {
                if (!warned) icon.ShowBalloonTip(4000,"设置未保存",e.Message,ToolTipIcon.Warning);
                warned=true;
            }
        }
        void Refresh() {
            for (int i=0;i<3;i++) {
                modes[i].Checked=Options.Mode==i;
                styles[i].Checked=Options.Style==i;
                charms[i].Checked=Options.Charm==i;
            }
            fx.Checked=Options.Sparkles;
            icon.Text="黑猫小鱼干 · "+Modes[Options.Mode];
            if (window!=null && !window.IsDisposed) window.Sync();
        }
        void ShowSettings() {
            if (window==null || window.IsDisposed) window=new SettingsWindow(this,mascot);
            window.Sync(); window.Show(); window.WindowState=FormWindowState.Normal; window.Activate();
        }
        protected override void ExitThreadCore() {
            live.Stop();
            base.ExitThreadCore();
        }
        protected override void Dispose(bool disposing) {
            if (disposing && !closing) {
                closing=true; live.Stop(); Save();
                icon.Visible=false;
                if (window!=null) window.Dispose();
                icon.Dispose(); mascot.Dispose(); menu.Dispose(); dispatcher.Dispose(); saveTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class SettingsWindow : Form {
        readonly Tray tray;
        readonly ComboBox mode,style,charm;
        readonly TrackBar[] bars=new TrackBar[4];
        readonly Label[] values=new Label[4];
        readonly CheckBox stars;
        readonly Bitmap bannerLogo;
        readonly Color ink=Color.FromArgb(41,36,43);
        bool syncing;
        public SettingsWindow(Tray owner,Icon mascot) {
            tray=owner;
            SuspendLayout();
            Text="黑猫小鱼干 · 设置"; Icon=mascot;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
            BackColor=Color.FromArgb(250,249,247); ForeColor=ink;
            Font=new Font("Microsoft YaHei UI",10f);
            ClientSize=new Size(486,555);
            Panel banner=new Panel {BackColor=ink,Bounds=new Rectangle(0,0,486,84)};
            Controls.Add(banner);
            var logo=new PictureBox {Bounds=new Rectangle(21,10,64,64),SizeMode=PictureBoxSizeMode.Zoom};
            using (Image original=Image.FromFile(Path.Combine(Settings.Home,"assets","sprites","person.png")))
                bannerLogo=new Bitmap(original);
            logo.Image=bannerLogo;
            banner.Controls.Add(logo);
            banner.Controls.Add(new Label {Text="黑猫 × 小鱼干",ForeColor=Color.White,
                Font=new Font(Font.FontFamily,15,FontStyle.Bold),Bounds=new Rectangle(99,10,300,34)});
            banner.Controls.Add(new Label {Text="调整即时生效，关闭窗口后继续在托盘运行。",ForeColor=Color.FromArgb(255,204,113),
                Font=new Font(Font.FontFamily,9),Bounds=new Rectangle(101,46,376,26)});
            mode=Choice("模式",105,Tray.Modes,tray.ChooseMode);
            style=Choice("弹性风格",150,Tray.Styles,tray.ChooseStyle);
            charm=Choice("挂件",195,Tray.Charms,tray.ChooseCharm);
            string[] titles={"光标大小","挂件大小","绳子长度","弹性强度"};
            int[] min={36,28,24,0},max={96,72,96,15};
            for (int i=0;i<4;i++) {
                int y=250+i*44;
                Caption(titles[i],24,y,102);
                values[i]=Caption("",386,y,76);
                values[i].TextAlign=ContentAlignment.MiddleRight;
                var bar=new TrackBar {Minimum=min[i],Maximum=max[i],TickStyle=TickStyle.None,
                    AutoSize=false,Bounds=new Rectangle(125,y+2,262,33),SmallChange=1,LargeChange=3};
                bars[i]=bar; Controls.Add(bar); bar.ValueChanged+=Slide;
            }
            stars=new CheckBox {Text="点击星光特效",AutoSize=true,Location=new Point(28,437)};
            stars.CheckedChanged+=delegate { if (!syncing) tray.Sparkles(stars.Checked); };
            Controls.Add(stars);
            ActionButton("恢复默认参数",22,131,tray.Defaults,false);
            ActionButton("立即还原系统光标",160,168,tray.Restore,false);
            ActionButton("隐藏到托盘",335,129,Hide,true);
            AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
            ResumeLayout(true);
        }

        Label Caption(string text,int x,int y,int width) {
            var label=new Label {Text=text,Bounds=new Rectangle(x,y,width,30),TextAlign=ContentAlignment.MiddleLeft};
            Controls.Add(label); return label;
        }
        ComboBox Choice(string caption,int y,string[] names,Action<int> choose) {
            Caption(caption,24,y,102);
            var box=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(130,y,332,32)};
            box.Items.AddRange(names);
            box.SelectionChangeCommitted+=delegate { if (!syncing) choose(box.SelectedIndex); };
            Controls.Add(box); return box;
        }
        void ActionButton(string title,int x,int width,Action fn,bool primary) {
            var b=new Button {Text=title,Bounds=new Rectangle(x,490,width,42),FlatStyle=FlatStyle.Flat,
                BackColor=primary ? Color.FromArgb(255,196,80) : Color.White};
            b.FlatAppearance.BorderColor=primary ? b.BackColor : Color.FromArgb(219,214,208);
            b.Click+=delegate { fn(); }; Controls.Add(b);
        }
        void Slide(object sender,EventArgs e) {
            if (syncing) return;
            Settings s=tray.Options;
            s.CursorSize=bars[0].Value; s.CharmSize=bars[1].Value;
            s.Length=bars[2].Value; s.Strength=bars[3].Value*.1;
            tray.Change();
        }
        public void Sync() {
            syncing=true;
            Settings s=tray.Options;
            mode.SelectedIndex=s.Mode; style.SelectedIndex=s.Style; charm.SelectedIndex=s.Charm;
            style.Enabled=s.Mode==0; stars.Checked=s.Sparkles;
            bars[0].Value=s.CursorSize; bars[1].Value=s.CharmSize;
            bars[2].Value=s.Length; bars[3].Value=(int)Math.Round(s.Strength*10);
            for (int i=0;i<4;i++) values[i].Text=i==3 ? s.Strength.ToString("0.0") : bars[i].Value+" px";
            syncing=false;
        }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            if (e.CloseReason==CloseReason.UserClosing) {
                e.Cancel=true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing) {
            if (disposing && bannerLogo!=null) bannerLogo.Dispose();
            base.Dispose(disposing);
        }
    }
}
