#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Offline Static Asset Hub Generator for Aoqi-Restart.

Scans all 4 local asset layers (ExternalData active pack, LocalAssets raw cold
storage, official Flash manifest, official H5 manifest), enriches items with
local Chinese metadata tables, incrementally pre-bakes lightweight thumbnails
for key local .swf files using ffdec.jar, and emits a 100% offline file://
compatible HTML dashboard under gitignored LocalAssets/asset_hub/.

Usage:
  python .agents/skills/aoqi-asset-pipeline/scripts/build_asset_hub.py
  python .agents/skills/aoqi-asset-pipeline/scripts/build_asset_hub.py --skip-thumbs
  python .agents/skills/aoqi-asset-pipeline/scripts/build_asset_hub.py --max-workers 4
"""
from __future__ import annotations

import argparse
import concurrent.futures
import json
import os
import re
import shutil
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

# Reuse authoritative root/manifest helpers from audit_local_assets.py
SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import audit_local_assets as audit  # noqa: E402

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp", ".gif"}
AUDIO_EXTS = {".mp3", ".ogg", ".wav"}

UI_GROUP_LABELS = {
    "battle": "战斗 UI (battle)",
    "buyball": "买球弹窗 (buyball)",
    "cover": "封面与标题 (cover)",
    "cultivation_v1": "养成面板 V1 (cultivation_v1)",
    "currency": "货币图标 (currency)",
    "geniusreform": "天赋改造 (geniusreform)",
    "hover": "悬停与浮层 (hover)",
    "icons": "通用功能图标 (icons)",
    "itemshop": "道具店 (itemshop)",
    "kingroad": "王者之路 (kingroad)",
    "loading": "场景加载页 (loading)",
    "minimaps": "旧版小地图 (minimaps)",
    "prebattle": "战前准备 (海报/战斗背景) (prebattle)",
    "proficient": "学习力/精通 (proficient)",
    "qiqi": "奇奇助手 (qiqi)",
    "reward_modal": "奖励弹窗 (reward_modal)",
    "scene_name_movies": "入场地图名横幅 (scene_name_movies)",
    "tactics": "阵型与战术 (tactics)",
    "wildpet": "野怪特效与阴影 (wildpet)",
    "world_hud": "主城 HUD (world_hud)",
    "world_minimap": "区域小地图控件 (world_minimap)",
}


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


def load_cn_metadata(repo: Path, local_assets: Path) -> dict:
    """Load Chinese name lookups from local official JSON/XML configs."""
    h5 = local_assets / "raw" / "aoqi-h5"
    pets: Dict[int, dict] = {}
    pet_dict = audit.load_h5_pet_dict(local_assets)
    for k, v in pet_dict.items():
        if isinstance(v, list) and len(v) >= 2:
            try:
                pid = int(v[0])
            except Exception:
                continue
            pets[pid] = {
                "name": str(v[1] or ""),
                "source": str(v[5]) if len(v) > 5 and v[5] else "",
                "bio": str(v[6]) if len(v) > 6 and v[6] else "",
            }

    items: Dict[int, str] = {}
    item_p = h5 / "config" / "itemdata.json"
    if item_p.is_file():
        try:
            data = json.loads(item_p.read_text(encoding="utf-8", errors="replace"))
            if isinstance(data, dict):
                for k, v in data.items():
                    if isinstance(v, list) and len(v) >= 2:
                        items[int(k)] = str(v[1])
        except Exception:
            pass

    npcs: Dict[int, str] = {}
    npc_p = h5 / "config" / "npcconfig.json"
    if npc_p.is_file():
        try:
            data = json.loads(npc_p.read_text(encoding="utf-8", errors="replace"))
            npcmap = data.get("npcmap", {}) if isinstance(data, dict) else {}
            for k, v in npcmap.items():
                if str(k).isdigit():
                    npcs[int(k)] = str(v)
        except Exception:
            pass

    stargods: Dict[int, str] = {}
    sg_p = h5 / "config" / "stargodconfig.json"
    if sg_p.is_file():
        try:
            data = json.loads(sg_p.read_text(encoding="utf-8", errors="replace"))
            if isinstance(data, list):
                for row in data:
                    if isinstance(row, dict) and "defineId" in row:
                        stargods[int(row["defineId"])] = str(row.get("name", ""))
        except Exception:
            pass

    scenes: Dict[str, str] = {}
    xml_p = local_assets / "raw" / "aoqi-flash" / "client" / "flash_main_config.xml"
    if xml_p.is_file():
        try:
            tree = ET.parse(xml_p)
            rm = tree.find(".//roomMap")
            if rm is not None:
                for r in rm.findall("r"):
                    desc = (r.attrib.get("desc") or "").strip()
                    nm = (r.attrib.get("nm") or "").strip().lower()
                    swf = (r.attrib.get("swf") or "").strip().lower()
                    if desc:
                        if nm:
                            scenes[nm] = desc
                            scenes[f"scene_{nm}"] = desc
                        if swf:
                            scenes[swf] = desc
                            stem = swf.split("/")[-1]
                            scenes[stem] = desc
                            scenes[f"scene_{stem}"] = desc
        except Exception:
            pass

    active_maps: Dict[str, dict] = {}
    wm_p = repo / "Assets" / "_Project" / "Configs" / "world-maps.json"
    if wm_p.is_file():
        try:
            data = json.loads(wm_p.read_text(encoding="utf-8", errors="replace"))
            for m in data.get("maps", []):
                mid = str(m.get("id", "")).strip()
                mname = str(m.get("name", "")).strip()
                if mid:
                    active_maps[mid.lower()] = {"id": mid, "name": mname, "bgAsset": m.get("bgAsset", "")}
                    if mname:
                        scenes[mid.lower()] = mname
        except Exception:
            pass

    return {
        "pets": pets,
        "items": items,
        "npcs": npcs,
        "stargods": stargods,
        "scenes": scenes,
        "active_maps": active_maps,
    }


def is_meaningful_frame(im: Image.Image) -> bool:
    """Return True if an exported frame has real visual content (not empty/solid)."""
    rgba = im.convert("RGBA")
    w, h = rgba.size
    if w < 16 or h < 16:
        return False
    small = rgba.resize((min(w, 96), min(h, 96)), Image.BILINEAR)
    pixels = list(small.getdata())
    total = len(pixels)
    non_trans = [p for p in pixels if p[3] > 16]
    if len(non_trans) / total < 0.008:
        return False
    # Reject single solid background color (e.g., blank white/black stage)
    # Quantize to 16-step buckets to ignore minor antialias noise
    buckets = Counter((p[0] // 16, p[1] // 16, p[2] // 16) for p in non_trans)
    top_ratio = buckets.most_common(1)[0][1] / len(non_trans)
    if top_ratio > 0.985:
        return False
    return True


def fit_thumbnail(im: Image.Image, max_w: int = 360, max_h: int = 260, crop_alpha: bool = True) -> Image.Image:
    rgba = im.convert("RGBA")
    if crop_alpha:
        bbox = rgba.getbbox()
        if bbox:
            bw, bh = bbox[2] - bbox[0], bbox[3] - bbox[1]
            if bw >= 8 and bh >= 8:
                rgba = rgba.crop(bbox)
    rgba.thumbnail((max_w, max_h), Image.LANCZOS)
    return rgba


def make_collage(images: List[Image.Image], max_w: int = 360, max_h: int = 240) -> Image.Image:
    """Stitch up to 4 representative images into a crisp 2x2 preview tile."""
    canvas = Image.new("RGBA", (max_w, max_h), (18, 25, 38, 255))
    draw = ImageDraw.Draw(canvas)
    cell_w, cell_h = max_w // 2, max_h // 2
    draw.line([(cell_w, 0), (cell_w, max_h)], fill=(45, 58, 82, 255), width=1)
    draw.line([(0, cell_h), (max_w, cell_h)], fill=(45, 58, 82, 255), width=1)
    positions = [(0, 0), (cell_w, 0), (0, cell_h), (cell_w, cell_h)]
    for img, (ox, oy) in zip(images[:4], positions):
        tile = fit_thumbnail(img, cell_w - 10, cell_h - 10, crop_alpha=True)
        px = ox + (cell_w - tile.width) // 2
        py = oy + (cell_h - tile.height) // 2
        canvas.alpha_composite(tile, (px, py))
    return canvas


def bake_single_swf(
    swf_path: Path,
    out_png: Path,
    ffdec_jar: Path,
    max_w: int = 360,
    timeout_s: int = 22,
) -> Tuple[bool, str]:
    """Extract a representative visual thumbnail from a local SWF via 3-tier fallback."""
    out_png.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="aoqi_thumb_") as td:
        tmp = Path(td)

        # Tier 1: Main timeline frame 1 (fastest for scenes & stage panels)
        f_dir = tmp / "frame"
        f_dir.mkdir()
        try:
            subprocess.run(
                ["java", "-Xmx512m", "-jar", str(ffdec_jar), "-select", "1", "-export", "frame", str(f_dir), str(swf_path)],
                capture_output=True,
                timeout=timeout_s,
            )
        except Exception:
            pass

        frame_pngs = sorted(f_dir.rglob("*.png"))
        for fp in frame_pngs:
            try:
                with Image.open(fp) as im:
                    if is_meaningful_frame(im):
                        thumb = fit_thumbnail(im, max_w=max_w, max_h=260, crop_alpha=True)
                        thumb.save(out_png, "PNG", optimize=True)
                        return True, "frame1"
            except Exception:
                continue

        # Tier 2: Embedded bitmaps (very fast for *_res.swf UI libraries)
        i_dir = tmp / "image"
        i_dir.mkdir()
        try:
            subprocess.run(
                ["java", "-Xmx512m", "-jar", str(ffdec_jar), "-export", "image", str(i_dir), str(swf_path)],
                capture_output=True,
                timeout=timeout_s,
            )
        except Exception:
            pass

        cand_imgs: List[Tuple[int, Path]] = []
        for ip in i_dir.rglob("*"):
            if ip.suffix.lower() not in {".png", ".jpg", ".jpeg"}:
                continue
            w, h = image_size(ip)
            if w >= 24 and h >= 24:
                cand_imgs.append((w * h, ip))
        cand_imgs.sort(key=lambda x: x[0], reverse=True)
        if cand_imgs:
            loaded: List[Image.Image] = []
            for _, ip in cand_imgs[:6]:
                try:
                    with Image.open(ip) as im:
                        if is_meaningful_frame(im):
                            loaded.append(im.convert("RGBA").copy())
                            if len(loaded) >= 4:
                                break
                except Exception:
                    continue
            if loaded:
                # If a single large panel dominates, show it cleanly; otherwise show 2x2 collage
                if len(loaded) == 1 or (loaded[0].width >= 380 and loaded[0].height >= 220):
                    thumb = fit_thumbnail(loaded[0], max_w=max_w, max_h=260, crop_alpha=True)
                    thumb.save(out_png, "PNG", optimize=True)
                    return True, "image_main"
                collage = make_collage(loaded, max_w=max_w, max_h=240)
                collage.save(out_png, "PNG", optimize=True)
                return True, "image_collage"

        # Tier 3: First frame of exported sprites (handles pure-vector eggs/icons/items)
        s_dir = tmp / "sprite"
        s_dir.mkdir()
        try:
            subprocess.run(
                ["java", "-Xmx512m", "-jar", str(ffdec_jar), "-select", "1", "-export", "sprite", str(s_dir), str(swf_path)],
                capture_output=True,
                timeout=timeout_s,
            )
        except Exception:
            pass

        best_score = 0
        best_img: Optional[Image.Image] = None
        sprite_pngs = sorted(s_dir.rglob("*.png"))
        # Sort by file size descending so we inspect rich sprites first without scanning 500 tiny dots
        sprite_pngs.sort(key=lambda p: p.stat().st_size if p.exists() else 0, reverse=True)
        for sp in sprite_pngs[:24]:
            try:
                with Image.open(sp) as im:
                    rgba = im.convert("RGBA")
                    bbox = rgba.getbbox()
                    if not bbox:
                        continue
                    bw, bh = bbox[2] - bbox[0], bbox[3] - bbox[1]
                    score = bw * bh
                    if score > best_score and is_meaningful_frame(rgba):
                        best_score = score
                        best_img = rgba.crop(bbox).copy()
            except Exception:
                continue
        if best_img is not None:
            thumb = fit_thumbnail(best_img, max_w=max_w, max_h=260, crop_alpha=False)
            thumb.save(out_png, "PNG", optimize=True)
            return True, "sprite1"

    return False, "empty"


def collect_key_swfs(local_assets: Path) -> List[Tuple[str, Path]]:
    """Collect high-value local SWFs for incremental thumbnail pre-baking."""
    flash_raw = local_assets / "raw" / "aoqi-flash"
    targets: List[Tuple[str, Path]] = []
    specs = [
        ("scenes", flash_raw / "scenes", False),
        ("map_areas", flash_raw / "map_areas", False),
        ("ui_core", flash_raw / "ui_core", False),
        ("ui_panels", flash_raw / "ui_panels", False),
        ("loading", flash_raw / "loading", False),
        ("pethatch", flash_raw / "ui_panels" / "pethatch", False),
        ("dailytask", flash_raw / "ui_panels" / "dailytask", False),
        ("petegg", flash_raw / "petegg", False),
        ("items", flash_raw / "items", False),
        ("item_icons", flash_raw / "item_icons", False),
        ("stargod_icons", flash_raw / "stargod_icons", False),
        ("world_loop", flash_raw / "world_loop", False),
    ]
    for group, folder, recursive in specs:
        if not folder.is_dir():
            continue
        it = folder.rglob("*.swf") if recursive else folder.glob("*.swf")
        for swf in sorted(it):
            if swf.is_file():
                targets.append((group, swf))
    return targets


def bake_swf_thumbnails(
    local_assets: Path,
    hub_dir: Path,
    targets: List[Tuple[str, Path]],
    skip_thumbs: bool,
    max_workers: int,
    thumb_width: int,
) -> Dict[str, dict]:
    """Incrementally bake thumbnails with mtime/size cache. Returns map: rel_swf_key -> meta."""
    thumbs_dir = hub_dir / "thumbs"
    thumbs_dir.mkdir(parents=True, exist_ok=True)
    cache_path = thumbs_dir / "thumbs_cache.json"
    cache: Dict[str, dict] = {}
    if cache_path.is_file():
        try:
            cache = json.loads(cache_path.read_text(encoding="utf-8"))
        except Exception:
            cache = {}

    ffdec_jar = local_assets / "tools" / "ffdec" / "ffdec.jar"
    results: Dict[str, dict] = {}
    to_bake: List[Tuple[str, str, Path, Path, float, int]] = []

    for group, swf in targets:
        key = f"{group}/{swf.name}"
        out_png = thumbs_dir / group / f"{swf.stem}.png"
        st = swf.stat()
        mtime = round(st.st_mtime, 2)
        size = st.st_size
        cached = cache.get(key)
        if cached and cached.get("mtime") == mtime and cached.get("size") == size:
            if (cached.get("ok") and out_png.is_file()) or (not cached.get("ok")):
                results[key] = cached
                continue
        if skip_thumbs:
            if out_png.is_file():
                w, h = image_size(out_png)
                results[key] = {"ok": True, "mode": "cached", "thumb": rel_from_hub(out_png, hub_dir), "w": w, "h": h, "mtime": mtime, "size": size}
            else:
                results[key] = {"ok": False, "mode": "skipped", "thumb": "", "w": 0, "h": 0, "mtime": mtime, "size": size}
            continue
        to_bake.append((key, group, swf, out_png, mtime, size))

    if to_bake and ffdec_jar.is_file():
        t0 = time.time()
        print(f"[Thumbs] Baking {len(to_bake)} SWFs (workers={max_workers})...")
        done_cnt = 0
        ok_cnt = 0

        def worker(item):
            key, group, swf, out_png, mtime, size = item
            ok, mode = bake_single_swf(swf, out_png, ffdec_jar, max_w=thumb_width)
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
                done_cnt += 1
                if meta["ok"]:
                    ok_cnt += 1
                results[key] = meta
                cache[key] = meta
                if done_cnt % 25 == 0 or done_cnt == len(to_bake):
                    print(f"  progress: {done_cnt}/{len(to_bake)} (ok={ok_cnt}, elapsed={time.time()-t0:.1f}s)")

        cache_path.write_text(json.dumps(cache, ensure_ascii=False, indent=2), encoding="utf-8")
    elif to_bake and not ffdec_jar.is_file():
        print(f"[Thumbs] WARNING: ffdec.jar not found at {ffdec_jar}; skipping bake.")

    return results


def build_local_raw_lookup(local_assets: Path) -> Tuple[Set[str], Set[str]]:
    """Build fast filename stem sets to mark which official manifest entries exist locally."""
    flash_stems: Set[str] = set()
    flash_rel_keys: Set[str] = set()
    flash_dir = local_assets / "raw" / "aoqi-flash"
    if flash_dir.is_dir():
        for p in flash_dir.rglob("*.swf"):
            stem = p.stem.lower()
            flash_stems.add(stem)
            # Also normalize scene_xxx -> scene/xxx, map_area_xxx -> map/area/xxx
            if stem.startswith("scene_"):
                flash_rel_keys.add("scene/" + stem[6:])
            rel = p.relative_to(flash_dir).with_suffix("").as_posix().lower()
            flash_rel_keys.add(rel)

    h5_keys: Set[str] = set()
    h5_dir = local_assets / "raw" / "aoqi-h5"
    if h5_dir.is_dir():
        for p in h5_dir.rglob("*"):
            if p.is_file():
                h5_keys.add(p.name.lower())
                h5_keys.add(p.relative_to(h5_dir).as_posix().lower())
    return flash_stems | flash_rel_keys, h5_keys


def infer_cn_hint(path_str: str, meta: dict) -> str:
    low = path_str.lower()
    # Pet IDs
    m = re.search(r"(?:peticon|action|effect100|effect200)(\d+)", low)
    if m:
        raw_num = m.group(1)
        pid = int(raw_num)
        if low.find("effect100") >= 0 and pid >= 100000:
            pid -= 100000
        elif low.find("effect200") >= 0 and pid >= 200000:
            pid -= 200000
        p = meta["pets"].get(pid)
        if p and p.get("name"):
            return p["name"]
    # NPC IDs
    m = re.search(r"npcview/npc(\d+)", low)
    if m:
        name = meta["npcs"].get(int(m.group(1)))
        if name:
            return f"NPC:{name}"
    # Item IDs
    m = re.search(r"item/view(\d+)", low)
    if m:
        name = meta["items"].get(int(m.group(1)))
        if name:
            return f"道具:{name}"
    # Scene names
    if low.startswith("scene/"):
        stem = low.split("/", 1)[1]
        sc = meta["scenes"].get(low) or meta["scenes"].get(stem)
        if sc:
            return f"场景:{sc}"
    return ""


def infer_era_year(name: str, ver: str) -> int:
    m = re.search(r"newact(20\d{2})", name.lower())
    if m:
        return int(m.group(1))
    m = re.search(r"activity(20\d{2})", name.lower())
    if m:
        return int(m.group(1))
    if ver and len(ver) >= 4 and ver[:4].isdigit():
        y = int(ver[:4])
        if 2011 <= y <= 2030:
            return y
    return 0


def load_picker_folders(repo: Path, hub_dir: Path) -> Tuple[List[dict], List[dict]]:
    """Keep locally curated UI groups on refresh, independently of the bulk exporter."""
    groups, items = [], []
    for path in sorted((hub_dir / "ui_picker").glob("*/manifest.json")):
        try:
            manifest = json.loads(path.read_text(encoding="utf-8"))
        except (ValueError, OSError) as exc:
            print(f"[UI picker] {path}: {exc}")
            continue
        gid = manifest.get("groupId", "")
        if not re.fullmatch(r"work:ui_picker_[a-z0-9_]+", gid) or not manifest.get("groupLabel"):
            continue
        start = len(items)
        for i, entry in enumerate(manifest.get("items", [])):
            fp = path.parent / entry["file"]
            if fp.parent != path.parent or fp.suffix.lower() not in IMAGE_EXTS or not fp.is_file():
                continue
            w, h = image_size(fp)
            items.append({
                "id": f"work_pick_{gid[len('work:ui_picker_'):]}_{i}",
                "name": fp.name, "group": gid, "layer": "ref",
                "src": rel_from_hub(fp, hub_dir), "relPath": rel_from_repo(fp, repo),
                "w": w, "h": h, "kb": file_kb(fp), "label": entry.get("label", fp.stem),
            })
        if len(items) > start:
            groups.append({"id": gid, "label": manifest["groupLabel"], "layer": "ref",
                           "count": len(items) - start})
    return groups, items


def build_index(repo: Path, local_assets: Path, external_root: Path, hub_dir: Path, skip_thumbs: bool, max_workers: int, thumb_width: int) -> dict:
    base_pack = external_root / "packs" / "base"
    meta = load_cn_metadata(repo, local_assets)
    roster = audit.load_project_roster(repo)
    fallbacks = audit.load_progression_fallbacks(repo)

    # 1. Bake / load thumbnails for key SWFs
    key_swfs = collect_key_swfs(local_assets)
    thumb_map = bake_swf_thumbnails(local_assets, hub_dir, key_swfs, skip_thumbs, max_workers, thumb_width)
    baked_ok = sum(1 for v in thumb_map.values() if v.get("ok"))

    # 2. Existing specialized HTML galleries
    gallery_candidates = [
        ("星神全版本图鉴 (215面板+363按钮)", local_assets / "work" / "stargod_all_versions" / "gallery" / "index.html", "V1/V2/V3 与历代星神活动完整面板及原装按钮切片"),
        ("战斗音效试听台 (v3)", local_assets / "work" / "battle_sound" / "round3" / "BattleSound-v3-pick.html", "普攻/超杀/暴击/格挡/闪避音效对比试听"),
        ("封面与 BGM 画廊", local_assets / "raw" / "curated_covers_and_bgm" / "gallery.html", "精选开屏海报与 BGM 试听"),
        ("存档卡设计台", local_assets / "raw" / "curated_covers_and_bgm" / "save_card_studio.html", "存档卡片样式预览"),
    ]
    existing_galleries = []
    for title, path, desc in gallery_candidates:
        if path.is_file():
            existing_galleries.append({
                "name": title,
                "href": rel_from_hub(path, hub_dir),
                "desc": desc,
            })

    # 3. UI Items (ExternalData/ui/*, collection, prologue, screenshots, + key Raw UI SWFs)
    ui_items: List[dict] = []
    ui_group_counts: Counter = Counter()
    ui_group_meta: Dict[str, dict] = {}

    def add_ui_group(gid: str, label: str, layer: str):
        if gid not in ui_group_meta:
            ui_group_meta[gid] = {"id": gid, "label": label, "layer": layer}

    ui_root = base_pack / "ui"
    if ui_root.is_dir():
        for sub in sorted(ui_root.iterdir()):
            if not sub.is_dir():
                continue
            gid = f"ui:{sub.name}"
            add_ui_group(gid, UI_GROUP_LABELS.get(sub.name, f"UI/{sub.name}"), "active")
            for p in sorted(sub.rglob("*")):
                if p.is_file() and p.suffix.lower() in IMAGE_EXTS:
                    w, h = image_size(p)
                    rel_sub = p.relative_to(sub).as_posix()
                    ui_items.append({
                        "id": f"act_ui_{len(ui_items)}",
                        "name": rel_sub,
                        "group": gid,
                        "layer": "active",
                        "src": rel_from_hub(p, hub_dir),
                        "relPath": rel_from_repo(p, repo),
                        "w": w,
                        "h": h,
                        "kb": file_kb(p),
                        "label": "",
                    })
                    ui_group_counts[gid] += 1

    # Collection & Prologue visuals
    for folder_name, gid, glabel in [
        ("collection", "extra:collection", "图鉴与捕获动效 (collection)"),
        ("prologue", "extra:prologue", "序章漫画与指引 (prologue)"),
    ]:
        fdir = base_pack / folder_name
        if fdir.is_dir():
            add_ui_group(gid, glabel, "active")
            for p in sorted(fdir.rglob("*")):
                if p.is_file() and p.suffix.lower() in IMAGE_EXTS:
                    w, h = image_size(p)
                    ui_items.append({
                        "id": f"act_ex_{len(ui_items)}",
                        "name": p.relative_to(fdir).as_posix(),
                        "group": gid,
                        "layer": "active",
                        "src": rel_from_hub(p, hub_dir),
                        "relPath": rel_from_repo(p, repo),
                        "w": w,
                        "h": h,
                        "kb": file_kb(p),
                        "label": "",
                    })
                    ui_group_counts[gid] += 1

    # Official Reference Screenshots
    ss_dir = local_assets / "screenshot"
    if ss_dir.is_dir():
        gid = "ref:screenshot"
        add_ui_group(gid, "📸 官方原版截图参考 (screenshot)", "ref")
        for p in sorted(ss_dir.rglob("*")):
            if p.is_file() and p.suffix.lower() in IMAGE_EXTS:
                w, h = image_size(p)
                ui_items.append({
                    "id": f"ref_ss_{len(ui_items)}",
                    "name": p.relative_to(ss_dir).as_posix(),
                    "group": gid,
                    "layer": "ref",
                    "src": rel_from_hub(p, hub_dir),
                    "relPath": rel_from_repo(p, repo),
                    "w": w,
                    "h": h,
                    "kb": file_kb(p),
                    "label": "官方参考截图",
                })
                ui_group_counts[gid] += 1

    # Curated Official GetPet / Common Dialog / Five Kings Scenes Showcase (static 2x PNG + animated GIF)
    ui_picker_dir = local_assets / "work" / "ui_picker"
    ui_picker_manifest_p = ui_picker_dir / "manifest.json"
    if ui_picker_manifest_p.is_file():
        try:
            picker_meta = json.loads(ui_picker_manifest_p.read_text(encoding="utf-8"))
        except Exception:
            picker_meta = {}
        picker_groups = [
            ("usercard", "usercard_showcase", "work:ui_picker_usercard", "👤 官方多版本人物面板精选 · 7套主题皮肤+迷你卡+试衣间"),
            ("getpet", "getpet_showcase", "work:ui_picker_getpet", "🎁 官方获得精灵与进化精选 · 新旧版+动态GIF"),
            ("dialog", "dialog_showcase", "work:ui_picker_dialog", "💬 官方通用弹窗与奖励汇总 · 新旧版+动态GIF"),
            ("scenes", "fiveking_scenes_showcase", "work:ui_picker_fiveking_scenes", "👑 五王经典地图与场景入口原画"),
        ]
        for mkey, subdir, gid, gtitle in picker_groups:
            folder = ui_picker_dir / subdir
            entries_m = picker_meta.get(mkey, [])
            if not folder.is_dir() or not entries_m:
                continue
            add_ui_group(gid, gtitle, "ref")
            for entry in entries_m:
                fp = folder / entry.get("file", "")
                if not fp.is_file():
                    continue
                w, h = image_size(fp)
                ui_items.append({
                    "id": f"work_pick_{mkey}_{len(ui_items)}",
                    "name": fp.name,
                    "group": gid,
                    "layer": "ref",
                    "src": rel_from_hub(fp, hub_dir),
                    "relPath": rel_from_repo(fp, repo),
                    "w": w,
                    "h": h,
                    "kb": file_kb(fp),
                    "label": entry.get("label", fp.stem),
                })
                ui_group_counts[gid] += 1

    # Synced curated UI picker folders living directly under LocalAssets/asset_hub/ui_picker/*/manifest.json
    hub_picker_dir = hub_dir / "ui_picker"
    if hub_picker_dir.is_dir():
        for mf in sorted(hub_picker_dir.glob("*/manifest.json")):
            try:
                mdata = json.loads(mf.read_text(encoding="utf-8"))
            except Exception:
                continue
            gid = mdata.get("groupId") or f"work:ui_picker_{mf.parent.name}"
            glabel = mdata.get("groupLabel") or f"🎨 UI 挑品 · {mf.parent.name}"
            glayer = mdata.get("layer") or "ref"
            items_m = mdata.get("items") or []
            if not items_m:
                continue
            add_ui_group(gid, glabel, glayer)
            for idx_m, entry in enumerate(items_m):
                fp = mf.parent / entry.get("file", "")
                if not fp.is_file():
                    continue
                w, h = image_size(fp)
                ui_items.append({
                    "id": f"hub_pick_{mf.parent.name}_{idx_m}",
                    "name": fp.name,
                    "group": gid,
                    "layer": glayer,
                    "src": rel_from_hub(fp, hub_dir),
                    "relPath": rel_from_repo(fp, repo),
                    "w": w,
                    "h": h,
                    "kb": file_kb(fp),
                    "label": entry.get("label", fp.stem),
                })
                ui_group_counts[gid] += 1

    # Official Loading Screen Unpacked Showcase — cleanly split into Battle Loading vs Scene/Game Loading
    loading_showcase_dir = local_assets / "work" / "loading_showcase"
    battle_style_labels = {
        0:  "元祖经典版 · BattleLoadingSprite_Res (loader_ext.swf · 51f电弧VS+攻略条)",
        1:  "style_01 最初的战斗 · 官方默认经典蓝耀星阵 (51f闪电VS · 100f进度条)",
        2:  "style_02 爆裂对决 · 热血漫画分镜对决 (48f炽焰斩击VS · 左右漫画立绘框)",
        3:  "style_03 决战云顶 · 云顶天宫双圆盘法阵 (60f炙焰VS)",
        4:  "style_04 璨金之巅 · 鎏金圣殿双擂台 (45f圣光VS)",
        5:  "style_05 冰淇淋酷浪 · 夏日海浪动态背景 (60f背景 + 28f清凉VS)",
        6:  "style_06 清风明月 · 满月青松荷花台·水墨对决 (59f动态背景 + 10f水墨VS)",
        7:  "style_07 新春热斗 · 空中仙山金瓦武斗台 (65f书法战字VS)",
        8:  "style_08 星海无垠 · 浩瀚银河星流 (80f动态星海 + 15f霓虹VS)",
        9:  "style_09 VIP12周年庆 · 周年庆典舞台 (157f超长动态背景 + 39f出发徽章)",
        10: "style_10 风暴裂隙 · 深蓝时空风暴漩涡 (106f超燃开战VS)",
        11: "style_11 鹤舞仙踪 · 水墨双仙鹤振翅·毛笔斗字 (30f动态水墨 + 75f斗字VS)",
        12: "style_12 13周年庆 · 荒漠古战场旗帜 (75f动态背景 + 75f火焰开战VS)",
        13: "style_13 悠然度假 · 夏日水上乐园西瓜擂台 (79f度假VS)",
        14: "style_14 14周年庆 · 梦幻云端城堡鎏金双船 (79f周年庆VS)",
        15: "style_15 神铸之刻 · 暗金星辰双神殿堂 (31f紫金开战VS)",
    }

    battle_loading_dir = loading_showcase_dir / "battle"
    if battle_loading_dir.is_dir():
        gid = "work:loading_battle"
        add_ui_group(gid, "⚔️ 官方战斗加载精选 · Flash 对战样式", "ref")
        for p in sorted(battle_loading_dir.rglob("*")):
            if p.is_file() and p.suffix.lower() in IMAGE_EXTS:
                w, h = image_size(p)
                fname = p.name
                if fname.startswith("demo_"):
                    lbl = "官方坐标实机站位示范 · 左 spLAvatar(170,395)男女小奥奇 vs 右 spRAvatar(790,395)"
                elif fname.startswith("battle_style_"):
                    m_st = re.search(r"battle_style_(\d+)", fname)
                    sid = int(m_st.group(1)) if m_st else -1
                    lbl = battle_style_labels.get(sid, f"官方 Flash 战斗加载样式 #{sid}")
                else:
                    lbl = "官方 Flash 战斗加载样式"
                ui_items.append({
                    "id": f"work_btl_load_{len(ui_items)}",
                    "name": p.relative_to(battle_loading_dir).as_posix(),
                    "group": gid,
                    "layer": "ref",
                    "src": rel_from_hub(p, hub_dir),
                    "relPath": rel_from_repo(p, repo),
                    "w": w,
                    "h": h,
                    "kb": file_kb(p),
                    "label": lbl,
                })
                ui_group_counts[gid] += 1

    scene_loading_dir = loading_showcase_dir / "scene"
    if scene_loading_dir.is_dir():
        gid = "work:loading_scene"
        add_ui_group(gid, "🌿 官方切换加载精选 · 场景/启动 Loading", "ref")
        for p in sorted(scene_loading_dir.rglob("*")):
            if p.is_file() and p.suffix.lower() in IMAGE_EXTS:
                w, h = image_size(p)
                fname = p.name
                if fname.startswith("scene_00_"):
                    lbl = "当前项目实机切换加载 · P001浮空奥奇城 + 2x小诺追苹果"
                elif fname.startswith("scene_01_"):
                    lbl = "官方无取消加载条 · 小诺追苹果 (loader_ext::LoadingSpriteWithoutCancle_Res)"
                elif fname.startswith("scene_02_"):
                    lbl = "官方带取消按钮加载条 (loader_ext::LoadingSpriteWithCancle_Res)"
                elif fname.startswith("scene_03_"):
                    lbl = "官方全屏启动加载框架 (loader_ext::FullScreenLoadingSprite_Res)"
                elif fname.startswith("scene_04_"):
                    lbl = "官方最新版启动全屏底图 (loader_bg.swf)"
                elif fname.startswith("scene_05_"):
                    lbl = "官方经典启动全屏底图01 (loader_bg01.swf)"
                elif fname.startswith("scene_06_"):
                    lbl = "官方加载页宣传动画组件 (loader_res.swf)"
                else:
                    lbl = "官方场景切换加载素材"
                ui_items.append({
                    "id": f"work_scn_load_{len(ui_items)}",
                    "name": p.relative_to(scene_loading_dir).as_posix(),
                    "group": gid,
                    "layer": "ref",
                    "src": rel_from_hub(p, hub_dir),
                    "relPath": rel_from_repo(p, repo),
                    "w": w,
                    "h": h,
                    "kb": file_kb(p),
                    "label": lbl,
                })
                ui_group_counts[gid] += 1

    # Key Raw UI / Item / Egg / Stargod SWFs
    raw_ui_group_labels = {
        "loading": "🟡 Raw SWF · 官方加载页 (loading)",
        "ui_core": "🟡 Raw SWF · 核心框架 (ui_core)",
        "ui_panels": "🟡 Raw SWF · 系统面板 (ui_panels)",
        "pethatch": "🟡 Raw SWF · 孵蛋器 (pethatch)",
        "dailytask": "🟡 Raw SWF · 每日任务 (dailytask)",
        "world_loop": "🟡 Raw SWF · 世界循环 (world_loop)",
        "petegg": "🟡 Raw SWF · Boss 精灵蛋 (petegg)",
        "items": "🟡 Raw SWF · 道具图标 (items)",
        "item_icons": "🟡 Raw SWF · 道具小图标 (item_icons)",
        "stargod_icons": "🟡 Raw SWF · 星神图标 (stargod_icons)",
    }
    for group, swf in key_swfs:
        if group not in raw_ui_group_labels:
            continue
        gid = f"raw:{group}"
        add_ui_group(gid, raw_ui_group_labels[group], "raw")
        tkey = f"{group}/{swf.name}"
        tinfo = thumb_map.get(tkey, {})
        # Enrich Chinese label for items/stargods
        cn_label = ""
        m_num = re.search(r"(\d+)", swf.stem)
        if group in ("items", "item_icons") and m_num:
            cn_label = meta["items"].get(int(m_num.group(1)), "")
        elif group == "stargod_icons" and m_num:
            cn_label = meta["stargods"].get(int(m_num.group(1)), "")
        ui_items.append({
            "id": f"raw_ui_{len(ui_items)}",
            "name": swf.name,
            "group": gid,
            "layer": "raw",
            "src": tinfo.get("thumb", ""),
            "relPath": rel_from_repo(swf, repo),
            "w": tinfo.get("w", 0),
            "h": tinfo.get("h", 0),
            "kb": file_kb(swf),
            "label": cn_label or (f"SWF ({tinfo.get('mode','')})" if tinfo.get("ok") else "SWF (无预览)"),
        })
        ui_group_counts[gid] += 1

    ui_groups = [
        {**ui_group_meta[gid], "count": ui_group_counts[gid]}
        for gid in ui_group_meta
        if ui_group_counts[gid] > 0
    ]

    # Prepend after indexing so existing items keep their selection IDs.
    local_groups, local_items = load_picker_folders(repo, hub_dir)
    ui_groups[:0] = local_groups
    ui_items[:0] = local_items

    # 4. Scenes & Minimaps
    scene_items: List[dict] = []
    active_map_stems: Set[str] = set()
    maps_dir = base_pack / "maps"
    if maps_dir.is_dir():
        for p in sorted(maps_dir.glob("*.png")):
            is_obs = p.stem.endswith("_obs")
            base_stem = p.stem[:-4] if is_obs else p.stem
            if not is_obs and not p.stem.endswith("_nameplate") and not p.stem.endswith("_lefei") and not p.stem.endswith("_longdi") and not p.stem.endswith("_linlinqi"):
                active_map_stems.add(base_stem.lower())
            w, h = image_size(p)
            cn_name = meta["scenes"].get(base_stem.lower(), "")
            scene_items.append({
                "id": f"sc_act_{len(scene_items)}",
                "name": p.name,
                "cnName": cn_name,
                "subTab": "active_map",
                "isObs": is_obs,
                "activeMatched": True,
                "src": rel_from_hub(p, hub_dir),
                "relPath": rel_from_repo(p, repo),
                "w": w,
                "h": h,
                "kb": file_kb(p),
            })
        # Also include baked FX clean plates (maps/fx/<map>/plate.png)
        fx_dir = maps_dir / "fx"
        if fx_dir.is_dir():
            for plate in sorted(fx_dir.glob("*/plate.png")):
                mkey = plate.parent.name.lower()
                active_map_stems.add(mkey)
                w, h = image_size(plate)
                cn_name = meta["scenes"].get(mkey, "")
                scene_items.append({
                    "id": f"sc_fx_{len(scene_items)}",
                    "name": f"fx/{plate.parent.name}/plate.png",
                    "cnName": f"{cn_name} (动态底板)" if cn_name else f"{plate.parent.name} (动态底板)",
                    "subTab": "active_map",
                    "isObs": False,
                    "activeMatched": True,
                    "src": rel_from_hub(plate, hub_dir),
                    "relPath": rel_from_repo(plate, repo),
                    "w": w,
                    "h": h,
                    "kb": file_kb(plate),
                })

    # World minimaps (18 clickable island areas)
    wmm_dir = base_pack / "ui" / "world_minimap"
    if wmm_dir.is_dir():
        for p in sorted(wmm_dir.rglob("*.png")):
            w, h = image_size(p)
            if w >= 300 and h >= 200:  # focus on main island map plates, skip tiny pill pieces
                scene_items.append({
                    "id": f"sc_mm_{len(scene_items)}",
                    "name": p.relative_to(wmm_dir).as_posix(),
                    "cnName": p.stem,
                    "subTab": "minimap",
                    "isObs": False,
                    "activeMatched": True,
                    "src": rel_from_hub(p, hub_dir),
                    "relPath": rel_from_repo(p, repo),
                    "w": w,
                    "h": h,
                    "kb": file_kb(p),
                })

    # Raw scene & map_area SWFs
    active_map_cn_names = {v["name"] for v in meta["active_maps"].values() if v.get("name")}
    for group, swf in key_swfs:
        if group not in ("scenes", "map_areas"):
            continue
        tkey = f"{group}/{swf.name}"
        tinfo = thumb_map.get(tkey, {})
        stem_low = swf.stem.lower()
        short = stem_low[6:] if stem_low.startswith("scene_") else stem_low
        cn_name = meta["scenes"].get(stem_low) or meta["scenes"].get(short) or ""
        matched = (short in active_map_stems) or (stem_low in active_map_stems) or (bool(cn_name) and cn_name in active_map_cn_names)
        scene_items.append({
            "id": f"sc_raw_{len(scene_items)}",
            "name": swf.name,
            "cnName": cn_name,
            "subTab": "raw_scene" if group == "scenes" else "raw_area",
            "isObs": False,
            "activeMatched": matched,
            "src": tinfo.get("thumb", ""),
            "relPath": rel_from_repo(swf, repo),
            "w": tinfo.get("w", 0),
            "h": tinfo.get("h", 0),
            "kb": file_kb(swf),
        })

    # 5. Pets & Roster Readiness
    units_dir = base_pack / "units"
    active_unit_ids: Set[int] = set()
    if units_dir.is_dir():
        for d in units_dir.iterdir():
            if d.is_dir() and d.name.isdigit():
                active_unit_ids.add(int(d.name))

    flash_raw = local_assets / "raw" / "aoqi-flash"
    h5_pets_dir = local_assets / "raw" / "aoqi-h5" / "pets"

    def scan_pet_ids(folder: Path, prefix: str, offset: int = 0) -> Set[int]:
        out: Set[int] = set()
        if not folder.is_dir():
            return out
        for f in folder.glob("*.swf"):
            m = re.match(rf"^{prefix}(\d+)$", f.stem.lower())
            if m:
                val = int(m.group(1))
                if offset and val >= offset:
                    val -= offset
                out.add(val)
        return out

    raw_actions = scan_pet_ids(flash_raw / "action", "action")
    raw_normals = scan_pet_ids(flash_raw / "effect_normal", "effect", 100000)
    raw_supers = scan_pet_ids(flash_raw / "effect_super", "effect", 200000)
    raw_peticons = scan_pet_ids(flash_raw / "peticon", "peticon")
    raw_h5_pets: Dict[int, Path] = {}
    if h5_pets_dir.is_dir():
        for d in h5_pets_dir.iterdir():
            if d.is_dir() and d.name.isdigit():
                imgs = [f for f in sorted(d.iterdir()) if f.is_file() and f.suffix.lower() in IMAGE_EXTS]
                if imgs:
                    # prefer static or fang
                    chosen = next((f for f in imgs if "static" in f.name.lower()), None) or next((f for f in imgs if "fang" in f.name.lower()), imgs[0])
                    raw_h5_pets[int(d.name)] = chosen

    all_local_pet_ids = sorted(
        active_unit_ids | set(roster.keys()) | raw_actions | raw_peticons | set(raw_h5_pets.keys())
    )
    pet_items: List[dict] = []
    for pid in all_local_pet_ids:
        r_entry = roster.get(pid, {})
        official_id = int(r_entry.get("officialPetId") or pid)
        cn_info = meta["pets"].get(official_id) or meta["pets"].get(pid) or {}
        name = str(r_entry.get("name") or cn_info.get("name") or f"精灵 #{pid}")

        udir = units_dir / str(pid)
        is_active = pid in active_unit_ids
        portrait_rel = ""
        icon_rel = ""
        super_rel = ""
        if is_active:
            for cand in ("portrait.png", "avatar.png"):
                if (udir / cand).is_file():
                    portrait_rel = rel_from_hub(udir / cand, hub_dir)
                    break
            if (udir / "avatar.png").is_file():
                icon_rel = rel_from_hub(udir / "avatar.png", hub_dir)
            if (udir / "super_name.png").is_file():
                super_rel = rel_from_hub(udir / "super_name.png", hub_dir)
        if not portrait_rel and official_id in raw_h5_pets:
            portrait_rel = rel_from_hub(raw_h5_pets[official_id], hub_dir)
        elif not portrait_rel and pid in raw_h5_pets:
            portrait_rel = rel_from_hub(raw_h5_pets[pid], hub_dir)

        has_action = (official_id in raw_actions) or (pid in raw_actions)
        has_normal = (official_id in raw_normals) or (pid in raw_normals)
        has_super = (official_id in raw_supers) or (pid in raw_supers)
        has_peticon = (official_id in raw_peticons) or (pid in raw_peticons)
        has_h5 = (official_id in raw_h5_pets) or (pid in raw_h5_pets)
        ready_to_pack = (not is_active) and has_action and (has_normal or has_super)

        pet_items.append({
            "id": pid,
            "officialId": official_id,
            "name": name,
            "inRoster": pid in roster,
            "isActive": is_active,
            "readyToPack": ready_to_pack,
            "classic": official_id <= 1100,
            "portrait": portrait_rel,
            "icon": icon_rel,
            "superName": super_rel,
            "source": cn_info.get("source", ""),
            "bio": cn_info.get("bio", ""),
            "flags": {
                "active": is_active,
                "action": has_action,
                "normal": has_normal,
                "super": has_super,
                "peticon": has_peticon,
                "h5": has_h5,
            },
            "relPath": rel_from_repo(udir, repo) if is_active else f"LocalAssets/raw/aoqi-flash/action/action{official_id}.swf",
        })

    # 6. Audio & Quest Media
    audio_items: List[dict] = []
    for adir, agroup in [
        (base_pack / "audio", "现役音频 (ExternalData/audio)"),
        (local_assets / "raw" / "curated_covers_and_bgm" / "bgm", "精选 BGM 候选 (curated)"),
    ]:
        if adir.is_dir():
            for p in sorted(adir.rglob("*")):
                if p.is_file() and p.suffix.lower() in AUDIO_EXTS:
                    audio_items.append({
                        "id": f"aud_{len(audio_items)}",
                        "name": p.relative_to(adir).as_posix(),
                        "group": agroup,
                        "src": rel_from_hub(p, hub_dir),
                        "relPath": rel_from_repo(p, repo),
                        "kb": file_kb(p),
                    })

    quest_items: List[dict] = []
    qdir = base_pack / "quest"
    if qdir.is_dir():
        for p in sorted(qdir.rglob("*")):
            if p.is_file() and p.suffix.lower() in IMAGE_EXTS:
                rel_q = p.relative_to(qdir).as_posix()
                top_part = rel_q.split("/")[0]
                if top_part == "portraits":
                    qgroup = "NPC 对话立绘 (portraits)"
                elif top_part.startswith("tp") or top_part.startswith("bg"):
                    qgroup = "剧情海报与背景 (tp/bg)"
                elif top_part.startswith("icon"):
                    qgroup = "章节图标 (icon)"
                else:
                    qgroup = "任务面板组件 (panel)"
                w, h = image_size(p)
                quest_items.append({
                    "id": f"q_{len(quest_items)}",
                    "name": rel_q,
                    "group": qgroup,
                    "src": rel_from_hub(p, hub_dir),
                    "relPath": rel_from_repo(p, repo),
                    "w": w,
                    "h": h,
                    "kb": file_kb(p),
                })

    # 7. Official Manifests (compact tuples)
    flash_release, flash_entries = audit.load_flash_manifest(local_assets)
    h5_entries = audit.load_h5_manifest(local_assets)
    local_flash_set, local_h5_set = build_local_raw_lookup(local_assets)

    flash_prefix_counter: Counter = Counter()
    flash_manifest_compact = []
    for n, v in flash_entries:
        prefix = n.split("/", 1)[0]
        flash_prefix_counter[prefix] += 1
        low = n.lower()
        stem = low.split("/")[-1]
        is_loc = 1 if (low in local_flash_set or stem in local_flash_set) else 0
        era = infer_era_year(n, v)
        hint = infer_cn_hint(n, meta)
        flash_manifest_compact.append([n, v, prefix, era, is_loc, hint])

    h5_prefix_counter: Counter = Counter()
    h5_manifest_compact = []
    for n, v in sorted(h5_entries.items()):
        prefix = n.split("/", 1)[0]
        h5_prefix_counter[prefix] += 1
        low = n.lower()
        fname = low.split("/")[-1]
        is_loc = 1 if (low in local_h5_set or fname in local_h5_set) else 0
        era = infer_era_year(n, str(v))
        hint = infer_cn_hint(n, meta)
        h5_manifest_compact.append([n, str(v), prefix, era, is_loc, hint])

    # 8. Module Progress Radar (Actionable Next-Step Matrix)
    def count_files(d: Path) -> int:
        return sum(1 for f in d.rglob("*") if f.is_file()) if d.is_dir() else 0

    active_total = count_files(base_pack)
    raw_total = count_files(local_assets / "raw")
    ready_to_pack_cnt = sum(1 for p in pet_items if p["readyToPack"])
    roster_covered = sum(1 for uid in roster if uid in active_unit_ids or fallbacks.get(uid) in active_unit_ids)

    modules = [
        {
            "title": "🏆 挑战系统与小游戏 (五王/王者之路/敌阵库)",
            "tag": "新专页 · 敌阵+选型",
            "active": count_files(base_pack / "collection" / "boss_panels") + count_files(base_pack / "ui" / "kingroad"),
            "raw": count_files(flash_raw / "challenges") + len(list((flash_raw / "ui_panels").glob("*kingroad*.swf"))),
            "remote": flash_prefix_counter.get("interactext", 0) + flash_prefix_counter.get("gamecenter", 0) + sum(1 for n, _ in flash_entries if n.startswith(("kingroad", "boss/", "game/"))),
            "hint": "已拉取五王/王者之路/经典精灵与爬塔/全部11款经典地图小游戏共200+官方SWF，反编译提取30+套官方9宫格敌方阵容与大BOSS血条配置，支持可视化查阵与架构选型",
            "jumpHref": "challenge_hub.html",
            "jumpTab": "overview",
            "jumpFilter": "",
        },
        {
            "title": "👗 纸片人系统 (历代版本 + 交互试衣)",
            "tag": "新专页 · 交互沙盒",
            "active": count_files(hub_dir / "paperdoll" / "skins") + count_files(hub_dir / "paperdoll" / "ridepets"),
            "raw": count_files(flash_raw / "paperdoll_all_versions"),
            "remote": flash_prefix_counter.get("skin", 0) + flash_prefix_counter.get("usercard", 0) + flash_prefix_counter.get("ridev2", 0) + flash_prefix_counter.get("robot", 0),
            "hint": "已全量拉取官方人物卡(7套皮肤)/更衣室/经典&潮流两代魔模/191飞行翅膀/V1&V2坐骑/奇奇6形态/跟随精灵，支持实时换装走飞骑与历代 UI 对比",
            "jumpHref": "paperdoll_hub.html",
            "jumpTab": "overview",
            "jumpFilter": "",
        },
        {
            "title": "王者之路 · 第 1 页",
            "tag": "热推下一步",
            "active": count_files(base_pack / "ui" / "kingroad"),
            "raw": len(list((flash_raw / "ui_panels").glob("*kingroad*.swf"))) + count_files(flash_raw / "petegg"),
            "remote": sum(1 for n, _ in flash_entries if n.startswith("kingroad")),
            "hint": f"UI 与 7 颗 Boss 蛋已就位；待将 5 只已拉齐守关宠 (61/64/67/70/322) 打包并接入 Stage B 破阵逻辑",
            "jumpTab": "ui",
            "jumpFilter": "ui:kingroad",
        },
        {
            "title": "主城与官方场景",
            "tag": "可扩新地图",
            "active": len(active_map_stems),
            "raw": count_files(flash_raw / "scenes"),
            "remote": flash_prefix_counter.get("scene", 0),
            "hint": f"现役 {len(active_map_stems)} 张主城已可走；本地已下载 {count_files(flash_raw / 'scenes')} 个官方场景 SWF 缩略图，可直接挑下一批解锁地图",
            "jumpTab": "scenes",
            "jumpFilter": "raw_scene",
        },
        {
            "title": "区域小地图 (18 岛屿)",
            "tag": "已可视化",
            "active": sum(1 for s in scene_items if s["subTab"] == "minimap"),
            "raw": count_files(flash_raw / "map_areas"),
            "remote": sum(1 for n, _ in flash_entries if n.startswith("map/")),
            "hint": "18 张岛屿小地图成品图已入包，可直接在场景页核对与补充传送节点",
            "jumpTab": "scenes",
            "jumpFilter": "minimap",
        },
        {
            "title": "🎬 战前准备系统 (海报/卡面/宣言/背景)",
            "tag": "15海报+27背景已实装",
            "active": count_files(base_pack / "ui" / "prebattle"),
            "raw": len(list((flash_raw / "loading").glob("battleloadingstyle_*.swf"))) + count_files(flash_raw / "prebattle"),
            "remote": 15 + 10 + 14 + 39,
            "hint": "独立一级页签！已实装15套真动态25fps海报+27套HD战斗场地背景+默认男女奥奇卡面+小诺追苹果进度条；其余卡面/宣言/小人已在底层预留槽位",
            "jumpTab": "prebattle",
            "jumpFilter": "posters",
        },
        {
            "title": "🌿 官方切换加载 (场景/启动 Loading)",
            "tag": "小诺追苹果+启动底图",
            "active": count_files(base_pack / "ui" / "loading" / "world_default"),
            "raw": len(list((flash_raw / "loading").glob("loader*.swf"))),
            "remote": 4,
            "hint": "场景切换与启动加载组件（P001 + 小诺追苹果、loader_bg 等）",
            "jumpTab": "ui",
            "jumpFilter": "work:loading_scene",
        },
        {
            "title": "核心 UI & 通用控件",
            "tag": "挑 UI 重点",
            "active": count_files(base_pack / "ui"),
            "raw": len(list((flash_raw / "ui_core").glob("*.swf"))) + len(list((flash_raw / "ui_panels").glob("*.swf"))),
            "remote": flash_prefix_counter.get("commonhud", 0) + flash_prefix_counter.get("interactext", 0),
            "hint": "支持切暗底/浅底/主城实景底图对比按钮亮度，避免过曝，随时加入选品单",
            "jumpTab": "ui",
            "jumpFilter": "all",
        },
        {
            "title": "精灵战斗包 & 图鉴",
            "tag": f"待打包 {ready_to_pack_cnt} 只" if ready_to_pack_cnt else "已齐",
            "active": len(active_unit_ids),
            "raw": len(raw_actions),
            "remote": flash_prefix_counter.get("battleaction", 0),
            "hint": f"名册覆盖 {roster_covered}/{len(roster)}；另有 {ready_to_pack_cnt} 只本地已拉齐动作/特效等待 pack_units.py 一键入包",
            "jumpTab": "pets",
            "jumpFilter": "ready",
        },
        {
            "title": "星神系统 (V1/V2/V3)",
            "tag": "全版本已拉",
            "active": 0,
            "raw": count_files(flash_raw / "stargod_all_versions") + count_files(flash_raw / "stargod_icons"),
            "remote": sum(1 for n, _ in flash_entries if "stargod" in n.lower()),
            "hint": "156 个历代 SWF 与 53 个星神图标已就位，顶部可直接打开 215 面板 + 363 按钮切片专题图鉴选型",
            "jumpTab": "ui",
            "jumpFilter": "raw:stargod_icons",
        },
        {
            "title": "孵蛋器 & 养成面板",
            "tag": "低垂果实",
            "active": count_files(base_pack / "ui" / "cultivation_v1") + count_files(base_pack / "ui" / "geniusreform") + count_files(base_pack / "ui" / "proficient"),
            "raw": count_files(flash_raw / "ui_panels" / "pethatch") + count_files(flash_raw / "petegg"),
            "remote": sum(1 for n, _ in flash_entries if n.startswith("pethatch/")),
            "hint": "孵蛋器 pethatch SWF + 7 颗王者 Boss 蛋已全量落库，和王者之路破阵掉蛋闭环天然绝配",
            "jumpTab": "ui",
            "jumpFilter": "raw:pethatch",
        },
        {
            "title": "主线剧情 & 海报",
            "tag": "资源丰厚",
            "active": count_files(base_pack / "quest"),
            "raw": count_files(flash_raw / "ui_panels" / "taskext") + count_files(flash_raw / "ui_panels" / "taskpanelres"),
            "remote": flash_prefix_counter.get("taskext", 0) + flash_prefix_counter.get("taskpanelres", 0),
            "hint": "神属前 371/372 剧情依赖已拉齐，剩余 51 张主线 tp 海报可随时批量导出",
            "jumpTab": "media",
            "jumpFilter": "quest",
        },
        {
            "title": "BGM 与战斗音效",
            "tag": "可在线试听",
            "active": count_files(base_pack / "audio"),
            "raw": count_files(flash_raw / "music") + count_files(local_assets / "raw" / "curated_covers_and_bgm" / "bgm"),
            "remote": flash_prefix_counter.get("music", 0),
            "hint": "可在「音频与剧情」页直接点播试听现役及候选 BGM/SFX",
            "jumpTab": "media",
            "jumpFilter": "audio",
        },
    ]

    preview_bg = ""
    for cand in (maps_dir / "fx" / "aoqi_square" / "plate.png", maps_dir / "aoqi_square.png", maps_dir / "stargod_hall.png"):
        if cand.is_file():
            preview_bg = rel_from_hub(cand, hub_dir)
            break

    # 8. Pre-Battle Preparation Suite (战前准备: 15 dynamic posters, 11 cardfaces, 14 barrages, 39 battlebgs, runners)
    prebattle_data = {
        "posters": [],
        "cardfaces": [],
        "barrages": [],
        "battlebgs": [],
        "runners": [],
        "barFrameSrc": "",
        "barFillSrc": "",
        "enemyDemoSrc": "",
    }
    pre_root = local_assets / "work" / "prebattle_showcase"
    pre_mf = pre_root / "prebattle_manifest.json"
    if pre_mf.is_file():
        try:
            raw_pre = json.loads(pre_mf.read_text(encoding="utf-8"))
            for section in ("posters", "cardfaces", "barrages", "battlebgs", "runners"):
                out_list = []
                for row in raw_pre.get(section, []):
                    item = dict(row)
                    rel_f = item.get("file", "")
                    fp = pre_root / rel_f if rel_f else None
                    item["src"] = rel_from_hub(fp, hub_dir) if (fp and fp.is_file()) else ""
                    if item.get("stillFile"):
                        sfp = pre_root / item["stillFile"]
                        item["stillSrc"] = rel_from_hub(sfp, hub_dir) if sfp.is_file() else ""
                    out_list.append(item)
                prebattle_data[section] = out_list
        except Exception as e:
            print(f"[WARN] Failed loading prebattle_manifest.json: {e}")

    for attr, cand in [
        ("barFrameSrc", pre_root / "runners" / "bar_frame.png"),
        ("barFillSrc", pre_root / "runners" / "bar_fill.png"),
        ("enemyDemoSrc", base_pack / "units" / "1001" / "portrait.png"),
    ]:
        if cand.is_file():
            prebattle_data[attr] = rel_from_hub(cand, hub_dir)

    return {
        "generatedAt": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
        "flashReleaseDate": flash_release,
        "summary": {
            "activeFiles": active_total,
            "activeUnits": len(active_unit_ids),
            "rosterCovered": roster_covered,
            "rosterTotal": len(roster),
            "rawFiles": raw_total,
            "bakedThumbs": baked_ok,
            "keySwfTotal": len(key_swfs),
            "flashManifestTotal": len(flash_manifest_compact),
            "h5ManifestTotal": len(h5_manifest_compact),
            "readyToPackPets": ready_to_pack_cnt,
        },
        "existingGalleries": existing_galleries,
        "modules": modules,
        "prebattle": prebattle_data,
        "uiGroups": ui_groups,
        "uiItems": ui_items,
        "sceneItems": scene_items,
        "petItems": pet_items,
        "audioItems": audio_items,
        "questItems": quest_items,
        "flashPrefixes": flash_prefix_counter.most_common(40),
        "h5Prefixes": h5_prefix_counter.most_common(30),
        "flashManifest": flash_manifest_compact,
        "h5Manifest": h5_manifest_compact,
        "previewBgMap": preview_bg,
    }


def build_feedback_studio(repo: Path, base: Path, hub: Path, pets: List[dict]) -> None:
    """Only index sprite coordinates. The page reads the local pack images in place."""
    project = repo / "Assets" / "_Project"

    def read(path: Path) -> dict:
        return json.loads(path.read_text(encoding="utf-8-sig"))

    def idle(folder: Path, name: str):
        atlas = folder / (name + ".json")
        image = folder / (name + ".png")
        if not atlas.is_file() or not image.is_file():
            return None
        clip = read(atlas).get("clips", {}).get("idle")
        if not clip or not clip.get("frames"):
            return None
        return {"image": rel_from_hub(image, hub), "height": clip["refHeight"],
                "frames": clip["frames"], "fps": clip["fps"]}

    battle = base / "ui" / "battle"
    config = project / "Resources" / "BattleFeedbackLayout.json"
    data = {"config": rel_from_hub(config, hub), "layout": read(config),
            "hud": rel_from_hub(battle / "hud_atlas.png", hub),
            "background": rel_from_hub(battle / "bg_default.png", hub),
            "sprites": {}, "units": []}
    if (battle / "hud_atlas.json").is_file():
        data["sprites"] = read(battle / "hud_atlas.json")["sprites"]
    visual = read(project / "Configs" / "battle-visual-config.json")
    settings = {row["unitId"]: row for row in visual["units"]}

    def clips(path: Path):
        if not path.is_file() or not path.with_suffix(".png").is_file():
            return {}
        image = rel_from_hub(path.with_suffix(".png"), hub)
        return {key: dict(clip, image=image) for key, clip in read(path)["clips"].items()}

    data["common"] = clips(base / "vfx/common/common_vfx_atlas.json")
    data["status"] = {**clips(base / "vfx/common/battle_status_up.json"),
                      **clips(base / "vfx/common/battle_status_down.json")}
    data["movies"] = {p.stem: clip for p in sorted((base / "vfx/battlemovies").glob("*.json"))
                      if (clip := clips(p).get("play"))}
    result = battle / "settlement_atlas.json"
    data["result"] = read(result)["sprites"] if result.is_file() else {}
    data["resultImage"] = rel_from_hub(result.with_suffix(".png"), hub)

    names = {pet["id"]: pet["name"] for pet in pets}
    for folder in sorted((base / "units").glob("*"), key=lambda path: path.name):
        if not folder.name.isdigit():
            continue
        uid = int(folder.name)
        try:
            normal = idle(folder, "actions_atlas")
            if normal:
                data["units"].append({"id": uid, "name": names.get(uid, "精灵"),
                                      "scale": settings.get(uid, {}).get("visualScale", 1), "normal": normal,
                                      "visual": settings.get(uid, {}),
                                      "actions": clips(folder / "actions_atlas.json"),
                                      "effects": clips(folder / "vfx_atlas.json"),
                                      "title": rel_from_hub(folder / "super_name.png", hub)
                                      if (folder / "super_name.png").is_file() else None,
                                      "avatar": rel_from_hub(folder / "avatar.png", hub)
                                      if (folder / "avatar.png").is_file() else None,
                                      "boss": idle(folder, "idle_hd")})
        except (OSError, ValueError, KeyError) as ex:
            print(f"Skipping incomplete battle atlas {uid}: {ex}", file=sys.stderr)
    payload = json.dumps(data, ensure_ascii=False, separators=(",", ":"))
    (hub / "data" / "battle_feedback.js").write_text("window.BATTLE = " + payload + ";\n", encoding="utf-8")
    for file in ("battle_feedback.html", "battle_gallery.js", "paperdoll_hub.html", "paperdoll_hub.js", "challenge_hub.html", "challenge_hub.js"):
        src_file = SCRIPT_DIR / file
        if src_file.is_file():
            shutil.copyfile(src_file, hub / file)


def install_sync_panel(hub: Path) -> None:
    for filename in ("sync_hub.py", "panel.html", "open_sync.command", "open_sync.bat"):
        target = hub / filename
        shutil.copyfile(SCRIPT_DIR / "sync_panel" / filename, target)
        if filename.endswith(".command") and os.name != "nt":
            target.chmod(0o755)


def main() -> int:
    parser = argparse.ArgumentParser(description="Build offline static Asset Hub HTML for Aoqi-Restart")
    parser.add_argument("--root", default=None, help="Explicit repo root")
    parser.add_argument("--skip-thumbs", action="store_true", help="Skip baking new SWF thumbnails (fast rebuild)")
    parser.add_argument("--max-workers", type=int, default=4, help="Parallel ffdec worker threads (default 4)")
    parser.add_argument("--thumb-width", type=int, default=360, help="Max thumbnail width in px (default 360)")
    args = parser.parse_args()

    t0 = time.time()
    repo, local_assets, external_root = audit.resolve_project_roots(args.root)
    hub_dir = local_assets / "asset_hub"
    data_dir = hub_dir / "data"
    data_dir.mkdir(parents=True, exist_ok=True)

    index_data = build_index(
        repo=repo,
        local_assets=local_assets,
        external_root=external_root,
        hub_dir=hub_dir,
        skip_thumbs=args.skip_thumbs,
        max_workers=max(1, args.max_workers),
        thumb_width=args.thumb_width,
    )

    # Write JS payload (window.AOQI_ASSET_INDEX = ...) for zero-CORS file:// loading
    js_path = data_dir / "asset_index.js"
    payload = json.dumps(index_data, ensure_ascii=False, separators=(",", ":"))
    js_path.write_text("window.AOQI_ASSET_INDEX = " + payload + ";\n", encoding="utf-8")

    # Copy HTML template into LocalAssets/asset_hub/index.html
    tpl_path = SCRIPT_DIR / "asset_hub_template.html"
    if not tpl_path.is_file():
        print(f"ERROR: Missing HTML template at {tpl_path}", file=sys.stderr)
        return 1
    out_html = hub_dir / "index.html"
    install_sync_panel(hub_dir)
    shutil.copyfile(tpl_path, out_html)
    build_feedback_studio(repo, external_root / "packs" / "base", hub_dir, index_data["petItems"])
    try:
        import build_challenge_hub
        build_challenge_hub.write_challenge_hub(
            repo=repo,
            local_assets=local_assets,
            external_root=external_root,
            hub_dir=hub_dir,
            skip_thumbs=args.skip_thumbs,
            max_workers=max(1, args.max_workers),
        )
    except Exception as ex:
        print(f"[ChallengeHub] WARNING: failed to refresh challenge_hub: {ex}", file=sys.stderr)

    # Generate 1-click Windows refresh helper
    bat_path = hub_dir / "refresh_hub.bat"
    rel_script = os.path.relpath(Path(__file__).resolve(), hub_dir)
    bat_content = (
        "@echo off\r\n"
        "chcp 65001 >nul\r\n"
        "cd /d \"%~dp0\"\r\n"
        "echo [Aoqi Asset Hub] Re-scanning local assets and baking any new SWF thumbnails...\r\n"
        f"python \"{rel_script}\"\r\n"
        "if errorlevel 1 (\r\n"
        "  echo Refresh failed.\r\n"
        "  pause\r\n"
        "  exit /b 1\r\n"
        ")\r\n"
        "echo Done! Opening index.html...\r\n"
        "start \"\" \"%~dp0index.html\"\r\n"
    )
    bat_path.write_text(bat_content, encoding="utf-8")

    s = index_data["summary"]
    print(f"\n=== Aoqi Asset Hub Built in {time.time() - t0:.1f}s ===")
    print(f"  HTML:       {out_html}")
    print(f"  Data JS:    {js_path} ({file_kb(js_path):.1f} KB)")
    print(f"  Active:     {s['activeFiles']} files | {s['activeUnits']} units (roster {s['rosterCovered']}/{s['rosterTotal']})")
    print(f"  UI items:   {len(index_data['uiItems'])} across {len(index_data['uiGroups'])} groups")
    print(f"  Scenes:     {len(index_data['sceneItems'])} | Pets: {len(index_data['petItems'])} (readyToPack={s['readyToPackPets']})")
    print(f"  Audio:      {len(index_data['audioItems'])} | Quest Media: {len(index_data['questItems'])}")
    print(f"  SWF Thumbs: {s['bakedThumbs']}/{s['keySwfTotal']} baked")
    print(f"  Manifests:  Flash={s['flashManifestTotal']} | H5={s['h5ManifestTotal']}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
