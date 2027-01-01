using System;
using System.Threading.Tasks;
using CardboardXR.Hands;
using CardboardXR.Stereo;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;
using AuraHands;
using V=System.Numerics.Vector2;

namespace AuraHands {
    public sealed class UnityModels:IModels {
        readonly RegionAgeRegression.Model model=new(()=>{});
        internal static TaskCompletionSource<bool> hold;
        internal static int live,peak;
        public UnityModels(ModelAsset a,ModelAsset b,BackendType backend){peak=Math.Max(peak,++live);}
        public async Task Detect(float[] input,float[] boxes,float[] scores) {
            if(hold!=null) await hold.Task;
            await model.Detect(input,boxes,scores);
        }
        public async Task Landmarks(float[] input,float[] xyz,float[] presence,float[] side) {
            if(hold!=null) await hold.Task;
            await model.Landmarks(input,xyz,presence,side);
        }
        public void Dispose()=>live--;
    }
}

sealed class Scenario:IPlus,IExposureAuthority {
    int error, anchor=7;
    public bool IsFramePoseCurrent(FramePose f) => f.MainVerified && f.SessionId==2 && f.AnchorGeneration==anchor;
    public bool TryGetFramePose(long ns,out FramePose f){
        f=new FramePose {
            SessionId=error==4?3:2, AnchorGeneration=anchor, MainVerified=error!=5,
            ExposureNs=ns+(error==1?1000:0), Sequence=ns/1000000,
            ClockDomain=error==2?ExposureClock.Unknown:ExposureClock.CameraSensor,
            DisplayMatrix=new(1,0,0,-1), Crop=new(0,0,error==3?.5f:1,1),
            WorldPose=new(new Vector3(ns/1e9f,2,3),new()),
            Intrinsics=new(new(54,52),new(31,29),new(64,64))
        };
        return error!=6;
    }
    static async Task SuspensionTest(){
        NativeImu.ms=2000;
        var camera=new Camera();
        var feed=camera.feed;
        var host=new Scenario();
        int updates=0;
        using var ar=new H09Capture(camera,host,v=>updates++,false,false);
        feed.Display(new(1,0,0,-1));
        void Push(long now,long stamp) {
            NativeImu.ms=now;
            feed.next=new XRCpuImage(stamp);
            ar.Tick(); ar.Tick();
        }
        Push(2001,2001);
        await ar.Work;
        Check(ar.BothSeen && updates==1,"initial tracks");
        UnityModels.hold=new(TaskCreationOptions.RunContinuationsAsynchronously);
        Push(2051,2051);
        Push(2101,2101);
        ar.Suspend();
        ar.Suspend();
        Check(!ar.ViewCurrent && !ar.HasCapture && !ar.BothSeen && UnityModels.live==1 && feed.listeners==1,"soft suspend lost worker");
        UnityModels.hold.SetResult(true);
        await ar.Work;
        UnityModels.hold=null;
        Check(updates==1,"late result during suspension");
        Push(2220,2170); // CPU frame buffered while actions were blocked
        await ar.Work;
        Check(updates==1 && !ar.ViewCurrent,"suspended frame restored input");
        Push(2270,2260);
        await ar.Work;
        Check(ar.VisibleHands==2 && ar.BothSeen && updates==2 && ar.ViewCurrent && UnityModels.peak==1,"failed to recover on new exposure");
        host.anchor++;
        Check(!ar.ViewCurrent && ar.VisibleHands==0 && !ar.BothSeen,"stale visible hands after generation change");
        Console.WriteLine("PASS SIM suspend x2 active+pending, reject buffered CPU, fresh pair on same worker, generation revokes visibility");
    }
    static async Task PoseTest(){
        var camera=new Camera();
        var host=new Scenario();
        int updates=0;
        NativeImu.ms=4000;
        using var session=new H09Capture(camera,host,v=>{
            Check(Math.Abs(v.Ray(new V(.5f,.5f)).origin.x-v.TimestampMs/1000f)<.00001f &&
                v.Intrinsics.principalPoint.x==31,"used current camera instead of exposure");
            updates++;
        },false,false);
        var feed=camera.feed;
        feed.hasLens=false; // current lens is deliberately unavailable
        feed.Display(new(1,0,0,-1));
        async Task Expose(int error,bool revoke=false){
            NativeImu.ms+=32;
            host.error=error;
            var img=feed.next=new XRCpuImage(NativeImu.ms-(updates==0?95:25));
            session.Tick();
            NativeImu.ms+=9;
            session.Tick();
            if(revoke) { Check(!session.Work.IsCompleted,"missing worker"); host.anchor++; UnityModels.hold.SetResult(true); }
            await session.Work;
            Check(img.disposals==1 && img.result.disposals==1,"leaked native handle");
        }
        for(int e=1;e<=6;e++)await Expose(e);
        Check(updates==0 && session.PoseRejected==6,"stamp/domain/crop/session/1x/missing");
        await Expose(0);
        Check(updates==1 && session.ViewCurrent,"delayed pose");
        UnityModels.hold=new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Expose(0,true);
        UnityModels.hold=null;
        Console.WriteLine($"updates={updates} current={session.ViewCurrent} rejected={session.PoseRejected} offered={session.Offered} delivered={session.Delivered} busy={session.Work.Status} stage={session.Stage} err={session.Error}");
        Check(updates==1 && !session.ViewCurrent && session.PoseRejected==7,"late result after anchor loss");
        await Expose(0);
        Check(session.GeometryChanged && updates==1 && session.Delivered==1,"new anchor renewed old capture");
        Console.WriteLine("PASS SIM exposure 95ms old, invalid stamp/clock/crop/session/1x/missing, revocation during inference and generation change");
    }
    public const string Session="ar-test";
    public ImageMap map=ImageMap.Crop(0,0,1,1,0,false,1,false);
    public Hit UI(Side side,V uv)=>default;
    public Hit World(Side side,V uv)=>default;
    public bool Alive(string id)=>false;
    public Context Permissions(Hit left,Hit right)=>default;
    public int enters;
    public void Send(Intent e){if(e.kind==Gesture.Enter && e.phase==Phase.Begin)enters++;}
    static void Check(bool ok,string why){if(!ok) throw new Exception(why);}
    static void ProjectionGrid() {
        int count=0;
        foreach(var x in new Vector2[]{new(1,0),new(0,1),new(-1,0),new(0,-1)})
        foreach(int sign in new[]{1,-1}) {
            var y=new Vector2(-x.y*sign,x.x*sign);
            var m=H09Capture.UprightMap(x,y,1280,720,false);
            var lens=new XRCameraIntrinsics(new(951,948),new(641,344),new(1280,720));
            var view=new H09Capture.View(1,default,lens,x,y);
            Check(m.Valid && Math.Abs(m.aspect-(x.x==0?720f/1280:1280f/720))<1e-5f,"wrong oriented aspect");
            foreach(float u in new[]{0,.5f,1}) foreach(float v in new[]{0,.5f,1}) {
                V screen=m.Map(new V(u,v));
                var ray=view.Ray(screen).direction;
                var expected=x*((1280*u-641)/951)+y*((720*v-344)/948);
                Check(Math.Abs(ray.x/ray.z-expected.x)<1e-5f && Math.Abs(ray.y/ray.z-expected.y)<1e-5f,
                    "ray does not match intrinsics");
                Check(screen.X==.5f+x.x*(u-.5f)+y.x*(v-.5f) &&
                      screen.Y==.5f-x.y*(u-.5f)-y.y*(v-.5f),"gesture UV axes");
                count++;
            }
        }
        Console.WriteLine($"PASS synthetic rays {count}/72: center, edges, corners; 4 rotations x 2 axis parities");
    }
    static void MotionEffects(){
        foreach(var gesture in new[]{Gesture.Twist,Gesture.Steer,Gesture.Tilt}){
            var turn=new Intent {kind=gesture,value=MathF.PI/2};
            var q=Projection.Rotation(turn,default,default);
            var point=q*new Vector3(0,1,0);
            Check(MathF.Abs(point.y)<1e-5 && (gesture==Gesture.Tilt ? point.z>.999f : point.x<-.999f),
                  "wrong twist / steer / tilt axis");
        }
        float ratio=1;
        for(int cycle=0;cycle<10;cycle++){
            ratio=Projection.Scale(new Intent{kind=Gesture.Enlarge,value=5},ratio,.55f,1.8f);
            Check(ratio==1.8f,"growth accumulated");
            ratio=Projection.Scale(new Intent{kind=Gesture.Shrink,value=.1f},ratio,.55f,1.8f);
            Check(ratio==.55f,"shrink accumulated");
        }
        Console.WriteLine("PASS SIM Projection.Rotation Twist/Steer/Tilt axes, 10 enlarge/shrink clamp cycles via System.Numerics");
    }
    static async Task Main(){
        MotionEffects();
        ArStartup.Run();
        await SuspensionTest();
        await PoseTest();
        ProjectionGrid();
        await RegionAgeRegression.Run();
        var camera=new Camera();
        var feed=camera.feed;
        var host=new Scenario();
        int frames=0;
        H09Capture Open()=>new(camera,host,v=>frames++,false,false);
        NativeImu.ms=10000;
        using var ar=Open();
        void Tick(long ms){NativeImu.ms=ms; ar.Tick();}
        XRCpuImage Push(long ms,long? stamp=null){
            var image=feed.next=new XRCpuImage(stamp??ms);
            Tick(ms);
            Check(image.disposals==1,"CPU image lease");
            return image;
        }
        Tick(10000);
        Check(ar.Stage.Contains("ma trận"),"axes");
        feed.Display(new(1,0,0,-1));
        Tick(10001);
        Check(ar.CpuMisses==1,"missing CPU image");
        feed.hasLens=false; // H09 must never borrow intrinsics from the current camera
        Push(10003,9700);
        Check(ar.Expired==1,"stale exposure");
        var ok=Push(10004);
        Tick(10014);
        await ar.Work;
        Check(ar.Error==null && ar.Delivered==1 && ar.BothSeen && frames==1 && host.enters==2 &&
            ok.result.disposals==1,"two hands through capture and bridge");
        Push(10050,10004);
        Check(ar.Repeated==1,"duplicate");
        var stalled=Push(10051);
        stalled.result.status=XRCpuImage.AsyncConversionStatus.Processing;
        Tick(10232);
        Check(stalled.result.disposals==1 && ar.ConversionsFailed==1,"conversion timeout");
        var failed=Push(10233);
        failed.result.status=XRCpuImage.AsyncConversionStatus.Failed;
        Tick(10234);
        Check(failed.result.disposals==1 && ar.ConversionsFailed==2,"conversion failure");
        var old=Push(10280);
        Tick(10460);
        Check(old.result.disposals==1 && ar.Delivered==1 && ar.Expired==2,"hard 180ms boundary");
        var recovered=Push(10461);
        Tick(10471);
        await ar.Work;
        Check(ar.Delivered==2 && ar.BothSeen && recovered.result.disposals==1,"reacquisition");
        for(int i=1;i<=26;i++) {
            feed.Display(new(1,0,0,-1)); // texture events continue while CPU stamp is frozen
            Push(10461+50*i,10461);
        }
        Check(ar.Repeated==27 && ar.Delivered==2 && !ar.BothSeen,"frozen timestamp accepted");
        var fresh=Push(11810);
        Tick(11820);
        await ar.Work;
        Check(ar.Delivered==3 && ar.BothSeen && fresh.result.disposals==1,"fresh timestamp after freeze");
        Console.WriteLine("PASS SIM 1300 ms of duplicate CPU timestamps, no delivery, fresh exposure reacquired");
        var rotating=Push(11860);
        feed.Display(new(0,1,1,0));
        Check(ar.GeometryChanged,"axes change");
        ar.Dispose();
        Check(rotating.result.disposals==1 && feed.listeners==0 && UnityModels.live==0,"rotation drain");
        Console.WriteLine("PASS synthetic AR CPU -> conversion -> sampler -> stub model -> two-hand identity; missing, duplicate, stale, failed, timeout, recovery, disposal");
        using var next=Open();
        feed.Display(new(1,0,0,-1));
        UnityModels.hold=new(TaskCreationOptions.RunContinuationsAsynchronously);
        for(int i=0;i<5;i++) {
            NativeImu.ms+=50;
            var image=feed.next=new XRCpuImage(NativeImu.ms);
            next.Tick(); next.Tick();
            Check(image.disposals==1 && image.result.disposals==1,"queued image not released");
        }
        NativeImu.ms+=2100;
        Check(next.WorkerStalled && next.Replaced==3,"single replaceable slot");
        next.Dispose();
        UnityModels.hold.SetResult(true);
        await next.Work;
        Check(next.Error==null && next.Delivered==0 && frames==3 && UnityModels.live==0 &&
            UnityModels.peak==1 && feed.listeners==0,"obsolete result or overlapping model");
        Console.WriteLine("PASS stalled inference: one active, one pending, 3 replacements, no late submission after stop");
    }
}
