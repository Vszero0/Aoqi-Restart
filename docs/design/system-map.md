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
                 └─ CompleteBattleTransition → ReturnToWorldMap(returnMapId)
```

- **任意场景直接 Play 安全**：`GameFlowManager` 通过 `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]` 自举，进入 `WorldScene` 时自动调用 `EnsureDefaultDevSave()` 加载或创建 `slot_1`。
- **外部素材解析（含 Git Worktree）**：`GameFlowManager.ResolveExternalBasePackDir()` 默认读取 `<repo>/ExternalData/packs/base`；若项目根目录存在被 `.gitignore` 忽略的 `external_root.txt`，则将其内容作为相对/绝对路径覆盖 `ExternalData` 根目录，供 `Aoqi-Restart-quest-core` 等 worktree 零拷贝共享素材。

---

## 2. 模块与脚本分布 (`Assets/_Project/Scripts/`)

| 模块目录 | 所属程序集 | 核心类与职责 |
|---|---|---|
| `Core/` | `Aoqi.Core` | `BattleEngine`、`BattleState`、`EffectResolver`、`BattleEvents`、`Models`、`Rules`（纯 C# 确定性战斗引擎，零 Unity 依赖） |
| `Data/` | `Aoqi.Data` | `CatalogReader`、`RuleSetFactory`、`SaveProfileModels`、`PetProgressionService`、`BattleSaveBridge`、`RewardService`、`QuestModels`、`QuestService`、`CollectionModels`、`CollectionService`、`WorldConfigModels`、`AtlasReader`、`FrameEventsReader`、`ManifestReader`、`StrictJson` |
| `Runtime/Flow/` | `Aoqi.Runtime` | `GameFlowManager`（跨场景会话/存档/名册/战斗过渡与返回路由总控）、`WorldBgmPlayer`（BGM 播放与静音事件） |
| `Runtime/Collection/` | `Aoqi.Runtime` | `PetCollectionPanelController`（1:1 官方 V1 精灵图鉴统一入口）、`WildCapturePanelController`（官方野外栖息地 A\* 寻路/硬件拳头光标/遇怪进战）、`BattleCaptureOverlayController`（2A 真实战后捕捉透明加成/50 帧捕捉动画/5 格拾取结算）、`PetChallengePanelController`（9 大经典 Boss 独立官方挑战面板与实战往返）、`CollectionAssetStore`、`CollectionPreviewHost` |
| `Runtime/Quest/` | `Aoqi.Runtime` | `QuestPanelController`（1:1 官方主线任务总览与片区详情、24片区悬停发光与软引导）、`QuestAssetStore`、`QuestMoviePlayer`（H.264 MP4 原生 `VideoPlayer` 播片）、`QuestTalkView`、`QuestRewardPopupView`、`IWorldQuestHost`、`QuestPreviewHost` |
| `Runtime/World/` | `Aoqi.Runtime` | `WorldMapController`（7 大主城底图/碰撞遮罩/传送点与场景切换）、`WorldPlayerController`（点击 A* 寻路与移动锁） |
| `Runtime/UI/` | `Aoqi.Runtime` | `MainHudController`（底栏、弹窗、跨面板跳转、移动锁与事件中心）、`TitleScreenController`、`WorldMapOverlayController`、`PetBagPanelController`、`PetWarehousePanelController`、`TacticsPanelController`、`RewardModalController`、`QiqiAssistantController`、`OfficialUiHoverEffects`、`PetAssetCache`、`RuntimeChineseFont`、战斗 HUD/布阵/结算/调试/Tooltip Presenter & View |
| `Runtime/Session/` | `Aoqi.Runtime` | `BattleSession`（沙盒/战役会话状态、10 阵型映射、MVP 统计）、`BattleLaunchConfig` |
| `Runtime/`（根） | `Aoqi.Runtime` | `BattleSandboxBootstrap`、`BattleAppCoordinator`、`BattleStageView`、`BattlePlaybackController`、`UnitActorView`、`BattleAudio`、`ExternalAssetProvider` |
| `Editor/` | `Aoqi.Editor` | `Phase2WorldPanelBuilder`（单面板非破坏性构建）、`QuestPanelBuilder`（`QuestPreview.unity` 独立预览场景构建）、`CollectionPanelBuilder`（`CollectionPreview.unity` 独立预览场景构建）、`WorldFlowSceneBuilder`、`SandboxSceneTool` |
| `Tests/EditMode/` | `Aoqi.Tests.EditMode` | `BattleRulesTests`、`DataTests`、`RosterSmokeTests`、`SaveProfileTests`、`QuestSystemTests`、`CollectionSystemTests`、`CultivationTests` |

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
| `Assets/_Project/Configs/world-maps.json` | `WorldMapController` / `WorldMapOverlayController` | 7 个已开放主城核心场景（`aoqi_square`, `commercial_street`, `stargod_hall`, `pet_hospital`, `ares_hall`, `summon_sanctuary`, `starlight_avenue`）+ 22 个大地图岛屿片区定义 |
| `Assets/_Project/Configs/flash-ui-layout.json` | `WorldFlowSceneBuilder` | 登录页、主城底栏、大地图覆盖层 1:1 坐标配置 |
| `Assets/_Project/Configs/phase2-ui-layout.json` | `Phase2WorldPanelBuilder` | Phase 2 面板（背包、奖励弹窗、医院横幅等）坐标配置 |
| `Assets/_Project/Configs/tactics-1to1-layout.json` | `Phase2WorldPanelBuilder` | 阵型面板（10 经典阵型）1:1 Stage-Space 坐标配置 |
| `Assets/_Project/Configs/warehouse-v1-layout.json` | `Phase2WorldPanelBuilder` | 精灵仓库面板 V1 Classic 1:1 Stage-Space 坐标配置 |
| `Assets/_Project/Configs/official-main-quests.json` | `QuestService` / `QuestPanelController` | 官方 24 片区 / 127 章节 / 651 主线任务、小五王 13 话前置主线与对话奖励表 |
| `Assets/_Project/Configs/quest-ui-1to1-layout.json` | `QuestAssetStore` / `QuestPanelController` | 1:1 官方主线任务面板、24 片区悬停发光图、播片与对话弹窗坐标配置 |
| `Assets/_Project/Configs/pet-collection-catalog.json` | `CollectionService` / `PetCollectionPanelController` | 24 宠精灵图鉴条目、4 种官方精灵球参数与「去获得」路由映射 |
| `Assets/_Project/Configs/wild-encounters.json` | `CollectionService` / `WildCapturePanelController` | 3 大官方野外栖息地（落星草地/宝石山/雷霆塔）与 9 只野怪刷怪点/基础捕捉率配置 |
| `Assets/_Project/Configs/pet-challenges.json` | `CollectionService` / `PetChallengePanelController` | 9 大经典 Boss（初代五王/星格/洛萨/黄金圣龙/碎空终结者）三关试炼与首通奖励表 |
| `Assets/_Project/Configs/pet-collection-v1-layout.json`、`boss-challenge-panels-layout.json` | `CollectionAssetStore` / `CollectionPreviewHost` | 1:1 官方 V1 精灵图鉴、战后捕捉/5 格拾取与 9/9 Boss 独立挑战面板精确坐标配置 |

> **名册合并顺序**：`mvp-roster.json` → `world-roster-overlay.json` → `evolution-roster-overlay.json` → `ExternalData/packs/base/data/roster.json`（同 `id` 后者覆盖前者）。
>
> **本地双官方源分工（Git 忽略，位于 `LocalAssets/raw/`）**：
> - `aoqi-flash/`（**第一权威源**）：UI 面板/控件/提示框（`ui_core/`、`ui_panels/`）、主城场景与大地图（`scenes/`、`map_areas/`）、精灵战斗动作（`action/`）、普攻/超杀/Buff 特效（`effect_normal/`、`effect_super/`、`buffers/`、`common/`）、BGM（`music/`）及 `client/flash_version_manifest.xml`、`ui_core/config_config.swf`。
> - `aoqi-h5/`（**结构化静态表与静态图补充源**）：`petdictionarydata.json`、`config/*.json`、`ConfigureFormationDefines.json` 与 `pets/{id}/` 静态图；**绝不用 H5 的 `.fui` / UI 图集替代 Flash UI**，且时代规则冲突时以 Flash 端为准。

---

## 4. Unity Editor 菜单入口清单

### 推荐日常菜单（单模块非破坏性）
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

## 5. 待补文档占位（里程碑触发后补齐）

- `docs/design/world-and-quest.md`：待 `feat/quest-core` 分支合并回 `master` 时补充，记录任务状态机、NPC 交互入口、剧情触发与奖励钩子。
