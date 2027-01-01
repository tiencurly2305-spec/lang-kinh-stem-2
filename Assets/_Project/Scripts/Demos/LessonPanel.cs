using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CardboardXR.Demos
{
    public class LessonPanel : Demo
    {
        [SerializeField] Shader surfaceShader;
        [SerializeField] Shader outlineShader;
        protected CoreServices Core { get; private set; }
        protected Transform Stage { get; private set; }
        protected RectTransform Panel { get; private set; }
        protected TMP_Text Note { get; private set; }
        protected void SetNote(TMP_Text label) => Note = label;
        protected Material Surface { get; private set; }
        protected Material Ink { get; private set; }

        protected RectTransform Aura { get; private set; }

        private protected void AddAura(System.Func<int> current, AuraCards.Card[] cards, float height)
        {
            GroupButton(Panel, "AURA", 106, height / 2 - 30, 90, () => {
                if (Aura) return;
                Aura = AuraCards.Show(Stage, new Vector3(0, -.36f, -.06f), cards[current()], () => {
                    Aura = null;
                    Panel.gameObject.SetActive(true);
                });
                I13Panel.EnableDrag(Aura, Core);
                Panel.gameObject.SetActive(false);
            });
        }

        protected void Open(CoreServices core, string title, string subject = null, float height = 228)
        {
            Core = core;
            Stage = new GameObject("Mô hình").transform;
            Stage.SetParent(transform, false);
            Recenter();
            Panel = WorldUi.Panel(title, Stage, new Vector2(570, height), 1.75f);
            Panel.localPosition = new Vector3(0, -.43f, 0);
            I13Panel.EnableDrag(Panel, core);
            if (surfaceShader != null)
            {
                var shader = surfaceShader.isSupported ? surfaceShader :
                    Shader.Find("Universal Render Pipeline/Simple Lit") ?? Shader.Find("Standard");
                Surface = new Material(shader);
                if (Surface.HasProperty("_FormLighting")) Surface.SetFloat("_FormLighting", 1f);
            }
            if (outlineShader != null && outlineShader.isSupported) Ink = new Material(outlineShader);
            var top = height / 2f;
            bool hasAura = subject == "physics" || subject == "biology";
            var titleX = hasAura ? -84 : subject == null ? -63 : -48;
            if (subject != null)
                SubjectIcon(Panel, subject, new Vector2(-242, top - 30), 34);
            var heading = M3.Text("Tiêu đề", Panel, title, M3Theme.Type.TitleLarge,
                new Vector2(titleX, top - 30), new Vector2(hasAura ? 270 : 345, 32), alignment: TextAlignmentOptions.Left);
            heading.color = new Color(1f, .78f, .38f);
            heading.fontSize = 25f; heading.enableAutoSizing = true;
            heading.fontSizeMax = 25f; heading.fontSizeMin = 18f;
            GroupButton(Panel, "Cài đặt", 215, top - 30, 112,
                CardboardXR.Stereo.SettingsPanelHub.Open);
            Note = M3.Text("Thông tin", Panel, "", M3Theme.Type.BodyMedium,
                new Vector2(0, top - 77), new Vector2(525, 62));
            Note.enableAutoSizing = true; Note.fontSizeMin = 16f; Note.fontSizeMax = 21f;
        }

        public static void SubjectIcon(RectTransform parent, string subject, Vector2 position, float size)
        {
            var art = Resources.Load<Texture2D>("MonHoc/" + subject);
            if (art == null) return;
            var graphic = M3.Group("Biểu tượng", parent, position, Vector2.one * size).gameObject.AddComponent<RawImage>();
            graphic.texture = art;
            graphic.color = Color.white;
            graphic.raycastTarget = false;
        }

        protected RectTransform Section(string title, float y, float height)
        {
            var border = M3.Surface(title, Panel, new Vector2(0, y), new Vector2(548, height), new Color32(62, 91, 111, 255), 14).rectTransform;
            M3.Surface("Nền nhóm", border, Vector2.zero, new Vector2(544, height - 4), new Color32(22, 43, 59, 255), 12);
            M3.Text("Tên nhóm", border, title, M3Theme.Type.LabelLarge, new Vector2(0, height / 2 - 15),
                new Vector2(516, 22), alignment: TextAlignmentOptions.Left);
            return border;
        }

        protected M3Button GroupButton(RectTransform group, string title, float x, float y, float width, UnityAction action)
        {
            var button = M3.Button(title, group, title, M3Button.Variant.Tonal, new Vector2(x, y), action, width: width, height: 42f);
            button.Label.enableAutoSizing = true; button.Label.fontSizeMin = 16f; button.Label.fontSizeMax = 21f;
            return button;
        }

        protected void Recenter()
        {
            var head = Core.Head;
            var flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude < .001f) flat = Vector3.forward;
            Stage.SetPositionAndRotation(head.position + flat.normalized * 1.75f,
                Quaternion.LookRotation(flat.normalized));
        }

        protected M3Button Button(string title, float x, float y, float width, UnityAction action)
            => M3.Button(title, Panel, title, M3Button.Variant.Tonal, new Vector2(x, y), action, width: width);

        protected Material Colored(Color color)
        {
            var material = new Material(Surface);
            material.SetColor("_BaseColor", color);
            return material;
        }

        protected virtual void OnDestroy()
        {
            if (Surface != null) Destroy(Surface);
            if (Ink != null) Destroy(Ink);
        }
    }
}
