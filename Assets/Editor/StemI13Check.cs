using System;
using System.Collections.Generic;
using System.Linq;
using CardboardXR.Demos;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class StemI13Check
{
    public static void Run()
    {
        var slots = Resources.LoadAll<I13Prefab>("I13");
        Require(slots.Length == 37, $"I13 content slot count {slots.Length}");
        var prefabCount = 0;
        foreach (var slot in slots)
        {
            var prefab = I13Prefab.Get(slot.name);
            if (!prefab)
            {
                Require(I13Prefab.Data(slot.name), $"I13 unbound slot {slot.name}");
                continue;
            }
            prefabCount++;
            foreach (var obj in prefab.GetComponentsInChildren<Transform>(true))
                Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(obj.gameObject) == 0,
                    $"I13 missing script in {slot.name}/{obj.name}");
        }
        Require(prefabCount == 33, $"I13 prefab count {prefabCount}");
        Require(I13Prefab.Get("MR01_Aura_OrbAnd8StatesPanel"), "I13 authored AURA orb prefab missing");

        var heart = I13Prefab.Get("Heart_Anatomy_MR01");
        var low = heart.transform.Find("LOD1");
        var mesh = low.GetComponentsInChildren<MeshFilter>(true);
        Require(mesh.Length == 38 && mesh.Select(m => m.name).Distinct().Count() == 38 &&
            mesh.All(m => m.sharedMesh), $"I13 heart LOD1 expected 38 distinct valid parts, got {mesh.Length}");
        var left = mesh.Single(m => m.name == "VH_M_heart_left_ventricle");
        var triangles = mesh.Where(m => m.transform.IsChildOf(low.Find("HeartCore_Mobile_LOD1")))
            .Sum(m => (long)m.sharedMesh.GetIndexCount(0) / 3);
        Require(triangles > 0 && triangles < 164107, $"I13 mobile heart triangle count {triangles}");
        VerifyHit(left);
        foreach (string name in new[] { "MR01_Heart_TocPanel", "MR01_Heart_LeftVentriclePanel",
            "MR01_HandActionAndDock", "MR01_Chem_SupplyPickerPanel", "MR01_Chem_ReactionStatusPanel" })
        {
            var panel = I13Prefab.Get(name);
            Require(panel && panel.GetComponent<Canvas>() && panel.GetComponentsInChildren<Button>(true).Length > 0,
                $"I13 panel not ready {name}");
        }
        var navigation = new Dictionary<string, string[]> {
            ["MR01_Nav_HomeHubPanel"] = new[] { "BtnContinueLesson", "Gate_Learning", "Gate_Practice", "Gate_Apps",
                "Gate_System", "BtnClassroomCast", "Dock_Home", "Dock_Library", "Dock_Aura", "Dock_Cast", "Dock_Settings" },
            ["MR01_Nav_LearningSubjectsPanel"] = new[] { "Subj_Math", "Subj_Physics", "Subj_Chemistry",
                "Subj_Biology", "Subj_English", "Subj_History", "Subj_Astronomy", "BtnSearchLessons" },
            ["MR01_Nav_CurriculumBrowserPanel"] = new[] { "Chapter_0", "Chapter_1", "Chapter_2", "Chapter_3",
                "Lesson_0", "Lesson_1", "Lesson_2", "Lesson_3", "BtnOpenSelectedLesson" },
            ["MR01_Nav_PracticeGatewayPanel"] = new[] { "BtnOnboarding28", "BtnCreativeSandbox", "BtnFreeLabMR" }
        };
        foreach (var entry in navigation)
        {
            var prefab = I13Prefab.Get(entry.Key);
            Require(prefab && prefab.GetComponent<Canvas>() && prefab.GetComponent<CardboardXR.Interaction.GazeCanvas>(),
                $"G13 navigation canvas missing for {entry.Key}");
            var buttons = prefab.GetComponentsInChildren<CardboardXR.UI.M3Button>(true);
            foreach (string name in entry.Value)
                Require(buttons.Count(button => button.name == name && button.Button && button.Label) == 1,
                    $"G13 navigation button must have exactly one binding {entry.Key}/{name}");
        }
        Debug.Log("I13 NAVIGATION PASS | G13.1 Home, Learning, Curriculum and Practice");
        VerifyLiquid();
        Debug.Log($"I13 CONTENT PASS | {prefabCount} prefabs, nine UI panels, 38 heart parts, {triangles} mobile heart-core triangles, left ventricle raycast");
    }

    static void VerifyLiquid()
    {
        var source = new I13Solution(100);
        var cup = new I13Solution(30);
        var overflow = new I13Solution(200);
        source.Fill("a", 40, .5);
        source.Fill("b", 60, .25);
        Require(Math.Abs(source.Transfer(60, cup, overflow) - 60) < 1e-9, "I13 transfer total");
        Require(Math.Abs(source.VolumeMl - 40) < 1e-9 && Math.Abs(cup.VolumeMl - 30) < 1e-9 &&
            Math.Abs(overflow.VolumeMl - 30) < 1e-9, "I13 transfer/overflow volume conservation");
        Require(Math.Abs(source.Amount("a") + cup.Amount("a") + overflow.Amount("a") - .02) < 1e-9 &&
            Math.Abs(source.Amount("b") + cup.Amount("b") + overflow.Amount("b") - .015) < 1e-9,
            "I13 per-constituent molar conservation");
        Require(source.Transfer(-1, cup, overflow) == 0 && source.Transfer(1, source, overflow) == 0,
            "I13 rejected invalid transfer");
        Debug.Log("I13 LIQUID PASS | volume, overflow, two independent dissolved constituents, invalid transfers");
    }

    static void VerifyHit(MeshFilter mesh)
    {
        var probe = new GameObject("I13 heart raycast probe");
        try
        {
            var bounds = mesh.sharedMesh.bounds;
            var box = probe.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            Physics.SyncTransforms();
            Require(box.Raycast(new Ray(bounds.center - Vector3.forward * (bounds.extents.z + 1f),
                Vector3.forward), out _, bounds.size.z + 2f), "I13 left ventricle collider failed");
        }
        finally { UnityEngine.Object.DestroyImmediate(probe); }
    }

    static void Require(bool value, string reason)
    {
        if (!value) throw new InvalidOperationException(reason);
    }
}
