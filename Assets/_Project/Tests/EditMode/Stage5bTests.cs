using System;
using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;
using static Aoqi.Tests.EditMode.Fixtures;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class Stage5bTests
    {
        const string Root = "Assets/_Project/";
        static string Config(string file) => File.ReadAllText(Root + "Configs/" + file + ".json");
        static string UI(string name) => File.ReadAllText(Root + "Scripts/Runtime/UI/" + name + ".cs");
        static string Runtime(string rel) => File.ReadAllText(Root + "Scripts/Runtime/" + rel + ".cs");
        static CultivationV1Catalog Data => CultivationV1Catalog.Load(Root + "Configs/cultivation-v1");
        static PetProgressionConfig Levels => PetProgressionService.ParseConfig(Config("pet-progression"));
        static CultivationConfigs Items => CultivationConfigs.Parse(Config("stargod-classic"), Config("cultivation-items"));
        static UnitCatalog CampaignCatalog() => WorldConfigReader.ParseCombinedRoster(
            RosterFile.Read(), Config("world-roster-overlay"), Config("evolution-roster-overlay"));

        static int[] SharedIds(CultivationV1Catalog data, UnitCatalog catalog) =>
            data.Pets.Keys.Where(id => catalog.ContainsKey(id)).OrderBy(id => id).ToArray();

        // Seed whose first BattleRng draw lands below 200, forcing a low-bp Entry potential roll to hit.
        static uint FirstDrawHit()
        {
            for (uint seed = 1; ; seed++)
                if (new BattleRng(seed).NextInt() < 200) return seed;
        }

        // === Deliverable 1: talent reform panel v1 wiring + official art ===
        [Test]
        public void TalentReformPanelUsesV1ServiceAndOfficialArt()
        {
            string code = UI("TalentReformPanelController");
            StringAssert.Contains("PetCultivationServiceV1", code);
            StringAssert.Contains("RollTalentReform(selected)", code);
            StringAssert.Contains("RollTalentReform(selected, true)", code);
            StringAssert.Contains("V1.Polish(selected, row)", code);
            StringAssert.Contains("V1.ResolveTalent(selected, replace)", code);
            StringAssert.Contains("PendingTalentCandidate", code);
            StringAssert.Contains("RestorePendingRolls", code);
            StringAssert.Contains("03_Modern_Optional", code);
            StringAssert.Contains("UsefulTalent", code);
            StringAssert.Contains("ExcludedTalent", code);
            StringAssert.Contains("ui/geniusreform/btn_increase_tab.png", code);
            StringAssert.Contains("ui/geniusreform/btn_extreme.png", code);
            StringAssert.DoesNotContain("PendingReform", code);
            string pack = File.ReadAllText(".agents/skills/aoqi-asset-pipeline/scripts/pack_genius_reform.py");
            StringAssert.Contains("geniusreform", pack);
            StringAssert.Contains("btn_increase_tab", pack);
            StringAssert.Contains("btn_extreme", pack);
            const string art = "ExternalData/packs/base/ui/geniusreform/";
            if (Directory.Exists(art))
            {
                Assert.IsTrue(File.Exists(art + "btn_cultivate.png"));
                Assert.IsTrue(File.Exists(art + "btn_increase_tab.png"));
                Assert.IsTrue(File.Exists(art + "btn_extreme.png"));
            }
        }

        [Test]
        public void KingTierPolishAndRecomposeStateFlow()
        {
            var data = Data;
            var save = new PlayerSaveProfile { Schema = 2, Gold = 10000000 };
            var svc = new PetCultivationServiceV1(save, data, Levels, Items);
            var pet = svc.AcquirePet(1, PetSourceV1.Gift, 100, new int[8]);
            save.AddItem("737", 1);
            Assert.IsTrue(svc.UseTalentPotion(pet, 737));
            Assert.AreEqual(5, PetStatCalculatorV1.Compute(data, pet).Tier);

            // King tier: ordinary gold cultivation is blocked, same-tier recompose is allowed.
            Assert.IsFalse(svc.RollTalentReform(pet));
            Assert.IsTrue(svc.RollTalentReform(pet, true));
            int[] candidate = pet.PendingTalentCandidate;
            Assert.IsNotNull(candidate);

            // Pending candidate survives a reload and blocks repeat payment.
            string instanceId = pet.InstanceId;
            save = PlayerSaveProfile.FromJson(save.ToJson());
            svc = new PetCultivationServiceV1(save, data, Levels, Items);
            pet = save.FindPet(instanceId);
            CollectionAssert.AreEqual(candidate, pet.PendingTalentCandidate);
            Assert.IsFalse(svc.RollTalentReform(pet, true));
            Assert.IsFalse(svc.RollTalentReform(pet));
            Assert.IsTrue(svc.ResolveTalent(pet, true));
            Assert.IsNull(pet.PendingTalentCandidate);

            // Targeted polish raises each unfilled row by +1 up to 62, then refuses further polish.
            pet.TalentValues = Enumerable.Repeat(61, 8).ToArray();
            Assert.AreEqual(5, PetStatCalculatorV1.Compute(data, pet).Tier);
            for (int i = 0; i < 8; i++)
            {
                Assert.IsTrue(svc.Polish(pet, i), $"row {i}");
                Assert.AreEqual(62, pet.TalentValues[i]);
                Assert.IsFalse(svc.Polish(pet, i));
            }
            Assert.AreEqual(496, pet.TalentValues.Sum());
            Assert.IsFalse(svc.RollTalentReform(pet));
            Assert.IsTrue(svc.RollTalentReform(pet, true));
        }

        // === Deliverable 2: formation multi-dim bonuses + hero total score consistency ===
        [Test]
        public void PreviewTeamPowerConsistentAcrossTenFormations()
        {
            var data = Data;
            var catalog = CampaignCatalog();
            var v1 = RuleSetFactory.CreateCultivationV1(data);
            var save = new PlayerSaveProfile { Schema = 2, Gold = 10000000 };
            var svc = new PetCultivationServiceV1(save, data, Levels, Items);
            var ids = SharedIds(data, catalog).Take(5).ToArray();
            Assert.AreEqual(5, ids.Length);
            var pets = ids.Select(id => svc.AcquirePet(id, PetSourceV1.Gift, 50, Enumerable.Repeat(20, 8).ToArray())).ToArray();
            Assert.IsTrue(pets.All(p => p != null && p.StorageZone == PetStorageZone.Bag));

            foreach (string fid in new[] { "P", "M", "G", "C", "E", "H", "D", "S", "W", "Q" })
            {
                save.UnlockFormation(fid);
                save.ClearFormationSlots(fid);
                for (int i = 0; i < 5; i++)
                    Assert.IsTrue(save.DeployPetToSlot(pets[i].InstanceId, i, fid), $"{fid} slot {i}");
                var team = BattleSaveBridge.BuildPreviewTeamV1(save, catalog, v1, fid);
                Assert.IsNotNull(team, fid);
                Assert.AreEqual(5, team.Members.Length, fid);
                Assert.AreEqual(team.Members.Sum(m => m.Power + m.HeroIncrement), team.Power, fid);
                Assert.IsTrue(team.Members.All(m => m.Panel[7] > 0), fid);
                Assert.IsNotEmpty(BattleSaveBridge.FormationBonusText(v1, fid), fid);
            }
        }

        [Test]
        public void SandboxPreviewExposesHeroLeaderAndTotal()
        {
            var data = Data;
            var catalog = CampaignCatalog();
            var v1 = RuleSetFactory.CreateCultivationV1(data);
            var ids = SharedIds(data, catalog).Take(5).ToArray();
            var team = BattleSaveBridge.BuildSandboxTeamV1(catalog, v1, "P", ids, 50);
            Assert.IsNotNull(team);
            Assert.AreEqual(5, team.Members.Length);
            Assert.AreEqual(team.Members.Sum(m => m.Power + m.HeroIncrement), team.Power);
            if (team.HeroId != 0)
            {
                Assert.IsNotNull(team.Leader);
                Assert.Contains(team.Leader, team.Members.Select(m => m.InstanceId).ToArray());
            }
        }

        [Test]
        public void HeroIncrementAddsToPersonalPower()
        {
            var data = Data;
            var hero = data.Heroes.Values.First(h => h.Rules.Length > 0);
            var pet = new OwnedPetInstance
            {
                InstanceId = "h", UnitId = data.Pets.Keys.OrderBy(x => x).First(), Level = 50,
                TalentValues = Enumerable.Repeat(20, 8).ToArray()
            };
            var snap = PetStatCalculatorV1.Compute(data, pet);
            int inc = PetStatCalculatorV1.HeroIncrement(snap, hero.Rules, roundOnce: true);
            Assert.GreaterOrEqual(inc, 0);
            int team = PetStatCalculatorV1.TeamPower(new[] { (snap, hero.Rules) });
            Assert.AreEqual(snap.CurrentPower + inc, team);
        }

        // === Deliverable 3: default battle entry runs v1 with potentials, adapts for legacy playback ===
        [Test]
        public void DefaultCampaignEntryRunsV1WithPotentialsAndAdaptsForPlayback()
        {
            var data = Data;
            var catalog = CampaignCatalog();
            var v1 = RuleSetFactory.CreateCultivationV1(data);
            var save = new PlayerSaveProfile { Schema = 2, Gold = 10000000 };
            var svc = new PetCultivationServiceV1(save, data, Levels, Items);
            var shared = SharedIds(data, catalog);
            Assert.GreaterOrEqual(shared.Length, 7);
            // Lead with a pet whose RecPotential is 5 (Entry qi roll, chanceBp 400 at level 1) so the
            // first engine RNG draw is a potential roll that emits PotentialRoll; the rest fill the lineup.
            int lead = shared.First(id => data.Pets[id].RecPotential == 5);
            var aIds = new[] { lead }.Concat(shared.Where(id => id != lead).Take(4)).ToArray();
            var bIds = shared.Where(id => !aIds.Contains(id)).Take(2).ToArray();
            var aPets = aIds.Select(id => svc.AcquirePet(id, PetSourceV1.Gift, 50, Enumerable.Repeat(20, 8).ToArray())).ToArray();
            aPets[0].PotentialLevel = 1;
            var aInst = aPets.Select(p => p.InstanceId).ToArray();

            Assert.IsTrue(BattleSaveBridge.CanRunV1(save, data, catalog, aIds, bIds), "CanRunV1");
            var prep = BattleSaveBridge.BuildCampaignV1(save, catalog, v1, Levels, "P", "P",
                aInst, aIds, bIds, new[] { 50, 50 }, FirstDrawHit());

            Assert.AreEqual("CultivationV1", prep.Carrier.Rules.Version);
            Assert.AreEqual(EventKind.BattleStarted, prep.Events[0].Kind);
            var opening = (Opening)prep.Events[0].Payload;
            Assert.AreEqual(7, opening.Units.Count);
            Assert.AreEqual(EventKind.BattleEnded, prep.Events[prep.Events.Count - 1].Kind);

            // The 36 potentials are active in the authoritative v1 result.
            Assert.IsTrue(prep.Result.Events.Any(e => e.Kind is EventV1.Potential or EventV1.PotentialRoll),
                "potentials active: " + string.Join(",", prep.Result.Events.Select(e => e.Kind).Distinct()));
            Assert.IsTrue(prep.Result.Events.Any(e => e.Kind == EventV1.PotentialRoll && e.PotentialId == 5 && e.Reason == "Entry"),
                "Entry potential 5 rolled");

            // The adapted stream stays consumable by the legacy settlement HP extraction.
            var remaining = BattleSaveBridge.ExtractRemainingHp(prep.Events, aInst);
            Assert.AreEqual(5, remaining.Count);
            Assert.IsTrue(remaining.Values.All(hp => hp >= 0), "hp>=0: " + string.Join(",", remaining.Values));
            CollectionAssert.AreEquivalent(aInst, remaining.Keys);
        }

        [Test]
        public void OldRuleSetsAndTutorialStayOnLegacyPath()
        {
            Assert.IsFalse(BattleSaveBridge.CanRunV1(null, null, null, new[] { 1 }, new[] { 2 }));
            var data = Data;
            var catalog = CampaignCatalog();
            var tutorial = new PlayerSaveProfile { Schema = 2, PrologueStep = PrologueStep.FirstBattleWin };
            Assert.IsFalse(BattleSaveBridge.CanRunV1(tutorial, data, catalog, new[] { 1 }, new[] { 2 }));

            var legacy = CatalogReader.Parse(RosterFile.Read());
            var input = new BattleInput(Team("P", 1004, 1005, 1002, 1003, 1001), Team("P", 1010),
                RuleSetFactory.CreateFiveKingsV1(), legacy, 7);
            var events = new BattleEngine(input).Start();
            Assert.AreEqual(EventKind.BattleStarted, events[0].Kind);
            Assert.IsInstanceOf<Opening>(events[0].Payload);
        }

        // === Serialized wiring of the v1 routes (standalone runner has no Unity native bindings) ===
        [Test]
        public void TacticsFormationAndBattleEntryWireV1()
        {
            string tac = UI("TacticsPanelController");
            StringAssert.Contains("BuildPreviewTeamV1", tac);
            StringAssert.Contains("team.Power", tac);
            StringAssert.Contains("HeroIncrement", tac);
            StringAssert.Contains("个人战力和", tac);
            StringAssert.Contains("英雄技增量", tac);
            StringAssert.Contains("阵容总战力", tac);
            StringAssert.Contains("FormationBonusText", tac);
            StringAssert.Contains("ToastWithDelta", tac);
            StringAssert.Contains("03_Modern_Optional", tac);

            string pres = UI("FormationSetupPresenter");
            StringAssert.Contains("BuildSandboxTeamV1", pres);
            StringAssert.Contains("FormationBonusText", pres);
            StringAssert.Contains("HeroIncrement", pres);
            StringAssert.Contains("v1Score", UI("FormationSetupView"));

            string session = Runtime("Session/BattleSession");
            StringAssert.Contains("CanRunV1", session);
            StringAssert.Contains("BuildCampaignV1", session);
            StringAssert.Contains("TryGetPrepared", session);
            string coord = Runtime("BattleAppCoordinator");
            StringAssert.Contains("TryGetPrepared", coord);
            StringAssert.Contains("prep.Events", coord);
            string flow = Runtime("Flow/GameFlowManager");
            StringAssert.Contains("CanRunV1", flow);
            StringAssert.Contains("GrantBattleExp", flow);
        }
    }
}