# Aoqi-Restart 全项目系统地图 (`system-map.md`)

本页记录 `Aoqi-Restart` 当前实际落地的**全模块架构、场景流转、配置总表与 Editor 构建入口**；纯战斗引擎底层规范见 [architecture.md](./architecture.md)，存档/成长/奖励/战斗桥接契约见 [save-and-progression.md](./save-and-progression.md)。

---

## 1. 场景流转与全局启动链

```text
[BeforeSceneLoad] GameFlowManager (DontDestroyOnLoad 单例，自动初始化目录/配置/全量精灵名册)
        │
        ├── TitleScene.unity      (TitleScreenController：3 存档槽、选性别/昵称、初代御三家小爆/小酷/小蓝)
        │        │ EnterWorldWithSlot / EnterWorldWithNewSave
        │        ▼
        ├── WorldScene.unity      (WorldMapController + WorldPlayerController A* 寻路 + WorldBgmPlayer
        │        │                 + MainHudController 统一调度各 1:1 官方 Flash 面板与琪琪助手)
        │        │ LaunchBattleScene(BattleTransitionRequest)
        │        ▼
        └── BattleSandbox.unity   (BattleSandboxBootstrap → BattleAppCoordinator → BattleSession)
                 │                 - PendingBattle != null：战役模式（带真实存档血量、等级缩放与战后结算）
                 │                 - PendingBattle == null：自由沙盒模式（预设/自定义 5v5、回放、调试）
                 └─ CompleteBattleTransition → ReturnToWorldMap → 按 ReturnSceneName 回到来源场景
```

- **1.0 主循环**：运行下方一键安装后，从标题选档进入世界。左上角有主线任务（`J`）、精灵图鉴（`P`）、野外捕捉和 Boss 挑战。输入框、系统菜单及全局弹窗占用输入时停用快捷键。主 HUD 统一分派 ESC，逐层退出剧情、面板和地图，并按当前打开的界面锁定移动。
- **探索与养成**：图鉴可以跳到对应栖息地或挑战主题。战神圣殿也可进入九大 Boss 挑战。底栏「养成」直达精灵强化，精灵医院负责治疗，精灵中心与星神馆分别提供 Stage 2B 天赋改造和猎星。存档更新会刷新主线、图鉴、野外与挑战面板。
- **战斗往返**：野外胜利可进入战后捕捉和拾取。战后按 `ReturnToPanel` 恢复 `wild` 对应栖息地或 `challenge` 对应主题，保留世界地图存档。`CollectionPreview` 发起的战斗仍返回预览，`QuestPreview` 自行处理 ESC。直接打开 `BattleSandbox` 仍可自由测试。
- **统一视口**：桌面默认 `1440×840`。`StageAspectLock` 在不同屏幕上把主相机视口居中适配为 12:7，覆盖层遮住多余区域，保留完整的 `1920×1120` Flash 舞台。`BattleStageView` 按实际相机宽高比取景。
- **任意场景直接 Play 安全**：`GameFlowManager` 通过 `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]` 自举，进入 `WorldScene` 时自动调用 `EnsureDefaultDevSave()` 加载或创建 `slot_1`。
- **外部素材解析（含 Git Worktree）**：`GameFlowManager.ResolveExternalBasePackDir()` 默认读取 `<repo>/ExternalData/packs/base`；若项目根目录存在被 `.gitignore` 忽略的 `external_root.txt`，则将其内容作为相对/绝对路径覆盖 `ExternalData` 根目录，供 `Aoqi-Restart-quest-core` 等 worktree 零拷贝共享素材。

---

## 2. 模块与脚本分布 (`Assets/_Project/Scripts/`)

| 模块目录 | 所属程序集 | 核心类与职责 |
|---|---|---|
| `Core/` | `Aoqi.Core` | `BattleEngine`、`BattleState`、`EffectResolver`、`BattleEvents`、`Models`、`Rules`（纯 C# 确定性战斗引擎，零 Unity 依赖） |
| `Data/` | `Aoqi.Data` | `CatalogReader`、`RuleSetFactory`、`SaveProfileModels`、`PetProgressionService`、`BattleSaveBridge`、`RewardService`、`QuestModels`、`QuestService`、`QuestStory`、`QuestBattleCatalog`、`QuestInteractionCatalog`、`WorldQuestNpcCatalog`、`CollectionModels`、`CollectionService`、`WorldConfigModels`、`AtlasReader`、`FrameEventsReader`、`ManifestReader`、`StrictJson` |
| `Runtime/Flow/` | `Aoqi.Runtime` | `GameFlowManager`（跨场景会话/存档/名册/战斗过渡与返回路由总控）、`WorldBgmPlayer`（BGM 播放与静音事件） |
| `Runtime/Collection/` | `Aoqi.Runtime` | `PetCollectionPanelController`（1:1 官方 V1 精灵图鉴统一入口）、`WildCapturePanelController`（官方野外栖息地 A\* 寻路/硬件拳头光标/遇怪进战）、`BattleCaptureOverlayController`（2A 真实战后捕捉透明加成/50 帧捕捉动画/5 格拾取结算）、`PetChallengePanelController`（9 大经典 Boss 独立官方挑战面板与实战往返）、`CollectionAssetStore`、`CollectionPreviewHost` |
| `Runtime/Quest/` | `Aoqi.Runtime` | `QuestPanelController`（含 `.Story` / `.SideQuests`：1:1 官方主线总览、65/65 主线全通、111 条支线独立页签、战斗/交互桥接）、`IQuestInteractionHandler`（通用问答/翻页/轻交互槽位）、`WorldQuestNpcLayer`（大世界 NPC 立绘与已接任务头顶 `?` 标）、`QuestAssetStore`、`QuestMoviePlayer`（H.264 MP4 原生 `VideoPlayer` 播片）、`QuestTalkView`（支持 Flash HTML 富文本打字机）、`QuestRewardPopupView`、`IWorldQuestHost` / `IQuestSceneStageHost`、`QuestPreviewHost`、`QuestPreviewWorldStage` |
| `Runtime/World/` | `Aoqi.Runtime` | `WorldMapController`（7 大主城底图/碰撞遮罩/传送点与场景切换）、`WorldPlayerController`（点击 A* 寻路与移动锁） |
| `Runtime/UI/` | `Aoqi.Runtime` | `MainHudController`（底栏、弹窗、跨面板跳转、移动锁与事件中心）、`WorldLoopHost`、`StageAspectLock`、`TalentReformPanelController`、`StarHuntPanelController`、`TitleScreenController`、`WorldMapOverlayController`、`PetBagPanelController`、`PetWarehousePanelController`、`TacticsPanelController`、`RewardModalController`、`QiqiAssistantController`、`OfficialUiHoverEffects`、`PetAssetCache`、`RuntimeChineseFont`、战斗 HUD/布阵/结算/调试/Tooltip Presenter & View |
| `Runtime/Session/` | `Aoqi.Runtime` | `BattleSession`（沙盒/战役会话状态、10 阵型映射、MVP 统计）、`BattleLaunchConfig` |
| `Runtime/`（根） | `Aoqi.Runtime` | `BattleSandboxBootstrap`、`BattleAppCoordinator`、`BattleStageView`、`BattlePlaybackController`、`UnitActorView`、`BattleAudio`、`ExternalAssetProvider` |
| `Editor/` | `Aoqi.Editor` | `PanelPrefabWorkflow`、`Phase2WorldPanelBuilder`（单面板非破坏性构建）、`QuestPanelBuilder`（`QuestPreview.unity` 独立预览场景构建）、`CollectionPanelBuilder`（`CollectionPreview.unity` 独立预览场景构建）、`WorldFlowSceneBuilder`、`SandboxSceneTool` |
| `Tests/EditMode/` | `Aoqi.Tests.EditMode` | `BattleRulesTests`、`DataTests`、`RosterSmokeTests`、`SaveProfileTests`、`QuestSystemTests`、`QuestStoryTests`、`WorldQuestNpcTests`、`CollectionSystemTests`、`CultivationTests`、`StageAspectLockTests`、`WorldLoopIntegrationTests` |

---

## 3. 配置文件总表 (`Assets/_Project/Configs/` & `docs/design/`)

| 文件路径 | 消费者 | 用途 |
|---|---|---|
| `docs/design/mvp-roster.json` | `GameFlowManager` / `ExternalAssetProvider` / Tests | 15 只初代五王时代核心精灵与 BOSS 基础名册 |
| `Assets/_Project/Configs/world-roster-overlay.json` | `GameFlowManager.LoadProjectCatalog()` | 大世界与御三家基础形态名册叠加层（小爆 `1`、小酷 `4`、小蓝 `7` 等） |
| `Assets/_Project/Configs/evolution-roster-overlay.json` | `GameFlowManager.LoadProjectCatalog()` | 官方进化形态名册叠加层（爆爆、爆爆龙等） |
| `Assets/_Project/Configs/stargod-classic.json`、`cultivation-items.json` | `CultivationConfigs` / `PetCultivationService` / `PetStatCalculator` | [精灵培养与战力快照](cultivation-architecture.md) |
| `Assets/_Project/Configs/pet-progression.json` | `PetProgressionService` / `GameFlowManager` | 满级 100、等级属性缩放公式、战斗经验奖励公式、官方经验表、进化规则与 `fallbackVisualUnitId` |
| `Assets/_Project/Configs/pet-dictionary-bio.json` | `PetAssetCache.GetPetBio()` | 官方精灵图鉴字段（身高/体重/喜好/出生地/成长故事） |
| `Assets/_Project/Configs/talent-reform-layout.json`、`starhunt-layout.json` | `Phase2WorldPanelBuilder` | Stage 2B 天赋改造、猎星布局 |
| `Assets/_Project/Configs/world-maps.json` | `WorldMapController` / `WorldMapOverlayController` | 8 个已开放主城核心场景（`aoqi_square`, `commercial_street`, `stargod_hall`, `pet_hospital`, `pet_center`（精灵中心）, `ares_hall`, `summon_sanctuary`, `starlight_avenue`）+ 22 个大地图岛屿片区定义 |
| `Assets/_Project/Configs/flash-ui-layout.json` | `WorldFlowSceneBuilder` | 登录页、主城底栏、大地图覆盖层 1:1 坐标配置 |
| `Assets/_Project/Configs/phase2-ui-layout.json` | `Phase2WorldPanelBuilder` | Phase 2 面板（背包、奖励弹窗、医院横幅等）坐标配置 |
| `Assets/_Project/Configs/tactics-1to1-layout.json` | `Phase2WorldPanelBuilder` | 阵型面板（10 经典阵型）1:1 Stage-Space 坐标配置 |
| `Assets/_Project/Configs/warehouse-v1-layout.json` | `Phase2WorldPanelBuilder` | 精灵仓库面板 V1 Classic 1:1 Stage-Space 坐标配置 |
| `Assets/_Project/Configs/official-main-quests.json` | `QuestService` / `QuestPanelController` | 官方 24 片区 / 127 章节 / 651 主线任务（当前锁定神迹时代前 65 条可完整通关主线）与对话奖励表 |
| `Assets/_Project/Configs/quest-battles.json` | `QuestBattleCatalog` / `QuestPanelController.Story` | 17 场官方主线任务战斗配置（敌方阵容/等级/阵型、胜负剧情分支与步骤结算） |
| `Assets/_Project/Configs/quest-interactions.json` | `QuestInteractionCatalog` / `IQuestInteractionHandler` | 21 处主线问答/翻页/选择/教学轻交互节点配置（含错题提示、失败分支与多步结算） |
| `Assets/_Project/Configs/world-quest-npcs.json` | `WorldQuestNpcCatalog` / `WorldQuestNpcLayer` / `WorldLoopHost` | 大世界官方 `NpcConfig` 任务 NPC 坐标、关联主线与头顶标记驱动配置（奥奇广场叮叮、星神馆龙帝等） |
| `Assets/_Project/Configs/quest-ui-1to1-layout.json` | `QuestAssetStore` / `QuestPanelController` | 1:1 官方主线任务面板、24 片区悬停发光图、播片与对话弹窗坐标配置 |
| `Assets/_Project/Configs/pet-collection-catalog.json` | `CollectionService` / `PetCollectionPanelController` | 24 宠精灵图鉴条目、4 种官方精灵球参数与「去获得」路由映射 |
| `Assets/_Project/Configs/wild-encounters.json` | `CollectionService` / `WildCapturePanelController` | 3 大官方野外栖息地（清润森林 `habitat_forest`（背景 `wild_fallingstargrass.png`）/宝石山/雷霆塔外围）与 9 只野怪刷怪点/基础捕捉率配置 |
| `Assets/_Project/Configs/pet-challenges.json` | `CollectionService` / `PetChallengePanelController` | 9 大经典 Boss（初代五王/星格/洛萨/黄金圣龙/碎空终结者）三关试炼与首通奖励表 |
| `Assets/_Project/Configs/pet-collection-v1-layout.json`、`boss-challenge-panels-layout.json` | `CollectionAssetStore` / `WorldLoopHost` / `CollectionPreviewHost` | 1:1 官方 V1 精灵图鉴、战后捕捉/5 格拾取与 9/9 Boss 独立挑战面板精确坐标配置 |

> **名册合并顺序**：`mvp-roster.json` → `world-roster-overlay.json` → `evolution-roster-overlay.json` → `ExternalData/packs/base/data/roster.json`（同 `id` 后者覆盖前者）。
>
> **本地双官方源分工（Git 忽略，位于 `LocalAssets/raw/`）**：
> - `aoqi-flash/`（**第一权威源**）：UI 面板/控件/提示框（`ui_core/`、`ui_panels/`）、主城场景与大地图（`scenes/`、`map_areas/`）、精灵战斗动作（`action/`）、普攻/超杀/Buff 特效（`effect_normal/`、`effect_super/`、`buffers/`、`common/`）、BGM（`music/`）及 `client/flash_version_manifest.xml`、`ui_core/config_config.swf`。
> - `aoqi-h5/`（**结构化静态表与静态图补充源**）：`petdictionarydata.json`、`config/*.json`、`ConfigureFormationDefines.json` 与 `pets/{id}/` 静态图；**绝不用 H5 的 `.fui` / UI 图集替代 Flash UI**，且时代规则冲突时以 Flash 端为准。

---

## 4. Unity Editor 菜单入口清单

### Aoqi/Prefabs/ 与 WorldScene 安装

**Bootstrap Once → Freeze Prefab → Hand-Polish**。首次从现有 WorldScene 提取六个面板到 `Assets/_Project/Prefabs/UI/`，保留层级和手工布局。之后在 Prefab Mode 调整面板，场景实例负责绑定 HUD 和共享 `PetAssetCache`。重复转换跳过已连接的资源并检查绑定。

- 六个可独立打磨的面板为 `OfficialPetBagPanel`、`OfficialPetWarehousePanel`、`OfficialTacticsPanel`、`OfficialTalentReformPanel`、`OfficialStarHuntPanel`、`OfficialRewardModal`。
- 第七个 `WorldLoopHost.prefab` 由安装器生成，序列化任务和收集配置、Flash 精灵引用、卷轴底图与中文字体。运行时在 `FlashStage_1920x1120` 下建立快捷栏和四个面板，不引入预览工具栏。重复安装会重新生成宿主和 `AresHallInteractLayer`，手工打磨请保存在六个独立面板中。

| `Aoqi/Prefabs/` 子菜单 | 作用 |
|---|---|
| `0. One-Click Setup: Slim Prefabs + 1.0 Closed Loop` | 首次推荐。依次转换、安装、保存并校验，在对话框汇总结果 |
| `1. Convert WorldScene Panels to Prefabs (Safe Slimming)` | 提取六个面板，有同名资源冲突时跳过 |
| `2. Install 1.0 Closed-Loop World Integration (Quest + Collection)` | 同步 Sprite 导入器、安装宿主与圣殿入口。将 TitleScene、WorldScene、BattleSandbox 依次设为启用的构建场景 0、1、2，保留其他场景及启用状态 |
| `Validate All UI Prefabs & WorldScene Bindings` | 检查七个 Prefab、场景实例、缓存、HUD、圣殿入口与构建顺序，结果见控制台 |
| `Rebuild Single Prefab (Bootstrap Overwrite)/…` | 确认后按配置覆写单个面板，手工调整会丢失 |

### 独立预览与旧版场景构建菜单

完成 Prefab 转换后，避免使用会替换场景内面板的旧版安装或更新命令。
- `Aoqi/World Flow/Update Collection Preview Scene (1:1 Official)` — 同步精灵收集 V1 Sprite 导入器并更新独立预览场景 `CollectionPreview.unity`
- `Aoqi/World Flow/Update Quest Preview Scene (1:1 Official)` — 同步主线任务 Sprite 导入器并更新独立预览场景 `QuestPreview.unity`
- `Aoqi/World Flow/Update Warehouse Panel (1:1 V1 Classic)` — 仅重建仓库面板并重绑 `MainHudController`
- `Aoqi/World Flow/Update Tactics Panel (1:1 Classic)` — 仅重建阵型面板并重绑 `MainHudController`
- `Aoqi/World Flow/Install Phase 2 Panels into WorldScene` — 安装/同步 Phase 2 面板集合至 `WorldScene`
- `Aoqi/World Flow/Update Title Scene (Add Classic Starter Picker)` — 非破坏性更新标题页御三家选择
- `Aoqi/Setup Permanent BattleSandbox Scene` — 构建/修复战斗沙盒场景
- `Aoqi/Validate External Base Pack` — 校验本地外部素材包完整性
- `Aoqi/Open ExternalData Folder` — 打开 `ExternalData` 目录

### 危险覆写菜单（慎用）
- `Aoqi/Tools (Danger - Overwrite)/Rebuild 1:1 Official Title & World Scenes` — 会重建整张 `TitleScene` 与 `WorldScene`，可能抹掉场景内手工调整，除非明确需要从零重搭否则不要调用。

---

## 5. 专项设计文档与待补占位

- **序章新手引导与前期闭环定稿**：[prologue-onboarding.md](./prologue-onboarding.md) — 5–10 分钟序章 9 拍状态机（「五王星光试炼幻象」开场、0 金币背包收费回血 vs 医院免费泉水、初始 Lv.10 御三家、清润森林首抓 Lv.10 小土猪、乐飞三线教学战与毕业后“学业 × 户外实践”自由放飞）、数值验证与素材补齐清单。
- 任务系统 1.0 底座（65/65 神迹前主线全通、支线页签、任务战斗/轻交互桥接、`WorldScene` 动态 NPC 层）已落地 `master` 并在本页完成索引收口；后续如需扩展细粒度状态机说明，可按需补充 `docs/design/world-and-quest.md`。
