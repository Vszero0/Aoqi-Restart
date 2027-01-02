# 挑战系统与小游戏实装契约

> 本文记录初代五王全员线（阿修/修尔、阿瑞/神盾·神拳阿瑞斯、小天/帝释天、小炎/龙炎、小诺/诺亚）与小不/不死星的现役行为。下方资源调研与后续规划单独标注。
>
> 制作或验收时，Codex 与 Antigravity 共用 [aoqi-challenge-minigame](../../.agents/skills/aoqi-challenge-minigame/SKILL.md)。本页维护当前规则，Skill 维护取证、开发和验收流程。
>
> **对应资产总控台专页**：`LocalAssets/asset_hub/challenge_hub.html`（由 `.agents/skills/aoqi-asset-pipeline/scripts/build_challenge_hub.py` 与 `build_asset_hub.py` 自动生成）。  
> **关联总纲**：[project-vision.md](../architecture/project-vision.md) · [system-map.md](../architecture/system-map.md) · [kingroad-page1.md](./kingroad-page1.md)

---

## 1. 历史调研与设计储备

以下数量来自当时盘点，不能据此判断当前本地包是否完整。当时从官方 Flash 端（`https://aoqi.100bt.com/play/`）定向拉取 **五王挑战、王者之路、经典精灵与爬塔、官方 BOSS 公共底层、经典小游戏** 共 **203 个 SWF**（含 189 个挑战/小游戏包 + 14 个王者之路，总计 ~41 MB），并批量反编译 80+ 个逻辑 SWF 与 `config_config.swf`，核实以下核心事实：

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

### B. 末关大 BOSS 与克星的设计储备
- 初代五王（`70496/70512/70714/70739/71013`）、黄金圣龙（`70551`）与碎空终结者（`70470/70471`）的**独立大 BOSS 动作与专属特效**已在 CDN 实证存活。
- 原设想保留 `70xxx` 巨型外观与跨局累计血条，取消强制付费克星，普通队也可通关。曾讨论的 30%–50% 克星增减伤仅作候选，尚无通用结算契约。接入具体活动时重新取证与实测。

### C. 经典小游戏储备与单机产出口径（11 款 `game/*` 原包已落库，按需随挑战线接入）
- **地图常驻 GameKing**：`eb2` 果宝爱吃豆（风铃路口）、`gamellk` 精灵连连看（精灵中心）、`matchthree` 精灵密码（道具店）等 12 款。
- **挑战内嵌小游戏**：**小不/不死星小游戏（已实装）**、小炎 8×6 碎片网格、阿瑞接果子、帝释天力量智慧试炼、梦之队 5 合 1、梦想三重塔等。
- **单机小游戏三类产出设计**（均去每日次数锁与 CD，允许无限次游玩）：
  1. **A 类 · 挑战附属小游戏**（如不死星试炼、小炎碎片等）：主流程还原原版一次性里程碑大奖（拿宠/进化/解封技能）；**毕业/满胜后无限重温发轻量保底复玩奖**（基准约 `大经验果×1 + 金币 100–150` / 局，不死星试炼实装为 `大经验果×1 + 金币 150`），保持正反馈且不架空野外战斗与专项资源小游戏。
  2. **B 类 · 专项资源小游戏**（赚金币、经验狂爆等）：按局内得分阶梯产出金币或经验果，与打野形成互补。
  3. **C 类 · 纯休闲 GameKing**：怀旧娱乐 + 最高分纪录 + 轻量分数段金币/果实奖励。

---

## 2. 现役分工与入口

| 层次 | 代码与职责 |
|---|---|
| 活动入口 | [WorldLoopHost](../../Assets/_Project/Scripts/Runtime/UI/WorldLoopHost.cs) 绑定地图热区、阿修与修尔互跳、不死星引导和战后路由。地图连通见 [world-maps.json](../../Assets/_Project/Configs/world-maps.json) |
| 面板 | [FiveKingPanel 与阿修](../../Assets/_Project/Scripts/Runtime/Challenge/AxiuGetPanelController.cs)、[小不](../../Assets/_Project/Scripts/Runtime/Challenge/LittleStrongMinigameController.cs)、[阿瑞获得](../../Assets/_Project/Scripts/Runtime/Challenge/AruiPrevolveMinigameController.cs)、[阿瑞进化](../../Assets/_Project/Scripts/Runtime/Challenge/LifeKingPanelController.cs)、[小天获得](../../Assets/_Project/Scripts/Runtime/Challenge/GetFiveKingsMinigameController.cs)、[帝释天进化与强化](../../Assets/_Project/Scripts/Runtime/Challenge/GetDiShiTianPanelController.cs)、[小炎获得](../../Assets/_Project/Scripts/Runtime/Challenge/GetXiaoYanMinigameController.cs)、[龙炎进化](../../Assets/_Project/Scripts/Runtime/Challenge/XiaoYanEvolvePanelController.cs)、[小诺获得](../../Assets/_Project/Scripts/Runtime/Challenge/XiaoNuoGetPanelController.cs)、[诺亚极限试炼](../../Assets/_Project/Scripts/Runtime/Challenge/NuoyaTrainingPanelController.cs)、[修尔](../../Assets/_Project/Scripts/Runtime/Challenge/XiuErTestPanelController.cs) 处理交互与显示。布局 `*-1to1-layout.json` 位于 `Assets/_Project/Configs/`，从外部包 `ui/minigames/`、`ui/challenges/` 读图 |
| 规则与存档 | [模型](../../Assets/_Project/Scripts/Data/ChallengeCoreModels.cs)、[ChallengeCoreService](../../Assets/_Project/Scripts/Data/ChallengeCoreService.cs) 和 [xiuer-chain.json](../../Assets/_Project/Configs/challenges/xiuer-chain.json) 管理资格、发奖和挑战进化。小游戏里程碑在服务中定义。节点写 `ClearedChallengeIds`，一次性领取与进化写 `ClaimedRewardFlags`，参见[存档契约](../progression/save-and-progression.md) |
| 战斗 | 修尔经 `GameFlowManager.CreateBattleRequestFromSave` 进入现役桥接与 `BattleEngineV1`。Runtime 显示结果，战斗数值由引擎结算。通用 [PreBattlePrepModal](../../Assets/_Project/Scripts/Runtime/UI/PreBattlePrepModal.cs) 与 `PreBattleLoadoutService` 提供海报、场地等战前装扮设置。修尔使用自己的布阵页 |

下表地图以 `maps/fx/<地图 ID>/plate.png` 为底图，`WorldMapController` 按 `manifest.json` 在 25 fps 宿主时间轴播放。旧版 `maps/<地图 ID>.png` 已含入口首帧，不能叠放。用 `audit_world_scenes.py` 核对入口帧数和宝箱状态边界。

| 地图 | 动画与交互 |
|---|---|
| 星树禁地 | `littlestrong.SceneItem` 共 32 帧，原片自带「不死星获得」标题，保留单层文字和透明热区。本地缺独立空底图，旧入口下方用同场景小游戏背景和邻近星空补底。 |
| 阿修塔 | `mcChaXiuer` 的 11 帧位移和 15 帧闪光合为 165 帧循环，`mcDoor` 独立循环 14 帧，箭头和门共用一个挑战热区。右侧 `mcGift` 沿用项目的阿修领取绑定，按 `buttonStarts=[0,28,82]` 切换待机、悬停、按下三段。现有 `AxiuGet.SceneIcon` 实际为宠物园图案。 |
| 生命之殿 | `arui_get` 用 `aruiprevolvescene_res` 的 24 帧，`arui_evolve` 用 `lifeking.SceneObj` 的 25 帧。场景 `et1` 仅为出口热区。 |

五王圣殿保留五处挑战传送门和奥奇广场出口，中央不再弹出自制导航。2014 年 8 月 1 日至 14 日的「周年人人拿五王」另有独立入口。原包 `activity20140801/fivekingchallenge` 的 `FiveKingChallenge.onSceneInited` 将 `SceneIcon` 放在 `wuwangsquare` 的 (480, 250)。按 `FKCConfig`，累计伤害达到 1、20、50、90、130、180、250 万分别给 15、20、25、30、35、40、50 枚勋章。15 枚抽一次，指定时段累计 10 抽可获对应五王的进化机会。此次仅考据，未挂周年活动。

### 2.1 星树禁地与解封

`mijing ↔ xingshenjiejindi`，地图热区 `littlestrong`。阿修提示另有直达入口。局内按画圈手势与必杀操作，倒计时归零时存活获胜。胜利结果的关闭和确认都走 `Claim`，由 `RecordLittleStrongWin` 结算，保存后显示到账反馈。失败回主面板。

| 获胜次数 | 发放或资格 |
|---|---|
| 1、2 | 分别自动发大经验果 ×1、×2 |
| 3 | 一次性获得 Lv.10 小不 `598`，升到 Lv.30 后按等级进化为不死星 `599` |
| 4 | 自动发大经验果 ×2 和金币 100 |
| 5 | 获得解封资格。缺 `599` 时保留资格，满足后重进面板可继续 |
| 第 6 次及以后 | 每胜大经验果 ×1 和金币 150，包含五胜后仍未解封的情况 |

`littlestrong_win_1` 至 `littlestrong_win_5` 记录进度。`TryUnlockLittleStrongStarSkill` 成功后同一只 `599` 变为星·不死星 `600`，写 `littlestrong_star_skill_unlocked`。赠星神长生诀 `18` 独立防重，已装备同种或无空位时保留在库存。详见[小不案例](../../.agents/skills/aoqi-challenge-minigame/examples/littlestrong.md)。

### 2.2 阿修塔与漫画领宠

`aoqi_square ↔ wuwangsquare ↔ axiutower`。热区 `axiu_get` 打开获取面板。`btn_story` 供故事回看。`btn_pk` 核验未放生的 `600` 或兼容 ID `1584/1818/1819`，背包和仓库均可。缺前置时可前往星树禁地。

满足条件后打开三页漫画。末页关闭调用 `TryCompleteAxiuPkComic`，再次验宠并写 `AxiuGet.NodeId`。领取动作另查已完成且未领取，成功后获得 Lv.30 阿修 `511` 并记录图鉴和 `ClaimFlagId`。经典获得框显示实际存放位置，下一任务提示可转到修尔。

**保留的试用战**　配置中仍有 `TrialDuel` 双方阵容，单测也覆盖这场 1v1。当前 PK 按钮只播放漫画，没有试用战胜利条件。详见[阿修案例](../../.agents/skills/aoqi-challenge-minigame/examples/axiuget.md)。

### 2.3 修尔的考验与挑战进化

热区 `xiuer_test` 或阿修下一任务进入。七阵顺序为 `G P D S M C E`，每阵 5v5。该线推动名册从 120 扩至 146，包含神草泰坦撒古特。后续补宠也按实际阵容缺口推进。

1. 预览按 `flashPos`，请求按 `slot`，战斗站位再按 V1 阵型映射。敌方战力优先由 `ComputeEnemyFormationPower` 换算，`OfficialPower` 为回退值。
2. `OpenFightPrepPanel` 打开专属布阵。`StartChallenge` 保存本关阵型，校验出战队伍，空阵可前往战术。首通金币 2000 用 `clear_` 加节点 ID 防重。仅 `GiantBoss` 分支传入逐槽 Boss 标志与血量倍率。
3. `ChallengeStageIndex`、`ReturnToPanel`、`ChallengeTopicId` 与返回场景随请求传递。`ResumeAfterBattle` 回到原页签，胜利先展示成功框，关闭后再检查进化提示。失败可在原关重试。
4. `HasEarnedXiuErHeart` 要求任意 **4 个不同节点** 通关，重复刷同一阵不会多计。修尔之心由资格推导，无单独背包掉落。缺阿修时可引导领取。`TryEvolveAxiuToXiuEr` 优先选活跃背包、再按等级择高，排除已放生。`511 → 1002`（修尔官方 ID `512`）复用原实例，保留等级、天赋、星神、潜能，成功后写 `EvolveClaimFlagId`。详见[修尔案例](../../.agents/skills/aoqi-challenge-minigame/examples/xiuertest.md)。

### 2.4 生命之殿与阿瑞获得（阶段一已实装）

`wuwangsquare ↔ templeoflife`，地图热区 `arui_get`（`WorldHoverSign`）与图鉴直达 `OpenBossChallenge("aruiprevolve")` 进入 [AruiPrevolveMinigameController](../../Assets/_Project/Scripts/Runtime/Challenge/AruiPrevolveMinigameController.cs)，布局与素材见 [aruiprevolve-1to1-layout.json](../../Assets/_Project/Configs/aruiprevolve-1to1-layout.json)（1:1 复刻 `interactext/aruiprevolve`）。本线引入官方草系肉盾精灵 **阿瑞 `856`**（名册 147 / V1 培养表 150，普攻 `绿藤拳`、超杀 `无极叶旋`）。

1. **去氪去锁与单机节奏**：保留原版三藤蔓爬树接果子玩法（`←/→`、`A/D` 或点击左右跳藤，躲避蜗牛与往返飞鸟，2 条命，随累计接果提速），取消每日 5 次上限、局间 CD 与钻石购买/一键获得；单局时长调整为 **60 秒**，四种果实目标为 **肥肥果 30 / 坚韧之果 25 / 瘦身果 30 / 力量之果 25**，进度存 `save.ExtData["aruiprevolve_fruit_0..3"]`。
2. **结算与一次性领宠**：时间归零、生命耗尽或中途确认退出均将本局已接果实经 `ChallengeCoreService.RecordAruiFruitRun` 计入总数并即时写档；首次集齐四果原子发放 **Lv.10 阿瑞 `856`**（背包满自动入仓），记录图鉴、`aruiprevolve_cleared` 与 `challenge_claim_arui_856`，依次展示官方获得框 `get_bg` 与经典 `ShowGetPet` 弹窗；重进时自动补发未完成的领宠资格。
3. **毕业后无限重温**：已领取阿瑞后仍可无限次游玩；单局接满 **≥ 15 颗果实** 发放 A 类挑战小游戏保底复玩奖（`大经验果 ×1` + `金币 ×150`），不再重复发放阿瑞。
4. **后续阶段接口**：主面板 `去进化GO` 已接通阶段二 [LifeKingPanelController](../../Assets/_Project/Scripts/Runtime/Challenge/LifeKingPanelController.cs)（阶段三将接 `aruidoubleevolve + quanaruiboss` 125 万血单体大 BOSS 拳盾互转）。

### 2.5 生命之殿与阿瑞进化（阶段二已实装）

生命之殿 `templeoflife` 上方雕像热区 `arui_evolve`（`WorldHoverSign` + 官方 `SceneObj`）、`aruiprevolve` 的 `去进化GO` 及图鉴 `OpenBossChallenge("lifeking")` 进入 [LifeKingPanelController](../../Assets/_Project/Scripts/Runtime/Challenge/LifeKingPanelController.cs)，配置见 [lifeking-chain.json](../../Assets/_Project/Configs/challenges/lifeking-chain.json) 与 [lifeking-1to1-layout.json](../../Assets/_Project/Configs/lifeking-1to1-layout.json)（1:1 复刻 `interactext/lifeking` + 7 段官方 Flash 过场 `.mp4`：`BeginMov`、`Comprehend1..4`、`Evolution1..2`）。本线按依赖拉动补齐 12 只官方精灵（含 **神拳阿瑞斯 `1014`** 及真谛一 3 阵 11 只守关宠，名册 159 / V1 培养表 162；碰撞 ID 映射 `2003 → oid 1003`、`2012 → oid 1012`）。

1. **领悟之力（`0/1500`）与四真谛顺序解锁**：
   - **真谛一：适时而变（`+100`）**：连续通关 3 套官方硬编码 5v5 经典阵（格挡阵 Lv.50 / 物防阵 Lv.65 含神盾 / 物攻阵 Lv.80 含神拳，各首通金币 1000），三阵全通解锁真谛二并播 `Comprehend1.mp4`。
   - **真谛二：攻（`+300`）**：限 **5 回合**（`RoundLimitOverride = 5, SurviveWinOnRoundLimit = false`）内击败单体 BOSS 神盾阿瑞斯 `Lv.90 (2.5× 血)`，首通金币 1500，首通播 `Comprehend2.mp4`。
   - **真谛三：守（`+300`）**：抵挡高攻单体 BOSS 神拳阿瑞斯 `Lv.90 (4.0× 血, 1.8× 攻)` 并坚持存活 **8 回合**（`RoundLimitOverride = 8, SurviveWinOnRoundLimit = true`）即判胜，首通金币 1500，首通播 `Comprehend3.mp4`。
   - **最终真谛：何为生命之王？（`+800`）**：双 BOSS 决战——同时迎战前排神盾阿瑞斯 `Lv.95 (2.5× 血)` + 后排神拳阿瑞斯 `Lv.95 (2.2× 血)`，首通金币 3000，首通播 `Comprehend4.mp4`。BOSS 战自动优先派出战术面板中的 BOSS 克星阵型（`preferBossTactics = true`）。
   - **日常切磋阿瑞（`+5`/胜）**：去每日 10 次锁，无限次保底补分；领悟之力存 `save.ExtData["lifeking_comprehend_power"]`，已领悟真谛可在主面板点 `回看` 重温过场播片。
2. **二选一进化与神拳机制**：蓄满 1500 后打开官方 `ChoosePanel` 与 1:1 `PetInfo0/1`（含 25fps `pet_large` 动态立绘与技能悬停卡），校验未放生的阿瑞 `856`（缺宠弹出 `nopet` 直达仓库或 `aruiprevolve`），确认后经 `TryEvolveAruiToLifeKing` 进化为 **神拳阿瑞斯 `1014`**（`PowerPill` 大力丸叠物攻超攻 + `ConvertAttack` 防转攻与 80% 击晕）或 **神盾阿瑞斯 `1004/oid 1013`**，保留全部培养，播 `Evolution1/2.mp4` 后接经典 `ShowPetEvolution` 弹窗并写 `challenge_evolve_lifeking_arui`。

### 2.6 帝释天进化圣殿、小天获得与帝释天进化强化（已实装）

`wuwangsquare ↔ dishitianjinhua`，地图左侧的「五王伙伴」徽章 `xiaotian_get` 与中央圣坛的「变强吧！帝释天！」`dishitian_evolve`（`WorldHoverSign` 入场显示 3 秒、悬停复现）以及图鉴直达 `OpenBossChallenge("getfivekings" / "getdishitian")` 分别进入 [GetFiveKingsMinigameController](../../Assets/_Project/Scripts/Runtime/Challenge/GetFiveKingsMinigameController.cs) 与 [GetDiShiTianPanelController](../../Assets/_Project/Scripts/Runtime/Challenge/GetDiShiTianPanelController.cs)。本线引入官方光系射击宠 **小天 `713`**（名册 160 / V1 培养表 163，普攻 `潜能爆发`、超杀 `冲天疾风破`），并压制 4 段官方 Flash 1920×1120 25fps H.264 过场 `.mp4`（`GetPetMovie4`、`OneOffMovie`、`EvolutionMovie`、`StrengthenMovie`）。

地图入口由 `maps/fx/dishitianjinhua/manifest.json` 按 25 fps 播放。小天沿用 `GetFiveKings.onSceneInited` 原点 (315, 320) 和 `SceneIcon#11` 的 25/49 帧子片段。帝释天采用 `SceneIcon#14` 的 50/20 帧子片段，未找到独立活动配置坐标，按现有圣坛对齐到 (600, 318)。坐标均为 Flash 960×560。四段过场已包含黄色「跳过」，Unity 仅挂透明热区，保留 ESC。

1. **小天获得（`interactext/getfivekings` 8×6 消消乐）**：单局 60 秒无限次游玩，消除 5 种印章材料（炽魂石/黄琥珀/黄金/灵火 各 100 + 小天之印 30），进度存 `save.ExtData["getfivekings_xt_mat_0..4"]`。集齐后打开 `SubmitSealPanel` 播 `GetPetMovie4.mp4` 并原子发放 **Lv.10 小天 `713`**（写 `challenge_claim_xiaotian_713` + `getfivekings_xiaotian`）；毕业后单局消除 ≥30 颗触发 A 类重温奖（`大经验果 ×1` + `金币 ×150`）。
2. **帝释天进化（`interactext/getdishitian` `EvolutionPanel` — 单机减负免费传递）**：往左侧力量球选择任意 Lv.15+ 非小天精灵免费传递力量（满 500）、往右侧智慧球选择任意有天赋的非小天精灵免费传递智慧（满 500），**每只精灵各槽限免费传递一次，不降级也不清天赋**。蓄满 500/500 且拥有 **Lv.70+ 小天 `713`** 后播 `EvolutionMovie.mp4`，经 `TryEvolveXiaoTianToDiShiTian` 将 `713 → 1003`（官方 ID `714` 帝释天）保留全部培养，接 `ShowPetEvolution` 并解锁强化面板。
3. **帝释天强化与星神界飞行小游戏（`StrengthenPanel` + `GameMainPanel`）**：方向键/WASD 操控飞行收集星神界小/中/大碎片与蓝色保护罩（4s 无敌），躲避落石/灯泡鸟与暂停卡（2s 定身），空格释放闪电光波清障；碎片注入灵感（`+2 / +4 / +20`）达 600（中级）/ 1000（高级）时播 `StrengthenMovie.mp4` 并升级所选专属神技（`天神幻灭冲` 暴击 +15/35/60%、`天翼翔空破` 闪避 +15/35/60%、`天锁封杀阵` 伤害 +10/20/35%），**经 `BattleV1Bridge` 真实生效于我方帝释天实战出战快照**！

### 2.7 炎之领域、小炎获得与龙炎战神四炼进化（已实装）

五王圣殿左上门往返 `yanspace`。左侧台座用 `XiaoYanIcon`，位置按台座对齐。四座石碑按 `XiaoYanEvolve.onClickSp` 的顺序绑定力、气、觉、炼，当前可挑战的一炼直达试炼页，其余回到进化总览。龙炎本体也可打开总览。`firespace` 独立保留给原任务 408、737 和旧存档。本线引入官方战神系平衡宠 **小炎 `738`**（普攻 `火炎爆`、超杀 `炎灭火舞`），压制 6 段官方 Flash 1920×1120 H.264 过场 `.mp4`（`CombineMv`、`FirstlyMovie`、`SecondMovie`、`ThirdMovie`、`FourthMovie`、`EvolveMovie`）。

1. **小炎获得（`interactext/getxiaoyan` 8×6 翻牌记忆）**：单机去每日 10 次与 CD 锁；每 10 秒上推新行、翻出两张相同战神碎片即收集并重置计时条；集齐 5 种碎片（焰火之羽/金铭之芯/铁石之芯/流光之羽/银光之芯）各 10 份后播 `CombineMv.mp4` 原子发放 **Lv.10 小炎 `738`**（`challenge_claim_xiaoyan_738`）；毕业后单局配对 ≥8 对触发 A 类重温奖（`大经验果 ×1` + `金币 ×150`）。
2. **龙炎进化 · 战神四炼（`interactext/xiaoyanevolve`）**：
   - **第一炼（4 胜）**：单机免费无限重抽回合上限（4–7 回合），真实 `BattleEngineV1` BOSS 战通关 4 次；
   - **第二炼（4 胜 + 蓄力条小游戏）**：3 次空格/点击锁定蓄力条积累 `0–300` 斗志，按原版档位转化为 `+10%..+100%` 出战增伤（`TeamAExtraDamageBp`），通关 4 次；
   - **第三炼（6 胜）**：连续击败 6 轮烈焰守卫点亮 6 枚战神火珠；
   - **第四炼（最终对决）**：迎战 Lv.100 战神龙炎 BOSS（支持战术面板 BOSS 阵优先）；
   - 四炼全通后校验未放生 `738 小炎`（缺宠弹官方 `HasNotPet` 直达仓库或小炎获得），播 `EvolveMovie.mp4` 经 `TryEvolveXiaoYanToLongYan` 将 `738 → 1005`（龙炎）保留全部培养并弹经典进化框。

### 2.8 试炼平台、小诺获得与诺亚 125 万血传奇试炼（伙伴前置接入中）

`wuwangsquare ↔ annealplatform`（2012–2013 原版 `scene/annealplatform` 试炼平台，保留场景原生 33 帧诺亚雕像 `mcNuoYaTraining` 动态 FX，不在地图贴战斗待机图）。小诺入口采用右下方 `interactext/xiaonuo` 的 `SceneObj`，只显示本体，去掉抽奖气泡。点击小诺打开伙伴漫画面板，点击高台雕像进入诺亚传奇试炼。本线按原版依赖树录入 **小诺 `495`** + 四位经典伙伴完整进化线（`976 哆哆咔 → 977 翼咔童`、`365 武艺 → 1013/oid 366 武月天`、`252 小米淇 → 253 米淇 → 254 米淇淋`、`337 泰吉 → 338 泰虎 → 339 泰格`，名册 171 / V1 培养表 174；四位伙伴均走原活动或任务）与 **GiantBoss `70496`（`action70496.swf` 2.19MB 独立大 BOSS 表现包 + `effect110496/210496`）**，压制 3 段官方 `.mp4`（`IntroduceMv`、`SuccMv`、`FailMv`）与 4 套官方 Flash 漫画（`Comic0..3_res`）。

1. **小诺获得（2012 原版 `interactext/xiaonuoget`「伙伴！给我力量吧！」）**：
   - 1:1 复刻原版主面板 `MainPanel_res`、4 套官方 `HintPanel0..3_res` 与 4 套官方漫画 `Comic0..3_res`；
   - 勤奋、正义、智慧分别检查背包或仓库里未放生的对应家族。团结按 `XiaonuoGetManager.getPetAndSet` 检查任务 148 完成记录，持有泰吉不能替代。条件满足后读完对应漫画才写 `save.ExtData["xiaonuoget_power_mask"]`，已领悟的漫画可重读。未满足显示原版提示页。
   - 集齐全部 4 种伙伴力量后点击「领取小诺」原子发放 **Lv.10 小诺 `495`**（`challenge_claim_xiaonuo_495`）并弹经典 `ShowGetPet` 框。
2. **诺亚传奇试炼（`interactext/nuoyatraining` — 125 万血跨局累计大 BOSS）**：
   - 主面板 1:1 还原右侧祭坛诺亚立绘与悬停官方 `tips` 技能解析卡，剥离钻石购买与 VIP 栏目；
   - 点击「开始挑战」进入官方 **`scene/anneallimit`（诺亚试炼 Boss 房）** + `BattleTopBar` HUD + 实时播放的 `Action70496` 巨型 BOSS，**`1,250,000` 固定血量**（`TeamBFixedMaxHp` + `TeamBInitialHp` + `TeamBVisualUnitIds = 70496`）由 `BattleEngineV1` 真实结算，每轮（5 战）累计实打伤害并按原版 7 档伤害里程碑发奖（1万~125万 → 传奇光轮 10~40、击破额外赠 诺亚纹章 ×1）；
   - 单机去钻去 CD：取消每日 3 次/10 分钟间隔，传奇祝福 `Lv.0–5`（`+0%..+100%` 伤害）改用金币升级，每轮结束播 `SuccMv` / `FailMv` 并打开 `StatictisPanel` 领奖；
   - **诺亚进化（完全按原版兑换口径）**：`15` 传奇光轮兑换 `1` 枚诺亚纹章，`15` 枚诺亚纹章兑换「诺亚之心」校验未放生 `495 小诺` 后经 `TryEvolveXiaoNuoToNuoya` 进化为 **诺亚 `1001`（官方 ID `496`）** 保留全部培养并弹经典进化框。

### 2.9 小诺伙伴与初级精灵师的试炼

图鉴与小诺提示页共用 [WorldLoopHost](../../Assets/_Project/Scripts/Runtime/UI/WorldLoopHost.cs) 路由。[伙伴活动面板](../../Assets/_Project/Scripts/Runtime/Challenge/PartnerActivityPanel.cs) 读取活动布局和外部贴图。联动小诺时，前两项检查精灵，泰格检查剑圣任务结案。

| 伙伴 | 玩法与存档 |
|---|---|
| 武月天 | 图鉴武艺和武月天均去地下殿 `undergroundtemple`，没有新增传送门。[正义考验](../../Assets/_Project/Scripts/Data/WuYueTrial.cs) 按 ASDFJKL，60 秒一局，每两秒生成一批，每 20 秒分段，依次每批 3、4、3 个。按住不连发，退出和超时保留命中。累计 200 次领武艺 365。升级修炼单独累计，需要未满级的武艺或武月天跟随。 |
| 米淇淋 | 风铃路口 (641,188) 的 `MiQiLinIcon0` 循环 12 帧。[美食考验](../../Assets/_Project/Scripts/Data/MiQiLinTrial.cs) 鼠标移动、点击投叉，按原包 `spHitArea` 碰撞。60 秒、3 点生命、受伤后 1 秒保护。大榴莲分裂，西瓜需命中四次。失败和退出不计胜场。第三次通关发一次 `miqilin_egg`，在精灵医院孵出小米淇 252。 |
| 泰格 | 从新兵训练场剑圣（NPC 30）开始。使用 `task148` 的 9 组对白以及 `task148_res1..7` 的三页漫画、展示页、水晶引导、过场与领奖页。初级试炼场的教学书可单独播放，不推进任务。奥奇试炼场 `aoqipracticeroom` 独立登记，完成后可从剑圣入口访问。 |
| 哆哆咔 | `XNGHintPanel` 的 `duoduokabianqiang` 指向新兵训练场 (98,178)。[新手攻略](https://news.4399.com/gonglue/aoqi/xinde/163432.html)记载多日任务，Flash 图鉴对翼咔童 977 记载签到。976 的具体发放节点尚未确认，暂不开放。 |

[任务 148 的存档状态](../../Assets/_Project/Scripts/Data/TrainerTrial.cs) 由 [场景控制脚本](../../Assets/_Project/Scripts/Runtime/UI/WorldLoopHost.TrainerTrial.cs) 推进。重进从 `task148_step` 对应场景继续。

1. 剑圣对话、漫画、泰格展示与过场后到初级试炼场。点爱心水晶去道具店，实际购买初级或高级精灵球。已有库存不能跳过购买。
2. 装备后点小斯巴克开始任务战 47。复用单机捕捉卡片选球，投掷才消耗，成功拾取 170 才过关。失败可再买球或重试。
3. 力量水晶引导火球 1 命中上锁的智慧水晶。智慧水晶检查现用普通阵型至少 4 只不同的背包精灵，再播狼王过场，挑战任务战 48。
4. 胜利播两段过场，按原领奖页发 50 级、王者无敌的泰格 339。关闭布阵后回新兵训练场，向剑圣交任务并播放结尾后记 `side_q_148`。领宠与交任务分开，重复进入不重发。

**本地适配与待考证项**　武艺初始 10 级，小米淇初始 1 级。武月天修炼每 200 次暂按升级演出加 10 级，主面板标示 30 级，仍待核对。未恢复每日次数。旧布阵战斗道具页、购买数量页沿用项目现有选球和单次购买方式。原服务器队伍缺失，任务战暂用单只 10 级小斯巴克与单只 30 级狼王萨尔斯。小斯巴克使用 `action170`、`peticon170` 和 `effect100170/200170`，普通和超杀同为动作 3，分别取各自的命中特效。初级试炼场中的小斯巴克保持 `Task148.Pet`，狼王用 `Npc119_1` 的 30 帧场景时间轴。170 的后续进化未在本轮扩充。

12 个补包均已在本地解包。用 `.agents/skills/aoqi-challenge-minigame/examples/xiaonuo-partners.json` 跑布局验收。单局模拟按逻辑 SWF 文件头的 25 fps（武月天）和 24 fps（米淇淋）推进，宿主帧率与实机操作还需 Play Mode 验证。

[哆哆咔的宣战](https://news.4399.com/gonglue/aoqi/xinde/363763.html)奖励壕。`duoduokafight` 的精灵 ID 为 1238、1239、1439。不能用这组跨图任务给 976 发奖。英雄殿 `heropalace` 已注册场景，未给它新增任务入口。

### 2.10 战后捕捉与任务判定

保留单机战后选球和投掷玩法。任务条件区分“指定战斗抓到”“拥有”“已收集”和“当前上阵”。[CollectionService](../../Assets/_Project/Scripts/Data/CollectionService.cs) 在投掷成功时记录胜利遭遇的 ID，拾取发宠成功后才通知任务。直接领取、单个拾取和全部拾取共用这个写档点。取消、投球失败、未拾取、重复点击和跨存档拾取都不能交任务。

| 原版或项目流程 | 判定与兼容范围 |
|---|---|
| 初级精灵师试炼 148 | 原版 `TaskPet.getCaultPet` 检查 170。单机要求处在捕捉步骤且由 `task148_47` 实际领取 170。投掷最后一颗球后仍可领取。野外同种、赠送和好感印记兑换不算任务捕捉。失败仍按单机规则记印记，170 没有常驻野外兑换入口。 |
| 序章小土猪 | 捕捉步骤中尚未收集 28 时保底 100%。只有实际获得后才能上阵，推进序章仍以 `BattleSaveBridge.IsPrologueFormationReady` 为准。 |
| 主线 14《气势与超杀技》 | 本地 `Task14_1Initialler.as` 中的战术教室任务战 61 检查八卟 86。未装备球时提示后也调用 `finishCatchPetTask`。现有项目由 `QuestStory` 对白衔接，尚未实装该战，后续不能直接套用 148 的强制捕捉。 |
| 剧情镜头 | 先核对脚本。任务 95 和 165 的 `playcatchmovie` 等动作名本身不能证明要实抓。 |

## 3. 验收范围与后续工作

- 在仓库根运行 `python3 .agents/skills/aoqi-challenge-minigame/scripts/audit_challenge_dependencies.py --require-assets` 检查[修尔线样例](../../.agents/skills/aoqi-challenge-minigame/examples/xiuer.json)，运行 `audit_challenge_assets.py --require-assets` 分别检查 `aruiprevolve.json`、`lifeking.json`、`getfivekings.json`、`getdishitian.json`、`getxiaoyan.json`、`xiaoyanevolve.json`、`xiaonuoget.json`、`xiaonuo-partners.json` 与 `nuoyatraining.json`。
- [ChallengeAndGodElementTests](../../Assets/_Project/Tests/EditMode/ChallengeAndGodElementTests.cs) 覆盖全部五王地图/布局、小不/阿瑞/小天/小炎/小诺（含 三组伙伴持有条件、任务 148 与漫画）获取、阿瑞/帝释天/龙炎战神四炼/诺亚 125 万血跨局累计大 BOSS（15:1 / 15:1 原版兑换）与修尔破阵。操作手感、过场视频播放、弹窗顺序与布阵回流需按[实机清单](../../.agents/skills/aoqi-challenge-minigame/references/acceptance-checklist.md)另验。
- [王者之路第一页](kingroad-page1.md) 已接预览与调阵跳转，普通七关开战、五只守关宠打包和精魄换蛋待接。
