"""Local silhouette study on the approved smooth skin. Never overwrites Unity assets.
blender -b ArtSource/SeaOtter/sea_otter.blend -P Tools/Blender/trunk_contour.py
"""
import bpy, bmesh
import numpy as np
from pathlib import Path
from mathutils import Vector

root = Path(__file__).resolve().parents[2]
out = root/'ArtSource/SeaOtter/contour'
out.mkdir(exist_ok=True)
obj = bpy.data.objects['SeaOtter']
mesh = obj.data
original = len(mesh.vertices)
def offsets():
    basis=mesh.shape_keys.key_blocks[0]
    return {k.name:np.array([tuple(p.co-b.co) for p,b in zip(k.data,basis.data,strict=True)])
            for k in list(mesh.shape_keys.key_blocks)[1:]}
before=offsets()
assert len(mesh.polygons) == 7494
transform = obj.matrix_world
normal = np.zeros((original,3))
for loop in mesh.loops:
    normal[loop.vertex_index] = mesh.corner_normals[loop.index].vector
bm = bmesh.new()
bm.from_mesh(mesh)
bm.verts.ensure_lookup_table()
arm,leg = (bm.verts.layers.int[k] for k in ('armRing','hindRing'))
skin = bm.verts.layers.deform.active
# Keep the identifiers of the original corrective loops unique.
def body(v):
    return abs(v[arm])<=16 and abs(v[leg])<=16
def mm(v):
    return (transform @ v.co)*1000
def rank(e):
    a,b=e.verts
    if not body(a) or not body(b):return 0
    p,q=mm(a),mm(b)
    x,y,z=(p+q)*.5
    if y< -192 or y>186:return 0
    dist=(p-q).length
    if dist<15:return 0
    # Prefer broad spans on the crown of the pelvis and the underside.
    w=1.0
    if y>62 and z>157:w=1.64
    if z<122:w=1.47 if y> -85 else 1.33
    return w*dist
# Keep reflected edge pairs together at the budget cutoff.
cost = sorted([(round(rank(e),2),e) for e in bm.edges],key=lambda a:-a[0])
cut = cost[(8000-len(mesh.polygons))//2][0]
cuts = [e for score,e in cost if score>cut]
def ident(v):return tuple(round(float(c),5) for c in v.co)
old = {ident(v):v.index for v in bm.verts}
assert len(old)==original
bmesh.ops.subdivide_edges(bm,edges=cuts,cuts=1,use_grid_fill=False,smooth=0)
bmesh.ops.triangulate(bm,faces=[f for f in bm.faces if len(f.verts)>3])
assert len(bm.faces)<=8000 and all(e.is_manifold for e in bm.edges)
for v in bm.verts:
    if ident(v) not in old:v[arm]=v[leg]=0
bm.verts.sort(key=lambda v:old.get(ident(v),original))
bm.verts.index_update()
bm.verts.ensure_lookup_table()
assert all((bm.verts[i].co-mesh.vertices[i].co).length < .00001 for i in range(original))
n=len(bm.verts)
p=np.array([tuple(mm(v)) for v in bm.verts])
w=np.zeros((n,len(obj.vertex_groups)))
strength=np.zeros(n)
for v in bm.verts:
    i=v.index
    x,y,z=p[i]
    for k,a in v[skin].items():w[i,k]=a
    if not body(v):continue
    amount=np.interp(y,[-210,-177,-112,-70,40,105,164,205],[0,.63,.45,.9,.86,1,1,0])
    if v[arm] or v[leg]:amount*=.2
    strength[i]=amount
edges=np.array([tuple(v.index for v in e.verts) for e in bm.edges])
a,b=edges.T
a,b=np.r_[a,b],np.r_[b,a]
# Relax the rest surface locally. Inverse edge length weighting limits drift
# across the change in resolution between the new rows and the limb loops.
base=1/np.maximum(1,np.linalg.norm(p[a]-p[b],axis=1))
coeff=base/np.bincount(a,weights=base)[a]
def diffuse(values,factor):
    avg=np.zeros_like(values)
    np.add.at(avg,a,values[b]*coeff[:,None])
    return values+(factor*strength)[:,None]*(avg-values)
q=p.copy()
for scale in (.57,.57,.52,.42):
    q=diffuse(q,scale)
# Preserve existing attachment points. All shape keys receive the same
# positional delta so the two forearm corrections remain relative to Basis.
for scale in (.72,.68,.58):
    w=diffuse(w,scale)
# Fade the pull of each leg before reaching the midline. Reassign the
# removed influence locally so raising one foot cannot pinch the abdomen.
names=[g.name for g in obj.vertex_groups]
def smooth(t):
    t=np.clip(t,0.,1.)
    return t*t*(3.-2.*t)
x,y,z=q.T
central=(1-smooth((np.abs(x)-12)/44))*(1-smooth((z-85)/45))
for j,name in enumerate(names):
    if not name.startswith(('c_thigh_b','thigh_stretch','leg_stretch')):continue
    fore='dupli' in name
    fade=smooth((y+98)/72) if fore else central
    transfer=w[:,j]*fade*(strength>0)
    w[:,j]-=transfer
    w[:,names.index('spine_02.x' if fore else 'root.x')]+=transfer
local=(q-p)@np.array(transform.inverted().to_3x3()).T/1000
for v in bm.verts:
    i=v.index
    if strength[i]==0 and i<original:continue
    delta=Vector(local[i])
    v.co+=delta
    for k in bm.verts.layers.shape.values():v[k]+=delta
    best=np.argsort(-w[i])[:4]
    v[skin].clear()
    for k in best:
        if w[i,k]>1e-8:v[skin][int(k)]=float(w[i,k]/w[i,best].sum())
bm.normal_update()
bm.to_mesh(mesh)
bm.free()
mesh.update()
assert len(mesh.vertices)==n
error=np.max(np.abs(np.array([tuple((transform@v.co)*1000) for v in mesh.vertices])-q))
print('Geometry residual mm',error,flush=True)
assert error<.01
for v in mesh.vertices:
    assert len(v.groups)<=4 and abs(sum(g.weight for g in v.groups)-1)<.0001
for key in mesh.shape_keys.key_blocks:
    assert len(key.data)==n
for k,shift in offsets().items():
    assert np.allclose(shift[:original],before[k],atol=1e-5)
    print(k, 'max original delta error',np.max(np.abs(shift[:original]-before[k])))
for name,num in (('armRing',416),('hindRing',0)):
    values=[d.value for d in mesh.attributes[name].data if d.value]
    assert len(set(values))==len(values)
    if num:assert len(values)==num
normals=np.array([tuple(v.normal) for v in mesh.vertices])
for _ in range(2):
    normals=diffuse(normals,.47)
    normals/=np.maximum(1e-7,np.linalg.norm(normals,axis=1,keepdims=True))
blend=np.clip(strength[:original]*3,0,1)[:,None]
normals[:original]=normal*(1-blend)+normals[:original]*blend
mesh.normals_split_custom_set_from_vertices([Vector(x).normalized() for x in normals])
print('Contour',original,'->',n,'vertices,',len(mesh.polygons),'triangles, displacement mm',
      np.max(np.linalg.norm(q-p,axis=1)),flush=True)
bpy.context.preferences.filepaths.save_version=0
for img in bpy.data.images:
    if img.type=='IMAGE' and img.source=='FILE' and img.size[0] and not img.packed_file:img.pack()
bpy.ops.wm.save_as_mainfile(filepath=str(out/'sea_otter.blend'))
bpy.ops.export_scene.fbx(filepath=str(out/'sea_otter.fbx'),
    use_selection=False,apply_unit_scale=True,global_scale=1.0,apply_scale_options='FBX_SCALE_NONE',
    axis_forward='-Z',axis_up='Y',bake_space_transform=False,object_types={'ARMATURE','MESH'},
    use_mesh_modifiers=False,mesh_smooth_type='FACE',add_leaf_bones=False,primary_bone_axis='Y',
    secondary_bone_axis='X',use_armature_deform_only=False,armature_nodetype='NULL',bake_anim=False,
    path_mode='STRIP')
