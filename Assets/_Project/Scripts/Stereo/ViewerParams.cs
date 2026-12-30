using System;

namespace CardboardXR.Stereo
{
    // Physical description of a Cardboard-style viewer, mirroring the Cardboard SDK's DeviceParams
    // protobuf (proto/cardboard_device.proto). Lengths are in meters, angles in degrees.
    [Serializable]
    public class ViewerParams
    {
        public enum VerticalAlignment
        {
            Bottom = 0, // phone rests against a fixed bottom tray
            Center = 1, // screen is centered on the lenses
            Top = 2,    // phone rests against a fixed top tray
        }

        public enum ButtonType
        {
            None = 0,
            Magnet = 1,
            Touch = 2,
            IndirectTouch = 3,
        }

        public string vendor = "";
        public string model = "";
        public float screenToLensDistance;
        public float interLensDistance;
        // Left eye's view extent (left, right, bottom, top) from the optical axis. The right eye
        // mirrors left and right.
        public float[] leftEyeFieldOfViewAngles = new float[4];
        public VerticalAlignment verticalAlignment = VerticalAlignment.Bottom;
        public float trayToLensDistance;
        // K1, K2, ... of p' = p (1 + K1 r^2 + K2 r^4 + ...), r in tan-angle units.
        public float[] distortionCoefficients = Array.Empty<float>();
        public ButtonType primaryButton = ButtonType.Magnet;

        // The original 2014 Cardboard. The Cardboard SDK falls back to these when no viewer QR code
        // has been scanned; values decoded from sdk/qrcode/cardboard_v1/cardboard_v1.cc.
        public static ViewerParams CardboardV1 => new()
        {
            vendor = "Google, Inc.",
            model = "Cardboard v1",
            screenToLensDistance = 0.042f,
            interLensDistance = 0.06f,
            leftEyeFieldOfViewAngles = new[] { 40f, 40f, 40f, 40f },
            verticalAlignment = VerticalAlignment.Bottom,
            trayToLensDistance = 0.035f,
            distortionCoefficients = new[] { 0.441f, 0.156f },
            primaryButton = ButtonType.Magnet,
        };

        // V25.3 Single Authoritative Optical Profile for VR Shinecon SC-G15 (42 mm aspheric PMMA lenses,
        // centered phone tray, IPD ~64 mm, screen-to-lens 42 mm, gentle k1=0.14, k2=0.04 avoiding barrel bulge)
        // paired with HONOR Magic6 Pro (6.8" 2800x1280 OLED). Used consistently across StereoRig,
        // ViewerSetupController, and Mr01DynamicSafeArea so zero duplicate/conflicting G15 profiles exist.
        public static ViewerParams ScG15 => new()
        {
            vendor = "VR Shinecon",
            model = "SC-G15 (HONOR Magic6 Pro)",
            screenToLensDistance = 0.042f,
            interLensDistance = 0.064f,
            leftEyeFieldOfViewAngles = new[] { 44f, 44f, 43f, 43f },
            verticalAlignment = VerticalAlignment.Center,
            trayToLensDistance = 0.036f,
            distortionCoefficients = new[] { 0.14f, 0.04f },
            primaryButton = ButtonType.IndirectTouch,
        };

        public static ViewerParams ShineconG15 => ScG15;

        public static bool HasSameOptics(ViewerParams a, ViewerParams b, float eps = 1e-5f)
        {
            if (a == null || b == null) return false;
            if (Math.Abs(a.screenToLensDistance - b.screenToLensDistance) > eps ||
                Math.Abs(a.interLensDistance - b.interLensDistance) > eps ||
                Math.Abs(a.trayToLensDistance - b.trayToLensDistance) > eps ||
                a.verticalAlignment != b.verticalAlignment)
                return false;
            if (a.leftEyeFieldOfViewAngles == null || b.leftEyeFieldOfViewAngles == null ||
                a.leftEyeFieldOfViewAngles.Length != b.leftEyeFieldOfViewAngles.Length)
                return false;
            for (int i = 0; i < a.leftEyeFieldOfViewAngles.Length; i++)
                if (Math.Abs(a.leftEyeFieldOfViewAngles[i] - b.leftEyeFieldOfViewAngles[i]) > eps)
                    return false;
            int ka = a.distortionCoefficients?.Length ?? 0;
            int kb = b.distortionCoefficients?.Length ?? 0;
            if (ka != kb) return false;
            for (int i = 0; i < ka; i++)
                if (Math.Abs(a.distortionCoefficients[i] - b.distortionCoefficients[i]) > eps)
                    return false;
            return true;
        }

        public static bool TryGetPreset(string key, out ViewerParams viewer)
        {
            viewer = null;
            if (string.IsNullOrWhiteSpace(key)) return false;
            string norm = key.Trim().ToLowerInvariant();
            if (norm == "sc-g15" || norm == "g15" || norm == "shinecon-g15" || norm == "preset:sc-g15")
            {
                viewer = ScG15;
                return true;
            }
            if (norm == "cardboard" || norm == "cardboard-v1" || norm == "v1" || norm == "preset:cardboard-v1")
            {
                viewer = CardboardV1;
                return true;
            }
            return false;
        }

        public const string k_ScG15CalibrationPrefsKey = "MR01.ScG15.Calibration.V253";

        [Serializable]
        public struct OpticalCalibration
        {
            public float interLensDistanceMeters;
            public float centerOffsetVerticalMeters;
            public float sbsScale;
            public float distortionK1;
            public float distortionK2;

            public static OpticalCalibration DefaultScG15 => new()
            {
                interLensDistanceMeters = 0.064f,
                centerOffsetVerticalMeters = 0f,
                sbsScale = 1.0f,
                distortionK1 = 0.14f,
                distortionK2 = 0.04f,
            };
        }

        public static ViewerParams ApplyUserCalibration(ViewerParams baseViewer, OpticalCalibration cal)
        {
            var src = baseViewer ?? ScG15;
            float sbs = UnityEngine.Mathf.Clamp(cal.sbsScale <= 0f ? 1f : cal.sbsScale, 0.80f, 1.15f);
            float ipd = UnityEngine.Mathf.Clamp(cal.interLensDistanceMeters <= 0f ? src.interLensDistance : cal.interLensDistanceMeters, 0.054f, 0.074f);
            float k1 = UnityEngine.Mathf.Clamp(cal.distortionK1, 0f, 0.35f);
            float k2 = UnityEngine.Mathf.Clamp(cal.distortionK2, 0f, 0.15f);
            float centerShift = UnityEngine.Mathf.Clamp(cal.centerOffsetVerticalMeters, -0.008f, 0.008f);

            var fovs = src.leftEyeFieldOfViewAngles != null && src.leftEyeFieldOfViewAngles.Length == 4
                ? (float[])src.leftEyeFieldOfViewAngles.Clone()
                : new[] { 44f, 44f, 43f, 43f };
            for (int i = 0; i < 4; i++)
                fovs[i] = UnityEngine.Mathf.Clamp(fovs[i] * sbs, 30f, 55f);

            // When vertical center offset is 0, keep true Center alignment; otherwise shift optical center cleanly via Bottom tray offset.
            bool hasVerticalOffset = Math.Abs(centerShift) > 1e-5f;
            return new ViewerParams
            {
                vendor = src.vendor,
                model = src.model,
                screenToLensDistance = UnityEngine.Mathf.Clamp(src.screenToLensDistance / sbs, 0.034f, 0.054f),
                interLensDistance = ipd,
                leftEyeFieldOfViewAngles = fovs,
                verticalAlignment = hasVerticalOffset ? VerticalAlignment.Bottom : VerticalAlignment.Center,
                trayToLensDistance = hasVerticalOffset ? UnityEngine.Mathf.Clamp(0.03645f + centerShift, 0.025f, 0.048f) : src.trayToLensDistance,
                distortionCoefficients = new[] { k1, k2 },
                primaryButton = src.primaryButton,
            };
        }

        public static OpticalCalibration LoadUserCalibration()
        {
            if (!UnityEngine.PlayerPrefs.HasKey(k_ScG15CalibrationPrefsKey))
                return OpticalCalibration.DefaultScG15;
            try
            {
                var json = UnityEngine.PlayerPrefs.GetString(k_ScG15CalibrationPrefsKey, "");
                if (string.IsNullOrEmpty(json)) return OpticalCalibration.DefaultScG15;
                var loaded = UnityEngine.JsonUtility.FromJson<OpticalCalibration>(json);
                if (loaded.interLensDistanceMeters <= 0f || loaded.sbsScale <= 0f)
                    return OpticalCalibration.DefaultScG15;
                return loaded;
            }
            catch
            {
                return OpticalCalibration.DefaultScG15;
            }
        }

        public static void SaveUserCalibration(OpticalCalibration cal)
        {
            UnityEngine.PlayerPrefs.SetString(k_ScG15CalibrationPrefsKey, UnityEngine.JsonUtility.ToJson(cal));
            UnityEngine.PlayerPrefs.Save();
        }

        public static void ResetUserCalibration()
        {
            UnityEngine.PlayerPrefs.DeleteKey(k_ScG15CalibrationPrefsKey);
            UnityEngine.PlayerPrefs.Save();
        }

        public static ViewerParams LoadCalibratedScG15()
            => ApplyUserCalibration(ScG15, LoadUserCalibration());
    }
}
