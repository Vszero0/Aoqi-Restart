using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using UnityEngine;

namespace Aoqi.Runtime.Quest
{
    public sealed partial class QuestPanelController
    {
        static string StoryPath(string name) =>
            Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "quest", "stories", name + ".json");

        void Notice(string text) => talkView.Open(new[] {
            new OfficialDialogueLine { Speaker = "任务提示", Text = text }
        }, null);

        void Prompt(string title, string text, IEnumerable<string> labels, Action<int> choose)
        {
            var line = new OfficialDialogueLine { Speaker = title, Text = text };
            foreach (var label in labels) line.Choices.Add(new OfficialDialogueChoice { Text = label });
            talkView.Open(new[] { line }, null, select: choose);
        }

        void AddStoryBrowser()
        {
            if (!File.Exists(StoryPath("index"))) return;
            var hit = store.PlaceHitbox(overviewCore, "SideStories", 132, 902, 246, 58, () =>
            {
                try { Browse(QuestStory.Candidates(File.ReadAllText(StoryPath("index"))), 0); }
                catch (Exception e) { Debug.LogWarning(e.Message); Notice("支线目录读取失败。"); }
            });
            hit.image.color = new Color(.10f,.16f,.26f,.94f);
            store.Label(hit.transform, "支线剧情预览", 0, 0, 246, 58, 28, QuestAssetStore.Hex(0xffe9a1),
                TextAnchor.MiddleCenter, true);
        }

        void Browse(List<StoryIndexItem> items, int page)
        {
            const int size = 6;
            int pages = (items.Count + size - 1) / size;
            if (pages == 0) { Notice("暂无可预览的支线剧情。"); return; }
            var rows = items.Skip(page * size).Take(size).ToList();
            var choices = rows.Select(x => x.Kind == "fragment" ? x.Title + "（片段）" : x.Title).ToList();
            choices.Add("上一页");
            choices.Add("下一页");
            choices.Add("返回");
            Prompt($"支线剧情预览　{page+1}/{pages}", "", choices, i =>
            {
                if (i < rows.Count) StartQuestPlaythrough(new OfficialQuestDef { Id = rows[i].Id, Name = rows[i].Title }, true);
                else if (i < rows.Count + 2) Browse(items, (page + pages + (i == rows.Count ? -1 : 1)) % pages);
            });
        }

        void StartQuestPlaythrough(OfficialQuestDef quest, bool replayOnly)
        {
            hoverTooltip.gameObject.SetActive(false);
            if (!replayOnly && QuestService.GetQuestStatus(activeSave, Catalog, quest.Id) != QuestStatus.Available) return;
            QuestStory story;
            try { story = QuestStory.Parse(File.ReadAllText(StoryPath(quest.Id.ToString())), quest.Id); }
            catch (Exception e)
            {
                Debug.LogWarning(e.Message);
                Notice($"《{quest.Name}》剧情数据不可用，请检查本地任务资源包。");
                return;
            }
            var bookmarks = activeSave.MainQuest.StoryBookmarks ??= new();
            if (!replayOnly && bookmarks.TryGetValue(quest.Id, out var mark) && mark != null
                && mark.Node != null && story.Nodes.ContainsKey(mark.Node))
            {
                Prompt(quest.Name, "上次的剧情已保存。", new[] {"继续剧情", "从头开始", "返回"}, i =>
                {
                    if (i == 0) ShowStory(quest, story, mark.Node, mark.StepsDone, false);
                    if (i == 1)
                    {
                        bookmarks.Remove(quest.Id);
                        onSaveChanged?.Invoke();
                        ShowStory(quest, story, story.Entry, 0, false);
                    }
                });
                return;
            }
            ShowStory(quest, story, story.Entry, 0, replayOnly);
        }

        void ShowStory(OfficialQuestDef quest, QuestStory story, string key, int done, bool replay)
        {
            if (closing) return;
            var node = story.Nodes[key];
            if (node.Kind == "media") { Follow(node); return; }
            string Expand(string text) => text.Replace("#username#", activeSave.PlayerName ?? "小奥奇");
            var line = new OfficialDialogueLine {
                Speaker = string.IsNullOrEmpty(node.Speaker) ? quest.Name : node.Speaker,
                Npc = node.Npc, Text = Expand(node.Get("str"))
            };
            var choices = node.Children.Select(k => story.Nodes[k]).Where(n => n.Kind == "choice").ToList();
            foreach (var option in choices)
                line.Choices.Add(new OfficialDialogueChoice { Text = Expand(option.Get("str")) });
            int.TryParse(node.Get("iconId"), out var icon);
            string scene = null;
            if (quest.Id == 395 && key.Contains("#395_1#"))
                scene = key.Contains("#xiaoNuoTalk") || key.Contains("#after395Mv2") ? "secretforest" : "lostland";
            talkView.Open(new[] { line }, () => Follow(node), select: i => Follow(choices[i]),
                icon: Math.Max(1, icon), scene: scene);

            void Follow(StoryNode selected)
            {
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
                            () => Continue(selected));
                        return;
                    }
                    var kind = media.StartsWith("comic@") ? "漫画" : "动画";
                    Prompt(quest.Name, $"这段{kind}尚未转换为可播放格式。可以跳过本段继续对白，或返回任务面板。",
                        new[] {"跳过本段", "返回面板"}, i => { if (i == 0) Continue(selected); });
                }
                else Continue(selected);
            }

            void Continue(StoryNode selected)
            {
                if (closing) return;
                var next = story.Next(selected, done, out int advanced);
                if (next == QuestStory.Exit)
                {
                    if (!replay && done == 0 && activeSave.MainQuest.StoryBookmarks.Remove(quest.Id))
                        onSaveChanged?.Invoke();
                    return;
                }
                if (next == QuestStory.End)
                {
                    if (replay) { Notice("剧情回顾结束。"); return; }
                    if (QuestService.GetQuestStatus(activeSave, Catalog, quest.Id) != QuestStatus.Available) return;
                    activeSave.MainQuest.StoryBookmarks.Remove(quest.Id);
                    QuestService.CompleteQuest(activeSave, Catalog, quest.Id, grantRewards: Grant);
                    onSaveChanged?.Invoke();
                    var display = quest.Rewards.Count > 0 ? quest.Rewards : new List<OfficialRewardItem>
                    {
                        new() { Icon = "coin", Name = "金币", Amount = 2000, Quality = 4 },
                        new() { Icon = "exp", Name = "经验果", Amount = 10, Quality = 1 }
                    };
                    rewardPopup.ShowWithTaskFinish(display, activeSave, RebuildRegionPanel);
                    return;
                }
                if (next == QuestStory.Wait || !story.Nodes.ContainsKey(next))
                {
                    Debug.LogWarning($"Quest {quest.Id} awaiting event at {key}: {selected.Get("action")}");
                    Notice(replay ? "本段剧情预览到此结束。" :
                        selected.Get("action") == "fight" ? "接下来需要进行任务战斗。战斗尚未接入，已保留进度。" :
                        "下一步需要尚未接入的场景或任务事件。任务未结算。");
                    return;
                }
                if (!replay)
                {
                    activeSave.MainQuest.StoryBookmarks[quest.Id] = new StoryBookmark { Node = next, StepsDone = advanced };
                    onSaveChanged?.Invoke();
                }
                ShowStory(quest, story, next, advanced, replay);
            }
        }
    }
}
