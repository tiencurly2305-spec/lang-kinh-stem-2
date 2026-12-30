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
        public enum MainCameraVerificationStatus
        {
            VerifiedPhysicalMain1x = 0,
            MainCameraUnverifiedLogicalAutoSwitch = 1,
            MainCameraUnverifiedNoCamera2 = 2,
            MainCameraUnavailable = 3,
            MainCameraUnverifiedWebCamIdMapping = 4,
        }

        public readonly struct CameraCandidate
        {
            public readonly string Name;
            public readonly bool IsFrontFacing;
            public readonly WebCamKind Kind;
            public readonly Vector2Int[] AvailableResolutions;
            public readonly string HardwareCameraId;

            public CameraCandidate(string name, bool isFrontFacing, WebCamKind kind = WebCamKind.WideAngle,
                Vector2Int[] availableResolutions = null, string hardwareCameraId = "")
            {
                Name = name ?? string.Empty;
                IsFrontFacing = isFrontFacing;
                Kind = kind;
                AvailableResolutions = availableResolutions;
                HardwareCameraId = hardwareCameraId ?? string.Empty;
            }
        }

        /// <summary>
        /// Physical sensor & optical characteristics read from Android Camera2 CameraCharacteristics.
        /// Used to lock strictly onto the 1x (~21-34 mm 35mm-equiv) 50MP main rear physical camera
        /// without guessing camera ID "0" or zoom 1.0, and without falling back to UltraWide/Tele/Depth.
        /// </summary>
        public readonly struct Camera2PhysicalDescriptor
        {
            public readonly string CameraId;
            public readonly bool LensFacingBack;
            public readonly bool HasBackwardCompatibleRgb;
            public readonly bool IsDepthOnly;
            public readonly bool IsLogicalMultiCamera;
            public readonly string[] PhysicalSubCameraIds;
            public readonly Vector2 SensorPhysicalSizeMm;
            public readonly Vector2Int PixelArraySize;
            public readonly float PrimaryFocalLengthMm;
            public readonly Vector2Int[] StreamOutputSizes;

            public Camera2PhysicalDescriptor(
                string cameraId,
                bool lensFacingBack,
                bool hasBackwardCompatibleRgb,
                bool isDepthOnly,
                bool isLogicalMultiCamera,
                Vector2 sensorPhysicalSizeMm,
                Vector2Int pixelArraySize,
                float primaryFocalLengthMm,
                string[] physicalSubCameraIds = null,
                Vector2Int[] streamOutputSizes = null)
            {
                CameraId = cameraId ?? string.Empty;
                LensFacingBack = lensFacingBack;
                HasBackwardCompatibleRgb = hasBackwardCompatibleRgb;
                IsDepthOnly = isDepthOnly;
                IsLogicalMultiCamera = isLogicalMultiCamera;
                SensorPhysicalSizeMm = sensorPhysicalSizeMm;
                PixelArraySize = pixelArraySize;
                PrimaryFocalLengthMm = primaryFocalLengthMm;
                PhysicalSubCameraIds = physicalSubCameraIds ?? System.Array.Empty<string>();
                StreamOutputSizes = streamOutputSizes ?? System.Array.Empty<Vector2Int>();
            }

            public float SensorAreaMm2 => Mathf.Max(0f, SensorPhysicalSizeMm.x) * Mathf.Max(0f, SensorPhysicalSizeMm.y);
            public double Megapixels => (Mathf.Max(0, PixelArraySize.x) * (double)Mathf.Max(0, PixelArraySize.y)) / 1_000_000.0;
            public float Equivalent35mmFocalMm =>
                SensorPhysicalSizeMm.x > 0.1f && PrimaryFocalLengthMm > 0.1f
                    ? 36f * PrimaryFocalLengthMm / SensorPhysicalSizeMm.x
                    : 0f;
            public bool IsStandard1xFocalRange => Equivalent35mmFocalMm >= 20.5f && Equivalent35mmFocalMm <= 34.5f;
        }

        public readonly struct MainCameraSelectionResult
        {
            public readonly MainCameraVerificationStatus VerificationStatus;
            public readonly int SelectedWebCamIndex;
            public readonly string CameraId;
            public readonly string DiagnosticCode;
            public readonly float Equivalent35mmFocalMm;
            public readonly float SensorAreaMm2;
            public readonly double SensorMegapixels;

            public MainCameraSelectionResult(
                MainCameraVerificationStatus verificationStatus,
                int selectedWebCamIndex,
                string cameraId,
                string diagnosticCode,
                float equivalent35mmFocalMm = 0f,
                float sensorAreaMm2 = 0f,
                double sensorMegapixels = 0.0)
            {
                VerificationStatus = verificationStatus;
                SelectedWebCamIndex = selectedWebCamIndex;
                CameraId = cameraId ?? string.Empty;
                DiagnosticCode = diagnosticCode ?? string.Empty;
                Equivalent35mmFocalMm = equivalent35mmFocalMm;
                SensorAreaMm2 = sensorAreaMm2;
                SensorMegapixels = sensorMegapixels;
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

        public static bool IsExcludedSensorCamera(CameraCandidate candidate)
        {
            if (candidate.IsFrontFacing || string.IsNullOrEmpty(candidate.Name)) return true;
            if (candidate.Kind == WebCamKind.UltraWideAngle ||
                candidate.Kind == WebCamKind.Telephoto ||
                candidate.Kind == WebCamKind.ColorAndDepth)
                return true;
            string lower = candidate.Name.ToLowerInvariant();
            return lower.Contains("depth") || lower.Contains("tof") || lower.Contains("infrared") ||
                   lower.Contains("thermal") || lower.Contains("lidar") || lower.Contains("mono") ||
                   lower.Contains("ultra") || lower.Contains("0.5x") || lower.Contains("0.6x") ||
                   lower.Contains("tele") || lower.Contains("periscope") || lower.Contains("macro") ||
                   lower.EndsWith(" ir") || lower.Contains("_ir") || lower.Contains(" ir ");
        }

        /// <summary>
        /// P0.1 Directive: Selects ONLY the physical 1x (~21-34 mm 35mm-equiv) main rear RGB sensor
        /// via Camera2 metadata. Rejects UltraWide, Telephoto/Periscope (even if higher MP like 180MP!),
        /// Macro, Depth/ToF, Front, and refuses to silently accept an unlocked LOGICAL_MULTI_CAMERA
        /// wrapper when its physical 1x camera is hidden from Unity WebCamTexture.
        /// Never assumes camera ID "0" or index 0 is the main camera.
        /// </summary>
        public static MainCameraSelectionResult EvaluateMain1xRearCamera(
            System.Collections.Generic.IReadOnlyList<CameraCandidate> webCamDevices,
            System.Collections.Generic.IReadOnlyList<Camera2PhysicalDescriptor> camera2Descriptors)
        {
            if (webCamDevices == null || webCamDevices.Count == 0)
                return new MainCameraSelectionResult(MainCameraVerificationStatus.MainCameraUnavailable, -1, "", "MAIN_CAMERA_UNAVAILABLE_NO_DEVICES");

            // Case A: Camera2 physical metadata available (Android device or injected device profile test).
            if (camera2Descriptors != null && camera2Descriptors.Count > 0)
            {
                int bestPhysicalDescIdx = -1;
                float bestScore = float.NegativeInfinity;
                bool sawLogical1xCandidate = false;
                string logicalId = "";

                for (int i = 0; i < camera2Descriptors.Count; i++)
                {
                    var d = camera2Descriptors[i];
                    if (!d.LensFacingBack || !d.HasBackwardCompatibleRgb || d.IsDepthOnly) continue;
                    // Strictly enforce 1x standard focal length (rejects UltraWide <20.5mm and Telephoto >34.5mm).
                    if (!d.IsStandard1xFocalRange) continue;
                    // Reject tiny auxiliary/macro sensors (< 20 mm^2 physical area or < 10 MP binned/full array).
                    if (d.SensorAreaMm2 < 20f || d.Megapixels < 10.0) continue;

                    if (d.IsLogicalMultiCamera || (d.PhysicalSubCameraIds != null && d.PhysicalSubCameraIds.Length > 1))
                    {
                        sawLogical1xCandidate = true;
                        logicalId = d.CameraId;
                        continue;
                    }

                    // Rank standalone physical 1x main sensors by physical sensor area (1/1.3" 50MP main is largest 1x sensor),
                    // with proximity to 50MP (or 12.5MP 4-in-1 Quad-Bayer binned output of 50MP) as secondary tie-breaker.
                    bool is50MpClass = (d.Megapixels >= 45.0 && d.Megapixels <= 56.0) || (d.Megapixels >= 11.8 && d.Megapixels <= 13.5);
                    float score = d.SensorAreaMm2 * 10f + (is50MpClass ? 25f : 0f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestPhysicalDescIdx = i;
                    }
                }

                if (bestPhysicalDescIdx >= 0)
                {
                    var chosen = camera2Descriptors[bestPhysicalDescIdx];
                    int webCamIdx = MatchVerifiedWebCamDeviceToCameraId(webCamDevices, camera2Descriptors, chosen.CameraId);
                    if (webCamIdx >= 0 && !IsExcludedSensorCamera(webCamDevices[webCamIdx]))
                    {
                        return new MainCameraSelectionResult(
                            MainCameraVerificationStatus.VerifiedPhysicalMain1x,
                            webCamIdx,
                            chosen.CameraId,
                            "MAIN_1X_PHYSICAL_VERIFIED",
                            chosen.Equivalent35mmFocalMm,
                            chosen.SensorAreaMm2,
                            chosen.Megapixels);
                    }

                    // Do NOT guess by list order or substring when multiple rear cameras exist without an explicit HardwareCameraId!
                    // Runtime Android opener must probe actual opened Camera2 ID via CameraManager.AvailabilityCallback.
                    return new MainCameraSelectionResult(
                        MainCameraVerificationStatus.MainCameraUnverifiedWebCamIdMapping,
                        -1,
                        chosen.CameraId,
                        "MAIN_CAMERA_UNVERIFIED_WEBCAM_ID_AMBIGUOUS",
                        chosen.Equivalent35mmFocalMm,
                        chosen.SensorAreaMm2,
                        chosen.Megapixels);
                }

                if (sawLogical1xCandidate)
                {
                    return new MainCameraSelectionResult(
                        MainCameraVerificationStatus.MainCameraUnverifiedLogicalAutoSwitch,
                        -1,
                        logicalId,
                        "MAIN_CAMERA_UNVERIFIED_LOGICAL_MULTI_CAMERA");
                }

                return new MainCameraSelectionResult(
                    MainCameraVerificationStatus.MainCameraUnavailable,
                    -1,
                    "",
                    "MAIN_CAMERA_UNAVAILABLE_NO_1X_PHYSICAL_MATCH");
            }

            // Case B: Desktop / Editor without Android Camera2 metadata — never claim verified physical 1x!
            for (int i = 0; i < webCamDevices.Count; i++)
            {
                if (!IsExcludedSensorCamera(webCamDevices[i]))
                {
                    return new MainCameraSelectionResult(
                        MainCameraVerificationStatus.MainCameraUnverifiedNoCamera2,
                        i,
                        webCamDevices[i].Name,
                        "MAIN_CAMERA_UNVERIFIED_NO_CAMERA2_METADATA");
                }
            }

            return new MainCameraSelectionResult(
                MainCameraVerificationStatus.MainCameraUnavailable,
                -1,
                "",
                "MAIN_CAMERA_UNAVAILABLE");
        }

        /// <summary>
        /// Strict, zero-heuristic HardwareCameraId matcher (Codex #8171013756):
        /// NEVER matches by loose substring ("id=5" vs "id=50") and NEVER assumes equal list counts
        /// share identical order. Matches only:
        /// 1. Explicit ordinal HardwareCameraId, OR
        /// 2. Unambiguous single-rear-camera hardware (1 rear Camera2 sensor & 1 non-front WebCamDevice), OR
        /// 3. Exact, unique Camera2 SCALER_STREAM_CONFIGURATION_MAP SurfaceTexture resolution-set fingerprint
        ///    (uniquely 1 Camera2 back descriptor AND uniquely 1 rear WebCamDevice share that exact resolution set).
        /// </summary>
        static int MatchVerifiedWebCamDeviceToCameraId(
            System.Collections.Generic.IReadOnlyList<CameraCandidate> webCamDevices,
            System.Collections.Generic.IReadOnlyList<Camera2PhysicalDescriptor> camera2Descriptors,
            string cameraId)
        {
            if (string.IsNullOrEmpty(cameraId)) return -1;
            int exactMatches = 0;
            int matchedIdx = -1;
            for (int i = 0; i < webCamDevices.Count; i++)
            {
                string hwId = webCamDevices[i].HardwareCameraId;
                if (!string.IsNullOrEmpty(hwId) && string.Equals(hwId, cameraId, System.StringComparison.Ordinal))
                {
                    exactMatches++;
                    matchedIdx = i;
                }
            }
            if (exactMatches == 1) return matchedIdx;
            if (exactMatches > 1) return -1;

            // Unambiguous single-rear-camera hardware (1 back Camera2 sensor total and 1 non-front WebCamDevice total):
            int backCamera2Count = 0;
            int chosenDescIdx = -1;
            for (int i = 0; i < camera2Descriptors.Count; i++)
            {
                if (camera2Descriptors[i].LensFacingBack) backCamera2Count++;
                if (string.Equals(camera2Descriptors[i].CameraId, cameraId, System.StringComparison.Ordinal))
                    chosenDescIdx = i;
            }
            if (backCamera2Count == 1)
            {
                int rearWebCamCount = 0;
                int rearIdx = -1;
                for (int i = 0; i < webCamDevices.Count; i++)
                {
                    if (!webCamDevices[i].IsFrontFacing)
                    {
                        rearWebCamCount++;
                        rearIdx = i;
                    }
                }
                if (rearWebCamCount == 1) return rearIdx;
            }

            // Unique SCALER_STREAM_CONFIGURATION_MAP resolution-table fingerprint match (when Unity Android omits HardwareCameraId):
            if (chosenDescIdx >= 0)
            {
                var targetSizes = camera2Descriptors[chosenDescIdx].StreamOutputSizes;
                if (targetSizes != null && targetSizes.Length > 0)
                {
                    // Ensure no OTHER Camera2 descriptor shares the identical output resolution set.
                    int descFingerprintMatches = 0;
                    for (int i = 0; i < camera2Descriptors.Count; i++)
                    {
                        if (HasIdenticalResolutionSet(targetSizes, camera2Descriptors[i].StreamOutputSizes))
                            descFingerprintMatches++;
                    }
                    if (descFingerprintMatches == 1)
                    {
                        int webCamFingerprintMatches = 0;
                        int webCamFingerprintIdx = -1;
                        for (int i = 0; i < webCamDevices.Count; i++)
                        {
                            if (webCamDevices[i].IsFrontFacing) continue;
                            if (HasIdenticalResolutionSet(targetSizes, webCamDevices[i].AvailableResolutions))
                            {
                                webCamFingerprintMatches++;
                                webCamFingerprintIdx = i;
                            }
                        }
                        if (webCamFingerprintMatches == 1) return webCamFingerprintIdx;
                    }
                }
            }
            return -1;
        }

        static bool HasIdenticalResolutionSet(Vector2Int[] a, Vector2Int[] b)
        {
            if (a == null || b == null || a.Length == 0 || b.Length == 0) return false;
            var setA = new System.Collections.Generic.HashSet<Vector2Int>(a);
            var setB = new System.Collections.Generic.HashSet<Vector2Int>(b);
            return setA.Count == setB.Count && setA.SetEquals(setB);
        }

        /// <summary>
        /// Verifies that live ARCore XRCameraIntrinsics match the physical 1x main rear camera's
        /// 35mm-equivalent horizontal focal length (~20.5-34.5 mm), rejecting UltraWide (<20.5 mm)
        /// or Telephoto (>34.5 mm) streams so the ARCore path cannot bypass 1x verification.
        /// </summary>
        public static bool VerifyArCoreIntrinsicsMatchMain1x(
            Vector2 focalLengthPx,
            Vector2Int resolutionPx,
            Camera2PhysicalDescriptor main1xDescriptor,
            out float measuredEq35Mm,
            out string rejectReason)
        {
            measuredEq35Mm = 0f;
            if (resolutionPx.x <= 0 || resolutionPx.y <= 0 || focalLengthPx.x <= 0f || focalLengthPx.y <= 0f ||
                !float.IsFinite(focalLengthPx.x) || !float.IsFinite(focalLengthPx.y))
            {
                rejectReason = "ARCORE_INTRINSICS_INVALID";
                return false;
            }

            // Use landscape major axis (sensor full horizontal span) for orientation-invariant 35mm equivalent focal length.
            bool landscape = resolutionPx.x >= resolutionPx.y;
            float majorPx = landscape ? resolutionPx.x : resolutionPx.y;
            float majorFocalPx = landscape ? focalLengthPx.x : focalLengthPx.y;
            measuredEq35Mm = 36f * majorFocalPx / majorPx;

            if (measuredEq35Mm < 20.5f || measuredEq35Mm > 34.5f)
            {
                rejectReason = $"ARCORE_FOCAL_OUTSIDE_1X_RANGE ({measuredEq35Mm:F1}mm)";
                return false;
            }

            float expectedEq35 = main1xDescriptor.Equivalent35mmFocalMm;
            if (expectedEq35 > 0.1f)
            {
                float relDiff = Mathf.Abs(measuredEq35Mm - expectedEq35) / expectedEq35;
                // Allow up to 22% horizontal EIS/16:9 crop margin while rejecting 0.5x UltraWide (~50% diff) and 2.5x Tele (~170% diff).
                if (relDiff > 0.22f)
                {
                    rejectReason = $"ARCORE_FOCAL_MISMATCH_MAIN1X (measured={measuredEq35Mm:F1}mm vs main={expectedEq35:F1}mm)";
                    return false;
                }
            }

            rejectReason = string.Empty;
            return true;
        }

        /// <summary>
        /// Selects a high-FPS, thermal-safe preview stream resolution (preferring 4:3 native 50MP sensor
        /// aspect 1440x1080 / 1280x960 for zero vertical sensor crop, or 1280x720 / 1920x1080 16:9) —
        /// never requesting an unbinned 50MP stream.
        /// </summary>
        public static Vector2Int SelectOptimalPreviewStreamResolution(System.Collections.Generic.IReadOnlyList<Vector2Int> available)
        {
            if (available == null || available.Count == 0)
                return new Vector2Int(1280, 960);

            Vector2Int[] preferred =
            {
                new(1440, 1080),
                new(1280, 960),
                new(1280, 720),
                new(1920, 1080),
                new(960, 720),
            };
            for (int p = 0; p < preferred.Length; p++)
            {
                for (int i = 0; i < available.Count; i++)
                {
                    if (available[i].x == preferred[p].x && available[i].y == preferred[p].y)
                        return preferred[p];
                }
            }

            Vector2Int best = new(1280, 960);
            int bestScore = int.MinValue;
            for (int i = 0; i < available.Count; i++)
            {
                var r = available[i];
                if (r.x < 640 || r.y < 480 || r.x > 1920 || r.y > 1440) continue;
                bool is4By3 = Mathf.Abs((r.x / (float)r.y) - (4f / 3f)) < 0.04f;
                int score = (is4By3 ? 500 : 200) - Mathf.Abs(r.y - 960);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = r;
                }
            }
            return best;
        }

        // Legacy single-argument helper retained for compatibility: strictly rejects UltraWide/Tele/Depth/Front
        // and marks Camera2 as unverified unless EvaluateMain1xRearCamera is supplied with Camera2 metadata.
        public static int SelectBestRearCameraIndex(System.Collections.Generic.IReadOnlyList<CameraCandidate> devices)
            => EvaluateMain1xRearCamera(devices, null).SelectedWebCamIndex;

        public static int SelectBestRearCameraIndex(WebCamDevice[] devices)
        {
            var candidates = ToCandidates(devices);
            return EvaluateMain1xRearCamera(candidates, null).SelectedWebCamIndex;
        }

        static CameraCandidate[] ToCandidates(WebCamDevice[] devices)
        {
            if (devices == null || devices.Length == 0) return System.Array.Empty<CameraCandidate>();
            var list = new CameraCandidate[devices.Length];
            for (int i = 0; i < devices.Length; i++)
            {
                Vector2Int[] res = null;
                if (devices[i].availableResolutions != null && devices[i].availableResolutions.Length > 0)
                {
                    res = new Vector2Int[devices[i].availableResolutions.Length];
                    for (int r = 0; r < res.Length; r++)
                        res[r] = new Vector2Int(devices[i].availableResolutions[r].width, devices[i].availableResolutions[r].height);
                }
                list[i] = new CameraCandidate(devices[i].name, devices[i].isFrontFacing, devices[i].kind, res);
            }
            return list;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static bool TryQueryAndroidCamera2Metadata(out Camera2PhysicalDescriptor[] descriptors)
        {
            descriptors = null;
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                using var camManager = activity.Call<AndroidJavaObject>("getSystemService", "camera");
                if (camManager == null) return false;
                using var charsClass = new AndroidJavaClass("android.hardware.camera2.CameraCharacteristics");
                using var lensFacingKey = charsClass.GetStatic<AndroidJavaObject>("LENS_FACING");
                using var capsKey = charsClass.GetStatic<AndroidJavaObject>("REQUEST_AVAILABLE_CAPABILITIES");
                using var physSizeKey = charsClass.GetStatic<AndroidJavaObject>("SENSOR_INFO_PHYSICAL_SIZE");
                using var pixelArrayKey = charsClass.GetStatic<AndroidJavaObject>("SENSOR_INFO_PIXEL_ARRAY_SIZE");
                using var focalKey = charsClass.GetStatic<AndroidJavaObject>("LENS_INFO_AVAILABLE_FOCAL_LENGTHS");
                using var streamMapKey = charsClass.GetStatic<AndroidJavaObject>("SCALER_STREAM_CONFIGURATION_MAP");
                using var surfaceTexClass = new AndroidJavaClass("android.graphics.SurfaceTexture");
                using var surfaceTexJavaClass = surfaceTexClass.GetRawClass() != System.IntPtr.Zero
                    ? new AndroidJavaClass("java.lang.Class").CallStatic<AndroidJavaObject>("forName", "android.graphics.SurfaceTexture")
                    : null;

                var ids = camManager.Call<string[]>("getCameraIdList");
                if (ids == null || ids.Length == 0) return false;
                var list = new System.Collections.Generic.List<Camera2PhysicalDescriptor>(ids.Length);
                for (int i = 0; i < ids.Length; i++)
                {
                    string id = ids[i];
                    using var chars = camManager.Call<AndroidJavaObject>("getCameraCharacteristics", id);
                    if (chars == null) continue;

                    using var facingObj = chars.Call<AndroidJavaObject>("get", lensFacingKey);
                    int facing = facingObj != null ? facingObj.Call<int>("intValue") : -1;
                    bool isBack = facing == 1; // LENS_FACING_BACK == 1

                    int[] caps = chars.Call<int[]>("get", capsKey) ?? System.Array.Empty<int>();
                    bool hasCompat = false, hasDepth = false, hasLogical = false, hasMono = false;
                    for (int c = 0; c < caps.Length; c++)
                    {
                        if (caps[c] == 0) hasCompat = true;       // BACKWARD_COMPATIBLE
                        else if (caps[c] == 8) hasDepth = true;   // DEPTH_OUTPUT
                        else if (caps[c] == 11) hasLogical = true;// LOGICAL_MULTI_CAMERA
                        else if (caps[c] == 12) hasMono = true;   // MONOCHROME
                    }

                    Vector2 sensorMm = Vector2.zero;
                    using (var sz = chars.Call<AndroidJavaObject>("get", physSizeKey))
                    {
                        if (sz != null)
                            sensorMm = new Vector2(sz.Call<float>("getWidth"), sz.Call<float>("getHeight"));
                    }

                    Vector2Int pixelArr = Vector2Int.zero;
                    using (var px = chars.Call<AndroidJavaObject>("get", pixelArrayKey))
                    {
                        if (px != null)
                            pixelArr = new Vector2Int(px.Call<int>("getWidth"), px.Call<int>("getHeight"));
                    }

                    float[] focals = chars.Call<float[]>("get", focalKey);
                    float primaryFocal = (focals != null && focals.Length > 0) ? focals[0] : 0f;

                    string[] physSubIds = System.Array.Empty<string>();
                    try
                    {
                        using var physSet = chars.Call<AndroidJavaObject>("getPhysicalCameraIds");
                        if (physSet != null)
                        {
                            int count = physSet.Call<int>("size");
                            if (count > 0)
                                physSubIds = physSet.Call<string[]>("toArray", new object[] { new string[0] }) ?? System.Array.Empty<string>();
                        }
                    }
                    catch { /* API < 28 */ }

                    Vector2Int[] streamSizes = System.Array.Empty<Vector2Int>();
                    try
                    {
                        if (surfaceTexJavaClass != null)
                        {
                            using var map = chars.Call<AndroidJavaObject>("get", streamMapKey);
                            if (map != null)
                            {
                                var sizes = map.Call<AndroidJavaObject[]>("getOutputSizes", surfaceTexJavaClass);
                                if (sizes != null && sizes.Length > 0)
                                {
                                    streamSizes = new Vector2Int[sizes.Length];
                                    for (int s = 0; s < sizes.Length; s++)
                                    {
                                        using var szObj = sizes[s];
                                        streamSizes[s] = szObj != null
                                            ? new Vector2Int(szObj.Call<int>("getWidth"), szObj.Call<int>("getHeight"))
                                            : Vector2Int.zero;
                                    }
                                }
                            }
                        }
                    }
                    catch { /* optional stream map */ }

                    var desc = new Camera2PhysicalDescriptor(
                        id, isBack, hasCompat && !hasMono, hasDepth && !hasCompat,
                        hasLogical, sensorMm, pixelArr, primaryFocal, physSubIds, streamSizes);
                    list.Add(desc);
                    Debug.Log($"[MR01 Camera2] id={id} back={isBack} rgb={desc.HasBackwardCompatibleRgb} logical={hasLogical} " +
                              $"subIds=[{string.Join(",", physSubIds)}] sensor={sensorMm.x:F2}x{sensorMm.y:F2}mm ({desc.SensorAreaMm2:F1}mm2) " +
                              $"array={pixelArr.x}x{pixelArr.y} ({desc.Megapixels:F1}MP) f={primaryFocal:F2}mm (eq35={desc.Equivalent35mmFocalMm:F1}mm)");
                }
                descriptors = list.ToArray();
                return descriptors.Length > 0;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[MR01 Camera2] Failed to query Camera2 characteristics: " + e.Message);
                return false;
            }
        }
#endif

        public static bool TryFindBestPhysicalMain1xDescriptor(
            System.Collections.Generic.IReadOnlyList<Camera2PhysicalDescriptor> camera2Descriptors,
            out Camera2PhysicalDescriptor bestDescriptor)
        {
            bestDescriptor = default;
            if (camera2Descriptors == null || camera2Descriptors.Count == 0) return false;
            float bestScore = float.NegativeInfinity;
            bool found = false;
            for (int i = 0; i < camera2Descriptors.Count; i++)
            {
                var d = camera2Descriptors[i];
                if (!d.LensFacingBack || !d.HasBackwardCompatibleRgb || d.IsDepthOnly) continue;
                if (!d.IsStandard1xFocalRange || d.SensorAreaMm2 < 20f || d.Megapixels < 10.0) continue;
                if (d.IsLogicalMultiCamera || (d.PhysicalSubCameraIds != null && d.PhysicalSubCameraIds.Length > 1)) continue;
                bool is50MpClass = (d.Megapixels >= 45.0 && d.Megapixels <= 56.0) || (d.Megapixels >= 11.8 && d.Megapixels <= 13.5);
                float score = d.SensorAreaMm2 * 10f + (is50MpClass ? 25f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestDescriptor = d;
                    found = true;
                }
            }
            return found;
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

        int m_LastScreenW;
        int m_LastScreenH;
        ScreenOrientation m_LastOrientation;
        public int GeometryRevision { get; private set; }
        public string SelectedCameraName { get; private set; } = "";
        public MainCameraSelectionResult LastCameraSelection { get; private set; }
        public RgbCoverageReport LastCoverageReport { get; private set; }
        public string Status { get; private set; } = "6DoF · Chờ camera AR";
        public bool WantsCamera => wantsCamera;
        public int CameraSessionGeneration { get; private set; }
        public string ActivePhysicalCameraId => ArMainVerified && !string.IsNullOrEmpty(LastCameraSelection.CameraId)
            ? LastCameraSelection.CameraId
            : "";
        // Bound to this AR session only. The enum's default value is Verified,
        // so LastCameraSelection alone cannot authorize startup or resume.
        internal bool ArMainVerified { get; private set; }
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
            ArMainVerified = false;
            if (mode == HeadPoseFusion.Mode.SixDof) BeforeAr();
        }
        public void SetEnabled(bool enabled)
        {
            ArMainVerified = false;
            CameraSessionGeneration++;
            wantsCamera = enabled;
            PlayerPrefs.SetInt("mr01-camera", enabled ? 1 : 0);
            PlayerPrefs.Save();
            if (opening != null) StopCoroutine(opening);
            opening = null;
            StopPreview();
            if (!enabled)
            {
                // V25.3: Turning off the real camera stops ARCore camera capture & H09 immediately,
                // while keeping product tracking mode in 6DoF (never switching to 3DoF).
                core.Apply(new CoreState(true, false, false));
                Status = "6DoF · Camera AR tắt";
                return;
            }
            if (core != null && core.Passthrough != null)
                core.Passthrough.SetBackgroundDisplayVisible(true);
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                if (permissionPending) return;
                permissionPending = true;
                Status = "6DoF · Chờ quyền camera";
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ => { permissionPending = false; if (wantsCamera) Begin(); };
                callbacks.PermissionDenied += _ => { permissionPending = false; Status = "6DoF · Kiểm tra quyền camera"; };
                Permission.RequestUserPermission(Permission.Camera, callbacks);
                return;
            }
#endif
            Begin();
        }

        void Begin(bool existingAr = false)
        {
            if (opening != null) StopCoroutine(opening);
            opening = StartCoroutine(StartCamera(existingAr));
        }

        IEnumerator StartCamera(bool existingAr)
        {
            // Start the same camera and pose source used by the on-device launch test.
            // Availability checking before activating the source selected the RGB branch on HONOR.
            yield return null;
            if (existingAr ? !core.Passthrough.IsOn : !wantsCamera) { opening = null; yield break; }
            Status = "Đang mở camera";
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                Status = "3DoF · Chưa cấp quyền camera";
                opening = null;
                yield break;
            }
            if (!TryQueryAndroidCamera2Metadata(out var arCamera2Meta))
            {
                LastCameraSelection = new MainCameraSelectionResult(
                    MainCameraVerificationStatus.MainCameraUnverifiedNoCamera2, -1, "", "MAIN_CAMERA_UNVERIFIED_CAMERA2_QUERY_FAILED");
                Status = "3DoF · MAIN_CAMERA_UNVERIFIED (không đọc được Camera2 metadata)";
                opening = null;
                yield break;
            }
            Camera2PhysicalDescriptor targetMain1x = default;
            bool hasTargetMain1x = TryFindBestPhysicalMain1xDescriptor(arCamera2Meta, out targetMain1x);
            if (!hasTargetMain1x)
            {
                LastCameraSelection = new MainCameraSelectionResult(
                    MainCameraVerificationStatus.MainCameraUnavailable, -1, "", "MAIN_CAMERA_UNAVAILABLE_NO_1X_PHYSICAL_SENSOR");
                Status = "3DoF · MAIN_CAMERA_UNAVAILABLE (không tìm thấy cảm biến chính 1× vật lý)";
                opening = null;
                yield break;
            }

            Debug.Log($"[MR01 Camera] Opening ARCore and verifying against physical 1x main camera id={targetMain1x.CameraId} (eq35={targetMain1x.Equivalent35mmFocalMm:F1}mm)");
            if (!core.Passthrough.IsOn || !core.State.Hands || !core.State.SixDof)
                core.Apply(new CoreState(true, true, true));
            float deadline = Time.unscaledTime + 6f;
            while ((existingAr || wantsCamera) && core.Passthrough.IsOn && !core.Passthrough.HasCameraImage && Time.unscaledTime < deadline)
                yield return null;
            if (core.Passthrough.IsOn && core.Passthrough.HasCameraImage)
            {
                var arCamMgr = core.Passthrough.SharedCamera ? core.Passthrough.SharedCamera.GetComponent<UnityEngine.XR.ARFoundation.ARCameraManager>() : null;
                // Texture delivery may precede the first CPU intrinsics on resume.
                while ((existingAr || wantsCamera) && core.Passthrough.IsOn && arCamMgr &&
                    !arCamMgr.TryGetIntrinsics(out _) && Time.unscaledTime < deadline)
                    yield return null;
                if ((!existingAr && !wantsCamera) || !core.Passthrough.IsOn) { opening = null; yield break; }
                if (arCamMgr == null || !arCamMgr.TryGetIntrinsics(out var arIntr))
                {
                    // Missing calibration is not a lens mismatch. Keep the same AR
                    // session alive and retry without authorizing uncalibrated rays.
                    ArMainVerified = false;
                    Status = "AR · Chưa có nội tại camera 1×";
                    nextVerification = Time.unscaledTime + 1f;
                    opening = null;
                    yield break;
                }
                if (!VerifyArCoreIntrinsicsMatchMain1x(arIntr.focalLength, arIntr.resolution, targetMain1x, out float arEq35, out string arReject))
                {
                    ArMainVerified = false;
                    Debug.LogWarning("[MR01 Camera] ARCore intrinsics mismatch, shutting down ARCore passthrough.");
                    core.Apply(new CoreState(false, false, false));
                    core.Rig?.ClearPassthroughFrustum();
                    LastCameraSelection = new MainCameraSelectionResult(
                        MainCameraVerificationStatus.MainCameraUnavailable, -1, targetMain1x.CameraId, "MAIN_CAMERA_UNVERIFIED_ARCORE_INTRINSICS");
                    Status = "3DoF · MAIN_CAMERA_UNVERIFIED (ARCore không khớp camera chính 1×)";
                    opening = null;
                    yield break;
                }
                LastCameraSelection = new MainCameraSelectionResult(
                    MainCameraVerificationStatus.VerifiedPhysicalMain1x, 0, targetMain1x.CameraId,
                    "MAIN_1X_ARCORE_INTRINSICS_VERIFIED", arEq35, targetMain1x.SensorAreaMm2, targetMain1x.Megapixels);
                ArMainVerified = true;
                Status = core.Fusion.IsArTracking ? "6DoF · ARCore (1× Main)" : "ARCore · Đang tìm vị trí (1× Main)";
                Debug.Log($"[MR01 Camera] Verified ARCore 1x main camera (eq35={arEq35:F1}mm, expected={targetMain1x.Equivalent35mmFocalMm:F1}mm)");
                opening = null;
                yield break;
            }
            if (existingAr)
            {
                opening = null;
                Status = "AR · Chưa có khung hình";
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
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                core.Apply(new CoreState(true, false, false));
                Status = "6DoF · Đã thu hồi quyền camera";
                yield break;
            }
#endif
            // V25.3: 3DoF WebCamTexture fallback is completely removed from the product.
            // Keep the single shared 6DoF ARCore session alive while waiting for physical 1x camera frames.
            if (core != null && core.Fusion != null && core.Fusion.CurrentMode == HeadPoseFusion.Mode.SixDof)
            {
                if (!core.Passthrough.IsOn || !core.State.Hands)
                    core.Apply(new CoreState(true, wantsCamera, wantsCamera));
                Status = "6DoF · Đang chờ phiên camera ARCore 1×";
                nextVerification = Time.unscaledTime + 1.5f;
                yield break;
            }
            // Preview only. Neither H09 nor legacy pinch may open an input route.
            core.Apply(new CoreState(false, false, false));
            core.Rig?.ClearPassthroughFrustum();
            // Give ARFoundation a frame to close the camera before opening RGB.
            yield return new WaitForSecondsRealtime(.6f);
            if (!wantsCamera || core.Passthrough.IsOn || core.Fusion.CurrentMode != HeadPoseFusion.Mode.ThreeDof)
                yield break;
            var devices = WebCamTexture.devices;
            var candidates = ToCandidates(devices);
            Camera2PhysicalDescriptor[] camera2Meta = null;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!TryQueryAndroidCamera2Metadata(out camera2Meta))
            {
                LastCameraSelection = new MainCameraSelectionResult(
                    MainCameraVerificationStatus.MainCameraUnverifiedNoCamera2, -1, "", "MAIN_CAMERA_UNVERIFIED_CAMERA2_QUERY_FAILED");
                Status = "3DoF · MAIN_CAMERA_UNVERIFIED (không đọc được Camera2 metadata)";
                Debug.LogWarning("[MR01 Camera] MAIN_CAMERA_UNVERIFIED: Camera2 metadata query failed on Android; refusing unverified lens fallback.");
                yield break;
            }
#endif
            var selection = EvaluateMain1xRearCamera(candidates, camera2Meta);
            LastCameraSelection = selection;
            if (selection.SelectedWebCamIndex < 0 ||
                selection.VerificationStatus == MainCameraVerificationStatus.MainCameraUnavailable ||
                selection.VerificationStatus == MainCameraVerificationStatus.MainCameraUnverifiedLogicalAutoSwitch)
            {
                Status = selection.VerificationStatus == MainCameraVerificationStatus.MainCameraUnverifiedLogicalAutoSwitch
                    ? $"3DoF · MAIN_CAMERA_UNVERIFIED ({selection.DiagnosticCode})"
                    : $"3DoF · MAIN_CAMERA_UNAVAILABLE ({selection.DiagnosticCode})";
                Debug.LogWarning($"[MR01 Camera] Refusing to open secondary/unverified lens: {selection.DiagnosticCode} (id='{selection.CameraId}')");
                yield break;
            }

            // P0.1 STRICT LOCK: Open ONLY the verified 1x main rear camera (or single non-excluded desktop webcam in Editor).
            // Do NOT fall back to UltraWide, Telephoto, Macro, or any other lens on error!
            var camera = devices[selection.SelectedWebCamIndex];
            SelectedCameraName = camera.name;
            var streamRes = SelectOptimalPreviewStreamResolution(candidates[selection.SelectedWebCamIndex].AvailableResolutions);
            rgb = new WebCamTexture(camera.name, streamRes.x, streamRes.y, 30);
            try
            {
                rgb.Play();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[MR01 Camera] Main 1x camera '{camera.name}' Play() failed: {ex.Message}; NO fallback to secondary lenses.");
                StopPreview();
                Status = "3DoF · MAIN_CAMERA_UNAVAILABLE (lỗi mở camera chính 1×, không chuyển ống kính phụ)";
                yield break;
            }

            float limit = Time.unscaledTime + 4.5f;
            while ((!rgb.didUpdateThisFrame || rgb.width < 64 || rgb.height < 64) && Time.unscaledTime < limit)
                yield return null;
            if (!rgb.didUpdateThisFrame || rgb.width < 64 || rgb.height < 64)
            {
                Debug.LogWarning($"[MR01 Camera] Main 1x camera '{camera.name}' delivered no frame; NO fallback to secondary lenses.");
                StopPreview();
                Status = "3DoF · MAIN_CAMERA_UNAVAILABLE (không nhận được khung hình camera chính 1×)";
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
            Status = selection.VerificationStatus == MainCameraVerificationStatus.VerifiedPhysicalMain1x
                ? "3DoF · Camera chính 1× RGB (không ARCore)"
                : "3DoF · Camera RGB (MAIN_CAMERA_UNVERIFIED · Editor)";
            var rep = LastCoverageReport;
            Debug.Log($"[MR01 Camera] {selection.DiagnosticCode} '{SelectedCameraName}' (id={selection.CameraId}, eq35={selection.Equivalent35mmFocalMm:F1}mm, " +
                      $"{selection.SensorMegapixels:F1}MP) stream {rgb.width}x{rgb.height} (requested {streamRes.x}x{streamRes.y}@30, " +
                      $"upright {rep.UprightWidth}x{rep.UprightHeight}, rot {rep.RotationDeg}, mirror {rep.Mirrored}); " +
                      $"quad {plane.transform.localScale}; cover crop H={rep.HorizontalCropPercent:F1}% V={rep.VerticalCropPercent:F1}%");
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
            if (initial || m_LastScreenW != Screen.width || m_LastScreenH != Screen.height || m_LastOrientation != Screen.orientation)
            {
                m_LastScreenW = Screen.width;
                m_LastScreenH = Screen.height;
                m_LastOrientation = Screen.orientation;
                GeometryRevision++;
            }
            return true;
        }

        void LateUpdate()
        {
            // A viewer change or screen rotation rebuilds the eyes. Immediately refit without stretching,
            // while ignoring transient <64px resize frames.
            if (previewVisible && rgb && plane && rgb.width >= 64 && rgb.height >= 64)
            {
                bool screenChanged = m_LastScreenW != Screen.width || m_LastScreenH != Screen.height || m_LastOrientation != Screen.orientation;
                FitPreview(screenChanged);
            }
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

        float nextVerification;
        bool inBackground;
        void Update()
        {
            if (!core || inBackground || opening != null) return;
            if (!core.Passthrough.IsOn)
            {
                ArMainVerified = false;
                return;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            // Core's passthrough button can turn on AR without calling SetEnabled.
            // Adopt the existing session only. Never reopen it after an external stop.
            if (!ArMainVerified || !core.State.Hands)
            {
                if (!permissionPending && Time.unscaledTime >= nextVerification)
                {
                    nextVerification = Time.unscaledTime + 3f;
                    Begin(existingAr: true);
                }
                return;
            }
#endif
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

        public void OnResumeFromBackground()
        {
            inBackground = false;
            if (!core) return;
            if (!core.CameraPermissionGranted)
            {
                if (wantsCamera || core.Passthrough.IsOn)
                    SetEnabled(false);
                Status = "6DoF · Đã thu hồi quyền camera";
                return;
            }
            if (wantsCamera && !permissionPending)
                Begin();
        }

        void OnApplicationPause(bool paused)
        {
            inBackground = paused;
            if (paused)
            {
                ArMainVerified = false;
                if (opening != null) StopCoroutine(opening);
                opening = null;
                StopPreview();
            }
            else
            {
                OnResumeFromBackground();
            }
        }

        void OnDestroy()
        {
            if (core && core.Fusion) core.Fusion.ModeChanging -= OnModeChanging;
            StopPreview();
        }
    }
}
