using System.Linq;
using System.Collections.Generic;
using CardboardXR.Interaction;
using CardboardXR.UI;
using UnityEngine;

namespace CardboardXR.Demos
{
    public sealed partial class BiologyLesson : LessonPanel
    {
        const int HeartOrgan = 1;
        public const int ClassroomGeometryLayer = 26;

        // Reuse the existing heart topic and answer offline for an exact anatomical part.
        static readonly Dictionary<string, AuraCards.Card> HeartAnswers = new()
        {
            ["heart_left_ventricle"] = AuraCards.Biology[HeartOrgan],
            ["left_cardiac_atrium"] = new("Tim", "Máu từ phổi trở về buồng nào?",
                "Tâm nhĩ trái. Máu từ phổi đi qua các tĩnh mạch phổi về tâm nhĩ trái."),
            ["tricuspid_valve"] = new("Tim", "Van nào ở giữa tâm nhĩ phải và tâm thất phải?",
                "Van ba lá. Van cho phép máu đi từ tâm nhĩ phải đến tâm thất phải và hạn chế dòng chảy ngược."),
            ["pulmonary_valve"] = new("Tim", "Van động mạch phổi nằm ở đâu?",
                "Van nằm ở đường ra từ tâm thất phải đến thân động mạch phổi.")
        };

        static readonly string[] Files = { "Co_the", "Tim", "Phoi", "Gan", "Mat", "Than" };
        static readonly string[] Vessels = { "Mach_co_the", "Mach_tim", "Mach_phoi", "Mach_gan", "Mach_mat", "Mach_than" };
        static readonly string[] Titles = { "Cơ thể", "Tim", "Phổi", "Gan", "Mắt", "Thận", "Não", "Tế bào", "ADN" };
        static readonly Color[] Colors =
        {
            new(.97f,.66f,.46f), new(.90f,.25f,.31f), new(.97f,.49f,.66f), new(.76f,.31f,.19f), new(.64f,.83f,.91f), new(.83f,.31f,.36f),
            new(.95f,.60f,.64f), new(.29f,.82f,.72f), new(.25f,.61f,.98f)
        };
        static readonly Dictionary<string, string> Names = new()
        {
            ["skin"] = "Da", ["heart_left_ventricle"] = "Tâm thất trái",
            ["heart_right_ventricle"] = "Tâm thất phải", ["left_cardiac_atrium"] = "Tâm nhĩ trái",
            ["right_cardiac_atrium"] = "Tâm nhĩ phải", ["interventricular_septum"] = "Vách liên thất",
            ["aortic_valve"] = "Van động mạch chủ", ["pulmonary_valve"] = "Van động mạch phổi",
            ["mitral_valve"] = "Van hai lá", ["tricuspid_valve"] = "Van ba lá",
            ["liver_capsule"] = "Bao gan", ["caudate_lobe_of_liver"] = "Thùy đuôi",
            ["quadrate_lobe_of_liver"] = "Thùy vuông", ["porta_hepatis"] = "Rốn gan",
            ["cornea_L"] = "Giác mạc", ["iris_L"] = "Mống mắt", ["lens_L"] = "Thể thủy tinh",
            ["retina_L"] = "Võng mạc", ["sclera_L"] = "Củng mạc", ["pupil_L"] = "Đồng tử",
            ["vitreous_humor_L"] = "Dịch kính", ["aqueous_humor_L"] = "Thủy dịch",
            ["aortic_arch"] = "Cung động mạch chủ", ["ascending_aorta"] = "Động mạch chủ lên",
            ["left_coronary_artery"] = "Động mạch vành trái", ["right_coronary_artery"] = "Động mạch vành phải",
            ["great_cardiac_vein"] = "Tĩnh mạch tim lớn", ["coronary_sinus"] = "Xoang vành",
            ["hepatic_portal_vein"] = "Tĩnh mạch cửa gan", ["portal_vein"] = "Tĩnh mạch cửa",
            ["proper_hepatic_artery"] = "Động mạch gan riêng", ["common_hepatic_artery"] = "Động mạch gan chung",
            ["left_hepatic_vein"] = "Tĩnh mạch gan trái", ["right_hepatic_vein"] = "Tĩnh mạch gan phải",
            ["pulmonary_trunk"] = "Thân động mạch phổi", ["pulmonary_artery_L"] = "Động mạch phổi trái",
            ["pulmonary_artery_R"] = "Động mạch phổi phải",
            ["central_retinal_artery_L"] = "Động mạch trung tâm võng mạc",
            ["central_retinal_vein_L"] = "Tĩnh mạch trung tâm võng mạc",
            ["fovea_L"] = "Hố trung tâm", ["optic_disc_L"] = "Đĩa thị", ["macula_lutea_L"] = "Hoàng điểm"
        };
        static readonly string[] Summaries =
        {
            "Lớp da và vị trí các cơ quan trong cơ thể. Bấm ‘Ẩn da’ để nhìn vào bên trong.",
            "Tim bơm máu qua hai vòng tuần hoàn. Chọn ‘Tách lớp’ để xem các buồng và van.",
            "Phổi trái có hai thùy, phổi phải có ba thùy. Hình này hiển thị các phân thùy của phổi.",
            "Gan xử lí chất dinh dưỡng, dự trữ glycogen và tạo mật.",
            "Mắt trái. Giác mạc và thể thủy tinh hội tụ ánh sáng lên võng mạc.",
            "Hai thận lọc máu. Quan sát vỏ thận, các tháp tủy và bể thận khi tách lớp.",
            "Quan sát hai bán cầu, các thùy não và tiểu não trên mô hình giải phẫu.",
            "Tế bào động vật. Ẩn màng tế bào để quan sát nhân và các bào quan.",
            "ADN có hai mạch ngược chiều. Các liên kết hiđrô nối các cặp bazơ bổ sung."
        };
        sealed class Part
        {
            public Transform Transform;
            public Renderer Renderer;
            public MeshCollider Surface;
            public Vector3 Home;
            public Quaternion HomeRotation = Quaternion.identity;
            public Vector3 HomeScale = Vector3.one;
            public Vector3 Direction;
            public string Key, Label;
            public Color Color;
        }
        readonly List<Part> parts = new();
        MaterialPropertyBlock tint;
        Transform model, geometry;
        Vector3 centerWorld;
        GameObject vesselLayer, boneLayer;
        GameObject skin, muscleLayer, focus;
        M3Button muscleButton, isolateButton;
        readonly M3Button[] tabs = new M3Button[Titles.Length];
        M3Button heartTocButton;
        BoxCollider bodyHull;
        Part selected;
        int organ;
        bool separated;
        M3Button separateButton, vesselButton, boneButton, visibilityButton;
        readonly Stack<Part> hidden = new();

        public override void OnDemoEnter(CoreServices core)
        {
            Open(core, "Sinh học", "biology", 365);
            Panel.gameObject.SetActive(false);
            var left = MrUi.Window("Mô hình sinh học", Stage, 310, 490, 1.75f);
            left.localPosition = new Vector3(-.52f, .02f, 0);
            var right = MrUi.Window("Chi tiết giải phẫu", Stage, 318, 443, 1.75f);
            right.localPosition = new Vector3(.57f, .02f, 0);
            var dock = MrUi.Window("Thao tác bài học", Stage, 630, 66, 1.75f);
            dock.localPosition = new Vector3(0, -.45f, 0);
            MrUi.Text(left, "CHỌN MÔ HÌNH", 0, 205, 274, 42, 22, MrUi.Cyan);
            MrUi.Accent(left, 256, 177);
            MrUi.Text(right, "Chi tiết giải phẫu", 0, 178, 277, 46, 25, MrUi.Cyan);
            MrUi.Accent(right, 268, 150);
            SetNote(MrUi.Text(right, "", 0, 89, 271, 102, 22));
            for (int i = 0; i < tabs.Length; i++)
            {
                var index = i;
                tabs[i] = MrUi.Button(left, Titles[i], (i % 2 == 0 ? -1 : 1) * 72, 145 - (i / 2) * 47, 132, () => Show(index), height:43);
            }
            heartTocButton = MrUi.Button(left, "Mục lục tim", 72, -43, 132, ShowHeartToc, height:43);
            MrUi.Button(left, "Dụng cụ giải phẫu", 0, -93, 280, ToggleBioTools, height:43);
            MrUi.Button(left, "Tách phần", -72, -140, 132, DissectSelectedPart, true, height:43);
            MrUi.Button(left, "Ghép khớp", 72, -140, 132, AssembleAllSockets, height:43);
            MrUi.DragHandle(left, core, -213);
            MrUi.DragHandle(right, core, -193);
            separateButton = MrUi.Button(right, "Tách lớp", 0, 19, 274, Separate, true);
            visibilityButton = MrUi.Button(right, "Ẩn phần chọn", 0, -39, 274, ToggleSelectedVisibility);
            vesselButton = MrUi.Button(right, "Hiện mạch máu", 0, -98, 274, ToggleVessels);
            boneButton = MrUi.Button(right, "Hiện xương", -67, -154, 122, ToggleBones, height:42);
            muscleButton = MrUi.Button(right, "Hiện cơ", 67, -154, 122, ToggleMuscles, height:42);
            isolateButton = MrUi.Button(right, "Chỉ xem mạch", 0, -154, 274, IsolateVessels, height:42);
            MrUi.Button(dock, "Cài đặt", -232, 0, 145, CardboardXR.Stereo.SettingsPanelHub.Open);
            MrUi.Button(dock, "Xoay 45°", -78, 0, 145, () => { if (model && !Held(model) && carried == null) model.Rotate(Vector3.up, 45, Space.Self); });
            MrUi.Button(dock, "Đặt lại", 78, 0, 145, () => { Recenter(); Show(organ); });
            MrUi.Button(dock, "Hỏi bài", 232, 0, 145, () => OpenAura(left, right, dock), true);
            standardPanels = new[] { left, right, dock };
            InitHeartPanel(core);
            Show(Mathf.Clamp(core.InitialBiologyOrgan, 0, Titles.Length - 1));
            core.InitialBiologyOrgan = 0;
            TryAutoAnchorDissectionTray(core);
        }

        RectTransform mrAura;
        void OpenAura(params RectTransform[] windows)
        {
            if (mrAura) return;
            if (organ >= Files.Length) { Note.text = Summaries[organ]; return; }
            if (organ == HeartOrgan && selected != null && !HeartAnswers.ContainsKey(selected.Key) &&
                draftCards.TryGetValue(selected.Key, out var draft))
            {
                ShowAuraCard(new AuraCards.Card("Tim · Bản nháp", draft.question, draft.answer, topicContext: "Tim"), false, windows);
                return;
            }
            var card = AuraCards.Biology[organ];
            bool partAnswer = organ == HeartOrgan && selected != null &&
                HeartAnswers.TryGetValue(selected.Key, out card);
            if (!partAnswer) card = AuraCards.Biology[organ];
            ShowAuraCard(card, !partAnswer, windows);
        }

        void Show(int index, bool preferMobile = true)
        {
            if (index < 0 || index >= Titles.Length || mrAura || Aura || model && (Held(model) || carried != null)) return;
            if (model != null)
            {
                model.gameObject.SetActive(false);
                Destroy(model.gameObject);
            }
            parts.Clear();
            hidden.Clear();
            selected = null;
            RefreshVisibilityButton();
            skin = null;
            bodyHull = null;
            vesselLayer = null;
            boneLayer = null;
            muscleLayer = null;
            muscleButton.Text = "Hiện cơ";
            muscleButton.gameObject.SetActive(index == 0);
            isolateButton.Text = "Chỉ xem mạch";
            isolateButton.gameObject.SetActive(index != 0 && index < Files.Length);
            vesselButton.gameObject.SetActive(index < Files.Length);
            for (int i = 0; i < tabs.Length; i++) tabs[i].Selected = i == index;
            vesselButton.Text = "Hiện mạch máu";
            boneButton.Text = "Hiện xương";
            boneButton.gameObject.SetActive(index == 0);
            organ = index;
            tocPage = 0;
            ShowOrganPanels();
            separated = false;
            separateButton.Text = organ == 0 ? "Ẩn da" : "Tách lớp";
            Note.text = Summaries[index];
            model = new GameObject(Titles[index]).transform;
            model.SetParent(Stage, false);
            var handTarget = model.gameObject.AddComponent<I10HandTarget>();
            handTarget.SpatialPermission = BioReady;
            handTarget.LocalLabPermission = LocalTray;
            handTarget.LabDepth = true;
            handTarget.LabLabel = Titles[index];
            handTarget.IsLoosePart = item => detachedParts.Any(part => part.Transform == item);
            handTarget.OnHandRelease = ReleasePart;
            handTarget.LayersSeparated = () => separated;
            handTarget.SetLayersSeparated = SetSeparated;
            geometry = new GameObject("Cấu trúc").transform;
            geometry.SetParent(model, false);
            mobileGeometry = preferMobile && TryMobileOrgan(index, geometry);
            if (!mobileGeometry) focus = index < Files.Length ? InstantiateModel(index, geometry) : ExtraModel(index, geometry);
            if (focus == null)
            {
                Note.text = "Không tìm thấy mô hình " + Titles[index] + ".";
                NotifyLessonContextChanged();
                return;
            }

            var surfaces = focus.GetComponentsInChildren<MeshRenderer>();
            if (surfaces.Length == 0)
            {
                NotifyLessonContextChanged();
                return;
            }
            var bounds = surfaces[0].bounds;
            foreach (var surface in surfaces) bounds.Encapsulate(surface.bounds);
            var center = geometry.InverseTransformPoint(bounds.center);
            var scale = 3f * (index == 0 ? .69f : .58f) / Mathf.Max(.0001f, bounds.size.magnitude);
            geometry.localScale = Vector3.one * scale;
            geometry.localPosition = -center * scale;
            // Keep the enlarged model above the controls. The taller silhouette needs more viewing distance.
            var height = bounds.size.y * scale;
            var distance = Mathf.Max(1.85f, (height + .12f) / .53f);
            model.localPosition = new Vector3(0, height * .5f - .08f, distance - 1.75f);
            centerWorld = geometry.TransformPoint(center);
            fallbackModelPosition = model.localPosition;
            fallbackModelRotation = model.localRotation;
            fallbackModelScale = model.localScale;
            if (index == 0)
            {
                skin = focus;
                // Mobile body LOD meshes have no individual anatomy targets.
                // Keep a single root hit area when toggling the skin or bones.
                bodyHull = model.gameObject.AddComponent<BoxCollider>();
                bodyHull.center = model.InverseTransformPoint(centerWorld);
                bodyHull.size = bounds.size * scale;
                handTarget.LabLabel = Titles[index];
                if (!mobileGeometry)
                    for (var i = 1; i < Files.Length; i++) InstantiateModel(i, geometry);
            }
            else
            {
                AddParts(focus, index, centerWorld);
                if (vesselLayer) AddParts(vesselLayer, index, centerWorld);
                else ToggleVessels();
                Note.text = Summaries[index];
            }
            SyncOrganModelAnchorBinding();
            UpdateHeartPanels();
            NotifyLessonContextChanged();
        }

        void ToggleVessels()
        {
            if (organ >= Vessels.Length) return;
            RestoreBodyLayers();
            if (vesselLayer == null)
            {
                vesselLayer = InstantiateModel(organ, geometry, Vessels[organ]);
                if (vesselLayer == null) return;
                if (organ != 0) AddParts(vesselLayer, organ, centerWorld);
            }
            else vesselLayer.SetActive(!vesselLayer.activeSelf);
            if (!vesselLayer.activeSelf && organ != 0 && !focus.activeSelf)
            {
                focus.SetActive(true);
                isolateButton.Text = "Chỉ xem mạch";
            }
            if (skin != null && vesselLayer.activeSelf && skin.activeSelf) Separate();
            vesselButton.Text = vesselLayer.activeSelf ? "Ẩn mạch máu" : "Hiện mạch máu";
            Note.text = vesselLayer.activeSelf
                ? "Đỏ: động mạch · Xanh lam: tĩnh mạch · Tím: hệ tĩnh mạch cửa. Màu dùng để phân loại."
                : Summaries[organ];
        }

        void ToggleBones()
        {
            RestoreBodyLayers();
            if (boneLayer == null)
            {
                boneLayer = InstantiateModel(0, geometry, "Xuong");
                if (boneLayer)
                    AddParts(boneLayer, 0, geometry.TransformPoint(Vector3.zero));
            }
            else boneLayer.SetActive(!boneLayer.activeSelf);
            if (boneLayer == null) return;
            if (boneLayer.activeSelf && skin.activeSelf) Separate();
            boneButton.Text = boneLayer.activeSelf ? "Ẩn xương" : "Hiện xương";
            Note.text = boneLayer.activeSelf
                ? $"Bộ mẫu có {parts.Count(p => p.Transform && p.Transform.IsChildOf(boneLayer.transform))} cấu trúc xương và dây chằng. Chọn từng mảnh để tách/ghép. Chưa đủ hộp sọ, lồng ngực và chi trên."
                : Summaries[0];
            NotifyLessonContextChanged();
        }

        // Existing NIH-derived mesh names identify actual authored structures;
        // don't substitute shapes or imply a complete skeletal atlas.
        public static string SkeletalPartLabel(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            key = key.Replace("VH_M_", "");
            string side = key.EndsWith("_L") ? " trái" : key.EndsWith("_R") ? " phải" : "";
            var split = key.LastIndexOf('_');
            if (split >= 0 && int.TryParse(key.Substring(split + 1), out int number))
            {
                if (key.StartsWith("cervical_vertebra_")) return $"Đốt sống cổ C{number}";
                if (key.StartsWith("thoracic_vertebra_")) return $"Đốt sống ngực T{number}";
                if (key.StartsWith("lumbar_vertebra_")) return $"Đốt sống thắt lưng L{number}";
            }
            if (key.StartsWith("femur_")) return "Xương đùi" + side;
            if (key.StartsWith("tibia_")) return "Xương chày" + side;
            if (key.StartsWith("fibula_")) return "Xương mác" + side;
            if (key == "sacrum") return "Xương cùng";
            if (key == "right_tibial_collaterial_ligament") return "Dây chằng bên chày phải";
            return null;
        }

        void IsolateVessels()
        {
            if (organ == 0 || focus == null) return;
            if (vesselLayer == null || !vesselLayer.activeSelf) ToggleVessels();
            if (vesselLayer == null) return;
            focus.SetActive(!focus.activeSelf);
            isolateButton.Text = focus.activeSelf ? "Chỉ xem mạch" : "Hiện cả cơ quan";
            Note.text = focus.activeSelf ? Summaries[organ] : "Mạng mạch ở vị trí giải phẫu. Chọn một nhánh để xem tên.";
        }

        void ToggleMuscles()
        {
            RestoreBodyLayers();
            if (muscleLayer == null) muscleLayer = InstantiateModel(0, geometry, "Co_van");
            else muscleLayer.SetActive(!muscleLayer.activeSelf);
            if (muscleLayer == null) return;
            if (muscleLayer.activeSelf && skin.activeSelf) Separate();
            muscleButton.Text = muscleLayer.activeSelf ? "Ẩn cơ" : "Hiện cơ";
            Note.text = muscleLayer.activeSelf ? "Các cơ có trong bộ mẫu tập trung ở mắt, thanh quản và đùi." : Summaries[0];
        }

        Color ColorFor(string key, int index)
        {
            key = key.Replace("VH_M_", "");
            var lower = key.ToLowerInvariant();
            if (lower.Contains("portal_vein")) return new Color(.59f,.31f,.99f);
            if (lower.Contains("vein") || lower.Contains("sinus")) return new Color(.17f,.63f,1f);
            if (lower.Contains("arter") || lower.Contains("aort") || lower == "pulmonary_trunk") return new Color(1f,.27f,.31f);
            if (lower.Contains("valve")) return new Color(1f,.76f,.47f);
            if (lower.Contains("retina") || lower.Contains("macula") || lower.Contains("choroid")) return new Color(1f,.53f,.23f);
            if (lower.Contains("iris")) return new Color(.21f,.78f,.53f);
            if (lower.Contains("pupil")) return new Color(.13f,.17f,.24f);
            if (lower.Contains("lens") || lower.Contains("cornea") || lower.Contains("humor")) return new Color(.38f,.83f,1f);
            if (lower.Contains("sclera")) return new Color(.99f,.93f,.86f);
            int hash = 0;
            foreach (var letter in key) hash = (hash * 31 + letter) & 1023;
            var baseColor = Colors[index];
            Color.RGBToHSV(baseColor, out float h, out float saturation, out float v);
            float shade = (hash % 13 - 6) / 6f;
            return Color.HSVToRGB(Mathf.Repeat(h + shade * .048f, 1f), saturation,
                Mathf.Clamp01(v + shade * .14f));
        }

        GameObject InstantiateModel(int index, Transform parent, string file = null)
        {
            var prefab = Resources.Load<GameObject>("SinhHoc/" + (file ?? Files[index]));
            if (prefab == null) return null;
            var item = Instantiate(prefab, parent, false);
            foreach (var renderer in item.GetComponentsInChildren<MeshRenderer>())
            {
                var materials = renderer.sharedMaterials;
                for (var i = 0; i < materials.Length; i++) materials[i] = Surface;
                renderer.sharedMaterials = materials;
                bool isSkin = index == 0 && file == null;
                SetColor(renderer, isSkin ? new Color32(255, 224, 189, 255) :
                    file == "Xuong" ? new Color(1f,.89f,.66f) :
                    file == "Co_van" ? new Color(.85f,.30f,.31f) : ColorFor(renderer.name, index));
                if (Ink != null && renderer.TryGetComponent<MeshFilter>(out var mesh) && mesh.sharedMesh != null)
                    ModelOutline.Add(mesh, Ink, isSkin ? .0027f :
                        file != null && file.StartsWith("Mach_") ? .0006f : .0015f);
            }
            if (index == HeartOrgan)
            {
                // Only renderers from known heart assets enter the spectator camera's layer.
                foreach (var renderer in item.GetComponentsInChildren<MeshRenderer>(true))
                    renderer.gameObject.layer = ClassroomGeometryLayer;
            }
            return item;
        }

        public Transform ClassroomHeart => isActiveAndEnabled && organ == HeartOrgan && focus ? model : null;

        void AddParts(GameObject item, int index, Vector3 center)
        {
            foreach (var renderer in item.GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer.name == "Viền đen" || !renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null)
                    continue;
                var node = renderer.transform;
                var key = node.name.Replace("VH_M_", "");
                var label = index == 0 && SkeletalPartLabel(key) is string boneName ? boneName :
                    index >= Files.Length ? ExtraLabel(key, index) :
                    index == HeartOrgan && heartNames.TryGetValue(key, out var heartName) ? heartName :
                    Names.TryGetValue(key, out var vietnamese) ? vietnamese :
                    key.Contains("artery") ? "Động mạch" :
                    key.Contains("vein") ? "Tĩnh mạch" :
                    key.Contains("bronchopulmonary") ? "Phân thùy phổi " + (key.StartsWith("left") ? "trái" : "phải") :
                    key.Contains("renal_papilla") ? "Nhú thận" :
                    key.Contains("renal_pyramid") ? "Tháp thận" :
                    key.Contains("renal_pelvis") ? "Bể thận" :
                    key.Contains("calyx") ? "Đài thận" :
                    key.Contains("kidney_capsule") ? "Bao thận" :
                    key.Contains("cortex_of_kidney") ? "Vỏ thận" :
                    key.Contains("renal_column") ? "Cột thận" :
                    key.Contains("ureter") ? "Niệu quản" :
                    key.Contains("papillary") ? "Cơ nhú" :
                    key.Contains("segment") ? "Phân đoạn gan" : "Cấu trúc của " + Titles[index].ToLowerInvariant();
                var direction = model.parent.InverseTransformDirection(renderer.bounds.center - center);
                if (direction.sqrMagnitude < .000001f)
                    direction = Quaternion.Euler(0, parts.Count * 137.5f, 0) * Vector3.right;
                var part = new Part
                {
                    Transform = node, Renderer = renderer, Home = node.localPosition,
                    HomeRotation = node.localRotation, HomeScale = node.localScale,
                    Direction = node.parent.InverseTransformVector(model.parent.TransformDirection(direction.normalized * .14f)),
                    Key = key, Label = label, Color = index == 0 && SkeletalPartLabel(key) != null
                        ? new Color(1f,.89f,.66f) : ColorFor(key, index)
                };
                parts.Add(part);
                foreach (var shape in node.GetComponents<Collider>()) shape.enabled = false;
                // A player may strip CPU mesh data even though the original import
                // looked readable in Editor. Never create a broken MeshCollider:
                // allow a coarse selection target only, not a false surgical hit.
                if (filter.sharedMesh.isReadable)
                {
                    var surface = node.gameObject.AddComponent<MeshCollider>();
                    surface.sharedMesh = filter.sharedMesh;
                    part.Surface = surface;
                }
                else
                {
                    var bounds = filter.sharedMesh.bounds;
                    var selection = node.gameObject.AddComponent<BoxCollider>();
                    selection.center = bounds.center;
                    selection.size = Vector3.Max(bounds.size, Vector3.one * .001f);
                    part.Surface = null; // SurfaceGap refuses surgical contact.
                    Debug.LogWarning("[Biology] Selection-only unreadable anatomy mesh: " + filter.sharedMesh.name);
                }
                var selectable = node.gameObject.AddComponent<AnatomyPart>();
                selectable.Label = label;
                selectable.Select = () => Select(part);
                node.gameObject.AddComponent<ScreenHoldTarget>().BeginHold = () => Select(part);
            }
        }

        string StructureHint(string key,int index)
        {
            if (index == HeartOrgan && heartRoles.TryGetValue(key,out var role)) return role;
            if (key.Contains("bronchopulmonary")) return "Phân thùy nhận khí qua một phế quản phân thùy.";
            if (key.Contains("renal_pelvis")) return "Bể thận thu nước tiểu từ các đài thận rồi dẫn tới niệu quản.";
            if (key.Contains("renal_pyramid")) return "Ống góp trong tháp thận đưa nước tiểu về nhú thận.";
            if (key.Contains("calyx")) return "Đài thận nhận nước tiểu từ nhú thận.";
            if (key.Contains("retina")) return "Võng mạc chuyển ánh sáng thành tín hiệu thần kinh.";
            if (key.Contains("cornea")) return "Giác mạc trong suốt và góp phần hội tụ ánh sáng.";
            if (key.Contains("Mitochondrion")) return "Ti thể tạo phần lớn ATP khi tế bào hô hấp hiếu khí.";
            if (key.Contains("Occipital")) return "Thùy chẩm tham gia xử lí tín hiệu thị giác.";
            if (key.Contains("Temporal")) return "Thùy thái dương tham gia xử lí âm thanh và trí nhớ.";
            if (key.Contains("Frontal")) return "Thùy trán tham gia lập kế hoạch và điều khiển vận động.";
            return key switch {
                "AnimalCell_Nucleus" => "Nhân chứa phần lớn ADN của tế bào.",
                "AnimalCell_Nucleolus" => "Nhân con tham gia tạo các tiểu đơn vị ribosome.",
                "AnimalCell_GolgiApparatus" => "Bộ máy Golgi biến đổi và đóng gói sản phẩm của tế bào.",
                "AnimalCell_RoughER" => "Ribosome trên lưới nội chất hạt tổng hợp nhiều protein tiết.",
                "AnimalCell_PlasmaMembrane" => "Màng kiểm soát trao đổi chất giữa tế bào và môi trường.",
                "BasePair_HydrogenBonds" => "A–T có hai liên kết hiđrô, G–X có ba.",
                _ => index == HeartOrgan ? "Chọn AURA để xem lời giải." : Summaries[index]
            };
        }

        void Select(Part part)
        {
            bool changedFocus = selected != part;
            if (selected != null) SetColor(selected.Renderer, selected.Color);
            selected = part;
            tocPage = parts.IndexOf(part) / partRows.Length;
            RefreshVisibilityButton();
            SetColor(part.Renderer, new Color(1f, .72f, .25f));
            Note.text = part.Label + " · " + StructureHint(part.Key,organ);
            UpdateHeartPanels();
            if (changedFocus) NotifyLessonContextChanged();
        }

        void SetColor(Renderer renderer, Color color)
        {
            tint ??= new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(tint);
        }

        void Separate()
        {
            if (!Held(model) && carried == null) SetSeparated(!separated);
        }

        void SetSeparated(bool value)
        {
            if (separated == value) return;
            if (value && organ == 0 && mobileGeometry) RestoreBodyLayers();
            separated = value;
            separateButton.Text = organ == 0
                ? (separated ? "Hiện da" : "Ẩn da") : (separated ? "Lắp lại" : "Tách lớp");
            if (skin != null) skin.SetActive(!separated);
            if (bodyHull) bodyHull.enabled = !separated;
            foreach (var part in parts)
            {
                if (detachedParts.Contains(part))
                {
                    if (socketMarkers.TryGetValue(part, out var marker) && marker)
                        marker.transform.localPosition = SocketHome(part);
                    continue;
                }
                part.Transform.SetLocalPositionAndRotation(
                    SocketHome(part),
                    part.HomeRotation);
                part.Transform.localScale = part.HomeScale;
            }
            SyncOrganModelAnchorBinding();
            UpdateHeartPanels();
            NotifyLessonContextChanged();
        }

        void RefreshVisibilityButton()
        {
            visibilityButton.Interactable = selected != null || hidden.Count > 0;
            visibilityButton.Text = selected == null && hidden.Count > 0 ? "Hiện phần đã ẩn" : "Ẩn phần chọn";
            UpdateHeartPanels();
        }

        void ToggleSelectedVisibility()
        {
            if (Held(model) || carried != null) return;
            if (selected == null)
            {
                if (hidden.Count == 0) return;
                var part = hidden.Pop();
                part.Transform.gameObject.SetActive(true);
                Note.text = "Đã hiện " + part.Label + ".";
                RefreshVisibilityButton();
                return;
            }
            Note.text = "Đã ẩn " + selected.Label + ".";
            SetColor(selected.Renderer, selected.Color);
            selected.Transform.gameObject.SetActive(false);
            hidden.Push(selected);
            selected = null;
            RefreshVisibilityButton();
            NotifyLessonContextChanged();
        }
        public int ActiveOrganIndex => organ;
        public bool LayersSeparated => separated;
        public override int AuraTopic => organ < Files.Length ? 4 + organ : -1;
        public override LessonView CurrentLessonView => organ switch
        {
            0 => LessonView.Body,
            HeartOrgan => separated ? LessonView.HeartSeparated : LessonView.Heart,
            2 => LessonView.Lungs,
            _ => LessonView.Anatomy
        };
        public override string AuraFocus => selected == null ? "" : selected.Label;
        public override Transform AuraModel => model;
        public override bool AuraExecute(string action, int index)
        {
            if (Aura || mrAura || Held(model) || carried != null ||
                (action != "open" && (index != AuraTopic || !BioReady()))) return false;
            if (action == "open" && index >= 4 && index < 10) Show(index-4);
            else if (action == "rotate" && model != null) model.Rotate(Vector3.up,45,Space.Self);
            else if (action == "split" || action == "join") { if (separated != (action == "split")) Separate(); }
            else if (action == "reset") { Recenter(); Show(organ); }
            else return false;
            return true;
        }
    }
}
