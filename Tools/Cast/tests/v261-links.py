"""Check live owner bindings on the integrated tree. Reapplying upstream patches here would duplicate handlers."""
from pathlib import Path
src=Path(__file__).resolve().parents[3]
d=Path("Assets/_Project/Scripts/Demos")
m=Path("Assets/External/Gemini/Scripts/MR01")
p=src
home=(p/d/'MrHome.cs').read_text(encoding='utf-8-sig')
assert home.count('PronounceEnglish=AuraConsole.TryPronounceEnglish;')==1 and 'PronounceEnglish = null;' in home
cleanup=home.split("void OnDestroy()",1)[1].split("currentHome = null;",1)[0]
assert "if (ReferenceEquals(currentHome, this))" in cleanup and "if (PronounceEnglish == AuraConsole.TryPronounceEnglish) PronounceEnglish = null;" in cleanup
assert 'I10HandHost.IsModal=IsModalTarget' in home and 'I10HandHost.IsModal = null;' in cleanup
nav=(p/d/'MrHome.I13Navigation.cs').read_text(encoding='utf-8-sig')
assert nav.count('PronounceEnglish?.Invoke(Vocabulary[idx])')==1
assert 'BioOrganCount => 9;' in nav and '1, 2, 0, 3, 4, 5, 6, 7, 8' in nav
shell=(p/m/'Mr01LiveShellHost.cs').read_text(encoding='utf-8-sig')
assert 'ActiveOrganIndex==7' in shell and 'ActiveOrganIndex==8' in shell
g=(p/d/'MrHome.I13Gallery.cs').read_text(encoding='utf-8-sig')
assert g.count('partial void SyncStudyModel(bool reset)')==2
assert 'linked.Parameters(values.x,values.y,values.z)' in g and 'linked.ResetPose()' in g
print('PASS integrated static bindings H09 + AURA + BIO10 + STUDY10. Host symbols require 01 and 10. No Unity compilation.')
