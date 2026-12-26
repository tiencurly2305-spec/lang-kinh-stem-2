#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using CardboardXR.Demos;
using CardboardXR.Stereo;
using Stem.Cast;

[RequireComponent(typeof(I10CastBridge))]
public sealed class I10CastHost : MonoBehaviour, II10Classroom
{
    CoreServices core;
    I10CastBridge bridge;
    W08Cast sender;
    CastMeter meter;
    Camera mono;
    BiologyLesson lesson;
    Transform approvedModel;
    RenderTexture texture, smallerRender;
    RawImage preview;
    Coroutine capture;
    StreamWriter measurements;
    readonly AndroidHeat previewHeat = new AndroidHeat();
    readonly float[] previewTimes = new float[256];
    PreviewQuality quality;
    int previewSamples, previewFrames;
    double previewWindow;
    bool previewMemory;
    string scope;
    bool sending, frameReady, hasPreviewFrame, previewWasOn;
    string message = "Chưa phát";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void StartHost()
    {
        var services = CoreServices.Instance;
        if (services) services.gameObject.AddComponent<I10CastHost>();
    }

    const int LessonMask = 1 << BiologyLesson.ClassroomGeometryLayer;
    string Scope => core.Demos.Current?.Id ?? "lobby";
    bool LessonApproved => Scope == "biology" && lesson && approvedModel &&
        lesson.ClassroomHeart == approvedModel && mono && mono.cullingMask == LessonMask;

    // Only the renderers tagged by the heart lesson can enter the mono frame.
    public static void ConfigureLessonCamera(Camera camera)
    {
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.048f, .079f, .104f, 1f);
        camera.cullingMask = LessonMask;
    }
    public Texture Preview => texture;
    public bool Sending => sending;
    public string Status => !sending ? message : bridge.Live ? "Đang phát · " + sender.Viewers + " người xem" :
        sender.Active ? "Đang gửi các khung hình đầu tiên" : "Đang ghép với laptop";

    void Awake()
    {
        core = GetComponent<CoreServices>();
        bridge = GetComponent<I10CastBridge>();
        sender = GetComponent<W08Cast>();
        sender.Sample += CastStats;
        meter = gameObject.AddComponent<CastMeter>();
        meter.Cast = sender;
        meter.enabled = false;
        meter.Csv += Sample;
        I10Classroom.Relay = this;
    }

    public bool StartPreview()
    {
        if (texture) return LessonApproved;
        if (!core || !core.Rig || !Application.isFocused)
            return false;
        lesson = Scope == "biology" ? FindAnyObjectByType<BiologyLesson>() : null;
        approvedModel = lesson ? lesson.ClassroomHeart : null;
        if (!approvedModel)
        {
            message = "Mở bài Tim để xem trước trình chiếu.";
            return false;
        }
        try
        {
            foreach (var old in FindObjectsByType<SpectatorBroadcast>(FindObjectsInactive.Exclude))
                if (old.IsBroadcasting) old.Toggle();
            var child = new GameObject("I10 mono spectator camera");
            child.transform.SetParent(core.Rig.transform, false);
            mono = child.AddComponent<Camera>();
            mono.enabled = false;
            ConfigureLessonCamera(mono);
            mono.fieldOfView = 60f;
            mono.nearClipPlane = .05f;
            mono.depth = -2;
            int ceiling = 720;
#if STEM_CAST_WEBRTC
            if (SystemInfo.maxTextureSize >= 2560) ceiling = 1440;
            else if (SystemInfo.maxTextureSize >= 1920) ceiling = 1080;
#endif
            quality = new PreviewQuality(ceiling);
            if (!ResizePreview(720)) throw new InvalidOperationException("Mono texture allocation");
            previewSamples = previewFrames = 0;
            previewWindow = Time.realtimeSinceStartupAsDouble;
            previewMemory = false;
            Application.lowMemory += PreviewMemoryWarning;
            scope = Scope;
            RenderPipelineManager.beginCameraRendering += BeforeRender;
            RenderPipelineManager.endCameraRendering += AfterRender;
            capture = StartCoroutine(Capture());
            message = "Xem trước nội dung sẽ chia sẻ";
            return true;
        }
        catch (Exception ex)
        {
            Stop();
            message = "Không mở được xem trước";
            Debug.LogWarning("[I10 Cast] Preview failed: " + ex.GetType().Name);
            return false;
        }
    }

    public void ExcludePreview(RawImage image) => preview = image;

    void PreviewMemoryWarning() => previewMemory = true;

    bool ResizePreview(int height)
    {
        if (sending || !mono) return false;
        RenderTexture candidate = null;
        try
        {
            candidate = new RenderTexture(height * 16 / 9, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            if (!candidate.Create()) throw new InvalidOperationException("Mono texture allocation");
        }
        catch (Exception)
        {
            if (candidate) { candidate.Release(); Destroy(candidate); }
            return false;
        }
        var old = texture;
        texture = candidate;
        mono.targetTexture = texture;
        if (preview && preview.texture == old) preview.texture = texture;
        frameReady = hasPreviewFrame = false;
        if (old) { old.Release(); Destroy(old); }
        return true;
    }

    // Keep the consented RT identity unchanged while lowering actual mono render cost.
    bool SetLiveRenderSize(int requestedHeight)
    {
        if (!texture || !mono || requestedHeight <= 0) return false;
        int height = Math.Min(requestedHeight, texture.height);
        if (mono.targetTexture && mono.targetTexture.height == height) return true;
        mono.targetTexture = texture;
        if (smallerRender) { smallerRender.Release(); Destroy(smallerRender); smallerRender = null; }
        if (height == texture.height) return true;
        try
        {
            smallerRender = new RenderTexture(height * 16 / 9, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            if (!smallerRender.Create()) throw new InvalidOperationException("Mono render allocation");
            mono.targetTexture = smallerRender;
            return true;
        }
        catch (Exception)
        {
            if (smallerRender) { smallerRender.Release(); Destroy(smallerRender); smallerRender = null; }
            return false;
        }
    }

    void ProbePreview()
    {
        if (quality == null || sending) return;
        double now = Time.realtimeSinceStartupAsDouble;
        if (previewSamples < previewTimes.Length) previewTimes[previewSamples++] = Time.unscaledDeltaTime * 1000;
        double elapsed = now - previewWindow;
        if (elapsed < 1 && !previewMemory) return;
        Array.Sort(previewTimes, 0, previewSamples);
        double p95 = previewSamples > 0 ? previewTimes[(previewSamples * 95 - 1) / 100] : -1;
        quality.Observe(elapsed, previewHeat.Read(), p95, sender.XrBudgetMs,
            elapsed > 0 && Application.isFocused ? previewFrames / elapsed : 0, previewMemory);
        previewWindow = now;
        previewSamples = previewFrames = 0;
        if (quality.Stopped) { Stop(); message = "Dừng xem trước vì nhiệt độ hoặc bộ nhớ"; return; }
        if (texture.height != quality.Height && !ResizePreview(quality.Height))
        {
            // Do not keep a high-resolution surface if the lower safe surface cannot be allocated.
            quality.AllocationFailed();
            if (texture.height != 720 && !ResizePreview(720)) { Stop(); message = "Không cấp phát được bộ đệm trình chiếu"; }
        }
    }

    void BeforeRender(ScriptableRenderContext context, Camera camera)
    {
        if (camera != mono || !preview) return;
        previewWasOn = preview.enabled;
        preview.canvasRenderer.SetAlpha(0);
    }

    void AfterRender(ScriptableRenderContext context, Camera camera)
    {
        if (camera != mono) return;
        if (preview && previewWasOn) preview.canvasRenderer.SetAlpha(1);
        frameReady = hasPreviewFrame = LessonApproved;
        if (frameReady && !sending) previewFrames++;
    }

    IEnumerator Capture()
    {
        var wait = new WaitForEndOfFrame();
        var next = 0d;
        for (;;)
        {
            yield return null;
            if (!LessonApproved) yield break;
            var now = Time.realtimeSinceStartupAsDouble;
            if (now < next) continue;
            // The encoder controls live cadence; preview probes may never replace the paired RT.
            int fps = sending ? (sender.Active ? Math.Min(30, Math.Max(8, sender.Requested.Fps)) : 15) :
                (quality != null ? quality.Fps : 15);
            next = Math.Max(now, next + 1d / fps);
            frameReady = false;
            mono.enabled = true;
            yield return wait;
            mono.enabled = false;
            if (frameReady && sending)
            {
                // The bridge receives only the original, user-approved single view.
                try
                {
                    if (smallerRender && mono.targetTexture == smallerRender) Graphics.Blit(smallerRender, texture);
                }
                catch (Exception) { frameReady = false; }
                if (frameReady)
                    bridge.Frame(texture, scope, Time.realtimeSinceStartupAsDouble * 1000d, true, LessonApproved);
            }
        }
    }

    public bool Share(string code)
    {
        if (!texture || !hasPreviewFrame || sending || !LessonApproved || !Application.isFocused || previewMemory)
            return false;
        var address = I10LanTrust.Address(8797);
        if (address.Length == 0 || !bridge.Pair(address, code, scope, texture, true))
        {
            message = "Chưa ghép được. Kiểm tra mã và relay trên laptop.";
            return false;
        }
        sending = true;
        previewHeat.Dispose();
        try
        {
            var name = "i10-cast-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + ".csv";
            measurements = new StreamWriter(Path.Combine(Application.persistentDataPath, name)) { AutoFlush = true };
            measurements.WriteLine(CastMeter.Header);
            meter.enabled = true;
        }
        catch (IOException) { Debug.LogWarning("[I10 Cast] Unable to record local telemetry"); }
        Debug.Log($"[I10 Cast] Starting consented pre-warp mono source {texture.width}x{texture.height}");
        return true;
    }

    static void CastStats(string row) => Debug.Log(row);

    void Sample(string row) => measurements?.WriteLine(row);

    void Update()
    {
        if (!texture) return;
        if (!LessonApproved) { Stop(); return; }
        if (!sending) { ProbePreview(); return; }
        if (sender.Running)
        {
            if (sender.Active && !SetLiveRenderSize(sender.Requested.Height))
            { Stop(); message = "Không cấp phát được bộ đệm trình chiếu"; }
            return;
        }
        var reason = sender.State;
        Stop();
        message = "Phiên phát đã dừng (" + reason + ")";
        Debug.Log("[I10 Cast] Ended: " + reason);
    }

    public void Stop()
    {
        if (bridge) bridge.EndSession();
        sending = frameReady = hasPreviewFrame = false;
        Application.lowMemory -= PreviewMemoryWarning;
        quality = null;
        previewHeat.Dispose();
        if (meter) meter.enabled = false;
        measurements?.Dispose();
        measurements = null;
        message = "Chưa phát";
        RenderPipelineManager.beginCameraRendering -= BeforeRender;
        RenderPipelineManager.endCameraRendering -= AfterRender;
        if (preview) preview.canvasRenderer.SetAlpha(1);
        preview = null;
        approvedModel = null;
        lesson = null;
        if (capture != null) { StopCoroutine(capture); capture = null; }
        if (mono)
        {
            mono.enabled = false;
            mono.targetTexture = null;
            Destroy(mono.gameObject);
            mono = null;
        }
        if (smallerRender)
        {
            smallerRender.Release();
            Destroy(smallerRender);
            smallerRender = null;
        }
        if (texture)
        {
            texture.Release();
            Destroy(texture);
            texture = null;
        }
    }

    void OnApplicationPause(bool paused) { if (paused) Stop(); }
    void OnApplicationFocus(bool focused)
    {
        // The Android soft keyboard can report temporary focus loss before pairing.
        if (!focused && sending) Stop();
    }
    void OnDisable() => Stop();
    void OnDestroy()
    {
        if (sender) sender.Sample -= CastStats;
        if (ReferenceEquals(I10Classroom.Relay, this)) I10Classroom.Relay = null;
    }
}
#endif


