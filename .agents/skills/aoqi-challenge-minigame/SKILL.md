---
name: aoqi-challenge-minigame
description: 在 Aoqi-Restart 制作、修复或验收 Flash 活动、小游戏、剧情领宠、条件进化、破阵与 Boss 挑战时使用。覆盖玩法取证、关卡依赖、里程碑发奖、战前布阵及战后回流。纯静态面板拆图或单独改精灵数值使用对应专项技能。
---

# 奥奇经典挑战与小游戏

从玩家进入活动开始，跟到退出后再进入。只讨论时给证据、分歧与建议，不改工程。修单点时只走受影响的路径。按 [AGENTS.md](../../../AGENTS.md) 守住程序集、素材和编辑器边界。

## 选择本次需要的流程

先读[现役契约](../../../docs/world/challenge-system.md)，再按**点击后实际发生的事**选择下表。混合活动允许分段使用。案例说明某一条线的选择，不给下一条线预设奖励和门槛。

| 玩家正在做什么 | 操作指南 | 已有案例 |
|---|---|---|
| 操作、计时、命中、失败、重玩 | [小游戏](references/minigame.md) | [不死星](examples/littlestrong.md) |
| 看剧情、达成资格、领取精灵 | [剧情与领宠](references/story-and-acquisition.md) | [阿修](examples/axiuget.md) |
| 选关、布阵、对战、返回原关 | [战斗挑战](references/battle-challenge.md) | [修尔](examples/xiuertest.md) |

## 开发顺序

1. [取证](references/flash-investigation.md)。分别记录原版证据、项目当前调用链、用户确认的单机化取舍和待查项。沿按钮事件追到最后一个回调。遇到配置、旧文档与入口冲突，先指出差异，避免让旧代码重新成为玩家流程。
2. [查依赖](references/integration-checklist.md)。从最终目标倒推入口、前置、关联模块与缺失资源。按需要补齐当前闭环，列出暂缓项。启动实现前，先列出影响玩法的未知数。**严禁私自篡改前置精灵的原版获取方式**（如把原版有专属小游戏/任务/挑战的精灵改成野生捕捉）：必须查清原版 Flash 活动 SWF/AS3 并按原版玩法复刻，或明确标明待复刻与用户对齐排期。
3. [定状态与结算](references/rewards-and-progression.md)。用一张表描述每个玩家状态、可见内容、操作、写档时机与重进结果。另列交互清单，覆盖子页和返回路径。小修改可只写变动行。
4. 按上表实施。优先复用已有存档、奖励、培养和战斗能力，保留原版独立外观。未经验证不要把单个案例的常量或场景行为抽成全局框架。
5. [分层验收](references/acceptance-checklist.md)。交付时区分静态检查、逻辑单测、真实 Unity 操作和未验证项。新发现的通用坑写进对应指南，实装事实改在现役契约，个例留在案例中。

## 只读巡检

从仓库根运行，Windows 可把 `python3` 换成 `python`。三个入口共用 Python 3.9+ 标准库。默认样本为当前修尔线，先看[适用范围与换样方法](references/integration-checklist.md)。

```sh
python3 .agents/skills/aoqi-challenge-minigame/scripts/audit_challenge_assets.py
python3 .agents/skills/aoqi-challenge-minigame/scripts/audit_challenge_config.py
python3 .agents/skills/aoqi-challenge-minigame/scripts/audit_challenge_dependencies.py --require-assets
```

综合巡检包含前两项。首次调查只跑综合入口即可。工具不会下载素材、改配置、启动 Unity 或写入玩家存档。不可把样本通过当成其他活动通过。
