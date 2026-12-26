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
        AuraConsole.Attach(panel, status, 0, subject: "Tim", allowOnline: true);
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
        Type("bắt đầu cast");
        Confirm();
        Check(relay.started == 1, "open preview");
        Type("dừng cast");
        Confirm();
        Check(relay.stopped == 1, "stop preview");

        using var http = new PanelTests();
        var binding = BindingFlags.NonPublic | BindingFlags.Static;
        void Inject(string field, object value) => typeof(AuraBridge).GetField(field, binding).SetValue(null, value);
        Inject("client", new HttpClient(http));
        Inject("endpoint", new Uri("https://test.invalid:8788/ask"));
        Inject("session", "fixture");
        console.RequestSupplement();
        console.RequestSupplement();
        Check(http.Calls == 1, "single in-flight request");
        demo.AuraFocus = "right";
        Tick();
        Check(http.RequestToken.IsCancellationRequested && status.text.StartsWith("Đã hủy", StringComparison.Ordinal),
            "cancel on focus change and clear waiting state");
        http.Reply("old");
        Check(status.text != "old", "discard cancelled reply");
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
        Console.WriteLine("PASS AURA panel: preview/stop, stale focus, one request, cancellation, and local answer");
    }
}
