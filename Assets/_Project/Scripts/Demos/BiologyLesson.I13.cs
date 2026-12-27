using System;
using System.Collections.Generic;
using System.Linq;
using CardboardXR.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CardboardXR.Demos
{
    public sealed partial class BiologyLesson
    {
        [Serializable] sealed class PartData { public string partKey, recommendedLabelVi; }
        [Serializable] sealed class PartCatalog { public PartData[] parts; }
        [Serializable] sealed class DraftCard { public string partKey, question, answer; }
        [Serializable] sealed class DraftDeck { public DraftCard[] whatIsThisCards; }

        readonly Dictionary<string, string> heartNames = new(StringComparer.Ordinal);
        readonly Dictionary<string, DraftCard> draftCards = new(StringComparer.Ordinal);
        RectTransform[] standardPanels, heartPanels;
        readonly TMP_Text[] partRows = new TMP_Text[6];
        Button nextParts, previousParts;
        RectTransform heartDetails;
        int tocPage;
        bool mobileGeometry;

        void InitHeartPanel(CoreServices core)
        {
            var partData = I13Prefab.Data("topic5-heart-parts");
            if (partData)
                foreach (var entry in JsonUtility.FromJson<PartCatalog>(partData.text).parts)
                    if (!string.IsNullOrEmpty(entry.partKey) && !string.IsNullOrEmpty(entry.recommendedLabelVi))
                        heartNames.TryAdd(entry.partKey, entry.recommendedLabelVi);
            var cardData = I13Prefab.Data("aura-cards-heart-draft");
            if (cardData)
                foreach (var card in JsonUtility.FromJson<DraftDeck>(cardData.text).whatIsThisCards)
                    if (!string.IsNullOrEmpty(card.partKey) && !string.IsNullOrEmpty(card.answer))
                        draftCards.TryAdd(card.partKey, card);

            // V25.1: Keep Heart 3D stage 100% unobstructed by flanking panels outward with gentle inward yaw.
            // Progressive disclosure: TOC starts collapsed until the user toggles "Mục lục" on the dock.
            var toc = I13Panel.Mount("MR01_Heart_TocPanel", Stage, new Vector3(-.84f, .06f, .06f));
            var details = I13Panel.Mount("MR01_Heart_LeftVentriclePanel", Stage, new Vector3(.84f, .06f, .06f));
            var dock = I13Panel.Mount("MR01_HandActionAndDock", Stage, new Vector3(0, -.58f, -.04f));
            if (!toc || !details || !dock)
            {
                foreach (var panel in new[] { toc, details, dock }) if (panel) Destroy(panel.gameObject);
                return;
            }
            toc.localRotation = Quaternion.Euler(0f, 16f, 0f);
            details.localRotation = Quaternion.Euler(0f, -16f, 0f);
            heartPanels = new[] { toc, details, dock };
            heartDetails = details;
            for (int i = 0; i < partRows.Length; i++)
            {
                int row = i;
                var cell = I13Panel.Label(toc, "Part_" + row);
                if (!cell) continue;
                partRows[i] = cell;
                cell.raycastTarget = true;
                var button = cell.GetComponent<Button>() ?? cell.gameObject.AddComponent<Button>();
                button.targetGraphic = cell;
                button.onClick.AddListener(() => {
                    int position = tocPage * partRows.Length + row;
                    if (position < parts.Count && parts[position].Transform.gameObject.activeInHierarchy)
                        Select(parts[position]);
                });
            }
            previousParts = MrUi.Button(toc, "Trước", -76, -182, 86, () => { tocPage--; UpdateHeartPanels(); }, height:35).Button;
            nextParts = MrUi.Button(toc, "Tiếp", 76, -182, 86, () => { tocPage++; UpdateHeartPanels(); }, height:35).Button;
            MrUi.DragHandle(toc, core, -213);
            MrUi.DragHandle(details, core, -213);
            I13Panel.EnableDrag(dock, core);

            I13Panel.Bind(details, "BtnSplit", Separate);
            I13Panel.Bind(details, "BtnHide", ToggleSelectedVisibility);
            I13Panel.Bind(details, "BtnVessels", () => { ToggleVessels(); UpdateHeartPanels(); });
            I13Panel.Bind(details, "BtnAskAura", () => OpenAura(heartPanels));
            I13Panel.Bind(dock, "Dock_0", core.Demos.ExitToLobby);
            I13Panel.Set(dock, "Dock_1/Label", "Mục lục");
            I13Panel.Bind(dock, "Dock_1", () => toc.gameObject.SetActive(!toc.gameObject.activeSelf));
            I13Panel.Bind(dock, "Dock_2", () => OpenAura(heartPanels));
            I13Panel.Bind(dock, "Dock_3", () => FindAnyObjectByType<MrHome>()?.OpenClassroom());
            I13Panel.Bind(dock, "Dock_4", () => core.Settings.Open());
            I13Panel.Bind(dock, "Act_0", () => { if (model) model.Rotate(Vector3.up, 45, Space.Self); });
            I13Panel.Bind(dock, "Act_1", Separate);
            I13Panel.Bind(dock, "Act_2", Recenter);
            I13Panel.Bind(dock, "Act_3", () => { Recenter(); Show(HeartOrgan); });

            var modes = toc.Find("LessonModes");
            var modeButtons = modes ? modes.GetComponentsInChildren<Button>(true) : Array.Empty<Button>();
            var actions = new UnityAction[] {
                () => { if (separated) Separate(); },
                () => OpenAura(heartPanels),
                () => { if (!separated) Separate(); },
                () => OpenAura(heartPanels)
            };
            for (int i = 0; i < Math.Min(actions.Length, modeButtons.Length); i++)
                modeButtons[i].onClick.AddListener(actions[i]);
            foreach (var state in new[] { "State_Hover", "State_Select", "State_Grab", "State_Lost", "State_Disabled" })
                if (dock.Find(state) is Transform indicator && indicator) indicator.gameObject.SetActive(false);
        }

        void ShowOrganPanels()
        {
            bool prefab = organ == HeartOrgan && heartPanels != null;
            foreach (var p in standardPanels) if (p) p.gameObject.SetActive(!prefab);
            if (heartPanels != null)
            {
                // Progressive disclosure: when entering Heart, keep TOC (index 0) collapsed by default so
                // the Heart model has clear visual space; Details (1) and Dock (2) stay visible.
                if (heartPanels.Length > 0 && heartPanels[0]) heartPanels[0].gameObject.SetActive(false);
                for (int i = 1; i < heartPanels.Length; i++)
                    if (heartPanels[i]) heartPanels[i].gameObject.SetActive(prefab);
            }
        }

        void ShowAuraCard(AuraCards.Card card, bool online, RectTransform[] windows)
        {
            var visible = windows.Where(w => w && w.gameObject.activeSelf).ToArray();
            mrAura = AuraCards.Show(Stage, new Vector3(0, -.24f, -.09f), card, () => {
                mrAura = null;
                foreach (var w in visible) if (w) w.gameObject.SetActive(true);
            }, allowOnline: online);
            I13Panel.EnableDrag(mrAura, Core);
            foreach (var w in visible) w.gameObject.SetActive(false);
        }

        void UpdateHeartPanels()
        {
            if (!heartDetails || organ != HeartOrgan) return;
            var title = selected == null ? "Chọn một cấu trúc" : selected.Label;
            I13Panel.Set(heartDetails, "PartName", title);
            I13Panel.Set(heartDetails, "MeshKey", selected == null ? $"{parts.Count} cấu trúc · Tim" : "VH_M_" + selected.Key);
            I13Panel.Set(heartDetails, "Facts", selected == null ? Summaries[HeartOrgan] :
                "Mở AURA để xem lời giải theo phần đang chọn.");
            I13Panel.Set(heartDetails, "BtnSplit/Label", separated ? "Lắp lại" : "Tách lớp");
            I13Panel.Set(heartDetails, "BtnVessels/Label", vesselLayer && vesselLayer.activeSelf ? "Ẩn mạch" : "Hiện mạch");
            I13Panel.Set(heartDetails, "BtnHide/Label", selected == null && hidden.Count > 0 ? "Hiện phần đã ẩn" : "Ẩn phần đang chọn");
            int maxPage = Mathf.Max(0, (parts.Count - 1) / partRows.Length);
            tocPage = Mathf.Clamp(tocPage, 0, maxPage);
            previousParts.interactable = tocPage > 0;
            nextParts.interactable = tocPage < maxPage;
            for (int i = 0; i < partRows.Length; i++)
            {
                if (!partRows[i]) continue;
                int position = i + tocPage * partRows.Length;
                var part = position < parts.Count ? parts[position] : null;
                partRows[i].text = part == null ? "" : (part == selected ? "› " : "") + part.Label;
                partRows[i].color = part == selected ? MrUi.Cyan : MrUi.White;
                partRows[i].GetComponent<Button>().interactable = part != null && part.Transform.gameObject.activeInHierarchy;
            }
        }

        bool TryMobileOrgan(int index, Transform parent)
        {
            string asset = index switch { 0 => "HumanBody_MR01", 1 => "Heart_Anatomy_MR01", 2 => "Lung_MR01", _ => null };
            if (asset == null) return false;
            var prefab = I13Prefab.Get(asset);
            if (!prefab) return false;
            var imported = Instantiate(prefab, parent, false);
            var root = imported.transform;
            if (index < 2)
            {
                var low = root.Find("LOD1");
                var high = root.Find("LOD0");
                if (!low || !high) { imported.SetActive(false); Destroy(imported); return false; }
                if (imported.TryGetComponent<LODGroup>(out var lod)) lod.enabled = false;
                high.gameObject.SetActive(false);
                Destroy(high.gameObject);
                low.gameObject.SetActive(true);
                var main = index == 0 ? low : low.Find("HeartCore_Mobile_LOD1");
                var vessels = index == 0 ? null : low.Find("HeartVessels_LOD1");
                if (!main) { imported.SetActive(false); Destroy(imported); return false; }
                focus = main.gameObject;
                vesselLayer = vessels ? vessels.gameObject : null;
            }
            else
            {
                var segments = root.Find("LungSegments");
                var vessels = root.Find("LungVessels");
                if (!segments) { imported.SetActive(false); Destroy(imported); return false; }
                focus = segments.gameObject;
                vesselLayer = vessels ? vessels.gameObject : null;
            }
            foreach (var collider in imported.GetComponents<Collider>()) collider.enabled = false;
            foreach (var renderer in imported.GetComponentsInChildren<MeshRenderer>())
            {
                if (index == HeartOrgan) renderer.gameObject.layer = ClassroomGeometryLayer;
                SetColor(renderer, index == 0 ? new Color32(255,224,189,255) : ColorFor(renderer.name, index));
            }
            return true;
        }

        void RestoreBodyLayers()
        {
            if (organ != 0 || !mobileGeometry) return;
            bool layersWereOpen = separated;
            Show(0, preferMobile: false);
            if (layersWereOpen) Separate();
        }
    }

    public static class I13Panel
    {
        public static RectTransform Mount(string key, Transform parent, Vector3 at)
        {
            var prefab = I13Prefab.Get(key);
            if (!prefab) return null;
            var panel = UnityEngine.Object.Instantiate(prefab, parent, false);
            if (!(panel.transform is RectTransform rect)) { UnityEngine.Object.Destroy(panel); return null; }
            rect.localPosition = at;
            if (!panel.GetComponent<GazeCanvas>()) panel.AddComponent<GazeCanvas>();
            return rect;
        }

        public static void EnableDrag(RectTransform panel, CoreServices core)
        {
            if (panel && core) MrUi.DragHandle(panel, core, panel.rect.yMax + 12f);
        }

        public static TMP_Text Label(Transform root, string name)
        {
            var node = root ? root.Find(name) : null;
            return node ? node.GetComponent<TMP_Text>() : null;
        }

        public static void Set(Transform root, string name, string value)
        {
            var label = Label(root, name);
            if (label) label.text = value;
        }

        public static Button BindText(Transform root, string name, UnityAction action)
        {
            var label = Label(root, name);
            if (!label) return null;
            label.raycastTarget = true;
            var button = label.GetComponent<Button>() ?? label.gameObject.AddComponent<Button>();
            button.targetGraphic = label;
            button.onClick.AddListener(action);
            return button;
        }

        public static Button Action(Transform root, string text, float x, float y, float w, UnityAction action)
            => MrUi.Button((RectTransform)root, text, x, y, w, action, height:38).Button;

        public static Button Bind(Transform root, string name, UnityAction action)
        {
            var node = root ? root.Find(name) : null;
            var button = node ? node.GetComponent<Button>() : null;
            if (button) button.onClick.AddListener(action);
            return button;
        }
    }
}
