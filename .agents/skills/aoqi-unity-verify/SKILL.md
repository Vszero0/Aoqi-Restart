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

### 战斗回放验收

- 手动推进多步后立刻用 `Camera.Render()` 抓图时，先调用 `UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups()`。新建组未刷新会让精灵记录存在、截图却缺字。只加在离线抓图工具中。

- 触及战斗演出时，编译与 EditMode 通过后再用 Unity Play Mode 检查。主项目已锁时，独立使用未锁的隔离项目，检查该项目自身的锁。保持 Scripts、Configs、Resources、Packages、ProjectSettings 和 `docs/design/mvp-roster.json` 同版本，外部包由 `external_root.txt` 指向。检查培养表与 manifest 的字节和换行，遇到指纹不符不要绕过校验。
- 按[战斗演出规范第 7 节](../../../docs/battle/visual-spec.md)选取相关样本。改前先保存战报与素材快照，改后复用相同阵容、种子和战报。比较事件顺序、目标、血盾变化、胜负与抽取次数。逐帧记录首击相对时间、命中标记、红边重启及层数、背景与战场位移。旧红边未消失不能算新触发。
- 1× 用小步长定位边界，再以 4× 配合 30/60/120 FPS 的输入步长与不同起播偏移复测。区分命中数、亮起的采样帧、连续红色区间和叠加层数。多目标取同帧有无红边对照，检查中央与按钮区。复测暂停、跳过、结算、清场和换队。步长测试不代表设备帧率或内存实测。
- 标注正式战报与构造样本。五目标诺亚只用于隔离压力测试。对照图以静帧拼图为主，报告和采样 CSV 放 `LocalAssets/work/`，不提交。没有运行旧客户端时明确写明 Flash 侧依据为脚本与时间轴推演。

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
