"""Production pack + real Linux JNI, synthetic AudioRecord and counting AudioTrack."""
import os, subprocess, sys, tempfile, zipfile
from pathlib import Path
from pack import HERE, verified
sys.path.insert(0,str(HERE.parent/'tests'))
from speech_host import STUBS

stubs = dict(STUBS)
stubs['android.content.Context']=stubs['android.content.Context'].replace('public int permission;', '''
    public volatile int permission;
    public java.io.File getNoBackupFilesDir(){ return new java.io.File(System.getProperty("test.store")); }
    public android.content.res.AssetManager getAssets(){ return new android.content.res.AssetManager(); }
''')
stubs['android.content.res.AssetManager']='''public class AssetManager {
    public java.io.InputStream open(String name) throws java.io.IOException {
        return new java.io.FileInputStream(new java.io.File(System.getProperty("test.assets"),name));
    }
}'''
stubs['android.os.SystemClock']='''public class SystemClock {
    public static long elapsedRealtime(){ return System.nanoTime()/1000000; }
    public static void sleep(long delay){ try { Thread.sleep(delay); } catch (InterruptedException ex) { throw new AssertionError(ex); } }
}'''
stubs['android.media.AudioFormat']='''public class AudioFormat {
    public static final int ENCODING_PCM_16BIT=2,CHANNEL_IN_MONO=16,ENCODING_PCM_FLOAT=4,CHANNEL_OUT_MONO=4;
    public static class Builder {
        public Builder setEncoding(int v){return this;}
        public Builder setSampleRate(int v){return this;}
        public Builder setChannelMask(int v){return this;}
        public AudioFormat build(){return new AudioFormat();}
    }
}'''
stubs['android.media.MediaRecorder']='''public class MediaRecorder {
    public static class AudioSource { public static final int VOICE_RECOGNITION=6; }
}'''
stubs['android.media.AudioRecord']='''public class AudioRecord {
    public static final int READ_NON_BLOCKING=1, STATE_INITIALIZED=1, RECORDSTATE_RECORDING=3;
    public static volatile int active,opened;
    public static volatile short[] samples;
    int pos;
    public AudioRecord(int a,int b,int c,int d,int e) { if (b!=16000) throw new AssertionError(); }
    public static int getMinBufferSize(int a,int b,int c){return 8192;}
    public int getState(){return 1;}
    public void startRecording(){ if (++active!=1) throw new AssertionError("2 mics"); opened++; }
    public int getRecordingState(){return 3;}
    public int read(short[] dst,int offset,int n,int mode){
        if (samples==null) return 0;
        n=Math.min(197,n);
        for(int i=0;i<n;i++,pos++) dst[offset+i]=pos<samples.length?samples[pos]:0;
        return n;
    }
    public void stop(){active--;}
    public void release(){}
}'''
stubs['android.media.AudioTrack']='''public class AudioTrack {
    public static final int STATE_INITIALIZED=1,MODE_STREAM=1,WRITE_NON_BLOCKING=1;
    public static volatile long firstSignal;
    public static java.util.List<Short> pcm=new java.util.ArrayList<>();
    public static class Builder {
        public Builder setAudioFormat(AudioFormat f){return this;}
        public Builder setAudioAttributes(AudioAttributes a){return this;}
        public Builder setTransferMode(int t){return this;}
        public Builder setBufferSizeInBytes(int b){return this;}
        public AudioTrack build(){return new AudioTrack();}
    }
    public static int getMinBufferSize(int a,int b,int c){return 8192;}
    public int getState(){return 1;}
    public int write(float[] data,int start,int n,int mode) {
        n=Math.min(531,n);
        for(int i=0;i<n;i++){
            if(firstSignal==0 && Math.abs(data[start+i])>.002) firstSignal=android.os.SystemClock.elapsedRealtime();
            pcm.add((short)(data[start+i]*30000));
        }
        return n;
    }
    public void play(){} public void pause(){} public void flush(){} public void release(){}
    public int getPlaybackHeadPosition(){return pcm.size();}
}'''
harness='''import android.content.Context;
import android.os.PowerManager;
import android.media.*;
import android.speech.SpeechRecognizer;
import vn.langkinhstem.aura.AuraSpeech;
import java.util.function.BooleanSupplier;
public class Check {
    static void check(boolean b){ if (!b) throw new AssertionError(); }
    static void waitFor(BooleanSupplier b) throws Exception {
        for (int i=0;i<3000;i++) { if(b.getAsBoolean()) return; Thread.sleep(10); }
        throw new AssertionError("host wait");
    }
    public static void main(String[] args) {
        try { run(); System.exit(0); }
        catch(Throwable t) { t.printStackTrace(); System.exit(1); }
    }
    static void run() throws Exception {
        Context context=new Context();
        SpeechRecognizer.available=false;
        AuraSpeech s=new AuraSpeech(context);
        context.permission=1;
        check(!s.microphoneAvailable() && "!mic-unavailable".equals(s.take(s.listen())));
        check(AudioRecord.opened==0);
        context.permission=0;
        check(s.microphoneAvailable());
        check((s.speechStatus() & (AuraSpeech.PACK | AuraSpeech.MODEL_READY | AuraSpeech.LISTENING)) == AuraSpeech.PACK);
        long voice=s.speak("Xin chào trợ lý mở phòng sinh học");
        waitFor(()->s.playbackState(voice)==3);
        check(AudioTrack.pcm.size()>1600 && android.speech.tts.TextToSpeech.setup==null);
        short[] sound=new short[(int)(AudioTrack.pcm.size()*16000L/22050)+24000];
        for(int i=0;i<sound.length-24000;i++) sound[i+4800]=AudioTrack.pcm.get((int)(i*22050L/16000));
        AudioRecord.samples=sound;
        long ticket=s.listen(true);
        long[] active={ticket};
        String[] response={null};
        waitFor(()->(response[0]=s.take(ticket))!=null);
        if ("!no-result".equals(response[0]) && AudioRecord.opened==0) {
            System.out.println("cold model primed without capture");
            long retry=s.listen(true);
            active[0]=retry;
            waitFor(()->(response[0]=s.take(retry))!=null);
            check(s.take(retry)==null);
        }
        check(response[0].contains("phòng sinh học") && s.take(ticket)==null);
        check(SpeechRecognizer.starts==0 && AudioRecord.active==0);
        int mask=AuraSpeech.ASR_READY|AuraSpeech.MODEL_READY|AuraSpeech.VI_READY|AuraSpeech.PLAYBACK_OBSERVED;
        check((s.speechStatus() & mask)==mask && !s.listeningNow(active[0]) && s.endpointAge(active[0])>=0);
        System.out.println("PASS host JNI native speech loop, no platform speech service, single consumption");
        // Same-ticket VAD endpoint to first non-silent PCM in the mock sink.
        // Real Linux JNI, warm, repeated stimulus, fixed reply, no Unity or physical transducers.
        java.util.ArrayList<Long> timings=new java.util.ArrayList<>();
        for(int turn=0;turn<20;turn++){
            AudioTrack.pcm.clear();
            AudioTrack.firstSignal=0;
            long input=s.listen(true);
            waitFor(()->(response[0]=s.take(input))!=null);
            long age=s.endpointAge(input);
            long end=android.os.SystemClock.elapsedRealtime()-age;
            if(age<0 || !response[0].contains("phòng sinh học")) continue;
            long output=s.speak("Hãy xác nhận mở phòng sinh học.");
            waitFor(()->s.playbackState(output)>=3);
            if(s.playbackState(output)==3 && AudioTrack.firstSignal>=end)
                timings.add(AudioTrack.firstSignal-end);
        }
        java.util.Collections.sort(timings);
        int n=timings.size();
        System.out.printf("SIM offline VAD endpoint to mock PCM, repeated synthetic, fixed reply n=%d/20 errors=%d%% p50=%dms p95=%dms%n",
            n,(20-n)*5,n==0?-1:timings.get((n-1)/2),n==0?-1:timings.get((int)Math.ceil(.95*n)-1));
        check(n==20);
        AudioRecord.samples=null;
        long revoked=s.listen();
        waitFor(()->AudioRecord.active==1);
        waitFor(()->s.listeningNow(revoked));
        context.permission=1;
        waitFor(()->AudioRecord.active==0);
        waitFor(()->"!mic-unavailable".equals(s.take(revoked)));
        context.permission=0;
        long old=s.listen();
        waitFor(()->AudioRecord.active==1);
        s.cancel();
        waitFor(()->AudioRecord.active==0);
        check(s.take(old)==null);
        int before=AudioRecord.opened;
        PowerManager.thermal=3;
        long hot=s.listen();
        waitFor(()->s.take(hot)!=null);
        check(AudioRecord.opened==before);
        s.close();
        System.out.println("PASS simulated permission denied, revoke during capture, cancel, heat, no mic overlap");
    }
}'''

def main(cache,aar):
    with tempfile.TemporaryDirectory() as tmp:
        root=Path(tmp)
        with zipfile.ZipFile(aar) as arch:
            for entry in arch.namelist():
                if entry.startswith('assets/aura26/') or entry=='classes.jar':
                    arch.extract(entry,root)
        with zipfile.ZipFile(verified(cache,'linux')) as arch:
            for name in arch.namelist():
                if name.endswith('.so'): (root/Path(name).name).write_bytes(arch.read(name))
        for name,body in stubs.items():
            pkg,cls=name.rsplit('.',1)
            (root/(cls+'.java')).write_text('package '+pkg+';\n'+body,encoding='utf8')
        (root/'Check.java').write_text(harness,encoding='utf8')
        compiler=['java','-jar',os.environ['ECJ_JAR'],'-1.8'] if os.getenv('ECJ_JAR') else ['javac']
        subprocess.run([*compiler,'-proc:none','-encoding','UTF-8','-d',root,
                        HERE.parents[2]/'Assets/Plugins/Android/AuraSpeech.java',*root.glob('*.java')],check=True)
        cp=os.pathsep.join(map(str,[root,root/'classes.jar',verified(cache,'api')]))
        subprocess.run(['java','-cp',cp,f'-Djava.library.path={root}',f'-Dtest.store={root}/store',
                        f'-Dtest.assets={root}/assets','Check'],check=True,timeout=70,
                        env=dict(os.environ,LD_LIBRARY_PATH=str(root)))
if __name__=='__main__':
    main(Path(sys.argv[1]), Path(sys.argv[2]))
