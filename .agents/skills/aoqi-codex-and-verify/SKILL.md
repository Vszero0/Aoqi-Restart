---
name: aoqi-codex-and-verify
description: >-
  Shared non-invasive Unity Roslyn+MonoRunner build/test verification, git worktree hygiene,
  and Codex CLI exec delegation runbook for all Aoqi-Restart modules (Battle, Save, World,
  Quest, Editor, UI). Use whenever verifying C# changes without locking/killing Unity Editor,
  working across git worktrees, or delegating implementation tasks to Codex CLI.
---

# Aoqi Verification, Worktree & Codex CLI Collaboration Skill

Use this skill for **any** `Aoqi-Restart` module whenever you need to compile/test C# safely alongside an open Unity Editor, coordinate across git worktrees, or delegate coding tasks to Codex CLI (`codex exec`).

---

## 1. Non-Invasive Build & EditMode Test Verification (Single Authoritative Script)

**NEVER** kill a running Unity Editor or invoke `Unity.exe -batchmode` while `Temp/UnityLockfile` exists.

Instead, **after ANY C# or config change** (including quick solo AGY fixes, not just Codex runs), run the single authoritative Roslyn + MonoRunner script from the active repo/worktree root:

```powershell
# Cross-platform (Windows / macOS / Linux — recommended)
python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-codex-and-verify/scripts/verify_unity_build.py"

# Windows PowerShell equivalent
powershell -NoProfile -ExecutionPolicy Bypass -File "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-codex-and-verify/scripts/verify_unity_build.ps1"
```

### What It Verifies
1. Compiles all 5 project assemblies with Unity's bundled Roslyn (`-langversion:9.0`) into gitignored `LocalAssets/work/verify_build/`:
   - `Aoqi.Core.dll` (zero UnityEngine references)
   - `Aoqi.Data.dll`
   - `Aoqi.Runtime.dll` (`UNITY_EDITOR`)
   - `Aoqi.Editor.dll` (`UNITY_EDITOR`)
   - `Aoqi.Tests.EditMode.dll`
2. Builds/runs [MonoRunner.cs](./scripts/MonoRunner.cs) via Unity's bundled `mono.exe` to execute every `[Test]` and `[TestCase]` in `Aoqi.Tests.EditMode`.
3. Automatically falls back to the primary git worktree's `Library/` if invoked inside a fresh git worktree that has not yet been opened in Unity Editor.

### Acceptance Criteria
- Exit code `0`, `ALL 5 ASSEMBLIES COMPILED CLEAN (0 errors)`, **0 warnings** on touched files, and `failed=0` in `MonoRunner`.
- **Headless Mono Gotcha**: `MonoRunner.exe` runs outside Unity's native C++ engine. Any helper called by EditMode tests MUST accept file paths / raw JSON strings or isolate `UnityEngine.Application.*` lookups behind `[MethodImpl(MethodImplOptions.NoInlining)]` (see `PetAssetCache.UnityBioPath` for the pattern).

---

## 2. Git Worktree & External Asset Hygiene

When running a parallel feature branch in a separate git worktree (e.g., `Aoqi-Restart-quest-core` on `feat/quest-core`):

1. **Share ExternalData without duplicating GBs of assets**:
   - Place a gitignored `external_root.txt` in the worktree root containing the relative path to the primary repo's `ExternalData` (e.g., `../Aoqi-Restart/ExternalData`).
   - Runtime loaders (`GameFlowManager.ResolveExternalBasePackDir()`) automatically honor `external_root.txt`. Never hardcode machine-specific absolute paths in C# or JSON.
2. **Pre-commit / Pre-handoff Hygiene Check**:
   ```powershell
   git status --short
   git diff --stat
   ```
   - Confirm **zero** tracked files under `LocalAssets/`, `ExternalData/`, `Assets/StreamingAssets/External/`, or matching `*.swf`, `*.zip`, `external_root.txt`.
   - Confirm no accidental edits to files outside your task's declared write whitelist.

---

## 3. Codex CLI `exec` Delegation Protocol (Coordinator Runbook)

### When to Delegate to Codex CLI (Quota-Saving Policy)
- **ALWAYS prefer `codex exec`** for:
  1. New features, multi-file refactors, or full UI panel builds (AGY handles design & acceptance; Codex handles heavy implementation & compile-fix loops).
  2. **Batch polish / rework with ≥3 visual or functional change points** — attach the user's annotated screenshot via `-i "<annotated_png>"` and let Codex fix all points in one clean pass instead of running dozens of micro-edits in a heavy AGY context.
- Keep AGY solo edits strictly for quick 1–2 point surgical fixes or pure design/architecture discussions.

When delegating an implementation task from Antigravity to Codex CLI:

```powershell
codex exec -m gpt-6.3-astra -c model_reasoning_effort=medium -s workspace-write -C "$(git rev-parse --show-toplevel)" "<prompt>"
```

*(For visual/UI tasks or screenshot-driven rework, pass `-i "<reference_or_annotated_png>"` as well and follow `aoqi-flash-ui-panel`.)*

### Coordinator Checklist

1. **Before Launching (`Prompt Contract`)**:
   - Explicitly point Codex to `AGENTS.md`, relevant `docs/**/*.md` contracts (see `docs/README.md`), and any domain `SKILL.md`.
   - Declare an explicit **File Write Whitelist** (exact files/folders Codex is allowed to create or edit) so parallel conversations never collide on shared files (`MainHudController.cs`, `GameFlowManager.cs`, `SaveProfileModels.cs`, etc.).
   - Explicitly constrain Codex: **no over-defensive boilerplate and no redundant tests** — write lean, idiomatic code with focused high-value tests only.
   - State concrete **Acceptance Criteria** (exact behavior, focused EditMode NUnit tests, and passing `verify_unity_build.ps1`).
2. **During Execution**:
   - Let Codex run its edit → `verify_unity_build.ps1` → fix loop autonomously without micro-managing.
3. **After Completion (Mandatory Independent Verification — NEVER Trust Self-Reports)**:
   - Re-run `verify_unity_build.ps1` yourself (or inspect verbatim output if zero edits followed).
   - Run `git status --short` and `git diff --stat` to verify scope hygiene and whitelist compliance.
   - Spot-check modified C# contracts (no `Start()` deactivation traps, no `{id:02d}` format bugs, no `UnityEngine` leaks in `Aoqi.Core`, no over-defensive bloat).
   - If the task produced visual QA composites, inspect them via an isolated `research` subagent (obeying image context hygiene) before handing off to the user.

---

## 4. Pre-`/compact` & Session Handoff Checklist

Before running `/compact` or closing a long module conversation to start a fresh short chat:

1. Record any newly established cross-module data contract or schema change in `docs/progression/save-and-progression.md` or `docs/architecture/system-map.md`.
2. Record any repeatable pitfall (Rule of Two or >10 min debugging cost) as a 1–3 line bullet in `AGENTS.md` or the relevant `SKILL.md`.
3. Verify `verify_unity_build.ps1` passes and `git status --short` is clean (or clearly documented for the next session).
