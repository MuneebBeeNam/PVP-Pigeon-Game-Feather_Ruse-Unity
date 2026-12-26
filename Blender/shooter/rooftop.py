"""School rooftop arena, rebuilt light enough for phones.

The layout of the main roof (terrace, railing, stair block, tower, water tank, ladders, door) follows
"School_[rooftop]" by yuuuusukeeee, CC-BY-4.0, at 3x scale. Everything else is new: wires and poles, roof equipment,
two neighbouring roofs and the city.

Run:  blender -b --factory-startup --python rooftop.py -- <output_dir> day|xmas
Origin: middle of the terrace floor. +X is the stair block, units are metres.
"""
import math
import os
import random
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit
from kit import Mesh, flat, grid, hexcol, material, mix, noise, save

SNOW = False
WIRES, PERCHES, POLES = [], [], []


def P(x, y, z):
    """A point of the original model, in arena metres."""
    return Vector(((x - 28.8) * 3, (y - 15.5) * 3, (z - 8.81) * 3))


# ---------------------------------------------------------------- textures

def textures():
    n = 1024
    big, mid, fine, grain = noise(n, 0.35, 1), noise(n, 0.08, 2), noise(n, 0.015, 3), noise(n, 0.003, 4, rough=1)
    snowy = noise(n, 0.22, 40) * 0.75 + mid * 0.25

    def snow(c, cover, edge=9):
        """Lay patchy snow over an upward-facing surface."""
        if not SNOW:
            return c
        t = np.clip((snowy - (1 - cover)) * edge + 0.25, 0, 0.97)
        white = hexcol("DDE6F0") * (0.93 + 0.09 * fine[..., None])
        return mix(c * (1 - 0.25 * np.clip(t * 3, 0, 1)[..., None]), white, t)

    # Main terrace: worn green waterproof paint over concrete slabs.
    joints = grid(n, 4, 2.2)
    paint = mix(flat(n, "5F7F6E"), hexcol("7C9583"), big) * (0.86 + 0.2 * mid[..., None]) * (0.93 + 0.14 * grain[..., None])
    bare = flat(n, "8F8C84") * (0.82 + 0.3 * fine[..., None])
    c = mix(paint, bare, np.clip((mid * 0.5 + big * 0.5 - 0.6) * 5, 0, 0.7))
    c = mix(c, hexcol("3F4A45"), np.clip((noise(n, 0.18, 9) - 0.62) * 4, 0, 0.55))
    c = mix(c, hexcol("3B423E"), joints * 0.8)
    material("Terrace", save("Terrace", snow(c, 0.8, 5)), tile=12, rough=0.8)

    c = flat(n, "77756F") * (0.8 + 0.3 * mid[..., None]) * (0.88 + 0.24 * grain[..., None])
    c = mix(c, hexcol("4A4A47"), np.clip((big - 0.58) * 4, 0, 0.6))
    material("RoofGravel", save("RoofGravel", snow(c, 0.82, 5)), tile=8, rough=0.95)

    n = 512
    big, mid, fine, grain = noise(n, 0.35, 11), noise(n, 0.08, 12), noise(n, 0.02, 13), noise(n, 0.005, 14, rough=1)
    snowy = noise(n, 0.22, 41) * 0.7 + mid * 0.3
    streak = noise(n, 0.05, 15, stretch=(1, 0.06)).T

    c = flat(n, "D6D0C2") * (0.95 + 0.07 * mid[..., None]) * (0.97 + 0.06 * grain[..., None])
    c = mix(c, hexcol("8E877A"), np.clip((streak - 0.55) * 2.2, 0, 0.55))
    material("Plaster", save("Plaster", c), tile=6, rough=0.9)

    c = flat(n, "A09D95") * (0.9 + 0.14 * mid[..., None]) * (0.95 + 0.1 * grain[..., None])
    c = mix(c, hexcol("65635D"), np.clip((streak - 0.56) * 2.2, 0, 0.5))
    material("Concrete", save("Concrete", c), tile=5, rough=0.92)
    material("Ledge", save("Ledge", snow(c * 0.92, 0.8, 7)), tile=5, rough=0.92)

    c = flat(n, "B9BDBD") * (0.92 + 0.12 * mid[..., None]) * (0.95 + 0.08 * fine[..., None])
    c = mix(c, hexcol("7E5A41"), np.clip((noise(n, 0.07, 21) - 0.86) * 5, 0, 0.6))
    material("Metal", save("Metal", c), tile=3, rough=0.45, metal=0.55)
    material("MetalTop", save("MetalTop", snow(c, 0.75, 7)), tile=3, rough=0.5, metal=0.2 if SNOW else 0.5)

    ribs = 0.5 + 0.5 * np.sin(np.arange(n) / n * math.tau * 24)
    c = (flat(n, "7F8B93") * (0.72 + 0.4 * ribs[None, :, None])) * (0.92 + 0.14 * mid[..., None])
    c = mix(c, hexcol("6E4A35"), np.clip((streak - 0.68) * 4, 0, 0.7))
    material("Corrugated", save("Corrugated", c), tile=3, rough=0.55, metal=0.3)

    # Brick for one neighbour.
    rows, cols = 24, 8
    yy, xx = np.mgrid[0:n, 0:n] / n
    r = np.floor(yy * rows)
    u = (xx * cols + (r % 2) * 0.5) % cols
    edge = np.minimum(np.minimum(u % 1, 1 - u % 1) / cols, np.minimum(yy * rows % 1, 1 - yy * rows % 1) / rows) * n
    tone = np.random.default_rng(5).random((rows, cols))[r.astype(int), np.floor(u).astype(int)]
    c = mix(flat(n, "7A4233"), hexcol("A2624A"), tone) * (0.85 + 0.25 * fine[..., None])
    c = mix(c, hexcol("9A938A"), np.clip(1.8 - edge, 0, 1) * 0.8)
    material("Brick", save("Brick", c * (0.9 + 0.15 * mid[..., None])), tile=4, rough=0.92)

    facades(mid, fine, streak)

    c = flat(n, "9A7650") * (0.75 + 0.4 * noise(n, 0.03, 31, stretch=(4, 0.12))[..., None])
    c = mix(c, hexcol("3E2C1E"), np.clip(1.6 - np.minimum(yy * 4 % 1, 1 - yy * 4 % 1) / 4 * n / 2, 0, 1))
    material("Wood", save("Wood", c), tile=1.6, rough=0.85)

    c = flat(n, "3D3F42") * (0.85 + 0.25 * mid[..., None])
    road = (np.abs(xx - 0.5) > 0.3) | (np.abs(yy - 0.5) > 0.3)
    c = np.where(road[..., None], c, flat(n, "6F7068") * (0.8 + 0.3 * mid[..., None]))
    lane = ((np.abs(xx) < 0.006) | (np.abs(yy) < 0.006)) & ((np.floor((xx + yy) * 40) % 2) == 0)
    c = np.where(lane[..., None], hexcol("C9C6B8"), c)
    if SNOW:
        c = mix(c, hexcol("C9D4E0"), np.clip((snowy - 0.4) * 5, 0, 0.85) * np.where(road, 0.35, 1))
    material("Streets", save("Streets", c), tile=70, rough=0.95)

    material("Dark", color="24272B", rough=0.6)
    material("Cable", color="15171A", rough=0.7)
    material("Glass", color="6C8FA3", rough=0.08, metal=0.3, glow="FFC46B" if SNOW else None, glow_strength=0.45)
    material("Yellow", color="C9982C", rough=0.6)
    material("Rust", color="6A4636", rough=0.85)
    material("PoleWood", color="4E4036", rough=0.95)
    material("SignBlue", color="2F4F69", rough=0.6)
    material("SignRed", color="A8402E", rough=0.6)
    material("Blue", color="35566F", rough=0.6)
    material("SignFace", color="D8D2C2", rough=0.6)
    if SNOW:
        s = flat(n, "E4ECF5") * (0.93 + 0.09 * mid[..., None])
        material("SnowPile", save("SnowPile", s), tile=4, rough=0.9)
        material("PineNeedles", save("PineNeedles", mix(flat(n, "1E3B2B"), hexcol("35593F"), fine) * (0.7 + 0.5 * grain[..., None])), tile=1.5, rough=0.95)
        for name, col in (("BulbWarm", "FFB347"), ("BulbRed", "FF4A3A"), ("BulbBlue", "5AA8FF")):
            material(name, color=col, glow=col, glow_strength=9)


def facades(mid, fine, streak):
    """Four by four window bays. Each bay is 5 m wide and one storey high."""
    n = 512
    for k, (wall, frame) in enumerate((("C9C2B3", "5B6066"), ("8D8478", "3E4348"), ("A9B0B4", "4A5560"))):
        rng = np.random.default_rng(70 + k)
        c = flat(n, wall) * (0.88 + 0.16 * mid[..., None])
        c = mix(c, hexcol("6B665C"), np.clip((streak - 0.58) * 2, 0, 0.5))
        glow = np.zeros((n, n, 3))
        for r in range(4):
            for q in range(4):
                x0, y0, s = q * 128, r * 128, 128
                left, right, top, bottom = ((22, 106, 30, 96), (12, 116, 38, 92), (8, 120, 24, 104))[k]
                c[y0 + top - 5:y0 + bottom + 5, x0 + left - 5:x0 + right + 5] = hexcol(frame)
                pane = np.linspace(1.15, 0.6, bottom - top)[:, None, None] * hexcol("5F7C90" if not SNOW else "2B3A4C")
                c[y0 + top:y0 + bottom, x0 + left:x0 + right] = pane
                if rng.random() < 0.45:  # blinds
                    d = int((bottom - top) * rng.uniform(0.2, 0.7))
                    c[y0 + top:y0 + top + d, x0 + left:x0 + right] = hexcol("B9B4A6") * 0.85
                if SNOW and rng.random() < 0.5:
                    warm = hexcol(rng.choice(["FFC777", "FFB45A", "FFE0A8"])) * rng.uniform(0.55, 1)
                    glow[y0 + top:y0 + bottom, x0 + left:x0 + right] = warm
                    c[y0 + top:y0 + bottom, x0 + left:x0 + right] = warm * 0.6
                mx = x0 + (left + right) // 2
                c[y0 + top:y0 + bottom, mx - 2:mx + 2] = hexcol(frame)
                glow[y0 + top:y0 + bottom, mx - 2:mx + 2] = 0
                c[y0 + bottom + 5:y0 + bottom + 9, x0 + left - 8:x0 + right + 8] = hexcol(wall) * 0.65
        name = f"Facade{'ABC'[k]}"
        g = save(name + "_Glow", glow) if SNOW else None
        material(name, save(name, c), tile=20, rough=0.7, glow=g, glow_strength=1.6)


# ---------------------------------------------------------------- building pieces

def slab_walls(g, lo, hi, wall, base=-46):
    """Outside walls only. A top face would sit unseen under the roof and still glow through it."""
    x0, y0, x1, y1, z = lo[0], lo[1], hi[0], hi[1], hi[2]
    corners = [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
    for (ax, ay), (bx, by) in zip(corners, corners[1:] + corners[:1]):
        g.poly([(ax, ay, base), (bx, by, base), (bx, by, z), (ax, ay, z)], wall)


def parapet(g, x0, y0, x1, y1, z, height, thick, mat="Concrete", cap="Ledge", lip=0.12, skip=()):
    """A low wall round a roof edge, with a wider capping stone."""
    sides = {"s": ((x0, y0), (x1, y0 + thick)), "n": ((x0, y1 - thick), (x1, y1)),
             "w": ((x0, y0 + thick), (x0 + thick, y1 - thick)), "e": ((x1 - thick, y0 + thick), (x1, y1 - thick))}
    for k, (a, b) in sides.items():
        if k in skip:
            continue
        g.box((*a, z - 0.6), (*b, z + height - 0.16), mat)
        grow = Vector((lip, lip))
        lo, hi = Vector(a) - grow, Vector(b) + grow
        g.box((*lo, z + height - 0.16), (*hi, z + height), cap)


def railing(g, a, b, z, top, step=0.42, post=5.4):
    """Steel railing from a to b. The bars are three-sided: they are far too thin for anyone to tell."""
    a, b = Vector((*a, 0)), Vector((*b, 0))
    d = b - a
    up = Vector((0, 0, 1))
    for h, r in ((0.32, 0.045), (top - z, 0.075)):
        g.rod(a + up * (z + h), b + up * (z + h), r, "Metal", 6, caps=False)
    n = max(1, round(d.length / step))
    for i in range(1, n):
        p = a + d * i / n
        g.rod(p + up * (z + 0.32), p + up * (top - 0.06), 0.022, "Metal", 3, caps=False)
    m = max(1, round(d.length / post))
    for i in range(m + 1):
        p = a + d * i / m
        g.box((p.x - 0.07, p.y - 0.07, z), (p.x + 0.07, p.y + 0.07, top), "Metal")
        g.box((p.x - 0.36, p.y - 0.36, z), (p.x + 0.36, p.y + 0.36, z + 0.3), "Concrete", 0.04)
    PERCHES.append({"kind": "rail", "points": [list(a + up * (top + 0.07)), list(b + up * (top + 0.07))]})


def ladder(g, at, facing, z0, z1, hoop=True):
    """facing is the direction away from the wall."""
    at, f = Vector((*at, 0)), Vector((*facing, 0))
    side = Vector((-f.y, f.x, 0)) * 0.62
    up = Vector((0, 0, 1))
    for s in (-1, 1):
        base = at + side * s + f * 0.5
        g.rod(base + up * z0, base + up * z1, 0.05, "Metal", 6)
        if hoop:
            g.tube([base + up * z1, base + up * (z1 + 1.1), base + up * (z1 + 1.6) - f * 0.5, base + up * (z1 + 1.1) - f * 1.1, base + up * z1 - f * 1.1], 0.05, "Metal", 5)
    k = z0 + 0.5
    while k < z1 + 0.4:
        g.rod(at + side + f * 0.5 + up * k, at - side + f * 0.5 + up * k, 0.035, "Metal", 5, caps=False)
        k += 0.72


def ac_unit(g, x, y, z, w=3.4, d=1.7, h=2.5, turn=0.0):
    g.place = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(turn), 4, "Z")
    for s in (-1, 1):
        g.box((s * w * 0.36 - 0.12, -d / 2, 0), (s * w * 0.36 + 0.12, d / 2, 0.28), "Dark")
    g.box((-w / 2, -d / 2, 0.28), (w / 2, d / 2, h), "Metal", 0.05)
    g.box((-w / 2 - 0.04, -d / 2 - 0.04, h), (w / 2 + 0.04, d / 2 + 0.04, h + 0.08), "MetalTop")
    r = min(w * 0.27, (h - 0.5) * 0.42)
    c = Vector((-w * 0.18, -d / 2, 0.28 + (h - 0.28) / 2))
    g.rod(c + Vector((0, 0.02, 0)), c + Vector((0, -0.05, 0)), r, "Dark", 20)
    g.rod(c + Vector((0, 0, 0)), c + Vector((0, -0.09, 0)), r * 0.28, "Metal", 12)
    for k in range(6):
        a = k * math.pi / 6
        v = Vector((math.cos(a), 0, math.sin(a))) * r
        g.rod(c + v + Vector((0, -0.075, 0)), c - v + Vector((0, -0.075, 0)), 0.018, "Metal", 3, caps=False)
    for i in range(5):
        g.box((w * 0.2, -d / 2 - 0.03, 0.6 + i * 0.34), (w * 0.43, -d / 2, 0.76 + i * 0.34), "Dark")
    g.place = Matrix()


def turbine_vent(g, x, y, z, s=1.0):
    g.rod((x, y, z), (x, y, z + 0.8 * s), 0.34 * s, "Metal", 14)
    g.rod((x, y, z + 0.78 * s), (x, y, z + 0.9 * s), 0.55 * s, "Metal", 14)
    g.ball((x, y, z + 1.25 * s), 0.56 * s, "Metal", 0.85, 2)
    g.rod((x, y, z + 1.68 * s), (x, y, z + 1.76 * s), 0.3 * s, "MetalTop", 12)


def duct(g, points, z, size=0.9):
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        lo = (min(x0, x1) - size / 2, min(y0, y1) - size / 2, z)
        hi = (max(x0, x1) + size / 2, max(y0, y1) + size / 2, z + size)
        g.box(lo, hi, "MetalTop", 0.03)
        length = max(abs(x1 - x0), abs(y1 - y0))
        for i in range(1, int(length / 2.2) + 1):
            t = i * 2.2 / length
            if t >= 1:
                break
            x, y = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
            e = size / 2 + 0.05
            along_x = abs(x1 - x0) > abs(y1 - y0)
            g.box((x - (0.05 if along_x else e), y - (e if along_x else 0.05), z - 0.02),
                  (x + (0.05 if along_x else e), y + (e if along_x else 0.05), z + size + 0.05), "Metal")


def pipe(g, points, r=0.11, mat="Metal"):
    for a, b in zip(points, points[1:]):
        g.rod(a, b, r, mat, 8, caps=False)
    for p in points[1:-1]:
        g.ball(p, r * 1.35, mat)


def crate(g, x, y, z, s=1.7, turn=0.0):
    g.place = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(turn), 4, "Z")
    h, t = s / 2, 0.09
    g.box((-h + t, -h + t, t), (h - t, h - t, s - t), "Wood")
    for a in (-1, 1):
        for b in (-1, 1):
            g.box((a * h - (t * 1.6 if a > 0 else 0), b * h - (t * 1.6 if b > 0 else 0), 0), (a * h + (0 if a > 0 else t * 1.6), b * h + (0 if b > 0 else t * 1.6), s), "Wood")
            for ax in (0, 1):
                lo, hi = [-h, -h, 0], [h, h, s]
                lo[1 - ax] = b * h - (t if b > 0 else 0)
                hi[1 - ax] = b * h + (0 if b > 0 else t)
                lo[2], hi[2] = (0, 0.2) if a < 0 else (s - 0.2, s)
                g.box(lo, hi, "Wood")
    g.place = Matrix()


def bench(g, x, y, z, turn=0.0):
    g.place = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(turn), 4, "Z")
    for s in (-1, 1):
        g.box((s * 1.7 - 0.12, -0.55, 0), (s * 1.7 + 0.12, 0.55, 0.95), "Concrete", 0.03)
    for i in range(3):
        g.box((-2.3, -0.58 + i * 0.4, 0.95), (2.3, -0.24 + i * 0.4, 1.08), "Wood")
    g.place = Matrix()


def dish(g, x, y, z, r=0.9, turn=0.0):
    base = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(turn), 4, "Z")
    g.place = base
    g.rod((0, 0, 0), (0, 0, 1.2), 0.07, "Metal", 8)
    g.place = base @ Matrix.Translation((0, -0.1, 1.45)) @ Matrix.Rotation(math.radians(58), 4, "X")
    for a, b, za, zb in ((0.0, 0.5, 0.0, 0.07), (0.5, 0.82, 0.07, 0.18), (0.82, 1.0, 0.18, 0.28)):
        g.rod((0, 0, za), (0, 0, zb), max(0.03, a * r), "Metal", 18, r2=b * r, caps=False)
        g.rod((0, 0, zb + 0.012), (0, 0, za + 0.012), b * r, "SignFace", 18, r2=max(0.03, a * r), caps=False)
    g.rod((0, -r * 0.8, 0.2), (0, 0, 0.85), 0.025, "Metal", 5)
    g.rod((0, 0, 0.78), (0, 0, 0.92), 0.07, "Dark", 8)
    g.place = Matrix()


def mast(g, x, y, z, h):
    g.rod((x, y, z), (x, y, z + h), 0.09, "Metal", 8, r2=0.05)
    for k, w in ((0.62, 1.5), (0.74, 1.25), (0.86, 1.0), (0.97, 0.75)):
        g.rod((x - w, y, z + h * k), (x + w, y, z + h * k), 0.03, "Metal", 5)
    g.rod((x, y - 0.9, z + h * 0.5), (x, y + 0.9, z + h * 0.5), 0.04, "Metal", 5)
    for a in range(3):
        v = Vector((math.cos(a * 2.1), math.sin(a * 2.1), 0)) * 2.2
        g.rod(Vector((x, y, z + h * 0.6)), Vector((x, y, z)) + v, 0.015, "Cable", 3, caps=False)


def pole(g, x, y, z, h, turn=0.0):
    """Wooden wire pole with two cross-arms. Returns the wire attachment points."""
    POLES.append([(x, y, z), (x, y, z + h)])
    g.box((x - 0.55, y - 0.55, z), (x + 0.55, y + 0.55, z + 0.5), "Concrete", 0.05)
    g.rod((x, y, z), (x, y, z + h), 0.2, "PoleWood", 10, r2=0.14)
    ends = []
    v = Vector((math.cos(math.radians(turn)), math.sin(math.radians(turn)), 0))
    for k, (dz, w) in enumerate(((0.5, 1.7), (1.7, 1.25))):
        top = Vector((x, y, z + h - dz))
        g.place = Matrix.Translation(top) @ Matrix.Rotation(math.radians(turn), 4, "Z")
        g.box((-w, -0.09, -0.1), (w, 0.09, 0.1), "PoleWood")
        for s in (-0.92, 0.92):
            g.rod((s * w, 0, 0.1), (s * w, 0, 0.34), 0.07, "SignFace", 8, r2=0.05)
        g.place = Matrix()
        ends += [top + v * (s * w * 0.92) + Vector((0, 0, 0.34)) for s in (-1, 1)]
        PERCHES.append({"kind": "arm", "points": [list(top - v * w + Vector((0, 0, 0.1))), list(top + v * w + Vector((0, 0, 0.1)))]})
    return ends


def wire(g, a, b, sag, r=0.035):
    a, b = Vector(a), Vector(b)
    n = max(6, int((b - a).length / 2.6))
    pts = [a.lerp(b, i / n) - Vector((0, 0, 4 * sag * (i / n) * (1 - i / n))) for i in range(n + 1)]
    g.tube(pts, r, "Cable", 4)
    WIRES.append([[round(c, 3) for c in p] for p in pts])
    PERCHES.append({"kind": "wire", "points": WIRES[-1]})
    return pts


# ---------------------------------------------------------------- the arena

def main_building():
    g = Mesh("MainBuilding")
    lo, hi = P(24.12, 10.17, 8.81), P(37.33, 20.86, 8.81)
    slab_walls(g, lo, hi, "FacadeA")
    # Terrace floor, in pieces round the stair block.
    a, b = P(24.12, 10.16, 8.81), P(34.48, 20.86, 8.81)
    s = P(32.88, 12.6, 8.81)
    g.poly([(a.x, a.y, 0), (s.x, a.y, 0), (s.x, b.y, 0), (a.x, b.y, 0)], "Terrace")
    g.poly([(s.x, a.y, 0), (b.x, a.y, 0), (b.x, s.y, 0), (s.x, s.y, 0)], "Terrace")
    g.poly([(b.x, a.y, 0), (hi.x, a.y, 0), (hi.x, s.y, 0), (b.x, s.y, 0)], "RoofGravel")
    parapet(g, a.x - 0.3, a.y - 0.3, b.x, b.y + 0.3, 0, 1.35, 1.25, skip=("e",))
    g.box((b.x - 1.0, a.y + 0.95, -0.5), (b.x, s.y, 1.19), "Concrete")
    g.box((b.x - 1.1, a.y + 0.95, 1.19), (b.x + 0.1, s.y, 1.35), "Ledge")

    # Stair block.
    c, d = P(32.88, 12.59, 8.81), P(37.33, 20.86, 11.41)
    g.box((c.x, c.y, 0), (d.x, d.y, d.z), "Plaster")
    g.poly([(c.x, c.y, d.z + 0.12), (d.x, c.y, d.z + 0.12), (d.x, d.y, d.z + 0.12), (c.x, d.y, d.z + 0.12)], "RoofGravel")
    parapet(g, c.x - 0.75, c.y - 0.25, d.x + 0.85, d.y + 0.4, d.z + 0.1, 0.95, 0.9)
    door(g, c.x, P(0, 13.9, 0).y)
    # Tower and water tank.
    e, f = P(34.06, 17.61, 11.46), P(37.0, 20.19, 13.54)
    g.box((e.x, e.y, e.z), (f.x, f.y, f.z), "Plaster")
    g.box((e.x - 0.5, e.y - 0.45, f.z), (f.x + 0.5, f.y + 0.45, f.z + 0.75), "Ledge", 0.05)
    t = P(35.45, 19.35, 13.81)
    g.rod(t, t + Vector((0, 0, 0.3)), 2.6, "Metal", 24)
    g.rod(t + Vector((0, 0, 0.3)), t + Vector((0, 0, 2.7)), 2.4, "SignFace", 24)
    g.rod(t + Vector((0, 0, 1.4)), t + Vector((0, 0, 1.55)), 2.46, "Blue", 24)
    g.rod(t + Vector((0, 0, 2.7)), t + Vector((0, 0, 3.3)), 2.5, "MetalTop", 24, r2=0.6)
    g.rod(t + Vector((0, 0, 3.25)), t + Vector((0, 0, 3.45)), 0.6, "MetalTop", 14)
    # Louvres on the tower, and a pipe up the wall.
    for i in range(7):
        g.box((e.x - 0.08, e.y + 1.6, e.z + 2 + i * 0.35), (e.x, e.y + 4.2, e.z + 2.2 + i * 0.35), "Dark")
    pipe(g, [(c.x - 0.25, 4, 0), (c.x - 0.25, 4, 7.4)], 0.14)
    pipe(g, [(c.x - 0.25, 4.5, 0), (c.x - 0.25, 4.5, 7.4)], 0.09, "Rust")
    # Wall lamp over the door.
    y = P(0, 13.9, 0).y
    g.box((c.x - 1.9, y - 1.8, 6.45), (c.x, y + 1.8, 7.05), "Ledge", 0.05)
    g.box((c.x - 0.35, y + 2.2, 5.2), (c.x, y + 2.8, 5.8), "Yellow", 0.05)
    g.box((c.x - 0.4, y + 2.3, 5.05), (c.x - 0.1, y + 2.7, 5.25), "Glass")
    return g


def door(g, x, y):
    g.box((x - 0.1, y - 1.35, 0.45), (x + 0.05, y + 1.35, 6.45), "Metal")
    g.box((x - 0.14, y - 1.15, 0.5), (x - 0.02, y + 1.15, 6.25), "Blue", 0.02)
    g.box((x - 0.17, y - 0.72, 3.9), (x - 0.13, y + 0.72, 5.6), "Glass")
    for dx in (-0.9, 0.9):
        g.box((x - 0.18, y + dx - 0.05, 3.7), (x - 0.12, y + dx + 0.05, 5.8), "Metal")
    g.rod((x - 0.14, y - 0.85, 3.0), (x - 0.4, y - 0.85, 3.0), 0.06, "Metal", 8)
    g.rod((x - 0.38, y - 0.85, 2.7), (x - 0.38, y - 0.85, 3.3), 0.05, "Metal", 8)
    g.box((x - 1.35, y - 1.4, 0), (x, y + 1.4, 0.45), "Concrete", 0.04)


def railings():
    g = Mesh("Railings")
    z, top = 0.35, 3.5
    w, e = P(24.68, 0, 0).x, P(33.92, 0, 0).x
    s, n = P(0, 10.72, 0).y, P(0, 20.3, 0).y
    c = P(32.85, 0, 0).x
    railing(g, (w, s), (e, s), z, top)
    railing(g, (w, s), (w, n), z, top)
    railing(g, (w, n), (c, n), z, top)
    railing(g, (e, s), (e, P(0, 12.5, 0).y), z, top)
    ladder(g, (P(33.26, 0, 0).x, P(0, 12.6, 0).y), (0, -1), 0, P(0, 0, 11.76).z)
    ladder(g, (P(34.05, 0, 0).x, P(0, 19.5, 0).y), (-1, 0), P(0, 0, 11.46).z, P(0, 0, 13.81).z)
    return g


def equipment():
    g = Mesh("Equipment")
    top = P(0, 0, 11.46).z
    ac_unit(g, -7.6, 11.2, 0)
    ac_unit(g, -3.4, 11.2, 0)
    ac_unit(g, -10.2, 4.6, 0, 3.0, 1.7, 2.2, 90)
    ac_unit(g, 22, -4.6, top, 3.4, 1.8, 2.6)
    ac_unit(g, 17.6, -4.6, top, 3.4, 1.8, 2.6)
    pipe(g, [(-9.4, 12.2, 0.5), (-1.2, 12.2, 0.5), (4, 12.2, 0.5), (11.9, 12.2, 0.5)], 0.1)
    duct(g, [(14.2, 3.5), (14.2, 12.5)], top + 0.3, 1.0)
    for x, y in ((1.5, 10.8), (3.6, 10.8), (-9.8, -9.2)):
        turbine_vent(g, x, y, 0, 1.25)
    turbine_vent(g, 20, 1.4, top, 1.3)
    turbine_vent(g, 23.4, 1.4, top, 1.3)
    # Skylight.
    g.box((-2.6, -1.9, 0), (2.6, 1.9, 0.85), "Concrete", 0.06)
    for s in (-1, 1):
        g.poly([(-2.4, s * 1.7, 0.85), (2.4, s * 1.7, 0.85), (2.4, 0, 1.75), (-2.4, 0, 1.75)][::-s], "Glass")
        g.poly([(s * 2.4, -1.7, 0.85), (s * 2.4, 1.7, 0.85), (s * 2.4, 0, 1.75)][::s], "Glass")
    for x in (-2.4, -0.8, 0.8, 2.4):
        for s in (-1, 1):
            g.rod((x, s * 1.72, 0.87), (x, 0, 1.78), 0.06, "Metal", 5)
    g.rod((-2.45, 0, 1.78), (2.45, 0, 1.78), 0.08, "Metal", 6)
    # Cover.
    crate(g, 7.6, -9.6, 0, 1.8, 8)
    crate(g, 9.4, -10, 0, 1.6, -14)
    crate(g, 8.3, -9.8, 1.8, 1.4, 27)
    crate(g, -6.9, -2.6, 0, 1.8, 20)
    crate(g, 8.2, 8.2, 0, 1.9, -9)
    crate(g, 8.6, 6.1, 0, 1.5, 12)
    bench(g, -4.6, -11, 0)
    bench(g, 1.4, -11, 0)
    bench(g, -10.6, -3.4, 0, 90)
    # Old scoreboard panel leaning area: a low screen wall in the middle of the terrace.
    for y in (3.4, 6.2):
        g.box((4.2, y - 0.1, 0), (4.4, y + 0.1, 3.2), "Metal")
    g.box((4.22, 3.2, 0.5), (4.38, 6.4, 3.1), "Corrugated")
    # Dishes and masts.
    dish(g, 13.6, 14.6, top, 1.1, 30)
    dish(g, 24, 4.4, top, 0.9, -40)
    mast(g, 16.9, 7.4, P(0, 0, 13.81).z, 7.5)
    return g


def neighbour_west():
    """A lower brick building, with the rocket launcher spot behind a chimney."""
    g = Mesh("NeighbourWest")
    z, x0, x1, y0, y1 = -5.0, -43, -23, -12, 11
    slab_walls(g, (x0, y0), (x1, y1, z), "Brick")
    g.poly([(x0, y0, z + 0.03), (x1, y0, z + 0.03), (x1, y1, z + 0.03), (x0, y1, z + 0.03)], "RoofGravel")
    parapet(g, x0 - 0.2, y0 - 0.2, x1 + 0.2, y1 + 0.2, z, 1.3, 0.8, "Brick")
    g.box((-37, 2.5, z), (-34.4, 5.1, z + 4.6), "Brick")
    g.box((-37.25, 2.25, z + 4.6), (-34.15, 5.35, z + 5), "Ledge", 0.05)
    for x in (-36.3, -35.1):
        g.rod((x, 3.8, z + 5), (x, 3.8, z + 5.9), 0.36, "Rust", 12, r2=0.3)
    g.box((-31.5, -9.5, z), (-26.6, -5, z + 3.6), "Corrugated")
    g.box((-31.9, -9.9, z + 3.6), (-26.2, -4.6, z + 3.85), "MetalTop")
    g.box((-26.6, -8, z), (-26.5, -6.4, z + 2.9), "Blue")
    ac_unit(g, -39.5, -6, z, 3.6, 1.8, 2.6, 90)
    ac_unit(g, -29, 7.6, z)
    duct(g, [(-39.5, 0), (-32.5, 0)], z + 0.3, 0.9)
    turbine_vent(g, -32, 8.4, z, 1.3)
    crate(g, -27, 0.6, z, 1.8, 15)
    crate(g, -38.6, 8, z, 1.7, -20)
    return g


def neighbour_north():
    """A taller block with a billboard: the sniper's perch, and very exposed."""
    g = Mesh("NeighbourNorth")
    z, x0, x1, y0, y1 = 4.5, -10, 14, 27, 44
    slab_walls(g, (x0, y0), (x1, y1, z), "FacadeB")
    g.poly([(x0, y0, z + 0.03), (x1, y0, z + 0.03), (x1, y1, z + 0.03), (x0, y1, z + 0.03)], "RoofGravel")
    parapet(g, x0 - 0.2, y0 - 0.2, x1 + 0.2, y1 + 0.2, z, 1.2, 0.8)
    # Billboard on a steel frame, facing the arena.
    for x in (-6, -1, 4):
        g.rod((x, 38.2, z), (x, 38.2, z + 9.4), 0.14, "Metal", 8)
        g.rod((x, 41.4, z), (x, 38.3, z + 6.5), 0.1, "Metal", 6)
        g.rod((x, 41.4, z + 0.1), (x, 38.2, z + 0.1), 0.1, "Metal", 6)
    g.box((-8.2, 37.7, z + 3.4), (6.2, 38.0, z + 9.2), "Corrugated")
    g.box((-8, 37.6, z + 3.6), (6, 37.72, z + 9), "SignFace")
    g.box((-8.4, 37.0, z + 3.2), (6.4, 38.0, z + 3.35), "Metal")
    sign(g, (-1, 37.58, z + 6.3))
    PERCHES.append({"kind": "rail", "points": [[-8.2, 37.85, z + 9.2], [6.2, 37.85, z + 9.2]]})
    ac_unit(g, 10, 33, z, 3.6, 1.8, 2.6)
    ac_unit(g, 10, 36.5, z, 3.6, 1.8, 2.6)
    g.box((-7.5, 30, z), (-3.5, 33.5, z + 3.8), "Plaster")
    g.box((-7.9, 29.6, z + 3.8), (-3.1, 33.9, z + 4.1), "Ledge", 0.05)
    turbine_vent(g, 1.5, 32, z, 1.3)
    turbine_vent(g, 4.5, 32, z, 1.3)
    crate(g, 0.5, 29.6, z, 1.8, 10)
    dish(g, 12, 41.5, z, 1.2, 60)
    return g


def sign(g, at):
    """The billboard: a flying pigeon silhouette and the word ROOST, cut from plain shapes."""
    x, y, z = at
    bird = [(-2.9, 0.2), (-1.9, 0.75), (-1.35, 0.55), (-0.5, 1.9), (0.35, 2.25), (0.1, 0.75), (1.0, 0.35), (2.2, 0.5), (1.9, -0.05), (0.7, -0.35), (-0.8, -0.45), (-1.9, 0.0)]
    # Two triangles fans keep the concave outline correct.
    from mathutils.geometry import tessellate_polygon
    pts = [Vector((x + px * 1.0 - 3.4, y, z + pz)) for px, pz in bird]
    for tri in tessellate_polygon([pts]):
        t = [pts[i] for i in tri]
        if (t[1] - t[0]).cross(t[2] - t[0]).y > 0:
            t.reverse()
        g.poly(t, "SignBlue")
    text = bpy.data.curves.new("Roost", "FONT")
    text.body, text.size, text.resolution_u, text.offset = "ROOST", 2.15, 3, 0.04
    ob = bpy.data.objects.new("Roost", text)
    bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.update()
    import bmesh
    t = bmesh.new()
    t.from_mesh(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh())
    bmesh.ops.triangulate(t, faces=t.faces)
    g.add(t, "SignRed", Matrix.Translation((x - 0.4, y - 0.01, z - 0.6)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
    bpy.data.objects.remove(ob)


def wires_and_poles():
    g = Mesh("WiresAndPoles")
    a = pole(g, -11.2, -13.0, 0, 10.5, 65)
    b = pole(g, 9.6, 14.4, 0, 11, 65)
    w = pole(g, -25.5, 8.5, -5, 13.5, 100)
    n = pole(g, -7.5, 28.6, 4.5, 10, 20)
    t = pole(g, 24.2, -7.2, P(0, 0, 11.46).z, 7.5, 80)
    for i in range(4):
        wire(g, a[i], b[i], 1.9 - 0.2 * (i % 2))
    for i in (0, 1, 3):
        wire(g, a[i], w[i], 1.6)
        wire(g, w[i], n[i], 2.3)
    for i in (0, 1, 2):
        wire(g, b[i], n[i], 1.0)
        wire(g, a[i], t[i], 2.2)
    wire(g, b[3], P(34.4, 17.9, 14.05), 0.5)
    # Lines that run off into the city.
    for i in (0, 1):
        wire(g, w[i], Vector((-78, 22 + i * 1.5, 2)), 3)
        wire(g, t[i], Vector((74, -30 + i * 1.5, 4)), 3)
    return g


def city():
    g = Mesh("City")
    rng = random.Random(11)
    for i in range(-3, 3):  # in tiles, reaching past the fog
        for j in range(-3, 3):
            x, y = i * 140, j * 140
            g.poly([(x, y, -46), (x + 140, y, -46), (x + 140, y + 140, -46), (x, y + 140, -46)], "Streets")
    placed = [(-48, -18, 30, 50)]  # keep clear of the arena
    for ring, count in ((62, 13), (100, 20), (150, 26)):
        for i in range(count):
            a = (i + rng.uniform(-0.25, 0.25)) / count * math.tau
            r = ring * rng.uniform(0.92, 1.15)
            x, y = math.cos(a) * r, math.sin(a) * r + 6
            w, d = rng.uniform(16, 27), rng.uniform(16, 27)
            box = (x - w / 2 - 3, y - d / 2 - 3, x + w / 2 + 3, y + d / 2 + 3)
            if any(box[0] < p[2] and box[2] > p[0] and box[1] < p[3] and box[3] > p[1] for p in placed):
                continue
            placed.append(box)
            h = -46 + 5 * round(rng.uniform(5, 9.5) if ring < 80 else rng.uniform(7, 16) if ring < 120 else rng.uniform(10, 24))
            m = rng.choice(["FacadeA", "FacadeB", "FacadeC", "FacadeC"])
            g.box((x - w / 2, y - d / 2, -46), (x + w / 2, y + d / 2, h), m)
            g.box((x - w / 2 - 0.4, y - d / 2 - 0.4, h), (x + w / 2 + 0.4, y + d / 2 + 0.4, h + 0.9), "Ledge")
            if ring < 120:
                g.box((x - w * 0.2, y - d * 0.1, h + 0.9), (x + w * 0.12, y + d * 0.25, h + 4.4), "Concrete")
                if rng.random() < 0.5:
                    g.rod((x + w * 0.3, y, h + 0.9), (x + w * 0.3, y, h + 4.2), 1.7, "Rust", 12)
    return g


def christmas():
    """Snow drifts, strings of lights and one real-looking tree. Nothing toy-like."""
    g = Mesh("Christmas")
    rng = random.Random(4)

    def drift(x, y, z, r, squash=0.3):
        g.ball((x, y, z - r * 0.08), r, "SnowPile", squash, 2, 0.08, rng.randrange(999))
    for x, y, r in ((-12.4, 13.2, 2.4), (-10.4, 14, 1.6), (11.2, 13.4, 1.7), (-12.6, -12.9, 1.9), (13.6, -13, 2.0), (12, -9.7, 1.3), (5.4, 13.8, 1.3), (-12.7, 0.6, 1.2), (4.6, 7.2, 1.2)):
        drift(x, y, 0, r)
    for x, y, r in ((-41.6, 9.6, 2.2), (-24.6, -10.6, 2.0), (-33.6, -8.6, 1.4), (-41.6, -10.6, 1.6)):
        drift(x, y, -5, r)
    for x, y, r in ((-8.6, 42.4, 2.2), (12.6, 28.4, 1.8), (-2.4, 34.2, 1.4)):
        drift(x, y, 4.5, r)
    top = P(0, 0, 11.46).z
    for x, y, r in ((13.4, -7.4, 1.5), (24.6, 14.8, 1.6), (15, 14.8, 1.4)):
        drift(x, y, top, r)

    bulbs = ["BulbWarm", "BulbWarm", "BulbRed", "BulbWarm", "BulbBlue"]

    def lights(pts, gap=1.1, drop=0.12):
        run, k = 0.0, 0
        for a, b in zip(pts, pts[1:]):
            a, b = Vector(a), Vector(b)
            L = (b - a).length
            while run < L:
                p = a.lerp(b, run / L)
                g.ball((p.x, p.y, p.z - drop), 0.085, bulbs[k % 5], 1.35, 1)
                run += gap
                k += 1
            run -= L
    w, s, n, c = P(24.68, 0, 0).x, P(0, 10.72, 0).y, P(0, 20.3, 0).y, P(32.85, 0, 0).x
    e = P(33.92, 0, 0).x
    for a, b in (((w, s), (e, s)), ((w, s), (w, n)), ((w, n), (c, n))):
        k = round((Vector(b) - Vector(a)).length / 5.4)
        pts = []
        for i in range(k):  # swags between the posts
            for j in range(5):
                t = (i + j / 5) / k
                pts.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, 3.42 - 0.75 * 4 * (j / 5) * (1 - j / 5)))
        pts.append((*b, 3.42))
        g.tube(pts, 0.02, "Cable", 3)
        lights(pts, 0.95)
    lights(WIRES[0], 1.6, 0.16)
    lights(WIRES[1], 1.6, 0.16)

    # The tree, by the stair block.
    x, y = 7.9, 1.2
    g.rod((x, y, 0), (x, y, 0.9), 0.95, "Dark", 14, r2=1.1)
    g.rod((x, y, 0.8), (x, y, 1.8), 0.2, "Wood", 8)
    layers = 17
    for i in range(layers):
        t = i / (layers - 1)
        z, r = 1.5 + t * 5.6, 2.35 * (1 - t) ** 0.85 + 0.16
        n_b = max(7, int(26 * (1 - t * 0.6)))
        for k in range(n_b):
            a = (k + 0.5 * (i % 2)) / n_b * math.tau + rng.uniform(-0.1, 0.1)
            d = Vector((math.cos(a), math.sin(a), 0))
            q = Vector((-d.y, d.x, 0))
            length = r * rng.uniform(0.84, 1.1)
            root, tip = Vector((x, y, z + 0.42)), Vector((x, y, z - 0.3 * (1 - t))) + d * length
            mid = root.lerp(tip, 0.55)
            wide = 0.1 * r + 0.09
            m = "SnowPile" if rng.random() < 0.16 else "PineNeedles"
            up = Vector((0, 0, 0.12))
            for u, v in ((q, -q), (-q, q)):
                g.poly([root, mid + u * wide - up, tip] if u == q else [root, tip, mid + u * wide - up], "PineNeedles")
            g.poly([root + up * 0.6, mid - q * wide * 0.7 + up * 0.3, tip + up * 0.2, mid + q * wide * 0.7 + up * 0.3], m)
            if rng.random() < 0.26:
                g.ball(tip.lerp(root, 0.12) - up * 0.3, 0.085, rng.choice(bulbs), 1, 1)
    g.ball((x, y, 7.55), 0.2, "BulbWarm", 1.2, 1)
    return g


def sky():
    """A 360 degree sky in the layout of Unity's panoramic skybox: soft clouds on a flat layer, so they shrink towards the horizon."""
    h, w = 1024, 2048
    lon = (0.5 - (np.arange(w) + 0.5) / w) * math.tau
    lat = (0.5 - (np.arange(h) + 0.5) / h) * math.pi
    y = np.sin(lat)[:, None] * np.ones((1, w))
    x, z = np.cos(lat)[:, None] * np.cos(lon), np.cos(lat)[:, None] * np.sin(lon)
    stops = [(-0.05, "93A9BA"), (0.0, "C3D3DE"), (0.10, "A3C2DC"), (0.32, "6C9FD0"), (1.0, "3B6FB0")] if not SNOW else \
            [(-0.05, "7D5A62"), (0.0, "D98F6E"), (0.07, "BD7F80"), (0.2, "7C6A92"), (0.5, "3D4577"), (1.0, "1F2850")]
    at = [a for a, _ in stops]
    c = np.stack([np.interp(y, at, [hexcol(q)[k] for _, q in stops]) for k in range(3)], axis=2)
    sun = np.array([0.55, 0.95, 0.75] if not SNOW else [1, 0.28, 0.5])
    sun = sun / np.linalg.norm(sun)
    near = np.clip(x * sun[0] + y * sun[1] + z * sun[2], 0, 1)
    c = mix(c, hexcol("FFF3DC" if not SNOW else "FFB27A"), near ** 24 * 0.35 + near ** 900 * 0.9)
    n = 1024
    puffs = noise(n, 0.2, 61, rough=3.4) * 0.8 + noise(n, 0.05, 62, rough=3) * 0.2

    def layer(size, shift=0.0):
        k = size / (np.maximum(y, 0) + 0.22)
        u, v = ((x * k + 0.37 + shift) % 1) * n, ((z * k * 1.7 + 0.61 + shift) % 1) * n
        u0, v0 = u.astype(int), v.astype(int)
        fu, fv = u - u0, v - v0
        u0, v0, u1, v1 = u0 % n, v0 % n, (u0 + 1) % n, (v0 + 1) % n
        return (puffs[v0, u0] * (1 - fu) + puffs[v0, u1] * fu) * (1 - fv) + (puffs[v1, u0] * (1 - fu) + puffs[v1, u1] * fu) * fv
    a = layer(0.3)
    cover = np.clip((a - 0.5) * 2.6, 0, 1)
    cover = cover * cover * (3 - 2 * cover) * np.clip((y - 0.02) * 6, 0, 1)
    shade = np.clip((a - layer(0.3, 0.02)) * 4 + 0.7, 0, 1)
    lit, dark = ("FFFFFF", "B4C2D2") if not SNOW else ("D9948A", "5F5580")
    cloud = mix(np.ones_like(c) * hexcol(dark), hexcol(lit), shade)
    save("Sky", mix(c, cloud, cover * (0.8 if not SNOW else 0.55)))


def build(theme):
    global SNOW
    SNOW = theme == "xmas"
    WIRES.clear()
    PERCHES.clear()
    POLES.clear()
    textures()
    parts = [main_building(), railings(), equipment(), neighbour_west(), neighbour_north(), wires_and_poles(), city()]
    if SNOW:
        parts.append(christmas())
    return [p.finish() for p in parts]


if __name__ == "__main__":
    out, theme = sys.argv[sys.argv.index("--") + 1:][:2]
    kit.OUT = os.path.join(os.path.abspath(out), theme)
    os.makedirs(kit.OUT, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    made = build(theme)
    for o in made:
        print("TRIANGLES", o.name, kit.triangles(o))
    print("TOTAL", sum(kit.triangles(o) for o in made), "materials", len(kit.MATERIALS))
    sky()
    kit.describe("Rooftop", perches=[{"kind": p["kind"], "points": kit.unity(p["points"])} for p in PERCHES], poles=[{"kind": "pole", "points": kit.unity(p)} for p in POLES])
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(kit.OUT, "Rooftop.blend"))
    kit.export(os.path.join(kit.OUT, "Rooftop.fbx"), made)
