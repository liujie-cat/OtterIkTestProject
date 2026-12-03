"""Connected pieces of a mesh file, with their size and bounds, and how much of it lies on the print base.
usage: blender -b --factory-startup --python ref_islands.py -- <mesh.stl> [base_z]"""
import bpy, bmesh, sys
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.stl_import(filepath=argv[0])
o = bpy.context.selected_objects[0]
bm = bmesh.new()
bm.from_mesh(o.data)
bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-5)
bm.verts.ensure_lookup_table()
seen, parts = set(), []
for v in bm.verts:
    if v.index in seen:
        continue
    comp, stack = [], [v]
    seen.add(v.index)
    while stack:
        x = stack.pop()
        comp.append(x)
        for e in x.link_edges:
            y = e.other_vert(x)
            if y.index not in seen:
                seen.add(y.index)
                stack.append(y)
    parts.append(comp)
parts.sort(key=len, reverse=True)
print(f"verts {len(bm.verts)} faces {len(bm.faces)} pieces {len(parts)}")
for comp in parts[:20]:
    mn = Vector(map(min, *[v.co for v in comp])); mx = Vector(map(max, *[v.co for v in comp]))
    print(f"  {len(comp):7d} verts  min ({mn.x:.1f},{mn.y:.1f},{mn.z:.1f}) max ({mx.x:.1f},{mx.y:.1f},{mx.z:.1f})")
nm = sum(1 for e in bm.edges if not e.is_manifold)
print(f"non-manifold edges {nm}")
if len(argv) > 1:
    z = float(argv[1])
    base = [v for v in bm.verts if v.co.z < z]
    faces = [f for f in bm.faces if all(v.co.z < z for v in f.verts)]
    area = sum(f.calc_area() for f in faces)
    print(f"base: {len(base)} verts, {len(faces)} faces, area {area:.0f}")
