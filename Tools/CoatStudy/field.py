"""blender -b ArtSource/SeaOtter/contour/sea_otter.blend -P Tools/CoatStudy/field.py"""
from pathlib import Path
import math
import numpy as np
import bpy
import sys
from mathutils import Vector
sys.dont_write_bytecode=True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from locks import LOCKS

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
anchor=[]
for v in mesh.vertices:
    x,y,z=(obj.matrix_world@v.co)*1000
    center=np.interp(y,[-240,-165,-85,45,105,175,250],[179,154,139,151,150,144,140])
    u=min(1,(y+228)/498)
    # Each flank uses the same chart. Fade the lateral response at the poles.
    t=math.atan2(abs(x),z-center)/math.pi
    sleeve=abs(mesh.attributes['armRing'].data[v.index].value)
    thigh=abs(mesh.attributes['hindRing'].data[v.index].value)
    coverage=smooth(-221,-154,y)*(1-smooth(150,230,y))*(1-smooth(4,55,max(sleeve,thigh)))
    # Negative coverage marks the shorter facial coat. Keep the muzzle and
    # eye sockets clear, including their border on the main face UV island.
    eye=math.sqrt(((abs(x)-39)/18)**2+((y+304)/17)**2+((z-194)/18)**2)
    muzzle=smooth(-335,-304,y+max(0,z-184)*.52)
    face=muzzle*smooth(.84,1.38,eye)*(1-smooth(-224,-190,y))
    coverage-=face
    sign=.5+.5*max(-1,min(1,x/33))
    # Clear the neck, fold loops and distal limbs. The end of the tail
    # keeps the approved silhouette even at full loft.
    island=smooth(-192,-115,y)*(1-smooth(119,184,y))
    anchor.append(island if not sleeve and not thigh else 0.)
    rows.append(((u,t),(coverage,sign)))
for loop in mesh.loops:
    chart,(amount,side)=rows[loop.vertex_index]
    # Eye, ear, nose and mouth details use islands on the left of the atlas.
    if amount<0 and mesh.uv_layers[0].data[loop.index].uv.x<.48:
        amount=0.
    field[loop.index].uv=chart
    mask[loop.index].uv=(amount,side)

# A vertex represents a whole tuft's foundation, never an individual hair.
# Evaluate broad, overlapping envelopes; smooth before masking the fixed seams.
u,v=np.array([r[0] for r in rows]).T*np.array([[512],[256]])
lift=np.zeros(len(u))
for x,y,r,b,tilt,bow,ink,edge in LOCKS:
    t=np.clip((u-x)/r,0,1)
    arc=y+r*t*tilt+4*bow*b*t*(1-t)
    d=((u-x-.60*r)/(.46*r+9))**2+((v-arc)/(1.43*b+10))**2
    lift=np.maximum(lift,(.58+1.7*ink)*np.exp(-d))
a,b=np.array([e.vertices[:] for e in mesh.edges]).T
a,b=np.r_[a,b],np.r_[b,a]
def relax(w):
    return .62*w + .38*np.bincount(a,weights=w[b])/np.bincount(a)
fixed=np.array(anchor)
# Give the body a little loft between groups, then fade out around the paws.
lift=(.27+1.62*relax(lift))*fixed*relax(fixed)
bib=np.clip((v-122)/71,0,1)
bib=bib*bib*(3-2*bib)
basis=mesh.shape_keys.key_blocks[0]
normals=np.zeros((len(u),3))
for loop in mesh.loops:
    normals[loop.vertex_index]=mesh.corner_normals[loop.index].vector
scale=obj.matrix_world.to_scale()
assert max(scale)-min(scale)<1e-6
for name,share in [('CoatBib',bib),('CoatMantle',1-bib)]:
    key=obj.shape_key_add(name=name,from_mix=False)
    for i,h in enumerate(lift*share):
        if h>0:
            key.data[i].co=basis.data[i].co+Vector(normals[i])*(h*.001/scale.x)
    print(name,'active',np.count_nonzero(lift*share),'max mm',np.max(lift*share))
assert np.max(lift)<1.9 and not np.any(lift[fixed==0])
print('Max combined lift mm',np.max(lift), 'moving vertices',np.count_nonzero(lift))
from edges import attach
attach(obj)
mesh.uv_layers.active_index=0
mesh.uv_layers[0].active_render=True
bpy.ops.export_scene.fbx(filepath=str(dst),use_selection=False,apply_unit_scale=True,
    global_scale=1.0,apply_scale_options='FBX_SCALE_NONE',axis_forward='-Z',axis_up='Y',
    bake_space_transform=False,object_types={'ARMATURE','MESH'},use_mesh_modifiers=False,
    mesh_smooth_type='FACE',add_leaf_bones=False,primary_bone_axis='Y',secondary_bone_axis='X',
    use_armature_deform_only=False,armature_nodetype='NULL',bake_anim=False,path_mode='STRIP')
