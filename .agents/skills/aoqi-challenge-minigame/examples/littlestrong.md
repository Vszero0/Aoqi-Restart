# 星树禁地 · 小不与不死星

从 `mijing` 双向进入 `xingshenjiejindi`，点击 `littlestrong`。另测从阿修提示直达。对照 [控制器](../../../../Assets/_Project/Scripts/Runtime/Challenge/LittleStrongMinigameController.cs)、[布局](../../../../Assets/_Project/Configs/littlestrong-1to1-layout.json)和 [Data 服务](../../../../Assets/_Project/Scripts/Data/ChallengeCoreService.cs)。

原包索引在 `LocalAssets/raw/aoqi-flash/challenges/minigames/`。分别查 `interactext__littlestrong__littlestrong.swf` 与同名 `_res.swf`，把计时、交互代码与角色片段分开核对。下列数字记录当前 Unity 行为。

## 先把一局玩对

- 角色偏小或脚底跳动时，叠图检查场地、父级缩放、片段 pivot 和裁边。当前 1920×1120 舞台的主角在 `(980,648)`，`CreateActor` 传入 `2f`，怪物使用默认比例。画圈判定也围绕这个点。主角、三类怪物、技能演示各读自己的帧率。对照血条、能量满、出怪、受击、死亡与倒计时，不能拿首帧静图判断手感。
- `TrackCircle` 检查局部坐标下连续同向过象限，测顺逆时针、快速跨区和来回抖动。攻击中只能排队一次。`TickEnemy` 用 `attackId/LastHit` 防止多帧重复命中同一敌人。再测必杀按钮与空格、暂停确认后恢复、最后一刻血量归零。当前一局 60 秒，`Update` 将每步限制在 0.1 秒，卡顿时对照游戏计时与墙钟时间。计时结束时仍存活才胜。
- `Finish` 只是展示结果。确认和叉号都走该局 `resultAction`，胜利走 `Claim → RecordLittleStrongWin → SaveActive`，失败返回。另按 ESC 和连点确认，检查只结算一次。重开不能继承上一局排队攻击。

## 三胜获得小不，五胜获得解封资格

| 结算 | 实际变化 | 容易漏掉的复测 |
|---|---|---|
| 1、2 胜 | 分别大经验果 ×1、×2 | 自动发，悬停查已发放，检查单件奖励框 |
| 3 胜 | Lv.10 小不 `598`，一次 | 专属获得页 → 经典获得框 → 引导，核对背包满时的真实去向与头像清晰度 |
| 4 胜 | 大经验果 ×2、金币 100 | 两种奖励一起显示，不重复领取 |
| 5 胜 | 记满五个 `littlestrong_win_N`，提示解封 | 只有 598 时保留资格。先检查仓库取出与背包培养两种引导。升到 Lv.30 变为 599 后重进，`OnOpened` 再打开解封 |
| 第 6 胜起 | 每胜大经验果 ×1、金币 150 | 未解封也可复玩，进度仍封顶 5，败局不发 |

`UnlockedStarSkill` 是该次结算反馈。真正成功要看 `TryUnlockLittleStrongStarSkill` 将未放生的 `599` 原实例进化为 `600` 并写 `littlestrong_star_skill_unlocked`。检查先升级后五胜、先五胜再升级和取消后重进。`GrantLittleStrongStar` 用独立标记防重复，赠长生诀 `18`。已装备同种或无可用槽时留库存，检查旧档补发不重复。

逻辑基线见 `LittleStrong_OfficialMilestones_GrantBusixingOnThirdWin`。手势、缩放、奖励框顺序需另做实机检查。
