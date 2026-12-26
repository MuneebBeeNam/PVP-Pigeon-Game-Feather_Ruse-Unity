"""Pictures for the touch buttons, and the app icon. Pigeons are the game's own model in different poses.

Run after pigeon.py and guns.py:  blender -b --factory-startup --python icons.py -- <output_dir> [ui|app]
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit


# ---------------------------------------------------------------- the pigeon

def pose(**turns):
    """Turn bones about the world axes: X is nod, Y is roll, Z is swing. A dot in a bone name is written as __."""
    rig = bpy.data.objects["PigeonRig"]
    for b in rig.pose.bones:
        b.matrix_basis = Matrix()
    for name, (x, y, z) in turns.items():
        b = rig.pose.bones[name.replace("__", ".")]
        rest = b.bone.matrix_local.to_3x3()
        b.matrix_basis = (rest.inverted() @ Euler([math.radians(a) for a in (x, y, z)]).to_matrix() @ rest).to_4x4()
    bpy.context.view_layer.update()


def dress(wings=False, harness=False):
    for name, on in (("PigeonWings", wings), ("PigeonHarness", harness)):
        bpy.data.objects[name].hide_render = not on
    for name in ("PigeonBody", "PigeonHarness"):
        keys = bpy.data.objects[name].data.shape_keys.key_blocks
        keys["Fly"].value = 1 if wings else 0


def camera(way, up=(0, 0, 1), lens=None):
    scene = bpy.context.scene
    cam = scene.camera
    if cam is None:
        cam = bpy.data.objects.new("Eye", bpy.data.cameras.new("Eye"))
        scene.collection.objects.link(cam)
        scene.camera = cam
    back = Vector(way).normalized()
    side = Vector(up).cross(back).normalized()
    cam.matrix_world = Matrix((side, back.cross(side), back)).transposed().to_4x4()
    cam.data.type = "PERSP" if lens else "ORTHO"
    if lens:
        cam.data.lens = lens
    return cam


def fit(cam, objects, room=1.1):
    """Point a flat camera so the objects just fill the picture."""
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    turn = cam.matrix_world.to_3x3().transposed()
    points = []
    for o in objects:
        seen = o.evaluated_get(graph)
        points += [turn @ (seen.matrix_world @ v.co) for v in seen.data.vertices]
    low = Vector(min(p[i] for p in points) for i in range(3))
    high = Vector(max(p[i] for p in points) for i in range(3))
    middle = (low + high) / 2
    middle.z = high.z + 2
    cam.location = cam.matrix_world.to_3x3() @ middle
    cam.data.ortho_scale = max(high.x - low.x, high.y - low.y) * room


def flat(size=192):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    shading = scene.display.shading
    shading.light, shading.color_type, shading.single_color = "FLAT", "SINGLE", (1, 1, 1)
    scene.display.render_aa = "16"
    scene.view_settings.view_transform = "Standard"
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"


def shoot(name):
    bpy.context.scene.render.filepath = os.path.join(kit.OUT, name + ".png")
    bpy.ops.render.render(write_still=True)


def pigeons():
    bpy.ops.wm.open_mainfile(filepath=os.path.join(kit.OUT, "Pigeon.blend"))
    flat()
    body, wings = bpy.data.objects["PigeonBody"], bpy.data.objects["PigeonWings"]
    dress()
    pose()
    fit(camera((-1, 0, 0)), [body])
    shoot("IconHide")
    pose(Body=(26, 0, 0), Neck=(62, 0, 0), Head=(8, 0, 0), Leg__L=(-26, 0, 0), Leg__R=(-26, 0, 0), Tail=(-10, 0, 0))
    fit(camera((-1, 0, 0)), [body])
    shoot("IconPeck")
    dress(wings=True)
    pose(Body=(-14, 0, 0), Leg__L=(55, 0, 0), Leg__R=(55, 0, 0), Wing1__L=(0, -34, 0), Wing1__R=(0, 34, 0), Wing2__L=(0, 14, 0), Wing2__R=(0, -14, 0),
         Wing3__L=(0, 16, 0), Wing3__R=(0, -16, 0))
    fit(camera((-0.34, 0.5, 0.95)), [body, wings])
    shoot("IconFlap")


# ---------------------------------------------------------------- plain signs

def sign(name, *shapes):
    """Flat shapes in a square from -1 to 1. Each is a list of outlines."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    flat(160)
    points, faces = [], []
    for quad in shapes:
        faces.append(range(len(points), len(points) + len(quad)))
        points += [(x, y, 0) for x, y in quad]
    me = bpy.data.meshes.new(name)
    me.from_pydata(points, [], [list(f) for f in faces])
    bpy.context.scene.collection.objects.link(bpy.data.objects.new(name, me))
    cam = camera((0, 0, 1), up=(0, 1, 0))
    cam.location = (0, 0, 3)
    cam.data.ortho_scale = 2.1
    shoot(name)


def ring(r, width, start=0, end=360, step=5):
    out = []
    n = max(1, round((end - start) / step))
    for i in range(n):
        a, b = (math.radians(start + (end - start) * k / n) for k in (i, i + 1))
        out.append([(math.cos(t) * q, math.sin(t) * q) for t, q in ((a, r), (b, r), (b, r - width), (a, r - width))])
    return out


def disc(r, n=40):
    return [(math.cos(2 * math.pi * i / n) * r, math.sin(2 * math.pi * i / n) * r) for i in range(n)]


def box(x0, y0, x1, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def turned(shape, degrees, at=(0, 0), scale=1.0):
    c, s = math.cos(math.radians(degrees)) * scale, math.sin(math.radians(degrees)) * scale
    return [(x * c - y * s + at[0], x * s + y * c + at[1]) for x, y in shape]


def signs():
    nose = [(-0.2, 0.18)] + [(0.2 * math.cos(math.radians(a)), 0.18 + 0.6 * math.sin(math.radians(a)) ** 0.8) for a in range(6, 175, 8)]
    nose = [(0.2, 0.18)] + nose[1:] + [(-0.2, 0.18)]
    round_ = [nose, box(-0.2, -0.62, 0.2, 0.1), box(-0.24, -0.8, 0.24, -0.69)]
    sign("IconFire", *[turned(s, -38, (x, y), 0.92) for s in round_ for x, y in ((-0.4, 0.12), (0.06, 0.0), (0.52, -0.12))])
    arrow = [(0, 0.36), (0.44, 0), (0, -0.36)]
    turn = []
    for a in (0, 180):
        turn += [turned(q, a) for q in ring(0.82, 0.2, 40, 172)]
        turn.append(turned(turned(arrow, -52, (0.72 * math.cos(math.radians(40)), 0.72 * math.sin(math.radians(40)))), a))
    sign("IconReload", *turn, *[turned(s, 0, (0, 0.02), 0.52) for s in round_])
    ticks = [turned(box(-0.055, 0.2, 0.055, 0.98), a) for a in (0, 90, 180, 270)]
    sign("IconZoom", *ring(0.78, 0.14), *ticks, disc(0.09))
    sign("IconMenu", box(-0.52, -0.62, -0.16, 0.62), box(0.16, -0.62, 0.52, 0.62))
    teeth = [turned([(-0.2, 0.6), (0.2, 0.6), (0.14, 0.95), (-0.14, 0.95)], a) for a in range(0, 360, 45)]
    sign("IconSettings", *ring(0.7, 0.36), *teeth)
    sign("IconTick", [(-0.8, 0.02), (-0.56, 0.26), (-0.2, -0.1), (-0.2, -0.58)], [(-0.2, -0.58), (-0.2, -0.1), (0.6, 0.7), (0.84, 0.46)])
    sign("IconSkip", [(-0.8, 0.6), (-0.02, 0), (-0.8, -0.6)], [(0.0, 0.6), (0.78, 0), (0.0, -0.6)])


# ---------------------------------------------------------------- the app icon

def app():
    bpy.ops.wm.open_mainfile(filepath=os.path.join(kit.OUT, "Pigeon.blend"))
    with bpy.data.libraries.load(os.path.join(kit.OUT, "Guns.blend")) as (src, dst):
        dst.objects = ["RocketLauncher"]
    gun = dst.objects[0]
    scene = bpy.context.scene
    scene.collection.objects.link(gun)
    dress(harness=True)
    pose(Neck=(-2, 0, 8), Head=(2, 0, 14))
    rig = bpy.data.objects["PigeonRig"]
    gun.matrix_world = Matrix.Translation(rig.pose.bones["Mount"].head) @ Euler((math.radians(-7), 0, 0)).to_matrix().to_4x4()

    def light(kind, at, power, color, size=1.0):
        data = bpy.data.lights.new("Light", kind)
        data.energy, data.color = power, color
        if kind == "AREA":
            data.size = size
        o = bpy.data.objects.new("Light", data)
        o.location = at
        o.rotation_euler = (Vector((0, -0.05, 0.6)) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(o)
    light("AREA", (1.9, -2.2, 2.0), 95, (1, 0.93, 0.84), 1.4)
    light("AREA", (-2.4, -0.8, 1.2), 60, (0.45, 0.62, 1), 1.6)
    light("AREA", (0.6, 2.2, 1.8), 170, (1, 0.62, 0.3), 1.0)       # a warm edge from behind
    world = scene.world or bpy.data.worlds.new("World")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.35, 0.4, 0.55, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.5

    scene.render.engine = "CYCLES"
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "Standard"
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 1024
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    cam = camera((0.8, -1, 0.06), lens=51)
    centre = Vector((-0.02, -0.16, 0.62))
    cam.location = centre + cam.matrix_world.to_3x3() @ Vector((0, 0, 1.95))
    shoot("AppFront")
    compose()


def save(name, data):
    h, w = data.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.pixels.foreach_set(data.astype(np.float32)[::-1].ravel())
    img.filepath_raw = os.path.join(kit.OUT, name + ".png")
    img.file_format = "PNG"
    img.save()


def compose():
    """Android cuts its own shape from a back and a front picture. Older launchers and the start screen get finished ones."""
    img = bpy.data.images.load(os.path.join(kit.OUT, "AppFront.png"))
    n = img.size[0]
    front = np.empty(n * n * 4, np.float32)
    img.pixels.foreach_get(front)
    front = front.reshape(n, n, 4)[::-1]
    p = (np.arange(n) + 0.5) / n * 2 - 1
    x, y = np.meshgrid(p, p)
    r, a = np.hypot(x, y + 0.05), np.arctan2(y + 0.05, x)
    rays = np.clip(np.sin(a * 14) * r * 40 + 0.5, 0, 1) * 0.1
    back = kit.mix(kit.hexcol("ffc46b")[None, None], kit.hexcol("c8432b")[None, None], np.clip(r * 1.15 - rays - 0.05, 0, 1))
    back = np.dstack([back, np.ones((n, n))])
    save("AppBack", back)
    k = front[..., 3:]
    save("AppMono", np.dstack([np.ones((n, n, 3)), front[..., 3]]))    # for phones that tint icons
    whole = np.dstack([front[..., :3] * k + back[..., :3] * (1 - k), np.ones((n, n))])
    cut = n // 6
    whole = whole[cut:n - cut, cut:n - cut]
    save("AppIcon", whole)
    m = whole.shape[0]
    p = np.arange(m) + 0.5 - m / 2
    away = np.hypot(*np.meshgrid(p, p))
    save("AppIconRound", np.dstack([whole[..., :3], np.clip(m / 2 - away, 0, 1)]))


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    kit.OUT = os.path.abspath(args[0])
    part = args[1] if len(args) > 1 else "all"
    if part != "app":
        pigeons()
        signs()
    if part != "ui":
        app()
