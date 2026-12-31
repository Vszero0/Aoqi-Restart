# Aoqi-Restart 文档总索引

《奥奇传说》**经典基础属性 + 初代五大神属性时代（止步于 2016 超神/神职之前）**单机同人重制项目设计文档库，按**架构 / 战斗 / 养成与存档 / 大世界与玩法 / 素材管线**五大模块分类维护。

---

## 目录导航

### 1. 全局架构 (`architecture/`)
- [system-map.md](./architecture/system-map.md) — 全项目模块地图、场景流转、配置文件总表、Editor / Prefab 工作流与王者之路接入进度

### 2. 战斗系统 (`battle/`)
- [engine-architecture.md](./battle/engine-architecture.md) — `Aoqi.Core` 纯 C# 战斗引擎类关系、程序集边界、xorshift32 RNG 约定、事件头与回放指纹规范
- [rules.md](./battle/rules.md) — 经典基础 + 初代神属性时代战斗规则 v2（九宫格、10 阵型、20 基础 + 5 初代神属性克制矩阵、6 基础职业、官方数值公式、Boss 剥离与关卡平衡验证边界）
- [visual-spec.md](./battle/visual-spec.md) — 官方 Flash 战斗演出规范与表现层 5 模块解耦/大瘦身架构（暴击红边、蓄力光爆、5 级大招体系、多段连击、顶栏出手顺序与正式战场瘦身规范）

### 3. 养成、存档与名册 (`progression/`)
- [roster-roadmap.md](./progression/roster-roadmap.md) — 经典基础 + 初代神属性时代精灵蓝图、1.0 精选 120 宠与挑战驱动查漏补缺路线图
- [save-and-progression.md](./progression/save-and-progression.md) — 存档 Schema v2（`PlayerSaveProfile`）、背包/仓库/阵型不变量、原子发奖、进化与战斗往返桥接契约
- [cultivation.md](./progression/cultivation.md) — 等级与经验池、8 维天赋、经典星神、猎星、官方数值接管规划与新宠追赶成本实测
- [精灵培养体系 v1](./progression/精灵培养体系v1.md) — 目标规范（尚未实施），含四线养成、战力公式、战斗契约、实宠验算与迁移清单
- [roster-contract.md](./progression/roster-contract.md) — 精灵名册合并架构、官方 `petdata` 生成契约、`CatalogReader` 校验与 `EncounterOverride` Boss 覆写规范

### 4. 大世界与玩法 (`world/`)
- [prologue-onboarding.md](./world/prologue-onboarding.md) — 5–10 分钟序章新手引导与前期玩法闭环设计定稿（9 拍状态机、三线教学战校验与素材清单）
- [kingroad-page1.md](./world/kingroad-page1.md) — 序章后首个自由玩法「王者之路 · 第一页」。普通七关破阵、勋章兑换与 M1–M4 实测，另列多难度复玩规划和战斗实验室启动条件
- [challenge-system.md](./world/challenge-system.md) — 五王、王者之路、经典精灵/爬塔与经典小游戏官方资源调研、提取的官方 9 宫格敌阵清单、大 BOSS 形态单机化方案与「表现层定制 + 底层通用」架构草案

### 5. 素材与构建管线 (`pipeline/`)
- [asset-pipeline.md](./pipeline/asset-pipeline.md) — `ExternalData` 三层外部素材管线、Flash 第一权威源约定、图集帧事件协议与防误传安全门

---

## 数据文件保留说明
- `docs/design/mvp-roster.json` 由 `GameFlowManager`、`SandboxSceneTool`、`RosterSmokeTests` 与离线脚本按原路径直读，**保留原位不动**以维持运行期与测试兼容。
