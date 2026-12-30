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
        timeout = EditorApplication.timeSinceStartup + 165;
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
            SessionState.SetBool("MR01.ReloadOptions", EditorSettings.enterPlayModeOptionsEnabled);
        EditorSettings.enterPlayModeOptionsEnabled = false;
        SessionState.SetInt("MR01.UserIdleTime", EditorPrefs.GetInt("ApplicationIdleTime", -1));
        SessionState.SetInt("MR01.UserInteractionMode", EditorPrefs.GetInt("InteractionMode", -1));
        EditorPrefs.SetInt("ApplicationIdleTime", 0);
        EditorPrefs.SetInt("InteractionMode", 1);
        typeof(EditorApplication).GetMethod("UpdateInteractionModeSettings",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.Invoke(null, null);
        Application.runInBackground = true;
        EditorApplication.delayCall += () => {
            Attach();
            EditorApplication.EnterPlaymode();
        };
    }

    static bool Button(string name, bool byId = false)
    {
        foreach (var button in UnityEngine.Object.FindObjectsByType<M3Button>(FindObjectsSortMode.None))
        {
            if ((byId ? button.name : button.Text) != name || !button.isActiveAndEnabled || !button.Interactable) continue;
            button.Button.onClick.Invoke();
            return true;
        }
        return false;
    }

    static bool Lesson(string scene)
        => SceneManager.GetSceneByName(scene).isLoaded && CoreServices.Instance != null;

    static bool OfflineHeartAnswerVisible()
    {
        foreach (var label in UnityEngine.Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None))
            if (label.name == "Nội dung" && label.text.Contains("Tâm thất trái") && label.text.Contains("áp suất"))
                return true;
        return false;
    }

    static bool EnterCatalogRoom(string roomId)
    {
        var core = CoreServices.Instance;
        if (core == null || core.Demos == null || core.Demos.IsBusy || core.Demos.Catalog == null) return false;
        int idx = core.Demos.Catalog.IndexOf(roomId);
        if (idx < 0) return false;
        core.Demos.Enter(idx);
        return true;
    }

    static bool ExitActiveRoomToLobby()
    {
        var core = CoreServices.Instance;
        if (core == null || core.Demos == null || core.Demos.IsBusy) return false;
        return core.Demos.TryExitToLobby();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Running, false)) return;
        double t = EditorApplication.timeSinceStartup;
        if (t > timeout) { End(false); return; }
        if (!EditorApplication.isPlaying) return;
        Application.runInBackground = true;
        if (t < next) return;
        try
        {
            bool pass = step switch
            {
                0 => Button("Bắt đầu"),
                1 => Button("Vào trang chủ"),
                2 => Button("Gate_Learning", true),
                3 => Button("Subj_Biology", true),
                4 => Button("BtnOpenSelectedLesson", true),
                5 => Lesson("Biology") && UnityEngine.Object.FindAnyObjectByType<BiologyLesson>()?.AuraTopic == 5 && Button("Act_0", true),
                6 => Button("BtnSplit", true),
                7 => Button("BtnSplit", true),
                8 => Button("Dock_2", true),
                9 => Button("Xem lời giải"),
                10 => OfflineHeartAnswerVisible() && Button("Trở lại bài"),
                11 => Button("Dock_0", true),
                12 => Lesson("Lobby") && Button("Gate_Practice", true),
                13 => Button("BtnOnboarding28", true),
                14 => Button("Căn hướng nhìn"),
                15 => Button("Tiếp theo"),
                16 => Button("Kiểm tra tay"),
                17 => Button("Bỏ qua"),
                18 => Button("BtnFreeLabMR", true),
                19 => Lesson("Chemistry") && GameObject.Find("Bàn Hóa học MR") &&
                      (UnityEngine.Object.FindAnyObjectByType<CardboardXR.Demos.Chemistry.ChemistryLab>()?.SpawnedStarterToolCount ?? 0) >= 6 &&
                      Button("Hóa chất"),
                20 => ExitActiveRoomToLobby(),
                21 => Lesson("Lobby") && Button("Gate_Learning", true),
                22 => Button("Subj_Math", true),
                23 => Button("Đồ thị hàm số"),
                24 => Button("Các mô hình") && true,
                25 => Button("Địa lý 3D (5 mô hình)"),
                26 => Button("Hệ Mặt Trời"),
                27 => EnterCatalogRoom("physics"),
                28 => Lesson("Physics") && UnityEngine.Object.FindAnyObjectByType<PhysicsLesson>() != null && EnterCatalogRoom("history"),
                29 => Lesson("History") && EnterCatalogRoom("entertainment"),
                30 => Lesson("Entertainment") && ExitActiveRoomToLobby(),
                31 => Lesson("Lobby") && !CoreServices.Instance.Demos.IsBusy,
                _ => true
            };
            if (!pass) return;
            Debug.Log($"[MR01 SMOKE] PASS step {step}");
            next = t + .5;
            if (++step > 31) End(true);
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
        EditorSettings.enterPlayModeOptionsEnabled = SessionState.GetBool("MR01.ReloadOptions", false);
        int savedIdle = SessionState.GetInt("MR01.UserIdleTime", -1);
        int savedMode = SessionState.GetInt("MR01.UserInteractionMode", -1);
        if (savedIdle != -1) EditorPrefs.SetInt("ApplicationIdleTime", savedIdle);
        if (savedMode != -1) EditorPrefs.SetInt("InteractionMode", savedMode);
        typeof(EditorApplication).GetMethod("UpdateInteractionModeSettings",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.Invoke(null, null);
        EditorApplication.update -= Tick;
        if (SessionState.GetBool("MR01.SetupPresent", false)) PlayerPrefs.SetInt("mr01-calibrated", SessionState.GetInt("MR01.Setup", 0));
        else PlayerPrefs.DeleteKey("mr01-calibrated");
        if (SessionState.GetBool("MR01.CameraPresent", false)) PlayerPrefs.SetInt("mr01-camera", SessionState.GetInt("MR01.Camera", 0));
        else PlayerPrefs.DeleteKey("mr01-camera");
        if (SessionState.GetBool("MR01.RecentPresent", false)) PlayerPrefs.SetString("mr01-recent", SessionState.GetString("MR01.Recent", ""));
        else PlayerPrefs.DeleteKey("mr01-recent");
        PlayerPrefs.Save();
        Debug.Log($"[MR01 SMOKE] {(success ? "PASS" : "FAIL")} completed {step}/32 (5 rooms + Math/Geo verified)");
        int exitCode = success ? 0 : 1;
        if (EditorApplication.isPlaying)
        {
            void OnPlayModeChanged(PlayModeStateChange state)
            {
                if (state != PlayModeStateChange.EnteredEditMode) return;
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                EditorApplication.Exit(exitCode);
            }
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.ExitPlaymode();
        }
        else
        {
            EditorApplication.Exit(exitCode);
        }
    }
}
