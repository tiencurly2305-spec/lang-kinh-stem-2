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
    }
}
