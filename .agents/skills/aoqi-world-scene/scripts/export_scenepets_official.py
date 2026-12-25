# -*- coding: utf-8 -*-
"""Official Flash Scene Walking Pet Exporter (skin/a{id+20000:06d}.swf + play_res.swf Shadow).

Fetches official 12-frame 4-direction scene walking pet SWFs from Baitian Flash CDN,
parses Sprite 25's true (y, x) grid and each wrapper sprite's exact Flash (ox, oy)
registration offsets, exports clamped-[0,1]-pivot 12-frame strips to:
  ExternalData/packs/base/ui/wildpet/scene_pets/scenepet_<id>.png
merges entries into:
  ExternalData/packs/base/ui/wildpet/scenepets_manifest.json
ensures official_pet_shadow.png (mmo.play_res.Shadow @ 2x MSAA) is present, and renders
1 compact QA contact sheet composited over official_pet_shadow.png!

Usage:
  python .agents/skills/aoqi-world-scene/scripts/export_scenepets_official.py --ids 10,25,28,119,137
"""
import argparse
import json
import math
import struct
import subprocess
import zlib
import xml.etree.ElementTree as ET
from pathlib import Path

import requests
import urllib3
from PIL import Image, ImageDraw

urllib3.disable_warnings()

UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120.0.0.0 Safari/537.36"
FLASH_REF = "https://aoqi.100bt.com/play/play.html"


def make_session():
    s = requests.Session()
    s.trust_env = False
    s.proxies = {}
    s.headers.update({"User-Agent": UA, "Referer": FLASH_REF})
    return s


def download_swf(sess, url, dst):
    if dst.is_file() and dst.stat().st_size > 128:
        return True
    dst.parent.mkdir(parents=True, exist_ok=True)
    r = sess.get(url, timeout=30, verify=False)
    if r.status_code != 200 or r.content[:3] not in (b"FWS", b"CWS", b"ZWS"):
        print(f"  WARN download failed ({r.status_code}): {url}")
        return False
    dst.write_bytes(r.content)
    return True


def ensure_official_shadow(sess, repo, ffdec, out_wp, work):
    out_shadow = out_wp / "official_pet_shadow.png"
    if out_shadow.is_file():
        return out_shadow
    raw_swf = repo / "LocalAssets/raw/aoqi-flash/ui_core/play_res.swf"
    if not download_swf(sess, "https://aoqi.100bt.com/play/play_res.swf", raw_swf):
        return None
    raw = raw_swf.read_bytes()
    body = zlib.decompress(raw[8:]) if raw[:3] == b"CWS" else raw[8:]
    nbits = body[0] >> 3
    pos = ((5 + 4 * nbits + 7) // 8) + 4
    shadow_cid = None
    while pos + 2 <= len(body):
        tc = struct.unpack_from("<H", body, pos)[0]; pos += 2
        tag = tc >> 6; ln = tc & 0x3F
        if ln == 0x3F:
            ln = struct.unpack_from("<I", body, pos)[0]; pos += 4
        data = body[pos:pos + ln]; pos += ln
        if tag == 0:
            break
        if tag == 76:
            cnt = struct.unpack_from("<H", data, 0)[0]; p = 2
            for _ in range(cnt):
                cid = struct.unpack_from("<H", data, p)[0]; p += 2
                end = data.index(0, p)
                name = data[p:end].decode("utf-8", errors="replace")
                p = end + 1
                if "Shadow" in name:
                    shadow_cid = cid
    if shadow_cid is None:
        return None
    exp_dir = work / "play_res_shadow_2x"
    exp_dir.mkdir(parents=True, exist_ok=True)
    subprocess.run([
        "java", "-Xmx512m", "-jar", str(ffdec),
        "-config", "useMsaaForExport=true,msaaGridForExport=4",
        "-zoom", "2", "-selectid", str(shadow_cid),
        "-format", "sprite:png", "-export", "sprite", str(exp_dir), str(raw_swf)
    ], check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    pngs = sorted(exp_dir.rglob("*.png"))
    if not pngs:
        return None
    out_wp.mkdir(parents=True, exist_ok=True)
    Image.open(pngs[0]).convert("RGBA").save(out_shadow, optimize=True)
    print(f"Exported official_pet_shadow.png -> {out_shadow}")
    return out_shadow


def lookup_pet_names(repo):
    pdict_p = repo / "LocalAssets/raw/aoqi-h5/petdictionarydata.json"
    if not pdict_p.is_file():
        return {}
    data = json.loads(pdict_p.read_text(encoding="utf-8"))
    if isinstance(data, dict) and "data" in data:
        data = data["data"]
    return {int(k): v[1] for k, v in data.items() if str(k).isdigit() and isinstance(v, list) and len(v) > 1}


def main():
    parser = argparse.ArgumentParser(description="Export official 12-frame Flash scene walking pets")
    parser.add_argument("--ids", required=True, help="Comma-separated official pet IDs (e.g. 10,25,28,119,137)")
    args = parser.parse_args()

    pids = [int(x.strip()) for x in args.ids.split(",") if x.strip()]
    repo = Path(__file__).resolve().parents[4]
    ffdec = repo / "LocalAssets/tools/ffdec/ffdec.jar"
    raw_sp = repo / "LocalAssets/raw/aoqi-flash/scene_pets"
    work = repo / "LocalAssets/work/scene_pets_export"
    out_wp = repo / "ExternalData/packs/base/ui/wildpet"
    out_pets = out_wp / "scene_pets"
    out_pets.mkdir(parents=True, exist_ok=True)
    work.mkdir(parents=True, exist_ok=True)

    sess = make_session()
    names = lookup_pet_names(repo)
    shadow_p = ensure_official_shadow(sess, repo, ffdec, out_wp, work)
    shadow_2x = Image.open(shadow_p).convert("RGBA") if shadow_p else None

    man_p = out_wp / "scenepets_manifest.json"
    manifest = json.loads(man_p.read_text(encoding="utf-8")) if man_p.is_file() else {
        "shadowAsset": "official_pet_shadow.png",
        "walkFps": 8.0,
        "idleFps": 3.0,
        "pets": {}
    }

    qa_rows = []
    for pid in pids:
        name = names.get(pid, f"Pet{pid}")
        code = f"a{pid + 20000:06d}"
        swf_p = raw_sp / f"{code}_pet{pid}.swf"
        if not download_swf(sess, f"https://aoqi.100bt.com/play/skin/{code}.swf", swf_p):
            continue

        xml_p = work / f"{code}_pet{pid}.xml"
        subprocess.run(["java", "-jar", str(ffdec), "-swf2xml", str(swf_p), str(xml_p)],
                       check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        img_dir = work / f"imgs_{pid}"
        img_dir.mkdir(parents=True, exist_ok=True)
        subprocess.run(["java", "-jar", str(ffdec), "-export", "image", str(img_dir), str(swf_p)],
                       check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE)

        rt = ET.parse(xml_p).getroot()
        ch_to_idx = {}
        for it in rt.iter("item"):
            if it.attrib.get("type") == "SymbolClassTag":
                for tg, nm in zip(it.findall("./tags/item"), it.findall("./names/item")):
                    if nm.text and "_C_0_" in nm.text:
                        ch_to_idx[int(tg.text)] = int(nm.text.split("_C_0_")[1])

        idx_to_offset = {}
        wrapper_to_idx = {}
        children25 = []
        for it in rt.iter("item"):
            if it.attrib.get("type") == "DefineSpriteTag":
                sid = int(it.attrib.get("spriteId"))
                places = [s for s in it.findall("./subTags/item") if s.attrib.get("type") in ("PlaceObject2Tag", "PlaceObject3Tag")]
                if len(places) >= 12:
                    for p in places:
                        m = p.find("matrix")
                        tx = int(m.attrib.get("translateX", 0)) / 20.0 if m is not None else 0.0
                        ty = int(m.attrib.get("translateY", 0)) / 20.0 if m is not None else 0.0
                        children25.append((round(ty), round(tx), int(p.attrib.get("characterId"))))
                elif len(places) == 1:
                    p = places[0]
                    ch = int(p.attrib.get("characterId"))
                    if ch in ch_to_idx:
                        m = p.find("matrix")
                        ox = int(m.attrib.get("translateX", 0)) / 20.0 if m is not None else 0.0
                        oy = int(m.attrib.get("translateY", 0)) / 20.0 if m is not None else 0.0
                        fidx = ch_to_idx[ch]
                        idx_to_offset[fidx] = (ox, oy)
                        wrapper_to_idx[sid] = fidx

        children25.sort()
        rows = {}
        for ry, rx, wsid in children25:
            if wsid in wrapper_to_idx:
                rows.setdefault(ry, []).append(wrapper_to_idx[wsid])
        row_keys = sorted(rows.keys())
        front_row = rows[row_keys[0]]
        back_row = rows[row_keys[1]]
        front_walk, front_idle = front_row[:4], front_row[4:6]
        back_walk, back_idle = back_row[:4], back_row[4:6]

        ch_to_img = {}
        for png in img_dir.rglob("*.png"):
            stem = png.stem.split("_")[0]
            if stem.isdigit():
                ch_to_img[int(stem)] = Image.open(png).convert("RGBA")
        idx_to_img = {fidx: ch_to_img[ch] for ch, fidx in ch_to_idx.items() if ch in ch_to_img}

        min_x = min(idx_to_offset[i][0] for i in range(12))
        min_y = min(idx_to_offset[i][1] for i in range(12))
        max_x = max(idx_to_offset[i][0] + idx_to_img[i].width for i in range(12))
        max_y = max(idx_to_offset[i][1] + idx_to_img[i].height for i in range(12))

        x0, y0 = min(math.floor(min_x) - 1, -1), min(math.floor(min_y) - 1, -1)
        x1, y1 = max(math.ceil(max_x) + 1, 1), max(math.ceil(max_y) + 1, 1)
        cell_w, cell_h = x1 - x0, y1 - y0
        origin_x, origin_y = -x0, -y0
        pivot_x = round(origin_x / float(cell_w), 5)
        pivot_y = round((cell_h - origin_y) / float(cell_h), 5)

        strip = Image.new("RGBA", (cell_w * 12, cell_h), (0, 0, 0, 0))
        for i in range(12):
            ox, oy = idx_to_offset[i]
            strip.alpha_composite(idx_to_img[i], (i * cell_w + int(round(ox - x0)), int(round(oy - y0))))

        out_fn = f"scenepet_{pid}.png"
        strip.save(out_pets / out_fn, optimize=True)
        manifest["pets"][str(pid)] = {
            "unitId": pid,
            "name": name,
            "file": f"scene_pets/{out_fn}",
            "frameCount": 12,
            "cellW": cell_w,
            "cellH": cell_h,
            "pivotX": pivot_x,
            "pivotY": pivot_y,
            "frontWalkFrames": front_walk,
            "backWalkFrames": back_walk,
            "frontIdleFrames": front_idle,
            "backIdleFrames": back_idle,
        }
        qa_rows.append((pid, strip, cell_w, cell_h, origin_x, origin_y, front_idle, front_walk))
        print(f"Exported #{pid:3d} ({name}): cell={cell_w}x{cell_h} pivot=({pivot_x},{pivot_y}) fWalk={front_walk} fIdle={front_idle}")

    man_p.write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")

    if qa_rows:
        qa = Image.new("RGBA", (620, 40 + 108 * len(qa_rows)), (245, 232, 132, 255))
        draw = ImageDraw.Draw(qa)
        draw.text((8, 6), "2x Official ScenePet + Shadow QA: Idle(I0,I1) + Walk(W0..W3)", fill=(30, 30, 30, 255))
        for r_i, (pid, strip, cw, ch, ox, oy, f_idle, f_walk) in enumerate(qa_rows):
            by = 96 + r_i * 108
            draw.text((6, by - 30), f"#{pid}", fill=(30, 30, 30, 255))
            for ci, (fi, lbl) in enumerate([(f_idle[0], "I0"), (f_idle[1], "I1"), (f_walk[0], "W0"), (f_walk[1], "W1"), (f_walk[2], "W2"), (f_walk[3], "W3")]):
                cx = 86 + ci * 92
                if shadow_2x:
                    qa.alpha_composite(shadow_2x, (cx + 4 - shadow_2x.width // 2, by - shadow_2x.height // 2))
                cell2x = strip.crop((fi * cw, 0, (fi + 1) * cw, ch)).resize((cw * 2, ch * 2), Image.BILINEAR)
                qa.alpha_composite(cell2x, (cx - ox * 2, by - oy * 2))
                draw.text((cx - 8, by + 16), lbl, fill=(40, 40, 40, 255))
        qa_out = work / "qa_scenepets_official.png"
        qa.save(qa_out, optimize=True)
        print(f"Saved QA sheet: {qa_out}")


if __name__ == "__main__":
    main()
