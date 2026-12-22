using System.IO;
using System.Linq;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class QuestStoryTests
    {
        static QuestStory Load(int id)
        {
            string path = Path.Combine("ExternalData","packs","base","quest","stories",id + ".json");
            if (!File.Exists(path)) Assert.Ignore("Local story pack not installed.");
            return QuestStory.Parse(File.ReadAllText(path),id);
        }

        [Test]
        public void EraFilterKeepsOnlyReachableCatalogEntries()
        {
            var catalog = QuestService.ParseCatalog(File.ReadAllText("Assets/_Project/Configs/official-main-quests.json"));
            QuestStory.LimitEra(catalog,470);
            Assert.AreEqual(65,catalog.Quests.Count);
            CollectionAssert.AreEquivalent(catalog.Quests.Select(q => q.Id),
                catalog.Regions.SelectMany(QuestService.RegionQuestIds).Distinct());
            foreach (var quest in catalog.Quests) Assert.IsNotNull(Load(quest.Id));
        }

        [Test]
        public void SidePreviewCatalogHasReadableEntriesSeparateFromMain()
        {
            var path = "ExternalData/packs/base/quest/stories/index.json";
            if (!File.Exists(path)) Assert.Ignore("Local story pack not installed.");
            var rows = QuestStory.Candidates(File.ReadAllText(path));
            Assert.IsTrue(rows.Count > 0);
            var catalog = QuestService.ParseCatalog(File.ReadAllText("Assets/_Project/Configs/official-main-quests.json"));
            foreach (var item in rows)
            {
                Assert.IsFalse(catalog.Quests.Any(q => q.Id == item.Id));
                Assert.IsNotEmpty(item.Title);
                Assert.IsNotNull(Load(item.Id));
            }
        }

        [Test]
        public void RefuseTreasureDoesNotAdvance()
        {
            var story = Load(4);
            var choices = story.Nodes[story.Entry].Children;
            Assert.AreEqual(QuestStory.Exit, story.Next(story.Nodes[choices[1]],0,out int done));
            Assert.AreEqual(0,done);
            Assert.AreEqual("7#4_2#square",story.Next(story.Nodes[choices[0]],0,out _));
        }

        [Test]
        public void IndependentStoryBookmarksSurviveSaveRoundTrip()
        {
            var save = PlayerSaveProfile.CreateNew(1,"????");
            save.MainQuest.StoryBookmarks[4] = new StoryBookmark {Node = "14#4_3#library", StepsDone = 1};
            save.MainQuest.StoryBookmarks[395] = new StoryBookmark {Node = "188#395_1#lostland"};
            var restored = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(1,restored.MainQuest.StoryBookmarks[4].StepsDone);
            Assert.AreEqual("188#395_1#lostland",restored.MainQuest.StoryBookmarks[395].Node);
            Assert.IsFalse(QuestService.IsQuestCompleted(restored,395));
        }

        [TestCase(250,7)]
        [TestCase(253,5)]
        [TestCase(470,5)]
        [TestCase(395,1)]
        [TestCase(4,4)]
        public void StoryRoutesStopOnlyAtExpectedGate(int id, int expected)
        {
            var story = Load(id);
            int done = 0;
            var key = story.Entry;
            for (int i=0; i<400; i++)
            {
                var node = story.Nodes[key];
                if (node.Children.Count > 0 && story.Nodes[node.Children[0]].Kind == "choice")
                    node = story.Nodes[node.Children[id == 4 && node.Children.Count == 3 ? 2 : 0]];
                var next = story.Next(node,done,out var advanced);
                if (next.StartsWith("!"))
                {
                    Assert.AreEqual(id == 4 ? QuestStory.Wait : QuestStory.End,next,key);
                    if (id == 4) Assert.AreEqual("fight",node.Get("action"),key);
                    Assert.AreEqual(expected,advanced);
                    return;
                }
                done = advanced;
                key = next;
            }
            Assert.Fail("Unexpected loop");
        }

        [Test]
        public void CannotSettleFromMissingOrOutOfOrderEvent()
        {
            var story = QuestStory.Parse(@"{'id':2,'entry':'a','steps':[1,2],'nodes':{'a':{'attrs':{'taskKey':'2_2'}}}}",2);
            Assert.AreEqual(QuestStory.Wait,story.Next(story.Nodes["a"],0,out _));
            Assert.AreEqual(QuestStory.End,story.Next(story.Nodes["a"],1,out _));
            Assert.AreEqual(QuestStory.Wait,story.Next(new StoryNode(),0,out _));
        }
    }
}
