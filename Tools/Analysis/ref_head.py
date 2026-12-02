"""Reference otter head frame seeded by the eyes: eye positions, head symmetry plane, nose tip and skull top.
usage: blender -b --factory-startup --python ref_head.py -- <Sea_Otter.stl> ex1,ey1 ex2,ey2"""
import bpy, sys, math
from mathutils import Vector
from mathutils.kdtree import KDTree

argv = sys.argv[sys.argv.index("--") + 1:]
STL = argv[0]
eyes_xy = [tuple(float(a) for a in s.split(",")) for s in argv[1:3]]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.stl_import(filepath=STL)
o = bpy.context.selected_objects[0]
vs = [o.matrix_world @ v.co for v in o.data.vertices]

eyes = []
for ex, ey in eyes_xy:
    near = [v for v in vs if (v.x - ex) ** 2 + (v.y - ey) ** 2 < 1.5 ** 2]
    top = max(near, key=lambda v: v.z)
    blob = [v for v in vs if (v - top).length < 1.6]
    c = sum(blob, Vector()) / len(blob)
    eyes.append(c)
    print(f"eye near ({ex},{ey}): top ({top.x:.1f},{top.y:.1f},{top.z:.1f}) blob centre ({c.x:.1f},{c.y:.1f},{c.z:.1f})")
L0 = (eyes[1] - eyes[0]).normalized()
mid = (eyes[0] + eyes[1]) / 2
print(f"eye axis ({L0.x:+.3f},{L0.y:+.3f},{L0.z:+.3f}) span {(eyes[1] - eyes[0]).length:.1f} mid ({mid.x:.1f},{mid.y:.1f},{mid.z:.1f})")

def best_plane(pts, guess, cone, step, centre):
    kd = KDTree(len(pts))
    for i, p in enumerate(pts):
        kd.insert(p, i)
    kd.balance()
    sample = pts[::max(1, len(pts) // 700)]
    best = None
    g = guess.normalized()
    t = g.orthogonal().normalized(); b = g.cross(t)
    k = int(cone / step)
    for i in range(-k, k + 1):
        for j in range(-k, k + 1):
            n = (g + t * math.tan(math.radians(i * step)) + b * math.tan(math.radians(j * step))).normalized()
            for off in (-1.0, -0.5, 0.0, 0.5, 1.0):
                d = centre.dot(n) + off
                err = sum(kd.find(p - 2 * (p.dot(n) - d) * n)[2] for p in sample) / len(sample)
                if best is None or err < best[0]:
                    best = (err, n, d)
    return best

# head ball around the skull, paws (raised beside the cheeks) left out
hc = Vector((40, 77, 70))
head = [v for v in vs if (v - hc).length < 23 and not (v.x < 27 and v.y < 74 and v.z > 64) and not (v.x > 57 and v.z > 58)]
err, n, d = best_plane(head, L0, 24, 3, mid)
err, n, d = best_plane(head, n, 3, 0.5, mid - n * (mid.dot(n) - d))
print(f"head plane n=({n.x:+.3f},{n.y:+.3f},{n.z:+.3f}) d={d:.2f} mean err {err:.2f}  (eye axis off by {math.degrees(n.angle(L0)):.1f} deg)")
print(f"eyes from plane: {eyes[0].dot(n) - d:+.2f} {eyes[1].dot(n) - d:+.2f}")
mid_on = mid - n * (mid.dot(n) - d)
on = [v for v in head if abs(v.dot(n) - d) < 0.8]
cen = sum(on, Vector()) / len(on)
F = (mid_on - cen); F = (F - n * F.dot(n)).normalized()
U = n.cross(F)
print(f"head centre on plane ({cen.x:.1f},{cen.y:.1f},{cen.z:.1f}); face dir F=({F.x:+.3f},{F.y:+.3f},{F.z:+.3f}) U=({U.x:+.3f},{U.y:+.3f},{U.z:+.3f})")
for ang in range(-90, 271, 15):
    dvec = F * math.cos(math.radians(ang)) + U * math.sin(math.radians(ang))
    p = max(on, key=lambda v: (v - cen).dot(dvec))
    r = (p - cen).dot(dvec)
    print(f"  profile {ang:4d} (0=face, 90=skull top): r={r:5.1f} at ({p.x:.1f},{p.y:.1f},{p.z:.1f})")
for name, pts in (("head", head),):
    loc = [((v - cen).dot(n), (v - cen).dot(F), (v - cen).dot(U)) for v in pts]
    print(f"{name} extent in head frame: lateral {min(a for a, _, _ in loc):.1f}..{max(a for a, _, _ in loc):.1f}, "
          f"face {min(b for _, b, _ in loc):.1f}..{max(b for _, b, _ in loc):.1f}, up {min(c for _, _, c in loc):.1f}..{max(c for _, _, c in loc):.1f}")
