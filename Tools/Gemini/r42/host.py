"""Test the R42 source and its AAR through real x64 JNI, with fake Android services.
Only synthetic material from the repository protocol is fed to the harness."""
import hashlib,os,subprocess,sys,tempfile,zipfile,shutil
from pathlib import Path
from build_vi import HERE, OLD, PLUG, verified
from pack_host import stubs as legacy_stubs

DEPS={
 'vosk-0.3.45.jar':'9e38e96e4448a41d889bb254b2f8424945554945c6e77e1cd97a3d8633fac2ba',
 'jna-5.18.1.jar':'260c4b1e22b1db9e110ee441c4f13ce115f841fa48c41d78750986214b395557',
 'json-20250517.jar':'3ea61b2a06e31edf1c91134fe9106b0ebb16628be169f3db75bc7a2b06b45796'}
def host(cache,aar,deps,mode):
    stubs=dict(legacy_stubs)
    stubs['android.os.Process']='public class Process { public static final int THREAD_PRIORITY_BACKGROUND=10; public static void setThreadPriority(int n){} }'
    stubs['android.content.Context']=stubs['android.content.Context'].replace('public volatile int permission;', '''
        public volatile int permission;
        public java.io.File getFilesDir(){return new java.io.File(getNoBackupFilesDir(),"legacy");}
    ''')
    with tempfile.TemporaryDirectory() as tmp:
        root=Path(tmp)
        jars=[]
        for name,expected in DEPS.items():
            p=deps/name
            if hashlib.sha256(p.read_bytes()).hexdigest()!=expected:raise ValueError(name)
            jars.append(str(p.resolve()))
        with zipfile.ZipFile(aar) as z:
            for n in z.namelist():
                if n.startswith('assets/aura26/') or n=='classes.jar': z.extract(n,root)
        with zipfile.ZipFile(root/'classes.jar') as z:
            for n in z.namelist():
                if mode!='legacy' or not n.endswith('SherpaVi.class'):z.extract(n,root)
        if mode=='legacy':
            for p in (PLUG/'AuraSpeech.androidlib/assets').glob('*.zip'):
                shutil.copyfile(p,root/'assets'/p.name)
        for name,body in stubs.items():
            pkg,cls=name.rsplit('.',1)
            (root/(cls+'.java')).write_text('package '+pkg+';\n'+body,encoding='utf8')
        compiler=['java','-jar',os.environ['ECJ_JAR'],'-1.8'] if os.getenv('ECJ_JAR') else ['javac']
        cp=os.pathsep.join([str(root),str(verified(cache,'api')),str(verified(cache,'linux')),*jars])
        subprocess.run([*compiler,'-proc:none','-encoding','UTF-8','-cp',cp,'-d',root,
            PLUG/'AuraNative.java',PLUG/'AuraSpeech.java',HERE/'HostCheck.java',*root.glob('*.java')],check=True)
        lines=(OLD/'commands.txt').read_text().splitlines()
        packet=lines[:7]
        if mode=='suite':
            packet=lines+(OLD/'turns.txt').read_text().splitlines()+(OLD/'wake.txt').read_text().splitlines()
            packet+=['xin chào trợ lý '+s for s in lines]*3
            packet+=['xin chào trợ lý '+s.replace("mở youtube","mở video").replace("mở pdf","mở tài liệu")+' giúp tôi' for s in lines]
        assert len(packet)==(180 if mode=='suite' else 7)
        subprocess.run(['java','-cp',cp,'-Dtest.store='+str(root/'store'),'-Dtest.assets='+str(root/'assets'),
             'vn.langkinhstem.aura.HostCheck',str(cache/'pack'),mode],input=('\n'.join(packet)+'\n').encode(),
             check=True,timeout=360)

if __name__=='__main__':
    host(Path(sys.argv[1]),Path(sys.argv[2]),Path(sys.argv[3]),sys.argv[4])
