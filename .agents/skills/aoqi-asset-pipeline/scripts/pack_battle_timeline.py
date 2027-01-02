"""Rebuild classic battle clips from local Flash files. Stage outside the live pack."""
import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
from pathlib import Path
import re
import struct
import subprocess
import sys
import xml.etree.ElementTree as ET
import zlib

from PIL import Image
from audit_local_assets import load_project_roster
import pack_units as pk

ROOT = Path(__file__).resolve().parents[4]
FLASH = ROOT / 'LocalAssets/raw/aoqi-flash'
WORK = ROOT / 'LocalAssets/work/battle_25fps'
FFDEC = ROOT / 'LocalAssets/tools/ffdec/ffdec.jar'
CONFIG = ROOT / 'Assets/_Project/Configs/battle-visual-config.json'
PACK = ROOT / 'ExternalData/packs/base/units'
JAVA = ['java', '-Xmx1400m', '-jar', str(FFDEC)]
if sys.platform == 'darwin':
    JAVA[0] = str(next((ROOT / 'LocalAssets/tools/jdk').glob('*/Contents/Home/bin/java'), 'java'))
    JAVA.insert(1, '-Dapple.awt.UIElement=true')
FPS = 25


def roster():
    return {uid: row['officialPetId'] for uid, row in load_project_roster(ROOT).items()}


def skills():
    folder = WORK / 'config'
    folder.mkdir(exist_ok=True, parents=True)
    subprocess.run(JAVA + ['-export', 'binaryData', str(folder),
                   str(FLASH / 'm1-versioned/battleconfig/battleconfig.swf')],
                   check=True, stdout=subprocess.DEVNULL)
    text = next(folder.glob('*SkillConfigXML*')).read_text(encoding='utf-8-sig')
    xml = ET.fromstring(re.sub('<!--.*?-->', '', text, flags=re.S))
    return {int(x.get('id')): x.attrib for x in xml.iter('s') if x.get('id', '').isdigit()}


def sources(oid, table):
    path = FLASH / f'action/action{oid}.swf'
    sp, sy = pk.parse_swf(path)
    root = next(c for c, n in sy.items() if n.endswith(f'.Action{oid}'))
    slots = {}
    for i, c in sp[root][1]:
        slots.setdefault(i, c)
    ids = [slots[1], slots.get(2, slots[1])]
    for base in (100000, 200000):
        slot = int(table[base + oid]['action'])
        ids.append(slots[slot])
    yield 'action', path, ids
    for key, sid in [('normal', 100000 + oid), ('super', 200000 + oid)]:
        path = FLASH / f'effect_{key}/effect{sid}.swf'
        _, sy = pk.parse_swf(path)
        cid = next(c for c, n in sy.items() if n.endswith(f'.Effect{sid}'))
        yield key, path, [cid] + ([101] if sid == 200911 else [])


def render(folder, path, ids, zoom=2):
    folder.mkdir(parents=True, exist_ok=True)
    marker = folder / 'done'
    signature = str((path.stat().st_mtime_ns, ids))
    if marker.exists() and marker.read_text() == signature:
        return
    cmd = JAVA + ['-config', 'useMsaaForExport=true,msaaGridForExport=4',
                  '-zoom', str(zoom), '-format', 'sprite:png', '-selectid',
                  ','.join(map(str, sorted(set(ids)))), '-export', 'sprite', str(folder), str(path)]
    result = subprocess.run(cmd, capture_output=True, timeout=720)
    sp, _ = pk.parse_swf(path)
    for cid in ids:
        files = pk.list_numbered_pngs(pk.find_sprite_dir(folder, cid))
        if result.returncode or len(files) != sp[cid][0]:
            raise ValueError((path, cid, len(files), sp[cid][0], result.stderr[-400:]))
    marker.write_text(signature)


def tags(data, start):
    pos = start
    while pos < len(data):
        tag, = struct.unpack_from('<H', data, pos)
        pos += 2
        length = tag & 63
        if length == 63:
            length, = struct.unpack_from('<I', data, pos)
            pos += 4
        if not tag:
            break
        yield tag >> 6, data[pos:pos + length]
        pos += length


def timeline(path, cid):
    """Read the sprite's display-list changes and one-based target hit labels."""
    raw = path.read_bytes()
    body = zlib.decompress(raw[8:]) if raw[:3] == b'CWS' else raw[8:]
    start = (5 + 4 * (body[0] >> 3) + 7) // 8 + 4
    sprite = next(b for t, b in tags(body, start) if t == 39 and int.from_bytes(b[:2], 'little') == cid)
    depths, holds, hits = set(), [], []
    changed = False
    for tag, b in tags(sprite, 4):
        if tag == 43 and b'bubble' in b.split(b'\0')[0].lower():
            hits.append(len(holds) + 1)
        elif tag in (4, 26, 70):
            depth, = struct.unpack_from('<H', b, {4: 2, 26: 1, 70: 2}[tag])
            depths.add(depth)
            changed = True
        elif tag in (5, 28):
            depths.discard(int.from_bytes(b[-2:], 'little'))
            changed = True
        elif tag == 1:
            holds.append(bool(depths) and not changed)
            changed = False
    assert len(holds) == int.from_bytes(sprite[2:4], 'little')
    return holds, hits


def sequence(folder, path, cid, cap):
    holds, labels = timeline(path, cid)
    files = pk.list_numbered_pngs(pk.find_sprite_dir(folder, cid))
    if [int(Path(p).stem) for p in files] != list(range(1, len(holds) + 1)):
        raise ValueError(f'Incomplete sprite {path} #{cid}')
    # FFDec may emit a blank for a held bitmap. Only reuse a previous image if the
    # display list is still populated and unchanged. Real removals stay transparent.
    refs, boxes = [], []
    for i, file in enumerate(files):
        with Image.open(file) as im:
            w, h = im.size
            box = im.getchannel('A').getbbox()
        if box:
            boxes.append(box)
        refs.append(refs[-1] if not box and holds[i] and i else file)
    if not boxes:
        raise ValueError(f'Empty sprite {path} #{cid}')
    left, top, right, bottom = zip(*boxes)
    area = (max(0, min(left)-2), max(0, min(top)-2), min(w, max(right)+2), min(h, max(bottom)+2))
    width, height = area[2]-area[0], area[3]-area[1]
    scale = min(1, cap / max(width, height))
    size = max(4, round(width*scale)), max(4, round(height*scale))
    decoded = {}
    for file in dict.fromkeys(refs):
        with Image.open(file) as im:
            crop = im.crop(area).convert('RGBA')
        decoded[file] = crop.resize(size, Image.Resampling.LANCZOS) if size != crop.size else crop
    return [decoded[f] for f in refs], scale, labels


class Atlas:
    def __init__(self):
        self.images = []
        self.index = {}
        self.clips = {}

    def add(self, key, frames, feet, hit=None):
        w, h = frames[0].size
        first = next(f for f in frames if f.getbbox())
        l, t, r, b = pk.tight_bbox_rgba(first, 32)
        ax, ay = ((l + r) / 2, b) if feet else (w / 2, h / 2)
        entries = []
        for im in frames:
            box = pk.tight_bbox_rgba(im)
            cut = im.crop(box)
            # Rectangles can share pixels even when their registration points differ.
            identity = cut.size, cut.tobytes()
            if identity not in self.index:
                self.index[identity] = len(self.images)
                self.images.append({'im': cut})
            entries.append({'rect': self.index[identity],
                            'pivot': [round((ax-box[0])/cut.width, 5), round((box[3]-ay)/cut.height, 5)]})
        self.clips[key] = dict(fps=FPS, frameCount=len(frames), superCutinFrame=None,
                               sfxFrame=hit, hitFrame=hit, extraHitFrames=[], sourceSize=[w, h],
                               refHeight=max(1, b-t), frames=entries)

    def save(self, dest, name):
        sheet, positions = pk.pack_rects(self.images)
        for clip in self.clips.values():
            for frame in clip['frames']:
                x, y, w, h = positions[frame['rect']]
                frame['rect'] = [x, sheet.height-y-h, w, h]
        sheet.save(dest / (name+'.png'), compress_level=6)
        data = dict(schemaVersion=2, image=name+'.png', width=sheet.width, height=sheet.height,
                    clips=self.clips, sprites={})
        (dest / (name+'.json')).write_text(json.dumps(data, separators=(',', ':')))


def effect_frame(skill, length):
    # PlayEffectCommand uses zero-based totalFrames - 2 for an overrun (100076).
    frame = int(skill['effect'])
    return length - 1 if frame > length else frame


def build(uid, oid, table, row):
    dest = WORK / 'staged' / str(uid)
    dest.mkdir(exist_ok=True, parents=True)
    actions, vfx = Atlas(), Atlas()
    scales = {}
    for kind, path, ids in sources(oid, table):
        folder = WORK / str(oid) / kind
        if kind == 'action':
            for i, (key, cid, cap) in enumerate(zip(('idle','hurt','normal','super'), ids, (360,360,384,400))):
                # Longyan's body and flame span ~704 and ~1145 stage pixels, respectively.
                if oid == 739 and key == 'super':
                    cap = 800
                frames, scales[key], _ = sequence(folder, path, cid, cap)
                hit = None
                if i >= 2:
                    skill = table[(i-1)*100000 + oid]
                    effect = effect_frame(skill, len(frames))
                    jump = int(skill['jump'] or 0)
                    assert 0 <= jump < effect <= len(frames), (uid, key, skill)
                    row[key+'Timeline'] = dict(frames=len(frames), jump=jump, effect=effect)
                    hit = effect-1
                actions.add(key, frames, True, hit)
            height = actions.clips['idle']['refHeight'] / scales['idle']
            row['motionHeights'] = {k: round(height*s, 3) for k,s in scales.items() if k!='idle'}
            actions.save(dest, 'actions_atlas')
        else:
            cap = 420 if kind == 'normal' else (1280 if oid == 739 else 480)
            frames, _, labels = sequence(folder, path, ids[0], cap)
            assert labels and labels[-1] < len(frames)
            row[kind+'Hits'] = [round((frame-1)/len(frames), 8) for frame in labels]
            vfx.add(kind, frames, False)
            if oid == 911 and kind == 'super':
                # EffectFullScreen200911 > sprite 101, fully written brush lettering only.
                source = Path(pk.find_sprite_dir(folder, 101)) / '41.png'
                with Image.open(source) as im:
                    name = im.convert('RGBA').crop(im.getbbox())
                name.thumbnail((480, 120), Image.Resampling.LANCZOS)
                name.save(dest / 'super_name.png')
    vfx.save(dest, 'vfx_atlas')
    (dest / 'visual.json').write_text(json.dumps(row))


def update_config(text, rows):
    def replace(match):
        original = match[0]
        row = json.loads(original)
        if row['unitId'] not in rows:
            return original
        updated = rows[row['unitId']]
        timing = ('normalTimeline','superTimeline','normalHits','superHits','motionHeights')
        assert {k:v for k,v in row.items() if k not in timing} == {
            k:v for k,v in updated.items() if k not in timing}
        fields = ',\n'.join('      "' + k + '": ' + json.dumps(v) for k,v in updated.items())
        return '    {\n' + fields + '\n    }'
    return re.sub(r'^    \{\n      "unitId": .*?^    \}', replace, text, flags=re.S|re.M)


def boss_idle(uid, oid, table):
    _, path, ids = next(sources(oid, table))
    folder = WORK / str(oid) / 'boss'
    render(folder, path, [ids[0]], zoom=4)
    frames, _, _ = sequence(folder, path, ids[0], 720)
    atlas = Atlas()
    atlas.add('idle', frames, True)
    dest = WORK / 'staged' / str(uid)
    dest.mkdir(exist_ok=True, parents=True)
    atlas.save(dest, 'idle_hd')


def stage(uid, row, table):
    oid = row['officialPetId']
    for kind, path, ids in sources(oid, table):
        render(WORK / str(oid) / kind, path, ids)
    build(uid, oid, table, row)
    if (PACK / str(uid) / 'idle_hd.json').exists():
        boss_idle(uid, oid, table)


def verify(uid, oid, table):
    folder = WORK / 'staged' / str(uid)
    row = json.loads((folder / 'visual.json').read_text())
    assert (row['unitId'], row['officialPetId']) == (uid, oid)
    counts = {}
    for kind, path, ids in sources(oid, table):
        sp, _ = pk.parse_swf(path)
        if kind == 'action':
            counts['actions_atlas'] = {key: sp[cid][0] for key, cid in zip(
                ('idle', 'hurt', 'normal', 'super'), ids)}
            if (PACK / str(uid) / 'idle_hd.json').exists():
                counts['idle_hd'] = {'idle': sp[ids[0]][0]}
        else:
            length = sp[ids[0]][0]
            counts.setdefault('vfx_atlas', {})[kind] = length
            _, hits = timeline(path, ids[0])
            assert [round(t * length) + 1 for t in row[kind+'Hits']] == hits
            assert all(0 <= t < 1 for t in row[kind+'Hits'])
            info = row[kind+'Timeline']
            skill = table[(100000 if kind == 'normal' else 200000) + oid]
            assert info['frames'] == counts['actions_atlas'][kind]
            assert info['jump'] == int(skill['jump'] or 0)
            assert info['effect'] == effect_frame(skill, info['frames'])
    files = []
    for name, lengths in counts.items():
        png, meta = folder / (name+'.png'), folder / (name+'.json')
        data = json.loads(meta.read_text())
        w, h = data['width'], data['height']
        with Image.open(png) as image:
            assert image.size == (w, h) and max(w, h) <= 4096 and not (w % 4 or h % 4)
            image.verify()
        assert data['image'] == png.name and data['clips'].keys() == lengths.keys()
        for key, length in lengths.items():
            clip = data['clips'][key]
            assert clip['fps'] == FPS and clip['frameCount'] == length == len(clip['frames'])
            if name == 'actions_atlas' and key in ('normal','super'):
                assert clip['hitFrame'] + 1 == row[key+'Timeline']['effect']
            for frame in clip['frames']:
                x, y, width, height = frame['rect']
                assert 0 <= x < x+width <= w and 0 <= y < y+height <= h
        files.extend((png, meta))
    if oid == 911:
        name = folder / 'super_name.png'
        with Image.open(name) as im:
            assert im.getbbox()
        files.append(name)
    return row, files


def publish(rows, files):
    import shutil
    import tempfile
    from contextlib import ExitStack
    original = CONFIG.read_text(encoding='utf-8')
    updated = update_config(original, rows)
    data = {row['unitId']: row for row in json.loads(updated)['units']}
    assert all(data[uid] == row for uid, row in rows.items())
    # Validate the whole batch before touching the live pack. Replace each file atomically.
    with tempfile.TemporaryDirectory(dir=WORK) as tmp, ExitStack() as rollback:
        def replace(source, dest):
            if dest.exists():
                backup = Path(tmp) / dest.parent.name / dest.name
                backup.parent.mkdir(exist_ok=True)
                shutil.copyfile(dest, backup)
                rollback.callback(shutil.copyfile, backup, dest)
            else:
                rollback.callback(dest.unlink, missing_ok=True)
            with tempfile.NamedTemporaryFile(dir=dest.parent, delete=False, prefix='.') as pending:
                with source.open('rb') as stream:
                    shutil.copyfileobj(stream, pending)
            pending = Path(pending.name)
            try:
                shutil.copymode(dest if dest.exists() else source, pending)
                pending.replace(dest)
            finally:
                pending.unlink(missing_ok=True)
        for file in files:
            replace(file, PACK / file.parent.name / file.name)
        if original != updated:
            if CONFIG.read_text(encoding='utf-8') != original:
                raise RuntimeError('Visual settings changed during publish')
            config = Path(tmp) / CONFIG.name
            config.write_text(updated, encoding='utf-8')
            replace(config, CONFIG)
        rollback.pop_all()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--ids', help='Comma separated project unit IDs, default all roster units')
    parser.add_argument('--jobs', type=int, default=3)
    parser.add_argument('--staged', action='store_true', help='Validate previously rendered staging files')
    parser.add_argument('--publish', action='store_true', help='Install the verified batch and its timings')
    args = parser.parse_args()
    if not __debug__:
        parser.error('Run without -O so validation is enabled')
    visual = json.loads(CONFIG.read_text(encoding='utf-8'))
    entries = {x['unitId']: x for x in visual['units']}
    selected = roster()
    if args.ids:
        selected = {u: selected[u] for u in map(int, args.ids.split(','))}
    table = skills()
    if not args.staged:
        with ThreadPoolExecutor(args.jobs) as pool:
            jobs = {pool.submit(stage, uid, entries[uid], table): uid for uid in selected}
            for job in as_completed(jobs):
                job.result()
                print('Staged', jobs[job], flush=True)
    rows, files = {}, []
    for uid, oid in selected.items():
        rows[uid], assets = verify(uid, oid, table)
        files.extend(assets)
    print('Verified', len(rows), 'units,', len(files), 'files')
    if args.publish:
        publish(rows, files)
        print('Published', len(rows), 'units')


if __name__ == '__main__':
    main()
