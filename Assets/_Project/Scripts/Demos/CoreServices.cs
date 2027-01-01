using CardboardXR.Hands;
using CardboardXR.Interaction;
using CardboardXR.Stereo;
using UnityEngine;

namespace CardboardXR.Demos
{
    // The Core scene's shared pieces, for demo scenes to reach: a reference saved in one scene can't
    // point into another, so a demo finds them here. Lives in the Core scene, which never unloads.
    public class CoreServices : MonoBehaviour
    {
        [SerializeField] HeadPoseFusion m_Fusion;
        [SerializeField] StereoRig m_Rig;
        [SerializeField] PassthroughController m_Passthrough;
        [SerializeField] RoomBoundary m_Boundary;
        [SerializeField] AnchorPlacer m_Placer;
        [SerializeField] GazePointer m_Gaze;
        [SerializeField] HandTracker m_HandTracker;
        [Tooltip("Runs pinch-to-click in 3DoF (see PinchSensor), and holds the user's switch for it.")]
        [SerializeField] PinchInput m_PinchInput;
        [SerializeField] HandInteractorRig m_HandRig;
        [SerializeField] DemoManager m_Demos;
        [Tooltip("The app's settings panel, summoned by looking at a palm and pinching.")]
        [SerializeField] SettingsSummoner m_Settings;

        public static CoreServices Instance { get; private set; }

        public HeadPoseFusion Fusion => m_Fusion;
        public StereoRig Rig => m_Rig;
        public PassthroughController Passthrough => m_Passthrough;
        public RoomBoundary Boundary => m_Boundary;
        public AnchorPlacer Placer => m_Placer;
        public GazePointer Gaze => m_Gaze;
        public HandTracker HandTracker => m_HandTracker;
        public PinchInput PinchInput => m_PinchInput;
        // Hand grabbing and pinch clicks in 6DoF; a demo takes pinches through PinchRouter.Handler.
        public HandInteractorRig HandRig => m_HandRig;
        public DemoManager Demos => m_Demos;
        public SettingsSummoner Settings => m_Settings;
        // The head: where the user is and which way they look.
        public Transform Head => m_Fusion.transform;

        public I10HandHost HandsI10 { get; private set; }
        public int TrackingGeneration => m_Fusion ? m_Fusion.TrackingGeneration : 0;
        public int AnchorGeneration => m_Placer ? m_Placer.AnchorGeneration : 0;

        public bool TryGetFramePose(long exposureNs, out FramePose frame)
        {
            frame = default;
            return CameraMode && CameraMode.ArMainVerified && m_Fusion &&
                m_Fusion.TryGetFramePose(exposureNs, out frame);
        }

        public bool IsFramePoseCurrent(FramePose frame) => CameraMode && CameraMode.ArMainVerified &&
            m_Fusion && m_Fusion.IsFramePoseCurrent(frame);

        public MrCamera CameraMode { get; private set; }
        public int InitialBiologyOrgan { get; set; }
        public bool CameraPermissionGranted
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera);
#else
                return true;
#endif
            }
        }

        public bool CameraSessionActive => m_Passthrough != null && m_Passthrough.IsOn;
        // Explicit room-local authority. Never feeds frame poses, AURA or AnchorPlacer.
        internal static bool PermitLocalLab(bool rgb, bool fresh, bool rotationOnly, bool tracked,
            bool attached, bool pending, bool roomActive) =>
            rgb && fresh && rotationOnly && !tracked && !attached && !pending && roomActive;

        public bool CanUseLocalLab(Transform root, bool attached, bool pending) =>
            root && CameraMode && Fusion && Demos && CameraMode.RgbActive &&
            PermitLocalLab(CameraMode.WantsCamera && CameraSessionActive, CameraMode.HasRecentRgbFrame,
                Fusion.IsThreeDofFallback, Fusion.WorldAnchorsAvailable, attached, pending,
                Demos.AuraReady && root.gameObject.activeInHierarchy) &&
            !AnchorPlacer.IsParentedToCameraHierarchy(root, Head) &&
            !root.GetComponentInParent<UnityEngine.XR.ARFoundation.ARAnchor>();

        public bool BackgroundDisplayEnabled => CameraSessionActive && m_Passthrough.BackgroundDisplayVisible;
        public bool HandsRequested => m_PinchInput != null && m_PinchInput.H09Active ? m_H09HandsRequested : (m_HandTracker != null && m_HandTracker.enabled);

        public CoreState State => new(
            m_Fusion.CurrentMode == HeadPoseFusion.Mode.SixDof,
            CameraSessionActive,
            HandsRequested);

        bool m_H09HandsRequested = true;
        bool m_PreviousRig;

        // Switch only when idle and before starting the shared RGB feed.
        public void RouteToH09(bool active)
        {
            if (!m_PinchInput || !m_HandTracker || !m_HandRig)
                throw new System.InvalidOperationException("H09 missing dependencies");
            if (active == m_PinchInput.H09Active)
                return;
            m_PinchInput.RouteToH09(active);
            if (active)
            {
                m_PreviousRig = m_HandRig.enabled;
                m_H09HandsRequested = m_H09HandsRequested || m_HandTracker.enabled;
                m_HandRig.enabled = false;
                m_HandTracker.enabled = false;
            }
            else
            {
                m_HandTracker.enabled = m_H09HandsRequested;
                m_HandRig.enabled = m_PreviousRig;
            }
        }

        void Awake()
        {
            Instance = this;
            if (m_Fusion) m_Fusion.ReadAnchorGeneration = () => AnchorGeneration;
            m_H09HandsRequested = true;
            CameraMode = gameObject.AddComponent<MrCamera>();
            CameraMode.Bind(this);
            if (m_Passthrough != null)
            {
                // V25.3: Unify Core.unity toolbar Passthrough Toggle (lines 4593-4594) with MrCamera
                // so tapping the toolbar button goes through the single camera manager (with Android
                // permission request, 1x 50MP verification, and HandsRequested preserved ON!).
                m_Passthrough.UserToggleOverride = on => CameraMode.SetEnabled(on);
            }
            HandsI10 = gameObject.AddComponent<I10HandHost>();
            HandsI10.Bind(this);
            var v25Guard = gameObject.AddComponent<CoreV25RuntimeGuard>();
            v25Guard.Bind(this);
            if (m_Gaze != null && m_Rig != null)
                m_Gaze.ScreenRay = m_Rig.RayFromScreen;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        readonly TrackingTimeout timeout = new TrackingTimeout();
        bool m_RotationOnlyWithArCamera;

        void OnApplicationPause(bool paused)
        {
            timeout.Reset();
            m_RotationOnlyWithArCamera = false;
            // MrCamera owns its pause/resume callback, including permission checks.
        }

        void Update()
        {
            // V25.3: Real 6DoF only — NEVER drop out of 6DoF into a 3DoF WebCamTexture fallback and NEVER
            // clear State.Hands when ARCore is initializing or recovering tracking!
            // Keep the single shared ARCore camera session alive for 6DoF relocalization and H09 hand tracking.
            if (!m_Fusion) return;
            if (m_Fusion.CurrentMode != HeadPoseFusion.Mode.SixDof || m_Fusion.IsArTracking)
            {
                timeout.Reset();
                m_RotationOnlyWithArCamera = false;
                return;
            }

            if (!m_RotationOnlyWithArCamera && timeout.Step(true, false, Time.unscaledDeltaTime))
            {
                m_RotationOnlyWithArCamera = true;
                Debug.LogWarning("[STEM V25.3] Waiting for real 6DoF positional tracking; keeping single ARCore session & H09 hands alive ((bounded startup)).");
            }
        }

        public void SetHandsRequested(bool hands)
        {
            m_H09HandsRequested = hands;
            if (m_HandTracker != null)
                m_HandTracker.enabled = (m_PinchInput == null || !m_PinchInput.H09Active) && hands;
        }

        // Switches to the state, in an order that holds: hands first, since they need nothing else;
        // then 6DoF, which passthrough needs; then passthrough, as a choice 6DoF won't undo.
        public void Apply(CoreState state)
        {
            if (CameraMode) CameraMode.BeforeAr();
            m_H09HandsRequested = state.Hands;
            m_HandTracker.enabled = (m_PinchInput == null || !m_PinchInput.H09Active) && state.Hands;
            // Room preferences may hide the background, never restart AR over Camera2.
            if (CameraMode && CameraMode.RgbActive) return;
            if (!state.Passthrough)
                m_Passthrough.Choose(false);
            m_Fusion.SetMode(HeadPoseFusion.Mode.SixDof);
            if (state.Passthrough)
                m_Passthrough.Choose(true);
        }
    }
}
