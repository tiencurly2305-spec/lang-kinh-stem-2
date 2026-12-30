#if STUB_JNI
using System;
namespace UnityEngine
{
    sealed class AndroidJavaException : Exception {}
    class AndroidJavaObject : IDisposable
    {
        public static string Packet;
        public static int ListenCalls;
        public static string LastNarration;
        public static int PlaybackState = 1;
        public static int MediaVolume = 5;
        public AndroidJavaObject(string name, params object[] args) {}
        public T Call<T>(string name, params object[] args)
        {
            object result;
            switch(name)
            {
                case "take": result=Packet; Packet=null; break;
                case "speakEnglish": case "speak": LastNarration = (string)args[0]; result = 11L; break;
                case "playbackState": result=PlaybackState; break;
                case "mediaVolume": result=MediaVolume; break;
                case "microphoneAvailable": result=true; break;
                case "listenEnglish": case "listen": ListenCalls++; result=1L; break;
                default: throw new Exception(name);
            }
            return (T)result;
        }
        public void Call(string name, params object[] args)
        {
            if(name!="speak" && name!="cancel" && name!="close") throw new Exception(name);
        }
        public void Dispose() {}
    }
    sealed class AndroidJavaClass : AndroidJavaObject
    {
        public AndroidJavaClass(string name) : base(name) {}
        public T GetStatic<T>(string name) => default;
    }
}
#endif
