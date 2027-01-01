"""Execute lab logic from a checkout, with no Unity scene or camera."""
from pathlib import Path
import itertools,json,subprocess,sys,shutil,tempfile
root=Path(__file__).resolve().parents[2]
baseline='--before' in sys.argv
def read(path):
    if baseline:
        return subprocess.check_output(['git','show','61bb9ea:'+str(path)],cwd=root).decode().replace('\r\n','\n')
    return (root/path).read_text()
def block(s,key):
    start=s.index(key)
    i=s.index('{',start)
    level=1
    while level:
        i+=1
        level+=(s[i]=='{')-(s[i]=='}')
    return s[start:i+1]+'\n'
chem=read('Assets/_Project/Demos/Chemistry/Scripts/ChemistryLab.I13.cs')
src='using System; using System.Linq; namespace CardboardXR.Demos {\n'
src+=block(chem,'public readonly struct FreeLabReactionOutcome')+'partial class ChemistryLab {\n'
for key in ['sealed class ChemVesselState','public static FreeLabReactionOutcome EvaluateFreeLabReaction(', 'void ActivateVesselAsReceiver(', 'void Pour(double ml)', 'public bool TryStoreItemInNearestCabinet(']:
    src+=block(chem,key)
if not baseline:
    src+=chem[chem.index('static readonly (string Name, string Prefab)[] Equipment'):chem.index('sealed class ChemVesselState')]
    for line in chem.splitlines():
        if 'static int VesselSlot(int' in line or 'static int EquipmentKind(int' in line:src+=line+'\n'
    for key in ['static I13Solution Stock(', 'bool Deliver(']:
        src+=block(chem,key)
    src+=chem[chem.index('static bool NearNozzle('):chem.index('bool UseDropper(')]
    src+=block(chem,'sealed class Rule\n')+block(chem,'FreeLabReactionOutcome EvaluateWithCatalog(')
    src+='Rule[] reactions;\n'
    path='Assets/External/Gemini/ChemistryMR/Data/'
    rules=json.loads(read(path+'reactions-verified.json'))['rules']
    ids=[c['id'] for c in json.loads(read(path+'chemicals-inventory.json'))['chemicals']]
    assert len(rules)==11 and len(set(ids))==39
    expected={}
    for rule in rules:
        pair=tuple(sorted(rule['reactants']))
        assert len(pair)==2 and pair not in expected
        if 'requiredAlso' in rule:
            expected[pair]=2
            pair=tuple(sorted(rule['reactants']+rule['requiredAlso']))
        expected[pair]={'reaction':0,'no_reaction':1,'missing_condition':2}[rule['outcome']]
    cases=[' '.join(group)+' '+str(expected.get(group,3)) for size in (2,3)
           for group in itertools.combinations(sorted(ids),size)]
    src+=chem[chem.index('static float Rim('):chem.index('        int ReceiverSlot(')]
    for key in ['sealed class Reagent','int ReceiverSlot(', 'static bool TransferFlow(', 'ChemVesselState StepBottle(',
                'void UpdatePouring(', 'void SelectBottle(', 'void RetireStream(', 'public static float EvaluatePhysicalTiltPour(']:
        src+=block(chem,key)
    for line in chem.splitlines():
        if 'public const float PhysicalPour' in line:src+=line+'\n'
    src+=block(chem,'public static bool AdvanceStir(')
    i=chem.index('public static bool InCabinetReach(')
    src+=chem[i:chem.index(';',i)+1]
src+='\n}}\n'
sdk=Path(shutil.which('dotnet')).resolve().parent
def last(pattern):
    return sorted(sdk.glob(pattern))[-1]
compiler=last('sdk/8.*/Roslyn/bincore/csc.dll')
refs=['-r:'+str(p) for p in last('packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0').glob('*.dll')]
with tempfile.TemporaryDirectory() as d:
    f=Path(d)/'lab.cs'
    f.write_text(src)
    f.with_suffix('.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'net8.0','framework':{'name':'Microsoft.NETCore.App','version':'8.0.0'}}}))
    subprocess.run(['dotnet',compiler,'-nologo','-nowarn:0649,0414,0169','-define:'+('BASELINE' if baseline else 'V26'),'-out:'+str(f.with_suffix('.dll')),*refs,f,root/'QA/Hands/LabRegression.cs',root/'Assets/_Project/Scripts/Demos/I13Solution.cs'], check=True)
    print('SIMULATED chemistry C# '+('61bb9ea' if baseline else 'worktree'),flush=True)
    args=[]
    if not baseline:
        dataset=Path(d)/'rules.json'
        dataset.write_text(json.dumps(rules))
        probes=Path(d)/'cases.txt'
        probes.write_text('\n'.join(cases))
        args=[dataset,probes]
    sys.exit(subprocess.run(['dotnet',f.with_suffix('.dll'),*args]).returncode)
