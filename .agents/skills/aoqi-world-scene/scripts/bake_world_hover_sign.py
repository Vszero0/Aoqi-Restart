# -*- coding: utf-8 -*-
"""Bake a unified WorldHoverSign art pair (sign_<key>_label.png + sign_<key>_icon.png)
matching our exact Aoqi City / ItemShop / Hospital / Center standard.

Outputs to:
  ExternalData/packs/base/maps/signs/sign_<key>_label.png
  ExternalData/packs/base/maps/signs/sign_<key>_icon.png
and saves a composite preview PNG into LocalAssets/work/world_hover_signs/preview_<key>.png.

Usage:
  python .agents/skills/aoqi-world-scene/scripts/bake_world_hover_sign.py --key itemshop --title 精灵球商店 --icon <path/to/icon.png>
  python .agents/skills/aoqi-world-scene/scripts/bake_world_hover_sign.py --key npc_demo --title 叮叮 --icon <path/to/npc_portrait.png> --portrait --crop 115,422,363,714
"""
import argparse
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw, ImageFont, ImageOps

L = Image.Resampling.LANCZOS


def bake_label(font_path, title):
    width = 104 + 30 * max(0, len(title) - 2)
    img = Image.new("RGBA", (4 * width, 208), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    font = ImageFont.truetype(str(font_path), 140)
    x, y, r, b = draw.textbbox((0, 0), title, font=font, stroke_width=12)
    draw.text(
        ((img.width - r - x) // 2, (208 - y - b) // 2),
        title,
        font=font,
        fill="white",
        stroke_width=12,
        stroke_fill="#0A2A66",
    )
    return img.resize((2 * width, 104), L)


def bake_badge(source, portrait=False):
    mask = Image.new("L", (448, 528), 0)
    ImageDraw.Draw(mask).polygon(
        [(224, 4), (444, 134), (444, 394), (224, 524), (4, 394), (4, 134)],
        255,
    )
    mask = mask.resize((112, 132), L)
    if portrait:
        result = ImageOps.fit(source, mask.size, L)
    else:
        bb = source.getbbox()
        cropped = source.crop(bb) if bb else source
        result = Image.new("RGBA", mask.size, (0, 0, 0, 0))
        art = ImageOps.contain(cropped, (98, 104), L)
        result.alpha_composite(art, ((112 - art.width) // 2, (132 - art.height) // 2))
    result.putalpha(ImageChops.multiply(result.getchannel("A"), mask))
    return result


def main():
    parser = argparse.ArgumentParser(description="Bake unified WorldHoverSign label + hex badge icon")
    parser.add_argument("--key", required=True, help="Sign key (e.g. itemshop, npc_linlinqi)")
    parser.add_argument("--title", required=True, help="Display Chinese title")
    parser.add_argument("--icon", required=True, help="Source PNG path for badge icon or NPC portrait")
    parser.add_argument("--portrait", action="store_true", help="Use face-fill portrait mode (for NPCs)")
    parser.add_argument("--crop", default=None, help="Optional crop box x0,y0,x1,y1 before fitting")
    args = parser.parse_args()

    repo = Path(__file__).resolve().parents[4]
    font_p = repo / "Assets/_Project/ArtUI/Fonts/NotoSansSC-Bold.otf"
    signs_art = repo / "Assets/_Project/ArtUI/WorldSigns"
    out_dir = repo / "ExternalData/packs/base/maps/signs"
    out_dir.mkdir(parents=True, exist_ok=True)

    src = Image.open(args.icon).convert("RGBA")
    if args.crop:
        box = tuple(int(v.strip()) for v in args.crop.split(","))
        src = src.crop(box)

    lbl = bake_label(font_p, args.title)
    ico = bake_badge(src, portrait=args.portrait)

    lbl_out = out_dir / f"sign_{args.key}_label.png"
    ico_out = out_dir / f"sign_{args.key}_icon.png"
    lbl.save(lbl_out, optimize=True)
    ico.save(ico_out, optimize=True)
    plate_w = lbl.width // 2 + 114
    print(f"Saved: {lbl_out} ({lbl.size}), {ico_out} ({ico.size}), runtime plateWidth={plate_w}")

    # Render composite QA preview matching WorldHoverSign prefab geometry
    plate_p = signs_art / "ShopSignPlate.png"
    badge_p = signs_art / "ShopSignBadge.png"
    if plate_p.is_file() and badge_p.is_file():
        comp = Image.new("RGBA", (2 * plate_w, 196), (16, 39, 64, 255))
        comp.alpha_composite(Image.open(plate_p).convert("RGBA").resize((2 * plate_w, 126), L), (0, 24))
        comp.alpha_composite(Image.open(badge_p).convert("RGBA").resize((172, 196), L), (2 * plate_w - 176, 0))
        comp.alpha_composite(ico, (2 * plate_w - 90 - ico.width // 2, 98 - ico.height // 2))
        comp.alpha_composite(lbl, (52, 46))
        prev_dir = repo / "LocalAssets/work/world_hover_signs"
        prev_dir.mkdir(parents=True, exist_ok=True)
        prev_out = prev_dir / f"preview_{args.key}.png"
        comp.save(prev_out, optimize=True)
        print(f"Preview: {prev_out}")


if __name__ == "__main__":
    main()
