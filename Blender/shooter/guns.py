"""The three guns, the rocket they fire and the pad that guns are picked up from. All original designs.

Run:  blender -b --factory-startup --python guns.py -- <output_dir>
Barrels point along -Y (forward in Unity). The origin of each gun sits on the harness rail.
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit
from kit import Mesh, material, mix, noise, save


def skins():
    """Painted metal and polymer with light wear."""
    n = 256
    fine, spots = noise(n, 0.01, 1, rough=1.2), noise(n, 0.12, 2)
    brushed = noise(n, 0.02, 3, stretch=(0.15, 3))

    def skin(name, base, worn, amount, rough, metal):
        c = np.ones((n, n, 3)) * kit.hexcol(base)
        c = c * (0.88 + 0.24 * fine[..., None]) * (0.92 + 0.16 * brushed[..., None])
        c = mix(c, kit.hexcol(worn), np.clip((spots - 0.86) * 5, 0, 1) * np.clip(fine * 3 - 1.2, 0, 1) * amount)
        material(name, save(name, c), tile=0.3, rough=rough, metal=metal)
    skin("GunSteel", "3A3E44", "8A8F96", 0.6, 0.38, 0.85)
    skin("GunBlack", "1E2023", "4A4D52", 0.5, 0.62, 0.1)
    skin("GunTan", "8C7752", "B7A684", 0.45, 0.7, 0.0)
    skin("GunOlive", "4B5238", "8B8A72", 0.6, 0.62, 0.1)
    material("GunLens", color="14202E", rough=0.05, metal=0.6)
    material("GunRed", color="B8341F", rough=0.5)
    material("GunBrass", color="B48A3C", rough=0.35, metal=0.9)


def pistol():
    g = Mesh("Pistol")
    # Slide with angled nose and rear cuts, over a polymer frame.
    g.extrude([(-0.27, 0.115), (-0.255, 0.165), (0.105, 0.165), (0.12, 0.15), (0.12, 0.1), (-0.27, 0.1)], 0.052, "GunSteel", 0.006)
    for i in range(6):
        g.box((-0.0285, 0.045 + i * 0.011, 0.112), (0.0285, 0.050 + i * 0.011, 0.158), "GunBlack")
    g.box((-0.0275, -0.075, 0.128), (-0.018, 0.0, 0.158), "GunBlack", 0.002)      # ejection port
    g.extrude([(-0.245, 0.1), (0.125, 0.1), (0.13, 0.075), (0.09, 0.06), (0.02, 0.055), (-0.1, 0.055), (-0.245, 0.068)], 0.046, "GunBlack", 0.004)
    g.extrude([(0.035, 0.062), (0.112, 0.07), (0.142, -0.06), (0.13, -0.075), (0.066, -0.075), (0.055, -0.06)], 0.044, "GunBlack", 0.006)
    g.extrude([(0.07, -0.073), (0.132, -0.073), (0.137, -0.09), (0.068, -0.09)], 0.048, "GunSteel", 0.003)
    for z in (-0.04, -0.015, 0.01, 0.035):  # grip ribs
        g.box((-0.0245, 0.065 + (0.035 - z) * 0.2, z), (0.0245, 0.112 + (0.035 - z) * 0.2, z + 0.008), "GunSteel")
    g.tube([(0, -0.055, 0.058), (0, -0.06, 0.02), (0, -0.045, 0.0), (0, 0.02, -0.002), (0, 0.05, 0.02)], 0.006, "GunBlack", 5)
    g.tube([(0, -0.006, 0.056), (0, -0.016, 0.034), (0, -0.01, 0.014)], 0.006, "GunSteel", 5)
    g.rod((0, -0.25, 0.135), (0, -0.315, 0.135), 0.017, "GunSteel", 12)            # threaded muzzle
    g.rod((0, -0.302, 0.135), (0, -0.318, 0.135), 0.021, "GunSteel", 12)
    g.rod((0, -0.3185, 0.135), (0, -0.3195, 0.135), 0.011, "GunBlack", 10)
    g.box((-0.004, -0.25, 0.163), (0.004, -0.235, 0.182), "GunBlack")
    g.box((-0.004, -0.2345, 0.172), (0.004, -0.2335, 0.18), "GunRed")
    for s in (-1, 1):
        g.box((0.007 * s - 0.005, 0.085, 0.163), (0.007 * s + 0.005, 0.1, 0.183), "GunBlack")
    g.box((-0.016, -0.23, 0.03), (0.016, -0.14, 0.062), "GunBlack", 0.004)         # under-barrel light
    g.rod((0, -0.225, 0.045), (0, -0.236, 0.045), 0.012, "GunLens", 10)
    return g.finish()


def rocket_launcher():
    g = Mesh("RocketLauncher")
    y0, y1, z = -0.46, 0.4, 0.14
    g.rod((0, y0, z), (0, y1, z), 0.066, "GunOlive", 20, caps=False)
    g.rod((0, y0 - 0.02, z), (0, y0 + 0.05, z), 0.078, "GunSteel", 20)
    for y in (-0.2, 0.06, 0.22):
        g.rod((0, y, z), (0, y + 0.028, z), 0.072, "GunBlack", 20)
    g.rod((0, y1 - 0.01, z), (0, y1 + 0.09, z), 0.066, "GunSteel", 20, r2=0.1)     # rear blast cone
    g.rod((0, y1 + 0.0905, z), (0, y1 + 0.0915, z), 0.086, "GunBlack", 16)
    g.box((-0.074, -0.17, z - 0.03), (-0.062, -0.02, z + 0.03), "GunTan")          # stencil plate
    for i in range(3):
        g.box((-0.0755, -0.15 + i * 0.045, z - 0.014), (-0.074, -0.128 + i * 0.045, z + 0.014), "GunRed")
    # Grips, trigger housing and shoulder rest.
    g.extrude([(-0.13, 0.085), (-0.05, 0.085), (-0.04, 0.05), (-0.125, 0.05)], 0.04, "GunBlack", 0.004)
    g.extrude([(-0.1, 0.055), (-0.052, 0.055), (-0.03, -0.05), (-0.075, -0.055)], 0.036, "GunBlack", 0.006)
    g.tube([(0, -0.13, 0.055), (0, -0.14, 0.02), (0, -0.085, 0.015)], 0.005, "GunBlack", 5)
    g.extrude([(-0.33, 0.082), (-0.29, 0.082), (-0.285, -0.02), (-0.325, -0.02)], 0.034, "GunBlack", 0.006)
    g.extrude([(0.1, 0.08), (0.24, 0.08), (0.23, 0.045), (0.17, 0.03), (0.11, 0.045)], 0.05, "GunBlack", 0.006)
    # Optic on a side bracket.
    g.box((-0.012, -0.16, z + 0.06), (0.012, -0.08, z + 0.085), "GunSteel", 0.002)
    g.box((-0.028, -0.19, z + 0.083), (0.028, -0.05, z + 0.135), "GunBlack", 0.008)
    g.box((-0.02, -0.1915, z + 0.092), (0.02, -0.19, z + 0.126), "GunLens")
    g.box((-0.02, -0.05, z + 0.092), (0.02, -0.0485, z + 0.126), "GunLens")
    rocket(g, Vector((0, y0 + 0.02, z)))
    return g.finish()


def rocket(g, nose_base):
    y, z = nose_base.y, nose_base.z
    g.rod((0, y + 0.1, z), (0, y - 0.05, z), 0.05, "GunOlive", 16)
    g.rod((0, y - 0.05, z), (0, y - 0.065, z), 0.05, "GunRed", 16)
    g.rod((0, y - 0.065, z), (0, y - 0.16, z), 0.05, "GunOlive", 16, r2=0.022)
    g.rod((0, y - 0.16, z), (0, y - 0.185, z), 0.018, "GunBrass", 12, r2=0.008)


def rocket_projectile():
    g = Mesh("Rocket")
    rocket(g, Vector((0, 0, 0)))
    g.rod((0, 0.1, 0), (0, 0.24, 0), 0.026, "GunSteel", 12)
    g.rod((0, 0.24, 0), (0, 0.27, 0), 0.026, "GunBlack", 12, r2=0.036)
    for k in range(4):
        g.place = Matrix.Rotation(k * math.pi / 2, 4, "Y")
        g.extrude([(0.14, 0.024), (0.2, 0.09), (0.25, 0.09), (0.24, 0.024)], 0.005, "GunSteel")
    return g.finish()


def sniper():
    g = Mesh("Sniper")
    z = 0.12
    g.rod((0, -0.12, z), (0, -0.66, z), 0.0165, "GunSteel", 12, r2=0.013)
    for i in range(6):
        g.box((-0.0175, -0.2 - i * 0.035, z - 0.004), (0.0175, -0.183 - i * 0.035, z + 0.004), "GunBlack")  # flutes
    g.rod((0, -0.64, z), (0, -0.75, z), 0.026, "GunBlack", 14)                    # muzzle brake
    for y in (-0.665, -0.69, -0.715):
        g.box((-0.0275, y - 0.007, z - 0.01), (0.0275, y + 0.007, z + 0.01), "GunSteel")
    g.rod((0, -0.7505, z), (0, -0.7515, z), 0.012, "GunLens", 10)
    g.box((-0.024, -0.14, z - 0.026), (0.024, 0.13, z + 0.026), "GunSteel", 0.008)      # receiver
    g.box((-0.0255, -0.06, z - 0.004), (-0.02, 0.03, z + 0.02), "GunBlack")
    g.extrude([(-0.42, 0.098), (0.14, 0.098), (0.15, 0.065), (0.06, 0.05), (-0.12, 0.05), (-0.4, 0.07)], 0.05, "GunTan", 0.008)
    for i in range(5):
        g.box((-0.0262, -0.38 + i * 0.05, 0.078), (0.0262, -0.352 + i * 0.05, 0.088), "GunBlack")
    # Thumbhole stock with cheek rest and pad.
    g.extrude([(0.13, 0.115), (0.2, 0.118), (0.42, 0.125), (0.42, 0.095), (0.22, 0.085), (0.15, 0.065)], 0.042, "GunTan", 0.007)
    g.extrude([(0.33, 0.1), (0.42, 0.1), (0.42, -0.03), (0.385, -0.03), (0.33, 0.02)], 0.042, "GunTan", 0.007)
    g.extrude([(0.17, 0.03), (0.35, 0.03), (0.35, 0.008), (0.2, -0.004)], 0.036, "GunTan", 0.006)
    g.extrude([(0.09, 0.075), (0.15, 0.08), (0.185, -0.045), (0.135, -0.055)], 0.038, "GunTan", 0.008)
    g.box((-0.02, 0.23, 0.12), (0.02, 0.36, 0.145), "GunBlack", 0.007)
    g.box((-0.022, 0.42, -0.032), (0.022, 0.44, 0.127), "GunBlack", 0.006)
    g.extrude([(-0.07, 0.055), (0.01, 0.055), (0.0, -0.03), (-0.075, -0.022)], 0.03, "GunSteel", 0.004)   # magazine
    g.tube([(0, 0.02, 0.052), (0, 0.02, 0.015), (0, 0.07, 0.01), (0, 0.095, 0.03)], 0.005, "GunBlack", 5)
    g.tube([(0, 0.06, 0.052), (0, 0.05, 0.035), (0, 0.055, 0.02)], 0.005, "GunSteel", 5)
    g.rod((-0.02, 0.09, z), (-0.07, 0.1, z - 0.03), 0.006, "GunSteel", 8)              # bolt
    g.ball((-0.074, 0.101, z - 0.033), 0.014, "GunBlack", detail=1)
    # Long scope.
    s = z + 0.085
    g.box((-0.012, -0.15, z + 0.024), (0.012, 0.1, z + 0.034), "GunBlack")
    for y in (-0.1, 0.04):
        g.box((-0.016, y - 0.012, z + 0.03), (0.016, y + 0.012, s + 0.02), "GunSteel", 0.003)
    g.rod((0, -0.15, s), (0, 0.1, s), 0.019, "GunBlack", 14)
    g.rod((0, -0.15, s), (0, -0.21, s), 0.019, "GunBlack", 14, r2=0.034)
    g.rod((0, -0.21, s), (0, -0.28, s), 0.034, "GunBlack", 14)
    g.rod((0, 0.1, s), (0, 0.13, s), 0.019, "GunBlack", 14, r2=0.028)
    g.rod((0, 0.13, s), (0, 0.18, s), 0.028, "GunBlack", 14)
    g.rod((0, -0.2805, s), (0, -0.2815, s), 0.029, "GunLens", 14)
    g.rod((0, 0.1805, s), (0, 0.1815, s), 0.023, "GunLens", 14)
    g.rod((0, -0.03, s), (0, -0.03, s + 0.036), 0.013, "GunSteel", 10)
    g.rod((0, -0.03, s), (0.036, -0.03, s), 0.013, "GunSteel", 10)
    # Folded bipod.
    g.box((-0.02, -0.41, 0.05), (0.02, -0.375, 0.072), "GunSteel", 0.003)
    for k in (-1, 1):
        g.rod((0.018 * k, -0.39, 0.056), (0.026 * k, -0.18, 0.034), 0.006, "GunSteel", 6)
        g.rod((0.026 * k, -0.18, 0.034), (0.0265 * k, -0.165, 0.032), 0.009, "GunBlack", 6)
    return g.finish()


def pad():
    """A low round stand with a warm ring, bolted to the roof."""
    g = Mesh("Pad")
    g.rod((0, 0, 0), (0, 0, 0.05), 0.62, "GunBlack", 28)
    g.rod((0, 0, 0.05), (0, 0, 0.09), 0.56, "GunSteel", 28, r2=0.5)
    g.rod((0, 0, 0.09), (0, 0, 0.102), 0.46, "PadGlow", 28)
    g.rod((0, 0, 0.102), (0, 0, 0.112), 0.38, "GunBlack", 28)
    for k in range(6):
        a = math.radians(60 * k + 30)
        g.rod((0.585 * math.cos(a), 0.585 * math.sin(a), 0.05), (0.585 * math.cos(a), 0.585 * math.sin(a), 0.066), 0.022, "GunSteel", 6)
    return g.finish()


def build():
    skins()
    material("PadGlow", color="F2A33A", rough=0.6, glow="F2A33A", glow_strength=1.6)
    return [pistol(), rocket_launcher(), sniper(), rocket_projectile(), pad()]


if __name__ == "__main__":
    kit.OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    made = build()
    for o in made:
        print("TRIANGLES", o.name, kit.triangles(o))
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(kit.OUT, "Guns.blend"))
    kit.export(os.path.join(kit.OUT, "Guns.fbx"), made)
    # The muzzle is the middle of the vertices at the very front.
    tips = []
    for o in made[:4]:
        front = min(v.co.y for v in o.data.vertices)
        ring = [v.co for v in o.data.vertices if v.co.y < front + 0.004]
        tips.append({"kind": o.name, "points": kit.unity([(0, front, sum(c.z for c in ring) / len(ring))])})
    kit.describe("Guns", muzzles=tips)
