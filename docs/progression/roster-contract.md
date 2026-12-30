# 精灵名册与数据校验契约 (`roster-contract.md`)

> 本文档定义 `Aoqi.Data` 中精灵名册的**多层合并机制**、官方 `petdata.json` 自动化编译约定、`CatalogReader` 严格校验契约与技能效果原语表。  
> 完整时代范围与 **1.0 核心闭环 120 宠白名单**见 [roster-roadmap.md](./roster-roadmap.md)；基础 15 宠核心数据文件仍保留在 `docs/design/mvp-roster.json`（供运行时/测试/脚本直读兼容）。

---

## 1. 名册合并架构与 1.0 扩容演进

`GameFlowManager.LoadProjectCatalog()` 按以下顺序加载并合并名册（同 `id` 后者覆盖前者）：

1. **`docs/design/mvp-roster.json`** — 15 只初代五王时代核心精灵与经典 Boss：
   - 初代五王（`1001–1005`）：诺亚（超能）、修尔（恶魔）、帝释天（光）、神盾阿瑞斯（草）、龙炎（战神）
   - 梦之队初始三宠（`1006–1008`）：爱心梦梦、哆啦梦梦、热血梦梦
   - 经典机制代表（`1009–1013`）：星格、洛萨、千鸟丸、暗沙、武月天
   - 经典大 Boss（`9001–9002`）：黄金圣龙、碎空终结者（路线 B 起模板回归标准玩家面板，Boss 血量/特质改由关卡 `EncounterOverride` 注入）
2. **`Assets/_Project/Configs/world-roster-overlay.json`** — 御三家初始形态、序章切磋宠与大世界野外基础形态（当前已录 16 只基础形态，路线 B 扩容至 1.0 全部基础/单阶形态）。
3. **`Assets/_Project/Configs/evolution-roster-overlay.json`** — 对应进化形态叠加层（当前合并总计 **54 宠**；路线 B · Stage 2 按 [roster-roadmap.md](./roster-roadmap.md) 扩容至 **1.0 精选 120 宠**，新增 Boss 克星与生态补齐线）。
4. **`ExternalData/packs/base/data/roster.json`**（可选）— 外部表现包/Mod 叠加层。

> **官方数值自动化生成契约（路线 B · Stage 1 起）**：  
> 严禁再手工估算 `baseStats`。由离线构建脚本读取 `LocalAssets/raw/aoqi-h5/petdata.json`（18 维 `BaseStatuses` 与 `BasicZhanDouLi`）与 `petdictionarydata.json`（官方 20 基础属性 `PetAttr 1..20`、官方职业 `PetJob 1..10` 与进化链），按 [rules.md](../battle/rules.md) 第 2 节原版 `ComputableBattleProperty.as` 公式统一生成 100 级 `baseStats`、先天六维概率 `innateRatesBP` 与 `basicPower`，回写项目纯文本 JSON 配置文件。原表仍留于 Git 忽略目录 `LocalAssets/`。

---

## 2. `CatalogReader` 严格校验契约（`Aoqi.Data`）

`CatalogReader.Parse(string json)` / `CatalogReader.Merge(...)` 使用 `Newtonsoft.Json` 严格反序列化：
- 拒绝未知字段、重复键、空根与非法类型（禁止字符串/小数隐式转整数）。
- `id` 为唯一正整数；`officialPetId` 为可空正整数（与百田官方 `RaceId` 一一映射，同步记入 `LocalAssets/id-map.json`）。
- `element` 必须与 [rules.md](../battle/rules.md) 官方 **20 基础属性**枚举逐字匹配（`普/草/水/火/风/电/土/暗/龙/冰/光/飞行/机械/武/美食/超能/幻化/恶魔/萌/战神`）。
- `role` 必须与 **8 经典非神职职业**枚举逐字匹配（1.0 启用 `利爪/魔法/射击/治疗/平衡/肉盾`，预留 `英雄/召唤师`）。
- `baseStats` 必须且仅含 8 个非负整数键（允许原版 0 防如热血梦梦 `pDef/mDef/sDef=0`、诺亚 `sDef=0`，`hp/speed` 必须为正整数）。
- 可选字段 `innateRatesBP`（`hit/dodge/pierce/block/crit/antiCrit`）、`basicPower`（官方 `BasicZhanDouLi`）。
- `normalSkill`、`superSkill` 含非空 `name`、可选 `loreDescription` 及有序 `effects`（1–8 项）。
- `passive` 支持按 `PassiveHook`（`battleStart` / `onRoundStart` / `onBlock` / `onKill` / `onDamaged` / `onLethal`）挂载；`heroSkill`（可选）定义英雄光环条件与增益。

---

## 3. 核心效果原语速查

每项效果均包含 `type` 与 `target`，`condition` 缺省为 `always`（`onHit` 仅允许用于同技能 `damage` 之后；路线 B 新增 `targetIsBoss` 与可选 `maxTriggers` 供 Boss 克星使用）。

| `type` | 常用 `target` | 参数与语义 |
| :--- | :--- | :--- |
| `damage` | `enemy` / `enemyRandom` / `enemyRow` / `enemyCol` | `channel`：`physical` / `magic` / `super`；`powerBP`：`1..30000`；多目标按选择器序逐个独立抽取命中/暴击/格挡 |
| `heal` | `allyLow` / `allyAll` / `self` | `stat`：`mAtk` / `sAtk`；`powerBP`：`1..30000`；按职业治疗系数结算 |
| `modifyQi` | `self` / `allyLow` / `enemy` / `enemyRow` | `amount`：`-100..100` 非零整数（气势点） |
| `shield` | `self` / `allyLow` | `powerBP`：`1..10000`；盾值取 `max(旧盾, max(1, scale(最大生命, powerBP)))` |
| `revive` | `allyDead` | `powerBP`：`1..10000`；原格恢复指定比例最大生命，气势归 0，不重放 `battleStart` |
| `addBuff` | `self` / `allyAll` / `enemy` | 正向属性/概率/减伤/增伤（`turns`：`1..10`） |
| `inflictStatus` | `enemy` / `enemyRow` / `enemyCol` / `self` / `allyAll` | 异常（烧伤/冻伤/中毒）、控制（眩晕/睡眠）、免疫、或负向减益（`turns`：`1..10`） |
| `dispel` | `enemy` / `allyAll` / `self` | `1` 驱散敌方增益 / `-1` 净化己方负面 |
| `taunt` | `self` | `turns`：`1..10`；刷新自身嘲讽 |
| `counter` / `surviveLethal` | 仅限被动 `onBlock` / `onLethal` | 格挡反击 / 致命伤害锁血不灭 |

---

## 4. 关卡 Boss 覆写契约（`EncounterOverride`）

- 挑战/主线 Boss 战不再修改名册模板，而是在遭遇配置（`pet-challenges.json`、`quest-battles.json`）中为特定敌方槽位声明：
  - `isBossEncounter: true`（激活 Boss 克星 `targetIsBoss` 条件）；
  - `hpMultiplierBP` / `statMultipliersBP` 或显式 `overrideStats`（如 50000 BP = 5× 血量）；
  - 可选 `bossTraits`（如免疫控制、阶段被动等）。
- 玩家击败 Boss 后通过奖励/捕捉获得的同模板精灵一律回落到干净的标准模板数值。

---

## 5. 基准冒烟测试阵容（`RosterSmokeTests`）

下列为旧版名册兼容测试。当前普通沙盒和任务的技能按官方编号选择，布阵和存档按 UnitId 选择。实际预设、编号冲突、校准依据及复测步骤见[经典技能与回放](../battle/classic-skills-v1.md)。

- **标准 5v5（五王队 vs 经典混编队）**：
  - A 队（物攻阵 `P`）：`[1004 神盾阿瑞斯, 1005 龙炎, 1002 修尔, 1003 帝释天, 1001 诺亚]`
  - B 队（魔攻阵 `M`）：`[1007 哆啦梦梦, 1010 洛萨, 1009 星格, 1012 暗沙, 1006 爱心梦梦]`
  - `seed = 1` 固定确定性复算 100 次逐事件字段完全一致。
- **专项机制覆盖**：`9001 黄金圣龙`（重盾与 Boss 覆写剥离）、`9002 碎空终结者`（多段伤害与击杀跳过）、`1009 星格 / 1010 洛萨`（横排/纵列 + 削气）、`1001 诺亚`（`enemyRandom` 确定性选敌）、首批 Boss 克星（`targetIsBoss` 与 `maxTriggers` 边界校验）。
