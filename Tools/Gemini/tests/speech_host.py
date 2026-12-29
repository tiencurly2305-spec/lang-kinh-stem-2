"""Exercise the production Java bridge against a synchronous fake Android API, offline."""
import os
from pathlib import Path
import subprocess
import tempfile

STUBS = {
    "android.util.Log": """public class Log { public static int i(String tag, String event) { return 0; } }""",
    "android.Manifest": """public class Manifest {
        public static class permission { public static final String RECORD_AUDIO="audio"; }
    }""",
    "android.content.Context": """public class Context {
        public int permission;
        public static final String POWER_SERVICE = "power";
        public Object getSystemService(String ignored) { return new android.os.PowerManager(); }
        public Context getApplicationContext() { return this; }
        public int checkSelfPermission(String ignored) { return permission; }
    }""",
    "android.content.Intent": """public class Intent {
        public Intent(String action) {}
        public Intent putExtra(String k, Object v) { return this; }
    }""",
    "android.content.pm.PackageManager": "public class PackageManager { public static int PERMISSION_GRANTED=0; }",
    "android.os.Build": "public class Build { public static class VERSION { public static int SDK_INT=31; } }",
    "android.os.PowerManager": """public class PowerManager {
        public static int thermal;
        public int getCurrentThermalStatus() { return thermal; }
    }""",
    "android.os.Handler": """public class Handler {
        public static Runnable timer;
        public static long delay;
        public Handler(Looper l) {}
        public boolean post(Runnable r) { r.run(); return true; }
        public boolean postDelayed(Runnable r, long ms) { timer=r; delay=ms; return true; }
        public void removeCallbacks(Runnable r) { if (r==timer) timer=null; }
    }""",
    "android.os.Looper": "public class Looper { public static Looper getMainLooper() { return null; } }",
    "android.os.SystemClock": """public class SystemClock {
        public static long now;
        public static long elapsedRealtime(){ return now; }
    }""",
    "android.os.Bundle": """public class Bundle {
        public float score=1;
        public boolean omitConfidence;
        public java.util.ArrayList<String> getStringArrayList(String key) {
            return new java.util.ArrayList<>(java.util.Arrays.asList("xoay"));
        }
        public float[] getFloatArray(String key) { return omitConfidence ? null : new float[]{score}; }
    }""",
    "android.speech.RecognitionListener": """public interface RecognitionListener {
        void onResults(android.os.Bundle b);
        void onError(int code);
        void onReadyForSpeech(android.os.Bundle b);
        void onBeginningOfSpeech();
        void onRmsChanged(float db);
        void onBufferReceived(byte[] bytes);
        void onEndOfSpeech();
        void onPartialResults(android.os.Bundle b);
        void onEvent(int event, android.os.Bundle b);
    }""",
    "android.speech.RecognizerIntent": """public class RecognizerIntent {
        public static String ACTION_RECOGNIZE_SPEECH, EXTRA_LANGUAGE, EXTRA_LANGUAGE_MODEL,
            LANGUAGE_MODEL_FREE_FORM, EXTRA_PREFER_OFFLINE, EXTRA_PARTIAL_RESULTS, EXTRA_MAX_RESULTS;
    }""",
    "android.speech.SpeechRecognizer": """public class SpeechRecognizer {
        public static String RESULTS_RECOGNITION, CONFIDENCE_SCORES;
        public static RecognitionListener callback;
        public static boolean available=true, broken;
        public static int starts, releases;
        public static boolean isOnDeviceRecognitionAvailable(android.content.Context c) { return available; }
        public static SpeechRecognizer createOnDeviceSpeechRecognizer(android.content.Context c) {
            if (broken) throw new IllegalStateException();
            return new SpeechRecognizer();
        }
        public void setRecognitionListener(RecognitionListener l) { callback=l; }
        public void startListening(android.content.Intent i) { starts++; }
        public void cancel() {}
        public void destroy() { releases++; }
    }""",
    "android.speech.tts.Voice": """public class Voice {
        public java.util.Locale getLocale(){ return java.util.Locale.forLanguageTag("vi"); }
        public static boolean network;
        public boolean isNetworkConnectionRequired() { return network; }
        public java.util.Set<String> getFeatures() { return null; }
    }""",
    "android.speech.tts.UtteranceProgressListener": """public abstract class UtteranceProgressListener {
        public abstract void onStart(String id);
        public abstract void onDone(String id);
        public abstract void onError(String id);
    }""",
    "android.speech.tts.TextToSpeech": """public class TextToSpeech {
        public static class Engine { public static String KEY_FEATURE_NOT_INSTALLED; }
        public interface Init { void onInit(int code); }
        public static int SUCCESS, QUEUE_FLUSH;
        public static Init setup;
        public static int spoken;
        public static UtteranceProgressListener progress;
        public static String utterance;
        private Voice voice;
        public TextToSpeech(android.content.Context c, Init listener) { setup=listener; }
        public java.util.Set<Voice> getVoices() { return java.util.Collections.singleton(new Voice()); }
        public int setVoice(Voice v) { voice=v; return 0; }
        public Voice getVoice() { return voice; }
        public int setOnUtteranceProgressListener(UtteranceProgressListener callback) { progress=callback; return 0; }
        public int speak(String t,int mode,android.os.Bundle b,String id) { spoken++; utterance=id; return 0; }
        public int stop() { return 0; }
        public void shutdown() {}
    }""",
}

HARNESS = r"""
import vn.langkinhstem.aura.AuraSpeech;
import android.speech.SpeechRecognizer;
import android.speech.tts.TextToSpeech;
import android.speech.tts.Voice;
import android.os.*;
class SpeechHost {
    static void check(boolean value, String name) {
        if (!value) throw new AssertionError(name);
    }
    static void terminal(AuraSpeech s, long ticket, String label) {
        check("".equals(s.take(ticket)),label);
        check(s.take(ticket)==null,"terminal replay");
    }
    public static void main(String[] args) {
        android.content.Context app = new android.content.Context();
        TextToSpeech.Init beforeWake = TextToSpeech.setup;
        AuraSpeech wake = new AuraSpeech(app, false);
        check(TextToSpeech.setup == beforeWake && !wake.voiceReady(),"wake allocates no TTS session");
        PowerManager.thermal = 3;
        check(wake.thermalStatus() == 3, "reads Android thermal status");
        PowerManager.thermal = 0;
        wake.listen(true);
        check(Handler.delay == 5000, "bounded wake window");
        wake.close();
        SpeechRecognizer.starts = 0;
        SpeechRecognizer.releases = 0;
        AuraSpeech s = new AuraSpeech(app);
        check(s.speak("Tim có bốn ngăn") && s.narrating() && TextToSpeech.spoken==0,"read queued");
        TextToSpeech.setup.onInit(0);
        check(TextToSpeech.spoken==1 && s.narrating(),"first read after initialization");
        String first = TextToSpeech.utterance;
        check(s.speak("Tâm thất trái") && TextToSpeech.spoken==2,"another local read");
        TextToSpeech.progress.onDone(first);
        check(s.narrating(),"old TTS event");
        TextToSpeech.progress.onDone(TextToSpeech.utterance);
        check(!s.narrating(),"speech complete");
        AuraSpeech cancelled = new AuraSpeech(app);
        check(cancelled.speak("Đọc thử"),"cold start");
        cancelled.cancel();
        TextToSpeech.setup.onInit(0);
        check(TextToSpeech.spoken==2 && !cancelled.narrating(),"cancel queued answer");
        cancelled.close();
        AuraSpeech expired = new AuraSpeech(app);
        expired.speak("Đọc thử");
        SystemClock.now+=1501;
        TextToSpeech.setup.onInit(0);
        check(TextToSpeech.spoken==2 && !expired.narrating(),"expire queued answer");
        expired.close();
        Voice.network=true;
        AuraSpeech offlineOnly = new AuraSpeech(app);
        TextToSpeech.setup.onInit(0);
        check(!offlineOnly.speak("Đọc thử"),"refuse network voice");
        offlineOnly.close();
        Voice.network=false;
        app.permission=-1;
        terminal(s,s.listen(),"permission denied still waiting");
        app.permission=0;
        Build.VERSION.SDK_INT=30;
        terminal(s,s.listen(),"unsupported SDK");
        Build.VERSION.SDK_INT=31;
        SpeechRecognizer.available=false;
        terminal(s,s.listen(),"no local recognizer");
        SpeechRecognizer.available=true;
        SpeechRecognizer.broken=true;
        terminal(s,s.listen(),"creation failed");
        SpeechRecognizer.broken=false;
        check(s.microphoneAvailable() && SpeechRecognizer.starts==0,"mic warm without capture");
        long id=s.listen();
        check(s.take(id)==null,"listening");
        SpeechRecognizer.callback.onError(7);
        terminal(s,id,"ASR error");
        id=s.listen();
        Bundle b=new Bundle();
        b.score=.3f;
        SpeechRecognizer.callback.onResults(b);
        terminal(s,id,"low confidence");
        id=s.listen();
        b.omitConfidence=true;
        SpeechRecognizer.callback.onResults(b);
        check("0\nxoay".equals(s.take(id)), "one result without optional Android confidence");
        id=s.listen();
        Handler.timer.run();
        terminal(s,id,"timeout");
        id=s.listen();
        android.speech.RecognitionListener old=SpeechRecognizer.callback;
        s.cancel();
        long next=s.listen();
        old.onResults(new Bundle());
        check(s.take(id)==null && s.take(next)==null,"cancelled or foreign callback");
        SpeechRecognizer.callback.onResults(new Bundle());
        SpeechRecognizer.callback.onError(7);
        SystemClock.now+=500;
        check("500\nxoay".equals(s.take(next)) && s.take(next)==null,"age and single read");
        id=s.listen();
        SpeechRecognizer.callback.onResults(new Bundle());
        SystemClock.now+=501;
        terminal(s,id,"stale final");
        id=s.listen();
        s.close();
        check(s.take(id)==null && s.listen()==0,"closed");
        check(SpeechRecognizer.starts==SpeechRecognizer.releases && Handler.timer==null,"resource leak");
        System.out.println("PASS fake Android TTS first read/cancel/expiry/voice and ASR: permission, SDK, ASR availability/init/error, score, timer, cancel, 500/501 ms, close");
    }
}
"""


def main():
    ecj = os.getenv("ECJ_JAR")
    compiler = ["java", "-jar", ecj, "-1.8"] if ecj else ["javac"]
    source = Path(__file__).resolve().parents[3] / "Assets/Plugins/Android/AuraSpeech.java"
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        for name, body in STUBS.items():
            package, _, cls = name.rpartition(".")
            (root / (cls + ".java")).write_text("package " + package + ";\n" + body, encoding="utf-8")
        (root / "SpeechHost.java").write_text(HARNESS, encoding="utf-8")
        subprocess.run([*compiler, "-proc:none", "-encoding", "UTF-8", "-d", root, source,
                        *root.glob("*.java")], check=True)
        subprocess.run(["java", "-cp", root, "SpeechHost"], check=True)


if __name__ == "__main__":
    main()
