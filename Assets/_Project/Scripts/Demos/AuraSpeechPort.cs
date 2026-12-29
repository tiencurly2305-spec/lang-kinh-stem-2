using System;
using System.Globalization;
using AuraHands;

namespace CardboardXR.Demos
{
    // One owner per AURA panel or hand-input session.
    public sealed class AuraSpeechPort : IDisposable
    {
        readonly AuraVoice voice;
        AuraFocus start;
        long ticket, pressedAt;
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
        string request;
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

        internal bool Listen(AuraFocus atPress, long nowMs, bool standby)
        {
            if ((!atPress.Valid && voice != null) || nowMs < 0 || ticket != 0) return false;
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (device == null) return false;
            try
            {
                ticket = device.Call<long>("listen", standby);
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
                return false;
            }
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            string packet;
            try { packet = device.Call<string>("take", ticket); }
            catch (UnityEngine.AndroidJavaException) { Cancel(); return false; }
            if (packet == null) return false;
            ticket = 0;
            return packet.Length > 0 && Decode(packet, nowMs - pressedAt, out age, out text);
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

        public bool ReadCard(string localText)
        {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            if (device == null || Listening || string.IsNullOrWhiteSpace(localText) || localText.Length > 500)
                return false;
            try
            {
                return device.Call<bool>("speak", localText);
            }
            catch (UnityEngine.AndroidJavaException) { return false; }
#else
            return false;
#endif
        }

        internal bool Narrating()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            try { return device != null && device.Call<bool>("narrating"); }
            catch (UnityEngine.AndroidJavaException) { return false; }
#else
            return false;
#endif
        }

        public void Cancel()
        {
            ticket = 0;
            start = default;
            pressedAt = 0;
            voice?.Cancel();
#if UNITY_ANDROID && !UNITY_EDITOR && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            request = null;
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
