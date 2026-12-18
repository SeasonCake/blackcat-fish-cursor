using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace BlackCat {
    internal enum LoadStatus { Loaded, Backup, Defaults, Damaged }
    internal enum SaveStatus { Clean, Pending, Failed }

    internal sealed class Settings {
        public int PreferredMode, Style, Charm;
        public int CursorSize = 56, CharmSize = 44, Length = 48;
        public double Strength = 1, MaxStretch = 1.55;
        public bool Sparkles = true;
        public string CustomPng = "";
        public Settings Copy() { return (Settings)MemberwiseClone(); }
        public void ResetEffects() {
            var d=new Settings();
            Style=d.Style;CursorSize=d.CursorSize;CharmSize=d.CharmSize;
            Length=d.Length;Strength=d.Strength;MaxStretch=d.MaxStretch;Sparkles=d.Sparkles;
        }

        // Demo scenes set Mode directly. Only the render thread uses a projected mode.
        int? frameMode;
        public int Mode { get { return frameMode ?? PreferredMode; } set { PreferredMode=value; } }
        public Settings ForRender(int effectiveMode,bool customFallback) {
            Settings frame=Copy();
            frame.frameMode=effectiveMode;
            if(customFallback)frame.Charm=0;
            return frame;
        }
        public static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
        string fileName=Path.Combine(Home,"settings.ini");
        public LoadStatus Loaded { get; private set; }
        public SaveStatus Saved { get; private set; }
        public bool Dirty { get { return Saved!=SaveStatus.Clean; } }
        public void MarkDirty() { Saved=SaveStatus.Pending; }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static double Number(string value,double low,double high,bool integer=true) {
            double n;
            if(!double.TryParse(value,NumberStyles.Float,Inv,out n) || Double.IsNaN(n) ||
               Double.IsInfinity(n) || (integer && Math.Truncate(n)!=n))
                throw new InvalidDataException();
            return Math.Max(low,Math.Min(high,n));
        }
        static Settings Parse(string path) {
            var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string raw in File.ReadAllLines(path,new UTF8Encoding(false,true))) {
                string line=raw.Trim();
                if(line.Length==0 || line[0]==';' || line[0]=='#' ||
                   line.Equals("[BlackCat]",StringComparison.OrdinalIgnoreCase))continue;
                int eq=line.IndexOf('=');
                if(eq<1 || line.IndexOf('\0')>=0)throw new InvalidDataException();
                fields.Add(line.Substring(0,eq).Trim(),line.Substring(eq+1).Trim());
            }
            // The writer always emits all ten fields, including an empty CustomPng.
            string stars=fields["Sparkles"].ToLowerInvariant();
            if(stars!="true" && stars!="false" && stars!="0" && stars!="1")throw new InvalidDataException();
            // Unknown high IDs used to clamp to pause. Do not enable cursor writes for them.
            int mode=(int)Number(fields["Mode"],0,PointerMode.CatOnly+1);
            return new Settings {
                PreferredMode=mode>PointerMode.CatOnly ? PointerMode.Paused : mode, Style=(int)Number(fields["Style"],0,2),
                Charm=(int)Number(fields["Charm"],0,2), CursorSize=(int)Number(fields["CursorSize"],36,96),
                CharmSize=(int)Number(fields["CharmSize"],28,72), Length=(int)Number(fields["RopeLength"],24,96),
                Strength=Number(fields["Strength"],0,1.5,false), MaxStretch=Number(fields["MaxStretch"],1,2.2,false),
                Sparkles=stars=="1" || stars=="true", CustomPng=fields["CustomPng"]
            };
        }
        static Settings Read(string path) {
            try { return Parse(path); } catch(Exception) { return null; }
        }
        public static Settings Load() { return Load(Path.Combine(Home,"settings.ini")); }
        internal static Settings Load(string path) {
            Settings s=Read(path);
            if(s==null) {
                bool damaged=File.Exists(path);
                if(damaged) {
                    try { File.Copy(path,path+".corrupt",true); } catch(Exception) {}
                }
                s=Read(path+".bak");
                if(s!=null)s.Loaded=LoadStatus.Backup;
                else s=new Settings { Loaded=damaged || File.Exists(path+".bak") ? LoadStatus.Damaged : LoadStatus.Defaults };
            }
            s.fileName=path;
            return s;
        }
        string Serialize() {
            return string.Format(Inv,
                "[BlackCat]\r\nMode={0}\r\nStyle={1}\r\nCharm={2}\r\nCursorSize={3}\r\nCharmSize={4}\r\nRopeLength={5}\r\nStrength={6:0.##}\r\nMaxStretch={7:0.##}\r\nSparkles={8}\r\nCustomPng={9}\r\n",
                PreferredMode,Style,Charm,CursorSize,CharmSize,Length,Strength,MaxStretch,Sparkles ? 1 : 0,CustomPng);
        }
        void Commit() {
            string tmp=fileName+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                string data=Serialize();
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,Encoding.UTF8)) {
                    writer.Write(data);
                    writer.Flush();
                    stream.Flush(true);
                }
                if(Parse(tmp).Serialize()!=data)throw new InvalidDataException();
                if(File.Exists(fileName)) {
                    // Never rotate a broken primary over the only readable backup.
                    string backup=Read(fileName)==null ? null : fileName+".bak";
                    File.Replace(tmp,fileName,backup);
                } else File.Move(tmp,fileName);
            } finally {
                try { File.Delete(tmp); } catch(Exception) {}
            }
        }
        public bool Save() {
            if(!Dirty)return true;
            for(int attempt=0;attempt<3;attempt++) {
                try {
                    Commit();
                    Saved=SaveStatus.Clean;
                    Loaded=LoadStatus.Loaded;
                    return true;
                } catch(IOException) {
                    if(attempt<2)System.Threading.Thread.Sleep(30*(attempt+1));
                } catch(Exception) { break; }
            }
            Saved=SaveStatus.Failed;
            DiagLog.Write("settings save failed");
            return false;
        }
    }

    internal sealed class Sprite : IDisposable {
        public Bitmap Original;
        public V Hot, Anchor;
        Bitmap scaled;
        public Bitmap At(int size) {
            if (scaled != null && scaled.Width == size) return scaled;
            if (scaled != null) scaled.Dispose();
            scaled = new Bitmap(size,size,PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(scaled)) {
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Original,new Rectangle(0,0,size,size),0,0,Original.Width,Original.Height,GraphicsUnit.Pixel);
            }
            return scaled;
        }
        public void Dispose() { Original.Dispose(); if (scaled!=null) scaled.Dispose(); }
    }

    internal sealed class Art : IDisposable {
        readonly Dictionary<string,Sprite> sprites = new Dictionary<string,Sprite>();
        public Sprite this[string name] { get { return sprites[name]; } }
        public Art() {
            string dir = Path.Combine(Settings.Home,"assets","sprites");
            string json = File.ReadAllText(Path.Combine(dir,"manifest.json"));
            var meta = new JavaScriptSerializer().Deserialize<Dictionary<string, Dictionary<string,double>>>(json);
            foreach (var item in meta) {
                var m = item.Value;
                Sprite s = new Sprite();
                s.Hot = new V(m["hx"],m["hy"]);
                s.Anchor = new V(m["anchorX"],m["anchorY"]);
                using (Bitmap png = new Bitmap(Path.Combine(dir,item.Key+".png"))) {
                    s.Original = new Bitmap(png);
                }
                sprites.Add(item.Key,s);
            }
            string[] required = {"arrow","arrow_click","hand","hand_click","ibeam","no","sizens",
                "sizewe","sizenwse","sizenesw","sizeall","crosshair","uparrow","dried_fish","fish_bone"};
            foreach (string key in required) Require(key);
            for (int i=0;i<8;i++) { Require("wait_"+i); Require("appstarting_"+i); }
        }
        void Require(string name) {
            if (!sprites.ContainsKey(name)) throw new InvalidDataException("缺少图像 " + name);
        }

        internal static Sprite LoadCharm(Settings s,out bool fallback) {
            fallback=false;
            if(s.Charm!=2)return null;
            try { return ReadCharm(s.CustomPng); }
            catch(Exception) { fallback=true;return null; }
        }

        public static Sprite ReadCharm(string path) {
            using (Image source = Image.FromFile(path)) {
                if (source.RawFormat.Guid!=ImageFormat.Png.Guid || source.Width>4096 || source.Height>4096)
                    throw new InvalidDataException("请选用 4096 × 4096 以内的 PNG 文件。");
                Bitmap target = new Bitmap(256,256,PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(target)) {
                    double scale = 248.0 / Math.Max(source.Width, source.Height);
                    float w=(float)(scale*source.Width), h=(float)(scale*source.Height);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source,(256-w)/2,(256-h)/2,w,h);
                }
                for (int y=0;y<256;y++) {
                    int start=256,end=-1;
                    for (int x=0;x<256;x++) if (target.GetPixel(x,y).A>90) {
                        start=Math.Min(start,x); end=x;
                    }
                    if (end>=start)
                        return new Sprite {Original=target, Anchor=new V((start+end+1)/512.0,Math.Min(y+5,255)/256.0)};
                }
                target.Dispose();
                throw new InvalidDataException("这张 PNG 是全透明的。");
            }
        }

        public void SetCustom(Sprite next) {
            if (sprites.ContainsKey("custom")) sprites["custom"].Dispose();
            sprites["custom"]=next;
        }
        public void Dispose() { foreach (Sprite s in sprites.Values) s.Dispose(); }
    }
}
