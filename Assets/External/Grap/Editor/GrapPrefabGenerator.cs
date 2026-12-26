using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CardboardXR.Grap.Editor
{
    /// <summary>
    /// Generates URP Prefabs with LODGroup, Android-optimized BoxCollider, Rigidbody (kinematic/two-hand ready),
    /// and standard InteractionAnchors (GrabPoint_L, GrabPoint_R, TwoHandAnchor, Socket_Base, PourOrInteractTip)
    /// for all 64 model pairs in Assets/External/Grap/.
    /// </summary>
    public static class GrapPrefabGenerator
    {
        [Serializable]
        class ManifestRoot { public AssetEntry[] assets; }
        [Serializable]
        class AssetEntry
        {
            public string modelId;
            public string subject;
            public string titleVi;
            public string license;
            public LodEntry lod0;
            public LodEntry lod1;
            public TexEntry[] textures;
        }
        [Serializable]
        class LodEntry { public string path; public float[] dimensionsMeters; }
        [Serializable]
        class TexEntry { public string path; }

        static readonly Dictionary<string, string> SubjectFolders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "chemistry",   "Chemistry" },
            { "biology",     "Biology" },
            { "physics",     "Physics" },
            { "mathematics", "Mathematics" },
            { "geography",   "Geography" },
        };

        static readonly Dictionary<string, Color> SubjectColors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase)
        {
            { "chemistry",   new Color(0.76f, 0.88f, 0.96f, 1f) },
            { "biology",     new Color(0.84f, 0.44f, 0.44f, 1f) },
            { "physics",     new Color(0.42f, 0.72f, 0.88f, 1f) },
            { "mathematics", new Color(0.32f, 0.82f, 0.78f, 1f) },
            { "geography",   new Color(0.68f, 0.62f, 0.52f, 1f) },
        };

        public static void BuildAllGrapPrefabs()
        {
            string manifestPath = "Assets/External/Grap/Manifests/grap-models-manifest.json";
            if (!File.Exists(manifestPath))
            {
                Debug.LogError("[GrapPrefabGen] Missing manifest: " + manifestPath);
                return;
            }

            var root = JsonUtility.FromJson<ManifestRoot>(File.ReadAllText(manifestPath));
            if (root == null || root.assets == null)
            {
                Debug.LogError("[GrapPrefabGen] Failed to parse manifest JSON.");
                return;
            }

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            int created = 0;

            foreach (var asset in root.assets)
            {
                if (!SubjectFolders.TryGetValue(asset.subject, out var subjFolder)) continue;

                string prefDir = $"Assets/External/Grap/{subjFolder}/Prefabs";
                string matDir = $"Assets/External/Grap/{subjFolder}/Materials";
                Directory.CreateDirectory(prefDir);
                Directory.CreateDirectory(matDir);

                var lod0Model = AssetDatabase.LoadAssetAtPath<GameObject>(asset.lod0.path);
                var lod1Model = AssetDatabase.LoadAssetAtPath<GameObject>(asset.lod1.path);
                if (lod0Model == null || lod1Model == null)
                {
                    Debug.LogWarning($"[GrapPrefabGen] Skipping {asset.modelId}: model import not found ({asset.lod0.path})");
                    continue;
                }

                string safeName = asset.modelId.Replace('.', '_');

                // Create or reuse URP Material
                string matPath = $"{matDir}/{safeName}_URP.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(urpLit) { name = safeName + "_URP" };
                    Color baseCol = SubjectColors.TryGetValue(asset.subject, out var c) ? c : Color.white;
                    if (asset.textures != null && asset.textures.Length > 0)
                    {
                        var diffTex = AssetDatabase.LoadAssetAtPath<Texture2D>(asset.textures[0].path);
                        if (diffTex != null)
                        {
                            mat.SetTexture("_BaseMap", diffTex);
                            baseCol = Color.white;
                        }
                    }
                    mat.SetColor("_BaseColor", baseCol);
                    mat.SetFloat("_Smoothness", asset.subject == "chemistry" ? 0.65f : 0.42f);
                    AssetDatabase.CreateAsset(mat, matPath);
                }

                var go = new GameObject($"Grap_{safeName}");
                var lod0Inst = (GameObject)PrefabUtility.InstantiatePrefab(lod0Model, go.transform);
                lod0Inst.name = "LOD0";
                var lod1Inst = (GameObject)PrefabUtility.InstantiatePrefab(lod1Model, go.transform);
                lod1Inst.name = "LOD1";

                var r0 = lod0Inst.GetComponentsInChildren<Renderer>(true);
                var r1 = lod1Inst.GetComponentsInChildren<Renderer>(true);
                foreach (var r in r0) r.sharedMaterial = mat;
                foreach (var r in r1) r.sharedMaterial = mat;

                // Compute combined bounds for collider & two-hand anchors
                var bounds = new Bounds(Vector3.zero, new Vector3(0.2f, 0.2f, 0.2f));
                bool hasB = false;
                foreach (var r in r0)
                {
                    if (!hasB) { bounds = r.bounds; hasB = true; }
                    else bounds.Encapsulate(r.bounds);
                }

                // LODGroup (LOD0 >= 18% screen height, LOD1 >= 3% screen height, Culled < 3%)
                var lodGroup = go.AddComponent<LODGroup>();
                lodGroup.SetLODs(new[]
                {
                    new LOD(0.18f, r0),
                    new LOD(0.03f, r1)
                });
                lodGroup.RecalculateBounds();

                // Android-optimized BoxCollider + kinematic Rigidbody ready for two-hand MR grab/release
                var col = go.AddComponent<BoxCollider>();
                col.center = bounds.center;
                col.size = new Vector3(
                    Mathf.Max(0.02f, bounds.size.x),
                    Mathf.Max(0.02f, bounds.size.y),
                    Mathf.Max(0.02f, bounds.size.z));

                var rb = go.AddComponent<Rigidbody>();
                rb.useGravity = false;
                rb.isKinematic = true;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.Discrete;

                // Standard InteractionAnchors hierarchy for Business 10 (AuraHands) & Gemini
                var anchors = new GameObject("InteractionAnchors");
                anchors.transform.SetParent(go.transform, false);

                var gL = CreateAnchor(anchors.transform, "GrabPoint_L", bounds.center + new Vector3(-bounds.extents.x * 0.75f, 0f, 0f));
                var gR = CreateAnchor(anchors.transform, "GrabPoint_R", bounds.center + new Vector3(bounds.extents.x * 0.75f, 0f, 0f));
                var g2 = CreateAnchor(anchors.transform, "TwoHandAnchor", bounds.center);
                var gB = CreateAnchor(anchors.transform, "Socket_Base", new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
                var gT = CreateAnchor(anchors.transform, "InteractTip_Top", new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));

                var meta = go.AddComponent<CardboardXR.Grap.GrapInteractiveModel>();
                meta.ConfigureMetadata(asset.modelId, asset.subject, asset.license ?? "", gL, gR, g2, gB, gT);

                string prefPath = $"{prefDir}/Grap_{safeName}.prefab";
                PrefabUtility.SaveAsPrefabAsset(go, prefPath);
                UnityEngine.Object.DestroyImmediate(go);
                created++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[GrapPrefabGen] Generated {created}/{root.assets.Length} interactive URP Prefabs (LODGroup + BoxCollider + Rigidbody + InteractionAnchors).");
        }

        static Transform CreateAnchor(Transform parent, string name, Vector3 localPos)
        {
            var a = new GameObject(name);
            a.transform.SetParent(parent, false);
            a.transform.localPosition = localPos;
            return a.transform;
        }
    }
}
