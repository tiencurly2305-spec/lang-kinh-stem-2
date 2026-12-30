using UnityEngine;
namespace CardboardXR.Demos
{
    public sealed class LobbyFlow : MonoBehaviour
    {
        [SerializeField] CoreServices m_Core;
        [SerializeField] AppLibrary m_Library;
        MrHome home;

        void Awake()
        {
            home = GetComponent<MrHome>() ?? gameObject.AddComponent<MrHome>();
            if (!m_Core || !m_Core.Demos || !m_Library) { enabled=false;return; }
            home.BindServices(m_Core, m_Library);
            m_Core.Demos.Loaded += OnLoaded;
        }
        void OnDestroy()
        {
            if (m_Core && m_Core.Demos) m_Core.Demos.Loaded -= OnLoaded;
        }
        void OnLoaded(DemoCatalog.Entry entry)
        {
            if (entry == null) home.Open(m_Core, m_Library);
            else home.CloseForLesson(entry);
        }
    }
}
