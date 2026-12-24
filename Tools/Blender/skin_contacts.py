"""Blender CLI on the Luma .blend, followed by -- Cove5Idle Cove5PawSweeps.
Replay Unity linear skinning including recorded corrective weights. Count
intersecting triangle pairs, excluding those sharing a vertex. These are
diagnostics, not a measure of area or of how much is visible to a camera.
"""
from collections import Counter
from pathlib import Path
import sys
import bpy
import numpy as np
from mathutils.bvhtree import BVHTree

root = Path(__file__).resolve().parents[2] / 'Library/OtterSkinReview'
obj = next(o for o in bpy.context.scene.objects if o.type == 'MESH')
xyz = np.array([(*(obj.matrix_world @ v.co), 1.) for v in obj.data.vertices])
names = [g.name for g in obj.vertex_groups]
weights = np.zeros((len(xyz), len(names)))
for v in obj.data.vertices:
    for g in v.groups:
        weights[v.index,g.group] = g.weight
assert np.allclose(weights.sum(axis=1), 1, atol=.0001)
assert np.count_nonzero(weights,axis=1).max() <= 4
faces = [tuple(f.vertices) for f in obj.data.polygons]
assert all(len(f) == 3 for f in faces)
sets = list(map(set,faces))
labels = [names[i] for i in weights[faces].sum(axis=1).argmax(axis=1)]
basis = np.array([[-1,0,0,0],[0,0,1,0],[0,-1,0,0],[0,0,0,1.]])

keys = {}
if obj.data.shape_keys:
    for k in list(obj.data.shape_keys.key_blocks)[1:]:
        keys['shape_'+k.name] = np.array([(*(obj.matrix_world @ v.co),1.) for v in k.data])-xyz
sleeves = obj.data.attributes.get('armRing')
if sleeves:
    ids = {v.value:i for i,v in enumerate(sleeves.data) if v.value}
    rows = np.array([[ids[s*i] for i in range(1,209)] for s in (-1,1)]).reshape(2,13,16)
    chest = [f for f in faces if not any(abs(sleeves.data[i].value)>16 for i in f)
             and -.16 < xyz[f[0],1] < .06 and xyz[f[0],2] < .14]
    # The palm is the five distal sections. A nearest-distance sample alone
    # can miss edges passing through the torso between two vertices.
    torso_faces = set(chest)
    torso_mask = np.array([f in torso_faces for f in faces])
    palm_mask = np.isin(faces,rows[:,8:]).any(axis=1)
gaps = {}
palm_hits = {}
hind = obj.data.attributes.get('hindRing')
if hind:
    # Use actual topology. The dominant bone can change when redistributing
    # weights, even if it is still the same patch of skin that folds.
    rings = np.array([abs(t.value) for t in hind.data])[faces]
    haunch = np.any((rings>16)&(rings<=80),axis=1)
    belly = (~rings.any(axis=1)) & (xyz[faces,1].mean(axis=1)<.125) & (xyz[faces,1].mean(axis=1)>-.07)
folds = {}

def check(path):
    transforms = {}
    for line in path.read_text().splitlines():
        key, *values = line.split()
        transforms[key] = basis.T @ np.array(values,float).reshape(4,4).T @ basis
    matrices = np.array([transforms.get(n,transforms['skin']) for n in names])
    local = xyz.copy()
    for key,delta in keys.items():
        if key in transforms: local += delta * transforms[key][0,0]
    pts = np.einsum('ni,ijk,nk->nj',weights,matrices,local,optimize=True)[:,:3]*1000
    if sleeves:
        # Each value is the nearest distance from a section of the forearm
        # to the actual moving chest triangles, separately for each arm.
        torso = BVHTree.FromPolygons(pts.tolist(),chest,all_triangles=True)
        gaps[int(path.stem.split('-')[0])] = np.array([
            [min(torso.find_nearest(p)[3] for p in pts[row]) for row in arm[4:]] for arm in rows])
    assert np.isfinite(pts).all()
    tree = BVHTree.FromPolygons(pts.tolist(),faces,all_triangles=True)
    pairs = [(i,j) for i,j in tree.overlap(tree) if i<j and sets[i].isdisjoint(sets[j])]
    if sleeves:
        palm_hits[int(path.stem.split('-')[0])] = any(
            (palm_mask[i] and torso_mask[j]) or (palm_mask[j] and torso_mask[i]) for i,j in pairs)
    if hind:
        folds[int(path.stem.split('-')[0])] = sum(
            (haunch[i] and (haunch[j] or belly[j])) or (haunch[j] and belly[i]) for i,j in pairs)
    return Counter('/'.join(sorted([labels[i],labels[j]])) for i,j in pairs)

for capture in sys.argv[sys.argv.index('--')+1:]:
    gaps.clear()
    palm_hits.clear()
    folds.clear()
    records = {}
    for path in sorted((root / capture).glob('*.txt')):
        records[int(path.stem.split('-')[0])] = check(path)
    if not records:
        raise FileNotFoundError(root / capture)
    batches = [('all',records)]
    if hind and capture.endswith('SurfaceStroke'):
        swimming = [n for k,n in folds.items() if k>=185]
        print('proximal thigh vs thigh or abdomen, after entry',len(swimming),'clear',swimming.count(0))
    if sleeves and capture.endswith(('PawSweeps','SubmergedHandoff','InterruptedSurface','SurfaceStroke','CruiseFlip')):
        # Keep the initial roll separate from the forward swimming test.
        batches.append(('after entry',{k:v for k,v in records.items() if k>=150}))
    if capture.endswith('ForeRest'):
        # Last 1.5 s at the 50 Hz cruise rate, then the whole acceleration.
        # Exclude the startup roll, where neither arm is in its prone rest.
        sprint = [int(path.stem.split('-')[0]) for path in (root/capture).glob('*-Dolphin.txt')]
        if sprint:
            change = min(sprint)
            batches.append(('cruise',{k:v for k,v in records.items() if change-75 <= k < change}))
            batches.append(('sprint',{k:v for k,v in records.items() if k >= change}))
    if capture.endswith('Idle'):
        batches.append(('settled', {k:v for k,v in records.items() if 75 <= k <= 500}))
    if capture.endswith('DolphinBack'):
        batches.append(('backstroke',{k:v for k,v in records.items() if k>max(records)-80}))
    for name,batch in batches:
        if not batch: continue
        counts = {k:sum(v.values()) for k,v in batch.items()}
        worst = max(counts,key=counts.get)
        print(capture,name,'samples',len(batch),'clear',sum(n==0 for n in counts.values()),
              'median',np.median(list(counts.values())),'peak',counts[worst],'frame',worst,
              batch[worst].most_common(3))
        if sleeves and name!='all':
            values=np.vstack([gaps[k] for k in batch])
            hits = [k for k in batch if palm_hits[k]]
            print('palm/torso intersections',len(hits),'frames',hits[:12])
            print('elbow to fingertips, median clearance mm',np.median(values,axis=0).round(2))
            print('closest palm point, min/median/max mm',np.percentile(values[:,4:].min(axis=1),[0,50,100]).round(2))
