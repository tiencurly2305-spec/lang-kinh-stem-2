using System;
using System.Threading;
using CardboardXR.UI;
using TMPro;
using UnityEngine;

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
        string focus;
        int topic;
        string handSession;
        int lessonRevision, pairingRevision, visibleHands;
        bool targetChanged, trackingChanged, hadWorldAnchors;
        bool awaitsRoom, scopedNarration;
        bool sixDof;
        TMP_Text status;
        M3Button confirm;
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
        M3Button microphone;
#endif
        Action closeCard;
        CancellationTokenSource online;
        AuraSpeechPort speech;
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
        long nextSpeechCheck;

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
            else status.text = speech?.MicrophoneAvailable() == true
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

        bool Capture()
        {
            if (!CanInteract()) return false;
            room = core.Demos.Current;
            lesson = core.Demos.CurrentAuraDemo();
            studyRoom = fixedStudyRoom ?? resolveStudyRoom?.Invoke();
            topic = studyRoom != null ? -1 : lesson ? lesson.AuraTopic : AuraLibrary.TopicId(subject);
            lessonRevision = lesson ? lesson.AuraContextRevision : 0;
            pairingRevision = AuraBridge.PairingRevision;
            initialExternalScope = externalScope?.Invoke();
            if (subject != null && AuraLibrary.TopicId(subject) != topic) return false;
            model = lesson ? lesson.AuraModel : null;
            modelParent = model ? model.parent : null;
            focus = lesson ? lesson.AuraFocus : null;
            sixDof = core.State.SixDof;
            handSession = core.HandsI10 ? core.HandsI10.AuraHandSession : null;
            visibleHands = core.HandsI10 ? core.HandsI10.AuraHandsSeen : 0;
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
            (!hadWorldAnchors || (core.Fusion && core.Fusion.WorldAnchorsAvailable)) &&
            (core.HandsI10 ? core.HandsI10.AuraHandSession == handSession &&
                (visibleHands == 0 || core.HandsI10.AuraHandsSeen >= visibleHands) : handSession == null && visibleHands == 0);

        bool CommandContextValid() => StillInLesson() && pairingRevision == AuraBridge.PairingRevision &&
            !trackingChanged && TrackingMatches();

        bool ObjectFree() => CommandContextValid() && !targetChanged && SameTarget() && model &&
            model.gameObject.activeInHierarchy && (!sixDof || (core.Fusion && core.Fusion.WorldAnchorsAvailable)) &&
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
            speech ??= new AuraSpeechPort();
            bool started = speech.Listen(default, Now);
            status.text = started ? "Đang nghe tiếng Việt…" : "Có thể nhập câu hoặc dùng thẻ có sẵn.";
            SetState(started ? AuraPanelState.Listening : AuraPanelState.Offline);
            Trace(started ? "listen-started" : "listen-unavailable");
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
                if (!SameTarget()) targetChanged = true;
                if (core && !TrackingMatches()) trackingChanged = true;
            }
            var cancellation = request.Observe(Now);
            if (cancellation != null)
            {
                Trace(cancellation);
                status.text = "Yêu cầu đã hết hạn hoặc đích thực hiện đã đổi.";
            }
            RefreshConfirmation();
            if (online != null && !StillInLesson())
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
            if (visual == AuraPanelState.Speaking && scopedNarration && !StillInLesson())
            {
                Cancel("speech-lesson");
                status.text = "Đã dừng đọc vì ngữ cảnh bài học đã đổi.";
                return;
            }
            if (visual == AuraPanelState.Speaking && Now >= nextSpeechCheck)
            {
                nextSpeechCheck = Now + 100;
                if (savedNarrationPlaying?.Invoke() != true && speech?.Narrating() != true)
                    SetState(AuraPanelState.Idle);
            }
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
            if (!StillInLesson())
            {
                Cancel("listen-lesson");
                status.text = "Đã ngừng nghe vì bài học đã đổi.";
                return;
            }
            if (speech.PollText(default, Now, out var spoken, out _))
            {
                Trace("speech-result");
                Route(spoken);
            }
            else if (!speech.Listening)
            {
                Trace("listen-no-result");
                status.text = "Chưa nhận được câu rõ. Thử lại hoặc nhập câu.";
                SetState(AuraPanelState.Error);
            }
        }

        void Route(string text)
        {
            if (!StillInLesson()) return;
            SetState(AuraPanelState.Idle);
            var command = AuraLocalRequest.Parse(text);
            if (practiceOnly && command != "practice-rotate")
            {
                status.text = "Hãy nói hoặc nhập: xoay khối hộp.";
                return;
            }
            string question = AuraVoice.Utterance(text).TrimEnd('.', '?');
            if (question == "mở trợ giúp" || question == "hướng dẫn aura")
            {
                status.text = "Bấm Nói hoặc nhập câu. Ví dụ: mở phòng Hóa học, lấy mô hình tim, mở dụng cụ. Kiểm tra đích trước khi xác nhận.";
                return;
            }
            if (command != null)
            {
                if (Bind(command, out var valid, out var run, out var label))
                {
                    awaitsRoom = command.StartsWith("room:", StringComparison.Ordinal) ||
                        (command == "heart" && room?.Id != "biology");
                    request.Offer(Now, valid, run);
                    status.text = request.Pending ? label : "Thao tác hiện chưa sẵn sàng.";
                    RefreshConfirmation();
                    Trace(request.Pending ? "local-confirm-offered" : "local-context-denied");
                }
                else
                {
                    Trace("local-command-unavailable");
                    status.text = "Thao tác này chưa sẵn sàng trong phòng hiện tại.";
                }
                return;
            }
            if (TryPanelAnswer(question, out var message) || Library.Value.TryAnswer(topic, text, out message) ||
                (topic < 0 && (!lesson || studyRoom != null) && Library.Value.TryWorkspaceAnswer(text, studyRoom, out message)))
            {
                Trace("local-answer");
                status.text = message;
                ReadLocalCard(message);
            }
            else if (allowOnline && AuraLibrary.IsSupplementRequest(topic, text))
            {
                _ = AskSupplement();
            }
            else status.text = "Chưa có câu trả lời cục bộ. Có thể xem thẻ của bài hoặc chọn Hỏi thêm.";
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

        internal void ReadLocalCard(string message)
        {
            if (!isActiveAndEnabled) return;
            scopedNarration = StillInLesson() || Capture();
            if (!scopedNarration && core) return;
            if (playSavedNarration?.Invoke(message) == true) Trace("tts-saved");
            else
            {
                // A standalone card preview can play a bundled clip without an active lesson.
                if (!scopedNarration) return;
                speech ??= new AuraSpeechPort();
                if (!speech.ReadCard(message)) return;
                Trace("tts-local");
            }
            nextSpeechCheck = Now + 250;
            SetState(AuraPanelState.Speaking);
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
            using var call = new CancellationTokenSource();
            online = call;
            Trace("supplement-start");
            status.text = "Đang hỏi thêm theo chủ đề bài học…";
            SetState(AuraPanelState.Processing);
            try
            {
                var reply = await AuraBridge.Ask(AuraLibrary.TopicName(topic), call.Token, AuraLibrary.TopicAnswer(topic));
                if (this && online == call && !call.IsCancellationRequested && StillInLesson())
                {
                    bool offline = !AuraBridge.LanEnabled || reply.StartsWith("Thẻ học liệu ngoại tuyến", StringComparison.Ordinal);
                    Trace(offline ? "source-card" :
                        reply.StartsWith("Gemma 4 26B", StringComparison.Ordinal) ? "source-gemma" :
                        reply.StartsWith("Ollama", StringComparison.Ordinal) ? "source-ollama" : "supplement-result");
                    status.text = reply;
                    SetState(offline ? AuraPanelState.Offline : AuraPanelState.Idle);
                    if (offline) ReadLocalCard(AuraLibrary.TopicAnswer(topic));
                }
            }
            finally
            {
                if (online == call)
                {
                    online = null;
                    if (visual == AuraPanelState.Processing) SetState(AuraPanelState.Idle);
                }
            }
        }

        bool Bind(string command, out Func<bool> valid, out Func<bool> action, out string label)
        {
            valid = CommandContextValid;
            action = null;
            label = "";
            if (command == "practice-rotate")
            {
                if (!practiceOnly || !core.HandsI10 ||
                    !core.HandsI10.BindAuraPracticeRotation(out var validPractice, out action)) return false;
                label = "Xác nhận xoay khối hộp";
                valid = () => CommandContextValid() && validPractice();
                return true;
            }
            if (command.StartsWith("organ:", StringComparison.Ordinal))
            {
                if (!lesson || room?.Id != "biology" || !int.TryParse(command.Substring(6), out int organ) ||
                    organ < 6 || organ > 9) return false;
                label = "Xác nhận chọn mô hình " + AuraLibrary.TopicName(organ);
                valid = HandsIdle;
                action = () => AfterClose(() => lesson.AuraExecute("open", organ));
                return true;
            }
            if (command.StartsWith("tool:", StringComparison.Ordinal))
            {
                if (!lesson || room?.Id != "chemistry") return false;
                var name = command.Substring(5);
                label = "Xác nhận chọn " + name + " trong tủ dụng cụ";
                valid = HandsIdle;
                action = () => AfterClose(() => lesson.AuraSelectTool(name));
                return true;
            }
            if (command.StartsWith("room:", StringComparison.Ordinal) || command == "heart")
            {
                string id = command == "heart" ? "biology" : command.Substring(5);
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
                label = "Xác nhận chuyển phòng học";
                action = () =>
                {
                    if (command == "heart" && room?.Id == "biology") return AfterClose(() => lesson && lesson.AuraExecute("open", 5));
                    if (room?.Id == id || (room == null && id == "lobby")) return false;
                    if (command == "heart") core.InitialBiologyOrgan = 1;
                    if (id == "lobby") core.Demos.ExitToLobby();
                    else core.Demos.Enter(core.Demos.Catalog.IndexOf(id));
                    return true;
                };
                return true;
            }

            switch (command)
            {
                case "recenter":
                    if (!core.Fusion) return false;
                    label = "Xác nhận đặt lại hướng nhìn";
                    action = () => { core.Fusion.Recenter(); return true; };
                    break;
                case "tools":
                    if (!lesson || room?.Id != "chemistry") return false;
                    label = "Xác nhận mở tủ dụng cụ hóa học";
                    action = () => AfterClose(lesson.AuraOpenTools);
                    break;
                case "youtube":
                case "browser":
                case "pdf":
                    if (!AuraMedia.TryGet(command, out var url)) return false;
                    label = "Xác nhận mở " + (command == "browser" ? "trình duyệt" : command);
                    valid = () => CommandContextValid() && AuraMedia.TryGet(command, out var current) && current == url;
                    action = () =>
                    {
                        if (openMedia != null) return openMedia(command, url);
                        Application.OpenURL(url);
                        return true;
                    };
                    break;
                case "cast-start":
                case "cast-stop":
                    var relay = I10Classroom.Relay;
                    var home = FindAnyObjectByType<MrHome>();
                    if (relay == null || (command == "cast-start" && !home)) return false;
                    label = command == "cast-stop" ? "Xác nhận dừng trình chiếu" :
                        "Xác nhận mở xem trước · Ghép và phát trên trang Trình chiếu";
                    valid = () => CommandContextValid() && ReferenceEquals(relay, I10Classroom.Relay);
                    action = () =>
                    {
                        if (command == "cast-stop") { relay.Stop(); return true; }
                        if (!relay.Sending && !relay.StartPreview()) return false;
                        AfterClose(() => { home.OpenClassroom(); return true; });
                        return true;
                    };
                    break;
                default:
                    if (!lesson || !model || !AllowedModelAction(command, topic)) return false;
                    var target = model;
                    label = "Xác nhận " + ModelActionLabel(command) + " · " + target.name;
                    valid = ObjectFree;
                    action = () => AfterClose(() =>
                    {
                        if (!target || target != lesson.AuraModel) return false;
                        if (command != "enlarge" && command != "shrink") return lesson.AuraExecute(command, topic);
                        float min = room?.Id == "physics" ? .825f : .55f;
                        float max = room?.Id == "physics" ? 2.7f : 1.8f;
                        float current = target.localScale.x;
                        if (current <= 0 || float.IsNaN(current) || float.IsInfinity(current)) return false;
                        float next = Mathf.Clamp(current * (command == "enlarge" ? 1.2f : 1f/1.2f), min, max);
                        target.localScale *= next / current;
                        return true;
                    });
                    break;
            }
            return true;
        }

        bool AfterClose(Func<bool> action)
        {
            closeCard?.Invoke();
            return action();
        }

        void CloseIfDisplayed()
        {
            if (this && isActiveAndEnabled) closeCard?.Invoke();
        }

        static bool AllowedModelAction(string command, int id) => command switch
        {
            "split" or "join" => id >= 4 && id < 10,
            "play" or "pause" => id == 0 || id == 2 || id == 3,
            "rotate" or "reset" or "enlarge" or "shrink" => id >= 0 && id < 10,
            _ => false
        };

        static string ModelActionLabel(string action) => action switch
        {
            "split" => "tách lớp", "join" => "ghép lại", "rotate" => "xoay", "reset" => "đặt lại",
            "enlarge" => "phóng to", "shrink" => "thu nhỏ", "play" => "phát", _ => "tạm dừng"
        };

        internal void Confirm()
        {
            bool hadRequest = request.Pending;
            bool entering = awaitsRoom;
            awaitsRoom = false;
            var done = request.Confirm(Now);
            RefreshConfirmation();
            if (hadRequest) Trace(done ? (entering ? "room-requested" : "local-executed") : "local-rejected");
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
            if (request.Pending || online != null || keyboard != null || speech?.Listening == true)
                Trace(reason);
            request.Cancel();
            awaitsRoom = false;
            online?.Cancel();
            online = null;
            if (keyboard != null) keyboard.active = false;
            keyboard = null;
            speech?.Cancel();
            stopSavedNarration?.Invoke();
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
        void OnDestroy() => speech?.Dispose();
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
