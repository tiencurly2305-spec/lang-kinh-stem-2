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

    internal static class AuraWakePolicy
    {
        internal const string OptInKey = "stem-aura-hands-free";
        // Recognized by Android's on-device endpointing ASR. No wake transcript becomes a command.
        internal static bool Matches(string transcript) =>
            transcript?.Trim().TrimEnd('.', '!', '?').ToLowerInvariant() is "aura" or "aura ơi" or "này aura";

        // Match the longest explicit name first. Android may punctuate the
        // vocative with a comma, even without a following space. Never infer
        // an invocation from similar-sounding words or a partial token.
        static readonly string[] Names = {
            "xin chào trợ lý ơi", "xin chào trợ lý", "trợ lý ơi", "xin chào aura ơi", "xin chào aura",
            "a u ra ơi", "âu ra ơi", "ô ra ơi", "a u ra", "aura ơi", "aura", "này aura ơi", "này aura"
        };
        static readonly char[] EndMarks = { '.', '?', '!', ' ', ',' };
        static readonly char[] Separators = { ',', ' ' };

        internal static bool TryWake(string raw, out string question)
        {
            question = "";
            string text = AuraVoice.Normalize(raw).TrimEnd(EndMarks);
            foreach (string name in Names)
            {
                if (text == name) return true;
                if (!text.StartsWith(name, StringComparison.Ordinal) ||
                    (text[name.Length] != ' ' && text[name.Length] != ',')) continue;
                string rest = text.Substring(name.Length).TrimStart(Separators);
                if (rest is "" or "xác nhận" or "tôi xác nhận" or "hủy lệnh" or "hủy" or "dừng") return false;
                question = rest;
                return true;
            }
            return false;
        }

        internal static bool AllowStandby(int thermalStatus) => thermalStatus < 2;
    }

    internal enum AuraActionKind
    {
        Room, Heart, Organ, Tool, Tools, PracticeRotation, Recenter, Media,
        CastStart, CastStop, ScaleUp, ScaleDown, Rotate, Reset, Split, Join, Play, Pause,
        Learning, Library, Settings, Close
    }

    internal readonly struct AuraAction
    {
        internal readonly AuraActionKind Kind;
        internal readonly string Name;
        internal readonly int Index;

        internal AuraAction(AuraActionKind kind, string name = null, int index = 0)
        {
            Kind = kind;
            Name = name;
            Index = index;
        }
    }

    internal sealed class AuraLocalRequest
    {
        static readonly Dictionary<string, string> Commands = new(StringComparer.Ordinal)
        {
            ["về sảnh"] = "room:lobby",
            ["mở trang chủ"] = "room:lobby",
            ["mở học tập"] = "open-learning",
            ["mở thư viện"] = "open-library",
            ["mở cài đặt"] = "open-settings",
            ["đóng aura"] = "close-aura",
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
            ["mở video"] = "youtube",
            ["mở youtube"] = "youtube",
            ["mở tài liệu"] = "pdf",
            ["mở pdf"] = "pdf",
            ["mời mở trình duyệt"] = "browser",
            ["mời trình duyệt"] = "browser",
            ["mở video youtube"] = "youtube",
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
            // Remove only a complete courtesy suffix. Never infer an object from a partial noun.
            const string courtesy = " giúp tôi";
            if (key.EndsWith(courtesy, StringComparison.Ordinal)) key = key.Substring(0,key.Length-courtesy.Length);
            if (key.StartsWith("aura ", StringComparison.Ordinal) || key.StartsWith("aura, ", StringComparison.Ordinal)) return null;
            return Commands.TryGetValue(key, out var action) ? action : AuraVoice.Command(key);
        }

        internal static AuraAction? ParseAction(string text)
        {
            string command = Parse(text);
            if (command == null) return null;
            if (command.StartsWith("room:", StringComparison.Ordinal))
                return new AuraAction(AuraActionKind.Room, command.Substring(5));
            if (command.StartsWith("tool:", StringComparison.Ordinal))
                return new AuraAction(AuraActionKind.Tool, command.Substring(5));
            if (command.StartsWith("organ:", StringComparison.Ordinal) && int.TryParse(command.Substring(6), out var organ))
                return new AuraAction(AuraActionKind.Organ, index: organ);
            return command switch
            {
                "heart" => new AuraAction(AuraActionKind.Heart),
                "tools" => new AuraAction(AuraActionKind.Tools),
                "practice-rotate" => new AuraAction(AuraActionKind.PracticeRotation),
                "recenter" => new AuraAction(AuraActionKind.Recenter),
                "youtube" or "pdf" or "browser" => new AuraAction(AuraActionKind.Media, command),
                "cast-start" => new AuraAction(AuraActionKind.CastStart),
                "cast-stop" => new AuraAction(AuraActionKind.CastStop),
                "enlarge" => new AuraAction(AuraActionKind.ScaleUp),
                "shrink" => new AuraAction(AuraActionKind.ScaleDown),
                "rotate" => new AuraAction(AuraActionKind.Rotate, "rotate"),
                "reset" => new AuraAction(AuraActionKind.Reset, "reset"),
                "split" => new AuraAction(AuraActionKind.Split, "split"),
                "join" => new AuraAction(AuraActionKind.Join, "join"),
                "play" => new AuraAction(AuraActionKind.Play, "play"),
                "pause" => new AuraAction(AuraActionKind.Pause, "pause"),
                "open-learning" => new AuraAction(AuraActionKind.Learning),
                "open-library" => new AuraAction(AuraActionKind.Library),
                "open-settings" => new AuraAction(AuraActionKind.Settings),
                "close-aura" => new AuraAction(AuraActionKind.Close),
                _ => null
            };
        }

        // The effect belongs to the owner that provided the binding.
        Func<bool> matches, perform;
        long opened, budget;
        internal bool Pending => perform != null;

        internal void Offer(long now, Func<bool> stillValid, Func<bool> operation, bool spoken = false)
        {
            Cancel();
            if (now < 0 || stillValid == null || operation == null || !stillValid()) return;
            opened = now;
            budget = spoken ? 8000 : 2500;
            matches = stillValid;
            perform = operation;
        }

        internal string Observe(long now)
        {
            if (!Pending) return null;
            string reason = now < opened || now - opened > budget ? "confirm-expired" :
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
