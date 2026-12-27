using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardboardXR.Grap
{
    public enum GrapInteractionRole
    {
        Generic = 0,
        LabBench = 1,
        Cabinet = 2,
        VesselWithCap = 3,
        LiquidVessel = 4,
        DissectionTool = 5,
        SeparableOrgan = 6,
        Molecule = 7,
        Apparatus = 8
    }

    /// <summary>
    /// Honest capability contract (Issue #5): distinguishes predefined anatomical region separation
    /// from unsupported arbitrary free-form mesh slicing.
    /// </summary>
    public enum GrapDissectionMode
    {
        None = 0,
        PredefinedRegionSeparation = 1
    }

    /// <summary>
    /// Lightweight runtime catalog & two-hand interaction metadata for all 64 Grap URP Prefabs.
    /// Synchronizes separable sub-parts across both LOD0 and LOD1 hierarchies deterministically.
    /// Decoupled from Core/Scenes (API 0.2 safe) so Gemini (UI_MR01) and Business 10 (AuraHands)
    /// can query prefabs, sub-part names, sockets, caps, predefined cut regions, and tabletop gravity.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GrapInteractiveModel : MonoBehaviour
    {
        [Header("Grap Asset Identity (synced with grap-models-manifest.json)")]
        [SerializeField] string m_ModelId;
        [SerializeField] string m_Subject;
        [SerializeField] string m_License;
        [SerializeField] GrapInteractionRole m_Role = GrapInteractionRole.Generic;
        [SerializeField] GrapDissectionMode m_DissectionMode = GrapDissectionMode.None;
        [SerializeField] Vector3 m_DimensionsMeters = new Vector3(0.2f, 0.2f, 0.2f);
        [SerializeField] bool m_IsSeparable = true;
        [SerializeField] string m_CapPartName = "";

        [Header("Standard Interaction Anchors (Business 10 AuraHands / Gemini)")]
        [SerializeField] Transform m_GrabPointLeft;
        [SerializeField] Transform m_GrabPointRight;
        [SerializeField] Transform m_TwoHandAnchor;
        [SerializeField] Transform m_SocketBase;
        [SerializeField] Transform m_InteractTipTop;
        [SerializeField] Transform m_TabletopSurface;

        readonly Dictionary<string, Transform> m_SubParts = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Transform> m_Lod1Parts = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<Transform, Vector3> m_RestLocalPos = new Dictionary<Transform, Vector3>();
        readonly Dictionary<Transform, Quaternion> m_RestLocalRot = new Dictionary<Transform, Quaternion>();
        readonly HashSet<string> m_DetachedParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> m_CutRegionsCache = new List<string>();
        bool m_Indexed;
        bool m_Exploded;
        bool m_CapOpen;

        public string ModelId => m_ModelId;
        public string Subject => m_Subject;
        public string License => m_License;
        public GrapInteractionRole Role => m_Role;
        public GrapDissectionMode DissectionMode => m_DissectionMode;
        public bool SupportsFreeFormMeshCutting => false;
        public Vector3 DimensionsMeters => m_DimensionsMeters;
        public bool IsSeparable => m_IsSeparable;
        public bool IsExploded => m_Exploded;
        public string CapPartName => m_CapPartName;
        public bool HasDetachableCap => !string.IsNullOrEmpty(m_CapPartName);
        public bool IsCapOpen => m_CapOpen;

        public Transform GrabPointLeft => m_GrabPointLeft;
        public Transform GrabPointRight => m_GrabPointRight;
        public Transform TwoHandAnchor => m_TwoHandAnchor;
        public Transform SocketBase => m_SocketBase;
        public Transform InteractTipTop => m_InteractTipTop;
        public Transform TabletopSurface => m_TabletopSurface;
        public IReadOnlyCollection<string> SubPartNames { get { EnsureIndexed(); return m_SubParts.Keys; } }
        public IReadOnlyList<string> PredefinedCutRegions
        {
            get
            {
                EnsureIndexed();
                return m_DissectionMode == GrapDissectionMode.PredefinedRegionSeparation
                    ? m_CutRegionsCache
                    : Array.Empty<string>();
            }
        }

        public void ConfigureMetadata(string modelId, string subject, string license,
            Transform grabL, Transform grabR, Transform twoHand, Transform socketBase, Transform tipTop)
        {
            ConfigureMetadataV25(modelId, subject, license, GrapInteractionRole.Generic,
                GrapDissectionMode.None, m_DimensionsMeters, "", grabL, grabR, twoHand, socketBase, tipTop, null);
        }

        public void ConfigureMetadataV25(
            string modelId,
            string subject,
            string license,
            GrapInteractionRole role,
            GrapDissectionMode dissectionMode,
            Vector3 dimensionsMeters,
            string capPartName,
            Transform grabL,
            Transform grabR,
            Transform twoHand,
            Transform socketBase,
            Transform tipTop,
            Transform tabletopSurface)
        {
            m_ModelId = modelId;
            m_Subject = subject;
            m_License = license;
            m_Role = role;
            m_DissectionMode = dissectionMode;
            m_DimensionsMeters = dimensionsMeters;
            m_CapPartName = capPartName ?? "";
            m_GrabPointLeft = grabL;
            m_GrabPointRight = grabR;
            m_TwoHandAnchor = twoHand;
            m_SocketBase = socketBase;
            m_InteractTipTop = tipTop;
            m_TabletopSurface = tabletopSurface;
        }

        public void EnsureIndexed()
        {
            if (m_Indexed) return;
            m_SubParts.Clear();
            m_Lod1Parts.Clear();
            m_RestLocalPos.Clear();
            m_RestLocalRot.Clear();
            m_CutRegionsCache.Clear();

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
                    m_RestLocalRot[tr] = tr.localRotation;
                    m_CutRegionsCache.Add(tr.name);
                }
            }

            var lod1 = transform.Find("LOD1");
            if (lod1 != null)
            {
                foreach (var mf in lod1.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    var tr = mf.transform;
                    if (!m_Lod1Parts.ContainsKey(tr.name))
                    {
                        m_Lod1Parts[tr.name] = tr;
                        m_RestLocalPos[tr] = tr.localPosition;
                        m_RestLocalRot[tr] = tr.localRotation;
                    }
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

        public bool TryGetLod1SubPart(string partName, out Transform partTransform)
        {
            EnsureIndexed();
            if (string.IsNullOrEmpty(partName))
            {
                partTransform = null;
                return false;
            }
            return m_Lod1Parts.TryGetValue(partName, out partTransform) && partTransform != null;
        }

        /// <summary>
        /// Detaches a predefined anatomical/mechanical sub-part cleanly across both LOD0 and LOD1.
        /// </summary>
        public bool TryDetachSubPart(string partName, Vector3 localOffset)
        {
            if (!TryGetSubPart(partName, out var tr) || !m_RestLocalPos.TryGetValue(tr, out var rest))
                return false;
            tr.localPosition = rest + localOffset;
            if (m_Lod1Parts.TryGetValue(partName, out var lod1Tr) && lod1Tr != null &&
                m_RestLocalPos.TryGetValue(lod1Tr, out var lod1Rest))
            {
                lod1Tr.localPosition = lod1Rest + localOffset;
            }
            m_DetachedParts.Add(partName);
            if (!string.IsNullOrEmpty(m_CapPartName) && string.Equals(partName, m_CapPartName, StringComparison.OrdinalIgnoreCase))
                m_CapOpen = true;
            return true;
        }

        public bool TryReattachSubPart(string partName)
        {
            if (!TryGetSubPart(partName, out var tr) || !m_RestLocalPos.TryGetValue(tr, out var rest))
                return false;
            tr.localPosition = rest;
            if (m_RestLocalRot.TryGetValue(tr, out var rot)) tr.localRotation = rot;
            if (m_Lod1Parts.TryGetValue(partName, out var lod1Tr) && lod1Tr != null &&
                m_RestLocalPos.TryGetValue(lod1Tr, out var lod1Rest))
            {
                lod1Tr.localPosition = lod1Rest;
                if (m_RestLocalRot.TryGetValue(lod1Tr, out var lod1Rot)) lod1Tr.localRotation = lod1Rot;
            }
            m_DetachedParts.Remove(partName);
            if (!string.IsNullOrEmpty(m_CapPartName) && string.Equals(partName, m_CapPartName, StringComparison.OrdinalIgnoreCase))
                m_CapOpen = false;
            return true;
        }

        public void ReattachAllSubParts()
        {
            EnsureIndexed();
            foreach (var kv in m_RestLocalPos)
            {
                if (kv.Key == null) continue;
                kv.Key.localPosition = kv.Value;
                if (m_RestLocalRot.TryGetValue(kv.Key, out var rot)) kv.Key.localRotation = rot;
            }
            m_DetachedParts.Clear();
            m_Exploded = false;
            m_CapOpen = false;
        }

        public bool TryOpenCap() =>
            HasDetachableCap && TryDetachSubPart(m_CapPartName, new Vector3(0.06f, 0.045f, 0f));

        public bool TryCloseCap() =>
            HasDetachableCap && TryReattachSubPart(m_CapPartName);

        /// <summary>
        /// Aligns this prefab's Socket_Base flush onto a confirmed world plane or bench socket point.
        /// </summary>
        public void SnapBaseToWorldSurface(Vector3 surfaceWorldPoint, Vector3 surfaceNormal)
        {
            var up = surfaceNormal.sqrMagnitude > 1e-4f ? surfaceNormal.normalized : Vector3.up;
            var forward = Vector3.ProjectOnPlane(transform.forward, up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(Vector3.forward, up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.right;
            transform.rotation = Quaternion.LookRotation(forward.normalized, up);

            Vector3 baseOffset = m_SocketBase != null
                ? m_SocketBase.position - transform.position
                : Vector3.zero;
            transform.position = surfaceWorldPoint - baseOffset;
        }

        /// <summary>
        /// Switches Rigidbody between kinematic grab mode and continuous tabletop gravity release.
        /// </summary>
        public bool SetTabletopDynamicGravity(bool dynamicGravity)
        {
            var rb = GetComponent<Rigidbody>();
            if (rb == null) return false;
            if (dynamicGravity)
            {
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.WakeUp();
            }
            else
            {
                rb.useGravity = false;
                rb.isKinematic = true;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            return true;
        }

        /// <summary>
        /// Radial explode/join of separable sub-meshes across both LOD0 and LOD1.
        /// </summary>
        public void SetExploded(bool explode, float radialDistanceMeters = 0.045f)
        {
            EnsureIndexed();
            if (!m_IsSeparable || m_Exploded == explode) return;
            m_Exploded = explode;

            Vector3 center = Vector3.zero;
            int n = 0;
            foreach (var kv in m_SubParts)
            {
                if (kv.Value == null) continue;
                var mf = kv.Value.GetComponent<MeshFilter>();
                center += mf != null && mf.sharedMesh != null
                    ? kv.Value.localPosition + mf.sharedMesh.bounds.center
                    : kv.Value.localPosition;
                n++;
            }
            if (n > 0) center /= n;

            foreach (var kv in m_SubParts)
            {
                var tr = kv.Value;
                if (tr == null || !m_RestLocalPos.TryGetValue(tr, out var rest)) continue;
                Vector3 offset = Vector3.zero;
                if (explode)
                {
                    var mf = tr.GetComponent<MeshFilter>();
                    Vector3 partCenter = mf != null && mf.sharedMesh != null
                        ? rest + mf.sharedMesh.bounds.center
                        : rest;
                    Vector3 dir = partCenter - center;
                    if (dir.sqrMagnitude < 1e-6f) dir = Vector3.up;
                    offset = dir.normalized * radialDistanceMeters;
                }
                tr.localPosition = rest + offset;
                if (m_Lod1Parts.TryGetValue(kv.Key, out var lod1Tr) && lod1Tr != null &&
                    m_RestLocalPos.TryGetValue(lod1Tr, out var lod1Rest))
                {
                    lod1Tr.localPosition = lod1Rest + offset;
                }
            }
        }
    }
}
