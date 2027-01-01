// The production front-panel check, slider mapping, TapAt and MapUV are injected
// by p0_guards.py. Plane hits, Unity objects and external navigation are doubles.
using System;
using AuraHands;

partial class PanelProbe
{
    public readonly record struct Vector2(float x,float y);
    public readonly record struct Ray(float x,float y,float depth=1) {
        public Vector2 GetPoint(float d)=>new(x,y);
    }
    readonly struct Plane {
        public Plane(int normal,int pos){}
        public bool Raycast(Ray ray,out float d){d=ray.depth;return true;}
    }
    class RectTransform {
        public object parent;
        public int forward=>1;
        public int position=>0;
        public (float xMin,float yMin,float width,float height) rect=>(-100,-20,200,40);
        public Vector2 InverseTransformPoint(Vector2 p)=>p;
        public static implicit operator bool(RectTransform t)=>t!=null;
    }
    sealed class Slider {
        public enum Direction { LeftToRight,RightToLeft,BottomToTop,TopToBottom }
        public Direction direction;
        public bool isActiveAndEnabled=true;
        public bool IsInteractable()=>enabled;
        public bool enabled=true;
        public RectTransform handleRect,fillRect;
        public object transform=new RectTransform();
        public float normalizedValue;
        public static implicit operator bool(Slider s)=>s!=null;
    }
    sealed class Surface {
        public RectTransform rectTransform=new();
        public bool isActiveAndEnabled=true,raycastTarget=true,texture=true;
        public (float x,float y,float width,float height) uvRect=>(.25f,1,.5f,-1);
        public static implicit operator bool(Surface s)=>s!=null;
    }
    readonly Surface m_DisplaySurface=new();
    long SurfaceRevision=12;
    bool HasWeb,HasPdf=true,Picking,parked,paused,m_DynamicTexture=true;
    int clicks;
    Vector2 coord;
    void FollowPdf(Vector2 uv){coord=uv;clicks++;}
    bool NavigateWeb(int action,float u,float v){if(action!=0)return false;coord=new(u,v);clicks++;return true;}
    float uiDistance=1,worldDistance=2;
    bool priorityModal=false;
    string active="doc";
    Hit UI(Side s,System.Numerics.Vector2 v)=>new Hit{Id=active};
    void World(Side s,System.Numerics.Vector2 v){}
    bool HasRay(System.Numerics.Vector2 v,out Ray ray){ray=new(v.X,v.Y);return true;}
    static void Check(bool ok){if(!ok)throw new Exception("Panel route failed");}
    public static void Test(){
        var panel=new PanelProbe();
        var input=new Intent{hand=Side.Left,uv=new(50,10),targetId="doc"};
        bool Click(long version)=>panel.FrontPanel(input,out var hit) && panel.TapAt(hit,version);
        Check(Click(12) && panel.coord==new Vector2(.625f,.25f));
        panel.HasPdf=false;panel.HasWeb=true;
        input.hand=Side.Right;input.uv=new(-100,-20);
        Check(Click(12) && panel.coord==new Vector2(.25f,1));
        panel.worldDistance=.8f;Check(!Click(12));
        panel.worldDistance=2;panel.active="overlay";Check(!Click(12));
        panel.active="doc";panel.SurfaceRevision++;Check(!Click(12));
        panel.Picking=true;Check(!Click(13));panel.Picking=false;
        panel.paused=true;Check(!Click(13));panel.paused=false;
        panel.parked=true;Check(!Click(13));panel.parked=false;
        panel.m_DisplaySurface.raycastTarget=false;Check(!Click(13));panel.m_DisplaySurface.raycastTarget=true;
        input.uv=new(120,20);Check(!Click(13) && panel.clicks==2);
        Console.WriteLine("PASS SIM PDF/Web cropped UV, both hands, occluder, overlay, old revision, paused/hidden/parked and out-of-bounds");
        var slider=new Slider();
        int n=0;
        foreach(var direction in Enum.GetValues<Slider.Direction>()){
            slider.direction=direction;
            foreach(int step in new[]{-1,0,1,2,3,4,5}){
                float expected=Math.Clamp(step*.25f,0,1);
                if(direction==Slider.Direction.RightToLeft||direction==Slider.Direction.TopToBottom)expected=1-expected;
                Check(WriteSlider(slider,new Ray(-100+50*step,-20+10*step)) && slider.normalizedValue==expected);n++;
            }
        }
        slider.fillRect=new RectTransform{parent=slider.transform};
        Check(WriteSlider(slider,new Ray(0,0)) && slider.normalizedValue==.5f);
        slider.handleRect=new RectTransform{parent=slider.transform};
        Check(!WriteSlider(slider,new Ray(1,float.NaN)) && !WriteSlider(slider,new Ray(0,0,-1)));
        slider.enabled=false;Check(!WriteSlider(slider,new Ray(0,0)));
        Check(!SliderFraction(1,0,0,false,out _));
        Console.WriteLine($"PASS SIM slider {n} direction and clamp cases, disabled, invalid axis, NaN and behind panel");
    }
}
