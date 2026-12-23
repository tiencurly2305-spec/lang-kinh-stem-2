using System;
using System.Collections.Generic;

namespace CardboardXR.Gemini.Chemistry
{
    /// <summary>
    /// Pure multi-component molar chemistry simulation engine (status: draft).
    /// Completely decoupled from rendering and display zoom.
    /// Tracks exact moles per species during pouring, partial decanting, overflow, and multi-reagent reactions,
    /// guaranteeing elemental atom conservation across source + target + evolved gas + overflow.
    /// </summary>
    public sealed class GeminiMolarLabEngine
    {
        public enum ScientificOutcome
        {
            Reaction,
            NoReaction,
            MissingCondition,
            InsufficientData
        }

        public enum Phase
        {
            Liquid,
            Aqueous,
            Solid,
            Gas
        }

        public enum PourStatus
        {
            Poured,
            PouredWithOverflow,
            BlockedCapped,
            BlockedEmpty,
            StoppedUpright,
            StoppedHandLost
        }

        public sealed class SpeciesDef
        {
            public readonly string Id;
            public readonly Phase Phase;
            public readonly double MolarMass;
            public readonly IReadOnlyDictionary<string, int> Atoms;

            public SpeciesDef(string id, Phase phase, double molarMass, Dictionary<string, int> atoms)
            {
                Id = id;
                Phase = phase;
                MolarMass = molarMass;
                Atoms = atoms;
            }
        }

        public sealed class VesselState
        {
            public readonly string VesselId;
            public readonly double CapacityMl;
            public double LiquidVolumeMl;
            public double TemperatureC = 25.0;
            public bool IsCapped;
            public bool CapPlacedOnBench;
            public bool IsHeldByHand;
            public float VisualZoomScale = 1.0f;

            public readonly Dictionary<string, double> Moles = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly Dictionary<string, double> EvolvedGasMoles = new Dictionary<string, double>(StringComparer.Ordinal);

            public VesselState(string id, double capacityMl, bool isCapped = false)
            {
                VesselId = id;
                CapacityMl = capacityMl;
                IsCapped = isCapped;
            }

            public void ApplyDisplayZoom(float zoomFactor)
            {
                if (zoomFactor > 0.01f)
                    VisualZoomScale *= zoomFactor;
            }

            public double GetMoles(string speciesId) => Moles.TryGetValue(speciesId, out var n) ? n : 0.0;

            public void AddMoles(string speciesId, double delta)
            {
                if (delta <= 0.0) return;
                Moles[speciesId] = GetMoles(speciesId) + delta;
            }
        }

        public sealed class PourReport
        {
            public PourStatus Status;
            public double AcceptedVolumeMl;
            public double OverflowVolumeMl;
            public readonly Dictionary<string, double> TransferredMoles = new Dictionary<string, double>(StringComparer.Ordinal);
            public readonly Dictionary<string, double> OverflowMoles = new Dictionary<string, double>(StringComparer.Ordinal);
        }

        public sealed class EvaluationReport
        {
            public ScientificOutcome Outcome;
            public string RuleId;
            public string Equation;
            public string ExplanationVi;
            public double ReactionExtentMol;
            public double EvolvedGasMol;
            public double PrecipitateGrams;
            public bool IsDraft = true;
        }

        readonly Dictionary<string, SpeciesDef> m_Species = new Dictionary<string, SpeciesDef>(StringComparer.Ordinal);
        public readonly Dictionary<string, double> SystemOverflowMoles = new Dictionary<string, double>(StringComparer.Ordinal);

        public GeminiMolarLabEngine()
        {
            RegisterDefaultSpecies();
        }

        void RegisterDefaultSpecies()
        {
            AddSpecies("H2O", Phase.Liquid, 18.015, new Dictionary<string, int> { ["H"] = 2, ["O"] = 1 });
            AddSpecies("Fe", Phase.Solid, 55.845, new Dictionary<string, int> { ["Fe"] = 1 });
            AddSpecies("Cu", Phase.Solid, 63.546, new Dictionary<string, int> { ["Cu"] = 1 });
            AddSpecies("S", Phase.Solid, 32.06, new Dictionary<string, int> { ["S"] = 1 });
            AddSpecies("FeS", Phase.Solid, 87.905, new Dictionary<string, int> { ["Fe"] = 1, ["S"] = 1 });
            AddSpecies("HCl", Phase.Aqueous, 36.46, new Dictionary<string, int> { ["H"] = 1, ["Cl"] = 1 });
            AddSpecies("FeCl2", Phase.Aqueous, 126.751, new Dictionary<string, int> { ["Fe"] = 1, ["Cl"] = 2 });
            AddSpecies("FeCl3", Phase.Aqueous, 162.204, new Dictionary<string, int> { ["Fe"] = 1, ["Cl"] = 3 });
            AddSpecies("NaOH", Phase.Aqueous, 39.997, new Dictionary<string, int> { ["Na"] = 1, ["O"] = 1, ["H"] = 1 });
            AddSpecies("NaCl", Phase.Aqueous, 58.44, new Dictionary<string, int> { ["Na"] = 1, ["Cl"] = 1 });
            AddSpecies("KNO3", Phase.Aqueous, 101.103, new Dictionary<string, int> { ["K"] = 1, ["N"] = 1, ["O"] = 3 });
            AddSpecies("Fe(OH)3", Phase.Solid, 106.867, new Dictionary<string, int> { ["Fe"] = 1, ["O"] = 3, ["H"] = 3 });
            AddSpecies("H2", Phase.Gas, 2.016, new Dictionary<string, int> { ["H"] = 2 });
            AddSpecies("CuSO4", Phase.Aqueous, 159.609, new Dictionary<string, int> { ["Cu"] = 1, ["S"] = 1, ["O"] = 4 });
            AddSpecies("NH3", Phase.Aqueous, 17.031, new Dictionary<string, int> { ["N"] = 1, ["H"] = 3 });
            AddSpecies("FeSO4", Phase.Aqueous, 151.908, new Dictionary<string, int> { ["Fe"] = 1, ["S"] = 1, ["O"] = 4 });
            AddSpecies("KMnO4", Phase.Aqueous, 158.034, new Dictionary<string, int> { ["K"] = 1, ["Mn"] = 1, ["O"] = 4 });
            AddSpecies("H2SO4", Phase.Aqueous, 98.079, new Dictionary<string, int> { ["H"] = 2, ["S"] = 1, ["O"] = 4 });
            AddSpecies("Fe2(SO4)3", Phase.Aqueous, 399.88, new Dictionary<string, int> { ["Fe"] = 2, ["S"] = 3, ["O"] = 12 });
            AddSpecies("MnSO4", Phase.Aqueous, 151.001, new Dictionary<string, int> { ["Mn"] = 1, ["S"] = 1, ["O"] = 4 });
            AddSpecies("K2SO4", Phase.Aqueous, 174.259, new Dictionary<string, int> { ["K"] = 2, ["S"] = 1, ["O"] = 4 });
            AddSpecies("SiO2", Phase.Solid, 60.084, new Dictionary<string, int> { ["Si"] = 1, ["O"] = 2 });
            AddSpecies("Sucrose", Phase.Aqueous, 342.297, new Dictionary<string, int> { ["C"] = 12, ["H"] = 22, ["O"] = 11 });
        }

        public void AddSpecies(string id, Phase phase, double molarMass, Dictionary<string, int> atoms)
            => m_Species[id] = new SpeciesDef(id, phase, molarMass, atoms);

        /// <summary>
        /// Transfers homogeneous liquid/aqueous moles proportionally to volume, preserving settled solids in source
        /// and tracking exact overflow moles when target exceeds capacity. Supports H13-25 place-cap-then-pour.
        /// </summary>
        public PourReport TransferSolution(VesselState source, VesselState target, double requestedMl, float tiltDegrees)
        {
            var rep = new PourReport();
            if (!source.IsHeldByHand) { rep.Status = PourStatus.StoppedHandLost; return rep; }
            if (source.IsCapped) { rep.Status = PourStatus.BlockedCapped; return rep; }
            if (tiltDegrees < 35f) { rep.Status = PourStatus.StoppedUpright; return rep; }
            if (source.LiquidVolumeMl <= 1e-9) { rep.Status = PourStatus.BlockedEmpty; return rep; }

            double leaveMl = Math.Min(Math.Max(0.0, requestedMl), source.LiquidVolumeMl);
            double freeMl = Math.Max(0.0, target.CapacityMl - target.LiquidVolumeMl);
            double acceptMl = Math.Min(leaveMl, freeMl);
            double overflowMl = leaveMl - acceptMl;

            double fAcc = acceptMl / source.LiquidVolumeMl;
            double fOvf = overflowMl / source.LiquidVolumeMl;

            var keys = new List<string>(source.Moles.Keys);
            foreach (var sp in keys)
            {
                double n0 = source.Moles[sp];
                if (n0 <= 0.0) continue;
                if (m_Species.TryGetValue(sp, out var def) && def.Phase == Phase.Solid)
                    continue; // Settled solid stays at bottom of source bottle/beaker

                double dnAcc = n0 * fAcc;
                double dnOvf = n0 * fOvf;
                source.Moles[sp] = Math.Max(0.0, n0 - dnAcc - dnOvf);
                if (dnAcc > 0.0)
                {
                    target.AddMoles(sp, dnAcc);
                    rep.TransferredMoles[sp] = dnAcc;
                }
                if (dnOvf > 0.0)
                {
                    SystemOverflowMoles[sp] = (SystemOverflowMoles.TryGetValue(sp, out var cur) ? cur : 0.0) + dnOvf;
                    rep.OverflowMoles[sp] = dnOvf;
                }
            }

            source.LiquidVolumeMl = Math.Max(0.0, source.LiquidVolumeMl - leaveMl);
            target.LiquidVolumeMl += acceptMl;
            rep.AcceptedVolumeMl = acceptMl;
            rep.OverflowVolumeMl = overflowMl;
            rep.Status = overflowMl > 1e-9 ? PourStatus.PouredWithOverflow : PourStatus.Poured;
            return rep;
        }

        public EvaluationReport EvaluateVessel(VesselState vessel)
        {
            const double eps = 1e-9;
            var active = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kv in vessel.Moles)
            {
                if (kv.Key != "H2O" && kv.Value > eps)
                    active.Add(kv.Key);
            }

            if (active.Count <= 1)
                return new EvaluationReport { Outcome = ScientificOutcome.NoReaction, ExplanationVi = "Một chất đơn lẻ hoặc dung môi nước không tự phản ứng ở ĐK thường." };

            // 1. Quantitative Acid-Base Neutralization: HCl + NaOH -> NaCl + H2O
            if (active.Contains("HCl") && active.Contains("NaOH"))
            {
                double xi = Math.Min(vessel.GetMoles("HCl"), vessel.GetMoles("NaOH"));
                Consume(vessel, "HCl", xi);
                Consume(vessel, "NaOH", xi);
                vessel.AddMoles("NaCl", xi);
                vessel.AddMoles("H2O", xi);
                return new EvaluationReport
                {
                    Outcome = ScientificOutcome.Reaction,
                    RuleId = "rx_hcl_naoh",
                    Equation = "HCl(aq) + NaOH(aq) → NaCl(aq) + H₂O(l)",
                    ReactionExtentMol = xi,
                    ExplanationVi = "Phản ứng trung hòa H⁺ + OH⁻ → H₂O tỏa nhiệt nhẹ."
                };
            }

            // 2. Quantitative Precipitation: FeCl3 + 3NaOH -> Fe(OH)3(s) + 3NaCl
            if (active.Contains("FeCl3") && active.Contains("NaOH"))
            {
                double xi = Math.Min(vessel.GetMoles("FeCl3"), vessel.GetMoles("NaOH") / 3.0);
                Consume(vessel, "FeCl3", xi);
                Consume(vessel, "NaOH", 3.0 * xi);
                vessel.AddMoles("Fe(OH)3", xi);
                vessel.AddMoles("NaCl", 3.0 * xi);
                return new EvaluationReport
                {
                    Outcome = ScientificOutcome.Reaction,
                    RuleId = "rx_fecl3_naoh",
                    Equation = "FeCl₃(aq) + 3NaOH(aq) → Fe(OH)₃(s)↓ + 3NaCl(aq)",
                    ReactionExtentMol = xi,
                    PrecipitateGrams = xi * 106.867,
                    ExplanationVi = "Tạo kết tủa nâu đỏ Fe(OH)₃ theo đúng chất giới hạn."
                };
            }

            // 3. Quantitative Metal + Acid: Fe + 2HCl -> FeCl2 + H2(g)
            if (active.Contains("Fe") && active.Contains("HCl"))
            {
                double xi = Math.Min(vessel.GetMoles("Fe"), vessel.GetMoles("HCl") / 2.0);
                Consume(vessel, "Fe", xi);
                Consume(vessel, "HCl", 2.0 * xi);
                vessel.AddMoles("FeCl2", xi);
                vessel.EvolvedGasMoles["H2"] = (vessel.EvolvedGasMoles.TryGetValue("H2", out var g) ? g : 0.0) + xi;
                return new EvaluationReport
                {
                    Outcome = ScientificOutcome.Reaction,
                    RuleId = "rx_fe_hcl",
                    Equation = "Fe(s) + 2HCl(aq) → FeCl₂(aq) + H₂(g)↑",
                    ReactionExtentMol = xi,
                    EvolvedGasMol = xi,
                    ExplanationVi = "Sắt tan theo lượng chất giới hạn, thoát khí H₂ và tạo dung dịch FeCl₂ lục nhạt."
                };
            }

            // 4. Quantitative Redox Titration: 10FeSO4 + 2KMnO4 + 8H2SO4 -> 5Fe2(SO4)3 + 2MnSO4 + K2SO4 + 8H2O
            if (active.Contains("FeSO4") && active.Contains("KMnO4"))
            {
                if (!active.Contains("H2SO4"))
                {
                    return new EvaluationReport
                    {
                        Outcome = ScientificOutcome.MissingCondition,
                        RuleId = "rx_titration_fe2_kmno4",
                        ExplanationVi = "Thiếu môi trường axit H₂SO₄ loãng để chuẩn độ Fe²⁺ bằng KMnO₄."
                    };
                }
                double xi = Math.Min(vessel.GetMoles("FeSO4") / 10.0, Math.Min(vessel.GetMoles("KMnO4") / 2.0, vessel.GetMoles("H2SO4") / 8.0));
                Consume(vessel, "FeSO4", 10.0 * xi);
                Consume(vessel, "KMnO4", 2.0 * xi);
                Consume(vessel, "H2SO4", 8.0 * xi);
                vessel.AddMoles("Fe2(SO4)3", 5.0 * xi);
                vessel.AddMoles("MnSO4", 2.0 * xi);
                vessel.AddMoles("K2SO4", 1.0 * xi);
                vessel.AddMoles("H2O", 8.0 * xi);
                return new EvaluationReport
                {
                    Outcome = ScientificOutcome.Reaction,
                    RuleId = "rx_titration_fe2_kmno4",
                    Equation = "10FeSO₄ + 2KMnO₄ + 8H₂SO₄ → 5Fe₂(SO₄)₃ + 2MnSO₄ + K₂SO₄ + 8H₂O",
                    ReactionExtentMol = xi,
                    ExplanationVi = "Phản ứng oxi hóa–khử mất màu tím KMnO₄ trong môi trường H₂SO₄ loãng."
                };
            }

            // 5. Thermal Condition Check: Fe + S -> FeS (requires >= 180 C)
            if (active.SetEquals(new[] { "Fe", "S" }))
            {
                if (vessel.TemperatureC < 180.0)
                {
                    return new EvaluationReport
                    {
                        Outcome = ScientificOutcome.MissingCondition,
                        RuleId = "rx_fe_s",
                        ExplanationVi = "Thiếu điều kiện đun nóng (cần t° ≥ 180 °C) để Fe tác dụng với S."
                    };
                }
                double xi = Math.Min(vessel.GetMoles("Fe"), vessel.GetMoles("S"));
                Consume(vessel, "Fe", xi);
                Consume(vessel, "S", xi);
                vessel.AddMoles("FeS", xi);
                return new EvaluationReport
                {
                    Outcome = ScientificOutcome.Reaction,
                    RuleId = "rx_fe_s",
                    Equation = "Fe(s) + S(s) →(t°) FeS(s)",
                    ReactionExtentMol = xi,
                    ExplanationVi = "Khi đun nóng đủ nhiệt độ, Fe kết hợp với S tạo FeS."
                };
            }

            // 6. Verified No-Reaction pairs under standard room conditions
            if (active.SetEquals(new[] { "Cu", "HCl" }) || active.SetEquals(new[] { "NaCl", "KNO3" }) || active.SetEquals(new[] { "NaCl", "FeCl2" }))
            {
                return new EvaluationReport
                {
                    Outcome = ScientificOutcome.NoReaction,
                    ExplanationVi = "Các chất không phản ứng với nhau trong điều kiện dung dịch ở nhiệt độ phòng."
                };
            }

            // 7. Strict Default Fallback: InsufficientData (never invent fake equations or deduce from color!)
            return new EvaluationReport
            {
                Outcome = ScientificOutcome.InsufficientData,
                ExplanationVi = "Chưa đủ dữ liệu mô hình định lượng đã kiểm chứng cho tổ hợp đa thành phần này; giữ nguyên số mol từng chất, không suy diễn hiện tượng giả."
            };
        }

        public Dictionary<string, double> ComputeTotalElementMoles(IEnumerable<VesselState> vessels)
        {
            var totals = new Dictionary<string, double>(StringComparer.Ordinal);
            void Accumulate(Dictionary<string, double> bag)
            {
                foreach (var kv in bag)
                {
                    if (kv.Value <= 0.0 || !m_Species.TryGetValue(kv.Key, out var def)) continue;
                    foreach (var atom in def.Atoms)
                        totals[atom.Key] = (totals.TryGetValue(atom.Key, out var c) ? c : 0.0) + kv.Value * atom.Value;
                }
            }
            foreach (var v in vessels)
            {
                Accumulate(v.Moles);
                Accumulate(v.EvolvedGasMoles);
            }
            Accumulate(SystemOverflowMoles);
            return totals;
        }

        static void Consume(VesselState v, string sp, double dn)
        {
            double rem = Math.Max(0.0, v.GetMoles(sp) - dn);
            v.Moles[sp] = rem;
        }
    }
}
