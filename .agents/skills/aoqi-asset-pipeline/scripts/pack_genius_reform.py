"""Pack official geniusreform (天赋改造阵) interactive sprites from the m1-r2 Flash SWF
into ExternalData/packs/base/ui/geniusreform/ at 2x MSAA, for runtime loading via
PetAssetCache.LoadExternalSprite("ui/geniusreform/<name>.png").

Source: LocalAssets/raw/aoqi-flash/m1-r2/geniusreform/geniusreform_res~2025061266458907.swf
Symbol IDs verified identical to the Stage 2B frozen-panel dump (511/832/650/799/151-153/40/586).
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
    ('btn_increase_tab', 511, {'btnIncrease'}, (), (-24, -5)),
    ('btn_left', 511, {'btnL'}, (), (-24, -5)),
    ('btn_right', 511, {'btnR'}, (), (-24, -5)),
    ('btn_close', 511, {'btnClose'}, (), (-24, -5)),
    ('pet_slot_bg', 650, {'item'}, (), (269, 49.5)),
    ('pet_slot_sel', 650, {'spKuang'}, (), (269, 49.5)),
    ('compare_close', 799, {'btnClose'}, (), (26, 0)),
]
SHAPES = [('arrow_down', 151), ('arrow_up', 152), ('arrow_same', 153),
          ('btn_keep_old', 40), ('btn_replace_new', 586)]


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
        # Frame 2 of arrow_up points up but uses a red palette; swap red/green
        # vector fills so the exported "rise" arrow is green (Stage 2B fix).
        for color in root.find("./tags/item[@shapeId='152']").iter():
            if color.get('red') is not None:
                color.attrib['red'], color.attrib['green'] = color.get('green'), color.get('red')
        for key, src, names, omit, offset in PARTS:
            cid = 1200 + len(specs)
            swf.clone_sprite(root, src, cid, frame_idx=1, keep_only_names=names, strip_cids=omit)
            specs.append((key, cid, *offset))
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