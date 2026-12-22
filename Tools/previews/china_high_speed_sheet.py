"""Compose Blender renders: python china_high_speed_sheet.py INPUT OUTPUT.png."""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root / "Tools/assets"))
from china_high_speed import ROSTER, MAGLEVS, DISPLAY_NAMES

source, target = map(Path, sys.argv[1:3])
representatives = {}
for name, family, *_ in ROSTER:
    representatives.setdefault(family, name)
models = [(name, "end") for name in representatives.values()]
models += [("CRH2E-NG", "car"), ("CR400AF-AE", "car"), ("CR400AF", "pan")]
if "--maglev-only" in sys.argv:
    models = []
models += [(spec[0], "end") for spec in MAGLEVS]
labels = DISPLAY_NAMES
sheet = Image.new("RGB", (1200, 70 + 220 * ((len(models) + 2) // 3)), "#202833")
draw = ImageDraw.Draw(sheet)
font = ImageFont.load_default(size=20)
title = "CHINA MAGLEV | 6 production variants" if "--maglev-only" in sys.argv else "CHINA TRAINS | 57 high-speed + 6 maglev variants"
draw.text((20, 15), title, font=font, fill="white")
for i, (name, role) in enumerate(models):
    x, y = (i % 3) * 400, 70 + (i // 3) * 220
    with Image.open(source / ("cn-" + name.lower() + "-" + role + ".png")) as tile:
        sheet.paste(tile.resize((400, 180), Image.Resampling.LANCZOS).convert("RGB"), (x, y))
    draw.text((x + 12, y + 183), labels.get(name, name) + " / " + role, font=font, fill="white")
target.parent.mkdir(parents=True, exist_ok=True)
sheet.save(target)
print(target)
