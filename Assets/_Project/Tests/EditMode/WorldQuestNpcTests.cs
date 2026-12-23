using System.IO;
using System.Linq;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class WorldQuestNpcTests
    {
        static string Read(string file) => File.ReadAllText(Path.Combine("Assets", "_Project", "Configs", file));
        static WorldQuestNpcCatalog Npcs() => WorldQuestNpcCatalog.Parse(Read("world-quest-npcs.json"));
        static OfficialQuestCatalog Quests()
        {
            var quests = QuestService.ParseCatalog(Read("official-main-quests.json"));
            QuestStory.LimitEra(quests, 470);
            return quests;
        }

        [Test]
        public void WorldQuestNpcCatalogEntriesMatchOfficialQuestsAndWorldMaps()
        {
            var npcs = Npcs();
            var quests = Quests();
            var maps = WorldConfigReader.ParseMapCatalog(Read("world-maps.json"));
            Assert.AreEqual(7, npcs.GetNpcsForMap("square").Single().NpcId);
            Assert.AreEqual(21, npcs.GetNpcsForMap("xingshen").Single().NpcId);
            foreach (var npc in npcs.Npcs)
            {
                Assert.AreEqual(npc.MapId, WorldQuestNpcCatalog.NormalizeToWorldMapId(npc.FlashScene));
                Assert.IsTrue(maps.FindById(npc.MapId)?.Unlocked == true, npc.MapId);
                foreach (int id in npc.QuestIds)
                {
                    Assert.IsTrue(quests.Quests.Exists(q => q.Id == id), $"Missing quest {id}");
                    Assert.AreSame(npc, npcs.FindNpcForQuest(id));
                }
            }
        }

        [Test]
        public void NpcMarkerPriorityPrefersInProgressQuestionOverAvailableExclaim()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");
            var quests = Quests();
            var npc = Npcs().FindNpcForQuest(395);
            save.MainQuest.StoryBookmarks[4] = new StoryBookmark();
            save.MainQuest.StoryBookmarks[395] = new StoryBookmark { Node = "188#xiaoNuoTalk" };
            var state = WorldQuestNpcCatalog.ResolveNpcQuestState(npc, save, quests);
            Assert.AreEqual(395, state.QuestId);
            Assert.AreEqual(WorldNpcMarkerKind.Question, state.Marker);
        }

        [Test]
        public void CompletingHostedQuestAdvancesNpcMarkerToNextAvailableQuest()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");
            var quests = Quests();
            var npc = Npcs().FindNpcForQuest(4);
            WorldNpcQuestState Resolve() => WorldQuestNpcCatalog.ResolveNpcQuestState(npc, save, quests);
            Assert.AreEqual(4, Resolve().QuestId);
            QuestService.CompleteQuest(save, quests, 4);
            var next = Resolve();
            Assert.AreEqual(49, next.QuestId);
            Assert.AreEqual(WorldNpcMarkerKind.Exclaim, next.Marker);
            foreach (int id in npc.QuestIds)
                if (id != 4) QuestService.CompleteQuest(save, quests, id);
            Assert.IsFalse(Resolve().HasActiveQuest);
        }
    }
}
