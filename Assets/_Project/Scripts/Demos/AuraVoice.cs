using System;
using System.Collections.Generic;
using System.Text;
using AuraHands;

namespace CardboardXR.Demos
{
    // Core supplies observations on one owner thread and owns all side effects.
    public readonly struct AuraFocus
    {
        public readonly string Session, Target;
        public readonly int Topic;
        public readonly long Revision;
        public readonly bool Active;

        public AuraFocus(string session, int topic, string target, long revision, bool active)
        {
            Session = session;
            Topic = topic;
            Target = target;
            Revision = revision;
            Active = active;
        }

        internal bool Valid => Active && Revision >= 0 && Topic >= 0 && Topic < 16 &&
            !string.IsNullOrWhiteSpace(Session) && !string.IsNullOrWhiteSpace(Target);

        internal bool Matches(AuraFocus other) => Valid && other.Valid && Session == other.Session &&
            Topic == other.Topic && Target == other.Target && Revision == other.Revision;
    }

    public sealed class AuraVoice
    {
        static readonly Dictionary<string, string> Commands = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["tách lớp"] = "split", ["tách mô hình"] = "split", ["tách các phần"] = "split",
            ["ghép lại"] = "join", ["ghép mô hình"] = "join", ["lắp lại"] = "join",
            ["xoay"] = "rotate", ["xoay mô hình"] = "rotate",
            ["đặt lại"] = "reset", ["khôi phục mô hình"] = "reset",
            ["phát"] = "play", ["chạy mô phỏng"] = "play", ["tiếp tục"] = "play",
            ["tạm dừng"] = "pause", ["dừng mô phỏng"] = "pause"
        };

        internal static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 240) return "";
            try
            {
                var text = value.Normalize(NormalizationForm.FormC).Trim().ToLowerInvariant();
                return string.Join(" ", text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            }
            catch (ArgumentException) { return ""; }
        }

        public static string Command(string text)
        {
            var key = Normalize(text);
            if (key.EndsWith(".", StringComparison.Ordinal)) key = key.Substring(0, key.Length - 1);
            if (key.StartsWith("aura ", StringComparison.Ordinal)) key = key.Substring(5);
            return Commands.TryGetValue(key, out var action) ? action : null;
        }

        readonly HandPipeline hands;
        readonly HashSet<string> consumed = new HashSet<string>(StringComparer.Ordinal);
        AuraFocus captured;
        Proposal pending;
        long proposedAt;
        bool stopped;

        public AuraVoice(HandPipeline pipeline)
        {
            hands = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
        }

        // One final result per push-to-talk id. Stamp it at ASR completion, before dispatch.
        public bool TryPropose(string text, bool final, string requestId, long finalMs,
            long nowMs, AuraFocus atPress, AuraFocus current, out Proposal result)
        {
            result = default;
            if (stopped || !final || atPress.Session != hands.Session || string.IsNullOrWhiteSpace(requestId) ||
                requestId.Length > 96 || consumed.Count >= 4096 || !consumed.Add(requestId)) return false;
            if (pending.requestId != null && (nowMs < proposedAt || nowMs - proposedAt > 2500 ||
                !captured.Matches(current))) Cancel();
            if (pending.requestId != null || !atPress.Matches(current)) return false;
            var action = Command(text);
            if (action == null) return false;
            var input = new VoiceInput {
                session = atPress.Session, topic = atPress.Topic, focusId = atPress.Target,
                requestId = requestId, action = action, timestampMs = finalMs,
                final = true, affirmative = true
            };
            // Let API 0.2 validate pose, command/lesson matrix, focus, session and 500 ms TTL.
            if (!hands.Propose(input, nowMs, out result)) return false;
            captured = current;
            proposedAt = nowMs;
            pending = result;
            return true;
        }

        // Receipt only. Call from Core with the freshly checked, live focus and its confirmation.
        public bool AcceptAck(Proposal echo, AuraFocus current, long nowMs, bool confirmed, bool accepted)
        {
            if (pending.requestId == null || echo.session != pending.session ||
                echo.requestId != pending.requestId || echo.command != pending.command ||
                echo.targetId != pending.targetId || echo.topic != pending.topic) return false;
            bool success = confirmed && accepted && captured.Matches(current) &&
                nowMs >= proposedAt && nowMs - proposedAt <= 2500;
            Cancel();
            return success;
        }

        public void Cancel()
        {
            captured = default;
            pending = default;
        }

        public void Stop()
        {
            stopped = true;
            Cancel();
            consumed.Clear();
        }
    }
}
