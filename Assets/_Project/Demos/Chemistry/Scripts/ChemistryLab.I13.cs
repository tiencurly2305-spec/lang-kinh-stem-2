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
            public string outcome, equation, missingConditionNote, microNote;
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
            ("Pipet", "MR01_Chem_DropperPipette"),
            ("Que khuấy", "MR01_Chem_StirringRod"),
            ("Buret và giá", "Grap_chem_titration_burette_stand_separable"),
            ("Phễu", "LabFunnel"),
            ("Kẹp", "Grap_chem_cc0_lab_tongs_pliers")
        };

        sealed class ChemVesselState
        {
            public Transform Vessel;
            public I13Solution Solution;
            public double DeliveredMl;
            public bool Mixed;
            public readonly I13Solution Spill = new I13Solution(10000);
            public double VisualVolume = -1;
            public FreeLabReactionOutcome VisualOutcome;
            public Transform LiquidVisual;
            public Renderer LiquidRenderer;
            public Transform SolidIronVisual, Sediment;
            public Renderer SedimentRenderer;
            public readonly Transform[] Bubbles = new Transform[10];
        }

        public override Transform AuraModel => FreeLabActive ? freeLab : world;
        sealed class Reagent
        {
            public string Id;
            public Transform Root, Mouth, Stream;
            public float FlowLimit;
            public I13Solution Stock;
            public I13BottleGrip Grip;
            public bool Solid;
            public int Slot;
        }

        readonly System.Collections.Generic.Dictionary<Transform, Reagent> bottles = new();
        I13Solution dropper = new(3);
        CoreServices i13Core;
        Transform freeLab, receiver, sourceBottle, rod;
        BoxCollider worktop;
        GameObject freeLabToolsCab, freeLabChemicalsCab;
        float nextPlaneAnchorPoll;
        bool anchorAttemptInFlight;
        readonly Transform[] freeBubbles = new Transform[10];
        MaterialPropertyBlock freeVisualBlock;
        RectTransform supplyPanel, statusPanel;
        Button[] rows;
        Chemical[] catalog;
        Chemical[] filteredCatalog;
        Rule[] reactions;
        I13Solution remaining, solutionInCup, overflow;
        readonly System.Collections.Generic.Dictionary<Transform, ChemVesselState> vesselStates = new();
        I13BottleGrip bottleGrip;
        GameObject[] extras = new GameObject[Equipment.Length + 3];
        static int VesselSlot(int n) => n < 3 ? n : Equipment.Length + n - 3;
        static int EquipmentKind(int slot) => slot >= Equipment.Length ? slot - Equipment.Length : slot;
        double pipetteDose = .5d;
        int shelf, pageIndex, picked = -1;
        string chemicalFilter = "all"; // "all" | "solid" | "aqueous"
        double delivered;
        float nextStatus, bubbleClock;
        bool mixed, pausedFlow, microHintExpanded;
        bool freeGasActive;
        int auraPanelEpoch;
        Vector3 previousRodTip;
        float stirringTravel;
        bool tipInside;
        readonly System.Collections.Generic.Dictionary<string, I13Solution> stockById = new();
        bool LocalBench() => this && isActiveAndEnabled && i13Core &&
            i13Core.CanUseLocalLab(freeLab, FreeLabAnchoredToPlane, anchorAttemptInFlight);
        bool LabReady() => this && !pausedFlow && !aura && FreeLabActive && i13Core && i13Core.Fusion &&
            (FreeLabAnchoredToPlane && i13Core.Fusion.WorldAnchorsAvailable && i13Core.Placer &&
             i13Core.Placer.IsExternalObjectAnchorTracking(freeLab.gameObject) || LocalBench());

        void BindLabTarget(I10HandTarget target, string label, bool fixedSlot = false)
        {
            target.LabLabel = label;
            target.SpatialPermission = LabReady;
            target.LocalLabPermission = LocalBench;
            target.SelectOnly = fixedSlot;
            target.LabDepth = !fixedSlot;
            if (!fixedSlot) target.Worktop = worktop;
            if (!fixedSlot) target.OnHandRelease = item => TryStoreItemInNearestCabinet(item);
        }

        bool Held(Transform item) => item && i13Core && i13Core.HandsI10 && i13Core.HandsI10.Owns(item);

        void CancelLabActions()
        {
            StopFreeFlow();
            tipInside = false;
            stirringTravel = 0f;
            if (i13Core && i13Core.HandsI10) i13Core.HandsI10.RevokeLabInput();
        }

        public int ActiveVesselCount => vesselStates.Count;
        public int SpawnedStarterToolCount
        {
            get
            {
                int c = receiver != null ? 1 : 0;
                for (int i = 0; i < extras.Length; i++)
                    if (extras[i] != null && extras[i].transform != receiver) c++;
                c += bottles.Count;
                return c;
            }
        }

        bool FreeLabActive => freeLab && freeLab.gameObject.activeSelf;

        /// <summary>
        /// Pure testable gate for physical bottle tilt pouring (Issue #5 / #3):
        /// uses the exact same tracking, anchor, hand-ownership & direct-input eligibility gate as two-hand pouring
        /// so pouring stops IMMEDIATELY on hand loss, anchor loss, bottle-off-beaker, or tracking loss.
        /// </summary>
        public static float EvaluatePhysicalTiltPour(
            bool capOpen,
            float tiltDegreesFromUp,
            bool isOverReceiver,
            double remainingVolumeMl,
            bool worldAnchorsAvailable = true,
            bool directInputActive = false,
            bool labAnchoredOrHeld = true)
        {
            if (!worldAnchorsAvailable || directInputActive || !labAnchoredOrHeld || !float.IsFinite(tiltDegreesFromUp) || !double.IsFinite(remainingVolumeMl)) return 0f;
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

            if (hasFe && hasHCl && ids.Length == 2)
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

            if (hasFeCl3 && hasNaOH && ids.Length == 2)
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

            if (hasCuSO4 && hasNH3 && ids.Length == 2)
            {
                // Qualitative teaching model: use four ligands per copper as the
                // visual transition to excess ammonia, not an equilibrium solver.
                if (cup.Amount("NH3") > 4d * cup.Amount("CuSO4"))
                    return new FreeLabReactionOutcome(0,
                        "Amoniac dư làm tan kết tủa, tạo dung dịch xanh lam thẫm.",
                        "Cu(OH)₂ + 4NH₃ ⇌ [Cu(NH₃)₄]²⁺ + 2OH⁻",
                        "Amoniac là phối tử tạo phức tan với ion đồng(II). Đây là mô phỏng định tính.",
                        0d, new Color(.06f, .13f, .65f, .88f), false, false);
                return new FreeLabReactionOutcome(0,
                    "Xuất hiện kết tủa Cu(OH)₂ xanh nhạt.",
                    "Cu²⁺ + 2NH₃ + 2H₂O ⇌ Cu(OH)₂↓ + 2NH₄⁺",
                    "NH₃ là bazơ yếu. Quan sát sự thay đổi khi có NH₃ dư.",
                    0d, new Color(.39f, .75f, .92f, .78f), false, true);
            }

            if (ids.Length == 2 && ids.Contains("Protein") && ids.Contains("Biuret"))
                return new FreeLabReactionOutcome(0, "Phản ứng màu biuret · dung dịch chuyển tím.",
                    "Protein + thuốc thử biuret → phức màu tím",
                    "Trong môi trường kiềm, ion đồng(II) tạo phức với các liên kết peptit. Đây là phép thử định tính.",
                    0d, new Color(.52f, .27f, .74f, .82f), false, false);

            if (hasStarch && hasI2 && ids.Length == 2)
            {
                return new FreeLabReactionOutcome(
                    0,
                    "Phản ứng màu đặc trưng: hồ tinh bột gặp I₂ chuyển xanh tím.",
                    "Tinh bột (amilozơ) + I₂ → phức màu xanh tím",
                    "Chuỗi polyiodua nằm trong cấu trúc xoắn của amilozơ và tạo màu xanh tím.",
                    0d,
                    new Color(0.18f, 0.15f, 0.46f, 0.88f),
                    evolvesGas: false,
                    hasPrecipitate: false);
            }

            if (hasFeSO4 && hasKMnO4 && !hasH2SO4 && ids.Length == 2)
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

            if (hasFeSO4 && hasKMnO4 && hasH2SO4 && ids.Length == 3)
            {
                double nRxn = Math.Min(cup.Amount("H2SO4") / 4d, Math.Min(cup.Amount("FeSO4") / 5d, cup.Amount("KMnO4")));
                bool pink = cup.Amount("KMnO4") > nRxn + 1e-9;
                return new FreeLabReactionOutcome(
                    0,
                    pink ? "Còn màu của ion pemanganat chưa phản ứng." :
                    "Ion pemanganat mất màu khi oxi hóa Fe²⁺ trong môi trường axit.",
                    $"10FeSO₄ + 2KMnO₄ + 8H₂SO₄ → 5Fe₂(SO₄)₃ + 2MnSO₄ + K₂SO₄ + 8H₂O · {nRxn * 1000d:F2} mmol",
                    "Vi mô: MnO₄⁻ (+7) nhận 5e⁻ → Mn²⁺ (+2); Fe²⁺ nhường 1e⁻ → Fe³⁺.",
                    nRxn,
                    pink ? new Color(.95f, .62f, .79f, .8f) : new Color(0.86f, 0.82f, 0.68f, 0.78f),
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

        FreeLabReactionOutcome EvaluateWithCatalog(I13Solution cup)
        {
            var result = EvaluateFreeLabReaction(cup);
            if (result.OutcomeCode != 3 || cup == null || reactions == null) return result;
            var ids = cup.Constituents.ToArray();
            foreach (var rule in reactions)
            {
                if (rule.reactants == null || !rule.reactants.All(ids.Contains) ||
                    ids.Any(id => !rule.reactants.Contains(id) && !(rule.requiredAlso?.Contains(id) ?? false))) continue;
                if (rule.outcome == "missing_condition" || (rule.requiredAlso?.Any(id => !ids.Contains(id)) ?? false))
                    return new FreeLabReactionOutcome(2, "Thiếu điều kiện. " + rule.missingConditionNote,
                        "", rule.microNote, 0d, result.LiquidTint, false, false);
                if (rule.outcome == "no_reaction")
                    return new FreeLabReactionOutcome(1, "Không phản ứng trong điều kiện mô hình đang xét.",
                        "", rule.microNote, 0d, result.LiquidTint, false, false);
            }
            return result;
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
            if (i13Core && i13Core.HandsI10) i13Core.HandsI10.SetLabMode(true);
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
            freeLabToolsCab = tools;
            freeLabChemicalsCab = chemicals;
            // Ensure solid bench worktop collider so released Rigidbody tools land cleanly on the bench top (y = 0.78m)
            if (bench && !bench.GetComponentInChildren<Collider>(true))
            {
                var benchCol = bench.AddComponent<BoxCollider>();
                benchCol.center = new Vector3(0f, 0.39f, 0f);
                benchCol.size = new Vector3(1.40f, 0.78f, 0.72f);
            }
            worktop = bench ? bench.GetComponentInChildren<BoxCollider>() : null;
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

            // V25.3: Select a horizontal plane that ACTUALLY FITS the full lab (or compact bench) footprint,
            // and automatically re-poll in UpdateFreeLab() when ARCore discovers horizontal planes after room entry!
            FreeLabAnchoredToPlane = false;
            anchorAttemptInFlight = false;
            FreeLabAnchorStatus = "6DoF · Đang quét mặt phẳng ngang phù hợp để neo bàn Hóa...";
            // Start anchoring only after the entire lab has been initialized.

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
            I13Panel.Action(statusPanel, "Mở nắp", -124, -214, 114, () => { if (LabReady() && !pausedFlow && !Held(sourceBottle)) bottleGrip?.Toggle(); UpdateFreeStatus(); });
            I13Panel.Action(statusPanel, "Cách rót", 0, -214, 116, () =>
                I13Panel.Set(statusPanel, "Equation", "Rót từng chai đã mở nắp vào cốc. Chạm pipet để đổi liều trước khi dùng."));
            I13Panel.Action(statusPanel, "Về bài", 124, -214, 114, CloseFreeLab);
            I13Panel.Bind(statusPanel, "BtnPause", () => {
                pausedFlow = !pausedFlow;
                CancelLabActions();
                I13Panel.Set(statusPanel, "BtnPause/Label", pausedFlow ? "Tiếp tục" : "Tạm dừng");
            });
            I13Panel.Bind(statusPanel, "BtnReset", () => { if (LabReady() && !i13Core.HandsI10.IsHandBusy) ResetFreeLab(); });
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
            TryAutoAnchorFreeLabToFittingPlane(fallbackWorldPos);
            return true;
        }

        void TryAutoAnchorFreeLabToFittingPlane(Vector3 fallbackWorldPos)
        {
            if (!freeLab || FreeLabAnchoredToPlane || anchorAttemptInFlight || !i13Core || !i13Core.Placer)
                return;

            if (i13Core.CameraMode && i13Core.CameraMode.RgbActive)
            {
                FreeLabAnchorStatus = "3DoF · Bàn ảo · Không neo";
                return;
            }
            var placer = i13Core.Placer;
            Pose planePose;
            Vector2 planeSize;
            string selectedPlaneId;
            bool compactBenchOnly = false;
            bool foundFitting = placer.TryGetBestFittingHorizontalSurface(
                FullLabRequiredFootprintMeters, new Vector2(0f, 0.24f), faceAwayFromHead: true,
                out planePose, out planeSize, out _, out selectedPlaneId, preferFloor: true, requireFloor: true);
            if (!foundFitting)
            {
                foundFitting = placer.TryGetBestFittingHorizontalSurface(
                    BenchRequiredFootprintMeters, Vector2.zero, faceAwayFromHead: true,
                    out planePose, out planeSize, out _, out selectedPlaneId, preferFloor: true, requireFloor: true);
                if (foundFitting) compactBenchOnly = true;
            }
            // If no confirmed floor fits, retain the exact footprint gate on other real horizontal surfaces.
            if (!foundFitting)
            {
                foundFitting = placer.TryGetBestFittingHorizontalSurface(
                    BenchRequiredFootprintMeters, Vector2.zero, faceAwayFromHead: true,
                    out planePose, out planeSize, out _, out selectedPlaneId);
                if (foundFitting) compactBenchOnly = true;
            }

            if (!foundFitting)
            {
                if (freeLab.parent != null && freeLab.parent == transform)
                    CardboardXR.Stereo.AnchorPlacer.PlaceInWorldFallback(freeLab, new Pose(fallbackWorldPos, world.rotation));
                FreeLabAnchorStatus = placer.ConfirmedHorizontalPlaneCount > 0
                    ? "6DoF · Đã thấy mặt phẳng nhưng chưa đủ rộng cho bàn Hóa (quét rộng thêm mặt sàn/bàn)"
                    : "6DoF · Đang quét mặt phẳng ngang thực tế...";
                return;
            }

            anchorAttemptInFlight = true;
            Debug.Log($"[ChemistryAnchor] candidate {selectedPlaneId} {planeSize.x:F2}x{planeSize.y:F2}m compact={compactBenchOnly}");
            if (compactBenchOnly)
            {
                if (freeLabToolsCab) freeLabToolsCab.SetActive(false);
                if (freeLabChemicalsCab) freeLabChemicalsCab.SetActive(false);
            }
            FreeLabAnchorStatus = compactBenchOnly
                ? "6DoF · Đang neo bàn gọn lên mặt phẳng thực tế..."
                : "6DoF · Đang neo bàn & tủ Hóa lên mặt phẳng thực tế...";
            var reqSize = compactBenchOnly ? BenchRequiredFootprintMeters : FullLabRequiredFootprintMeters;
            var reqCenter = compactBenchOnly ? Vector2.zero : new Vector2(0f, 0.24f);
            placer.AnchorExistingObjectAsync(
                freeLab.gameObject, planePose.position, planePose.up,
                onDone: (anchored, reason) => {
                    anchorAttemptInFlight = false;
                    if (!this || !freeLab) return;
                    FreeLabAnchoredToPlane = anchored;
                    Debug.Log($"[ChemistryAnchor] success={anchored} plane={selectedPlaneId} reason={reason}");
                    if (anchored)
                    {
                        FreeLabAnchorStatus = compactBenchOnly
                            ? "6DoF · Đã neo bàn gọn lên mặt phẳng thực"
                            : "6DoF · Đã neo bàn & tủ Hóa lên mặt phẳng thực";
                    }
                    else
                    {
                        if (freeLabToolsCab) freeLabToolsCab.SetActive(true);
                        if (freeLabChemicalsCab) freeLabChemicalsCab.SetActive(true);
                        FreeLabAnchorStatus = $"6DoF · Chờ mặt phẳng ổn định ({reason})";
                    }
                },
                faceAwayFromHead: true,
                onLost: reason => {
                    anchorAttemptInFlight = false;
                    if (!this || !freeLab) return;
                    FreeLabAnchoredToPlane = false;
                    if (FreeLabActive) CancelLabActions();
                    if (freeLabToolsCab) freeLabToolsCab.SetActive(true);
                    if (freeLabChemicalsCab) freeLabChemicalsCab.SetActive(true);
                    FreeLabAnchorStatus = $"6DoF · Mất neo bàn Hóa ({reason}) · quét lại mặt phẳng để phục hồi";
                },
                requiredFootprintSizeMeters: reqSize,
                requiredFootprintCenterXZ: reqCenter,
                requiredSupportPlaneId: selectedPlaneId);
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
            // V25.3: Attach I10HandTarget + ScreenHoldTarget so H09 hand rays (World() tap) can directly
            // open and interact with BOTH Tools and Reagents cabinets by hand!
            var target = cabinet.GetComponent<I10HandTarget>() ?? cabinet.AddComponent<I10HandTarget>();
            BindLabTarget(target, targetShelf == 0 ? "Tủ dụng cụ" : "Tủ hóa chất", true);
            var hold = cabinet.GetComponent<CardboardXR.Interaction.ScreenHoldTarget>()
                       ?? cabinet.AddComponent<CardboardXR.Interaction.ScreenHoldTarget>();
            hold.BeginHold = () => { if (LabReady()) OpenFreeShelf(targetShelf); };

            if (targetShelf == 0)
            {
                for (int i = 0; i < Equipment.Length; i++)
                {
                    int index = i;
                    CabinetObject(cabinet.transform, i, Equipment[i].Prefab, Equipment[i].Name,
                        () => TakeEquipment(index));
                }
            }
            else RefreshReagents(catalog, 0);
        }

        Transform reagentDisplay;
        Chemical[] shownList;
        int shownStart = -1;

        void RefreshReagents(Chemical[] list, int start)
        {
            if (!freeLabChemicalsCab || list == null ||
                reagentDisplay && list == shownList && start == shownStart) return;
            if (reagentDisplay) Retire(reagentDisplay);
            reagentDisplay = new GameObject("Kệ hóa chất").transform;
            reagentDisplay.SetParent(freeLabChemicalsCab.transform, false);
            shownList = list;
            shownStart = start;
            for (int i = 0; i < 6 && start + i < list.Length; i++)
            {
                var chemical = list[start + i];
                CabinetObject(reagentDisplay, i, BottlePrefab(chemical), chemical.nameVi, () => PlaceChemical(chemical));
            }
        }

        // Bounds in local coordinates remain stable when the plane anchor changes yaw.
        static Bounds ItemBounds(Transform root)
        {
            var bounds = new Bounds();
            bool first = true;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var box = renderer.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var point = root.InverseTransformPoint(renderer.transform.TransformPoint(new Vector3(
                        (i & 1) == 0 ? box.min.x : box.max.x, (i & 2) == 0 ? box.min.y : box.max.y,
                        (i & 4) == 0 ? box.min.z : box.max.z)));
                    if (first) bounds = new Bounds(point, Vector3.zero);
                    else bounds.Encapsulate(point);
                    first = false;
                }
            }
            return bounds;
        }

        void CabinetObject(Transform parent, int index, string key, string label, Action pick)
        {
            var slot = new GameObject(label);
            slot.transform.SetParent(parent, false);
            slot.transform.localPosition = new Vector3((index % 3 - 1) * .22f, 1.34f - index / 3 * .30f, -.34f);
            var display = CreateItem(key, slot.transform);
            if (!display) { Destroy(slot); return; }
            foreach (var c in display.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var body in display.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
            foreach (var t in display.GetComponentsInChildren<I10HandTarget>(true)) t.enabled = false;
            var bounds = ItemBounds(slot.transform);
            float scale = .155f / Mathf.Max(.001f, bounds.size.x, bounds.size.y, bounds.size.z);
            display.transform.localScale *= scale;
            display.transform.localPosition -= bounds.center * scale;
            slot.AddComponent<BoxCollider>().size = Vector3.Max(bounds.size * scale, Vector3.one * .07f);
            BindLabTarget(slot.AddComponent<I10HandTarget>(), label, true);
            slot.AddComponent<CardboardXR.Interaction.ScreenHoldTarget>().BeginHold = () => {
                if (LabReady()) pick();
            };
        }

        GameObject CreateItem(string key, Transform parent)
        {
            if (key != "LabFunnel")
            {
                var prefab = I13Prefab.Get(key) ?? MrHome.TryLoadCatalogPrefab?.Invoke(key);
                if (!prefab) return null;
                var clone = Instantiate(prefab, parent, false);
                clone.transform.localPosition = Vector3.zero;
                TryApplyPolyHavenVisual(key, clone);
                return clone;
            }
            // Open, tapered wall plus stem, with a single convex proxy on the handle.
            var funnel = new GameObject("Phễu");
            funnel.transform.SetParent(parent, false);
            var material = Resources.Load<Material>("I13/UrpPracticeLit");
            for (int i = 0; i <= 16; i++)
            {
                bool stem = i == 16;
                var wall = GameObject.CreatePrimitive(stem ? PrimitiveType.Cylinder : PrimitiveType.Cube);
                wall.GetComponent<Collider>().enabled = false;
                wall.transform.SetParent(funnel.transform, false);
                var yaw = Quaternion.Euler(0f, i * 22.5f, 0f);
                wall.transform.localPosition = stem ? Vector3.up * .03f : yaw * new Vector3(0, .084f, .025f);
                wall.transform.localRotation = stem ? Quaternion.identity : yaw * Quaternion.Euler(36, 0, 0);
                wall.transform.localScale = stem ? new Vector3(.014f, .03f, .014f) : new Vector3(.017f, .06f, .002f);
                if (material) wall.GetComponent<Renderer>().sharedMaterial = material;
            }
            var shape = funnel.AddComponent<BoxCollider>();
            shape.center = Vector3.up * .06f;
            shape.size = new Vector3(.07f, .12f, .07f);
            return funnel;
        }

        // Replace only the close-up visual LOD. Keep the existing authored
        // collider, rim/mouth anchors, physics, capacity and low-cost LOD1.
        // The downloaded CC0 FBX units vary, so fit to explicit authored bounds
        // rather than trusting the source object's scene placement/scale.
        public static bool TryFitVisualBounds(Bounds source, Bounds target, out Vector3 scale, out Vector3 offset)
        {
            scale = offset = Vector3.zero;
            var d = source.size;
            var size = target.size;
            if (!(d.x > 1e-6f && d.y > 1e-6f && d.z > 1e-6f &&
                  size.x > 1e-6f && size.y > 1e-6f && size.z > 1e-6f)) return false;
            scale = new Vector3(size.x/d.x, size.y/d.y, size.z/d.z);
            float largest = Mathf.Max(scale.x, scale.y, scale.z);
            float smallest = Mathf.Min(scale.x, scale.y, scale.z);
            if (!float.IsFinite(largest) || !float.IsFinite(smallest) || smallest <= 0f ||
                largest / smallest > 1.8f) return false;
            offset = target.center - Vector3.Scale(source.center, scale);
            return float.IsFinite(offset.x) && float.IsFinite(offset.y) && float.IsFinite(offset.z);
        }

        static MeshRenderer MountCC0Visual(GameObject item, GameObject source, MeshFilter mesh, Bounds target)
        {
            if (!mesh || !mesh.sharedMesh || !mesh.TryGetComponent<MeshRenderer>(out var sourceRenderer)) return null;
            var visual = new GameObject("CC0 " + mesh.name).transform;
            visual.SetParent(item.transform, false);
            var child = new GameObject("Mesh");
            child.transform.SetParent(visual, false);
            child.transform.localRotation = Quaternion.Inverse(source.transform.rotation) * mesh.transform.rotation;
            child.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = sourceRenderer.sharedMaterials;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (!TryFitVisualBounds(ItemBounds(visual), target, out var scale, out var offset))
            {
                visual.gameObject.SetActive(false);
                Destroy(visual.gameObject);
                return null;
            }
            visual.localScale = scale;
            visual.localPosition = offset;
            return renderer;
        }

        static void TryApplyPolyHavenVisual(string key, GameObject item)
        {
            if (!item.TryGetComponent<LODGroup>(out var group)) return;
            var lods = group.GetLODs();
            if (lods.Length < 2 || lods[0].renderers == null || lods[0].renderers.Length == 0) return;
            var target = ItemBounds(item.transform);
            var original = lods[0].renderers;
            GameObject source;
            MeshFilter mesh;
            MeshRenderer[] replacement;
            if (key == "MR01_Chem_Bench")
            {
                source = I13Prefab.Get("CC0_Chem_SchoolBench");
                if (!source) return;
                mesh = source.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.sharedMesh);
                // Two school desks side by side retain the lab bench footprint,
                // floor contact and working height without stretching one desk.
                var half = target.size;
                half.x *= .5f;
                replacement = new[] {
                    MountCC0Visual(item, source, mesh, new Bounds(target.center - Vector3.right * half.x * .5f, half)),
                    MountCC0Visual(item, source, mesh, new Bounds(target.center + Vector3.right * half.x * .5f, half)) };
            }
            else
            {
                string meshName = key == "MR01_Chem_Beaker250ml" ? "chemistry_set_beaker_med" :
                    key == "MR01_Chem_TestTube20ml" ? "chemistry_set_test_tube_a" : null;
                if (meshName == null) return;
                source = I13Prefab.Get("CC0_Chem_GlasswareKit");
                if (!source) return;
                mesh = source.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name == meshName && m.sharedMesh);
                replacement = new[] { MountCC0Visual(item, source, mesh, target) };
            }
            if (replacement.Any(r => !r))
            {
                foreach (var r in replacement) if (r)
                {
                    r.transform.parent.gameObject.SetActive(false);
                    Destroy(r.transform.parent.gameObject);
                }
                return;
            }
            lods[0].renderers = replacement;
            group.SetLODs(lods);
            foreach (var r in original) if (r) r.enabled = false;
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
            if (!LabReady() || Held(sourceBottle) || catalog == null) return;
            var fe = catalog.FirstOrDefault(c => c.id == "Fe");
            var hcl = catalog.FirstOrDefault(c => c.id == "HCl");
            // Only stage existing supplies. Even the shortcut must use the physical transfer path.
            if (fe != null) PlaceChemical(fe);
            if (hcl != null) PlaceChemical(hcl);
            ShowFreePanel(LessonView.LabExperiment);
            UpdateFreeStatus();
            UpdateFreeLabVisuals();
        }

        void CloseFreeLab()
        {
            DismissFreeLabAura();
            CancelLabActions();
            if (i13Core) i13Core.HandsI10.SetLabMode(false);
            freeLab.gameObject.SetActive(false);
            world.gameObject.SetActive(true);
            SyncLessonContext();
        }

        public void OpenFreeKnowledgeAura()
        {
            if (aura || !freeLab) return;
            CancelLabActions();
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
            var item = CreateItem(key, freeLab);
            if (!item) return null;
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
            if (shelf == 1) RefreshReagents(list, pageIndex * rows.Length);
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
            if (!LabReady() || picked < 0) return;
            if (shelf == 0)
            {
                TakeEquipment(picked);
                return;
            }
            var list = filteredCatalog ?? catalog;
            if (list == null || picked >= list.Length) return;
            PlaceChemical(list[picked]);
        }

        void TakeEquipment(int kind)
        {
            if (!LabReady() || kind < 0 || kind >= Equipment.Length) return;
            int slot = kind;
            if (kind < 3 && extras[kind] && extras[kind].transform.localPosition.y >= -.1f)
            {
                int second = Equipment.Length + kind;
                if (!extras[second] || extras[second].transform.localPosition.y < -.1f)
                    slot = second;
                else
                {
                    I13Panel.Set(statusPanel, "Equation", "Đã có hai bình cùng loại. Chạm bình cần dùng hoặc cất bình trống.");
                    return;
                }
            }
            SpawnAtSlot(kind,slot,null);
        }

        public GameObject SpawnEquipmentByIndex(int equipIdx, Vector3? customLocalPos = null)
            => SpawnAtSlot(equipIdx, equipIdx, customLocalPos);

        GameObject SpawnAtSlot(int equipIdx, int slot, Vector3? customLocalPos)
        {
            if (equipIdx < 0 || equipIdx >= Equipment.Length) return null;
            bool isVessel = equipIdx == 0 || equipIdx == 1 || equipIdx == 2;

            // V25.3 CRITICAL LAB STATE FIX:
            // NEVER destroy or erase an existing reaction vessel or its experiment results when spawning
            // or switching to another vessel/tool! Each vessel keeps its own independent ChemVesselState!
            if (extras[slot] && Held(extras[slot].transform)) return extras[slot];

            Vector3 pos = customLocalPos ?? new Vector3(-.48f + equipIdx * .12f, .80f, -.26f);
            if (slot != equipIdx) pos.z -= .14f;
            if (extras[slot] != null)
            {
                // Recover dropped glassware without replacing the vessel or losing its contents.
                var vessel = extras[slot].transform;
                if (vessel.localPosition.y < -.1f)
                {
                    if (vessel.TryGetComponent<Rigidbody>(out var body)) body.isKinematic = true;
                    vessel.SetLocalPositionAndRotation(pos, Quaternion.identity);
                }
                // If that vessel already exists on the bench, switch active receiver focus to it WITH ITS EXISTING CONTENTS INTACT!
                if (isVessel) ActivateVesselAsReceiver(extras[slot].transform, equipIdx == 2 ? 20 : 250);
                UpdateFreeStatus();
                UpdateFreeLabVisuals();
                return extras[slot];
            }

            var item = Place(Equipment[equipIdx].Prefab, pos);
            if (!item) return null;
            if (equipIdx == 6 || equipIdx == 8)
            {
                var bounds = ItemBounds(item.transform);
                float max = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                if (max > .0001f) item.transform.localScale = Vector3.one * ((equipIdx == 6 ? .52f : .18f) / max);
                item.transform.localPosition -= Vector3.up * (bounds.min.y * item.transform.localScale.y);
                foreach (var shape in item.GetComponentsInChildren<Collider>()) shape.enabled = false;
                var box = item.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;
            }
            EnsureSolidConvexCollider(item);
            extras[slot] = item;
            var handTarget = item.GetComponent<I10HandTarget>() ?? item.AddComponent<I10HandTarget>();
            handTarget.EnableGravityOnRelease();
            BindLabTarget(handTarget, Equipment[equipIdx].Name + (slot == equipIdx ? "" : " · 2"));
            int capturedIdx = equipIdx;
            if (isVessel)
            {
                // Tapping any vessel on the bench selects it as the active receiver without wiping any vessel!
                var selectHold = item.GetComponent<CardboardXR.Interaction.ScreenHoldTarget>()
                                 ?? item.AddComponent<CardboardXR.Interaction.ScreenHoldTarget>();
                var vesselTf = item.transform;
                int capMl = capturedIdx == 2 ? 20 : 250;
                selectHold.BeginHold = () => {
                    if (!LabReady()) return;
                    ActivateVesselAsReceiver(vesselTf, capMl);
                    UpdateFreeStatus();
                    UpdateFreeLabVisuals();
                };
                ActivateVesselAsReceiver(vesselTf, capMl);
            }
            if (equipIdx == 4)
            {
                var tip = item.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "TipDropOrigin");
                var measure = item.GetComponent<CardboardXR.Interaction.ScreenHoldTarget>() ??
                    item.AddComponent<CardboardXR.Interaction.ScreenHoldTarget>();
                void DoseLabel() => handTarget.LabLabel = $"Pipet · {dropper.VolumeMl:F2}/3 mL · liều {pipetteDose:F2} mL";
                DoseLabel();
                measure.BeginHold = () =>
                {
                    if (!LabReady() || Held(item.transform) || pausedFlow) return;
                    pipetteDose = pipetteDose >= 1d ? .1d : pipetteDose < .5d ? .5d : 1d;
                    DoseLabel();
                    I13Panel.Set(statusPanel,"Equation",handTarget.LabLabel);
                };
                handTarget.OnHandRelease = released =>
                {
                    if (TryStoreItemInNearestCabinet(released)) return true;
                    if (!tip || !LabReady() || i13Core.Gaze.DirectInputActive) return false;
                    if (!UseDropper(tip.position)) return false;
                    DoseLabel();
                    UpdateFreeLabVisuals();
                    UpdateFreeStatus();
                    return false; // delivery is not a socket: retain gravity on release
                };
                handTarget.LabLabel = "Pipet · 0 / 3 mL";
            }
            if (equipIdx == 5)
            {
                rod = item.transform;
                previousRodTip = rod.position;
            }
            UpdateFreeStatus();
            UpdateFreeLabVisuals();
            return item;
        }

        static void EnsureSolidConvexCollider(GameObject go)
        {
            if (!go) return;
            bool hasValid = false;
            foreach (var c in go.GetComponentsInChildren<Collider>())
            {
                if (!c.enabled || c.isTrigger) continue;
                if (c is BoxCollider || c is SphereCollider || c is CapsuleCollider || (c is MeshCollider mc && mc.convex))
                {
                    hasValid = true;
                    break;
                }
            }
            if (!hasValid)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.06f, 0f);
                box.size = new Vector3(0.08f, 0.12f, 0.08f);
            }
        }

        void ActivateVesselAsReceiver(Transform vesselTf, int capacityMl)
        {
            if (!vesselTf) return;
            if (receiver != vesselTf)
            {
                tipInside = false;
                stirringTravel = 0f;
                foreach (var bubble in freeBubbles) if (bubble) bubble.gameObject.SetActive(false);
            }
            // Save current active receiver's delivered/mixed back to its state entry before switching:
            if (receiver != null && vesselStates.TryGetValue(receiver, out var prevState))
            {
                prevState.DeliveredMl = delivered;
                prevState.Mixed = mixed;
            }

            if (!vesselStates.TryGetValue(vesselTf, out var state))
            {
                state = new ChemVesselState
                {
                    Vessel = vesselTf,
                    Solution = new I13Solution(capacityMl),
                    DeliveredMl = 0d,
                    Mixed = false,
                };
                BuildVesselVisualsForState(state);
                vesselStates[vesselTf] = state;
            }

            receiver = state.Vessel;
            solutionInCup = state.Solution;
            overflow = state.Spill;
            delivered = state.DeliveredMl;
            mixed = state.Mixed;
            Array.Copy(state.Bubbles, freeBubbles, freeBubbles.Length);
        }

        void SelectBottle(Reagent entry)
        {
            if (sourceBottle == entry.Root) return;
            sourceBottle = entry.Root;
            bottleGrip = entry.Grip;
            remaining = entry.Stock;
        }

        static I13Solution Stock(System.Collections.Generic.Dictionary<string, I13Solution> inventory,
            string id, bool solid, double concentration)
        {
            if (inventory.TryGetValue(id, out var stock)) return stock; // zero is a valid, exhausted stock
            stock = new I13Solution(100);
            stock.Fill(id, solid ? 25d : 100d, solid ? 20d :
                concentration > 0d ? concentration : id == "H2O" ? 0d : .5d);
            inventory.Add(id, stock);
            return stock;
        }

        void PlaceChemical(Chemical item)
        {
            if (item == null || string.IsNullOrEmpty(item.id)) return;
            foreach (var placed in bottles.Values)
                if (placed.Id == item.id)
                {
                    if (!Held(placed.Root) && placed.Root.localPosition.y < -.1f)
                    {
                        if (placed.Root.TryGetComponent<Rigidbody>(out var body)) body.isKinematic = true;
                        placed.Root.SetLocalPositionAndRotation(BottlePosition(placed.Slot), Quaternion.identity);
                    }
                    if (!Held(sourceBottle)) SelectBottle(placed);
                    UpdateFreeStatus();
                    return;
                }
            int slot = 0;
            while (slot < 24 && bottles.Values.Any(existing => existing.Slot == slot)) slot++;
            if (slot == 24) { I13Panel.Set(statusPanel, "Equation", "Cất bớt chai vào tủ trước khi lấy thêm."); return; }
            bool isSolid = string.Equals(item.state, "solid", StringComparison.OrdinalIgnoreCase);
            var objectOnBench = Place(BottlePrefab(item), BottlePosition(slot));
            if (!objectOnBench) return;
            var root = objectOnBench.transform;
            EnsureSolidConvexCollider(objectOnBench);
            var owner = objectOnBench.GetComponent<I10HandTarget>() ?? objectOnBench.AddComponent<I10HandTarget>();
            owner.EnableGravityOnRelease();
            BindLabTarget(owner, item.nameVi);
            var lid = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "DetachedLid_TwoHand25");
            if (!lid)
            {
                // Safety fallback: guarantee DetachedLid_TwoHand25 always exists even on custom solid jars
                var lidGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                lidGo.name = "DetachedLid_TwoHand25";
                lidGo.transform.SetParent(root, false);
                lidGo.transform.localPosition = new Vector3(0f, 0.145f, 0f);
                lidGo.transform.localScale = new Vector3(0.056f, 0.012f, 0.056f);
                var litMat = Resources.Load<Material>("I13/UrpPracticeLit");
                if (lidGo.TryGetComponent<Renderer>(out var lr) && litMat != null) lr.sharedMaterial = litMat;
                lid = lidGo.transform;
            }
            else if (lid.GetComponentInChildren<Renderer>(true) == null)
            {
                // Add visible cap mesh onto MR01_Chem_BottleWideMouth's DetachedLid_TwoHand25 node
                var capVis = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                capVis.name = "CapMesh";
                if (capVis.TryGetComponent<Collider>(out var cc)) { cc.enabled = false; Destroy(cc); }
                capVis.transform.SetParent(lid, false);
                capVis.transform.localPosition = new Vector3(0f, 0.012f, 0f);
                capVis.transform.localScale = new Vector3(0.058f, 0.012f, 0.058f);
                var litMat = Resources.Load<Material>("I13/UrpPracticeLit");
                if (capVis.TryGetComponent<Renderer>(out var cr) && litMat != null) cr.sharedMaterial = litMat;
            }
            var nozzle = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PourMouth");
            if (!nozzle && lid)
            {
                nozzle = new GameObject("PourMouth").transform;
                nozzle.SetParent(root, false);
                nozzle.localPosition = lid.localPosition;
            }
            var entry = new Reagent { Root = root, Mouth = nozzle, Solid = isSolid, Id = item.id, Slot = slot,
                Stock = Stock(stockById, item.id, isSolid, item.defaultMolarity) };
            bottles.Add(root, entry);
            if (lid)
            {
                if (!lid.GetComponent<Collider>())
                {
                    var box = lid.gameObject.AddComponent<BoxCollider>();
                    box.size = new Vector3(.042f, .034f, .042f);
                }
                entry.Grip = new I13BottleGrip(lid, () => LabReady() && entry.Mouth && entry.Stock.VolumeMl > 0 &&
                    FindReceiver(entry.Mouth.position, false, false), rate =>
                {
                    entry.FlowLimit = Mathf.Clamp01(rate);
                });
                owner.Bottle = entry.Grip;
                lid.gameObject.AddComponent<CardboardXR.Interaction.ScreenHoldTarget>().BeginHold = () => { if (LabReady()) entry.Grip.Toggle(); };
            }

            objectOnBench.name = item.nameVi;
            if (!Held(sourceBottle)) SelectBottle(entry);
            UpdateFreeStatus();
        }

        static Vector3 BottlePosition(int index) => new(-.55f + index % 8 * .15f, .80f, .04f + index / 8 * .12f);
        static string BottlePrefab(Chemical item) => string.Equals(item.state, "solid", StringComparison.OrdinalIgnoreCase)
            ? "MR01_Chem_BottleWideMouth" : "MR01_Chem_BottleClear_DetachedCap";

        static bool NearNozzle(float x, float y, float z) =>
            y >= -.045f && y <= .018f && x*x + z*z <= .018f * .018f;

        static double Aspirate(I13Solution source, I13Solution bulb, I13Solution spill, double dose) =>
            source.Transfer(Math.Min(dose, Math.Max(0d, bulb.CapacityMl - bulb.VolumeMl)), bulb, spill);

        bool UseDropper(Vector3 tip)
        {
            foreach (var entry in bottles.Values)
            {
                if (!entry.Root || !entry.Mouth || entry.Solid || entry.Grip == null || !entry.Grip.Open ||
                    Vector3.Dot(entry.Root.up, Vector3.up) < .9f) continue;
                var delta = entry.Root.InverseTransformVector(tip - entry.Mouth.position);
                if (!NearNozzle(delta.x, delta.y, delta.z)) continue;
                return Aspirate(entry.Stock, dropper, discard, pipetteDose) > 0;
            }
            if (dropper.VolumeMl <= 0 || !FindReceiver(tip, true)) return false;
            return Deliver(dropper, pipetteDose);
        }

        readonly I13Solution discard = new(0);

        void BuildVesselVisualsForState(ChemVesselState state)
        {
            if (state == null || !state.Vessel) return;
            var targetVessel = state.Vessel;
            var litMat = Resources.Load<Material>("I13/UrpPracticeLit");
            freeVisualBlock ??= new MaterialPropertyBlock();

            var liq = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            liq.name = "FreeLab_LiquidMesh";
            if (liq.TryGetComponent<Collider>(out var c1)) { c1.enabled = false; Destroy(c1); }
            liq.transform.SetParent(targetVessel, false);
            liq.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            liq.transform.localScale = new Vector3(0.056f, 0.001f, 0.056f);
            state.LiquidRenderer = liq.GetComponent<Renderer>();
            if (litMat != null) state.LiquidRenderer.sharedMaterial = litMat;
            liq.SetActive(false);
            state.LiquidVisual = liq.transform;

            var ironMesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ironMesh.name = "FreeLab_SolidFe";
            if (ironMesh.TryGetComponent<Collider>(out var c2)) { c2.enabled = false; Destroy(c2); }
            ironMesh.transform.SetParent(targetVessel, false);
            ironMesh.transform.localPosition = new Vector3(0f, 0.014f, 0f);
            ironMesh.transform.localScale = new Vector3(0.024f, 0.012f, 0.018f);
            var ironR = ironMesh.GetComponent<Renderer>();
            if (litMat != null) ironR.sharedMaterial = litMat;
            freeVisualBlock.SetColor("_BaseColor", new Color(0.35f, 0.40f, 0.43f, 1f));
            ironR.SetPropertyBlock(freeVisualBlock);
            ironMesh.SetActive(false);
            state.SolidIronVisual = ironMesh.transform;

            var sediment = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            sediment.name = "FreeLab_Precipitate";
            sediment.GetComponent<Collider>().enabled = false;
            sediment.transform.SetParent(targetVessel, false);
            sediment.transform.localPosition = Vector3.up * .008f;
            state.SedimentRenderer = sediment.GetComponent<Renderer>();
            if (litMat) state.SedimentRenderer.sharedMaterial = litMat;
            state.Sediment = sediment.transform;
            sediment.SetActive(false);

            for (int i = 0; i < state.Bubbles.Length; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                b.name = "FreeLab_H2Bubble_" + i;
                if (b.TryGetComponent<Collider>(out var cb)) { cb.enabled = false; Destroy(cb); }
                b.transform.SetParent(targetVessel, false);
                b.transform.localScale = Vector3.one * 0.006f;
                var br = b.GetComponent<Renderer>();
                if (litMat != null) br.sharedMaterial = litMat;
                freeVisualBlock.SetColor("_BaseColor", new Color(0.86f, 0.98f, 1f, 0.9f));
                br.SetPropertyBlock(freeVisualBlock);
                b.SetActive(false);
                state.Bubbles[i] = b.transform;
            }
        }

        void EnsurePourStreamVisual(Reagent entry)
        {
            if (entry.Stream || !freeLab) return;
            var s = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            s.name = "FreeLab_PourStream";
            if (s.TryGetComponent<Collider>(out var c)) { c.enabled = false; Destroy(c); }
            s.transform.SetParent(freeLab, false);
            var litMat = Resources.Load<Material>("I13/UrpPracticeLit");
            var r = s.GetComponent<Renderer>();
            if (litMat != null) r.sharedMaterial = litMat;
            freeVisualBlock ??= new MaterialPropertyBlock();
            freeVisualBlock.SetColor("_BaseColor", new Color(0.78f, 0.93f, 0.96f, 0.85f));
            r.SetPropertyBlock(freeVisualBlock);
            s.SetActive(false);
            entry.Stream = s.transform;
        }

        void ResetFreeLab()
        {
            StopFreeFlow();
            foreach (var placed in bottles.Values)
            {
                if (placed.Stream) Retire(placed.Stream);
                if (placed.Root) Retire(placed.Root);
            }
            bottles.Clear();
            dropper = new I13Solution(3);
            foreach (var kv in vesselStates)
                if (kv.Key) Retire(kv.Key);
            vesselStates.Clear();
            stockById.Clear();
            stirringTravel = 0f;
            tipInside = false;
            foreach (var item in extras) if (item) Retire(item.transform);
            Array.Clear(extras, 0, extras.Length);
            pipetteDose = .5d;
            receiver = sourceBottle = rod = null;
            bottleGrip = null;
            remaining = null;
            freeGasActive = false;
            microHintExpanded = false;
            I13Panel.Set(statusPanel, "BtnPause/Label", "Tạm dừng");
            overflow = new I13Solution(10000);
            delivered = 0;
            mixed = pausedFlow = false;

            // V25.3 STARTER KIT WITHIN EASY ARM REACH (Section IV):
            // Never enter an empty Chemistry lab! Spawn a complete starter kit right on the front worktop:
            // Beaker 250 mL (+0.14m), Erlenmeyer 250 mL (+0.32m), TestTubeRack (-0.34m), TestTube 20 mL (-0.34m),
            // DropperPipette (-0.02m), StirringRod (+0.04m), and an HCl 1M reagent bottle (-0.18m).
            SpawnEquipmentByIndex(3, new Vector3(-0.36f, 0.80f, -0.10f)); // Giá ống nghiệm
            SpawnEquipmentByIndex(2, new Vector3(-0.36f, 0.84f, -0.10f)); // Ống nghiệm 20 mL
            SpawnEquipmentByIndex(4, new Vector3(-0.04f, 0.80f, -0.14f)); // Ống nhỏ giọt
            SpawnEquipmentByIndex(5, new Vector3( 0.04f, 0.80f, -0.14f)); // Que khuấy
            SpawnEquipmentByIndex(1, new Vector3( 0.30f, 0.80f, -0.06f)); // Bình tam giác 250 mL
            SpawnEquipmentByIndex(0, new Vector3( 0.14f, 0.80f, -0.08f)); // Cốc 250 mL (active receiver)

            if (catalog != null)
            {
                var starterHCl = catalog.FirstOrDefault(c => c.id == "HCl") ?? catalog.FirstOrDefault();
                if (starterHCl != null)
                    PlaceChemical(starterHCl);
            }

            UpdateFreeStatus();
            UpdateFreeLabVisuals();
        }

        static void Retire(Transform item)
        {
            if (!item) return;
            item.gameObject.SetActive(false);
            Destroy(item.gameObject);
        }

        // Opening height and radius in the authored vessel frame (metres).
        int VesselKind
        {
            get
            {
                for (int n=0;n<6;n++)
                {
                    int slot=VesselSlot(n);
                    if (extras[slot] && receiver==extras[slot].transform) return EquipmentKind(slot);
                }
                return 0;
            }
        }
        static float Rim(int kind) => kind == 2 ? .15f : kind == 1 ? .14f : .098f;
        static float Aperture(int kind) => kind == 2 ? .0115f : kind == 1 ? .017f : .0385f;
        public static bool MouthAligned(int kind, float x, float y, float z)
        {
            float tolerance = Aperture(kind) + .012f;
            return y >= Rim(kind) - .005f && y <= Rim(kind) + .18f && x*x + z*z <= tolerance*tolerance;
        }

        int ReceiverSlot(Vector3 point, bool pipette)
        {
            int best = -1;
            float distance = float.PositiveInfinity;
            for (int n = 0; n < 6; n++)
            {
                int i=VesselSlot(n), kind=EquipmentKind(i);
                if (!extras[i] || !extras[i].activeInHierarchy) continue;
                var vessel = extras[i].transform;
                if (Vector3.Dot(vessel.up, Vector3.up) < .9f) continue;
                var p = vessel.InverseTransformPoint(point);
                if (!MouthAligned(kind, p.x, p.y, p.z) || pipette && p.y > Rim(kind) + .045f) continue;
                float d = (point - vessel.TransformPoint(Vector3.up * Rim(kind))).sqrMagnitude;
                if (d < distance) { best = i; distance = d; }
            }
            return best;
        }

        bool FindReceiver(Vector3 point, bool pipette, bool activate = true)
        {
            int best = ReceiverSlot(point, pipette);
            if (best < 0) return false;
            if (activate && receiver != extras[best].transform) ActivateVesselAsReceiver(extras[best].transform, EquipmentKind(best) == 2 ? 20 : 250);
            return true;
        }

        void StopFreeFlow()
        {
            foreach (var entry in bottles.Values)
            {
                entry.FlowLimit = 0;
                if (entry.Stream) entry.Stream.gameObject.SetActive(false);
            }
        }

        void RetireStream(Transform item)
        {
            if (bottles.TryGetValue(item, out var entry) && entry.Stream) Retire(entry.Stream);
        }

        public string ActivePointedItemLabel => FreeLabActive && i13Core && i13Core.HandsI10
            ? i13Core.HandsI10.FocusLabel : "";

        // Coordinates relative to the authored cabinet's feet, not a sphere at floor level.
        public static bool InCabinetReach(float x, float y, float z, float reach) =>
            reach > 0 && reach <= .5f && Math.Abs(x) <= .60f && y >= .38f && y <= 1.67f &&
            z >= -.243f - reach && z <= .22f;

        public bool TryStoreItemInNearestCabinet(Transform item, float maxRadiusMeters = .34f)
        {
            if (!item || !LabReady() || Held(item)) return false;
            bool reagent = bottles.ContainsKey(item);
            int index = Array.FindIndex(extras, x => x && x.transform == item);
            if (index == 4 && dropper.VolumeMl > 0) return false;
            if (!reagent && index < 0) return false;
            if (vesselStates.TryGetValue(item, out var state) && state.Solution.VolumeMl > 0d) return false;
            var cabinet = reagent ? freeLabChemicalsCab : freeLabToolsCab;
            if (!cabinet || !cabinet.activeInHierarchy) return false;
            var local = cabinet.transform.InverseTransformPoint(item.position);
            if (!InCabinetReach(local.x, local.y, local.z, maxRadiusMeters)) return false;
            if (index >= 0) extras[index] = null;
            if (reagent) { RetireStream(item); bottles.Remove(item); }
            if (item == sourceBottle)
            {
                sourceBottle = null;
                bottleGrip = null;
                remaining = null;
            }
            if (item == rod) { rod = null; tipInside = false; }
            vesselStates.Remove(item);
            if (item == receiver)
            {
                StopFreeFlow();
                receiver = null;
                solutionInCup = null;
                delivered = 0;
                mixed = false;
                overflow = null;
                for (int n = 0; n < 6; n++)
                {
                    int i=VesselSlot(n);
                    if (extras[i]) { ActivateVesselAsReceiver(extras[i].transform, EquipmentKind(i) == 2 ? 20 : 250); break; }
                }
            }
            Retire(item);
            UpdateFreeStatus();
            return true;
        }

        void PollFreeLabAutoAnchorAndCabinets()
        {
            // V25.3: Auto-anchor onto a fitting horizontal plane as soon as ARCore discovers one after room entry!
            if (!FreeLabAnchoredToPlane && !anchorAttemptInFlight && Time.unscaledTime >= nextPlaneAnchorPoll)
            {
                nextPlaneAnchorPoll = Time.unscaledTime + 0.75f;
                var fallbackWorldPos = world != null ? (world.position + world.rotation * FallbackWorldForwardOffset) : Vector3.zero;
                TryAutoAnchorFreeLabToFittingPlane(fallbackWorldPos);
            }

            // Only an authenticated hand release can return an item to a cabinet.
        }

        public static bool AdvanceStir(bool held, bool inside, float travel, ref bool previousInside, ref float distance)
        {
            if (!held || !inside || !previousInside || !(travel >= 0 && travel <= .075f))
                distance = 0;
            else if (travel >= .002f) distance += travel;
            previousInside = held && inside;
            return distance >= .035f;
        }

        string displayedAnchorStatus;
        // Transfer into the actual vessel even when the status panel follows the other hand.
        static bool TransferFlow(I13Solution source, ChemVesselState sink, float rate, float seconds)
        {
            if (source == null || sink?.Solution == null || !float.IsFinite(rate) || rate <= 0 ||
                !float.IsFinite(seconds) || seconds <= 0) return false;
            double added = source.Transfer(Math.Min(rate, 1f) * 25d * Math.Min(seconds, .05f), sink.Solution, sink.Spill);
            if (added <= 0) return false;
            sink.DeliveredMl += added;
            sink.Mixed = false;
            return true;
        }

        ChemVesselState StepBottle(Reagent entry)
        {
            if (!entry.Root || !entry.Root.gameObject.activeInHierarchy || !entry.Mouth ||
                entry.Grip == null || !i13Core.HandsI10.CanPour(entry.Grip)) return null;
            int slot = ReceiverSlot(entry.Mouth.position, false);
            if (slot < 0 || !vesselStates.TryGetValue(extras[slot].transform, out var sink)) return null;
            float rate = EvaluatePhysicalTiltPour(entry.Grip.Open, Vector3.Angle(entry.Root.up, Vector3.up),
                true, entry.Stock.VolumeMl, true, false);
            if (entry.FlowLimit > 0) rate = Mathf.Min(entry.FlowLimit, rate);
            if (!TransferFlow(entry.Stock, sink, rate, Time.deltaTime)) return null;
            if (sink.Vessel == receiver)
            {
                delivered = sink.DeliveredMl;
                mixed = tipInside = false;
                stirringTravel = 0;
            }
            return sink;
        }

        void UpdatePouring()
        {
            bool ready = LabReady() && i13Core.HandsI10 && !i13Core.Gaze.DirectInputActive;
            Reagent focus = null;
            ChemVesselState destination = null;
            foreach (var entry in bottles.Values)
            {
                var sink = ready ? StepBottle(entry) : null;
                UpdatePourStreamVisual(entry, sink);
                if (sink == null || focus != null && sourceBottle != entry.Root) continue;
                focus = entry;
                destination = sink;
            }
            if (focus != null)
            {
                bool changed = sourceBottle != focus.Root || receiver != destination.Vessel;
                SelectBottle(focus);
                if (receiver != destination.Vessel)
                    ActivateVesselAsReceiver(destination.Vessel, (int)destination.Solution.CapacityMl);
                if (changed || Time.unscaledTime >= nextStatus)
                {
                    nextStatus = Time.unscaledTime + .15f;
                    UpdateFreeStatus();
                }
            }
        }

        void UpdateFreeLab()
        {
            UpdatePouring();
            PollFreeLabAutoAnchorAndCabinets();
            if (displayedAnchorStatus != FreeLabAnchorStatus)
            {
                displayedAnchorStatus = FreeLabAnchorStatus;
                UpdateFreeStatus();
            }
            UpdateAllVesselVisuals();

            if (!rod || !receiver || solutionInCup == null || solutionInCup.VolumeMl <= 0) return;
            var offset = receiver.InverseTransformPoint(rod.position);
            float radius = Aperture(VesselKind);
            bool inside = new Vector2(offset.x, offset.z).sqrMagnitude < radius * radius &&
                offset.y > 0f && offset.y < Rim(VesselKind);
            bool hand = LabReady() && !pausedFlow && i13Core.HandsI10 && i13Core.HandsI10.Owns(rod, true);
            if (!mixed && AdvanceStir(hand, inside, (offset - previousRodTip).magnitude, ref tipInside, ref stirringTravel))
            {
                mixed = true;
                if (vesselStates.TryGetValue(receiver, out var activeSt)) activeSt.Mixed = true;
                UpdateFreeStatus();
            }
            previousRodTip = offset;
        }

        void UpdateAllVesselVisuals()
        {
            foreach (var kv in vesselStates)
            {
                var st = kv.Value;
                if (st == null || !st.Vessel || st.Solution == null) continue;
                if (st.VisualVolume != st.Solution.VolumeMl)
                {
                    st.VisualOutcome = EvaluateWithCatalog(st.Solution);
                    if (st.Sediment)
                    {
                        st.Sediment.gameObject.SetActive(st.VisualOutcome.HasPrecipitate);
                        if (st.VisualOutcome.HasPrecipitate)
                        {
                            float width = st.Solution.CapacityMl <= 20 ? .015f : .050f;
                            st.Sediment.localScale = new Vector3(width, .002f, width);
                            var tint = st.VisualOutcome.LiquidTint;
                            tint.a = 1f;
                            freeVisualBlock.SetColor("_BaseColor", tint);
                            st.SedimentRenderer.SetPropertyBlock(freeVisualBlock);
                        }
                    }
                    st.VisualVolume = st.Solution.VolumeMl;
                }
                var eval = st.VisualOutcome;
                float fillRatio = Mathf.Clamp01((float)(st.Solution.VolumeMl / Math.Max(1d, st.Solution.CapacityMl)));
                if (st.LiquidVisual && st.LiquidRenderer)
                {
                    bool showLiq = fillRatio > 0f;
                    st.LiquidVisual.gameObject.SetActive(showLiq);
                    if (showLiq)
                    {
                        bool tube = st.Solution.CapacityMl <= 20;
                        float diameter = tube ? .017f : .056f;
                        float h = Mathf.Lerp(.002f, tube ? .069f : .045f, fillRatio);
                        st.LiquidVisual.localPosition = new Vector3(0f, h + 0.006f, 0f);
                        st.LiquidVisual.localScale = new Vector3(diameter, h, diameter);
                        freeVisualBlock ??= new MaterialPropertyBlock();
                        freeVisualBlock.SetColor("_BaseColor", eval.LiquidTint);
                        st.LiquidRenderer.SetPropertyBlock(freeVisualBlock);
                    }
                }
                if (st.SolidIronVisual)
                {
                    double nFe = st.Solution.Amount("Fe");
                    double nHCl = st.Solution.Amount("HCl");
                    double remFe = eval.EvolvesGas ? Math.Max(0d, nFe - nHCl * 0.5d) : nFe;
                    bool showFe = remFe > 1e-6d;
                    st.SolidIronVisual.gameObject.SetActive(showFe);
                    if (showFe)
                    {
                        float frac = Mathf.Clamp((float)(remFe / Math.Max(1e-6d, nFe)), 0.25f, 1f);
                        st.SolidIronVisual.localScale = new Vector3(.024f,.012f,.018f) * (frac * (st.Solution.CapacityMl <= 20 ? .55f : 1f));
                    }
                }
            }
            UpdateFreeLabVisuals();
        }

        void UpdatePourStreamVisual(Reagent entry, ChemVesselState sink)
        {
            if (sink == null)
            {
                if (entry.Stream) entry.Stream.gameObject.SetActive(false);
                return;
            }
            EnsurePourStreamVisual(entry);
            if (!entry.Stream) return;
            Vector3 top = entry.Mouth.position;
            Vector3 bottom = sink.Vessel.position + Vector3.up * .03f;
            Vector3 mid = (top + bottom) * 0.5f;
            float len = Mathf.Max(0.02f, Vector3.Distance(top, bottom));
            entry.Stream.position = mid;
            entry.Stream.up = (top - bottom).normalized;
            entry.Stream.localScale = new Vector3(0.006f, len * 0.5f, 0.006f);
            entry.Stream.gameObject.SetActive(true);
        }

        void UpdateFreeLabVisuals()
        {
            if (!receiver || solutionInCup == null) return;
            // Static vessel visuals are updated once per frame by UpdateAllVesselVisuals.
            // Rewriting them here used to force the tube to the diameter of a beaker.
            if (freeGasActive && LabReady() && !pausedFlow)
            {
                bubbleClock += Time.deltaTime;
                for (int i = 0; i < freeBubbles.Length; i++)
                {
                    var b = freeBubbles[i];
                    if (!b) continue;
                    b.gameObject.SetActive(true);
                    float phase = Mathf.Repeat(bubbleClock * 0.85f + i / (float)freeBubbles.Length, 1f);
                    float angle = i * 2.39996f + phase * 3.1f;
                    float rad = (VesselKind == 2 ? .004f : .016f) * (0.4f + 0.6f * (i % 3) / 2f);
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
            if (!LabReady() || pausedFlow || remaining == null || solutionInCup == null || !receiver) return;
            Deliver(remaining, ml);
        }

        bool Deliver(I13Solution source, double ml)
        {
            if (!LabReady() || pausedFlow || !receiver || solutionInCup == null) return false;
            double added = source.Transfer(ml, solutionInCup, overflow);
            if (added <= 0d) return false;
            delivered += added;
            mixed = tipInside = false;
            stirringTravel = 0;
            if (vesselStates.TryGetValue(receiver, out var st))
            {
                st.DeliveredMl = delivered;
                st.Mixed = false;
            }
            UpdateFreeStatus();
            return true;
        }

        void UpdateFreeStatus()
        {
            if (!statusPanel) return;
            var eval = EvaluateWithCatalog(solutionInCup);
            freeGasActive = eval.EvolvesGas;

            string status = eval.StatusVi;
            string equation = eval.EquationVi;
            int outcome = eval.OutcomeCode;

            I13Panel.Set(statusPanel, "Equation", !FreeLabAnchoredToPlane && !LocalBench() ? FreeLabAnchorStatus : (LocalBench() ? "3DoF · Bàn ảo · " : "") + status + (string.IsNullOrEmpty(equation) ? "" : "\n" + equation));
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
