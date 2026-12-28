"""Repack local Flash cultivation art. Run from the Unity project with Python + Pillow + Java."""
import json
from pathlib import Path
from subprocess import run
import xml.etree.ElementTree as ET

from PIL import Image, ImageDraw

raw = Path("LocalAssets/raw/aoqi-flash")
work = Path("LocalAssets/work/stage5a/pack")
output = Path("ExternalData/packs/base/ui/cultivation_v1")
work.mkdir(parents=True, exist_ok=True)
output.mkdir(parents=True, exist_ok=True)


def export(source, ids, kind):
    run(["java", "-jar", "LocalAssets/tools/ffdec/ffdec.jar",
         "-config", "useMsaaForExport=true,msaaGridForExport=4",
         "-selectid", ids, "-zoom", "2", "-format", "shape:png",
         "-export", kind, str(work), str(raw / source)], check=True)


export("ui_panels/petpackage_petpackage_res.swf", "1374,1554,1805,1855,2458", "shape")
export("m1/proficient/proficient.swf", "233", "binaryData")
export("m1/proficient/proficient_res.swf", "150,439", "sprite")

icons = {}
for item in json.loads(Path("Assets/_Project/Configs/cultivation-items.json").read_text("utf8"))["items"]:
    if item["kind"] == "potion" and item["value"] < 3:
        continue
    key = f"item_{item['id']}"
    icons[key] = Path("Assets/_Project/ArtUI/Icons/Items") / (key + ".png")

# ProficientIcon.as uses the attr frame of ic in addition to individually
# loaded proficient/proficienticon/icon{id}.swf (absent from the local archive).
attrs = next(work.glob("DefineSprite_439*"))
for row in ET.parse(next(work.glob("233_*.bin"))).findall(".//proinfo"):
    icons["potential_" + row.attrib["id"]] = attrs / (row.attrib["attr"] + ".png")

icons.update(item_1098=work / "DefineSprite_150/1.png", magic=work / "1554.png",
             yellow=work / "1805.png", potion_slot=work / "2458.png",
             star_slot=work / "1855.png")

sheet = Image.new("RGB", (8 * 124, 120 * ((len(icons) + 7) // 8)), "#638bba")
draw = ImageDraw.Draw(sheet)
for i, (key, src) in enumerate(icons.items()):
    icon = Image.open(src).convert("RGBA")
    if key == "star_slot":
        base = Image.open(work / "1374.png").convert("RGBA").resize(icon.size, Image.Resampling.LANCZOS)
        icon = Image.alpha_composite(base, icon)
    icon = icon.crop(icon.getbbox())
    icon.save(output / (key + ".png"))
    icon.thumbnail((110, 88))
    x, y = i % 8 * 124, i // 8 * 120
    sheet.paste(icon, (x + (124 - icon.width) // 2, y + (90 - icon.height) // 2), icon)
    draw.text((x + 10, y + 91), key, fill="white")
sheet.save(work.parent / "cultivation_v1_qa.png")
print(f"Packed {len(icons)} assets to {output}")

# Two supplemental UI masks for the status strip and arrow. Keep them separate
# from the Flash export inventory and avoid relying on a TMP arrow glyph.
for shape, size in [("tier_strip", (728, 72)), ("tier_arrow", (80, 40))]:
    mask = Image.new("RGBA", (size[0]*3, size[1]*3))
    pen = ImageDraw.Draw(mask)
    if shape == "tier_strip":
        pen.rounded_rectangle((0, 0, mask.width-1, mask.height-1), 108, fill="white")
    else:
        pen.polygon([(0,42), (174,42), (174,0), (239,60), (174,119), (174,78), (0,78)], fill="white")
    mask.resize(size, Image.Resampling.LANCZOS).save(output / (shape + ".png"))
