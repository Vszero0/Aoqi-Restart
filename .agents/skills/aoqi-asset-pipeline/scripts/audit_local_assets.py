#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Live 4-layer asset auditor for Aoqi-Restart.

Queries (in <0.5s, stdlib-only):
  1. Active runtime pack:   ExternalData/packs/base/ (honors external_root.txt)
  2. Local raw cold store:  LocalAssets/raw/{aoqi-flash,aoqi-h5}/ (worktree-aware)
  3. Official Flash index:  LocalAssets/raw/aoqi-flash/client/flash_version_manifest.xml
  4. Official H5 index:     LocalAssets/raw/aoqi-h5/version.json

Usage:
  python audit_local_assets.py                       # Full summary + roster coverage audit
  python audit_local_assets.py --pet 诺亚            # Check pet by name, unitId, or officialPetId
  python audit_local_assets.py --pet 496
  python audit_local_assets.py --query stargod       # Search all 4 layers (Flash-first)
  python audit_local_assets.py --query "npc 1001" --source flash --limit 50
"""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
import xml.etree.ElementTree as ET
from collections import Counter
from pathlib import Path
from typing import Dict, List, Optional, Tuple

FLASH_CDN_BASE = "https://aoqi.100bt.com/play/"
H5_CDN_BASE = "https://aoqi.100bt.com/h5/"
EXPECTED_UNIT_FILES = (
    "actions_atlas.json",
    "actions_atlas.png",
    "avatar.png",
    "portrait.png",
    "super_name.png",
    "vfx_atlas.json",
    "vfx_atlas.png",
)
BAG_IDLE_FILES = ("pet_large.json", "pet_large.png")


def resolve_project_roots(explicit_root: Optional[str]) -> Tuple[Path, Path, Path]:
    """Return (repo_root, local_assets_root, external_data_root) with git-worktree fallback."""
    if explicit_root:
        repo = Path(explicit_root).resolve()
    else:
        repo = Path(__file__).resolve().parents[4]

    # Locate primary worktree root if this repo is a secondary git worktree
    primary_repo = repo
    try:
        res = subprocess.run(
            ["git", "-C", str(repo), "rev-parse", "--git-common-dir"],
            capture_output=True,
            text=True,
            timeout=5,
        )
        if res.returncode == 0 and res.stdout.strip():
            common = Path(res.stdout.strip())
            if not common.is_absolute():
                common = (repo / common).resolve()
            primary_repo = common.parent
    except Exception:
        pass

    # LocalAssets: prefer current repo, fall back to primary worktree if raw/ missing here
    local_assets = repo / "LocalAssets"
    if not (local_assets / "raw").is_dir() and (primary_repo / "LocalAssets" / "raw").is_dir():
        local_assets = primary_repo / "LocalAssets"

    # ExternalData: honor external_root.txt exactly like GameFlowManager.ResolveExternalBasePackDir()
    external_root = repo / "ExternalData"
    override_file = repo / "external_root.txt"
    if override_file.is_file():
        raw = override_file.read_text(encoding="utf-8", errors="ignore").strip()
        if raw:
            cand = Path(raw)
            if not cand.is_absolute():
                cand = (repo / cand).resolve()
            if cand.is_dir():
                external_root = cand
    elif not (external_root / "packs" / "base").is_dir() and (primary_repo / "ExternalData" / "packs" / "base").is_dir():
        external_root = primary_repo / "ExternalData"

    return repo, local_assets, external_root


def load_flash_manifest(local_assets: Path) -> Tuple[str, List[Tuple[str, str]]]:
    xml_path = local_assets / "raw" / "aoqi-flash" / "client" / "flash_version_manifest.xml"
    if not xml_path.is_file():
        return ("missing", [])
    tree = ET.parse(xml_path)
    root = tree.getroot()
    release_date = root.attrib.get("releaseDate", "unknown")
    items: List[Tuple[str, str]] = []
    for elem in root.findall("f"):
        n = elem.attrib.get("n")
        v = elem.attrib.get("v", "")
        if n:
            items.append((n, v))
    return (release_date, items)


def load_h5_manifest(local_assets: Path) -> Dict[str, str]:
    p = local_assets / "raw" / "aoqi-h5" / "version.json"
    if not p.is_file():
        return {}
    with p.open("r", encoding="utf-8") as f:
        data = json.load(f)
    return data if isinstance(data, dict) else {}


def load_project_roster(repo: Path) -> Dict[int, dict]:
    """Load merged project roster (mvp-roster + world-roster-overlay + evolution-roster-overlay)."""
    paths = [
        repo / "docs" / "design" / "mvp-roster.json",
        repo / "Assets" / "_Project" / "Configs" / "world-roster-overlay.json",
        repo / "Assets" / "_Project" / "Configs" / "evolution-roster-overlay.json",
    ]
    merged: Dict[int, dict] = {}
    for p in paths:
        if not p.is_file():
            continue
        with p.open("r", encoding="utf-8") as f:
            entries = json.load(f)
        if isinstance(entries, list):
            for entry in entries:
                if isinstance(entry, dict) and "id" in entry:
                    merged[int(entry["id"])] = entry
    return merged


def load_progression_fallbacks(repo: Path) -> Dict[int, int]:
    p = repo / "Assets" / "_Project" / "Configs" / "pet-progression.json"
    if not p.is_file():
        return {}
    with p.open("r", encoding="utf-8") as f:
        data = json.load(f)
    out: Dict[int, int] = {}
    for k, v in (data.get("units") or {}).items():
        fb = v.get("fallbackVisualUnitId") if isinstance(v, dict) else None
        if fb:
            out[int(k)] = int(fb)
    return out


def load_id_map(local_assets: Path) -> List[dict]:
    p = local_assets / "id-map.json"
    if not p.is_file():
        return []
    with p.open("r", encoding="utf-8") as f:
        data = json.load(f)
    return data.get("units", []) if isinstance(data, dict) else []


def load_h5_pet_dict(local_assets: Path) -> Dict[str, list]:
    for cand in (
        local_assets / "raw" / "aoqi-h5" / "petdictionarydata.json",
        local_assets / "raw" / "aoqi-h5" / "config" / "petdictionarydata.json",
    ):
        if cand.is_file():
            with cand.open("r", encoding="utf-8") as f:
                data = json.load(f)
            if isinstance(data, dict):
                return data.get("data", data)
    return {}


def list_files_rel(base_dir: Path) -> List[str]:
    if not base_dir.is_dir():
        return []
    out: List[str] = []
    for dirpath, _, filenames in os.walk(base_dir):
        rel_dir = os.path.relpath(dirpath, base_dir)
        for fn in filenames:
            rel = fn if rel_dir == "." else os.path.join(rel_dir, fn)
            out.append(rel.replace("\\", "/"))
    return sorted(out)


def print_summary(repo: Path, local_assets: Path, external_root: Path) -> None:
    base_pack = external_root / "packs" / "base"
    print("=== Aoqi-Restart Live 4-Layer Asset Audit ===")
    print(f"Repo Root:         {repo}")
    print(f"LocalAssets Root:  {local_assets}")
    print(f"ExternalData Root: {external_root}")

    # Layer 1: Active runtime pack
    print("\n[1] Active Runtime Pack (ExternalData/packs/base)")
    if not base_pack.is_dir():
        print("  MISSING: ExternalData/packs/base does not exist.")
    else:
        for child in sorted(base_pack.iterdir()):
            if child.is_dir():
                cnt = sum(1 for _ in child.rglob("*") if _.is_file())
                print(f"  {child.name:<12} {cnt:>5} files")
        units_dir = base_pack / "units"
        if units_dir.is_dir():
            unit_ids = sorted(
                [d.name for d in units_dir.iterdir() if d.is_dir()],
                key=lambda s: (0, int(s)) if s.isdigit() else (1, s),
            )
            incomplete = []
            for uid in unit_ids:
                present = {f.name for f in (units_dir / uid).iterdir() if f.is_file()}
                missing = [f for f in EXPECTED_UNIT_FILES if f not in present]
                if missing:
                    incomplete.append((uid, missing))
            print(f"  Active unit folders ({len(unit_ids)}): {', '.join(unit_ids)}")
            if incomplete:
                print("  WARNING - Incomplete unit folders:")
                for uid, miss in incomplete:
                    print(f"    units/{uid}: missing {', '.join(miss)}")

    # Roster coverage check
    roster = load_project_roster(repo)
    fallbacks = load_progression_fallbacks(repo)
    units_dir = base_pack / "units"
    print(f"\n[1b] Project Roster Coverage ({len(roster)} units in mvp + world + evolution overlays)")
    missing_units = []
    fallback_units = []
    for uid in sorted(roster.keys()):
        u = roster[uid]
        if (units_dir / str(uid)).is_dir():
            continue
        fb = fallbacks.get(uid)
        if fb and (units_dir / str(fb)).is_dir():
            fallback_units.append(f"{uid}({u.get('name')})->fallback:{fb}")
        else:
            missing_units.append(f"{uid}({u.get('name')}, official={u.get('officialPetId')})")
    print(f"  Direct active visuals: {len(roster) - len(missing_units) - len(fallback_units)}/{len(roster)}")
    missing_idle = [str(uid) for uid in sorted(roster)
                    if not all((units_dir / str(uid) / name).is_file() for name in BAG_IDLE_FILES)]
    print(f"  Flash LARGE bag idle: {len(roster) - len(missing_idle)}/{len(roster)}")
    if missing_idle:
        print(f"  WARNING - missing pet_large: {', '.join(missing_idle)}")
    if fallback_units:
        print(f"  Using fallbackVisualUnitId ({len(fallback_units)}): {', '.join(fallback_units)}")
    if missing_units:
        print(f"  MISSING visuals ({len(missing_units)}): {', '.join(missing_units)}")
    else:
        print("  MISSING visuals: 0 (all roster units covered)")

    # Layer 2: Local raw cold storage
    print("\n[2] Local Raw Cold Storage (LocalAssets/raw)")
    flash_dir = local_assets / "raw" / "aoqi-flash"
    if flash_dir.is_dir():
        print("  aoqi-flash (AUTHORITATIVE for UI / scenes / actions / VFX / BGM):")
        for child in sorted(flash_dir.iterdir()):
            if child.is_dir():
                cnt = sum(1 for _ in child.rglob("*") if _.is_file())
                print(f"    {child.name:<16} {cnt:>5} files")
    else:
        print("  aoqi-flash: MISSING")

    h5_dir = local_assets / "raw" / "aoqi-h5"
    if h5_dir.is_dir():
        top_json = len(list(h5_dir.glob("*.json")))
        print(f"  aoqi-h5 (Static JSON tables & pet static PNGs ONLY; top-level *.json={top_json}):")
        for child in sorted(h5_dir.iterdir()):
            if child.is_dir():
                cnt = sum(1 for _ in child.rglob("*") if _.is_file())
                print(f"    {child.name:<16} {cnt:>5} files")
    else:
        print("  aoqi-h5: MISSING")

    ffdec = local_assets / "tools" / "ffdec" / "ffdec.jar"
    spine_tool = local_assets / "tools" / "aoqi-aola-spine" / "aochi_api.py"
    print(f"  Tools: ffdec.jar={'OK' if ffdec.is_file() else 'MISSING'} | aoqi-aola-spine={'OK' if spine_tool.is_file() else 'MISSING'}")

    # Layer 3 & 4: Official full manifests
    rel_date, flash_items = load_flash_manifest(local_assets)
    print(f"\n[3] Official Flash Manifest (releaseDate={rel_date}, total={len(flash_items)} entries)")
    if flash_items:
        top = Counter(n.split("/")[0] for n, _ in flash_items).most_common(12)
        print("  Top prefixes:", ", ".join(f"{k}({v})" for k, v in top))

    h5_items = load_h5_manifest(local_assets)
    print(f"\n[4] Official H5 Manifest (total={len(h5_items)} entries)")
    if h5_items:
        top = Counter(k.split("/")[0] for k in h5_items.keys()).most_common(12)
        print("  Top prefixes:", ", ".join(f"{k}({v})" for k, v in top))


def audit_pet(repo: Path, local_assets: Path, external_root: Path, query: str) -> None:
    roster = load_project_roster(repo)
    id_map = load_id_map(local_assets)
    h5_dict = load_h5_pet_dict(local_assets)

    matched_unit_id: Optional[int] = None
    matched_official_id: Optional[int] = None
    matched_name: Optional[str] = None

    # 1. Try numeric match against unitId or officialPetId
    if query.isdigit():
        num = int(query)
        if num in roster:
            matched_unit_id = num
            matched_official_id = roster[num].get("officialPetId") or num
            matched_name = roster[num].get("name")
        else:
            for uid, u in roster.items():
                if u.get("officialPetId") == num:
                    matched_unit_id = uid
                    matched_official_id = num
                    matched_name = u.get("name")
                    break
        if matched_official_id is None:
            matched_official_id = num
            info = h5_dict.get(str(num))
            if isinstance(info, list) and len(info) > 1:
                matched_name = str(info[1])
    else:
        # 2. Try name match in project roster first, then H5 dictionary
        for uid, u in sorted(roster.items()):
            if query in (u.get("name") or ""):
                matched_unit_id = uid
                matched_official_id = u.get("officialPetId") or uid
                matched_name = u.get("name")
                break
        if matched_official_id is None:
            for pid_str, info in h5_dict.items():
                if isinstance(info, list) and len(info) > 1 and query in str(info[1]):
                    if pid_str.isdigit():
                        matched_official_id = int(pid_str)
                        matched_name = str(info[1])
                        break

    # Cross-check id-map.json if still missing one side
    for m in id_map:
        if matched_unit_id and m.get("unitId") == matched_unit_id and not matched_official_id:
            matched_official_id = m.get("officialPetId")
        if matched_official_id and m.get("officialPetId") == matched_official_id and not matched_unit_id:
            matched_unit_id = m.get("unitId")

    print(f"=== Pet Asset Audit: query='{query}' ===")
    print(f"  Project unitId:  {matched_unit_id if matched_unit_id is not None else '(not in project roster yet)'}")
    print(f"  Official petId:  {matched_official_id if matched_official_id is not None else '(not found)'}")
    print(f"  Name:            {matched_name or '(unknown)'}")
    if matched_official_id is None:
        return

    pid = matched_official_id
    # Layer 1: Active runtime unit dir
    print("\n[1] Active Pack (ExternalData/packs/base/units/)")
    check_uids = []
    if matched_unit_id is not None:
        check_uids.append(matched_unit_id)
    if pid not in check_uids:
        check_uids.append(pid)
    found_active = False
    for uid in check_uids:
        udir = external_root / "packs" / "base" / "units" / str(uid)
        if udir.is_dir():
            found_active = True
            present = sorted(f.name for f in udir.iterdir() if f.is_file())
            expected = EXPECTED_UNIT_FILES + (BAG_IDLE_FILES if uid in roster else ())
            missing = [f for f in expected if f not in present]
            print(f"  units/{uid}/: PRESENT ({len(present)} files)")
            print(f"    files:   {', '.join(present)}")
            print(f"    missing: {', '.join(missing) if missing else 'NONE'}")
    if not found_active:
        print(f"  NOT PACKED in ExternalData/packs/base/units/ (checked: {', '.join(map(str, check_uids))})")

    # Layer 2: Local raw
    print("\n[2] Local Raw Cold Storage (LocalAssets/raw/)")
    flash_checks = [
        ("Flash peticon", local_assets / "raw" / "aoqi-flash" / "peticon" / f"peticon{pid}.swf",
         f"{FLASH_CDN_BASE}peticon/peticon{pid}.swf"),
        ("Flash action", local_assets / "raw" / "aoqi-flash" / "action" / f"action{pid}.swf",
         f"{FLASH_CDN_BASE}battleaction/action{pid}.swf"),
        ("Flash normal VFX", local_assets / "raw" / "aoqi-flash" / "effect_normal" / f"effect{100000 + pid}.swf",
         f"{FLASH_CDN_BASE}battleeffect/effect{100000 + pid}.swf"),
        ("Flash super VFX", local_assets / "raw" / "aoqi-flash" / "effect_super" / f"effect{200000 + pid}.swf",
         f"{FLASH_CDN_BASE}battleeffect/effect{200000 + pid}.swf"),
    ]
    for label, path, url in flash_checks:
        if path.is_file():
            print(f"  [LOCAL OK]   {label:<18} {path.name} ({path.stat().st_size:,} bytes)")
        else:
            print(f"  [MISSING]    {label:<18} direct CDN: {url}")

    h5_pet_dir = local_assets / "raw" / "aoqi-h5" / "pets" / str(pid)
    if h5_pet_dir.is_dir():
        files = sorted(f.name for f in h5_pet_dir.iterdir() if f.is_file())
        print(f"  [LOCAL OK]   H5 pets/{pid}/: {', '.join(files)}")
    else:
        print(f"  [MISSING]    H5 pets/{pid}/ (optional static PNGs: {H5_CDN_BASE}peticon/{{fang,static,large}}/peticon{pid}.png)")

    # Layer 3: Official Flash Manifest matches
    _, flash_items = load_flash_manifest(local_assets)
    tokens = (f"action{pid}", f"effect{100000 + pid}", f"effect{200000 + pid}", f"peticon{pid}", f"/{pid}")
    flash_hits = [
        (n, v) for n, v in flash_items
        if any(n.endswith(t) or f"{t}_" in n for t in tokens)
    ]
    print(f"\n[3] Official Flash Manifest Matches ({len(flash_hits)})")
    for n, v in flash_hits[:25]:
        print(f"  {n}~{v}.swf  ->  {FLASH_CDN_BASE}{n}~{v}.swf")

    # Layer 4: Official H5 Manifest matches
    h5_items = load_h5_manifest(local_assets)
    h5_hits = [
        k for k in sorted(h5_items.keys())
        if any(f"{p}{pid}." in k or k.endswith(f"{p}{pid}") for p in ("peticon", "action", "effect"))
    ]
    print(f"\n[4] Official H5 Manifest Matches ({len(h5_hits)})")
    for k in h5_hits[:20]:
        tag = " [H5-STATIC-OK]" if k.startswith("peticon/") else " [H5-REF-ONLY]"
        print(f"  {k}{tag}  ->  {H5_CDN_BASE}{k}")


def query_assets(repo: Path, local_assets: Path, external_root: Path, query: str, source: str, limit: int) -> None:
    terms = [t.lower() for t in query.split() if t.strip()]

    def matches(text: str) -> bool:
        low = text.lower()
        return all(t in low for t in terms)

    print(f"=== Asset Search: query='{query}' source={source} limit={limit} ===")

    # 1. Active ExternalData
    active_hits = [p for p in list_files_rel(external_root / "packs" / "base") if matches(p)]
    print(f"\n[1] Active Pack Matches ({len(active_hits)})")
    for p in active_hits[:limit]:
        print(f"  ExternalData/packs/base/{p}")

    # 2. Local raw
    if source in ("all", "flash"):
        raw_flash = [p for p in list_files_rel(local_assets / "raw" / "aoqi-flash") if matches(p)]
        print(f"\n[2a] Local Raw Flash Matches ({len(raw_flash)})")
        for p in raw_flash[:limit]:
            print(f"  LocalAssets/raw/aoqi-flash/{p}")

    if source in ("all", "h5"):
        raw_h5 = [p for p in list_files_rel(local_assets / "raw" / "aoqi-h5") if matches(p)]
        print(f"\n[2b] Local Raw H5 Matches ({len(raw_h5)})")
        for p in raw_h5[:limit]:
            print(f"  LocalAssets/raw/aoqi-h5/{p}")

    # 3. Official Flash Manifest (priority!)
    if source in ("all", "flash"):
        _, flash_items = load_flash_manifest(local_assets)
        flash_hits = [(n, v) for n, v in flash_items if matches(n)]
        print(f"\n[3] Official Flash Manifest Matches ({len(flash_hits)}) [AUTHORITATIVE]")
        for n, v in flash_hits[:limit]:
            print(f"  {n} (v={v})  ->  {FLASH_CDN_BASE}{n}~{v}.swf")
        if len(flash_hits) > limit:
            print(f"  ... ({len(flash_hits) - limit} more; refine query or raise --limit)")

    # 4. Official H5 Manifest
    if source in ("all", "h5"):
        h5_items = load_h5_manifest(local_assets)
        h5_hits = [k for k in sorted(h5_items.keys()) if matches(k)]
        print(f"\n[4] Official H5 Manifest Matches ({len(h5_hits)}) [TABLES/STATIC PNG ONLY]")
        for k in h5_hits[:limit]:
            warn = ""
            if k.endswith(".fui") or k.endswith(".mix") or "_atlas" in k:
                warn = "  [WARN: H5 UI/MIX - DO NOT USE FOR FLASH UI]"
            print(f"  {k}{warn}  ->  {H5_CDN_BASE}{k}")
        if len(h5_hits) > limit:
            print(f"  ... ({len(h5_hits) - limit} more; refine query or raise --limit)")


def main() -> int:
    parser = argparse.ArgumentParser(description="Live 4-layer asset auditor for Aoqi-Restart.")
    parser.add_argument("--root", help="Optional explicit Aoqi-Restart repo root.")
    parser.add_argument("--pet", help="Audit a specific pet by unitId, officialPetId, or Chinese name.")
    parser.add_argument("--query", help="Search all 4 layers by space-separated AND keywords.")
    parser.add_argument("--source", choices=("all", "flash", "h5"), default="all", help="Filter source for --query.")
    parser.add_argument("--limit", type=int, default=30, help="Max matches per section (default: 30).")
    args = parser.parse_args()

    repo, local_assets, external_root = resolve_project_roots(args.root)
    if args.pet:
        audit_pet(repo, local_assets, external_root, args.pet)
    elif args.query:
        query_assets(repo, local_assets, external_root, args.query, args.source, args.limit)
    else:
        print_summary(repo, local_assets, external_root)
    return 0


if __name__ == "__main__":
    sys.exit(main())
