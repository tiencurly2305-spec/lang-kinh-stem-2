using System;
using V=System.Numerics.Vector3;
namespace BB10 {
// Optional fallback for detectors with side labels but no persistent track IDs.
// Fails closed near an ambiguous match. No assignment based on left/right screen order.
public sealed class Association {
    sealed class Track {
        public V Last,Velocity;
        public long Stamp;
        public int Id;
        public float Error(Sample h) {
            long gap=h.Ms-Stamp;
            if(Id==0 || gap>350 || gap<=0) return float.PositiveInfinity;
            return V.Distance(Last+Velocity*Math.Min(gap,100),h.Center);
        }
        public void Bind(Sample h,ref int counter) {
            long gap=h.Ms-Stamp;
            if(Id==0 || gap>350) {Id=++counter;Velocity=V.Zero;}
            else Velocity=(h.Center-Last)/gap;
            h.Track=Id; Last=h.Center;Stamp=h.Ms;
        }
    }
    readonly Track[] tracks={new Track(),new Track()};
    int serial,epoch=-1;
    bool Ready(Sample h,long now) {
        if(h==null || h.Side<0 || h.Side>1 || h.Epoch!=epoch || h.Ms>now || now-h.Ms>100) return false;
        h.Track=1;
        bool valid=h.Valid;
        h.Track=0;
        if(!valid) return false;
        Track own=tracks[h.Side],other=tracks[1-h.Side];
        if(own.Id!=0 && h.Ms<=own.Stamp) return false;
        float error=own.Error(h);
        if(float.IsInfinity(error)) return other.Error(h)>.07f;
        return error<.16f && error+.015f<other.Error(h);
    }
    public void Assign(long now,int generation,Sample a,Sample b) {
        if(a!=null) a.Track=0;
        if(b!=null) b.Track=0;
        if(generation<epoch) return;
        if(epoch!=generation) {epoch=generation;tracks[0].Id=tracks[1].Id=0;}
        bool first=Ready(a,now),second=Ready(b,now);
        if(first && second && (a.Side==b.Side || V.Distance(a.Center,b.Center)<.025f)) return;
        if(first) tracks[a.Side].Bind(a,ref serial);
        if(second) tracks[b.Side].Bind(b,ref serial);
    }
}
}
