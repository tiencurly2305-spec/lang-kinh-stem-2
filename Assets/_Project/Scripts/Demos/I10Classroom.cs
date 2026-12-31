using UnityEngine;
using UnityEngine.UI;

namespace CardboardXR.Demos
{
    public interface II10Classroom
    {
        Texture Preview { get; }
        string Status { get; }
        bool Sending { get; }
        bool StartPreview();
        void ExcludePreview(RawImage image);
        bool Share(string code);
        void Stop();
    }

    // Pure so a host-side probe can compile the same policy in all build profiles.
    public static class CastCapability
    {
        public static string Blocker(bool registered,bool active,bool readback)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(!registered)return "Thiếu I10CastHost trong Core. Dừng trước khi dò mạng.";
            if(!active)return "Mô-đun trình chiếu đã tắt. Mở lại phòng học.";
#if !STEM_CAST_WEBRTC
            if(!readback)return "GPU không hỗ trợ đọc khung JPEG bất đồng bộ.";
#endif
            return null;
#else
            return "Bản này thiếu CAST. Cần Android Development Build. Chưa dò Wi-Fi.";
#endif
        }
    }

    public static class I10Classroom
    {
        static II10Classroom relay;
        public static string Blocker => CastCapability.Blocker(
            relay != null && (!(relay is Object obj) || obj),
            !(relay is Behaviour b) || b && b.isActiveAndEnabled, SystemInfo.supportsAsyncGPUReadback);
        public static II10Classroom Relay
        {
            get => Blocker == null ? relay : null;
            set => relay = value;
        }
        public static void Release(II10Classroom owner)
        {
            if(ReferenceEquals(relay,owner))relay=null;
        }
        public static bool AuraOptInRequested { get; set; }
        public static string DesktopAuraStatusText { get; set; } = "";
    }
}

