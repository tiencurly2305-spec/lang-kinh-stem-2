"""Verify serialized and dynamic routes on a full checkout, optionally with a separate base asset directory."""
from pathlib import Path
import sys,re
src=Path(__file__).resolve().parents[3]
assets=Path(sys.argv[1]) if len(sys.argv)>1 else src
d=src/'Assets/_Project/Scripts/Demos'
shell=(src/'Assets/External/Gemini/Scripts/MR01/Mr01LiveShellHost.cs').read_text()
nav=(d/'MrHome.I13Navigation.cs').read_text()
g=(d/'MrHome.I13Gallery.cs').read_text()
demos=assets/'Assets/_Project/Demos'
for name,script in [('Chemistry','ChemistryLab'),('Biology','BiologyLesson'),('Physics','PhysicsLesson')]:
    path=f'Assets/_Project/Demos/{name}/{name}.unity'
    assert path in (demos/'DemoCatalog.asset').read_text()
    scene=(assets/path).read_text()
    meta=(demos/'Chemistry/Scripts' if name=='Chemistry' else assets/'Assets/_Project/Scripts/Demos')/(script+'.cs.meta')
    guid=re.search('guid: (\\w+)',meta.read_text()).group(1)
    assert guid in scene and '.'+script in scene
    print('PASS serialized',name,script,guid)
assert 'OpenFreeLab();' in (demos/'Chemistry/Scripts/ChemistryLab.cs').read_text()
assert 'GetComponent<MrHome>()' in (d/'LobbyFlow.cs').read_text() and 'AutoMount()' in shell
assert 'Enter("biology",biologyOrgan:organs[selected])' in nav and 'Enter("chemistry")' in nav
assert 'InitialBiologyOrgan' in (d/'BiologyLesson.cs').read_text()
assert 'LessonContextChanged += SyncLessonScreen' in shell and 'stem.EvaluateActiveParabola' in shell
assert 'GraphValue(x)' in g and g.count('PublishGallery(index);')==2 and 'next/galleryParamValue' in g
assert not re.search(r'localScale [*]= (0.92|1.08)',g) and 'Approximately(next,galleryParamValue)' in g
assert all(f'"T0{i}"' in g for i in range(1,6))
print('PASS route contracts + bounded parameter source. Unity/HONOR NOT RUN')
