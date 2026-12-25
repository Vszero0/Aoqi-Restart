# Aoqi-Restart 文档总索引

《奥奇传说》初代五王时代（2012–2013）单机同人重制项目设计文档库，按**架构 / 战斗 / 养成与存档 / 大世界与玩法 / 素材管线**五大模块分类维护。

---

## 目录导航

### 1. 全局架构 (`architecture/`)
- [system-map.md](./architecture/system-map.md) — 全项目模块地图、场景流转、配置文件总表与 Unity Editor / Prefab 工作流清单

### 2. 战斗系统 (`battle/`)
- [engine-architecture.md](./battle/engine-architecture.md) — `Aoqi.Core` 纯 C# 战斗引擎类关系、程序集边界、xorshift32 RNG 约定、事件头与回放指纹规范
- [rules.md](./battle/rules.md) — 3×3 九宫格、阵型、先手队列、气势超杀、攻防/职业/属性克制与状态结算规则
- [visual-spec.md](./battle/visual-spec.md) — 官方 Flash 战斗演出规范与本地改造蓝图（暴击红边、蓄力光爆、5 级大招体系、多段连击、顶栏出手顺序、九宫格站位密度与动效细节）

### 3. 养成、存档与名册 (`progression/`)
- [save-and-progression.md](./progression/save-and-progression.md) — 存档 Schema v2（`PlayerSaveProfile`）、背包/仓库/阵型不变量、原子发奖、进化与战斗往返桥接契约
- [cultivation.md](./progression/cultivation.md) — 精灵培养数值架构（等级/经验池、天赋、经典星神、猎星与战力快照公式）
- [roster-contract.md](./progression/roster-contract.md) — 精灵名册三层合并架构、`CatalogReader` 严格校验契约与技能效果原语表

### 4. 大世界与玩法 (`world/`)
- [prologue-onboarding.md](./world/prologue-onboarding.md) — 5–10 分钟序章新手引导与前期玩法闭环设计定稿（9 拍状态机、三线教学战校验与素材清单）

### 5. 素材与构建管线 (`pipeline/`)
- [asset-pipeline.md](./pipeline/asset-pipeline.md) — `ExternalData` 三层外部素材管线、Flash 第一权威源约定、图集帧事件协议与防误传安全门

---

## 数据文件保留说明
- `docs/design/mvp-roster.json` 由 `GameFlowManager`、`SandboxSceneTool`、`RosterSmokeTests` 与离线脚本按原路径直读，**保留原位不动**以维持运行期与测试兼容。
