using System;
using UnityEngine;

namespace CardboardXR.Demos
{
    public sealed partial class MrHome
    {
        // Core cannot reference Gemini. The live shell owns exactly one evaluator.
        public static Func<Vector4,Vector4> SetGraph;
        public static Func<float,float> EvaluateGraph, PendulumPeriod;
        public static Func<float,float,Vector2> WaveArrival;
        float GraphValue(float x) => EvaluateGraph?.Invoke(x) ?? mathParamA*x*x + mathParamB*x + mathParamC;
        void PublishGallery(int index)
        {
            if(index>=1 && index<=3)
                SetStudyView(index==2 ? LessonView.MathCubeSection : LessonView.MathAxes);
            string id=index switch {
                0 => galleryGroupTab==2 ? "V02" : "V01", 1 => "T01", 2 => "T05",
                3 => galleryGroupTab==2 ? (graphTransform ? "T03" : "T04") : "T02",
                5 => "V03", _ => "H04"
            };
            SyncStudyModel(false);
            OnScreenRouteChanged?.Invoke(id);
        }
        // Explicit integration point for the optional owner branch. Keep the candidate compilable.
        partial void SyncStudyModel(bool reset);
        Transform lastStudyRoot;
        Vector3 lastStudyValues;
        partial void SyncStudyModel(bool reset)
        {
            if(!gallery || galleryActiveItem<0)return;
            int i=galleryActiveItem;
            string subject=galleryActiveIsGeo?"geography":i>=1 && i<=3?"math":"physics";
            var linked=I10StudyModel.Bind(gallery,subject,i);
            if(!linked)return;
            linked.SetSimulationVisible(galleryGroupTab == 2);
            if(reset)linked.ResetPose();
            if(subject=="math" && i!=3 || galleryActiveIsGeo && i!=2)return;
            var values=galleryActiveIsGeo?new Vector3(geoSeismicDistanceKm,geoHypocenterDepthKm,0):
                subject=="math"?new Vector3(mathParamA,mathParamB,mathParamC):new Vector3(galleryParamValue,0,0);
            if(!reset && lastStudyRoot==gallery && lastStudyValues==values)return;
            lastStudyRoot=gallery;lastStudyValues=values;
            linked.Parameters(values.x,values.y,values.z);
            if(subject=="math")UpdateFunctionGraphCurve(gallery.Find("ParabolaCurve")?.GetComponent<LineRenderer>());
        }
        bool graphTransform;
        Transform gallery;
        int galleryGroupTab;
        int galleryActiveItem = -1;
        bool galleryActiveIsGeo;
        float galleryParamValue = 1f;
        float mathParamA = 1f;
        float mathParamB = 0f;
        float mathParamC = 0f;
        float mathGraphZoom = 1f;
        float geoSeismicDistanceKm = 60f;
        float geoHypocenterDepthKm = 15f;
        bool galleryLayersExploded;
        string galleryQuizFeedback = "";

        static readonly string[] GalleryAssets = {
            "MR01_Phys_TriplePendulum",
            "MR01_Math_OxyzAxes",
            "MR01_Math_CubeCrossSection",
            "MR01_Math_FunctionGraph",
            "Grap_phys_optics_bench_lenses_prism",
            "Grap_phys_transformer_separable_coils",
            "Grap_phys_dc_motor_separable"
        };
        static readonly string[] GalleryNames = {
            "Ba con lắc",
            "Hệ trục Oxyz",
            "Thiết diện lập phương",
            "Đồ thị hàm số",
            "Quang học: Thấu kính",
            "Máy biến áp 3D",
            "Động cơ điện DC"
        };
        static readonly string[] GalleryNotes = {
            "Mô hình tham chiếu · ba chiều dài 0,20 m, 0,45 m và 0,80 m.",
            "Ba trục vuông góc cùng đi qua gốc O · xoay để quan sát.",
            "Khối lập phương và một thiết diện lục giác qua tâm.",
            "Đồ thị parabol y = ax² + bx + c có trục tọa độ, chia độ và đọc giá trị thực.",
            "Bàn quang học với thấu kính hội tụ/phân kì và lăng kính tán sắc có tiêu cự thực.",
            "Máy biến áp lõi thép kĩ thuật điện tách rời cuộn sơ cấp N₁ và thứ cấp N₂.",
            "Động cơ điện một chiều DC tách rời stato nam châm, rôto khung dây và cổ góp."
        };
        static readonly string[] GalleryFormulas = {
            "T = 2π√(L / g)  ·  g ≈ 9,81 m/s²  ·  Chu kì tỉ lệ thuận với √L.",
            "M(x; y; z) ∈ Oxyz  ·  |OM| = √(x² + y² + z²)  ·  i ⊥ j ⊥ k.",
            "Mặt phẳng qua tâm cắt 6 trung điểm tạo lục giác đều cạnh a√2/2.",
            "y = ax² + bx + c · Đỉnh I(-b/2a; -Δ/4a) · Không nén giá trị y (VD: y = 5x² → x=1: y=5; x=2: y=20).",
            "1/f = 1/d + 1/d'  ·  Độ tụ D = 1/f (dp)  ·  Số phóng đại k = −d'/d.",
            "U₁ / U₂ = N₁ / N₂  ·  Máy hạ áp khi N₂ < N₁, tăng áp khi N₂ > N₁.",
            "Lực từ F = B·I·l·sinθ  ·  Mômen ngẫu lực từ cực đại M = N·B·I·S (N·m)."
        };
        static readonly string[] GalleryExercises = {
            "Bài tập: Tăng chiều dài L lên 4 lần thì chu kì T thay đổi thế nào?",
            "Bài tập: Khoảng cách từ M(3; 4; 0) đến gốc tọa độ O bằng bao nhiêu?",
            "Bài tập: Thiết diện đi qua 6 trung điểm cạnh lập phương là hình gì?",
            "Bài tập: Với hàm số y = 5x², tính giá trị y tại x = 1 và x = 2.",
            "Bài tập: Vật đặt cách thấu kính hội tụ f = 15 cm một đoạn d = 30 cm cho ảnh ở đâu?",
            "Bài tập: Máy biến áp có U₁ = 220 V, N₁ = 500 vòng, N₂ = 250 vòng thì U₂ bằng bao nhiêu?",
            "Bài tập: Bộ phận nào giúp đổi chiều dòng điện trong khung dây động cơ DC mỗi nửa vòng quay?"
        };
        static readonly string[] GalleryAnswers = {
            "Đáp án: T tăng 2 lần vì T tỉ lệ thuận với √L.",
            "Đáp án: |OM| = √(3² + 4² + 0²) = 5.",
            "Đáp án: Lục giác đều.",
            "Đáp án: Tại x = 1 → y = 5; tại x = 2 → y = 20.",
            "Đáp án: d' = d·f/(d − f) = 30·15/15 = 30 cm (ảnh thật, ngược chiều, cao bằng vật).",
            "Đáp án: U₂ = U₁·(N₂/N₁) = 220·(250/500) = 110 V.",
            "Đáp án: Cổ góp điện và cặp chổi quét."
        };

        static readonly string[] GeoPrefabKeys = {
            "Grap_geo_solar_system_orrery_separable",
            "Grap_geo_earth_layers_globe",
            "Grap_geo_tectonic_subduction_plates",
            "Grap_geo_stratovolcano_cross_section",
            "Grap_geo_geological_strata_layers_separable"
        };
        static readonly string[] GeoNames = {
            "Hệ Mặt Trời", "Địa cầu phân lớp", "Động đất & Kiến tạo", "Núi lửa tầng", "Địa tầng & Lớp đất"
        };
        static readonly string[] GeoNotes = {
            "Không gian vũ trụ và Hệ Mặt Trời: 8 hành tinh quay quanh Mặt Trời theo quỹ đạo.",
            "Cấu trúc 4 lớp Trái Đất: vỏ, manti, nhân ngoài và nhân trong · xoay và tách lớp.",
            "Kiến tạo mảng hội tụ & mô phỏng động đất: tâm chấn, chấn tiêu, sóng P và sóng S.",
            "Mặt cắt núi lửa tầng: buồng magma, ống dẫn chính và miệng núi lửa.",
            "Các lớp đất và địa tầng trầm tích phân lớp theo niên đại địa chất."
        };
        static readonly string[] GeoFormulas = {
            "1 AU ≈ 149,6 triệu km · Định luật Kepler III: T² tỉ lệ thuận với a³.",
            "Bán kính trung bình R ≈ 6.371 km · Vỏ: 5–70 km · Manti: ~2.900 km · Nhân: ~3.470 km.",
            "Sóng P (dọc): v_P ≈ 6,0 km/s · Sóng S (ngang): v_S ≈ 3,5 km/s · Chênh lệch Δt = d(1/v_S − 1/v_P).",
            "Nhiệt độ magma: 700–1.200 °C · Áp suất khí tích tụ gây phun trào theo ống dẫn.",
            "Nguyên lí chồng lớp: lớp địa tầng nằm dưới có tuổi cổ hơn lớp nằm trên khi chưa bị đảo lộn."
        };
        static readonly string[] GeoExercises = {
            "Bài tập: Hành tinh nào nằm gần Mặt Trời nhất và hành tinh nào lớn nhất Hệ Mặt Trời?",
            "Bài tập: Lớp nào của Trái Đất ở trạng thái lỏng tạo nên từ trường?",
            "Bài tập: Sóng P và sóng S sóng nào truyền đến trạm địa chấn trước?",
            "Bài tập: Bộ phận nào chứa đá nóng chảy nằm bên dưới núi lửa tầng?",
            "Bài tập: Trong mặt cắt địa tầng bình thường, lớp nằm sâu nhất có tuổi trẻ hay cổ hơn?"
        };
        static readonly string[] GeoAnswers = {
            "Đáp án: Sao Thủy gần Mặt Trời nhất; Sao Mộc lớn nhất Hệ Mặt Trời.",
            "Đáp án: Nhân ngoài (sắt – niken lỏng) tạo từ trường Trái Đất.",
            "Đáp án: Sóng P (6,0 km/s) truyền nhanh hơn nên đến trước sóng S (3,5 km/s).",
            "Đáp án: Buồng magma.",
            "Đáp án: Cổ hơn (theo nguyên lí chồng lớp địa tầng)."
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
                if (r is LineRenderer lr && lr.positionCount >= 2) return true;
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
            VisitNavigation("gallery", ShowModelGallery);
            galleryGroupTab = 0;
            galleryActiveItem = -1;
            galleryParamValue = 1f;
            galleryQuizFeedback = "";
            Page("Toán học & Vật lý · Mô hình và Đồ thị", "Chọn mô hình 3D tham số thực hoặc mở trực tiếp đồ thị hàm số.");
            Key(GalleryNames[3], -232, 22, 212, () => ShowGalleryItem(3), true);
            Key(GalleryNames[1], 0, 22, 212, () => ShowGalleryItem(1));
            Key(GalleryNames[2], 232, 22, 212, () => ShowGalleryItem(2));
            Key(GalleryNames[0], -255, -46, 158, () => ShowGalleryItem(0));
            Key(GalleryNames[4], -85, -46, 158, () => ShowGalleryItem(4));
            Key(GalleryNames[5], 85, -46, 158, () => ShowGalleryItem(5));
            Key(GalleryNames[6], 255, -46, 158, () => ShowGalleryItem(6));
            Key("Địa lý 3D (5 mô hình)", -150, -124, 270, ShowGeographyGallery);
            Key("Về Học tập", 150, -124, 220, Learning);
        }

        void ShowGeographyGallery()
        {
            VisitNavigation("geography", ShowGeographyGallery);
            galleryGroupTab = 0;
            galleryActiveItem = -1;
            galleryLayersExploded = false;
            galleryQuizFeedback = "";
            Page("Địa lý · 5 Mô hình 3D", "Chọn Hệ Mặt Trời, Địa cầu, Động đất, Núi lửa hoặc Địa tầng.");
            Key(GeoNames[0], -230, 14, 214, () => ShowGeographyItem(0), true);
            Key(GeoNames[1], 0, 14, 214, () => ShowGeographyItem(1), true);
            Key(GeoNames[2], 230, 14, 214, () => ShowGeographyItem(2), true);
            Key(GeoNames[3], -145, -56, 260, () => ShowGeographyItem(3));
            Key(GeoNames[4], 145, -56, 260, () => ShowGeographyItem(4));
            Key("Về Học tập", 0, -128, 220, Learning);
        }

        void ShowGeographyItem(int index, bool preserveModelPose = false)
        {
            VisitNavigation("geography-item:" + index, () => ShowGeographyItem(index, preserveModelPose: true));
            index = Mathf.Clamp(index, 0, GeoNames.Length - 1);
            SaveRecentLesson("geography", index);
            if(!preserveModelPose){galleryQuizFeedback="";galleryGroupTab=0;galleryLayersExploded=false;}


            Transform retainedModel = null;
            if (preserveModelPose && gallery && galleryActiveIsGeo && galleryActiveItem == index)
            {
                retainedModel = gallery;
                gallery = null; // Prevent Clear() inside Page() from destroying the active 3D model!
            }

            var retainedWindowPose = retainedModel && window ? new Pose(window.position,window.rotation) : (Pose?)null;
            Page(GeoNames[index], GeoNotes[index], false);
            if (retainedWindowPose.HasValue) window.SetPositionAndRotation(retainedWindowPose.Value.position,retainedWindowPose.Value.rotation);
            else Position(window,1.55f,-7f);
            BuildSubjectGroupTabs(isGeo: true, itemIndex: index);

            if (retainedModel != null)
            {
                gallery = retainedModel;
                SetStudyView(LessonView.Geography); SyncStudyModel(false); OnScreenRouteChanged?.Invoke("K03");
                return;
            }

            GameObject spawned = null;
            string prefabKey = GeoPrefabKeys[index];
            var grapPrefab = TryLoadCatalogPrefab?.Invoke(prefabKey) ?? I13Prefab.Get(prefabKey);
            if (grapPrefab) spawned = Instantiate(grapPrefab, transform, false);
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
            galleryActiveIsGeo = true;
            galleryActiveItem = index;
            NormalizeGalleryModel(gallery, 0.32f, window.position + window.up * .39f - window.forward * .06f, window.rotation);

            var classroom = gallery.gameObject.AddComponent<I10ClassroomContent>();
            classroom.Set("geography", gallery, GeoNames[index]);
            classroom.PermitCatalogMaps(grapPrefab);
            classroom.SetPublicText(GeoNotes[index]);
            BindVirtualModel(gallery);

            if (galleryLayersExploded) ApplySimpleLayerSeparation(gallery, true);
            SetStudyView(LessonView.Geography); SyncStudyModel(false); OnScreenRouteChanged?.Invoke("K03");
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
                // Solar system fallback: Sun + inner & outer planets
                AddPart("Sun", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.14f, new Color(1f, 0.78f, 0.15f));
                AddPart("Earth_Orbit", PrimitiveType.Sphere, new Vector3(0.14f, 0f, 0.04f), Vector3.one * 0.045f, new Color(0.18f, 0.56f, 0.85f));
                AddPart("Jupiter_Orbit", PrimitiveType.Sphere, new Vector3(-0.22f, 0f, -0.06f), Vector3.one * 0.075f, new Color(0.85f, 0.62f, 0.42f));
            }
            else if (index == 1)
            {
                // Layered Earth cross-section spheres
                AddPart("Earth_Crust", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.24f, new Color(0.18f, 0.56f, 0.85f));
                AddPart("Earth_Mantle", PrimitiveType.Sphere, new Vector3(0.06f, 0.03f, -0.05f), Vector3.one * 0.17f, new Color(0.92f, 0.42f, 0.14f));
                AddPart("Earth_Core", PrimitiveType.Sphere, new Vector3(0.11f, 0.05f, -0.09f), Vector3.one * 0.09f, new Color(1f, 0.85f, 0.24f));
            }
            else if (index == 2)
            {
                // Tectonic subduction plates + hypocenter/epicenter
                AddPart("Asthenosphere_Base", PrimitiveType.Cube, new Vector3(0f, -0.07f, 0f), new Vector3(0.34f, 0.05f, 0.20f), new Color(0.84f, 0.32f, 0.14f));
                AddPart("Oceanic_Plate", PrimitiveType.Cube, new Vector3(-0.08f, -0.02f, 0f), new Vector3(0.16f, 0.03f, 0.18f), new Color(0.18f, 0.48f, 0.72f));
                AddPart("Continental_Plate", PrimitiveType.Cube, new Vector3(0.08f, 0.01f, 0f), new Vector3(0.16f, 0.05f, 0.18f), new Color(0.48f, 0.62f, 0.36f));
                AddPart("Hypocenter", PrimitiveType.Sphere, new Vector3(0f, -0.04f, 0f), Vector3.one * 0.035f, new Color(1f, 0.22f, 0.15f));
            }
            else if (index == 3)
            {
                // Stratovolcano base + cone + magma conduit
                AddPart("Volcano_Base", PrimitiveType.Cube, new Vector3(0f, -0.06f, 0f), new Vector3(0.30f, 0.05f, 0.26f), new Color(0.45f, 0.36f, 0.28f));
                AddPart("Volcano_Cone", PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0f), new Vector3(0.18f, 0.08f, 0.18f), new Color(0.36f, 0.31f, 0.27f));
                AddPart("Volcano_MagmaConduit", PrimitiveType.Cylinder, new Vector3(0f, 0.03f, -0.05f), new Vector3(0.05f, 0.10f, 0.05f), new Color(0.96f, 0.28f, 0.10f));
            }
            else
            {
                // Geological strata layers
                AddPart("Strata_Topsoil", PrimitiveType.Cube, new Vector3(0f, 0.06f, 0f), new Vector3(0.28f, 0.03f, 0.20f), new Color(0.36f, 0.56f, 0.28f));
                AddPart("Strata_Sandstone", PrimitiveType.Cube, new Vector3(0f, 0.02f, 0f), new Vector3(0.28f, 0.04f, 0.20f), new Color(0.82f, 0.68f, 0.42f));
                AddPart("Strata_Limestone", PrimitiveType.Cube, new Vector3(0f, -0.03f, 0f), new Vector3(0.28f, 0.04f, 0.20f), new Color(0.68f, 0.70f, 0.66f));
                AddPart("Strata_Bedrock", PrimitiveType.Cube, new Vector3(0f, -0.08f, 0f), new Vector3(0.28f, 0.05f, 0.20f), new Color(0.38f, 0.38f, 0.42f));
            }
            return root;
        }

        GameObject BuildFunctionGraphVisual()
        {
            var root = new GameObject("MathFunctionGraph");
            var litMat = Resources.Load<Material>("I13/UrpPracticeLit");

            void AddBar(string name, Vector3 pos, Vector3 scale, Color color)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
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

            // Coordinate axes Ox, Oy + tick marks
            AddBar("Axis_Ox", Vector3.zero, new Vector3(0.56f, 0.008f, 0.008f), Color.white);
            AddBar("Axis_Oy", Vector3.zero, new Vector3(0.008f, 0.48f, 0.008f), Color.white);
            for (int tick = -2; tick <= 2; tick++)
            {
                if (tick == 0) continue;
                AddBar("TickX_" + tick, new Vector3(tick * 0.12f, 0f, 0f), new Vector3(0.006f, 0.025f, 0.006f), MrUi.Muted);
                AddBar("TickY_" + tick, new Vector3(0f, tick * 0.10f, 0f), new Vector3(0.025f, 0.006f, 0.006f), MrUi.Muted);
            }

            // Exact un-clamped parabola curve with proportional vertical auto-scaling
            var curveObj = new GameObject("ParabolaCurve");
            curveObj.transform.SetParent(root.transform, false);
            var lr = curveObj.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.widthMultiplier = 0.014f;
            if (litMat != null) lr.sharedMaterial = litMat;
            lr.startColor = MrUi.Cyan;
            lr.endColor = MrUi.Cyan;
            UpdateFunctionGraphCurve(lr);
            return root;
        }

        void UpdateFunctionGraphCurve(LineRenderer lr)
        {
            if (!lr) return;
            const int samples = 49;
            float maxAbsY = 1f;
            var exact = new Vector2[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / (samples - 1);
                float x = Mathf.Lerp(-2f, 2f, t);
                float y = GraphValue(x);
                exact[i] = new Vector2(x, y);
                maxAbsY = Mathf.Max(maxAbsY, Mathf.Abs(y));
            }
            lr.positionCount = samples;
            float zoom = Mathf.Clamp(mathGraphZoom, 0.5f, 2.5f);
            for (int i = 0; i < samples; i++)
            {
                float nx = (exact[i].x / 2f) * 0.25f * zoom;
                float ny = (exact[i].y / maxAbsY) * 0.21f * zoom;
                lr.SetPosition(i, new Vector3(nx, ny, -0.004f));
            }
        }

        void ShowGalleryItem(int index, bool preserveModelPose = false)
        {
            VisitNavigation("gallery-item:" + index, () => ShowGalleryItem(index, preserveModelPose: true));
            index = Mathf.Clamp(index, 0, GalleryAssets.Length - 1);
            SaveRecentLesson("math", index);
            if(!preserveModelPose) { graphTransform=false; galleryParamValue=1f;galleryQuizFeedback="";galleryGroupTab=0; }
            if(index==3 && SetGraph!=null)
            {
                var graph=SetGraph(new Vector4(mathParamA,mathParamB,mathParamC,mathGraphZoom));
                mathParamA=graph.x; mathParamB=graph.y; mathParamC=graph.z; mathGraphZoom=graph.w;
            }

            Transform retainedModel = null;
            if (preserveModelPose && gallery && !galleryActiveIsGeo && galleryActiveItem == index)
            {
                retainedModel = gallery;
                gallery = null; // Preserve existing 3D pose/rotation/scale across tab switches!
            }

            var retainedWindowPose = retainedModel && window ? new Pose(window.position,window.rotation) : (Pose?)null;
            Page(GalleryNames[index], GalleryNotes[index], false);
            if (retainedWindowPose.HasValue) window.SetPositionAndRotation(retainedWindowPose.Value.position,retainedWindowPose.Value.rotation);
            else Position(window,1.55f,-7f);
            BuildSubjectGroupTabs(isGeo: false, itemIndex: index);

            if (retainedModel != null)
            {
                gallery = retainedModel;
                if (index == 3)
                {
                    var lr = gallery.Find("ParabolaCurve")?.GetComponent<LineRenderer>();
                    UpdateFunctionGraphCurve(lr);
                }
                PublishGallery(index);
                return;
            }

            GameObject instance, catalogAsset=null;
            if (index == 3)
            {
                instance = BuildFunctionGraphVisual();
                instance.transform.SetParent(transform, false);
            }
            else
            {
                string assetKey = GalleryAssets[index];
                var prefab = TryLoadCatalogPrefab?.Invoke(assetKey) ?? I13Prefab.Get(assetKey);
                if (!prefab)
                {
                    MrUi.Text(page,"Thiếu mô hình · hãy chọn bài khác.",0,-115,620,34,18,MrUi.Muted);
                    return;
                }
                catalogAsset=prefab;
                instance = Instantiate(prefab, transform, false);
            }

            // QA #24 fix: validate active rendered meshes BEFORE registering I10ClassroomContent CAST scope!
            if (!HasActiveRenderedMesh(instance))
            {
                instance.SetActive(false);
                Destroy(instance);
                MrUi.Text(page, "Mô hình rỗng (thiếu hình học hiển thị) · không đăng ký CAST.", 0, -55, 620, 36, 19, MrUi.Muted);
                return;
            }

            gallery = instance.transform;
            galleryActiveIsGeo = false;
            galleryActiveItem = index;
            bool isMath = index >= 1 && index <= 3;
            NormalizeGalleryModel(gallery, index == 3 ? 0.42f : 0.34f, window.position + window.up * .39f - window.forward * .06f, window.rotation);
            var classroom = gallery.gameObject.AddComponent<I10ClassroomContent>();
            classroom.Set(isMath ? "math" : "physics", gallery, GalleryNames[index]);
            classroom.PermitCatalogMaps(catalogAsset);
            classroom.SetPublicText(GalleryNotes[index]);
            BindVirtualModel(gallery);
            PublishGallery(index);
        }

        void BuildSubjectGroupTabs(bool isGeo, int itemIndex)
        {
            void GalleryControl(string label, float x, float y, float width, UnityEngine.Events.UnityAction action, bool primary = false)
                => MrUi.Button(page,label,x,y,width,action,primary,height:40);

            void RefreshPreservePose()
            {
                if (isGeo) ShowGeographyItem(itemIndex, preserveModelPose: true);
                else ShowGalleryItem(itemIndex, preserveModelPose: true);
            }

            // Progressive disclosure: 4 clean subject groups (Mô hình | Công thức | Mô phỏng | Bài tập), 1 active at a time.
            Key("Mô hình", -264, 24, 166, () => { galleryGroupTab = 0; RefreshPreservePose(); }, primary: galleryGroupTab == 0);
            Key("Công thức", -88, 24, 166, () => { galleryGroupTab = 1; RefreshPreservePose(); }, primary: galleryGroupTab == 1);
            Key("Mô phỏng", 88, 24, 166, () => { galleryGroupTab = 2; if (!isGeo && itemIndex == 3) graphTransform = true; RefreshPreservePose(); }, primary: galleryGroupTab == 2);
            Key("Bài tập", 264, 24, 166, () => { galleryGroupTab = 3; RefreshPreservePose(); }, primary: galleryGroupTab == 3);

            if (galleryGroupTab == 0)
            {
                Key("Xoay 45°", 0, -48, 175, () => { if (gallery) gallery.Rotate(Vector3.up, 45f, Space.Self); });
            }
            else if (galleryGroupTab == 1)
            {
                string formula = isGeo ? GeoFormulas[itemIndex] : GalleryFormulas[itemIndex];
                MrUi.Text(page, formula, 0, -48, 690, 62, 19, MrUi.Cyan);
            }
            else if (galleryGroupTab == 2)
            {
                if (isGeo && itemIndex == 2)
                {
                    // Earthquake P/S wave telemetry simulation
                    float hypoDist = Mathf.Sqrt(geoSeismicDistanceKm * geoSeismicDistanceKm + geoHypocenterDepthKm * geoHypocenterDepthKm);
                    float tp = hypoDist / 6.0f;
                    float ts = hypoDist / 3.5f;
                    if(WaveArrival!=null)
                    {
                        var arrival=WaveArrival(geoSeismicDistanceKm,geoHypocenterDepthKm);
                        tp=arrival.x; ts=arrival.y;
                    }
                    MrUi.Text(page,
                        $"Tâm chấn: {geoSeismicDistanceKm:F0} km · Chấn tiêu sâu: {geoHypocenterDepthKm:F0} km · Sóng P: {tp:F1} s · Sóng S: {ts:F1} s (Δt = {ts - tp:F1} s)",
                        0, -24, 700, 36, 17, MrUi.Cyan);
                    Key("Gần hơn (-20 km)", -215, -72, 195, () => { geoSeismicDistanceKm = Mathf.Max(20f, geoSeismicDistanceKm - 20f); RefreshPreservePose(); });
                    Key(galleryLayersExploded ? "Gộp mảng" : "Tách mảng", 0, -72, 175, () => {
                        galleryLayersExploded = !galleryLayersExploded;
                        if (gallery) ApplySimpleLayerSeparation(gallery, galleryLayersExploded);
                        RefreshPreservePose();
                    }, true);
                    Key("Xa hơn (+20 km)", 215, -72, 195, () => { geoSeismicDistanceKm = Mathf.Min(300f, geoSeismicDistanceKm + 20f); RefreshPreservePose(); });
                }
                else if (isGeo)
                {
                    Key(galleryLayersExploded ? "Gộp lớp cấu trúc" : "Tách lớp cấu trúc", -180, -48, 230, () => {
                        galleryLayersExploded = !galleryLayersExploded;
                        if (gallery) ApplySimpleLayerSeparation(gallery, galleryLayersExploded);
                        RefreshPreservePose();
                    }, true);
                    Key("Phóng to", 40, -48, 145, () => { if (gallery) gallery.localScale *= 1.12f; });
                    Key("Xoay 30°", 215, -48, 155, () => { if (gallery) gallery.Rotate(Vector3.up, 30f, Space.Self); });
                }
                else if (itemIndex == 3)
                {
                    // Interactive Function Graph y = ax^2 + bx + c matching T02_DoThiParabol (a, b, c + vertex I + x=1, x=2 readout)
                    float y1 = GraphValue(1f);
                    float y2 = GraphValue(2f);
                    string vertexStr = Mathf.Abs(mathParamA) > 1e-4f
                        ? $"Đỉnh I({-mathParamB / (2f * mathParamA):F1}; {mathParamC - (mathParamB * mathParamB) / (4f * mathParamA):F1})"
                        : "Đường thẳng";
                    MrUi.Text(page, $"y = {mathParamA:F1}x² + {mathParamB:F1}x + {mathParamC:F1} · {vertexStr} · x=1→{y1:F1}; x=2→{y2:F1}",
                        0, -15, 710, 22, 17, MrUi.Cyan);
                    GalleryControl("a±1", -261, -49, 150, () => { graphTransform=false; mathParamA = mathParamA >= 5f ? -2f : mathParamA + 1f; RefreshPreservePose(); });
                    GalleryControl("b±1", -87, -48, 150, () => { graphTransform=false; mathParamB = mathParamB >= 4f ? -4f : mathParamB + 1f; RefreshPreservePose(); });
                    GalleryControl("c±1", 87, -48, 150, () => { graphTransform=false; mathParamC = mathParamC >= 4f ? -4f : mathParamC + 1f; RefreshPreservePose(); });
                    GalleryControl("y = 5x²", 261, -48, 150, () => { graphTransform=false; mathParamA = 5f; mathParamB = 0f; mathParamC = 0f; RefreshPreservePose(); }, true);
                    GalleryControl("Phóng/Thu", -105, -96, 185, () => { graphTransform=true; mathGraphZoom = mathGraphZoom >= 1.8f ? 0.8f : mathGraphZoom + 0.25f; RefreshPreservePose(); });
                    GalleryControl("Đặt lại", 105, -96, 185, () => {
                        graphTransform=false; mathParamA = 1f; mathParamB = 0f; mathParamC = 0f; mathGraphZoom = 1f;
                        if (gallery) {gallery.rotation=window.rotation;SyncStudyModel(true);}
                        RefreshPreservePose();
                    });
                }
                else
                {
                    string paramDesc = itemIndex==0 && PendulumPeriod!=null
                        ? $"Chiều dài L = {galleryParamValue:F2} m · Chu kỳ T = {PendulumPeriod(galleryParamValue):F2} s"
                        : ComputeParametricPhysicsReadout(itemIndex, galleryParamValue);
                    MrUi.Text(page, paramDesc, 0, -24, 690, 34, 18, MrUi.Cyan);
                    void SetParameter(float value)
                    {
                        float next=Mathf.Clamp(value,0.4f,2f);
                        if(Mathf.Approximately(next,galleryParamValue))return;
                        // Only the explicitly geometric exercises have a scale parameter.
                        if(gallery && (itemIndex==1 || itemIndex==2))gallery.localScale*=next/galleryParamValue;
                        galleryParamValue=next;
                        RefreshPreservePose();
                    }
                    Key("Giảm 0,2", -180, -68, 170, () => SetParameter(galleryParamValue-.2f));
                    Key("Đặt lại", 0, -68, 170, () => SetParameter(1f));
                    Key("Tăng 0,2", 180, -68, 170, () => SetParameter(galleryParamValue+.2f));
                }
            }
            else
            {
                string q = isGeo ? GeoExercises[itemIndex] : GalleryExercises[itemIndex];
                string a = isGeo ? GeoAnswers[itemIndex] : GalleryAnswers[itemIndex];
                MrUi.Text(page, string.IsNullOrEmpty(galleryQuizFeedback) ? q : galleryQuizFeedback, 0, -26, 690, 48, 18, MrUi.White);
                Key("Xem đáp án", 0, -76, 210, () => { galleryQuizFeedback = a; RefreshPreservePose(); }, true);
            }

            GalleryControl(isGeo ? "Các mô hình Địa lý" : "Các mô hình", -205, -145, 220, isGeo ? (UnityEngine.Events.UnityAction)ShowGeographyGallery : ShowModelGallery);
            GalleryControl("Về Học tập", 205, -145, 220, Learning);
            GalleryControl("Đặt tư thế", 0, -145, 166, ()=>{
                if(!gallery)return;
                galleryLayersExploded=false;galleryParamValue=1;
                SyncStudyModel(true);
                NormalizeGalleryModel(gallery,isGeo ? .32f : itemIndex==3 ? .42f : .34f,
                    window.position+window.up*.39f-window.forward*.06f,window.rotation);
                RefreshPreservePose();
            });
        }

        public static string ComputeParametricPhysicsReadout(int itemIndex, float paramValue)
        {
            float p = Mathf.Clamp(paramValue, 0.4f, 2.0f);
            switch (itemIndex)
            {
                case 0:
                    return $"Chiều dài L = {p:F2} m · T = {2f * Mathf.PI * Mathf.Sqrt(p / 9.81f):F2} s · g = 9,81 m/s²";
                case 4:
                {
                    float fCm = 15f;
                    float dCm = 30f * p;
                    if (Mathf.Abs(dCm - fCm) < .00001f) return $"Thấu kính f = 15 cm · d ≈ f ⇒ chùm tia ló song song (ảnh ở ∞)";
                    float dPrime = (dCm * fCm) / (dCm - fCm);
                    float k = -dPrime / dCm;
                    return $"Thấu kính f = {fCm:F0} cm · d = {dCm:F1} cm ⇒ d' = {dPrime:F1} cm · k = {k:F2}";
                }
                case 5:
                {
                    float u1 = 220f;
                    int n1 = 500;
                    int n2 = Mathf.Max(50, Mathf.RoundToInt(250f * p));
                    float u2 = (float)I10StudyMath.SecondaryVoltage(p);
                    return $"Máy biến áp: U₁ = {u1:F0} V · N₁ = {n1} vòng · N₂ = {n2} vòng ⇒ U₂ = {u2:F1} V";
                }
                case 6:
                {
                    float currentA = 2.0f * p;
                    float torqueNm = (float)I10StudyMath.PeakTorque(p);
                    return $"Động cơ DC: B = 0,45 T · I = {currentA:F2} A ⇒ M_max = {torqueNm:F3} N·m · quay minh họa";
                }
                default:
                    return $"Hệ số tỉ lệ không gian k = {p:F2} · V = k³·V₀ = {(p * p * p):F2}·V₀";
            }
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
            galleryActiveItem = -1;
        }
    }
}
