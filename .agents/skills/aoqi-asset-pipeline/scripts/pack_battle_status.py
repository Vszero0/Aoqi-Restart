"""Pack the supplied buffer_res.swf's nested status timelines, preserving registration."""
import argparse
from pathlib import Path
import subprocess
import tempfile

from PIL import Image

from pack_battle_callouts import FFDEC, RAW, ROOT, extract
from pack_battle_timeline import Atlas, JAVA
from pack_units import parse_swf

SWF = RAW / 'buffer_res.swf'
DEST = ROOT / 'ExternalData/packs/base/vfx/common'
# FFDec renders the union of all timeline bounds. Its centre is NOT the AS3 origin.
BOUNDS = """
import com.jpexs.decompiler.flash.SWF;
import com.jpexs.decompiler.flash.tags.DefineSpriteTag;
import java.io.FileInputStream;
class Bounds {
    public static void main(String[] args) throws Exception {
        try (var input = new FileInputStream(args[0])) {
            var swf = new SWF(input, false);
            for (int i = 1; i < args.length; i++) {
                var rect = ((DefineSpriteTag)swf.getCharacter(Integer.parseInt(args[i]))).getRect();
                System.out.println(args[i] + " " + rect.Xmin + " " + rect.Ymin);
            }
        }
    }
}
"""


def timelines():
    sprites, symbols = parse_swf(SWF)
    clips = {}
    for cid, symbol in symbols.items():
        name = symbol.split('.')[-1]
        if name.startswith('BuffEffec'):
            # getEffectMovie: the six parent frames SELECT children, they never play in sequence.
            count, placements = sprites[cid]
            assert count == 6 and [f for f, _ in placements] == list(range(1, 7))
            for frame, child in placements:
                clips[f'{name}_{frame}'] = child
        elif name.startswith(('SpecialBuff', 'BuffHarm')) or name == 'ProBuff0':
            clips[name] = cid
    assert all(f'BuffEffec{i}_{f}' in clips for i in range(22) for f in range(1, 7))
    return clips, sprites


def pack(java, tmp, dest):
    clips, sprites = timelines()
    ids = sorted(set(clips.values()))
    source = tmp / 'Bounds.java'
    source.write_text(BOUNDS)
    result = subprocess.check_output([java, '-Dapple.awt.UIElement=true', '-cp',
        str(FFDEC.parent / 'lib/*'), str(source), str(SWF), *map(str, ids)], text=True)
    origins = {cid: (-x / 10, -y / 10) for cid, x, y in
               (map(int, row.split()) for row in result.splitlines())}
    folders = extract(java, tmp, 'buffer_res', 'sprite', ids)
    # The complete 2x timeline exceeds one 4096 sheet. Separate by selector direction.
    up, down = Atlas(), Atlas()
    for key, cid in sorted(clips.items()):
        atlas = down if key.startswith('BuffEffec') and int(key[-1]) > 3 else up
        folder, = [p for p in folders.glob('DefineSprite_*') if int(p.name.split('_')[1]) == cid]
        frames = []
        for frame in range(1, sprites[cid][0] + 1):
            with Image.open(folder / f'{frame}.png') as image:
                frames.append(image.convert('RGBA'))
        atlas.add(key, frames, feet=False)
        x, y = origins[cid]
        w, h = frames[0].size
        for entry in atlas.clips[key]['frames']:
            cut = atlas.images[entry['rect']]['im']
            px, py = entry['pivot']
            entry['pivot'] = [round(px + (x-w/2)/cut.width, 5), round(py + (h/2-y)/cut.height, 5)]
    dest.mkdir(exist_ok=True, parents=True)
    up.save(dest, 'battle_status_up')
    down.save(dest, 'battle_status_down')
    print(len(clips), 'clips,', sum(c['frameCount'] for a in (up, down) for c in a.clips.values()),
          'frames,', len(up.images) + len(down.images), 'distinct rectangles')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--java', default=JAVA[0], help='JDK 17+ java executable')
    parser.add_argument('--dest', type=Path, default=DEST)
    args = parser.parse_args()
    with tempfile.TemporaryDirectory() as tmp:
        pack(args.java, Path(tmp), args.dest)
