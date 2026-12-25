using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using static Aoqi.Data.PetProgressionService;

namespace Aoqi.Data
{
    public sealed class ComputedPetSnapshot
    {
        // All snapshot arrays use Core.Stat indices, including talent stars.
        public readonly int[] BaseLevelStats = new int[8], TalentBonusStats = new int[8],
            StarGodBonusStats = new int[8], FinalStats = new int[8], TalentStars = new int[8];
        public RateBonuses RateBonusesBP;
        public int StartingMomentumBonus, StarGodCount, TalentTierIndex;
        public string TalentTier => PetStatCalculator.TierName(TalentTierIndex);
        public int LevelPower, MaxLevelPower, TalentPower, StarGodPower;
        public int MaxTalentPower => 1000;
        public int MaxStarGodPower => 300 * PetCultivationService.MaxStarGodSlots;
        public int TotalPower => LevelPower + TalentPower + StarGodPower;
        public int ExtremePower => MaxLevelPower + MaxTalentPower + MaxStarGodPower;
    }

    public static class PetStatCalculator
    {
        // Serialized talents follow the Flash ability rows, not the Core enum.
        static readonly Stat[] Rows = { Stat.PAtk, Stat.PDef, Stat.MAtk, Stat.MDef, Stat.SAtk, Stat.SDef, Stat.Hp, Stat.Speed };
        static readonly string[] Names = { "一无是处", "十分常见", "百里挑一", "千载难逢", "万众瞩目", "王者无敌" };
        static readonly int[] Floors = { 0, 80, 160, 240, 320, 408 };
        static readonly int[] Bonuses = { 0, 400, 800, 1200, 1800, 2500 };
        public static int Stars(int value) => value switch
        {
            < 0 or > 62 => throw new ArgumentOutOfRangeException(nameof(value)),
            <= 10 => 1, <= 20 => 2, <= 30 => 3, <= 50 => 4, _ => 5
        };
        public static int Tier(int total) => Array.FindLastIndex(Floors, floor => total >= floor);
        public static string TierName(int tier) => Names[tier];
        internal static int PotionFloor(int tier) => Floors[tier] / 8;
        internal static int StatIndex(string name)
        {
            foreach (var stat in Rows)
                if (stat.ToString() == name) return (int)stat;
            return -1;
        }

        static int[] Values(OwnedPetInstance pet)
        {
            if (pet.TalentValues is { Length: 8 }) return pet.TalentValues;
            int tier = Array.IndexOf(Names, pet.TalentTier);
            if (tier < 0) tier = pet.TalentBP switch
            {
                >= 11500 => 5, >= 10800 => 4, >= 10200 => 3, >= 9500 => 2, >= 9000 => 1, _ => 0
            };
            return Enumerable.Repeat(5 + tier * 10, 8).ToArray();
        }

        public static void NormalizeTalent(OwnedPetInstance pet)
        {
            pet.TalentValues = Values(pet);
            for (int i = 0; i < 8; i++) pet.TalentValues[i] = Math.Clamp(pet.TalentValues[i], 0, 62);
            pet.TalentTier = TierName(Tier(pet.TalentValues.Sum()));
        }

        public static ComputedPetSnapshot Compute(PlayerSaveProfile save, OwnedPetInstance pet, UnitCatalog catalog,
            PetProgressionConfig progression, CultivationConfigs config)
        {
            var result = new ComputedPetSnapshot();
            var template = catalog[pet.UnitId];
            var talents = Values(pet);
            result.TalentTierIndex = Tier(talents.Sum());
            int scale = ComputeStatScaleBP(progression, pet.UnitId, pet.Level);
            int talentBP = 0;
            int ScaledStat(int i, int bp) => template.BaseStats[i] == 0 ? 0 :
                (int)Math.Max(1, DamageCalculator.Scale(template.BaseStats[i], bp));
            for (int row = 0; row < 8; row++)
            {
                int i = (int)Rows[row];
                int stars = result.TalentStars[i] = Stars(talents[row]);
                int basis = result.BaseLevelStats[i] = ScaledStat(i, scale);
                result.TalentBonusStats[i] = (int)DamageCalculator.Scale(basis, Bonuses[stars]);
                talentBP += Bonuses[stars];
            }
            if (template.BasicPower > 0)
            {
                result.MaxLevelPower = (int)(template.BasicPower * 62L / 100);
                result.LevelPower = (int)DamageCalculator.Scale(result.MaxLevelPower, scale);
            }
            else
            {
                int maximum = ComputeStatScaleBP(progression, pet.UnitId, progression.MaxLevel);
                result.MaxLevelPower = Rows.Sum(stat => ScaledStat((int)stat, maximum)) * 10 / 85;
                result.LevelPower = result.BaseLevelStats.Sum() * 10 / 85;
            }
            result.TalentPower = talentBP / 20;

            int hit = 0, dodge = 0, crit = 0, anti = 0, block = 0, pierce = 0;
            var percent = new int[8];
            var seen = new HashSet<int>();
            if (config != null && save != null)
            {
                foreach (string id in pet.EquippedStarGodIds.Take(PetCultivationService.MaxStarGodSlots))
                {
                    if (string.IsNullOrEmpty(id)) continue;
                    var instance = save.OwnedStarGods.Find(x => x.InstanceId == id);
                    if (instance == null || !config.Stars.TryGetValue(instance.ConfigId, out var star)
                        || star.Quality == StarQuality.Essence || !seen.Add(instance.ConfigId)) continue;
                    int level = Math.Clamp(instance.Level, 1, 6) - 1;
                    int value = star.Values[level];
                    result.StarGodCount++;
                    result.StarGodPower += star.Power[level];
                    switch (star.Stat)
                    {
                        case "Hit": hit += value; break;
                        case "Dodge": dodge += value; break;
                        case "Crit": crit += value; break;
                        case "AntiCrit": anti += value; break;
                        case "Block": block += value; break;
                        case "Break": pierce += value; break;
                        case "StartingMomentum": result.StartingMomentumBonus += value; break;
                        default:
                            int index = StatIndex(star.Stat);
                            if (star.Percent) percent[index] += value;
                            else result.StarGodBonusStats[index] += value;
                            break;
                    }
                }
            }
            result.RateBonusesBP = new RateBonuses(hit, dodge, crit, anti, block, pierce);
            for (int i = 0; i < 8; i++)
            {
                result.StarGodBonusStats[i] += (int)DamageCalculator.Scale(result.BaseLevelStats[i], percent[i]);
                result.FinalStats[i] = result.BaseLevelStats[i] + result.TalentBonusStats[i] + result.StarGodBonusStats[i];
            }
            return result;
        }

        internal static void UpdateHp(OwnedPetInstance pet, int maxHp)
        {
            if (pet.CurrentHp > 0) pet.CurrentHp = Math.Clamp(pet.CurrentHp - pet.MaxHp + maxHp, 1, maxHp);
            pet.MaxHp = maxHp;
        }
    }
}
