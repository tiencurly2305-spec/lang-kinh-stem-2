package vn.langkinhstem.aura;

import android.Manifest;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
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
import java.util.List;
import java.util.Set;
import java.util.concurrent.atomic.AtomicLong;

/** Optional Android source for Plus. Never starts listening in the constructor. */
public final class AuraSpeech {
    private final Context app;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final AtomicLong epoch = new AtomicLong();
    private volatile boolean closed;
    private volatile boolean canSpeak, voiceInitialized;
    private volatile long narrationUntil;
    private String waitingSpeech;
    private long waitingEpoch;
    private long waitingUntil;
    private SpeechRecognizer mic;
    private TextToSpeech tts;
    private Runnable deadline;
    private long completedAt;
    private long narrationStartedAt;
    private long completedEpoch;
    private boolean unread;
    private String transcript;

    public AuraSpeech(Context context) { this(context, true); }

    public AuraSpeech(Context context, boolean playback) {
        app = context.getApplicationContext();
        if (!playback) {
            voiceInitialized = true;
            return;
        }
        ui.post(() -> {
            if (closed) return;
            try {
                tts = new TextToSpeech(app, result -> ui.post(() -> configure(result)));
            } catch (RuntimeException unavailable) { voiceInitialized = true; }
        });
    }

    private void configure(int result) {
        if (closed) return;
        try {
            if (result == TextToSpeech.SUCCESS && tts != null) {
                Set<Voice> voices = tts.getVoices();
                if (voices != null)
                    for (Voice v : voices) {
                        if (offline(v) && tts.setVoice(v) == TextToSpeech.SUCCESS && offline(tts.getVoice())) {
                            canSpeak = true;
                            break;
                        }
                    }
                if (canSpeak) tts.setOnUtteranceProgressListener(new UtteranceProgressListener() {
                    public void onStart(String id) {
                        ui.post(() -> {
                            if (Long.toString(epoch.get()).equals(id))
                                Log.i("STEM-AURA", "tts-start-ms=" + (SystemClock.elapsedRealtime() - narrationStartedAt));
                        });
                    }
                    public void onDone(String id) { ui.post(() -> endNarration(id)); }
                    public void onError(String id) { ui.post(() -> endNarration(id)); }
                });
            }
        } catch (RuntimeException unavailable) { canSpeak = false; }
        voiceInitialized = true;
        String text = waitingSpeech;
        waitingSpeech = null;
        if (text != null && waitingEpoch == epoch.get() && SystemClock.elapsedRealtime() <= waitingUntil)
            narrate(waitingEpoch, text);
        else narrationUntil = 0;
    }

    private void endNarration(String id) {
        if (Long.toString(epoch.get()).equals(id)) narrationUntil = 0;
    }

    public boolean narrating() {
        return !closed && SystemClock.elapsedRealtime() < narrationUntil;
    }

    private static boolean offline(Voice v) {
        return v != null && "vi".equals(v.getLocale().getLanguage()) &&
            !v.isNetworkConnectionRequired() &&
            (v.getFeatures() == null || !v.getFeatures().contains(TextToSpeech.Engine.KEY_FEATURE_NOT_INSTALLED));
    }

    public boolean voiceReady() { return canSpeak && !closed; }

    private synchronized long invalidate() {
        transcript = null;
        unread = false;
        narrationUntil = 0;
        return epoch.incrementAndGet();
    }

    private void releaseMic() {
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
        waitingSpeech = null;
        if (tts != null) try { tts.stop(); } catch (RuntimeException ignored) {}
    }

    // Only pass curated local text. The app still shows the card if no local voice exists.
    public boolean speak(String localText) {
        if (closed || (voiceInitialized && !canSpeak) ||
            localText == null || localText.trim().isEmpty() || localText.length() > 500) return false;
        long id = invalidate();
        return ui.post(() -> {
            if (closed || epoch.get() != id) return;
            silence();
            if (voiceInitialized) {
                narrate(id, localText);
            } else {
                waitingEpoch = id;
                waitingSpeech = localText;
                waitingUntil = SystemClock.elapsedRealtime() + 1500;
                narrationUntil = waitingUntil;
            }
        });
    }

    private void narrate(long id, String text) {
        narrationUntil = 0;
        if (!canSpeak) return;
        try {
            if (!offline(tts.getVoice())) return;
            narrationStartedAt = SystemClock.elapsedRealtime();
            narrationUntil = narrationStartedAt + 35000;
            if (tts.speak(text, TextToSpeech.QUEUE_FLUSH, null, Long.toString(id)) != TextToSpeech.SUCCESS)
                narrationUntil = 0;
        } catch (RuntimeException unavailable) { narrationUntil = 0; }
    }

    public boolean microphoneAvailable() {
        try {
            return !closed && Build.VERSION.SDK_INT >= 31 &&
                app.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED &&
                SpeechRecognizer.isOnDeviceRecognitionAvailable(app);
        } catch (RuntimeException unavailable) {
            return false;
        }
    }

    public int thermalStatus() {
        if (Build.VERSION.SDK_INT < 29) return -1;
        try {
            PowerManager power = (PowerManager) app.getSystemService(Context.POWER_SERVICE);
            return power == null ? -1 : power.getCurrentThermalStatus();
        } catch (RuntimeException unavailable) { return -1; }
    }

    // Positive ticket for this press. No permission prompt, general recognizer or cloud fallback.
    public long listen() { return listen(false); }

    public long listen(boolean standby) {
        if (closed) return 0;
        long id = invalidate();
        boolean queued = ui.post(() -> {
            if (closed || epoch.get() != id) return;
            silence();
            try {
                if (!microphoneAvailable()) {
                    Log.i("STEM-AURA", "on-device-mic-unavailable");
                    finish(id, null);
                    return;
                }
                mic = SpeechRecognizer.createOnDeviceSpeechRecognizer(app);
                mic.setRecognitionListener(new Listener(id, standby));
                Intent i = new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH);
                i.putExtra(RecognizerIntent.EXTRA_LANGUAGE, "vi-VN");
                i.putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM);
                i.putExtra(RecognizerIntent.EXTRA_PREFER_OFFLINE, true);
                i.putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, false);
                i.putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 1);
                deadline = () -> {
                    if (!standby) Log.i("STEM-AURA", "asr-timeout");
                    finish(id, null);
                };
                if (!ui.postDelayed(deadline, standby ? 5000 : 8000)) {
                    finish(id, null);
                    return;
                }
                mic.startListening(i);
            } catch (RuntimeException unavailable) {
                Log.i("STEM-AURA", "asr-init-failed");
                finish(id, null);
            }
        });
        return queued ? id : 0;
    }

    private void finish(long id, String text) {
        synchronized (this) {
            if (closed || epoch.get() != id || completedEpoch == id) return;
            completedEpoch = id;
            unread = true;
            completedAt = SystemClock.elapsedRealtime();
            transcript = text;
        }
        releaseMic();
    }

    // null = pending or already consumed. Empty = terminal without usable speech.
    // The owner consumes each terminal event once, even if there was no recognizer.
    public synchronized String take(long id) {
        if (closed || id != epoch.get() || completedEpoch != id || !unread) return null;
        unread = false;
        long age = SystemClock.elapsedRealtime() - completedAt;
        String text = transcript;
        transcript = null;
        return text != null && age >= 0 && age <= 500 ? age + "\n" + text : "";
    }

    public void cancel() {
        long id = invalidate();
        ui.post(() -> { if (epoch.get() == id) silence(); });
    }

    public void close() {
        closed = true;
        invalidate();
        ui.post(() -> {
            silence();
            if (tts != null) try { tts.shutdown(); } catch (RuntimeException ignored) {}
            tts = null;
        });
    }

    private final class Listener implements RecognitionListener {
        final long id;
        final boolean standby;
        long speechEnd = -1;
        Listener(long ticket, boolean standby) { id = ticket; this.standby = standby; }
        public void onResults(Bundle result) {
            List<String> list = result == null ? null : result.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION);
            float[] scores = result == null ? null : result.getFloatArray(SpeechRecognizer.CONFIDENCE_SCORES);
            String text = list != null && list.size() == 1 ? list.get(0) : null;
            // Android engines may omit confidence or use -1. Exact local matching
            // and explicit confirmation still apply to every command.
            boolean usable = scores == null || scores.length == 0 ||
                (scores.length == 1 && (scores[0] == -1f || (scores[0] >= .8f && scores[0] <= 1f)));
            boolean accepted = usable && text != null && !text.trim().isEmpty() && text.length() <= 240;
            if (!standby) {
                Log.i("STEM-AURA", accepted ? "asr-result" : "asr-result-rejected");
                if (accepted && speechEnd >= 0 && epoch.get() == id)
                    Log.i("STEM-AURA", "asr-result-ms=" + (SystemClock.elapsedRealtime() - speechEnd));
            }
            finish(id, accepted ? text : null);
        }
        public void onError(int code) {
            if (!standby) Log.i("STEM-AURA", "asr-error-" + code);
            finish(id, null);
        }
        public void onReadyForSpeech(Bundle b) {}
        public void onBeginningOfSpeech() {}
        public void onRmsChanged(float db) {}
        public void onBufferReceived(byte[] bytes) {}
        public void onEndOfSpeech() { speechEnd = SystemClock.elapsedRealtime(); }
        public void onPartialResults(Bundle b) {}
        public void onEvent(int event, Bundle b) {}
    }
}
