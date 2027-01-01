package vn.langkinhstem.aura;

import com.k2fsa.sherpa.onnx.*;

/** Single-worker core shared by Android and the Linux JNI smoke test. */
final class SpeechEngine implements AutoCloseable {
    static final int RATE = 16000, WINDOW = 512;
    private final String root;
    private final Vad vad;
    private final float[] history = new float[8 * RATE];
    private int filled;
    private final OfflineRecognizer[] recognizers = new OfflineRecognizer[2];
    private final OfflineTts[] voices = new OfflineTts[2];

    private final float viBoost;

    SpeechEngine(String dir) { this(dir, 4.5f); }
    SpeechEngine(String dir, float viBoost) {
        this.viBoost = viBoost;
        root = dir + "/";
        vad = new Vad(VadModelConfig.builder().setNumThreads(1).setDebug(false).setSampleRate(RATE)
            .setSileroVadModelConfig(SileroVadModelConfig.builder()
                .setModel(root + "silero_vad.onnx").setWindowSize(WINDOW).setThreshold(.5f)
                .setMinSpeechDuration(.16f).setMinSilenceDuration(.48f).setMaxSpeechDuration(6.5f)
                .build()).build());
    }

    void reset() {
        java.util.Arrays.fill(history, 0, filled, 0f);
        filled = 0;
        vad.clear();
        vad.reset();
    }

    // Do not accept a partial command when capture ends mid-sentence.
    float[] accept(float[] frame) {
        if (frame.length != WINDOW) throw new IllegalArgumentException();
        if (filled + WINDOW > history.length) return null;
        System.arraycopy(frame, 0, history, filled, WINDOW);
        filled += WINDOW;
        vad.acceptWaveform(frame);
        if (vad.empty()) return null;
        try {
            SpeechSegment segment = vad.front();
            int start = Math.max(0, segment.getStart() - 4000);
            int end = Math.min(filled, segment.getStart() + segment.getSamples().length + 5600);
            if (start >= end || segment.getSamples().length >= 6 * RATE) return new float[0];
            return java.util.Arrays.copyOfRange(history, start, end);
        }
        finally { vad.pop(); }
    }

    OfflineRecognizer prepare(boolean english) {
        int i = english ? 1 : 0;
        if (recognizers[i] == null) {
            String p = root + (english ? "en/" : "vi/");
            OfflineTransducerModelConfig transducer = OfflineTransducerModelConfig.builder()
                .setEncoder(p + "encoder.onnx").setDecoder(p + "decoder.onnx")
                .setJoiner(p + "joiner.onnx").build();
            OfflineRecognizerConfig.Builder config = OfflineRecognizerConfig.builder();
            OfflineModelConfig.Builder model = OfflineModelConfig.builder().setNumThreads(1).setDebug(false)
                .setTransducer(transducer).setTokens(p + "tokens.txt");
            if (!english) {
                model.setModelingUnit("bpe").setBpeVocab(p + "bpe.vocab");
                config.setDecodingMethod("modified_beam_search").setMaxActivePaths(6)
                    .setHotwordsFile(p + "phrases.txt").setHotwordsScore(viBoost);
            }
            recognizers[i] = new OfflineRecognizer(config.setOfflineModelConfig(model.build()).build());
        }
        return recognizers[i];
    }

    String recognize(float[] audio, boolean english) {
        if (audio.length < 1600 || audio.length > RATE * 7) return "";
        OfflineRecognizer recognizer = prepare(english);
        OfflineStream stream = recognizer.createStream();
        try {
            stream.acceptWaveform(audio, RATE);
            recognizer.decode(stream);
            return recognizer.getResult(stream).getText().trim().toLowerCase(java.util.Locale.ROOT);
        } finally { stream.release(); }
    }

    GeneratedAudio speak(String sentence, boolean english) {
        int i = english ? 1 : 0;
        if (voices[i] == null) {
            String p = root + (english ? "en/" : "vi/");
            OfflineTtsVitsModelConfig vits = OfflineTtsVitsModelConfig.builder()
                .setNoiseScale(.35f).setNoiseScaleW(.25f).setLengthScale(1.09f).setModel(p + "voice.onnx").setTokens(p + "tts.txt")
                .setDataDir(root + "espeak-ng-data").build();
            voices[i] = new OfflineTts(OfflineTtsConfig.builder().setMaxNumSentences(1)
                .setModel(OfflineTtsModelConfig.builder().setVits(vits).setNumThreads(1).setDebug(false).build()).build());
        }
        return voices[i].generate(sentence);
    }

    public void close() {
        java.util.Arrays.fill(history, 0f);
        vad.release();
        for (OfflineTts t : voices) if (t != null) t.release();
        for (OfflineRecognizer r : recognizers) if (r != null) r.release();
    }
}
