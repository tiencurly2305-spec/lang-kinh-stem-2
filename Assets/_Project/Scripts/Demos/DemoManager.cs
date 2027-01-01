using System.Collections;
using CardboardXR.Hands;
using CardboardXR.Stereo;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CardboardXR.Demos
{
    // Moves between the lobby and the demos. The Core scene (rig, AR, hands, gaze) stays loaded the
    // whole time, so tracking, placed anchors and the viewer's calibration carry across; the lobby
    // and each demo are scenes loaded on top of it and unloaded on leaving. Entering a demo switches
    // Core to what the demo needs (DemoRequirements) and leaving puts back what was on before, so the
    // lobby is as the user left it. Going straight from one demo to another goes straight from one's
    // needs to the next's, from what was on before the first: putting the lobby's 3DoF back in between
    // turned AR off and on again, which restarted tracking. The "demo" launch option (an index into the catalog) starts in a
    // demo instead of the lobby. Demos are picked in the app library (AppLibrary), from the lobby or
    // from another demo. Nothing is placed on surfaces in the lobby, and entering a demo starts it with
    // no objects placed. Lives in the Core scene.
    public class DemoManager : MonoBehaviour
    {
        [SerializeField] DemoCatalog m_Catalog;
        [Tooltip("Default lesson on a normal launch. An empty value opens the lobby.")]
        [SerializeField] string m_StartLessonId;
        [SerializeField] CoreServices m_Core;
        [Tooltip("The view fades through black between scenes, rather than cutting.")]
        [SerializeField] ScreenFade m_Fade;

        string m_LoadedScene;
        DemoCatalog.Entry m_Current;
        CoreState m_BeforeDemo;
        GameObject m_DefaultPrefab;
        bool m_Busy;
        Coroutine m_Fading;

        // Fading out of a scene, quickly, then into the next more slowly, once it has started.
        const float k_FadeOutSeconds = 0.3f;
        const float k_FadeInSeconds = 0.5f;

        public DemoCatalog Catalog => m_Catalog;
        // The demo running now, or null in the lobby.
        public DemoCatalog.Entry Current => m_Current;
        public bool IsBusy => m_Busy;
        internal bool AuraReady => !m_Busy && m_LoadedScene != null;
        public Demo CurrentAuraDemo()
        {
            if (!AuraReady || m_Current == null) return null;
            foreach (var demo in Demos(SceneManager.GetSceneByPath(m_LoadedScene)))
                if (demo && demo.isActiveAndEnabled && demo.AuraControlsAvailable) return demo;
            return null;
        }

        // A demo (or the lobby, null) finished loading.
        public event System.Action<DemoCatalog.Entry> Loaded;
        // Fired if an async scene load fails so shell consumers can cancel pending destinations immediately.
        public event System.Action<DemoCatalog.Entry, string> SwitchFailed;
        // Cancel input before the first fade or unload yield.
        public event System.Action Switching;

        // Each demo's own log lines ([Video] and so on: its scene's name) go to the session log too,
        // so a new demo's do without listing its tag anywhere.
        void Awake()
        {
            if (m_Catalog == null)
                return;
            foreach (var entry in m_Catalog.Demos)
                SessionLog.KeepTag(entry.LogTag);
        }

        // A frame after Core's own Start, so the launch options for 6DoF and passthrough have applied
        // before a demo overrides them.
        IEnumerator Start()
        {
            yield return null;
            if (m_Catalog == null)
            {
                Debug.LogError("[Demos] No demo catalog, so no lobby or demos");
                yield break;
            }
            m_DefaultPrefab = m_Core.Placer.ObjectPrefab;
            m_Core.Placer.ObjectPrefab = null;
            var index = LaunchOptions.GetInt("demo", m_Catalog.IndexOf(m_StartLessonId));
            if (m_Catalog.TryGet(index, out var entry))
            {
                Debug.Log($"[Demos] Starting in demo {index} ({entry.Id})");
                yield return Switch(entry);
            }
            else
            {
                if (index >= 0)
                    Debug.LogWarning($"[Demos] No demo {index}: the catalog has {m_Catalog.Demos.Count}");
                // V25.3: Start in real 6DoF + H09 hands ON by default (3DoF removed from product).
                // Background passthrough display respects the user's saved mr01-camera toggle via MrHome / MrCamera.
                bool wantPt = LaunchOptions.GetInt("passthrough", 0) != 0;
                var state = new CoreState(true, wantPt, true);
                Debug.Log($"[Demos] Starting the lobby in {state}");
                m_Core.Apply(state);
                yield return Switch(null);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            StartCoroutine(AuraPoll());
#endif
        }

        public void Enter(int index)
        {
            if (m_Catalog.TryGet(index, out var entry))
                Enter(entry);
        }

        public void Enter(DemoCatalog.Entry entry)
        {
            if (m_Busy || entry == m_Current)
                return;
            StartCoroutine(Switch(entry));
        }

        // The app library's Lobby, and a demo's own way out.
        public void ExitToLobby() => TryExitToLobby();

        public bool TryExitToLobby()
        {
            if (m_Busy || m_Current == null)
                return false;
            StartCoroutine(Switch(null));
            return true;
        }

        // Unloads what's loaded and loads the demo, or the lobby for null.
        IEnumerator Switch(DemoCatalog.Entry next)
        {
            m_Busy = true;
            bool completed = false;
            try
            {
            Switching?.Invoke();
            AuraMedia.ClearPdf();
            var started = Time.realtimeSinceStartup;
            // The first scene comes up out of black; any later one fades the last out first.
            if (m_Fade != null)
            {
                StopFade();
                if (m_LoadedScene == null)
                    m_Fade.Alpha = 1f;
                else
                    yield return m_Fade.FadeTo(1f, k_FadeOutSeconds);
            }
            var fromDemo = m_Current != null;
            yield return Unload(restore: next == null);

            if (next != null)
            {
                // From the lobby, what to put back on leaving; from another demo, that's kept.
                if (!fromDemo)
                    m_BeforeDemo = m_Core.State;
                var state = CoreState.Resolve(m_BeforeDemo, next.Requirements);
                if (next.Id == "biology" || next.Id == "physics" || next.Id == "chemistry" ||
                    next.Id == "history" || next.Id == "entertainment")
                {
                    // The background is only a visibility flag. Preserve the active
                    // camera lease and the hand preference across STEM rooms.
                    state = m_Core.State;
                }
                Debug.Log($"[Demos] Entering {next.Id}: {state} (was {m_BeforeDemo})");
                // Anything a demo kept on leaving doesn't carry into the next one.
                m_Core.Placer.RemoveAll();
                // Cubes, unless the demo chooses something else in OnDemoEnter.
                m_Core.Placer.ObjectPrefab = m_DefaultPrefab;
                m_Core.Apply(state);
                // Unless the lobby's scan already covered the room.
                if (next.Id != "biology" && next.Requirements.ScanSurfaces && state.SixDof && !m_Core.Boundary.HasScannedRoom)
                    m_Core.Boundary.ScanRoom();
            }

            var path = next != null ? next.ScenePath : m_Catalog.LobbyScenePath;
            var loading = SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive);
            if (loading == null)
            {
                Debug.LogError($"[Demos] Couldn't load {path}: is it in the build?");
                m_Busy = false;
                if (m_Fade != null)
                    m_Fade.Alpha = 0f;
                SwitchFailed?.Invoke(next, path);
                yield break;
            }
            yield return loading;

            var scene = SceneManager.GetSceneByPath(path);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                Debug.LogError($"[Demos] Scene {path} invalid after LoadSceneAsync.");
                m_Busy = false;
                if (m_Fade != null)
                    m_Fade.Alpha = 0f;
                SwitchFailed?.Invoke(next, path);
                yield break;
            }
            // What the demo creates goes into its own scene, so unloading it cleans up.
            SceneManager.SetActiveScene(scene);
            m_LoadedScene = path;
            m_Current = next;
            foreach (var demo in Demos(scene))
                demo.OnDemoEnter(m_Core);
            Debug.Log($"[Demos] {(next != null ? next.Title : "Lobby")} loaded in {Time.realtimeSinceStartup - started:F1} s");
            if (m_Fade != null)
                m_Fading = StartCoroutine(FadeIn());
            m_Busy = false;
            completed = true;
            Loaded?.Invoke(next);
            }
            finally
            {
                // Even if a room initializer fails, never leave a black overlay covering valid camera frames.
                if (!completed)
                {
                    StopFade();
                    if (m_Fade != null) m_Fade.Alpha = 0f;
                    m_Busy = false;
                    Debug.LogWarning("[Demos] Switch aborted; fade cleared for recovery.");
                }
            }
        }

        // A couple of frames late, so the scene and any mode change it made have drawn.
        IEnumerator FadeIn()
        {
            yield return null;
            yield return null;
            yield return m_Fade.FadeTo(0f, k_FadeInSeconds);
            m_Fading = null;
        }

        void StopFade()
        {
            if (m_Fading != null)
                StopCoroutine(m_Fading);
            m_Fading = null;
        }

        // restore: put back what was on before the demo being left; not when another demo follows.
        IEnumerator Unload(bool restore)
        {
            // The settings panel was opened for the scene being left.
            if (m_Core.Settings != null)
                m_Core.Settings.Close();
            if (m_LoadedScene == null)
                yield break;

            var scene = SceneManager.GetSceneByPath(m_LoadedScene);
            foreach (var demo in Demos(scene))
                demo.OnDemoExit(m_Core);

            var leaving = m_Current;
            m_Current = null;
            m_LoadedScene = null;
            if (leaving != null)
            {
                if (!leaving.Requirements.KeepPlacedObjects)
                    m_Core.Placer.RemoveAll();
                m_Core.Placer.ObjectPrefab = null;
                PinchRouter.Clear();
                if (restore)
                {
                    // Do not start a camera during permission, RGB handover or pause.
                    var restored = m_Core.State;
                    if (leaving.Requirements.Passthrough == Need.Off && m_Core.CameraMode &&
                        m_Core.CameraMode.WantsCamera && m_BeforeDemo.Passthrough)
                        restored.Passthrough=true;
                    if (leaving.Requirements.Hands == Need.Off)
                        restored.Hands = m_BeforeDemo.Hands;
                    Debug.Log($"[Demos] Leaving {leaving.Id}: back to {restored}");
                    m_Core.Apply(restored);
                }
                else
                {
                    Debug.Log($"[Demos] Leaving {leaving.Id} for another app");
                }
            }

            SceneManager.SetActiveScene(gameObject.scene);
            yield return SceneManager.UnloadSceneAsync(scene);
            // Demo assets, such as a video's textures, are only unloaded once nothing refers to them.
            yield return Resources.UnloadUnusedAssets();
        }

        static Demo[] Demos(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
                return System.Array.Empty<Demo>();
            var found = new System.Collections.Generic.List<Demo>();
            foreach (var root in scene.GetRootGameObjects())
                found.AddRange(root.GetComponentsInChildren<Demo>());
            return found.ToArray();
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [System.Serializable]
        class AuraPacket
        {
            public int topic=-1;
            public string focus="", scene="", ack="", command="", id="";
        }
        Demo AuraDemo()
        {
            if (m_LoadedScene==null) return null;
            foreach(var d in Demos(SceneManager.GetSceneByPath(m_LoadedScene)))
                if(d is BiologyLesson || d is PhysicsLesson || (m_Current?.Id=="chemistry")) return d;
            return null;
        }
        IEnumerator AuraPoll()
        {
            var ack="";
            var recent=new System.Collections.Generic.Queue<string>(64);
            using var client=new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { UseProxy=false, AllowAutoRedirect=false })
                { Timeout=System.TimeSpan.FromSeconds(2), MaxResponseContentBufferSize=2048 };
            while (true)
            {
                yield return new WaitForSecondsRealtime(.4f);
                if(m_Busy) continue;
                var d=AuraDemo();
                var packet=new AuraPacket{scene=m_Current?.Id??"lobby",topic=d?d.AuraTopic:-1,focus=d?d.AuraFocus:"",ack=ack};
                var sending=ExchangeAura(client,JsonUtility.ToJson(packet));
                while(!sending.IsCompleted) yield return null;
                if(sending.IsFaulted || sending.IsCanceled || string.IsNullOrEmpty(sending.Result))
                { yield return new WaitForSecondsRealtime(2); continue; }
                AuraPacket msg;
                try {msg=JsonUtility.FromJson<AuraPacket>(sending.Result);} catch {continue;}
                ack="";
                if(msg==null || string.IsNullOrEmpty(msg.command) || string.IsNullOrEmpty(msg.id) || recent.Contains(msg.id)) continue;
                if(recent.Count>=64) recent.Dequeue();
                recent.Enqueue(msg.id);
                bool ok=false;
                // The poll may finish after the active demo or its focus has changed.
                if(!m_Busy && packet.scene==(m_Current?.Id??"lobby") && ReferenceEquals(d,AuraDemo()) &&
                    packet.topic==(d?d.AuraTopic:-1) && packet.focus==(d?d.AuraFocus:""))
                {
                    if(msg.command=="lobby") { if(m_Current!=null) yield return Switch(null); ok=m_Current==null; }
                    else if(msg.command=="open" && msg.topic>=0 && msg.topic<16)
                    {
                        var key=msg.topic<4?"physics":msg.topic<10?"biology":"chemistry";
                        if(m_Current?.Id!=key && m_Catalog.TryGet(m_Catalog.IndexOf(key),out var entry)) yield return Switch(entry);
                        d=AuraDemo();
                        ok=m_Current?.Id==key && d && RunAuraMutation(() => d.AuraExecute("open",msg.topic));
                    }
                    else if(d && msg.topic==d.AuraTopic) ok=RunAuraMutation(() => d.AuraExecute(msg.command,msg.topic));
                }
                ack=msg.id+(ok?":ok":":fail");
            }
        }
        bool RunAuraMutation(System.Func<bool> action) => m_Core.HandsI10
            ? m_Core.HandsI10.TryRunAuraMutation(action)
            : action();

        static async System.Threading.Tasks.Task<string> ExchangeAura(System.Net.Http.HttpClient client,string body)
        {
            try {
                using var request=new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post,"http://127.0.0.1:8791/unity");
                request.Headers.Add("X-Aura","local-v1");
                request.Content=new System.Net.Http.StringContent(body,System.Text.Encoding.UTF8,"application/json");
                using var res=await client.SendAsync(request);
                return res.IsSuccessStatusCode?await res.Content.ReadAsStringAsync():null;
            } catch(System.Exception){return null;}
        }

#endif
    }
}
