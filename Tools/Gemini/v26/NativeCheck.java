package vn.langkinhstem.aura;

import com.k2fsa.sherpa.onnx.GeneratedAudio;
import java.io.*;
import java.util.*;

/** Synthetic speech, no microphone or files containing a user's voice. */
public final class NativeCheck {
    private static long ms(long t) { return (System.nanoTime() - t) / 1000000; }
    static String roundtrip(SpeechEngine core, String line, boolean english) {
        long start = System.nanoTime();
        GeneratedAudio audio = core.speak(line, english);
        long synth = ms(start);
        float[] data = audio.getSamples();
        if (data.length == 0) throw new AssertionError("empty output");
        double ratio = audio.getSampleRate() / 16000.0;
        float[] frame = new float[512];
        core.reset();
        for (int pos = -5120; pos < data.length / ratio + 18000; pos += 512) {
            for (int i=0; i<512; i++) {
                double at = (pos + i)*ratio;
                int n = (int)at;
                frame[i] = at < 0 || n+1 >= data.length ? 0 :
                    (float)(data[n] + (data[n+1] - data[n])*(at-n));
            }
            float[] utterance = core.accept(frame);
            if (utterance == null) continue;
            long asr = System.nanoTime();
            String result = core.recognize(utterance, english).toLowerCase(Locale.ROOT);
            System.out.printf("tts_ms=%d asr_ms=%d %s -> %s%n",synth,ms(asr),line,result);
            return result;
        }
        System.out.println("no endpoint: " + line);
        return "";
    }
    public static void main(String[] args) throws Exception {
        try (SpeechEngine core = new SpeechEngine(args[0])) {
            for (int i=0; i<250; i++)
                if (core.accept(new float[512]) != null) throw new AssertionError("silence");
            int found=0, exact=0, total=0;
            BufferedReader in = new BufferedReader(new InputStreamReader(System.in,"UTF-8"));
            for (String line; (line = in.readLine()) != null;) {
                boolean en = line.startsWith("en:");
                if (en) line = line.substring(3);
                String result = roundtrip(core,line,en);
                if (!result.isEmpty()) found++;
                if (result.equals(line.toLowerCase(Locale.ROOT))) exact++;
                total++;
            }
            System.out.printf("synthetic only; VAD= %d/%d; exact transcript= %d/%d%n",found,total,exact,total);
            if (total == 0 || found == 0) throw new AssertionError("no speech");
        }
    }
}
