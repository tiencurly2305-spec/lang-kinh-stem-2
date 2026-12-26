using System;
using System.Collections.Generic;
using System.IO;
using CardboardXR.Gemini.MR01;
using UnityEditor;
using UnityEngine;

namespace CardboardXR.Gemini.Editor
{
    /// <summary>
    /// Unity Editor verification utility implementing DESIGN-SYSTEM/README.md:
    /// captures real Unity renders using ScreenCapture.CaptureScreenshot with unique ID-SHA12.png naming
    /// into MR01_Captures/ (outside Assets/) for 50% overlay comparison with DESIGN-SYSTEM/MR01/v2.
    /// </summary>
    public sealed class Mr01CaptureTool : EditorWindow
    {
        const string DefaultManifestRelPath = "HANDOFF/gemini/mr01.csv";
        const string DefaultOutputFolder = "MR01_Captures";

        Mr01ScreenId m_SelectedScreen = Mr01ScreenId.H03;
        readonly Dictionary<string, string> m_ShaById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string m_StatusMessage = "Ready. Load HANDOFF/gemini/mr01.csv to bind SHA-256 hashes.";

        [MenuItem("Tools/Lang Kinh STEM/MR-01/Capture Verification Window")]
        public static void OpenWindow()
        {
            var win = GetWindow<Mr01CaptureTool>("MR-01 V2 Capture");
            win.minSize = new Vector2(380f, 220f);
            win.LoadManifest();
        }

        void LoadManifest()
        {
            m_ShaById.Clear();
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string csvPath = Path.Combine(projectRoot, DefaultManifestRelPath);
            if (!File.Exists(csvPath))
            {
                m_StatusMessage = "Manifest not found: " + DefaultManifestRelPath;
                return;
            }

            string[] lines = File.ReadAllLines(csvPath);
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line)) continue;
                string[] cols = line.Split(',');
                if (cols.Length >= 3)
                    m_ShaById[cols[0].Trim()] = cols[2].Trim();
            }
            m_StatusMessage = $"Loaded {m_ShaById.Count}/63 MR-01 V2 hashes from {DefaultManifestRelPath}.";
        }

        void OnGUI()
        {
            GUILayout.Label("MR-01 V2 Real Render Capture (DESIGN-SYSTEM/README.md)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(m_StatusMessage, MessageType.Info);

            m_SelectedScreen = (Mr01ScreenId)EditorGUILayout.EnumPopup("Target MR-01 ID", m_SelectedScreen);

            string idStr = m_SelectedScreen.ToString();
            string sha12 = m_ShaById.TryGetValue(idStr, out var fullSha) && fullSha.Length >= 12
                ? fullSha.Substring(0, 12)
                : "UNKNOWNSHA12";
            string fileName = $"{idStr}-{sha12}.png";

            EditorGUILayout.LabelField("Output File (outside Assets):", Path.Combine(DefaultOutputFolder, fileName));
            EditorGUILayout.LabelField("Expected Aspect:",
                m_SelectedScreen == Mr01ScreenId.P04 ? "756 x 1344 (9:16 Portrait)" : "1344 x 756 (16:9 Landscape)");

            GUILayout.Space(8f);
            if (GUILayout.Button("Reload mr01.csv Manifest"))
                LoadManifest();

            GUI.enabled = m_ShaById.Count == 63;
            if (GUILayout.Button($"Capture Real Unity Render -> {fileName}"))
                CaptureCurrentFrame(fileName);
            GUI.enabled = true;
        }

        void CaptureCurrentFrame(string fileName)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = Path.Combine(projectRoot, DefaultOutputFolder);
            Directory.CreateDirectory(outDir);
            string fullPath = Path.Combine(outDir, fileName);

            ScreenCapture.CaptureScreenshot(fullPath, 1);
            m_StatusMessage = $"Queued capture: {fullPath} (run 1 frame in Game View to flush PNG).";
            Debug.Log($"[MR-01 Capture] {m_StatusMessage}");
        }

        /// <summary>
        /// Batchmode real Unity URP camera render capture for ChatGPT QA visual comparison against MR-01 V2 (63 PNGs).
        /// Outputs outside Assets/ into MR01_Captures/ with ID-SHA12.png naming and a verification manifest JSON.
        /// </summary>
        public static void BatchRenderPrefabsForQa()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string csvPath = Path.Combine(projectRoot, DefaultManifestRelPath);
            string outDir = Path.Combine(projectRoot, DefaultOutputFolder);
            Directory.CreateDirectory(outDir);

            var shaById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(csvPath))
            {
                string[] lines = File.ReadAllLines(csvPath);
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] cols = lines[i].Trim().Split(',');
                    if (cols.Length >= 3) shaById[cols[0].Trim()] = cols[2].Trim();
                }
            }

            (string id, string prefabPath)[] targets =
            {
                ("H03", "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Nav_HomeHubPanel.prefab"),
                ("H04", "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Nav_LearningSubjectsPanel.prefab"),
                ("S03", "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Heart_LeftVentriclePanel.prefab"),
                ("C02", "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Chem_SupplyPickerPanel.prefab"),
                ("T02", "Assets/External/Gemini/UI_MR01/Prefabs/MR01_PhysMath_FormulaParamPanel.prefab"),
                ("A01", "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Aura_OrbAnd8StatesPanel.prefab"),
                ("P01", "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Cast_ClassroomWifiQrPanel.prefab"),
                ("L09", "Assets/External/Gemini/UI_MR01/Prefabs/MR01_PalmMenu_3x4.prefab"),
                ("U01", "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Apps_MediaHub_Proposal.prefab"),
                ("U03", "Assets/External/Gemini/UI_MR01/Prefabs/MR01_System_SettingsAndLibraryPanel.prefab"),
            };

            const int W = 1344;
            const int H = 756;

            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);

            var camGo = new GameObject("MR01_QA_Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.09f, 0.12f, 1f);
            cam.orthographic = false;
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 50f;

            var lightGo = new GameObject("MR01_QA_Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            lightGo.transform.rotation = Quaternion.Euler(25f, -20f, 0f);

            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;

            var logLines = new List<string>();
            int ok = 0;
            foreach (var (id, prefabPath) in targets)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null)
                {
                    Debug.LogError($"[MR-01 BatchCapture] Missing prefab: {prefabPath}");
                    continue;
                }
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.transform.position = Vector3.zero;
                inst.transform.rotation = Quaternion.identity;

                // Ensure any WorldSpace Canvas uses our QA camera & fits cleanly in frame
                foreach (var cv in inst.GetComponentsInChildren<Canvas>(true))
                {
                    cv.worldCamera = cam;
                }

                // Compute visual bounds across Renderers and RectTransforms
                var bounds = new Bounds(Vector3.zero, Vector3.zero);
                bool hasBounds = false;
                var corners = new Vector3[4];
                foreach (var rtr in inst.GetComponentsInChildren<RectTransform>(true))
                {
                    rtr.GetWorldCorners(corners);
                    for (int c = 0; c < 4; c++)
                    {
                        if (!hasBounds) { bounds = new Bounds(corners[c], Vector3.zero); hasBounds = true; }
                        else bounds.Encapsulate(corners[c]);
                    }
                }
                foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
                {
                    if (!hasBounds) { bounds = rend.bounds; hasBounds = true; }
                    else bounds.Encapsulate(rend.bounds);
                }

                if (!hasBounds) bounds = new Bounds(Vector3.zero, new Vector3(1.0f, 0.6f, 0.1f));
                float maxSpan = Mathf.Max(bounds.size.x, bounds.size.y * (16f / 9f), 0.35f);
                float dist = (maxSpan * 0.68f) / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                camGo.transform.position = bounds.center + new Vector3(0f, 0f, -Mathf.Max(0.45f, dist));
                camGo.transform.LookAt(bounds.center);

                Canvas.ForceUpdateCanvases();
                cam.Render();

                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = null;

                string fullSha = shaById.TryGetValue(id, out var s) ? s : "UNKNOWNSHA12";
                string sha12 = fullSha.Length >= 12 ? fullSha.Substring(0, 12) : fullSha;
                string fileName = $"{id}-{sha12}.png";
                string fullOut = Path.Combine(outDir, fileName);
                File.WriteAllBytes(fullOut, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(inst);

                ok++;
                logLines.Add($"{id},{fileName},{W}x{H},{fullSha},{prefabPath}");
                Debug.Log($"[MR-01 BatchCapture] Rendered {fileName} ({W}x{H}) from {prefabPath}");
            }

            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            File.WriteAllLines(Path.Combine(outDir, "capture_manifest.csv"), logLines);
            Debug.Log($"[MR-01 BatchCapture] Completed {ok}/{targets.Length} real Unity URP renders in {outDir}");
        }
    }
}
