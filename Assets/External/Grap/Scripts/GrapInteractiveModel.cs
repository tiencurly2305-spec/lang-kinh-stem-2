using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardboardXR.Grap
{
    /// <summary>
    /// Lightweight runtime catalog & two-hand interaction metadata for all 64 Grap URP Prefabs.
    /// Decoupled from Core/Scenes (API 0.2 safe) so Gemini (UI_MR01) and Business 10 (AuraHands)
    /// can query prefabs, sub-part names, and standard InteractionAnchors deterministically.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GrapInteractiveModel : MonoBehaviour
    {
        [Header("Grap Asset Identity (synced with grap-models-manifest.json)")]
        [SerializeField] string m_ModelId;
        [SerializeField] string m_Subject;
        [SerializeField] string m_License;
        [SerializeField] bool m_IsSeparable = true;

        [Header("Standard Interaction Anchors (Business 10 AuraHands / Gemini)")]
        [SerializeField] Transform m_GrabPointLeft;
        [SerializeField] Transform m_GrabPointRight;
        [SerializeField] Transform m_TwoHandAnchor;
        [SerializeField] Transform m_SocketBase;
        [SerializeField] Transform m_InteractTipTop;

        readonly Dictionary<string, Transform> m_SubParts = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<Transform, Vector3> m_RestLocalPos = new Dictionary<Transform, Vector3>();
        bool m_Indexed;
        bool m_Exploded;

        public string ModelId => m_ModelId;
        public string Subject => m_Subject;
        public string License => m_License;
        public bool IsSeparable => m_IsSeparable;
        public bool IsExploded => m_Exploded;
        public Transform GrabPointLeft => m_GrabPointLeft;
        public Transform GrabPointRight => m_GrabPointRight;
        public Transform TwoHandAnchor => m_TwoHandAnchor;
        public Transform SocketBase => m_SocketBase;
        public Transform InteractTipTop => m_InteractTipTop;
        public IReadOnlyCollection<string> SubPartNames { get { EnsureIndexed(); return m_SubParts.Keys; } }

        public void ConfigureMetadata(string modelId, string subject, string license,
            Transform grabL, Transform grabR, Transform twoHand, Transform socketBase, Transform tipTop)
        {
            m_ModelId = modelId;
            m_Subject = subject;
            m_License = license;
            m_GrabPointLeft = grabL;
            m_GrabPointRight = grabR;
            m_TwoHandAnchor = twoHand;
            m_SocketBase = socketBase;
            m_InteractTipTop = tipTop;
        }

        public void EnsureIndexed()
        {
            if (m_Indexed) return;
            m_SubParts.Clear();
            m_RestLocalPos.Clear();

            var lod0 = transform.Find("LOD0");
            Transform root = lod0 != null ? lod0 : transform;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var tr = mf.transform;
                if (!m_SubParts.ContainsKey(tr.name))
                {
                    m_SubParts[tr.name] = tr;
                    m_RestLocalPos[tr] = tr.localPosition;
                }
            }
            m_IsSeparable = m_SubParts.Count > 1;
            m_Indexed = true;
        }

        public bool TryGetSubPart(string partName, out Transform partTransform)
        {
            EnsureIndexed();
            if (string.IsNullOrEmpty(partName))
            {
                partTransform = null;
                return false;
            }
            return m_SubParts.TryGetValue(partName, out partTransform) && partTransform != null;
        }

        /// <summary>
        /// Radial explode/join of separable sub-meshes for two-hand MR inspection (zero allocation after indexing).
        /// </summary>
        public void SetExploded(bool explode, float radialDistanceMeters = 0.045f)
        {
            EnsureIndexed();
            if (!m_IsSeparable || m_Exploded == explode) return;
            m_Exploded = explode;

            Vector3 center = Vector3.zero;
            int n = 0;
            foreach (var kv in m_RestLocalPos)
            {
                center += kv.Value;
                n++;
            }
            if (n > 0) center /= n;

            foreach (var kv in m_RestLocalPos)
            {
                var tr = kv.Key;
                if (tr == null) continue;
                if (!explode)
                {
                    tr.localPosition = kv.Value;
                }
                else
                {
                    Vector3 dir = kv.Value - center;
                    if (dir.sqrMagnitude < 1e-6f) dir = Vector3.up;
                    tr.localPosition = kv.Value + dir.normalized * radialDistanceMeters;
                }
            }
        }
    }
}
