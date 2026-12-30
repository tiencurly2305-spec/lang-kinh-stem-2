using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace CardboardXR.Demos.Chemistry
{
    public readonly struct FreeLabReactionOutcome
    {
        public readonly int OutcomeCode; // 0=reaction, 1=no_reaction, 2=missing_condition, 3=insufficient_data
        public readonly string StatusVi;
        public readonly string EquationVi;
        public readonly string MicroMechanismVi;
        public readonly double ReactionMoles;
        public readonly Color LiquidTint;
        public readonly bool EvolvesGas;
        public readonly bool HasPrecipitate;

        public FreeLabReactionOutcome(
            int outcomeCode,
            string statusVi,
            string equationVi,
            string microMechanismVi,
            double reactionMoles,
            Color liquidTint,
            bool evolvesGas,
            bool hasPrecipitate)
        {
            OutcomeCode = outcomeCode;
            StatusVi = statusVi;
            EquationVi = equationVi;
            MicroMechanismVi = microMechanismVi;
            ReactionMoles = reactionMoles;
            LiquidTint = liquidTint;
            EvolvesGas = evolvesGas;
            HasPrecipitate = hasPrecipitate;
        }
    }

    public partial class ChemistryLab
    {
        [Serializable] sealed class Chemical
        {
            public string id, nameVi, state, dataQuality;
            public double defaultMolarity;
        }
        [Serializable] sealed class Inventories { public Chemical[] chemicals; }
        [Serializable] sealed class Rule
        {
            public string[] reactants, requiredAlso;
            public string outcome, equation, missingConditionNote;
        }
        [Serializable] sealed class RuleBook { public Rule[] rules; }

        public const float PhysicalPourMinTiltDeg = 35f;
        public const float PhysicalPourFullTiltDeg = 80f;

        // P0.4 Chemistry anchor pivot & footprint constants:
        // Bench sits directly at freeLab local origin (0, 0, 0) with feet flush on y = 0 (zero 3.11 m offset).
        // Cabinets sit compactly behind the bench at +/-0.89 m, z = +0.59 m (feet flush on y = 0).
        public static readonly Vector3 BenchAnchorLocalPosition = Vector3.zero;
        public static readonly Vector3 CabinetToolsLocalPosition = new Vector3(-0.89f, 0f, 0.59f);
        public static readonly Vector3 CabinetReagentsLocalPosition = new Vector3(0.89f, 0f, 0.59f);
        public static readonly Vector2 BenchRequiredFootprintMeters = new Vector2(1.40f, 0.72f);
        public static readonly Vector2 CabinetRequiredFootprintMeters = new Vector2(1.20f, 0.47f);
        public static readonly Vector2 FullLabRequiredFootprintMeters = new Vector2(2.98f, 1.18f);
        public static readonly Vector3 FallbackWorldForwardOffset = new Vector3(0f, 0f, 3.11f);

        public string FreeLabAnchorStatus { get; private set; } = "Chưa đặt bàn";
        public bool FreeLabAnchoredToPlane { get; private set; }

        static readonly (string Name, string Prefab)[] Equipment = {
            ("Cốc 250 mL", "MR01_Chem_Beaker250ml"),
            ("Bình tam giác 250 mL", "MR01_Chem_Erlenmeyer250ml"),
            ("Ống nghiệm", "MR01_Chem_TestTube20ml"),
            ("Giá ống nghiệm", "MR01_Chem_TestTubeRack"),
            ("Ống nhỏ giọt", "MR01_Chem_DropperPipette"),
            ("Que khuấy", "MR01_Chem_StirringRod")
        };

        CoreServices i13Core;
        Transform freeLab, receiver, sourceBottle, mouth, rod;
        Transform freeLiquidVisual, freeSolidIronVisual, freePourStream;
        readonly Transform[] freeBubbles = new Transform[10];
        Renderer freeLiquidRenderer;
        MaterialPropertyBlock freeVisualBlock;
        RectTransform supplyPanel, statusPanel;
        Button[] rows;
        Chemical[] catalog;
        Chemical[] filteredCatalog;
        Rule[] reactions;
        I13Solution remaining, solutionInCup, overflow;
        I13BottleGrip bottleGrip;
        GameObject[] extras = new GameObject[Equipment.Length];
        int shelf, pageIndex, picked = -1;
        string chemicalFilter = "all"; // "all" | "solid" | "aqueous"
        double delivered;
        float flow, flowExpires, nextStatus, bubbleClock;
        bool mixed, pausedFlow, microHintExpanded;
        bool freeGasActive;
        int auraPanelEpoch;
        Color freeTargetLiquidColor = new Color(0.74f, 0.87f, 0.89f, 0.72f);
        Vector3 previousRodTip;

        bool FreeLabActive => freeLab && freeLab.gameObject.activeSelf;

        /// <summary>
        /// Pure testable gate for physical bottle tilt pouring (Issue #5 / #3):
        /// uses the exact same tracking & direct-input eligibility gate as two-hand pouring so
        /// tilt pouring stops immediately if tracking is lost, 3DoF fallback is active, or touch owns input.
        /// </summary>
        public static float EvaluatePhysicalTiltPour(
            bool capOpen,
            float tiltDegreesFromUp,
            bool isOverReceiver,
            double remainingVolumeMl,
            bool worldAnchorsAvailable = true,
            bool directInputActive = false)
        {
            if (!worldAnchorsAvailable || directInputActive) return 0f;
            if (!capOpen || !isOverReceiver || remainingVolumeMl <= 1e-6d) return 0f;
            if (tiltDegreesFromUp < PhysicalPourMinTiltDeg) return 0f;
            return Mathf.Clamp01((tiltDegreesFromUp - PhysicalPourMinTiltDeg) /
                                 Mathf.Max(1f, PhysicalPourFullTiltDeg - PhysicalPourMinTiltDeg));
        }

        /// <summary>
        /// Scientifically verified stoichiometry & visual state evaluator for Free MR Lab.
        /// Explicitly computes Fe + 2HCl -> FeCl2 + H2^, FeCl3 + 3NaOH -> Fe(OH)3v, HCl + NaOH,
        /// CuSO4 + NH3, Starch + I2, and honestly reports missing_condition / no_reaction / insufficient_data.
        /// </summary>
        public static FreeLabReactionOutcome EvaluateFreeLabReaction(I13Solution cup)
        {
            var clearTint = new Color(0.74f, 0.87f, 0.89f, 0.72f);
            if (cup == null || cup.VolumeMl <= 1e-9d)
            {
                return new FreeLabReactionOutcome(
                    3, "Chưa có chất trong cốc. Kéo dụng cụ và hóa chất từ tủ lên bàn.",
                    "", "Chọn tủ Dụng cụ hoặc tủ Hóa chất để bắt đầu.", 0d, clearTint, false, false);
            }

            var ids = cup.Constituents.OrderBy(id => id, StringComparer.Ordinal).ToArray();
            bool hasFe = ids.Contains("Fe");
            bool hasHCl = ids.Contains("HCl");
            bool hasNaOH = ids.Contains("NaOH");
            bool hasFeCl3 = ids.Contains("FeCl3");
            bool hasCuSO4 = ids.Contains("CuSO4");
            bool hasNH3 = ids.Contains("NH3");
            bool hasStarch = ids.Contains("Starch");
            bool hasI2 = ids.Contains("I2");
            bool hasFeSO4 = ids.Contains("FeSO4");
            bool hasKMnO4 = ids.Contains("KMnO4");
            bool hasH2SO4 = ids.Contains("H2SO4");

            if (hasFe && hasHCl)
            {
                double nFe = cup.Amount("Fe");
                double nHCl = cup.Amount("HCl");
                double nRxn = Math.Min(nFe, nHCl * 0.5d);
                double h2MlAtStp = nRxn * 22400d;
                return new FreeLabReactionOutcome(
                    0,
                    "Phản ứng thế: sắt tan dần, sủi bọt khí H₂, dung dịch chuyển lục nhạt (Fe²⁺).",
                    $"Fe(s) + 2HCl(aq) → FeCl₂(aq) + H₂(g)↑ · n(H₂) = {nRxn * 1000d:F2} mmol (~{h2MlAtStp:F1} mL đktc)",
                    "Vi mô: Fe nhường 2e⁻ → Fe²⁺ (lục nhạt); 2H⁺ nhận 2e⁻ → phân tử khí H₂↑ thoát lên.",
                    nRxn,
                    new Color(0.67f, 0.87f, 0.71f, 0.80f), // pale green FeCl2
                    evolvesGas: nRxn > 1e-6d,
                    hasPrecipitate: false);
            }

            if (hasFeCl3 && hasNaOH)
            {
                double nRxn = Math.Min(cup.Amount("FeCl3"), cup.Amount("NaOH") / 3.0d);
                return new FreeLabReactionOutcome(
                    0,
                    "Phản ứng trao đổi: tạo kết tủa nâu đỏ Fe(OH)₃.",
                    $"FeCl₃ + 3NaOH → Fe(OH)₃↓ + 3NaCl · n(kết tủa) = {nRxn * 1000d:F2} mmol",
                    "Vi mô: Ion Fe³⁺ kết hợp 3OH⁻ tạo mạng kết tủa Fe(OH)₃ không tan màu nâu đỏ.",
                    nRxn,
                    new Color(0.64f, 0.29f, 0.16f, 0.88f),
                    evolvesGas: false,
                    hasPrecipitate: nRxn > 1e-6d);
            }

            if (hasHCl && hasNaOH && ids.Length == 2)
            {
                double converted = Math.Min(cup.Amount("HCl"), cup.Amount("NaOH"));
                return new FreeLabReactionOutcome(
                    0,
                    "Phản ứng trung hòa axit – bazơ (tỏa nhiệt nhẹ, dung dịch trong suốt).",
                    $"HCl + NaOH → NaCl + H₂O · {converted * 1000d:F2} mmol theo tỉ lệ 1:1.",
                    "Vi mô: Ion H⁺ kết hợp OH⁻ tạo phân tử nước H₂O.",
                    converted,
                    clearTint,
                    evolvesGas: false,
                    hasPrecipitate: false);
            }

            if (hasCuSO4 && hasNH3)
            {
                double nRxn = Math.Min(cup.Amount("CuSO4"), cup.Amount("NH3") * 0.5d);
                return new FreeLabReactionOutcome(
                    0,
                    "Tạo kết tủa xanh lam Cu(OH)₂; dư NH₃ tạo phức [Cu(NH₃)₄]²⁺ xanh thẫm.",
                    $"Cu²⁺ + 2NH₃ + 2H₂O → Cu(OH)₂↓ + 2NH₄⁺ · {nRxn * 1000d:F2} mmol",
                    "Vi mô: Phối tử NH₃ tạo liên kết phối trí với ion trung tâm Cu²⁺.",
                    nRxn,
                    new Color(0.14f, 0.44f, 0.85f, 0.84f),
                    evolvesGas: false,
                    hasPrecipitate: true);
            }

            if (hasStarch && hasI2)
            {
                return new FreeLabReactionOutcome(
                    0,
                    "Phản ứng màu đặc trưng: hồ tinh bột gặp I₂ chuyển xanh tím.",
                    "Tinh bột (amilozơ) + I₂ → phức màu xanh tím",
                    "Vi mô: Phân tử I₂ chui vào vòng xoắn amilozơ tạo phức hấp thụ ánh sáng đặc trưng.",
                    Math.Min(cup.Amount("Starch"), cup.Amount("I2")),
                    new Color(0.18f, 0.15f, 0.46f, 0.88f),
                    evolvesGas: false,
                    hasPrecipitate: false);
            }

            if (hasFeSO4 && hasKMnO4 && !hasH2SO4)
            {
                return new FreeLabReactionOutcome(
                    2,
                    "Thiếu điều kiện: cần môi trường axit H₂SO₄ loãng để chuẩn độ Fe(II) bằng KMnO₄.",
                    "10FeSO₄ + 2KMnO₄ + 8H₂SO₄ → 5Fe₂(SO₄)₃ + 2MnSO₄ + K₂SO₄ + 8H₂O",
                    "Bổ sung H₂SO₄ loãng từ tủ Hóa chất.",
                    0d,
                    new Color(0.56f, 0.16f, 0.52f, 0.80f),
                    evolvesGas: false,
                    hasPrecipitate: false);
            }

            if (hasFeSO4 && hasKMnO4 && hasH2SO4)
            {
                double nRxn = Math.Min(cup.Amount("FeSO4") / 5.0d, cup.Amount("KMnO4"));
                return new FreeLabReactionOutcome(
                    0,
                    "Phản ứng oxi hóa – khử: màu tím KMnO₄ mất màu dần tạo Mn²⁺ gần như không màu.",
                    $"10FeSO₄ + 2KMnO₄ + 8H₂SO₄ → 5Fe₂(SO₄)₃ + 2MnSO₄ + K₂SO₄ + 8H₂O · {nRxn * 1000d:F2} mmol",
                    "Vi mô: MnO₄⁻ (+7) nhận 5e⁻ → Mn²⁺ (+2); Fe²⁺ nhường 1e⁻ → Fe³⁺.",
                    nRxn,
                    new Color(0.86f, 0.82f, 0.68f, 0.78f),
                    evolvesGas: false,
                    hasPrecipitate: false);
            }

            return new FreeLabReactionOutcome(
                3,
                "Chưa đủ chất tham gia hoặc chưa có quy tắc kiểm chứng cho tổ hợp này.",
                "",
                "Gợi ý: thử kéo Fe (rắn) và HCl 1M từ tủ Hóa chất vào cốc để quan sát Fe + 2HCl.",
                0d,
                hasKMnO4 ? new Color(0.56f, 0.16f, 0.52f, 0.80f)
                    : hasCuSO4 ? new Color(0.28f, 0.64f, 0.92f, 0.78f)
                    : hasFeCl3 ? new Color(0.84f, 0.62f, 0.22f, 0.80f)
                    : clearTint,
                evolvesGas: false,
                hasPrecipitate: false);
        }

        void OpenFreeLab()
        {
            if (!freeLab && !CreateFreeLab())
            {
                Say("Thiếu tài nguyên bàn thực hành MR.");
                return;
            }
            world.gameObject.SetActive(false);
            freeLab.gameObject.SetActive(true);
            if (i13Core) i13Core.HandsI10.SetLabMode(true);
            RefreshPicker();
            UpdateFreeStatus();
            SyncLessonContext();
        }

        bool CreateFreeLab()
        {
            var stock = I13Prefab.Data("chemicals-inventory");
            var rulebook = I13Prefab.Data("reactions-verified");
            if (!stock || !rulebook) return false;
            catalog = JsonUtility.FromJson<Inventories>(stock.text)?.chemicals;
            reactions = JsonUtility.FromJson<RuleBook>(rulebook.text)?.rules;
            if (catalog == null || catalog.Length != 39 || reactions == null) return false;
            ApplyChemicalFilter("all");

            freeLab = new GameObject("Bàn Hóa học MR").transform;
            freeLab.SetParent(transform, false);
            var fallbackWorldPos = world.position + world.rotation * FallbackWorldForwardOffset;
            freeLab.SetPositionAndRotation(fallbackWorldPos, world.rotation);

            // P0.4: Bench sits directly at the anchor pivot (0, 0, 0) with feet flush on y = 0.
            // Cabinets, glassware, and UI panels are positioned relative to the bench origin.
            var bench = Place("MR01_Chem_Bench", BenchAnchorLocalPosition);
            var tools = Place("MR01_Chem_CabinetTools", CabinetToolsLocalPosition);
            var chemicals = Place("MR01_Chem_CabinetReagents", CabinetReagentsLocalPosition);
            // V25.1: Flank panels wider (+/-0.84m, +/-14deg yaw) so bench & glassware are completely clear,
            // and use progressive disclosure dock (4 groups: Dụng cụ | Hóa chất | Thí nghiệm | Kiến thức).
            supplyPanel = I13Panel.Mount("MR01_Chem_SupplyPickerPanel", freeLab, new Vector3(-.84f, 2.02f, -.36f));
            statusPanel = I13Panel.Mount("MR01_Chem_ReactionStatusPanel", freeLab, new Vector3(.84f, 2.02f, -.36f));
            if (!bench || !tools || !chemicals || !supplyPanel || !statusPanel)
            {
                freeLab.gameObject.SetActive(false);
                Destroy(freeLab.gameObject);
                freeLab = null;
                return false;
            }
            supplyPanel.localRotation = Quaternion.Euler(0f, 14f, 0f);
            statusPanel.localRotation = Quaternion.Euler(0f, -14f, 0f);

            // P0.4: Validate confirmed ARCore horizontal plane footprint using ACTUAL placement yaw & plane boundary
            // BEFORE anchoring, and subscribe to post-anchor loss so FreeLabAnchoredToPlane never goes stale.
            FreeLabAnchoredToPlane = false;
            FreeLabAnchorStatus = "3DoF/Fallback · Không gian thế giới (chưa có mặt phẳng ARCore)";
            if (i13Core && i13Core.Placer != null)
            {
                bool hasPlane = i13Core.Placer.TryGetBestHorizontalSurfaceWithBoundary(
                    out var planePose, out var planeSize, out var planeBoundary, out _);
                var headPos = head != null ? head.position : Vector3.zero;
                var targetPose = CardboardXR.Stereo.AnchorPlacer.PlacementPose(
                    planePose.position, planePose.up, headPos, faceAwayFromHead: true);
                var fit = CardboardXR.Stereo.AnchorPlacer.EvaluateOrientedPlaneFootprintFit(
                    hasPlane,
                    targetPose,
                    BenchRequiredFootprintMeters,
                    new Vector2(CabinetToolsLocalPosition.x, CabinetToolsLocalPosition.z),
                    new Vector2(CabinetReagentsLocalPosition.x, CabinetReagentsLocalPosition.z),
                    CabinetRequiredFootprintMeters,
                    planePose,
                    planeSize,
                    planeBoundary);

                if (fit == CardboardXR.Stereo.AnchorPlacer.PlaneFootprintFit.FitsFullLab ||
                    fit == CardboardXR.Stereo.AnchorPlacer.PlaneFootprintFit.FitsBenchOnly)
                {
                    bool compactBenchOnly = fit == CardboardXR.Stereo.AnchorPlacer.PlaneFootprintFit.FitsBenchOnly;
                    if (compactBenchOnly)
                    {
                        tools.SetActive(false);
                        chemicals.SetActive(false);
                    }
                    FreeLabAnchorStatus = compactBenchOnly
                        ? "Đang neo bàn gọn lên mặt phẳng hẹp..."
                        : "Đang neo bàn Hóa lên mặt phẳng ARCore...";
                    var reqSize = compactBenchOnly ? BenchRequiredFootprintMeters : FullLabRequiredFootprintMeters;
                    var reqCenter = compactBenchOnly ? Vector2.zero : new Vector2(0f, 0.24f);
                    i13Core.Placer.AnchorExistingObjectAsync(
                        freeLab.gameObject, planePose.position, planePose.up,
                        onDone: (anchored, reason) => {
                            FreeLabAnchoredToPlane = anchored;
                            if (anchored)
                            {
                                FreeLabAnchorStatus = compactBenchOnly
                                    ? "6DoF · Đã neo bàn gọn (mặt phẳng hẹp)"
                                    : "6DoF · Đã neo bàn & tủ lên mặt phẳng";
                            }
                            else
                            {
                                if (tools) tools.SetActive(true);
                                if (chemicals) chemicals.SetActive(true);
                                CardboardXR.Stereo.AnchorPlacer.PlaceInWorldFallback(
                                    freeLab, new Pose(fallbackWorldPos, world.rotation));
                                FreeLabAnchorStatus = $"Fallback · Không neo được ({reason})";
                            }
                        },
                        faceAwayFromHead: true,
                        onLost: reason => {
                            FreeLabAnchoredToPlane = false;
                            if (tools) tools.SetActive(true);
                            if (chemicals) chemicals.SetActive(true);
                            FreeLabAnchorStatus = $"Fallback · Mất neo sau khi đặt ({reason})";
                        },
                        requiredFootprintSizeMeters: reqSize,
                        requiredFootprintCenterXZ: reqCenter);
                }
                else
                {
                    CardboardXR.Stereo.AnchorPlacer.PlaceInWorldFallback(
                        freeLab, new Pose(fallbackWorldPos, world.rotation));
                    FreeLabAnchorStatus = fit == CardboardXR.Stereo.AnchorPlacer.PlaneFootprintFit.PlaneTooSmall
                        ? $"Fallback · Mặt phẳng không đủ biên/góc xoay ({planeSize.x:F2}x{planeSize.y:F2} m)"
                        : "3DoF/Fallback · Chưa có mặt phẳng ARCore";
                }
            }

            // Make physical Tools & Reagents cabinets directly interactive (pull tools/bottles from cabinet).
            BindPhysicalCabinet(tools, 0);
            BindPhysicalCabinet(chemicals, 1);

            I13Panel.EnableDrag(supplyPanel, i13Core);
            I13Panel.EnableDrag(statusPanel, i13Core);
            MrHome.OnWindowMounted?.Invoke(supplyPanel, i13Core, false);
            MrHome.OnWindowMounted?.Invoke(statusPanel, i13Core, false);

            rows = new Button[6];
            for (int i = 0; i < rows.Length; i++)
            {
                int index = i;
                rows[i] = I13Panel.BindText(supplyPanel, "Supply_" + i, () => {
                    picked = pageIndex * rows.Length + index;
                    RefreshPicker();
                });
            }
            // Non-overlapping pagination + search filter below supply list (chem/Search, chem/Scroll)
            I13Panel.Action(supplyPanel, "Trước", -160, -214, 78, () => ChangePage(-1));
            I13Panel.Action(supplyPanel, "Lọc chất", -54, -214, 108, CycleChemicalFilter);
            I13Panel.Action(supplyPanel, "Fe + HCl", 56, -214, 96, SpawnQuickFeHClSetup);
            I13Panel.Action(supplyPanel, "Tiếp", 160, -214, 78, () => ChangePage(1));
            I13Panel.Bind(supplyPanel, "BtnPlaceOnBench", PlaceSelected);

            // Non-overlapping reaction controls cleanly below status panel body (concise Vietnamese labels, zero truncation)
            I13Panel.Action(statusPanel, "Mở nắp", -124, -214, 114, () => { bottleGrip?.Toggle(); UpdateFreeStatus(); });
            I13Panel.Action(statusPanel, "Rót 5 mL", 0, -214, 116, () => {
                if (sourceBottle && bottleGrip != null && bottleGrip.Open && !pausedFlow) Pour(5);
                else I13Panel.Set(statusPanel, "Equation", "Mở nắp rồi nghiêng chai phía trên cốc hoặc bấm Rót 5 mL.");
            });
            I13Panel.Action(statusPanel, "Về bài", 124, -214, 114, CloseFreeLab);
            I13Panel.Bind(statusPanel, "BtnPause", () => {
                pausedFlow = !pausedFlow;
                StopFreeFlow();
                I13Panel.Set(statusPanel, "BtnPause/Label", pausedFlow ? "Tiếp tục" : "Tạm dừng");
            });
            I13Panel.Bind(statusPanel, "BtnReset", ResetFreeLab);
            I13Panel.Bind(statusPanel, "BtnMicro", () => {
                microHintExpanded = !microHintExpanded;
                UpdateFreeStatus();
            });

            // Clean 4-group progressive disclosure dock cleanly BELOW the bench surface so bench/cabinets/glassware stay 100% clear
            var groupDock = WorldUi.Panel("Nhóm Hóa MR", freeLab, new Vector2(680, 62), 2.45f);
            groupDock.localPosition = new Vector3(0f, 0.56f, -0.73f);
            I13Panel.EnableDrag(groupDock, i13Core);
            I13Panel.Action(groupDock, "Dụng cụ", -246, 0, 148, () => OpenFreeShelf(0));
            I13Panel.Action(groupDock, "Hóa chất", -82, 0, 148, () => OpenFreeShelf(1));
            I13Panel.Action(groupDock, "Thí nghiệm", 82, 0, 148, () => ShowFreePanel(LessonView.LabExperiment));
            I13Panel.Action(groupDock, "Kiến thức", 246, 0, 148, OpenFreeKnowledgeAura);

            // Default progressive state: start clean with only Experiment/Status visible; Tools/Chemicals open on demand
            ShowFreePanel(LessonView.LabOverview);
            ResetFreeLab();
            return true;
        }

        void BindPhysicalCabinet(GameObject cabinet, int targetShelf)
        {
            if (!cabinet) return;
            if (!cabinet.GetComponentInChildren<Collider>(true))
            {
                var box = cabinet.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.9f, 0f);
                box.size = new Vector3(0.75f, 1.6f, 0.45f);
            }
            var hold = cabinet.GetComponent<CardboardXR.Interaction.ScreenHoldTarget>()
                       ?? cabinet.AddComponent<CardboardXR.Interaction.ScreenHoldTarget>();
            hold.BeginHold = () => OpenFreeShelf(targetShelf);
        }

        void ApplyChemicalFilter(string mode)
        {
            chemicalFilter = mode;
            if (catalog == null) { filteredCatalog = Array.Empty<Chemical>(); return; }
            filteredCatalog = mode switch
            {
                "solid" => catalog.Where(c => string.Equals(c.state, "solid", StringComparison.OrdinalIgnoreCase)).ToArray(),
                "aqueous" => catalog.Where(c => string.Equals(c.state, "aqueous", StringComparison.OrdinalIgnoreCase)).ToArray(),
                _ => catalog
            };
            pageIndex = 0;
            picked = -1;
        }

        void CycleChemicalFilter()
        {
            if (shelf == 0) OpenFreeShelf(1);
            string next = chemicalFilter == "all" ? "solid" : chemicalFilter == "solid" ? "aqueous" : "all";
            ApplyChemicalFilter(next);
            RefreshPicker();
        }

        void SpawnQuickFeHClSetup()
        {
            if (catalog == null) return;
            var fe = catalog.FirstOrDefault(c => c.id == "Fe");
            var hcl = catalog.FirstOrDefault(c => c.id == "HCl");
            if (fe != null && solutionInCup != null && solutionInCup.Amount("Fe") <= 1e-6d)
            {
                // Place metallic Fe filings into the receiver beaker ready for pouring HCl.
                solutionInCup.Fill("Fe", 5d, 20d); // 0.10 mol Fe (~5.58 g)
                delivered += 5d;
            }
            if (hcl != null) PlaceChemical(hcl);
            ShowFreePanel(LessonView.LabExperiment);
            UpdateFreeStatus();
            UpdateFreeLabVisuals();
        }

        void CloseFreeLab()
        {
            DismissFreeLabAura();
            StopFreeFlow();
            if (i13Core) i13Core.HandsI10.SetLabMode(false);
            freeLab.gameObject.SetActive(false);
            world.gameObject.SetActive(true);
            SyncLessonContext();
        }

        public void OpenFreeKnowledgeAura()
        {
            if (aura || !freeLab) return;
            var viewBeforeAura = freePanel;
            int myEpoch = ++auraPanelEpoch;
            if (supplyPanel) supplyPanel.gameObject.SetActive(false);
            if (statusPanel) statusPanel.gameObject.SetActive(false);
            aura = AuraCards.ShowControls(freeLab, head, () => {
                if (myEpoch != auraPanelEpoch) return;
                aura = null;
                ShowFreePanel(viewBeforeAura);
            });
        }

        public void DismissFreeLabAura()
        {
            auraPanelEpoch++;
            if (!aura) return;
            var closing = aura;
            aura = null;
            closing.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(closing.gameObject);
            else DestroyImmediate(closing.gameObject);
        }

        GameObject Place(string key, Vector3 at)
        {
            var prefab = I13Prefab.Get(key);
            if (!prefab) return null;
            var item = Instantiate(prefab, freeLab, false);
            item.transform.localPosition = at;
            return item;
        }

        public override bool AuraSelectTool(string name)
        {
            if (!FreeLabActive || !supplyPanel || rows == null || rows.Length == 0 || aura) return false;
            int item = System.Array.FindIndex(Equipment, tool => tool.Name == name);
            if (item < 0) return false;
            shelf = 0;
            pageIndex = item / rows.Length;
            picked = item;
            RefreshPicker();
            ShowFreePanel(LessonView.LabTools);
            return true;
        }

        void OpenFreeShelf(int value)
        {
            SetShelf(value);
            ShowFreePanel(value == 0 ? LessonView.LabTools : LessonView.LabChemicals);
        }

        void ShowFreePanel(LessonView view)
        {
            DismissFreeLabAura();
            if (!supplyPanel || !statusPanel) return;
            bool showSupplies = view == LessonView.LabTools || view == LessonView.LabChemicals;
            supplyPanel.gameObject.SetActive(showSupplies);
            statusPanel.gameObject.SetActive(!showSupplies);
            freePanel = view;
            SyncLessonContext();
        }

        void SetShelf(int value)
        {
            shelf = value;
            pageIndex = 0;
            picked = -1;
            RefreshPicker();
        }

        void ChangePage(int delta)
        {
            var list = filteredCatalog ?? catalog ?? Array.Empty<Chemical>();
            int count = shelf == 0 ? Equipment.Length : list.Length;
            int maxPage = Mathf.Max(0, (count - 1) / rows.Length);
            pageIndex = Mathf.Clamp(pageIndex + delta, 0, maxPage);
            picked = -1;
            RefreshPicker();
        }

        void RefreshPicker()
        {
            if (!supplyPanel) return;
            var list = filteredCatalog ?? catalog ?? Array.Empty<Chemical>();
            int count = shelf == 0 ? Equipment.Length : list.Length;
            string filterLabel = chemicalFilter == "solid" ? "Rắn" : chemicalFilter == "aqueous" ? "Dung dịch" : "Tất cả";
            I13Panel.Set(supplyPanel, "Title", shelf == 0 ? "Tủ dụng cụ" : $"Tủ hóa chất · {filterLabel} ({count})");
            I13Panel.Set(supplyPanel, "BtnPlaceOnBench/Label", picked < 0 ? "Chọn một mục" : "Lấy ra bàn");
            for (int i = 0; i < rows.Length; i++)
            {
                int j = pageIndex * rows.Length + i;
                string label = j >= count ? "" : shelf == 0 ? Equipment[j].Name : list[j].nameVi;
                I13Panel.Set(supplyPanel, "Supply_" + i, (j == picked ? "› " : "") + label);
                if (rows[i]) rows[i].interactable = j < count;
            }
        }

        void PlaceSelected()
        {
            if (picked < 0) return;
            if (shelf == 0)
            {
                if (picked >= Equipment.Length) return;
                if (extras[picked]) Retire(extras[picked].transform);
                var item = Place(Equipment[picked].Prefab, new Vector3(-.3f + picked * .11f, .80f, -.06f));
                if (!item) return;
                extras[picked] = item;
                item.AddComponent<I10HandTarget>().EnableGravityOnRelease();
                if (picked == 5) { rod = item.transform; previousRodTip = rod.position; }
                if (picked == 0 || picked == 1 || picked == 2)
                {
                    if (receiver && receiver != item.transform) Retire(receiver);
                    receiver = item.transform;
                    solutionInCup = new I13Solution(picked == 2 ? 20 : 250);
                    mixed = false;
                    BuildReceiverVisuals();
                }
                UpdateFreeStatus();
                UpdateFreeLabVisuals();
                return;
            }
            var list = filteredCatalog ?? catalog;
            if (list == null || picked >= list.Length) return;
            PlaceChemical(list[picked]);
        }

        void PlaceChemical(Chemical item)
        {
            StopFreeFlow();
            Retire(sourceBottle);
            bool isSolid = string.Equals(item.state, "solid", StringComparison.OrdinalIgnoreCase);
            var objectOnBench = Place(isSolid ? "MR01_Chem_BottleWideMouth" :
                "MR01_Chem_BottleClear_DetachedCap", new Vector3(-.18f, .80f, .01f));
            if (!objectOnBench) return;
            sourceBottle = objectOnBench.transform;
            var owner = objectOnBench.AddComponent<I10HandTarget>();
            owner.EnableGravityOnRelease();
            var lid = sourceBottle.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "DetachedLid_TwoHand25");
            mouth = sourceBottle.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PourMouth");
            bottleGrip = null;
            if (lid)
            {
                if (!lid.GetComponent<Collider>())
                {
                    var box = lid.gameObject.AddComponent<BoxCollider>();
                    box.size = new Vector3(.042f, .034f, .042f);
                }
                bottleGrip = new I13BottleGrip(lid, IsOverReceiver, Rate);
                owner.Bottle = bottleGrip;
                lid.gameObject.AddComponent<CardboardXR.Interaction.ScreenHoldTarget>().BeginHold = bottleGrip.Toggle;
            }

            remaining = new I13Solution(100);
            if (isSolid)
            {
                // Solid reagent dose (e.g., Fe filings 0.10 mol per 5 mL scoop equivalent).
                remaining.Fill(item.id, 25d, 20d);
            }
            else if (item.defaultMolarity > 0d)
            {
                remaining.Fill(item.id, 100d, item.defaultMolarity);
            }
            else if (item.id == "H2O")
            {
                remaining.Fill(item.id, 100d, 0d);
            }
            else
            {
                // Qualitative aqueous reagents (e.g., Starch, I2, NH3) carry nominal 0.5 M for verified tracking.
                remaining.Fill(item.id, 100d, 0.5d);
            }
            objectOnBench.name = item.nameVi;
            UpdateFreeStatus();
        }

        void BuildReceiverVisuals()
        {
            freeLiquidVisual = null;
            freeLiquidRenderer = null;
            freeSolidIronVisual = null;
            Array.Clear(freeBubbles, 0, freeBubbles.Length);
            if (!receiver) return;

            var litMat = Resources.Load<Material>("I13/UrpPracticeLit");
            freeVisualBlock ??= new MaterialPropertyBlock();

            var liq = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            liq.name = "FreeLab_LiquidMesh";
            if (liq.TryGetComponent<Collider>(out var c1)) Destroy(c1);
            liq.transform.SetParent(receiver, false);
            liq.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            liq.transform.localScale = new Vector3(0.056f, 0.001f, 0.056f);
            freeLiquidRenderer = liq.GetComponent<Renderer>();
            if (litMat != null) freeLiquidRenderer.sharedMaterial = litMat;
            liq.SetActive(false);
            freeLiquidVisual = liq.transform;

            var ironMesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ironMesh.name = "FreeLab_SolidFe";
            if (ironMesh.TryGetComponent<Collider>(out var c2)) Destroy(c2);
            ironMesh.transform.SetParent(receiver, false);
            ironMesh.transform.localPosition = new Vector3(0f, 0.014f, 0f);
            ironMesh.transform.localScale = new Vector3(0.024f, 0.012f, 0.018f);
            var ironR = ironMesh.GetComponent<Renderer>();
            if (litMat != null) ironR.sharedMaterial = litMat;
            freeVisualBlock.SetColor("_BaseColor", new Color(0.35f, 0.40f, 0.43f, 1f));
            ironR.SetPropertyBlock(freeVisualBlock);
            ironMesh.SetActive(false);
            freeSolidIronVisual = ironMesh.transform;

            for (int i = 0; i < freeBubbles.Length; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                b.name = "FreeLab_H2Bubble_" + i;
                if (b.TryGetComponent<Collider>(out var cb)) Destroy(cb);
                b.transform.SetParent(receiver, false);
                b.transform.localScale = Vector3.one * 0.006f;
                var br = b.GetComponent<Renderer>();
                if (litMat != null) br.sharedMaterial = litMat;
                freeVisualBlock.SetColor("_BaseColor", new Color(0.86f, 0.98f, 1f, 0.9f));
                br.SetPropertyBlock(freeVisualBlock);
                b.SetActive(false);
                freeBubbles[i] = b.transform;
            }
        }

        void EnsurePourStreamVisual()
        {
            if (freePourStream || !freeLab) return;
            var s = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            s.name = "FreeLab_PourStream";
            if (s.TryGetComponent<Collider>(out var c)) Destroy(c);
            s.transform.SetParent(freeLab, false);
            var litMat = Resources.Load<Material>("I13/UrpPracticeLit");
            var r = s.GetComponent<Renderer>();
            if (litMat != null) r.sharedMaterial = litMat;
            freeVisualBlock ??= new MaterialPropertyBlock();
            freeVisualBlock.SetColor("_BaseColor", new Color(0.78f, 0.93f, 0.96f, 0.85f));
            r.SetPropertyBlock(freeVisualBlock);
            s.SetActive(false);
            freePourStream = s.transform;
        }

        void ResetFreeLab()
        {
            StopFreeFlow();
            Retire(sourceBottle);
            if (receiver) Retire(receiver);
            foreach (var item in extras) if (item) Retire(item.transform);
            Array.Clear(extras, 0, extras.Length);
            sourceBottle = mouth = rod = null;
            bottleGrip = null;
            remaining = null;
            freeGasActive = false;
            microHintExpanded = false;
            if (freePourStream) freePourStream.gameObject.SetActive(false);
            var cup = Place("MR01_Chem_Beaker250ml", new Vector3(.15f, .80f, .01f));
            receiver = cup ? cup.transform : null;
            if (cup) cup.AddComponent<I10HandTarget>().EnableGravityOnRelease();
            solutionInCup = new I13Solution(250);
            overflow = new I13Solution(10000);
            delivered = 0;
            mixed = pausedFlow = false;
            BuildReceiverVisuals();
            UpdateFreeStatus();
            UpdateFreeLabVisuals();
        }

        static void Retire(Transform item)
        {
            if (!item) return;
            item.gameObject.SetActive(false);
            Destroy(item.gameObject);
        }

        bool IsOverReceiver()
        {
            if (!FreeLabActive || pausedFlow || !mouth || !receiver || remaining == null || remaining.VolumeMl <= 0) return false;
            if (Vector3.Dot(receiver.up, Vector3.up) < .9f) return false;
            var offset = receiver.InverseTransformPoint(mouth.position);
            return offset.y > .018f && offset.y < .25f && new Vector2(offset.x, offset.z).sqrMagnitude < .0121f;
        }

        void Rate(float rate)
        {
            flow = Mathf.Clamp01(rate);
            flowExpires = Time.unscaledTime + .18f;
        }

        void StopFreeFlow()
        {
            flow = 0f;
            flowExpires = 0f;
            if (freePourStream) freePourStream.gameObject.SetActive(false);
        }

        void UpdateFreeLab()
        {
            float effectiveFlow = 0f;
            bool capOpen = bottleGrip != null && bottleGrip.Open;
            bool over = IsOverReceiver();
            bool trackingAndInputValid = !pausedFlow && i13Core && i13Core.HandsI10 &&
                i13Core.HandsI10.CanPour(bottleGrip);
            if (flow > 0 && Time.unscaledTime <= flowExpires && capOpen && over && trackingAndInputValid)
            {
                effectiveFlow = flow;
            }
            else if (sourceBottle && capOpen && over && trackingAndInputValid && remaining != null)
            {
                // Real physical bottle tilt pouring gated by the exact same tracking & direct-input check.
                float tiltDeg = Vector3.Angle(sourceBottle.up, Vector3.up);
                effectiveFlow = EvaluatePhysicalTiltPour(
                    capOpen, tiltDeg, over, remaining.VolumeMl,
                    worldAnchorsAvailable: i13Core != null && i13Core.Fusion.WorldAnchorsAvailable,
                    directInputActive: i13Core == null || i13Core.Gaze.DirectInputActive);
            }

            if (effectiveFlow > 0f)
            {
                Pour(effectiveFlow * 25d * Math.Min(Time.deltaTime, .05f));
                UpdatePourStreamVisual(true);
            }
            else
            {
                if (flow > 0) StopFreeFlow();
                else UpdatePourStreamVisual(false);
            }

            UpdateFreeLabVisuals();

            if (!rod || !receiver || solutionInCup == null || solutionInCup.VolumeMl <= 0) return;
            var tip = rod.position;
            var offset = receiver.InverseTransformPoint(tip);
            if (!mixed && new Vector2(offset.x, offset.z).sqrMagnitude < .009f &&
                offset.y > 0f && offset.y < .15f && (tip - previousRodTip).sqrMagnitude > .000004f)
            {
                mixed = true;
                UpdateFreeStatus();
            }
            previousRodTip = tip;
        }

        void UpdatePourStreamVisual(bool active)
        {
            if (!active || !mouth || !receiver)
            {
                if (freePourStream) freePourStream.gameObject.SetActive(false);
                return;
            }
            EnsurePourStreamVisual();
            if (!freePourStream) return;
            Vector3 top = mouth.position;
            Vector3 bottom = receiver.position + Vector3.up * 0.03f;
            Vector3 mid = (top + bottom) * 0.5f;
            float len = Mathf.Max(0.02f, Vector3.Distance(top, bottom));
            freePourStream.position = mid;
            freePourStream.up = (top - bottom).normalized;
            freePourStream.localScale = new Vector3(0.006f, len * 0.5f, 0.006f);
            freePourStream.gameObject.SetActive(true);
        }

        void UpdateFreeLabVisuals()
        {
            if (!receiver || solutionInCup == null) return;
            float fillRatio = Mathf.Clamp01((float)(solutionInCup.VolumeMl / Math.Max(1d, solutionInCup.CapacityMl)));
            if (freeLiquidVisual && freeLiquidRenderer)
            {
                bool showLiq = fillRatio > 0.004f;
                freeLiquidVisual.gameObject.SetActive(showLiq);
                if (showLiq)
                {
                    float h = Mathf.Lerp(0.008f, 0.048f, fillRatio);
                    freeLiquidVisual.localPosition = new Vector3(0f, h + 0.006f, 0f);
                    freeLiquidVisual.localScale = new Vector3(0.056f, h, 0.056f);
                    freeVisualBlock ??= new MaterialPropertyBlock();
                    freeVisualBlock.SetColor("_BaseColor", freeTargetLiquidColor);
                    freeLiquidRenderer.SetPropertyBlock(freeVisualBlock);
                }
            }

            if (freeSolidIronVisual)
            {
                double nFe = solutionInCup.Amount("Fe");
                double nHCl = solutionInCup.Amount("HCl");
                double remainingFe = Math.Max(0d, nFe - nHCl * 0.5d);
                bool showFe = nFe > 1e-6d;
                freeSolidIronVisual.gameObject.SetActive(showFe);
                if (showFe)
                {
                    float frac = Mathf.Clamp((float)(remainingFe / Math.Max(1e-6d, nFe)), 0.25f, 1f);
                    freeSolidIronVisual.localScale = new Vector3(0.024f, 0.012f, 0.018f) * frac;
                }
            }

            if (freeGasActive && !pausedFlow)
            {
                bubbleClock += Time.deltaTime;
                for (int i = 0; i < freeBubbles.Length; i++)
                {
                    var b = freeBubbles[i];
                    if (!b) continue;
                    b.gameObject.SetActive(true);
                    float phase = Mathf.Repeat(bubbleClock * 0.85f + i / (float)freeBubbles.Length, 1f);
                    float angle = i * 2.39996f + phase * 3.1f;
                    float rad = 0.016f * (0.4f + 0.6f * (i % 3) / 2f);
                    b.localPosition = new Vector3(Mathf.Cos(angle) * rad, 0.015f + phase * 0.085f, Mathf.Sin(angle) * rad);
                    b.localScale = Vector3.one * Mathf.Lerp(0.004f, 0.0085f, phase);
                }
            }
            else
            {
                for (int i = 0; i < freeBubbles.Length; i++)
                    if (freeBubbles[i] && freeBubbles[i].gameObject.activeSelf)
                        freeBubbles[i].gameObject.SetActive(false);
            }
        }

        void Pour(double ml)
        {
            if (remaining == null || solutionInCup == null || !receiver) return;
            delivered += remaining.Transfer(ml, solutionInCup, overflow);
            if (Time.unscaledTime >= nextStatus)
            {
                nextStatus = Time.unscaledTime + .15f;
                UpdateFreeStatus();
            }
        }

        void UpdateFreeStatus()
        {
            if (!statusPanel) return;
            var eval = EvaluateFreeLabReaction(solutionInCup);
            freeTargetLiquidColor = eval.LiquidTint;
            freeGasActive = eval.EvolvesGas;

            string status = eval.StatusVi;
            string equation = eval.EquationVi;
            int outcome = eval.OutcomeCode;

            // Fall back to verified JSON rules when EvaluateFreeLabReaction returns insufficient_data.
            if (outcome == 3 && solutionInCup != null && reactions != null)
            {
                var ids = solutionInCup.Constituents.OrderBy(id => id, StringComparer.Ordinal).ToArray();
                var rule = reactions.FirstOrDefault(x => x.reactants != null && x.reactants.All(ids.Contains) &&
                    ids.All(id => x.reactants.Contains(id) || (x.requiredAlso?.Contains(id) ?? false)));
                if (rule != null)
                {
                    if ((rule.requiredAlso?.Any(id => !ids.Contains(id)) ?? false) || rule.outcome == "missing_condition")
                    {
                        status = "Thiếu điều kiện. " + rule.missingConditionNote;
                        outcome = 2;
                    }
                    else if (rule.outcome == "no_reaction")
                    {
                        status = "Không phản ứng trong điều kiện mô hình đang xét.";
                        outcome = 1;
                    }
                }
            }

            I13Panel.Set(statusPanel, "Equation", status + (string.IsNullOrEmpty(equation) ? "" : "\n" + equation));
            I13Panel.Set(statusPanel, "QuantText",
                $"Đã rót {delivered:F1} mL · trong cốc {solutionInCup?.VolumeMl ?? 0:F1} mL\nCòn trong chai {remaining?.VolumeMl ?? 0:F1} mL · tràn {overflow?.VolumeMl ?? 0:F1} mL");
            I13Panel.Set(statusPanel, "MicroHint",
                microHintExpanded ? eval.MicroMechanismVi
                : mixed ? "Đã khuấy đều · bấm Vi mô để xem cơ chế hạt."
                : eval.MicroMechanismVi);
            for (int i = 0; i < 4; i++)
            {
                var badge = statusPanel.Find("Outcome_" + i);
                if (badge) badge.gameObject.SetActive(i == outcome);
            }
        }
    }
}
