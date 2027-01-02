"""Inspect stage layouts and the images they reference."""
from pathlib import Path
import sys

sys.dont_write_bytecode = True
from _common import read, run


def images(value):
    if isinstance(value, dict):
        for k, v in value.items():
            if k == "tiles" and isinstance(v, list) and all(isinstance(tile, str) for tile in v):
                yield from v
            elif k in ("png", "atlas", "onPng", "offPng", "boomPng"):
                if not v:
                    raise ValueError(f"空图片字段 {k}")
                yield v
            else:
                yield from images(v)
    elif isinstance(value, list):
        for item in value:
            yield from images(item)


def valid_clip(clip):
    return (clip.get("fps", 0) > 0 and clip.get("frames")
            and all(f["w"] > 0 and f["h"] > 0 and f["x"] >= 0 and f["y"] >= 0
                    for f in clip["frames"]))


def audit_assets(ctx):
    """检查活动布局、必需节点、帧数据和外部图片。"""
    layouts = ctx.profile["layouts"]
    ctx.check(layouts, "layouts 不能为空")
    for name, spec in layouts.items():
        data = read(ctx.config / f"{name}-1to1-layout.json")
        if not data.get("assetPrefix") or not isinstance(data.get("nodes"), dict):
            raise ValueError(f"{name} 不支持的布局结构，需要 assetPrefix 与 nodes 字典")
        ctx.check((data["stageWidth"], data["stageHeight"]) == (1920, 1120), f"{name} 舞台尺寸")
        for node in spec["nodes"]:
            ctx.check(data["nodes"].get(node, {}).get("png"), f"{name} 缺节点或图片 {node}")
        for node in spec.get("fullStage", []):
            rect = data["nodes"].get(node, {})
            ctx.check([rect.get(k) for k in ("x", "y", "w", "h")] == [0, 0, 1920, 1120],
                      f"{name}.{node} 应在原点覆盖完整舞台")
        for key, count in spec.get("counts", {}).items():
            ctx.check(len(data.get(key, [])) == count, f"{name}.{key} 应有 {count} 项")
        for i, tab in enumerate(data.get("tabs", [])):
            ctx.check(tab.get("index") == i and tab.get("onPng") and tab.get("offPng"),
                      f"{name} 页签 {i} 编号或双态图片缺失")
        for actor, clips in spec.get("actors", {}).items():
            sheet = data.get("actors", {}).get(actor, {})
            for key in clips:
                clip = sheet.get("clips", {}).get(key, {})
                ctx.check(sheet.get("atlas") and valid_clip(clip) and "pivotX" in clip
                          and "pivotY" in clip, f"{name}.{actor}.{key} 图集、帧或锚点异常")
        for key, expected in spec.get("demos", {}).items():
            demo = data.get(key, {})
            ctx.check(demo.get("atlas") and valid_clip(demo) and demo["fps"] == expected["fps"]
                      and len(demo["frames"]) == expected["frames"], f"{name}.{key} 演示帧数或帧率异常")
        files = set(images(data))
        ctx.check(files, f"{name} 没有图片引用")
        for file in sorted(files):
            ctx.png(Path(data["assetPrefix"]) / file)
        print(f"[layout] {name} 节点 {len(data['nodes'])}，图片引用 {len(files)}")


if __name__ == "__main__":
    sys.exit(run(audit_assets, assets=True))
