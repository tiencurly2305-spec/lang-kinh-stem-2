"""Exercise production eligibility and snap maths offline. Check provenance of loaded meshes."""
from pathlib import Path
import json, hashlib, re, subprocess, tempfile, shutil
root = Path(__file__).resolve().parents[2]
external = root/'Assets/External'
parts = json.loads((external/'Gemini/HeartG12/Data/topic5-heart-parts.json').read_text())['parts']
chem = json.loads((external/'Gemini/ChemistryMR/Data/chemicals-inventory.json').read_text())['chemicals']
assert len(parts) == len({x['partKey'] for x in parts}) == 38
assert all(x['meshName'] == 'VH_M_'+x['partKey'] and x['roleVi'].strip() and x['recommendedLabelVi'] for x in parts)
heart = (external/'Gemini/HeartG12/Prefabs/Heart_Anatomy_MR01.prefab').read_text().splitlines()
assert all(heart.count('  m_Name: '+x['meshName']) == 2 for x in parts)
assert len(chem) == len({x['id'] for x in chem}) == 39
print('PASS data: 38 unique heart mesh/role keys, 39 unique reagent IDs',flush=True)
manifest = json.loads((external/'Grap/Manifests/grap-models-manifest.json').read_text())
for key, license_id in [('bio.surgical_dissection_kit_separable','Apache-2.0'),('bio.cc0_dissection_tray','CC0'),
    ('bio.hra_brain_allen','CC BY 4.0'),('bio.animal_cell_separable_organelles','Apache-2.0'),
    ('bio.pdb_1bna_bdna_double_helix','CC0'),('chem.titration_burette_stand_separable','Apache-2.0'),
    ('chem.cc0_lab_tongs_pliers','CC0')]:
    asset = next(x for x in manifest['assets'] if x['modelId'] == key)
    assert asset['license'].startswith(license_id)
    prefab = root/asset['urpPrefab']['path']
    assert asset['urpPrefab']['unityGuid'] in Path(str(prefab)+'.meta').read_text()
    if key.startswith(('bio.hra_brain','bio.animal_cell','bio.pdb')):
        binding=(root/'Assets/_Project/Resources/I13'/(prefab.stem+'.asset')).read_text()
        assert asset['urpPrefab']['unityGuid'] in binding
        fid=re.search(r'prefab: \{fileID: (\d+)',binding)[1]
        assert ('  m_Name: '+prefab.stem+'\n') in prefab.read_text().split('--- !u!1 &'+fid+'\n')[1].split('--- !u!')[0]
    for lod in ('lod0','lod1'):
        model = root/asset[lod]['path']
        assert hashlib.sha256(model.read_bytes()).hexdigest() == asset[lod]['sha256']
        if key == 'bio.surgical_dissection_kit_separable':
            split = external/'Grap/Biology/SplitMeshes'/('bio_surgical_dissection_kit_separable_'+lod.upper()+'_Parts.asset')
            guid = re.search('guid: ([a-f0-9]+)',Path(str(split)+'.meta').read_text())[1]
            for part in asset[lod]['subParts']:
                name = part['name']
                if not name.startswith('Tool_'): continue
                assert name in prefab.read_text() and name in split.read_text()
            assert prefab.read_text().count('guid: '+guid) >= 6
    print('PASS manifest + source hashes',key,license_id,'LOD0/LOD1',flush=True)
bio = (root/'Assets/_Project/Scripts/Demos/BiologyLesson.I13.cs').read_text()
def method(name):
    i = bio.index('public static bool '+name)
    return bio[i:bio.index('\n        }',i)+10]
src = """
using System;
using System.Numerics;
struct Pose {
    public Vector3 position;
    public Quaternion rotation;
    public Pose(Vector3 p, Quaternion q){position=p; rotation=q;}
}
static class Test {
    static float Angle(Quaternion a,Quaternion b) =>
        (float)(360/Math.PI*Math.Acos(Math.Min(1,Math.Abs(Quaternion.Dot(a,b)))));
"""
src += '\n'.join(re.findall('public const float (?:SocketSnap|PhysicalTool)[^;]+;',bio))
src += method('TryEvaluateWorldSocketSnap').replace('Mathf.Max','Math.Max').replace('Quaternion.Angle','Angle')
src += method('MatchesSocket').replace('scale.x','scale.X').replace('scale.y','scale.Y').replace('scale.z','scale.Z').replace('home.x','home.X').replace('home.y','home.Y').replace('home.z','home.Z')
i = bio.index('public static bool EligibleContact')
src += bio[i:bio.index(';',i)+1]
src += """
    static void Main(){
        int n=0;
        foreach(var id in new[]{"a","b"})
        foreach(float z in new[]{1f,.98f,1.03f,0f,-1f,float.NaN}) {
            bool ok=MatchesSocket(id,"Socket_a",new Vector3(1,1,z), Vector3.One);
            if(ok!=(id=="a" && (z==1f || z==.98f))) throw new Exception("socket id/scale");
        }
        Console.WriteLine("PASS SIM 12 socket ID and local scale cases");
        foreach(bool loose in new[]{false,true})
        foreach(bool forceps in new[]{false,true})
        foreach(float gap in new[]{0f,.01f,.013f,.065f,float.NaN}){
            if(EligibleContact(forceps,loose,gap)!=(loose==forceps && gap<=.012f)) throw new Exception("tool");
            n++;
        }
        Console.WriteLine($"PASS SIM {n} tool/part distance gates");
        n=0;
        foreach(float scale in new[]{.25f,.5f,1,2})
        foreach(float yaw in new[]{0,90,180}){
            var q=Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw*MathF.PI/180);
            var socket=Vector3.Transform(new Vector3(.04f,.06f,.08f)*scale,q);
            foreach(float gap in new[]{0f,.064f,.066f,.15f})
            foreach(float angle in new[]{0,41,43,90}){
                var pos=socket+Vector3.UnitZ*gap;
                var rot=q*Quaternion.CreateFromAxisAngle(Vector3.UnitX,angle*MathF.PI/180);
                bool snap=TryEvaluateWorldSocketSnap(pos,rot,socket,q,SocketSnapRadiusMeters,out var result);
                if(snap!=(gap<=.065f && angle<=42) || result.position!=(snap?socket:pos) ||
                    result.rotation!=(snap?q:rot)) throw new Exception("socket");
                n++;
            }
        }
        Console.WriteLine($"PASS SIM {n} live socket radius/angle cases with System.Numerics");
    }
}
"""
sdk = Path(shutil.which('dotnet')).resolve().parent
refs = ['-r:'+str(p) for p in sorted(sdk.glob('packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0'))[-1].glob('*.dll')]
with tempfile.TemporaryDirectory() as d:
    path = Path(d)/'bio.cs'
    path.write_text(src)
    path.with_suffix('.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
    subprocess.run(['dotnet',sorted(sdk.glob('sdk/8.*/Roslyn/bincore/csc.dll'))[-1],'-nologo',*refs,'-out:'+str(path.with_suffix('.dll')),path],check=True)
    subprocess.run(['dotnet',path.with_suffix('.dll')],check=True)
