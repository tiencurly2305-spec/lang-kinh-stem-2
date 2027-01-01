// Test doubles only. No ARCore session, Unity engine, model file or captured pixels.
using System;
using UnityEngine;
using Unity.Collections;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.ARFoundation;
namespace Unity.Collections {
    public enum Allocator { Persistent }
    public struct NativeArray<T> {
        T[] data;
        public NativeArray(T[] array) => data=array;
        public NativeArray(int n, Allocator a) => data=new T[n];
        public bool IsCreated => data!=null;
        public int Length => data.Length;
        public T this[int index] => data[index];
        public void Dispose() => data=null;
        public static void Copy(NativeArray<T> src, NativeArray<T> dst,int n)=>Array.Copy(src.data,dst.data,n);
    }
}
namespace Unity.InferenceEngine {
    public enum BackendType { GPUCompute, CPU }
    public class ModelAsset : UnityEngine.Object {}
}
namespace UnityEngine {
    public static class Resources { public static T Load<T>(string name) where T:new()=>new(); }
    public class Object { public static implicit operator bool(Object o)=>o!=null; }
    public static class Debug { public static void Log(string s) {} public static void LogWarning(string s) {} }
    public static class Time { public static double unscaledTimeAsDouble => NativeImu.ms*.001; }
    public static class NativeImu { public static bool Supported=>true; public static long ms; public static long NowNs()=>ms*1000000; }
    public class Texture2D:Object {
        public int width=1280,height=720;
        public NativeArray<T> GetRawTextureData<T>()=>new(new T[width*height*4]);
    }
    public class Camera:Object {
        public readonly ARCameraManager feed=new();
        public Pose transform=>new(Vector3.zero,new());
        public T GetComponent<T>() where T:class=>feed as T;
    }
    public record struct Matrix4x4(float m00,float m01,float m10,float m11);
    public record struct Pose(Vector3 position,Quaternion rotation);
    public record struct Ray(Vector3 origin,Vector3 direction);
    public record struct Vector2Int(int x,int y) {
        public static implicit operator Vector2(Vector2Int v)=>new(v.x,v.y);
    }
    public enum ScreenOrientation { LandscapeLeft, LandscapeRight }
    public record struct Rect(float x,float y,float width,float height);
    public record struct RectInt(int x,int y,int width,int height);
    public record struct Vector2(float x,float y) {
        public static Vector2 right=>new(1,0);
        public static Vector2 down=>new(0,-1);
        public static Vector2 positiveInfinity=>new(float.PositiveInfinity,float.PositiveInfinity);
        public static Vector2 negativeInfinity=>new(float.NegativeInfinity,float.NegativeInfinity);
        public static Vector2 Min(Vector2 a,Vector2 b)=>new(Math.Min(a.x,b.x),Math.Min(a.y,b.y));
        public static Vector2 Max(Vector2 a,Vector2 b)=>new(Math.Max(a.x,b.x),Math.Max(a.y,b.y));
        public static float Dot(Vector2 a,Vector2 b)=>a.x*b.x+a.y*b.y;
        public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
        public static Vector2 operator *(Vector2 a,float b)=>new(a.x*b,a.y*b);
        public static Vector2 operator /(Vector2 a,float b)=>new(a.x/b,a.y/b);
    }
    public record struct Vector3(float x,float y,float z) {
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a*(1-t)+b*t;
        public static Vector3 zero=>default;
        public static Vector3 right=>new(1,0,0);
        public static Vector3 forward=>new(0,0,1);
        public Vector3 normalized=>this*(1/MathF.Sqrt(x*x+y*y+z*z));
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
    }
    public struct Quaternion {
        System.Numerics.Quaternion raw;
        System.Numerics.Quaternion Value=>raw.LengthSquared()==0?System.Numerics.Quaternion.Identity:raw;
        public static Quaternion Slerp(Quaternion a,Quaternion b,float t)=>
            new(){raw=System.Numerics.Quaternion.Slerp(a.Value,b.Value,t)};
        public static Vector3 operator *(Quaternion q,Vector3 v){
            var p=System.Numerics.Vector3.Transform(new System.Numerics.Vector3(v.x,v.y,v.z),q.Value);
            return new(p.X,p.Y,p.Z);
        }
        public static Quaternion operator *(Quaternion a,Quaternion b)=>new(){raw=a.Value*b.Value};
        public static Quaternion AngleAxis(float angle,Vector3 axis)=>new(){
            raw=System.Numerics.Quaternion.CreateFromAxisAngle(new(axis.x,axis.y,axis.z),angle/Mathf.Rad2Deg)};
    }
    public static class Mathf {
        public const float PI=MathF.PI, Rad2Deg=180/PI;
        public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);
        public static float Cos(float x)=>MathF.Cos(x);
        public static float Sin(float x)=>MathF.Sin(x);
        public static float Atan2(float y,float x)=>MathF.Atan2(y,x);
        public static float Exp(float x)=>MathF.Exp(x);
        public static int Max(int a,int b)=>Math.Max(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Abs(float x)=>Math.Abs(x);
        public static float Sign(float x)=>Math.Sign(x);
        public static float Floor(float x)=>MathF.Floor(x);
        public static int CeilToInt(float x)=>(int)MathF.Ceiling(x);
        public static int FloorToInt(float x)=>(int)MathF.Floor(x);
    }
    public enum TextureFormat { RGBA32 }
}
namespace UnityEngine.XR.ARFoundation {
    public record struct ARCameraFrameEventArgs(Matrix4x4? displayMatrix);
    public sealed class ARCameraManager:Object {
        public event Action<ARCameraFrameEventArgs> frameReceived;
        public bool isActiveAndEnabled=true, hasLens=true;
        public int listeners=>frameReceived?.GetInvocationList().Length??0;
        public void Display(Matrix4x4 matrix)=>frameReceived?.Invoke(new(matrix));
        public XRCpuImage next;
        public XRCameraIntrinsics lens=new(new(54,52),new(31,29),new(64,64));
        public bool TryGetIntrinsics(out XRCameraIntrinsics intr){intr=lens;return hasLens;}
        public bool TryAcquireLatestCpuImage(out XRCpuImage image){image=next;next=null;return image!=null;}
    }
}
namespace UnityEngine.XR.ARSubsystems {
    public record struct XRCameraIntrinsics(Vector2 focalLength,Vector2 principalPoint,Vector2Int resolution);
    public sealed class XRCpuImage:IDisposable {
        public readonly double timestamp;
        public int width=64,height=64,disposals;
        public XRCpuImage(long ms)=>timestamp=ms*.001;
        public AsyncConversion result;
        public void Dispose(){if(++disposals!=1)throw new Exception("CPU double dispose");}
        public enum Transformation { None }
        public enum AsyncConversionStatus { Processing, Ready, Failed }
        public struct ConversionParams {
            public RectInt inputRect; public Vector2Int outputDimensions;
            public TextureFormat outputFormat; public Transformation transformation;
        }
        public AsyncConversion ConvertAsync(ConversionParams p)=>result=new();
        public sealed class AsyncConversion:IDisposable {
            public int disposals;
            public AsyncConversionStatus status=AsyncConversionStatus.Ready;
            public NativeArray<T> GetData<T>()=>disposals==0?new(new T[64*64*4]):throw new Exception("read after release");
            public void Dispose(){if(++disposals!=1)throw new Exception("conversion double dispose");}
        }
    }
}
