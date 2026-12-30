using System;
using System.Linq;
using System.Collections.Generic;
using static Aoqi.Core.DamageCalculator;

namespace Aoqi.Core
{
    public sealed partial class BattleEngineV1
    {
        const int Persistent = 99;
        static bool EnemyTarget(Target t) => t is Target.Enemy or Target.EnemyRandom or Target.EnemyBehind
            or Target.EnemyCol or Target.EnemyRow or Target.EnemyAll;
        static bool Boss(FighterV1 unit) => unit.Entry.Encounter == EncounterV1.Boss;

        static bool Spend(FighterV1 owner, object key, int limit)
        {
            if (limit <= 0) return true;
            owner.Uses.TryGetValue(key,out int used);
            if (used >= limit) return false;
            owner.Uses[key] = used + 1;
            return true;
        }

        static int Modifier(FighterV1 u, Stat stat) => u.Active.Where(x => x.Buff.Kind == StatusV1.Modifier &&
            x.Buff.Attribute == stat).Sum(x => checked(x.Buff.Value * x.Buff.Stacks));

        static int Aim(FighterV1 u) => 9500 + u.Entry.Rates.HitBP + Modifier(u,Stat.Hit) - Math.Min(8000,Sum(u,StatusV1.Blind));
        static int Evasion(FighterV1 u) => u.Entry.Rates.DodgeBP + Modifier(u,Stat.Dodge) - Math.Min(8000,Sum(u,StatusV1.DodgeDown));
        static int CriticalRate(FighterV1 u) => 500 + u.Entry.Rates.CritBP + Modifier(u,Stat.Crit);
        static int BlockRate(FighterV1 u) => u.Entry.Rates.BlockBP + Modifier(u,Stat.Block);

        // Independent of the current opponent. Clamp only the combined roll against that opponent.
        static Snapshot<int> LivePanel(FighterV1 u) => BattleV1Compat.Panel(u.MaxHp,
            Attribute(u,0),Attribute(u,2),Attribute(u,1),Attribute(u,3),Attribute(u,4),Attribute(u,5),
            u.Speed,Aim(u),Evasion(u),CriticalRate(u),BlockRate(u));

        static int Attribute(FighterV1 u, int index)
        {
            var stat = index switch
            {
                0 => Stat.PAtk, 1 => Stat.PDef, 2 => Stat.MAtk, 3 => Stat.MDef, 4 => Stat.SAtk,
                5 => Stat.SDef, _ => throw new ArgumentOutOfRangeException(nameof(index))
            };
            int flat = Modifier(u, Stat.PAtkFlat + index);
            int percent = Modifier(u,stat);
            // A verdict explicitly sets the attribute to zero, even when other bonuses exist.
            if (u.Active.Any(x=>x.Buff.Attribute==stat && x.Buff.Value==-10000)) return 0;
            long value = Scale(StatValue(u,u.Entry.Panel[index]),Math.Max(0,10000 + percent)) + flat;
            return (int)Math.Clamp(value,0,int.MaxValue);
        }

        void Modify(int parent, FighterV1 a, FighterV1 t, Stat stat, int value, int turns, string family)
        {
            if (value == 0 || !t.Alive) return;
            var kind = stat switch
            {
                Stat.DamageReduce => StatusV1.Reduction, Stat.DamageUp => StatusV1.DamageUp,
                Stat.Vulnerability => StatusV1.Vulnerability, _ => StatusV1.Modifier
            };
            Apply(parent,a,t,new BuffV1 { Kind=kind, Attribute=stat, Value=value, Turns=turns, Family=family });
        }

        void Accumulate(int parent, FighterV1 a, FighterV1 t, Stat key, int delta, string family, int cap = int.MaxValue)
        {
            if (delta == 0) return;
            var previous = t.Active.FirstOrDefault(x => x.Source == a && x.Buff.Family == family && x.Buff.Attribute == key);
            int value = (int)Math.Clamp((long)(previous?.Buff.Value ?? 0)+delta,-cap,cap);
            if (previous?.Buff.Value != value) Modify(parent,a,t,key,value,Persistent,family);
        }

        void Shield(int parent, FighterV1 a, FighterV1 t, int value)
        {
            var before = new ValuesV1(t);
            t.Shield = checked(t.Shield + value);
            Emit(EventV1.Shield,parent,a,t,before);
        }

        void RunEffects(int cast, FighterV1 actor, SkillV1 skill, bool super, FighterV1 friend)
        {
            // Lock all selectors before the first effect. Neither death nor healing may retarget a later effect.
            var targets = new Dictionary<Target,FighterV1[]>();
            foreach (var fx in skill.Effects)
                if (!targets.ContainsKey(fx.Target))
                    targets.Add(fx.Target,friend != null && EnemyTarget(fx.Target)
                        ? new[] { friend } : Targets(actor,fx.Target).ToArray());
            var actionEvent = events[cast-1];
            actionEvent.TargetsByEffect = new Snapshot<Snapshot<string>>(skill.Effects.Select(fx =>
                new Snapshot<string>(targets[fx.Target].Select(t => t.Id))));
            events[cast-1] = actionEvent;
            var hits = new HashSet<FighterV1>();
            for (int i = 0; i < skill.Effects.Length; i++)
            {
                effectIndex = i;
                var fx = skill.Effects[i];
                foreach (var target in targets[fx.Target])
                {
                    if (!actor.Alive) return;
                    if (target.Alive == (fx.Type == Primitive.Revive)) continue;
                    if (fx.Condition == Condition.TargetIsBoss && !Boss(target)) continue;
                    if (fx.Condition == Condition.OnHit && !(EnemyTarget(fx.Target) ? hits.Contains(target) : hits.Count != 0)) continue;
                    if (!Spend(actor,fx,fx.MaxTriggers)) continue;
                    switch (fx.Type)
                    {
                        case Primitive.Damage:
                            if (Strike(cast,actor,target,skill,super,fx)) hits.Add(target);
                            break;
                        case Primitive.Heal:
                            int index = fx.Stat == Stat.SAtk ? 4 : 2;
                            long amount = Scale(Attribute(actor,index),fx.Value);
                            if (skill.Technique == Technique.HealStars && target.Entry.StarSpirit) amount *= 2;
                            Heal(cast,actor,target,amount);
                            break;
                        case Primitive.Revive:
                            var before = new ValuesV1(target);
                            target.Hp = Math.Max(1,(int)Scale(target.MaxHp,fx.Value));
                            target.Qi = 0;
                            Emit(EventV1.Revive,cast,actor,target,before,"skill");
                            break;
                        case Primitive.Shield:
                            Shield(cast,actor,target,Math.Max(1,(int)Scale(target.MaxHp,fx.Value)));
                            break;
                        case Primitive.ModifyQi: Qi(cast,actor,target,fx.Value,"skill"); break;
                        case Primitive.AddBuff:
                            Modify(cast,actor,target,fx.Stat,fx.Value,fx.Turns,skill.Id);
                            break;
                        case Primitive.Taunt:
                            Apply(cast,actor,target,new BuffV1 { Kind=StatusV1.Taunt, Value=1, Turns=fx.Turns, Family=skill.Id });
                            break;
                        case Primitive.InflictStatus:
                            Inflict(cast,actor,target,fx,skill.Id);
                            break;
                        case Primitive.Dispel:
                            foreach (var item in Ordered(target.Active).Where(x =>
                                x.Buff.Dispellable && Harmful(x.Buff) == (fx.Value < 0)).ToArray())
                                Remove(cast,target,item,"dispel");
                            break;
                        default: throw new InvalidOperationException("Passive primitive in active skill: "+fx.Type);
                    }
                }
            }
        }

        void Inflict(int parent, FighterV1 actor, FighterV1 t, Effect fx, string family)
        {
            if (StatusMeta.IsDoT(fx.Stat))
            {
                Apply(parent,actor,t,new BuffV1 { Kind=StatusV1.Dot, Attribute=fx.Stat, Family=family,
                    Value=Math.Max(1,(int)Scale(t.MaxHp,fx.Value)), Turns=fx.Turns });
                return;
            }
            var kind = fx.Stat switch
            {
                Stat.Stun => StatusV1.Stun, Stat.Frozen => StatusV1.Freeze, Stat.Sleep => StatusV1.Sleep, Stat.Immune => StatusV1.Immunity,
                _ => StatusV1.Modifier
            };
            if (kind == StatusV1.Modifier) Modify(parent,actor,t,fx.Stat,fx.Value,fx.Turns,family);
            else Apply(parent,actor,t,new BuffV1 { Kind=kind, Attribute=fx.Stat, Value=fx.Value, Turns=fx.Turns, Family=family });
        }
    }
}
