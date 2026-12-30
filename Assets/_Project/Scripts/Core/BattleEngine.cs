using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Core
{
    public sealed class BattleEngine
    {
        private readonly BattleInput input;
        private readonly BattleRng rng;
        private readonly RoundScheduler scheduler = new RoundScheduler();
        private readonly List<BattleEvent> events = new List<BattleEvent>();
        private bool started;
        public BattleState State { get; }
        public BattleResult Result { get; private set; }
        public bool Finished => Result != null;
        public long DrawCount => rng.DrawCount;

        public BattleEngine(BattleInput input)
        {
            this.input = input ?? throw new ArgumentNullException(nameof(input));
            State = new BattleState(input);
            rng = new BattleRng(input.Seed);
        }

        public static BattleResult Run(BattleInput input)
        {
            var engine = new BattleEngine(input);
            engine.Start();
            while (!engine.Finished) engine.Step();
            return engine.Result;
        }

        public IReadOnlyList<BattleEvent> Start()
        {
            if (started) throw new InvalidOperationException();
            started = true;
            Write(EventKind.BattleStarted, new Opening(input, State));
            ActivateHero(State.TeamA);
            ActivateHero(State.TeamB);
            TriggerAll(PassiveHook.BattleStart);
            CheckElimination();
            return Array.AsReadOnly(events.ToArray());
        }

        public IReadOnlyList<BattleEvent> Step()
        {
            if (!started || Finished) throw new InvalidOperationException();
            int offset = events.Count;
            if (!scheduler.HasNext())
            {
                State.Round++;
                Write(EventKind.RoundStarted, scheduler.Begin(State));
                TriggerAll(PassiveHook.OnRoundStart);
                CheckElimination();
                if (Finished) return events.GetRange(offset, events.Count - offset).AsReadOnly();
            }
            var actor = scheduler.Take();
            State.Action++;
            if (Resolver(actor, "turnStart").BeginTurn())
            {
                bool super = actor.CanUseSuper;
                Resolver(actor, super ? "super" : "normal").Execute(super ? actor.Template.SuperSkill : actor.Template.NormalSkill);
            }
            CheckElimination();
            if (!Finished && !scheduler.HasNext())
            {
                Write(EventKind.RoundEnded);
                if (State.Round == input.Rules.RoundLimit) End(Winner.Draw, EndReason.RoundLimit);
            }
            return events.GetRange(offset, events.Count - offset).AsReadOnly();
        }

        private EffectResolver Resolver(UnitState actor, string key) =>
            new EffectResolver(State, input.Rules, rng, scheduler, Write, actor, key);

        private void ActivateHero(TeamState team)
        {
            foreach (var actor in team.Units)
            {
                var hero = actor.Template.HeroSkill;
                if (!actor.Alive || hero == null) continue;
                int count = team.Units.Count(u => u.Alive && u.Template.Faction == hero.RequiredFaction);
                if (count < hero.MinCount) continue;
                Write(EventKind.HeroSkillActivated, new HeroActivation(actor.Side, hero.Name, hero.LoreDescription,
                    hero.RequiredFaction, count), actor.Id, skill: "heroSkill");
                Resolver(actor, "heroSkill").Execute(hero.Skill);
                break;
            }
        }

        private void TriggerAll(PassiveHook hook)
        {
            foreach (var unit in State.TeamA.Units.Concat(State.TeamB.Units))
                if (unit.Alive) Resolver(unit, null).Trigger(unit, hook);
        }

        private void Write(EventKind kind, object payload = null, string source = null, string target = null,
            string skill = null, int? index = null) =>
            events.Add(new BattleEvent(events.Count, State, kind, payload, source, target, skill, index));

        private void CheckElimination()
        {
            bool aliveA = State.TeamA.Alive, aliveB = State.TeamB.Alive;
            if (!aliveA || !aliveB) End(aliveA ? Winner.A : aliveB ? Winner.B : Winner.Draw, EndReason.Elimination);
        }

        private void End(Winner winner, EndReason reason)
        {
            var outcome = new Outcome(winner, reason, DrawCount);
            Write(EventKind.BattleEnded, outcome);
            Result = new BattleResult(input, State, outcome, events);
        }
    }

    internal static class TargetSelector
    {
        internal static UnitState[] Select(BattleState state, UnitState actor, Target target, BattleRng rng)
        {
            var allies = state.Team(actor.Side).Units;
            switch (target)
            {
                case Target.Self: return new[] { actor };
                case Target.AllyAll: return allies.Where(unit => unit.Alive).ToArray();
                case Target.AllyDead: return allies.Where(unit => !unit.Alive).Take(1).ToArray();
                case Target.AllyLow:
                    var lowest = allies.Where(unit => unit.Alive).Aggregate((best, unit) =>
                        (long)unit.Hp * best.MaxHp < (long)best.Hp * unit.MaxHp ? unit : best);
                    return new[] { lowest };
            }
            var enemies = state.Team(actor.Side == Side.A ? Side.B : Side.A).Units.Where(unit => unit.Alive).ToArray();
            if (enemies.Length == 0) return enemies;
            var taunters = enemies.Where(unit => unit.Statuses.ContainsKey(Stat.Taunt)).ToArray();
            var candidates = taunters.Length == 0 ? enemies : taunters;
            if (target == Target.EnemyRandom) return new[] { candidates[rng.NextInt(candidates.Length)] };
            var primary = candidates.OrderBy(unit => Math.Abs(unit.Row - actor.Row)).ThenBy(unit => unit.Row)
                .ThenBy(unit => unit.Depth).ThenBy(unit => unit.Slot).First();
            switch (target)
            {
                case Target.Enemy: return new[] { primary };
                case Target.EnemyAll: return enemies.OrderBy(unit => unit.Cell).ToArray();
                case Target.EnemyBehind:
                    return new[] { enemies.FirstOrDefault(u => u.Row == primary.Row && u.Depth == primary.Depth + 1) ?? primary };
                case Target.EnemyRow: return enemies.Where(unit => unit.Row == primary.Row).OrderBy(unit => unit.Depth).ToArray();
                case Target.EnemyCol: return enemies.Where(unit => unit.Depth == primary.Depth).OrderBy(unit => unit.Row).ToArray();
                default: throw new ArgumentOutOfRangeException(nameof(target));
            }
        }
    }
}
