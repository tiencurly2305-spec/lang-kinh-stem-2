"""Read pinned AA blobs from a separate checkout. No runtime or binary assets copied."""
import sys, subprocess, json, hashlib, csv, pathlib
aa='ebc34186c456a0b1ee04d857143453cdfa44cdd1'
refs=[]
def blob(path,license='AA project reference only',source=''):
    data=subprocess.check_output(['git','-C',sys.argv[1],'show',aa+':'+path])
    refs.append(dict(path=path,sha256=hashlib.sha256(data).hexdigest(),license=license,source=source))
    return data
def write(path,value):
    pathlib.Path(path).write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n')
g='Assets/External/Gemini/'
chem=json.loads(blob(g+'ChemistryMR/Data/chemicals-inventory.json'))['chemicals']
rules=json.loads(blob(g+'ChemistryMR/Data/reactions-verified.json'))['rules']
parts=json.loads(blob(g+'HeartG12/Data/topic5-heart-parts.json'))['parts']
models=json.loads(blob('Assets/External/Grap/Manifests/grap-models-manifest.json'))['assets']
blob('QA/Hands/MATRIX-28.csv')
blob('HANDOFF/gemini/V25.3-MR01-ACCEPTANCE-63ID.md')
blob(g+'HeartG12/HANDOFF-G12-CP1.md')
nih=('CC BY 4.0 • Human Reference Atlas, Body, Male 3DPX-021022 • NIH 3D','https://3d.nih.gov/entries/21022')
heart=blob('Assets/_Project/Demos/Biology/Resources/SinhHoc/Tim.fbx',*nih)
vessels=blob("Assets/_Project/Demos/Biology/Resources/SinhHoc/Mach_tim.fbx",*nih)
body=blob(g+'BiologyNIH3D/Models_Mobile/Co_the_Mobile_LOD1.fbx',*nih)
assets={'skin':refs[-1]['path'],'heart':refs[-3]['path'],'vessels':refs[-2]['path']}
for m in models:
    key=m['modelId']
    if key.startswith(('bio.hra_','bio.animal_cell','bio.pdb_1bna','bio.cc0_magnifying')):
        p=m['lod1']['path']
        data=blob(p,m['license']+' • '+str(m['author']),m['sourceUrl'])
        assert data.startswith(b'#') and b'\nv ' in data
        assets[key]=p
assert len({p['meshName'] for p in parts})==len({p['partKey'] for p in parts})==38
assert len(set(x['id'] for x in chem))==39
write('atlas.json',dict(assets=assets,parts=[dict(id=p['partKey'],group=p['group'],mesh=p['meshName'],
    asset='heart' if p['meshName'].encode() in heart else 'vessels', nameInFBX=p['meshName'].encode() in (heart+vessels)) for p in parts]))
# Virtual container defaults, never chemical concentrations or student instructions.
bottles=[dict(id=x['id'],group=x['shelf'],state=x['state'],unit='g' if x['state']=='solid' else 'mL',
              capacity=50 if x['state']=='solid' else 100,amount=25 if x['state']=='solid' else 60) for x in chem]
chapters={'Ion và kết tủa':['rx_fecl3_naoh','rx_nacl_kno3'],'Axit và bazơ':['rx_hcl_naoh'],
          'Kim loại':['rx_fe_hcl','rx_cu_hcl','rx_ag_hcl'],'Phức chất':['rx_cuso4_nh3'],
          'Sinh học phân tử':['rx_starch_i2','rx_protein_biuret']}
library=[]
for r in rules:
    chapter=next((c for c,v in chapters.items() if r['id'] in v),None)
    if not chapter: continue
    library.append(dict(chapter=chapter,ids=r['reactants'],kind=r['outcome'],effects=r['effects'],
                        label=r.get('equation') or '',illustrativeOnly=r['id'] in ['rx_starch_i2','rx_protein_biuret','rx_cuso4_nh3']))
write('lab.json',dict(bottles=bottles,library=library))
write('sources.json',dict(role='Codex 10',requirement='BB-R1 #3/8278399348 #49',aa=aa,references=refs))
print(len(bottles),len(library),len(assets),sum(p['meshName'].encode() in (heart+vessels) for p in parts))
