import subprocess,tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[3]
policy=(root/'Assets/_Project/Scripts/Demos/I10Classroom.cs').read_text(encoding="utf-8-sig")
with tempfile.TemporaryDirectory() as tmp:
 p=Path(tmp)
 major=int(subprocess.check_output(['dotnet','--version']).split(b'.')[0])
 cs=p/'Caps.csproj'
 for define in ('PLAYER','DEBUG;UNITY_ENABLE_CHECKS;UNITY_INCLUDE_INSTRUMENTATION','STEM_CAST_WEBRTC','DEVELOPMENT_BUILD','UNITY_EDITOR','DEVELOPMENT_BUILD;STEM_CAST_WEBRTC'):
  cs.write_text(f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net{major}.0</TargetFramework><DefineConstants>{define}</DefineConstants></PropertyGroup></Project>')
  ready='true' if 'DEVELOPMENT_BUILD' in define or 'UNITY_EDITOR' in define else 'false'
  rtc='true' if 'STEM_CAST_WEBRTC' in define else 'false'
  (p/'Program.cs').write_text('''using System;
class Program {
 static int Main(){
  bool ok=READY, rtc=RTC;
  if((CastCapability.Blocker(true,true,true)==null)!=ok)return 1;
  if(CastCapability.Blocker(false,true,true)==null||CastCapability.Blocker(true,false,true)==null)return 2;
  if((CastCapability.Blocker(true,true,false)==null)!=(ok&&rtc))return 3;
  if(!ok && !CastCapability.Blocker(false,false,false).Contains("Development Build"))return 4;
  return 0;
 }
}
'''.replace('READY',ready).replace('RTC',rtc)+policy[policy.index('    public static class CastCapability'):policy.index('    public static class I10Classroom')],encoding='utf8')
  print("Profile",define,flush=True)
  subprocess.run(['dotnet','run','--project',str(cs)],check=True)
print('PASS .NET capability policy in 6 profiles, host absent/disabled/available and GPU readback')
