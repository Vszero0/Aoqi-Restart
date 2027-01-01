# 挑战系统与小游戏架构与实装契约 (`challenge-system.md`)

> **文档状态**：现役架构契约（首条五王线 **小不/不死星 → 阿修 → 修尔** 已端到端实装并通过 `ChallengeAndGodElementTests` 验收）  
> **对应资产总控台专页**：`LocalAssets/asset_hub/challenge_hub.html`（由 `.agents/skills/aoqi-asset-pipeline/scripts/build_challenge_hub.py` 与 `build_asset_hub.py` 自动生成）。  
> **关联总纲**：[project-vision.md](../architecture/project-vision.md) · [system-map.md](../architecture/system-map.md) · [kingroad-page1.md](./kingroad-page1.md)

---

## 1. 官方 Flash 资源与敌方阵容调研结论

从官方 Flash 端（`https://aoqi.100bt.com/play/`）定向拉取 **五王挑战、王者之路、经典精灵与爬塔、官方 BOSS 公共底层、经典小游戏** 共 **203 个 SWF**（含 189 个挑战/小游戏包 + 14 个王者之路，总计 ~41 MB），并批量反编译 80+ 个逻辑 SWF 与 `config_config.swf`，核实以下核心事实：

### A. 客户端直出的官方 9 宫格敌方阵容（零猜阵）

| 来源模块 | 官方文件 | 提取数量 | 内容亮点 |
|---|---|---:|---|
| **修尔的考验（已实装）** | `interactext/xiuertest/xiuertest.swf` (`XiuErTestConfig.as`) | **7 套** | 7 大阵型纯 5v5 经典全明星队（圣骑队 / 凤凰星辰队 / **初代五王全员阵** / **梦之队** / 神兵队 / **星神队** / 满阶队），含精确阵型 ID、站位 1–9、官方宠 ID（含神草 `#1243 泰坦撒古特`）与等级 |
| **诺亚超进化** | `interactext/nuoyasuper/nuoyasuper.swf` (`NuoYaSuperConfig.as`) | **4 套** | 激发之试 4 阵（小五王 Lv80 → 初代五王 Lv100 → 圣骑+神诺亚 → 终极双诺亚阵）+ 正义之试 3 Boss + 突破之试 350 万血大 BOSS |
| **时空圣龙 (#1100)** | `newact20150731/shikongdragon/shikongdragon.swf` (`SKDConfig.as`) | **7 套** | 第 1 大关 3 套纯经典无神属阵、第 2 大关 3 套 6 宠进阶阵、第 3 大关 250 万血单体大 BOSS |
| **经典主题守卫队** | `ui_core/config_config.swf` (`bconfig::farmguard`) | **8 套** | Lv.50–100 纯经典 5v5 主题队（西瓜/九宫/苹果/梦之队/奥运宝贝/天地无双/伊莫/守护星） |
| **小炎进化龙炎** | `interactext/xiaoyanevolve/xiaoyanevolve.swf` (`Evolve*Config.as`) | **2 套** | 官方自带 **忍者神喵 BOSS 克星队** 推荐破阵样板 |
| **王者之路 (3 页 21 关)** | `kingroadnew/kingroadnewservice.swf` (`KingRoadNewConf.as`) | **21 关** | 全 21 位守关者定义、`FORMATION_DESC` 官方破阵提示、推荐阵与精魄换蛋表（详见 [kingroad-page1.md](./kingroad-page1.md)） |
| **官方通用单 BOSS** | `interactext/fightonebosscommon/fightonebosscommon.swf` | **8 套** | 追魂喵 / 拳阿瑞 / 白虎 / 神兵 / 龙舟 / 魔瞳的血量、轮次与伤害里程碑 |
| **勇者之塔 (2017 参考)** | `warriortowernew/warriortowernewservice.swf` | **30+ 套** | 爬塔敌阵与被动词条（仅作架构参考，不混入超神后期数值） |

### B. 「末关大 BOSS 形态 + BOSS 克星」单机化口径
- 初代五王（`70496/70512/70714/70739/71013`）、黄金圣龙（`70551`）与碎空终结者（`70470/70471`）的**独立大 BOSS 动作与专属特效**已在 CDN 实证存活。
- 单机版保留 `70xxx` 巨型 BOSS 视觉排面与多轮累计血条，但**去除强绑氪金克星硬锁**：BOSS 克星精灵提供 **+30%–50% 对 BOSS 软增伤/减伤便利**，普通满配克制队同样可通过策略通关。

### C. 经典小游戏储备与单机产出口径（11 款 `game/*` 原包已落库，按需随挑战线接入）
- **地图常驻 GameKing**：`eb2` 果宝爱吃豆（风铃路口）、`gamellk` 精灵连连看（精灵中心）、`matchthree` 精灵密码（道具店）等 12 款。
- **挑战内嵌小游戏**：**小不/不死星小游戏（已实装）**、小炎 8×6 碎片网格、阿瑞接果子、帝释天力量智慧试炼、梦之队 5 合 1、梦想三重塔等。
- **单机小游戏三类产出口径**（均去每日次数锁与 CD，允许无限次游玩）：
  1. **A 类 · 挑战附属小游戏**（如不死星试炼、小炎碎片等）：主流程还原原版一次性里程碑大奖（拿宠/进化/解封技能）；**毕业/满胜后无限重温发轻量保底复玩奖**（基准约 `大经验果×1 + 金币 100–150` / 局，不死星试炼实装为 `大经验果×1 + 金币 150`），保持正反馈且不架空野外战斗与专项资源小游戏。
  2. **B 类 · 专项资源小游戏**（赚金币、经验狂爆等）：按局内得分阶梯产出金币或经验果，与打野形成互补。
  3. **C 类 · 纯休闲 GameKing**：怀旧娱乐 + 最高分纪录 + 轻量分数段金币/果实奖励。

---

## 2. 现役双层架构（已落地）

坚持**「底层通用挑战服务 + 通用战前准备 + 表现层 1:1 定制外壳」**，新增挑战严禁另造平行状态服务或重复写战前选阵界面：

### 2.1 纯逻辑底层底座（`Aoqi.Data` — 零 Unity 依赖，可跑 EditMode 单测）
- **数据模型**：[ChallengeCoreModels.cs](../../Assets/_Project/Scripts/Data/ChallengeCoreModels.cs)
  - 统一节点枚举 `ChallengeNodeKind`：`TrialDuel`、`FormationBreak`、`GiantBoss`、`ClaimPet`、`EvolvePet`
  - 链式配置模型：`FiveKingChainConfig`、`TrialDuelNodeDef`、`XiuErTestConfigDef`、`FormationTrialStageDef`、`ChallengeUnitSlotDef`（支持精确 `Slot` / `FlashPos`、`IsBoss`、`BossHpMultiplierBP`）
  - 配置文件统一放在 `Assets/_Project/Configs/challenges/*.json`（现役首包：`challenges/xiuer-chain.json`；旧占位 `pet-challenges.json` 已清空不再使用）。
- **核心服务**：[ChallengeCoreService.cs](../../Assets/_Project/Scripts/Data/ChallengeCoreService.cs)
  - 全部进度安全持久化在 `PlayerSaveProfile.ClearedChallengeIds`、`ClaimedRewardFlags` 与 `ExtData` 中，不破坏旧存档兼容。
  - 覆盖：前置持有校验（如 `HasOwnedBusixing`）、漫画剧情记录、小游戏里程碑奖励结算（`LittleStrongWinReward`）、领宠、多阵破阵计数、敌方官方阵型战力实时换算（`ComputeEnemyFormationPower`）与**无损保留培养数据的挑战进化**（`TryEvolveAxiuToXiuEr`，保留等级/天赋/星神/潜能）。
- **统一战斗桥接**：通过 `BattleSaveBridge` / `BattleV1Bridge` 直接跑进现役 `BattleEngineV1`（支持 25×25 神属克制矩阵与精确 9 宫格敌方站位）。

### 2.2 共享战前准备与表现层（`Aoqi.Runtime`）
- **通用战前准备模态框**：`PreBattlePrepModal` + `PreBattleLoadoutService` + `TacticsDockMenu`（`Assets/_Project/Scripts/Runtime/UI/`）——集中处理敌方 9 宫格阵型预览、阵型切换（含阵型匹配要求提示）、快捷换宠与一键开战；后续所有新挑战与王者之路破阵战斗统一复用此模块。
- **表现层 1:1 定制外壳**：`Assets/_Project/Scripts/Runtime/Challenge/`（继承官方 1:1 面板基类 `FiveKingPanel`，坐标由对应 `*-1to1-layout.json` 驱动，素材存于 `ExternalData/packs/base/ui/{challenges,minigames}/`）：
  - `LittleStrongMinigameController.cs` + `littlestrong-1to1-layout.json`
  - `AxiuGetPanelController.cs` + `axiuget-1to1-layout.json`
  - `XiuErTestPanelController.cs` + `xiuertest-1to1-layout.json`
- **回归单测**：[ChallengeAndGodElementTests.cs](../../Assets/_Project/Tests/EditMode/ChallengeAndGodElementTests.cs)（9 项单测，覆盖双向前置传送门、小不 5 胜里程碑、阿修获取流程、25×25 神属矩阵、修尔 7 阵 + 1v1 试用战 V1 实跑、无损保留培养进化）。

---

## 3. 已实装闭环与后续推进路线

### 已实装（端到端验收通过）
1. **星树禁地 · 小不 / 不死星小游戏线**（地图 `xingshenjiejindi`，自 `stargod_hall` 连通）：
   - `LittleStrongMinigameController` 原味复刻 5 胜里程碑：1 胜大经验果×1、2 胜大经验果×2、**3 胜获 Lv.10 小不 (`598`，30 级进化不死星 `599`)**、4 胜大经验果×2 + 金币 100、**5 胜解封星力技能进化为星·不死星 (`600`)**。
2. **五王圣殿 → 阿修塔 · 阿修获取 → 修尔进化闭环**（地图 `wuwangsquare` ↔ `axiutower`，自 `aoqi_square` 双向连通）：
   - **前置获得 (`AxiuGetPanelController`)**：校验持有不死星系 → 官方漫画剧情 + 1v1 试用阿修 vs 星·不死星试炼战 → 领取小五王 **阿修 (`511`)**。
   - **进化挑战 (`XiuErTestPanelController`)**：1:1 复刻「修尔的考验」7 大官方硬编码 5v5 全明星阵（按官方阵型挑战，通 4 阵以上获「修尔之心」，含首只初代神草宠 **`1243 泰坦撒古特`**）→ 将 **阿修 (`511`)** 无损进化为大五王 **修尔 (`1002` / official `512`)**。
   - 同步按「挑战驱动查漏补缺」原则，将上述敌阵涉及的 26 只经典精灵与神草泰坦撒古特完整接入名册（120 → **146 宠**）、`cultivation-v1` 与外部表现包。

### 后续排期
1. **王者之路第一页接入 `ChallengeCore` + `PreBattlePrepModal`**：补齐 5 只守关宠打包与 `kingroad-stages.json`，打通普通 7 关破阵与精魄换蛋。
2. **其余四王获取 → 进化线**：依托既有 `ChallengeCore` 逐条复刻诺亚、帝释天、龙炎、神盾阿瑞斯原版挑战，并按缺口定向补宠与补图。
3. **进阶 · 70xxx 巨型 BOSS 与经典小游戏**：实现 `GiantBoss` 多轮累计血条结算（黄金圣龙 / 诺亚超进化）与通用 `IMinigameRunner` 接入高人气 GameKing 玩法。
