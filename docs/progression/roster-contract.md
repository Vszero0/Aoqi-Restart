# 精灵名册与数据校验契约 (`roster-contract.md`)

> 本文档定义 `Aoqi.Data` 中精灵名册的**多层合并机制**、overlay 与 `cultivation-v1/` 双表边界、`CatalogReader` 严格校验契约与 Boss 覆写规范。  
> 完整时代范围、1.0 精选 120 宠基线与挑战驱动增量（当前 **146 宠 / 149 条 V1 培养配置**）见 [roster-roadmap.md](./roster-roadmap.md)；基础 15 宠核心数据文件仍保留在 `docs/design/mvp-roster.json`（供运行时/测试/脚本直读兼容）。

---

## 1. 名册合并架构与双表职责边界

### 1.1 运行期名册叠加链（`GameFlowManager.LoadProjectCatalog()`）
按以下顺序加载并合并名册（同 `id` 后者覆盖前者）：

1. **`docs/design/mvp-roster.json`** — 15 只初代五王时代核心精灵与经典 Boss（`1001–1005` 五王、`1006–1008` 梦之队初始三宠、`1009–1013` 星格/洛萨/千鸟丸/暗沙/武月天、`9001–9002` 黄金圣龙/碎空终结者，模板已回归标准玩家面板）。
2. **`Assets/_Project/Configs/world-roster-overlay.json`** — 御三家、序章切磋宠、大世界野外基础形态与 13 只 BOSS 克星叠加层（48 宠）。
3. **`Assets/_Project/Configs/evolution-roster-overlay.json`** — 官方进化形态与挑战驱动增量叠加层（83 宠；三层合并总计 **146 宠**，含阿修、小不/不死星、修尔考验敌阵与首只神草宠 `1243 泰坦撒古特`）。
4. **`ExternalData/packs/base/data/roster.json`**（可选）— 外部表现包/Mod 叠加层。

### 1.2 旧名册 Overlay 与现役 `cultivation-v1/` 的职责分工
- **旧三层 Overlay（按项目 `unitId` 索引）**：服务于大世界名册展示、图鉴/进化链基础身份、旧 `BattleEngine`（序章脚本教学战与既有回放）与 `CatalogReader` 兼容测试。
- **现役培养与战斗 V1 真源（`Assets/_Project/Configs/cultivation-v1/*.json`，按 `officialPetId` 索引）**：
  - 由离线构建管线从本地 `LocalAssets/raw/aoqi-flash/`（优先）与 `aoqi-h5/`（核对）生成 `pets-v1.json`（当前 **149 条**）、`element-matrix-v1.json`（25×25 **625 格**）、`formations-v1.json`、`hero-skills-v1.json`、`potentials-v1.json`、`stargods-v1.json` 与 `manifest-v1.json`（SHA-256 指纹锁）。
  - 现役培养面板（`PetStatCalculatorV1`）与默认战斗（`BattleEngineV1` + `ClassicSkillBook`）均以 `CultivationV1Catalog` 为唯一数值真源，严禁手工估算 `baseStats`。
  - **编号冲突隔离（`CultivationV1Catalog`）**：存档与大世界按 `unitId` 索引，V1 数值与技能按 `officialPetId` 索引；17 只历史项目编号与官方号不同的精灵（尤其是 `1007/1008/1013` 的哆啦梦梦/热血梦梦/武月天 vs 官方同号的机甲/神盾阿瑞斯）由映射层严格隔离，绝不混用。

---

## 2. `CatalogReader` 严格校验契约（`Aoqi.Data`）

`CatalogReader.Parse(string json)` / `CatalogReader.Merge(...)` 使用 `Newtonsoft.Json` 严格反序列化：
- 拒绝未知字段、重复键、空根与非法类型（禁止字符串/小数隐式转整数）。
- `id` 为唯一正整数；`officialPetId` 为可空正整数（与百田官方 `RaceId` 一一映射，同步记入 `LocalAssets/id-map.json`）。
- **`element`（25 属性，与 `Aoqi.Core.Element` 逐字匹配）**：
  - 20 基础属性：`普 / 草 / 水 / 火 / 风 / 电 / 土 / 暗 / 龙 / 冰 / 光 / 飞行 / 机械 / 武 / 美食 / 超能 / 幻化 / 恶魔 / 萌 / 战神`
  - 5 初代神属性：`神草 / 神水 / 神火 / 神暗 / 神光`
- **`role`（8 经典非神职职业，与 `Aoqi.Core.Role` 逐字匹配）**：`利爪 / 魔法 / 射击 / 治疗 / 平衡 / 肉盾 / 英雄 / 召唤师`。
- `baseStats` 必须且仅含 8 个非负整数键（允许原版 0 防如热血梦梦/诺亚，`hp/speed` 必须为正整数）；可选 `innateRatesBP`、`basicPower`。
- `normalSkill`、`superSkill` 含非空 `name`、可选 `loreDescription` 及有序 `effects`（1–8 项）；`passive` 按 `PassiveHook` 挂载；`heroSkill`（可选）定义英雄光环。

---

## 3. 核心效果原语速查（`Aoqi.Core` 旧模板与通用契约）

每项效果均包含 `type` 与 `target`，`condition` 缺省为 `always`（`onHit` 仅允许用于同技能 `damage` 之后；支持 `targetIsBoss` 与 `maxTriggers` 供 Boss 克星使用）。现役 `BattleEngineV1` 技能行为见 [classic-skills-v1.md](../battle/classic-skills-v1.md) 与 `BattleTechniquesV1.cs` / `SkillEffectsV1.cs`。

| `type` | 常用 `target` | 参数与语义 |
| :--- | :--- | :--- |
| `damage` | `enemy` / `enemyRandom` / `enemyRow` / `enemyCol` | `channel`：`physical` / `magic` / `super`；`powerBP`：`1..30000`；多目标逐个独立判定命中/暴击/格挡 |
| `heal` | `allyLow` / `allyAll` / `self` | `stat`：`mAtk` / `sAtk`；`powerBP`：`1..30000`；按职业治疗系数结算 |
| `modifyQi` | `self` / `allyLow` / `enemy` / `enemyRow` | `amount`：`-100..100` 非零整数（气势点） |
| `shield` | `self` / `allyLow` | `powerBP`：`1..10000`；按最大生命比例生成护盾 |
| `revive` | `allyDead` | `powerBP`：`1..10000`；原格恢复指定比例最大生命，气势归 0 |
| `addBuff` | `self` / `allyAll` / `enemy` | 正向属性/概率/减伤/增伤（`turns`：`1..10`） |
| `inflictStatus` | `enemy` / `enemyRow` / `enemyCol` / `self` / `allyAll` | 异常（烧伤/冻伤/中毒）、控制（眩晕/睡眠）、免疫或负向减益（`turns`：`1..10`） |
| `dispel` | `enemy` / `allyAll` / `self` | `1` 驱散敌方增益 / `-1` 净化己方负面 |
| `taunt` | `self` | `turns`：`1..10`；刷新自身嘲讽 |
| `counter` / `surviveLethal` | 仅限被动 `onBlock` / `onLethal` | 格挡反击 / 致命伤害锁血不灭 |

---

## 4. 关卡 Boss 覆写契约（`EncounterOverride` / `ChallengeUnitSlotDef`）

- 挑战/主线/试用 Boss 战绝不污染精灵模板，而是在关卡/挑战配置（`challenges/*.json`、`quest-battles.json`、`PetTrialService`）中声明：
  - `isBoss` / `isBossEncounter: true`（激活 Boss 克星 `targetIsBoss` 与单体首领中央偏下构图）；
  - `bossHpMultiplierBP` / `statMultipliersBP`（如 `25000` = 2.5× 血量、`50000` = 5× 血量）；
  - 可选 `bossTraits`。
- 玩家通过奖励/捕捉/进化获得的同模板精灵一律回落到干净的标准玩家面板。

---

## 5. 回归测试覆盖

- **V1 身份与全形态技能**：[BattleIdentityTests.cs](../../Assets/_Project/Tests/EditMode/BattleIdentityTests.cs)、[ClassicBattleTests.cs](../../Assets/_Project/Tests/EditMode/ClassicBattleTests.cs)、[ChallengeAndGodElementTests.cs](../../Assets/_Project/Tests/EditMode/ChallengeAndGodElementTests.cs)（验证 146/149 宠身份映射、25×25 神属矩阵、技能结算与无损进化）。
- **旧名册与兼容冒烟**：[RosterSmokeTests.cs](../../Assets/_Project/Tests/EditMode/RosterSmokeTests.cs)（标准五王 vs 混编 `seed = 1` 100 次确定性复算及黄金圣龙/碎空终结者/星格/洛萨/诺亚/Boss 克星边界校验）。
