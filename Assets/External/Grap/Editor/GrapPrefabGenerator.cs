using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CardboardXR.Grap.Editor
{
    /// <summary>
    /// Generates URP Prefabs with real per-object child meshes split from multi-object OBJ sources
    /// (without modifying a single byte of the SHA-256 locked .obj source files), LODGroup across
    /// synchronized LOD0/LOD1 parts, Android BoxColliders, kinematic Rigidbody, InteractionAnchors,
    /// and exports grap-scene-bindings-v25.json + verifies runtime instantiation/cap/region APIs.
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

        [Serializable]
        class SceneBindingManifest
        {
            public string version = "v25";
            public string dissectionHonestyNote = "Separable organs support PredefinedRegionSeparation only; arbitrary free-form mesh slicing is NOT implemented.";
            public List<SceneBindingEntry> prefabs = new List<SceneBindingEntry>();
        }

        [Serializable]
        class SceneBindingEntry
        {
            public string modelId;
            public string subject;
            public string titleVi;
            public string prefabPath;
            public string role;
            public string dissectionMode;
            public bool supportsFreeFormMeshCutting;
            public string capPartName;
            public float[] dimensionsMeters;
            public int subPartCount;
            public string[] sampleSubParts;
        }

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

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                Debug.LogError("[GrapPrefabGen] Universal Render Pipeline/Lit shader not found; refusing Built-in fallback.");
                return;
            }

            var bindings = new SceneBindingManifest();
            int created = 0;
            int splitModels = 0;

            foreach (var asset in root.assets)
            {
                if (!SubjectFolders.TryGetValue(asset.subject, out var subjFolder)) continue;

                string prefDir = $"Assets/External/Grap/{subjFolder}/Prefabs";
                string matDir = $"Assets/External/Grap/{subjFolder}/Materials";
                string splitDir = $"Assets/External/Grap/{subjFolder}/SplitMeshes";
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

                // Create or verify URP Material (always URP/Lit)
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
                else if (mat.shader != urpLit)
                {
                    mat.shader = urpLit;
                    EditorUtility.SetDirty(mat);
                }

                var go = new GameObject($"Grap_{safeName}");

                // Split multi-object OBJ into real per-part child GameObjects if Unity merged `o` groups
                GameObject lod0Inst = TryBuildSplitObjHierarchy(asset.lod0.path, $"{splitDir}/{safeName}_LOD0_Parts.asset", "LOD0", go.transform, mat, out bool wasSplit0);
                if (lod0Inst == null)
                {
                    lod0Inst = (GameObject)PrefabUtility.InstantiatePrefab(lod0Model, go.transform);
                    lod0Inst.name = "LOD0";
                    foreach (var r in lod0Inst.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = mat;
                }
                else if (wasSplit0)
                {
                    splitModels++;
                }

                GameObject lod1Inst = TryBuildSplitObjHierarchy(asset.lod1.path, $"{splitDir}/{safeName}_LOD1_Parts.asset", "LOD1", go.transform, mat, out _);
                if (lod1Inst == null)
                {
                    lod1Inst = (GameObject)PrefabUtility.InstantiatePrefab(lod1Model, go.transform);
                    lod1Inst.name = "LOD1";
                    foreach (var r in lod1Inst.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = mat;
                }

                var r0 = lod0Inst.GetComponentsInChildren<Renderer>(true);
                var r1 = lod1Inst.GetComponentsInChildren<Renderer>(true);

                // Compute combined bounds for collider & two-hand anchors
                var bounds = new Bounds(Vector3.zero, new Vector3(0.2f, 0.2f, 0.2f));
                bool hasB = false;
                foreach (var r in r0)
                {
                    if (!hasB) { bounds = r.bounds; hasB = true; }
                    else bounds.Encapsulate(r.bounds);
                }

                // Collect sub-parts & classify role/dissection/cap
                var subPartNames = new List<string>();
                string capPartName = "";
                foreach (var mf in lod0Inst.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    string n = mf.transform.name;
                    if (!subPartNames.Contains(n)) subPartNames.Add(n);
                    if (string.IsNullOrEmpty(capPartName) &&
                        (n.IndexOf("stopper", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         n.IndexOf("cap", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         n.IndexOf("lid", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        capPartName = n;
                    }
                }

                ClassifyAsset(asset.modelId, asset.subject, subPartNames.Count, capPartName, out var role, out var dissection);

                // Add lightweight per-part BoxColliders for detachable caps, surgical tools, and separable organs (<= 64 parts)
                bool addSubColliders =
                    role == GrapInteractionRole.VesselWithCap ||
                    role == GrapInteractionRole.DissectionTool ||
                    (dissection == GrapDissectionMode.PredefinedRegionSeparation && subPartNames.Count > 1 && subPartNames.Count <= 64);

                if (addSubColliders)
                {
                    foreach (var mf in lod0Inst.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh == null) continue;
                        bool isCap = !string.IsNullOrEmpty(capPartName) &&
                                     string.Equals(mf.transform.name, capPartName, StringComparison.OrdinalIgnoreCase);
                        if (role == GrapInteractionRole.VesselWithCap && !isCap) continue;
                        if (mf.gameObject.GetComponent<Collider>() == null)
                        {
                            var bc = mf.gameObject.AddComponent<BoxCollider>();
                            var mb = mf.sharedMesh.bounds;
                            bc.center = mb.center;
                            bc.size = new Vector3(
                                Mathf.Max(0.015f, mb.size.x),
                                Mathf.Max(0.015f, mb.size.y),
                                Mathf.Max(0.015f, mb.size.z));
                        }
                    }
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
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

                // Standard InteractionAnchors hierarchy for Business 10 (AuraHands) & Gemini
                var anchors = new GameObject("InteractionAnchors");
                anchors.transform.SetParent(go.transform, false);

                var gL = CreateAnchor(anchors.transform, "GrabPoint_L", bounds.center + new Vector3(-bounds.extents.x * 0.75f, 0f, 0f));
                var gR = CreateAnchor(anchors.transform, "GrabPoint_R", bounds.center + new Vector3(bounds.extents.x * 0.75f, 0f, 0f));
                var g2 = CreateAnchor(anchors.transform, "TwoHandAnchor", bounds.center);
                var gB = CreateAnchor(anchors.transform, "Socket_Base", new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
                var gT = CreateAnchor(anchors.transform, "InteractTip_Top", new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
                Transform gTable = null;
                if (role == GrapInteractionRole.LabBench || role == GrapInteractionRole.Cabinet ||
                    asset.modelId.IndexOf("tray", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    gTable = CreateAnchor(anchors.transform, "TabletopSurface", new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
                }

                var meta = go.AddComponent<CardboardXR.Grap.GrapInteractiveModel>();
                meta.ConfigureMetadataV25(
                    asset.modelId, asset.subject, asset.license ?? "",
                    role, dissection, col.size, capPartName,
                    gL, gR, g2, gB, gT, gTable);

                Vector3 colSize = col.size;
                string prefPath = $"{prefDir}/Grap_{safeName}.prefab";
                PrefabUtility.SaveAsPrefabAsset(go, prefPath);
                UnityEngine.Object.DestroyImmediate(go);
                created++;

                var sample = new List<string>();
                for (int i = 0; i < Mathf.Min(8, subPartNames.Count); i++) sample.Add(subPartNames[i]);
                bindings.prefabs.Add(new SceneBindingEntry
                {
                    modelId = asset.modelId,
                    subject = asset.subject,
                    titleVi = asset.titleVi ?? asset.modelId,
                    prefabPath = prefPath,
                    role = role.ToString(),
                    dissectionMode = dissection.ToString(),
                    supportsFreeFormMeshCutting = false,
                    capPartName = capPartName,
                    dimensionsMeters = new[]
                    {
                        (float)Math.Round(colSize.x, 4),
                        (float)Math.Round(colSize.y, 4),
                        (float)Math.Round(colSize.z, 4)
                    },
                    subPartCount = subPartNames.Count,
                    sampleSubParts = sample.ToArray()
                });
            }

            string bindingOut = "Assets/External/Grap/Manifests/grap-scene-bindings-v25.json";
            File.WriteAllText(bindingOut, JsonUtility.ToJson(bindings, true), new UTF8Encoding(false));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[GrapPrefabGen] Updated {created}/{root.assets.Length} V25 URP Prefabs ({splitModels} multi-part OBJ split) and wrote {bindingOut}.");

            VerifyKeyPrefabsRuntime();
        }

        static void VerifyKeyPrefabsRuntime()
        {
            VerifyPrefab("Assets/External/Grap/Chemistry/Prefabs/Grap_chem_volumetric_flask_250ml_separable.prefab", expectCap: true, expectRegion: null);
            VerifyPrefab("Assets/External/Grap/Biology/Prefabs/Grap_bio_hra_heart_4chamber_separable.prefab", expectCap: false, expectRegion: "VH_F_left_ventricle");
            VerifyPrefab("Assets/External/Grap/Biology/Prefabs/Grap_bio_surgical_dissection_kit_separable.prefab", expectCap: false, expectRegion: "Tool_Scalpel_Blade");
        }

        static void VerifyPrefab(string prefabPath, bool expectCap, string expectRegion)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (asset == null) throw new Exception($"[GrapVerify] Missing prefab {prefabPath}");
            var inst = UnityEngine.Object.Instantiate(asset);
            try
            {
                var model = inst.GetComponent<GrapInteractiveModel>();
                if (model == null) throw new Exception($"[GrapVerify] Missing GrapInteractiveModel on {prefabPath}");
                model.EnsureIndexed();
                if (model.SubPartNames.Count < 2)
                    throw new Exception($"[GrapVerify] Expected >=2 sub-parts on {prefabPath}, got {model.SubPartNames.Count}");

                if (expectCap)
                {
                    if (!model.HasDetachableCap || !model.TryGetSubPart(model.CapPartName, out var capTr))
                        throw new Exception($"[GrapVerify] Missing detachable cap on {prefabPath}");
                    Vector3 restPos = capTr.localPosition;
                    if (!model.TryOpenCap() || !model.IsCapOpen || (capTr.localPosition - restPos).sqrMagnitude < 1e-5f)
                        throw new Exception($"[GrapVerify] TryOpenCap failed on {prefabPath}");
                    if (model.TryGetLod1SubPart(model.CapPartName, out var capLod1) && capLod1.localPosition == Vector3.zero)
                        Debug.Log($"[GrapVerify] Note: LOD1 cap synced at {capLod1.localPosition}");
                    if (!model.TryCloseCap() || model.IsCapOpen || (capTr.localPosition - restPos).sqrMagnitude > 1e-6f)
                        throw new Exception($"[GrapVerify] TryCloseCap failed on {prefabPath}");
                    Debug.Log($"[GrapVerify] PASS cap open/close on {model.ModelId} ({model.CapPartName}, {model.SubPartNames.Count} parts)");
                }

                if (!string.IsNullOrEmpty(expectRegion))
                {
                    if (!model.TryGetSubPart(expectRegion, out var partTr))
                        throw new Exception($"[GrapVerify] Missing region {expectRegion} on {prefabPath}");
                    Vector3 rest = partTr.localPosition;
                    if (!model.TryDetachSubPart(expectRegion, new Vector3(0f, 0.05f, 0f)) || (partTr.localPosition - rest).sqrMagnitude < 1e-5f)
                        throw new Exception($"[GrapVerify] TryDetachSubPart failed for {expectRegion}");
                    if (!model.TryReattachSubPart(expectRegion) || (partTr.localPosition - rest).sqrMagnitude > 1e-6f)
                        throw new Exception($"[GrapVerify] TryReattachSubPart failed for {expectRegion}");
                    model.SetExploded(true);
                    model.SetExploded(false);
                    Debug.Log($"[GrapVerify] PASS region detach/reattach/explode on {model.ModelId} ({expectRegion}, {model.SubPartNames.Count} parts)");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(inst);
            }
        }

        // Parses Wavefront OBJ `o <name>` groups (when >= 2 distinct objects exist) into real Unity Mesh sub-assets
        // without touching the original SHA-256 locked .obj file. Uses Unity's left-handed (-x, y, z) convention.
        static GameObject TryBuildSplitObjHierarchy(string objAssetPath, string meshContainerAssetPath, string lodName,
            Transform parent, Material mat, out bool didSplit)
        {
            didSplit = false;
            if (!objAssetPath.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) || !File.Exists(objAssetPath))
                return null;

            var verts = new List<Vector3>(2048);
            var uvs = new List<Vector2>(2048);
            var norms = new List<Vector3>(2048);
            var groupOrder = new List<string>();
            var groupFaces = new Dictionary<string, List<(int v, int vt, int vn)>>(StringComparer.Ordinal);
            string currentGroup = null;

            var inv = CultureInfo.InvariantCulture;
            using (var sr = new StreamReader(objAssetPath, Encoding.UTF8))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (line.Length < 2) continue;
                    char c0 = line[0];
                    if (c0 == '#') continue;
                    if (c0 == 'o' && line[1] == ' ')
                    {
                        string name = line.Substring(2).Trim();
                        if (string.IsNullOrEmpty(name)) name = "Part";
                        // Cap extreme 283-region Allen brain into clean L/R/Mid anatomical hemispheres so Android draw calls stay lean
                        if (objAssetPath.IndexOf("hra_brain_allen", StringComparison.OrdinalIgnoreCase) >= 0)
                            name = MapBrainRegion(name);
                        currentGroup = name;
                        if (!groupFaces.ContainsKey(currentGroup))
                        {
                            groupFaces[currentGroup] = new List<(int, int, int)>(256);
                            groupOrder.Add(currentGroup);
                        }
                    }
                    else if (c0 == 'v')
                    {
                        char c1 = line[1];
                        if (c1 == ' ')
                        {
                            var p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            if (p.Length >= 4)
                            {
                                float x = float.Parse(p[1], inv);
                                float y = float.Parse(p[2], inv);
                                float z = float.Parse(p[3], inv);
                                verts.Add(new Vector3(-x, y, z)); // OBJ right-handed -> Unity left-handed
                            }
                        }
                        else if (c1 == 't' && line.Length > 2 && line[2] == ' ')
                        {
                            var p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            if (p.Length >= 3)
                                uvs.Add(new Vector2(float.Parse(p[1], inv), float.Parse(p[2], inv)));
                        }
                        else if (c1 == 'n' && line.Length > 2 && line[2] == ' ')
                        {
                            var p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            if (p.Length >= 4)
                                norms.Add(new Vector3(-float.Parse(p[1], inv), float.Parse(p[2], inv), float.Parse(p[3], inv)));
                        }
                    }
                    else if (c0 == 'f' && line[1] == ' ')
                    {
                        if (currentGroup == null)
                        {
                            currentGroup = "default";
                            groupFaces[currentGroup] = new List<(int, int, int)>(256);
                            groupOrder.Add(currentGroup);
                        }
                        var p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (p.Length < 4) continue;
                        var poly = new (int v, int vt, int vn)[p.Length - 1];
                        for (int i = 1; i < p.Length; i++)
                            poly[i - 1] = ParseFaceToken(p[i], verts.Count, uvs.Count, norms.Count);

                        var list = groupFaces[currentGroup];
                        // Fan triangulation with reversed winding (0, i+1, i) to match -x flip
                        for (int i = 1; i < poly.Length - 1; i++)
                        {
                            list.Add(poly[0]);
                            list.Add(poly[i + 1]);
                            list.Add(poly[i]);
                        }
                    }
                }
            }

            // Count non-empty face groups
            var nonEmpty = new List<string>();
            foreach (var g in groupOrder)
                if (groupFaces[g].Count >= 3) nonEmpty.Add(g);

            if (nonEmpty.Count < 2)
                return null;

            string dir = Path.GetDirectoryName(meshContainerAssetPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            // Replace container cleanly if regenerating
            if (AssetDatabase.LoadMainAssetAtPath(meshContainerAssetPath) != null)
                AssetDatabase.DeleteAsset(meshContainerAssetPath);

            var rootGo = new GameObject(lodName);
            rootGo.transform.SetParent(parent, false);
            Mesh mainMesh = null;

            foreach (var partName in nonEmpty)
            {
                var tris = groupFaces[partName];
                var outVerts = new List<Vector3>(tris.Count);
                var outUvs = new List<Vector2>(tris.Count);
                var outNorms = new List<Vector3>(tris.Count);
                var outIndices = new int[tris.Count];
                var vertMap = new Dictionary<(int, int, int), int>(tris.Count);
                bool hasUv = uvs.Count > 0;
                bool hasNorm = norms.Count > 0;

                for (int i = 0; i < tris.Count; i++)
                {
                    var key = tris[i];
                    if (!vertMap.TryGetValue(key, out int idx))
                    {
                        idx = outVerts.Count;
                        vertMap[key] = idx;
                        outVerts.Add(key.v >= 0 && key.v < verts.Count ? verts[key.v] : Vector3.zero);
                        if (hasUv) outUvs.Add(key.vt >= 0 && key.vt < uvs.Count ? uvs[key.vt] : Vector2.zero);
                        if (hasNorm) outNorms.Add(key.vn >= 0 && key.vn < norms.Count ? norms[key.vn] : Vector3.up);
                    }
                    outIndices[i] = idx;
                }

                var mesh = new Mesh { name = partName };
                if (outVerts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(outVerts);
                if (hasUv && outUvs.Count == outVerts.Count) mesh.SetUVs(0, outUvs);
                mesh.SetTriangles(outIndices, 0);
                if (hasNorm && outNorms.Count == outVerts.Count) mesh.SetNormals(outNorms);
                else mesh.RecalculateNormals();
                mesh.RecalculateBounds();

                if (mainMesh == null)
                {
                    mainMesh = mesh;
                    AssetDatabase.CreateAsset(mainMesh, meshContainerAssetPath);
                }
                else
                {
                    AssetDatabase.AddObjectToAsset(mesh, mainMesh);
                }

                var child = new GameObject(partName);
                child.transform.SetParent(rootGo.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                child.AddComponent<MeshRenderer>().sharedMaterial = mat;
            }

            didSplit = true;
            return rootGo;
        }

        static string MapBrainRegion(string rawName)
        {
            string lower = rawName.ToLowerInvariant();
            if (lower.Contains("cerebell") || lower.Contains("pons") || lower.Contains("medulla") || lower.Contains("brainstem"))
                return "Brain_Cerebellum_Brainstem";
            if (lower.Contains("frontal"))
                return lower.EndsWith("_r") ? "Brain_FrontalLobe_R" : "Brain_FrontalLobe_L";
            if (lower.Contains("temporal"))
                return lower.EndsWith("_r") ? "Brain_TemporalLobe_R" : "Brain_TemporalLobe_L";
            if (lower.Contains("parietal"))
                return lower.EndsWith("_r") ? "Brain_ParietalLobe_R" : "Brain_ParietalLobe_L";
            if (lower.Contains("occipital"))
                return lower.EndsWith("_r") ? "Brain_OccipitalLobe_R" : "Brain_OccipitalLobe_L";
            if (lower.Contains("hippocamp") || lower.Contains("amygdala") || lower.Contains("thalam") || lower.Contains("caudate"))
                return "Brain_Limbic_DeepNuclei";
            return lower.EndsWith("_r") ? "Brain_Hemisphere_R" : "Brain_Hemisphere_L";
        }

        static (int v, int vt, int vn) ParseFaceToken(string tok, int vCount, int vtCount, int vnCount)
        {
            int v = -1, vt = -1, vn = -1;
            var parts = tok.Split('/');
            if (parts.Length >= 1 && int.TryParse(parts[0], out int vi))
                v = vi < 0 ? vCount + vi : vi - 1;
            if (parts.Length >= 2 && int.TryParse(parts[1], out int vti))
                vt = vti < 0 ? vtCount + vti : vti - 1;
            if (parts.Length >= 3 && int.TryParse(parts[2], out int vni))
                vn = vni < 0 ? vnCount + vni : vni - 1;
            return (v, vt, vn);
        }

        static void ClassifyAsset(string modelId, string subject, int subPartCount, string capPartName,
            out GrapInteractionRole role, out GrapDissectionMode dissection)
        {
            string id = modelId.ToLowerInvariant();
            dissection = GrapDissectionMode.None;

            if (id.Contains("bench") || id.Contains("cart"))
                role = GrapInteractionRole.LabBench;
            else if (id.Contains("cabinet"))
                role = GrapInteractionRole.Cabinet;
            else if (!string.IsNullOrEmpty(capPartName))
                role = GrapInteractionRole.VesselWithCap;
            else if (id.Contains("burette") || id.Contains("flask") || id.Contains("beaker") || id.Contains("tube"))
                role = GrapInteractionRole.LiquidVessel;
            else if (id.Contains("surgical") || id.Contains("tongs") || id.Contains("pliers") || id.Contains("loupe") || id.Contains("dissection_tray"))
                role = GrapInteractionRole.DissectionTool;
            else if (id.Contains("mol_") || id.Contains("crystal_") || id.Contains("pdb_"))
                role = GrapInteractionRole.Molecule;
            else if (subject.Equals("biology", StringComparison.OrdinalIgnoreCase) && subPartCount > 1 &&
                     (id.Contains("hra_") || id.Contains("cell")))
            {
                role = GrapInteractionRole.SeparableOrgan;
                dissection = GrapDissectionMode.PredefinedRegionSeparation;
            }
            else
                role = GrapInteractionRole.Apparatus;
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
