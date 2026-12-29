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

    public static class I10Classroom
    {
        public static II10Classroom Relay { get; set; }
        public static bool AuraOptInRequested { get; set; }
        public static string DesktopAuraStatusText { get; set; } = "";
    }
}

