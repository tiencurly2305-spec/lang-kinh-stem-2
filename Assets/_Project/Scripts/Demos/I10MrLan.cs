using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardboardXR.Demos
{
    public sealed partial class MrHome
    {
        enum LanEntry { None, Cast, Gemini }
        LanEntry lanEntry;
        TouchScreenKeyboard lanKeyboard;
        TMP_Text lanStatus, castQrHint;
        string pairCode, auraSession;
        bool castPage, auraPage, castControlsSending, castControlsPreview;

        // The same page can be opened from Apps while a lesson stays loaded.
        public void OpenClassroom()
        {
            if (!core || !library) return;
            if (core.Settings) core.Settings.Close();
            library.Show(false);
            Cast();
        }

        void ShowClassroom()
        {
            var relay = I10Classroom.Relay;
            if (relay == null)
            {
                Page("Trình chiếu", "Bộ trình chiếu Wi-Fi chưa khả dụng.");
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
            castControlsSending = relay.Sending;
            castControlsPreview = relay.Preview != null;
            lanStatus = MrUi.Text(page, relay.Status, -196, -87, 320, 36, 18, MrUi.Cyan);
            if (lesson != null)
                Key("Về bài học", 245, -140, 206, Clear);

            if (!relay.Preview)
            {
                pairCode = null;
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
                if (pairCode == null)
                    Key("Kết nối · nhập mã laptop", -197, 5, 312, () => OpenLanInput(LanEntry.Cast), true);
                else
                {
                    Key("Xác nhận phát", -197, 27, 312, () =>
                    {
                        var code = pairCode;
                        pairCode = null;
                        if (ValidCastCode(code)) relay.Share(code);
                        Cast();
                    }, true);
                    Key("Đổi mã", -197, -34, 312, () => OpenLanInput(LanEntry.Cast));
                }
                Key("Đóng xem trước", -197, -140, 258, () => { relay.Stop(); Cast(); });
            }
            else
            {
                Key("Dừng trình chiếu", -197, -13, 306, () => { relay.Stop(); Cast(); }, true);
                castQrHint = MrUi.Text(page, CastViewerHint(relay), 180, 16, 330, 92, 21, MrUi.Muted);
            }
            // Preserve the Business01 CAST voice controls, separate from pairing approval.
            var commandStatus = MrUi.Text(page, "AURA · Bắt đầu hoặc dừng trình chiếu", 180, -99, 366, 26, 15);
            commandStatus.richText = false;
            AuraConsole.Attach(page, commandStatus, -138, center: 178, buttonWidth: 99);
        }

        static bool ValidCastCode(string code)
        {
            if (code == null || code.Length != 8) return false;
            foreach (char c in code) if (c < '0' || c > '9') return false;
            return true;
        }

        static string CastViewerHint(II10Classroom relay) =>
            (relay.Status ?? "").StartsWith("Đang phát", System.StringComparison.Ordinal) ?
                "QR chỉ xem trên laptop · học sinh quét tại đó." :
                "Đang ghép / khôi phục. QR chỉ hiện khi laptop sẵn sàng.";

        void GeminiPage()
        {
            Page("AURA qua Wi-Fi", "Chỉ gửi câu hỏi theo thẻ bài học. Lời giải sẵn dùng ngoại tuyến.");
            auraPage = true;
            var address = I10LanTrust.Address(8788);
            var text = AuraBridge.LanEnabled ? "Đã bật cho phiên này" :
                address.Length > 0 ? "Máy chủ " + address : "Thiết bị chưa có cấu hình máy chủ";
            lanStatus = MrUi.Text(page, text, 0, 21, 705, 50, 21, MrUi.Cyan);
            if (address.Length == 0) return;
            Key("Nhập mã phiên AURA", -185, -42, 302, () => OpenLanInput(LanEntry.Gemini));
            Key("Cho phép hỏi AURA", 185, -42, 302, () =>
            {
                var token = auraSession;
                auraSession = null;
                var configured = AuraBridge.ConfigureLan(address, token, true);
                GeminiPage();
                if (!configured) lanStatus.text = "Chưa ghép. Kiểm tra mã phiên AURA.";
            }, true);
            Key("Ngắt kết nối AURA", 0, -115, 320, () =>
            {
                AuraBridge.ClearLan();
                GeminiPage();
            });
        }

        void OpenLanInput(LanEntry kind)
        {
            if (lanKeyboard != null || !TouchScreenKeyboard.isSupported) return;
            lanEntry = kind;
            lanKeyboard = TouchScreenKeyboard.Open("", kind == LanEntry.Cast ? TouchScreenKeyboardType.NumberPad :
                TouchScreenKeyboardType.Default, false, false, true, false, "",
                kind == LanEntry.Cast ? 8 : 128);
        }

        void PollLan()
        {
            if (lanKeyboard != null && lanKeyboard.status != TouchScreenKeyboard.Status.Visible)
            {
                var value = lanKeyboard.status == TouchScreenKeyboard.Status.Done ? lanKeyboard.text.Trim() : null;
                lanKeyboard = null;
                if (lanEntry == LanEntry.Cast && castPage)
                {
                    pairCode = ValidCastCode(value) ? value : null;
                    Cast();
                    if (value != null && pairCode == null && lanStatus)
                        lanStatus.text = "Mã ghép gồm đúng 8 chữ số trên laptop.";
                }
                if (lanEntry == LanEntry.Gemini && auraPage)
                {
                    auraSession = value?.Length >= 32 ? value : null;
                    if (auraSession != null) lanStatus.text = "Đã nhập mã. Xác nhận gửi câu hỏi qua Wi-Fi.";
                }
                lanEntry = LanEntry.None;
            }
            if (castPage && lanStatus && I10Classroom.Relay != null)
            {
                var relay = I10Classroom.Relay;
                if (castControlsSending != relay.Sending || castControlsPreview != (relay.Preview != null)) Cast();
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
            pairCode = auraSession = null;
            AuraBridge.ClearLan();
            if (lanKeyboard != null) lanKeyboard.active = false;
        }
    }
}

