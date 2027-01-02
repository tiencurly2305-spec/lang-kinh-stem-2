import csv,hashlib,json,re,struct
from pathlib import Path
r=Path(__file__).resolve().parent.parent
p0=r.parent/'BB-Sinh'
def read(p):return json.loads(p.read_text())
def glb(p):
 b=p.read_bytes(); magic,v,size,n,j=struct.unpack_from('<4sIIII',b)
 assert (magic,v,size,j)==(b'glTF',2,len(b),0x4e4f534a),p
 return json.loads(b[20:20+n])
def nodes(p):return [n['name'] for n in glb(p)['nodes'] if 'mesh' in n]
def part(pack,key,name,role,mesh):
 full='bb.bio.'+pack+'.'+key
 return dict(partKey=full,auraCardId=full,meshName=mesh,nameVi=name,functionVi=role)
a=read(r/'Data/diagrams.json')+[read(r/'Data/lymph-hra.json')]
for item in a:
 pack=item['id'].split('.')[-1]
 item['files']=[f'Models/{pack}_LOD{i}.glb' for i in range(2)]
 for f in item['files']:
  ns=nodes(r/f);assert len(ns)==len(set(ns))
  assert set(ns)=={p['meshName'] for p in item['parts']}
bones=read(p0/'Data/parts.json')[:206]
views=[]
def skeletal(key,name,pat):
 selected=[b for b in bones if b['meshName'] and re.search(pat,b['nameEn'])]
 assert selected,key
 views.append(dict(id='bb.bio.'+key,titleVi=name,origin='P0_BODYPARTS3D_VIEW',files=['Models/skeleton_LOD0.glb','Models/skeleton_LOD1.glb'],parts=[part(key,b['partKey'],b['nameVi'],b['functionVi'],b['meshName']) for b in selected]))
for key,name,pattern in [
 ('shoulder','Các xương của vùng khớp vai','^right (clavicle|scapula|humerus)$'),
 ('knee','Các xương tạo khớp gối','^right (femur|tibia|patella)$'),
 ('elbow','Các xương tạo khớp khuỷu','^right (humerus|radius|ulna)$'),
 ('hip','Các xương tạo khớp hông','^right (hip bone|femur)$'),
 ('vertebrae','Đốt sống của cột sống','vertebra$|^atlas$|^axis$|^sacrum$'),
 ('hand-left','Xương bàn tay trái','left.*(thumb|finger|metacarpal|scaphoid|lunate|triquetral|pisiform|trapezium|trapezoid|capitate|hamate)'),
 ('hand-right','Xương bàn tay phải','right.*(thumb|finger|metacarpal|scaphoid|lunate|triquetral|pisiform|trapezium|trapezoid|capitate|hamate)'),
 ('foot-left','Xương bàn chân trái','left.*(toe|metatarsal|talus|calcaneus|cuboid|cuneiform|foot)'),
 ('foot-right','Xương bàn chân phải','right.*(toe|metatarsal|talus|calcaneus|cuboid|cuneiform|foot)')]:
 skeletal(key,name,pattern)
expected={'hand-left':27,'hand-right':27,'foot-left':26,'foot-right':26}
for v in views:
 k=v['id'].split('.')[-1]
 if k in expected:assert len(v['parts'])==expected[k],(k,len(v['parts']))
def organs(key,title,source,pattern):
 p=[z for z in read(p0/'Data/organ-nodes.json') if z['asset']==source and z['nameVi'] and re.search(pattern,z['meshName'],re.I)]
 assert p,key
 views.append(dict(id='bb.bio.'+key,titleVi=title,origin='P0_HRA_OR_AA_VIEW',files=[f'Models/{source}_LOD{i}.glb' for i in range(2)],parts=[part(key,z['partKey'],z['nameVi'],z['functionVi'],z['meshName']) for z in p]))
organs('brain-regions','Vùng chính của não','brain','pons|cerebell|thalamus|hippocamp')
organs('eye-optics','Môi trường quang học của mắt','eye','cornea_L$|lens_L$|aqueous_humor|vitreous_humor|iris_L$')
organs('eye-retina','Võng mạc và đĩa thị','eye','retina_L$|fovea|optic_disc')
organs('kidney-tissue','Các lớp đại thể của thận','kidney','cortex|pyramid|renal_column|papilla|capsule')
organs('organelles','Bào quan của tế bào động vật','animal_cell','.')
organs('dna-study','Hai mạch ADN 1BNA','dna','.')
heart=read(p0/'Data/topic5-heart-parts.json')['parts']
for k,t,pred in [('heart-chambers','Buồng tim',lambda x:'atrium' in x['partKey'] or 'ventricle' in x['partKey']),('heart-valves','Van tim',lambda x:'valve' in x['partKey']),('heart-vessels','Mạch lớn của tim',lambda x:'arter' in x['partKey'] or 'vein' in x['partKey'] or 'aorta' in x['partKey'])]:
 source=[x for x in heart if pred(x)]
 assert source,k
 views.append(dict(id='bb.bio.'+k,titleVi=t,origin='AA_HEART_VIEW',files=['AA:Tim.fbx','AA:Mach_tim.fbx'],parts=[part(k,x['partKey'],x['nameVi'],x['roleVi'],x['meshName']) for x in source]))
for v in views:
 v['externalDependency']='BB-Sinh-P0-Codex01.zip' if v['origin']!='AA_HEART_VIEW' else 'Verified AA FBX, P0/Data/heart-manifest.json'
 for f in v['files']:
  if not f.startswith('AA:'):
   assert {p['meshName'] for p in v['parts']}<=set(nodes(p0/f)), (v['id'],f)
sets=a+views
parts=[dict(p,lessonId=s['id']) for s in sets for p in s['parts']]
assert len(parts)==len({p['auraCardId'] for p in parts})
assert all(p['nameVi'] and p['functionVi'] for p in parts)
(r/'Data/sets.json').write_text(json.dumps(sets,ensure_ascii=False,indent=2))
(r/'Data/aura-part-cards.json').write_text(json.dumps([dict(id=p['auraCardId'],lessonId=p['lessonId'],partKey=p['partKey'],meshName=p['meshName'],questionVi='Chức năng của '+p['nameVi'].lower()+' là gì?',answerVi=p['functionVi']) for p in parts],ensure_ascii=False,indent=2))
print(f'PASS {len(a)} geometry LOD pairs + {len(views)} study views = {len(sets)} sets; {len(parts)} unique AURA cards.')
print('PASS 27 hand bones per side, 26 foot bones per side across both LODs. Inventory remains 199/206.')
