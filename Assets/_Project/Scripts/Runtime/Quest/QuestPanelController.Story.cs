using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Aoqi.Runtime.Quest
{
    public sealed partial class QuestPanelController
    {
        static string StoryPath(string name) =>
            Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "quest", "stories", name + ".json");

        QuestBattleCatalog battleCatalog;
        QuestInteractionCatalog interactionCatalog;
        IQuestInteractionHandler interactionHandler;

        QuestBattleCatalog Battles => battleCatalog ??= LoadConfig("quest-battles.json", QuestBattleCatalog.Parse);
        QuestInteractionCatalog Interactions => interactionCatalog ??= LoadConfig("quest-interactions.json", QuestInteractionCatalog.Parse);

        static T LoadConfig<T>(string name, Func<string, T> parse) where T : new()
        {
            try
            {
                return parse(File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Configs", name)));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Failed loading {name}: {e.Message}");
                return new T();
            }
        }

        void Notice(string text) => talkView.Open(new[] {
            new OfficialDialogueLine { Speaker = "任务提示", Text = text }
        }, null);

        internal void GreetWorldNpc(string name) => talkView.Open(new[] {
            new OfficialDialogueLine { Speaker = name, Text = "你好呀，小奥奇！" }
        }, null);

        void Prompt(string title, string text, IEnumerable<string> labels, Action<int> choose)
        {
            var line = new OfficialDialogueLine { Speaker = title, Text = text };
            foreach (var label in labels) line.Choices.Add(new OfficialDialogueChoice { Text = label });
            talkView.Open(new[] { line }, null, select: choose);
        }

        /// <summary>
        /// Entry point when clicking a quest's 「现在就去」 in TaskPanelV2.
        /// If the active host implements IQuestSceneStageHost and supports this quest's world loop (e.g. Task 395),
        /// follows official Flash Tpv2AreaPanel.jumpScene(): closes panel -> moves to target scene -> highlights NPC (! / ?).
        /// </summary>
        void StartQuestPlaythrough(OfficialQuestDef quest, bool replayOnly)
        {
            hoverTooltip?.gameObject.SetActive(false);
            if (!replayOnly && QuestService.GetQuestStatus(activeSave, Catalog, quest.Id) != QuestStatus.Available) return;

            if (!replayOnly && worldHost is IQuestSceneStageHost sceneHost && sceneHost.SupportsQuestWorldLoop(quest.Id))
            {
                ResolveWorldStartTarget(quest.Id, out string targetScene, out int targetNpc, out bool accepted);
                sceneHost.FocusQuestInWorld(quest.Id, targetScene, targetNpc, accepted, autoStartDialogue: false);
                return;
            }

            RunQuestStory(quest, sideItem: null, replayOnly: replayOnly, inWorldLoop: false);
        }

        void StartSideQuestPlaythrough(StoryIndexItem item, bool replayOnly)
        {
            hoverTooltip?.gameObject.SetActive(false);
            if (item == null) return;
            if (!replayOnly && QuestService.GetSideQuestStatus(activeSave, Catalog, item) != QuestStatus.Available) return;
            var def = new OfficialQuestDef { Id = item.Id, Name = item.Title };
            RunQuestStory(def, sideItem: item, replayOnly: replayOnly, inWorldLoop: false);
        }

        /// <summary>
        /// Entry point when the player clicks an in-scene NPC (or its head ! / ? icon) inside the world stage.
        /// Mirrors official Npc.onClickAndHit -> Task395Initialler scene/step routing.
        /// </summary>
        public void InteractWithWorldNpc(int questId, string currentScene, int npcId)
        {
            EnsureBound();
            if (activeSave == null || Catalog == null) return;
            var quest = Catalog.Quests.Find(q => q.Id == questId);
            if (quest == null) return;

            if (QuestService.IsQuestCompleted(activeSave, questId))
            {
                Prompt(quest.Name, $"《{quest.Name}》已经完成了！要重温一遍这段剧情吗？",
                    new[] { "剧情回顾", "先不了" }, i =>
                    {
                        if (i == 0) RunQuestStory(quest, sideItem: null, replayOnly: true, inWorldLoop: false);
                    });
                return;
            }

            if (QuestService.GetQuestStatus(activeSave, Catalog, questId) != QuestStatus.Available)
            {
                Notice($"《{quest.Name}》尚未满足前置条件。");
                return;
            }

            // Only the preview stage hosts Task 395's three Flash scenes.
            if (questId == 395 && (currentScene == "square" || currentScene == "lostland" || currentScene == "secretforest"))
            {
                ResolveWorldStartTarget(questId, out string expectedScene, out int expectedNpc, out bool accepted);
                if (accepted && !string.Equals(expectedScene, currentScene, StringComparison.Ordinal))
                {
                    string destName = expectedScene == "lostland" ? "失落之地" : expectedScene == "secretforest" ? "神秘森林" : expectedScene;
                    Prompt(quest.Name, $"小诺已经在【{destName}】等你了，要现在赶过去吗？",
                        new[] { $"前往{destName}", "稍后再去" }, i =>
                        {
                            if (i == 0 && worldHost is IQuestSceneStageHost sh)
                                sh.FocusQuestInWorld(questId, expectedScene, expectedNpc, isAccepted: true, autoStartDialogue: true);
                        });
                    return;
                }
            }

            RunQuestStory(quest, sideItem: null, replayOnly: false, inWorldLoop: true);
        }

        void ResolveWorldStartTarget(int questId, out string scene, out int npcId, out bool isAccepted)
        {
            isAccepted = false;
            scene = "square";
            npcId = 7;
            if (activeSave?.MainQuest?.StoryBookmarks != null
                && activeSave.MainQuest.StoryBookmarks.TryGetValue(questId, out var mark)
                && mark != null && !string.IsNullOrEmpty(mark.Node))
            {
                isAccepted = true;
                if (questId == 395)
                {
                    if (mark.Node.Contains("#xiaoNuoTalk") || mark.Node.Contains("#after395Mv2"))
                    {
                        scene = "secretforest";
                        npcId = mark.Node.StartsWith("13#", StringComparison.Ordinal) ? 13 : 188;
                    }
                    else
                    {
                        scene = "lostland";
                        npcId = 188;
                    }
                }
            }
        }

        void RunQuestStory(OfficialQuestDef quest, StoryIndexItem sideItem, bool replayOnly, bool inWorldLoop)
        {
            QuestStory story;
            try { story = QuestStory.Parse(File.ReadAllText(StoryPath(quest.Id.ToString())), quest.Id); }
            catch (Exception e)
            {
                Debug.LogWarning(e.Message);
                Notice($"《{quest.Name}》剧情数据不可用，请检查本地任务资源包。");
                return;
            }

            var bookmarks = activeSave.MainQuest.StoryBookmarks;
            if (!replayOnly && bookmarks == null) bookmarks = activeSave.MainQuest.StoryBookmarks = new();
            if (!replayOnly && bookmarks.TryGetValue(quest.Id, out var mark) && mark != null
                && mark.Node != null && story.Nodes.ContainsKey(mark.Node))
            {
                if (inWorldLoop)
                {
                    // In world-scene NPC interaction, clicking the ? NPC directly resumes from the saved step.
                    ShowStory(quest, sideItem, story, mark.Node, mark.StepsDone, replay: false, inWorldLoop: true);
                    return;
                }
                Prompt(quest.Name, "上次的剧情已保存。", new[] { "继续剧情", "从头开始", "返回" }, i =>
                {
                    if (i == 0) ShowStory(quest, sideItem, story, mark.Node, mark.StepsDone, false, false);
                    if (i == 1)
                    {
                        bookmarks.Remove(quest.Id);
                        onSaveChanged?.Invoke();
                        ShowStory(quest, sideItem, story, story.Entry, 0, false, false);
                    }
                });
                return;
            }
            ShowStory(quest, sideItem, story, story.Entry, 0, replayOnly, inWorldLoop);
        }

        void ShowStory(OfficialQuestDef quest, StoryIndexItem sideItem, QuestStory story, string key, int done, bool replay, bool inWorldLoop)
        {
            if (closing) return;
            var node = story.Nodes[key];
            if (node.Kind == "media") { Follow(key); return; }
            string Expand(string text) => text.Replace("#username#", activeSave.PlayerName ?? "小奥奇");
            var line = new OfficialDialogueLine
            {
                Speaker = string.IsNullOrEmpty(node.Speaker) ? quest.Name : node.Speaker,
                Npc = node.Npc,
                Text = Expand(node.Get("str"))
            };
            var choices = node.Children.Where(k => story.Nodes[k].Kind == "choice").ToList();
            foreach (var option in choices)
                line.Choices.Add(new OfficialDialogueChoice { Text = Expand(story.Nodes[option].Get("str")) });
            int.TryParse(node.Get("iconId"), out var icon);

            // When running inside the live world stage, let the real stage map & standing NPC show behind the dialogue box.
            string overlayScene = null;
            if (!inWorldLoop && quest.Id == 395 && key.Contains("#395_1#"))
                overlayScene = key.Contains("#xiaoNuoTalk") || key.Contains("#after395Mv2") ? "secretforest" : "lostland";

            talkView.Open(new[] { line }, () => Follow(key), select: i => Follow(choices[i]),
                icon: Math.Max(1, icon), scene: overlayScene);

            void Follow(string selectedKey)
            {
                var selected = story.Nodes[selectedKey];
                var media = story.Media(selected);
                if (media != "" && !story.Events.ContainsKey(media))
                {
                    Notice("本段媒体事件缺失，任务进度已保留。");
                    return;
                }
                if (media != "" || (quest.Id == 4 && selected.Get("action") == "task3step1"))
                {
                    var video = $"story_{quest.Id}_{media.Substring(media.IndexOf('@') + 1)}";
                    if (media != "" && store.HasMovie(video))
                    {
                        moviePlayer.Play(video, media.StartsWith("comic@") ? "comicClose" : "skipHead",
                            () => Continue(selectedKey));
                        return;
                    }
                    var kind = media.StartsWith("comic@") ? "漫画" : "动画";
                    Prompt(quest.Name, $"这段{kind}尚未转换为可播放格式。可以跳过本段继续对白，或返回。",
                        new[] { "跳过本段", "返回" }, i => { if (i == 0) Continue(selectedKey); });
                }
                else Continue(selectedKey);
            }

            void SaveBookmark(string bookmarkKey, int stepsDone)
            {
                if (replay) return;
                activeSave.MainQuest.StoryBookmarks[quest.Id] = new StoryBookmark { Node = bookmarkKey, StepsDone = stepsDone };
                onSaveChanged?.Invoke();
            }

            void Continue(string selectedKey)
            {
                if (closing) return;
                var selected = story.Nodes[selectedKey];
                var next = story.Next(selected, done, out int advanced, out string act);
                if (next != QuestStory.Wait)
                {
                    Resume(selected, next, advanced);
                    return;
                }
                if (replay) { Notice("本段剧情预览到此结束。"); return; }

                // Resume from the visible line so cancelling can present the same choices again.
                var battle = Battles.Find(quest.Id, act);
                if (battle != null)
                {
                    SaveBookmark(key, done);
                    PromptBattleTransition(quest, battle, inWorldLoop);
                    return;
                }
                var interaction = Interactions.Find(quest.Id, act, selectedKey);
                if (interaction != null)
                {
                    SaveBookmark(key, done);
                    interactionHandler ??= new TalkViewQuestInteractionHandler(talkView);
                    if (interactionHandler.TryRunInteraction(quest, interaction, succeeded =>
                    {
                        if (closing) return;
                        var target = QuestInteractionCatalog.ResolvePostInteraction(story, interaction, done, succeeded, out int nextDone);
                        Resume(selected, target, nextDone);
                    })) return;
                }
                Debug.LogWarning($"Quest {quest.Id} awaiting event at {selectedKey}: {act}");
                Notice(QuestStory.DescribeGate(quest.Id, act).Summary);
            }

            void Resume(StoryNode selected, string next, int advanced)
            {
                if (next == QuestStory.Exit)
                {
                    if (!replay && done == 0 && activeSave.MainQuest.StoryBookmarks.Remove(quest.Id))
                        onSaveChanged?.Invoke();
                    if (worldHost is IQuestSceneStageHost sh) sh.RefreshWorldNpcs();
                    return;
                }
                if (next == QuestStory.End)
                {
                    if (replay) { Notice("剧情回顾结束。"); return; }
                    if (sideItem != null)
                    {
                        if (QuestService.GetSideQuestStatus(activeSave, Catalog, sideItem) != QuestStatus.Available) return;
                        activeSave.MainQuest.StoryBookmarks.Remove(quest.Id);
                        QuestService.CompleteSideQuest(activeSave, sideItem, grantRewards: Grant);
                        onSaveChanged?.Invoke();
                        rewardPopup.ShowWithTaskFinish(QuestService.BuildSideRewardDisplay(), activeSave, () =>
                        {
                            if (sidePanelOpen) RebuildSideQuestPanel();
                        });
                        return;
                    }
                    if (QuestService.GetQuestStatus(activeSave, Catalog, quest.Id) != QuestStatus.Available) return;
                    activeSave.MainQuest.StoryBookmarks.Remove(quest.Id);
                    QuestService.CompleteQuest(activeSave, Catalog, quest.Id, grantRewards: Grant);
                    onSaveChanged?.Invoke();
                    var display = quest.Rewards.Count > 0 ? quest.Rewards : new List<OfficialRewardItem>
                    {
                        new() { Icon = "coin", Name = "金币", Amount = 2000, Quality = 4 },
                        new() { Icon = "exp", Name = "经验果", Amount = 10, Quality = 1 }
                    };
                    rewardPopup.ShowWithTaskFinish(display, activeSave, () =>
                    {
                        if (worldHost is IQuestSceneStageHost sh) sh.RefreshWorldNpcs();
                        if (!inWorldLoop && currentRegion != null) RebuildRegionPanel();
                    });
                    return;
                }
                if (next == QuestStory.Wait)
                {
                    Notice("互动尚未完成，可以从上次的剧情继续。");
                    return;
                }
                SaveBookmark(next, advanced);

                // Official scene transition inside live world loop (e.g. Task 395: square -> lostland -> secretforest)
                if (inWorldLoop && worldHost is IQuestSceneStageHost stageHost)
                {
                    string nextScene = ResolveSceneTransition(quest.Id, selected, next);
                    if (!string.IsNullOrEmpty(nextScene) && !string.Equals(nextScene, stageHost.CurrentMapId, StringComparison.Ordinal))
                    {
                        stageHost.TransitionQuestScene(quest.Id, nextScene, () =>
                            ShowStory(quest, sideItem, story, next, advanced, replay, inWorldLoop: true));
                        return;
                    }
                    stageHost.RefreshWorldNpcs();
                }

                ShowStory(quest, sideItem, story, next, advanced, replay, inWorldLoop);
            }
        }

        static string ResolveSceneTransition(int questId, StoryNode selected, string nextKey)
        {
            string loadScene = selected.Get("loadScene");
            if (!string.IsNullOrEmpty(loadScene)) return loadScene;
            if (questId == 395 && selected.Get("action") == "changeScene395_1")
                return "secretforest";
            if (questId == 395 && !string.IsNullOrEmpty(nextKey))
            {
                if (nextKey.Contains("#xiaoNuoTalk") || nextKey.Contains("#after395Mv2")) return "secretforest";
                if (nextKey.Contains("#lostland") || nextKey.Contains("#after395Mv1")) return "lostland";
            }
            return null;
        }

        void PromptBattleTransition(OfficialQuestDef quest, QuestBattleDef battle, bool inWorldLoop)
        {
            int enemyCount = battle.EnemyUnitIds.Count(id => id > 0);
            int maxLv = battle.EnemyLevels.Length > 0 ? battle.EnemyLevels.Max() : 10;
            string desc = $"即将进入任务战斗：【{battle.Title}】\n敌方共 {enemyCount} 只精灵（最高 Lv.{maxLv}）。是否立即迎战？";
            Prompt(quest.Name, desc, new[] { "立即迎战", "稍后准备" }, idx =>
            {
                if (idx == 0) LaunchQuestBattle(quest, battle, inWorldLoop);
            });
        }

        void LaunchQuestBattle(OfficialQuestDef quest, QuestBattleDef battle, bool inWorldLoop)
        {
            var flow = GameFlowManager.EnsureInstance();
            string currentScene = SceneManager.GetActiveScene().name;
            bool isPreview = string.Equals(currentScene, "QuestPreview", StringComparison.Ordinal);

            if (isPreview)
                activeSave.HealAllBagPets();
            else if (!flow.TryValidateActiveFormationForBattle(out var qiqiTip))
            {
                GameFlowManager.NotifyQiqi(qiqiTip);
                Notice(qiqiTip);
                return;
            }

            BattleTransitionRequest req;
            try
            {
                req = BuildQuestBattleRequest(activeSave, battle, currentScene, inWorldLoop, isPreview);
            }
            catch (Exception e)
            {
                Notice(e.Message);
                return;
            }

            if (isPreview) flow.LaunchPreviewBattleScene(activeSave, req);
            else flow.LaunchBattleScene(req);
        }

        static BattleTransitionRequest BuildQuestBattleRequest(PlayerSaveProfile save, QuestBattleDef battle,
            string returnSceneName, bool inWorldLoop, bool isPreview)
        {
            var req = new BattleTransitionRequest
            {
                ChallengeId = battle.ChallengeKey,
                Title = battle.Title,
                ReturnMapId = save.CurrentMapId,
                ReturnSceneName = returnSceneName,
                ReturnToPanel = "quest",
                QuestId = battle.QuestId,
                QuestAction = battle.Action ?? "",
                QuestInWorldLoop = inWorldLoop,
                IsPreviewSession = isPreview,
                FormationA = save.Tactics.ActiveFormationId,
                FormationB = string.IsNullOrEmpty(battle.FormationB) ? "P" : battle.FormationB,
                Seed = (uint)(2013 + battle.QuestId * 31 + battle.MonsterId),
            };
            Array.Copy(battle.EnemyUnitIds, req.TeamBUnitIds, Math.Min(battle.EnemyUnitIds.Length, req.TeamBUnitIds.Length));
            Array.Copy(battle.EnemyLevels, req.TeamBLevels, Math.Min(battle.EnemyLevels.Length, req.TeamBLevels.Length));

            var pets = save.GetDeployedPets();
            if (isPreview && pets.Count == 0 && save.BagOrder.Count > 0)
            {
                var first = save.FindPet(save.BagOrder[0]);
                if (first != null) pets.Add((0, first));
            }
            foreach (var (slot, pet) in pets)
            {
                if (pet.CurrentHp <= 0) continue;
                req.TeamAPetInstanceIds[slot] = pet.InstanceId;
                req.TeamAUnitIds[slot] = pet.UnitId;
                req.TeamAInitialHp[slot] = pet.CurrentHp;
            }
            if (!Array.Exists(req.TeamAUnitIds, id => id != 0))
            {
                string formName = Aoqi.Runtime.UI.PetAssetCache.GetFormationName(save.Tactics.ActiveFormationId);
                throw new InvalidOperationException(pets.Count == 0
                    ? $"当前出战阵型【{formName}】里还没有放入精灵哦！先点击右下角【战术】放入精灵并设为出战阵型再来战斗吧～"
                    : $"当前出战阵型【{formName}】里的精灵体力都已经耗尽啦！快去【精灵医院】免费恢复体力，或在【战术】里换上健康精灵再来挑战吧～");
            }
            return req;
        }

        /// <summary>
        /// Resumes quest story playback immediately after returning from BattleSandbox.
        /// Works identically in both QuestPreview.unity and WorldScene.unity.
        /// </summary>
        public void ResumeAfterBattle(int questId, string action, bool victory, bool inWorldLoop)
        {
            EnsureBound();
            if (activeSave == null || Catalog == null) return;
            var quest = Catalog.Quests.Find(q => q.Id == questId);
            if (quest == null) return;

            var battle = Battles.Find(questId, action);
            if (battle == null) return;

            QuestStory story;
            try { story = QuestStory.Parse(File.ReadAllText(StoryPath(questId.ToString())), questId); }
            catch (Exception e)
            {
                Debug.LogWarning($"ResumeAfterBattle failed loading story {questId}: {e.Message}");
                return;
            }

            var bookmarks = activeSave.MainQuest.StoryBookmarks ??= new();
            int done = bookmarks.TryGetValue(questId, out var mark) && mark != null ? mark.StepsDone : 0;
            string nextNode = QuestBattleCatalog.ResolvePostBattle(story, battle, done, victory, out int nextDone);

            if (nextNode == QuestStory.End)
            {
                bookmarks.Remove(questId);
                QuestService.CompleteQuest(activeSave, Catalog, questId, grantRewards: Grant);
                onSaveChanged?.Invoke();
                var display = quest.Rewards.Count > 0 ? quest.Rewards : new List<OfficialRewardItem>
                {
                    new() { Icon = "coin", Name = "金币", Amount = 2000, Quality = 4 },
                    new() { Icon = "exp", Name = "经验果", Amount = 10, Quality = 1 }
                };
                rewardPopup.ShowWithTaskFinish(display, activeSave, () =>
                {
                    if (worldHost is IQuestSceneStageHost sh) sh.RefreshWorldNpcs();
                });
                return;
            }

            if (nextNode == QuestStory.Wait || !story.Nodes.ContainsKey(nextNode))
            {
                Notice(victory ? "战斗胜利，任务进度已保存。" : "战斗未获胜，整理好阵容后可再次挑战。");
                return;
            }

            bookmarks[questId] = new StoryBookmark { Node = nextNode, StepsDone = nextDone };
            onSaveChanged?.Invoke();
            ShowStory(quest, sideItem: null, story, nextNode, nextDone, replay: false, inWorldLoop: inWorldLoop);
        }
    }
}
