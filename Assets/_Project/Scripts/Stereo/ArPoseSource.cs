using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace CardboardXR.Stereo
{
    // Keeps ARCore tracking running behind the stereo view and exposes its latest camera pose, stamped
    // with the capture time of the camera image it came from. ARCore updates the pose once per camera
    // image, 30 times a second on a Pixel 9 Pro, so the head tracker's rotation has to fill in
    // between. HeadPoseFusion enables it in 6DoF. Logs [AR] stats every few seconds.
    public class ArPoseSource : MonoBehaviour, IHeadPoseProvider
    {
        public struct Sample
        {
            // In AR session space, which is gravity-aligned with y up.
            public Vector3 position;
            public Quaternion rotation;
            // The camera image's capture time; 0 if no image has arrived yet.
            public long timestampNs;
        }

        const float k_StatsIntervalSeconds = 5f;

        [SerializeField] ARSession m_Session;
        [SerializeField] ARCameraManager m_CameraManager;
        [Tooltip("Starts the XR input subsystem, which provides the camera pose device.")]
        [SerializeField] ARInputManager m_InputManager;

        HandheldARInputDevice m_Device;
        Sample m_Latest;
        bool m_HasSample;
        long m_CameraTimestampNs;
        TrackingState m_TrackingState = TrackingState.None;
        public System.Func<FrameEvidence, bool> VerifySource;
        public event System.Action<ARCameraFrameEventArgs> VerifiedFrame;
        public System.Func<bool> AllowPreview;
        public event System.Action<ARCameraFrameEventArgs> PreviewFrame;
        public long LastFrameArrivalNs { get; private set; }
        public FrameEvidence LatestFrame { get; private set; }
        public int ReceivedFrames { get; private set; }
        public int GpuFrames { get; private set; }
        public int TimedFrames { get; private set; }
        public string AcquisitionReason { get; private set; } = "AR_IDLE";
        public int VerifiedFrames { get; private set; }
        public int TrackingFrames { get; private set; }
        public bool Unsupported => ARSession.state == ARSessionState.Unsupported;
        public bool SessionRunning => m_Session && m_Session.subsystem != null && m_Session.subsystem.running;
        public bool CameraRunning => m_CameraManager && m_CameraManager.subsystem != null && m_CameraManager.subsystem.running;
        public bool SourceVerified { get; private set; }
        public bool NativeTracking
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return LatestFrame.Tracking && SourceVerified;
#else
                return SourceVerified;
#endif
            }
        }
        long sequence;
#if UNITY_ANDROID && !UNITY_EDITOR
        ArFrameReader reader;
#endif
        public string SelectedConfigSummary { get; private set; } = "default";
        public float MeasuredHorizontalFovDeg { get; private set; }
        public float MeasuredVerticalFovDeg { get; private set; }
        public Vector2Int MeasuredIntrinsicsResolution { get; private set; }
        public bool HasVerifiedTranslation { get; private set; }
        public float CumulativeTranslationRangeMeters { get; private set; }
        Vector3 m_FirstTrackedPos;
        bool m_HasFirstTrackedPos;
        Quaternion baselineRotation;
        int translatedFrames;
        public bool DisplayGeometryReady { get; private set; }

        internal static int TranslationRun(int previous,float meters,float degrees) =>
            meters >= .12f && meters < 2f && degrees <= 12f && degrees >= 0f ?
            System.Math.Min(3,previous+1) : 0;

        internal void ResetMotionEvidence()
        {
            translatedFrames=0;
            m_HasFirstTrackedPos=false;
            HasVerifiedTranslation=false;
            CumulativeTranslationRangeMeters=0;
        }

        // Only called for samples accepted by the IMU/AR filter, never a raw pose jump.
        internal void ObserveAcceptedMotion()
        {
            if(!SourceVerified || !LatestFrame.Tracking || m_TrackingState!=TrackingState.Tracking)return;
            var pose=LatestFrame.SessionPose;
            float angle=Quaternion.Angle(baselineRotation,pose.rotation);
            float displacement=Vector3.Distance(m_FirstTrackedPos,pose.position);
            if(!m_HasFirstTrackedPos || (!HasVerifiedTranslation && (angle>12f || displacement>=2f)))
            {
                m_HasFirstTrackedPos=true;
                m_FirstTrackedPos=pose.position;
                baselineRotation=pose.rotation;
                translatedFrames=0;
                return;
            }
            CumulativeTranslationRangeMeters=Mathf.Max(CumulativeTranslationRangeMeters,displacement);
            translatedFrames=TranslationRun(translatedFrames,displacement,angle);
            if(translatedFrames>=3)HasVerifiedTranslation=true;
        }
        public TrackingState CurrentTrackingState => m_TrackingState;
        public NotTrackingReason CurrentNotTrackingReason => m_Session != null && m_Session.subsystem != null
            ? m_Session.subsystem.notTrackingReason
            : NotTrackingReason.None;
        float m_LastArFrameAt;
        public bool HasRecentCameraFrame => m_CameraManager != null && m_CameraManager.enabled &&
            m_CameraTimestampNs > 0 && Time.unscaledTime - m_LastArFrameAt < 1f;
        public Camera SharedCamera => m_CameraManager != null ? m_CameraManager.GetComponent<Camera>() : null;

        // Statistics for the [AR] log.
        int m_PoseUpdates;
        int m_CameraFrames;
        long m_MinAgeNs = long.MaxValue;
        long m_MaxAgeNs;
        float m_StatsStart;

        // The latest pose, while ARCore is fully tracking. ARSession.state still says SessionTracking
        // when tracking is only limited, as when the camera is covered, and those poses drift and
        // then snap back.
        public bool TryGetLatest(out Sample sample)
        {
            sample = m_Latest;
            return m_HasSample && m_TrackingState == TrackingState.Tracking;
        }

        public string BackendId => Application.platform == RuntimePlatform.Android ? "ARCore" : "AR Foundation";

        public bool TryGetSpatialPose(out SpatialPoseSample sample)
        {
            if (TryGetLatest(out var raw) && raw.timestampNs > 0)
            {
                sample = new SpatialPoseSample(raw.position, raw.rotation, raw.timestampNs);
                return true;
            }
            sample = default;
            return false;
        }

        public int SessionGeneration { get; private set; }

        void OnEnable()
        {
            ResetMotionEvidence();
            SessionGeneration++;
            ReceivedFrames = GpuFrames = TimedFrames = VerifiedFrames = TrackingFrames = 0;
            AcquisitionReason="WAITING_FIRST_FRAME";
            // Poses and images from before a restart are stale.
            m_HasSample = false;
            m_HasFirstTrackedPos = false;
            HasVerifiedTranslation = false;
            CumulativeTranslationRangeMeters = 0f;
            m_CameraTimestampNs = 0;
            m_TrackingState = TrackingState.None;
            sequence = 0;
            LastFrameArrivalNs = 0;
            LatestFrame = default;
            SourceVerified = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (VerifySource == null || !UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                enabled = false;
                return;
            }
            reader = new ArFrameReader();
#endif
            SelectedConfigSummary = "default";
            m_PoseUpdates = m_CameraFrames = 0;
            m_MinAgeNs = long.MaxValue;
            m_MaxAgeNs = 0;

            // Otherwise AR Foundation caps rendering at the camera's frame rate.
            m_Session.matchFrameRateRequested = false;
            m_Session.enabled = true;
            m_InputManager.enabled = true;
            m_CameraManager.requestedFacingDirection = CameraFacingDirection.World;
            m_CameraManager.enabled = true;
            m_CameraManager.frameReceived += OnCameraFrame;
            m_StatsStart = Time.unscaledTime;
            Debug.Log("[AR] Tracking on");
        }

        // Each is checked, because when the app closes Unity may destroy them before this runs, and
        // enabling or disabling a destroyed component throws: the iPhone logged exactly that on quit.
        public void InvalidateFrame()
        {
            m_HasSample = false;
            SourceVerified = false;
            LatestFrame = default;
        }

        void OnDisable()
        {
            InvalidateFrame();
            m_HasSample = false;
            m_TrackingState = TrackingState.None;
            HasVerifiedTranslation = false;
            m_CameraTimestampNs = 0;
            if (m_CameraManager != null)
            {
                m_CameraManager.frameReceived -= OnCameraFrame;
                m_CameraManager.enabled = false;
            }
            if (m_Session != null)
                m_Session.enabled = false;
            if (m_InputManager != null)
                m_InputManager.enabled = false;
        }

        void OnCameraFrame(ARCameraFrameEventArgs args)
        {
            ReceivedFrames++;
            if (args.textures != null && args.textures.Count > 0) GpuFrames++;
            if (!CameraClock.AdvanceFrame(args.timestampNs, Time.unscaledTime,
                ref m_CameraTimestampNs, ref m_LastArFrameAt))
            {
                AcquisitionReason=!args.timestampNs.HasValue || args.timestampNs.Value<=0 ? "TIMESTAMP_MISSING" :
                    args.timestampNs.Value==m_CameraTimestampNs ? "TIMESTAMP_REPEAT" : "TIMESTAMP_REGRESSED";
                return;
            }
            AcquisitionReason="FRAME_READY";
            m_CameraFrames++; TimedFrames++;
            LastFrameArrivalNs = CameraClock.SystemNowNs();
            var frame = new FrameEvidence { FrameNs = m_CameraTimestampNs, Sequence = ++sequence,
                Rotation = Screen.orientation, DisplayMatrix = args.displayMatrix ?? Matrix4x4.identity };
            bool calibrated = m_CameraManager.TryGetIntrinsics(out frame.Intrinsics);
            var intrinsics = frame.Intrinsics;
            if (calibrated && intrinsics.focalLength.x > 0 && intrinsics.focalLength.y > 0 &&
                MeasuredIntrinsicsResolution != intrinsics.resolution)
            {
                MeasuredIntrinsicsResolution = intrinsics.resolution;
                MeasuredHorizontalFovDeg = 2f * Mathf.Atan(intrinsics.resolution.x / (2f * intrinsics.focalLength.x)) * Mathf.Rad2Deg;
                MeasuredVerticalFovDeg = 2f * Mathf.Atan(intrinsics.resolution.y / (2f * intrinsics.focalLength.y)) * Mathf.Rad2Deg;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            m_HasSample = false;
            frame.Failure = reader.Read(m_Session, m_CameraManager, SharedCamera, ref frame);
            if (frame.Failure == null && !calibrated) frame.Failure = "INTRINSICS_PENDING";
            // Missing display UVs invalidate rendering and hand rays, not the metric camera pose.
            DisplayGeometryReady=args.displayMatrix.HasValue;
            if (frame.Tracking && (!float.IsFinite(frame.SessionPose.position.sqrMagnitude) ||
                !(Mathf.Abs(Quaternion.Dot(frame.SessionPose.rotation,frame.SessionPose.rotation)-1f)<.01f)))
                frame.Tracking=false;
            if (frame.Failure == null && SelectedConfigSummary == "default")
                SelectedConfigSummary = $"{intrinsics.resolution.x}x{intrinsics.resolution.y} ARCore";
            LatestFrame = frame;
            SourceVerified = VerifySource != null && VerifySource(frame);
            AcquisitionReason=frame.Failure ?? "FRAME_READY";
            if (SourceVerified) VerifiedFrames++;
            if (frame.Tracking) TrackingFrames++;
            if (SourceVerified && frame.Tracking)
                RecordPose(frame.SessionPose.position, frame.SessionPose.rotation);
            // Publish only after this frame passed the source decision. Render must not block pose.
            if (SourceVerified) VerifiedFrame?.Invoke(args);
            else if (AllowPreview?.Invoke()==true) PreviewFrame?.Invoke(args);
#else
            SourceVerified = calibrated;
            if (SourceVerified) VerifiedFrame?.Invoke(args);
#endif
        }

        // Picks the fullest uncropped sensor area within mobile AR thermal budget (<= 1920px wide, >= 30 fps)
        // rather than blindly preferring 16:9 crop over full 4:3 sensor; actual FOV is then measured from
        // XRCameraIntrinsics on the live stream (QA #7 V25.1-01).
        public static int SelectBestCameraConfigurationIndex(int[] widths, int[] heights, int[] framerates)
        {
            if (widths == null || heights == null || widths.Length == 0 || heights.Length != widths.Length)
                return -1;
            int bestIdx = -1;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < widths.Length; i++)
            {
                int w = widths[i];
                int h = heights[i];
                int fps = framerates != null && i < framerates.Length ? framerates[i] : 30;
                if (w < 640 || h < 480) continue;
                int major = Mathf.Max(w, h);
                int minor = Mathf.Min(w, h);
                if (major > 1920) continue; // avoid 4K thermal/CPU overload on mobile AR
                // Full uncropped 4:3 sensor (e.g. 1440x1080 or 1600x1200) retains maximum vertical FOV for bottom hand reach
                // while HD/FHD pixel area keeps hand landmarks crisp.
                float megapixels = (major * (float)minor) / 1_000_000f;
                float fpsBonus = fps >= 30 ? 5.0f : 0.0f;
                float fullVerticalBonus = (minor / (float)major) >= 0.70f ? 0.6f : 0.0f;
                float score = fpsBonus + Mathf.Min(megapixels, 2.2f) * 2.0f + fullVerticalBonus;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }
            return bestIdx >= 0 ? bestIdx : 0;
        }

        // ARCameraManager runs earlier in the frame, so the timestamp belongs to the current pose.
        void Update()
        {
            var subsystem = m_Session.subsystem;
            var state = subsystem?.trackingState ?? TrackingState.None;
            if (state != m_TrackingState)
            {
                m_TrackingState = state;
                Debug.Log($"[AR] Tracking state {state} ({subsystem?.notTrackingReason})");
            }

            if (state != TrackingState.Tracking) m_HasSample = false;
#if !UNITY_ANDROID || UNITY_EDITOR
            if (m_Device == null || !m_Device.added)
                m_Device = InputSystem.GetDevice<HandheldARInputDevice>();
            if (m_Device != null)
                ReadPose();
#endif
            LogStats();
        }

        void ReadPose()
        {
            var position = m_Device.devicePosition.ReadValue();
            var rotation = m_Device.deviceRotation.ReadValue();
            RecordPose(position, rotation);
        }

        void RecordPose(Vector3 position, Quaternion rotation)
        {
            // A stationary tracked device can have identical poses on distinct exposures.
            if (m_CameraTimestampNs <= 0 || (m_HasSample && m_Latest.timestampNs == m_CameraTimestampNs &&
                position == m_Latest.position && rotation == m_Latest.rotation))
                return;

            m_Latest = new Sample { position = position, rotation = rotation, timestampNs = m_CameraTimestampNs };
            m_HasSample = true;
            m_PoseUpdates++;
            // Only where the native sensors' clock exists, which is also the camera's there. Without
            // it this measured against 0 and reported images four thousand seconds in the future.
            // HeadPoseFusion's [Pose] line reports image age on every platform.
            if (m_CameraTimestampNs == 0 || !NativeImu.Supported)
                return;
            // How old the image behind the pose is on NativeImu's clock, if they share a clock.
            var ageNs = NativeImu.NowNs() - m_CameraTimestampNs;
            m_MinAgeNs = System.Math.Min(m_MinAgeNs, ageNs);
            m_MaxAgeNs = System.Math.Max(m_MaxAgeNs, ageNs);
        }

        void LogStats()
        {
            var seconds = Time.unscaledTime - m_StatsStart;
            if (seconds < k_StatsIntervalSeconds)
                return;

            var age = m_MinAgeNs == long.MaxValue ? "image age n/a" : $"image age {m_MinAgeNs * 1e-6:F1}-{m_MaxAgeNs * 1e-6:F1} ms";
            var device = m_Device == null ? ", no pose device" : "";
            // The session's own state, which says whether AR ever started: a tracking state of None
            // reads the same whether the session is tracking badly or was never created at all.
            var session = m_Session.subsystem == null ? "no subsystem" : $"session {ARSession.state}";
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            var evidence = LatestFrame;
            Debug.Log($"[AR] pose {m_PoseUpdates / seconds:F1} Hz, camera {m_CameraFrames / seconds:F1} Hz, {age}, " +
                      $"tracking {m_TrackingState}, {session}{device}, generation={SessionGeneration}, " +
                      $"frame={evidence.Sequence}, config={evidence.ConfigId ?? "?"}, physical={evidence.ActiveId ?? "?"}, " +
                      $"clock={evidence.ClockDomain}, verified={SourceVerified}, failure={evidence.Failure ?? "-"}");
#endif
            m_PoseUpdates = m_CameraFrames = 0;
            m_MinAgeNs = long.MaxValue;
            m_MaxAgeNs = 0;
            m_StatsStart = Time.unscaledTime;
        }
    }
}
