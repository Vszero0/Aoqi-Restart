---
name: aoqi-session-handoff
description: >-
  One-click clean session handoff for Aoqi-Restart: captures live Git/Worktree state into a
  compact gitignored handoff file (LocalAssets/work/handoffs/<slug>_handoff.md) and automatically
  spawns a fresh short Antigravity conversation pre-loaded with that handoff via ConversationService.
  Use when the user asks to "生成交接", "一键换新对话", "开新短对话接手", or when a milestone finishes
  and the current conversation context has grown heavy (>150K tokens).
---

# Aoqi One-Click Session Handoff Skill (Clean Short-Chat Rotation)

Use this skill to replace repeated lossy `/compact` cycles on giant threads (>150K tokens) with a **lossless structured snapshot + fresh clean conversation** (~15K–25K starting context).

---

## Sender Protocol (In the Old / Heavy Conversation)

### Step 1: Capture Live Git & Worktree Snapshot
Run [handoff_session.py](./scripts/handoff_session.py) `snapshot` (specify `--worktree` if working in a secondary worktree like `Aoqi-Restart-quest-core`):

```powershell
python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-session-handoff/scripts/handoff_session.py" snapshot --slug "<module_slug>" --worktree "$(git rev-parse --show-toplevel)"
```

This creates `LocalAssets/work/handoffs/<module_slug>_handoff.md` (gitignored) with exact repo/worktree branches, HEAD commits, and uncommitted file lists already populated.

### Step 2: Fill In Dynamic Context ONLY (Keep Under 80 Lines!)
Edit the generated `*_handoff.md` to replace the placeholders in Sections 2–5:
- **Section 2 (已完成事项)**: 3–8 concise bullets of what was just built/fixed and exact key files.
- **Section 3 (最新验证状态)**: Exact verify command & latest pass count + Unity preview scene / Editor menu item.
- **Section 4 (本模块特有临时约束)**: Only module-specific boundaries (write whitelist, uncommitted changes to protect, pending user QA items). **DO NOT** repeat generic rules already in `AGENTS.md` (PowerShell 5.1, UnityLockfile, copyright isolation, Flash-first, Codex rules).
- **Section 5 (下一步待办)**: Exact immediate next step for the fresh conversation (e.g., "等待用户在 Unity 中验收 `QuestPreview.unity`" or a concrete task).

### Step 3: One-Click Launch Fresh Conversation (Mode B — Default)
Unless the user explicitly asked for **file-only Mode A** (manual new chat), launch the fresh conversation automatically:

```powershell
python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-session-handoff/scripts/handoff_session.py" launch `
  --handoff "<abs_path_to_handoff_md>" `
  --title "<模块名> · 续" `
  --mark-old
```

- Pass `--archive-old` ONLY if the user explicitly asks to archive the old thread.
- If the local terminal sandbox blocks `http://$ANTIGRAVITY_LS_ADDRESS` (HTTP 403 / connection refused), rerun only the `launch` command outside the sandbox or give the user the 1-line manual handoff prompt (`接手 <abs_path_to_handoff_md>`).
- In your final message in the old conversation, provide:
  1. The clickable new conversation link returned by the script (`[<title>](conversation://<id>)`),
  2. The clickable `file:///` link to `*_handoff.md`,
  3. A 1-line confirmation that the new conversation is already warming up and ready.

---

## Receiver Protocol (In the Newly Spawned Conversation)

When your opening prompt points to a `LocalAssets/work/handoffs/*_handoff.md` file:
1. Read `AGENTS.md` (if not already auto-loaded) and the specified `*_handoff.md` in one parallel turn.
2. **NEVER** discard or revert uncommitted files listed in Section 1.
3. Reply in **3–5 crisp bullets** confirming you understand the active worktree, uncommitted state, and immediate next step (**do NOT re-summarize the entire handoff document**), then proceed or wait for the user as instructed in Section 5.
