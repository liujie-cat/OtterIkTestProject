"""Bake overlapping fur cards into the second material of the study skin."""
import math
import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.interpolate import poly_3d_calc

# Coat chart pixels at root, backward sweep, arc toward belly, half width,
# exposed height (mm), colour (0 cream, 1 chestnut, 2 umber).
CARDS = [
    ( 11,  83, 51,  11, 15,  6, 0),
    (  6, 109, 48,  15, 17,  8, 0),
    ( 10, 138, 45,  13, 16,  7, 0),
    ( 21, 163, 32,  18, 14,  6, 0),
    (120, 102, 34,  20, 13,  5, 1),
    (159, 134, 39,  21, 16,  6, 1),
    (191, 157, 41, -14, 14,  6, 2),
    (222, 112, 43,  17, 14,  5, 1),
    (254, 125, 40, -11, 13,  7, 1),
    (314, 112, 37, -15, 15,  5, 2),
    (165, 157, 36,  18, 10,  5, 1),
    (224, 156, 36,  11, 13,  6, 1),
    (270, 120, 42,  17, 12,  6, 2),
]

def recover_budget(bm,world):
    # Free two triangles per quad by removing low-error vertices in pairs.
    # Use only the two flanks of the tail, away from the centre and tip.
    by_pos={tuple(round(t,3) for t in world(v)):v for v in bm.verts}
    def mirror(v):
        x,y,z=world(v)
        return by_pos.get(tuple(round(t,3) for t in (-x,y,z)))
    def near(v):
        return {e.other_vert(v) for e in v.link_edges}
    def error(a,b):
        if len(near(a)&near(b))!=2: return math.inf
        delta=b.co-a.co
        worst=0
        for f in a.link_faces:
            if b in f.verts: continue
            p,q=[v.co for v in f.verts if v!=a]
            n=(p-a.co).cross(q-a.co)
            new=(p-b.co).cross(q-b.co)
            if n.normalized().dot(new.normalized())<.975 or new.length<n.length*.3:
                return math.inf
            worst=max(worst,abs(new.normalized().dot(delta)))
        return worst
    candidates=[]
    for v in bm.verts:
        x,y,z=world(v)
        if not (x>3 and 152<y<285 and z>118): continue
        a=mirror(v)
        if a is None: continue
        for w in near(v):
            b=mirror(w)
            if b is None or world(w).x<2 or not 150<world(w).y<290 or b not in near(a): continue
            cost=max(error(v,w),error(a,b))
            if math.isfinite(cost):
                candidates.append((cost+.008*(v.co-w.co).length,v,w,a,b))
    target={}
    blocked=set()
    for cost,v,w,a,b in sorted(candidates,key=lambda pair:pair[0]):
        if {v,w,a,b}&blocked: continue
        target[v]=w
        target[a]=b
        blocked.update(near(v)|near(a)|{v,a})
        if len(target)==2*(len(CARDS)-1): break
    print('Reassigned tail vertex pairs',len(target)//2,'local plane cost (mm)',cost*10)
    assert len(target)==2*(len(CARDS)-1) and cost*10<1.0
    bmesh.ops.weld_verts(bm,targetmap=target)

def attach(obj):
    mesh=obj.data
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bm.normal_update()
    world=lambda v: (obj.matrix_world@v.co)*1000
    custom=bm.loops.layers.float_vector.new('source normals')
    for face in bm.faces:
        for loop,idx in zip(face.loops,mesh.polygons[face.index].loop_indices):
            assert loop.vert.index==mesh.loops[idx].vertex_index
            loop[custom]=mesh.corner_normals[idx].vector
    recover_budget(bm,world)
    bm.verts.index_update()
    original=list(bm.verts)
    paint,chart,mask=[bm.loops.layers.uv[layer.name] for layer in mesh.uv_layers]
    bones=bm.verts.layers.deform.active
    shapes=list(bm.verts.layers.shape.values())
    # Interpolate the skin, not a rigid parent transform, at all four corners.
    points=[Vector((0,0,0)) for _ in original]
    normals=[None]*len(original)
    for f in bm.faces:
        for l in f.loops:
            u,v=l[chart].uv
            idx=l.vert.index
            points[idx]=Vector((u*512,v*256,0))
            normals[idx]=l[custom].copy()
    arm=bm.verts.layers.int['armRing']
    hind=bm.verts.layers.int['hindRing']
    for side in [-1,1]:
        tris=[[v.index for v in f.verts] for f in bm.faces if f.material_index==0
              and all(side*v.co.x>=-1e-5 for v in f.verts)
              and all(abs(v[arm])<=24 and abs(v[hind])<=22 for v in f.verts)]
        tree=BVHTree.FromPolygons(points,tris,all_triangles=True)
        def corner(x,y,offset):
            pt,_,idx,dist=tree.find_nearest(Vector((x,y,0)))
            assert dist<12, (x,y,dist)
            ids=tris[idx]
            weights=poly_3d_calc([points[i] for i in ids],pt)
            def blend(read):
                return sum((w*read(i) for w,i in zip(weights,ids)),Vector())
            normal=blend(lambda i:normals[i]).normalized()
            co=blend(lambda i:original[i].co)+normal*(offset*.1)
            v=bm.verts.new(co)
            for layer in shapes:
                v[layer]=co+blend(lambda i:original[i][layer]-original[i].co)
            bw={}
            for w,i in zip(weights,ids):
                for group,value in original[i][bones].items():
                    bw[group]=bw.get(group,0)+w*value
            top=sorted(bw.items(),key=lambda pair:-pair[1])[:4]
            total=sum(weight for _,weight in top)
            for group,weight in top:
                if weight>0: v[bones][group]=weight/total
            return v,normal
        for j,(u,v,run,slope,width,lift,shade) in enumerate(CARDS):
            attrs={}
            for top in (0,1):
                for end in (0,1):
                    x=u+run*end+(top-.5)*slope*-.52
                    y=v+slope*end+(top*2-1)*width
                    # Let the downhill edge dive back under the skin so an
                    # edge-on tuft keeps a broad base, even during a roll.
                    tilt=.24 if shade==0 else -.97
                    height=lift*(1+tilt*(1-2*top))
                    vert,n=corner(x,y,height if end else -3.2)
                    attrs[vert]=(n,(end,top),max(0,height)*.001)
            verts=list(attrs)
            for inds in [(0,1,2),(2,1,3)]:
                f=bm.faces.new([verts[i] for i in inds])
                f.material_index=1
                f.smooth=True
                for l in f.loops:
                    l[custom],l[paint].uv,height=attrs[l.vert]
                    l[chart].uv=(u/512,shade)
                    l[mask].uv=((j*7%11)/10,height)
    assert len(bm.faces)==8000
    mesh.materials.append(bpy.data.materials.new('PaperTufts'))
    bm.to_mesh(mesh)
    bm.free()
    attr=mesh.attributes['source normals']
    mesh.normals_split_custom_set([l.vector[:] for l in attr.data])
    mesh.attributes.remove(attr)
    mesh.update()
    assert len(mesh.polygons)==8000 and len(mesh.shape_keys.key_blocks)==5
