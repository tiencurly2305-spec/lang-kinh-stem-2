using UnityEngine;
using V = System.Numerics.Vector2;
namespace AuraHands {
    // Plain owner. Plus chooses a lifecycle and supplies the shared timestamp.
    public sealed class H09Adapter {
        public HandPipeline Input {get; private set;}
        readonly V[] first=new V[21],second=new V[21];
        public void Start(string session,IPlus host,Profile profile=null) {
            if(Input!=null) throw new System.InvalidOperationException("Stop the previous session");
            Input=new HandPipeline(session,host,profile);
        }
        static Observation Convert(Vector2[] points,V[] dst,float right,float confidence) {
            if(points==null || points.Length!=21) return default;
            for(int i=0;i<21;i++) dst[i]=new V(points[i].x,points[i].y);
            return new Observation(dst,right,confidence);
        }
        public bool Submit(string session,long seq,long timestampMs,ImageMap map,
                           Vector2[] a,float rightA,float confidenceA,
                           Vector2[] b=null,float rightB=0,float confidenceB=0) {
            return Input!=null && Input.Frame(session,seq,timestampMs,map,
                   Convert(a,first,rightA,confidenceA),Convert(b,second,rightB,confidenceB));
        }
        public void Tick(long nowMs) => Input?.Tick(nowMs);
        public void Stop(long nowMs) { Input?.Stop(nowMs); Input=null; }
    }
}
