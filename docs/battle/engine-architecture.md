# 战斗核心架构与工程边界 (`engine-architecture.md`)

> [!NOTE]
> 本文档聚焦 `Aoqi.Core` 纯战斗引擎、程序集依赖边界、xorshift32 RNG 约定与回放指纹规范。  
> 全项目模块地图与配置总表见 [system-map.md](../architecture/system-map.md)；战斗结算规则见 [rules.md](./rules.md)；官方战斗表现规范见 [visual-spec.md](./visual-spec.md)；存档与战斗桥接见 [save-and-progression.md](../progression/save-and-progression.md)。

---

## 1. 程序集与依赖边界

| 程序集 | 直接项目依赖 | 职责与禁区 |
|---|---|---|
| `Aoqi.Core` | 无（`noEngineReferences: true`） | 值对象、规则、状态、确定性随机流、事件；**严禁**引用 `UnityEngine`、JSON 库、文件系统、系统时间或静态可变状态 |
| `Aoqi.Data` | `Aoqi.Core` | DTO、严格 JSON 解析、存档/成长/培养快照/任务/收集/奖励/战斗桥接；不构造场景对象，公开签名不泄漏 JSON 类型 |
| `Aoqi.Runtime` | `Aoqi.Core`, `Aoqi.Data`, `UnityEngine.UI`, `Unity.TextMeshPro` | 场景流转、大世界、HUD/面板、战斗事件播放与外部素材加载（`ExternalAssetProvider` / `PetAssetCache`）；**绝不**重算战斗数值 |
| `Aoqi.Editor` | `Core`, `Data`, `Runtime`, `UI`, `TMP`（仅 Editor） | Prefab 工作流、预览场景与校验工具；玩家运行时不得依赖 Editor |
| `Aoqi.Tests.EditMode` | `Core`, `Data`, `TestRunner`, `NUnit`（仅 Editor） | 纯逻辑、数据、存档、养成、任务与收集单测；独立 Roslyn + MonoRunner 可秒跑 |

---

## 2. `Aoqi.Core` 类关系与生命周期

```text
BattleInput ── TeamSpec[2] / RuleSet / UnitCatalog / uint Seed
BattleEngine ── BattleState ── TeamState[2] ── UnitState[1..5]
             ├─ RoundScheduler（双方快照、失效标记、交替出手侧）
             ├─ EffectResolver ── TargetSelector / ConditionEvaluator / DamageCalculator
             ├─ BattleRng（独占 uint 状态与抽取次数）
             └─ EventWriter ── BattleEvent[] ── BattleResult
```

- `BattleEngine(BattleInput input)` 深拷贝并校验输入，不持有外部可变集合。
- `Start()` 仅可调用一次，发射 `BattleStarted`、英雄技激活与 `BattleStart` 被动；`Step()` 推进恰好一次行动并附带该行动触发的轮末与终局事件；`Run(input)` 串联至终局并返回不可变 `BattleResult`。
- `UnitState` 持有实例 ID、模板引用、逻辑格 `cell`、`hp`、`qi`、`shield` 与按固定键排序的状态表；仅 `Aoqi.Core` 可修改状态，事件载荷全为只读值对象。
- **RNG 确定性约定**：
  - 算法为 `xorshift32`（`seed == 0` 映射为 `0x6D2B79F5u`），每次抽取执行 `state ^= state << 13; state ^= state >> 17; state ^= state << 5; return (int)(state % 10000u)`（`seed = 1` 前三次为 `369, 4689, 5461`）。
  - 常规伤害按目标依次固定消耗 3 次 `[0, 9999]` 随机整数（命中 / 暴击 / 格挡）；仅 `enemyRandom` 在选敌时额外消耗 1 次；`enemyRow / enemyCol` 完全确定性，不消耗选人 RNG。
  - **严禁**依赖 `Dictionary` 遍历顺序、系统时间或表现层动画/音频触发消耗战斗 RNG。

---

## 3. 事件协议与回放指纹

- `BattleEvent` 公共头：`seq:long`（从 0 连续）、`round:int`、`action:int`、`kind:EventKind`、可空 `sourceId / targetId / skillKey / effectIndex` 与只读 `Payload`。
- **核心事件流**：
  1. `BattleStarted`（携带 `Opening`：版本、规则/名册指纹、`seed`、双方阵容与先手）→ `HeroSkillActivated` → `BattleStart` 被动。
  2. 每轮首发出 `RoundStarted`（携带 `RoundSnapshot`：`TeamA` / `TeamB` 本轮完整出手队列，可直接驱动顶部出手顺序 UI）→ `OnRoundStart` 被动与回合初 DOT/控制结算（`DotDamageResolved` / `ActionSkipped`）。
  3. 每次行动发出 `ActionStarted`（超杀先扣 `QiChanged`）→ 按效果数组依次执行：`HitRolled` → `ShieldChanged` → `DamageResolved` / `HealResolved` / `Revived` / `StatusSet` / `StatusBlocked` / `StatusDispelled` / `LethalPrevented` / `Died` → `PassiveTriggered` / 反击 → `StatusTicked` / `StatusExpired` → `ActionEnded`。
  4. 胜负分出或达回合上限发出唯一 `BattleEnded`（`Outcome`）。
- **回放与投影分离**：回放头保存原始输入、规则版本、名册 SHA-256 与规则指纹；`BattlePlaybackController` 仅顺序消费 `BattleEvent` 做视觉投影，快进/跳过仅跳过表现等待而不跳状态结算。
