"""Forearm cross-sections of the reference: horizontal slices of each arm, outside the head's x-range.
usage: blender -b --factory-startup --python ref_arms.py -- <Sea_Otter.stl>"""
import bpy, sys
from mathutils import Vector

STL = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.stl_import(filepath=STL)
o = bpy.context.selected_objects[0]
vs = [o.matrix_world @ v.co for v in o.data.vertices]

def blobs(pts, cell=1.5):
    grid = {}
    for p in pts:
        grid.setdefault((int(p.x // cell), int(p.y // cell)), []).append(p)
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
                        seen.add(n); stack.append(n)
        out.append(comp)
    return sorted(out, key=len, reverse=True)

for side, keep in (("left (+x)", lambda v: v.x > 54 and v.y > 52), ("right (-x)", lambda v: v.x < 30 and v.y > 52)):
    print(side)
    for z in range(58, 92, 3):
        pts = [v for v in vs if abs(v.z - z) < 0.5 and keep(v)]
        desc = []
        for comp in blobs(pts)[:3]:
            if len(comp) < 8:
                continue
            xs = [p.x for p in comp]; ys = [p.y for p in comp]
            desc.append(f"[x {min(xs):5.1f}..{max(xs):5.1f} y {min(ys):5.1f}..{max(ys):5.1f} c=({0.5 * (min(xs) + max(xs)):5.1f},{0.5 * (min(ys) + max(ys)):5.1f})]")
        print(f"  z={z}: " + " ".join(desc))
