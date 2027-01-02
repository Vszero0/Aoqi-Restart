using System.IO;
using System.Linq;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class CollectionSystemTests
    {
        static string ProjectRoot => Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", ".."));

        static string ConfigPath(string name) =>
            Path.Combine(ProjectRoot, "Assets", "_Project", "Configs", name);

        [Test]
        public void OfficialCollectionConfigs_ParseAndCrossReferenceCleanly()
        {
            var catalog = CollectionService.ParseCatalog(File.ReadAllText(ConfigPath("pet-collection-catalog.json")));
            var wild = CollectionService.ParseWildHabitats(File.ReadAllText(ConfigPath("wild-encounters.json")));
            var challenges = CollectionService.ParseChallenges(File.ReadAllText(ConfigPath("pet-challenges.json")));

            Assert.AreEqual(4, catalog.Balls.Count, "Should keep all 4 official sprite balls (初级/高级/VIP/100%).");
            Assert.IsTrue(catalog.Balls.Any(b => b.OfficialItemId == 1 && b.Name == "初级精灵球"));
            Assert.IsTrue(catalog.Balls.Any(b => b.OfficialItemId == 2 && b.Name == "高级精灵球"));
            Assert.IsTrue(catalog.Balls.Any(b => b.OfficialItemId == 3 && b.Name == "100%精灵球" && b.Guaranteed));
            Assert.IsTrue(catalog.Balls.Any(b => b.OfficialItemId == 4 && b.Name == "VIP精灵球"));

            Assert.AreEqual(172, catalog.Entries.Count);
            Assert.AreEqual(3, wild.Habitats.Count);
            CollectionAssert.AreEquivalent(
                new[] { "habitat_forest", "habitat_shengshouforest", "habitat_fallingstargrass" },
                wild.Habitats.Select(h => h.Id));
            Assert.AreEqual(0, challenges.Topics.Count);

            foreach (var entry in catalog.Entries)
            {
                if (string.IsNullOrEmpty(entry.TargetId)) continue;
                if (entry.AcquireMode == PetAcquireMode.BossChallenge)
                    CollectionAssert.Contains(new[]
                    {
                        "xiuer_chain", "aruiprevolve", "lifeking", "getfivekings", "getdishitian",
                        "getxiaoyan", "xiaoyanevolve", "xiaonuoget", "nuoyatraining",
                        "wuyuetian", "miqilin", "task148"
                    }, entry.TargetId, entry.Name);
                else if (entry.AcquireMode == PetAcquireMode.WildCapture)
                    Assert.IsTrue(wild.Habitats.Any(h => h.Id == entry.TargetId), $"Missing wild habitat {entry.TargetId} for {entry.Name}");
            }
        }

        [Test]
        public void DictionaryFilter_SupportsElementRoleAcquireAndKeyword()
        {
            var catalog = CollectionService.ParseCatalog(File.ReadAllText(ConfigPath("pet-collection-catalog.json")));
            var save = PlayerSaveProfile.CreateNew(1, "测试奥奇", 0, ClassicStarterIds.XiaoBao);

            var fiveKings = CollectionService.FilterCatalog(catalog, save, keyword: "五王");
            Assert.AreEqual(11, fiveKings.Count);

            var bossKillers = CollectionService.FilterCatalog(catalog, save, acquireFilter: "BOSS克星");
            Assert.AreEqual(13, bossKillers.Count);

            var fireClaws = CollectionService.FilterCatalog(catalog, save, elementFilter: "火", roleFilter: "利爪");
            Assert.IsTrue(fireClaws.Any(e => e.Name == "小爆"));
            Assert.IsTrue(fireClaws.Any(e => e.Name == "热血梦梦"));

            var collected = CollectionService.FilterCatalog(catalog, save, onlyCollected: true);
            Assert.AreEqual(1, collected.Count);
            Assert.AreEqual(ClassicStarterIds.XiaoBao, collected[0].UnitId);
        }

        [Test]
        public void CaptureRateBreakdown_ExposesAllConditionBonusesAndOfficialBallTiers()
        {
            var catalog = CollectionService.ParseCatalog(File.ReadAllText(ConfigPath("pet-collection-catalog.json")));
            var encounter = new WildEncounterEntry { Id = "wild_aixin", UnitId = 1006, Name = "爱心梦梦", BaseCaptureRatePct = 40 };
            var summary = new BattleCaptureSummary
            {
                Victory = true,
                RoundsElapsed = 2,
                AllyStartCount = 3,
                AllyAliveCount = 3,
                HasElementAdvantage = true,
                AdvantageElementName = "草"
            };

            var basicBall = catalog.Balls.First(b => b.ItemId == "ball_1");
            var advBall = catalog.Balls.First(b => b.ItemId == "ball_2");
            var vipBall = catalog.Balls.First(b => b.ItemId == "ball_4");
            var sureBall = catalog.Balls.First(b => b.ItemId == "ball_3");

            var bdBasic = CollectionService.ComputeCaptureBreakdown(encounter, summary, basicBall);
            var bdAdv = CollectionService.ComputeCaptureBreakdown(encounter, summary, advBall);
            var bdVip = CollectionService.ComputeCaptureBreakdown(encounter, summary, vipBall);
            var bdSure = CollectionService.ComputeCaptureBreakdown(encounter, summary, sureBall);

            Assert.AreEqual(40 + 15 + 12 + 10, bdBasic.FinalChancePct);
            Assert.IsTrue(bdBasic.Lines.Any(l => l.Label.Contains("速战压制") && l.Triggered && l.DeltaPct == 15));
            Assert.IsTrue(bdBasic.Lines.Any(l => l.Label.Contains("全员存活") && l.Triggered && l.DeltaPct == 12));
            Assert.IsTrue(bdBasic.Lines.Any(l => l.Label.Contains("属性克制") && l.Triggered && l.DeltaPct == 10));
            Assert.Greater(bdAdv.FinalChancePct, bdBasic.FinalChancePct);
            Assert.GreaterOrEqual(bdVip.FinalChancePct, bdAdv.FinalChancePct);
            Assert.AreEqual(100, bdSure.FinalChancePct);
            Assert.IsTrue(bdSure.IsGuaranteed);
        }

        [Test]
        public void DeferredCapture_ChargesBeforePickupAndGrantsOnceToOriginalSave()
        {
            var save = PlayerSaveProfile.CreateNew(1, "奥奇", 0, ClassicStarterIds.XiaoBao);
            var ball = new CaptureBallDef { ItemId = "ball_3", Guaranteed = true };
            save.AddItem(ball.ItemId, 1);
            var encounter = new WildEncounterEntry { UnitId = 1006, Name = "爱心梦梦" };
            var roll = CollectionService.TryCaptureWildPet(save, encounter, new BattleCaptureSummary { Victory = true },
                ball, 42u, deferPickup: true, wildLevel: 26);
            Assert.AreEqual(0, save.GetItemCount(ball.ItemId));
            Assert.IsFalse(save.CollectedUnitIds.Contains(1006));
            Assert.IsFalse(CollectionService.PickupWildPet(PlayerSaveProfile.CreateNew(2, "乙", 0, 1), roll));
            Assert.IsTrue(CollectionService.PickupWildPet(save, roll));
            Assert.IsFalse(CollectionService.PickupWildPet(save, roll));
            Assert.IsTrue(save.CollectedUnitIds.Contains(1006));
            var pet = save.OwnedPets.Single(p => p.UnitId == 1006);
            Assert.AreEqual(26, pet.Level);
            Assert.AreEqual(roll.TalentTier, pet.TalentTier);
        }

        [Test]
        public void TrainerTrial_OnlyWinningTaskPickupCreditsCaptureEvenWhenAlreadyCollected()
        {
            var save = PlayerSaveProfile.CreateNew(1, "甲", 0, ClassicStarterIds.XiaoBao);
            TrainerTrial.Advance(save, TrainerStep.Swordmaster);
            TrainerTrial.Advance(save, TrainerStep.Heart);
            save.AddItem("ball_1", 1);
            TrainerTrial.Purchased(save, "ball_1");
            TrainerTrial.Equip(save, "ball_1");
            var victory = new BattleCaptureSummary { Victory = true, RoundsElapsed = 4 };
            var failed = CollectionService.TryCaptureWildPet(save, TrainerTrial.Spark, victory,
                new CaptureBallDef { ItemId = "ball_1" }, 1u, deferPickup: true);
            Assert.False(failed.Success);
            Assert.AreEqual(2, save.GetItemCount(CollectionService.PityShardItemId(170)));
            Assert.False(CollectionService.PickupWildPet(save, failed));

            var sure = new CaptureBallDef { ItemId = "ball_3", Guaranteed = true };
            save.AddItem(sure.ItemId, 4);
            var other = TrainerTrial.Spark;
            other.Id = "other";
            var wrongTarget = TrainerTrial.Spark;
            wrongTarget.UnitId = 89;
            CollectionService.TryCaptureWildPet(save, other, victory, sure, 42u);
            CollectionService.TryCaptureWildPet(save, wrongTarget, victory, sure, 42u);
            save.AddItem(CollectionService.PityShardItemId(170), 8);
            CollectionService.ExchangePityPet(save, TrainerTrial.Spark);
            Assert.True(save.CollectedUnitIds.Contains(170));
            Assert.AreEqual(TrainerStep.Capture, TrainerTrial.Step(save));

            var pending = CollectionService.TryCaptureWildPet(save, TrainerTrial.Spark, victory, sure, 42u, deferPickup: true);
            Assert.True(pending.Success);
            var reloaded = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.False(CollectionService.PickupWildPet(reloaded, pending));
            Assert.AreEqual(TrainerStep.Capture, TrainerTrial.Step(reloaded));
            var direct = CollectionService.TryCaptureWildPet(reloaded, TrainerTrial.Spark, victory, sure, 42u);
            Assert.False(direct.IsNewCollection);
            Assert.NotNull(reloaded.FindPet(direct.CreatedInstanceId));
            Assert.AreEqual(TrainerStep.Power, TrainerTrial.Step(reloaded));
        }

        [Test]
        public void TryCaptureWildPet_ConsumesBallGrantsPetAndSupportsPityExchange()
        {
            var catalog = CollectionService.ParseCatalog(File.ReadAllText(ConfigPath("pet-collection-catalog.json")));
            var save = PlayerSaveProfile.CreateNew(1, "捕捉测试", 0, ClassicStarterIds.XiaoBao);
            CollectionService.EnsureStarterCaptureBalls(save);

            Assert.AreEqual(10, save.GetItemCount("ball_1"));
            Assert.AreEqual(5, save.GetItemCount("ball_2"));
            Assert.AreEqual(2, save.GetItemCount("ball_4"));
            Assert.AreEqual(1, save.GetItemCount("ball_3"));

            var encounter = new WildEncounterEntry { Id = "wild_aixin", UnitId = 1006, Name = "爱心梦梦", MinLevel = 22, MaxLevel = 30, BaseCaptureRatePct = 40 };
            var summary = new BattleCaptureSummary { Victory = true, RoundsElapsed = 2, AllyStartCount = 1, AllyAliveCount = 1 };
            var sureBall = catalog.Balls.First(b => b.ItemId == "ball_3");

            var res = CollectionService.TryCaptureWildPet(save, encounter, summary, sureBall, 42u);
            Assert.IsTrue(res.Success);
            Assert.IsTrue(res.BallConsumed);
            Assert.IsTrue(res.IsNewCollection);
            Assert.AreEqual(0, save.GetItemCount("ball_3"));
            Assert.IsTrue(save.CollectedUnitIds.Contains(1006));

            // Pity shard exchange test
            var rareEnc = new WildEncounterEntry { Id = "wild_ansha", UnitId = 1012, Name = "暗沙", MinLevel = 32, MaxLevel = 40, BaseCaptureRatePct = 30 };
            save.AddItem(CollectionService.PityShardItemId(1012), 10);
            Assert.IsTrue(CollectionService.CanExchangePityPet(save, 1012, 10));
            var pityGrant = CollectionService.ExchangePityPet(save, rareEnc, null, 10);
            Assert.IsFalse(pityGrant.AlreadyClaimed);
            Assert.IsTrue(save.CollectedUnitIds.Contains(1012));
            Assert.AreEqual(0, save.GetItemCount(CollectionService.PityShardItemId(1012)));
        }

        [Test]
        public void ChallengeProgression_UnlocksLinearlyAndBuildsFinalPetReward()
        {
            var save = PlayerSaveProfile.CreateNew(1, "挑战测试", 0, ClassicStarterIds.XiaoBao);
            var topic = new PetChallengeTopicDef
            {
                Id = "test_topic",
                Name = "测试试炼",
                RewardUnitId = 1001,
                RewardLevel = 50,
                Stages =
                {
                    new PetChallengeStageDef { StageId = "test_s1", Title = "第一关", FirstClearGold = 1000 },
                    new PetChallengeStageDef { StageId = "test_s2", Title = "第二关", FirstClearGold = 2000 },
                    new PetChallengeStageDef { StageId = "test_s3", Title = "最终关", FirstClearGold = 5000, IsFinalBoss = true }
                }
            };

            Assert.IsTrue(CollectionService.IsStageUnlocked(save, topic, 0));
            Assert.IsFalse(CollectionService.IsStageUnlocked(save, topic, 1));
            Assert.IsFalse(CollectionService.IsStageUnlocked(save, topic, 2));

            save.MarkChallengeCleared(topic.Stages[0].StageId);
            Assert.IsTrue(CollectionService.IsStageUnlocked(save, topic, 1));
            Assert.IsFalse(CollectionService.IsStageUnlocked(save, topic, 2));

            save.MarkChallengeCleared(topic.Stages[1].StageId);
            Assert.IsTrue(CollectionService.IsStageUnlocked(save, topic, 2));

            var finalRewards = CollectionService.BuildStageFirstClearRewards(topic, topic.Stages[2]);
            Assert.IsTrue(finalRewards.Any(r => r.Type == RewardType.Pet && r.AssetId == "1001"));
            Assert.AreEqual((2, 3), CollectionService.GetTopicProgress(save, topic));
        }

        [Test]
        public void OfficialChallenges_RemainClearedUntilRealRoutesAreAuthored()
        {
            var challenges = CollectionService.ParseChallenges(File.ReadAllText(ConfigPath("pet-challenges.json")));
            var layoutFile = CollectionService.ParseBossChallengeLayouts(File.ReadAllText(ConfigPath("boss-challenge-panels-layout.json")));

            Assert.IsNotNull(challenges?.Topics);
            Assert.AreEqual(0, challenges.Topics.Count);
            Assert.IsNotNull(layoutFile?.Topics);
        }
    }
}
