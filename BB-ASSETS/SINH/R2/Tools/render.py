from pathlib import Path
import bpy
from mathutils import Vector
root=Path(__file__).resolve().parent.parent
for key in ('alveolar-unit','nephron','renal-corpuscle','conduction','hepatic-lobule','neuron','blood-cells','lymph-hra','plant-cell','metaphase'):
 bpy.ops.wm.read_factory_settings(use_empty=True)
 bpy.ops.import_scene.gltf(filepath=str(root/'Models'/f'{key}_LOD0.glb'))
 bpy.context.view_layer.update()
 scene=bpy.context.scene
 points=[o.matrix_world@Vector(p) for o in scene.objects if o.type=='MESH' for p in o.bound_box]
 lower=Vector(tuple(min(p[i] for p in points) for i in range(3)))
 upper=Vector(tuple(max(p[i] for p in points) for i in range(3)))
 center=(lower+upper)/2
 camera=bpy.data.objects.new('Camera',bpy.data.cameras.new('Camera'))
 scene.collection.objects.link(camera)
 span=max(upper-lower)
 offset=Vector((.18,-2,.55))*span
 camera.location=center+offset
 camera.rotation_euler=(-offset).to_track_quat('-Z','Y').to_euler()
 scene.camera=camera;camera.data.type='ORTHO';camera.data.ortho_scale=span*1.21
 scene.world=bpy.data.worlds.new('Background');scene.world.color=(.033,.04,.055)
 scene.render.engine='BLENDER_WORKBENCH'
 scene.display.shading.light='STUDIO';scene.display.shading.color_type='MATERIAL'
 scene.display.shading.background_type='WORLD';scene.display.shading.show_cavity=True
 scene.render.resolution_x=420;scene.render.resolution_y=380;scene.render.resolution_percentage=100
 scene.render.image_settings.file_format='JPEG';scene.render.image_settings.quality=85
 scene.render.filepath=str(root/'Render'/f'{key}.jpg')
 bpy.ops.render.render(write_still=True)
