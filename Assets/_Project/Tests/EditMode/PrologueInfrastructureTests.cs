using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class PrologueInfrastructureTests
    {
        static string Config(string name) => File.ReadAllText($"Assets/_Project/Configs/{name}.json");
        UnitCatalog catalog;
        PetProgressionConfig progression;

        [OneTimeSetUp]
        public void Load()
        {
            catalog = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(),
                Config("world-roster-overlay"), Config("evolution-roster-overlay"));
            progression = PetProgressionService.ParseConfig(Config("pet-progression"));
        }

        PlayerSaveProfile NewSave(int starter = 1) =>
            PlayerSaveProfile.CreatePrologueSave(1, "训练师", progression, catalog, starterUnitId: starter);

        [Test]
        public void RosterProgressionAndBiosCoverSameUnits()
        {
            Assert.AreEqual(120, catalog.Count);
            CollectionAssert.AreEquivalent(catalog.Keys, progression.Units.Keys);
            var bios = JObject.Parse(Config("pet-dictionary-bio"))["entries"];
            CollectionAssert.AreEquivalent(catalog.Keys, bios.Select(b => (int)b["unitId"]));
            foreach (var id in new[] { 10, 11, 13, 14, 16, 17, 25, 26, 28, 29, 110, 111, 116, 117, 119, 120, 137, 138 })
            {
                var edge = progression.Evolutions.Single(e => e.FromUnitId == id);
                Assert.AreEqual(id + 1, edge.ToUnitId);
                Assert.AreEqual(id is 10 or 13 or 16 or 25 or 28 or 110 or 116 or 119 or 137 ? 20 : 50, edge.RequiredLevel);
            }
        }

        [Test]
        public void OnlyOptInSavesBeginPrologue()
        {
            Assert.AreEqual(PrologueStep.Completed, PlayerSaveProfile.FromJson("{}").PrologueStep);
            Assert.AreEqual(PrologueStep.Completed, PlayerSaveProfile.CreateNew(1, "开发").PrologueStep);
            var save = PlayerSaveProfile.FromJson(NewSave().ToJson());
            Assert.AreEqual(PrologueStep.IntroVision, save.PrologueStep);
            Assert.AreEqual("pet_center", save.CurrentMapId);
            Assert.AreEqual(0, save.Gold);
            Assert.AreEqual(10, save.OwnedPets.Single().Level);
        }

        [TestCase(1, 4, 13, 2)]
        [TestCase(4, 7, 56, 1)]
        [TestCase(7, 1, 25, 1)]
        public void TutorialBattles(int starter, int practice, int counter, int practiceRounds)
        {
            var save = NewSave(starter);
            var pet = save.OwnedPets.Single();
            var rules = RuleSetFactory.CreateFiveKingsV1();
            Assert.AreEqual(15000, rules.ElementMatrix[(int)catalog[counter].Element][(int)catalog[starter].Element]);
            void Fight(int enemy, int level, string formation, uint seed, Winner winner, int rounds)
            {
                var slots = save.Tactics.SlotPetInstanceIds;
                var input = BattleSaveBridge.BuildCampaignInput(save, catalog, rules,
                    progression, "P", formation, slots, save.GetTeamUnitIds(), new[] { enemy }, new[] { level }, seed);
                var engine = new BattleEngine(input);
                engine.Start();
                Assert.AreEqual(1, engine.State.TeamA.Units[0].Cell);
                if (save.OwnedPets.Count == 2) Assert.AreEqual(6, engine.State.TeamA.Units[1].Cell);
                while (!engine.Finished) engine.Step();
                Assert.AreEqual(winner, engine.Result.Winner, $"enemy {enemy}");
                Assert.AreEqual(rounds, engine.State.Round, $"enemy {enemy}");
                save.SyncPostBattleHp(BattleSaveBridge.ExtractRemainingHp(engine.Result.Events, slots));
            }

            save.PrologueStep = PrologueStep.FirstBattleWin;
            Fight(practice, 8, "G", 20120427, Winner.A, practiceRounds);
            save.HealAllBagPets();
            save.PrologueStep = PrologueStep.SecondBattleLose;
            Fight(counter, 12, "P", 20120428, Winner.B, 2);
            Assert.AreEqual(0, pet.CurrentHp);
            save.HealAllBagPets();
            var pig = save.AddPet(28, 10, PetProgressionService.ComputeMaxHp(progression, catalog, 28, 10));
            save.DeployPetToSlot(pet.InstanceId, 3);
            save.DeployPetToSlot(pig.InstanceId, 0);
            save.PrologueStep = PrologueStep.RematchAndGraduate;
            Fight(counter, 12, "P", 20120428, Winner.A, 2);
            Assert.AreEqual(pet.MaxHp, pet.CurrentHp);
        }

        [Test]
        public void BagChargesOnlyInjuredPetsAndHospitalIsFree()
        {
            var save = NewSave();
            var pet = save.OwnedPets.Single();
            pet.CurrentHp = 0;
            var pig = save.AddPet(28, initialHp: 1);
            Assert.IsFalse(save.TryHealAllBagPetsPaid(out int healed, out int cost));
            Assert.AreEqual(200, cost);
            Assert.AreEqual(0, healed);
            Assert.AreEqual(0, pet.CurrentHp);
            Assert.AreEqual(1, pig.CurrentHp);
            Assert.AreEqual(2, save.HealAllBagPets());
            Assert.AreEqual(0, save.Gold);
            pet.CurrentHp--;
            save.Gold = 100;
            Assert.IsTrue(save.TryHealAllBagPetsPaid(out healed, out cost));
            Assert.AreEqual(1, healed);
            Assert.AreEqual(100, cost);
            Assert.AreEqual(0, save.Gold);
            Assert.IsTrue(save.TryHealAllBagPetsPaid(out healed, out cost));
            Assert.AreEqual(0, healed);
            Assert.AreEqual(0, cost);
        }

        [Test]
        public void ShopUsesBothInventoriesAndPersistsNoviceClaim()
        {
            var save = NewSave();
            Assert.IsFalse(ItemShopService.TryBuyItem(save, "ball_1", 1, out _, out _));
            Assert.IsFalse(ItemShopService.ClaimPrologueNoviceBalls(save).AlreadyClaimed);
            save = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.IsTrue(ItemShopService.ClaimPrologueNoviceBalls(save).AlreadyClaimed);
            Assert.AreEqual(5, save.GetItemCount("ball_1"));
            save.Gold = 210;
            Assert.IsTrue(ItemShopService.TryBuyItem(save, "ball_1", 2, out int cost, out _));
            Assert.AreEqual(10, cost);
            Assert.AreEqual(7, save.GetItemCount("ball_1"));
            Assert.IsTrue(ItemShopService.TryBuyItem(save, "228", 2, out _, out _));
            Assert.AreEqual(2, save.ItemInventory[228]);
            Assert.AreEqual(0, save.Gold);
        }

        [Test]
        public void OnlyFirstPigDuringCatchStepIsGuaranteed()
        {
            var save = NewSave();
            var pig = CollectionService.ParseWildHabitats(Config("wild-encounters")).Habitats
                .Single(h => h.Id == "habitat_forest").Encounters.Single(e => e.UnitId == 28);
            var ball = CollectionService.ParseCatalog(Config("pet-collection-catalog")).Balls.Single(b => b.ItemId == "ball_1");
            int Chance() => CollectionService.ComputeCaptureBreakdown(pig, null, ball, save: save).FinalChancePct;
            Assert.AreEqual(65, Chance());
            save.PrologueStep = PrologueStep.CatchPigAndArrange;
            ItemShopService.ClaimPrologueNoviceBalls(save);
            Assert.AreEqual(100, Chance());
            var capture = CollectionService.TryCaptureWildPet(save, pig, null, ball, 1);
            Assert.IsTrue(capture.Success);
            Assert.AreEqual(100, capture.FinalChancePct);
            Assert.AreEqual(4, save.GetItemCount("ball_1"));
            Assert.AreEqual(65, Chance());
        }

        [Test]
        public void PrologueVisionBattleSweepsInRoundOneAndFormationCheckValidatesFrontTank()
        {
            var rules = RuleSetFactory.CreateFiveKingsV1();
            var visionCatalog = CatalogReader.Merge(catalog, Config("prologue-vision-roster"));
            var vision = BattleSaveBridge.BuildPrologueVisionInput(visionCatalog, rules);
            var engine = new BattleEngine(vision);
            engine.Start();
            foreach (var u in engine.State.TeamA.Units)
                Assert.AreEqual(100, u.Qi, $"King {u.Template.Name} should open with 100 Qi.");
            var boss = engine.State.TeamB.Units[0];
            Assert.AreEqual(9906, boss.Template.Id);
            Assert.IsTrue(boss.IsBossEncounter);
            Assert.Greater(boss.MaxHp, 100000);
            int supersCast = 0;
            while (!engine.Finished)
            {
                foreach (var ev in engine.Step())
                    if (ev.Kind == EventKind.ActionStarted && ev.SkillKey == "super" && ev.SourceId.StartsWith("A"))
                        supersCast++;
            }
            Assert.AreEqual(Winner.A, engine.Result.Winner);
            Assert.AreEqual(1, engine.State.Round);
            Assert.GreaterOrEqual(supersCast, 4, "At least 4 God-Evo Five Kings should unleash their supers against Giant Shadow Emperor.");

            var save = NewSave(1);
            Assert.IsFalse(BattleSaveBridge.IsPrologueFormationReady(save));
            var pig = save.AddPet(28, 10, PetProgressionService.ComputeMaxHp(progression, catalog, 28, 10));
            var starter = save.OwnedPets[0];
            save.DeployPetToSlot(starter.InstanceId, 3);
            save.DeployPetToSlot(pig.InstanceId, 0);
            Assert.IsTrue(BattleSaveBridge.IsPrologueFormationReady(save));
        }
    }
}
