using System;
using System.Runtime.InteropServices;
using CardboardXR.Stereo;
using UnityEngine;
namespace UnityEngine {
    public class Obj { public static implicit operator bool(Obj v)=>v!=null; }
    public class Camera:Obj { public float nearClipPlane,farClipPlane; }
    public static class Screen { public static int width,height; public static ScreenOrientation orientation; }
    public record struct Vector3(float x,float y,float z) {
        public static Vector3 Lerp(Vector3 a,Vector3 b,float u)=>throw new NotSupportedException();
    }
    public record struct Quaternion(float x,float y,float z,float w) {
        public static Quaternion Slerp(Quaternion a,Quaternion b,float u)=>throw new NotSupportedException();
    }
    public record struct Pose(Vector3 position,Quaternion rotation);
    public struct Rect {}
    public struct Matrix4x4 {}
    public enum ScreenOrientation { LandscapeLeft }
}
namespace UnityEngine.XR.ARSubsystems {
    public struct XRCameraIntrinsics { public int resolution; }
    public struct XRCameraParams { public float zNear,zFar,screenWidth,screenHeight;public ScreenOrientation screenOrientation; }
}
namespace UnityEngine.XR.ARCore {
    public class ARCoreSessionSubsystem {public bool running=true; public IntPtr nativePtr; }
    public class ARCoreCameraSubsystem:ARCoreSessionSubsystem {
        public bool TryGetLatestFrame(ARSubsystems.XRCameraParams p,out ARCoreCameraSubsystem result) {
            result=this; return true;
        }
    }
}
namespace UnityEngine.XR.ARFoundation {
    public class ARSession:Obj {public ARCore.ARCoreSessionSubsystem subsystem=new();}
    public class ARCameraManager:Obj {public ARCore.ARCoreCameraSubsystem subsystem=new();}
}
class ReaderProbe {
    [DllImport("arcore_sdk_c")] static extern IntPtr fixture(int session,int mode);
    [DllImport("arcore_sdk_c")] static extern int balance();
    static void Main() {
        var reader=new ArFrameReader();
        var session=new UnityEngine.XR.ARFoundation.ARSession();
        var camera=new UnityEngine.XR.ARFoundation.ARCameraManager();
        for(int i=0;i<1000;i++){
            int mode=i%5;
            session.subsystem.nativePtr=fixture(1,mode);
            camera.subsystem.nativePtr=fixture(0,mode);
            var value=new FrameEvidence{FrameNs=mode==4?17:1000000000};
            string reason=reader.Read(session,camera,new Camera(),ref value);
            string expected=mode==1?"NATIVE_PTR_VERSION":mode==4?"FRAME_TIMESTAMP_MISMATCH":null;
            if(reason!=expected||balance()!=0)throw new Exception("lifetime/version mismatch "+mode+" "+reason);
            if(reason!=null)continue;
            if(value.ConfigId!="parent"||value.ActiveId!=(mode==2?null:"child")||
                value.ExposureNs!=1000000001||value.ClockDomain!=ExposureClock.CameraSensor||
                value.Tracking!=(mode!=3)||value.Tracking&&value.SessionPose.position!=new Vector3(2,3,-4))
                throw new Exception("incorrect sensor, pose or stale metadata");
        }
        Console.WriteLine("PASS SIM .NET x64 to C fixture, 1000 reads including wrong wrapper version, missing active ID, limited tracking, wrong stamp, no acquired references left. Not Android.");
    }
}
