package vn.langkinhstem.aura;

import android.content.Context;
import java.util.Arrays;

/** Worker-confined VI engine. No Android microphone, permission or network owner. */
public final class SherpaVi implements AuraNative.Decoder {
    private final SpeechEngine engine;
    private final float[] frame = new float[SpeechEngine.WINDOW];
    private float[] pending;

    public SherpaVi(Context app) throws Exception {
        engine = new SpeechEngine(PackFiles.speech(app).getAbsolutePath(), 6f);
        try { engine.prepare(false); }
        catch (RuntimeException | LinkageError invalid) { engine.close(); throw invalid; }
    }

    @Override public void reset() {
        wipe();
        engine.reset();
    }

    private void wipe() {
        Arrays.fill(frame, 0f);
        if (pending != null) Arrays.fill(pending, 0f);
        pending = null;
    }

    @Override public boolean feed(short[] pcm) {
        if (pcm.length != frame.length || pending != null) throw new IllegalStateException();
        for (int i=0; i<frame.length; ++i) frame[i] = pcm[i] / 32768f;
        pending = engine.accept(frame);
        return pending != null;
    }

    @Override public String finish() {
        try {
            if (pending == null || pending.length == 0) return "";
            String value = engine.recognize(pending, false);
            return value.length() <= 240 && value.indexOf('\n') < 0 && value.indexOf('\r') < 0 ? value : "";
        } finally { wipe(); }
    }

    @Override public void close() { wipe(); engine.close(); }
}
