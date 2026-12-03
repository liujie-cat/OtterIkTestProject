"""Orthographic renders of a mesh with a millimetre grid overlaid (grey every 10, red every 50, blue at x=MID).
usage: blender -b --factory-startup --python ref_grid.py -- <mesh.stl|.blend> <out_dir> [mid_x] [views=pz,px,nx,ny,py,nz] [px_per_unit=8]"""
import bpy, sys, os, math
from mathutils import Vector, Euler

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = argv[0], argv[1]
MID = float(argv[2]) if len(argv) > 2 else None
VIEWS = argv[3].split(",") if len(argv) > 3 else ["pz", "px", "nx", "ny", "py", "nz"]
PPU = float(argv[4]) if len(argv) > 4 else 8.0
STEP = float(argv[5]) if len(argv) > 5 else 10.0
CROP = [float(a) for a in argv[6].split(",")] if len(argv) > 6 else None
TAG = argv[7] if len(argv) > 7 else ""
os.makedirs(OUT, exist_ok=True)
if SRC.lower().endswith(".blend"):
    bpy.ops.wm.open_mainfile(filepath=SRC)
    for o in list(bpy.data.objects):
        if o.type not in ('MESH',):
            bpy.data.objects.remove(o)
else:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.wm.stl_import(filepath=SRC)
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
vs = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
mn = Vector(map(min, *vs)); mx = Vector(map(max, *vs))
for o in meshes:
    o.color = (0.85, 0.78, 0.65, 1)
scene = bpy.context.scene
lo = Vector([math.floor(a / 10) * 10 - 10 for a in mn]); hi = Vector([math.ceil(a / 10) * 10 + 10 for a in mx])
if CROP:
    lo = Vector(CROP[0::2]); hi = Vector(CROP[1::2])

def bar(p0, p1, w, col):
    d = p1 - p0
    bpy.ops.mesh.primitive_cube_add(size=1, location=(p0 + p1) / 2)
    b = bpy.context.active_object
    b.scale = Vector([max(abs(d[i]), w) for i in range(3)])
    b.color = col
    return b

AX = {"x": 0, "y": 1, "z": 2}
VIEW = {"pz": ("z", +1, "x", "y"), "nz": ("z", -1, "x", "y"), "px": ("x", +1, "y", "z"), "nx": ("x", -1, "y", "z"),
        "py": ("y", +1, "x", "z"), "ny": ("y", -1, "x", "z")}
ROT = {"pz": (0, 0, 0), "nz": (math.pi, 0, 0), "px": (math.pi / 2, 0, math.pi / 2), "nx": (math.pi / 2, 0, -math.pi / 2),
       "py": (math.pi / 2, 0, math.pi), "ny": (math.pi / 2, 0, 0)}
scene.render.engine = 'BLENDER_WORKBENCH'
scene.display.shading.light = 'STUDIO'
scene.display.shading.color_type = 'OBJECT'
scene.display.shading.show_cavity = True
scene.display.shading.show_shadows = False

for view in VIEWS:
    depth, sign, a, b = VIEW[view]
    ia, ib, idp = AX[a], AX[b], AX[depth]
    grid = []
    front = (mx[idp] + 1) if sign > 0 else (mn[idp] - 1)
    w = 0.12 / PPU * 8
    for axis, other in ((ia, ib), (ib, ia)):
        v = lo[axis]
        while v <= hi[axis] + 1e-6:
            p0 = Vector((0, 0, 0)); p1 = Vector((0, 0, 0))
            p0[axis] = p1[axis] = v
            p0[other], p1[other] = lo[other], hi[other]
            p0[idp] = p1[idp] = front
            red = abs(v / 50 - round(v / 50)) < 1e-6
            ten = abs(v / 10 - round(v / 10)) < 1e-6
            col = (0.9, 0.1, 0.1, 1) if red else (0.1, 0.5, 0.1, 1) if ten and STEP < 10 else (0.35, 0.35, 0.35, 1)
            grid.append(bar(p0, p1, w * (2 if red or ten and STEP < 10 else 1), col))
            v += STEP
    if MID is not None and ia == 0 or (MID is not None and ib == 0):
        p0 = Vector((MID, 0, 0)); p1 = Vector((MID, 0, 0))
        other = ib if ia == 0 else ia
        p0[other], p1[other] = lo[other], hi[other]
        p0[idp] = p1[idp] = front + 0.01 * sign
        grid.append(bar(p0, p1, w * 2, (0.1, 0.3, 1, 1)))
    cam_data = bpy.data.cameras.new("cam"); cam_data.type = 'ORTHO'
    span_a, span_b = hi[ia] - lo[ia], hi[ib] - lo[ib]
    cam_data.ortho_scale = max(span_a, span_b)
    cam_data.clip_end = 10000
    cam = bpy.data.objects.new("cam", cam_data); scene.collection.objects.link(cam)
    c = (lo + hi) / 2
    c[idp] = (mx[idp] + 200) if sign > 0 else (mn[idp] - 200)
    cam.location = c
    cam.rotation_euler = Euler(ROT[view])
    scene.camera = cam
    rx, ry = int(span_a * PPU), int(span_b * PPU)
    if view in ("px", "nx", "py", "ny"):
        rx, ry = int(span_a * PPU), int(span_b * PPU)
    scene.render.resolution_x, scene.render.resolution_y = rx, ry
    scene.render.filepath = os.path.join(OUT, f"grid{TAG}_{view}.png")
    bpy.ops.render.render(write_still=True)
    print(f"{view}: horizontal {a} {lo[ia]:.0f}..{hi[ia]:.0f}, vertical {b} {lo[ib]:.0f}..{hi[ib]:.0f}")
    for g in grid:
        bpy.data.objects.remove(g)
    bpy.data.objects.remove(cam)
