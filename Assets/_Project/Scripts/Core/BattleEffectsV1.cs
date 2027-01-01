using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Core
{
    public sealed partial class BattleEngineV1
    {
        IEnumerable<ActiveV1> Ordered(IEnumerable<ActiveV1> effects) => effects
            .OrderBy(x => x.Buff.Priority).ThenBy(x => x.Source.Side == first ? 0 : 1)
            .ThenBy(x => x.Source.Cell).ThenBy(x => x.Buff.Id).ThenBy(x => x.Sequence);
        ActiveV1 Find(FighterV1 t, StatusV1 kind) => Ordered(t.Active).FirstOrDefault(x => x.Buff.Kind == kind);
        static int Sum(FighterV1 t, StatusV1 kind) => t.Active.Where(x => x.Buff.Kind == kind)
            .Sum(x => checked(x.Buff.Stacks * x.Buff.Value));

        static BattleEventV1 Info(ActiveV1 x) => x == null ? default : new BattleEventV1
        {
            Attribute = x.Buff.Attribute, Status = x.Buff.Kind, BuffId = x.Buff.Id, Stacks = x.Buff.Stacks, Turns = x.Buff.Turns,
            PotentialId = x.Buff.PotentialId, AppliedSeq = x.Sequence, Value = x.Buff.Value, Priority = x.Buff.Priority
        };

        static bool Control(StatusV1 k) => k is StatusV1.Stun or StatusV1.Sleep or StatusV1.Freeze
            or StatusV1.Confusion or StatusV1.Paralysis or StatusV1.RoastFish;
        static bool Negative(StatusV1 k) => Control(k) || k is StatusV1.Dot or StatusV1.Vulnerability
            or StatusV1.StatsDown or StatusV1.Blind or StatusV1.DodgeDown;
        static bool Harmful(BuffV1 b) => Negative(b.Kind) || (b.Kind is StatusV1.Modifier or StatusV1.Reduction) && b.Value < 0;
        static bool ActionDuration(BuffV1 b) => b.PotentialId > 0 && b.Kind is StatusV1.StatsUp
            or StatusV1.StatsDown or StatusV1.Blind or StatusV1.DodgeDown or StatusV1.Vulnerability;

        static int StatValue(FighterV1 unit, int value) => checked((int)DamageCalculator.Scale(value,
            10000 + Sum(unit,StatusV1.StatsUp) - Math.Min(8000,Sum(unit,StatusV1.StatsDown))));

        void UpdateSpeed(int parent, FighterV1 target, ActiveV1 item)
        {
            if (item.Buff.Kind is not (StatusV1.StatsUp or StatusV1.StatsDown)) return;
            target.Speed = StatValue(target,target.BaseSpeed);
            Emit(EventV1.Speed,parent,item.Source,target,amount:target.Speed,e:Info(item));
        }

        void ExpireAction(int parent, FighterV1 actor)
        {
            foreach (var item in Ordered(actor.Active).Where(x => ActionDuration(x.Buff) && x.AppliedAction < action).ToArray())
                Remove(parent,actor,item,"expired");
        }

        void Apply(int parent, FighterV1 source, FighterV1 target, BuffV1 buff)
        {
            if (!target.Alive) return;
            if (buff.Turns < 1 || buff.Stacks < 1) throw new ArgumentException(nameof(buff));
            foreach (var old in Ordered(target.Active).Where(x =>
                Control(buff.Kind) && Control(x.Buff.Kind) ||
                buff.Family != null && x.Source == source && x.Buff.Family == buff.Family &&
                    x.Buff.Kind == buff.Kind && x.Buff.Attribute == buff.Attribute ||
                buff.PotentialId > 0 && x.Buff.PotentialId == buff.PotentialId && x.Buff.Kind == buff.Kind).ToArray())
            {
                if (buff.Family == null && old.Buff.Kind == buff.Kind && old.Buff.Value > buff.Value)
                {
                    source = old.Source;
                    int duration = buff.Turns;
                    buff = old.Buff.Copy();
                    buff.Turns = duration;
                }
                Remove(parent,target,old,"refresh");
            }
            var item = new ActiveV1 { AppliedAction = action, Source = source ?? target, Buff = buff.Copy(), Sequence = events.Count+1 };
            target.Active.Add(item);
            UpdateSpeed(Emit(EventV1.Status,parent,item.Source,target,reason:"apply",e:Info(item)),target,item);
        }

        void Remove(int parent, FighterV1 target, ActiveV1 item, string why)
        {
            target.Active.Remove(item);
            UpdateSpeed(Emit(EventV1.Status,parent,item.Source,target,reason:why,e:Info(item)),target,item);
        }

        void Support(int parent, FighterV1 a, FighterV1 t, SkillV1 skill)
        {
            if (!t.Alive) return;
            if (skill.Shield > 0)
            {
                Shield(parent,a,t,skill.Shield);
            }
            foreach (var buff in skill.Apply.OrderBy(x => x.Priority).ThenBy(x => x.Id)) Apply(parent,a,t,buff);
        }

        void Qi(int parent, FighterV1 a, FighterV1 t, int amount, string why, int potential = 0, int baseBuff = 0)
        {
            var before = new ValuesV1(t);
            t.Qi = (int)Math.Clamp((long)t.Qi + amount,0,100);
            Emit(EventV1.Qi,parent,a,t,before,why,e:new BattleEventV1 { PotentialId = potential, BuffId = baseBuff });
        }

        void Heal(int parent, FighterV1 a, FighterV1 t, long amount, ActiveV1 buff = null, int potential = 0, int baseBuff = 0,
            Technique technique = Technique.None)
        {
            if (!t.Alive || amount <= 0) return;
            var before = new ValuesV1(t);
            t.Hp = (int)Math.Min(t.MaxHp,t.Hp + amount);
            var meta = Info(buff);
            if (buff == null) { meta.PotentialId = potential; meta.BuffId = baseBuff; }
            if (t.Hp > before.Hp) meta.TriggeredTechnique = technique;
            Emit(EventV1.Heal,parent,a,t,before,amount:amount,e:meta);
        }

        // Secondary damage enters here directly, never through Strike.
        int Hurt(EventV1 kind, int parent, FighterV1 a, FighterV1 t, long amount, int segment = 0,
            ActiveV1 buff = null, BattleEventV1 extra = default, bool execution = false)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            // Limit each damage packet, not the whole cast or the victim's remaining HP.
            var meta = buff == null ? extra : Info(buff);
            if (!execution && t.Entry.Normal.Technique == Technique.UndyingStar && amount >= t.MaxHp)
            {
                amount = t.MaxHp - 1L;
                meta.TriggeredTechnique = Technique.UndyingStar;
            }
            var before = new ValuesV1(t);
            int absorbed = (int)Math.Min(amount,t.Shield);
            t.Shield -= absorbed;
            int loss = (int)Math.Min(amount-absorbed,t.Hp);
            t.Hp -= loss;
            meta.Segment = segment;
            int damage = Emit(kind,parent,a,t,before,amount:amount,e:meta);
            if (loss > 0 && kind != EventV1.Dot)
                foreach (var sleep in t.Active.Where(x => x.Buff.Kind == StatusV1.Sleep).ToArray())
                    Remove(damage,t,sleep,"wake");
            if (t.Alive)
            {
                if (loss > 0 && Find(t,StatusV1.Bloodline) != null)
                    Accumulate(damage,t,t,Stat.PAtkFlat,loss,"bloodline");
                return loss;
            }

            var lethal = new PotentialContextV1 { Actor = a, Target = t, HpLoss = loss, DamageKind = kind };
            var guard = Find(t,StatusV1.DeathGuard);
            if (guard == null) Hook(PhaseV1.Lethal,damage,lethal);
            var revive = guard == null && lethal.RestoreHp <= 0 ? Find(t,StatusV1.Revive) : null;
            var used = guard ?? revive;
            var zero = new ValuesV1(t);
            if (used != null || lethal.RestoreHp > 0)
            {
                t.Hp = Math.Clamp(used?.Buff.Value ?? lethal.RestoreHp,1,t.MaxHp);
                var info = Info(used);
                if (used == null) { info.PotentialId = t.Entry.PotentialId; info.BuffId = lethal.BaseBuff; }
                bool resurrection = revive != null || used == null && lethal.BaseBuff != 0;
                if (resurrection) t.Qi = 0;
                int id = Emit(resurrection ? EventV1.Revive : EventV1.Intercept,damage,used?.Source ?? t,t,
                    zero,used == null ? "potential" : "skill",e:info);
                if (used != null) Remove(id,t,used,"consumed");
                if (used?.Buff.Family == "lastStand") Modify(id,t,t,Stat.PAtk,10000,Persistent,"battleSoul");
                if (resurrection)
                    foreach (var item in Ordered(t.Active).Where(x => Harmful(x.Buff)).ToArray())
                        Remove(id,t,item,"revive");
                return loss;
            }
            spent.Add(t);
            t.Qi = t.Shield = 0;
            int death = Emit(EventV1.Death,damage,a,t,zero);
            foreach (var item in Ordered(t.Active).ToArray()) Remove(death,t,item,"death");
            return loss;
        }

        void Tick(int root)
        {
            var owners = units.SelectMany(t => t.Active.Select(x => (target:t,item:x))).ToArray();
            var targets = owners.ToDictionary(x => x.item,x => x.target);
            var ordered = Ordered(owners.Select(x => x.item)).ToArray();
            foreach (var kind in new[] { StatusV1.Dot, StatusV1.Regen })
                foreach (var item in ordered.Where(x => x.Buff.Kind == kind))
                {
                    var t = targets[item];
                    if (!t.Alive || !t.Active.Contains(item)) continue;
                    int n = checked(item.Buff.Value * item.Buff.Stacks);
                    if (kind == StatusV1.Dot) Hurt(EventV1.Dot,root,item.Source,t,n,buff:item);
                    else Heal(root,item.Source,t,n,item);
                }
            foreach (var item in ordered)
            {
                var t = targets[item];
                if (item.Buff.Turns == Persistent || Control(item.Buff.Kind) || ActionDuration(item.Buff) || !t.Active.Contains(item)) continue;
                if (--item.Buff.Turns == 0) Remove(root,t,item,"expired");
                else Emit(EventV1.Status,root,item.Source,t,reason:"tick",e:Info(item));
            }
            Hook(PhaseV1.RoundEnd,root,new PotentialContextV1());
        }
    }
}
