using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Core
{
    // Adapts a CultivationV1 result into the legacy BattleEvent stream consumed by the
    // playback/stage/HUD/tooltip/result presenters. The carrier BattleInput supplies the
    // slot ids ("A1".."B5"), catalog and rule hashes; mechanical truth stays in ResultV1.
    // Generic v1 buffs without a legacy Stat equivalent use a representative stat for display.
    public static class BattleV1Compat
    {
        public static IReadOnlyList<BattleEvent> Adapt(ResultV1 result, BattleInput carrier,
            IReadOnlyList<HeroActivation> heroes)
        {
            var fighters = result.Units.ToDictionary(u => u.Id);
            var idMap = new Dictionary<string, string>();
            var initial = new List<InitialUnit>();
            foreach (Side side in new[] { Side.A, Side.B })
            {
                var cells = carrier.Rules.Formations[side == Side.A ? carrier.TeamA.Formation : carrier.TeamB.Formation].Cells.ToArray();
                var members = result.Units.Where(u => u.Side == side).OrderBy(u => Array.IndexOf(cells, u.Cell)).ToArray();
                for (int i = 0; i < members.Length; i++)
                {
                    var u = members[i];
                    string id = side.ToString() + (i + 1);
                    idMap[u.Id] = id;
                    initial.Add(new InitialUnit(id, u.Entry.PetId, u.Cell, u.Entry.Hp, u.Entry.Qi, Panel(u.Entry)));
                }
            }
            string Map(string fighterId) => fighterId != null && idMap.TryGetValue(fighterId, out string id) ? id : null;

            var output = new List<BattleEvent>();
            void Emit(EventKind kind, object payload, BattleEventV1 e, string skill = null, int? index = null,
                string source = null, string target = null)
            {
                output.Add(new BattleEvent(output.Count, e.Round, e.Action, kind, payload,
                    source ?? Map(e.Source), target ?? Map(e.Target), skill, index));
            }

            var opening = new Opening(carrier.Rules.Version, carrier.Rules.Fingerprint, carrier.Catalog.Fingerprint,
                carrier.TeamA.Formation, carrier.TeamB.Formation, carrier.Seed, result.First, new Snapshot<InitialUnit>(initial));
            output.Add(new BattleEvent(0, 0, 0, EventKind.BattleStarted, opening, null, null, null, null));
            foreach (var hero in heroes ?? Array.Empty<HeroActivation>())
                output.Add(new BattleEvent(output.Count, 0, 0, EventKind.HeroSkillActivated, hero, null, null, "heroSkill", null));

            var dead = new HashSet<string>();
            var element = new Dictionary<string, int>();
            string castKey = null;
            int effectIndex = 0;

            for (int i = 0; i < result.Events.Count; i++)
            {
                var e = result.Events[i];
                string src = Map(e.Source), tgt = Map(e.Target);
                switch (e.Kind)
                {
                    case EventV1.Round:
                        Emit(EventKind.RoundStarted, new RoundSnapshot(
                            idMap.Where(kv => kv.Key[0] == 'A' && !dead.Contains(kv.Value)).Select(kv => kv.Value),
                            idMap.Where(kv => kv.Key[0] == 'B' && !dead.Contains(kv.Value)).Select(kv => kv.Value)), e);
                        break;
                    case EventV1.Action:
                        castKey = e.Reason == "super" ? "super" : "normal";
                        effectIndex = 0;
                        element.Clear();
                        var actorEntry = fighters[e.Source].Entry;
                        var template = carrier.Catalog[actorEntry.PetId];
                        string name = castKey == "super" ? template.SuperSkill.Name : template.NormalSkill.Name;
                        Emit(EventKind.ActionStarted, new Cast(0, name, new[] { Targets(result, i, idMap, e.Source) }),
                            e, castKey, source: src, target: src);
                        break;
                    case EventV1.Skip:
                        Emit(EventKind.ActionSkipped, MapStat(Enum.Parse<StatusV1>(e.Reason)), e, source: src, target: tgt);
                        break;
                    case EventV1.Roll:
                        effectIndex++;
                        if (tgt != null) element[tgt] = e.ElementBp;
                        Emit(EventKind.HitRolled, new HitRoll(e.HitRoll, e.CritRoll, e.BlockRoll, e.HitBp, e.CritBp, e.BlockBp,
                            e.Hit, e.Critical, e.Blocked), e, castKey, effectIndex);
                        break;
                    case EventV1.Segment:
                    case EventV1.Extra:
                    case EventV1.Counter:
                        int bp = e.Kind == EventV1.Segment && tgt != null && element.TryGetValue(tgt, out int el) ? el
                            : e.Kind == EventV1.Extra && e.PotentialId == 0 && tgt != null && element.TryGetValue(tgt, out int el2) ? el2
                            : 10000;
                        Emit(EventKind.DamageResolved, new Damage(e.Amount, e.Before.Shield - e.After.Shield,
                            e.Before.Hp, e.After.Hp, bp), e, castKey);
                        break;
                    case EventV1.Dot:
                        Emit(EventKind.DotDamageResolved, new DotDamage(Stat.Poison, e.Before.Hp, e.After.Hp), e);
                        break;
                    case EventV1.Heal:
                        Emit(EventKind.HealResolved, new Change(e.Before.Hp, e.After.Hp, ChangeReason.Heal), e, castKey);
                        break;
                    case EventV1.Shield:
                        Emit(EventKind.ShieldChanged, new Change(e.Before.Shield, e.After.Shield, ChangeReason.Shield), e);
                        break;
                    case EventV1.Qi:
                        Emit(EventKind.QiChanged, new Change(e.Before.Qi, e.After.Qi, QiReason(e.Reason)), e);
                        break;
                    case EventV1.Status:
                        EmitStatus(e, src, tgt);
                        break;
                    case EventV1.Intercept:
                        Emit(EventKind.LethalPrevented, e.After.Hp, e);
                        break;
                    case EventV1.Revive:
                        dead.Remove(tgt);
                        Emit(EventKind.Revived, new Change(e.Before.Hp, e.After.Hp, ChangeReason.Revive), e);
                        break;
                    case EventV1.Death:
                        if (tgt != null) dead.Add(tgt);
                        Emit(EventKind.Died, new Death(0, 0, new Snapshot<Status>(Array.Empty<Status>())), e);
                        break;
                    case EventV1.EndAction:
                        Emit(EventKind.ActionEnded, null, e, castKey, source: src, target: src);
                        break;
                    case EventV1.EndRound:
                        Emit(EventKind.RoundEnded, null, e);
                        break;
                    case EventV1.End:
                        Emit(EventKind.BattleEnded, result.Outcome, e);
                        break;
                }
            }
            return Array.AsReadOnly(output.ToArray());

            void EmitStatus(BattleEventV1 e, string s, string t)
            {
                var key = MapStat(e.Status.Value);
                int value = e.Value;
                if (e.Status.Value is StatusV1.StatsDown or StatusV1.Vulnerability or StatusV1.Blind or StatusV1.DodgeDown)
                    value = -value;
                var status = new Status(key, value, e.Turns, e.Action);
                switch (e.Reason)
                {
                    case "apply":
                        output.Add(new BattleEvent(output.Count, e.Round, e.Action, EventKind.StatusSet,
                            new StatusChange(null, status), s, t, null, null));
                        break;
                    case "tick":
                        output.Add(new BattleEvent(output.Count, e.Round, e.Action, EventKind.StatusTicked,
                            new StatusChange(new Status(key, value, e.Turns + 1, e.Action), status), s, t, null, null));
                        break;
                    case "dispel":
                        output.Add(new BattleEvent(output.Count, e.Round, e.Action, EventKind.StatusDispelled,
                            status, s, t, null, null));
                        break;
                    default:
                        output.Add(new BattleEvent(output.Count, e.Round, e.Action, EventKind.StatusExpired,
                            new StatusChange(status, null), s, t, null, null));
                        break;
                }
            }
        }

        static IEnumerable<string> Targets(ResultV1 result, int actionIndex, Dictionary<string, string> idMap, string actor)
        {
            var seen = new List<string>();
            for (int i = actionIndex + 1; i < result.Events.Count; i++)
            {
                var e = result.Events[i];
                if (e.Kind == EventV1.EndAction) break;
                if (e.Kind is EventV1.Roll or EventV1.Heal && e.Source == actor && e.Target != null &&
                    idMap.TryGetValue(e.Target, out string id) && !seen.Contains(id))
                    seen.Add(id);
            }
            return seen.Count > 0 ? seen : new[] { idMap[actor] };
        }

        static ChangeReason QiReason(string why) => why switch
        {
            "super" => ChangeReason.Super,
            "normal" => ChangeReason.Normal,
            "hit" => ChangeReason.Hit,
            "block" => ChangeReason.Block,
            _ => ChangeReason.ModifyQi
        };

        internal static Stat MapStat(StatusV1 kind) => kind switch
        {
            StatusV1.Sleep => Stat.Sleep,
            StatusV1.Freeze => Stat.Freeze,
            StatusV1.Dot => Stat.Poison,
            StatusV1.Immunity => Stat.Immune,
            StatusV1.Regen => Stat.Hp,
            StatusV1.StatsUp => Stat.PAtk,
            StatusV1.StatsDown => Stat.PAtk,
            StatusV1.DamageUp => Stat.SAtk,
            StatusV1.Reduction => Stat.PDef,
            StatusV1.Vulnerability => Stat.PDef,
            StatusV1.Blind => Stat.Hit,
            StatusV1.DodgeDown => Stat.Dodge,
            StatusV1.Counter => Stat.Block,
            StatusV1.DeathGuard => Stat.Immune,
            StatusV1.Revive => Stat.Immune,
            _ => Stat.Stun
        };

        // Legacy 20-stat panel order from the chapter-2 eight-stat entry panel plus rates.
        internal static Snapshot<int> Panel(EntryV1 entry)
        {
            var p = entry.Panel;
            var r = entry.Rates;
            return new Snapshot<int>(new[]
            {
                p[6], p[0], p[2], p[1], p[3], p[4], p[5], p[7],
                9500 + r.HitBP, r.DodgeBP, 500 + r.CritBP, r.BlockBP,
                0, 0, 0, 0, 0, 0, 0, 0
            });
        }
    }
}