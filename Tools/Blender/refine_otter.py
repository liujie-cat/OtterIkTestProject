"""Refine the rigged sea otter with Blender 5.2 from the repository root.

blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/refine_otter.py -- --before --publish

Without --publish only previews are written. The input must be the original
mesh. The base builder generates the old topology and overwrites live assets.
After export run ForeRest, PawSweeps and InterruptedSurface in Unity because
OtterRig measures both the palm plane and body length from the skin.
"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix, Quaternion
from pathlib import Path
root=Path(__file__).resolve().parents[2]
source=root/'ArtSource/SeaOtter'
PREVIEW_DIR=str(source/'review')
os.makedirs(PREVIEW_DIR,exist_ok=True)
scene=bpy.context.scene
obj=next(o for o in scene.objects if o.type=='MESH')
arm=next(o for o in scene.objects if o.type=='ARMATURE')
M=obj.matrix_world.copy()
FBX_EXPORT = dict(
    use_selection=False, apply_unit_scale=True, global_scale=1.0, apply_scale_options='FBX_SCALE_NONE',
    axis_forward='-Z', axis_up='Y', bake_space_transform=False, object_types={'ARMATURE', 'MESH'},
    use_mesh_modifiers=False, mesh_smooth_type='FACE', add_leaf_bones=False, primary_bone_axis='Y',
    secondary_bone_axis='X', use_armature_deform_only=False, armature_nodetype='NULL', bake_anim=False,
    path_mode='STRIP')
def snap(objs, tag, views, xray=False, scale=1.0, look=None, color='OBJECT'):
    scene = bpy.context.scene
    bpy.context.view_layer.update()
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = color
    scene.display.shading.show_xray = xray
    scene.display.shading.xray_alpha = 0.4
    scene.render.resolution_x, scene.render.resolution_y = 900, 700
    vs = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    mn = Vector(map(min, *vs)); mx = Vector(map(max, *vs))
    c = (mn + mx) / 2 if look is None else look; size = (mx - mn).length
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = size * 0.9 * scale; cam.data.clip_end = size * 10
    scene.collection.objects.link(cam); scene.camera = cam
    hidden = [o for o in scene.objects if o not in objs and not o.hide_render and o.type in ('MESH', 'ARMATURE')]
    for o in hidden:
        o.hide_render = True
    for vname, d in views:
        d = Vector(d).normalized()
        cam.location = c + d * size * 3
        q = (-d).to_track_quat('-Z', 'Y') if abs(d.z) < 0.99 else Quaternion((0, 0, 1), math.radians(90)) if d.z > 0 else Quaternion((0, 1, 0, 0))
        cam.rotation_euler = q.to_euler()
        scene.render.filepath = os.path.join(PREVIEW_DIR, f"{tag}_{vname}.png")
        bpy.ops.render.render(write_still=True)
    for o in hidden:
        o.hide_render = False
    bpy.data.objects.remove(cam,do_unlink=True)

def pictures(tag):
    snap([obj],tag,[('face',(.52,-1,.32))],scale=.52,look=Vector((0,-.24,.155)),color='TEXTURE')
    snap([obj],tag,[('side',(1,-.32,.22))],scale=1.12,color='TEXTURE')
    for side,s in [('l',1),('r',-1)]:
        for bone,axis,angle in [('thigh', (0,1,0),-45*s),('leg',(1,0,0),-45)]:
            b=arm.pose.bones[bone+'_stretch_dupli_001.'+side]
            b.rotation_mode='QUATERNION'
            b.rotation_quaternion=Quaternion((arm.matrix_world@b.bone.matrix_local).to_quaternion().inverted()@Vector(axis),math.radians(angle))
    snap([obj],tag,[('fold',(.7,-.45,-1))],scale=.53,look=Vector((0,-.135,.11)),color='TEXTURE')
    for b in arm.pose.bones:b.matrix_basis=Matrix.Identity(4)
    for side,s in [('l',1),('r',-1)]:
        for name,axis,angle in [('c_thigh_b',(0,1,0),-29*s),('thigh_stretch',(0,1,0),-36*s),('leg_stretch',(1,0,0),35)]:
            b=arm.pose.bones[name+'_dupli_001.'+side]
            b.rotation_mode='QUATERNION'
            b.rotation_quaternion=Quaternion((arm.matrix_world@b.bone.matrix_local).to_quaternion().inverted()@Vector(axis),math.radians(angle))
    snap([obj],tag,[('extend',(.32,-.4,-1)),('shoulder',(1,-.38,.03))],scale=.67,look=Vector((0,-.136,.12)),color='TEXTURE')
    for b in arm.pose.bones:b.matrix_basis=Matrix.Identity(4)

bm=bmesh.new()
bm.from_mesh(obj.data)
# Work in millimetres in Blender world space. Preserve the original atlas and rig.
assert Path(bpy.data.filepath).parent == source/'original'
import sys
if '--before' in sys.argv: pictures('old')
bm.transform(Matrix.Scale(1000,4)@M)
dl=bm.verts.layers.deform.active
uv=bm.loops.layers.uv.active
def clamp(t):return max(0,min(1,t))
def fade(t):
    t=clamp(t)
    return t*t*(3-2*t)
def bell(x,y,z):return math.exp(-x*x-y*y-z*z)
def group(name):return obj.vertex_groups[name].index
def assign(v,weights):
    top=sorted(((w,k) for k,w in weights.items() if w>.00001),reverse=True)[:4]
    total=sum(w for w,k in top)
    v[dl].clear()
    for w,k in top:v[dl][k]=w/total

# Separate eyes and their highlights before relaxing the connected skin.
skin=set()
queue=[max(bm.verts,key=lambda v:v.co.y)]
while queue:
    v=queue.pop()
    if v in skin:continue
    skin.add(v)
    queue.extend(e.other_vert(v) for e in v.link_edges)
for v in set(bm.verts)-skin:
    s=1 if v.co.x>0 else -1
    c=Vector((36.1*s,-273.5,181.75))
    v.co=c+1.135*(v.co-c)+Vector((2*s,-2,-1.5))
edges=[e for e in bm.edges if e.verts[0] in skin]
bmesh.ops.subdivide_edges(bm,edges=edges,cuts=1,use_grid_fill=True)

# Recollect the body after tessellation.
skin=set()
queue=[max(bm.verts,key=lambda v:v.co.y)]
while queue:
    v=queue.pop()
    if v in skin:continue
    skin.add(v)
    queue.extend(e.other_vert(v) for e in v.link_edges)
adj={v:[e.other_vert(v) for e in v.link_edges] for v in skin}
for step in range(5):
    moves={}
    for v,nn in adj.items():
        x,y,z=v.co
        shoulder=bell((abs(x)-52)/55,(y+123)/63,(z-124)/58)
        strength=.49 if step<2 else .12+.43*shoulder
        if y< -280 or (abs(x)>62 and y< -198):strength*=.68
        moves[v]=strength*(sum((n.co for n in nn),Vector())/len(nn)-v.co)
    for v,d in moves.items():v.co+=d

for v in skin:
    x,y,z=v.co
    a=abs(x)
    s=1 if x>0 else -1
    cheek=bell((a-51)/34,(y+275)/43,(z-155)/29)
    crown=bell(x/75,(y+240)/58,(z-231)/39)
    shoulder=bell((a-73)/30,(y+126)/46,(z-129)/35)
    v.co.x+=x*(.105*cheek+.048*crown-.067*shoulder)
    v.co.z+=4*crown-3*cheek
    v.co.y-=3*cheek
# The old tucked paws share a web of triangles across the chest.
# Rebuild the underside and give each arm independent rings.
remove=[v for v in skin if -202<v.co.y< -55 and v.co.z<111]
skin.difference_update(remove)
bmesh.ops.delete(bm,geom=remove,context='VERTS')
rim=[e for e in bm.edges if e.is_boundary]
patch=bmesh.ops.holes_fill(bm,edges=rim,sides=0)['faces']
for f in patch:
    for l in f.loops:l[uv].uv=(.5+1.5/16,.5/8)
bmesh.ops.triangulate(bm,faces=patch)
# Refine long chords across the cut and fair the new chest before skinning.
original={tuple(v.co) for v in bm.verts}
for _ in range(5):
    long=[e for e in bm.edges if e.calc_length()>14 and all(-219<v.co.y<-33 and v.co.z<126 for v in e.verts)]
    if not long: break
    bmesh.ops.subdivide_edges(bm,edges=long,cuts=1,use_grid_fill=True)
    fs=[f for f in bm.faces if all(-220<v.co.y<-30 and v.co.z<126 for v in f.verts)]
    bmesh.ops.triangulate(bm,faces=fs)
    bmesh.ops.beautify_fill(bm,faces=fs,edges=list({e for f in fs for e in f.edges}))
new={v for v in bm.verts if tuple(v.co) not in original and -220<v.co.y<-30 and v.co.z<126}
skin={v for v in bm.verts if -225<v.co.y<-25}
for _ in range(7):
    bmesh.ops.smooth_vert(bm,verts=list(new),factor=.65,use_axis_x=True,use_axis_y=True,use_axis_z=True)
for v in new:
    x,y,z=v.co
    w=fade((-y-55)/60)
    neck=fade((-y-139)/61)
    assign(v,{group('spine_02.x'):1-w,group('spine_03.x'):w-neck,group('c_subneck_1.x'):neck})
arm_groups={g.index for g in obj.vertex_groups if 'dupli' in g.name}
for v in skin:
    w=dict(v[dl])
    lost=sum(w.pop(k,0) for k in arm_groups)
    chest=group('spine_03.x')
    w[chest]=w.get(chest,0)+lost
    assign(v,w)
    x,y,z=v.co
    if -210<y< -46 and z<147:
        mix=fade((147-z)/29)*fade((y+210)/34)*fade((-46-y)/35)
        v.co.z+=mix*(87+39*(x/72)**2-z)
        v.co.x*=1-.08*mix

# A rounded shoulder cap is buried in the rib cage. Blend adjacent
# influences along the bent chain, never through the opposite paw.
for side,s in [('l',1),('r',-1)]:
    ids=[group(n+'_dupli_001.'+side) for n in ('c_thigh_b','thigh_stretch','leg_stretch','foot','toes_01')]
    rings=[
        (31,-120,161,10,10,0),(40,-125,150,22,23,0),
        (47,-132,134,25,26,.04),(48,-136,119,24,23,.13),
        (47,-137,106,21,20,.34),(46,-133,96,18,18,.62),
        (44,-129,87,16,16,.93),(40,-128,80,14,14,1.32),
        (34,-131,74,13,13,1.74),(28,-136,70,12,12,2.05),
        (22,-142,66,11,12,2.43),(17,-150,63,12,15,2.8),
        (15,-158,60,12,16,3.08),(14,-165,56,12,16,3.38),
        (14,-171,51,11,14,3.8),(14,-175,47,7,8,4),(14,-177,45,3,4,4)]
    centers=[Vector((x*s,y,z)) for x,y,z,*_ in rings]
    prev=[]
    axis=Vector((1,0,0))
    for i,(_,y,z,r,h,t) in enumerate(rings):
        d=(centers[min(i+1,len(rings)-1)]-centers[max(0,i-1)]).normalized()
        axis=(axis-axis.dot(d)*d).normalized()
        cross=d.cross(axis)
        k=int(t)
        ring=[]
        for j in range(14):
            a=math.tau*j/14
            v=bm.verts.new(centers[i]+r*math.cos(a)*axis+h*math.sin(a)*cross)
            # Unity measures palm normal by PCA of the weighted skin.
            # Give the pad a narrow axis perpendicular to the toe bone.
            normal=Vector((27*s,-14,0)).normalized()
            v.co-=normal*(v.co-Vector((21*s,-142,66))).dot(normal)*.54*fade((t-1.55)/.87)
            assign(v,{ids[k]:1-(t-k),ids[min(4,k+1)]:(t-k)} if k<4 else {ids[4]:1})
            ring.append(v)
        faces=[]
        if not prev:faces.append(bm.faces.new(ring[::-1]))
        else:
            for j in range(14):faces.append(bm.faces.new((prev[j-1],prev[j],ring[j],ring[j-1])))
        if i==len(rings)-1:faces.append(bm.faces.new(ring))
        for j,f in enumerate(faces):
            cell=(16 if i>=9 else 0)+[0,1,0,2,0,0,1][j%7]
            for l in f.loops:l[uv].uv=(.5+(cell%8+.5)/16,(cell//8+.5)/8)
        prev=ring
def finish(verts,cell):
    for v in verts:
        assign(v,{group('head.x'):1})
        for loop in v.link_loops:loop[uv].uv=(.5+(cell%8+.5)/16,(cell//8+.5)/8)
def oval(c,r,cell,tilt=0,detail=2):
    verts=bmesh.ops.create_icosphere(bm,subdivisions=detail,radius=1)['verts']
    for v in verts:
        x,y,z=v.co
        v.co=Vector(c)+Matrix.Rotation(tilt,3,'Z')@Vector((x*r[0],y*r[1],z*r[2]))
    finish(verts,cell)
    return verts

# Paired whisker pads, a soft triangular nose and tapering guard hairs.
for s in [-1,1]:
    oval((s*14,-314,153),(19,14,13),15,s*.29)
    for a,z in [(13,155),(20,152),(15,149)]:
        oval((s*a,-327+(a-13)*.29,z),(1.25,1.05,1.1),8,detail=1)
    for j in range(3):
        pts=[Vector((s*24,-319,155-j*4)),Vector((s*43,-325,157-j*6)),Vector((s*(69-j*4),-321+j*2,159-j*10))]
        for i in range(2):
            d=pts[i+1]-pts[i]
            mat=Matrix.Translation((pts[i+1]+pts[i])/2)@Vector((0,0,1)).rotation_difference(d).to_matrix().to_4x4()
            verts=bmesh.ops.create_cone(bm,cap_ends=True,segments=5,radius1=[.8,.54][i],radius2=[.54,.09][i],depth=d.length,matrix=mat)['verts']
            finish(verts,15)
for f in bm.faces:
    x,y,z=f.calc_center_median()
    if y< -317 and abs(x)<15 and 152<z<182:
        for l in f.loops:l[uv].uv=(.5+5.5/16,1.5/8)
nose=oval((0,-324,164),(15.7,9,10.7),18)
for v in nose:v.co.x*=1+.036*(v.co.z-165)
bmesh.ops.triangulate(bm,faces=bm.faces[:])
bm.transform(M.inverted()@Matrix.Scale(.001,4))
bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
bm.normal_update()
print('mesh',len(bm.verts),len(bm.faces),'open edges',sum(not e.is_manifold for e in bm.edges))
for v in bm.verts:assign(v,dict(v[dl]))
assert all(1<=len(v[dl])<=4 and abs(sum(v[dl].values())-1)<.001 for v in bm.verts)
bm.to_mesh(obj.data)
bm.free()
obj.data.update()
if '--publish' in sys.argv:
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(source/'sea_otter.blend'),relative_remap=False)
    bpy.ops.export_scene.fbx(filepath=str(root/'Assets/ArtResource/Otter/SeaOtter/sea_otter.fbx'),**FBX_EXPORT)
pictures('new')
