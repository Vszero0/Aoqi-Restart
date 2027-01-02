using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Core
{
    public enum EncounterV1 { Standard, Tutorial, Boss }
    public enum StatusV1 { Stun, Sleep, Immunity, Dot, Regen, Counter, DeathGuard, Revive, DamageUp, Reduction, Vulnerability, StatsUp, StatsDown, Blind, DodgeDown, Freeze, Confusion, Paralysis, Modifier, Taunt, Reflect, Bloodline, Awaken, Drumstick, BossEvade, RoastFish, PowerPill }
    public enum PhaseV1 { Entry, RoundStart, BeforeAction, Immunity, Attack, Defense, FullHp, Damage,
        Lethal, Additional, Attacker, Defender, CastEnd, RoundEnd }
    public enum EventV1 { Opening, Entry, Speed, Initiative, Round, Action, Skip, Roll, Segment, Extra, Counter,
        Dot, Heal, Shield, Qi, Status, Intercept, Revive, Death, EndAction, EndRound, End, PotentialRoll, Potential }

    public sealed class BuffV1
    {
        public StatusV1 Kind;
        // A stat-specific buff must never fall back to all stats or affect initiative.
        public Stat? Attribute;
        public string Family;
        public bool Dispellable = true;
        public int Id, Value, Priority, PotentialId, Turns = 1, Stacks = 1;
        public BuffV1 Copy() => (BuffV1)MemberwiseClone();
    }

    // Mechanics whose timing or calculations require more than the ordered effect list.
    public enum Technique
    {
        None, Insight, HuntClaws, Despair, Learn, SuperFocus, Feast, ConvertGuard, DrainPair, Bloodline,
        Repair, LastStand, WoundedCrit, Riposte, Frost, Stun, Reflect, BreakArmor, Rage,
        Curse, DrainLife, Confuse, Recharge, NightBlade, Nightmare, Awaken, AwakenedGuard, Archer,
        Paralyze, DragonChill, DragonBurst, HealStars, Judgement, Verdict, StealAttack, BossSlayer,
        BossCrit, BossBlock, BossBurst, BossTransform, BossEvasionDown, BossEvade, ExposeBoss, AccurateShot,
        PiercingShot, CannonCharge, CannonBurst, BladeCharge, Execute, WaterCrit, PierceArmor,
        SacredGuard, Escalate, SlayerBurst, UndyingStar, GuardianStarHeal, PowerPill, ConvertAttack
    }

    public struct BattleOptionsV1
    {
        public int RoundLimitOverride;
        public bool SurviveWinOnRoundLimit;
        public bool IsDefault => RoundLimitOverride <= 0 && !SurviveWinOnRoundLimit;
    }

    public static class StarPowerV1
    {
        public const int Maximum = 3 * 350;
        public static int Capped(int power) => Math.Clamp(power, 0, Maximum);
        // Local calibration: at level 100 one point of star power adds one entry HP.
        public static int EntryHp(int power, int level) => Capped(power) * level / 100;
    }

    public sealed class SkillV1
    {
        public string Id, Description;
        public Technique Technique;
        public int Parameter;
        // Immutable effects in their original order, including individual selectors and conditions.
        public Effect[] Effects = Array.Empty<Effect>();
        public Target Target = Target.Enemy;
        public Channel? Channel;
        public int PowerBp = 10000, ExtraDamage, Shield;
        public int[] Weights = { 10000 };
        public SkillV1 Copy()
        {
            var copy = (SkillV1)MemberwiseClone();
            copy.Weights = Weights.ToArray();
            copy.Effects = Effects.ToArray();
            copy.Apply = Apply.Select(b => b.Copy()).ToArray();
            return copy;
        }
        public BuffV1[] Apply = Array.Empty<BuffV1>();
    }

    // Frozen by the Data bridge before each run. Panel uses chapter 2 order.
    public sealed class EntryV1
    {
        public bool PotentialSuspended, StarSpirit, GuardianStar;
        public string InstanceId;
        public EncounterV1 Encounter;
        public int Level = 100, StarPower, PersonalMaxHp;
        public int PetId, Cell, Job, PotentialId, PotentialLevel, Power, HeroIncrement;
        public Element Element;
        public int[] Panel;
        public RateBonuses Rates;
        public int Hp, Qi, Shield, DamageBp, ReductionBp, BossDamageBp;
        public SkillV1 Normal, Super;
        public BuffV1[] Initial;
        public EntryV1 Copy()
        {
            var copy = (EntryV1)MemberwiseClone();
            copy.Normal = Normal.Copy();
            copy.Super = Super.Copy();
            copy.Initial = Initial.Select(b => b.Copy()).ToArray();
            copy.Panel = Panel.ToArray();
            return copy;
        }
    }

    public sealed class TeamV1
    {
        public string Formation, Leader;
        public int HeroId;
        public int FormationLevel;
        public EntryV1[] Members;
        public TeamV1 Copy()
        {
            var copy = (TeamV1)MemberwiseClone();
            copy.Members = Members.Select(u => u.Copy()).ToArray();
            return copy;
        }
        public int BasePower => Members.Sum(x => x.Power + x.HeroIncrement);
        public int Power => checked((int)((long)BasePower * (100 + Math.Max(0, FormationLevel)) / 100));
        public int FormationPowerBonus => Power - BasePower;
    }

    public sealed class FighterV1
    {
        public EntryV1 Entry { get; }
        public Side Side { get; }
        public string Id => Side + "/" + Entry.InstanceId;
        public int Cell => Entry.Cell;
        public int Hp { get; internal set; }
        public int Qi { get; internal set; }
        public int Shield { get; internal set; }
        public int MaxHp => Entry.Panel[6];
        public bool Alive => Hp > 0;
        public int Speed { get; internal set; }
        internal int BaseSpeed;
        internal readonly Dictionary<object,int> Uses = new();
        internal readonly List<ActiveV1> Active = new();
        public IReadOnlyList<ActiveV1> Statuses => Active.AsReadOnly();
        internal FighterV1(Side side, EntryV1 entry)
        {
            Side = side;
            Entry = entry;
            Hp = entry.Hp;
            Qi = entry.Qi;
            Shield = entry.Shield;
            BaseSpeed = Speed = entry.Panel[7];
        }
    }

    public sealed class ActiveV1
    {
        public FighterV1 Source { get; internal set; }
        public BuffV1 Buff { get; internal set; }
        internal int AppliedAction;
        public int Sequence { get; internal set; }
    }

    public readonly struct ValuesV1
    {
        public readonly int Hp, Shield, Qi;
        public ValuesV1(FighterV1 unit) => (Hp, Shield, Qi) = (unit?.Hp ?? 0, unit?.Shield ?? 0, unit?.Qi ?? 0);
        public ValuesV1(ValuesV1 a, ValuesV1 b) => (Hp, Shield, Qi) = (a.Hp-b.Hp, a.Shield-b.Shield, a.Qi-b.Qi);
    }

    public struct BattleEventV1
    {
        public EventV1 Kind;
        public int? EffectIndex;
        public int Seq, Parent, Round, Action, SourceCell, TargetCell, Segment, ElementBp;
        public string Source, Target, Skill, Reason, ImmunitySource;
        public Snapshot<Snapshot<string>> TargetsByEffect;
        public Snapshot<int> UpdatedPanel;
        public long DrawCount, Amount;
        // Feedback accompanies the resolved packet, never a separate combat action.
        public Technique TriggeredTechnique;
        // First segment only. Effective loss prevented by block and net reduction, before shield absorption.
        public long Mitigated;
        public int HitRoll, CritRoll, BlockRoll, HitBp, CritBp, BlockBp;
        public bool Hit, Critical, Blocked;
        public int BuffId, PotentialId, Stacks, Turns, AppliedSeq, Value, Priority;
        public StatusV1? Status;
        public Stat? Attribute;
        public ValuesV1 Before, After;
        public bool IsSummary => Kind == EventV1.EndAction;
        public ValuesV1 Delta => new ValuesV1(After, Before);
    }

    public sealed class ResultV1
    {
        public string Fingerprint { get; internal set; }
        public Side First { get; internal set; }
        public Outcome Outcome { get; internal set; }
        public IReadOnlyList<BattleEventV1> Events { get; internal set; }
        public IReadOnlyList<FighterV1> Units { get; internal set; }
    }

    // A hook instance belongs to one run. Only the engine draws and commits changes.
    public interface IPotentialV1
    {
        string Version { get; }
        void Resolve(PhaseV1 phase, PotentialContextV1 context);
    }

    public sealed class PotentialContextV1
    {
        public FighterV1 Actor, Target;
        public IReadOnlyList<FighterV1> Units;
        public FighterV1 Owner;
        public int BaseBuff, PotentialDamage;
        public Action<int,int> Record;
        public Action<FighterV1> Dispel;
        public int Round, Action, RestoreHp, ExtraDamage, PowerBp, ReductionBp, DamageBp;
        public long Attack, Defense, HpLoss;
        public string ImmunitySource;
        public bool Critical, Blocked, Super;
        public Func<int, int, bool> Chance;
        public Action<FighterV1, BuffV1> Apply;
        public Action<FighterV1, int, int> ChangeQi, Heal;
        public Action<FighterV1, int> SetEntrySpeed;
        public EventV1 DamageKind;
    }
}
