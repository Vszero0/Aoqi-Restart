using System;
using System.Collections.Generic;
using System.Linq;
using static Aoqi.Core.DamageCalculator;

namespace Aoqi.Core
{
    internal sealed class EffectResolver
    {
        private readonly BattleState state;
        private readonly RuleSet rules;
        private readonly BattleRng rng;
        private readonly RoundScheduler scheduler;
        private readonly Action<EventKind, object, string, string, string, int?> write;
        private readonly UnitState actor;
        private readonly string key;
        private int? index;

        internal EffectResolver(BattleState state, RuleSet rules, BattleRng rng, RoundScheduler scheduler,
            Action<EventKind, object, string, string, string, int?> write, UnitState actor, string key)
        {
            this.state = state;
            this.rules = rules;
            this.rng = rng;
            this.scheduler = scheduler;
            this.write = write;
            this.actor = actor;
            this.key = key;
        }

        private void Emit(EventKind kind, UnitState target = null, object payload = null) =>
            write(kind, payload, actor.Id, target?.Id, key, index);

        internal void Execute(Skill skill)
        {
            var locked = new Dictionary<Target, UnitState[]>();
            foreach (var effect in skill.Effects)
                if (!locked.ContainsKey(effect.Target))
                    locked.Add(effect.Target, TargetSelector.Select(state, actor, effect.Target, rng));
            if (key != "battleStart")
            {
                Emit(EventKind.ActionStarted, null, new Cast(actor.StatusVersion, skill,
                    skill.Effects.Select(effect => locked[effect.Target])));
                if (key == "super") Qi(actor, -rules.MaxQi, ChangeReason.Super);
            }

            var hits = new HashSet<UnitState>();
            for (int position = 0; position < skill.Effects.Count; position++)
            {
                index = position;
                var effect = skill.Effects[position];
                var targets = locked[effect.Target];
                var current = effect.Type == Primitive.Damage ? new HashSet<UnitState>() : null;
                if (targets.Length == 0) Emit(EventKind.EffectSkipped, null, SkipReason.NoTarget);
                foreach (var target in targets)
                {
                    if (target.Alive == (effect.Type == Primitive.Revive))
                        Emit(EventKind.EffectSkipped, target, SkipReason.Ineligible);
                    else if (effect.Condition == Condition.OnHit &&
                        !(target.Side == actor.Side ? hits.Count > 0 : hits.Contains(target)))
                        Emit(EventKind.EffectSkipped, target, SkipReason.ConditionFailed);
                    else if (current != null)
                    {
                        if (DealDamage(effect, target)) current.Add(target);
                    }
                    else Apply(effect, target);
                }
                if (current != null) hits = current;
            }
            index = null;
            if (key == "battleStart") return;
            if (key == "normal") Qi(actor, rules.NormalQi, ChangeReason.Normal);
            Tick();
            Emit(EventKind.ActionEnded);
        }

        private void Qi(UnitState target, int amount, ChangeReason reason)
        {
            int before = target.Qi;
            target.Qi = (int)Math.Min(rules.MaxQi, Math.Max(0, (long)before + amount));
            if (before != target.Qi) Emit(EventKind.QiChanged, target, new Change(before, target.Qi, reason));
        }

        private void Shield(UnitState target, int after, ChangeReason reason)
        {
            if (after == target.Shield) return;
            var change = new Change(target.Shield, after, reason);
            target.Shield = after;
            Emit(EventKind.ShieldChanged, target, change);
        }

        private bool DealDamage(Effect effect, UnitState target)
        {
            var roll = new HitRoll(rng, actor, target);
            Emit(EventKind.HitRolled, target, roll);
            if (!roll.Hit) return false;
            var (attack, defense) = effect.Channel switch
            {
                Channel.Physical => (Stat.PAtk, Stat.PDef),
                Channel.Magic => (Stat.MAtk, Stat.MDef),
                Channel.Super => (Stat.SAtk, Stat.SDef),
                _ => throw new ArgumentException(nameof(effect))
            };
            int element = rules.ElementMatrix[(int)actor.Template.Element][(int)target.Template.Element];
            long raw = Calculate(rules, actor.Get(attack), target.Get(defense), effect.Value, element,
                roll.Critical, roll.Blocked, target.Get(Stat.DamageReduce));
            int absorbed = (int)Math.Min(raw, target.Shield);
            Shield(target, target.Shield - absorbed, ChangeReason.Absorption);
            int before = target.Hp;
            target.Hp -= (int)Math.Min(before, raw - absorbed);
            Emit(EventKind.DamageResolved, target, new Damage(raw, absorbed, before, target.Hp));
            if (target.Alive)
            {
                Qi(target, roll.Blocked ? rules.BlockQi : rules.HitQi, roll.Blocked ? ChangeReason.Block : ChangeReason.Hit);
                return true;
            }
            var death = new Death(target);
            target.Qi = target.Shield = 0;
            target.Effects.Clear();
            target.StatusVersion++;
            scheduler.Invalidate(target);
            Emit(EventKind.Died, target, death);
            Qi(actor, rules.KillQi, ChangeReason.Kill);
            return false;
        }

        private void Apply(Effect effect, UnitState target)
        {
            switch (effect.Type)
            {
                case Primitive.Heal:
                    long amount = Scale(Scale(actor.Get(effect.Stat), effect.Value), rules.Roles[actor.Template.Role].Healing);
                    int before = target.Hp;
                    target.Hp += (int)Math.Min(target.MaxHp - before, amount);
                    if (target.Hp != before) Emit(EventKind.HealResolved, target, new Change(before, target.Hp, ChangeReason.Heal));
                    break;
                case Primitive.ModifyQi:
                    Qi(target, effect.Value, ChangeReason.ModifyQi);
                    break;
                case Primitive.Shield:
                    Shield(target, Math.Max(target.Shield, Math.Max(1, checked((int)Scale(target.MaxHp, effect.Value)))), ChangeReason.Shield);
                    break;
                case Primitive.Revive:
                    target.Hp = Math.Max(1, checked((int)Scale(target.MaxHp, effect.Value)));
                    target.Qi = 0;
                    Emit(EventKind.Revived, target, new Change(0, target.Hp, ChangeReason.Revive));
                    break;
                case Primitive.AddBuff:
                case Primitive.Taunt:
                    Status? old = target.Effects.TryGetValue(effect.Stat, out var previous) ? previous : (Status?)null;
                    var status = new Status(effect.Stat, effect.Type == Primitive.Taunt ? 1 : effect.Value, effect.Turns, state.Action);
                    target.Effects[effect.Stat] = status;
                    target.StatusVersion++;
                    Emit(EventKind.StatusSet, target, new StatusChange(old, status));
                    break;
                default: throw new ArgumentException(nameof(effect));
            }
        }

        private void Tick()
        {
            foreach (var old in actor.Effects.Values.ToArray())
            {
                if (old.AppliedAction == state.Action) continue;
                actor.StatusVersion++;
                if (old.Turns == 1)
                {
                    actor.Effects.Remove(old.Key);
                    Emit(EventKind.StatusExpired, actor, new StatusChange(old, null));
                }
                else
                {
                    var next = new Status(old.Key, old.Value, old.Turns - 1, old.AppliedAction);
                    actor.Effects[old.Key] = next;
                    Emit(EventKind.StatusTicked, actor, new StatusChange(old, next));
                }
            }
        }
    }
}
