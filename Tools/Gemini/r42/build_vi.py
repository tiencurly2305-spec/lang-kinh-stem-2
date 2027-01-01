"""Build a local QA-only .aar from verified offline inputs, never an APK."""
import argparse,hashlib,os,shutil,subprocess,sys,tarfile,tempfile,zipfile,struct
from pathlib import Path
HERE=Path(__file__).resolve().parent
REPO=HERE.parents[2]
PLUG=REPO/'Assets/Plugins/Android'
sys.path.insert(0,str(HERE.parent/'v26'))
from pack import HERE as OLD, verified, digest, compile_java

def payload(cache,root):
    import sentencepiece
    vi=root/'vi'
    vi.mkdir(parents=True)
    shutil.copyfile(verified(cache,'vad'),root/'silero_vad.onnx')
    members={'tokens.txt':'tokens.txt','bpe.model':'bpe.model'}
    for part in ('encoder','decoder','joiner'):
        members[part+'-epoch-12-avg-8'+('' if part=='decoder' else '.int8')+'.onnx']=part+'.onnx'
    with tarfile.open(verified(cache,'viasr'),'r|bz2') as tf:
        for ent in tf:
            if ent.isfile() and Path(ent.name).name in members:
                with (vi/members.pop(Path(ent.name).name)).open('xb') as f:
                    shutil.copyfileobj(tf.extractfile(ent),f)
    if members:raise ValueError('Missing VI weights')
    model=vi/'bpe.model'
    sp=sentencepiece.SentencePieceProcessor(model_file=str(model))
    (vi/'bpe.vocab').write_bytes(''.join(f'{sp.id_to_piece(i)}\t{sp.get_score(i)}\n' for i in range(sp.get_piece_size())).encode())
    model.unlink()
    phrases=(OLD/'phrases.txt').read_text(encoding='utf8').splitlines()
    commands=(OLD/'commands.txt').read_text(encoding='utf8').upper().splitlines()
    (vi/'phrases.txt').write_bytes(('\n'.join(dict.fromkeys(phrases+commands))+'\n').encode())
    index=root/'index.txt'
    index.write_bytes(''.join(digest(p)+' '+p.relative_to(root).as_posix()+'\n' for p in sorted(root.rglob('*')) if p.is_file()).encode())
    print('PASS ASR assets',digest(index),'data bytes',sum(p.stat().st_size for p in root.rglob('*') if p.is_file()))
    return digest(index)

def check_arm(name,lib):
    if lib[:6]!=b'\x7fELF\x02\x01' or struct.unpack_from('<H',lib,18)[0]!=183:raise ValueError('Not ELF64 ARM64')
    off=struct.unpack_from('<Q',lib,32)[0]
    step,count=struct.unpack_from('<HH',lib,54)
    align=[struct.unpack_from('<Q',lib,i+48)[0] for i in range(off,off+step*count,step) if struct.unpack_from('<I',lib,i)[0]==1]
    if not align: raise ValueError('no LOAD')
    print(name,'ELF64 AArch64 LOAD alignment',align,'bytes',len(lib))
    if min(align)<16384:raise ValueError('Need 16 KiB alignment: '+name)

def build(args,tmp):
    assets=tmp/'speech'
    key=payload(args.cache,assets)
    llama=args.qwen_jni
    qwen=verified(args.cache,"qwen") if llama else None
    extra=[HERE/"OfflineAnswer.java",OLD/"NativeAnswer.java"] if llama else []
    if llama:
        check_arm('optional llama.cpp',llama.read_bytes())
        for method in ('run','unload','cancel'):
            if ('Java_vn_langkinhstem_aura_NativeAnswer_'+method).encode() not in llama.read_bytes():
                raise ValueError('bad Qwen JNI')
    index=tmp/'PackIndex.java'
    index.write_text('package vn.langkinhstem.aura; final class PackIndex {static final String SPEECH="'+key+'", QWEN="'+(digest(qwen) if llama else '')+'";}',encoding='ascii')
    api=verified(args.cache,'api')
    deps=[str(api)]
    for component in ['vosk-android-0.3.75','jna-5.18.1']:
        with zipfile.ZipFile(PLUG/(component+'.aar')) as z:
            path=tmp/(component+'.jar')
            path.write_bytes(z.read('classes.jar'))
            deps.append(str(path))
            for n in z.namelist():
                if n.startswith('jni/arm64-v8a/') and n.endswith('.so'):check_arm(n,z.read(n))
    classes=tmp/'classes'
    compile_java(args,classes,os.pathsep.join(deps),[PLUG/'AuraNative.java',PLUG/'AuraSpeech.java',HERE/'SherpaVi.java',
                 OLD/'SpeechEngine.java',OLD/'PackFiles.java',index,*extra])
    with zipfile.ZipFile(tmp/'classes.jar','w') as z:
        for p in sorted(classes.rglob('*.class')):
            if p.stem.split('$')[0] in ('SherpaVi','SpeechEngine','PackFiles','PackIndex','OfflineAnswer','NativeAnswer'):
                z.write(p,p.relative_to(classes).as_posix())
        if len(z.namelist())!=4+len(extra): raise ValueError('unexpected Java classes')
    print('PASS R42 Android Java with Vosk/JNA, optional decoder and voice. Adapter classes, no duplicate owner.')
    lib=args.asr_jni.read_bytes()
    if hashlib.sha256(lib).hexdigest()!=args.asr_sha256:
        raise ValueError('JNI digest')
    if b"Java_com_k2fsa_sherpa_onnx_OfflineTts_" in lib or b"/tmp/espeak" in lib:
        raise ValueError('Expected CPU recognition-only JNI without TTS')
    check_arm('Sherpa',lib)
    for suffix in ['Vad_newFromFile','Vad_acceptWaveform','Vad_reset','Vad_clear','Vad_front','Vad_pop','Vad_empty',
                   'Vad_delete','OfflineRecognizer_newFromFile','OfflineRecognizer_createStream','OfflineRecognizer_decode',
                   'OfflineRecognizer_getResult','OfflineRecognizer_delete','OfflineStream_acceptWaveform','OfflineStream_delete']:
        if b'Java_com_k2fsa_sherpa_onnx_'+suffix.encode()+b'\0' not in lib:raise ValueError('missing JNI '+suffix)
    print('PASS 15 required JNI names in ELF, static only. ARM64 execution NOT RUN.')
    aar=tmp/'vi.aar'
    with zipfile.ZipFile(aar,'w',zipfile.ZIP_DEFLATED,compresslevel=2) as z:
        z.writestr('AndroidManifest.xml','<manifest xmlns:android="http://schemas.android.com/apk/res/android" package="vn.langkinhstem.aura.r42vi"><uses-sdk android:minSdkVersion="29"/></manifest>')
        z.writestr('proguard.txt','-keep class vn.langkinhstem.aura.OfflineAnswer { *; }\n-keep class vn.langkinhstem.aura.NativeAnswer { *; }\n-keep class vn.langkinhstem.aura.SherpaVi { *; }\n-keep class vn.langkinhstem.aura.AuraNative$Decoder { *; }\n-keep class com.k2fsa.sherpa.onnx.** { *; }\n')
        if llama:
            z.write(llama,'jni/arm64-v8a/libaura26.so')
            z.write(qwen,'assets/aura26-qa/qwen.gguf',compress_type=zipfile.ZIP_STORED)
        z.write(tmp/'classes.jar','classes.jar')
        z.write(api,'libs/sherpa.jar')
        z.writestr('jni/arm64-v8a/libsherpa-onnx-jni.so',lib)
        for f in sorted(assets.rglob('*')):
            if f.is_file(): z.write(f,'assets/aura26/'+f.relative_to(assets).as_posix())
    with zipfile.ZipFile(aar) as z:
        if z.testzip():raise ValueError('CRC')
    with args.out.open('xb') as dest,aar.open('rb') as src:shutil.copyfileobj(src,dest)
    print('QA only:',args.out.name,digest(args.out),args.out.stat().st_size,'bytes')

if __name__=='__main__':
    a=argparse.ArgumentParser()
    for flag in ('cache','android','out','ecj'):a.add_argument('--'+flag,type=Path,required=flag!='ecj')
    a.add_argument('--asr-jni',required=True,type=Path)
    a.add_argument('--asr-sha256',default='9a394018d6d988a33492327a31eda3a6586425b17bde0362909f943a0d6099e4')
    a.add_argument('--qwen-jni',type=Path,help='Optional lab-only ARM64 llama.cpp. Adds a 1.1 GB pinned GGUF.')
    args=a.parse_args()
    with tempfile.TemporaryDirectory() as folder:build(args,Path(folder))
