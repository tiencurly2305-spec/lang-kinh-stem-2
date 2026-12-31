package vn.langkinhstem.aura;

import android.Manifest;
import android.content.Context;
import android.content.pm.PackageManager;
import android.media.*;
import android.os.Build;
import android.os.PowerManager;
import android.os.SystemClock;
import android.util.Log;
import com.k2fsa.sherpa.onnx.GeneratedAudio;
import com.k2fsa.sherpa.onnx.LibraryLoader;
import java.util.Arrays;
import java.util.concurrent.*;
import java.util.function.BooleanSupplier;
import java.util.function.Consumer;

/** Optional ARM64 pack. All panels share one serial, bounded audio owner. */
public final class AuraNative {
    private static final ThreadPoolExecutor AUDIO = new ThreadPoolExecutor(1,1,30,TimeUnit.SECONDS,
        new ArrayBlockingQueue<>(2), r -> new Thread(r,"AURA-audio"));
    private static final ThreadPoolExecutor ANSWER = new ThreadPoolExecutor(1,1,30,TimeUnit.SECONDS,
        new SynchronousQueue<>(), r -> new Thread(r,"AURA-answer"));
    private static final ScheduledThreadPoolExecutor TIMER = new ScheduledThreadPoolExecutor(1);
    private static SpeechEngine engine;
    static { TIMER.setRemoveOnCancelPolicy(true); }

    public static boolean ask(Context app, BooleanSupplier live, String prompt, Consumer<String> done) {
        if (PackIndex.QWEN.isEmpty()) return false;
        long deadline=SystemClock.elapsedRealtime()+7500;
        try {
            ANSWER.execute(() -> {
                String result="";
                ScheduledFuture<?> monitor=null;
                try {
                    if (!live.getAsBoolean() || !cool(app)) return;
                    String path=PackFiles.model(app).getAbsolutePath();
                    if (!live.getAsBoolean() || !cool(app)) return;
                    int budget=(int)(deadline-SystemClock.elapsedRealtime());
                    if (budget<100) return;
                    monitor=TIMER.scheduleAtFixedRate(() -> {
                        if (!live.getAsBoolean() || !cool(app)) NativeAnswer.cancel();
                    },50,100,TimeUnit.MILLISECONDS);
                    result=NativeAnswer.answer(path,prompt,budget);
                    if (!cool(app)) result="";
                } catch (Exception | LinkageError failure) {
                    Log.i("STEM-AURA","model-unavailable");
                } finally {
                    if (monitor!=null) monitor.cancel(false);
                    if (live.getAsBoolean()) done.accept(result);
                    // Reclaim the large mapping after each turn. The OS can reuse cached pages.
                    if (monitor!=null) try { NativeAnswer.unload(); } catch (LinkageError ignored) {}
                }
            });
            return true;
        } catch (RejectedExecutionException busy) { return false; }
    }
    private static volatile boolean unavailable;

    private static SpeechEngine engine(Context app) throws Exception {
        if (engine == null) {
            System.loadLibrary("sherpa-onnx-jni");
            LibraryLoader.setAutoLoadEnabled(false);
            engine = new SpeechEngine(PackFiles.speech(app).getAbsolutePath());
        }
        return engine;
    }

    private static boolean submit(Runnable task) {
        if (unavailable) return false;
        try { AUDIO.execute(task); return true; }
        catch (RejectedExecutionException busy) { return false; }
    }

    static boolean cool(Context app) {
        PowerManager pm = (PowerManager)app.getSystemService(Context.POWER_SERVICE);
        return Build.VERSION.SDK_INT < 29 || pm == null || pm.getCurrentThermalStatus() < 2;
    }

    private static boolean permitted(Context app) {
        return app.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
    }

    public static boolean capture(Context app, BooleanSupplier live, boolean english, Consumer<String> done) {
        return captureObserved(app, live, english, done, ignored -> {});
    }

    // Events are scoped by the caller's ticket. Never send audio through the bridge.
    public static boolean captureObserved(Context app, BooleanSupplier live, boolean english, Consumer<String> done,
                                          Consumer<String> state) {
        return submit(() -> {
            if (!live.getAsBoolean()) return;
            String result = null;
            try {
                if (permitted(app) && cool(app)) result = record(app,live,english,state);
                else result = "";
            } catch (Exception | LinkageError failure) {
                unavailable = engine == null;
                Log.i("STEM-AURA","pack-asr-unavailable");
            } finally {
                if (engine != null) engine.reset();
                if (live.getAsBoolean()) done.accept(result);
            }
        });
    }

    private static String record(Context app, BooleanSupplier live, boolean english, Consumer<String> state) throws Exception {
        long startPrepare=SystemClock.elapsedRealtime();
        SpeechEngine core = engine(app);
        if (!live.getAsBoolean() || !cool(app) || !permitted(app)) return "";
        core.prepare(english);
        state.accept("prepared");
        long preparation=SystemClock.elapsedRealtime()-startPrepare;
        // A cold model may take most of the owner's deadline. Re-arm after warmup
        // instead of capturing and proposing a truncated sentence.
        if (preparation>1800) {
            Log.i("STEM-AURA","pack-prepare-ms="+preparation);
            return "";
        }
        int size = AudioRecord.getMinBufferSize(16000, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT);
        if (size <= 0 || !live.getAsBoolean() || !permitted(app) || !cool(app)) return "";
        AudioRecord mic = new AudioRecord(MediaRecorder.AudioSource.VOICE_RECOGNITION,16000,
            AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT,Math.max(8192,size));
        short[] pcm = new short[512];
        float[] frame = new float[512];
        float[] speech = null;
        int offset=0;
        try {
            if (mic.getState()!=AudioRecord.STATE_INITIALIZED || !live.getAsBoolean() || !permitted(app)) return "";
            mic.startRecording();
            if (mic.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING) return "";
            state.accept("recording");
            long end = startPrepare+7350;
            int frames=0;
            while (live.getAsBoolean() && permitted(app) && SystemClock.elapsedRealtime() < end) {
                if ((frames & 15)==0 && !cool(app)) return "";
                int n = mic.read(pcm,offset,pcm.length-offset,AudioRecord.READ_NON_BLOCKING);
                if (n<0) return "";
                if (n==0) { SystemClock.sleep(8); continue; }
                offset += n;
                if (offset < pcm.length) continue;
                offset=0;
                frames++;
                for (int i=0; i<pcm.length; i++) frame[i]=pcm[i]/32768f;
                speech = core.accept(frame);
                if (speech != null) { state.accept("endpoint"); break; }
            }
        } finally {
            state.accept("stopped");
            Arrays.fill(pcm,(short)0);
            Arrays.fill(frame,0f);
            try { if (mic.getRecordingState()==AudioRecord.RECORDSTATE_RECORDING) mic.stop(); }
            finally { mic.release(); }
        }
        if (speech == null) return "";
        try {
            if (!live.getAsBoolean() || !permitted(app) || !cool(app)) return "";
            long start = SystemClock.elapsedRealtime();
            String result = core.recognize(speech,english);
            Log.i("STEM-AURA","pack-decode-ms="+(SystemClock.elapsedRealtime()-start));
            return permitted(app) && live.getAsBoolean() ? result : "";
        } finally { Arrays.fill(speech,0f); }
    }

    public static boolean say(Context app, BooleanSupplier live, String text, boolean english,
                              Runnable firstSample, Consumer<Boolean> done) {
        return submit(() -> {
            if (!live.getAsBoolean()) return;
            boolean ok = false;
            try {
                if (cool(app)) ok = play(engine(app),text,english,live,firstSample);
            } catch (Exception | LinkageError failure) {
                unavailable = engine == null;
                Log.i("STEM-AURA","pack-tts-unavailable");
            } finally { if (live.getAsBoolean()) done.accept(ok); }
        });
    }

    private static boolean play(SpeechEngine core, String text, boolean english,
                                BooleanSupplier live, Runnable firstSample) {
        boolean started=false;
        while (!text.isEmpty() && live.getAsBoolean()) {
            int end = Math.min(140,text.length());
            for (int i=0; i<end; i++) {
                if (".?!".indexOf(text.charAt(i))>=0 && i>=8) { end=i+1; break; }
            }
            if (end==140 && end<text.length() && text.lastIndexOf(' ',end)>50) end=text.lastIndexOf(' ',end);
            GeneratedAudio audio=core.speak(text.substring(0,end),english);
            text=text.substring(end).trim();
            int rate=audio.getSampleRate();
            float[] samples=audio.getSamples();
            if (!live.getAsBoolean() || rate<=0 || samples.length==0 || samples.length>rate*30) return false;
            AudioFormat format=new AudioFormat.Builder().setSampleRate(rate)
                .setEncoding(AudioFormat.ENCODING_PCM_FLOAT).setChannelMask(AudioFormat.CHANNEL_OUT_MONO).build();
            AudioTrack out=new AudioTrack.Builder().setAudioFormat(format).setAudioAttributes(
                new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SPEECH).build())
                .setTransferMode(AudioTrack.MODE_STREAM).setBufferSizeInBytes(Math.max(rate,
                    AudioTrack.getMinBufferSize(rate,AudioFormat.CHANNEL_OUT_MONO,AudioFormat.ENCODING_PCM_FLOAT))).build();
            try {
                if (out.getState()!=AudioTrack.STATE_INITIALIZED || !live.getAsBoolean()) return false;
                int sent=0;
                out.play();
                while (live.getAsBoolean()) {
                    if (sent<samples.length) {
                        int n=out.write(samples,sent,Math.min(1024,samples.length-sent),AudioTrack.WRITE_NON_BLOCKING);
                        if (n<0) return false;
                        sent+=n;
                    }
                    int heard=out.getPlaybackHeadPosition();
                    if (!started && heard>0) { firstSample.run(); started=true; }
                    if (heard>=samples.length) break;
                    SystemClock.sleep(6);
                }
            } finally {
                try { if (out.getState()==AudioTrack.STATE_INITIALIZED) { out.pause(); out.flush(); } }
                finally { out.release(); Arrays.fill(samples,0f); }
            }
        }
        return started && live.getAsBoolean();
    }
}
