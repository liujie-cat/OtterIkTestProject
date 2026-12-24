"""Render the actual shore assets from a fresh Blender session.
  blender -b --factory-startup -P Tools/Blender/shore_review.py -- Shoal9
Land shots load the planted study. Water shots read the Unity recordings.
"""
import bpy, math, sys
import numpy as np
from pathlib import Path
from mathutils import Matrix as M, Vector as V
from math import pi,sin,cos, radians
root=Path(__file__).resolve().parents[2]
src=root/'ArtSource/SeaOtter'
args=sys.argv[sys.argv.index('--')+1:]
out=src/('satin' if '--satin' in args else 'pearl' if '--pearl' in args else 'shoal')
out.mkdir(exist_ok=True)
draft='--quick' in args
bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
scene.render.engine='CYCLES'
scene.cycles.samples=5 if draft else 18
scene.cycles.max_bounces=4
scene.cycles.use_denoising=True
scene.view_settings.view_transform='AgX'
scene.view_settings.look='AgX - Medium High Contrast'
scene.render.resolution_percentage=52 if draft else 100
scene.render.image_settings.file_format='PNG'
scene.render.image_settings.color_mode='RGB'
scene.world=bpy.data.worlds.new('Open sky')
sky=scene.world.node_tree.nodes['Background']
sky.inputs[0].default_value=(.70,.81,.98,1)
sky.inputs[1].default_value=.54
def put(name,data):
    o=bpy.data.objects.new(name,data)
    scene.collection.objects.link(o)
    return o
cam=scene.camera=put('Lens',bpy.data.cameras.new('Lens'))
cam.data.type='ORTHO'
cam.data.clip_start=.005
def point_to(o,p,target):
    o.location=p
    o.rotation_euler=(V(target)-V(p)).to_track_quat('-Z','Y').to_euler()
def softbox(name,pos,power,radius,color):
    lamp=bpy.data.lights.new(name,'AREA')
    lamp.shape='DISK'
    lamp.energy=power
    lamp.size=radius
    lamp.color=color
    o=put(name,lamp)
    point_to(o,pos,(0,0,.16))
    return o
key=softbox('Softbox',(.22,-.54,.92),12,.62,(1,.924,.845))
rim=softbox('Rim',(-.47,.36,.74),11,.49,(.87,.94,1))
fill=softbox('Bounce',(.61,.08,.53),4,.79,(.9,.98,1))
def material(name,color,rough,spec):
    m=bpy.data.materials.new(name)
    node=m.node_tree.nodes['Principled BSDF']
    node.inputs['Base Color'].default_value=(*color,1.)
    node.inputs['Roughness'].default_value=rough
    node.inputs['Specular IOR Level'].default_value=spec
    return m
def mesh(name,vs,faces,mat):
    geo=bpy.data.meshes.new(name)
    geo.from_pydata(vs,[],faces)
    geo.update()
    geo.materials.append(mat)
    return put(name,geo)

# The background rolls continuously from a shadow-catching floor to a wall.
paper=material('Mist',(.405,.577,.668),.92,.06)
points=[(-3,0),(.38,0)]+[(.38+.32*sin(i*pi/40),.32*(1-cos(i*pi/40))) for i in range(1,21)]+[(.7,4)]
floor=mesh('Sweep',[(x,y,z) for y,z in points for x in (-3,3)],
           [(i,i+1,i+3,i+2) for i in range(0,len(points)*2-2,2)],paper)
for f in floor.data.polygons:f.use_smooth=True

class Otter:
    def __init__(self,kind,land,folder=out,path=None):
        stem='sea_otter_reference' if kind=='Coast' else 'sea_otter'
        if path is None:
            path=folder/(kind+'_land.blend') if land else out/'Luma.blend' if '--fit' in args else src/(stem+'.blend')
        with bpy.data.libraries.load(str(path)) as (objects,dst):
            dst.objects=['SeaOtter']
        o=self.obj=dst.objects[0]
        scene.collection.objects.link(o)
        bpy.context.view_layer.update()
        xform=o.matrix_world.copy()
        if land:
            rig=o.find_armature()
            self.joints=[]
            for side in ('_dupli_001.l','.l'):
                chain=[rig.data.bones[a+side] for a in
                       ('c_thigh_b','thigh_stretch','leg_stretch','foot','toes_01')]
                self.joints.append([rig.matrix_world@v for v in
                                    [b.head_local for b in chain]+[chain[-1].tail_local]])
        o.parent=None
        o.matrix_world=M.Identity(4)
        o.modifiers.clear()
        self.xyz=np.array([(*(xform@v.co),1) for v in o.data.vertices])
        self.deltas={}
        if o.data.shape_keys:
            for key in list(o.data.shape_keys.key_blocks)[1:]:
                self.deltas[key.name]=np.array([(*(xform@v.co),1) for v in key.data])-self.xyz
            o.shape_key_clear()
        self.w=np.zeros((len(self.xyz),len(o.vertex_groups)))
        self.names=[g.name for g in o.vertex_groups]
        for v in o.data.vertices:
            for g in v.groups:self.w[v.index,g.group]=g.weight
        nodes=o.data.materials[0].node_tree
        bsdf=nodes.nodes['Principled BSDF']
        bsdf.inputs['Specular IOR Level'].default_value=.18
        bsdf.inputs['Roughness'].default_value=.69
        self.obj.hide_render=True
    def pose(self,frame=None):
        m={}
        if frame:
            run,index=frame
            path=next((root/'Library/OtterSkinReview'/(args[0]+run)).glob(f'{index:04d}-*.txt'))
            S=np.array([[-1,0,0,0],[0,0,1,0],[0,-1,0,0],[0,0,0,1.]])
            for line in path.read_text().splitlines():
                name,*v=line.split()
                m[name]=M(S.T@np.array(v,float).reshape(4,4).T@S)
        matrices=np.array([m.get(name,M.Identity(4)) for name in self.names])
        pos=self.xyz.copy()
        for name,d in self.deltas.items():
            if 'shape_'+name in m:pos+=m['shape_'+name][0][0]*d
            elif '--fit' in args and frame and frame[0]=='Idle':pos+=d
        return np.einsum('ni,ijk,nk->nj',self.w,matrices,pos,optimize=True)[:,:3]
    def place(self,xyz):
        self.obj.hide_render=False
        self.obj.data.vertices.foreach_set('co',np.ascontiguousarray(xyz,'f').ravel())
        self.obj.data.update()
def shoot(name,focus,angle,width,w,h):
    cam.data.ortho_scale=width
    point_to(cam,V(focus)+V(angle).normalized()*1.65,focus)
    floor.rotation_euler.z=math.atan2(angle[0],-angle[1])
    scene.render.resolution_x=w
    scene.render.resolution_y=h
    scene.render.filepath=str(out/(name+'.png'))
    bpy.ops.render.render(write_still=True)
def overlay(land):
    # Orthographic projection of the actual joint centres, on a plane just
    # in front of the subject. Keep it out of the shadow and reflection rays.
    parts=[]
    def dot(p,r,m):
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3,radius=r,location=p)
        add(m)
    def add(m):
        obj=bpy.context.object
        obj.data.materials.append(m)
        obj.visible_shadow=obj.visible_diffuse=obj.visible_glossy=False
        parts.append(obj)
    def paint(color):
        m=material('Overlay',color,1,0)
        nodes=m.node_tree.nodes
        emission=nodes.new('ShaderNodeEmission')
        emission.inputs[0].default_value=(*color,1)
        m.node_tree.links.new(emission.outputs[0],nodes['Material Output'].inputs['Surface'])
        return m
    gold=paint((1.5,.59,.12))
    ivory=paint((1.6,1.49,1.17))
    ink=paint((.013,.055,.073))
    for chain in land.joints:
        pts=[V((.16,p.y,p.z)) for p in chain]
        for a,b in zip(pts,pts[1:]):
            bpy.ops.mesh.primitive_cylinder_add(vertices=16,radius=.00115,depth=(b-a).length,location=(a+b)*.5)
            bpy.context.object.rotation_euler=(b-a).to_track_quat('Z','Y').to_euler()
            add(ivory)
        for i,p in enumerate(pts):
            r=.0051 if i<3 else .0036
            dot(p+V((.004,0,0)),r,ink)
            dot(p+V((.009,0,0)),r*.62,gold if i<3 else ivory)
    return parts

def study():
    for slug,folder in [('Tide',src/'tide'),('Shoal',out)]:
        land=Otter('Luma',True,folder)
        land.place(land.pose())
        shoot(slug+'_snout',(0,-.277,.209),(.93,-.76,.014),.205,1060,868)
        shoot(slug+'_hind',(0,.063,.102),(1,-.13,.09),.455,1550,868)
        parts=overlay(land)
        shoot(slug+'_bones',(0,-.016,.15),(1,0,0),.72,1590,890)
        for obj in parts:obj.hide_render=True
        land.obj.hide_render=True

def stills():
    for kind in ('Coast','Luma'):
        if '--luma' in args and kind=='Coast':continue
        land=Otter(kind,True)
        land.place(land.pose())
        shoot(kind+'_front_studio',(0,-.083,.135),(0,-1,.143),.441,1140,972)
        shoot(kind+'_profile_studio',(0,-.016,.15),(1,0,0),.72,1590,890)
        shoot(kind+'_muzzle',(0,-.26,.214),(.68,-1,-.028),.234,1160,960)
        shoot(kind+'_three_quarter',(0,-.027,.141),(1,-.34,.156),.70,1590,886)
        land.obj.hide_render=True
if '--study' in args:study()
elif '--water' not in args and '--sheet' not in args and '--raft' not in args:stills()


def water_sheet():
    # Short ripples break around the animal and fall off into wider triangles.
    rng=np.random.default_rng(617)
    axis=np.r_[np.linspace(-2,-.42,22,endpoint=False),np.linspace(-.42,.42,60,endpoint=False),np.linspace(.42,2,23)]
    pts,faces=[],[]
    for i,y in enumerate(axis):
        for j,x in enumerate(axis):
            u,v=rng.uniform(-.003,.003,2)
            a,b=x+u,y+v
            r=math.hypot(a,max(0,abs(b-.045)-.138))
            h=.004*sin(a*21+b*13)+.003*cos(a*30-37*b)+.0014*sin(58*a+b*66)
            h+=.0062*sin(r*104+1.3)*math.exp(-9*max(0,r-.09))
            pts.append((a,b,h))
            if i and j:
                k=len(pts)-1
                p=k-len(axis)
                faces.extend(((p-1,p,k),(k,k-1,p-1)) if rng.uniform()<.5 else ((p-1,p,k-1),(p,k,k-1)))
    m=material('Lagoon',(.048,.313,.404),.185,.69)
    bsdf=m.node_tree.nodes['Principled BSDF']
    bsdf.inputs['Metallic'].default_value=.28
    bsdf.inputs['Coat Weight'].default_value=.32
    bsdf.inputs['Coat Roughness'].default_value=.075
    trans=m.node_tree.nodes.new('ShaderNodeBsdfTransparent')
    trans.inputs[0].default_value=(.52,.85,.94,1)
    mix=m.node_tree.nodes.new('ShaderNodeMixShader')
    mix.inputs[0].default_value=.23
    link=m.node_tree.links.new
    link(bsdf.outputs[0],mix.inputs[1])
    link(trans.outputs[0],mix.inputs[2])
    link(mix.outputs[0],m.node_tree.nodes['Material Output'].inputs['Surface'])
    o=mesh('Surface',pts,faces,m)
    o.visible_shadow=False
    return o

def tide():
    floor.hide_render=True
    water=water_sheet()
    water.location.z=.163
    sky.inputs[0].default_value=(.48,.77,1.,1.)
    sky.inputs[1].default_value=.71
    fill.data.energy=6.
    fill.data.color=(.76,.94,1.)
    key.data.energy=14
    rim.data.energy=14
    rim.data.color=(.64,.89,1.)
    pets=[(kind,Otter(kind,False)) for kind in ('Coast','Luma')]
    for kind,pet in pets:
        pet.place(pet.pose(frame=('Idle',100)))
        shoot(kind+'_raft',(0,.047,.207),(.94,.88,.62),.650,1440,960)
        if (root/'Library/OtterSkinReview'/(args[0]+'DolphinBack')).is_dir():
            pet.place(pet.pose(frame=('DolphinBack',425)))
            transmission=next(n for n in water.data.materials[0].node_tree.nodes if n.type=='MIX_SHADER').inputs[0]
            transmission.default_value=.59
            shoot(kind+'_backstroke',(0,.048,.18),(.93,.68,1.14),.744,1440,960)
            transmission.default_value=.23
        pet.obj.hide_render=True
    if '--raft' in args:return
    water.location.z=.345
    water.scale=(3,3,1.9)
    sky.inputs[0].default_value=(.17,.53,.68,1.)
    key.data.energy=12
    fill.data.energy=4
    backdrop=material('Deep',(.025,.18,.286),.84,.03)
    sh=backdrop.node_tree.nodes['Principled BSDF']
    sh.inputs['Emission Color'].default_value=(.04,.32,.44,1)
    sh.inputs['Emission Strength'].default_value=.33
    back=mesh('Reef',[(-.44,-3,-.65),(-.44,3,-.65),(-.44,3,2),(-.44,-3,2)],[(0,1,2,3)],backdrop)
    back.rotation_euler.z=-.49
    nodes=backdrop.node_tree.nodes
    link=backdrop.node_tree.links.new
    tex=nodes.new('ShaderNodeTexCoord')
    coord=nodes.new('ShaderNodeSeparateXYZ')
    ramp=nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.elements[0].position=.17
    ramp.color_ramp.elements[0].color=(.012,.105,.225,1)
    ramp.color_ramp.elements[1].position=.37
    ramp.color_ramp.elements[1].color=(.064,.37,.425,1)
    link(tex.outputs['Generated'],coord.inputs[0])
    link(coord.outputs['Z'],ramp.inputs[0])
    link(ramp.outputs[0],sh.inputs['Base Color'])
    link(ramp.outputs[0],sh.inputs['Emission Color'])
    bubble=material('Air',(.16,.51,.62),.08,.83)
    glass=bubble.node_tree.nodes['Principled BSDF']
    glass.inputs['Transmission Weight'].default_value=.81
    glass.inputs['IOR'].default_value=1.34
    for x,y,z,r in [(.016,-.35,.205,.008),(.006,-.36,.224,.005),(.013,-.356,.24,.0028),
                    (.06,.277,.208,.008),(.081,.281,.241,.014),(.09,.306,.266,.004),
                    (.02,.202,.044,.006),(.017,.19,.033,.0029)]:
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2,radius=r,location=(x,y,z))
        bpy.context.object.data.materials.append(bubble)
    for kind,pet in pets:
        pet.place(pet.pose(frame=('SurfaceStroke',410)))
        shoot(kind+'_swim',(0,.013,.146),(1,-.70,-.28),.684,1440,960)
        pet.obj.hide_render=True
if '--studio' not in args and '--sheet' not in args and '--study' not in args:tide()


def boards(portraits=False,custom=None):
    # Lay the four camera views out in the same order as the concept sheet.
    for o in list(scene.objects):o.hide_render=o!=cam
    scene.view_settings.view_transform='Standard'
    scene.view_settings.look='None'
    scene.cycles.samples=1
    scene.cycles.use_denoising=False
    scene.render.resolution_percentage=100
    scene.render.resolution_x,scene.render.resolution_y=1812,1212
    scene.render.filter_size=.75
    cam.location=(0,0,2)
    cam.rotation_euler=(0,0,0)
    cam.data.ortho_scale=1.812
    sky.inputs[0].default_value=(1,1,1,1)
    sky.inputs[1].default_value=1
    layout=[('swim',-456,306,900,600),('raft',456,306,900,600),
            ('front_studio',-546,-306,720,600),('profile_studio',372,-306,1068,600)]
    studies=[('Tide_snout',-542,306,728,600),('Tide_hind',370,306,1072,600),
             ('Shoal_snout',-542,-306,728,600),('Shoal_hind',370,-306,1072,600)]
    sheets=[('','Anatomy',studies)] if '--study' in args else [
            (k+'_',k+'_views',layout) for k in ('Coast','Luma')]
    if portraits:
        scene.render.resolution_x,scene.render.resolution_y=2172,928
        cam.data.ortho_scale=2.172
        sheets=[('','Faces',[('Shoal_float',-546,0,1080,928),('Pearl_float',546,0,1080,928)]),
                ('','Angles',[('Pearl_front',-546,0,1080,928),('Pearl_angle',546,0,1080,928)])]
    if '--satin' in args:
        scene.render.resolution_x,scene.render.resolution_y=2412,1612
        cam.data.ortho_scale=2.412
        sheets=[('','Bodies',[('Pearl_raft',-606,406,1200,800),('Satin_raft',606,406,1200,800),
                              ('Pearl_land',-606,-406,1200,800),('Satin_land',606,-406,1200,800)])]
    if custom:
        width,height,sheets=custom
        scene.render.resolution_x,scene.render.resolution_y=width,height
        cam.data.ortho_scale=width/1000
    for prefix,name,views in sheets:
        panels=[]
        for which,x,y,w,h in views:
            m=material('Print',(1,1,1),1,0)
            nodes=m.node_tree.nodes
            source=nodes.new('ShaderNodeTexImage')
            source.image=bpy.data.images.load(str(out/(prefix+which+'.png')))
            emit=nodes.new('ShaderNodeEmission')
            link=m.node_tree.links.new
            link(source.outputs[0],emit.inputs[0])
            link(emit.outputs[0],nodes['Material Output'].inputs['Surface'])
            bpy.ops.mesh.primitive_plane_add(size=1,location=(x/1000,y/1000,0))
            obj=bpy.context.object
            obj.scale=(w/1000,h/1000,1)
            # Uniform scale; trim the small excess in the vertical margin.
            ratio=(source.image.size[0]/source.image.size[1])/(w/h)
            for uv in obj.data.uv_layers.active.data:uv.uv.y=.5+(uv.uv.y-.5)*ratio
            obj.data.materials.append(m)
            panels.append(obj)
        scene.render.filepath=str(out/(name+'.png'))
        bpy.ops.render.render(write_still=True)
        for obj in panels:obj.hide_render=True
if '--sheet' in args or '--study' in args or ('--studio' not in args and '--water' not in args and '--raft' not in args):boards()
