using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Aoqi.Core
{
    public sealed class Formation
    {
        public IReadOnlyList<int> Cells { get; }
        public Stat Bonus { get; }
        public int BonusBP { get; }

        public Formation(Stat bonus, int bonusBP, params int[] cells)
        {
            if (cells.Length != 5 || cells.Distinct().Count() != 5 || cells.Any(cell => cell < 1 || cell > 9))
                throw new ArgumentException(nameof(cells));
            Cells = Array.AsReadOnly(cells.ToArray());
            Bonus = bonus;
            BonusBP = bonusBP;
        }

        private readonly Dictionary<Stat,int> modifiers;

        public Formation(IDictionary<Stat,int> bonuses, params int[] cells) : this(Stat.Hp, 0, cells)
        {
            modifiers = new Dictionary<Stat,int>(bonuses);
        }

        public int Modifier(Stat stat)
        {
            if (modifiers != null) return modifiers.GetValueOrDefault(stat);
            return stat == Bonus || (stat == Stat.SAtk && (Bonus == Stat.PAtk || Bonus == Stat.MAtk)) ? BonusBP : 0;
        }
    }

    public readonly struct RoleBonus
    {
        public int Hit { get; }
        public int Crit { get; }
        public int Block { get; }
        public int Healing { get; }

        public RoleBonus(int hit = 0, int crit = 0, int block = 0, int healing = 10000)
        {
            Hit = hit;
            Crit = crit;
            Block = block;
            Healing = healing;
        }
    }

    public sealed class RuleSet
    {
        public string Version { get; }
        public string Snapshot { get; private set; }
        public string Fingerprint { get; private set; }
        public int RoundLimit { get; }
        public int InitialQi { get; }
        public int MaxQi { get; }
        public int NormalQi { get; }
        public int HitQi { get; }
        public int BlockQi { get; }
        public int KillQi { get; }
        public int TrainingLimit { get; }
        public int TotalTrainingLimit { get; }
        public int TalentLimitBP { get; }
        public int TrainingScaleBP { get; }
        public int HpTrainingScaleBP { get; }
        public int HitBP { get; }
        public int CritBP { get; }
        public int DodgeBP { get; }
        public int BlockBP { get; }
        public int CriticalDamageBP { get; }
        public int BlockDamageBP { get; }
        public int MinimumDamageBP { get; }
        public int DamageScaleBP { get; }
        public int PierceFloorBP { get; }
        public IReadOnlyDictionary<string, Formation> Formations { get; }
        public IReadOnlyDictionary<Role, RoleBonus> Roles { get; }
        public IReadOnlyList<IReadOnlyList<int>> ElementMatrix { get; }

        public RuleSet(string version, IDictionary<string, Formation> formations, IDictionary<Role, RoleBonus> roles,
            IEnumerable<IEnumerable<int>> elementMatrix, int roundLimit = 50, int initialQi = 50, int maxQi = 100,
            int normalQi = 50, int hitQi = 25, int blockQi = 35, int killQi = 0,
            int trainingLimit = 255, int totalTrainingLimit = 510, int talentLimitBP = 1000,
            int trainingScaleBP = 20000, int hpTrainingScaleBP = 40000, int hitBP = 9500, int critBP = 500,
            int dodgeBP = 0, int blockBP = 500, int criticalDamageBP = 15000, int blockDamageBP = 5000,
            int minimumDamageBP = 1000, int damageScaleBP = 10000, int pierceFloorBP = 0)
        {
            Version = version;
            Formations = new ReadOnlyDictionary<string, Formation>(new Dictionary<string, Formation>(formations, StringComparer.Ordinal));
            Roles = new ReadOnlyDictionary<Role, RoleBonus>(new Dictionary<Role, RoleBonus>(roles));
            ElementMatrix = Array.AsReadOnly(elementMatrix.Select(row => (IReadOnlyList<int>)Array.AsReadOnly(row.ToArray())).ToArray());
            int size = Enum.GetValues(typeof(Element)).Length;
            if (ElementMatrix.Count != size || ElementMatrix.Any(row => row.Count != size || row.Any(value => value < 0)) ||
                roundLimit < 1 || initialQi < 0 || initialQi > maxQi || maxQi <= 0 ||
                pierceFloorBP < 0 || pierceFloorBP > 10000 || string.IsNullOrWhiteSpace(version))
                throw new ArgumentException(nameof(RuleSet));
            RoundLimit = roundLimit;
            InitialQi = initialQi;
            MaxQi = maxQi;
            NormalQi = normalQi;
            HitQi = hitQi;
            BlockQi = blockQi;
            KillQi = killQi;
            TrainingLimit = trainingLimit;
            TotalTrainingLimit = totalTrainingLimit;
            TalentLimitBP = talentLimitBP;
            TrainingScaleBP = trainingScaleBP;
            HpTrainingScaleBP = hpTrainingScaleBP;
            HitBP = hitBP;
            CritBP = critBP;
            DodgeBP = dodgeBP;
            BlockBP = blockBP;
            CriticalDamageBP = criticalDamageBP;
            BlockDamageBP = blockDamageBP;
            MinimumDamageBP = minimumDamageBP;
            DamageScaleBP = damageScaleBP;
            PierceFloorBP = pierceFloorBP;
        }

        public RuleSet WithSnapshot(string snapshot, string fingerprint)
        {
            var copy = (RuleSet)MemberwiseClone();
            copy.Snapshot = snapshot;
            copy.Fingerprint = fingerprint;
            return copy;
        }
    }

    public sealed class BattleRng
    {
        private uint state;
        public long DrawCount { get; private set; }
        public BattleRng(uint seed) => state = seed == 0 ? 0x6D2B79F5u : seed;

        public int NextInt(int bound = 10000)
        {
            if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound));
            unchecked
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                DrawCount++;
                return (int)(state % (uint)bound);
            }
        }
    }

    public static class DamageCalculator
    {
        public static long Scale(long value, int bp) => checked(value * bp) / 10000;
        public static int Threshold(int bp) => Math.Max(0, Math.Min(10000, bp));
        public static bool Pass(int roll, int bp) => roll < Threshold(bp);

        public static long Calculate(RuleSet rules, long attack, long defense, int powerBP, int elementBP,
            bool critical, bool blocked, int reductionBP = 0, int dealModBP = 0)
        {
            checked
            {
                long scaledAttack = Scale(attack, powerBP);
                long floorRaw = rules.PierceFloorBP > 0 ? Scale(scaledAttack, rules.PierceFloorBP) : 0;
                long raw = Math.Max(1, Math.Max(scaledAttack - defense, floorRaw));
                if (rules.DamageScaleBP != 10000) raw = Scale(raw, rules.DamageScaleBP);
                raw = Scale(raw, elementBP);
                if (critical) raw = Scale(raw, rules.CriticalDamageBP);
                if (blocked) raw = Scale(raw, rules.BlockDamageBP);
                if (dealModBP != 0) raw = Scale(raw, Math.Max(rules.MinimumDamageBP, 10000 + dealModBP));
                if (reductionBP != 0) raw = Scale(raw, Math.Max(rules.MinimumDamageBP, 10000 - reductionBP));
                return Math.Max(1, raw);
            }
        }
    }
}
