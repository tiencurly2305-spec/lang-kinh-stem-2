using System;
using CardboardXR.Demos;
using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardboardXR.Gemini.MR01
{
    // Only the real CAST panel owns the pairing confirmation. No static QR,
    // fake code, camera, microphone or recording. Relay remains API 0.2.
    public sealed class Mr01CastPanelController : MonoBehaviour
    {
        M3Button primary, stop, mic;
        TMP_Text status, details, codeHint, qrHint;
        GameObject qrCard;
        RawImage preview;
        TouchScreenKeyboard keyboard;
        string pendingCode;
        II10Classroom observed;
        Texture observedTexture;
        string notice;
        bool initialized;

        T Named<T>(string name) where T : Component
        {
            foreach (var item in GetComponentsInChildren<T>(true))
                if (item.name == name) return item;
            return null;
        }

        public bool Initialize()
        {
            if (initialized) return primary && preview;
            initialized = true;
            primary = Named<M3Button>("BtnCastStart") ?? Named<M3Button>("BtnStartPreview");
            stop = Named<M3Button>("BtnCastStop") ?? Named<M3Button>("BtnStopCast");
            mic = Named<M3Button>("BtnCastToggleMic");
            status = Named<TMP_Text>("DiscText");
            details = Named<TMP_Text>("CastDetails");
            codeHint = Named<TMP_Text>("ShortCode");
            qrHint = Named<TMP_Text>("QrSlotHint");
            var card = Named<RectTransform>("QrCard");
            qrCard = card ? card.gameObject : null;
            var slot = Named<RectTransform>("QrTextureSlot");
            if (!primary || !primary.Button || !stop || !stop.Button || !slot || !qrCard || !status)
            {
                if (primary && primary.Button) primary.Interactable = false;
                if (stop && stop.Button) stop.Interactable = false;
                if (mic) mic.gameObject.SetActive(false);
                if (status) status.text = "Panel CAST thiếu kết nối runtime.";
                return false;
            }

            foreach (var graphic in slot.GetComponents<Graphic>()) graphic.enabled = false;
            var child = new GameObject("CAST approved preview", typeof(RectTransform), typeof(RawImage));
            child.transform.SetParent(slot, false);
            preview = child.GetComponent<RawImage>();
            preview.raycastTarget = false;
            var rt = preview.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var fitter = child.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 16f / 9f;
            primary.Button.onClick.RemoveAllListeners();
            primary.Button.onClick.AddListener(Primary);
            stop.Button.onClick.RemoveAllListeners();
            stop.Button.onClick.AddListener(Stop);
            if (mic) mic.gameObject.SetActive(false);
            if (details) details.richText = false;
            if (status) status.richText = false;
            Refresh();
            return true;
        }

        internal static bool ValidCode(string code)
        {
            if (code == null || code.Length != 8) return false;
            foreach (char c in code) if (c < '0' || c > '9') return false;
            return true;
        }

        public void OpenPreview()
        {
            if (!Initialize() || !isActiveAndEnabled) return;
            var relay = I10Classroom.Relay;
            if (relay == null) return;
            if (!relay.Preview && !relay.Sending) relay.StartPreview();
            Refresh();
        }

        void Primary()
        {
            var relay = I10Classroom.Relay;
            if (relay == null || relay.Sending || !isActiveAndEnabled || !Application.isFocused) return;
            notice = null;
            if (!relay.Preview) { OpenPreview(); return; }
            if (!ValidCode(pendingCode))
            {
                if (keyboard == null && TouchScreenKeyboard.isSupported)
                    keyboard = TouchScreenKeyboard.Open("", TouchScreenKeyboardType.NumberPad, false, false, true, false, "", 8);
                else if (keyboard == null) notice = "Nhập mã ghép cần bàn phím thiết bị.";
                Refresh();
                return;
            }
            // Actual user click on this visible preview is the only Share caller.
            string code = pendingCode;
            pendingCode = null;
            if (!preview || !preview.isActiveAndEnabled || preview.texture != relay.Preview || !relay.Share(code))
                notice = "Chưa thể ghép. Kiểm tra mã, Wi-Fi và khung xem trước.";
            Refresh();
        }

        public void Stop()
        {
            pendingCode = null; notice = null;
            if (keyboard != null) { keyboard.active = false; keyboard = null; }
            I10Classroom.Relay?.Stop();
            Refresh();
        }

        void Update()
        {
            if (!initialized || !preview) return;
            if (keyboard != null && keyboard.status != TouchScreenKeyboard.Status.Visible)
            {
                var code = keyboard.status == TouchScreenKeyboard.Status.Done ? keyboard.text.Trim() : null;
                keyboard = null;
                pendingCode = ValidCode(code) ? code : null;
                if (code != null && pendingCode == null) notice = "Mã gồm đúng 8 chữ số trên laptop.";
            }
            Refresh();
        }

        void Refresh()
        {
            if (!primary || !primary.Button || !stop || !stop.Button || !preview || !qrCard || !status) return;
            var relay = I10Classroom.Relay;
            var texture = relay?.Preview;
            bool sending = relay != null && relay.Sending;
            bool hasPreview = texture != null;
            if (!ReferenceEquals(observed, relay) || observedTexture != texture)
            {
                pendingCode = null;
                observed = relay; observedTexture = texture;
                preview.texture = texture;
            }
            bool live = sending && (relay.Status ?? "").StartsWith("Đang phát", StringComparison.Ordinal);
            primary.gameObject.SetActive(!sending);
            bool interactable = relay != null && keyboard == null;
            if (primary.Interactable != interactable) primary.Interactable = interactable;
            primary.Text = !hasPreview ? "Chọn laptop · xem trước" :
                ValidCode(pendingCode) ? "Xác nhận phát" : "Kết nối · nhập mã";
            stop.gameObject.SetActive(hasPreview || sending);
            stop.Text = sending ? "Dừng trình chiếu" : "Đóng xem trước";
            // QR card only when preview or connected; it never invents a QR.
            qrCard.SetActive(hasPreview || live);
            preview.gameObject.SetActive(hasPreview && !sending);
            if (hasPreview && !sending && preview.isActiveAndEnabled) relay.ExcludePreview(preview);
            if (qrHint) qrHint.text = live ? "QR chỉ xem trên laptop" : sending ? "Đang kết nối lại…" : "Xem trước mono";
            if (codeHint) codeHint.text = !hasPreview ? "" : sending ? "Khách chỉ có quyền xem" :
                ValidCode(pendingCode) ? "Đã nhập mã · xác nhận phát" : "Nhập mã hiển thị trên laptop";
            if (details) details.text = sending ?
                "Mono bài học · không camera/mic/lưu video.\n" +
                (live ? "Quét QR ở laptop để tham gia." : "Đang ghép hoặc khôi phục kết nối.") :
                "Cùng Wi-Fi với laptop. Xem trước nội dung rồi xác nhận mã.";
            status.text = notice ?? (relay?.Status ?? "CAST chưa khả dụng.");
        }

        void OnDisable()
        {
            if (keyboard != null) { keyboard.active = false; keyboard = null; }
            pendingCode = null;
            var relay = I10Classroom.Relay;
            if (initialized && relay != null && !relay.Sending && observedTexture && relay.Preview == observedTexture) relay.Stop();
            observed = null; observedTexture = null;
        }
    }
}
