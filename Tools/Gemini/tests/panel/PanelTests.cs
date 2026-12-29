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
        Check(AndroidJavaObject.LastNarration == status.text && state == AuraPanelState.Speaking,
            "offline answer passes the exact Vietnamese text to the local speech port");
        M3.Actions["Mic"]();
        M3.Actions["Nói với AURA"]();
        Check(AndroidJavaObject.ListenCalls == 1, "mic off prevents recording");
        M3.Actions["Mic"]();
        Check(AndroidJavaObject.ListenCalls == 1, "mic on waits for the user's press");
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
        Check(demo.AuraModel.localScale.x == 1, "explicit confirmation");
        Confirm();
        float virtualScale = demo.AuraModel.localScale.x;
        Check(virtualScale > 1, "correct virtual model without AR anchors");
        core.State.SixDof = true;
        Type("phóng to");
        Confirm();
        Check(demo.AuraModel.localScale.x == virtualScale, "reject world model action in 6DoF without anchors");
        core.State.SixDof = false;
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

        CheckSubjectTiming();
        var pendingRoom = new AuraSubjectTransition();
        Check(pendingRoom.TryQueue("math", 0, null), "queue route before pairing changes");
        AuraBridge.ClearLan();
        Check(!pendingRoom.TryComplete(1, true, true, out _, out _, out _) && !pendingRoom.Pending,
            "a deferred route cannot complete on a new pairing");
        Console.WriteLine("PASS stale pairing/room/lesson/tracking, contextual part and scoped Math/Geography");
        Console.WriteLine("PASS AURA panel: MR-01, CAST, no-AR/6DoF guards, offline voice, room change and LAN re-pair");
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
