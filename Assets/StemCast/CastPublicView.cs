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
        public readonly BiologyLesson Heart;
        public readonly I10ClassroomContent Marker;
        public readonly string Title, Text;
        readonly string sceneScope;
        readonly Scene scene;
        readonly int markerRevision;
        readonly bool hasRoot, hasMarker, hasHeart;

        CastSelection(string scope, string rawScope, Scene scene, Transform root,
            BiologyLesson heart, I10ClassroomContent marker)
        {
            Scope = scope; sceneScope = rawScope; this.scene = scene;
            Root = root; Heart = heart; Marker = marker;
            hasRoot = root; hasMarker = marker; hasHeart = heart;
            markerRevision = I10ClassroomContent.Revision;
            Title = marker && !string.IsNullOrWhiteSpace(marker.PublicTitle) ?
                Limit(marker.PublicTitle, 80) : TitleFor(scope);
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
                default: return "Lăng Kính STEM · Sảnh lớp học";
            }
        }
        internal static bool TrySelect(CoreServices core, out CastSelection selection)
        {
            selection = null;
            if (!core || !core.Demos || !core.Demos.Catalog) return false;
            string raw = core.Demos.Current?.Id ?? "lobby";
            string scope = I10ClassroomContent.CanonicalScope(raw);
            if (scope == null) return false; // No browser, entertainment or video.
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
                if (selected) return false; // Ambiguous source must not be shared.
                selected = marker;
            }
            if (selected)
            {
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
            // Preserve the V24 heart path with its existing strict layer/identity guard.
            var biology = demo as BiologyLesson;
            if (scope == "biology" && biology && biology.ClassroomHeart)
                selection = new CastSelection(scope, raw, scene, biology.ClassroomHeart, biology, null);
            else
                selection = new CastSelection(scope, raw, scene, demo.transform, null, null);
            return true;
        }

        internal bool StillApproved(CoreServices core)
        {
            if (!core || !core.Demos || !scene.IsValid() || !scene.isLoaded ||
                (core.Demos.Current?.Id ?? "lobby") != sceneScope ||
                markerRevision != I10ClassroomContent.Revision) return false;
            if (hasMarker && (!Marker || !Marker.isActiveAndEnabled || Marker.VisualRoot != Root || Marker.ScopeId != Scope)) return false;
            if (hasHeart && (!Heart || Heart.ClassroomHeart != Root)) return false;
            return !hasRoot ? Scope == "lobby" : Root && Root.gameObject.activeInHierarchy;
        }
    }

    // Single private projection camera. No sensor, screen capture, extra XR
    // eye, renderer-layer changes, scene clones, colliders or input hooks.
    // Only mesh geometry/colors and line geometry from the consented public
    // source are drawn. Source textures/shaders/property blocks are never
    // sampled, so camera/video/remote UI cannot appear via their materials.
    internal sealed class CastPublicView : IDisposable
    {
        internal const int Layer = BiologyLesson.ClassroomGeometryLayer; // Existing classroom layer; never reassign source objects.
        internal static readonly Vector3 Origin = new Vector3(8192, 8192, 8192);
        const int MaxRenderers = 320, MaxDraws = 480, MaxVertices = 1500000, MaxLinePoints = 512;
        readonly CastSelection source;
        readonly Camera camera;
        readonly Material material, lineMaterial;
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
            camera.cullingMask = 1 << Layer;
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
            return label;
        }

        // Renderer source must remain within the approved root and be a model
        // mesh or line, not a Canvas, text, sensor surface, video or camera.
        static bool IsCurrent(Renderer r, Transform root) => r && root && r.enabled &&
            !r.forceRenderingOff && r.gameObject.activeInHierarchy && (r.transform == root || r.transform.IsChildOf(root));

        internal static bool IsPublicGeometry(Renderer r, Transform root)
        {
            if (!IsCurrent(r, root) || r.GetComponentInParent<Canvas>() || r.GetComponentInParent<Camera>() ||
                r.GetComponentInParent<TMP_Text>() || r.GetComponentInParent<TextMesh>() ||
                r.GetComponentInParent<UnityEngine.Video.VideoPlayer>()) return false;
            if (r is LineRenderer line) return line.positionCount >= 2 && line.positionCount <= MaxLinePoints;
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
                    var filter = r.GetComponent<MeshFilter>();
                    if (!filter || !filter.sharedMesh) continue;
                    var mesh = filter.sharedMesh;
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
                    var filter = r.GetComponent<MeshFilter>();
                    if (!filter || !filter.sharedMesh) continue;
                    var mesh = filter.sharedMesh;
                    materials.Clear(); r.GetSharedMaterials(materials);
                    for (int i = 0; i < mesh.subMeshCount; i++)
                        Draw(mesh, map * r.localToWorldMatrix, i, PublicColor(i < materials.Count ? materials[i] : null));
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
            color.a = 1; // Never copy material texture or transparent camera pixels.
            return color;
        }

        void Draw(Mesh mesh, Matrix4x4 matrix, int submesh, Color color, bool line = false)
        {
            block.Clear(); block.SetColor("_BaseColor", color);
            Graphics.DrawMesh(mesh, matrix, line ? lineMaterial : material, Layer, camera, submesh, block,
                ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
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
            foreach (var item in lines.Values) item.Dispose();
            lines.Clear(); visuals.Clear(); candidates.Clear(); frameVisuals.Clear();
            if (material) UnityEngine.Object.Destroy(material);
            if (lineMaterial) UnityEngine.Object.Destroy(lineMaterial);
            // Title/note GameObjects are children of the private camera.
        }
    }
}
#endif
