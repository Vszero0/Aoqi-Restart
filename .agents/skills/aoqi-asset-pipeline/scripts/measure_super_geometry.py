"""Measure the Flash attack and effect timelines against the local unit atlases.

Flash coordinates are in logical pixels, +Y down. The action pack uses the first
pose's feet as pivot, the effect pack uses the union centre. Recover both relative
to the original registration, without modifying timings or combat events.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import csv
import json
from pathlib import Path
import re
import subprocess
import tempfile

from PIL import Image

from pack_battle_timeline import CONFIG, FFDEC, FLASH, JAVA, PACK, WORK, skills
import pack_units as pk

# getRect() alone loses filter padding on several clips. FFDec uses the bounds
# WITH filters when translating the whole movie to its positive export canvas.
MEASURE = """
import java.io.*;
import com.jpexs.decompiler.flash.SWF;
import com.jpexs.decompiler.flash.tags.DefineSpriteTag;
class Measure {
    public static void main(String[] args) throws Exception {
        var reader = new BufferedReader(new InputStreamReader(System.in));
        for (String line; (line=reader.readLine()) != null;) {
            var a = line.split(" ");
            try (var input = new FileInputStream(a[0])) {
                var swf = new SWF(input, false);
                for (int i=1; i<a.length; i++) {
                    var sprite=(DefineSpriteTag)swf.getCharacter(Integer.parseInt(a[i]));
                    var r=sprite.getRectWithFilters();
                    System.out.println(a[0]+" "+a[i]+" "+r.Xmin+" "+r.Ymin+" "+r.Xmax+" "+r.Ymax);
                }
            }
        }
    }
}
"""


def sources(row, table, kind="super"):
    oid = row['officialPetId']
    action = Path(f'action/action{oid}.swf')
    base = 100000 if kind == 'normal' else 200000
    effect = Path(f'effect_{kind}/effect{base+oid}.swf')
    _, symbols = pk.parse_swf(FLASH / effect)
    # The challenge variant 70496 exports Effect210496 inside effect270496.swf.
    cid, sid = next((c, int(n.split('.')[-1][6:])) for c,n in symbols.items()
                    if re.fullmatch(r'Effect\d+', n.split('.')[-1]))
    skill = table[sid]
    sprites, symbols = pk.parse_swf(FLASH / action)
    root = next(c for c,n in symbols.items() if n.endswith(f'.Action{oid}'))
    slots = {}
    for frame, child in sprites[root][1]:
        slots.setdefault(frame, child)
    return skill, [(effect, [cid]), (action, [slots[1], slots[int(skill['action'])]])]


# BattleAvatar.setAvatarAction: getBounds on the initial display list, before
# reflection. Do not include filter padding or other frames in the melee reach.
FIRST_BOUNDS = """
import java.io.*;
import java.awt.geom.Rectangle2D;
import com.jpexs.decompiler.flash.SWF;
import com.jpexs.decompiler.flash.tags.DefineSpriteTag;
import com.jpexs.decompiler.flash.tags.base.*;
import com.jpexs.decompiler.flash.exporters.commonshape.Matrix;
class FirstBounds {
    static Rectangle2D first(CharacterTag tag, Matrix parent) {
        if (tag instanceof DefineSpriteTag) {
            var sprite=(DefineSpriteTag)tag;
            Rectangle2D result = null;
            for (var child:sprite.getTimeline().getFrame(0).layers.values()) {
                var rect = first(child.getCharacter(),parent.concatenate(new Matrix(child.matrix)));
                if (rect == null || rect.isEmpty()) continue;
                result = result == null ? rect : result.createUnion(rect);
            }
            return result;
        }
        if (!(tag instanceof BoundedTag)) return null;
        var r=((BoundedTag)tag).getRect();
        return parent.transform(new Rectangle2D.Double(r.Xmin,r.Ymin,r.Xmax-r.Xmin,r.Ymax-r.Ymin));
    }
    public static void main(String[] args) throws Exception {
        var reader = new BufferedReader(new InputStreamReader(System.in));
        for (String line; (line=reader.readLine()) != null;) {
            var a = line.split(" ");
            try (var input = new FileInputStream(a[0])) {
                var swf = new SWF(input, false);
                var root=(DefineSpriteTag)swf.getCharacter(Integer.parseInt(a[1]));
                var idle=root.getTimeline().getFrame(0).layers;
                var bound=idle.values().stream().filter(d -> "bound".equals(d.instanceName)).findFirst();
                var b=bound.isPresent()?first(bound.get().getCharacter(),new Matrix(bound.get().matrix)):first(root,new Matrix());
                System.out.print(a[0]+" "+b.getMinX()/20+" "+b.getMinY()/20+" "+b.getMaxX()/20+" "+b.getMaxY()/20);
                for(int i=0;i<2;i++){
                    var frame=root.getTimeline().getFrame(i==0?0:Integer.parseInt(a[2])-1);
                    int id=Integer.parseInt(a[i+3]);
                    var d=frame.layers.values().stream().filter(v -> v.characterId==id).findFirst().orElseThrow();
                    var m=new Matrix(d.matrix);
                    if(m.scaleX!=1 || m.scaleY!=1 || m.rotateSkew0!=0 || m.rotateSkew1!=0)
                        throw new IllegalArgumentException("Unexpected root transform "+line);
                    System.out.print(" "+m.translateX/20+" "+m.translateY/20);
                }
                System.out.println();
            }
        }
    }
}
"""


def first_bounds(inputs, java):
    lines = []
    for row,jobs,skill in inputs.values():
        path, ids, _ = jobs[1]
        _, symbols = pk.parse_swf(FLASH/path)
        root = next(c for c,n in symbols.items() if n.endswith(f".Action{row['officialPetId']}"))
        lines.append(' '.join(map(str, [path.as_posix(), root, skill['action'], *ids])))
    with tempfile.TemporaryDirectory() as tmp:
        src = Path(tmp) / 'FirstBounds.java'
        src.write_text(FIRST_BOUNDS)
        out = subprocess.check_output([java, '-Dapple.awt.UIElement=true', '-Xmx1g',
            '-cp', str(FFDEC.parent / 'lib/*'), str(src)], cwd=FLASH,
            input='\n'.join(lines), text=True)
    return {Path(key): [round(float(x),3) for x in vals]
            for key,*vals in (line.split() for line in out.splitlines())}


def bounds(jobs, java):
    lines = [' '.join(map(str, [path.as_posix(), *ids])) for path, ids, _ in jobs]
    with tempfile.TemporaryDirectory() as tmp:
        src = Path(tmp) / 'Measure.java'
        src.write_text(MEASURE)
        out = subprocess.check_output([java, '-Dapple.awt.UIElement=true', '-Xmx1g',
            '-cp', str(FFDEC.parent / 'lib/*'), str(src)], cwd=FLASH,
            input='\n'.join(lines), text=True)
    result = {}
    for line in out.splitlines():
        path, cid, *coords = line.split()
        result[Path(path), int(cid)] = [int(x)/10 for x in coords]  # twips -> 2x
    return result


def export(job, java):
    path, ids, folder = job
    folder.mkdir(parents=True, exist_ok=True)
    marker = folder / 'signature'
    signature = str(((FLASH / path).stat().st_mtime_ns, ids))
    if marker.exists() and marker.read_text() == signature:
        return
    # Only alpha bounds are measured. Do not publish these diagnostic rasters.
    subprocess.run([java, '-Dapple.awt.UIElement=true', '-Xmx850m', '-jar', str(FFDEC),
        '-config', 'useMsaaForExport=false,parallelSpeedUp=false', '-zoom', '2',
        '-format', 'sprite:png', '-selectid', ','.join(map(str, ids)), '-export',
        'sprite', str(folder), str(FLASH / path)], check=True, timeout=300, stdout=subprocess.DEVNULL)
    marker.write_text(signature)


def measure(job, rects):
    path, ids, folder = job
    sprites, _ = pk.parse_swf(FLASH / path)
    for cid in ids:
        files = pk.list_numbered_pngs(pk.find_sprite_dir(folder, cid))
        if [int(Path(f).stem) for f in files] != list(range(1, sprites[cid][0]+1)):
            raise ValueError(f'Incomplete export {path} #{cid}')
        x, y, x1, y1 = rects[path, cid]
        boxes, first = [], None
        for file in files:
            with Image.open(file) as im:
                w,h = im.size
                if box := im.getchannel('A').getbbox():
                    boxes.append(box)
                    if first is None:
                        first = pk.tight_bbox_rgba(im, 32)
        if not boxes or abs(x1-x-w)>1 or abs(y1-y-h)>1:
            raise ValueError(f'Unexpected canvas {path} #{cid} {w}x{h} vs {rects[path,cid]}')
        l,t,r,b = zip(*boxes)
        crop = max(0,min(l)-2), max(0,min(t)-2), min(w,max(r)+2), min(h,max(b)+2)
        l,t,r,b = crop
        center = (x+(l+r)/2, y+(t+b)/2)
        feet = (x+(first[0]+first[2])/2, y+first[3])
        origin = feet if path.parts[0]=='action' else center
        yield [round(v/2, 3) for v in (*origin,r-l,b-t)], len(files), (first[3]-first[1])/2


def geometry(row, jobs, skill, rects, kind="super", poses=None):
    uid = row['unitId']
    (effect, nf, _), (idle, _, height), (cast, na, _) = [v for job in jobs for v in measure(job,rects)]
    packed = []
    for name, geo in [('actions', cast), ('vfx', effect)]:
        clip = json.loads((PACK / str(uid) / (name+'_atlas.json')).read_text())['clips'][kind]
        w,h = clip['sourceSize']
        if abs(geo[2]*h-geo[3]*w) > 3*max(geo[2:]):
            raise ValueError(f'{uid} {name}: unexpected aspect {w}x{h} vs {geo}')
        packed.append(clip['frameCount'])
    # Idle stores the original registration relative to the project's feet.
    # Cast and effect store the project's baked pivots relative to registration.
    data = dict(idle=[-idle[0],-idle[1],height], cast=cast, effect=effect)
    if poses is not None:
        # The Action root may translate the idle and attack symbols independently.
        l,t,r,b,ix,iy,cx,cy = poses[jobs[1][0]]
        data['idle'] = [-idle[0]-ix,-idle[1]-iy,height]
        data['cast'] = [cast[0]+cx,cast[1]+cy,*cast[2:]]
        data['bounds'] = [l,t,r,b]
        cast = data['cast']
    pos = int(skill['pos'])
    if pos not in (5,10) or height <= 0:
        raise ValueError((uid,skill))
    record = dict(unit=uid, official=row['officialPetId'], skill=skill['id'],
                  oldPos=row[kind+'Pos'], pos=pos, actionFrames=na, packedAction=packed[0],
                  effectFrames=nf, packedEffect=packed[1], x=effect[0], y=effect[1],
                  width=effect[2], height=effect[3], castX=cast[0], castY=cast[1],
                  castWidth=cast[2], castHeight=cast[3], composite=bool(row[kind+'Timeline'].get('composite')))
    return data, record


def update(text, items, kind="super"):
    # Rows can be compact or pretty printed. A repack may reorder the fields.
    # Decode the whole object before patching so repeated runs cannot add a second key.
    decoder = json.JSONDecoder()
    pieces, start = [], 0
    for match in re.finditer(r'\{\s*"unitId":\s*(\d+)', text):
        uid = int(match[1])
        if uid not in items:
            continue
        _, end = decoder.raw_decode(text, match.start())
        block = text[match.start():end]
        geo, report = items[uid]
        block = re.sub(r'"'+kind+r'Pos":\s*\d+', f'"{kind}Pos": {report["pos"]}', block)
        block = re.sub(r',\s*"'+kind+r'Geometry":\s*\{[^}]*\}', '', block)
        space = '\n      ' if '\n' in block else ' '
        key = f'"{kind}Timeline":'
        block = block.replace(key, f'"{kind}Geometry": '+json.dumps(geo)+','+space+key)
        if block.count(f'"{kind}Geometry"') != 1:
            raise ValueError(f'Unexpected geometry key count for {uid}')
        pieces.extend((text[start:match.start()], block))
        start = end
    result = ''.join(pieces) + text[start:]
    expected = json.loads(text)
    for row in expected['units']:
        if row['unitId'] in items:
            row[kind+'Geometry'], report = items[row['unitId']]
            row[kind+'Pos'] = report['pos']
    if json.loads(result) != expected:
        raise ValueError('Unexpected visual config layout')
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--normal', action='store_true', help='Measure regular attacks instead of supers')
    parser.add_argument('--java', default=JAVA[0])
    parser.add_argument('--jobs', type=int, default=3)
    parser.add_argument('--ids', type=lambda v: set(map(int,v.split(','))))
    parser.add_argument('--write', action='store_true')
    args = parser.parse_args()
    JAVA[0] = args.java
    table = skills()
    text = CONFIG.read_text()
    kind = 'normal' if args.normal else 'super'
    folder = WORK.parent / f'battle_{kind}_geometry'
    folder.mkdir(exist_ok=True)
    rows = [r for r in json.loads(text)['units'] if not args.ids or r['unitId'] in args.ids]
    if not rows or args.ids and len(rows) != len(args.ids):
        parser.error('Unknown unit IDs')
    inputs = {}
    for row in rows:
        skill, files = sources(row, table, kind)
        jobs = [(p, ids, folder / str(row['officialPetId']) / str(i)) for i,(p,ids) in enumerate(files)]
        inputs[row['unitId']] = row,jobs,skill
    jobs = [job for _,group,_ in inputs.values() for job in group]
    rects = bounds(jobs,args.java)
    poses = first_bounds(inputs,args.java) if args.normal else None
    with ThreadPoolExecutor(args.jobs) as pool:
        list(pool.map(lambda j: export(j,args.java),jobs))
        results = pool.map(lambda x: geometry(*x,rects,kind,poses),inputs.values())
        items = dict(zip(inputs,results))
    with (folder/'audit.csv').open('w', newline='') as out:
        writer = csv.DictWriter(out,fieldnames=next(iter(items.values()))[1])
        writer.writeheader()
        writer.writerows(report for _,report in items.values())
    revised = update(text,items,kind)
    if args.write:
        if CONFIG.read_text()!=text:
            raise RuntimeError('Visual config changed during audit')
        CONFIG.write_text(revised)
    print(len(items),kind, 'attacks measured,',sum(r['pos']!=r['oldPos'] for _,r in items.values()),'anchor changes')


if __name__ == '__main__':
    main()
