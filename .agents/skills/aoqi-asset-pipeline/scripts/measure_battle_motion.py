"""Rebuild body reference heights from existing 2x renders after pack_units.py.
Run from the repository root. No network or repack. Vision clips already have a common reference.
"""
from pathlib import Path
import json
import concurrent.futures
import re
import pack_units as pk
from PIL import Image
root = Path('LocalAssets/work')
dirs = list(root.glob('*render_2x/pet_*/action'))

def measure(item):
    uid = item['unitId']
    oid = item['officialPetId']
    dest = Path(f'ExternalData/packs/base/units/{uid}/actions_atlas.json')
    if not dest.exists():
        return
    atlas = json.loads(dest.read_text())['clips']
    folder = next((p for p in dirs if p.parent.name in (f'pet_{oid}', f'pet_{uid}_{oid}')), None)
    if not folder:
        return
    sp, syms = pk.parse_swf(f'LocalAssets/raw/aoqi-flash/action/action{oid}.swf')
    ac = next((c for c, n in syms.items() if 'Action' in n))
    f = {}
    for i, c in sp[ac][1]:
        f.setdefault(i, c)
    # Match prepare_sequence_frames: alpha union, two pixels of padding, then cap the long edge.
    scales = {}
    for i, (k, cap) in enumerate(zip(('idle', 'hurt', 'normal', 'super'), (360, 360, 384, 400)), 1):
        d = atlas[k]
        if max(d['sourceSize']) < cap:
            scales[k] = 1
            continue
        raw = pk.list_numbered_pngs(pk.find_sprite_dir(str(folder), f.get(i, f.get(3 if i == 4 else 1))))
        boxes = []
        for path in raw:
            with Image.open(path) as im:
                W, H = im.size
                box = im.convert('RGBA').getbbox()
                if box:
                    boxes.append(box)
        if len(boxes) > (16 if i <= 2 else 20):
            boxes = boxes[::2]
        w = min(W, max((b[2] for b in boxes)) + 2) - max(0, min((b[0] for b in boxes)) - 2)
        h = min(H, max((b[3] for b in boxes)) + 2) - max(0, min((b[1] for b in boxes)) - 2)
        scale = min(1, cap / max(w, h))
        if [round(w * scale), round(h * scale)] != d['sourceSize']:
            continue
        scales[k] = scale
    if 'idle' not in scales:
        return
    # Convert the idle reference into pixels at the packing density of each action.
    return {k: round(atlas['idle']['refHeight'] * v / scales['idle'], 3) for k, v in scales.items() if k != 'idle'}
if __name__ == '__main__':
    path = Path('Assets/_Project/Configs/battle-visual-config.json')
    text = path.read_text(encoding='utf8')
    units = [u for u in json.loads(text)['units'] if u['unitId'] < 9901]
    with concurrent.futures.ThreadPoolExecutor(6) as pool:
        for u, refs in zip(units, pool.map(measure, units)):
            uid = u['unitId']
            if not refs or len(refs) != 3:
                raise ValueError(f'Cannot verify all three source scales for {uid}')
            pattern = f'("unitId": {uid},\\n)(?:      "motionHeights": .*\\n)?'
            text, n = re.subn(pattern, lambda m: m[1] + '      "motionHeights": ' + json.dumps(refs) + ',\n', text)
            assert n == 1
    path.write_bytes(text.encode('utf8'))
