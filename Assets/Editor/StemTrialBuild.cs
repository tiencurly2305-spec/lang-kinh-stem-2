using System;
using System.Linq;
using System.IO;
using UnityEditor;
using CardboardXR.Demos;
using CardboardXR.Stereo;
using UnityEngine;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
public static class StemTrialBuild {
    public static void Run() {
        StemCheck.Run();
        StemI13Check.Run();
        foreach (float pitch in new [] { 0f, -45f, -90f, 75f }) {
            var head = new Pose(new Vector3(1,2,3),Quaternion.Euler(pitch,35,12));
            var menu = MrWindowPlacement.InView(head,1.55f,2);
            var nav = MrWindowPlacement.InView(head,1.55f,-18);
            var forward = head.rotation * Vector3.forward;
            if (Vector3.Angle(forward,menu.position-head.position) > 2.05f ||
                Vector3.Angle(forward,nav.position-head.position) > 18.05f)
                throw new InvalidOperationException("MR-01 menu outside intended field of view");
        }
        Debug.Log("[W08 NAV] PASS 4 orientations including upright and face-up");
        var health = new SpatialPoseHealth();
        void Expect(SpatialTrackingPhase expected, bool requested, bool valid, float dt)
        {
            if (health.Step(requested, valid, dt) != expected)
                throw new InvalidOperationException($"Spatial pose state: expected {expected}, got {health.Phase}");
        }
        Expect(SpatialTrackingPhase.Fallback3Dof, false, false, .25f);
        Expect(SpatialTrackingPhase.Initializing, true, false, .10f);
        Expect(SpatialTrackingPhase.Initializing, true, true, .07f);
        Expect(SpatialTrackingPhase.Tracking6Dof, true, true, .07f);
        Expect(SpatialTrackingPhase.TrackingLimited, true, false, .20f);
        Expect(SpatialTrackingPhase.TrackingLost, true, false, .20f);
        for (int i=0; i<30; i++) Expect(SpatialTrackingPhase.TrackingLost, true, false, .25f);
        Expect(SpatialTrackingPhase.Fallback3Dof, true, false, .15f);
        Expect(SpatialTrackingPhase.Relocalizing, true, true, .07f);
        Expect(SpatialTrackingPhase.Tracking6Dof, true, true, .10f);
        Debug.Log("[W08 6DoF] PASS tracking phase, fallback and relocalization checks");
        var scenes=EditorBuildSettings.scenes.Where(x=>x.enabled).Select(x=>x.path).ToArray();
        if (scenes.Length!=12 || scenes[0]!="Assets/_Project/Scenes/Core.unity" || scenes.Any(x=>!File.Exists(x)))
            throw new InvalidOperationException("Scene list mismatch");
        bool auraLan = Environment.GetEnvironmentVariable("STEM_AURA_LAN_TRIAL") == "1";
        string apk = auraLan ? "Builds/STEM-AURA-LAN.apk" : "Builds/I10-HONOR.apk";
        if (auraLan)
        {
            var origin = I10LanTrust.Address(8788);
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var endpoint) || I10LanTrust.For(endpoint, 8788) == null ||
                !Resources.Load<TextAsset>("I10AuraLanIdentity"))
                throw new InvalidOperationException("Missing AURA LAN identity for Wi-Fi trial");
        }
        Directory.CreateDirectory("Builds");
        if(File.Exists(apk)) throw new IOException("Archive previous trial first");
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, auraLan ?
            "vn.langkinhstem.mr01.i10.auralan" : "vn.langkinhstem.mr01.i10.integrated");
        PlayerSettings.productName = auraLan ? "Lăng Kính STEM AURA Wi-Fi" : "Lăng Kính STEM MR-01 I13";
        PlayerSettings.bundleVersion = auraLan ? "0.13.2-aura-lan" : "0.13.2-r2";
        PlayerSettings.Android.bundleVersionCode = auraLan ? 23 : 22;
        PlayerSettings.Android.useCustomKeystore=false;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
        EditorUserBuildSettings.buildAppBundle=false;
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes=scenes, target=BuildTarget.Android, locationPathName=apk, options=BuildOptions.Development });
        if(report.summary.result!=BuildResult.Succeeded || !File.Exists(apk))
            throw new InvalidOperationException("Trial failed: "+report.summary.result);
    }
}
