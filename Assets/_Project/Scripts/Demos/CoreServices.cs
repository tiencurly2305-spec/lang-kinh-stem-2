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
        public MrCamera CameraMode { get; private set; }
        public int InitialBiologyOrgan { get; set; }
        public CoreState State => new(
            m_Fusion.CurrentMode == HeadPoseFusion.Mode.SixDof, m_Passthrough.IsOn,
            m_PinchInput != null && m_PinchInput.H09Active ? m_H09HandsRequested : m_HandTracker.enabled);

        bool m_H09HandsRequested;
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
                m_H09HandsRequested = m_HandTracker.enabled;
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
            CameraMode = gameObject.AddComponent<MrCamera>();
            CameraMode.Bind(this);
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
        }

        void Update()
        {
            if (!m_Fusion) return;
            if (m_Fusion.CurrentMode != HeadPoseFusion.Mode.SixDof || m_Fusion.IsArTracking)
            {
                timeout.Reset();
                m_RotationOnlyWithArCamera = false;
                return;
            }

            if (m_RotationOnlyWithArCamera)
            {
                if (m_Passthrough.HasRecentCameraImage) return;
            }
            else
            {
                if (!timeout.Step(true, false, Time.unscaledDeltaTime)) return;
                if (m_Passthrough.HasRecentCameraImage)
                {
                    // HeadPoseFusion holds the final translation. Keep the same camera owner
                    // alive for background frames and a possible fresh positional fix.
                    m_RotationOnlyWithArCamera = true;
                    Debug.LogWarning("[STEM] Rotation-only fallback; retaining live AR camera");
                    return;
                }
            }

            m_RotationOnlyWithArCamera = false;
            Debug.LogWarning("[STEM] Tracking and camera frames unavailable; starting rotation preview");
            Apply(new CoreState(false,false,false));
            CameraMode.RecoverRotation();
        }

        // Switches to the state, in an order that holds: hands first, since they need nothing else;
        // then 6DoF, which passthrough needs; then passthrough, as a choice 6DoF won't undo.
        public void Apply(CoreState state)
        {
            if (state.SixDof && CameraMode) CameraMode.BeforeAr();
            m_H09HandsRequested = state.Hands;
            m_HandTracker.enabled = (m_PinchInput == null || !m_PinchInput.H09Active) && state.Hands;
            if (!state.Passthrough)
                m_Passthrough.Choose(false);
            m_Fusion.SetMode(state.SixDof ? HeadPoseFusion.Mode.SixDof : HeadPoseFusion.Mode.ThreeDof);
            if (state.Passthrough)
                m_Passthrough.Choose(true);
        }
    }
}
