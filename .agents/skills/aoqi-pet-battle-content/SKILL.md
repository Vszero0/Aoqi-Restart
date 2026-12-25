---
name: aoqi-pet-battle-content
description: >-
  End-to-end checklist for adding or modifying Aoqi-Restart pets, evolution lines, formations,
  skills, hero skills, passives, and battle effects while enforcing the Flash-first vs H5
  official source selection policy, Aoqi.Core determinism, BattleSaveBridge sync, and EditMode
  test coverage. Use when editing roster overlays, pet-progression.json, pet-dictionary-bio.json,
  RuleSetFactory, pet/effect assets, or Aoqi.Core / Aoqi.Data battle mechanics.
---

# Aoqi Pet, Evolution, Formation & Battle Content Skill

Use this skill whenever adding/updating **pets, evolutions, formations, skills, passives, hero skills, battle animations/effects, or battle primitives** so the right official source (Flash vs H5) is chosen up front and no downstream sync point (Save, Tactics UI, BattleSession, Progression, Replay Fingerprint) is missed.

---

## 1. Official Source Selection Matrix (`aoqi-flash` vs `aoqi-h5` — Read First!)

Never guess or mix sources blindly. `LocalAssets/raw/` contains BOTH official clients with strictly separated roles:

| Content Category | Authoritative Source | Exact Paths | Hard Ban / Conflict Rule |
|---|---|---|---|
| **UI 面板、控件、图标、Tips、布局配置** | **Flash ONLY** | `LocalAssets/raw/aoqi-flash/ui_core/`, `ui_panels/`, `client/flash_version_manifest.xml` | **NEVER** use `aoqi-h5/ui/*.fui`, `*_atlas0.png`, or H5 UI layout JSONs (reworked mobile style → guaranteed rework!) |
| **战斗动作、受击帧事件、普攻/超杀/Buff 特效** | **Flash First** | `aoqi-flash/action/action*.swf`, `effect_normal/`, `effect_super/`, `buffers/`, `common/battle*.swf` | Vector Flash SWFs scale losslessly and preserve classic 2012–2013 timing/VFX; do **not** replace with H5 `.mix` / `.fui` battle UI |
| **场景、大地图、BGM** | **Flash ONLY** | `aoqi-flash/scenes/`, `map_areas/`, `music/` | Never pull H5 battleground/map UI to replace Flash scenes |
| **经典五王交互逻辑、阵型/面板行为、老版配置核验** | **Flash First** | `aoqi-flash/client/flash_main_config.xml`, `ui_core/config_config.swf`, decompiled AS3 (`LocalAssets/work/phase2_as3/`) | When H5 modern data differs from classic 2012–2013 Flash behavior, **Flash wins** |
| **大批量结构化静态数据查表（文案/图鉴/进化/经验/数值基线）** | **H5 JSON (cross-check vs Flash era)** | `aoqi-h5/petdictionarydata.json`, `aoqi-h5/petdata.json`, `aoqi-h5/ConfigureFormationDefines.json`, `aoqi-h5/config/{petevoconfig,petinfoconfig,skill_config,skill_desc_config,heroskillconfig,buffer_config,itemdata,npcconfig,stargodconfig,stargoditem,titleconfig}.json` | Convenient UTF-8 JSON for bulk lookup, **but** always filter out post-2013 modern power-creep/mechanics and cross-check against Flash `config_config.swf` / AS3 when in doubt |
| **精灵静态头像 / 立绘参考** | **Flash or H5 PNG** | Flash `action*.swf` static frame / `aoqi-h5/pets/{id}/{fang,static,large}_{id}.png` | Prefer consistent visual style per pack; verify native body proportions against Flash battle stage |

*(Never commit anything under `LocalAssets/`; only commit clean project JSON extracts under `Assets/_Project/Configs/`.)*

---

## 2. Unit Catalog Load & Merge Chain

`GameFlowManager.LoadUnitCatalog()` loads and merges units in this exact order (later overlays replace same `id`):
1. `docs/design/mvp-roster.json` (15 core Five-Kings-era units & bosses)
2. `Assets/_Project/Configs/world-roster-overlay.json` (classic starters & world units, e.g., `1` 小爆, `4` 小酷, `7` 小蓝)
3. `Assets/_Project/Configs/evolution-roster-overlay.json` (evolution forms, e.g., `2` 爆爆, `3` 爆爆龙, etc.)
4. `ExternalData/packs/base/data/roster.json` (optional external pack overlay at runtime)

### Strict `CatalogReader` Schema Reference (`Aoqi.Core` Enums)
All JSON fields are strictly validated by `CatalogReader` (`StrictJson` rejects unknown keys or out-of-range numbers):
- **Element (11)**: `水, 火, 草, 光, 暗, 武, 机械, 风, 电, 土, 龙`
- **Role (6)**: `肉盾, 利爪, 平衡, 治疗, 魔法, 射击`
- **Target (8)**: `Enemy, EnemyRandom, EnemyRow, EnemyCol, AllyLow, AllyAll, AllyDead, Self`
- **Channel (3)**: `Physical, Magic, Super`
- **Condition (2)**: `Always, OnHit` (`OnHit` requires a preceding `Damage` effect in the same skill)
- **PassiveHook (6)**: `BattleStart, OnBlock, OnKill, OnDamaged, OnLethal, OnRoundStart`
  - `Counter` is valid **only** under `OnBlock`.
  - `SurviveLethal` is valid **only** under `OnLethal` (and `OnLethal` must contain exactly 1 `SurviveLethal` with `Condition.Always`).
- **Primitive (11)** & required fields:
  - `Damage` / `Counter`: `channel`, `powerBP` (`1..30000`)
  - `Heal`: `stat` (`MAtk` or `SAtk`), `powerBP` (`1..30000`)
  - `ModifyQi`: `amount` (`-100..100`, non-zero)
  - `Shield` / `Revive`: `powerBP` (`1..10000`)
  - `SurviveLethal`: `powerBP` (`1..5000`)
  - `AddBuff`: `stat` (`PAtk..DamageReduce`, excluding `Speed`), `amountBP` (`1..10000`), `turns` (`1..10`)
  - `Taunt`: `turns` (`1..10`)
  - `InflictStatus`: `stat` (`Burn/Freeze/Poison` with `value 1..5000`; `Stun/Sleep/Immune` with `value 1`; `PAtk..DamageReduce` debuff with `value -10000..-1`), `turns` (`1..10`)
  - `Dispel`: `value` (`+1` for enemy target, `-1` for ally target)
- **HeroSkill**: `name`, `loreDescription`, `requiredFaction`, `minCount` (`1..5`), `effects` (requires matching `faction` string on participating units).

### Official `petdictionarydata.json` Numeric Enum Lookup (NEVER Guess Role/Element!)
Always verify from `LocalAssets/raw/aoqi-h5/petdictionarydata.json` (`row[8]` = element, `row[9]` = role) and cross-check `petdata.json` `BaseStatuses`:
- **Classic Role (`row[9]`)**: `1 = 利爪`, `2 = 魔法`, `3 = 射击`, `4 = 治疗`, `5 = 平衡`, `6 = 肉盾`
- **Classic Element (`row[8]`)**: `2 = 草`, `3 = 水`, `4 = 火`, `5 = 风`, `6 = 电`, `7 = 土`, `8 = 暗`, `9 = 龙`, `11 = 光`, `13 = 机械`, `14 = 武` *(later fused/modern IDs like `16/18/20` map back to their classic Five-Kings base element: `16 → 光`, `18 → 暗`, `20 → 火`)*
- **`expType` in `pet-progression.json`**: Our `expTables` defines curves `1`, `2`, `3` only; official H5 `ExpType=0` maps to `"expType": 1`.

---

## 3. Multi-Layer Sync Checklists (Avoid Partial Wiring)

### A. Adding or Updating a Pet / Evolution Line (Complete 6-Config + Pack + Test Checklist)
1. **Roster Overlay JSON**: Add base form to `Assets/_Project/Configs/world-roster-overlay.json` and evolutions to `Assets/_Project/Configs/evolution-roster-overlay.json` (unique `id`, exact `officialPetId`, verified official `element`/`role`, skills from `skill_desc_config.json`).
2. **Progression Config (`Assets/_Project/Configs/pet-progression.json`)**:
   - Add entry under `"units"` (`expType` ∈ `{1,2,3}`, `basicExp`, `referenceLevel`, optional `fallbackVisualUnitId`).
   - Add evolution edges under `"evolutions"` (`fromUnitId`, `toUnitId`, `requiredLevel`, `method`).
3. **Dictionary Bio (`Assets/_Project/Configs/pet-dictionary-bio.json`)**:
   - Add exact official `height`, `weight`, `favour`, `birthPlace`, `desc` from `petdictionarydata.json` (every roster unit MUST have a bio entry!).
4. **Collection Catalog (`Assets/_Project/Configs/pet-collection-catalog.json`)**:
   - Add collectable pets & evolutions with matching `acquireMode` (`WildCapture` / `Evolution` / `BossChallenge`) and valid `targetId`.
5. **Wild Habitat Config (`Assets/_Project/Configs/wild-encounters.json`)** *(if catchable in the wild)*:
   - Register spawn coordinates (`obs_alpha == 0`), level range, `isRare`, `baseCaptureRatePct`, `formationId`, `escortUnitIds`, and export official 12-frame walking sheet via `aoqi-world-scene/scripts/export_scenepets_official.py` if available.
6. **Runtime 7-File Visual Pack & ID Map**:
   - Run `python .agents/skills/aoqi-asset-pipeline/scripts/pack_units.py --ids <list>` to pack all 7 files into `ExternalData/packs/base/units/{unitId}/` and update `LocalAssets/id-map.json`, then verify `MISSING visuals: 0` via `audit_local_assets.py`.
7. **EditMode Regression Assertions**:
   - Update exact count assertions in `Assets/_Project/Tests/EditMode/PrologueInfrastructureTests.cs` (`catalog.Count` + evolution chain assertions), `SaveProfileTests.cs` (`mvp+world` count & `mvp+world+evo` count), and `CollectionSystemTests.cs` (`catalog.Entries.Count`).

### B. Adding or Changing a Formation (4-Place Sync!)
Every formation code (currently 10: `P, M, G, C, E, H, D, S, W, Q`) MUST stay synchronized across **all four** layers:
1. **Core Rules**: `Assets/_Project/Scripts/Data/RuleSetFactory.cs` → `CreateFiveKingsV1()` (`formations` dictionary: bonus stat, bonus BP, and 5 grid cell indices `1..9`).
2. **Save Schema**: `Assets/_Project/Scripts/Data/SaveProfileModels.cs` → `FormationSaveData.ClassicFormationIds` (or unlock flow via `RewardEntry.Formation`).
3. **Battle Session**: `Assets/_Project/Scripts/Runtime/Session/BattleSession.cs` → `FormationCodes` & `FormationNames` (keeps index alignment 1:1!).
4. **Tactics UI**: `Assets/_Project/Scripts/Runtime/UI/TacticsPanelController.cs` + `tactics-1to1-layout.json` (if selectable in Tactics panel).

### C. Modifying `Aoqi.Core` Battle Mechanics
1. **Determinism Iron Rules**:
   - Zero `UnityEngine`, `System.Random`, wall-clock time, or static mutable state in `Aoqi.Core`.
   - Never iterate a `Dictionary` to decide execution order; use fixed slot order or sorted keys.
   - Document any RNG draw changes in `docs/design/architecture.md` and `docs/design/battle-rules.md`, and update golden replay tests if rule version changes.
2. **Event & HP Bridge Contract**:
   - If you add a new `EventKind` that changes unit HP, update **both** `BattleStageView`/`BattlePlaybackController` AND `BattleSaveBridge.ExtractRemainingHp(...)` so out-of-battle HP persistence stays exact!

---

## 4. Verification Gate

1. Add or update NUnit assertions in `Assets/_Project/Tests/EditMode/` (`BattleRulesTests.cs`, `DataTests.cs`, `RosterSmokeTests.cs`, `SaveProfileTests.cs`) covering the new unit, evolution, formation, or mechanic.
2. Run:
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-codex-and-verify/scripts/verify_unity_build.ps1"
   ```
3. Confirm all 5 assemblies compile cleanly and every test fixture passes (`failed=0`).
