// H09 adaptation of the 0.1 global two-slot association and Pose.Read.
using System;
using System.Numerics;

namespace AuraHands
{
    public enum Visibility { Lost, Grace, Seen }
    public sealed class Track {
        public int Id {get; private set;}
        public Side Side {get;}
        public Visibility Visibility {get; private set;}
        public float Confidence {get; private set;}
        public long Last {get; private set;}
        public Vector2 Joint(int i) => new Vector2(points[i].X/aspect,points[i].Y);
        internal Pose raw;
        internal float SideScore;
        internal Vector2 Uv(Vector2 p) => new Vector2(p.X/aspect,p.Y);
        internal bool requireSide;
        internal readonly Vector2[] points=new Vector2[21];
        readonly JointFilter[] filters=new JointFilter[21];
        float aspect=1, right;
        Vector2 center,velocity;
        internal Track(Side side,Profile p) {
            Side=side;
            for(int i=0;i<21;i++) filters[i]=new JointFilter(p.MinCutoff,p.Beta);
        }
        internal double Cost(Observation o,long now) {
            if(o.Points==null) return double.PositiveInfinity;
            float match=Side==Side.Right?o.Right:1-o.Right;
            if(Visibility==Visibility.Lost)
                return match<.65f?double.PositiveInfinity:.5-.10*match-.05*o.Confidence;
            float dt=(now-Last)*.001f;
            float d=Vector2.Distance(o.Center,center+velocity*Math.Min(dt,.14f));
            // Proximity alone must never transfer ownership to the opposite hand.
            if(match<.2f || (requireSide || Visibility==Visibility.Grace) && match<.65f ||
                d>.15f+Math.Min(dt*1.4f,.22f))
                return double.PositiveInfinity;
            return d+.10*Math.Abs(o.Right-right)-.05*o.Confidence;
        }
        internal void Apply(Observation o,long now,int id,float ratio) {
            bool fresh=Visibility==Visibility.Lost, restart=Visibility!=Visibility.Seen;
            if(fresh) Id=id;
            aspect=ratio;
            float dt=(now-Last)*.001f;
            velocity=restart || dt<.001f ? default : velocity*.3f+(o.Center-center)*(.7f/dt);
            if(velocity.LengthSquared()>6.25f) velocity=Vector2.Normalize(velocity)*2.5f;
            center=o.Center;
            right=fresh ? o.Right : .8f*right+.2f*o.Right;
            Confidence=o.Confidence;
            SideScore=Side==Side.Left?1-o.Right:o.Right;
            Last=now;
            Visibility=Visibility.Seen;
            for(int i=0;i<21;i++) {
                if(restart) filters[i].Reset();
                points[i]=filters[i].Filter(o.Points[i],now*.001);
            }
            raw=Pose.Read(this,o.Points);
        }
        internal void Miss() { if(Visibility==Visibility.Seen) Visibility=Visibility.Grace; }
        internal void Expire() {
            Visibility=Visibility.Lost;
            SideScore=Confidence=0;
            velocity=center=default; raw=default;
            Array.Clear(points,0,21);
            foreach(var f in filters) f.Reset();
        }
    }

    internal sealed class PairTracker {
        internal readonly Track[] Hands;
        readonly Vector2[] l=new Vector2[21],r=new Vector2[21];
        readonly Profile cfg;
        int serial;
        internal PairTracker(Profile cfg) {
            this.cfg=cfg;
            Hands=new[]{new Track(Side.Left,cfg),new Track(Side.Right,cfg)};
        }
        internal void Frame(long now,ImageMap map,Observation first,Observation second,HandCounters counters) {
            var a=first.Convert(map,l,cfg.Confidence);
            var b=second.Convert(map,r,cfg.Confidence);
            if(first.Points!=null && a.Points==null)
                counters.Add(first.Confidence<cfg.Confidence?HandCount.LowScore:HandCount.InvalidPoints);
            if(second.Points!=null && b.Points==null)
                counters.Add(second.Confidence<cfg.Confidence?HandCount.LowScore:HandCount.InvalidPoints);
            if(a.Points==null) (a,b)=(b,a);
            int observed=(a.Points!=null?1:0)+(b.Points!=null?1:0);
            counters.Add(HandCount.Observations,observed);
            // Freeze ambiguous overlap instead of assigning by detector order.
            if(a.Points!=null && b.Points==null && Hands[0].Visibility!=Visibility.Lost &&
                Hands[1].Visibility!=Visibility.Lost &&
                Math.Abs(Hands[0].Cost(a,now)-Hands[1].Cost(a,now))<.025) {
                counters.Add(HandCount.Unassigned,observed);
                foreach(var t in Hands) t.Miss();
                return;
            }
            if(a.Points!=null && b.Points!=null && Vector2.Distance(a.Center,b.Center)<.08f &&
                (Math.Abs(a.Right-b.Right)<.38f ||
                 Math.Abs(Hands[0].Cost(a,now)+Hands[1].Cost(b,now)
                         -Hands[0].Cost(b,now)-Hands[1].Cost(a,now))<.025)) {
                counters.Add(HandCount.Unassigned,observed);
                foreach(var t in Hands) t.Miss();
                return;
            }
            double best=double.PositiveInfinity;
            int x=-1,y=-1;
            double Cost(int slot,int index) {
                var t=Hands[slot];
                return index<0 ? (t.Visibility==Visibility.Lost?.6:.7) : t.Cost(index==0?a:b,now);
            }
            for(int i=0;i<3;i++) for(int j=0;j<3;j++) {
                if(i==j && i!=2) continue;
                int left=i==2?-1:i, right=j==2?-1:j;
                double cost=Cost(0,left)+Cost(1,right);
                if(cost<best) { best=cost; x=left; y=right; }
            }
            counters.Add(HandCount.Unassigned,observed-(x>=0?1:0)-(y>=0?1:0));
            for(int i=0;i<2;i++) {
                var t=Hands[i];
                int n=i==0?x:y;
                if(n<0) t.Miss();
                else t.Apply(n==0?a:b,now,t.Visibility==Visibility.Lost?++serial:t.Id,map.aspect);
            }
        }
    }

    internal struct Pose {
        internal Vector2 Aim, Grip, Center, PalmUv, PinchUv;
        internal float Span,Angle,Ratio,Facing,Confidence,InnerGap,Reach,KnuckleReach;
        internal bool Point,Fist,Open,Corner,Edge;
        internal static Pose Read(Track hand,Vector2[] source=null) {
            var p=source??hand.points;
            var axis=p[9]-p[0];
            float span=(p[5]-p[17]).Length();
            float reach=float.MaxValue,knuckles=float.MaxValue;
            bool Straight(int tip) {
                float pip=(p[tip-2]-p[0]).Length(), distal=(p[tip]-p[0]).Length();
                float denominator=Math.Max(pip,.001f);
                reach=Math.Min(reach,distal/denominator);
                knuckles=Math.Min(knuckles,(p[tip-1]-p[0]).Length()/denominator);
                return distal>1.18f*pip && Vector2.Dot(p[tip]-p[tip-2],p[tip-2]-p[tip-3])>0;
            }
            int others=(Straight(12)?1:0)+(Straight(16)?1:0)+(Straight(20)?1:0);
            bool index=Straight(8);
            var a=p[5]-p[0]; var b=p[17]-p[0];
            float facing=(a.Y*b.X-a.X*b.Y)*(hand.Side==Side.Right?1:-1)/Math.Max(.00001f,a.Length()*b.Length());
            var u=p[4]-p[2]; var v=p[8]-p[5];
            return new Pose {
                Aim=hand.Uv(p[8]), Center=(p[9]+p[0])*.5f, Grip=(p[4]+p[8])*.5f,
                PalmUv=hand.Uv((p[9]+p[0])*.5f), PinchUv=hand.Uv((p[4]+p[8])*.5f),
                InnerGap=(p[3]-p[7]).Length()/Math.Max(span,.001f), Reach=reach,KnuckleReach=knuckles,
                Span=span, Confidence=hand.Confidence, Facing=facing,
                Angle=(float)Math.Atan2(-axis.Y,axis.X),Ratio=(p[4]-p[8]).Length()/Math.Max(span,.001f),
                Fist=!index && others==0, Open=index && others==3, Point=index && others==0,
                Edge=Math.Abs(facing)<.15f || span<.015f,
                Corner=index && others==0 && u.Length()>.35f*span &&
                    Math.Abs(Vector2.Dot(u,v))<.45f*u.Length()*v.Length()
            };
        }
    }
}
