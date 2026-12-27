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
        CoreServices.Instance = null; // Gemini's binder can attach before CoreServices.Awake.
        AuraConsole.Attach(panel, status, 0, subject: "Tim", allowOnline: true, showState: value => state = value,
            openMedia: (type, url) =>
            {
                Check(type == "youtube" && url == "https://www.youtube.com/", "approved media mapping");
                mediaCalls++;
                return false; // MR-01 owner declines opening.
            }, openRoom: id => { openedRoom = id; return true; }, externalScope: () => externalRoom);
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
        Check(openedRoom == "math", "validated owner route");
        Check(AuraLibrary.TryGeneral("kinh tuyến là gì", out _, "geography") &&
            !AuraLibrary.TryGeneral("kinh tuyến là gì", out _, "math"), "two local study subjects");
        Type("phóng to");
        Check(demo.AuraModel.localScale.x == 1, "explicit confirmation");
        Confirm();
        Check(demo.AuraModel.localScale.x > 1, "correct model");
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
        Type("bắt đầu cast");
        Confirm();
        Check(relay.started == 1, "open preview");
        Type("dừng cast");
        Confirm();
        Check(relay.stopped == 1, "stop preview");

        Type("mở youtube");
        Confirm();
        Check(mediaCalls == 1 && Application.lastUrl == null, "respect MR-01 media gate");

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
        Type("giải thích");
        Check(status.text.Contains("Chưa có"), "ambiguous answer from lobby");
        Type("AURA mở phòng Hóa học");
        Confirm();
        Check(core.Demos.Current.Id == "chemistry" && status.text == "Đang mở phòng học…" && stops > 0,
            "spoken prefix, local room request, and playback stop without premature completion");

        core.Demos.DelayExit = true;
        Type("AURA mở phòng địa lý");
        Confirm();
        var opening = MonoBehaviour.PendingCoroutine;
        Check(opening != null && core.Demos.Current.Id == "chemistry" && MrHome.LastGallery == null,
            "wait for lesson to unload before showing the geography model");
        core.Demos.FinishExit();
        Check(!opening.MoveNext() && MrHome.LastGallery.ScopeId == "geography" && MrHome.LastGallery.VisualRoot,
            "destination contains real gallery hook with geography CAST scope");
        M3.Actions["Học liệu AURA"]();
        Check(MrHome.LastStudyRoom == "geography", "geography offline learning still reachable");
        Type("AURA mở phòng toán");
        Confirm();
        Check(MrHome.LastGallery.ScopeId == "math" && MrHome.LastGallery.VisualRoot, "Oxyz gallery from lobby");
        I13Prefab.MathAvailable = false;
        Type("AURA mở phòng toán");
        Confirm();
        Check(MrHome.LastStudyRoom == "math", "retain offline text fallback when Oxyz is unavailable");
        console.RequestHeartLesson();
        Check(core.Demos.Current == null, "heart shortcut requires confirmation");
        Confirm();
        Check(core.Demos.Current.Id == "biology" && core.InitialBiologyOrgan == 1, "heart shortcut opens the authored lesson");
        Console.WriteLine("PASS AURA panel: MR-01, CAST, offline voice, lesson scope and Math/Geography room handoff");
    }
}
