# 阿修塔 · PK 按钮实际播放漫画

`aoqi_square ↔ wuwangsquare ↔ axiutower`，点击 `axiu_get`。对照[控制器与 FiveKingPanel 基类](../../../../Assets/_Project/Scripts/Runtime/Challenge/AxiuGetPanelController.cs)、[布局](../../../../Assets/_Project/Configs/axiuget-1to1-layout.json)和[链配置](../../../../Assets/_Project/Configs/challenges/xiuer-chain.json)。

## 漫画边缘错位时查哪里

在 `LocalAssets/raw/aoqi-flash/challenges/five_kings/` 区分 `interactext__axiuget__axiuget.swf`、面板与三份漫画资源。PK 用 `interactext__axiuget__comic__comic2_res.swf`。本地导出脚本 `LocalAssets/work/compile_axiuget_comic2_1to1.py` 若存在，可核对该版本 Sprite 335。将翻页与关闭按钮从底图分离，三页都按舞台原点导出，布局均为 `(0,0,1920,1120)`。逐页按可见边缘裁切会导致翻页漂移。检查父遮罩和实际按钮热区，不能只看底图。

## 从入口到领取

| 玩家操作 | 项目调用 | 回归观察 |
|---|---|---|
| 看故事 | `btn_story → bg_story_comic` | 关闭后仍未完成 PK |
| 缺前置点 PK 或未完成时尝试领宠 | `OpenHintPanel → OnGoToBusixing` | 提示可取消或直达星树禁地。只有 598、599 或已放生的 600 均不满足 |
| 满足条件点 PK | `HasOwnedBusixing → OpenComic2` | 背包或仓库的 600 有效。1584、1818、1819 是兼容 ID，不能据此扩充时代名册 |
| 漫画翻页 | `comic2_p1/p2/p3` 与 `RectMask2D` | 对照整张漫画外围、遮罩和层级，防止黑边、露底和翻页残留。前两页退出、回退不写档 |
| 点末页关闭 | `TryCompleteAxiuPkComic → SaveActive → Dismiss → Refresh` | 重新校验前置并标记 `AxiuGet.NodeId`，此时可以领取，尚未发宠 |
| 领宠 | `TryClaimAxiu → AcquirePet → SaveActive` | 检查节点与 `ClaimFlagId`。获得 Lv.30 阿修 511，确认图鉴、真实去向和读档防重 |
| 关闭获得框 | `ShowNextTask → Switch` | 下一任务确认后切到修尔。检查是否有残留遮罩、消息或重复跳转 |

**历史陷阱**　`TrialDuel`、`axiuget_pk_budisi`、两队数据及 `XiuErChain_AllStagesAndTrialDuelRunInBattleV1` 证明试用战配置可以跑。现役 PK 按钮全程没有 Launch。勿据此增加战斗、扣血或另设胜利门槛。核对 `AxiuGet_OfficialFlow_RequiresOwnedBusixingAndUnlocksViaComic`，再实点两个漫画入口。
