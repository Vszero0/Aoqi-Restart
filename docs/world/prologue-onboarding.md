# 序章新手引导与前期玩法闭环设计定稿 (`prologue-onboarding.md`)

> **文档状态**：定稿（v1.0）  
> **目标体验时长**：5–10 分钟（强节奏序章垂直切片）  
> **适用时代定位**：《奥奇传说》初代五王时代（2012–2013）单机同人重制  
> **关联契约**：[system-map.md](../architecture/system-map.md) · [rules.md](../battle/rules.md) · [save-and-progression.md](../progression/save-and-progression.md) · [asset-pipeline.md](../pipeline/asset-pipeline.md)

---

## 1. 设计目标与核心原则

序章以**「官方原味素材为壳 × 单机 RPG 心流为魂」**为总纲，在 5–10 分钟内完成玩家对奥奇世界观、九宫格战斗核心机制（气势/超杀、属性克制、肉盾前排承伤）、主城三大基础设施（精灵中心 / 精灵医院 / 道具店）及野外捕捉的完整初体验，随后自然放飞至大世界自由探索。

### 四项定稿铁律

1. **用世界观与经济规则代替生硬锁界面**：
   - **精灵背包一键回血改为消耗金币，精灵医院泉水永久免费**。
   - **新档初始金币为 `0`**，且序章第 2 步「乐飞首战（赢）」设为 **`0` 金币奖励**（仅切磋）。因此玩家在次战主宠 `HP = 0` 后，即便好奇点开背包尝试一键回血，也会因金币不足收到提示“金币不足，可前往精灵医院免费恢复”，自然引导认识乐乐与免费魔术之泉；同时赋予精灵医院贯穿全单机流程的长期价值。
   - 前往道具店认识**林林奇**时，不通过发津贴强迫买球，而是由林林奇免费赠予「奥奇学院新生精灵球（初级精灵球 ×5）」，顺带介绍商店功能；第一笔正式金币作为**序章毕业奖励**在 Beat 8 再战乐飞获胜后发放。
2. **初始主宠 `Lv.10` 起步，无缝咬合大世界梯度**：
   - 与 [wild-encounters.json](../../Assets/_Project/Configs/wild-encounters.json) 清润森林现有 `Lv.10–16` 野外梯度直接对齐，无需重写整套早期野外等级轴；
   - 与 [pet-progression.json](../../Assets/_Project/Configs/pet-progression.json) 御三家（`1/4/7`）及小土猪（`28`）`Lv.20` 首次进化相距 10 级，序章保留悬念，毕业探索后顺理成章迎来首次进化高潮。
3. **不复制独立 `TutorialScene`，状态机直接叠加于现有架构**：
   - 序章全流程复用 `WorldScene` + `BattleSandbox`，通过 `PlayerSaveProfile` 持久化序章状态键（`extData["prologue_step"]` 或独立强类型字段），叠加轻量 `TutorialOverlay`（官方 `guide_frame` / `guide_tip_bg` / `forbid_icon`）与 `QiqiAssistantController` 状态感知对话驱动，支持任意节点强退/重启断点续接。
4. **严格遵守 2012–2013 初代五王时代时间线**：
   - 严禁混入官方 2015 小诺重制版开场漫画（`Comic0` / `Comic1`）或 2019 现代改版选宠界面，防止与后续主线《谜之精灵》初次结识小诺的时间线冲突。

---

## 2. 开场剧情兜底方案：「五王星光试炼幻象」

官方 `taskext__task0.swf` 的 `Task0Service__xmlClass.bin` 同时包含两代剧情：被注释掉的 **2013 初代五王体验战** 与生效中的 **2015 小诺封印暗影大帝版**。本定稿采用**「五王星光试炼幻象」**方案，将开场爽感、官方传送演出与 2012–2013 初代时间线严丝合缝地圆合：

1. **黑屏星光字幕（约 8 秒）**：复用 `task0:Movie0` 纯黑底白字风格（“圣光指引而来的奥奇，欢迎你来到奥奇世界。”），无任何小五王穿帮画面。
2. **1 回合高燃五王体验战（约 45 秒）**：玩家直接操控初代五王满编阵（诺亚 `1001`、修尔 `1002`、帝释天 `1003`、神盾阿瑞斯 `1004`、龙炎 `1005`）迎战暗影试炼幻象（`1012` 暗沙 ×2 + `9002` 碎空终结者），开局全员满气势（`100 Qi`）轮番展示经典超杀特效并 1 回合清场，种下“我想收服五王”的终极愿景。
3. **星光传送落地 `pet_center`（约 5 秒）**：播放官方 `PersonComeOutMovie`（`ExternalData/packs/base/prologue/come_out_atlas`）蓝色光柱落地特效，主角现身精灵中心。
4. **乐飞圆场衔接御三家**：沿用 2013 注释原版台词基调微调：
   > “欢迎来到奥奇世界，新生！我是精灵训练师**乐飞**！刚才穿过星光之门时，你触发了传说中**五王留下的星光试炼幻象**对吧？五王都帅呆了对不对！只要你不断努力变强、通过考验，总有一天也能成为它们的伙伴！不过首先，每个奥奇学院的新生都要挑选自己的第一位初始伙伴——来吧，从这三只精灵里选一只！”

---

## 3. 序章 9 拍完整剧本与状态机

| 节拍 | 状态 ID (`PrologueStep`) | 预计耗时 | 所在场景 | 核心事件、NPC 与交互 | HUD / 系统解锁态与防卡死保护 |
|---|---|---:|---|---|---|
| **Beat 0** | `IntroVision` | 1.0 min | 开场过场 → `BattleSandbox` → `pet_center` | 字幕引出 → **五王星光试炼体验战**（全员满气 1 回合清场）→ `PersonComeOutMovie` 光柱落地精灵中心 | 隐藏主城底栏与快捷栏（纯沉浸）；体验战不写入存档队伍/图鉴/金币 |
| **Beat 1** | `PickStarter` | 0.5 min | `pet_center` 精灵中心 | **乐飞**（`npc4`）圆场幻象，弹出经典御三家三选一：**小爆（`1` 火·利爪）/ 小酷（`4` 草·平衡）/ 小蓝（`7` 水·射击）** | 获得所选主宠 **`Lv.10`**（自动入背包并上阵 `P` 阵 `slot 1 / cell 4`）；初始金币锁定 **`0`**；自动落盘 |
| **Beat 2** | `FirstBattleWin` | 1.0 min | `pet_center` → `BattleSandbox` | **乐飞教学战 1（必赢）**：1v1 对阵被玩家克制的 `Lv.8` 练习宠（`G` 阵），固定种子确保 **R1 普攻蓄气（50→100）→ R2 超杀收尾** | 战后**发放 `0` 金币**（防绕开医院）；主宠回满血或保持高血进入次战；教学提示气势与超杀规则 |
| **Beat 3** | `SecondBattleLose` | 1.0 min | `pet_center` → `BattleSandbox` | **乐飞教学战 2（必输）**：乐飞派出 `Lv.12` **属性克制**我方主宠的高攻单攻宠（`53` 弹仔 / `56` 阿问 / `34` 伊雷）；主宠既被克制又孤身在前排扛超杀，R2 倒下（**真实落盘 `HP = 0`**） | 战败不卡关，切回 `pet_center` 触发乐飞复盘对话（弹窗切换 **`npc4_2_0` 乐飞怀抱小土猪插画**）：点破“被克制时输出位不能孤身顶前排”，埋下**医院回血 + 抓肉盾小土猪**双钩子 |
| **Beat 4** | `ReceiveQiqi` | 0.5 min | `pet_center` 精灵中心 | 乐飞赠与专属助手**奇奇**（`npc13`），交代先跟奇奇去**精灵医院找乐乐免费回血**，再去**道具店找林林奇领精灵球**并前往**清润森林抓小土猪** | 正式点亮左下角**奇奇助手**、底栏**背包**与**地图/场景传送**；此时点击背包一键回血因 `0` 金币触发提示：“金币不足，快去精灵医院找乐乐免费治疗吧！” |
| **Beat 5** | `HospitalHeal` | 1.0 min | `pet_hospital` 精灵医院 | 奇奇气泡 + 传送点高亮指引步入隔壁精灵医院 → 认识**乐乐**（`npc3`）→ 交互点击**魔术之泉**免费帮主宠恢复满血 | 真实调用 `HealAllBagPetsAndSave()`（免费路径）；主宠 `HP == MaxHp` 后奇奇立即推进下一步 |
| **Beat 6** | `ItemshopClaimBalls` | 1.0 min | `commercial_street` → `itemshop` 道具店 | 奇奇指引前往商业街道具店 → 认识店主**林林奇**（`npc2`）→ 免费领取**新生礼：初级精灵球（`ball_1`）×5**（幂等 `claimFlagId = "prologue_novice_balls"`） | 林林奇顺带介绍商店今后可购买精灵球与养成道具；若玩家提前走错路，点奇奇随时播报当前步指引并可快捷跳转 |
| **Beat 7** | `CatchPigAndArrange` | 2.5 min | `habitat_forest` 清润森林 → 阵型面板 | 奇奇引导进入**清润森林**（`habitat_forest`），刷出 **`Lv.10` 小土猪（`28` 土·肉盾）**；击败后进战后捕捉界面，触发**序章首抓 100% 必中保底**收服小土猪 → 奇奇弹出引导点亮底栏**【阵型】**，使用官方 `guide_frame` 高亮引导玩家将**小土猪拖至中前排（`cell 4`）**、**主宠放至后排（`cell 5/6`）** | 仅当 `prologue_step == CatchPigAndArrange` 且未持有小土猪时启用首抓必中（即使手滑没丢球退出，小土猪可无限重试，且背包球数 `<1` 时奇奇/林林奇可兜底补发，杜绝断球死锁）；完成布阵后放行回精灵中心 |
| **Beat 8** | `RematchAndGraduate` | 1.5 min | `pet_center` → `BattleSandbox` → 自由探索 | 回精灵中心**再战乐飞**（对手与 Beat 3 完全相同，均为 `Lv.12` 克制宠）：前排小土猪凭土系抗性 + 肉盾高格挡稳吃伤害，后排主宠无伤蓄满超杀 R2 翻盘获胜！<br>发放序章毕业奖励（`claimFlagId = "prologue_graduated"`）：**金币 ×3000 + 初级精灵球 ×5 + 迷你经验果（`228`）×5**。<br>乐飞寄语自由探索：**“接下来的路就交给你和奇奇自由探索啦！不过要记住，奥奇城的学业（主线任务/战术阵型/日常设施）和户外实践（大世界探索捕捉与精灵成长）要劳逸结合哦！”** | 标记 `prologue_step = Completed`；**解锁全部底栏与左上角主循环入口**（主线 `J` / 图鉴 `P` / 野外 / 挑战 / 背包 / 仓库 / 阵型）；**奇奇助手**挂出平行双线可选目标（**【奥奇城学业】**去奥奇广场找叮叮接首条主线 / 战术教室学阵型；**【户外实践】**去清润森林探索并把主宠与小土猪练到 20 级迎接首次进化） |

> **总耗时预估**：9.0 分钟（熟练玩家约 5–6 分钟，细读剧情玩家约 9–10 分钟）。

---

## 4. 三主宠战斗编排与数值验证（基于 `Aoqi.Core` 精确公式）

所有数值均严格按 [rules.md](../battle/rules.md) 定点伤害公式与 [pet-progression.json](../../Assets/_Project/Configs/pet-progression.json) 缩放公式（`Raw(lv) = 4500 + 110 * lv`）模拟校验通过。

### 4.1 四场序章战斗全览

| 战斗场次 | 敌方阵容与阵型 | 核心教学意图 | 确定性胜负与节奏验证 |
|---|---|---|---|
| **Battle 0：星光试炼幻象** | 己方：初代五王 5 人（满气 `100`，`P` 阵）<br>敌方：`1012` 暗沙 ×2 + `9002` 碎空终结者（低血演出版） | 展示五王超杀华丽表现与九宫格大场面，确立终极目标 | 1 回合 5 记超杀爽快清场，不结算存档血量/经验/金币 |
| **Battle 1：乐飞首战（赢）** | 对位克制练习宠（`Lv.8`，格挡阵 `G` 无攻加成，固定种子 `20120427`）：<br>· 小爆（火）→ 小酷（草 `4`）<br>· 小酷（草）→ 小蓝（水 `7`）<br>· 小蓝（水）→ 小爆（火 `1`） | 学会普攻蓄气（`50 → 100`）与第 2 回合自动放超杀；理解克制 150% 伤害 | 三线均稳定 **R1 普攻 → R2 超杀必胜**；奖励 **`0` 金币** |
| **Battle 2：乐飞次战（输）** | 反克制单攻强敌（`Lv.12`，物攻阵 `P`，固定种子 `20120428`）：<br>· 小爆（火）→ **`53` 弹仔（土·平衡）**<br>· 小酷（草）→ **`56` 阿问（火·利爪）**<br>· 小蓝（水）→ **`34` 伊雷（电·利爪）** | 体会属性被克（打敌 50% / 受击 150%）+ 输出位孤身站前排扛超杀的痛点 | 三线敌方均先手，玩家 R1 残血反击一次后 **R2 被敌超杀击倒（真实 `HP = 0`）** |
| **Battle 8：再战乐飞（赢）** | **与 Battle 2 完全一致**（`Lv.12` 弹仔 / 阿问 / 伊雷，`P` 阵）<br>己方：`Lv.10` 小土猪（`28` 土·肉盾，中前排 `cell 4`）+ `Lv.10` 主宠（中后排 `cell 5/6`） | 亲手验证“同横排最前排承伤”+“土系肉盾抗火/电、硬扛土”+“双宠总速度反超先手” | 三线均 **R2 必胜，后排主宠 0 掉血**，小土猪剩余 80%+ 血量（未计格挡已稳赢，触发格挡更稳） |

> **关键属性避坑说明**：早期属性克制矩阵中**水克火且水克土**；若选小爆（火）时次战派水系，小土猪（土）也会被水系 150% 克制。因此三线次战刻意选用 **土（弹仔）/ 火（阿问）/ 电（伊雷）** 三只纯单体攻击的 2012 初代经典宠（避开星格横排 AOE 与传说 Boss 身份违和感），保证三线次战必输、配上小土猪再战必赢！

### 4.2 新增序章精灵基础数值与技能草案（`referenceLevel = 1`，供后续写入 Roster 配置）

| `unitId` | 名称 | 属性 / 职业 | 进化链（`pet-progression.json`） | `baseStats` (`hp / pAtk / mAtk / pDef / mDef / sAtk / sDef / speed`) | 官方原版普攻 / 超杀 |
|---:|---|---|---|---|---|
| `28` | **小土猪** | 土 / 肉盾 | `28 → 29 (Lv.20) → 30 (Lv.50)` | `2320 / 980 / 480 / 1160 / 980 / 1760 / 1120 / 152` | `撞头`（物攻 `10000` + 自提物防 `1000 BP` 2 回合）<br>`碎土`（超杀 `13500` + 护盾 `1200 BP`） |
| `29` | **土猪次郎** | 土 / 肉盾 | `referenceLevel = 20` | `3120 / 1320 / 640 / 1560 / 1320 / 2380 / 1510 / 178` | `大撞击`（物攻 `10300` + 物防 `1200 BP`）<br>`碎石`（超杀 `14200` + 护盾 `1400 BP`） |
| `30` | **土猪太郎** | 土 / 肉盾 | `referenceLevel = 50` | `4180 / 1860 / 820 / 2080 / 1760 / 3260 / 1980 / 204` | `甩尾`（物攻 `10500` + 物防 `1500 BP` + 格挡 `1000 BP`）<br>`碎大石`（超杀 `15000` + 护盾 `1600 BP` + 嘲讽 2 回合） |
| `53` | **弹仔** | 土 / 平衡 | 乐飞切磋宠（单形态先行） | `1820 / 1280 / 540 / 860 / 800 / 2220 / 840 / 225` | `拳头`（物攻 `10000`）<br>`小八卦掌`（超杀 `14500` + 格挡 `3000 BP` 2 回合） |
| `56` | **阿问** | 火 / 利爪 | 乐飞切磋宠（单形态先行） | `1740 / 1360 / 520 / 720 / 680 / 2320 / 740 / 230` | `棍击`（物攻 `10000`）<br>`烧火棍`（自提物攻 `2000 BP` + 超杀 `14500`） |
| `34` | **伊雷** | 电 / 利爪 | 乐飞切磋宠（单形态先行） | `1680 / 1180 / 560 / 700 / 700 / 2280 / 760 / 236` | `一掌`（物攻 `10000`）<br>`电球`（超杀 `14500`） |

---

## 5. 系统规则改动与技术落地契约

后续启动序章代码实现时，需严格对齐以下 6 项现有系统改动点：

1. **背包回血收费 vs 精灵医院免费**（`SaveProfileModels.cs` / `GameFlowManager.cs` / `PetBagPanelController.cs`）：
   - 拆分为两个明确接口：`HealAllBagPetsFreeAndSave()`（供 `pet_hospital` 乐乐/魔术之泉调用，永久免费）与 `HealAllBagPetsPaidAndSave(out int goldCost)`（供背包【一键回血】按钮调用，建议定价如每只受伤精灵 `100` 金币，金币不足返回失败并 Toast 引导前往精灵医院免费恢复）。
2. **新档初始化契约**（`SaveProfileModels.cs` / `TitleScreenController.cs` / `GameFlowManager.cs`）：
   - 区分正式新档（从 TitleScene 开新档，走序章：`gold = 0`、`StarterLevel = 10`、`spawnMap = "pet_center"`、`prologue_step = IntroVision`，且 TitleScene 可跳过选宠改由乐飞在精灵中心选三主宠，或保留快速开发档 `EnsureDefaultDevSave()` 直通已毕业状态方便调试）。
3. **道具店林林奇与精灵医院乐乐场景交互**（`WorldMapController.cs` / `MainHudController.cs`）：
   - `WorldMapController` 补挂 `map.Id == "itemshop"` 分支加载已打包好的 `maps/itemshop_linlinqi` 动画图集与名牌；
   - 补齐 `pet_center`（乐飞）、`pet_hospital`（乐乐 / 魔术之泉）、`itemshop`（林林奇）可点击 NPC 交互热区，序章期响应对应 `PrologueStep` 剧本，序章完成后转为常态功能入口（医院免费回血、道具店金币购买精灵球/经验果、精灵中心切磋/天赋改造）。
4. **野外捕捉首抓必中保底**（`CollectionService.cs` / `BattleCaptureOverlayController.cs` / `wild-encounters.json`）：
   - `habitat_forest`（清润森林）新增 **`wild_xiaotuzhu`**（`unitId = 28`, `minLevel = 10`, `maxLevel = 10`, `baseCaptureRatePct = 65`）；
   - 当 `prologue_step == CatchPigAndArrange` 且目标为 `unitId == 28` 时，捕捉面板强制 `effectiveRate = 100%` 并显示「序章必中保底」提示。
5. **奇奇助手状态感知与毕业双线推荐**（`QiqiAssistantController.cs`）：
   - 序章期间（`prologue_step != Completed`）：点击奇奇优先播报当前步骤的精确行动提示并提供一键传送/指引，不再只播通用闲聊；
   - 序章毕业后（`prologue_step == Completed`）：挂出呼应乐飞寄语的**【奥奇城学业】**（前往奥奇广场找叮叮接主线 / 前往战术教室学阵型）与**【户外实践】**（前往清润森林探索捕捉、培养主宠与小土猪至 20 级进化）双线自由推荐，不强锁流程。
6. **奖励道具 ID 对齐**：
   - 所有序章奖励严格走 `RewardService.GrantRewards()` 与数字 ID（如迷你经验果 `"228"`、初级精灵球 `"ball_1"`、金币 `CurrencyIds.Gold`），严禁写入旧版命名占位串 `"exp"`。

---

## 6. 序章素材核验与补齐清单（已全部落入本地 `ExternalData/packs/base/`）

> 以下素材均遵循 `aoqi-asset-pipeline` Flash 第一权威源原则，已从官方 CDN 拉取原始包至 `LocalAssets/raw/`（Git 忽略）并完成 2× MSAA 高清打包至 `ExternalData/packs/base/`（Git 忽略），已通过 `audit_local_assets.py` 全量校验与视觉拼贴验收。

### 6.1 本次新补齐并验收通过的素材

| 类别 | 目标路径（`ExternalData/packs/base/`） | 官方来源与规格 | 用途 |
|---|---|---|---|
| **小土猪进化链（3 形态）** | `units/{28,29,30}/`（各 7 文件齐全：`actions_atlas.{png,json}`, `vfx_atlas.{png,json}`, `portrait.png`, `avatar.png`, `super_name.png`） | Flash `action{28..30}.swf` + `effect{100028..200030}.swf` + H5 `static/fang`；全朝右、脚底锚点 | Beat 7 野外捕捉肉盾 + 后续 20/50 级进化成长 |
| **乐飞次战/再战切磋宠（3 只）** | `units/{34,53,56}/`（伊雷、弹仔、阿问，各 7 文件齐全；注：官方 `effect200034.swf` 无 `EffectName` 符号，已按同款规格精绘 `units/34/super_name.png` `电球`） | Flash `action{34,53,56}.swf` + `effect{100034..200056}.swf` + H5 `static/fang` | Beat 3 次战必输 & Beat 8 再战翻盘三线对手 |
| **道具店 NPC 林林奇** | `maps/itemshop_linlinqi.{png,json}` + `maps/itemshop_linlinqi_nameplate.png` | Flash `ui_panels/npcview/npc2.swf`（`Npc2_1`，75 帧 13fps，官方 `NpcConfig` `itemshop` 坐标 `(508,217)` → 2× `(1016,434)` 0px 校准） | Beat 6 道具店站场动画与名牌 |
| **序章过场与指引组件** | `prologue/come_out_atlas.{png,json}`<br>`prologue/guide_frame.png`<br>`prologue/guide_tip_bg.png`<br>`prologue/forbid_icon.png` | Flash `taskext__task0.swf` (`PersonComeOutMovie`, 12 帧 25fps)<br>`task0ver20160527` (`Guider` 金色高亮框 + 去字气泡底图)<br>`task1ver20160527` (`ForbidSignal` 单图标) | Beat 0→1 星光传送落地特效、Beat 7 阵型拖拽高亮、可选锁态角标 |
| **补充对话立绘表情** | `quest/portraits/npc4_{2,3,4}_0.png`（乐飞，含 **`npc4_2_0` 怀抱小土猪插画**）<br>`quest/portraits/npc3_{5,10,11,12}_0.png`（乐乐）<br>`quest/portraits/npc2_{14,15}_0.png`（林林奇） | `QuestRender.java` 精确 `800×1120` 官方定位渲染 | 序章多表情剧情对话弹窗 |
| **新增主城入场名片** | `ui/scene_name_movies/{itemshop,formationcenter,academy}.{png,json}` | Flash `scene_{itemshop,formationcenter,academy}.swf` 官方原字（`道具店`、`战术教室`、`奥奇学院`） | 进入道具店、奥奇学院、战术教室时的入场播报 |

### 6.2 已有现成可复用素材

- **五王与试炼敌方**：`units/{1001..1005,1012,9002}/`（已 7/7 齐全）
- **初代御三家全进化链**：`units/{1..9}/`（已 7/7 齐全）
- **核心场景与已有 NPC**：`maps/fx/{pet_center,pet_hospital,commercial_street,aoqi_square}/`、`maps/{itemshop,formationcenter,academy,wild_fallingstargrass}.png`、`maps/center_lefei.*`、`maps/hospital_lele.*`、`ui/qiqi/qiqi_anim_atlas.*`、`ui/world_hud/qiqi_nameplate.png`、`quest/portraits/npc{2,3,4,13}_1_0.png`
- **战斗与主城音效/BGM**：`audio/bgm/{bgm_square,bgm_business,battle}.mp3`、`audio/sfx/battle/{hit,crit,block,super,heal,victory,defeat}.wav`、`audio/sfx/ui/confirm.wav`

### 6.3 经视觉筛查明确排除的官方素材（防误用返工）

| 原始文件 / 符号 | 排除原因 |
|---|---|
| `taskext__task0.swf` → `Comic0` / `Comic1` | 画面为 2015 重制版**小五王 + 暗影大帝**漫画，与初代五王时代及后续主线《谜之精灵》初次结识小诺严重时间线冲突 |
| `taskext__task0.swf` → `BattleWinMovie` | 含页游宣传语（“在奥奇传说，我们还能够干什么？”），单机版直接使用原生战斗结算界面 |
| `login__gettwopet_res.swf` → `GetTwoPetPanel_res` / `TalkDialog_res` | 2019 现代 H5 风格重做美术，与 2012–2013 经典 Flash 风格冲突 |

---

## 7. 后续工程落地拆单与验收红线

实施序章编码时建议拆分为 2 个干净的交付包（可独立派发 `codex exec` 并由 `verify_unity_build.ps1` 验收）：

1. **包 A（数据层 + 经济与捕捉底座）**：
   - 将 `28/29/30`（小土猪线）与 `34/53/56`（伊雷/弹仔/阿问）写入 `world-roster-overlay.json`、`evolution-roster-overlay.json`、`pet-progression.json`、`pet-dictionary-bio.json`、`pet-collection-catalog.json`、`wild-encounters.json`；
   - 实现背包收费回血 vs 医院免费回血、`PrologueStep` 存档字段、新档 `0` 金币 + `Lv.10` 主宠、`habitat_forest` 首抓小土猪 100% 必中；
   - 补齐 EditMode 单测：验证 30 只名册完整加载、三线 Battle 1/2/8 确定性胜负断言（`seed = 20120427 / 20120428`）、0 金币背包回血拦截与医院免费回血恢复。
2. **包 B（表现层与 9 拍序章导演）**：
   - `WorldMapController` 挂载 `itemshop_linlinqi` 动画与名牌，并开放 `pet_center / pet_hospital / itemshop` 常驻 NPC 交互；
   - 新增 `PrologueDirector`（挂于 `WorldScene` 常驻对象），串联 Beat 0–8 状态机、官方 `come_out_atlas` 光柱演出、`guide_frame` 阵型拖拽指引、以及 `QiqiAssistantController` 序章状态感知与毕业后“学业 × 户外实践”双线推荐；
   - 实机回归验证：从新档 0→8 完整跑通（含中途强退重进断点恢复），确认无卡死、无泄露、无时间线穿帮。
