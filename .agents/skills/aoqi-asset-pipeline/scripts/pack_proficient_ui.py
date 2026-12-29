"""Pack official Proficient (潜能) UI sprites from PetBag (petpackage_petpackage_res.swf)
and proficient_res.swf at 2x MSAA into ExternalData/packs/base/ui/proficient/, for runtime
loading via PetAssetCache.LoadExternalSprite("ui/proficient/<name>.png").

QA contact sheet: LocalAssets/work/stage5b/proficient_ui_pack_qa.png
"""
import json
import subprocess
import sys
import tempfile
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[4]
sys.path.insert(0, str(ROOT / '.agents/skills/aoqi-flash-ui-panel/scripts'))
import swf_stage_compiler as swf

PROF_SWF = ROOT / 'LocalAssets/raw/aoqi-flash/m1/proficient/proficient_res.swf'
PROF_XML = ROOT / 'LocalAssets/work/stage5b/xml/proficient_res.xml'
BAG_XML = ROOT / 'LocalAssets/work/phase2_xml/petpackage_petpackage_res.xml'
OUT = ROOT / 'ExternalData/packs/base/ui/proficient'
QA = ROOT / 'LocalAssets/work/stage5b/proficient_ui_pack_qa.png'

# Cash-shop bundle & New-Year promo banner IDs to strip from Upgrade/Activate panels.
SHOP_CLUTTER = {102, 243, 283, 337, 338, 340, 341, 343, 344, 345, 348, 562, 563}


def ensure_xml():
    if not PROF_XML.exists():
        PROF_XML.parent.mkdir(parents=True, exist_ok=True)
        subprocess.run(
            ['java', '-Xmx1024m', '-jar', str(swf.FFDEC), '-swf2xml', str(PROF_SWF), str(PROF_XML)],
            check=True, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE
        )


def pack_bag_tab():
    specs = []

    def prepare(root):
        swf.strip_scaling_grids(root)
        # Clean PetBag 潜能 tab background (sprite 2008 frame 1):
        # strip mcNoOpen(1974), icon(1635), mcOpenBtn(1984), btnIntroduce(1987), mcProficientProgress(1993).
        swf.clone_sprite(root, 2008, 4501, frame_idx=1,
                         strip_cids={1974, 1635, 1984, 1987, 1993}, strip_edit_text=True)
        specs.append(('tab_bg', 4501, 480, 280))
        specs.append(('btn_tab_change', 1979, 480, 280))
        specs.append(('btn_tab_handle', 1983, 480, 280))
        specs.append(('btn_tab_intro', 1987, 480, 280))

    with tempfile.TemporaryDirectory() as tmp:
        return swf.export_stage_batch(BAG_XML, tmp, 'prof_bag_tab', prepare, specs)


def pack_proficient_modals():
    specs = []

    def prepare(root):
        swf.strip_scaling_grids(root)
        # 1) SelectPanel (443): ornate brown-gold frame, strip dynamic cards/buttons/placeholders.
        swf.clone_sprite(
            root, 443, 2101, frame_idx=1,
            strip_cids={5, 57, 60, 273, 356, 363, 379, 383, 387, 390, 392, 396, 399},
            strip_edit_text=True
        )
        specs.append(('select_bg', 2101, 480, 280))

        # SelectPanel single parchment card (mcPageInfo0 = 379): strip picon(363), effect(377), EditTexts.
        swf.clone_sprite(root, 379, 2102, frame_idx=1, strip_cids={363, 377}, strip_edit_text=True)
        specs.append(('select_card', 2102, 480, 280))

        # 2) ActivatePanel (564): strip buttons, dynamic level/odds, cash-shop bundle, EditTexts.
        # Keep official gold coin & fruit icons in bottom bar and center cost row!
        swf.clone_sprite(
            root, 564, 2103, frame_idx=1,
            strip_cids=SHOP_CLUTTER | {5, 108, 541, 552, 561},
            strip_edit_text=True
        )
        specs.append(('activate_bg', 2103, 480, 280))

        # 3) UpgradePanel (349): strip buttons, mcUpgrade(335), mcOdds(259), mcUpTips(261), levels, cash-shop bundle.
        swf.clone_sprite(
            root, 349, 2104, frame_idx=1,
            strip_cids=SHOP_CLUTTER | {5, 108, 131, 132, 259, 261, 273, 335},
            strip_edit_text=True
        )
        specs.append(('upgrade_bg', 2104, 480, 280))

        # 4) EveryEffect (481): strip close button(5) and solid blue placeholder(480).
        swf.clone_sprite(root, 481, 2105, frame_idx=1, strip_cids={5, 480}, strip_edit_text=True)
        specs.append(('every_effect_bg', 2105, 480, 280))

        # 5) Official interactive buttons & badges from proficient_res.swf:
        specs.append(('btn_close', 5, 480, 280))
        specs.append(('btn_confirm_red', 57, 480, 280))
        specs.append(('btn_cancel_blue', 60, 480, 280))
        specs.append(('btn_check', 273, 480, 280))
        specs.append(('btn_arrow_right', 399, 480, 280))
        specs.append(('btn_activate', 541, 480, 280))
        specs.append(('btn_upgrade_start', 292, 480, 280))
        specs.append(('btn_upgrade_common', 311, 480, 280))
        specs.append(('btn_upgrade_steady', 315, 480, 280))
        specs.append(('odds_arrow', 247, 480, 280))

    with tempfile.TemporaryDirectory() as tmp:
        return swf.export_stage_batch(PROF_XML, tmp, 'prof_modals', prepare, specs)


def build_qa(images):
    keys = list(images)
    cols = 4
    cw, ch = 360, 240
    rows = (len(keys) + cols - 1) // cols
    sheet = Image.new('RGBA', (cols * cw, rows * ch), (24, 28, 38, 255))
    draw = ImageDraw.Draw(sheet)
    for i, k in enumerate(keys):
        im, _ = images[k]
        cx, cy = (i % cols) * cw, (i // cols) * ch
        sc = min((cw - 16) / im.width, (ch - 34) / im.height, 1.0)
        rim = im.resize((max(1, int(im.width * sc)), max(1, int(im.height * sc))), Image.LANCZOS)
        sheet.alpha_composite(rim, (cx + (cw - rim.width) // 2, cy + 6))
        draw.text((cx + 8, cy + ch - 22), f'{k} ({im.width}x{im.height})', fill=(235, 235, 235, 255))
    QA.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(QA)
    print('QA sheet:', QA)


def main():
    ensure_xml()
    OUT.mkdir(parents=True, exist_ok=True)
    images = {}
    images.update(pack_bag_tab())
    images.update(pack_proficient_modals())
    meta = {}
    for k, (im, b) in images.items():
        im.save(OUT / f'{k}.png')
        meta[k] = {'w': im.width, 'h': im.height, 'x': b['x'], 'y': b['y']}
        print(f'{k}: {im.width}x{im.height}')
    (OUT / 'manifest.json').write_text(json.dumps(meta, indent=2) + '\n', encoding='utf-8')
    build_qa(images)


if __name__ == '__main__':
    main()
