using System;
using System.Linq;
using System.Collections.Generic;

namespace Aoqi.Data
{
    public enum PetSourceV1 { Wild, Repeat, Gift, Story, UniqueFirstClear }
    public enum PotentialOutcome { Rejected, Success, Critical, Unchanged, Downgrade }

    // Frozen prices come from the verified package. All remaining tuning lives here.
    public sealed class CultivationEconomyV1
    {
        public const string FruitDescription = "配合金币激发或升级精灵潜能，最高 10 级。每次消耗随等级变化。";
        public const string Fruit = "1098", StableFruit = "stable_potential_fruit", Pill = "change_potential";
        public const int Polish = 20000, Recompose = 1000, Exchange = 100;
        public const int CriticalPercent = 5, DropPercent = 25;
        public readonly int[] Reform = {1000,2500,5000,10000,15000};
        public readonly int[,] Promote = {
            {100,100,100,100,100}, {100,100,100,100,100}, {50,50,50,50,50},
            {20,25,30,40,50}, {10,12,14,16,18}
        };
        public readonly int[] Hunt;
        // Gold, purple, essence, light next (basis points); blue takes the remainder.
        public readonly int[,] Odds = {
            {50,500,1000,5000}, {150,1200,1000,4000}, {400,2200,1000,3000},
            {1000,3500,1000,2000}, {2500,5000,1000,0}
        };
        public readonly int[] Essence = {20,100,500,3840};
        public int Sale(string quality) => quality switch { "A" => 200, "B" => 100, "C" => 50, _ => 25 };
        public sealed class Cost
        {
            public int Gold, Fruit, DisplaySuccessBp;
            public int? StableFruit;
        }
        public readonly Cost[] Upgrade;
        public CultivationEconomyV1(CultivationV1Catalog data)
        {
            Hunt = data.HuntGold.ToArray();
            Upgrade = data.Potentials["upgrade"].ToObject<Cost[]>();
        }
    }

    // SplitMix64 counter stream. Cursor counts draws, including rejection retries.
    internal struct CultivationRandom
    {
        public long Cursor;
        readonly ulong seed;
        public CultivationRandom(long cursor, string stream)
        {
            Cursor = cursor;
            seed = 0;
            foreach (char c in stream) seed = unchecked(seed * 131 + c);
        }
        public int Next(int bound)
        {
            if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound));
            unchecked
            {
                ulong n = (ulong)bound, z;
                do
                {
                    z = seed + (ulong)++Cursor * 0x9E3779B97F4A7C15UL;
                    z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                    z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                    z ^= z >> 31;
                } while (z < (0UL - n) % n);
                return (int)(z % n);
            }
        }
    }

    // Single writer, as for SaveMigrationV1. A successful command commits to the
    // serializable profile synchronously. The host owns the atomic disk save.
    public sealed partial class PetCultivationServiceV1
    {
        readonly PlayerSaveProfile save;
        // Optional host adapter atomically replaces the save before revealing a paid draw.
        readonly Func<string,bool> persistCandidate;
        readonly CultivationV1Catalog data;
        readonly PetProgressionConfig levels;
        readonly CultivationConfigs items;
        readonly CultivationEconomyV1 prices;
        readonly Dictionary<string,int[]> pools;

        public PetCultivationServiceV1(PlayerSaveProfile save, CultivationV1Catalog data,
            PetProgressionConfig levels, CultivationConfigs items, Func<string,bool> persistCandidate = null)
        {
            this.save = save;
            this.persistCandidate = persistCandidate;
            this.data = data;
            this.levels = levels;
            this.items = items;
            prices = new CultivationEconomyV1(data);
            pools = data.Stars.Values.GroupBy(x => x.Quality)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Id).OrderBy(x => x).ToArray());
            pools["E"] = new[] {41,42,43,44};
        }

        bool Owned(OwnedPetInstance p) => p != null && save.FindPet(p.InstanceId) == p
            && p.StorageZone != PetStorageZone.Released && p.CultivationRuleVersion == CultivationV1Catalog.Version
            && data.Pets.TryGetValue(p.UnitId, out var form) && p.Level >= 1 && p.Level <= form.MaxLevel
            && p.TalentValues?.Length == 8 && p.TalentValues.All(x => x >= 0 && x <= 62);

        static CultivationRandom Stream(OwnedPetInstance p) => new(p.CultivationRandomCursor, p.InstanceId);

        public OwnedPetInstance AcquirePet(int id, PetSourceV1 source, int level = 1, int[] fixedTalent = null)
        {
            bool wild = source is PetSourceV1.Wild or PetSourceV1.Repeat;
            if (!data.Pets.TryGetValue(id, out var form) || level < 1 || level > form.MaxLevel
                || !Enum.IsDefined(typeof(PetSourceV1), source)
                || fixedTalent != null && (wild || fixedTalent.Length != 8 || fixedTalent.Any(x => x < 0 || x > 62)))
                return null;
            var p = save.AddPet(id, level);
            p.CultivationRuleVersion = CultivationV1Catalog.Version;
            var rng = Stream(p);
            p.BoundPotentialId = wild ? form.SuitPotentials[rng.Next(form.SuitPotentials.Length)] : form.RecPotential;
            p.TalentValues = fixedTalent?.ToArray() ?? new int[8];
            if (fixedTalent == null)
            {
                // Draw without replacement while retaining the eight cursor advances.
                var pool = Enumerable.Range(0, 31).ToArray();
                for (int i = 0; i < 8; i++)
                {
                    int j = rng.Next(pool.Length - i);
                    p.TalentValues[i] = pool[j];
                    pool[j] = pool[pool.Length - i - 1];
                }
                int stars = PetStatCalculator.Stars(p.TalentValues[0]);
                if (p.TalentValues.All(v => PetStatCalculator.Stars(v) == stars))
                    p.TalentValues[7] = stars == 1 ? 11 : 10;
            }
            p.CultivationRandomCursor = rng.Cursor;
            PetStatCalculator.NormalizeTalent(p);
            p.CurrentHp = p.MaxHp = PetStatCalculatorV1.Compute(data,p).Final[6];
            return p;
        }

        public (PotentialOutcome Outcome, int Before, int After) UpgradePotential(OwnedPetInstance p, bool stable = false)
        {
            int l = p?.PotentialLevel ?? 0;
            var rejected = (PotentialOutcome.Rejected,l,l);
            if (!Owned(p) || p.PotentialSuspended || l is < 0 or >= 10 ||
                !data.Pets[p.UnitId].SuitPotentials.Contains(p.BoundPotentialId)) return rejected;
            var cost = prices.Upgrade[l];
            string key = stable ? CultivationEconomyV1.StableFruit : CultivationEconomyV1.Fruit;
            int count = stable ? cost.StableFruit ?? 0 : cost.Fruit;
            if (count <= 0 || save.Gold < cost.Gold || save.GetItemCount(key) < count) return rejected;
            var rng = Stream(p);
            int delta = 0;
            if (l == 0 || rng.Next(10000) < cost.DisplaySuccessBp)
                delta = l is >= 1 and <= 8 && rng.Next(100) < CultivationEconomyV1.CriticalPercent ? 2 : 1;
            else if (!stable && l >= 6 && rng.Next(100) < CultivationEconomyV1.DropPercent) delta = -1;
            save.AddItem(key,-count);
            save.Gold -= cost.Gold;
            p.PotentialLevel += delta;
            p.CultivationRandomCursor = rng.Cursor;
            return (delta switch {2 => PotentialOutcome.Critical, 1 => PotentialOutcome.Success,
                0 => PotentialOutcome.Unchanged, _ => PotentialOutcome.Downgrade}, l, p.PotentialLevel);
        }

        public bool ChangePotential(OwnedPetInstance p, int target) => SelectPotential(p,target,false);
        public bool ReselectSuspended(OwnedPetInstance p, int target) => SelectPotential(p,target,true);

        bool SelectPotential(OwnedPetInstance p, int target, bool free)
        {
            if (!Owned(p) || p.PotentialSuspended != free || target == p.BoundPotentialId) return false;
            var pool = data.Pets[p.UnitId].SuitPotentials;
            if (!pool.Contains(target)) return false;
            if (!free)
            {
                if (pool.Length < 2 || save.GetItemCount(CultivationEconomyV1.Pill) < 1) return false;
                save.AddItem(CultivationEconomyV1.Pill,-1);
            }
            p.BoundPotentialId = target;
            p.PotentialSuspended = false;
            return true;
        }

        static readonly int[] Bounds = {0,80,160,240,320,408,497};
        static int Tier(OwnedPetInstance p) => PetStatCalculatorV1.Tier(p.TalentValues.Sum());
        public static (int Min, int Max) TalentRange(int tier) => (Bounds[tier], Bounds[tier + 1] - 1);

        static int[] Generate(ref CultivationRandom rng, int tier)
        {
            int left = Bounds[tier] + rng.Next(Bounds[tier+1] - Bounds[tier]);
            var values = new int[8];
            for (int i = 0; i < 8; i++)
            {
                int min = Math.Max(0,left - 62*(7-i));
                values[i] = min + rng.Next(Math.Min(62,left) - min + 1);
                left -= values[i];
            }
            return values;
        }

        public bool RollTalentReform(OwnedPetInstance p, bool recompose = false)
        {
            if (!Owned(p) || p.PendingTalentCandidate != null || p.CultivateCount < 0) return false;
            int tier = Tier(p);
            if (tier == 5 && !recompose) return false;
            int price = recompose ? CultivationEconomyV1.Recompose : prices.Reform[tier];
            if (save.Gold < price) return false;
            var rng = Stream(p);
            if (!recompose && rng.Next(100) < prices.Promote[tier,Math.Min(4,p.CultivateCount)]) tier++;
            long oldCursor = p.CultivationRandomCursor;
            p.PendingTalentCandidate = Generate(ref rng,tier);
            p.PendingRecompose = recompose;
            p.CultivationRandomCursor = rng.Cursor;
            save.Gold -= price;
            if (persistCandidate == null) return true;
            bool saved = false;
            try
            {
                saved = persistCandidate(Newtonsoft.Json.JsonConvert.SerializeObject(save));
                return saved;
            }
            finally
            {
                if (!saved)
                {
                    save.Gold += price;
                    p.CultivationRandomCursor = oldCursor;
                    p.PendingTalentCandidate = null;
                    p.PendingRecompose = false;
                }
            }
        }

        public bool ResolveTalent(OwnedPetInstance p, bool accept)
        {
            if (!Owned(p) || p.PendingTalentCandidate == null) return false;
            var candidate = p.PendingTalentCandidate;
            if (candidate.Length != 8 || candidate.Any(x => x < 0 || x > 62)) return false;
            int rise = PetStatCalculatorV1.Tier(candidate.Sum()) - Tier(p);
            if (rise is < 0 or > 1 || p.PendingRecompose && rise != 0) return false;
            if (accept && !ApplyTalent(p,candidate.ToArray())) return false;
            if (!p.PendingRecompose)
            {
                if (rise == 1 && accept) p.CultivateCount = 0;
                if (rise == 0 && p.CultivateCount < int.MaxValue) p.CultivateCount++;
            }
            p.PendingTalentCandidate = null;
            p.PendingRecompose = false;
            return true;
        }

        public bool Polish(OwnedPetInstance p, int index)
        {
            if (!Owned(p) || p.PendingTalentCandidate != null || Tier(p) != 5 || index is < 0 or >= 8
                || p.TalentValues[index] >= 62 || save.Gold < CultivationEconomyV1.Polish) return false;
            var values = p.TalentValues.ToArray();
            values[index]++;
            if (!ApplyTalent(p,values)) return false;
            save.Gold -= CultivationEconomyV1.Polish;
            return true;
        }

        public bool UseTalentPotion(OwnedPetInstance p, int id)
        {
            int tier = id switch {451 or 512 => 3, 329 => 4, 737 => 5, _ => -1};
            if (!Owned(p) || p.PendingTalentCandidate != null || Tier(p) >= tier ||
                save.ItemInventory.GetValueOrDefault(id) < 1) return false;
            var rng = Stream(p);
            if (!ApplyTalent(p,Generate(ref rng,tier))) return false;
            p.CultivateCount = 0;
            p.CultivationRandomCursor = rng.Cursor;
            save.AddItem(id.ToString(),-1);
            return true;
        }

        bool ApplyTalent(OwnedPetInstance p, int[] values)
        {
            if (!Preview(p,p.UnitId,p.Level,values,p.EquippedStarGodIds,out int hp)) return false;
            p.TalentValues = values;
            PetStatCalculator.NormalizeTalent(p);
            SetHp(p,hp);
            return true;
        }
    }
}
