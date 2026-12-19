"""Build the rounded otter on the original SeaOtter bind skeleton, Blender 5.2.

blender -b ArtSource/SeaOtter/original/sea_otter.blend --python-exit-code 1 -P Tools/Blender/round_otter.py -- --publish
Omit --publish to build in memory. Pass --review PREFIX to render the poses
recorded with Unity -otterPoseDir PREFIXIdle and PREFIXPawSweeps.
"""
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ArtSource/SeaOtter"
ASSETS = ROOT / "Assets/ArtResource/Otter/SeaOtter"
OUT = SOURCE / "round"
OUT.mkdir(exist_ok=True)
scene = bpy.context.scene
obj = next(o for o in scene.objects if o.type == 'MESH')
rig = next(o for o in scene.objects if o.type == 'ARMATURE')
assert Path(bpy.data.filepath).parent == SOURCE / "original"
V = Vector
B = bmesh.new()
uv = B.loops.layers.uv.new("UVMap")
deform = B.verts.layers.deform.new()
bone_ids = {g.name:g.index for g in obj.vertex_groups}
HEAD = 'head.x'
# All surfaces use the same palette atlas. Colours are sRGB.
palette = {
    'espresso':'4C3028','paw':'603C31','tip':'754A39','ankle':'714434',
    'back':'754633','coat':'875239','toffee':'965E40','tan':'AF724B',
    'chin':'EDBD86','bib':'F6CF99','chest':'E5B17A','gold':'CF935C',
    'mask':'E7B67F','cheek':'F6D49E','cream':'FFE2B2','forehead':'D39A65',
    'ear':'63392B','earin':'AB6651','lip':'45231F','tongue':'CA7463',
    'nose':'3C2826','bridge':'614039','eye':'211517','iris':'583325',
    'spark':'FFFDF3','shine':'CC9A72','freckle':'A46A46','whisker':'FFE6C2',
    'claw':'B9845F','toe':'855542','fur':'AE724E','eyeRim':'B4784D'
}
def atlas():
    px = np.ones((512,1024,4),dtype=np.float32)
    for i,hexcol in enumerate(palette.values()):
        x,y = i%8*128,i//8*128
        px[y:y+128,x:x+128,:3] = np.array(list(bytes.fromhex(hexcol)))/255.
    node = next(n for n in obj.data.materials[0].node_tree.nodes if n.type=='TEX_IMAGE')
    img = node.image
    img.scale(1024,512)
    img.pixels.foreach_set(px.ravel())
    img.update()
    if '--publish' in sys.argv:
        img.filepath_raw = str(ASSETS/'sea_otter_basecolor.jpg')
        img.file_format = 'JPEG'
        img.save(quality=100)
        # Reload from the exported image so the embedded and Unity textures agree.
        img.unpack(method='REMOVE')
        img.reload()
        img.pack()
    return img

def paint(f,col):
    i = list(palette).index(col)
    for loop in f.loops:
        loop[uv].uv = ((i%8+.5)/8, (i//8+.5)/4)

def blend(chain, t):
    t = min(len(chain)-1,max(0,t))
    k = int(t)
    if k==len(chain)-1: return {chain[k]:1}
    return {chain[k]:1-(t-k),chain[k+1]:t-k}

def vert(p,weights):
    v=B.verts.new(p)
    if isinstance(weights,str): weights={weights:1}
    for key,w in weights.items():
        if w>0: v[deform][bone_ids[key]]=w
    return v

def loft(rows,n,point,color):
    # Each row owns its own cross-section and influences. Shared vertices
    # keep the elbow, wrist and toes continuous even when their poses differ.
    rings=[]
    for i,row in enumerate(rows):
        vs=[vert(*point(row,math.tau*j/n)) for j in range(n)]
        if i:
            prev=rings[-1]
            for j in range(n):
                f=B.faces.new((prev[j-1],prev[j],vs[j],vs[j-1]))
                paint(f,color if isinstance(color,str) else color(i,j,f.calc_center_median()))
        rings.append(vs)
    for i in [0,-1]:
        f=B.faces.new(rings[i])
        paint(f,color if isinstance(color,str) else color(i%len(rows),0,f.calc_center_median()))
    return rings

def ell(c,r,color,weight=HEAD,n=16,m=10,rot=None,shape=None):
    rot=Matrix.Identity(3) if rot is None else rot
    def point(u,a):
        x,y,z=math.cos(a)*math.cos(u),math.sin(a)*math.cos(u),math.sin(u)
        if shape: x,y,z=shape(x,y,z)
        return V(c)+rot@V((x*r[0],y*r[1],z*r[2])),weight
    return loft(np.linspace(-1.486,1.486,m),n,point,color)

def tube(points,radii,col,weight=HEAD,n=7):
    ps=list(map(V,points))
    def point(i,a):
        direction=(ps[min(i+1,len(ps)-1)]-ps[max(0,i-1)]).normalized()
        q=direction.to_track_quat('Z','Y')
        return ps[i]+q@V((math.cos(a)*radii[i],math.sin(a)*radii[i],0)),weight
    loft(range(len(ps)),n,point,col)

def catmull(keys,count=2):
    # Interpolate the section dimensions, not the skeleton poses.
    k=np.array(keys,float)
    rows=[]
    for i in range(len(k)-1):
        a,b,c,d=k[max(0,i-1)],k[i],k[i+1],k[min(i+2,len(k)-1)]
        for t in np.arange(count)/count:
            rows.append(b+.5*t*((c-a)+t*((2*a-5*b+4*c-d)+t*(3*(b-c)+d-a))))
    return rows+[k[-1]]

def body():
    chain=['neck.x','c_subneck_1.x','spine_03.x','spine_02.x','spine_01.x','root.x']
    # Longitudinal station, half breadth, ventral and dorsal extents, bone station.
    sections=catmull([
        (-220,34,143,203,0),(-195,61,123,225,.18),(-170,69,113,228,.75),
        (-142,76,103,229,1.62),(-112,81,94,231,2.18),(-80,85,83,235,2.87),
        (-42,90,74,239,3.38),(0,95,70,242,3.99),(41,98,71,241,4.34),
        (78,95,74,233,4.93),(106,85,81,221,5),(129,66,95,206,5),
        (143,42,113,188,5),(149,12,141,160,5)])
    def point(r,a):
        y,w,low,high,t=r
        # Follow the ivory bib with the edge loops, narrowing to a round tip.
        delta=min(a,math.tau-a)
        extent=np.interp(y,[-220,-160,-120,-80,-32,16,45,68,85,93,106,130],
                         [1.12,.96,.69,.61,.71,.79,.76,.67,.53,.42,.28,.22])
        delta=np.interp(delta,[0,math.pi/4,math.pi],[0,extent,math.pi])
        a=delta if a<math.pi else -delta
        x=w*math.sin(a)
        z=(low+high)/2-(high-low)*.5*math.cos(a)
        return (x,y,z),blend(chain,t)
    def coat(i,j,p):
        x,y,z=p
        band=min((j-1)%32,(-j)%32)
        if z<151 and y<122:
            if band<3 and y<91: return 'bib'
            if band<4 and y<106: return 'chest'
            if band<5 and y<112: return 'gold'
        if z<130:return 'toffee'
        if z>201:return 'back'
        return 'coat'
    loft(sections,32,point,coat)
    tail=[f'c_tail_0{i}.x' for i in range(5)]
    sections=catmull([(103,150,27,23,0),(130,149,39,31,0),(160,148,42,32,.36),
                      (190,148,39,30,1.4),(219,147,33,26,2.46),(248,146,24,20,3.5),
                      (269,146,15,12,4),(282,146,8,7,4),(286,146,2,2,4)])
    def tail_row(r,a):
        y,z,w,h,t=r
        return (w*math.cos(a),y,z+h*math.sin(a)),blend(tail,t)
    loft(sections,18,tail_row,lambda i,j,p:'coat' if p.z<145 else 'back')

def face():
    # Rounded skull. A broad lower face carries two distinct pale whisker pads.
    skull=catmull([(-316,10,157,183),(-311,40,136,206),(-300,63,119,229),
        (-284,79,107,243),(-262,90,100,256),(-239,93,98,260),
        (-214,87,104,257),(-192,72,114,243),(-175,49,131,224),(-166,12,168,191)])
    def point(r,a):
        y,w,lo,hi=r
        t=math.cos(a)
        return (w*math.sin(a)*(1-.075*t),y,.5*(hi+lo+t*(hi-lo))),HEAD
    def mask(i,j,p):
        x,y,z=p
        if y> -195 and z>172: return 'tan'
        if z<143 and y< -216:return 'cheek'
        if z<178-abs(x)*.22 and y< -239:return 'cheek'
        if z>218-abs(x)*.33 or y> -208:return 'forehead'
        return 'mask'
    loft(skull,32,point,mask)
    for s in [-1,1]:
        rot=Matrix.Rotation(.48*s,3,'Z')
        ell((82*s,-222,204),(16,13,19),'ear',rot=rot)
        ell((85*s,-231,205),(10,7,12),'earin',rot=rot)
        # Layered warm irises and two catchlights on the exposed hemisphere.
        x,y,z=s*40,-304,188
        ell((x,y+2,z),(14,8,15),'eyeRim',rot=rot)
        ell((x,y-1,z),(12,9.6,13.4),'iris',rot=rot)
        ell((x+s*1.4,y-3.1,z+1),(11.2,9,11.8),'eye',rot=rot)
        ell((x+s*4-3,y-11.5-s*1.5,z+5),(3.25,2.1,3.3),'spark',n=10,m=7)
        ell((x+s*4+3,y-11+s*1.5,z-3),(1.35,1.0,1.3),'shine',n=8,m=5)
        ell((s*18,-308,157),(26,17,19.8),'cream',rot=Matrix.Rotation(.25*s,3,'Z'))
        for xx,zz in [(14,156),(21,152),(25,158)]:
            a=math.sqrt(1-((xx-17)/23)**2-((zz-157)/18)**2)
            ell((s*xx,-308-17*a+.2*(xx-17),zz),(1.25,1.3,1.15),'freckle',n=8,m=5)
        for j in range(3):
            tube([(s*27,-317,158-j*4),(s*43,-319,159-j*6),(s*61,-316,160-j*8),
                  (s*(80-j*4),-308,157-j*9)],[.94,.77,.52,.16],'whisker',n=5)
    ell((0,-304,143),(21,14,11),'cheek')
    ell((0,-316,145),(12,4.2,6.2),'lip')
    ell((0,-319,143),(7.3,2,3.4),'tongue',n=12,m=7)
    ell((0,-324,170),(15,8.7,10.8),'nose',shape=lambda x,y,z:(x*(1+.42*z),y,z))
    ell((-2,-331.6,174),(5.1,1.1,1.7),'bridge',n=10,m=6)
    tube([(0,-324,164),(0,-321,157),(0,-320,150)],[1.5,1.2,.9],'lip')

def limb_ids(s,front):
    suffix=('_dupli_001' if front else '')+('.l' if s>0 else '.r')
    return [name+suffix for name in ('c_thigh_b','thigh_stretch','leg_stretch','foot','toes_01')]

def fore(s):
    bones=limb_ids(s,True)
    # A sliding blade overlaps the humeral head. The two can rotate by over
    # 125 degrees relative to each other in a catch, crushing a blended ring.
    ell((s*56,-130,121),(34,37,45),'coat',bones[0],n=18,m=12,
        rot=Matrix.Rotation(-s*.32,3,'Y'))
    # Pad each side of the elbow along its own bone. Small cross-joint
    # weights keep the change in contour gradual, even under pronation.
    def sleeve(segment,profile,shades):
        bone=rig.data.bones[bones[segment]]
        base=rig.matrix_world@bone.head_local*1000
        axis=(rig.matrix_world.to_3x3()@(bone.tail_local-bone.head_local)).normalized()
        outer=V((s,0,0))
        x=(outer-axis*outer.dot(axis)).normalized()
        y=axis.cross(x)
        def section(row,angle):
            distance,radius,offset,weight=row
            p=base+axis*distance+x*(offset+radius*math.cos(angle))+y*(radius*math.sin(angle))
            return p,blend(bones,weight)
        loft(profile,18,section,lambda i,j,p:shades[i])
    sleeve(1,[
        (-27,5,4,1),(-24,16,4,1),(-17,25,4,1),(-8,30,4,1),
        (2,33,4,1),(12,33,4,1),(22,32,3,1.03),(30,31,2,1.08),
        (39,28,1,1.12),(47,23,0,1.15),(54,14,0,1.15),(57,5,0,1.15)],
        ['coat']*8+['ankle']*4)
    sleeve(2,[
        (-24,6,0,1.9),(-20,17,0,1.9),(-12,25,0,1.89),(-3,30,0,1.89),
        (6,30,0,1.93),(14,28,0,1.98),(23,25,0,2),(31,22,0,2),
        (39,19,0,2),(45,13,0,2),(49,6,0,2)],
        ['ankle']*6+['paw']*5)
    # The metacarpal plane is measured by OtterRig.TryFootPlane via PCA.
    # Use the real metacarpal direction and keep thickness < breadth.
    bone=rig.data.bones[bones[3]]
    start=rig.matrix_world@bone.head_local*1000
    f=(rig.matrix_world.to_3x3()@(bone.tail_local-bone.head_local)).normalized()
    normal=V((-s,0,0))
    normal=(normal-f*normal.dot(f)).normalized()
    width=normal.cross(f)*s
    def paw(w,d,t):
        return start+width*w+normal*d+f*t
    def hand_weights(t):return blend(bones,3+max(0,min(1,(t-20)/20))*.8)
    def pad(r,a):
        t,w,h=r
        return paw(math.cos(a)*w,math.sin(a)*h,t),hand_weights(t)
    loft([(-16,6,5),(-11,17,11),(-4,22,15),(6,27,18),(17,29,19.5),
          (26,28,18),(33,25,14),(39,18,10),(43,8,5)],18,pad,
         lambda i,j,p:'paw' if i<7 else 'espresso')
    basis=Matrix((width,normal,f)).transposed()
    for j in range(4):
        x=(j-1.5)*12
        t=35-abs(x)*.29
        ell(paw(x,-5,t),(7.7,12.6,15.5),'tip',hand_weights(35),n=10,m=7,rot=basis)
    ell(paw(-20,-2,16),(8.5,11,12),'paw',bones[3],n=10,m=7,rot=basis)

def hind(s):
    bones=limb_ids(s,False)
    # Soft haunch running into the flattened web.
    rows=catmull([(51,69,146,18,21,0),(62,79,132,34,33,.04),
                  (66,90,115,38,39,.19),(66,100,100,37,36,.52),
                  (64,112,88,32,32,.96),(61,125,82,25,24,1.33),
                  (60,138,78,22,19,1.86),(60,150,76,21,15,2.26),
                  (61,160,74,23,14,2.99),(63,175,72,30,13,3.25),
                  (64,190,70,33,12,3.82),(65,201,70,31,10,4),
                  (65,210,70,24,7,4),(65,215,70,10,3.5,4)])
    def section(r,a):
        x,y,z,w,h,t=r
        tilt=np.interp(y,[65,97,120,150],[1.05,.72,.39,.12])
        v=h*math.sin(a)
        wave=1+.12*math.cos(5*math.pi*math.cos(a))*min(1,max(0,(t-3)*1.5))
        return (s*(x+w*math.cos(a)),y+v*math.sin(tilt),z+v*wave*math.cos(tilt)),blend(bones,t)
    loft(rows,24,section,lambda i,j,p:'coat' if i<10 else 'ankle' if i<14 else 'paw')
    for j in range(5):
        off=(j-2)*12
        y=197+off*.08-abs(off)*.25
        ell((s*(64+off),y,65),(6.9,18,8),'tip',bones[4],n=10,m=7,rot=Matrix.Rotation(-.011*off*s,3,'Z'))

def build():
    body()
    face()
    for s in (-1,1):
        fore(s)
        hind(s)
    bmesh.ops.triangulate(B,faces=B.faces[:])
    bmesh.ops.recalc_face_normals(B,faces=B.faces[:])
    # Check each disconnected closed shell independently for orientation.
    remaining=set(B.faces)
    while remaining:
        part=set()
        stack=[next(iter(remaining))]
        while stack:
            f=stack.pop()
            if f in part:continue
            part.add(f)
            stack.extend(n for e in f.edges for n in e.link_faces if n not in part)
        remaining-=part
        volume=sum(f.verts[0].co.dot(f.verts[1].co.cross(f.verts[2].co)) for f in part)/6
        if volume<0:bmesh.ops.reverse_faces(B,faces=list(part))
    assert all(e.is_manifold for e in B.edges)
    assert all(1<=len(v[deform])<=4 and abs(sum(v[deform].values())-1)<1e-4 for v in B.verts)
    print('Otter mesh:',len(B.verts),'vertices',len(B.faces),'triangles')
    B.transform(obj.matrix_world.inverted()@Matrix.Scale(.001,4))
    B.normal_update()
    B.to_mesh(obj.data)
    B.free()
    obj.data.update()
    atlas()
    bpy.context.view_layer.update()

def publish():
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'sea_otter.blend'))
    bpy.ops.export_scene.fbx(filepath=str(ASSETS/'sea_otter.fbx'),
        use_selection=False,apply_unit_scale=True,global_scale=1.0,apply_scale_options='FBX_SCALE_NONE',
        axis_forward='-Z',axis_up='Y',bake_space_transform=False,object_types={'ARMATURE','MESH'},
        use_mesh_modifiers=False,mesh_smooth_type='FACE',add_leaf_bones=False,primary_bone_axis='Y',
        secondary_bone_axis='X',use_armature_deform_only=False,armature_nodetype='NULL',bake_anim=False,
        path_mode='STRIP')

build()
if '--publish' in sys.argv:publish()
if '--review' in sys.argv:
    exec((ROOT/'Tools/Blender/otter_poses.py').read_text(encoding='utf-8-sig'))
