using AuraHands;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Enables Move, Rotate, Scale, and Recenter on any MR-01 V2 floating window via Business 10's API 0.2 AuraHands.Intent.
    /// Respects strict capture lifecycle (Begin -> Update -> End/Cancel), relative authored-scale clamp [0.55x..1.80x],
    /// comfortable stereo distance [0.65m..2.40m] (6DoF only), and CanvasGroup hidden raycast blocking.
    /// </summary>
    public sealed class Mr01FloatingWindowManipulator : MonoBehaviour
    {
        [SerializeField] string m_TargetId = "";
        [SerializeField] float m_MinScale = 0.55f;
        [SerializeField] float m_MaxScale = 1.80f;
        [SerializeField] float m_MoveSensitivity = 1.15f;
        [SerializeField] float m_RotateSensitivityDeg = 57.29578f; // rad -> deg per API 0.2
        [SerializeField] float m_MinDistanceMeters = 0.65f;
        [SerializeField] float m_MaxDistanceMeters = 2.40f;

        Vector3 m_InitialPosition;
        Quaternion m_InitialRotation;
        Vector3 m_InitialScale = Vector3.one;
        string m_ActiveSession;
        bool m_Captured;
        bool m_Initialized;

        public string TargetId => string.IsNullOrEmpty(m_TargetId) ? gameObject.name : m_TargetId;
        public Ability SupportedAbilities => Ability.Select | Ability.Move | Ability.Rotate | Ability.Transform | Ability.Corner;
        public bool IsCaptured => m_Captured;
        public string ActiveSession => m_ActiveSession;

        void Awake() => CaptureInitialTransform();
        void OnDisable() => CancelCapture();

        void CaptureInitialTransform()
        {
            if (m_Initialized) return;
            m_Initialized = true;
            m_InitialPosition = transform.localPosition;
            m_InitialRotation = transform.localRotation;
            m_InitialScale = transform.localScale.sqrMagnitude > 1e-10f ? transform.localScale : Vector3.one;
        }

        /// <summary>
        /// Ensures hidden or non-raycastable CanvasGroup panels never intercept hand rays.
        /// </summary>
        public bool IsRaycastable()
        {
            if (!isActiveAndEnabled) return false;
            var groups = GetComponentsInParent<CanvasGroup>(false);
            for (int i = 0; i < groups.Length; i++)
            {
                var g = groups[i];
                if (!g) continue;
                if (g.alpha <= 0.01f || !g.blocksRaycasts || !g.interactable)
                    return false;
            }
            return true;
        }

        public void CancelCapture()
        {
            m_Captured = false;
            m_ActiveSession = null;
        }

        public bool HandleIntent(Intent intent, Camera viewerCamera = null)
        {
            CaptureInitialTransform();
            if (!IsRaycastable() || intent.targetId != TargetId || string.IsNullOrEmpty(intent.session))
                return false;
            if (float.IsNaN(intent.value) || float.IsInfinity(intent.value) ||
                float.IsNaN(intent.deltaUv.X) || float.IsNaN(intent.deltaUv.Y))
                return false;

            if (intent.phase == Phase.Cancel || intent.phase == Phase.End)
            {
                if (!m_Captured || m_ActiveSession != intent.session)
                    return false;
                CancelCapture();
                return true;
            }

            if (intent.phase == Phase.Begin)
            {
                if (m_Captured && m_ActiveSession != intent.session)
                    return false;
                m_Captured = true;
                m_ActiveSession = intent.session;
            }
            else if (!m_Captured || m_ActiveSession != intent.session)
            {
                return false;
            }

            switch (intent.kind)
            {
                case Gesture.Drag:
                case Gesture.Grab:
                case Gesture.Transform:
                    ApplyMove(intent, viewerCamera);
                    if (Mathf.Abs(intent.value) > 0.001f && intent.kind == Gesture.Transform)
                        ApplyUniformScale(1f + intent.value * 0.25f);
                    return true;

                case Gesture.Twist:
                    transform.Rotate(Vector3.up, intent.value * m_RotateSensitivityDeg, Space.Self);
                    return true;

                case Gesture.Enlarge:
                case Gesture.Shrink:
                case Gesture.Resize:
                    float factor = intent.kind == Gesture.Shrink ? (1f - Mathf.Abs(intent.value)) : (1f + Mathf.Abs(intent.value));
                    ApplyUniformScale(Mathf.Clamp(factor, 0.75f, 1.35f));
                    return true;

                case Gesture.Restore:
                    if (viewerCamera != null) RecenterToView(viewerCamera);
                    else ResetTransform();
                    return true;

                default:
                    return false;
            }
        }

        void ApplyMove(Intent intent, Camera cam)
        {
            Transform basis = cam != null ? cam.transform : transform.parent;
            Vector3 right = basis != null ? basis.right : Vector3.right;
            Vector3 up = basis != null ? basis.up : Vector3.up;
            Vector3 delta = (right * intent.deltaUv.X - up * intent.deltaUv.Y) * m_MoveSensitivity;
            transform.position += delta;

            if (cam != null)
            {
                Vector3 toPanel = transform.position - cam.transform.position;
                float dist = Mathf.Clamp(toPanel.magnitude, m_MinDistanceMeters, m_MaxDistanceMeters);
                if (toPanel.sqrMagnitude > 0.0001f)
                    transform.position = cam.transform.position + toPanel.normalized * dist;
            }
        }

        void ApplyUniformScale(float multiplier)
        {
            float authoredX = m_InitialScale.x > 1e-6f ? m_InitialScale.x : 1f;
            float currentRatio = transform.localScale.x / authoredX;
            float clampedRatio = Mathf.Clamp(currentRatio * multiplier, m_MinScale, m_MaxScale);
            transform.localScale = m_InitialScale * clampedRatio;
        }

        public void RecenterToView(Camera viewerCamera, float distanceMeters = 1.45f)
        {
            CaptureInitialTransform();
            if (viewerCamera == null)
            {
                ResetTransform();
                return;
            }
            float dist = Mathf.Clamp(distanceMeters, m_MinDistanceMeters, m_MaxDistanceMeters);
            Vector3 forward = Vector3.ProjectOnPlane(viewerCamera.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = viewerCamera.transform.forward;
            forward.Normalize();
            transform.position = viewerCamera.transform.position + forward * dist;
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            transform.localScale = m_InitialScale;
        }

        public void ResetTransform()
        {
            CaptureInitialTransform();
            transform.localPosition = m_InitialPosition;
            transform.localRotation = m_InitialRotation;
            transform.localScale = m_InitialScale;
        }
    }
}
