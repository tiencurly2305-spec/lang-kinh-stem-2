using System.Collections;
using CardboardXR.Stereo;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace CardboardXR.Demos
{
    // Coordinates the existing AR camera and a preview-only RGB fallback.
    public sealed class MrCamera : MonoBehaviour
    {
        CoreServices core;
        WebCamTexture rgb;
        GameObject plane;
        Material picture;
        int previewRotation;
        bool previewMirrored;
        Coroutine opening;
        bool wantsCamera;
        bool previewVisible;
        bool permissionPending;
        public readonly struct CameraCandidate
        {
            public readonly string Name;
            public readonly bool IsFrontFacing;
            public readonly WebCamKind Kind;

            public CameraCandidate(string name, bool isFrontFacing, WebCamKind kind = WebCamKind.WideAngle)
            {
                Name = name ?? string.Empty;
                IsFrontFacing = isFrontFacing;
                Kind = kind;
            }
        }

        public readonly struct RgbCoverageReport
        {
            public readonly int UprightWidth;
            public readonly int UprightHeight;
            public readonly int RotationDeg;
            public readonly bool Mirrored;
            public readonly float HorizontalCropPercent;
            public readonly float VerticalCropPercent;

            public RgbCoverageReport(int uprightWidth, int uprightHeight, int rotationDeg, bool mirrored,
                float horizontalCropPercent, float verticalCropPercent)
            {
                UprightWidth = uprightWidth;
                UprightHeight = uprightHeight;
                RotationDeg = rotationDeg;
                Mirrored = mirrored;
                HorizontalCropPercent = horizontalCropPercent;
                VerticalCropPercent = verticalCropPercent;
            }
        }

        /// <summary>
        /// P0.1: Selects the widest available rear physical camera (preferring UltraWide / WideAngle rear
        /// over Telephoto / Macro / Depth / IR) to maximize real camera FOV on phones such as HONOR Magic6 Pro
        /// without ever claiming geometric crop increases physical FOV.
        /// </summary>
        public static int SelectBestRearCameraIndex(System.Collections.Generic.IReadOnlyList<CameraCandidate> devices)
        {
            if (devices == null || devices.Count == 0) return -1;
            int bestIndex = -1;
            int bestScore = int.MinValue;
            for (int i = 0; i < devices.Count; i++)
            {
                var d = devices[i];
                if (d.IsFrontFacing || string.IsNullOrEmpty(d.Name)) continue;
                string lower = d.Name.ToLowerInvariant();
                if (lower.Contains("depth") || lower.Contains("tof") || lower.Contains("infrared") || lower.Contains("mono"))
                    continue;

                int score = 100;
                if (d.Kind == WebCamKind.UltraWideAngle || lower.Contains("ultra") || lower.Contains("0.5") || lower.Contains("0.6"))
                    score += 60;
                else if (d.Kind == WebCamKind.WideAngle || lower.Contains("wide"))
                    score += 40;
                else if (d.Kind == WebCamKind.Telephoto || lower.Contains("tele") || lower.Contains("periscope") || lower.Contains("zoom"))
                    score -= 40;
                else if (lower.Contains("macro"))
                    score -= 35;

                if (lower.Contains("back") || lower.Contains("rear") || lower.Contains("camera 0") || lower.EndsWith(" 0"))
                    score += 10;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }
            if (bestIndex >= 0) return bestIndex;
            for (int i = 0; i < devices.Count; i++)
                if (!devices[i].IsFrontFacing && !string.IsNullOrEmpty(devices[i].Name)) return i;
            return -1;
        }

        public static int SelectBestRearCameraIndex(WebCamDevice[] devices)
        {
            if (devices == null || devices.Length == 0) return -1;
            var list = new CameraCandidate[devices.Length];
            for (int i = 0; i < devices.Length; i++)
                list[i] = new CameraCandidate(devices[i].name, devices[i].isFrontFacing, devices[i].kind);
            return SelectBestRearCameraIndex(list);
        }

        public static RgbCoverageReport ComputeRgbCoverageReport(
            int frameWidth, int frameHeight, int rotationDeg, bool mirrored,
            Vector2 requiredSpanAtDepth, Vector2 quadScale)
        {
            bool quarter = rotationDeg == 90 || rotationDeg == 270;
            int uprightW = quarter ? frameHeight : frameWidth;
            int uprightH = quarter ? frameWidth : frameHeight;
            float quadW = quarter ? quadScale.y : quadScale.x;
            float quadH = quarter ? quadScale.x : quadScale.y;
            float visX = quadW > 1e-5f ? Mathf.Clamp01(requiredSpanAtDepth.x / quadW) : 1f;
            float visY = quadH > 1e-5f ? Mathf.Clamp01(requiredSpanAtDepth.y / quadH) : 1f;
            return new RgbCoverageReport(uprightW, uprightH, rotationDeg, mirrored,
                (1f - visX) * 100f, (1f - visY) * 100f);
        }

        public string SelectedCameraName { get; private set; } = "";
        public RgbCoverageReport LastCoverageReport { get; private set; }
        public string Status { get; private set; } = "3DoF · Nền an toàn";
        public bool WantsCamera => wantsCamera;
        public WebCamTexture RgbTexture => previewVisible && rgb && rgb.isPlaying && rgb.width >= 64 && rgb.height >= 64 ? rgb : null;
        // Upright display dimensions at the quad depth, in head-local units.
        public Vector3 PreviewSize
        {
            get
            {
                if (!RgbTexture || !plane || !plane.activeInHierarchy ||
                    rgb.videoRotationAngle != previewRotation || rgb.videoVerticallyMirrored != previewMirrored)
                    return Vector3.zero;
                var size = plane.transform.localScale;
                var z = plane.transform.localPosition.z;
                return previewRotation == 90 || previewRotation == 270
                    ? new Vector3(size.y, size.x, z) : new Vector3(size.x, size.y, z);
            }
        }
        public bool HasRecentRgbFrame => RgbTexture != null;

        public void Bind(CoreServices services)
        {
            core = services;
            core.Fusion.ModeChanging += OnModeChanging;
        }
        void OnModeChanging(HeadPoseFusion.Mode mode)
        {
            if (mode == HeadPoseFusion.Mode.SixDof) BeforeAr();
        }
        public void SetEnabled(bool enabled)
        {
            wantsCamera = enabled;
            PlayerPrefs.SetInt("mr01-camera", enabled ? 1 : 0);
            PlayerPrefs.Save();
            if (opening != null) StopCoroutine(opening);
            opening = null;
            StopPreview();
            if (!enabled)
            {
                core.Apply(new CoreState(false, false, false));
                Status = "3DoF · Camera tắt";
                return;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                if (permissionPending) return;
                permissionPending = true;
                Status = "3DoF · Chờ quyền camera";
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ => { permissionPending = false; if (wantsCamera) Begin(); };
                callbacks.PermissionDenied += _ => { permissionPending = false; Status = "3DoF · Kiểm tra quyền camera"; };
                Permission.RequestUserPermission(Permission.Camera, callbacks);
                return;
            }
#endif
            Begin();
        }

        void Begin()
        {
            if (opening != null) StopCoroutine(opening);
            opening = StartCoroutine(StartCamera());
        }

        IEnumerator StartCamera()
        {
            // Start the same camera and pose source used by the on-device launch test.
            // Availability checking before activating the source selected the RGB branch on HONOR.
            yield return null;
            if (!wantsCamera) { opening = null; yield break; }
            Status = "Đang mở camera";
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                Status = "3DoF · Chưa cấp quyền camera";
                opening = null;
                yield break;
            }
            Debug.Log("[MR01 Camera] Opening ARCore through the Core ArPoseSource");
            if (!core.Passthrough.IsOn) core.Apply(new CoreState(true, true, true));
            float deadline = Time.unscaledTime + 6f;
            while (wantsCamera && core.Passthrough.IsOn && !core.Passthrough.HasCameraImage && Time.unscaledTime < deadline)
                yield return null;
            if (core.Passthrough.IsOn && core.Passthrough.HasCameraImage)
            {
                Status = core.Fusion.IsArTracking ? "6DoF · ARCore" : "ARCore · Đang tìm vị trí";
                Debug.Log("[MR01 Camera] Actual AR camera frame received");
                opening = null;
                yield break;
            }
            Debug.LogWarning("[MR01 Camera] No AR camera frame, switching to RGB preview");
#endif
            if (wantsCamera) yield return StartPreview();
            opening = null;
        }

        IEnumerator StartPreview()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera)) yield break;
#endif
            // Release ARCore camera while keeping H09 hand tracking enabled for RGB fallback UI rays.
            core.Apply(new CoreState(false, false, true));
            core.Rig?.ClearPassthroughFrustum();
            // Give ARFoundation a frame to close the camera before opening RGB.
            yield return new WaitForSecondsRealtime(.6f);
            if (!wantsCamera || core.Passthrough.IsOn || core.Fusion.CurrentMode != HeadPoseFusion.Mode.ThreeDof)
                yield break;
            var devices = WebCamTexture.devices;
            int bestIndex = SelectBestRearCameraIndex(devices);
            if (bestIndex < 0)
            {
                Status = "3DoF · Không tìm thấy camera sau";
                yield break;
            }
            var camera = devices[bestIndex];
            SelectedCameraName = camera.name;
            // Request 1920x1080@30 so Android negotiates the widest uncropped rear stream available (falls back cleanly if unsupported).
            rgb = new WebCamTexture(camera.name, 1920, 1080, 30);
            try { rgb.Play(); }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[MR01 Camera] " + ex.Message);
                StopPreview();
                Status = "3DoF · Camera chưa khả dụng";
                yield break;
            }
            float limit = Time.unscaledTime + 5f;
            while ((!rgb.didUpdateThisFrame || rgb.width < 64 || rgb.height < 64) && Time.unscaledTime < limit) yield return null;
            if (!rgb.didUpdateThisFrame || rgb.width < 64 || rgb.height < 64)
            {
                StopPreview();
                Status = "3DoF · Không nhận được ảnh";
                yield break;
            }

            var shader = Resources.Load<Shader>("MrRgbPreview");
            if (!shader) { StopPreview(); Status = "3DoF · Thiếu shader nền RGB"; Debug.LogError("[MR01 Camera] RGB shader missing"); yield break; }
            plane = GameObject.CreatePrimitive(PrimitiveType.Quad);
            plane.name = "MR-01 RGB";
            Destroy(plane.GetComponent<Collider>());
            plane.transform.SetParent(core.Head, false);
            plane.transform.localPosition = new Vector3(0, 0, 3.6f);
            picture = new Material(shader);
            picture.SetTexture("_BaseMap", rgb);
            if (!FitPreview(true))
            {
                StopPreview();
                Status = "3DoF · Chưa xác định khung hình RGB";
                yield break;
            }
            plane.GetComponent<Renderer>().sharedMaterial = picture;
            VirtualEnvironment.SetAllHidden(true);
            previewVisible = true;
            Status = "3DoF · Camera RGB (không ARCore)";
            var rep = LastCoverageReport;
            Debug.Log($"[MR01 Camera] Rear '{SelectedCameraName}' (kind={camera.kind}) RGB {rgb.width}x{rgb.height} " +
                      $"(upright {rep.UprightWidth}x{rep.UprightHeight}, rot {rep.RotationDeg}, mirror {rep.Mirrored}); " +
                      $"quad {plane.transform.localScale}; geometric cover crop H={rep.HorizontalCropPercent:F1}% V={rep.VerticalCropPercent:F1}% " +
                      "(cover crop does not increase physical FOV)");
        }

        // The RGB fallback has no camera intrinsics or world anchors. Keep this
        // visual crop separate from PassthroughController and its calibrated rays.
        bool FitPreview(bool initial)
        {
            int rotation = rgb.videoRotationAngle;
            var quad = plane.transform;
            if (!core.Rig.TryGetRgbPreviewBounds(quad.localPosition.z, out var bounds) ||
                !bounds.TryCover(rgb.width, rgb.height, rotation, out var width, out var height))
                return false;

            if (initial || rotation != previewRotation)
            {
                quad.localRotation = Quaternion.Euler(0, 0, -rotation);
                previewRotation = rotation;
            }
            var size = new Vector3(width, height, 1f);
            if (initial || quad.localScale != size) quad.localScale = size;

            bool mirror = rgb.videoVerticallyMirrored;
            if (initial || previewMirrored != mirror)
            {
                picture.SetTextureScale("_BaseMap", mirror ? new Vector2(1, -1) : Vector2.one);
                picture.SetTextureOffset("_BaseMap", mirror ? Vector2.up : Vector2.zero);
                previewMirrored = mirror;
            }
            LastCoverageReport = ComputeRgbCoverageReport(
                rgb.width, rgb.height, rotation, mirror,
                new Vector2(bounds.Width, bounds.Height),
                new Vector2(width, height));
            return true;
        }

        void LateUpdate()
        {
            // A viewer change rebuilds the eyes. A transient invalid camera frame
            // during a resize must not replace the previous valid geometry.
            if (previewVisible && rgb && plane && rgb.width >= 64 && rgb.height >= 64)
                FitPreview(false);
        }

        public void BeforeAr()
        {
            if (rgb || plane)
            {
                if (opening != null) StopCoroutine(opening);
                opening = null;
                StopPreview();
            }
        }

        void Update()
        {
            if (!core || !wantsCamera || opening != null || !core.Passthrough.IsOn) return;
            Status = core.Fusion.TrackingModeLabel;
        }

        public void RecoverRotation()
        {
            if (!wantsCamera || !isActiveAndEnabled) return;
            if (opening != null) StopCoroutine(opening);
            opening = StartCoroutine(RecoverPreview());
        }

        IEnumerator RecoverPreview()
        {
            Status = "3DoF · Đang chuyển nguồn ảnh";
            yield return StartPreview();
            opening = null;
        }

        void StopPreview()
        {
            if (rgb) { rgb.Stop(); Destroy(rgb); }
            if (plane) { plane.SetActive(false); Destroy(plane); }
            if (picture) Destroy(picture);
            rgb = null; plane = null; picture = null;
            if (previewVisible) VirtualEnvironment.SetAllHidden(false);
            previewVisible = false;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                if (opening != null) StopCoroutine(opening);
                opening = null;
                StopPreview();
            }
            else if (core && wantsCamera && !permissionPending && !core.Passthrough.IsOn)
                Begin();
        }

        void OnDestroy()
        {
            if (core && core.Fusion) core.Fusion.ModeChanging -= OnModeChanging;
            StopPreview();
        }
    }
}
