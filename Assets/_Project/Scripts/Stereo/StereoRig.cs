using UnityEngine;
using UnityEngine.Rendering;

namespace CardboardXR.Stereo
{
    // Renders the scene once per eye and warps both images onto the screen through the viewer's lens
    // distortion, like the Cardboard SDK. Put it on the head transform that head tracking moves. The
    // eye cameras, their textures and the compositor are created at runtime.
    // Mono draws the scene once instead, straight to the whole screen with an ordinary perspective and
    // no distortion, for using the phone without a viewer: head tracking, passthrough, the hands and
    // the gaze reticle all work the same, only the presentation changes. The "mono" launch option (1)
    // starts in it, and SetMono switches at runtime.
    public class StereoRig : MonoBehaviour
    {
        // Only the compositor camera draws this layer, and the eye cameras never see it.
        public const int CompositorLayer = 31;
        // Seen by only one eye, for stereo images such as 3D video, where each eye has its own
        // picture. The mono view shows the left eye's.
        public const int LeftEyeOnlyLayer = 27;
        public const int RightEyeOnlyLayer = 28;

        [SerializeField] ViewerParams m_Viewer = ViewerParams.ScG15;
        [Tooltip("Physical landscape screen size in meters. Zero uses the size the device reports.")]
        [SerializeField] Vector2 m_ScreenSizeOverride;
        [SerializeField] Shader m_DistortionShader;
        [SerializeField] float m_NearClip = 0.05f;
        [SerializeField] float m_FarClip = 1000f;
        [Tooltip("Eye texture resolution relative to half the screen each. The \"renderScale\" launch " +
                 "option overrides it, as a percentage: 70 means 0.7.")]
        [SerializeField, Range(0.25f, 2f)] float m_RenderScale = 1f;
        [Tooltip("Anti-aliasing samples per eye texture: 1, 2, 4 or 8. The \"msaa\" launch option overrides it.")]
        [SerializeField, Range(1, 8)] int m_Msaa = 2;
        [SerializeField] Color m_BackgroundColor = new(0.1f, 0.1f, 0.12f);
        [Tooltip("Android runs the display at the nearest refresh rate it supports, up to this. " +
                 "The \"fps\" launch option overrides it.")]
        [SerializeField] int m_TargetFrameRate = 60;
        [Tooltip("Keep the CPU at most one frame ahead of the GPU: lower latency, a little less throughput.")]
        [SerializeField] bool m_LowLatency = true;
        [Tooltip("Cardboard's alignment marker: a line up from the bottom center that lines up with the middle of the viewer.")]
        [SerializeField] bool m_AlignmentMarker = true;
        [Tooltip("Draw one full-screen view without the viewer's lens distortion. The \"mono\" launch option sets it.")]
        [SerializeField] bool m_Mono;
        [Tooltip("The vertical field of view in mono, in degrees. The viewer's own is far wider, which " +
                 "only makes sense seen through its lenses.")]
        [SerializeField, Range(30f, 120f)] float m_MonoFieldOfView = 60f;

        public enum PassthroughCoverageStatus
        {
            Inactive = 0,
            FullBleed = 1,
            CoverageLimited = 2,
        }

        readonly Camera[] m_EyeCameras = new Camera[2];
        readonly Vector3[] m_EyeOffsets = new Vector3[2];
        bool m_MonoEyes;
        bool m_HasPassthroughFrustum;
        bool m_PassthroughFrustumRejected;
        Vector2 m_PassthroughCenter;
        Vector2 m_PassthroughSize;
        [Tooltip("V25.3: Always false in product — eye projection matrices must stay locked 1:1 to LensDistortion so fill=0.47 never zooms/bulges UI & 3D world by 2.13x!")]
        [SerializeField] bool m_AllowPassthroughProjectionZoom = false;
        public float PassthroughFillScale { get; private set; } = 1f;
        public float MeasuredCameraCoverageScale { get; private set; } = 1f;
        public PassthroughCoverageStatus CoverageStatus { get; private set; } = PassthroughCoverageStatus.Inactive;
        public bool AllowPassthroughProjectionZoom
        {
            get => m_AllowPassthroughProjectionZoom;
            set
            {
                if (m_AllowPassthroughProjectionZoom == value) return;
                m_AllowPassthroughProjectionZoom = value;
                ApplyEyeProjections();
            }
        }
        readonly RenderTexture[] m_EyeTextures = new RenderTexture[2];
        readonly Mesh[] m_Meshes = new Mesh[2];
        readonly Material[] m_Materials = new Material[2];
        Mesh m_MarkerMesh;
        Material m_MarkerMaterial;
        Texture2D m_MarkerTexture;
        GameObject m_Compositor;
        LensDistortion m_Lens;

        // Whether the scene is drawn once to the whole screen, instead of once per eye through the
        // viewer's lenses.
        public bool IsMono => m_Mono;

        public bool TryGetRgbPreviewBounds(float depth, out RgbPreviewBounds bounds)
        {
            bounds = default;
            for (int i = 0; i < (m_Mono ? 1 : 2); i++)
            {
                var camera = m_EyeCameras[i];
                if (!camera) return false;
                var eye = camera.transform.localPosition;
                var p = camera.projectionMatrix;
                if (!bounds.IncludeEye(depth - eye.z, eye.x, eye.y, p.m00, p.m11, p.m02, p.m12))
                    return false;
            }
            return true;
        }

        public Ray? RayFromScreen(Vector2 pixel)
        {
            if (m_EyeCameras[0] == null || Screen.width <= 0 || Screen.height <= 0)
                return null;

            var uv = new Vector2(pixel.x / Screen.width, pixel.y / Screen.height);
            if (m_Mono)
                return m_EyeCameras[0].ViewportPointToRay(uv);
            var eye = uv.x < .5f ? Eye.Left : Eye.Right;
            var camera = m_EyeCameras[(int)eye];
            if (camera == null || m_Lens == null)
                return null;
            var texture = m_Lens.ScreenUvToTextureUv(uv, eye);
            if (texture.x < 0 || texture.x > 1 || texture.y < 0 || texture.y > 1)
                return null;
            return camera.ViewportPointToRay(texture);
        }

        // Puts both eyes at one point, so nothing the eye cameras draw has any disparity. Passthrough
        // turns it on: its picture is one flat image shown to both eyes at a single depth, and virtual
        // objects drawn with real depth fight it, which is seen as doubling. With the eyes together the
        // whole view agrees with itself, as a flat window. It costs the stereo depth of virtual
        // objects, so VR leaves it off. Each eye keeps its own lens frustum, which its distortion
        // expects; only the separation goes.
        public bool MonoEyes
        {
            get => m_MonoEyes;
            set
            {
                if (m_MonoEyes == value)
                    return;
                m_MonoEyes = value;
                PlaceEyes();
            }
        }

        public ViewerParams Viewer
        {
            get => m_Viewer;
            set
            {
                m_Viewer = value;
                if (isActiveAndEnabled)
                    Rebuild();
            }
        }

        void OnEnable()
        {
            var frameRate = LaunchOptions.GetInt("fps", m_TargetFrameRate);
            Application.targetFrameRate = frameRate;
            // Both cost fill rate and bandwidth, which is heat: they're launch options so a run can be
            // compared against another without a rebuild, while the phone is unplugged.
            var renderScale = LaunchOptions.GetInt("renderScale", 0);
            if (renderScale > 0)
                m_RenderScale = Mathf.Clamp(renderScale / 100f, 0.25f, 2f);
            var samples = LaunchOptions.GetInt("msaa", m_Msaa);
            // A render texture takes 1, 2, 4 or 8 samples and throws on anything else.
            m_Msaa = samples >= 8 ? 8 : samples >= 4 ? 4 : samples >= 2 ? 2 : 1;
            m_Mono = LaunchOptions.GetInt("mono", m_Mono ? 1 : 0) != 0;
            // The frame-rate target doesn't switch the panel's refresh rate by itself.
            DisplayRefreshRate.Request(frameRate);
            // Measured on an iPhone 15 Pro: allowing a second queued frame changed nothing, so keep the
            // lowest-latency setting on both platforms. (What held it at 60 fps was Unity's
            // CADisplayLink, each frame waiting for the last to reach the screen; the Metal display
            // link setting in ProjectSetup fixed that.)
            if (m_LowLatency)
                QualitySettings.maxQueuedFrames = 1;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            // Viewers hold the phone landscape-left. With auto-rotation allowed, Unity switched
            // Screen.orientation to Portrait when the phone tilted in a viewer.
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeRight = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.orientation = ScreenOrientation.LandscapeLeft;
            Debug.Log($"[Stereo] Target {frameRate} fps, max queued frames {QualitySettings.maxQueuedFrames}, " +
                      $"render scale {m_RenderScale:F2}, MSAA {m_Msaa}x, {(m_Mono ? "mono" : "stereo")}");
            Rebuild();
        }

        void OnDisable() => Teardown();

        // Switches between the two eyes through the viewer's lenses and one view on the whole screen.
        public void ToggleMono() => SetMono(!m_Mono);

        public void SetMono(bool mono)
        {
            if (mono == m_Mono)
                return;
            m_Mono = mono;
            Debug.Log($"[Stereo] {(mono ? "Mono: one view on the whole screen, no viewer needed" : "Stereo: one view per eye through the viewer")}");
            if (isActiveAndEnabled)
                Rebuild();
        }

        void Rebuild()
        {
            Teardown();

            string source;
            Vector2 screenSize;
            if (m_ScreenSizeOverride.x > 0f && m_ScreenSizeOverride.y > 0f)
            {
                screenSize = m_ScreenSizeOverride;
                source = "override";
            }
            else
            {
                screenSize = ScreenMetrics.GetScreenSizeMeters(out source);
            }

            m_Lens = new LensDistortion(m_Viewer, screenSize.x, screenSize.y);
            var fov = m_Lens.GetFieldOfView(Eye.Left) * Mathf.Rad2Deg;
            bool isDefaultCardboard = string.Equals(m_Viewer.model, "Cardboard v1", System.StringComparison.OrdinalIgnoreCase);
            Debug.Log($"[Stereo] {m_Viewer.model}{(isDefaultCardboard ? " (default profile — verify G15/device viewer)" : "")}: " +
                      $"screen {screenSize.x:F4} x {screenSize.y:F4} m ({source}), " +
                      $"left eye fov L{fov.x:F1} R{fov.y:F1} B{fov.z:F1} T{fov.w:F1}");
            // In full, for Tools/record_eye.py, which undoes the lens distortion in screen recordings.
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Debug.Log("[Stereo] Viewer lens: " + string.Format(invariant,
                "screenToLens {0:F4} interLens {1:F4} trayToLens {2:F4} alignment {3} fov {4} k {5}",
                m_Viewer.screenToLensDistance, m_Viewer.interLensDistance, m_Viewer.trayToLensDistance, (int)m_Viewer.verticalAlignment,
                string.Join(",", System.Array.ConvertAll(m_Viewer.leftEyeFieldOfViewAngles, a => a.ToString("F2", invariant))),
                string.Join(",", System.Array.ConvertAll(m_Viewer.distortionCoefficients, c => c.ToString("F5", invariant)))));

            if (m_Mono)
            {
                // One camera on the whole screen: no eye textures to warp, so no compositor, no
                // distortion meshes and no alignment marker, and the scene is drawn once instead of
                // twice. It sits midway between where the eyes would be.
                CreateMonoEye();
                return;
            }

            CreateEye(Eye.Left);
            CreateEye(Eye.Right);
            PlaceEyes();
            CreateCompositor(screenSize);
        }

        // The mono view: an ordinary perspective camera drawing straight to the screen, kept in
        // m_EyeCameras[0] so Teardown clears it like any other eye.
        void CreateMonoEye()
        {
            var eyeObject = new GameObject("Mono Eye");
            eyeObject.transform.SetParent(transform, false);
            eyeObject.transform.localPosition = (m_Lens.GetEyeOffset(Eye.Left) + m_Lens.GetEyeOffset(Eye.Right)) / 2f;

            var eyeCamera = eyeObject.AddComponent<Camera>();
            eyeCamera.stereoTargetEye = StereoTargetEyeMask.None;
            eyeCamera.clearFlags = CameraClearFlags.SolidColor;
            eyeCamera.backgroundColor = EffectiveBackgroundColor(m_MonoEyes, m_BackgroundColor);
            eyeCamera.nearClipPlane = m_NearClip;
            eyeCamera.farClipPlane = m_FarClip;
            eyeCamera.cullingMask &= ~(1 << CompositorLayer | 1 << RightEyeOnlyLayer);
            eyeCamera.fieldOfView = m_MonoFieldOfView;
            eyeCamera.depth = 0;
            m_EyeCameras[0] = eyeCamera;
        }

        void CreateEye(Eye eye)
        {
            var index = (int)eye;
            var width = Mathf.Max(16, Mathf.RoundToInt(Screen.width * 0.5f * m_RenderScale));
            var height = Mathf.Max(16, Mathf.RoundToInt(Screen.height * m_RenderScale));
            m_EyeTextures[index] = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = $"{eye} Eye",
                antiAliasing = m_Msaa,
                useMipMap = false,
                autoGenerateMips = false,
            };
            m_EyeTextures[index].Create();
            var prevActive = RenderTexture.active;
            RenderTexture.active = m_EyeTextures[index];
            GL.Clear(true, true, EffectiveBackgroundColor(m_MonoEyes, m_BackgroundColor));
            RenderTexture.active = prevActive;

            var eyeObject = new GameObject($"{eye} Eye");
            eyeObject.transform.SetParent(transform, false);
            m_EyeOffsets[index] = m_Lens.GetEyeOffset(eye);
            eyeObject.transform.localPosition = m_EyeOffsets[index];

            var eyeCamera = eyeObject.AddComponent<Camera>();
            eyeCamera.stereoTargetEye = StereoTargetEyeMask.None;
            eyeCamera.clearFlags = CameraClearFlags.SolidColor;
            eyeCamera.backgroundColor = EffectiveBackgroundColor(m_MonoEyes, m_BackgroundColor);
            eyeCamera.nearClipPlane = m_NearClip;
            eyeCamera.farClipPlane = m_FarClip;
            eyeCamera.allowHDR = false;
            eyeCamera.allowMSAA = m_Msaa > 1;
            eyeCamera.cullingMask &= ~(1 << CompositorLayer | 1 << (eye == Eye.Left ? RightEyeOnlyLayer : LeftEyeOnlyLayer));
            eyeCamera.depth = index == 0 ? -2 : -1;
            eyeCamera.targetTexture = m_EyeTextures[index];
            // Asymmetric frustum from the lens field of view; set after the clip planes.
            eyeCamera.projectionMatrix = m_Lens.GetProjectionMatrix(eye, m_NearClip, m_FarClip);
            m_EyeCameras[index] = eyeCamera;
        }

        public static Color EffectiveBackgroundColor(bool passthroughActive, Color vrBackground)
            => passthroughActive ? Color.black : vrBackground;

        public const float MinPassthroughFillScale = 1e-3f;

        public static bool IsValidPassthroughFrustum(Vector2 camCenter, Vector2 camSize)
        {
            if (!float.IsFinite(camCenter.x) || !float.IsFinite(camCenter.y) ||
                !float.IsFinite(camSize.x) || !float.IsFinite(camSize.y))
                return false;
            if (camSize.x <= 1e-4f || camSize.y <= 1e-4f) return false;
            float camLeft = -(camCenter.x - camSize.x * 0.5f);
            float camRight = camCenter.x + camSize.x * 0.5f;
            float camBottom = -(camCenter.y - camSize.y * 0.5f);
            float camTop = camCenter.y + camSize.y * 0.5f;
            return camLeft > 1e-4f && camRight > 1e-4f && camBottom > 1e-4f && camTop > 1e-4f;
        }

        public static bool TryComputePassthroughFullBleedScale(Vector4 eyeFovRad, Vector2 camCenter, Vector2 camSize, out float scale)
        {
            scale = 1f;
            if (!IsValidPassthroughFrustum(camCenter, camSize)) return false;
            const float maxRad = Mathf.PI * 0.495f;
            if (!float.IsFinite(eyeFovRad.x) || !float.IsFinite(eyeFovRad.y) ||
                !float.IsFinite(eyeFovRad.z) || !float.IsFinite(eyeFovRad.w) ||
                eyeFovRad.x <= 1e-4f || eyeFovRad.x >= maxRad ||
                eyeFovRad.y <= 1e-4f || eyeFovRad.y >= maxRad ||
                eyeFovRad.z <= 1e-4f || eyeFovRad.z >= maxRad ||
                eyeFovRad.w <= 1e-4f || eyeFovRad.w >= maxRad)
                return false;

            float tanL = Mathf.Tan(eyeFovRad.x);
            float tanR = Mathf.Tan(eyeFovRad.y);
            float tanB = Mathf.Tan(eyeFovRad.z);
            float tanT = Mathf.Tan(eyeFovRad.w);

            float camLeft = -(camCenter.x - camSize.x * 0.5f);
            float camRight = camCenter.x + camSize.x * 0.5f;
            float camBottom = -(camCenter.y - camSize.y * 0.5f);
            float camTop = camCenter.y + camSize.y * 0.5f;

            float s = Mathf.Min(1f, Mathf.Min(
                Mathf.Min(camLeft / tanL, camRight / tanR),
                Mathf.Min(camBottom / tanB, camTop / tanT)));
            // Reject near-edge frusta whose isotropic fit falls below MinPassthroughFillScale:
            // never clamp upward, which would push eye corners past camLeft/Right/Bottom/Top.
            if (!float.IsFinite(s) || s < MinPassthroughFillScale) return false;
            scale = Mathf.Min(s, 1.0f);
            return true;
        }

        /// <summary>
        /// Computes the isotropic (zero-stretch) scale factor so that all four corners of the
        /// eye's Cardboard lens frustum lie strictly inside the physical ARCore camera frustum
        /// [center - size/2, center + size/2]. Rejects invalid/non-covering frusta safely (returns 1f).
        /// </summary>
        public static float ComputePassthroughFullBleedScale(Vector4 eyeFovRad, Vector2 camCenter, Vector2 camSize)
            => TryComputePassthroughFullBleedScale(eyeFovRad, camCenter, camSize, out var scale) ? scale : 1f;

        public static Matrix4x4 BuildScaledProjectionMatrix(Vector4 eyeFovRad, float isotropicScale, float near, float far)
        {
            if (!(near > 0f) || !(far > near) || !float.IsFinite(near) || !float.IsFinite(far))
                return Matrix4x4.identity;
            const float maxRad = Mathf.PI * 0.495f;
            float lRad = Mathf.Clamp(float.IsFinite(eyeFovRad.x) ? eyeFovRad.x : 0.7f, 1e-3f, maxRad);
            float rRad = Mathf.Clamp(float.IsFinite(eyeFovRad.y) ? eyeFovRad.y : 0.7f, 1e-3f, maxRad);
            float bRad = Mathf.Clamp(float.IsFinite(eyeFovRad.z) ? eyeFovRad.z : 0.7f, 1e-3f, maxRad);
            float tRad = Mathf.Clamp(float.IsFinite(eyeFovRad.w) ? eyeFovRad.w : 0.7f, 1e-3f, maxRad);
            float s = float.IsFinite(isotropicScale) ? Mathf.Clamp(isotropicScale, 1e-3f, 1.0f) : 1f;
            return Matrix4x4.Frustum(
                -Mathf.Tan(lRad) * s * near, Mathf.Tan(rRad) * s * near,
                -Mathf.Tan(bRad) * s * near, Mathf.Tan(tRad) * s * near,
                near, far);
        }

        public static bool TryEvaluateMonoPassthroughFit(
            float baseVerticalFovDeg,
            float aspect,
            Vector2 camCenter,
            Vector2 camSize,
            out float fitFovDeg,
            out float fillScale)
        {
            fitFovDeg = baseVerticalFovDeg;
            fillScale = 1f;
            if (!IsValidPassthroughFrustum(camCenter, camSize)) return false;
            if (!float.IsFinite(baseVerticalFovDeg) || baseVerticalFovDeg <= 1f || baseVerticalFovDeg >= 179f) return false;
            if (!float.IsFinite(aspect) || aspect <= 0.1f) return false;

            float camLeft = -(camCenter.x - camSize.x * 0.5f);
            float camRight = camCenter.x + camSize.x * 0.5f;
            float camBottom = -(camCenter.y - camSize.y * 0.5f);
            float camTop = camCenter.y + camSize.y * 0.5f;
            float safeHalfX = Mathf.Min(camLeft, camRight);
            float safeHalfY = Mathf.Min(camBottom, camTop);

            float baseTanV = Mathf.Tan(baseVerticalFovDeg * 0.5f * Mathf.Deg2Rad);
            float baseTanH = baseTanV * aspect;
            float s = Mathf.Min(1f, Mathf.Min(safeHalfY / baseTanV, safeHalfX / baseTanH));
            if (!float.IsFinite(s) || s < MinPassthroughFillScale) return false;

            float candidateFov = 2f * Mathf.Atan(baseTanV * s) * Mathf.Rad2Deg;
            // Never clamp upward past the physical camera frustum — report CoverageLimited instead.
            if (!float.IsFinite(candidateFov) || candidateFov < 25f) return false;

            fitFovDeg = Mathf.Min(candidateFov, baseVerticalFovDeg);
            fillScale = Mathf.Min(s, 1f);
            return true;
        }

        public void SetPassthroughFrustum(Vector2 camCenter, Vector2 camSize)
        {
            if (!IsValidPassthroughFrustum(camCenter, camSize))
            {
                m_HasPassthroughFrustum = false;
                m_PassthroughFrustumRejected = m_MonoEyes;
                ApplyEyeProjections();
                return;
            }
            if (m_HasPassthroughFrustum && !m_PassthroughFrustumRejected &&
                (m_PassthroughCenter - camCenter).sqrMagnitude < 1e-6f &&
                (m_PassthroughSize - camSize).sqrMagnitude < 1e-6f)
                return;
            m_HasPassthroughFrustum = true;
            m_PassthroughFrustumRejected = false;
            m_PassthroughCenter = camCenter;
            m_PassthroughSize = camSize;
            ApplyEyeProjections();
        }

        public void ClearPassthroughFrustum()
        {
            if (!m_HasPassthroughFrustum && !m_PassthroughFrustumRejected && CoverageStatus == PassthroughCoverageStatus.Inactive)
                return;
            m_HasPassthroughFrustum = false;
            m_PassthroughFrustumRejected = false;
            PassthroughFillScale = 1f;
            MeasuredCameraCoverageScale = 1f;
            CoverageStatus = PassthroughCoverageStatus.Inactive;
            ApplyEyeProjections();
        }

        void ApplyEyeProjections()
        {
            if (m_Lens == null) return;
            var prevStatus = CoverageStatus;

            if (m_Mono)
            {
                if (m_EyeCameras[0] != null)
                {
                    if (m_MonoEyes && m_HasPassthroughFrustum)
                    {
                        float aspect = Mathf.Max(0.25f, m_EyeCameras[0].aspect);
                        if (TryEvaluateMonoPassthroughFit(m_MonoFieldOfView, aspect, m_PassthroughCenter, m_PassthroughSize, out float fitFov, out float fillScale))
                        {
                            MeasuredCameraCoverageScale = fillScale;
                            if (m_AllowPassthroughProjectionZoom)
                            {
                                m_EyeCameras[0].fieldOfView = fitFov;
                                PassthroughFillScale = fillScale;
                                CoverageStatus = PassthroughCoverageStatus.FullBleed;
                            }
                            else
                            {
                                m_EyeCameras[0].fieldOfView = m_MonoFieldOfView;
                                PassthroughFillScale = 1f;
                                CoverageStatus = PassthroughCoverageStatus.FullBleed;
                            }
                        }
                        else
                        {
                            m_HasPassthroughFrustum = false;
                            m_PassthroughFrustumRejected = true;
                            m_EyeCameras[0].fieldOfView = m_MonoFieldOfView;
                            PassthroughFillScale = 1f;
                            MeasuredCameraCoverageScale = 1f;
                            CoverageStatus = PassthroughCoverageStatus.CoverageLimited;
                        }
                    }
                    else
                    {
                        m_EyeCameras[0].fieldOfView = m_MonoFieldOfView;
                        PassthroughFillScale = 1f;
                        MeasuredCameraCoverageScale = 1f;
                        CoverageStatus = m_MonoEyes && m_PassthroughFrustumRejected
                            ? PassthroughCoverageStatus.CoverageLimited
                            : PassthroughCoverageStatus.Inactive;
                    }
                }
                if (CoverageStatus == PassthroughCoverageStatus.CoverageLimited && prevStatus != PassthroughCoverageStatus.CoverageLimited)
                    Debug.LogWarning("[Stereo] Passthrough coverage limited (mono off-center/near-edge frustum) — using unscaled projection");
                return;
            }

            float measuredScale = 1f;
            bool validCameraFrustum = false;
            if (m_MonoEyes && m_HasPassthroughFrustum)
            {
                if (TryComputePassthroughFullBleedScale(m_Lens.GetFieldOfView(Eye.Left), m_PassthroughCenter, m_PassthroughSize, out float leftScale) &&
                    TryComputePassthroughFullBleedScale(m_Lens.GetFieldOfView(Eye.Right), m_PassthroughCenter, m_PassthroughSize, out float rightScale))
                {
                    measuredScale = Mathf.Min(leftScale, rightScale);
                    validCameraFrustum = true;
                }
                else
                {
                    m_HasPassthroughFrustum = false;
                    m_PassthroughFrustumRejected = true;
                    measuredScale = 1f;
                }
            }

            MeasuredCameraCoverageScale = validCameraFrustum ? measuredScale : 1f;
            // V25.3 CRITICAL OPTICS FIX:
            // Do NOT zoom/narrow eye projection matrices by measuredScale (e.g. fill=0.47 -> 2.13x magnification & convex bulge)!
            // Keep eye projection matrices locked 1:1 to LensDistortion.GetProjectionMatrix so the compositor's
            // inverse-distortion mesh matches the projection 1:1 (straight lines stay straight, UI stays natural 1x scale).
            bool zoomProjection = validCameraFrustum && m_AllowPassthroughProjectionZoom;
            for (int i = 0; i < 2; i++)
            {
                if (m_EyeCameras[i] == null) continue;
                var eye = (Eye)i;
                m_EyeCameras[i].projectionMatrix = zoomProjection
                    ? BuildScaledProjectionMatrix(m_Lens.GetFieldOfView(eye), measuredScale, m_NearClip, m_FarClip)
                    : m_Lens.GetProjectionMatrix(eye, m_NearClip, m_FarClip);
            }
            PassthroughFillScale = zoomProjection ? measuredScale : 1f;
            CoverageStatus = validCameraFrustum
                ? PassthroughCoverageStatus.FullBleed
                : (m_MonoEyes && m_PassthroughFrustumRejected
                    ? PassthroughCoverageStatus.CoverageLimited
                    : PassthroughCoverageStatus.Inactive);
            if (CoverageStatus == PassthroughCoverageStatus.CoverageLimited && prevStatus != PassthroughCoverageStatus.CoverageLimited)
                Debug.LogWarning("[Stereo] Passthrough coverage limited (stereo near-edge/invalid frustum) — using unscaled 1:1 lens projection");
        }

        // Each eye at its lens offset, or both at the point between them while MonoEyes.
        // Also clears each eye to pure black and fits projection isotropically inside the real
        // ARCore camera frustum while passthrough is active so no grey/black bars appear.
        void PlaceEyes()
        {
            var together = (m_EyeOffsets[0] + m_EyeOffsets[1]) / 2f;
            var bg = EffectiveBackgroundColor(m_MonoEyes, m_BackgroundColor);
            for (var i = 0; i < 2; i++)
            {
                if (m_EyeCameras[i] != null)
                {
                    m_EyeCameras[i].transform.localPosition = m_MonoEyes ? together : m_EyeOffsets[i];
                    m_EyeCameras[i].backgroundColor = bg;
                }
            }
            ApplyEyeProjections();
        }

        void CreateCompositor(Vector2 screenSize)
        {
            m_Compositor = new GameObject("Distortion Compositor") { layer = CompositorLayer };
            var compositorCamera = m_Compositor.AddComponent<Camera>();
            compositorCamera.stereoTargetEye = StereoTargetEyeMask.None;
            compositorCamera.clearFlags = CameraClearFlags.SolidColor;
            compositorCamera.backgroundColor = Color.black;
            compositorCamera.cullingMask = 1 << CompositorLayer;
            compositorCamera.orthographic = true;
            compositorCamera.nearClipPlane = 0.01f;
            compositorCamera.farClipPlane = 10f;
            compositorCamera.allowHDR = false;
            compositorCamera.allowMSAA = false;
            compositorCamera.depth = 0;

            for (var i = 0; i < 2; i++)
            {
                var eye = (Eye)i;
                m_Meshes[i] = m_Lens.CreateDistortionMesh(eye);
                m_Materials[i] = new Material(m_DistortionShader)
                {
                    name = $"{eye} Distortion",
                    mainTexture = m_EyeTextures[i],
                };
                AddCompositorMesh($"{eye} Distortion Mesh", m_Meshes[i], m_Materials[i]);
            }

            if (m_AlignmentMarker)
                CreateAlignmentMarker(screenSize);
        }

        // A solid line through the same shader, drawn after the eye images so it covers their edges.
        void CreateAlignmentMarker(Vector2 screenSize)
        {
            m_MarkerMesh = AlignmentMarker.CreateMesh(new Vector2Int(Screen.width, Screen.height), screenSize);
            m_MarkerTexture = new Texture2D(1, 1) { name = "Alignment Marker" };
            m_MarkerTexture.SetPixel(0, 0, AlignmentMarker.DefaultColor);
            m_MarkerTexture.Apply();
            m_MarkerMaterial = new Material(m_DistortionShader)
            {
                name = "Alignment Marker",
                mainTexture = m_MarkerTexture,
                renderQueue = (int)RenderQueue.Overlay + 1,
            };
            AddCompositorMesh("Alignment Marker", m_MarkerMesh, m_MarkerMaterial);
        }

        void AddCompositorMesh(string name, Mesh mesh, Material material)
        {
            // The shader places vertices on the screen itself, so the transform is irrelevant;
            // huge bounds keep the renderer from being culled.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            var meshObject = new GameObject(name) { layer = CompositorLayer };
            meshObject.transform.SetParent(m_Compositor.transform, false);
            meshObject.transform.localPosition = Vector3.forward;
            meshObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = meshObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
        }

        static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        void Teardown()
        {
            for (var i = 0; i < 2; i++)
            {
                if (m_EyeCameras[i] != null)
                {
                    m_EyeCameras[i].enabled = false;
                    m_EyeCameras[i].targetTexture = null;
                    SafeDestroy(m_EyeCameras[i].gameObject);
                }
                if (m_Materials[i] != null)
                {
                    m_Materials[i].mainTexture = null;
                    SafeDestroy(m_Materials[i]);
                }
                if (m_EyeTextures[i] != null)
                {
                    if (RenderTexture.active == m_EyeTextures[i]) RenderTexture.active = null;
                    m_EyeTextures[i].Release();
                    SafeDestroy(m_EyeTextures[i]);
                }
                if (m_Meshes[i] != null)
                    SafeDestroy(m_Meshes[i]);
                m_EyeCameras[i] = null;
                m_EyeTextures[i] = null;
                m_Meshes[i] = null;
                m_Materials[i] = null;
            }

            if (m_MarkerMesh != null)
                SafeDestroy(m_MarkerMesh);
            if (m_MarkerMaterial != null)
                SafeDestroy(m_MarkerMaterial);
            if (m_MarkerTexture != null)
                SafeDestroy(m_MarkerTexture);
            m_MarkerMesh = null;
            m_MarkerMaterial = null;
            m_MarkerTexture = null;

            if (m_Compositor != null)
            {
                m_Compositor.SetActive(false);
                SafeDestroy(m_Compositor);
            }
            m_Compositor = null;
        }
    }
}
