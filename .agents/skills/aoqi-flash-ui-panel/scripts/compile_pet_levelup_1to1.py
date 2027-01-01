"""Export LevelUpPanelRes and calibrate both fruit result pages from materialuse."""
import json
import subprocess
import xml.etree.ElementTree as ET

from compile_pet_evolution_1to1 import CONFIG, PACK, snapshots
from swf_stage_compiler import (FFDEC, ROOT, bake_scaling_grid_for_placement,
                                clone_sprite, export_stage_batch, find_sprite)

WORK = ROOT / "LocalAssets/work/pet_levelup_1to1"
PANEL, ARROW = 130, 107
ORIGIN = (270, 20)
GAIN_ORIGIN = (20, 20)


def prepare(root):
    tags = find_sprite(root, PANEL).find("subTags")
    names = {t.get("name") for t in tags if t.get("name")}
    clone_sprite(root, PANEL, 501, frame_idx=1, strip_names=names,
                 strip_cids={ARROW}, strip_edit_text=False)
    for frame, objects in enumerate(snapshots(root, ARROW), 1):
        if frame not in (1, 4, 7):
            continue
        cid = 600 + frame
        clone_sprite(root, ARROW, cid)
        clip = find_sprite(root, cid)
        clip.set("frameCount", "1")
        clip.find("subTags")[:] = objects + [ET.Element("item", type="ShowFrameTag")]
        clone_sprite(root, PANEL, 700 + frame, frame_idx=1, remap_cids={ARROW: cid})
        sub = find_sprite(root, 700 + frame).find("subTags")
        sub[:] = [p for p in sub if p.get("characterId") == str(cid) or p.get("type") == "ShowFrameTag"]
    clone_sprite(root, 223, 801, frame_idx=1, strip_cids={222})
    clone_sprite(root, 243, 802, frame_idx=1, strip_edit_text=False, remap_cids={223: 801},
                 strip_names={"petname", "lv", "exp", "nextexp", "upgradeEft1", "upgradeEft2", "ok"})
    for cid in (2, 7, 11, 215):
        bake_scaling_grid_for_placement(root, 802, cid)
    for cid in (2, 7, 11, 13, 15, 17):
        bake_scaling_grid_for_placement(root, 501, cid)


def flash_fields(root, sprite, offset):
    children = {}
    for t in find_sprite(root, sprite).find("subTags"):
        if t.get("type") == "ShowFrameTag":
            break
        if t.get("name"):
            children[t.get("name")] = t
    fields = {t.get("characterID"): t.find("bounds") for t in root.find("tags") if t.get("type") == "DefineEditTextTag"}

    def anchor(name):
        mat = children[name].find("matrix")
        return [pos + int(mat.get("translate"+axis))/10 for axis, pos in zip("XY", offset)]

    def text_rect(name):
        x, y = anchor(name)
        bounds = fields[children[name].get("characterId")]
        l, t, r, b = [int(bounds.get(k))/10 for k in ("Xmin", "Ymin", "Xmax", "Ymax")]
        return dict(x=round(x+l, 1), y=round(y+t, 1), w=round(r-l, 1), h=round(b-t, 1))

    return anchor, text_rect


def gain_exp_layout(root, panel, image):
    im, bg = image
    # Align to the existing button and fill crops in the shared materialuse pack.
    offset = tuple(2*pos + panel["bg"][axis] - bg[axis] for axis, pos in zip("xy", GAIN_ORIGIN))
    anchor, text_rect = flash_fields(root, 243, offset)
    panel["bg"].update(w=bg["w"], h=bg["h"])
    im.save(PACK / panel["bg"]["png"])
    x, y = anchor("ic")
    radius = 60 * 1.328  # GainExpPanel.initData: centered 60px FANG icon at 2x.
    panel["iconRect"] = dict(x=round(x-radius, 2), y=round(y-radius, 2), w=2*radius, h=2*radius)
    for name, key in (("petname", "petNameRect"), ("lv", "petLevelRect"),
                      ("exp", "gainExpRect"), ("nextexp", "nextExpRect")):
        panel[key] = text_rect(name)
    panel["fps"] = int(float(root.get("frameRate")))


def main():
    WORK.mkdir(exist_ok=True, parents=True)
    xml = WORK / "materialuse.xml"
    source = ROOT / "LocalAssets/raw/aoqi-flash/ui_panels/materialuse/materialuse_resource.swf"
    subprocess.run(["java", "-jar", str(FFDEC), "-swf2xml", str(source), str(xml)], check=True)
    root = ET.parse(xml).getroot()
    assert find_sprite(root, ARROW).get("frameCount") == "9"
    specs = [("base", 501, *ORIGIN)] + [(f"arrow_{n}", 700+n, *ORIGIN) for n in (1, 4, 7)]
    specs.append(("gain_base", 802, *GAIN_ORIGIN))
    images = export_stage_batch(xml, WORK, "levelup", prepare, specs)
    data = json.loads(CONFIG.read_text(encoding="utf-8"))
    gain_exp_layout(root, data["popups"]["pet_gainexp"], images.pop("gain_base"))
    panel = data["popups"]["pet_levelup"]
    out = PACK / "levelup"
    out.mkdir(exist_ok=True, parents=True)
    bg = images["base"][1]
    dx = (data["stageWidth"] - bg["w"]) // 2 - bg["x"]
    dy = (data["stageHeight"] - bg["h"]) // 2 - bg["y"]
    rect = images["arrow_1"][1]
    for key, (im, bounds) in images.items():
        assert key == "base" or bounds == rect
        im.save(out / (key + ".png"))
    panel["bg"] = dict(bg, png="levelup/base.png", x=bg["x"]+dx, y=bg["y"]+dy)
    panel["fps"] = int(float(root.get("frameRate")))
    panel["arrows"] = dict(rect, x=rect["x"]+dx, y=rect["y"]+dy,
                           frames=[f"levelup/arrow_{n}.png" for n in (1, 4, 7) for _ in range(3)])

    anchor, text_rect = flash_fields(root, PANEL, (2*ORIGIN[0]+dx, 2*ORIGIN[1]+dy))
    x, y = anchor("ic")
    panel["petPortraitRect"] = dict(x=round(x-120, 1), y=round(y-240, 1), w=240, h=240)
    for prefix, key in (("o", "oldStatRects"), ("n", "newStatRects")):
        panel[key] = [text_rect(prefix+k) for k in ("pa", "pd", "ma", "md", "ua", "ud", "hp", "speed")]
    for name, key in (("petname", "petNameRect"), ("lv", "petLevelRect"), ("bpup", "bpDeltaRect")):
        panel[key] = text_rect(name)
    # Keep the existing 2x clearance between the red arrow and wide TMP digits.
    panel["bpDeltaRect"]["x"] += 16
    for path in (CONFIG, PACK / CONFIG.name):
        path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
