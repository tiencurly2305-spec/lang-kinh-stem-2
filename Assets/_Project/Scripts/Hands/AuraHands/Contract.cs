// Adapted from AURA Hands 0.1. Camera-independent contract, no scene APIs.
using System;
using System.Numerics;

namespace AuraHands
{
    public enum Gesture {
        Enter=1, Point, Hover, Tap, DoubleTap, Drag, Release, Grab, Drop, Twist,
        Push, Pull, Page, Scroll, PalmMenu, Transform, Enlarge, Shrink, Steer,
        Tilt, PullBoth, PushBoth, Separate, Assemble, Experiment, Resize, FrameRegion, Restore
    }
    public enum Mode { Normal, Tilt, Parts, Lab, Window, Region, Restore, Draw, Measure }
    public enum State { Idle, Hover, Selected, Grabbed, Dragging, Rotating, Scaling, Released, Lost }
    public enum Side { Unknown, Left, Right, Both }
    public enum Phase { Begin, Update, End, Cancel }
    [Flags] public enum Ability {
        Select=1, Move=2, Rotate=4, Transform=8, Navigate=16, Near=32, Depth=64, Details=128,
        Part=256, Corner=512, Tool=1024, Stroke=2048
    }
    public struct Hit {
        public string Id, Parent, Socket;
        public Ability Can;
        public bool Has(Ability a) => !string.IsNullOrEmpty(Id) && (Can & a)==a;
        public bool Exists => !string.IsNullOrEmpty(Id);
    }
    public struct Context {
        public Mode Mode;
        public bool AllowPair, AllowMenu, DepthReliable, HeadMoving, SocketAligned, Compatible, Confirm, Cancel;
        public bool Suspended; // another input source owns the action, or paused
        public string Scope;   // stable ID of the authorized region / reset scope
    }
    public interface IPlus {
        Hit UI(Side hand,Vector2 uv);
        Hit World(Side hand,Vector2 uv);
        bool Alive(string targetId);
        Context Permissions(Hit left,Hit right);
        void Send(Intent intent);
    }
    // Optional lookup when the pointer moves off a captured ID. Never redirects the capture.
    public interface ICapturedHit {
        bool TryGetCaptured(Side hand,string targetId,out Hit current);
    }
    // Optional stable navigation destination when swiping across selectable children.
    public interface INavigationHit {
        string NavigationTarget(Hit hit);
    }
    public struct Intent {
        public string session, targetId, secondTargetId;
        public long seq, timestampMs;
        public Side hand;
        public Gesture kind;
        public Phase phase;
        public float confidence, value, relativeDepth;
        public bool hasDepth;
        public Mode mode;
        public Region bounds;
        public Vector2 uv, otherUv, deltaUv;
        public bool rebase;
        public string code => Codes[(int)kind];
        static readonly string[] Codes={"00","01","02","03","04","05","06","07","08","09","10",
            "11","12","13","14","15","16","17","18","19","20","21","22","23","24","25","26","27","28"};
    }
    [Serializable] public sealed class Profile {
        public int GraceMs=250, HoldMs=240, DoubleMs=320, PalmMs=500, SwipeMs=350, CooldownMs=450;
        public float Close=.27f, Open=.45f, Confidence=.6f, MinDistance=.04f, Twist=.20f;
        public float MinScale=.25f, MaxScale=4f, ScaleRate=4f, Swipe=.16f;
        public int RegionMs=350, RestoreMs=800, ConfirmMs=2500;
        public bool AdaptiveRelease=true;
        public float MinCutoff=1.5f, Beta=8f;
        internal void Check() {
            if(!(Close>0 && Close<Open && Open<2 && Confidence>=.5f && Confidence<=1 &&
                RegionMs>0 && RestoreMs>=400 && ConfirmMs>=200 && GraceMs>=100 && GraceMs<=1000 && HoldMs>=120 && DoubleMs>0 && PalmMs>=200 &&
                MinDistance>.005f && MinDistance<.5f && MinScale>0 && MinScale<1 && MaxScale>1 &&
                MaxScale<=10 && ScaleRate>0 && ScaleRate<=30 && SwipeMs>0 && Swipe>.04f && !float.IsInfinity(Swipe) &&
                CooldownMs>=0 && Twist>.01f && !float.IsInfinity(Twist) && MinCutoff>0 && MinCutoff<=100 && Beta>=0 && Beta<=100))
                throw new ArgumentException("Invalid H09 profile");
        }
        internal Profile Copy() { Check(); return (Profile)MemberwiseClone(); }
    }
    // Row-major 2x3 affine from normalized full buffer to upright view, upper-left origin.
    public struct ImageMap {
        public float a,b,c,d,e,f,aspect;
        public bool swapLabels;
        public Vector2 Map(Vector2 p) => new Vector2(a*p.X+b*p.Y+c,d*p.X+e*p.Y+f);
        public bool Valid => aspect>=.2f && aspect<=5 && Math.Abs(a*e-b*d)>1e-6f &&
            Math.Abs(a)+Math.Abs(b)+Math.Abs(c)+Math.Abs(d)+Math.Abs(e)+Math.Abs(f)<100;
        // A change of view is not hand motion. Check all four corners of the affine map.
        internal bool Discontinuous(ImageMap old) {
            if(!old.Valid) return false;
            if(swapLabels!=old.swapLabels || Math.Abs(aspect-old.aspect)>.001f ||
               a*old.a+d*old.d<=0 || b*old.b+e*old.e<=0 ||
               (a*e-b*d)*(old.a*old.e-old.b*old.d)<=0) return true;
            const float limit=.04f*.04f;
            return Vector2.DistanceSquared(Map(Vector2.Zero),old.Map(Vector2.Zero))>=limit ||
                   Vector2.DistanceSquared(Map(Vector2.One),old.Map(Vector2.One))>=limit ||
                   Vector2.DistanceSquared(Map(Vector2.UnitX),old.Map(Vector2.UnitX))>=limit ||
                   Vector2.DistanceSquared(Map(Vector2.UnitY),old.Map(Vector2.UnitY))>=limit;
        }
        // Rotate clockwise then unmirror horizontally, then place the crop in view UV.
        public static ImageMap Crop(float x,float y,float width,float height,int degrees,
                                     bool mirror,float aspect,bool swapLabels) {
            if(!(width>0 && height>0)) throw new ArgumentException("empty crop");
            Vector2 Apply(float u,float v) {
                switch(degrees) {
                    case 90: (u,v)=(1-v,u); break;
                    case 180: (u,v)=(1-u,1-v); break;
                    case 270: (u,v)=(v,1-u); break;
                    case 0: break;
                    default: throw new ArgumentException("rotation");
                }
                return new Vector2(x+(mirror?1-u:u)*width,y+v*height);
            }
            var p=Apply(0,0); var q=Apply(1,0)-p; var r=Apply(0,1)-p;
            return new ImageMap { a=q.X,b=r.X,c=p.X,d=q.Y,e=r.Y,f=p.Y,aspect=aspect,swapLabels=swapLabels };
        }
    }
    public struct Observation {
        public Vector2[] Points; // 21 normalized image points in MediaPipe order
        public float Right, Confidence;
        public Observation(Vector2[] points,float right,float confidence) {
            Points=points; Right=right; Confidence=confidence;
        }
        internal Observation Convert(ImageMap map,Vector2[] dst,float min) {
            if(Points==null || Points.Length!=21 || !(Confidence>=min && Confidence<=1 &&
                Right>=0 && Right<=1)) return default;
            for(int i=0;i<21;i++) {
                var raw=Points[i];
                if(!(raw.X>=0 && raw.Y>=0 && raw.X<=1 && raw.Y<=1)) return default;
                var p=map.Map(raw);
                if(!(p.X>=0 && p.Y>=0 && p.X<=1 && p.Y<=1)) return default;
                dst[i]=new Vector2(p.X*map.aspect,p.Y);
            }
            if(Vector2.Distance(dst[5],dst[17])<.015f || Vector2.Distance(dst[0],dst[9])<.015f) return default;
            return new Observation(dst,map.swapLabels?1-Right:Right,Confidence);
        }
        internal Vector2 Center => (Points[0]+Points[9])*.5f;
    }
}
