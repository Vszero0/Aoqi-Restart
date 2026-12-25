using System.Collections.Generic;
using Aoqi.Core;
using static Aoqi.Data.PetProgressionService;

namespace Aoqi.Data
{
    public static class BattleSaveBridge
    {
        public static BattleInput BuildCampaignInput(PlayerSaveProfile save, UnitCatalog catalog, RuleSet rules,
            PetProgressionConfig cfg, string formationA, string formationB, IReadOnlyList<string> teamAPetInstanceIds,
            IReadOnlyList<int> teamAUnitIds, IReadOnlyList<int> teamBUnitIds, IReadOnlyList<int> teamBLevels, uint seed,
            CultivationConfigs cultivation = null, IReadOnlyList<bool> teamBIsBoss = null,
            IReadOnlyList<int> teamBBossHpMultiplierBP = null)
        {
            // Le Fei's scripted battles use level-scaled stats so random talents cannot change the lesson.
            bool tutorial = save.PrologueStep is PrologueStep.FirstBattleWin or PrologueStep.SecondBattleLose
                or PrologueStep.RematchAndGraduate;
            var allies = new List<UnitSpec>();
            var enemies = new List<UnitSpec>();
            for (int i = 0; i < teamAUnitIds.Count; i++)
            {
                var pet = save.FindPet(teamAPetInstanceIds[i]);
                int id = pet?.UnitId ?? teamAUnitIds[i];
                if (id == 0 || pet?.CurrentHp == 0) continue;
                int scale = pet == null ? 10000 : ComputeStatScaleBP(cfg, id, pet.Level);
                int? hp = pet != null && pet.CurrentHp < pet.MaxHp ? pet.CurrentHp : null;
                var stats = tutorial || pet == null ? null : PetStatCalculator.Compute(save, pet, catalog, cfg, cultivation);
                allies.Add(new UnitSpec(i + 1, id, statScaleBP: scale, initialHp: hp, finalStats: stats?.FinalStats,
                    rateBonusesBP: stats?.RateBonusesBP ?? default, startingMomentumBonus: stats?.StartingMomentumBonus ?? 0));
            }
            for (int i = 0; i < teamBUnitIds.Count; i++)
            {
                int id = teamBUnitIds[i];
                if (id == 0) continue;
                int level = EnemyLevel(cfg, id, teamBLevels, i);
                bool isBoss = i < teamBIsBoss?.Count && teamBIsBoss[i];
                int hpMultiplier = isBoss && i < teamBBossHpMultiplierBP?.Count ? teamBBossHpMultiplierBP[i] : 10000;
                enemies.Add(new UnitSpec(i + 1, id, statScaleBP: ComputeStatScaleBP(cfg, id, level),
                    isBossEncounter: isBoss, bossHpMultiplierBP: hpMultiplier));
            }
            return new BattleInput(new TeamSpec(formationA, allies.ToArray()), new TeamSpec(formationB, enemies.ToArray()),
                rules, catalog, seed);
        }

        public static BattleInput BuildPrologueVisionInput(UnitCatalog catalog, RuleSet rules, uint seed = 20120427)
        {
            // God-Evo Five Kings (9901..9905) all open at 100 Qi vs Giant Boss Shadow Emperor (9906).
            var kings = new[]
            {
                new UnitSpec(1, 9904, startingMomentumBonus: 50),
                new UnitSpec(2, 9905, startingMomentumBonus: 50),
                new UnitSpec(3, 9903, startingMomentumBonus: 50),
                new UnitSpec(4, 9902, startingMomentumBonus: 50),
                new UnitSpec(5, 9901, startingMomentumBonus: 50)
            };
            var giantBoss = new[]
            {
                new UnitSpec(2, 9906, isBossEncounter: true, bossHpMultiplierBP: 52000)
            };
            return new BattleInput(new TeamSpec("P", kings), new TeamSpec("G", giantBoss), rules, catalog, seed);
        }

        public static (int practiceUnitId, int counterUnitId) GetPrologueMatchup(int starterUnitId) =>
            ClassicStarterIds.Normalize(starterUnitId) switch
            {
                ClassicStarterIds.XiaoKu => (ClassicStarterIds.XiaoLan, 56),
                ClassicStarterIds.XiaoLan => (ClassicStarterIds.XiaoBao, 25),
                _ => (ClassicStarterIds.XiaoKu, 13)
            };

        public static bool IsPrologueFormationReady(PlayerSaveProfile save)
        {
            if (save == null) return false;
            var deployed = save.GetDeployedPets();
            int pigSlot = -1, starterSlot = -1;
            foreach (var (slot, pet) in deployed)
            {
                if (pet.UnitId == 28) pigSlot = slot;
                else if (pet.UnitId == save.StarterUnitId || ClassicStarterIds.IsValid(pet.UnitId)) starterSlot = slot;
            }
            return pigSlot >= 0 && pigSlot <= 2 && starterSlot >= 3;
        }

        public static Dictionary<string, int> ExtractRemainingHp(IReadOnlyList<BattleEvent> events,
            IReadOnlyList<string> teamAInstanceIds)
        {
            var hp = new Dictionary<string, int>();
            foreach (var unit in ((Opening)events[0].Payload).Units)
            {
                if (unit.Id[0] != 'A') continue;
                string id = teamAInstanceIds[unit.Id[1] - '1'];
                if (!string.IsNullOrEmpty(id)) hp[id] = unit.Hp;
            }
            foreach (var entry in events)
            {
                if (entry.TargetId == null || entry.TargetId[0] != 'A') continue;
                string id = teamAInstanceIds[entry.TargetId[1] - '1'];
                if (string.IsNullOrEmpty(id)) continue;
                switch (entry.Kind)
                {
                    case EventKind.DamageResolved: hp[id] = ((Damage)entry.Payload).After; break;
                    case EventKind.DotDamageResolved: hp[id] = ((DotDamage)entry.Payload).After; break;
                    case EventKind.HealResolved:
                    case EventKind.Revived: hp[id] = ((Change)entry.Payload).After; break;
                    case EventKind.LethalPrevented: hp[id] = (int)entry.Payload; break;
                    case EventKind.Died: hp[id] = 0; break;
                }
            }
            return hp;
        }
    }
}
