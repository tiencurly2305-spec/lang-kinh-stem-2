using UnityEngine;

namespace CardboardXR.Demos
{
    // Optional opt-in for a public lesson visual. This is not a new command or wire API.
    // Attach only to the authored model/illustration root, never the XR rig, camera,
    // private AURA/browser/video UI, keyboard, hands, or live media.
    [DisallowMultipleComponent]
    public sealed class I10ClassroomContent : MonoBehaviour
    {
        [SerializeField] string scopeId;
        [SerializeField] Transform visualRoot;
        [SerializeField] string publicTitle;
        [SerializeField, TextArea] string publicText;
        // Only authored, explicitly permitted lesson assets can be sampled.
        [SerializeField] Texture2D[] publishedImages = new Texture2D[0];
        public bool Permits(Texture2D image) => image && publishedImages != null &&
            System.Array.IndexOf(publishedImages,image)>=0;
        // Revoke before validating a replacement. An invalid, private or
        // unavailable source must never retain the previous map permission.
        void RevokeMaps()
        {
            if (publishedImages == null || publishedImages.Length == 0) return;
            publishedImages = System.Array.Empty<Texture2D>();
            Revision++;
        }

        // Only from an author-selected prefab asset, before instantiation. Never inspect
        // a live UI, video surface, camera texture, profile or system screenshot.
        internal void PermitCatalogMaps(GameObject authored)
        {
            RevokeMaps();
            if(!authored || authored.scene.IsValid() || authored.GetComponentInChildren<Camera>(true)
                || authored.GetComponentInChildren<Canvas>(true) || authored.GetComponentInChildren<UnityEngine.Video.VideoPlayer>(true))return;
            if(ScopeId!="geography" && ScopeId!="english" && ScopeId!="physics" && ScopeId!="math")return;
            var permitted=new System.Collections.Generic.HashSet<Texture2D>();
            foreach(var renderer in authored.GetComponentsInChildren<Renderer>(true))
            {
                if(!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer))continue;
                foreach(var material in renderer.sharedMaterials)
                {
                    if(!material)continue;
                    Texture2D map=material.HasProperty("_BaseMap")?material.GetTexture("_BaseMap") as Texture2D:
                        material.HasProperty("_MainTex")?material.GetTexture("_MainTex") as Texture2D:null;
                    if(map && permitted.Count<64)permitted.Add(map);
                }
            }
            publishedImages=new Texture2D[permitted.Count];
            permitted.CopyTo(publishedImages);
            Revision++;
        }
        public string ScopeId => CanonicalScope(scopeId);
        public Transform VisualRoot => visualRoot && (visualRoot == transform || visualRoot.IsChildOf(transform)) ? visualRoot : null;
        public string PublicTitle => publicTitle ?? "";
        public string PublicText => publicText ?? "";
        public static int Revision { get; private set; }

        public static string CanonicalScope(string value)
        {
            switch (value)
            {
                case "lobby": case "biology": case "chemistry": case "physics":
                case "math": case "geography": case "history": case "english":
                case "entertainment": return value;
                case "mathematics": return "math";
                default: return null;
            }
        }

        public bool Set(string scope, Transform root, string title)
        {
            RevokeMaps();
            if (CanonicalScope(scope) == null || !root ||
                (root != transform && !root.IsChildOf(transform))) return false;
            scopeId = scope; visualRoot = root; publicTitle = title;
            Revision++;
            return true;
        }

        // Authored public lesson text only; a new text needs a new preview/consent.
        public void SetPublicText(string text)
        {
            publicText = text;
            Revision++;
        }

        void OnEnable() { Revision++; }
        void OnDisable() { Revision++; }
    }
}
