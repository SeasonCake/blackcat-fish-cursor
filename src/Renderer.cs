using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace BlackCat {
    internal sealed class Renderer : IDisposable {
        readonly Pen outer = new Pen(Color.FromArgb(64,36,22),3.8f);
        readonly Pen cord = new Pen(Color.FromArgb(255,174,36),2.15f);
        readonly Pen braid = new Pen(Color.FromArgb(255,241,158),1.45f);
        readonly PointF[] path = new PointF[Motion.N];
        readonly PointF[] diamond = new PointF[8];
        readonly SolidBrush spark = new SolidBrush(Color.Gold);
        readonly Pen edge = new Pen(Color.Brown,1.05f);
        public Renderer() {
            foreach (Pen p in new [] {outer,cord,braid}) p.StartCap=p.EndCap=LineCap.Round;
            braid.DashPattern=new float[] {1.4f,1.8f};
            edge.LineJoin=LineJoin.Round;
        }

        internal static void DrawSprite(Graphics g,Sprite sprite,Pose pose,int pixels,V origin) {
            Bitmap source=sprite.At(pixels);
            V p=pose.Origin-origin;
            if (Math.Abs(pose.X.Y)<.0001 && Math.Abs(pose.Y.X)<.0001 &&
                Math.Abs(pose.X.X-pixels)<.001 &&
                Math.Abs(pose.Y.Y-pixels)<.001) {
                g.DrawImageUnscaled(source,(int)Math.Round(p.X),(int)Math.Round(p.Y));
                return;
            }
            PointF[] image=new PointF[3];
            image[0]=p.Point;
            image[1]=(p+pose.X).Point;
            image[2]=(p+pose.Y).Point;
            g.DrawImage(source,image,new RectangleF(0,0,pixels,pixels),GraphicsUnit.Pixel);
        }

        public void Paint(Graphics g,Motion m,Settings s,V origin,int scale,bool includeHead=true) {
            g.ResetTransform();
            if (scale!=1) g.ScaleTransform(scale,scale);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.InterpolationMode=InterpolationMode.Bilinear;
            if (m.Fish!=null) {
                for (int i=0;i<path.Length;i++) path[i]=(m.Rope[i]-origin).Point;
                g.DrawCurve(outer,path,.42f);
                g.DrawCurve(cord,path,.42f);
                g.DrawCurve(braid,path,.42f);
                DrawSprite(g,m.Fish,m.Pendant,s.CharmSize*scale,origin);
                PointF ring=path[path.Length-1];
                float radius = s.Charm==2 ? 2.2f : s.CharmSize*.051f;
                g.DrawEllipse(outer,ring.X-radius,ring.Y-radius,2*radius,2*radius);
                g.DrawEllipse(cord,ring.X-radius,ring.Y-radius,2*radius,2*radius);
            }
            if (includeHead && m.Cursor!=null) DrawSprite(g,m.Cursor,m.Head,s.CursorSize*scale,origin);
            foreach (Star t in m.Stars) {
                V center=t.Pos-origin;
                int alpha=(int)(255*Math.Min(1,t.Life*4));
                spark.Color=Color.FromArgb(alpha,255,204,57);
                edge.Color=Color.FromArgb(alpha,160,80,13);
                for (int j=0;j<8;j++) {
                    double a=j*Math.PI*.25;
                    diamond[j]=(center+new V(Math.Cos(a),Math.Sin(a)*1.2)*
                        ((j%2==0 ? 1 : .39)*t.Radius*(.55+t.Life))).Point;
                }
                g.FillPolygon(spark,diamond);
                g.DrawPolygon(edge,diamond);
            }
            g.ResetTransform();
        }
        public void Dispose() {
            outer.Dispose(); cord.Dispose(); braid.Dispose(); edge.Dispose(); spark.Dispose();
        }
    }
}
