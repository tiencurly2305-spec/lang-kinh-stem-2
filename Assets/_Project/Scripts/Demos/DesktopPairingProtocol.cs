using System;
using UnityEngine;

namespace CardboardXR.Demos
{
    // C08.16 proof of first trust. Each confirmation refers to the exact
    // fingerprint last rendered by the active panel, never a saved preference.
    public sealed class DesktopPairingProtocol
    {
        public static string TrustMark { get; private set; }
        public static bool Confirmed { get; private set; }

        public static string Digest(string text)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text));
            return BitConverter.ToString(bytes).Replace("-", "");
        }

        public static void ShowMark(string pin, string secret, string id)
        {
            Confirmed = false;
            var h = Digest(pin + "|" + secret + "|" + id);
            TrustMark = h.Substring(0,4) + " " + h.Substring(4,4) + " " + h.Substring(8,4);
        }

        public static void Confirm(string displayed)
        {
            if (Application.isFocused && !string.IsNullOrEmpty(displayed) && displayed == TrustMark)
                Confirmed = true;
        }

        public static void ClearMark() { TrustMark = null; Confirmed = false; }

        [Serializable] public sealed class PollPayload { public string id; public bool confirmed; }

        [Serializable]
        public sealed class DesktopRequestPayload
        {
            public string challenge, device;
            public bool rtc;
            public bool aura;
        }

        [Serializable]
        public sealed class DesktopRequestReply
        {
            public string request;
            public int seconds;
            public string status;
        }

        [Serializable]
        public sealed class DesktopPollReply
        {
            public string status;
            public string token;
            public string mode;
            public bool aura;
            public bool auraRequested;
            public string auraState;
        }

        [Serializable]
        public sealed class DesktopAuraStatusReply
        {
            public bool aura;
            public string auraState;
            public long auraGeneration;
            public string model;
            public string provider;
            public string auraOrigin;
            public string auraToken;
        }

        public enum PollDecision
        {
            KeepPolling = 0,
            Accepted = 1,
            Rejected = 2,
            ExpiredOrLost = 3,
        }

        public enum AuraSyncOutcome
        {
            IgnoredStaleGeneration = 0,
            Waiting = 1,
            ReadyConfigured = 2,
            RevokedKeepCast = 3,
            SourceDenied = 4,
        }

        readonly Func<string, string, bool, bool> m_ConfigureLan;
        readonly Action m_ClearLan;

        long m_CurrentGeneration = -1;
        bool m_HasConfiguredLan;
        string m_ConfiguredTokenDigest = "";

        public long CurrentAuraGeneration => m_CurrentGeneration;
        public bool IsAuraLanConfigured => m_HasConfiguredLan;
        public string LastAuraState { get; private set; } = "stopped";

        public DesktopPairingProtocol(
            Func<string, string, bool, bool> configureLanOverride = null,
            Action clearLanOverride = null)
        {
            m_ConfigureLan = configureLanOverride ?? AuraBridge.ConfigureLan;
            m_ClearLan = clearLanOverride ?? AuraBridge.ClearLan;
        }

        public static PollDecision EvaluatePollResponse(long httpStatusCode, DesktopPollReply reply)
        {
            if (httpStatusCode == 403 || httpStatusCode == 410)
                return PollDecision.ExpiredOrLost;
            if (httpStatusCode != 200 || reply == null || string.IsNullOrEmpty(reply.status))
                return PollDecision.KeepPolling;
            switch (reply.status)
            {
                case "pending":
                    return PollDecision.KeepPolling;
                case "rejected":
                    return PollDecision.Rejected;
                case "accepted":
                    return !string.IsNullOrEmpty(reply.token) && !string.IsNullOrEmpty(reply.mode)
                        ? PollDecision.Accepted
                        : PollDecision.ExpiredOrLost;
                default:
                    return PollDecision.ExpiredOrLost;
            }
        }

        public AuraSyncOutcome ApplyAuraStatus(long httpStatusCode, DesktopAuraStatusReply reply, bool userOptedIn)
        {
            if (!userOptedIn)
            {
                RevokeAuraOnly("opt-out");
                return AuraSyncOutcome.RevokedKeepCast;
            }

            if (httpStatusCode == 403 || httpStatusCode == 410)
            {
                RevokeAuraOnly("source-denied");
                return AuraSyncOutcome.SourceDenied;
            }

            if (httpStatusCode != 200 || reply == null)
                return AuraSyncOutcome.Waiting;

            // Reject out-of-order responses from an older worker generation.
            if (m_CurrentGeneration >= 0 && reply.auraGeneration < m_CurrentGeneration)
                return AuraSyncOutcome.IgnoredStaleGeneration;

            if (reply.auraGeneration > m_CurrentGeneration)
            {
                if (m_HasConfiguredLan)
                {
                    m_ClearLan();
                    m_HasConfiguredLan = false;
                    m_ConfiguredTokenDigest = "";
                }
                m_CurrentGeneration = reply.auraGeneration;
            }

            string state = string.IsNullOrEmpty(reply.auraState) ? "stopped" : reply.auraState;
            LastAuraState = state;

            if (reply.aura && state == "ready" &&
                !string.IsNullOrEmpty(reply.auraOrigin) && !string.IsNullOrEmpty(reply.auraToken))
            {
                // Fingerprint in memory without storing or logging raw bearer token.
                string fingerprint = Digest($"{reply.auraGeneration}|{reply.auraOrigin}|{reply.auraToken}");
                if (!m_HasConfiguredLan || !string.Equals(m_ConfiguredTokenDigest, fingerprint, StringComparison.Ordinal))
                {
                    bool ok = m_ConfigureLan(reply.auraOrigin, reply.auraToken, true);
                    m_HasConfiguredLan = ok;
                    m_ConfiguredTokenDigest = ok ? fingerprint : "";
                    I10Classroom.DesktopAuraStatusText = ok
                        ? "AURA Desktop · Đã cấp quyền sẵn sàng"
                        : "AURA Desktop · Chưa xác thực chứng chỉ TLS :8788";
                    return ok ? AuraSyncOutcome.ReadyConfigured : AuraSyncOutcome.RevokedKeepCast;
                }
                return AuraSyncOutcome.ReadyConfigured;
            }

            if (state == "pending" || state == "starting")
            {
                if (m_HasConfiguredLan)
                {
                    m_ClearLan();
                    m_HasConfiguredLan = false;
                    m_ConfiguredTokenDigest = "";
                }
                I10Classroom.DesktopAuraStatusText = "AURA Desktop · Đang khởi động worker trên laptop…";
                return AuraSyncOutcome.Waiting;
            }

            // stopped / failed / aura==false -> revoke token immediately while keeping CAST running!
            RevokeAuraOnly(state);
            return AuraSyncOutcome.RevokedKeepCast;
        }

        public void RevokeAuraOnly(string reason = "revoked")
        {
            LastAuraState = "stopped";
            if (m_HasConfiguredLan)
            {
                m_ClearLan();
                m_HasConfiguredLan = false;
                m_ConfiguredTokenDigest = "";
            }
            I10Classroom.DesktopAuraStatusText = reason == "opt-out"
                ? "AURA Desktop · Tắt"
                : "AURA Desktop · Đã dừng/thu hồi (CAST tiếp tục)";
        }

        public void ResetSession()
        {
            if (m_HasConfiguredLan)
                m_ClearLan();
            m_HasConfiguredLan = false;
            m_ConfiguredTokenDigest = "";
            m_CurrentGeneration = -1;
            LastAuraState = "stopped";
            I10Classroom.DesktopAuraStatusText = "";
        }
    }
}
