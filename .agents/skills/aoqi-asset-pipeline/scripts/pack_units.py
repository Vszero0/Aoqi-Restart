# -*- coding: utf-8 -*-
"""Parameterized 2x MSAA Unit Pack Builder for Aoqi-Restart.

Fetches official Flash SWFs (action, effect_normal, effect_super, peticon) and H5 static/fang
PNGs for any list of official pet IDs, exports at 2x HD with MSAA (useMsaaForExport=true,
msaaGridForExport=4), packs battle assets and the Flash LARGE bag/warehouse timeline into:
  ExternalData/packs/base/units/<unitId>/
and updates LocalAssets/id-map.json without touching other units or configs.

Usage:
  python .agents/skills/aoqi-asset-pipeline/scripts/pack_units.py --ids 10,11,12
  python .agents/skills/aoqi-asset-pipeline/scripts/pack_units.py --ids 1001:496
    (format <unitId>:<officialPetId> when project unitId differs from officialPetId)
  python .agents/skills/aoqi-asset-pipeline/scripts/pack_units.py --large-only --ids 598,599
"""
import argparse
import json
import os
import struct
import subprocess
import sys
import tempfile
import zlib
from pathlib import Path

from PIL import Image

PAD = 2
UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120.0.0.0 Safari/537.36"
FLASH_REF = "https://aoqi.100bt.com/play/play.html"
H5_REF = "https://aoqi.100bt.com/h5/"


def make_session():
    import requests
    import urllib3
    urllib3.disable_warnings()
    s = requests.Session()
    s.trust_env = False
    s.proxies = {}
    return s


def round_up4(v):
    return max(4, ((v + 3) // 4) * 4)


def download_if_missing(sess, url, dst, referer, expect_swf=False):
    if os.path.exists(dst) and os.path.getsize(dst) > 128:
        return True
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    r = sess.get(url, headers={"User-Agent": UA, "Referer": referer}, timeout=30, verify=False)
    if r.status_code != 200 or len(r.content) < 128:
        print(f"  WARN download failed ({r.status_code}): {url}", flush=True)
        return False
    if expect_swf and r.content[:3] not in (b"FWS", b"CWS", b"ZWS"):
        print(f"  WARN non-SWF response: {url}", flush=True)
        return False
    with open(dst, "wb") as f:
        f.write(r.content)
    return True


def parse_swf(path):
    with open(path, "rb") as f:
        raw = f.read()
    body = zlib.decompress(raw[8:]) if raw[:3] == b"CWS" else raw[8:]
    nbits = body[0] >> 3
    pos = ((5 + 4 * nbits + 7) // 8) + 4
    sprites, syms = {}, {}
    while pos + 2 <= len(body):
        tc = struct.unpack_from("<H", body, pos)[0]; pos += 2
        tag = tc >> 6; ln = tc & 0x3F
        if ln == 0x3F:
            ln = struct.unpack_from("<I", body, pos)[0]; pos += 4
        data = body[pos:pos + ln]; pos += ln
        if tag == 0:
            break
        if tag == 39:
            cid, fcnt = struct.unpack_from("<HH", data, 0)
            p = 4; fidx = 1; placed = []
            while p + 2 <= len(data):
                itc = struct.unpack_from("<H", data, p)[0]; p += 2
                itag = itc >> 6; iln = itc & 0x3F
                if iln == 0x3F:
                    iln = struct.unpack_from("<I", data, p)[0]; p += 4
                idata = data[p:p + iln]; p += iln
                if itag == 0:
                    break
                if itag == 1:
                    fidx += 1
                elif itag in (26, 70):
                    if idata[0] & 2:
                        placed.append((fidx, struct.unpack_from("<H", idata, 3)[0]))
            sprites[cid] = (fcnt, placed)
        elif tag == 76:
            cnt = struct.unpack_from("<H", data, 0)[0]; p = 2
            for _ in range(cnt):
                cid = struct.unpack_from("<H", data, p)[0]; p += 2
                end = data.index(0, p)
                syms[cid] = data[p:end].decode("utf-8", errors="replace")
                p = end + 1
    return sprites, syms


def ffdec_export(ffdec, swf_path, out_dir, select_ids=None, zoom=2):
    os.makedirs(out_dir, exist_ok=True)
    cmd = [
        "java",
        # Keep parallel FFDec exports out of the macOS Dock.
        *(["-Dapple.awt.UIElement=true", "-Dapple.awt.BackgroundOnly=true"] if sys.platform == "darwin" else []),
        "-Xmx1024m", "-jar", str(ffdec),
        "-config", "useMsaaForExport=true,msaaGridForExport=4",
        "-zoom", str(zoom), "-format", "sprite:png",
    ]
    if select_ids:
        cmd += ["-selectid", ",".join(str(x) for x in select_ids)]
    cmd += ["-export", "sprite", out_dir, swf_path]
    res = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=180)
    if res.returncode != 0:
        raise RuntimeError(f"FFDec failed on {swf_path}: {res.stderr[:400]}")


def find_sprite_dir(parent, cid):
    if not parent or not os.path.isdir(parent) or cid is None:
        return None
    prefix = f"DefineSprite_{cid}"
    for name in os.listdir(parent):
        if name == prefix or name.startswith(prefix + "_"):
            full = os.path.join(parent, name)
            if os.path.isdir(full):
                return full
    return None


def list_numbered_pngs(folder):
    if not folder or not os.path.isdir(folder):
        return []
    pngs = [f for f in os.listdir(folder) if f.endswith(".png") and f[:-4].isdigit()]
    pngs.sort(key=lambda x: int(x[:-4]))
    return [os.path.join(folder, f) for f in pngs]


def tight_bbox_rgba(im, alpha_threshold=1):
    alpha = im.getchannel("A")
    if alpha_threshold > 1:
        alpha = alpha.point(lambda a: 255 if a >= alpha_threshold else 0)
    bb = alpha.getbbox()
    return bb if bb is not None else (0, 0, min(4, im.width), min(4, im.height))


def prepare_sequence_frames(src_pngs, base_fps=24, max_side=384, subsample_above=20):
    raw_imgs = [Image.open(p).convert("RGBA") for p in src_pngs]
    imgs = [im for im in raw_imgs if im.getbbox() is not None] or [raw_imgs[0]]
    if len(imgs) > subsample_above:
        imgs = imgs[::2]
        fps = max(10, base_fps // 2)
    else:
        fps = min(18, base_fps)

    w0, h0 = imgs[0].size
    x0, y0, x1, y1 = w0, h0, 0, 0
    for im in imgs:
        bb = im.getbbox()
        if bb:
            x0 = min(x0, bb[0]); y0 = min(y0, bb[1])
            x1 = max(x1, bb[2]); y1 = max(y1, bb[3])
    if x1 <= x0 or y1 <= y0:
        x0, y0, x1, y1 = 0, 0, w0, h0
    else:
        x0, y0 = max(0, x0 - 2), max(0, y0 - 2)
        x1, y1 = min(w0, x1 + 2), min(h0, y1 + 2)

    cw, ch = x1 - x0, y1 - y0
    scale = min(1.0, max_side / float(max(cw, ch)))
    tw, th = max(4, int(round(cw * scale))), max(4, int(round(ch * scale)))

    out = []
    for im in imgs:
        cropped = im.crop((x0, y0, x1, y1))
        if scale < 1.0:
            cropped = cropped.resize((tw, th), Image.LANCZOS)
        out.append(cropped)
    return out, fps


def pack_rects(items):
    indexed = sorted(enumerate(items), key=lambda pair: (-pair[1]["im"].height, -pair[1]["im"].width))
    best = None
    for try_w in (512, 1024, 1536, 2048, 3072, 4096):
        if any(it["im"].width + PAD * 2 > try_w for _, it in indexed):
            continue
        x = PAD; y = PAD; shelf_h = 0; pos = {}; ok = True
        for orig_i, it in indexed:
            w, h = it["im"].size
            if x + w + PAD > try_w:
                x = PAD; y += shelf_h + PAD; shelf_h = 0
            if y + h + PAD > 4096:
                ok = False; break
            pos[orig_i] = (x, y, w, h)
            x += w + PAD
            shelf_h = max(shelf_h, h)
        if not ok:
            continue
        used_w = max(px + pw + PAD for px, py, pw, ph in pos.values())
        used_h = y + shelf_h + PAD
        aw, ah = round_up4(used_w), round_up4(used_h)
        if best is None or aw * ah < best[0]:
            best = (aw * ah, aw, ah, pos)
    if best is None:
        raise RuntimeError("Atlas exceeded 4096x4096")
    _, aw, ah, pos = best
    atlas = Image.new("RGBA", (aw, ah), (0, 0, 0, 0))
    for orig_i, (px, py, pw, ph) in pos.items():
        atlas.paste(items[orig_i]["im"], (px, py))
    return atlas, pos


def pack_clip_dict(clip_entries, out_png, out_json, anchor_mode="feet"):
    pack_items, clips_meta = [], {}
    for cname, frame_imgs, ev in clip_entries:
        sw, sh = frame_imgs[0].size
        bb0 = tight_bbox_rgba(frame_imgs[0], alpha_threshold=32)
        ref_bottom_u, ref_top_u = sh - bb0[3], sh - bb0[1]
        ref_h = max(1, ref_top_u - ref_bottom_u)
        anchor_x = (bb0[0] + bb0[2]) * 0.5 if anchor_mode == "feet" else sw * 0.5
        anchor_y_u = float(ref_bottom_u) if anchor_mode == "feet" else sh * 0.5

        indices = []
        for im in frame_imgs:
            x0, y0, x1, y1 = tight_bbox_rgba(im, alpha_threshold=1)
            cropped = im.crop((x0, y0, x1, y1))
            cw, ch = cropped.size
            trim_y_u = sh - y1
            indices.append(len(pack_items))
            pack_items.append({
                "im": cropped,
                "pivot": [round((anchor_x - x0) / float(cw), 5), round((anchor_y_u - trim_y_u) / float(ch), 5)],
            })
        clips_meta[cname] = {
            "fps": ev["fps"],
            "frameCount": len(frame_imgs),
            "superCutinFrame": ev.get("superCutinFrame"),
            "sfxFrame": ev.get("sfxFrame"),
            "hitFrame": ev.get("hitFrame"),
            "extraHitFrames": ev.get("extraHitFrames", []),
            "sourceSize": [sw, sh],
            "refHeight": ref_h,
            "itemIndices": indices,
        }

    return write_atlas(pack_items, clips_meta, out_png, out_json)


def write_atlas(pack_items, clips_meta, out_png, out_json):
    atlas_img, pos = pack_rects(pack_items)
    aw, ah = atlas_img.size
    out_clips = {}
    for cname, cm in clips_meta.items():
        frames_out = []
        for ii in cm["itemIndices"]:
            px, py, pw, ph = pos[ii]
            frames_out.append({"rect": [px, ah - (py + ph), pw, ph], "pivot": pack_items[ii]["pivot"]})
        out_clips[cname] = {k: cm[k] for k in ("fps", "frameCount", "superCutinFrame", "sfxFrame", "hitFrame", "extraHitFrames", "sourceSize", "refHeight")}
        out_clips[cname]["frames"] = frames_out

    os.makedirs(os.path.dirname(out_png), exist_ok=True)
    atlas_img.save(out_png, "PNG", optimize=True)
    with open(out_json, "w", encoding="utf-8") as f:
        json.dump({
            "schemaVersion": 2,
            "image": os.path.basename(out_png),
            "width": aw,
            "height": ah,
            "clips": out_clips,
            "sprites": {},
        }, f, ensure_ascii=False, separators=(",", ":"))
    return aw, ah


def pack_pet_large(ffdec, swf, oid, dest):
    sprites, symbols = parse_swf(swf)
    cid = next((c for c, name in symbols.items() if name.endswith(f"peticon{oid}_L")), None)
    if cid is None or sprites[cid][0] < 2:
        raise ValueError(f"No animated Flash LARGE timeline in {swf}")
    with tempfile.TemporaryDirectory() as tmp:
        ffdec_export(ffdec, swf, tmp, select_ids=[cid], zoom=2)
        paths = list_numbered_pngs(find_sprite_dir(tmp, cid))
        if len(paths) != sprites[cid][0]:
            raise ValueError(f"Incomplete LARGE export for {swf}: {len(paths)}/{sprites[cid][0]}")
        frames = [Image.open(p).convert("RGBA") for p in paths]

    # One crop for the whole loop preserves registration. Keep repeated frames at 25 fps.
    boxes = [im.getbbox() for im in frames]
    if not all(boxes) or len({im.size for im in frames}) != 1:
        raise ValueError(f"Empty or inconsistent LARGE frames for {swf}")
    left, top, right, bottom = zip(*boxes)
    bounds = min(left), min(top), max(right), max(bottom)
    unique, items, indices = {}, [], []
    for im in frames:
        cropped = im.crop(bounds)
        key = cropped.tobytes()
        if key not in unique:
            unique[key] = len(items)
            items.append({"im": cropped, "pivot": [0.5, 0]})
        indices.append(unique[key])
    idle = dict(fps=25, frameCount=len(frames), superCutinFrame=None, sfxFrame=None,
                hitFrame=None, extraHitFrames=[], sourceSize=frames[0].size,
                refHeight=items[0]["im"].height, itemIndices=indices)
    write_atlas(items, {"idle": idle}, dest / "pet_large.png", dest / "pet_large.json")
    print(f"  {dest.name} LARGE: {len(frames)} frames, {len(items)} unique, {items[0]['im'].size}", flush=True)
    return symbols


def save_pad4_png(src_path, dst_path):
    if not src_path or not os.path.exists(src_path):
        return None
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    nw, nh = round_up4(w), round_up4(h)
    if nw != w or nh != h:
        canvas = Image.new("RGBA", (nw, nh), (0, 0, 0, 0))
        canvas.paste(im, ((nw - w) // 2, (nh - h) // 2))
        im = canvas
    os.makedirs(os.path.dirname(dst_path), exist_ok=True)
    im.save(dst_path, "PNG", optimize=True)
    return nw, nh


def load_pet_names(repo):
    p = repo / "LocalAssets/raw/aoqi-h5/petdictionarydata.json"
    if not p.is_file():
        return {}
    data = json.loads(p.read_text(encoding="utf-8"))
    if isinstance(data, dict) and "data" in data:
        data = data["data"]
    return {int(k): v[1] for k, v in data.items() if str(k).isdigit() and isinstance(v, list) and len(v) > 1}


def main():
    parser = argparse.ArgumentParser(description="Pack 2x MSAA unit bundles into ExternalData/packs/base/units/")
    parser.add_argument("--large-only", action="store_true", help="Rebuild only pet_large from local peticon SWFs")
    parser.add_argument("--ids", required=True, help="Comma-separated IDs (e.g. 10,11,12 or 1001:496)")
    args = parser.parse_args()

    pairs = []
    for tok in args.ids.split(","):
        tok = tok.strip()
        if not tok:
            continue
        if ":" in tok:
            u, o = tok.split(":", 1)
            pairs.append((int(u), int(o)))
        else:
            v = int(tok)
            pairs.append((v, v))

    repo = Path(__file__).resolve().parents[4]
    ffdec = repo / "LocalAssets/tools/ffdec/ffdec.jar"
    flash_raw = repo / "LocalAssets/raw/aoqi-flash"
    h5_raw = repo / "LocalAssets/raw/aoqi-h5"
    work_dir = repo / "LocalAssets/work/units_render_2x"
    out_base = repo / "ExternalData/packs/base"
    if args.large_only:
        for uid, oid in pairs:
            pack_pet_large(ffdec, flash_raw / "peticon" / f"peticon{oid}.swf", oid, out_base / "units" / str(uid))
        return
    work_dir.mkdir(parents=True, exist_ok=True)

    sess = make_session()
    names = load_pet_names(repo)
    id_map_path = repo / "LocalAssets/id-map.json"
    id_map = json.loads(id_map_path.read_text(encoding="utf-8")) if id_map_path.is_file() else {"schema": 1, "units": []}
    existing_ids = {int(u["unitId"]) for u in id_map.get("units", [])}

    for uid, oid in pairs:
        name = names.get(oid, f"Pet{oid}")
        pwork = work_dir / f"pet_{oid}"
        pwork.mkdir(parents=True, exist_ok=True)

        n_id, s_id = 100000 + oid, 200000 + oid
        act_swf = str(flash_raw / "action" / f"action{oid}.swf")
        n_swf = str(flash_raw / "effect_normal" / f"effect{n_id}.swf")
        s_swf = str(flash_raw / "effect_super" / f"effect{s_id}.swf")
        ico_swf = str(flash_raw / "peticon" / f"peticon{oid}.swf")

        assert download_if_missing(sess, f"https://aoqi.100bt.com/play/battleaction/action{oid}.swf", act_swf, FLASH_REF, True)
        assert download_if_missing(sess, f"https://aoqi.100bt.com/play/battleeffect/effect{n_id}.swf", n_swf, FLASH_REF, True)
        assert download_if_missing(sess, f"https://aoqi.100bt.com/play/battleeffect/effect{s_id}.swf", s_swf, FLASH_REF, True)
        download_if_missing(sess, f"https://aoqi.100bt.com/play/peticon/peticon{oid}.swf", ico_swf, FLASH_REF, True)

        h5_dir = h5_raw / "pets" / str(oid)
        assert download_if_missing(sess, f"https://aoqi.100bt.com/h5/peticon/static/peticon{oid}.png", str(h5_dir / f"static_{oid}.png"), H5_REF)
        assert download_if_missing(sess, f"https://aoqi.100bt.com/h5/peticon/fang/peticon{oid}.png", str(h5_dir / f"fang_{oid}.png"), H5_REF)
        download_if_missing(sess, f"https://aoqi.100bt.com/h5/peticon/large/peticon{oid}.png", str(h5_dir / f"large_{oid}.png"), H5_REF)

        sp, syms = parse_swf(act_swf)
        act_cid = next((c for c, n in syms.items() if f"Action{oid}" in n), next(c for c, n in syms.items() if "Action" in n))
        f2c = {}
        for fidx, cid in sp[act_cid][1]:
            f2c.setdefault(fidx, cid)
        act_out = str(pwork / "action")
        if not os.path.isdir(act_out) or not os.listdir(act_out):
            ffdec_export(ffdec, act_swf, act_out, select_ids=sorted(set(f2c.values())), zoom=2)

        f_idle, fps_idle = prepare_sequence_frames(list_numbered_pngs(find_sprite_dir(act_out, f2c.get(1))), max_side=360, subsample_above=16)
        f_hurt, fps_hurt = prepare_sequence_frames(list_numbered_pngs(find_sprite_dir(act_out, f2c.get(2, f2c.get(1)))), max_side=360, subsample_above=16)
        f_norm, fps_norm = prepare_sequence_frames(list_numbered_pngs(find_sprite_dir(act_out, f2c.get(3, f2c.get(1)))), max_side=384, subsample_above=20)
        f_sup, fps_sup = prepare_sequence_frames(list_numbered_pngs(find_sprite_dir(act_out, f2c.get(4, f2c.get(3, f2c.get(1))))), max_side=400, subsample_above=20)

        hit_n = min(len(f_norm) - 1, max(0, int(len(f_norm) * 0.55)))
        hit_s = min(len(f_sup) - 1, max(0, int(len(f_sup) * 0.62)))
        dst_u = out_base / "units" / str(uid)
        aw, ah = pack_clip_dict([
            ("idle", f_idle, {"fps": fps_idle}),
            ("hurt", f_hurt, {"fps": fps_hurt}),
            ("normal", f_norm, {"fps": fps_norm, "sfxFrame": max(0, hit_n - 2), "hitFrame": hit_n}),
            ("super", f_sup, {"fps": fps_sup, "superCutinFrame": min(len(f_sup) - 1, 1), "sfxFrame": max(0, hit_s - 2), "hitFrame": hit_s}),
        ], str(dst_u / "actions_atlas.png"), str(dst_u / "actions_atlas.json"), anchor_mode="feet")

        _, n_syms = parse_swf(n_swf)
        nfx_cid = next((c for c, n in n_syms.items() if f"Effect{n_id}" in n), next(c for c, n in n_syms.items() if "Effect" in n and "Name" not in n))
        nfx_out = str(pwork / "nfx")
        if not os.path.isdir(nfx_out) or not os.listdir(nfx_out):
            ffdec_export(ffdec, n_swf, nfx_out, select_ids=[nfx_cid], zoom=2)

        _, s_syms = parse_swf(s_swf)
        sfx_cid = next((c for c, n in s_syms.items() if f"Effect{s_id}" in n), next(c for c, n in s_syms.items() if "Effect" in n and "Name" not in n))
        sname_cid = next((c for c, n in s_syms.items() if f"EffectName{s_id}" in n or "EffectName" in n), None)
        sfx_out = str(pwork / "sfx")
        if not os.path.isdir(sfx_out) or not os.listdir(sfx_out):
            ffdec_export(ffdec, s_swf, sfx_out, select_ids=[x for x in (sfx_cid, sname_cid) if x is not None], zoom=2)

        f_nfx, fps_nfx = prepare_sequence_frames(list_numbered_pngs(find_sprite_dir(nfx_out, nfx_cid)), max_side=420, subsample_above=16)
        f_sfx, fps_sfx = prepare_sequence_frames(list_numbered_pngs(find_sprite_dir(sfx_out, sfx_cid)), max_side=480, subsample_above=18)
        vw, vh = pack_clip_dict([("normal", f_nfx, {"fps": fps_nfx}), ("super", f_sfx, {"fps": fps_sfx})],
                                str(dst_u / "vfx_atlas.png"), str(dst_u / "vfx_atlas.json"), anchor_mode="center")

        p_sz = save_pad4_png(str(h5_dir / f"static_{oid}.png"), str(dst_u / "portrait.png"))
        # Flash-first HD vector avatar: export peticon{oid}_A at 3x MSAA (~180x180) instead of blurry 60x60 H5 fang PNG!
        a_sz = None
        if os.path.exists(ico_swf):
            ico_syms = pack_pet_large(ffdec, ico_swf, oid, dst_u)
            av_cid = next((c for c, n in ico_syms.items() if n.endswith("_A")), None)
            if av_cid is not None:
                av_out = str(pwork / "peticon_avatar_3x")
                if not os.path.isdir(av_out) or not os.listdir(av_out):
                    ffdec_export(ffdec, ico_swf, av_out, select_ids=[av_cid], zoom=3)
                av_pngs = list_numbered_pngs(find_sprite_dir(av_out, av_cid))
                if av_pngs:
                    av_im = Image.open(av_pngs[0]).convert("RGBA")
                    bb = av_im.getbbox()
                    if bb:
                        av_im = av_im.crop(bb)
                    os.makedirs(str(dst_u), exist_ok=True)
                    av_im.save(str(dst_u / "avatar.png"), "PNG", optimize=True)
                    a_sz = av_im.size
        if a_sz is None:
            a_sz = save_pad4_png(str(h5_dir / f"fang_{oid}.png"), str(dst_u / "avatar.png"))
        sname_pngs = list_numbered_pngs(find_sprite_dir(sfx_out, sname_cid)) if sname_cid else []
        s_sz = save_pad4_png(sname_pngs[0], str(dst_u / "super_name.png")) if sname_pngs else None

        if uid not in existing_ids:
            id_map.setdefault("units", []).append({"unitId": uid, "officialPetId": oid, "name": name})
            existing_ids.add(uid)
        print(f"Packed unit #{uid} (official #{oid} {name}): actions={aw}x{ah} vfx={vw}x{vh} portrait={p_sz} avatar={a_sz} super_name={s_sz}", flush=True)

    id_map["units"].sort(key=lambda u: int(u["unitId"]))
    id_map_path.write_text(json.dumps(id_map, ensure_ascii=False, indent=2), encoding="utf-8")
    print("DONE!")


if __name__ == "__main__":
    main()
