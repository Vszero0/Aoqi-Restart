"""Unify the remake's extra battle controls with Flash ui_res #90.

Use --check to compare without publishing. The existing atlas supplies the
speaker and return symbols. Never redraw them or substitute a system font.
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

from PIL import Image
from pack_battle_callouts import FFDEC, HUD, RAW, WORK, extract, unpack


def number_four(java, tmp):
    # #370 is a ten-frame strip of vector digits. Its fifth frame places #364.
    out = tmp / 'digits'
    subprocess.run([java, '-Dapple.awt.UIElement=true', '-jar', str(FFDEC),
                    '-config', 'useMsaaForExport=true,msaaGridForExport=4',
                    '-zoom', '8', '-selectid', '370', '-format', 'sprite:png',
                    '-export', 'sprite', str(out), str(RAW / 'ui_res.swf')],
                   check=True, stdout=subprocess.DEVNULL, timeout=120)
    mask = Image.open(out / 'DefineSprite_370/5.png').convert('RGBA').getchannel('A')
    return mask.crop(mask.getbbox()).resize((22, 32), Image.Resampling.LANCZOS)


def controls(tiles, java, tmp):
    # Keep the packed #90 button edge and x verbatim. Fill only the glyph area
    # from its original blank #83, since FFDec versions may rasterize edges differently.
    fast = tiles['btn_speed_2x']
    folder = extract(java, tmp, 'ui_res', 'sprite', [83])
    blank = Image.open(folder / 'DefineSprite_83/1.png').convert('RGBA')
    if fast.size != (78, 78) or blank.size != fast.size:
        raise ValueError('Expected 2x Flash button tiles')
    # The darkest sample of each row of the 2 gives #87's vertical gradient.
    rows = [min(fast.getpixel((x, y)) for x in range(40, 65)) for y in range(23, 55)]
    if any(r > 200 for r, g, b, a in rows):
        raise ValueError('Unexpected x2 glyph or registration')
    ink = Image.new('RGBA', (1, len(rows)))
    ink.putdata(rows)
    ink = ink.resize((78, 32), Image.Resampling.NEAREST)

    def compose(mask, x, clear):
        result = fast.copy()
        result.paste(blank.crop(clear), clear)
        result.paste(ink.crop((x, 0, x+mask.width, 32)), (x, 23), mask)
        return result

    yield 'btn_speed_4x', compose(number_four(java, tmp), 41, (39, 21, 65, 57))
    # Reuse the silhouettes in the pre-existing single-player controls. Run
    # this migration just once per legacy tile to avoid repeated resampling.
    for key in ('btn_audio_on', 'btn_audio_off', 'btn_back'):
        old = tiles[key]
        if old.getchannel('A') == fast.getchannel('A'):
            continue
        colors = {(240, 250, 255, 255), (215, 36, 36, 255)} if key == 'btn_audio_off' else {(128, 52, 8, 255)}
        mask = Image.new('L', old.size)
        mask.putdata([255 if pixel in colors else 0 for pixel in old.getdata()])
        if not mask.getbbox() or not colors.issubset(set(old.getdata())):
            raise ValueError(f'Unknown legacy symbol: {key}')
        mask = mask.crop(mask.getbbox())
        width = round(mask.width * 32 / mask.height)
        mask = mask.resize((width, 32), Image.Resampling.LANCZOS)
        yield key, compose(mask, (78-width)//2, (13, 21, 65, 57))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--java', default='java')
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    meta = json.loads(HUD.read_text())
    png = HUD.with_suffix('.png')
    atlas = Image.open(png).convert('RGBA')
    tiles = dict(unpack(meta, atlas))
    with tempfile.TemporaryDirectory() as directory:
        changes = {k: v for k, v in controls(tiles, args.java, Path(directory)) if tiles[k] != v}
    print('Changed controls:', ', '.join(changes) or 'none')
    if args.check or not changes:
        return
    for key, tile in changes.items():
        x, y, w, h = meta['sprites'][key]['rect']
        if tile.size != (w, h):
            raise ValueError(key)
        atlas.paste(tile, (x, atlas.height-y-h))
    with tempfile.TemporaryDirectory(dir=png.parent) as directory:
        staged = Path(directory) / png.name
        atlas.save(staged)
        if dict(unpack(meta, Image.open(staged))) != {**tiles, **changes}:
            raise ValueError('HUD atlas round-trip mismatch')
        backup = WORK / 'before_controls'
        backup.mkdir(parents=True, exist_ok=True)
        for src in (png, HUD):
            if not (backup / src.name).exists():
                shutil.copy2(src, backup)
        os.replace(staged, png)


if __name__ == '__main__':
    main()
