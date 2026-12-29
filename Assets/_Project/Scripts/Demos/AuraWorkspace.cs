using System;
using System.Security.Cryptography;
using System.Text;
using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace CardboardXR.Demos
{
    internal static class AuraWorkspace
    {
        internal const string PrefabKey = "MR01_Aura_OrbAnd8StatesPanel";
        const string Prompt = "Hãy nói hoặc nhập câu hỏi.";
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        internal static RectTransform Open(Transform parent, Vector3 position, UnityAction closed,
            AuraCards.Card? card = null, bool allowOnline = false, Action configureLan = null)
        {
            var root = I13Panel.Mount(PrefabKey, parent, position);
            if (!root) return null;

            void Close()
            {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
                closed();
            }

            if (Bind(root, Close, card, allowOnline, configureLan: configureLan)) return root;
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
            return null;
        }

        internal static bool Bind(RectTransform root, Action close, AuraCards.Card? card = null,
            bool allowOnline = false, Action<AuraPanelState> notify = null,
            Func<string, string, bool> openMedia = null, Func<string, bool> openRoom = null,
            Func<string> externalScope = null, Action configureLan = null, Func<string> resolveStudyRoom = null)
        {
            var orb = root.Find("AURA_3D_CyanOrb");
            var subtitle = root.Find("Subtitle2LineCard");
            var output = subtitle ? subtitle.Find("SubtitleText")?.GetComponent<TMP_Text>() : null;
            if (!orb || !output) return false;
            if (!orb.TryGetComponent<Renderer>(out var renderer)) return false;
            if (root.GetComponent<AuraConsole>()) return true;

            // The reference orb is placed over the panel in the design capture. Keep
            // it inside the usable panel bounds and out of the lesson's hit testing.
            orb.localPosition = new Vector3(0, 131, -18);
            if (orb.TryGetComponent<Collider>(out var collider)) collider.enabled = false;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var palette = new MaterialPropertyBlock();

            foreach (Transform child in root)
            {
                string key = child.name;
                if (key.StartsWith("AuraState_", StringComparison.Ordinal) ||
                    key == "BtnAuraToggleMic" || key == "BtnAuraOfflineCards" ||
                    key == "ExecuteConfirmCard" || key == "WindowDragBar")
                    child.gameObject.SetActive(false);
            }

            var subtitleRect = (RectTransform)subtitle;
            subtitleRect.anchoredPosition = new Vector2(0, 26);
            subtitleRect.sizeDelta = new Vector2(420, 100);
            output.rectTransform.sizeDelta = new Vector2(402, 94);
            output.richText = false;
            output.enableAutoSizing = true;
            output.fontSizeMin = 15;
            output.fontSizeMax = 21;
            output.text = card?.Question ?? Prompt;
            if (card.HasValue) output.name = "Nội dung";

            var indicator = M3.Text("Trạng thái AURA", root, "", M3Theme.Type.BodyMedium,
                new Vector2(0, 88), new Vector2(420, 26));
            var heading = close == null ? null : I13Panel.Label(root, "Header");
            if (heading) heading.text = card == null ? "AURA" : "AURA · " + card.Value.Topic;
            if (close != null)
            {
                string closeLabel = card.HasValue ? "Trở lại bài" : "Đóng";
                float closeWidth = card.HasValue ? 118 : 86;
                M3.Button("Đóng", root, closeLabel, M3Button.Variant.Tonal,
                    new Vector2(card.HasValue ? 152 : 168, 177), close.Invoke, width: closeWidth, height: 38);
            }

            AuraConsole.Attach(root, output, 0, close, card?.TopicContext, allowOnline, showState: state =>
            {
                var (label, color) = state switch
                {
                    AuraPanelState.Listening => ("Đang nghe", new Color32(70, 248, 174, 255)),
                    AuraPanelState.Processing => ("Đang xử lý", new Color32(233, 181, 77, 255)),
                    AuraPanelState.Speaking => ("Đang trả lời", new Color32(131, 213, 255, 255)),
                    AuraPanelState.Offline => ("Ngoại tuyến", new Color32(158, 180, 192, 255)),
                    AuraPanelState.Error => ("Chưa nhận rõ", new Color32(230, 126, 110, 255)),
                    _ => ("Sẵn sàng", new Color32(78, 218, 240, 255))
                };
                indicator.text = label;
                indicator.color = color;
                renderer.GetPropertyBlock(palette);
                palette.SetColor(BaseColor, color);
                palette.SetColor(Emission, (Color)color * .8f);
                renderer.SetPropertyBlock(palette);
                notify?.Invoke(state);
            }, openMedia: openMedia, openRoom: openRoom, externalScope: externalScope, configure: console =>
            {
                BindControls(root, console, output, card, allowOnline, configureLan);
                BindAudio(root, console);
            }, resolveStudyRoom: resolveStudyRoom, lessonCard: card);
            return true;
        }

        static void BindAudio(RectTransform root, AuraConsole console)
        {
            AudioSource source = null;
            console.BindSavedNarration(message =>
            {
                if (string.IsNullOrEmpty(message)) return false;
                using var hash = SHA256.Create();
                string key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(message)))
                    .Replace("-", string.Empty).ToLowerInvariant();
                var clip = Resources.Load<AudioClip>("AURA/Voice/" + key);
                if (!clip) return false;
                if (!source)
                {
                    source = root.gameObject.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                    source.spatialBlend = 0;
                }
                source.clip = clip;
                source.Play();
                return true;
            }, () => source && source.isPlaying, () =>
            {
                if (!source) return;
                source.Stop();
                source.clip = null;
            });
        }

        static M3Button Key(RectTransform host, string text, float x, float y, float width, UnityAction action) =>
            M3.Button(text, host, text, M3Button.Variant.Tonal, new Vector2(x, y), action, width: width, height: 38);

        static void BindControls(RectTransform root, AuraConsole console, TMP_Text output, AuraCards.Card? card,
            bool allowOnline, Action configureLan)
        {
            var row = M3.Group("Nhóm AURA", root, new Vector2(0, -101), new Vector2(430, 44));
            Key(row, "Nói", -163, 0, 90, console.Listen);
            var text = M3.Group("Văn bản AURA", root, new Vector2(0, -151), new Vector2(430, 44));
            var commands = M3.Group("Lệnh AURA", root, new Vector2(0, -151), new Vector2(430, 44));
            var help = M3.Group("Trợ giúp AURA", root, new Vector2(0, -151), new Vector2(430, 44));
            RectTransform active = null;
            void Toggle(RectTransform next)
            {
                if (active) active.gameObject.SetActive(false);
                active = next == active ? null : next;
                if (active) active.gameObject.SetActive(true);
            }
            Key(row, "Văn bản", -55, 0, 100, () => Toggle(text));
            Key(row, "Lệnh", 55, 0, 100, () => Toggle(commands));
            Key(row, "Trợ giúp", 163, 0, 100, () => Toggle(help));

            Key(text, "Nhập câu", -134, 0, 128, console.OpenKeyboard);
            if (card.HasValue)
            {
                var lessonCard = card.Value;
                M3Button flip = null;
                flip = Key(root, "Xem lời giải", 0, -52, 168, () =>
                {
                    AuraConsole.CancelIn(root);
                    bool showAnswer = flip.Text == "Xem lời giải";
                    output.text = showAnswer ? lessonCard.Answer : lessonCard.Question;
                    flip.Text = showAnswer ? "Xem câu hỏi" : "Xem lời giải";
                    if (showAnswer) console.ReadLocalCard(lessonCard.Answer);
                });
            }
            if (allowOnline && card.HasValue)
                Key(text, "Hỏi thêm", 134, 0, 126, console.RequestSupplement);
            else if (configureLan != null)
                Key(text, "AURA qua Wi-Fi", 75, 0, 242, configureLan.Invoke);

            float commandOffset = card.HasValue ? 90 : 150;
            float commandWidth = card.HasValue ? 162 : 120;
            Key(commands, "Ví dụ lệnh", -commandOffset, 0, commandWidth, () => output.text =
                "Mở phòng Hóa học. Lấy mô hình tim. Xoay mô hình. Mở dụng cụ. Bắt đầu trình chiếu.");
            if (!card.HasValue) Key(commands, "Mở bài Trái tim", 0, 0, 168, console.RequestHeartLesson);
            Key(commands, "Dừng", commandOffset, 0, commandWidth, console.CancelFromPanel);
            if (console.HasDeviceMicrophone)
                console.BindMicrophone(Key(help, "Bật mic", -110, 0, 152, console.ToggleMicrophone));
            if (console.HasDeviceMicrophone)
                Key(help, "Nghe rảnh tay", 110, 0, 184, console.ToggleHandsFree);
            else
                Key(help, "Cách dùng", 110, 0, 164, () => output.text =
                    "Có thể nhập câu hoặc xem lời giải khi mất mạng. Kiểm tra đích trước khi xác nhận.");

            foreach (var group in new[] { text, commands, help }) group.gameObject.SetActive(false);
            var approval = M3.Group("Xác nhận AURA", root, new Vector2(0, -151), new Vector2(430, 44));
            var confirm = Key(approval, "Xác nhận", -88, 0, 160, console.Confirm);
            Key(approval, "Hủy lệnh", 88, 0, 160, console.CancelFromPanel);
            bool? previous = null;
            console.BindConfirmation(confirm, pending =>
            {
                if (previous == pending) return;
                previous = pending;
                if (pending && active) Toggle(active);
                approval.gameObject.SetActive(pending);
                row.gameObject.SetActive(!pending);
            });
        }
    }
}
