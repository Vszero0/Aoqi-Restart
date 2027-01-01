"""Shared CLI and read-only project access for challenge audits."""
import argparse
import json
from pathlib import Path
import sys

SKILL = Path(__file__).resolve().parents[1]


def read(path):
    try:
        return json.loads(path.read_text(encoding="utf-8-sig"))
    except ValueError as exc:
        raise ValueError(f"{path}: {exc}") from exc


class Audit:
    def __init__(self, args):
        self.root = args.root.resolve()
        self.config = self.root / "Assets/_Project/Configs"
        self.profile = read(args.profile)
        self.errors = []
        self.pack = None
        if args.assets:
            external = self.root / "ExternalData"
            hint = self.root / "external_root.txt"
            if hint.is_file():
                raw = hint.read_text(encoding="utf-8-sig").strip()
                if raw and (self.root / raw).is_dir():
                    external = self.root / raw
                elif raw:
                    print(f"[WARN] {hint} 目标不存在，回退至 {external}")
            pack = external / "packs/base"
            if pack.is_dir():
                self.pack = pack
            elif args.require_assets:
                self.check(False, f"缺外部资源包 {pack}")
            else:
                print(f"[SKIP] {pack} 不存在，跳过外部文件检查")

    def check(self, condition, message):
        if not condition:
            self.errors.append(message)

    def png(self, relative):
        if self.pack is None:
            return
        path = self.pack / relative
        if not path.is_file():
            self.check(False, f"缺图片 {path}")
            return
        with path.open("rb") as stream:
            self.check(stream.read(8) == b"\x89PNG\r\n\x1a\n", f"PNG 文件头异常 {path}")


def run(audit, assets=False):
    parser = argparse.ArgumentParser(description=audit.__doc__)
    parser.set_defaults(assets=assets)
    parser.add_argument("--root", type=Path, default=SKILL.parents[2], help="项目根目录")
    parser.add_argument("--profile", type=Path, default=SKILL / "examples/xiuer.json", help="检查样例")
    if assets:
        parser.add_argument("--require-assets", action="store_true", help="缺整个外部包也报错")
    try:
        ctx = Audit(parser.parse_args())
        audit(ctx)
    except (OSError, ValueError, KeyError, TypeError, IndexError, AttributeError) as exc:
        print(f"[ERROR] 请检查文件与必填字段 {exc}", file=sys.stderr)
        return 2
    for error in ctx.errors:
        print(f"[FAIL] {error}", file=sys.stderr)
    print(f"failed={len(ctx.errors)}")
    return int(bool(ctx.errors))
