using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class BattleIdentityTests
    {
        const string Root = "Assets/_Project/Configs/";
        static string Config(string file) => File.ReadAllText(Root + file + ".json");
        UnitCatalog catalog;
        CultivationV1Catalog data;
        BattleRuleSetV1 rules;
        PetProgressionConfig levels;
        CultivationConfigs items;

        [OneTimeSetUp]
        public void Load()
        {
            catalog = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(), Config("world-roster-overlay"),
                Config("evolution-roster-overlay"));
            data = CultivationV1Catalog.Load(Root + "cultivation-v1");
            rules = RuleSetFactory.CreateCultivationV1(data);
            levels = PetProgressionService.ParseConfig(Config("pet-progression"));
            items = CultivationConfigs.Parse(Config("stargod-classic"), Config("cultivation-items"));
        }

        [Test]
        public void EntireRosterUsesItsOwnTemplateAndCanEnterV1()
        {
            Assert.AreEqual(162, catalog.Count);
            foreach (var unit in catalog.Values)
            {
                var pet = data.Pets[unit.Id];
                Assert.AreEqual(unit.Name, pet.Name, unit.Id.ToString());
                Assert.AreSame(data.PetsByOfficialId[unit.OfficialPetId.Value], pet);
            }
            var ids = catalog.Keys.ToArray();
            Assert.IsTrue(BattleSaveBridge.CanRunV1(new PlayerSaveProfile(), data, catalog,
                ids.Take(72).ToArray(), ids.Skip(72).ToArray()));
            CollectionAssert.AreEqual(new[] { 192, 193, 366, 1007, 1008, 1013, 1003, 1012 },
                new[] { 1007, 1008, 1013, 2007, 2008, 1004, 2003, 2012 }.Select(id => data.Pets[id].OfficialPetId));
            foreach (int id in new[] { 567, 629, 1149 })
                Assert.AreSame(data.PetsByOfficialId[id], data.Pets[id]);
        }

        [Test]
        public void EveryRosterUnitHasMatchingBattleVisuals()
        {
            var visuals = JObject.Parse(Config("battle-visual-config"))["units"]
                .ToDictionary(row => (int)row["unitId"]);
            foreach (var unit in catalog.Values)
            {
                string label = $"{unit.Id} {unit.Name}";
                Assert.IsTrue(visuals.TryGetValue(unit.Id, out var row), label);
                Assert.AreEqual(unit.OfficialPetId.Value, (int)row["officialPetId"], label);
                foreach (string action in new[] { "hurt", "normal", "super" })
                    Assert.Greater((float)row["motionHeights"][action], 0f, $"{label} {action}");
                foreach (string action in new[] { "normal", "super" })
                {
                    string skill = $"{label} {action}";
                    var timing = row[action + "Timeline"];
                    int effect = (int)timing["effect"];
                    Assert.That(effect, Is.InRange(1, (int)timing["frames"]), skill);
                    Assert.That((int)timing["jump"], Is.InRange(0, effect - 1), skill);
                    var hits = row[action + "Hits"].Values<double>().ToArray();
                    Assert.IsNotEmpty(hits, skill);
                    Assert.That(hits, Is.Ordered.And.Unique, skill);
                    Assert.That(hits, Has.All.GreaterThanOrEqualTo(0d).And.LessThan(1d), skill);
                }
            }
        }

        [Test]
        public void FlashShockIsSuperOnlyForRestoredSkillsAndReferencePets()
        {
            var visuals = JObject.Parse(Config("battle-visual-config"))["units"]
                .ToDictionary(row => (int)row["unitId"]);
            foreach (int id in new[] { 1014, 2003, 959, 940, 984, 985, 986, 987, 953, 934, 941, 1001, 600, 911 })
            {
                var row = visuals[id];
                Assert.IsFalse((bool?)row["normalShock"] ?? false, $"normal {id}");
                Assert.IsTrue((bool?)row["superShock"] ?? false, $"super {id}");
            }
        }

        [Test]
        public void SandboxUsesPreviewAndKeepsSlotsAndBossMultiplier()
        {
            var a = new TeamSpec("P", new UnitSpec(1, 1001), new UnitSpec(3, 1007));
            var b = new TeamSpec("M", new UnitSpec(4, 2007, isBossEncounter: true, bossHpMultiplierBP: 25000));
            var input = new BattleInput(a, b, RuleSetFactory.CreateFiveKingsV1(), catalog, 2013);
            var battle = BattleSaveBridge.BuildSandboxV1(input, rules);
            var opening = (Opening)battle.Events[0].Payload;
            CollectionAssert.AreEquivalent(new[] { "A1", "A3", "B4" }, opening.Units.Select(u => u.Id));
            var preview = BattleSaveBridge.BuildSandboxTeamV1(catalog, rules, "P", new[] { 1001, 0, 1007 });
            foreach (var member in preview.Members)
            {
                var entry = battle.Result.Units.Single(u => u.Entry.PetId == member.PetId).Entry;
                Assert.AreEqual(100, entry.Level);
                Assert.AreEqual(member.Cell, entry.Cell);
                CollectionAssert.AreEqual(member.Panel, entry.Panel);
            }
            var boss = battle.Result.Units.Single(u => u.Side == Side.B).Entry;
            var normal = BattleSaveBridge.BuildSandboxTeamV1(catalog, rules, "M", new[] { 0, 0, 0, 2007 });
            Assert.AreEqual(EncounterV1.Boss, boss.Encounter);
            Assert.AreEqual(normal.Members.Single().Hp * 5 / 2, boss.Hp);
        }

        [Test]
        public void CampaignPreviewAndSettlementKeepTheSavedInstanceInItsSlot()
        {
            var save = new PlayerSaveProfile { Schema = 2 };
            var svc = new PetCultivationServiceV1(save, data, levels, items);
            var pet = svc.AcquirePet(1013, PetSourceV1.Gift, 47);
            Assert.IsTrue(save.DeployPetToSlot(pet.InstanceId, 2, "P"));
            var preview = BattleSaveBridge.BuildPreviewTeamV1(save, catalog, rules, "P").Members.Single();
            var slots = save.GetFormationSlots("P");
            var battle = BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels, "P", "P",
                slots, new[] { 0, 0, 1013 }, new[] { 1004 }, new[] { 50 }, 3);
            var ally = battle.Result.Units.Single(x => x.Side == Side.A);
            Assert.AreEqual(1013, ally.Entry.PetId);
            Assert.AreEqual(47, ally.Entry.Level);
            Assert.AreEqual(data.PetsByOfficialId[366].Job, ally.Entry.Job);
            CollectionAssert.AreEqual(preview.Panel, ally.Entry.Panel);
            Assert.AreEqual(ally.Hp, BattleSaveBridge.ExtractRemainingHp(battle.Events, slots)[pet.InstanceId]);
        }

        [Test]
        public void AllConfiguredQuestFightsRunOutsideScriptedPrologue()
        {
            var save = new PlayerSaveProfile { Schema = 2 };
            var pet = new PetCultivationServiceV1(save,data,levels,items)
                .AcquirePet(4,PetSourceV1.Gift,14,Enumerable.Repeat(15,8).ToArray());
            var ids = new[] {4,0,0,0,0};
            var slots = new[] {pet.InstanceId,null,null,null,null};
            var quests = QuestBattleCatalog.Parse(Config("quest-battles")).Battles;
            Assert.IsNotEmpty(quests);
            foreach (var q in quests)
            {
                Assert.IsTrue(BattleSaveBridge.CanRunV1(save,data,catalog,ids,q.EnemyUnitIds),q.Title);
                uint seed = (uint)(2013 + q.QuestId*31 + q.MonsterId);
                var fight = BattleSaveBridge.BuildCampaignV1(save,catalog,rules,levels,"P",q.FormationB,
                    slots,ids,q.EnemyUnitIds,q.EnemyLevels,seed);
                Assert.AreEqual(EventKind.BattleEnded,fight.Events.Last().Kind,q.Title);
                var saved = fight.ExtractCampaignHp();
                Assert.IsTrue(saved[pet.InstanceId] >= 0 && saved[pet.InstanceId] <= pet.CurrentHp,q.Title);
                foreach (var enemy in fight.TeamB.Members)
                {
                    var unit = catalog[enemy.PetId];
                    Assert.AreEqual(unit.Name,data.Pets[enemy.PetId].Name,q.Title);
                    Assert.AreEqual(unit.Element,enemy.Element,q.Title);
                    Assert.AreEqual(ClassicSkillBook.Describe(unit,true).Name,enemy.Super.Id,q.Title);
                }
            }
            save.PrologueStep = PrologueStep.SecondBattleLose;
            Assert.IsFalse(BattleSaveBridge.CanRunV1(save,data,catalog,ids,quests[0].EnemyUnitIds));
        }

        [Test]
        public void OldBindingRepairIsSelectiveAndIdempotent()
        {
            var save = new PlayerSaveProfile { Schema = 2 };
            var svc = new PetCultivationServiceV1(save, data, levels, items);
            var affected = new[] { 1007, 1008, 1013 }.Select(id => svc.AcquirePet(id, PetSourceV1.Gift, 50)).ToArray();
            foreach (var pet in affected)
            {
                pet.BoundPotentialId = data.PetsByOfficialId[pet.UnitId].RecPotential;
                pet.PotentialLevel = 6;
            }
            var valid = svc.AcquirePet(1007, PetSourceV1.Gift);
            int selected = data.Pets[1007].SuitPotentials.First(x => x != valid.BoundPotentialId);
            valid.BoundPotentialId = selected;
            var suspended = svc.AcquirePet(1008, PetSourceV1.Gift);
            suspended.BoundPotentialId = data.PetsByOfficialId[1008].RecPotential;
            suspended.PotentialSuspended = true;
            var report = SaveMigrationV1.Migrate(save, data);
            CollectionAssert.AreEquivalent(affected.Select(x => x.InstanceId), report.Migrated);
            var backup = PlayerSaveProfile.FromJson(report.BackupJson);
            foreach (var pet in affected)
            {
                Assert.AreEqual(data.PetsByOfficialId[pet.UnitId].RecPotential, backup.FindPet(pet.InstanceId).BoundPotentialId);
                Assert.AreEqual(data.Pets[pet.UnitId].RecPotential, pet.BoundPotentialId);
                Assert.AreEqual(6, pet.PotentialLevel);
            }
            Assert.AreEqual(selected, valid.BoundPotentialId);
            Assert.AreEqual(data.PetsByOfficialId[1008].RecPotential, suspended.BoundPotentialId);
            Assert.IsFalse(SaveMigrationV1.Migrate(save, data).Changed);
        }
    }
}
