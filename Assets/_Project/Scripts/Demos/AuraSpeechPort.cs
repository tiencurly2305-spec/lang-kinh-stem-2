using System;
using System.Globalization;
using AuraHands;

namespace CardboardXR.Demos
{
    internal enum AuraPlayback { Idle, Queued, Playing, Complete, NoEngine, NoOfflineVoice, EngineError, Expired, Muted, BridgeUnavailable }

    internal enum AuraListenFailure { None, NoResult, Timeout, ViUnavailable, MicUnavailable, Busy, ServiceError }

    // One owner per AURA panel or hand-input session.
    public sealed class AuraSpeechPort : IDisposable
    {
        readonly AuraVoice voice;
        AuraFocus start;
        long ticket, pressedAt;
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
        string request;
        long playbackTicket;
        UnityEngine.AndroidJavaObject device;
#endif
        public AuraSpeechPort(AuraVoice commands) : this()
        {
            voice = commands ?? throw new ArgumentNullException(nameof(commands));
        }

        internal AuraSpeechPort() : this(true) { }

        internal AuraSpeechPort(bool playback)
        {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            try
            {
                using var unity = new UnityEngine.AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<UnityEngine.AndroidJavaObject>("currentActivity");
                device = new UnityEngine.AndroidJavaObject("vn.langkinhstem.aura.AuraSpeech", activity, playback);
            }
            catch (UnityEngine.AndroidJavaException) { device = null; }
#endif
        }

        internal bool MicrophoneAvailable()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            try { return device != null && device.Call<bool>("microphoneAvailable"); }
            catch (UnityEngine.AndroidJavaException) { return false; }
#else
            return false;
#endif
        }

        internal int ThermalStatus()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            try { return device == null ? -1 : device.Call<int>("thermalStatus"); }
            catch (UnityEngine.AndroidJavaException) { return -1; }
#else
            return -1;
#endif
        }

        public bool Listen(AuraFocus atPress, long nowMs) => Listen(atPress, nowMs, false);

        internal bool Listen(AuraFocus atPress, long nowMs, bool standby, bool english = false)
        {
            LastListenFailure = AuraListenFailure.None;
            if ((!atPress.Valid && voice != null) || nowMs < 0 || ticket != 0) return false;
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (device == null) return false;
            try
            {
                ticket = device.Call<long>(english ? "listenEnglish" : "listen", standby);
                if (ticket <= 0) { ticket = 0; return false; }
                request = Guid.NewGuid().ToString("N");
                start = atPress;
                pressedAt = nowMs;
                return true;
            }
            catch (UnityEngine.AndroidJavaException) { Cancel(); }
#endif
            return false;
        }

        // Poll only while listening, with the same monotonic clock as HandPipeline.
        public bool Listening => ticket != 0;
        internal AuraListenFailure LastListenFailure { get; private set; }

        public bool Poll(AuraFocus current, long nowMs, out Proposal proposal, out string question)
        {
            proposal = default;
            question = null;
            if (voice == null || !PollText(current, nowMs, out var text, out var age)) return false;
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (AuraVoice.Command(text) != null)
                return voice.TryPropose(text, true, request, nowMs-age, nowMs, start, current, out proposal);
#endif
            question = text;
            return false;
        }

        internal bool PollText(AuraFocus current, long nowMs, out string text, out int age)
        {
            text = null;
            age = 0;
            if (!Listening) return false;
            if ((voice != null && !start.Matches(current)) || nowMs < pressedAt || nowMs - pressedAt > 8500)
            {
                Cancel();
                LastListenFailure = AuraListenFailure.Timeout;
                return false;
            }
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            string packet;
            try { packet = device.Call<string>("take", ticket); }
            catch (UnityEngine.AndroidJavaException)
            {
                Cancel();
                LastListenFailure = AuraListenFailure.ServiceError;
                return false;
            }
            if (packet == null) return false;
            ticket = 0;
            if (Decode(packet, nowMs - pressedAt, out age, out text)) return true;
            LastListenFailure = packet switch
            {
                "!vi-unavailable" => AuraListenFailure.ViUnavailable,
                "!mic-unavailable" => AuraListenFailure.MicUnavailable,
                "!timeout" => AuraListenFailure.Timeout,
                "!busy" => AuraListenFailure.Busy,
                "!service-error" => AuraListenFailure.ServiceError,
                _ => AuraListenFailure.NoResult
            };
            return false;
#else
            return false;
#endif
        }

        internal static bool Decode(string packet, long elapsed, out int age, out string text)
        {
            text = null;
            age = -1;
            int mark = packet?.IndexOf('\n') ?? -1;
            if (mark < 1 || mark > 3 || packet.Length - mark > 241 ||
                !int.TryParse(packet.Substring(0,mark), NumberStyles.None, CultureInfo.InvariantCulture, out age) ||
                age > 500 || age > elapsed) return false;
            text = packet.Substring(mark+1);
            return !string.IsNullOrWhiteSpace(text) && text.IndexOf('\n') < 0 && text.IndexOf('\r') < 0;
        }

        internal bool AskLocal(string prompt, long now)
        {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (device == null || Listening || string.IsNullOrEmpty(prompt) || prompt.Length > 850) return false;
            try
            {
                ticket = device.Call<long>("askLocal", prompt);
                if (ticket <= 0) { ticket = 0; return false; }
                pressedAt = now;
                return true;
            }
            catch (UnityEngine.AndroidJavaException) { Cancel(); }
#endif
            return false;
        }

        public bool ReadCard(string localText) => ReadCard(localText, false);

        internal bool ReadCard(string localText, bool english)
        {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (device == null || Listening || string.IsNullOrWhiteSpace(localText) || localText.Length > 500)
                return false;
            try
            {
                playbackTicket = device.Call<long>(english ? "speakEnglish" : "speak", localText);
                return playbackTicket > 0;
            }
            catch (UnityEngine.AndroidJavaException) { return false; }
#else
            return false;
#endif
        }

        internal AuraPlayback PlaybackState()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (device == null) return AuraPlayback.BridgeUnavailable;
            if (playbackTicket == 0) return AuraPlayback.Idle;
            try { return (AuraPlayback)device.Call<int>("playbackState", playbackTicket); }
            catch (UnityEngine.AndroidJavaException) { return AuraPlayback.BridgeUnavailable; }
#else
            return AuraPlayback.BridgeUnavailable;
#endif
        }

        internal bool Narrating() => PlaybackState() is AuraPlayback.Queued or AuraPlayback.Playing;

        internal int MediaVolume()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            try { return device?.Call<int>("mediaVolume") ?? -1; }
            catch (UnityEngine.AndroidJavaException) { return -1; }
#else
            return -1;
#endif
        }

        internal static string PlaybackProblem(AuraPlayback state) => state switch
        {
            AuraPlayback.BridgeUnavailable => "Không mở được cầu nối giọng nói Android (JNI).",
            AuraPlayback.NoEngine => "Không khởi tạo được dịch vụ TTS Android.",
            AuraPlayback.NoOfflineVoice => "Thiếu giọng tiếng Việt ngoại tuyến trên máy.",
            AuraPlayback.Expired => "TTS không bắt đầu hoặc không hoàn thành đúng hạn.",
            AuraPlayback.Muted => "Âm lượng media Android đang bằng 0.",
            _ => "Dịch vụ TTS báo lỗi phát tiếng."
        };

        internal static string ListenProblem(AuraListenFailure failure) => failure switch
        {
            AuraListenFailure.ViUnavailable => "Thiếu nhận dạng tiếng Việt ngoại tuyến. Có thể nhập câu.",
            AuraListenFailure.MicUnavailable => "Không có quyền mic hoặc dịch vụ nhận dạng trên máy.",
            AuraListenFailure.Timeout => "Hết thời gian nghe. Thử lại hoặc nhập câu.",
            AuraListenFailure.Busy => "Dịch vụ mic đang bận. Thử lại hoặc nhập câu.",
            AuraListenFailure.ServiceError => "Dịch vụ nhận dạng cục bộ báo lỗi. Có thể nhập câu.",
            _ => "Chưa nhận được câu rõ. Thử lại hoặc nhập câu."
        };

        public void Cancel()
        {
            ticket = 0;
            start = default;
            pressedAt = 0;
            voice?.Cancel();
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            request = null;
            playbackTicket = 0;
            try { device?.Call("cancel"); } catch (UnityEngine.AndroidJavaException) {}
#endif
        }

        public void Dispose()
        {
            Cancel();
            voice?.Stop();
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            try { device?.Call("close"); } catch (UnityEngine.AndroidJavaException) {}
            device?.Dispose();
            device = null;
#endif
        }
    }
}
