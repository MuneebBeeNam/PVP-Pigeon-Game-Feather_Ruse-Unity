"""Feather Ruse: builds every game model from scratch in Blender.

Run:  blender -b --factory-startup --python build_models.py -- <output_dir> [preview.png]

Models are authored Z-up and facing -Y, which becomes +Z (forward) in Unity.
Everything samples one palette texture, so a whole scene shares one material.
"""
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

ARGS = sys.argv[sys.argv.index("--") + 1:]
OUT = os.path.abspath(ARGS[0])
PREVIEW = os.path.abspath(ARGS[1]) if len(ARGS) > 1 else None
os.makedirs(OUT, exist_ok=True)

PALETTE = {
    "snow": "EAF2F8", "snow_shade": "BFD3E6", "ice": "9FD4E8", "eye": "1B2233",
    "bird": "7C8BA1", "bird_light": "B4C0CE", "bird_dark": "4A5468", "beak": "F0A04B",
    "wood": "9A6642", "wood_dark": "5C3A29", "red": "C8393B", "green": "2F7D5B",
    "green_light": "4F9E6D", "gold": "F4C04E", "cream": "F5E6C8", "stone": "76849A",
    "stone_dark": "56637A", "plum": "5B3A63", "teal": "2A8C9A", "roof": "7A3B46",
    "carrot": "EE7B30", "ginger": "B5703C", "white": "FFFFFF", "pink": "E58A9B",
}
NAMES = list(PALETTE)
GRID = 8  # 8x8 swatches in the palette texture
MATS = ["FR_Palette", "FR_Glow", "FR_Scarf"]


def srgb(name):
    h = PALETTE[name]
    return tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))


def swatch_uv(name):
    i = NAMES.index(name)
    return ((i % GRID + 0.5) / GRID, (i // GRID + 0.5) / GRID)


def make_palette():
    px = 8
    size = GRID * px
    img = bpy.data.images.new("FR_Palette", size, size, alpha=False)
    data = []
    for y in range(size):
        for x in range(size):
            i = (y // px) * GRID + x // px
            data.extend((*srgb(NAMES[i]), 1.0) if i < len(NAMES) else (0.5, 0.5, 0.5, 1.0))
    img.pixels[:] = data
    img.filepath_raw = os.path.join(OUT, "FR_Palette.png")
    img.file_format = "PNG"
    img.save()
    return img


def make_materials(img):
    for name in MATS:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        nt = m.node_tree
        bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Roughness"].default_value = 0.85
        if name == "FR_Scarf":
            bsdf.inputs["Base Color"].default_value = (0.58, 0.04, 0.05, 1)
            continue
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        tex.interpolation = "Closest"
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        if name == "FR_Glow":
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
            bsdf.inputs["Emission Strength"].default_value = 2.0


class Part:
    """Collects coloured primitives into one mesh object."""

    def __init__(self, name, origin=(0, 0, 0)):
        self.name = name
        self.origin = Vector(origin)
        self.bm = bmesh.new()
        self.bm.loops.layers.uv.new("UVMap")

    def _add(self, tmp, color, loc, rot, scale, mat, smooth):
        m = (Matrix.Translation(Vector(loc) - self.origin)
             @ Euler([math.radians(a) for a in rot]).to_matrix().to_4x4()
             @ Matrix.Diagonal((*scale, 1)))
        tmp.transform(m)
        uv = tmp.loops.layers.uv.get("UVMap") or tmp.loops.layers.uv.new("UVMap")
        c = swatch_uv(color)
        for f in tmp.faces:
            f.smooth = smooth
            f.material_index = MATS.index(mat)
            for lp in f.loops:
                lp[uv].uv = c
        me = bpy.data.meshes.new("tmp")
        tmp.to_mesh(me)
        tmp.free()
        self.bm.from_mesh(me)
        bpy.data.meshes.remove(me)
        return self

    def ball(self, color, loc, scale, rot=(0, 0, 0), seg=14, rings=9, mat="FR_Palette", smooth=True):
        t = bmesh.new()
        bmesh.ops.create_uvsphere(t, u_segments=seg, v_segments=rings, radius=1)
        return self._add(t, color, loc, rot, scale, mat, smooth)

    def box(self, color, loc, size, rot=(0, 0, 0), bevel=0.0, mat="FR_Palette"):
        t = bmesh.new()
        bmesh.ops.create_cube(t, size=1)
        bmesh.ops.transform(t, matrix=Matrix.Diagonal((*size, 1)), verts=t.verts)
        if bevel:
            bmesh.ops.bevel(t, geom=list(t.edges), offset=bevel, segments=1, affect="EDGES")
        return self._add(t, color, loc, rot, (1, 1, 1), mat, False)

    def cone(self, color, loc, r1, r2, h, rot=(0, 0, 0), seg=12, mat="FR_Palette", smooth=False):
        """Centred on loc; r1 is the bottom radius, r2 the top one."""
        t = bmesh.new()
        bmesh.ops.create_cone(t, cap_ends=True, segments=seg, radius1=r1, radius2=r2, depth=h)
        return self._add(t, color, loc, rot, (1, 1, 1), mat, smooth)

    def ring(self, color, loc, radius, thick, rot=(0, 0, 0), scale=(1, 1, 1), seg=16, sides=7, mat="FR_Palette"):
        t = bmesh.new()
        rows = []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            row = []
            for j in range(sides):
                b = 2 * math.pi * j / sides
                r = radius + thick * math.cos(b)
                row.append(t.verts.new((r * math.cos(a), r * math.sin(a), thick * math.sin(b))))
            rows.append(row)
        for i in range(seg):
            for j in range(sides):
                n, k = (i + 1) % seg, (j + 1) % sides
                t.faces.new((rows[i][j], rows[n][j], rows[n][k], rows[i][k]))
        return self._add(t, color, loc, rot, scale, mat, True)

    def prism(self, color, loc, width, depth, height, rot=(0, 0, 0), mat="FR_Palette"):
        """Gable roof: ridge runs along X."""
        t = bmesh.new()
        w, d = width / 2, depth / 2
        v = [t.verts.new(p) for p in ((-w, -d, 0), (w, -d, 0), (w, d, 0), (-w, d, 0), (-w, 0, height), (w, 0, height))]
        for idx in ((3, 2, 1, 0), (0, 1, 5, 4), (2, 3, 4, 5), (0, 4, 3), (1, 2, 5)):
            t.faces.new([v[i] for i in idx])
        return self._add(t, color, loc, rot, (1, 1, 1), mat, False)

    def finish(self):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        used = sorted({f.material_index for f in self.bm.faces})
        for f in self.bm.faces:
            f.material_index = used.index(f.material_index)
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        for i in used:
            me.materials.append(bpy.data.materials[MATS[i]])
        ob = bpy.data.objects.new(self.name, me)
        ob.location = self.origin
        bpy.context.scene.collection.objects.link(ob)
        return ob


MODELS = {}


def model(fn):
    MODELS[fn.__name__] = fn
    return fn


# ---------------------------------------------------------------- characters

@model
def Bird():
    """About 1 unit tall. Split into parts so Unity can animate it in code."""
    body = Part("Body", (0, 0, 0.42))
    body.ball("bird", (0, 0.02, 0.45), (0.27, 0.35, 0.27), rot=(-14, 0, 0), seg=16, rings=11)
    body.ball("bird_light", (0, -0.13, 0.43), (0.21, 0.24, 0.22), rot=(-20, 0, 0))

    head = Part("Head", (0, -0.17, 0.62))
    head.ball("bird", (0, -0.19, 0.83), (0.2, 0.2, 0.19), seg=16, rings=11)
    for s in (-1, 1):
        head.ball("bird_light", (0.1 * s, -0.31, 0.79), (0.085, 0.07, 0.08))
        head.ball("white", (0.115 * s, -0.33, 0.87), (0.062, 0.05, 0.068), seg=10, rings=7)
        head.ball("eye", (0.12 * s, -0.366, 0.87), (0.036, 0.026, 0.044), seg=8, rings=6)
    head.cone("beak", (0, -0.42, 0.79), 0.055, 0.008, 0.15, rot=(100, 0, 0), seg=8)
    # Three-plume quiff: this bird's signature silhouette.
    for ang, length, x in ((-24, 0.17, -0.045), (0, 0.23, 0), (24, 0.17, 0.045)):
        head.ball("bird_dark", (x * 1.7, -0.13, 1.03), (0.03, 0.045, length * 0.55), rot=(-24, ang, 0), seg=8, rings=6)

    tail = Part("Tail", (0, 0.3, 0.45))
    for x, a in ((-0.085, 14), (0, 0), (0.085, -14)):
        tail.box("bird_dark", (x, 0.45, 0.41), (0.1, 0.34, 0.035), rot=(-14, 0, a), bevel=0.012)

    objs = [body.finish(), head.finish(), tail.finish()]
    for side, s in (("L", 1), ("R", -1)):
        w = Part("Wing" + side, (0.24 * s, -0.06, 0.55))
        w.ball("bird_dark", (0.27 * s, 0.08, 0.46), (0.05, 0.27, 0.16), rot=(-18, 0, 0), seg=12, rings=8)
        w.ball("bird_light", (0.285 * s, 0.02, 0.5), (0.045, 0.15, 0.085), rot=(-18, 0, 0), seg=10, rings=6)
        objs.append(w.finish())
        leg = Part("Leg" + side, (0.1 * s, 0.02, 0.24))
        leg.cone("beak", (0.1 * s, 0.02, 0.13), 0.022, 0.026, 0.24, seg=6)
        for a in (-28, 0, 28):
            r = math.radians(a)
            leg.box("beak", (0.1 * s + math.sin(r) * 0.06, 0.02 - math.cos(r) * 0.06, 0.018),
                    (0.034, 0.13, 0.034), rot=(0, 0, a), bevel=0.008)
        objs.append(leg.finish())

    scarf = Part("Scarf", (0, -0.15, 0.63))
    scarf.ring("white", (0, -0.15, 0.645), 0.165, 0.062, rot=(12, 0, 0), mat="FR_Scarf")
    scarf.box("white", (0.13, -0.33, 0.5), (0.1, 0.045, 0.27), rot=(-8, 12, 14), bevel=0.014, mat="FR_Scarf")
    scarf.ball("snow", (0.158, -0.315, 0.35), (0.058, 0.05, 0.05), seg=8, rings=6)
    objs.append(scarf.finish())
    return objs


@model
def SnowLauncher():
    """Toy crank launcher, held along -Y. Origin at the grip."""
    p = Part("SnowLauncher")
    p.box("wood", (0, 0.02, 0.0), (0.09, 0.3, 0.09), bevel=0.02)
    p.box("wood_dark", (0, 0.09, -0.09), (0.06, 0.08, 0.14), rot=(-16, 0, 0), bevel=0.015)
    p.cone("teal", (0, -0.24, 0.02), 0.075, 0.105, 0.28, rot=(90, 0, 0), seg=12)
    p.ring("gold", (0, -0.38, 0.02), 0.1, 0.022, rot=(90, 0, 0), seg=12, sides=5)
    p.ball("snow", (0, 0.04, 0.12), (0.1, 0.1, 0.09), seg=10, rings=7)
    p.ring("gold", (0, 0.04, 0.075), 0.085, 0.018, seg=12, sides=5)
    p.cone("gold", (0.08, 0.06, 0.01), 0.014, 0.014, 0.1, rot=(0, 90, 0), seg=6)
    p.ball("red", (0.14, 0.06, 0.01), (0.03, 0.03, 0.03), seg=8, rings=5)
    return [p.finish()]


@model
def Snowball():
    p = Part("Snowball")
    p.ball("snow", (0, 0, 0), (0.12, 0.12, 0.12), seg=10, rings=7)
    p.ball("snow_shade", (0.03, 0.02, -0.03), (0.105, 0.105, 0.1), seg=8, rings=6)
    return [p.finish()]


# ---------------------------------------------------------------- pickups

def bow(p, z, color, s=1.0):
    for k in (-1, 1):
        p.ring(color, (0.075 * k * s, 0, z + 0.04 * s), 0.055 * s, 0.022 * s, rot=(90, 28 * k, 0), seg=10, sides=5)
    p.ball(color, (0, 0, z + 0.03 * s), (0.035 * s,) * 3, seg=8, rings=5)


@model
def PresentBox():
    p = Part("PresentBox")
    p.box("red", (0, 0, 0.17), (0.4, 0.4, 0.32), bevel=0.02)
    p.box("red", (0, 0, 0.35), (0.45, 0.45, 0.08), bevel=0.02)
    p.box("gold", (0, 0, 0.198), (0.08, 0.462, 0.394))
    p.box("gold", (0, 0, 0.198), (0.462, 0.08, 0.394))
    bow(p, 0.39, "gold")
    return [p.finish()]


@model
def PresentRound():
    p = Part("PresentRound")
    p.cone("teal", (0, 0, 0.12), 0.24, 0.24, 0.24, seg=16)
    p.cone("cream", (0, 0, 0.27), 0.265, 0.265, 0.07, seg=16)
    p.box("cream", (0, 0, 0.125), (0.07, 0.492, 0.24))
    bow(p, 0.3, "red")
    return [p.finish()]


@model
def PresentTall():
    p = Part("PresentTall")
    p.box("green", (0, 0, 0.27), (0.27, 0.27, 0.54), bevel=0.02)
    p.box("red", (0, 0, 0.36), (0.282, 0.282, 0.07))
    p.box("red", (0, 0, 0.271), (0.07, 0.282, 0.546))
    bow(p, 0.54, "red")
    return [p.finish()]


@model
def CookieCrumbs():
    p = Part("CookieCrumbs")
    rng = random.Random(4)
    for _ in range(9):
        a, r = rng.uniform(0, 6.28), rng.uniform(0, 0.24)
        s = rng.uniform(0.03, 0.06)
        p.box(rng.choice(("ginger", "cream", "ginger")), (r * math.cos(a), r * math.sin(a), s / 2),
              (s, s * 1.2, s), rot=(rng.uniform(-20, 20), 0, rng.uniform(0, 90)), bevel=s * 0.2)
    return [p.finish()]


@model
def LootSled():
    """Drop-off point where stolen presents are banked."""
    p = Part("LootSled")
    for s in (-1, 1):
        p.box("gold", (0.75 * s, 0.1, 0.09), (0.1, 3.0, 0.1), bevel=0.02)
        p.box("gold", (0.75 * s, -1.5, 0.27), (0.1, 0.1, 0.42), rot=(24, 0, 0), bevel=0.02)
        for y in (-0.8, 0.9):
            p.box("wood_dark", (0.75 * s, y, 0.28), (0.09, 0.12, 0.36))
        p.box("plum", (0.82 * s, 0.1, 0.85), (0.12, 2.4, 0.6), bevel=0.03)
        p.box("gold", (0.82 * s, 0.1, 1.17), (0.17, 2.5, 0.08), bevel=0.02)
    p.box("wood", (0, 0.1, 0.5), (1.7, 2.5, 0.12), bevel=0.02)
    p.box("plum", (0, 1.28, 1.0), (1.75, 0.12, 0.95), bevel=0.03)
    p.ball("cream", (0, 0.5, 1.0), (0.62, 0.62, 0.6))
    p.ring("red", (0, 0.42, 1.52), 0.22, 0.06, rot=(8, 0, 0))
    p.box("red", (-0.3, -0.55, 0.78), (0.44, 0.44, 0.42), rot=(0, 0, 14), bevel=0.03)
    p.box("green", (0.32, -0.6, 0.74), (0.38, 0.38, 0.34), rot=(0, 0, -20), bevel=0.03)
    return [p.finish()]


# ---------------------------------------------------------------- set pieces

@model
def GrandTree():
    p = Part("GrandTree")
    p.cone("stone", (0, 0, 0.3), 2.5, 2.3, 0.6, seg=12)
    p.cone("snow", (0, 0, 0.63), 2.25, 2.1, 0.12, seg=12)
    p.cone("wood_dark", (0, 0, 1.4), 0.5, 0.42, 1.8, seg=8)
    rng = random.Random(11)
    tiers = [(3.5, 2.1, 3.2), (4.0, 4.0, 2.75), (3.6, 6.0, 2.25), (3.2, 7.9, 1.7), (2.8, 9.6, 1.1)]
    for i, (h, z, r) in enumerate(tiers):
        p.cone("green" if i % 2 == 0 else "green_light", (0, 0, z + h / 2), r, r * 0.16, h, seg=11, rot=(0, 0, i * 17))
        p.cone("snow", (0, 0, z + h * 0.81), r * 0.57, r * 0.2, h * 0.42, seg=11, rot=(0, 0, i * 17))
        n = 11 - i
        for k in range(n):
            a = 2 * math.pi * (k + 0.5 * (i % 2)) / n
            rr = r * 0.93
            c = ("gold", "red", "ice", "pink")[(k + i) % 4]
            glow = k % 2 == 0
            p.ball(c, (rr * math.cos(a), rr * math.sin(a), z + 0.12 + rng.uniform(-0.05, 0.1)),
                   (0.16,) * 3, seg=8, rings=6, mat="FR_Glow" if glow else "FR_Palette")
    for a in range(5):
        p.cone("gold", (0.32 * math.sin(math.radians(a * 72)), 0, 12.7 + 0.32 * math.cos(math.radians(a * 72))),
               0.19, 0.0, 0.62, rot=(0, a * 72, 0), seg=4, mat="FR_Glow")
    p.ball("gold", (0, 0, 12.7), (0.27, 0.17, 0.27), seg=8, rings=6, mat="FR_Glow")
    return [p.finish()]


@model
def SmallPine():
    p = Part("SmallPine")
    p.cone("wood_dark", (0, 0, 0.4), 0.2, 0.17, 0.8, seg=7)
    for i, (h, z, r) in enumerate([(1.9, 0.6, 1.25), (1.7, 1.6, 0.98), (1.5, 2.6, 0.66)]):
        p.cone("green" if i % 2 else "green_light", (0, 0, z + h / 2), r, 0.09, h, seg=8, rot=(0, 0, i * 20))
        p.cone("snow", (0, 0, z + h * 0.78), r * 0.6, 0.06, h * 0.52, seg=8, rot=(0, 0, i * 20))
    return [p.finish()]


def stall(name, stripe_a, stripe_b, goods):
    p = Part(name)
    for x in (-2.1, 2.1):
        for y in (-1.2, 1.2):
            p.box("wood_dark", (x, y, 1.75), (0.2, 0.2, 3.5), bevel=0.03)
    p.box("wood", (0, -1.2, 0.62), (4.3, 0.22, 1.24), bevel=0.03)
    for x in (-1.4, 0, 1.4):
        p.box("wood_dark", (x, -1.33, 0.62), (0.1, 0.06, 1.05))
    p.box("wood_dark", (0, -1.2, 1.3), (4.7, 0.8, 0.13), bevel=0.03)
    p.box("wood", (0, 1.25, 1.7), (4.2, 0.12, 3.2))
    n = 8
    for i in range(n):
        x = -2.45 + 4.9 * (i + 0.5) / n
        c = stripe_a if i % 2 == 0 else stripe_b
        p.box(c, (x, -0.85, 3.72), (4.9 / n, 2.05, 0.1), rot=(21, 0, 0))
        p.box(c, (x, 0.95, 3.72), (4.9 / n, 2.05, 0.1), rot=(-21, 0, 0))
        p.cone(c, (x, -1.82, 3.2), 0.04, 4.9 / n / 2, 0.32, seg=6)
    p.box("snow", (0, 0.05, 4.1), (5.0, 1.15, 0.2), bevel=0.08)
    for i in range(7):
        x = -2.1 + 0.7 * i
        p.ball(("gold", "red", "ice")[i % 3], (x, -1.95, 2.92 - 0.1 * math.cos(i * math.pi)), (0.085,) * 3,
               seg=8, rings=5, mat="FR_Glow")
    goods(p)
    return [p.finish()]


@model
def StallBakery():
    def goods(p):
        for i in range(5):
            x = -1.8 + 0.9 * i
            p.cone("ginger", (x, -1.2, 1.42), 0.27, 0.27, 0.1, seg=12)
            p.ring("cream", (x, -1.2, 1.49), 0.17, 0.035, seg=12, sides=5)
        p.ball("cream", (-1.2, 0.5, 1.9), (0.4, 0.4, 0.28))
        p.box("wood_dark", (0, 1.0, 1.75), (3.9, 0.5, 0.1))
        for i in range(4):
            p.ball("ginger", (-1.4 + i * 0.9, 1.0, 1.95), (0.34, 0.2, 0.17), seg=10, rings=6)
    return stall("StallBakery", "red", "cream", goods)


@model
def StallToys():
    def goods(p):
        for i, c in enumerate(("teal", "gold", "red", "green", "pink")):
            x = -1.8 + 0.9 * i
            if i % 2:
                p.box(c, (x, -1.2, 1.56), (0.36, 0.36, 0.36), rot=(0, 0, 18 * i), bevel=0.04)
            else:
                p.cone(c, (x, -1.2, 1.52), 0.06, 0.25, 0.3, seg=10)
                p.cone("cream", (x, -1.2, 1.76), 0.04, 0.03, 0.18, seg=6)
        p.box("wood_dark", (0, 1.0, 1.75), (3.9, 0.5, 0.1))
        for i in range(4):
            p.ball(("plum", "teal", "red", "gold")[i], (-1.4 + i * 0.93, 1.0, 2.02), (0.23,) * 3, seg=10, rings=7)
    return stall("StallToys", "teal", "cream", goods)


@model
def StallKnits():
    def goods(p):
        for i, c in enumerate(("plum", "teal", "red", "gold", "green")):
            x = -1.8 + 0.9 * i
            p.ring(c, (x, -1.2, 1.42), 0.17, 0.075, seg=12, sides=6)
            p.ring("cream", (x, -1.2, 1.52), 0.13, 0.05, seg=12, sides=6)
            p.box(c, (x, 1.12, 2.35), (0.36, 0.08, 1.15), bevel=0.02)
            p.box("cream", (x, 1.07, 1.95), (0.37, 0.04, 0.1))
    return stall("StallKnits", "plum", "cream", goods)


def house(name, wall, roof, w, d, h, windows, rows):
    p = Part(name)
    p.box(wall, (0, 0, h / 2), (w, d, h))
    p.box("stone_dark", (0, 0, 0.35), (w + 0.2, d + 0.2, 0.7), bevel=0.05)
    p.prism(roof, (0, 0, h), w + 0.9, d + 1.1, h * 0.55)
    p.prism("snow", (0, 0, h * 1.25), w + 1.0, (d + 1.1) * 0.6, h * 0.3 + 0.2)
    for x in (-w / 2, w / 2):
        p.box("wood_dark", (x, -d / 2 - 0.02, h / 2), (0.26, 0.26, h))
    for r in range(1, rows):
        p.box("wood_dark", (0, -d / 2 - 0.04, h * r / rows), (w, 0.16, 0.2))
    for r in range(rows):
        z = h * (r + 0.55) / rows
        for i in range(windows):
            x = -w / 2 + w * (i + 0.5) / windows
            if r == 0 and i == windows // 2:
                p.box("wood_dark", (x, -d / 2 - 0.06, 1.35), (1.5, 0.16, 2.5), bevel=0.04)
                p.ring("green", (x, -d / 2 - 0.2, 1.9), 0.33, 0.1, rot=(90, 0, 0), seg=12, sides=6)
                p.ball("red", (x, -d / 2 - 0.3, 1.58), (0.1, 0.07, 0.1), seg=8, rings=5)
                continue
            p.box("wood_dark", (x, -d / 2 - 0.05, z), (1.2, 0.14, 1.45), bevel=0.03)
            p.box("gold", (x, -d / 2 - 0.1, z), (0.96, 0.12, 1.2), mat="FR_Glow")
            p.box("wood_dark", (x, -d / 2 - 0.15, z), (0.08, 0.08, 1.2))
            p.box("wood_dark", (x, -d / 2 - 0.15, z), (0.96, 0.08, 0.08))
            p.box("snow", (x, -d / 2 - 0.2, z - 0.76), (1.35, 0.32, 0.14), bevel=0.05)
    p.box("stone", (w * 0.28, d * 0.12, h * 1.45), (0.8, 0.8, h * 0.5), bevel=0.04)
    p.box("snow", (w * 0.28, d * 0.12, h * 1.71), (0.95, 0.95, 0.2), bevel=0.07)
    return [p.finish()]


@model
def HouseCream():
    return house("HouseCream", "cream", "roof", 8, 6, 7, 3, 2)


@model
def HouseTeal():
    return house("HouseTeal", "teal", "plum", 7, 6, 9, 3, 3)


@model
def HouseRose():
    return house("HouseRose", "pink", "roof", 10, 6, 6.4, 4, 2)


@model
def ClockGate():
    """Archway landmark for the north side of the square."""
    p = Part("ClockGate")
    for s in (-1, 1):
        p.box("stone", (3.2 * s, 0, 3.2), (2.2, 2.6, 6.4), bevel=0.08)
        p.box("stone_dark", (3.2 * s, 0, 0.4), (2.6, 3.0, 0.8), bevel=0.08)
        p.cone("plum", (3.2 * s, 0, 8.0), 1.85, 0.0, 3.2, seg=8)
        p.cone("snow", (3.2 * s, 0, 8.75), 1.05, 0.0, 1.85, seg=8)
    p.box("stone", (0, 0, 6.3), (4.6, 2.3, 2.2), bevel=0.06)
    p.box("stone", (0, 0, 8.9), (3.4, 2.4, 3.2), bevel=0.08)
    p.prism("plum", (0, 0, 10.5), 4.0, 3.2, 2.2)
    p.prism("snow", (0, 0, 11.5), 4.1, 1.98, 1.42)
    p.cone("cream", (0, -1.25, 8.95), 1.2, 1.2, 0.16, rot=(90, 0, 0), seg=20, mat="FR_Glow")
    p.ring("gold", (0, -1.32, 8.95), 1.22, 0.11, rot=(90, 0, 0), seg=20, sides=6)
    p.box("eye", (0.18, -1.38, 9.2), (0.12, 0.06, 0.72), rot=(0, 28, 0))
    p.box("eye", (-0.34, -1.38, 8.98), (0.82, 0.06, 0.09), rot=(0, 8, 0))
    p.box("snow", (0, 0, 7.45), (4.6, 2.6, 0.18), bevel=0.06)
    return [p.finish()]


# ---------------------------------------------------------------- small props

@model
def LampPost():
    p = Part("LampPost")
    p.cone("stone_dark", (0, 0, 0.15), 0.36, 0.28, 0.3, seg=8)
    p.cone("eye", (0, 0, 2.1), 0.1, 0.075, 4.0, seg=8)
    p.ring("green", (0, 0, 3.35), 0.16, 0.09, seg=10, sides=6)
    p.box("red", (0, -0.2, 3.25), (0.3, 0.08, 0.2), bevel=0.03)
    p.cone("eye", (0, 0, 4.12), 0.26, 0.3, 0.1, seg=6)
    p.cone("gold", (0, 0, 4.48), 0.2, 0.28, 0.62, seg=6, mat="FR_Glow")
    p.cone("eye", (0, 0, 4.94), 0.4, 0.06, 0.32, seg=6)
    p.cone("snow", (0, 0, 5.05), 0.33, 0.05, 0.26, seg=6)
    return [p.finish()]


@model
def LightString():
    """8 units long along X, hangs between lamp posts. Origin at its left end."""
    p = Part("LightString")
    n = 16
    prev = None
    for i in range(n + 1):
        t = i / n
        pt = Vector((8 * t, 0, -1.1 * 4 * t * (1 - t)))
        if prev is not None:
            d = pt - prev
            p.box("eye", (pt + prev) / 2, (d.length, 0.035, 0.035), rot=(0, -math.degrees(math.atan2(d.z, d.x)), 0))
        if i % 2 == 1:
            p.ball(("gold", "red", "ice", "green_light")[(i // 2) % 4], pt - Vector((0, 0, 0.14)),
                   (0.095, 0.095, 0.13), seg=8, rings=5, mat="FR_Glow")
        prev = pt
    return [p.finish()]


@model
def Bench():
    p = Part("Bench")
    for s in (-1, 1):
        p.box("eye", (1.0 * s, 0, 0.32), (0.1, 0.62, 0.64), bevel=0.02)
        p.box("eye", (1.0 * s, 0.32, 0.9), (0.1, 0.1, 0.75), rot=(-10, 0, 0))
    for y in (-0.22, 0, 0.22):
        p.box("wood", (0, y, 0.67), (2.4, 0.17, 0.08), bevel=0.02)
    for z in (0.95, 1.2):
        p.box("wood", (0, 0.33 + (z - 0.95) * 0.18, z), (2.4, 0.08, 0.17), bevel=0.02)
    p.box("snow", (-0.45, 0, 0.74), (1.3, 0.56, 0.1), bevel=0.04)
    return [p.finish()]


@model
def Snowman():
    """Tea-cosy hat and a button smile. Tall enough to hide a bird."""
    p = Part("Snowman")
    p.ball("snow", (0, 0, 0.62), (0.78, 0.76, 0.68))
    p.ball("snow", (0, 0, 1.52), (0.54, 0.52, 0.5))
    p.cone("carrot", (0, -0.62, 1.53), 0.08, 0.01, 0.38, rot=(94, 0, 0), seg=7)
    for s in (-1, 1):
        p.ball("eye", (0.18 * s, -0.46, 1.68), (0.055,) * 3, seg=8, rings=5)
        p.box("wood_dark", (0.92 * s, 0, 1.0), (0.75, 0.06, 0.06), rot=(0, -32 * s, 0))
    for i in range(5):
        a = math.radians(-40 + 20 * i)
        p.ball("eye", (0.23 * math.sin(a), -0.48, 1.44 - 0.1 * math.cos(a)), (0.03,) * 3, seg=6, rings=4)
    p.ring("teal", (0, 0, 1.13), 0.44, 0.12)
    p.ball("plum", (0, 0, 1.93), (0.45, 0.45, 0.3))
    p.ring("gold", (0, 0, 1.85), 0.42, 0.08)
    p.ball("cream", (0, 0, 2.28), (0.12,) * 3, seg=8, rings=6)
    return [p.finish()]


@model
def Crate():
    p = Part("Crate")
    p.box("wood", (0, 0, 0.55), (1.0, 1.0, 1.0))
    for a in range(4):
        r = math.radians(90 * a)
        for off in (-0.45, 0.45):
            x, y = 0.52, off
            p.box("wood_dark", (x * math.cos(r) - y * math.sin(r), x * math.sin(r) + y * math.cos(r), 0.55),
                  (0.08, 0.14, 1.1), rot=(0, 0, 90 * a))
        for z in (0.08, 1.02):
            p.box("wood_dark", (0.52 * math.cos(r), 0.52 * math.sin(r), z), (0.08, 1.04, 0.14), rot=(0, 0, 90 * a))
    p.box("snow", (0, 0, 1.12), (0.98, 0.98, 0.12), bevel=0.05)
    return [p.finish()]


@model
def Barrel():
    p = Part("Barrel")
    p.cone("wood", (0, 0, 0.3), 0.4, 0.5, 0.6, seg=12)
    p.cone("wood", (0, 0, 0.9), 0.5, 0.4, 0.6, seg=12)
    for z, r in ((0.16, 0.44), (0.6, 0.505), (1.04, 0.44)):
        p.ring("stone_dark", (0, 0, z), r, 0.035, seg=12, sides=5)
    p.ball("snow", (0, 0, 1.2), (0.4, 0.4, 0.1), seg=12, rings=6)
    return [p.finish()]


@model
def SnowDrift():
    p = Part("SnowDrift")
    p.ball("snow", (0, 0, 0), (1.7, 1.0, 0.62), seg=14, rings=8)
    p.ball("snow", (1.0, 0.25, 0), (1.05, 0.8, 0.42), seg=12, rings=8)
    p.ball("snow_shade", (-1.1, -0.15, 0), (0.95, 0.75, 0.36), seg=12, rings=8)
    return [p.finish()]


@model
def FenceSection():
    p = Part("FenceSection")
    for i in range(7):
        x = -1.8 + 0.6 * i
        p.box("wood", (x, 0, 0.55), (0.17, 0.09, 1.1), bevel=0.02)
        p.cone("wood", (x, 0, 1.17), 0.11, 0.0, 0.16, seg=4, rot=(0, 0, 45))
    for z in (0.35, 0.85):
        p.box("wood_dark", (0, 0.07, z), (4.0, 0.07, 0.13))
    p.box("snow", (0, 0.07, 0.95), (4.0, 0.12, 0.08), bevel=0.03)
    return [p.finish()]


@model
def FrozenFountain():
    p = Part("FrozenFountain")
    p.cone("stone", (0, 0, 0.35), 2.4, 2.3, 0.7, seg=16)
    p.cone("ice", (0, 0, 0.7), 2.05, 2.05, 0.08, seg=16)
    p.ring("snow", (0, 0, 0.72), 2.25, 0.16, seg=16, sides=6)
    p.cone("stone_dark", (0, 0, 1.4), 0.42, 0.3, 1.5, seg=10)
    p.cone("stone", (0, 0, 2.15), 0.35, 1.15, 0.35, seg=14)
    p.cone("ice", (0, 0, 2.34), 1.0, 1.0, 0.06, seg=14)
    for i in range(12):
        a = 2 * math.pi * i / 12
        h = 0.55 + 0.35 * ((i * 5) % 3) / 2
        p.cone("ice", (1.08 * math.cos(a), 1.08 * math.sin(a), 2.22 - h / 2), 0.0, 0.1, h, seg=5)
    p.cone("ice", (0, 0, 2.85), 0.3, 0.03, 1.05, seg=7)
    return [p.finish()]


@model
def PlazaGround():
    """72 x 72 snowfield with a swept circular square. Top surface sits at z = 0."""
    p = Part("PlazaGround")
    p.box("snow", (0, 0, -0.55), (72, 72, 1.0))
    p.cone("stone_dark", (0, 0, -0.05), 25, 25, 0.09, seg=48)
    rng = random.Random(7)
    radius, row = 3.4, 0
    while radius < 24.2:
        n = max(10, int(2 * math.pi * radius / 2.1))
        for i in range(n):
            a = 2 * math.pi * (i + 0.5 * (row % 2)) / n
            c = rng.choices(("stone", "snow_shade", "stone_dark"), (7, 2, 1))[0]
            p.box(c, (radius * math.cos(a), radius * math.sin(a), -0.03),
                  (1.12, 2 * math.pi * radius / n - 0.13, 0.06), rot=(0, 0, math.degrees(a)))
        radius += 1.28
        row += 1
    return [p.finish()]


# ---------------------------------------------------------------- build

def clear_objects():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)


def export(name, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for ob in objs:
        ob.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS",
        mesh_smooth_type="FACE", use_mesh_modifiers=True, bake_anim=False, path_mode="STRIP")


def aim(ob, target):
    ob.rotation_euler = (Vector(target) - ob.location).to_track_quat("-Z", "Y").to_euler()


def render_preview(groups):
    """Contact sheet: every model scaled to one cell so shapes can be checked."""
    names = [n for n in groups if n != "PlazaGround"]
    cols = 7
    for ob in groups["PlazaGround"]:
        ob.hide_render = True
    for i, n in enumerate(names):
        pts = [ob.matrix_world @ Vector(c) for ob in groups[n] for c in ob.bound_box]
        lo = Vector([min(p[k] for p in pts) for k in range(3)])
        hi = Vector([max(p[k] for p in pts) for k in range(3)])
        s = 1.7 / max(hi - lo)
        mid = (lo + hi) / 2
        cell = Vector(((i % cols) * 2.3, 0, -(i // cols) * 2.35))
        turn = Matrix.Rotation(math.radians(-32), 4, "Z")
        m = Matrix.Translation(cell) @ turn @ Matrix.Scale(s, 4) @ Matrix.Translation(-mid)
        for ob in groups[n]:
            ob.matrix_world = m @ ob.matrix_world
    scene = bpy.context.scene
    rows = math.ceil(len(names) / cols)
    centre = Vector(((cols - 1) * 1.15, 0, -(rows - 1) * 1.175))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = cols * 2.35
    cam.location = centre + Vector((0, -30, 7))
    scene.collection.objects.link(cam)
    aim(cam, centre)
    scene.camera = cam
    for loc, power, col in (((-8, -14, 14), 3.2, (1, 0.9, 0.78)), ((14, -12, 4), 1.3, (0.65, 0.8, 1))):
        sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
        sun.data.energy = power
        sun.data.color = col
        sun.location = centre + Vector(loc)
        scene.collection.objects.link(sun)
        aim(sun, centre)
    world = bpy.data.worlds.new("Preview")
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value = (0.09, 0.12, 0.2, 1)
    scene.world = world
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x = 1750
    scene.render.resolution_y = int(1750 * rows / cols * 1.02)
    scene.render.filepath = PREVIEW
    bpy.ops.render.render(write_still=True)


clear_objects()
make_materials(make_palette())
built = {}
for model_name, build in MODELS.items():
    parts = build()
    bpy.context.view_layer.update()
    export(model_name, parts)
    tris = sum(len(poly.vertices) - 2 for ob in parts for poly in ob.data.polygons)
    print(f"MODEL {model_name}: {tris} tris, parts={[ob.name for ob in parts]}")
    # Free the plain part names so each FBX keeps clean ones.
    for ob in parts:
        ob.name = f"{model_name}__{ob.name}"
    built[model_name] = parts
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(os.path.abspath(__file__)), "FeatherRuse_Models.blend"))
if PREVIEW:
    render_preview(built)
print("BUILD_OK", len(built))
