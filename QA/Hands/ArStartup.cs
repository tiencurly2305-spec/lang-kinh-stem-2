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
    enum MainCameraVerificationStatus { MainCameraUnverifiedNoCamera2, MainCameraUnavailable, VerifiedPhysicalMain1x, MatchedCaptureResult }
    sealed class MainCameraSelectionResult { public MainCameraSelectionResult(params object[] _) {} }
    public record struct Camera2PhysicalDescriptor(string CameraId, float Equivalent35mmFocalMm, float SensorAreaMm2, double Megapixels,
        bool LensFacingBack, bool HasBackwardCompatibleRgb, bool IsDepthOnly, bool IsLogicalMultiCamera, string[] PhysicalSubCameraIds);
    record struct FrameEvidence(string ConfigId, string ActiveId, long FrameNs, long ExposureNs,
        UnityEngine.XR.ARSubsystems.XRCameraIntrinsics Intrinsics, string Failure = null, bool HasSameNativeFrameMetadata=false, float ResultFocalMm=0, bool NativeFrameTimeValid=true);
    record struct CoreState(bool SixDof, bool Passthrough, bool Hands);
    sealed class Services : UnityEngine.Object
    {
        public CoreState State = new(true, true, false);
        public Services Fusion => this;
#if SESSION_GENERATION
        public Services ArPose => this;
        public bool enabled = true, CameraPermissionGranted = true;
        public bool SourceVerified, Unsupported=false, BackgroundDisplayVisible=true, Rendered=true;
        public bool IsThreeDofFallback => false;
        public void SetSourceVerified(bool value,bool preview) => SourceVerified=value;
        public void SetMode(HeadPoseFusion.Mode mode) {}
        public void SetBackgroundDisplayVisible(bool visible) {}
        public void InvalidateTracking() {}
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
    static class Time { public static float unscaledTime; public static double realtimeSinceStartupAsDouble=>unscaledTime; }
    static class HeadPoseFusion {public enum Mode { SixDof }}
    bool NativeIdle()=>true;
    bool previewOnly, inferred, RgbActive=false;
    string fallbackReason;
    double deadline;
    void StopRgb() {}
    void PumpRgb()=>throw new Exception("Unexpected RGB pump");
    IEnumerator StartRgb()=>throw new Exception("Unexpected RGB fallback");
    IEnumerator StartCoroutine(IEnumerator task)=>task;
    bool MatchesResult(Camera2PhysicalDescriptor[] rows,string parent,string main,float focal)
        =>throw new Exception("Unexpected alternate metadata path");
    readonly Services core = new();
    bool wantsCamera = false, permissionPending = false, validLens = true;
    string Status;
    MainCameraSelectionResult LastCameraSelection;
    IEnumerator opening;
    void Begin(bool existingAr = false)
    {
        if (!existingAr) throw new Exception("Unexpected second camera request");
        opening = StartCamera(existingAr);
        if (!opening.MoveNext()) throw new Exception("Missing first yield");
    }
    object StartPreview() => throw new Exception("Preview takeover");
    bool restoreHidden;
    bool metadata;
    bool TryQueryAndroidCamera2Metadata(out Camera2PhysicalDescriptor[] value, out int blocked) {
        blocked = 0;
        value = new[]{new Camera2PhysicalDescriptor("logical",0,0,0,true,true,false,true,new[]{"main","wide"}),
            new Camera2PhysicalDescriptor("main",25,72,50,true,true,false,false,Array.Empty<string>())};
        return metadata;
    }
    void SetEnabled(bool enabled) { wantsCamera=enabled; if(!enabled) StopCapture(); }
    bool TryFindBestPhysicalMain1xDescriptor(Camera2PhysicalDescriptor[] rows, out Camera2PhysicalDescriptor d) { d = rows[1]; return true; }
    bool VerifyArCoreIntrinsicsMatchMain1x(Vector2 f, Vector2Int res, Camera2PhysicalDescriptor d,
        out float eq, out string reason) { eq = 26; reason = ""; return validLens; }

    public static void Run()
    {
        var probe = new ArStartup();
        var c = probe.core;
        var ar = c.SharedCamera.feed;
        probe.inBackground = true;
        probe.Update();
        if (probe.opening != null || c.changes != 0) throw new Exception("Camera retry while paused");
        probe.inBackground = false;
        probe.wantsCamera = true;
        c.State = new(true,false,false);
        c.enabled = false;
        var open = probe.StartCamera(false);
        if (!open.MoveNext() || open.MoveNext() || !c.IsOn || !c.enabled || c.HandsRequested || c.changes!=1)
            throw new Exception("Camera must start despite missing Camera2 metadata and preserve hands off");
        var frame = new FrameEvidence("logical","main",1,1,ar.lens);
        if (probe.VerifyFrame(frame)) throw new Exception("Premature authorization");
        probe.metadata=true;
        Time.unscaledTime=7;
        probe.Update();
        if(probe.VerifyFrame(frame with {Failure="INTRINSICS_PENDING"}) || !c.IsOn || !probe.VerifyFrame(frame)
            || !probe.ArMainVerified || c.changes != 1) throw new Exception("late lens recovery");
        c.State = new(true,true,true);
        c.HasRecentCameraFrame=false;
        probe.Update();
        if(probe.ArMainVerified || probe.CameraSessionGeneration!=0) throw new Exception("transient frame must block input without generation churn");
        Time.unscaledTime+=.20f;
        probe.Update();
        if(probe.ArMainVerified || probe.CameraSessionGeneration!=1) throw new Exception("persistent frame loss must revoke session");
        c.HasRecentCameraFrame=true;
        if(!probe.VerifyFrame(frame) || !c.HandsRequested) throw new Exception("resume");
        c.SessionGeneration++;
        if(probe.ArMainVerified || !probe.VerifyFrame(frame) || probe.CameraSessionGeneration!=2 ||
            !ReferenceEquals(ar,c.SharedCamera.feed)) throw new Exception("new session");
        if(probe.VerifyFrame(frame with {ActiveId="wide"}) || probe.ArMainVerified || !c.IsOn)
            throw new Exception("wide accepted");
        probe.validLens=false;
        if(probe.VerifyFrame(frame) || !c.IsOn) throw new Exception("invalid lens");
        probe.validLens=true;
        if(!probe.VerifyFrame(frame))throw new Exception("main recovery");
        c.CameraPermissionGranted=false;
        probe.Update();
        if(probe.ArMainVerified || c.IsOn || c.enabled) throw new Exception("permission revoked");
        c.CameraPermissionGranted=true;
        Time.unscaledTime=14;
        probe.Update();
        if(c.IsOn || probe.opening!=null)throw new Exception("implicit reopen");
        Console.WriteLine("PASS SIM delayed metadata, calibration, preference, stale frame, session, lens, revoke, no reopen");
    }
}
