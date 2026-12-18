using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BlackCat {
    // A cursor frame is a real, visible Windows cursor. The fish lives in a separate layer.
    internal static class PointerFrame {
        [StructLayout(LayoutKind.Sequential)]
        internal struct IconInfo {
            public int icon, hx, hy;
            public IntPtr mask, color;
        }
        [DllImport("user32.dll",SetLastError=true)]
        static extern IntPtr CreateIconIndirect(ref IconInfo info);
        [DllImport("gdi32.dll",SetLastError=true)]
        static extern IntPtr CreateBitmap(int w,int h,uint planes,uint bits,byte[] data);

        internal static Rectangle Bounds(Motion m) {
            var p=m.Head;
            V delta=p.Origin-m.Tip;
            double left=0,top=0,right=0,bottom=0;
            for(int i=0;i<4;i++) {
                V q=delta+p.X*(i&1)+p.Y*(i>>1);
                left=Math.Min(left,q.X); top=Math.Min(top,q.Y);
                right=Math.Max(right,q.X); bottom=Math.Max(bottom,q.Y);
            }
            int x=(int)Math.Floor(left)-2, y=(int)Math.Floor(top)-2;
            int w=(int)Math.Ceiling(right)+2-x, h=(int)Math.Ceiling(bottom)+2-y;
            int size=(Math.Max(w,h)+7)&~7;
            if(size<8 || size>512 || x>0 || y>0 || -x>=size || -y>=size)
                throw new InvalidOperationException("光标边界异常。");
            return new Rectangle(x,y,size,size);
        }

        // The returned handle is privately owned until transferred to SetSystemCursor.
        internal static IntPtr Create(Motion m,Settings s) {
            Rectangle rect=Bounds(m);
            int n=rect.Width;
            IntPtr bits;
            var header=new Win.Dib {size=40,width=n,height=-n,planes=1,bits=32};
            IntPtr color=Win.CreateDIBSection(IntPtr.Zero,ref header,0,out bits,IntPtr.Zero,0);
            if(color==IntPtr.Zero) throw new Win32Exception();
            IntPtr mask=IntPtr.Zero;
            try {
                if(bits==IntPtr.Zero) throw new InvalidOperationException("无法绘制系统光标。");
                using (var image=new Bitmap(n,n,4*n,PixelFormat.Format32bppArgb,bits))
                using (var g=Graphics.FromImage(image)) {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.InterpolationMode=InterpolationMode.Bilinear;
                    Renderer.DrawSprite(g,m.Cursor,m.Head,s.CursorSize,m.Tip+new V(rect.X,rect.Y));
                    g.Flush(FlushIntention.Sync);
                }
                // Supply an AND mask for displays that ignore alpha. Reject empty artwork
                // before it can ever replace a system role, even on a damaged installation.
                int stride=((n+15)/16)*2;
                var andMask=new byte[stride*n];
                int[] line=new int[n];
                int solid=0;
                for(int y=0;y<n;y++) {
                    Marshal.Copy(IntPtr.Add(bits,y*n*4),line,0,n);
                    for(int x=0;x<n;x++) {
                        int a=(int)((uint)line[x]>>24);
                        if(a>=96) solid++;
                        else andMask[y*stride+x/8]|=(byte)(128>>(x&7));
                    }
                }
                if(solid<20) throw new InvalidOperationException("光标图像不可见，保留原生指针。");
                mask=CreateBitmap(n,n,1,1,andMask);
                if(mask==IntPtr.Zero) throw new Win32Exception();
                var info=new IconInfo {hx=-rect.X,hy=-rect.Y,color=color,mask=mask};
                IntPtr result=CreateIconIndirect(ref info);
                if(result==IntPtr.Zero) throw new Win32Exception();
                return result;
            } finally {
                if(mask!=IntPtr.Zero) Win.DeleteObject(mask);
                Win.DeleteObject(color);
            }
        }
    }

    // Own only the active role. Other programs' custom cursors are never overwritten.
    internal sealed class CursorSlots {
        static readonly Dictionary<int,string> roles = new Dictionary<int,string> {
            {32512,"arrow"},{32649,"hand"},{32513,"ibeam"},{32514,"wait"},{32650,"appstarting"},
            {32648,"no"},{32644,"sizewe"},{32645,"sizens"},{32642,"sizenwse"},
            {32643,"sizenesw"},{32646,"sizeall"},{32515,"crosshair"},{32516,"uparrow"}
        };
        readonly Dictionary<IntPtr,int> known=new Dictionary<IntPtr,int>();
        readonly Dictionary<int,IntPtr> handles=new Dictionary<int,IntPtr>();
        readonly HashSet<int> dirtyRoles=new HashSet<int>();
        bool restorePending, refresh=true;
        internal int DirtyCount { get { return dirtyRoles.Count; } }
        internal static string Role(int id) { return roles[id]; }
        int lastId;
        Sprite lastSprite;
        V lastX,lastY;
        int lastPixels;
        double lastPaint=Double.NegativeInfinity;
        readonly Func<int,IntPtr,bool> install;
        readonly Func<bool> reload;
        readonly Func<int,IntPtr> shared;
        public CursorSlots() : this(Transfer,Reload) { shared=SharedCursor; }
        internal CursorSlots(Func<int,IntPtr,bool> set,Func<bool> reset) {
            install=set;reload=reset;
        }
        internal static bool Reload() { return Win.SystemParametersInfo(0x0057,0,IntPtr.Zero,0); }
        static bool Transfer(int id,IntPtr pointer) {return Win.SetSystemCursor(pointer,id);}
        public bool IsDirty {get {return restorePending || dirtyRoles.Count!=0;}}
        internal void Invalidate() {
            refresh=true;lastId=0;lastSprite=null;lastPaint=Double.NegativeInfinity;
        }
        public bool TryRestore(bool force) {
            if(!IsDirty && !force) return true;
            // Only clear the dirty flag after Windows actually accepted the restore.
            restorePending=true;
            if(!reload()) {
                DiagLog.Write("SPI_SETCURSORS error="+Marshal.GetLastWin32Error());
                return false;
            }
            restorePending=false;dirtyRoles.Clear();handles.Clear();Invalidate();
            return true;
        }

        static IntPtr SharedCursor(int id) { return Win.LoadCursor(IntPtr.Zero,(IntPtr)id); }
        internal void RefreshHandles(Func<int,IntPtr> load) {
            known.Clear();
            foreach (int id in roles.Keys) {
                IntPtr old,h=load(id);
                if(h!=IntPtr.Zero) {
                    if(handles.TryGetValue(id,out old) && h!=old) {
                        // A scheme can replace a single role. Retain responsibility for the others.
                        if(!restorePending)dirtyRoles.Remove(id);
                        Invalidate();
                    }
                    handles[id]=h;
                }
                if(h!=IntPtr.Zero) known[h]=known.ContainsKey(h)?0:id;
            }
            refresh=false;
        }
        double checkAfter;
        public CursorRead Read(bool native,double now,out V point,out string role,out int id) {
            Win.CursorInfo ci=new Win.CursorInfo();
            ci.size=Marshal.SizeOf(typeof(Win.CursorInfo));
            point=new V();role="arrow";id=0;
            if(!Win.GetCursorInfo(ref ci))return CursorRead.DesktopBlocked;
            point=new V(ci.position.X,ci.position.Y);
            if((ci.flags&3)!=1 || ci.handle==IntPtr.Zero)return CursorRead.HiddenOrCustom;
            if(native)return CursorRead.Ok;
            if(refresh || now>=checkAfter) {RefreshHandles(SharedCursor);checkAfter=now+1.0;}
            if(!known.TryGetValue(ci.handle,out id)||id==0)return CursorRead.HiddenOrCustom;
            role=roles[id];
            return CursorRead.Ok;
        }

        public bool Present(int id,Motion motion,Settings settings,double now) {
            if(!roles.ContainsKey(id) || motion.Cursor==null || !PointerMode.HasCat(settings.Mode))return false;
            // World position is already handled by Windows. No write for an idle pointer.
            if(lastId==id && lastSprite==motion.Cursor && settings.CursorSize==lastPixels &&
                ((motion.Head.X-lastX).Length<.18 && (motion.Head.Y-lastY).Length<.18
                 || now-lastPaint<.010)) return true;
            IntPtr pointer=IntPtr.Zero;
            try {
                pointer=PointerFrame.Create(motion,settings);
                if(!install(id,pointer)) {
                    DiagLog.Write("SetSystemCursor error="+Marshal.GetLastWin32Error());
                    return false;
                }
                pointer=IntPtr.Zero;
                dirtyRoles.Add(id);
                // Record the handle resulting from our own write before checking for external changes.
                if(shared!=null) {
                    IntPtr installed=shared(id);
                    if(installed!=IntPtr.Zero) {
                        IntPtr prior;
                        if(!handles.TryGetValue(id,out prior) || installed!=prior)refresh=true;
                        handles[id]=installed;
                    }
                }
                lastSprite=motion.Cursor;lastX=motion.Head.X;lastY=motion.Head.Y;
                lastId=id;lastPixels=settings.CursorSize;lastPaint=now;
                return true;
            } catch(Exception e) {
                DiagLog.Write("cursor frame failed "+e.GetType().Name);return false;
            } finally {
                if(pointer!=IntPtr.Zero)Win.DestroyCursor(pointer);
            }
        }
    }
}
