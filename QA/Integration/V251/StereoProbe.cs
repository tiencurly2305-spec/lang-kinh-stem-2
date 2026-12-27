#if DEVELOPMENT_BUILD || UNITY_EDITOR
// QA only. Opt in with the project's stereoProbe=1 launch option in a diagnostic build.
// Place beside CoreV25RuntimeGuard.cs in a separate reviewed worktree. Never captures images.
using UnityEngine;
using CardboardXR.Stereo;

namespace CardboardXR.Demos
{
    [DefaultExecutionOrder(30000)]
    public sealed class StereoProbe : MonoBehaviour
    {
        float next;
        int samples;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (LaunchOptions.GetInt("stereoProbe", 0) != 1) return;
            var obj = new GameObject("V251 geometry probe");
            DontDestroyOnLoad(obj);
            obj.AddComponent<StereoProbe>();
        }

        void LateUpdate()
        {
            if (Time.unscaledTime < next || samples >= 30) return;
            next = Time.unscaledTime + 2f;
            var core = CoreServices.Instance;
            if (!core || !core.Rig || core.Rig.IsMono || !core.Passthrough) return;
            bool ar = core.Passthrough.IsOn;
            if (ar && !core.Passthrough.HasRecentCameraImage) return;
            var panel = GameObject.Find(ar ? "Passthrough Screen" : "MR-01 RGB");
            if (!panel || !panel.TryGetComponent<Renderer>(out var renderer) || !renderer.enabled ||
                !panel.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return;
            var bound = filter.sharedMesh.bounds;
            if (bound.size.x <= 0 || bound.size.y <= 0 || bound.size.z > 0.001f) return;
            var transformToPanel = panel.transform.worldToLocalMatrix;
            int width = Screen.width, height = Screen.height;
            if (width < 2 || height < 2) return;
            samples++;
            for (int eye = 0; eye < 2; ++eye)
            {
                int useful = 0, outside = 0, lower = 0, upper = 0, left = 0, right = 0;
                const int N = 33;
                for (int j = 0; j < N; ++j)
                for (int i = 0; i < N; ++i)
                {
                    // StereoRig inverts the actual viewer distortion and rejects off-lens UV.
                    float x = eye * (width * .5f) + .5f + i * (width * .5f - 1f) / (N - 1);
                    float y = .5f + j * (height - 1f) / (N - 1);
                    Ray? ray = core.Rig.RayFromScreen(new Vector2(x, y));
                    if (!ray.HasValue) continue;
                    ++useful;
                    Vector3 o = transformToPanel.MultiplyPoint3x4(ray.Value.origin);
                    Vector3 d = transformToPanel.MultiplyVector(ray.Value.direction);
                    if (Mathf.Abs(d.z) < 1e-7f) { ++outside; continue; }
                    float t = (bound.center.z - o.z) / d.z;
                    Vector3 p = o + t * d;
                    if (!(t > 0 && !float.IsNaN(p.x) && !float.IsInfinity(p.x) && !float.IsNaN(p.y) && !float.IsInfinity(p.y))) { ++outside; continue; }
                    bool miss = false;
                    if (p.x < bound.min.x) { ++left; miss = true; }
                    if (p.x > bound.max.x) { ++right; miss = true; }
                    if (p.y < bound.min.y) { ++lower; miss = true; }
                    if (p.y > bound.max.y) { ++upper; miss = true; }
                    if (miss) ++outside;
                }
                Debug.Log($"[QA251] frame={Time.frameCount} ar={ar} eye={eye} useful={useful} outside={outside} " +
                          $"panelLRBT={left},{right},{lower},{upper} geometryOnly=1");
            }
        }
    }
}
#endif
