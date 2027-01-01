#if !UNITY_5_3_OR_NEWER
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using V=System.Numerics.Vector3;
using System.Collections.Generic;

namespace BB10 {
static class Tests {
    static void Check(bool b,string what) { if(!b) throw new Exception(what); }
    static V X=V.UnitX,Y=V.UnitY,Z=V.UnitZ;
    static Hands h; static Item t,u;
    static long clock;
    static List<G> events=new List<G>();
    static void Init() {
        h=new Hands(); clock=0; events.Clear();
        h.On=(g,mask,obj)=>events.Add(g);
        t=new Item(); u=new Item();
    }
    static Sample Hand(int side,Item target,V pos,bool pinch=false,bool fist=false,float angle=0,float tilt=0) {
        V[] p=new V[21];
        float sign=side==0?1:-1;
        p[0]=-Y*.06f;
        for(int i=0;i<4;i++) {
            int j=i*4+5;
            p[j]=sign*X*(.04f-i*.08f/3);
            p[j+1]=p[j]+Y*.04f;
            p[j+2]=p[j]+Y*.06f;
            p[j+3]=p[j]+Y*(fist?-.01f:.08f);
        }
        p[1]=X*.04f;p[2]=X*.06f;p[3]=X*.07f;
        p[4]=pinch?p[8]+X*.008f:X*.09f;
        var q=System.Numerics.Quaternion.CreateFromYawPitchRoll(0,tilt,angle);
        for(int j=0;j<21;j++) p[j]=pos+V.Transform(p[j],q);
        return new Sample{Side=side,Track=side+1,Epoch=1,Ms=clock+40,Confidence=.95f,P=p,Hit=target,Depth=true,Near=true,Corner=true};
    }
    static Sample L(bool close=false,V d=default)=>Hand(0,t,d,close);
    static Sample R(Item obj,V d)=>Hand(1,obj,d,true);
    static void F(Sample a=null,Sample b=null,bool world=true,bool depth=true) =>
        h.Frame(clock+=40,1,world,depth,Z,Y,a,b);
    static bool Exercise(G g,bool yes) {
        Init();
        bool effect=false;
        var x=L();
        switch(g) {
        case G.Enter: if(!yes)x.Confidence=.3f;F(x);effect=h.Menu(0);break;
        case G.Point: if(!yes)x.P[8]=x.P[5]; F(x);effect=x.Ray.Y>.99f;break;
        case G.Hover: for(int i=0;i<5;i++)F(Hand(0,yes?t:null,X));effect=events.Contains(g);break;
        case G.Tap: F(L(yes));effect=t.Clicks==1;break;
        case G.DoubleTap: F(L(true));F(L());F(Hand(0,yes?t:u,X,true));effect=t.Doubles==1;break;
        case G.Drag: t.Movable=yes;F(L(true));F(L(true,X*.05f));effect=t.Position.X>.04f;break;
        case G.Release: F(L(yes));F(L());effect=t.Owners==0&&t.Clicks==1;break;
        case G.Grab: x=Hand(0,t,X,false,true);x.Near=yes;F(x);effect=t.Owners==1;break;
        case G.Drop: F(Hand(0,t,X,false,yes));F(L());effect=t.Owners==0&&events.Contains(G.Grab);break;
        case G.Twist: F(L(true));F(Hand(0,t,V.Zero,true,false,yes?.4f:.001f));effect=t.Roll>20;break;
        case G.Push: case G.Pull:
            F(L(true)); F(L(true,Z*(g==G.Push?.05f:-.05f)),depth:yes);
            effect=Math.Abs(t.Position.Z)>.04f;break;
        case G.Page: t.Panel=yes;F(L());F(L(false,.06f*X));effect=t.Page==1;break;
        case G.Scroll: t.Panel=true; F(L());F(L(false,.06f*(yes?Y:X+Y)));effect=t.Scroll>.05f;break;
        case G.PalmMenu: if(!yes)x.P[0]=Y*.03f;F(x);effect=h.Menu(0);break;
        case G.Tilt: case G.Experiment:
            t.CanTilt=g==G.Experiment||yes;t.Open=yes;t.OverCup=true;
            t.Source=new Bottle("H2O",60,30);t.Cup=new Bottle("",10,0);
            F(L(true)); F(Hand(0,t,V.Zero,true,false,0,.95f));
            effect=g==G.Tilt?t.Pitch>45:t.Cup.Amount>0&&t.Source.Amount<30;
            F();float amount=t.Source.Amount;F(); Check(t.Source.Amount==amount,"lost pour");break;
        case G.Separate:
            t.Socket=true;t.Axis=yes?X:Y;F(L(true));F(L(true,.08f*X));effect=t.Detached;break;
        case G.Assemble:
            t.Socket=t.Detached=true; F(L(true));x=L();x.Aligned=yes;F(x);effect=!t.Detached;break;
        case G.Restore:
            F(); t.Position=X; h.Button(t,true,yes); effect=t.Position==V.Zero;break;
        default:
            bool both=g==G.PushBoth||g==G.PullBoth;
            Item other=yes||both||g==G.FrameRegion?t:u;
            t.Panel=g==G.Resize;t.Lens=g==G.FrameRegion;
            F(L(true,-.1f*X),R(other,.1f*X));
            V offset=both?Z*(g==G.PushBoth?.04f:-.04f):V.Zero;
            V arm=g==G.Shrink?.06f*X:g==G.Steer?.1f*X+.06f*Y:.14f*X;
            x=L(true,offset-arm);x.Corner=yes;
            F(R(other,offset+arm),x,depth:yes||!both);
            effect=g switch {
                G.Transform=>t.Owners==3, G.Enlarge or G.Resize=>t.Scale>1.3f,
                G.Shrink=>t.Scale<.7f, G.Steer=>t.Roll>20, G.FrameRegion=>t.Zoom>1.3f,
                G.PullBoth=>t.Position.Z<-.03f,G.PushBoth=>t.Position.Z>.03f,_=>false};
            break;
        }
        return events.Contains(g)==yes && effect==yes;
    }
    static void Extra() {
        Init();var match=new Association();
        var a0=L(false,-.1f*X);var b0=R(u,.1f*X);match.Assign(40,1,a0,b0);
        clock+=40;var a1=L(false,-.03f*X);var b1=R(u,.03f*X);match.Assign(80,1,b1,a1);
        clock+=40;var a2=L(false,.04f*X);var b2=R(u,-.04f*X);match.Assign(120,1,b2,a2);
        Check(a0.Track>0 && a2.Track==a0.Track && b2.Track==b0.Track,"velocity crossing");
        clock+=40;var bad=L(false,-.11f*X);match.Assign(160,1,bad,null);Check(bad.Track==0,"flipped side");
        Init();
        F(L(true,-.04f*X),R(u,.04f*X));
        F(R(u,-.04f*X),L(true,.04f*X));
        Check(t.Position.X>.07f&&u.Position.X<-.07f,"cross");
        V saved=t.Position;
        F(R(u,-.09f*X));Check(t.Suspended==1&&u.Position.X<-.12f,"independent");
        var alien=L(true,X);alien.Track=8;F(alien);Check(t.Suspended==1,"wrong track");
        F(L(true,X));Check(t.Position==saved&&t.Suspended==0,"rebase");
        F(L(true,1.05f*X));Check(t.Position.X>.12f,"resume");
        F(world:false);Check(t.Owners==0,"pose");
        F(L(true));Check(t.Owners==0,"no replay");
        F(L());t.UI=true; F(L(true),world:false);Check(t.Owners==1,"UI");
        Check(!h.Button(t,true,true),"ownership");
        Init();F();Check(!h.Place(t,true)&&h.Preview==t,"preview");
        h.Place(t,false);Check(h.Preview==null,"cancel");
        t.Position=X;h.Place(t,true);Check(h.Place(t,true)&&t.Home==X,"confirm");
        Init();F(L(true));for(int i=0;i<10;i++)F();
        F(L(true));Check(t.Owners==0,"timeout");
        Init();var stale=L(true);stale.Ms=-200;F(stale);Check(t.Owners==0,"stale");
        Init();F(L(true));h.Frame(80,2,true,true,Z,Y,L(true));Check(t.Owners==0,"epoch");
        for(int i=0;i<2;i++) {
            Init();u.UI=true;F(Hand(i,null,X),Hand(1-i,u,Y,true),false);
            Check(h.Menu(i)&&u.Clicks==1,"bilateral menu");
        }
        Init();
        foreach(var obj in new[]{t,u}) {
            obj.Source=new Bottle("H2O",100,60);obj.Cup=new Bottle("",100,0);
            obj.Open=obj.CanTilt=obj.OverCup=true;
        }
        F(L(true),R(u,X));
        F(Hand(0,t,V.Zero,true,false,0,.95f),Hand(1,u,X,true,false,0,.95f));
        float left=t.Cup.Amount,right=u.Cup.Amount;
        F(Hand(1,u,X,true,false,0,.95f));
        Check(left>0 && right>0 && t.Cup.Amount==left && u.Cup.Amount>right,"dual pour");
        Init();t.Panel=true;
        var mixed=R(t,X);mixed.Corner=false;
        F(L(true),mixed);
        for(int i=1;i<=8;i++) {
            mixed=R(t,X);mixed.Corner=false;F(L(true,.01f*i*X),mixed);
        }
        Check(t.Owners==1&&t.Position.X>.07f,"mixed corner");
        Init(); F(L(true),R(u,X));
        var wrong=L(true,X);wrong.Track=2;
        var other=R(u,V.Zero);other.Track=1;
        F(wrong,other); Check(t.Suspended==1 && u.Suspended==2,"identity ambiguity");
        Init(); F(L(true)); h.Stop(); F(L(true));Check(t.Owners==0,"pause");
        Init(); F(L(true)); var invalid=L(true); invalid.P[11]=new V(float.NaN);
        F(invalid); Check(t.Suspended==1,"NaN");
        var lab=JsonSerializer.Deserialize<Lab>(File.ReadAllText("lab.json"),new JsonSerializerOptions{IncludeFields=true});
        Check(lab.bottles.Select(b=>b.id).Distinct().Count()==39,"39");
        foreach(var stock in lab.bottles) {
            var a=stock.Spawn();var b=stock.Spawn();var cup=new Bottle("",2,0,stock.unit);
            Check(a.Transfer(cup,5)==2 && a.Transfer(cup,1)==0 && a.Amount+2==b.Amount,"conservation");
        }
        Check(lab.Guide(null).Count()==0 && lab.Observe(new[]{"NaOH","HCl"}).kind=="reaction"
            && lab.Observe(new[]{"FeSO4","KMnO4"})==null,"science");
        foreach(var lesson in lab.library) Check(lab.Guide(lesson.chapter).Contains(lesson)&&lab.Observe(lesson.ids)==lesson,"guide");
        var anatomy=new Anatomy();
        using var atlas=JsonDocument.Parse(File.ReadAllText("atlas.json"));
        foreach(var p in atlas.RootElement.GetProperty("parts").EnumerateArray()) {
            Check(p.GetProperty("nameInFBX").GetBoolean(),"FBX name");
            anatomy.Parts.Add(p.GetProperty("id").GetString(),new Item{Socket=true,Detached=true,Position=X});
        }
        Init(); F();Check(anatomy.Parts.Count==38 && anatomy.Reassemble(h,true)&&
            anatomy.Parts.Values.All(v=>!v.Detached && v.Position==V.Zero),"heart");
        anatomy.Isolated="heart";anatomy.Cut=0;
        Check(!anatomy.Visible("brain",Layer.Organs,-1)&&!anatomy.Visible("heart",Layer.Organs,1)
            && anatomy.Visible("heart",Layer.Organs,-1),"slice");
        for(int i=0;i<100;i++) {
            var phase=Anatomy.Heart(i*.01,60);
            Check(!(phase.av&&phase.outflow)&&phase.contraction>=0&&phase.contraction<=1,"valves");
        }
        Check(Loupe.Sample(.55f*X,.5f*X,2,.2f,2,out V uv)&&Math.Abs(uv.X-.525f)<.001f&&
            !Loupe.Sample(.8f*X,.5f*X,2,.2f,2,out _),"lens");
    }
    static void Main(string[] args) {
        var rows=new List<string>{"id,gesture,positive,negative,offlinePositive,offlineNegative,Unity,HONOR"};
        var specs=File.ReadAllLines("cases.csv");
        foreach(G g in Enum.GetValues<G>()) {
            Check(Exercise(g,true),g+"+"); Check(Exercise(g,false),g+"-");
            rows.Add($"{(int)g:D2},{g},"+specs[(int)g-1]+",PASS,PASS,NOT RUN,NOT RUN");
        }
        Extra();File.WriteAllLines(args[0],rows);
        Console.Error.WriteLine("PASS offline C# 28 pairs + ownership/loss/placement/lab/atlas/lens");
    }
}
}
#endif
