using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Aoqi.Core
{
    public enum Side { A, B }
    // Serialized prefab indices. Flash icon IDs have a different order.
    public enum Element { 水, 火, 草, 光, 暗, 武, 机械, 风, 电, 土, 龙, 普, 冰, 飞行, 美食, 超能, 幻化, 恶魔, 萌, 战神, 神草, 神水, 神火, 神暗, 神光 }
    public enum Role { 肉盾, 利爪, 平衡, 治疗, 魔法, 射击, 英雄, 召唤师 }
    public enum Stat { Hp, PAtk, MAtk, PDef, MDef, SAtk, SDef, Speed, Hit, Dodge, Crit, Block, DamageReduce, Taunt, Burn, Freeze, Poison, Stun, Sleep, Immune,
        AllStats, DamageUp, Vulnerability, Confusion, Paralysis, Counter, DeathGuard, Pain, Awaken, Bloodline, Drumstick,
        PAtkFlat, PDefFlat, MAtkFlat, MDefFlat, SAtkFlat, SDefFlat, Frozen, Reflect, BossEvade, Revival, Regen, RoastFish, PowerPill }
    public enum Target { Enemy, EnemyRandom, EnemyRow, EnemyCol, AllyLow, AllyAll, AllyDead, Self, EnemyBehind, EnemyAll }
    public enum Primitive { Damage, Heal, ModifyQi, Shield, Revive, AddBuff, Taunt, InflictStatus, Dispel, Counter, SurviveLethal }
    public enum Channel { Physical, Magic, Super }
    public enum Condition { Always, OnHit, TargetIsBoss }

    public enum PassiveHook { BattleStart, OnBlock, OnKill, OnDamaged, OnLethal, OnRoundStart }

    public static class StatusMeta
    {
        public static bool IsDoT(Stat s) => s == Stat.Burn || s == Stat.Freeze || s == Stat.Poison || s == Stat.Pain;
        public static bool IsControl(Stat s) => s is Stat.Frozen or Stat.Stun or Stat.Sleep or Stat.Confusion or Stat.Paralysis or Stat.RoastFish;
        public static bool IsNegative(Stat s, int value) => IsDoT(s) || IsControl(s) || s == Stat.Vulnerability || value < 0;
        public static bool IsPositiveBuff(Stat s, int value) => s == Stat.Taunt || s == Stat.Immune ||
            (s >= Stat.PAtk && s <= Stat.DamageReduce && value > 0);
    }

    public static class Grid
    {
        public static int Cell(int row, int depth)
        {
            if (row < 0 || row > 2 || depth < 0 || depth > 2) throw new ArgumentOutOfRangeException();
            return 1 + 3 * row + depth;
        }

        public static (int row, int depth) Position(int cell)
        {
            if (cell < 1 || cell > 9) throw new ArgumentOutOfRangeException(nameof(cell));
            return ((cell - 1) / 3, (cell - 1) % 3);
        }

        public static (int x, int y) Screen(Side side, int cell)
        {
            var (row, depth) = Position(cell);
            return (side == Side.A ? 2 - depth : 3 + depth, row);
        }
    }

    public sealed class Effect
    {
        public Primitive Type { get; }
        public Target Target { get; }
        public int Value { get; }
        public Channel Channel { get; }
        public Stat Stat { get; }
        public int Turns { get; }
        public Condition Condition { get; }
        public int MaxTriggers { get; }

        public Effect(Primitive type, Target target, int value = 0, Channel channel = Channel.Physical,
            Stat stat = Stat.Hp, int turns = 0, Condition condition = Condition.Always, int maxTriggers = 0)
        {
            Type = type;
            Target = target;
            Value = value;
            Channel = channel;
            Stat = type == Primitive.Taunt ? Stat.Taunt : stat;
            Turns = turns;
            Condition = condition;
            if (maxTriggers < 0) throw new ArgumentOutOfRangeException(nameof(maxTriggers));
            MaxTriggers = maxTriggers;
            if (!Enum.IsDefined(typeof(Condition), condition) || (condition == Condition.TargetIsBoss && !IsEnemy(target)))
                throw new ArgumentOutOfRangeException(nameof(condition));
            if (!Supports(type, target)) throw new ArgumentOutOfRangeException(nameof(target));
            if (type == Primitive.SurviveLethal && condition != Condition.Always)
                throw new ArgumentOutOfRangeException(nameof(condition));
            if ((type is Primitive.Damage or Primitive.Counter) && !Enum.IsDefined(typeof(Channel), channel))
                throw new ArgumentOutOfRangeException(nameof(channel));
            if (type == Primitive.Heal && stat != Stat.MAtk && stat != Stat.SAtk) throw new ArgumentOutOfRangeException(nameof(stat));
            if (type == Primitive.AddBuff && (stat < Stat.PAtk || stat > Stat.DamageReduce || stat == Stat.Speed))
                throw new ArgumentOutOfRangeException(nameof(stat));
            if ((type == Primitive.Taunt || type == Primitive.AddBuff || type == Primitive.InflictStatus) && (turns < 1 || turns > 10))
                throw new ArgumentOutOfRangeException(nameof(turns));
            if (type == Primitive.InflictStatus)
            {
                bool valid = stat switch
                {
                    Stat.Burn or Stat.Freeze or Stat.Poison => value >= 1 && value <= 5000,
                    Stat.Stun or Stat.Sleep or Stat.Immune => value == 1,
                    >= Stat.PAtk and <= Stat.DamageReduce => value >= -10000 && value < 0,
                    _ => throw new ArgumentOutOfRangeException(nameof(stat))
                };
                if (!valid) throw new ArgumentOutOfRangeException(nameof(value));
            }
            else if (type == Primitive.Dispel)
            {
                if (value != (IsEnemy(target) ? 1 : -1)) throw new ArgumentOutOfRangeException(nameof(value));
            }
            else if (type == Primitive.ModifyQi)
            {
                if (value == 0 || value < -100 || value > 100) throw new ArgumentOutOfRangeException("amount");
            }
            else if (type != Primitive.Taunt)
            {
                int max = type switch
                {
                    Primitive.Damage or Primitive.Counter or Primitive.Heal => 30000,
                    Primitive.SurviveLethal => 5000,
                    _ => 10000
                };
                if (value < 1 || value > max) throw new ArgumentOutOfRangeException(type == Primitive.AddBuff ? "amountBP" : "powerBP");
            }
        }

        private static bool IsEnemy(Target target) => target is Target.Enemy or Target.EnemyRandom or Target.EnemyRow or Target.EnemyCol or Target.EnemyBehind or Target.EnemyAll;
        private static bool IsAlly(Target target) => target is Target.Self or Target.AllyLow or Target.AllyAll;

        private static bool Supports(Primitive type, Target target) => type switch
        {
            Primitive.Damage => IsEnemy(target),
            Primitive.Heal or Primitive.AddBuff => IsAlly(target),
            Primitive.ModifyQi => IsAlly(target) || target == Target.Enemy || target == Target.EnemyRow,
            Primitive.InflictStatus or Primitive.Dispel => IsAlly(target) || IsEnemy(target),
            Primitive.Counter => target == Target.Enemy,
            Primitive.SurviveLethal => target == Target.Self,
            Primitive.Shield => target == Target.Self || target == Target.AllyLow,
            Primitive.Revive => target == Target.AllyDead,
            Primitive.Taunt => target == Target.Self,
            _ => false
        };
    }

    public sealed class Skill
    {
        public string Name { get; }
        public string LoreDescription { get; }
        public IReadOnlyList<Effect> Effects { get; }

        internal bool HasPassiveEffect => Effects.Any(e => e.Type is Primitive.Counter or Primitive.SurviveLethal);

        public Skill(string name, IEnumerable<Effect> effects, string loreDescription = null)
        {
            Name = name;
            LoreDescription = loreDescription;
            Effects = Array.AsReadOnly(effects.ToArray());
            if (string.IsNullOrWhiteSpace(name) || Effects.Count < 1 || Effects.Count > 8 || Effects.Contains(null))
                throw new ArgumentException(nameof(effects));
            bool hasDamage = false;
            foreach (var effect in Effects)
            {
                if (effect.Condition == Condition.OnHit && !hasDamage) throw new ArgumentException(nameof(effects));
                hasDamage |= effect.Type is Primitive.Damage or Primitive.Counter;
            }
        }
    }

    public sealed class PassiveDef
    {
        public PassiveHook Hook { get; }
        public string Name => Skill.Name;
        public string LoreDescription => Skill.LoreDescription;
        public int MaxTriggers { get; }
        public Skill Skill { get; }

        public PassiveDef(PassiveHook hook, Skill skill, int maxTriggers = 0)
        {
            if (!Enum.IsDefined(typeof(PassiveHook), hook)) throw new ArgumentOutOfRangeException(nameof(hook));
            if (maxTriggers < 0) throw new ArgumentOutOfRangeException(nameof(maxTriggers));
            Hook = hook;
            Skill = skill ?? throw new ArgumentNullException(nameof(skill));
            MaxTriggers = maxTriggers;
            if (skill.Effects.Any(e => e.Type == Primitive.Counter && hook != PassiveHook.OnBlock) ||
                skill.Effects.Count(e => e.Type == Primitive.SurviveLethal) != (hook == PassiveHook.OnLethal ? 1 : 0))
                throw new ArgumentException(nameof(skill));
        }
    }

    public sealed class HeroSkillDef
    {
        public string Name => Skill.Name;
        public string LoreDescription => Skill.LoreDescription;
        public string RequiredFaction { get; }
        public int MinCount { get; }
        public Skill Skill { get; }

        public HeroSkillDef(string requiredFaction, int minCount, Skill skill)
        {
            if (string.IsNullOrWhiteSpace(requiredFaction)) throw new ArgumentException(nameof(requiredFaction));
            if (minCount < 1 || minCount > 5) throw new ArgumentOutOfRangeException(nameof(minCount));
            if (skill == null || skill.HasPassiveEffect) throw new ArgumentException(nameof(skill));
            RequiredFaction = requiredFaction;
            MinCount = minCount;
            Skill = skill;
        }
    }

    public sealed class UnitTemplate
    {
        public int Id { get; }
        public int? OfficialPetId { get; }
        public string Name { get; }
        public string Era { get; }
        public string LoreSummary { get; }
        public bool IsBoss { get; }
        public Element Element { get; }
        public Role Role { get; }
        public IReadOnlyList<int> BaseStats { get; }
        public RateBonuses InnateRatesBP { get; }
        public int BasicPower { get; }
        public Skill NormalSkill { get; }
        public Skill SuperSkill { get; }
        public Skill BattleStart { get; }
        public IReadOnlyList<PassiveDef> Passives { get; }
        public string Faction { get; }
        public HeroSkillDef HeroSkill { get; }

        internal static int StatMinimum(Stat stat) => stat is Stat.PDef or Stat.MDef or Stat.SDef ? 0 : 1;

        internal static bool ValidStats(IReadOnlyList<int> stats, int maximum)
        {
            if (stats.Count != 8) return false;
            for (int i = 0; i < stats.Count; i++)
                if (stats[i] < StatMinimum((Stat)i) || stats[i] > maximum) return false;
            return true;
        }

        public UnitTemplate(int id, string name, Element element, Role role, IEnumerable<int> stats,
            Skill normalSkill, Skill superSkill, Skill battleStart = null, int? officialPetId = null,
            string era = null, string loreSummary = null, bool isBoss = false,
            IEnumerable<PassiveDef> passives = null, string faction = null, HeroSkillDef heroSkill = null,
            RateBonuses innateRatesBP = default, int basicPower = 0)
        {
            Id = id;
            Name = name;
            Element = element;
            Role = role;
            BaseStats = Array.AsReadOnly(stats.ToArray());
            if (id <= 0 || !ValidStats(BaseStats, 100000)) throw new ArgumentException(nameof(stats));
            if (basicPower < 0) throw new ArgumentOutOfRangeException(nameof(basicPower));
            InnateRatesBP = innateRatesBP;
            BasicPower = basicPower;
            NormalSkill = normalSkill ?? throw new ArgumentNullException(nameof(normalSkill));
            SuperSkill = superSkill ?? throw new ArgumentNullException(nameof(superSkill));
            if (NormalSkill.HasPassiveEffect) throw new ArgumentException(nameof(normalSkill));
            if (SuperSkill.HasPassiveEffect) throw new ArgumentException(nameof(superSkill));
            var definitions = passives?.ToList() ?? new List<PassiveDef>();
            if (battleStart != null) definitions.Insert(0, new PassiveDef(PassiveHook.BattleStart, battleStart));
            if (definitions.Count > 4 || definitions.Contains(null)) throw new ArgumentException(nameof(passives));
            Passives = definitions.AsReadOnly();
            BattleStart = definitions.FirstOrDefault(p => p.Hook == PassiveHook.BattleStart)?.Skill;
            Faction = faction;
            HeroSkill = heroSkill;
            OfficialPetId = officialPetId;
            Era = era;
            LoreSummary = loreSummary;
            IsBoss = isBoss;
        }
    }

    public sealed class UnitCatalog : ReadOnlyDictionary<int, UnitTemplate>
    {
        public string Fingerprint { get; }
        public UnitCatalog(IEnumerable<UnitTemplate> units, string fingerprint = null)
            : base(units.ToDictionary(unit => unit.Id)) => Fingerprint = fingerprint;
    }

    public readonly struct RateBonuses
    {
        public readonly int HitBP, DodgeBP, CritBP, AntiCritBP, BlockBP, BreakBP;

        public RateBonuses(int hit, int dodge, int crit, int antiCrit, int block, int breakBP)
        {
            HitBP = hit;
            DodgeBP = dodge;
            CritBP = crit;
            AntiCritBP = antiCrit;
            BlockBP = block;
            BreakBP = breakBP;
        }
    }

    public sealed class UnitSpec
    {
        public int Slot { get; }
        public int UnitId { get; }
        public IReadOnlyList<int> Training { get; }
        public Stat Talent { get; }
        public int TalentBP { get; }
        public int StatScaleBP { get; }
        public int? InitialHp { get; }

        public IReadOnlyList<int> FinalStats { get; }
        public RateBonuses RateBonusesBP { get; }
        public int StartingMomentumBonus { get; }
        public bool IsBossEncounter { get; }
        public int BossHpMultiplierBP { get; }

        public UnitSpec(int slot, int unitId, IEnumerable<int> training = null, Stat talent = Stat.Hp, int talentBP = 0,
            int statScaleBP = 10000, int? initialHp = null, IEnumerable<int> finalStats = null,
            RateBonuses rateBonusesBP = default, int startingMomentumBonus = 0,
            bool isBossEncounter = false, int bossHpMultiplierBP = 10000)
        {
            if (statScaleBP < 1000 || statScaleBP > 50000) throw new ArgumentOutOfRangeException(nameof(statScaleBP));
            if (initialHp < 1) throw new ArgumentOutOfRangeException(nameof(initialHp));
            if (bossHpMultiplierBP < 10000 || bossHpMultiplierBP > 1000000)
                throw new ArgumentOutOfRangeException(nameof(bossHpMultiplierBP));
            IsBossEncounter = isBossEncounter;
            BossHpMultiplierBP = bossHpMultiplierBP;
            Slot = slot;
            UnitId = unitId;
            Training = Array.AsReadOnly(training?.ToArray() ?? new int[8]);
            Talent = talent;
            TalentBP = talentBP;
            StatScaleBP = statScaleBP;
            InitialHp = initialHp;
            if (finalStats != null)
            {
                FinalStats = Array.AsReadOnly(finalStats.ToArray());
                if (!UnitTemplate.ValidStats(FinalStats, int.MaxValue)) throw new ArgumentException(nameof(finalStats));
            }
            RateBonusesBP = rateBonusesBP;
            StartingMomentumBonus = startingMomentumBonus;
        }
    }

    public sealed class TeamSpec
    {
        public string Formation { get; }
        public IReadOnlyList<UnitSpec> Members { get; }

        public TeamSpec(string formation, params UnitSpec[] members)
        {
            Formation = formation;
            Members = Array.AsReadOnly(members.ToArray());
        }
    }

    public sealed class BattleInput
    {
        public TeamSpec TeamA { get; }
        public TeamSpec TeamB { get; }
        public RuleSet Rules { get; }
        public UnitCatalog Catalog { get; }
        public uint Seed { get; }

        public BattleInput(TeamSpec teamA, TeamSpec teamB, RuleSet rules, UnitCatalog catalog, uint seed)
        {
            TeamA = teamA ?? throw new ArgumentNullException(nameof(teamA));
            TeamB = teamB ?? throw new ArgumentNullException(nameof(teamB));
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Seed = seed;
        }
    }
}
