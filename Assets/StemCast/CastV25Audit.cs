#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using CardboardXR.Demos;
using UnityEngine;

namespace Stem.Cast
{
    public static class CastV25Audit
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("CAST V25 FAIL: " + name);
        }

        // Unity -batchmode -quit -executeMethod Stem.Cast.CastV25Audit.Run
        // Structural runtime-object checks only; not a substitute for a live LAN session.
        public static void Run()
        {
            foreach (string id in new[] { "lobby", "math", "physics", "chemistry", "biology", "geography", "english","history","entertainment" })
                Check(I10ClassroomContent.CanonicalScope(id) == id, "scope " + id);
            Check(I10ClassroomContent.CanonicalScope("mathematics") == "math", "math alias");
            foreach (string id in new[] { "", "video", "browser", "aura", "camera" })
                Check(I10ClassroomContent.CanonicalScope(id) == null, "deny " + id);

            var root = new GameObject("CAST approval audit");
            var other = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var model = GameObject.CreatePrimitive(PrimitiveType.Cube);
                model.transform.SetParent(root.transform, false);
                var marker = root.AddComponent<I10ClassroomContent>();
                Check(marker.Set("geography", model.transform, "Địa lý"), "explicit geography opt-in");
                Check(!marker.Set("math", other.transform, "outside"), "deny external root");
                var renderer = model.GetComponent<Renderer>();
                Check(CastPublicView.IsPublicGeometry(renderer, root.transform), "approved mesh");
                Check(!CastPublicView.IsPublicGeometry(other.GetComponent<Renderer>(), root.transform), "deny outside mesh");
                var cached = new List<Renderer> { renderer };
                var frame = new List<Renderer>();
                CastPublicView.CollectFrameVisuals(cached, root.transform, frame);
                Check(frame.Count == 1, "public capture cache");
                model.SetActive(false);
                Check(!CastPublicView.IsPublicGeometry(renderer, root.transform), "deny disabled model");
                model.SetActive(true);
                var canvas = new GameObject("private canvas", typeof(RectTransform), typeof(Canvas));
                canvas.transform.SetParent(root.transform, false);
                model.transform.SetParent(canvas.transform, false);
                Check(!CastPublicView.IsPublicGeometry(renderer, root.transform), "deny canvas descendant");
                CastPublicView.CollectFrameVisuals(cached, root.transform, frame);
                Check(frame.Count == 0, "cached mesh reparented to private Canvas");
                model.transform.SetParent(root.transform, false);
                var cameraObj = new GameObject("private camera", typeof(Camera));
                cameraObj.transform.SetParent(root.transform, false);
                model.transform.SetParent(cameraObj.transform, false);
                Check(!CastPublicView.IsPublicGeometry(renderer, root.transform), "deny camera descendant");
                CastPublicView.CollectFrameVisuals(cached, root.transform, frame);
                Check(frame.Count == 0, "cached mesh reparented to private Camera");
                var cam = cameraObj.GetComponent<Camera>();
                I10CastHost.ConfigureLessonCamera(cam);
                Check(cam.stereoTargetEye == StereoTargetEyeMask.None &&
                    cam.cullingMask == 0, "no scene draw");
                other.layer=BiologyLesson.ClassroomGeometryLayer;
                other.transform.position=CastPublicView.Origin;
                Check((cam.cullingMask & (1<<other.layer))==0 && !CastPublicView.IsPublicGeometry(other.GetComponent<Renderer>(),root.transform),"deny private layer 26 impostor");
                var skinObj=new GameObject("approved deformation");
                skinObj.transform.SetParent(root.transform,false);
                var skin=skinObj.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh=model.GetComponent<MeshFilter>().sharedMesh;
                Check(CastPublicView.IsPublicGeometry(skin,root.transform),"skinned lesson geometry");
                model.transform.SetParent(root.transform, false);
                CastPublicView.CollectFrameVisuals(cached, root.transform, frame);
                Check(frame.Count == 1, "returned public mesh");
                var line = new GameObject("lesson line").AddComponent<LineRenderer>();
                line.transform.SetParent(root.transform, false);
                line.positionCount = 2;
                Check(CastPublicView.IsPublicGeometry(line, root.transform), "lesson line");
                int before = I10ClassroomContent.Revision;
                marker.SetPublicText("Public audit text");
                Check(I10ClassroomContent.Revision != before, "scope invalidation");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(other);
            }
            Debug.Log("[CAST V25] Scope/geometry/mono structural audit PASS. DEVICE_PENDING.");
        }
    }
}
#endif
