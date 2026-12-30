#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Challenge System Hub data generator & SWF preview baker for Aoqi-Restart.

Scans curated official Flash challenge/minigame SWFs under:
  - LocalAssets/raw/aoqi-flash/challenges/{five_kings,boss_system,classic_pets,minigames}/
  - LocalAssets/raw/aoqi-flash/ui_panels/*kingroad*.swf
Parses real official stage definitions, enemy formations, Boss configs, and minigame
catalogs directly from local decompiled AS3 & config_config.swf XMLs, bakes crisp
incremental PNG previews into LocalAssets/asset_hub/thumbs/challenges/, and emits
LocalAssets/asset_hub/data/challenge_index.js for challenge_hub.html.
"""
from __future__ import annotations

import argparse
import concurrent.futures
import json
import os
import re
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET
from collections import Counter
from datetime import datetime
from pathlib import Path
from typing import Dict, List, Optional, Set, Tuple

from PIL import Image, ImageDraw

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import audit_local_assets as audit  # noqa: E402

FORMATION_NAMES = {
    1: "格挡阵",
    2: "物攻阵",
    3: "物防阵",
    4: "超攻阵",
    5: "闪避阵",
    6: "暴击阵",
    7: "命中阵",
    8: "魔攻阵",
    9: "超级阵",
    10: "英雄阵",
}

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp", ".gif"}


def rel_from_hub(target: Path, hub_dir: Path) -> str:
    return os.path.relpath(target, hub_dir).replace("\\", "/")


def rel_from_repo(target: Path, repo: Path) -> str:
    try:
        return target.resolve().relative_to(repo.resolve()).as_posix()
    except Exception:
        return target.as_posix()


def image_size(path: Path) -> Tuple[int, int]:
    try:
        with Image.open(path) as im:
            return im.size
    except Exception:
        return (0, 0)


def file_kb(path: Path) -> float:
    try:
        return round(path.stat().st_size / 1024.0, 1)
    except Exception:
        return 0.0


def is_meaningful_frame(im: Image.Image) -> bool:
    rgba = im.convert("RGBA")
    w, h = rgba.size
    if w < 24 or h < 24:
        return False
    small = rgba.resize((min(w, 96), min(h, 96)), Image.BILINEAR)
    pixels = list(small.getdata())
    non_trans = [p for p in pixels if p[3] > 16]
    if len(non_trans) / max(1, len(pixels)) < 0.01:
        return False
    buckets = Counter((p[0] // 16, p[1] // 16, p[2] // 16) for p in non_trans)
    if buckets.most_common(1)[0][1] / len(non_trans) > 0.985:
        return False
    return True


def fit_preview(im: Image.Image, max_w: int = 720, max_h: int = 440, crop_alpha: bool = True) -> Image.Image:
    rgba = im.convert("RGBA")
    if crop_alpha:
        bbox = rgba.getbbox()
        if bbox and (bbox[2] - bbox[0]) >= 16 and (bbox[3] - bbox[1]) >= 16:
            rgba = rgba.crop(bbox)
    rgba.thumbnail((max_w, max_h), Image.LANCZOS)
    return rgba


def make_collage(images: List[Image.Image], max_w: int = 640, max_h: int = 400) -> Image.Image:
    canvas = Image.new("RGBA", (max_w, max_h), (16, 23, 36, 255))
    draw = ImageDraw.Draw(canvas)
    cw, ch = max_w // 2, max_h // 2
    draw.line([(cw, 0), (cw, max_h)], fill=(45, 58, 82, 255), width=1)
    draw.line([(0, ch), (max_w, ch)], fill=(45, 58, 82, 255), width=1)
    for img, (ox, oy) in zip(images[:4], [(0, 0), (cw, 0), (0, ch), (cw, ch)]):
        tile = fit_preview(img, cw - 12, ch - 12, crop_alpha=True)
        canvas.alpha_composite(tile, (ox + (cw - tile.width) // 2, oy + (ch - tile.height) // 2))
    return canvas


def bake_challenge_swf(swf_path: Path, out_png: Path, ffdec_jar: Path, max_w: int = 720) -> Tuple[bool, str]:
    """Bake a crisp preview PNG for a challenge or minigame SWF.

    Fast & safe 3-tier order:
    1. Main timeline frame 1 (best for games & self-contained stage panels)
    2. Embedded bitmaps / collage (fast ~0.3s even on huge multi-MB SWFs!)
    3. Exported sprites frame 1 (for pure-vector Flash UI *_res.swf panels; skipped if >1.2MB)
    """
    out_png.parent.mkdir(parents=True, exist_ok=True)
    swf_size = swf_path.stat().st_size if swf_path.is_file() else 0
    with tempfile.TemporaryDirectory(prefix="aoqi_chal_", ignore_cleanup_errors=True) as td:
        tmp = Path(td)

        # Tier 1: Main timeline frame 1
        f_dir = tmp / "frame"
        f_dir.mkdir()
        try:
            subprocess.run(
                ["java", "-Xmx512m", "-jar", str(ffdec_jar), "-select", "1", "-export", "frame", str(f_dir), str(swf_path)],
                capture_output=True,
                timeout=18,
            )
        except Exception:
            pass
        for fp in sorted(f_dir.rglob("*.png")):
            try:
                with Image.open(fp) as im:
                    if is_meaningful_frame(im):
                        fit_preview(im, max_w=max_w, max_h=440, crop_alpha=True).save(out_png, "PNG", optimize=True)
                        return True, "frame1"
            except Exception:
                continue

        # Tier 2: Embedded bitmaps (ultra-fast, never hangs on huge sprite-heavy SWFs)
        i_dir = tmp / "image"
        i_dir.mkdir()
        try:
            subprocess.run(
                ["java", "-Xmx512m", "-jar", str(ffdec_jar), "-export", "image", str(i_dir), str(swf_path)],
                capture_output=True,
                timeout=18,
            )
        except Exception:
            pass
        cands = []
        for ip in i_dir.rglob("*"):
            if ip.suffix.lower() not in {".png", ".jpg", ".jpeg"}:
                continue
            w, h = image_size(ip)
            if w >= 32 and h >= 32:
                cands.append((w * h, ip))
        cands.sort(key=lambda x: x[0], reverse=True)
        loaded = []
        for _, ip in cands[:6]:
            try:
                with Image.open(ip) as im:
                    if is_meaningful_frame(im):
                        loaded.append(im.convert("RGBA").copy())
                        if len(loaded) >= 4:
                            break
            except Exception:
                continue
        if loaded:
            if len(loaded) == 1 or (loaded[0].width >= 420 and loaded[0].height >= 240):
                fit_preview(loaded[0], max_w=max_w, max_h=440, crop_alpha=True).save(out_png, "PNG", optimize=True)
                return True, "image_main"
            make_collage(loaded, max_w=min(max_w, 640), max_h=400).save(out_png, "PNG", optimize=True)
            return True, "image_collage"

        # Tier 3: Largest meaningful sprite (only for moderate-size pure-vector panels)
        if swf_size <= 1_200_000:
            s_dir = tmp / "sprite"
            s_dir.mkdir()
            try:
                subprocess.run(
                    ["java", "-Xmx512m", "-jar", str(ffdec_jar), "-select", "1", "-export", "sprite", str(s_dir), str(swf_path)],
                    capture_output=True,
                    timeout=18,
                )
            except Exception:
                pass
            sprite_pngs = sorted(
                [p for p in s_dir.rglob("*.png") if p.is_file()],
                key=lambda p: p.stat().st_size,
                reverse=True,
            )
            best_score = 0
            best_img: Optional[Image.Image] = None
            for sp in sprite_pngs[:24]:
                try:
                    with Image.open(sp) as im:
                        rgba = im.convert("RGBA")
                        bbox = rgba.getbbox()
                        if not bbox:
                            continue
                        bw, bh = bbox[2] - bbox[0], bbox[3] - bbox[1]
                        if bw < 60 or bh < 50:
                            continue
                        area = bw * bh
                        if area > best_score and is_meaningful_frame(rgba):
                            best_score = area
                            best_img = rgba.crop(bbox).copy()
                            if bw >= 700 and bh >= 380:
                                break
                except Exception:
                    continue
            if best_img is not None:
                fit_preview(best_img, max_w=max_w, max_h=440, crop_alpha=False).save(out_png, "PNG", optimize=True)
                return True, "sprite_panel"

    return False, "logic_only"


def build_pet_lookup(repo: Path, local_assets: Path, base_pack: Path, hub_dir: Path) -> Dict[int, dict]:
    """Build pet metadata + best local avatar lookup indexed by officialPetId."""
    h5 = local_assets / "raw" / "aoqi-h5"
    units_dir = base_pack / "units"
    id_map_path = local_assets / "id-map.json"
    official_to_unit: Dict[int, int] = {}
    if id_map_path.is_file():
        try:
            raw_map = json.loads(id_map_path.read_text(encoding="utf-8"))
            if isinstance(raw_map, dict):
                for uid_s, entry in raw_map.items():
                    if str(uid_s).isdigit():
                        uid = int(uid_s)
                        oid = int(entry.get("officialPetId", uid)) if isinstance(entry, dict) else int(entry)
                        official_to_unit[oid] = uid
        except Exception:
            pass
    # Also scan roster configs
    roster = audit.load_project_roster(repo)
    for uid, row in roster.items():
        oid = int(row.get("officialPetId") or uid)
        official_to_unit.setdefault(oid, uid)

    pet_dict = audit.load_h5_pet_dict(local_assets)
    names: Dict[int, str] = {}
    sources: Dict[int, str] = {}
    for _, v in pet_dict.items():
        if isinstance(v, list) and len(v) >= 2:
            try:
                pid = int(v[0])
            except Exception:
                continue
            names[pid] = str(v[1] or "")
            if len(v) > 5 and v[5]:
                sources[pid] = str(v[5])

    active_unit_ids = {int(d.name) for d in units_dir.iterdir() if d.is_dir() and d.name.isdigit()} if units_dir.is_dir() else set()
    raw_actions = set()
    act_dir = local_assets / "raw" / "aoqi-flash" / "action"
    if act_dir.is_dir():
        for f in act_dir.glob("action*.swf"):
            m = re.match(r"action(\d+)$", f.stem.lower())
            if m:
                raw_actions.add(int(m.group(1)))

    h5_pets_dir = h5 / "pets"
    h5_imgs: Dict[int, Path] = {}
    if h5_pets_dir.is_dir():
        for d in h5_pets_dir.iterdir():
            if d.is_dir() and d.name.isdigit():
                imgs = [f for f in sorted(d.iterdir()) if f.is_file() and f.suffix.lower() in IMAGE_EXTS]
                if imgs:
                    chosen = (
                        next((f for f in imgs if "fang" in f.name.lower()), None)
                        or next((f for f in imgs if "static" in f.name.lower()), None)
                        or imgs[0]
                    )
                    h5_imgs[int(d.name)] = chosen

    lookup: Dict[int, dict] = {}
    all_ids = set(names.keys()) | set(h5_imgs.keys()) | active_unit_ids | set(official_to_unit.keys())
    for oid in all_ids:
        uid = official_to_unit.get(oid, oid)
        is_active = (uid in active_unit_ids) or (oid in active_unit_ids)
        udir = units_dir / str(uid) if uid in active_unit_ids else (units_dir / str(oid) if oid in active_unit_ids else None)
        avatar = ""
        if udir is not None:
            for cand in ("avatar.png", "portrait.png"):
                if (udir / cand).is_file():
                    avatar = rel_from_hub(udir / cand, hub_dir)
                    break
        if not avatar and oid in h5_imgs:
            avatar = rel_from_hub(h5_imgs[oid], hub_dir)
        lookup[oid] = {
            "id": oid,
            "unitId": uid if is_active else None,
            "name": names.get(oid, f"精灵#{oid}"),
            "avatar": avatar,
            "status": "active" if is_active else ("raw" if oid in raw_actions else "remote"),
            "source": sources.get(oid, ""),
        }
    return lookup


def parse_ps_slots(ps: str, pets: List[dict]) -> List[dict]:
    """Convert official Aoqi formation string 'a#b#c#d#e#f#g#h#i' (9 slots, 1-indexed) to slot list."""
    parts = [p.strip() for p in ps.split("#")]
    by_id = {int(p["id"]): p for p in pets}
    slots = []
    for idx, tok in enumerate(parts[:9]):
        val = int(tok) if tok.lstrip("-").isdigit() else -1
        if val != -1 and val in by_id:
            p = by_id[val]
            slots.append({
                "slot": idx + 1,  # 1..9 (row = (slot-1)//3, col = (slot-1)%3)
                "petId": int(p["fr"]),
                "name": p["n"],
                "lv": int(p["lv"]),
            })
        elif val > 0:
            # Some configs like NuoYaSuper put petId directly in ps string!
            p = by_id.get(val)
            slots.append({
                "slot": idx + 1,
                "petId": val,
                "name": p["n"] if p else f"#{val}",
                "lv": int(p["lv"]) if p else 100,
            })
    return slots


def parse_as3_formations(local_assets: Path, pet_lookup: Dict[int, dict]) -> Tuple[List[dict], List[dict], List[dict]]:
    """Extract ALL genuine official formations, King's Road guarders, and single-boss XMLs."""
    as3_root = local_assets / "work" / "challenges" / "as3"
    formations: List[dict] = []

    def enrich_slots(slots: List[dict]) -> List[dict]:
        out = []
        for s in slots:
            pid = int(s["petId"])
            info = pet_lookup.get(pid) or (pet_lookup.get(pid - 70000) if pid > 70000 else {}) or {}
            out.append({
                "slot": int(s["slot"]),
                "petId": pid,
                "name": s.get("name") or info.get("name") or f"#{pid}",
                "lv": int(s.get("lv", 100)),
                "avatar": info.get("avatar", ""),
                "status": info.get("status", "remote"),
            })
        return out

    # 1. XiuErTestConfig.as (修尔的考验 · 7 official 5v5 classic teams!)
    xe_path = as3_root / "five_kings/interactext__xiuertest__xiuertest/scripts/mmo/interact/ext/xiuertest/XiuErTestConfig.as"
    if xe_path.is_file():
        txt = xe_path.read_text(encoding="utf-8", errors="replace")
        xe_labels = {
            "0": "修尔的考验 · 格挡阵 (圣骑队+修尔)",
            "1": "修尔的考验 · 物攻阵 (凤凰星辰+修尔)",
            "2": "修尔的考验 · 物防阵 (初代五王全员阵)",
            "3": "修尔的考验 · 超攻阵 (梦之队+修尔)",
            "5": "修尔的考验 · 闪避阵 (神兵队+修尔)",
            "6": "修尔的考验 · 暴击阵 (星神队+修尔)",
            "4": "修尔的考验 · 魔攻阵 (满阶队+修尔)",
        }
        for key, body in re.findall(r'"(\d+)"\s*:\s*\[([^\]]+)\]', txt):
            items = re.findall(r'new XiuErFormationPetInfo\((\d+),(\d+),"([^"]+)",(\d+),(\d+),(\d+)\)', body)
            if not items:
                continue
            fid = int(items[0][0])
            slots = [{"slot": int(pos), "petId": int(pid), "name": nm, "lv": int(lv)} for _, _, nm, pid, lv, pos in items]
            formations.append({
                "id": f"xiuertest_{key}",
                "topicId": "five_xiuer_test",
                "sourceGroup": "修尔的考验 (XiuErTestConfig.as)",
                "sourceFile": "interactext/xiuertest/xiuertest.swf",
                "title": xe_labels.get(key, f"修尔的考验 #{key}"),
                "era": "classic",
                "mode": "5v5_enemy",
                "formationId": fid,
                "formationName": FORMATION_NAMES.get(fid, f"阵型#{fid}"),
                "power": 0,
                "note": "100% 官方客户端 AS3 硬编码敌方阵容（含精确站位与等级）",
                "slots": enrich_slots(slots),
            })

    # 2. NuoYaSuperConfig.as (诺亚超进化 · 激发之试 4 official 5v5 teams!)
    ny_path = as3_root / "five_kings/interactext__nuoyasuper__nuoyasuper/scripts/mmo/interact/ext/nuoyasuper/model/NuoYaSuperConfig.as"
    if ny_path.is_file():
        txt = ny_path.read_text(encoding="utf-8", errors="replace")
        ny_titles = [
            "诺亚超进化 · 激发之试 第1阵 (小五王 Lv80)",
            "诺亚超进化 · 激发之试 第2阵 (初代五王 Lv100)",
            "诺亚超进化 · 激发之试 第3阵 (圣骑+神诺亚)",
            "诺亚超进化 · 激发之试 第4阵 (双诺亚终极阵)",
        ]
        ny_powers = [12000, 15000, 18000, 22000]
        m_cfg = re.search(r'JIFA_PET_INFO_CONFIG:Object\s*=\s*\{(.*?)\n\s*\};', txt, re.S)
        if m_cfg:
            for idx_s, fid_s, ps, arr_txt in re.findall(
                r'"(\d+)"\s*:\s*new NuoYaSuperPetInfo\((\d+),\d+,"([^"]+)",\[(.*?)\]\)',
                m_cfg.group(1),
                re.S,
            ):
                idx = int(idx_s)
                pets = [
                    {"id": int(a), "fr": int(b), "n": c, "lv": int(d)}
                    for a, b, c, d in re.findall(
                        r'"id"\s*:\s*(\d+).*?"fr"\s*:\s*(\d+).*?"n"\s*:\s*"([^"]+)".*?"lv"\s*:\s*(\d+)',
                        arr_txt,
                        re.S,
                    )
                ]
                slots = parse_ps_slots(ps, pets)
                fid = int(fid_s)
                formations.append({
                    "id": f"nuoyasuper_jifa_{idx}",
                    "topicId": "five_nuoya_super",
                    "sourceGroup": "诺亚超进化 (NuoYaSuperConfig.as)",
                    "sourceFile": "interactext/nuoyasuper/nuoyasuper.swf",
                    "title": ny_titles[idx] if idx < len(ny_titles) else f"诺亚超进化 #{idx+1}",
                    "era": "classic",
                    "mode": "5v5_enemy",
                    "formationId": fid,
                    "formationName": FORMATION_NAMES.get(fid, f"阵型#{fid}"),
                    "power": ny_powers[idx] if idx < len(ny_powers) else 0,
                    "note": "官方 AS3 硬编码 9 宫格敌阵（激发之试4关 + 突破之试350万血大BOSS）",
                    "slots": enrich_slots(slots),
                })

    # 3. SKDConfig.as (时空圣龙 · 7 official formations including Five Kings, Dream Team, Five Emperors, Giant Boss!)
    skd_path = as3_root / "classic_pets/newactivityext__newact20150731__shikongdragon__shikongdragon/scripts/mmo/activityext/newact20150731/shikongdragon/config/SKDConfig.as"
    if skd_path.is_file():
        txt = skd_path.read_text(encoding="utf-8", errors="replace")
        skd_titles = [
            "时空圣龙 · 第1大关-1 (经典五王阵)",
            "时空圣龙 · 第1大关-2 (经典梦之队阵)",
            "时空圣龙 · 第1大关-3 (经典五皇阵)",
            "时空圣龙 · 第2大关-1 (六宠草/土阵)",
            "时空圣龙 · 第2大关-2 (六宠火/炎阵)",
            "时空圣龙 · 第2大关-3 (六宠神属进阶阵)",
            "时空圣龙 · 第3大关 终极单体大BOSS (250万HP)",
        ]
        m_cfg = re.search(r'FormationConifg:Array\s*=\s*\[(.*?)\];', txt, re.S)
        if m_cfg:
            blocks = re.findall(
                r'"formationId"\s*:\s*(\d+).*?"formationPs"\s*:\s*"([^"]+)".*?"petArray"\s*:\s*\[(.*?)\]',
                m_cfg.group(1),
                re.S,
            )
            for idx, (fid_s, ps, arr_txt) in enumerate(blocks):
                pets = [
                    {"id": int(a), "fr": int(b), "n": c, "lv": int(d)}
                    for a, b, c, d in re.findall(
                        r'"id"\s*:\s*(\d+).*?"fr"\s*:\s*(\d+).*?"n"\s*:\s*"([^"]+)".*?"lv"\s*:\s*(\d+)',
                        arr_txt,
                        re.S,
                    )
                ]
                slots = parse_ps_slots(ps, pets)
                fid = int(fid_s)
                is_boss = len(slots) == 1
                formations.append({
                    "id": f"shikong_{idx}",
                    "topicId": "pet_shikongdragon",
                    "sourceGroup": "时空圣龙 (SKDConfig.as)",
                    "sourceFile": "newactivityext/newact20150731/shikongdragon/shikongdragon.swf",
                    "title": skd_titles[idx] if idx < len(skd_titles) else f"时空圣龙 #{idx+1}",
                    "era": "classic" if idx in (0, 1, 2, 6) else "late_2015",
                    "mode": "giant_boss" if is_boss else "5v5_enemy",
                    "formationId": fid,
                    "formationName": "单体大BOSS位" if is_boss else FORMATION_NAMES.get(fid, f"阵型#{fid}"),
                    "power": 28000 if idx < 3 else (40000 if idx < 6 else 55000),
                    "bossHp": 2500000 if is_boss else 0,
                    "note": "官方 AS3 完整 7 关敌阵（前3关纯无神属经典五王/梦之队/五皇，末关250万血大BOSS限3次击破）",
                    "slots": enrich_slots(slots),
                })

    # 4. EvolveFirstly / EvolveSecond / EvolveLast (小炎进化龙炎 · 忍者神喵 BOSS克星官方样板阵!)
    for fname, tag, title in [
        ("EvolveFirstlyConfig.as", "xiaoyan_e1", "小炎进化龙炎 · 官方BOSS克星样板 (第1炼·超攻阵)"),
        ("EvolveLastConfig.as", "xiaoyan_e4", "小炎进化龙炎 · 官方忍者神喵五喵全队 (终炼·魔攻阵)"),
    ]:
        ep = as3_root / f"five_kings/interactext__xiaoyanevolve__xiaoyanevolve/scripts/mmo/interact/ext/xiaoyanevolve/config/{fname}"
        if ep.is_file():
            txt = ep.read_text(encoding="utf-8", errors="replace")
            m = re.search(r'new XiaoYanEvolvePetInfo\((\d+),\d+,"([^"]+)",\[(.*?)\]\)', txt, re.S)
            if m:
                fid = int(m.group(1))
                ps = m.group(2)
                pets = [
                    {"id": int(a), "fr": int(b), "n": c, "lv": int(d)}
                    for a, b, c, d in re.findall(
                        r'"id"\s*:\s*(\d+).*?"fr"\s*:\s*(\d+).*?"n"\s*:\s*"([^"]+)".*?"lv"\s*:\s*(\d+)',
                        m.group(3),
                        re.S,
                    )
                ]
                formations.append({
                    "id": tag,
                    "topicId": "five_longyan_evolve",
                    "sourceGroup": "小炎进化龙炎 (BOSS克星官方推荐)",
                    "sourceFile": "interactext/xiaoyanevolve/xiaoyanevolve.swf",
                    "title": title,
                    "era": "classic",
                    "mode": "boss_buster_ref",
                    "formationId": fid,
                    "formationName": FORMATION_NAMES.get(fid, f"阵型#{fid}"),
                    "power": 20180,
                    "note": "官方客户端自带 BOSS克星 推荐破关阵（含完整 Lv100 面板/6级星神/学习力描述，用于打7回合10万伤大BOSS关）",
                    "slots": enrich_slots(parse_ps_slots(ps, pets)),
                })

    # 5. bconfig::<farmguard> (8 classic official Lv50-100 5v5 teams from config_config.swf!)
    bcfg_candidates = [
        local_assets / "work" / "challenges" / "config_bin" / "5_mmo.config.DocClass__bconfigXmlClass.bin",
        local_assets / "work" / "map_interaction" / "_iconfig" / "5_mmo.config.DocClass__bconfigXmlClass.bin",
    ]
    bcfg_path = next((p for p in bcfg_candidates if p.is_file()), None)
    if bcfg_path is None:
        # Extract on the fly from ui_core/config_config.swf if needed
        cfg_swf = local_assets / "raw" / "aoqi-flash" / "ui_core" / "config_config.swf"
        ffdec = local_assets / "tools" / "ffdec" / "ffdec.jar"
        out_bin = local_assets / "work" / "challenges" / "config_bin"
        if cfg_swf.is_file() and ffdec.is_file():
            out_bin.mkdir(parents=True, exist_ok=True)
            subprocess.run(["java", "-Xmx512m", "-jar", str(ffdec), "-export", "binaryData", str(out_bin), str(cfg_swf)], capture_output=True)
            cand = out_bin / "5_mmo.config.DocClass__bconfigXmlClass.bin"
            if cand.is_file():
                bcfg_path = cand

    gameking_list: List[dict] = []
    if bcfg_path is not None:
        broot = ET.fromstring(bcfg_path.read_text(encoding="utf-8-sig", errors="replace"))
        for g in broot.findall(".//gameking/game"):
            gameking_list.append(dict(g.attrib))
        for team in broot.findall(".//farmguard/team"):
            tid = team.attrib.get("id", "")
            tname = team.attrib.get("n", "")
            lv_s = team.attrib.get("lv", "50")
            pwr = int(team.attrib.get("f", "0") or 0)
            tstr = team.attrib.get("t", "")
            slots = []
            for seg in tstr.split("#"):
                nums = [int(x) for x in seg.split(",") if x.strip().isdigit()]
                if len(nums) == 3:
                    slots.append({"petId": nums[0], "lv": nums[1], "slot": nums[2], "name": ""})
            if slots:
                formations.append({
                    "id": f"farmguard_{tid}",
                    "topicId": "classic_farmguard",
                    "sourceGroup": "经典主题守卫队 (config_config.swf)",
                    "sourceFile": "ui_core/config_config.swf (bconfig::farmguard)",
                    "title": f"官方经典守卫 · {tname} (Lv.{lv_s})",
                    "era": "classic",
                    "mode": "5v5_enemy",
                    "formationId": 2,
                    "formationName": "经典阵型",
                    "power": pwr,
                    "note": "官方 config_config.swf 内置纯经典期 5v5 主题敌阵（可直接复用为中前期守关模板）",
                    "slots": enrich_slots(slots),
                })

    # 6. KingRoadNewConf.as (王者之路 · 21 guarders + FORMATION_DESC + EXCHANGE_CONF + RECOMMEND_FORMATION)
    kr_guarders: List[dict] = []
    kr_conf = local_assets / "work" / "kingroad_as3" / "scripts" / "mmo" / "kingroadnew" / "data" / "KingRoadNewConf.as"
    if kr_conf.is_file():
        txt = kr_conf.read_text(encoding="utf-8", errors="replace")
        descs = {
            int(k): v
            for k, v in re.findall(r'"(\d+)"\s*:\s*new FormationDesc\("[^"]*","([^"]*)"\)', txt)
        }
        exch = {
            int(k): {"needNum": int(a), "petNum": int(b), "eggId": int(c)}
            for k, a, b, c in re.findall(
                r'"(\d+)"\s*:\s*\{\s*"needNum"\s*:\s*(-?\d+),\s*"petNum"\s*:\s*(-?\d+),\s*"eggId"\s*:\s*(-?\d+)\s*\}',
                txt,
                re.S,
            )
        }
        # Parse RECOMMEND_FORMATION list
        rec_forms: List[dict] = []
        m_rec = re.search(r'RECOMMEND_FORMATION:Array\s*=\s*\[(.*?)\];', txt, re.S)
        if m_rec:
            for fid_s, ps, arr_txt in re.findall(
                r'new KingRoadFormation\((\d+),\d+,"([^"]+)",\[(.*?)\]\)',
                m_rec.group(1),
                re.S,
            ):
                pets = [
                    {"id": int(a), "fr": int(b), "n": c, "lv": int(d)}
                    for a, b, c, d in re.findall(
                        r'"id"\s*:\s*(\d+).*?"fr"\s*:\s*(\d+).*?"n"\s*:\s*"([^"]+)".*?"lv"\s*:\s*(\d+)',
                        arr_txt,
                        re.S,
                    )
                ]
                fid = int(fid_s)
                rec_forms.append({
                    "formationId": fid,
                    "formationName": FORMATION_NAMES.get(fid, f"阵型#{fid}"),
                    "slots": enrich_slots(parse_ps_slots(ps, pets)),
                })

        for m in re.finditer(
            r'"(\d+)"\s*:\s*new GuarderDefine\((\d+),(\d+),(-?\d+),"([^"]*)",(\d+),\["([^"]*)","([^"]*)","([^"]*)"\],(-?\d+),\[([^\]]*)\],"([^"]*)",(-?\d+)',
            txt,
        ):
            gid = int(m.group(1))
            page = int(m.group(2))
            if page > 3:
                continue
            scene_key = m.group(5)
            race_id = int(m.group(6))
            name = m.group(7).strip()
            powers = [int(x.strip()) for x in m.group(11).split(",") if x.strip().isdigit()]
            place = m.group(12)
            pinfo = pet_lookup.get(race_id, {})
            ex = exch.get(gid, {})
            egg_id = ex.get("eggId", -1)
            is_boss = gid in (14, 21)
            kr_guarders.append({
                "id": gid,
                "page": page,
                "sceneKey": scene_key,
                "place": place,
                "petId": race_id,
                "name": name,
                "avatar": pinfo.get("avatar", ""),
                "petStatus": pinfo.get("status", "remote"),
                "powers": powers,
                "isBossStage": is_boss,
                "stageType": "大BOSS克星关 (ChallengeBossPanel)" if is_boss else "5v5破阵关 (ChallengeNormalPanel)",
                "formationDesc": descs.get(gid, ""),
                "eggId": egg_id,
                "eggCost": ex.get("needNum", -1),
                "recommendFormation": rec_forms[gid - 1] if (gid - 1) < len(rec_forms) else None,
            })

    # 7. fightonebosscommon XML (official generic Single-Boss challenge configs!)
    single_bosses: List[dict] = []
    fob_xml = local_assets / "work" / "challenges" / "fightoneboss_bin" / "1_mmo.interact.ext.fightonebosscommon.config.FightOneBossCommonConfigReader__xmlClass.bin"
    if fob_xml.is_file():
        raw_txt = fob_xml.read_text(encoding="utf-8-sig", errors="replace")
        # Strip XML comments so we inspect both active and classic commented-out boss configs!
        uncommented = raw_txt.replace("<!--", "").replace("-->", "")
        for m in re.finditer(r'<boss\s+([^>]+)>(.*?)</boss>', uncommented, re.S):
            attrs = dict(re.findall(r'(\w+)="([^"]*)"', m.group(1)))
            body = m.group(2)
            rnd = dict(re.findall(r'(\w+)="([^"]*)"', (re.search(r'<round\s+([^>]+)>', body) or [None, ""])[1])) if re.search(r'<round\s+([^>]+)>', body) else {}
            bon = dict(re.findall(r'(\w+)="([^"]*)"', (re.search(r'<bonus\s+([^>]+)>', body) or [None, ""])[1])) if re.search(r'<bonus\s+([^>]+)>', body) else {}
            rid = int(attrs.get("raceId", "0") or 0)
            pinfo = pet_lookup.get(rid, {})
            single_bosses.append({
                "key": attrs.get("key", ""),
                "desc": attrs.get("desc", ""),
                "raceId": rid,
                "petName": pinfo.get("name", ""),
                "avatar": pinfo.get("avatar", ""),
                "maxHp": int(attrs.get("maxHp", "0") or 0),
                "outterScene": attrs.get("outterSceneName", ""),
                "innerScene": attrs.get("innerSceneName", ""),
                "outterRound": int(rnd.get("outterRound", "0") or 0),
                "innerFightRound": int(rnd.get("innerFightRound", "0") or 0),
                "milestones": bon.get("damageToBonusNumConfig", ""),
            })

    # 8. Sample 6 floors from WT170616Config.as (2017 Warrior Tower reference!)
    wt_path = as3_root / "classic_pets/warriortowernew__warriortowernewservice/scripts/mmo/warriortowernew/ext/v170616/WT170616Config.as"
    if wt_path.is_file():
        txt = wt_path.read_text(encoding="utf-8", errors="replace")
        m_f = re.search(r'FORMATION:Object\s*=\s*\{(.*?)\n\s*\};', txt, re.S)
        if m_f:
            entries = re.findall(
                r'(\d+)\s*:\s*new WT170616Formation\((\d+),\d+,"([^"]+)",\[(.*?)\]\)',
                m_f.group(1),
                re.S,
            )
            for idx, (fnum, fid_s, ps, arr_txt) in enumerate(entries[:6]):
                pets = [
                    {"id": int(a), "fr": int(b), "n": c, "lv": int(d)}
                    for d, a, b, c in re.findall(
                        r'"lv"\s*:\s*(\d+).*?"id"\s*:\s*(\d+).*?"fr"\s*:\s*(\d+).*?"n"\s*:\s*"([^"]+)"',
                        arr_txt,
                        re.S,
                    )
                ]
                fid = int(fid_s)
                formations.append({
                    "id": f"wt17_{fnum}",
                    "topicId": "tower_warrior",
                    "sourceGroup": "勇者之塔 (WT170616Config · 2017参考)",
                    "sourceFile": "warriortowernew/warriortowernewservice.swf",
                    "title": f"勇者之塔参考阵 #{idx+1} (ID {fnum})",
                    "era": "ref_2017",
                    "mode": "5v5_enemy",
                    "formationId": fid,
                    "formationName": FORMATION_NAMES.get(fid, f"阵型#{fid}"),
                    "power": 35000 + idx * 5000,
                    "note": "⚠️ 2017 神属版本勇者之塔官方敌阵样本（仅作关卡机制与阵型数据结构参考，不直接混入无神属经典期）",
                    "slots": enrich_slots(parse_ps_slots(ps, pets)),
                })

    return formations, kr_guarders, single_bosses, gameking_list


def build_challenge_hub_data(
    repo: Path,
    local_assets: Path,
    external_root: Path,
    hub_dir: Path,
    skip_thumbs: bool = False,
    max_workers: int = 6,
) -> dict:
    base_pack = external_root / "packs" / "base"
    flash_raw = local_assets / "raw" / "aoqi-flash"
    chal_raw = flash_raw / "challenges"
    ffdec_jar = local_assets / "tools" / "ffdec" / "ffdec.jar"

    # 1. Collect all challenge SWFs (challenges/* + kingroad* in ui_panels)
    swf_targets: List[Tuple[str, Path]] = []
    if chal_raw.is_dir():
        for grp_dir in sorted(chal_raw.iterdir()):
            if grp_dir.is_dir():
                for swf in sorted(grp_dir.glob("*.swf")):
                    swf_targets.append((grp_dir.name, swf))
    ui_panels = flash_raw / "ui_panels"
    if ui_panels.is_dir():
        for swf in sorted(ui_panels.glob("*kingroad*.swf")):
            swf_targets.append(("kingroad", swf))

    # 2. Incrementally bake crisp 720px previews
    thumbs_root = hub_dir / "thumbs" / "challenges"
    thumbs_root.mkdir(parents=True, exist_ok=True)
    cache_path = thumbs_root / "cache.json"
    cache: Dict[str, dict] = {}
    if cache_path.is_file():
        try:
            cache = json.loads(cache_path.read_text(encoding="utf-8"))
        except Exception:
            cache = {}

    thumb_map: Dict[str, dict] = {}
    to_bake = []
    for grp, swf in swf_targets:
        key = f"{grp}/{swf.name}"
        out_png = thumbs_root / grp / f"{swf.stem}.png"
        st = swf.stat()
        mtime, size = round(st.st_mtime, 2), st.st_size
        cached = cache.get(key)
        if cached and cached.get("mtime") == mtime and cached.get("size") == size:
            if (cached.get("ok") and out_png.is_file()) or (not cached.get("ok")):
                thumb_map[key] = cached
                continue
        if out_png.is_file() and out_png.stat().st_size > 200:
            w, h = image_size(out_png)
            meta = {"ok": True, "mode": "existing", "thumb": rel_from_hub(out_png, hub_dir), "w": w, "h": h, "mtime": mtime, "size": size}
            thumb_map[key] = meta
            cache[key] = meta
            continue
        if skip_thumbs:
            if out_png.is_file():
                w, h = image_size(out_png)
                thumb_map[key] = {"ok": True, "mode": "cached", "thumb": rel_from_hub(out_png, hub_dir), "w": w, "h": h, "mtime": mtime, "size": size}
            else:
                thumb_map[key] = {"ok": False, "mode": "skipped", "thumb": "", "w": 0, "h": 0, "mtime": mtime, "size": size}
            continue
        to_bake.append((key, grp, swf, out_png, mtime, size))

    if to_bake and ffdec_jar.is_file():
        t0 = time.time()
        print(f"[ChallengeHub] Baking {len(to_bake)} challenge/minigame SWF previews (workers={max_workers})...", flush=True)
        done = 0
        ok_cnt = 0

        def worker(item):
            key, grp, swf, out_png, mtime, size = item
            ok, mode = bake_challenge_swf(swf, out_png, ffdec_jar, max_w=720)
            w, h = image_size(out_png) if ok and out_png.is_file() else (0, 0)
            return key, {
                "ok": ok,
                "mode": mode,
                "thumb": rel_from_hub(out_png, hub_dir) if ok else "",
                "w": w,
                "h": h,
                "mtime": mtime,
                "size": size,
            }

        with concurrent.futures.ThreadPoolExecutor(max_workers=max_workers) as pool:
            for key, meta in pool.map(worker, to_bake):
                done += 1
                if meta["ok"]:
                    ok_cnt += 1
                thumb_map[key] = meta
                cache[key] = meta
                if done % 15 == 0 or done == len(to_bake):
                    print(f"  progress: {done}/{len(to_bake)} (ok={ok_cnt}, elapsed={time.time()-t0:.1f}s)", flush=True)
        cache_path.write_text(json.dumps(cache, ensure_ascii=False, indent=2), encoding="utf-8")
    elif cache:
        cache_path.write_text(json.dumps(cache, ensure_ascii=False, indent=2), encoding="utf-8")

    # 3. Helper to resolve SWF preview or existing boss_panels 1920x1120 PNG
    def find_thumb(grp: str, substr: str) -> str:
        low = substr.lower()
        for g, swf in swf_targets:
            if g == grp and low in swf.name.lower():
                t = thumb_map.get(f"{g}/{swf.name}", {})
                if t.get("ok") and t.get("thumb"):
                    return t["thumb"]
        return ""

    def find_thumbs(grp: str, substrs: List[str]) -> List[dict]:
        out = []
        seen = set()
        for sub in substrs:
            low = sub.lower()
            for g, swf in swf_targets:
                if g == grp and low in swf.name.lower() and swf.name not in seen:
                    t = thumb_map.get(f"{g}/{swf.name}", {})
                    if t.get("ok") and t.get("thumb"):
                        seen.add(swf.name)
                        out.append({
                            "label": swf.stem.replace("__", "/"),
                            "src": t["thumb"],
                            "relPath": rel_from_repo(swf, repo),
                            "w": t.get("w", 0),
                            "h": t.get("h", 0),
                            "kb": file_kb(swf),
                        })
        return out

    def active_boss_panel(folder_name: str) -> Optional[dict]:
        p = base_pack / "collection" / "boss_panels" / folder_name / "panel_bg.png"
        if p.is_file():
            w, h = image_size(p)
            return {
                "label": f"1:1 高清整版面板 ({folder_name}/panel_bg.png)",
                "src": rel_from_hub(p, hub_dir),
                "relPath": rel_from_repo(p, repo),
                "w": w,
                "h": h,
                "kb": file_kb(p),
            }
        return None

    # Load AS3 analysis stats if available
    as3_stats: Dict[str, dict] = {}
    as3_json = local_assets / "work" / "challenges" / "as3_analysis.json"
    if as3_json.is_file():
        try:
            for row in json.loads(as3_json.read_text(encoding="utf-8")):
                as3_stats[row["swf"]] = row
        except Exception:
            pass

    # 4. Build Pet Lookup & Parse ALL real official formations / King's Road / Bosses / GameKing
    pet_lookup = build_pet_lookup(repo, local_assets, base_pack, hub_dir)
    formations, kr_guarders, single_bosses, gameking_list = parse_as3_formations(local_assets, pet_lookup)

    # Enrich King's Road eggs with local exported PNGs
    kr_eggs_dir = base_pack / "ui" / "kingroad" / "eggs"
    for g in kr_guarders:
        eid = g.get("eggId", -1)
        ep = kr_eggs_dir / f"egg_{eid}.png" if eid > 0 else None
        g["eggImg"] = rel_from_hub(ep, hub_dir) if (ep and ep.is_file()) else ""

    def pet_badge(oid: int) -> dict:
        p = pet_lookup.get(oid, {})
        return {
            "id": oid,
            "name": p.get("name", f"#{oid}"),
            "avatar": p.get("avatar", ""),
            "status": p.get("status", "remote"),
        }

    # 5. Curated Challenge Topics (Five Kings + Classic Pets & Towers)
    def topic_images(active_bp: Optional[str], grp: str, substrs: List[str]) -> List[dict]:
        imgs = []
        if active_bp:
            bp = active_boss_panel(active_bp)
            if bp:
                imgs.append(bp)
        imgs.extend(find_thumbs(grp, substrs))
        return imgs

    five_kings_topics = [
        {
            "id": "five_xiuer_test",
            "king": "修尔",
            "title": "修尔的考验 · 七大经典阵型破阵",
            "subtitle": "interactext/xiuertest (官方硬编码全部7套9宫格敌阵!)",
            "priority": "⭐ 首批试跑首选",
            "era": "2013 经典期",
            "rewardPet": pet_badge(512),
            "bossFaceId": 70512,
            "hasOfficialFormation": True,
            "hasGiantBoss": False,
            "hasMinigame": False,
            "formationIds": [f"xiuertest_{k}" for k in ["0", "1", "2", "3", "5", "6", "4"]],
            "stages": [
                "格挡阵 · 圣骑队 + 修尔 (5v5 完整敌阵已提取)",
                "物攻阵 · 凤凰星辰队 + 修尔 (5v5 完整敌阵已提取)",
                "物防阵 · 初代五王全员阵 (5v5 完整敌阵已提取)",
                "超攻阵 · 梦之队 + 修尔 (5v5 完整敌阵已提取)",
                "闪避阵 · 神兵队 + 修尔 (5v5 完整敌阵已提取)",
                "暴击阵 · 星神队 + 修尔 (5v5 完整敌阵已提取)",
                "魔攻阵 · 满阶队 + 修尔 (5v5 完整敌阵已提取)",
            ],
            "mechanics": "纯 5v5 破阵考题：玩家使用对应阵型逐一攻破 7 支标志性经典队伍（圣骑/五王/梦之队/星神队），完全不依赖老版大BOSS血条，最适合第一时间跑通通用破阵引擎！",
            "swfs": ["interactext/xiuertest/xiuertest.swf", "interactext/xiuertest/panel_res.swf", "aoqiguide/fivekingguide/axiu/axiu_res.swf", "interactext/axiuget/axiuget.swf"],
            "previews": topic_images("challenge_xiuer", "five_kings", ["xiuertest__panel_res", "axiu_res", "axiuget__panel__panel_res", "superxiuer_res"]),
        },
        {
            "id": "five_nuoya_super",
            "king": "诺亚",
            "title": "诺亚进化 & 诺亚超进化 (五试炼 + 4套官方敌阵)",
            "subtitle": "nuoyatraining + nuoyasuper + aoqiguide_nuoya + heronuoyaget",
            "priority": "⭐ 首批试跑首选",
            "era": "2013–2014 经典期",
            "rewardPet": pet_badge(496),
            "bossFaceId": 70496,
            "hasOfficialFormation": True,
            "hasGiantBoss": True,
            "hasMinigame": False,
            "formationIds": [f"nuoyasuper_jifa_{i}" for i in range(4)],
            "stages": [
                "正义之试：击败 梦魔(1w) / 影王(1.3w) / 暗影大帝(1.6w) 集满100正义能量",
                "团结之试：团结之殿 / 力量之殿 / 神之殿（累计6星）",
                "激发之试：4套官方 AS3 硬编码 9 宫格敌阵（小五王Lv80 → 初代五王Lv100 → 圣骑神诺亚 → 终极阵）",
                "超越之试 + 突破之试：350万HP 单体大BOSS（限5次击破；单机可选大BOSS或5v5终战）",
            ],
            "mechanics": "完整展示「多阶段大试炼 + 收集能量 + 4场官方破阵 + 末关单体大BOSS」全形态；诺亚初级获得(xiaonuo/nuoyatraining 125万HP)与超进化面板资源均已拉齐。",
            "swfs": ["interactext/nuoyasuper/nuoyasuper.swf", "interactext/nuoyatraining/nuoyatraining_res.swf", "aoqiguide/nuoya/aoqiguide_nuoya_res.swf", "interactext/xiaonuo/xiaonuo_res.swf", "interactext/activity20140704/heronuoyaget/heronuoyaget_res.swf"],
            "previews": topic_images("challenge_nuoya", "five_kings", ["aoqiguide_nuoya_res", "xiaonuo_res", "nuoyatraining_res", "teamfight_res1", "heronuoyaget_res", "hnygfight_res"]),
        },
        {
            "id": "five_longyan_evolve",
            "king": "龙炎",
            "title": "小炎获得 (8×6小游戏) & 小炎进化龙炎 (四炼)",
            "subtitle": "getxiaoyan + xiaoyanevolve + longyansuperevolue",
            "priority": "⭐ 首批试跑推荐",
            "era": "2013–2014 经典期",
            "rewardPet": pet_badge(739),
            "bossFaceId": 70739,
            "hasOfficialFormation": True,
            "hasGiantBoss": True,
            "hasMinigame": True,
            "formationIds": ["xiaoyan_e1", "xiaoyan_e4"],
            "stages": [
                "小炎获得：8×6 网格翻牌/收集小游戏（集齐头盔/身/翼/足/尾各10碎片合成小炎）",
                "第一炼：7回合内打满10万伤害（官方提供忍者神喵 BOSS克星队推荐样板）",
                "第二炼：内嵌小游戏积攒气势槽(MAX_VIGOUR=300)获取最高100%伤害增幅后挑战",
                "第三炼 & 第四炼：破阵+诺亚助力Buff，最终进化龙炎；超进化含5关(含9只官方守关ID)",
            ],
            "mechanics": "兼具「内嵌小游戏 + 伤害达标战 + 增幅小游戏 + 大BOSS战」的教科书级经典五王挑战，且官方客户端自带完整100级忍者神喵属性/星神模板！",
            "swfs": ["interactext/getxiaoyan/getxiaoyan.swf", "interactext/getxiaoyan/getxiaoyan_game_res.swf", "interactext/xiaoyanevolve/xiaoyanevolve.swf", "interactext/xiaoyanevolve/xiaoyanevolvestartpanel_res.swf", "interactext/xiaoyanevolve/xiaoyanevolvefirstlypanel_res.swf"],
            "previews": topic_images("challenge_longyan", "five_kings", ["getxiaoyan_res", "getxiaoyan_game_res", "xiaoyanevolvestartpanel_res", "xiaoyanevolvefirstlypanel_res", "xiaoyanevolvesecondpanel_res", "xiaoyanevolvethirdpanel_res", "xiaoyanevolvefourthpanel_res"]),
        },
        {
            "id": "five_dishitian",
            "king": "帝释天",
            "title": "帝释天获得 (小游戏+双修) & 帝释天超进化 (帝/释/天/终)",
            "subtitle": "getdishitian + superdishitian (4独立子关面板全齐)",
            "priority": "第二批",
            "era": "2013–2014 经典期",
            "rewardPet": pet_badge(714),
            "bossFaceId": 70714,
            "hasOfficialFormation": False,
            "hasGiantBoss": True,
            "hasMinigame": True,
            "formationIds": [],
            "stages": [
                "帝释天获得：内嵌小游戏(gamepanel_res) + 力量/智慧各500养成 + 3套技能分支自选（天神幻灭冲/天翼翔空破/天锁封杀阵）",
                "帝之修炼 / 释之修炼 / 天之修炼：依次击败其他四王（诺亚/修尔/神拳阿瑞斯/龙炎）+ 7种阵型增益轮盘",
                "终极救世之炼：累计伤害大BOSS关 + 五王祝福（神诺亚/魔修尔/英雄龙炎增伤）",
            ],
            "mechanics": "4 个独立子面板 (`_di` / `_shi` / `_tian` / `_final`) 是「每宠定制独立表现层」的典型代表；敌阵需结合 AS3 守关名与4399历史攻略复原。",
            "swfs": ["interactext/getdishitian/getdishitian.swf", "interactext/getdishitian/panel/gamepanel_res.swf", "interactext/superdishitian/superdishitian.swf", "interactext/superdishitian/superdishitian_res.swf", "interactext/superdishitian/superdishitian_di.swf", "interactext/superdishitian/superdishitian_shi.swf", "interactext/superdishitian/superdishitian_tian.swf", "interactext/superdishitian/superdishitian_final.swf"],
            "previews": topic_images("challenge_dishitian", "five_kings", ["evolutionpanel_res", "gamepanel_res", "superdishitian_res", "superdishitian_di", "superdishitian_shi", "superdishitian_tian", "superdishitian_final"]),
        },
        {
            "id": "five_aruisi",
            "king": "阿瑞斯",
            "title": "阿瑞接果小游戏 & 神盾/神拳阿瑞斯挑战",
            "subtitle": "aruiprevolve + fightonebosscommon(拳之特训) + aruisievolu",
            "priority": "第二批",
            "era": "2013–2014 经典期",
            "rewardPet": pet_badge(1013),
            "bossFaceId": 71013,
            "hasOfficialFormation": False,
            "hasGiantBoss": True,
            "hasMinigame": True,
            "formationIds": [],
            "stages": [
                "阿瑞获得 (aruiprevolve)：内嵌接果小游戏（肥肥果/坚韧之果/瘦身果/力量之果，速度150）",
                "神拳/神盾转换与特训 (fightonebosscommon::quanaruiboss)：125万HP 单体大BOSS（3轮×5次，伤害阶梯进度）",
                "阿瑞斯超进化 (aruisievolu)：挑战四王(神诺亚/英雄修尔/圣帝释天/英雄龙炎) + 520万HP 大BOSS + 12只随机助战宠",
            ],
            "mechanics": "完整涵盖「接果小游戏 + 官方通用单BOSS框架(fightonebosscommon) + 随机助战池」三种底层能力。",
            "swfs": ["interactext/aruiprevolve/aruiprevolve.swf", "interactext/aruiprevolve/aruigame_res.swf", "interactext/activity20140530/aruisievolu/aruisievolu_res.swf", "interactext/aruistrong/aruistrong_res.swf"],
            "previews": topic_images("challenge_aruisi", "five_kings", ["aruiprevolve_res", "aruigame_res", "aruisievolu_res", "aruistrong_res"]),
        },
        {
            "id": "five_hubs",
            "king": "五王合集",
            "title": "五王综合入口面板（成为五王的伙伴 / 周年人人拿五王）",
            "subtitle": "getfivekings + fivekingchallenge + fourkingsback + wintervacation",
            "priority": "入口参考",
            "era": "2014 经典期",
            "rewardPet": pet_badge(495),
            "bossFaceId": 0,
            "hasOfficialFormation": False,
            "hasGiantBoss": True,
            "hasMinigame": True,
            "formationIds": [],
            "stages": [
                "成为五王的伙伴 (getfivekings)：自选小诺/阿修/阿瑞/小天 + 互动小游戏领小王蛋",
                "周年人人拿五王 (fivekingchallenge)：五王连战大BOSS (各250万HP) + 传奇祝福0~5级 + 15五王勋章兑换",
                "战神圣殿/五王广场总入口参考：可把五王独立面板聚合进同一大世界入口！",
            ],
            "mechanics": "若主城「战神圣殿」需要一个经典五王挑战总导航面板，可直接选型这几张官方合集底图作为入口壳，点击每位王者再展开其专属独立面板！",
            "swfs": ["interactext/getfivekings/getfivekings_res1.swf", "interactext/activity20140801/fivekingchallenge/panel_res.swf", "interactext/wintervacation/fiveking_res.swf", "interactext/activity20140627/fourkingsback/fourkingsback_res.swf"],
            "previews": topic_images(None, "five_kings", ["getfivekings_res1", "getfivekings_res2", "fivekingchallenge__panel_res", "fiveking_res", "fourkingsback_res"]),
        },
    ]

    classic_pet_topics = [
        {
            "id": "pet_shikongdragon",
            "groupTag": "经典神宠 · 完整敌阵",
            "title": "时空圣龙挑战（7套官方完整9宫格敌阵！）",
            "subtitle": "newact20150731/shikongdragon (SKDConfig.as 全量敌阵已提取)",
            "priority": "⭐ 首批试跑首选",
            "era": "2014–2015 经典截点宠 (#1100)",
            "rewardPet": pet_badge(1100),
            "bossFaceId": 0,
            "hasOfficialFormation": True,
            "hasGiantBoss": True,
            "hasMinigame": False,
            "formationIds": [f"shikong_{i}" for i in range(7)],
            "stages": [
                "第1大关 (3战 · 纯无神属经典全明星)：五王阵 → 梦之队阵 → 五皇阵（官方 AS3 精确站位！）",
                "第2大关 (3战 · 进阶6宠阵)：战神/玄武阵 → 炎尊/凤凰阵 → 终极6宠阵",
                "第3大关 (终极BOSS)：250万HP 单体大BOSS（3次内击破；单机可支持大BOSS或5v5变体）",
            ],
            "mechanics": "项目 1.0 截断点收官神宠 (#1100)，且官方客户端自带 ActivityFightPanelBase 通用基类 + 全部7场完整敌方阵容，零猜阵！",
            "swfs": ["newactivityext/newact20150731/shikongdragon/shikongdragon.swf", "newactivityext/newact20150731/shikongdragon/shikongdragon_main.swf", "newactivityext/newact20150731/shikongdragon/shikongdragon_fight.swf"],
            "previews": topic_images(None, "classic_pets", ["shikongdragon_main", "shikongdragon_fight", "shikongdragon_tips"]),
        },
        {
            "id": "pet_goldendragon",
            "groupTag": "初代经典大BOSS",
            "title": "黄金圣龙挑战 & 勇闯黄金龙塔",
            "subtitle": "holydragon (5大关12战) + goldendragonevolu (4大关13战)",
            "priority": "⭐ 首批试跑推荐",
            "era": "2013 经典期 (#551 / Boss 70551)",
            "rewardPet": pet_badge(551),
            "bossFaceId": 70551,
            "hasOfficialFormation": False,
            "hasGiantBoss": True,
            "hasMinigame": False,
            "formationIds": [],
            "stages": [
                "第1~3关：依次挑战龙塔三护法 阿卡利斯(3战) / 凯瑟(3战) / 斯克皮欧(普通/困难/噩梦/传奇4战)",
                "第4关：黄金圣龙试炼战 (推荐战力 25,000)",
                "第5关：黄金圣龙大BOSS形态 (faceId 70551，专属神龙惊天劫特效 210551，剩余血量累计5次击破)",
            ],
            "mechanics": "最具情怀的初代大BOSS挑战之一！已确认 `70551` 巨型Boss动作与 `110551/210551` 专属特效在官方CDN存活，同时已具备 1:1 导出面板 `challenge_goldendragon/panel_bg.png`。",
            "swfs": ["interactext/holydragon/holydragon.swf", "interactext/holydragon/holydragon_res.swf", "newactivityext/newact20140801/goldendragonevolu/goldendragonevolu_fight.swf"],
            "previews": topic_images("challenge_goldendragon", "classic_pets", ["holydragon_res", "goldendragonevolu_fight"]),
        },
        {
            "id": "pet_suikong",
            "groupTag": "初代经典大BOSS",
            "title": "碎空终结者 BOSS 挑战 & 碎空超进化",
            "subtitle": "boss/bosstest_res + interactext/supersuikong (7阶突破)",
            "priority": "第二批",
            "era": "2013 经典期 (#471 / Boss 70471)",
            "rewardPet": pet_badge(471),
            "bossFaceId": 70471,
            "hasOfficialFormation": False,
            "hasGiantBoss": True,
            "hasMinigame": False,
            "formationIds": [],
            "stages": [
                "威震号经典大BOSS战：飞行系单体大BOSS (faceId 70470/70471)，免疫持续伤害与控制，限定次数累计打出11万+总伤",
                "碎空超进化 (supersuikong)：7阶连续突破挑战（原版败退需钻石保级，单机版去付费保留7阶递进破阵）",
            ],
            "mechanics": "原版代表性「高伤累计型单BOSS战」，免疫DOT/控制迫使玩家使用直伤爆发与闪避/复活拖回合（暗影所罗+热血梦梦经典组合）。",
            "swfs": ["boss/bosstest_res.swf", "boss/bossservice_res.swf", "interactext/supersuikong/supersuikong_res.swf", "interactext/supersuikong/supersuikong_pet.swf"],
            "previews": topic_images("challenge_suikong", "classic_pets", ["supersuikong_res", "supersuikong_pet"]) + find_thumbs("boss_system", ["bosstest_res", "bossservice_res"]),
        },
        {
            "id": "pet_dreamteam",
            "groupTag": "经典趣味获得 · 6宠全集",
            "title": "精灵梦之队（热血/哆啦/爱心/炼金/暗黑/超能）",
            "subtitle": "interactext/dreamteam* + supermengmeng + dreammonster",
            "priority": "⭐ 趣味玩法标杆",
            "era": "2012–2013 经典期 (#192–#215)",
            "rewardPet": pet_badge(193),
            "bossFaceId": 0,
            "hasOfficialFormation": True,
            "hasGiantBoss": False,
            "hasMinigame": True,
            "formationIds": ["farmguard_3", "shikong_1", "xiuertest_3"],
            "stages": [
                "热血梦梦：与杰伦猜拳小游戏 + 收集红水晶，20级小梦进化",
                "哆啦梦梦：采集绿水晶 + 发明研发小游戏，20级小梦进化",
                "爱心梦梦：收集粉水晶 + 爱心互动，20级小梦进化",
                "炼金梦梦：购买点金棒趣味炼金收集水晶，20级小梦进化",
                "暗黑梦梦：暗黑塔罗牌占卜小游戏，20级小梦进化",
                "超能梦梦：集齐前5只梦梦后唤醒超能力量 6 次终极进化；另有「挑战梦魔」副本",
            ],
            "mechanics": "不需要大数值碾压，而是把「20级小梦 + 5种轻量趣味小游戏/收集 + 集齐联动解锁第6只」串成完整收集线，极适合单机前中期调剂节奏！",
            "swfs": ["interactext/dreamteamhotblood.swf", "interactext/dreamteaminvent.swf", "interactext/dreamteamheart.swf", "interactext/dreamteamlianjin.swf", "interactext/dreamteamdark.swf", "interactext/supermengmeng/supermengmeng_res.swf"],
            "previews": topic_images(None, "classic_pets", ["dreamteamhotblood", "dreamteaminvent", "dreamteamheart", "dreamteamlianjin", "dreamteamdark", "supermengmeng_res", "dreammonster"]),
        },
        {
            "id": "pet_xingge_luosa",
            "groupTag": "经典奥义/机制挑战",
            "title": "奥义星格 (雷神殿) & 奥义洛萨 (洛萨神殿)",
            "subtitle": "aoyixingge / superxingge + aoyiluosa / superluosa",
            "priority": "第二批",
            "era": "2013–2015 经典期 (#76 / #314)",
            "rewardPet": pet_badge(76),
            "bossFaceId": 0,
            "hasOfficialFormation": False,
            "hasGiantBoss": True,
            "hasMinigame": False,
            "formationIds": [],
            "stages": [
                "奥义星格：连战不可换阵规则 + 超进化 4×4 关（官方主宠 逊雷/光明狮王/巴特雷/星格）+ 3层雷神之力Buff",
                "奥义洛萨：1/2/4/8 巨岩特殊机制（星沉巨岩免疫1.5W以下伤害；天崩巨岩攻击自爆必死）",
                "超进化洛萨：创新血条机制 BOSS 60点血，我方每阵亡1只影响5点血，「1只不死」成就！",
            ],
            "mechanics": "极其出色的机制设计参考：规则词条（免疫低伤阈值、自爆同归、不死计数、连战锁阵）完全可以抽象为通用 ChallengeRuleModifier！",
            "swfs": ["interactext/aoyixingge/aoyixingge_res.swf", "newactivityext/newact20140822/superxingge/mainpanel.swf", "interactext/aoyiluosa/aoyiluosa_res.swf", "newactivityext/newact20150306/superluosa/SLS_Battle.swf"],
            "previews": topic_images("challenge_xingge", "classic_pets", ["aoyixingge_res", "superxingge__mainpanel"]) + topic_images("challenge_luosa", "classic_pets", ["aoyiluosa_res", "sls_battle", "sls_res"]),
        },
        {
            "id": "pet_four_beasts",
            "groupTag": "经典四圣兽",
            "title": "四圣兽挑战（青龙 / 朱雀 / 玄武 / 白虎）",
            "subtitle": "qinglongchallenge + zhuquechallenge + xuanwuchallenge + superbaihu",
            "priority": "第三批",
            "era": "2014 经典期",
            "rewardPet": pet_badge(1272),
            "bossFaceId": 0,
            "hasOfficialFormation": False,
            "hasGiantBoss": True,
            "hasMinigame": False,
            "formationIds": [],
            "stages": [
                "玄武：3大关（每关连胜3场）",
                "青龙：3阶段递进挑战（3+4+N关）",
                "朱雀：10层火焰试炼",
                "白虎：单体600万HP大BOSS(fightonebosscommon)；超进化3关「风之速/影之速/九天之速」(AS3给出全15只敌方宠ID)",
            ],
            "mechanics": "代表经典神兽多关阶梯挑战与高战力一键跳过机制（单机可直接保留阶梯破阵）。",
            "swfs": ["interactext/activity20140509/xuanwuchallenge/xuanwuchallenge_res.swf", "interactext/activity20140606/zhuquechallenge/zhuquechallenge.swf", "interactext/activity20140704/qinglongchallenge/qinglongchallenge.swf", "newactivityext/newact20150717/superbaihu/superbaihu_main.swf"],
            "previews": topic_images(None, "classic_pets", ["xuanwuchallenge_res", "superbaihu_main", "zhuquechallenge", "qinglongchallenge"]),
        },
        {
            "id": "pet_towers",
            "groupTag": "经典爬塔与迷宫",
            "title": "经典爬塔群（梦想三重塔 / 镜像之塔 / 雷霆塔 / 星神迷宫 / 勇者之塔）",
            "subtitle": "tripletower + mirrortower + thundertower + stargodmaze + warriortowernew",
            "priority": "第三批",
            "era": "2012–2017",
            "rewardPet": pet_badge(713),
            "bossFaceId": 0,
            "hasOfficialFormation": True,
            "hasGiantBoss": False,
            "hasMinigame": True,
            "formationIds": [f"wt17_{i}" for i in range(4520, 4526)],
            "stages": [
                "梦想三重塔 (tripletower)：筑梦/追梦/圆梦 6层 + 内嵌小游戏，产出经典小天 (#713)",
                "镜像之塔 (mirrortower)：40层爬塔冲层挑战",
                "雷霆塔 (thundertower)：经典产出 暗(#307) & 明(#310)",
                "星神迷宫 (stargodmaze)：棋盘格子探索 + 躲怪路径计算 + 星神经验养成",
                "勇者之塔 (warriortowernew)：2017版内置30+完整敌方阵容与每层被动规则（极佳的爬塔架构参考）",
            ],
            "mechanics": "提供「线性爬塔 / 棋盘迷宫 / 每日养成塔」三类常驻循环玩法，和王者之路互补。",
            "swfs": ["interactext/tripletower/tripletower_res.swf", "interactext/tripletower/tripletower_game.swf", "interactext/mirrortower/mirrortower_res.swf", "thundertower/thundertower_res.swf", "interactext/stargodmaze/mainpanel_res.swf", "warriortowernew/warriortowernew_res.swf"],
            "previews": topic_images(None, "classic_pets", ["tripletower_res", "tripletower_game", "mirrortower_res", "mirrortower__challenge_res", "thundertower_res", "stargodmaze__mainpanel_res", "warriortowernew_res", "warriortower_res"]),
        },
        {
            "id": "boss_framework",
            "groupTag": "官方BOSS公共底层",
            "title": "官方通用单BOSS框架 & BOSS克星团队索引",
            "subtitle": "fightonebosscommon + bossservice + bossteamservice + challengeguide",
            "priority": "底层架构参考",
            "era": "2013–2021",
            "rewardPet": pet_badge(978),
            "bossFaceId": 70609,
            "hasOfficialFormation": False,
            "hasGiantBoss": True,
            "hasMinigame": False,
            "formationIds": [],
            "stages": [
                "fightonebosscommon：官方 XML 数据驱动的单体大BOSS挑战引擎（maxHp / 轮次 / 伤害阶梯奖励 / 祝福增伤）",
                "bossteamservice：官方 BOSS克星战队体系（忍者神喵队 / 心之战甲 / 战羊一族 / 马到成功队 / 学霸团队）",
                "challengeguide：官方全站挑战筛选索引面板（按难度/属性/精灵聚合跳转）",
            ],
            "mechanics": "证明官方本身就是「底层数据驱动通用框架 + 顶部挑战导航索引 + 每宠差异化表现面板」三层架构！",
            "swfs": ["interactext/fightonebosscommon/fightonebosscommon.swf", "boss/bossservice_res.swf", "bossteam/bossteam_res20160115.swf", "challengeguide/challengeguide_main.swf"],
            "previews": find_thumbs("boss_system", ["bossservice_res", "bosstest_res", "bossteam_res", "challengeguide_main", "challengeguide_filter", "bossexchange_res", "common_challenge"]),
        },
    ]

    # 6. Minigames catalog (3 tiers: Embedded in Challenges, Classic Map GameKing 12, Arcade/Daily Classics)
    scene_cn = {
        "windbellcrossing": "风铃路口 (已开放!)",
        "petcenter": "精灵中心 (已开放!)",
        "itemshop": "道具店 (已开放!)",
        "arena": "竞技场 (已开放!)",
        "iceark": "冰雪方舟",
        "stargodspace": "星神界",
        "olympicsquare": "奥林匹克广场",
        "fishingsea": "猎鱼海域",
        "": "活动/快捷入口",
    }
    minigames_catalog = [
        # Tier A: Map Classic GameKing (already mapped to scenes!)
        {"id": "mg_eb2", "tier": "map_classic", "title": "果宝爱吃豆", "swf": "game/eb2.swf", "scene": scene_cn["windbellcrossing"], "genre": "迷宫吃豆人 (Pac-Man)", "asCount": as3_stats.get("game__eb2.swf", {}).get("as_count", 26), "desc": "经典迷宫吃豆小游戏，含传送门/加速豆/穿墙术道具！挂在已开放的「风铃路口」，极适合做首批独立小游戏试跑。", "priority": "⭐ 首批试跑首选", "thumb": find_thumb("minigames", "game__eb2")},
        {"id": "mg_gamellk", "tier": "map_classic", "title": "精灵连连看", "swf": "game/gamellk.swf", "scene": scene_cn["petcenter"], "genre": "连连看消除", "asCount": 0, "desc": "挂在已开放的「精灵中心」，经典精灵头像连连看，Unity UI 复刻成本极低、上手零门槛。", "priority": "⭐ 首批试跑首选", "thumb": find_thumb("minigames", "game__gamellk")},
        {"id": "mg_matchthree", "tier": "map_classic", "title": "精灵密码 (三消)", "swf": "game/matchthree.swf", "scene": scene_cn["itemshop"], "genre": "经典三消 (Match-3)", "asCount": as3_stats.get("game__matchthree.swf", {}).get("as_count", 34), "desc": "挂在已开放的「道具店」，经典奥奇精灵宝石三消，可顺手产出金币与经验果。", "priority": "⭐ 首批试跑推荐", "thumb": find_thumb("minigames", "game__matchthree")},
        {"id": "mg_fightinggame", "tier": "map_classic", "title": "绝绝闯天关", "swf": "game/fightinggame.swf", "scene": scene_cn["iceark"], "genre": "横版动作闯关", "asCount": as3_stats.get("game__fightinggame.swf", {}).get("as_count", 53), "desc": "经典热门动作小游戏（GameKing HOT），高人气童年回忆。", "priority": "第二批", "thumb": find_thumb("minigames", "game__fightinggame")},
        {"id": "mg_pickstar", "tier": "map_classic", "title": "摘星高手", "swf": "game/pickstar.swf", "scene": scene_cn["stargodspace"], "genre": "敏捷接物/摘星", "asCount": as3_stats.get("game__pickstar.swf", {}).get("as_count", 21), "desc": "星神界经典热门小游戏，可顺手产出星神经验/星元。", "priority": "第二批", "thumb": find_thumb("minigames", "game__pickstar")},
        {"id": "mg_flyjielun", "tier": "map_classic", "title": "飞天杰伦", "swf": "game/flyjielun.swf", "scene": scene_cn["arena"], "genre": "敏捷飞行躲避", "asCount": as3_stats.get("game__flyjielun.swf", {}).get("as_count", 21), "desc": "挂在「竞技场」的经典敏捷飞行小游戏。", "priority": "第二批", "thumb": find_thumb("minigames", "game__flyjielun")},
        {"id": "mg_skateboard", "tier": "map_classic", "title": "极限滑板", "swf": "game/skateboard.swf", "scene": scene_cn["olympicsquare"], "genre": "横版跑酷跳跃", "asCount": as3_stats.get("game__skateboard.swf", {}).get("as_count", 23), "desc": "奥林匹克广场经典三件套之一。", "priority": "第三批", "thumb": find_thumb("minigames", "game__skateboard")},
        {"id": "mg_hurdle", "tier": "map_classic", "title": "飞人跨栏", "swf": "game/hurdle.swf", "scene": scene_cn["olympicsquare"], "genre": "节奏跨栏", "asCount": as3_stats.get("game__hurdle.swf", {}).get("as_count", 19), "desc": "奥林匹克广场经典跨栏小游戏。", "priority": "第三批", "thumb": find_thumb("minigames", "game__hurdle")},
        {"id": "mg_skyflyer", "tier": "map_classic", "title": "冲上云霄", "swf": "game/skyflyer.swf", "scene": scene_cn["olympicsquare"], "genre": "弹射/升空敏捷", "asCount": as3_stats.get("game__skyflyer.swf", {}).get("as_count", 18), "desc": "奥林匹克广场经典升空小游戏。", "priority": "第三批", "thumb": find_thumb("minigames", "game__skyflyer")},
        {"id": "mg_hitbrick", "tier": "map_classic", "title": "奥奇打砖块", "swf": "game/hitbrick.swf", "scene": "GameService 内置", "genre": "打砖块 (Breakout)", "asCount": 0, "desc": "反编译 gameservice.swf 发现的隐藏经典小游戏！", "priority": "第二批", "thumb": find_thumb("minigames", "game__hitbrick")},
        {"id": "mg_zuma", "tier": "map_classic", "title": "奥奇祖玛", "swf": "game/zuma.swf", "scene": "GameService 内置", "genre": "轨道消球 (Zuma)", "asCount": 0, "desc": "反编译 gameservice.swf 发现的经典祖玛小游戏！", "priority": "第三批", "thumb": find_thumb("minigames", "game__zuma")},
        {"id": "mg_kongfupenguin", "tier": "map_classic", "title": "功夫企鹅", "swf": "newact20141212/kongfupenguin", "scene": "GameKing 推荐位", "genre": "弹射飞行养成", "asCount": as3_stats.get("newactivityext__newact20141212__kongfupenguin__kongfupenguin.swf", {}).get("as_count", 108), "desc": "超高人气养成弹射小游戏（含胖子史瑞克/气球鲁鲁旦道具升级与兑换商店）。", "priority": "第二批", "thumb": find_thumb("minigames", "kongfupenguin_game") or find_thumb("minigames", "kongfupenguin_res")},

        # Tier B: Embedded inside Pet Challenges
        {"id": "mg_emb_xiaoyan", "tier": "embedded", "title": "小炎 8×6 碎片收集小游戏", "swf": "interactext/getxiaoyan/getxiaoyan_game_res.swf", "scene": "小炎获得挑战内嵌", "genre": "8×6 网格翻牌/匹配", "asCount": 18, "desc": "嵌入在小炎获得挑战面板中，8×6 棋盘收集头盔/身/翼/足/尾 5 种龙炎部件碎片。", "priority": "⭐ 挑战内嵌首跑", "thumb": find_thumb("five_kings", "getxiaoyan_game_res")},
        {"id": "mg_emb_arui", "tier": "embedded", "title": "阿瑞接果子小游戏", "swf": "interactext/aruiprevolve/aruigame_res.swf", "scene": "阿瑞获得挑战内嵌", "genre": "左右接物躲避", "asCount": 19, "desc": "控制阿瑞接肥肥果/坚韧之果/瘦身果/力量之果，逻辑极简、趣味十足！", "priority": "⭐ 挑战内嵌首跑", "thumb": find_thumb("five_kings", "aruigame_res")},
        {"id": "mg_emb_dishitian", "tier": "embedded", "title": "帝释天力量/智慧试炼小游戏", "swf": "interactext/getdishitian/panel/gamepanel_res.swf", "scene": "帝释天获得挑战内嵌", "genre": "专属试炼小游戏", "asCount": 39, "desc": "嵌入在帝释天获得流程中，完成后增加力量与智慧值并解锁三大专属超杀分支。", "priority": "第二批", "thumb": find_thumb("five_kings", "getdishitian__panel__gamepanel_res")},
        {"id": "mg_emb_dream", "tier": "embedded", "title": "梦之队 5 合 1 趣味小游戏", "swf": "interactext/dreamteam*.swf", "scene": "梦幻岛五大梦梦岛", "genre": "猜拳 / 发明 / 炼金 / 占卜", "asCount": 104, "desc": "热血猜拳、哆啦绿水晶研发、炼金点金棒、暗黑塔罗牌占卜——每只梦梦一种轻量微交互！", "priority": "⭐ 趣味玩法标杆", "thumb": find_thumb("classic_pets", "dreamteamhotblood")},
        {"id": "mg_emb_tripletower", "tier": "embedded", "title": "梦想三重塔闯关小游戏", "swf": "interactext/tripletower/tripletower_game.swf", "scene": "盛典乐园 (小天获得)", "genre": "格子闯关收集", "asCount": 40, "desc": "梦想三重塔 6 层内嵌玩法，产出经典小天 (#713)。", "priority": "第三批", "thumb": find_thumb("classic_pets", "tripletower_game")},
        {"id": "mg_emb_spiraling", "tier": "embedded", "title": "精灵五合一试炼 (找不同/猜杯子/射球)", "swf": "interactext/spiraling/*.swf", "scene": "经典活动内嵌", "genre": "找不同 / 三杯猜球 / 射击", "asCount": 0, "desc": "一套 SWF 囊括 5 种超经典微游戏 UI 模板（finddifferent / swapcup / shootball / listenmusic / question），可作为通用微游戏素材库！", "priority": "素材宝库", "thumb": find_thumb("minigames", "spiraling_res") or find_thumb("minigames", "spiraling_finddifferent_res")},

        # Tier C: Classic Daily / Arcade Minigames
        {"id": "mg_catchfish", "tier": "daily_arcade", "title": "捕鱼高手 (猎鱼海域)", "swf": "interactext/catchfish/catchfish.swf", "scene": scene_cn["fishingsea"], "genre": "炮台捕鱼街机", "asCount": 26, "desc": "童年最火爆的日常刷金币/道具玩法之一，含鱼群波次、能量大招与多种稀有鱼。", "priority": "第二批", "thumb": find_thumb("minigames", "catchfishscene_res") or find_thumb("minigames", "catchfishpanel_res")},
        {"id": "mg_earncoins", "tier": "daily_arcade", "title": "赚金币大富翁", "swf": "interactext/earncoins/earncoins.swf", "scene": "日常金币玩法", "genre": "掷骰大富翁 + 问答", "asCount": 26, "desc": "掷骰子走格 + 奥奇知识问答赢金币，单机经济系统极佳的日常金币来源。", "priority": "第二批", "thumb": find_thumb("minigames", "earncoins__panel__gamepanel_res") or find_thumb("minigames", "earncoins__panel__startpanel_res")},
        {"id": "mg_xiaonuogold", "tier": "daily_arcade", "title": "小诺聚金盆", "swf": "interactext/xiaonuocollectgold/*", "scene": "日常金币玩法", "genre": "接金币敏捷", "asCount": 13, "desc": "小诺专属接金币小游戏，画面可爱、规则轻量。", "priority": "第二批", "thumb": find_thumb("minigames", "xiaonuocollectgold__game_res") or find_thumb("minigames", "xiaonuocollectgold__panel_res")},
        {"id": "mg_expbomb", "tier": "daily_arcade", "title": "经验狂轰炸", "swf": "interactext/activity20140509/expcrazybomb/*", "scene": "日常经验玩法", "genre": "幸运数字轰炸", "asCount": 21, "desc": "经典日常刷经验小游戏，缓解单机练级枯燥感。", "priority": "第二批", "thumb": find_thumb("minigames", "expcrazybomb_res")},
        {"id": "mg_aircraft", "tier": "daily_arcade", "title": "奥奇雷霆战机 (打飞机)", "swf": "newact20150430/aircraftwar/*", "scene": "经典活动小游戏", "genre": "纵版弹幕射击 + 升级", "asCount": 60, "desc": "完整升级系统（生命/子弹/导弹/磁铁/激光/双倍积分）的经典纵版射击小游戏！", "priority": "第二批", "thumb": find_thumb("minigames", "aircraftwar_res") or find_thumb("minigames", "aircraftwar_game")},
        {"id": "mg_2048", "tier": "daily_arcade", "title": "奥奇 2048", "swf": "newact20140930/game2048/game2048_res.swf", "scene": "益智小游戏", "genre": "经典 2048 合成", "asCount": 0, "desc": "精灵头像版 2048，1 天即可在 Unity uGUI 无损复刻！", "priority": "⭐ 低垂果实", "thumb": find_thumb("minigames", "game2048_res")},
        {"id": "mg_tendrops", "tier": "daily_arcade", "title": "游乐中心 · 十滴水 & 桌球", "swf": "gamecenter/ext/{tendropsgame,snooke}", "scene": "游乐中心 (GameCenter)", "genre": "连锁爆破益智 / 桌球", "asCount": 65, "desc": "经典十滴水连锁爆破 + 斯诺克桌球，含完整游乐中心大厅 UI。", "priority": "第三批", "thumb": find_thumb("minigames", "gc_main") or find_thumb("minigames", "snooke_res")},
        {"id": "mg_swingjump", "tier": "daily_arcade", "title": "荡秋千 / 弹弓 / 跳跃 / 跑酷", "swf": "swingjump + slingshotgame + jumpergame + rungame", "scene": "经典休闲小游戏", "genre": "物理弹射 & 跑酷合集", "asCount": 96, "desc": "4 款经典休闲小游戏原包已全部落库，随时按需选型接入。", "priority": "第三批", "thumb": find_thumb("minigames", "swingjump_res") or find_thumb("minigames", "slingshotgame")},
    ]

    # 7. Giant Boss Forms (70xxx) & Boss-Buster Comparison Table (from OFFICIAL_RESOURCE_MAP.md)
    boss_forms = [
        {"pet": pet_badge(496), "bossFaceId": 70496, "bytes": "2.19 MB", "skills": "110496 / 210496", "cdnOk": True, "classicFinal": "突破之试 350万HP 单体大BOSS (限5次)", "note": "传奇诺亚专属大BOSS战斗外观，Flash 配置完整"},
        {"pet": pet_badge(512), "bossFaceId": 70512, "bytes": "86 KB", "skills": "120512 / 220512", "cdnOk": True, "classicFinal": "修尔超进化末关 / 五王连战 250万HP", "note": "特效前缀为 12/22，Flash 有独立外观配置"},
        {"pet": pet_badge(714), "bossFaceId": 70714, "bytes": "471 KB", "skills": "110714 / 210714", "cdnOk": True, "classicFinal": "救世之炼累计伤害大BOSS", "note": "Flash 有独立外观配置"},
        {"pet": pet_badge(739), "bossFaceId": 70739, "bytes": "229 KB", "skills": "110739 / 210739", "cdnOk": True, "classicFinal": "小炎进化四炼 7回合10万伤 / 五王连战 250万HP", "note": "Flash 有独立外观配置；小炎四炼官方主推忍者神喵队"},
        {"pet": pet_badge(1013), "bossFaceId": 71013, "bytes": "333 KB", "skills": "111013 / 211013", "cdnOk": True, "classicFinal": "拳之特训 125万HP / 超进化 520万HP", "note": "注意 H5 表技能列错位，需以 Flash 为准"},
        {"pet": pet_badge(551), "bossFaceId": 70551, "bytes": "659 KB", "skills": "110551 / 210551", "cdnOk": True, "classicFinal": "黄金龙塔第5关 大BOSS血条 (5次击破)", "note": "210551 神龙惊天劫；Flash 有 top_y=-150 / skill_scale=1.8 专用配置"},
        {"pet": pet_badge(471), "bossFaceId": 70471, "bytes": "2.89 MB", "skills": "110471 / 210471", "cdnOk": True, "classicFinal": "威震号核心 11万+ 累计伤害大BOSS", "note": "70470 与 70471 双版本均存在；免疫DOT与控制"},
    ]

    # 8. Raw SWF Inventory list for full visual browsing
    raw_swf_items: List[dict] = []
    group_labels = {
        "five_kings": "👑 五王挑战 SWF",
        "kingroad": "🗺️ 王者之路 SWF",
        "classic_pets": "🐉 经典精灵与爬塔 SWF",
        "boss_system": "👹 官方BOSS框架与引导 SWF",
        "minigames": "🎮 经典小游戏 SWF",
    }
    for grp, swf in swf_targets:
        tkey = f"{grp}/{swf.name}"
        tinfo = thumb_map.get(tkey, {})
        ast = as3_stats.get(swf.name, {})
        raw_swf_items.append({
            "group": grp,
            "groupLabel": group_labels.get(grp, grp),
            "name": swf.name,
            "shortPath": swf.stem.replace("__", "/"),
            "relPath": rel_from_repo(swf, repo),
            "kb": file_kb(swf),
            "src": tinfo.get("thumb", ""),
            "mode": tinfo.get("mode", ""),
            "w": tinfo.get("w", 0),
            "h": tinfo.get("h", 0),
            "asCount": ast.get("as_count", 0),
            "cnSample": " · ".join(ast.get("cn_strings", [])[:4]),
        })

    kingroad_swfs = [x for x in raw_swf_items if x["group"] == "kingroad"]
    baked_ok = sum(1 for x in raw_swf_items if x["src"])

    return {
        "generatedAt": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
        "summary": {
            "totalSwfs": len(raw_swf_items),
            "bakedPreviews": baked_ok,
            "fiveKingTopics": len(five_kings_topics),
            "kingRoadGuarders": len(kr_guarders),
            "classicPetTopics": len(classic_pet_topics),
            "minigamesCount": len(minigames_catalog),
            "officialFormations": len(formations),
            "singleBossConfigs": len(single_bosses),
        },
        "fiveKings": five_kings_topics,
        "kingRoad": {
            "guarders": kr_guarders,
            "swfs": kingroad_swfs,
        },
        "classicPets": classic_pet_topics,
        "minigames": minigames_catalog,
        "formations": formations,
        "singleBosses": single_bosses,
        "bossForms": boss_forms,
        "gameKingConfig": gameking_list,
        "rawSwfs": raw_swf_items,
    }


def write_challenge_hub(
    repo: Path,
    local_assets: Path,
    external_root: Path,
    hub_dir: Path,
    skip_thumbs: bool = False,
    max_workers: int = 6,
) -> dict:
    data = build_challenge_hub_data(
        repo=repo,
        local_assets=local_assets,
        external_root=external_root,
        hub_dir=hub_dir,
        skip_thumbs=skip_thumbs,
        max_workers=max_workers,
    )
    data_dir = hub_dir / "data"
    data_dir.mkdir(parents=True, exist_ok=True)
    out_js = data_dir / "challenge_index.js"
    payload = json.dumps(data, ensure_ascii=False, separators=(",", ":"))
    out_js.write_text("window.AOQI_CHALLENGE_HUB = " + payload + ";\n", encoding="utf-8")
    for fname in ("challenge_hub.html", "challenge_hub.js"):
        src = SCRIPT_DIR / fname
        if src.is_file():
            import shutil
            shutil.copyfile(src, hub_dir / fname)
    return data


def main() -> int:
    parser = argparse.ArgumentParser(description="Build Challenge System Hub data & SWF previews")
    parser.add_argument("--root", default=None)
    parser.add_argument("--skip-thumbs", action="store_true")
    parser.add_argument("--max-workers", type=int, default=6)
    args = parser.parse_args()

    t0 = time.time()
    repo, local_assets, external_root = audit.resolve_project_roots(args.root)
    hub_dir = local_assets / "asset_hub"
    data = write_challenge_hub(repo, local_assets, external_root, hub_dir, args.skip_thumbs, args.max_workers)
    s = data["summary"]
    print(f"[ChallengeHub] Built in {time.time() - t0:.1f}s: "
          f"SWFs={s['totalSwfs']} (baked={s['bakedPreviews']}), "
          f"Formations={s['officialFormations']}, KingRoad={s['kingRoadGuarders']}, "
          f"Minigames={s['minigamesCount']}, SingleBosses={s['singleBossConfigs']}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
