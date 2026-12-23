using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public sealed class QuestBattleDef
    {
        [JsonProperty("questId")] public int QuestId { get; set; }
        [JsonProperty("action")] public string Action { get; set; } = "";
        [JsonProperty("monsterId")] public int MonsterId { get; set; }
        [JsonProperty("title")] public string Title { get; set; } = "";
        [JsonProperty("scene")] public string Scene { get; set; } = "";
        [JsonProperty("formationB")] public string FormationB { get; set; } = "P";
        [JsonProperty("enemyUnitIds")] public int[] EnemyUnitIds { get; set; } = new int[PlayerSaveProfile.FormationSlotCount];
        [JsonProperty("enemyLevels")] public int[] EnemyLevels { get; set; } = new int[PlayerSaveProfile.FormationSlotCount];
        [JsonProperty("winNode")] public string WinNode { get; set; } = "";
        [JsonProperty("loseNode")] public string LoseNode { get; set; } = "";
        [JsonProperty("finishStepOnWin")] public string FinishStepOnWin { get; set; } = "";
        [JsonProperty("finishStepOnLose")] public string FinishStepOnLose { get; set; } = "";
        [JsonProperty("allowLoseAdvance")] public bool AllowLoseAdvance { get; set; }

        public string ChallengeKey => $"quest_{QuestId}_{MonsterId}";
    }

    public sealed class QuestBattleCatalog
    {
        [JsonProperty("battles")] public List<QuestBattleDef> Battles { get; set; } = new();

        public static QuestBattleCatalog Parse(string json)
        {
            var cat = JsonConvert.DeserializeObject<QuestBattleCatalog>(json);
            if (cat == null || cat.Battles == null)
                throw new JsonException("Invalid quest-battles.json");
            return cat;
        }

        public QuestBattleDef Find(int questId, string action)
        {
            string act = action ?? "";
            for (int i = 0; i < Battles.Count; i++)
            {
                var b = Battles[i];
                if (b.QuestId == questId && string.Equals(b.Action ?? "", act, StringComparison.Ordinal))
                    return b;
            }
            return null;
        }

        /// <summary>
        /// Pure post-battle state transition resolver.
        /// Mirrors official AS3 onBattleDispose / fightWin / fightLose callbacks without coupling to UnityEngine.
        /// </summary>
        public static string ResolvePostBattle(QuestStory story, QuestBattleDef battle, int currentDone, bool victory, out int nextDone)
        {
            nextDone = currentDone;
            if (story == null || battle == null) return QuestStory.Wait;

            string stepToFinish = victory ? battle.FinishStepOnWin : battle.FinishStepOnLose;
            if (!string.IsNullOrEmpty(stepToFinish) && nextDone >= 0 && nextDone < story.Steps.Count
                && stepToFinish == story.Id + "_" + story.Steps[nextDone])
            {
                nextDone++;
            }

            string target = victory ? battle.WinNode : battle.LoseNode;
            if (string.IsNullOrEmpty(target) && !victory && battle.AllowLoseAdvance)
                target = battle.WinNode;

            if (string.IsNullOrEmpty(target))
                return nextDone >= story.Steps.Count ? QuestStory.End : QuestStory.Wait;

            return story.Nodes.ContainsKey(target) ? target : QuestStory.Wait;
        }
    }
}
