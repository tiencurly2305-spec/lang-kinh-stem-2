"""Exercise the production Java bridge against a synchronous fake Android API, offline."""
import os
from pathlib import Path
import subprocess
import tempfile

STUBS = {
    "android.Manifest": """public class Manifest {
        public static class permission { public static final String RECORD_AUDIO="audio"; }
    }""",
    "android.content.Context": """public class Context {
        public int permission;
        public Context getApplicationContext() { return this; }
        public int checkSelfPermission(String ignored) { return permission; }
    }""",
    "android.content.Intent": """public class Intent {
        public Intent(String action) {}
        public Intent putExtra(String k, Object v) { return this; }
    }""",
    "android.content.pm.PackageManager": "public class PackageManager { public static int PERMISSION_GRANTED=0; }",
    "android.os.Build": "public class Build { public static class VERSION { public static int SDK_INT=31; } }",
    "android.os.Handler": """public class Handler {
        public static Runnable timer;
        public Handler(Looper l) {}
        public boolean post(Runnable r) { r.run(); return true; }
        public boolean postDelayed(Runnable r, long ms) { timer=r; return true; }
        public void removeCallbacks(Runnable r) { if (r==timer) timer=null; }
    }""",
    "android.os.Looper": "public class Looper { public static Looper getMainLooper() { return null; } }",
    "android.os.SystemClock": """public class SystemClock {
        public static long now;
        public static long elapsedRealtime(){ return now; }
    }""",
    "android.os.Bundle": """public class Bundle {
        public float score=1;
        public java.util.ArrayList<String> getStringArrayList(String key) {
            return new java.util.ArrayList<>(java.util.Arrays.asList("xoay"));
        }
        public float[] getFloatArray(String key) { return new float[]{score}; }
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
        public boolean isNetworkConnectionRequired() { return true; }
        public java.util.Set<String> getFeatures() { return null; }
    }""",
    "android.speech.tts.TextToSpeech": """public class TextToSpeech {
        public static class Engine { public static String KEY_FEATURE_NOT_INSTALLED; }
        public interface Init { void onInit(int code); }
        public static int SUCCESS, QUEUE_FLUSH;
        public TextToSpeech(android.content.Context c, Init listener) {}
        public java.util.Set<Voice> getVoices() { return null; }
        public int setVoice(Voice v) { return 0; }
        public Voice getVoice() { return null; }
        public int speak(String t,int mode,android.os.Bundle b,String id) { throw new AssertionError(); }
        public int stop() { return 0; }
        public void shutdown() {}
    }""",
}

HARNESS = r"""
import vn.langkinhstem.aura.AuraSpeech;
import android.speech.SpeechRecognizer;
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
        AuraSpeech s = new AuraSpeech(app);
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
        check(SpeechRecognizer.starts==0,"unexpected microphone");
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
        System.out.println("PASS fake Android: permission, SDK, ASR availability/init/error, score, timer, cancel, 500/501 ms, close");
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
