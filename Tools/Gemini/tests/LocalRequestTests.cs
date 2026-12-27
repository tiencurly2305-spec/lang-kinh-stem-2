using System;
using CardboardXR.Demos;

static class LocalRequestTests
{
    public static void Run()
    {
        var cases = new (string, string)[] {
            ("AURA, mở phòng vật lý", "room:physics"),
            ("mở phòng toán", "room:math"), ("mở phòng địa lý", "room:geography"),
            ("về sảnh", "room:lobby"), ("lấy mô hình tim", "heart"), ("mở dụng cụ", "tools"),
            ("chọn mô hình phổi", "organ:6"), ("chọn CỐC 250 ML", "tool:Cốc 250 mL"),
            ("phóng to", "enlarge"), ("thu nhỏ", "shrink"), ("xoay", "rotate"),
            ("đặt lại không gian", "recenter"), ("mở YouTube", "youtube"),
            ("mở PDF", "pdf"), ("mở trình duyệt", "browser"),
            ("bắt đầu CAST", "cast-start"), ("dừng trình chiếu", "cast-stop"),
            ("không dừng cast", null), ("mở https://example.com", null),
            ("mở phòng sinh học rồi bật cast", null),
        };
        foreach (var (spoken, expected) in cases)
            if (AuraLocalRequest.Parse(spoken) != expected) throw new Exception("Command routing " + spoken);

        var request = new AuraLocalRequest();
        bool gate = true;
        int calls = 0;
        bool Invoke()
        {
            calls++;
            if (request.Confirm(100)) throw new Exception("Reentrant confirmation");
            return true;
        }
        void Offer() => request.Offer(100, () => gate, Invoke);
        Offer();
        if (calls != 0) throw new Exception("Implicit execution");
        gate = false;
        request.Observe(102);
        gate = true;
        if (request.Confirm(103)) throw new Exception("Focus A–B–A");
        Offer();
        if (request.Confirm(2601)) throw new Exception("Expired");
        Offer();
        if (request.Confirm(99)) throw new Exception("Clock rewind");
        Offer();
        request.Cancel();
        if (request.Confirm(101)) throw new Exception("Cancelled");
        Offer();
        if (!request.Confirm(2600) || request.Confirm(2600) || calls != 1) throw new Exception("One-shot execution");

        if (!AuraLibrary.TryGeneral("AURA, Hệ tọa độ Oxyz là gì?", out _) ||
            !AuraLibrary.TryGeneral("kinh tuyến là gì", out _) ||
            AuraLibrary.TryGeneral("mở PDF", out _)) throw new Exception("Supplement boundaries");
        Console.WriteLine("PASS AURA application commands, one-shot confirmation and local study across five subjects");
    }
}
