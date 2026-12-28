using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;

namespace Aoqi.Data
{
    public sealed class PreparedBattleV1
    {
        public BattleInput Carrier;
        public IReadOnlyList<BattleEvent> Events;
        public ResultV1 Result;
        public BattleRuleSetV1 Rules;
    }

    public static partial class BattleSaveBridge
    {
        // Default campaign entry: build both teams from the v1 snapshot, run the 400-cell matrix
        // engine with all 36 potentials, then adapt the result into the legacy presentation stream.
        public static PreparedBattleV1 BuildCampaignV1(PlayerSaveProfile save, UnitCatalog catalog,
            BattleRuleSetV1 v1, PetProgressionConfig cfg, string formationA, string formationB,
            IReadOnlyList<string> teamAPetInstanceIds, IReadOnlyList<int> teamAUnitIds,
            IReadOnlyList<int> teamBUnitIds, IReadOnlyList<int> teamBLevels, uint seed,
            IReadOnlyList<bool> teamBIsBoss = null, IReadOnlyList<int> teamBBossHpMultiplierBP = null)
        {
            var data = v1.Data;
            var cellsA = data.FormationCells[formationA];
            var cellsB = data.FormationCells[formationB];
            var deployA = new List<DeploymentV1>();
            var carrierA = new List<UnitSpec>();
            for (int i = 0; i < teamAUnitIds.Count; i++)
            {
                var pet = save.FindPet(teamAPetInstanceIds[i]);
                int id = pet?.UnitId ?? teamAUnitIds[i];
                if (id == 0 || pet == null || pet.CurrentHp == 0 || !data.Pets.ContainsKey(id)) continue;
                var snapshot = PetStatCalculatorV1.ComputeFromSave(data, save, pet.InstanceId);
                deployA.Add(new DeploymentV1
                {
                    Cell = cellsA[i], Pet = snapshot, Hp = Math.Min(pet.CurrentHp, snapshot.Final[6]),
                    Normal = MapSkill(catalog[id].NormalSkill), Super = MapSkill(catalog[id].SuperSkill)
                });
                carrierA.Add(new UnitSpec(i + 1, id));
            }
            var deployB = new List<DeploymentV1>();
            var carrierB = new List<UnitSpec>();
            for (int i = 0; i < teamBUnitIds.Count; i++)
            {
                int id = teamBUnitIds[i];
                if (id == 0 || !data.Pets.ContainsKey(id)) continue;
                int level = PetProgressionService.EnemyLevel(cfg, id, teamBLevels, i);
                bool isBoss = i < teamBIsBoss?.Count && teamBIsBoss[i];
                int hpScale = isBoss && i < teamBBossHpMultiplierBP?.Count ? teamBBossHpMultiplierBP[i] : 10000;
                var enemy = new OwnedPetInstance
                {
                    InstanceId = "e" + i + "_" + id, UnitId = id, Level = Math.Max(1, Math.Min(level, data.Pets[id].MaxLevel)),
                    TalentValues = Enumerable.Repeat(15, 8).ToArray(), BoundPotentialId = data.Pets[id].RecPotential
                };
                var snapshot = PetStatCalculatorV1.Compute(data, enemy);
                deployB.Add(new DeploymentV1
                {
                    Cell = cellsB[i], Pet = snapshot, Encounter = isBoss ? EncounterV1.Boss : EncounterV1.Standard,
                    HpScaleBp = hpScale, Normal = MapSkill(catalog[id].NormalSkill), Super = MapSkill(catalog[id].SuperSkill)
                });
                carrierB.Add(new UnitSpec(i + 1, id));
            }
            var teamA = BuildTeamV1(v1, formationA, deployA);
            var teamB = BuildTeamV1(v1, formationB, deployB);
            var result = v1.RunWithPotentials(teamA, teamB, seed);
            var carrier = new BattleInput(new TeamSpec(formationA, carrierA.ToArray()),
                new TeamSpec(formationB, carrierB.ToArray()), v1.Rules, catalog, seed);
            var heroes = new List<HeroActivation>();
            AddHero(Side.A, teamA);
            AddHero(Side.B, teamB);
            return new PreparedBattleV1
            {
                Carrier = carrier, Result = result, Rules = v1,
                Events = BattleV1Compat.Adapt(result, carrier, heroes)
            };

            void AddHero(Side side, TeamV1 team)
            {
                if (team.HeroId == 0 || team.Leader == null) return;
                int captainId = team.Members.First(m => m.InstanceId == team.Leader).PetId;
                var def = catalog.ContainsKey(captainId) ? catalog[captainId].HeroSkill : null;
                var hero = data.Heroes[team.HeroId];
                int count = team.Members.Count(m => m.Hp > 0 && hero.Rules.Any(r => HeroAuraV1.Matches(
                    r.Condition, r.CP, data.Pets[m.PetId], v1.ElementIndex(data.Pets[m.PetId].Element) + 1, Array.Empty<string>())));
                heroes.Add(new HeroActivation(side, def?.Name ?? "英雄技" + team.HeroId,
                    def?.LoreDescription ?? "", def?.RequiredFaction ?? "", count));
            }
        }

        // Classic normal/super skills map to a single-power v1 skill; passives are not ported
        // because potentials are the v1 combat mechanism. AddBuff and hard control carry over.
        internal static SkillV1 MapSkill(Skill skill)
        {
            var primary = skill.Effects.FirstOrDefault(e => e.Type is Primitive.Damage or Primitive.Heal)
                ?? skill.Effects[0];
            var mapped = new SkillV1
            {
                Id = skill.Name, Target = primary.Target, PowerBp = primary.Value,
                Channel = primary.Type == Primitive.Heal
                    ? (primary.Stat == Stat.SAtk ? Channel.Super : Channel.Magic)
                    : primary.Channel
            };
            int hits = skill.Effects.Count(e => e.Type == Primitive.Damage);
            if (hits > 1)
            {
                mapped.Weights = new int[hits];
                for (int i = 0; i < hits; i++) mapped.Weights[i] = 10000 / hits;
                mapped.Weights[hits - 1] += 10000 - mapped.Weights.Sum();
            }
            mapped.Shield = skill.Effects.FirstOrDefault(e => e.Type == Primitive.Shield)?.Value ?? 0;
            var apply = new List<BuffV1>();
            int buffId = 1;
            foreach (var e in skill.Effects)
            {
                BuffV1 buff = null;
                if (e.Type == Primitive.AddBuff)
                    buff = new BuffV1 { Kind = e.Value >= 0 ? StatusV1.StatsUp : StatusV1.StatsDown, Value = Math.Abs(e.Value), Turns = e.Turns };
                else if (e.Type == Primitive.InflictStatus)
                    buff = e.Stat switch
                    {
                        Stat.Stun => new BuffV1 { Kind = StatusV1.Stun, Value = 1, Turns = e.Turns },
                        Stat.Sleep => new BuffV1 { Kind = StatusV1.Sleep, Value = 1, Turns = e.Turns },
                        Stat.Immune => new BuffV1 { Kind = StatusV1.Immunity, Value = 1, Turns = e.Turns },
                        Stat.Freeze => new BuffV1 { Kind = StatusV1.Freeze, Value = 1, Turns = e.Turns },
                        _ => null
                    };
                if (buff != null) { buff.Id = buffId++; apply.Add(buff); }
            }
            mapped.Apply = apply.ToArray();
            return mapped;
        }

        public static bool CanRunV1(PlayerSaveProfile save, CultivationV1Catalog data, UnitCatalog catalog,
            IReadOnlyList<int> teamAUnitIds, IReadOnlyList<int> teamBUnitIds)
        {
            if (data == null || save == null) return false;
            if (save.PrologueStep is PrologueStep.FirstBattleWin or PrologueStep.SecondBattleLose or PrologueStep.RematchAndGraduate)
                return false;
            return teamAUnitIds.Concat(teamBUnitIds).Where(id => id != 0)
                .All(id => data.Pets.ContainsKey(id) && catalog.ContainsKey(id));
        }

        static readonly Stat[] PanelStats = { Stat.PAtk, Stat.PDef, Stat.MAtk, Stat.MDef, Stat.SAtk, Stat.SDef, Stat.Hp, Stat.Speed };
        static readonly string[] PanelStatNames = { "物攻", "物防", "魔攻", "魔防", "超攻", "超防", "生命", "速度" };

        // Formation/tactics preview: a full-HP v1 team for the saved formation, exposing personal
        // power, hero increment and bonus-adjusted entry panel without running a battle.
        public static TeamV1 BuildPreviewTeamV1(PlayerSaveProfile save, UnitCatalog catalog,
            BattleRuleSetV1 v1, string formation)
        {
            var data = v1.Data;
            if (save == null || catalog == null || !data.FormationCells.ContainsKey(formation)) return null;
            var cells = data.FormationCells[formation];
            var slots = save.GetFormationSlots(formation);
            var deploy = new List<DeploymentV1>();
            for (int i = 0; i < slots.Length && i < cells.Length; i++)
            {
                var pet = save.FindPet(slots[i]);
                if (pet == null || pet.StorageZone != PetStorageZone.Bag
                    || !data.Pets.ContainsKey(pet.UnitId) || !catalog.ContainsKey(pet.UnitId)) continue;
                var snapshot = PetStatCalculatorV1.ComputeFromSave(data, save, pet.InstanceId);
                deploy.Add(new DeploymentV1
                {
                    Cell = cells[i], Pet = snapshot, Hp = snapshot.Final[6],
                    Normal = MapSkill(catalog[pet.UnitId].NormalSkill), Super = MapSkill(catalog[pet.UnitId].SuperSkill)
                });
            }
            return deploy.Count == 0 ? null : BuildTeamV1(v1, formation, deploy);
        }

        public static string FormationBonusText(BattleRuleSetV1 v1, string formation)
        {
            if (v1 == null || !v1.Rules.Formations.TryGetValue(formation, out var form)) return "";
            var parts = new List<string>();
            for (int i = 0; i < PanelStats.Length; i++)
            {
                int bp = form.Modifier(PanelStats[i]);
                if (bp == 0) continue;
                string pct = bp % 100 == 0 ? (bp / 100).ToString() : (bp / 100.0).ToString("0.#");
                parts.Add($"{PanelStatNames[i]}+{pct}%");
            }
            return parts.Count == 0 ? "无加成" : string.Join("  ", parts);
        }

        // Sandbox formation-setup preview: a synthetic full-HP v1 team at a fixed preview level,
        // exposing personal power + hero increment for the preset lineup (not the player's save).
        public static TeamV1 BuildSandboxTeamV1(UnitCatalog catalog, BattleRuleSetV1 v1, string formation,
            IReadOnlyList<int> unitIds, int level)
        {
            var data = v1.Data;
            if (catalog == null || !data.FormationCells.ContainsKey(formation)) return null;
            var cells = data.FormationCells[formation];
            var deploy = new List<DeploymentV1>();
            for (int i = 0; i < unitIds.Count && i < cells.Length; i++)
            {
                int id = unitIds[i];
                if (id == 0 || !data.Pets.ContainsKey(id) || !catalog.ContainsKey(id)) continue;
                var pet = new OwnedPetInstance
                {
                    InstanceId = "s" + i + "_" + id, UnitId = id,
                    Level = Math.Max(1, Math.Min(level, data.Pets[id].MaxLevel)),
                    TalentValues = Enumerable.Repeat(15, 8).ToArray(),
                    BoundPotentialId = data.Pets[id].RecPotential
                };
                var snapshot = PetStatCalculatorV1.Compute(data, pet);
                deploy.Add(new DeploymentV1
                {
                    Cell = cells[i], Pet = snapshot, Hp = snapshot.Final[6],
                    Normal = MapSkill(catalog[id].NormalSkill), Super = MapSkill(catalog[id].SuperSkill)
                });
            }
            return deploy.Count == 0 ? null : BuildTeamV1(v1, formation, deploy);
        }
    }
}