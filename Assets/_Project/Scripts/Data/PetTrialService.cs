using System;
using System.Linq;
using Aoqi.Core;

namespace Aoqi.Data
{
    public sealed class PetTrialRequest
    {
        public int UnitId, Scenario, Opponent;
        public string InstanceId;
        public uint Seed = 2013;
    }

    public sealed class PetTrialPreview
    {
        public int[] Allies, Enemies;
        public string FormationA, FormationB;
        public int Level, Power, FocusIndex;
    }

    // Never use a campaign transition for a trial. The only persistent input is an optional
    // read-only instance used to construct the same cultivation snapshot as a real battle.
    public static class PetTrialService
    {
        public static string ScenarioName(int scenario) => scenario switch
        {
            0 => "技能体验", 1 => "单挑擂台", 2 => "团队实战", 3 => "首领挑战",
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };

        public static int OpponentId(int scenario, int opponent) => (scenario, opponent) switch
        {
            (1, 0) => 1007, (1, 1) => 1008, (1, 2) => 1010,
            (3, 0) => 9001, (3, 1) => 9002,
            _ => throw new ArgumentOutOfRangeException(nameof(opponent))
        };

        static int FocusIndex(PetTrialRequest request, UnitCatalog catalog) => request.Scenario switch
        {
            0 or 3 => 1,
            1 => 0,
            2 => catalog[request.UnitId].Role switch
            {
                Role.肉盾 => 0,
                Role.利爪 => 1,
                Role.平衡 => 2,
                Role.射击 => 3,
                _ => 4
            },
            _ => throw new ArgumentOutOfRangeException(nameof(request.Scenario))
        };

        public static string FocusId(PetTrialRequest request, UnitCatalog catalog) =>
            "A" + (FocusIndex(request, catalog) + 1);

        public static PetTrialPreview Preview(PetTrialRequest request, PlayerSaveProfile save,
            UnitCatalog catalog, BattleRuleSetV1 rules) => Plan(request, save, catalog, rules, out _);

        static PetTrialPreview Plan(PetTrialRequest request, PlayerSaveProfile save, UnitCatalog catalog,
            BattleRuleSetV1 rules, out DeploymentV1 focus)
        {
            int id = request.UnitId;
            var p = new PetTrialPreview
            {
                FormationA = "M", FormationB = "P", FocusIndex = FocusIndex(request, catalog)
            };
            switch (request.Scenario)
            {
                case 0:
                case 3:
                    p.Allies = new[] { id == 1007 ? 15 : 1007, id, id == 3 ? 15 : 3 };
                    p.Enemies = request.Scenario == 0
                        ? new[] { 15, 1010, 9 }
                        : new[] { OpponentId(3, request.Opponent) };
                    break;
                case 1:
                    p.Allies = new[] { id };
                    p.Enemies = new[] { OpponentId(1, request.Opponent) };
                    // Same accuracy formation on both sides, without a physical/magical attack bias.
                    p.FormationA = p.FormationB = "H";
                    break;
                case 2:
                    p.Allies = new[] { 1004, 1005, 1003, 1002, 1001 };
                    p.Enemies = new[] { 1008, 1007, 1006, 1009, 1010 };
                    int duplicate = Array.IndexOf(p.Allies, id);
                    if (duplicate >= 0) p.Allies[duplicate] = p.Allies[p.FocusIndex];
                    p.Allies[p.FocusIndex] = id;
                    break;
            }
            int cell = rules.Data.FormationCells[p.FormationA][p.FocusIndex];
            if (string.IsNullOrEmpty(request.InstanceId))
            {
                focus = BattleSaveBridge.Synthetic(rules.Data, catalog, new UnitSpec(p.FocusIndex + 1, id),
                    cell, 100, "trialA");
            }
            else
            {
                var owned = save?.FindPet(request.InstanceId);
                if (owned == null || owned.UnitId != id || owned.StorageZone == PetStorageZone.Released)
                    throw new ArgumentException("请选择当前形态的已拥有精灵。");
                focus = new DeploymentV1
                {
                    Cell = cell, Pet = PetStatCalculatorV1.ComputeFromSave(rules.Data, save, owned.InstanceId),
                    Normal = BattleSaveBridge.MapSkill(catalog[id], false),
                    Super = BattleSaveBridge.MapSkill(catalog[id], true)
                };
            }
            p.Level = focus.Pet.Level;
            p.Power = focus.Pet.CurrentPower;
            return p;
        }

        public static PreparedBattleV1 Build(PetTrialRequest request, PlayerSaveProfile save, UnitCatalog catalog,
            BattleRuleSetV1 rules)
        {
            var p = Plan(request, save, catalog, rules, out var focus);
            var a = new TeamSpec(p.FormationA, p.Allies.Select((id, i) => new UnitSpec(i + 1, id)).ToArray());
            var b = new TeamSpec(p.FormationB, p.Enemies.Select((id, i) => request.Scenario == 3
                ? new UnitSpec(i + 1, id, isBossEncounter: true, bossHpMultiplierBP: 25000)
                : new UnitSpec(i + 1, id)).ToArray());

            TeamV1 Team(TeamSpec team)
            {
                var cells = rules.Data.FormationCells[team.Formation];
                // Null deployment HP means full health. Match synthetic units to the focus level.
                return BattleSaveBridge.BuildTeamV1(rules, team.Formation, team.Members.Select((m, i) =>
                    team == a && i == p.FocusIndex ? focus : BattleSaveBridge.Synthetic(rules.Data, catalog, m,
                        cells[i], p.Level, team == a ? "trialA" : "trialB")));
            }
            return BattleSaveBridge.PrepareV1(new BattleInput(a, b, rules.Rules, catalog, request.Seed),
                rules, Team(a), Team(b));
        }

        public static PetTrialReport Report(PetTrialRequest request, PreparedBattleV1 battle) =>
            PetTrialReport.Create(request.UnitId, battle);
    }
}
