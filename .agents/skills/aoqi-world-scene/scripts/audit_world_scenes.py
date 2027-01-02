# -*- coding: utf-8 -*-
"""Live World Scene Auditor for Aoqi-Restart.

Validates all unlocked maps in Assets/_Project/Configs/world-maps.json and related
scene assets under ExternalData/packs/base/:
  1. Base bgAsset, obsAsset, bgmAsset existence.
  2. Spawn point walkability against <mapId>_obs.png (alpha < 0.35).
  3. Portal targets & bidirectional return closure.
  4. Region minimap coverage in area-minimaps.json.
  5. Dynamic scene FX manifest/atlases (maps/fx/<id>/manifest.json) & SceneNameBroadcast.
  6. Unified WorldHoverSign pairs (maps/signs/sign_*_{label,icon}.png).
  7. Outdoor wild-encounters.json walkability, 7-file units/{id}/ packs, and scenepet_{id}.png.

Usage:
  python .agents/skills/aoqi-world-scene/scripts/audit_world_scenes.py
  python .agents/skills/aoqi-world-scene/scripts/audit_world_scenes.py --map windbellcrossing
"""
import argparse
import json
import sys
from pathlib import Path
from PIL import Image

STAGE_W = 1920.0
STAGE_H = 1120.0
HALF_W = 9.6
HALF_H = 5.6
# These plates contain no static entrance. A missing timeline leaves an invisible button.
CHALLENGE_LOOPS = {
    "xingshenjiejindi": {"littlestrong": 32},
    "axiutower": {"xiuer_test": 165, "xiuer_gate": 14, "axiu_get": 136},
    "templeoflife": {"arui_get": 24, "arui_evolve": 25},
    "annealplatform": {"nuoya_statue": 33, "nuo_body": 1},
    "windbellcrossing": {"mi": 12},
    "yanspace": {"yan_li": 30, "yan_sparks": 49, "yan_qi": 30, "yan_jue": 30,
                 "yan_lian": 30, "yan_flame": 25, "yan_icon": 1},
    "trainingcamp": {"camp_light": 40, "camp_tower": 50, "t_master": 78},
    "aoqipracticeroom": {"aoqi_left": 10, "aoqi_center": 10, "aoqi_portal": 50, "aoqi_rays": 49, "aoqi_spark": 13},
    "practiceroom": {"practice_center": 26, "practice_book": 26, "practice_light0": 16,
                     "practice_light1": 16, "practice_light2": 16, "practice_light3": 16},
}
REQUIRED_UNIT_FILES = (
    "actions_atlas.json",
    "actions_atlas.png",
    "avatar.png",
    "portrait.png",
    "super_name.png",
    "vfx_atlas.json",
    "vfx_atlas.png",
)


def resolve_roots():
    repo = Path(__file__).resolve().parents[4]
    ext = repo / "ExternalData"
    ov = repo / "external_root.txt"
    if ov.is_file():
        raw = ov.read_text(encoding="utf-8", errors="ignore").strip()
        if raw:
            cand = Path(raw)
            if not cand.is_absolute():
                cand = (repo / cand).resolve()
            if cand.is_dir():
                ext = cand
    return repo, ext / "packs" / "base"


def world_to_obs_alpha(obs_img, wx, wy):
    u = max(0.0, min(1.0, (wx + HALF_W) / (HALF_W * 2.0)))
    v = max(0.0, min(1.0, (wy + HALF_H) / (HALF_H * 2.0)))
    px = max(0, min(obs_img.width - 1, round(u * (obs_img.width - 1))))
    # Unity Texture2D v=0 is bottom; PIL y=0 is top
    py = max(0, min(obs_img.height - 1, round((1.0 - v) * (obs_img.height - 1))))
    return obs_img.getpixel((px, py))[3] / 255.0


def stage_to_world(sx, sy):
    return (sx - STAGE_W * 0.5) / 100.0, (STAGE_H * 0.5 - sy) / 100.0


def main():
    parser = argparse.ArgumentParser(description="Audit Aoqi-Restart playable world scenes")
    parser.add_argument("--map", help="Optional single mapId to inspect in detail")
    args = parser.parse_args()

    repo, base = resolve_roots()
    cfg_dir = repo / "Assets" / "_Project" / "Configs"

    wm = json.loads((cfg_dir / "world-maps.json").read_text(encoding="utf-8"))
    maps = wm.get("maps", [])
    by_id = {m["id"]: m for m in maps}
    unlocked = [m for m in maps if m.get("unlocked")]
    if args.map:
        unlocked = [m for m in unlocked if m["id"] == args.map]
        if not unlocked:
            print(f"ERROR: map '{args.map}' not found or not unlocked.")
            return 1

    am = json.loads((cfg_dir / "area-minimaps.json").read_text(encoding="utf-8"))
    minimap_ids = set()
    regs = am.get("regions", {})
    reg_iter = regs.values() if isinstance(regs, dict) else regs
    for reg in reg_iter:
        if not isinstance(reg, dict):
            continue
        if reg.get("id"):
            minimap_ids.add(reg["id"])
        for n in reg.get("nodes", []):
            nid = n.get("id") or n.get("mapId")
            if nid:
                minimap_ids.add(nid)

    errors = []
    warnings = []
    obs_cache = {}

    def get_obs(rel):
        if not rel:
            return None
        if rel not in obs_cache:
            p = base / rel
            obs_cache[rel] = Image.open(p).convert("RGBA") if p.is_file() else None
        return obs_cache[rel]

    print(f"=== Aoqi-Restart World Scene Audit ({len(unlocked)} unlocked maps) ===")
    for m in unlocked:
        mid = m["id"]
        if m.get("category") == "island":
            in_mini = mid in minimap_ids
            if not in_mini:
                warnings.append(f"[{mid}] Island region missing from area-minimaps.json")
            print(f"  {mid:18s} ({m.get('name',''):8s}) [island hub] minimap={'Y' if in_mini else '-'}")
            continue
        bg = m.get("bgAsset", "")
        obs = m.get("obsAsset", "")
        bgm = m.get("bgmAsset", "")

        bg_ok = bool(bg) and (base / bg).is_file()
        obs_ok = bool(obs) and (base / obs).is_file()
        bgm_ok = bool(bgm) and ((base / bgm).is_file() or (base / Path(bgm).with_suffix(".wav")).is_file())
        if not bg_ok:
            errors.append(f"[{mid}] Missing bgAsset: {bg}")
        if not obs_ok:
            warnings.append(f"[{mid}] Missing obsAsset: {obs}")
        if not bgm_ok:
            warnings.append(f"[{mid}] Missing bgmAsset: {bgm}")

        # Spawn walkability
        obs_im = get_obs(obs)
        if obs_im is not None:
            sx, sy = float(m.get("spawnX", 0)), float(m.get("spawnY", 0))
            alpha = world_to_obs_alpha(obs_im, sx, sy)
            if alpha >= 0.35:
                warnings.append(f"[{mid}] Spawn ({sx:.2f}, {sy:.2f}) hits obstacle (obs_alpha={alpha:.2f})")

        # Portals
        for p in m.get("portals") or []:
            tgt = p.get("targetMapId")
            if tgt not in by_id:
                errors.append(f"[{mid}] Portal points to unknown mapId '{tgt}'")
            elif by_id[tgt].get("unlocked"):
                back = any(bp.get("targetMapId") == mid for bp in (by_id[tgt].get("portals") or []))
                if not back:
                    warnings.append(f"[{mid}] One-way portal -> '{tgt}' (no return portal back to '{mid}')")

        # FX manifest check
        fx_man = base / "maps" / "fx" / mid / "manifest.json"
        if mid == "practiceroom" and not (fx_man.parent / "capture.mp4").is_file():
            errors.append("[practiceroom] Missing capture tutorial for showMv")
        fx_cnt = 0
        required = CHALLENGE_LOOPS.get(mid, {})
        if required and bg != f"maps/fx/{mid}/plate.png":
            errors.append(f"[{mid}] Expected a clean challenge plate, got {bg}")
        missing = set(required)
        if fx_man.is_file():
            fxd = json.loads(fx_man.read_text(encoding="utf-8-sig"))
            for eff in fxd.get("effects", []):
                fx_cnt += 1
                atl = eff.get("atlas")
                if atl and not (fx_man.parent / atl).is_file():
                    errors.append(f"[{mid}] Missing FX atlas: maps/fx/{mid}/{atl}")
                key = eff.get("id")
                if key in required:
                    missing.discard(key)
                    frames = eff.get("frames", [])
                    if not atl or not eff.get("loop") or len(frames) != required[key]:
                        errors.append(f"[{mid}] Expected {key} to loop {required[key]} frames with an atlas")
                    if key == "axiu_get" and eff.get("buttonStarts") != [0, 28, 82]:
                        errors.append(f"[{mid}] Missing or misaligned mcGift up/over/down timelines")
        for key in sorted(missing):
            errors.append(f"[{mid}] Missing challenge FX: {key}")

        snm_ok = (base / "ui" / "scene_name_movies" / f"{mid}.json").is_file()
        in_mini = mid in minimap_ids or m.get("parentMapId") in minimap_ids
        if not in_mini:
            warnings.append(f"[{mid}] Not mapped in area-minimaps.json (parentMapId={m.get('parentMapId')})")

        print(f"  {mid:18s} ({m.get('name',''):8s}) bg={'OK' if bg_ok else 'MISS'} obs={'OK' if obs_ok else 'MISS'} bgm={'OK' if bgm_ok else 'MISS'} fx={fx_cnt:2d} broadcast={'Y' if snm_ok else '-'} minimap={'Y' if in_mini else '-'}")

    # Hover signs check
    signs_dir = base / "maps" / "signs"
    if signs_dir.is_dir():
        labels = {p.stem[:-6] for p in signs_dir.glob("sign_*_label.png")}
        icons = {p.stem[:-5] for p in signs_dir.glob("sign_*_icon.png")}
        for k in sorted(labels ^ icons):
            errors.append(f"[signs] Incomplete WorldHoverSign pair for '{k}' (label={k in labels}, icon={k in icons})")
        print(f"\n[WorldHoverSign] Complete sign pairs: {len(labels & icons)} ({', '.join(sorted(labels & icons))})")

    # Wild encounters check
    wild = json.loads((cfg_dir / "wild-encounters.json").read_text(encoding="utf-8"))
    sp_man_p = base / "ui" / "wildpet" / "scenepets_manifest.json"
    sp_ids = set(json.loads(sp_man_p.read_text(encoding="utf-8")).get("pets", {}).keys()) if sp_man_p.is_file() else set()
    shadow_ok = (base / "ui" / "wildpet" / "official_pet_shadow.png").is_file()
    fight_ok = (base / "ui" / "wildpet" / "wildpet_fight_icon.png").is_file()
    if not shadow_ok:
        warnings.append("[wildpet] Missing official_pet_shadow.png")
    if not fight_ok:
        errors.append("[wildpet] Missing wildpet_fight_icon.png")

    print("\n[Wild Encounters]")
    for hab in wild.get("habitats", []):
        hid = hab["id"]
        bg_stem = Path(hab.get("mapBgAsset", "")).stem
        obs_im = get_obs(f"maps/{bg_stem}_obs.png")
        for enc in hab.get("encounters", []):
            uid = enc["unitId"]
            udir = base / "units" / str(uid)
            missing_u = [f for f in REQUIRED_UNIT_FILES if not (udir / f).is_file()]
            if missing_u:
                errors.append(f"[{hid}] Wild pet #{uid} ({enc['name']}) missing unit files: {missing_u}")
            walk_str = "n/a"
            if obs_im is not None:
                wx, wy = stage_to_world(float(enc.get("spawnX", 960)), float(enc.get("spawnY", 560)))
                a = world_to_obs_alpha(obs_im, wx, wy)
                walk_str = f"obs={a:.2f}"
                if a >= 0.35:
                    errors.append(f"[{hid}] Wild pet #{uid} ({enc['name']}) spawn ({enc.get('spawnX')},{enc.get('spawnY')}) blocked (obs_alpha={a:.2f})")
            mode = "official-12f" if str(uid) in sp_ids else "fallback-atlas"
            print(f"  {hid:20s} #{uid:4d} {enc['name']:6s} ({enc['element']}/{enc['role']}) {walk_str:8s} mode={mode:14s} pack={'OK' if not missing_u else 'MISS'}")

    print(f"\n=== Summary: {len(errors)} errors, {len(warnings)} warnings ===")
    for e in errors:
        print("  ERROR:", e)
    for w in warnings:
        print("  WARN: ", w)
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
