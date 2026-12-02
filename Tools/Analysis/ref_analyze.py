"""Measure the reference sea otter: mirror plane, asymmetry by region, and blob cross-sections along its length.
usage: blender -b --factory-startup --python ref_analyze.py -- <Sea_Otter.stl> [axis=y] [step=5]"""
import bpy, sys, os, math
from mathutils import Vector
from mathutils.kdtree import KDTree

argv = sys.argv[sys.argv.index("--") + 1:]
STL = argv[0]
AXIS = argv[1] if len(argv) > 1 else "y"
STEP = float(argv[2]) if len(argv) > 2 else 5.0
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.stl_import(filepath=STL)
o = bpy.context.selected_objects[0]
vs = [o.matrix_world @ v.co for v in o.data.vertices]
print(f"verts {len(vs)}")

kd = KDTree(len(vs))
for i, v in enumerate(vs):
    kd.insert(v, i)
kd.balance()

def sym_err(c, sample):
    errs = []
    for v in sample:
        m = Vector((2 * c - v.x, v.y, v.z))
        _, _, d = kd.find(m)
        errs.append(d)
    errs.sort()
    return errs[len(errs) // 2], sum(errs) / len(errs)

sample = vs[::40]
best = None
for k in range(-40, 41):
    c = 39.0 + k * 0.1
    med, mean = sym_err(c, sample)
    if best is None or mean < best[1]:
        best = (c, mean, med)
c0 = best[0]
print(f"mirror plane x={c0:.2f}: mean err {best[1]:.2f} median {best[2]:.2f}")

# asymmetry by region along the long axis, split into the two sides
ax = {"x": 0, "y": 1, "z": 2}[AXIS]
lo = min(v[ax] for v in vs); hi = max(v[ax] for v in vs)
print(f"{AXIS} range {lo:.1f}..{hi:.1f}")
nb = int((hi - lo) / 10) + 1
bins = [[] for _ in range(nb)]
for v in vs[::5]:
    m = Vector((2 * c0 - v.x, v.y, v.z))
    _, _, d = kd.find(m)
    bins[int((v[ax] - lo) / 10)].append((d, v.x - c0))
for i, b in enumerate(bins):
    if not b:
        continue
    ds = sorted(d for d, _ in b)
    left = [d for d, x in b if x > 0]; right = [d for d, x in b if x < 0]
    print(f"{AXIS} {lo + i * 10:6.1f}..{lo + i * 10 + 10:6.1f}: n={len(b):5d} err median {ds[len(ds) // 2]:5.2f} p90 {ds[int(len(ds) * 0.9)]:5.2f} max {ds[-1]:5.2f}")

# cross-section blobs: points within 0.6 of each plane, clustered on a 2 mm grid
def blobs(pts, cell=2.0):
    grid = {}
    for p in pts:
        grid.setdefault((int(p[0] // cell), int(p[1] // cell)), []).append(p)
    seen, out = set(), []
    for k in grid:
        if k in seen:
            continue
        stack, comp = [k], []
        seen.add(k)
        while stack:
            g = stack.pop()
            comp.extend(grid[g])
            for dx in (-1, 0, 1):
                for dy in (-1, 0, 1):
                    n = (g[0] + dx, g[1] + dy)
                    if n in grid and n not in seen:
                        seen.add(n)
                        stack.append(n)
        out.append(comp)
    return out

other = [i for i in range(3) if i != ax]
s = lo + STEP / 2
while s < hi:
    pts = [(v[other[0]], v[other[1]]) for v in vs if abs(v[ax] - s) < 0.6]
    parts = sorted(blobs(pts), key=len, reverse=True)
    desc = []
    for comp in parts[:6]:
        if len(comp) < 6:
            continue
        a = [p[0] for p in comp]; b = [p[1] for p in comp]
        desc.append(f"[{'xyz'[other[0]]} {min(a):5.1f}..{max(a):5.1f} {'xyz'[other[1]]} {min(b):5.1f}..{max(b):5.1f}]")
    print(f"{AXIS}={s:6.1f}: " + " ".join(desc))
    s += STEP
