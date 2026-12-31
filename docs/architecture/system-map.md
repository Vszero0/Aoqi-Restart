# Aoqi-Restart 全项目系统地图 (`system-map.md`)

本页记录 `Aoqi-Restart` 当前实际落地的**全模块架构、场景流转、配置总表与 Editor 构建入口**；纯战斗引擎底层规范见 [engine-architecture.md](../battle/engine-architecture.md)，存档/成长/奖励/战斗桥接契约见 [save-and-progression.md](../progression/save-and-progression.md)，外部素材包目录与脚本协议见 [asset-pipeline.md](../pipeline/asset-pipeline.md)。

---

## 1. 场景流转与全局启动链

```text
[BeforeSceneLoad] GameFlowManager (DontDestroyOnLoad 单例，自动初始化目录/配置/全量 120 宠名册)
        │
        ├── TitleScene.unity      (TitleScreenController：3 存档槽、选性别/昵称、初代御三家小爆/小酷/小蓝)
        │        │ EnterWorldWithSlot / EnterWorldWithNewSave
        │        ▼
        ├── WorldScene.unity      (WorldMapController + WorldPlayerController A* 寻路 + WorldBgmPlayer
        │        │                 + WorldPortalLayer + WorldWildPetManager + OfficialRegionMinimapController
        │        │                 + SceneNameBroadcastController + MainHudController + WorldLoopHost + 奇奇助手)
        │        │ LaunchBattleScene(BattleTransitionRequest)  [WorldBgmPlayer 自动停止场景 BGM]
        │        ▼
        └── BattleSandbox.unity   (BattleSandboxBootstrap → BattleAppCoordinator → BattleSession)
                 │                 - PendingBattle != null：战役/野外捕捉模式（带真实存档血量、等级缩放与战后结算）
                 │                 - PendingBattle == null：自由沙盒模式（预设/自定义 5v5、回放、调试）
                 └─ CompleteBattleTransition → ReturnToWorldMap → 按 ReturnSceneName 回到来源场景并恢复地图 BGM
```

- **1.0 主循环与探索闭环**：从标题选档进入 `WorldScene`，支持主城与外域 **20 个开放场景**无缝走门切图（含 10 个动态分层 FX 场景、12 个官方入场地图名播报、19 区官方区域小地图与世界大地图）。底栏提供背包/精灵图鉴/布阵/养成/地图/小地图/静音等官方交互与悬停动效，ESC 统一按层关闭弹窗、面板与地图。
- **场景交互与统一悬停招牌**：主城常驻设施（星神坛、天赋改造、精灵恢复、精灵图鉴、孵蛋器、五王挑战、道具店精灵球商店）与常驻动态 NPC（叮叮、龙迪、乐乐、乐飞、林林奇）统一使用 `WorldHoverSign` 悬浮招牌（入场展示 3 秒 + 悬停复现 + `ICanvasRaycastFilter` 精确热区）。
- **野外实景刷怪与捕捉（`WorldWildPetManager`）**：风铃路口等野外地图直接按官方 `wpconfig.xml` 坐标刷新 1:1 官方 12 帧四向行走+静止动画野怪（叠官方 `play_res.swf` 脚底阴影、`0.88` 单位/秒慢速巡逻、刷新烟雾/稀有光柱、悬停 9 帧官方原尺寸 `FightIcon` 拳头光标 + 暖金名牌）；出战阵容全 0 血时由奇奇气泡提示去医院或布阵；点击追击后拉起 `BattleSandbox` 真实捕捉战，战后可捕捉拾取入袋并完整进化。
- **统一视口**：游戏窗口保持 16:9 基准（开发期 `1440×840` / 高清 `1920×1080`），`StageAspectLock` 居中完整保留 `1920×1120`（12:7）官方 Flash 舞台不裁切。
- **任意场景直接 Play & Worktree 共享素材**：`GameFlowManager` 在 `BeforeSceneLoad` 自动自举加载/创建 `slot_1`；`ResolveExternalBasePackDir()` 默认读 `<repo>/ExternalData/packs/base`，若根目录存在被忽略的 `external_root.txt` 则自动重定向供多 worktree 零拷贝共享。

---

## 2. 模块与脚本分布 (`Assets/_Project/Scripts/`)

| 模块目录 | 所属程序集 | 核心类与职责 |
|---|---|---|
| `Core/` | `Aoqi.Core` | `BattleEngine`、`BattleState`、`EffectResolver`、`BattleEvents`、`Models`、`Rules`（纯 C# 确定性战斗引擎，零 Unity 依赖） |
| `Data/` | `Aoqi.Data` | `CatalogReader`、`RuleSetFactory`、`SaveProfileModels`、`PetProgressionService`、`BattleSaveBridge`、`RewardService`、`ItemShopService`、`QuestModels`、`QuestService`、`QuestStory`、`QuestBattleCatalog`、`QuestInteractionCatalog`、`WorldQuestNpcCatalog`、`CollectionModels`、`CollectionService`、`WorldConfigModels`、`AtlasReader`、`FrameEventsReader`、`ManifestReader`、`StrictJson` |
| `Runtime/Flow/` | `Aoqi.Runtime` | `GameFlowManager`（跨场景会话/存档/名册/战斗过渡与返回路由总控）、`WorldBgmPlayer`（地图 BGM 缓存播放、静音事件与切入战斗自动停音） |
| `Runtime/World/` | `Aoqi.Runtime` | `WorldMapController`（20 开放场景底图/碰撞遮罩/10 场景动态 FX/前景遮挡/常驻 NPC 动画图集与平滑黑场切图）、`WorldPlayerController`（点击 A* 寻路、到点回调与移动锁）、`WorldWildPetManager`（1:1 官方大世界野怪刷新 VFX、12 帧四向行走+静止动画、官方阴影、9 帧拳头光标、奇奇全灭提示与实景遇怪进战） |
| `Runtime/Collection/` | `Aoqi.Runtime` | `PetCollectionPanelController`（1:1 官方 V1 精灵图鉴、[精灵试用与战报](../battle/pet-trial.md)）、`WildCapturePanelController`（野外栖息地捕捉面板）、`BattleCaptureOverlayController`（战后捕捉透明加成/50 帧捕捉动画/5 格拾取结算）、`PetChallengePanelController`（9 大经典 Boss 独立官方挑战面板与实战往返）、`CollectionAssetStore`、`CollectionPreviewHost` |
| `Runtime/Quest/` | `Aoqi.Runtime` | `QuestPanelController`（含 `.Story` / `.SideQuests`：65/65 神迹前主线全通、111 条支线独立页签、任务战斗与轻交互桥接）、`IQuestInteractionHandler`、`WorldQuestNpcLayer`（任务 NPC 挂载与头顶 `?`/`!` 标）、`QuestAssetStore`、`QuestMoviePlayer`（H.264 MP4 `VideoPlayer` 原生播片）、`QuestTalkView`、`QuestRewardPopupView`、`QuestPreviewHost` |
| `Runtime/UI/` | `Aoqi.Runtime` | `MainHudController`（底栏、弹窗、跨面板调度、ESC 栈与事件中心）、`WorldLoopHost`（挂载主线/图鉴/野外/挑战/道具店与统一 `WorldHoverSign` 场景热区）、`ItemShopPanelController`（道具店精灵球与经验果商店）、`OfficialRegionMinimapController`（主城 18 节点与 18 外域官方小地图）、`WorldMapOverlayController`（22 片区世界大地图）、`WorldPortalLayer`（实景发光胶囊传送门）、`WorldHoverSignTrigger` / `StarAltarHint`（统一 3 秒入场+悬停招牌）、`SceneNameBroadcastController`（12 场景入场名播报）、`OfficialUiHoverEffects`（官方底栏/地图按钮悬停动效）、`StageAspectLock`、`TitleScreenController`、`PetBagPanelController`（含 `.Cultivation`）、`PetWarehousePanelController`、`TacticsPanelController`、`TalentReformPanelController`、`StarHuntPanelController`、`RewardModalController`、`QiqiAssistantController`、`PetDockMenu`、`PetAssetCache`、`RuntimeChineseFont`、战斗 HUD/布阵/结算/调试/Tooltip Presenter & View |
| `Runtime/Session/` | `Aoqi.Runtime` | `BattleSession`（沙盒/战役会话状态、10 阵型映射、MVP 统计）、`BattleLaunchConfig` |
| `Runtime/`（根） | `Aoqi.Runtime` | `BattleSandboxBootstrap`、`BattleAppCoordinator`、`BattleStageView`、`BattlePlaybackController`、`UnitActorView`、`BattleAudio`、`ExternalAssetProvider` |
| `Editor/` | `Aoqi.Editor` | `PanelPrefabWorkflow`、`Phase2WorldPanelBuilder`、`QuestPanelBuilder`、`CollectionPanelBuilder`、`WorldFlowSceneBuilder`、`SandboxSceneTool` |
| `Tests/EditMode/` | `Aoqi.Tests.EditMode` | `BattleRulesTests`、`DataTests`、`RosterSmokeTests`、`SaveProfileTests`、`PrologueInfrastructureTests`、`QuestSystemTests`、`QuestStoryTests`、`WorldQuestNpcTests`、`CollectionSystemTests`、`CultivationTests`、`StageAspectLockTests`、`WorldLoopIntegrationTests` |

---

## 3. 配置文件总表 (`Assets/_Project/Configs/` & `docs/design/`)

| 文件路径 | 消费者 | 用途 |
|---|---|---|
| `docs/design/mvp-roster.json` | `GameFlowManager` / `ExternalAssetProvider` / Tests | 15 只初代五王时代核心精灵与 Boss 基础名册 |
| `Assets/_Project/Configs/world-roster-overlay.json` | `GameFlowManager.LoadProjectCatalog()` | 大世界基础形态、初代热门线与 13 只 BOSS 克星名册叠加层（48 宠） |
| `Assets/_Project/Configs/evolution-roster-overlay.json` | `GameFlowManager.LoadProjectCatalog()` | 官方进化形态名册叠加层（57 宠；三层合并总计 **120 宠**，覆盖 20/20 官方基础属性，详见 [roster-roadmap.md](../progression/roster-roadmap.md)） |
| `Assets/_Project/Configs/stargod-classic.json`、`cultivation-items.json` | `CultivationConfigs` / `PetCultivationService` / `PetStatCalculator` | [精灵培养与战力快照](../progression/cultivation.md) |
| `Assets/_Project/Configs/pet-progression.json` | `PetProgressionService` / `GameFlowManager` | 全量 **120 宠**经验曲线、等级属性缩放、战斗经验奖励与 57 条 20/50 级官方进化链 |
| `Assets/_Project/Configs/pet-dictionary-bio.json` | `PetAssetCache.GetPetBio()` | 全量 **120 宠**官方图鉴字段（身高/体重/喜好/出生地/成长故事） |
| `Assets/_Project/Configs/world-maps.json` | `WorldMapController` / `WorldPortalLayer` / `WorldMapOverlayController` | **20 个已开放场景**（奥奇城 18 场景 + 清涧森林 `area_forest` + 风铃路口/圣兽森林/流星草原）+ 待开放外域节点定义 |
| `Assets/_Project/Configs/area-minimaps.json` | `OfficialRegionMinimapController` | 19 个官方区域小地图配置（含奥奇城 18 节点坐标与连线 + 18 张外域官方区域小地图） |
| `Assets/_Project/Configs/wild-encounters.json` | `CollectionService` / `WorldWildPetManager` / `WildCapturePanelController` | 仅保留清涧森林 3 个真实野外捕捉场景（风铃路口 `habitat_forest`、圣兽森林 `habitat_shengshouforest`、流星草原 `habitat_fallingstargrass`），已断开所有占位假栖息地 |
| `Assets/_Project/Configs/pet-collection-catalog.json` | `CollectionService` / `PetCollectionPanelController` / `ItemShopService` | 全量 **120 条图鉴词条**（含 13 只 BOSS 克星筛选）、4 种官方精灵球参数（图鉴「去获得 / GO」按钮暂锁，等待正式获取路径规划） |
| `Assets/_Project/Configs/pet-challenges.json` | `CollectionService` / `PetChallengePanelController` | 已清空所有占位假精灵挑战（`topics: []`），战神圣殿挑战入口暂锁 |
| `Assets/_Project/Configs/flash-ui-layout.json`、`phase2-ui-layout.json`、`petbag-v1-layout.json`、`tactics-1to1-layout.json`、`warehouse-v1-layout.json`、`talent-reform-layout.json`、`starhunt-layout.json` | `WorldFlowSceneBuilder` / `Phase2WorldPanelBuilder` | 1:1 官方 Flash 界面与各核心面板 Stage-Space 精确坐标配置 |
| `Assets/_Project/Configs/official-main-quests.json`、`quest-battles.json`、`quest-interactions.json`、`world-quest-npcs.json`、`quest-ui-1to1-layout.json` | `QuestService` / `QuestPanelController` / `WorldQuestNpcLayer` | 官方 65/65 神迹前主线任务、17 场任务战、21 处轻交互、大世界任务 NPC 与 1:1 任务界面配置 |
| `Assets/_Project/Configs/prologue-script.json`、`prologue-vision-roster.json` | 序章引导流程 / 五王表演战 | 9 拍序章新手引导剧本与开场五王表演战展示名册（已进入封板阶段，见 [prologue-onboarding.md](../world/prologue-onboarding.md)） |
| `Assets/_Project/Configs/battle-visual-config.json` | `BattleStageView` / `UnitActorView` | 单位战斗动画参数、受击/技能表现与演出节奏配置（见 [visual-spec.md](../battle/visual-spec.md)） |
| `Assets/_Project/Configs/pet-collection-v1-layout.json`、`boss-challenge-panels-layout.json` | `CollectionAssetStore` / `WorldLoopHost` / `CollectionPreviewHost` | 1:1 官方 V1 图鉴、战后捕捉/拾取与 9/9 Boss 独立挑战面板坐标配置 |

> **名册合并顺序**：`mvp-roster.json` → `world-roster-overlay.json` → `evolution-roster-overlay.json` → `ExternalData/packs/base/data/roster.json`（同 `id` 后者覆盖前者）。

---

## 4. Unity Editor 菜单入口清单

### Aoqi/Prefabs/ 与 WorldScene 安装（现役推荐工作流）

**Bootstrap Once → Freeze Prefab → Hand-Polish**。六个独立面板已冻结至 `Assets/_Project/Prefabs/UI/`（`OfficialPetBagPanel`、`OfficialPetWarehousePanel`、`OfficialTacticsPanel`、`OfficialTalentReformPanel`、`OfficialStarHuntPanel`、`OfficialRewardModal`），日常视觉微调请直接在 Prefab Mode 中进行；`WorldLoopHost.prefab` 负责运行时装载任务、收集、道具店与场景悬浮招牌。

| `Aoqi/Prefabs/` 子菜单 | 作用 |
|---|---|
| `0. One-Click Setup: Slim Prefabs + 1.0 Closed Loop` | 首次推荐。依次转换、安装、保存并校验 |
| `1. Convert WorldScene Panels to Prefabs (Safe Slimming)` | 提取六个面板，已有同名 Prefab 时跳过 |
| `2. Install 1.0 Closed-Loop World Integration (Quest + Collection)` | 同步 Sprite 导入器、安装宿主与圣殿入口，设置构建顺序 Title/World/Battle = 0/1/2 |
| `Validate All UI Prefabs & WorldScene Bindings` | 校验七个 Prefab、场景实例、缓存、HUD 与构建顺序 |
| `Rebuild Single Prefab (Bootstrap Overwrite)/…` | 确认后按配置覆写单个面板（会丢失手工调整，慎用） |

### 独立预览与工具菜单
- `Aoqi/World Flow/Update Collection Preview Scene (1:1 Official)` / `Update Quest Preview Scene (1:1 Official)`
- `Aoqi/Setup Permanent BattleSandbox Scene` / `Aoqi/Validate External Base Pack` / `Aoqi/Open ExternalData Folder`
- **危险覆写菜单（勿轻易调用）**：`Aoqi/Tools (Danger - Overwrite)/Rebuild 1:1 Official Title & World Scenes`

---

## 5. 专项设计文档索引
- **人物纸片人系统定稿（一代魔模 / 飞行 / 坐骑 V1 / 奇奇与跟随宠 / 人物面板 A）**：[paperdoll-system.md](../world/paperdoll-system.md)
- **序章新手引导与前期闭环定稿**：[prologue-onboarding.md](../world/prologue-onboarding.md)
- **序章后首个自由玩法**：[王者之路 · 第一页](../world/kingroad-page1.md)。优先验证普通七关的 M1 战斗可读性、M2 调阵收益、M3 精灵替代性与 M4 培养兑换。关卡表 `kingroad-stages.json` 和玩法 UI 待接入，暂不列入现有配置清单。精英、英雄及战斗实验室均属后续规划。
- **挑战系统与经典小游戏调研**：[challenge-system.md](../world/challenge-system.md)。汇总五王/王者之路/经典精灵与爬塔/经典小游戏官方资源、34 套提取的官方 9 宫格敌方阵容、`70xxx` 大 BOSS 形态单机化方案与「表现层定制 + 底层通用」双层架构。
- **培养与战力快照架构**：[cultivation.md](../progression/cultivation.md)
- **存档与成长契约**：[save-and-progression.md](../progression/save-and-progression.md)
- **战斗引擎、规则与视觉演出**：[engine-architecture.md](../battle/engine-architecture.md)、[rules.md](../battle/rules.md)、[visual-spec.md](../battle/visual-spec.md)
- **精灵蓝图、1.0 精选 120 宠与路线 B**：[roster-roadmap.md](../progression/roster-roadmap.md)
- **精灵名册契约**：[roster-contract.md](../progression/roster-contract.md)
