using System;
using V = System.Numerics.Vector3;

namespace BB10 {
public enum G { Enter=1, Point, Hover, Tap, DoubleTap, Drag, Release, Grab, Drop,
    Twist, Push, Pull, Page, Scroll, PalmMenu, Transform, Enlarge, Shrink, Steer,
    Tilt, PullBoth, PushBoth, Separate, Assemble, Experiment, Resize, FrameRegion, Restore }

public sealed class Item {
    public V Position, Home;
    public float Scale=1, Roll, Pitch, Scroll, Zoom=1;
    public int Page, Clicks, Doubles, Owners, Suspended;
    public bool UI, Movable=true, Panel, Lens, Socket, Detached, Enabled=true, CanTilt;
    public V Axis=V.UnitX;
    public Bottle Source, Cup;
    public bool Open, OverCup;
    public void Reset() {
        Position=Home; Scale=Zoom=1; Roll=Pitch=Scroll=0; Page=0; Detached=false;
    }
}

// Input in metres, same coordinate space as ray hits. Track is stable across crossings.
public sealed class Sample {
    public int Side, Track, Epoch;
    public long Ms;
    public V[] P;
    public float Confidence;
    public bool Depth, Near, Corner, Aligned;
    public Item Hit;
    public V Center => (P[5]+P[17])*.5f;
    public float Width => V.Distance(P[5],P[17]);
    public bool Valid {
        get {
            if(P==null || P.Length!=21 || Track<=0 || !(Confidence>=.75f && Confidence<=1)) return false;
            foreach(V v in P) if(!(v.LengthSquared()<1e8f)) return false;
            return Width>.025f && Width<.16f && V.Distance(P[8],P[6])>.005f;
        }
    }
    public V Ray => V.Normalize(P[8]-P[6]);
    public float Gap => V.Distance(P[8],P[4])/Width;
    public bool Fist {
        get {
            for(int i=8;i<=20;i+=4) if(V.Distance(P[i],P[0])>=V.Distance(P[i-2],P[0])) return false;
            return true;
        }
    }
    public bool Point => V.Dot(Ray,V.Normalize(P[6]-P[5]))>.72f;
    public bool Palm(V forward) {
        for(int i=8;i<=20;i+=4) if(V.Distance(P[i],P[0])<=V.Distance(P[i-2],P[0])) return false;
        V normal=V.Normalize(V.Cross(P[5]-P[0],P[17]-P[0]));
        return Gap>.48f && V.Dot(normal,forward)*(Side==0?1:-1)>.68f;
    }
}

public sealed class Hands {
    sealed class Slot {
        public int Id, Bit;
        public Item Held, Focus, LastTap;
        public Sample Now;
        public V Previous, Span, Finger, Start, HoverAt;
        public bool Closed, Grip, Armed=true, Menu, Changed;
        public long Seen, Since, Tapped;
        public void End(bool arm) {
            if(Held!=null) { Held.Owners &= ~Bit; Held.Suspended &= ~Bit; }
            Held=Focus=LastTap=null; Menu=Closed=false; Armed=arm; Now=null;
        }
        public void Baseline() {
            Previous=Now.Center; Span=Now.P[17]-Now.P[5]; Finger=Now.P[9]-Now.P[0];
        }
    }
    readonly Slot[] slots={new Slot{Bit=1},new Slot{Bit=2}};
    public Action<G,int,Item> On;
    readonly Sample[] batch=new Sample[2];
    public bool World {get; private set;}
    public Item Preview {get; private set;}
    public bool Menu(int side)=>slots[side].Menu;
    long last=-1;
    int epoch=-1;
    V right, up, forward;
    bool depth;
    float dt;
    public void Stop() {
        foreach(var s in slots) s.End(false);
        World=false; Preview=null;
    }
    public bool Place(Item t,bool confirm) {
        if(!confirm) {Preview=null;return false;}
        if(!World || t==null || t.UI || !t.Enabled || t.Owners!=0) return false;
        if(Preview!=t) {Preview=t;return false;}
        t.Home=t.Position; Preview=null; return true;
    }
    public bool Button(Item t,bool restore,bool confirm) {
        if(t==null || !t.Enabled || (!World&&!t.UI) || t.Owners!=0 || !confirm) return false;
        if(!restore && (!t.Socket || !t.Detached)) return false;
        t.Reset(); On?.Invoke(restore?G.Restore:G.Assemble,0,t); return true;
    }
    public void Frame(long ms,int generation,bool anchored,bool stable,V cameraForward,V cameraUp,
                      Sample a=null,Sample b=null) {
        if(ms<0 || generation<epoch) return;
        if(!anchored) {World=false; Preview=null; foreach(var s in slots) if(s.Held!=null&&!s.Held.UI) s.End(false);}
        if(ms<=last && generation==epoch) return;
        if(epoch>=0 && generation!=epoch) {
            Stop();
            foreach(var slot in slots) slot.Id=0;
        }
        if(last>=0 && ms-last>350) Stop();
        dt=Math.Max(0,Math.Min(ms-last,80))*.001f;
        last=ms; epoch=generation;
        forward=V.Normalize(cameraForward); right=V.Normalize(V.Cross(cameraUp,forward)); up=V.Cross(forward,right);
        if(!(right.LengthSquared()>.99f)) {Stop();return;}
        World=anchored; depth=stable;
        if(a!=null && (a.Epoch!=epoch || a.Ms>ms || ms-a.Ms>100)) a=null;
        if(b!=null && (b.Epoch!=epoch || b.Ms>ms || ms-b.Ms>100)) b=null;
        if(a!=null && !a.Valid) a=null;
        if(b!=null && !b.Valid) b=null;
        if(a!=null && b!=null && (a.Side==b.Side || a.Track==b.Track)) a=b=null;
        for(int i=0;i<2;i++) batch[i]=a?.Side==i?a:b?.Side==i?b:null;
        for(int i=0;i<2;i++) {
            var h=batch[i];
            var s=slots[i];
            if(h!=null && (!h.Valid || h.Epoch!=epoch || h.Ms>ms || ms-h.Ms>100 ||
                (s.Id!=0 && h.Ms<=s.Seen) || slots[1-i].Id==h.Track)) h=null;
            Read(s,h);
        }
        var l=slots[0]; var r=slots[1];
        if(l.Held!=null && l.Held==r.Held) Pair(l,r);
        else foreach(var s in slots) if(s.Held!=null && s.Now!=null && !s.Changed) Move(s);
        foreach(var s in slots) if(s.Now!=null) s.Baseline();
    }
    void Read(Slot s,Sample h) {
        s.Now=null; s.Menu=s.Changed=false;
        if(s.Held!=null && !s.Held.Enabled) s.End(false);
        if(s.Id!=0 && last-s.Seen>350) {s.End(false);s.Id=0;}
        if(h==null || (s.Id!=0 && s.Id!=h.Track) || (s.Held!=null&&!s.Held.UI&&!h.Depth)) {
            if(s.Held!=null) s.Held.Suspended|=s.Bit;
            s.Focus=s.LastTap=null;
            return;
        }
        s.Now=h;
        if(s.Id==0) On?.Invoke(G.Enter,s.Bit,null);
        s.Id=h.Track; s.Seen=h.Ms;
        Item t=h.Hit;
        if(t!=null && (!t.Enabled || (!t.UI && (!World||!h.Depth)))) t=null;
        bool grip=h.Fist && (s.Grip&&s.Closed || h.Near);
        bool closed=grip || h.Gap<(s.Closed?.48f:.28f);
        if(!s.Armed) {s.Armed=!closed;return;}
        if(s.Held!=null && h.Fist && !s.Grip) {
            s.Held.Suspended|=s.Bit;return;
        }
        if(s.Held!=null && (s.Held.Suspended&s.Bit)!=0) {
            s.Held.Suspended&=~s.Bit; s.Changed=true; s.Start=h.Center;
            if(!closed || grip!=s.Grip) {s.End(!closed);return;}
        }
        if(!closed) {
            if(s.Held!=null) {
                var old=s.Held;
                old.Owners&=~s.Bit; s.Held=null;
                On?.Invoke(s.Grip?G.Drop:G.Release,s.Bit,old);
                if(old.Owners==0 && old.Detached && h.Aligned && t==old && V.Distance(old.Position,old.Home)<.025f)
                    Button(old,false,true);
            }
            s.Closed=false;
            if(h.Point) On?.Invoke(G.Point,s.Bit,t);
            if(h.Palm(forward)) {s.Menu=true; On?.Invoke(G.PalmMenu,s.Bit,null);}
            if(!h.Point || t==null) {s.Focus=null;return;}
            if(s.Focus!=t) {s.Focus=t;s.Since=last;s.HoverAt=h.Center;}
            if(last-s.Since>=120) On?.Invoke(G.Hover,s.Bit,t);
            V d=h.Center-s.HoverAt;
            float x=V.Dot(d,right), y=V.Dot(d,up);
            if(t.Panel && t.Owners==0 && Math.Max(Math.Abs(x),Math.Abs(y))>.04f) {
                if(Math.Abs(x)>2*Math.Abs(y)) {t.Page+=Math.Sign(x); On?.Invoke(G.Page,s.Bit,t);}
                if(Math.Abs(y)>2*Math.Abs(x)) {t.Scroll+=y; On?.Invoke(G.Scroll,s.Bit,t);}
                s.HoverAt=h.Center;
            }
            return;
        }
        if(s.Closed) return;
        s.Closed=true; s.Grip=grip;s.Focus=null;
        if(t==null || t.Suspended!=0 || (h.Fist&&!grip)) return;
        if(!grip && t.Owners==0) {
            t.Clicks++; On?.Invoke(G.Tap,s.Bit,t);
            if(t==s.LastTap && last-s.Tapped<=320) {t.Doubles++; On?.Invoke(G.DoubleTap,s.Bit,t); s.LastTap=null;}
            else {s.LastTap=t;s.Tapped=last;}
        }
        if(!t.Enabled || !t.Movable || (t.Owners!=0 &&
            ((t.Socket&&!t.Detached) || ((t.Panel||t.Lens) && (!h.Corner || batch[1-h.Side]?.Corner!=true))))) return;
        s.Held=t; t.Owners|=s.Bit; s.Start=h.Center; s.Changed=true;
        if(grip) On?.Invoke(G.Grab,s.Bit,t);
    }
    float Angle(V a,V b,V axis)=>(float)(Math.Atan2(V.Dot(axis,V.Cross(a,b)),V.Dot(a,b))*180/Math.PI);
    void Move(Slot s) {
        var t=s.Held; var h=s.Now;
        V d=h.Center-s.Previous;
        if(d.Length()>.18f) {s.Start=h.Center;return;}
        if(t.Socket&&!t.Detached) {
            V pull=h.Center-s.Start;
            if(!depth || !(V.Dot(pull,V.Normalize(t.Axis))>Math.Max(.055f,.85f*pull.Length()))) return;
            t.Detached=true; d=pull; On?.Invoke(G.Separate,s.Bit,t);
        }
        float z=V.Dot(d,forward);
        if(!depth) d-=forward*z;
        if(d.Length()>.001f) {t.Position+=d; On?.Invoke(G.Drag,s.Bit,t);}
        if(depth && Math.Abs(z)>.012f) On?.Invoke(z>0?G.Push:G.Pull,s.Bit,t);
        float roll=Angle(s.Span,h.P[17]-h.P[5],forward);
        if(Math.Abs(roll)>1 && Math.Abs(roll)<70) {t.Roll+=roll;On?.Invoke(G.Twist,s.Bit,t);}
        float tilt=Angle(s.Finger,h.P[9]-h.P[0],right);
        if(t.CanTilt && Math.Abs(tilt)>1 && Math.Abs(tilt)<70) {t.Pitch+=tilt;On?.Invoke(G.Tilt,s.Bit,t);}
        if(depth && t.Open && t.CanTilt && Math.Abs(t.Pitch)>45 && t.OverCup && t.Source!=null &&
           t.Source.Transfer(t.Cup,dt*10)>0) On?.Invoke(G.Experiment,s.Bit,t);
    }
    void Pair(Slot l,Slot r) {
        var t=l.Held;
        if(l.Now==null || r.Now==null || l.Changed || r.Changed || t.Suspended!=0) return;
        V a=r.Previous-l.Previous,b=r.Now.Center-l.Now.Center;
        if(a.Length()<.06f || b.Length()<.06f || V.Dot(a,b)<=0) return;
        V dl=l.Now.Center-l.Previous,dr=r.Now.Center-r.Previous;
        if(Math.Max(dl.Length(),dr.Length())>.18f) return;
        bool corners=l.Now.Corner && r.Now.Corner;
        if((t.Lens || t.Panel) && !corners) return;
        float ratio=b.Length()/a.Length();
        if(Math.Abs(ratio-1)>.01f) {
            if(t.Lens) {t.Zoom=Math.Clamp(t.Zoom*ratio,1,12); On?.Invoke(G.FrameRegion,3,t);}
            else {
                t.Scale=Math.Clamp(t.Scale*ratio,.2f,5);
                On?.Invoke(t.Panel?G.Resize:ratio>1?G.Enlarge:G.Shrink,3,t);
            }
        }
        float angle=Angle(a,b,forward);
        if(Math.Abs(angle)>1) {t.Roll+=angle;On?.Invoke(G.Steer,3,t);}
        V delta=(dl+dr)*.5f;
        if(!depth) delta-=forward*V.Dot(delta,forward);
        t.Position+=delta;
        On?.Invoke(G.Transform,3,t);
        float z=V.Dot(dl,forward),w=V.Dot(dr,forward);
        if(depth && z*w>0 && Math.Min(Math.Abs(z),Math.Abs(w))>.012f)
            On?.Invoke(z>0?G.PushBoth:G.PullBoth,3,t);
    }
}
}
