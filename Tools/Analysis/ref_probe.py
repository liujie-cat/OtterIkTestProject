"""Probe the reference sea otter STLs: size, triangle count, symmetry, and ortho renders.
usage: blender -b --factory-startup --python ref_probe.py -- <stl_dir> <out_dir>"""
import bpy, sys, os, math
from mathutils import Vector, Quaternion
from mathutils.kdtree import KDTree

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = argv[0], argv[1]
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)

objs = []
for f in sorted(os.listdir(SRC)):
    if not f.lower().endswith(".stl"):
        continue
    before = set(bpy.data.objects)
    bpy.ops.wm.stl_import(filepath=os.path.join(SRC, f))
    o = (set(bpy.data.objects) - before).pop()
    o.name = os.path.splitext(f)[0]
    objs.append(o)
    me = o.data
    vs = [o.matrix_world @ v.co for v in me.vertices]
    mn = Vector(map(min, *vs)); mx = Vector(map(max, *vs))
    print(f"{o.name}: verts={len(me.vertices)} tris={len(me.polygons)} min={tuple(round(a, 2) for a in mn)} max={tuple(round(a, 2) for a in mx)} size={tuple(round(a, 2) for a in (mx - mn))}")

scene = bpy.context.scene
scene.render.engine = 'BLENDER_WORKBENCH'
scene.display.shading.light = 'STUDIO'
scene.display.shading.color_type = 'OBJECT'
scene.render.resolution_x, scene.render.resolution_y = 900, 700
scene.world = bpy.data.worlds.new("w")
scene.world.color = (0.62, 0.70, 0.64)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
cam.data.type = 'ORTHO'
scene.collection.objects.link(cam)
scene.camera = cam

for show in objs:
    for o in objs:
        o.hide_render = o != show
    show.color = (0.8, 0.7, 0.6, 1)
    vs = [show.matrix_world @ v.co for v in show.data.vertices]
    mn = Vector(map(min, *vs)); mx = Vector(map(max, *vs))
    c = (mn + mx) / 2
    size = (mx - mn).length
    for name, d in (("px", (1, 0, 0)), ("nx", (-1, 0, 0)), ("py", (0, 1, 0)), ("ny", (0, -1, 0)), ("pz", (0, 0, 1)), ("nz", (0, 0, -1)), ("iso", (1, -1, 0.8))):
        d = Vector(d).normalized()
        cam.data.ortho_scale = size * 0.9
        cam.location = c + d * size * 3
        up = Vector((0, 0, 1)) if abs(d.z) < 0.99 else Vector((0, 1, 0))
        cam.rotation_euler = (-d).to_track_quat('-Z', 'Y' if abs(d.z) < 0.99 else 'Y').to_euler()
        if abs(d.z) > 0.99:
            cam.rotation_euler = (Quaternion((0, 0, 1), 0) if d.z > 0 else Quaternion((0, 1, 0, 0))).to_euler()
        scene.render.filepath = os.path.join(OUT, f"{show.name}_{name}.png")
        bpy.ops.render.render(write_still=True)
