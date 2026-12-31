# Aoqi-Restart

基于 **Unity 2022.3.62f2 (2D URP)** 开发的《奥奇传说》**经典基础属性 + 初代五大神属性时代（止步 2016 超神/神职之前）**开源单机同人重制项目。顶层定位与路线总纲见 [docs/architecture/project-vision.md](./docs/architecture/project-vision.md)。

> [!IMPORTANT]
> **版权与素材隔离声明**  
> 本仓库**仅包含开源程序源码、纯文本设计文档、数据结构规范与极简占位/字体资源**，不包含任何《奥奇传说》官方版权美术、音频或商业数据资源。  
> 所有本地外部素材均存放于被 `.gitignore` 严格忽略的 `LocalAssets/` 与 `ExternalData/` 目录中，在运行时动态加载。

---

## 核心特性

- **确定性 3×3 九宫格战斗核心（`Aoqi.Core` · `BattleEngineV1`）**：纯 C#（零 `UnityEngine` 依赖），10 大经典阵型、**25×25 官方属性克制矩阵（20 基础属性 + 神草/神水/神火/神暗/神光）**、6 基础职业（预留英雄/召唤师）、气势超杀、36 潜能与经典技能结算；支持图鉴内任意精灵的 **1v1/3v3/5v5/3v1 精灵试用与详细战报**、可视化战斗反馈调校与确定性回放。
- **精灵培养体系 v1（四线经典养成，无学习力）**：基于官方 `petdata` 种族值公式，完整实装 **等级与进化（146 宠名册 / 60 进化链 / 149 条 V1 培养配置）**、**8 维天赋洗练（封顶王者无敌）**、**经典星神猎星/推荐/吞噬预览** 与 **基础属性潜能**，配合统一战力横幅与战前准备弹窗（`PreBattlePrepModal`）。
- **1:1 官方 Flash 大世界与人物纸片人系统**：标题 3 档位、9 拍序章新手引导、**24 个开放主城与野外场景**（含五王圣殿、阿修塔、星树禁地、星神秘境与清涧森林 3 野外捕捉区，支持动态分层 FX、12 场景入场播报、19 区官方小地图、统一 `WorldHoverSign` 悬浮招牌与 12 帧实景行走野怪捕捉）；实装**一代经典魔模纸片人**（换装、飞行穿障、V1 坐骑、4 系魔法施法、7 款表情、实景奇奇 + 跟随精灵双伙伴、人物卡 5 页签、120×70 平滑寻路与四层 Y-Sort 遮挡）。
- **挑战驱动内容闭环与主线任务**：65/65 神迹前主线与 111 条支线底座；落地 `ChallengeCore` 通用挑战底座并打通首条小五王线（**星树禁地小不/不死星小游戏 → 阿修获取试炼 → 修尔的考验 7 大经典全明星阵无损进化修尔**），并接入**王者之路第一页**官方 UI 外壳。
- **跨平台工程与资产总控台**：支持 Windows / macOS 双机协作（Git 代码 + Syncthing 同步外部素材）、内置离线 HTML **资产总控台**（总览 / 战斗表现调校 / 挑战查阵 / 纸片人试衣沙盒 / Syncthing 同步管理面板）与无侵入秒跑编译单测脚本。

---

## 目录结构

```text
Aoqi-Restart/
├── AGENTS.md                        # Agent 协作铁律与知识索引（Antigravity / Codex CLI 共用）
├── .agents/skills/                  # 项目专项 Skill（场景/UI面板/素材管线与总控台/战斗数值/编译验证/会话交接）
├── docs/                            # 按模块分类的设计文档（architecture/battle/progression/world/pipeline，索引见 docs/README.md）
├── LocalAssets/                     # [Git 忽略] 官方原始冷库（raw/）、离线加工脚本（work/）与资产总控台（asset_hub/）
├── ExternalData/packs/base/         # [Git 忽略] Unity 运行时动态加载的标准外部表现包
└── Assets/_Project/
    ├── Scripts/
    │   ├── Core/                    # Aoqi.Core（纯 C# 确定性战斗引擎 BattleEngineV1 & 兼容旧引擎）
    │   ├── Data/                    # Aoqi.Data（培养 V1、挑战底座、纸片人、精灵试用、存档、任务、大世界寻路与深度排序）
    │   ├── Runtime/                 # Aoqi.Runtime（大世界、纸片人、挑战、王者之路、图鉴试用、主线、HUD 与战斗表现）
    │   └── Editor/                  # Aoqi.Editor（Prefab 工作流、悬浮招牌烘焙器、预览场景与校验工具）
    ├── Tests/EditMode/              # Aoqi.Tests.EditMode（25 个 NUnit 测试套件，支持无侵入 Roslyn+Mono 秒跑）
    ├── Configs/                     # 纯文本游戏配置、cultivation-v1/、challenges/ 与 1:1 UI 布局 JSON
    ├── Prefabs/UI/                  # 冻结可手工打磨的官方 UI Prefab
    └── Scenes/                      # TitleScene / WorldScene / BattleSandbox / CollectionPreview / QuestPreview
```

---

## 开发环境与快速验证

- **Unity**：`2022.3.62f2`（2D URP，Windows / macOS）
- **依赖包**：`com.unity.nuget.newtonsoft-json`、`com.unity.test-framework`、`com.unity.textmeshpro`
- **无侵入编译与全量 EditMode 单测（Win / macOS 通用）**：
  ```bash
  python .agents/skills/aoqi-codex-and-verify/scripts/verify_unity_build.py
  ```
- **双机素材同步指南**：见 [.agents/skills/aoqi-asset-pipeline/references/syncthing-setup.md](./.agents/skills/aoqi-asset-pipeline/references/syncthing-setup.md)
