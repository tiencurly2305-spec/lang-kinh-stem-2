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
    public enum BioDissectionTool
    {
        None = 0,
        Scalpel = 1,   // Dao mổ mô phỏng
        Scissors = 2,  // Kéo phẫu thuật
        Forceps = 3    // Nhíp / Kẹp
    }

    public sealed partial class BiologyLesson
    {
        public const float SocketSnapRadiusMeters = 0.065f;
        public const float SocketSnapMaxAngleDeg = 42f;
        public const float PhysicalToolContactRadiusMeters = 0.012f;
        public static readonly Vector2 DissectionTrayRequiredFootprintMeters = new Vector2(0.72f, 0.46f);
        public static readonly Vector3 DissectionTrayFallbackLocalPosition = new Vector3(0f, -0.32f, 0.08f);

        public string DissectionAnchorStatus { get; private set; } = "6DoF · Đang quét mặt phẳng đặt khay giải phẫu";
        public bool DissectionAnchoredToPlane { get; private set; }
        bool bioAnchorAttemptInFlight;
        float nextBioAnchorPoll;

        [Serializable] sealed class PartData { public string partKey, recommendedLabelVi, roleVi; }
        [Serializable] sealed class PartCatalog { public PartData[] parts; }
        [Serializable] sealed class DraftCard { public string partKey, question, answer; }
        [Serializable] sealed class DraftDeck { public DraftCard[] whatIsThisCards; }

        readonly Dictionary<string, string> heartNames = new(StringComparer.Ordinal);
        readonly Dictionary<string, string> heartRoles = new(StringComparer.Ordinal);
        readonly Dictionary<string, DraftCard> draftCards = new(StringComparer.Ordinal);
        readonly HashSet<Part> detachedParts = new();
        readonly Dictionary<Part, GameObject> socketMarkers = new();
        readonly GameObject[] dissectionTools = new GameObject[3];
        RectTransform[] standardPanels, heartPanels;
        RectTransform bioToolsPanel;
        Transform dissectionBenchRoot;
        readonly TMP_Text[] partRows = new TMP_Text[6];
        Button nextParts, previousParts;
        RectTransform heartDetails;
        BioDissectionTool activeTool = BioDissectionTool.None;
        int tocPage;
        bool mobileGeometry;
        Vector3 fallbackModelPosition, fallbackModelScale = Vector3.one;
        Quaternion fallbackModelRotation = Quaternion.identity;

        /// <summary>
        /// V25.3 World-Space Scale/Rotation-Invariant Socket Snap Evaluator:
        /// Evaluates anatomical socket snap in WORLD SPACE using the live socket Transform
        /// (which rotates & scales identically with the organ model!) so rotating the organ 90°/180°
        /// or scaling the organ 0.5x..2.0x NEVER introduces local-coordinate snap offset!
        /// </summary>
        public static bool TryEvaluateWorldSocketSnap(
            Vector3 partWorldPos,
            Quaternion partWorldRot,
            Vector3 socketWorldPos,
            Quaternion socketWorldRot,
            float worldSnapRadiusMeters,
            out Pose snappedWorldPose,
            float maxAngleDeg = SocketSnapMaxAngleDeg)
        {
            float radius = Mathf.Max(0.008f, worldSnapRadiusMeters);
            if (Vector3.Distance(partWorldPos, socketWorldPos) <= radius &&
                Quaternion.Angle(partWorldRot, socketWorldRot) <= maxAngleDeg)
            {
                snappedWorldPose = new Pose(socketWorldPos, socketWorldRot);
                return true;
            }
            snappedWorldPose = new Pose(partWorldPos, partWorldRot);
            return false;
        }

        /// <summary>
        /// Pure testable local socket snap evaluator retained for unit tests, with optional parentLossyScale
        /// so snap radius stays physically constant in meters even when the model is scaled!
        /// </summary>
        public static bool TryEvaluateSocketSnap(
            Vector3 currentLocalPos,
            Vector3 homeLocalPos,
            float snapRadiusMeters,
            out Vector3 snappedLocalPos,
            float parentUniformScale = 1f)
        {
            float scale = Mathf.Max(1e-4f, Mathf.Abs(parentUniformScale));
            float worldDist = Vector3.Distance(currentLocalPos, homeLocalPos) * scale;
            float radius = Mathf.Max(0.005f, snapRadiusMeters);
            if (worldDist <= radius)
            {
                snappedLocalPos = homeLocalPos;
                return true;
            }
            snappedLocalPos = currentLocalPos;
            return false;
        }

        void InitHeartPanel(CoreServices core)
        {
            var partData = I13Prefab.Data("topic5-heart-parts");
            if (partData)
                foreach (var entry in JsonUtility.FromJson<PartCatalog>(partData.text).parts)
                    if (!string.IsNullOrEmpty(entry.partKey) && !string.IsNullOrEmpty(entry.recommendedLabelVi))
                    {
                        heartNames.TryAdd(entry.partKey, entry.recommendedLabelVi);
                        if (!string.IsNullOrWhiteSpace(entry.roleVi))
                            heartRoles.TryAdd(entry.partKey, entry.roleVi);
                    }
            var cardData = I13Prefab.Data("aura-cards-heart-draft");
            if (cardData)
                foreach (var card in JsonUtility.FromJson<DraftDeck>(cardData.text).whatIsThisCards)
                    if (!string.IsNullOrEmpty(card.partKey) && !string.IsNullOrEmpty(card.answer))
                        draftCards.TryAdd(card.partKey, card);

            InitDissectionBenchAndTools(core);

            // V25.1: Keep Heart 3D stage 100% unobstructed by flanking panels wide (+/-0.98m, y=+0.14m).
            // Progressive disclosure: TOC & Surgical Tools start collapsed until toggled from the dock.
            var toc = I13Panel.Mount("MR01_Heart_TocPanel", Stage, new Vector3(-.98f, .14f, .10f));
            var details = I13Panel.Mount("MR01_Heart_LeftVentriclePanel", Stage, new Vector3(.98f, .14f, .10f));
            var dock = I13Panel.Mount("MR01_HandActionAndDock", Stage, new Vector3(0, -.64f, -.04f));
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
            MrHome.OnWindowMounted?.Invoke(toc, core, false);
            MrHome.OnWindowMounted?.Invoke(details, core, false);
            MrHome.OnWindowMounted?.Invoke(dock, core, false);

            // Compact progressive-disclosure Dissection Tools sub-panel (hidden until "Dụng cụ" selected).
            bioToolsPanel = WorldUi.Panel("Dụng cụ giải phẫu", Stage, new Vector2(336, 330), 1.75f);
            bioToolsPanel.localPosition = new Vector3(-.98f, .14f, .10f);
            bioToolsPanel.localRotation = Quaternion.Euler(0f, 16f, 0f);
            MrUi.Text(bioToolsPanel, "DỤNG CỤ & GIẢI PHẪU", 0, 128, 300, 32, 19, MrUi.Cyan);
            MrUi.Button(bioToolsPanel, "Dao mổ mô phỏng", 0, 74, 260, () => EquipTool(BioDissectionTool.Scalpel), height: 40);
            MrUi.Button(bioToolsPanel, "Kéo phẫu thuật", 0, 24, 260, () => EquipTool(BioDissectionTool.Scissors), height: 40);
            MrUi.Button(bioToolsPanel, "Nhíp / Kẹp", 0, -26, 260, () => EquipTool(BioDissectionTool.Forceps), height: 40);
            MrUi.Button(bioToolsPanel, "Tách phần", -74, -84, 138, DissectSelectedPart, primary: true, height: 40);
            MrUi.Button(bioToolsPanel, "Ghép khớp", 74, -84, 138, AssembleAllSockets, height: 40);
            MrUi.Button(bioToolsPanel, "Đóng", 0, -134, 160, () => bioToolsPanel.gameObject.SetActive(false), height: 36);
            MrUi.DragHandle(bioToolsPanel, core, -156);
            bioToolsPanel.gameObject.SetActive(false);

            I13Panel.Bind(details, "BtnSplit", Separate);
            I13Panel.Bind(details, "BtnHide", ToggleSelectedVisibility);
            I13Panel.Bind(details, "BtnVessels", () => { ToggleVessels(); UpdateHeartPanels(); });
            I13Panel.Bind(details, "BtnAskAura", () => OpenAura(heartPanels));
            // Non-overlapping Dissect/Socket action bar cleanly below Heart Details panel (well above bottom dock)
            I13Panel.Action(details, "Tách phần", -80, -242, 146, DissectSelectedPart);
            I13Panel.Action(details, "Ghép khớp", 80, -242, 146, AssembleAllSockets);
            I13Panel.Action(details, "Đổi mô hình", 0, -284, 180, ToggleOrganPicker);

            // Preserve MrSmoke step 5..11 bindings (Dock_0, Dock_2, Act_0, BtnSplit) + add progressive group toggles
            I13Panel.Set(dock, "Dock_0/Label", "Cài đặt");
            I13Panel.Bind(dock, "Dock_0", CardboardXR.Stereo.SettingsPanelHub.Open);
            I13Panel.Set(dock, "Dock_1/Label", "Mô hình");
            I13Panel.Bind(dock, "Dock_1", ToggleOrganPicker);
            I13Panel.Set(dock, "Dock_2/Label", "Hỏi bài");
            I13Panel.Bind(dock, "Dock_2", () => OpenAura(heartPanels));
            I13Panel.Bind(dock, "Dock_3", () => FindAnyObjectByType<MrHome>()?.OpenClassroom());
            I13Panel.Set(dock, "Dock_4/Label", "Dụng cụ");
            I13Panel.Bind(dock, "Dock_4", ToggleBioTools);
            I13Panel.Bind(dock, "Act_0", () => { if (model && !Held(model) && carried == null) model.Rotate(Vector3.up, 45, Space.Self); });
            I13Panel.Bind(dock, "Act_1", Separate);
            I13Panel.Bind(dock, "Act_2", DissectSelectedPart);
            I13Panel.Bind(dock, "Act_3", () => { AssembleAllSockets(); Recenter(); Show(HeartOrgan); });

            var modes = toc.Find("LessonModes");
            var modeButtons = modes ? modes.GetComponentsInChildren<Button>(true) : Array.Empty<Button>();
            var actions = new UnityAction[] {
                () => { if (separated) Separate(); AssembleAllSockets(); },
                () => { if (bioToolsPanel) { bioToolsPanel.gameObject.SetActive(true); toc.gameObject.SetActive(false); } },
                () => { if (!separated) Separate(); },
                () => OpenAura(heartPanels)
            };
            for (int i = 0; i < Math.Min(actions.Length, modeButtons.Length); i++)
                modeButtons[i].onClick.AddListener(actions[i]);
            foreach (var state in new[] { "State_Hover", "State_Select", "State_Grab", "State_Lost", "State_Disabled" })
                if (dock.Find(state) is Transform indicator && indicator) indicator.gameObject.SetActive(false);
        }

        void InitDissectionBenchAndTools(CoreServices core)
        {
            if (dissectionBenchRoot) return;
            dissectionBenchRoot = new GameObject("Bàn thực hành giải phẫu").transform;
            dissectionBenchRoot.SetParent(Stage, false);
            dissectionBenchRoot.localPosition = DissectionTrayFallbackLocalPosition;
            DissectionAnchoredToPlane = false;
            bioAnchorAttemptInFlight = false;
            DissectionAnchorStatus = "6DoF · Đang quét mặt phẳng ngang phù hợp cho khay giải phẫu...";
            // Wait until full tray and tool geometry are built before anchoring.

            var litMat = Resources.Load<Material>("I13/UrpPracticeLit");
            var block = new MaterialPropertyBlock();

            // Prefer Grap CC0 dissection tray if available, else build clean URP metallic surgical tray.
            var trayPrefab = MrHome.TryLoadCatalogPrefab?.Invoke("Grap_bio_cc0_dissection_tray");
            if (trayPrefab)
            {
                var tray = Instantiate(trayPrefab, dissectionBenchRoot, false);
                tray.name = "Khay giải phẫu";
                tray.transform.localScale = Vector3.one * 0.72f;
            }
            else
            {
                var tray = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tray.name = "Khay giải phẫu";
                tray.transform.SetParent(dissectionBenchRoot, false);
                tray.transform.localScale = new Vector3(0.68f, 0.018f, 0.42f);
                var r = tray.GetComponent<Renderer>();
                if (litMat != null) r.sharedMaterial = litMat;
                block.SetColor("_BaseColor", new Color(0.76f, 0.80f, 0.84f, 1f));
                r.SetPropertyBlock(block);
            }

            // Keep a continuous support even when the catalog tray has only trigger colliders.
            var deck = dissectionBenchRoot.gameObject.AddComponent<BoxCollider>();
            deck.size = new Vector3(.68f, .018f, .42f);
            var kit = MrHome.TryLoadCatalogPrefab?.Invoke("Grap_bio_surgical_dissection_kit_separable");
            var meshes = kit ? kit.transform.Find("LOD0") : null;
            string[] prefixes = { "Tool_Scalpel_", "Tool_SurgicalScissors_", "Tool_AnatomyForceps_" };
            var trayTarget = dissectionBenchRoot.gameObject.AddComponent<I10HandTarget>();
            trayTarget.SpatialPermission = BioReady;
            trayTarget.SelectOnly = true;
            trayTarget.LabLabel = "Khay giải phẫu";
            dissectionBenchRoot.gameObject.AddComponent<ScreenHoldTarget>().BeginHold = () =>
            {
                if (BioReady() && bioToolsPanel) bioToolsPanel.gameObject.SetActive(!bioToolsPanel.gameObject.activeSelf);
            };
            BuildModelRack();

            // Mount 3 grabbable/selectable surgical tools beside the organ (Dao mổ, Kéo, Nhíp/Kẹp).
            var toolDefs = new (BioDissectionTool Tool, string Name, float X, Vector3 Size, Color Tint)[]
            {
                (BioDissectionTool.Scalpel,  "Dao mổ mô phỏng", 0.19f, new Vector3(0.014f, 0.008f, 0.145f), new Color(0.84f, 0.88f, 0.92f)),
                (BioDissectionTool.Scissors, "Kéo phẫu thuật",  0.24f, new Vector3(0.022f, 0.009f, 0.155f), new Color(0.78f, 0.84f, 0.90f)),
                (BioDissectionTool.Forceps,  "Nhíp / Kẹp",      0.29f, new Vector3(0.016f, 0.008f, 0.140f), new Color(0.74f, 0.82f, 0.88f)),
            };
            for (int i = 0; i < toolDefs.Length; i++)
            {
                var def = toolDefs[i];
                var go = new GameObject(def.Name);
                go.transform.SetParent(dissectionBenchRoot, false);
                go.transform.localPosition = new Vector3(def.X, .024f, 0f);
                var box = go.AddComponent<BoxCollider>();
                box.size = def.Size;
                BuildToolVisual(go.transform, meshes, prefixes[i], box, litMat, def.Tint);
                var target = go.AddComponent<I10HandTarget>();
                target.SpatialPermission = BioReady;
                target.LocalLabPermission = LocalTray;
                target.LabDepth = true;
                target.LabLabel = def.Name;
                target.Worktop = deck;
                target.OnHandRelease = ReleaseTool;
                target.EnableGravityOnRelease();
                var hold = go.AddComponent<ScreenHoldTarget>();
                var tool = def.Tool;
                hold.BeginHold = () => { if (BioReady()) EquipTool(tool); };
                dissectionTools[i] = go;
            }
        }

        // Grap S05 OBJ coordinates are baked in table space. Recenter the two mesh
        // pieces under one metre-scale root so the collider and tool tip agree.
        void BuildToolVisual(Transform root, Transform meshes, string prefix, BoxCollider box, Material mat, Color color)
        {
            var pieces = meshes ? meshes.GetComponentsInChildren<MeshFilter>(true)
                .Where(m => m.sharedMesh && m.name.StartsWith(prefix, StringComparison.Ordinal)).ToArray()
                : Array.Empty<MeshFilter>();
            if (pieces.Length == 2 && mat)
            {
                var bounds = pieces[0].sharedMesh.bounds;
                bounds.Encapsulate(pieces[1].sharedMesh.bounds);
                float k = box.size.z / Mathf.Max(.001f, bounds.size.x);
                var blade = pieces.FirstOrDefault(m => m.name.EndsWith("_Blade", StringComparison.Ordinal));
                var axis = blade && blade.sharedMesh.bounds.center.x < bounds.center.x ? Vector3.left : Vector3.right;
                var turn = Quaternion.FromToRotation(axis, Vector3.forward);
                box.size = Vector3.Max(box.size, new Vector3(bounds.size.z, bounds.size.y, bounds.size.x) * k);
                foreach (var piece in pieces)
                {
                    var child = new GameObject(piece.name);
                    child.transform.SetParent(root, false);
                    child.transform.SetLocalPositionAndRotation(turn * (-bounds.center * k), turn);
                    child.transform.localScale = Vector3.one * k;
                    child.AddComponent<MeshFilter>().sharedMesh = piece.sharedMesh;
                    var renderer = child.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = mat;
                    SetColor(renderer, color);
                }
                return;
            }
            var fallback = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fallback.GetComponent<Collider>().enabled = false;
            fallback.transform.SetParent(root, false);
            fallback.transform.localScale = box.size;
            var r = fallback.GetComponent<Renderer>();
            if (mat) r.sharedMaterial = mat;
            SetColor(r, color);
        }

        bool LocalTray() => this && isActiveAndEnabled && Core &&
            Core.CanUseLocalLab(dissectionBenchRoot, DissectionAnchoredToPlane, bioAnchorAttemptInFlight);
        bool BioReady() => this && isActiveAndEnabled && !mrAura && !Aura &&
            dissectionBenchRoot && Core && Core.Fusion &&
            (DissectionAnchoredToPlane && Core.Fusion.WorldAnchorsAvailable && Core.Placer &&
             Core.Placer.IsExternalObjectAnchorTracking(dissectionBenchRoot.gameObject) || LocalTray());

        bool Held(Transform item) => item && Core && Core.HandsI10 && Core.HandsI10.Owns(item);

        protected override void OnDestroy()
        {
            if (dissectionBenchRoot) Destroy(dissectionBenchRoot.gameObject);
            base.OnDestroy();
        }

        public override void OnDemoExit(CoreServices core)
        {
            carried = null;
            DissectionAnchoredToPlane = false;
            if (core && core.HandsI10) core.HandsI10.RevokeLabInput();
            if (dissectionBenchRoot) dissectionBenchRoot.gameObject.SetActive(false);
            base.OnDemoExit(core);
        }

        void SyncOrganModelAnchorBinding()
        {
            if (!model) return;
            if (DissectionAnchoredToPlane && dissectionBenchRoot)
            {
                if (model.parent == dissectionBenchRoot) return;
                model.SetParent(dissectionBenchRoot, false);
                model.localScale = Vector3.one * .25f;
                model.SetLocalPositionAndRotation(new Vector3(0f, 0.28f, 0f), Quaternion.identity);
            }
            else if (Stage && model.parent != Stage)
            {
                model.SetParent(Stage, false);
                model.localScale = fallbackModelScale;
                model.SetLocalPositionAndRotation(fallbackModelPosition, fallbackModelRotation);
            }
        }

        void TryAutoAnchorDissectionTray(CoreServices core)
        {
            if (!dissectionBenchRoot || DissectionAnchoredToPlane || bioAnchorAttemptInFlight || core == null || core.Placer == null)
                return;
            if (core.CameraMode && core.CameraMode.RgbActive)
            {
                DissectionAnchorStatus = "3DoF · Khay ảo · Không neo";
                return;
            }
            if (!core.Placer.TryGetBestFittingHorizontalSurface(
                    DissectionTrayRequiredFootprintMeters, Vector2.zero, faceAwayFromHead: true,
                    out var planePose, out _, out _, out _))
            {
                DissectionAnchorStatus = core.Placer.ConfirmedHorizontalPlaneCount > 0
                    ? "6DoF · Chờ mặt phẳng rộng >= 0.72x0.46m cho khay giải phẫu"
                    : "6DoF · Đang quét mặt phẳng ngang thực tế...";
                return;
            }

            bioAnchorAttemptInFlight = true;
            DissectionAnchorStatus = "6DoF · Đang neo khay giải phẫu lên mặt phẳng thực tế...";
            core.Placer.AnchorExistingObjectAsync(
                dissectionBenchRoot.gameObject, planePose.position, planePose.up,
                onDone: (anchored, reason) => {
                    if (!this || !dissectionBenchRoot || !dissectionBenchRoot.gameObject.activeSelf) return;
                    bioAnchorAttemptInFlight = false;
                    DissectionAnchoredToPlane = anchored;
                    if (anchored)
                    {
                        DissectionAnchorStatus = "6DoF · Đã neo khay giải phẫu lên mặt phẳng thực";
                        SyncOrganModelAnchorBinding();
                        NotifyLessonContextChanged();
                    }
                    else
                    {
                        if (dissectionBenchRoot && Stage)
                        {
                            dissectionBenchRoot.SetParent(Stage, false);
                            dissectionBenchRoot.SetLocalPositionAndRotation(DissectionTrayFallbackLocalPosition, Quaternion.identity);
                        }
                        DissectionAnchorStatus = $"6DoF · Chờ mặt phẳng ổn định ({reason})";
                    }
                },
                faceAwayFromHead: true,
                onLost: reason => {
                    if (!this || !dissectionBenchRoot || !dissectionBenchRoot.gameObject.activeSelf) return;
                    bioAnchorAttemptInFlight = false;
                    DissectionAnchoredToPlane = false;
                    carried = null;
                    if (core && core.HandsI10) core.HandsI10.RevokeLabInput();
                    SyncOrganModelAnchorBinding();
                    if (dissectionBenchRoot && Stage)
                    {
                        dissectionBenchRoot.SetParent(Stage, false);
                        dissectionBenchRoot.SetLocalPositionAndRotation(DissectionTrayFallbackLocalPosition, Quaternion.identity);
                    }
                    DissectionAnchorStatus = $"6DoF · Mất định vị hoặc neo ({reason})";
                    NotifyLessonContextChanged();
                },
                requiredFootprintSizeMeters: DissectionTrayRequiredFootprintMeters,
                requiredFootprintCenterXZ: Vector2.zero);
        }

        public void EquipTool(BioDissectionTool tool)
        {
            activeTool = activeTool == tool ? BioDissectionTool.None : tool;
            string label = activeTool switch
            {
                BioDissectionTool.Scalpel => "Dao mổ mô phỏng",
                BioDissectionTool.Scissors => "Kéo phẫu thuật",
                BioDissectionTool.Forceps => "Nhíp / Kẹp",
                _ => "Không chọn dụng cụ"
            };
            for (int i = 0; i < dissectionTools.Length; i++)
            {
                var go = dissectionTools[i];
                if (!go) continue;
                bool eq = (int)activeTool == i + 1;
                if (eq && BioReady() && !Held(go.transform) && go.transform.localPosition.y < -.1f)
                    DockTool(go.transform, i);
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                    SetColor(r, eq ? new Color(0.39f, 0.90f, 0.92f) : new Color(0.80f, 0.85f, 0.90f));
            }
            if (Note) Note.text = activeTool == BioDissectionTool.None
                ? "Đã đặt lại dụng cụ lên khay."
                : $"Đang cầm {label} · chọn bộ phận rồi bấm Tách phần.";
            UpdateHeartPanels();
        }

        public void DissectSelectedPart()
        {
            if (selected == null || !selected.Transform)
            {
                if (Note) Note.text = "Chọn một bộ phận trên mô hình trước khi tách giải phẫu.";
                return;
            }
            if (!BioReady() || Held(model) || carried != null) return;
            if (detachedParts.Contains(selected))
            {
                ReleasePart(selected.Transform);
                return;
            }

            detachedParts.Add(selected);
            Transform parentTf = selected.Transform.parent;
            // Displace by a consistent 0.16 m in WORLD space along the part's outward direction (invariant to model scale/rotation!)
            Vector3 worldOutward = parentTf != null
                ? parentTf.TransformDirection(selected.Direction.sqrMagnitude > 1e-6f ? selected.Direction.normalized : Vector3.right)
                : Vector3.right;
            Vector3 homeWorld = parentTf != null ? parentTf.TransformPoint(SocketHome(selected)) : selected.Transform.position;
            Quaternion homeWorldRot = parentTf != null ? parentTf.rotation * selected.HomeRotation : selected.Transform.rotation;
            selected.Transform.SetPositionAndRotation(homeWorld + worldOutward.normalized * 0.16f, homeWorldRot);
            selected.Transform.localScale = selected.HomeScale;


            // Spawn translucent cyan Socket target marker at the part's exact anatomical home (child of the same parent so it rotates & scales with the organ!).
            if (!socketMarkers.ContainsKey(selected) && parentTf)
            {
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "Socket_" + selected.Key;
                if (marker.TryGetComponent<Collider>(out var c)) { c.enabled = false; Destroy(c); }
                marker.transform.SetParent(parentTf, false);
                marker.transform.SetLocalPositionAndRotation(SocketHome(selected), selected.HomeRotation);
                float invParentScale = 1f / Mathf.Max(0.00001f, parentTf.lossyScale.magnitude / Mathf.Sqrt(3f));
                marker.transform.localScale = Vector3.one * (0.022f * invParentScale);
                var litMat = Resources.Load<Material>("I13/UrpPracticeLit");
                if (marker.TryGetComponent<Renderer>(out var mr))
                {
                    if (litMat != null) mr.sharedMaterial = litMat;
                    SetColor(mr, MrUi.Cyan);
                }
                socketMarkers[selected] = marker;
            }
            if (Note) Note.text = $"Đã tách: {selected.Label} · đưa lại gần chấm khớp hoặc bấm Ghép khớp.";
            UpdateHeartPanels();
        }

        void SnapPartToSocket(Part part)
        {
            if (part == null || !part.Transform) return;
            // Restore exact local position, rotation AND scale relative to the organ hierarchy regardless of how much the model rotated or scaled!
            part.Transform.SetLocalPositionAndRotation(
                SocketHome(part),
                part.HomeRotation);
            part.Transform.localScale = part.HomeScale;
            detachedParts.Remove(part);
            if (socketMarkers.TryGetValue(part, out var marker))
            {
                if (marker) { marker.SetActive(false); Destroy(marker); }
                socketMarkers.Remove(part);
            }
            if (Note) Note.text = $"Đã ghép khớp: {part.Label}.";
            UpdateHeartPanels();
        }

        public void AssembleAllSockets()
        {
            if (!BioReady() || Held(model) || carried != null || detachedParts.Count == 0 && !separated) return;
            foreach (var part in detachedParts.ToArray())
                SnapPartToSocket(part);
            if (separated) SetSeparated(false);
            if (Note) Note.text = "Đã ghép toàn bộ bộ phận về đúng khớp giải phẫu.";
            UpdateHeartPanels();
        }

        void ResetDissectionState()
        {
            foreach (var kv in socketMarkers)
                if (kv.Value) { kv.Value.SetActive(false); Destroy(kv.Value); }
            carried = null;
            Array.Clear(touching, 0, touching.Length);
            socketMarkers.Clear();
            detachedParts.Clear();
            activeTool = BioDissectionTool.None;
            if (bioToolsPanel) bioToolsPanel.gameObject.SetActive(false);
        }

        void Update()
        {
            // Auto-anchor dissection tray as soon as a fitting horizontal plane appears after room entry
            if (!DissectionAnchoredToPlane && !bioAnchorAttemptInFlight && Core != null && Time.unscaledTime >= nextBioAnchorPoll)
            {
                nextBioAnchorPoll = Time.unscaledTime + 0.75f;
                TryAutoAnchorDissectionTray(Core);
            }

            CheckPhysicalDissectionToolContacts();
        }

        Part carried;
        AuraHands.GripRequest carriedBy;
        Vector3 carryOffset;
        Quaternion carryRotation;
        readonly bool[] touching = new bool[3];

        Vector3 SocketHome(Part part) => separated && organ != 0 ? part.Home + part.Direction : part.Home;

        bool ReleasePart(Transform item)
        {
            if (!BioReady() || !item) return false;
            var part = detachedParts.FirstOrDefault(p => p.Transform == item);
            if (part == null || !socketMarkers.TryGetValue(part, out var marker) || !marker) return false;
            if (marker.name != "Socket_" + part.Key || !TryDockReleasedPart(item, marker.transform, part.HomeScale)) return false;
            SnapPartToSocket(part);
            return true;
        }

        public static bool MatchesSocket(string part, string socket, Vector3 scale, Vector3 home)
        {
            if (string.IsNullOrEmpty(part) || socket != "Socket_" + part) return false;
            bool Axis(float value, float expected) => Math.Abs(expected) > 1e-8f &&
                Math.Abs(value / expected - 1f) <= .025f;
            return Axis(scale.x, home.x) && Axis(scale.y, home.y) && Axis(scale.z, home.z);
        }

        public static bool TryDockReleasedPart(Transform item, Transform socket, Vector3 homeScale)
        {
            if (!item || !socket || item == socket || !item.parent || item.parent != socket.parent ||
                !MatchesSocket(item.name.Replace("VH_M_", ""), socket.name, item.localScale, homeScale) || !item.gameObject.activeInHierarchy ||
                !socket.gameObject.activeInHierarchy || !TryEvaluateWorldSocketSnap(item.position, item.rotation,
                    socket.position, socket.rotation, SocketSnapRadiusMeters, out var snap)) return false;
            item.SetPositionAndRotation(snap.position, snap.rotation);
            item.localScale = homeScale;
            return true;
        }

        static Vector3 ToolSlot(int index) => new Vector3(.19f + .05f * index, .024f, 0);

        void DockTool(Transform item, int index)
        {
            if (item.TryGetComponent<Rigidbody>(out var body)) body.isKinematic = true;
            item.SetLocalPositionAndRotation(ToolSlot(index), Quaternion.identity);
        }

        bool ReleaseTool(Transform item)
        {
            if (!BioReady() || !item) return false;
            int index = Array.IndexOf(dissectionTools, item.gameObject);
            if (index < 0) return false;
            touching[index] = false;
            if (index == (int)BioDissectionTool.Forceps - 1 && carried != null)
            {
                var part = carried;
                carried = null;
                if (!Held(model)) ReleasePart(part.Transform);
            }
            if (Vector3.Distance(item.localPosition, ToolSlot(index)) > .075f) return false;
            DockTool(item, index);
            return true;
        }

        public static bool EligibleContact(bool forceps, bool detached, float distance) =>
            forceps == detached && distance >= 0 && distance <= PhysicalToolContactRadiusMeters;

        // Bounds are broad phase only. Six short segments intersect the actual authored
        // triangles. Collider.ClosestPoint does not support a non-convex MeshCollider.
        static float SurfaceGap(MeshCollider mesh, Vector3 tip, Transform grip)
        {
            float r = PhysicalToolContactRadiusMeters;
            if (!mesh || !mesh.enabled || mesh.bounds.SqrDistance(tip) > r*r) return float.PositiveInfinity;
            float gap = float.PositiveInfinity;
            void Probe(Vector3 axis)
            {
                if (mesh.Raycast(new Ray(tip - axis*r, axis), out var hit, r*2))
                    gap = Mathf.Min(gap, Mathf.Abs(hit.distance - r));
            }
            Probe(grip.forward); Probe(-grip.forward);
            Probe(grip.right); Probe(-grip.right);
            Probe(grip.up); Probe(-grip.up);
            return gap;
        }

        void CheckPhysicalDissectionToolContacts()
        {
            if (!BioReady() || !Core.HandsI10 || parts.Count == 0)
            {
                carried = null;
                Array.Clear(touching, 0, touching.Length);
                return;
            }
            for (int i = 0; i < dissectionTools.Length; i++)
            {
                var tool = dissectionTools[i];
                bool forceps = i == (int)BioDissectionTool.Forceps - 1;
                if (!tool || !tool.activeInHierarchy || !tool.TryGetComponent<BoxCollider>(out var shape) ||
                    !shape.enabled || !Core.HandsI10.TryToolGrip(tool.transform, out var lease, out bool moving))
                {
                    if (forceps) carried = null;
                    touching[i] = false;
                    continue;
                }
                var grip = tool.transform;
                if (forceps && carried != null)
                {
                    // Keep the carried part still through release debounce. Dropping
                    // it on the first open sample prevents ReleaseTool from docking it.
                    if (!carriedBy.Matches(lease) || !carried.Transform ||
                        !carried.Transform.gameObject.activeInHierarchy || Held(model))
                        carried = null;
                    else if (moving)
                        carried.Transform.SetPositionAndRotation(grip.TransformPoint(carryOffset), grip.rotation * carryRotation);
                    continue;
                }
                if (!moving || Held(model) || carried != null) continue;
                var tip = grip.TransformPoint(shape.center + Vector3.forward * (.5f * shape.size.z));
                Part best = null;
                float min = float.PositiveInfinity;
                foreach (var part in parts)
                {
                    if (!part.Renderer || !part.Renderer.enabled || !part.Transform.gameObject.activeInHierarchy) continue;
                    float distance = SurfaceGap(part.Surface, tip, grip);
                    if (!EligibleContact(forceps, detachedParts.Contains(part), distance)) continue;
                    if (distance < min) { best = part; min = distance; }
                }
                if (best == null) { touching[i] = false; continue; }
                if (touching[i]) continue;
                touching[i] = true;
                activeTool = (BioDissectionTool)(i + 1);
                Select(best);
                if (!forceps) DissectSelectedPart();
                else
                {
                    carried = best;
                    carriedBy = lease;
                    carryOffset = grip.InverseTransformPoint(best.Transform.position);
                    carryRotation = Quaternion.Inverse(grip.rotation) * best.Transform.rotation;
                }
            }
        }

        void ToggleOrganPicker()
        {
            if (mrAura || Aura || standardPanels == null || standardPanels.Length == 0 || !standardPanels[0]) return;
            var picker = standardPanels[0];
            bool show = !picker.gameObject.activeSelf;
            picker.gameObject.SetActive(show);
            if (show)
            {
                if (heartPanels != null && heartPanels[0]) heartPanels[0].gameObject.SetActive(false);
                if (bioToolsPanel) bioToolsPanel.gameObject.SetActive(false);
            }
        }

        void ShowHeartToc()
        {
            if (organ != HeartOrgan || heartPanels == null || !heartPanels[0]) return;
            heartPanels[0].gameObject.SetActive(true);
            if (standardPanels[0]) standardPanels[0].gameObject.SetActive(false);
            if (bioToolsPanel) bioToolsPanel.gameObject.SetActive(false);
        }

        void ToggleBioTools()
        {
            if (!bioToolsPanel || mrAura || Aura) return;
            bool show = !bioToolsPanel.gameObject.activeSelf;
            bioToolsPanel.gameObject.SetActive(show);
            if (!show) return;
            if (heartPanels != null && heartPanels[0]) heartPanels[0].gameObject.SetActive(false);
            if (organ == HeartOrgan && heartPanels != null && standardPanels[0])
                standardPanels[0].gameObject.SetActive(false);
        }

        void ShowOrganPanels()
        {
            ResetDissectionState();
            bool prefab = organ == HeartOrgan && heartPanels != null;
            foreach (var p in standardPanels) if (p) p.gameObject.SetActive(!prefab);
            if (standardPanels[0])
            {
                standardPanels[0].localPosition = prefab ? new Vector3(-.98f, .14f, .10f) : new Vector3(-.52f, .02f, 0);
                standardPanels[0].localRotation = prefab ? Quaternion.Euler(0f, 16f, 0f) : Quaternion.identity;
            }
            if (heartTocButton) heartTocButton.gameObject.SetActive(prefab);
            if (heartPanels != null)
            {
                if (heartPanels[0]) heartPanels[0].gameObject.SetActive(false);
                for (int i = 1; i < heartPanels.Length; i++)
                    if (heartPanels[i]) heartPanels[i].gameObject.SetActive(prefab);
            }
        }

        void ShowAuraCard(AuraCards.Card card, bool online, RectTransform[] windows)
        {
            var visible = windows.Concat(standardPanels ?? Array.Empty<RectTransform>())
                .Concat(heartPanels ?? Array.Empty<RectTransform>()).Append(bioToolsPanel)
                .Where(w => w && w.gameObject.activeSelf).Distinct().ToArray();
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
            string toolInfo = activeTool == BioDissectionTool.None ? "" : $" · Dụng cụ: {activeTool}";
            string detachInfo = detachedParts.Count > 0 ? $" · Đang tách {detachedParts.Count} phần" : "";
            I13Panel.Set(heartDetails, "Facts", selected == null
                ? Summaries[HeartOrgan] + toolInfo + detachInfo
                : (heartRoles.TryGetValue(selected.Key, out var role) ? role : "Chưa có mô tả cho cấu trúc này.")
                    + toolInfo + detachInfo);
            I13Panel.Set(heartDetails, "BtnSplit/Label", separated ? "Lắp lại" : "Tách lớp");
            I13Panel.Set(heartDetails, "BtnVessels/Label", vesselLayer && vesselLayer.activeSelf ? "Ẩn mạch" : "Hiện mạch");
            I13Panel.Set(heartDetails, "BtnHide/Label", selected == null && hidden.Count > 0 ? "Hiện phần đã ẩn" : "Ẩn phần đang chọn");
            int maxPage = Mathf.Max(0, (parts.Count - 1) / partRows.Length);
            tocPage = Mathf.Clamp(tocPage, 0, maxPage);
            if (previousParts) previousParts.interactable = tocPage > 0;
            if (nextParts) nextParts.interactable = tocPage < maxPage;
            for (int i = 0; i < partRows.Length; i++)
            {
                if (!partRows[i]) continue;
                int position = i + tocPage * partRows.Length;
                var part = position < parts.Count ? parts[position] : null;
                partRows[i].text = part == null ? "" : (part == selected ? "› " : "") + part.Label;
                partRows[i].color = part == selected ? MrUi.Cyan : MrUi.White;
                partRows[i].GetComponent<Button>().interactable = part != null && part.Transform && part.Transform.gameObject.activeInHierarchy;
            }
        }

        static readonly string[] ExtraKeys =
        {
            "Grap_bio_hra_brain_allen", "Grap_bio_animal_cell_separable_organelles", "Grap_bio_pdb_1bna_bdna_double_helix"
        };

        static GameObject ExtraModel(int index, Transform parent)
        {
            if (index < Files.Length || index >= Titles.Length) return null;
            var prefab = I13Prefab.Get(ExtraKeys[index - Files.Length]);
            if (!prefab) return null;
            var obj = Instantiate(prefab, parent, false);
            if (obj.TryGetComponent<LODGroup>(out var lod)) lod.enabled = false;
            foreach (var shape in obj.GetComponentsInChildren<Collider>(true)) shape.enabled = false;
            var low = obj.transform.Find("LOD1");
            var high = obj.transform.Find("LOD0");
            if (low && high)
            {
                high.gameObject.SetActive(false);
                low.gameObject.SetActive(true);
            }
            return obj;
        }

        static string ExtraLabel(string key, int index)
        {
            string side = key.EndsWith("_L") ? " trái" : key.EndsWith("_R") ? " phải" : "";
            if (key.StartsWith("Brain_"))
            {
                if (key.Contains("Hemisphere")) return "Bán cầu não" + side;
                if (key.Contains("Temporal")) return "Thùy thái dương" + side;
                if (key.Contains("Frontal")) return "Thùy trán" + side;
                if (key.Contains("Parietal")) return "Thùy đỉnh" + side;
                if (key.Contains("Occipital")) return "Thùy chẩm" + side;
                if (key.Contains("Cerebellum")) return "Tiểu não và thân não";
                if (key.Contains("Limbic")) return "Hệ viền và các nhân sâu";
            }
            if (key.Contains("Mitochondrion")) return "Ti thể " + key[^1];
            return key switch {
                "AnimalCell_Nucleus" => "Nhân tế bào", "AnimalCell_Nucleolus" => "Nhân con",
                "AnimalCell_RoughER" => "Lưới nội chất hạt", "AnimalCell_GolgiApparatus" => "Bộ máy Golgi",
                "AnimalCell_PlasmaMembrane" => "Màng sinh chất", "Chain_A" => "Mạch ADN A",
                "Chain_B" => "Mạch ADN B", "BasePair_HydrogenBonds" => "Liên kết hiđrô giữa hai mạch",
                _ => Titles[index]
            };
        }

        // Reuse source meshes. The rack contains only previews, never a second lesson or physics rig.
        void BuildModelRack()
        {
            var rack = new GameObject("Tủ mô hình").transform;
            rack.SetParent(dissectionBenchRoot, false);
            rack.localPosition = new Vector3(-.25f, .08f, -.14f);
            for (int row = 0; row < 3; row++)
            {
                var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
                board.transform.SetParent(rack, false);
                board.transform.localPosition = new Vector3(0, row * .1f - .045f, 0);
                board.transform.localScale = new Vector3(.21f, .006f, .085f);
                board.GetComponent<Renderer>().sharedMaterial = Surface;
                SetColor(board.GetComponent<Renderer>(), new Color(.15f, .35f, .41f));
            }
            for (int index = 0; index < Titles.Length; index++)
            {
                int id = index;
                var prefab = index < Files.Length ? Resources.Load<GameObject>("SinhHoc/" + Files[index])
                    : I13Prefab.Get(ExtraKeys[index - Files.Length]);
                if (!prefab) continue;
                var source = prefab.transform.Find("LOD1") ?? prefab.transform;
                var slot = new GameObject(Titles[index]).transform;
                slot.SetParent(rack, false);
                slot.localPosition = new Vector3((index % 3 - 1) * .07f, .1f * (2 - index / 3), 0);
                var mesh = source.GetComponentsInChildren<MeshFilter>(true)
                    .Where(m => m.sharedMesh).OrderByDescending(m => m.sharedMesh.bounds.size.sqrMagnitude).FirstOrDefault();
                if (!mesh) { Destroy(slot.gameObject); continue; }
                var visual = new GameObject("Mẫu").transform;
                visual.SetParent(slot, false);
                var bounds = mesh.sharedMesh.bounds;
                float scale = .062f / Mathf.Max(.00001f, bounds.size.x, bounds.size.y, bounds.size.z);
                visual.localScale = Vector3.one * scale;
                visual.localPosition = -bounds.center * scale;
                visual.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var renderer = visual.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = Surface;
                SetColor(renderer, Colors[index]);
                slot.gameObject.AddComponent<BoxCollider>().size = Vector3.one * .064f;
                var target = slot.gameObject.AddComponent<I10HandTarget>();
                target.SelectOnly = true;
                target.SpatialPermission = BioReady;
                target.LocalLabPermission = LocalTray;
                target.LabLabel = Titles[id];
                slot.gameObject.AddComponent<ScreenHoldTarget>().BeginHold = () =>
                {
                    if (BioReady() && !Held(model) && carried == null && id != organ) Show(id);
                };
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
