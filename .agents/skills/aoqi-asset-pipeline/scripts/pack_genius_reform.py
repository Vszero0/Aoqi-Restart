"""Pack official geniusreform (天赋改造阵) interactive sprites from the m1-r2 Flash SWF
into ExternalData/packs/base/ui/geniusreform/ at 2x MSAA, for runtime loading via
PetAssetCache.LoadExternalSprite("ui/geniusreform/<name>.png").

Source: LocalAssets/raw/aoqi-flash/m1-r2/geniusreform/geniusreform_res~2025061266458907.swf
Symbol IDs verified identical to the Stage 2B frozen-panel dump (511/832/650/799/151-153/40/102/104/125).
QA contact sheet: LocalAssets/work/stage5b/genius_reform_pack_qa.png
"""
import copy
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
ART_UI = ROOT / 'Assets/_Project/ArtUI/Panels/TalentReform'
QA = WORK / 'genius_reform_pack_qa.png'

# key -> (source sprite/shape cid, keep_only_names or None, omit cids, stage offset)
PARTS = [
    ('btn_left', 511, {'btnL'}, (), (-24, -5)),
    ('btn_right', 511, {'btnR'}, (), (-24, -5)),
    ('btn_close', 511, {'btnClose'}, (), (-24, -5)),
    ('pet_slot_bg', 650, {'item'}, (), (269, 49.5)),
    ('pet_slot_sel', 650, {'spKuang'}, (), (269, 49.5)),
    # Strip sprite 176 (animated tier arrows) from compare_bg so runtime plays the real official animation.
    ('compare_bg', 799, None, {16, 176, 451, 102, 104, 125, 154, 721}, (26, 0)),
    ('compare_close', 799, {'btnClose'}, (), (26, 0)),
]
SHAPES = [('arrow_down', 151), ('arrow_up', 152), ('arrow_same', 153)]
# Preserve the skew and scale of the two power layers in compare frame 1.
PARTS.append(('power_banner', 799, None, set(range(800)) - {102, 104}, (26, 0)))
# Sprite 125 has frames 1..9, 0. Export each native glyph at full size.
SHAPES.extend((f'power_digit_{n}', 104 + 2 * (n or 10)) for n in range(10))
TIER_ARROW_FRAMES = (1, 3, 5, 7)


def _clone_button(root, btn_id, new_btn_id, swaps=None, remove_cids=()):
    tags = root.find('tags')
    src = next(t for t in tags if t.attrib.get('buttonId') == str(btn_id))
    clone = copy.deepcopy(src)
    clone.attrib['buttonId'] = str(new_btn_id)
    chars = clone.find('characters')
    for ch in list(chars):
        cid = int(ch.attrib.get('characterId', -1))
        if cid in remove_cids:
            chars.remove(ch)
        elif swaps and cid in swaps:
            ch.attrib['characterId'] = str(swaps[cid])
    tags.insert(len(tags) - 1, clone)


def _clone_shape_recolor(root, shape_id, new_shape_id, src_rgb, dst_rgb):
    tags = root.find('tags')
    src = next(t for t in tags if t.attrib.get('shapeId') == str(shape_id))
    clone = copy.deepcopy(src)
    clone.attrib['shapeId'] = str(new_shape_id)
    for c in clone.iter('color'):
        if (c.attrib.get('red'), c.attrib.get('green'), c.attrib.get('blue')) == src_rgb:
            c.attrib['red'], c.attrib['green'], c.attrib['blue'] = dst_rgb
    tags.insert(len(tags) - 1, clone)


def _clone_shape_without_purple_rim(root, shape_id, new_shape_id):
    """Strip only the jarring #6056BA purple outer stroke from official button shape 585,
    leaving its native official golden beveled rim and starry glossy body intact."""
    tags = root.find('tags')
    src = next(t for t in tags if t.attrib.get('shapeId') == str(shape_id))
    clone = copy.deepcopy(src)
    clone.attrib['shapeId'] = str(new_shape_id)
    for ls in clone.iter('lineStyles2'):
        for item in ls:
            c = item.find('color')
            if c is not None and (c.attrib.get('red'), c.attrib.get('green'), c.attrib.get('blue')) == ('96', '86', '186'):
                c.attrib['alpha'] = '0'
    tags.insert(len(tags) - 1, clone)


def _clone_sprite_swap(root, spr_id, new_spr_id, old_cid, new_cid):
    tags = root.find('tags')
    src = next(t for t in tags if t.attrib.get('spriteId') == str(spr_id))
    clone = copy.deepcopy(src)
    clone.attrib['spriteId'] = str(new_spr_id)
    for st in clone.iter():
        if st.attrib.get('characterId') == str(old_cid):
            st.attrib['characterId'] = str(new_cid)
    tags.insert(len(tags) - 1, clone)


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
        # Official Flash buttons with capsule/stroke swapped to match Left=Blue「取消」, Right=Red「确定」:
        # - btn_replace_new: Button 44 (「确定」) on orange-red capsule 23 with crimson outline (188,24,24)
        # - btn_keep_old: Button 27 (「取消」) on cyan-blue capsule 40 with deep-blue outline (48,102,156)
        _clone_shape_recolor(root, 41, 1301, ('48', '102', '156'), ('188', '24', '24'))
        _clone_sprite_swap(root, 42, 1302, 41, 1301)
        _clone_button(root, 44, 1303, swaps={40: 23, 42: 1302})
        _clone_shape_recolor(root, 24, 1304, ('188', '24', '24'), ('48', '102', '156'))
        _clone_sprite_swap(root, 25, 1305, 24, 1304)
        _clone_button(root, 27, 1306, swaps={23: 40, 25: 1305})
        specs.append(('btn_replace_new', 1303, 300, 250))
        specs.append(('btn_keep_old', 1306, 300, 250))
        # Official main panel buttons from Button 807 (金币培养) with only the #6056BA purple stroke stripped:
        # - btn_cultivate: keeps official starry gold body + official 金币培养 art text
        # - btn_extreme: textless starry gold base for vector TMP text「极品打磨」
        _clone_shape_without_purple_rim(root, 585, 1310)
        _clone_sprite_swap(root, 586, 1311, 585, 1310)
        _clone_button(root, 807, 1312, swaps={586: 1311})
        _clone_button(root, 807, 1313, swaps={586: 1311}, remove_cids={806})
        specs.append(('btn_cultivate', 1312, 300, 250))
        specs.append(('btn_extreme', 1313, 300, 250))
        # Native states used by the five-slot row (sprite 362).
        for index, cid in enumerate((351, 353, 355, 357, 359, 361)):
            specs.append((f'star_{index}', cid, 300, 250))
        # Official 10-frame talent tier arrow wave animation (sprite 176: keyframes 1, 3, 5, 7).
        for idx, fi in enumerate(TIER_ARROW_FRAMES):
            cid = 1320 + idx
            swf.clone_sprite(root, 176, cid, frame_idx=fi)
            specs.append((f'tier_arrow_{idx}', cid, 300, 250))
        for key, cid in SHAPES:
            specs.append((key, cid, 300, 250))

    with tempfile.TemporaryDirectory() as tmp:
        images = swf.export_stage_batch(XML, tmp, 'genius_reform_pack', prepare, specs)
    # Pad all 4 official tier_arrow frames onto a shared union bounding box so animation never jitters.
    arrow_keys = [f'tier_arrow_{i}' for i in range(len(TIER_ARROW_FRAMES))]
    min_x = min(images[k][1]['x'] for k in arrow_keys)
    min_y = min(images[k][1]['y'] for k in arrow_keys)
    max_x = max(images[k][1]['x'] + images[k][0].width for k in arrow_keys)
    max_y = max(images[k][1]['y'] + images[k][0].height for k in arrow_keys)
    union_size = (max_x - min_x, max_y - min_y)
    for k in arrow_keys:
        im, b = images[k]
        canvas = Image.new('RGBA', union_size, (0, 0, 0, 0))
        canvas.alpha_composite(im, (b['x'] - min_x, b['y'] - min_y))
        images[k] = (canvas, {'x': min_x, 'y': min_y, 'w': union_size[0], 'h': union_size[1]})

    OUT.mkdir(parents=True, exist_ok=True)
    bounds = {}
    sync_art_ui = {'compare_bg', 'btn_cultivate', 'btn_extreme', 'btn_keep_old', 'btn_replace_new'}
    for key, (im, b) in images.items():
        im.save(OUT / (key + '.png'))
        if key in sync_art_ui and ART_UI.exists():
            im.save(ART_UI / (key + '.png'))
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