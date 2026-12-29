using TMPro;
using UnityEngine;

namespace CardboardXR.Demos
{
    // Each button isolates one output path. No test needs microphone permission.
    internal sealed class AuraSpeakerProbe : MonoBehaviour
    {
        enum Path { None, Tone, Clip, Tts }
        const string TestSentence = "Đây là một câu thử mới từ dịch vụ giọng tiếng Việt trên điện thoại.";
        static AuraSpeakerProbe active;
        internal static bool Busy => active;

        internal static bool StopActive()
        {
            if (!active) return false;
            active.Stop();
            return true;
        }
        TMP_Text status;
        AuraSpeechPort speech;
        AudioSource source;
        AudioClip tone;
        Path path;
        float startBy, nextPoll;
        bool started;

        internal void Bind(TMP_Text label) => status = label;
        internal void TrySpeaker() => Begin(Path.Tone);
        internal void TryClip() => Begin(Path.Clip);
        internal void TryTts() => Begin(Path.Tts);

        void Begin(Path requested)
        {
            StopActive();
            if (!Application.isFocused) return;
            speech ??= new AuraSpeechPort();
            var problem = AuraAudio.OutputProblem(speech);
            if (problem != null) { status.text = problem; return; }
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            AuraForeground.Instance?.PrepareAudio(null);
#endif

            if (requested == Path.Tts)
            {
                if (!speech.ReadCard(TestSentence))
                {
                    status.text = AuraSpeechPort.PlaybackProblem(AuraPlayback.BridgeUnavailable);
                    return;
                }
                status.text = "TTS · Đang chờ dịch vụ giọng Việt ngoại tuyến.";
            }
            else
            {
                var listener = FindAnyObjectByType<AudioListener>();
                if (!listener || !listener.isActiveAndEnabled)
                {
                    status.text = "Unity không có AudioListener đang hoạt động.";
                    return;
                }
                var clip = requested == Path.Tone ? Tone() : AuraAudio.LoadClip(AuraLibrary.TopicAnswer(5));
                if (!clip) { status.text = "Thiếu clip học liệu thử trong ứng dụng."; return; }
                if (!source) source = AuraAudio.AddSource(gameObject);
                source.clip = clip;
                source.Play();
                status.text = requested == Path.Tone ? "Unity · Đang mở âm thử." : "Unity · Đang mở clip ngoại tuyến.";
            }

            active = this;
            path = requested;
            startBy = Time.unscaledTime + 1f;
            nextPoll = 0;
        }

        AudioClip Tone()
        {
            if (tone) return tone;
            const int rate = 16000;
            var samples = new float[rate / 2];
            for (int i = 0; i < samples.Length; i++)
            {
                float edge = Mathf.Min(1f, Mathf.Min(i, samples.Length - 1 - i) / 320f);
                samples[i] = .18f * edge * Mathf.Sin(880f * 2f * Mathf.PI * i / rate);
            }
            tone = AudioClip.Create("AURA speaker probe", samples.Length, 1, rate, false);
            tone.SetData(samples, 0);
            return tone;
        }

        void Update()
        {
            if (path == Path.None || Time.unscaledTime < nextPoll) return;
            nextPoll = Time.unscaledTime + .1f;
            var problem = AuraAudio.OutputProblem(speech);
            if (problem != null) { Finish(problem); return; }
            if (path == Path.Tts)
            {
                var state = speech.PlaybackState();
                switch (state)
                {
                    case AuraPlayback.Queued: return;
                    case AuraPlayback.Playing:
                        status.text = "TTS · Dịch vụ báo đã bắt đầu. Kiểm tra có nghe được không.";
                        return;
                    case AuraPlayback.Complete:
                        Finish("TTS · Dịch vụ báo đã hoàn thành. Xác nhận âm thanh thực tế.");
                        return;
                    default:
                        Finish(AuraSpeechPort.PlaybackProblem(state));
                        return;
                }
            }
            string label = path == Path.Tone ? "Âm thử" : "Clip ngoại tuyến";
            if (source.isPlaying)
            {
                if (!started) status.text = label + " · Unity đã bắt đầu phát. Kiểm tra đầu ra thực tế.";
                started = true;
            }
            else if (started) Finish(label + " · Unity báo đã phát xong. Xác nhận âm thanh thực tế.");
            else if (Time.unscaledTime >= startBy) Finish(label + " · AudioSource không bắt đầu phát.");
        }

        void Finish(string message)
        {
            Stop();
            status.text = message;
        }

        void Stop()
        {
            if (path == Path.None) return;
            path = Path.None;
            started = false;
            if (active == this) active = null;
            speech?.Cancel();
            if (source) { source.Stop(); source.clip = null; }
#if UNITY_ANDROID && !UNITY_EDITOR && !STUB_JNI && (DEVELOPMENT_BUILD || AURA_OFFLINE_SPEECH)
            AuraForeground.Instance?.ReleaseMic();
#endif
        }

        void OnApplicationFocus(bool focused) { if (!focused) Stop(); }
        void OnApplicationPause(bool paused) { if (paused) Stop(); }
        void OnDisable() => Stop();

        void OnDestroy()
        {
            speech?.Dispose();
            if (tone) Destroy(tone);
        }
    }
}
