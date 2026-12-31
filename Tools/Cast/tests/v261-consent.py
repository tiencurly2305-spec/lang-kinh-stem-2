"""Run the actual CastSelection constructor and invalidation predicate against narrow host fixtures."""
from pathlib import Path
import sys,subprocess,tempfile
path=Path(__file__).resolve().parents[3]/'Assets/StemCast/CastPublicView.cs'
s=path.read_text(encoding='utf-8-sig')
code=s[s.index('    internal sealed class CastSelection'):s.index('        internal static bool TrySelect')]+s[s.index('        internal bool StillApproved'):s.index('    // Offscreen command list')]
assert 'hasLesson = demo;' in code and 'revision=demo.AuraContextRevision' in code
if '--static' in sys.argv:print('PASS static context initialization');sys.exit()
fixture="""
using System;
class Obj {public bool isActiveAndEnabled=true;public static implicit operator bool(Obj o)=>o!=null;}
class Transform:Obj {public string name="lung";public Transform gameObject=>this;public bool activeInHierarchy=true;
 public bool IsChildOf(Transform t)=>t!=null;public Transform Find(string name)=>null;}
enum LessonView {Heart,Lungs}
class Demo:Obj {public int AuraContextRevision=9,AuraTopic=6;public LessonView CurrentLessonView=LessonView.Lungs;public Transform transform=new Transform(),AuraModel=new Transform();}
class Scene {public bool IsValid()=>true;public bool isLoaded=true;}
class CoreServices:Obj {public CoreServices Demos=>this;public CoreServices Current=>this;public string Id="biology";public bool IsBusy=false;}
class I10ClassroomContent:Obj {public static int Revision;public string ScopeId="biology",PublicText="",PublicTitle="";public Transform VisualRoot=new Transform();}
"""
test="""
class Program {
 static void Check(bool success){if(!success)throw new Exception("approval regression");}
 static void Main(){
  var core=new CoreServices();var scene=new Scene();var d=new Demo();var root=d.AuraModel;
  var s=new CastSelection("biology","biology",scene,root,d,null);
  Check(s.StillApproved(core));
  d.AuraTopic++;Check(!s.StillApproved(core));d.AuraTopic--;
  d.AuraModel=new Transform();Check(!s.StillApproved(core));d.AuraModel=root;
  d.CurrentLessonView=LessonView.Heart;Check(!s.StillApproved(core));d.CurrentLessonView=LessonView.Lungs;
  core.Id="physics";Check(!s.StillApproved(core));core.Id="biology";
  scene.isLoaded=false;Check(!s.StillApproved(core));scene.isLoaded=true;
  d.AuraContextRevision++;Check(!s.StillApproved(core));
  var m=new I10ClassroomContent();
  var marker=new CastSelection("biology","biology",scene,m.VisualRoot,null,m);
  Check(marker.StillApproved(core));
  I10ClassroomContent.Revision++;Check(!marker.StillApproved(core));
  Console.WriteLine("PASS .NET CastSelection nonzero context + wrong topic/model/view/room/scene/revision and stale marker rejection (fixtures)");
 }
}
"""
with tempfile.TemporaryDirectory() as tmp:
 p=Path(tmp)
 major=int(subprocess.check_output(['dotnet','--version']).split(b'.')[0])
 (p/'Check.csproj').write_text(f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net{major}.0</TargetFramework></PropertyGroup></Project>')
 (p/'Program.cs').write_text(fixture+code.replace('        CastSelection(','        internal CastSelection(')+test,encoding='utf8')
 subprocess.run(['dotnet','run','--project',str(p/'Check.csproj')],check=True)
