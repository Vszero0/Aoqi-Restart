using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Aoqi.Core
{
    public enum Winner { A, B, Draw }
    public enum EndReason { Elimination, RoundLimit }
    public enum EventKind
    {
        BattleStarted, RoundStarted, ActionStarted, EffectSkipped, HitRolled, ShieldChanged,
        DamageResolved, Died, HealResolved, QiChanged, StatusSet, Revived, StatusTicked,
        StatusExpired, ActionEnded, RoundEnded, BattleEnded,
        HeroSkillActivated, PassiveTriggered, StatusBlocked, StatusDispelled, ActionSkipped, DotDamageResolved, LethalPrevented, PanelChanged, PotentialTriggered,
        TechniqueTriggered
    }
    public enum ChangeReason { Normal, Super, Hit, Block, Kill, ModifyQi, Shield, Absorption, Heal, Revive }
    public enum SkipReason { NoTarget, Ineligible, ConditionFailed }

    public sealed class Snapshot<T> : ReadOnlyCollection<T>
    {
        public Snapshot(IEnumerable<T> values) : base(values.ToArray()) { }
        public override bool Equals(object obj) => obj is Snapshot<T> other && this.SequenceEqual(other);
        public override int GetHashCode() => this.Aggregate(17, (hash, item) => unchecked(hash * 31 + item.GetHashCode()));
    }

    public readonly struct InitialUnit
    {
        public readonly string Id;
        public readonly int TemplateId, Cell, Hp, Qi;
        public readonly Snapshot<int> Panel;
        public readonly bool IsBossEncounter;
        internal InitialUnit(UnitState unit)
            : this(unit.Id, unit.Template.Id, unit.Cell, unit.Hp, unit.Qi,
                new Snapshot<int>(Enum.GetValues(typeof(Stat)).Cast<Stat>().Select(unit.Get)), unit.IsBossEncounter) { }
        internal InitialUnit(string id, int templateId, int cell, int hp, int qi, Snapshot<int> panel, bool isBossEncounter)
        {
            IsBossEncounter = isBossEncounter;
            Id = id;
            TemplateId = templateId;
            Cell = cell;
            Hp = hp;
            Qi = qi;
            Panel = panel;
        }
    }

    public readonly struct Opening
    {
        public readonly string Version, RulesHash, CatalogHash, FormationA, FormationB;
        public readonly uint Seed;
        public readonly Side FirstSide;
        public readonly Snapshot<InitialUnit> Units;
        internal Opening(BattleInput input, BattleState state)
            : this(input.Rules.Version, input.Rules.Fingerprint, input.Catalog.Fingerprint,
                input.TeamA.Formation, input.TeamB.Formation, input.Seed, state.FirstSide,
                new Snapshot<InitialUnit>(state.TeamA.Units.Concat(state.TeamB.Units).Select(unit => new InitialUnit(unit)))) { }
        internal Opening(string version, string rulesHash, string catalogHash, string formationA,
            string formationB, uint seed, Side firstSide, Snapshot<InitialUnit> units)
        {
            Version = version;
            RulesHash = rulesHash;
            CatalogHash = catalogHash;
            FormationA = formationA;
            FormationB = formationB;
            Seed = seed;
            FirstSide = firstSide;
            Units = units;
        }
    }

    public readonly struct RoundSnapshot
    {
        public readonly Snapshot<string> TeamA, TeamB;
        internal RoundSnapshot(IEnumerable<UnitState> teamA, IEnumerable<UnitState> teamB)
            : this(teamA.Select(unit => unit.Id), teamB.Select(unit => unit.Id)) { }
        internal RoundSnapshot(IEnumerable<string> teamA, IEnumerable<string> teamB)
        {
            TeamA = new Snapshot<string>(teamA);
            TeamB = new Snapshot<string>(teamB);
        }
    }

    public readonly struct Cast
    {
        public readonly int StatusVersion;
        public readonly string Name;
        public readonly Snapshot<Snapshot<string>> TargetsByEffect;
        internal Cast(int version, Skill skill, IEnumerable<UnitState[]> targets)
            : this(version, skill.Name, targets.Select(group => group.Select(unit => unit.Id))) { }
        internal Cast(int version, string name, IEnumerable<IEnumerable<string>> targets)
        {
            StatusVersion = version;
            Name = name;
            TargetsByEffect = new Snapshot<Snapshot<string>>(targets.Select(group => new Snapshot<string>(group)));
        }
    }

    public readonly struct Change
    {
        public readonly int Before, After;
        public readonly ChangeReason Reason;
        internal Change(int before, int after, ChangeReason reason) => (Before, After, Reason) = (before, after, reason);
    }

    public readonly struct StatusChange
    {
        public readonly Status? Before, After;
        internal StatusChange(Status? before, Status? after) => (Before, After) = (before, after);
    }

    public readonly struct HitRoll
    {
        public readonly int HitRollBP, CritRollBP, BlockRollBP, HitBP, CritBP, BlockBP;
        public readonly bool Hit, Critical, Blocked, Immune;
        internal HitRoll(BattleRng rng, UnitState actor, UnitState target)
        {
            Immune = false;
            HitRollBP = rng.NextInt();
            CritRollBP = rng.NextInt();
            BlockRollBP = rng.NextInt();
            HitBP = DamageCalculator.Threshold(actor.Get(Stat.Hit) - target.Get(Stat.Dodge));
            CritBP = DamageCalculator.Threshold(actor.Get(Stat.Crit) - target.Rates.AntiCritBP);
            BlockBP = DamageCalculator.Threshold(target.Get(Stat.Block) - actor.Rates.BreakBP);
            Hit = DamageCalculator.Pass(HitRollBP, HitBP);
            Critical = Hit && DamageCalculator.Pass(CritRollBP, CritBP);
            Blocked = Hit && DamageCalculator.Pass(BlockRollBP, BlockBP);
        }
        internal HitRoll(int hitRoll, int critRoll, int blockRoll, int hitBp, int critBp, int blockBp,
            bool hit, bool critical, bool blocked, bool immune = false)
        {
            Immune = immune;
            HitRollBP = hitRoll;
            CritRollBP = critRoll;
            BlockRollBP = blockRoll;
            HitBP = hitBp;
            CritBP = critBp;
            BlockBP = blockBp;
            Hit = hit;
            Critical = critical;
            Blocked = blocked;
        }
    }

    public readonly struct HeroActivation
    {
        public readonly Side Side;
        public readonly string Name, Description, Faction;
        public readonly int Count;
        public HeroActivation(Side side, string name, string description, string faction, int count) =>
            (Side, Name, Description, Faction, Count) = (side, name, description, faction, count);
    }

    public readonly struct PassiveActivation
    {
        public readonly PassiveHook Hook;
        public readonly string Name;
        public PassiveActivation(PassiveHook hook, string name) => (Hook, Name) = (hook, name);
    }

    public readonly struct DotDamage
    {
        public readonly Stat Kind;
        public readonly int Before, After;
        public int Loss => Before - After;
        public DotDamage(Stat kind, int before, int after) => (Kind, Before, After) = (kind, before, after);
    }

    public readonly struct Damage
    {
        public readonly long Theoretical;
        public readonly int Absorbed, Before, After, ElementBP;
        public int Loss => Before - After;
        internal Damage(long raw, int absorbed, int before, int after, int elementBP = 10000) =>
            (Theoretical, Absorbed, Before, After, ElementBP) = (raw, absorbed, before, after, elementBP);
    }

    public readonly struct Death
    {
        public readonly int QiBefore, ShieldBefore, QiAfter, ShieldAfter;
        public readonly Snapshot<Status> Cleared;
        internal Death(UnitState unit)
        {
            QiBefore = unit.Qi;
            ShieldBefore = unit.Shield;
            QiAfter = ShieldAfter = 0;
            Cleared = new Snapshot<Status>(unit.Statuses.Values);
        }
        internal Death(int qiBefore, int shieldBefore, Snapshot<Status> cleared)
        {
            QiBefore = qiBefore;
            ShieldBefore = shieldBefore;
            QiAfter = ShieldAfter = 0;
            Cleared = cleared;
        }
    }

    public readonly struct Outcome
    {
        public readonly Winner Winner;
        public readonly EndReason Reason;
        public readonly long DrawCount;
        internal Outcome(Winner winner, EndReason reason, long draws) => (Winner, Reason, DrawCount) = (winner, reason, draws);
    }

    public readonly struct BattleEvent
    {
        public readonly long Seq;
        public readonly int Round, Action;
        public readonly EventKind Kind;
        public readonly string SourceId, TargetId, SkillKey;
        public readonly int? EffectIndex;
        public readonly object Payload;

        internal BattleEvent(long seq, BattleState state, EventKind kind, object payload, string source,
            string target, string skill, int? index)
            : this(seq, state.Round, state.Action, kind, payload, source, target, skill, index) { }
        internal BattleEvent(long seq, int round, int action, EventKind kind, object payload, string source,
            string target, string skill, int? index)
        {
            Seq = seq;
            Round = round;
            Action = action;
            Kind = kind;
            Payload = payload;
            SourceId = source;
            TargetId = target;
            SkillKey = skill;
            EffectIndex = index;
        }
    }

    public sealed class ReplayHeader
    {
        public TeamSpec TeamA { get; }
        public TeamSpec TeamB { get; }
        public uint Seed { get; }
        public string RuleVersion { get; }
        public string RuleSnapshot { get; }
        public string RuleFingerprint { get; }
        public string CatalogFingerprint { get; }

        internal ReplayHeader(BattleInput input)
        {
            TeamA = input.TeamA;
            TeamB = input.TeamB;
            Seed = input.Seed;
            RuleVersion = input.Rules.Version;
            RuleSnapshot = input.Rules.Snapshot;
            RuleFingerprint = input.Rules.Fingerprint;
            CatalogFingerprint = input.Catalog.Fingerprint;
        }
    }

    public sealed class BattleResult
    {
        public ReplayHeader Header { get; }
        public Winner Winner { get; }
        public EndReason Reason { get; }
        public long DrawCount { get; }
        public BattleState State { get; }
        public IReadOnlyList<BattleEvent> Events { get; }

        internal BattleResult(BattleInput input, BattleState state, Outcome outcome, IEnumerable<BattleEvent> events)
        {
            Header = new ReplayHeader(input);
            State = state;
            Winner = outcome.Winner;
            Reason = outcome.Reason;
            DrawCount = outcome.DrawCount;
            Events = Array.AsReadOnly(events.ToArray());
        }

        public long? FirstDifference(IReadOnlyList<BattleEvent> other)
        {
            int common = Math.Min(Events.Count, other.Count);
            for (int index = 0; index < common; index++)
                if (!Events[index].Equals(other[index])) return index;
            return Events.Count == other.Count ? (long?)null : common;
        }
    }
}
