using System;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using CardboardXR.UI;
using UnityEngine.XR.ARFoundation;

namespace CardboardXR.Stereo
{
    // Camera passthrough in the viewer. Each new ARCore camera image is drawn with ARCore's own
    // background material into a texture, with its display transform widened so the texture holds
    // the whole camera image instead of the screen-shaped crop ARCore shows. A screen quad in front
    // of the AR camera shows it to both eyes at the angle the camera saw it, so the room appears at
    // true scale. The AR camera's pose driver moves it only with each new ARCore pose, which comes
    // with each new image, so the picture stays fixed to the room as the head turns and only its
    // edges trail. The camera sees less than a Cardboard eye, so the image is a window with a dark
    // border. Passthrough needs 6DoF, since ARCore must run, and hides the virtual environment (every
    // VirtualEnvironment, in whichever scene).
    // Switching to 3DoF turns it off until 6DoF is back. The "passthrough" launch option (1) starts
    // with it on. While it's on, the eyes move onto the camera (HeadPoseFusion.EyesAtCamera), so the
    // image is seen from where it was taken. The image is flat, so things in it only line up in both
    // eyes at its own distance; FocusDistance moves it to what the user is looking at, such as a
    // tracked hand. Anything else drawn keeps its own depth and fights that flat image, which is seen
    // as doubling, so while passthrough is on the rig's eyes move together (StereoRig.MonoEyes) and
    // the whole view becomes one flat, self-consistent window. In the single phone view the view also
    // takes the AR camera's pose itself, as an ordinary AR app does: the image then sits still on the
    // screen, at the price of the image's delay, which only matters in a viewer.
    public class PassthroughController : MonoBehaviour
    {
        static readonly int k_DisplayTransformId = Shader.PropertyToID("_UnityDisplayTransform");
        // The nearest the image comes, in meters.
        const float k_MinDistance = 0.2f;
        // How quickly the image follows a change of focus: most of the way in this many seconds.
        const float k_FocusSeconds = 0.25f;

        [SerializeField] HeadPoseFusion m_Fusion;
        [Tooltip("The stereo rig: its eyes move together while passthrough is on, so nothing drawn has " +
                 "a depth the one flat image can't match.")]
        [SerializeField] StereoRig m_Rig;
        [Tooltip("The AR camera. Its ARCameraManager supplies the images and its TrackedPoseDriver places the screen.")]
        [SerializeField] Camera m_ArCamera;
        [Tooltip("A unit quad, a child of the AR camera, that shows the camera image.")]
        [SerializeField] Renderer m_Screen;
        [Tooltip("The panel's toggle, shown selected while passthrough is on.")]
        [SerializeField] M3Button m_Toggle;
        [Tooltip("How far in front of the camera the image is shown without a focus. It's one flat image, so everything in it appears at this depth.")]
        [SerializeField] float m_Distance = 2f;
        [Tooltip("Height of the passthrough texture in pixels; its width follows the camera image's shape.")]
        [SerializeField] int m_TextureHeight = 720;

        ARCameraManager m_CameraManager;
        TrackedPoseDriver m_PoseDriver;
        Material m_CameraMaterial;
        Mesh m_Quad;
        CommandBuffer m_Commands;
        RenderTexture m_Texture;
        bool m_On;
        // 3DoF turned passthrough off, so it comes back with 6DoF.
        bool m_ResumeWithSixDof;
        // ArDebugView drives the AR camera itself.
        bool m_ArViewActive;
        // The image's frustum at unit distance, in the AR camera's x and y, once an image arrived.
        Vector2 m_FrustumCenter;
        Vector2 m_FrustumSize;
        bool m_HasImage;
        float? m_FocusDistance;
        float m_ShownDistance;

        public Camera SharedCamera => m_ArCamera;
        bool rgb;
        Transform savedParent;
        Vector3 savedPos,savedScale;
        Quaternion savedRotation;
        public bool Rendered => hasDisplayedFrame && m_Texture && m_Texture.IsCreated() && m_Screen && m_Screen.enabled && m_Screen.gameObject.activeInHierarchy;
        public int RenderCount { get; private set; }
        public string RenderReason {get;private set;}="OFF";
        public bool IsOn => m_On;
        public void HideExpiredRgb()
        {
            if(!rgb || !m_HasImage)return;
            m_HasImage=hasDisplayedFrame=false;
            SetBackgroundDisplayVisible(BackgroundDisplayVisible);
        }
        public void BeginRgb()
        {
            if (m_On || !m_Screen || !m_Fusion) return;
            var t = m_Screen.transform;
            savedParent=t.parent; savedPos=t.localPosition; savedScale=t.localScale; savedRotation=t.localRotation;
            t.SetParent(m_Fusion.transform,false);
            m_LastImageStamp=-1; m_On=rgb=true; RenderCount=0; RenderReason="RGB_WAIT";
            m_HasImage=hasDisplayedFrame=false;
            SetBackgroundDisplayVisible(BackgroundDisplayVisible);
        }
        public void PresentRgb(Texture2D frame,Vector2 span,long stamp)
        {
            if (!rgb || stamp<=m_LastImageStamp) return;
            float aspect=span.x/span.y;
            if (!frame || !m_Screen || !m_Screen.sharedMaterial || span.x<=0 || span.y<=0 ||
                !float.IsFinite(aspect) || aspect<.2f || aspect>5f)
            { RenderReason="RGB_INVALID"; HideExpiredRgb(); return; }
            bool refresh=!m_HasImage || (!hasDisplayedFrame && BackgroundDisplayVisible);
            try
            {
                EnsureTexture(aspect);
                if(!m_Texture || !m_Texture.IsCreated() || m_Screen.sharedMaterial.mainTexture!=m_Texture)
                { RenderReason="RGB_TARGET_FAILED"; HideExpiredRgb(); return; }
                if(BackgroundDisplayVisible)
                {
                    Graphics.Blit(frame,m_Texture,new Vector2(1,-1),Vector2.up);
                    hasDisplayedFrame=true;
                    RenderCount++;
                }
            }
            catch(System.Exception ex)
            { RenderReason="RGB_BLIT_"+ex.GetType().Name; HideExpiredRgb(); return; }
            m_LastImageStamp=stamp; m_LastImageAt=Time.unscaledTime;
            m_FrustumSize=span; m_FrustumCenter=Vector2.zero;
            m_HasImage=true;
            if(m_Rig)m_Rig.SetPassthroughFrustum(m_FrustumCenter,span);
            RenderReason=BackgroundDisplayVisible?"RGB_BLIT":"HIDDEN";
            if(refresh)SetBackgroundDisplayVisible(BackgroundDisplayVisible);
        }
        bool sourceVerified, hasDisplayedFrame, calibratedPreview;
        void OnPreviewFrame(ARCameraFrameEventArgs args)
        {
            calibratedPreview=true;
            OnCameraFrame(args);
        }
        public void SetSourceVerified(bool value,bool previewOnly=false)
        {
            if (sourceVerified == value && previewOnly==calibratedPreview) return;
            calibratedPreview=previewOnly;
            sourceVerified = value;
            if (!value && !previewOnly) m_HasImage = hasDisplayedFrame = false;
            SetBackgroundDisplayVisible(BackgroundDisplayVisible);
        }
        public bool BackgroundDisplayVisible { get; private set; } = true;
        public bool HasCameraImage => m_On && m_HasImage;
        public bool HasRecentCameraImage => HasCameraImage && m_LastImageStamp > 0 && Time.unscaledTime - m_LastImageAt < 1f;
        public float HorizontalFovDegrees => m_HasImage && m_FrustumSize.x > 0f ? 2f * Mathf.Atan(m_FrustumSize.x * 0.5f) * Mathf.Rad2Deg : 0f;
        public float VerticalFovDegrees => m_HasImage && m_FrustumSize.y > 0f ? 2f * Mathf.Atan(m_FrustumSize.y * 0.5f) * Mathf.Rad2Deg : 0f;
        public Vector2Int TextureResolution => m_Texture != null ? new Vector2Int(m_Texture.width, m_Texture.height) : Vector2Int.zero;
        float m_LastImageAt;
        long m_LastImageStamp = -1;

        // Where the image should be, in meters from the camera, or null for m_Distance. It eases there.
        public float? FocusDistance
        {
            get => m_FocusDistance;
            set
            {
                if (value.HasValue != m_FocusDistance.HasValue && m_On)
                    Debug.Log(value.HasValue ? $"[Passthrough] Focus at {value.Value:F2} m" : $"[Passthrough] Focus back at {m_Distance:F1} m");
                m_FocusDistance = value;
            }
        }

        void Awake()
        {
            if (m_ArCamera != null)
            {
                m_CameraManager = m_ArCamera.GetComponent<ARCameraManager>();
                m_PoseDriver = m_ArCamera.GetComponent<TrackedPoseDriver>();
            }
            m_ShownDistance = m_Distance;
        }

        // After the other components' OnEnable, so the mode set here sticks.
        void Start()
        {
            m_ArViewActive = LaunchOptions.GetInt("arView", 0) != 0;
            if (LaunchOptions.GetInt("passthrough", 0) != 0)
                SetPassthrough(true);
        }

        void OnDestroy()
        {
            if (m_On && m_Fusion && m_Fusion.ArPose)
                {m_Fusion.ArPose.VerifiedFrame -= OnCameraFrame; m_Fusion.ArPose.PreviewFrame -= OnPreviewFrame;}
            if (m_Texture != null)
            {
                m_Texture.Release();
                Destroy(m_Texture);
            }
            if (m_CameraMaterial != null)
                Destroy(m_CameraMaterial);
            if (m_Quad != null)
                Destroy(m_Quad);
            m_Commands?.Release();
        }

        public Action<bool> UserToggleOverride;

        public void Toggle()
        {
            if (m_On)
            {
                // V25.3: Toggling background display while the shared 1x ARCore session is active
                // switches visual passthrough vs virtual background WITHOUT stopping ARCameraManager
                // or interrupting H09 two-hand tracking / 6DoF anchors!
                ToggleBackgroundDisplay();
                return;
            }
            if (UserToggleOverride != null)
            {
                UserToggleOverride(true);
                return;
            }
            Choose(true);
        }

        public void ToggleBackgroundDisplay() => SetBackgroundDisplayVisible(!BackgroundDisplayVisible);

        public void SetBackgroundDisplayVisible(bool visible)
        {
            BackgroundDisplayVisible = visible;
            bool showFeed = (rgb || calibratedPreview || sourceVerified) && m_On && m_HasImage && BackgroundDisplayVisible;
            if (!visible) hasDisplayedFrame = false;
            showFeed &= hasDisplayedFrame;
            if (m_Screen != null) m_Screen.enabled = showFeed;
            VirtualEnvironment.SetAllHidden(showFeed);
            if (m_Fusion != null) m_Fusion.EyesAtCamera = m_On && BackgroundDisplayVisible;
            if (m_Rig != null) m_Rig.MonoEyes = m_On && BackgroundDisplayVisible;
            if (m_Toggle != null) m_Toggle.Selected = m_On && BackgroundDisplayVisible;
        }

        // Turns it on or off as the user's own choice, so 3DoF turning it off doesn't bring it back
        // with 6DoF later.
        public void Choose(bool on)
        {
            m_ResumeWithSixDof = false;
            SetPassthrough(on);
        }

        public void SetPassthrough(bool on)
        {
            if (m_ArViewActive || on == m_On)
                return;

            if (rgb && !on)
            {
                rgb=false;
                var t=m_Screen.transform;
                t.SetParent(savedParent,false); t.localPosition=savedPos; t.localScale=savedScale; t.localRotation=savedRotation;
            }
            m_On = on;
            if (!on) calibratedPreview = sourceVerified = hasDisplayedFrame = false;
            if (on) BackgroundDisplayVisible = true;
            m_HasImage = false; RenderCount=0; RenderReason=on?"AR_WAIT":"OFF";
            m_LastImageStamp = -1;
            if (on)
            {
                if (m_Fusion != null) m_Fusion.SetMode(HeadPoseFusion.Mode.SixDof);
                if (m_Fusion && m_Fusion.ArPose) {m_Fusion.ArPose.VerifiedFrame += OnCameraFrame; m_Fusion.ArPose.PreviewFrame += OnPreviewFrame;}
            }
            else
            {
                if (m_Fusion && m_Fusion.ArPose) {m_Fusion.ArPose.VerifiedFrame -= OnCameraFrame; m_Fusion.ArPose.PreviewFrame -= OnPreviewFrame;}
            }

            if (m_PoseDriver != null) m_PoseDriver.enabled = on;
            if (m_Fusion != null) m_Fusion.EyesAtCamera = on && BackgroundDisplayVisible;
            if (m_Rig != null)
            {
                m_Rig.MonoEyes = on && BackgroundDisplayVisible;
                if (!on) m_Rig.ClearPassthroughFrustum();
            }
            // Shown once the first image has arrived.
            if (m_Screen != null) m_Screen.enabled = sourceVerified && on && m_HasImage && BackgroundDisplayVisible;
            if (!on) VirtualEnvironment.SetAllHidden(false);
            if (m_Toggle != null)
                m_Toggle.Selected = on && BackgroundDisplayVisible;
            Debug.Log(on ? "[Passthrough] On" : "[Passthrough] Off");
        }

        void OnCameraFrame(ARCameraFrameEventArgs args)
        {
            if (!m_On || !m_CameraManager) return;
#if !UNITY_ANDROID || UNITY_EDITOR
            SetSourceVerified(true);
#endif
            var source = m_CameraManager.cameraMaterial;
            if (!m_Screen) { RenderReason="SCREEN_MISSING"; return; }
            if (source == null || !source.shader || !source.shader.isSupported) { RenderReason="MATERIAL_INVALID"; return; }
            if (args.textures == null || args.textures.Count == 0) { RenderReason="GPU_TEXTURE_MISSING"; return; }
            if (args.propertyNameIds == null || args.propertyNameIds.Count != args.textures.Count)
                { RenderReason="GPU_BINDINGS_INVALID"; return; }
            for (int i=0;i<args.textures.Count;i++)
                if (!args.textures[i]) { RenderReason="GPU_TEXTURE_NULL"; return; }
            if (!args.displayMatrix.HasValue) { RenderReason="DISPLAY_MATRIX_PENDING"; return; }
            if (!args.projectionMatrix.HasValue) { RenderReason="PROJECTION_PENDING"; return; }
            var p=args.projectionMatrix.Value;
            if(!float.IsFinite(p.m00) || !float.IsFinite(p.m11) || !float.IsFinite(p.m02) ||
                !float.IsFinite(p.m12) || p.m00<=0 || p.m11<=0)
                { RenderReason="PROJECTION_INVALID"; return; }
            // Always the whole camera image, in both views. Mono once cropped it to ARCore's
            // screen-shaped rectangle so it filled the screen, as an ordinary AR app does, but seeing
            // everything the camera saw was better even at the price of a border around it.
            if (!TryWidenDisplayTransform(args.displayMatrix.Value, out var widened, out var min, out var max))
                { RenderReason="DISPLAY_TRANSFORM_INVALID"; return; }

            if (m_CameraMaterial == null)
            {
                m_CameraMaterial = new Material(source) { name = "Passthrough Camera" };
                EnableRenderPipelineKeyword();
            }
            for (var i = 0; i < args.textures.Count; i++)
                m_CameraMaterial.SetTexture(args.propertyNameIds[i], args.textures[i]);
            m_CameraMaterial.SetMatrix(k_DisplayTransformId, widened);

            var size = max - min;
            float aspect = Screen.width * size.x / (Screen.height * size.y);
            if(!float.IsFinite(aspect) || aspect<.2f || aspect>5f) { RenderReason="ASPECT_INVALID"; return; }
            EnsureTexture(aspect);
            if(!m_Texture || !m_Texture.IsCreated()) { RenderReason="RENDER_TARGET_FAILED"; return; }
            RenderReason=BackgroundDisplayVisible?"AR_DRAW":"HIDDEN";
            // CPU frames and exposure timing continue while the background is hidden.
            if (BackgroundDisplayVisible)
            {
                DrawCameraImage(); RenderCount++;
                if (!hasDisplayedFrame)
                {
                    hasDisplayedFrame = true;
                    if (m_HasImage) SetBackgroundDisplayVisible(true);
                }
            }
            CameraClock.AdvanceFrame(args.timestampNs, Time.unscaledTime, ref m_LastImageStamp, ref m_LastImageAt);

            // Screen UV maps to NDC as 2uv - 1, which ARCore's projection maps to camera space at unit
            // distance as (ndc + p02) / p00 across and (ndc + p12) / p11 up.
            var projection = args.projectionMatrix.Value;
            m_FrustumSize = new Vector2(2f * size.x / projection.m00, 2f * size.y / projection.m11);
            m_FrustumCenter = new Vector2(
                (min.x + max.x - 1f + projection.m02) / projection.m00,
                (min.y + max.y - 1f + projection.m12) / projection.m11);
            if (m_On && m_Rig != null)
                m_Rig.SetPassthroughFrustum(m_FrustumCenter, m_FrustumSize);
            if (m_HasImage)
                return;

            m_HasImage = true;
            bool showFeed = (sourceVerified || calibratedPreview) && m_On && BackgroundDisplayVisible;
            if (m_On) VirtualEnvironment.SetAllHidden(showFeed);
            if (m_Screen != null) m_Screen.enabled = showFeed;
            Debug.Log($"[Passthrough] Camera image {m_Texture.width}x{m_Texture.height}, " +
                      $"physical FOV {HorizontalFovDegrees:F1} x {VerticalFovDegrees:F1} deg, " +
                      $"coverage {(m_Rig != null ? m_Rig.CoverageStatus.ToString() : "Unknown")}, " +
                      $"isotropic scale {(m_Rig != null ? m_Rig.PassthroughFillScale : 1f):F3}");
            // Avoid a synchronous GPU readback on first camera frame.
        }

        // ARCore's background shader maps screen UV to camera-texture UV as
        // tex = u * (m00, m01) + v * (m10, m11) + (m20, m21), and only screen UV 0 to 1 is drawn: a
        // crop of the camera image shaped like the screen. This finds the screen-UV rectangle the
        // whole texture covers, from min to max, and widens the transform so that screen UV 0 to 1
        // covers all of it.
        public static bool TryWidenDisplayTransform(Matrix4x4 display, out Matrix4x4 widened, out Vector2 min, out Vector2 max)
        {
            widened = display;
            min = max = Vector2.zero;
            var c0 = new Vector2(display.m00, display.m01);
            var c1 = new Vector2(display.m10, display.m11);
            var c2 = new Vector2(display.m20, display.m21);
            var determinant = c0.x * c1.y - c1.x * c0.y;
            if (Mathf.Abs(determinant) < 1e-6f)
                return false;

            Vector2 ScreenUv(Vector2 texture)
            {
                var t = texture - c2;
                return new Vector2((c1.y * t.x - c1.x * t.y) / determinant, (c0.x * t.y - c0.y * t.x) / determinant);
            }

            var a = ScreenUv(new Vector2(0f, 0f));
            var b = ScreenUv(new Vector2(1f, 0f));
            var c = ScreenUv(new Vector2(0f, 1f));
            var d = ScreenUv(new Vector2(1f, 1f));
            min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
            max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
            var size = max - min;
            widened.m00 = c0.x * size.x;
            widened.m01 = c0.y * size.x;
            widened.m10 = c1.x * size.y;
            widened.m11 = c1.y * size.y;
            var offset = min.x * c0 + min.y * c1 + c2;
            widened.m20 = offset.x;
            widened.m21 = offset.y;
            return true;
        }

        // A one/two pixel metadata fluctuation must not allocate a new GPU target each frame.
        // Only sample resolution is stabilized; the calibrated frustum is still updated normally.
        public static bool CanReuseCameraTexture(int oldWidth,int oldHeight,int width,int height) =>
            oldHeight==height && oldWidth>=16 && width>=16 && Mathf.Abs(oldWidth-width)<=2;

        void EnsureTexture(float aspect)
        {
            var height = Mathf.Max(16, m_TextureHeight);
            var width = Mathf.Max(16, Mathf.RoundToInt(height * aspect));
            if (m_Texture != null && CanReuseCameraTexture(m_Texture.width, m_Texture.height, width, height) &&
                m_Texture.IsCreated())
            {
                if (m_Screen.sharedMaterial.mainTexture != m_Texture)
                    m_Screen.material.mainTexture = m_Texture;
                return;
            }
            if (m_Texture != null)
            {
                if (m_Screen != null && m_Screen.material != null && m_Screen.material.mainTexture == m_Texture)
                    m_Screen.material.mainTexture = null;
                if (RenderTexture.active == m_Texture) RenderTexture.active = null;
                m_Texture.Release();
                Destroy(m_Texture);
            }
            m_Texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "Passthrough",
                useMipMap = false,
                autoGenerateMips = false,
            };
            if(!m_Texture.Create() || !m_Texture.IsCreated())return;
            var prev = RenderTexture.active;
            RenderTexture.active = m_Texture;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = prev;
            m_Screen.material.mainTexture = m_Texture;
        }

        // Reads one pixel back from the middle of the passthrough texture, once. A black quad in the
        // viewer has two quite different causes, and the frame rate and logs look identical for both:
        // either the camera image never reaches this texture, or it does and the screen that shows it
        // is what fails. This says which half of the pipeline to look at.
        Color SampleTextureCentre()
        {
            var previous = RenderTexture.active;
            var probe = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = m_Texture;
                probe.ReadPixels(new Rect(m_Texture.width / 2f, m_Texture.height / 2f, 1f, 1f), 0, 0);
                probe.Apply();
                return probe.GetPixel(0, 0);
            }
            finally
            {
                RenderTexture.active = previous;
                Destroy(probe);
            }
        }

        // ARKit ships one background shader for both render pipelines and chooses between them with a
        // keyword. Without it the shader takes its built-in-pipeline branch, which draws black in a
        // URP project: the image arrives, the draw succeeds, and nothing reports a failure. AR
        // Foundation sets this on its own background renderer feature, which we bypass by drawing the
        // camera image ourselves. ARCore needs nothing here, because it ships a shader per pipeline,
        // so this asks the shader whether it has the keyword rather than assuming a platform.
        void EnableRenderPipelineKeyword()
        {
            if (GraphicsSettings.currentRenderPipeline == null)
                return;

            // Looked up rather than constructed: constructing one the shader lacks, as ARCore's does,
            // logs an error on Android.
            var keyword = m_CameraMaterial.shader.keywordSpace.FindKeyword("ARKIT_BACKGROUND_URP");
            if (keyword.isValid)
                m_CameraMaterial.EnableKeyword(keyword);
        }

        // What the provider actually handed us, logged once. The two platforms differ here more than
        // anywhere else: ARCore gives one RGB texture, ARKit two (luma and chroma) that its own shader
        // converts, and a variant of that shader that didn't survive into the build draws black
        // without failing. Shader, keywords and textures together say which of those is the case.
        void LogCameraMaterial(ARCameraFrameEventArgs args)
        {
            var shader = m_CameraMaterial.shader;
            var keywords = m_CameraMaterial.shaderKeywords;
            var textures = new string[args.textures.Count];
            for (var i = 0; i < args.textures.Count; i++)
            {
                var texture = args.textures[i];
                textures[i] = texture == null
                    ? "null"
                    : $"{texture.width}x{texture.height} {texture.graphicsFormat}";
            }

            Debug.Log($"[Passthrough] Shader {shader.name}, supported {shader.isSupported}, " +
                      $"passes {m_CameraMaterial.passCount}, " +
                      $"keywords {(keywords.Length == 0 ? "none" : string.Join(" ", keywords))}, " +
                      $"{args.textures.Count} textures: {string.Join(", ", textures)}");
            Debug.Log($"[Passthrough] Texture centre reads {SampleTextureCentre()}, " +
                      $"display transform {m_CameraMaterial.GetMatrix(k_DisplayTransformId).GetRow(0)} " +
                      $"{m_CameraMaterial.GetMatrix(k_DisplayTransformId).GetRow(1)}");
        }

        // Draws the camera image into the texture the way ARCameraBackground draws the screen: a unit
        // quad through an orthographic projection.
        void DrawCameraImage()
        {
            if (m_Quad == null)
                m_Quad = CreateUnitQuad();
            m_Commands ??= new CommandBuffer { name = "Passthrough Camera Image" };
            m_Commands.Clear();
            m_Commands.SetRenderTarget(m_Texture);
            // V25.3 CRITICAL FLICKER FIX: Clear DEPTH ONLY (clearColor: false) so transient frame / tile-load
            // steps NEVER flash m_Texture to solid black between alternating frames!
            m_Commands.ClearRenderTarget(clearDepth: true, clearColor: false, Color.black);
            m_Commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(0f, 1f, 0f, 1f, -0.1f, 9.9f));
            m_Commands.DrawMesh(m_Quad, Matrix4x4.identity, m_CameraMaterial);
            Graphics.ExecuteCommandBuffer(m_Commands);
        }

        static Mesh CreateUnitQuad()
        {
            var mesh = new Mesh { name = "Passthrough Quad" };
            mesh.SetVertices(new[]
            {
                new Vector3(0f, 0f, 0.1f), new Vector3(0f, 1f, 0.1f), new Vector3(1f, 1f, 0.1f), new Vector3(1f, 0f, 0.1f),
            });
            mesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            return mesh;
        }

        public static bool ShouldFollowCameraPose(bool rgb, bool on, bool mono, bool backgroundVisible)
            => !rgb && on && (mono || backgroundVisible);

        void LateUpdate()
        {
            // In AR passthrough both presentations use the camera pose, the one the image was taken
            // from, so the image sits still on the screen instead of shaking between the fused head
            // pose and each frame's (HeadPoseFusion.FollowPose). Hidden stereo/VR retains fused pose.
            var follow = m_Rig != null && m_ArCamera != null && ShouldFollowCameraPose(rgb, m_On, m_Rig.IsMono, BackgroundDisplayVisible) ? m_ArCamera.transform : null;
            if (m_Fusion.FollowPose != follow)
            {
                m_Fusion.FollowPose = follow;
                Debug.Log(follow != null ? "[Passthrough] AR display follows the camera pose" :
                    "[Passthrough] The view follows the fused head pose");
            }
            var sixDof = m_Fusion.CurrentMode == HeadPoseFusion.Mode.SixDof;
            if (!m_On)
            {
                if (m_ResumeWithSixDof && sixDof)
                {
                    m_ResumeWithSixDof = false;
                    SetPassthrough(true);
                }
                return;
            }
            // Switching to 3DoF turns ARCore, and so the camera, off.
            if (!sixDof && !rgb)
            {
                SetPassthrough(false);
                m_ResumeWithSixDof = true;
                return;
            }
            if(!rgb && m_HasImage && Time.unscaledTime-m_LastImageAt>1f)
            {
                m_HasImage=hasDisplayedFrame=false;
                SetBackgroundDisplayVisible(BackgroundDisplayVisible);
            }
            if (!m_HasImage)
                return;

            // Eased in proportion, so moving from 2 m to 0.3 m takes as long as 0.3 m to 0.045 m would.
            var target = Mathf.Clamp(m_FocusDistance ?? m_Distance, k_MinDistance, m_Distance);
            var step = 1f - Mathf.Exp(-Time.unscaledDeltaTime / k_FocusSeconds);
            m_ShownDistance = Mathf.Exp(Mathf.Lerp(Mathf.Log(m_ShownDistance), Mathf.Log(target), step));
            var d = m_ShownDistance;
            var screen = m_Screen.transform;
            screen.SetLocalPositionAndRotation(new Vector3(m_FrustumCenter.x * d, m_FrustumCenter.y * d, d), Quaternion.identity);
            screen.localScale = new Vector3(m_FrustumSize.x * d, m_FrustumSize.y * d, 1f);
        }
    }
}
