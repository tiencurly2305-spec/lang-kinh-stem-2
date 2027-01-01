package vn.langkinhstem.aura;

import android.Manifest;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.media.AudioAttributes;
import android.media.AudioManager;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.PowerManager;
import android.os.SystemClock;
import android.speech.RecognitionListener;
import android.speech.RecognizerIntent;
import android.speech.SpeechRecognizer;
import android.speech.tts.TextToSpeech;
import android.speech.tts.Voice;
import android.speech.tts.UtteranceProgressListener;
import android.util.Log;
import java.lang.reflect.Method;
import java.util.function.BooleanSupplier;
import java.util.function.Consumer;
import java.util.List;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.Set;
import java.util.concurrent.atomic.AtomicLong;

/** Optional Android source for Plus. Never starts listening in the constructor. */
public final class AuraSpeech {
    private final Context app;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final AtomicLong epoch = new AtomicLong();
    private volatile boolean closed;
    // Numeric JNI contract. Queued is busy for echo suppression, but isn't audible playback.
    private static final int IDLE=0, QUEUED=1, PLAYING=2, COMPLETE=3,
        NO_ENGINE=4, NO_OFFLINE_VOICE=5, ENGINE_ERROR=6, EXPIRED=7, MUTED=8;
    private static final long INIT_MS = 10000, START_MS = 4000, PLAY_MS = 35000;
    private final boolean playback;
    private volatile long playbackTicket;
    private volatile int playbackState;
    private int engineGeneration;
    private volatile boolean canSpeak;
    private boolean initializing;
    private volatile boolean recording, modelReady, recognizerReady;
    private volatile int vietnamese; // 0 unprobed, 1 demonstrated, -1 unavailable
    private volatile long endpoint = -1;
    private volatile boolean spoken;
    private String waitingSpeech;
    private SpeechRecognizer mic;
    private TextToSpeech tts;
    private Runnable deadline, playbackDeadline;
    private long completedAt, narrationStartedAt;
    private volatile long completedEpoch;
    private boolean englishVoice;
    // Optional AAR. Missing classes do not change the V25.3 service-only path.
    private static final class Pack {
        static final Method ask = answerMethod();
        private static Method answerMethod() {
            Class<?>[] types = {Context.class, BooleanSupplier.class, String.class, Consumer.class};
            Method existing = method("ask", types);
            if (existing != null) return existing;
            try { return Class.forName("vn.langkinhstem.aura.OfflineAnswer").getMethod("ask", types); }
            catch (ReflectiveOperationException | RuntimeException | LinkageError missing) { return null; }
        }
        static final Method loaded = method("modelLoaded");
        static boolean modelAvailable() {
            if (loaded == null) return true; // pre-R42 packs only report prepared
            try { return Boolean.TRUE.equals(loaded.invoke(null)); }
            catch (ReflectiveOperationException | RuntimeException | LinkageError e) { return false; }
        }
        static final Method observed = method("captureObserved", Context.class, BooleanSupplier.class,
            boolean.class, Consumer.class, Consumer.class);
        static final Method listen = method("capture", Context.class, BooleanSupplier.class, boolean.class, Consumer.class);
        static final Method speak = method("say", Context.class, BooleanSupplier.class, String.class, boolean.class,
            Runnable.class, Consumer.class);
        private static Method method(String name, Class<?>... args) {
            try { return Class.forName("vn.langkinhstem.aura.AuraNative").getMethod(name, args); }
            catch (ReflectiveOperationException | RuntimeException | LinkageError missing) { return null; }
        }
        static boolean start(Method method, Object... args) {
            if (method == null) return false;
            try { return Boolean.TRUE.equals(method.invoke(null,args)); }
            catch (ReflectiveOperationException | RuntimeException | LinkageError missing) { return false; }
        }
    }
    private boolean unread;
    private String transcript;
    private String recognitionFailure;

    public AuraSpeech(Context context) { this(context, true); }

    public AuraSpeech(Context context, boolean playback) {
        app = context.getApplicationContext();
        this.playback = playback;
    }

    private void initialize(long id) {
        armPlayback(id, INIT_MS);
        if (initializing) return;
        initializing = true;
        int generation = ++engineGeneration;
        try {
            tts = new TextToSpeech(app, result -> ui.post(() -> configure(generation, result)));
        } catch (RuntimeException unavailable) {
            initializing = false;
            completePlayback(id, NO_ENGINE);
        }
    }

    private void configure(int generation, int result) {
        if (closed || generation != engineGeneration) return;
        initializing = false;
        int engineFailure = 0;
        if (result != TextToSpeech.SUCCESS || tts == null) engineFailure = NO_ENGINE;
        else try {
            Set<Voice> voices = tts.getVoices();
            if (voices != null) {
                List<Voice> candidates = new ArrayList<>();
                for (Voice voice : voices) if (offline(voice)) candidates.add(voice);
                candidates.sort(Comparator.comparingInt((Voice v) ->
                        !englishVoice && "VN".equals(v.getLocale().getCountry()) ? 0 : 1)
                    .thenComparing(Comparator.comparingInt(Voice::getQuality).reversed())
                    .thenComparingInt(Voice::getLatency).thenComparing(Voice::getName));
                for (Voice voice : candidates) {
                    if (tts.setVoice(voice) == TextToSpeech.SUCCESS && offline(tts.getVoice())) {
                        canSpeak = true;
                        break;
                    }
                }
            }
            if (!canSpeak) engineFailure = NO_OFFLINE_VOICE;
            else {
                // Keep the user's Android media route (including Bluetooth/headphones).
                tts.setAudioAttributes(new AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build());
                if (tts.setOnUtteranceProgressListener(new UtteranceProgressListener() {
                    public void onStart(String id) { ui.post(() -> started(id)); }
                    public void onDone(String id) { ui.post(() -> ended(id, COMPLETE)); }
                    public void onError(String id) { ui.post(() -> ended(id, ENGINE_ERROR)); }
                    @Override public void onStop(String id, boolean interrupted) {
                        ui.post(() -> ended(id, ENGINE_ERROR));
                    }
                }) != TextToSpeech.SUCCESS) {
                    canSpeak = false;
                    engineFailure = ENGINE_ERROR;
                }
            }
        } catch (RuntimeException unavailable) {
            canSpeak = false;
            engineFailure = ENGINE_ERROR;
        }
        if (!canSpeak) releaseEngine();
        long id = playbackTicket;
        if (epoch.get() != id || playbackState != QUEUED || waitingSpeech == null) return;
        if (canSpeak) narrate(id);
        else completePlayback(id, engineFailure);
    }

    private void started(String id) {
        long ticket = playbackTicket;
        if (epoch.get() != ticket || !Long.toString(ticket).equals(id) || playbackState != QUEUED) return;
        playbackState = PLAYING;
        spoken = true;
        Log.i("STEM-AURA", "tts-start-ms=" + (SystemClock.elapsedRealtime() - narrationStartedAt));
        armPlayback(ticket, PLAY_MS);
    }

    private void ended(String id, int result) {
        long ticket = playbackTicket;
        if (!Long.toString(ticket).equals(id)) return;
        // Some engines can report onDone without ever producing an onStart.
        completePlayback(ticket, result == COMPLETE && playbackState != PLAYING ? ENGINE_ERROR : result);
    }

    private void clearPlaybackDeadline() {
        if (playbackDeadline != null) ui.removeCallbacks(playbackDeadline);
        playbackDeadline = null;
    }

    private void armPlayback(long id, long millis) {
        clearPlaybackDeadline();
        playbackDeadline = () -> {
            if (epoch.get() != id || playbackTicket != id) return;
            completePlayback(id, EXPIRED);
            if (initializing) {
                initializing = false;
                engineGeneration++;
                releaseEngine();
            } else if (tts != null) try { tts.stop(); } catch (RuntimeException ignored) {}
        };
        if (!ui.postDelayed(playbackDeadline, millis)) completePlayback(id, ENGINE_ERROR);
    }

    private void completePlayback(long id, int state) {
        if (closed || epoch.get() != id || playbackTicket != id ||
            (playbackState != QUEUED && playbackState != PLAYING)) return;
        clearPlaybackDeadline();
        waitingSpeech = null;
        playbackState = state;
        Log.i("STEM-AURA", "tts-state-" + state);
    }

    public int playbackState(long ticket) {
        return !closed && epoch.get() == ticket && playbackTicket == ticket ? playbackState : IDLE;
    }

    public int mediaVolume() {
        try {
            AudioManager audio = (AudioManager) app.getSystemService(Context.AUDIO_SERVICE);
            return audio == null ? -1 : audio.getStreamVolume(AudioManager.STREAM_MUSIC);
        } catch (RuntimeException ignored) { return -1; }
    }

    private boolean offline(Voice voice) {
        return voice != null && voice.getLocale() != null && (englishVoice ? "en" : "vi").equals(voice.getLocale().getLanguage()) &&
            !voice.isNetworkConnectionRequired() &&
            (voice.getFeatures() == null || !voice.getFeatures().contains(TextToSpeech.Engine.KEY_FEATURE_NOT_INSTALLED));
    }

    private synchronized long invalidate() {
        recording = false;
        endpoint = -1;
        transcript = null;
        recognitionFailure = null;
        unread = false;
        return epoch.incrementAndGet();
    }

    private void releaseMic() {
        recording = false;
        if (deadline != null) ui.removeCallbacks(deadline);
        deadline = null;
        SpeechRecognizer old = mic;
        mic = null;
        if (old == null) return;
        try { old.cancel(); } catch (RuntimeException ignored) {}
        try { old.destroy(); } catch (RuntimeException ignored) {}
    }

    private void silence() {
        releaseMic();
        clearPlaybackDeadline();
        waitingSpeech = null;
        if (tts != null) try { tts.stop(); } catch (RuntimeException ignored) {}
    }

    // Expand unambiguous tokens only for the Vietnamese speaker. This text
    // never goes to the command router, stored cards, English practice or UI.
    static String forVoice(String input, boolean english) {
        if (english) return input;
        return input.replaceAll("(?<![\\p{L}\\p{N}])H₂O(?![\\p{L}\\p{N}])", "hát hai ô")
            .replaceAll("(?<![\\p{L}\\p{N}])CO₂(?![\\p{L}\\p{N}])", "xê ô hai")
            .replaceAll("(?<![\\p{L}\\p{N}])O₂(?![\\p{L}\\p{N}])", "ô hai")
            .replaceAll("([0-9]) *°C(?![\\p{L}\\p{N}])", "$1 độ C")
            .replaceAll("([0-9]) *cm²(?![\\p{L}\\p{N}])", "$1 xăng ti mét vuông")
            .replaceAll("([0-9]) *cm³(?![\\p{L}\\p{N}])", "$1 xăng ti mét khối");
    }

    // Positive ticket means accepted into the bounded queue, not delivered to the speaker.
    public long speak(String localText) { return speak(localText, false); }
    public long speakEnglish(String localText) { return speak(localText, true); }

    private long speak(String localText, boolean english) {
        if (closed || !playback || localText == null || localText.trim().isEmpty() || localText.length() > 500)
            return 0;
        long id = invalidate();
        playbackTicket = id;
        playbackState = QUEUED;
        boolean queued = ui.post(() -> {
            if (closed || epoch.get() != id) return;
            silence();
            if (mediaVolume() == 0) {
                completePlayback(id, MUTED);
                return;
            }
            waitingSpeech = forVoice(localText, english);
            if (englishVoice != english) {
                engineGeneration++;
                initializing = false;
                releaseEngine();
                englishVoice = english;
            }
            narrationStartedAt = SystemClock.elapsedRealtime();
            if (Pack.start(Pack.speak, app,
                (BooleanSupplier) () -> !closed && epoch.get() == id &&
                    (playbackState == QUEUED || playbackState == PLAYING),
                waitingSpeech, english,
                (Runnable) () -> ui.post(() -> started(Long.toString(id))),
                (Consumer<Boolean>) ok -> ui.post(() -> {
                    if (closed || epoch.get() != id) return;
                    if (!ok && playbackState == QUEUED) systemVoice(id);
                    else ended(Long.toString(id), ok ? COMPLETE : ENGINE_ERROR);
                }))) armPlayback(id, INIT_MS);
            else systemVoice(id);
        });
        return queued ? id : 0;
    }

    private void systemVoice(long id) {
        if (canSpeak) narrate(id);
        else initialize(id);
    }

    private void narrate(long id) {
        String text = waitingSpeech;
        waitingSpeech = null;
        try {
            if (!offline(tts.getVoice())) {
                completePlayback(id, NO_OFFLINE_VOICE);
                return;
            }
            narrationStartedAt = SystemClock.elapsedRealtime();
            armPlayback(id, START_MS);
            if (playbackState == QUEUED &&
                tts.speak(text, TextToSpeech.QUEUE_FLUSH, null, Long.toString(id)) != TextToSpeech.SUCCESS)
                completePlayback(id, ENGINE_ERROR);
        } catch (RuntimeException unavailable) { completePlayback(id, ENGINE_ERROR); }
    }

    // Each bit is independent. An installed bridge alone proves neither a model nor a live microphone.
    public static final int PERMISSION=1, SERVICE=2, ON_DEVICE=4, PACK=8, MODEL_READY=16,
        ASR_READY=32, LISTENING=64, VI_READY=128, VI_UNAVAILABLE=256, TTS_READY=512,
        PLAYBACK_OBSERVED=1024, TTS_PLAYING=2048;

    public boolean microphoneAvailable() {
        try { return !closed && app.checkSelfPermission(Manifest.permission.RECORD_AUDIO)==PackageManager.PERMISSION_GRANTED; }
        catch (RuntimeException unavailable) { return false; }
    }

    private boolean onDevice() {
        try { return Build.VERSION.SDK_INT >= 31 && SpeechRecognizer.isOnDeviceRecognitionAvailable(app); }
        catch (RuntimeException unavailable) { return false; }
    }

    public int speechStatus() {
        if (closed) return 0;
        int bits = microphoneAvailable() ? PERMISSION : 0;
        try { if (SpeechRecognizer.isRecognitionAvailable(app)) bits |= SERVICE; }
        catch (RuntimeException ignored) {}
        if (onDevice()) bits |= ON_DEVICE;
        if (Pack.listen != null || Pack.observed != null) bits |= PACK;
        if (modelReady && Pack.modelAvailable()) bits |= MODEL_READY;
        if (recognizerReady) bits |= ASR_READY;
        if (recording && (bits & PERMISSION)!=0) bits |= LISTENING;
        if (vietnamese > 0) bits |= VI_READY;
        if (vietnamese < 0) bits |= VI_UNAVAILABLE;
        if (canSpeak) bits |= TTS_READY;
        if (spoken) bits |= PLAYBACK_OBSERVED;
        if (playbackState == PLAYING && playbackTicket == epoch.get()) bits |= TTS_PLAYING;
        return bits;
    }

    public boolean listeningNow(long id) {
        return id > 0 && epoch.get()==id && completedEpoch!=id && !closed && recording;
    }

    public synchronized long endpointAge(long id) {
        return closed || epoch.get()!=id || endpoint<0 ? -1 : SystemClock.elapsedRealtime()-endpoint;
    }

    private synchronized void observe(long id, boolean english, String state) {
        if (closed || epoch.get()!=id || completedEpoch==id) return;
        if ("prepared".equals(state)) {
            modelReady = recognizerReady = true;
            // Loaded model does not prove a recognized Vietnamese utterance.
        } else if ("busy".equals(state)) {
            ui.post(() -> finish(id, null, "busy"));
        } else if ("recording".equals(state)) recording = recognizerReady = true;
        else if ("endpoint".equals(state)) {
            recording = false;
            endpoint = SystemClock.elapsedRealtime();
        } else if ("stopped".equals(state)) recording = false;
    }

    public int thermalStatus() {
        if (Build.VERSION.SDK_INT < 29) return -1;
        try {
            PowerManager power = (PowerManager) app.getSystemService(Context.POWER_SERVICE);
            return power == null ? -1 : power.getCurrentThermalStatus();
        } catch (RuntimeException unavailable) { return -1; }
    }

    // Positive ticket for this press. No permission prompt, general recognizer or cloud fallback.
    public long askLocal(String prompt) {
        if (closed || prompt == null || prompt.length()>850 || Pack.ask==null || thermalStatus()>=2) return 0;
        long id=invalidate();
        boolean ok=Pack.start(Pack.ask,app,
            (BooleanSupplier) () -> !closed && epoch.get()==id && completedEpoch!=id,
            prompt,(Consumer<String>) answer -> ui.post(() -> {
                if (epoch.get()!=id || closed) return;
                if (answer==null || answer.isEmpty() || answer.length()>240) finish(id,null,"no-result");
                else finish(id,answer,null);
            }));
        return ok ? id : 0;
    }

    public long listen() { return listen(false); }

    public long listen(boolean standby) { return listen(standby, false); }
    public long listenEnglish(boolean standby) { return listen(standby, true); }

    private long listen(boolean standby, boolean english) {
        if (closed) return 0;
        long id = invalidate();
        boolean queued = ui.post(() -> {
            if (closed || epoch.get() != id) return;
            silence();
            try {
                if (!microphoneAvailable()) {
                    Log.i("STEM-AURA", "on-device-mic-unavailable");
                    finish(id, null, "mic-unavailable");
                    return;
                }
                BooleanSupplier live = () -> !closed && epoch.get() == id && completedEpoch != id;
                Consumer<String> done = text -> ui.post(() -> {
                    if (!live.getAsBoolean()) return;
                    if (!microphoneAvailable()) { finish(id, null, "mic-unavailable"); return; }
                    if (text == null) { systemListen(id, standby, english); return; }
                    if (text.isEmpty() || text.length() > 240) finish(id, null, "no-result");
                    else { if (!english) vietnamese = 1; finish(id, text, null); }
                });
                Consumer<String> state = name -> observe(id, english, name);
                if (Pack.observed != null ? Pack.start(Pack.observed, app, live, english, done, state)
                    : Pack.start(Pack.listen, app, live, english, done)) {
                    deadline = () -> finish(id, null, "timeout");
                    if (!ui.postDelayed(deadline, 8000)) finish(id, null, "service-error");
                    return;
                }
                systemListen(id, standby, english);
            } catch (RuntimeException unavailable) { finish(id, null, "service-error"); }
        });
        return queued ? id : 0;
    }

    private void systemListen(long id, boolean standby, boolean english) {
            try {
                if (Build.VERSION.SDK_INT < 31 || !SpeechRecognizer.isOnDeviceRecognitionAvailable(app)) {
                    finish(id, null, "offline-unavailable");
                    return;
                }
                mic = SpeechRecognizer.createOnDeviceSpeechRecognizer(app);
                mic.setRecognitionListener(new Listener(id, standby, english));
                Intent i = new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH);
                i.putExtra(RecognizerIntent.EXTRA_LANGUAGE, english ? "en-US" : "vi-VN");
                i.putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM);
                i.putExtra(RecognizerIntent.EXTRA_PREFER_OFFLINE, true);
                i.putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, false);
                i.putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 1);
                boolean needsTimer = deadline == null;
                if (needsTimer) deadline = () -> {
                    if (!standby) Log.i("STEM-AURA", "asr-timeout");
                    finish(id, null, "timeout");
                };
                if (needsTimer && !ui.postDelayed(deadline, standby ? 5000 : 8000)) {
                    finish(id, null, "service-error");
                    return;
                }
                mic.startListening(i);
            } catch (RuntimeException unavailable) {
                Log.i("STEM-AURA", "asr-init-failed");
                finish(id, null, "service-error");
            }
    }

    private void finish(long id, String text, String failure) {
        synchronized (this) {
            if (closed || epoch.get() != id || completedEpoch == id) return;
            completedEpoch = id;
            unread = true;
            completedAt = SystemClock.elapsedRealtime();
            transcript = text;
            recognitionFailure = failure;
        }
        releaseMic();
    }

    // null = pending or consumed. !reason = terminal failure without a transcript.
    // The owner consumes each terminal event once, even if there was no recognizer.
    public synchronized String take(long id) {
        if (closed || id != epoch.get() || completedEpoch != id || !unread) return null;
        unread = false;
        long age = SystemClock.elapsedRealtime() - completedAt;
        String text = transcript;
        transcript = null;
        String failure = recognitionFailure;
        recognitionFailure = null;
        return text != null && age >= 0 && age <= 500 ? age + "\n" + text :
            "!" + (failure == null ? "no-result" : failure);
    }

    public void cancel() {
        long id = invalidate();
        ui.post(() -> { if (epoch.get() == id) silence(); });
    }

    private void releaseEngine() {
        if (tts != null) try { tts.shutdown(); } catch (RuntimeException ignored) {}
        tts = null;
        canSpeak = false;
    }

    public void close() {
        closed = true;
        invalidate();
        ui.post(() -> {
            silence();
            releaseEngine();
        });
    }

    private final class Listener implements RecognitionListener {
        final long id;
        final boolean standby, english;
        long speechEnd = -1;
        Listener(long ticket, boolean standby, boolean english) { id = ticket; this.standby = standby; this.english = english; }
        public void onResults(Bundle result) {
            List<String> list = result == null ? null : result.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION);
            float[] scores = result == null ? null : result.getFloatArray(SpeechRecognizer.CONFIDENCE_SCORES);
            String text = list != null && list.size() == 1 ? list.get(0) : null;
            // Android engines may omit confidence or use -1. Exact local matching
            // and explicit confirmation still apply to every command.
            boolean usable = scores == null || scores.length == 0 ||
                (scores.length == 1 && (scores[0] == -1f || (scores[0] >= .8f && scores[0] <= 1f)));
            boolean accepted = usable && text != null && !text.trim().isEmpty() && text.length() <= 240;
            if (!english && accepted && epoch.get() == id && completedEpoch != id) vietnamese = 1;
            if (!standby) {
                Log.i("STEM-AURA", accepted ? "asr-result" : "asr-result-rejected");
                if (accepted && speechEnd >= 0 && epoch.get() == id)
                    Log.i("STEM-AURA", "asr-result-ms=" + (SystemClock.elapsedRealtime() - speechEnd));
            }
            finish(id, accepted ? text : null, accepted ? null : "no-result");
        }
        public void onError(int code) {
            String reason;
            switch (code) {
                case SpeechRecognizer.ERROR_LANGUAGE_NOT_SUPPORTED:
                case SpeechRecognizer.ERROR_LANGUAGE_UNAVAILABLE: reason = "vi-unavailable"; break;
                case SpeechRecognizer.ERROR_INSUFFICIENT_PERMISSIONS: reason = "mic-unavailable"; break;
                case SpeechRecognizer.ERROR_NO_MATCH:
                case SpeechRecognizer.ERROR_SPEECH_TIMEOUT: reason = "no-result"; break;
                case SpeechRecognizer.ERROR_RECOGNIZER_BUSY: reason = "busy"; break;
                default: reason = "service-error"; break;
            }
            if ("vi-unavailable".equals(reason)) {
                if (english) reason = "en-unavailable";
                else if (epoch.get() == id && completedEpoch != id) vietnamese = -1;
            }
            if (!standby || "vi-unavailable".equals(reason)) Log.i("STEM-AURA", "asr-" + reason);
            finish(id, null, reason);
        }
        public void onReadyForSpeech(Bundle b) { observe(id, english, "recording"); }
        public void onBeginningOfSpeech() {}
        public void onRmsChanged(float db) {}
        public void onBufferReceived(byte[] bytes) {}
        public void onEndOfSpeech() { speechEnd = SystemClock.elapsedRealtime(); observe(id, english, "endpoint"); }
        public void onPartialResults(Bundle b) {}
        public void onEvent(int event, Bundle b) {}
    }
}
