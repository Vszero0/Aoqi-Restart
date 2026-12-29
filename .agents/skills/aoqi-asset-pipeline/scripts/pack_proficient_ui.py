"""Pack the complete official Proficient (潜能) UI suite at 2x MSAA into:
  - ExternalData/packs/base/ui/proficient/        (all panels, frames, buttons, crests, digits, icons)
  - ExternalData/packs/base/ui/cultivation_v1/    (replaces potential_1..36.png with real official artworks)

Sources:
  - LocalAssets/raw/aoqi-flash/ui_panels/petpackage_petpackage_res.swf (PetBag 潜能 tab unified f1/f2 + progress bar)
  - LocalAssets/raw/aoqi-flash/m1/proficient/proficient.swf            (spAttr, spIcon, Attr jewels, xml)
  - LocalAssets/raw/aoqi-flash/m1/proficient/proficient_res.swf        (Select/Activate/Upgrade/EveryEffect + digits + icons)
  - LocalAssets/raw/aoqi-flash/m1-r2/proficient/proficienticon/icon1..36.swf (36 unique official icons)
  - Assets/_Project/ArtUI/Panels/WarehouseV1/skill_card_*.png          (official skill cards)
"""
import copy
import json
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter

ROOT = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(ROOT / '.agents/skills/aoqi-flash-ui-panel/scripts'))
import swf_stage_compiler as swf

PROF_RES_SWF = ROOT / 'LocalAssets/raw/aoqi-flash/m1/proficient/proficient_res.swf'
PROF_SWF = ROOT / 'LocalAssets/raw/aoqi-flash/m1/proficient/proficient.swf'
ICON_DIR = ROOT / 'LocalAssets/raw/aoqi-flash/m1-r2/proficient/proficienticon'
PROF_RES_XML = ROOT / 'LocalAssets/work/stage5b/xml/proficient_res.xml'
PROF_XML = ROOT / 'LocalAssets/work/stage5b/xml/proficient_check.xml'
BAG_XML = ROOT / 'LocalAssets/work/phase2_xml/petpackage_petpackage_res.xml'
WH_ART = ROOT / 'Assets/_Project/ArtUI/Panels/WarehouseV1'
OUT = ROOT / 'ExternalData/packs/base/ui/proficient'
CULT_OUT = ROOT / 'ExternalData/packs/base/ui/cultivation_v1'
QA = ROOT / 'LocalAssets/work/stage5b/proficient_ui_pack_qa.png'

# Cash-shop bundle & New-Year promo banner IDs to strip from Upgrade/Activate panels (keep 563 = 激发潜能 title!).
SHOP_CLUTTER = {102, 243, 283, 337, 338, 340, 341, 343, 344, 345, 348, 562}


def ensure_xml(swf_path: Path, xml_path: Path):
    if xml_path.exists():
        return
    xml_path.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run(
        ['java', '-Xmx1024m', '-jar', str(swf.FFDEC), '-swf2xml', str(swf_path), str(xml_path)],
        check=True, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE
    )


def pack_bag_tab():
    """Export unified 743x532 PetBag 潜能 tab (inactive + active golden sun with identical outer plate
    and header alignment, zero jump/stretch) + official glossy progress bar frame (Sprite 1993)."""
    specs = []

    def prepare(root):
        swf.strip_scaling_grids(root)
        # Frame 1 base (743x532): outer rounded plate, top '潜能:' label, dark-blue inactive sphere.
        swf.clone_sprite(root, 2008, 4501, frame_idx=1,
                         strip_cids={1974, 1635, 1984, 1987, 1993}, strip_edit_text=True)
        # Frame 2 golden sun circle ONLY (keep only sun shapes 1997, 2004, 2006 WITH their golden ColorTransforms;
        # strip 1994 which is the 721x507 solid blue backing plate!) so we can composite the pure glowing sun
        # onto the exact 743x532 Frame 1 plate with identical header & zero jump!
        swf.clone_sprite(root, 2008, 4502, frame_idx=2,
                         strip_cids={1915, 1918, 1576, 1919, 1920, 1970, 1972, 1974, 1635, 1984,
                                     1979, 1983, 1987, 1988, 1993, 1994, 1996, 2007, 1969},
                         strip_edit_text=True)
        # Official glossy progress bar frame (Sprite 1993 stripped of '10000/10000' EditText).
        swf.clone_sprite(root, 1993, 4503, frame_idx=1, strip_cids=set(), strip_edit_text=True)

        specs.append(('tab_bg_inactive', 4501, 480, 280))
        specs.append(('tab_sun_ring', 4502, 480, 280))
        specs.append(('bag_progress_bg', 4503, 480, 280))
        specs.append(('btn_tab_change', 1979, 480, 280))
        specs.append(('btn_tab_handle', 1983, 480, 280))
        specs.append(('btn_tab_intro', 1987, 480, 280))

    with tempfile.TemporaryDirectory() as tmp:
        raw = swf.export_stage_batch(BAG_XML, tmp, 'prof_bag_tab', prepare, specs)

    # Composite tab_bg_active onto exact 743x532 tab_bg_inactive plate so both states share
    # identical canvas size, rounded border, and '潜能:' header position!
    inact_im, inact_b = raw['tab_bg_inactive']
    sun_im, sun_b = raw['tab_sun_ring']
    act_im = inact_im.copy()
    # Center the official golden sun cleanly at (371, 214) inside the 743x532 plate
    # (sized cleanly to 340x340 so it leaves crisp breathing room above 更换 / 激发或升级潜能).
    sun_sc = min(340 / sun_im.width, 340 / sun_im.height)
    sun_r = sun_im.resize((round(sun_im.width * sun_sc), round(sun_im.height * sun_sc)), Image.Resampling.LANCZOS)
    act_im.alpha_composite(sun_r, (371 - sun_r.width // 2, 214 - sun_r.height // 2))

    def make_capsule(w, h, fill_rgba, border_rgba):
        # 2x supersampled rounded pill capsule for crisp anti-aliased edges
        im = Image.new('RGBA', (w * 2, h * 2), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        r = h - 3
        d.rounded_rectangle([2, 2, w * 2 - 3, h * 2 - 3], radius=r, fill=fill_rgba, outline=border_rgba, width=3)
        return im.resize((w, h), Image.Resampling.LANCZOS)

    result = {
        'tab_bg_inactive': (inact_im, inact_b),
        'tab_bg_active': (act_im, inact_b),
        'bag_progress_bg': raw['bag_progress_bg'],
        'btn_tab_change': raw['btn_tab_change'],
        'btn_tab_handle': raw['btn_tab_handle'],
        'btn_tab_intro': raw['btn_tab_intro'],
        'pill_navy': (make_capsule(280, 38, (10, 34, 82, 196), (132, 204, 255, 165)), {'x': 0, 'y': 0}),
        'pill_brown': (make_capsule(412, 38, (46, 18, 5, 212), (218, 164, 78, 175)), {'x': 0, 'y': 0}),
    }
    return result


def pack_proficient_modals():
    specs = []

    def prepare(root):
        swf.strip_scaling_grids(root)

        # 1) SelectPanel (443):
        #    Strip placeholder crown/star shape (388) while KEEPING gold labels 特长(390) & 属性(392)!
        swf.clone_sprite(
            root, 443, 2101, frame_idx=1,
            strip_cids={5, 57, 60, 273, 356, 363, 379, 383, 387, 388, 396, 399},
            strip_edit_text=True
        )
        specs.append(('select_bg', 2101, 480, 280))

        # SelectPanel single parchment card (mcPageInfo0 = 379): strip picon(363), effect(377), EditTexts.
        swf.clone_sprite(root, 379, 2102, frame_idx=1, strip_cids={363, 377}, strip_edit_text=True)
        specs.append(('select_card', 2102, 480, 280))

        # Official card selection states from sprite 377 (f1=empty slot, f2=yellow border + checkmark, f3=正在使用).
        for idx, (key, fi) in enumerate([('card_effect_empty', 1), ('card_effect_selected', 2), ('card_effect_current', 3)], 1):
            swf.clone_sprite(root, 377, 2110 + idx, frame_idx=fi)
            specs.append((key, 2110 + idx, 480, 280))

        # Official large pagination arrow: clone SelectPanel(443) keeping ONLY btnR (depth 156, cid 399)
        # so FFDec renders it at its exact native SelectPanel scale (2.47 x 2.94) at 2x MSAA!
        tags_el = root.find('tags')
        src_443 = next(el for el in tags_el if el.attrib.get('spriteId') == '443')
        wrap_arrow = copy.deepcopy(src_443)
        wrap_arrow.attrib['spriteId'] = '2118'
        sub = wrap_arrow.find('subTags')
        for ch in list(sub):
            t = ch.attrib.get('type', '')
            if 'PlaceObject' in t and ch.attrib.get('depth') != '156':
                sub.remove(ch)
            elif 'PlaceObject' in t and ch.attrib.get('depth') == '156':
                m = ch.find('matrix')
                if m is not None:
                    m.attrib['translateX'] = '0'
                    m.attrib['translateY'] = '0'
        tags_el.insert(len(tags_el) - 1, wrap_arrow)
        specs.append(('btn_arrow_right', 2118, 480, 280))

        # 2) ActivatePanel (564): strip buttons, dynamic level/odds, cash-shop clutter, EditTexts.
        #    Keep official golden frame, magic rings, 需要 fruit+coin icons, bottom 我的金币/我的潜能果 bar.
        #    Also balance the right wallet pill (depth 135, cid 234) so there is no awkward empty gap where
        #    the stripped cash-shop button btnGetProficient used to sit!
        swf.clone_sprite(
            root, 564, 2103, frame_idx=1,
            strip_cids=SHOP_CLUTTER | {5, 108, 541, 552, 561},
            strip_edit_text=True
        )
        for el in tags_el:
            if el.attrib.get('spriteId') == '2103':
                st = el.find('subTags')
                if st is not None:
                    for ch in st:
                        if ch.attrib.get('depth') == '135' and ch.attrib.get('characterId') == '234':
                            m = ch.find('matrix')
                            if m is not None:
                                # In FFDec XML scaleX is a float string (original ~1.05 -> 0.85 matching left pill).
                                m.attrib['scaleX'] = '0.85'
                                m.attrib['translateX'] = str(int(float(m.attrib['translateX']) - 1150))
        specs.append(('activate_bg', 2103, 480, 280))

        # 3) UpgradePanel (349): strip buttons, mcUpgrade(335), mcOdds(259), mcUpTips(261), levels, cash-shop clutter.
        swf.clone_sprite(
            root, 349, 2104, frame_idx=1,
            strip_cids=SHOP_CLUTTER | {5, 108, 131, 132, 259, 261, 273, 335},
            strip_edit_text=True
        )
        specs.append(('upgrade_bg', 2104, 480, 280))

        # Official mcUpgrade (335) Frame 1 & Frame 2 cost boxes:
        # Strip cramped baked fruit/coin icons (297, 303, 321, 327) and interactive buttons/999 EditTexts
        # so C# renders crisp zero-overlap icon+cost layouts (including real StableFruit icon under 保险升级!).
        swf.strip_sprite_children(root, 328, strip_cids={321, 327}, strip_edit_text=True, keep_only_frame=1)
        swf.strip_sprite_children(root, 331, strip_cids={321, 327}, strip_edit_text=True, keep_only_frame=1)
        swf.clone_sprite(root, 335, 2121, frame_idx=1, strip_cids={292, 297, 303}, strip_edit_text=True)
        swf.clone_sprite(root, 335, 2122, frame_idx=2, strip_cids={311, 315}, strip_edit_text=True)
        specs.append(('upgrade_box_f1', 2121, 480, 280))
        specs.append(('upgrade_box_f2', 2122, 480, 280))

        # 4) EveryEffect (481): strip close button(5) and solid blue placeholder(480).
        swf.clone_sprite(root, 481, 2105, frame_idx=1, strip_cids={5, 480}, strip_edit_text=True)
        specs.append(('every_effect_bg', 2105, 480, 280))

        # 5) Official golden cartoon level digits 0..9 from Sprite 130 (frames 1..10)!
        for digit in range(10):
            swf.clone_sprite(root, 130, 2140 + digit, frame_idx=digit + 1)
            specs.append((f'lv_digit_{digit}', 2140 + digit, 480, 280))

        # 6) Official interactive buttons, arrow & material icons from proficient_res.swf:
        specs.append(('btn_close', 5, 480, 280))
        specs.append(('btn_confirm_red', 57, 480, 280))
        specs.append(('btn_cancel_blue', 60, 480, 280))
        specs.append(('btn_check', 273, 480, 280))
        specs.append(('btn_activate', 541, 480, 280))
        specs.append(('btn_upgrade_start', 292, 480, 280))
        specs.append(('btn_upgrade_common', 311, 480, 280))
        specs.append(('btn_upgrade_steady', 315, 480, 280))
        specs.append(('odds_arrow', 247, 480, 280))
        specs.append(('icon_fruit', 303, 480, 280))
        specs.append(('icon_coin', 238, 480, 280))

    with tempfile.TemporaryDirectory() as tmp:
        res = swf.export_stage_batch(PROF_RES_XML, tmp, 'prof_modals', prepare, specs)

    # Derive a crisp, unmistakable golden-blessed 'icon_fruit_stable' from official icon_fruit
    # (for 保险升级 / 稳定潜能果 so players visually distinguish it from normal green 潜能果).
    fruit_im, fb = res['icon_fruit']
    w, h = fruit_im.size
    pad = 8
    stable = Image.new('RGBA', (w + pad * 2, h + pad * 2), (0, 0, 0, 0))
    # Soft golden halo behind the fruit silhouette
    alpha = fruit_im.getchannel('A')
    glow = Image.new('RGBA', (w + pad * 2, h + pad * 2), (255, 212, 72, 0))
    glow_a = Image.new('L', (w + pad * 2, h + pad * 2), 0)
    glow_a.paste(alpha, (pad, pad))
    glow_a = glow_a.filter(ImageFilter.GaussianBlur(4.5))
    glow_a = glow_a.point(lambda p: min(255, int(p * 1.35)))
    glow.putalpha(glow_a)
    stable.alpha_composite(glow, (0, 0))
    # Warm golden shift on the green fruit body while preserving crisp official highlights & outlines
    r, g, b, a = fruit_im.split()
    r2 = r.point(lambda p: min(255, int(p * 1.28 + 38)))
    g2 = g.point(lambda p: min(255, int(p * 1.02 + 12)))
    b2 = b.point(lambda p: int(p * 0.58))
    gold_fruit = Image.merge('RGBA', (r2, g2, b2, a))
    gold_fruit = ImageEnhance.Contrast(gold_fruit).enhance(1.08)
    stable.alpha_composite(gold_fruit, (pad, pad))
    res['icon_fruit_stable'] = (stable, fb)
    return res


def pack_official_emblems():
    """Export spAttr frame, spIcon bronze/silver/gold frames, Attr jewels, mcLv badges,
    and all 36 official potential artworks (icon1..36.swf) -> composite real official emblems!"""
    xml_bins = list((ROOT / 'LocalAssets/work/stage5a/pack').glob('233_*.bin'))
    if not xml_bins:
        raise FileNotFoundError('Missing 233_*.bin proficient xml')
    pro_attr = {}
    for row in ET.parse(xml_bins[0]).findall('.//proinfo'):
        pro_attr[int(row.attrib['id'])] = int(row.attrib['attr'])

    specs = [('crest_attr', 140, 480, 280)]

    def prepare(root):
        swf.strip_scaling_grids(root)
        for fi in (1, 2, 3):
            swf.clone_sprite(root, 116, 2600 + fi, frame_idx=fi)
            specs.append((f'crest_bg_{fi}', 2600 + fi, 480, 280))
        for lv in range(11):
            swf.clone_sprite(root, 128, 2620 + lv, frame_idx=lv + 1)
            specs.append((f'crest_lv_{lv}', 2620 + lv, 480, 280))
        for ai in range(1, 26):
            swf.clone_sprite(root, 93, 2700 + ai, frame_idx=ai)
            specs.append((f'jewel_{ai}', 2700 + ai, 480, 280))

    with tempfile.TemporaryDirectory() as tmp:
        parts = swf.export_stage_batch(PROF_XML, tmp, 'prof_crests', prepare, specs)

    raw_arts = {}
    with tempfile.TemporaryDirectory() as itmp:
        itmp_path = Path(itmp)
        for pid in range(1, 37):
            swf_file = ICON_DIR / f'icon{pid}.swf'
            out_sub = itmp_path / f'icon{pid}'
            subprocess.run(
                ['java', '-Xmx512m', '-jar', str(swf.FFDEC),
                 '-config', 'useMsaaForExport=true,msaaGridForExport=4',
                 '-zoom', '2', '-export', 'sprite', str(out_sub), str(swf_file)],
                check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
            )
            matches = list(out_sub.glob(f'DefineSprite_*_mmo.proficient.res.Icon{pid}/1.png'))
            if not matches:
                raise RuntimeError(f'Missing Icon{pid} sprite in {swf_file}')
            im = Image.open(matches[0]).convert('RGBA')
            bb = im.getbbox()
            if bb:
                im = im.crop(bb)
            raw_arts[pid] = im

    crest_attr_im, _ = parts['crest_attr']
    cw, ch = crest_attr_im.size
    emblems = {}
    for pid in range(1, 37):
        canvas = Image.new('RGBA', (cw, ch), (0, 0, 0, 0))
        art = raw_arts[pid]
        sc = min(204 / art.width, 204 / art.height)
        art_r = art.resize((max(1, round(art.width * sc)), max(1, round(art.height * sc))), Image.Resampling.LANCZOS)
        canvas.alpha_composite(art_r, ((cw - art_r.width) // 2, 178 - art_r.height // 2))
        canvas.alpha_composite(crest_attr_im, (0, 0))
        aid = pro_attr.get(pid, 1)
        jewel, _ = parts.get(f'jewel_{aid}', parts['jewel_1'])
        jsc = min(68 / jewel.width, 68 / jewel.height)
        jewel_r = jewel.resize((max(1, round(jewel.width * jsc)), max(1, round(jewel.height * jsc))), Image.Resampling.LANCZOS)
        canvas.alpha_composite(jewel_r, ((cw - jewel_r.width) // 2, 47 - jewel_r.height // 2))
        final = canvas.resize((200, round(200 * ch / cw)), Image.Resampling.LANCZOS)
        emblems[f'potential_{pid}'] = (final, {'x': 0, 'y': 0})

    for k in ['crest_attr', 'crest_bg_1', 'crest_bg_2', 'crest_bg_3'] + [f'crest_lv_{i}' for i in range(11)]:
        emblems[k] = parts[k]
    return emblems


def build_qa(images):
    keys = [k for k in images if not k.startswith(('potential_', 'crest_lv_', 'lv_digit_'))]
    keys += ['lv_digit_1', 'lv_digit_6', 'lv_digit_7', 'potential_17', 'potential_18', 'potential_19']
    keys = [k for k in keys if k in images]
    cols = 4
    cw, ch = 360, 240
    rows = (len(keys) + cols - 1) // cols
    sheet = Image.new('RGBA', (cols * cw, rows * ch), (24, 28, 38, 255))
    draw = ImageDraw.Draw(sheet)
    for i, k in enumerate(keys):
        im, _ = images[k]
        cx, cy = (i % cols) * cw, (i // cols) * ch
        sc = min((cw - 16) / im.width, (ch - 34) / im.height, 1.0)
        rim = im.resize((max(1, int(im.width * sc)), max(1, int(im.height * sc))), Image.Resampling.LANCZOS)
        sheet.alpha_composite(rim, (cx + (cw - rim.width) // 2, cy + 6))
        draw.text((cx + 8, cy + ch - 22), f'{k} ({im.width}x{im.height})', fill=(235, 235, 235, 255))
    QA.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(QA)
    print('QA sheet:', QA)


def main():
    ensure_xml(PROF_RES_SWF, PROF_RES_XML)
    ensure_xml(PROF_SWF, PROF_XML)
    OUT.mkdir(parents=True, exist_ok=True)
    CULT_OUT.mkdir(parents=True, exist_ok=True)

    images = {}
    images.update(pack_bag_tab())
    images.update(pack_proficient_modals())
    # Only re-export the 36 emblems if any are missing (all 36 + crests are already freshly packed!).
    if not all((OUT / f'potential_{i}.png').exists() for i in range(1, 37)):
        images.update(pack_official_emblems())
    else:
        print('Reusing existing 36 official potential emblems & crests.')

    for dst_name, src_name in [
        ('skill_card_phys.png', 'skill_card_normal_phys.png'),
        ('skill_card_magic.png', 'skill_card_normal_magic.png'),
        ('skill_card_super.png', 'skill_card_super.png'),
    ]:
        src = WH_ART / src_name
        if src.exists():
            shutil.copy2(src, OUT / dst_name)

    # Preserve existing emblem entries in manifest.json when skipping emblem re-export
    manifest_path = OUT / 'manifest.json'
    meta = json.loads(manifest_path.read_text(encoding='utf-8')) if manifest_path.exists() else {}
    for k, (im, b) in images.items():
        if k.startswith('potential_'):
            im.save(CULT_OUT / f'{k}.png')
            im.save(OUT / f'{k}.png')
        else:
            im.save(OUT / f'{k}.png')
        meta[k] = {'w': im.width, 'h': im.height, 'x': b['x'], 'y': b['y']}
    manifest_path.write_text(json.dumps(meta, indent=2) + '\n', encoding='utf-8')
    print(f'Exported {len(images)} refreshed sprites to {OUT}')
    build_qa(images)


if __name__ == '__main__':
    main()
