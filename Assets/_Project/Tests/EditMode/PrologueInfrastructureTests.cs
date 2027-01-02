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
            Assert.AreEqual(172, catalog.Count);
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

        [TestCase(1, 4, 7, 2)]
        [TestCase(4, 7, 1, 1)]
        [TestCase(7, 1, 4, 1)]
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
            Fight(counter, 12, "P", 20120428, Winner.A, starter == 1 ? 1 : 2);
            Assert.AreEqual(pet.MaxHp, pet.CurrentHp);
        }

        [TestCase(1)]
        [TestCase(4)]
        [TestCase(7)]
        public void AllThreeStartersReliablyBeatLv5WildPigAndRematchWithLv5Pig(int starter)
        {
            var pigDef = CollectionService.ParseWildHabitats(Config("wild-encounters")).Habitats
                .Single(h => h.Id == "habitat_forest").Encounters.Single(e => e.UnitId == 28);
            Assert.AreEqual(5, pigDef.MinLevel);
            Assert.AreEqual(5, pigDef.MaxLevel);

            var rules = RuleSetFactory.CreateFiveKingsV1();
            var (_, counterId) = BattleSaveBridge.GetPrologueMatchup(starter);

            // 1) All 3 starters at Lv.10 must reliably beat Lv.5 wild Little Earth Pig across 10 seeds
            for (uint seed = 1001; seed <= 1010; seed++)
            {
                var save = NewSave(starter);
                var slots = save.Tactics.SlotPetInstanceIds;
                var input = BattleSaveBridge.BuildCampaignInput(save, catalog, rules,
                    progression, "P", pigDef.FormationId, slots, save.GetTeamUnitIds(),
                    new[] { 28 }, new[] { pigDef.MinLevel }, seed);
                var engine = new BattleEngine(input);
                engine.Start();
                while (!engine.Finished) engine.Step();
                Assert.AreEqual(Winner.A, engine.Result.Winner,
                    $"Starter {starter} lost to Lv.{pigDef.MinLevel} wild pig on seed {seed}");
            }

            // 2) Caught Lv.5 Little Earth Pig directly in front of Lv.10 starter on the SAME ROW (real Aoqi nine-grid tanking!)
            foreach (var fid in new[] { "P", "G", "M", "C", "E", "S" })
            {
                var formation = rules.Formations[fid];
                for (int frontSlot = 0; frontSlot < formation.Cells.Count; frontSlot++)
                {
                    int fCell = formation.Cells[frontSlot];
                    int fRow = (fCell - 1) / 3, fCol = (fCell - 1) % 3;
                    for (int backSlot = 0; backSlot < formation.Cells.Count; backSlot++)
                    {
                        if (backSlot == frontSlot) continue;
                        int bCell = formation.Cells[backSlot];
                        int bRow = (bCell - 1) / 3, bCol = (bCell - 1) % 3;
                        if (fRow != bRow || fCol >= bCol) continue;

                        var rematchSave = NewSave(starter);
                        rematchSave.PrologueStep = PrologueStep.RematchAndGraduate;
                        rematchSave.SetFormation(fid);
                        var starterPet = rematchSave.OwnedPets.Single();
                        var caughtPig = rematchSave.AddPet(28, 5, PetProgressionService.ComputeMaxHp(progression, catalog, 28, 5));
                        rematchSave.DeployPetToSlot(caughtPig.InstanceId, frontSlot, fid);
                        rematchSave.DeployPetToSlot(starterPet.InstanceId, backSlot, fid);
                        var rematchInput = BattleSaveBridge.BuildCampaignInput(rematchSave, catalog, rules,
                            progression, fid, "P", rematchSave.Tactics.SlotPetInstanceIds, rematchSave.GetTeamUnitIds(),
                            new[] { counterId }, new[] { 12 }, 20120428);
                        var rematchEngine = new BattleEngine(rematchInput);
                        rematchEngine.Start();
                        while (!rematchEngine.Finished) rematchEngine.Step();
                        Assert.AreEqual(Winner.A, rematchEngine.Result.Winner,
                            $"Starter {starter} + Lv.5 pig SAME-ROW in formation {fid} (front={frontSlot} cell={fCell}, back={backSlot} cell={bCell}) lost Beat 8 rematch vs Lv.12 counter {counterId}");
                    }
                }
            }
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
            var capture = CollectionService.TryCaptureWildPet(save, pig, null, ball, 1, deferPickup: true);
            Assert.IsTrue(capture.Success);
            Assert.AreEqual(100, capture.FinalChancePct);
            Assert.AreEqual(4, save.GetItemCount("ball_1"));
            Assert.AreEqual(100, Chance(), "投球成功但尚未拾取，不能消耗首抓保底");
            Assert.IsTrue(CollectionService.PickupWildPet(save, capture));
            Assert.AreEqual(65, Chance());
            Assert.AreEqual(PrologueStep.CatchPigAndArrange, save.PrologueStep);
            Assert.IsFalse(BattleSaveBridge.IsPrologueFormationReady(save));
        }

        [Test]
        public void PrologueVisionShowcaseUnleashesFiveSupersAndLastKillsBoss()
        {
            // Directed showcase: all five kings open at 100 Qi and cast their super in speed order;
            // the Shadow Emperor is rooted by its BattleStart stun and skips its only turn. Its HP
            // is tuned to the fixed seed so the fifth king's super is a real killing blow: the
            // battle ends in round 1 with Winner.A / Elimination (no draw, no survive-lock).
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
            Assert.AreEqual(168000, boss.MaxHp);
            while (!engine.Finished) engine.Step();

            var started = engine.Result.Events.Where(e => e.Kind == EventKind.ActionStarted).ToList();
            CollectionAssert.AreEqual(new[] { "A1", "A2", "A3", "A4", "A5" },
                started.Select(e => e.SourceId).ToArray(),
                "The five kings must act consecutively with no boss action interleaved.");
            Assert.IsTrue(started.All(e => e.SkillKey == "super"), "Every king action must be its opening super.");
            Assert.AreEqual(1, engine.Result.Events.Count(e => e.Kind == EventKind.ActionSkipped && e.SourceId == "B2"),
                "The rooted boss must skip its single turn.");
            Assert.AreEqual(0, engine.Result.Events.Count(e => e.Kind == EventKind.LethalPrevented),
                "No survive-lock may fire: the boss dies for real.");
            Assert.IsFalse(boss.Alive, "Shadow Emperor must be defeated by the fifth super.");
            Assert.AreEqual(Winner.A, engine.Result.Winner);
            Assert.AreEqual(EndReason.Elimination, engine.Result.Reason);
            Assert.AreEqual(1, engine.State.Round);

            var save = NewSave(1);
            Assert.IsFalse(BattleSaveBridge.IsPrologueFormationReady(save));
            var pig = save.AddPet(28, 10, PetProgressionService.ComputeMaxHp(progression, catalog, 28, 10));
            var starter = save.OwnedPets[0];
            save.DeployPetToSlot(starter.InstanceId, 3);
            save.DeployPetToSlot(pig.InstanceId, 0);
            Assert.IsTrue(BattleSaveBridge.IsPrologueFormationReady(save));

            // Block formation ("G": cells 4,2,5,8,6): Pig in front slot 0 (cell 4, col 0), Starter right behind in slot 2 (cell 5, col 1)
            save.SetFormation("G");
            save.DeployPetToSlot(pig.InstanceId, 0, "G");
            save.DeployPetToSlot(starter.InstanceId, 2, "G");
            Assert.IsTrue(BattleSaveBridge.IsPrologueFormationReady(save));

            // Reversed (Starter in front of Pig) must be false
            save.DeployPetToSlot(starter.InstanceId, 0, "G");
            save.DeployPetToSlot(pig.InstanceId, 2, "G");
            Assert.IsFalse(BattleSaveBridge.IsPrologueFormationReady(save));
        }
    }
}
