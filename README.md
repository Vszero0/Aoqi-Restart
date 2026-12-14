# Aoqi-Restart

基于 **Unity 2022.3 (2D URP)** 开发的《奥奇传说》**初代五王时代（2012–2013）**单机同人重制项目。

> [!IMPORTANT]
> **版权与素材隔离声明**  
> 本仓库**仅包含开源程序源码、纯文本设计文档、数据结构规范与极简测试占位资源**，不包含任何《奥奇传说》官方版权美术、音频或商业数据资源。  
> 所有本地外部素材均存放于被 `.gitignore` 严格忽略的 `LocalAssets/` 或 `Assets/StreamingAssets/External/` 目录中，在运行时动态加载。

---

## 核心目标（MVP · 切片 A：初代五王时代）

- **战斗核心**：3×3 九宫格布阵（每方最多 5 宠）、6 大经典阵型（物攻/魔攻/格挡/暴击/闪避/命中）、双方总速度定先手、站位交替出手、气势系统（初始 50 / 满 100 释放超杀）、普攻/超杀双攻防结算、基础职业与属性克制。
- **架构原则**：
  - `Aoqi.Core` 为**纯 C#**（零 `UnityEngine` 依赖），支持确定性战斗结算与 EditMode 单元测试秒跑。
  - 技能与数值采用**数据驱动（JSON 配置 + 效果原语）**，避免硬编码，天然支持后续 Mod / 破阵关卡扩展。
  - 美术表现层通过外部目录动态读取 Spine / PNG 序列帧与帧事件配置，与源码完全解耦。

---

## 目录结构

```text
Aoqi-Restart/
├── docs/design/                     # 战斗规则、MVP精灵数据、素材管线与架构设计文档
├── LocalAssets/                     # [Git 忽略] 本地原始素材提取/缓存目录
├── Assets/
│   ├── _Project/
│   │   ├── Scripts/
│   │   │   ├── Core/                # Aoqi.Core（纯 C# 战斗引擎，无 Unity 依赖）
│   │   │   ├── Data/                # Aoqi.Data（JSON/CSV 数据模型与加载器）
│   │   │   ├── Runtime/             # Aoqi.Runtime（Unity 表现层、战斗回放与外部素材加载）
│   │   │   └── Editor/              # Aoqi.Editor（Unity 编辑器辅助工具）
│   │   ├── Tests/EditMode/          # Aoqi.Tests.EditMode（纯 C# 战斗规则单元测试）
│   │   ├── Configs/                 # 内置示例配置（占位/测试）
│   │   ├── Scenes/                  # Unity 场景
│   │   ├── Prefabs/                 # 预制体
│   │   └── ArtPlaceholder/          # 开源占位美术
│   └── StreamingAssets/External/    # [Git 忽略] 运行时外部素材包与 Mod 挂载目录
```

---

## 开发环境

- **Unity**：`2022.3.62f2`（2D URP）
- **依赖包**：`com.unity.nuget.newtonsoft-json`、`com.unity.test-framework`、`com.unity.textmeshpro`
