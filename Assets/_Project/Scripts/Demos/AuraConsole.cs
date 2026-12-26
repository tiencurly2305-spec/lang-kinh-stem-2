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
        int handsSeen;
        bool sixDof;
        TMP_Text status;
        M3Button confirm;
        Action closeCard;
        CancellationTokenSource online;
        AuraSpeechPort speech;
        TouchScreenKeyboard keyboard;
        string subject;
        bool allowOnline, practiceOnly, publishState;
        Action<AuraPanelState> showState;
        Func<string, string, bool> openMedia;
        AuraPanelState visual;
        long nextSpeechCheck;

        static long Now => (long)(Time.realtimeSinceStartupAsDouble * 1000);

        internal static void Attach(RectTransform panel, TMP_Text output, float y,
            Action closeCard = null, string subject = null, bool allowOnline = false,
            float center = 0, float buttonWidth = 122, bool practiceOnly = false,
            Action<AuraPanelState> showState = null, Func<string, string, bool> openMedia = null)
        {
            var console = panel.gameObject.AddComponent<AuraConsole>();
            console.core = CoreServices.Instance;
            console.closeCard = closeCard;
            console.subject = subject;
            console.allowOnline = allowOnline;
            console.practiceOnly = practiceOnly;
            console.showState = showState;
            console.openMedia = openMedia;
            console.SetState(AuraPanelState.Idle);
            console.status = output;
            M3Button Button(string label, float x, UnityEngine.Events.UnityAction action) =>
                M3.Button(label, panel, label, M3Button.Variant.Tonal, new Vector2(center + x * buttonWidth / 122, y), action, width: buttonWidth, height: 38);
            Button("Nói với AURA", -190, console.Listen);
            Button("Nhập câu", -63, console.OpenKeyboard);
            console.confirm = Button("Xác nhận", 63, console.Confirm);
            Button("Hủy lệnh", 190, console.CancelFromPanel);
            console.confirm.Interactable = false;
        }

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
            topic = lesson ? lesson.AuraTopic : AuraLibrary.TopicId(subject);
            if (subject != null && AuraLibrary.TopicId(subject) != topic) return false;
            model = lesson ? lesson.AuraModel : null;
            modelParent = model ? model.parent : null;
            focus = lesson ? lesson.AuraFocus : null;
            sixDof = core.State.SixDof;
            handSession = core.HandsI10 ? core.HandsI10.AuraHandSession : null;
            handsSeen = core.HandsI10 ? core.HandsI10.AuraHandsSeen : 0;
            return true;
        }

        bool CanInteract(bool typing = false) => core && core.Demos && core.Demos.AuraReady &&
            (Application.isFocused || typing) && !(core.Settings && core.Settings.IsOpen) && isActiveAndEnabled;

        bool StillCurrent() => StillCurrent(false);

        bool StillCurrent(bool typing)
        {
            if (!CanInteract(typing) || core.Demos.Current != room) return false;
            var current = core.Demos.CurrentAuraDemo();
            if (!ReferenceEquals(lesson, current)) return false;
            if (!current) return true;
            if (current.AuraTopic != topic || current.AuraFocus != focus ||
                !ReferenceEquals(current.AuraModel, model)) return false;
            return ReferenceEquals(model, null) || (model && ReferenceEquals(model.parent, modelParent));
        }

        bool HandContextUnchanged() => core.State.SixDof == sixDof &&
            (!sixDof || core.Fusion.WorldAnchorsAvailable) &&
            (!core.HandsI10 || (core.HandsI10.AuraHandSession == handSession && core.HandsI10.AuraHandsSeen == handsSeen));

        bool ObjectFree() => StillCurrent() && model && model.gameObject.activeInHierarchy &&
            HandContextUnchanged() && !(core.HandsI10 && core.HandsI10.AuraObjectBusy) &&
            !(core.HandRig && core.HandRig.ReadIsPerformed());

        void Listen()
        {
            Cancel();
            if (!Capture()) return;
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
            {
                status.text = "Cấp quyền micro, sau đó nhấn Nói với AURA lần nữa.";
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
                return;
            }
#endif
            speech ??= new AuraSpeechPort();
            bool started = speech.Listen(default, Now);
            status.text = started ? "Đang nghe tiếng Việt…" : "Có thể nhập câu hoặc dùng thẻ có sẵn.";
            SetState(started ? AuraPanelState.Listening : AuraPanelState.Offline);
        }

        void OpenKeyboard()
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

        void Update()
        {
            bool wasPending = request.Pending;
            request.Observe(Now);
            if (wasPending && !request.Pending) status.text = "Yêu cầu đã hết hạn hoặc ngữ cảnh đã đổi.";
            if (confirm.Interactable != request.Pending) confirm.Interactable = request.Pending;
            if (online != null && !StillCurrent())
            {
                Cancel();
                status.text = "Đã hủy vì bài hoặc đối tượng thay đổi.";
                return;
            }
            if (keyboard != null && !StillCurrent(typing: true)) { Cancel(); return; }
            if (keyboard != null && keyboard.status != TouchScreenKeyboard.Status.Visible && Application.isFocused)
            {
                var text = keyboard.status == TouchScreenKeyboard.Status.Done ? keyboard.text : null;
                keyboard = null;
                if (!string.IsNullOrWhiteSpace(text)) Route(text);
            }
            if (visual == AuraPanelState.Speaking && Now >= nextSpeechCheck)
            {
                nextSpeechCheck = Now + 100;
                if (speech?.Narrating() != true) SetState(AuraPanelState.Idle);
            }
            if (speech?.Listening != true) return;
            if (!StillCurrent() || (model && !HandContextUnchanged())) { Cancel(); return; }
            if (speech.PollText(default, Now, out var spoken, out _)) Route(spoken);
            else if (!speech.Listening)
            {
                status.text = "Chưa nhận được câu rõ. Thử lại hoặc nhập câu.";
                SetState(AuraPanelState.Idle);
            }
        }

        void Route(string text)
        {
            if (!StillCurrent()) return;
            SetState(AuraPanelState.Idle);
            var command = AuraLocalRequest.Parse(text);
            if (practiceOnly && command != "practice-rotate")
            {
                status.text = "Hãy nói hoặc nhập: xoay khối hộp.";
                return;
            }
            if (command != null)
            {
                if (Bind(command, out var valid, out var run, out var label))
                {
                    request.Offer(Now, valid, run);
                    status.text = request.Pending ? label : "Thao tác hiện chưa sẵn sàng.";
                    confirm.Interactable = request.Pending;
                }
                else status.text = "Thao tác này chưa sẵn sàng trong phòng hiện tại.";
                return;
            }
            if (Library.Value.TryAnswer(topic, text, out var message) ||
                (topic < 0 && AuraLibrary.TryGeneral(text, out message)))
            {
                status.text = message;
                speech ??= new AuraSpeechPort();
                if (speech.ReadCard(message))
                {
                    nextSpeechCheck = Now + 250;
                    SetState(AuraPanelState.Speaking);
                }
            }
            else if (AuraVoice.Utterance(text).TrimEnd('.', '?') == "hỏi thêm" && allowOnline && AuraLibrary.TopicName(topic) != null)
            {
                _ = AskSupplement();
            }
            else status.text = "Chưa có câu trả lời cục bộ. Có thể xem thẻ của bài hoặc chọn Hỏi thêm.";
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
            status.text = "Đang hỏi thêm theo chủ đề bài học…";
            SetState(AuraPanelState.Processing);
            try
            {
                var reply = await AuraBridge.Ask(AuraLibrary.TopicName(topic), call.Token);
                if (this && online == call && !call.IsCancellationRequested && StillCurrent())
                {
                    status.text = reply;
                    SetState(!AuraBridge.LanEnabled || reply.StartsWith("Thẻ học liệu ngoại tuyến", StringComparison.Ordinal)
                        ? AuraPanelState.Offline : AuraPanelState.Idle);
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
            valid = StillCurrent;
            action = null;
            label = "";
            if (command == "practice-rotate")
            {
                if (!practiceOnly || !core.HandsI10 ||
                    !core.HandsI10.BindAuraPracticeRotation(out var validPractice, out action)) return false;
                label = "Xác nhận xoay khối hộp";
                valid = () => StillCurrent() && validPractice();
                return true;
            }
            if (command.StartsWith("room:", StringComparison.Ordinal) || command == "heart")
            {
                string id = command == "heart" ? "biology" : command.Substring(5);
                if (id != "lobby" && !core.Demos.Catalog.TryGet(core.Demos.Catalog.IndexOf(id), out _)) return false;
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
                    valid = () => StillCurrent() && AuraMedia.TryGet(command, out var current) && current == url;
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
                    valid = () => StillCurrent() && ReferenceEquals(relay, I10Classroom.Relay);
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

        void Confirm()
        {
            var done = request.Confirm(Now);
            if (status && isActiveAndEnabled) status.text = done ? "Đã gửi thao tác." : "Thao tác đã hết hạn hoặc bị từ chối.";
        }

        void CancelFromPanel()
        {
            Cancel();
            status.text = "Đã hủy yêu cầu.";
        }

        void Cancel()
        {
            request.Cancel();
            online?.Cancel();
            online = null;
            if (keyboard != null) keyboard.active = false;
            keyboard = null;
            speech?.Cancel();
            if (confirm) confirm.Interactable = false;
            SetState(AuraPanelState.Idle);
        }

        internal static void CancelIn(RectTransform panel) => panel.GetComponent<AuraConsole>()?.Cancel();

        void OnApplicationFocus(bool focused) { if (!focused && keyboard == null) Cancel(); }
        void OnApplicationPause(bool paused) { if (paused) Cancel(); }
        void OnDisable() => Cancel();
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
