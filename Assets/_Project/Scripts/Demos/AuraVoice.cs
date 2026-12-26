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

        internal static string Utterance(string text)
        {
            var key = Normalize(text);
            if (key.StartsWith("aura, ", StringComparison.Ordinal)) return key.Substring(6);
            if (key.StartsWith("aura ", StringComparison.Ordinal)) return key.Substring(5);
            return key;
        }

        public static string Command(string text)
        {
            var key = Utterance(text);
            if (key.EndsWith(".", StringComparison.Ordinal)) key = key.Substring(0, key.Length - 1);
            return Commands.TryGetValue(key, out var action) ? action : null;
        }

        readonly HandPipeline hands;
        readonly HashSet<string> consumed = new HashSet<string>(StringComparer.Ordinal);
        AuraFocus captured;
        Proposal pending;
        long proposedAt, observedAt;
        int leftTrack, rightTrack;
        bool checkedOnce;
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
            if (pending.requestId != null)
            {
                Observe(current, nowMs);
                return false;
            }
            if (!atPress.Matches(current)) return false;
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
            proposedAt = observedAt = nowMs;
            leftTrack = VisibleId(hands.Left);
            rightTrack = VisibleId(hands.Right);
            pending = result;
            return true;
        }

        bool Matches(Proposal echo) => pending.requestId != null && echo.session == pending.session &&
            echo.requestId == pending.requestId && echo.command == pending.command &&
            echo.targetId == pending.targetId && echo.topic == pending.topic;

        static int VisibleId(Track hand) => hand.Visibility == Visibility.Seen ? hand.Id : 0;

        // Call after every tracking update, including frames without a speech result.
        // A recycled target label cannot recover a proposal across a hand loss.
        public void Observe(AuraFocus current, long nowMs)
        {
            if (pending.requestId == null) return;
            if (!captured.Matches(current) || nowMs < observedAt || nowMs - proposedAt > 2500 ||
                leftTrack != VisibleId(hands.Left) || rightTrack != VisibleId(hands.Right))
            {
                Cancel();
                return;
            }
            observedAt = nowMs;
        }

        // Local veto only. Core must verify ownership and permission on the same live frame.
        // No execution or implicit confirmation, no second call to HandPipeline.Propose.
        public bool CheckConfirmation(Proposal echo, AuraFocus current, long nowMs, IPlus host,
            bool targetTracked, bool permitted, bool userConfirmed)
        {
            Observe(current, nowMs);
            if (checkedOnce || !Matches(echo)) return false;
            long sample = hands.LastSample;
            if (!userConfirmed || !permitted || !targetTracked || host == null ||
                sample < 0 || nowMs < sample || nowMs - sample > 500 ||
                (hands.Left.Visibility != Visibility.Seen && hands.Right.Visibility != Visibility.Seen) ||
                !host.Alive(pending.targetId))
            {
                Cancel();
                return false;
            }
            checkedOnce = true;
            return true;
        }

        // Receipt only, after processing by Core. A receipt never grants execution.
        public bool AcceptAck(Proposal echo, AuraFocus current, long nowMs, bool confirmed, bool accepted)
        {
            Observe(current, nowMs);
            if (!Matches(echo)) return false;
            bool success = checkedOnce && confirmed && accepted;
            Cancel();
            return success;
        }

        public void Cancel()
        {
            checkedOnce = false;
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
