"""Install the separately delivered QA-only AAR in a disposable R42 checkout, never an APK."""
import argparse, hashlib, io, re, shutil, zipfile
from pathlib import Path

PIN='dcc2e83addcdc943d7c9f1a43db3b8956ab595bd2fe5edc4ee89f2661484ed3b'
GUID='7ef47fdb91de459da43225270b7ce4da'
FALLBACK={
    'jna-5.18.1.aar':'7f053e3ec99e14dd71259c82c1c8a02738d64a13c31226b2acc170f3060951e0',
    'vosk-android-0.3.75.aar':'ab2f8b91ac8051561aa325546b35fed9a68b36b8121bac5c6fb927525c4adfad',
    'AuraSpeech.androidlib/assets/aura-vosk-model-small-vn-0.4.zip':'efe5c8494212110471a79befc48c79da679e5b1fc52a4ffb500222ff86d622e5'}

def verify(path,expected):
    with path.open('rb') as f:
        if hashlib.file_digest(f,'sha256').hexdigest()!=expected:
            raise ValueError('Unexpected content: '+path.name)

def install(root,source,apply):
    plug=root/'Assets/Plugins/Android'
    dest=plug/'AuraR42Cpu.aar'
    meta=dest.with_suffix('.aar.meta')
    if 'vn.langkinhstem.aura.SherpaVi' not in (plug/'AuraNative.java').read_text(encoding='utf8'):
        raise ValueError('Apply R42 AURA source first')
    verify(source,PIN)
    for file,digest in FALLBACK.items():verify(plug/file,digest)
    spec=(plug/'vosk-android-0.3.75.aar.meta').read_text(encoding='utf8')
    spec=re.sub(r'(?m)^guid: [a-f0-9]{32}$','guid: '+GUID,spec)
    if 'guid: '+GUID not in spec:raise ValueError('Unexpected Unity metadata')
    if dest.exists():verify(dest,PIN)
    if meta.exists() and meta.read_text(encoding='utf8')!=spec:raise ValueError('Conflicting metadata')
    for path in (root/'Assets').rglob('*.meta'):
        if path!=meta and ('guid: '+GUID).encode() in path.read_bytes():
            raise ValueError('GUID collision')
    for path in (root/'Assets').rglob('*.aar'):
        if path==dest:continue
        with zipfile.ZipFile(path) as z:
            for item in z.namelist():
                if item.endswith('libsherpa-onnx-jni.so'):raise ValueError('Duplicate native library')
                if item.endswith('.jar'):
                    with zipfile.ZipFile(io.BytesIO(z.read(item))) as jar:
                        if any(n.endswith('/aura/AuraNative.class') or n.startswith('com/k2fsa/sherpa/onnx/') for n in jar.namelist()):
                            raise ValueError('Duplicate AURA or Sherpa classes')
    if apply:
        if not dest.exists():
            with source.open('rb') as f, dest.open('xb') as out:shutil.copyfileobj(f,out)
        verify(dest,PIN)
        if not meta.exists():
            with meta.open('x',encoding='utf8',newline='\n') as out:out.write(spec)
        print('PASS local QA AAR and Android metadata installed. Keep outside commit and public packages.')
    else:print('PASS preflight, Vosk/JNA and adapter. No files changed.')

if __name__=='__main__':
    p=argparse.ArgumentParser()
    p.add_argument('aar',type=Path)
    p.add_argument('--apply',action='store_true')
    p.add_argument('--root',default=Path(__file__).resolve().parents[3],type=Path)
    a=p.parse_args()
    install(a.root.resolve(),a.aar.resolve(),a.apply)
