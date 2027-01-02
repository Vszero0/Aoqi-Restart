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
        public TeamV1 TeamA, TeamB;

        // Entry HP is scaled down with integer division. Map the live fraction back to
        // personal HP with ceiling so an untouched pet never loses a point on entry.
        public Dictionary<string,int> ExtractCampaignHp()
        {
            return Result.Units.Where(u => u.Side == Side.A).ToDictionary(u => u.Entry.InstanceId,
                u => u.Alive ? (int)(((long)u.Hp * u.Entry.PersonalMaxHp + u.MaxHp - 1) / u.MaxHp) : 0);
        }
    }

    public static partial class BattleSaveBridge
    {
        // Default campaign entry: build both teams from the v1 snapshot, run the 625-cell matrix
        // engine with all 36 potentials, then adapt the result into the legacy presentation stream.
        public static PreparedBattleV1 BuildCampaignV1(PlayerSaveProfile save, UnitCatalog catalog,
            BattleRuleSetV1 v1, PetProgressionConfig cfg, string formationA, string formationB,
            IReadOnlyList<string> teamAPetInstanceIds, IReadOnlyList<int> teamAUnitIds,
            IReadOnlyList<int> teamBUnitIds, IReadOnlyList<int> teamBLevels, uint seed,
            IReadOnlyList<bool> teamBIsBoss = null, IReadOnlyList<int> teamBBossHpMultiplierBP = null,
            IReadOnlyList<int> teamALevels = null, bool isTrialDuel = false,
            IReadOnlyList<int> teamBBossAttackMultiplierBP = null, BattleOptionsV1 options = default,
            int teamAExtraDamageBp = 0, IReadOnlyList<int> teamBFixedMaxHp = null, IReadOnlyList<int> teamBInitialHp = null)
        {
            var data = v1.Data;
            var cellsA = data.FormationCells[formationA];
            var cellsB = data.FormationCells[formationB];
            var deployA = new List<DeploymentV1>();
            var carrierA = new List<UnitSpec>();
            for (int i = 0; i < teamAUnitIds.Count; i++)
            {
                if (isTrialDuel)
                {
                    int unit = teamAUnitIds[i];
                    if (unit == 0) continue;
                    int levelA = teamALevels[i];
                    var allySpec = new UnitSpec(i + 1, unit);
                    carrierA.Add(allySpec);
                    deployA.Add(Synthetic(data, catalog, allySpec, cellsA[i], levelA, "a"));
                    continue;
                }
                var pet = save.FindPet(teamAPetInstanceIds[i]);
                int id = pet?.UnitId ?? teamAUnitIds[i];
                if (id == 0 || pet == null || pet.CurrentHp == 0) continue;
                var snapshot = PetStatCalculatorV1.ComputeFromSave(data, save, pet.InstanceId);
                var (extraCrit, extraDodge, extraDamage) = id == ChallengeCoreService.DiShiTianUnitId
                    ? ChallengeCoreService.GetDiShiTianBattleSkillBonus(save) : (0, 0, 0);
                deployA.Add(new DeploymentV1
                {
                    Cell = cellsA[i], Pet = snapshot, Hp = Math.Min(pet.CurrentHp, snapshot.Final[6]),
                    Normal = MapSkill(catalog[id], false), Super = MapSkill(catalog[id], true),
                    ExtraCritBp = extraCrit, ExtraDodgeBp = extraDodge, ExtraDamageBp = extraDamage + Math.Max(0, teamAExtraDamageBp)
                });
                carrierA.Add(new UnitSpec(i + 1, id));
            }
            var deployB = new List<DeploymentV1>();
            var carrierB = new List<UnitSpec>();
            for (int i = 0; i < teamBUnitIds.Count; i++)
            {
                int id = teamBUnitIds[i];
                if (id == 0) continue;
                int level = PetProgressionService.EnemyLevel(cfg, id, teamBLevels, i);
                bool isBoss = i < teamBIsBoss?.Count && teamBIsBoss[i];
                int hpScale = isBoss && i < teamBBossHpMultiplierBP?.Count ? teamBBossHpMultiplierBP[i] : 10000;
                int atkScale = isBoss && i < teamBBossAttackMultiplierBP?.Count && teamBBossAttackMultiplierBP[i] > 0
                    ? teamBBossAttackMultiplierBP[i] : 10000;
                var enemy = new UnitSpec(i + 1, id, isBossEncounter: isBoss, bossHpMultiplierBP: hpScale);
                var dep = Synthetic(data, catalog, enemy, cellsB[i], level, "e");
                if (isBoss)
                {
                    dep.AttackScaleBp = atkScale;
                    if (teamBFixedMaxHp != null && i < teamBFixedMaxHp.Count && teamBFixedMaxHp[i] > 0)
                        dep.FixedMaxHp = teamBFixedMaxHp[i];
                    if (teamBInitialHp != null && i < teamBInitialHp.Count && teamBInitialHp[i] > 0)
                        dep.FixedInitialHp = teamBInitialHp[i];
                }
                deployB.Add(dep);
                carrierB.Add(enemy);
            }
            var teamA = BuildTeamV1(v1, formationA, deployA, save.GetFormationLevel(formationA));
            var teamB = BuildTeamV1(v1, formationB, deployB, FormationSaveData.DefaultFormationLevel);
            var carrier = new BattleInput(new TeamSpec(formationA, carrierA.ToArray()),
                new TeamSpec(formationB, carrierB.ToArray()), v1.Rules, catalog, seed);
            return PrepareV1(carrier, v1, teamA, teamB, options);
        }

        internal static PreparedBattleV1 PrepareV1(BattleInput carrier, BattleRuleSetV1 v1, TeamV1 teamA, TeamV1 teamB,
            BattleOptionsV1 options = default)
        {
            var data = v1.Data;
            var catalog = carrier.Catalog;
            var result = v1.RunWithPotentials(teamA, teamB, carrier.Seed, options);
            var heroes = new List<HeroActivation>();
            AddHero(Side.A, teamA);
            AddHero(Side.B, teamB);
            return new PreparedBattleV1
            {
                Carrier = carrier, Result = result, Rules = v1, TeamA = teamA, TeamB = teamB,
                Events = BattleV1Compat.Adapt(result, carrier, heroes, data.PotentialName)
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

        internal static SkillV1 MapSkill(UnitTemplate unit, bool super) => ClassicSkillBook.Resolve(unit, super);

        internal static SkillV1 MapSkill(Skill skill) => ClassicSkillBook.FromEffects(skill);

        public static bool CanRunV1(PlayerSaveProfile save, CultivationV1Catalog data, UnitCatalog catalog,
            IReadOnlyList<int> teamAUnitIds, IReadOnlyList<int> teamBUnitIds)
        {
            if (data == null || save == null) return false;
            if (save.PrologueStep is PrologueStep.FirstBattleWin or PrologueStep.SecondBattleLose or PrologueStep.RematchAndGraduate)
                return false;
            return teamAUnitIds.Concat(teamBUnitIds).Where(id => id != 0)
                .All(id => HasTemplate(data, catalog, id));
        }

        static bool HasTemplate(CultivationV1Catalog data, UnitCatalog catalog, int id) =>
            data.Pets.TryGetValue(id, out var pet) && catalog.TryGetValue(id, out var unit)
            && (unit.OfficialPetId ?? id) == pet.OfficialPetId;

        static readonly Stat[] PanelStats = { Stat.PAtk, Stat.PDef, Stat.MAtk, Stat.MDef, Stat.SAtk, Stat.SDef, Stat.Hp, Stat.Speed };
        static readonly string[] PanelStatNames = { "物攻", "物防", "魔攻", "魔防", "超攻", "超防", "生命", "速度" };

        // Formation/tactics preview: a full-HP v1 team for the saved formation, exposing personal
        // power, hero increment and bonus-adjusted entry panel without running a battle.
        public static TeamV1 BuildPreviewTeamV1(PlayerSaveProfile save, UnitCatalog catalog,
            BattleRuleSetV1 v1, string formation, bool bossTactics = false)
        {
            var data = v1.Data;
            if (save == null || catalog == null || !data.FormationCells.ContainsKey(formation)) return null;
            var cells = data.FormationCells[formation];
            var slots = save.GetFormationSlots(formation, bossTactics);
            var deploy = new List<DeploymentV1>();
            for (int i = 0; i < slots.Length && i < cells.Length; i++)
            {
                var pet = save.FindPet(slots[i]);
                if (pet == null || !PlayerSaveProfile.IsActiveBagZone(pet.StorageZone)
                    || !HasTemplate(data, catalog, pet.UnitId)) continue;
                var snapshot = PetStatCalculatorV1.ComputeFromSave(data, save, pet.InstanceId);
                var (extraCrit, extraDodge, extraDamage) = pet.UnitId == ChallengeCoreService.DiShiTianUnitId
                    ? ChallengeCoreService.GetDiShiTianBattleSkillBonus(save) : (0, 0, 0);
                deploy.Add(new DeploymentV1
                {
                    Cell = cells[i], Pet = snapshot, Hp = snapshot.Final[6],
                    Normal = MapSkill(catalog[pet.UnitId], false), Super = MapSkill(catalog[pet.UnitId], true),
                    ExtraCritBp = extraCrit, ExtraDodgeBp = extraDodge, ExtraDamageBp = extraDamage
                });
            }
            return deploy.Count == 0 ? null : BuildTeamV1(v1, formation, deploy, save.GetFormationLevel(formation));
        }

        static readonly Stat[] FormationBonusStats =
        {
            Stat.PAtk, Stat.PDef, Stat.MAtk, Stat.MDef, Stat.SAtk, Stat.SDef, Stat.Hp, Stat.Speed,
            Stat.Block, Stat.Crit, Stat.Dodge, Stat.Hit
        };
        static readonly string[] FormationBonusNames =
        {
            "物攻", "物防", "魔攻", "魔防", "超攻", "超防", "生命", "速度",
            "格挡率", "暴击率", "闪避率", "命中率"
        };

        public static string FormationBonusText(BattleRuleSetV1 v1, string formation)
        {
            if (v1 == null || !v1.Rules.Formations.TryGetValue(formation, out var form)) return "";
            static string Pct(int bp) => bp % 100 == 0 ? (bp / 100).ToString() : (bp / 100.0).ToString("0.#");

            // Match official compact labels for multi-stat formations (Miracle Q / Wisdom W).
            int firstBase = form.Modifier(FormationBonusStats[0]);
            bool allBaseSame = firstBase > 0;
            for (int i = 1; i < 8 && allBaseSame; i++)
                allBaseSame = form.Modifier(FormationBonusStats[i]) == firstBase;
            bool anyRate = false;
            for (int i = 8; i < FormationBonusStats.Length; i++)
                if (form.Modifier(FormationBonusStats[i]) != 0) { anyRate = true; break; }
            if (allBaseSame && !anyRate) return $"全属性+{Pct(firstBase)}%";

            int crit = form.Modifier(Stat.Crit), dodge = form.Modifier(Stat.Dodge);
            if (crit > 0 && crit == dodge && form.Modifier(Stat.Block) == 0 && form.Modifier(Stat.Hit) == 0)
            {
                bool anyBase = false;
                for (int i = 0; i < 8; i++)
                    if (form.Modifier(FormationBonusStats[i]) != 0) { anyBase = true; break; }
                if (!anyBase) return $"暴击/闪避+{Pct(crit)}%";
            }

            var parts = new List<string>();
            for (int i = 0; i < FormationBonusStats.Length; i++)
            {
                int bp = form.Modifier(FormationBonusStats[i]);
                if (bp == 0) continue;
                parts.Add($"{FormationBonusNames[i]}+{Pct(bp)}%");
            }
            return parts.Count == 0 ? "无加成" : string.Join("  ", parts);
        }

        internal static DeploymentV1 Synthetic(CultivationV1Catalog data, UnitCatalog catalog, UnitSpec member,
            int cell, int level, string prefix)
        {
            int id = member.UnitId;
            var template = data.Pets[id];
            var pet = new OwnedPetInstance
            {
                InstanceId = prefix + (member.Slot - 1) + "_" + id, UnitId = id,
                Level = Math.Clamp(level, 1, template.MaxLevel),
                TalentValues = Enumerable.Repeat(15, 8).ToArray(), BoundPotentialId = template.RecPotential
            };
            var snapshot = PetStatCalculatorV1.Compute(data, pet, preBattleVigour: member.StartingMomentumBonus);
            return new DeploymentV1
            {
                Cell = cell, Pet = snapshot, Hp = member.InitialHp,
                Encounter = member.IsBossEncounter ? EncounterV1.Boss : EncounterV1.Standard,
                HpScaleBp = member.IsBossEncounter ? member.BossHpMultiplierBP : 10000,
                Normal = MapSkill(catalog[id], false), Super = MapSkill(catalog[id], true)
            };
        }

        // Sandbox and formation preview share the same full-HP, save-independent team.
        public static PreparedBattleV1 BuildSandboxV1(BattleInput input, BattleRuleSetV1 v1, int level = 100)
        {
            var carrier = new BattleInput(input.TeamA, input.TeamB, v1.Rules, input.Catalog, input.Seed);
            TeamV1 Build(TeamSpec team)
            {
                var cells = v1.Data.FormationCells[team.Formation];
                return BuildTeamV1(v1, team.Formation, team.Members.Where(x => x.UnitId != 0)
                    .Select(x => Synthetic(v1.Data, input.Catalog, x, cells[x.Slot - 1], level, "s")));
            }
            return PrepareV1(carrier, v1, Build(input.TeamA), Build(input.TeamB));
        }

        public static TeamV1 BuildSandboxTeamV1(UnitCatalog catalog, BattleRuleSetV1 v1, string formation,
            IReadOnlyList<int> unitIds, int level = 100)
        {
            var data = v1.Data;
            if (catalog == null || !data.FormationCells.ContainsKey(formation)) return null;
            var cells = data.FormationCells[formation];
            var deploy = new List<DeploymentV1>();
            for (int i = 0; i < unitIds.Count && i < cells.Length; i++)
            {
                int id = unitIds[i];
                if (id == 0 || !HasTemplate(data, catalog, id)) continue;
                deploy.Add(Synthetic(data, catalog, new UnitSpec(i + 1, id), cells[i], level, "s"));
            }
            return deploy.Count == 0 ? null : BuildTeamV1(v1, formation, deploy, FormationSaveData.DefaultFormationLevel);
        }
    }
}
