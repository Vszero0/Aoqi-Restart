"""Rebuild the shared EvolutionPanelRes layers from the local battle_gainexp_res.swf."""
import copy
import json
import subprocess
import xml.etree.ElementTree as ET

from PIL import Image, ImageOps
from swf_stage_compiler import ROOT, FFDEC, clone_sprite, export_stage_batch, find_sprite

WORK = ROOT / "LocalAssets/work/pet_evolution_1to1"
PACK = ROOT / "ExternalData/packs/base/ui/classic_popups"
CONFIG = ROOT / "Assets/_Project/Configs/classic-popups-1to1-layout.json"
PANEL, MOVIE, ARROWS = 307, 275, 306
ORIGIN = (280, 78)


def snapshots(root, cid):
    """Resolve PlaceObject2 deltas, including inherited colour transforms and holds."""
    active = {}
    for tag in find_sprite(root, cid).find("subTags"):
        kind, depth = tag.get("type"), tag.get("depth")
        if kind == "ShowFrameTag":
            yield list(copy.deepcopy(active).values())
        elif kind == "RemoveObject2Tag":
            del active[depth]
        elif kind == "PlaceObject2Tag":
            if tag.get("placeFlagMove") == "false":
                active[depth] = copy.deepcopy(tag)
                continue
            obj = active[depth]
            for attr in tag:
                old = obj.find(attr.tag)
                if old is not None:
                    obj.remove(old)
                obj.append(copy.deepcopy(attr))
                obj.set("placeFlagHas" + attr.tag[0].upper() + attr.tag[1:], "true")


def prepare(root):
    panel = find_sprite(root, PANEL).find("subTags")
    names = {p.get("name") for p in panel if p.get("name")}
    clone_sprite(root, PANEL, 501, strip_names=names, strip_cids={ARROWS}, strip_edit_text=False)
    for src in [ARROWS, MOVIE]:
        for frame, objects in enumerate(snapshots(root, src), 1):
            if not objects or (src == ARROWS and frame not in (1, 4, 7)):
                continue
            snapshot = 600 + frame if src == MOVIE else 700 + frame
            clone_sprite(root, src, snapshot)
            clip = find_sprite(root, snapshot)
            clip.set("frameCount", "1")
            clip.find("subTags")[:] = objects + [ET.Element("item", type="ShowFrameTag")]
            clone_sprite(root, PANEL, snapshot + 200, remap_cids={src: snapshot})
            sub = find_sprite(root, snapshot + 200).find("subTags")
            sub[:] = [p for p in sub if p.get("characterId") == str(snapshot) or p.get("type") == "ShowFrameTag"]


def main():
    WORK.mkdir(exist_ok=True, parents=True)
    xml = WORK / "gainexp.xml"
    source = ROOT / "LocalAssets/raw/aoqi-flash/ui_panels/battle_gainexp_res.swf"
    subprocess.run(["java", "-jar", str(FFDEC), "-swf2xml", str(source), str(xml)], check=True)
    root = ET.parse(xml).getroot()
    movie = find_sprite(root, MOVIE)
    tags = list(movie.find("subTags"))
    label = next(i for i, p in enumerate(tags) if p.get("name") == "showNewIcon")
    # Flash passes the 1-based FrameLabel.frame directly to zero-based addFrameScript.
    reveal_index = 1 + sum(p.get("type") == "ShowFrameTag" for p in tags[:label])
    count = int(movie.get("frameCount"))
    assert (count, reveal_index, int(find_sprite(root, ARROWS).get("frameCount"))) == (40, 25, 9)
    specs = [("base", 501, *ORIGIN)]
    specs += [(f"arrow_{n}", 900 + n, *ORIGIN) for n in (1, 4, 7)]
    specs += [(f"spin_{n}", 800 + n, *ORIGIN) for n, objs in enumerate(snapshots(root, MOVIE), 1) if objs]
    images = export_stage_batch(xml, WORK, "evolution", prepare, specs)
    data = json.loads(CONFIG.read_text(encoding="utf-8"))
    panel = data["popups"]["pet_evolve"]
    out = PACK / "evolution"
    out.mkdir(exist_ok=True, parents=True)

    def layer(key):
        im, rect = images[key]
        im.save(out / (key + ".png"))
        return dict(png=f"evolution/{key}.png", **rect)

    panel["bg"] = layer("base")
    # The existing button already has its Flash scale-9 geometry baked.
    ok = Image.open(PACK / panel["btnOk"]["png"]).convert("RGBA")
    gray = ImageOps.grayscale(ok)
    gray.putalpha(ok.getchannel("A"))
    gray.convert("RGBA").save(out / "ok_disabled.png")
    # Stage coordinates for the bottom-centred ic container and Flash text boxes.
    children = {p.get("name"): p for p in find_sprite(root, PANEL).find("subTags")}
    fields = {t.get("characterID"): t.find("bounds") for t in root.find("tags") if t.get("type") == "DefineEditTextTag"}

    def anchor(name):
        mat = children[name].find("matrix")
        return [2 * pos + int(mat.get("translate" + axis)) / 10 for axis, pos in zip("XY", ORIGIN)]

    def text_rect(name):
        x, y = anchor(name)
        b = fields[children[name].get("characterId")]
        l, t, r, bottom = [int(b.get(k)) / 10 for k in ("Xmin", "Ymin", "Xmax", "Ymax")]
        return dict(x=round(x+l, 1), y=round(y+t, 1), w=round(r-l, 1), h=round(bottom-t, 1))

    x, y = anchor("ic")
    panel["petPortraitRect"] = dict(x=round(x-130, 1), y=round(y-240, 1), w=260, h=240)
    for i, key in enumerate(("oldStatRects", "newStatRects")):
        panel[key] = [text_rect(k+str(i)) for k in ("patt", "pdef", "matt", "mdef", "uatt", "udef", "hp", "speed")]
    panel["petNameRect"] = text_rect("petname")
    panel["petLevelRect"] = text_rect("lv")
    panel["fps"] = int(float(root.get("frameRate")))
    panel["revealIndex"] = reveal_index
    def timeline(keys):
        frames, unique, rect = [], {}, None
        for key in keys:
            if key not in images or not images[key][0].getbbox():
                frames.append(None)
                continue
            im, bounds = images[key]
            rect = rect or bounds
            assert rect == bounds, "All frames must use the same registered rectangle"
            pixels = im.tobytes()
            if pixels not in unique:
                unique[pixels] = layer(key)["png"]
            frames.append(unique[pixels])
        return dict(**rect, frames=frames)

    panel["arrows"] = timeline(f"arrow_{n}" for n in (1, 4, 7) for _ in range(3))
    panel["spin"] = timeline(f"spin_{n}" for n in range(1, count+1))
    for path in (CONFIG, PACK / CONFIG.name):
        path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
