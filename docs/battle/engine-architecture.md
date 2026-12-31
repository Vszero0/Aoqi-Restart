# 战斗核心架构与工程边界 (`engine-architecture.md`)

> [!NOTE]
> 本文档聚焦 `Aoqi.Core` 纯战斗引擎双引擎分工、程序集依赖边界、xorshift32 RNG 约定与回放指纹规范。  
> 全项目模块地图见 [system-map.md](../architecture/system-map.md)；现役培养与 V1 数值规则见 [精灵培养体系v1.md](../progression/精灵培养体系v1.md)；经典技能校准见 [classic-skills-v1.md](./classic-skills-v1.md)；旧版规则参照见 [rules.md](./rules.md)；官方演出规范见 [visual-spec.md](./visual-spec.md)；存档与战斗桥接见 [save-and-progression.md](../progression/save-and-progression.md)。

---

## 1. 程序集与依赖边界

| 程序集 | 直接项目依赖 | 职责与禁区 |
|---|---|---|
| `Aoqi.Core` | 无（`noEngineReferences: true`） | 值对象（25 属性 / 8 职业）、规则、状态、确定性随机流、事件；**严禁**引用 `UnityEngine`、JSON 库、文件系统、系统时间或静态可变状态 |
| `Aoqi.Data` | `Aoqi.Core` | DTO、严格 JSON 解析、培养 V1 目录与快照、挑战底座、纸片人/寻路/深度排序、存档/任务/收集/试用/奖励/战斗桥接；不构造场景对象，公开签名不泄漏 JSON 类型 |
| `Aoqi.Runtime` | `Aoqi.Core`, `Aoqi.Data`, `UnityEngine.UI`, `Unity.TextMeshPro` | 场景流转、大世界、HUD/面板、战斗事件播放与外部素材加载；**绝不**重算战斗数值 |
| `Aoqi.Editor` | `Core`, `Data`, `Runtime`, `UI`, `TMP`（仅 Editor） | Prefab 工作流、悬浮招牌烘焙、预览场景与校验工具；玩家运行时不得依赖 Editor |
| `Aoqi.Tests.EditMode` | `Core`, `Data`, `TestRunner`, `NUnit`（仅 Editor） | 25 套纯逻辑、数据、存档、培养 V1、挑战、纸片人与规则单测；跨平台 Roslyn + MonoRunner 秒跑 |

---

## 2. `Aoqi.Core` 双引擎分工与类关系

自培养体系 v1 实装后，`Aoqi.Core` 并存两套零 Unity 依赖的确定性战斗引擎，共享 `Models`（25 属性 / 8 职业）、`Rules`、`BattleEvents` 与 `BattleRng`：

### 2.1 现役默认主力：`BattleEngineV1`（规则版本 `CultivationV1`）
- **适用范围**：所有正式战斗、挑战系统（如修尔的考验 7 阵与 1v1 阿修试炼）、常规任务战、野外捕捉战、图鉴精灵试用（`PetTrial`）与自由沙盒。
- **核心类组成**：
  - `BattleEngineV1`：驱动 25×25 官方 625 格克制矩阵、10 大阵型多维加成、每宠先天六维隐藏概率、英雄入场光环与 `IPotentialV1` 36 潜能钩子（由 `BattleV1Bridge` + `ClassicSkillBook` 组装输入）。
  - `BattleContractsV1`：冻结后的不可变双方快照（`TeamV1` / 单位数值与技能契约）。
  - `BattleTechniquesV1` / `SkillEffectsV1` / `BattleEffectsV1`：经典精灵普攻与超杀选敌、多段/相邻后排/随机单体、状态来源与期限、首领克星限次计数与抗性/护盾/反击结算。
  - `BattleV1Compat`：将 V1 结算流适配为统一只读 `BattleEvent[]`（保留空槽、效果下标、每效果目标列表与潜能生效提示），无缝交由表现层 `BattlePlaybackController` + `BattleCastPlan` 消费。

### 2.2 兼容保留引擎：`BattleEngine`（规则版本 `ClassicBaseV2` / `CreateFiveKingsV1`）
- **适用范围**：仅保留给**序章脚本教学战**（`IntroVision` / `FirstBattleWin` / `SecondBattleLose` / `RematchAndGraduate`）与历史旧版本回放/`BattleRulesTests` 兼容。
- **类关系**：
  ```text
  BattleInput ── TeamSpec[2] / RuleSet / UnitCatalog / uint Seed
  BattleEngine ── BattleState ── TeamState[2] ── UnitState[1..5]
               ├─ RoundScheduler（双方快照、失效标记、交替出手侧）
               ├─ EffectResolver ── TargetSelector / ConditionEvaluator / DamageCalculator
               ├─ BattleRng（独占 uint 状态与抽取次数）
               └─ EventWriter ── BattleEvent[] ── BattleResult
  ```

---

## 3. RNG 确定性、事件协议与回放指纹

- **RNG 确定性约定**：
  - 算法为 `xorshift32`（`seed == 0` 映射为 `0x6D2B79F5u`），每次抽取执行 `state ^= state << 13; state ^= state >> 17; state ^= state << 5; return (int)(state % 10000u)`（`seed = 1` 前三次为 `369, 4689, 5461`）。
  - **严禁**依赖 `Dictionary` 遍历顺序、系统时间或表现层动画/音频/多段跳字拆伤消耗战斗 RNG。
- **统一只读事件流（`BattleEvent`）**：
  - 公共头：`seq:long`（从 0 连续）、`round:int`、`action:int`、`kind:EventKind`、可空 `sourceId / targetId / skillKey / effectIndex` 与只读 `Payload`。
  - 生命周期：`BattleStarted`（`Opening`：版本、指纹、`seed`、阵容、先手）→ `HeroSkillActivated` / `BattleStart` → 轮次循环（`RoundStarted` 含 `RoundSnapshot` 驱动出手序 → `ActionStarted` → 命中/护盾/伤害/治疗/状态/死亡/潜能/反击 → `ActionEnded`）→ 唯一 `BattleEnded`。
- **回放与投影分离**：回放头保存原始输入、规则版本与数据 SHA-256 指纹（V1 来自 `cultivation-v1/manifest-v1.json`）；`BattlePlaybackController` 与 `BattleCastPlan` 仅顺序消费 `BattleEvent` 做视觉投影，重播/跳过绝不重复落档或发奖。
