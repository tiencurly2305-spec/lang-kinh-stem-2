using System;
using System.IO;
using System.Text.Json;
using UnityEngine;
using CardboardXR.Stereo;
namespace UnityEngine.XR.ARSubsystems {
    public record struct XRCameraIntrinsics(Vector2 focalLength,Vector2 principalPoint,Vector2Int resolution);
}
namespace UnityEngine {
    public enum ScreenOrientation { LandscapeLeft,LandscapeRight }
    public record struct Vector2Int(int x,int y);
    public record struct Rect(float x,float y,float width,float height);
    public record struct Matrix4x4(int identity);
    public record struct Vector3(float x,float y,float z) {
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>new(a.x+(b.x-a.x)*t,0,0);
    }
    public record struct Quaternion(float w) {
        public static Quaternion Slerp(Quaternion a,Quaternion b,float t)=>a==b?a:throw new Exception("identity fixture only");
    }
    public record struct Pose(Vector3 position,Quaternion rotation);
    public record struct Vector2(float x,float y) {
        public float sqrMagnitude=>Dot(this,this);
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
        public static Vector2 operator *(Vector2 a,float t)=>new(a.x*t,a.y*t);
        public static float Dot(Vector2 a,Vector2 b)=>a.x*b.x+a.y*b.y;
        public static Vector2 Lerp(Vector2 a,Vector2 b,float t)=>a+(b-a)*t;
    }
    static class Mathf {
        public static int Max(int a,int b)=>Math.Max(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Abs(float a)=>Math.Abs(a);
        public static float Sqrt(float a)=>MathF.Sqrt(a);
        public static float Clamp01(float a)=>Math.Clamp(a,0,1);
    }
}
partial class Probe {
    static void Check(bool pass,string name) {
        if(!pass)throw new Exception(name);
        Console.WriteLine("PASS SIM "+name);
    }
    static void Main() {
        var group=new Camera2PhysicalDescriptor("cluster",true,true,false,true,new(10,7),new(8192,6144),6.8f,new[]{"wide","rear"});
        var main=new Camera2PhysicalDescriptor("rear",true,true,false,false,new(9.8058f,7.3544f),new(8192,6144),6.83f);
        var wide=new Camera2PhysicalDescriptor("wide",true,true,false,false,new(7,6),new(8000,6000),2);
        var catalog=new[]{group,wide,main};
        Check(!TryFindBestPhysicalMain1xDescriptor(new[]{group,wide},out _) &&
            TryFindBestPhysicalMain1xDescriptor(catalog,out var best)&&best.CameraId=="rear","hidden child, exclude logical & wide");
        Check(CheckIdentity(catalog,"rear","cluster",null)!=null && CheckIdentity(catalog,"rear","cluster","wide")!=null &&
            CheckIdentity(catalog,"rear","other","rear")!=null && CheckIdentity(catalog,"rear","cluster","rear")==null,"active physical id and parent");
        Check(VerifyArCoreIntrinsicsMatchMain1x(new(890,890),new(1280,720),main,out _,out _) &&
            !VerifyArCoreIntrinsicsMatchMain1x(new(410,410),new(1280,720),main,out _,out _),"720p intrinsics vs wide");
        var lease=new PoseLease();
        lease.Accept(1,0);
        for(int i=1;i<=12;i++)lease.Arrive(1+i*30000000L);
        Check(!lease.Fresh(360000001,.36,300000000)&&lease.LastAcceptedPoseNs==1&&
            !lease.Fresh(1,.36,300000000),"bad frames + stopped IMU expire");
        lease.Accept(380000001,.38);
        Check(lease.Fresh(390000001,.39,300000000),"valid recovery");
        var h=new FramePoseHistory();
        var f=JsonDocument.Parse(File.ReadAllText("QA/Camera/framepose.json")).RootElement;
        var v=new FramePose{SessionId=f.GetProperty("SessionId").GetInt32(),TrackingGeneration=7,AnchorGeneration=12,
            MainVerified=true,ClockDomain=ExposureClock.CameraSensor,Rotation=ScreenOrientation.LandscapeLeft,
            Intrinsics=new(new(890,890),new(640,360),new(1280,720)),Crop=new(0,0,1,1),DisplayMatrix=new(1)};
        foreach(var e in f.GetProperty("frames").EnumerateArray()) {
            v.ExposureNs=e.GetProperty("ExposureNs").GetInt64(); v.Sequence=e.GetProperty("Sequence").GetInt64();
            v.WorldPose=new(new(e.GetProperty("position")[0].GetSingle(),0,0),new(1));
            Check(h.Push(v),"push "+v.Sequence);
        }
        foreach(var item in f.GetProperty("lookups").EnumerateObject()) {
            bool ok=h.TryGet(long.Parse(item.Name),out var p);
            Check(item.Value.ValueKind==JsonValueKind.Null?!ok:ok&&Math.Abs(p.WorldPose.position.x-item.Value.GetSingle())<1e-6,"lookup "+item.Name);
        }
        Check(!h.Push(v),"duplicate");
        foreach(var changed in new[]{v with{TrackingGeneration=8},v with{AnchorGeneration=13},v with{SessionId=42},
            v with{Rotation=ScreenOrientation.LandscapeRight},v with{ClockDomain=ExposureClock.ArFrame}}) {
            h.Clear(); h.Push(v); h.Push(changed with{Sequence=103,ExposureNs=1080000000});
            Check(!h.Current(v)&&!h.TryGet(1060000000,out _),"epoch/geometry barrier");
        }
        h.Clear(); h.Push(v); h.Push(v with{Sequence=103,ExposureNs=1160000000});
        Check(!h.TryGet(1100000000,out _),"gap");
        for(int i=0;i<50;i++)h.Push(v with{Sequence=104+i,ExposureNs=1200000000L+i*33000000L});
        Check(!h.Current(v)&&!h.TryGet(v.ExposureNs,out _),"bounded history / stale");
        var gate=new AnchorRequestGate();
        var (epoch,ticket)=gate.Begin(5);
        gate.InvalidateAll();
        Check(!gate.TryCommit(5,epoch,ticket,true,true,true,true,true),"late anchor across loss");
        var (e2,t2)=gate.Begin(5);
        Check(!gate.TryCommit(5,e2,t2,false,true,true,true,true),"support plane missing");
        var (e3,t3)=gate.Begin(5);
        Check(gate.TryCommit(5,e3,t3,true,true,true,true,true)&&!gate.TryCommit(5,e3,t3,true,true,true,true,true),"fresh request once after plane arrival");
        Vector2[] plane={new(-2,-2),new(2,-2),new(2,2),new(-2,2)};
        Vector2[] notch={new(-2,-2),new(2,-2),new(2,2),new(.2f,2),new(.2f,.1f),new(.1f,.1f),new(.1f,2),new(-2,2)};
        foreach(int angle in new[]{0,45,90}){
            float a=angle*MathF.PI/180, c=MathF.Cos(a),s=MathF.Sin(a);
            bool Fits(Vector2[] poly,float x)=>IsOrientedRectangleInsidePolygon2D(new(x,0),new(c,s),new(-s,c),.7f,.4f,poly);
            Check(Fits(plane,0)&&!Fits(plane,1.95f)&&!Fits(notch,0),"footprint edge + concave "+angle);
        }
    }
}
