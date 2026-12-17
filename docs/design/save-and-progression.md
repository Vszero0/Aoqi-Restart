# 存档、成长、奖励与战斗桥接契约 (`save-and-progression.md`)

本层位于 `Aoqi.Data` + `GameFlowManager`，是**大世界、UI 面板（背包/仓库/阵型/奖励）、任务系统、战斗系统**四方共同依赖的共享数据契约。并行开发的各模块/对话修改或调用本层时必须严格遵守以下不变量。

---

## 1. 存档存储与生命周期 (`PlayerSaveProfile` · Schema v2)

- **文件路径**：`Application.persistentDataPath/saves/slot_{1..3}.json`（`GameFlowManager.MaxSaveSlots = 3`）。
- **读写入口**：统一通过 `GameFlowManager.Instance`（`LoadSlot` / `CreateSlot` / `SaveActive` / `DeleteSlot`）。禁止业务面板绕过 `GameFlowManager` 直接读写磁盘 JSON。
- **自动迁移与归一化**：`PlayerSaveProfile.FromJson()` 与 `ToJson()` 都会自动执行 `MigrateAndNormalize()`：
  - 兼容读取旧版 v1 的顶级 `gold`、`questSummary` 字段，写出时统一升级为 Schema v2（`currencies["gold"]`、`mainQuest.summary`）。
  - 自动修正越界等级（`1..100`）、血量（`0..MaxHp`）、背包容量（`1..84`，默认 `12`）、去重排序 `CollectedUnitIds` 等进度列表。

### 核心字段与常量速查
| 结构 / 常量 | 关键字段与约定 |
|---|---|
| `CurrencyIds` | `"gold"`（默认初始 10000）、`"diamond"`、`"star_shard"` |
| `ClassicStarterIds` | `1`（小爆）、`4`（小酷）、`7`（小蓝） |
| `PetStorageZone` | `Bag = 0`（背包）、`Warehouse = 1`（仓库）、`Released = 2`（放生回收区） |
| `OwnedPetInstance` | `instanceId`（`pet_0001` 递增且永不复用）、`unitId`、`level`、`exp`、`currentHp`、`maxHp`、`storageZone`、`isElite`、`talentValues[8]`、`talentTier`、`talentBP`、`equippedStarGodIds`、`extensions`（模块扩展键值对） |
| `FormationSaveData` | `activeFormationId`（默认 `"P"`）、`unlockedFormations`（10 阵型：`P, M, G, C, E, H, D, S, W, Q`）、`slotPetInstanceIds[5]`、`activeHeroPetInstanceId`、`extraTacticSlots` |
| `MainQuestProgress` | `chapterId`、`questId`、`stepIndex`、`summary`、`completedQuestIds` |
| `PlayerSaveProfile` 扩展位 | `sharedExpPool`、`starFragments`、`activeHuntMentor`、`itemInventory`（数字 ID 走 `Dictionary<int, int>`，命名道具走 GetItemCount / AddItem）、`ownedStarGods`、`claimedRewardFlags`、`clearedChallengeIds`、`extData`（`Dictionary<string, string>`，新系统在独立 schema 未定型前可安全挂载命名空间键） |

### 必须维持的数据不变量（Invariants）
1. **背包与仓库同步**：`BagOrder` 严格与 `StorageZone == Bag` 的精灵一一对应；超出 `BagCapacity` 时 `AddPet()` 或 `MigrateAndNormalize()` 会将多余精灵自动转入 `Warehouse`。
2. **出战阵型唯一性**：`Tactics.SlotPetInstanceIds[0..4]` 中**只能**存放当前处于 `Bag` 的 `instanceId`，且同一只精灵最多占 1 个槽位；`DeployPetToSlot` 自动处理换位，`MovePetToWarehouse` / `ReleasePet` 自动下阵。
3. **图鉴永久保留**：`CollectedUnitIds` 只增不减；`ReleasePet()` 会把精灵移入 `Released`、取消精英与下阵，但**绝不**从 `CollectedUnitIds` 中移除，且可通过 `RestoreReleasedPet()` 恢复回仓库。
4. **修改后持久化**：任何修改 `ActiveSave` 的 UI/任务逻辑，完成状态变更后必须调用 `GameFlowManager.Instance.SaveActive()` 落盘并广播 `OnSaveUpdated`。

---

## 2. 通用原子发奖契约 (`RewardService`)

所有任务、挑战关卡、商店、新手礼包发奖均应通过 `GameFlowManager.Instance.GrantRewards(entries, claimFlagId)`（内部委托 `RewardService.GrantRewards`）：

- **支持的 `RewardType`**：
  - `Currency`（`AssetId` 为 `CurrencyIds.*`）
  - `Item`（`AssetId` 为道具 ID）
  - `Pet`（`AssetId` 为整型 `unitId` 字符串；支持 `Level`；`GameFlowManager` 会自动按 `ResolvePetMaxHp(unitId, level)` 回填满血上限）
  - `StarGod`（`AssetId` 为整型 `configId` 字符串，自动分配 `sg_0001_<id>`）
  - `Formation`（`AssetId` 为阵型代码如 `"D"`, `"S"`）
- **幂等防重领**：传入非空 `claimFlagId` 后，若 `profile.HasClaimedReward(claimFlagId)` 已为 `true`，直接返回 `AlreadyClaimed = true` 且不做任何变更；首次发放成功自动记录到 `ClaimedRewardFlags`。
- **UI 弹窗联动**：发放成功且非重复领取时，`GameFlowManager` 自动落盘并触发 `OnRewardsGranted(RewardGrantResult)`，由 `MainHudController` 拉起 `RewardModalController`。

---

## 3. 等级属性缩放与进化契约 (`PetProgressionService`)

配置来源：`Assets/_Project/Configs/pet-progression.json`。

- **属性缩放（BP 基点，10000 = 1.0x）**：
  - `Raw(lv) = baseOffsetBP + perLevelBP * lv`（当前为 `4500 + 110 * lv`）。
  - `ComputeStatScaleBP(cfg, unitId, level)` 以该精灵的 `referenceLevel` 为基准计算比例并钳制在 `[1000, 50000]`。
  - `ComputeMaxHp` 计算等级基础生命。实际存档与战斗使用 [培养快照](cultivation-architecture.md) 的 `FinalStats[(int)Stat.Hp]`。
- **战斗经验与自动进化**：
  - `ComputeBattleExp` 按敌方各槽 `unitId` 与等级累加（BOSS 乘 `bossMultiplierBP = 25000`，战败乘 `defeatRatioBP = 2500`，非空敌方最低保底 10 经验）。
  - `ApplyBattleExpAndEvolution` 仅对 `StorageZone == Bag` 的参战精灵生效：先加经验并循环升级至 `maxLevel`，再按 `cfg.Evolutions` 循环检查是否达到 `requiredLevel` 且目标 `ToUnitId` 已存在于 `UnitCatalog`，满足则原地切换 `pet.UnitId`、记录图鉴并按新形态重算 `MaxHp`（存活时同步增加上限差值）。

---

## 4. 大世界 ↔ 战斗完整往返契约 (`BattleSaveBridge` + `GameFlowManager`)

1. **发起战斗（大世界侧）**：
   - 调用 `GameFlowManager.CreateBattleRequestFromSave(...)`：自动读取 `ActiveSave.Tactics.ActiveFormationId` 与当前已布阵存活精灵（若阵型全空但背包有宠，兜底取背包第 1 只；若全阵亡则抛 `InvalidOperationException` 提示先去精灵医院回血）。
   - 调用 `GameFlowManager.LaunchBattleScene(request)`：设置 `PendingBattle`、落盘并切换至 `BattleSandbox`。
2. **构建战斗输入（战斗侧）**：
   - `BattleSession.StartCampaign(request)` 调用 `BattleSaveBridge.BuildCampaignInput(...)`，为我方每只精灵注入培养后属性、六项概率加成、初始气势加成与当前剩余 `initialHp`（残血带入），为敌方按 `TeamBLevels` 注入缩放。
3. **战后回写顺序（`GameFlowManager.CompleteBattleTransition(result)`）**：
   1. 用 `BattleSaveBridge.ExtractRemainingHp(events, teamAInstanceIds)` 解析出的我方战后剩余血量（覆盖 `DamageResolved`、`DotDamageResolved`、`HealResolved`、`Revived`、`LethalPrevented`、`Died`），先刷新培养后 `MaxHp` 再调用 `ActiveSave.SyncPostBattleHp(...)`。
   2. 计算并发放参战经验与进化（`ComputeBattleExp` → `ApplyBattleExpAndEvolution`），写入 `result.ExpChanges`。
   3. 若 `result.Victory == true`：标记 `MarkChallengeCleared(challengeId)`，并按 `request.RewardClaimFlagId` 原子发放 `request.RewardsOnWin`。
   4. 清空 `PendingBattle`，调用 `SaveActive()` 落盘并广播 `OnSaveUpdated`；若有新奖励则广播 `OnRewardsGranted`。

---

## 5. 跨模块事件订阅约定

- `GameFlowManager.OnSaveUpdated`：存档落盘后触发，常驻 HUD（`MainHudController` 等）用于刷新显示；默认隐藏的子面板在 `Open()` 时直接读取 `GameFlowManager.Instance.ActiveSave`，**不要**在 inactive 面板的 `Start()` 中注册订阅。
- `GameFlowManager.OnRewardsGranted`：由常驻激活的 `MainHudController` 统一监听并弹出 `RewardModalController`。
- `WorldBgmPlayer.OnMuteChanged`：静音状态切换时通知底栏音乐按钮刷新图标。
