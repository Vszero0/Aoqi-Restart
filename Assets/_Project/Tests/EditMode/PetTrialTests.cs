using System;
using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class PetTrialTests
    {
        UnitCatalog catalog;
        BattleRuleSetV1 rules;
        CultivationV1Catalog data;

        [OneTimeSetUp]
        public void Load()
        {
            const string root = "Assets/_Project/Configs/";
            string Read(string name) => File.ReadAllText(root + name + ".json");
            catalog = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(), Read("world-roster-overlay"),
                Read("evolution-roster-overlay"));
            data = CultivationV1Catalog.Load(root + "cultivation-v1");
            rules = RuleSetFactory.CreateCultivationV1(data);
        }

        [Test]
        public void DefaultTrialShowsBothSkillsForEveryFormWithoutASave()
        {
            foreach (int id in catalog.Keys)
            {
                var request = new PetTrialRequest { UnitId = id };
                var battle = PetTrialService.Build(request, null, catalog, rules);
                var report = PetTrialService.Report(request, battle);
                Assert.AreEqual(3, battle.TeamA.Members.Select(u => u.PetId).Distinct().Count());
                Assert.AreEqual(3, battle.TeamB.Members.Length);
                Assert.IsTrue(report.Normal > 0 && report.Super > 0, catalog[id].Name);
                Assert.AreEqual(100, report.Level);
                var entry = battle.TeamA.Members.Single(m => m.PetId == id);
                Assert.AreEqual(0, entry.PotentialLevel);
                Assert.AreEqual(0, entry.StarPower);
                Assert.AreEqual(50, entry.Qi);
                Assert.AreEqual(entry.Power, report.Power);
                var hpLoss = battle.Events.Where(e => e.SourceId == "A2").Sum(e =>
                    e.Payload is Damage d ? d.Loss : e.Payload is DotDamage dot ? dot.Loss : 0);
                Assert.AreEqual(hpLoss, report.Damage);
            }
        }

        [Test]
        public void AlternateLineupsMatchPreviewAndReportForEveryForm()
        {
            bool sawMitigation = false;
            foreach (int id in catalog.Keys)
            foreach (int scenario in new[] { 1, 2, 3 })
            for (int variant = 0; variant < (scenario == 1 ? 3 : scenario == 2 ? 1 : 2); variant++)
            {
                var request = new PetTrialRequest { UnitId = id, Scenario = scenario, Opponent = variant };
                var preview = PetTrialService.Preview(request, null, catalog, rules);
                var battle = PetTrialService.Build(request, null, catalog, rules);
                var report = PetTrialService.Report(request, battle);
                string context = $"{id}/{scenario}/{variant}";
                CollectionAssert.AreEqual(preview.Allies, battle.TeamA.Members.Select(m => m.PetId), context);
                CollectionAssert.AreEqual(preview.Enemies, battle.TeamB.Members.Select(m => m.PetId), context);
                Assert.AreEqual(preview.Allies.Length, preview.Allies.Distinct().Count(), context);
                Assert.AreEqual(id, preview.Allies[preview.FocusIndex], context);
                Assert.AreEqual(preview.Power, report.Power, context);
                Assert.Greater(battle.Events.Count, 0, context);
                Assert.Greater(report.Rounds, 0, context);
                var focus = battle.Result.Units.Single(u => u.Side == Side.A && u.Entry.PetId == id);
                var hits = battle.Result.Events.Where(e => e.Target == focus.Id && e.Mitigated > 0).ToList();
                Assert.AreEqual(hits.Sum(e => e.Mitigated), report.Mitigated, context);
                Assert.IsTrue(hits.All(e => e.Kind == EventV1.Segment && e.Segment == 1 &&
                    e.Mitigated + e.Amount <= (long)e.Before.Hp + e.Before.Shield), context);
                sawMitigation |= report.Mitigated > 0;
            }
            Assert.IsTrue(sawMitigation);
        }

        [Test]
        public void OwnedTrialUsesTheExactInstanceAndLeavesSaveUntouched()
        {
            var save = new PlayerSaveProfile { Schema = 2 };
            var p = data.Pets[1007];
            var pet = new OwnedPetInstance
            {
                InstanceId = "mine", UnitId = 1007, Level = 67, CurrentHp = 0,
                StorageZone = PetStorageZone.Warehouse, TalentValues = Enumerable.Repeat(33, 8).ToArray(),
                BoundPotentialId = p.RecPotential, PotentialLevel = 4
            };
            save.OwnedPets.Add(new OwnedPetInstance { InstanceId = "other", UnitId = 1007, Level = 1 });
            save.OwnedPets.Add(pet);
            var star = new StarGodInstance
            {
                ConfigId = data.Stars.Keys.First(), Level = 2, InstanceId = "star", EquippedPetInstanceId = "mine"
            };
            save.OwnedStarGods.Add(star);
            pet.EquippedStarGodIds.Add(star.InstanceId);
            string before = save.ToJson();
            var request = new PetTrialRequest { UnitId = pet.UnitId, Scenario = 2, InstanceId = pet.InstanceId };
            var preview = PetTrialService.Preview(request, save, catalog, rules);
            var battle = PetTrialService.Build(request, save, catalog, rules);
            var entry = battle.TeamA.Members.Single(u => u.InstanceId == pet.InstanceId);
            Assert.AreEqual("A1", PetTrialService.FocusId(request, catalog));
            Assert.AreEqual(5, battle.TeamA.Members.Length);
            Assert.AreEqual(67, entry.Level);
            Assert.IsTrue(battle.TeamB.Members.All(u => u.Level == entry.Level));
            Assert.AreEqual(entry.Panel[6], entry.Hp);
            Assert.AreEqual(4, entry.PotentialLevel);
            Assert.Greater(entry.StarPower, 0);
            Assert.AreEqual(PetStatCalculatorV1.ComputeFromSave(data, save, pet.InstanceId).CurrentPower, preview.Power);
            Assert.AreEqual(preview.Power, entry.Power);
            Assert.AreEqual(0, pet.CurrentHp);
            Assert.AreEqual(before, save.ToJson());
            request.UnitId = 2007;
            Assert.Throws<ArgumentException>(() => PetTrialService.Build(request, save, catalog, rules));
        }

        [Test]
        public void DuelAndBossOpponentsHaveDifferentEncounterRules()
        {
            foreach (int scenario in new[] { 1, 3 })
            for (int opponent = 0; opponent < (scenario == 1 ? 3 : 2); opponent++)
            {
                var request = new PetTrialRequest { UnitId = 957, Scenario = scenario, Opponent = opponent };
                var p = PetTrialService.Preview(request, null, catalog, rules);
                var b = PetTrialService.Build(request, null, catalog, rules);
                var enemy = b.TeamB.Members.Single();
                Assert.AreEqual(p.Enemies.Single(), enemy.PetId);
                Assert.AreEqual(scenario == 1 ? 1 : 3, b.TeamA.Members.Length);
                Assert.AreEqual(scenario == 1 ? EncounterV1.Standard : EncounterV1.Boss, enemy.Encounter);
                Assert.AreEqual(scenario == 1 ? enemy.PersonalMaxHp : enemy.PersonalMaxHp * 5 / 2, enemy.Hp);
            }
        }

        [Test]
        public void BossPresentationFollowsTheEncounterEvenWithMatchingTemplates()
        {
            foreach (int opponent in new[] { 0, 1 })
            {
                int id = PetTrialService.OpponentId(3, opponent);
                var request = new PetTrialRequest { UnitId = id, Scenario = 3, Opponent = opponent };
                var b = PetTrialService.Build(request, null, catalog, rules);
                var opening = (Opening)b.Events[0].Payload;
                var boss = opening.Units.Single(u => u.IsBossEncounter);
                Assert.AreEqual("B1", boss.Id);
                Assert.AreEqual(id, boss.TemplateId);
                Assert.AreEqual(b.TeamB.Members.Single().Cell, boss.Cell);
                Assert.IsFalse(opening.Units.Single(u => u.Id == "A2").IsBossEncounter);
                request.Scenario = 1;
                var duel = PetTrialService.Build(request, null, catalog, rules);
                Assert.IsFalse(((Opening)duel.Events[0].Payload).Units.Any(u => u.IsBossEncounter));
            }
        }

        [Test]
        public void HealerReportCountsEffectiveHealingAndShieldAbsorbedByAllies()
        {
            var request = new PetTrialRequest { UnitId = 1006 };
            var battle = PetTrialService.Build(request, null, catalog, rules);
            var report = PetTrialService.Report(request, battle);
            int absorbed = battle.Result.Events.Where(e => e.Target?.StartsWith("A/") == true && e.Delta.Shield < 0)
                .Sum(e => -e.Delta.Shield);
            Assert.Greater(report.Healing, 0);
            Assert.Greater(report.ShieldAbsorbed, 0);
            Assert.AreEqual(absorbed, report.ShieldAbsorbed);
            Assert.GreaterOrEqual(report.ShieldGiven, report.ShieldAbsorbed);
            CollectionAssert.AreEqual(report.Details, PetTrialService.Report(request,
                PetTrialService.Build(request, null, catalog, rules)).Details);
        }
    }
}
