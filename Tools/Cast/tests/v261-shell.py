from pathlib import Path
import sys,re
base=Path(sys.argv[1]) if len(sys.argv)>1 else Path(__file__).resolve().parents[3]
def read(p):return (base/'Assets'/p).read_text(encoding='utf-8-sig')
def mr(file):return read('External/Gemini/Scripts/MR01/Mr01'+file+'.cs')
home=read('_Project/Scripts/Demos/MrHome.cs')
nav=read('_Project/Scripts/Demos/MrHome.I13Navigation.cs')
shell=mr('LiveShellHost')
coord=mr('WorkspaceCoordinator')
spec=mr('ScreenCatalog')
ids=re.findall(r'{ Mr01ScreenId\.(\w\d\d), new Mr01ScreenSpec',spec)
assert len(ids)==len(set(ids))==63 and 'U04' in ids
assert 'Mr01ScreenId.U04' in coord and 'spec.Disabled' in coord
assert 'TogglePalmMenu(true)' in shell and 'ShowPalmMenu(Side.Left,false)' in shell
assert 'IsModalTarget(Transform target)' in home and 'if(CloseFrontOverlay?.Invoke()==true)return;' in home
assert 'SetSelectedGameObject(null)' in coord and 'gate.blocksRaycasts=gate.interactable=false' in home
assert all(('Gate_'+x) in nav for x in ['Learning','Practice','Apps','System'])
assert 'RemoveListener(action)' in nav and 'UnwireCoordinator' in mr('RuntimeBinder')
assert 'kb.escapeKey' in home and 'retryButton' in home and 'ExitToSafety' in home
assert 'SetMode(' not in home and 'Đã neo 6DoF' not in shell
assert 'TryGetBestHorizontalSurfaceWithBoundary' in shell
print('PASS static shell, 63 unique IDs, U04 denial, L09 entry, recovery independent of hand, focus retirement and rebind guards')
