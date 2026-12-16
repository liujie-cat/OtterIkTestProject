"""Side by side studio review of the exported Blender skins.
blender -b --factory-startup -P Tools/Blender/compare_otters.py -- RefFacets CuteFacets
Arguments name two sets of captures from OtterSkinReview (Idle and PawSweeps).
Use Satin2 Satin2 --contour to inspect the same reported surface-stroke pose.
Use SatinFinal CoveArms --forearms --movie for the same otter before/after the tuck change.
Use CoveArms --forearms --movie --replay for half-speed review (50 Hz -otterEveryFrame captures).
Use Satin2 Satin2 --satin --movie to compare coat shading on matching poses.
Use TideFinal Shoal9 --shoal --movie for floating, reversal and forward strokes.
Add --cove --movie for previous and current Luma in the same Unity test.
Add --shore for the new proportions, reference on the left, detailed face on the right.
Add --planes to compare the tufted skin with the faceted model and render a clay study.
Add --tufts to compare the soft model with the tucked ears and cheek fur.
Add --soft to compare the first round model with the soft model.
Use the same capture prefix twice to compare in the exact same pose.
"""
from pathlib import Path
import sys, math
import bpy
import numpy as np
from mathutils import Vector as V, Matrix as M

root=Path(__file__).resolve().parents[2]
source=root/'ArtSource/SeaOtter'
args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
version=next((v for v in ('contour','forearms','satin','shoal','tide','cove','shore','planes','tufts','soft') if '--'+v in args),'facets')
soft=version!='facets'
if soft:args.remove('--'+version)
out=source/version
out.mkdir(exist_ok=True)
scene=bpy.context.scene
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete()
scene.render.engine='CYCLES'
scene.cycles.samples=10
scene.cycles.max_bounces=3
scene.cycles.use_denoising=True
scene.render.resolution_percentage=100
scene.view_settings.view_transform='AgX'
scene.view_settings.look='AgX - Medium High Contrast'
scene.render.image_settings.file_format='PNG'
scene.render.image_settings.color_mode='RGB'
scene.render.film_transparent=False
scene.world=bpy.data.worlds.new("Daylight")
world=scene.world
world.node_tree.nodes['Background'].inputs[0].default_value=(.63,.76,.91,1.)
world.node_tree.nodes['Background'].inputs[1].default_value=.45
cam=bpy.data.objects.new("Review",bpy.data.cameras.new('Review'))
scene.collection.objects.link(cam)
cam.data.type='ORTHO'
cam.data.clip_start=.01
scene.camera=cam
cam.location=(0,0,2)
bpy.ops.mesh.primitive_plane_add(size=30,location=(0,0,-.47))
floor=bpy.context.object
bg=bpy.data.materials.new('Lagoon')
bg.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value=(.17,.37,.46,1)
floor.data.materials.append(bg)

def softbox(p,size,power,rgb):
    light=bpy.data.lights.new('Softbox',type='AREA')
    light.energy=power
    light.color=rgb
    light.shape='DISK'
    light.size=size
    ob=bpy.data.objects.new(light.name,light)
    scene.collection.objects.link(ob)
    ob.location=p
    ob.rotation_euler=(-V(p)).to_track_quat('-Z','Y').to_euler()
    return ob
key=softbox((-.35,.58,.66),.67,10,(1,.92,.84))
fill=softbox((.52,.23,.5),.55,4,(.88,.94,1))
rim=softbox((.1,.65,-.13),.56,7,(1,.94,.8))

S=np.array([[-1,0,0,0],[0,0,1,0],[0,-1,0,0],[0,0,0,1.]])
class Skin:
    def __init__(self,stem):
        with bpy.data.libraries.load(str(source/(stem+'.blend'))) as (src,dst):
            dst.objects=['SeaOtter']
        self.obj=o=dst.objects[0]
        scene.collection.objects.link(o)
        bpy.context.view_layer.update()
        transform=o.matrix_world.copy()
        rig=o.modifiers[0].object
        self.joints={b.name:transform@b.head_local for b in rig.data.bones}
        o.modifiers.clear()
        o.parent=None
        o.matrix_world=M.Identity(4)
        self.xyz=np.array([(*(transform@v.co),1) for v in o.data.vertices])
        self.deltas={}
        if o.data.shape_keys:
            for key in list(o.data.shape_keys.key_blocks)[1:]:
                self.deltas['shape_'+key.name]=np.array([(*(transform@v.co),1) for v in key.data])-self.xyz
            o.shape_key_clear()
        self.groups=[g.name for g in o.vertex_groups]
        self.w=np.zeros((len(self.xyz),len(self.groups)))
        for v in o.data.vertices:
            for g in v.groups:self.w[v.index,g.group]=g.weight
        shader=o.data.materials[0].node_tree.nodes.get('Principled BSDF')
        shader.inputs['Roughness'].default_value=.72
        shader.inputs['Specular IOR Level'].default_value=.18

    def profile(self):
        # A studio pose for inspecting the throat and shoulder, never baked
        # into the FBX. Transform about the original bone pivots.
        m={}
        def bend(name,axis,deg,parent=''):
            origin=M.Translation(self.joints[name])
            m[name]=m.get(parent,M.Identity(4))@origin@M.Rotation(math.radians(deg),4,axis)@origin.inverted()
        bend('c_subneck_1.x','X',-20)
        bend('neck.x','X',-14,'c_subneck_1.x')
        bend('head.x','X',29,'neck.x')
        for part,degrees in [('c_subneck_1.x',4),('neck.x',9),('head.x',16)]:
            p=M.Translation(self.joints[part])
            m[part]=m[part]@p@M.Rotation(math.radians(degrees),4,'Z')@p.inverted()
        for i,degrees in enumerate((-21,-9,15,17,8)):
            bend(f'c_tail_0{i}.x','X',degrees,f'c_tail_0{i-1}.x')
        for suffix,s in [('.l',1),('.r',-1)]:
            tag='_dupli_001'+suffix
            bend('leg_stretch'+tag,'Y',-54*s)
            bend('foot'+tag,'Y',-24*s,'leg_stretch'+tag)
            m['toes_01'+tag]=m['foot'+tag]
            bend('thigh_stretch'+suffix,'X',-15)
            bend('leg_stretch'+suffix,'X',-15,'thigh_stretch'+suffix)
            bend('foot'+suffix,'X',-6,'leg_stretch'+suffix)
            m['toes_01'+suffix]=m['foot'+suffix]
        pose=np.array([m.get(g,M.Identity(4)) for g in self.groups])
        return np.einsum('ni,ijk,nk->nj',self.w,pose,self.xyz,optimize=True)[:,:3]

    def points(self,frame,run):
        if frame=='profile':return self.profile()
        if frame is None:return self.xyz[:,:3]
        mode,i=frame
        if run=='CoveFinal' and mode=='DolphinBack':run='CoveBefore'
        path=next((root/'Library/OtterSkinReview'/(run+mode)).glob(f'{i:04d}-*.txt'))
        m={l.split()[0]:np.array(l.split()[1:],float).reshape(4,4).T for l in path.read_text().splitlines()}
        if version=='forearms':
            self.chestFrame=np.linalg.inv(S.T@m['spine_03.x']@S)
        pose=np.array([S.T@m.get(name,m['skin'])@S for name in self.groups])
        xyz=self.xyz.copy()
        for key,delta in self.deltas.items():
            if key in m:xyz+=delta*m[key][0,0]
        return np.einsum('ni,ijk,nk->nj',self.w,pose,xyz,optimize=True)[:,:3]

    def place(self,points,angle,up,x,focus=None):
        direction=V(angle).normalized()
        right=V(up).cross(direction).normalized()
        rot=np.array(M((right,direction.cross(right),direction)))
        pos=points@rot.T
        pos-=rot@focus if focus is not None else (pos.min(0)+pos.max(0))*.5
        pos[:,0]+=x
        self.obj.data.vertices.foreach_set('co',np.ascontiguousarray(pos,'f').ravel())
        self.obj.data.update()

if version=='contour':
    pair=[Skin('sea_otter'),Skin('contour/sea_otter')]
elif version=='forearms':
    pair=[Skin('sea_otter'),Skin('sea_otter')]
elif version=='satin':
    pair=[Skin('before_satin/sea_otter'),Skin('sea_otter')]
    a,b=pair
    assert np.array_equal(a.xyz,b.xyz) and np.array_equal(a.w,b.w)
    assert a.groups==b.groups and a.joints==b.joints and a.deltas.keys()==b.deltas.keys()
    assert all(np.array_equal(a.deltas[key],b.deltas[key]) for key in a.deltas)
    assert all(tuple(i.vertices)==tuple(j.vertices) for i,j in zip(
        a.obj.data.polygons,b.obj.data.polygons,strict=True))
    print('Identical geometry, joints, skin weights and shape deltas',flush=True)
elif version=='shoal':
    pair=[Skin('before_shoal/sea_otter'),Skin('sea_otter')]
elif version=='tide':
    pair=[Skin('before_tide/sea_otter'),Skin('before_shoal/sea_otter')]
elif version=='cove':
    pair=[Skin('before_roundback/sea_otter'),Skin('sea_otter')]
elif version=='shore':
    pair=[Skin('sea_otter_reference'),Skin('sea_otter')]
elif version=='planes':
    pair=[Skin('before_planes/sea_otter'),Skin('before_shore/sea_otter')]
elif version=='tufts':
    pair=[Skin('before_tufts/sea_otter'),Skin('before_planes/sea_otter')]
elif soft:
    pair=[Skin('before_soft/sea_otter'),Skin('before_tufts/sea_otter')]
else:
    pair=[Skin('before_shore/sea_otter_reference'),Skin('before_soft/sea_otter')]
def shoot(name,frame,angle,up,width,res,focus=None):
    for i,skin in enumerate(pair):
        points=skin.points(frame,args[i] if isinstance(frame,tuple) else '')
        skin.place(points,angle,up,(-1 if i==0 else 1)*width/4,focus)
    scene.render.resolution_x,scene.render.resolution_y=res
    scene.render.filepath=str(out/(name+'.png'))
    cam.data.ortho_scale=width
    bpy.ops.render.render(write_still=True)

if version=='contour':
    floor.hide_render=True
    scene.render.engine='BLENDER_WORKBENCH'
    scene.display.shading.color_type='TEXTURE'
    scene.display.shading.studio_light='paint.sl'
    scene.display.shading.show_specular_highlight=False
    scene.display.shading.background_type='WORLD'
    world.color=(.39,.63,.69)
    scene.view_settings.view_transform='Standard'
    scene.view_settings.look='None'
    # Same camera and bone matrices as the last shot of the Satin review.
    cam.data.ortho_scale=.765
    scene.render.resolution_x,scene.render.resolution_y=1490,1580
    for i,skin in enumerate(pair):
        skin.place(skin.points(('SurfaceStroke',560),args[i]),(1,.23,-.21),(0,0,1),0)
        skin.obj.location.y=(.25 if i==0 else -.25)*cam.data.ortho_scale
    scene.render.filepath=str(out/'contour.png')
    bpy.ops.render.render(write_still=True)
    sys.exit(0)

if soft and len(args)>=2 and '--movie' not in args:
    # Match the head tilt, key light and camera distance across revisions.
    for i,skin in enumerate(pair):
        pts=skin.points(('Idle',75),args[i])
        skin.place(pts,(0,.1,1),(0,-1,0),(-1 if i==0 else 1)*.123)
    scene.render.resolution_x,scene.render.resolution_y=1560,852
    scene.render.filepath=str(out/'expression.png')
    cam.data.ortho_scale=.492
    cam.location.y=.155
    bpy.ops.render.render(write_still=True)
    cam.location.y=0
if '--movie' not in args and version!='shore':shoot('profile','profile',(.94,-.75,.08),(0,0,1),1.19,(1860,636))
if '--movie' not in args and '--profile' not in args:shoot('faces',None,(.12,-1,-.03),(0,0,1),.58,(1560,820),(.019,-.205,.15))
if len(args)>=2 and '--movie' not in args:
    shoot('drift',('Idle',75),(0,.1,1),(0,-1,0),.65,(1380,1430))
    shoot('paddle',('PawSweeps',180),(.87,-1,.23),(0,0,1),1.11,(1680,630))


if version=='planes' and '--movie' not in args:
    # Matched light, pose and lens. The second render bypasses every atlas
    # colour, including the highlights and the drawn whiskers.
    pair[0].obj.hide_render=True
    model=pair[1]
    surface=model.obj.data.materials[0].node_tree
    paint=surface.nodes.get('Principled BSDF').inputs['Base Color']
    model.place(model.xyz[:,:3],(.675,-1,.1),(0,0,1),0,(.012,-.232,.164))
    scene.render.resolution_x,scene.render.resolution_y=1240,940
    cam.data.ortho_scale=.282
    scene.cycles.samples=16
    for name in ('portrait','clay'):
        if name=='clay':
            for link in list(paint.links):surface.links.remove(link)
            paint.default_value=(.46,.48,.50,1.)
        scene.render.filepath=str(out/(name+'.png'))
        bpy.ops.render.render(write_still=True)

if '--movie' in args:
    floor.hide_render=True
    scene.render.engine='BLENDER_WORKBENCH'
    scene.display.shading.color_type='TEXTURE'
    scene.display.shading.studio_light='paint.sl'
    scene.display.shading.show_specular_highlight=False
    scene.display.shading.background_type='WORLD'
    world.color=(.39,.63,.69)
    scene.view_settings.view_transform='Standard'
    scene.view_settings.look='None'
    r=scene.render
    r.resolution_x,r.resolution_y=1280,960
    if version in ('cove','tide','shoal','satin','forearms'):r.resolution_x,r.resolution_y=960,1080
    r.image_settings.media_type='VIDEO'
    r.image_settings.file_format='FFMPEG'
    r.ffmpeg.format='MPEG4'
    r.ffmpeg.codec='H264'
    r.ffmpeg.constant_rate_factor='HIGH'
    r.fps=12
    r.filepath=str(out/'otters.mp4')
    scene.frame_start=1
    turn_frames=48 if version in ('planes','shore') else 0
    scene.frame_end=100+turn_frames if soft else 162
    if version in ('cove','tide'):scene.frame_end=148
    if version in ('shoal','satin'):scene.frame_end=247
    replay=version=='forearms' and '--replay' in args
    if version=='forearms':scene.frame_end=124
    if replay:
        pair[1].obj.hide_render=True
        r.resolution_x,r.resolution_y=1280,768
        r.fps=25
        r.filepath=str(out/'swim.mp4')
        scene.frame_end=455
    def review(sc):
        k=sc.frame_current-1-turn_frames
        # Studio orbit, supine rest, then banked swimming. Use the same
        # frame IDs in the two play mode runs, without in-between poses.
        focus=None
        pair[0].obj.hide_render=k<0
        if replay:
            # Full stroke, the same handoff in chest space, then both banks.
            skin=pair[0]
            if k<145:
                pts=skin.points(('ForeRest',181+k),args[0])
                direction=(1,-.32,-.20-.55*math.sin(math.pi*k/144))
                width=.74
            elif k<250:
                pts=skin.points(('ForeRest',221+k-145),args[0])
                mat=skin.chestFrame
                pts=pts@mat[:3,:3].T+mat[:3,3]
                direction=(.25,-.54,-1)
                focus=np.array((0,-.11,.088))
                skin.place(pts,direction,(0,-1,0),0,focus)
                cam.data.ortho_scale=.384
                return
            else:
                pts=skin.points(('PawSweeps',161+k-250),args[0])
                direction=(1,-.26,-.49)
                width=.76
            skin.place(pts,direction,(0,0,1),0)
            cam.data.ortho_scale=width
            return
        if version in ('cove','tide','shoal','satin','forearms'):
            if version=='forearms':
                if k<82:
                    # Slow replay of the transition. Orbit under the sternum.
                    direction=(1,-.36,-.24-.89*math.sin(math.pi*k/81))
                    frame=('ForeRest',175+5*round(30*k/81))
                    width=.76
                else:
                    direction=(1,-.24,-.49)
                    frame=('PawSweeps',160+5*(k-82))
                    width=.8
            elif version in ('shoal','satin') and k>=148:
                # Arc below the hips throughout the measured prone stroke.
                t=(k-148)/98
                direction=(1,-.24+.47*t,-.21-.51*math.sin(t*math.pi))
                frame=('SurfaceStroke',70+5*(k-148))
                width=.73+.098*math.exp(-((k-159)/8)**2)
            elif version in ('tide','shoal','satin'):
                if k<75:
                    t=k/74
                    a=.48+.39*math.cos(t*math.pi)
                    direction=(math.cos(a),math.sin(a),.76-.24*math.cos(t*math.pi))
                    frame=('Idle',75+5*k)
                    width=.71
                else:
                    t=(k-75)/72
                    direction=(1,.42+.24*math.cos(t*math.pi),.65)
                    frame=('DolphinBack',85+5*(k-75))
                    width=.8+.32*math.sin(t*math.pi)**4
                    if version in ('shoal','satin'):width+=.096*math.exp(-((k-81)/7)**2)
            elif k<90:
                t=k/89
                a=.43+.51*math.cos(t*math.pi)
                direction=(math.cos(a),math.sin(a),.28+.19*math.cos(t*math.pi))
                frame=('Idle',75+5*k)
                width=.78+.085*math.cos(t*math.pi*.5)
            else:
                t=(k-90)/57
                direction=(1,-.3,-.12-.78*math.sin(t*math.pi))
                frame=('PawSweeps',60+5*(k-90))
                width=.81+.32*math.exp(-((k-98)/6)**2)
            cam.data.ortho_scale=width*1.125
            for i,skin in enumerate(pair):
                skin.place(skin.points(frame,args[i]),direction,(0,0,1),0)
                skin.obj.location.y=(.25 if i==0 else -.25)*cam.data.ortho_scale
            return
        if k<0:
            t=(k+turn_frames)/(turn_frames-1)
            a=-.33+.861*(1-math.cos(math.pi*t))
            direction=(math.sin(a),-math.cos(a),.06)
            up=(0,0,1)
            width=.30
            frame=None
            focus=(0,-.237,.149)
        elif soft:
            # Follow the head turn, then widen to show the full resting pose.
            frac=max(0,min(1,(k-43)/40))
            ease=frac*frac*(3-2*frac)
            direction=(.14*math.sin(k*math.pi/50),.10,1)
            frame=('Idle',50+5*k)
            up=(0,-1,0)
            width=.525+.37*ease
            cam.location.y=.14*(1-ease)
        elif k<48:
            a=1.54*(.5-.5*math.cos(math.pi*k/47))
            direction=(math.sin(a),-math.cos(a),.065)
            width=.59+.80*math.sin(a)
            frame=None
            up=(0,0,1)
        elif k<104:
            frame=('Idle',60+(k-48)*5)
            direction=(.24*math.sin((k-48)/55*math.pi),.07,1)
            up=(0,-1,0)
            width=.91
        else:
            frame=('PawSweeps',65+(k-104)*5)
            direction=(.25,-.06,-1)
            up=(0,-1,0)
            width=.94
        cam.data.ortho_scale=width
        for i,skin in enumerate(pair):
            pts=skin.points(frame,args[i])
            offset=0 if k<0 else (-1 if i==0 else 1)*width/4
            skin.place(pts,direction,up,offset,focus)
    bpy.app.handlers.frame_change_pre.append(review)
    try:
        bpy.ops.render.render(animation=True)
    finally:
        bpy.app.handlers.frame_change_pre.remove(review)
