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

            Assert.AreEqual(51, catalog.Entries.Count);
            Assert.AreEqual(5, wild.Habitats.Count);
            Assert.AreEqual(9, challenges.Topics.Count);

            foreach (var entry in catalog.Entries)
            {
                if (entry.AcquireMode == PetAcquireMode.WildCapture || entry.AcquireMode == PetAcquireMode.Evolution)
                    Assert.IsTrue(wild.Habitats.Any(h => h.Id == entry.TargetId), $"Missing wild habitat {entry.TargetId} for {entry.Name}");
                else if (entry.AcquireMode == PetAcquireMode.BossChallenge)
                    Assert.IsTrue(challenges.Topics.Any(t => t.Id == entry.TargetId), $"Missing challenge topic {entry.TargetId} for {entry.Name}");
            }
        }

        [Test]
        public void DictionaryFilter_SupportsElementRoleAcquireAndKeyword()
        {
            var catalog = CollectionService.ParseCatalog(File.ReadAllText(ConfigPath("pet-collection-catalog.json")));
            var save = PlayerSaveProfile.CreateNew(1, "测试奥奇", 0, ClassicStarterIds.XiaoBao);

            var fiveKings = CollectionService.FilterCatalog(catalog, save, acquireFilter: "精灵挑战", keyword: "五王");
            Assert.AreEqual(5, fiveKings.Count);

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
            var challenges = CollectionService.ParseChallenges(File.ReadAllText(ConfigPath("pet-challenges.json")));
            var save = PlayerSaveProfile.CreateNew(1, "挑战测试", 0, ClassicStarterIds.XiaoBao);
            var nuoya = challenges.Topics.First(t => t.Id == "challenge_nuoya");

            Assert.IsTrue(CollectionService.IsStageUnlocked(save, nuoya, 0));
            Assert.IsFalse(CollectionService.IsStageUnlocked(save, nuoya, 1));
            Assert.IsFalse(CollectionService.IsStageUnlocked(save, nuoya, 2));

            save.MarkChallengeCleared(nuoya.Stages[0].StageId);
            Assert.IsTrue(CollectionService.IsStageUnlocked(save, nuoya, 1));
            Assert.IsFalse(CollectionService.IsStageUnlocked(save, nuoya, 2));

            save.MarkChallengeCleared(nuoya.Stages[1].StageId);
            Assert.IsTrue(CollectionService.IsStageUnlocked(save, nuoya, 2));

            var finalRewards = CollectionService.BuildStageFirstClearRewards(nuoya, nuoya.Stages[2]);
            Assert.IsTrue(finalRewards.Any(r => r.Type == RewardType.Pet && r.AssetId == "1001"));
            Assert.AreEqual((2, 3), CollectionService.GetTopicProgress(save, nuoya));
        }

        [Test]
        public void OfficialBossChallengeLayouts_CoverAllNineTopicsWithThreeStagesAndZeroMissingSources()
        {
            var challenges = CollectionService.ParseChallenges(File.ReadAllText(ConfigPath("pet-challenges.json")));
            var layoutFile = CollectionService.ParseBossChallengeLayouts(File.ReadAllText(ConfigPath("boss-challenge-panels-layout.json")));

            Assert.IsNotNull(layoutFile?.Topics);
            Assert.AreEqual(challenges.Topics.Count, layoutFile.Topics.Count);
            foreach (var topic in challenges.Topics)
            {
                var match = layoutFile.Topics.FirstOrDefault(t => t.Id == topic.Id);
                Assert.IsNotNull(match, $"Missing boss panel layout for {topic.Id}");
                Assert.IsTrue(string.IsNullOrEmpty(match.MissingSource), $"Boss panel layout still missing source for {topic.Id}");
                Assert.IsFalse(string.IsNullOrEmpty(match.PanelBg?.Path), $"Missing panelBg for {topic.Id}");
                Assert.IsFalse(string.IsNullOrEmpty(match.CloseBtn?.Path), $"Missing closeBtn for {topic.Id}");
                Assert.IsNotNull(match.Stages);
                Assert.AreEqual(topic.Stages.Count, match.Stages.Count, $"Stage count mismatch for {topic.Id}");
                for (int i = 0; i < topic.Stages.Count; i++)
                {
                    Assert.AreEqual(topic.Stages[i].StageId, match.Stages[i].StageId);
                    Assert.IsFalse(string.IsNullOrEmpty(match.Stages[i].BtnPath));
                }
            }
        }
    }
}
