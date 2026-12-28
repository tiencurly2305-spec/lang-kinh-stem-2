using System;
using System.Collections.Generic;

namespace CardboardXR.Demos
{
    // An already confirmed request crosses the lobby load. Consume it once,
    // after the shell can show the destination or an explicit retry message.
    internal sealed class AuraSubjectTransition
    {
        const long TimeoutMs = 15000;
        string subject;
        long requestedAt;
        int pairingRevision;
        Action presented;

        internal bool Pending => subject != null;

        internal bool TryQueue(string id, long now, Action onPresented)
        {
            if (Pending || now < 0 || (id != "math" && id != "geography")) return false;
            subject = id;
            requestedAt = now;
            pairingRevision = AuraBridge.PairingRevision;
            presented = onPresented;
            return true;
        }

        internal bool TryComplete(long now, bool ready, bool focused, out string id, out bool expired,
            out Action onPresented)
        {
            id = null;
            expired = false;
            onPresented = null;
            if (!Pending) return false;
            if (pairingRevision != AuraBridge.PairingRevision)
            {
                Cancel();
                return false;
            }
            if (!ready || !focused) return false;
            id = subject;
            expired = now < requestedAt || now - requestedAt > TimeoutMs;
            onPresented = presented;
            Cancel();
            return true;
        }

        internal void Cancel()
        {
            subject = null;
            presented = null;
        }
    }

    internal sealed class AuraLocalRequest
    {
        static readonly Dictionary<string, string> Commands = new(StringComparer.Ordinal)
        {
            ["về sảnh"] = "room:lobby",
            ["mở phòng vật lý"] = "room:physics",
            ["mở phòng vật lí"] = "room:physics",
            ["mở phòng hóa học"] = "room:chemistry",
            ["mở phòng sinh học"] = "room:biology",
            ["mở phòng toán"] = "room:math",
            ["mở phòng địa lý"] = "room:geography",
            ["lấy mô hình tim"] = "heart",
            ["chọn mô hình tim"] = "heart",
            ["chọn mô hình phổi"] = "organ:6",
            ["chọn mô hình gan"] = "organ:7",
            ["chọn mô hình mắt"] = "organ:8",
            ["chọn mô hình thận"] = "organ:9",
            ["chọn ống nghiệm"] = "tool:Ống nghiệm",
            ["chọn giá ống nghiệm"] = "tool:Giá ống nghiệm",
            ["chọn que khuấy"] = "tool:Que khuấy",
            ["chọn cốc 250 ml"] = "tool:Cốc 250 mL",
            ["mở dụng cụ"] = "tools",
            ["mở tủ dụng cụ"] = "tools",
            ["phóng to"] = "enlarge",
            ["thu nhỏ"] = "shrink",
            ["xoay khối hộp"] = "practice-rotate",
            ["đặt lại không gian"] = "recenter",
            ["mở youtube"] = "youtube",
            ["mở pdf"] = "pdf",
            ["mở trình duyệt"] = "browser",
            ["bắt đầu cast"] = "cast-start",
            ["bắt đầu trình chiếu"] = "cast-start",
            ["dừng cast"] = "cast-stop",
            ["dừng trình chiếu"] = "cast-stop",
        };

        internal static string Parse(string text)
        {
            var key = AuraVoice.Utterance(text);
            if (key.EndsWith(".", StringComparison.Ordinal)) key = key.Substring(0, key.Length - 1);
            return Commands.TryGetValue(key, out var action) ? action : AuraVoice.Command(text);
        }

        // The effect belongs to the owner that provided the binding.
        Func<bool> matches, perform;
        long opened;
        internal bool Pending => perform != null;

        internal void Offer(long now, Func<bool> stillValid, Func<bool> operation)
        {
            Cancel();
            if (now < 0 || stillValid == null || operation == null || !stillValid()) return;
            opened = now;
            matches = stillValid;
            perform = operation;
        }

        internal string Observe(long now)
        {
            if (!Pending) return null;
            string reason = now < opened || now - opened > 2500 ? "confirm-expired" :
                !matches() ? "confirm-context" : null;
            if (reason != null) Cancel();
            return reason;
        }

        internal bool Confirm(long now)
        {
            Observe(now);
            var operation = perform;
            Cancel();
            return operation != null && operation();
        }

        internal void Cancel()
        {
            matches = null;
            perform = null;
        }
    }
}
