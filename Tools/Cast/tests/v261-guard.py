"""Check preprocessor gates, including the UI that remains in a non-development player."""
import sys,subprocess
from pathlib import Path
root=Path(sys.argv[1]).resolve() if len(sys.argv)>1 else Path(__file__).resolve().parents[3]
A=root/'Assets/StemCast'
D=root/'Assets/_Project/Scripts/Demos'
for defines,host in [((),False),(('DEBUG','UNITY_ENABLE_CHECKS','UNITY_INCLUDE_INSTRUMENTATION'),False),(('STEM_CAST_WEBRTC',),False),(('DEVELOPMENT_BUILD',),True),(('UNITY_EDITOR',),True),(('DEVELOPMENT_BUILD','STEM_CAST_WEBRTC'),True)]:
 def enabled(p):
  return bool(subprocess.check_output(['cpp','-P','-w',*['-D'+s for s in defines],str(p)]).strip())
 assert enabled(D/'I10MrLan.cs')
 for file in ['I10CastHost','W08Cast','I10CastBridge','JpegSink','CastPublicView']:
  assert enabled(A/(file+'.cs'))==host
 assert enabled(A/'RtcSink.cs')==(host and 'STEM_CAST_WEBRTC' in defines)
 print('PASS preprocessing',defines,'host',host,'I10MrLan present')
host=(A/'I10CastHost.cs').read_text()
source=(A/'CastPublicView.cs').read_text()
assert 'StreamWriter' not in host and 'persistentDataPath' not in host
assert 'CastCapability.Blocker' in (D/'I10Classroom.cs').read_text()
assert 'LessonMask = 0' in host and 'mono.enabled = true' not in host
assert 'Graphics.ExecuteCommandBuffer' in source and 'Graphics.DrawMesh(' not in source
assert 'ClassroomHeart' not in source and 'AuraContextRevision!=revision' in source
assert 'skin.BakeMesh' in source and 'source.Marker.Permits(image)' in source
assert 'Switching += Stop' in host and 'DemoLoaded' in host and 'OnApplicationFocus' in host
print('PASS static policy guards, no default disk telemetry, explicit mono draw list, context invalidation')
