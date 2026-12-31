using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class ChallengeAndGodElementTests
    {
        const string Root = "Assets/_Project/Configs/";
        static string Config(string file) => File.ReadAllText(Root + file + ".json");
        FiveKingChainConfig cfg;
        UnitCatalog catalog;
        CultivationV1Catalog data;
        BattleRuleSetV1 rules;
        PetProgressionConfig levels;
        CultivationConfigs items;

        [Test]
        public void ClassicPopupsLayout_HasAllSixOfficialPopupsAndChevronFrames()
        {
            var layout = JObject.Parse(Config("classic-popups-1to1-layout"));
            var popups = layout["popups"];
            foreach (var key in new[] { "pet_get", "pet_egg", "pet_evolve", "pet_hatch", "no_gold", "confirm" })
                Assert.IsNotNull(popups[key], key);
            Assert.AreEqual(8, popups["pet_evolve"]["oldStatRects"].Count());
            Assert.AreEqual(8, popups["pet_evolve"]["newStatRects"].Count());
            CollectionAssert.AreEqual(Enumerable.Range(0, 10).Select(i => $"chevron_{i:D2}.png"),
                layout["chevronFrames"].Values<string>());
        }

        [Test]
        public void FiveKingsMaps_HaveBidirectionalPortalsFromAoqiSquareToAxiuTower()
        {
            var maps = JObject.Parse(Config("world-maps"))["maps"].ToDictionary(m => (string)m["id"]);
            foreach (var id in new[] { "wuwangsquare", "axiutower" })
                Assert.IsTrue((bool)maps[id]["unlocked"], id);
            void Check(string from, string to) =>
                Assert.IsTrue(maps[from]["portals"].Any(p => (string)p["targetMapId"] == to), $"{from} -> {to}");
            Check("aoqi_square", "wuwangsquare");
            Check("wuwangsquare", "aoqi_square");
            Check("wuwangsquare", "axiutower");
            Check("axiutower", "wuwangsquare");
        }

        [OneTimeSetUp]
        public void Load()
        {
            cfg = ChallengeCoreService.ParseFiveKingChain(Config("challenges/xiuer-chain"));
            catalog = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(), Config("world-roster-overlay"),
                Config("evolution-roster-overlay"));
            data = CultivationV1Catalog.Load(Root + "cultivation-v1");
            rules = RuleSetFactory.CreateCultivationV1(data);
            levels = PetProgressionService.ParseConfig(Config("pet-progression"));
            items = CultivationConfigs.Parse(Config("stargod-classic"), Config("cultivation-items"));
        }

        [Test]
        public void GodAttributes_25x25MatrixMatchesOfficialRules()
        {
            var legacy = RuleSetFactory.CreateFiveKingsV1();
            int[,] gods =
            {
                { 10000, 15000, 5000, 10000, 10000 },
                { 5000, 10000, 15000, 10000, 10000 },
                { 15000, 5000, 10000, 10000, 10000 },
                { 10000, 10000, 10000, 10000, 15000 },
                { 10000, 10000, 10000, 15000, 10000 }
            };
            for (int a = 0; a < 25; a++)
            for (int b = 0; b < 25; b++)
            {
                if (a < 20 && b < 20) continue; // The two base-era tables have distinct coefficients.
                int expected = a < 20 ? 10000
                    : b < 20 ? 13000 : gods[a - 20, b - 20];
                Assert.AreEqual(expected, legacy.ElementMatrix[a][b]);
                Assert.AreEqual(expected, rules.ElementBp(((Element)a).ToString(), ((Element)b).ToString()));
            }
        }

        [Test]
        public void XiuErChain_AllStagesAndTrialDuelRunInBattleV1()
        {
            var save = new PlayerSaveProfile { Schema = 2 };
            var duel = cfg.AxiuGet;
            var a = duel.TrialTeamA.Single();
            var b = duel.EnemyTeamB.Single();
            ResultV1 Duel() => BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                duel.FormationA, duel.FormationB, null, new[] { a.UnitId }, new[] { b.UnitId },
                new[] { b.Level }, 2013, teamALevels: new[] { a.Level }, isTrialDuel: true).Result;
            var result = Duel();
            CollectionAssert.AreEquivalent(new[] { (511, 60), (600, 50) },
                result.Units.Select(x => (x.Entry.PetId, x.Entry.Level)));
            Assert.AreEqual(Winner.A, result.Outcome.Winner);
            static void SameReplay(ResultV1 first, ResultV1 second)
            {
                static System.Collections.IEnumerable Trace(ResultV1 battle) => battle.Events
                    .Select(e => (e.Kind, e.Source, e.Target, e.Amount, e.After, e.DrawCount));
                CollectionAssert.AreEqual(Trace(first), Trace(second));
            }
            SameReplay(result, Duel());
            var stages = cfg.XiuErTest.Stages;
            Assert.AreEqual(7, stages.Length);
            Assert.True(stages[4].Enemies.Any(x => x.UnitId == 1243 && catalog[x.UnitId].Element == Element.神草));
            var service = new PetCultivationServiceV1(save, data, levels, items);
            var ids = new[] { 1001, 1002, 1003, 1004, 1005 };
            var team = ids.Select(id => service.AcquirePet(id, PetSourceV1.Gift, 100).InstanceId).ToArray();
            foreach (var stage in stages)
            {
                ResultV1 Fight() => BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                    stage.FormationKey, stage.FormationKey, team, ids, stage.Enemies.Select(x => x.UnitId).ToArray(),
                    stage.Enemies.Select(x => x.Level).ToArray(), (uint)(201300 + stage.TabIndex)).Result;
                var fight = Fight();
                Assert.AreEqual(10, fight.Units.Count);
                SameReplay(fight, Fight());
            }
        }

        [Test]
        public void AxiuToXiuEr_ProgressionAndChallengeEvolutionPreserveCultivation()
        {
            var save = new PlayerSaveProfile { Schema = 2, SharedExpPool = 1000000000 };
            save.MarkChallengeCleared(cfg.AxiuGet.NodeId);
            Assert.True(ChallengeCoreService.TryClaimAxiu(save, cfg, data, levels, items, out var pet, out var error), error);
            Assert.AreEqual((511, 30), (pet.UnitId, pet.Level));
            Assert.False(ChallengeCoreService.TryClaimAxiu(save, cfg, data, levels, items, out _, out _));
            var service = new PetCultivationServiceV1(save, data, levels, items);
            Assert.True(service.SpendSharedExp(pet, 100));
            Assert.AreEqual(511, pet.UnitId);
            var star = new StarGodInstance { ConfigId = 7, InstanceId = "star" };
            save.OwnedStarGods.Add(star);
            Assert.True(service.Equip(pet, star, 0));
            pet.PotentialLevel = 3;
            var before = (pet.InstanceId, pet.Level, pet.Exp, pet.PotentialLevel, pet.CultivateCount);
            var talents = pet.TalentValues.ToArray();
            foreach (var stage in cfg.XiuErTest.Stages.Take(3)) save.MarkChallengeCleared(stage.NodeId);
            Assert.False(ChallengeCoreService.HasEarnedXiuErHeart(save, cfg));
            save.MarkChallengeCleared(cfg.XiuErTest.Stages[3].NodeId);
            Assert.True(ChallengeCoreService.HasEarnedXiuErHeart(save, cfg));
            Assert.True(ChallengeCoreService.TryEvolveAxiuToXiuEr(save, cfg, data, levels, items, out var p, out error), error);
            Assert.AreEqual(1002, p.UnitId);
            Assert.AreEqual(before, (p.InstanceId, p.Level, p.Exp, p.PotentialLevel, p.CultivateCount));
            CollectionAssert.AreEqual(talents, p.TalentValues);
            Assert.AreEqual(star.InstanceId, p.EquippedStarGodIds[0]);
            Assert.AreEqual(p.InstanceId, star.EquippedPetInstanceId);
            Assert.True(ChallengeCoreService.HasEvolvedXiuEr(save, cfg));
        }
    }
}
