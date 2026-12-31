using System.Collections.Generic;
using Aoqi.Core;
using static Aoqi.Data.PetProgressionService;

namespace Aoqi.Data
{
    public static partial class BattleSaveBridge
    {
        public static BattleInput BuildCampaignInput(PlayerSaveProfile save, UnitCatalog catalog, RuleSet rules,
            PetProgressionConfig cfg, string formationA, string formationB, IReadOnlyList<string> teamAPetInstanceIds,
            IReadOnlyList<int> teamAUnitIds, IReadOnlyList<int> teamBUnitIds, IReadOnlyList<int> teamBLevels, uint seed,
            CultivationConfigs cultivation = null, IReadOnlyList<bool> teamBIsBoss = null,
            IReadOnlyList<int> teamBBossHpMultiplierBP = null,
            IReadOnlyList<int> teamALevels = null, bool isTrialDuel = false)
        {
            // Le Fei's scripted battles use level-scaled stats so random talents cannot change the lesson.
            bool tutorial = save.PrologueStep is PrologueStep.FirstBattleWin or PrologueStep.SecondBattleLose
                or PrologueStep.RematchAndGraduate;
            var allies = new List<UnitSpec>();
            var enemies = new List<UnitSpec>();
            for (int i = 0; i < teamAUnitIds.Count; i++)
            {
                if (isTrialDuel)
                {
                    int unit = teamAUnitIds[i];
                    if (unit == 0) continue;
                    int levelA = teamALevels[i];
                    allies.Add(new UnitSpec(i + 1, unit, statScaleBP: ComputeStatScaleBP(cfg, unit, levelA)));
                    continue;
                }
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
            // Scripted showcase: the God-Evo Five Kings (9901..9905) all open at 100 Qi, so their
            // very first action is each one's super. Shadow Emperor (9906) is rooted by its
            // BattleStart stun passive and skips its only turn; its HP multiplier (168000 HP at the
            // fixed seed) leaves ~55.7k for Noah's closing 56.8k super, so the sequence is exactly
            // five king supers -> the fifth super kills the Boss -> Victory in round 1.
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
                new UnitSpec(2, 9906, isBossEncounter: true, bossHpMultiplierBP: 76364)
            };
            return new BattleInput(new TeamSpec("P", kings), new TeamSpec("G", giantBoss), rules, catalog, seed);
        }

        public static (int practiceUnitId, int counterUnitId) GetPrologueMatchup(int starterUnitId) =>
            ClassicStarterIds.Normalize(starterUnitId) switch
            {
                ClassicStarterIds.XiaoKu => (ClassicStarterIds.XiaoLan, ClassicStarterIds.XiaoBao),
                ClassicStarterIds.XiaoLan => (ClassicStarterIds.XiaoBao, ClassicStarterIds.XiaoKu),
                _ => (ClassicStarterIds.XiaoKu, ClassicStarterIds.XiaoLan)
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
            if (pigSlot < 0 || starterSlot < 0) return false;

            // Real Aoqi nine-grid tanking: Pig must be in a strictly forward column AND on the same row
            // (or higher-priority row) so enemy attacks always hit Pig before Starter!
            var rules = RuleSetFactory.CreateFiveKingsV1();
            string fid = string.IsNullOrEmpty(save.Tactics?.ActiveFormationId) ? "P" : save.Tactics.ActiveFormationId;
            if (!rules.Formations.TryGetValue(fid, out var formation))
                formation = rules.Formations["P"];

            int pigCell = formation.Cells[pigSlot];
            int starterCell = formation.Cells[starterSlot];
            int pigRow = (pigCell - 1) / 3, pigCol = (pigCell - 1) % 3;
            int starterRow = (starterCell - 1) / 3, starterCol = (starterCell - 1) % 3;
            return pigCol < starterCol && pigRow <= starterRow;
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
