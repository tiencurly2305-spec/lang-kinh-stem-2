"""Execute the C# surface normalization with oriented world-space fixtures, outside Unity."""
from pathlib import Path
import subprocess,tempfile,sys
root=Path(__file__).resolve().parents[3]
m=root/'Assets/External/Gemini/Scripts/MR01'
read=lambda p:p.read_text(encoding='utf-8-sig')
panel=read(m/'Mr01AppPanelController.cs')
host=read(m/'Mr01FloatingAppHost.cs')
java=read(root/'Assets/Plugins/Android/StemPdfPicker.java')
nav=read(root/'Assets/_Project/Scripts/Demos/MrHome.I13Navigation.cs')
assert 'InverseTransformPoint(hit.worldPosition)' in panel and 'hit.gameObject!=surface.gameObject' in panel
assert 'var c=surface.uvRect' in panel and 'host.FollowPdf(uv)' in panel and 'EventTriggerType.Scroll' in panel
assert 'sessions.size()>=2' in java and 'private static Session current' not in java
assert 'getGotoLinks()' in java and 'getLinkContents()' in java and 'allowed(uri)' in java
assert 'target==pendingLink' in host and 'IdnHost' in host and 'host.Park()' in panel and 'SetActiveHost(host)' in panel
binder=read(m/'Mr01RuntimeBinder.cs')
assert 'screen==Mr01ScreenId.U01 || screen==Mr01ScreenId.U02 || screen==Mr01ScreenId.U05' in binder
assert 'm_AppController.ActiveHost' in binder and 'Mr01ScreenId.U01, Mr01RoomType.SystemSettings' not in binder
assert 'other.HasContent && host.HasContent' in panel and 'if(other)other.CloseContent()' in panel
assert 'TryLoadCatalogPrefab?.Invoke(prefab)' in nav and 'PronounceEnglish?.Invoke(' in nav and 'Enter("history")' in nav
print('PASS source wiring of world hit, scroll, bounded sessions, HTTPS, PDF, K01, K02')
if '--static' in sys.argv:sys.exit()
method=panel[panel.index('        internal static bool MapUV'):panel.index('        internal static bool HitUV')]
source='using System;using System.Numerics;class Program {\n'+method+"""
 static void Main(){
  int tests=0;
  foreach(float w in new[]{450f,900f})
  foreach(float angle in new[]{0f,.72f})
  foreach(float crop in new[]{1f,.5f})
  foreach(var p in new[]{(0f,0f),(0f,1f),(1f,0f),(1f,1f),(.5f,.5f)}){
    var t=Matrix4x4.CreateScale(.002f)*Matrix4x4.CreateRotationY(angle)*Matrix4x4.CreateTranslation(1,2,3);
    if(!Matrix4x4.Invert(t,out var inv))throw new Exception();
    var local=new Vector3(w*(p.Item1-.25f),240*(p.Item2-.5f),0);
    var hit=Vector3.Transform(Vector3.Transform(local,t),inv);
    float start=(1-crop)/2;
    if(!MapUV(hit.X,hit.Y,-w/4,-120,w,240,start,1-start,crop,-crop,out var u,out var v)
      || Math.Abs(u-(start+crop*p.Item1))>.00001f || Math.Abs(v-(1-start-crop*p.Item2))>.00001f)
      throw new Exception("wrong texture coordinate");
    tests++;
  }
  foreach(float bad in new[]{float.NaN,float.PositiveInfinity,-1f,9f}){
    if(MapUV(bad,1,0,0,2,2,0,1,1,-1,out _,out _))throw new Exception();
    tests++;
  }
  Console.WriteLine("PASS .NET MapUV "+tests+" center, corners, rotation, resize, crop, invalid. Synthetic transforms only");
 }
}
"""
with tempfile.TemporaryDirectory() as tmp:
 p=Path(tmp)
 major=int(subprocess.check_output(['dotnet','--version']).split(b'.')[0])
 (p/'Map.csproj').write_text(f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net{major}.0</TargetFramework></PropertyGroup></Project>')
 (p/'Program.cs').write_text(source)
 subprocess.run(['dotnet','run','--project',str(p/'Map.csproj')],check=True)
