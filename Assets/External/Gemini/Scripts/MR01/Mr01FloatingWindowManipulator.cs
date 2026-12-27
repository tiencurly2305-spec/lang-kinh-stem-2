using AuraHands;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Enables Move, Rotate, and Scale on any MR-01 V2 floating window via Business 10's API 0.2 AuraHands.Intent.
    /// Respects strict capture lifecycle (Begin -> Update -> End/Cancel) and clamps scale/distance for stereo comfort.
    /// </summary>
    public sealed class Mr01FloatingWindowManipulator : MonoBehaviour
    {
        [SerializeField] string m_TargetId = "";
        [SerializeField] float m_MinScale = 0.55f;
        [SerializeField] float m_MaxScale = 2.00f;
        [SerializeField] float m_MoveSensitivity = 1.15f;
        [SerializeField] float m_RotateSensitivityDeg = 57.29578f; // rad -> deg per API 0.2
        [SerializeField] float m_MinDistanceMeters = 0.65f;
        [SerializeField] float m_MaxDistanceMeters = 2.40f;

        Vector3 m_InitialPosition;
        Quaternion m_InitialRotation;
        Vector3 m_InitialScale;
        string m_ActiveSession;
        bool m_Captured;

        public string TargetId => string.IsNullOrEmpty(m_TargetId) ? gameObject.name : m_TargetId;
        public Ability SupportedAbilities => Ability.Select | Ability.Move | Ability.Rotate | Ability.Transform | Ability.Corner;

        void Awake()
        {
            m_InitialPosition = transform.localPosition;
            m_InitialRotation = transform.localRotation;
            m_InitialScale = transform.localScale;
        }

        public bool HandleIntent(Intent intent, Camera viewerCamera = null)
        {
            if (intent.targetId != TargetId)
                return false;

            if (intent.phase == Phase.Cancel || intent.phase == Phase.End)
            {
                m_Captured = false;
                m_ActiveSession = null;
                return true;
            }

            if (intent.phase == Phase.Begin)
            {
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
                    ResetTransform();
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
            float baseX = Mathf.Clamp(transform.localScale.x * multiplier, m_MinScale, m_MaxScale);
            transform.localScale = new Vector3(baseX, baseX, baseX);
        }

        public void ResetTransform()
        {
            transform.localPosition = m_InitialPosition;
            transform.localRotation = m_InitialRotation;
            transform.localScale = m_InitialScale;
        }
    }
}
