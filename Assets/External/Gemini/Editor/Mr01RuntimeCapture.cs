using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using CardboardXR.Demos;
using CardboardXR.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CardboardXR.Gemini.Editor
{
    /// <summary>
    /// V25.1 PlayMode runtime Game View PNG capture across the LIVE MR-01 single shell (Core.unity).
    /// Navigates real runtime UI buttons & scenes (NOT prefab mockups) and writes PNGs + SHA-256 manifest.
    /// Does NOT build APK or alter any scene/project settings.
    /// </summary>
    [InitializeOnLoad]
    public static class Mr01RuntimeCapture
    {
        const string RunningKey = "MR01.RuntimeCapture.Active";
        const string OutDirKey = "MR01.RuntimeCapture.OutDir";

        static int step;
        static double timeout;
        static double next;
        static readonly List<string> manifestLines = new List<string>();

        static Mr01RuntimeCapture()
        {
            if (!SessionState.GetBool(RunningKey, false)) return;
            Attach();
        }

        static void Attach()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            timeout = EditorApplication.timeSinceStartup + 180;
        }

        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable("MR01_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(outDir))
                outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "MR01_RuntimeCaptures"));
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Core.unity");
            SessionState.SetBool(RunningKey, true);
            SessionState.SetString(OutDirKey, outDir);
            SessionState.SetBool("MR01Cap.SetupPresent", PlayerPrefs.HasKey("mr01-calibrated"));
            SessionState.SetInt("MR01Cap.Setup", PlayerPrefs.GetInt("mr01-calibrated"));
            SessionState.SetBool("MR01Cap.CamPresent", PlayerPrefs.HasKey("mr01-camera"));
            SessionState.SetInt("MR01Cap.Cam", PlayerPrefs.GetInt("mr01-camera"));
            PlayerPrefs.DeleteKey("mr01-calibrated");
            PlayerPrefs.DeleteKey("mr01-camera");
            SessionState.SetBool("MR01Cap.Reload", EditorSettings.enterPlayModeOptionsEnabled);
            EditorSettings.enterPlayModeOptionsEnabled = false;

            EditorApplication.delayCall += () =>
            {
                step = 0;
                manifestLines.Clear();
                Attach();
                EditorApplication.EnterPlaymode();
            };
        }

        static bool HasButton(string name, bool byId = false)
        {
            foreach (var button in UnityEngine.Object.FindObjectsByType<M3Button>(FindObjectsInactive.Exclude))
                if ((byId ? button.name : button.Text) == name && button.isActiveAndEnabled && button.Interactable)
                    return true;
            return false;
        }

        static bool Click(string name, bool byId = false)
        {
            foreach (var button in UnityEngine.Object.FindObjectsByType<M3Button>(FindObjectsInactive.Exclude))
            {
                if ((byId ? button.name : button.Text) != name || !button.isActiveAndEnabled || !button.Interactable)
                    continue;
                button.Button.onClick.Invoke();
                return true;
            }
            return false;
        }

        static bool CaptureCamera(string screenId, string route)
        {
            Camera cam = FindBestRuntimeCamera();
            if (cam == null) return false;
            string outDir = SessionState.GetString(OutDirKey, "");
            if (string.IsNullOrEmpty(outDir)) return false;
            Directory.CreateDirectory(outDir);
            string filePath = Path.Combine(outDir, screenId + ".png");

            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                byte[] png = tex.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(tex);
                File.WriteAllBytes(filePath, png);
                string hash = Sha256Hex(png);
                string line = $"{screenId} | {w}x{h} | {png.Length}B | sha256={hash.Substring(0, 16)} | route={route}";
                manifestLines.Add(line);
                Debug.Log("[MR01 CAPTURE] " + line);
                return true;
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        static Camera FindBestRuntimeCamera()
        {
            Camera fallback = null;
            foreach (var cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude))
            {
                if (!cam || !cam.isActiveAndEnabled) continue;
                if (cam.name.Contains("Left") || cam.CompareTag("MainCamera")) return cam;
                if (fallback == null) fallback = cam;
            }
            return fallback ?? Camera.main;
        }

        static string Sha256Hex(byte[] data)
        {
            using var sha = SHA256.Create();
            var bytes = sha.ComputeHash(data);
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        static bool SceneLoaded(string name) => SceneManager.GetSceneByName(name).isLoaded && CoreServices.Instance != null;

        static void Tick()
        {
            if (!SessionState.GetBool(RunningKey, false)) return;
            double t = EditorApplication.timeSinceStartup;
            if (t > timeout) { Finish(false); return; }
            if (!EditorApplication.isPlaying || t < next) return;

            try
            {
                bool ok = step switch
                {
                    0  => HasButton("Bắt đầu") && CaptureCamera("H01_Welcome", "Startup > Welcome") && Click("Bắt đầu"),
                    1  => HasButton("Vào trang chủ") && CaptureCamera("H02_Calibration", "Startup > Calibration") && Click("Vào trang chủ"),
                    2  => HasButton("Gate_Apps", true) && CaptureCamera("H03_HomeHub", "Lobby > HomeHub") && Click("Gate_Apps", true),
                    3  => HasButton("Trang chủ") && CaptureCamera("U05_AppsMediaHub", "HomeHub > Gate_Apps") && Click("Trang chủ"),
                    4  => Click("Gate_System", true),
                    5  => HasButton("Mic & Loa") && CaptureCamera("U01_SystemCameraHands", "HomeHub > Gate_System > Camera & Tay") && Click("Mic & Loa"),
                    6  => HasButton("Trang chủ") && CaptureCamera("U01_SystemMicSpeaker", "HomeHub > Gate_System > Mic & Loa") && Click("Trang chủ"),
                    7  => Click("Dock_Aura", true),
                    8  => HasButton("Đóng") && CaptureCamera("A01_AuraWorkspace", "HomeHub > Dock_Aura") && Click("Đóng"),
                    9  => Click("Gate_Learning", true),
                    10 => HasButton("Subj_Math", true) && CaptureCamera("H04_LearningSubjects", "HomeHub > Gate_Learning") && Click("Subj_Math", true),
                    11 => Click("Hệ trục Oxyz"),
                    12 => HasButton("Về Học tập") && CaptureCamera("T01_MathOxyz", "Learning > Math > Oxyz") && Click("Về Học tập"),
                    13 => Click("Subj_Astronomy", true),
                    14 => Click("Trái Đất phân lớp"),
                    15 => HasButton("Về Học tập") && CaptureCamera("K03_GeoEarth", "Learning > Geography > Earth4Layer") && Click("Về Học tập"),
                    16 => Click("Subj_Biology", true),
                    17 => HasButton("BtnOpenSelectedLesson", true) && CaptureCamera("H05_BioCurriculum", "Learning > Biology > Curriculum") && Click("BtnOpenSelectedLesson", true),
                    18 => SceneLoaded("Biology") && HasButton("BtnSplit", true) && CaptureCamera("S02_HeartDefault", "Biology > Heart Default") && Click("BtnSplit", true),
                    19 => HasButton("Dock_4", true) && CaptureCamera("S03_HeartSeparated", "Biology > Heart Separated") && Click("Dock_4", true),
                    20 => HasButton("Dock_0", true) && CaptureCamera("S05_BioDissectionTools", "Biology > Heart > Dissection Tools") && Click("Dock_0", true),
                    21 => SceneLoaded("Lobby") && Click("Gate_Practice", true),
                    22 => HasButton("BtnFreeLabMR", true) && CaptureCamera("H06_PracticeGateway", "HomeHub > Gate_Practice") && Click("BtnFreeLabMR", true),
                    23 => SceneLoaded("Chemistry") && GameObject.Find("Bàn Hóa học MR") && HasButton("Hóa chất") && CaptureCamera("C01_ChemFreeLab", "Practice > Chemistry FreeLab") && Click("Hóa chất"),
                    24 => HasButton("Fe + HCl") && CaptureCamera("C03_ChemReagents", "Chemistry > Reagents Shelf") && Click("Fe + HCl"),
                    25 => HasButton("Rót 5 mL") && Click("Mở nắp") && Click("Rót 5 mL") && CaptureCamera("C04_ChemFeHCl", "Chemistry > Fe+HCl Reacting"),
                    _  => true
                };
                if (!ok) return;
                next = t + 0.55;
                if (++step > 25) Finish(true);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Finish(false);
            }
        }

        static void Finish(bool success)
        {
            SessionState.SetBool(RunningKey, false);
            EditorSettings.enterPlayModeOptionsEnabled = SessionState.GetBool("MR01Cap.Reload", false);
            EditorApplication.update -= Tick;

            if (SessionState.GetBool("MR01Cap.SetupPresent", false)) PlayerPrefs.SetInt("mr01-calibrated", SessionState.GetInt("MR01Cap.Setup", 0));
            else PlayerPrefs.DeleteKey("mr01-calibrated");
            if (SessionState.GetBool("MR01Cap.CamPresent", false)) PlayerPrefs.SetInt("mr01-camera", SessionState.GetInt("MR01Cap.Cam", 0));
            else PlayerPrefs.DeleteKey("mr01-camera");
            PlayerPrefs.Save();

            string outDir = SessionState.GetString(OutDirKey, "");
            if (!string.IsNullOrEmpty(outDir) && Directory.Exists(outDir))
                File.WriteAllLines(Path.Combine(outDir, "capture-manifest.txt"), manifestLines);

            Debug.Log($"[MR01 CAPTURE] {(success ? "PASS" : "FAIL")} completed {step}/26 ({manifestLines.Count} PNGs)");
            EditorApplication.Exit(success ? 0 : 1);
        }
    }
}
