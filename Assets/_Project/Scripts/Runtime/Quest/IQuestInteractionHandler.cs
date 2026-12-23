using System;
using Aoqi.Data;

namespace Aoqi.Runtime.Quest
{
    public interface IQuestInteractionHandler
    {
        bool TryRunInteraction(OfficialQuestDef quest, QuestInteractionDef interaction, Action<bool> onComplete);
    }

    internal sealed class TalkViewQuestInteractionHandler : IQuestInteractionHandler
    {
        readonly QuestTalkView talkView;

        public TalkViewQuestInteractionHandler(QuestTalkView talkView) => this.talkView = talkView;

        public bool TryRunInteraction(OfficialQuestDef quest, QuestInteractionDef interaction, Action<bool> onComplete)
        {
            if (interaction == null || interaction.Steps.Count == 0) return false;
            int index = 0;
            string title = string.IsNullOrEmpty(interaction.Title) ? quest.Name : interaction.Title;
            bool canFail = !string.IsNullOrEmpty(interaction.FailNode);
            ShowStep();
            return true;

            void ShowStep()
            {
                var step = interaction.Steps[index];
                string prompt = step.Prompt;
                if (index == 0 && !string.IsNullOrEmpty(interaction.Prompt))
                    prompt = interaction.Prompt + "\n" + prompt;
                var line = new OfficialDialogueLine
                {
                    Speaker = title,
                    Text = $"[{index + 1}/{interaction.Steps.Count}] {prompt}"
                };
                foreach (string choice in step.Choices)
                    line.Choices.Add(new OfficialDialogueChoice { Text = choice });
                if (canFail)
                {
                    if (line.Choices.Count == 0) line.Choices.Add(new OfficialDialogueChoice { Text = "继续" });
                    line.Choices.Add(new OfficialDialogueChoice { Text = "暂缓" });
                }
                talkView.Open(new[] { line }, Advance, select: choice =>
                {
                    if (canFail && choice == line.Choices.Count - 1) onComplete(false);
                    else if (step.CorrectIndex == -1 || choice == step.CorrectIndex) Advance();
                    else
                    {
                        string hint = string.IsNullOrEmpty(step.WrongHint) ? "再试一次吧！" : step.WrongHint;
                        talkView.Open(new[] { new OfficialDialogueLine { Speaker = title, Text = hint } }, ShowStep);
                    }
                });
            }

            void Advance()
            {
                if (++index == interaction.Steps.Count) onComplete(true);
                else ShowStep();
            }
        }
    }
}
