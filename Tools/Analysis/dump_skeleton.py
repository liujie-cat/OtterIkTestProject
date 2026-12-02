"""Dump the sea otter's bind-pose skeleton and mesh extents from a .blend.
usage: blender -b <blend> --python dump_skeleton.py -- [out.json]"""
import bpy, sys, json
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
me_obj = next(o for o in bpy.data.objects if o.type == 'MESH')
M = arm.matrix_world
print("armature matrix_world:", [list(r) for r in M])
bones = {}
for b in arm.data.bones:
    h, t = M @ b.head_local, M @ b.tail_local
    z = (M.to_3x3() @ b.matrix_local.to_3x3().col[2]).normalized()
    bones[b.name] = {"parent": b.parent.name if b.parent else None, "head": list(h), "tail": list(t), "z": list(z),
                     "deform": b.use_deform, "connect": b.use_connect}
    print(f"{b.name:28s} parent={str(b.parent.name if b.parent else None):24s} head=({h.x:+.4f},{h.y:+.4f},{h.z:+.4f}) tail=({t.x:+.4f},{t.y:+.4f},{t.z:+.4f}) len={(t - h).length:.4f}")
vs = [me_obj.matrix_world @ v.co for v in me_obj.data.vertices]
mn = Vector(map(min, *vs)); mx = Vector(map(max, *vs))
print(f"mesh verts={len(vs)} tris={sum(len(p.vertices) - 2 for p in me_obj.data.polygons)} min={tuple(round(a, 4) for a in mn)} max={tuple(round(a, 4) for a in mx)}")
if argv:
    with open(argv[0], "w") as f:
        json.dump({"armature_matrix": [list(r) for r in M], "bones": bones}, f, indent=1)
    print("wrote", argv[0])
