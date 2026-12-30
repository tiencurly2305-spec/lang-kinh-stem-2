// The tested StartCamera and Update methods come from MrCamera.cs (Android branch).
// Camera2 responses, Core state, time and coroutine scheduling are deterministic doubles.
using System;
using System.Collections;
using UnityEngine;

partial class ArStartup
{
    static class Permission
    {
        public const string Camera = "camera";
        public static bool HasUserAuthorizedPermission(string _) => true;
    }
    enum MainCameraVerificationStatus { MainCameraUnverifiedNoCamera2, MainCameraUnavailable, VerifiedPhysicalMain1x }
    sealed class MainCameraSelectionResult { public MainCameraSelectionResult(params object[] _) {} }
    record struct Camera2PhysicalDescriptor(string CameraId, float Equivalent35mmFocalMm, float SensorAreaMm2, double Megapixels);
    record struct CoreState(bool SixDof, bool Passthrough, bool Hands);
    sealed class Services : UnityEngine.Object
    {
        public CoreState State = new(true, true, false);
        public Services Fusion => this;
#if SESSION_GENERATION
        public Services ArPose => this;
        public bool enabled = true;
        public bool isActiveAndEnabled => enabled;
        public int SessionGeneration = 1;
        public bool HasRecentCameraFrame = true;
        public bool HasRecentCameraImage => HasCameraImage;
        public bool HandsRequested => State.Hands;
#endif
        public Services Rig => this;
        public Services Passthrough => this;
        public readonly Camera SharedCamera = new();
        public bool IsOn => State.Passthrough;
        public bool IsArTracking => State.SixDof;
        public string TrackingModeLabel => "AR";
        public bool HasCameraImage = true;
        public int changes;
        public void ClearPassthroughFrustum() {}
        public void Apply(CoreState value) { changes++; State = value; }
    }
    static class Time { public static float unscaledTime; }
    readonly Services core = new();
    bool wantsCamera = false, permissionPending = false, validLens = true;
    string Status;
    MainCameraSelectionResult LastCameraSelection;
    IEnumerator opening;
    void Begin(bool existingAr)
    {
        if (!existingAr) throw new Exception("Unexpected second camera request");
        opening = StartCamera(existingAr);
        if (!opening.MoveNext()) throw new Exception("Missing first yield");
    }
    object StartPreview() => throw new Exception("Preview takeover");
    bool TryQueryAndroidCamera2Metadata(out int value) { value = 1; return true; }
    bool TryFindBestPhysicalMain1xDescriptor(int _, out Camera2PhysicalDescriptor d) { d = default; return true; }
    bool VerifyArCoreIntrinsicsMatchMain1x(Vector2 f, Vector2Int res, Camera2PhysicalDescriptor d,
        out float eq, out string reason) { eq = 26; reason = ""; return validLens; }

    public static void Run()
    {
        var probe = new ArStartup();
        var c = probe.core;
        var ar = c.SharedCamera.feed;
        ar.hasLens = false;
        probe.inBackground = true;
        probe.Update();
        if (probe.opening != null || c.changes != 0) throw new Exception("Camera retry while paused");
        probe.inBackground = false;
        probe.Update();
#if SESSION_GENERATION
        const int changes = 0;
        if (probe.opening == null || !probe.opening.MoveNext() || c.State.Hands || c.changes != changes)
            throw new Exception("Adoption changed disabled hand preference");
#else
        const int changes = 1;
        if (probe.opening == null || !probe.opening.MoveNext() || !c.State.Hands || c.changes != changes)
            throw new Exception("PT on, texture on, Hands off must enable H09 on the same camera");
#endif
        Time.unscaledTime = 7;
        if (probe.opening.MoveNext() || probe.ArMainVerified || !c.IsOn)
            throw new Exception("Late calibration stopped the session or opened a ray");
        Time.unscaledTime = 9;
        ar.hasLens = true;
        probe.Update();
        if (probe.opening.MoveNext() || !probe.ArMainVerified || c.changes != changes || probe.wantsCamera)
            throw new Exception("Calibration recovery must not change camera preference or restart Core");
        probe.Update();
        if (probe.opening != null) throw new Exception("Duplicate request");
#if SESSION_GENERATION
        c.State = new(true,true,true);
        c.HasRecentCameraFrame = false;
        if (probe.ArMainVerified) throw new Exception("Verification survived a stalled AR frame");
        probe.Update();
        if (probe.CameraSessionGeneration != 1 || probe.opening == null) throw new Exception("generation");
        c.HasRecentCameraFrame = true;
        if (probe.opening.MoveNext() || !probe.ArMainVerified || !c.HandsRequested) throw new Exception("resume");
        c.SessionGeneration++;
        if (probe.ArMainVerified) throw new Exception("Reused a lens check for a new generation");
        probe.Update();
        if (probe.CameraSessionGeneration != 2 || probe.opening.MoveNext() || !probe.ArMainVerified ||
            !ReferenceEquals(ar, c.SharedCamera.feed)) throw new Exception("Same Camera, new AR session");
        Console.WriteLine("PASS SIM #38 preference, stale AR frame, generation revoked twice, resume same Camera");
#endif
        c.State = default;
        probe.Update();
        if (probe.ArMainVerified) throw new Exception("Verification survived external stop");
        Time.unscaledTime = 14;
        c.State = new(true,true,false);
        probe.Update();
        c.State = default;
        if (probe.opening.MoveNext() || c.IsOn || c.changes != changes) throw new Exception("Reopened after stop");
        Time.unscaledTime = 18;
        c.State = new(true,true,true);
        probe.validLens = false;
        probe.Update();
        if (probe.opening.MoveNext() || c.IsOn || probe.ArMainVerified) throw new Exception("Wrong lens");
        Console.WriteLine("PASS simulated Core toggle: PT+texture with Hands initially off, late intrinsics, no reopen, wrong lens blocked");
    }
}
