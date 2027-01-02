---
name: aoqi-pet-battle-content
description: >-
  End-to-end checklist for adding or modifying Aoqi-Restart pets, evolution lines, formations,
  skills, hero skills, passives, and battle effects while enforcing the Flash-first vs H5
  official source selection policy, CultivationV1 & 25-element sync, Aoqi.Core determinism,
  BattleV1Bridge/BattleSaveBridge sync, and EditMode test coverage. Use when editing roster
  overlays, cultivation-v1/*.json, ClassicSkillBook, pet-progression.json, pet-dictionary-bio.json,
  RuleSetFactory, pet/effect assets, or Aoqi.Core / Aoqi.Data battle mechanics.
  For Flash 战斗表现、演出考古、伤害跳字、判定字、连击板、受击、红边、震屏或倍速回放, use §3D.
---

# Aoqi Pet, Evolution, Formation & Battle Content Skill

只查或改战斗演出时直接读 §3D 和[战斗演出规范](../../../docs/battle/visual-spec.md)。涉及精灵身份、成长、技能规则或战报字段时，再走 §2 和 §3A–C 的双表同步。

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
   - `Assets/_Project/Configs/evolution-roster-overlay.json` (evolutions and challenge additions, verify current totals from the merged roster)
   - `ExternalData/packs/base/data/roster.json` (optional runtime overlay)
2. **Active CultivationV1 Source of Truth (indexed by `officialPetId`)** — loaded by `CultivationV1Catalog`:
   - `Assets/_Project/Configs/cultivation-v1/pets-v1.json` (count in manifest), `element-matrix-v1.json` (**25×25 = 625 cells**), `formations-v1.json` (10 formations), `hero-skills-v1.json` (53), `potentials-v1.json` (36), `stargods-v1.json` (46), and **`manifest-v1.json`** (strict SHA-256 fingerprint lock!).
   - **ID Conflict Isolation**: Some legacy units have `unitId != officialPetId` (notably `1007` 哆啦梦梦 / `1008` 热血梦梦 / `1013` 武月天 vs official `1007/1008` mechs & `1013` 神盾阿瑞斯). `CultivationV1Catalog` maps `unitId <-> officialPetId` explicitly — NEVER merge by name or assume `unitId == officialPetId`!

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
   - Follow [the timeline packaging sequence](../../../docs/pipeline/asset-pipeline.md) and §3D. The base packer subsamples clips. Stage and verify before publishing. The timeline updater expects multiline records with `unitId` first. Preserve unrelated records.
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

### D. 战斗演出与命中反馈

1. **先确认范围。** 只考古时交付证据、逐帧差异和不确定项。只改表现时读取已有战报，不改 Core、数值、技能目标或 RNG。原版 Flash 战斗没有音效，现有战斗音效是项目作者额外加入的重制版体验增强，保持现状。声音不能作为 Flash 命中帧证据。
2. **分开查身份和时间。** 用项目 `unitId` 找运行时配置，用 `officialPetId` 查 Flash。例如诺亚 1001 → 496 → 200496。查 `SkillConfigXML` 的 action、jump、effect、pos、shock、black、hideother 和嵌入播片。核对动作出特效点与目标特效的全部 `bubble`，保留第一段延迟。复打包用 [aoqi-asset-pipeline](../aoqi-asset-pipeline/SKILL.md)。
3. **分清一次出手、攻击判定和视觉分段。** 先对照 `BattleCastPlan` 的目标和 `HitRolled`，再跟踪 `Impact → Pulse → ResolveStrike`。不要把一排目标拆成多次攻击，或把六个视觉命中写成六次实际扣血。复测纯盾、破盾穿透、零段、闪避、免疫、格挡、反击与致死。检查生命和护盾累计值守恒、主伤害提交一次。
4. **按现象排查。** 判定字查 `BattleAvatar.getAvatarPos`、前后朝向和 `ElementBP`。数字挤压先看同目标旧串是否从当前位置继续上推，不能把短暂交叠直接改成分列。连击第一段可闪，第二个有效段建板，末击单跳。受击沿用 `hurt`，不加额外停顿、染色或横摆。状态演出核实 `hd` 和 `beffect`，不把不死星剩 1 HP 当成被动生效证据。
5. **分开验证三种时间。** 攻击命令共享暴击红边，连击按受伤目标叠加，红边不套震屏锁。震屏在 40/80/120 ms 偏移、归位、解锁。连击板退场独立计时。全屏播片检查预加载、重播和换队释放，浮字静默不能连带关闭 FightingTop。
6. **按目标核对状态组。** 对照 `BufferDescConfigXML.beffect`、`bhs` 与 `BattleStatusFeedback`。升降档位选择子片，不按属性变化条数逐条弹字。原服编号缺失时记录推定条件。痛苦等来源随扣血数字出现，未匹配的名称保留在战报。
7. **排查普攻与反击。** 按 R4 核对 `normalGeometry.bounds` 和左右阵营近身点。正向取右边界、反向取左边界，目标技能层与身体朝向相反。不要把图集长边或待机宽度的一半当作近身距离。
8. **排查超杀几何。** 对照 `ApproachCommand`、`showSkillEffect` 和 `superGeometry`，区分目标注册点 10 与身体中心 5，核对目标技能层翻转、施法者和受击者的间距、裁切与打包缩放。按 [R3](../../../docs/battle/visual-spec.md) 复验双侧与多目标。
9. **排查播片。** 对照 [R5](../../../docs/battle/visual-spec.md) 查种族、内部技能号和时机。`bac` 在准备前，`ssnc` 在技能名前。末帧回调不多停一帧。按参战外观预加载，共用片按名保留。重制版只为星格 1009 的 200076 复用 210076 的播片条件，不套用其余技能配置。
10. **验收。** 取[演出规范第 7 节](../../../docs/battle/visual-spec.md)的对应样例，按 [aoqi-unity-verify](../aoqi-unity-verify/SKILL.md) 做常速、4× 和生命周期对照。明确标记推演、实测和临时压力条件，不把测试改招写回正式表。

---

## 4. Verification Gate

1. Update relevant NUnit tests under `Assets/_Project/Tests/EditMode/`.
2. Run the cross-platform verifier (Win / macOS / Linux):
   ```bash
   python "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-unity-verify/scripts/verify_unity_build.py"
   ```
3. Confirm all 5 assemblies compile cleanly (`0 errors`) and all current EditMode tests pass (`failed=0`).
