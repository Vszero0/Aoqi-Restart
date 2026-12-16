using System.IO;
using System.Linq;
using System.Text;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class QuestSystemTests
    {
        static string ProjectRoot => Path.Combine(Directory.GetCurrentDirectory(), "Assets", "_Project");

        static OfficialQuestCatalog LoadCatalog() => QuestService.ParseCatalog(
            File.ReadAllText(Path.Combine(ProjectRoot, "Configs", "official-main-quests.json"), new UTF8Encoding(false, true)));

        static QuestLayoutCatalog LoadLayout() => QuestService.ParseLayout(
            File.ReadAllText(Path.Combine(ProjectRoot, "Configs", "quest-ui-1to1-layout.json"), new UTF8Encoding(false, true)));

        [Test]
        public void OfficialQuestCatalogAndLayoutHaveZeroMissingInternalSprites()
        {
            var catalog = LoadCatalog();
            var layout = LoadLayout();

            Assert.AreEqual(24, catalog.Regions.Count);
            Assert.AreEqual(127, catalog.Regions.Sum(r => r.Scenes.Sum(s => s.Chapters.Count)));
            Assert.AreEqual(651, catalog.Quests.Count);
            Assert.AreEqual(13, catalog.Head.QuestIds.Count);

            var q1080 = catalog.Quests.Find(q => q.Id == 1080);
            Assert.IsNotNull(q1080);
            Assert.AreEqual("传说中的幽灵船", q1080.Name);
            Assert.Greater(q1080.Dialogue.Count, 10);
            Assert.AreEqual(3, q1080.Rewards.Count);

            int internalCount = 0;
            foreach (var asset in layout.Assets)
            {
                if (asset.External) continue;
                internalCount++;
                string full = Path.Combine(ProjectRoot, asset.Path.Replace('/', Path.DirectorySeparatorChar));
                Assert.IsTrue(File.Exists(full), $"Missing internal 1:1 sprite: {asset.Key} -> {asset.Path}");
            }
            Assert.GreaterOrEqual(internalCount, 300);
        }

        [Test]
        public void RegionAndGlobalStatsDriveMilestonesIdempotently()
        {
            var catalog = LoadCatalog();
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");
            var xingShenJie = catalog.Regions.Find(r => r.Id == 3);
            Assert.IsNotNull(xingShenJie);

            int firstReq = xingShenJie.Milestones[0];
            var regionIds = QuestService.RegionQuestIds(xingShenJie).Take(firstReq).ToList();
            Assert.IsFalse(QuestService.CanClaimRegionMilestone(save, catalog, 3, 0));

            foreach (int id in regionIds) QuestService.CompleteQuest(save, catalog, id);

            var stats = QuestService.GetRegionStats(save, catalog, 3);
            Assert.AreEqual(firstReq, stats.Completed);
            Assert.Greater(stats.Percent, 0);
            Assert.IsTrue(QuestService.CanClaimRegionMilestone(save, catalog, 3, 0));

            var claim1 = QuestService.ClaimRegionMilestone(save, catalog, 3, 0);
            Assert.IsNotNull(claim1);
            Assert.IsFalse(claim1.AlreadyClaimed);
            Assert.IsFalse(QuestService.CanClaimRegionMilestone(save, catalog, 3, 0));
            Assert.IsNull(QuestService.ClaimRegionMilestone(save, catalog, 3, 0));
        }

        [Test]
        public void IntroMovieSeenFlagAndHeadStorySwitchMovieSource()
        {
            var catalog = LoadCatalog();
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");

            Assert.IsFalse(QuestService.HasSeenIntroMovie(save));
            QuestService.MarkIntroMovieSeen(save);
            Assert.IsTrue(QuestService.HasSeenIntroMovie(save));

            Assert.IsFalse(QuestService.IsHeadStoryCompleted(save, catalog));
            foreach (int headId in catalog.Head.QuestIds)
                QuestService.CompleteQuest(save, catalog, headId);
            Assert.IsTrue(QuestService.IsHeadStoryCompleted(save, catalog));
        }

        [Test]
        public void CompletingOfficialQuest1080UpdatesSaveProgressAndCompletionRatio()
        {
            var catalog = LoadCatalog();
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");

            Assert.AreEqual(QuestStatus.Available, QuestService.GetQuestStatus(save, catalog, 1080));
            var grant = QuestService.CompleteQuest(save, catalog, 1080);

            Assert.IsFalse(grant.AlreadyClaimed);
            Assert.AreEqual(QuestStatus.Completed, QuestService.GetQuestStatus(save, catalog, 1080));
            var summary = save.ComputeCompletion(18, catalog.Quests.Count, 1);
            Assert.AreEqual(1, summary.CompletedQuestCount);
            Assert.AreEqual(catalog.Quests.Count, summary.TotalQuestCount);
            Assert.Greater(summary.QuestRatio, 0f);
        }

        [Test]
        public void RewardTooltipOwnedCountReflectsGrantedItemsAndGold()
        {
            var catalog = LoadCatalog();
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");
            save.AddItem("starRed", 51);
            long goldBefore = QuestService.GetOwnedCount(save, CurrencyIds.Gold, true);

            QuestService.CompleteQuest(save, catalog, 1080);
            Assert.AreEqual(52, QuestService.GetOwnedCount(save, "starRed", false));
            Assert.AreEqual(1, QuestService.GetOwnedCount(save, "starBlue", false));
            Assert.AreEqual(goldBefore, QuestService.GetOwnedCount(save, CurrencyIds.Gold, true));
        }

        [Test]
        public void MainlineRecommendationAndLinearChapterPrerequisitesWorkTogether()
        {
            var catalog = LoadCatalog();
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");

            // Fresh save recommends first official head quest (#250 谜之精灵)
            var rec1 = QuestService.GetRecommendedNextQuest(save, catalog);
            Assert.IsTrue(rec1.HasTarget);
            Assert.IsTrue(rec1.IsHeadPhase);
            Assert.AreEqual(250, rec1.Quest.Id);

            // Second quest in the linear head pair (#253 伙伴与过去) is locked until #250 completes
            Assert.AreEqual(QuestStatus.Locked, QuestService.GetQuestStatus(save, catalog, 253));
            Assert.AreEqual(250, QuestService.GetBlockingPrerequisiteId(save, catalog, 253));

            QuestService.CompleteQuest(save, catalog, 250);
            Assert.AreEqual(QuestStatus.Available, QuestService.GetQuestStatus(save, catalog, 253));
            var rec2 = QuestService.GetRecommendedNextQuest(save, catalog);
            Assert.AreEqual(253, rec2.Quest.Id);
        }
    }
}
