#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using CardboardXR.Demos;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Stem.Cast
{
    // Resolve only the active catalog scene, or an explicitly registered public
    // visual in the lobby. A scope change requires fresh preview and consent.
    internal sealed class CastSelection
    {
        public readonly string Scope;
        public readonly Transform Root;
        readonly Demo lesson;
        readonly int revision, topic;
        readonly LessonView view;
        readonly bool modelOwned;
        public readonly I10ClassroomContent Marker;
        public readonly string Title, Text;
        readonly string sceneScope;
        readonly Scene scene;
        readonly int markerRevision;
        readonly bool hasRoot, hasMarker, hasLesson;

        CastSelection(string scope, string rawScope, Scene scene, Transform root,
            Demo demo, I10ClassroomContent marker)
        {
            Scope = scope; sceneScope = rawScope; this.scene = scene;
            Root = root; lesson = demo; Marker = marker;
            hasRoot = root; hasMarker = marker; hasLesson = demo;
            if(demo)
            {
                revision=demo.AuraContextRevision;
                view=demo.CurrentLessonView;
                topic=demo.AuraTopic;
                modelOwned=demo.AuraModel==root;
            }
            markerRevision = I10ClassroomContent.Revision;
            Title = marker && !string.IsNullOrWhiteSpace(marker.PublicTitle) ?
                Limit(marker.PublicTitle, 80) : demo && root ?
                TitleFor(scope)+" · "+Limit(root.name.Replace("(Clone)",""),50) : TitleFor(scope);
            Text = marker ? Limit(marker.PublicText, 320) : scope == "lobby" ?
                "Toán học · Vật lý · Hóa học · Sinh học · Địa lý" : "";
        }

        static string Limit(string value, int max) => value.Length <= max ? value : value.Substring(0, max);
        internal static string TitleFor(string scope)
        {
            switch (scope)
            {
                case "math": return "Toán học";
                case "physics": return "Vật lý";
                case "chemistry": return "Hóa học";
                case "biology": return "Sinh học";
                case "geography": return "Địa lý";
                case "history": return "Lịch sử";
                case "english": return "Tiếng Anh";
                case "entertainment": return "Giải trí · Nội dung đã duyệt";
                default: return "Lăng Kính STEM · Sảnh lớp học";
            }
        }
        internal static bool TrySelect(CoreServices core, out CastSelection selection) =>
            TrySelect(core, out selection, out _);

        internal static bool TrySelect(CoreServices core, out CastSelection selection, out bool ambiguous)
        {
            ambiguous = false;
            selection = null;
            if (!core || !core.Demos || !core.Demos.Catalog || core.Demos.IsBusy) return false;
            string raw = core.Demos.Current?.Id ?? "lobby";
            string scope = I10ClassroomContent.CanonicalScope(raw);
            if (scope == null) return false; // Only registered scopes.
            string path = core.Demos.Current?.ScenePath ?? core.Demos.Catalog.LobbyScenePath;
            Scene scene = SceneManager.GetSceneByPath(path);
            if (!scene.IsValid() || !scene.isLoaded) return false;
            I10ClassroomContent selected = null;
            foreach (var marker in UnityEngine.Object.FindObjectsByType<I10ClassroomContent>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var root = marker.VisualRoot;
                if (!marker.isActiveAndEnabled || !root || !root.gameObject.activeInHierarchy || marker.ScopeId == null) continue;
                if (root == core.transform || root == core.Rig.transform || root.GetComponent<MrHome>() ||
                    root.GetComponentInChildren<Camera>(true)) continue;
                // A lobby model can be hosted by MrHome in Core. Other rooms
                // must be in the active catalog scene, not Core or another room.
                bool validScene = root.gameObject.scene == scene ||
                    (scope == "lobby" && root.GetComponentInParent<MrHome>() != null);
                if (!validScene || (scope != "lobby" && marker.ScopeId != scope)) continue;
                if (selected) { ambiguous = true; return false; } // Never choose arbitrarily.
                selected = marker;
            }
            if (selected)
            {
                if (selected.ScopeId=="entertainment" && scope!="entertainment")return false;
                selection = new CastSelection(selected.ScopeId, raw, scene, selected.VisualRoot, null, selected);
                return true;
            }
            if (scope == "lobby")
            {
                // Public lobby slate only. Do not copy a private navigation panel.
                selection = new CastSelection(scope, raw, scene, null, null, null);
                return true;
            }
            Demo demo = null;
            foreach (var obj in scene.GetRootGameObjects())
                foreach (var candidate in obj.GetComponentsInChildren<Demo>(false))
                {
                    if (!candidate.isActiveAndEnabled) continue;
                    if (demo) return false;
                    demo = candidate;
                }
            if (!demo) return false;
            // Only the current lesson's public model. Never fall back to an entire scene or Demo.
            Transform visual=null;
            if(scope=="biology" && demo is BiologyLesson || scope=="physics" && demo is PhysicsLesson)
                visual=demo.AuraModel;
            else if(scope=="chemistry" && demo.GetType().Name=="ChemistryLab")
                visual=demo.AuraModel ? demo.AuraModel : demo.transform.Find("Phòng thực hành");
            // History, English and entertainment require an explicit authored marker.
            if(!visual || visual==demo.transform || !visual.gameObject.activeInHierarchy ||
                visual.gameObject.scene!=scene || !visual.IsChildOf(demo.transform))return false;
            selection=new CastSelection(scope,raw,scene,visual,demo,null);
            return true;
        }

        internal bool StillApproved(CoreServices core)
        {
            if (!core || !core.Demos || core.Demos.IsBusy || !scene.IsValid() || !scene.isLoaded ||
                (core.Demos.Current?.Id ?? "lobby") != sceneScope ||
                markerRevision != I10ClassroomContent.Revision) return false;
            if (hasMarker && (!Marker || !Marker.isActiveAndEnabled || Marker.VisualRoot != Root || Marker.ScopeId != Scope)) return false;
            if (hasLesson && (!lesson || !lesson.isActiveAndEnabled || !Root || !Root.IsChildOf(lesson.transform) ||
                lesson.AuraContextRevision!=revision || lesson.CurrentLessonView!=view || lesson.AuraTopic!=topic ||
                (modelOwned ? lesson.AuraModel!=Root : lesson.AuraModel!=null || lesson.transform.Find("Phòng thực hành")!=Root)))return false;
            return !hasRoot ? Scope == "lobby" : Root && Root.gameObject.activeInHierarchy;
        }
    }

    // Offscreen command list only. No scene traversal by layer or passthrough camera.
    internal sealed class CastPublicView : IDisposable
    {
        internal const int Layer = BiologyLesson.ClassroomGeometryLayer; // Existing classroom layer; never reassign source objects.
        internal static readonly Vector3 Origin = new Vector3(8192, 8192, 8192);
        const int MaxRenderers = 320, MaxDraws = 480, MaxVertices = 1500000, MaxLinePoints = 512;
        readonly CastSelection source;
        readonly Camera camera;
        readonly Material material, lineMaterial;
        readonly CommandBuffer commands=new CommandBuffer {name="CAST approved mono"};
        readonly Dictionary<SkinnedMeshRenderer, Mesh> baked=new Dictionary<SkinnedMeshRenderer,Mesh>();
        readonly MaterialPropertyBlock tint=new MaterialPropertyBlock();
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly List<Renderer> candidates = new List<Renderer>();
        readonly List<Material> materials = new List<Material>();
        readonly List<Renderer> visuals = new List<Renderer>();
        readonly List<Renderer> frameVisuals = new List<Renderer>();
        readonly Dictionary<LineRenderer, LineGeometry> lines = new Dictionary<LineRenderer, LineGeometry>();
        readonly TextMeshPro title, note;
        readonly Quaternion orientation;
        double nextScan;
        bool scanReady;

        sealed class LineGeometry : IDisposable
        {
            internal readonly Mesh mesh = new Mesh { name = "CAST transient line" };
            internal Vector3[] points, vertices;
            internal Vector2[] uv;
            internal int[] triangles;
            internal void Size(int count)
            {
                if (points != null && points.Length == count) return;
                points = new Vector3[count];
                vertices = new Vector3[(count - 1) * 4];
                uv = new Vector2[vertices.Length];
                for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(.5f, .5f);
                triangles = new int[(count - 1) * 6];
                for (int i = 0; i < count - 1; i++)
                {
                    int v = i * 4, t = i * 6;
                    triangles[t] = v; triangles[t+1] = v+1; triangles[t+2] = v+2;
                    triangles[t+3] = v+2; triangles[t+4] = v+1; triangles[t+5] = v+3;
                }
                mesh.MarkDynamic();
            }
            public void Dispose() => UnityEngine.Object.Destroy(mesh);
        }

        internal CastPublicView(CastSelection source, Camera camera, Transform head)
        {
            this.source = source; this.camera = camera;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            orientation = Quaternion.LookRotation(forward.sqrMagnitude > .001f ? forward.normalized : Vector3.forward, Vector3.up);
            camera.orthographic = true; camera.orthographicSize = 3f;
            camera.nearClipPlane = .05f; camera.farClipPlane = 22f;
            camera.cullingMask = 0; camera.aspect=16f/9f;
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader || !shader.isSupported) shader = Shader.Find("CardboardXR/ModelLine");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("CAST public shader unavailable");
            var form = Shader.Find("CardboardXR/LabSurface");
            material = new Material(form && form.isSupported ? form : shader) { name = "CAST public form color" };
            if (material.HasProperty("_FormLighting")) material.SetFloat("_FormLighting", 1f);
            lineMaterial = new Material(shader) { name = "CAST public lines" };
            if (lineMaterial.HasProperty("_Cull")) lineMaterial.SetFloat("_Cull", 0f);
            title = Label("CAST public title", source.Title, source.Root ? 2.45f : .85f, 15);
            note = Label("CAST public note", source.Text, source.Root ? -2.45f : -.2f, 11);
        }

        TextMeshPro Label(string name, string text, float vertical, float size)
        {
            var obj = new GameObject(name, typeof(RectTransform)) { layer = Layer };
            obj.transform.SetParent(camera.transform, false);
            obj.transform.localPosition = new Vector3(0, vertical, 7);
            obj.transform.localRotation = Quaternion.identity;
            obj.transform.localScale = Vector3.one * .25f;
            var label = obj.AddComponent<TextMeshPro>();
            label.rectTransform.sizeDelta = new Vector2(40, 4);
            label.fontSize = size; label.color = Color.white;
            label.enableAutoSizing = true;
            label.fontSizeMin = size * .65f; label.fontSizeMax = size;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.alignment = TextAlignmentOptions.Center;
            label.richText = false; label.text = text;
            label.GetComponent<Renderer>().forceRenderingOff=true;
            return label;
        }

        // Renderer source must remain within the approved root and be a model
        // mesh or line, not a Canvas, text, sensor surface, video or camera.
        static bool IsCurrent(Renderer r, Transform root) => r && root && r.enabled &&
            !r.forceRenderingOff && r.gameObject.activeInHierarchy && (r.transform == root || r.transform.IsChildOf(root));

        internal static bool IsPublicGeometry(Renderer r, Transform root)
        {
            if (!IsCurrent(r, root) || r.GetComponentInParent<CastPrivateGeometry>() || r.GetComponentInParent<Canvas>() || r.GetComponentInParent<Camera>() ||
                r.GetComponentInParent<TMP_Text>() || r.GetComponentInParent<TextMesh>() ||
                r.GetComponentInParent<UnityEngine.Video.VideoPlayer>()) return false;
            if (r is LineRenderer line) return line.positionCount >= 2 && line.positionCount <= MaxLinePoints;
            if(r is SkinnedMeshRenderer skin)return skin.sharedMesh!=null;
            var filter = r.GetComponent<MeshFilter>();
            return r is MeshRenderer && filter && filter.sharedMesh;
        }

        static bool Finite(Vector3 p) =>
            !float.IsNaN(p.x) && !float.IsNaN(p.y) && !float.IsNaN(p.z) &&
            !float.IsInfinity(p.x) && !float.IsInfinity(p.y) && !float.IsInfinity(p.z);

        bool Scan(double now)
        {
            if (now < nextScan) return scanReady;
            nextScan = now + .5;
            scanReady = false; // Never reuse a partial over-budget scan as approved.
            candidates.Clear(); visuals.Clear();
            if (!source.Root) return scanReady = source.Scope == "lobby";
            source.Root.GetComponentsInChildren(false, candidates);
            foreach (var r in candidates)
            {
                if (!IsPublicGeometry(r, source.Root)) continue;
                if (visuals.Count >= MaxRenderers) return false;
                visuals.Add(r);
            }
            // Free destroyed line meshes without retaining prior lesson objects.
            var gone = new List<LineRenderer>();
            foreach (var pair in lines) if (!pair.Key || !visuals.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (var line in gone) { lines[line].Dispose(); lines.Remove(line); }
            var obsolete=new List<SkinnedMeshRenderer>();
            foreach(var pair in baked)if(!pair.Key || !visuals.Contains(pair.Key))obsolete.Add(pair.Key);
            foreach(var skin in obsolete){UnityEngine.Object.Destroy(baked[skin]);baked.Remove(skin);}
            return scanReady = true;
        }

        // The half-second discovery cache is not consent. Recheck the complete
        // privacy predicate at capture time, including newly private ancestors.
        internal static void CollectFrameVisuals(List<Renderer> cached, Transform root, List<Renderer> output)
        {
            output.Clear();
            foreach (var r in cached)
                if (IsPublicGeometry(r, root)) output.Add(r);
        }

        internal bool Prepare(double now, Transform head)
        {
            if(!camera.targetTexture || !camera.targetTexture.IsCreated() || camera.enabled || camera.cullingMask!=0)return false;
            commands.Clear();
            commands.SetRenderTarget(camera.targetTexture);
            commands.ClearRenderTarget(true,true,camera.backgroundColor);
            camera.transform.SetPositionAndRotation(Origin-orientation*Vector3.forward*9f,orientation);
            commands.SetViewProjectionMatrices(camera.worldToCameraMatrix,GL.GetGPUProjectionMatrix(camera.projectionMatrix,true));
            if(!BuildFrame(now,head))return false;
            DrawLabel(title);DrawLabel(note);
            Graphics.ExecuteCommandBuffer(commands);
            return true;
        }
        void DrawLabel(TextMeshPro label)
        {
            if(string.IsNullOrEmpty(label.text))return;
            label.ForceMeshUpdate();
            for(int i=0;i<label.textInfo.materialCount;i++){
                var info=label.textInfo.meshInfo[i];
                if(info.mesh && info.material && info.vertexCount>0)
                    commands.DrawMesh(info.mesh,label.transform.localToWorldMatrix,info.material,0,0);
            }
        }
        Mesh Geometry(Renderer r,bool deform)
        {
            if(!(r is SkinnedMeshRenderer skin))return r.GetComponent<MeshFilter>().sharedMesh;
            if(!deform)return skin.sharedMesh;
            if(!baked.TryGetValue(skin,out var result)){
                result=new Mesh();result.MarkDynamic();baked.Add(skin,result);
            }
            skin.BakeMesh(result,false);
            return result;
        }
        bool BuildFrame(double now,Transform head)
        {
            // Keep original rig/world objects outside the private frustum.
            if (!head || !Finite(head.position) || (head.position - Origin).sqrMagnitude < 1000000f || !Scan(now)) return false;
            camera.transform.SetPositionAndRotation(Origin - orientation * Vector3.forward * 9f, orientation);
            if (!source.Root) return source.Scope == "lobby";
            CollectFrameVisuals(visuals, source.Root, frameVisuals);
            var bounds = new Bounds();
            bool first = true;
            int draws = 0, vertices = 0;
            foreach (var r in frameVisuals)
            {
                if (!IsCurrent(r, source.Root)) continue;
                if (!Finite(r.bounds.center) || !Finite(r.bounds.size) || r.bounds.size.magnitude > 100f ||
                    (r.bounds.center - Origin).sqrMagnitude < 10000f) return false;
                if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds);
                if (r is LineRenderer line)
                {
                    if (line.positionCount < 2 || line.positionCount > MaxLinePoints) continue;
                    draws++; vertices += 4 * line.positionCount;
                }
                else
                {
                    var mesh = Geometry(r,false);
                    if(!mesh)return false;
                    draws += mesh.subMeshCount; vertices += mesh.vertexCount;
                }
                if (draws > MaxDraws || vertices > MaxVertices) return false;
            }
            if (first || draws == 0)
            {
                nextScan = 0; // Dynamic model swap: retry promptly, never send the old frame.
                if (string.IsNullOrEmpty(source.Text)) return false;
                // Explicitly registered text-only board; keep content within the 16:9 frame.
                title.transform.localPosition = new Vector3(0, 2.1f, 7);
                note.transform.localPosition = new Vector3(0, -.25f, 7);
                note.rectTransform.sizeDelta = new Vector2(40, 13);
                return true;
            }
            title.transform.localPosition = new Vector3(0, 2.45f, 7);
            note.transform.localPosition = new Vector3(0, -2.45f, 7);
            note.rectTransform.sizeDelta = new Vector2(40, 4);
            if (bounds.size.magnitude > 100f) return false;
            float scale = 4.1f / Mathf.Max(.01f, bounds.size.magnitude);
            var map = Matrix4x4.TRS(Origin, Quaternion.identity, Vector3.one * scale) * Matrix4x4.Translate(-bounds.center);
            foreach (var r in frameVisuals)
            {
                if (!IsCurrent(r, source.Root)) continue;
                if (r is LineRenderer line)
                {
                    if (line.positionCount >= 2 && line.positionCount <= MaxLinePoints) DrawLine(line, map, scale);
                }
                else
                {
                    var mesh = Geometry(r,true);
                    if(!mesh)return false;
                    materials.Clear(); r.GetSharedMaterials(materials);
                    for (int i = 0; i < mesh.subMeshCount; i++)
                    {
                        var m=i<materials.Count ? materials[i]:null;
                        Color c=PublicColor(m);
                        tint.Clear();
                        if(r.HasPropertyBlock()){
                            if(i<materials.Count)r.GetPropertyBlock(tint,i);
                            if(tint.isEmpty)r.GetPropertyBlock(tint);
                            if(tint.HasColor("_BaseColor"))c=tint.GetColor("_BaseColor");
                            else if(tint.HasColor("_Color"))c=tint.GetColor("_Color");
                        }
                        Texture2D image=m && m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") as Texture2D :
                            m && m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") as Texture2D : null;
                        Draw(mesh,map*r.localToWorldMatrix,i,c,false,source.Marker && source.Marker.Permits(image)?image:null);
                    }
                }
            }
            return true;
        }

        static Color PublicColor(Material source)
        {
            Color color = new Color(.67f, .76f, .82f);
            if (source)
            {
                if (source.HasProperty("_BaseColor")) color = source.GetColor("_BaseColor");
                else if (source.HasProperty("_Color")) color = source.GetColor("_Color");
            }
            color.a = 1;
            return color;
        }

        void Draw(Mesh mesh,Matrix4x4 matrix,int submesh,Color color,bool line=false,Texture2D image=null)
        {
            color.a=1;
            block.Clear();block.SetColor("_BaseColor",color);block.SetColor("_Color",color);
            if(image){block.SetTexture("_BaseMap",image);block.SetTexture("_MainTex",image);}
            commands.DrawMesh(mesh,matrix,line||image?lineMaterial:material,submesh,0,block);
        }

        void DrawLine(LineRenderer line, Matrix4x4 map, float scale)
        {
            if (!lines.TryGetValue(line, out var cached)) lines.Add(line, cached = new LineGeometry());
            int count = line.positionCount;
            cached.Size(count);
            line.GetPositions(cached.points);
            var forward = orientation * Vector3.forward;
            float localScale = line.useWorldSpace ? 1 : Mathf.Max(.001f, line.transform.lossyScale.magnitude / Mathf.Sqrt(3));
            for (int i = 0; i < count; i++)
                cached.points[i] = map.MultiplyPoint3x4(line.useWorldSpace ? cached.points[i] : line.transform.TransformPoint(cached.points[i]));
            for (int i = 0; i < count - 1; i++)
            {
                Vector3 a = cached.points[i], b = cached.points[i+1];
                var side = Vector3.Cross(b-a, forward);
                side = side.sqrMagnitude > .000001f ? side.normalized : orientation * Vector3.right;
                // Two pixels minimum at the 720p fallback, without modifying the original line.
                float width = Mathf.Clamp(Mathf.Lerp(line.startWidth, line.endWidth, i / (float)(count-1)) * scale * localScale, .016f, .2f);
                side *= width * .5f;
                int v = i*4;
                cached.vertices[v] = a-side; cached.vertices[v+1] = a+side;
                cached.vertices[v+2] = b-side; cached.vertices[v+3] = b+side;
            }
            cached.mesh.Clear(); cached.mesh.vertices = cached.vertices; cached.mesh.uv = cached.uv; cached.mesh.triangles = cached.triangles;
            cached.mesh.RecalculateBounds();
            Draw(cached.mesh, Matrix4x4.identity, 0, line.startColor, true);
        }

        public void Dispose()
        {
            commands.Release();
            foreach(var mesh in baked.Values)UnityEngine.Object.Destroy(mesh);
            baked.Clear();
            foreach (var item in lines.Values) item.Dispose();
            lines.Clear(); visuals.Clear(); candidates.Clear(); frameVisuals.Clear();
            if (material) UnityEngine.Object.Destroy(material);
            if (lineMaterial) UnityEngine.Object.Destroy(lineMaterial);
            // Title/note GameObjects are children of the private camera.
        }
    }
}
#endif
