using System;
using System.Collections.Generic;
using System.Linq;
using static Aoqi.Core.DamageCalculator;

namespace Aoqi.Core
{
    public sealed partial class BattleEngineV1
    {
        readonly RuleSet rules;
        readonly BattleRng rng;
        readonly IPotentialV1 hooks;
        readonly BattleOptionsV1 options;
        readonly FighterV1[] units;
        readonly List<BattleEventV1> events = new();
        readonly HashSet<FighterV1> spent = new();
        Side first;
        int round, action;
        int? effectIndex;
        string skillId;
        bool started;

        public BattleEngineV1(RuleSet rules, TeamV1 a, TeamV1 b, uint seed, IPotentialV1 hooks,
            BattleOptionsV1 options = default)
        {
            if (rules.Version != "CultivationV1") throw new ArgumentException(nameof(rules));
            this.rules = rules;
            this.hooks = hooks;
            this.options = options;
            rng = new BattleRng(seed);
            IEnumerable<FighterV1> Team(TeamV1 t, Side side)
            {
                var cells = rules.Formations[t.Formation].Cells.ToArray();
                return t.Members.OrderBy(x => Array.IndexOf(cells, x.Cell)).Select(x => new FighterV1(side, x));
            }
            units = Team(a, Side.A).Concat(Team(b, Side.B)).ToArray();
        }

        int Emit(EventV1 kind, int parent, FighterV1 actor = null, FighterV1 target = null,
            ValuesV1? before = null, string reason = null, long amount = 0, BattleEventV1 e = default)
        {
            e.Kind = kind;
            if (kind == EventV1.Speed || kind == EventV1.Status && reason != "tick" &&
                e.Status is StatusV1.Modifier or StatusV1.Blind or StatusV1.DodgeDown)
                e.UpdatedPanel = LivePanel(target);
            e.Seq = events.Count + 1;
            e.Parent = parent;
            e.Round = round;
            e.Action = action;
            e.EffectIndex = effectIndex;
            e.DrawCount = rng.DrawCount;
            e.Source = actor?.Id;
            e.SourceCell = actor?.Cell ?? 0;
            e.Target = target?.Id;
            e.TargetCell = target?.Cell ?? 0;
            e.After = new ValuesV1(target);
            e.Before = before ?? e.After;
            e.Reason = reason;
            e.Amount = amount;
            e.Skill = skillId;
            events.Add(e);
            return e.Seq;
        }

        void Hook(PhaseV1 phase, int parent, PotentialContextV1 ctx)
        {
            if (hooks == null) return;
            ctx.Owner = ctx.Actor;
            ctx.BaseBuff = 0;
            ctx.Record = (id,bp) => Emit(EventV1.Potential,parent,ctx.Owner,ctx.Target,reason:phase.ToString(),
                e:new BattleEventV1 { PotentialId=id, BuffId=ctx.BaseBuff, Value=bp });
            ctx.Dispel = target =>
            {
                int id = Emit(EventV1.Potential,parent,ctx.Owner,target,reason:"dispel",
                    e:new BattleEventV1 { PotentialId=ctx.Owner.Entry.PotentialId, BuffId=ctx.BaseBuff });
                foreach (var item in Ordered(target.Active).Where(x => x.Buff.Dispellable && !Harmful(x.Buff)).ToArray())
                    Remove(id,target,item,"dispel");
            };
            ctx.Round = round;
            ctx.Action = action;
            ctx.Units = Array.AsReadOnly(units);
            ctx.Chance = (potential, bp) =>
            {
                if (bp <= 0 || bp >= 10000) return bp >= 10000;
                int roll = rng.NextInt();
                Emit(EventV1.PotentialRoll, parent, ctx.Owner, ctx.Target, reason: phase.ToString(),
                    e: new BattleEventV1 { PotentialId = potential, BuffId = ctx.BaseBuff, HitRoll = roll, HitBp = bp, Hit = roll < bp });
                return roll < bp;
            };
            ctx.Apply = (target,buff) => Apply(parent, ctx.Owner, target, buff);
            ctx.ChangeQi = (target,delta,id) =>
            {
                if (target.Alive) Qi(parent,ctx.Owner,target,delta,"potential",id,ctx.BaseBuff);
            };
            ctx.Heal = (target,amount,id) => Heal(parent,ctx.Owner,target,amount,potential:id,baseBuff:ctx.BaseBuff);
            ctx.SetEntrySpeed = (target,speed) =>
            {
                if (phase != PhaseV1.Entry || speed < 0) throw new InvalidOperationException();
                target.BaseSpeed = target.Speed = speed;
                Emit(EventV1.Speed,parent,ctx.Actor,target,amount:speed);
            };
            hooks.Resolve(phase, ctx);
        }

        bool Alive(Side side) => units.Any(x => x.Side == side && x.Alive);
        bool Over => !Alive(Side.A) || !Alive(Side.B);
        static Side Other(Side side) => side == Side.A ? Side.B : Side.A;

        public ResultV1 Run(string fingerprint)
        {
            if (started) throw new InvalidOperationException();
            started = true;
            int opening = Emit(EventV1.Opening, 0, reason: fingerprint);
            foreach (var u in units)
            {
                int entry = Emit(EventV1.Entry, opening, u, u, default(ValuesV1));
                foreach (var buff in u.Entry.Initial) Apply(entry,u,u,buff);
            }
            foreach (var u in units.Where(x => x.Alive))
                Hook(PhaseV1.Entry, opening, new PotentialContextV1 { Actor = u, Target = u });
            long Speed(Side s) => units.Where(x => x.Alive && x.Side == s).Sum(x => (long)x.Speed);
            first = Speed(Side.A) >= Speed(Side.B) ? Side.A : Side.B;
            Emit(EventV1.Initiative, opening, reason: first.ToString());
            int limit = options.RoundLimitOverride > 0 ? options.RoundLimitOverride : rules.RoundLimit;
            while (!Over && round < limit)
            {
                round++;
                spent.Clear();
                int root = Emit(EventV1.Round, opening);
                Hook(PhaseV1.RoundStart, root, new PotentialContextV1());
                foreach (var u in units.Where(x => x.Alive)) StartRoundSkills(root,u);
                Side next = first;
                while (!Over)
                {
                    bool Ready(FighterV1 unit) => unit.Alive && !spent.Contains(unit);
                    var actor = units.FirstOrDefault(x => x.Side == next && Ready(x)) ?? units.FirstOrDefault(Ready);
                    if (actor == null) break;
                    spent.Add(actor);
                    next = Other(actor.Side);
                    action++;
                    Act(root, actor);
                    skillId = null;
                }
                if (!Over) Tick(root);
                Emit(EventV1.EndRound, root);
            }
            var winner = Alive(Side.A) == Alive(Side.B)
                ? (options.SurviveWinOnRoundLimit && Alive(Side.A) ? Winner.A : Winner.Draw)
                : Alive(Side.A) ? Winner.A : Winner.B;
            var outcome = new Outcome(winner, Over ? EndReason.Elimination : EndReason.RoundLimit, rng.DrawCount);
            Emit(EventV1.End, opening, reason: winner + "/" + outcome.Reason);
            return new ResultV1 { Fingerprint = fingerprint, First = first, Units = Array.AsReadOnly(units),
                Events = events.AsReadOnly(), Outcome = outcome };
        }

        IEnumerable<FighterV1> Targets(FighterV1 actor, Target type)
        {
            var alive = units.Where(x => x.Alive).OrderBy(x => x.Cell);
            var allies = alive.Where(x => x.Side == actor.Side);
            if (type == Target.Self) return new[] { actor };
            if (type == Target.AllyAll) return allies;
            if (type == Target.AllyDead) return units.Where(x => !x.Alive && x.Side == actor.Side).OrderBy(x => x.Cell).Take(1);
            if (type == Target.AllyLow) return allies.OrderBy(x => (decimal)x.Hp / x.MaxHp).Take(1);
            var enemies = alive.Where(x => x.Side != actor.Side).ToArray();
            if (type == Target.EnemyAll) return enemies;
            var forced = enemies.Where(x => Find(x,StatusV1.Taunt) != null).ToArray();
            var pool = forced.Length > 0 ? forced : enemies;
            if (type == Target.EnemyRandom) return new[] { pool[rng.NextInt(pool.Length)] };
            int Row(FighterV1 x) => Grid.Position(x.Cell).row;
            int Depth(FighterV1 x) => Grid.Position(x.Cell).depth;
            var primary = pool.OrderBy(x => Math.Abs(Row(actor) - Row(x))).ThenBy(Row).ThenBy(Depth).First();
            return type switch
            {
                Target.Enemy => new[] { primary },
                Target.EnemyBehind => new[] { enemies.FirstOrDefault(x => Row(x)==Row(primary) &&
                    Depth(x)==Depth(primary)+1) ?? primary },
                Target.EnemyRow => enemies.Where(x => Row(x) == Row(primary)),
                Target.EnemyCol => enemies.Where(x => Depth(x) == Depth(primary)),
                _ => throw new ArgumentException(nameof(type))
            };
        }

        void Act(int root, FighterV1 actor)
        {
            Hook(PhaseV1.BeforeAction, root, new PotentialContextV1 { Actor = actor, Target = actor });
            var before = new ValuesV1(actor);
            bool super = actor.Qi >= 100;
            var skill = super ? actor.Entry.Super : actor.Entry.Normal;
            var control = Ordered(actor.Active).FirstOrDefault(x => Control(x.Buff.Kind));
            var friend = control?.Buff.Kind == StatusV1.Confusion
                ? units.FirstOrDefault(x => x != actor && x.Side == actor.Side && x.Alive) : null;
            if (control != null && friend == null)
            {
                int skip = Emit(EventV1.Skip, root, actor, actor, before, control.Buff.Kind.ToString(),e:Info(control));
                if (--control.Buff.Turns == 0) Remove(skip,actor,control,"consumed");
                else Emit(EventV1.Status,skip,control.Source,actor,reason:"tick",e:Info(control));
                ExpireAction(skip,actor);
                return;
            }
            if (friend != null)
            {
                skill = actor.Entry.Normal;
                super = false;
            }
            skillId = skill.Id;
            int cast = Emit(EventV1.Action, root, actor, actor, before, friend != null ? "confusion" : super ? "super" : "normal",e:Info(control));
            if (friend != null) Remove(cast,actor,control,"consumed");
            if (super) Qi(cast,actor,actor,-100,"super");
            OnCast(cast,actor,skill);
            if (skill.Effects.Length != 0)
            {
                RunEffects(cast,actor,skill,super,friend);
                effectIndex = null;
            }
            else foreach (var target in friend == null ? Targets(actor,skill.Target).ToArray() : new[] { friend })
            {
                if (!actor.Alive || !target.Alive) continue;
                if (friend != null || actor.Side != target.Side && skill.PowerBp > 0)
                {
                    Strike(cast,actor,target,skill,super);
                    continue;
                }
                if (skill.PowerBp > 0)
                    Heal(cast,actor,target,Scale(StatValue(actor,actor.Entry.Panel[AttackIndex(actor,skill.Channel ?? Channel.Magic)]),skill.PowerBp));
                Support(cast,actor,target,skill);
            }
            if (actor.Alive)
            {
                AfterCast(cast,actor,skill);
                Hook(PhaseV1.CastEnd,cast,new PotentialContextV1 { Actor = actor, Super = super });
                if (!super) Qi(cast,actor,actor,50,"normal");
            }
            ExpireAction(cast,actor);
            Emit(EventV1.EndAction,cast,actor,actor,before);
        }

        static int AttackIndex(FighterV1 actor, Channel? channel) => channel switch
        {
            Channel.Super => 4, Channel.Magic => 2, Channel.Physical => 0,
            _ => actor.Entry.Job is 2 or 4 or 8 ? 2 : 0
        };

        bool Strike(int cast, FighterV1 a, FighterV1 t, SkillV1 skill, bool super, Effect effect = null)
        {
            var ar = a.Entry.Rates;
            var tr = t.Entry.Rates;
            var roll = new BattleEventV1
            {
                HitRoll = rng.NextInt(), CritRoll = rng.NextInt(), BlockRoll = rng.NextInt(),
                HitBp = Aim(a) - Evasion(t),
                CritBp = CriticalRate(a) - tr.AntiCritBP,
                BlockBp = BlockRate(t) - ar.BreakBP,
                ElementBp = rules.ElementMatrix[(int)a.Entry.Element][(int)t.Entry.Element]
            };
            int index = AttackIndex(a, effect?.Channel ?? skill.Channel ?? (super ? Channel.Super : (Channel?)null));
            var ctx = new PotentialContextV1 { Actor = a, Target = t, Super = super, PowerBp = effect?.Value ?? skill.PowerBp,
                Attack = Attribute(a,index), Defense = Attribute(t,index+1), ExtraDamage = skill.ExtraDamage,
                DamageBp = a.Entry.DamageBp + Sum(a,StatusV1.DamageUp) +
                    (t.Entry.Encounter == EncounterV1.Boss ? a.Entry.BossDamageBp : 0),
                ReductionBp = t.Entry.ReductionBp + Sum(t,StatusV1.Reduction) - Sum(t,StatusV1.Vulnerability) };
            bool alternate = ConfigureStrike(cast,a,t,skill,ctx,ref roll);
            roll.HitBp = Threshold(roll.HitBp);
            roll.CritBp = Threshold(roll.CritBp);
            roll.BlockBp = Threshold(roll.BlockBp);
            roll.Hit = roll.HitRoll < roll.HitBp;
            if (roll.Hit)
            {
                var immunity = Find(t, StatusV1.Immunity);
                if (immunity != null) ctx.ImmunitySource = immunity.Source.Id + "/" + immunity.Buff.Id;
                else Hook(PhaseV1.Immunity,cast,ctx);
                roll.ImmunitySource = ctx.ImmunitySource;
                if (ctx.ImmunitySource != null && ctx.BaseBuff != 0)
                {
                    roll.PotentialId = t.Entry.PotentialId;
                    roll.BuffId = ctx.BaseBuff;
                }
            }
            bool effective = roll.Hit && roll.ImmunitySource == null;
            ctx.DamageKind = EventV1.Segment;
            ctx.Critical = roll.Critical = effective && roll.CritRoll < roll.CritBp;
            ctx.Blocked = roll.Blocked = effective && roll.BlockRoll < roll.BlockBp;
            int hit = Emit(EventV1.Roll,cast,a,t,e:roll);
            if (!effective) return false;
            Hook(PhaseV1.Attack,hit,ctx);
            Hook(PhaseV1.Defense,hit,ctx);
            Hook(PhaseV1.FullHp,hit,ctx);
            Hook(PhaseV1.Damage,hit,ctx);
            long total = Calculate(rules,ctx.Attack,ctx.Defense,ctx.PowerBp,roll.ElementBp,
                roll.Critical,roll.Blocked,ctx.ReductionBp,ctx.DamageBp);
            bool execution = alternate && skill.Technique == Technique.Execute;
            if (execution) total = (long)t.Hp + t.Shield;
            long mitigated = 0;
            if ((roll.Blocked || ctx.ReductionBp > 0) && !execution)
            {
                long withoutMitigation = Calculate(rules,ctx.Attack,ctx.Defense,ctx.PowerBp,roll.ElementBp,
                    roll.Critical,false,Math.Min(0,ctx.ReductionBp),ctx.DamageBp);
                // Ignore overkill. Additional, reflect and dot damage bypass this calculation.
                mitigated = Math.Max(0, Math.Min((long)t.Hp + t.Shield, withoutMitigation) - total);
            }
            long remainder = total;
            for (int i = 0; i < skill.Weights.Length && t.Alive; i++)
            {
                long part = i == skill.Weights.Length - 1 ? remainder : Scale(total,skill.Weights[i]);
                remainder -= part;
                ctx.HpLoss += Hurt(EventV1.Segment,hit,a,t,part,i+1,
                    extra:new BattleEventV1 { Mitigated = i == 0 ? mitigated : 0 }, execution:execution);
            }
            if (t.Alive)
            {
                Hook(PhaseV1.Additional,hit,ctx);
                if (ctx.PotentialDamage > 0)
                    Hurt(EventV1.Extra,hit,a,t,ctx.PotentialDamage,
                        extra:new BattleEventV1 { PotentialId=a.Entry.PotentialId, BuffId=ctx.BaseBuff });
                if (t.Alive && ctx.ExtraDamage > 0) Hurt(EventV1.Extra,hit,a,t,ctx.ExtraDamage);
            }
            if (t.Alive) Qi(hit,a,t,roll.Blocked ? 35 : 25,roll.Blocked ? "block" : "hit");
            if (skill.Effects.Length == 0) Support(hit,a,t,skill);
            OnImpact(hit,a,t,skill,alternate,ctx.HpLoss);
            if (a.Alive) Hook(PhaseV1.Attacker,hit,ctx);
            if (!t.Alive) return true;
            Hook(PhaseV1.Defender,hit,ctx);
            var reflect = Find(t,StatusV1.Reflect);
            if (reflect != null && a.Alive && ctx.HpLoss > 0)
                Hurt(EventV1.Counter,hit,t,a,Scale(ctx.HpLoss,reflect.Buff.Value),buff:reflect);
            foreach (var counter in Ordered(t.Active).Where(x => x.Buff.Kind == StatusV1.Counter).ToArray())
                if (a.Alive) Hurt(EventV1.Counter,hit,t,a,counter.Buff.Value,buff:counter);
            return true;
        }
    }
}
