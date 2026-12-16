using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace BlackCat {
    internal static class Demo {
        static readonly Color Light=Color.FromArgb(245,245,247),Dark=Color.FromArgb(24,26,32);
        static readonly string[] Labels = {"静止垂挂","向右甩动","急转微倾","点击扑食","猫爪与鱼骨"};
        static void Print(Graphics g, string text, float x, float y, float size, Color color) {
            using (Font font = new Font("Microsoft YaHei UI",size,FontStyle.Bold,GraphicsUnit.Pixel))
            using (Brush brush = new SolidBrush(color)) g.DrawString(text,font,brush,x,y);
        }
        static Motion Scene(Art art,Settings s,int index) {
            Motion m=new Motion(art);
            string role=index==4 ? "hand" : "arrow";
            if (index==2) s.Style=1;
            if (index==4) s.Charm=1;
            double dt=1.0/120;
            for (int i=0;i<156;i++) m.Step(s,new V(),role,false,dt);
            if (index==1)
                for (int i=1;i<=14;i++) m.Step(s,new V(.294*i*i,9*Math.Sin(i*.34)),role,false,dt);
            if (index==2) {
                for (int i=1;i<=22;i++) m.Step(s,new V(6*i,0),role,false,dt);
                for (int i=1;i<=27;i++) m.Step(s,new V(132-7*i,1.7*i),role,false,dt);
            }
            if (index==3)
                for (int i=0;i<12;i++) m.Step(s,new V(),role,true,dt);
            if (index==4)
                for (int i=1;i<=23;i++) m.Step(s,new V(-.064*i*i,0),role,false,dt);
            return m;
        }

        static Rectangle Content(Bitmap im) {
            Rectangle bounds=Rectangle.Empty;
            int l=im.Width,t=im.Height,r=-1,b=-1;
            for (int y=0;y<im.Height;y++) for (int x=0;x<im.Width;x++)
                if (im.GetPixel(x,y).A>0) { l=Math.Min(x,l); t=Math.Min(y,t); r=Math.Max(x,r); b=Math.Max(y,b); }
            if (l<=0 || t<=0 || r>=im.Width-1 || b>=im.Height-1 || r<l)
                throw new InvalidDataException("Offscreen or empty frame.");
            bounds=Rectangle.FromLTRB(l,t,r+1,b+1);
            return bounds;
        }

        static void Check(Motion m) {
            if ((m.Pendant.Map(m.Fish.Anchor)-m.Rope[Motion.N-1]).Length>1e-5)
                throw new Exception("Detached charm.");
            if (m.Cursor!=null && ((m.Head.Map(m.Cursor.Anchor)-m.Rope[0]).Length>1e-5 ||
                                    (m.Head.Map(m.Cursor.Hot)-m.Tip).Length>1e-5))
                throw new Exception("Cursor pivot mismatch.");
            V topLeft=m.WindowOrigin();
            foreach (V p in m.Rope) {
                V local=p-topLeft;
                if (!(local.X>0 && local.X<440 && local.Y>0 && local.Y<440))
                    throw new Exception("Invalid rope.");
            }
        }
        static void CheckPose(Pose p,V origin) {
            foreach (V corner in new V[] { p.Origin,p.Origin+p.X,p.Origin+p.Y,p.Origin+p.X+p.Y }) {
                V v=corner-origin;
                if (!(v.X>0 && v.X<440 && v.Y>0 && v.Y<440))
                    throw new Exception("Sprite outside 440 px surface.");
            }
        }
        static void Exercise(Art art) {
            Motion m=new Motion(art);
            Settings s=new Settings();
            string[] roles={"hand","arrow","wait","appstarting","ibeam","no","sizens","sizewe","sizenwse","sizenesw","sizeall"};
            for (int run=0;run<6;run++) {
                s.Mode=run/3; s.Style=run%3; s.Charm=run%2;
                s.CursorSize=96; s.CharmSize=72; s.Length=96; s.Strength=1.5; s.MaxStretch=2.2;
                for (int i=0;i<900;i++) {
                    double x=(i%180<90 ? -1920 : 3840)+450*Math.Sin(i*.1);
                    m.Step(s,new V(x,160*Math.Cos(i*.19)),roles[(i/60)%roles.Length],i%50<15,
                           i%48==0 ? .2 : 1.0/(i%2==0 ? 120 : 60));
                    Check(m);
                    CheckPose(m.Pendant,m.WindowOrigin());
                    if (m.Cursor!=null) CheckPose(m.Head,m.WindowOrigin());
                    if ((s.Mode==1)!=(m.Cursor==null)) throw new Exception("Mode mismatch.");
                }
            }
            m.Reset();
            art.SetCustom(Art.ReadCharm(Path.Combine(Settings.Home,"assets","sprites","fish_bone.png")));
            s=new Settings {Mode=1,Charm=2,Sparkles=false};
            m.Step(s,new V(20,20),"arrow",false,.01);
            m.Step(s,new V(23,20),"arrow",true,.01);
            if (m.Cursor!=null || m.Fish!=art["custom"] || m.Stars.Count!=0)
                throw new Exception("Custom charm-only mode mismatch.");
            Check(m);
            using (Bitmap b=new Bitmap(440,440,PixelFormat.Format32bppPArgb))
            using (Graphics g=Graphics.FromImage(b))
            using (Renderer renderer=new Renderer()) {
                renderer.Paint(g,m,s,m.WindowOrigin(),1);
                Content(b);
            }
        }

        static void Strip(Art art,Renderer renderer,string dir,int scale) {
            int w=166*scale,h=172*scale,top=scale==1 ? 44 : 66,margin=16;
            using (Bitmap page=new Bitmap(2*margin+5*w+4*6,top+2*h+margin,PixelFormat.Format32bppPArgb))
            using (Graphics g=Graphics.FromImage(page)) {
                g.Clear(Color.FromArgb(43,39,48));
                for (int i=0;i<5;i++) {
                    Settings s=new Settings();
                    Motion m=Scene(art,s,i);
                    Check(m);
                    int x=margin+i*(w+6);
                    float font=scale==1 ? 14 : 21;
                    Print(g,"0"+(i+1),x+7,(top-font)*.40f,font,Color.FromArgb(255,199,86));
                    Print(g,Labels[i],x+12+font*1.8f,(top-font)*.40f,font,Color.White);
                    using (Bitmap frame=new Bitmap(440*scale,440*scale,PixelFormat.Format32bppPArgb)) {
                        using (Graphics fg=Graphics.FromImage(frame))
                            renderer.Paint(fg,m,s,m.WindowOrigin(),scale);
                        Rectangle bounds=Content(frame);
                        if (bounds.Width>w-6 || bounds.Height>h-6) throw new Exception("Panel too small.");
                        for (int j=0;j<2;j++) {
                            int y=top+h*j;
                            using (Brush bg=new SolidBrush(j==0 ? Light : Dark)) g.FillRectangle(bg,x,y,w,h);
                            g.DrawImageUnscaled(frame,x+(w-bounds.Width)/2-bounds.Left,y+(h-bounds.Height)/2-bounds.Top);
                        }
                    }
                }
                page.SetResolution(96,96); // Stable PNG metadata on scaled desktops.
                page.Save(Path.Combine(dir,scale==1 ? "demo_1x.png" : "demo_strip.png"),ImageFormat.Png);
            }
        }

        static double Smooth(double x) {
            x=Math.Max(0,Math.Min(1,x));
            return x*x*(3-2*x);
        }
        public static void Frames(string dir) {
            Directory.CreateDirectory(dir);
            using (Art art=new Art())
            using (Renderer renderer=new Renderer())
            using (Bitmap frame=new Bitmap(384,260,PixelFormat.Format32bppPArgb))
            using (Graphics g=Graphics.FromImage(frame)) {
                Settings s=new Settings();
                Motion m=new Motion(art);
                frame.SetResolution(96,96);
                for (int i=-100;i<540;i++) {
                    double t=i*.01;
                    double x=80+194*Smooth((t-.44)/.36)-151*Smooth((t-1.76)/.4)
                        +125*Smooth((t-2.63)/.33)-168*Smooth((t-4.28)/.45);
                    double y=70+13*Math.Sin(2*Math.PI*t/5.4);
                    bool hand=t>=2.34 && t<4.15;
                    s.Charm=hand ? 1 : 0;
                    s.Style=hand ? 1 : 0;
                    m.Step(s,new V(x,y),hand ? "hand" : "arrow",
                        (t>1.04 && t<1.32) || (t>3.30 && t<3.60),.01);
                    Check(m);
                    if (i<0 || i%2!=0) continue;
                    g.Clear(Color.Transparent);
                    renderer.Paint(g,m,s,new V(),1);
                    frame.Save(Path.Combine(dir,(i/2).ToString("D3")+".png"),ImageFormat.Png);
                }
            }
        }

        public static void Run(string dir) {
            Directory.CreateDirectory(dir);
            using (Art art=new Art())
            using (Renderer renderer=new Renderer()) {
                Exercise(art);
                Strip(art,renderer,dir,1);
                Strip(art,renderer,dir,2);
            }
        }
    }
}
