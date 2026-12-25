"""Typeset battle labels into their existing battle HUD slots."""
import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[4]
HUD = ROOT / "ExternalData/packs/base/ui/battle/hud_atlas.json"
FONT = ROOT / "Assets/_Project/ArtUI/Fonts/NotoSansSC-Bold.otf"
# Top highlight, middle, base, stroke, shadow
STYLES = {
    "strong": ("强效", "#fff29c", "#ff922f", "#ff2611", "#87190e", "#410a03"),
    "weak": ("弱效", "#ffffff", "#e2e3e7", "#9495a2", "#474250", "#231e2a"),
    "miss": ("闪避", "#baffed", "#24f6b8", "#15bd51", "#006147", "#002f26"),
    "crit": ("暴击", "#fff9b1", "#ff8b2b", "#ee2720", "#92200e", "#490912"),
    "block": ("格挡", "#c6ffff", "#43bcff", "#4272ff", "#103f9c", "#101d61"),
    "counter": ("反击", "#fffdda", "#ffdb37", "#ff8013", "#ad390d", "#661610"),
    "immune": ("免疫", "#ffffff", "#d6f8fc", "#8dc1d4", "#46647b", "#21394e"),
    "passive": ("潜能爆发", "#fffde6", "#ffed68", "#ffac27", "#a8390b", "#60130b"),
    "multihit_word": ("连击!", "#fff58a", "#ff7b22", "#ff2626", "#600d0c", "#280b12"),
}

RIMS = {"暴击": "#fffbdc", "格挡": "#e7ffff", "反击": "#fffde0",
        "免疫": "#efffff", "潜能爆发": "#fff6cd", "连击!": "#fffcf3"}


def combo_banner(title):
    # The Flash JPEG includes the old lettering. Draw the flame separately at 4x.
    banner = Image.new("RGBA", (992, 416))
    pen = ImageDraw.Draw(banner)
    def flame(color, start, curves):
        points = [start]
        for control, end in curves:
            for i in range(1, 25):
                t = i / 24
                points.append(tuple((1-t)**2*a + 2*t*(1-t)*b + t*t*c
                                    for a, b, c in zip(start, control, end)))
            start = end
        pen.polygon(points, fill=color)

    flame("#ef310b", (35, 326), [
        ((-8, 214), (177, 118)), ((478, 48), (730, 99)), ((810, 165), (883, 58)),
        ((879, 145), (816, 177)), ((942, 161), (986, 56)), ((979, 234), (791, 277)),
        ((822, 287), (886, 265)), ((805, 353), (568, 388)), ((164, 415), (35, 326))])
    flame("#ff9e05", (45, 302), [
        ((280, 93), (702, 178)), ((795, 204), (924, 175)), ((880, 219), (746, 235)),
        ((772, 253), (814, 244)), ((707, 321), (396, 336)), ((99, 370), (45, 302))])
    flame("#ffe541", (48, 305), [
        ((301, 149), (807, 221)), ((669, 230), (614, 283)), ((117, 374), (48, 305))])
    banner.alpha_composite(title.resize((754, 365), Image.Resampling.LANCZOS), (12, 19))
    return banner


def typeset(word, top, middle, bottom, stroke, shadow):
    font = ImageFont.truetype(str(FONT), 240)
    mask = Image.new("L", (240 * len(word) + 120, 360))
    draw = ImageDraw.Draw(mask)
    draw.text((50, 0), word, font=font, fill=255, stroke_width=0 if word in RIMS else 2, stroke_fill=255)
    face = Image.new("RGBA", mask.size)
    _, y0, _, y1 = mask.getbbox()
    for start, end, a, b in [(y0, (y0+y1)//2, top, middle), ((y0+y1)//2, y1, middle, bottom)]:
        ramp = Image.new("RGB", (1, 2), a)
        ramp.paste(b, (0, 1, 1, 2))
        face.paste(ramp.resize((face.width, end-start), Image.Resampling.BILINEAR), (0, start))
    tile = Image.new("RGBA", mask.size)
    pen = ImageDraw.Draw(tile)
    if word in RIMS:
        pen.text((50, 5), word, font=font, fill=RIMS[word], stroke_width=29, stroke_fill=RIMS[word])
    layers = [(10, 16, shadow), (0, 14, stroke)]
    if word not in RIMS:
        layers.append((-3, 2, top))
    for y, width, color in layers:
        pen.text((50, y), word, font=font, fill=color, stroke_width=width, stroke_fill=color)
    tile.paste(face, mask=mask)
    if word == "闪避" or word in RIMS and word != "潜能爆发":
        slope = .18 if word == "闪避" else .26
        tile = tile.transform(tile.size, Image.Transform.AFFINE, (1, slope, -round(180*slope), 0, 1, 0), Image.Resampling.BICUBIC)
    tile = tile.crop(tile.getbbox())
    return combo_banner(tile) if word == "连击!" else tile


if __name__ == "__main__":
    data = json.loads(HUD.read_text(encoding="utf8"))
    path = HUD.with_name(data["image"])
    atlas = Image.open(path).convert("RGBA")
    for key, style in STYLES.items():
        name = key if key == "multihit_word" else "callout_" + key
        x, y, w, h = data["sprites"][name]["rect"]
        tile = typeset(*style).resize((w, h), Image.Resampling.LANCZOS)
        atlas.paste(tile, (x, atlas.height - y - h))
    atlas.save(path)
