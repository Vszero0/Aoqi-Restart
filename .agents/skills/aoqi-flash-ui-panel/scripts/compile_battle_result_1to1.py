"""Extract the original BattleWin, BattleLose, GainExp and GainItem Flash panels."""
import copy
import json
import os
import subprocess
import sys
import xml.etree.ElementTree as ET
from PIL import Image
from swf_stage_compiler import ROOT, FFDEC, clone_sprite, find_sprite, strip_scaling_grids, export_stage_batch

WORK = ROOT / 'LocalAssets/work/battle_result'
PACK = ROOT / 'ExternalData/packs/base/ui/battle/settlement/flash'
SOURCES = {'gain': 'ui_panels/battle_gainexp_res.swf', 'pk': 'common/battle_pk.swf'}
MOVIES = {'win': ('gain', 190, 'title'), 'lose': ('pk', 86, 'mc'), 'exp': ('gain', 245, 'title')}


def java(*args):
    subprocess.run(['java', '-Xmx1500m', '-jar', str(FFDEC), *map(str,args)], check=True, stdout=subprocess.DEVNULL)


def source(key):
    xml = WORK / (key + '.xml')
    swf = ROOT / 'LocalAssets/raw/aoqi-flash' / SOURCES[key]
    if not xml.exists() or xml.stat().st_mtime < swf.stat().st_mtime:
        java('-swf2xml', swf, xml)
    return xml


def render_movie(key):
    file, panel, symbol = MOVIES[key]
    tree = ET.parse(source(file))
    root = tree.getroot()
    tags = root.find('tags')
    place = find_sprite(root, panel).find(f"./subTags/item[@name='{symbol}']")
    count = int(find_sprite(root, int(place.get('characterId'))).get('frameCount'))
    root.set('frameCount', str(count))
    tags[:] = [t for t in tags if t.get('type') not in ('SetBackgroundColorTag','ShowFrameTag','EndTag')]
    tags.append(place)
    for _ in range(count):
        tags.append(ET.Element('item', type='ShowFrameTag'))
    xml, swf = WORK / (key+'.xml'), WORK / (key+'.swf')
    tree.write(xml, encoding='utf-8', xml_declaration=True)
    java('-xml2swf', xml, swf)
    for path in (WORK / key).glob('*.png'):
        if path.stem.isdigit():
            path.unlink()
    java('-config', 'useMsaaForExport=true,msaaGridForExport=4', '-zoom', 2, '-format', 'frame:png',
         '-export', 'frame', WORK / key, swf)
    print(key, count, root.get('frameRate'), flush=True)


def static_art(key):
    from swf_stage_compiler import bake_scaling_grid_for_placement
    specs = []
    def prepare(root):
        def part(name, src, x=0, y=0, **kwargs):
            cid = 600 + len(specs)
            clone_sprite(root, src, cid, **kwargs)
            specs.append((name, cid, x, y))
        def button_states(prefix, parent, button):
            # Keep the original state-specific artwork and translations inside a fixed hit area.
            tags = root.find('tags')
            src = tags.find(f"./item[@buttonId='{button}']")
            for state in ('Over', 'Down'):
                clone = copy.deepcopy(src)
                state_id = 700 + len(specs)
                clone.set('buttonId', str(state_id))
                # A BUTTONRECORD with all state bits clear terminates the SWF button.
                records = clone.find('characters')
                records[:] = [r for r in records if r.get('buttonState' + state) == 'true']
                for record in records:
                    record.set('buttonStateUp', 'true')
                tags.insert(list(tags).index(src)+1, clone)
                part(prefix + state.lower(), parent, keep_only_names={'ok'}, remap_cids={button: state_id})

        if key == 'gain':
            bake_scaling_grid_for_placement(root, 214, 21)
            # Scale-9 maps the frame shape. Its nested corners must follow the same outer edges.
            panel = find_sprite(root, 329)
            frame = panel.find("./subTags/item[@characterId='320']")
            scale = frame.find('matrix').attrib.copy()
            bake_scaling_grid_for_placement(root, 329, 320)
            baked = find_sprite(root, int(frame.get('characterId')))
            bounds = root.find("./tags/item[@shapeId='319']/shapeBounds")
            for tag in baked.find('subTags'):
                if tag.get('characterId') not in ('248', '250'):
                    continue
                matrix = tag.find('matrix')
                for axis in 'XY':
                    value = int(matrix.get('translate' + axis))
                    edge = axis + ('max' if value > 2500 else 'min')
                    offset = int(bounds.get(edge)) * (float(scale['scale' + axis]) - 1)
                    matrix.set('translate' + axis, str(value + round(offset)))
            strip_scaling_grids(root, {184, 186})
            part('win_base', 190, strip_names={'ok', 'title', 'btnReplay'}, strip_cids={87})
            part('win_ok', 190, keep_only_names={'ok'})
            button_states('win_', 190, 189)
            part('exp_base', 245, strip_names={'ok','title','dires','btnReplay',*(f'card{i}' for i in range(6))},
                 strip_cids={194,199,205,209,210})
            part('exp_ok', 245, keep_only_names={'ok'})
            button_states('exp_', 245, 216)
            part('item_base', 329, strip_names={'title','btnReplay','ok','dires'})
            part('item_ok', 329, keep_only_names={'ok'})
            button_states('item_', 329, 327)
            part('drop', 19, 200, 180, keep_only_names={''})
            part('regular', 60, 480, 280, frame_idx=1, strip_names={'expstone'})
            part('level', 60, 480, 280, frame_idx=2)
            part('empty', 60, 480, 280, frame_idx=3, strip_cids={35,37,38,40,41})
            part('blue', 214, 480, 280, strip_cids={23})
            specs.extend([('gold',186,400,200),('socket',38,480,280)])
        else:
            strip_scaling_grids(root, {40})
            part('lose_base', 86, strip_names={'ok', 'mcMessage', 'mc', 'btnReplay'}, strip_cids={11})
            part('lose_ok', 86, keep_only_names={'ok'})
            button_states('lose_', 86, 44)

    return export_stage_batch(source(key),WORK,key+'_parts',prepare,specs)

sys.path.insert(0, str(ROOT / '.agents/skills/aoqi-asset-pipeline/scripts'))
from pack_units import pack_rects


def atlas(name, images, frames=None, fps=None):
    sheet, positions = pack_rects([dict(im=im) for im in images.values()])
    assert max(sheet.size) <= 4096, name
    sprites = {}
    for i, key in enumerate(images):
        x, y, w, h = positions[i]
        sprites[key] = dict(rect=[x, sheet.height-y-h, w, h], pivot=[.5, .5])
    clips = {}
    if frames:
        timeline = [dict(rect=sprites[k]['rect'], pivot=pivot) for k, pivot in frames]
        clips['play'] = dict(fps=fps, frameCount=len(frames), superCutinFrame=None, sfxFrame=None,
                             hitFrame=None, extraHitFrames=[], sourceSize=[1920,1120],
                             refHeight=1120, frames=timeline)
        sprites.clear()
    sheet.save(PACK / (name + '.png'))
    data = dict(schemaVersion=2, image=name+'.png', width=sheet.width, height=sheet.height,
                sprites=sprites, clips=clips)
    (PACK / (name + '.json')).write_text(json.dumps(data, separators=(',', ':'))+'\n', encoding='utf-8')
    print(name, sheet.size, len(images), flush=True)


def pack_movie(key):
    file, panel, symbol = MOVIES[key]
    root = ET.parse(source(file)).getroot()
    place = find_sprite(root, panel).find(f"./subTags/item[@name='{symbol}']")
    count = int(find_sprite(root, int(place.get('characterId'))).get('frameCount'))
    # Fixed interior anchors keep trimmed frames registered on the Flash stage.
    ax, ay = (960,150) if key == 'exp' else (960,400)
    first = 1
    for page, last in enumerate([12, 33, 56, 80] if key == 'win' else [count]):
        images, frames, seen = {}, [], {}
        for n in range(first, last+1):
            frame = Image.open(WORK / key / f'{n}.png').convert('RGBA')
            assert frame.size == (1920,1120)
            l,t,r,b = frame.getbbox()
            assert l <= ax <= r and t <= ay <= b
            im = frame.crop((l,t,r,b))
            idx = seen.setdefault(im.tobytes(), n)
            images.setdefault(idx, im)
            frames.append((idx, [(ax-l)/im.width, (b-ay)/im.height]))
        atlas(key + str(page), images, frames, int(float(root.get('frameRate'))))
        first = last+1
    assert first == count+1


def pack_panels():
    parts = {name: pair for key in SOURCES for name, pair in static_art(key).items()}
    for prefix in ('win_', 'lose_', 'exp_', 'item_'):
        names = [prefix + suffix for suffix in ('ok', 'over', 'down')]
        rects = [parts[n][1] for n in names]
        left, top = min(r['x'] for r in rects), min(r['y'] for r in rects)
        width = max(r['x']+r['w'] for r in rects)-left
        height = max(r['y']+r['h'] for r in rects)-top
        for name in names:
            image, rect = parts[name]
            aligned = Image.new('RGBA', (width,height))
            aligned.paste(image, (rect['x']-left,rect['y']-top))
            parts[name] = (aligned, dict(x=left, y=top, w=width, h=height))
    for name,(image,rect) in parts.items():
        assert image.getbbox() is not None, name
        print(name, rect)
        image.save(WORK / (name+'.png'))
    atlas('panels', {'result_' + name: pair[0] for name,pair in parts.items()})


if __name__ == '__main__':
    if sys.platform == 'darwin':
        java_path = next((ROOT / 'LocalAssets/tools/jdk').glob('*/Contents/Home/bin/java'), None)
        if java_path:
            os.environ['PATH'] = str(java_path.parent) + os.pathsep + os.environ['PATH']
        options = os.environ.get('JAVA_TOOL_OPTIONS', '')
        if '-Dapple.awt.UIElement=true' not in options:
            os.environ['JAVA_TOOL_OPTIONS'] = (options + ' -Dapple.awt.UIElement=true').strip()
    WORK.mkdir(parents=True, exist_ok=True)
    PACK.mkdir(parents=True, exist_ok=True)
    pack_panels()
    for key in MOVIES:
        if '--reuse-frames' not in sys.argv:
            render_movie(key)
        pack_movie(key)
