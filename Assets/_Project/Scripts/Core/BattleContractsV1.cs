using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Core
{
    public enum EncounterV1 { Standard, Tutorial, Boss }
    public enum StatusV1 { Stun, Sleep, Immunity, Dot, Regen, Counter, DeathGuard, Revive, DamageUp, Reduction, Vulnerability, StatsUp, StatsDown, Blind, DodgeDown, Freeze, Confusion, Paralysis }
    public enum PhaseV1 { Entry, RoundStart, BeforeAction, Immunity, Attack, Defense, FullHp, Damage,
        Lethal, Additional, Attacker, Defender, CastEnd, RoundEnd }
    public enum EventV1 { Opening, Entry, Speed, Initiative, Round, Action, Skip, Roll, Segment, Extra, Counter,
        Dot, Heal, Shield, Qi, Status, Intercept, Revive, Death, EndAction, EndRound, End, PotentialRoll, Potential }

    public sealed class BuffV1
    {
        public StatusV1 Kind;
        public bool Dispellable = true;
        public int Id, Value, Priority, PotentialId, Turns = 1, Stacks = 1;
        public BuffV1 Copy() => (BuffV1)MemberwiseClone();
    }

    public sealed class SkillV1
    {
        public string Id;
        public Target Target = Target.Enemy;
        public Channel? Channel;
        public int PowerBp = 10000, ExtraDamage, Shield;
        public int[] Weights = { 10000 };
        public SkillV1 Copy()
        {
            var copy = (SkillV1)MemberwiseClone();
            copy.Weights = Weights.ToArray();
            copy.Apply = Apply.Select(b => b.Copy()).ToArray();
            return copy;
        }
        public BuffV1[] Apply = Array.Empty<BuffV1>();
    }

    // Frozen by the Data bridge before each run. Panel uses chapter 2 order.
    public sealed class EntryV1
    {
        public bool PotentialSuspended;
        public string InstanceId;
        public EncounterV1 Encounter;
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
        public EntryV1[] Members;
        public TeamV1 Copy()
        {
            var copy = (TeamV1)MemberwiseClone();
            copy.Members = Members.Select(u => u.Copy()).ToArray();
            return copy;
        }
        public int Power => Members.Sum(x => x.Power + x.HeroIncrement);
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
        public int Seq, Parent, Round, Action, SourceCell, TargetCell, Segment, ElementBp;
        public string Source, Target, Skill, Reason, ImmunitySource;
        public long DrawCount, Amount;
        public int HitRoll, CritRoll, BlockRoll, HitBp, CritBp, BlockBp;
        public bool Hit, Critical, Blocked;
        public int BuffId, PotentialId, Stacks, Turns, AppliedSeq, Value, Priority;
        public StatusV1? Status;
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
