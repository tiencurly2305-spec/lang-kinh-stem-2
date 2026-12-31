using System;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using CardboardXR.Demos;
using CardboardXR.UI;
using TMPro;
using UnityEngine;

sealed class PanelTests : HttpMessageHandler
{
    TaskCompletionSource<HttpResponseMessage> response;
    public int Calls { get; private set; }
    public CancellationToken RequestToken { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Check(request.Method == HttpMethod.Post && request.RequestUri.AbsolutePath == "/ask" &&
            request.Content.Headers.ContentType.MediaType == "text/plain" &&
            request.Content.ReadAsStringAsync().GetAwaiter().GetResult() == "Tim",
            "relay sees only the approved topic, never the user's speech or arbitrary question");
        Calls++;
        RequestToken = token;
        response = new TaskCompletionSource<HttpResponseMessage>();
        return response.Task;
    }

    public void Reply(string value) =>
        response.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(value) });

    static void Check(bool valid, string description)
    {
        if (!valid) throw new Exception(description);
    }

    public static void Main()
    {
        Check(AuraWakePolicy.Matches(" AURA ơi! ") && !AuraWakePolicy.Matches("AURA mở YouTube"),
            "a wake phrase cannot carry a software command");
        Check(AuraWakePolicy.AllowStandby(1) && !AuraWakePolicy.AllowStandby(2),
            "Android moderate thermal status disables standby");
        Check(AuraLocalRequest.ParseAction("AURA phóng to")?.Kind == AuraActionKind.ScaleUp &&
            AuraLocalRequest.ParseAction("mở thư viện")?.Kind == AuraActionKind.Library &&
            AuraLocalRequest.ParseAction("chọn mô hình phổi")?.Index == 6 &&
            AuraLocalRequest.ParseAction("chạy mã tùy ý") == null,
            "closed typed action set for voice and keyboard");
        var core = CoreServices.Instance;
        var demo = core.Demos.active;
        var panel = new RectTransform();
        var status = new TMP_Text();
        var relay = new MockRelay();
        I10Classroom.Relay = relay;
        var state = AuraPanelState.Idle;
        var mediaCalls = 0;
        var externalRoom = "AURA";
        string openedRoom = null;
        int closes = 0;
        CoreServices.Instance = null; // Gemini's binder can attach before CoreServices.Awake.
        AuraConsole.Attach(panel, status, 0, closeCard: () => closes++, subject: "Tim",
            allowOnline: true, showState: value => state = value,
            openMedia: (type, url) =>
            {
                Check(type == "youtube" && url == "https://www.youtube.com/", "approved media mapping");
                mediaCalls++;
                return false; // MR-01 owner declines opening.
            }, openRoom: id =>
            {
                if (id != "math") return false;
                openedRoom = id;
                return true;
            }, externalScope: () => externalRoom);
        CoreServices.Instance = core;
        var console = panel.GetComponent<AuraConsole>();
        var update = typeof(AuraConsole).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);

        void Tick() => update.Invoke(console, null);
        void Type(string text)
        {
            M3.Actions["Nhập câu"]();
            TouchScreenKeyboard.Latest.text = text;
            TouchScreenKeyboard.Latest.status = TouchScreenKeyboard.Status.Done;
            Tick();
        }
        void Confirm() => M3.Actions["Xác nhận"]();

#if STUB_JNI
        void Hear(string transcript)
        {
            M3.Actions["Nói với AURA"]();
            AndroidJavaObject.Packet = "0\n" + transcript;
            Tick();
        }

        Check(AndroidJavaObject.ListenCalls == 0, "warm mic without capture");
        M3.Actions["Nói với AURA"]();
        Check(UnityEngine.Android.Permission.Requests == 1 && AndroidJavaObject.ListenCalls == 0,
            "permission required before listening");
        UnityEngine.Android.Permission.Granted = true;
        M3.Actions["Nói với AURA"]();
        Check(AndroidJavaObject.ListenCalls == 1 && state == AuraPanelState.Listening, "press to talk");
        core.HandsI10.AuraHandsSeen = 0;
        demo.AuraFocus = "changed";
        Tick();
        AndroidJavaObject.Packet = "0\nxem lời giải";
        Tick();
        Check(status.text == AuraLibrary.TopicAnswer(5), "spoken local answer survives hand/focus change");
        Check(AndroidJavaObject.LastNarration == status.text && state == AuraPanelState.Processing,
            "the exact Vietnamese answer is queued without a speaking indicator");
        Tick();
        Check(state == AuraPanelState.Processing, "TTS waiting for onStart stays processing");
        AndroidJavaObject.PlaybackState = 2;
        Time.realtimeSinceStartupAsDouble += .125;
        Tick();
        Check(state == AuraPanelState.Speaking, "onStart activates speaking");
        AndroidJavaObject.PlaybackState = 3;
        Time.realtimeSinceStartupAsDouble += .125;
        Tick();
        Check(state == AuraPanelState.Idle, "onDone clears speaking");
        AndroidJavaObject.PlaybackState = 1;
        M3.Actions["Mic"]();
        M3.Actions["Nói với AURA"]();
        Check(AndroidJavaObject.ListenCalls == 1, "mic off prevents recording");
        M3.Actions["Mic"]();
        Check(AndroidJavaObject.ListenCalls == 1, "mic on waits for the user's press");
        Hear("xem lời giải");
        Check(state == AuraPanelState.Processing, "second sentence queued");
        AuraBridge.ClearLan();
        Tick();
        Check(state == AuraPanelState.Idle && status.text.Contains("phiên"), "queued TTS is cancelled on LAN re-pair");
#endif
        Check(AuraWakePolicy.TryWake("Xin chào trợ lý mở phòng Sinh học", out var wake) &&
            AuraLocalRequest.ParseAction(wake)?.Name=="biology", "wake plus proposal");
        foreach (string name in new[]{"a u ra ơi", "âu ra ơi", "xin chào aura", "aura ơi", "a u ra"})
            Check(AuraWakePolicy.TryWake(name + " mở phòng toán",out var math) &&
                AuraLocalRequest.ParseAction(math)?.Name=="math", "explicit name form");
        foreach (string call in new[]{"Trợ lý ơi, mở phòng toán!", "Xin chào trợ lý ơi,mở phòng toán.",
            "Âu ra ơi, mở phòng toán", "Này AURA ơi, mở phòng toán", "A U RA ơi, mở phòng toán"})
            Check(AuraWakePolicy.TryWake(call,out var afterComma) &&
                AuraLocalRequest.ParseAction(afterComma)?.Name=="math", "punctuated name");
        Check(AuraWakePolicy.TryWake("Xin chào AURA ơi!", out var empty) && empty=="", "bare wake");
        foreach (string invalid in new[] {"trợ lý ơi,xác nhận!", "AURA ơi, tôi xác nhận.", "auraơi mở phòng toán",
            "AURA ơi, dừng.", "aura123", "Này Aura ơi, hủy lệnh!", "thu hà ơi", "các quốc gia ơi"})
            Check(!AuraWakePolicy.TryWake(invalid,out var rejected) && rejected=="", "no standby confirmation or substring");
        foreach (string bad in new[] {"ông già mở phòng toán", "quốc hội ơi", "quốc gia ơi", "xin chào ồ ạt",
            "âu ra ơi tôi xác nhận", "a u ra ơi hủy lệnh", "AURA xác nhận", "bạn nói aura ơi", "xxaura mở phòng toán", "aura ơi hủy"})
            Check(!AuraWakePolicy.TryWake(bad, out _), "reject unintended wake");
        var pending = new AuraLocalRequest();
        int calls = 0;
        pending.Offer(1, () => true, () => ++calls == 1, spoken:true);
        Check(pending.Confirm(5000) && !pending.Confirm(5000) && calls==1, "voice time and one shot");
        pending.Offer(1, () => true, () => ++calls > 1, spoken:true);
        Check(!pending.Confirm(8002) && calls==1, "voice expiry");
        var commands = System.IO.File.ReadAllLines("Tools/Gemini/v26/commands.txt");
        Check(commands.Length==30, "fixture length");
        Check(AuraLocalRequest.ParseAction("mở tài liệu giúp tôi")?.Name=="pdf" &&
            AuraLocalRequest.ParseAction("mở video giúp tôi")?.Name=="youtube" &&
            AuraLocalRequest.ParseAction("đừng mở phòng toán giúp tôi")==null &&
            AuraLocalRequest.ParseAction("chọn mô hình giúp tôi")==null, "polite strict boundaries");
        foreach (var command in commands)
            Check(AuraLocalRequest.ParseAction(command).HasValue, "typed proposal " + command);
        Type("luyện tiếng Anh");
        Check(status.text.StartsWith("The heart"), "lesson one");
        Type("trái tim bơm máu");
        Check(status.text.Contains("Đúng"), "meaning accepted");
        Type("câu tiếp theo");
        Check(status.text.StartsWith("Water"), "lesson two");
        Type("dịch");
        Check(status.text.Contains("đóng băng"), "local translation");
        Type("luyện phát âm");
        Type("the heart pumps blood");
        Check(status.text.Contains("nhận đúng"), "recognition only");
        Type("next");
        Check(status.text.StartsWith("Water"), "English next");
        Type("stop");
        Check(status.text.Contains("1 trong 1"), "session ends");
        Type("luyện tiếng Anh");
        AuraBridge.ClearLan();
        Type("câu tiếp theo");
        Check(!status.text.StartsWith("Water"), "no replay across pairing");
        Type("mình đang học gì");
        Check(status.text.Contains("Tim"), "lesson grounded answer");
        Check(relay.started==0 && relay.stopped==0, "no CAST side effect");
        Console.WriteLine("PASS 30 typed routes, wake guards, bilingual panel and lesson context");
#if STUB_JNI
        AndroidJavaObject.ModelEnabled=true;
        Hear("vì sao tim co bóp");
        Check(state==AuraPanelState.Processing,"answer queued");
        AndroidJavaObject.Packet="0\nmở phòng toán";
        Tick();
        Check(status.text.StartsWith("Thẻ học liệu") && openedRoom==null, "model cannot propose commands");
        Hear("vì sao tim co bóp");
        AndroidJavaObject.Packet="0\nTim hoạt động như một máy bơm.";
        Tick();
        Check(status.text.Contains("Qwen") && AndroidJavaObject.LastNarration.StartsWith("Tim"),"answer to voice");
        Hear("vì sao tim co bóp");
        AuraBridge.ClearLan();
        Tick();
        Check(status.text.Contains("hủy"), "stale answer dropped");
        Hear("vì sao tim co bóp");
        Time.realtimeSinceStartupAsDouble += 8.01;
        Tick();
        Check(status.text.StartsWith("Thẻ học liệu"),"absolute deadline");
        AndroidJavaObject.ModelEnabled=false;
#endif
        Type("mở phòng toán");
        externalRoom = "changed";
        Tick();
        externalRoom = "AURA";
        Confirm();
        Check(openedRoom == null, "stale MR-01 screen");
        Type("mở phòng toán");
        Confirm();
        Check(openedRoom == "math" && closes == 1 && MrHome.RequestedSubject == null, "validated owner route");
        Type("AURA mở phòng địa lý");
        Confirm();
        Check(MrHome.RequestedSubject == "geography" && closes == 1, "queued fallback keeps the lesson surface");
        Confirm();
        Check(closes == 1, "no second close on a repeated confirmation");
        MrHome.SubjectPresented();
        Check(closes == 2, "authored source panel closes after the destination is presented");
        Check(AuraLibrary.TryGeneral("kinh tuyến là gì", out _, "geography") &&
            !AuraLibrary.TryGeneral("kinh tuyến là gì", out _, "math"), "two local study subjects");
        core.Fusion.WorldAnchorsAvailable = false;
        core.State.SixDof = false;
#if STUB_JNI
        Hear("AURA phóng to");
#else
        Type("phóng to");
#endif
        Check(status.text.Contains("6DoF"), "missing tracking has a specific explanation");
        Confirm();
        Check(demo.AuraModel.localScale.x == 1, "3DoF cannot change a spatial object");
        core.State.SixDof = true;
        Type("phóng to");
        Confirm();
        Check(demo.AuraModel.localScale.x == 1, "reject 6DoF without a matching anchor");
        core.Fusion.WorldAnchorsAvailable = true;
        var anchor = demo.AuraModel.gameObject.AddComponent<UnityEngine.XR.ARFoundation.ARAnchor>();
        anchor.trackingState = UnityEngine.XR.ARSubsystems.TrackingState.Tracking;
        Type("phóng to");
        Check(demo.AuraModel.localScale.x == 1, "explicit confirmation");
        Confirm();
        float anchoredScale = demo.AuraModel.localScale.x;
        Type("phóng to");
        core.HandsI10.AuraObjectBusy = true;
        Tick();
        core.HandsI10.AuraObjectBusy = false;
        Confirm();
        Check(demo.AuraModel.localScale.x == anchoredScale, "grip released before confirmation still invalidates pending command");
        Check(anchoredScale > 1, "scale only the correctly anchored model");
        Type("phóng to");
        anchor.trackingState = UnityEngine.XR.ARSubsystems.TrackingState.Limited;
        Tick();
        anchor.trackingState = UnityEngine.XR.ARSubsystems.TrackingState.Tracking;
        Confirm();
        Check(demo.AuraModel.localScale.x == anchoredScale, "cannot replay after anchor tracking loss");
        Type("xoay");
        demo.AuraFocus = "right";
        Tick();
        demo.AuraFocus = "left";
        Confirm();
        Check(demo.ops == 0, "stale focus");
        M3.Actions["Nhập câu"]();
        demo.AuraFocus = "right";
        Tick();
        demo.AuraFocus = "left";
        TouchScreenKeyboard.Latest.text = "xoay";
        TouchScreenKeyboard.Latest.status = TouchScreenKeyboard.Status.Done;
        Tick();
        Confirm();
        Check(demo.ops == 0, "ABA before model command parsed");
        int leases = core.HandsI10.MutationCount;
        Check(leases > 0, "the confirmed scale command acquired the H09 lease");
        Type("xoay");
        core.HandsI10.AuraObjectBusy = true;
        Confirm();
        core.HandsI10.AuraObjectBusy = false;
        Confirm();
        Check(demo.ops == 0 && core.HandsI10.MutationCount == leases,
            "an H09 grab before confirmation must veto the action without deferred execution");
        Type("bắt đầu cast");
        Confirm();
        Check(relay.started == 1, "open preview");
        Type("dừng cast");
        Confirm();
        Check(relay.stopped == 1, "stop preview");

#if STUB_JNI
        Hear("AURA mở YouTube");
#else
        Type("mở youtube");
#endif
        Confirm();
        Check(mediaCalls == 1 && Application.lastUrl == null, "respect MR-01 media gate");

        Type("mở youtube");
        AuraBridge.ClearLan();
        Confirm();
        Check(mediaCalls == 1, "a proposal cannot execute after LAN pairing changes");

        core.HandsI10.AuraHandsSeen = 1;
        Type("xoay");
        core.HandsI10.AuraHandsSeen = 0;
        Tick();
        core.HandsI10.AuraHandsSeen = 1;
        Confirm();
        Check(demo.ops == 0, "a proposal cannot survive tracking loss and reacquisition");
        core.HandsI10.AuraHandsSeen = 0;

        Type("mở youtube");
        demo.AuraContextRevision += 2;
        Confirm();
        Check(mediaCalls == 1, "a split then rejoin invalidates a proposal even when its topic is unchanged");
        Type("mở youtube");
        var biology = core.Demos.Current;
        core.Demos.Current = new DemoCatalog.Entry { Id = "chemistry" };
        Confirm();
        Check(mediaCalls == 1, "a proposal must not run in another room");
        core.Demos.Current = biology;

        using var http = new PanelTests();
        var binding = BindingFlags.NonPublic | BindingFlags.Static;
        void Inject(string field, object value) => typeof(AuraBridge).GetField(field, binding).SetValue(null, value);
        Inject("client", new HttpClient(http));
        Inject("endpoint", new Uri("https://test.invalid:8788/ask"));
        Inject("session", "fixture");
        console.RequestSupplement();
        console.RequestSupplement();
        Check(http.Calls == 1 && state == AuraPanelState.Processing, "single in-flight request and MR-01 state");
        demo.AuraFocus = "right";
        core.HandsI10.AuraHandsSeen = 0;
        Tick();
        Check(!http.RequestToken.IsCancellationRequested, "supplement survives unrelated focus and hand loss");
        demo.AuraTopic = 6;
        Tick();
        Check(http.RequestToken.IsCancellationRequested && status.text.StartsWith("Đã hủy", StringComparison.Ordinal),
            "cancel on lesson change and clear waiting state");
        http.Reply("old");
        Check(status.text != "old", "discard cancelled reply");
        demo.AuraTopic = 5;
        console.RequestSupplement();
        Check(http.Calls == 2, "retry after cancellation");
        http.Reply("current");
        Check(SpinWait.SpinUntil(() => status.text == "current", 2000), "show current reply");

        console.RequestSupplement();
        Type("xem lời giải");
        Check(http.Calls == 3 && http.RequestToken.IsCancellationRequested, "local input cancels online reply");
        var localCard = status.text;
        http.Reply("old");
        Check(status.text == localCard && status.text != "old", "keep local card");
        AuraBridge.ClearLan();

        using var oldPair = new PanelTests();
        using var newPair = new PanelTests();
        using var oldClient = new HttpClient(oldPair, disposeHandler: false);
        using var newClient = new HttpClient(newPair, disposeHandler: false);
        Inject("endpoint", new Uri("https://test.invalid:8788/ask"));
        Inject("client", oldClient);
        Inject("session", "fixture-old");
        var previous = AuraBridge.Ask("Tim", CancellationToken.None, localCard);
        Check(oldPair.Calls == 1, "old pairing issued a request");
        // Force completion after pairing has moved on, even if cancellation is late.
        Inject("client", newClient);
        Inject("session", "fixture-new");
        oldPair.Reply("old pairing reply");
        var superseded = previous.GetAwaiter().GetResult();
        Check(superseded.Contains(localCard) && !superseded.Contains("old pairing reply") &&
            superseded.Contains("Phiên AURA đã đổi"), "superseded pairing must only return the offline card");
        var fresh = AuraBridge.Ask("Tim", CancellationToken.None, localCard);
        Check(newPair.Calls == 1, "current pairing issued a request");
        newPair.Reply("current pairing reply");
        Check(fresh.GetAwaiter().GetResult() == "current pairing reply", "current pairing still works");
        AuraBridge.ClearLan();
        var practicePanel = new RectTransform();
        AuraConsole.Attach(practicePanel, status, 0, practiceOnly: true);
        console = practicePanel.GetComponent<AuraConsole>();
        core.HandsI10.PracticeAvailable = true;
        Type("xoay khối hộp");
        core.HandsI10.PracticeAvailable = false;
        Tick();
        core.HandsI10.PracticeAvailable = true;
        Confirm();
        Check(core.HandsI10.PracticeRotations == 0, "old practice target");
        Type("xoay khối hộp");
        Confirm();
        Confirm();
        Check(core.HandsI10.PracticeRotations == 1, "one real host callback for L10");
        Type("mở phòng vật lý");
        Confirm();
        Check(core.Demos.Current.Id == "biology", "L10 scope");

        var lobbyPanel = new RectTransform();
        core.Demos.Current = null;
        core.Demos.active = null;
        AuraConsole.Attach(lobbyPanel, status, 0);
        console = lobbyPanel.GetComponent<AuraConsole>();
        var played = "";
        var stops = 0;
        console.BindSavedNarration(message => { played = message; return true; }, () => true, () => stops++);
        Type("AURA giải thích trái tim");
        Check(status.text.StartsWith("Tâm thất trái", StringComparison.Ordinal) && status.text == played,
            "exact offline answer and saved voice from lobby");
        int stopsBeforeRoom = stops;
        core.Demos.Current = new DemoCatalog.Entry { Id = "physics" };
        Tick();
        Check(stops > stopsBeforeRoom && status.text.StartsWith("Đã dừng đọc", StringComparison.Ordinal),
            "an offline narration stops after leaving its captured room");
        core.Demos.Current = null;
        Type("giải thích");
        Check(status.text.Contains("Chưa có"), "ambiguous answer from lobby");
        Type("AURA mở phòng Hóa học");
        Confirm();
        Check(core.Demos.Current.Id == "chemistry" && status.text == "Đang mở phòng học…" && stops > 0,
            "spoken prefix, local room request, and playback stop without premature completion");
        Type("AURA mở phòng vật lý");
        Confirm();
        Check(core.Demos.Current.Id == "physics", "Physics keeps the existing scene route");
        Type("AURA mở phòng sinh học");
        Confirm();
        Check(core.Demos.Current.Id == "biology", "Biology keeps the existing scene route");
        var partPanel = new RectTransform();
        var atrium = new AuraCards.Card("Tim · Bản nháp", "Máu về đâu?", "Về tâm nhĩ trái.", topicContext: "Tim");
        core.Demos.active = demo;
        AuraConsole.Attach(partPanel, status, 0, subject: atrium.TopicContext, lessonCard: atrium);
        console = partPanel.GetComponent<AuraConsole>();
        Type("AURA xem lời giải");
        Check(status.text == atrium.Answer, "the displayed part's card answered instead of the generic organ");
        Type("AURA máu về đâu?");
        Check(status.text == atrium.Answer, "the displayed part's exact question resolves offline");
        Type("đọc lại câu trả lời");
        Check(status.text == atrium.Answer, "the follow-up repeats the current card offline");
        demo.AuraContextRevision++;
        Type("đọc lại câu trả lời");
        Check(!status.text.Contains(atrium.Answer), "the previous answer cannot cross a changed lesson context");

        var subjectPanel = new RectTransform();
        var studyRoom = "math";
        core.Demos.active = null;
        core.Demos.Current = null;
        AuraConsole.Attach(subjectPanel, status, 0, resolveStudyRoom: () => studyRoom);
        console = subjectPanel.GetComponent<AuraConsole>();
        Type("kinh tuyến là gì");
        Check(status.text.Contains("Chưa có"), "math context blocks an unrelated geography answer");
        studyRoom = "geography";
        Type("kinh tuyến là gì");
        Check(!status.text.Contains("Chưa có"), "geography context now answers the question");

        var preview = new RectTransform();
        CoreServices.Instance = null;
        AuraConsole.Attach(preview, status, 0);
        var previewConsole = preview.GetComponent<AuraConsole>();
        string previewClip = null;
        previewConsole.BindSavedNarration(text => { previewClip = text; return true; }, () => true, () => { });
        previewConsole.ReadLocalCard(AuraLibrary.TopicAnswer(5));
        Check(previewClip == AuraLibrary.TopicAnswer(5), "a standalone lesson card plays its packaged clip");
        CoreServices.Instance = core;

        var probeHost = new GameObject();
        var probe = probeHost.AddComponent<AuraSpeakerProbe>();
        probe.Bind(status);
        var probeUpdate = typeof(AuraSpeakerProbe).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        void ProbeTick()
        {
            Time.unscaledTime += .125f;
            probeUpdate.Invoke(probe, null);
        }

        AudioListener.pause = true;
        probe.TrySpeaker();
        Check(!AuraSpeakerProbe.Busy && status.text.Contains("Loa đang tắt"), "speaker probe reports Unity mute");
        AudioListener.pause = false;
        probe.TrySpeaker();
        ProbeTick();
        var probeSource = probeHost.GetComponent<AudioSource>();
        Check(AuraSpeakerProbe.Busy && probeSource.isPlaying && !probeSource.playOnAwake && probeSource.spatialBlend == 0,
            "independent mono test-tone path starts the Unity source");
        probeSource.Stop();
        ProbeTick();
        Check(status.text.Contains("phát xong") && !AuraSpeakerProbe.Busy, "tone finishes and yields the audio lane");
        probe.TryClip();
        Check(status.text.Contains("Thiếu clip"), "missing known clip reported separately");
        Resources.FixtureClip = new AudioClip();
        probe.TryClip();
        ProbeTick();
        Check(probeSource.clip == Resources.FixtureClip && Resources.LastClipKey.StartsWith("AURA/Voice/") &&
            status.text.Contains("Clip ngoại tuyến"), "known bundled clip path bypasses TTS");
        AuraSpeakerProbe.StopActive();
        Resources.FixtureClip = null;
#if STUB_JNI
        AndroidJavaObject.PlaybackState = 1;
        probe.TryTts();
        ProbeTick();
        Check(AuraSpeakerProbe.Busy && status.text.Contains("Đang chờ") && !probeSource.isPlaying,
            "novel sentence queues only on the TTS path");
        AndroidJavaObject.PlaybackState = 5;
        ProbeTick();
        Check(!AuraSpeakerProbe.Busy && status.text.Contains("Thiếu giọng tiếng Việt ngoại tuyến"),
            "probe reports unavailable Vietnamese voice");
        AndroidJavaObject.MediaVolume = 0;
        probe.TryTts();
        Check(!AuraSpeakerProbe.Busy && status.text.Contains("media Android"), "zero Android media volume reported");
        AndroidJavaObject.MediaVolume = 5;
#else
        probe.TryTts();
        Check(!AuraSpeakerProbe.Busy && status.text.Contains("JNI"), "desktop stub has no Android bridge");
#endif
        Console.WriteLine("PASS three independent speaker probe routes via Unity/JNI stubs");

        CheckSubjectTiming();
        var pendingRoom = new AuraSubjectTransition();
        Check(pendingRoom.TryQueue("math", 0, null), "queue route before pairing changes");
        AuraBridge.ClearLan();
        Check(!pendingRoom.TryComplete(1, true, true, out _, out _, out _) && !pendingRoom.Pending,
            "a deferred route cannot complete on a new pairing");
        Console.WriteLine("PASS stale pairing/room/lesson/tracking, contextual part and scoped Math/Geography");
        Console.WriteLine("PASS AURA panel: MR-01, CAST, tracked-model/anchor guards, offline voice, room change and LAN re-pair");
    }

    static void CheckSubjectTiming()
    {
        var room = new AuraSubjectTransition();
        int presented = 0;
        Check(!room.TryQueue("unknown", 0, null) && room.TryQueue("geography", 100, () => presented++),
            "only known subjects may queue");
        Check(!room.TryQueue("math", 101, null), "another confirm cannot replace a queued route");
        Check(!room.TryComplete(200, false, true, out _, out _, out _), "wait until the lobby loads");
        Check(!room.TryComplete(300, true, false, out _, out _, out _) && room.Pending, "ready while app is unfocused");
        Check(room.TryComplete(400, true, true, out var subject, out var late, out var presentation)
            && subject == "geography" && !late && presented == 0,
            "consume once on focus return");
        presentation();
        Check(presented == 1 && !room.TryComplete(401, true, true, out _, out _, out _), "no repeated transition");
        Check(room.TryQueue("math", 1000, null) && !room.TryComplete(18000, false, true, out _, out _, out _), "slow lobby");
        Check(room.TryComplete(18001, true, true, out subject, out late, out _) && subject == "math" && late,
            "slow transition requests the visible retry fallback");
        Check(room.TryQueue("geography", 19000, () => presented++), "can recover and retry after timeout");
        room.Cancel();
        Check(!room.TryComplete(19100, true, true, out _, out _, out presentation) && presentation == null,
            "manual lesson change cancels old intent");
    }
}
