# Aoqi-Restart

基于 **Unity 2022.3 (2D URP)** 开发的《奥奇传说》**经典基础属性时代（无神属）**单机同人重制项目。

> [!IMPORTANT]
> **版权与素材隔离声明**  
> 本仓库**仅包含开源程序源码、纯文本设计文档、数据结构规范与极简测试占位资源**，不包含任何《奥奇传说》官方版权美术、音频或商业数据资源。  
> 所有本地外部素材均存放于被 `.gitignore` 严格忽略的 `LocalAssets/` 与 `ExternalData/` 目录中，在运行时动态加载。

---

## 核心特性

- **确定性 3×3 九宫格战斗核心（`Aoqi.Core`）**：纯 C#（零 `UnityEngine` 依赖），10 大经典阵型、双方总速度定先手、气势超杀、双攻防/职业/属性克制/Buff/DOT/被动原语数据驱动，支持 EditMode 单测与确定性回放校验。
- **1:1 官方 Flash 大世界与探索循环**：标题选档、20 个已开放主城与野外场景（动态分层 FX、入场名播报、19 区官方小地图、统一悬浮招牌交互与 NPC、风铃路口 1:1 官方野怪刷新与实景捕捉）。
- **养成、收集与任务闭环**：当前已实装 54 宠名册与进化链（1.0 精选目标 120 宠，详见 `docs/progression/roster-roadmap.md`）、精灵背包/仓库/布阵/天赋改造/猎星星神、道具店精灵球商店、39 条图鉴与 9 大 Boss 挑战面板、65/65 神迹前主线剧情任务底座与序章引导设施。

---

## 目录结构

```text
Aoqi-Restart/
├── AGENTS.md                        # Agent 协作铁律与知识索引
├── .agents/skills/                  # 项目专项 Skill（场景/UI面板/素材管线/战斗数值/编译验证/会话交接）
├── docs/                            # 按模块分类的设计文档（architecture/battle/progression/world/pipeline，索引见 docs/README.md）
├── LocalAssets/                     # [Git 忽略] 官方原始冷库（raw/）与离线加工脚本（work/）
├── ExternalData/packs/base/         # [Git 忽略] Unity 运行时动态加载的标准外部表现包
└── Assets/_Project/
    ├── Scripts/
    │   ├── Core/                    # Aoqi.Core（纯 C# 确定性战斗引擎）
    │   ├── Data/                    # Aoqi.Data（JSON 配置、存档、成长、任务、商店与战斗桥接）
    │   ├── Runtime/                 # Aoqi.Runtime（大世界、野怪、HUD/面板、战斗表现与素材加载）
    │   └── Editor/                  # Aoqi.Editor（Prefab 工作流、预览场景与校验工具）
    ├── Tests/EditMode/              # Aoqi.Tests.EditMode（NUnit 单元测试，支持无侵入 Roslyn+Mono 秒跑）
    ├── Configs/                     # 纯文本游戏与 UI 布局配置 JSON
    ├── Prefabs/UI/                  # 冻结可手工打磨的官方 UI Prefab
    └── Scenes/                      # TitleScene / WorldScene / BattleSandbox 等场景
```

---

## 开发环境

- **Unity**：`2022.3.62f2`（2D URP）
- **依赖包**：`com.unity.nuget.newtonsoft-json`、`com.unity.test-framework`、`com.unity.textmeshpro`
- **无侵入编译与单测**：`powershell -NoProfile -ExecutionPolicy Bypass -File ".agents/skills/aoqi-codex-and-verify/scripts/verify_unity_build.ps1"`
