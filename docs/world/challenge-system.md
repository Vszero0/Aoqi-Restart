# 挑战系统与小游戏调研与底层架构草案 (`challenge-system.md`)

> 对应资产总控台专页：`LocalAssets/asset_hub/challenge_hub.html`（由 `.agents/skills/aoqi-asset-pipeline/scripts/build_challenge_hub.py` 与 `build_asset_hub.py` 自动生成）。

---

## 1. 官方 Flash 资源与敌方阵容调研结论

本轮从官方 Flash 端（`https://aoqi.100bt.com/play/`）定向拉取 **五王挑战、王者之路、经典精灵与爬塔、官方 BOSS 公共底层、经典小游戏** 共 **203 个 SWF**（含 189 个新拉 + 14 个王者之路，总计 ~41 MB），并批量反编译 80+ 个逻辑 SWF 与 `config_config.swf`，核实以下核心事实：

### A. 哪些官方敌方阵容直接存在于客户端（零猜阵）
百田大部分早期战斗敌阵放在服务端，但仍有**多组经典挑战与系统把完整 9 宫格敌阵硬编码在客户端 AS3/XML 中**，可直接作为首批试跑与中后期模板：

| 来源模块 | 官方文件 | 提取数量 | 内容亮点 |
|---|---|---:|---|
| **修尔的考验** | `interactext/xiuertest/xiuertest.swf` (`XiuErTestConfig.as`) | **7 套** | 7 大阵型纯 5v5 经典全明星队（圣骑队 / 凤凰星辰队 / **初代五王全员阵** / **梦之队** / 神兵队 / **星神队** / 满阶队），含精确阵型 ID、站位 1–9、官方宠 ID 与等级 |
| **诺亚超进化** | `interactext/nuoyasuper/nuoyasuper.swf` (`NuoYaSuperConfig.as`) | **4 套** | 激发之试 4 阵（小五王 Lv80 → 初代五王 Lv100 → 圣骑+神诺亚 → 终极双诺亚阵）+ 正义之试 3 Boss（梦魔/影王/暗影大帝）+ 突破之试 350 万血大 BOSS |
| **时空圣龙 (#1100)** | `newact20150731/shikongdragon/shikongdragon.swf` (`SKDConfig.as`) | **7 套** | 第 1 大关 3 套纯经典无神属阵（五王阵 / 梦之队阵 / 五皇阵）、第 2 大关 3 套 6 宠进阶阵、第 3 大关 250 万血单体大 BOSS |
| **经典主题守卫队** | `ui_core/config_config.swf` (`bconfig::farmguard`) | **8 套** | Lv.50–100 纯经典 5v5 主题队（西瓜小分队 / 九宫精灵队 / 苹果小分队 / 精灵梦之队 / 奥运宝贝队 / 天地无双队 / 伊莫家族队 / 守护星之队） |
| **小炎进化龙炎** | `interactext/xiaoyanevolve/xiaoyanevolve.swf` (`Evolve*Config.as`) | **2 套** | 官方客户端自带 **忍者神喵 BOSS 克星队** 推荐破阵样板（含 100 级完整属性/星神/学习力说明） |
| **王者之路 (3页21关)** | `kingroadnew/kingroadnewservice.swf` (`KingRoadNewConf.as`) | **21 关** | 全 21 位守关者定义、`FORMATION_DESC` 官方破阵策略提示（点名火箭鸡/电刺小子/十六/武月天等护卫）、21 套官方推荐过关阵 `RECOMMEND_FORMATION` 与精魄换蛋表 |
| **官方通用单 BOSS** | `interactext/fightonebosscommon/fightonebosscommon.swf` (内嵌 XML) | **8 套** | 追魂喵 (125万)、拳阿瑞 (125万)、白虎 (600万)、海/炽/翼神兵 (200万–400万)、龙舟 BOSS (80万)、魔瞳 (360万) 的血量、轮次与伤害里程碑 |
| **勇者之塔 (2017 参考)** | `warriortowernew/warriortowernewservice.swf` (`WT170616Config.as`) | **30+ 套** | 2017 神属版本爬塔敌阵与被动词条（仅作架构与机制参考，不混入经典期） |

### B. 关于「末关大 BOSS 形态 + BOSS 克星」的官方实证与单机化方案
- **官方实证**：初代五王（`70496` 诺亚、`70512` 修尔、`70714` 帝释天、`70739` 龙炎、`71013` 神盾阿瑞斯）、黄金圣龙（`70551`）与碎空终结者（`70470/70471`）的**独立大 BOSS 战斗动作与专属特效仍在官方 CDN 完整存活**；同时官方 AS3 明确把关卡分为 `NormalFightPanel`（5v5 破阵）和 `BossPanel` / `fightonebosscommon`（单体大血条累计伤害 + BOSS 克星团队推荐，如王者之路第 14/21 关、小炎四炼、诺亚超进化突破之试）。
- **单机化建议（底盘双模式支持，去除氪金与强绑门槛）**：
  1. **保留 70xxx 巨型 BOSS 视觉排面**：单体大 BOSS 战允许使用 `70xxx` 大尺寸专属动作/超杀，带多轮次累计血条进度。
  2. **去强绑 BOSS 克星**：BOSS 克星精灵（项目 120 宠已收 13 只）提供 **+30%~50% 对 BOSS 增伤或减伤便利**，但不再设「无克星必刮痧/必被秒」的硬锁，让普通满配克制队同样可通过策略通关。
  3. **支持纯 5v5 破阵挑战与混合挑战并存**：像「修尔的考验 7 阵」「王者之路第 1 页」天生就是纯 5v5 破阵，优先跑通最丝滑。

### C. 经典小游戏全量盘点（全部 `game/*` 11 款原包已落库）
- **地图常驻 GameKing（`config_config.swf::<gameking>` + `game/gameservice.swf`）**：`eb2` 果宝爱吃豆（风铃路口）、`gamellk` 精灵连连看（精灵中心）、`matchthree` 精灵密码（道具店）、`fightinggame` 绝绝闯天关（冰雪方舟）、`pickstar` 摘星高手（星神界）、`flyjielun` 飞天杰伦（竞技场）、`skateboard` 极限滑板、`hurdle` 飞人跨栏、`skyflyer` 冲上云霄、`hitbrick` 打砖块、`zuma` 祖玛、`kongfupenguin` 功夫企鹅。前 3 款所挂场景**已在当前主城/野外开放**！
- **精灵挑战内嵌小游戏**：小炎 8×6 碎片网格 (`getxiaoyan_game_res`)、阿瑞接果子 (`aruigame_res`)、帝释天力量智慧试炼 (`getdishitian/panel/gamepanel_res`)、梦之队 5 合 1 趣味玩法（猜拳/采集发明/点金棒/暗黑塔罗牌）、梦想三重塔 (`tripletower_game`)、精灵五合一模板 (`spiraling_*`：找不同/猜杯子/射球)。
- **经典日常与游乐中心**：`catchfish` 捕鱼高手、`earncoins` 赚金币大富翁、`xiaonuocollectgold` 小诺聚金盆、`expcrazybomb` 经验狂轰炸、`aircraftwar` 打飞机、`game2048` 2048、`tendropsgame` 十滴水、`snooke` 桌球。

---

## 2. 表现层定制 + 底层通用的双层架构

官方本身在 `shikongdragon` (`ActivityFightPanelBase`)、`goldendragonevolu` (`GDEFightPanelBase`)、`kingroadnew` (`ChallengeBasePanel`) 与 `fightonebosscommon` 中都演化出了**「底盘统一、外壳按宠定制」**的结构，我们的单机架构直接吸收其精华：

### 底层通用挑战引擎（`Aoqi.Data` + `Aoqi.Runtime.Challenge`）
1. **统一配置契约 `ChallengeTopicDef` (`Assets/_Project/Configs/challenges/*.json`)**：
   - `challengeId`、`category`（`five_kings` / `king_road` / `classic_pet` / `tower` / `minigame`）、`presentationMode`（`layout_driven` | `custom_presenter`）、`reward`（获宠/发蛋/进化）、`blessings[]`（如五王羁绊增伤）。
   - `nodes[]`（支持线性或前置依赖 DAG），统一 5 种节点类型：
     - `FormationBreak`：标准 5v5 九宫格破阵（带 `enemyFormation`、`strategyTip`、`ruleModifiers[]`）
     - `GiantBoss`：单体大 BOSS 累计伤害战（带 `bossFaceId`、`maxHp`、`attemptsPerRound`、`bossBusterBonusPct`）
     - `Minigame`：内嵌/独立小游戏节点（带 `minigameId`、`targetScore`）
     - `CollectGate`：道具/能量/前置精灵收集门槛（如 20 级小梦、100 正义能量）
     - `EvolutionClaim`：终极进化或领取精灵/精灵蛋结算
2. **纯逻辑进度服务 `ChallengeProgressService`（位于 `Aoqi.Data`，零 Unity 依赖，可跑 EditMode Mono 单测）**：
   - 持久化挂载于 `PlayerSaveProfile`：记录各节点通关态、大 BOSS 当前剩余血量与已用次数、收集/能量计数、祝福叠层与首通领奖标记。
3. **统一战斗与小游戏桥接**：
   - `ChallengeBattleBridge`：统一将 `FormationBreak` / `GiantBoss` 节点组装为 `BattleTransitionRequest` 拉起 `BattleSandbox.unity`，战后读取胜负、存活数、回合数与对 BOSS 累计伤害回写 `ChallengeProgressService`。
   - `IMinigameRunner`：所有独立或内嵌小游戏统一返回 `MinigameResult(Cleared, Score, RewardItems)`，无需为每个挑战重写存档与发奖代码。

### 表现层可插拔定制面板（`Aoqi.Runtime.Challenge.Views`）
- **80% 常规精灵挑战 → 数据驱动 1:1 定制外壳**：升级现有 `PetChallengePanelController`（三层 `01_Frame_Static` / `02_Core_Classic` / `03_Modern_Optional`），仅需导出该精灵的官方 Flash 面板背景 + 关卡节点按钮 PNG 并填 `layout.json` 坐标，即可在保留 100% 专属原版视觉的同时复用全部战前敌阵预览、调阵跳转、BOSS 血条与结算流程。
- **20% 旗舰大挑战 → 薄型专属 Presenter**：王者之路 3 页大地图、诺亚超进化 5 试炼、帝释天 帝/释/天/终 4 子面板、小炎 4 炼等，各写薄型定制视图脚本驱动其专属动效与子页切换，全部状态与战斗仍走同一套底层服务。

---

## 3. 首批落地路线与最小闭环（2026-12-31 定稿）

> **时代边界与实施原则**：项目边界已确认放宽至 **经典基础属性 + 初代五大神属性（神草/神水/神火/神暗/神光）+ 英雄 + 召唤师（止步于 2016 超神/神职之前）**；独立经典小游戏暂缓。挑战系统坚持 **「先原版 1:1 复刻官方挑战，再按缺口查漏补缺实装精灵/机制」**。

1. **首个端到端闭环 · 小五王获取 → 进化大五王（`阿修 #511 → 修尔 #512`）**：
   - **前置获得**：1:1 复刻 `interactext/axiuget`（漫画剧情 + 1v1 试用阿修 vs 星·不死星试炼战 + 领取小五王 **阿修 `#511`**）。
   - **进化挑战**：1:1 复刻 `interactext/xiuertest`（**修尔的考验** 7 大官方硬编码 5v5 经典全明星阵，涵盖神草 `#1243 泰坦撒古特` → 获得修尔之心 → 将 **阿修 `#511`** 无损进化为大五王 **修尔 `#512`**）。
   - **复用底座**：同步建立 `Aoqi.Data` 通用 `ChallengeCore`（支持 `TrialDuel` / `FormationBreak` / `GiantBoss` / 领宠 / 进化）与精确 9 宫格敌方站位能力。
2. **后续扩展 · 其余四王获取进化、王者之路 21 关（含神属阶段）与五王超进化/神属**：依托已建成的通用挑战底座 + 25 属性克制矩阵，逐批原版复刻并按需补宠。
3. **进阶 · 70xxx 巨型 BOSS + BOSS 克星与经典小游戏**：待五王核心获取线跑顺后，再接入多轮累计血条大 BOSS（黄金圣龙 / 诺亚超进化）及 `IMinigameRunner` 独立小游戏。
