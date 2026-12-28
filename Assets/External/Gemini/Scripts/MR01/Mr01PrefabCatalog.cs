using System;
using System.Collections.Generic;
using CardboardXR.Demos;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Runtime prefab catalog stored under Assets/External/Gemini/Resources/MR01/Mr01PrefabCatalog.asset.
    /// Keeps Assets/_Project/Resources/I13 at its exact 37-slot/33-prefab invariant for StemI13Check
    /// while making all authored MR-01 UI panels and Grap 3D lab models available at runtime & in APK builds.
    /// </summary>
    public sealed class Mr01PrefabCatalog : ScriptableObject
    {
        public const string ResourcePath = "MR01/Mr01PrefabCatalog";

        [Serializable]
        public struct Entry
        {
            public string key;
            public GameObject prefab;
        }

        [SerializeField] List<Entry> m_Entries = new List<Entry>();

        static Mr01PrefabCatalog s_Cached;
        static Dictionary<string, GameObject> s_Map;

        public IReadOnlyList<Entry> Entries => m_Entries;

        public void SetEntries(List<Entry> entries)
        {
            m_Entries = entries ?? new List<Entry>();
            InvalidateCache();
        }

        public static void InvalidateCache()
        {
            s_Cached = null;
            s_Map = null;
        }

        public static GameObject Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            EnsureLoaded();
            if (s_Map != null && s_Map.TryGetValue(key, out var prefab) && prefab != null)
                return prefab;
            return I13Prefab.Get(key);
        }

        public static bool Contains(string key) => Get(key) != null;

        static void EnsureLoaded()
        {
            if (s_Map != null) return;
            s_Map = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            s_Cached = Resources.Load<Mr01PrefabCatalog>(ResourcePath);
            if (!s_Cached || s_Cached.m_Entries == null) return;
            foreach (var entry in s_Cached.m_Entries)
            {
                if (!string.IsNullOrEmpty(entry.key) && entry.prefab != null)
                    s_Map[entry.key] = entry.prefab;
            }
        }
    }
}
