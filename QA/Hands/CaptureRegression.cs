using System;
using System.Collections.Generic;
using System.Numerics;
using AuraHands;

sealed class CaptureRegression : IPlus, ICapturedHit {
    string parent="model",socket="joint";
    bool alive=true, capOpen, missWorld;
    bool receiverAligned=true, moveOnly;
    readonly List<Intent> events=new List<Intent>();
    readonly HandPipeline pipe;
    readonly Mode mode;
    int frame;
    CaptureRegression(Mode mode,bool legacyHost=false) {
        this.mode=mode;
        pipe=new HandPipeline("test",legacyHost?new LegacyHost(this):this);
    }
    public Hit UI(Side side,Vector2 uv)=>mode==Mode.Window || moveOnly?Part(side):default;
    public Hit World(Side side,Vector2 uv)=>missWorld?default:Part(side);
    Hit Part(Side side)=>new Hit {
        Id=side.ToString(),Parent=moveOnly?side.ToString():mode==Mode.Lab?"Left":parent,Socket=socket,
        Can=moveOnly?Ability.Move:Ability.Select | Ability.Details | Ability.Move | Ability.Near | (mode==Mode.Lab?Ability.Rotate|(side==Side.Right?Ability.Tool:0):0) | (mode==Mode.Window?Ability.Corner:Ability.Transform|Ability.Part)
    };
    public bool Alive(string id)=>id!="model" || alive;
    public bool TryGetCaptured(Side side,string id,out Hit hit) {
        hit=Part(side);
        return hit.Id==id;
    }
    public Context Permissions(Hit a,Hit b)=>new Context {Mode=mode,Scope=mode==Mode.Lab?"Left":null,AllowPair=true,Compatible=true,SocketAligned=receiverAligned,Confirm=capOpen};
    public void Send(Intent e)=>events.Add(e);
    static Observation Hand(float x,bool open,float dy) {
        var p=new Vector2[21];
        Array.Fill(p,new Vector2(x,.5f));
        p[0].Y=.62f;
        p[5].X-=.06f; p[17].X+=.06f;
        p[6].Y=.43f; p[8].Y=.34f;
        p[4]=p[8]; if(open) p[4].X+=.10f;
        for(int i=0;i<p.Length;i++) p[i].Y+=dy;
        return new Observation(p,x>.5f?1:0,1);
    }
    void Sample(bool open=false,bool missing=false,float shift=0,float dy=0) {
        frame++;
        if(!pipe.Frame("test",frame,frame*40,ImageMap.Crop(0,0,1,1,0,false,1,false),
            Hand(.3f-shift,open,dy),missing?default:Hand(.7f+shift,open,-dy))) throw new Exception("Frame");
    }
    void Check(bool reparent,bool missing) {
        for(int i=0;i<24;i++) Sample(i<4,false,i<15?0:.06f);
        Gesture kind=mode==Mode.Window?Gesture.Resize:Gesture.Transform;
        if(!events.Exists(e=>e.kind==kind && e.phase==Phase.Begin)) throw new Exception("No "+kind);
        events.Clear();
        if(reparent) parent="replacement"; else alive=false;
        Sample(false,missing,.06f);
        if(events.FindAll(e=>e.kind==kind && e.phase==Phase.Cancel).Count!=1)
            throw new Exception("Expected immediate cancel "+mode+" "+reparent+" "+missing);
        alive=true;
        for(int i=0;i<16;i++) Sample(false,false,.06f);
        if(events.Exists(e=>e.phase!=Phase.Cancel && (e.kind==kind || e.kind==Gesture.Drag ||
            e.kind==Gesture.Release || e.kind==Gesture.Tap))) throw new Exception("Reused capture");
        for(int i=0;i<30;i++) Sample(i<10,false,i<23?0:.06f);
        if(!events.Exists(e=>e.kind==kind && e.phase==Phase.Begin)) throw new Exception("Recovery");
    }
    void Motion(Gesture kind,float shift,float dy=0,bool missingParent=false) {
        for(int i=0;i<16;i++) Sample(i<4);
        alive=!missingParent;
        for(int i=1;i<=16;i++) Sample(false,false,shift*Math.Min(i,8)/8,dy*Math.Min(i,8)/8);
        bool parts=mode==Mode.Parts;
        var hits=events.FindAll(e=>e.kind==kind && e.phase==(parts?Phase.End:Phase.Begin));
        if(hits.Count!=(missingParent?0:1) || hits.Exists(e=>e.targetId!=(parts?"Left":"model")))
            throw new Exception(kind+" count "+hits.Count+" missing parent "+missingParent);
    }
    void Single(bool fist) {
        for(int i=0;i<42;i++) {
            bool open=i<5 || i>=28;
            var a=Hand(i<20?.3f:.34f,open || fist,0);
            if(fist && !open) a.Points[8].Y=.52f;
            if(open) for(int j=10;j<=18;j+=4) {
                a.Points[j].Y=.43f;
                a.Points[j+2].Y=.34f;
            }
            pipe.Frame("test",i+1,40*i,ImageMap.Crop(0,0,1,1,0,false,1,false),a);
        }
        var carry=fist?Gesture.Grab:Gesture.Drag;
        var release=fist?Gesture.Drop:Gesture.Release;
        if(!events.Exists(e=>e.kind==carry && e.phase==Phase.Update && e.targetId=="Left") ||
           events.FindAll(e=>e.kind==release && e.phase==Phase.End && e.targetId=="Left").Count!=1)
            throw new Exception("Single "+carry);
    }
    void Bottle(bool loseCap) {
        for(int i=0;i<36;i++) {
            var cap=Hand(.7f,i<4,0);
            if(i>=18) cap.Points[9].X+=.11f;
            pipe.Frame("test",i+1,40*i,ImageMap.Crop(0,0,1,1,0,false,1,false),
                Hand(.3f,i<4,0),loseCap && i==19?default:cap);
        }
        if(events.FindAll(e=>e.kind==Gesture.Experiment && e.phase==Phase.End && e.value==-1 &&
            e.targetId=="Left" && e.secondTargetId=="Right").Count!=(loseCap?0:1))
            throw new Exception("Bottle "+loseCap);
    }
    void DeadAtContact(bool fist) {
        alive=false;
        for(int i=0;i<32;i++) {
            if(i==17) alive=true;
            var a=Hand(.3f,i<5 || fist,0);
            if(fist && i>=5) a.Points[8].Y=.52f;
            if(!pipe.Frame("test",i+1,i*40,ImageMap.Crop(0,0,1,1,0,false,1,false),a))
                throw new Exception("Contact frame");
        }
        if(events.Exists(e=>e.kind==Gesture.Grab || e.kind==Gesture.Drag ||
            e.kind==Gesture.Drop || e.kind==Gesture.Release))
            throw new Exception("Captured unavailable parent "+mode+" fist="+fist);
    }
    void DelayedTap(bool change,bool twice) {
        for(int i=0;i<36;i++) {
            if(change && i==12) {
                if(mode==Mode.Parts) socket="other";
                else parent="replacement";
            }
            Sample(i<4 || i>=9 && (!twice || i<14 || i>=19),true);
        }
        var taps=events.FindAll(e=>e.kind==Gesture.Tap || e.kind==Gesture.DoubleTap);
        int expected=change && !twice?0:1;
        if(taps.Count!=expected || taps.Exists(e=>e.targetId!="Left" ||
            e.kind!=(twice && !change?Gesture.DoubleTap:Gesture.Tap)))
            throw new Exception("Tap "+mode+" change="+change+" twice="+twice+" got "+string.Join(",",taps.ConvertAll(e=>e.kind)));
    }
    void IndependentDrag() {
        moveOnly=true;
        for(int i=0;i<29;i++) Sample(i<5, i>=20, i<14?0:.06f);
        foreach(var side in new[]{Side.Left,Side.Right}) {
            if(!events.Exists(e=>e.kind==Gesture.Drag && e.phase==Phase.Update &&
                e.hand==side && e.targetId==side.ToString() && e.deltaUv.Length()>.02f))
                throw new Exception("Independent drag "+side);
        }
        if(events.Exists(e=>e.kind==Gesture.Transform || e.kind==Gesture.Release))
            throw new Exception("Independent drags were combined or released");
        if(!events.Exists(e=>e.kind==Gesture.Drag && e.phase==Phase.Cancel && e.hand==Side.Right) ||
            !events.Exists(e=>e.kind==Gesture.Drag && e.phase==Phase.Update &&
                e.hand==Side.Left && e.timestampMs>1000))
            throw new Exception("Occlusion must only cancel the lost hand");
    }
    void Pour(bool loseCap) {
        capOpen=true;
        for(int i=0;i<45;i++) {
            var bottle=Hand(.3f,i<5,0);
            if(i>=22) bottle.Points[9].X+=.12f;
            if(i==35 && !loseCap) receiverAligned=false;
            pipe.Frame("test",i+1,40*i,ImageMap.Crop(0,0,1,1,0,false,1,false),
                bottle,loseCap && i>=35?default:Hand(.7f,i<5,0));
        }
        if(!events.Exists(e=>e.kind==Gesture.Experiment && e.phase==Phase.Begin && e.value>0 &&
            e.targetId=="Left" && e.secondTargetId=="Right"))
            throw new Exception("Expected positive pour intent");
        if(events.FindAll(e=>e.kind==Gesture.Experiment && e.phase==Phase.Cancel && e.timestampMs>=1400).Count!=1 ||
            events.Exists(e=>e.kind==Gesture.Experiment && e.value>0 && e.timestampMs>=1400))
            throw new Exception("Pour must stop on loss of lid or receiver");
    }
    sealed class LegacyHost : IPlus {
        readonly CaptureRegression owner;
        public LegacyHost(CaptureRegression owner) { this.owner=owner; }
        public Hit UI(Side side,Vector2 uv)=>owner.UI(side,uv);
        public Hit World(Side side,Vector2 uv)=>owner.World(side,uv);
        public bool Alive(string id)=>owner.Alive(id);
        public Context Permissions(Hit a,Hit b)=>owner.Permissions(a,b);
        public void Send(Intent e)=>owner.Send(e);
    }
    void OffTargetWhileDragging() {
        for(int i=0;i<22;i++) Sample(i<5,true,i<14?0:.06f);
        if(!events.Exists(e=>e.kind==Gesture.Drag && e.phase==Phase.Update && e.targetId=="Left"))
            throw new Exception("Expected an active drag");
        events.Clear();
        missWorld=true;
        Sample(false,true,.06f);
        if(!events.Exists(e=>e.kind==Gesture.Drag && e.phase==Phase.Update && e.targetId=="Left"))
            throw new Exception("A ray miss alone must preserve capture");
        events.Clear();
        alive=false;
        Sample(false,true,.06f);
        if(events.FindAll(e=>e.kind==Gesture.Drag && e.phase==Phase.Cancel && e.targetId=="Left").Count!=1 ||
            events.Exists(e=>e.kind==Gesture.Drag && e.phase==Phase.Update))
            throw new Exception("Off-target drag continued after its parent disappeared");
    }
    static void Main() {
        foreach(bool legacy in new[]{false,true}) new CaptureRegression(Mode.Normal,legacy).OffTargetWhileDragging();
        Console.WriteLine("2/2 off-target capture and parent loss");
        new CaptureRegression(Mode.Normal).IndependentDrag();
        foreach(bool loss in new[]{true,false}) new CaptureRegression(Mode.Lab).Pour(loss);
        Console.WriteLine("3/3 independent drag and pour interruption");
        foreach(var mode in new[]{Mode.Window,Mode.Normal,Mode.Parts})
        foreach(bool change in new[]{false,true})
        foreach(bool twice in new[]{false,true}) new CaptureRegression(mode).DelayedTap(change,twice);
        Console.WriteLine("12/12 delayed taps and target changes");
        foreach(var mode in new[]{Mode.Normal,Mode.Tilt,Mode.Parts,Mode.Window})
        foreach(bool fist in new[]{true,false}) new CaptureRegression(mode).DeadAtContact(fist);
        Console.WriteLine("8/8 unavailable parent at first contact");
        foreach(bool option in new[]{false,true}) {
            new CaptureRegression(Mode.Normal).Single(option);
            new CaptureRegression(Mode.Lab).Bottle(option);
        }
        Console.WriteLine("4/4 drag/release, grab/drop and bottle cap");
        new CaptureRegression(Mode.Normal).Motion(Gesture.Enlarge,.08f);
        new CaptureRegression(Mode.Normal).Motion(Gesture.Shrink,-.08f);
        new CaptureRegression(Mode.Normal).Motion(Gesture.Steer,0,.08f);
        foreach(bool dead in new[]{false,true}) {
            new CaptureRegression(Mode.Parts).Motion(Gesture.Separate,.09f,0,dead);
            new CaptureRegression(Mode.Parts).Motion(Gesture.Assemble,-.08f,0,dead);
        }
        Console.WriteLine("7/7 scale, rotation and part sockets");
        foreach(var mode in new[]{Mode.Normal,Mode.Window})
        foreach(bool change in new[]{false,true})
        foreach(bool loss in new[]{false,true}) new CaptureRegression(mode).Check(change,loss);
        Console.WriteLine("8/8 parent loss/change, occlusion and fresh capture");
    }
}
