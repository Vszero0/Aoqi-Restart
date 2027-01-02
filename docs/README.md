# Aoqi-Restart 文档总索引

《奥奇传说》**经典基础属性 + 初代五大神属性时代（止步于 2016 超神/神职之前）**单机同人重制项目设计文档库，按**架构 / 战斗 / 养成与存档 / 大世界与玩法 / 素材管线**五大模块分类维护。

---

## 目录导航

### 1. 全局架构 (`architecture/`)
- [project-vision.md](./architecture/project-vision.md) — **项目顶层定位与总纲（SSOT）**：时代边界、四项红线、核心玩法闭环骨架、挑战驱动扩张原则与 M0–M5 里程碑
- [system-map.md](./architecture/system-map.md) — 全项目系统地图：场景流转、脚本与测试分布、`Configs/` 配置总表与 Unity Editor / Prefab 工作流

### 2. 战斗系统 (`battle/`)
- [engine-architecture.md](./battle/engine-architecture.md) — `Aoqi.Core` 双引擎架构（现役 `BattleEngineV1` + 兼容旧 `BattleEngine`）、程序集边界、xorshift32 RNG 约定与回放指纹规范
- [rules.md](./battle/rules.md) — 经典基础 + 初代神属性时代战斗规则 v2（九宫格、10 阵型、25×25 克制矩阵、6 基础 + 英雄/召唤师职业、官方数值公式、Boss 剥离与 V1 迁移口径）
- [classic-skills-v1.md](./battle/classic-skills-v1.md) — `CultivationV1` 经典精灵普攻/超杀结算、项目校准参数、战后血量回写与确定性回放验收记录
- [pet-trial.md](./battle/pet-trial.md) — 图鉴精灵试用系统（1v1 / 3v3 / 5v5 / 3v1 首领体验、单体首领显示参数、详尽战报统计与无副作用沙盒回退）
- [visual-spec.md](./battle/visual-spec.md) — 战斗反馈 P0–P4 收尾基线（Flash 证据、25 fps 动作、判定字与连击、震屏和红边、作者新增音效、Unity 验收样例）

### 3. 养成、存档与名册 (`progression/`)
- [精灵培养体系 v1](./progression/精灵培养体系v1.md) — **现役默认培养与战斗数值基线（已实装）**：四线养成（等级/天赋/星神/潜能）、25×25 克制矩阵、战力公式、战斗契约与迁移规范
- [save-and-progression.md](./progression/save-and-progression.md) — 存档 Schema v2（`PlayerSaveProfile` 含培养 V1 / 纸片人 / 序章 / 挑战进度）、背包仓库阵型不变量、原子发奖与 `BattleV1Bridge` 战斗往返契约
- [roster-roadmap.md](./progression/roster-roadmap.md) — 经典基础 + 初代神属性时代精灵蓝图、1.0 精选 120 宠基线、挑战驱动新增追踪（120 → 146 宠）与 1.1–1.5 扩充路线图
- [roster-contract.md](./progression/roster-contract.md) — 精灵名册合并架构、25 属性 `CatalogReader` 严格校验契约、overlay 与 `cultivation-v1/` 双表边界与 Boss 覆写规范
- [cultivation.md](./progression/cultivation.md) — 历史参照（路线 B 初代培养口径与数值校准基线，供旧测试/回放对照）

### 4. 大世界与玩法 (`world/`)
- [prologue-onboarding.md](./world/prologue-onboarding.md) — 5–10 分钟序章新手引导与前期闭环（9 拍状态机、三线教学战校验、Beat 4 实景奇奇联动与素材清单，已实装验收态）
- [paperdoll-system.md](./world/paperdoll-system.md) — 人物纸片人系统定稿（一代经典魔模、飞行穿障、坐骑 V1、4 系施法、7 表情、奇奇+跟随宠双伙伴、人物卡 5 页签、平滑寻路与四层 Y-Sort，Phase 1 已实装）
- [challenge-system.md](./world/challenge-system.md) — 挑战系统与小游戏调研、已落地的 `ChallengeCore` 通用底座 + `PreBattlePrepModal`、小五王修尔线与星树禁地小不/不死星实装契约、34 套官方敌阵与后续扩展路线
- [kingroad-page1.md](./world/kingroad-page1.md) — 王者之路 · 第一页（普通 7 关破阵与勋章换蛋设计；官方 UI 预览外壳已接入，破阵战斗与 5 守关宠待接 `ChallengeCore`）

### 5. 素材与构建管线 (`pipeline/`)
- [asset-pipeline.md](./pipeline/asset-pipeline.md) — `ExternalData` 三层外部素材管线、Flash 第一权威源约定、资产总控台（含战斗调校/挑战/纸片人/Syncthing 同步面板）、图集帧事件协议与防误传安全门

---

## 数据文件保留说明
- `docs/design/mvp-roster.json` 由 `GameFlowManager`、`SandboxSceneTool`、`RosterSmokeTests` 与离线脚本按原路径直读，**保留原位不动**以维持运行期与测试兼容。
