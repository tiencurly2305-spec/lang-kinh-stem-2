using System;
using System.Numerics;

namespace AuraHands {
    public struct Region {
        public Vector2 min,max;
        public Vector2 Center => (min+max)*.5f;
        public Vector2 Size => max-min;
        public static Region Between(Vector2 a,Vector2 b) =>
            new Region { min=Vector2.Min(a,b),max=Vector2.Max(a,b) };
        // Bounds in normalized view UV. Keep the resized window entirely on screen.
        public Region Fit(Vector2 smallest,Vector2 largest) {
            if(!(smallest.X>0 && smallest.Y>0 && largest.X>=smallest.X && largest.Y>=smallest.Y &&
                 largest.X<=1 && largest.Y<=1)) throw new ArgumentException("window bounds");
            var half=Vector2.Clamp(Size,smallest,largest)*.5f;
            var mid=Vector2.Clamp(Center,half,Vector2.One-half);
            return new Region {min=mid-half,max=mid+half};
        }
    }
    public static class VirtualDepthMotion {
        // Use palm span as a control signal. The virtual offset is a bounded UI gain,
        // independent of camera intrinsics and hand distance.
        public static bool TryOffset(Intent intent,out float offset) {
            offset=0;
            if(!intent.hasDepth || (intent.phase!=Phase.Begin && intent.phase!=Phase.Update) ||
               !(intent.value>=.25f && intent.value<=4f))
                return false;

            bool push=intent.kind==Gesture.Push || intent.kind==Gesture.PushBoth;
            bool pull=intent.kind==Gesture.Pull || intent.kind==Gesture.PullBoth;
            bool pair=intent.kind==Gesture.PushBoth || intent.kind==Gesture.PullBoth;
            bool validHand=pair ? intent.hand==Side.Both : intent.hand==Side.Left || intent.hand==Side.Right;
            if(!validHand || (!push && !pull) ||
               (push && intent.value<=1.25f) || (pull && intent.value>=.8f))
                return false;

            offset=Math.Clamp((intent.value-1f)*.5f,-.25f,.25f);
            return true;
        }
    }

    public struct Measurement {
        public float distance,radians;
        public bool worldMetres;
        // Call only with two positions on calibrated virtual geometry in the same Unity space.
        public static bool FromScene(Vector3 a,Vector3 b,Vector3 reference,out Measurement m) {
            m=default;
            var v=b-a;
            float d=v.Length(), len=reference.Length();
            if(!(d>1e-6f && d<1e6f && len>1e-6f && len<1e6f)) return false;
            float cos=Vector3.Dot(v,reference)/(len*d);
            m=new Measurement {distance=d, radians=(float)Math.Acos(Math.Max(-1,Math.Min(1,cos))),worldMetres=true};
            return true;
        }
    }
    public sealed partial class HandPipeline {
        public bool TryMeasure(out Measurement m) {
            m=default;
            if(closed || ctx.Mode!=Mode.Measure || !left.Seen || !right.Seen || ctx.HeadMoving ||
                !left.pointing || !right.pointing || !ctx.AllowPair) return false;
            var d=(right.pose.Aim-left.pose.Aim)*new Vector2(aspect,-1);
            if(d.Length()<cfg.MinDistance) return false;
            m.distance=d.Length(); m.radians=(float)Math.Atan2(d.Y,d.X);
            return true;
        }
    }
    // Preview buffer owned by Plus. Send only samples projected by Plus onto an approved drawing plane
    // or into a virtual volume. A cancel removes the incomplete stroke.
    public sealed class AirStroke {
        public readonly Vector3[] Points;
        public int Count {get;private set;}
        public bool Complete {get;private set;}
        public bool Full => Count==Points.Length;
        readonly Side side;
        readonly string session;
        string target;
        long seq;
        public AirStroke(string session,Side hand,int capacity=1024) {
            if(hand!=Side.Left && hand!=Side.Right || capacity<2) throw new ArgumentException();
            this.session=session; side=hand; Points=new Vector3[capacity];
        }
        public bool Accept(Intent e,Vector3 positionMetres,float spacingMetres=.002f) {
            if(e.kind!=Gesture.Drag || e.hand!=side || e.session!=session || e.seq<=seq) return false;
            seq=e.seq;
            if(e.phase==Phase.Begin && e.mode==Mode.Draw) {
                target=e.targetId; Count=0; Complete=false;
            }
            if(target==null || e.targetId!=target) return false;
            if(e.phase==Phase.Cancel || e.mode!=Mode.Draw) {
                target=null; Count=0; Complete=false; return false;
            }
            if(e.phase==Phase.End) { target=null; return Complete=Count>=2; }
            if(Full || !(positionMetres.LengthSquared()<1e10f) ||
               Count>0 && Vector3.DistanceSquared(Points[Count-1],positionMetres)<spacingMetres*spacingMetres) return false;
            Points[Count++]=positionMetres;
            return true;
        }
    }
}
