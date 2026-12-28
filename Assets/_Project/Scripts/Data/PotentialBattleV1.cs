using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using static Aoqi.Core.DamageCalculator;

namespace Aoqi.Data
{
    // Freeze numeric input once per rule set. Never retain mutable JSON in a running battle.
    internal sealed class PotentialTableV1
    {
        internal readonly (int buff, int bp)[,] Rows = new (int,int)[37,11];

        internal PotentialTableV1(CultivationV1Catalog data)
        {
            int count = 0;
            foreach (var item in data.Potentials["items"])
                foreach (var level in item["levels"])
                {
                    int id = (int)item["id"], rank = (int)level["level"];
                    int buff = (int)level["baseBuffId"], bp = (int)(level["effectBp"] ?? level["chanceBp"]);
                    if (id is < 1 or > 36 || rank is < 1 or > 10 || Rows[id,rank].buff != 0 ||
                        buff <= 0 || bp is < 0 or > 10000) throw new ArgumentException("Invalid potential");
                    Rows[id,rank] = (buff,bp);
                    count++;
                }
            if (count != 360) throw new ArgumentException("Incomplete potential table");
        }
    }

    internal sealed class PotentialBattleV1 : IPotentialV1
    {
        internal const string Revision = "potentials-4b.1";
        public string Version => Revision;
        readonly PotentialTableV1 table;
        readonly HashSet<FighterV1> reborn = new();
        readonly Dictionary<FighterV1,int> heals = new();
        int controlAction = -1;

        internal PotentialBattleV1(PotentialTableV1 table) => this.table = table;

        public void Resolve(PhaseV1 phase, PotentialContextV1 ctx)
        {
            var a = ctx.Actor;
            var t = ctx.Target;
            if (a == null) return;
            void Check(FighterV1 owner, params int[] ids)
            {
                var e = owner.Entry;
                int id = e.PotentialId;
                if (e.PotentialSuspended || e.PotentialLevel == 0 || !ids.Contains(id)) return;
                var (buff,bp) = table.Rows[id,e.PotentialLevel];
                ctx.Owner = owner;
                ctx.BaseBuff = buff;
                bool Roll() => ctx.Chance(id,bp);
                int Fraction(long n) => checked((int)Scale(n,bp));
                void Add(FighterV1 unit, StatusV1 kind, int? value = null, int turns = 1) =>
                    ctx.Apply(unit,new BuffV1 { Id=buff, PotentialId=id, Kind=kind, Value=value ?? bp, Turns=turns });

                switch (id)
                {
                    case 5: if (Roll()) ctx.ChangeQi(a,80,id); return;
                    case 9:
                        if (!reborn.Contains(t) && Roll())
                        {
                            reborn.Add(t);
                            ctx.RestoreHp = t.MaxHp;
                        }
                        return;
                    case 34: if (Roll()) ctx.ImmunitySource = t.Id + "/" + buff; return;
                    case 35: ctx.Attack = Scale(ctx.Attack,10000-bp); break;
                    case 33: ctx.Defense = Scale(ctx.Defense,10000-bp); break;
                    case 12 when phase == PhaseV1.Defender: Add(t,StatusV1.StatsUp); return;
                    case 22: case 12: ctx.ReductionBp += bp; break;
                    case 23: ctx.DamageBp += bp; break;
                    case 29: if (!Roll()) return; ctx.ReductionBp += 4000; break;
                    case 30: if (!Roll()) return; ctx.DamageBp += 4000; break;
                    case 1: case 15: case 17: ctx.PotentialDamage = Fraction(ctx.HpLoss); return;
                    case 14: ctx.Heal(a,Fraction(ctx.HpLoss),id); return;
                    case 2:
                        int count = heals.GetValueOrDefault(t);
                        if (ctx.HpLoss > 0 && count < 3)
                        {
                            heals[t] = count+1;
                            ctx.Heal(t,Fraction(t.MaxHp),id);
                        }
                        return;
                    case 3: if (Roll()) ctx.Heal(a,a.MaxHp,id); return;
                    case 4: if (Roll()) ctx.ChangeQi(a,100,id); return;
                    case 6: case 11: if (Roll()) ctx.ChangeQi(t,id == 6 ? -60 : -100,id); return;
                    case 10: if (Roll()) ctx.Dispel(t); return;
                    case 16: case 19: Add(t,StatusV1.Dot,Fraction(t.MaxHp),2); return;
                    case 18: case 24: case 31: case 32: case 36:
                        if (controlAction == ctx.Action) return;
                        controlAction = ctx.Action;
                        if (Roll()) Add(t,id switch {
                            18 => StatusV1.Freeze, 24 => StatusV1.Stun, 31 => StatusV1.Sleep,
                            32 => StatusV1.Confusion, _ => StatusV1.Paralysis });
                        return;
                    case 7: Add(t,StatusV1.StatsDown); return;
                    case 8: Add(a,StatusV1.StatsDown); return;
                    case 13: Add(t,StatusV1.StatsDown); Add(a,StatusV1.StatsUp); return;
                    case 20: case 21: Add(t,StatusV1.Blind); return;
                    case 25: Add(t,StatusV1.Vulnerability); return;
                    case 26: case 27: Add(owner,StatusV1.StatsUp); return;
                    case 28: Add(t,StatusV1.DodgeDown); return;
                }
                ctx.Record(id,bp);
            }

            switch (phase)
            {
                case PhaseV1.Entry: Check(a,5); break;
                case PhaseV1.Lethal: Check(t,9); break;
                case PhaseV1.Immunity: Check(t,34); break;
                case PhaseV1.Attack: Check(t,35); break;
                case PhaseV1.Defense: Check(a,33); break;
                case PhaseV1.FullHp:
                    if (t.Hp == t.MaxHp) Check(t,22);
                    if (a.Hp == a.MaxHp) Check(a,23);
                    break;
                case PhaseV1.Damage: Check(t,12,29); Check(a,30); break;
                case PhaseV1.Additional: Check(a,1,15,17); break;
                case PhaseV1.Attacker:
                    Check(a,26);
                    if (ctx.Super) Check(a,14);
                    if (!t.Alive) break;
                    Check(a,6,7,10,11,13,20,25,28);
                    if (ctx.Super) Check(a,16,18,19,21,24,31,32,36);
                    break;
                case PhaseV1.Defender:
                    Check(t,2,8,12,27);
                    break;
                case PhaseV1.CastEnd: if (ctx.Super) Check(a,3,4); break;
            }
        }
    }
}
