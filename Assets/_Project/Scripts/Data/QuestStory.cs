using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public sealed class StoryBookmark
    {
        public string Node = "";
        public int StepsDone;
    }

    public sealed class StoryNode
    {
        public string Kind, Speaker;
        public int Npc;
        public bool SceneEntry;
        public List<string> Children = new();
        public Dictionary<string,string> Attrs = new();
        public string Get(string key) => Attrs.TryGetValue(key, out var value) ? value : "";
    }

    public sealed class StoryIndexItem
    {
        public int Id;
        public string Title, Kind;
    }

    public sealed class QuestStory
    {
        public int Id;
        public string Entry;
        public List<int> Steps = new();
        public Dictionary<string, StoryNode> Nodes = new();
        public Dictionary<string, Dictionary<string,string>> Events = new();

        public static QuestStory Parse(string text, int expectedId)
        {
            var story = JsonConvert.DeserializeObject<QuestStory>(text);
            if (story == null || story.Id != expectedId || string.IsNullOrEmpty(story.Entry)
                || !story.Nodes.ContainsKey(story.Entry))
                throw new JsonException("Invalid story entry " + expectedId);
            return story;
        }

        public static List<StoryIndexItem> Candidates(string text) =>
            JsonConvert.DeserializeObject<List<StoryIndexItem>>(text).FindAll(x => x.Kind == "candidate" || x.Kind == "fragment");

        public static void LimitEra(OfficialQuestCatalog catalog, int lastId)
        {
            catalog.Quests.RemoveAll(q => q.Id > lastId);
            var valid = new HashSet<int>(catalog.Quests.Select(q => q.Id));
            foreach (var region in catalog.Regions)
            {
                foreach (var scene in region.Scenes)
                {
                    foreach (var chapter in scene.Chapters)
                        chapter.QuestIds.RemoveAll(id => !valid.Contains(id));
                    scene.Chapters.RemoveAll(ch => ch.QuestIds.Count == 0);
                }
                region.Scenes.RemoveAll(s => s.Chapters.Count == 0);
            }
            catalog.Regions.RemoveAll(r => r.Scenes.Count == 0);
        }

        // Only bind action callbacks whose destinations are known from the task scripts.
        static readonly Dictionary<string,string> Actions = new()
        {
            ["279:jump"] = "55#279_2#shadowcliff",
            ["395:changeScene395_1"] = "188#395_1#xiaoNuoTalk",
            ["4:task2step1"] = "13#4_2#qiqi",
            ["4:task2step2"] = "14#4_3#library",
            ["4:task3step1"] = "14#4_3#aftermovie",
            ["4:task3step2"] = "14#4_3#afterreadnews",
            ["4:choose1"] = "14#4_3#afterchoose1",
            ["4:choose2"] = "14#4_3#afterchoose2",
            ["4:choose3"] = "14#4_3#afterchoose3",
            ["4:findmsg"] = "13#4_3#afterfindmsg",
            ["4:task3step3"] = "2#4_4#itemshop",
            ["4:findlele"] = "13#4_4#qiqitips",
            ["4:tipsover"] = "3#4_5#hospital",
            ["4:gotofind"] = "13#4_5#qiqitalk",
            ["4:qiqiend"] = "8#4_6#windbellcrossing"
        };

        public string Media(StoryNode node) =>
            node.Get("movie") != "" ? "movie@" + node.Get("movie") :
            node.Get("comic") != "" ? "comic@" + node.Get("comic") : "";

        public const string End = "!complete", Exit = "!exit", Wait = "!wait";

        // Resolve a selected choice or the current line. Never infer completion from a leaf.
        public string Next(StoryNode node, int done, out int advanced)
        {
            advanced = done;
            if (node.Children.Count > 0)
                return node.Children.Count == 1 && Nodes[node.Children[0]].Kind == "context"
                    ? node.Children[0] : Wait;
            var talk = node.Get("talk");
            var action = node.Get("action");
            var task = node.Get("taskKey");
            var scene = node.Get("loadScene");
            var media = Media(node);
            if (media != "")
            {
                if (!Events.TryGetValue(media, out var evt)) return Wait;
                evt.TryGetValue("after", out var after);
                if (string.IsNullOrEmpty(after) && talk == "" && task == "" && action == "") return Wait;
                after ??= "";
                foreach (var token in after.Split(new[] {'|'}, StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = token.Split('@');
                    if (parts.Length != 2) return Wait;
                    switch (parts[0])
                    {
                        case "loadScene": scene = parts[1]; break;
                        case "talk": talk = parts[1]; break;
                        case "taskKey": task = parts[1]; break;
                        case "action": action = parts[1]; break;
                        case "movie":
                        case "comic": talk = token; break;
                        case "taskTips":
                        case "addNpc":
                        case "removeNpc": break;
                        default: return Wait;
                    }
                }
            }
            // NPC visibility changes have no world-side effect in the dialogue overlay.
            if (action.StartsWith("killNpc", StringComparison.OrdinalIgnoreCase)
                || action.StartsWith("removeNpc", StringComparison.OrdinalIgnoreCase)
                || action == "removeAllNpc") action = "";
            switch (Id + ":" + action)
            {
                case "279:removeAxiu": case "311:killendtask311": case "400:killendtask400":
                case "322:kill188": case "322:kill223": case "322:kill224":
                case "279:removeLuoenAndXiaonuo": case "279:removeXiaonuo":
                case "281:removeLuoen": case "281:removeXiaonuo":
                case "311:kill123": case "312:kill8":
                case "322:kill222": case "322:kill123": case "322:kill220":
                case "328:killall328": case "372:killall":
                case "377:dis": case "377:end": case "378:end":
                case "404:killTask404": case "405:killTask405":
                case "406:killTask406": case "407:killTask407":
                    action = "";
                    break;
            }
            if (action != "" && !Actions.TryGetValue(Id + ":" + action, out talk)) return Wait;
            if (Id == 4 && action != "")
            {
                int step = Array.IndexOf(new[] {"task2step2","task3step3","tipsover","qiqiend"}, action);
                if (step >= 0) task = "4_" + (step + 2);
            }
            if (task != "")
            {
                if (done < 0 || done >= Steps.Count || task != Id + "_" + Steps[done]) return Wait;
                advanced++;
                if (advanced == Steps.Count && talk == "") return End;
            }
            // Flash also encodes a portrait variant as npcId_iconId in some callback keys.
            if (!Nodes.ContainsKey(talk) && talk.Contains("#"))
            {
                int hash = talk.IndexOf('#');
                int variant = talk.IndexOf('_');
                if (variant > 0 && variant < hash && int.TryParse(talk.Substring(variant + 1, hash - variant - 1), out _))
                    talk = talk.Substring(0,variant) + talk.Substring(hash);
            }
            if (Id == 432 && talk == Entry && node.Get("starterId") == "432") talk = "340#432_1#jianfengzhidi";
            if (talk != "") return Nodes.ContainsKey(talk) ? talk : Wait;
            if (node.Get("starterId") == "" && task == "")
                return node.Kind == "choice" && node.Attrs.Keys.All(k => k == "str") ? Exit : Wait;
            if (node.Get("starterId") != "" && node.Get("starterId") != Id.ToString()) return Wait;
            if (Id == 250 && task == "250_1") return "194#250_2#wondericeberg";
            if (advanced >= Steps.Count) return Wait;
            string suffix = "#" + Id + "_" + Steps[advanced] + "#";
            var options = Nodes.Keys.Where(k => !k.Contains("/") && k.Contains(suffix)
                && (scene == "" || k.EndsWith("#" + scene, StringComparison.Ordinal))).ToList();
            if (Id == 4 && advanced == 0) return "7#4_2#square";
            var entrances = options.Where(k => Nodes[k].SceneEntry).ToList();
            if (entrances.Count == 1) return entrances[0];
            return options.Count == 1 ? options[0] : Wait;
        }
    }
}
