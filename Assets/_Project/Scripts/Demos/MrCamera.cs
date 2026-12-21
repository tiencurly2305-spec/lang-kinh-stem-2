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
        Coroutine opening;
        bool wantsCamera;
        bool previewVisible;
        bool permissionPending;
        public string Status { get; private set; } = "3DoF · Nền an toàn";
        public bool WantsCamera => wantsCamera;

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
            core.Apply(new CoreState(false, false, false));
            // Give ARFoundation a frame to close the camera before opening RGB.
            yield return new WaitForSecondsRealtime(.6f);
            if (!wantsCamera || core.Passthrough.IsOn || core.Fusion.CurrentMode != HeadPoseFusion.Mode.ThreeDof)
                yield break;
            var camera = System.Array.Find(WebCamTexture.devices, d => !d.isFrontFacing);
            if (string.IsNullOrEmpty(camera.name))
            {
                Status = "3DoF · Không tìm thấy camera sau";
                yield break;
            }
            rgb = new WebCamTexture(camera.name, 1280, 720, 30);
            try { rgb.Play(); }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[MR01 Camera] " + ex.Message);
                StopPreview();
                Status = "3DoF · Camera chưa khả dụng";
                yield break;
            }
            float limit = Time.unscaledTime + 5f;
            while ((!rgb.didUpdateThisFrame || rgb.width < 64) && Time.unscaledTime < limit) yield return null;
            if (!rgb.didUpdateThisFrame || rgb.width < 64)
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
            int rotation = rgb.videoRotationAngle;
            float aspect = (float)rgb.width / rgb.height;
            plane.transform.localRotation = Quaternion.Euler(0, 0, -rotation);
            float h = rotation % 180 == 0 ? 3.2f : 3.2f / Mathf.Max(aspect,.01f);
            plane.transform.localScale = new Vector3(h * aspect, h, 1);
            picture = new Material(shader);
            picture.SetTexture("_BaseMap", rgb);
            if (rgb.videoVerticallyMirrored)
            {
                picture.SetTextureScale("_BaseMap", new Vector2(1, -1));
                picture.SetTextureOffset("_BaseMap", new Vector2(0, 1));
            }
            plane.GetComponent<Renderer>().sharedMaterial = picture;
            VirtualEnvironment.SetAllHidden(true);
            previewVisible = true;
            Status = "3DoF · Camera RGB";
            Debug.Log($"[MR01 Camera] RGB frame {rgb.width}x{rgb.height}; rotation {rotation}");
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
            Status = core.Fusion.TrackingPhase switch
            {
                SpatialTrackingPhase.Tracking6Dof => "6DoF · ARCore",
                SpatialTrackingPhase.TrackingLimited => "6DoF · Vị trí hạn chế",
                SpatialTrackingPhase.TrackingLost => "Giữ vị trí · Mất dấu",
                SpatialTrackingPhase.Relocalizing => "Đang khôi phục vị trí",
                SpatialTrackingPhase.Fallback3Dof => "3DoF · Giữ nền camera",
                _ => "ARCore · Đang tìm vị trí"
            };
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
