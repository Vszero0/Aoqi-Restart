# 精灵名册与数据校验契约 (`roster-contract.md`)

> 本文档定义 `Aoqi.Data` 中精灵名册的**三层合并机制**、`CatalogReader` 严格校验契约与技能效果原语表。  
> 基础 15 宠核心数据文件仍保留在 `docs/design/mvp-roster.json`（供运行时/测试/脚本直读兼容）。

---

## 1. 三层名册合并架构

`GameFlowManager.LoadProjectCatalog()` 按以下顺序加载并合并名册（同 `id` 后者覆盖前者）：

1. **`docs/design/mvp-roster.json`** — 15 只初代五王时代核心精灵与经典 Boss：
   - 初代五王（`1001–1005`）：诺亚、修尔、帝释天、神盾阿瑞斯、龙炎
   - 梦之队铁三角（`1006–1008`）：爱心梦梦、哆啦梦梦、热血梦梦
   - 经典机制代表（`1009–1013`）：星格、洛萨、千鸟丸、暗沙、武月天
   - 经典 Boss（`9001–9002`）：黄金圣龙、碎空终结者
2. **`Assets/_Project/Configs/world-roster-overlay.json`** — 御三家初始形态、序章切磋宠与大世界野外基础形态（`1, 4, 7, 10, 25, 28, 34, 53, 56, 119, 137` 等）。
3. **`Assets/_Project/Configs/evolution-roster-overlay.json`** — 对应进化形态叠加层（`2, 3, 5, 6, 8, 9, 11, 12, 26, 27, 29, 30, 120, 121, 138, 139` 等）。
4. **`ExternalData/packs/base/data/roster.json`**（可选）— 外部表现包/Mod 叠加层。

> 每条名册记录均通过 `officialPetId` 与百田官方资源 ID 一一映射（并同步记录在本地 `LocalAssets/id-map.json`）；新增精灵时的全仓同步清单见 `.agents/skills/aoqi-pet-battle-content/SKILL.md`。

---

## 2. `CatalogReader` 严格校验契约（`Aoqi.Data`）

`CatalogReader.Parse(string json)` / `CatalogReader.Merge(...)` 使用 `Newtonsoft.Json` 严格反序列化：
- 拒绝未知字段、重复键、空根与非法类型（禁止字符串/小数隐式转整数）。
- `id` 为唯一正整数；`officialPetId` 为可空正整数。
- `element`、`role` 必须与 [rules.md](../battle/rules.md) 中文枚举逐字匹配。
- `baseStats` 必须且仅含 8 个正整数键（`1..100000`）：`hp, pAtk, mAtk, pDef, mDef, sAtk, sDef, speed`。
- `normalSkill`、`superSkill` 含非空 `name`、可选 `loreDescription` 及有序 `effects`（1–8 项）。
- `passive` 支持按 `PassiveHook`（`battleStart` / `onRoundStart` / `onKill` / `onDamaged` 等）挂载；`heroSkill`（可选）定义阵营英雄技所需阵营、最少人数与光环技能。

---

## 3. 核心效果原语速查

每项效果均包含 `type` 与 `target`，`condition` 缺省为 `always`（`onHit` 仅允许用于同技能 `damage` 之后）。

| `type` | 常用 `target` | 参数与语义 |
| :--- | :--- | :--- |
| `damage` | `enemy` / `enemyRandom` / `enemyRow` / `enemyCol` | `channel`：`physical` / `magic` / `super`；`powerBP`：`1..30000`；多目标按选择器序逐个独立抽取命中/暴击/格挡 |
| `heal` | `allyLow` / `allyAll` / `self` | `stat`：`mAtk` / `sAtk`；`powerBP`：`1..30000`；按职业治疗系数结算 |
| `modifyQi` | `self` / `allyLow` / `enemy` / `enemyRow` | `amount`：`-100..100` 非零整数（气势点） |
| `shield` | `self` / `allyLow` | `powerBP`：`1..10000`；盾值取 `max(旧盾, max(1, scale(最大生命, powerBP)))` |
| `revive` | `allyDead` | `powerBP`：`1..10000`；原格恢复指定比例最大生命，气势归 0，不重放 `battleStart` |
| `addBuff` | `self` / `allyAll` / `enemy` | `stat`（八维/四维概率/减伤/异常/控制/免疫）；`amountBP`；`turns`：`1..10` |
| `taunt` | `self` | `turns`：`1..10`；刷新自身嘲讽 |

---

## 4. 基准冒烟测试阵容（`RosterSmokeTests`）

- **标准 5v5（五王队 vs 经典混编队）**：
  - A 队（物攻阵 `P`）：`[1004 神盾阿瑞斯, 1005 龙炎, 1002 修尔, 1003 帝释天, 1001 诺亚]`
  - B 队（魔攻阵 `M`）：`[1007 哆啦梦梦, 1010 洛萨, 1009 星格, 1012 暗沙, 1006 爱心梦梦]`
  - `seed = 1` 固定确定性复算 100 次逐事件字段完全一致。
- **专项机制覆盖**：`9001 黄金圣龙`（单边队列耗尽与重盾）、`9002 碎空终结者`（多段伤害与击杀跳过）、`1009 星格 / 1010 洛萨`（横排/纵列 + 削气）、`1001 诺亚`（`enemyRandom` 确定性选敌）。
