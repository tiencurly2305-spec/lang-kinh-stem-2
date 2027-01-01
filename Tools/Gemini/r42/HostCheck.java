package vn.langkinhstem.aura;

import android.content.Context;
import android.media.AudioRecord;
import android.speech.SpeechRecognizer;
import com.k2fsa.sherpa.onnx.GeneratedAudio;
import java.io.*;
import java.util.*;
import java.util.function.BooleanSupplier;

/** Linux JNI with synthetic AudioRecord only. No hardware input or output. */
public class HostCheck {
    static void rss(String phase) throws IOException {
        File proc=new File("/proc/self/status");
        if(!proc.exists())return;
        try(BufferedReader in=new BufferedReader(new FileReader(proc))){
            for(String row;(row=in.readLine())!=null;)
                if(row.startsWith("VmRSS:") || row.startsWith("VmHWM:"))
                    System.out.println("Linux_JVM_"+phase+" "+row.trim());
        }
    }
    static void check(boolean ok, String msg) { if (!ok) throw new AssertionError(msg); }
    static void waitFor(BooleanSupplier done) throws Exception {
        for(int i=0;i<12000;i++) {if(done.getAsBoolean())return;Thread.sleep(1);}
        throw new AssertionError("deadline");
    }
    static long percentile(List<Long> values, double p) {
        if(values.isEmpty()) return -1;
        Collections.sort(values);
        return values.get((int)Math.ceil(values.size()*p)-1);
    }
    static short[] synth(SpeechEngine engine,String line){
        GeneratedAudio audio=engine.speak(line,false);
        double ratio=audio.getSampleRate()/16000.;
        float[] v=audio.getSamples();
        short[] sound=new short[(int)(v.length/ratio)+24000];
        for(int i=0;i<sound.length-24000;i++) {
            double at=i*ratio;
            int j=(int)at;
            if(j+1<v.length)sound[i+5120]=(short)Math.round(32767*Math.max(-1,Math.min(1,v[j]+(v[j+1]-v[j])*(at-j))));
        }
        Arrays.fill(v,0f);
        return sound;
    }

    public static void main(String[] args) throws Exception {
        boolean fallback="legacy".equals(args[1]);
        Context app=new Context();
        SpeechRecognizer.available=false;
        AuraSpeech speech=new AuraSpeech(app);
        app.permission=1;
        check("!mic-unavailable".equals(speech.take(speech.listen())) && AudioRecord.opened==0,"permission");
        app.permission=0;
        rss("before");
        long first=System.nanoTime();
        long cancelled=speech.listen(true);
        waitFor(()->AudioRecord.active==1);
        long cold=(System.nanoTime()-first)/1000000;
        rss("recognizer");
        check((speech.speechStatus() & AuraSpeech.MODEL_READY)!=0,"model");
        check(app.getFilesDir().isDirectory()==fallback,"wrong provider");
        speech.cancel();
        waitFor(()->AudioRecord.active==0);
        check(speech.take(cancelled)==null,"cancelled");
        Thread.sleep(35);
        long revoked=speech.listen();
        waitFor(()->AudioRecord.active==1);
        app.permission=1;
        waitFor(()->AudioRecord.active==0);
        Thread.sleep(40);
        check("!mic-unavailable".equals(speech.take(revoked)),"permission revoked");
        app.permission=0;
        long old=speech.listen();
        waitFor(()->AudioRecord.active==1);
        AuraSpeech other=new AuraSpeech(app);
        check("!busy".equals(other.take(other.listen())),"two owners");
        speech.cancel();other.close();
        waitFor(()->AudioRecord.active==0);
        check(speech.take(old)==null,"stale");
        System.out.println("PASS SIM owner, opt-in caller, revoke, cancel, busy. Provider="+args[1]+" cold_to_mock_mic_ms="+cold);
        Thread.sleep(35);
        List<Long> times=new ArrayList<>(), endpoints=new ArrayList<>();
        int count=0, exact=0, empty=0, timed=0;
        try(SpeechEngine tts=new SpeechEngine(args[0])){
            BufferedReader input=new BufferedReader(new InputStreamReader(System.in,"UTF-8"));
            String line;
            while((line=input.readLine())!=null){
                long t=System.nanoTime();
                AudioRecord.samples=synth(tts,line);
                times.add((System.nanoTime()-t)/1000000);
                int opened=AudioRecord.opened;
                long ticket=speech.listen(true);
                String[] out={null};
                waitFor(()->(out[0]=speech.take(ticket))!=null);
                long endpoint=speech.endpointAge(ticket);
                if(endpoint>=0)endpoints.add(endpoint);
                check(AudioRecord.opened==opened+1 && AudioRecord.active==0 && speech.take(ticket)==null,"mic leak/replay");
                check(app.getFilesDir().isDirectory()==fallback,"unexpected switch");
                String packet=out[0];
                String result=packet.charAt(0)=='!'?"":packet.substring(packet.indexOf('\n')+1);
                count++;
                if(result.equals(line))exact++;
                if(result.isEmpty())empty++;
                if(packet.equals("!timeout"))timed++;
                System.out.println("fixture "+count+" -> "+result);
                Arrays.fill(AudioRecord.samples,(short)0);
                AudioRecord.samples=null;
            }
        }
        rss("after_synthesis_and_recognition");
        if ("smoke".equals(args[1])) {
            check(AuraNative.modelLoaded(),"expected warm recognizer");
            Thread.sleep(26000);
            check(!AuraNative.modelLoaded() && (speech.speechStatus()&AuraSpeech.MODEL_READY)==0,"stale model flag");
            System.out.println("PASS idle release after 26 seconds clears model readiness");
        }
        speech.close();
        System.out.printf("SIM %s n=%d exact=%d empty=%d timeout=%d VAD_endpoints=%d endpoint_to_packet_ms_p50=%d p95=%d Piper_ms_p50=%d p95=%d%n",
            args[1],count,exact,empty,timed,endpoints.size(),percentile(endpoints,.5),percentile(endpoints,.95),percentile(times,.5),percentile(times,.95));
        check(count>0 && timed==0,"missing tests or timeout");
    }
}
