using System;
using CardboardXR.Demos;
using CardboardXR.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class MrSmoke
{
    const string Running = "MR01.Smoke";
    static int step;
    static double timeout;
    static double next;

    static MrSmoke()
    {
        if (!SessionState.GetBool(Running, false)) return;
        Attach();
    }

    static void Attach()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        timeout = EditorApplication.timeSinceStartup + 110;
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/Core.unity");
        SessionState.SetBool(Running, true);
        SessionState.SetBool("MR01.SetupPresent", PlayerPrefs.HasKey("mr01-calibrated"));
        SessionState.SetInt("MR01.Setup", PlayerPrefs.GetInt("mr01-calibrated"));
        SessionState.SetBool("MR01.CameraPresent", PlayerPrefs.HasKey("mr01-camera"));
        SessionState.SetInt("MR01.Camera", PlayerPrefs.GetInt("mr01-camera"));
        SessionState.SetBool("MR01.RecentPresent", PlayerPrefs.HasKey("mr01-recent"));
        SessionState.SetString("MR01.Recent", PlayerPrefs.GetString("mr01-recent", ""));
        PlayerPrefs.DeleteKey("mr01-calibrated");
        PlayerPrefs.DeleteKey("mr01-camera");
        Attach();
        EditorApplication.isPlaying = true;
    }

    static bool Button(string name)
    {
        foreach (var button in UnityEngine.Object.FindObjectsByType<M3Button>(FindObjectsSortMode.None))
        {
            if (button.Text != name || !button.isActiveAndEnabled || !button.Interactable) continue;
            button.Button.onClick.Invoke();
            return true;
        }
        return false;
    }

    static bool Lesson(string scene)
        => SceneManager.GetSceneByName(scene).isLoaded && CoreServices.Instance != null;

    static void Tick()
    {
        if (!SessionState.GetBool(Running, false)) return;
        double t = EditorApplication.timeSinceStartup;
        if (t > timeout) { End(false); return; }
        if (!EditorApplication.isPlaying || t < next) return;
        try
        {
            bool pass = step switch
            {
                0 => Button("Bắt đầu"),
                1 => Button("Vào trang chủ"),
                2 => Button("Học tập"),
                3 => Button("Sinh học"),
                4 => Button("Mở bài Trái tim"),
                5 => Lesson("Biology") && UnityEngine.Object.FindFirstObjectByType<BiologyLesson>()?.AuraTopic == 5 && Button("Xoay 45°"),
                6 => Button("Tách lớp"),
                7 => Button("Lắp lại"),
                8 => Button("Trang chủ"),
                9 => Lesson("Lobby") && Button("Làm quen thao tác"),
                10 => Button("Làm quen thao tác"),
                11 => Button("Căn hướng nhìn"),
                12 => Button("Tiếp theo"),
                13 => Button("Kiểm tra tay"),
                _ => true
            };
            if (!pass) return;
            Debug.Log($"[MR01 SMOKE] PASS step {step}");
            next = t + .5;
            if (++step > 13) End(true);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            End(false);
        }
    }

    static void End(bool success)
    {
        SessionState.SetBool(Running, false);
        EditorApplication.update -= Tick;
        if (SessionState.GetBool("MR01.SetupPresent", false)) PlayerPrefs.SetInt("mr01-calibrated", SessionState.GetInt("MR01.Setup", 0));
        else PlayerPrefs.DeleteKey("mr01-calibrated");
        if (SessionState.GetBool("MR01.CameraPresent", false)) PlayerPrefs.SetInt("mr01-camera", SessionState.GetInt("MR01.Camera", 0));
        else PlayerPrefs.DeleteKey("mr01-camera");
        if (SessionState.GetBool("MR01.RecentPresent", false)) PlayerPrefs.SetString("mr01-recent", SessionState.GetString("MR01.Recent", ""));
        else PlayerPrefs.DeleteKey("mr01-recent");
        PlayerPrefs.Save();
        Debug.Log($"[MR01 SMOKE] {(success ? "PASS" : "FAIL")} completed {step}/14 (Editor callbacks)");
        EditorApplication.Exit(success ? 0 : 1);
    }
}
