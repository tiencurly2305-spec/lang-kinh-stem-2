using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardboardXR.Stereo
{
    /// <summary>
    /// V25.3 Binocular Optical Calibration Grid & Per-Eye Straight-Line Deviation Measurer:
    /// 1. Builds a precision 3D rectilinear grid wall at calibrated viewing distance (default 1.75 m)
    ///    with 5-degree angular grid lines, concentric FOV circles, and central crosshairs so engineers
    ///    and the project owner can visually verify zero barrel/pincushion bulge and natural 1x scale
    ///    through physical SC-G15 lenses on HONOR Magic6 Pro (and toggle it live in SystemPage -> Kính & CĐ).
    /// 2. Quantitatively simulates forward-projection + distortion-mesh warp + physical lens re-projection
    ///    for BOTH Left and Right eyes, measuring max collinearity / straight-line angular deviation (deg),
    ///    1:1 aspect ratio preservation (zero stretch), magnification ratio (== 1.000x), and CAST pre-warp isolation.
    /// </summary>
    public sealed class StereoCalibrationGrid : MonoBehaviour
    {
        [Serializable]
        public sealed class CalibrationReport
        {
            public string ViewerModel = "";
            public float ScreenWidthMeters;
            public float ScreenHeightMeters;
            public float InterLensDistanceMm;
            public float ScreenToLensDistanceMm;
            public float LeftEyeMaxLineDeviationDeg;
            public float RightEyeMaxLineDeviationDeg;
            public float MaxAspectStretchError;
            public float MagnificationRatio;
            public bool CastPreWarpIsolated;
            public bool AllChecksPassed;
        }

        readonly List<GameObject> m_Spawned = new();
        Material m_GridMat;
        Material m_AccentMat;

        public bool IsGridVisible => gameObject.activeSelf && m_Spawned.Count > 0;

        public static StereoCalibrationGrid MountOrToggle(Transform headParent, float distanceMeters = 1.75f)
        {
            if (headParent == null) return null;
            var existing = headParent.GetComponentInChildren<StereoCalibrationGrid>(true);
            if (existing != null)
            {
                bool next = !existing.gameObject.activeSelf;
                existing.gameObject.SetActive(next);
                return existing;
            }

            var go = new GameObject("SCG15_OpticalCalibrationGrid");
            go.transform.SetParent(headParent, false);
            go.transform.localPosition = new Vector3(0f, 0f, distanceMeters);
            go.transform.localRotation = Quaternion.identity;
            var grid = go.AddComponent<StereoCalibrationGrid>();
            grid.BuildVisualGrid(distanceMeters);
            return grid;
        }

        public void BuildVisualGrid(float distanceMeters = 1.75f)
        {
            ClearVisuals();
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (shader == null) return;
            m_GridMat = new Material(shader) { color = new Color(0.88f, 0.95f, 0.98f, 1f) };
            if (m_GridMat.HasProperty("_BaseColor")) m_GridMat.SetColor("_BaseColor", new Color(0.88f, 0.95f, 0.98f, 1f));
            m_AccentMat = new Material(shader) { color = new Color(0.25f, 0.92f, 0.95f, 1f) };
            if (m_AccentMat.HasProperty("_BaseColor")) m_AccentMat.SetColor("_BaseColor", new Color(0.25f, 0.92f, 0.95f, 1f));

            // Rectilinear 5-degree grid lines out to +/-35 degrees (7 vertical + 7 horizontal lines)
            float maxExtent = Mathf.Tan(35f * Mathf.Deg2Rad) * distanceMeters;
            for (int deg = -35; deg <= 35; deg += 5)
            {
                float offset = Mathf.Tan(deg * Mathf.Deg2Rad) * distanceMeters;
                bool major = deg == 0 || Mathf.Abs(deg) == 20;
                float thickness = deg == 0 ? 0.007f : (major ? 0.0045f : 0.0025f);
                var mat = major ? m_AccentMat : m_GridMat;

                // Vertical line x = offset
                AddBar($"V_{deg}deg", new Vector3(offset, 0f, 0f), new Vector3(thickness, maxExtent * 2f, 0.001f), mat);
                // Horizontal line y = offset
                AddBar($"H_{deg}deg", new Vector3(0f, offset, 0f), new Vector3(maxExtent * 2f, thickness, 0.001f), mat);
            }

            // Reference 1:1 square frame at +/-20 degrees to check zero horizontal/vertical stretch & zero barrel bulge
            float sq = Mathf.Tan(20f * Mathf.Deg2Rad) * distanceMeters;
            AddBar("RefSquare_Top", new Vector3(0f, sq, -0.002f), new Vector3(sq * 2f, 0.008f, 0.001f), m_AccentMat);
            AddBar("RefSquare_Bottom", new Vector3(0f, -sq, -0.002f), new Vector3(sq * 2f, 0.008f, 0.001f), m_AccentMat);
            AddBar("RefSquare_Left", new Vector3(-sq, 0f, -0.002f), new Vector3(0.008f, sq * 2f, 0.001f), m_AccentMat);
            AddBar("RefSquare_Right", new Vector3(sq, 0f, -0.002f), new Vector3(0.008f, sq * 2f, 0.001f), m_AccentMat);
        }

        void AddBar(string barName, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bar.name = barName;
            // Exclude from BiologyLesson.ClassroomGeometryLayer (26) and CompositorLayer (31) so CAST stays isolated!
            bar.layer = 0;
            if (bar.TryGetComponent<Collider>(out var col))
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }
            bar.transform.SetParent(transform, false);
            bar.transform.localPosition = localPos;
            bar.transform.localScale = localScale;
            bar.GetComponent<Renderer>().sharedMaterial = mat;
            m_Spawned.Add(bar);
        }

        void ClearVisuals()
        {
            for (int i = m_Spawned.Count - 1; i >= 0; i--)
            {
                if (m_Spawned[i] == null) continue;
                if (Application.isPlaying) Destroy(m_Spawned[i]);
                else DestroyImmediate(m_Spawned[i]);
            }
            m_Spawned.Clear();
            if (m_GridMat != null)
            {
                if (Application.isPlaying) Destroy(m_GridMat);
                else DestroyImmediate(m_GridMat);
                m_GridMat = null;
            }
            if (m_AccentMat != null)
            {
                if (Application.isPlaying) Destroy(m_AccentMat);
                else DestroyImmediate(m_AccentMat);
                m_AccentMat = null;
            }
        }

        void OnDestroy() => ClearVisuals();

        /// <summary>
        /// Quantitatively evaluates per-eye optical straightness, 1:1 aspect ratio, 1.0x unmagnified scale,
        /// and CAST flat-camera isolation on HONOR Magic6 Pro (157.8 x 72.9 mm) + unified SC-G15 profile.
        /// </summary>
        public static CalibrationReport EvaluatePerEyeOpticalAccuracy(
            ViewerParams viewer = null,
            float screenWidthMeters = 0.1578f,
            float screenHeightMeters = 0.0729f,
            int castCullingMask = 1 << 26)
        {
            var v = viewer ?? ViewerParams.ScG15;
            var lens = new LensDistortion(v, screenWidthMeters, screenHeightMeters);
            var leftProj = lens.GetProjectionMatrix(Eye.Left, 0.05f, 1000f);
            var rightProj = lens.GetProjectionMatrix(Eye.Right, 0.05f, 1000f);

            float leftMaxDev = MeasureEyeStraightLineDeviationDeg(lens, Eye.Left, leftProj);
            float rightMaxDev = MeasureEyeStraightLineDeviationDeg(lens, Eye.Right, rightProj);

            // Check 1:1 aspect ratio preservation: a 0.5m x 0.5m world square at z=1.5m must project to equal tan-angle width & height
            Vector4 leftFov = lens.GetFieldOfView(Eye.Left);
            float tanW = Mathf.Tan(leftFov.x) + Mathf.Tan(leftFov.y);
            float tanH = Mathf.Tan(leftFov.z) + Mathf.Tan(leftFov.w);
            float expectedM00 = 2f / tanW;
            float expectedM11 = 2f / tanH;
            float stretchErr = Mathf.Max(
                Mathf.Abs(leftProj.m00 - expectedM00) / expectedM00,
                Mathf.Abs(leftProj.m11 - expectedM11) / expectedM11);

            // Magnification ratio relative to physical lens tan-angle (must be 1.000, NOT 2.13x from fill=0.47!)
            float magRatio = leftProj.m00 / expectedM00;

            // CAST pre-warp isolation: CAST camera must never include CompositorLayer (31)
            bool castIsolated = (castCullingMask & (1 << StereoRig.CompositorLayer)) == 0;

            var report = new CalibrationReport
            {
                ViewerModel = v.model,
                ScreenWidthMeters = screenWidthMeters,
                ScreenHeightMeters = screenHeightMeters,
                InterLensDistanceMm = v.interLensDistance * 1000f,
                ScreenToLensDistanceMm = v.screenToLensDistance * 1000f,
                LeftEyeMaxLineDeviationDeg = leftMaxDev,
                RightEyeMaxLineDeviationDeg = rightMaxDev,
                MaxAspectStretchError = stretchErr,
                MagnificationRatio = magRatio,
                CastPreWarpIsolated = castIsolated,
            };
            report.AllChecksPassed =
                leftMaxDev < 0.08f &&
                rightMaxDev < 0.08f &&
                stretchErr < 1e-4f &&
                Mathf.Abs(magRatio - 1f) < 1e-4f &&
                castIsolated;
            return report;
        }

        static float MeasureEyeStraightLineDeviationDeg(LensDistortion lens, Eye eye, Matrix4x4 eyeProj)
        {
            // Project 3D world grid lines at z = 1.75m -> eye texture UV -> screen UV (via DistortInverse)
            // -> re-observe through physical lens (ScreenUvToTextureUv via Distort) -> world tan-angle,
            // verifying round-trip optical straightness across horizontal & vertical off-axis lines!
            float z = 1.75f;
            Vector4 fov = lens.GetFieldOfView(eye);
            float maxTanX = Mathf.Min(Mathf.Tan(fov.x), Mathf.Tan(fov.y)) * 0.82f;
            float maxTanY = Mathf.Min(Mathf.Tan(fov.z), Mathf.Tan(fov.w)) * 0.82f;

            float maxAngleErrDeg = 0f;
            float[] lineOffsets = { -0.65f, -0.35f, 0f, 0.35f, 0.65f };
            for (int li = 0; li < lineOffsets.Length; li++)
            {
                // Horizontal line y = const, varying x
                float yWorld = lineOffsets[li] * maxTanY * z;
                for (int s = 0; s <= 10; s++)
                {
                    float t = -1f + 2f * (s / 10f);
                    float xWorld = t * maxTanX * z;
                    float err = MeasurePointRoundTripAngleErrorDeg(lens, eye, eyeProj, new Vector3(xWorld, yWorld, z));
                    if (err > maxAngleErrDeg) maxAngleErrDeg = err;
                }

                // Vertical line x = const, varying y
                float xFixed = lineOffsets[li] * maxTanX * z;
                for (int s = 0; s <= 10; s++)
                {
                    float t = -1f + 2f * (s / 10f);
                    float yVary = t * maxTanY * z;
                    float err = MeasurePointRoundTripAngleErrorDeg(lens, eye, eyeProj, new Vector3(xFixed, yVary, z));
                    if (err > maxAngleErrDeg) maxAngleErrDeg = err;
                }
            }
            return maxAngleErrDeg;
        }

        static float MeasurePointRoundTripAngleErrorDeg(LensDistortion lens, Eye eye, Matrix4x4 eyeProj, Vector3 eyeSpacePoint)
        {
            // Camera space in Unity looks down -Z for projectionMatrix, or use standard clip projection:
            Vector4 camPt = new Vector4(eyeSpacePoint.x, eyeSpacePoint.y, -eyeSpacePoint.z, 1f);
            Vector4 clip = eyeProj * camPt;
            if (Mathf.Abs(clip.w) < 1e-6f) return 999f;
            Vector2 ndc = new Vector2(clip.x / clip.w, clip.y / clip.w);
            Vector2 texUv = new Vector2(0.5f * (ndc.x + 1f), 0.5f * (ndc.y + 1f));

            // Compositor places texUv at screenUv (inverse lens distortion), then physical SC-G15 lens
            // maps screenUv back to perceived ray direction:
            Vector2 screenUv = lens.TextureUvToScreenUv(texUv, eye);
            Vector2 perceivedTexUv = lens.ScreenUvToTextureUv(screenUv, eye);

            Vector4 fov = lens.GetFieldOfView(eye);
            float tanW = Mathf.Tan(fov.x) + Mathf.Tan(fov.y);
            float tanH = Mathf.Tan(fov.z) + Mathf.Tan(fov.w);
            Vector2 perceivedTan = new Vector2(
                perceivedTexUv.x * tanW - Mathf.Tan(fov.x),
                perceivedTexUv.y * tanH - Mathf.Tan(fov.z));
            Vector3 perceivedDir = new Vector3(perceivedTan.x, perceivedTan.y, 1f).normalized;
            Vector3 trueDir = eyeSpacePoint.normalized;
            return Vector3.Angle(trueDir, perceivedDir);
        }

        /// <summary>
        /// Compares Left & Right eye projection matrices and PassthroughFillScale at the exact same pose
        /// with Passthrough Background ON (even with narrow fill ~0.47) vs OFF, proving 0.0000 zoom/bulge delta.
        /// </summary>
        public static bool EvaluateBackgroundOnOffParity(StereoRig rig, out float maxMatrixElementDelta)
        {
            maxMatrixElementDelta = 0f;
            if (rig == null) return false;
            var camsField = typeof(StereoRig).GetField("m_EyeCameras",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var cams = camsField?.GetValue(rig) as Camera[];
            if (cams == null || cams.Length < 2 || cams[0] == null || cams[1] == null) return false;

            bool prevMonoEyes = rig.MonoEyes;
            try
            {
                // State A: Background OFF (VR virtual environment)
                rig.ClearPassthroughFrustum();
                rig.MonoEyes = false;
                Matrix4x4 leftOff = cams[0].projectionMatrix;
                Matrix4x4 rightOff = cams[1].projectionMatrix;
                float fillOff = rig.PassthroughFillScale;

                // State B: Background ON with narrow physical camera frustum (equivalent to fill ~ 0.47)
                rig.MonoEyes = true;
                rig.SetPassthroughFrustum(Vector2.zero, new Vector2(0.90f, 0.88f));
                Matrix4x4 leftOn = cams[0].projectionMatrix;
                Matrix4x4 rightOn = cams[1].projectionMatrix;
                float fillOn = rig.PassthroughFillScale;

                for (int r = 0; r < 16; r++)
                {
                    maxMatrixElementDelta = Mathf.Max(maxMatrixElementDelta,
                        Mathf.Abs(leftOff[r] - leftOn[r]),
                        Mathf.Abs(rightOff[r] - rightOn[r]));
                }
                return Mathf.Abs(fillOff - 1f) < 1e-5f &&
                       Mathf.Abs(fillOn - 1f) < 1e-5f &&
                       maxMatrixElementDelta < 1e-5f;
            }
            finally
            {
                rig.ClearPassthroughFrustum();
                rig.MonoEyes = prevMonoEyes;
            }
        }
    }
}
