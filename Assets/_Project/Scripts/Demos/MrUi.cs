using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace CardboardXR.Demos
{
    internal static class MrUi
    {
        public static readonly Color Glass = new Color32(20, 37, 45, 222);
        public static readonly Color Cyan = new Color32(101, 230, 234, 255);
        public static readonly Color White = new Color32(245, 251, 252, 255);
        public static readonly Color Muted = new Color32(195, 218, 224, 255);

        public static RectTransform Window(string name, Transform parent, float w, float h, float distance)
            => WorldUi.Panel(name, parent, new Vector2(w, h), distance, Glass, 20);

        public static TMP_Text Text(RectTransform p, string value, float x, float y, float width, float height,
            float font = 24, Color? color = null, bool left = false)
        {
            var label = M3.Text(value, p, value, M3Theme.Type.BodyLarge, new Vector2(x, y), new Vector2(width, height),
                color ?? White, left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center);
            label.raycastTarget=false;
            // Keep the existing minimum for dense educational paragraphs, but
            // enlarge ordinary labels wherever their box allows. Never alter optics.
            float readableMax = Mathf.Max(18f, font * 1.10f);
            label.fontSize = readableMax;
            label.enableAutoSizing=true;label.fontSizeMax=readableMax;label.fontSizeMin=Mathf.Min(16f,font);
            return label;
        }

        public static M3Button Button(RectTransform p, string value, float x, float y, float width, UnityAction choose,
            bool primary = false, string icon = null, float height = 52)
        {
            var button = M3.Button(value, p, value, primary ? M3Button.Variant.Filled : M3Button.Variant.Tonal,
                new Vector2(x, y), choose, icon: icon, width: width, height: height);
            button.Label.raycastTarget=false;
            button.Label.fontSize = 23;
            button.Label.enableAutoSizing=true;button.Label.fontSizeMin=16;button.Label.fontSizeMax=23;
            return button;
        }

        public static void Tile(RectTransform p, string title, string icon, float x, float y, float width,
            UnityAction choose, bool accent = false)
        {
            var button = Button(p, title, x, y, width, choose, height: 100);
            var root = (RectTransform)button.transform;
            var image = button.Button.targetGraphic as UnityEngine.UI.Image;
            if (image) M3Shapes.Apply(image, 16);
            button.Label.rectTransform.anchoredPosition = new Vector2(0, -25);
            button.Label.rectTransform.sizeDelta = new Vector2(width - 8, 39);
            M3.Icon("Biểu tượng", root, icon, 40, new Vector2(0, 15), accent ? Cyan : White);
        }

        public static void Accent(RectTransform p, float width, float y)
            => M3.Surface("Cyan", p, new Vector2(0, y), new Vector2(width, 2), Cyan, 1);

        public static void DragHandle(RectTransform p, CoreServices core, float y)
        {
            const string handleName = "Thanh kéo cửa sổ";
            if (p.Find(handleName)) return;
            var handle = M3.Surface(handleName, p, new Vector2(0, y), new Vector2(110, 17),
                new Color32(142, 201, 205, 255), 8, true);
            handle.gameObject.AddComponent<MrWindowDrag>().Bind(p, core);
        }
    }

    internal sealed class MrWindowDrag : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        RectTransform window;
        CoreServices core;
        UnityEngine.Plane plane;
        Vector3 offset;
        bool held;
        Vector3 authoredPosition;
        Quaternion authoredRotation;
        internal I10HandTarget HandTarget { get; private set; }
        internal Vector3 AuthoredScale { get; private set; }

        public void Bind(RectTransform target, CoreServices services)
        {
            if (window != target)
            {
                authoredPosition = target.localPosition;
                authoredRotation = target.localRotation;
                AuthoredScale = target.localScale;
            }
            window = target;
            core = services;
            HandTarget = window.GetComponent<I10HandTarget>() ?? window.gameObject.AddComponent<I10HandTarget>();
            HandTarget.WindowHandle = this;
        }
        internal void RestoreAuthoredPose()
        {
            held = false;
            window.SetLocalPositionAndRotation(authoredPosition, authoredRotation);
            window.localScale = AuthoredScale;
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (Pointer.current == null || !Pointer.current.press.isPressed || !core) return;
            plane = new UnityEngine.Plane(window.forward, window.position);
            if (!Hit(out var point)) return;
            offset = window.position - point;
            held = true;
        }
        public void OnPointerUp(PointerEventData _) => held = false;
        void LateUpdate()
        {
            if (!held || Pointer.current == null) return;
            if (!Pointer.current.press.isPressed) { held = false; return; }
            if (Hit(out var point)) window.position = Vector3.MoveTowards(window.position, point + offset, 4f * Time.deltaTime);
        }
        bool Hit(out Vector3 point)
        {
            point = default;
            var ray = core.Rig.RayFromScreen(Pointer.current.position.ReadValue());
            if (!ray.HasValue || !plane.Raycast(ray.Value, out var depth)) return false;
            point = ray.Value.GetPoint(Mathf.Clamp(depth, .6f, 4f));
            return true;
        }
    }
}
