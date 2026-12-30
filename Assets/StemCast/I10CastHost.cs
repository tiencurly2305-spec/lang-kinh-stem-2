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
    CastSelection selection;
    CastPublicView publicView;
    [SerializeField] int validatedPreviewCeiling = 1440; // Candidate only. PreviewQuality starts at 720p15.
    double lastVisiblePreview, invalidViewSince = -1;
    RenderTexture texture, smallerRender;
    RawImage preview;
    Coroutine capture;
    StreamWriter measurements;
    readonly AndroidHeat previewHeat = new AndroidHeat();
    readonly float[] previewTimes = new float[256];
    PreviewQuality quality;
    int previewSamples, previewFrames, previewRate = 15, coolWindows;
    double previewWindow;
    bool previewMemory;
    string scope;
    bool sending, frameReady, hasPreviewFrame;
    string message = "Chưa phát";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void StartHost()
    {
        var services = CoreServices.Instance;
        if (services) services.gameObject.AddComponent<I10CastHost>();
    }

    const int LessonMask = 1 << BiologyLesson.ClassroomGeometryLayer;
    bool LessonApproved => selection != null && selection.StillApproved(core) &&
        mono && mono.cullingMask == LessonMask;

    // Only the renderers tagged by the heart lesson can enter the mono frame.
    public static void ConfigureLessonCamera(Camera camera)
    {
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.048f, .079f, .104f, 1f);
        camera.cullingMask = LessonMask;
        camera.allowHDR = false;
        camera.allowMSAA = false;
        camera.useOcclusionCulling = false;
    }
    public Texture Preview => texture;
    public bool Sending => sending;
    public string Status => !sending ? message : bridge.Live ? "Đang phát · " + sender.Viewers + " người xem" :
        sender.Active ? "Đang gửi hoặc nối lại" : DesktopPairingProtocol.TrustMark == null ?
        "Đang tìm Desktop trên Wi-Fi…" : DesktopPairingProtocol.Confirmed ?
        "Chờ laptop chấp nhận" : "Đối chiếu · " + DesktopPairingProtocol.TrustMark;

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
        if (core && core.Demos) core.Demos.Loaded += DemoLoaded;
    }

    public bool StartPreview()
    {
        if (texture) return LessonApproved;
        if (!core || !core.Rig || !Application.isFocused)
            return false;
        if (!CastSelection.TrySelect(core, out selection))
        {
            message = "Chưa có nội dung học tập công khai để trình chiếu.";
            return false;
        }
        try
        {
            foreach (var old in FindObjectsByType<SpectatorBroadcast>(FindObjectsInactive.Exclude))
                if (old.IsBroadcasting) old.Toggle();
            var child = new GameObject("I10 mono spectator camera");
            // Preserve the verified legacy heart path; other rooms use an
            // independent camera that never looks at the real room or XR UI.
            child.transform.SetParent(selection.Heart ? core.Rig.transform : transform, false);
            mono = child.AddComponent<Camera>();
            mono.enabled = false;
            ConfigureLessonCamera(mono);
            mono.fieldOfView = 60f;
            mono.nearClipPlane = .05f;
            mono.depth = -2;
            if (!selection.Heart) publicView = new CastPublicView(selection, mono, core.Head);
            int ceiling = 720;
            if (validatedPreviewCeiling >= 1440 && SystemInfo.maxTextureSize >= 2560 &&
                SystemInfo.systemMemorySize >= 7500) ceiling = 1440;
            else if (validatedPreviewCeiling >= 1080 && SystemInfo.maxTextureSize >= 1920 &&
                SystemInfo.systemMemorySize >= 5500) ceiling = 1080;
            quality = new PreviewQuality(ceiling);
            if (!ResizePreview(720)) throw new InvalidOperationException("Mono texture allocation");
            previewSamples = previewFrames = 0;
            previewRate = 15; coolWindows = 0;
            previewWindow = Time.realtimeSinceStartupAsDouble;
            previewMemory = false;
            Application.lowMemory += PreviewMemoryWarning;
            scope = selection.Scope;
            lastVisiblePreview = Time.realtimeSinceStartupAsDouble;
            invalidViewSince = -1;
            RenderPipelineManager.endCameraRendering += AfterRender;
            capture = StartCoroutine(Capture());
            message = "Xem trước · " + selection.Title;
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

    public void ExcludePreview(RawImage image)
    {
        preview = image;
        if (preview) { preview.texture = texture; lastVisiblePreview = Time.realtimeSinceStartupAsDouble; }
    }

    void DemoLoaded(DemoCatalog.Entry _) { if (texture) Stop(); }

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
        int heat = previewHeat.Read();
        if (heat == 2 || p95 > sender.XrBudgetMs * 1.12)
        { previewRate = 8; coolWindows = 0; }
        else if (heat >= 0 && heat <= 1 && p95 > 0 && p95 <= sender.XrBudgetMs * 1.04)
        { if (++coolWindows >= 3) { previewRate = 30; coolWindows = 0; } }
        else { previewRate = Math.Min(previewRate, 15); coolWindows = 0; }
        quality.Observe(elapsed, heat, p95, sender.XrBudgetMs,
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

    void AfterRender(ScriptableRenderContext context, Camera camera)
    {
        if (camera != mono) return;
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
            if (now + .001 < next || !sending && !Application.isFocused) continue;
            // Do not catch up by rendering bursts when H09 or tracking takes longer.
            int maxFps = validatedPreviewCeiling > 720 ? 30 : 15;
            int fps = sending ? (sender.Active ? Math.Min(maxFps, Math.Max(8, sender.Requested.Fps)) : 15) :
                Math.Min(previewRate, quality != null ? quality.Fps : 15);
            next = next <= 0 || now-next >= 1d/fps ? now+1d/fps : next+1d/fps;
            frameReady = false;
            mono.enabled = true;
            if (publicView != null)
            {
                bool ready;
                try { ready = publicView.Prepare(now, core.Head); }
                catch (Exception) { ready = false; }
                if (!ready)
                {
                    mono.enabled = false;
                    hasPreviewFrame = false; // No stale frame may be confirmed or sent.
                    if (invalidViewSince < 0) invalidViewSince = now;
                    if (now - invalidViewSince >= 1)
                    {
                        capture = null;
                        Stop();
                        message = "Nội dung chưa sẵn sàng hoặc vượt ngân sách trình chiếu.";
                        yield break;
                    }
                    continue;
                }
            }
            invalidViewSince = -1;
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
        if (!texture || !hasPreviewFrame || !preview || !preview.isActiveAndEnabled ||
            preview.texture != texture || sending || !LessonApproved || !Application.isFocused || previewMemory)
            return false;
        if (!string.IsNullOrEmpty(code) || !bridge.Pair("", "", scope, texture, true))
        {
            message = "Chưa ghép được. Mở Desktop trên Wi-Fi riêng.";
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
        Debug.Log($"[I10 Cast] Starting consented pre-warp mono scope={scope} source={texture.width}x{texture.height}");
        return true;
    }

    static void CastStats(string row) => Debug.Log(row);

    void Sample(string row) => measurements?.WriteLine(row);

    void Update()
    {
        if (!texture) return;
        if (!LessonApproved) { Stop(); return; }
        if (!sending)
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (preview && preview.isActiveAndEnabled) lastVisiblePreview = now;
            else if (now - lastVisiblePreview > 3) { Stop(); return; }
            ProbePreview();
            return;
        }
        if (sender.Running)
        {
            if (previewMemory) { Stop(); message="Dừng do thiếu bộ nhớ"; return; }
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
        I10Classroom.AuraOptInRequested = false;
        I10Classroom.DesktopAuraStatusText = "";
        if (bridge) bridge.EndSession();
        sending = frameReady = hasPreviewFrame = false;
        Application.lowMemory -= PreviewMemoryWarning;
        quality = null;
        previewHeat.Dispose();
        if (meter) meter.enabled = false;
        measurements?.Dispose();
        measurements = null;
        message = "Chưa phát";
        RenderPipelineManager.endCameraRendering -= AfterRender;
        if (preview) preview.texture = null;
        preview = null;
        selection = null;
        publicView?.Dispose();
        publicView = null;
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
        if (!focused && (sending || texture)) Stop();
    }
    void OnDisable() => Stop();
    void OnDestroy()
    {
        if (sender) sender.Sample -= CastStats;
        if (core && core.Demos) core.Demos.Loaded -= DemoLoaded;
        if (ReferenceEquals(I10Classroom.Relay, this)) I10Classroom.Relay = null;
    }
}
#endif


