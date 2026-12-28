"""Pack official geniusreform (天赋改造阵) interactive sprites from the m1-r2 Flash SWF
into ExternalData/packs/base/ui/geniusreform/ at 2x MSAA, for runtime loading via
PetAssetCache.LoadExternalSprite("ui/geniusreform/<name>.png").

Source: LocalAssets/raw/aoqi-flash/m1-r2/geniusreform/geniusreform_res~2025061266458907.swf
Symbol IDs verified identical to the Stage 2B frozen-panel dump (511/832/650/799/151-153/40/102/104/125).
QA contact sheet: LocalAssets/work/stage5b/genius_reform_pack_qa.png
"""
import sys
import tempfile
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(ROOT / '.agents/skills/aoqi-flash-ui-panel/scripts'))
import swf_stage_compiler as swf

SWF = ROOT / 'LocalAssets/raw/aoqi-flash/m1-r2/geniusreform/geniusreform_res~2025061266458907.swf'
WORK = ROOT / 'LocalAssets/work/stage5b'
XML = WORK / 'xml/geniusreform_m1r2.xml'
OUT = ROOT / 'ExternalData/packs/base/ui/geniusreform'
QA = WORK / 'genius_reform_pack_qa.png'

# key -> (source sprite/shape cid, keep_only_names or None, omit cids, stage offset)
PARTS = [
    ('btn_cultivate', 832, {'btnCultivate'}, (), (-24, -5)),
    ('btn_extreme', 832, {'btnExtreme'}, (), (-24, -5)),
    ('btn_left', 511, {'btnL'}, (), (-24, -5)),
    ('btn_right', 511, {'btnR'}, (), (-24, -5)),
    ('btn_close', 511, {'btnClose'}, (), (-24, -5)),
    ('pet_slot_bg', 650, {'item'}, (), (269, 49.5)),
    ('pet_slot_sel', 650, {'spKuang'}, (), (269, 49.5)),
    ('compare_close', 799, {'btnClose'}, (), (26, 0)),
]
SHAPES = [('arrow_down', 151), ('arrow_up', 152), ('arrow_same', 153),
          ('btn_keep_old', 40), ('btn_replace_new', 40)]
# Preserve the skew and scale of the two power layers in compare frame 1.
PARTS.append(('power_banner', 799, None, set(range(800)) - {102, 104}, (26, 0)))
# Sprite 125 has frames 1..9, 0. Export each native glyph at full size.
SHAPES.extend((f'power_digit_{n}', 104 + 2 * (n or 10)) for n in range(10))


def dump_xml():
    if XML.exists():
        return
    XML.parent.mkdir(parents=True, exist_ok=True)
    import subprocess
    res = subprocess.run(['java', '-Xmx1024m', '-jar', str(swf.FFDEC),
                          '-swf2xml', str(SWF), str(XML)],
                         stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if res.returncode != 0 or not XML.exists():
        raise RuntimeError('swf2xml failed: ' + res.stderr.decode('utf-8', 'replace')[:500])


def extract():
    specs = []

    def prepare(root):
        swf.strip_scaling_grids(root)
        for key, src, names, omit, offset in PARTS:
            cid = 1200 + len(specs)
            swf.clone_sprite(root, src, cid, frame_idx=1, keep_only_names=names, strip_cids=omit)
            specs.append((key, cid, *offset))
        # Native states used by the five-slot row (sprite 362).
        for index, cid in enumerate((351, 353, 355, 357, 359, 361)):
            specs.append((f'star_{index}', cid, 300, 250))
        for key, cid in SHAPES:
            specs.append((key, cid, 300, 250))

    with tempfile.TemporaryDirectory() as tmp:
        images = swf.export_stage_batch(XML, tmp, 'genius_reform_pack', prepare, specs)
    OUT.mkdir(parents=True, exist_ok=True)
    bounds = {}
    for key, (im, b) in images.items():
        im.save(OUT / (key + '.png'))
        bounds[key] = b
        print(f'{key}: {im.width}x{im.height} @({b["x"]},{b["y"]})')
    return images, bounds


def contact_sheet(images):
    keys = list(images)
    cols = 4
    cell_w, cell_h = 320, 220
    rows = (len(keys) + cols - 1) // cols
    sheet = Image.new('RGBA', (cols * cell_w, rows * cell_h), (24, 26, 32, 255))
    draw = ImageDraw.Draw(sheet)
    for i, key in enumerate(keys):
        im, _ = images[key]
        cx, cy = (i % cols) * cell_w, (i // cols) * cell_h
        scale = min((cell_w - 20) / im.width, (cell_h - 40) / im.height, 1.0)
        if scale < 1.0:
            im = im.resize((max(1, int(im.width * scale)), max(1, int(im.height * scale))))
        sheet.alpha_composite(im, (cx + (cell_w - im.width) // 2, cy + 10))
        draw.text((cx + 8, cy + cell_h - 22), key, fill=(230, 230, 230, 255))
    QA.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(QA)
    print('QA sheet:', QA)


if __name__ == '__main__':
    dump_xml()
    images, _ = extract()
    contact_sheet(images)