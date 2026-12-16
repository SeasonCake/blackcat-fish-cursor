using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BlackCat {
    internal enum StartupState { Disabled, EnabledCurrent, EnabledOtherPath, DisabledByWindows, Unavailable }
    internal sealed class StartupInfo {
        internal StartupState State;
        internal string Target="", Arguments="", WorkingDirectory="", Icon="", Description="";
        internal int IconIndex;
        internal bool Legacy, HasLink;
    }

    internal sealed class StartupManager {
        const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Approved=@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
        const string Name="BlackCatFishCursor", Link=Name+".lnk";
        readonly string folder, file, exe;
        readonly Func<string> legacy;
        readonly Func<byte[]> approval;
        readonly Action removeLegacy;

        internal StartupManager() : this(Environment.GetFolderPath(Environment.SpecialFolder.Startup,Environment.SpecialFolderOption.DoNotVerify),
            Application.ExecutablePath,
            delegate { return Registry.GetValue(@"HKEY_CURRENT_USER\"+Run,Name,null) as string; },
            delegate { return Registry.GetValue(@"HKEY_CURRENT_USER\"+Approved,Link,null) as byte[]; },
            delegate {
                using(var key=Registry.CurrentUser.OpenSubKey(Run,true))
                    if(key!=null)key.DeleteValue(Name,false);
            }) {}
        internal StartupManager(string directory,string target,Func<string> readRun,Func<byte[]> readApproved,Action clearRun) {
            if(String.IsNullOrEmpty(directory))throw new DirectoryNotFoundException();
            folder=directory;file=Path.Combine(folder,Link);exe=target;
            legacy=readRun;approval=readApproved;removeLegacy=clearRun;
        }
        internal static bool Blocked(byte[] bytes) {
            return bytes!=null && bytes.Length>0 && (bytes[0]&1)!=0;
        }
        internal StartupInfo Inspect() {
            var info=new StartupInfo();
            try {
                string command=legacy();
                info.Legacy=command!=null;
                info.HasLink=File.Exists(file);
                if(!info.HasLink) {
                    if(info.Legacy) {
                        info.Target=command;
                        info.State=StartupState.EnabledOtherPath;
                    }
                    return info;
                }
                IShellLinkW link=(IShellLinkW)new ShellLink();
                try {
                    ((IPersistFile)link).Load(file,0);
                    var buf=new StringBuilder(32768);
                    link.GetPath(buf,buf.Capacity,IntPtr.Zero,4);info.Target=buf.ToString();
                    link.GetArguments(buf,buf.Capacity);info.Arguments=buf.ToString();
                    link.GetWorkingDirectory(buf,buf.Capacity);info.WorkingDirectory=buf.ToString();
                    link.GetIconLocation(buf,buf.Capacity,out info.IconIndex);info.Icon=buf.ToString();
                    link.GetDescription(buf,buf.Capacity);info.Description=buf.ToString();
                } finally { Marshal.FinalReleaseComObject(link); }
                bool current=String.Equals(info.Target,exe,StringComparison.OrdinalIgnoreCase) &&
                    info.Arguments=="--startup" && !info.Legacy &&
                    String.Equals(info.WorkingDirectory.TrimEnd('\\'),Settings.Home.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(info.Icon,exe,StringComparison.OrdinalIgnoreCase) && info.IconIndex==0;
                info.State=Blocked(approval()) ? StartupState.DisabledByWindows :
                    current ? StartupState.EnabledCurrent : StartupState.EnabledOtherPath;
            } catch(Exception) { info.State=StartupState.Unavailable; }
            return info;
        }
        internal void Enable() {
            Directory.CreateDirectory(folder);
            IShellLinkW link=(IShellLinkW)new ShellLink();
            try {
                link.SetPath(exe);
                link.SetArguments("--startup");
                link.SetWorkingDirectory(Settings.Home);
                link.SetIconLocation(exe,0);
                link.SetDescription("黑猫小鱼干");
                ((IPersistFile)link).Save(file,true);
            } finally { Marshal.FinalReleaseComObject(link); }
            if(legacy()!=null)removeLegacy();
        }
        internal void Disable() {
            if(File.Exists(file))File.Delete(file);
            if(legacy()!=null)removeLegacy();
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink {}
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW {
            void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,IntPtr data,uint flags);
            void GetIDList(out IntPtr id);
            void SetIDList(IntPtr id);
            void GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder text,int count);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
            void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder args,int count);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int cmd);
            void SetShowCmd(int cmd);
            void GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int count,out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path,int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path,uint reserved);
            void Resolve(IntPtr hwnd,uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
    }
}
