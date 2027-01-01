using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Data
{
    public sealed class PetSnapshotV1
    {
        // Chapter 2 order, identical to the serialized talent order.
        public readonly int[] Base = new int[8], TalentBonus = new int[8],
            StarBonus = new int[8], Final = new int[8], TalentStars = new int[8];
        public Dictionary<string, int> HiddenBp;
        public int PetId, PotentialId, PotentialLevel;
        public string InstanceId;
        public int InitialVigour, Tier, UsefulTalent, Level, MaxLevel;
        public int LevelPower, TalentPower, StarPower, PotentialPower, ExtremePower;
        public int MaxLevelPower, MaxTalentPower, ExcludedTalent, StarCount;
        public int CurrentPower => LevelPower + TalentPower + StarPower + PotentialPower;
    }

    public static class PetStatCalculatorV1
    {
        static readonly decimal[] Rates = { .04m, .04m, .05m, .055m, .12m, .12m, .06m, .06m };
        static readonly int[] Constants = { 20, 0, 20, 0, 30, 0, 20, 20 };
        static readonly string[] Properties = { "PHYSICALATTACK", "PHYSICALDEFENCE", "MAGICATTACK",
            "MAGICDEFENCE", "ULTIMATEATTACK", "ULTIMATEDEFENCE", "MAXHP", "SPEED" };
        static readonly Dictionary<string, string> Hidden = new()
        {
            ["HIT"] = "hit", ["MISS"] = "dodge", ["REDUCE_BLOCK"] = "break",
            ["BLOCK"] = "block", ["BLAST"] = "crit", ["REDUCE_BLAST"] = "antiCrit"
        };

        public static int Stars(int value) => PetStatCalculator.Stars(value);
        public static int Tier(int sum) => sum is >= 0 and <= 496
            ? PetStatCalculator.Tier(sum) : throw new ArgumentOutOfRangeException(nameof(sum));

        public static (int J, int D, int T) JointPower(int level, int basicPower, int useful)
        {
            if (basicPower <= 0 || useful is < 0 or > 434 || level is < 1 or > 100)
                throw new ArgumentException("Invalid BZ, useful talent or level");
            int d = checked((int)(level * (long)basicPower / 200));
            int j = checked((int)(level * (basicPower + 3L * useful) / 200));
            return (j, d, j - d);
        }

        public static PetSnapshotV1 ComputeFromSave(CultivationV1Catalog data, PlayerSaveProfile save,
            string instanceId, int preBattleVigour = 0)
        {
            var pet = save.OwnedPets.Single(x => x.InstanceId == instanceId);
            var inventory = save.OwnedStarGods.ToDictionary(x => x.InstanceId);
            var slots = pet.EquippedStarGodIds.Take(data.Pets[pet.UnitId].OpenSlots(pet.Level))
                .Select(id =>
                {
                    if (id == null) return null;
                    var star = inventory[id];
                    if (star.CultivationQuarantined || star.EquippedPetInstanceId != instanceId)
                        throw new InvalidOperationException($"Invalid equipment reference {id} on {instanceId}");
                    return star;
                }).ToArray();
            return Compute(data, pet, slots, preBattleVigour);
        }

        // Equipment is indexed by original slot, with null for a gap.
        public static PetSnapshotV1 Compute(CultivationV1Catalog data, OwnedPetInstance pet,
            IReadOnlyList<StarGodInstance> slots = null, int preBattleVigour = 0)
        {
            var p = data.Pets[pet.UnitId];
            int l = pet.Level, m = p.MaxLevel;
            if (l < 1 || l > m || pet.PotentialLevel is < 0 or > 10 || pet.TalentValues?.Length != 8)
                throw new ArgumentException("Expected legal levels and eight talents");
            int[] talents = pet.TalentValues;
            int excluded = p.AttackChannel switch
            {
                "physical" => 2, "magic" => 0, _ => throw new ArgumentException(p.AttackChannel)
            };
            var result = new PetSnapshotV1
            {
                PetId = pet.UnitId, InstanceId = pet.InstanceId, PotentialId = pet.BoundPotentialId,
                PotentialLevel = !pet.PotentialSuspended && p.SuitPotentials.Contains(pet.BoundPotentialId) ? pet.PotentialLevel : 0,
                Level = l, MaxLevel = m, HiddenBp = new Dictionary<string, int>(p.InnateHiddenBp),
                Tier = Tier(talents.Sum()), UsefulTalent = talents.Sum() - talents[excluded]
            };
            var flat = new int[8];
            var bp = new int[8];
            var seen = new HashSet<int>();
            long vigour = 50L + preBattleVigour;
            int open = p.OpenSlots(l);
            for (int i = 0; slots != null && i < Math.Min(open, slots.Count); i++)
            {
                var item = slots[i];
                if (item == null) continue;
                if (!seen.Add(item.ConfigId) || item.Level is < 1 or > 6)
                    throw new ArgumentException($"Invalid star at slot {i}");
                var star = data.Stars[item.ConfigId];
                var rank = star.Levels[item.Level - 1];
                result.StarPower += rank.BattlePower;
                if (star.ValueKind == "initialVigour") vigour += rank.Value;
                else if (Hidden.TryGetValue(star.Property, out string key)) result.HiddenBp[key] += rank.Value;
                else
                {
                    int row = Array.IndexOf(Properties, star.Property);
                    var target = star.ValueKind == "fixed" ? flat : bp;
                    target[row] += rank.Value;
                }
            }
            result.InitialVigour = (int)Math.Clamp(vigour, 0L, 100L);
            decimal growthLevel = l * (p.GrowthValue == 0 ? 1 : p.GrowthValue);
            for (int i = 0; i < 8; i++)
            {
                decimal Base(int talent) => (Rates[i] * (p.BaseStats8[i] + 3 * talent) + Constants[i])
                    * growthLevel / (i == 7 ? 20 : 1);
                int Round(decimal x) => Math.Max(i >= 6 ? 1 : 0, (int)decimal.Floor(x));
                result.TalentStars[i] = Stars(talents[i]);
                result.Base[i] = Round(Base(0));
                decimal trained = Base(talents[i]);
                result.TalentBonus[i] = Round(trained) - result.Base[i];
                result.Final[i] = Round((trained + flat[i]) * (10000 + bp[i]) / 10000);
                result.StarBonus[i] = result.Final[i] - Round(trained);
            }
            var power = JointPower(l, p.BasicPower, result.UsefulTalent);
            result.LevelPower = power.D;
            result.TalentPower = power.T;
            if (!pet.PotentialSuspended && p.SuitPotentials.Contains(pet.BoundPotentialId))
                result.PotentialPower = 40 * pet.PotentialLevel * l / m;
            result.ExcludedTalent = excluded;
            result.StarCount = seen.Count;
            var maximum = JointPower(m, p.BasicPower, 434);
            result.MaxLevelPower = maximum.D;
            result.MaxTalentPower = maximum.T;
            result.ExtremePower = maximum.J + 350 * p.OpenSlots(m) + 400;
            return result;
        }

        // Chapter 8 keeps fractional F through multiplication. Preserve the original preview API below.
        public static int HeroIncrement(PetSnapshotV1 pet, IEnumerable<HeroSkillV1.Rule> rules, bool roundOnce)
        {
            if (!roundOnce) return HeroIncrement(pet, rules.ToArray());
            decimal fixedScore = 0, ratio = 0;
            foreach (var rule in rules) { fixedScore += rule.Z1; ratio += rule.Z2; }
            return (int)decimal.Floor((pet.CurrentPower + fixedScore * pet.Level / pet.MaxLevel)
                * (1 + ratio)) - pet.CurrentPower;
        }

        public static int HeroIncrement(PetSnapshotV1 pet, params HeroSkillV1.Rule[] rules) =>
            (int)decimal.Floor((pet.CurrentPower + decimal.Floor(rules.Sum(r => r.Z1) * pet.Level / pet.MaxLevel))
                * (1 + rules.Sum(r => r.Z2))) - pet.CurrentPower;

        public static int ApplyFormationLevelPower(int basePower, int formationLevel) =>
            basePower <= 0 ? 0 : checked((int)((long)basePower * (100 + Math.Max(0, formationLevel)) / 100));

        public static int TeamPower(IEnumerable<(PetSnapshotV1 pet, HeroSkillV1.Rule[] rules)> beneficiaries,
            int formationLevel = FormationSaveData.DefaultFormationLevel) =>
            ApplyFormationLevelPower(
                beneficiaries.Sum(x => x.pet.CurrentPower + HeroIncrement(x.pet, x.rules, roundOnce: true)),
                formationLevel);

        public static int EntryStat(int stat, int heroFixed, int formationBp, int heroBp) =>
            (int)decimal.Floor((stat + (decimal)heroFixed) * (10000 + formationBp + heroBp) / 10000);
    }
}
