using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;

namespace Aoqi.Runtime
{
    internal sealed class BattleSession
    {
        internal static readonly string[] FormationCodes = { "P", "M", "G", "C", "E", "H", "D", "S", "W", "Q" };
        internal static readonly string[] FormationNames = { "物攻阵", "魔攻阵", "格挡阵", "暴击阵", "闪避阵", "命中阵", "物防阵", "超攻阵", "智慧阵", "奇迹阵" };
        static readonly string[] Presets = { "五王队 vs 梦之队混编", "五王队 vs 黄金圣龙", "神盾阿瑞斯 vs 碎空终结者" };
        readonly RuleSet legacyRules = RuleSetFactory.CreateFiveKingsV1();
        internal readonly BattleRuleSetV1 SandboxRules;
        internal RuleSet Rules => SandboxRules.Rules;
        internal readonly UnitCatalog Catalog;
        internal readonly int[] Roster;
        readonly BattleLaunchConfig sandbox = new();
        BattleLaunchConfig campaign;
        internal BattleLaunchConfig Current => campaign ?? sandbox;
        internal BattleTransitionRequest ActiveTransition { get; private set; }
        internal bool IsCampaign => Current.Mode == BattleMode.Campaign;
        internal BattleFlowState State { get; set; }
        internal BattleInput LastLaunchedInput { get; private set; }
        readonly Dictionary<BattleInput, PreparedBattleV1> prepared = new();
        internal bool TryGetPrepared(BattleInput input, out PreparedBattleV1 prep) => prepared.TryGetValue(input, out prep);
        internal string PresetName => ActiveTransition?.Title ?? Presets[Current.PresetIndex];
        int lastPreset;

        internal BattleSession(UnitCatalog catalog, CultivationV1Catalog data)
        {
            Catalog = catalog;
            SandboxRules = RuleSetFactory.CreateCultivationV1(data);
            Roster = catalog.Keys.Where(id => data.Pets.ContainsKey(id) &&
                data.Pets[id].OfficialPetId == catalog[id].OfficialPetId).OrderBy(id => id).ToArray();
            ApplyPreset(0);
        }

        internal PetTrialRequest Trial { get; private set; }

        internal BattleInput StartTrial(PetTrialRequest request, PlayerSaveProfile save)
        {
            Trial = request;
            var battle = PetTrialService.Build(request, save, Catalog, SandboxRules);
            var input = battle.Carrier;
            prepared.Clear();
            prepared[input] = battle;
            Current.Mode = BattleMode.PetTrial;
            Current.EnableDebugTools = false;
            Current.FormationA = Array.IndexOf(FormationCodes, input.TeamA.Formation);
            Current.FormationB = Array.IndexOf(FormationCodes, input.TeamB.Formation);
            Fill(input.TeamA, Current.TeamA);
            Fill(input.TeamB, Current.TeamB);
            return input;

            static void Fill(TeamSpec team, int[] slots)
            {
                Array.Clear(slots, 0, slots.Length);
                foreach (var member in team.Members) slots[member.Slot - 1] = member.UnitId;
            }
        }

        internal BattleInput StartCampaign(BattleTransitionRequest request)
        {
            prepared.Clear();
            var flow = GameFlowManager.Instance;
            BattleInput input;
            if (request.IsPrologueVision)
            {
                var visionCatalog = Catalog;
                string visionPath = System.IO.Path.Combine(UnityEngine.Application.dataPath, "_Project", "Configs", "prologue-vision-roster.json");
                if (System.IO.File.Exists(visionPath))
                    visionCatalog = CatalogReader.Merge(Catalog, System.IO.File.ReadAllText(visionPath));
                // The showcase sequence (five opening supers, rooted boss, tuned killing HP) is
                // fully data-driven in the Vision roster JSON and BuildPrologueVisionInput.
                input = BattleSaveBridge.BuildPrologueVisionInput(visionCatalog, legacyRules, request.Seed);
            }
            else
            {
                var v1data = flow.CultivationV1;
                if (BattleSaveBridge.CanRunV1(flow.ActiveSave, v1data, Catalog, request.TeamAUnitIds, request.TeamBUnitIds))
                {
                    var v1 = RuleSetFactory.CreateCultivationV1(v1data);
                    var prep = BattleSaveBridge.BuildCampaignV1(flow.ActiveSave, Catalog, v1, flow.ProgressionConfig,
                        request.FormationA, request.FormationB, request.TeamAPetInstanceIds, request.TeamAUnitIds,
                        request.TeamBUnitIds, request.TeamBLevels, request.Seed, request.TeamBIsBoss, request.TeamBBossHpMultiplierBP,
                        request.TeamALevels, request.IsTrialDuel, request.TeamBBossAttackMultiplierBP,
                        new BattleOptionsV1
                        {
                            RoundLimitOverride = request.RoundLimitOverride,
                            SurviveWinOnRoundLimit = request.SurviveWinOnRoundLimit
                        },
                        request.TeamAExtraDamageBp, request.TeamBFixedMaxHp, request.TeamBInitialHp);
                    input = prep.Carrier;
                    prepared[input] = prep;
                }
                else
                {
                    input = BattleSaveBridge.BuildCampaignInput(flow.ActiveSave, Catalog, legacyRules, flow.ProgressionConfig,
                        request.FormationA, request.FormationB, request.TeamAPetInstanceIds, request.TeamAUnitIds,
                        request.TeamBUnitIds, request.TeamBLevels, request.Seed, flow.Cultivation,
                        request.TeamBIsBoss, request.TeamBBossHpMultiplierBP,
                        request.TeamALevels, request.IsTrialDuel);
                }
            }
            ActiveTransition = request;
            campaign = new BattleLaunchConfig
            {
                Mode = BattleMode.Campaign, Seed = request.Seed,
                FormationA = Math.Max(0, Array.IndexOf(FormationCodes, request.FormationA)),
                FormationB = Math.Max(0, Array.IndexOf(FormationCodes, request.FormationB))
            };
            foreach (var member in input.TeamA.Members) campaign.TeamA[member.Slot - 1] = member.UnitId;
            foreach (var member in input.TeamB.Members) campaign.TeamB[member.Slot - 1] = member.UnitId;
            return input;
        }

        internal void EndCampaign()
        {
            campaign = null;
            ActiveTransition = null;
            LastLaunchedInput = null;
            prepared.Clear();
        }

        internal void ApplyPreset(int index)
        {
            if ((uint)index >= Presets.Length) throw new ArgumentOutOfRangeException(nameof(index));
            Current.Mode = BattleMode.Standard;
            Current.PresetIndex = index;
            Current.FormationA = index == 2 ? 2 : 1;
            Current.FormationB = 0;
            var a = index == 2 ? new[] { 1004, 0, 0, 0, 0 } : new[] { 1004, 1005, 1003, 1002, 1001 };
            var b = index == 0 ? new[] { 1008, 1007, 1006, 1009, 1010 } : new[] { index == 1 ? 9001 : 9002, 0, 0, 0, 0 };
            a.CopyTo(Current.TeamA, 0);
            b.CopyTo(Current.TeamB, 0);
        }

        internal void CyclePreset() => ApplyPreset((Current.PresetIndex + 1) % Presets.Length);

        internal void RotateFormation(Side side)
        {
            Current.Mode = BattleMode.CustomSandbox;
            if (side == Side.A) Current.FormationA = (Current.FormationA + 1) % FormationCodes.Length;
            else Current.FormationB = (Current.FormationB + 1) % FormationCodes.Length;
        }

        internal void CycleSlot(Side side, int slot)
        {
            var team = side == Side.A ? Current.TeamA : Current.TeamB;
            int next = Array.IndexOf(Roster, team[slot - 1]) + 1;
            team[slot - 1] = next == Roster.Length && team.Count(id => id != 0) > 1 ? 0 : Roster[next % Roster.Length];
            Current.Mode = BattleMode.CustomSandbox;
        }

        internal BattleInput BuildBattleInput(uint? overrideSeed = null)
        {
            TeamSpec Team(int formation, int[] ids) => new TeamSpec(FormationCodes[formation], ids
                .Select((id, i) => new UnitSpec(i + 1, id)).Where(member => member.UnitId != 0).ToArray());
            var enemies = Current.TeamB;
            bool soloBoss = (Current.PresetIndex, enemies[0]) is (1, 9001) or (2, 9002)
                && enemies.Skip(1).All(id => id == 0);
            var teamB = soloBoss
                ? new TeamSpec(FormationCodes[Current.FormationB],
                    new UnitSpec(1, enemies[0], isBossEncounter: true, bossHpMultiplierBP: 25000))
                : Team(Current.FormationB, enemies);
            var raw = new BattleInput(Team(Current.FormationA, Current.TeamA), teamB, Rules, Catalog, overrideSeed ?? Current.Seed);
            var prep = BattleSaveBridge.BuildSandboxV1(raw, SandboxRules);
            foreach (var stale in prepared.Keys.Where(i => i != LastLaunchedInput).ToArray()) prepared.Remove(stale);
            prepared[prep.Carrier] = prep;
            return prep.Carrier;
        }

        // Previewing edits must never replace the replay snapshot.
        internal void RecordLaunch(BattleInput input)
        {
            LastLaunchedInput = input;
            lastPreset = Current.PresetIndex;
            Current.Seed = input.Seed;
        }

        internal void RestoreLastLaunched()
        {
            if (LastLaunchedInput == null) return;
            int Restore(TeamSpec spec, int[] team)
            {
                Array.Clear(team, 0, team.Length);
                foreach (var member in spec.Members) team[member.Slot - 1] = member.UnitId;
                return Array.IndexOf(FormationCodes, spec.Formation);
            }
            Current.FormationA = Restore(LastLaunchedInput.TeamA, Current.TeamA);
            Current.FormationB = Restore(LastLaunchedInput.TeamB, Current.TeamB);
            Current.PresetIndex = lastPreset;
            Current.Seed = LastLaunchedInput.Seed;
            Current.Mode = BattleMode.Replay;
        }

        internal BattleResultSummary ComputeSummary(BattleInput input, IReadOnlyList<BattleEvent> events)
        {
            var opening = (Opening)events[0].Payload;
            var end = events[events.Count - 1];
            var outcome = (Outcome)end.Payload;
            var result = new BattleResultSummary
            {
                Winner = outcome.Winner, EndReason = outcome.Reason, Rounds = end.Round, Seed = input.Seed,
                PresetName = !IsCampaign && input == LastLaunchedInput ? Presets[lastPreset] : PresetName,
                TeamATotal = input.TeamA.Members.Count, TeamBTotal = input.TeamB.Members.Count
            };
            var dead = new HashSet<string>();
            var contributions = opening.Units.ToDictionary(unit => unit.Id, _ => 0L);
            foreach (var entry in events)
            {
                switch (entry.Kind)
                {
                    case EventKind.Died: dead.Add(entry.TargetId); break;
                    case EventKind.Revived:
                        dead.Remove(entry.TargetId);
                        goto case EventKind.HealResolved;
                    case EventKind.HealResolved:
                        var heal = (Change)entry.Payload;
                        contributions[entry.SourceId] += heal.After - heal.Before;
                        break;
                    case EventKind.DotDamageResolved:
                    case EventKind.DamageResolved:
                        int loss = entry.Payload is DotDamage dot ? dot.Loss : ((Damage)entry.Payload).Loss;
                        contributions[entry.SourceId] += loss;
                        if (entry.SourceId[0] == 'A') result.TeamATotalDamage += loss;
                        else result.TeamBTotalDamage += loss;
                        break;
                }
            }
            result.TeamAAlive = result.TeamATotal - dead.Count(id => id[0] == 'A');
            result.TeamBAlive = result.TeamBTotal - dead.Count(id => id[0] == 'B');
            var mvp = opening.Units.OrderByDescending(unit => contributions[unit.Id]).First();
            result.MvpTemplateId = mvp.TemplateId;
            result.MvpUnitName = input.Catalog[mvp.TemplateId].Name;
            result.MvpSide = mvp.Id[0] == 'A' ? Side.A : Side.B;
            result.MvpDamage = contributions[mvp.Id];
            return result;
        }
    }
}
