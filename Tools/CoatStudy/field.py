"""blender -b ArtSource/SeaOtter/contour/sea_otter.blend -P Tools/CoatStudy/field.py"""
from pathlib import Path
import math
import numpy as np
import bpy

dst=Path(__file__).resolve().parents[2]/'Assets/ArtResource/Otter/CoatStudy/CoatStudy.fbx'
obj=bpy.data.objects['SeaOtter']
mesh=obj.data
assert len(mesh.polygons)==7996 and len(mesh.uv_layers)==1
mesh.uv_layers.new(name='Coat')
mask=mesh.uv_layers.new(name='Coverage').data
# Reacquire after the layer allocation.
field=mesh.uv_layers['Coat'].data
def smooth(lo,hi,x):
    a=max(0,min(1,(x-lo)/(hi-lo)))
    return a*a*(3-2*a)
rows=[]
for v in mesh.vertices:
    x,y,z=(obj.matrix_world@v.co)*1000
    center=np.interp(y,[-240,-165,-85,45,105,175,250],[179,154,139,151,150,144,140])
    u=max(0,min(1,(y+228)/498))
    # Each flank uses the same chart. Fade the lateral response at the poles.
    t=math.atan2(abs(x),z-center)/math.pi
    sleeve=abs(mesh.attributes['armRing'].data[v.index].value)
    thigh=abs(mesh.attributes['hindRing'].data[v.index].value)
    coverage=smooth(-221,-154,y)*(1-smooth(150,230,y))*(1-smooth(4,55,max(sleeve,thigh)))
    sign=.5+.5*max(-1,min(1,x/33))
    rows.append(((u,t),(coverage,sign)))
for loop in mesh.loops:
    field[loop.index].uv,mask[loop.index].uv=rows[loop.vertex_index]
mesh.uv_layers.active_index=0
mesh.uv_layers[0].active_render=True
bpy.ops.export_scene.fbx(filepath=str(dst),use_selection=False,apply_unit_scale=True,
    global_scale=1.0,apply_scale_options='FBX_SCALE_NONE',axis_forward='-Z',axis_up='Y',
    bake_space_transform=False,object_types={'ARMATURE','MESH'},use_mesh_modifiers=False,
    mesh_smooth_type='FACE',add_leaf_bones=False,primary_bone_axis='Y',secondary_bone_axis='X',
    use_armature_deform_only=False,armature_nodetype='NULL',bake_anim=False,path_mode='STRIP')
