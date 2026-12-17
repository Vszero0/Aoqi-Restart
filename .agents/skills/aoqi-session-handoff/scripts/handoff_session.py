#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""One-click session handoff helper for Aoqi-Restart (Antigravity).

Subcommands:
  snapshot  Capture live Git/Worktree state into LocalAssets/work/handoffs/<slug>_handoff.md
  launch    Spawn a fresh Antigravity conversation via local ConversationService API pre-loaded
            with the handoff file, and optionally mark the old conversation as [已交接].

Examples:
  python handoff_session.py snapshot --slug quest
  python handoff_session.py snapshot --slug map --worktree "D:/Projects/unity_projects/Aoqi-Restart"
  python handoff_session.py launch --handoff "D:/Projects/unity_projects/Aoqi-Restart/LocalAssets/work/handoffs/quest_handoff.md" --title "主线任务系统 · 续" --mark-old
"""
from __future__ import annotations

import argparse
import datetime as dt
import json
import os
import subprocess
import sys
import urllib.error
import urllib.request
from pathlib import Path
from typing import Dict, List, Optional, Tuple


def run_git(repo: Path, *args: str) -> Tuple[int, str]:
    try:
        res = subprocess.run(
            ["git", "-C", str(repo), *args],
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            timeout=10,
        )
        return res.returncode, res.stdout.strip()
    except Exception as e:
        return 1, str(e)


def resolve_primary_repo(explicit_root: Optional[str]) -> Path:
    repo = Path(explicit_root).resolve() if explicit_root else Path(__file__).resolve().parents[4]
    rc, common = run_git(repo, "rev-parse", "--git-common-dir")
    if rc == 0 and common:
        cp = Path(common)
        if not cp.is_absolute():
            cp = (repo / cp).resolve()
        return cp.parent
    return repo


def parse_worktrees(primary_repo: Path) -> List[Dict[str, str]]:
    rc, out = run_git(primary_repo, "worktree", "list", "--porcelain")
    if rc != 0 or not out:
        return []
    wts: List[Dict[str, str]] = []
    cur: Dict[str, str] = {}
    for line in out.splitlines():
        line = line.strip()
        if not line:
            if cur:
                wts.append(cur)
                cur = {}
            continue
        if line.startswith("worktree "):
            cur["path"] = line[len("worktree "):].strip()
        elif line.startswith("HEAD "):
            cur["head"] = line[len("HEAD "):].strip()[:7]
        elif line.startswith("branch "):
            cur["branch"] = line[len("branch "):].replace("refs/heads/", "").strip()
    if cur:
        wts.append(cur)
    for wt in wts:
        wp = Path(wt["path"])
        _, subj = run_git(wp, "log", "-1", "--pretty=%s")
        _, status = run_git(wp, "status", "--short")
        dirty_lines = [l for l in status.splitlines() if l.strip()]
        wt["subject"] = subj
        wt["dirty_count"] = str(len(dirty_lines))
        wt["dirty_lines"] = "\n".join(dirty_lines)
    return wts


def cmd_snapshot(args: argparse.Namespace) -> int:
    primary_repo = resolve_primary_repo(args.root)
    active_wt = Path(args.worktree).resolve() if args.worktree else primary_repo
    if not active_wt.is_dir():
        print(f"ERROR: worktree directory does not exist: {active_wt}", file=sys.stderr)
        return 1
    handoff_dir = primary_repo / "LocalAssets" / "work" / "handoffs"
    handoff_dir.mkdir(parents=True, exist_ok=True)

    out_path = Path(args.out).resolve() if args.out else (handoff_dir / f"{args.slug}_handoff.md")
    wts = parse_worktrees(primary_repo)
    now_str = dt.datetime.now().strftime("%Y-%m-%d %H:%M")

    # Find active worktree entry
    active_info = None
    for wt in wts:
        if Path(wt["path"]).resolve() == active_wt:
            active_info = wt
            break
    if active_info is None:
        _, head = run_git(active_wt, "rev-parse", "--short", "HEAD")
        _, branch = run_git(active_wt, "branch", "--show-current")
        _, subj = run_git(active_wt, "log", "-1", "--pretty=%s")
        _, status = run_git(active_wt, "status", "--short")
        dirty_lines = [l for l in status.splitlines() if l.strip()]
        active_info = {
            "path": str(active_wt),
            "head": head,
            "branch": branch or "(detached)",
            "subject": subj,
            "dirty_count": str(len(dirty_lines)),
            "dirty_lines": "\n".join(dirty_lines),
        }

    lines: List[str] = [
        f"# 会话交接单：{args.slug}（{now_str}）",
        "",
        "> 通用项目规范、程序集边界、Flash 优先原则与 Codex 协作规则均已常驻仓库根目录 `AGENTS.md`（自动加载），本交接单**仅记录动态现场状态**。",
        "",
        "## 一、当前工作区与 Git 现场（脚本自动抓取）",
        f"- **主仓库**：`{primary_repo}`",
        f"- **当前活跃工作区**：`{active_info['path']}`",
        f"  - 分支：`{active_info.get('branch', '?')}` @ `{active_info.get('head', '?')}`（{active_info.get('subject', '')}）",
        f"  - 未提交改动数：**{active_info['dirty_count']}**",
    ]

    if int(active_info["dirty_count"]) > 0:
        lines.append("  - **重要：以下未提交改动请先保留，切勿丢弃或覆盖**：")
        lines.append("    ```text")
        for dl in active_info["dirty_lines"].splitlines()[:40]:
            lines.append(f"    {dl}")
        total_dirty = len(active_info["dirty_lines"].splitlines())
        if total_dirty > 40:
            lines.append(f"    ... ({total_dirty - 40} more files)")
        lines.append("    ```")

    if len(wts) > 1:
        lines.append("- **其他并行 Worktree 概览**：")
        for wt in wts:
            if Path(wt["path"]).resolve() == active_wt:
                continue
            lines.append(
                f"  - `{wt['path']}` (`{wt.get('branch', '?')}` @ `{wt.get('head', '?')}`, dirty={wt['dirty_count']})"
            )

    lines.extend([
        "",
        "## 二、本轮已完成的核心事项（由交接前会话精简填写）",
        "- [ ] （3–8 条高密度要点：改动了哪几个核心文件/配置、解决了什么问题）",
        "",
        "## 三、最新验证状态",
        "- 编译/单测命令与结果：（例如 `verify_unity_build.ps1` → 0 errors, 125/125 passed）",
        "- 预览场景 / Editor 菜单：（例如 `QuestPreview.unity` 或 `Aoqi/World Flow/Update ...`）",
        "",
        "## 四、本模块特有临时约束（不重复 `AGENTS.md`）",
        "- （例如当前白名单文件、尚未合入主仓的新契约、等待用户在 Unity 中验收的具体点）",
        "",
        "## 五、下一步待办",
        "- （明确告诉新对话：先简短确认就绪，等待用户验收还是立刻执行哪项任务）",
        "",
    ])

    out_path.write_text("\n".join(lines), encoding="utf-8")
    print(f"HANDOFF_FILE={out_path}")
    print(f"ACTIVE_WORKTREE={active_info['path']} ({active_info.get('branch')} @ {active_info.get('head')}, dirty={active_info['dirty_count']})")
    return 0


def call_conversation_api(method: str, payload: dict) -> dict:
    addr = os.environ.get("ANTIGRAVITY_LS_ADDRESS", "").strip()
    csrf = os.environ.get("ANTIGRAVITY_CSRF_TOKEN", "").strip()
    if not addr or not csrf:
        raise RuntimeError("Missing ANTIGRAVITY_LS_ADDRESS or ANTIGRAVITY_CSRF_TOKEN in environment.")
    url = f"http://{addr}/product.v1.ConversationService/{method}"
    data = json.dumps(payload, ensure_ascii=False).encode("utf-8")
    req = urllib.request.Request(
        url,
        data=data,
        method="POST",
        headers={
            "Content-Type": "application/json",
            "Connect-Protocol-Version": "1",
            "x-antigravity-csrf-token": csrf,
        },
    )
    # Bypass any Windows system HTTP proxy when calling localhost Language Server
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    with opener.open(req, timeout=20) as resp:
        return json.loads(resp.read().decode("utf-8"))


def cmd_launch(args: argparse.Namespace) -> int:
    handoff_path = Path(args.handoff).resolve()
    if not handoff_path.is_file():
        print(f"ERROR: handoff file not found: {handoff_path}", file=sys.stderr)
        return 1

    handoff_posix = handoff_path.as_posix()
    prompt_text = (
        f"请先阅读仓库根目录 `AGENTS.md` 及本次交接单 `{handoff_posix}`，快速接管当前开发上下文。\n"
        "请遵守交接单中的未提交改动保护与白名单边界；确认理解后，仅用 3–5 行极简要点确认你已就绪"
        "（不要长篇复述交接单），然后按交接单「下一步待办」执行或等待我的指示。"
    )

    payload: Dict[str, object] = {
        "title": args.title,
        "model": args.model,
        "prompt": [{"text": prompt_text}],
    }
    proj_id = args.project_id or os.environ.get("ANTIGRAVITY_PROJECT_ID", "").strip()
    if proj_id:
        payload["projectId"] = proj_id
    if args.tag:
        payload["tags"] = args.tag

    if args.dry_run:
        print("=== DRY RUN: CreateConversation payload ===")
        print(json.dumps(payload, ensure_ascii=False, indent=2))
        old_id = os.environ.get("ANTIGRAVITY_CONVERSATION_ID", "").strip()
        if args.mark_old and old_id:
            print(f"=== DRY RUN: Would mark old conversation {old_id} with '[已交接]' (archive={args.archive_old}) ===")
        return 0

    try:
        res = call_conversation_api("CreateConversation", payload)
    except urllib.error.URLError as e:
        print(f"ERROR calling CreateConversation: {e}", file=sys.stderr)
        return 2

    conv = res.get("conversation") or {}
    new_id = conv.get("id", "")
    print(f"NEW_CONVERSATION_ID={new_id}")
    print(f"NEW_CONVERSATION_LINK=[{args.title}](conversation://{new_id})")
    print(f"HANDOFF_FILE={handoff_path}")

    old_id = os.environ.get("ANTIGRAVITY_CONVERSATION_ID", "").strip()
    if (args.mark_old or args.archive_old) and old_id and old_id != new_id:
        try:
            old_info = call_conversation_api("GetConversation", {"conversationId": old_id}).get("conversation") or {}
            old_title = (old_info.get("annotations") or {}).get("title") or (old_info.get("state") or {}).get("summary") or ""
            annotations: Dict[str, object] = {}
            if args.mark_old and old_title and "[已交接]" not in old_title:
                annotations["title"] = f"{old_title} [已交接]"
            if args.archive_old:
                annotations["archived"] = True
            if annotations:
                call_conversation_api("UpdateConversation", {"conversationId": old_id, "annotations": annotations})
                print(f"OLD_CONVERSATION_UPDATED={old_id} annotations={json.dumps(annotations, ensure_ascii=False)}")
        except Exception as e:
            print(f"WARN: Failed updating old conversation {old_id}: {e}", file=sys.stderr)

    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Aoqi-Restart one-click session handoff helper.")
    sub = parser.add_subparsers(dest="cmd", required=True)

    p_snap = sub.add_parser("snapshot", help="Capture live Git/Worktree state into a handoff markdown file.")
    p_snap.add_argument("--slug", required=True, help="Short module name (e.g. quest, map, battle, bag).")
    p_snap.add_argument("--worktree", help="Active worktree path (defaults to primary repo).")
    p_snap.add_argument("--root", help="Optional explicit primary repo root.")
    p_snap.add_argument("--out", help="Optional explicit output markdown path.")
    p_snap.set_defaults(func=cmd_snapshot)

    p_launch = sub.add_parser("launch", help="Create a fresh Antigravity conversation pre-loaded with the handoff file.")
    p_launch.add_argument("--handoff", required=True, help="Path to the completed handoff markdown file.")
    p_launch.add_argument("--title", required=True, help="Title for the new conversation.")
    p_launch.add_argument("--model", default="pro", help="Model tier alias ('pro', 'flash', 'flash_lite') or explicit model ID (default: pro).")
    p_launch.add_argument("--project-id", help="Override ANTIGRAVITY_PROJECT_ID.")
    p_launch.add_argument("--tag", action="append", help="Optional tag(s) for the new conversation.")
    p_launch.add_argument("--mark-old", action="store_true", help="Append '[已交接]' to the current conversation title.")
    p_launch.add_argument("--archive-old", action="store_true", help="Also archive the current conversation.")
    p_launch.add_argument("--dry-run", action="store_true", help="Print API payload without creating a conversation.")
    p_launch.set_defaults(func=cmd_launch)

    args = parser.parse_args()
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
