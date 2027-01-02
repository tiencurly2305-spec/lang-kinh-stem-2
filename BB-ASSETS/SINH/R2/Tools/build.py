"""3D teaching diagrams. Geometry is illustrative and has no specimen-scale claim."""
import math,json
from pathlib import Path
import bpy
from mathutils import Vector
root=Path(__file__).resolve().parent.parent
records=[]
colors={'rose':(.72,.21,.36),'red':(.78,.065,.075),'blue':(.08,.29,.68),'cream':(.87,.72,.49),'gold':(.96,.55,.11),'violet':(.45,.2,.67),'green':(.23,.59,.27),'teal':(.10,.58,.55)}
def lesson(key,title):
 global parts,mats
 bpy.ops.wm.read_factory_settings(use_empty=True)
 parts=[];mats={}
 records.append(dict(id='bb.bio.'+key,titleVi=title,origin='EDUCATIONAL_DIAGRAM',parts=parts))
def mark(o,k,v,f,c):
 key=records[-1]['id']+'.'+k
 o.name=k
 o['partKey']=key;o['auraCardId']=key;o['nameVi']=v
 if c not in mats:
  m=bpy.data.materials.new(c);m.diffuse_color=(*colors[c],1);m.use_nodes=True
  n=m.node_tree.nodes.get('Principled BSDF')
  n.inputs['Base Color'].default_value=m.diffuse_color;n.inputs['Roughness'].default_value=.56
  mats[c]=m
 o.data.materials.append(mats[c])
 parts.append(dict(partKey=key,meshName=k,nameVi=v,functionVi=f,auraCardId=key))
 return o
def ball(k,v,f,loc,s,c):
 bpy.ops.mesh.primitive_uv_sphere_add(segments=32,ring_count=16,location=loc)
 o=bpy.context.object;o.scale=s
 for p in o.data.polygons:p.use_smooth=True
 return mark(o,k,v,f,c)
def tube(k,v,f,pts,r,c):
 cu=bpy.data.curves.new(k,'CURVE');cu.dimensions='3D';cu.bevel_depth=r;cu.bevel_resolution=3;cu.use_fill_caps=True;cu.resolution_u=6
 sp=cu.splines.new('BEZIER');sp.bezier_points.add(len(pts)-1)
 for p,q in zip(sp.bezier_points,pts):p.co=q;p.handle_left_type=p.handle_right_type='AUTO'
 o=bpy.data.objects.new(k,cu);bpy.context.collection.objects.link(o)
 bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o
 bpy.ops.object.convert(target='MESH')
 return mark(bpy.context.object,k,v,f,c)
def coil(cx,z,r=.53,pitch=.19,turn=3,n=39):return [(cx+r*math.cos(t),r*math.sin(t),z+pitch*t/(2*math.pi)) for t in [2*math.pi*turn*i/(n-1) for i in range(n)]]
def save():
 a=records[-1]; key=a['id'].split('.')[-1]
 for lod in (0,1):
  if lod:
   for o in [x for x in bpy.context.scene.objects if x.type=='MESH']:
    if len(o.data.polygons)>80:
     bpy.context.view_layer.objects.active=o;m=o.modifiers.new('Simplify','DECIMATE');m.ratio=.42;bpy.ops.object.modifier_apply(modifier=m.name)
  bpy.ops.export_scene.gltf(filepath=str(root/'Models'/f'{key}_LOD{lod}.glb'),export_format='GLB',export_extras=True)
lesson('alveolar-unit','Phế nang và trao đổi khí')
tube('bronchiole','Tiểu phế quản','Dẫn khí tới các đoạn hô hấp.',[(0,0,1.7),(0,0,.9),(.12,0,.35)],.13,'cream')
for i in range(5):
 t=i*math.tau/5
 ball('alveolus_'+str(i+1),f'Phế nang {i+1}','Trao đổi O₂ và CO₂ qua hàng rào khí–máu.',(.51*math.cos(t),.51*math.sin(t),0),(.36,.34,.37),'rose')
tube('capillaries','Mạng mao mạch minh họa','Máu nhận ôxy và thải carbon dioxide khi qua mao mạch phế nang.',coil(0,-.32,.82,.27,2),.045,'blue')
save()
lesson('nephron','Đơn vị chức năng của thận')
tube('glomerulus','Búi mao mạch cầu thận','Lọc nước và chất hòa tan nhỏ từ huyết tương.',coil(-.65,.94,.26,.16,3),.068,'red')
tube('proximal','Ống lượn gần','Tái hấp thu phần lớn nước và nhiều chất hòa tan.',[(-.65,0,.93),(-.13,0,.8),(-.52,0,.56),(-.08,0,.32)],.073,'gold')
tube('loop','Quai Henle','Góp phần tạo chênh lệch độ thẩm thấu ở tủy thận.',[(-.08,0,.32),(-.07,0,-.8),(.13,0,-1.2),(.38,0,-.74),(.38,0,.26)],.062,'cream')
tube('distal','Ống lượn xa','Điều chỉnh tiếp thành phần ion của dịch ống thận.',[(.38,0,.26),(.58,0,.62),(.65,0,.42),(.91,0,.55)],.063,'rose')
tube('collecting','Ống góp','Thu dịch từ nhiều nephron và điều hòa tái hấp thu nước.',[(.91,0,1.2),(.91,0,.2),(.91,0,-1.25)],.108,'teal')
save()
lesson('renal-corpuscle','Tiểu thể thận')
tube('afferent','Tiểu động mạch đến','Đưa máu vào búi mao mạch.',[(-1.1,0,.4),(-.55,0,.4),(-.37,0,.20)],.13,'red')
tube('efferent','Tiểu động mạch đi','Đưa máu rời búi mao mạch.',[(.28,0,.32),(.54,0,.47),(1,0,.55)],.09,'red')
tube('tuft','Búi mao mạch','Lọc huyết tương qua hàng rào lọc cầu thận.',coil(0,-.44,.39,.25,4),.047,'rose')
tube('capsule-rim','Bờ bao Bowman','Khoang bao nhận dịch lọc từ búi mao mạch.',[(.61*math.cos(i*.22),0,.61*math.sin(i*.22)) for i in range(29)],.059,'cream')
tube('urinary-pole','Cực niệu','Nơi dịch lọc đi vào ống lượn gần.',[(0,0,-.62),(.16,0,-.77),(.6,0,-.9)],.075,'gold')
save()
lesson('hepatic-lobule','Tiểu thùy gan')
tube('central','Tĩnh mạch trung tâm','Nhận máu từ các xoang gan.',[(0,0,-.75),(0,0,.75)],.15,'blue')
for i in range(6):
 t=i*math.tau/6; x,y=math.cos(t),math.sin(t)
 tube(f'sinusoid_{i+1}',f'Xoang gan minh họa {i+1}','Đưa máu từ ngoại vi tiểu thùy về tĩnh mạch trung tâm.',[(x,y,.3),(.72*x,.72*y,.12),(.43*x,.43*y,.36),(0,0,.2)],.065,'red')
tube('duct','Ống mật ở khoảng cửa','Nhận mật từ các tiểu quản mật.',[(.85,.3,-.65),(.85,.3,.6),(.96,.52,.72)],.105,'green')
save()
lesson('conduction','Dẫn truyền điện của tim')
for k,v,f,loc in [('sa','Nút xoang','Phát nhịp tự nhiên cho tim.',(-.55,0,.98)),('av','Nút nhĩ thất','Làm chậm dẫn truyền trước khi xung xuống thất.',(-.1,0,.28))]:
 ball(k,v,f,loc,(.15,.11,.14),'gold')
tube('his','Bó His','Dẫn xung từ vùng nút nhĩ thất vào vách liên thất.',[(-.1,0,.28),(0,0,.08),(0,0,-.28)],.06,'violet')
for s,k,v in [(-1,'right','phải'),(1,'left','trái')]:
 tube(k,'Nhánh bó và mạng Purkinje '+v,'Phân bố xung điện đến cơ của tâm thất.',[(0,0,-.28),(.21*s,0,-.67),(.47*s,0,-.79),(.63*s,0,-.42),(.77*s,0,-.12)],.052,'teal')
save()
lesson('microcirculation','Tiểu động mạch, mao mạch và tiểu tĩnh mạch')
tube('arteriole','Tiểu động mạch','Điều chỉnh lượng máu vào mạng mao mạch.',[(-1.2,0,.3),(-.72,0,.22),(-.54,0,0)],.123,'red')
for i in range(5):
 z=(i-2)*.24
 tube('bed_'+str(i+1),f'Mao mạch minh họa {i+1}','Trao đổi chất giữa máu và dịch kẽ.',[(-.54,0,0),(-.22,0,z),(.22,0,z*.8),(.54,0,0)],.043,'rose')
tube('venule','Tiểu tĩnh mạch','Thu máu từ mạng mao mạch.',[(.54,0,0),(.81,0,-.12),(1.24,0,-.22)],.13,'blue')
save()
lesson('neuron','Neuron và hướng dẫn truyền')
ball('soma','Thân neuron','Chứa nhân và tích hợp tín hiệu tới.',(-.45,0,0),(.38,.27,.36),'rose')
ball('nucleus','Nhân neuron','Chứa ADN và điều hòa hoạt động tế bào.',(-.47,-.22,.05),(.15,.11,.14),'violet')
for i,t in enumerate([.85,1.38,2.14,2.7,3.35,4.12]):
 tube(f'dendrite_{i+1}',f'Sợi nhánh {i+1}','Tiếp nhận tín hiệu từ tế bào khác.',[(-.45+.28*math.cos(t),0,.28*math.sin(t)),(-.45+.54*math.cos(t),0,.54*math.sin(t)),(-.45+.91*math.cos(t+.13),0,.91*math.sin(t+.13))],.045,'rose')
tube('axon','Sợi trục','Dẫn điện thế hoạt động đến các đầu tận.',[(-.12,0,0),(.43,0,-.1),(1.12,0,-.07),(1.52,0,.17)],.052,'gold')
for i in range(3):ball('myelin_'+str(i+1),f'Đoạn bao myelin {i+1}','Tăng tốc độ dẫn truyền ở sợi trục có myelin.',(.47+i*.29,0,-.08),(.118,.10,.1),'cream')
save()
lesson('synapse','Synapse hóa học')
ball('presynapse','Cúc tận cùng trước synapse','Giải phóng chất dẫn truyền thần kinh.',(-.52,0,.18),(.44,.49,.55),'violet')
ball('post','Vùng màng sau synapse','Tiếp nhận chất dẫn truyền qua các thụ thể.',(.57,0,-.05),(.43,.55,.64),'teal')
for i in range(5):
 ball('vesicle_'+str(i+1),f'Túi synapse {i+1}','Dự trữ chất dẫn truyền.',(-.30,-.31+(i%2)*.20,.22-i*.12),(.063,.063,.063),'cream')
save()
lesson('cochlea','Ốc tai và dây thần kinh thính giác')
tube('cochlear-duct','Ống ốc tai minh họa','Chứa cơ quan Corti, tham gia biến rung động thành tín hiệu thần kinh.',[(r*math.cos(i*.16),r*math.sin(i*.16),i*.007) for i in range(80) for r in [1-.009*i]],.091,'cream')
tube('nerve','Dây thần kinh ốc tai','Dẫn tín hiệu thính giác về thân não.',[(0,0,.4),(.15,.11,.7),(.42,.23,.9)],.085,'gold')
save()
lesson('lymphatic','Dòng bạch huyết và hạch')
tube('afferent','Mạch bạch huyết đến','Đưa bạch huyết vào hạch.',[(-1.2,.3,.6),(-.83,.13,.34),(-.4,0,.1)],.098,'green')
ball('node','Hạch bạch huyết','Lọc bạch huyết và hỗ trợ đáp ứng miễn dịch.',(0,0,0),(.51,.34,.42),'teal')
tube('efferent','Mạch bạch huyết đi','Dẫn bạch huyết ra khỏi hạch tại vùng rốn hạch.',[(.28,0,-.05),(.66,0,-.20),(1,.16,-.4)],.105,'green')
save()
lesson('villus','Nhung mao ruột non')
ball('villus','Nhung mao','Tăng diện tích hấp thu của niêm mạc ruột non.',(0,0,0),(.39,.27,1.05),'rose')
tube('lacteal','Mạch dưỡng chấp','Tiếp nhận phần lớn lipid hấp thu dưới dạng chylomicron.',[(0,-.22,-.75),(0,-.24,.38),(0,-.15,.73)],.075,'green')
tube('vascular-loop','Vòng mao mạch','Nhận đường đơn, amino acid và nhiều chất tan.',[(-.18,-.23,-.8),(-.18,-.2,.58),(0,-.18,.81),(.17,-.20,.56),(.18,-.23,-.8)],.047,'red')
save()
lesson('skin-section','Cắt lớp da')
def band(k,n,f,z,s,c):
 bpy.ops.mesh.primitive_cube_add(size=1,location=(0,0,z));o=bpy.context.object;o.dimensions=(2.4,1.45,s)
 bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
 mod=o.modifiers.new('Rounded edge','BEVEL');mod.width=.045;mod.segments=4;bpy.ops.object.modifier_apply(modifier=mod.name)
 mark(o,k,n,f,c)
band('epidermis','Biểu bì','Tạo hàng rào ngoài cùng của da.',.67,.17,'rose')
band('dermis','Trung bì','Chứa mạch, thần kinh và các cấu trúc phụ của da.',.24,.65,'cream')
band('hypodermis','Mô dưới da','Đệm, cách nhiệt và nối da với mô sâu.',-.35,.48,'gold')
tube('follicle','Nang lông minh họa','Bao quanh chân lông.',[(.47,-.77,.69),(.65,-.77,.34),(.68,-.77,-.02)],.082,'violet')
save()
lesson('blood-cells','Hồng cầu và bạch cầu')
# Parametric biconcave disc
verts=[];faces=[];N=48;M=24
for j in range(M):
 u=j*math.tau/M;r=.8*math.sin(u/2);h=.24*math.sin(u)*(0.48+1.3*math.sin(u/2)**2)
 for i in range(N): 
  t=i*math.tau/N;verts.append((r*math.cos(t)-.72,r*math.sin(t),h))
for j in range(M):
 for i in range(N):faces.append((j*N+i,j*N+(i+1)%N,((j+1)%M)*N+(i+1)%N,((j+1)%M)*N+i))
m=bpy.data.meshes.new('disc');m.from_pydata(verts,[],faces);m.update()
o=bpy.data.objects.new('red-cell',m);bpy.context.collection.objects.link(o)
mark(o,'red-cell','Hồng cầu','Hemoglobin trong hồng cầu vận chuyển phần lớn ôxy trong máu.','red')
ball('white-cell','Bạch cầu trung tính minh họa','Tham gia bảo vệ miễn dịch bẩm sinh.',(.78,0,0),(.56,.51,.55),'cream')
for i in range(3):ball('lobe_'+str(i+1),f'Thùy nhân {i+1}','Một thùy nhân liên thông với các thùy khác.',(.55+i*.23,-.44,.0),(.14,.14,.19),'violet')
save()
lesson('plant-cell','Tế bào thực vật')
band('wall','Vách tế bào','Nâng đỡ và góp phần giữ hình dạng tế bào.',0,.24,'green')
ball('vacuole','Không bào trung tâm','Dự trữ chất và duy trì sức trương.',(.15,0,.39),(.77,.50,.32),'teal')
ball('nucleus','Nhân tế bào','Chứa phần lớn ADN tế bào.',(-.78,-.23,.36),(.25,.22,.20),'violet')
for i in range(5):ball('chloroplast_'+str(i+1),f'Lục lạp {i+1}','Thực hiện quang hợp.',(-.97+i*.44,.54,.26),(.15,.12,.09),'green')
save()
lesson('bacterium','Tế bào vi khuẩn minh họa')
ball('envelope','Vỏ tế bào minh họa','Bao bọc tế bào. Cấu tạo vỏ thay đổi theo nhóm vi khuẩn.',(0,0,0),(1,.54,.53),'teal')
tube('nucleoid','Vùng nhân','Chứa ADN của vi khuẩn, không có màng nhân.',[(-.72,-.37,.03),(-.46,-.59,.06),(-.1,-.58,.22),(.32,-.58,-.10),(.68,-.39,.05)],.059,'violet')
tube('flagellum','Roi minh họa','Tham gia vận động ở các vi khuẩn có roi.',[(1,0,0),(1.34,.1,.3),(1.68,.06,.11),(2.12,-.14,.27),(2.4,0,.11)],.048,'gold')
save()
lesson('chromosome','Nhiễm sắc thể kép')
for i,s in enumerate([-1,1],1):
 tube('chromatid_'+str(i),f'Chromatid chị em {i}','Mang một bản sao ADN đã nhân đôi.',[(s*.55,0,.96),(s*.37,0,.61),(s*.08,0,0),(s*.42,0,-.7),(s*.50,0,-.96)],.15,'violet')
ball('centromere','Vùng tâm động','Nơi hình thành kinetochore để vi ống thoi phân bào bám.',(0,0,0),(.26,.16,.17),'gold')
save()
for key,title in [('prophase','Kỳ đầu'),('metaphase','Kỳ giữa'),('anaphase','Kỳ sau'),('telophase','Kỳ cuối')]:
 lesson(key,title+' của nguyên phân')
 for i in range(3):
  if key in ('prophase','metaphase'):
   pos=(-.44+i*.44,0,.15 if key=='metaphase' else -.55+.4*i)
   for side in [-1,1]:
    tube(f'c{i}_{side}','Chromatid chị em','Hai chromatid thuộc cùng nhiễm sắc thể kép.',[(pos[0]+side*.14,0,pos[2]-.23),pos,(pos[0]+side*.13,0,pos[2]+.24)],.056,'violet')
  else:
   for side in [-1,1]:
    x=(i-1)*.27;z=side*(.65 if key=='anaphase' else .85)
    tube(f'c{i}_{side}','Nhiễm sắc thể con','Được phân bố về hai cực tế bào.',[(x-.07,0,z-.15),(x+.02,0,z),(x+.10,0,z+.13)],.048,'violet')
 for side in [-1,1]:
  if key=='telophase':ball('nucleus_'+str(side),'Nhân con đang tái lập','Màng nhân tái hình thành quanh bộ nhiễm sắc thể.',(0,.20,side*.87),(.53,.20,.44),'rose')
  else:ball('pole_'+str(side),'Cực thoi phân bào','Tổ chức vi ống giúp phân ly nhiễm sắc thể.',(0,0,side*1.14),(.12,.11,.10),'gold')
 save()
(root/'Data/diagrams.json').write_text(json.dumps(records,ensure_ascii=False,indent=2))
