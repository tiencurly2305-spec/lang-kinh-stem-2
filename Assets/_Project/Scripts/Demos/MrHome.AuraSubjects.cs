using System.Collections;
using UnityEngine;

namespace CardboardXR.Demos
{
    public sealed partial class MrHome
    {
        bool openingAuraSubject;

        internal bool OpenAuraSubjectRoom(string subject)
        {
            if (subject != "math" && subject != "geography") return false;
            if (!core || !library || !core.Demos || !core.Demos.AuraReady || openingAuraSubject)
                return false;

            if (core.Demos.Current == null) return ShowAuraSubjectRoom(subject);
            StartCoroutine(OpenAuraSubjectAfterLobby(core.Demos, subject));
            return true;
        }

        IEnumerator OpenAuraSubjectAfterLobby(DemoManager demos, string subject)
        {
            openingAuraSubject = true;
            demos.ExitToLobby();
            float deadline = Time.realtimeSinceStartup + 15f;
            while (demos && !demos.AuraReady && Time.realtimeSinceStartup < deadline)
                yield return null;
            openingAuraSubject = false;

            // LobbyFlow owns the lobby lifecycle. Open the gallery after it has
            // restored the lobby so it cannot overlay the departing lesson.
            if (demos && demos.AuraReady && demos.Current == null && Application.isFocused)
                ShowAuraSubjectRoom(subject);
        }

        bool ShowAuraSubjectRoom(string subject)
        {
            if (subject == "math")
            {
                // Use the same Oxyz model and CAST scope as the Learning entry.
                if (!I13Prefab.Get("MR01_Math_OxyzAxes")) return OpenAuraStudyRoom(subject);
                ShowGalleryItem(1);
            }
            else ShowGeographyItem(0);

            var content = gallery ? gallery.GetComponent<I10ClassroomContent>() : null;
            if (!content || content.ScopeId != subject || !content.VisualRoot || !content.VisualRoot.gameObject.activeInHierarchy)
                return OpenAuraStudyRoom(subject);

            Key("Học liệu AURA", 272, -65, 190, () => OpenAuraStudyRoom(subject));
            return true;
        }
    }
}
