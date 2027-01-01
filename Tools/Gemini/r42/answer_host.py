"""Optional Qwen smoke on Linux. Reuse a verified, local, app-private test file via a link."""
import os,sys,subprocess,tempfile
from pathlib import Path
from build_vi import HERE, OLD, PLUG, verified
from pack_host import stubs

TEST = r'''
package vn.langkinhstem.aura;
import android.os.PowerManager;
public final class AnswerHost {
    static void check(boolean b){ if(!b)throw new AssertionError(); }
    public static void main(String[] args)throws Exception {
        try {
            AuraSpeech port=new AuraSpeech(new android.content.Context(),false);
            String prompt="Bài học: Tim bơm máu đi khắp cơ thể. Câu hỏi: Tim có chức năng gì?";
            check(port.askLocal("mở phòng toán")==0);
            PowerManager.thermal=2;
            check(port.askLocal(prompt)==0);
            PowerManager.thermal=0;
            long id=port.askLocal(prompt);
            check(id>0);
            String result=null;
            for(int i=0;i<810 && result==null;i++){Thread.sleep(10);result=port.take(id);}
            check(result!=null && result.contains("bơm máu") && port.take(id)==null);
            System.out.println("PASS Qwen real answer on host via AuraSpeech.askLocal, heat guard and command rejection, one result");
            port.close();
            System.exit(0);
        } catch(Throwable failure){failure.printStackTrace();System.exit(1);}
    }
}'''

def main(cache,lib):
    model=verified(cache,'qwen')
    import pack
    key=pack.LOCK['qwen']['sha256']
    with tempfile.TemporaryDirectory() as tmp:
        root=Path(tmp)
        (root/(key+'.gguf')).symlink_to(model.resolve())
        for name,body in stubs.items():
            pkg,cls=name.rsplit('.',1)
            (root/(cls+'.java')).write_text('package '+pkg+';\n'+body,encoding='utf8')
        (root/'AnswerHost.java').write_text(TEST,encoding='utf8')
        (root/'PackIndex.java').write_text('package vn.langkinhstem.aura; class PackIndex{static final String QWEN="'+key+'",SPEECH="";}')
        compiler=['java','-jar',os.environ['ECJ_JAR'],'-1.8'] if os.getenv('ECJ_JAR') else ['javac']
        subprocess.run([*compiler,'-proc:none','-encoding','UTF-8','-d',root,PLUG/'AuraSpeech.java',
                        OLD/'PackFiles.java',OLD/'NativeAnswer.java',OLD/'AnswerCheck.java',HERE/'OfflineAnswer.java',
                        *root.glob('*.java')],check=True)
        for cls in ['AnswerHost','AnswerCheck']:
            subprocess.run(['java','-cp',root,'-Dtest.store='+str(root),'-Djava.library.path='+str(cache),
                            'vn.langkinhstem.aura.'+cls,model],cwd=lib,env=dict(os.environ,LD_LIBRARY_PATH=str(lib)),
                           check=True,timeout=50)
if __name__=='__main__':main(Path(sys.argv[1]).resolve(),Path(sys.argv[2]).resolve())
