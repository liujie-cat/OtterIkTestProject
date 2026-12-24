"""Pose-space sculpt for the curled forelimb, in chest coordinates (mm).
The matrix palette is the mean of the left and reflected right folds of
the swim rig. It is only used when building the shape keys. Unity always
skins the corrected surface with the current, live chain.
"""
import json
from pathlib import Path
import numpy as np
from mathutils import Vector

def add_folds(obj, rings):
    basis=obj.shape_key_add(name='Basis',from_mix=False)
    palette=json.loads(Path(__file__).with_suffix('.json').read_text())
    groups=[g.name.replace('.r','.l') for g in obj.vertex_groups]
    # Centre, outer ridge, and side of each section. Rounded elbow at
    # the waterline and a progressively flatter arc over the breast.
    arc=np.array([
        [[70,-104,104],[32,-6,13],[7,34,4]],
        [[75,-99,94],[27,-9,2],[10,29,3]],
        [[76,-93,84],[21,-12,-8],[17,22,2]],
        [[72,-86,74],[14,-13,-16],[19,15,-1]],
        [[65,-79,65],[9,-11,-17],[18,11,-3]],
        [[57,-73,58],[6,-8,-16],[17,12,-2]],
        [[50,-66,52],[4,-5,-15],[17,13,0]],
        [[44,-59,49],[3,-3,-14],[17,13,2]],
        [[36,-50,47],[3,0,-14],[18,14,4]],
        [[29,-42,46],[2,2,-11],[21,15,6]],
        [[23,-35,47],[2,2,-7],[20,14,6]],
        [[19,-31,49],[1,1,-3],[18,13,5]]],float)
    a=(np.arange(16)-2)*np.pi/8
    # Draw the inner edge toward the ribs. The section path curves
    # around the flank, then follows the flatter centre of the chest.
    wrap=np.array([[0,0,0],[-1,0,2],[-2,1,4],[-4,2,6],[-5,3,7],
                   [-6,3,8],[-6,3,9],[-5,2,9],[-3,1,4.7],[-2,1,5.5],[0,1,5],[1,1,7.5]])
    rest=np.array([tuple(obj.matrix_world@v.co) for v in obj.data.vertices])*1000
    local=np.linalg.inv(np.array(obj.matrix_world)[:3,:3])
    for s,idx in rings.items():
        side=np.array([s,1,1])
        key=obj.shape_key_add(name='ChestFold'+('L' if s>0 else 'R'),from_mix=False)
        posed_surface=np.empty((13,16,3))
        basis_surface=np.empty_like(posed_surface)
        mats={}
        for j,index in enumerate(idx[0]):
            v=obj.data.vertices[index]
            om=sum(g.weight*np.array(palette[groups[g.group]]) for g in v.groups)
            posed_surface[0,j]=om[:,:3]@(rest[index]*side)+om[:,3]
        for i,row in enumerate(idx[1:]):
            center,u,v=arc[i]
            for j,index in enumerate(row):
                vert=obj.data.vertices[index]
                p=rest[index]*side
                m=sum(g.weight*np.array(palette[groups[g.group]]) for g in vert.groups)
                posed=m[:,:3]@p+m[:,3]
                cushion=[0,0,0,.05,.1,.13,.13,.1,.07,.03,0,0][i]
                target=center+np.cos(a[j])*u*(1+cushion*max(0,np.cos(a[j])))+np.sin(a[j])*v*(1+cushion)
                # Retain the carved toe clefts and the lobes of the mitt.
                if i>=8:
                    target=target+(posed-target)*[.18,.45,.74,.85][i-8]
                d=target+wrap[i]-posed
                posed_surface[i+1,j]=posed+d*(.52 if not i else 1)
                basis_surface[i+1,j]=posed
                mats[index]=m[:,:3]
        # Relax the concave side in the *folded* pose. Keeping the original
        # circumference here makes the inside of the elbow roll through itself.
        for _ in range(46):
            p=posed_surface
            mid=p[1:7,7:15]
            fair=(p[:6,7:15]+p[2:8,7:15]+p[1:7,6:14]+p[1:7,8:16])*.25
            mid+=.76*(fair-mid)
        posed_surface[1:7,7:15,2]+=np.outer([.2,1.5,3,4.4,3.5,2.7],np.sin(np.arange(1,9)*np.pi/9))
        for i,row in enumerate(idx[1:],1):
            for j,index in enumerate(row):
                delta=np.linalg.solve(mats[index],posed_surface[i,j]-basis_surface[i,j])
                key.data[index].co=basis.data[index].co+Vector(local@(delta*side*.001))
    obj.data.update()

