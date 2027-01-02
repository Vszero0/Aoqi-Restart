using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public sealed class PetProgressionConfig
    {
        public int SchemaVersion { get; set; }
        public string Source { get; set; }
        public int MaxLevel { get; set; }
        public int DefaultExpType { get; set; }
        public LevelStatFormula LevelStatFormula { get; set; }
        public BattleExpRewardConfig BattleExpReward { get; set; }
        public Dictionary<int, long[]> ExpTables { get; set; }
        public List<EvolutionRule> Evolutions { get; set; }
        public Dictionary<int, UnitProgressionMeta> Units { get; set; }
    }

    public sealed class LevelStatFormula
    {
        public int BaseOffsetBP { get; set; }
        public int PerLevelBP { get; set; }
    }

    public sealed class BattleExpRewardConfig
    {
        public int PerEnemyBaseExp { get; set; }
        public int PerEnemyLevelExp { get; set; }
        public int BossMultiplierBP { get; set; }
        public int DefeatRatioBP { get; set; }
    }

    public sealed class EvolutionRule
    {
        public int FromUnitId { get; set; }
        public int ToUnitId { get; set; }
        public int RequiredLevel { get; set; }
        public string Method { get; set; }
    }

    public sealed class UnitProgressionMeta
    {
        public int ExpType { get; set; }
        public int BasicExp { get; set; }
        public int ReferenceLevel { get; set; } = 1;
        public int? FallbackVisualUnitId { get; set; }
    }

    public sealed class PetExpChange
    {
        public string InstanceId { get; set; }
        public int BeforeUnitId { get; set; }
        public int AfterUnitId { get; set; }
        public string BeforeName { get; set; }
        public string AfterName { get; set; }
        public long ExpGained { get; set; }
        public int LevelBefore { get; set; }
        public int LevelAfter { get; set; }
        public int[] BeforeStats8 { get; set; }
        public int[] AfterStats8 { get; set; }
        public bool Evolved => BeforeUnitId != AfterUnitId;
    }

    public static class PetProgressionService
    {
        public static PetProgressionConfig ParseConfig(string json) =>
            JsonConvert.DeserializeObject<PetProgressionConfig>(json);

        static int ReferenceLevel(PetProgressionConfig cfg, int unitId) =>
            cfg.Units.GetValueOrDefault(unitId)?.ReferenceLevel ?? 1;

        internal static int EnemyLevel(PetProgressionConfig cfg, int id, IReadOnlyList<int> levels, int slot) =>
            levels != null && slot < levels.Count && levels[slot] > 0 ? levels[slot] : ReferenceLevel(cfg, id);

        static int ClampLevel(PetProgressionConfig cfg, int level) =>
            Math.Max(1, Math.Min(cfg.MaxLevel, level));

        public static int ComputeStatScaleBP(PetProgressionConfig cfg, int unitId, int level)
        {
            level = ClampLevel(cfg, level);
            int reference = ReferenceLevel(cfg, unitId);
            var formula = cfg.LevelStatFormula;
            int Raw(int lv) => formula.BaseOffsetBP + formula.PerLevelBP * lv;
            return level == reference ? 10000 : (int)Math.Max(1000, Math.Min(50000, Math.Round(10000.0 * Raw(level) / Raw(reference))));
        }

        public static int ComputeMaxHp(PetProgressionConfig cfg, UnitCatalog catalog, int unitId, int level) =>
            (int)Math.Max(1, DamageCalculator.Scale(catalog[unitId].BaseStats[(int)Stat.Hp], ComputeStatScaleBP(cfg, unitId, level)));

        public static long GetRequiredTotalExp(PetProgressionConfig cfg, int unitId, int level) =>
            cfg.ExpTables[cfg.Units.GetValueOrDefault(unitId)?.ExpType ?? cfg.DefaultExpType][ClampLevel(cfg, level) - 1];

        public static int? GetFallbackVisualUnitId(PetProgressionConfig cfg, int unitId) =>
            cfg.Units.GetValueOrDefault(unitId)?.FallbackVisualUnitId;

        public static long ComputeBattleExp(PetProgressionConfig cfg, UnitCatalog catalog,
            IReadOnlyList<int> enemyUnitIds, IReadOnlyList<int> enemyLevels, bool victory)
        {
            var reward = cfg.BattleExpReward;
            long total = 0;
            bool any = false;
            for (int i = 0; i < enemyUnitIds.Count; i++)
            {
                int id = enemyUnitIds[i];
                if (id == 0) continue;
                any = true;
                int level = EnemyLevel(cfg, id, enemyLevels, i);
                long exp = reward.PerEnemyBaseExp + (long)reward.PerEnemyLevelExp * level;
                total += catalog[id].IsBoss ? DamageCalculator.Scale(exp, reward.BossMultiplierBP) : exp;
            }
            if (!victory) total = DamageCalculator.Scale(total, reward.DefeatRatioBP);
            return any ? Math.Max(10, total) : 0;
        }

        public static List<PetExpChange> ApplyBattleExpAndEvolution(PlayerSaveProfile save, PetProgressionConfig cfg,
            UnitCatalog catalog, IReadOnlyList<string> participantInstanceIds, long expEach,
            CultivationConfigs cultivation = null)
        {
            var changes = new List<PetExpChange>();
            foreach (string id in participantInstanceIds.Distinct())
            {
                var pet = save.FindPet(id);
                if (pet == null || !PlayerSaveProfile.IsActiveBagZone(pet.StorageZone)) continue;
                changes.Add(GrantExp(save, cfg, catalog, pet, expEach, cultivation));
            }
            return changes;
        }

        internal static PetExpChange GrantExp(PlayerSaveProfile save, PetProgressionConfig cfg,
            UnitCatalog catalog, OwnedPetInstance pet, long expEach, CultivationConfigs cultivation)
        {
            int before = pet.UnitId, level = pet.Level;
            pet.Exp = Math.Max(pet.Exp, GetRequiredTotalExp(cfg, before, level)) + expEach;
            while (pet.Level < cfg.MaxLevel && pet.Exp >= GetRequiredTotalExp(cfg, before, pet.Level + 1))
                pet.Level++;

            while (cfg.Evolutions.Find(rule => string.Equals(rule.Method, "level", StringComparison.Ordinal)
                && rule.FromUnitId == pet.UnitId && pet.Level >= rule.RequiredLevel
                && catalog.ContainsKey(rule.ToUnitId)) is EvolutionRule evolution)
            {
                pet.UnitId = evolution.ToUnitId;
                save.RecordCollectedUnit(pet.UnitId);
            }

            int maxHp = cultivation == null ? ComputeMaxHp(cfg, catalog, pet.UnitId, pet.Level)
                : PetStatCalculator.Compute(save, pet, catalog, cfg, cultivation).FinalStats[(int)Stat.Hp];
            PetStatCalculator.UpdateHp(pet, maxHp);
            if (pet.Level > level) DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.LevelUp);
            return new PetExpChange
            {
                InstanceId = pet.InstanceId, BeforeUnitId = before, AfterUnitId = pet.UnitId,
                BeforeName = catalog[before].Name, AfterName = catalog[pet.UnitId].Name,
                ExpGained = expEach, LevelBefore = level, LevelAfter = pet.Level
            };
        }
    }
}
