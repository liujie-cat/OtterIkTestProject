"""Luma's continuous facial surface. Sculpt in millimetres before the head tilt."""
import bmesh
from math import exp
from mathutils import Vector as V
import numpy as np

def ease(lo,hi,x):
    u=min(1.,max(0.,(x-lo)/(hi-lo)))
    return u*u*(3-2*u)

def sculpt(B,inset,uv,lip):
    # Subdivide just the large exterior spans. Leave the sockets, nose,
    # corrective shapes and weighted loops of the neck in place.
    def feature(f):
        return f[inset] or int(f.loops[0][uv].uv.x*16)+8*int(f.loops[0][uv].uv.y*4)==lip
    def edge_ok(e):
        p,q=e.verts
        limit=12.4
        mid=(p.co+q.co)*.5
        if mid.y<-305 and 128<mid.z<167 and abs(mid.x)<46:limit=6.35
        if max(p.co.y,q.co.y)>-193 or e.calc_length()<limit:return False
        return not any(feature(f) for f in e.link_faces)
    # Roll the closed smile into the cheek and taper it at either end.
    # Add samples along the two edges of the opening, never across it.
    def lip_face(f):
        return not f[inset] and int(f.loops[0][uv].uv.x*16)+8*int(f.loops[0][uv].uv.y*4)==lip
    lip_edges=[e for e in B.edges if abs(e.verts[0].co.x-e.verts[1].co.x)>5 and any(lip_face(f) for f in e.link_faces)]
    bmesh.ops.subdivide_edges(B,edges=lip_edges,cuts=3,use_grid_fill=True,smooth=0)
    for v in B.verts:
        if not any(lip_face(f) for f in v.link_faces):continue
        x=abs(v.co.x)
        top=v.co.z>np.interp(x,[0,8,17,26],[140.76,137.42,137.,140.])
        t=x/26
        arc=140.6-4.1*(4*t*(1-t))+1.3*t*t
        width=(.89+.23*exp(-t*t*9))*(1-.90*t**3)
        v.co.z=arc+(.8 if top else -1.12)*width
        v.co.y=-324+4*t*t+(.85 if not top else 0.)
    edges=[e for e in B.edges if edge_ok(e)]
    bmesh.ops.subdivide_edges(B,edges=edges,cuts=1,use_grid_fill=True,smooth=0)
    region=[]
    for v in B.verts:
        x,y,z=v.co
        if y>-165 or any(feature(f) for f in v.link_faces):continue
        # Taper the zygomatic arch. Give the cheek a single turn into
        # the mandible, preserving the creases of the mouth and the ear.
        side=exp(-((y+279)/32)**2-((z-155)/29)**2)
        v.co.x*=1-.069*side
        k=ease(-165,-215,y)
        if z<151 and y<-306 and abs(x)<40:
            k*=.30+.60*ease(0,10,abs(z-139))
        elif -336<y<-317 and z<190:
            k*=.44
        if abs(x)>65 and -258<y<-200 and 170<z<216:k*=.27
        if x==0 and y<-310 and z<163:k*=.32
        if y<-314 and 138<z<161 and abs(x)<38:
            lift=exp(-((abs(x)-17)/16)**2-((z-149)/8)**2)
            v.co.y-=1.45*lift
            v.co.y+=2.65*ease(-325,-333,y)*ease(148,141,z)
        region.append((v,k,abs(x)<.001))
    # Inverse distance weights keep the two lips apart across the
    # narrow groove, and preserve the denser lid loops around the eyes.
    for rate in (.62,.57,.51,.48,.42,.36):
        moves=[]
        for v,k,seam in region:
            centre=V()
            mass=0.
            for e in v.link_edges:
                adj=e.other_vert(v).co
                wt=1/max(.08,(adj-v.co).length)
                centre+=wt*adj
                mass+=wt
            point=v.co.lerp(centre/mass,rate*k)
            if seam:point.x=0
            moves.append((v,point))
        for v,p in moves:v.co=p

def throat(B,skin,neck):
    # Distribute the turn from the underside of the jaw to the breast.
    # Keep the upper skull and foreleg chain independent of this falloff.
    for v in B.verts:
        x,y,z=v.co
        if not (-278<y<-153 and z<177):continue
        w=v[skin]
        if not set(w.keys()).issubset(neck):continue
        k=.86*np.interp(y,[-278,-231,-194,-153],[0,1,1,0])*np.interp(z,[134,177],[1,0])
        t=np.clip((y+255)/74,0,1.9)
        for i,b in enumerate(neck):
            a=w.get(b,0)*(1-k)+k*max(0,1-abs(t-i))
            if a>0:w[b]=a

def cheek_normals(obj):
    """Filter narrow lighting ridges without smoothing across feature rims."""
    mesh=obj.data
    points=np.array([tuple(obj.matrix_world@v.co) for v in mesh.vertices])*1000
    vectors=np.array([tuple(v.normal) for v in mesh.vertices])
    edges=np.array([tuple(e.vertices) for e in mesh.edges])
    protected=np.zeros(len(points),dtype=bool)
    for f,tag in zip(mesh.polygons,mesh.attributes['inset'].data):
        if tag.value:protected[list(f.vertices)]=True
    x,y,z=points.T
    area=(y<-162)&~protected
    a,b=edges[area[edges].all(1)].T
    a,b=np.r_[a,b],np.r_[b,a]
    weight=np.exp(-np.square(points[a]-points[b]).sum(1)/(2*14**2))
    # Soften the cheek and the chin. Retain the lip roll in profile.
    amount=np.interp(y,[-339,-307,-217,-162],[.3,.74,.74,0])
    amount[(np.abs(x)<35)&(y<-312)&(z<153)]*=.45
    for _ in range(4):
        factor=weight*np.clip((vectors[a]*vectors[b]).sum(1),0,1)
        avg=np.zeros_like(vectors)
        np.add.at(avg,a,factor[:,None]*vectors[b])
        mag=np.linalg.norm(avg,axis=1)
        amt=np.where(mag>1.e-6,amount,0.)[:,None]
        vectors=(1-amt)*vectors+amt*avg/np.maximum(mag[:,None],1.e-6)
        vectors/=np.maximum(np.linalg.norm(vectors,axis=1)[:,None],1.e-6)
    return [V(n) for n in vectors]

def chart(x,y,z):
    q=abs(x)+.48*max(0,y+306)*min(1,abs(x)/37)
    return min(153,q),max(83,min(z,266))

def tint(oval,ink):
    # Milky crown, light catching the upper lip, warm shadows around
    # the cornea. One chart spans both the cheek and the upper muzzle.
    ink(.74*oval(120,187,78,76),'DACFBE')
    ink(.62*oval(34,109,93,24),'DCCDBC')
    ink(.41*oval(57,171,40,31),'EFD3B5')
    ink(.85*oval(54,187,18,15),'AD8569')
    ink(.38*oval(55,194,22,12),'BC987C')
    ink(1.05*oval(16,155,30,21),'FFFBEB')
    ink(.40*oval(17,135,22,5),'D4AF92')
    ink(.40*oval(0,150,2.6,6),'AE8770')

