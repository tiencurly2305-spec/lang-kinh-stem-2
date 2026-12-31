using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardboardXR.Demos
{
    public sealed partial class MrHome
    {
        string castMark;
        TMP_Text lanStatus, castQrHint;
        bool castPage, auraPage, castControlsSending, castControlsPreview;

        // The same page can be opened from Apps while a lesson stays loaded.
        public void OpenClassroom()
        {
            if (!core || !library) return;
            CloseSettingsForNavigation();
            Cast();
        }

        void ShowClassroom()
        {
            var relay = I10Classroom.Relay;
            if (relay == null)
            {
                Page("Trình chiếu", "Không thể khởi động CAST.", core.Demos.Current == null);
                MrUi.Text(page, I10Classroom.Blocker ?? "Chưa có bộ trình chiếu.",
                    0, -25, 680, 96, 22, MrUi.Muted);
                Key("Trở lại", 0, -130, 240, NavigateBack);
                return;
            }

            var lesson = core.Demos.Current;
            // Page/Clear normally destroys the gallery. Retain an opted-in public
            // model only while the CAST dialog is open; leaving CAST clears it as usual.
            var retained = gallery && gallery.GetComponent<I10ClassroomContent>() ? gallery : null;
            if (retained) gallery = null;
            try { Page("Trình chiếu", "Chỉ nội dung học tập đã xem trước · không camera hoặc mic.", lesson == null); }
            finally { if (retained) gallery = retained; }
            castPage = true;
            castQrHint = null;
            castMark = DesktopPairingProtocol.Confirmed ? null : DesktopPairingProtocol.TrustMark;
            castControlsSending = relay.Sending;
            castControlsPreview = relay.Preview != null;
            lanStatus = MrUi.Text(page, relay.Status, -196, -87, 320, 36, 18, MrUi.Cyan);
            if (lesson != null)
                Key("Về bài học", 245, -140, 206, NavigateBack);

            if (!relay.Preview)
            {
                Key("Chọn laptop · xem trước", 0, 5, 390, () => { relay.StartPreview(); Cast(); }, true);
                return;
            }

            if (!relay.Sending)
            {
                var panel = M3.Group("Xem trước mono", page, new Vector2(175, -15), new Vector2(240, 135));
                var preview = panel.gameObject.AddComponent<RawImage>();
                preview.texture = relay.Preview;
                preview.raycastTarget = false;
                relay.ExcludePreview(preview);
                Key("Tìm laptop", -197, 21, 312, () => { relay.Share(""); Cast(); }, true);
                Key(I10Classroom.AuraOptInRequested ? "AURA · Bật" : "AURA · Tắt", -197, -34, 312,
                    () => { I10Classroom.AuraOptInRequested = !I10Classroom.AuraOptInRequested; Cast(); });
                Key("Đóng xem trước", -197, -140, 258, () => { relay.Stop(); Cast(); });
            }
            else
            {
                var shown = castMark;
                if (shown != null)
                    Key("Dấu trùng · Tin cậy", -197, 46, 306, () => DesktopPairingProtocol.Confirm(shown));
                Key("Dừng trình chiếu", -197, -13, 306, () => { relay.Stop(); Cast(); }, true);
                castQrHint = MrUi.Text(page, CastViewerHint(relay), 180, 16, 330, 92, 21, MrUi.Muted);
            }
            // Preserve the Business01 CAST voice controls, separate from pairing approval.
            var commandStatus = MrUi.Text(page, "AURA · Bắt đầu hoặc dừng trình chiếu", 180, -99, 366, 26, 15);
            commandStatus.richText = false;
            AuraConsole.Attach(page, commandStatus, -138, center: 178, buttonWidth: 99);
        }

        static string CastViewerHint(II10Classroom relay) =>
            (relay.Status ?? "").StartsWith("Đang phát", System.StringComparison.Ordinal) ?
                "QR chỉ xem trên laptop · học sinh quét tại đó." :
                "Đang ghép / khôi phục. QR chỉ hiện khi laptop sẵn sàng.";

        void GeminiPage()
        {
            VisitNavigation("aura-lan", GeminiPage);
            Page("AURA qua Wi-Fi", "Chỉ gửi câu hỏi theo thẻ bài học. Lời giải sẵn dùng ngoại tuyến.");
            auraPage = true;
            lanStatus = MrUi.Text(page, AuraBridge.LanEnabled ? "Đã bật cho phiên này" :
                "Bật AURA tại Xem trước rồi ghép laptop.", 0, 21, 705, 50, 21, MrUi.Cyan);
            Key("Mở Trình chiếu", 0, -42, 320, OpenClassroom, true);
            Key("Ngắt kết nối AURA", 0, -115, 320, () =>
            {
                I10Classroom.AuraOptInRequested = false;
                AuraBridge.ClearLan();
                GeminiPage();
            });
        }

        void PollLan()
        {
            if (castPage && lanStatus && I10Classroom.Relay == null) { Cast(); return; }
            if (castPage && lanStatus && I10Classroom.Relay != null)
            {
                var relay = I10Classroom.Relay;
                if (castMark != (DesktopPairingProtocol.Confirmed ? null : DesktopPairingProtocol.TrustMark) || castControlsSending != relay.Sending || castControlsPreview != (relay.Preview != null)) Cast();
                else
                {
                    if (lanStatus.text != relay.Status) lanStatus.text = relay.Status;
                    if (castQrHint && relay.Sending) castQrHint.text = CastViewerHint(relay);
                }
            }
        }

        void OnApplicationPause(bool pause)
        {
            if (!pause) return;
            I10Classroom.AuraOptInRequested = false;
            AuraBridge.ClearLan();
            castMark = null;
        }
    }
}

