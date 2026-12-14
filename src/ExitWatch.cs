using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace BlackCat {
    // Mode 0 changes only visible cursor images. A separate process also reloads the
    // user's scheme on an unexpected exit so a stretched pose cannot remain behind.
    internal sealed class ExitWatch : IDisposable {
        internal const string Single=@"Local\BlackCatFishCursor.Single";
        const string Prefix=@"Local\BlackCatFishCursor.Watch.";
        EventWaitHandle cancel;
        Process helper;
        public bool Ready() {
            if(helper!=null && !helper.HasExited)return true;
            Dispose();
            string key=Guid.NewGuid().ToString("N");
            try {
                using (var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+key+".Ready")) {
                    cancel=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+key+".Cancel");
                    using(var self=Process.GetCurrentProcess()) {
                        var info=new ProcessStartInfo(Application.ExecutablePath,
                            "--watch "+self.Id.ToString(CultureInfo.InvariantCulture)+" "+key);
                        info.UseShellExecute=false;
                        info.CreateNoWindow=true;
                        info.WindowStyle=ProcessWindowStyle.Hidden;
                        helper=Process.Start(info);
                    }
                    if(ready.WaitOne(3500) && !helper.HasExited)return true;
                }
            } catch(Exception ex){Debug.WriteLine(ex);}
            Dispose();return false;
        }
        public void Dispose() {
            if(cancel!=null){cancel.Set();cancel.Dispose();cancel=null;}
            if(helper!=null){helper.Dispose();helper=null;}
        }
        internal static int Run(string[] args) {
            int id;Guid key;
            if(args.Length!=3 || !Int32.TryParse(args[1],out id) || !Guid.TryParseExact(args[2],"N",out key))return 2;
            string name=Prefix+key.ToString("N");
            try {
                using(var cancel=EventWaitHandle.OpenExisting(name+".Cancel"))
                using(var ready=EventWaitHandle.OpenExisting(name+".Ready"))
                using(var owner=Process.GetProcessById(id)) {
                    if(!String.Equals(owner.MainModule.FileName,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))return 3;
                    // Open a handle to this process before the first custom frame.
                    if(owner.HasExited)return 3;
                    ready.Set();
                    while(!owner.WaitForExit(200))if(cancel.WaitOne(0))return 0;
                    if(cancel.WaitOne(0))return 0;
                }
                // A newer owner restores the scheme during its own startup.
                for(int n=0;n<60;n++) {
                    bool first;
                    using(var single=new Mutex(true,Single,out first)){
                        if(!first)return 0;
                        try {if(CursorSlots.Reload())return 0;}
                        finally {single.ReleaseMutex();}
                    }
                    Thread.Sleep(500);
                }
            } catch(Exception ex){Debug.WriteLine(ex);}
            return 1;
        }
    }
}

