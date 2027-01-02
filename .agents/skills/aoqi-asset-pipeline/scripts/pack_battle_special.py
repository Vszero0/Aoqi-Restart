"""Stage the trial/vision timelines and resolve the roster's Flash movie rules.

Run from the repo. Review staged JSON and atlases before publishing the changed
files. Local source and generated media stay outside Git.
"""
import argparse
import json
import re
from pathlib import Path
from xml.etree import ElementTree as ET

from PIL import Image
from measure_super_geometry import bounds
from pack_battle_timeline import (Atlas, CONFIG, FLASH, JAVA, PACK, WORK, effect_frame,
                                  pk, render, sequence, skills, timeline)

SPECIAL = {9901, 9902, 9903, 9904, 9905, 9906, 70496}


def movie_rules():
    # A few unrelated XML tags lack whitespace between attributes.
    text = next((WORK / 'config').glob('*SkillEmbedEffectXML*')).read_text(encoding='utf-8-sig')
    text = re.sub('<!--.*?-->', '', text, flags=re.S)
    aliases = dict(re.findall(r'<m\s+nickName="(\w+)"\s+clsName="([^"]+)"', text))
    assert aliases['bac'].endswith('.BeforeSequentialAttackCommand')
    assert aliases['ssnc'].endswith('.ShowSkillNameCommand')
    for tag in re.findall(r'<e\s+[^>]+>', text):
        rule = ET.fromstring(re.sub(r'"(?=\w+=)', '" ', tag.rstrip(' />') + '/>')).attrib
        if rule.get('type') == '0':
            yield rule


def effect(oid, key):
    base = 100000 if key == 'normal' else 200000
    path = FLASH / f'effect_{key}/effect{base+oid}.swf'
    if not path.exists():
        # Some auxiliary roster entries have actions only. Allow explicit XML
        # flags, but do not infer bubble frames or build effects from a guess.
        print('XML flags only, no effect file:', path.name)
        return path, None, base+oid
    _, symbols = pk.parse_swf(path)
    # Trial filenames are 170496/270496. Filter and look up 110496/210496.
    [(cid, sid)] = [(c, int(n.split('.')[-1][6:])) for c,n in symbols.items()
                    if re.fullmatch(r'Effect\d+', n.split('.')[-1])]
    return path, cid, sid


def resolve(row, table, rules):
    oid = row['officialPetId']
    for key in ('normal', 'super'):
        _, _, sid = effect(oid, key)
        skill = table[sid]
        if skill.get('shock') == '1' or key+'Shock' in row:
            row[key+'Shock'] = skill.get('shock') == '1'
    if 'superBlackScreen' in row or skill.get('black') == '1':
        row['superBlackScreen'] = skill.get('black') == '1'
    if 'superHideOther' in row or skill.get('hideother') == '1':
        row['superHideOther'] = skill.get('hideother') == '1'
    # Remake exception: regular 星格 also plays the original 210076 cut-in.
    # Keep the actual skill for all other flags, action frames and damage timing.
    movie_skill = 210076 if (row['unitId'], oid, sid) == (1009, 76, 200076) else sid
    matches = [r for r in rules if r['raceId'] == str(oid)
               and (not r.get('sf') or str(movie_skill) in r['sf'].split(','))]
    if matches:
        [r] = matches
        # Don't silently promote a conditional cut-in to an unconditional one.
        if any(r.get(k) for k in ('tf','wf','lhf','hhf','gv','rc')) or r['timing'] not in ('bac','ssnc'):
            raise ValueError(r)
        # A jumping ssnc would need a callback inside the approach, after charge.
        if r['timing'] == 'ssnc' and int(skill['jump'] or 0):
            raise ValueError(f"Unsupported jumping ssnc: {sid}")
        row['superMovie'] = Path(r['url']).name
        row['superMovieTiming'] = r['timing']
    elif row.get('superMovie') or row.get('superMovieTiming'):
        row['superMovie'] = row['superMovieTiming'] = None


def pack_layer(folder, out, path, cid, rect, name):
    # Keep stage-relative placement including the initial and trailing blank frames.
    files = pk.list_numbered_pngs(pk.find_sprite_dir(folder, cid))
    holds, _ = timeline(path, cid)
    assert len(files) == len(holds)
    x,y = [round(n/2) for n in rect[:2]]
    frames = []
    for file,hold in zip(files,holds):
        with Image.open(file) as im:
            if hold and frames and not im.getchannel('A').getbbox():
                frames.append(frames[-1])
            else:
                frames.append(im.convert('RGBA').crop((-x,-y,960-x,560-y)))
    for width in (960,768,624,480,384):
        atlas = Atlas()
        scaled = frames if width == 960 else [im.resize((width,width*7//12),Image.Resampling.LANCZOS)
                                              for im in frames]
        atlas.add('play', scaled, False)
        try:
            atlas.save(out,name)
        except RuntimeError:
            continue
        print(name, len(frames), 'frames', len(atlas.images), 'unique', width, flush=True)
        return
    raise ValueError(name)


def rebuild(row, table, cache, stage, rects):
    uid,oid = row['unitId'],row['officialPetId']
    out = stage/'units'/str(uid)
    out.mkdir(parents=True,exist_ok=True)
    path = Path(f'action/action{oid}.swf')
    sp,sy = pk.parse_swf(FLASH/path)
    root = next(c for c,n in sy.items() if n.endswith(f'.Action{oid}'))
    slots = dict(sp[root][1])
    layers = {n.split('.')[-1]:c for c,n in sy.items() if 'FullScreen' in n}
    folder = cache/str(oid)
    if layers:
        render(folder/'layers', FLASH/path, list(layers.values()), zoom=1)
    action = json.loads((PACK/str(uid)/'actions_atlas.json').read_text())
    if uid == 70496:
        render(folder/'action', FLASH/path, [slots[k] for k in range(1,5)])
        actions, scales = Atlas(), {}
        for slot,(key,cap) in enumerate(zip(('idle','hurt','normal','super'),(360,360,384,400)),1):
            frames, scales[key], _ = sequence(folder/'action',FLASH/path,slots[slot],cap)
            hit = int(table[effect(oid,key)[2]]['effect'])-1 if slot>=3 else None
            actions.add(key,frames,True,hit)
        height = actions.clips['idle']['refHeight']/scales['idle']
        row['motionHeights'] = {k:round(height*s,3) for k,s in scales.items() if k!='idle'}
        actions.save(out,'actions_atlas')
        action = json.loads((out/'actions_atlas.json').read_text())
    else:
        # The vision action textures already contain the intact poses, including
        # additive sequences. Keep their authoring and change only their clock.
        for clip in action['clips'].values():
            clip['fps'] = 25
        (out/'actions_atlas.json').write_text(json.dumps(action,separators=(',',':')))
    for slot,key in [(1,'idle'),(2,'hurt')]:
        assert action['clips'][key]['frameCount']==sp[slots[slot]][0]
    atlas = Atlas()
    for key in ('normal','super'):
        fx,cid,sid = effect(oid,key)
        skill = table[sid]
        slot = int(skill['action'])
        length = sp[slots[slot]][0]
        assert length == action['clips'][key]['frameCount']
        tl = row[key+'Timeline']
        tl.update(frames=length,jump=int(skill['jump'] or 0),effect=effect_frame(skill,length))
        for plane,field in [('Foreground','front'),('Background','back')]:
            label = f'Action_FullScreen_{plane}{oid}_{slot}'
            if label not in layers:
                continue
            name = f'vision{oid}_{slot}_{field}'
            layer = layers[label]
            pack_layer(folder/'layers',stage/'vfx/battlemovies',FLASH/path,layer,rects[path,layer],name)
            tl[field] = name
        sub = folder/('effect_'+key)
        render(sub,fx,[cid])
        frames,_,hits = sequence(sub,fx,cid,460 if key=='normal' else 600)
        assert hits and hits[-1]<len(frames)
        row[key+'Hits'] = [round((v-1)/len(frames),8) for v in hits]
        atlas.add(key,frames,False)
        print(uid,key,length,len(frames),hits,flush=True)
    atlas.save(out,'vfx_atlas')


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--java',default=JAVA[0])
    parser.add_argument('--cache',type=Path,default=WORK/'special')
    parser.add_argument('--stage',type=Path,default=WORK/'special-staged')
    args=parser.parse_args()
    JAVA[0]=args.java
    table=skills()
    rules=list(movie_rules())
    text=CONFIG.read_text()
    rows=json.loads(text)['units']
    jobs=[]
    for row in rows:
        if row['unitId'] in SPECIAL:
            path=Path(f"action/action{row['officialPetId']}.swf")
            _,symbols=pk.parse_swf(FLASH/path)
            ids=[c for c,n in symbols.items() if 'FullScreen' in n]
            if ids:
                jobs.append((path,ids,None))
    rects=bounds(jobs,args.java)
    (args.stage/'vfx/battlemovies').mkdir(parents=True,exist_ok=True)
    parts,start=[],0
    for match in re.finditer(r'\{\s*"unitId":\s*\d+',text):
        row,end=json.JSONDecoder().raw_decode(text,match.start())
        old=json.loads(text[match.start():end])
        resolve(row,table,rules)
        if row['unitId'] in SPECIAL:
            rebuild(row,table,args.cache,args.stage,rects)
        if row!=old:
            body=',\n'.join('      "'+k+'": '+json.dumps(v) for k,v in row.items())
            parts.extend([text[start:match.start()],'{\n'+body+'\n    }'])
            start=end
    revised=''.join(parts)+text[start:]
    assert len(json.loads(revised)['units'])==len(rows)
    (args.stage/CONFIG.name).write_text(revised)


if __name__ == '__main__':
    main()

