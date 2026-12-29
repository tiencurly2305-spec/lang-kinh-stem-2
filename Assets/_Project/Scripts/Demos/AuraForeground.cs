#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Android;

namespace CardboardXR.Demos
{
    internal sealed class AuraForeground : MonoBehaviour
    {
        internal const string OptInKey = AuraWakePolicy.OptInKey;
        internal const string DisabledKey = "stem-aura-mic-disabled";
        internal static AuraForeground Instance { get; private set; }
        internal static bool Enabled => PlayerPrefs.GetInt(OptInKey, 0) != 0 &&
            PlayerPrefs.GetInt(DisabledKey, 0) == 0;
        internal bool ThermalLimited => !AuraWakePolicy.AllowStandby(thermal);
        internal bool FeedbackPlaying => feedback?.Narrating() == true;

        readonly List<AuraConsole> consoles = new();
        AuraSpeechPort speech, feedback;
        DemoCatalog.Entry capturedRoom;
        Demo capturedLesson;
        int capturedRevision;
        RectTransform wakeWindow;
        DemoCatalog.Entry windowRoom;
        long nextPoll, nextListen, nextThermal;
        int thermal = -1;
        bool paused;

        static long Now => (long)(Time.realtimeSinceStartupAsDouble * 1000);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            if (Instance) return;
            var host = new GameObject("AURA foreground input");
            DontDestroyOnLoad(host);
            Instance = host.AddComponent<AuraForeground>();
        }

        internal void Register(AuraConsole console)
        {
            if (!consoles.Contains(console)) consoles.Add(console);
        }

        internal void ReleaseMic()
        {
            if (speech?.Listening == true) speech.Cancel();
            nextListen = Now + 650;
        }

        internal void Acknowledge()
        {
            if (AudioListener.pause || paused || !Application.isFocused) return;
            ReleaseMic();
            feedback ??= new AuraSpeechPort();
            feedback.ReadCard("Đã thực hiện thao tác.");
        }

        internal void InterruptFeedback() => feedback?.Cancel();

        void Update()
        {
            long now = Now;
            if (now < nextPoll) return;
            nextPoll = now + 100;
            var core = CoreServices.Instance;
            if (wakeWindow && (!core || !core.Demos || !core.Demos.AuraReady || core.Demos.Current != windowRoom))
            {
                wakeWindow.gameObject.SetActive(false);
                Destroy(wakeWindow.gameObject);
                wakeWindow = null;
            }
            if (!Enabled || paused || !Application.isFocused ||
                !Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                speech?.Dispose();
                speech = null;
                InterruptFeedback();
                return;
            }

            speech ??= new AuraSpeechPort(playback: false);
            if (now >= nextThermal)
            {
                nextThermal = now + 1500;
                thermal = speech.ThermalStatus();
            }
            if (!core || !core.Demos || !core.Demos.AuraReady ||
                (core.Settings && core.Settings.IsOpen) ||
                (core.HandsI10 && core.HandsI10.AuraObjectBusy) ||
                ThermalLimited || feedback?.Narrating() == true || Busy(out var panel))
            {
                ReleaseMic();
                return;
            }

            if (speech.Listening)
            {
                if (capturedRoom != core.Demos.Current)
                {
                    ReleaseMic();
                    return;
                }
                if (speech.PollText(default, now, out var transcript, out _) && AuraWakePolicy.Matches(transcript))
                {
                    var current = core.Demos.CurrentAuraDemo();
                    if (ReferenceEquals(current, capturedLesson) && (!current || current.AuraContextRevision == capturedRevision))
                        OpenTurn(core, panel);
                }
                if (!speech.Listening) nextListen = now + 1400;
                return;
            }

            if (now < nextListen) return;
            if (!speech.MicrophoneAvailable())
            {
                nextListen = now + 15000;
                return;
            }

            capturedRoom = core.Demos.Current;
            capturedLesson = core.Demos.CurrentAuraDemo();
            capturedRevision = capturedLesson ? capturedLesson.AuraContextRevision : 0;
            if (!speech.Listen(default, now, standby: true)) nextListen = now + 3000;
        }

        bool Busy(out AuraConsole active)
        {
            active = null;
            bool busy = false;
            for (int index = consoles.Count - 1; index >= 0; index--)
            {
                var panel = consoles[index];
                if (!panel) { consoles.RemoveAt(index); continue; }
                if (!panel.isActiveAndEnabled) continue;
                if (!active) active = panel;
                busy |= panel.BlocksWake;
            }
            return busy;
        }

        void OpenTurn(CoreServices core, AuraConsole panel)
        {
            if (!panel)
            {
                if (wakeWindow) return;
                windowRoom = core.Demos.Current;
                wakeWindow = AuraCards.ShowControls(core.transform, core.Head, () => wakeWindow = null);
                panel = wakeWindow.GetComponent<AuraConsole>();
            }
            panel?.StartWakeTurn();
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused) return;
            ReleaseMic();
            InterruptFeedback();
        }

        void OnApplicationPause(bool value)
        {
            paused = value;
            if (paused) OnApplicationFocus(false);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            speech?.Dispose();
            feedback?.Dispose();
        }
    }
}
#endif
