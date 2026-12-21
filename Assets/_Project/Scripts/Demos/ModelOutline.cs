using UnityEngine;
using UnityEngine.Rendering;

namespace CardboardXR.Demos
{
    static class ModelOutline
    {
        public static MeshRenderer Add(MeshFilter source, Material ink, float width)
        {
            var shell = new GameObject("Viền đen");
            shell.transform.SetParent(source.transform, false);
            var mesh = shell.AddComponent<MeshFilter>();
            mesh.sharedMesh = source.sharedMesh;
            var renderer = shell.AddComponent<MeshRenderer>();
            var slots = new Material[mesh.sharedMesh.subMeshCount];
            for (int i = 0; i < slots.Length; i++) slots[i] = ink;
            renderer.sharedMaterials = slots;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var settings = new MaterialPropertyBlock();
            settings.SetFloat("_OutlineWidth", width);
            renderer.SetPropertyBlock(settings);
            return renderer;
        }
    }
}
