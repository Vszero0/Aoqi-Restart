# Aoqi-Restart 全项目系统地图 (`system-map.md`)

本页记录 `Aoqi-Restart` 当前实际落地的**全模块架构、场景流转、脚本与测试分布、配置总表与 Editor 构建入口**；项目顶层定位与路线总纲见 [project-vision.md](./project-vision.md)，战斗引擎底层规范见 [engine-architecture.md](../battle/engine-architecture.md)，存档与战斗桥接契约见 [save-and-progression.md](../progression/save-and-progression.md)，外部素材与资产总控台协议见 [asset-pipeline.md](../pipeline/asset-pipeline.md)。

---

## 1. 场景流转与全局启动链

```text
[BeforeSceneLoad] GameFlowManager (DontDestroyOnLoad 单例，自动初始化目录/配置/146 宠名册 + 149 条培养 V1 表)
        │
        ├── TitleScene.unity      (TitleScreenController：3 存档槽、选性别/昵称、官方封面动效与画面设置入口)
        │        │ EnterWorldWithSlot / EnterWorldWithNewSave（新档进入 9 拍序章，支持断点续接）
        │        ▼
        ├── WorldScene.unity      (WorldMapController + WorldPlayerController/WorldPaperdollView + WorldCompanionLayer
        │        │                 + WorldGridPathfinder + WorldDepthSort + WorldBgmPlayer + WorldPortalLayer
        │        │                 + WorldWildPetManager + OfficialRegionMinimapController + SceneNameBroadcastController
        │        │                 + MainHudController + WorldLoopHost + 奇奇助手 + 挑战/纸片人/培养/任务/图鉴面板)
        │        │ LaunchBattleScene(BattleTransitionRequest)  [SceneLoadingOverlay 切换加载样式；WorldBgmPlayer 自动停音]
        │        ▼
        └── BattleSandbox.unity   (BattleSandboxBootstrap → BattleAppCoordinator → BattleSession)
                 │                 - PendingBattle != null：战役/挑战/任务/野外捕捉/图鉴试用模式（默认走 BattleEngineV1；序章教学战走兼容旧引擎）
                 │                 - PendingBattle == null：自由沙盒模式（预设/自定义 5v5、回放、调试）
                 └─ CompleteBattleTransition → ReturnToWorldMap → 按 ReturnSceneName 回到来源场景并恢复地图 BGM
```

- **大世界探索与场景体系（24 个开放场景）**：覆盖奥奇城 18 个经典主城/室内场景（含奥奇广场、商业街、星神馆、精灵医院、精灵中心、战神圣殿、召唤圣地、星光大道、中心大道、道具店、服装店、奥奇银行、奥奇学院、战术教室、图书馆、妙妙集市、炼金工坊、星神秘境）、新增 3 个挑战主题场景（**星树禁地 `xingshenjiejindi`、五王圣殿 `wuwangsquare`、阿修塔 `axiutower`**）以及清涧森林 3 个真实野外捕捉区（**风铃路口、圣兽森林、流星草原**）。配备分层动态 FX、12 场景入场名播报、19 区官方小地图、统一 `WorldHoverSign` 悬浮招牌与 `120×70` 平滑网格寻路 + 四层 `WorldDepthSort` 深度排序。
- **人物纸片人与双伙伴同屏**：主角采用一代经典魔模纸片人，支持 356 套 2× 高清装扮、飞行直线穿障（室内自动降落）、27 只 V1 经典坐骑、4 系魔法施法弹道、7 款头顶表情、肩侧实景奇奇 + 身后跟随宠双伙伴同屏，以及方案 A 人物卡 5 页签（档案/装扮/坐骑/伙伴/道具背包）。
- **四线培养 V1、图鉴试用与挑战闭环**：默认采用 `CultivationV1`（等级进化 / 8 维天赋 / 经典星神猎星与推荐吞噬 / 36 潜能 + 25×25 属性矩阵）；图鉴内支持任意精灵 4 种预设场景试用与战报；`ChallengeCore` + `PreBattlePrepModal` 已打通**星树禁地小不/不死星小游戏 → 阿修获取试炼 → 修尔的考验 7 阵进化修尔**完整闭环，并接入**王者之路第一页**官方 UI 外壳。
- **统一视口与跨平台共享素材**：游戏窗口保持现代 16:9 基准（配备 `DisplaySettingsModal` 画面设置与 `SceneLoadingOverlay` 加载样式切换），`StageAspectLock` 居中完整保留 `1920×1120` 官方 Flash 舞台；`GameFlowManager.ResolveExternalBasePackDir()` 默认读 `<repo>/ExternalData/packs/base`，根目录存在 `external_root.txt` 时自动重定向供多 worktree 零拷贝共享。

---

## 2. 模块、脚本与测试分布 (`Assets/_Project/`)

| 目录 | 所属程序集 | 核心类与职责 |
|---|---|---|
| `Scripts/Core/` (12) | `Aoqi.Core` | **现役 V1 引擎**：`BattleEngineV1`、`BattleContractsV1`、`BattleEffectsV1`、`BattleTechniquesV1`、`SkillEffectsV1`、`BattleV1Compat`；**共享模型与兼容旧引擎**：`Models`（25 属性 / 8 职业）、`Rules`、`BattleEvents`、`BattleEngine`、`BattleState`、`EffectResolver`（纯 C# 零 Unity 依赖） |
| `Scripts/Data/` (43) | `Aoqi.Data` | **培养 V1 与战斗桥接**：`CultivationV1Catalog`、`PetStatCalculatorV1`、`PetCultivationServiceV1`（`.Growth`/`.Stars`）、`BattleRuleSetV1`、`BattleV1Bridge`、`ClassicSkillBook`、`HeroAuraV1`、`PotentialBattleV1`、`SaveMigrationV1`、`BattleSaveBridge`、`RuleSetFactory`；**挑战与试用**：`ChallengeCoreModels`、`ChallengeCoreService`、`PetTrialService`、`PetTrialReport`；**纸片人与大世界底座**：`PaperdollModels`、`AdventureRecord`（冒险历程）、`PaperdollService`、`WorldGridPathfinder`、`WorldDepthSort`、`WorldConfigModels`；**存档/成长/任务/收集/读表**：`SaveProfileModels`、`PetProgressionService`、`PetCultivationService`、`PetStatCalculator`、`RewardService`、`ItemShopService`、`Quest*`（6 类）、`Collection*`（2 类）、`CatalogReader`、`AtlasReader`、`FrameEventsReader`、`ManifestReader`、`StrictJson` |
| `Scripts/Runtime/Flow/` (2) | `Aoqi.Runtime` | `GameFlowManager`（跨场景会话/存档/名册/培养 V1/战斗往返与返回路由总控）、`WorldBgmPlayer`（地图 BGM 缓存播放、静音事件与进战自动停音） |
| `Scripts/Runtime/World/` (8) | `Aoqi.Runtime` | `WorldMapController`（24 开放场景底图/碰撞遮罩/动态 FX/前景遮挡/常驻 NPC 动画）、`WorldPlayerController`（接入纸片人、平滑寻路、飞行穿障与施法瞄准）、`WorldPaperdollView`、`PaperdollAssetStore`、`WorldCompanionLayer`（奇奇+跟随宠双伙伴）、`WorldMagicShootFx`、`WorldGroundMoveMarker`、`WorldWildPetManager`（12 帧行走野怪、官方阴影、9 帧拳头光标与实景遇怪捕捉） |
| `Scripts/Runtime/Challenge/` (3) | `Aoqi.Runtime` | `AxiuGetPanelController`（阿修获取漫画 + 1v1 试用战 + 领宠）、`XiuErTestPanelController`（修尔的考验 7 阵 + 修尔之心无损进化）、`LittleStrongMinigameController`（星树禁地小不/不死星 5 胜里程碑小游戏） |
| `Scripts/Runtime/KingRoad/` (2) | `Aoqi.Runtime` | `KingRoadPanelController`（王者之路第一页官方 UI 外壳、守关预览与调阵跳转）、`KingRoadLayoutModels` |
| `Scripts/Runtime/Collection/` (10) | `Aoqi.Runtime` | `PetCollectionPanelController`（含 `.Trial`）、`PetTrialSelector`、`PetTrialReportView`、`PetTrialArt`、`WildCapturePanelController`、`BattleCaptureOverlayController`、`PetChallengePanelController`、`CollectionAssetStore`、`CollectionPreviewHost` |
| `Scripts/Runtime/Quest/` (12) | `Aoqi.Runtime` | `QuestPanelController`（含 `.Story` / `.SideQuests`：65/65 神迹前主线 + 111 支线）、`IQuestInteractionHandler`、`IWorldQuestHost`、`WorldQuestNpcLayer`、`QuestAssetStore`、`QuestMoviePlayer`（H.264 MP4 原生播片）、`QuestTalkView`、`QuestRewardPopupView`、`QuestPreviewHost`、`QuestPreviewWorldStage` |
| `Scripts/Runtime/UI/` (74) | `Aoqi.Runtime` | **主控与导航**：`MainHudController`、`WorldLoopHost`、`OfficialRegionMinimapController`、`WorldMapOverlayController`、`WorldPortalLayer`、`WorldHoverSignTrigger`、`StarAltarHint`、`SceneNameBroadcastController`、`OfficialUiHoverEffects`、`QiqiAssistantController`、`StageAspectLock`、`DisplaySettingsModal`/`Service`、`SceneLoadingOverlay`；**人物与通用弹窗**：`UserCardPanelController`（`Info` 人物信息与双背包定位、`Motion` 动作、`Wardrobe` 衣橱、`Collections` 坐骑与奇奇收藏）、`UserCardSkinPack`、`UserCardDockMenu`、`WorldActionPopupController`、`OfficialClassicPopupController`、`OfficialCelebrationFxLayer`、`MouseClickRippleEffect`、`RewardModalController`、`ItemShopPanelController`；**精灵与培养**：`PetBagPanelController`（含 `.Cultivation`/`.Potential`/`.PotentialModals`/`.Potions`/`.Stars`）、`PetWarehousePanelController`、`PetGrowthView`（升级与进化弹窗）、`TacticsPanelController`（竞技与 BOSS 战术独立保存站位）、`FormationPetTooltip`、`FightPowerEffectPlayer`、`TacticsDockMenu`、`PreBattlePrepModal`、`PreBattleLoadoutService`、`TalentReformPanelController`、`TalentTierArrows`、`PendingReform`、`PetPowerBanner`、`StarHuntPanelController`（含 `.Effects`/`.Layout`）、`StarGodIcon`、`PetDockMenu`、`PetIdleAnimator`、`PetAssetCache`；**标题、序章与战斗 UI**：`TitleScreenController`/`Layout`/`SaveCardsView`/`CoverOverlay`、`PrologueDirector`、`PrologueStarterMeetup`、`BattleHud*`/`BattleResult*`/`BattleTurnQueueView`/`BattleDebug*`/`FormationSetup*`/`UnitTooltip*`、`ItemHoverTooltip`、`RuntimeChineseFont`、`SandboxWidgets` |
| `Scripts/Runtime/Session/` (2) | `Aoqi.Runtime` | `BattleSession`（沙盒/战役/挑战/试用会话状态与 10 阵型映射）、`BattleLaunchConfig` |
| `Scripts/Runtime/` 根 (12) | `Aoqi.Runtime` | `BattleSandboxBootstrap`、`BattleAppCoordinator`、`BattleStageView`、`BattleStageLayers`、`BattlePlaybackController`、`BattleCastPlan`、`BattleComboView`、`BattleFeedbackLayout`、`BattleFeedbackPresenter`、`UnitActorView`、`BattleAudio`、`ExternalAssetProvider` |
| `Scripts/Editor/` (9) | `Aoqi.Editor` | `PanelPrefabWorkflow`、`Phase2WorldPanelBuilder`（含 `.Cultivation`/`.Stage2B`）、`QuestPanelBuilder`、`CollectionPanelBuilder`、`WorldFlowSceneBuilder`、`SandboxSceneTool`、`WorldHoverSignBakerWindow` |
| `Tests/EditMode/` (25) | `Aoqi.Tests.EditMode` | **V1 战斗与培养（11）**：`BattleV1Tests`、`ClassicBattleTests`、`BattleIdentityTests`、`BattleBalanceSimulationV1`、`CultivationV1Tests`、`CultivationTransactionsV1Tests`、`CultivationEconomySimulationV1`、`PotentialBattleV1Tests`、`Stage5aTests`、`Stage5bTests`、`PetTrialTests`；**新系统专项（2）**：`ChallengeAndGodElementTests`、`PaperdollSystemTests`；**基础与兼容回归（12）**：`BattleRulesTests`、`DataTests`、`RosterSmokeTests`、`SaveProfileTests`、`CultivationTests`、`PrologueInfrastructureTests`、`QuestSystemTests`、`QuestStoryTests`、`WorldQuestNpcTests`、`CollectionSystemTests`、`StageAspectLockTests`、`WorldLoopIntegrationTests` |

普通背包与 BOSS 克星背包各有 5 页，页码独立。两套战术分别记录当前阵型与站位，按阵型 ID 共用等级。字段与旧档迁移见[存档与成长](../progression/save-and-progression.md)。

---

## 3. 配置文件总表 (`Assets/_Project/Configs/` & `Resources/` & `docs/design/`)

| 文件路径 | 消费者 | 用途 |
|---|---|---|
| `docs/design/mvp-roster.json` | `GameFlowManager` / Tests | 15 只初代五王时代核心精灵与经典 Boss 基础名册 |
| `Assets/_Project/Configs/world-roster-overlay.json` | `GameFlowManager.LoadProjectCatalog()` | 大世界基础形态、初代热门线与 13 只 BOSS 克星叠加层（48 宠） |
| `Assets/_Project/Configs/evolution-roster-overlay.json` | `GameFlowManager.LoadProjectCatalog()` | 官方进化形态与挑战驱动增量叠加层（83 宠；三层合并总计 **146 宠**，含阿修、小不/不死星、修尔考验全明星队与首只神草宠 `1243 泰坦撒古特`） |
| `Assets/_Project/Configs/cultivation-v1/*.json` (7 文件) | `CultivationV1Catalog` / `PetStatCalculatorV1` / `BattleEngineV1` | **现役 V1 数值真源**：`manifest-v1.json`（SHA-256 指纹校验）、`pets-v1.json`（**149 条**）、`element-matrix-v1.json`（25×25 **625 格**）、`formations-v1.json`（10 阵）、`hero-skills-v1.json`（53 条）、`potentials-v1.json`（36 潜能）、`stargods-v1.json`（46 星神） |
| `Assets/_Project/Configs/pet-progression.json` | `PetProgressionService` / `GameFlowManager` | **146 宠**经验曲线、战斗经验奖励与 **60 条**官方进化链 |
| `Assets/_Project/Configs/pet-dictionary-bio.json` | `PetAssetCache.GetPetBio()` | **146 宠**官方图鉴词条（身高/体重/喜好/出生地/故事） |
| `Assets/_Project/Configs/stargod-classic.json`、`cultivation-items.json` | `CultivationConfigs` / `PetCultivationService*` | 经典星神基础参数与经验果/天赋药水/培养道具配置 |
| `Assets/_Project/Configs/challenges/xiuer-chain.json` | `ChallengeCoreService` / `AxiuGetPanelController` / `XiuErTestPanelController` | 首条五王获取与进化链配置（阿修 1v1 试用战 + 修尔的考验 7 套官方硬编码 9 宫格阵型 + 修尔之心进化） |
| `Assets/_Project/Configs/axiuget-1to1-layout.json`、`xiuertest-1to1-layout.json`、`littlestrong-1to1-layout.json`、`kingroad-1to1-layout.json` | `AxiuGet*` / `XiuErTest*` / `LittleStrong*` / `KingRoadPanelController` | 阿修获取、修尔的考验、小不小游戏、王者之路第一页 1:1 官方 Flash 面板精确坐标配置 |
| `Assets/_Project/Configs/classic-popups-1to1-layout.json` | `OfficialClassicPopupController` | 6 类官方经典通用弹窗与提示框 1:1 坐标配置 |
| `Assets/_Project/Configs/world-maps.json`、`area-minimaps.json` | `WorldMapController` / `WorldPortalLayer` / `OfficialRegionMinimapController` | **24 个已开放场景** + 22 个待开放外域节点；19 个官方区域小地图坐标与连线 |
| `Assets/_Project/Configs/wild-encounters.json` | `CollectionService` / `WorldWildPetManager` | 清涧森林 3 个真实野外捕捉区（风铃路口、圣兽森林、流星草原）刷怪坐标与保底配置 |
| `Assets/_Project/Configs/pet-collection-catalog.json`、`pet-challenges.json` | `CollectionService` / `PetCollectionPanelController` / `ItemShopService` | **146 条**图鉴词条与 4 种精灵球参数；旧占位 `pet-challenges.json` 已清空（`topics: []`），新挑战统一迁往 `challenges/` |
| `Assets/_Project/Configs/official-main-quests.json`、`quest-battles.json`、`quest-interactions.json`、`world-quest-npcs.json`、`quest-ui-1to1-layout.json` | `QuestService` / `QuestPanelController` / `WorldQuestNpcLayer` | 65/65 神迹前主线 + 111 支线、17 场任务战、21 处轻交互、大世界任务 NPC 与 1:1 任务界面配置 |
| `Assets/_Project/Configs/prologue-script.json`、`prologue-vision-roster.json` | `PrologueDirector` / `PrologueStarterMeetup` | 9 拍序章新手引导剧本与开场五王星光试炼表演战名册 |
| `Assets/_Project/Configs/battle-visual-config.json`、`Assets/_Project/Resources/BattleFeedbackLayout.json` | `BattleStageView` / `UnitActorView` / `BattleFeedbackLayout` / `BattleFeedbackPresenter` | 前者管理动作、特效、命中和震屏，后者管理飘字和连击布局。调校页仅写回后者。见[战斗演出规范](../battle/visual-spec.md) |
| `Assets/_Project/Configs/flash-ui-layout.json`、`phase2-ui-layout.json`、`petbag-v1-layout.json`、`tactics-1to1-layout.json`、`warehouse-v1-layout.json`、`talent-reform-layout.json`、`starhunt-layout.json`、`pet-collection-v1-layout.json`、`boss-challenge-panels-layout.json` | `WorldFlowSceneBuilder` / `Phase2WorldPanelBuilder` / `CollectionAssetStore` | 各 1:1 官方 Flash 核心面板与图鉴/捕捉/挑战面板 Stage-Space 坐标配置 |

> **名册合并顺序**：`mvp-roster.json` → `world-roster-overlay.json` → `evolution-roster-overlay.json` → `ExternalData/packs/base/data/roster.json`（同 `id` 后者覆盖前者）；培养与战斗 V1 属性快照由 `CultivationV1Catalog` 按 `officialPetId` 索引 `cultivation-v1/pets-v1.json`。

---

## 4. Unity Editor 菜单入口清单

### `Aoqi/Prefabs/` 与 `WorldScene` 安装（现役推荐工作流）

**Bootstrap Once → Freeze Prefab → Hand-Polish**。六个独立面板已冻结至 `Assets/_Project/Prefabs/UI/`（`OfficialPetBagPanel`、`OfficialPetWarehousePanel`、`OfficialTacticsPanel`、`OfficialTalentReformPanel`、`OfficialStarHuntPanel`、`OfficialRewardModal`），日常视觉微调直接在 Prefab Mode 进行；`WorldLoopHost.prefab` 负责运行时装载任务、收集、道具店、挑战、王者之路、人物纸片人与场景悬浮招牌。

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
- `WorldHoverSignBakerWindow`（Editor 内悬浮招牌辅助烘焙工具）
- **危险覆写菜单（勿轻易调用）**：`Aoqi/Tools (Danger - Overwrite)/Rebuild 1:1 Official Title & World Scenes`

---

## 5. 专项设计文档速查
- **项目定位与总纲（SSOT）**：[project-vision.md](./project-vision.md)
- **培养体系 v1（现役默认基线）**：[精灵培养体系v1.md](../progression/精灵培养体系v1.md) · 历史对照 [cultivation.md](../progression/cultivation.md)
- **战斗引擎、规则、经典技能与试用**：[engine-architecture.md](../battle/engine-architecture.md)、[rules.md](../battle/rules.md)、[classic-skills-v1.md](../battle/classic-skills-v1.md)、[pet-trial.md](../battle/pet-trial.md)、[visual-spec.md](../battle/visual-spec.md)
- **存档与名册契约**：[save-and-progression.md](../progression/save-and-progression.md)、[roster-roadmap.md](../progression/roster-roadmap.md)、[roster-contract.md](../progression/roster-contract.md)
- **大世界、纸片人与挑战玩法**：[prologue-onboarding.md](../world/prologue-onboarding.md)、[paperdoll-system.md](../world/paperdoll-system.md)、[challenge-system.md](../world/challenge-system.md)、[kingroad-page1.md](../world/kingroad-page1.md)
- **素材管线与资产总控台**：[asset-pipeline.md](../pipeline/asset-pipeline.md)
