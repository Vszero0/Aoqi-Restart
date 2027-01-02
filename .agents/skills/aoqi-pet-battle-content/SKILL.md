---
name: aoqi-pet-battle-content
description: >-
  End-to-end checklist for adding or modifying Aoqi-Restart pets, evolution lines, formations,
  skills, hero skills, passives, and battle effects while enforcing the Flash-first vs H5
  official source selection policy, CultivationV1 & 25-element sync, Aoqi.Core determinism,
  BattleV1Bridge/BattleSaveBridge sync, and EditMode test coverage. Use when editing roster
  overlays, cultivation-v1/*.json, ClassicSkillBook, pet-progression.json, pet-dictionary-bio.json,
  RuleSetFactory, pet/effect assets, or Aoqi.Core / Aoqi.Data battle mechanics.
---

# Aoqi Pet, Evolution, Formation & Battle Content Skill

Use this skill whenever adding/updating **pets, evolutions, formations, skills, passives, hero skills, battle animations/effects, or battle primitives** so the right official source (Flash vs H5) is chosen up front and **both** legacy overlay configs AND the active **CultivationV1 (`cultivation-v1/*.json` + `ClassicSkillBook`)** pipeline stay 100% synchronized.

---

## 1. Official Source Selection Matrix (`aoqi-flash` vs `aoqi-h5` — Read First!)

Never guess or mix sources blindly. `LocalAssets/raw/` contains BOTH official clients with strictly separated roles:

| Content Category | Authoritative Source | Exact Paths | Hard Ban / Conflict Rule |
|---|---|---|---|
| **UI 面板、控件、图标、Tips、布局配置** | **Flash ONLY** | `LocalAssets/raw/aoqi-flash/ui_core/`, `ui_panels/`, `client/flash_version_manifest.xml` | **NEVER** use `aoqi-h5/ui/*.fui`, `*_atlas0.png`, or H5 UI layout JSONs |
| **战斗动作、受击帧事件、普攻/超杀/Buff 特效** | **Flash First** | `aoqi-flash/action/action*.swf`, `effect_normal/`, `effect_super/`, `buffers/`, `common/battle*.swf` | Vector Flash SWFs scale losslessly; do **not** replace with H5 `.mix` / `.fui` |
| **场景、大地图、BGM** | **Flash ONLY** | `aoqi-flash/scenes/`, `map_areas/`, `music/` | Never pull H5 battleground/map UI to replace Flash scenes |
| **经典时代逻辑、阵型/属性克制、潜能/星神源码核验** | **Flash First** | `aoqi-flash/client/flash_main_config.xml`, `ui_core/config_config.swf`, `LocalAssets/work/m1/` | When H5 modern data conflicts with classic/initial-God era Flash behavior, **Flash wins** |
| **大批量结构化静态数据查表（文案/图鉴/进化/经验/数值基线）** | **H5 JSON (cross-check vs Flash)** | `aoqi-h5/petdictionarydata.json`, `aoqi-h5/petdata.json`, `aoqi-h5/ConfigureFormationDefines.json`, `aoqi-h5/config/*.json` | Convenient UTF-8 JSON for bulk lookup; strictly exclude post-2016 超神/神职/强化神属 (`10021..10028`) and cross-check Flash when in doubt |
| **精灵静态头像 / 立绘参考** | **Flash or H5 PNG** | Flash `peticon*.swf` / `action*.swf` / `aoqi-h5/pets/{id}/{fang,static,large}_{id}.png` | Verify native body proportions against Flash battle stage (`measure_battle_motion.py`) |

*(Never commit anything under `LocalAssets/`; only commit clean project JSON extracts under `Assets/_Project/Configs/`.)*

---

## 2. Dual-Table Catalog Architecture (Legacy Overlays + Active `CultivationV1`)

1. **Legacy 3-Layer Overlays (indexed by project `unitId`)** — loaded by `GameFlowManager.LoadProjectCatalog()` (later replaces same `id`):
   - `docs/design/mvp-roster.json` (15 core units & bosses)
   - `Assets/_Project/Configs/world-roster-overlay.json` (48 base/world/boss-buster units)
   - `Assets/_Project/Configs/evolution-roster-overlay.json` (83 evolutions & challenge-driven additions; merged = **146 units**)
   - `ExternalData/packs/base/data/roster.json` (optional runtime overlay)
2. **Active CultivationV1 Source of Truth (indexed by `officialPetId`)** — loaded by `CultivationV1Catalog`:
   - `Assets/_Project/Configs/cultivation-v1/pets-v1.json` (**149 entries**), `element-matrix-v1.json` (**25×25 = 625 cells**), `formations-v1.json` (10 formations), `hero-skills-v1.json` (53), `potentials-v1.json` (36), `stargods-v1.json` (46), and **`manifest-v1.json`** (strict SHA-256 fingerprint lock!).
   - **ID Conflict Isolation**: 17 legacy units have `unitId != officialPetId` (notably `1007` 哆啦梦梦 / `1008` 热血梦梦 / `1013` 武月天 vs official `1007/1008` mechs & `1013` 神盾阿瑞斯). `CultivationV1Catalog` maps `unitId <-> officialPetId` explicitly — NEVER merge by name or assume `unitId == officialPetId`!

### Strict `Aoqi.Core` Enums (Era Boundary: 20 Base + 5 Initial God Elements, Pre-2016)
- **Element (25)**:
  - 20 Base (`PetAttr 1..20`): `普, 草, 水, 火, 风, 电, 土, 暗, 龙, 冰, 光, 飞行, 机械, 武, 美食, 超能, 幻化, 恶魔, 萌, 战神`
  - 5 Initial God (`PetAttr 21..25`): `神草, 神水, 神火, 神暗, 神光`
  - **NEVER** remap classic elements (`16/18/20` etc.) back into old 11 elements, and **NEVER** add post-2016 超神/神职/强化神属 (`10021..10028`).
- **Role (8)**: `利爪, 魔法, 射击, 治疗, 平衡, 肉盾, 英雄, 召唤师`
- **Legacy `CatalogReader` Primitives** (for prologue/legacy overlay compatibility):
  - Target: `Enemy, EnemyRandom, EnemyRow, EnemyCol, AllyLow, AllyAll, AllyDead, Self`
  - Channel: `Physical, Magic, Super`; Condition: `Always, OnHit, TargetIsBoss`
  - PassiveHook: `BattleStart, OnBlock, OnKill, OnDamaged, OnLethal, OnRoundStart`
  - Primitives: `Damage, Counter, Heal, ModifyQi, Shield, Revive, SurviveLethal, AddBuff, Taunt, InflictStatus, Dispel`

### Official `petdictionarydata.json` Numeric Enum Lookup (NEVER Guess!)
Always verify from `LocalAssets/raw/aoqi-h5/petdictionarydata.json` (`row[8]` = `PetAttr`, `row[9]` = `PetJob`) and cross-check `petdata.json` `BaseStatuses`:
- **Role (`row[9]`)**: `1 = 利爪`, `2 = 魔法`, `3 = 射击`, `4 = 治疗`, `5 = 平衡`, `6 = 肉盾`, `7 = 英雄`, `8 = 召唤师`
- **Element (`row[8]`)**: `1 = 普`, `2 = 草`, `3 = 水`, `4 = 火`, `5 = 风`, `6 = 电`, `7 = 土`, `8 = 暗`, `9 = 龙`, `10 = 冰`, `11 = 光`, `12 = 飞行`, `13 = 机械`, `14 = 武`, `15 = 美食`, `16 = 超能`, `17 = 幻化`, `18 = 恶魔`, `19 = 萌`, `20 = 战神`, `21 = 神草`, `22 = 神水`, `23 = 神火`, `24 = 神暗`, `25 = 神光`
- **`expType` in `pet-progression.json`**: Curves `1`, `2`, `3` only; official H5 `ExpType=0` maps to `"expType": 1`.

---

## 3. Multi-Layer Sync Checklists (Avoid Partial Wiring)

### A. Adding or Updating a Pet / Evolution Line (Complete 8-Step Sync Checklist)
1. **Roster Overlay JSON**: Add base form to `world-roster-overlay.json` and evolutions/challenge units to `evolution-roster-overlay.json` (unique `id`, exact `officialPetId`, exact 25-element & 8-role strings).
2. **CultivationV1 Source & Fingerprint (`Assets/_Project/Configs/cultivation-v1/`)**:
   - Update `pets-v1.json` with exact official Flash/H5 `baseStats8`, `basicPower`, `innateHiddenBp`, `attackChannel`, `element`, `job`, `suitPotentials`, `recPotential`, `starGodSlotLevels`, `heroSkillId`.
   - **MUST recompute `manifest-v1.json`** (each file entry is `{"count": N, "sha256": "..."}`, never a flat string; `dataFingerprint = SHA256(UTF8(ruleVersion + "\n" + sorted(filename + " " + sha256 + "\n")))`) AND update `CultivationV1Catalog.cs` (`Fingerprint`, `ManifestHash`, plus explicit `UnitId` collision remaps like `1003 => 2003, 1012 => 2012`), or integrity checks will fail.
3. **V1 Skill Registration (`Assets/_Project/Scripts/Data/ClassicSkillBook.cs`)**:
   - Ensure the new `officialPetId`'s normal & super skills are registered in `ClassicSkillBook` (and `BattleTechniquesV1.cs` if introducing a new special mechanic), with accurate descriptions matching `skill_desc_config.json`.
   - **Level-Scaled Flat Buffs & Small-Form Pitfall**: Any flat stat buff (`*Flat` such as `Feast` / `PowerPill`) MUST scale by `Math.Clamp(u.Entry.Level, 1, 100) / 100`, and small pre-evolutions MUST NOT reuse Lv.100 evolved flat values (`+2000/+5000`), otherwise Lv.50–60 enemies become harder than Lv.100 tanks.
4. **Progression Config (`Assets/_Project/Configs/pet-progression.json`)**:
   - Add entry under `"units"` using exact official `{"expType", "basicExp", "referenceLevel": 100}` (never legacy flat fields, or L1 stat scaling breaks) and any level/challenge evolution edges under `"evolutions"`.
   - In `evolution-roster-overlay.json`, strict `CatalogReader` requires `"passive": []`, `"value"` (not `amountBP`) for `inflictStatus`, and valid `Stat` keys (`pAtk`/`pDef`/`mDef`, never `damageUp`/`allStats`).
5. **Dictionary Bio (`Assets/_Project/Configs/pet-dictionary-bio.json`)**:
   - Add exact official `height`, `weight`, `favour`, `birthPlace`, `desc` from `petdictionarydata.json` (every roster unit MUST have a bio entry!).
6. **Collection Catalog (`Assets/_Project/Configs/pet-collection-catalog.json`)** & **Wild Habitat (`wild-encounters.json`, if wild)**:
   - Register collectable entry (`acquireMode`, `targetId`); if catchable in wild, also export 12-frame walking sheet via `aoqi-world-scene/scripts/export_scenepets_official.py`.
7. **Runtime 7-File Visual Pack, ID Map & Motion Height**:
   - Run `python .agents/skills/aoqi-asset-pipeline/scripts/pack_units.py --ids <list>` (packs `ExternalData/packs/base/units/{unitId}/` and updates `LocalAssets/id-map.json`).
   - After adding the roster and visual entries, run `python .agents/skills/aoqi-asset-pipeline/scripts/pack_battle_timeline.py --ids <project IDs> --publish` to finalize 25 fps battle atlases, timing and motion heights. Keep `battle-visual-config.json` compact single-line-per-unit formatting (avoid reformatting the whole file). The base packer alone subsamples battle clips.
   - Verify `MISSING visuals: 0` via `audit_local_assets.py`.
8. **EditMode Regression Assertions**:
   - Update exact count & identity tests in `PrologueInfrastructureTests.cs`, `SaveProfileTests.cs`, `CollectionSystemTests.cs`, `BattleIdentityTests.cs`, `ClassicBattleTests.cs`, and `ChallengeAndGodElementTests.cs` (if tied to a challenge/God element).

### B. Adding or Changing a Formation (5-Place Sync!)
Every formation code (10 classic: `P, M, G, C, E, H, D, S, W, Q`) MUST stay synchronized across:
1. `Assets/_Project/Configs/cultivation-v1/formations-v1.json` (+ recompute `manifest-v1.json`)
2. `Assets/_Project/Scripts/Data/RuleSetFactory.cs` (legacy compatibility)
3. `Assets/_Project/Scripts/Data/SaveProfileModels.cs` (`FormationSaveData.ClassicFormationIds`)
4. `Assets/_Project/Scripts/Runtime/Session/BattleSession.cs` (`FormationCodes` & `FormationNames`)
5. `Assets/_Project/Scripts/Runtime/UI/TacticsPanelController.cs` + `tactics-1to1-layout.json`

### C. Modifying `Aoqi.Core` Battle Mechanics (`BattleEngineV1` / `BattleEngine`)
1. **Determinism Iron Rules**:
   - Zero `UnityEngine`, `System.Random`, wall-clock time, or static mutable state in `Aoqi.Core`.
   - Never iterate a `Dictionary` to decide execution order; use fixed slot order or sorted keys.
   - Keep prologue scripted battles on legacy `BattleEngine` (`PierceFloorBP = 0`) untouched; new gameplay mechanics belong in `BattleEngineV1` (`PierceFloorBP = 1000` 10% attack pierce floor to avoid tank/cross-level `1`-damage clamping) / `BattleTechniquesV1` / `SkillEffectsV1`.
2. **Event & HP Bridge Contract**:
   - Any new `EventKind` or HP-changing effect must be reflected in `BattleV1Compat`, `BattleCastPlan`/`BattlePlaybackController`, and post-battle HP extraction (`BattleSaveBridge` / `BattleV1Bridge`).

---

## 4. Verification Gate

1. Update relevant NUnit tests under `Assets/_Project/Tests/EditMode/`.
2. Run the cross-platform verifier (Win / macOS / Linux):
   ```bash
   python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-unity-verify/scripts/verify_unity_build.py"
   ```
3. Confirm all 5 assemblies compile cleanly (`0 errors`) and all 25 test fixtures pass (`failed=0`).
