using System;
using System.Globalization;
using AuraHands;

namespace CardboardXR.Demos
{
    // Single Unity owner. Enable AURA_OFFLINE_SPEECH only with the reviewed Java source.
    public sealed class AuraSpeechPort : IDisposable
    {
        readonly AuraVoice voice;
        AuraFocus start;
        long ticket, pressedAt;
#if UNITY_ANDROID && !UNITY_EDITOR && AURA_OFFLINE_SPEECH
        string request;
        UnityEngine.AndroidJavaObject device;
#endif
        public AuraSpeechPort(AuraVoice commands)
        {
            voice = commands ?? throw new ArgumentNullException(nameof(commands));
#if UNITY_ANDROID && !UNITY_EDITOR && AURA_OFFLINE_SPEECH
            try
            {
                using var unity = new UnityEngine.AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<UnityEngine.AndroidJavaObject>("currentActivity");
                device = new UnityEngine.AndroidJavaObject("vn.langkinhstem.aura.AuraSpeech", activity);
            }
            catch (UnityEngine.AndroidJavaException) { device = null; }
#endif
        }

        public bool Listen(AuraFocus atPress, long nowMs)
        {
            if (!atPress.Valid || nowMs < 0 || ticket != 0) return false;
#if UNITY_ANDROID && !UNITY_EDITOR && AURA_OFFLINE_SPEECH
            if (device == null) return false;
            try
            {
                ticket = device.Call<long>("listen");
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
            if (!Listening) return false;
            if (!start.Matches(current) || nowMs < pressedAt || nowMs - pressedAt > 8500)
            {
                Cancel();
                return false;
            }
#if UNITY_ANDROID && !UNITY_EDITOR && AURA_OFFLINE_SPEECH
            string packet;
            try { packet = device.Call<string>("take", ticket); }
            catch (UnityEngine.AndroidJavaException) { Cancel(); return false; }
            if (packet == null) return false;
            ticket = 0;
            if (packet.Length == 0) return false; // Android declined or finished without valid speech
            if (!Decode(packet, nowMs - pressedAt, out var age, out var text)) return false;
            if (AuraVoice.Command(text) == null)
            {
                // An unrecognized utterance may only be matched against local cards.
                question = text;
                return false;
            }
            return voice.TryPropose(text, true, request, nowMs-age, nowMs, start, current, out proposal);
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
#if UNITY_ANDROID && !UNITY_EDITOR && AURA_OFFLINE_SPEECH
            if (device == null || Listening || string.IsNullOrWhiteSpace(localText) || localText.Length > 500)
                return false;
            try
            {
                if (!device.Call<bool>("voiceReady")) return false;
                device.Call("speak", localText);
                return true;
            }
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
            voice.Cancel();
#if UNITY_ANDROID && !UNITY_EDITOR && AURA_OFFLINE_SPEECH
            request = null;
            try { device?.Call("cancel"); } catch (UnityEngine.AndroidJavaException) {}
#endif
        }

        public void Dispose()
        {
            Cancel();
            voice.Stop();
#if UNITY_ANDROID && !UNITY_EDITOR && AURA_OFFLINE_SPEECH
            try { device?.Call("close"); } catch (UnityEngine.AndroidJavaException) {}
            device?.Dispose();
            device = null;
#endif
        }
    }
}
