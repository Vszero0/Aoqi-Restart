using System;
using System.Linq;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public static class ChallengeCoreService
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
            else if (!HasClearedAxiuPk(save, cfg)) error = "请先战胜星·不死星。";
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
                .OrderByDescending(x => x.StorageZone == PetStorageZone.Bag).ThenByDescending(x => x.Level).FirstOrDefault();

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
            return power > 0 ? power : stage.OfficialPower;
        }
    }
}
