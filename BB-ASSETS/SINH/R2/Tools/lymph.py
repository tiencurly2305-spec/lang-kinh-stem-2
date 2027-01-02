"""Import the licensed HRA male lymph node. Create transport LODs and keep node IDs."""
import bpy,hashlib,json,sys
from pathlib import Path
root=Path(__file__).resolve().parent.parent
p=Path(sys.argv[-1])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(p))
nodes={
'Yao_afferent_lymphatic_vessel':('Mạch bạch huyết đến','Dẫn bạch huyết từ mô đến hạch.'),
'Yao_capsule_of_lymph_node':('Bao xơ hạch','Bao bọc và bảo vệ hạch bạch huyết.'),
'Yao_follicles':('Nang bạch huyết','Chứa vùng tập trung tế bào B.'),
'Yao_efferent_lymph_node':('Đường bạch huyết đi','Dẫn bạch huyết rời vùng rốn hạch.'),
'Yao_medulla_of_lymph_node':('Tủy hạch','Chứa dây tủy và các xoang dẫn bạch huyết.'),
'Yao_paracortex':('Vùng cận vỏ','Giàu tế bào T.'),
'Yao_blood_vasculature':('Mạch máu hạch','Cấp máu và hỗ trợ trao đổi tế bào miễn dịch.')
}
objects=[o for o in bpy.context.scene.objects if o.type=='MESH']
assert set(o.name for o in objects)==set(nodes)
parts=[]
for o in objects:
 name,role=nodes[o.name]
 key='bb.bio.lymph-hra.'+o.name.lower()
 o['partKey']=o['auraCardId']=key;o['nameVi']=name
 parts.append(dict(partKey=key,auraCardId=key,meshName=o.name,nameVi=name,functionVi=role))
for lod,cap in [(0,10000),(1,3200)]:
 for o in objects:
  if len(o.data.polygons)>cap:
   bpy.context.view_layer.objects.active=o
   d=o.modifiers.new('LOD','DECIMATE');d.ratio=cap/len(o.data.polygons);bpy.ops.object.modifier_apply(modifier=d.name)
 bpy.ops.export_scene.gltf(filepath=str(root/'Models'/f'lymph-hra_LOD{lod}.glb'),export_format='GLB',export_extras=True,export_animations=False)
(root/'Data/lymph-hra.json').write_text(json.dumps(dict(id='bb.bio.lymph-hra',titleVi='Hạch bạch huyết nam HRA v1.4',origin='HRA_REFERENCE_ANATOMY',source='https://cdn.humanatlas.io/digital-objects/ref-organ/lymph-node-male/v1.4/assets/3d-nih-m-lymph-node.glb',sourceSha256=hashlib.sha256(p.read_bytes()).hexdigest(),license='CC BY 4.0',attribution='3D Reference Organ for Lymph Node, Male, v1.4, HuBMAP/Human Reference Atlas. Credit and creators in Source/HRA-lymph-male-v1.4.json. LOD decimation by Codex 01.',parts=parts),ensure_ascii=False,indent=2))
