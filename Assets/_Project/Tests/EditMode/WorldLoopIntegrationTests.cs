using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class WorldLoopIntegrationTests
    {
        static string Read(string name) => File.ReadAllText("Assets/_Project/Configs/" + name + ".json");

        [TestCase("wild", "WildHabitatId", "habitat_forest")]
        [TestCase("challenge", "ChallengeTopicId", "challenge_nuoya")]
        public void BattleRequestCopiesWorldRoute(string panel, string field, string destination)
        {
            // Exercise the real managed route copy without a Runtime asmdef dependency or scene load.
            var type = Type.GetType("Aoqi.Runtime.Flow.BattleTransitionRequest, Aoqi.Runtime", true);
            var request = Activator.CreateInstance(type);
            var copy = Activator.CreateInstance(type);
            type.GetField("ReturnSceneName").SetValue(request, "WorldScene");
            type.GetField("ReturnToPanel").SetValue(request, panel);
            type.GetField(field).SetValue(request, destination);
            type.GetMethod("CopyRouteFrom", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(copy, new[] { request });
            Assert.AreEqual("WorldScene", type.GetField("ReturnSceneName").GetValue(copy));
            Assert.AreEqual(panel, type.GetField("ReturnToPanel").GetValue(copy));
            Assert.AreEqual(destination, type.GetField(field).GetValue(copy));
        }

        [Test]
        public void FreshSlotRetainsStoryCaptureFirstClearsAndCultivationAcrossReload()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", 0, ClassicStarterIds.XiaoBao);
            var starter = save.OwnedPets.Single();
            Assert.AreEqual(ClassicStarterIds.XiaoBao, starter.UnitId);
            var catalog = CollectionService.ParseCatalog(Read("pet-collection-catalog"));
            var wild = CollectionService.ParseWildHabitats(Read("wild-encounters"));
            var challenges = CollectionService.ParseChallenges(Read("pet-challenges"));
            var quests = QuestService.ParseCatalog(Read("official-main-quests"));
            var center = WorldConfigReader.ParseMapCatalog(Read("world-maps")).FindById("pet_center");
            Assert.IsTrue(center.Unlocked);
            Assert.AreEqual(120, catalog.Entries.Count);
            Assert.AreEqual(3, wild.Habitats.Count);
            Assert.AreEqual(0, challenges.Topics.Count);
            CollectionService.EnsureStarterCaptureBalls(save);
            Assert.AreEqual(4, catalog.Balls.Count);
            foreach (var ball in catalog.Balls) Assert.Greater(save.GetItemCount(ball.ItemId), 0);

            int questId = QuestService.GetRecommendedNextQuest(save, quests).Quest.Id;
            QuestService.CompleteQuest(save, quests, questId);
            var encounter = wild.Habitats.Single(h => h.Id == "habitat_forest").Encounters.First();
            var summary = new BattleCaptureSummary { Victory = true, RoundsElapsed = 2, AllyStartCount = 1, AllyAliveCount = 1 };
            var sureBall = catalog.Balls.Single(b => b.Guaranteed);
            Assert.IsTrue(CollectionService.TryCaptureWildPet(save, encounter, summary, sureBall, 42u).Success);

            var boss = new PetChallengeTopicDef
            {
                Id = "synthetic_boss",
                Name = "测试试炼",
                RewardUnitId = 1001,
                RewardLevel = 50,
                Stages =
                {
                    new PetChallengeStageDef { StageId = "synthetic_s1", Title = "第一关", FirstClearGold = 1000 },
                    new PetChallengeStageDef { StageId = "synthetic_s2", Title = "第二关", FirstClearGold = 2000 },
                    new PetChallengeStageDef { StageId = "synthetic_s3", Title = "最终关", FirstClearGold = 5000, IsFinalBoss = true }
                }
            };
            for (int i = 0; i < boss.Stages.Count; i++)
            {
                var stage = boss.Stages[i];
                Assert.IsTrue(CollectionService.IsStageUnlocked(save, boss, i));
                save.MarkChallengeCleared(stage.StageId);
                var rewards = CollectionService.BuildStageFirstClearRewards(boss, stage);
                var grant = RewardService.GrantRewards(save, rewards, claimFlagId: "challenge_clear_" + stage.StageId);
                Assert.IsFalse(grant.AlreadyClaimed);
            }

            save.CurrentMapId = center.Id;
            var roster = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(), Read("world-roster-overlay"), Read("evolution-roster-overlay"));
            Assert.AreEqual(120, roster.Count);
            var levels = PetProgressionService.ParseConfig(Read("pet-progression"));
            var config = CultivationConfigs.Parse(Read("stargod-classic"), Read("cultivation-items"));
            var growth = new PetCultivationService(save, roster, levels, config);
            save.SharedExpPool += 500000;
            save.StarFragments += 17;
            int initialLevel = starter.Level;
            Assert.IsTrue(growth.SpendSharedExp(starter, 1));
            var before = growth.Snapshot(starter);
            var star = new StarGodInstance { InstanceId = "world-star", ConfigId = 29, Level = 1 };
            save.OwnedStarGods.Add(star);
            Assert.IsTrue(growth.Equip(starter, star, 0));
            Assert.Greater(growth.Snapshot(starter).TotalPower, before.TotalPower);

            string json = save.ToJson();
            var loaded = PlayerSaveProfile.FromJson(json);
            // Json.NET appends to the pre-seeded classic formation list. Compare unlocks as a set
            // and retain exact JSON equality for every other field.
            CollectionAssert.AreEquivalent(save.Tactics.UnlockedFormations, loaded.Tactics.UnlockedFormations.Distinct());
            loaded.Tactics.UnlockedFormations = loaded.Tactics.UnlockedFormations.Distinct().ToList();
            Assert.AreEqual(json, loaded.ToJson());
            Assert.AreEqual("pet_center", loaded.CurrentMapId);
            Assert.IsTrue(QuestService.IsQuestCompleted(loaded, questId));
            Assert.IsTrue(loaded.OwnedPets.Any(p => p.UnitId == encounter.UnitId));
            Assert.IsTrue(loaded.OwnedPets.Any(p => p.UnitId == 1001));
            Assert.AreEqual((3, 3), CollectionService.GetTopicProgress(loaded, boss));
            var last = boss.Stages.Last();
            Assert.IsTrue(RewardService.GrantRewards(loaded, CollectionService.BuildStageFirstClearRewards(boss, last),
                claimFlagId: "challenge_clear_" + last.StageId).AlreadyClaimed);
            Assert.IsTrue(CollectionService.EnsureStarterCaptureBalls(loaded).AlreadyClaimed);
            Assert.AreEqual(0, loaded.GetItemCount(sureBall.ItemId));
            Assert.AreEqual(save.SharedExpPool, loaded.SharedExpPool);
            Assert.AreEqual(save.StarFragments, loaded.StarFragments);
            var restored = loaded.FindPet(starter.InstanceId);
            Assert.AreEqual(initialLevel + 1, restored.Level);
            Assert.AreEqual(star.InstanceId, restored.EquippedStarGodIds[0]);
            Assert.AreEqual(starter.InstanceId, loaded.OwnedStarGods.Single(s => s.InstanceId == star.InstanceId).EquippedPetInstanceId);
        }
    }
}
