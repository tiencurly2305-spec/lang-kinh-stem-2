using System;
using System.Linq;
using System.IO;
using CardboardXR.W08A;
using UnityEditor;
using UnityEngine;

public static class W08AImport
{
    const string Root = "Assets/_Project/W08A";
    [Serializable] sealed class Data { public Item[] assets; }
    [Serializable] sealed class Item { public string assetKey; public string[] partKeys; }
    static readonly string[] Keys = {"C","O","N","P","glass","white","iron","copper","Npole","Spole","membrane",
        "nucleus","mito","golgi","Sun","Mercury","Venus","Earth","Mars","Jupiter","Saturn","Uranus","Neptune"};
    static readonly string[] Hex = {"3D4F5E","D41F30","2161DB","F59E21","85C7D4","EBF5FC","61707D","BF521F",
        "D12438","2970DE","8FDBDE","7D47B3","F0A336","B84082","FFB030","877366","E3B570","246EC4","D15E3B",
        "D6A87D","DEC27D","8ACCDB","457DE3"};

    public static void Run()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var data = JsonUtility.FromJson<Data>(File.ReadAllText(Root + "/Models/catalog.json"));
        if (data.assets == null || data.assets.Length != 6) throw new InvalidOperationException("Expected six reviewed W08A model sets");
        if (!AssetDatabase.IsValidFolder(Root + "/Materials")) AssetDatabase.CreateFolder(Root, "Materials");
        if (!AssetDatabase.IsValidFolder(Root + "/Prefabs")) AssetDatabase.CreateFolder(Root, "Prefabs");
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) throw new InvalidOperationException("URP Lit shader missing");
        foreach (var model in data.assets) Build(model, shader);
        AssetDatabase.SaveAssets();
        Debug.Log("[W08A] PASS six prefabs and twelve LOD meshes");
    }

    static Material MaterialFor(Shader shader, string suffix)
    {
        int index = Array.IndexOf(Keys, suffix);
        if (index < 0) throw new InvalidOperationException("Unknown material " + suffix);
        string path = Root + "/Materials/" + suffix + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m) return m;
        m = new Material(shader) { name = suffix };
        ColorUtility.TryParseHtmlString("#" + Hex[index], out var color);
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", suffix == "copper" ? .46f : .27f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static void Build(Item item, Shader shader)
    {
        var model = new GameObject(item.assetKey, typeof(LODGroup), typeof(BoxCollider), typeof(W08AAsset));
        try
        {
            var lods = new LOD[2];
            var bounds = new Bounds();
            bool initialized = false;
            long max = long.MaxValue;
            for (int lod=0; lod<2; ++lod)
            {
                string path = $"{Root}/Models/{item.assetKey}/{item.assetKey}.LOD{lod}.obj";
                if (AssetImporter.GetAtPath(path) is ModelImporter importer)
                {
                    importer.importNormals = ModelImporterNormals.Calculate;
                    importer.importCameras = false;
                    importer.importLights = false;
                    importer.importAnimation = false;
                    importer.isReadable = false;
                    importer.SaveAndReimport();
                }
                var obj = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!obj) throw new InvalidOperationException("Missing model " + path);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(obj, model.transform);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = $"LOD{lod}";
                var renderers = inst.GetComponentsInChildren<MeshRenderer>();
                if (renderers.Length == 0) throw new InvalidOperationException("Model has no renderers " + item.assetKey);
                long tris = 0;
                foreach (var renderer in renderers)
                {
                    string name = renderer.name;
                    int sep = name.LastIndexOf("__", StringComparison.Ordinal);
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    var outputs = new Material[mesh.subMeshCount];
                    var imports = renderer.sharedMaterials;
                    for (var slot=0; slot<outputs.Length; ++slot)
                    {
                        string key = slot < imports.Length && imports[slot] ? imports[slot].name : "";
                        if (Array.IndexOf(Keys, key) < 0 && sep > 0) key = name.Substring(sep + 2);
                        if (Array.IndexOf(Keys, key) < 0)
                            throw new InvalidOperationException($"Material mapping {item.assetKey} / {name} / {key}");
                        outputs[slot] = MaterialFor(shader,key);
                    }
                    renderer.sharedMaterials = outputs;
                    for (int k=0; k<mesh.subMeshCount; ++k) tris += mesh.GetIndexCount(k) / 3;
                    if (!initialized) { bounds = renderer.bounds; initialized = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
                if (tris <= 0 || tris > max || tris > 16000) throw new InvalidOperationException("LOD triangle budget " + path);
                max = tris;
                lods[lod] = new LOD(lod == 0 ? .25f : .017f, renderers);
                Debug.Log($"[W08A] {item.assetKey} LOD {lod}: {tris} triangles, {renderers.Length} renderers");
            }
            var group = model.GetComponent<LODGroup>();
            if (item.assetKey == "physics.magnet") group.SetLODs(new[]{new LOD(.017f,lods[0].renderers)});
            else group.SetLODs(lods);
            group.RecalculateBounds();
            var box = model.GetComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            var handle = model.GetComponent<W08AAsset>();
            handle.SetIdentity(item.assetKey, item.partKeys);
            handle.SaveRestPose();handle.Turn(45);handle.Resize(1.5f);handle.Restore();
            if (Quaternion.Angle(model.transform.localRotation,Quaternion.identity) > .01f || model.transform.localScale != Vector3.one)
                throw new InvalidOperationException("Interaction reset");
            string output = $"{Root}/Prefabs/{item.assetKey}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(model, output);
            if (!prefab || prefab.GetComponent<W08AAsset>().AssetKey != item.assetKey ||
                !prefab.GetComponent<Collider>())
                throw new InvalidOperationException("Prefab round trip " + output);
        }
        finally { UnityEngine.Object.DestroyImmediate(model); }
    }
}
