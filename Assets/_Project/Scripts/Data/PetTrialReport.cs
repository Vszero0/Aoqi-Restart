using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;

namespace Aoqi.Data
{
    // Damage is actual HP lost. Shields, overhealing, damage past zero and visual pulses
    // never inflate the totals. One detail is emitted per cast, even for a multi-hit skill.
    public sealed class PetTrialReport
    {
        public int Level, Power, Rounds, Normal, Super, Critical, Kills, Control, Counters;
        public long Mitigated;
        public int Damage, Taken, Healing, ShieldGiven, ShieldAbsorbed, BlockedByShield;
        public readonly List<string> Details = new();

        internal static PetTrialReport Create(int unitId, PreparedBattleV1 battle)
        {
            var units = battle.Result.Units;
            var focus = units.Single(u => u.Side == Side.A && u.Entry.PetId == unitId);
            var names = units.ToDictionary(u => u.Id, u => battle.Carrier.Catalog[u.Entry.PetId].Name);
            var report = new PetTrialReport { Level = focus.Entry.Level, Power = focus.Entry.Power };
            // Among the trial lineups only the focus can grant allied shields. Attribute
            // absorption to its provider even when the protected target is another ally.
            var granted = new Dictionary<string, int>();
            CastDetail cast = null;
            foreach (var e in battle.Result.Events)
            {
                bool mine = e.Source == focus.Id;
                bool incoming = e.Target == focus.Id;
                switch (e.Kind)
                {
                    case EventV1.Round:
                        if (focus.Alive) report.Rounds = e.Round;
                        break;
                    case EventV1.Action when mine:
                        if (e.Reason == "super") report.Super++; else report.Normal++;
                        cast = new CastDetail(e, names);
                        break;
                    case EventV1.EndAction when mine:
                        report.Details.Add(cast.Summary());
                        cast = null;
                        break;
                    case EventV1.Roll when mine:
                        if (e.Critical) report.Critical++;
                        if (e.ImmunitySource != null) cast.Flags.Add("免疫");
                        else if (!e.Hit) cast.Flags.Add("闪避");
                        if (e.Critical) cast.Flags.Add("暴击");
                        if (e.Blocked) cast.Flags.Add("格挡");
                        break;
                    case EventV1.Status when mine && e.Reason == "apply" && IsControl(e.Status):
                        report.Control++;
                        cast?.Flags.Add("控制");
                        break;
                    case EventV1.Death:
                        if (incoming) report.Rounds = e.Round;
                        if (mine && e.Target.StartsWith("B/", StringComparison.Ordinal)) report.Kills++;
                        break;
                    case EventV1.Heal when mine:
                        report.Healing += e.Delta.Hp;
                        if (cast != null) cast.Heal += e.Delta.Hp;
                        break;
                    case EventV1.Shield when mine:
                        granted[e.Target] = granted.GetValueOrDefault(e.Target) + e.Delta.Shield;
                        report.ShieldGiven += e.Delta.Shield;
                        if (cast != null) cast.Shield += e.Delta.Shield;
                        break;
                    case EventV1.Segment:
                    case EventV1.Extra:
                    case EventV1.Dot:
                    case EventV1.Counter:
                        int hp = -e.Delta.Hp, shield = -e.Delta.Shield;
                        if (incoming)
                        {
                            report.Taken += hp;
                            report.Mitigated += e.Mitigated;
                            report.BlockedByShield += shield;
                        }
                        if (shield > 0 && granted.TryGetValue(e.Target, out int remaining))
                        {
                            int used = Math.Min(remaining, shield);
                            report.ShieldAbsorbed += used;
                            granted[e.Target] = remaining - used;
                        }
                        if (!mine) break;
                        report.Damage += hp;
                        if (e.Kind == EventV1.Counter) report.Counters++;
                        if (cast != null)
                        {
                            cast.Damage += hp;
                            cast.Absorption += shield;
                        }
                        else
                        {
                            string kind = e.Kind == EventV1.Dot ? "持续伤害" :
                                e.Status == StatusV1.Reflect ? "反弹" : e.Kind == EventV1.Counter ? "反击" : "追加伤害";
                            report.Details.Add($"第{e.Round}轮  {kind} → {names[e.Target]}  扣血{hp}" +
                                (shield > 0 ? $"  护盾吸收{shield}" : ""));
                        }
                        break;
                }
            }
            return report;
        }

        static bool IsControl(StatusV1? status) => status is StatusV1.Stun or StatusV1.Freeze
            or StatusV1.Sleep or StatusV1.Confusion or StatusV1.Paralysis or StatusV1.RoastFish;

        sealed class CastDetail
        {
            readonly string title;
            public readonly List<string> Flags = new();
            public int Damage, Absorption, Heal, Shield;

            public CastDetail(BattleEventV1 action, Dictionary<string, string> names)
            {
                var targets = action.TargetsByEffect?.SelectMany(g => g).Distinct().Select(id => names[id]);
                title = $"第{action.Round}轮  {action.Skill}" +
                    (targets == null ? "" : " → " + string.Join("、", targets));
                if (action.Reason == "confusion") Flags.Add("混乱");
            }

            public string Summary()
            {
                var parts = new List<string> { title };
                parts.AddRange(Flags.Distinct());
                if (Damage > 0) parts.Add($"扣血{Damage}");
                if (Absorption > 0) parts.Add($"护盾吸收{Absorption}");
                if (Heal > 0) parts.Add($"治疗{Heal}");
                if (Shield > 0) parts.Add($"加盾{Shield}");
                return string.Join("  ", parts);
            }
        }
    }
}
