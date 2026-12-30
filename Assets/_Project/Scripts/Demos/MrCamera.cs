using System.Collections;
using CardboardXR.Stereo;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace CardboardXR.Demos
{
    // One shared AR stream for pose, passthrough and H09.
    public sealed class MrCamera : MonoBehaviour
    {
        CoreServices core;
        Coroutine opening;
        bool wantsCamera;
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
        [System.Serializable] sealed class Inventory
        {
            public CameraRow[] rows;
            public int inaccessible;
        }
        [System.Serializable] sealed class CameraRow
        {
            public string id;
            public string[] children;
            public bool back, rgb, depth, logical;
            public int width, height;
            public float widthMm, heightMm, focal;
        }

        static bool TryQueryAndroidCamera2Metadata(out Camera2PhysicalDescriptor[] descriptors, out int inaccessible)
        {
            descriptors = null;
            inaccessible = 0;
            try
            {
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var query = new AndroidJavaClass("vn.langkinhstem.camera.StemCameraCatalog");
                var catalog = JsonUtility.FromJson<Inventory>(query.CallStatic<string>("query", activity));
                if (catalog?.rows == null || catalog.rows.Length == 0) return false;
                inaccessible = catalog.inaccessible;
                descriptors = new Camera2PhysicalDescriptor[catalog.rows.Length];
                for (int i = 0; i < descriptors.Length; ++i)
                {
                    var row = catalog.rows[i];
                    descriptors[i] = new Camera2PhysicalDescriptor(row.id, row.back, row.rgb, row.depth, row.logical,
                        new Vector2(row.widthMm, row.heightMm), new Vector2Int(row.width, row.height), row.focal, row.children);
                }
                return true;
            }
            catch (System.Exception) { return false; }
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
        int verifiedGeneration;
        bool verified;
        internal bool ArMainVerified
        {
            get => verified && core && core.Fusion && core.Fusion.ArPose &&
                core.Fusion.ArPose.isActiveAndEnabled && verifiedGeneration == core.Fusion.ArPose.SessionGeneration &&
                core.Passthrough && core.Passthrough.HasRecentCameraImage && core.Fusion.ArPose.HasRecentCameraFrame;
            private set
            {
                if (verified && !value)
                {
                    CameraSessionGeneration++;
                    core.Fusion.InvalidateTracking();
                }
                verified = value;
                if (core && core.Passthrough) core.Passthrough.SetSourceVerified(value);
                if (value) verifiedGeneration = core.Fusion.ArPose.SessionGeneration;
            }
        }
        // Keep legacy consumers source-compatible. Never open a second camera.
        public WebCamTexture RgbTexture => null;
        public Vector3 PreviewSize => Vector3.zero;
        public bool HasRecentRgbFrame => false;

        public void Bind(CoreServices services)
        {
            core = services;
            core.Fusion.ModeChanging += OnModeChanging;
            if (core.Fusion.ArPose) core.Fusion.ArPose.VerifySource = VerifyFrame;
        }
        void OnModeChanging(HeadPoseFusion.Mode mode)
        {
            ArMainVerified = false;
            if (mode == HeadPoseFusion.Mode.SixDof) BeforeAr();
        }
        void StopCapture()
        {
            ArMainVerified = false;
            ConfiguredId = "";
            haveCandidate = false;
            core.Apply(new CoreState(true, false, core.HandsRequested));
            if (core.Fusion.ArPose) core.Fusion.ArPose.enabled = false;
        }

        public void SetEnabled(bool enabled)
        {
            ArMainVerified = false;
            CameraSessionGeneration++;
            wantsCamera = enabled;
            restoreHidden = false;
            PlayerPrefs.SetInt("mr01-camera", enabled ? 1 : 0);
            PlayerPrefs.Save();
            if (opening != null) StopCoroutine(opening);
            opening = null;
            if (!enabled)
            {
                StopCapture();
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
                callbacks.PermissionGranted += _ => { permissionPending = false; if (wantsCamera && !inBackground) Begin(); };
                callbacks.PermissionDenied += _ => { permissionPending = false; if (wantsCamera) { StopCapture(); Status = "6DoF · Kiểm tra quyền camera"; } };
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
            ArMainVerified = false;
            yield return null;
            if (existingAr ? !core.Passthrough.IsOn : !wantsCamera) { opening = null; yield break; }
            Status = "Đang mở camera";
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                StopCapture();
                Status = "6DoF · Chưa cấp quyền camera";
                opening = null;
                yield break;
            }
            var source = core.Fusion.ArPose;
            if (!source || inBackground || !wantsCamera) { opening = null; yield break; }
            if (!source.enabled) source.enabled = true;
            if (!core.Passthrough.IsOn || !core.State.SixDof)
                core.Apply(new CoreState(true, true, core.HandsRequested));
            if (restoreHidden) core.Passthrough.SetBackgroundDisplayVisible(false);
            restoreHidden = false;
            RefreshInventory();
            if (!source.HasRecentCameraFrame && haveCandidate) Reject("ARCORE_WAITING_FRAME");
#else
            Status = "6DoF · Cần kiểm thử trên Android";
#endif
            opening = null;
        }

        public void BeforeAr() { }

        Camera2PhysicalDescriptor[] inventory;
        Camera2PhysicalDescriptor candidate;
        bool haveCandidate;
        float nextVerification;
        bool inBackground;
        string lastReject;
        public string CandidateId => haveCandidate ? candidate.CameraId : "";
        public string ConfiguredId { get; private set; } = "";

#if UNITY_ANDROID && !UNITY_EDITOR
        void RefreshInventory()
        {
            nextVerification = Time.unscaledTime + 1f;
            haveCandidate = false;
            if (!TryQueryAndroidCamera2Metadata(out inventory, out int blocked))
            {
                Reject("CAMERA2_QUERY_FAILED");
                return;
            }
            haveCandidate = TryFindBestPhysicalMain1xDescriptor(inventory, out candidate);
            if (!haveCandidate) Reject(blocked > 0 ? "PHYSICAL_METADATA_BLOCKED" : "NO_MAIN_CANDIDATE");
        }
#endif
        bool Reject(string reason)
        {
            ArMainVerified = false;
            if (lastReject != reason || !Status.StartsWith("MAIN_CAMERA_UNVERIFIED"))
            {
                lastReject = reason;
                Status = "MAIN_CAMERA_UNVERIFIED · " + reason;
                LastCameraSelection = new MainCameraSelectionResult(
                    MainCameraVerificationStatus.MainCameraUnavailable, -1, "", Status);
                Debug.LogWarning("[MR01 Camera] " + Status);
            }
            return false;
        }

        public static string CheckIdentity(Camera2PhysicalDescriptor[] catalog, string candidateId,
            string configId, string activeId)
        {
            if (catalog == null || string.IsNullOrEmpty(configId) || string.IsNullOrEmpty(candidateId))
                return "CONFIG_PENDING";
            foreach (var row in catalog)
            {
                if (row.CameraId != configId) continue;
                if (!row.LensFacingBack || row.IsDepthOnly || !row.HasBackwardCompatibleRgb)
                    return "CONFIG_NOT_REAR_RGB";
                if (row.IsLogicalMultiCamera || row.PhysicalSubCameraIds.Length > 0)
                {
                    if (System.Array.IndexOf(row.PhysicalSubCameraIds, candidateId) < 0)
                        return "CONFIG_CHILD_UNKNOWN";
                    if (string.IsNullOrEmpty(activeId)) return "ACTIVE_PHYSICAL_ID_UNAVAILABLE";
                }
                else if (configId != candidateId) return "CONFIG_NOT_MAIN";
                if (!string.IsNullOrEmpty(activeId) && activeId != candidateId) return "ACTIVE_NOT_MAIN";
                return null;
            }
            return "CONFIG_NOT_IN_CATALOG";
        }

        bool VerifyFrame(FrameEvidence frame)
        {
            if (verified && verifiedGeneration != core.Fusion.ArPose.SessionGeneration) ArMainVerified = false;
            ConfiguredId = frame.ConfigId ?? "";
            if (!wantsCamera || inBackground || !core.CameraPermissionGranted || !core.Passthrough.IsOn)
                return Reject("CAPTURE_STOPPED");
            if (!haveCandidate) return false;
            string failure = frame.Failure ?? CheckIdentity(inventory, CandidateId, ConfiguredId, frame.ActiveId);
            if (failure != null) return Reject(failure);
            var intr = frame.Intrinsics;
            if (frame.ExposureNs <= 0 || frame.FrameNs <= 0 || !(intr.principalPoint.x >= 0 &&
                intr.principalPoint.y >= 0 && intr.principalPoint.x < intr.resolution.x &&
                intr.principalPoint.y < intr.resolution.y)) return Reject("INVALID_FRAME");
            if (!VerifyArCoreIntrinsicsMatchMain1x(intr.focalLength, intr.resolution, candidate,
                out float eq, out string why)) return Reject(why);
            lastReject = null;
            LastCameraSelection = new MainCameraSelectionResult(MainCameraVerificationStatus.VerifiedPhysicalMain1x,
                -1, CandidateId, "ARCORE_MAIN_FRAME_VERIFIED", eq, candidate.SensorAreaMm2, candidate.Megapixels);
            ArMainVerified = true;
            return true;
        }

        void Update()
        {
            if (!core || inBackground) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!permissionPending && !core.CameraPermissionGranted &&
                (core.Passthrough.IsOn || (core.Fusion.ArPose && core.Fusion.ArPose.enabled)))
            {
                SetEnabled(false);
                Reject("CAMERA_PERMISSION_REVOKED");
                return;
            }
#endif
            if (opening != null) return;
            if (!core.Passthrough.IsOn)
            {
                ArMainVerified = false;
                return;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (verified && !ArMainVerified) Reject("FRAME_EXPIRED");
            if (!ArMainVerified && !permissionPending && Time.unscaledTime >= nextVerification)
            {
                if (!haveCandidate || lastReject == "CONFIG_CHILD_UNKNOWN" || lastReject == "CONFIG_NOT_IN_CATALOG")
                    RefreshInventory();
                else nextVerification = Time.unscaledTime + 1f;
                if (haveCandidate && !core.Fusion.ArPose.HasRecentCameraFrame) Reject("ARCORE_NO_FRAME");
            }
            if (!ArMainVerified) return;
#endif
            Status = core.Fusion.TrackingModeLabel;
        }

        public bool MainFrameReady => ArMainVerified;

        public void RetryCapture()
        {
            if (!core || inBackground || permissionPending || opening != null) return;
            if (!wantsCamera || !core.CameraPermissionGranted || !core.Passthrough.IsOn)
            {
                SetEnabled(true);
                return;
            }
            if (ArMainVerified) return;
            bool visible = core.Passthrough.BackgroundDisplayVisible;
            StopCapture();
            CameraSessionGeneration++;
            restoreHidden = !visible;
            Begin();
        }

        bool restoreHidden;
        public void RecoverRotation()
        {
            if (!wantsCamera || !isActiveAndEnabled || inBackground || permissionPending) return;
            GeometryRevision++;
            CameraSessionGeneration++;
            Begin();
        }

        public void OnResumeFromBackground()
        {
            inBackground = false;
            if (!core) return;
            if (permissionPending) return;
            if (!core.CameraPermissionGranted)
            {
                if (wantsCamera || core.Passthrough.IsOn)
                    SetEnabled(false);
                Status = "6DoF · Đã thu hồi quyền camera";
                return;
            }
            if (wantsCamera && !permissionPending && opening == null)
                Begin();
        }

        void OnApplicationPause(bool paused)
        {
            inBackground = paused;
            if (paused)
            {
                CameraSessionGeneration++;
                ArMainVerified = false;
                if (opening != null) StopCoroutine(opening);
                opening = null;
                if (core)
                {
                    if (core.Passthrough.IsOn) restoreHidden = !core.Passthrough.BackgroundDisplayVisible;
                    StopCapture();
                }
            }
            else
            {
                OnResumeFromBackground();
            }
        }

        void OnDestroy()
        {
            if (core && core.Fusion)
            {
                core.Fusion.ModeChanging -= OnModeChanging;
                if (core.Fusion.ArPose) core.Fusion.ArPose.VerifySource = null;
            }
        }
    }
}
