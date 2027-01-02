using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public static partial class ChallengeCoreService
    {
        public static FiveKingChainConfig ParseFiveKingChain(string json)
        {
            var cfg = JsonConvert.DeserializeObject<FiveKingChainConfig>(json,
                new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error });
            var stages = cfg.XiuErTest.Stages.OrderBy(x => x.TabIndex).ToArray();
            if (cfg.SchemaVersion != 1 || cfg.RequiredTrialClears < 1 || cfg.RequiredTrialClears > stages.Length ||
                stages.Where((x, i) => x.TabIndex != i).Any() ||
                stages.Select(x => x.NodeId).Distinct().Count() != stages.Length)
                throw new FormatException("挑战关卡编号或解锁条件无效");
            cfg.XiuErTest.Stages = stages;
            return cfg;
        }

        public static readonly int[] BusixingUnitIds = { 600, 1584, 1818, 1819 };
        public const string LittleStrongWinPrefix = "littlestrong_win_";
        public const int LittleStrongBasePetUnitId = 598;
        public const int LittleStrongMidPetUnitId = 599;
        public const int LittleStrongPetUnitId = 600;
        public const int LittleStrongPetLevel = 10;
        public const string LittleStrongBigExpFruitItemId = "6";
        public const int LittleStrongReplayFruitCount = 1;
        public const int LittleStrongReplayGoldAmount = 150;
        public const string LittleStrongSkillFlag = "littlestrong_star_skill_unlocked";
        internal const string LittleStrongStarFlag = "littlestrong_changsheng_18";
        const string LittleStrongPetFlag = "littlestrong_claim_pet_598";

        public static bool HasOwnedBusixing(PlayerSaveProfile save) =>
            save.OwnedPets.Any(p => p.StorageZone != PetStorageZone.Released && BusixingUnitIds.Contains(p.UnitId));

        public static bool TryCompleteAxiuPkComic(PlayerSaveProfile save, FiveKingChainConfig cfg, out string error)
        {
            if (!HasOwnedBusixing(save))
            {
                error = "需要背包或仓库中拥有星·不死星！";
                return false;
            }
            save.MarkChallengeCleared(cfg.AxiuGet.NodeId);
            error = null;
            return true;
        }

        public static int GetLittleStrongWinCount(PlayerSaveProfile save) =>
            Enumerable.Range(1, 5).Count(i => save.ClearedChallengeIds.Contains($"{LittleStrongWinPrefix}{i}"));

        public static bool HasLittleStrongStarSkill(PlayerSaveProfile save) => save.HasClaimedReward(LittleStrongSkillFlag);

        public struct LittleStrongWinReward
        {
            public int NewWinCount;
            public bool GrantedPet;
            public OwnedPetInstance Pet;
            public int FruitCount;
            public int GoldAmount;
            public bool UnlockedStarSkill;
            public bool IsReplayReward;
        }

        public static LittleStrongWinReward RecordLittleStrongWin(PlayerSaveProfile save, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg)
        {
            var reward = new LittleStrongWinReward { NewWinCount = GetLittleStrongWinCount(save) };
            if (reward.NewWinCount >= 5)
            {
                // A-type challenge minigame post-milestone replay reward (infinite tries, lightweight income)
                reward.IsReplayReward = true;
                reward.FruitCount = LittleStrongReplayFruitCount;
                reward.GoldAmount = LittleStrongReplayGoldAmount;
                save.AddItem(LittleStrongBigExpFruitItemId, reward.FruitCount);
                save.AddCurrency(CurrencyIds.Gold, reward.GoldAmount);
                return reward;
            }

            int win = reward.NewWinCount + 1;
            switch (win)
            {
                case 1:
                case 2:
                case 4:
                    reward.FruitCount = win == 1 ? 1 : 2;
                    save.AddItem(LittleStrongBigExpFruitItemId, reward.FruitCount);
                    if (win == 4)
                    {
                        reward.GoldAmount = 100;
                        save.AddCurrency(CurrencyIds.Gold, reward.GoldAmount);
                    }
                    break;
                case 3 when !save.HasClaimedReward(LittleStrongPetFlag):
                    reward.Pet = new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg)
                        .AcquirePet(LittleStrongBasePetUnitId, PetSourceV1.UniqueFirstClear, LittleStrongPetLevel);
                    if (reward.Pet == null) return reward;
                    save.RecordCollectedUnit(LittleStrongBasePetUnitId);
                    save.ClaimedRewardFlags.Add(LittleStrongPetFlag);
                    reward.GrantedPet = true;
                    break;
                case 5:
                    reward.UnlockedStarSkill = !HasLittleStrongStarSkill(save);
                    break;
            }
            save.MarkChallengeCleared($"{LittleStrongWinPrefix}{win}");
            reward.NewWinCount = win;
            return reward;
        }

        public static OwnedPetInstance FindLittleStrongPet(PlayerSaveProfile save, int unitId) =>
            save.OwnedPets.Where(x => x.StorageZone != PetStorageZone.Released && x.UnitId == unitId)
                .OrderByDescending(x => PlayerSaveProfile.IsActiveBagZone(x.StorageZone)).ThenByDescending(x => x.Level).FirstOrDefault();

        public static bool TryUnlockLittleStrongStarSkill(PlayerSaveProfile save, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg, out OwnedPetInstance evolved, out string error)
        {
            evolved = null;
            if (HasLittleStrongStarSkill(save)) error = "已经解封过星·不死星的星力技能了。";
            else if (GetLittleStrongWinCount(save) < 5) error = "需先累计试炼成功 5 次才能解封星力技能！";
            else if (FindLittleStrongPet(save, LittleStrongMidPetUnitId) is not OwnedPetInstance pet)
            {
                error = FindLittleStrongPet(save, LittleStrongBasePetUnitId) != null
                    ? "小不需先升至 30 级进化为【不死星】，再回来解封星力技能！"
                    : "背包或仓库中没有【不死星】，请先将小不升至 30 级进化为不死星！";
            }
            else if (!v1Data.Stars.ContainsKey(18) ||
                !new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg).EvolveByChallenge(pet, LittleStrongPetUnitId))
                error = "不死星当前无法解封进化。";
            else
            {
                evolved = pet;
                GrantLittleStrongStar(save, v1Data, pet);
                save.ClaimedRewardFlags.Add(LittleStrongSkillFlag);
                error = null;
                return true;
            }
            return false;
        }

        // Once per unlock, including saves from before the bundled star was restored.
        internal static void GrantLittleStrongStar(PlayerSaveProfile save, CultivationV1Catalog data, OwnedPetInstance pet)
        {
            if (save.HasClaimedReward(LittleStrongStarFlag)) return;
            var gift = new StarGodInstance { InstanceId = LittleStrongStarFlag, ConfigId = 18 };
            var slots = pet.EquippedStarGodIds;
            int open = data.Pets[pet.UnitId].OpenSlots(pet.Level);
            int slot = slots.IndexOf(null);
            if (slot < 0) slot = slots.Count;
            bool duplicate = save.OwnedStarGods.Any(s => s.ConfigId == gift.ConfigId && slots.Contains(s.InstanceId));
            save.OwnedStarGods.Add(gift);
            save.ClaimedRewardFlags.Add(LittleStrongStarFlag);
            if (duplicate || slot >= open) return;
            if (slot == slots.Count) slots.Add(null);
            slots[slot] = gift.InstanceId;
            gift.EquippedPetInstanceId = pet.InstanceId;
            PetCultivationServiceV1.SetHp(pet, PetStatCalculatorV1.ComputeFromSave(data, save, pet.InstanceId).Final[6]);
        }

        public static bool HasClearedAxiuPk(PlayerSaveProfile save, FiveKingChainConfig cfg) =>
            save.ClearedChallengeIds.Contains(cfg.AxiuGet.NodeId);

        public static bool HasClaimedAxiu(PlayerSaveProfile save, FiveKingChainConfig cfg) =>
            save.ClaimedRewardFlags.Contains(cfg.AxiuGet.ClaimFlagId);

        public static bool CanClaimAxiu(PlayerSaveProfile save, FiveKingChainConfig cfg) =>
            HasClearedAxiuPk(save, cfg) && !HasClaimedAxiu(save, cfg);

        public static bool TryClaimAxiu(PlayerSaveProfile save, FiveKingChainConfig cfg, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg, out OwnedPetInstance granted, out string error)
        {
            granted = null;
            if (HasClaimedAxiu(save, cfg)) error = "已经领取过阿修了。";
            else if (!HasClearedAxiuPk(save, cfg)) error = "让阿修与星·不死星PK过后，才可领取哦！";
            else
            {
                var node = cfg.AxiuGet;
                granted = new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg)
                    .AcquirePet(node.RewardUnitId, PetSourceV1.UniqueFirstClear, node.RewardLevel);
                if (granted != null)
                {
                    save.RecordCollectedUnit(granted.UnitId);
                    save.ClaimedRewardFlags.Add(node.ClaimFlagId);
                    error = null;
                    return true;
                }
                error = "阿修领取失败，请检查精灵配置。";
            }
            return false;
        }

        public static bool IsTrialStageCleared(PlayerSaveProfile save, FiveKingChainConfig cfg, int tabIndex) =>
            save.ClearedChallengeIds.Contains(cfg.XiuErTest.Stages[tabIndex].NodeId);

        public static int GetClearedTrialCount(PlayerSaveProfile save, FiveKingChainConfig cfg) =>
            cfg.XiuErTest.Stages.Count(x => save.ClearedChallengeIds.Contains(x.NodeId));

        public static bool HasEarnedXiuErHeart(PlayerSaveProfile save, FiveKingChainConfig cfg) =>
            GetClearedTrialCount(save, cfg) >= cfg.RequiredTrialClears;

        public static bool HasEvolvedXiuEr(PlayerSaveProfile save, FiveKingChainConfig cfg) =>
            save.ClaimedRewardFlags.Contains(cfg.XiuErTest.EvolveClaimFlagId);

        public static OwnedPetInstance FindEvolvableAxiu(PlayerSaveProfile save, FiveKingChainConfig cfg) =>
            save.OwnedPets.Where(x => x.StorageZone != PetStorageZone.Released && x.UnitId == cfg.SmallKingUnitId)
                .OrderByDescending(x => PlayerSaveProfile.IsActiveBagZone(x.StorageZone)).ThenByDescending(x => x.Level).FirstOrDefault();

        public static bool TryEvolveAxiuToXiuEr(PlayerSaveProfile save, FiveKingChainConfig cfg, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg, out OwnedPetInstance evolved, out string error)
        {
            evolved = null;
            if (HasEvolvedXiuEr(save, cfg)) error = "已经使用过修尔之心。";
            else if (!HasEarnedXiuErHeart(save, cfg)) error = $"请先通过{cfg.RequiredTrialClears}个考验。";
            else if (FindEvolvableAxiu(save, cfg) is not OwnedPetInstance pet) error = "请先获得阿修。";
            else if (!new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg).EvolveByChallenge(pet, cfg.EvolvedUnitId))
                error = "阿修当前无法进化。";
            else
            {
                evolved = pet;
                save.ClaimedRewardFlags.Add(cfg.XiuErTest.EvolveClaimFlagId);
                error = null;
                return true;
            }
            return false;
        }

        public static int ComputeEnemyFormationPower(CultivationV1Catalog data, FormationTrialStageDef stage)
        {
            int power = 0;
            foreach (var enemy in stage.Enemies)
            {
                if (data == null || !data.Pets.TryGetValue(enemy.UnitId, out var pet)) return stage.OfficialPower;
                power += PetStatCalculatorV1.Compute(data, new OwnedPetInstance
                {
                    UnitId = enemy.UnitId, Level = enemy.Level, TalentValues = Enumerable.Repeat(15, 8).ToArray(),
                    BoundPotentialId = pet.RecPotential
                }).CurrentPower;
            }
            return power > 0
                ? PetStatCalculatorV1.ApplyFormationLevelPower(power, FormationSaveData.DefaultFormationLevel)
                : stage.OfficialPower;
        }

        public const int AruiPetUnitId = 856;
        public const int AruiPetLevel = 10;
        public const int AruiRunDurationSeconds = 60;
        public const int AruiReplayMinFruits = 15;
        public const int AruiReplayFruitCount = 1;
        public const int AruiReplayGoldAmount = 150;
        public const string AruiClearedNodeId = "aruiprevolve_cleared";
        public const string AruiClaimPetFlag = "challenge_claim_arui_856";
        public const string AruiFruitKeyPrefix = "aruiprevolve_fruit_";
        public static readonly int[] AruiFruitNeeds = { 30, 25, 30, 25 };
        public static readonly string[] AruiFruitNames = { "肥肥果", "坚韧之果", "瘦身果", "力量之果" };

        public static int GetAruiFruitCount(PlayerSaveProfile save, int index)
        {
            if (save?.ExtData == null || index < 0 || index >= AruiFruitNeeds.Length) return 0;
            return save.ExtData.TryGetValue($"{AruiFruitKeyPrefix}{index}", out var raw) && int.TryParse(raw, out int value)
                ? Math.Clamp(value, 0, AruiFruitNeeds[index])
                : 0;
        }

        public static int[] GetAruiFruitCounts(PlayerSaveProfile save)
        {
            var counts = new int[AruiFruitNeeds.Length];
            for (int i = 0; i < counts.Length; i++) counts[i] = GetAruiFruitCount(save, i);
            return counts;
        }

        public static bool HasCompletedAruiFruits(PlayerSaveProfile save)
        {
            for (int i = 0; i < AruiFruitNeeds.Length; i++)
                if (GetAruiFruitCount(save, i) < AruiFruitNeeds[i]) return false;
            return true;
        }

        public static bool HasClaimedArui(PlayerSaveProfile save) =>
            save != null && save.HasClaimedReward(AruiClaimPetFlag);

        public struct AruiFruitRunResult
        {
            public int[] AddedFruits;
            public int[] TotalFruits;
            public int RunTotalFruits;
            public bool GrantedPet;
            public OwnedPetInstance Pet;
            public bool IsReplayReward;
            public int ReplayFruitCount;
            public int ReplayGoldAmount;
        }

        public static bool TryClaimAruiPet(PlayerSaveProfile save, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg, out OwnedPetInstance pet, out string error)
        {
            pet = null;
            if (HasClaimedArui(save))
            {
                error = "已经领取过阿瑞了。";
                return false;
            }
            if (!HasCompletedAruiFruits(save))
            {
                error = "还需集齐四种果实才能领取阿瑞！";
                return false;
            }
            pet = new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg)
                .AcquirePet(AruiPetUnitId, PetSourceV1.UniqueFirstClear, AruiPetLevel);
            if (pet == null)
            {
                error = "阿瑞领取失败，请检查精灵配置。";
                return false;
            }
            save.RecordCollectedUnit(AruiPetUnitId);
            save.MarkChallengeCleared(AruiClearedNodeId);
            save.ClaimedRewardFlags.Add(AruiClaimPetFlag);
            error = null;
            return true;
        }

        public static AruiFruitRunResult RecordAruiFruitRun(PlayerSaveProfile save, int[] caughtFruits,
            CultivationV1Catalog v1Data, PetProgressionConfig progCfg, CultivationConfigs cultCfg)
        {
            int n = AruiFruitNeeds.Length;
            var added = new int[n];
            int runTotal = 0;
            for (int i = 0; i < n; i++)
            {
                int v = caughtFruits != null && i < caughtFruits.Length ? Math.Max(0, caughtFruits[i]) : 0;
                added[i] = v;
                runTotal += v;
            }

            bool alreadyClaimed = HasClaimedArui(save);
            if (!alreadyClaimed)
            {
                save.ExtData ??= new System.Collections.Generic.Dictionary<string, string>();
                for (int i = 0; i < n; i++)
                {
                    int next = Math.Min(AruiFruitNeeds[i], GetAruiFruitCount(save, i) + added[i]);
                    save.ExtData[$"{AruiFruitKeyPrefix}{i}"] = next.ToString();
                }
            }

            var result = new AruiFruitRunResult
            {
                AddedFruits = added,
                TotalFruits = GetAruiFruitCounts(save),
                RunTotalFruits = runTotal
            };

            if (alreadyClaimed)
            {
                if (runTotal >= AruiReplayMinFruits)
                {
                    result.IsReplayReward = true;
                    result.ReplayFruitCount = AruiReplayFruitCount;
                    result.ReplayGoldAmount = AruiReplayGoldAmount;
                    save.AddItem(LittleStrongBigExpFruitItemId, result.ReplayFruitCount);
                    save.AddCurrency(CurrencyIds.Gold, result.ReplayGoldAmount);
                }
                return result;
            }

            if (HasCompletedAruiFruits(save) &&
                TryClaimAruiPet(save, v1Data, progCfg, cultCfg, out var pet, out _))
            {
                result.GrantedPet = true;
                result.Pet = pet;
            }
            return result;
        }

        // === LifeKing (阿瑞进化: 神盾/神拳阿瑞斯) ===
        public const string LifeKingPowerKey = "lifeking_comprehend_power";
        public const string LifeKingEvolveTypeKey = "lifeking_evolve_type"; // 1=神拳(1014), 2=神盾(1004)
        public const string LifeKingTruthPrefix = "lifeking_truth_";

        public static LifeKingChainConfig ParseLifeKingChain(string json)
        {
            var cfg = JsonConvert.DeserializeObject<LifeKingChainConfig>(json,
                new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error });
            if (cfg.SchemaVersion != 1 || cfg.TotalComprehendPower < 100 || cfg.Truth1Stages?.Length != 3 ||
                cfg.TruthBosses?.Length != 3 || cfg.DailyDuel == null)
                throw new FormatException("生命之王进化配置无效");
            return cfg;
        }

        public static int GetLifeKingPower(PlayerSaveProfile save, LifeKingChainConfig cfg)
        {
            if (save?.ExtData == null) return 0;
            return save.ExtData.TryGetValue(LifeKingPowerKey, out var raw) && int.TryParse(raw, out int v)
                ? Math.Clamp(v, 0, cfg.TotalComprehendPower)
                : 0;
        }

        static void SetLifeKingPower(PlayerSaveProfile save, LifeKingChainConfig cfg, int value)
        {
            save.ExtData ??= new System.Collections.Generic.Dictionary<string, string>();
            save.ExtData[LifeKingPowerKey] = Math.Clamp(value, 0, cfg.TotalComprehendPower).ToString();
        }

        public static bool IsLifeKingTruth1StageCleared(PlayerSaveProfile save, LifeKingChainConfig cfg, int stageIndex) =>
            stageIndex >= 0 && stageIndex < cfg.Truth1Stages.Length &&
            save.ClearedChallengeIds.Contains(cfg.Truth1Stages[stageIndex].NodeId);

        public static int GetNextLifeKingTruth1StageIndex(PlayerSaveProfile save, LifeKingChainConfig cfg)
        {
            for (int i = 0; i < cfg.Truth1Stages.Length; i++)
                if (!IsLifeKingTruth1StageCleared(save, cfg, i)) return i;
            return cfg.Truth1Stages.Length - 1;
        }

        public static bool IsLifeKingTruthCleared(PlayerSaveProfile save, LifeKingChainConfig cfg, int truthId) =>
            truthId >= 1 && truthId <= 4 && save.ClearedChallengeIds.Contains($"{LifeKingTruthPrefix}{truthId}");

        public static bool IsLifeKingTruthUnlocked(PlayerSaveProfile save, LifeKingChainConfig cfg, int truthId) =>
            truthId == 1 || (truthId >= 2 && truthId <= 4 && IsLifeKingTruthCleared(save, cfg, truthId - 1));

        public static bool HasEvolvedLifeKing(PlayerSaveProfile save, LifeKingChainConfig cfg) =>
            save != null && save.HasClaimedReward(cfg.EvolveClaimFlagId);

        public static int GetLifeKingEvolveType(PlayerSaveProfile save)
        {
            if (save?.ExtData == null) return 0;
            return save.ExtData.TryGetValue(LifeKingEvolveTypeKey, out var raw) && int.TryParse(raw, out int v) ? v : 0;
        }

        public static bool CanEvolveLifeKing(PlayerSaveProfile save, LifeKingChainConfig cfg) =>
            GetLifeKingPower(save, cfg) >= cfg.TotalComprehendPower && !HasEvolvedLifeKing(save, cfg);

        public static OwnedPetInstance FindEvolvableArui(PlayerSaveProfile save, LifeKingChainConfig cfg) =>
            save.OwnedPets.Where(x => x.StorageZone != PetStorageZone.Released && x.UnitId == cfg.SmallKingUnitId)
                .OrderByDescending(x => PlayerSaveProfile.IsActiveBagZone(x.StorageZone))
                .ThenByDescending(x => x.Level).FirstOrDefault();

        public struct LifeKingBattleOutcome
        {
            public int PowerGained;
            public int NewPower;
            public int GoldAwarded;
            public int NewlyClearedTruthId; // 1..4 if this victory newly completed a Truth
        }

        public static LifeKingBattleOutcome RecordLifeKingVictory(PlayerSaveProfile save, LifeKingChainConfig cfg,
            int truthId, int truth1StageIndex = 0)
        {
            var res = new LifeKingBattleOutcome { NewPower = GetLifeKingPower(save, cfg) };
            int gain = 0;
            if (truthId == 0)
            {
                gain = cfg.DailyDuelPowerGain;
            }
            else if (truthId == 1)
            {
                if (truth1StageIndex < 0 || truth1StageIndex >= cfg.Truth1Stages.Length) return res;
                var stage = cfg.Truth1Stages[truth1StageIndex];
                if (!save.ClearedChallengeIds.Contains(stage.NodeId))
                {
                    save.MarkChallengeCleared(stage.NodeId);
                    res.GoldAwarded = GrantFirstClearGoldOnce(save, stage.NodeId, stage.FirstClearGold);
                }
                if (!IsLifeKingTruthCleared(save, cfg, 1) &&
                    Enumerable.Range(0, cfg.Truth1Stages.Length).All(i => IsLifeKingTruth1StageCleared(save, cfg, i)))
                {
                    save.MarkChallengeCleared($"{LifeKingTruthPrefix}1");
                    gain = cfg.Truth1PowerGain;
                    res.NewlyClearedTruthId = 1;
                }
            }
            else if (truthId is >= 2 and <= 4)
            {
                var boss = cfg.TruthBosses.FirstOrDefault(b => b.TruthId == truthId);
                if (boss == null) return res;
                if (!save.ClearedChallengeIds.Contains(boss.Stage.NodeId))
                {
                    save.MarkChallengeCleared(boss.Stage.NodeId);
                    res.GoldAwarded = GrantFirstClearGoldOnce(save, boss.Stage.NodeId, boss.Stage.FirstClearGold);
                }
                if (!IsLifeKingTruthCleared(save, cfg, truthId))
                {
                    save.MarkChallengeCleared($"{LifeKingTruthPrefix}{truthId}");
                    gain = boss.PowerGain;
                    res.NewlyClearedTruthId = truthId;
                }
            }

            if (gain > 0)
            {
                int before = GetLifeKingPower(save, cfg);
                int after = Math.Min(cfg.TotalComprehendPower, before + gain);
                SetLifeKingPower(save, cfg, after);
                res.PowerGained = after - before;
                res.NewPower = after;
            }
            return res;
        }

        static int GrantFirstClearGoldOnce(PlayerSaveProfile save, string nodeId, int gold)
        {
            if (gold <= 0) return 0;
            string flag = "clear_" + nodeId;
            if (save.HasClaimedReward(flag)) return 0;
            save.ClaimedRewardFlags.Add(flag);
            save.AddCurrency(CurrencyIds.Gold, gold);
            return gold;
        }

        // evolveType: 1 = 神拳阿瑞斯 (1014), 2 = 神盾阿瑞斯 (1004)
        public static bool TryEvolveAruiToLifeKing(PlayerSaveProfile save, LifeKingChainConfig cfg, int evolveType,
            CultivationV1Catalog v1Data, PetProgressionConfig progCfg, CultivationConfigs cultCfg,
            out OwnedPetInstance evolved, out string error)
        {
            evolved = null;
            int targetUnitId = evolveType == 1 ? cfg.FistUnitId : evolveType == 2 ? cfg.ShieldUnitId : 0;
            if (targetUnitId == 0) error = "无效的进化方向。";
            else if (HasEvolvedLifeKing(save, cfg)) error = "阿瑞已经完成过生命之王进化了。";
            else if (GetLifeKingPower(save, cfg) < cfg.TotalComprehendPower) error = $"需要蓄满 {cfg.TotalComprehendPower} 点领悟之力才能进化！";
            else if (FindEvolvableArui(save, cfg) is not OwnedPetInstance pet) error = "背包或仓库中没有【阿瑞】，请先在生命之殿获取阿瑞！";
            else if (!new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg).EvolveByChallenge(pet, targetUnitId))
                error = "阿瑞当前无法进化，请检查进化配置。";
            else
            {
                evolved = pet;
                save.RecordCollectedUnit(targetUnitId);
                save.ClaimedRewardFlags.Add(cfg.EvolveClaimFlagId);
                save.ExtData ??= new System.Collections.Generic.Dictionary<string, string>();
                save.ExtData[LifeKingEvolveTypeKey] = evolveType.ToString();
                error = null;
                return true;
            }
            return false;
        }

        // === GetFiveKings (免费得小五王消消乐 -> 小天 713) ===
        public const int XiaoTianUnitId = 713;
        public const int XiaoTianGrantLevel = 10;
        public const string XiaoTianClaimFlag = "challenge_claim_xiaotian_713";
        public const string XiaoTianClearedNodeId = "getfivekings_xiaotian";
        public const string XiaoTianMatKeyPrefix = "getfivekings_xt_mat_";
        public const int XiaoTianReplayMinCleared = 30;
        public const int XiaoTianReplayFruitCount = 1;
        public const int XiaoTianReplayGoldAmount = 150;
        public static readonly int[] XiaoTianMatNeeds = { 100, 100, 100, 100, 30 };
        public static readonly string[] XiaoTianMatNames = { "炽魂石", "黄琥珀", "黄金", "灵火", "小天之印" };

        public static int GetXiaoTianMaterialCount(PlayerSaveProfile save, int index)
        {
            if (save?.ExtData == null || index < 0 || index >= XiaoTianMatNeeds.Length) return 0;
            return save.ExtData.TryGetValue($"{XiaoTianMatKeyPrefix}{index}", out var raw) &&
                   int.TryParse(raw, out int v) ? Math.Max(0, v) : 0;
        }

        public static int[] GetXiaoTianMaterialCounts(PlayerSaveProfile save)
        {
            var arr = new int[XiaoTianMatNeeds.Length];
            for (int i = 0; i < arr.Length; i++) arr[i] = GetXiaoTianMaterialCount(save, i);
            return arr;
        }

        public static bool HasCompletedXiaoTianMaterials(PlayerSaveProfile save)
        {
            for (int i = 0; i < XiaoTianMatNeeds.Length; i++)
                if (GetXiaoTianMaterialCount(save, i) < XiaoTianMatNeeds[i]) return false;
            return true;
        }

        public static bool HasClaimedXiaoTian(PlayerSaveProfile save) =>
            save != null && save.HasClaimedReward(XiaoTianClaimFlag);

        public struct XiaoTianMatch3RunResult
        {
            public int[] Added;
            public int[] Totals;
            public int RunTotal;
            public bool ReadyToClaim;
            public bool IsReplayReward;
            public int ReplayFruitCount;
            public int ReplayGoldAmount;
        }

        public static XiaoTianMatch3RunResult RecordXiaoTianMatch3Run(PlayerSaveProfile save, int[] cleared)
        {
            int n = XiaoTianMatNeeds.Length;
            var added = new int[n];
            int runTotal = 0;
            for (int i = 0; i < n; i++)
            {
                int v = cleared != null && i < cleared.Length ? Math.Max(0, cleared[i]) : 0;
                added[i] = v;
                runTotal += v;
            }
            bool claimed = HasClaimedXiaoTian(save);
            if (!claimed)
            {
                save.ExtData ??= new System.Collections.Generic.Dictionary<string, string>();
                for (int i = 0; i < n; i++)
                {
                    int next = Math.Min(XiaoTianMatNeeds[i], GetXiaoTianMaterialCount(save, i) + added[i]);
                    save.ExtData[$"{XiaoTianMatKeyPrefix}{i}"] = next.ToString();
                }
            }
            var res = new XiaoTianMatch3RunResult
            {
                Added = added,
                Totals = GetXiaoTianMaterialCounts(save),
                RunTotal = runTotal,
                ReadyToClaim = !claimed && HasCompletedXiaoTianMaterials(save)
            };
            if (claimed && runTotal >= XiaoTianReplayMinCleared)
            {
                res.IsReplayReward = true;
                res.ReplayFruitCount = XiaoTianReplayFruitCount;
                res.ReplayGoldAmount = XiaoTianReplayGoldAmount;
                save.AddItem(LittleStrongBigExpFruitItemId, res.ReplayFruitCount);
                save.AddCurrency(CurrencyIds.Gold, res.ReplayGoldAmount);
            }
            return res;
        }

        public static bool TryClaimXiaoTian(PlayerSaveProfile save, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg, out OwnedPetInstance pet, out string error)
        {
            pet = null;
            if (HasClaimedXiaoTian(save)) { error = "已经领取过小天了。"; return false; }
            if (!HasCompletedXiaoTianMaterials(save)) { error = "还需集齐全部印章材料才能领取小天！"; return false; }
            pet = new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg)
                .AcquirePet(XiaoTianUnitId, PetSourceV1.UniqueFirstClear, XiaoTianGrantLevel);
            if (pet == null) { error = "小天领取失败，请检查精灵配置。"; return false; }
            save.RecordCollectedUnit(XiaoTianUnitId);
            save.MarkChallengeCleared(XiaoTianClearedNodeId);
            save.ClaimedRewardFlags.Add(XiaoTianClaimFlag);
            error = null;
            return true;
        }

        // === GetDiShiTian (小天 713 -> 帝释天 1003 进化 + 星神界飞行小游戏 + 三选一神技强化) ===
        public const int DiShiTianUnitId = 1003;
        public const int DiShiTianEvolveMinLevel = 70;
        public const int DiShiTianMaxStrength = 500;
        public const int DiShiTianMaxWisdom = 500;
        public const int DiShiTianMidInspiration = 600;
        public const int DiShiTianHighInspiration = 1000;
        public const string DiShiTianEvolveFlag = "challenge_evolve_dishitian_1003";
        public const string DiShiTianEvolvedNodeId = "getdishitian_evolved";
        public const string DiShiTianSeenIntroFlag = "getdishitian_seen_oneoff";
        public const string DiShiTianSeenEvoMovFlag = "getdishitian_seen_evo_mov";
        public const string DiShiTianStrengthKey = "dishitian_strength";
        public const string DiShiTianWisdomKey = "dishitian_wisdom";
        public const string DiShiTianStrUsedKey = "dishitian_str_used_ids";
        public const string DiShiTianWisUsedKey = "dishitian_wis_used_ids";
        public const string DiShiTianChipKeyPrefix = "dishitian_chip_";
        public const string DiShiTianActiveSkillKey = "dishitian_skill_id";
        public const string DiShiTianSkillInspPrefix = "dishitian_skill_insp_";
        public const string DiShiTianSkillLearnedPrefix = "dishitian_skill_learned_";
        public static readonly int[] DiShiTianChipInspValues = { 2, 4, 20 };
        public static readonly string[] DiShiTianSkillNames = { "", "天神幻灭冲", "天翼翔空破", "天锁封杀阵" };
        public static readonly string[][] DiShiTianSkillDescs =
        {
            Array.Empty<string>(),
            new[] { "暴击率增加15%", "暴击率增加35%", "暴击率增加60%" },
            new[] { "闪避率增加15%", "闪避率增加35%", "闪避率增加60%" },
            new[] { "伤害增加10%", "伤害增加20%", "伤害增加35%" }
        };

        static int ReadExtInt(PlayerSaveProfile save, string key, int max = int.MaxValue)
        {
            if (save?.ExtData == null || !save.ExtData.TryGetValue(key, out var raw) || !int.TryParse(raw, out int v))
                return 0;
            return Math.Clamp(v, 0, max);
        }

        static HashSet<string> ReadExtIdSet(PlayerSaveProfile save, string key)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (save?.ExtData != null && save.ExtData.TryGetValue(key, out var raw) && !string.IsNullOrEmpty(raw))
                foreach (var s in raw.Split(','))
                    if (!string.IsNullOrEmpty(s)) set.Add(s);
            return set;
        }

        static void WriteExtIdSet(PlayerSaveProfile save, string key, HashSet<string> set)
        {
            save.ExtData ??= new System.Collections.Generic.Dictionary<string, string>();
            save.ExtData[key] = string.Join(",", set.OrderBy(x => x, StringComparer.Ordinal));
        }

        public static int GetDiShiTianStrength(PlayerSaveProfile save) => ReadExtInt(save, DiShiTianStrengthKey, DiShiTianMaxStrength);
        public static int GetDiShiTianWisdom(PlayerSaveProfile save) => ReadExtInt(save, DiShiTianWisdomKey, DiShiTianMaxWisdom);
        public static bool HasEvolvedDiShiTian(PlayerSaveProfile save) => save != null && save.HasClaimedReward(DiShiTianEvolveFlag);
        public static bool HasAnyDiShiTian(PlayerSaveProfile save) =>
            save?.OwnedPets != null && save.OwnedPets.Any(p => p.StorageZone != PetStorageZone.Released && p.UnitId == DiShiTianUnitId);

        public static int ComputeDiShiTianStrengthGain(OwnedPetInstance pet) =>
            pet == null ? 0 : Math.Clamp(pet.Level * 3, 45, 300);

        public static int ComputeDiShiTianWisdomGain(OwnedPetInstance pet) =>
            pet == null ? 0 : Math.Clamp(40 + (pet.TalentValues?.Sum() ?? 0) * 2, 50, 350);

        public static bool HasUsedPetForDiShiTianPower(PlayerSaveProfile save, string instanceId, bool isStrength) =>
            !string.IsNullOrEmpty(instanceId) &&
            ReadExtIdSet(save, isStrength ? DiShiTianStrUsedKey : DiShiTianWisUsedKey).Contains(instanceId);

        public static bool CanInjectDiShiTianPower(PlayerSaveProfile save, OwnedPetInstance pet, bool isStrength, out string reason)
        {
            if (pet == null || pet.StorageZone == PetStorageZone.Released) { reason = "未选择有效精灵。"; return false; }
            if (pet.UnitId == XiaoTianUnitId) { reason = "小天不能向自身传递力量或智慧。"; return false; }
            if (isStrength)
            {
                if (GetDiShiTianStrength(save) >= DiShiTianMaxStrength) { reason = "力量值已经蓄满！"; return false; }
                if (pet.Level < 15) { reason = "需要 15 级及以上的精灵才能传递力量！"; return false; }
                if (HasUsedPetForDiShiTianPower(save, pet.InstanceId, true)) { reason = "该精灵已经传递过力量了，请换一只精灵。"; return false; }
            }
            else
            {
                if (GetDiShiTianWisdom(save) >= DiShiTianMaxWisdom) { reason = "智慧值已经蓄满！"; return false; }
                if ((pet.TalentValues?.Sum() ?? 0) < 1) { reason = "需要拥有天赋（非一无是处）的精灵才能传递智慧！"; return false; }
                if (HasUsedPetForDiShiTianPower(save, pet.InstanceId, false)) { reason = "该精灵已经传递过智慧了，请换一只精灵。"; return false; }
            }
            reason = null;
            return true;
        }

        // Single-player relief: each qualifying pet injects once for free without resetting level or talents.
        public static bool TryInjectDiShiTianPower(PlayerSaveProfile save, string instanceId, bool isStrength,
            out int gained, out int newTotal, out string error)
        {
            gained = 0;
            newTotal = isStrength ? GetDiShiTianStrength(save) : GetDiShiTianWisdom(save);
            var pet = save?.FindPet(instanceId);
            if (!CanInjectDiShiTianPower(save, pet, isStrength, out error)) return false;

            int cap = isStrength ? DiShiTianMaxStrength : DiShiTianMaxWisdom;
            int delta = isStrength ? ComputeDiShiTianStrengthGain(pet) : ComputeDiShiTianWisdomGain(pet);
            int before = newTotal;
            newTotal = Math.Min(cap, before + delta);
            gained = newTotal - before;

            save.ExtData ??= new System.Collections.Generic.Dictionary<string, string>();
            save.ExtData[isStrength ? DiShiTianStrengthKey : DiShiTianWisdomKey] = newTotal.ToString();
            string usedKey = isStrength ? DiShiTianStrUsedKey : DiShiTianWisUsedKey;
            var used = ReadExtIdSet(save, usedKey);
            used.Add(pet.InstanceId);
            WriteExtIdSet(save, usedKey, used);
            error = null;
            return true;
        }

        public static OwnedPetInstance FindEvolvableXiaoTian(PlayerSaveProfile save) =>
            save?.OwnedPets?
                .Where(p => p.StorageZone != PetStorageZone.Released && p.UnitId == XiaoTianUnitId)
                .OrderByDescending(p => PlayerSaveProfile.IsActiveBagZone(p.StorageZone))
                .ThenByDescending(p => p.Level)
                .FirstOrDefault();

        public static bool TryEvolveXiaoTianToDiShiTian(PlayerSaveProfile save, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg, out OwnedPetInstance evolved, out string error)
        {
            evolved = null;
            if (HasEvolvedDiShiTian(save)) { error = "小天已经完成过帝释天进化了。"; return false; }
            if (GetDiShiTianStrength(save) < DiShiTianMaxStrength || GetDiShiTianWisdom(save) < DiShiTianMaxWisdom)
            {
                error = $"需要蓄满 {DiShiTianMaxStrength} 力量与 {DiShiTianMaxWisdom} 智慧才能进化！";
                return false;
            }
            var pet = FindEvolvableXiaoTian(save);
            if (pet == null) { error = "背包或仓库中没有【小天】，请先通过小天获得玩法领取！"; return false; }
            if (pet.Level < DiShiTianEvolveMinLevel)
            {
                error = $"小天需要达到 {DiShiTianEvolveMinLevel} 级才能进化为帝释天（当前 Lv.{pet.Level}）！";
                return false;
            }
            if (!new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg).EvolveByChallenge(pet, DiShiTianUnitId))
            {
                error = "小天当前无法进化，请检查进化配置。";
                return false;
            }
            evolved = pet;
            save.RecordCollectedUnit(DiShiTianUnitId);
            save.MarkChallengeCleared(DiShiTianEvolvedNodeId);
            save.ClaimedRewardFlags.Add(DiShiTianEvolveFlag);
            error = null;
            return true;
        }

        public static int[] GetDiShiTianChipCounts(PlayerSaveProfile save) =>
            new[]
            {
                ReadExtInt(save, $"{DiShiTianChipKeyPrefix}0"),
                ReadExtInt(save, $"{DiShiTianChipKeyPrefix}1"),
                ReadExtInt(save, $"{DiShiTianChipKeyPrefix}2")
            };

        public struct DiShiTianFlightRunResult
        {
            public int Small, Mid, Large;
            public bool IsReplayReward;
            public int ReplayFruitCount;
            public int ReplayGoldAmount;
        }

        public static DiShiTianFlightRunResult RecordDiShiTianFlightRun(PlayerSaveProfile save, int small, int mid, int large)
        {
            small = Math.Max(0, small);
            mid = Math.Max(0, mid);
            large = Math.Max(0, large);
            save.ExtData ??= new System.Collections.Generic.Dictionary<string, string>();
            int[] cur = GetDiShiTianChipCounts(save);
            save.ExtData[$"{DiShiTianChipKeyPrefix}0"] = (cur[0] + small).ToString();
            save.ExtData[$"{DiShiTianChipKeyPrefix}1"] = (cur[1] + mid).ToString();
            save.ExtData[$"{DiShiTianChipKeyPrefix}2"] = (cur[2] + large).ToString();

            var res = new DiShiTianFlightRunResult { Small = small, Mid = mid, Large = large };
            bool anyHigh = GetDiShiTianSkillTier(save, 1) >= 3 || GetDiShiTianSkillTier(save, 2) >= 3 || GetDiShiTianSkillTier(save, 3) >= 3;
            if (anyHigh && (small + mid + large) >= 10)
            {
                res.IsReplayReward = true;
                res.ReplayFruitCount = XiaoTianReplayFruitCount;
                res.ReplayGoldAmount = XiaoTianReplayGoldAmount;
                save.AddItem(LittleStrongBigExpFruitItemId, res.ReplayFruitCount);
                save.AddCurrency(CurrencyIds.Gold, res.ReplayGoldAmount);
            }
            return res;
        }

        public static int GetDiShiTianActiveSkill(PlayerSaveProfile save) => ReadExtInt(save, DiShiTianActiveSkillKey, 3);

        public static int GetDiShiTianSkillInspiration(PlayerSaveProfile save, int skillId) =>
            skillId is < 1 or > 3 ? 0 : ReadExtInt(save, $"{DiShiTianSkillInspPrefix}{skillId}", DiShiTianHighInspiration);

        public static bool IsDiShiTianSkillLearned(PlayerSaveProfile save, int skillId)
        {
            if (skillId is < 1 or > 3 || save?.ExtData == null) return false;
            return save.ExtData.TryGetValue($"{DiShiTianSkillLearnedPrefix}{skillId}", out var v) && v == "1"
                || GetDiShiTianActiveSkill(save) == skillId;
        }

        public static int GetDiShiTianSkillTier(PlayerSaveProfile save, int skillId)
        {
            if (!IsDiShiTianSkillLearned(save, skillId)) return 0;
            int insp = GetDiShiTianSkillInspiration(save, skillId);
            if (insp >= DiShiTianHighInspiration) return 3;
            if (insp >= DiShiTianMidInspiration) return 2;
            return 1;
        }

        public static bool SelectDiShiTianSkill(PlayerSaveProfile save, int skillId)
        {
            if (save == null || skillId is < 1 or > 3) return false;
            save.ExtData ??= new System.Collections.Generic.Dictionary<string, string>();
            save.ExtData[DiShiTianActiveSkillKey] = skillId.ToString();
            save.ExtData[$"{DiShiTianSkillLearnedPrefix}{skillId}"] = "1";
            return true;
        }

        public static bool TryInjectDiShiTianChips(PlayerSaveProfile save, int chipType, int count,
            out int inspGained, out int newInsp, out int oldTier, out int newTier, out string error)
        {
            inspGained = 0; newInsp = 0; oldTier = 0; newTier = 0;
            int skillId = GetDiShiTianActiveSkill(save);
            if (skillId is < 1 or > 3) { error = "请先选择要强化的专属技能！"; return false; }
            if (chipType is < 0 or > 2) { error = "无效的星神界碎片类型。"; return false; }
            int have = ReadExtInt(save, $"{DiShiTianChipKeyPrefix}{chipType}");
            if (count <= 0 || have < count) { error = "星神界碎片不足，快去收集小游戏获取吧！"; return false; }
            int curInsp = GetDiShiTianSkillInspiration(save, skillId);
            oldTier = GetDiShiTianSkillTier(save, skillId);
            if (curInsp >= DiShiTianHighInspiration) { error = "该技能已强化至最高级（高级）！"; return false; }

            int per = DiShiTianChipInspValues[chipType];
            int needed = DiShiTianHighInspiration - curInsp;
            int used = Math.Min(count, (needed + per - 1) / per);
            newInsp = Math.Min(DiShiTianHighInspiration, curInsp + used * per);
            inspGained = newInsp - curInsp;

            save.ExtData ??= new System.Collections.Generic.Dictionary<string, string>();
            save.ExtData[$"{DiShiTianChipKeyPrefix}{chipType}"] = (have - used).ToString();
            save.ExtData[$"{DiShiTianSkillInspPrefix}{skillId}"] = newInsp.ToString();
            newTier = GetDiShiTianSkillTier(save, skillId);
            error = null;
            return true;
        }

        public static (int critBp, int dodgeBp, int damageBp) GetDiShiTianBattleSkillBonus(PlayerSaveProfile save)
        {
            int skillId = GetDiShiTianActiveSkill(save);
            int tier = GetDiShiTianSkillTier(save, skillId);
            if (tier <= 0) return (0, 0, 0);
            return skillId switch
            {
                1 => (tier == 3 ? 6000 : tier == 2 ? 3500 : 1500, 0, 0),
                2 => (0, tier == 3 ? 6000 : tier == 2 ? 3500 : 1500, 0),
                3 => (0, 0, tier == 3 ? 3500 : tier == 2 ? 2000 : 1000),
                _ => (0, 0, 0)
            };
        }
    }
}
