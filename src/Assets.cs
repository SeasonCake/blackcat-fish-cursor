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
    internal sealed class Settings {
        public int Mode, Style, Charm;
        public int CursorSize = 56, CharmSize = 44, Length = 48;
        public double Strength = 1, MaxStretch = 1.55;
        public bool Sparkles = true;
        public string CustomPng = "";
        public Settings Copy() { return (Settings)MemberwiseClone(); }

        public static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
        static readonly string FileName = Path.Combine(Home, "settings.ini");
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static double Number(string s, double fallback, double low, double high) {
            double v;
            if (!double.TryParse(s, NumberStyles.Float, Inv, out v) || double.IsNaN(v) || double.IsInfinity(v)) return fallback;
            return Math.Max(low,Math.Min(high,v));
        }

        public static Settings Load() {
            Settings s = new Settings();
            if (!File.Exists(FileName)) return s;
            foreach (string line in File.ReadAllLines(FileName,Encoding.UTF8)) {
                int eq = line.IndexOf('=');
                if (eq < 1) continue;
                string value = line.Substring(eq+1).Trim();
                switch (line.Substring(0,eq).Trim().ToLowerInvariant()) {
                    case "mode": s.Mode = (int)Number(value,0,0,2); break;
                    case "style": s.Style = (int)Number(value,0,0,2); break;
                    case "charm": s.Charm = (int)Number(value,0,0,2); break;
                    case "cursorsize": s.CursorSize = (int)Number(value,56,36,96); break;
                    case "charmsize": s.CharmSize = (int)Number(value,44,28,72); break;
                    case "ropelength": s.Length = (int)Number(value,48,24,96); break;
                    case "strength": s.Strength = Number(value,1,0,1.5); break;
                    case "maxstretch": s.MaxStretch = Number(value,1.55,1,2.2); break;
                    case "sparkles": s.Sparkles = value!="0" && value.ToLowerInvariant()!="false"; break;
                    case "custompng": s.CustomPng = value; break;
                }
            }
            return s;
        }
        public void Save() {
            string text = string.Format(Inv,
                "[BlackCat]\r\nMode={0}\r\nStyle={1}\r\nCharm={2}\r\nCursorSize={3}\r\nCharmSize={4}\r\nRopeLength={5}\r\nStrength={6:0.##}\r\nMaxStretch={7:0.##}\r\nSparkles={8}\r\nCustomPng={9}\r\n",
                Mode,Style,Charm,CursorSize,CharmSize,Length,Strength,MaxStretch,Sparkles ? 1 : 0,CustomPng);
            string tmp = FileName+".new";
            File.WriteAllText(tmp,text,Encoding.UTF8);
            if (File.Exists(FileName)) File.Replace(tmp,FileName,null);
            else File.Move(tmp,FileName);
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
                "sizewe","sizenwse","sizenesw","sizeall","dried_fish","fish_bone"};
            foreach (string key in required) Require(key);
            for (int i=0;i<8;i++) { Require("wait_"+i); Require("appstarting_"+i); }
        }
        void Require(string name) {
            if (!sprites.ContainsKey(name)) throw new InvalidDataException("缺少图像 " + name);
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
