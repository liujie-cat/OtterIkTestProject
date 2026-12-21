"""Sculpt the two swimming skins after chest_fold creates the shape keys.

hindRing encodes the side by sign and stores 16 vertices per cross section.
Keep the socket (0) and the web (7 onwards) fixed. Unity measures the web
at startup and applies HindReachL/R over the moving part of the leg.
"""
import math
from mathutils import Vector


# Radius changes in millimetres and the section's tilt in degrees.
PROFILE = (
    (0, 0, 0, 0),
    (1, 1, 1, 10),
    (2.5, 2, 4, 18),
    (5, 3, 6.5, 34),
    (6, 5.5, 8.5, 55),
    (7, 7.5, 9, 69),
    (5, 5, 4, 78),
)


def sculpt(ob):
    mesh = ob.data
    assert not mesh.get('hind_volume'), "Hind volume already applied"
    rings = mesh.attributes['hindRing'].data
    local = ob.matrix_world.to_3x3().inverted()
    rest = [v.normal.copy() for v in mesh.vertices]
    normals = [n.vector.copy() for n in mesh.corner_normals]
    keys = mesh.shape_keys.key_blocks
    changed = set()
    for v, tag in zip(mesh.vertices, rings, strict=True):
        if not tag.value:
            continue
        i, j = divmod(abs(tag.value) - 1, 16)
        if i == 0 or i >= len(PROFILE):
            continue
        side = 1 if tag.value > 0 else -1
        theta = (j - 2) * math.pi / 8
        x, z = math.cos(theta), math.sin(theta)
        width, rear, front, tilt = PROFILE[i]
        lift = z * (rear if z > 0 else front)
        # Most of the width belongs to the outer leg. Keep the space for the tail.
        tilt = math.radians(tilt)
        shift = Vector((side * width * x * (0.65 if x < 0 else 1),
                        lift * math.cos(tilt), lift * math.sin(tilt)))
        # Leave a channel along the inner arc of the knee.
        fold = max(0.0, z)**3
        shift.y += fold * (0, .8, .3, -1, -1, -1.5, .5)[i]
        shift.z += fold * (0, 3, .3, -2, -2, -.5, 0)[i]
        # Relieve the medial skin that slides along the flank during flexion.
        inner = max(0, 1 - ((j - 8.25) / 4.7)**2)**2
        shift.x += side * inner * (0, 0, 1, 6, 10, 11, 7)[i]
        shift.z -= inner * (0, 0, 1, 3, 5, 5, 4)[i]
        shift.y -= inner * (0, 1, 2, 4, 6, 5, 1)[i]
        if i == 1:
            shift.z -= 8 * max(0, 1 - abs(j - 11.5) / 2.5)
        pocket = max(0, 1 - ((j - 6.5) / 3.5)**2)**2
        shift.z -= pocket * (0, -1, 0, 3.5, 5, 3.5, 1)[i]
        shift.y -= pocket * (0, -1, 0, 3.5, 3.5, 1.25, .5)[i]
        # Spread the diagonals through the inner pleat when the knee closes.
        seam = max(0, 1-abs(j-7.75)/3.5)**2
        shift.x += side * seam * (0, -2.5, -2, 2, 2, 0, 0)[i]
        shift.y += seam * (0, 1, .5, -.75, -1, 0, 0)[i]
        shift.z -= seam * (0, 0, .3, 1.75, 1, .5, 0)[i]
        shift = local @ (shift * .001)
        v.co += shift
        for key in keys:
            key.data[v.index].co += shift
        changed.add(v.index)

        # The outside follows the stride while the inner fold stays with the pelvis.
        suffix = '.l' if side > 0 else '.r'
        def transfer(source, target, share):
            a, b = ob.vertex_groups[source], ob.vertex_groups[target]
            w = next((g.weight for g in v.groups if g.group == a.index), 0)
            if w:
                a.add([v.index], w * (1 - share), 'REPLACE')
                b.add([v.index], w * share, 'ADD')
        if 2 <= i <= 6:
            outer = (.54 + .46 * x) * (1 - .8 * fold)
            transfer('root.x', 'thigh_stretch' + suffix, outer * (0, 0, .06, .12, .18, .22, .16)[i])
        if i in (5, 6):
            # Delay the foot's rotation until the heel.
            transfer('foot' + suffix, 'leg_stretch' + suffix, .24 if i == 5 else .18)
        assert len(v.groups) <= 4
    # Blend the skin over the hip flexion crease, keeping the tips and
    # muscle belly free. Work longitudinally along the existing quad strips.
    lookup = {tag.value: v.index for v, tag in zip(mesh.vertices, rings) if tag.value}
    for _ in range(2):
        points = [v.co.copy() for v in mesh.vertices]
        for tag, vid in lookup.items():
            i, j = divmod(abs(tag)-1, 16)
            if not 1 <= i <= 4:
                continue
            step = 16 if tag > 0 else -16
            groove = max(0, 1-abs(j-5.5)/4.5)
            thigh = max(0, 1-abs(j-11.5)/2.5)
            a = groove*(0, .2, .47, .55, .24)[i] + thigh*(0, .34, .24, .10, .05)[i]
            offset = ((points[lookup[tag-step]]+points[lookup[tag+step]])*.5-points[vid]) * a
            # Relax the transition from the inner thigh to the moving shin.
            around = max(0, 1-abs(j-8.5)/3.5) * (.40 if i in (2, 3) else .20)
            if around:
                offset += ((points[lookup[tag-1]]+points[lookup[tag+1]])*.5 - points[vid]) * around
            mesh.vertices[vid].co += offset
            for key in keys:
                key.data[vid].co += offset
    mesh.update()
    assert len(changed) == 2 * (len(PROFILE)-1) * 16
    # Preserve the authored coat normals and rotate only the altered loops.
    for loop in mesh.loops:
        i = loop.vertex_index
        if i in changed:
            normals[loop.index] = rest[i].rotation_difference(mesh.vertices[i].normal) @ normals[loop.index]
    mesh.normals_split_custom_set(normals)
    mesh.update()
    mesh['hind_volume'] = 1
    assert max((v.co - keys[0].data[v.index].co).length for v in mesh.vertices) < 1e-4
