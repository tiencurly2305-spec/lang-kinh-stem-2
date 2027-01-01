#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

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
        internal bool FeedbackPlaying => feedbackActive;

        readonly List<AuraConsole> consoles = new();
        AuraSpeechPort speech, feedback;
        DemoCatalog.Entry capturedRoom;
        Demo capturedLesson;
        int capturedRevision, capturedPairing, trackingVersion, anchorVersion, ownerVersion;
        int shortFailures;
        long armTime;
        string capturedFocus, capturedHands;
        Transform capturedModel;
        Transform capturedParent;
        ARAnchor capturedAnchor;
        CoreServices capturedCore;
        bool capturedWorld;
        bool capturedTracking, changedDuringStandby;
        RectTransform wakeWindow;
        DemoCatalog.Entry windowRoom;
        long nextPoll, nextListen, nextThermal;
        int thermal = -1;
        bool paused, languageUnavailable, feedbackActive;
        int feedbackPairing;
        DemoCatalog.Entry feedbackRoom;
        Demo feedbackLesson;
        int feedbackRevision;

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

        internal void Unregister(AuraConsole console) => consoles.Remove(console);

        internal void ReleaseMic()
        {
            if (speech?.Listening == true) speech.Cancel();
            nextListen = Now + 650;
        }

        internal bool PrepareAudio(AuraConsole owner)
        {
            bool echoTail = feedbackActive;
            for (int i = 0; i < consoles.Count; i++)
            {
                var panel = consoles[i];
                if (panel && panel != owner) echoTail |= panel.YieldAudio();
            }
            InterruptFeedback();
            ReleaseMic();
            return echoTail;
        }

        internal void RetryRecognition()
        {
            languageUnavailable = false;
            shortFailures = 0;
            nextListen = Now + 650;
        }

        bool pronouncing;
        internal void StopPronunciation()
        {
            if (pronouncing) InterruptFeedback();
        }

        internal bool Pronounce(string word)
        {
            var core = CoreServices.Instance;
            if (paused || !Application.isFocused || !core || !core.Demos || !core.Demos.AuraReady ||
                ThermalLimited || feedbackActive || AuraSpeakerProbe.Busy || Busy(out _)) return false;
            ReleaseMic();
            feedback ??= new AuraSpeechPort();
            if (AuraAudio.OutputProblem(feedback) != null) return false;
            feedbackRoom = core.Demos.Current;
            feedbackLesson = core.Demos.CurrentAuraDemo();
            feedbackRevision = feedbackLesson ? feedbackLesson.AuraContextRevision : 0;
            feedbackPairing = AuraBridge.PairingRevision;
            return pronouncing = feedbackActive = feedback.ReadCard(word, true);
        }

        internal void HandleListenFailure(AuraListenFailure failure)
        {
            if (failure == AuraListenFailure.ViUnavailable)
            {
                languageUnavailable = true;
                nextListen = Now + 60000;
                return;
            }
            long delay = failure is AuraListenFailure.MicUnavailable or AuraListenFailure.Busy or
                AuraListenFailure.ServiceError ? 15000 : 1400;
            // A sustained silent window is normal. Re-arm quickly, but back off a
            // provider returning immediate empty results so it cannot spin.
            if (failure == AuraListenFailure.NoResult)
            {
                shortFailures = Now - armTime < 900 ? System.Math.Min(5, shortFailures + 1) : 0;
                delay = 160L << shortFailures;
            }
            else shortFailures = 0;
            if (failure == AuraListenFailure.OfflineUnavailable) delay = 15000;
            nextListen = Now + delay;
        }

        internal void Acknowledge(AuraConsole owner)
        {
            if (paused || !Application.isFocused || AuraSpeakerProbe.Busy) return;
            var core = CoreServices.Instance;
            if (!core || !core.Demos) return;
            PrepareAudio(owner);
            feedback ??= new AuraSpeechPort();
            if (AuraAudio.OutputProblem(feedback) != null) return;
            feedbackRoom = core.Demos.Current;
            feedbackLesson = core.Demos.CurrentAuraDemo();
            feedbackRevision = feedbackLesson ? feedbackLesson.AuraContextRevision : 0;
            feedbackPairing = AuraBridge.PairingRevision;
            feedbackActive = feedback.ReadCard("Đã thực hiện thao tác.");
        }

        internal void InterruptFeedback()
        {
            if (!feedbackActive) return;
            feedbackActive = pronouncing = false;
            feedback.Cancel();
            ReleaseMic();
        }

        void CheckFeedback(CoreServices core)
        {
            if (!feedbackActive) return;
            var current = core && core.Demos ? core.Demos.CurrentAuraDemo() : null;
            if (paused || !Application.isFocused || !core || !core.Demos || feedbackRoom != core.Demos.Current ||
                AuraAudio.OutputProblem(feedback) != null || feedbackPairing != AuraBridge.PairingRevision ||
                !ReferenceEquals(current, feedbackLesson) || (current && current.AuraContextRevision != feedbackRevision) ||
                !feedback.Narrating())
                InterruptFeedback();
        }

        // Observe on every Unity frame, even between recognizer polls. A lost
        // lease invalidates the command for this utterance, not tutoring.
        bool StandbyChanged(CoreServices core)
        {
            if (!core || !ReferenceEquals(core, capturedCore) || !core.Demos ||
                core.Demos.Current != capturedRoom || capturedPairing != AuraBridge.PairingRevision ||
                core.State.SixDof != capturedTracking ||
                trackingVersion != core.TrackingGeneration || anchorVersion != core.AnchorGeneration ||
                ownerVersion != (core.HandsI10 ? core.HandsI10.AuraOwnershipGeneration : 0) ||
                capturedWorld != (core.Fusion && core.Fusion.WorldAnchorsAvailable) ||
                capturedHands != (core.HandsI10 ? core.HandsI10.AuraHandSession : null) ||
                (core.HandsI10 && core.HandsI10.AuraObjectBusy) ||
                (core.HandRig && core.HandRig.ReadIsPerformed())) return true;
            var current = core.Demos.CurrentAuraDemo();
            if (!ReferenceEquals(current, capturedLesson) ||
                (current && (current.AuraContextRevision != capturedRevision ||
                    current.AuraFocus != capturedFocus || !ReferenceEquals(current.AuraModel, capturedModel))))
                return true;
            if (ReferenceEquals(capturedModel, null)) return false;
            return !capturedModel || !ReferenceEquals(capturedModel.parent, capturedParent) ||
                !ReferenceEquals(capturedModel.GetComponentInParent<ARAnchor>(), capturedAnchor) ||
                (!ReferenceEquals(capturedAnchor, null) && (!capturedAnchor || !capturedAnchor.isActiveAndEnabled ||
                    capturedAnchor.trackingState != TrackingState.Tracking));
        }

        void Update()
        {
            if (!changedDuringStandby && speech?.Listening == true && StandbyChanged(CoreServices.Instance))
                changedDuringStandby = true;
            long now = Now;
            if (now < nextPoll) return;
            nextPoll = now + 100;
            var core = CoreServices.Instance;
            CheckFeedback(core);
            if (wakeWindow && (!core || !core.Demos || !core.Demos.AuraReady || core.Demos.Current != windowRoom))
            {
                wakeWindow.gameObject.SetActive(false);
                Destroy(wakeWindow.gameObject);
                wakeWindow = null;
            }
            if (paused || !Application.isFocused) return;

            // The playback-disabled bridge can read thermal status without opening mic or TTS.
            speech ??= new AuraSpeechPort(playback: false);
            if (now >= nextThermal)
            {
                nextThermal = now + 1500;
                thermal = speech.ThermalStatus();
            }
            if (!Enabled || !Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                if (languageUnavailable) RetryRecognition();
                ReleaseMic();
                return;
            }
            if (!core || !core.Demos || !core.Demos.AuraReady ||
                (core.Settings && core.Settings.IsOpen) ||
                ThermalLimited || feedbackActive || AuraSpeakerProbe.Busy || Busy(out var panel))
            {
                ReleaseMic();
                return;
            }

            if (speech.Listening)
            {
                if (capturedRoom != core.Demos.Current || capturedPairing != AuraBridge.PairingRevision)
                {
                    ReleaseMic();
                    return;
                }
                var observed = core.Demos.CurrentAuraDemo();
                if (!ReferenceEquals(observed, capturedLesson) || (observed && observed.AuraContextRevision != capturedRevision))
                {
                    ReleaseMic();
                    return;
                }
                if (speech.PollText(default, now, out var transcript, out _) && AuraWakePolicy.TryWake(transcript, out var question))
                {
                    // Sticky until a new capture, including a target that changed A → B → A.
                    if (changedDuringStandby && AuraLocalRequest.ParseAction(question) != null) question = "";
                    OpenTurn(core, panel, question, speech.EndpointAt);
                }
                if (!speech.Listening) HandleListenFailure(speech.LastListenFailure);
                return;
            }

            if (now < nextListen) return;
            // Retry at most once a minute for a missing language. Normal opt-in,
            // foreground, thermal, permission and echo checks still run first.
            languageUnavailable = false;
            var state = speech.Status();
            if ((state & SpeechStatus.Permission) == 0 ||
                (state & (SpeechStatus.Pack | SpeechStatus.OnDevice)) == 0)
            {
                nextListen = now + 15000;
                return;
            }

            capturedCore = core;
            capturedRoom = core.Demos.Current;
            capturedPairing = AuraBridge.PairingRevision;
            capturedLesson = core.Demos.CurrentAuraDemo();
            capturedFocus = capturedLesson ? capturedLesson.AuraFocus : null;
            capturedModel = capturedLesson ? capturedLesson.AuraModel : null;
            capturedParent = capturedModel ? capturedModel.parent : null;
            capturedAnchor = capturedModel ? capturedModel.GetComponentInParent<ARAnchor>() : null;
            armTime = now;
            trackingVersion = core.TrackingGeneration;
            anchorVersion = core.AnchorGeneration;
            ownerVersion = core.HandsI10 ? core.HandsI10.AuraOwnershipGeneration : 0;
            capturedWorld = core.Fusion && core.Fusion.WorldAnchorsAvailable;
            capturedTracking = core.State.SixDof;
            capturedHands = core.HandsI10 ? core.HandsI10.AuraHandSession : null;
            capturedRevision = capturedLesson ? capturedLesson.AuraContextRevision : 0;
            changedDuringStandby = StandbyChanged(core);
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

        void OpenTurn(CoreServices core, AuraConsole panel, string question, long endpointAt)
        {
            if (!panel)
            {
                if (wakeWindow) return;
                windowRoom = core.Demos.Current;
                wakeWindow = AuraCards.ShowControls(core.transform, core.Head, () => wakeWindow = null);
                panel = wakeWindow.GetComponent<AuraConsole>();
            }
            panel?.StartWakeTurn(question, endpointAt);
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
            else if (languageUnavailable) RetryRecognition();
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
