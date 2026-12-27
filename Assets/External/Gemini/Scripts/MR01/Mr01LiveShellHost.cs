using CardboardXR.Demos;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// V25.1 runtime lifecycle bridge (QA #7 / #5): ensures Mr01WorkspaceCoordinator and
    /// Mr01RuntimeBinder are genuinely instantiated and bound to CoreServices / DemoManager
    /// at runtime (zero edits to Core.unity or API 0.2).
    /// </summary>
    public sealed class Mr01LiveShellHost : MonoBehaviour
    {
        public static Mr01LiveShellHost Instance { get; private set; }
        public Mr01WorkspaceCoordinator Coordinator { get; private set; }
        public Mr01RuntimeBinder Binder { get; private set; }

        CoreServices m_Core;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoMount()
        {
            if (Instance != null) return;
            var core = CoreServices.Instance ?? Object.FindAnyObjectByType<CoreServices>();
            if (core == null) return;

            var go = new GameObject("MR01_LiveShellHost");
            Object.DontDestroyOnLoad(go);
            var host = go.AddComponent<Mr01LiveShellHost>();
            host.BindToCore(core);
        }

        public void BindToCore(CoreServices core)
        {
            Instance = this;
            m_Core = core;
            Coordinator = GetComponent<Mr01WorkspaceCoordinator>() ?? gameObject.AddComponent<Mr01WorkspaceCoordinator>();
            Binder = GetComponent<Mr01RuntimeBinder>() ?? gameObject.AddComponent<Mr01RuntimeBinder>();

            if (core != null && core.Rig != null && core.Rig.Viewer != null)
                Coordinator.ApplyViewerCalibration(core.Rig.Viewer);

            if (core != null && core.Demos != null)
            {
                core.Demos.Loaded -= OnDemoLoaded;
                core.Demos.Loaded += OnDemoLoaded;
                OnDemoLoaded(core.Demos.Current);
            }
            Debug.Log("[MR-01 Shell] Mr01LiveShellHost bound Mr01WorkspaceCoordinator + Mr01RuntimeBinder to CoreServices.");
        }

        void OnDemoLoaded(DemoCatalog.Entry entry)
        {
            if (Coordinator == null) return;
            if (entry == null)
            {
                Coordinator.NavigateTo(Mr01ScreenId.H03, Mr01RoomType.Lobby);
                return;
            }
            switch (entry.Id)
            {
                case "chemistry":
                    Coordinator.NavigateTo(Mr01ScreenId.C02, Mr01RoomType.Chemistry); break;
                case "biology":
                    Coordinator.NavigateTo(Mr01ScreenId.S03, Mr01RoomType.Biology); break;
                case "physics":
                    Coordinator.NavigateTo(Mr01ScreenId.L01, Mr01RoomType.Physics); break;
                default:
                    Coordinator.NavigateTo(Mr01ScreenId.H04, Mr01RoomType.Lobby); break;
            }
        }

        void OnDestroy()
        {
            if (m_Core != null && m_Core.Demos != null)
                m_Core.Demos.Loaded -= OnDemoLoaded;
            if (Instance == this) Instance = null;
        }
    }
}
