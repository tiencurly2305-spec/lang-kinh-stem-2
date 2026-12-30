"""Offline-only builder. Cache must contain the exact, independently obtained upstream files."""
import argparse, hashlib, json, os, shutil, subprocess, tarfile, tempfile, zipfile
from pathlib import Path, PurePosixPath
HERE = Path(__file__).resolve().parent
LOCK = json.loads((HERE / 'models.json').read_text())

def digest(path):
    with path.open('rb') as src:
        return hashlib.file_digest(src, 'sha256').hexdigest()

def verified(cache, key):
    row = LOCK[key]
    src = cache / row['file']
    if src.stat().st_size != row['bytes'] or digest(src) != row['sha256']:
        raise ValueError('Wrong size or checksum: ' + key)
    return src

def stage(cache, root):
    root.mkdir()
    shutil.copyfile(verified(cache,'vad'), root/'silero_vad.onnx')
    import sentencepiece
    for lang, epoch in [('vi','12-avg-8'), ('en','99-avg-1')]:
        d = root/lang
        d.mkdir()
        names = {'tokens.txt':'tokens.txt'}
        for p in ('encoder','decoder','joiner'):
            suffix = '' if p=='decoder' and lang=='vi' else '.int8'
            names[f'{p}-epoch-{epoch}{suffix}.onnx'] = p + '.onnx'
        for role in ('asr','tts'):
            if role == 'asr' and lang == 'vi':
                names['bpe.model'] = 'bpe.model'
            if role == 'tts':
                names = {'tokens.txt':'tts.txt', LOCK[lang+role]['file'][11:-8]+'.onnx':'voice.onnx'}
            with tarfile.open(verified(cache,lang+role),'r|bz2') as tf:
                for entry in tf:
                    if not entry.isfile(): continue
                    path = PurePosixPath(entry.name)
                    if '..' in path.parts or path.is_absolute(): raise ValueError('unexpected path')
                    if len(path.parts)==2 and path.name in names:
                        out = d/names.pop(path.name)
                    elif role=='tts' and lang=='vi' and path.parts[1]=='espeak-ng-data':
                        out = root.joinpath(*path.parts[1:])
                    else: continue
                    out.parent.mkdir(exist_ok=True,parents=True)
                    with out.open('xb') as dest: shutil.copyfileobj(tf.extractfile(entry),dest)
                if names: raise ValueError(str(names))
    bpe = root/'vi/bpe.model'
    sp=sentencepiece.SentencePieceProcessor(model_file=str(bpe))
    (root/'vi/bpe.vocab').write_bytes(''.join(
        f'{sp.id_to_piece(i)}\t{sp.get_score(i)}\n' for i in range(sp.get_piece_size())).encode())
    bpe.unlink()
    (root/'vi/phrases.txt').write_bytes((HERE/'phrases.txt').read_text(encoding='utf-8').encode())
    if not (root/'espeak-ng-data/phontab').is_file(): raise ValueError('phonemes')
    index = ''.join(digest(f)+' '+f.relative_to(root).as_posix()+'\n'
                    for f in sorted(root.rglob('*'),key=lambda p:p.as_posix()) if f.is_file())
    (root/'index.txt').write_bytes(index.encode())
    print('Speech index',digest(root/'index.txt'),len(index.splitlines()),'files')

def compile_java(args, out, jar, names):
    out.mkdir()
    flags=['-encoding','UTF-8','-proc:none','-source','8','-target','8',
           '-classpath',os.pathsep.join(map(str,[args.android,jar])),'-d',str(out)]
    compiler=['java','-jar',str(args.ecj)] if args.ecj else ['javac']
    subprocess.run([*compiler,*flags,*map(str,names)],check=True)

def build(args, tmp):
    cache=args.cache
    assets=tmp/'speech'
    stage(cache,assets)
    api=verified(cache,'api')
    llm=verified(cache,'qwen') if args.llama else None
    index=tmp/'PackIndex.java'
    index.write_text('package vn.langkinhstem.aura; final class PackIndex {'
        +'static final String SPEECH="'+digest(assets/'index.txt')+'";'
        +'static final String QWEN="'+(LOCK['qwen']['sha256'] if llm else '')+'";}',encoding='ascii')
    classes=tmp/'classes'
    compile_java(args,classes,api,[HERE/(name+'.java') for name in
        ['AuraNative','PackFiles','SpeechEngine','NativeAnswer']]+[index])
    with zipfile.ZipFile(tmp/'classes.jar','w') as z:
        for f in classes.rglob('*.class'): z.write(f,f.relative_to(classes).as_posix())
    native='libsherpa-onnx-jni.so'
    with tarfile.open(verified(cache,'android'),'r:bz2') as archive:
        lib=archive.extractfile('./jniLibs/arm64-v8a/'+native).read()
    if hashlib.sha256(lib).hexdigest()!='3b0c37ddc5b032c30df30a02e8058f526c6a8f5ae3d8494e359045b9036c8b16':
        raise ValueError('jni')
    with zipfile.ZipFile(tmp/'aura.aar','w',allowZip64=True) as z:
        z.writestr('AndroidManifest.xml','<manifest xmlns:android="http://schemas.android.com/apk/res/android" '
                   'package="vn.langkinhstem.aura.pack"><uses-sdk android:minSdkVersion="26"/></manifest>')
        z.writestr('proguard.txt','-keep class vn.langkinhstem.aura.** { *; }\n-keep class com.k2fsa.sherpa.onnx.** { *; }\n')
        z.write(tmp/'classes.jar','classes.jar')
        z.write(api,'libs/sherpa.jar')
        z.writestr('jni/arm64-v8a/'+native,lib)
        for f in assets.rglob('*'):
            if f.is_file(): z.write(f,'assets/aura26/'+f.relative_to(assets).as_posix())
        if llm:
            binary=args.llama.read_bytes()
            if binary[:5]!=b'\x7fELF\x02' or binary[18:20]!=b'\xb7\x00' or b'Java_vn_langkinhstem_aura_NativeAnswer_run' not in binary:
                raise ValueError('Expected AArch64 JNI build')
            z.write(args.llama,'jni/arm64-v8a/libaura26.so')
            z.write(llm,'assets/aura26-qa/qwen.gguf')
    with zipfile.ZipFile(tmp/'aura.aar') as z:
        if z.testzip(): raise ValueError('CRC')
    if args.out.exists(): raise FileExistsError(args.out)
    os.replace(tmp/'aura.aar',args.out)
    print('QA only arm64-v8a',args.out.name,args.out.stat().st_size,digest(args.out))

if __name__=='__main__':
    p=argparse.ArgumentParser()
    p.add_argument('--cache',type=Path,required=True)
    p.add_argument('--android',type=Path,required=True,help='Android SDK android.jar API >= 31')
    p.add_argument('--ecj',type=Path)
    p.add_argument('--llama',type=Path,help='local build of libaura26.so, enables Qwen')
    p.add_argument('--out',type=Path,required=True)
    p.add_argument('--evaluation-only',action='store_true',required=True)
    a=p.parse_args()
    if a.out.suffix!='.aar' or a.out.exists(): p.error('Use a new .aar destination')
    with tempfile.TemporaryDirectory(dir=a.out.parent) as d:
        build(a,Path(d))
