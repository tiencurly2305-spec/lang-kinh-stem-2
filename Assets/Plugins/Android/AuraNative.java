package vn.langkinhstem.aura;

import android.Manifest;
import android.content.Context;
import android.content.pm.PackageManager;
import android.media.AudioFormat;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import android.os.SystemClock;
import android.os.Process;
import android.util.Log;
import org.json.JSONObject;
import org.vosk.Model;
import org.vosk.Recognizer;
import org.vosk.LibVosk;
import org.vosk.LogLevel;
import java.io.*;
import java.security.MessageDigest;
import java.util.*;
import java.util.concurrent.*;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.function.BooleanSupplier;
import java.util.function.Consumer;
import java.util.zip.ZipEntry;
import java.util.zip.ZipInputStream;

/**
 * Offline Vietnamese speech. The microphone is opened only for a current,
 * explicitly requested capture (or the existing opt-in foreground wake turn).
 * No audio or transcript files, sockets, cloud service, or audio logs.
 */
public final class AuraNative {
    private static final String ASSET = "aura-vosk-model-small-vn-0.4.zip";
    private static final String PREFIX = "vosk-model-small-vn-0.4/";
    private static final String MODEL_ID = "vn-0.4-efe5c84942121104";
    private static final int RATE = 16000;
    private static final long MAX_TURN_MS = 7400;
    private static final AtomicBoolean busy = new AtomicBoolean();
    private static final ScheduledExecutorService worker =
        Executors.newSingleThreadScheduledExecutor(r -> {
            Thread t = new Thread(r, "AURA-ASR"); t.setDaemon(true); return t;
        });
    // Only the single worker owns this model and all native recognizers.
    private static Model model;
    private static Decoder vi;
    private static volatile boolean loaded;
    // Read-only status for the existing JNI bit mask. No activation on a poll.
    public static boolean modelLoaded() { return loaded; }
    private static boolean packUnavailable;
    private static long retryAfter;

    // The R42 AAR implements this interface, but does not contain a second
    // AuraNative, microphone owner or Vosk/JNA classes.
    public interface Decoder extends AutoCloseable {
        void reset();
        boolean feed(short[] pcm);
        String finish();
        void close();
    }

    private static void discardVi() {
        loaded = false;
        Decoder old = vi;
        vi = null;
        if (old != null) try { old.close(); } catch (RuntimeException | LinkageError ignored) {}
    }

    private static void prepareVi(Context app) {
        if (packUnavailable || vi != null || SystemClock.elapsedRealtime() < retryAfter) return;
        try {
            Class<?> plugin = Class.forName("vn.langkinhstem.aura.SherpaVi");
            // Never keep both recognition models resident.
            if (model != null) { loaded = false; model.close(); model = null; }
            vi = (Decoder)plugin.getConstructor(Context.class).newInstance(app);
        } catch (ClassNotFoundException | LinkageError absent) {
            packUnavailable = true;
        } catch (ReflectiveOperationException | RuntimeException failed) {
            retryAfter = SystemClock.elapsedRealtime() + 60000;
            Log.i("STEM-AURA", "vi-pack-unavailable");
        }
    }

    private static ScheduledFuture<?> idleRelease;

    // SHA-256 and sizes of the exact official model payload, generated at integration.
    private static final String[][] FILES = {
        {"conf/model.conf", "272", "223c8edccb85b8f89a7811cb4ef47d3107b89bf3c5c27f066d5379ca683d4bc2"},
        {"conf/mfcc.conf", "82", "42b1450e80757f2702bd640ff6c0aa4b3809610754f883bac6fd26eea2699107"},
        {"ivector/final.dubm", "168048", "e3d7cfd040cf11dabc219332399c5eab1846cb33596d60a764cf89aed4fa91a8"},
        {"ivector/final.mat", "22575", "6b0f6024877d98feae6055dea684484b55b639f8577cd5283af83eae5f5814b4"},
        {"ivector/global_cmvn.stats", "538", "bb24266f03bfe29942b72bbbda6dea1e3237912b1dfe90bbcb0a0acbe5984256"},
        {"ivector/final.ie", "8288887", "f88483415363869698b99fef93c349f9b12c40daf4cbe6ba9636069388fe256f"},
        {"ivector/splice.conf", "35", "9f0c5f7c82d18eaf25d8bce470efa9f7741f88411fe428774bc0a9bb69a24756"},
        {"ivector/online_cmvn.conf", "95", "a2f3571754b64297cb7efb2e7ca3df61995c5a45fcbb97188f90613552bb2dfe"},
        {"am/final.mdl", "9232677", "159cf4fc17401578b7b6ee28e5f913f16a1c9a232fdfecac3168e941ee7fbd4c"},
        {"README", "125", "35038e10d5af1ec55d0ac7865ba2bc3904d288a60dfe71cbcd452da8ccfba1ad"},
        {"graph/disambig_tid.int", "65", "bb8b4dbcce6377e43846aa7c05fecfbde0a2d1cbeae840ceaa462dfb46466466"},
        {"graph/phones/word_boundary.int", "11267", "a0d228765d6512efbc33fcc7b6f6a3ec274598d08b2e666489358f790e105365"},
        {"graph/Gr.fst", "24998257", "f4b30ffb2888a316d5244b724707bf79ed93e3d91607c893d97cb7a4703ef46a"},
        {"graph/HCLr.fst", "10567442", "42639a7cf8e2be1b74f510af0106e690aa9a7ee73490089e0125ed6f703815db"},
    };

    private AuraNative() {}

    // Source contract reflected by AuraSpeech. English stays on the existing
    // Android on-device recognizer; the Vietnamese model cannot transcribe English.
    public static boolean captureObserved(Context context, BooleanSupplier live,
            boolean english, Consumer<String> result, Consumer<String> state) {
        if (english || context == null || live == null || result == null || state == null) return false;
        Context app = context.getApplicationContext();
        if (!allowed(app, live)) return false;
        if (!busy.compareAndSet(false, true)) {
            if (allowed(app, live)) { state.accept("busy"); result.accept(""); }
            return true;
        }
        final long pressed = SystemClock.elapsedRealtime();
        try {
            worker.execute(() -> capture(app, live, result, state, pressed));
            return true;
        } catch (RuntimeException unavailable) {
            busy.set(false);
            return false;
        }
    }

    private static boolean allowed(Context app, BooleanSupplier live) {
        return live.getAsBoolean() &&
            app.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
    }

    private static void release(AudioRecord mic) {
        if (mic != null) {
            try { mic.stop(); } catch (RuntimeException ignored) {}
            try { mic.release(); } catch (RuntimeException ignored) {}
        }
    }

    private static void capture(Context app, BooleanSupplier live, Consumer<String> done,
                                Consumer<String> state, long pressed) {
        AudioRecord mic = null;
        Recognizer legacy = null;
        short[] samples = new short[512]; // one Silero window at 16 kHz
        String text = null;
        boolean opened = false;
        try {
            Process.setThreadPriority(Process.THREAD_PRIORITY_BACKGROUND);
            if (idleRelease != null) idleRelease.cancel(false);
            if (!allowed(app, live)) return;
            prepareVi(app);
            if (!allowed(app, live)) return;
            if (vi != null) vi.reset();
            else {
                if (model == null) {
                    File unpacked = modelDirectory(app, () -> allowed(app, live));
                    if (!allowed(app, live)) return;
                    LibVosk.setLogLevel(LogLevel.WARNINGS);
                    model = new Model(unpacked.getAbsolutePath());
                }
                legacy = new Recognizer(model, (float)RATE);
            }
            if (!allowed(app, live)) return;
            if (!loaded) Log.i("STEM-AURA", vi != null ? "vi-sherpa-ready" : "vi-vosk-ready");
            loaded = true;
            state.accept("prepared");
            text = "";
            if (SystemClock.elapsedRealtime() - pressed >= MAX_TURN_MS - 700) return;
            int min = AudioRecord.getMinBufferSize(RATE, AudioFormat.CHANNEL_IN_MONO,
                    AudioFormat.ENCODING_PCM_16BIT);
            if (min <= 0) throw new IOException("buffer");
            mic = new AudioRecord(MediaRecorder.AudioSource.VOICE_RECOGNITION, RATE,
                AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT, Math.max(min * 2, 8192));
            if (mic.getState() != AudioRecord.STATE_INITIALIZED || !allowed(app,live))
                throw new IOException("microphone");
            mic.startRecording();
            opened = true;
            if (mic.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING)
                throw new IOException("recording");
            state.accept("recording");
            int offset = 0;
            boolean end = false;
            while (allowed(app, live) && SystemClock.elapsedRealtime() - pressed < MAX_TURN_MS) {
                int n = mic.read(samples, offset, samples.length-offset, AudioRecord.READ_NON_BLOCKING);
                if (n < 0) throw new IOException("read");
                if (n == 0) { SystemClock.sleep(12); continue; }
                offset += n;
                if (offset < samples.length) continue;
                offset = 0;
                if (vi != null) end = vi.feed(samples);
                else if (legacy.acceptWaveForm(samples, samples.length)) {
                    text = extract(legacy.getResult());
                    end = !text.isEmpty();
                }
                if (end) break;
            }
            if (!allowed(app,live) || !end || SystemClock.elapsedRealtime()-pressed >= MAX_TURN_MS) {
                text = ""; // never promote a forced cut to a complete command
                return;
            }
            state.accept("endpoint");
            release(mic);
            mic = null;
            if (vi != null && allowed(app, live)) text = vi.finish();
            if (SystemClock.elapsedRealtime()-pressed >= 8000) text = "";
        } catch (Exception | LinkageError failure) {
            // A second provider must not reopen the mic after a captured utterance.
            text = opened ? "" : null;
            if (vi != null) {
                discardVi();
                retryAfter = SystemClock.elapsedRealtime() + 60000;
            }
            Log.i("STEM-AURA", "local-asr-failed");
        } finally {
            release(mic);
            Arrays.fill(samples, (short)0);
            if (legacy != null) try { legacy.close(); } catch (Exception | LinkageError ignored) {}
            if (vi != null) try { vi.reset(); } catch (RuntimeException | LinkageError bad) { discardVi(); }
            busy.set(false);
            idleRelease = worker.schedule(() -> {
                if (busy.get()) return;
                discardVi();
                if (model != null) { loaded = false; model.close(); model = null; }
            }, 25, TimeUnit.SECONDS);
            if (live.getAsBoolean()) {
                state.accept("stopped");
                done.accept(allowed(app, live) ? text : "");
            }
        }
    }

    static String extract(String json) {
        if (json == null) return "";
        try {
            String s = new JSONObject(json).optString("text", "").trim();
            return s.length() <= 240 && !s.contains("\n") && !s.contains("\r") ? s : "";
        } catch (Exception bad) { return ""; }
    }

    private static File modelDirectory(Context app, BooleanSupplier live) throws Exception {
        File root = new File(app.getFilesDir(), "AuraASR-" + MODEL_ID);
        if (!root.isDirectory() && !root.mkdirs()) throw new IOException("Model directory");
        File ready = new File(root, ".complete");
        if (ready.exists() && allFiles(root)) return root;
        if (ready.exists() && !ready.delete()) throw new IOException("Cannot invalidate model");

        Map<String, String[]> expected = new HashMap<>();
        for (String[] f : FILES) expected.put(f[0], f);
        byte[] buffer = new byte[32768];
        try (InputStream asset = app.getAssets().open(ASSET);
             ZipInputStream zip = new ZipInputStream(new BufferedInputStream(asset))) {
            for (ZipEntry entry; (entry = zip.getNextEntry()) != null;) {
                if (!live.getAsBoolean()) throw new IOException("Cancelled");
                String path = entry.getName();
                if (!path.startsWith(PREFIX)) throw new IOException("Unexpected model path");
                if (entry.isDirectory()) continue;
                String name = path.substring(PREFIX.length());
                String[] spec = expected.remove(name);
                if (spec == null) throw new IOException("Unexpected model file");
                File target = new File(root, name);
                if (!target.getCanonicalPath().startsWith(root.getCanonicalPath() + File.separator))
                    throw new IOException("Invalid model file path");
                File parent = target.getParentFile();
                if (!parent.isDirectory() && !parent.mkdirs()) throw new IOException("Model subdirectory");
                MessageDigest digest = MessageDigest.getInstance("SHA-256");
                long length = 0, limit = Long.parseLong(spec[1]);
                try (OutputStream out = new BufferedOutputStream(new FileOutputStream(target))) {
                    for (int n; (n = zip.read(buffer)) != -1;) {
                        if (!live.getAsBoolean() || length+n > limit) throw new IOException("Interrupted/oversize model");
                        out.write(buffer,0,n); digest.update(buffer,0,n); length += n;
                    }
                }
                if (length != limit || !spec[2].equals(hex(digest.digest())))
                    throw new IOException("Model integrity check failed");
                zip.closeEntry();
            }
        }
        if (!expected.isEmpty() || !allFiles(root)) throw new IOException("Incomplete model");
        try (OutputStream marker = new FileOutputStream(ready)) { marker.write(1); }
        return root;
    }

    private static boolean allFiles(File root) {
        for (String[] f : FILES) {
            File p = new File(root,f[0]);
            if (!p.isFile() || p.length() != Long.parseLong(f[1])) return false;
        }
        return true;
    }

    private static String hex(byte[] value) {
        StringBuilder s = new StringBuilder(value.length * 2);
        for (byte b : value) s.append(Character.forDigit((b >> 4) & 15, 16))
                              .append(Character.forDigit(b & 15, 16));
        return s.toString();
    }
}
