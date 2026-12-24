"""Blender 5.2, run on ArtSource/SeaOtter/original/sea_otter.blend.
--shore selects the new proportions, --cute adds detailed eyes and nose.
--shore --cute defaults to full smoothing. --pearl keeps the faceted coat.
--land saves the four-footed study. --publish writes the swimming assets.
All sculpt coordinates are millimetres in Blender world space. Forward is -Y.
"""
import math
from pathlib import Path
import sys
import bpy
import bmesh
import numpy as np
from mathutils import Vector as V, Matrix

root = Path(__file__).resolve().parents[2]
source = root / 'ArtSource/SeaOtter'
assert Path(bpy.data.filepath) == source/'original/sea_otter.blend'
shore='--shore' in sys.argv
land='--land' in sys.argv
detail='--cute' in sys.argv
pearl=shore and detail and '--shoal' not in sys.argv
satin=pearl and '--pearl' not in sys.argv
if land and not shore:raise ValueError('--land needs --shore')
if '--publish' in sys.argv and (land or '--draft' in sys.argv):
    raise ValueError('Publish the swimming rig separately from the study files.')
if shore:
    sys.path.insert(0,str(Path(__file__).resolve().parent))
    import shore as design
if pearl:import pearl as model
if satin:import satin as coat_shader
out = source/('satin' if satin else 'pearl' if pearl else 'shoal' if shore else 'planes' if '--cute' in sys.argv else 'facets')
out.mkdir(exist_ok=True)
assets = root/'Assets/ArtResource/Otter/SeaOtter'
cute = shore or detail
label = ('Luma' if detail else 'Coast') if shore else ('Cute' if cute else 'Reference')
if land:label+='_land'
stem = 'sea_otter' if detail else 'sea_otter_reference'
scene = bpy.context.scene
obj = next(o for o in scene.objects if o.type == 'MESH')
rig = next(o for o in scene.objects if o.type == 'ARMATURE')
B = bmesh.new()
uv = B.loops.layers.uv.new('UVMap')
inset = B.faces.layers.int.new('inset')
skin = B.verts.layers.deform.new()
if shore:
    for bone in rig.data.bones:
        if bone.name.startswith(('thigh_twist_dupli_001.', 'leg_twist_dupli_001.')):
            bone.use_deform=True
            if obj.vertex_groups.get(bone.name) is None:obj.vertex_groups.new(name=bone.name)
ring_id=B.verts.layers.int.new('armRing')
hind_id=B.verts.layers.int.new('hindRing')
bones = {g.name:g.index for g in obj.vertex_groups}
head = 'head.x'
chain = [head,'neck.x','c_subneck_1.x','spine_03.x','spine_02.x','spine_01.x','root.x']
chain += [f'c_tail_0{i}.x' for i in range(5)]
pi = math.pi
cos, sin = math.cos,math.sin
# The right half of the atlas is a symmetrical UV chart for the muzzle.
swatches = {
    'ivory':'EFE5D6','milk':'F8EFE1','jaw':'DED0BE','warm':'E7D8C6',
    'neck':'CDBDAC','rim':'B8A799','cocoa':'82614F','back':'76584A',
    'side':'896857','choc':'705040','umber':'654B40','paw':'584136',
    'pad':'4C372E','ear':'574239','inner':'392C28','cup':'876A58',
    'lip':'362C2B','nose':'25252A','noseTip':'191A1D','nostril':'090B10',
    'eye':'1C1919','glass':'302725','glint':'FEFDF7','ash':'8F7D70',
    'whisker':'FFF7EB','socket':'A38E7C','dot':'AB9280','toe':'654C40',
    'light':'F4EADB','shadow':'574134','brow':'D2BCAB','mist':'EBDDCB'
}
if shore:
    swatches.update(ivory='F7F0DF',warm='EBDFCA',jaw='D8CEC0',mist='D3CFCA',light='E3DED5',neck='C5BEB2',brow='B19A82',ash='967B65',cup='937358',cocoa='805D4B',back='795C4D',
                    side='8D6A58',umber='654A3D',choc='705243',paw='5C4337',pad='4E3A31')

def bytes_rgb(value):
    return np.array(list(bytes.fromhex(value)),dtype=np.float32)/255.

def rgb(key):
    return bytes_rgb(swatches[key])

def face_tiles(px):
    """Three 336-pixel insets for the eyes, ear bowls and nose. UV radius 1
    is the edge of the feature. Space beyond the rim is mip padding."""
    yy,xx=np.mgrid[:336,:336].astype(np.float32)
    x,y=(xx-167.5)/153,(yy-167.5)/153
    r=np.hypot(x,y)

    def wash(mask,color):
        tile[:]+=np.clip(mask[...,None],0,1)*(bytes_rgb(color)-tile)
    def disc(x,y,r,fade):
        t=np.clip((r+fade-np.hypot(x,y))/(2*fade),0,1)
        return t*t*(3-2*t)
    def spot(x,y,w,h):
        return np.exp(-(x/w)**2-(y/h)**2)

    # The cornea and lid are a single surface. Highlights are painted in
    # eye space to stay visible on the small in-game model.
    tile=px[600:936,:336,:3]
    tile[:]=bytes_rgb('302626')
    wash(disc(x,y,.935,.018),'141419')
    wash(spot(x,y+.56,.72,.38)*.82,'624033')
    wash(disc(x,y-.06,.662,.024),'121118')
    wash(spot(x+.08,y-.48,.68,.31)*.58,'4A4A56')
    wash(disc(x+.295,y-.333,.193,.013),'FFFFF9')
    wash(disc(x-.248,y+.291,.066,.015),'F1DAAF')

    if shore and detail:
        # Broad cool reflection above a small amber crescent in the iris.
        wash(spot(x+.12,y-.52,.57,.19)*.47,'8191A1')
        wash(spot(x-.08,y+.725,.47,.108)*.73,'A06239')
        wash(disc(x+.295,y-.333,.193,.016),'FFFFFD')
        wash(disc(x+.048,y-.535,.068,.014),'D0EAFA')
        wash(disc(x-.248,y+.291,.074,.014),'FFEDC6')

    if pearl:
        wash(disc(x+.288,y-.343,.209,.022),'FFFFFC')
        wash(disc(x+.016,y-.525,.084,.014),'DBF4FF')
        wash(spot(x-.08,y+.74,.47,.105)*.54,'995F3B')

    # Keep the outer helix and the inner bowl distinct in the distance.
    tile=px[600:936,336:672,:3]
    tile[:]=bytes_rgb('75594C')
    wash(disc(x,y,.74,.041),'49352D')
    wash(disc(x,y,.536,.13),'372723')
    wash(spot(x+.08,y+.31,.49,.27)*.67,'705245')

    tile=px[600:936,672:1008,:3]
    # Deliberate facet breaks across the bridge, with a deeper underside.
    tile[:]=bytes_rgb('1E2025')
    wash(y>.37*np.abs(x)-.06,'313339')
    wash(y>.49+.34*x,'404248')
    wash(y<-.65+.38*np.abs(x),'14161B')
    if shore and detail:
        tile[:]=bytes_rgb('1B191D')
        wash(spot(x+.17,y-.55,.85,.53)*.95,'464349')
        wash(spot(x+.27,y-.57,.235,.096)*.72,'868284')
        wash(spot(x-.25,y-.39,.16,.068)*.32,'626672')
    for s in [-1,1]:
        a=x*s-.55
        b=y+.27-.46*a
        wash(spot(a,b,.162,.108),'07090D')
        if shore:wash(disc(a/.19,b/.135,.78,.25),'08080C')

def paint_muzzle(patch):
    yy,xx=np.mgrid[:1024,:1024].astype(np.float32)
    x=(xx-24)/6.45
    z=yy/5.4+80
    patch[:]=rgb('ivory')
    def ink(mask,color):
        patch[:]+=np.clip(mask[:,:,None],0,1)*(bytes_rgb(color)-patch)
    def oval(cx,cz,w,h):
        return np.exp(-((x-cx)/w)**2-((z-cz)/h)**2)
    if shore:
        # A little warm occlusion at the root of each whisker pad.
        if pearl:model.tint(oval,ink)
        else:ink(.28*oval(36,143,11,8)+.24*oval(6,132,26,6),'CAA98D')
        ink(np.exp(-(x/1.2)**2)*np.clip((z-141)/2,0,1)*np.clip((157-z)/3,0,1)*.93,'4B3026')
        if not detail:return
    for a,b,c,d in [(29,160,91,155),(28,155,88,144),(26,150,81,134)]:
        t=np.clip((x-a)/(c-a),0,1)
        h=b+(d-b)*t+2.8*4*t*(1-t)
        dist=np.hypot(z-h,x-a-(c-a)*t)
        radius=.82*(1-t)**.78+.08
        ink(np.clip((radius+.56-dist)*1.67,0,1)*.64*(1-t**4),'BAAA9A')
        ink(((radius-dist)*3+.6)*(1-t**8),'FFFEF7')
    for a,b in [(21,159),(24,155),(18,154),(21,150)]:
        ink(oval(a,b,1.1,1.05)*.87,'A28B79')
    if shore:return
    # A shallow, curved closed smile, with a narrow groove under the nose.
    t=np.minimum(x/16,1)
    h=141.5-2.65*4*t*(1-t)+.48*t
    d=np.hypot(z-h,x-16*t)
    w=1.14-.56*t*t
    ink(np.exp(-(d/(w+1.45))**2)*.64,'A77C5B')
    ink((w+.48-d)*1.24,'482D26')
    ink(np.clip((z-140)*1.2,0,1)*np.clip(1.36-x,0,1)*np.clip((158-z)/4,0,1)*.88,'573426')

def portrait_tile(tile, face):
    # Follow the coat boundary under the ear instead of a depth cut.
    y=face.calc_center_median().y
    return pearl and ((tile in (0,1,2,3,5,28,31) and y<-162)
                      or (tile==4 and y<-238))

def make_atlas():
    tex = next(n for n in obj.data.materials[0].node_tree.nodes if n.type=='TEX_IMAGE')
    if land or '--draft' in sys.argv:
        tex.image=bpy.data.images.new(label+'_basecolor',width=2048,height=1024,alpha=False)
    image=tex.image
    px = np.ones((1024,2048,4),np.float32)
    for i,key in enumerate(swatches):
        x,y = i%8*128,i//8*256
        tones=[.974,.99,1,1.018] if cute else [.951,.984,1,1.026]
        if shore:tones=[.968,.988,1,1.018]
        for j,light in enumerate(tones):
            px[y+j*64:y+(j+1)*64,x:x+128,:3] = np.minimum(1.,rgb(key)*light)
    if cute:
        # Keep the original 2048 x 1024 size and the same Unity material.
        # Pack swatches below the inset charts only on the round model.
        px[:512,:1024]=px[::2,:1024].copy()
        face_tiles(px)
        if satin:coat_shader.paint(px,rgb)
        paint_muzzle(px[:,1024:,:3])
    assert np.isfinite(px).all()
    image.scale(2048,1024)
    image.pixels.foreach_set(px.ravel())
    image.update()
    if '--publish' in sys.argv:
        image.filepath_raw = str(assets/(stem+'_basecolor.jpg'))
        image.file_format = 'JPEG'
        image.save(quality=99)
        image.unpack(method='REMOVE')
        image.reload()
        image.pack()
        image.filepath=bpy.path.relpath(image.filepath,start=str(source))

def influences(names,station):
    t = min(len(names)-1,max(0,station))
    i = int(t)
    if i==len(names)-1:return {names[-1]:1.}
    return {names[i]:1-(t-i),names[i+1]:t-i}

def vertex(p,w=head):
    v = B.verts.new(p)
    if isinstance(w,str):w={w:1}
    for name,weight in w.items():
        if weight>0.000001:v[skin][bones[name]]=weight
    return v

def face(vs,key):
    f = B.faces.new(vs)
    if key=='chart':
        for loop in f.loops:loop[uv].uv=(.75,.5)
    else:
        i=list(swatches).index(key)
        for loop in f.loops:loop[uv].uv=((i%8+.5)/16,(i//8+.5)/4)
    return f

def bridge(a,b,key):
    assert len(a)==len(b)
    for j in range(len(a)):
        face([a[j-1],a[j],b[j],b[j-1]],key(j) if callable(key) else key)

def sweep(rows,n,point,shade):
    prev=None
    for i,row in enumerate(rows):
        vs=[vertex(*point(row,2*pi*j/n)) for j in range(n)]
        key=shade if isinstance(shade,str) else shade(i)
        if prev is None:face(vs,key)
        else:bridge(prev,vs,key)
        prev=vs
    face(prev,key)

def whisker(s,p,q,r):
    pts=[V((s*a,b,c)) for a,b,c in [p,q,r]]
    def point(i,a):
        d=pts[min(2,i+1)]-pts[max(0,i-1)]
        return (pts[i]+d.to_track_quat('Z','Y')@V((cos(a),sin(a),0))*[1.36,1.05,.09][i],head)
    sweep(range(3),5,point,'whisker')

# Each row is an arc from crown to chin. Medial vertices model the split
# between the whisker pads. The two orbital rims will be sewn into the arcs.
# Coordinates below are (lateral offset, negative Y, height).
front = [
 [(0,320,190),(8,320,188),(15,320,185),(20,319,180),(22,318,175),(23,318,169),
  (22,319,163),(17,319,159),(12,319,156),(8,319,154),(5,319,153),(2,318,152),(0,317,151)],
 [(0,308,201),(10,309,200),(19,310,195),(25,310,188),(29,311,180),(31,313,171),
  (34,313,162),(32,314,152),(27,315,145),(20,316,141),(12,316,139),(7,314,139),(0,310,146)],
 [(0,294,215),(13,295,214),(24,296,209),(29,296,200),(31,296,187),(39,300,177),
  (44,303,160),(43,304,151),(37,305,139),(27,306,133),(21,307,131),(15,307,138 if cute else 133),(0,306,140 if cute else 141)],
 [(0,279,225),(17,280,223),(30,281,217),(41,283,208),(48,283,193),(51,286,177),
  (55,289,159),(52,289,146),(45,289,134),(35,292,127),(22,295,124),(14,299,129),(0,300,134 if cute else 136)],
 [(0,261,233),(19,262,231),(37,262,224),(51,265,210),(58,267,195),(63,268,179),
  (66,269,164),(64,270,147),(55,271,134),(43,273,122),(30,275,117),(15,277,115),(0,279,114)]]

# Stations from skull to tail. Keep enough loops for the spine wave, with
# deliberately broader planar facets on the rump, throat and flanks.
# y, half width, ventral height, dorsal height, position on joint chain
sections = [
 (-241,74,115,242,0),(-220,76,116,244,.08),(-201,74,114,239,.52),
 (-183,71,109,232,1.08),(-166,71,101,228,1.65),(-146,76,94,225,2.35),
 (-125,78,89,222,3.04),(-104,80,86,222,3.42),(-84,82,84,223,3.87),
 (-52,86,79,229,4.24),(-18,89,75,236,4.74),(16,92,73,238,5.23),
 (40,93,73,237,5.63),(61,92,73,233,5.96),(82,89,75,227,6),
 (102,83,80,217,6),(120,72,88,206,6.24),(137,58,101,193,6.63),
 (150,43,115,180,7),(169,33,122,173,7.58),(193,29,121,169,8.52),
 (220,25,119,162,9.5),(248,21,119,153,10.47),(268,17,124,151,11),
 (282,10,131,149,11),(286,4,137,145,11)]

if shore:sections=design.trunk(sections,land)

def gridpoint(i,j):
    theta=j*pi/12
    if (9<=i<=13 or 17<=i<=21) and j in (10,11):
        theta+=(.8 if j==10 else .36)*pi/12
    if i<5:
        x,depth,z=front[i][j]
        if cute and i in (1,2,3) and j>=9:
            # Keep the centre tucked under the nose, with plump rounded pads.
            depth,z=(
                [(317,144),(317,142),(316,143),(314,146)],
                [(310,135),(313,135),(313,136),(310,139)],
                [(295,128),(301,126),(304,127),(304,129)]
            )[i-1][j-9]
        return V((x,-depth,z)),0.
    y,w,lo,hi,t=sections[i-5]
    # Move the crown slightly forward of the chin at the white/brown border.
    a=theta+.062*sin(4.3*i+1.75*j)*sin(theta)
    if shore:a=design.cut(theta,j,i)
    x=w*sin(a)
    z=(hi+lo)/2+(hi-lo)*.5*cos(a)
    if i<9:
        z-=4*sin(a)**2
        x*=1-.065*cos(a)
    if 6<=i<=9:
        y+=max(0,j-5)*1.9
    if 5<=i<28:y+=(3.4 if shore else 5.4)*sin(i*3.3+j*2.44)
    if shore and land and 15<=i<=18:
        y-=(5,13,19,9)[i-15]*np.interp(j,[3,6,9,11],[0,1,1,0])
    if shore and 6<=i<=9:
        # Offset successive stations under the ear, then sweep the
        # boundary forward into the bib at the front of the shoulder.
        q=np.interp(j,[0,3,4,6,8,10,12],[7,13,11,0,-12,-10,0])
        y+=q*(.34,.94,1,.50)[i-6]
        # The cranium carries the rim of the ear. Throat skin can slide.
        t=np.interp(j,[5,10],[(.01,.13,.79,1.53)[i-6],t])
    return V((x,y,z)),t

def shape(p):
    x,y,z=p
    if cute:
        k=np.interp(y,[-340,-316,-298,-267,-232,-205,-166,-120],[0,.05,.5,.96,1,.7,.23,0])
        x*=1+.17*k
        z+=(z-168)*.16*k
        y-=6.5*k*np.interp(y,[-312,-292,-245,-200],[0,1,.32,0])
    return V((x,y,z))

def coat(i,j):
    if shore and 6<=i<=9:
        # The mantle runs down from the nape, then returns under the cheek.
        if i==6:return 'mist' if j<=4 else 'jaw' if j<=7 else 'warm'
        if i==7:return 'mist' if j<=3 else 'neck' if j<=5 else 'brow' if j<=7 else 'warm'
        if i==8:return 'ash' if j<4 else 'cup' if j<7 else 'brow' if j<9 else 'warm'
        return 'side' if j<8 else 'cup' if j<10 else 'warm'
    if shore and j<6 and i<8:
        if i>=4:return 'mist' if j<5 else 'light'
        return 'mist' if j<3 else 'light' if j<5 else 'ivory'
    if cute and i==5 and j>=6:return 'chart'
    if i<5:
        if cute and j>=5:return 'chart'
        return 'ivory' if j<8 else 'warm'
    if i<=6:return 'ivory' if j<6 else 'warm'
    if i==7 and j>=2:return 'warm' if j>4 else 'jaw'
    if i==8 and j>=5:return 'jaw' if j==5 else 'warm'
    if i==9 and j>=8:return 'warm'
    if shore and land and 10<=i<=19 and j in (9,10):return 'choc' if j==10 else 'cocoa'
    if shore and 10<=i<=16 and j==9:return 'warm'
    if shore and 13<=i<=16 and j==8:return 'cocoa'
    if j>=(9 if i<16 else 10) and i<=19:return 'jaw' if i>16 else 'warm'
    if j>=9:return 'umber'
    return 'back' if j<4 else 'side' if j<7 else 'cocoa'

def rim(grid,rect):
    a,b,c,d=rect
    return ([grid[i,c] for i in range(a,b)]+[grid[b,j] for j in range(c,d)]
           +[grid[i,d] for i in range(b,a,-1)]+[grid[a,j] for j in range(d,c,-1)])

def eye_socket(s,border,center,x,up,normal):
    """Ten major brow and cheek planes frame the recessed, curved cornea.
    Positive depth is out of the face. The upper lid sits ahead of the eye."""
    # The socket transitions into the nose bridge and cheek, with more
    # relief on the upper lid than at the inner and lower edges.
    brow=[(-10.2,13.2,.7),(0,16,2),(12.8,15,1.1),(19.9,6,-1.65),(18,-5,-3),
          (10,-13.7,-1.8),(0,-15,-.45),(-9.1,-12.5,.08),(-14.3,-5,.12),(-14.6,5,.2)]
    frame=[(-17,24,-2),(0,32,-6),(25,32,-13),(32,11,-8.4),(30,-7,-4.4),
           (20,-22,.2),(3,-22,2.4),(-11,-18,3.6),(-20,-7,2.1),(-20,7,1.1)]
    for p,(a,b,c) in zip(border,frame):
        p.co=center+x*a+up*b+normal*c
    ridge=[vertex(center+x*a+up*b+normal*c) for a,b,c in brow]
    if shore:
        for k in range(10):
            face([border[k-1],border[k],ridge[k],ridge[k-1]],
                 'mist' if k in (0,1,2,3) else 'light' if k in (4,9) else 'ivory')
    else:bridge(border,ridge,'ivory')
    prev=ridge
    coords={}
    def eye(points):
        f=B.faces.new(points)
        f[inset]=1
        for loop in f.loops:loop[uv].uv=coords[loop.vert]

    # Stations give horizontal radius, vertical radius, depth and UV radius.
    # Taper both corners and tilt the opening slightly toward the temple.
    rows=[(12.95,11.68,-3.1,None),(11.36,10.35,-5.65,None),
          (10.81,9.93,-6.45,1),(10,9.1,-4.50,.916),
          (7.9,7.2,-2.89,.72),(5.65,5.15,-1.93,.52),(3,2.7,-1.32,.275)]
    double=shore and detail
    segments=40 if double else 20
    for i,(w,h,d,t) in enumerate(rows):
        row=[]
        for j in range(segments):
            a=j*2*pi/segments-pi/5
            u,v=sin(a),cos(a)
            edge=max(0,1-i*.24)
            dx=w*u*(1-.066*v*edge)-max(0,d+6.45)*.245*(1-edge)
            dz=h*v+edge*(1.07*u-.63*max(v,0)**2)
            # The upper lid covers the outer corner. The raised cheek
            # flattens the lower edge of the otherwise round eye.
            dz+=max(0,-v)**3*[1.65,1.8,1.55,1.08,.43,.12,0][i]
            dz-=max(0,v)**2*max(0,u)*edge*1.68
            depth=d+edge*(1.56*v-.88*u)+max(0,-v)**2*edge*2.2
            if shore:
                scale=1.085 if detail else .91
                dx*=scale
                dz*=scale*(1.073 if pearl else 1)
            p=vertex(center+x*dx+up*dz+normal*depth)
            row.append(p)
            if t is not None:coords[p]=((168+153*s*u*t)/2048,(768+153*v*t)/1024)
        if i==0:
            for k,b in enumerate(prev):
                key=('neck' if shore else 'warm') if k in (0,1,2,3) else 'ivory'
                stride=segments//10
                mid=k*stride-stride//2
                face([prev[k-1],b,row[mid]],key)
                for j in range(stride//2):
                    face([b,row[mid+j],row[mid+j+1]],key)
                    face([prev[k-1],row[mid-j-1],row[mid-j]],key)
        elif i<=2:bridge(prev,row,'jaw' if i==1 else 'rim')
        else:
            for k,p in enumerate(row):eye([prev[k-1],prev[k],p,row[k-1]])
        prev=row
    hub=vertex(center-normal*1.09-x*1.31)
    coords[hub]=(168/2048,768/1024)
    for k,p in enumerate(prev):eye([prev[k-1],p,hub])

def round_nose(border):
    # Slightly wider across the bridge, narrowing toward a rounded lower lip.
    center=V((0,-320,169.3))
    def outline(a):
        # Rounded triangular outline, with the widest chord above the centre.
        c=cos(a)
        return V((sin(a)*(1+.34*c),0,c+.085*sin(a)**2-.09*abs(sin(a))**3))
    for k,v in enumerate(border):
        u=outline(k*pi/12)
        v.co=center+V((u.x*24,1.2,u.z*19.8))
    nose_uv={}
    last=border
    # The broad tip breaks into a few distinct planes, leaving a flat
    # underside on either side of the cleft.
    contour=[(0,1),(.57,.78),(.89,.4),(1,-.02),(.81,-.45),(.43,-.78),
             (0,-1),(-.43,-.78),(-.81,-.45),(-1,-.02),(-.89,.4),(-.57,.78)]
    for i,(w,h,d,t) in enumerate([(22.5,17.6,1.1,1),(21.6,16.1,6.3,.915),
                                    (15.8,12.3,11.8,.704),(9.1,6.8,14,.38),(0,0,15,0)]):
        row=[]
        for k,(a,b) in enumerate(contour if w else [(0,0)]):
            p=vertex(center+V((a*w,-d,b*h)))
            row.append(p)
            nose_uv[p]=((840+153*t*a)/2048,(768+153*t*b)/1024)
        if not i:
            for k,p in enumerate(row):
                key='chart' if k in (6,7) else 'ivory'
                face([last[2*k-2],last[2*k-1],row[k-1]],key)
                face([last[2*k-1],row[k-1],p],key)
                face([last[2*k-1],last[2*k],p],key)
        else:
            for k,v in enumerate(last):
                vs=[last[k-1],v]+([row[k],row[k-1]] if w else row)
                f=B.faces.new(vs)
                f[inset]=1
                for l in f.loops:l[uv].uv=nose_uv[l.vert]
        last=row

def orbit(s,r):
    # Both variants share ten vertices with the skull around each eye.
    center=shape(V((41,-290,191)))
    center.x*=s
    if cute:center+=V((-s*.65,-1,-4.1))
    normal=V((s*.52,-.85,.13)).normalized()
    x=V((s*.85,.52,0)).normalized()
    up=x.cross(normal)*-s
    if cute:return eye_socket(s,r,center,x,up,normal)
    def ring(width,height,depth):
        vs=[]
        for k in range(10):
            a=(k-1)*pi/5
            vs.append(vertex(center+normal*depth+x*(width*sin(a))+up*(height*cos(a))))
        return vs
    for k,v in enumerate(r):
        a=(k-1)*pi/5
        radial=x*sin(a)+up*cos(a)
        projected=(v.co-center).dot(radial)
        v.co=v.co.lerp(center+radial*max(projected,16)+normal*min(2,(v.co-center).dot(normal)),.72)
    for width,height,depth,color in [(11.9,11.3,-.8,'jaw'),(8.8,8.2,0,'ash'),
                                     (7.4,7.3,3.1,'eye'),(4.5,4.8,4.6,'glass')]:
        cur=ring(width,height,depth)
        bridge(r,cur,color)
        r=cur
    p=center+normal*4.7+up*1.85-x*(s*1.67)
    # Cut the catchlight into the iris so it cannot detach or flicker.
    q=[vertex(p+up*a+x*b) for a,b in [(2.0,-1.45),(1.65,1.75),(-1.55,2.1),(-1.8,-1.35)]]
    face(q,'glint')
    for k,(start,end) in enumerate(zip([0,2,5,8],[2,5,8,10])):
        face([q[k]]+[r[j%10] for j in range(start,end+1)]+[q[(k+1)%4]],'glass' if k==0 else 'eye')


def tucked_ear(s,border):
    """The leading and lower helix sit behind a raised fold of the coat.
    Build from the eight skull vertices inward. Local u points toward the
    back of the head. The lip of the fold overhangs the base of the ear."""
    hull=[(71,-256,211),(74,-227,217),(71,-206,210),(82,-200,190),
          (87,-203,172),(90,-225,169),(87,-250,171),(77.5,-261,189)]
    for p,(x,y,z) in zip(border,hull):
        p.co=(s*x,y,z)
    size=16
    # Radius along the skull, vertical radius, extra height of the rim, tile radius
    rings=[(20,19,0,None),(17.1,16.3,.6,None),(14.1,14,1.4,None),
           (12.8,12.6,1.1,None),(12.5,12,0,1),
           (11.9,11.8,3.4,.946),(11.3,11.2,5.4,.885),
           (10.2,10.1,6.1,.80),(8.2,8,5.6,.693),(6.7,6.6,4.2,.55),
           (5.2,5.2,2.7,.414),(3.5,3.55,1.85,.275),(1.8,1.8,1.58,.145)]
    uv_map={}
    def bowl(points):
        f=B.faces.new(points)
        f[inset]=1
        for loop in f.loops:loop[uv].uv=uv_map[loop.vert]
    prev=border
    for i,(w,h,d,t) in enumerate(rings):
        ring=[]
        for j in range(size):
            a=(j-2)*2*pi/size
            u,v=sin(a),cos(a)
            # Carry the broad plane of the cheek in front of the ear base.
            cover=max(0,min(1,.46-.85*u-1.05*v))
            cover=cover**2*(3-2*cover)
            if i<5:
                overlap=cover**2*[0,1.2,6.2,4.55,2.4][i]
                relief=d+cover*[2.2,3.1,5.2,4.45,0][i]
            else:
                overlap=w*.295*cover
                relief=d*1.93*(1-.91*cover)*(1+.16*v)
            if pearl:relief*=.70
            z=(h-overlap)*v+max(0,relief)*.23
            y=(w-overlap)*u*(1+.062*v)+v*1.5
            x=80.75+.19*y-.225*z+relief-.0025*y*y-.002*z*z
            if pearl:
                # Curve the helix over its base so the ear reads as a
                # small crescent, even when looking along the ear bowl.
                x-=.145*y*max(0,min(1,(i-1)/3))
                x-=.011*z*z
            p=vertex((s*x,-230.2+y-relief*.605,193.6+z))
            ring.append(p)
            if t is not None:uv_map[p]=((504+153*t*u)/2048,(768+153*t*v)/1024)
        if i==0:
            for k,b in enumerate(prev):
                face([prev[k-1],b,ring[2*k-1]],'ivory')
                face([b,ring[2*k-1],ring[2*k]],'ivory')
                face([prev[k-1],ring[2*k-2],ring[2*k-1]],'ivory')
        elif i<=4:bridge(prev,ring,'ivory' if i<4 else 'jaw')
        else:
            for k,p in enumerate(ring):bowl([prev[k-1],prev[k],p,ring[k-1]])
        prev=ring
    hub=vertex((s*82.65,-231.4,194.6))
    uv_map[hub]=(504/2048,768/1024)
    for k,p in enumerate(prev):bowl([prev[k-1],p,hub])

def ear(s,r):
    if cute:return tucked_ear(s,r)
    center=shape(V((69,-223,197)))
    center.x*=s
    n=V((.84*s,-.54,.14)).normalized()
    side=V((.54*s,.84,0))
    up=side.cross(n)*-s
    for w,h,d,key in [(11,15,4,'jaw'),(13,14,11,'ear'),(10,11,12,'cup'),(6,7,5,'ear')]:
        vs=[]
        for k in range(8):
            a=(k-1)*pi/4
            vs.append(vertex(center+n*d+side*(w*sin(a))+up*(h*cos(a))))
        bridge(r,vs,key)
        r=vs
    face(r,'inner')

def nose(r):
    scale=.86 if cute else 1
    # Wing, bridge, nostril and philtrum share the muzzle's outer ring.
    vs=[]
    for k in range(24):
        j=min(k,24-k)
        x,y,z=[(0,322,189),(7,323,186),(14,323,183),(18,323,178),(20,322,174),
               (22,322,169),(21,322,165),(19,322,162),(16,322,160),
               (12,322,158),(8,322,156),(4,321,154),(0,320,152)][j]
        vs.append(vertex((x*scale*(1 if k<12 else -1),-y,170+(z-170)*scale)))
    bridge(r,vs,'ivory')
    middle=vertex((0,-332.7,168))
    chin=vertex((0,-328,158))
    for s in [-1,1]:
        bridgept=vertex((s*12*scale,-329,172))
        wing=vertex((s*14*scale,-327,164))
        pit=vertex((s*9*scale,-329,161))
        for k in range(12):
            apex=bridgept if k<5 else wing if k<8 else pit if k<11 else chin
            face([vs[s*k],vs[(s*(k+1))%24],apex], 'nose' if k<5 else 'noseTip' if k<8 or k>=11 else 'nostril')
        face([vs[0],bridgept,middle],'nose')
        face([bridgept,vs[s*5],wing,middle],'noseTip')
        face([wing,vs[s*8],pit],'nostril')
        face([wing,pit,middle],'noseTip')
        face([pit,vs[s*11],chin,middle],'noseTip')

def limb_names(s,front):
    tag=('_dupli_001' if front else '')+('.l' if s>0 else '.r')
    return [n+tag for n in ('c_thigh_b','thigh_stretch','leg_stretch','foot','toes_01')]

def arm(s,rootloop):
    names=limb_names(s,True)
    if land:return design.standing_limb(s,True,rootloop,vertex,bridge,face,influences,names)
    # From the armpit to the palm, transport the lateral ridge at index 2
    # toward the outside of the hand. Index 6 starts at the rear seam.
    prev=rootloop
    sleeve=[]
    def join(points,t,key):
        nonlocal prev
        cur=[vertex(p,influences(names,t)) for p in points]
        bridge(prev,cur,key)
        sleeve.append(cur)
        prev=cur
    for x,y,z,u,v,angle,t in design.longer_arm() if shore else [
        (62,-127,111,32,39,25,.17),(62,-130,99,30,34,18,.51),
        (57,-131,85,27,30,-4,.92),(50,-129,73,24,26,-27,1.33),
        (40,-130,66,22,22,-39,1.7),(33,-135,65,20,19,-38,1.97)]:
        ax=math.radians(angle)
        pts=[]
        for j in range(16):
            a=(j-2)*pi/8
            lateral=V((cos(ax),0,sin(ax)))
            across=V((0,1,0))
            k=max(0,(t-.65)/1.32)
            # As the elbow folds, keep the palm normal on the outside.
            axis=V((.45*k,.86*k,.2)).normalized()
            base=lateral.cross(across).lerp(axis,k*k).normalized()
            lateral=lateral.lerp(V((.89,-.44,-.1)),k**1.5)
            across=base.cross(lateral).normalized()
            lateral=across.cross(base)
            p=V((x,y,z))+lateral*u*cos(a)+across*v*sin(a)
            p.x*=s
            pts.append(p)
        join(pts,t,'cocoa' if t<1 else 'choc')
    bone=rig.data.bones[names[3]]
    origin=rig.matrix_world@bone.head_local*1000
    d=(rig.matrix_world.to_3x3()@(bone.tail_local-bone.head_local)).normalized()
    n=V((s,0,0))
    n=(n-n.dot(d)*d).normalized()
    side=n.cross(d)*s
    # The palm is broad and flattened. Four low ridges share a single edge
    # loop so the fingers never separate during the sweep.
    for t,width,half,w in [(-4,21,15,2.34),(6,23,14,2.9),(18,25,14,3.12),
                           (29,25,11,3.57),(39,23,8,3.96),(44,21,3.6,4)]:
        if shore:
            width*=1.09
            half*=1.26 if w<3.5 else 1.13
            t*=1.10
            if w==2.34:w=2.53
        pts=[]
        for j in range(16):
            a=(j-2)*pi/8
            k=min(1,max(0,(t-12)/28))
            lateral=sin(a)*width
            offset=cos(a)*half
            depth=t-4*k*abs(sin(a))
            if t>=18:
                lateral=np.interp(sin(a),[-1,-.924,-.707,-.383,0,.383,.707,.924,1],np.linspace(-1,1,9))*width
                if j%2==0:
                    depth-=5*k
                    offset*=1-.27*k
            # Keep the palm nearly parallel to the toe bone. Unity estimates
            # its normal by PCA over the skinned points in TryFootPlane.
            p=origin + side*lateral + n*(offset+8+max(0,t)*.04)+d*depth
            pts.append(p)
        join(pts,w,'umber' if w<3.4 else 'paw')
    if shore:
        for i,row in enumerate([rootloop]+sleeve):
            for j,v in enumerate(row):v[ring_id]=s*(1+16*i+j)
    cap_toes(prev,6)
    if shore:
        for _ in range(2):
            soften([v for row in sleeve[3:9] for v in row],.49)
    for _ in range(5):
        soften([v for row in sleeve[:7] for v in row if abs(v.co.x)<47 and v.co.z>67],.60)

def cap_toes(loop,start):
    for i in range(8):
        indices=[start+i,start+i+1,start-i-1,start-i]
        face(list(dict.fromkeys(loop[j%16] for j in indices)),'pad')

def leg(s,rootloop):
    names=limb_names(s,False)
    if land:return design.standing_limb(s,False,rootloop,vertex,bridge,face,influences,names)
    prev=rootloop
    krow=0
    for j,v in enumerate(prev): v[hind_id]=s*(j+1)
    for x,y,z,w,h,tilt,t in design.flipper() if shore else [
        (70,83,98,36,40,13,.14),(69,89,84,34,37,22,.48),
        (64,100,78,33,32,41,.86),(61,115,74,27,25,62,1.10),
        (59,129,77,22,20,71,1.48),(60,142,76,20,15,78,2.0),
        (61,155,74,21,13,81,2.7),(62,171,72,27,11,83,3.28),
        (63,189,70,33,10,85,3.9),(64,201,69,35,7,85,4),(65,211,69,34,3,85,4)]:
        cur=[]
        rot=math.radians(tilt)
        for j in range(16):
            a=(j-2)*pi/8
            span=cos(a)
            if y>=171:span=np.interp(span,[-1,-.924,-.707,-.383,0,.383,.707,.924,1],np.linspace(-1,1,9))
            k=min(1,max(0,(y-171)/61 if shore else (y-170)/41))
            u=w*span
            v=h*sin(a)*(1-.43*k if j%2==0 else 1)
            notch=(9 if j%2==0 else 0)+6*abs(span)-span*4
            if shore:
                # Hind toes flare from the heel with a long outer edge.
                notch=10*(j%2==0)+4*abs(span)-8*span
                if y>=171:v*=1.08 if j%2 else .84
            p=(s*(x+u),y+v*cos(rot)-notch*k*k,z+v*sin(rot))
            cur.append(vertex(p,influences(names,t)))
        krow+=1
        for j,v in enumerate(cur): v[hind_id]=s*(16*krow+j+1)
        if shore and krow<=6:
            # Leave a channel for a folded stifle where the calf approaches
            # the back of the thigh. Keep the outer ridge broad and round.
            for j in range(3,10):
                fold=sin((j-2)*pi/8)**2
                cur[j].co.z-=fold*[0,1,6,9,8,4,1][krow]
                cur[j].co.y-=fold*[0,1,4,5,1,-2,-1][krow]
        bridge(prev,cur,'cocoa' if t<1 else 'choc' if t<2.6 else 'paw' if t<3.5 else
               (lambda j:'pad' if j in (4,6,8,12,14,0) else 'paw') if shore else 'pad')
        prev=cur
    cap_toes(prev,2)

def soften(vs,alpha):
    coords=[]
    for v in vs:
        adj=[e.other_vert(v).co for e in v.link_edges]
        coords.append(v.co.lerp(sum(adj,V())/len(adj),alpha))
    for v,p in zip(vs,coords):v.co=p

def soften_normals(mesh):
    # Keep broad planes across the silhouette. Narrow bevels on the
    # eyes and ears receive a little extra interpolation at their corners.
    for f in mesh.polygons:f.use_smooth=True
    mesh.update()
    surface=model.cheek_normals(obj) if pearl else None
    if satin:
        coat_shader.normals(obj,surface)
        return
    inset_data=mesh.attributes['inset'].data
    normals=[]
    for f in mesh.polygons:
        blend=.25 if inset_data[f.index].value else .095
        if (obj.matrix_world@f.center).y<-.32:blend=.015
        if shore:blend=(.84 if detail else .13) if inset_data[f.index].value else .015
        if shore and not inset_data[f.index].value:
            x,y,z=(obj.matrix_world@f.center)*1000
            if -178<y<211 and z<131 and abs(x)>14:blend=.27
        for idx in f.vertices:
            mix=blend
            if pearl:
                pos=obj.matrix_world@mesh.vertices[idx].co
                mix+=(1-mix)*model.ease(-.151,-.21,pos.y)
            normals.append(f.normal.lerp(surface[idx] if pearl else mesh.vertices[idx].normal,mix).normalized())
    mesh.normals_split_custom_set(normals)

def construct():
    if shore:design.rest_rig(rig,limb_names,land)
    eye_rect=(2,4,2,5)
    ear_rect=(5,7,4,6)
    shoulder=(9,13,6,10)
    hip=(17,21,6,10)
    holes=(eye_rect,ear_rect,shoulder,hip)
    refine=set()
    mid={}
    grids={}
    chin_seam={}
    for s in (1,-1):
        g={}
        grids[s]=g
        for i in range(len(front)+len(sections)):
            for j in range(13):
                if any(a<i<b and c<j<d for a,b,c,d in holes):continue
                if j in (0,12) and s<0:
                    g[i,j]=mid[i,j]
                    continue
                p,t=gridpoint(i,j)
                p=shape(p)
                if cute and 4<=i<=7 and 6<=j<=10:
                    p.x+=(.10 if pearl else 1)*[4.6,6.9,5.4,2.8][i-4]*[.93,1,.76,.53,.16][j-6]
                if shore and 1<=i<=3 and j>=6:
                    p=design.muzzle(i,j)
                p.x*=s
                weights=influences(chain,t)
                if i>=5:
                    for rect,isfore in [(shoulder,True),(hip,False)]:
                        a,b,c,d=rect
                        if a<=i<=b and c<=j<=d:
                            amount=.38 if j in (c,d) else .45
                            weights={k:w*(1-amount) for k,w in weights.items()}
                            weights[limb_names(s,isfore)[0]]=amount
                g[i,j]=vertex(p,weights)
                if j in (0,12):mid[i,j]=g[i,j]
        for i in range(len(front)+len(sections)-1):
            for j in range(12):
                if shore and i==1 and j>=7:continue
                if shore and 8<=i<22 and j<6:continue
                if any(a<=i<b and c<=j<d for a,b,c,d in holes):continue
                vs=[g[i,j],g[i+1,j],g[i+1,j+1],g[i,j+1]]
                if not cute and i==2 and j==11:
                    face([vs[0],vs[2],vs[3]],'lip')
                    face([vs[0],vs[1],vs[2]],'jaw')
                else:
                    f=face(vs,coat(i,j))
                    if cute and ((3<=i<=7 and j<3) or (4<=i<=7 and j>=3) or (i==3 and j>=6)):
                        if not shore or i>=5 or j>=6:refine.update(f.edges)
        if shore:
            design.panels(g,face,coat)
            design.lips(s,g,vertex,face,chin_seam,detail)
        orbit(s,rim(g,eye_rect))
        ear(s,rim(g,ear_rect))
        if cute:
            # Spread the transition from the outer canthus to the ear.
            temple=[g[i,j] for i,j in [(4,2),(4,3),(4,4),(4,5),(4,6),
                    (5,3),(5,4),(5,5),(5,6),(6,4),(7,4)]]
            for _ in range(2):soften(temple,.43)
            if shore:
                collar=[g[i,j] for i in range(5,9) for j in range(7,12)]
                for _ in range(2):soften(collar,.44)
        arm(s,rim(g,shoulder))
        leg(s,rim(g,hip))
        for area in [shoulder,hip]:
            edge=rim(g,area)
            nearby=set(e.other_vert(v) for v in edge for e in v.link_edges)
            for _ in range(3):soften(edge,.52)
            soften(nearby,.32)
        if not cute:
            for j in range(5):
                whisker(s,(32-j*3,-312,161-j*4),(65-j*5,-319,156-j*7),
                        (90-j*10,-327,140-j*10))
    def ring(i):
        return [grids[1][i,j] for j in range(13)]+[grids[-1][i,j] for j in range(11,0,-1)]
    if shore:design.sculpted_nose(ring(0),vertex,face,uv,inset,B,detail)
    elif cute:round_nose(ring(0))
    else:nose(ring(0))
    face(ring(len(front)+len(sections)-1),'choc')
    if shore:
        bmesh.ops.delete(B,geom=[v for v in B.verts if not v.link_edges],context='VERTS')
        if not detail:design.vibrissae(B,whisker)
    if cute:
        bmesh.ops.subdivide_edges(B,edges=[e for e in B.edges if e in refine],
                                  cuts=1,use_grid_fill=True,smooth=.08 if shore else .49)
    if pearl:model.sculpt(B,inset,uv,list(swatches).index("lip"))
    assert all(e.is_manifold for e in B.edges)
    if shore:design.envelopes(B,skin,bones,limb_names)
    if shore and not land:design.hock(B,hind_id,skin,bones["root.x"])
    bmesh.ops.triangulate(B,faces=B.faces[:])
    mapped=coat_shader.map_coat(B,uv,inset,swatches,portrait_tile) if satin else set()
    # Vary the value slightly from facet to facet while keeping the
    # chart on the muzzle continuous. Use a mirrored, deterministic seed.
    for f in B.faces:
        u,v=f.loops[0][uv].uv
        if f[inset]==1 or f in mapped:continue
        tile=int(u*16)+8*int(v*4)
        if cute and (u>=.5 or portrait_tile(tile,f)):
            for loop in f.loops:
                x,y,z=loop.vert.co
                q=abs(x)+.48*max(0,y+306)*min(1,abs(x)/37)
                if pearl:q,z=model.chart(x,y,z)
                assert 0<=q<154 and 80<z<269,(x,y,z,q)
                loop[uv].uv=((1048+6.45*q)/2048,5.4*(z-80)/1024)
            continue
        x,y,z=f.calc_center_median()
        tone=int(4*(abs(17*abs(x)+.55*y+.71*z)%1))
        if min(u,v)<0:raise ValueError((u,v))
        if satin or tile in (16,17,18,19,20,21,22,24):tone=2
        for l in f.loops:l[uv].uv.y=(int(v*4)*4+tone+.5)/(32 if cute else 16)
    if shore:
        for v in B.verts:
            if v.co.y<-125 and any(g in v[skin] for g in (bones[n] for n in chain[:3])):
                v.co=design.head_point(v.co,land,detail)
    if pearl and not land:model.throat(B,skin,[bones[n] for n in chain[:4]])
    bmesh.ops.recalc_face_normals(B,faces=B.faces[:])
    B.normal_update()
    if '--audit' in sys.argv:
        from mathutils.bvhtree import BVHTree
        B.faces.ensure_lookup_table()
        tree=BVHTree.FromBMesh(B)
        hit=[(a,b) for a,b in tree.overlap(tree) if a<b and not set(B.faces[a].verts).intersection(B.faces[b].verts)]
        if not detail:
            def is_hair(f):
                u,v=f.loops[0][uv].uv
                return u==.03125 and v>=(.375 if shore else .75)
            # Only a whisker intersecting the face at its inserted root is intentional.
            hit=[(a,b) for a,b in hit if is_hair(B.faces[a])==is_hair(B.faces[b])]
        print('Overlaps excluding whisker roots',len(hit))
        for a,b in hit:
            print('at',*(tuple(round(c) for c in B.faces[i].calc_center_median()) for i in (a,b)))
        if cute:assert not hit, 'Self-intersection in the round otter'
    print(label,'verts',len(B.verts),'triangles',len(B.faces),'boundary',sum(e.is_boundary for e in B.edges))
    assert all(0<=coord<=1 for f in B.faces for l in f.loops for coord in l[uv].uv)
    assert all(1<=len(v[skin])<=4 and abs(sum(v[skin].values())-1)<.0001 for v in B.verts)
    B.transform(obj.matrix_world.inverted()@Matrix.Scale(.001,4))
    if shore and not land:
        B.verts.index_update()
        ids={v[ring_id]:v.index for v in B.verts if v[ring_id]}
        rings={s:np.array([ids[s*i] for i in range(1,209)]).reshape(13,16) for s in (1,-1)}

    if land or not shore:
        B.verts.layers.int.remove(ring_id)
        B.verts.layers.int.remove(hind_id)
    B.to_mesh(obj.data)
    B.free()
    obj.data.update()
    if cute:
        assert 5000<=len(obj.data.polygons)<=8000
        soften_normals(obj.data)
    obj.data.attributes.remove(obj.data.attributes['inset'])
    if shore and not land:
        from chest_fold import add_folds
        from hind_skin import sculpt
        add_folds(obj,rings)
        sculpt(obj)
    make_atlas()
    bpy.context.view_layer.update()

def prepare_view():
    # The original rig uses centimetres. Frame the otter, not the scene grid.
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active=obj
    n=V((.91,-.82,.18)).normalized()
    x=V((0,0,1)).cross(n).normalized()
    for area in bpy.context.screen.areas:
        if area.type!='VIEW_3D':continue
        view=area.spaces.active
        view.shading.type='SOLID'
        view.shading.color_type='TEXTURE'
        view.shading.light='STUDIO'
        view.shading.studio_light='paint.sl'
        view.shading.show_specular_highlight=False
        view.shading.background_type='VIEWPORT'
        view.shading.background_color=(.16,.27,.3)
        view.overlay.show_overlays=False
        view.lens=50
        view.clip_start=.001
        view.region_3d.view_perspective='ORTHO'
        view.region_3d.view_rotation=Matrix((x,n.cross(x),n)).transposed().to_quaternion()
        view.region_3d.view_location=(0,-.055,.146)
        view.region_3d.view_distance=.47

def publish():
    prepare_view()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(source/(stem+'.blend')),relative_remap=False)
    bpy.ops.export_scene.fbx(filepath=str(assets/(stem+'.fbx')),
        use_selection=False,apply_unit_scale=True,global_scale=1.0,apply_scale_options='FBX_SCALE_NONE',
        axis_forward='-Z',axis_up='Y',bake_space_transform=False,object_types={'ARMATURE','MESH'},
        use_mesh_modifiers=False,mesh_smooth_type='FACE',add_leaf_bones=False,primary_bone_axis='Y',
        secondary_bone_axis='X',use_armature_deform_only=False,armature_nodetype='NULL',bake_anim=False,
        path_mode='STRIP')

construct()
if land or '--draft' in sys.argv:
    prepare_view()
    bpy.context.preferences.filepaths.save_version=0
    img=next(n for n in obj.data.materials[0].node_tree.nodes if n.type=='TEX_IMAGE').image
    img.pack()
    img.filepath_raw=str(out/(label+'_basecolor.png'))
    bpy.ops.wm.save_as_mainfile(filepath=str(out/(label+'.blend')))
elif '--publish' in sys.argv:publish()


if '--preview' in sys.argv:
    ROOT=root
    OUT=out
    prefix=label
    folderPrefix=sys.argv[sys.argv.index('--preview')+1]
    import runpy
    render=runpy.run_path(str(root/'Tools/Blender/otter_poses.py'),init_globals={
        k:globals()[k] for k in ['V','Matrix','np','bpy','obj','rig','scene','prefix','folderPrefix','OUT','ROOT']
    })['render']
    if land:
        render('raised',None,(0,-1,.04),(0,0,1),.36,(0,-.16,.148),(680,650))
        render('flank',None,(1,0,0),(0,0,1),.73,(0,0,.151),(1050,562))
    else:
        render('front',None,(0,-1,-.04),(0,0,1),.285,(0,-.218,.139),(670,610))
        render('side',None,(1,-.06,.065),(0,0,1),.7,res=(950,460))
        render('angle',None,(.68,-1,.12),(0,0,1),.38,(0,-.22,.156),(750,550))
    if not land and folderPrefix!='bind':
        render('float',('Idle',75),(1,.86,.62),(0,0,1),.72,res=(910,570))
        render('idle',('Idle',75),(0,.10,1),(0,-1,0),.67)
        render('stroke',('PawSweeps',180),(1,-.25,.35),(0,0,1),.69,res=(820,480))
        for num in (100,300):
            render('arms'+str(num),('PawSweeps',num),(0,.24,-1),(0,-1,0),.43,res=(500,420))

