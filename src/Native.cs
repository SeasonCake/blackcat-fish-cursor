using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace BlackCat {
    internal enum CursorRead { Ok, HiddenOrCustom, DesktopBlocked }

    internal static class Win {
        [StructLayout(LayoutKind.Sequential)]
        public struct CursorInfo {
            public int size, flags;
            public IntPtr handle;
            public Point position;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct Rect {
            public int Left, Top, Right, Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
            public bool Contains(int x, int y, int margin) {
                return x >= Left - margin && x <= Right + margin && y >= Top - margin && y <= Bottom + margin;
            }
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        public struct Blend {
            public byte op,flags,alpha,format;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct Dib {
            public int size,width,height;
            public short planes,bits;
            public int compression,imageSize,ppmX,ppmY,used,important;
        }
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll",SetLastError=true)] public static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
        [StructLayout(LayoutKind.Sequential)]
        public struct RawDevice { public ushort page,usage;public uint flags;public IntPtr target; }
        [DllImport("user32.dll",SetLastError=true)]
        public static extern bool RegisterRawInputDevices(ref RawDevice device,uint count,uint size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int processId);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",EntryPoint="LoadCursorW",SetLastError=true)]
        public static extern IntPtr LoadCursor(IntPtr module,IntPtr id);
        [DllImport("user32.dll",SetLastError=true)] public static extern bool SetSystemCursor(IntPtr handle,int id);
        [DllImport("user32.dll",SetLastError=true)] public static extern bool DestroyCursor(IntPtr handle);
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",SetLastError=true)]
        public static extern bool SystemParametersInfo(uint action,int param,IntPtr value,uint flags);
        [DllImport("user32.dll",SetLastError=true)]
        public static extern bool UpdateLayeredWindow(IntPtr handle,IntPtr dc,ref Point origin,ref Size size,
            IntPtr source,ref Point start,int key,ref Blend blend,int flags);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr handle,int cmd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int cx,int cy,uint flags);
        [DllImport("user32.dll")] public static extern uint MsgWaitForMultipleObjectsEx(
            int count,ref IntPtr handles,uint ms,uint mask,uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr handle,uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr handle,uint cmd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr handle,out Rect rect);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] public static extern int GetWindowLong(IntPtr handle,int index);
        [DllImport("user32.dll",EntryPoint="GetClassNameW",CharSet=CharSet.Unicode)]
        public static extern int GetClassName(IntPtr handle,StringBuilder buffer,int maxCount);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
        [DllImport("user32.dll",SetLastError=true)] public static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
        [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr handle,int attr,out int value,int size);
        [DllImport("kernel32.dll",SetLastError=true)] public static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("kernel32.dll",SetLastError=true)] public static extern bool GetProcessTimes(
            IntPtr handle,out long created,out long exit,out long kernel,out long user);
        [DllImport("kernel32.dll",SetLastError=true)] public static extern uint WaitForMultipleObjects(
            uint count,IntPtr[] handles,bool all,uint timeout);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll",EntryPoint="QueryFullProcessImageNameW",CharSet=CharSet.Unicode,SetLastError=true)]
        public static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder buffer,ref uint size);
        [DllImport("gdi32.dll",SetLastError=true)] public static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll",SetLastError=true)] public static extern IntPtr CreateDIBSection(IntPtr dc,ref Dib header,int usage,
            out IntPtr bits,IntPtr section,int offset);
        [DllImport("gdi32.dll",SetLastError=true)] public static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
        public static void Dpi() {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; }
            catch (EntryPointNotFoundException) {}
            SetProcessDPIAware();
        }
    }

    // Detects Secure Desktop (UAC / Lock), higher Z-order Windows shell bands
    // (Start, Search, Win+Tab, Alt+Tab, Quick Settings, Snipping Tool, flyouts)
    // and elevated topmost windows that paint above a normal desktop overlay.
    internal sealed class DesktopGuard {
        internal struct ProcInfo {
            public long Created;
            public double Expires;
            public string Name;
            public bool Elevated;
        }
        static readonly HashSet<string> ShellProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "searchhost", "searchapp", "startmenuexperiencehost", "shellexperiencehost",
            "shellhost", "screenclippinghost", "lockapp", "consent",
            "credentialuibroker", "pickerhost", "textinputhost", "widgets", "gamebar"
        };
        static readonly HashSet<string> ShellClasses = new HashSet<string>(StringComparer.Ordinal) {
            "MultitaskingViewFrame", "XamlExplorerHostIslandWindow",
            "XamlExplorerHostIslandWindow_WASDK", "TopLevelWindowForOverflowXamlIsland",
            "TaskListThumbnailWnd", "NotifyIconOverflowWindow"
        };
        readonly uint selfPid = (uint)Process.GetCurrentProcess().Id;
        readonly Dictionary<uint,ProcInfo> procCache = new Dictionary<uint,ProcInfo>();
        readonly StringBuilder classBuf = new StringBuilder(128);
        readonly StringBuilder pathBuf = new StringBuilder(512);
        IntPtr blockedHwnd = IntPtr.Zero;

        public void Reset() { blockedHwnd = IntPtr.Zero;procCache.Clear(); }
        internal bool Cached(uint pid,long created,double now,out ProcInfo info) {
            return procCache.TryGetValue(pid,out info) && created!=0 &&
                info.Created==created && now<info.Expires;
        }
        internal void Remember(uint pid,ProcInfo info) {
            if(procCache.Count>=256)procCache.Clear();
            procCache[pid]=info;
        }
        internal static bool CoversPointer(Win.Rect rect,int px,int py) {
            return rect.Contains(px,py,24);
        }

        public bool IsSecureDesktop() {
            IntPtr desk = Win.OpenInputDesktop(0, false, 1); // DESKTOP_READOBJECTS
            if (desk == IntPtr.Zero) return true;
            Win.CloseDesktop(desk);
            return false;
        }

        ProcInfo GetProc(uint pid) {
            ProcInfo info;
            double now=Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
            long created=0,exit,kernel,user;
            string name = "";
            bool elevated = false;
            IntPtr limited = Win.OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (limited != IntPtr.Zero) {
                try {
                    if(Win.GetProcessTimes(limited,out created,out exit,out kernel,out user) &&
                       Cached(pid,created,now,out info))return info;
                    uint len = (uint)pathBuf.Capacity;
                    if (Win.QueryFullProcessImageName(limited, 0, pathBuf, ref len) && len > 0)
                        name = Path.GetFileNameWithoutExtension(pathBuf.ToString(0, (int)len));
                } finally { Win.CloseHandle(limited); }
            } else if (Marshal.GetLastWin32Error() == 5) {
                elevated = true;
            }
            if (!elevated) {
                IntPtr query = Win.OpenProcess(0x0400, false, pid); // PROCESS_QUERY_INFORMATION
                if (query != IntPtr.Zero) Win.CloseHandle(query);
                else if (Marshal.GetLastWin32Error() == 5) elevated = true;
            }
            info = new ProcInfo { Name=name, Elevated=elevated, Created=created, Expires=now+5 };
            Remember(pid,info);
            return info;
        }

        string ClassName(IntPtr hwnd) {
            classBuf.Length = 0;
            int n = Win.GetClassName(hwnd, classBuf, classBuf.Capacity);
            return n > 0 ? classBuf.ToString(0, n) : "";
        }

        static bool IsCloaked(IntPtr hwnd) {
            int cloaked = 0;
            return Win.DwmGetWindowAttribute(hwnd, 14, out cloaked, 4) == 0 && cloaked != 0;
        }

        bool IsVisibleSurface(IntPtr hwnd, out Win.Rect rect) {
            rect = new Win.Rect();
            if (hwnd == IntPtr.Zero || !Win.IsWindow(hwnd) || !Win.IsWindowVisible(hwnd)) return false;
            if (IsCloaked(hwnd)) return false;
            if (!Win.GetWindowRect(hwnd, out rect)) return false;
            return rect.Width > 8 && rect.Height > 8;
        }

        bool IsProtectedShellOrElevated(IntPtr hwnd, bool checkTopmostOnlyForElevated) {
            uint pid;
            Win.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid == selfPid) return false;
            string cls = ClassName(hwnd);
            if (ShellClasses.Contains(cls)) return true;
            ProcInfo proc = GetProc(pid);
            if (ShellProcs.Contains(proc.Name)) return true;
            if (cls == "Windows.UI.Core.CoreWindow" &&
                (string.Equals(proc.Name, "explorer", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(proc.Name, "SnippingTool", StringComparison.OrdinalIgnoreCase)))
                return true;
            if (proc.Elevated) {
                if (!checkTopmostOnlyForElevated) return true;
                int ex = Win.GetWindowLong(hwnd, -20);
                if ((ex & 8) != 0) return true; // WS_EX_TOPMOST
            }
            return false;
        }

        // Checks whether any real visible window stays strictly above layerHwnd at the pointer.
        public IntPtr FindOccludingAbove(IntPtr layerHwnd, V point) {
            int px = (int)Math.Round(point.X), py = (int)Math.Round(point.Y);
            IntPtr h = Win.GetWindow(layerHwnd, 3); // GW_HWNDPREV
            int steps = 0;
            while (h != IntPtr.Zero && steps++ < 48) {
                Win.Rect rect;
                if (IsVisibleSurface(h, out rect) && rect.Contains(px, py, 24)) {
                    uint pid;
                    Win.GetWindowThreadProcessId(h, out pid);
                    if (pid != 0 && pid != selfPid) {
                        int ex = Win.GetWindowLong(h, -20);
                        bool clickThrough = (ex & 0x80020) == 0x80020; // WS_EX_LAYERED | WS_EX_TRANSPARENT
                        if (!clickThrough || IsProtectedShellOrElevated(h, false))
                            return h;
                    }
                }
                h = Win.GetWindow(h, 3);
            }
            return IntPtr.Zero;
        }

        public bool ShouldYield(Layer layer, bool layerVisible, V point) {
            if (IsSecureDesktop()) return true;
            int px = (int)Math.Round(point.X), py = (int)Math.Round(point.Y);

            // 1. Active foreground is a higher-band Windows Shell UI (Start, Search, Win+Tab, Alt+Tab, etc.)
            IntPtr fg = Win.GetForegroundWindow();
            Win.Rect fgRect;
            if (IsVisibleSurface(fg, out fgRect) && CoversPointer(fgRect,px,py) && IsProtectedShellOrElevated(fg, true)) {
                blockedHwnd = fg;
                return true;
            }

            // 2. Window directly under the pointer is a protected Shell UI or elevated topmost window
            IntPtr under = Win.WindowFromPoint(new Point(px, py));
            if (under != IntPtr.Zero) {
                IntPtr root = Win.GetAncestor(under, 2); // GA_ROOT
                if (root == IntPtr.Zero) root = under;
                Win.Rect uRect;
                if (IsVisibleSurface(root, out uRect) && IsProtectedShellOrElevated(root, true)) {
                    blockedHwnd = root;
                    return true;
                }
            }

            // 3. Keep yielding smoothly while a previously proven occluding window still covers the pointer
            if (blockedHwnd != IntPtr.Zero) {
                Win.Rect bRect;
                if (IsVisibleSurface(blockedHwnd, out bRect) &&
                    CoversPointer(bRect,px,py)) {
                    return true;
                }
                blockedHwnd = IntPtr.Zero;
            }

            // 4. Live Z-order truth check: if a window is above our overlay at the cursor,
            // try re-asserting HWND_TOPMOST once; if it STILL stays above, it's a higher band/IL!
            if (layerVisible && layer != null) {
                IntPtr occ = FindOccludingAbove(layer.Handle, point);
                if (occ != IntPtr.Zero) {
                    layer.RaiseTopmost();
                    occ = FindOccludingAbove(layer.Handle, point);
                    if (occ != IntPtr.Zero) {
                        blockedHwnd = occ;
                        return true;
                    }
                }
            }
            return false;
        }
    }

    internal sealed class Layer : NativeWindow, IDisposable {
        const int Side=440;
        const int WS_EX_LAYERED=0x80000, WS_EX_TRANSPARENT=0x20, WS_EX_TOPMOST=8,
                  WS_EX_TOOLWINDOW=0x80, WS_EX_NOACTIVATE=0x08000000;
        IntPtr dc,dib,old;
        Bitmap pixels;
        Graphics surface;
        readonly Action<int,IntPtr> message;
        readonly Action input;
        bool registered,disposed;
        readonly Renderer renderer=new Renderer();
        bool visible,presented;
        int zOrderTick;
        public bool Visible { get { return visible; } }
        public Layer(Action<int,IntPtr> onMessage,Action onInput) {
            message=onMessage;input=onInput;
            try { Initialize(); }
            catch { Dispose();throw; }
        }
        void Initialize() {
            var cp=new CreateParams();
            cp.Style=unchecked((int)0x80000000); // WS_POPUP
            cp.ExStyle=WS_EX_LAYERED|WS_EX_TRANSPARENT|WS_EX_TOPMOST|WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE;
            cp.Width=cp.Height=Side;
            CreateHandle(cp);
            dc=Win.CreateCompatibleDC(IntPtr.Zero);
            var header=new Win.Dib {size=40,width=Side,height=-Side,planes=1,bits=32};
            IntPtr bits;
            dib=Win.CreateDIBSection(dc,ref header,0,out bits,IntPtr.Zero,0);
            if (dc==IntPtr.Zero || dib==IntPtr.Zero || bits==IntPtr.Zero) throw new Win32Exception();
            old=Win.SelectObject(dc,dib);
            if(old==IntPtr.Zero || old==new IntPtr(-1))throw new Win32Exception();
            pixels=new Bitmap(Side,Side,Side*4,PixelFormat.Format32bppPArgb,bits);
            surface=Graphics.FromImage(pixels);
            surface.Clear(Color.Transparent);
            // Wake an idle frame on mouse input without intercepting any button.
            var mouse=new Win.RawDevice { page=1,usage=2,flags=0x100,target=Handle };
            registered=Win.RegisterRawInputDevices(ref mouse,1,(uint)Marshal.SizeOf(typeof(Win.RawDevice)));
        }

        public void RaiseTopmost() {
            if (!Win.SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0013)) return;
            zOrderTick=0;
        }

        bool Present(Point origin) {
            Point from=Point.Empty;
            Size size=new Size(Side,Side);
            Win.Blend alpha=new Win.Blend {alpha=255,format=1};
            surface.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
            if(Win.UpdateLayeredWindow(Handle,IntPtr.Zero,ref origin,ref size,dc,ref from,0,ref alpha,2))return true;
            int error=Marshal.GetLastWin32Error();
            Clear();
            DiagLog.Write("UpdateLayeredWindow error="+error);
            return false;
        }

        public bool Paint(Motion m,Settings s) {
            // Verify the surface once. Between sparkles the native cat needs no overlay.
            bool empty=m.Fish==null && m.Stars.Count==0;
            if (empty && presented) { Clear();return true; }
            V origin=m.WindowOrigin();
            surface.Clear(Color.Transparent);
            renderer.Paint(surface,m,s,origin,1,false);
            if(!Present(new Point((int)origin.X,(int)origin.Y)))return false;
            presented=true;
            if (empty) { Clear();return true; }
            if (!visible) {
                Win.ShowWindow(Handle,4);
                RaiseTopmost();
                visible=Win.IsWindowVisible(Handle);
            } else if (++zOrderTick>=15) {
                RaiseTopmost();
            }
            return visible;
        }
        public void Clear() { if (visible) { Win.ShowWindow(Handle,0); visible=false; } }

        protected override void WndProc(ref Message msg) {
            switch (msg.Msg) {
                case 0x84: msg.Result=new IntPtr(-1); return; // HTTRANSPARENT
                case 0xff: input();break; // WM_INPUT
                case 0x11: message(msg.Msg,msg.WParam);msg.Result=new IntPtr(1);return;
                case 0x16:
                case 0x7e: message(msg.Msg,msg.WParam);break;
            }
            base.WndProc(ref msg);
        }
        public void Dispose() {
            if(disposed)return;
            disposed=true;
            Clear();
            if(registered) {
                var mouse=new Win.RawDevice { page=1,usage=2,flags=1 };
                Win.RegisterRawInputDevices(ref mouse,1,(uint)Marshal.SizeOf(typeof(Win.RawDevice)));
            }
            if(surface!=null)surface.Dispose();
            if(pixels!=null)pixels.Dispose();
            renderer.Dispose();
            if(dc!=IntPtr.Zero && old!=IntPtr.Zero && old!=new IntPtr(-1))Win.SelectObject(dc,old);
            if(dib!=IntPtr.Zero)Win.DeleteObject(dib);
            if(dc!=IntPtr.Zero)Win.DeleteDC(dc);
            if(Handle!=IntPtr.Zero)DestroyHandle();
        }
    }
}
