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
        public static final String AUDIO_SERVICE = "audio";
        public Object getSystemService(String service) {
            return AUDIO_SERVICE.equals(service) ? new android.media.AudioManager() : new android.os.PowerManager();
        }
        public Context getApplicationContext() { return this; }
        public int checkSelfPermission(String ignored) { return permission; }
    }""",
    "android.content.Intent": """public class Intent {
        public Intent(String action) {}
        public Intent putExtra(String k, Object v) { return this; }
    }""",
    "android.content.pm.PackageManager": "public class PackageManager { public static int PERMISSION_GRANTED=0; }",
    "android.media.AudioManager": """public class AudioManager {
        public static final int STREAM_MUSIC=3;
        public static int volume=5;
        public int getStreamVolume(int stream) { return volume; }
    }""",
    "android.media.AudioAttributes": """public class AudioAttributes {
        public static final int USAGE_MEDIA=1, CONTENT_TYPE_SPEECH=1;
        public static class Builder {
            public Builder setUsage(int u) { return this; }
            public Builder setContentType(int t) { return this; }
            public AudioAttributes build() { return new AudioAttributes(); }
        }
    }""",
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
        public static boolean isRecognitionAvailable(android.content.Context ignored) {return available;}
        public static String RESULTS_RECOGNITION, CONFIDENCE_SCORES;
        public static final int ERROR_SPEECH_TIMEOUT=6, ERROR_NO_MATCH=7, ERROR_RECOGNIZER_BUSY=8,
            ERROR_INSUFFICIENT_PERMISSIONS=9, ERROR_LANGUAGE_NOT_SUPPORTED=12, ERROR_LANGUAGE_UNAVAILABLE=13;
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
        final String tag;
        public Voice(String tag) {this.tag=tag;}
        public int getQuality(){return tag.equals("vi")?500:400;}
        public int getLatency(){return 100;}
        public String getName(){return tag;}
        public java.util.Locale getLocale(){ return java.util.Locale.forLanguageTag(tag); }
        public static boolean network;
        public boolean isNetworkConnectionRequired() { return network; }
        public java.util.Set<String> getFeatures() { return null; }
    }""",
    "android.speech.tts.UtteranceProgressListener": """public abstract class UtteranceProgressListener {
        public abstract void onStart(String id);
        public abstract void onDone(String id);
        public abstract void onError(String id);
        public void onStop(String id, boolean interrupted) {}
    }""",
    "android.speech.tts.TextToSpeech": """public class TextToSpeech {
        public static class Engine { public static String KEY_FEATURE_NOT_INSTALLED; }
        public interface Init { void onInit(int code); }
        public static int SUCCESS, QUEUE_FLUSH;
        public static Init setup;
        public static int spoken; public static String chosen, phrase;
        public static UtteranceProgressListener progress;
        public static String utterance;
        private Voice voice;
        public TextToSpeech(android.content.Context c, Init listener) { setup=listener; }
        public java.util.Set<Voice> getVoices() { return new java.util.HashSet<>(java.util.Arrays.asList(new Voice("vi"),new Voice("vi-VN"))); }
        public int setVoice(Voice v) { voice=v; chosen=v.getName(); return 0; }
        public Voice getVoice() { return voice; }
        public int setAudioAttributes(android.media.AudioAttributes a) { return 0; }
        public int setOnUtteranceProgressListener(UtteranceProgressListener callback) { progress=callback; return 0; }
        public int speak(String t,int mode,android.os.Bundle b,String id) { spoken++; utterance=id; phrase=t; return 0; }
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
    static void terminal(AuraSpeech s, long ticket, String reason) {
        check(("!" + reason).equals(s.take(ticket)),reason);
        check(s.take(ticket)==null,"terminal replay");
    }
    public static void main(String[] args) {
        android.content.Context app = new android.content.Context();
        TextToSpeech.Init beforeWake = TextToSpeech.setup;
        AuraSpeech wake = new AuraSpeech(app, false);
        check(TextToSpeech.setup == beforeWake && wake.speak("Không đọc") == 0,"wake allocates no TTS session");
        PowerManager.thermal = 3;
        check(wake.thermalStatus() == 3, "reads Android thermal status");
        PowerManager.thermal = 0;
        wake.listen(true);
        check(Handler.delay == 5000, "bounded wake window");
        wake.close();
        SpeechRecognizer.starts = 0;
        SpeechRecognizer.releases = 0;
        AuraSpeech s = new AuraSpeech(app);
        long line=s.speak("H₂O ở 25°C. CO₂ và O₂. 3 cm², 2cm³. H₂O₂.");
        check(line > 0 && s.playbackState(line)==1 && TextToSpeech.spoken==0,"read queued, not audible");
        SystemClock.now+=3200;
        TextToSpeech.setup.onInit(0);
        check(TextToSpeech.spoken==1 && s.playbackState(line)==1,"slow engine queues sentence after 1.5 seconds");
        check("vi-VN".equals(TextToSpeech.chosen),"prefer installed Vietnamese voice");
        check("hát hai ô ở 25 độ C. xê ô hai và ô hai. 3 xăng ti mét vuông, 2 xăng ti mét khối. H₂O₂.".equals(TextToSpeech.phrase),"VI pronunciation");
        String first = TextToSpeech.utterance;
        TextToSpeech.progress.onStart(first);
        check(s.playbackState(line)==2,"only native onStart is playing");
        TextToSpeech.progress.onDone(first);
        check(s.playbackState(line)==3 && Handler.timer==null,"onDone retires the deadline");

        long second=s.speak("Tâm thất trái");
        TextToSpeech.progress.onDone(first);
        check(s.playbackState(second)==1,"old TTS event cannot change the current ticket");
        TextToSpeech.progress.onDone(TextToSpeech.utterance);
        check(s.playbackState(second)==6,"onDone without onStart is an error");
        second=s.speak("Đọc thử");
        TextToSpeech.progress.onError(TextToSpeech.utterance);
        check(s.playbackState(second)==6,"engine error is distinct");
        second=s.speak("Đọc thử");
        TextToSpeech.progress.onStop(TextToSpeech.utterance,true);
        check(s.playbackState(second)==6,"engine interruption is not completion");
        second=s.speak("Đọc thử");
        check(Handler.delay==4000,"bounded start");
        Handler.timer.run();
        check(s.playbackState(second)==7,"expire a queued line without onStart");
        TextToSpeech.progress.onStart(TextToSpeech.utterance);
        check(s.playbackState(second)==7,"ignore late start after expiry");
        second=s.speak("Đọc thử");
        TextToSpeech.progress.onStart(TextToSpeech.utterance);
        check(Handler.delay==35000,"bounded playing");
        Handler.timer.run();
        check(s.playbackState(second)==7,"expire after start when done never arrives");
        int spokenBefore=TextToSpeech.spoken;
        AuraSpeech cancelled=new AuraSpeech(app);
        long cancelledLine=cancelled.speak("Đọc thử");
        cancelled.cancel();
        TextToSpeech.setup.onInit(0);
        check(TextToSpeech.spoken==spokenBefore && cancelled.playbackState(cancelledLine)==0,"cancel queued answer");
        cancelled.close();
        AuraSpeech expired=new AuraSpeech(app);
        long expiringLine=expired.speak("Đọc thử");
        TextToSpeech.Init expiredInit=TextToSpeech.setup;
        check(Handler.delay==10000,"bounded cold start");
        Handler.timer.run();
        check(expired.playbackState(expiringLine)==7,"cold init expiry");
        long freshLine=expired.speak("Thử lại");
        expiredInit.onInit(0);
        check(TextToSpeech.spoken==spokenBefore && expired.playbackState(freshLine)==1,"ignore old init");
        TextToSpeech.setup.onInit(0);
        check(TextToSpeech.spoken==spokenBefore+1,"restart engine after cold timeout");
        expired.close();

        Voice.network=true;
        AuraSpeech offlineOnly=new AuraSpeech(app);
        long offlineLine=offlineOnly.speak("Đọc thử");
        TextToSpeech.setup.onInit(0);
        check(offlineOnly.playbackState(offlineLine)==5,"refuse network voice");
        offlineOnly.close();
        Voice.network=false;
        AuraSpeech missingEngine=new AuraSpeech(app);
        long missingLine=missingEngine.speak("Đọc thử");
        TextToSpeech.setup.onInit(-1);
        check(missingEngine.playbackState(missingLine)==4,"report missing engine");
        missingEngine.close();
        android.media.AudioManager.volume=0;
        long muted=s.speak("Im lặng");
        check(s.mediaVolume()==0 && s.playbackState(muted)==8,"media volume zero");
        android.media.AudioManager.volume=5;
        app.permission=-1;
        terminal(s,s.listen(),"mic-unavailable");
        app.permission=0;
        Build.VERSION.SDK_INT=30;
        check(s.microphoneAvailable() && (s.speechStatus() & AuraSpeech.ON_DEVICE)==0,"permission separate from service");
        terminal(s,s.listen(),"offline-unavailable");
        Build.VERSION.SDK_INT=31;
        SpeechRecognizer.available=false;
        check(s.microphoneAvailable() && (s.speechStatus() & (AuraSpeech.SERVICE|AuraSpeech.ON_DEVICE|AuraSpeech.MODEL_READY|AuraSpeech.LISTENING))==0,"no model or service");
        terminal(s,s.listen(),"offline-unavailable");
        SpeechRecognizer.available=true;
        SpeechRecognizer.broken=true;
        terminal(s,s.listen(),"service-error");
        SpeechRecognizer.broken=false;
        check(s.microphoneAvailable() && SpeechRecognizer.starts==0,"mic warm without capture");
        long id=s.listen();
        check(s.take(id)==null && !s.listeningNow(id),"queued is not listening");
        SpeechRecognizer.callback.onReadyForSpeech(null);
        check(s.listeningNow(id),"actual ready");
        SpeechRecognizer.callback.onEndOfSpeech();
        check(!s.listeningNow(id) && s.endpointAge(id)>=0,"endpoint");
        SpeechRecognizer.callback.onError(7);
        terminal(s,id,"no-result");
        id=s.listen();
        SpeechRecognizer.callback.onError(SpeechRecognizer.ERROR_LANGUAGE_UNAVAILABLE);
        terminal(s,id,"vi-unavailable");
        check((s.speechStatus() & AuraSpeech.VI_UNAVAILABLE)!=0,"language failure separate");
        id=s.listen();
        SpeechRecognizer.callback.onError(SpeechRecognizer.ERROR_RECOGNIZER_BUSY);
        terminal(s,id,"busy");
        id=s.listen();
        Bundle b=new Bundle();
        b.score=.3f;
        SpeechRecognizer.callback.onResults(b);
        terminal(s,id,"no-result");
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
        terminal(s,id,"no-result");
        id=s.listen();
        s.close();
        check(s.take(id)==null && s.listen()==0,"closed");
        check(SpeechRecognizer.starts==SpeechRecognizer.releases && Handler.timer==null,"resource leak");
        System.out.println("PASS fake Android TTS: slow init, queued/start/done/error/stop, expiry and retry, mute, offline voice; ASR: permission, vi missing, busy, cancel and 500/501 ms");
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
