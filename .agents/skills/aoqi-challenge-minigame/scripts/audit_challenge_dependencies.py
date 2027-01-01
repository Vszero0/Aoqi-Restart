"""Combine layout and five-king checks with world and battle dependencies."""
from pathlib import Path
import sys

sys.dont_write_bytecode = True
from _common import read, run
from audit_challenge_assets import audit_assets
from audit_challenge_config import audit_config


def atlas(ctx, path, clips):
    if not (ctx.pack / path).is_file():
        ctx.check(False, f"缺图集 {path}")
        return
    data = read(ctx.pack / path)
    ctx.png(path.parent / data["image"])
    for key in clips:
        clip = data["clips"].get(key, {})
        ctx.check(clip.get("frames") and clip.get("fps", 0) > 0, f"{path} 缺有效片段 {key}")


def audit_dependencies(ctx):
    """综合检查布局、挑战链、地图、奖励、培养表、演出与外部精灵包。"""
    audit_assets(ctx)
    units = audit_config(ctx)
    profile = ctx.profile
    maps = read(ctx.config / "world-maps.json")["maps"]
    edges = {(m["id"], p["targetMapId"]) for m in maps for p in m.get("portals", [])}
    for a, b in profile["portals"]:
        for src, dst in ((a, b), (b, a)):
            ctx.check((src, dst) in edges, f"缺传送门 {src} → {dst}")
    for name in profile["controllers"]:
        path = ctx.root / "Assets/_Project/Scripts/Runtime/Challenge" / f"{name}.cs"
        ctx.check(path.is_file(), f"缺控制器 {path}")
    for key, path in (("items", "cultivation-items.json"), ("stars", "cultivation-v1/stargods-v1.json")):
        available = {str(i["id"]) for i in read(ctx.config / path)["items"]}
        for item in profile[key]:
            ctx.check(str(item) in available, f"{path} 缺 ID {item}")

    prog = read(ctx.config / "pet-progression.json")
    evolutions = {(e["fromUnitId"], e["toUnitId"], e["requiredLevel"])
                  for e in prog["evolutions"] if e["method"] == "level"}
    for edge in profile["levelEvolutions"]:
        ctx.check(tuple(edge) in evolutions, f"缺等级进化 {edge}")
    pets = {p["officialPetId"] for p in read(ctx.config / "cultivation-v1/pets-v1.json")}
    visuals = {v["unitId"]: v for v in read(ctx.config / "battle-visual-config.json")["units"]}
    movies = set()
    for uid, official in sorted(units.items()):
        ctx.check(official in pets, f"单位 {uid} 缺培养表官方 ID {official}")
        ctx.check(str(uid) in prog["units"], f"单位 {uid} 缺成长配置")
        visual = visuals.get(uid, {})
        ctx.check(visual.get("officialPetId") == official and visual.get("normalTimeline")
                  and visual.get("superTimeline"), f"单位 {uid} 演出 ID 或时间轴缺失")
        if visual.get("superMovie"):
            movies.add(visual["superMovie"])
        if ctx.pack:
            folder = Path("units") / str(uid)
            for file in ("portrait.png", "avatar.png", "super_name.png"):
                ctx.png(folder / file)
            atlas(ctx, folder / "actions_atlas.json", ("idle", "hurt", "normal", "super"))
            atlas(ctx, folder / "vfx_atlas.json", ("normal", "super"))
    if ctx.pack:
        for movie in sorted(movies):
            atlas(ctx, Path("vfx/battlemovies") / f"{movie}.json", ("play",))
    print(f"[dependencies] 双向地图 {len(profile['portals'])} 对，单位 {len(units)}，超杀电影引用 {len(movies)}")


if __name__ == "__main__":
    sys.exit(run(audit_dependencies, assets=True))
