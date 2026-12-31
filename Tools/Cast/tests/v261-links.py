"""Apply all on-top linkage patches to isolated copies. No changes to owner sources."""
from pathlib import Path
import subprocess,shutil,tempfile
src=Path(__file__).resolve().parents[3]
d=Path("Assets/_Project/Scripts/Demos")
m=Path("Assets/External/Gemini/Scripts/MR01")
with tempfile.TemporaryDirectory() as tmp:
 p=Path(tmp)
 for f in [d/"MrHome.cs",d/"MrHome.I13Navigation.cs",d/"MrHome.I13Gallery.cs",m/"Mr01LiveShellHost.cs"]:
  (p/f).parent.mkdir(parents=True,exist_ok=True)
  shutil.copy(src/f,p/f)
 patches=[str(src/'HANDOFF/08'/('V26.1-'+name+'.patch')) for name in ('H09','AURA','BIO10','STUDY10')]
 subprocess.run(['git','apply','--check',*patches],cwd=p,check=True)
 subprocess.run(['git','apply','--whitespace=nowarn',*patches],cwd=p,check=True)
 home=(p/d/'MrHome.cs').read_text(encoding='utf-8-sig')
 assert 'PronounceEnglish=AuraConsole.TryPronounceEnglish;' in home
 assert 'if(currentHome==null && PronounceEnglish==AuraConsole.TryPronounceEnglish)PronounceEnglish=null;' in home
 assert 'I10HandHost.IsModal=IsModalTarget' in home
 nav=(p/d/'MrHome.I13Navigation.cs').read_text(encoding='utf-8-sig')
 assert 'BioOrganCount => 9;' in nav and '1, 2, 0, 3, 4, 5, 6, 7, 8' in nav
 shell=(p/m/'Mr01LiveShellHost.cs').read_text(encoding='utf-8-sig')
 assert 'ActiveOrganIndex==7' in shell and 'ActiveOrganIndex==8' in shell
 g=(p/d/'MrHome.I13Gallery.cs').read_text(encoding='utf-8-sig')
 assert g.count('partial void SyncStudyModel(bool reset)')==2
 assert 'linked.Parameters(values.x,values.y,values.z)' in g and 'linked.ResetPose()' in g
 print('PASS isolated patch application H09 + AURA + BIO10 + STUDY10. Host symbols require 01 and 10. No Unity compilation.')
