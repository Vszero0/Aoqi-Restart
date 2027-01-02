using System;
using System.Linq;
using static Aoqi.Core.DamageCalculator;

namespace Aoqi.Core
{
    public sealed partial class BattleEngineV1
    {
        bool Chance(int bp) => bp >= 10000 || bp > 0 && rng.NextInt() < bp;

        void StartRoundSkills(int parent, FighterV1 u)
        {
            var rule = u.Entry.Normal.Technique;
            string family = rule.ToString();
            void Gain(Stat stat, int delta, int cap) => Accumulate(parent,u,u,stat,delta,family,cap);
            switch (rule)
            {
                case Technique.Insight:
                    Gain(Stat.MAtk,1000,3000);
                    Gain(Stat.Hit,1000,3000);
                    break;
                case Technique.Feast:
                {
                    int count = Sum(u,StatusV1.Drumstick);
                    if (count == 4) break;
                    Apply(parent,u,u,new BuffV1 { Kind=StatusV1.Drumstick, Family=family,
                        Turns=Persistent, Value=count+1, Dispellable=false });
                    int lv = Math.Clamp(u.Entry.Level, 1, 100);
                    int baseStep = u.Entry.Normal.Parameter > 0 ? u.Entry.Normal.Parameter : 2000;
                    int step = Math.Max(1, baseStep * lv / 100);
                    int cap = Math.Max(step, baseStep * 5 / 2 * lv / 100);
                    Gain(Stat.PDefFlat,step,cap);
                    Gain(Stat.MDefFlat,step,cap);
                    break;
                }
                case Technique.PowerPill:
                {
                    int pills = Sum(u,StatusV1.PowerPill);
                    if (pills == 4) break;
                    Apply(parent,u,u,new BuffV1 { Kind=StatusV1.PowerPill, Family=family,
                        Turns=Persistent, Value=pills+1, Dispellable=false });
                    int lv = Math.Clamp(u.Entry.Level, 1, 100);
                    int baseStep = u.Entry.Normal.Parameter > 0 ? u.Entry.Normal.Parameter : 2000;
                    int step = Math.Max(1, baseStep * lv / 100);
                    int cap = Math.Max(step, baseStep * 5 / 2 * lv / 100);
                    Gain(Stat.PAtkFlat,step,cap);
                    Gain(Stat.SAtkFlat,step,cap);
                    break;
                }
                case Technique.Escalate:
                    Gain(Stat.PAtk,1000,3000);
                    Gain(Stat.Crit,1000,3000);
                    break;
                case Technique.BossEvasionDown:
                    foreach (var enemy in units.Where(t => t.Alive && t.Side != u.Side && Boss(t)))
                        Accumulate(parent,u,enemy,Stat.Dodge,-3000,family,8000);
                    break;
            }
        }

        void OnCast(int cast, FighterV1 a, SkillV1 skill)
        {
            void Gain(Stat stat, int value) => Modify(cast,a,a,stat,value,2,skill.Id);
            switch (skill.Technique)
            {
                case Technique.HuntClaws:
                    int claws = units.Count(t => t.Alive && t.Side != a.Side && t.Entry.Job == 1);
                    Modify(cast,a,a,Stat.PAtk,1000*claws,1,skill.Id);
                    break;
                case Technique.Archer:
                    if (units.Count(t => t.Alive && t.Side == a.Side && t.Entry.Job == 3) > 1)
                        Modify(cast,a,a,Stat.Crit,3000,1,skill.Id);
                    break;
                case Technique.Awaken:
                    if (Find(a,StatusV1.Awaken) == null &&
                        (units.Count(t => t.Alive && t.Side == a.Side && t.Entry.Normal.Technique == Technique.Awaken) >= 2 ||
                         Chance(4000)))
                        Apply(cast,a,a,new BuffV1 { Kind=StatusV1.Awaken, Value=1, Turns=Persistent, Family=skill.Id });
                    break;
                case Technique.AwakenedGuard:
                    if (Find(a,StatusV1.Awaken) == null) break;
                    Gain(Stat.DamageReduce,6000);
                    Gain(Stat.PAtk,6000);
                    Gain(Stat.SAtk,4000);
                    break;
                case Technique.Judgement:
                    Gain(Chance(5000) ? Stat.MAtk : Stat.Crit,4000);
                    break;
                case Technique.Rage:
                case Technique.Curse:
                    Gain(Stat.PAtk,3000);
                    break;
                case Technique.NightBlade:
                    if (Chance(7000)) Gain(Stat.PAtk,4000);
                    break;
            }
        }

        // The returned branch is used after a successful hit. Roll only once for mutually
        // exclusive outcomes (e.g. a critical strike OR reduced damage and sleep).
        bool ConfigureStrike(int cast, FighterV1 a, FighterV1 t, SkillV1 s, PotentialContextV1 ctx, ref BattleEventV1 roll)
        {
            if (Boss(a))
            {
                if (t.Entry.Normal.Technique == Technique.BossBlock && Spend(t,t.Entry.Normal,2)) roll.BlockBp = 10000;
                var dodge = Find(t,StatusV1.BossEvade);
                if (dodge != null)
                {
                    roll.HitBp = Math.Min(roll.HitBp,10000-dodge.Buff.Value);
                    Remove(cast,t,dodge,"consumed");
                }
            }
            switch (s.Technique)
            {
                case Technique.Despair:
                    if (!Chance(7000)) return true;
                    ctx.DamageBp += 3500;
                    break;
                case Technique.SuperFocus: ctx.Attack += s.Parameter; break;
                case Technique.WoundedCrit:
                    if (2L*a.Hp < a.MaxHp) roll.CritBp = 10000;
                    break;
                case Technique.WaterCrit:
                    if (t.Entry.Element == Element.水) roll.CritBp = 10000;
                    break;
                case Technique.Nightmare:
                    if (Chance(6000)) roll.CritBp = 10000;
                    else
                    {
                        roll.CritBp = 0;
                        ctx.PowerBp /= 2;
                        return true;
                    }
                    break;
                case Technique.Execute: return !Boss(t) && Chance(s.Parameter);
                case Technique.DragonBurst:
                case Technique.SlayerBurst:
                    if (Chance(s.Parameter == 0 ? 7000 : s.Parameter)) ctx.DamageBp += 4000;
                    break;
                case Technique.PierceArmor: ctx.Defense = 0; break;
                case Technique.PiercingShot:
                    roll.CritBp = Threshold(roll.CritBp + 4000);
                    roll.BlockBp = 0;
                    break;
                case Technique.BossSlayer when Boss(t): ctx.DamageBp += s.Parameter; break;
                case Technique.BossEvasionDown when Boss(t): ctx.DamageBp += 5000; break;
                case Technique.BossCrit when Boss(t) && Spend(a,s,3): roll.CritBp = 10000; break;
                case Technique.BossBurst when Boss(t) && Spend(a,s,s.Parameter == 20000 ? 1 : 3):
                    ctx.DamageBp += s.Parameter;
                    break;
                case Technique.AccurateShot:
                    roll.HitBp = Threshold(roll.HitBp + 3000);
                    if (Boss(t) && Spend(a,s,3)) ctx.DamageBp += 7000;
                    break;
                case Technique.CannonBurst when Spend(a,s,3):
                    roll.CritBp = Threshold(roll.CritBp + 5000);
                    ctx.DamageBp += 5000;
                    break;
                case Technique.CannonCharge when Boss(t):
                    roll.CritBp = Threshold(roll.CritBp + 2000*Math.Min(round,3));
                    break;
                case Technique.BladeCharge when Boss(t):
                    ctx.DamageBp += 2500*Math.Min(round,3);
                    break;
            }
            return false;
        }

        void OnImpact(int hit, FighterV1 a, FighterV1 t, SkillV1 s, bool alternate, long hpLoss)
        {
            if (s.Technique == Technique.DrainLife) Heal(hit,a,a,Scale(hpLoss,s.Parameter),technique:s.Technique);
            if (!t.Alive) return;
            void Transfer(int i, int amount)
            {
                var flat = Stat.PAtkFlat + i;
                Accumulate(hit,a,t,flat,-amount,s.Id);
                Accumulate(hit,a,a,flat,amount,s.Id);
            }
            void ControlHit(StatusV1 kind) =>
                Apply(hit,a,t,new BuffV1 { Kind=kind, Value=1, Family=s.Id });
            void Weaken(Stat stat, int amount) => Modify(hit,a,t,stat,amount,2,s.Id);

            switch (s.Technique)
            {
                case Technique.Learn:
                    foreach (var item in Ordered(t.Active).Where(x => x.Buff.Dispellable && !Harmful(x.Buff)).ToArray())
                    {
                        var copy = item.Buff.Copy();
                        copy.Family = copy.Family ?? "learn:" + copy.Id;
                        Apply(hit,a,a,copy);
                    }
                    break;
                case Technique.Despair when alternate:
                    Apply(hit,a,t,new BuffV1 { Kind=StatusV1.Dot, Attribute=Stat.Pain, Value=1000, Turns=2, Family=s.Id });
                    break;
                case Technique.DrainPair:
                    for (int i = 0; i < 2; ++i) Transfer(i,(int)Scale(Attribute(t,i),s.Parameter));
                    break;
                case Technique.StealAttack:
                    int n = s.Parameter == 1000 ? 1000 : s.Parameter*Math.Min(a.Entry.Level,100)/100;
                    Transfer(0,Math.Min(n,Attribute(t,0)));
                    break;
                case Technique.Stun when Chance(s.Parameter): ControlHit(StatusV1.Stun); break;
                case Technique.ConvertAttack when Chance(s.Parameter > 0 ? s.Parameter : 8000): ControlHit(StatusV1.Stun); break;
                case Technique.Frost: ControlHit(StatusV1.Freeze); break;
                case Technique.BreakArmor when Chance(5000): Weaken(Stat.PDefFlat,-s.Parameter); break;
                case Technique.Curse: Weaken(Stat.Vulnerability,3000); break;
                case Technique.Confuse when Chance(s.Parameter): ControlHit(StatusV1.Confusion); break;
                case Technique.Paralyze when Chance(s.Parameter): ControlHit(StatusV1.Paralysis); break;
                case Technique.Nightmare when alternate: ControlHit(StatusV1.Sleep); break;
                case Technique.Verdict:
                    foreach (var stat in Chance(5000) ? new[] { Stat.PAtk, Stat.MAtk, Stat.SAtk } :
                                                        new[] { Stat.PDef, Stat.MDef, Stat.SDef })
                        Weaken(stat,-10000);
                    break;
                case Technique.DragonChill when Chance(s.Parameter > 3000 ? 8000 : 7000):
                    Weaken(Stat.MDef,-3000);
                    // Three max-level star gods add 1050 power. The curve is a local tuning choice.
                    int blockLoss = 3000 + (s.Parameter - 3000)*StarPowerV1.Capped(a.Entry.StarPower)/StarPowerV1.Maximum;
                    Weaken(Stat.Block,-blockLoss);
                    break;
                case Technique.BossTransform when Boss(t) && Spend(a,s,1): ControlHit(StatusV1.RoastFish); break;
                case Technique.ExposeBoss when Boss(t) && Spend(a,s,3): Weaken(Stat.Vulnerability,5000); break;
            }
        }

        void AfterCast(int cast, FighterV1 a, SkillV1 s)
        {
            void Gain(Stat stat, int amount) => Modify(cast,a,a,stat,amount,2,s.Id);
            void Grant(StatusV1 kind, int value, int turns, string family = null) =>
                Apply(cast,a,a,new BuffV1 { Kind=kind, Value=value, Turns=turns, Family=family ?? s.Id });
            switch (s.Technique)
            {
                case Technique.GuardianStarHeal:
                    if (units.Count(u => u.Alive && u.Side == a.Side && u.Entry.GuardianStar) >= 3)
                        Heal(cast,a,a,Scale(a.MaxHp,s.Parameter),technique:s.Technique);
                    break;
                case Technique.ConvertGuard:
                    int bp = 3500 + 1000*Math.Clamp(Sum(a,StatusV1.Drumstick),1,4);
                    foreach (int i in new[] { 0,4 })
                    {
                        int amount = (int)Scale(Attribute(a,i),bp);
                        Gain(Stat.PAtkFlat+i,-amount);
                        Gain(Stat.PAtkFlat+i+1,amount);
                    }
                    break;
                case Technique.ConvertAttack:
                    int atkBp = 3500 + 1000*Math.Clamp(Sum(a,StatusV1.PowerPill),1,4);
                    foreach (int i in new[] { 0,4 })
                    {
                        int amount = (int)Scale(Attribute(a,i+1),atkBp);
                        Gain(Stat.PAtkFlat+i+1,-amount);
                        Gain(Stat.PAtkFlat+i,amount);
                    }
                    break;
                case Technique.Bloodline:
                    Grant(StatusV1.Bloodline,1,2);
                    Gain(Stat.DamageReduce,5000);
                    break;
                case Technique.Repair:
                    Heal(cast,a,a,Scale(a.MaxHp,2500));
                    Gain(Stat.DamageReduce,5000);
                    break;
                case Technique.LastStand: Grant(StatusV1.DeathGuard,1,Persistent,"lastStand"); break;
                case Technique.Riposte:
                    Gain(Stat.PAtk,4000);
                    Gain(Stat.Block,4000);
                    break;
                case Technique.Reflect:
                    if (s.Parameter == 10000) Gain(Stat.DamageReduce,5000);
                    Grant(StatusV1.Reflect,s.Parameter,2);
                    break;
                case Technique.Recharge when Chance(s.Parameter): Qi(cast,a,a,100,"recharge"); break;
                case Technique.SacredGuard: Gain(Chance(5000) ? Stat.PDef : Stat.MDef,10000); break;
                case Technique.BossEvade when Spend(a,s,1): Grant(StatusV1.BossEvade,9900,Persistent); break;
            }
        }
    }
}
