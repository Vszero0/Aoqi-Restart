"""Restore the Flash combat feedback in the base HUD. No fonts or generated artwork."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

from PIL import Image

ROOT = Path(__file__).resolve().parents[4]
RAW = ROOT / "LocalAssets/raw/aoqi-flash/common"
WORK = ROOT / "LocalAssets/work/battle_hud_flash"
HUD = ROOT / "ExternalData/packs/base/ui/battle/hud_atlas.json"
FFDEC = ROOT / "LocalAssets/tools/ffdec/ffdec.jar"

# Native JPEG3 + alpha, identity placements in Effect5..9 and Effect10000..10001.
WORDS = {"miss": 85, "block": 122, "crit": 132, "counter": 128, "immune": 94,
         "strong": 91, "weak": 88, "strong_grass": 41, "strong_water": 6,
         "strong_fire": 13, "strong_dark": 44, "strong_light": 38}
# Effect10 (#121) uses the original JPEG3s twice each, except the last frame.
SHIELD = {f"block_shield_{i}": 105 + 2*i for i in range(8)}
BACKGROUNDS = {"water": 507, "fire": 515, "light": 526, "grass": 530, "dark": 535}
STATUS = {"hero": 2, "sleep": 10, "dispel": 13, "stun": 15, "undying": 25,
          "poison": 31, "burn": 66, "freeze": 108, "passive": 115}
# Child sprites of Number* in common_res. Order is 0..9, plus, minus and optional head.
NUMBERS = {
    "grass": (*range(466, 486, 2), 462, 464),
    "water": (147, 149, 151, 167, *range(153, 165, 2), 143, 145),
    "fire": (*range(224, 254, 3), 256, 254),
    "dark": (343, 363, *range(345, 361, 2), 339, 341),
    "light": (*range(440, 460, 2), 436, 438),
    "red": (430, 400, 406, 409, 412, 415, 418, 421, 424, 427, 433, 403),
    "green": (191, 171, 175, 177, 179, 181, 183, 185, 187, 189, 173, 193),
    "yellow": (*range(309, 337, 3), 303, 306),
    "gray": (*range(271, 299, 3), 265, 268),
    "shield": (*range(372, 391, 2), 368, 370, 395),
}


def extract(java, tmp, package, kind, ids):
    out = tmp / (package + "_" + kind)
    cmd = [java, "-Dapple.awt.UIElement=true", "-Xmx1024m", "-jar", str(FFDEC)]
    if kind == "sprite":
        cmd += ["-config", "useMsaaForExport=true,msaaGridForExport=4", "-zoom", "2"]
    cmd += ["-selectid", ",".join(map(str, ids)), "-format", kind + ":png",
            "-export", kind, str(out), str(RAW / (package + ".swf"))]
    subprocess.run(cmd, check=True, timeout=180, stdout=subprocess.DEVNULL)
    return out


def flash_tiles(java, tmp, pivots):
    def bitmap(package, mapping):
        folder = extract(java, tmp, package, "image", mapping.values())
        for name, cid in mapping.items():
            im = Image.open(folder / f"{cid}.png").convert("RGBA")
            # #500 places #498 at (0,0); preserve the four transparent pixels on each edge.
            if name == "red_screen" and (im.size != (968, 568) or im.getbbox() != (4, 4, 964, 564)):
                raise ValueError("Unexpected RedScreenRes bitmap registration")
            yield name, im if name in SHIELD or name == "red_screen" else im.crop(im.getbbox())

    def vectors(package, mapping):
        folder = extract(java, tmp, package, "sprite", mapping.values())
        paths = {int(d.name.split("_")[1]): d for d in folder.glob("DefineSprite_*")}
        for name, cid in mapping.items():
            # Keep the HitNum registration point across crops. FFDec's common canvas
            # starts at approximately (-3.35, -5) Flash px for all ten 2x exports.
            count = name.startswith("hit_num_")
            for frame in (range(1, 6) if count else [17 if name == "callout_passive" else 1]):
                im = Image.open(paths[cid] / f"{frame}.png").convert("RGBA")
                box = im.getbbox()
                if not box:
                    raise ValueError(f"Empty {package} #{cid} F{frame}")
                tile = im.crop(box)
                key = f"{name}_f{frame}" if count and frame < 5 else name
                if count:
                    pivots[key] = [(6.7 - box[0]) / tile.width, (box[3] - 10) / tile.height]
                    if frame == 5:
                        for held in (6, 7, 8):
                            if Image.open(paths[cid] / f"{held}.png").convert("RGBA") != im:
                                raise ValueError(f"HitNum #{cid} F{held} no longer holds F5")
                yield key, tile

    yield from bitmap("battle_common_effect", {**{"callout_" + k: v for k, v in WORDS.items()}, **SHIELD})
    yield from bitmap("ui_res", {"multihit_word": 454, "multihit_flash": 456, "red_screen": 498})
    yield from vectors("buffer_res", {"callout_" + k: v for k, v in STATUS.items()})
    keys = [*'0123456789', 'plus', 'minus', 'head']
    digits = {f"num_{color}_{key}": cid for color, ids in NUMBERS.items() for key, cid in zip(keys, ids)}
    digits.update({f"num_{color}_bg": cid for color, cid in BACKGROUNDS.items()})
    yield from vectors("common_res", digits)
    yield from vectors("ui_res", {f"hit_num_{n}": cid for n, cid in enumerate([398, *range(425, 400, -3)])})
    for package, prefix in [("damage_health", "hp"), ("damage_shield", "sp")]:
        digits = {f"total_{prefix}_{n}": 3 + 4*n for n in range(10)}
        digits[f"total_{prefix}_unit"] = 42 if prefix == "hp" else 43
        yield from vectors(package, digits)


def unpack(meta, image):
    for key, sprite in meta["sprites"].items():
        x, y, w, h = sprite["rect"]
        top = image.height - y - h
        yield key, image.crop((x, top, x+w, top+h))


def repack(meta, tiles):
    # Preserve all other HUD sprites, keys, pivots and padding. AtlasReader uses bottom-left Y.
    width = meta["width"]
    pad = 4
    x = y = pad
    row = 0
    positions = {}
    for key in sorted(tiles, key=lambda k: (-tiles[k].height, -tiles[k].width, k)):
        w, h = tiles[key].size
        if w + 2*pad > width:
            raise ValueError(f"HUD slot too wide: {key}")
        if x + w + pad > width:
            x, y, row = pad, y + row + pad, 0
        positions[key] = (x, y)
        x += w + pad
        row = max(row, h)
    height = (y + row + pad + 3) // 4 * 4
    image = Image.new("RGBA", (width, height))
    meta["height"] = height
    for key, (x, y) in positions.items():
        tile = tiles[key]
        image.paste(tile, (x, y))
        meta["sprites"][key]["rect"] = [x, height-y-tile.height, *tile.size]
    return image


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--java", default="java")
    parser.add_argument("--check", action="store_true", help="Compare the active atlas against the SWFs")
    args = parser.parse_args()
    meta = json.loads(HUD.read_text(encoding="utf-8"))
    if meta["clips"] or meta["schemaVersion"] != 2:
        raise ValueError("Expected a static v2 HUD")
    png = HUD.with_name(meta["image"])
    tiles = dict(unpack(meta, Image.open(png).convert("RGBA")))
    WORK.mkdir(parents=True, exist_ok=True)
    pivots = {}
    with tempfile.TemporaryDirectory(dir=WORK) as tmp:
        original = dict(flash_tiles(args.java, Path(tmp), pivots))
    feedback = {k for k in tiles if k == "red_screen" or k.startswith(("callout_", "num_", "hit_num_", "total_", "multihit_", "block_shield_"))}
    if feedback - original.keys():
        raise ValueError(f"Unmapped feedback keys: {sorted(feedback - original.keys())}")
    changed = []
    for key, im in original.items():
        pivot = pivots.get(key, [.5, .5])
        if tiles.get(key) != im or meta["sprites"][key]["pivot"] != pivot:
            changed.append(key)
            meta["sprites"][key] = {"pivot": pivot}
    print(f"Flash sources={len(original)}, different={len(changed)}, other HUD sprites={len(tiles)-len(feedback)}")
    if args.check:
        if changed:
            raise SystemExit("Modified: " + ", ".join(changed))
        return
    if not changed:
        return
    backup = WORK / "backup"
    backup.mkdir(exist_ok=True)
    for src in (HUD, png):
        if not (backup / src.name).exists():
            shutil.copy2(src, backup)
    tiles.update(original)
    atlas = repack(meta, tiles)
    with tempfile.TemporaryDirectory(dir=HUD.parent) as tmp:
        out = Path(tmp)
        atlas.save(out / png.name)
        (out / HUD.name).write_text(json.dumps(meta, separators=(",", ":")), encoding="utf-8")
        if dict(unpack(meta, Image.open(out / png.name))) != tiles:
            raise ValueError("Packed HUD failed pixel comparison")
        os.replace(out / png.name, png)
        os.replace(out / HUD.name, HUD)
    print(f"Saved {png.name} {atlas.width}x{atlas.height}, previous artwork retained in {backup}")


if __name__ == "__main__":
    main()
