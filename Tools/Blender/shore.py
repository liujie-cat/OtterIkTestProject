"""Sculpt parameters in millimetres for the two shore otters.
The swimming rig rests with the hands in and the webs trailing. The optional
land study rests on four pads with the hocks forward of the tail.
"""
import bpy
from mathutils import Vector as V
from math import pi, sin, cos, radians
import numpy as np

def trunk(rows,land):
    # Arc spacing controls the planes from the nape over the ribs and loins.
    body=[
      (-241,74,115,242),(-220,76,116,244),(-202,75,110,240),
      (-184,75,100,231),(-167,79,88,224),(-148,83,80,220),
      (-125,86,73,217),(-103,87,68,215),(-83,88,65,213),
      (-53,91,62,222),(-19,96,60,233),(14,100,58,242),
      (43,104,57,246),(67,105,58,245),(88,104,61,241),
      (108,99,67,233),(127,87,76,221),(143,68,91,201),
      (158,45,110,182),(179,33,123,165),(201,30,125,159),
      (227,28,126,154),(252,26,127,152),(275,23,129,151),
      (295,17,132,151),(304,6,139,146)]
    if land:
        body[3:7]=[(-184,76,98,230),(-167,80,85,225),(-148,85,74,222),(-125,87,72,219)]
        body[16:]=[(118,91,63,219),(133,76,71,201),(147,58,70,175),
                   (162,43,54,139),(180,36,36,104),(201,32,20,77),
                   (228,28,8,55),(255,24,2,43),(280,17,0,33),(299,7,3,22)]
    return [(*p,row[-1]) for p,row in zip(body,rows,strict=True)]

def head_point(p,land,detail):
    # Keep the skull as one volume, with a separate, much shorter bend on
    # the underside where the throat joins the sternum.
    x,y,z=p
    k=np.interp(y,[-304,-250,-222,-201,-183,-165,-146,-125],[1,1,1,.96,.76,.39,.1,0])
    crown=np.clip((z-212)/24,0,1)*np.clip((-y-148)/38,0,1)
    cap=254-.00565*x*x-.00645*(y+232)**2
    z+=crown*(cap-z)
    chin=np.clip((150-z)/27,0,1)*np.clip((-y-174)/28,0,1)*np.clip((y+304)/24,0,1)
    z+=.60*chin*(112+.005*x*x+.001*(y+235)**2-z)
    pad=np.exp(-((abs(x)-19)/14)**2-((z-153)/13)**2-((y+324)/15)**2)
    taper=np.interp(y,[-340,-312,-285,-251,-221,-200,-180],[.18,.4,.78,1,.91,.54,.25])
    sy=.055 if detail else .099
    x*=1-sy*k*taper+.077*np.exp(-((y+284)/32)**2-((z-152)/20)**2)
    z-=k*(z-171)*sy
    z-=pad*.45
    if land:
        # Higher crown, full occiput behind the ear, broad soft slope
        # into the shoulders. Tilt the face up slightly around the ear.
        throat=np.interp(y,[-310,-280,-249,-220,-195,-170,-135],[0,0,5,24,35,20,0])
        blend=np.interp(z,[114,145,184],[1,.76,0])
        z+=k*(48-.06*(y+230))-throat*blend
    else:
        z+=k*8
    rear=np.interp(y,[-265,-231,-212,-196,-181,-163,-144],[0,0,5,11,12,3,0])
    raised=np.clip((p.z-167)/55,0,1)
    if land:
        z+=rear*raised*.22-3*k
        y+=k*19
    return (x,y-11*k-1.7*pad+rear*raised,z)

def muzzle(i,j):
    # From the outside of the nose, roll each pad under to the mouth,
    # across the underlip, then round the jaw back into the cheeks.
    arcs=[
        [(38,322,163),(37,327,153),(33,330,146),(25,334,142),
         (16,335,141),(8,333,143),(0,328,145)],
        [(46,306,162),(44,310,151),(39,311,142),(29,315,134),
         (18,321,129),(9,324,128),(0,325,128)],
        [(55,288,161),(53,289,147),(45,289,136),(35,293,128),
         (23,301,123),(13,306,121),(0,309,121)]]
    x,depth,z=arcs[i-1][j-6]
    return V((x,-depth,z))

def lips(side,g,vertex,face,seam,detail):
    # The lower edges of the two pads turn back into a narrow recess.
    # The far ends of each strip converge on the same cheek vertex.
    prev=[g[1,j] for j in range(7,13)]
    for n,depths in enumerate(((323,326,329,329,328),(318,320,322,323,324),
                               (316,319,321,322,323),(314,318,322,324,325))):
        row=[g[1,7]]
        for j,x in enumerate((34,26,17,8,0)):
            line=([145,140,137,137.5,141] if detail else [145,140,136,137,141])[j]
            z=line+((2.1, .53, -.48, -3.4)[n])*(1 if j==0 else .24+.81*j/4)
            if n==1:z+=.36*j/4
            if n==2:z-=1.0*j/4
            if j==0:x=(33,35,36,37)[n]
            if x or side==1:
                p=vertex((side*x,-depths[j],z))
                if not x:seam[n]=p
            else:p=seam[n]
            row.append(p)
        for j in range(5):
            tone='lip' if n==2 and j>=2 else 'chart'
            face(list(dict.fromkeys([prev[j],row[j],row[j+1],prev[j+1]])),tone)
        prev=row
    for j in range(7,12):
        face([prev[j-7],g[2,j],g[2,j+1],prev[j-6]],'chart')

def envelopes(B,skin,bones,limb_names):
    # Relax weights over the connected surface before the final triangle
    # split. Stop at four deformers to match the Unity skinning budget.
    ids=set()
    twists={}
    for s in (-1,1):
        for front in (True,False):
            names=limb_names(s,front)
            ids.update(bones[n] for n in names[:3])
            if front:
                for n in names[1:3]:
                    twists[bones[n]]=bones[n.replace('stretch','twist')]
    def trim(w):
        keep=sorted(w.items(),key=lambda p:-p[1])[:4]
        total=sum(v for _,v in keep)
        return {k:v/total for k,v in keep if v>.00001}
    region={v for v in B.verts if ids.intersection(v[skin].keys())}
    region.update(e.other_vert(v) for v in tuple(region) for e in v.link_edges)
    for iteration in range(11):
        nxt={}
        for v in region:
            if iteration>=6 and (v.co.y>145 or v.co.y<0):continue
            w=dict(v[skin])
            # Preserve details of the sole and tips of the web.
            alpha=.56 if ids.intersection(w) else .22
            mix={i:(1-alpha)*a for i,a in w.items()}
            for e in v.link_edges:
                for i,a in e.other_vert(v)[skin].items():
                    mix[i]=mix.get(i,0)+alpha*a/len(v.link_edges)
            nxt[v]=trim(mix)
        for v,w in nxt.items():
            v[skin].clear()
            for g,t in w.items():v[skin][g]=t
    for v in B.verts:
        w=dict(v[skin])
        for g,h in twists.items():
            if w.get(g,0)>.28:
                w[h]=.49*w[g]
                w[g]-=w[h]
        v[skin].clear()
        for g,t in trim(w).items():v[skin][g]=t

def cut(a,j,i):
    # Changes of slope are deliberately concentrated on the dorsal ridge,
    # the flank and the underside. Keep the joint rings intact.
    if i<8:return a
    if 9<=i<=13 or 17<=i<=21:
        if j==10:return 10.55*pi/12
        if j==11:return 11.30*pi/12
    arcs=[0,1.17,2.20,3.33,4.05,5.26,6.25,7.2,8.18,9.32,10.12,11.1,12]
    return (arcs[j]+.11*sin(i*2.32+.8*j)*sin(a))*pi/12

def standing_limb(s,front,rootloop,vertex,bridge,face,influences,names):
    # Section centre, half-width, fore/aft radius, pitch, skin station.
    # The last section of each leg turns under into the underside of the paw.
    if front:
        sections=[
            (59,-133,95,33,44,0,.20),(60,-128,79,32,42,0,.59),
            (58,-125,65,30,38,0,1.10),(55,-126,51,27,33,2,1.6),
            (53,-133,35,25,28,-7,2.10),(53,-138,23,24,25,-24,2.59),
            (53,-148,17,26,20,-51,2.86),(53,-161,14,29,14,-78,3.19),
            (53,-176,12,31,12,-90,3.56),(53,-189,10,31,10,-90,3.83),
            (53,-203,6,30,5.8,-90,4)]
    else:
        sections=[
            (81,76,102,39,52,0,.36),(86,70,88,41,57,0,.63),
            (87,70,75,41,54,0,.87),(87,74,63,39,49,0,1.07),
            (86,79,51,35,44,0,1.34),(86,83,39,30,40,0,1.66),
            (86,85,26,25,31,-15,2.00),(85,86,16,25,26,-34,2.29),
            (85,76,13,28,16,-68,2.65),(85,56,12,31,13,-84,3.04),
            (87,34,11,36,11,-90,3.37),(90,9,10,41,10,-90,3.65),
            (93,-11,8,42,8,-90,3.89),(96,-30,5,42,4.9,-90,4)]
    prev=rootloop
    loops=[]
    for i,(x,y,z,w,h,tilt,t) in enumerate(sections):
        row=[]
        flex=radians(tilt)
        k=max(0,(i-len(sections)+4)/3)
        for j in range(16):
            a=(j-2)*pi/8
            u,v=cos(a),sin(a)
            # The inner heel turns less than the sole during the rollover.
            pitch=flex*(.25 if v<0 and -72<tilt<0 else 1)
            spacing=np.interp(u,[-1,-.924,-.707,-.383,0,.383,.707,.924,1],np.linspace(-1,1,9))
            edge=u+(spacing-u)*min(1,k*2)
            valley=(j%2==0 and j not in (2,10))
            notch=((8 if front else 13)*valley+5*abs(u)-(0 if front else 5*u))*k*k
            depth=y+h*cos(pitch)*v+notch
            height=z+h*sin(pitch)*v
            if t>=2.6:
                height=max(0,height)
                if v>0:height=max(0,height-4.9*v)
                if valley and v<0:height*=1-.43*k
            if front and i<5:
                height+=v*max(u,0)*(10,14,11,6,3)[i]
            if not front and i<=4:
                tuck=max(-v,0)*max(0,min(1,.44-1.2*u))
                height-=tuck*(16,14,10,4,1)[i]
                depth+=tuck*(16,13,7,2,0)[i]
                if u>.0 and v<0:depth-=(9,7,4,1,0)[i]*(-v)*u
            if not front and i<5 and u>0:
                # Carry the gluteal plane down from the flank over the
                # outer knee, then taper the calf into the hock.
                edge+=u*(.17,.14,.08,.03,0)[i]
                height-=v*u*(14,19,17,11,6)[i]
            if not front and 6<=i<=10:
                # Two different radii of curvature at the heel and instep.
                # The inner arc runs continuously into the dorsal web.
                dorsal,sole=[((52,29),(116,22)),((60,24),(110,9)),
                             ((59,21),(96,1)),((50,20),(64,0)),
                             ((34,19),(34,0))][i-6]
                d,hz=dorsal if v<0 else sole
                depth=y+(d-y)*abs(v)+notch
                height=z+(hz-z)*abs(v)
            row.append(vertex((s*(x+w*edge),depth,height),influences(names,t)))
        bridge(prev,row,'cocoa' if t<1.4 else 'choc' if t<2.9 else 'paw')
        prev=row
        loops.append(row)
    # Blend into the pelvis without losing the heel. Keep the wrist taper.
    if front:
        band=[v for row in loops[:6] for v in row]
    else:
        band=[row[j] for row in [rootloop,*loops[:5]] for j in (13,14,15,0,1)]
    for _ in range(2 if front else 3):
        targets=[sum((e.other_vert(v).co for e in v.link_edges),V())/len(v.link_edges) for v in band]
        for v,p in zip(band,targets):v.co=v.co.lerp(p,.42 if front else .52)
    for i in range(8):
        ids=[2+i,2+i+1,2-i-1,2-i]
        face(list(dict.fromkeys(prev[j%16] for j in ids)),'pad')


def rest_rig(rig,limb_names,land):
    # The endpoints of the leg chains are fitted to the new wrist and hock.
    # Keep the original bone names, parents, twist axes and controller targets.
    bpy.context.view_layer.objects.active=rig
    rig.hide_set(False)
    bpy.ops.object.mode_set(mode='EDIT')
    b=rig.data.edit_bones
    def fit(names,pts,s):
        pts=[rig.matrix_world.inverted()@(V((s*x,y,z))*.001) for x,y,z in pts]
        for name,a,c in zip(names,pts,pts[1:]):
            bone=b[name]
            bone.head=a
            bone.tail=c
            if name.startswith(('thigh_stretch','leg_stretch')):
                twist=b[name.replace('stretch','twist')]
                twist.head=a
                twist.tail=a.lerp(c,.5)
    for s in (-1,1):
        if land:
            fit(limb_names(s,True),[(28,-118,159),(56,-140,116),(57,-119,70),
                (53,-144,19),(53,-171,11),(53,-191,6)],s)
            fit(limb_names(s,False),[(55,92,144),(79,52,97),(86,94,32),
                (85,75,14),(90,8,10),(96,-30,5)],s)
        else:
            fit(limb_names(s,True),[(27.5,-118.4,158.6),(49,-142,99),(49,-116,78),
                (26,-137,59),(11,-165,52),(7,-178,33)],s)
            fit(limb_names(s,False),[(40,88,144),(61,89,105),(65,130,77),
                (69,156,68),(72,186,65),(76,215,62)],s)
    if land:
        fit(['c_subneck_1.x','neck.x','head.x'],[(0,-113,158),(0,-160,179),(0,-192,221),(0,-286,220)],1)
        fit([f'c_tail_0{i}.x' for i in range(5)],[(0,103,146),(0,161,97),(0,189,63),
            (0,226,32),(0,265,19),(0,299,12)],1)
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.context.view_layer.update()

def longer_arm():
    return [
        (66,-120,111,36,39,24,.15),(66,-121,97,34,36,16,.46),
        (63,-121,82,31,31,-2,.88),(58,-122,68,29,28,-24,1.31),
        (49,-128,60,27,24,-36,1.78),(41,-134,56,26,22,-36,2.18)]

def flipper():
    return [
        (75,84,106,39,45,10,.10),(78,84,90,38,43,18,.32),
        (79,92,76,36,38,34,.64),(78,107,68,32,31,55,1.03),
        (74,125,65,29,25,69,1.47),(71,140,66,26,20,78,2.02),
        (70,156,68,26,17,81,2.71),(71,173,66,32,14,84,3.17),
        (74,191,64,40,12,85,3.61),(77,211,62,44,9,85,3.91),
        (79,232,61,45,4.5,85,4)]

def sculpted_nose(border,vertex,face,uv,inset,mesh,detail):
    # Project the paired nostril recesses into the wings of the nose.
    # A low saddle down the middle separates the two wings on the underside.
    origin=V((0,-333,170))
    for j,p in enumerate(border):
        u,v=sin(j*pi/12),cos(j*pi/12)
        p.co=origin+V((22*u*(1+.13*v),1,18*v))
    coords={}
    def tile(vs):
        f=mesh.faces.new(vs)
        f[inset]=1
        for l in f.loops:l[uv].uv=coords[l.vert]
    sides=48 if detail else 24
    n=14 if detail else 8
    prev=border
    for i in range(n):
        b=(i+.35)*pi/(2*n)
        ring=[]
        for j in range(sides):
            phi=j*2*pi/sides
            u,v=sin(phi),cos(phi)
            a,c=u*cos(b),v*cos(b)
            x=a*(1+.16*v-.142*abs(v))*(19.2 if detail else 20.9)
            z=c*(15.1 if detail else 16.3)*(1-.17*abs(u))
            dx=abs(a)-.55
            dz=c+.292-.47*dx
            q=(dx/.161)**2+(dz/.105)**2
            depth=(13.2 if detail else 14.6)*sin(b)-4.45*np.exp(-q)
            depth+=1.38*np.exp(-((q**.5-1.58)/.6)**2)
            p=vertex(origin+V((x,-depth,z)))
            ring.append(p)
            coords[p]=((840+153*a)/2048,(768+153*c)/1024)
        if i==0:
            for k,p in enumerate(prev):
                key='chart' if k in (11,12,13,14) else 'ivory'
                if sides==24:face([prev[k-1],p,ring[k],ring[k-1]],key)
                else:
                    face([prev[k-1],p,ring[2*k-1]],key)
                    face([prev[k-1],ring[2*k-1],ring[2*k-2]],key)
                    face([p,ring[2*k],ring[2*k-1]],key)
        else:
            for k,p in enumerate(prev):tile([prev[k-1],p,ring[k],ring[k-1]])
        prev=ring
    hub=vertex(origin+V((0,-13.2 if detail else -14.6,0)))
    coords[hub]=(840/2048,768/1024)
    for k,p in enumerate(prev):tile([prev[k-1],p,hub])


def panels(g,face,coat):
    """Broad planes across the back with an unbroken seam at each leg."""
    stations=[8,10,12,14,15,16,18,20,22]
    for lo,hi in zip(stations,stations[1:]):
        for a,b in [(0,2),(2,4),(4,6)]:
            strip=[g[lo,a],g[hi,a]]
            if hi==22:strip.append(g[hi,a+1])
            strip.append(g[hi,b])
            if b==6 and hi-lo==2:strip.append(g[lo+1,b])
            strip.append(g[lo,b])
            if lo==8:strip.append(g[lo,a+1])
            # The collar folds under a head turn. A central pole keeps
            # long diagonals away from the cheek's denser boundary.
            if lo==8 and a==4:
                for j,p in enumerate(strip):
                    face([strip[j-1],p,g[9,5]],coat(lo,a))
            else:
                face(strip,coat(lo,a))

def vibrissae(B,whisker):
    from mathutils.bvhtree import BVHTree
    hull=BVHTree.FromBMesh(B)
    for side in (-1,1):
        for i,(x,z) in enumerate([(43,160),(40,155),(36,151),(32,147),(27,144)]):
            p=hull.ray_cast(V((x,-370,z)),V((0,1,0)))[0]
            assert p is not None
            whisker(side,(x,p.y+2.7,z),(70-5.7*i,p.y-9-i,154-7*i),
                    (91-9*i,p.y-17-1.4*i,141-11.5*i))


def hock(B,hind_id,skin,pelvis):
    # At full recovery the knee travels forward under the belly. Share
    # that motion with the pelvis across the thick proximal part of the leg.
    # Taper back into the animated foot before reaching the swimming web.
    support=(.04,.385,.50,.475,.405,.215,.086,.028)
    for v in B.verts:
        if not v[hind_id]:continue
        station=(abs(v[hind_id])-1)//16
        if station>=len(support):continue
        t=support[station]
        w={g:value*(1-t) for g,value in v[skin].items()}
        w[pelvis]=w.get(pelvis,0)+t
        keep=sorted(w.items(),key=lambda pair:-pair[1])[:4]
        total=sum(value for _,value in keep)
        v[skin].clear()
        for g,value in keep:v[skin][g]=value/total

    # Round the inner thigh where the leg returns to the base of the tail.
    selected=[]
    for v in B.verts:
        if not v[hind_id]:continue
        i,j=divmod(abs(v[hind_id])-1,16)
        if i>4 or not 3<=j<=10:continue
        q=min(1.,(j-2)/2.,(11-j)/2.)
        selected.append((v,q))
    for _ in range(4):
        targets=[]
        for v,q in selected:
            avg=sum((e.other_vert(v).co for e in v.link_edges),V())/len(v.link_edges)
            targets.append((v,v.co.lerp(avg,.57*q)))
        for v,p in targets:v.co=p

    for v,_ in selected:
        i,j=divmod(abs(v[hind_id])-1,16)
        t=max(0,1-abs(j-7.3)/4.3)*[0,.65,1,.68,.27][i]
        v.co+=V((1 if v[hind_id]>0 else -1,-14.5,.5))*t
        # Make room behind the knee for the closing angle at toe-off.
        relief=max(0.,1-abs(j-5.1)/2.25)*[0,.32,1,.83,.24][i]
        v.co+=V((-1 if v[hind_id]>0 else 1,-1.8,-1.4))*relief

