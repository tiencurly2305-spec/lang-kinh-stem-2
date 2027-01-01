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
            MatchedCaptureResult = 5,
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
            public readonly bool SingleFocal;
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
                Vector2Int[] streamOutputSizes = null,bool singleFocal=false)
            {
                CameraId = cameraId ?? string.Empty;
                LensFacingBack = lensFacingBack;
                HasBackwardCompatibleRgb = hasBackwardCompatibleRgb;
                IsDepthOnly = isDepthOnly;
                IsLogicalMultiCamera = isLogicalMultiCamera;
                SensorPhysicalSizeMm = sensorPhysicalSizeMm;
                PixelArraySize = pixelArraySize;
                PrimaryFocalLengthMm = primaryFocalLengthMm;
                SingleFocal=singleFocal;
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
            public bool back, rgb, depth, logical, singleFocal;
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
                        new Vector2(row.widthMm, row.heightMm), new Vector2Int(row.width, row.height), row.focal, row.children,null,row.singleFocal);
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
        public string ActivePhysicalCameraId => ArMainVerified && !inferred && !string.IsNullOrEmpty(LastCameraSelection.CameraId)
            ? LastCameraSelection.CameraId
            : "";
        // Bound to this AR session only. The enum's default value is Verified,
        // so LastCameraSelection alone cannot authorize startup or resume.
        int verifiedGeneration;
        bool verified;
        float lastVerifiedAt=-100f;
        internal bool ArMainVerified
        {
            get => verified && core && core.Fusion && core.Fusion.ArPose &&
                core.Fusion.ArPose.isActiveAndEnabled && verifiedGeneration == core.Fusion.ArPose.SessionGeneration &&
                core.Passthrough && core.Passthrough.IsOn && core.Fusion.ArPose.SourceVerified && core.Fusion.ArPose.HasRecentCameraFrame;
            private set
            {
                if (verified && !value)
                {
                    CameraSessionGeneration++;
                    core.Fusion.InvalidateTracking();
                }
                verified = value;
                if (core && core.Passthrough) core.Passthrough.SetSourceVerified(value,previewOnly && wantsCamera && !inBackground);
                if (value)
                {
                    verifiedGeneration = core.Fusion.ArPose.SessionGeneration;
                    lastVerifiedAt=Time.unscaledTime;
                }
            }
        }
        // Keep legacy consumers source-compatible. Never open a second camera.
        public WebCamTexture RgbTexture => null;
        public bool RgbActive { get; private set; }
        public Texture2D SharedRgb {get; private set;}
        public long RgbStampMs {get; private set;}
        public Pose RgbPose {get; private set;}
        public Vector3 PreviewSize {get; private set;}
        public bool HasRecentRgbFrame => RgbActive && SharedRgb && RgbStampMs>0 &&
            CardboardXR.Hands.H09Capture.NowMs()-RgbStampMs is >=0 and <180;
        double deadline;
        string fallbackReason="", rgbState="", diagnostics="";
        float nextLog;
        bool inferred;
        bool previewOnly;
        // Identity of the acquired camera session, not the per-frame proof method.
        // Direct physical ID and same-frame focal inference may alternate for the same lens.
        public string CaptureKey => RgbActive ? "rgb:"+ConfiguredId :
            verified && core && core.Fusion && core.Fusion.ArPose &&
            verifiedGeneration==core.Fusion.ArPose.SessionGeneration && !string.IsNullOrEmpty(CandidateId)
                ? "main:"+CandidateId : "";
        public static bool ShouldFallback(bool requested,bool suspended,bool rgb,bool healthy,double now,double until)
            => requested && !suspended && !rgb && !healthy && until>0 && now>=until;
        // A unique result focal is evidence only if all siblings are known. Never infer
        // from request zoom, intrinsics alone, or an explicitly different active ID.
        public static bool MatchesResult(Camera2PhysicalDescriptor[] rows,string parent,string main,float focal)
        {
            if(rows==null || !(focal>0) || !float.IsFinite(focal))return false;
            foreach(var row in rows)
            {
                if(row.CameraId!=parent || row.PhysicalSubCameraIds==null)continue;
                bool matched=false;
                foreach(string id in row.PhysicalSubCameraIds)
                {
                    bool found=false;
                    foreach(var child in rows)
                    {
                        if(child.CameraId!=id)continue;
                        float f=child.PrimaryFocalLengthMm;
                        if(!child.SingleFocal || !(f>0) || !float.IsFinite(f))return false;
                        found=true;
                        if(System.Math.Abs(f-focal)<=f*.01f)
                        {
                            if(id!=main || matched)return false;
                            matched=true;
                        }
                        else if(System.Math.Abs(f-focal)<f*.05f)return false;
                    }
                    if(!found)return false;
                }
                return matched;
            }
            return false;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaClass preview;
        AndroidJavaClass Bridge => preview ??= new AndroidJavaClass("vn.langkinhstem.camera.StemCameraCatalog$Preview");
        bool NativeIdle()
        {
            try{return preview==null || preview.CallStatic<bool>("idle");}
            catch(System.Exception){return false;}
        }
        void StopRgb()
        {
            if (!RgbActive)return;
            CameraSessionGeneration++;
            RgbActive=false;RgbStampMs=0;rgbSamples=0;
            try{preview?.CallStatic("stop");}catch(System.Exception){rgbState="CLOSE_ERROR";}
            if (SharedRgb)Destroy(SharedRgb);
            SharedRgb=null;
            if(core && core.Passthrough)core.Passthrough.Choose(false);
        }
        string ParentId(out string physical)
        {
            physical="";
            if(inventory==null)return "";
            foreach(var row in inventory)
                if(haveCandidate && row.LensFacingBack && row.HasBackwardCompatibleRgb && !row.IsDepthOnly &&
                    System.Array.IndexOf(row.PhysicalSubCameraIds,CandidateId)>=0)
                {physical=CandidateId;return row.CameraId;}
            if(haveCandidate)return CandidateId;
            foreach(var row in inventory)
                if(row.LensFacingBack && row.IsLogicalMultiCamera && !row.IsDepthOnly &&
                    row.HasBackwardCompatibleRgb && row.IsStandard1xFocalRange)return row.CameraId;
            return "";
        }
        string FailureSummary(ArPoseSource ar)
        {
            if(!ar)return "AR_SOURCE_MISSING";
            if(ar.Unsupported)return "AR_UNSUPPORTED";
            var pt=core.Passthrough;
            var f=ar.LatestFrame;
            return $"AR={UnityEngine.XR.ARFoundation.ARSession.state} acq={ar.AcquisitionReason} "+
                $"id={lastReject ?? (ArMainVerified?"ok":"waiting")} render={pt.RenderReason} "+
                $"raw={f.Tracking} provider={ar.CurrentTrackingState}/{ar.CurrentNotTrackingReason} fusion={core.Fusion.IsArTracking}";
        }

        IEnumerator StartRgb()
        {
            var ar=core.Fusion.ArPose;
            previewOnly=false;
            bool visible=!restoreHidden && core.Passthrough.BackgroundDisplayVisible;
            restoreHidden=false;
            fallbackReason=FailureSummary(ar);
            Debug.LogWarning("[STEM R3] Switching to rotation only: "+fallbackReason);
            ArMainVerified=false;
            CameraSessionGeneration++;
            core.Passthrough.Choose(false);
            if(ar)ar.enabled=false;
            core.Fusion.SetMode(HeadPoseFusion.Mode.ThreeDof);
            deadline=0;
            yield return null;
            double end=Time.realtimeSinceStartupAsDouble+3;
            while((ar && (ar.SessionRunning || ar.CameraRunning) || !NativeIdle()) && Time.realtimeSinceStartupAsDouble<end)
                yield return null;
            yield return new WaitForSecondsRealtime(.35f);
            opening=null;
            if(!wantsCamera || inBackground || !core.CameraPermissionGranted)yield break;
            if(ar && (ar.SessionRunning || ar.CameraRunning) || !NativeIdle())
            {Status="AR_RELEASE_TIMEOUT";yield break;}
            ConfiguredId=ParentId(out string child);
            if(string.IsNullOrEmpty(ConfiguredId)){Status="NO_REAR_MAIN_RGB";yield break;}
            try
            {
                using var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity=player.GetStatic<AndroidJavaObject>("currentActivity");
                RgbActive=Bridge.CallStatic<bool>("start",activity,ConfiguredId,child);
                if(RgbActive)
                {
                    core.Passthrough.BeginRgb();
                    core.Passthrough.SetBackgroundDisplayVisible(visible);
                    rgbState="opening";
                    deadline=Time.realtimeSinceStartupAsDouble+5;
                }
                else Status="CAMERA_BUSY";
            }
            catch(System.Exception ex){StopRgb();Status="RGB_START_"+ex.GetType().Name;}
        }
        bool ValidBuffer()
        {
            var a=Bridge.CallStatic<long[]>("details");
            rgbInfo=a;
            return a!=null && a.Length==7 && a[0]>0 && a[5]>=a[0] && a[5]-a[0]<180000000L;
        }
        long[] rgbInfo;
        // Rotation-only camera. Interpolate the display-head history, never a metric AR pose.
        readonly long[] rgbTimes=new long[32];
        readonly Quaternion[] rgbRotations=new Quaternion[32];
        int rgbSamples;
        string rgbTiming;
        void PumpRgb()
        {
            long now=CardboardXR.Hands.H09Capture.NowMs();
            if(rgbSamples>0 && now<=rgbTimes[(rgbSamples-1)%32])rgbSamples=0;
            rgbTimes[rgbSamples%32]=now;
            rgbRotations[rgbSamples%32]=core.Head.rotation;
            rgbSamples++;
            try
            {
                using var buffer=Bridge.CallStatic<AndroidJavaObject>("poll");
                if(buffer!=null && ValidBuffer())
                {
                    var a=rgbInfo;
                    long stamp=now-(a[5]-a[0])/1000000L;
                    if(stamp<=RgbStampMs){if(Time.realtimeSinceStartupAsDouble>=deadline){StopRgb();Status="RGB_STALLED";}return;}
                    Quaternion orientation=core.Head.rotation;
                    rgbTiming=a[6]==1 ? "sensor/receiptPose" : "arrival/receiptPose";
                    for(int i=rgbSamples-1;i>System.Math.Max(0,rgbSamples-32);i--)
                    {
                        long t0=rgbTimes[(i-1)%32],t1=rgbTimes[i%32];
                        if(t0>stamp)continue;
                        if(t1-t0<=80)
                        {
                            orientation=Quaternion.Slerp(rgbRotations[(i-1)%32],rgbRotations[i%32],
                                (float)(stamp-t0)/(t1-t0));
                            rgbTiming=a[6]==1 ? "sensor/interp" : "arrival/interp";
                        }
                        break;
                    }
                    int w=(int)a[1],h=(int)a[2];
                    float sx=a[4]/100000f,sy=sx*h/w;
                    if(a[3]==90 || a[3]==270){(w,h)=(h,w);(sx,sy)=(sy,sx);}
                    var bytes=AndroidJNI.GetDirectByteBuffer(buffer.GetRawObject());
                    if(bytes.Length!=w*h*4 || w<=0 || h<=0){StopRgb();Status="RGB_INVALID_BUFFER";return;}
                    if(!SharedRgb || SharedRgb.width!=w || SharedRgb.height!=h)
                    {
                        if(SharedRgb)Destroy(SharedRgb);
                        SharedRgb=new Texture2D(w,h,TextureFormat.RGBA32,false);
                        CameraSessionGeneration++;
                    }
                    SharedRgb.LoadRawTextureData(bytes);SharedRgb.Apply(false,false);
                    PreviewSize=new Vector3(sx,sy,1);
                    RgbStampMs=stamp;
                    RgbPose=new Pose(core.Head.position,orientation);
                    core.Passthrough.PresentRgb(SharedRgb,new Vector2(sx,sy),a[0]);
                    deadline=Time.realtimeSinceStartupAsDouble+3;
                }
                if(Time.unscaledTime>=nextLog)rgbState=Bridge.CallStatic<string>("status");
                Status="3DoF · IMU · Không neo · "+rgbState;
                if(!HasRecentRgbFrame)core.Passthrough.HideExpiredRgb();
                if(Time.realtimeSinceStartupAsDouble>=deadline)
                {StopRgb();Status="RGB_TIMEOUT "+rgbState+" · Thử lại";}
            }
            catch(System.Exception ex){StopRgb();Status="RGB_"+ex.GetType().Name;}
        }
        void LateUpdate()
        {
            if(!core || !wantsCamera || inBackground || Time.unscaledTime<nextLog)return;
            nextLog=Time.unscaledTime+1;
            var ar=core.Fusion.ArPose;
            if(!ar){diagnostics=Status;return;}
            var e=ar.LatestFrame;
            var placement=core.Placer ? core.Placer.GetPlaneAnchorSummary() : "no placer";
            diagnostics=$"R3 req={wantsCamera} AR={UnityEngine.XR.ARFoundation.ARSession.state} open={ar.CameraRunning} frame={ar.TimedFrames}/{ar.ReceivedFrames} GPU={ar.GpuFrames} verified={ar.VerifiedFrames} pose={ar.TrackingFrames} H09={(core.HandsI10?core.HandsI10.FrameSummary:"off")} drawn={core.Passthrough.RenderCount}/{core.Passthrough.Rendered} RGB={HasRecentRgbFrame} {rgbTiming}\n"+
                $"cfg={ConfiguredId} candidate={CandidateId} active={e.ActiveId??"-"} f={e.ResultFocalMm:F2} source={(ArMainVerified?(inferred?"result+K":"direct"):"unverified")} {e.ClockDomain} {e.FrameNs} sensor={e.SensorTimestampNs} metadata={e.NativeMetadataForFrame}\n"+
                $"native={e.Tracking} provider={ar.CurrentTrackingState}/{ar.CurrentNotTrackingReason} fusion={core.Fusion.IsArTracking} motion={ar.HasVerifiedTranslation} Δ={ar.CumulativeTranslationRangeMeters:F2}m {Status}\n"+
                $"acq={ar.AcquisitionReason} render={core.Passthrough.RenderReason} {placement}\n{fallbackReason}";
            Debug.Log("[STEM R3] "+diagnostics);
        }
        bool showDiagnosticHud;
        void OnGUI()
        {
            if(!showDiagnosticHud || !wantsCamera || inBackground || string.IsNullOrEmpty(diagnostics))return;
            GUI.Label(new Rect(8,Screen.height-118,Screen.width-16,116),diagnostics);
        }
#endif


        public void Bind(CoreServices services)
        {
            core = services;
#if UNITY_ANDROID && !UNITY_EDITOR
            // Diagnostics remain in logcat; no full-screen 2D GUI over the headset by default.
            showDiagnosticHud=Debug.isDebugBuild && LaunchOptions.GetInt("diag",0)!=0;
#endif
            core.Fusion.ModeChanging += OnModeChanging;
            if (core.Fusion.ArPose) {
                core.Fusion.ArPose.VerifySource = VerifyFrame;
                core.Fusion.ArPose.AllowPreview = () => previewOnly && wantsCamera && !inBackground && !RgbActive;
            }
        }
        void OnModeChanging(HeadPoseFusion.Mode mode)
        {
            ArMainVerified = false;
            if (mode == HeadPoseFusion.Mode.SixDof) BeforeAr();
        }
        void StopCapture()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            StopRgb();
            deadline=0;
#endif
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
#if UNITY_ANDROID && !UNITY_EDITOR
            StopRgb();
#endif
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
            if (inBackground || !wantsCamera) { opening = null; yield break; }
            var endWait=Time.realtimeSinceStartupAsDouble+3;
            while(!NativeIdle() && Time.realtimeSinceStartupAsDouble<endWait)yield return null;
            if(!NativeIdle()){Status="RGB_RELEASE_TIMEOUT";opening=null;yield break;}
            lastReject=null;fallbackReason="";
            deadline=Time.realtimeSinceStartupAsDouble+12;
            if(!source || source.Unsupported){RefreshInventory(); opening=StartCoroutine(StartRgb());yield break;}
            core.Fusion.SetMode(HeadPoseFusion.Mode.SixDof);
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
        // Missing a single frame's evidence is not proof that the physical lens changed.
        // Keep only the prior verified buffer briefly, never render a new unverified image,
        // and never grant a hand/anchor lease from the rejected frame.
        public static bool IsTransientFrameRejection(string reason) => reason is
            "NO_NATIVE_FRAME" or "FRAME_TIMESTAMP_MISMATCH" or "NO_NATIVE_CAMERA" or
            "NO_NATIVE_POSE" or "INTRINSICS_PENDING" or "ACTIVE_PHYSICAL_ID_UNAVAILABLE" or
            "AR_FRAME_CLOCK_INVALID" or "FRAME_EXPIRED";

        bool Reject(string reason)
        {
            bool brief=verified && core && core.Fusion && core.Fusion.ArPose &&
                verifiedGeneration==core.Fusion.ArPose.SessionGeneration &&
                Time.unscaledTime-lastVerifiedAt<.18f && IsTransientFrameRejection(reason);
            if(brief) previewOnly=false;
            else ArMainVerified = false;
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
            previewOnly=false;
            ConfiguredId = frame.ConfigId ?? "";
            if (!wantsCamera || inBackground || !core.CameraPermissionGranted || !core.Passthrough.IsOn)
                return Reject("CAPTURE_STOPPED");
            if (!haveCandidate) return Reject("MAIN_DESCRIPTOR_UNAVAILABLE");
            string failure = frame.Failure ?? CheckIdentity(inventory, CandidateId, ConfiguredId, frame.ActiveId);
            inferred=false;
            // Metadata came from the identical native AR frame, not from an independent Camera2
            // callback. On HONOR ARCore's frame clock and Android sensor timestamp differ by
            // 10-12 ms; an equality test here rejects every valid camera frame.
            if(frame.Failure==null && failure=="ACTIVE_PHYSICAL_ID_UNAVAILABLE" &&
                frame.HasSameNativeFrameMetadata &&
                MatchesResult(inventory,ConfiguredId,CandidateId,frame.ResultFocalMm))
            {
                inferred=true;
                failure=null;
            }
            if (frame.Failure != null || (failure != null && failure!="ACTIVE_PHYSICAL_ID_UNAVAILABLE")) return Reject(failure);
            var intr = frame.Intrinsics;
            if (!frame.NativeFrameTimeValid)
                return Reject("AR_FRAME_CLOCK_INVALID");
            if (frame.ExposureNs <= 0 || frame.FrameNs <= 0 || !(intr.principalPoint.x >= 0 &&
                intr.principalPoint.y >= 0 && intr.principalPoint.x < intr.resolution.x &&
                intr.principalPoint.y < intr.resolution.y)) return Reject("INVALID_FRAME");
            if (!VerifyArCoreIntrinsicsMatchMain1x(intr.focalLength, intr.resolution, candidate,
                out float eq, out string why)) return Reject(why);
            if(failure!=null)
            {
                previewOnly=true; // calibrated rear parent, no world or physical authority
                return Reject(failure);
            }
            lastReject = null;
            LastCameraSelection = new MainCameraSelectionResult(inferred ? MainCameraVerificationStatus.MatchedCaptureResult : MainCameraVerificationStatus.VerifiedPhysicalMain1x,
                -1, CandidateId, inferred ? "UNIQUE_RESULT_FOCAL_AND_INTRINSICS" : "ARCORE_MAIN_FRAME_VERIFIED", eq, candidate.SensorAreaMm2, candidate.Megapixels);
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
#if UNITY_ANDROID && !UNITY_EDITOR
            if(RgbActive && (!core.Fusion.IsThreeDofFallback || !core.Passthrough.IsOn))
            {
                StopRgb(); Begin(); return;
            }
            if(RgbActive){PumpRgb();return;}
            if (wantsCamera && !permissionPending && deadline>0)
            {
                bool healthy=ArMainVerified && core.Fusion.IsArTracking &&
                    (!core.Passthrough.BackgroundDisplayVisible ||
                    (core.Passthrough.HasRecentCameraImage && core.Passthrough.Rendered));
                // Preserve good tracking on a render-only failure. Explicit Retry can restart a broken renderer.
                bool poseHealthy=ArMainVerified && core.Fusion.IsArTracking;
                if(healthy || poseHealthy)deadline=Time.realtimeSinceStartupAsDouble+8;
                if(core.Fusion.ArPose && core.Fusion.ArPose.Unsupported || ShouldFallback(wantsCamera,inBackground,RgbActive,healthy,Time.realtimeSinceStartupAsDouble,deadline))
                {opening=StartCoroutine(StartRgb());return;}
            }
#endif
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
            Status = core.Fusion.TrackingModeLabel + (inferred ? " · 1× theo metadata, thiếu ID trực tiếp" : "");
        }

        public bool MainFrameReady => ArMainVerified || HasRecentRgbFrame;

        public static bool ShouldKeepArSessionOnRetry(bool verified, bool tracking, bool visible, bool recentImage, bool rendered)
            => verified && (visible ? recentImage && rendered : recentImage || tracking);

        public void RetryCapture()
        {
            if (!core || inBackground || permissionPending || opening != null) return;
            if (!wantsCamera || !core.CameraPermissionGranted || !core.Passthrough.IsOn)
            {
                SetEnabled(true);
                return;
            }
            // Keep the verified AR session if the display is healthy (or intentionally hidden).
            // Reacquire H09 independently; resetting camera/pose would invalidate live anchors.
            if (ShouldKeepArSessionOnRetry(ArMainVerified, core.Fusion.IsArTracking,
                core.Passthrough.BackgroundDisplayVisible, core.Passthrough.HasRecentCameraImage, core.Passthrough.Rendered))
            {
                if (core.HandsI10 && core.HandsRequested) core.HandsI10.RetryRecognition();
                return;
            }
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
#if UNITY_ANDROID && !UNITY_EDITOR
            StopRgb();
            preview?.Dispose();
#endif
            if (core && core.Fusion)
            {
                core.Fusion.ModeChanging -= OnModeChanging;
                if (core.Fusion.ArPose) {core.Fusion.ArPose.VerifySource = null;core.Fusion.ArPose.AllowPreview=null;}
            }
        }
    }
}
