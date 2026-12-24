"""Bake the smooth coat into the existing Luma mesh and albedo atlas."""
import numpy as np
from mathutils import Vector

# Use a tall strip for the ramp to give the chest generous mip padding.
# The lip still samples the original swatch at (64,336). The three feature
# insets begin on row 600 and the mirrored face chart begins in column 1024.
RAMP = dict(pad=224, paw=267, umber=323, choc=371, back=421, cocoa=450,
            side=509, cup=539, ash=553, brow=645, neck=698, jaw=761,
            warm=871, ivory=962)
ROW = 296

def paint(px, rgb):
    colors = np.array([rgb(key) for key in RAMP])
    for channel in range(3):
        px[:600,160:1024,channel] = np.interp(
            np.arange(160,1024)+.5, list(RAMP.values()), colors[:,channel])

def map_coat(mesh, uv, inset, swatches, portrait):
    """Interpolate the palette over the skin. Each shared coat vertex
    gets one UV, including along the cream-to-chestnut transition."""
    keys = list(swatches)
    samples = {}
    mapped = set()
    seam = set()
    for f in mesh.faces:
        if f[inset]:
            continue
        u,v = f.loops[0][uv].uv
        if u >= .5:
            seam.update(f.verts)
            continue
        tile = int(u*16)+8*int(v*4)
        key = keys[tile]
        if portrait(tile, f):
            seam.update(f.verts)
            continue
        if key not in RAMP:
            assert key == 'lip', key
            continue
        mapped.add(f)
        for vert in f.verts:
            samples.setdefault(vert, []).append(RAMP[key])

    value = {}
    for vert, vals in samples.items():
        if vert in seam:
            value[vert] = 838
        elif min(vals) < RAMP['brow'] and max(vals) >= RAMP['jaw']:
            # Do not let the diagonal chosen for a quad change the bib line.
            value[vert] = 658
        else:
            value[vert] = sum(vals)/len(vals)
    for _ in range(2):
        updated = {}
        for vert,x in value.items():
            near = [value[e.other_vert(vert)] for e in vert.link_edges
                    if e.other_vert(vert) in value]
            amount = 0 if vert in seam else .24 if x <= 280 or x > 580 else .4
            updated[vert] = x + amount*(sum(near)/len(near)-x)
        value = updated
    for f in mapped:
        for loop in f.loops:
            loop[uv].uv = (value[loop.vert]/2048, ROW/1024)
    return mapped

def normals(obj, surface):
    """Relax the lighting direction only. Preserve the facial sculpt, toe
    creases, joint positions and the original 4-weight deformation."""
    mesh = obj.data
    p = np.array([tuple(obj.matrix_world @ v.co) for v in mesh.vertices])*1000
    n = np.array(surface)
    x,y,z = p.T
    amount = np.interp(y, [-207,-160], [0,.48])
    amount[((y < 0) & (z < 70)) | ((y > 150) & (z < 93))] *= .38
    a,b = np.array([tuple(e.vertices) for e in mesh.edges]).T
    a,b = np.r_[a,b],np.r_[b,a]
    base = np.exp(-np.square(p[a]-p[b]).sum(axis=1)/(2*24**2))
    for _ in range(2):
        weights = base*np.clip((n[a]*n[b]).sum(axis=1),0,1)**1.5
        avg = np.zeros_like(n)
        np.add.at(avg, a, weights[:,None]*n[b])
        n = (1-amount[:,None])*n + amount[:,None]*avg/np.maximum(
            np.linalg.norm(avg,axis=1,keepdims=True),1e-6)
        n /= np.linalg.norm(n,axis=1,keepdims=True)
    mesh.normals_split_custom_set_from_vertices([Vector(v) for v in n])

