using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardboardXR.Gemini
{
    /// <summary>
    /// Strict exact-key anatomy adapter for Heart_Anatomy_MR01.prefab and NIH 3D organ prefabs.
    /// Enforces exact VH_M_* lookup (never falls back to nearest mesh), zero-GC MaterialPropertyBlock highlight,
    /// explode/join along radial directions, and vessel layer toggle/isolation.
    /// </summary>
    public sealed class GeminiAnatomyPrefabAdapter : MonoBehaviour
    {
        public enum LookupStatus
        {
            Ok,
            Missing,
            Duplicate,
            StaleSession,
            TopicMismatch
        }

        public readonly struct LookupResult
        {
            public readonly LookupStatus Status;
            public readonly string PartKey;
            public readonly string MeshName;
            public readonly Transform Node;
            public readonly Collider Collider;

            public LookupResult(LookupStatus status, string partKey, string meshName, Transform node, Collider collider)
            {
                Status = status;
                PartKey = partKey;
                MeshName = meshName;
                Node = node;
                Collider = collider;
            }
        }

        [SerializeField] int m_TopicId = 5;
        [SerializeField] Color m_HighlightColor = new Color(1f, 0.72f, 0.25f, 1f);

        readonly Dictionary<string, List<Transform>> m_ByPartKey = new Dictionary<string, List<Transform>>(StringComparer.Ordinal);
        readonly Dictionary<Transform, Vector3> m_RestLocalPos = new Dictionary<Transform, Vector3>();
        readonly Dictionary<Transform, Vector3> m_ExplodeLocalDelta = new Dictionary<Transform, Vector3>();

        Transform m_CoreLod0;
        Transform m_VesselsLod0;
        Transform m_VesselsLod1;
        Renderer m_HighlightedRenderer;
        MaterialPropertyBlock m_Block;
        bool m_Indexed;
        bool m_Separated;

        public int TopicId => m_TopicId;
        public bool IsSeparated => m_Separated;

        public void EnsureIndexed()
        {
            if (m_Indexed) return;
            m_ByPartKey.Clear();
            m_RestLocalPos.Clear();
            m_ExplodeLocalDelta.Clear();

            var lod0 = transform.Find("LOD0");
            var lod1 = transform.Find("LOD1");
            if (lod0 != null)
            {
                m_CoreLod0 = lod0.Find("HeartCore_LOD0");
                m_VesselsLod0 = lod0.Find("HeartVessels_LOD0");
            }
            if (lod1 != null)
                m_VesselsLod1 = lod1.Find("HeartVessels_LOD1");

            Transform searchRoot = lod0 != null ? lod0 : transform;
            Vector3 centerWorld = transform.position;
            var anchor = transform.Find("InteractionAnchors/ExplodeOrigin");
            if (anchor != null) centerWorld = anchor.position;

            foreach (var mf in searchRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                string meshName = mf.name;
                string key = meshName.StartsWith("VH_M_", StringComparison.Ordinal) ? meshName.Substring(5) : meshName;
                if (!m_ByPartKey.TryGetValue(key, out var list))
                {
                    list = new List<Transform>(1);
                    m_ByPartKey[key] = list;
                }
                list.Add(mf.transform);
                m_RestLocalPos[mf.transform] = mf.transform.localPosition;

                var mr = mf.GetComponent<Renderer>();
                Vector3 dirWorld = (mr != null ? mr.bounds.center : mf.transform.position) - centerWorld;
                if (dirWorld.sqrMagnitude < 1e-8f) dirWorld = Vector3.up;
                Vector3 localDelta = mf.transform.parent != null
                    ? mf.transform.parent.InverseTransformVector(dirWorld.normalized * 0.045f)
                    : dirWorld.normalized * 0.045f;
                m_ExplodeLocalDelta[mf.transform] = localDelta;
            }
            m_Indexed = true;
        }

        public LookupResult TryResolvePart(string partKeyOrMeshName, string activeSessionId = null, string requestSessionId = null, int? requestTopicId = null)
        {
            if (activeSessionId != null && requestSessionId != null && !string.Equals(activeSessionId, requestSessionId, StringComparison.Ordinal))
                return new LookupResult(LookupStatus.StaleSession, partKeyOrMeshName, null, null, null);
            if (requestTopicId.HasValue && requestTopicId.Value != m_TopicId)
                return new LookupResult(LookupStatus.TopicMismatch, partKeyOrMeshName, null, null, null);
            if (string.IsNullOrEmpty(partKeyOrMeshName))
                return new LookupResult(LookupStatus.Missing, partKeyOrMeshName, null, null, null);

            EnsureIndexed();
            string key = partKeyOrMeshName.StartsWith("VH_M_", StringComparison.Ordinal)
                ? partKeyOrMeshName.Substring(5)
                : partKeyOrMeshName;

            if (!m_ByPartKey.TryGetValue(key, out var matches) || matches == null || matches.Count == 0)
                return new LookupResult(LookupStatus.Missing, key, null, null, null);
            if (matches.Count > 1)
                return new LookupResult(LookupStatus.Duplicate, key, null, null, null);

            var node = matches[0];
            return new LookupResult(LookupStatus.Ok, key, node.name, node, node.GetComponent<Collider>());
        }

        public LookupStatus SelectAndHighlight(string partKeyOrMeshName)
        {
            var res = TryResolvePart(partKeyOrMeshName);
            ClearHighlight();
            if (res.Status != LookupStatus.Ok || res.Node == null)
                return res.Status;

            if (res.Node.TryGetComponent<Renderer>(out var r))
            {
                m_Block ??= new MaterialPropertyBlock();
                m_Block.SetColor("_BaseColor", m_HighlightColor);
                r.SetPropertyBlock(m_Block);
                m_HighlightedRenderer = r;
            }
            return LookupStatus.Ok;
        }

        public void ClearHighlight()
        {
            if (m_HighlightedRenderer != null)
            {
                m_HighlightedRenderer.SetPropertyBlock(null);
                m_HighlightedRenderer = null;
            }
        }

        public void SetSeparated(bool separated)
        {
            EnsureIndexed();
            m_Separated = separated;
            foreach (var kv in m_RestLocalPos)
            {
                if (kv.Key == null) continue;
                kv.Key.localPosition = kv.Value + (separated ? m_ExplodeLocalDelta[kv.Key] : Vector3.zero);
            }
        }

        public void SetVesselsVisible(bool visible)
        {
            EnsureIndexed();
            if (m_VesselsLod0 != null) m_VesselsLod0.gameObject.SetActive(visible);
            if (m_VesselsLod1 != null) m_VesselsLod1.gameObject.SetActive(visible);
        }

        public void IsolateVessels(bool vesselsOnly)
        {
            EnsureIndexed();
            if (vesselsOnly) SetVesselsVisible(true);
            if (m_CoreLod0 != null) m_CoreLod0.gameObject.SetActive(!vesselsOnly);
        }
    }
}
