using System;
using System.Collections.Generic;
using System.Numerics;
using AuraHands;

class CaptureRegression : IPlus, ICapturedHit, INavigationHit {
    string parent="model",socket="joint";
    bool cornerOnly, mixedCorner, liveCornerMode, otherWindow, alive=true, capOpen, missWorld;
    bool receiverAligned=true, moveOnly, navigation, depth, confirm, sharedButton, sharedWindow;
    bool navigationRows, separateNavigationAreas, secondRow;
    bool liveWindowTilt, liveWindowRestore;
    bool labCup;
    bool liveAnatomy, mismatchedSocket, touch;
    readonly List<Intent> events=new List<Intent>();
    static readonly int[,] phases=new int[29,4];
    readonly HandPipeline pipe;
    readonly Mode mode;
    int frame;
    CaptureRegression(Mode mode,bool legacyHost=false) {
        this.mode=mode;
        pipe=new HandPipeline("test",legacyHost?new LegacyHost(this):this);
    }
    public Hit UI(Side side,Vector2 uv)=>navigationRows?new Hit {Id=secondRow?"row-b":"row-a",Can=Ability.Select}:
        sharedWindow?new Hit {Id="window",Can=Ability.Move|Ability.Transform}:
        sharedButton?new Hit {Id="button",Can=Ability.Select}:
        mode==Mode.Window || moveOnly?Part(side):default;
    public Hit World(Side side,Vector2 uv)=>missWorld?default:Part(side);
    public string NavigationTarget(Hit hit)=>navigationRows?(separateNavigationAreas && hit.Id=="row-b"?"other-panel":"panel"):
        hit.Has(Ability.Navigate)?hit.Id:null;
    Hit Part(Side side)=>labCup
        ? new Hit {Id="cup",Parent="cup",Can=Ability.Move|Ability.Transform|Ability.Rotate|Ability.Select}
        : mixedCorner && side==Side.Right
        ? new Hit {Id="corner",Parent="model",Can=Ability.Corner}
        : new Hit {
        Id=side.ToString(),Parent=otherWindow && side==Side.Right?"other-window":
            moveOnly?side.ToString():mode==Mode.Lab?"Left":parent,
        Socket=mismatchedSocket && side==Side.Right?"other-socket":socket,
        Can=cornerOnly?Ability.Corner:moveOnly?Ability.Move:(navigation?Ability.Navigate:0) | (depth?Ability.Depth:0) | Ability.Select | Ability.Details | Ability.Move | Ability.Near | (mode==Mode.Lab?Ability.Rotate|(side==Side.Right?Ability.Tool:0):0) | (mode==Mode.Window?Ability.Corner:Ability.Transform|Ability.Part)
    };
    public bool Alive(string id)=>id!="model" || alive;
    public bool TryGetCaptured(Side side,string id,out Hit hit) {
        hit=sharedButton || sharedWindow?UI(side,default):Part(side);
        return hit.Id==id;
    }
    public Context Permissions(Hit a,Hit b) {
        var activeMode=mode;
        if(labCup) return new Context {Mode=a.Id=="cup" && b.Id=="cup"?Mode.Normal:Mode.Lab,AllowPair=true};
        if(mixedCorner && b.Has(Ability.Corner)) activeMode=Mode.Window;
        if(liveCornerMode)
            activeMode=a.Has(Ability.Corner) && b.Has(Ability.Corner) && a.Parent==b.Parent
                ?Mode.Window:Mode.Normal;
        if(liveWindowTilt) activeMode=a.Id=="window" && b.Id=="window"?Mode.Tilt:Mode.Normal;
        if(liveAnatomy && a.Has(Ability.Part) && b.Has(Ability.Part) && a.Id!=b.Id &&
            a.Parent==b.Parent && a.Socket==b.Socket) activeMode=Mode.Parts;
        return new Context {Mode=activeMode,Scope=liveWindowTilt?"window":mode==Mode.Lab?"Left":"model",AllowPair=true,
            Suspended=touch,AllowMenu=navigation,DepthReliable=depth,Compatible=!liveCornerMode || liveWindowRestore,SocketAligned=receiverAligned,
            Confirm=capOpen || confirm};
    }
    Action<Intent> onSend;
    public void Send(Intent e) {
        events.Add(e);
        onSend?.Invoke(e);
        phases[(int)e.kind,(int)e.phase]++;
    }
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
        if(cornerOnly && !events.Exists(e=>e.kind==kind && e.phase==Phase.Update && e.value>1 &&
            e.hand==Side.Both && e.targetId=="Left" && e.secondTargetId=="Right"))
            throw new Exception("Missing G26 scale/IDs");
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
    void Pour(bool loseCap,bool cameraGap=false) {
        capOpen=true;
        for(int i=0;i<45;i++) {
            if(i==35 && cameraGap) {
                // No frame or hand disappears explicitly; the inference clock must stop flow.
                pipe.Tick(40L*(i-1)+181);
                break;
            }
            var bottle=Hand(.3f,i<5,0);
            if(i>=22) bottle.Points[9].X+=.12f;
            if(i==35 && !loseCap) receiverAligned=false;
            pipe.Frame("test",i+1,40*i,ImageMap.Crop(0,0,1,1,0,false,1,false),
                bottle,loseCap && i>=35?default:Hand(.7f,i<5,0));
        }
        Expect(Gesture.Twist,Phase.Begin,Side.Left);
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
    static Observation Palm(float x,bool corner) {
        var hand=Hand(x,true,0);
        var p=hand.Points;
        if(x>.5f) for(int j=0;j<p.Length;j++) p[j].X=2*x-p[j].X;
        if(corner) p[2]=p[4]+new Vector2(x>.5f?.12f:-.12f,-.055f);
        else for(int j=10;j<=18;j+=4) {
            p[j].Y=.43f;
            p[j+2].Y=.34f;
        }
        return hand;
    }
    void Frame(Observation first,Observation second=default) {
        frame++;
        if(!pipe.Frame("test",frame,frame*40,ImageMap.Crop(0,0,1,1,0,false,1,false),first,second))
            throw new Exception("Matrix fixture frame rejected");
    }
    void Expect(Gesture gesture,Phase phase,Side? hand=null) {
        if(!events.Exists(e=>e.kind==gesture && e.phase==phase && (!hand.HasValue || e.hand==hand.Value)))
            throw new Exception("Missing "+gesture+" "+phase);
    }
    void Navigation(Gesture gesture, bool rows=false, bool separateAreas=false) {
        navigation=true;
        navigationRows=rows;
        separateNavigationAreas=separateAreas;
        if(gesture==Gesture.PalmMenu) {
            for(int i=0;i<16;i++) Frame(Palm(.3f,false));
            Expect(gesture,Phase.Begin,Side.Left);
            Frame(default);
            Expect(gesture,Phase.Cancel,Side.Left);
            return;
        }
        for(int i=0;i<9;i++) {
            secondRow=i>4;
            var palm=Palm(.3f,false);
            var offset=Math.Max(0,i-1)*.04f;
            for(int j=0;j<21;j++)
                palm.Points[j]+=gesture==Gesture.Page?new Vector2(offset,0):new Vector2(0,offset);
            Frame(palm);
        }
        var swipes=events.FindAll(e=>e.kind==gesture);
        if(swipes.Count!=(separateAreas?0:1) || swipes.Exists(e=>e.phase!=Phase.End || e.hand!=Side.Left ||
            e.targetId!=(rows?"panel":"Left")))
            throw new Exception("Swipe did not stay with its original navigation area: "+gesture);
    }
    void Depth(Gesture gesture,bool two,bool further) {
        depth=true;
        for(int i=0;i<42;i++) {
            var a=Hand(.3f,i<5,0);
            var b=Hand(.7f,i<5,0);
            if(i>=21) {
                var width=further?.7f:1.5f;
                for(int j=0;j<21;j++) {
                    var leftCenter=new Vector2(.3f,.5f);
                    var rightCenter=new Vector2(.7f,.5f);
                    a.Points[j]=leftCenter+(a.Points[j]-leftCenter)*width;
                    b.Points[j]=rightCenter+(b.Points[j]-rightCenter)*width;
                }
            }
            Frame(a,two?b:default);
        }
        Expect(gesture,Phase.Begin,two?Side.Both:Side.Left);
        var intent=events.Find(e=>e.kind==gesture && e.phase==Phase.Begin);
        if(!VirtualDepthMotion.TryOffset(intent,out float offset) ||
            Math.Sign(offset)!=(further?1:-1) || Math.Abs(offset)>.25f)
            throw new Exception("Expected bounded virtual depth response for "+gesture);
        intent.phase=Phase.Cancel;
        if(VirtualDepthMotion.TryOffset(intent,out _)) throw new Exception("Cancel moved the model");
        intent.phase=Phase.Update;
        intent.value=float.NaN;
        if(VirtualDepthMotion.TryOffset(intent,out _)) throw new Exception("Invalid depth moved the model");
    }
    void Preview(bool restore) {
        for(int i=0;i<27;i++) Frame(Palm(.3f,!restore),Palm(.7f,!restore));
        var gesture=restore?Gesture.Restore:Gesture.FrameRegion;
        Expect(gesture,Phase.Begin,Side.Both);
        if(restore) {
            confirm=true;
            Frame(Palm(.3f,false),Palm(.7f,false));
            Expect(gesture,Phase.End,Side.Both);
        } else {
            Frame(Palm(.3f,true));
            Expect(gesture,Phase.Cancel,Side.Both);
        }
    }
    static Observation RolledPalm(float x,float angle) {
        var hand=Palm(x,false);
        var p=hand.Points;
        var center=(p[0]+p[9])*.5f;
        var rotation=Matrix3x2.CreateRotation(angle,center);
        for(int i=0;i<21;i++) p[i]=Vector2.Transform(p[i],rotation);
        return hand;
    }
    void WindowRestore(bool confirmRoll,bool loseHand,bool pinWindow=false) {
        cornerOnly=liveCornerMode=liveWindowRestore=true;
        for(int i=0;i<26;i++) Frame(Palm(.3f,false),Palm(.7f,false));
        Expect(Gesture.Restore,Phase.Begin,Side.Both);
        if(events.Exists(e=>e.kind==Gesture.Restore && e.phase==Phase.End))
            throw new Exception("Restore committed on preview");
        if(pinWindow) alive=false;
        for(int i=0;i<24;i++) {
            float angle=Math.Min(i*.13f,.8f);
            Frame(RolledPalm(.3f,angle),loseHand?default:RolledPalm(.7f,confirmRoll?-angle:angle));
        }
        if(!confirmRoll && !loseHand && !pinWindow)
            for(int i=0;i<75;i++) Frame(RolledPalm(.3f,.8f),RolledPalm(.7f,.8f));
        var end=events.FindAll(e=>e.kind==Gesture.Restore && e.phase==Phase.End);
        var expected=confirmRoll && !loseHand && !pinWindow?1:0;
        if(end.Count!=expected || end.Exists(e=>e.targetId!="model" || e.hand!=Side.Both))
            throw new Exception("Restore confirmation committed the wrong request: "+end.Count+" != "+expected);
        if(expected==0) Expect(Gesture.Restore,Phase.Cancel,Side.Both);
    }
    void WindowTilt() {
        sharedWindow=liveWindowTilt=true;
        for(int i=0;i<18;i++) Frame(LabeledHand(.28f,i<5,0));
        Expect(Gesture.Drag,Phase.Begin,Side.Left);
        events.Clear();
        for(int i=0;i<11;i++) Frame(LabeledHand(.28f,false,0),LabeledHand(.72f,i<7,1));
        if(events.Exists(e=>e.kind==Gesture.Drag && e.phase==Phase.Cancel))
            throw new Exception("Window Tilt mode cancelled the first hand's normal capture");
        for(int i=0;i<17;i++) Sample(false,false,0,Math.Min(i*.015f,.09f));
        Expect(Gesture.Tilt,Phase.Begin,Side.Both);
        if(!events.Exists(e=>e.kind==Gesture.Tilt && e.targetId=="window" && e.mode==Mode.Tilt &&
            e.phase==Phase.Update && Math.Abs(e.value)>.15f)) throw new Exception("Window Tilt has no scoped angle");
    }
    void Pointing() {
        Frame(Hand(.3f,true,0));
        Expect(Gesture.Enter,Phase.Begin,Side.Left);
        Expect(Gesture.Point,Phase.Begin,Side.Left);
        Expect(Gesture.Hover,Phase.Begin,Side.Left);
        Frame(default);
        Expect(Gesture.Point,Phase.Cancel,Side.Left);
        Expect(Gesture.Hover,Phase.Cancel,Side.Left);
    }
    static Observation LabeledHand(float x, bool open, float right, float confidence=1f) {
        var observation=Hand(x,open,0);
        observation.Right=right;
        observation.Confidence=confidence;
        return observation;
    }
    void NearbyUncertainHandPreservesTap(bool reverseOrder) {
        Frame(LabeledHand(.30f,true,0),LabeledHand(.44f,true,1));
        int leftId=pipe.Left.Id;
        int rightId=pipe.Right.Id;
        for(int i=0;i<23;i++) {
            var leftHand=LabeledHand(.31f,i<5 || i>=10,0);
            var uncertain=LabeledHand(.38f,true,.27f);
            if(reverseOrder) Frame(uncertain,leftHand);
            else Frame(leftHand,uncertain);
            if(pipe.Left.Visibility!=Visibility.Seen || pipe.Left.Id!=leftId)
                throw new Exception("Nearby palm must not freeze a trusted left hand");
        }
        Expect(Gesture.Tap,Phase.End,Side.Left);
        if(events.Exists(e=>e.kind==Gesture.Tap && e.hand==Side.Right))
            throw new Exception("Uncertain palm produced a tap");
        Frame(LabeledHand(.44f,true,1),LabeledHand(.31f,true,0));
        if(pipe.Right.Visibility!=Visibility.Seen || pipe.Right.Id==rightId ||
            pipe.Left.Id!=leftId)
            throw new Exception("Expired uncertain palm must start a distinct track");
    }
    void Crossing() {
        Frame(LabeledHand(.24f,true,0),LabeledHand(.76f,true,1));
        int leftId=pipe.Left.Id,rightId=pipe.Right.Id;
        for(int i=0;i<=18;i++) {
            float leftX=.24f+.52f*i/18;
            float rightX=1-leftX;
            var leftHand=LabeledHand(leftX,true,0);
            var rightHand=LabeledHand(rightX,true,1);
            if(i%2==0) Frame(rightHand,leftHand);
            else Frame(leftHand,rightHand);
            if(pipe.Left.Id!=leftId || pipe.Right.Id!=rightId ||
                pipe.Left.Visibility!=Visibility.Seen || pipe.Right.Visibility!=Visibility.Seen)
                throw new Exception("Crossing changed tracking identity");
        }
        if(pipe.Left.Joint(0).X<=pipe.Right.Joint(0).X ||
            events.Exists(e=>e.kind==Gesture.Tap || e.kind==Gesture.Release))
            throw new Exception("Crossing redirected a track or emitted a gesture");
    }
    void CrossingWhileDragging() {
        moveOnly=true;
        for(int i=0;i<18;i++) Frame(LabeledHand(.24f,i<5,0),LabeledHand(.76f,i<5,1));
        int leftId=pipe.Left.Id,rightId=pipe.Right.Id;
        events.Clear();
        for(int i=0;i<=18;i++) {
            float x=.24f+.52f*i/18;
            var a=LabeledHand(x,false,0);
            var b=LabeledHand(1-x,false,1);
            // Raise one hand while paths cross so that only the image X coordinates coincide.
            for(int joint=0;joint<21;joint++) b.Points[joint].Y+=.09f*Math.Min(i,6)/6;
            if(i%2==0) Frame(b,a); else Frame(a,b);
            if(pipe.Left.Id!=leftId || pipe.Right.Id!=rightId)
                throw new Exception("Crossing reassigned a hand that owned an object");
        }
        foreach(var side in new[]{Side.Left,Side.Right})
            if(events.FindAll(e=>e.kind==Gesture.Drag && e.phase==Phase.Update && e.hand==side &&
                e.targetId==side.ToString()).Count!=19) throw new Exception("Crossing interrupted "+side+" drag");
        if(events.Exists(e=>e.kind==Gesture.Release || e.kind==Gesture.Drag && e.phase==Phase.Cancel))
            throw new Exception("Crossing released an object");
    }
    void StationaryDragJitter() {
        for(int i=0;i<18;i++) Frame(LabeledHand(.30f,i<5,0));
        events.Clear();
        for(int i=0;i<16;i++) Frame(LabeledHand(.30f+(i%2==0?.006f:-.006f),false,0));
        var updates=events.FindAll(e=>e.kind==Gesture.Drag && e.phase==Phase.Update);
        if(updates.Count!=16 || updates.Exists(e=>e.targetId!="Left" || Math.Abs(e.deltaUv.X)>=.006f) ||
            events.Exists(e=>e.kind==Gesture.Release || e.kind==Gesture.Drag && e.phase==Phase.Cancel))
            throw new Exception("Stationary drag did not filter the injected aim jitter or retain ownership");
    }
    void SharedButtonTap(bool firstRight) {
        sharedButton=true;
        for(int i=0;i<34;i++) {
            bool firstOpen=i<5 || i>=9;
            bool otherOpen=i<13 || i>=17;
            Frame(LabeledHand(.3f,firstRight?otherOpen:firstOpen,0),
                  LabeledHand(.7f,firstRight?firstOpen:otherOpen,1));
        }
        var taps=events.FindAll(e=>e.kind==Gesture.Tap);
        if(taps.Count!=1 || taps[0].hand!=(firstRight?Side.Right:Side.Left) || taps[0].targetId!="button")
            throw new Exception("Second hand interrupted the first pending button tap");
    }
    void SharedWindowTransform() {
        sharedWindow=true;
        for(int i=0;i<17;i++) Sample(i<5);
        for(int i=0;i<16;i++) Sample(false,false,.07f);
        for(int i=0;i<16;i++) Sample(false,false,0,.085f);
        Expect(Gesture.Transform,Phase.Begin,Side.Both);
        Expect(Gesture.Enlarge,Phase.Begin,Side.Both);
        Expect(Gesture.Steer,Phase.Begin,Side.Both);
        if(events.Exists(e=>e.kind==Gesture.Tap || e.kind==Gesture.Grab ||
            e.kind==Gesture.Transform && e.targetId!="window"))
            throw new Exception("Shared window ownership changed");
    }
    void CornerDoesNotCancelOtherHand() {
        mixedCorner=true;
        for(int i=0;i<18;i++) Frame(LabeledHand(.28f,i<5,0));
        Expect(Gesture.Drag,Phase.Begin,Side.Left);
        events.Clear();
        for(int i=0;i<8;i++)
            Frame(LabeledHand(.34f,false,0),LabeledHand(.72f,i<5,1));
        if(events.FindAll(e=>e.kind==Gesture.Drag && e.phase==Phase.Update && e.hand==Side.Left).Count!=8)
            throw new Exception("Mixed-corner replay did not preserve all eight Drag.Update frames");
        if(events.Exists(e=>e.kind==Gesture.Resize ||
            e.kind==Gesture.Drag && (e.phase==Phase.Cancel || e.hand==Side.Right)))
            throw new Exception("Corner interrupted an independent model drag");
    }
    bool MixedAnatomy(Side owner,bool hover) {
        liveAnatomy=true;
        bool left=owner==Side.Left;
        for(int i=0;i<18;i++) {
            var hand=LabeledHand(left?.30f:.70f,i<5,left?0:1);
            if(left) Frame(hand); else Frame(default,hand);
        }
        Expect(Gesture.Drag,Phase.Begin,owner);
        events.Clear();
        for(int i=0;i<8;i++) {
            var active=LabeledHand(left?.34f:.66f,false,left?0:1);
            var open=hover?LabeledHand(left?.72f:.28f,true,left?1:0):default;
            Frame(active,open);
        }
        var cancels=events.FindAll(e=>e.kind==Gesture.Drag && e.phase==Phase.Cancel).Count;
        var updates=events.FindAll(e=>e.kind==Gesture.Drag && e.phase==Phase.Update &&
            e.hand==owner && e.targetId==owner.ToString());
        bool stable=cancels==0 && updates.Count==8 &&
            !events.Exists(e=>e.kind==Gesture.Separate || e.kind==Gesture.Assemble);
        for(int i=1;i<updates.Count;i++) stable&=updates[i].timestampMs-updates[i-1].timestampMs==40;
        Console.WriteLine($"{(stable?"PASS":"FAIL")} mixed-anatomy {owner} {(hover?"hover":"control")}: Cancel={cancels} Drag.Update={updates.Count}/8");
        return stable;
    }
    static void CheckMixedAnatomy() {
        bool passed=true;
        foreach(var owner in new[]{Side.Left,Side.Right})
            foreach(bool hover in new[]{false,true}) passed&=new CaptureRegression(Mode.Normal).MixedAnatomy(owner,hover);
        if(!passed) throw new Exception("Mixed-anatomy changed the active drag when the other hand opened over a matching part");
    }
    void AnatomyPinch(bool compatible,bool lostDuringPair) {
        liveAnatomy=true;
        mismatchedSocket=!compatible;
        for(int i=0;i<18;i++) Frame(LabeledHand(.30f,i<5,0));
        Expect(Gesture.Drag,Phase.Begin,Side.Left);
        for(int i=0;i<8;i++) Frame(LabeledHand(.30f,false,0),LabeledHand(.70f,true,1));
        if(events.Exists(e=>e.kind==Gesture.Separate || e.kind==Gesture.Assemble))
            throw new Exception("Open hand triggered anatomy pair motion");
        for(int i=0;i<12;i++) Frame(LabeledHand(.30f,false,0),LabeledHand(.70f,false,1));
        if(compatible) Expect(Gesture.Drag,Phase.End,Side.Left);
        if(lostDuringPair) Frame(LabeledHand(.30f,false,0));
        for(int i=0;i<18;i++) Sample(false,false,Math.Min(i*.014f,.12f));
        var actions=events.FindAll(e=>e.kind==Gesture.Separate || e.kind==Gesture.Assemble);
        if(actions.Count!=(compatible && !lostDuringPair?1:0) || actions.Exists(e=>e.kind!=Gesture.Separate ||
            e.phase!=Phase.End || e.hand!=Side.Both || e.targetId!="Left" || e.secondTargetId!="Right"))
            throw new Exception("Separation must require two intentional pinches on the same live socket: "+actions.Count);
    }
    void StopAnatomyDrag(bool pause) {
        liveAnatomy=true;
        for(int i=0;i<18;i++) Frame(LabeledHand(.30f,i<5,0));
        for(int i=0;i<8;i++) Frame(LabeledHand(.34f,false,0),LabeledHand(.70f,true,1));
        events.Clear();
        if(pause) {
            pipe.Stop(frame*40+1);
            if(pipe.Frame("test",frame+1,frame*40+40,ImageMap.Crop(0,0,1,1,0,false,1,false),LabeledHand(.34f,false,0)))
                throw new Exception("A paused session must reject the next camera sample");
        } else {
            touch=true;
            Frame(LabeledHand(.34f,false,0),LabeledHand(.70f,true,1));
            touch=false;
            Frame(LabeledHand(.34f,false,0),LabeledHand(.70f,true,1));
        }
        if(events.FindAll(e=>e.kind==Gesture.Drag && e.phase==Phase.Cancel && e.hand==Side.Left).Count!=1 ||
            events.Exists(e=>e.kind==Gesture.Release || e.kind==Gesture.Separate || e.kind==Gesture.Drag && e.phase!=Phase.Cancel))
            throw new Exception("Pause/touch must cancel once without a release, restart, or separation");
    }
    static Observation Grasp(float x,bool open,float side) {
        var hand=LabeledHand(x,true,side);
        if(!open) hand.Points[8].Y=.52f;
        else for(int j=10;j<=18;j+=4) {
            hand.Points[j].Y=.43f;
            hand.Points[j+2].Y=.34f;
        }
        return hand;
    }
    void IndependentGrabAndDrop() {
        for(int i=0;i<49;i++) {
            var left=Grasp(i<19?.29f:.34f,i<6 || i>=25,0);
            var right=Grasp(i<19?.71f:.66f,i<7 || i>=37,1);
            if(i%2==0) Frame(left,right);
            else Frame(right,left);
        }
        var leftDrop=events.FindAll(e=>e.kind==Gesture.Drop && e.hand==Side.Left);
        var rightDrop=events.FindAll(e=>e.kind==Gesture.Drop && e.hand==Side.Right);
        if(leftDrop.Count!=1 || rightDrop.Count!=1 || leftDrop[0].targetId!="Left" ||
            rightDrop[0].targetId!="Right" || leftDrop[0].seq>=rightDrop[0].seq)
            throw new Exception("Drops must keep each independent object");
        if(!events.Exists(e=>e.kind==Gesture.Grab && e.phase==Phase.Update &&
            e.targetId=="Right" && e.seq>leftDrop[0].seq && e.seq<rightDrop[0].seq) ||
            events.Exists(e=>e.kind==Gesture.Transform || e.kind==Gesture.Release ||
                e.kind==Gesture.Grab && e.phase==Phase.Cancel))
            throw new Exception("One drop affected the other hand");
    }
    void OneHandRecoveryRebasesOnlyItsCapture() {
        moveOnly=true;
        for(int i=0;i<22;i++) Sample(i<5);
        int rightId=pipe.Right.Id;
        events.Clear();
        for(int i=0;i<3;i++) Frame(LabeledHand(.30f,false,0));
        if(events.Exists(e=>e.kind==Gesture.Drag && e.hand==Side.Right && e.phase==Phase.Update))
            throw new Exception("Occluded hand still moved its object");
        events.Clear();
        Frame(LabeledHand(.31f,false,0),LabeledHand(.75f,false,1));
        if(pipe.Right.Id!=rightId ||
            !events.Exists(e=>e.kind==Gesture.Drag && e.hand==Side.Right &&
                e.phase==Phase.Update && e.rebase && e.deltaUv.LengthSquared()<1e-8f) ||
            !events.Exists(e=>e.kind==Gesture.Drag && e.hand==Side.Left && e.phase==Phase.Update && !e.rebase) ||
            events.Exists(e=>e.kind==Gesture.Release || e.kind==Gesture.Drop))
            throw new Exception("Reacquisition must preserve left and rebase right without a release");
    }
    void LowFrameRateDrag() {
        moveOnly=true;
        int sequence=0;
        long timestamp=0;
        var map=ImageMap.Crop(0,0,1,1,0,false,1,false);
        void SampleAt(int elapsed,float x,bool open) {
            timestamp+=elapsed;
            if(!pipe.Frame("test",++sequence,timestamp,map,LabeledHand(x,open,0)))
                throw new Exception("Low-rate frame was discarded");
            pipe.Tick(timestamp+24);
        }
        for(int i=0;i<20;i++) SampleAt(40,.29f,i<5);
        Expect(Gesture.Drag,Phase.Begin,Side.Left);
        events.Clear();
        for(int i=1;i<=8;i++) SampleAt(140,.29f+i*.008f,false);
        var updates=events.FindAll(e=>e.kind==Gesture.Drag && e.phase==Phase.Update);
        int moving=updates.FindAll(e=>!e.rebase && e.deltaUv.X>.02f).Count;
        if(updates.Count!=8 || moving==0 || events.Exists(e=>e.phase==Phase.Cancel && e.kind==Gesture.Drag))
            throw new Exception($"Low FPS lost drag motion: {updates.Count}/8 updates, {moving} with translation");
        events.Clear();
        pipe.Tick(timestamp+280);
        Expect(Gesture.Drag,Phase.Cancel,Side.Left);
        SampleAt(300,.47f,false);
        if(events.Exists(e=>e.kind==Gesture.Release || (e.kind==Gesture.Drag && e.phase!=Phase.Cancel)))
            throw new Exception("A prolonged gap reused or released a capture");
        Console.WriteLine($"PASS 7.1 Hz drag: 8/8 updates, {moving} with translation; hard gap cancels without release");
    }
    void EarlyOwnershipAndRoomSwitch() {
        moveOnly=true;
        for(int i=0;i<6;i++) Frame(LabeledHand(.30f,true,0));
        if(pipe.HasCapture) throw new Exception("An open hand claimed a target");
        for(int i=0;i<6 && !pipe.HasCapture;i++) Frame(LabeledHand(.30f,false,0));
        if(!pipe.HasCapture || events.Exists(e=>e.kind==Gesture.Drag && e.phase==Phase.Begin))
            throw new Exception("AURA must see the pinch ownership before the long-press drag begins");
        for(int i=0;i<10;i++) Frame(LabeledHand(.34f,false,0));
        Expect(Gesture.Drag,Phase.Begin,Side.Left);
        events.Clear();
        pipe.Stop(frame*40+1);
        var map=ImageMap.Crop(0,0,1,1,0,false,1,false);
        var old=LabeledHand(.34f,false,0);
        if(pipe.HasCapture || pipe.Frame("test",frame+1,frame*40+40,map,old))
            throw new Exception("Old room continued to own the object or accepted another frame");
        var replacement=new HandPipeline("new-room",this);
        if(replacement.Frame("test",frame+1,frame*40+40,map,old) ||
            !replacement.Frame("new-room",1,frame*40+40,map,old) || replacement.HasCapture ||
            events.FindAll(e=>e.kind==Gesture.Drag && e.phase==Phase.Cancel).Count!=1 ||
            events.Exists(e=>e.kind==Gesture.Release || e.kind==Gesture.Drop))
            throw new Exception("Changing room did not invalidate old state or required release evidence");
        Console.WriteLine("PASS pre-drag pinch ownership and room replacement: old session cancels, no release or takeover");
    }
    void StaggeredCornerGrip(bool differentWindows) {
        cornerOnly=true;
        liveCornerMode=true;
        otherWindow=differentWindows;
        for(int i=0;i<20;i++) Frame(LabeledHand(.30f,i<5,0));
        for(int i=0;i<13;i++) Frame(LabeledHand(.30f,false,0),LabeledHand(.70f,i<5,1));
        for(int i=0;i<17;i++) Frame(LabeledHand(.22f,false,0),LabeledHand(.78f,false,1));
        if(differentWindows) {
            if(events.Exists(e=>e.kind==Gesture.Resize))
                throw new Exception("Two windows were treated as a single resize");
        } else {
            Expect(Gesture.Resize,Phase.Begin,Side.Both);
            if(!events.Exists(e=>e.kind==Gesture.Resize && e.phase==Phase.Update &&
                e.value>1.15f && e.targetId=="Left" && e.secondTargetId=="Right"))
                throw new Exception("The first corner did not survive until the second grip");
        }
    }
    void StopInsideCallback(bool tap) {
        sharedButton=tap;
        moveOnly=!tap;
        bool stopped=false, nested=false;
        onSend=e=>{
            if(!stopped && (tap ? e.kind==Gesture.Tap : e.kind==Gesture.Drag && e.phase==Phase.Update)) {
                stopped=true;
                pipe.Stop(e.timestampMs);
            } else if(stopped && !nested && e.phase==Phase.Cancel) {
                // The UI and the scene teardown may both close this session.
                nested=true;
                pipe.Stop(e.timestampMs);
            }
        };
        for(int i=0;i<36 && !stopped;i++) {
            bool open=i<5 || tap && i>=9;
            Frame(LabeledHand(.30f,open,0),LabeledHand(.70f,tap || open,1));
        }
        int cancels=events.FindAll(e=>e.kind==Gesture.Enter && e.phase==Phase.Cancel).Count;
        if(pipe.LeftState!=State.Lost || pipe.RightState!=State.Lost)
            throw new Exception($"Closed session still has active hands: {pipe.LeftState}/{pipe.RightState}");
        if(!stopped || !nested || pipe.HasCapture || cancels!=2 ||
            events.FindAll(e=>e.kind==Gesture.Tap).Count!=(tap?1:0) ||
            events.Exists(e=>e.kind==Gesture.Release || e.kind==Gesture.Drop))
            throw new Exception($"Reentrant shutdown tap={tap}: expected one Enter.Cancel per hand, observed {cancels}");
    }
    void V26CameraAndOwnership() {
        var display=new Background();
        var gate=new I10CaptureGate();
        for(int i=0;i<22;i++) Frame(Grasp(.29f,i<6,0),Grasp(.71f,i<6,1));
        int left=pipe.Left.Id, right=pipe.Right.Id;
        events.Clear();
        int mutations=0;
        for(int i=0;i<10;i++) {
            display.ToggleBackgroundDisplay();
            if(display.BackgroundDisplayVisible!=(i%2==1) ||
                I10CaptureGate.Block(true,true,true,true,true,true,true,false)!=null ||
                !I10CaptureGate.SameSession(7,"main",7,"main")) throw new Exception("Background changed the AR session");
            Frame(Grasp(.29f+i*.006f,false,0),Grasp(.71f-i*.006f,false,1));
            if(!pipe.HasCapture || pipe.Left.Id!=left || pipe.Right.Id!=right ||
                gate.RunAura(true,pipe.HasCapture,()=>++mutations>0)) throw new Exception("AURA or camera stole a capture");
        }
        foreach(var side in new[]{Side.Left,Side.Right})
            if(events.FindAll(e=>e.kind==Gesture.Grab && e.phase==Phase.Update &&
                e.hand==side && e.targetId==side.ToString()).Count!=10)
                throw new Exception("Missing independent updates across background changes");
        if(mutations!=0 || events.Exists(e=>e.phase==Phase.Cancel) ||
            I10CaptureGate.SameSession(7,"main",8,"main") || I10CaptureGate.SameSession(7,"main",7,"other") ||
            I10CaptureGate.SameSession(7,"",7,"")) throw new Exception("Invalid ownership generation");
        pipe.Stop(frame*40+1);
        pipe.Stop(frame*40+2);
        if(pipe.HasCapture || events.FindAll(e=>e.phase==Phase.Cancel && e.kind==Gesture.Grab).Count!=2 ||
            events.Exists(e=>e.kind==Gesture.Drop) ||
            pipe.Frame("test",frame+1,frame*40+40,ImageMap.Crop(0,0,1,1,0,false,1,false),Grasp(.3f,false,0)))
            throw new Exception("Stale input after stop");
        Console.WriteLine("PASS SIM background x10, 20 independent grab updates, stable IDs, AURA blocked, generation/lens, stop twice -> 2 cancels");
    }
    void LabTwoHandRelease(bool staggered) {
        labCup=true;
        for(int i=0;i<22;i++) Frame(LabeledHand(.30f,i<5,0));
        Expect(Gesture.Drag,Phase.Begin,Side.Left);
        events.Clear();
        for(int i=0;i<8;i++) Frame(LabeledHand(.30f,false,0),LabeledHand(.7f,true,1));
        if(events.Exists(e=>e.phase==Phase.Cancel && e.kind==Gesture.Drag)) throw new Exception("Hover cancels cup");
        for(int i=0;i<20;i++) Sample(false,false,i<10?0:.07f);
        Expect(Gesture.Transform,Phase.Begin,Side.Both);
        Expect(Gesture.Enlarge,Phase.Begin,Side.Both);
        events.Clear();
        for(int i=0;i<20;i++) Frame(LabeledHand(.23f,true,0),LabeledHand(.77f,!staggered || i>=9,1));
        Expect(Gesture.Transform,Phase.End,Side.Both);
        if(events.Exists(e=>e.phase==Phase.Cancel && (e.kind==Gesture.Drag || e.kind==Gesture.Transform)) ||
            events.FindAll(e=>e.kind==Gesture.Release && e.targetId=="cup").Count!=(staggered?2:1) ||
            pipe.HasCapture) throw new Exception("Incorrect release after shared lab transform");
        Console.WriteLine($"PASS SIM lab cup 8 hover frames, drag -> enlarge -> release, staggered={staggered}");
    }
    sealed class LeaseHost : CaptureRegression,IGripAuthority {
        readonly bool stale;
        bool lost;
        int released;
        GripRequest right;
        public LeaseHost(bool stale) : base(Mode.Normal) { this.stale=stale; }
        public GripRequest Acquire(GripRequest r) {
            if(r.Hand==Side.Left) return stale?
                new GripRequest(r.Session,r.Target,r.Hand,r.TrackId,r.Generation-1,r.Exposure,r.Fist):default;
            return right=r;
        }
        public bool Current(GripRequest r) => !lost && right.Matches(r);
        public void Revoke(GripRequest r) {
            if(right.Matches(r)) { right=default; released++; }
        }
        public void Run() {
            for(int i=0;i<26;i++) Frame(Grasp(.29f,i<6,0),Grasp(.71f,i<6,1));
            if(!pipe.HasCapture || right.Generation==0 || right.TrackId!=pipe.Right.Id ||
               events.Exists(e=>e.kind==Gesture.Grab && e.hand==Side.Left) ||
               !events.Exists(e=>e.kind==Gesture.Grab && e.hand==Side.Right && e.phase==Phase.Update))
                throw new Exception("Rejected or stale ACK created a hold or blocked other hand");
            lost=true;
            for(int i=0;i<6;i++) Frame(Grasp(.29f,false,0),Grasp(.71f,false,1));
            if(pipe.HasCapture || released!=1 ||
               events.FindAll(e=>e.kind==Gesture.Grab && e.phase==Phase.Cancel).Count!=1)
                throw new Exception("Lost lease did not cancel exactly once");
        }
    }
    static void Main(string[] args) {
        foreach(bool stale in new[]{false,true}) new LeaseHost(stale).Run();
        if(I10CaptureGate.PanelWins(2,1,false) || !I10CaptureGate.PanelWins(1,2,false) ||
            !I10CaptureGate.PanelWins(2,1,true) || I10CaptureGate.PanelWins(float.NaN,1,true))
            throw new Exception("Occlusion policy");
        Console.WriteLine("PASS SIM denied/stale ACK, independent right grab, revoke once, near/far/modal/invalid UI");
        new CaptureRegression(Mode.Normal).V26CameraAndOwnership();
        foreach(bool staggered in new[]{false,true}) new CaptureRegression(Mode.Lab).LabTwoHandRelease(staggered);
        foreach(bool tap in new[]{true,false}) new CaptureRegression(Mode.Normal).StopInsideCallback(tap);
        Console.WriteLine("2/2 reentrant shutdown from UI tap or drag: exactly one cancellation per hand");
        if(args.Length==1 && args[0]=="--low-rate") {
            new CaptureRegression(Mode.Normal).LowFrameRateDrag();
            return;
        }
        CheckMixedAnatomy();
        new CaptureRegression(Mode.Normal).LowFrameRateDrag();
        new CaptureRegression(Mode.Normal).EarlyOwnershipAndRoomSwitch();
        if(args.Length==1 && args[0]=="--mixed-anatomy") return;
        new CaptureRegression(Mode.Normal).AnatomyPinch(true,false);
        new CaptureRegression(Mode.Normal).AnatomyPinch(false,false);
        new CaptureRegression(Mode.Normal).AnatomyPinch(true,true);
        foreach(bool pause in new[]{false,true}) new CaptureRegression(Mode.Normal).StopAnatomyDrag(pause);
        Console.WriteLine("5/5 anatomy: intentional paired pinch, wrong socket, pair loss, touch, and pause");
        foreach(bool different in new[]{false,true}) new CaptureRegression(Mode.Window).StaggeredCornerGrip(different);
        Console.WriteLine("2/2 staggered grips resize one window, never two different windows");
        new CaptureRegression(Mode.Normal).OneHandRecoveryRebasesOnlyItsCapture();
        Console.WriteLine("1/1 brief occlusion rebases only the recovered hand");
        new CaptureRegression(Mode.Normal).IndependentGrabAndDrop();
        Console.WriteLine("1/1 simultaneous independent grabs and staggered drops");
        new CaptureRegression(Mode.Normal).CornerDoesNotCancelOtherHand();
        Console.WriteLine("PASS mixed-corner: 0 Cancel, 8 Drag.Update while the other hand points at G26");
        foreach(bool missing in new[]{true,false})
            foreach(bool reparent in new[]{true,false})
                new CaptureRegression(Mode.Window){cornerOnly=true}.Check(reparent,missing);
        Console.WriteLine("PASS 4 corner-only G26 capture/cancel/recovery");
        new CaptureRegression(Mode.Normal).SharedWindowTransform();
        Console.WriteLine("1/1 shared window transform and rotation");
        foreach(bool rightFirst in new[]{false,true}) new CaptureRegression(Mode.Normal).SharedButtonTap(rightFirst);
        Console.WriteLine("2/2 delayed button tap remains owned by the first hand");
        new CaptureRegression(Mode.Normal).Crossing();
        new CaptureRegression(Mode.Normal).CrossingWhileDragging();
        new CaptureRegression(Mode.Normal).StationaryDragJitter();
        Console.WriteLine("2/2 crossing while holding independent targets and 16-frame stationary aim jitter");
        foreach(bool reversed in new[]{false,true})
            new CaptureRegression(Mode.Normal).NearbyUncertainHandPreservesTap(reversed);
        Console.WriteLine("3/3 nearby uncertain palms and crossing in either detector order");
        new CaptureRegression(Mode.Normal).Pointing();
        foreach(var gesture in new[]{Gesture.Page,Gesture.Scroll,Gesture.PalmMenu})
            new CaptureRegression(Mode.Normal).Navigation(gesture);
        foreach(var gesture in new[]{Gesture.Page,Gesture.Scroll})
            foreach(bool newArea in new[]{false,true})
                new CaptureRegression(Mode.Normal).Navigation(gesture,true,newArea);
        Console.WriteLine("4/4 Page/Scroll across rows stay on one pane and do not cross into another pane");
        new CaptureRegression(Mode.Normal).Depth(Gesture.Push,false,true);
        new CaptureRegression(Mode.Normal).Depth(Gesture.Pull,false,false);
        new CaptureRegression(Mode.Normal).Depth(Gesture.PushBoth,true,true);
        new CaptureRegression(Mode.Normal).Depth(Gesture.PullBoth,true,false);
        new CaptureRegression(Mode.Tilt).Motion(Gesture.Tilt,0,.08f);
        new CaptureRegression(Mode.Region).Preview(false);
        new CaptureRegression(Mode.Restore).Preview(true);
        Console.WriteLine("11/11 pointing, navigation, depth, tilt and preview");
        new CaptureRegression(Mode.Normal).WindowTilt();
        new CaptureRegression(Mode.Window).WindowRestore(true,false);
        new CaptureRegression(Mode.Window).WindowRestore(false,false);
        new CaptureRegression(Mode.Window).WindowRestore(true,true);
        new CaptureRegression(Mode.Window).WindowRestore(true,false,true);
        Console.WriteLine("5/5 window Tilt and Restore confirmation, wrong roll, tracking loss and pin");
        foreach(bool legacy in new[]{false,true}) new CaptureRegression(Mode.Normal,legacy).OffTargetWhileDragging();
        Console.WriteLine("2/2 off-target capture and parent loss");
        new CaptureRegression(Mode.Normal).IndependentDrag();
        foreach(bool loss in new[]{true,false}) new CaptureRegression(Mode.Lab).Pour(loss);
        new CaptureRegression(Mode.Lab).Pour(false,true);
        Console.WriteLine("4/4 independent drag and pour interruption on cap loss, receiver loss or camera stall");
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
        // Event totals across positive and rejection scenarios, not acceptance counts.
        foreach(Gesture gesture in Enum.GetValues(typeof(Gesture))) {
            int id=(int)gesture;
            if(phases[id,0]+phases[id,1]+phases[id,2]==0) throw new Exception("MATRIX-28 missing "+gesture);
            Console.WriteLine($"SIM {id:00} {gesture} begin={phases[id,0]} update={phases[id,1]} end={phases[id,2]} cancel={phases[id,3]}");
        }
        Console.WriteLine("28/28 MATRIX-28 gesture codes emitted by simulated landmarks");
    }
}
