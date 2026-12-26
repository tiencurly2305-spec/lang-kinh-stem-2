using System;
using System.Collections.Generic;
using System.Numerics;
using AuraHands;

sealed class CaptureRegression : IPlus, ICapturedHit {
    string parent="model";
    bool alive=true;
    readonly List<Intent> events=new List<Intent>();
    readonly HandPipeline pipe;
    readonly Mode mode;
    int frame;
    CaptureRegression(Mode mode) {
        this.mode=mode;
        pipe=new HandPipeline("test",this);
    }
    public Hit UI(Side side,Vector2 uv)=>mode==Mode.Window?Part(side):default;
    public Hit World(Side side,Vector2 uv)=>Part(side);
    Hit Part(Side side)=>new Hit {
        Id=side.ToString(),Parent=parent,
        Can=Ability.Move | (mode==Mode.Window?Ability.Corner:Ability.Transform|Ability.Part)
    };
    public bool Alive(string id)=>id!="model" || alive;
    public bool TryGetCaptured(Side side,string id,out Hit hit) {
        hit=Part(side);
        return hit.Id==id;
    }
    public Context Permissions(Hit a,Hit b)=>new Context {Mode=mode,AllowPair=true};
    public void Send(Intent e)=>events.Add(e);
    static Observation Hand(float x,bool open) {
        var p=new Vector2[21];
        Array.Fill(p,new Vector2(x,.5f));
        p[0].Y=.62f;
        p[5].X-=.06f; p[17].X+=.06f;
        p[6].Y=.43f; p[8].Y=.34f;
        p[4]=p[8]; if(open) p[4].X+=.10f;
        return new Observation(p,x>.5f?1:0,1);
    }
    void Sample(bool open=false,bool missing=false,float shift=0) {
        frame++;
        if(!pipe.Frame("test",frame,frame*40,ImageMap.Crop(0,0,1,1,0,false,1,false),
            Hand(.3f-shift,open),missing?default:Hand(.7f+shift,open))) throw new Exception("Frame");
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
    static void Main() {
        foreach(var mode in new[]{Mode.Normal,Mode.Window})
        foreach(bool change in new[]{false,true})
        foreach(bool loss in new[]{false,true}) new CaptureRegression(mode).Check(change,loss);
        Console.WriteLine("8/8 parent loss/change, occlusion and fresh capture");
    }
}
