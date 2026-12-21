using System;
using System.Linq;
using System.IO;
using CardboardXR.Demos;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
public static class StemCheck
{
    static int checks;
    static void Expect(bool b,string s) { if(!b)throw new Exception(s);checks++; }
    public static void Run()
    {
        checks=0;
        var p=new PracticeSession();
        for(int i=0;i<9;i++) {
            p.Reset(i); Expect(p.Index==i && !p.Paused && p.Scale==1,"reset");
            p.Act();
            if (i==2 || i==3 || i==5 || i==8) {
                Expect(p.Phase==PracticeSession.State.Held,"hold");
                p.Lost(); p.Act();
                Expect(p.Phase==PracticeSession.State.Lost && p.Position==0 && p.Scale==1,"freeze");
                p.Found(); Expect(p.Paused,"reacquire");
                p.Act(); Expect(!p.Paused && p.Position==0,"regrab");
                if (i==2||i==3) {
                    p.Act(-1); Expect(p.Phase==PracticeSession.State.Held,"off target");
                }
                p.Act();
            }
            if(i==7) {
                Expect(p.Phase==PracticeSession.State.Confirm,"palm"); p.Act();
            }
            if(i==5) {
                for(int j=0;j<20;j++)p.Act();
                Expect(p.Scale==2,"zoom max");p.Lost();p.Act(-1);
                Expect(p.Scale==2,"lost one hand");p.Found();p.Act();
                for(int j=0;j<22;j++)p.Act(-1);
                Expect(p.Scale==.5f,"zoom min");
            } else if(i==8) Expect(p.Position==1,"free");
            else Expect(p.Phase==PracticeSession.State.Done,"done "+i);
        }
        p.Lost(); p.Undo(); Expect(p.Position==1, "no undo during loss");
        p.Found(); p.Act(); p.Undo(); Expect(p.Position==0,"undo after regrab");
        p.Reset(8); p.Undo(); Expect(p.Position==0 && p.Feedback=="","new session");
        var scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).ToArray();
        Expect(scenes.Length==12,"12 scenes");
        foreach(var s in scenes) Expect(AssetDatabase.AssetPathToGUID(s.path)==s.guid.ToString(),"scene "+s.path);
        var cat=AssetDatabase.LoadAssetAtPath<DemoCatalog>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:DemoCatalog")[0]));
        foreach(var id in new[]{"biology","physics","chemistry"}) Expect(cat.IndexOf(id)>=0,id);
        Debug.Log("STEM CHECK PASS "+checks);
    }

    public static void RunLessonCastPreview()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_Project/Demos/Biology/Resources/SinhHoc/Tim.fbx");
        Expect(source && source.GetComponentsInChildren<MeshFilter>(true)
            .Count(part => part.name == "VH_M_heart_left_ventricle" && part.sharedMesh) == 1,
            "Heart model must contain one left ventricle mesh");

        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        Expect(shader, "Missing URP unlit shader");
        var root = new GameObject("I12 synthetic cast check");
        root.transform.position = new Vector3(1000, 1000, 1000);
        var roomMaterial = new Material(shader);
        var lessonMaterial = new Material(shader);
        var frame = new RenderTexture(128, 72, 24);
        var pixels = new Texture2D(128, 72, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        try
        {
            var camera = root.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 1f;
            camera.farClipPlane = 10f;
            camera.targetTexture = frame;
            roomMaterial.SetColor("_BaseColor", Color.red);
            lessonMaterial.SetColor("_BaseColor", Color.cyan);

            void Quad(string name, float x, Material material, int layer)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = name;
                quad.transform.SetParent(root.transform, false);
                quad.transform.localPosition = new Vector3(x, 0, 3);
                quad.layer = layer;
                quad.GetComponent<Renderer>().sharedMaterial = material;
            }

            Quad("Red camera-layer sentinel", -.75f, roomMaterial, 0);
            Quad("Cyan synthetic heart-layer sentinel", .75f, lessonMaterial, BiologyLesson.ClassroomGeometryLayer);

            void ReadFrame()
            {
                var request = new RenderPipeline.StandardRequest { destination = frame };
                Expect(RenderPipeline.SupportsRenderRequest(camera, request), "URP render request unavailable");
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = frame;
                pixels.ReadPixels(new Rect(0, 0, 128, 72), 0, 0);
                pixels.Apply();
            }

            I10CastHost.ConfigureLessonCamera(camera);
            camera.cullingMask |= 1;
            ReadFrame();
            var red = pixels.GetPixel(37, 36);
            Expect(red.r > .7f && red.g < .25f && red.b < .25f, "Red sentinel not visible in control");

            I10CastHost.ConfigureLessonCamera(camera);
            ReadFrame();
            var safe = pixels.GetPixel(37, 36);
            var cyan = pixels.GetPixel(91, 36);
            Expect(safe.r < .40f && safe.g < .40f && safe.b < .40f, "Red sentinel leaked into lesson frame");
            Expect(cyan.r < .25f && cyan.g > .7f && cyan.b > .7f, "Lesson sentinel not visible");
            var proof = Environment.GetEnvironmentVariable("STEM_I12_CAST_PREVIEW");
            if (!string.IsNullOrEmpty(proof)) File.WriteAllBytes(proof, pixels.EncodeToPNG());
            Debug.Log("I12 CAST PREVIEW PASS | red control visible, red excluded, cyan retained | left ventricle mesh present");
        }
        finally
        {
            RenderTexture.active = previous;
            frame.Release();
            foreach (var obj in new UnityEngine.Object[] { root, frame, pixels, roomMaterial, lessonMaterial })
                UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}

