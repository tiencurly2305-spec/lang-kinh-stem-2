#if STUB_JNI || HOST_DIALOGUE
using System;
namespace UnityEngine
{
    sealed class AndroidJavaException : Exception {}
    class AndroidJavaObject : IDisposable
    {
        public static string Packet;
        public static bool ModelEnabled = false;
        public static int ListenCalls, Thermal = 0;
        public static bool English;
        public static string LastNarration;
        public static int PlaybackState = 1;
        public static int MediaVolume = 5;
        public AndroidJavaObject(string name, params object[] args) {}
        public T Call<T>(string name, params object[] args)
        {
            object result;
            switch(name)
            {
                case "askLocal": result=ModelEnabled ? 12L : 0L; break;
                case "speechStatus": result=1|2|4|32; break;
                case "listeningNow": result=true; break;
                case "endpointAge": result=0L; break;
                case "thermalStatus": result=Thermal; break;
                case "take": result=Packet; Packet=null; break;
                case "speakEnglish": case "speak": LastNarration = (string)args[0]; result = 11L; break;
                case "playbackState": result=PlaybackState; break;
                case "mediaVolume": result=MediaVolume; break;
                case "microphoneAvailable": result=true; break;
                case "listenEnglish": case "listen": English=name=="listenEnglish"; ListenCalls++; result=1L; break;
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
