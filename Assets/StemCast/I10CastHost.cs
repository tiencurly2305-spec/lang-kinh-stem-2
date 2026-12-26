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
    RenderTexture texture;
    RawImage preview;
    Coroutine capture;
    StreamWriter measurements;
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
        if (texture) return true;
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
            texture = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            if (!texture.Create()) throw new InvalidOperationException("Mono texture allocation");
            mono.targetTexture = texture;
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
            // Keep the proved preview cap; reduce rendering as the sender lowers its target.
            int fps = sending && sender.Active ? Math.Min(15, Math.Max(8, sender.Requested.Fps)) : 15;
            next = Math.Max(now, next + 1d / fps);
            frameReady = false;
            mono.enabled = true;
            yield return wait;
            mono.enabled = false;
            if (frameReady && sending)
                bridge.Frame(texture, scope, Time.realtimeSinceStartupAsDouble * 1000d, true, LessonApproved);
        }
    }

    public bool Share(string code)
    {
        if (!texture || !hasPreviewFrame || sending || !LessonApproved)
            return false;
        var address = I10LanTrust.Address(8797);
        if (address.Length == 0 || !bridge.Pair(address, code, scope, texture, true))
        {
            message = "Chưa ghép được. Kiểm tra mã và relay trên laptop.";
            return false;
        }
        sending = true;
        try
        {
            var name = "i10-cast-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + ".csv";
            measurements = new StreamWriter(Path.Combine(Application.persistentDataPath, name)) { AutoFlush = true };
            measurements.WriteLine(CastMeter.Header);
            meter.enabled = true;
        }
        catch (IOException) { Debug.LogWarning("[I10 Cast] Unable to record local telemetry"); }
        Debug.Log("[I10 Cast] Starting consented pre-warp mono session at 1280x720");
        return true;
    }

    static void CastStats(string row) => Debug.Log(row);

    void Sample(string row) => measurements?.WriteLine(row);

    void Update()
    {
        if (!texture) return;
        if (!LessonApproved) { Stop(); return; }
        if (!sending || sender.Running) return;
        var reason = sender.State;
        Stop();
        message = "Phiên phát đã dừng (" + reason + ")";
        Debug.Log("[I10 Cast] Ended: " + reason);
    }

    public void Stop()
    {
        if (bridge) bridge.EndSession();
        sending = frameReady = hasPreviewFrame = false;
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


