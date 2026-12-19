"""Review baked Unity matrices from OtterSkinReview, without modifying the source file."""
if __name__=='__main__':
    prefix=sys.argv[sys.argv.index('--review')+1]
    folderPrefix=prefix
cam=bpy.data.objects.new('Pose camera',bpy.data.cameras.new('Pose camera'))
scene.collection.objects.link(cam)
scene.camera=cam
cam.data.type='ORTHO'
cam.data.clip_start=.001
cam.data.clip_end=10
scene.render.engine='BLENDER_WORKBENCH'
scene.render.film_transparent=True
scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
scene.render.image_settings.color_mode='RGBA'
scene.display.shading.light='STUDIO'
scene.display.shading.color_type='TEXTURE'
scene.display.shading.studio_light='paint.sl'
scene.display.shading.show_specular_highlight=False
scene.view_settings.view_transform='Standard'
rig.hide_render=True
obj.modifiers.clear()
scene.view_layers[0].update()
S=np.array([[-1,0,0,0],[0,0,1,0],[0,-1,0,0],[0,0,0,1.]])
orig=np.array([(*(obj.matrix_world@v.co),1) for v in obj.data.vertices])
weights=np.zeros((len(orig),len(obj.vertex_groups)))
for v in obj.data.vertices:
    for g in v.groups:weights[v.index,g.group]=g.weight
def render(name,frame,direction,up,size,focus=None,res=(600,750),still=True):
    if frame:
        run,idx=frame
        folder=ROOT/'Library/OtterSkinReview'/(folderPrefix+run)
        path=next(folder.glob(f'{idx:04d}-*.txt'),None)
        if not path:
            raise FileNotFoundError(f'Missing {run} frame {idx} in {folder}')
        matrices={l.split()[0]:np.array(l.split()[1:],float).reshape(4,4).T for l in path.read_text().splitlines()}
        poses=np.array([S.T@matrices.get(g.name,matrices['skin'])@S for g in obj.vertex_groups])
        if name.startswith('arms'):
            poses=np.linalg.inv(S.T@matrices['spine_03.x']@S)@poses
            focus=(0,-.108,.096)
        xyz=np.einsum('ni,ijk,nk->nj',weights,poses,orig,optimize=True)
    else:xyz=orig
    pts=(xyz@np.array(obj.matrix_world.inverted()).T)[:,:3]
    obj.data.vertices.foreach_set('co',np.ascontiguousarray(pts,dtype='f').ravel())
    obj.data.update()
    center=V((xyz.min(0)[:3]+xyz.max(0)[:3])*.5) if focus is None else V(focus)
    n=V(direction).normalized()
    x=V(up).cross(n).normalized()
    cam.matrix_world=Matrix.Translation(center+n*2)@Matrix((x,n.cross(x),n)).transposed().to_4x4()
    cam.data.ortho_scale=size
    if not still:
        return
    scene.render.resolution_x,scene.render.resolution_y=res
    scene.render.filepath=str(OUT/(prefix+'_'+name+'.png'))
    bpy.ops.render.render(write_still=True)

if __name__=='__main__':
    render('portrait',None,(.36,-1,.05),(0,0,1),.33,(0,-.222,.153),(730,640))
    render('bind',None,(1,-.24,.3),(0,0,1),.70,res=(820,400))
    render('idle',('Idle',75),(0,.1,1),(0,-1,0),.66)
    render('idle_three',('Idle',75),(-.6,.32,1),(0,-1,0),.67)
    render('swim',('PawSweeps',180),(1,-.25,.35),(0,0,1),.69,res=(820,480))
    for num in [40,100,180,230,300]:
        render('arms'+str(num),('PawSweeps',num),(0,.24,-1),(0,-1,0),.43,res=(500,420))
    render('arms_tuck',('ForeRest',220),(-.2,.38,-1),(0,-1,0),.43,res=(500,420))

    if '--movie' in sys.argv:
        # Use actual snapshots without interpolating the IK. The second shot locks
        # the camera to the rib cage so that the forearm sweep is easy to inspect.
        r=scene.render
        r.resolution_x,r.resolution_y=720,840
        r.image_settings.media_type='VIDEO'
        r.image_settings.file_format='FFMPEG'
        r.ffmpeg.format='MPEG4'
        r.ffmpeg.codec='H264'
        r.ffmpeg.constant_rate_factor='HIGH'
        r.film_transparent=False
        scene.display.shading.background_type='WORLD'
        if scene.world is None:
            scene.world=bpy.data.worlds.new('Review background')
        scene.world.color=(.43,.64,.67)
        r.fps=10
        r.filepath=str(OUT/'otter-motion.mp4')
        scene.frame_start=1
        scene.frame_end=110
        def review_frame(sc):
            i=sc.frame_current-1
            if i<50:
                render('float',('Idle',60+5*i),(0,.1,1),(0,-1,0),.66,still=False)
            else:
                render('arms',('PawSweeps',65+5*(i-50)),(.16,-.18,-1),(0,-1,0),.51,still=False)
        bpy.app.handlers.frame_change_pre.append(review_frame)
        try:
            bpy.ops.render.render(animation=True)
        finally:
            bpy.app.handlers.frame_change_pre.remove(review_frame)
