#if UNITY_EDITOR
using System;
using System.IO;
using CardboardXR.Gemini.MR01;
using CardboardXR.Stereo;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class QaAnchor6DofRunner
{
    public const string ScenePath = "Assets/_Project/Scenes/QA/QA_Anchor6DoF.unity";
    public const string ReportJsonPath = "HANDOFF/grap/qa-anchor6dof-report.json";
    public const string ScreenshotPngPath = "HANDOFF/grap/qa-anchor6dof-synthetic-room.png";

    /// <summary>
    /// Batchmode entrypoint: Unity -batchmode -quit -executeMethod QaAnchor6DofRunner.RunAndCapture
    /// Builds the independent QA_Anchor6DoF.unity scene (excluded from production build settings),
    /// renders a synthetic Game View PNG of the 4x4x2.7m calibrated room with real MR01_Chem_Bench/Cabinets
    /// and Biology tray, runs the full 6DoF simulation suite, and writes JSON telemetry.
    /// </summary>
    public static void RunAndCapture()
    {
        Mr01PrefabCatalog.InvalidateCache();

        // 1. Run full quantitative simulation suite
        var report = QaAnchor6DofHarness.RunFullSimulationSuite(Mr01PrefabCatalog.Get);
        Directory.CreateDirectory(Path.GetDirectoryName(ReportJsonPath) ?? "HANDOFF/grap");
        File.WriteAllText(ReportJsonPath, JsonUtility.ToJson(report, prettyPrint: true));
        Debug.Log($"[QA_Anchor6DoF] Simulation report: AllChecksPassed={report.AllChecksPassed}, " +
                  $"Waypoints={report.TrajectoryWaypointsTested}, MaxWorldErr={report.MaxWorldLockPositionErrorCm:F4}cm, " +
                  $"MaxAngleErr={report.MaxWorldLockAngleErrorDeg:F4}deg, Jitter={report.SimulatedSlamJitterMaxCm:F3}cm, " +
                  $"Recover={report.TimeToRecoverMs:F0}ms, Reused={report.ReusedAnchorHits}, Leaked={report.LeakedAnchorCount}");
        if (!report.AllChecksPassed)
        {
            throw new InvalidOperationException("QA_Anchor6DoF FAILED: " + string.Join("; ", report.FailureMessages));
        }

        // 2. Build & save independent QA_Anchor6DoF.unity scene + capture synthetic camera PNG
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var built = QaAnchor6DofHarness.BuildVirtualRoom(Mr01PrefabCatalog.Get);
        try
        {
            // Position camera to frame the 4x4x2.7m room, 0.25m floor grid, concave polygon outline, Chemistry bench/cabinets & Biology tray
            built.SimulatedHead.transform.SetPositionAndRotation(
                new Vector3(0f, 1.75f, -1.65f),
                Quaternion.Euler(19f, 0f, 0f));

            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                built.SimulatedCamera.targetTexture = rt;
                built.SimulatedCamera.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                tex.Apply();
                File.WriteAllBytes(ScreenshotPngPath, tex.EncodeToPNG());
                Debug.Log($"[QA_Anchor6DoF] Captured synthetic room PNG -> {ScreenshotPngPath}");
            }
            finally
            {
                built.SimulatedCamera.targetTexture = null;
                RenderTexture.active = null;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath) ?? "Assets/_Project/Scenes/QA");
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[QA_Anchor6DoF] Saved standalone QA scene -> {ScenePath}");
        }
        finally
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Core.unity", OpenSceneMode.Single);
        }
    }
}
#endif
