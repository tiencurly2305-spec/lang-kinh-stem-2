using System;
using System.Threading;
using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace CardboardXR.Demos
{
    // Runs on the same Unity thread as the panel, the lesson and the command owner.
    internal sealed class AuraConsole : MonoBehaviour
    {
        static readonly Lazy<AuraLibrary> Library = new(LoadLibrary);
        readonly AuraLocalRequest request = new();
        CoreServices core;
        DemoCatalog.Entry room;
        Demo lesson;
        Transform model, modelParent;
        ARAnchor modelAnchor;
        string focus;
        int topic;
        string handSession;
        int lessonRevision, pairingRevision, visibleHands, trackingVersion, anchorVersion, ownerVersion;
        long responseEndpoint = -1;
        bool waitingForCapture, listenEnglish;
        long checkCaptureAt;
        bool targetChanged, trackingChanged, hadWorldAnchors;
        bool awaitsRoom, scopedNarration, playbackPending, playbackClip;
        string fallbackNarration;
        bool sixDof;
        TMP_Text status;
        M3Button confirm;
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
        M3Button microphone;
#endif
        Action closeCard;
        CancellationTokenSource online;
        AuraSpeechPort speech, answerPort;
        long answerBy, pollAnswer;
        bool answerFromVoice;
        TouchScreenKeyboard keyboard;
        string subject, studyRoom, fixedStudyRoom, initialExternalScope;
        bool allowOnline, practiceOnly, publishState;
        AuraCards.Card? lessonCard;
        Action<AuraPanelState> showState;
        Func<string, string, bool> openMedia;
        Func<string, bool> openRoom;
        Func<string> externalScope, resolveStudyRoom;
        Action<bool> showConfirmation;
        Func<string, bool> playSavedNarration;
        Func<bool> savedNarrationPlaying;
        Action stopSavedNarration;
        AuraPanelState visual;
        long nextSpeechCheck, clipStartBy;
        readonly AuraTutor tutor = new();
        string lastAnswer;
        long lastAnswerAt;
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
        long dialogueUntil, listenAfter;
        bool voiceConfirmation, voiceProposal, manualWait;
        internal bool BlocksWake => speech?.Listening == true || keyboard != null || online != null ||
            request.Pending || answerBy != 0 || playbackPending || manualWait || dialogueUntil > Now;
        internal bool YieldAudio()
        {
            bool echoTail = playbackPending;
            if (answerBy != 0 || echoTail || manualWait || speech?.Listening == true || dialogueUntil > Now) Cancel("other-audio-owner");
            return echoTail;
        }
#endif

        static long Now => (long)(Time.realtimeSinceStartupAsDouble * 1000);

        internal static void Attach(RectTransform panel, TMP_Text output, float y,
            Action closeCard = null, string subject = null, bool allowOnline = false,
            float center = 0, float buttonWidth = 122, bool practiceOnly = false,
            Action<AuraPanelState> showState = null, Func<string, string, bool> openMedia = null,
            Func<string, bool> openRoom = null, Func<string> externalScope = null, string studyRoom = null,
            Action<AuraConsole> configure = null, Func<string> resolveStudyRoom = null, AuraCards.Card? lessonCard = null)
        {
            var console = panel.gameObject.AddComponent<AuraConsole>();
            console.core = CoreServices.Instance;
            console.closeCard = closeCard;
            console.subject = subject;
            console.allowOnline = allowOnline;
            console.lessonCard = lessonCard;
            console.practiceOnly = practiceOnly;
            console.showState = showState;
            console.openMedia = openMedia;
            console.openRoom = openRoom;
            console.externalScope = externalScope;
            console.fixedStudyRoom = studyRoom;
            console.resolveStudyRoom = resolveStudyRoom;
            console.SetState(AuraPanelState.Idle);
            console.status = output;
            AuraAudio.BindClips(panel, console);
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            AuraForeground.Instance?.Register(console);
#endif
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            // Prepare the local voice bridge without starting the microphone.
            console.speech = new AuraSpeechPort();
#endif
            if (configure != null)
            {
                configure(console);
                return;
            }
            M3Button Button(string label, float x, UnityEngine.Events.UnityAction action, float fraction = 1f) =>
                M3.Button(label, panel, label, M3Button.Variant.Tonal, new Vector2(center + x * buttonWidth / 122, y),
                    action, width: buttonWidth * fraction, height: 38);
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            Button("Nói với AURA", -196, console.Listen, .77f);
            Button("Nhập câu", -98, console.OpenKeyboard, .77f);
            console.confirm = Button("Xác nhận", 0, console.Confirm, .77f);
            Button("Hủy lệnh", 98, console.CancelFromPanel, .77f);
            console.microphone = Button("Mic", 196, console.ToggleMicrophone, .77f);
            console.RefreshMicrophone();
#else
            Button("Nói với AURA", -190, console.Listen);
            Button("Nhập câu", -63, console.OpenKeyboard);
            console.confirm = Button("Xác nhận", 63, console.Confirm);
            Button("Hủy lệnh", 190, console.CancelFromPanel);
#endif
            console.confirm.Interactable = false;
        }

        internal void BindConfirmation(M3Button button, Action<bool> show)
        {
            confirm = button;
            showConfirmation = show;
            RefreshConfirmation();
        }

        void RefreshConfirmation()
        {
            if (confirm && confirm.Interactable != request.Pending) confirm.Interactable = request.Pending;
            showConfirmation?.Invoke(request.Pending);
        }

        internal bool HasDeviceMicrophone
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
                return true;
#else
                return false;
#endif
            }
        }

        internal void BindMicrophone(M3Button button)
        {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            microphone = button;
            RefreshMicrophone();
#endif
        }

        internal void BindSavedNarration(Func<string, bool> play, Func<bool> playing, Action stop)
        {
            playSavedNarration = play;
            savedNarrationPlaying = playing;
            stopSavedNarration = stop;
        }

#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
        const string MicDisabledKey = "stem-aura-mic-disabled";
        static bool MicEnabled => PlayerPrefs.GetInt(MicDisabledKey, 0) == 0;
        static bool MicPermitted =>
            UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);

        void RefreshMicrophone()
        {
            if (microphone)
                microphone.Text = MicEnabled && MicPermitted ? "Tắt mic" : "Bật mic";
        }

        internal void ToggleMicrophone()
        {
            if (MicEnabled && MicPermitted)
            {
                PlayerPrefs.SetInt(MicDisabledKey, 1);
                PlayerPrefs.Save();
                Cancel("mic-disabled");
#if !STUB_JNI
                AuraForeground.Instance?.ReleaseMic();
#endif
                status.text = "Mic đã tắt. Có thể nhập câu hoặc đọc thẻ.";
                RefreshMicrophone();
                return;
            }
            PlayerPrefs.SetInt(MicDisabledKey, 0);
            PlayerPrefs.Save();
            RefreshMicrophone();
            if (!MicPermitted)
            {
                Trace("mic-permission-request");
                status.text = "Cấp quyền để dùng mic. Nhấn Nói để bắt đầu.";
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
            }
            else status.text = speech != null && (speech.Status() & (SpeechStatus.OnDevice | SpeechStatus.Pack)) != 0
                ? "Mic sẵn sàng. Nhấn Nói với AURA để bắt đầu."
                : "Chưa có nhận dạng giọng nói trên máy. Hãy nhập câu.";
        }
#else
        internal void ToggleMicrophone() { }
#endif

        void SetState(AuraPanelState value)
        {
            if (publishState && visual == value) return;
            publishState = true;
            visual = value;
            showState?.Invoke(value);
        }

        static AuraLibrary LoadLibrary()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            var draft = Resources.Load<TextAsset>("AURA/questions.vi.draft");
            if (draft)
            {
                try { return AuraLibrary.WithSupplement(draft.text); }
                catch (FormatException e) { Debug.LogWarning("[AURA] " + e.Message); }
                finally { Resources.UnloadAsset(draft); }
            }
#endif
            return new AuraLibrary();
        }

        internal static void StopPronunciation()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            AuraForeground.Instance?.StopPronunciation();
#endif
        }

        internal static bool TryPronounceEnglish(string word)
        {
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (string.IsNullOrWhiteSpace(word) || word.Length > 80) return false;
            foreach (char c in word)
                if (!char.IsLetter(c) && c != ' ' && c != '-' && c != (char)39) return false;
            return AuraForeground.Instance && AuraForeground.Instance.Pronounce(word);
#else
            return false;
#endif
        }

        internal void ToggleHandsFree()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            bool next = PlayerPrefs.GetInt(AuraForeground.OptInKey, 0) == 0;
            PlayerPrefs.SetInt(AuraForeground.OptInKey, next ? 1 : 0);
            if (next) PlayerPrefs.SetInt(MicDisabledKey, 0);
            PlayerPrefs.Save();
            Cancel("hands-free-changed");
            AuraForeground.Instance?.RetryRecognition();
            AuraForeground.Instance?.ReleaseMic();
            if (next && !MicPermitted)
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
            status.text = next
                ? "Nghe rảnh tay khi kính đang mở. Nói “Trợ lý ơi” hoặc “AURA ơi”, rồi hỏi bài hoặc nói “luyện tiếng Anh”."
                : "Đã tắt nghe rảnh tay. Dùng nút Nói hoặc nhập câu.";
            RefreshMicrophone();
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
        internal void StartWakeTurn(string question, long endpointAt = -1)
        {
            Cancel();
            if (!Capture()) return;
            dialogueUntil = Now + 20000;
            listenAfter = Now + 600;
            status.text = "AURA đã thức. Chờ báo đang nghe rồi nói.";
            if (question.Length != 0)
            {
                responseEndpoint = endpointAt;
                Route(question, fromVoice: true);
            }
        }

        void TickDialogue()
        {
            if (dialogueUntil == 0) return;
            if (!AuraForeground.Enabled || !MicPermitted || !VoiceScopeMatches() ||
                AuraForeground.Instance?.ThermalLimited == true || (!playbackPending && Now >= dialogueUntil))
            {
                dialogueUntil = 0;
                if (speech?.Listening == true) speech.Cancel();
                return;
            }

            if (AuraForeground.Instance?.FeedbackPlaying == true)
            {
                listenAfter = Now + 650;
                return;
            }
            if (Now < listenAfter || speech?.Listening == true || online != null ||
                keyboard != null || playbackPending) return;

            voiceConfirmation = request.Pending;
            if (!voiceConfirmation && !Capture()) return;
            speech ??= new AuraSpeechPort();
            bool english = !voiceConfirmation && tutor.EnglishInput(Now);
            if (!speech.Listen(default, Now, false, english))
            {
                dialogueUntil = 0;
                status.text = "Không mở được nhận dạng trên máy. Có thể nhập câu hoặc dùng thẻ.";
                return;
            }
            ShowCapture(english, voiceConfirmation);
        }
#endif

        bool Capture()
        {
            if (!CanInteract()) return false;
            var nextRoom = core.Demos.Current;
            var nextLesson = core.Demos.CurrentAuraDemo();
            if (room != nextRoom || !ReferenceEquals(lesson, nextLesson) ||
                pairingRevision != AuraBridge.PairingRevision || externalScope?.Invoke() != initialExternalScope ||
                (fixedStudyRoom ?? resolveStudyRoom?.Invoke()) != studyRoom ||
                (nextLesson && (nextLesson.AuraContextRevision != lessonRevision ||
                 nextLesson.AuraFocus != focus || !ReferenceEquals(nextLesson.AuraModel, model))))
            {
                lastAnswer = null;
                tutor.Clear();
            }
            room = nextRoom;
            lesson = nextLesson;
            studyRoom = fixedStudyRoom ?? resolveStudyRoom?.Invoke();
            topic = studyRoom != null ? -1 : lesson ? lesson.AuraTopic : AuraLibrary.TopicId(subject);
            lessonRevision = lesson ? lesson.AuraContextRevision : 0;
            pairingRevision = AuraBridge.PairingRevision;
            initialExternalScope = externalScope?.Invoke();
            if (subject != null && AuraLibrary.TopicId(subject) != topic) return false;
            model = lesson ? lesson.AuraModel : null;
            modelParent = model ? model.parent : null;
            modelAnchor = model ? model.GetComponentInParent<ARAnchor>() : null;
            focus = lesson ? lesson.AuraFocus : null;
            sixDof = core.State.SixDof;
            handSession = core.HandsI10 ? core.HandsI10.AuraHandSession : null;
            visibleHands = core.HandsI10 ? core.HandsI10.AuraHandsSeen : 0;
            trackingVersion = core.TrackingGeneration;
            anchorVersion = core.AnchorGeneration;
            ownerVersion = core.HandsI10 ? core.HandsI10.AuraOwnershipGeneration : 0;
            hadWorldAnchors = sixDof && core.Fusion && core.Fusion.WorldAnchorsAvailable;
            targetChanged = false;
            trackingChanged = false;
            return true;
        }

        bool CanInteract(bool typing = false)
        {
            if (!core) core = CoreServices.Instance;
            return core && core.Demos && core.Demos.AuraReady &&
                (Application.isFocused || typing) && !(core.Settings && core.Settings.IsOpen) && isActiveAndEnabled;
        }

        bool StillInLesson() => StillInLesson(false);

        bool StillInLesson(bool typing)
        {
            if (!CanInteract(typing) || core.Demos.Current != room ||
                externalScope?.Invoke() != initialExternalScope ||
                (fixedStudyRoom ?? resolveStudyRoom?.Invoke()) != studyRoom) return false;
            var current = core.Demos.CurrentAuraDemo();
            return ReferenceEquals(lesson, current) && (!current ||
                (current.AuraContextRevision == lessonRevision && (studyRoom != null || current.AuraTopic == topic)));
        }

        bool SameTarget() => (!lesson || (lesson.AuraFocus == focus && ReferenceEquals(lesson.AuraModel, model))) &&
            (ReferenceEquals(model, null) || (model && ReferenceEquals(model.parent, modelParent)));

        bool TrackingMatches() =>
            core.State.SixDof == sixDof &&
            trackingVersion == core.TrackingGeneration && anchorVersion == core.AnchorGeneration &&
            ownerVersion == (core.HandsI10 ? core.HandsI10.AuraOwnershipGeneration : 0) &&
            hadWorldAnchors == (sixDof && core.Fusion && core.Fusion.WorldAnchorsAvailable) &&
            (ReferenceEquals(model, null) || (model &&
                ReferenceEquals(model.GetComponentInParent<ARAnchor>(), modelAnchor))) &&
            (core.HandsI10 ? core.HandsI10.AuraHandSession == handSession &&
                (visibleHands == 0 || core.HandsI10.AuraHandsSeen >= visibleHands) : handSession == null && visibleHands == 0);

        bool VoiceScopeMatches() => StillInLesson() && pairingRevision == AuraBridge.PairingRevision;

        bool CommandContextValid() => VoiceScopeMatches() && !trackingChanged && TrackingMatches() &&
            !targetChanged && SameTarget();

        bool AnchorReady() => sixDof && core.Fusion && core.Fusion.WorldAnchorsAvailable &&
            model && modelAnchor && modelAnchor.isActiveAndEnabled && modelAnchor.trackingState == TrackingState.Tracking &&
            ReferenceEquals(model.GetComponentInParent<ARAnchor>(), modelAnchor);

        bool ObjectFree() => CommandContextValid() && !targetChanged && SameTarget() && model &&
            model.gameObject.activeInHierarchy &&
            (!core.HandsI10 || !core.HandsI10.AuraObjectBusy) &&
            !(core.HandRig && core.HandRig.ReadIsPerformed());

        bool HandsIdle() => CommandContextValid() && !(core.HandsI10 && core.HandsI10.AuraObjectBusy) &&
            !(core.HandRig && core.HandRig.ReadIsPerformed());

        // Fixed route/reason labels for QA. Never emit transcript, tokens, or object identifiers.
        static void Trace(string stage)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            Debug.Log("[AURA] " + stage);
#endif
        }

        internal void Listen()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            bool interrupting = playbackPending;
            interrupting |= AuraSpeakerProbe.StopActive();
            interrupting |= AuraForeground.Instance?.PrepareAudio(this) == true;
            AuraForeground.Instance?.RetryRecognition();
#endif
            Cancel();
            if (!Capture()) { Trace("listen-context"); return; }
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (!MicEnabled)
            {
                status.text = "Mic đã tắt. Chọn Bật mic hoặc nhập câu.";
                Trace("mic-disabled");
                return;
            }
            if (!MicPermitted)
            {
                Trace("mic-permission-request");
                status.text = "Cấp quyền micro, sau đó nhấn Nói với AURA lần nữa.";
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
                return;
            }
#endif
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (interrupting)
            {
                manualWait = true;
                StartCoroutine(ListenAfterEcho());
                return;
            }
#endif
            BeginManualListen();
        }

#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
        System.Collections.IEnumerator ListenAfterEcho()
        {
            uint start = inputRevision;
            yield return new WaitForSecondsRealtime(.65f);
            if (start != inputRevision) yield break;
            manualWait = false;
            if (isActiveAndEnabled && MicEnabled && MicPermitted && VoiceScopeMatches()) BeginManualListen();
        }
        uint inputRevision;
#endif

        void BeginManualListen()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            AuraForeground.Instance?.ReleaseMic();
#endif
            speech ??= new AuraSpeechPort();
            bool english = tutor.EnglishInput(Now);
            bool started = speech.Listen(default, Now, false, english);
            if (started) ShowCapture(english, false);
            else
            {
                status.text = "Không mở được cầu nối nhận dạng Android. Có thể nhập câu.";
                SetState(AuraPanelState.Offline);
            }
            Trace(started ? "listen-started" : "listen-unavailable");
        }

        void ShowCapture(bool english, bool confirmation)
        {
            listenEnglish = english;
            waitingForCapture = speech != null && !speech.Recording();
            checkCaptureAt = Now + 100;
            if (confirmation) status.text += waitingForCapture ? " · Chờ mic…" : " · Nói xác nhận hoặc hủy.";
            else status.text = waitingForCapture ? "Đang mở micro…" :
                english ? "Đang nghe tiếng Anh…" : "Đang nghe tiếng Việt…";
            SetState(waitingForCapture ? AuraPanelState.Idle : AuraPanelState.Listening);
        }

        internal void OpenKeyboard()
        {
            Cancel();
            if (!Capture()) return;
            if (!TouchScreenKeyboard.isSupported)
            {
                status.text = "Bàn phím trên màn hình chưa khả dụng.";
                return;
            }
            keyboard = TouchScreenKeyboard.Open("", TouchScreenKeyboardType.Default, false, false, false, false,
                "Câu hỏi hoặc lệnh AURA", 240);
        }

        internal void RequestHeartLesson()
        {
            Cancel();
            if (Capture()) Route("lấy mô hình tim");
        }

        void Update()
        {
            if (request.Pending || speech?.Listening == true || keyboard != null)
            {
                if (!SameTarget() || (!ReferenceEquals(modelAnchor, null) && !AnchorReady())) targetChanged = true;
                if (core && (!TrackingMatches() ||
                    (core.HandsI10 && core.HandsI10.AuraObjectBusy) ||
                    (core.HandRig && core.HandRig.ReadIsPerformed()))) trackingChanged = true;
            }
            var cancellation = request.Observe(Now);
            if (cancellation != null)
            {
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
                if (voiceConfirmation) { speech?.Cancel(); voiceConfirmation = false; }
                voiceProposal = false;
#endif
                Trace(cancellation);
                status.text = "Yêu cầu đã hết hạn hoặc đích thực hiện đã đổi.";
            }
            RefreshConfirmation();
            if (answerBy != 0)
            {
                TickAnswer();
                return;
            }
            if (online != null && !VoiceScopeMatches())
            {
                Cancel("supplement-lesson");
                status.text = "Đã hủy vì bài học đã đổi.";
                return;
            }
            if (keyboard != null && !StillInLesson(typing: true)) { Cancel("keyboard-lesson"); return; }
            if (keyboard != null && keyboard.status != TouchScreenKeyboard.Status.Visible && Application.isFocused)
            {
                var text = keyboard.status == TouchScreenKeyboard.Status.Done ? keyboard.text : null;
                keyboard = null;
                if (!string.IsNullOrWhiteSpace(text)) Route(text);
            }
            if (playbackPending && scopedNarration && !VoiceScopeMatches())
            {
                Cancel("speech-lesson");
                status.text = "Đã dừng đọc vì bài học hoặc phiên kết nối đã đổi.";
                return;
            }
            if (playbackPending && Now >= nextSpeechCheck) TickPlayback();
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            TickDialogue();
#endif
            if (speech?.Listening != true) return;
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (!MicEnabled || !MicPermitted)
            {
                Cancel("mic-revoked");
                RefreshMicrophone();
                status.text = "Mic đã ngừng. Có thể nhập câu.";
                return;
            }
#endif
            if (!VoiceScopeMatches())
            {
                Cancel("listen-lesson");
                status.text = "Đã ngừng nghe vì bài học đã đổi.";
                return;
            }
            if (waitingForCapture && Now >= checkCaptureAt)
            {
                checkCaptureAt = Now + 100;
                if (speech.Recording())
                {
                    waitingForCapture = false;
                    status.text = request.Pending ? status.text.Replace("Chờ mic…", "Nói xác nhận hoặc hủy.") :
                        listenEnglish ? "Đang nghe tiếng Anh…" : "Đang nghe tiếng Việt…";
                    SetState(AuraPanelState.Listening);
                }
            }
            if (speech.PollText(default, Now, out var spoken, out _))
            {
                Trace("speech-result");
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
                if (dialogueUntil != 0)
                {
                    listenAfter = Now + 550;
                    if (voiceConfirmation)
                    {
                        voiceConfirmation = false;
                        var decision = AuraVoice.Utterance(spoken).TrimEnd('.', '!');
                        if (decision is "xác nhận" or "tôi xác nhận") Confirm(verbal: true);
                        else if (decision is "hủy" or "hủy lệnh" or "dừng") CancelFromPanel();
                        else status.text = "Hãy nói xác nhận hoặc hủy.";
                        return;
                    }
                    dialogueUntil = Now + 15000;
                }
#endif
                responseEndpoint = speech.EndpointAt;
                Route(spoken, fromVoice: true);
            }
            else if (!speech.Listening)
            {
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
                dialogueUntil = 0;
                AuraForeground.Instance?.HandleListenFailure(speech.LastListenFailure);
#endif
                Trace("listen-" + speech.LastListenFailure);
                status.text = AuraSpeechPort.ListenProblem(speech.LastListenFailure);
                SetState(AuraPanelState.Error);
            }
        }

        void Route(string text, bool fromVoice = false)
        {
            if (!StillInLesson()) return;
            SetState(AuraPanelState.Idle);
            string question = AuraVoice.Utterance(text).TrimEnd('.', '?', '!');
            if (question is "dừng" or "hủy" or "hủy lệnh")
            {
                CancelFromPanel();
                return;
            }
            var parsed = AuraLocalRequest.ParseAction(text);
            if (parsed.HasValue || !fromVoice) responseEndpoint = -1;
            if (practiceOnly && parsed?.Kind != AuraActionKind.PracticeRotation)
            {
                status.text = "Hãy nói hoặc nhập: xoay khối hộp.";
                return;
            }
            if (question == "mở trợ giúp" || question == "hướng dẫn aura")
            {
                status.text = "Bạn có thể nói mở phòng Hóa học, lấy mô hình tim, mở dụng cụ hoặc luyện tiếng Anh. Kiểm tra đích trước khi xác nhận.";
                if (fromVoice) ReadLocalCard(status.text, false, allowSummary: false);
                return;
            }
            if (parsed is AuraAction command)
            {
                tutor.Clear();
                if (Bind(command, out var valid, out var run, out var label))
                {
                    awaitsRoom = command.Kind == AuraActionKind.Room ||
                        (command.Kind == AuraActionKind.Heart && room?.Id != "biology");
                    request.Offer(Now, valid, run, fromVoice);
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
                    voiceProposal = fromVoice && request.Pending;
#endif
                    status.text = request.Pending ? label : "Thao tác hiện chưa sẵn sàng.";
                    RefreshConfirmation();
                    Trace(request.Pending ? "local-confirm-offered" : "local-context-denied");
                }
                else
                {
                    Trace("local-command-unavailable");
                    status.text = string.IsNullOrEmpty(label)
                        ? "Thao tác này chưa sẵn sàng trong phòng hiện tại." : label;
                }
                return;
            }
            if (fromVoice && question is ("chọn mô hình" or "lấy mô hình" or "chọn mô hình khác" or
                "chọn mô hình mát" or "chọn mô hình tinh" or "mở trình" or "phóng" or "chọn dụng cụ"))
            {
                status.text = "Mình chưa nghe rõ thao tác hoặc tên vật. Bạn nói lại đầy đủ nhé.";
                ReadLocalCard(status.text, false, false);
                return;
            }
            if (tutor.Reply(question, Now, out var reply, out var english))
            {
                status.text = english ? reply + (tutor.EnglishInput(Now)
                    ? "\nNhắc lại bằng tiếng Anh. Nói next, repeat hoặc stop."
                    : "\nDịch sang tiếng Việt. Nói gợi ý, câu tiếp theo hoặc kết thúc luyện tập.") : reply;
                ReadLocalCard(reply, english, allowSummary: false);
                return;
            }
            var contextual = AuraTutor.Context(question, topic, studyRoom);
            if (contextual != null)
            {
                status.text = contextual;
                ReadLocalCard(contextual, false, allowSummary: false);
                return;
            }
            var repeat = question is "nói lại" or "đọc lại câu trả lời" or "giải thích lại";
            if (repeat && lastAnswer != null && Now - lastAnswerAt <= 20000)
            {
                status.text = lastAnswer;
                ReadLocalCard(lastAnswer);
                return;
            }
            if (TryPanelAnswer(question, out var message) || Library.Value.TryAnswer(topic, text, out message) ||
                (topic < 0 && (!lesson || studyRoom != null) && Library.Value.TryWorkspaceAnswer(text, studyRoom, out message)))
            {
                Trace("local-answer");
                lastAnswer = message;
                lastAnswerAt = Now;
                status.text = message;
                ReadLocalCard(message);
            }
            else if (TryLocalAnswer(question, fromVoice)) return;
            else if (!fromVoice && allowOnline && AuraLibrary.IsSupplementRequest(topic, text))
            {
                _ = AskSupplement();
            }
            else if (fromVoice) FallbackAnswer();
            else status.text = "Chưa có câu trả lời cục bộ. Có thể xem thẻ của bài hoặc chọn Hỏi thêm.";
        }

        bool TryLocalAnswer(string question, bool fromVoice)
        {
            // Unknown commands and control words are never sent to the model.
            if (question.Length < 4 || question.Contains("<") || question.Contains(">") ||
                !(question.StartsWith("vì sao ") || question.StartsWith("tại sao ") ||
                  question.StartsWith("giải thích ") || question.StartsWith("làm thế nào ") ||
                  question.EndsWith(" là gì") || question.EndsWith(" thế nào") ||
                  question.EndsWith(" không") || question.Contains(" bao nhiêu") ||
                  question.Contains(" mấy ") || question == "hỏi thêm")) return false;
            var reference = AuraLibrary.TopicAnswer(topic);
            if (reference == null) return false;
            if (reference.Length > 350) reference = reference.Substring(0,350);
            string prompt = "Bài học: " + reference + " Câu hỏi: " + question;
            answerPort ??= new AuraSpeechPort(false);
            if (!answerPort.AskLocal(prompt, Now)) return false;
            answerBy = Now + 8000;
            answerFromVoice = fromVoice;
            pollAnswer = Now;
            status.text = "Đang suy nghĩ trên máy…";
            SetState(AuraPanelState.Processing);
            return true;
        }

        void TickAnswer()
        {
            if (!VoiceScopeMatches() || !SameTarget()
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
                || (answerFromVoice && (!MicPermitted || !MicEnabled))
#endif
                )
            {
                Cancel("answer-context");
                status.text = "Đã hủy câu trả lời do đổi ngữ cảnh.";
                return;
            }
            long now = Now;
            if (now < pollAnswer) return;
            pollAnswer = now + 80;
            if (now < answerBy && answerPort.ThermalStatus() < 2)
            {
                if (answerPort.PollText(default, now, out string result, out _))
                {
                    answerBy = 0;
                    // Output can only reach the text label and TTS, never Route or Confirm.
                    if (result.IndexOfAny(new[]{'<','>'}) >= 0 || AuraLocalRequest.ParseAction(result) != null)
                    { FallbackAnswer(); return; }
                    status.text = "Qwen trên máy · Tham khảo\n" + result;
                    lastAnswer = result;
                    lastAnswerAt = now;
                    SetState(AuraPanelState.Offline);
                    ReadLocalCard(result);
                    return;
                }
                if (answerPort.Listening) return;
            }
            answerPort.Cancel();
            answerBy = 0;
            FallbackAnswer();
        }

        void FallbackAnswer()
        {
            string saved = AuraLibrary.TopicAnswer(topic);
            status.text = saved == null ? "Bạn hãy chọn bài hoặc nói lại câu hỏi nhé." : "Thẻ học liệu ngoại tuyến\n" + saved;
            SetState(AuraPanelState.Offline);
            ReadLocalCard(saved ?? status.text);
        }

        bool TryPanelAnswer(string question, out string answer)
        {
            answer = null;
            if (lessonCard is not AuraCards.Card card) return false;
            if (question == "đọc câu hỏi") answer = card.Question;
            else if (question == "xem lời giải" || question == "giải thích" ||
                question == AuraVoice.Utterance(card.Question).TrimEnd('.', '?')) answer = card.Answer;
            return answer != null;
        }

        internal void ReadLocalCard(string message) => ReadLocalCard(message, false, true);

        void ReadLocalCard(string message, bool english, bool allowSummary)
        {
            if (!isActiveAndEnabled) return;
            StopPlayback();
            scopedNarration = StillInLesson() || Capture();
            if (!scopedNarration && core) return;
            string muted = AuraAudio.OutputProblem(speech);
            if (muted != null) { PlaybackFailed(muted); return; }
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            AuraSpeakerProbe.StopActive();
            AuraForeground.Instance?.PrepareAudio(this);
#endif
            if (TrySavedNarration(message)) return;

            // The standalone preview only needs bundled audio. Android speech needs a live scope.
            if (!scopedNarration) return;
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            speech ??= new AuraSpeechPort();
            if (!speech.ReadCard(message, english))
            {
                PlaybackFailed(AuraSpeechPort.PlaybackProblem(AuraPlayback.BridgeUnavailable));
                return;
            }
            if (allowSummary && topic >= 0)
            {
                string lessonText = AuraLibrary.TopicAnswer(topic);
                if (lessonText != message) fallbackNarration = lessonText;
            }
            playbackPending = true;
            nextSpeechCheck = Now;
            SetState(AuraPanelState.Processing);
            Trace("tts-queued");
#endif
        }

        bool TrySavedNarration(string message)
        {
            if (string.IsNullOrEmpty(message) || playSavedNarration?.Invoke(message) != true) return false;
            playbackPending = playbackClip = true;
            nextSpeechCheck = Now;
            clipStartBy = Now + 1000;
            SetState(AuraPanelState.Processing);
            Trace("clip-queued");
            return true;
        }

        void TickPlayback()
        {
            nextSpeechCheck = Now + 100;
            string muted = AuraAudio.OutputProblem(speech);
            if (muted != null) { PlaybackFailed(muted); return; }
            if (playbackClip)
            {
                if (savedNarrationPlaying?.Invoke() == true) PlaybackStarted("clip-started");
                else if (visual == AuraPanelState.Speaking) PlaybackFinished();
                else if (Now >= clipStartBy) PlaybackFailed("Unity không bắt đầu phát clip ngoại tuyến.");
                return;
            }

            var state = speech.PlaybackState();
            switch (state)
            {
                case AuraPlayback.Queued: return;
                case AuraPlayback.Playing: PlaybackStarted("tts-started"); return;
                case AuraPlayback.Complete: PlaybackFinished(); return;
                default:
                    string problem = AuraSpeechPort.PlaybackProblem(state);
                    if ((state is AuraPlayback.NoEngine or AuraPlayback.NoOfflineVoice or AuraPlayback.EngineError or AuraPlayback.Expired) &&
                        TrySavedNarration(fallbackNarration))
                    {
                        fallbackNarration = null;
                        status.text += "\n" + problem + " Đang mở clip tóm tắt của bài này.";
                        return;
                    }
                    PlaybackFailed(problem);
                    return;
            }
        }

        void PlaybackStarted(string stage)
        {
            if (visual == AuraPanelState.Speaking) return;
            if (responseEndpoint >= 0)
            {
                long latency = Now - responseEndpoint;
                responseEndpoint = -1;
                if (latency >= 0 && latency <= 30000) Trace("endpoint-to-first-playback-observed-ms=" + latency);
            }
            Trace(stage);
            SetState(AuraPanelState.Speaking);
        }

        void PlaybackFinished()
        {
            Trace(playbackClip ? "clip-complete" : "tts-complete");
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (dialogueUntil != 0 && VoiceScopeMatches()) dialogueUntil = Now + 15000;
#endif
            StopPlayback();
            SetState(AuraPanelState.Idle);
        }

        void PlaybackFailed(string problem)
        {
            responseEndpoint = -1;
            StopPlayback();
            if (status) status.text = string.IsNullOrEmpty(status.text) ? problem : status.text + "\n" + problem;
            Trace("playback-error");
            SetState(AuraPanelState.Error);
        }

        void StopPlayback()
        {
            if (!playbackPending) return;
            playbackPending = playbackClip = false;
            fallbackNarration = null;
            stopSavedNarration?.Invoke();
            speech?.Cancel();
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            listenAfter = Now + 650;
            AuraForeground.Instance?.ReleaseMic();
#endif
        }

        internal void RequestSupplement()
        {
            if (online != null || !allowOnline) return;
            Cancel();
            if (Capture() && AuraLibrary.TopicName(topic) != null) _ = AskSupplement();
        }

        async System.Threading.Tasks.Task AskSupplement()
        {
            if (online != null) return;
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (AuraForeground.Instance?.ThermalLimited == true ||
                !AuraWakePolicy.AllowStandby(speech?.ThermalStatus() ?? -1))
            {
                status.text = "Máy đang nóng. AURA dùng thẻ ngoại tuyến.";
                var saved = AuraLibrary.TopicAnswer(topic);
                if (saved != null) ReadLocalCard(saved);
                return;
            }
#endif
            using var call = new CancellationTokenSource();
            online = call;
            Trace("supplement-start");
            status.text = "Đang hỏi thêm theo chủ đề bài học…";
            SetState(AuraPanelState.Processing);
            try
            {
                var reply = await AuraBridge.Ask(AuraLibrary.TopicName(topic), call.Token, AuraLibrary.TopicAnswer(topic));
                if (this && online == call && !call.IsCancellationRequested && VoiceScopeMatches())
                {
                    bool offline = !AuraBridge.LanEnabled || reply.StartsWith("Thẻ học liệu ngoại tuyến", StringComparison.Ordinal);
                    bool gemma = reply.StartsWith("Gemma 4 26B · Giải thích tham khảo\n", StringComparison.Ordinal);
                    bool ollama = reply.StartsWith("Ollama · Giải thích tham khảo\n", StringComparison.Ordinal);
                    Trace(offline ? "source-card" : gemma ? "source-gemma" : ollama ? "source-ollama" : "supplement-result");
                    status.text = reply;
                    SetState(offline ? AuraPanelState.Offline : AuraPanelState.Idle);
                    if (offline) ReadLocalCard(AuraLibrary.TopicAnswer(topic));
                    else if (gemma || ollama)
                    {
                        string explanation = reply.Substring(reply.IndexOf('\n') + 1).Trim();
                        if (explanation.Length > 0 && explanation.Length <= 500) ReadLocalCard(explanation);
                    }
                }
            }
            finally
            {
                if (online == call)
                {
                    online = null;
                    if (visual == AuraPanelState.Processing && !playbackPending) SetState(AuraPanelState.Idle);
                }
            }
        }

        bool Bind(AuraAction command, out Func<bool> valid, out Func<bool> action, out string label)
        {
            valid = CommandContextValid;
            action = null;
            label = "";
            if (command.Kind == AuraActionKind.PracticeRotation)
            {
                if (!practiceOnly || !core.HandsI10 ||
                    !core.HandsI10.BindAuraPracticeRotation(out var validPractice, out action)) return false;
                label = "Xác nhận xoay khối hộp";
                valid = () => CommandContextValid() && validPractice();
                return true;
            }
            if (command.Kind == AuraActionKind.Organ)
            {
                int organ = command.Index;
                if (!lesson || room?.Id != "biology" || organ < 6 || organ > 9) return false;
                label = "Xác nhận chọn mô hình " + AuraLibrary.TopicName(organ);
                valid = HandsIdle;
                action = () => AfterClose(() => lesson.AuraExecute("open", organ));
                return true;
            }
            if (command.Kind == AuraActionKind.Tool)
            {
                if (!lesson || room?.Id != "chemistry") return false;
                var name = command.Name;
                label = "Xác nhận chọn " + name + " trong tủ dụng cụ";
                valid = HandsIdle;
                action = () => AfterClose(() => lesson.AuraSelectTool(name));
                return true;
            }
            if (command.Kind is AuraActionKind.Room or AuraActionKind.Heart)
            {
                valid = HandsIdle;
                bool heart = command.Kind == AuraActionKind.Heart;
                string id = heart ? "biology" : command.Name;
                if (id != "lobby" && !core.Demos.Catalog.TryGet(core.Demos.Catalog.IndexOf(id), out _))
                {
                    if (id != "math" && id != "geography") return false;
                    var studyHost = FindAnyObjectByType<MrHome>();
                    if (openRoom == null && !studyHost) return false;
                    label = "Xác nhận mở " + (id == "math" ? "Toán" : "Địa lý");
                    action = () =>
                    {
                        if (openRoom?.Invoke(id) == true)
                        {
                            CloseIfDisplayed();
                            return true;
                        }
                        return studyHost && studyHost.RequestAuraSubjectRoom(id, CloseIfDisplayed);
                    };
                    return true;
                }
                label = heart ? "Xác nhận mở mô hình tim" : "Xác nhận chuyển phòng học · " + (id switch
                {
                    "biology" => "Sinh học", "chemistry" => "Hóa học", "physics" => "Vật lý",
                    "math" => "Toán", "geography" => "Địa lý", _ => "Sảnh"
                });
                action = () =>
                {
                    if (heart && room?.Id == "biology") return AfterClose(() => lesson && lesson.AuraExecute("open", 5));
                    if (room?.Id == id || (room == null && id == "lobby")) return false;
                    if (heart) core.InitialBiologyOrgan = 1;
                    if (id == "lobby") core.Demos.ExitToLobby();
                    else core.Demos.Enter(core.Demos.Catalog.IndexOf(id));
                    return true;
                };
                return true;
            }

            switch (command.Kind)
            {
                case AuraActionKind.Close:
                    if (closeCard == null) return false;
                    label = "Xác nhận đóng AURA";
                    action = () => { CloseIfDisplayed(); return true; };
                    break;
                case AuraActionKind.Learning:
                case AuraActionKind.Library:
                case AuraActionKind.Settings:
                    var shell = FindAnyObjectByType<MrHome>();
                    if (!shell) return false;
                    Action show = command.Kind switch
                    {
                        AuraActionKind.Learning => shell.ShellOpenLearning,
                        AuraActionKind.Library => shell.ShellOpenLibrary,
                        _ => shell.ShellOpenSystem,
                    };
                    label = command.Kind switch
                    {
                        AuraActionKind.Learning => "Xác nhận mở Học tập",
                        AuraActionKind.Library => "Xác nhận mở thư viện",
                        _ => "Xác nhận mở cài đặt",
                    };
                    action = () => AfterClose(() => { if (!shell) return false; show(); return true; });
                    break;
                case AuraActionKind.Recenter:
                    if (!core.Fusion) return false;
                    label = "Xác nhận đặt lại hướng nhìn";
                    valid = HandsIdle;
                    action = () => WithHandsIdle(() => { core.Fusion.Recenter(); return true; });
                    break;
                case AuraActionKind.Tools:
                    if (!lesson || room?.Id != "chemistry") return false;
                    label = "Xác nhận mở tủ dụng cụ hóa học";
                    valid = HandsIdle;
                    action = () => AfterClose(lesson.AuraOpenTools);
                    break;
                case AuraActionKind.Media:
                    string media = command.Name;
                    if (!AuraMedia.TryGet(media, out var url)) return false;
                    label = "Xác nhận mở " + (media == "browser" ? "trình duyệt" : media);
                    valid = () => CommandContextValid() && AuraMedia.TryGet(media, out var current) && current == url;
                    action = () =>
                    {
                        if (openMedia != null) return openMedia(media, url);
                        Application.OpenURL(url);
                        return true;
                    };
                    break;
                case AuraActionKind.CastStart:
                case AuraActionKind.CastStop:
                    var relay = I10Classroom.Relay;
                    var home = FindAnyObjectByType<MrHome>();
                    if (relay == null || (command.Kind == AuraActionKind.CastStart && !home)) return false;
                    label = command.Kind == AuraActionKind.CastStop ? "Xác nhận dừng trình chiếu" :
                        "Xác nhận mở xem trước · Ghép và phát trên trang Trình chiếu";
                    valid = () => CommandContextValid() && ReferenceEquals(relay, I10Classroom.Relay);
                    action = () =>
                    {
                        if (command.Kind == AuraActionKind.CastStop) { relay.Stop(); return true; }
                        if (!relay.Sending && !relay.StartPreview()) return false;
                        CloseAndRun(() => { home.OpenClassroom(); return true; });
                        return true;
                    };
                    break;
                default:
                    if (!lesson || !model || !AllowedModelAction(command.Kind, topic)) return false;
                    var target = model;
                    bool spatial = command.Kind is not (AuraActionKind.Play or AuraActionKind.Pause);
                    if (spatial && !AnchorReady())
                    {
                        label = "Cần định vị 6DoF và neo còn theo dõi đúng mô hình để thực hiện.";
                        return false;
                    }
                    label = "Xác nhận " + ModelActionLabel(command.Kind) + " · " + target.name;
                    valid = () => ObjectFree() && (!spatial || AnchorReady());
                    action = () => AfterClose(() =>
                    {
                        if (!target || target != lesson.AuraModel || (spatial && !AnchorReady())) return false;
                        if (command.Kind is not (AuraActionKind.ScaleUp or AuraActionKind.ScaleDown))
                            return lesson.AuraExecute(command.Name, topic);
                        float min = room?.Id == "physics" ? .825f : .55f;
                        float max = room?.Id == "physics" ? 2.7f : 1.8f;
                        float current = target.localScale.x;
                        if (current <= 0 || float.IsNaN(current) || float.IsInfinity(current)) return false;
                        float next = Mathf.Clamp(current * (command.Kind == AuraActionKind.ScaleUp ? 1.2f : 1f/1.2f), min, max);
                        target.localScale *= next / current;
                        return true;
                    });
                    break;
            }
            return true;
        }

        bool WithHandsIdle(Func<bool> action) => HandsIdle() &&
            (core.HandsI10 ? core.HandsI10.TryRunAuraMutation(action) : action());

        // Hold the same lease across card teardown and the lesson mutation, including
        // the heart shortcut. No lesson object is involved in lobby navigation.
        bool AfterClose(Func<bool> action) =>
            ReferenceEquals(lesson, null) ? CloseAndRun(action) : WithHandsIdle(() => CloseAndRun(action));

        bool CloseAndRun(Func<bool> action)
        {
            closeCard?.Invoke();
            // Closing a panel can synchronously switch the lesson or re-pair the source.
            if (!core || !core.Demos || core.Demos.Current != room ||
                pairingRevision != AuraBridge.PairingRevision || !TrackingMatches() || !SameTarget() ||
                !ReferenceEquals(lesson, core.Demos.CurrentAuraDemo()) ||
                (lesson && lesson.AuraContextRevision != lessonRevision)) return false;
            return action();
        }

        void CloseIfDisplayed()
        {
            if (this && isActiveAndEnabled) closeCard?.Invoke();
        }

        static bool AllowedModelAction(AuraActionKind kind, int id) => kind switch
        {
            AuraActionKind.Split or AuraActionKind.Join => id >= 4 && id < 10,
            AuraActionKind.Play or AuraActionKind.Pause => id == 0 || id == 2 || id == 3,
            AuraActionKind.Rotate or AuraActionKind.Reset or AuraActionKind.ScaleUp or AuraActionKind.ScaleDown => id >= 0 && id < 10,
            _ => false
        };

        static string ModelActionLabel(AuraActionKind kind) => kind switch
        {
            AuraActionKind.Split => "tách lớp", AuraActionKind.Join => "ghép lại",
            AuraActionKind.Rotate => "xoay", AuraActionKind.Reset => "đặt lại",
            AuraActionKind.ScaleUp => "phóng to", AuraActionKind.ScaleDown => "thu nhỏ",
            AuraActionKind.Play => "phát", _ => "tạm dừng"
        };

        internal void Confirm() => Confirm(verbal: false);

        void Confirm(bool verbal)
        {
            bool hadRequest = request.Pending;
            bool entering = awaitsRoom;
            awaitsRoom = false;
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            bool spoken = verbal || voiceProposal;
            voiceProposal = false;
#endif
            var done = request.Confirm(Now);
            RefreshConfirmation();
            if (hadRequest) Trace(done ? (entering ? "room-requested" : "local-executed") : "local-rejected");
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (done && spoken && !entering) AuraForeground.Instance?.Acknowledge(this);
#endif
            if (status && isActiveAndEnabled)
                status.text = done ? (entering ? "Đang mở phòng học…" : "Đã thực hiện thao tác.") :
                    "Thao tác đã hết hạn hoặc bị từ chối.";
        }

        internal void CancelFromPanel()
        {
            Cancel("cancel-button");
            status.text = "Đã hủy yêu cầu.";
        }

        void Cancel(string reason = "replaced")
        {
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            inputRevision++;
            dialogueUntil = 0;
            voiceConfirmation = voiceProposal = manualWait = false;
#endif
            responseEndpoint = -1;
            waitingForCapture = false;
            if (reason != "replaced") { lastAnswer = null; tutor.Clear(); }
            if (request.Pending || online != null || keyboard != null || speech?.Listening == true)
                Trace(reason);
            request.Cancel();
            awaitsRoom = false;
            answerBy = 0;
            answerPort?.Cancel();
            online?.Cancel();
            online = null;
            if (keyboard != null) keyboard.active = false;
            keyboard = null;
            if (!playbackPending) speech?.Cancel();
            StopPlayback();
            RefreshConfirmation();
            SetState(AuraPanelState.Idle);
        }

        internal static void CancelIn(RectTransform panel) => panel.GetComponent<AuraConsole>()?.Cancel();

        void OnApplicationFocus(bool focused)
        {
            if (!focused && keyboard == null) Cancel("app-focus");
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (focused) RefreshMicrophone();
#endif
        }
        void OnApplicationPause(bool paused) { if (paused) Cancel("app-paused"); }
        void OnDisable() => Cancel("panel-closed");
        void OnDestroy()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            AuraForeground.Instance?.Unregister(this);
#endif
            answerPort?.Dispose();
            speech?.Dispose();
        }
    }

    public static class AuraMedia
    {
        static readonly System.Collections.Generic.Dictionary<string, string> Links = new()
        {
            ["youtube"] = "https://www.youtube.com/",
            ["browser"] = "https://vi.wikipedia.org/"
        };

        // Called by the lesson/content owner for a reviewed HTTPS resource.
        public static bool SetApprovedPdf(string address)
        {
            Links.Remove("pdf");
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                uri.UserInfo.Length != 0 || !uri.AbsolutePath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) return false;
            Links["pdf"] = uri.AbsoluteUri;
            return true;
        }

        public static void ClearPdf() => Links.Remove("pdf");
        internal static bool TryGet(string name, out string url) => Links.TryGetValue(name, out url);
    }
}
