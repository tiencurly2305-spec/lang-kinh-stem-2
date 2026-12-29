using System;
using UnityEngine;

namespace CardboardXR.Demos
{
    public sealed partial class MrHome
    {
        Transform gallery;
        int galleryGroupTab;
        float galleryParamValue = 1f;
        bool galleryLayersExploded;
        string galleryQuizFeedback = "";

        static readonly string[] GalleryAssets = {
            "MR01_Phys_TriplePendulum", "MR01_Math_OxyzAxes", "MR01_Math_CubeCrossSection"
        };
        static readonly string[] GalleryNames = { "Ba con lắc", "Hệ trục Oxyz", "Thiết diện lập phương" };
        static readonly string[] GalleryNotes = {
            "Mô hình tham chiếu · ba chiều dài 0,20 m, 0,45 m và 0,80 m.",
            "Ba trục vuông góc cùng đi qua gốc O · xoay để quan sát.",
            "Khối lập phương và một thiết diện lục giác qua tâm."
        };
        static readonly string[] GalleryFormulas = {
            "T = 2π√(L / g)  ·  g ≈ 9,81 m/s²  ·  Chu kì tỉ lệ thuận với √L.",
            "M(x; y; z) ∈ Oxyz  ·  |OM| = √(x² + y² + z²)  ·  i ⊥ j ⊥ k.",
            "Mặt phẳng qua tâm cắt 6 trung điểm tạo lục giác đều cạnh a√2/2."
        };
        static readonly string[] GalleryExercises = {
            "Bài tập: Tăng chiều dài L lên 4 lần thì chu kì T thay đổi thế nào?",
            "Bài tập: Khoảng cách từ M(3; 4; 0) đến gốc tọa độ O bằng bao nhiêu?",
            "Bài tập: Thiết diện đi qua 6 trung điểm cạnh lập phương là hình gì?"
        };
        static readonly string[] GalleryAnswers = {
            "Đáp án: T tăng 2 lần vì T tỉ lệ thuận với √L.",
            "Đáp án: |OM| = √(3² + 4² + 0²) = 5.",
            "Đáp án: Lục giác đều."
        };

        static readonly string[] GeoNames = { "Trái Đất phân lớp", "Núi lửa tầng", "Kiến tạo mảng" };
        static readonly string[] GeoNotes = {
            "Cấu trúc 4 lớp: vỏ Trái Đất, manti, nhân ngoài và nhân trong.",
            "Mặt cắt núi lửa tầng: buồng magma, ống dẫn chính và miệng núi lửa.",
            "Hai mảng kiến tạo hội tụ tạo đới hút chìm và dãy núi lửa."
        };
        static readonly string[] GeoFormulas = {
            "Bán kính trung bình R ≈ 6.371 km · Vỏ: 5–70 km · Manti: ~2.900 km · Nhân: ~3.470 km.",
            "Nhiệt độ magma: 700–1.200 °C · Áp suất khí tích tụ gây phun trào theo ống dẫn.",
            "Tốc độ dịch chuyển mảng kiến tạo: 2–10 cm/năm tại ranh giới hội tụ/phân kì."
        };
        static readonly string[] GeoExercises = {
            "Bài tập: Lớp nào của Trái Đất có trạng thái lỏng tạo từ trường?",
            "Bài tập: Bộ phận nào chứa đá nóng chảy bên dưới núi lửa tầng?",
            "Bài tập: Khi mảng đại dương chìm xuống dưới mảng lục địa gọi là đới gì?"
        };
        static readonly string[] GeoAnswers = {
            "Đáp án: Nhân ngoài (sắt – niken lỏng) tạo từ trường Trái Đất.",
            "Đáp án: Buồng magma.",
            "Đáp án: Đới hút chìm (subduction zone)."
        };

        /// <summary>
        /// QA #24 / #6 fix: verify that a spawned model actually has at least one active, enabled
        /// Renderer with a valid Mesh BEFORE registering an I10ClassroomContent CAST scope.
        /// </summary>
        public static bool HasActiveRenderedMesh(GameObject root)
        {
            if (!root || !root.activeInHierarchy) return false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null) return true;
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) return true;
            }
            return false;
        }

        internal bool HasVerifiedGalleryModel(string expectedScope)
        {
            if (!gallery) return false;
            var content = gallery.GetComponent<I10ClassroomContent>();
            return content != null
                && string.Equals(content.ScopeId, expectedScope, StringComparison.Ordinal)
                && content.VisualRoot != null
                && HasActiveRenderedMesh(content.VisualRoot.gameObject);
        }

        void ShowModelGallery()
        {
            galleryGroupTab = 0;
            galleryParamValue = 1f;
            galleryQuizFeedback = "";
            Page("Mô hình Toán và Vật lý", "Chọn một mô hình để quan sát.");
            for (int i = 0; i < GalleryAssets.Length; i++)
            {
                int index = i;
                Key(GalleryNames[index], (index - 1) * 227, -12, 214, () => ShowGalleryItem(index), true);
            }
            Key("Địa lý 3D", 0, -110, 240, ShowGeographyGallery);
        }

        void ShowGeographyGallery()
        {
            galleryGroupTab = 0;
            galleryLayersExploded = false;
            galleryQuizFeedback = "";
            Page("Địa lý · Mô hình 3D", "Chọn cấu trúc Trái Đất hoặc địa chất để quan sát và trình chiếu.");
            for (int i = 0; i < GeoNames.Length; i++)
            {
                int index = i;
                Key(GeoNames[index], (index - 1) * 227, -12, 214, () => ShowGeographyItem(index), true);
            }
            Key("Về Học tập", 0, -115, 220, Learning);
        }

        void ShowGeographyItem(int index)
        {
            SaveRecentLesson("geography", index);
            OnScreenRouteChanged?.Invoke("K03");
            Page(GeoNames[index], GeoNotes[index], false);
            BuildSubjectGroupTabs(isGeo: true, itemIndex: index);

            // Prefer Grap's multi-part 4-layer Earth prefab for index 0; fall back to URP visual builder.
            GameObject spawned = null;
            if (index == 0)
            {
                var earthPrefab = TryLoadCatalogPrefab?.Invoke("Grap_geo_earth_layers_globe");
                if (earthPrefab) spawned = Instantiate(earthPrefab, transform, false);
            }
            if (!spawned) spawned = BuildGeographyVisual(index);
            if (!HasActiveRenderedMesh(spawned))
            {
                spawned.SetActive(false);
                Destroy(spawned);
                MrUi.Text(page, "Không tải được mô hình Địa lý có hình học hợp lệ.", 0, -55, 620, 36, 19, MrUi.Muted);
                return;
            }

            gallery = spawned.transform;
            gallery.SetParent(transform, false);
            // Place model cleanly ABOVE the panel plane (never in front of the camera blocking UI).
            NormalizeGalleryModel(gallery, 0.30f, window.position + window.up * .46f + window.forward * .12f, window.rotation);

            // Register CAST scope ONLY AFTER verifying active rendered geometry (QA #24 fix).
            var classroom = gallery.gameObject.AddComponent<I10ClassroomContent>();
            classroom.Set("geography", gallery, GeoNames[index]);
            classroom.SetPublicText(GeoNotes[index]);
            BindVirtualModel(gallery);

            if (galleryLayersExploded) ApplySimpleLayerSeparation(gallery, true);
            SetStudyView(LessonView.Geography);
        }

        public static GameObject BuildGeographyVisual(int index)
        {
            var root = new GameObject("GeoModel_" + index);
            var litMat = Resources.Load<Material>("I13/UrpPracticeLit");

            void AddPart(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Color color)
            {
                var p = GameObject.CreatePrimitive(type);
                p.name = name;
                p.transform.SetParent(root.transform, false);
                p.transform.localPosition = pos;
                p.transform.localScale = scale;
                var r = p.GetComponent<Renderer>();
                if (litMat != null) r.sharedMaterial = litMat;
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", color);
                r.SetPropertyBlock(block);
            }

            if (index == 0)
            {
                // Layered Earth cross-section spheres
                AddPart("Earth_Crust", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.24f, new Color(0.18f, 0.56f, 0.85f));
                AddPart("Earth_Mantle", PrimitiveType.Sphere, new Vector3(0.06f, 0.03f, -0.05f), Vector3.one * 0.17f, new Color(0.92f, 0.42f, 0.14f));
                AddPart("Earth_Core", PrimitiveType.Sphere, new Vector3(0.11f, 0.05f, -0.09f), Vector3.one * 0.09f, new Color(1f, 0.85f, 0.24f));
            }
            else if (index == 1)
            {
                // Stratovolcano base + cone + magma conduit
                AddPart("Volcano_Base", PrimitiveType.Cube, new Vector3(0f, -0.06f, 0f), new Vector3(0.30f, 0.05f, 0.26f), new Color(0.45f, 0.36f, 0.28f));
                AddPart("Volcano_Cone", PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0f), new Vector3(0.18f, 0.08f, 0.18f), new Color(0.36f, 0.31f, 0.27f));
                AddPart("Volcano_MagmaConduit", PrimitiveType.Cylinder, new Vector3(0f, 0.03f, -0.05f), new Vector3(0.05f, 0.10f, 0.05f), new Color(0.96f, 0.28f, 0.10f));
            }
            else
            {
                // Tectonic subduction plates
                AddPart("Asthenosphere_Base", PrimitiveType.Cube, new Vector3(0f, -0.07f, 0f), new Vector3(0.34f, 0.05f, 0.20f), new Color(0.84f, 0.32f, 0.14f));
                AddPart("Oceanic_Plate", PrimitiveType.Cube, new Vector3(-0.08f, -0.02f, 0f), new Vector3(0.16f, 0.03f, 0.18f), new Color(0.18f, 0.48f, 0.72f));
                AddPart("Continental_Plate", PrimitiveType.Cube, new Vector3(0.08f, 0.01f, 0f), new Vector3(0.16f, 0.05f, 0.18f), new Color(0.48f, 0.62f, 0.36f));
            }
            return root;
        }

        void ShowGalleryItem(int index)
        {
            SaveRecentLesson("math", index);
            OnScreenRouteChanged?.Invoke(index == 0 ? "V01" : index == 2 ? "T05" : "T01");
            var prefab = I13Prefab.Get(GalleryAssets[index]);
            Page(GalleryNames[index], GalleryNotes[index], false);
            BuildSubjectGroupTabs(isGeo: false, itemIndex: index);
            if (!prefab) return;

            var instance = Instantiate(prefab, transform, false);
            // QA #24 fix: validate active rendered meshes BEFORE registering I10ClassroomContent CAST scope!
            if (!HasActiveRenderedMesh(instance))
            {
                instance.SetActive(false);
                Destroy(instance);
                MrUi.Text(page, "Mô hình rỗng (thiếu hình học hiển thị) · không đăng ký CAST.", 0, -55, 620, 36, 19, MrUi.Muted);
                return;
            }

            gallery = instance.transform;
            NormalizeGalleryModel(gallery, 0.34f, window.position + window.up * .46f + window.forward * .12f, window.rotation);
            var classroom = gallery.gameObject.AddComponent<I10ClassroomContent>();
            classroom.Set(index == 0 ? "physics" : "math", gallery, GalleryNames[index]);
            classroom.SetPublicText(GalleryNotes[index]);
            BindVirtualModel(gallery);
            if (index != 0) SetStudyView(index == 1 ? LessonView.MathAxes : LessonView.MathCubeSection);
        }

        void BuildSubjectGroupTabs(bool isGeo, int itemIndex)
        {
            void Refresh()
            {
                if (isGeo) ShowGeographyItem(itemIndex);
                else ShowGalleryItem(itemIndex);
            }

            // Progressive disclosure: 4 clean subject groups (Models | Formula | Simulation | Exercises), 1 active at a time.
            Key("Mô hình", -264, 24, 166, () => { galleryGroupTab = 0; Refresh(); }, primary: galleryGroupTab == 0);
            Key("Công thức", -88, 24, 166, () => { galleryGroupTab = 1; Refresh(); }, primary: galleryGroupTab == 1);
            Key("Mô phỏng", 88, 24, 166, () => { galleryGroupTab = 2; Refresh(); }, primary: galleryGroupTab == 2);
            Key("Bài tập", 264, 24, 166, () => { galleryGroupTab = 3; Refresh(); }, primary: galleryGroupTab == 3);

            if (galleryGroupTab == 0)
            {
                Key("Xoay 45°", -185, -48, 175, () => { if (gallery) gallery.Rotate(Vector3.up, 45f, Space.Self); });
                Key("CAST", 0, -48, 150, Cast);
                Key("AURA", 185, -48, 150, () => OpenAuraStudyRoom(isGeo ? "geography" :
                    itemIndex == 0 ? "physics" : "math"));
            }
            else if (galleryGroupTab == 1)
            {
                string formula = isGeo ? GeoFormulas[itemIndex] : GalleryFormulas[itemIndex];
                MrUi.Text(page, formula, 0, -48, 690, 62, 20, MrUi.Cyan);
            }
            else if (galleryGroupTab == 2)
            {
                if (isGeo)
                {
                    Key(galleryLayersExploded ? "Gộp lớp cấu trúc" : "Tách lớp cấu trúc", -150, -48, 260, () => {
                        galleryLayersExploded = !galleryLayersExploded;
                        if (gallery) ApplySimpleLayerSeparation(gallery, galleryLayersExploded);
                        Refresh();
                    }, true);
                    Key("Xoay trục 30°", 160, -48, 220, () => { if (gallery) gallery.Rotate(Vector3.up, 30f, Space.Self); });
                }
                else
                {
                    string paramDesc = itemIndex == 0
                        ? $"Chiều dài L = {galleryParamValue:F2} m · T = {2f * Mathf.PI * Mathf.Sqrt(galleryParamValue / 9.81f):F2} s"
                        : $"Hệ số tỉ lệ k = {galleryParamValue:F2}";
                    MrUi.Text(page, paramDesc, 0, -24, 660, 32, 19, MrUi.Cyan);
                    Key("Giảm (-0.2)", -180, -68, 170, () => {
                        galleryParamValue = Mathf.Clamp(galleryParamValue - 0.2f, 0.4f, 2.0f);
                        if (gallery) gallery.localScale *= 0.92f;
                        Refresh();
                    });
                    Key("Đặt lại (1.0)", 0, -68, 170, () => { galleryParamValue = 1.0f; Refresh(); });
                    Key("Tăng (+0.2)", 180, -68, 170, () => {
                        galleryParamValue = Mathf.Clamp(galleryParamValue + 0.2f, 0.4f, 2.0f);
                        if (gallery) gallery.localScale *= 1.08f;
                        Refresh();
                    });
                }
            }
            else
            {
                string q = isGeo ? GeoExercises[itemIndex] : GalleryExercises[itemIndex];
                string a = isGeo ? GeoAnswers[itemIndex] : GalleryAnswers[itemIndex];
                MrUi.Text(page, string.IsNullOrEmpty(galleryQuizFeedback) ? q : galleryQuizFeedback, 0, -26, 690, 48, 18, MrUi.White);
                Key("Xem đáp án", 0, -76, 210, () => { galleryQuizFeedback = a; Refresh(); }, true);
            }

            Key(isGeo ? "Các mô hình Địa lý" : "Các mô hình", -205, -138, 220, isGeo ? (UnityEngine.Events.UnityAction)ShowGeographyGallery : ShowModelGallery);
            Key("Về Học tập", 205, -138, 220, Learning);
        }

        static void BindVirtualModel(Transform root)
        {
            root.gameObject.AddComponent<I10HandTarget>().AllowDepthMotion = true;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!renderer.enabled || renderer.GetComponent<Collider>() ||
                    !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                var bounds = renderer.localBounds;
                if (bounds.size.sqrMagnitude <= 0) continue;
                var box = renderer.gameObject.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;
            }
        }

        static void NormalizeGalleryModel(Transform model, float targetExtent, Vector3 worldPos, Quaternion worldRot)
        {
            // If a Grap LOD prefab has both LOD0 & LOD1 children active, disable LODGroup so
            // ForceLOD(0)/near distance never blanks all renderers when showing mobile LOD1.
            var lod0 = model.Find("LOD0");
            var lod1 = model.Find("LOD1");
            if (lod0 && lod1)
            {
                if (model.TryGetComponent<LODGroup>(out var lodGroup)) lodGroup.enabled = false;
                lod0.gameObject.SetActive(false);
                lod1.gameObject.SetActive(true);
            }
            model.localScale = Vector3.one;
            model.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var meshes = model.GetComponentsInChildren<Renderer>(false);
            if (meshes.Length == 0) return;
            var bounds = meshes[0].bounds;
            foreach (var r in meshes) bounds.Encapsulate(r.bounds);
            float diag = Mathf.Max(0.01f, bounds.size.magnitude);
            float scale = Mathf.Clamp(targetExtent / diag, 0.0005f, 10f);
            model.localScale = Vector3.one * scale;
            // Recompute center after exact scaling so placement never drifts into the camera.
            var scaledBounds = meshes[0].bounds;
            foreach (var r in meshes) scaledBounds.Encapsulate(r.bounds);
            var localCenter = model.InverseTransformPoint(scaledBounds.center);
            model.rotation = worldRot;
            model.position = worldPos - model.TransformVector(localCenter);
        }

        static void ApplySimpleLayerSeparation(Transform root, bool explode)
        {
            var children = root.GetComponentsInChildren<Renderer>(false);
            if (children.Length <= 1) return;
            for (int i = 0; i < children.Length; i++)
            {
                var t = children[i].transform;
                Vector3 dir = (i % 2 == 0 ? Vector3.right : Vector3.left) * 0.04f + Vector3.up * (i * 0.012f);
                t.localPosition += explode ? dir : -dir;
            }
        }

        void ClearGallery()
        {
            if (!gallery) return;
            gallery.gameObject.SetActive(false);
            Destroy(gallery.gameObject);
            gallery = null;
        }
    }
}
