using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Core
{
    // Adapts a CultivationV1 result into the legacy BattleEvent stream consumed by the
    // playback/stage/HUD/tooltip/result presenters. The carrier BattleInput supplies the
    // slot ids ("A1".."B5"), catalog and rule hashes; mechanical truth stays in ResultV1.
    // The visual layer keeps one status per stat. Keep each application until its own removal.
    public static class BattleV1Compat
    {
        public static IReadOnlyList<BattleEvent> Adapt(ResultV1 result, BattleInput carrier,
            IReadOnlyList<HeroActivation> heroes, Func<int,string> potentialName = null)
        {
            var fighters = result.Units.ToDictionary(u => u.Id);
            var idMap = new Dictionary<string, string>();
            var initial = new List<InitialUnit>();
            var speeds = result.Events.TakeWhile(e => e.Kind != EventV1.Initiative)
                .Where(e => e.Kind == EventV1.Speed).GroupBy(e => e.Target)
                .ToDictionary(g => g.Key,g => checked((int)g.Last().Amount));
            foreach (Side side in new[] { Side.A, Side.B })
            {
                var cells = carrier.Rules.Formations[side == Side.A ? carrier.TeamA.Formation : carrier.TeamB.Formation].Cells.ToArray();
                var members = result.Units.Where(u => u.Side == side).OrderBy(u => Array.IndexOf(cells, u.Cell)).ToArray();
                for (int i = 0; i < members.Length; i++)
                {
                    var u = members[i];
                    string id = side.ToString() + (Array.IndexOf(cells,u.Cell) + 1);
                    idMap[u.Id] = id;
                    initial.Add(new InitialUnit(id, u.Entry.PetId, u.Cell, u.Entry.Hp, u.Entry.Qi,
                        Panel(u.Entry,speeds.TryGetValue(u.Id,out int speed) ? speed : u.Entry.Panel[7]),
                        u.Entry.Encounter == EncounterV1.Boss));
                }
            }
            string Map(string fighterId) => fighterId != null && idMap.TryGetValue(fighterId, out string id) ? id : null;

            var output = new List<BattleEvent>();
            void Emit(EventKind kind, object payload, BattleEventV1 e, string skill = null,
                string source = null, string target = null)
            {
                output.Add(new BattleEvent(output.Count, e.Round, e.Action, kind, payload,
                    source ?? Map(e.Source), target ?? Map(e.Target), skill, e.EffectIndex));
            }

            var opening = new Opening(carrier.Rules.Version, carrier.Rules.Fingerprint, carrier.Catalog.Fingerprint,
                carrier.TeamA.Formation, carrier.TeamB.Formation, carrier.Seed, result.First, new Snapshot<InitialUnit>(initial));
            output.Add(new BattleEvent(0, 0, 0, EventKind.BattleStarted, opening, null, null, null, null));
            foreach (var u in result.Units.Where(u => u.Entry.Shield > 0))
                Emit(EventKind.ShieldChanged,new Change(0,u.Entry.Shield,ChangeReason.Shield),default,
                    source:Map(u.Id),target:Map(u.Id));
            foreach (var hero in heroes ?? Array.Empty<HeroActivation>())
                output.Add(new BattleEvent(output.Count, 0, 0, EventKind.HeroSkillActivated, hero, null, null, "heroSkill", null));

            var statuses = new Dictionary<(string,Stat), Dictionary<int,Status>>();
            var dead = new HashSet<string>();
            var announced = new HashSet<(int action,string owner,int id)>();
            var element = new Dictionary<string, int>();
            string castKey = null;

            for (int i = 0; i < result.Events.Count; i++)
            {
                var e = result.Events[i];
                string src = Map(e.Source), tgt = Map(e.Target);
                // Announce only a successful activation. A debuff can hit several enemies
                // and a single activation can both benefit the caster and harm a target.
                if (e.PotentialId > 0 && (e.Kind is EventV1.Potential or EventV1.Roll or EventV1.Extra
                    or EventV1.Heal or EventV1.Revive or EventV1.Intercept or EventV1.Qi ||
                    e.Kind == EventV1.Status && e.Reason == "apply"))
                {
                    string owner = e.Kind == EventV1.Roll ? tgt : src;
                    if (owner != null && announced.Add((e.Action,owner,e.PotentialId)))
                        Emit(EventKind.PotentialTriggered,potentialName?.Invoke(e.PotentialId) ?? "潜能" + e.PotentialId,
                            e,source:owner,target:owner);
                }
                if (e.UpdatedPanel != null) Emit(EventKind.PanelChanged,e.UpdatedPanel,e);
                if (e.TriggeredTechnique != Technique.None)
                    Emit(EventKind.TechniqueTriggered, e.TriggeredTechnique, e, source:tgt, target:tgt);
                switch (e.Kind)
                {
                    case EventV1.Round:
                        Emit(EventKind.RoundStarted, new RoundSnapshot(
                            initial.Where(u => u.Id[0] == 'A' && !dead.Contains(u.Id)).Select(u => u.Id),
                            initial.Where(u => u.Id[0] == 'B' && !dead.Contains(u.Id)).Select(u => u.Id)), e);
                        break;
                    case EventV1.Action:
                        castKey = e.Reason == "super" ? "super" : "normal";
                        element.Clear();
                        var skill = fighters[e.Source].Entry;
                        var targets = e.TargetsByEffect?.Select(group => group.Select(Map))
                            ?? new[] { Targets(result, i, idMap, e.Source) };
                        Emit(EventKind.ActionStarted, new Cast(0, e.Skill ?? (castKey == "super" ? skill.Super.Id : skill.Normal.Id),
                            targets), e, castKey, source:src, target:src);
                        break;
                    case EventV1.Skip:
                        Emit(EventKind.ActionSkipped, MapStat(Enum.Parse<StatusV1>(e.Reason)), e, source: src, target: tgt);
                        break;
                    case EventV1.Roll:
                        if (tgt != null) element[tgt] = e.ElementBp;
                        Emit(EventKind.HitRolled, new HitRoll(e.HitRoll, e.CritRoll, e.BlockRoll, e.HitBp, e.CritBp, e.BlockBp,
                            e.Hit && e.ImmunitySource == null, e.Critical, e.Blocked, e.ImmunitySource != null), e, castKey);
                        break;
                    case EventV1.Segment:
                    case EventV1.Extra:
                    case EventV1.Counter:
                        int bp = e.Kind == EventV1.Segment && tgt != null && element.TryGetValue(tgt, out int el) ? el
                            : e.Kind == EventV1.Extra && e.PotentialId == 0 && tgt != null && element.TryGetValue(tgt, out int el2) ? el2
                            : 10000;
                        var damageKey = e.Kind == EventV1.Counter
                            ? e.Status == StatusV1.Reflect ? "reflect" : "counter" : castKey;
                        Emit(EventKind.DamageResolved, new Damage(e.Amount, e.Before.Shield - e.After.Shield,
                            e.Before.Hp, e.After.Hp, bp), e, damageKey);
                        Absorption(e,damageKey);
                        break;
                    case EventV1.Dot:
                        Emit(EventKind.DotDamageResolved, new DotDamage(Key(e), e.Before.Hp, e.After.Hp), e);
                        Absorption(e,null);
                        break;
                    case EventV1.Heal:
                        Emit(EventKind.HealResolved, new Change(e.Before.Hp, e.After.Hp, ChangeReason.Heal), e, castKey);
                        break;
                    case EventV1.Shield:
                        Emit(EventKind.ShieldChanged, new Change(e.Before.Shield, e.After.Shield, ChangeReason.Shield), e, castKey);
                        break;
                    case EventV1.Qi:
                        Emit(EventKind.QiChanged, new Change(e.Before.Qi, e.After.Qi, QiReason(e.Reason)), e);
                        break;
                    case EventV1.Status:
                        EmitStatus(e, tgt);
                        break;
                    case EventV1.Intercept:
                        Emit(EventKind.LethalPrevented, e.After.Hp, e);
                        break;
                    case EventV1.Revive:
                        dead.Remove(tgt);
                        if (e.Before.Qi != e.After.Qi)
                            Emit(EventKind.QiChanged,new Change(e.Before.Qi,e.After.Qi,ChangeReason.Revive),e);
                        Emit(EventKind.Revived, new Change(e.Before.Hp, e.After.Hp, ChangeReason.Revive), e, castKey);
                        break;
                    case EventV1.Death:
                        if (tgt != null) dead.Add(tgt);
                        Emit(EventKind.Died, new Death(e.Before.Qi,e.Before.Shield,
                            new Snapshot<Status>(statuses.Where(p => p.Key.Item1 == tgt).OrderBy(p => p.Key.Item2)
                                .Select(p => Aggregate(p.Value).Value))), e);
                        break;
                    case EventV1.EndAction:
                        Emit(EventKind.ActionEnded, null, e, castKey, source: src, target: src);
                        castKey = null;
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

            void Absorption(BattleEventV1 e, string skill)
            {
                if (e.Before.Shield != e.After.Shield)
                    Emit(EventKind.ShieldChanged,new Change(e.Before.Shield,e.After.Shield,ChangeReason.Absorption),e,skill);
            }

            Status? Aggregate(Dictionary<int,Status> group)
            {
                if (group.Count == 0) return null;
                var latest = group[group.Keys.Max()];
                return new Status(latest.Key,group.Values.Sum(x => x.Value),group.Values.Max(x => x.Turns),latest.AppliedAction);
            }

            void EmitStatus(BattleEventV1 e, string t)
            {
                var key = Key(e);
                if (!statuses.TryGetValue((t,key),out var group))
                    statuses[(t,key)] = group = new Dictionary<int,Status>();
                var before = Aggregate(group);
                int value = checked(e.Value * Math.Max(1,e.Stacks));
                if (e.Status is StatusV1.StatsDown or StatusV1.Blind or StatusV1.DodgeDown) value = -value;
                if (e.Reason is "apply" or "tick")
                {
                    int applied = group.TryGetValue(e.AppliedSeq,out var old) ? old.AppliedAction : e.Action;
                    group[e.AppliedSeq] = new Status(key,value,e.Turns,applied);
                }
                else group.Remove(e.AppliedSeq);
                var after = Aggregate(group);
                if (!after.HasValue) statuses.Remove((t,key));
                if (e.Reason == "death") return;
                if (e.Reason == "dispel" && !after.HasValue && before.HasValue)
                    Emit(EventKind.StatusDispelled,before.Value,e);
                else
                    Emit(!after.HasValue ? EventKind.StatusExpired :
                        e.Reason == "apply" ? EventKind.StatusSet : EventKind.StatusTicked,
                        new StatusChange(before,after),e);
            }
        }

        static Stat Key(BattleEventV1 e) => e.Attribute ?? (e.Status == StatusV1.Dot && e.PotentialId == 16
            ? Stat.Burn : e.Status == StatusV1.Dot && e.PotentialId == 19 ? Stat.Freeze : MapStat(e.Status.Value));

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
            StatusV1.RoastFish => Stat.RoastFish,
            StatusV1.Sleep => Stat.Sleep,
            StatusV1.Freeze => Stat.Frozen,
            StatusV1.Dot => Stat.Poison,
            StatusV1.Immunity => Stat.Immune,
            StatusV1.Regen => Stat.Regen,
            StatusV1.StatsUp or StatusV1.StatsDown => Stat.AllStats,
            StatusV1.DamageUp => Stat.DamageUp,
            StatusV1.Reduction => Stat.DamageReduce,
            StatusV1.Vulnerability => Stat.Vulnerability,
            StatusV1.Blind => Stat.Hit,
            StatusV1.DodgeDown => Stat.Dodge,
            StatusV1.Counter => Stat.Counter,
            StatusV1.DeathGuard => Stat.DeathGuard,
            StatusV1.Revive => Stat.Revival,
            StatusV1.Confusion => Stat.Confusion,
            StatusV1.Paralysis => Stat.Paralysis,
            StatusV1.Taunt => Stat.Taunt,
            StatusV1.Reflect => Stat.Reflect,
            StatusV1.Bloodline => Stat.Bloodline,
            StatusV1.Awaken => Stat.Awaken,
            StatusV1.Drumstick => Stat.Drumstick,
            StatusV1.PowerPill => Stat.PowerPill,
            StatusV1.BossEvade => Stat.BossEvade,
            _ => Stat.Stun
        };

        // Legacy panel order from the chapter-2 eight-stat entry panel plus rates.
        internal static Snapshot<int> Panel(EntryV1 entry, int speed)
        {
            var p = entry.Panel;
            var r = entry.Rates;
            return Panel(p[6],p[0],p[2],p[1],p[3],p[4],p[5],speed,9500 + r.HitBP,r.DodgeBP,500 + r.CritBP,r.BlockBP);
        }

        internal static Snapshot<int> Panel(params int[] stats)
        {
            var panel = new int[Enum.GetValues(typeof(Stat)).Length];
            stats.CopyTo(panel,0);
            return new Snapshot<int>(panel);
        }
    }
}
