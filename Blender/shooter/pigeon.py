"""Turns Models/pigeon/pigeon_3.glb ("Pigeon 3" by tomkranis, CC-BY-4.0) into a rigged game bird.

Run:  blender -b --factory-startup --python pigeon.py -- <output_dir>

The body, its edges and its texture stay as the artist made them. This adds a skeleton, spread wings cut from the
wing artwork that is already in the texture, and a "Fly" shape that tucks the folded wings away in the air.
Faces -Y in Blender, which becomes +Z (forward) in Unity. The bird is about 1.1 m long in the game.
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.geometry import delaunay_2d_cdt

HERE = os.path.dirname(os.path.abspath(__file__))
SOURCE = os.path.join(HERE, "..", "..", "Models", "pigeon", "pigeon_3.glb")
SCALE = 0.08
CENTRE_Y = 1.8      # moves the feet under the origin
TEX = 1024

# Wing outline in texture pixels, traced round the left spread wing. Both wings use it, mirrored.
OUTLINE = [(284, 396), (281, 378), (262, 360), (240, 342), (229, 318), (225, 298), (207, 260), (198, 232), (184, 200),
           (160, 160), (126, 112), (104, 62), (82, 10), (98, 24), (102, 0), (118, 12), (126, 1), (142, 14), (147, 3),
           (168, 29), (190, 32), (206, 48), (217, 53), (224, 68), (240, 71), (262, 87), (276, 92), (290, 110),
           (310, 118), (326, 140), (340, 148), (358, 170), (376, 169), (386, 182), (395, 204), (405, 220), (424, 242),
           (438, 250), (440, 264), (456, 284), (459, 310), (452, 362), (425, 366), (385, 382), (335, 404), (312, 396)]
WING_SCALE = 0.0265
SHOULDER = Vector((1.3, -2.6, 6.2))
SPAN = [0.0, 0.36, 0.68, 1.0]   # shoulder, elbow, wrist, tip


def smooth(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- source mesh

def load():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=SOURCE)
    parts = {}
    for o in [o for o in bpy.data.objects if o.type == "MESH"]:
        o.data.transform(o.matrix_world)
        o.parent = None
        o.matrix_world = Matrix()
        parts["body" if len(o.data.polygons) > 500 else "eyes"] = o
    for o in [o for o in bpy.data.objects if o.type == "EMPTY"]:
        bpy.data.objects.remove(o)
    return parts["body"], parts["eyes"]


def pixels(img):
    w, h = img.size
    a = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(h, w, 4)[::-1].copy()  # row 0 at the top


def build_texture(eyes):
    """The artist's texture, with the small eye texture placed in an empty corner so one material does it all."""
    images = {i.size[0]: i for i in bpy.data.images if i.size[0]}
    tex, eye = pixels(images[1024]), pixels(images[256]).reshape(64, 4, 64, 4, 4).mean((1, 3))
    back = tex[600, 512]
    empty = (np.abs(tex - tex[2, 600]).max(axis=2) < 0.05).astype(np.int32)
    total = np.pad(empty.cumsum(0).cumsum(1), ((1, 0), (1, 0)))
    n = 72
    spots = total[n:, n:] - total[:-n, n:] - total[n:, :-n] + total[:-n, :-n]
    y, x = np.argwhere(spots == n * n)[0] if (spots == n * n).any() else (None, None)
    if y is None:
        raise SystemExit("no empty corner for the eye texture")
    tex[y:y + n, x:x + n] = np.pad(eye, ((4, 4), (4, 4), (0, 0)), mode="edge")
    uv = eyes.data.uv_layers[0].data
    for d in uv:
        d.uv = ((x + 4 + d.uv.x * 64) / TEX, 1 - (y + 4 + (1 - d.uv.y) * 64) / TEX)

    # Bleed wing colours outward a little, so no background blue shows on the feather edges at a distance.
    yy, xx = np.mgrid[0:TEX, 0:TEX]
    mask = np.zeros((TEX, TEX), bool)
    j = len(OUTLINE) - 1
    for i in range(len(OUTLINE)):
        (xi, yi), (xj, yj) = OUTLINE[i], OUTLINE[j]
        if yi != yj:
            mask ^= ((yi > yy) != (yj > yy)) & (xx < (xj - xi) * (yy - yi) / (yj - yi) + xi)
        j = i
    background = np.abs(tex - tex[2, 600]).max(axis=2) < 0.12
    allowed = background | mask
    mask &= ~background
    for _ in range(3):  # drop the blended edge pixels, then grow clean feather colour back over them
        mask &= np.roll(mask, 1, 0) & np.roll(mask, -1, 0) & np.roll(mask, 1, 1) & np.roll(mask, -1, 1)
    for _ in range(14):
        total_c, count = np.zeros_like(tex), np.zeros((TEX, TEX, 1), np.float32)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            m = np.roll(mask, (dy, dx), (0, 1))[..., None]
            total_c += np.roll(tex, (dy, dx), (0, 1)) * m
            count += m
        grow = (count[..., 0] > 0) & ~mask & allowed
        tex[grow] = (total_c / np.maximum(count, 1))[grow]
        mask |= grow
    img = bpy.data.images.new("Pigeon", TEX, TEX, alpha=False)
    img.pixels.foreach_set(tex[::-1].ravel())
    img.filepath_raw = os.path.join(OUT, "Pigeon.png")
    img.file_format = "PNG"
    img.save()
    return img


# ---------------------------------------------------------------- spread wings

def wing_frame():
    front, rear = Vector((284, 392)), Vector((452, 360))
    back = (rear - front).normalized()
    out = Vector((back.y, -back.x))
    if out.dot(Vector((82, 10)) - front) < 0:
        out = -out
    a = math.radians(9)  # sweep the wing back a little
    back, out = back * math.cos(a) - out * math.sin(a), out * math.cos(a) + back * math.sin(a)
    return front, back, out


def make_wing(side):
    """Both faces of one spread wing, lying flat and slightly arched. side is +1 for the bird's -X... +X half."""
    front, back, out = wing_frame()
    pts = [Vector(p) for p in OUTLINE]
    length = max((p - front).dot(out) for p in pts)
    inner = []
    for s in (0.12, 0.24, 0.36, 0.46, 0.57, 0.68, 0.8):
        for c in (28, 62, 98, 130):
            p = front + out * (s * length) + back * (c - 70 * s * s)
            inner.append(p)

    def inside(p, margin):
        hit, j = False, len(pts) - 1
        for i in range(len(pts)):
            a, b = pts[i], pts[j]
            if (a.y > p.y) != (b.y > p.y) and p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x:
                hit = not hit
            ab = b - a
            t = max(0, min(1, (p - a).dot(ab) / ab.length_squared))
            if (a + ab * t - p).length < margin:
                return False
            j = i
        return hit

    inner = [p for p in inner if inside(p, 9)]
    n = len(pts)
    verts, _, faces, *_ = delaunay_2d_cdt([p.copy() for p in pts + inner], [(i, (i + 1) % n) for i in range(n)], [list(range(n))], 1, 1e-4)

    me = bpy.data.meshes.new("Wing")
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    where = {}
    for layer in (0, 1):  # top, underside
        for i, p in enumerate(verts):
            s, c = (p - front).dot(out) / length, (p - front).dot(back)
            arch = 0.55 * math.sin(math.pi * min(1, max(0, c / 170))) * (1 - 0.6 * s)
            co = SHOULDER + Vector((s * length * WING_SCALE, c * WING_SCALE, arch - (0.05 if layer else 0)))
            v = bm.verts.new((co.x * side, co.y, co.z))
            where[layer, i] = v
        for f in faces:
            order = [where[layer, i] for i in f]
            co = [v.co for v in order]
            up = (co[1] - co[0]).cross(co[2] - co[0]).z > 0
            idx = list(f)
            if up != (layer == 0):
                idx.reverse()
            face = bm.faces.new([where[layer, i] for i in idx])
            face.smooth = True
            for loop, i in zip(face.loops, idx):
                loop[uvl].uv = (verts[i].x / TEX, 1 - verts[i].y / TEX)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new("Wing" + ("L" if side > 0 else "R"), me)
    bpy.context.scene.collection.objects.link(o)
    tag = "L" if side > 0 else "R"
    groups = [o.vertex_groups.new(name=f"Wing{k}.{tag}") for k in (1, 2, 3)]
    for v in me.vertices:
        s = (abs(v.co.x) - SHOULDER.x) / (length * WING_SCALE)
        b = smooth(SPAN[1] - 0.08, SPAN[1] + 0.08, s)
        c = smooth(SPAN[2] - 0.08, SPAN[2] + 0.08, s)
        for g, w in zip(groups, (1 - b, b * (1 - c), b * c)):
            if w > 0.001:
                g.add([v.index], w, "REPLACE")
    return o, length * WING_SCALE


# ---------------------------------------------------------------- body weights and the flying shape

def fold_vertices(body):
    """Vertices of the folded wings, found by which part of the texture they use."""
    me, uv = body.data, body.data.uv_layers[0].data
    fold = set()
    for p in me.polygons:
        px = [(uv[i].uv.x * TEX, (1 - uv[i].uv.y) * TEX) for i in p.loop_indices]
        x, y = sum(a for a, _ in px) / len(px), sum(b for _, b in px) / len(px)
        co = p.center
        if y < 595 and abs(co.x) > 0.05 and co.z > 2.2 and (x < 455 or 470 < x < 910) and not (285 < x < 640 and y < 158 and co.z < 1) and co.y > -5:
            legs = (x < 170 and y > 535) or (180 < x < 345 and y > 515 and abs(co.x) < 0.85 and co.z < 3.8)
            if not legs:
                fold.update(p.vertices)
    where = {tuple(round(c, 3) for c in me.vertices[i].co) for i in fold}
    return {v.index for v in me.vertices if tuple(round(c, 3) for c in v.co) in where}


def leg_vertices(body):
    me = body.data
    ids = {}
    weld = [ids.setdefault(tuple(round(c, 3) for c in v.co), len(ids)) for v in me.vertices]
    par = list(range(len(ids)))

    def find(a):
        while par[a] != a:
            par[a] = par[par[a]]
            a = par[a]
        return a
    for e in me.edges:
        par[find(weld[e.vertices[0]])] = find(weld[e.vertices[1]])
    size = {}
    for v in me.vertices:
        size.setdefault(find(weld[v.index]), []).append(v.index)
    small = sorted(size.values(), key=lambda s: max(me.vertices[i].co.z for i in s))[:2]
    return set(small[0]) | set(small[1])


def body_weights(body, fold, legs):
    me = body.data
    g = {n: body.vertex_groups.new(name=n) for n in ("Body", "Neck", "Head", "Tail", "Leg.L", "Leg.R", "Foot.L", "Foot.R")}
    a, b = Vector((0, -2.7, 5.9)), Vector((0, -4.5, 8.9))
    for v in me.vertices:
        c = v.co
        w = {}
        if v.index in legs:
            t = "L" if c.x > 0 else "R"
            k = smooth(1.5, 2.1, c.z)
            w["Leg." + t], w["Foot." + t] = k, 1 - k
        else:
            t = (Vector((0, c.y, c.z)) - a).dot(b - a) / (b - a).length_squared
            neck, head = smooth(-0.05, 0.55, t), smooth(0.6, 1.0, t)
            tail = smooth(1.4, 2.8, c.y)
            if v.index in fold:
                neck = head = 0
                tail = 0
            w["Head"], w["Neck"] = head, neck * (1 - head)
            w["Tail"] = tail
            w["Body"] = max(0, 1 - sum(w.values()))
        for n, x in w.items():
            if x > 0.001:
                g[n].add([v.index], x, "REPLACE")


def lift_tail(body, fold, legs):
    """The original tail hangs lower than the feet. Raise it so the bird can stand on flat ground."""
    pivot, me = Vector((0, 1.7, 2.9)), body.data
    for v in me.vertices:
        if v.index in fold or v.index in legs:
            continue
        w = smooth(1.2, 3.0, v.co.y)
        if w:
            v.co = pivot + Matrix.Rotation(math.radians(24 * w), 4, "X") @ (v.co - pivot)


def fly_shape(body, fold):
    """Draw the folded wings in against the body, so only the spread wings show in the air."""
    body.shape_key_add(name="Basis")
    key = body.shape_key_add(name="Fly")
    key.value = 0
    for i in fold:
        c = body.data.vertices[i].co
        back = smooth(-1.5, 2.0, c.y)
        y = c.y if c.y < 0 else c.y * 0.22
        z = c.z + (c.y - y) * 0.36
        z = z + (4.2 - z) * 0.5 * back
        key.data[i].co = (c.x * (0.86 - 0.3 * back), y, z)


# ---------------------------------------------------------------- skeleton

def make_rig(wing_length):
    arm = bpy.data.armatures.new("PigeonRig")
    rig = bpy.data.objects.new("PigeonRig", arm)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")

    def bone(name, head, tail, parent=None):
        b = arm.edit_bones.new(name)
        b.head, b.tail = head, tail
        b.parent = arm.edit_bones.get(parent) if parent else None
        b.use_deform = True
        return b
    bone("Body", (0, -0.6, 4.6), (0, 1.0, 3.6))
    bone("Neck", (0, -2.7, 5.9), (0, -4.0, 8.0), "Body")
    bone("Head", (0, -4.3, 8.6), (0, -5.6, 10.2), "Neck")
    bone("Tail", (0, 1.7, 2.9), (0, 6.2, 1.2), "Body")
    for t, s in (("L", 1), ("R", -1)):
        bone("Leg." + t, (0.75 * s, -1.0, 3.5), (0.85 * s, -0.4, 1.9), "Body")
        bone("Foot." + t, (0.85 * s, -0.4, 1.9), (0.95 * s, -1.6, 0.4), "Leg." + t)
        at = [Vector(((SHOULDER.x + wing_length * k) * s, SHOULDER.y + 0.5, SHOULDER.z)) for k in SPAN]
        for k in (1, 2, 3):
            bone(f"Wing{k}.{t}", at[k - 1], at[k], "Body" if k == 1 else f"Wing{k - 1}.{t}")
    # Where a gun sits: on the harness, above the right shoulder and clear of the wing.
    m = bone("Mount", (-1.8, -1.9, 7.35), (-1.8, -3.4, 7.35), "Body")
    m.use_deform = False
    bpy.ops.object.mode_set(mode="OBJECT")
    return rig


def make_harness(body, legs):
    """Two straps that follow the body, and the rail a gun clips to. Hidden while a bird is unarmed."""
    from mathutils.bvhtree import BVHTree
    me = body.data
    faces = [p.vertices for p in me.polygons if not legs.intersection(p.vertices)]
    ground, air = (BVHTree.FromPolygons([v.co for v in k.data], faces) for k in me.shape_keys.key_blocks)
    bm = bmesh.new()
    flying = bm.verts.layers.shape.new("Fly")

    def strap(centre, tilt, width):
        turn = Matrix.Rotation(math.radians(tilt), 4, "X")
        rows = []
        for k in range(28):
            a = k * math.tau / 28
            out = turn @ Vector((math.cos(a), 0, math.sin(a)))
            # Come in from outside so the strap lies over the folded wings.
            hits = [t.ray_cast(centre + out * 9, -out)[0] or centre + out * 2 for t in (ground, air)]
            across = turn @ Vector((0, width / 2, 0))
            row = []
            for lift, s in ((0.02, -1), (0.14, -1), (0.14, 1), (0.02, 1)):
                v = bm.verts.new(hits[0] + out * lift + across * s)
                v[flying] = hits[1] + out * lift + across * s
                row.append(v)
            rows.append(row)
        for a, b in zip(rows, rows[1:] + rows[:1]):
            for i in range(4):
                bm.faces.new((a[i], a[(i + 1) % 4], b[(i + 1) % 4], b[i]))
    strap(Vector((0, -1.75, 5.1)), -14, 0.5)
    strap(Vector((0, 0.2, 4.3)), -26, 0.4)

    def block(lo, hi):
        lo, hi = Vector(lo), Vector(hi)
        made = bmesh.ops.create_cube(bm, size=1, matrix=Matrix.Translation((lo + hi) / 2) @ Matrix.Diagonal((*(hi - lo), 1)))
        bmesh.ops.bevel(bm, geom=list({e for v in made["verts"] for e in v.link_edges}), offset=0.05, segments=1, affect="EDGES")
        for v in bm.verts:
            if v[flying].length == 0:
                v[flying] = v.co
    block((-2.2, -2.4, 6.7), (-1.3, 0.3, 7.0))
    block((-1.98, -2.7, 6.98), (-1.62, 0.2, 7.3))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        for l in f.loops:
            l[uv].uv = (l.vert.co.x * 0.25, (l.vert.co.y + l.vert.co.z) * 0.25)
    mesh = bpy.data.meshes.new("PigeonHarness")
    air_points = [v[flying].copy() for v in bm.verts]
    bm.verts.layers.shape.remove(flying)
    bm.to_mesh(mesh)
    bm.free()
    o = bpy.data.objects.new("PigeonHarness", mesh)
    o.shape_key_add(name="Basis")
    key = o.shape_key_add(name="Fly")
    key.value = 0
    for i, at in enumerate(air_points):
        key.data[i].co = at
    mat = bpy.data.materials.new("GunBlack")
    mat.use_nodes = True
    next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.012, 0.014, 0.017, 1)
    mesh.materials.append(mat)
    bpy.context.scene.collection.objects.link(o)
    o.vertex_groups.new(name="Body").add(range(len(mesh.vertices)), 1, "REPLACE")
    return o


def build():
    body, eyes = load()
    img = build_texture(eyes)
    fold, legs = fold_vertices(body), leg_vertices(body)
    lift_tail(body, fold, legs)
    body_weights(body, fold, legs)
    fly_shape(body, fold)
    head = eyes.vertex_groups.new(name="Head")
    head.add(range(len(eyes.data.vertices)), 1, "REPLACE")
    eyes.data.uv_layers[0].name = body.data.uv_layers[0].name = "UVMap"
    harness = make_harness(body, legs)
    (left, length), (right, _) = make_wing(1), make_wing(-1)

    mat = bpy.data.materials.new("Pigeon")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.7
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    for o in (body, eyes, left, right):
        o.data.materials.clear()
        o.data.materials.append(mat)

    # Body and wings are separate meshes: wings are only drawn in the air.
    bpy.ops.object.select_all(action="DESELECT")
    for o in (body, eyes):
        o.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    body.name = body.data.name = "PigeonBody"
    bpy.ops.object.select_all(action="DESELECT")
    for o in (left, right):
        o.select_set(True)
    bpy.context.view_layer.objects.active = left
    bpy.ops.object.join()
    left.name = left.data.name = "PigeonWings"
    rig = make_rig(length)

    move = Matrix.Scale(SCALE, 4) @ Matrix.Translation((0, CENTRE_Y, 0))
    for o in (body, left, harness):
        o.data.transform(move, shape_keys=True)
        o.data.update()
        o.parent = rig
        o.modifiers.new("Rig", "ARMATURE").object = rig
    rig.data.transform(move)
    return rig, body, left


if __name__ == "__main__":
    OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
    os.makedirs(OUT, exist_ok=True)
    rig, body, wings = build()
    print("TRIANGLES body", sum(len(p.vertices) - 2 for p in body.data.polygons),
          "wings", sum(len(p.vertices) - 2 for p in wings.data.polygons))
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "Pigeon.blend"))
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "Pigeon.fbx"), use_selection=True, object_types={"ARMATURE", "MESH"},
                             add_leaf_bones=False, bake_anim=False, axis_forward="-Z", axis_up="Y",
                             apply_scale_options="FBX_SCALE_ALL", mesh_smooth_type="FACE", use_armature_deform_only=False)
