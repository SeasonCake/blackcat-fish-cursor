using System;
using System.IO;
using System.Text;

namespace BlackCat {
    // Callers supply only fixed messages, enum names and numeric diagnostics.
    internal static class DiagLog {
        static readonly object gate=new object();
        internal static string FileName { get; private set; }
        internal static void Start(string folder,string exe,string flag) {
            FileName=Path.Combine(folder,"blackcat-diag.log");
            string name=String.IsNullOrEmpty(exe) ? "BlackCatFishCursor.exe" : Path.GetFileName(exe);
            Write("start "+flag+" exe="+name);
        }
        internal static void Write(string message) {
            if(FileName==null)return;
            try {
                lock(gate) {
                    string line=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" "+message+Environment.NewLine;
                    var file=new FileInfo(FileName);
                    if(file.Exists && file.Length+Encoding.UTF8.GetByteCount(line)>65536) {
                        string prev=FileName+".prev";
                        if(File.Exists(prev))File.Delete(prev);
                        File.Move(FileName,prev);
                    }
                    File.AppendAllText(FileName,line,new UTF8Encoding(false));
                }
            } catch(Exception) {}
        }
    }
}
