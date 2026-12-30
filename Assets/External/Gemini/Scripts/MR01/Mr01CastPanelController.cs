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
        M3Button primary, stop, mic, auraConsentBtn;
        TMP_Text status, details, codeHint, qrHint;
        GameObject qrCard;
        RawImage preview;
        string displayedMark;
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
            if (transform is RectTransform panelRect && auraConsentBtn == null)
            {
                auraConsentBtn = M3.Button("BtnCastAuraOptIn", panelRect, "AURA Laptop: Tắt", M3Button.Variant.Tonal,
                    new Vector2(0f, -panelRect.rect.height * 0.5f + 26f), ToggleAuraOptIn, null, 216f, 36f);
            }
            if (details) details.richText = false;
            if (status) status.richText = false;
            Refresh();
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
            if (relay == null || !isActiveAndEnabled || !Application.isFocused) return;
            notice = null;
            if (relay.Sending)
            {
                if (relay == observed && relay.Preview == observedTexture)
                    DesktopPairingProtocol.Confirm(displayedMark);
            }
            else if (!relay.Preview) { OpenPreview(); return; }
            else if (!preview || !preview.isActiveAndEnabled || preview.texture != relay.Preview || !relay.Share(""))
                notice = relay.Status;
            Refresh();
        }

        // Old integrations cannot inject consent or a pairing credential.
        public bool TryStagePairingCode(string unused) => false;
        public string StagedPairingCode => null;

        public void ToggleAuraOptIn()
        {
            if (I10Classroom.Relay?.Sending == true) return;
            I10Classroom.AuraOptInRequested = !I10Classroom.AuraOptInRequested;
            if (!I10Classroom.AuraOptInRequested)
                I10Classroom.DesktopAuraStatusText = "AURA Desktop · Tắt";
            Refresh();
        }

        public void Stop()
        {
            displayedMark = notice = null;
            I10Classroom.AuraOptInRequested = false;
            I10Classroom.DesktopAuraStatusText = "";
            I10Classroom.Relay?.Stop();
            Refresh();
        }

        void Update()
        {
            if (initialized && preview) Refresh();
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
                notice = null;
                observed = relay; observedTexture = texture;
                preview.texture = texture;
            }
            bool live = sending && (relay.Status ?? "").StartsWith("Đang phát", StringComparison.Ordinal);
            displayedMark = sending && !DesktopPairingProtocol.Confirmed ? DesktopPairingProtocol.TrustMark : null;
            primary.gameObject.SetActive(!sending || displayedMark != null);
            bool interactable = relay != null;
            if (primary.Interactable != interactable) primary.Interactable = interactable;
            primary.Text = displayedMark != null ? "Dấu trùng · Tin cậy" : hasPreview ? "Tìm laptop" : "Xem trước";
            stop.gameObject.SetActive(hasPreview || sending);
            stop.Text = sending ? "Dừng trình chiếu" : "Đóng xem trước";
            // QR card only when preview or connected; it never invents a QR.
            qrCard.SetActive(hasPreview || live);
            preview.gameObject.SetActive(hasPreview && !sending);
            if (hasPreview && !sending && preview.isActiveAndEnabled) relay.ExcludePreview(preview);
            if (auraConsentBtn)
            {
                auraConsentBtn.gameObject.SetActive(hasPreview && !sending);
                auraConsentBtn.Text = I10Classroom.AuraOptInRequested ? "AURA Laptop: Cho phép" : "AURA Laptop: Tắt";
            }
            if (qrHint) qrHint.text = live ? "QR xem trên laptop (tối đa 3 máy)" : sending ? "Đang chờ xác nhận laptop…" : "Xem trước mono";
            if (codeHint) codeHint.text = displayedMark ?? (live ? "Chỉ xem" : "Wi-Fi riêng");
            string auraLine = string.IsNullOrEmpty(I10Classroom.DesktopAuraStatusText) ? "" : ("\n" + I10Classroom.DesktopAuraStatusText);
            if (details) details.text = displayedMark != null ? "So với dấu trên laptop. Khác dấu thì dừng." : (sending ?
                "Mono bài học · không camera/mic/lưu video.\n" +
                (live ? "Quét QR ở laptop để xem (tối đa 3 điện thoại)." : "Chờ laptop chấp nhận hoặc khôi phục kết nối.") :
                "Cùng Wi-Fi với laptop. Xem nội dung rồi chọn Tìm laptop.") + auraLine;
            status.text = I10Classroom.Blocker ?? notice ?? (relay?.Status ?? "CAST chưa khả dụng.");
        }

        void OnDisable()
        {
            displayedMark = null;
            var relay = I10Classroom.Relay;
            if (initialized && relay != null && !relay.Sending && observedTexture && relay.Preview == observedTexture) relay.Stop();
            observed = null; observedTexture = null;
        }
    }
}
