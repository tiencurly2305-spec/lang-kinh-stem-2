using System;
using System.IO;
using System.Linq;
using CardboardXR.Demos;
using CardboardXR.Stereo;
using UnityEditor;
using UnityEngine;

/// <summary>
/// V25.3 Desktop Preflight Validator (HOLD APK active — automated BuildPlayer is intentionally disabled
/// so the project owner compiles the Android APK directly in Unity 6000.6.8f1 Editor per HUONG-DAN.txt).
/// </summary>
public static class StemTrialBuild
{
    public static void ValidatePreflight6Dof()
    {
        StemCheck.Run();
        StemI13Check.Run();
        foreach (float pitch in new[] { 0f, -45f, -90f, 75f })
        {
            var head = new Pose(new Vector3(1, 2, 3), Quaternion.Euler(pitch, 35, 12));
            var menu = MrWindowPlacement.InView(head, 1.55f, 2);
            var nav = MrWindowPlacement.InView(head, 1.55f, -18);
            var forward = head.rotation * Vector3.forward;
            if (Vector3.Angle(forward, menu.position - head.position) > 2.05f ||
                Vector3.Angle(forward, nav.position - head.position) > 18.05f)
                throw new InvalidOperationException("MR-01 menu outside intended field of view");
        }
        Debug.Log("[V25.3 NAV] PASS 4 orientations including upright and face-up");

        var health = new SpatialPoseHealth();
        void Expect(SpatialTrackingPhase expected, bool requested, bool valid, float dt)
        {
            if (health.Step(requested, valid, dt) != expected)
                throw new InvalidOperationException($"Spatial pose state: expected {expected}, got {health.Phase}");
        }
        Expect(SpatialTrackingPhase.Initializing, true, false, .10f);
        Expect(SpatialTrackingPhase.Initializing, true, true, .07f);
        Expect(SpatialTrackingPhase.Tracking6Dof, true, true, .07f);
        Expect(SpatialTrackingPhase.TrackingLimited, true, false, .20f);
        Expect(SpatialTrackingPhase.TrackingLost, true, false, .20f);
        Expect(SpatialTrackingPhase.Relocalizing, true, true, .07f);
        Expect(SpatialTrackingPhase.Tracking6Dof, true, true, .10f);
        Debug.Log("[V25.3 6DoF] PASS real 6DoF tracking phase, loss and relocalization checks");

        var scenes = EditorBuildSettings.scenes.Where(x => x.enabled).Select(x => x.path).ToArray();
        if (scenes.Length != 12 || scenes[0] != "Assets/_Project/Scenes/Core.unity" || scenes.Any(x => !File.Exists(x)))
            throw new InvalidOperationException("Scene list mismatch: Core.unity must be scene 0 of 12 enabled scenes.");
    }

    public static void Run()
    {
        throw new InvalidOperationException(
            "[HOLD APK V25.3] StemTrialBuild.Run() is disabled in V25.3 source handoff. " +
            "Use StemTrialBuild.ValidatePreflight6Dof() for preflight checks and build manually in Unity 6000.6.8f1 Editor (File -> Build Profiles -> Android) per HUONG-DAN.txt.");
    }
}
