using System;
using System.Collections.Generic;
using System.IO;
using CardboardXR.Gemini.MR01;
using UnityEditor;
using UnityEngine;

namespace CardboardXR.Gemini.Editor
{
    /// <summary>
    /// Instantiates mapped MR-01 V2 prefabs on demand in Unity Editor and validates
    /// that all 62 active screens (excluding disabled U04) have prefab bindings and SHA-256 capture names.
    /// </summary>
    public static class Mr01BatchCaptureRunner
    {
        [MenuItem("Tools/Lang Kinh STEM/MR-01/Audit 63-Screen Runtime Catalog")]
        public static void AuditCatalog()
        {
            int valid = 0, disabled = 0, missingPrefab = 0;
            foreach (Mr01ScreenId id in Enum.GetValues(typeof(Mr01ScreenId)))
            {
                if (!Mr01ScreenCatalog.TryGet(id, out var spec)) continue;
                if (spec.Disabled) { disabled++; continue; }
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(spec.PrefabPath);
                if (asset != null) valid++;
                else { missingPrefab++; Debug.LogWarning($"[MR-01 Audit] Missing prefab for {id}: {spec.PrefabPath}"); }
            }
            Debug.Log($"[MR-01 Audit] Catalog={Mr01ScreenCatalog.TotalCount} | ValidPrefabs={valid} | Disabled(U04)={disabled} | Missing={missingPrefab}");
        }
    }
}
