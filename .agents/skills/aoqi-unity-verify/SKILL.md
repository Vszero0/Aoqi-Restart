---
name: aoqi-unity-verify
description: >-
  Shared non-invasive Unity Roslyn+MonoRunner build/test verification and git worktree hygiene
  runbook for all Aoqi-Restart modules (Battle, Save, World, Quest, Challenge, Paperdoll, Editor, UI).
  Use whenever verifying C# or config changes without locking/killing Unity Editor, or working
  across parallel git worktrees.
---

# Aoqi Non-Invasive Unity Verification & Worktree Hygiene Skill

Use this skill for **any** `Aoqi-Restart` module whenever you need to compile/test C# safely alongside an open Unity Editor or work across parallel git worktrees.

---

## 1. Non-Invasive Build & EditMode Test Verification (Single Authoritative Script)

**NEVER** kill a running Unity Editor or invoke `Unity.exe -batchmode` while `Temp/UnityLockfile` exists.

Instead, **after ANY C# or config change**, run the single authoritative cross-platform Roslyn + MonoRunner script from the active repo/worktree root:

```bash
# Cross-platform (Windows / macOS / Linux — recommended)
python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-unity-verify/scripts/verify_unity_build.py"

# Windows PowerShell equivalent
powershell -NoProfile -ExecutionPolicy Bypass -File "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-unity-verify/scripts/verify_unity_build.ps1"
```

### What It Verifies
1. Compiles all 5 project assemblies with Unity's bundled Roslyn (`-langversion:9.0`) into gitignored `LocalAssets/work/verify_build/`:
   - `Aoqi.Core.dll` (zero `UnityEngine` references)
   - `Aoqi.Data.dll`
   - `Aoqi.Runtime.dll` (`UNITY_EDITOR`)
   - `Aoqi.Editor.dll` (`UNITY_EDITOR`)
   - `Aoqi.Tests.EditMode.dll`
2. Builds/runs [MonoRunner.cs](./scripts/MonoRunner.cs) via Unity's bundled `mono` runtime to execute every `[Test]` and `[TestCase]` in `Aoqi.Tests.EditMode`.
3. Automatically falls back to the primary git worktree's `Library/` if invoked inside a fresh git worktree that has not yet been opened in Unity Editor.

### Acceptance Criteria
- Exit code `0`, `ALL 5 ASSEMBLIES COMPILED CLEAN (0 errors)`, **0 warnings** on touched files, and `failed=0` in `MonoRunner`.
- **Headless Mono Gotcha**: `MonoRunner.exe` runs outside Unity's native C++ engine. Any helper called by EditMode tests MUST accept file paths / raw JSON strings or isolate `UnityEngine.Application.*` lookups behind `[MethodImpl(MethodImplOptions.NoInlining)]` (see `PetAssetCache.UnityBioPath` for the pattern).

---

## 2. Git Worktree & External Asset Hygiene

When running a parallel feature branch in a separate git worktree (e.g., `Aoqi-Restart-feat-x`):

1. **Share ExternalData without duplicating GBs of assets**:
   - Place a gitignored `external_root.txt` in the worktree root containing the relative path to the primary repo's `ExternalData` (e.g., `../Aoqi-Restart/ExternalData`).
   - Runtime loaders (`GameFlowManager.ResolveExternalBasePackDir()`) automatically honor `external_root.txt`. Never hardcode machine-specific absolute paths in C# or JSON.
2. **Pre-Delivery / Pre-Commit Hygiene Check**:
   ```bash
   git status --short
   git diff --stat
   ```
   - Confirm **zero** tracked files under `LocalAssets/`, `ExternalData/`, `Assets/StreamingAssets/External/`, or matching `*.swf`, `*.zip`, `external_root.txt`.
   - Confirm no accidental edits to files outside the current task's scope.
   - Spot-check modified C# contracts (no `Start()` deactivation traps, no `{id:02d}` format bugs, no `UnityEngine` leaks in `Aoqi.Core`, lean code without over-defensive boilerplate or redundant tests).

---

## 3. Milestone Wrap-Up Checklist

Before finishing a milestone or compacting/closing a long module conversation:
1. Record any newly established cross-module data contract or schema change in `docs/progression/save-and-progression.md` or `docs/architecture/system-map.md`.
2. Record any repeatable pitfall (Rule of Two or >10 min debugging cost) as a 1–3 line bullet in `AGENTS.md` or the relevant `SKILL.md`.
3. Verify `verify_unity_build.py` passes and `git status --short` is clean.
