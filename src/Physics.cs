using System;
using System.Collections.Generic;
using System.Drawing;

namespace BlackCat {
    internal struct V {
        public double X,Y;
        public V(double x,double y) { X=x; Y=y; }
        public static V operator +(V a,V b) { return new V(a.X+b.X,a.Y+b.Y); }
        public static V operator -(V a,V b) { return new V(a.X-b.X,a.Y-b.Y); }
        public static V operator *(V a,double b) { return new V(a.X*b,a.Y*b); }
        public double Length { get { return Math.Sqrt(X*X+Y*Y); } }
        public PointF Point { get { return new PointF((float)X,(float)Y); } }
        public V Rotate(double angle) {
            double c=Math.Cos(angle), s=Math.Sin(angle);
            return new V(c*X-s*Y,s*X+c*Y);
        }
    }

    // Two basis vectors and an origin, shared by the image and its attachment point.
    internal struct Pose {
        public V X,Y,Origin;
        public Pose(V pivot,V target,V x,V y) {
            X=x; Y=y; Origin=target-x*pivot.X-y*pivot.Y;
        }
        public V Map(V uv) { return Origin+X*uv.X+Y*uv.Y; }
    }
    internal struct Star {
        public V Pos,Vel;
        public double Life,Radius;
    }

    internal sealed class Motion {
        public const int N=6;
        public readonly V[] Rope = new V[N];
        readonly V[] previous = new V[N];
        public readonly List<Star> Stars = new List<Star>(6);
        public Pose Head, Pendant;
        public Sprite Cursor, Fish;
        public V Tip;
        V follower,velocity;
        double clock,tilt,tiltSpeed,turn,squash,squashSpeed,fishAngle,lastStep;
        bool ready,held;
        readonly Art art;
        public Motion(Art library) { art=library; }
        public void Reset() {
            ready=false; held=false; Stars.Clear();
            velocity=new V();
            fishAngle=tilt=tiltSpeed=turn=squash=squashSpeed=lastStep=0;
        }
        static double Clamp(double x,double limit) { return Math.Max(-limit,Math.Min(limit,x)); }
        static double Wrap(double a) { return Math.Atan2(Math.Sin(a),Math.Cos(a)); }
        static double Ease(double coefficient,double dt) { return 1-Math.Exp(-coefficient*dt); }
        static void Spring(ref double x, ref double v, double target,double speed,double damping,double dt) {
            v+=((target-x)*speed*speed-2*damping*speed*v)*dt;
            x+=v*dt;
        }

        public void Step(Settings s, V point, string role, bool down, double dt) {
            dt=Math.Max(.001,Math.Min(.04,dt));
            if ((point-Tip).Length>180) Reset();
            if (!ready) { follower=Tip=point; held=down; }
            bool click=down && !held;
            held=down;
            V raw=(point-Tip)*(1/dt);
            Tip=point;
            velocity+=(raw-velocity)*Ease(21,dt);
            V distance=point-follower;
            double stiffness=distance.Length<10 ? 90 : distance.Length<60 ? 29 : 21;
            follower+=distance*Ease(stiffness,dt);
            if (distance.Length<.5 || click) follower=point;
            V lag=point-follower;
            clock+=dt;
            bool cat=PointerMode.HasCat(s.Mode);
            bool expressive=role=="arrow" || role=="hand";
            if (click) {
                squashSpeed=13*s.Strength;
                if (s.Sparkles) {
                    Stars.Clear();
                    V offset=role=="hand" ? new V(.13,.39) : new V(.45,.40);
                    V center=point+(cat && expressive ? offset*s.CursorSize : new V(0,5));
                    for (int i=0;i<6;i++) {
                        double a=i*Math.PI/3-.35;
                        V v=new V(Math.Cos(a),Math.Sin(a));
                        Stars.Add(new Star {Pos=center+v*(cat ? s.CursorSize*.44 : 13), Vel=v*(125+27*(i%3))+new V(0,-57),
                            Life=.43, Radius=(i%2==0 ? 5.3 : 3.8)});
                    }
                }
            }
            if (!s.Sparkles) Stars.Clear();
            for (int i=Stars.Count-1;i>=0;i--) {
                Star star=Stars[i]; star.Life-=dt;
                if (star.Life<=0 || (star.Pos-point).Length>148) { Stars.RemoveAt(i); continue; }
                star.Pos+=star.Vel*dt;
                star.Vel=star.Vel*Math.Exp(-2*dt)+new V(0,290*dt);
                Stars[i]=star;
            }
            if (role=="wait" || role=="appstarting") role+="_"+((int)(clock/.0875)%8);
            else if (expressive && down) role+="_click";
            Cursor=cat ? art[role] : null;
            Fish=PointerMode.HasCharm(s.Mode) ? art[s.Charm==2 ? "custom" : s.Charm==1 ? "fish_bone" : "dried_fish"] : null;

            double targetTilt=Clamp(velocity.X*.00053*s.Strength,.48869);
            double targetTurn=velocity.Length>58 ? Wrap(Math.Atan2(velocity.Y,velocity.X)
                +(role.StartsWith("hand",StringComparison.Ordinal) ? 1.88 : 2.35619449)) : 0;
            turn=Wrap(turn+Wrap(targetTurn-turn)*Ease(velocity.Length>58 ? 16 : 10,dt));
            int sub=Math.Max(1,(int)Math.Ceiling(dt*120-1e-6));
            double h=dt/sub;
            for (int i=0;i<sub;i++) {
                Spring(ref tilt,ref tiltSpeed,targetTilt,18,.74,h);
                Spring(ref squash,ref squashSpeed,0,30,.43,h);
            }
            double angle=!expressive ? 0 : s.Style==1 ? Clamp(tilt,.48869) :
                s.Style==2 ? turn*Math.Min(1,s.Strength) : 0;
            double stretch=s.Style==0 && expressive ? Math.Min(s.MaxStretch,1+lag.Length*.019*s.Strength) : 1;
            double axis=Math.Atan2(lag.Y,lag.X);
            double bounce=expressive ? Clamp(squash,.30) : 0;
            V root=point+new V(5,15);
            if (Cursor!=null) {
                // Keep the real pointer hotspot pinned, including during rebound and rotation.
                V x=Deform(new V(s.CursorSize,0),axis,stretch,bounce,angle);
                V y=Deform(new V(0,s.CursorSize),axis,stretch,bounce,angle);
                Head=new Pose(Cursor.Hot,point,x,y);
                root=Head.Map(Cursor.Anchor);
            }

            if (Fish==null) {
                ready=true;
                lastStep=0;
                return;
            }
            V lastRoot=Rope[0];
            if (!ready || lastStep==0 || (root-lastRoot).Length>175) {
                for (int i=0;i<N;i++) previous[i]=Rope[i]=root+new V(0,s.Length*i/(N-1.0));
                ready=true; lastRoot=root; lastStep=h; fishAngle=0;
            }
            if (click) {
                for (int i=1;i<N;i++)
                    previous[i]=previous[i]-new V(325,-240)*(lastStep*i/(N-1.0));
            }
            for (int i=1;i<=sub;i++) {
                RopeStep(lastRoot+(root-lastRoot)*(i/(double)sub),s.Length/(N-1.0),h);
            }
            V bottom=Rope[N-1]-Rope[N-3];
            double target=Clamp(Math.Atan2(-bottom.X,bottom.Y),1.76);
            fishAngle=Wrap(fishAngle+Wrap(target-fishAngle)*Ease(19,dt));
            Pendant=new Pose(Fish.Anchor,Rope[N-1],new V(s.CharmSize,0).Rotate(fishAngle),
                new V(0,s.CharmSize).Rotate(fishAngle));
        }

        static V Deform(V v,double axis,double stretch,double squash,double angle) {
            V local=v.Rotate(-axis);
            V result=new V(local.X*stretch,local.Y/Math.Pow(stretch,.38)).Rotate(axis);
            return new V(result.X*(1+squash*.7),result.Y*(1-squash)).Rotate(angle);
        }

        internal static int ConstraintPasses(double displacement) {
            return 6+Math.Min(4,(int)(displacement/16));
        }
        internal bool Settled {
            get { return Stars.Count==0 && velocity.Length<1 && (Fish==null || (Rope[N-1]-previous[N-1]).Length<.16); }
        }
        void RopeStep(V root,double segment,double dt) {
            int passes=ConstraintPasses((root-Rope[0]).Length);
            Rope[0]=root;
            V gravity=new V(Math.Sin(clock*2.55)*130+Math.Sin(clock*1.37)*39,1980);
            double drag=Math.Exp(-3.75*dt)*dt/lastStep;
            for (int i=1;i<N;i++) {
                V p=Rope[i], v=(p-previous[i])*drag;
                if (v.Length>segment*1.8) v=v*(segment*1.8/v.Length);
                Rope[i]=p+v+gravity*(dt*dt);
                previous[i]=p;
            }
            lastStep=dt;
            for (int pass=0;pass<passes;pass++) {
                for (int i=1;i<N;i++) {
                    V d=Rope[i]-Rope[i-1];
                    double n=d.Length;
                    V err=n<.0001 ? new V(0,-segment) : d*(1-segment/n);
                    if (i>1) { err=err*.5; Rope[i-1]+=err; }
                    Rope[i]-=err;
                    // A loose cord can lift alongside the cat. Keep the links outside
                    // the body when a fast sweep stops or the anchor descends.
                    V arm=Rope[i]-root;
                    double reach=i*segment;
                    double floor=-.20*reach;
                    if (arm.Y<floor) {
                        arm.Y=floor;
                        previous[i].Y=Math.Min(previous[i].Y,root.Y+floor);
                    }
                    if (arm.Length<reach*.66) {
                        double side=arm.X<0 ? -1 : 1;
                        arm.X=side*Math.Sqrt(Math.Max(0,.4356*reach*reach-arm.Y*arm.Y));
                    }
                    Rope[i]=root+arm;
                }
            }
        }

        // Normally the center is tip + (0,48). Nudge only at extreme combinations
        // of cursor scale, turn, stretch and rope length to keep the art inside.
        public V WindowOrigin() {
            V origin=Tip-new V(220,172);
            if (Fish!=null) {
                for (int i=0;i<N;i++) Include(ref origin,Rope[i]);
            }
            if (Cursor!=null) Bounds(ref origin,Head);
            if (Fish!=null) Bounds(ref origin,Pendant);
            return new V(Math.Round(origin.X),Math.Round(origin.Y));
        }
        static void Bounds(ref V origin,Pose p) {
            Include(ref origin,p.Origin); Include(ref origin,p.Origin+p.X);
            Include(ref origin,p.Origin+p.Y); Include(ref origin,p.Origin+p.X+p.Y);
        }
        static void Include(ref V origin,V pt) {
            origin.X=Math.Min(pt.X-6,Math.Max(origin.X,pt.X-434));
            origin.Y=Math.Min(pt.Y-6,Math.Max(origin.Y,pt.Y-434));
        }
    }
}
