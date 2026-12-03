"""Probe the sea otter's hind leg skinning: weight spread stats, weight-coloured and posed close-ups of the hips.

blender -b --factory-startup --python Tools/Analysis/leg_probe.py -- ArtSource/SeaOtter/sea_otter.blend <out_dir>
"""
import bpy, sys, os, math
from mathutils import Vector, Quaternion, Matrix

argv = [os.path.abspath(a) for a in sys.argv[sys.argv.index("--") + 1:]]
BLEND, OUT = argv[:2]
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=BLEND)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
obj = next(o for o in bpy.data.objects if o.type == 'MESH')
me = obj.data
M = arm.matrix_world
groups = {g.index: g.name for g in obj.vertex_groups}

def head(n): return M @ arm.data.bones[n].head_local
def tail(n): return M @ arm.data.bones[n].tail_local

H, K, A = head("c_thigh_b.l"), head("thigh_stretch.l"), head("leg_stretch.l")
L = (K - H).length + (A - K).length
print(f"hip {tuple(round(x, 3) for x in H)} knee {tuple(round(x, 3) for x in K)} ankle {tuple(round(x, 3) for x in A)} leg {L:.3f}")

def seg_dist(p, a, b):
    ab = b - a
    t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
    return (p - (a + ab * t)).length

world = [obj.matrix_world @ v.co for v in me.vertices]
for bone in ("c_thigh_b.l", "thigh_stretch.l", "leg_stretch.l", "root.x", "c_tail_00.x", "c_tail_01.x"):
    gi = obj.vertex_groups[bone].index
    a, b = head(bone), tail(bone)
    rows = []
    for v, p in zip(me.vertices, world):
        w = next((g.weight for g in v.groups if g.group == gi), 0.0)
        if w > 0.05:
            rows.append((w, seg_dist(p, a, b), p))
    far = [r for r in rows if r[0] > 0.2 and r[1] > (0.08 if bone == "root.x" else 0.04)]
    mid = [r for r in rows if r[0] > 0.1 and abs(r[2].x) < 0.02]
    print(f"{bone:16s} verts w>0.05 {len(rows):4d}  w>0.2 & >4cm from bone {len(far):3d}  w>0.1 within 2cm of midline {len(mid):3d}"
          + (f"  max dist {max(r[1] for r in rows) * 100:.1f} cm" if rows else ""))
    for w, d, p in sorted(far, key=lambda r: -r[1])[:6]:
        print(f"      w {w:.2f} dist {d * 100:.1f} cm at ({p.x * 100:.1f}, {p.y * 100:.1f}, {p.z * 100:.1f}) cm")

# weight colours: red thigh, green shin, blue foot, white = body
attr = me.color_attributes.new("legw", 'FLOAT_COLOR', 'POINT')
ids = {n: obj.vertex_groups[n].index for n in ("c_thigh_b.l", "thigh_stretch.l", "leg_stretch.l", "foot.l", "toes_01.l")}
for v in me.vertices:
    w = {g.group: g.weight for g in v.groups}
    r = w.get(ids["c_thigh_b.l"], 0)
    g = w.get(ids["thigh_stretch.l"], 0)
    b = w.get(ids["leg_stretch.l"], 0) + w.get(ids["foot.l"], 0) + w.get(ids["toes_01.l"], 0)
    rest = max(0.0, 1 - r - g - b)
    attr.data[v.index].color = (r + 0.8 * rest, g + 0.8 * rest, b + 0.8 * rest, 1)
me.color_attributes.active_color = attr

scene = bpy.context.scene
scene.render.engine = 'BLENDER_WORKBENCH'
scene.display.shading.light = 'STUDIO'
scene.display.shading.show_specular_highlight = False
scene.render.resolution_x, scene.render.resolution_y = 800, 700
if scene.world is None:
    scene.world = bpy.data.worlds.new("w")
scene.world.color = (0.62, 0.70, 0.64)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
cam.data.type = 'ORTHO'
scene.collection.objects.link(cam)
scene.camera = cam
look = H + Vector((0, 0.02, -0.03))

def shoot(name, d, scale=0.22):
    d = Vector(d).normalized()
    cam.data.ortho_scale = scale
    cam.location = look + d * 1.0
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Z' if abs(d.z) < 0.9 else 'Y').to_euler()
    scene.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)

def views(prefix):
    shoot(prefix + "_side", (1, 0, 0))
    shoot(prefix + "_below", (0.0, 0.0, -1), scale=0.3)
    shoot(prefix + "_back", (0.25, 1, -0.2))

def set_dir(name, want):
    """Swing a pose bone (and its children) so its head->tail points along want (world)."""
    bpy.context.view_layer.update()
    pb = arm.pose.bones[name]
    cur = (M @ pb.tail - M @ pb.head).normalized()
    q = cur.rotation_difference(want.normalized())
    R = M.to_3x3().inverted() @ q.to_matrix() @ M.to_3x3()
    mat = pb.matrix.copy()
    loc = mat.translation.copy()
    mat = (R.to_4x4() @ Matrix.Translation(-loc) @ mat)
    mat.translation = loc
    pb.matrix = mat
    bpy.context.view_layer.update()

def pose_leg(reach, angle, out, lean):
    """Ankle at reach leg lengths from the hip joint, angle (deg) from straight back toward the belly, the knee
    toward the runtime's pole, the foot standing up toward the belly leaning back by lean (deg)."""
    for pb in arm.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    back, belly, outward = Vector((0, 1, 0)), Vector((0, 0, -1)), Vector((1, 0, 0))
    a = math.radians(angle)
    ankle = H + L * (reach * (back * math.cos(a) + belly * math.sin(a)) + outward * out)
    pole = H + L * (-back * 0.6 + belly * 1.0 + outward * 0.15)
    l1, l2 = (K - H).length, (A - K).length
    d = min((ankle - H).length, l1 + l2 - 1e-4)
    axis = (ankle - H).normalized()
    x = (l1 * l1 - l2 * l2 + d * d) / (2 * d)
    h = math.sqrt(max(0.0, l1 * l1 - x * x))
    side = (pole - H) - axis * (pole - H).dot(axis)
    knee = H + axis * x + side.normalized() * h
    set_dir("c_thigh_b.l", knee - H)
    set_dir("thigh_stretch.l", ankle - knee)
    t = math.radians(lean)
    up = belly * math.cos(t) + back * math.sin(t)
    shin = (ankle - knee).normalized()
    set_dir("leg_stretch.l", (shin + up).normalized())
    set_dir("foot.l", up)
    set_dir("toes_01.l", up)

scene.display.shading.color_type = 'VERTEX'
views("weights_rest")
pose_leg(0.45, 60, 0.12, -35)
views("weights_tuck")
scene.display.shading.color_type = 'TEXTURE'
views("tex_tuck")
pose_leg(0.97, 40, 0.12, 35)
views("tex_stretch")
scene.display.shading.color_type = 'VERTEX'
views("weights_stretch")
print("probe done", OUT)
