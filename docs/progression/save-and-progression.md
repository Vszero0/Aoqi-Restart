# 存档、成长、奖励与战斗桥接契约 (`save-and-progression.md`)

本层位于 `Aoqi.Data` + `GameFlowManager`，是**大世界、UI 面板（背包/仓库/阵型/人物/培养/奖励）、主线任务、挑战系统、纸片人系统与战斗系统**共同依赖的共享数据契约。并行开发的各模块修改或调用本层时必须严格遵守以下不变量。

---

## 1. 存档存储与生命周期 (`PlayerSaveProfile` · Schema v2 + `SaveMigrationV1`)

- **文件路径**：`Application.persistentDataPath/saves/slot_{1..3}.json`（`GameFlowManager.MaxSaveSlots = 3`）。
- **读写入口**：统一通过 `GameFlowManager.Instance`（`LoadSlot` / `CreateSlot` / `SaveActive` / `DeleteSlot`）并经 `SaveMigrationV1.WriteAtomic` 原子落盘。禁止业务面板绕过 `GameFlowManager` 直接读写磁盘 JSON。
- **自动迁移与归一化**：
  1. `PlayerSaveProfile.FromJson()` / `ToJson()` 执行 `MigrateAndNormalize()`：兼容读取旧版 v1 顶级 `gold`、`questSummary`，写出统一升级为 Schema v2；修正越界等级（`1..100`）、血量（`0..MaxHp`）、背包容量（`1..84`，默认 `12`）、`Paperdoll.Normalize(this)`（新手装补发、Beat 4 奇奇自动开启、飞骑互斥与跟随宠有效性）及去重排序 `CollectedUnitIds`。
  2. `SaveMigrationV1.LoadSlot` / `Migrate` 负责**培养体系 v1 迁移**（含原档备份、潜能模板合法性校验、超槽星神退库、非法旧条目隔离 `CultivationQuarantined` 与 `MigrationReportV1` 记录）。
- **正式新档 vs 快速开发档**：
  - 正式新档（TitleScene 新建）：进入 9 拍序章（`PrologueStep = IntroVision`，**初始金币 `0`**，Beat 1 获 `Lv.10` 御三家，详见 [prologue-onboarding.md](../world/prologue-onboarding.md)）。
  - 开发默认档（任意场景直接 Play 自举）：`PrologueStep = Completed`，带初始调试资源便于直接验收大世界与战斗。

### 核心字段与常量速查

| 结构 / 常量 | 关键字段与约定 |
|---|---|
| `CurrencyIds` | `"gold"`（正式新档序章初始 `0`，默认配置常量 `10000`）、`"diamond"`、`"star_shard"` |
| `ClassicStarterIds` | `1`（小爆）、`4`（小酷）、`7`（小蓝） |
| `PetStorageZone` | `Bag = 0`（竞技背包）、`Warehouse = 1`（仓库）、`Released = 2`（放生回收区）、`BossBag = 3`（BOSS克星专属背包，与竞技背包独立计数，默认容量 `24`） |
| `OwnedPetInstance` | 基础：`instanceId`（`pet_0001` 递增永不复用）、`unitId`、`nickname`、`level`、`exp`、`currentHp`、`maxHp`、`storageZone`、`isElite`、`obtainedUtc`、`releasedUtc`、`extensions`；<br>**培养 V1 字段**：`talentValues[8]`、`talentTier`、`talentBP`、`cultivateCount`、`pendingRecompose`、`pendingTalentCandidate`、`boundPotentialId`、`potentialLevel`、`potentialSuspended`、`cultivationRandomCursor`、`cultivationRuleVersion`、`equippedStarGodIds` |
| `StarGodInstance` | `instanceId`、`configId`、`level`、`exp`、`equippedPetInstanceId`、`locked`、`awaitingPickup`、`cultivationQuarantined` |
| `FormationSaveData` | `activeFormationId`（竞技战术默认 `"P"`）、**`bossActiveFormationId`**（BOSS战术默认 `"P"`）、`unlockedFormations`（10 阵：`P, M, G, C, E, H, D, S, W, Q`）、`slotPetInstanceIds[5]`、**`formationSlots`**（竞技战术按阵型 ID 独立记忆站位）、**`bossFormationSlots`**（BOSS战术按阵型 ID 独立记忆站位）、**`formationLevels`**（各阵型等级 `1..10`，影响全员战力 `× (100 + Lv) / 100`；开发阶段默认 `10`，接入阵型升级玩法后新档再改 `1`）、`activeHeroPetInstanceId`、`extraTacticSlots` |
| `PaperdollSaveData` | `EquippedClothIds`、`UnlockedClothIds`、`UnlockedMountSkinIds`、`UnlockedQiqiIds`、`ActiveMountSkinId`、`IsFlying`、`FlyForm`、`ActiveQiqiId`、`QiqiFollowing`、`QiqiInitialized`、`FollowPetInstanceId`（完整契约见 [paperdoll-system.md](../world/paperdoll-system.md)） |
| `MainQuestProgress` | `chapterId`、`questId`、`stepIndex`、`summary`、`completedQuestIds` |
| `PlayerSaveProfile` 其他顶层字段 | `prologue_step`（`PrologueStep`）、`sharedExpPool`、`cultivationRandomCursor`、`litMentorMask`、`activeHuntMentor`、`itemInventory`（数字键走 `Dictionary<int, int>`，命名道具走 `GetItemCount`/`AddItem`）、`ownedStarGods`、`claimedRewardFlags`、`clearedChallengeIds`、`extData`（`Dictionary<string, string>`，如挑战小游戏胜场计数） |

### 必须维持的数据不变量（Invariants）
1. **双背包与仓库同步**：`BagOrder` 严格与 `StorageZone == Bag` 的竞技精灵对应，`BossBagOrder` 严格与 `StorageZone == BossBag` 的 BOSS克星（`ClassicBossKillerIds` / `Faction == "BOSS克星"`）对应；各自超出 `BagCapacity`（默认 12）/ `BossBagCapacity`（默认 24）时自动转入 `Warehouse`；旧档原在 `Bag` 中的 BOSS克星在 `MigrateAndNormalize()` 时自动无损迁入 `BossBag` 并保留布阵槽位。
2. **出战阵型唯一性**：`Tactics.SlotPetInstanceIds[0..4]`（以及 `FormationSlots[id]`）中**只能**存放当前处于 `Bag` 或 `BossBag`（`IsActiveBagZone`）的 `instanceId`，且同一只精灵最多占 1 个槽位；`MovePetToWarehouse` / `ReleasePet` 自动下阵并清理跟随宠。
3. **图鉴永久保留**：`CollectedUnitIds` 只增不减；`ReleasePet()` 移入 `Released`、取消精英/下阵/跟随，但**绝不**从 `CollectedUnitIds` 移除，且支持 `RestoreReleasedPet()` 恢复。
4. **纸片人互斥与奇奇防覆盖**：`ActiveMountSkinId > 0` 时强制 `IsFlying = false`；`QiqiInitialized` 防止重复覆盖玩家手动关闭奇奇跟随。
5. **修改后持久化**：任何修改 `ActiveSave` 的 UI/任务/挑战/纸片人逻辑，变更后必须调用 `GameFlowManager.Instance.SaveActive()` 落盘并广播 `OnSaveUpdated`。

---

## 2. 通用原子发奖契约 (`RewardService`)

所有任务、挑战、小游戏、商店、新手礼包发奖均应通过 `GameFlowManager.Instance.GrantRewards(entries, claimFlagId)`（委托 `RewardService.GrantRewards`）：

- **支持的 `RewardType`**：`Currency`（`CurrencyIds.*`）、`Item`（数字 ID 或命名道具 ID 如 `"kingroad_medal"`）、`Pet`（整型 `unitId` 字符串 + `Level`，自动按培养快照回填满血上限）、`StarGod`（整型 `configId`）、`Formation`（阵型代码）。
- **幂等防重领**：传入非空 `claimFlagId` 后，已领取直接返回 `AlreadyClaimed = true` 且零副作用；首次发放成功自动记录到 `ClaimedRewardFlags`。
- **UI 弹窗联动**：发放成功且非重复领取时，`GameFlowManager` 自动落盘并触发 `OnRewardsGranted(RewardGrantResult)`，由 `MainHudController` 拉起 `RewardModalController`。

---

## 3. 等级、培养体系 v1 与无损进化契约

- **现役权威数值管线**：自 Stage 5b 起，精灵面板计算、天赋洗练、星神吞噬/猎星与潜能激发全部由 **`PetStatCalculatorV1`** + **`PetCultivationServiceV1`**（读取 `Assets/_Project/Configs/cultivation-v1/*.json`）统一驱动，详见 [精灵培养体系v1.md](./精灵培养体系v1.md)；旧 `PetProgressionService` / `PetStatCalculator` 仅保留作经验曲线表、基础进化边与旧测试兼容。
- **战斗经验与自动进化**：`ApplyBattleExpAndEvolution` 与 V1 战后结算对所有 `IsActiveBagZone`（`Bag` + `BossBag`）的参战精灵生效，按 `pet-progression.json` 累计升级并检查 20/50 级等常规进化；**挑战专属进化**（如 `阿修 511 → 修尔 1002`）由 `ChallengeCoreService` 在保留等级、天赋、星神、潜能与挂起兼容规则的前提下原地切换 `UnitId`、记录图鉴并重算 `MaxHp`。
- **恢复规则**：精灵医院泉水走免费恢复（`HealAllBagPetsFreeAndSave`）；精灵背包一键回血走金币付费路径（`HealAllBagPetsPaidAndSave`），确保医院在全流程的长期价值。

---

## 4. 大世界 ↔ 战斗完整往返契约 (`BattleV1Bridge` + `BattleSaveBridge` + `GameFlowManager`)

1. **发起战斗（大世界 / 挑战 / 任务 / 野外 / 图鉴试用）**：
   - 常规/挑战/野外战通过 `GameFlowManager.CreateBattleRequestFromSave(...)`（或战前准备弹窗 `PreBattlePrepModal` / `PreBattleLoadoutService`）读取 `ActiveSave.Tactics` 出战阵容，调用 `LaunchBattleScene(request)` 切入 `BattleSandbox`（带 `SceneLoadingOverlay` 过场与自动停 BGM）。
2. **构建战斗输入（默认走 V1 引擎）**：
   - **默认正式链路（`BattleV1Bridge` / `BattleSaveBridge.BuildCampaignV1` → `BattleEngineV1`）**：基于 `CultivationV1Catalog`（149 宠 + 25×25 克制矩阵 + 36 潜能）与 `PetStatCalculatorV1` 冻结双方入场面板、先天概率、气势、英雄光环与当前残血 `initialHp`，经 `ClassicSkillBook` 绑定官方编号技能；支持挑战节点的精确 9 宫格敌阵与 `IsBoss` / `BossHpMultiplierBP` 覆写。
   - **序章脚本教学战兼容链路**：`IntroVision` / `FirstBattleWin` / `SecondBattleLose` / `RematchAndGraduate` 仍走旧 `BattleEngine`（`ClassicBaseV2`）以保证既有固定种子教学脚本 100% 确定性不变。
   - **图鉴精灵试用无副作用旁路（`PetTrial`）**：由 `PetTrialService.Plan` 经 `BattleSaveBridge.PrepareV1` 走正式 V1 引擎，但**完全跳过**生命回写、经验发放、捕捉、任务推进与存档落盘，战后仅生成 `PetTrialReport` 供查看（见 [pet-trial.md](../battle/pet-trial.md)）。
3. **战后回写顺序（`GameFlowManager.CompleteBattleTransition(result)`）**：
   1. 按实例回写残血：幸存者按 `ceil(剩余生命 × 个人生命上限 / 入场生命上限)` 写回 `CurrentHp`，阵亡写 `0`（不因回放重复写入）。
   2. 发放参战经验与自动进化，写入 `result.ExpChanges`。
   3. 若 `result.Victory == true`：标记 `MarkChallengeCleared(challengeId)`（或回调挑战链/主线节点），并按 `request.RewardClaimFlagId` 原子发放 `request.RewardsOnWin`。
   4. 清空 `PendingBattle`，调用 `SaveActive()` 落盘并广播 `OnSaveUpdated` / `OnRewardsGranted`。

---

## 5. 跨模块事件订阅约定

- `GameFlowManager.OnSaveUpdated`：存档落盘后触发，仅常驻激活对象（`MainHudController`、`WorldLoopHost` 等）订阅；默认隐藏的子面板一律在 `Open()` 中读取最新 `ActiveSave`，**禁止**在 inactive 面板的 `Start()` 中订阅事件。
- `GameFlowManager.OnRewardsGranted`：由 `MainHudController` 统一监听并拉起 `RewardModalController`。
- `WorldBgmPlayer.OnMuteChanged`：静音状态切换时通知底栏音乐按钮刷新状态。
