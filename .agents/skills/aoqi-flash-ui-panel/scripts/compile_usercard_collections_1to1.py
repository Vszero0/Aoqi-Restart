"""Build the offline ride handbook and Qiqi selector from the local Flash symbols."""
import json
import subprocess

from PIL import Image
import swf_stage_compiler as sc

raw = sc.ROOT / "LocalAssets/raw/aoqi-flash/paperdoll_all_versions"
work = sc.ROOT / "LocalAssets/work/usercard_1to1/collections"
pack = sc.ROOT / "ExternalData/packs/base/paperdoll"
output = pack / "ui/collections"


def export(source, name, specs, prepare=None):
    xml = work / (name + ".xml")
    swf = raw / (source + ".swf")
    if not xml.exists() or swf.stat().st_mtime > xml.stat().st_mtime:
        subprocess.run(["java", "-jar", str(sc.FFDEC), "-swf2xml", str(swf), str(xml)],
                       check=True, stdout=subprocess.DEVNULL)

    def setup(root):
        sc.strip_scaling_grids(root)
        if prepare:
            prepare(root)

    result = sc.export_stage_batch(xml, work, name, setup, specs)
    for key, (im, rect) in result.items():
        print(key, rect, flush=True)
        im.save(work / (key + ".png"))


def isolate(root, src, dest, *keep, frame=1):
    sc.clone_sprite(root, src, dest, frame_idx=frame, strip_edit_text=False)
    tags = sc.find_sprite(root, dest).find("subTags")
    for p in list(tags):
        if p.get("type", "").startswith("PlaceObject") and int(p.get("characterId", 0)) not in keep:
            tags.remove(p)


def ride(root):
    isolate(root, 173, 3000, 7, 9, 11, 13, 15, 17, 19, 35, 36, 38, 40, 49, 51,
            64, 110, 145, 164, 167, 171)
    isolate(root, 173, 3001, 45)
    isolate(root, 173, 3002, 22)
    isolate(root, 173, 3003, 31)
    sc.strip_sprite_children(root, 31, strip_cids=(30,))
    isolate(root, 33, 3004, 32, frame=4)


def qiqi(root):
    isolate(root, 141, 3000, 2, 4, 56, 140)
    isolate(root, 141, 3001, 138)
    isolate(root, 141, 3002, 8)
    isolate(root, 47, 3003, 16)
    isolate(root, 47, 3004, 23)
    isolate(root, 47, 3005, 38)
    for i, frame in enumerate((1, 4, 6, 7)):
        isolate(root, 128, 3010+i, 83, 99, 115, 127, frame=frame)
    for i, depth in enumerate(("2", "5")):
        isolate(root, 56, 3020+i, 52)
        tags = sc.find_sprite(root, 3020+i).find("subTags")
        for p in list(tags):
            if p.get("depth") and p.get("depth") != depth:
                tags.remove(p)
    sc.strip_sprite_children(root, 56, strip_cids=(52, 55))


def extract():
    export("ride_v1/ridecardhandbook__ridecardhandbook", "handbook", [
        ("ride", 3000, 0, 0), ("ride_close", 3001, 0, 0), ("arrows", 3002, 0, 0),
        ("slots", 3003, 0, 0), ("selected", 3004, 211.4, 164.55)], ride)
    export("ride_v2/ridev2__ridev2_main", "actions",
           [("mount", 378, 200, 200), ("dismount", 387, 200, 200)])
    export("robot_qiqi/robot__changerobotpanel", "change", [
        ("qiqi", 3000, 480, 280), ("qiqi_close", 3001, 480, 280),
        ("unfollow", 3002, 480, 280), ("change", 3003, 211.6, 144),
        ("using", 3004, 211.6, 144), ("caption", 3005, 211.6, 144),
        ("prev", 3020, 145.95, 236.3), ("next", 3021, 145.95, 236.3),
        *((f"base{i+1}", 3010+i, 200, 200) for i in range(4))], qiqi)
    for i, cid in enumerate((38, 49, 43, 64, 57), 1):
        def card(root):
            isolate(root, cid, 3000, 2, 11, 27, 29, 33)
            sc.strip_sprite_children(root, cid, keep_only_frame=1)
        export(f"robot_qiqi/robot__qiqichange__qiqichange{i}", f"robot{i}",
               [(f"special{i}", cid, 211.6, 144), ("blank", 3000, 211.6, 144)], card)


def save_pair(key, image):
    image.save(output / (key + ".png"))
    gray = image.convert("LA").convert("RGBA")
    gray.save(output / (key + "_locked.png"))


def build():
    def art(key):
        return Image.open(work / (key + ".png")).convert("RGBA")

    for key in ("ride", "ride_close", "selected", "mount", "dismount", "qiqi", "qiqi_close",
                "change", "using", "unfollow", "prev", "next"):
        image = art(key)
        assert image.width > 4, key
        image.save(output / (key + ".png"))
    # Split the two buttons and first empty slot on the exported layer, never the reference PNG.
    arrows = art("arrows")
    for key, top, bottom in (("up", 0, 130), ("down", 580, arrows.height)):
        section = arrows.crop((0, top, arrows.width, bottom))
        section.crop(section.getbbox()).save(output / (key + ".png"))
    slots = art("slots")
    slot = slots.crop((0, 0, slots.width, 145))
    slot.crop(slot.getbbox()).save(output / "slot.png")

    catalog = json.loads((pack / "paperdoll_catalog.json").read_text(encoding="utf-8-sig"))
    for form in catalog["qiqiForms"]:
        uid = form["id"]
        if 30001 <= uid <= 30004:
            image = art("blank")
            figure = art(f"base{uid-30000}")
            image.alpha_composite(figure, ((355-figure.width)//2, 273-figure.height))
        else:
            # Both appearances of 海灵酷小奇 share the same official change card.
            image = art(f"special{4 if uid == 30604 else uid-30100}")
        image.alpha_composite(art("caption"), (25, 295))
        save_pair(str(uid), image)

    # First ride cel at original scale, keeping front/back separate for the rider.
    for mount in catalog["v1Mounts"]:
        data = json.loads((pack / "skins" / (mount["skinKey"]+".json")).read_text())
        atlas = Image.open(pack / "skins" / data["image"]).convert("RGBA")
        for part in data["parts"]:
            cell = part["rows"][6][0]
            if cell:
                x, y, width, height = cell[:4]
                save_pair(part["no"], atlas.crop((x, y, x+width, y+height)))


if __name__ == "__main__":
    work.mkdir(parents=True, exist_ok=True)
    output.mkdir(parents=True, exist_ok=True)
    extract()
    build()
