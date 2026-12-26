using UnityEngine;

namespace CardboardXR.Gemini
{
    /// <summary>
    /// Two-hand (Gesture 25) & place-cap-then-pour (NGHIEM-THU #25) adapter for detached-lid bottle prefabs.
    /// Enforces: closed bottle cannot pour, placing cap on bench frees the second hand, and tracking loss stops pouring immediately.
    /// </summary>
    public sealed class GeminiTwoHandBottleAdapter : MonoBehaviour
    {
        [SerializeField] float m_MinPourTiltDegrees = 35f;
        [SerializeField] float m_StopPourTiltDegrees = 20f;

        Transform m_BottleBody;
        Transform m_DetachedLid;
        Transform m_PourMouth;
        Vector3 m_LidRestLocalPos;
        Quaternion m_LidRestLocalRot;
        bool m_CapRemoved;
        bool m_CapPlacedOnBench;
        bool m_BottleHeld;
        bool m_PouringActive;

        public Transform BottleBody => m_BottleBody;
        public Transform DetachedLid => m_DetachedLid;
        public Transform PourMouth => m_PourMouth;
        public bool IsCapRemoved => m_CapRemoved;
        public bool IsCapPlacedOnBench => m_CapPlacedOnBench;
        public bool IsPouringActive => m_PouringActive;

        void Awake() => CacheHierarchy();

        public void CacheHierarchy()
        {
            if (m_BottleBody != null) return;
            m_BottleBody = transform.Find("BottleBody") ?? transform;
            m_DetachedLid = transform.Find("DetachedLid_TwoHand25");
            m_PourMouth = transform.Find("InteractionAnchors/PourMouth");
            if (m_DetachedLid != null)
            {
                m_LidRestLocalPos = m_DetachedLid.localPosition;
                m_LidRestLocalRot = m_DetachedLid.localRotation;
            }
        }

        public bool ConfirmUncap()
        {
            CacheHierarchy();
            if (!m_BottleHeld) return false;
            m_CapRemoved = true;
            return true;
        }

        public void PlaceCapOnSurface(Vector3 worldPosition, Quaternion worldRotation)
        {
            CacheHierarchy();
            if (!m_CapRemoved || m_DetachedLid == null) return;
            m_DetachedLid.SetParent(null, true);
            m_DetachedLid.SetPositionAndRotation(worldPosition, worldRotation);
            m_CapPlacedOnBench = true;
        }

        public void RecapBottle()
        {
            CacheHierarchy();
            m_PouringActive = false;
            m_CapRemoved = false;
            m_CapPlacedOnBench = false;
            if (m_DetachedLid != null)
            {
                m_DetachedLid.SetParent(transform, false);
                m_DetachedLid.SetLocalPositionAndRotation(m_LidRestLocalPos, m_LidRestLocalRot);
            }
        }

        public void SetBottleHeld(bool held)
        {
            m_BottleHeld = held;
            if (!held) m_PouringActive = false;
        }

        /// <summary>
        /// Immediately stops active pouring on tracking loss, cancel, or pause without generating fake release/pour events.
        /// </summary>
        public void OnHandTrackingLostOrCancelled()
        {
            m_PouringActive = false;
            m_BottleHeld = false;
        }

        public bool EvaluatePourGate(float tiltDegreesFromUpright, float remainingVolumeMl, bool targetValid)
        {
            if (!m_BottleHeld || !m_CapRemoved || remainingVolumeMl <= 1e-6f || !targetValid)
            {
                m_PouringActive = false;
                return false;
            }
            if (!m_PouringActive && tiltDegreesFromUpright >= m_MinPourTiltDegrees)
                m_PouringActive = true;
            else if (m_PouringActive && tiltDegreesFromUpright <= m_StopPourTiltDegrees)
                m_PouringActive = false;
            return m_PouringActive;
        }
    }
}
