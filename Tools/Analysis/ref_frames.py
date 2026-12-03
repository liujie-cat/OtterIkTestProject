"""Reference otter frames: trunk and tail centre lines from slices, head symmetry plane by direction search.
usage: blender -b --factory-startup --python ref_frames.py -- <Sea_Otter.stl>"""
import bpy, sys, math
from mathutils import Vector
from mathutils.kdtree import KDTree

STL = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.stl_import(filepath=STL)
o = bpy.context.selected_objects[0]
vs = [o.matrix_world @ v.co for v in o.data.vertices]

def slab(axis, at, keep, half=0.5):
    return [v for v in vs if abs(v[axis] - at) < half and keep(v)]

print("trunk (y: x-range centre, z-range centre):")
for y in range(2, 60, 4):
    pts = slab(1, y, lambda v: 20 < v.x < 64)
    xs = [v.x for v in pts]; zs = [v.z for v in pts]
    print(f"  y={y:3d}: x {min(xs):5.1f}..{max(xs):5.1f} c={0.5 * (min(xs) + max(xs)):5.1f}  z {min(zs):5.1f}..{max(zs):5.1f} c={0.5 * (min(zs) + max(zs)):5.1f}")
print("tail:")
for y in range(-41, -8, 3):
    pts = slab(1, y, lambda v: 26 < v.x < 50 and v.z < 66)
    if not pts:
        continue
    xs = [v.x for v in pts]; zs = [v.z for v in pts]
    print(f"  y={y:3d}: x {min(xs):5.1f}..{max(xs):5.1f} c={0.5 * (min(xs) + max(xs)):5.1f}  z {min(zs):5.1f}..{max(zs):5.1f} c={0.5 * (min(zs) + max(zs)):5.1f}")

def best_plane(pts, guess, cone, step):
    kd = KDTree(len(pts))
    for i, p in enumerate(pts):
        kd.insert(p, i)
    kd.balance()
    sample = pts[::max(1, len(pts) // 600)]
    c = sum(pts, Vector()) / len(pts)
    best = None
    g = guess.normalized()
    t = g.orthogonal().normalized(); b = g.cross(t)
    n_ring = int(cone / step)
    for i in range(-n_ring, n_ring + 1):
        for j in range(-n_ring, n_ring + 1):
            n = (g + t * math.tan(math.radians(i * step)) + b * math.tan(math.radians(j * step))).normalized()
            for off in (-1.5, -0.75, 0, 0.75, 1.5):
                d = c.dot(n) + off
                err = 0.0
                for p in sample:
                    m = p - 2 * (p.dot(n) - d) * n
                    err += kd.find(m)[2]
                err /= len(sample)
                if best is None or err < best[0]:
                    best = (err, n, d)
    return best

head = [v for v in vs if (v - Vector((39, 76, 68))).length < 24 and v.z > 58
        and not (v.x < 27 and v.y < 74 and v.z > 66) and not (v.x > 57 and v.z > 58)]
print(f"head verts {len(head)}")
err, n, d = best_plane(head, Vector((1, -0.55, 0)), 40, 4)
err, n, d = best_plane(head, n, 5, 1)
print(f"head plane n=({n.x:+.3f},{n.y:+.3f},{n.z:+.3f}) d={d:.2f} mean err {err:.2f}")
on = [v for v in head if abs(v.dot(n) - d) < 1.0]
far = max(on, key=lambda v: v.z)
print(f"highest point on the head plane: ({far.x:.1f},{far.y:.1f},{far.z:.1f})")
top = max(on, key=lambda v: v.y)
print(f"furthest +y on the head plane: ({top.x:.1f},{top.y:.1f},{top.z:.1f})")
low = min(on, key=lambda v: v.y)
print(f"furthest -y on the head plane: ({low.x:.1f},{low.y:.1f},{low.z:.1f})")
for ang in range(0, 360, 15):
    # extreme points of the head outline in the plane, by direction
    t = n.orthogonal().normalized(); b = n.cross(t)
    dvec = t * math.cos(math.radians(ang)) + b * math.sin(math.radians(ang))
    p = max(on, key=lambda v: v.dot(dvec))
    print(f"  outline {ang:3d}: dir ({dvec.x:+.2f},{dvec.y:+.2f},{dvec.z:+.2f}) -> ({p.x:.1f},{p.y:.1f},{p.z:.1f})")

trunk = [v for v in vs if 8 < v.y < 52 and 20 < v.x < 64]
err, n2, d2 = best_plane(trunk, Vector((1, 0, 0)), 12, 2)
err, n2, d2 = best_plane(trunk, n2, 3, 0.5)
print(f"trunk plane n=({n2.x:+.3f},{n2.y:+.3f},{n2.z:+.3f}) d={d2:.2f} mean err {err:.2f}")
