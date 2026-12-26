"""Pictures for the effects and the weapon buttons: feather, smoke, muzzle flash, and side views of the guns.

Run after guns.py:  blender -b --factory-startup --python fx.py -- <output_dir>
"""
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit


def save(name, rgb, alpha):
    h, w = alpha.shape
    img = bpy.data.images.new(name, w, h, alpha=True)
    data = np.empty((h, w, 4), np.float32)
    data[..., :3], data[..., 3] = np.clip(rgb, 0, 1), np.clip(alpha, 0, 1)
    img.pixels.foreach_set(data[::-1].ravel())
    img.filepath_raw = os.path.join(kit.OUT, name + ".png")
    img.file_format = "PNG"
    img.save()


def field(n):
    p = (np.arange(n) + 0.5) / n * 2 - 1
    return np.meshgrid(p, p)


def feather(n=128):
    x, y = field(n)
    x = x - 0.16 * (1 - y * y) + 0.08                          # a gentle curve
    t = (y + 0.92) / 1.6                                       # 0 at the tip, 1 where the vane ends
    width = 0.34 * np.sqrt(np.clip(t, 0, 1)) * np.clip((1.06 - t) * 5, 0, 1)
    barbs = 0.5 + 0.5 * np.sin((y * 1.0 - np.abs(x) * 0.9) * 78)
    split = np.clip(np.abs(np.sin((y - np.abs(x) * 0.9) * 9 + 1)) * 9, 0, 1)   # a few gaps in the edge
    vane = np.clip((width * (0.86 + 0.14 * split) - np.abs(x)) * n / 3, 0, 1)
    shaft = np.clip((0.022 - np.abs(x)) * n / 2, 0, 1) * (y > -0.86) * (y < 0.94)
    shade = 0.8 + 0.14 * barbs - 0.24 * np.clip(0.35 - t, 0, 1)
    rgb = np.repeat(np.maximum(shade, shaft * 0.98)[..., None], 3, 2) * np.array([0.97, 0.98, 1.0])
    save("Feather", rgb, np.maximum(vane, shaft))


def smoke(n=128):
    """Four different puffs in a 2 x 2 sheet."""
    sheet, tone = np.zeros((n * 2, n * 2)), np.zeros((n * 2, n * 2))
    x, y = field(n)
    r = np.hypot(x, y)
    for k in range(4):
        big, fine = kit.noise(n, 0.45, 40 + k, rough=3.6), kit.noise(n, 0.16, 50 + k, rough=3.4)
        puff = np.clip((0.86 - r + (big - 0.5) * 0.9 + (fine - 0.5) * 0.35) * 1.7, 0, 1) * np.clip((0.97 - r) * 7, 0, 1)
        at = np.s_[(k // 2) * n:(k // 2 + 1) * n, (k % 2) * n:(k % 2 + 1) * n]
        sheet[at] = puff * 0.85
        tone[at] = np.clip(0.72 + (big - 0.5) * 0.5 + (fine - 0.5) * 0.3 - y * 0.16, 0, 1)  # lit from above
    save("Smoke", np.repeat(tone[..., None], 3, 2), sheet)


def flash(n=128):
    x, y = field(n)
    r, a = np.hypot(x, y), np.arctan2(y, x)
    spikes = 0.34 + 0.3 * np.abs(np.cos(a * 2.5 + 0.4)) ** 5 + 0.2 * np.abs(np.cos(a * 4 + 1.1)) ** 9
    heat = np.clip(1 - r / spikes, 0, 1)
    glow = np.clip(1 - r, 0, 1) ** 3 * 0.5
    v = np.clip(heat * 1.7 + glow, 0, 1)
    rgb = np.stack([np.clip(v * 2.2, 0, 1), np.clip(v * 1.35, 0, 1) * 0.92, np.clip(v * v * 1.1, 0, 1)], 2)
    save("Flash", rgb, v)


def icons():
    """Plain white side views, drawn by Blender from the real models."""
    bpy.ops.wm.open_mainfile(filepath=os.path.join(kit.OUT, "Guns.blend"))
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "FLAT"
    scene.display.shading.color_type = "SINGLE"
    scene.display.shading.single_color = (1, 1, 1)
    scene.display.render_aa = "16"
    scene.view_settings.view_transform = "Standard"
    scene.render.film_transparent = True
    scene.render.resolution_x, scene.render.resolution_y = 256, 128
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    cam = bpy.data.objects.new("Side", bpy.data.cameras.new("Side"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.type = "ORTHO"
    cam.rotation_euler = (math.pi / 2, 0, -math.pi / 2)        # from the bird's right, so barrels point right
    guns = ["Pistol", "RocketLauncher", "Sniper"]
    for name in guns:
        for o in scene.objects:
            if o.type == "MESH":
                o.hide_render = o.name != name
        co = np.array([bpy.data.objects[name].matrix_world @ v.co for v in bpy.data.objects[name].data.vertices])
        lo, hi = co.min(0), co.max(0)
        cam.data.ortho_scale = max(hi[1] - lo[1], (hi[2] - lo[2]) * 2) * 1.06
        cam.location = (-3, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2)
        scene.render.filepath = os.path.join(kit.OUT, "Icon" + name + ".png")
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    kit.OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
    bpy.ops.wm.read_factory_settings(use_empty=True)
    feather()
    smoke()
    flash()
    icons()
