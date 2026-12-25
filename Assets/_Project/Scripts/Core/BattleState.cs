using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Aoqi.Core
{
    public readonly struct Status
    {
        public readonly Stat Key;
        public readonly int Value, Turns, AppliedAction;

        public Status(Stat key, int value, int turns, int appliedAction)
        {
            Key = key;
            Value = value;
            Turns = turns;
            AppliedAction = appliedAction;
        }
    }

    public sealed class UnitState
    {
        private readonly RuleSet rules;
        private readonly Formation formation;
        private readonly UnitSpec spec;
        internal Dictionary<PassiveDef, int> PassiveTriggers { get; } = new Dictionary<PassiveDef, int>();
        internal Dictionary<Effect, int> EffectTriggers { get; } = new Dictionary<Effect, int>();
        internal SortedDictionary<Stat, Status> Effects { get; } = new SortedDictionary<Stat, Status>();
        public IReadOnlyDictionary<Stat, Status> Statuses { get; }
        public UnitTemplate Template { get; }
        public Side Side { get; }
        public int Slot => spec.Slot;
        public string Id { get; }
        public int Cell { get; }
        public int Row => Grid.Position(Cell).row;
        public int Depth => Grid.Position(Cell).depth;
        public int MaxHp { get; }
        public int Hp { get; internal set; }
        public int Qi { get; internal set; }
        internal bool CanUseSuper => Qi == rules.MaxQi;
        public bool IsBossEncounter => spec.IsBossEncounter;
        public RateBonuses Rates { get; }
        public int Shield { get; internal set; }
        public bool Alive => Hp > 0;
        public int StatusVersion { get; internal set; }

        internal UnitState(Side side, UnitSpec member, Formation layout, BattleInput input)
        {
            rules = input.Rules;
            formation = layout;
            spec = member;
            if (Slot < 1 || Slot > 5 || !input.Catalog.TryGetValue(member.UnitId, out var template) ||
                member.Training.Count != 8 || member.Training.Any(value => value < 0 || value > rules.TrainingLimit) ||
                member.Training.Sum() > rules.TotalTrainingLimit || member.Talent < Stat.Hp || member.Talent > Stat.Speed ||
                member.TalentBP < 0 || member.TalentBP > rules.TalentLimitBP || !rules.Roles.ContainsKey(template.Role) ||
                !Enum.IsDefined(typeof(Element), template.Element)) throw new ArgumentException(nameof(member));
            Template = template;
            var innate = template.InnateRatesBP;
            var extra = spec.RateBonusesBP;
            checked
            {
                Rates = new RateBonuses(innate.HitBP + extra.HitBP, innate.DodgeBP + extra.DodgeBP,
                    innate.CritBP + extra.CritBP, innate.AntiCritBP + extra.AntiCritBP,
                    innate.BlockBP + extra.BlockBP, innate.BreakBP + extra.BreakBP);
            }
            Statuses = new ReadOnlyDictionary<Stat, Status>(Effects);
            Side = side;
            Id = side.ToString() + Slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Cell = layout.Cells[Slot - 1];
            MaxHp = Get(Stat.Hp);
            Hp = spec.InitialHp.HasValue ? Math.Max(1, Math.Min(MaxHp, spec.InitialHp.Value)) : MaxHp;
            Qi = (int)Math.Max(0, Math.Min(rules.MaxQi, (long)rules.InitialQi + spec.StartingMomentumBonus));
        }

        public int Get(Stat stat)
        {
            if (stat >= Stat.Burn) return 0;
            checked
            {
                int modifier = formation.Modifier(stat) + (Effects.TryGetValue(stat, out var status) ? status.Value : 0);
                var bonus = rules.Roles[Template.Role];
                switch (stat)
                {
                    case Stat.Hit: return rules.HitBP + Rates.HitBP + bonus.Hit + modifier;
                    case Stat.Crit: return rules.CritBP + Rates.CritBP + bonus.Crit + modifier;
                    case Stat.Block: return rules.BlockBP + Rates.BlockBP + bonus.Block + modifier;
                    case Stat.Dodge: return rules.DodgeBP + Rates.DodgeBP + modifier;
                    case Stat.DamageReduce:
                    case Stat.Taunt: return modifier;
                }
                // The campaign snapshot already includes level and cultivation. Formation and statuses remain live.
                long scaled;
                if (spec.FinalStats != null) scaled = spec.FinalStats[(int)stat];
                else
                {
                    int scale = stat == Stat.Hp ? rules.HpTrainingScaleBP : rules.TrainingScaleBP;
                    long trained = Template.BaseStats[(int)stat] + DamageCalculator.Scale(spec.Training[(int)stat], scale);
                    scaled = DamageCalculator.Scale(trained, spec.StatScaleBP);
                    if (spec.Talent == stat) modifier += spec.TalentBP;
                }
                long value = Math.Max(UnitTemplate.StatMinimum(stat), DamageCalculator.Scale(scaled, 10000 + modifier));
                if (stat == Stat.Hp && spec.BossHpMultiplierBP != 10000)
                    value = DamageCalculator.Scale(value, spec.BossHpMultiplierBP);
                return (int)value;
            }
        }
    }

    public sealed class TeamState
    {
        public IReadOnlyList<UnitState> Units { get; }
        public bool Alive => Units.Any(unit => unit.Alive);
        public long Speed => Units.Where(unit => unit.Alive).Sum(unit => (long)unit.Get(Stat.Speed));

        internal TeamState(Side side, TeamSpec team, BattleInput input)
        {
            if (!input.Rules.Formations.TryGetValue(team.Formation, out var formation) ||
                team.Members.Count < 1 || team.Members.Count > 5 || team.Members.Contains(null) ||
                team.Members.Select(member => member.Slot).Distinct().Count() != team.Members.Count)
                throw new ArgumentException(nameof(team));
            Units = Array.AsReadOnly(team.Members.OrderBy(member => member.Slot)
                .Select(member => new UnitState(side, member, formation, input)).ToArray());
        }
    }

    public sealed class BattleState
    {
        public TeamState TeamA { get; }
        public TeamState TeamB { get; }
        public Side FirstSide { get; }
        public int Round { get; internal set; }
        public int Action { get; internal set; }
        public TeamState Team(Side side) => side == Side.A ? TeamA : TeamB;

        internal BattleState(BattleInput input)
        {
            TeamA = new TeamState(Side.A, input.TeamA, input);
            TeamB = new TeamState(Side.B, input.TeamB, input);
            FirstSide = TeamA.Speed >= TeamB.Speed ? Side.A : Side.B;
        }
    }

    internal sealed class RoundScheduler
    {
        private readonly Queue<UnitState>[] queues = { new Queue<UnitState>(), new Queue<UnitState>() };
        private readonly HashSet<UnitState> invalid = new HashSet<UnitState>();
        private int next;

        internal void Invalidate(UnitState unit) => invalid.Add(unit);

        internal RoundSnapshot Begin(BattleState state)
        {
            invalid.Clear();
            next = (int)state.FirstSide;
            foreach (var unit in state.TeamA.Units.Concat(state.TeamB.Units))
                if (unit.Alive) queues[(int)unit.Side].Enqueue(unit);
            return new RoundSnapshot(queues[0], queues[1]);
        }

        internal bool HasNext()
        {
            foreach (var queue in queues)
                while (queue.Count > 0 && invalid.Contains(queue.Peek())) queue.Dequeue();
            return queues[0].Count + queues[1].Count > 0;
        }

        internal UnitState Take()
        {
            if (queues[next].Count == 0) next = 1 - next;
            var actor = queues[next].Dequeue();
            next = 1 - next;
            return actor;
        }
    }
}
