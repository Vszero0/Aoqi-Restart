# 修尔的考验 · 破阵与条件进化

`axiutower` 的 `xiuer_test` 与阿修引导均应打开[修尔控制器](../../../../Assets/_Project/Scripts/Runtime/Challenge/XiuErTestPanelController.cs)。对照[专属布局](../../../../Assets/_Project/Configs/xiuertest-1to1-layout.json)、[挑战链](../../../../Assets/_Project/Configs/challenges/xiuer-chain.json)和 [Data 服务](../../../../Assets/_Project/Scripts/Data/ChallengeCoreService.cs)。

## 专属页的素材依赖

在 `LocalAssets/raw/aoqi-flash/challenges/five_kings/` 配对 `interactext__xiuertest__xiuertest.swf` 和 `interactext__xiuertest__panel_res.swf`。下列符号编号仅对应本地版本，换包先按名称复核。

- 详情页查 `PetDetailPanel_Res`（292）与演示片段 235。当前演示共 61 帧、24 fps。校准透明底、技能热区、文字与左上角心形悬停区域。普攻和超杀分别查 `ClassicSkillBook.Describe`。本地可参考 `LocalAssets/work/compile_xiuertest_detail_1to1.py`。
- 布阵页查 `FightPanel_Res`（562）。阵图、攻击顺序、战力、英雄条和分页宠物组件还依赖 `ui_panels/formationpanel_res.swf`。缺件时追到公共面板，检查九宫缩放接缝和半透明内底。本地可参考 `LocalAssets/work/compile_xiuertest_fight_1to1.py`。这些导出脚本会写文件，只读排查时只看源码。

## 实机回归顺序

1. **七个页签**。逐关核对 `G P D S M C E` 的选中态、阵名、通关章、详情技能、动画与敌人悬停。按 `flashPos` 查原版展示格，按 `slot` 建战斗请求。第一阵的修尔示范了两种映射，`slot=2`、`flashPos=4`，项目 `1002` 对应官方 `512`。实际站位另按 V1 阵型格验证。
2. **阵型与战力**。缺阵时查引导，已有阵走 `OpenFightPrepPanel` 专属页。验证换宠、撤宠、翻页、升级、英雄技、攻击顺序与战力刷新。敌方看 `ComputeEnemyFormationPower` 及 `OfficialPower` 回退，己方查当前阵型等级与实际上阵快照。阵型要求不等于必须套用通用弹窗。
3. **往返**。`StartChallenge` 按关卡阵型发起 `CreateBattleRequestFromSave`。核对 `clear_` 加节点 ID 的首通金币 2000、`ChallengeStageIndex` 以及 `FiveKingPanel.Launch` 的返回字段。由 `WorldLoopHost` 回到 `ResumeAfterBattle`。选非首关实测胜败两次，失败仍回原页，成功先关结果框再处理进化提示。
4. **四个不同节点**。通 3 阵、重复首阵、再通第 4 阵。重复首阵不涨通关数、不再发首通奖。`HasEarnedXiuErHeart` 从节点计数判断资格，背包里无需生成「修尔之心」道具。检查缺阿修引导、有阿修取消后再进、已进化后复打。
5. **保留培养**。`TryEvolveAxiuToXiuEr` 选未放生 511，活跃背包优先，同优先级选等级高者。成功后原实例转 1002 并标记 `EvolveClaimFlagId`，检查其余阿修未改变。核对等级、天赋、星神、潜能与图鉴。

逻辑基线为 `XiuErChain_AllStagesAndTrialDuelRunInBattleV1` 和 `AxiuToXiuEr_ProgressionAndChallengeEvolutionPreserveCultivation`。静态或纯逻辑通过后仍需查布阵点击、悬停、战力变化与回流弹窗。
