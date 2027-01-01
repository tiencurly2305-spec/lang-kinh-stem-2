using CardboardXR.Demos;
using CardboardXR.Demos.Chemistry;
using NUnit.Framework;
using UnityEngine;

namespace CardboardXR.Stereo.Tests
{
    public class Mr01LabsV251Tests
    {
        [Test]
        public void ChemistryFePlusHClComputesExactLimitingReactantGasAndPaleGreenTint()
        {
            // Fe + 2HCl -> FeCl2 + H2^
            // Case 1: 0.10 mol Fe + 0.10 mol HCl -> HCl is limiting => n(H2) = 0.05 mol
            var cup = new I13Solution(250);
            cup.Fill("Fe", 5d, 20d);    // 0.10 mol Fe
            cup.Fill("HCl", 100d, 1d);  // 0.10 mol HCl

            var res = ChemistryLab.EvaluateFreeLabReaction(cup);
            Assert.AreEqual(0, res.OutcomeCode);
            Assert.IsTrue(res.EvolvesGas, "Fe + 2HCl must evolve H2 gas");
            Assert.IsFalse(res.HasPrecipitate);
            Assert.AreEqual(0.05d, res.ReactionMoles, 1e-6d, "Limiting reactant HCl yields 0.05 mol H2");
            Assert.IsTrue(res.EquationVi.Contains("FeCl₂") && res.EquationVi.Contains("H₂"));
            Assert.Greater(res.LiquidTint.g, res.LiquidTint.r, "FeCl2 solution must be pale green (g > r)");

            // Case 2: Excess HCl (0.04 mol Fe + 0.20 mol HCl) -> Fe is limiting => n(H2) = 0.04 mol
            var cup2 = new I13Solution(250);
            cup2.Fill("Fe", 2d, 20d);    // 0.04 mol Fe
            cup2.Fill("HCl", 100d, 2d);  // 0.20 mol HCl
            var res2 = ChemistryLab.EvaluateFreeLabReaction(cup2);
            Assert.AreEqual(0.04d, res2.ReactionMoles, 1e-6d, "Limiting reactant Fe yields 0.04 mol H2");
        }

        [Test]
        public void ChemistryVerifiedPrecipitateAndHonestInsufficientDataFallback()
        {
            var cup = new I13Solution(250);
            cup.Fill("FeCl3", 30d, 1d);  // 0.03 mol FeCl3
            cup.Fill("NaOH", 60d, 1d);   // 0.06 mol NaOH -> 0.02 mol Fe(OH)3
            var rx = ChemistryLab.EvaluateFreeLabReaction(cup);
            Assert.AreEqual(0, rx.OutcomeCode);
            Assert.IsTrue(rx.HasPrecipitate);
            Assert.AreEqual(0.02d, rx.ReactionMoles, 1e-6d);

            // Missing acid condition for FeSO4 + KMnO4 must return outcome 2 (missing_condition)
            var missingAcid = new I13Solution(250);
            missingAcid.Fill("FeSO4", 20d, 0.5d);
            missingAcid.Fill("KMnO4", 20d, 0.1d);
            var rxMissing = ChemistryLab.EvaluateFreeLabReaction(missingAcid);
            Assert.AreEqual(2, rxMissing.OutcomeCode, "FeSO4 + KMnO4 without H2SO4 must report missing_condition");

            // Unverified pair must return outcome 3 (insufficient_data), never fabricate an equation
            var unverified = new I13Solution(250);
            unverified.Fill("NaCl", 50d, 1d);
            unverified.Fill("H2O", 50d, 0d);
            var rxNone = ChemistryLab.EvaluateFreeLabReaction(unverified);
            Assert.AreEqual(3, rxNone.OutcomeCode);
            Assert.IsEmpty(rxNone.EquationVi);
        }

        [Test]
        public void ChemistryCc0VisualFitPreservesAuthoredBoundsAndRejectsSevereDistortion()
        {
            var imported = new Bounds(new Vector3(3, 2, 1), new Vector3(.01f, .02f, .01f));
            var target = new Bounds(Vector3.up * .1f, new Vector3(.1f, .2f, .1f));
            Assert.IsTrue(ChemistryLab.TryFitVisualBounds(imported, target, out var scale, out var offset));
            Assert.Less((Vector3.Scale(imported.size, scale) - target.size).magnitude, .0001f);
            Assert.Less((Vector3.Scale(imported.center, scale) + offset - target.center).magnitude, .0001f);
            Assert.IsFalse(ChemistryLab.TryFitVisualBounds(imported, new Bounds(Vector3.zero, Vector3.one), out _, out _));
        }

        [Test]
        public void ChemistryPhysicalTiltPourGateRequiresOpenCapSufficientTiltAndReceiverAlignment()
        {
            // Closed cap must NEVER pour even when tilted 70 degrees over receiver
            Assert.AreEqual(0f, ChemistryLab.EvaluatePhysicalTiltPour(false, 70f, true, 50d));
            // Upright bottle (< 35 deg) must not pour
            Assert.AreEqual(0f, ChemistryLab.EvaluatePhysicalTiltPour(true, 20f, true, 50d));
            // Not aligned over receiver must not pour
            Assert.AreEqual(0f, ChemistryLab.EvaluatePhysicalTiltPour(true, 60f, false, 50d));
            // Empty bottle must not pour
            Assert.AreEqual(0f, ChemistryLab.EvaluatePhysicalTiltPour(true, 60f, true, 0d));
            // Open cap + tilted 60 deg + over receiver + volume remaining -> positive continuous pour rate
            float rate = ChemistryLab.EvaluatePhysicalTiltPour(true, 60f, true, 50d);
            Assert.Greater(rate, 0.4f);
            Assert.LessOrEqual(rate, 1f);
        }

        [Test]
        public void BiologyAllNineModelsHaveSelectorSlots()
        {
            var lesson = new GameObject("Biology selector test");
            try
            {
                var bio = lesson.AddComponent<BiologyLesson>();
                var declared = typeof(BiologyLesson).GetField("Titles",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                var slots = typeof(BiologyLesson).GetField("tabs",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                Assert.AreEqual(9, ((string[])declared.GetValue(null)).Length);
                Assert.AreEqual(9, ((System.Array)slots.GetValue(bio)).Length);
            }
            finally { Object.DestroyImmediate(lesson); }
        }

        [TestCase("VH_M_cervical_vertebra_7", "Đốt sống cổ C7")]
        [TestCase("thoracic_vertebra_12", "Đốt sống ngực T12")]
        [TestCase("lumbar_vertebra_5", "Đốt sống thắt lưng L5")]
        [TestCase("femur_L", "Xương đùi trái")]
        [TestCase("fibula_R", "Xương mác phải")]
        [TestCase("unverified_skull", null)]
        public void BiologyNamesOnlyAuthoredSkeletalStructures(string key, string expected)
        {
            Assert.AreEqual(expected, BiologyLesson.SkeletalPartLabel(key));
        }

        [Test]
        public void BiologySocketSnapRestoresExactHomeWithinRadiusAndLeavesFarPartsDetached()
        {
            var home = new Vector3(0.05f, 0.12f, -0.03f);
            var near = home + new Vector3(0.03f, 0.02f, 0.01f); // dist ~0.037m < 0.065m
            var far = home + new Vector3(0.18f, 0.05f, 0f);     // dist ~0.187m > 0.065m

            Assert.IsTrue(BiologyLesson.TryEvaluateSocketSnap(near, home, BiologyLesson.SocketSnapRadiusMeters, out var snapped));
            Assert.AreEqual(home, snapped, "Part within socket snap radius must snap to exact anatomical Home");

            Assert.IsFalse(BiologyLesson.TryEvaluateSocketSnap(far, home, BiologyLesson.SocketSnapRadiusMeters, out var stayed));
            Assert.AreEqual(far, stayed, "Part outside socket snap radius must remain detached");
        }
    }
}
