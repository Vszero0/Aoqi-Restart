using System.IO;
using System.Collections.Generic;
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
        [TestCase(310,7)]
        [TestCase(341,5)]
        [TestCase(424,5)]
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

        [TestCase(5, 1, "Task5_2onStartFight", "fight")]
        [TestCase(49, 3, "fightwithlinger", "fight")]
        [TestCase(54, 0, "vsLuoEn", "fight")]
        [TestCase(123, 2, "showMovieMingDaoCome", "fight")]
        [TestCase(130, 3, "", "fight")]
        [TestCase(149, 2, "showPanelSupport", "minigame")]
        [TestCase(153, 5, "fightKarls", "fight")]
        [TestCase(155, 4, "hitkaersi", "fight")]
        [TestCase(189, 3, "fillininfo", "minigame")]
        [TestCase(281, 0, "281fight", "fight")]
        [TestCase(289, 1, "playMovie2", "fight")]
        [TestCase(292, 3, "enterFight", "fight")]
        [TestCase(371, 2, "371_2start", "minigame")]
        [TestCase(465, 2, "task465Fight", "fight")]
        public void BlockedMainQuestsAdvanceToExactOfficialBattleOrMinigameGate(int id, int expectedDone, string expectedAction, string expectedGateKind)
        {
            var story = Load(id);
            int done = 0;
            var key = story.Entry;
            for (int i = 0; i < 400; i++)
            {
                var node = story.Nodes[key];
                if (node.Children.Count > 0 && story.Nodes[node.Children[0]].Kind == "choice")
                    node = story.Nodes[node.Children[0]];
                var next = story.Next(node, done, out var advanced);
                if (next == QuestStory.Wait)
                {
                    string action = node.Get("action");
                    var gate = QuestStory.DescribeGate(id, action);
                    Assert.AreEqual(expectedDone, advanced, $"Quest {id} stopped at {key} action={action}");
                    Assert.AreEqual(expectedAction, action, $"Quest {id} stopped at {key}");
                    Assert.AreEqual(expectedGateKind, gate.Kind, $"Quest {id} gate mismatch");
                    Assert.IsNotEmpty(gate.Summary);
                    return;
                }
                if (next == QuestStory.End)
                    Assert.Fail($"Quest {id} unexpectedly completed before gate {expectedAction}");
                done = advanced;
                key = next;
            }
            Assert.Fail($"Quest {id} loop");
        }

        [Test]
        public void SideQuestCompletionDoesNotAffectMainlineProgressAndGrantsRewardOnce()
        {
            var catalog = QuestService.ParseCatalog(File.ReadAllText("Assets/_Project/Configs/official-main-quests.json"));
            QuestStory.LimitEra(catalog, 470);
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");
            long startGold = save.GetCurrency(CurrencyIds.Gold);
            var beforeMain = QuestService.GetGlobalStats(save, catalog);

            var sideItem = new StoryIndexItem { Id = 6, Title = "不败传说（上）", Kind = "candidate", SubCategory = "classic_side" };
            Assert.AreEqual(QuestStatus.Available, QuestService.GetSideQuestStatus(save, catalog, sideItem));

            var r1 = QuestService.CompleteSideQuest(save, sideItem);
            Assert.IsFalse(r1.AlreadyClaimed);
            Assert.IsTrue(QuestService.IsSideQuestCompleted(save, 6));
            Assert.IsFalse(QuestService.IsQuestCompleted(save, 6));
            Assert.AreEqual(QuestStatus.Completed, QuestService.GetSideQuestStatus(save, catalog, sideItem));
            Assert.AreEqual(startGold + 1500, save.GetCurrency(CurrencyIds.Gold));

            var afterMain = QuestService.GetGlobalStats(save, catalog);
            Assert.AreEqual(beforeMain.Completed, afterMain.Completed);
            Assert.AreEqual(beforeMain.Total, afterMain.Total);

            // Replaying completed side quest must not grant rewards again
            var r2 = QuestService.CompleteSideQuest(save, sideItem);
            Assert.IsTrue(r2.AlreadyClaimed);
            Assert.AreEqual(startGold + 1500, save.GetCurrency(CurrencyIds.Gold));
        }

        [Test]
        public void QuestBattleCatalogEntriesAllReferenceValidStoryNodesAndWinLoseBranches()
        {
            var battles = QuestBattleCatalog.Parse(File.ReadAllText("Assets/_Project/Configs/quest-battles.json"));
            Assert.AreEqual(17, battles.Battles.Count);
            foreach (var b in battles.Battles)
            {
                var story = Load(b.QuestId);
                Assert.IsNotEmpty(b.Title);
                Assert.IsTrue(b.EnemyUnitIds.Any(id => id > 0), $"Quest {b.QuestId} battle has no enemies");
                Assert.IsTrue(story.Nodes.ContainsKey(b.WinNode), $"Quest {b.QuestId} missing winNode {b.WinNode}");
                Assert.IsTrue(story.Nodes.ContainsKey(b.LoseNode), $"Quest {b.QuestId} missing loseNode {b.LoseNode}");
            }
        }

        static QuestInteractionCatalog LoadInteractions() =>
            QuestInteractionCatalog.Parse(File.ReadAllText("Assets/_Project/Configs/quest-interactions.json"));

        [Test]
        public void QuestInteractionCatalogEntriesAllReferenceValidStoryNodesAndSteps()
        {
            var catalog = LoadInteractions();
            Assert.AreEqual(21, catalog.Interactions.Count);
            foreach (var def in catalog.Interactions)
            {
                var story = Load(def.QuestId);
                string label = $"Quest {def.QuestId} {def.Action} {def.NodeKey}";
                Assert.AreSame(def, catalog.Find(def.QuestId, def.Action, def.NodeKey), label);
                if (!string.IsNullOrEmpty(def.NodeKey))
                    Assert.IsTrue(story.Nodes.ContainsKey(def.NodeKey), label);
                else
                    Assert.IsTrue(story.Nodes.Values.Any(n => n.Get("action") == def.Action)
                        || story.Events.Values.Any(e => e.TryGetValue("after", out var after)
                            && after.Split('|').Contains("action@" + def.Action)), label);
                foreach (string target in new[] { def.SuccessNode, def.FailNode })
                    if (!string.IsNullOrEmpty(target)) Assert.IsTrue(story.Nodes.ContainsKey(target), label + " " + target);
                CollectionAssert.IsSubsetOf(def.FinishSteps, story.Steps.Select(step => story.Id + "_" + step), label);
                foreach (var step in def.Steps)
                {
                    Assert.IsNotEmpty(step.Prompt, label);
                    if (step.CorrectIndex >= 0) Assert.IsNotEmpty(step.WrongHint, label);
                }
            }
        }

        [Test]
        public void All65PreMiracleMainQuestsCompleteEndToEndWithBattleAndInteractionBridges()
        {
            var catalog = QuestService.ParseCatalog(File.ReadAllText("Assets/_Project/Configs/official-main-quests.json"));
            QuestStory.LimitEra(catalog, 470);
            Assert.AreEqual(65, catalog.Quests.Select(q => q.Id).Distinct().Count());
            var battles = QuestBattleCatalog.Parse(File.ReadAllText("Assets/_Project/Configs/quest-battles.json"));
            var interactions = LoadInteractions();
            var seenInteractions = new HashSet<QuestInteractionDef>();
            var seenBattles = new HashSet<QuestBattleDef>();
            foreach (var quest in catalog.Quests)
            {
                var story = Load(quest.Id);
                int done = 0;
                string key = story.Entry;
                for (int i = 0; i < 400 && key != QuestStory.End; i++)
                {
                    var options = story.Nodes[key].Children.Where(k => story.Nodes[k].Kind == "choice").ToList();
                    string selected = options.Count == 0 ? key : options[quest.Id == 4 && options.Count == 3 ? 2 : 0];
                    string next = story.Next(story.Nodes[selected], done, out int advanced, out string action);
                    string label = $"Quest {quest.Id} at {selected}, done={done}, action={action}";
                    if (next == QuestStory.Wait)
                    {
                        var battle = battles.Find(quest.Id, action);
                        if (battle != null)
                        {
                            // Exercise Q5's distinct retry action and Q49's inverted XML labels.
                            bool firstAttempt = seenBattles.Add(battle);
                            bool loseOnce = firstAttempt && (action == "Task5_5onStartFight" || action == "fightwithlinger");
                            next = QuestBattleCatalog.ResolvePostBattle(story, battle, done, !loseOnce, out advanced);
                        }
                        else
                        {
                            var interaction = interactions.Find(quest.Id, action, selected);
                            Assert.IsNotNull(interaction, label);
                            bool firstAttempt = seenInteractions.Add(interaction);
                            bool succeed = !firstAttempt || string.IsNullOrEmpty(interaction.FailNode);
                            next = QuestInteractionCatalog.ResolvePostInteraction(story, interaction, done, succeed, out advanced);
                        }
                    }
                    Assert.IsTrue(next == QuestStory.End || story.Nodes.ContainsKey(next), label + " -> " + next);
                    done = advanced;
                    key = next;
                }
                Assert.AreEqual(QuestStory.End, key, $"Quest {quest.Id} loop at {key}");
                Assert.AreEqual(story.Steps.Count, done, $"Quest {quest.Id} incomplete steps");
            }
            CollectionAssert.AreEquivalent(interactions.Interactions, seenInteractions);
            CollectionAssert.AreEquivalent(battles.Battles, seenBattles);
        }

        [Test]
        public void InteractionFailureRoutesToFailNodeWithoutAdvancingStep()
        {
            var interactions = LoadInteractions();
            var repair = interactions.Find(5, "MendRobot");
            Assert.AreEqual("33#5_3#afterMendRobotFail",
                QuestInteractionCatalog.ResolvePostInteraction(Load(5), repair, 2, false, out int done));
            Assert.AreEqual(2, done);
            var quiz = interactions.Find(189, "fillininfo");
            Assert.AreEqual(QuestStory.Wait,
                QuestInteractionCatalog.ResolvePostInteraction(Load(189), quiz, 3, false, out done));
            Assert.AreEqual(3, done);
        }

        [TestCase(4, true, 6)]
        [TestCase(54, true, 6)]
        [TestCase(123, true, 4)]
        [TestCase(153, true, 8)]
        [TestCase(289, true, 7)]
        [TestCase(292, true, 7)]
        [TestCase(465, true, 6)]
        public void CombatMainQuestsCompleteEndToEndWhenBattleBridgeResolvesVictory(int id, bool victory, int expectedSteps)
        {
            var battles = QuestBattleCatalog.Parse(File.ReadAllText("Assets/_Project/Configs/quest-battles.json"));
            var story = Load(id);
            int done = 0;
            var key = story.Entry;
            int battlesFought = 0;
            for (int i = 0; i < 400; i++)
            {
                var node = story.Nodes[key];
                if (node.Children.Count > 0 && story.Nodes[node.Children[0]].Kind == "choice")
                    node = story.Nodes[node.Children[id == 4 && node.Children.Count == 3 ? 2 : 0]];
                var next = story.Next(node, done, out var advanced);
                if (next == QuestStory.Wait)
                {
                    var b = battles.Find(id, node.Get("action"));
                    Assert.IsNotNull(b, $"Quest {id} unexpected wait at {key} action={node.Get("action")}");
                    battlesFought++;
                    next = QuestBattleCatalog.ResolvePostBattle(story, b, done, victory, out advanced);
                }
                if (next == QuestStory.End)
                {
                    Assert.GreaterOrEqual(battlesFought, 1);
                    Assert.AreEqual(expectedSteps, advanced);
                    return;
                }
                Assert.AreNotEqual(QuestStory.Exit, next, $"Quest {id} exited unexpectedly at {key}");
                done = advanced;
                key = next;
            }
            Assert.Fail($"Quest {id} loop");
        }

        [Test]
        public void Task4BattleDefeatRoutesToFailDialogueWithoutAdvancingStep()
        {
            var battles = QuestBattleCatalog.Parse(File.ReadAllText("Assets/_Project/Configs/quest-battles.json"));
            var story = Load(4);
            var b = battles.Find(4, "fight");
            Assert.IsNotNull(b);

            string loseNode = QuestBattleCatalog.ResolvePostBattle(story, b, currentDone: 4, victory: false, out int loseDone);
            Assert.AreEqual("8#4_6#battlefail", loseNode);
            Assert.AreEqual(4, loseDone);

            string winNode = QuestBattleCatalog.ResolvePostBattle(story, b, currentDone: 4, victory: true, out int winDone);
            Assert.AreEqual("13#4_7#afterfight", winNode);
            Assert.AreEqual(5, winDone);
        }

        [Test]
        public void FlashHtmlRichTextConvertsCleanlyAndSlicesSafelyForTypewriter()
        {
            string raw = "在<font color='#FF6600'><b>图书馆</b></font></font>找<(￣︶￣)>线索！";
            string rich = QuestStory.ConvertFlashRichText(raw);
            Assert.AreEqual("在<color=#FF6600><b>图书馆</b></color>找<(￣︶￣)>线索！", rich);
            Assert.AreEqual(15, QuestStory.CountVisibleRichTextChars(rich));
            Assert.AreEqual("在<color=#FF6600><b>图</b></color>", QuestStory.SliceRichText(rich, 2));
            Assert.AreEqual("在<color=#FF6600><b>图书馆</b></color>找", QuestStory.SliceRichText(rich, 5));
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
