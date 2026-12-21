using UnityEngine;
namespace Stem.Cast
{
    internal sealed class AndroidHeat : System.IDisposable
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject service;
#endif
        public int Read(){
#if UNITY_ANDROID && !UNITY_EDITOR
            try{
                if(service==null){
                    using(var api=new AndroidJavaClass("android.os.Build$VERSION"))
                        if(api.GetStatic<int>("SDK_INT")<29)return -1;
                    using(var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using(var activity=player.GetStatic<AndroidJavaObject>("currentActivity"))
                        service=activity.Call<AndroidJavaObject>("getSystemService","power");
                }
                int x=service.Call<int>("getCurrentThermalStatus");return x>=0&&x<=6?x:-1;
            }catch(System.Exception){Dispose();}
#endif
            return -1;
        }
        public void Dispose(){
#if UNITY_ANDROID && !UNITY_EDITOR
            service?.Dispose();service=null;
#endif
        }
    }
}
