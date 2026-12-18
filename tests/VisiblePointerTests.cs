// Offline. The test never changes a system cursor or opens a visible window.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
namespace BlackCat {
    internal static class VisiblePointerTests {
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h,out PointerFrame.IconInfo info);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr icon,int w,int h,int step,IntPtr brush,int flags);
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int flags);
        static void Check(bool ok,string name) {if(!ok)throw new Exception(name);}
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        static bool bad; static int frames;
        static double worst;
        static int maxdelta;
        static void Render(Motion m,Settings s,Renderer renderer,Graphics sheet,int k) {
            IntPtr h=PointerFrame.Create(m,s);
            try {
                var r=PointerFrame.Bounds(m);
                PointerFrame.IconInfo info;
                Check(GetIconInfo(h,out info),"GetIconInfo");
                try {
                    Check(info.icon==0 && info.hx==-r.Left && info.hy==-r.Top,"wrong native hotspot");
                    Check((m.Head.Map(m.Cursor.Hot)-m.Tip).Length<.00001,"motion lost hotspot");
                } finally { Win.DeleteObject(info.color);Win.DeleteObject(info.mask); }
                if(sheet==null)return;
                using(var original=new Bitmap(440,440,PixelFormat.Format32bppPArgb))
                using(var actual=new Bitmap(440,440,PixelFormat.Format32bppPArgb)) {
                    var o=m.WindowOrigin();
                    var bg=k%2==0?Color.FromArgb(245,245,247):Color.FromArgb(24,26,32);
                    using(var g=Graphics.FromImage(original)) {g.Clear(bg);renderer.Paint(g,m,s,o,1);}
                    using(var g=Graphics.FromImage(actual)){
                        g.Clear(bg);renderer.Paint(g,m,s,o,1,false);
                    }
                    var dibHeader=new Win.Dib {size=40,width=440,height=-440,planes=1,bits=32};
                    var dc=Win.CreateCompatibleDC(IntPtr.Zero);
                    IntPtr bits;
                    var dib=Win.CreateDIBSection(dc,ref dibHeader,0,out bits,IntPtr.Zero,0);
                    var prev=Win.SelectObject(dc,dib);
                    try {
                        using(var target=new Bitmap(440,440,440*4,PixelFormat.Format32bppPArgb,bits))
                        using(var g=Graphics.FromImage(target)){
                            g.Clear(bg); renderer.Paint(g,m,s,o,1,false); g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
                            Check(DrawIconEx(dc,(int)(m.Tip.X-o.X)+r.X,(int)(m.Tip.Y-o.Y)+r.Y,h,r.Width,r.Height,0,IntPtr.Zero,3),"drawing native cursor");
                            GdiFlush();
                            using(var dst=Graphics.FromImage(actual))dst.DrawImageUnscaled(target,0,0);
                        }
                    }finally{Win.SelectObject(dc,prev);Win.DeleteObject(dib);Win.DeleteDC(dc);}
                    int changed=0,n=0;long sum=0;
                    for(int y=0;y<440;y++)for(int x=0;x<440;x++) {
                        Color a=original.GetPixel(x,y),b=actual.GetPixel(x,y);
                        int v=Math.Max(Math.Max(Math.Abs(a.R-b.R),Math.Abs(a.G-b.G)),Math.Abs(a.B-b.B));
                        if(a.ToArgb()!=bg.ToArgb() || b.ToArgb()!=bg.ToArgb())n++;
                        if(v>8)changed++;
                        sum+=v;maxdelta=Math.Max(maxdelta,v);
                    }
                    worst=Math.Max(worst,(double)sum/n);
                    Console.WriteLine("case {0}  changed>8 {1}/{2}  avg {3:F3}",k,changed,n,(double)sum/n);
                    if(changed>=n*.04 || n<=200)bad=true;
                    int x0=k%4*180,y0=k/4*388;
                    var crop=new Rectangle(153,122,180,194);
                    sheet.DrawImage(original,new Rectangle(x0,y0,180,194),crop,GraphicsUnit.Pixel);
                    sheet.DrawImage(actual,new Rectangle(x0,y0+194,180,194),crop,GraphicsUnit.Pixel);
                }
            } finally {Check(Win.DestroyCursor(h),"cursor leak");frames++;}
        }
        [STAThread]
        static int Main(string[] args) {
            try {
                if(args.Length>0 && args[0]=="--parent")return ReliabilityTests.Linked(args);
                using(var art=new Art())
                using(var rd=new Renderer())
                using(var sheet=new Bitmap(720,776)) {
                    var settings=new Settings();
                    var motion=new Motion(art);
                    var roles=new[]{"arrow","hand","wait","appstarting","ibeam","sizewe","sizenwse","sizenesw","sizeall","sizens","no","crosshair","uparrow"};
                    foreach(int mode in new[]{PointerMode.Combined,PointerMode.CatOnly}) {
                        settings.Mode=mode;
                        using(var g=Graphics.FromImage(sheet)){
                            for(int k=0;k<8;k++) {
                                motion.Reset();settings.Style=(k==2?1:0);
                                for(int t=0;t<95;t++){
                                    int dx=t<80?0:(t-80)*(k==1?3:k==2?-4:0);
                                    motion.Step(settings,new V(-525+dx,120),k<4?"arrow":roles[k-3],(k==3||k==4)&&t>88,1.0/90);
                                }
                                Render(motion,settings,rd,g,k);
                            }
                        }
                        if(args.Length>0)sheet.Save(mode==PointerMode.Combined ? args[0] :
                            System.IO.Path.ChangeExtension(args[0],"cat-only.png"),ImageFormat.Png);
                    }
                    settings.Mode=PointerMode.Combined;
                    Check(!bad,"native comparison"); var proc=Process.GetCurrentProcess();
                    int before=GetGuiResources(proc.Handle,0),users=GetGuiResources(proc.Handle,1);
                    for(int style=0;style<3;style++)foreach(int size in new[]{36,56,96})foreach(string role in roles) {
                        settings.Style=style;settings.CursorSize=size;settings.Strength=1.5;settings.MaxStretch=2.2;
                        motion.Reset();
                        for(int t=0;t<30;t++) {
                            motion.Step(settings,new V(3800+84*Math.Sin(t*.7),-660+100*Math.Cos(t*.7)),role,t>14,1.0/60);
                            Render(motion,settings,rd,null,0);
                        }
                    }
                    int gdiDelta=GetGuiResources(proc.Handle,0)-before,userDelta=GetGuiResources(proc.Handle,1)-users;
                    Check(gdiDelta<5 && userDelta<5,"handle growth");
                    int writes=0,resets=0;
                    var slots=new CursorSlots(delegate(int id,IntPtr p){writes++; return Win.DestroyCursor(p);},delegate{return ++resets>1;});
                    motion.Step(settings,new V(0,0),"arrow",false,.02);
                    Check(!slots.Present(0,motion,settings,0) && writes==0,"unknown role");
                    Check(slots.Present(32512,motion,settings,0),"first frame");
                    Check(slots.Present(32512,motion,settings,1) && writes==1,"idle writes");
                    Check(!slots.TryRestore(false)&&slots.IsDirty,"access denied");
                    Check(slots.TryRestore(false)&&!slots.IsDirty&&resets==2,"restore retry");
                    settings.Mode=1;
                    Check(!slots.Present(32512,motion,settings,2)&&writes==1,"native mode");
                    settings.Mode=0;
                    var old=motion.Cursor;
                    using(var empty=new Sprite{Original=new Bitmap(32,32)}) {
                        motion.Cursor=empty;
                        Check(!slots.Present(32512,motion,settings,3)&&writes==1,"transparent sprite");
                    }
                    motion.Cursor=old;
                    var denied=new CursorSlots(delegate{return false;},delegate{return true;});
                    Check(!denied.Present(32512,motion,settings,4) && !denied.IsDirty,"install denied");
                    var delay=new ResumeDelay();
                    Check(!delay.CanDraw(true,1)&&!delay.CanDraw(false,1.05)&&!delay.CanDraw(true,1.10)
                       &&!delay.CanDraw(false,1.22)&&delay.CanDraw(false,1.29),"shell transitions");
                    ReliabilityTests.Run(art);
                    Console.WriteLine("frames={0} GDI delta={1} USER delta={2} worst mean={3:F4} max channel delta={4}",frames,gdiDelta,userDelta,worst,maxdelta);
                }
                return 0;
            } catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
        }
    }
}
