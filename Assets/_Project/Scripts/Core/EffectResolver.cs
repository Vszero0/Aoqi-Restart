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
        private readonly List<UnitState> blocked = new List<UnitState>();
        private readonly bool isReaction;
        private int? index;

        internal EffectResolver(BattleState state, RuleSet rules, BattleRng rng, RoundScheduler scheduler,
            Action<EventKind, object, string, string, string, int?> write, UnitState actor, string key, bool isReaction = false)
        {
            this.state = state;
            this.rules = rules;
            this.rng = rng;
            this.scheduler = scheduler;
            this.write = write;
            this.actor = actor;
            this.key = key;
            this.isReaction = isReaction;
        }

        private void Emit(EventKind kind, UnitState target = null, object payload = null) =>
            write(kind, payload, actor.Id, target?.Id, key, index);

        internal void Trigger(UnitState owner, PassiveHook hook)
        {
            foreach (var passive in owner.Template.Passives)
            {
                if (passive.Hook != hook) continue;
                owner.PassiveTriggers.TryGetValue(passive, out int used);
                if (passive.MaxTriggers > 0 && used >= passive.MaxTriggers) continue;
                bool counter = passive.Skill.Effects.Any(e => e.Type == Primitive.Counter);
                if (counter && !actor.Alive) continue;
                owner.PassiveTriggers[passive] = used + 1;
                string skillKey = counter ? "counter" : hook == PassiveHook.BattleStart ? "battleStart" : "passive";
                var resolver = new EffectResolver(state, rules, rng, scheduler, write, owner, skillKey, true);
                if (hook != PassiveHook.BattleStart)
                    resolver.Emit(EventKind.PassiveTriggered, owner, new PassiveActivation(hook, passive.Name));
                if (hook == PassiveHook.OnLethal && !resolver.PreventDeath(passive.Skill)) continue;
                resolver.Execute(passive.Skill, counter ? actor : null);
                if (hook == PassiveHook.OnLethal) break;
            }
        }

        // Restore HP before locking targets so companion effects can select the survivor.
        private bool PreventDeath(Skill skill)
        {
            for (int i = 0; i < skill.Effects.Count; i++)
            {
                var effect = skill.Effects[i];
                if (effect.Type != Primitive.SurviveLethal) continue;
                index = i;
                if (!TryTrigger(effect))
                {
                    Emit(EventKind.EffectSkipped, actor, SkipReason.ConditionFailed);
                    return false;
                }
                actor.Hp = Math.Max(1, (int)Scale(actor.MaxHp, effect.Value));
                Emit(EventKind.LethalPrevented, actor, actor.Hp);
                index = null;
                return true;
            }
            return false;
        }

        // One use per eligible target, before any hit rolls. Counts survive death and revival.
        private bool TryTrigger(Effect effect)
        {
            if (effect.MaxTriggers == 0) return true;
            actor.EffectTriggers.TryGetValue(effect, out int used);
            if (used >= effect.MaxTriggers) return false;
            actor.EffectTriggers[effect] = used + 1;
            return true;
        }

        internal bool BeginTurn()
        {
            foreach (var dot in actor.Effects.Values.Where(s => StatusMeta.IsDoT(s.Key)).ToArray())
            {
                int before = actor.Hp;
                LoseHp(actor, Math.Max(1, (int)Scale(actor.MaxHp, dot.Value)));
                Emit(EventKind.DotDamageResolved, actor, new DotDamage(dot.Key, before, actor.Hp));
                if (actor.Alive) continue;
                Die(actor);
                return false;
            }
            Stat control = actor.Effects.ContainsKey(Stat.Stun) ? Stat.Stun : Stat.Sleep;
            if (!actor.Effects.ContainsKey(control)) return true;
            Emit(EventKind.ActionSkipped, actor, control);
            Tick();
            return false;
        }

        internal void Execute(Skill skill, UnitState attacker = null)
        {
            var locked = new Dictionary<Target, UnitState[]>();
            if (attacker != null) locked.Add(Target.Enemy, new[] { attacker });
            foreach (var effect in skill.Effects)
                if (!locked.ContainsKey(effect.Target))
                    locked.Add(effect.Target, TargetSelector.Select(state, actor, effect.Target, rng));
            bool turn = key is "normal" or "super";
            if (turn || attacker != null)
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
                if (effect.Type == Primitive.SurviveLethal) continue;
                var targets = locked[effect.Target];
                var current = effect.Type is Primitive.Damage or Primitive.Counter ? new HashSet<UnitState>() : null;
                if (targets.Length == 0) Emit(EventKind.EffectSkipped, null, SkipReason.NoTarget);
                foreach (var target in targets)
                {
                    if (target.Alive == (effect.Type == Primitive.Revive))
                        Emit(EventKind.EffectSkipped, target, SkipReason.Ineligible);
                    else if ((effect.Condition == Condition.TargetIsBoss && !target.IsBossEncounter) ||
                        (effect.Condition == Condition.OnHit && !(target.Side == actor.Side ? hits.Count > 0 : hits.Contains(target))) ||
                        !TryTrigger(effect))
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
            if (key == "normal") Qi(actor, rules.NormalQi, ChangeReason.Normal);
            if (turn) Tick();
            if (turn || attacker != null) Emit(EventKind.ActionEnded);
            foreach (var defender in blocked)
                if (defender.Alive) Trigger(defender, PassiveHook.OnBlock);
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
            LoseHp(target, raw - absorbed);
            var damage = new Damage(raw, absorbed, before, target.Hp, element);
            Emit(EventKind.DamageResolved, target, damage);
            if (damage.Loss > 0 && target.Effects.TryGetValue(Stat.Sleep, out var sleep))
                Remove(target, sleep, EventKind.StatusExpired);
            if (target.Alive)
            {
                Qi(target, roll.Blocked ? rules.BlockQi : rules.HitQi, roll.Blocked ? ChangeReason.Block : ChangeReason.Hit);
                if (!isReaction)
                {
                    if (roll.Blocked && !blocked.Contains(target)) blocked.Add(target);
                    Trigger(target, PassiveHook.OnDamaged);
                }
                return true;
            }
            Die(target);
            Qi(actor, rules.KillQi, ChangeReason.Kill);
            if (!isReaction && actor.Alive) Trigger(actor, PassiveHook.OnKill);
            return false;
        }

        private void LoseHp(UnitState target, long amount)
        {
            target.Hp -= (int)Math.Min(target.Hp, amount);
            if (!target.Alive) Trigger(target, PassiveHook.OnLethal);
        }

        private void Die(UnitState target)
        {
            var death = new Death(target);
            target.Qi = target.Shield = 0;
            target.Effects.Clear();
            target.StatusVersion++;
            scheduler.Invalidate(target);
            Emit(EventKind.Died, target, death);
        }

        private void Remove(UnitState target, Status status, EventKind kind)
        {
            target.Effects.Remove(status.Key);
            target.StatusVersion++;
            Emit(kind, target, kind == EventKind.StatusDispelled ? status : new StatusChange(status, null));
        }

        private void Apply(Effect effect, UnitState target)
        {
            bool strip = effect.Type == Primitive.Dispel && effect.Value == 1;
            if ((strip || (effect.Type == Primitive.InflictStatus && StatusMeta.IsNegative(effect.Stat, effect.Value))) &&
                target.Effects.ContainsKey(Stat.Immune))
            {
                Emit(EventKind.StatusBlocked, target, strip ? Stat.Immune : effect.Stat);
                return;
            }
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
                case Primitive.Dispel:
                    foreach (var entry in target.Effects.Values.ToArray())
                        if (strip ? StatusMeta.IsPositiveBuff(entry.Key, entry.Value) : StatusMeta.IsNegative(entry.Key, entry.Value))
                            Remove(target, entry, EventKind.StatusDispelled);
                    break;
                case Primitive.InflictStatus:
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
                if (old.Turns == 1) Remove(actor, old, EventKind.StatusExpired);
                else
                {
                    actor.StatusVersion++;
                    var next = new Status(old.Key, old.Value, old.Turns - 1, old.AppliedAction);
                    actor.Effects[old.Key] = next;
                    Emit(EventKind.StatusTicked, actor, new StatusChange(old, next));
                }
            }
        }
    }
}
