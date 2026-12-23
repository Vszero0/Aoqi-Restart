using System.Collections.Generic;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public sealed class QuestInteractionStep
    {
        public string Prompt { get; set; } = "";
        public List<string> Choices { get; set; } = new();
        public int CorrectIndex { get; set; } = -1;
        public string WrongHint { get; set; } = "";
    }

    public sealed class QuestInteractionDef
    {
        public int QuestId { get; set; }
        public string Action { get; set; } = "";
        public string NodeKey { get; set; } = "";
        public string Mode { get; set; } = "";
        public string Title { get; set; } = "";
        public string Prompt { get; set; } = "";
        public List<QuestInteractionStep> Steps { get; set; } = new();
        public string SuccessNode { get; set; } = "";
        public string FailNode { get; set; } = "";
        public List<string> FinishSteps { get; set; } = new();
    }

    public sealed class QuestInteractionCatalog
    {
        [JsonProperty("interactions", Required = Required.Always)]
        public List<QuestInteractionDef> Interactions { get; set; } = new();

        public static QuestInteractionCatalog Parse(string json)
        {
            var catalog = JsonConvert.DeserializeObject<QuestInteractionCatalog>(json,
                new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error });
            if (catalog == null) throw new JsonException("Invalid quest-interactions.json");
            foreach (var def in catalog.Interactions)
            {
                if (def.QuestId <= 0 || (string.IsNullOrEmpty(def.Action) && string.IsNullOrEmpty(def.NodeKey))
                    || def.Mode is not ("quiz" or "pages" or "choice" or "tap" or "guide")
                    || def.Steps.Count == 0 || def.Steps.Exists(s => s.CorrectIndex < -1 || s.CorrectIndex >= s.Choices.Count))
                    throw new JsonException($"Invalid interaction for quest {def.QuestId}: {def.Action}");
            }
            return catalog;
        }

        public QuestInteractionDef Find(int questId, string action, string nodeKey = "") =>
            Interactions.Find(def => def.QuestId == questId &&
                ((!string.IsNullOrEmpty(action) && def.Action == action)
                || (!string.IsNullOrEmpty(def.NodeKey) && def.NodeKey == nodeKey)));

        public static string ResolvePostInteraction(QuestStory story, QuestInteractionDef def,
            int currentDone, bool succeeded, out int nextDone)
        {
            nextDone = currentDone;
            if (succeeded)
            {
                foreach (var step in def.FinishSteps)
                    if (nextDone >= 0 && nextDone < story.Steps.Count && step == story.Id + "_" + story.Steps[nextDone])
                        nextDone++;
            }
            string target = succeeded ? def.SuccessNode : def.FailNode;
            if (string.IsNullOrEmpty(target))
                return nextDone >= story.Steps.Count ? QuestStory.End : QuestStory.Wait;
            return story.Nodes.ContainsKey(target) ? target : QuestStory.Wait;
        }
    }
}
