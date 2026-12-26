"""Copies the finished art from out/ into the Unity project. Files that are the same in both themes are stored once.

Run:  python to_unity.py
"""
import filecmp
import shutil
from pathlib import Path

HERE = Path(__file__).resolve().parent
OUT, ART = HERE / "out", HERE.parents[1] / "Feather Ruse" / "Assets" / "Art" / "Shooter"
KEEP = {".fbx", ".png", ".json"}


def copy(src, folder):
    dst = ART / folder / src.name
    dst.parent.mkdir(parents=True, exist_ok=True)
    if not dst.exists() or not filecmp.cmp(src, dst, shallow=False):
        shutil.copyfile(src, dst)
        print("updated", folder, src.name)


for f in OUT.iterdir():
    if f.suffix in KEEP:
        copy(f, "../App" if f.name.startswith("App") else "Birds")
day, xmas = OUT / "day", OUT / "xmas"
for f in day.iterdir():
    if f.suffix in KEEP and f.name != "perches.json":
        twin = xmas / f.name
        copy(f, "Shared" if f.suffix == ".png" and twin.exists() and filecmp.cmp(f, twin, shallow=False) else "Day")
for f in xmas.iterdir():
    if f.suffix in KEEP and f.name != "perches.json" and not (ART / "Shared" / f.name).exists():
        copy(f, "Xmas")
