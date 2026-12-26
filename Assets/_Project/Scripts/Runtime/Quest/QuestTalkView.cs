using System;
using System.Collections.Generic;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Quest
{
    internal sealed class QuestTalkView
    {
        readonly QuestAssetStore store;
        readonly QuestMoviePlayer moviePlayer;
        readonly RectTransform root;
        readonly CanvasGroup questPanel;
        readonly Image backdrop;
        readonly Image portrait;
        int expression;
        readonly Image nextArrow;
        readonly Text speakerLabel;
        readonly Text bodyLabel;
        readonly RectTransform choicesRoot;

        List<OfficialDialogueLine> lines = new();
        int lineIndex;
        int shownVisibleChars;
        int currentTotalVisibleChars;
        float typeElapsed;
        bool open;
        Action onFinished;
        Action onCancelled;
        Action<int> onSelect;

        public bool IsOpen => open;

        public QuestTalkView(Transform stageParent, QuestAssetStore store, QuestMoviePlayer moviePlayer, CanvasGroup panel)
        {
            questPanel = panel;
            this.store = store;
            this.moviePlayer = moviePlayer;

            root = QuestAssetStore.Node(stageParent, "OfficialTalkOverlay", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            backdrop = QuestAssetStore.Node(root, "StoryMap", 0, 0, QuestAssetStore.StageWidth,
                QuestAssetStore.StageHeight).gameObject.AddComponent<Image>();
            backdrop.raycastTarget = false;
            var dimmer = store.PlaceDimmer(root, "TalkDimmer", new Color(0, 0, 0, 0.25f), true);
            store.BindClick(dimmer, Advance, false);

            // 01_Frame_Static: official dialogue box from npcservice_res
            var frameGroup = QuestAssetStore.Node(root, "01_Frame_Static", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            var dlgBg = store.PlaceSprite(frameGroup, "dialogue", raycast: true);
            if (dlgBg != null) store.BindClick(dlgBg, Advance, false);

            // 02_Core_Classic: official npc1381 旁白之书, speaker text, body text, next arrow, choices, skip
            var coreGroup = QuestAssetStore.Node(root, "02_Core_Classic", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            portrait = QuestAssetStore.Node(coreGroup, "NpcIcon", 0, 0, 800, 1120).gameObject.AddComponent<Image>();
            portrait.raycastTarget = false;
            var tm = store.Layout.Talk;
            speakerLabel = store.Label(coreGroup, "", tm.NameX, tm.NameY, 520, 44, 32, QuestAssetStore.Hex(0xffb000), TextAnchor.MiddleLeft, true);
            bodyLabel = store.Label(coreGroup, "", tm.TextX, tm.TextY, tm.Width, 160, 31, QuestAssetStore.Hex(0xf5e9cd), TextAnchor.UpperLeft, false);
            bodyLabel.lineSpacing = 1f;
            bodyLabel.supportRichText = true;
            bodyLabel.horizontalOverflow = HorizontalWrapMode.Wrap;

            nextArrow = store.PlaceSprite(coreGroup, "next", raycast: true);
            if (nextArrow != null) store.BindClick(nextArrow, Advance);

            choicesRoot = QuestAssetStore.Node(coreGroup, "ChoicesContainer", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);

            var skipImg = store.PlaceSprite(coreGroup, "skip", raycast: true);
            if (skipImg != null) store.BindClick(skipImg, Cancel);

            // 03_Modern_Optional: reserved empty group (online danmaku bar omitted for single-player)
            QuestAssetStore.Node(root, "03_Modern_Optional", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);

            root.gameObject.SetActive(false);
        }

        public void Open(IReadOnlyList<OfficialDialogueLine> dialogue, Action finished, Action cancelled = null, Action<int> select = null,
            int icon = 1, string scene = null)
        {
            expression = icon;
            backdrop.sprite = store.StoryBackdrop(scene);
            backdrop.enabled = backdrop.sprite != null;
            questPanel.alpha = 0f;
            questPanel.blocksRaycasts = false;
            lines.Clear();
            foreach (var line in dialogue) Paginate(line);
            onFinished = finished;
            onCancelled = cancelled;
            onSelect = select;
            lineIndex = 0;
            open = true;
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            ShowCurrentLine();
        }

        void ShowCurrentLine()
        {
            if (lineIndex >= lines.Count)
            {
                Finish();
                return;
            }
            var line = lines[lineIndex];
            typeElapsed = 0f;
            shownVisibleChars = 0;
            currentTotalVisibleChars = QuestStory.CountVisibleRichTextChars(line.Text);
            speakerLabel.text = string.IsNullOrEmpty(line.Speaker) ? "旁白之书" : line.Speaker;
            bodyLabel.text = "";

            portrait.sprite = store.Portrait(line.Npc, expression);
            portrait.enabled = portrait.sprite != null;
            bodyLabel.rectTransform.sizeDelta = new Vector2(store.Layout.Talk.Width, BodyHeight(line.Choices));

            ClearChoices();
            bool hasChoices = line.Choices != null && line.Choices.Count > 0;
            if (nextArrow != null) nextArrow.gameObject.SetActive(!hasChoices);
            if (hasChoices) BuildChoices(line.Choices);
            choicesRoot.gameObject.SetActive(hasChoices && string.IsNullOrEmpty(line.Text));
        }

        void ClearChoices()
        {
            for (int i = choicesRoot.childCount - 1; i >= 0; i--)
            {
                var child = choicesRoot.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }

        // All coordinates are in the 1920 x 1120 Flash stage. Keep the bottom of
        // the last choice inside the dialogue frame and paginate the text above it.
        const float ChoiceBottom = 1084;
        const float RowHeight = 52;
        const float IconSpace = 54;

        float Measure(string text, float width, int size)
        {
            var settings = bodyLabel.GetGenerationSettings(new Vector2(width, 0));
            settings.fontSize = size;
            return Mathf.Ceil(bodyLabel.cachedTextGeneratorForLayout.GetPreferredHeight(text, settings)
                / bodyLabel.pixelsPerUnit);
        }

        float OptionHeight(string text) =>
            Mathf.Max(RowHeight, Measure(text, store.Layout.Talk.Width - IconSpace - 12, 28) + 6);

        float BodyHeight(List<OfficialDialogueChoice> choices)
        {
            float available = ChoiceBottom - store.Layout.Talk.TextY;
            if (choices.Count > 3) return 0; // side-story directory uses a grid
            foreach (var option in choices) available -= OptionHeight(option.Text);
            return Mathf.Max(0, available - 6);
        }

        static string PreventWesternWordWrap(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(' ') < 0) return text;
            var chars = text.ToCharArray();
            bool inTag = false;
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] == '<') inTag = true;
                else if (chars[i] == '>') inTag = false;
                else if (!inTag && chars[i] == ' ') chars[i] = '\u00A0';
            }
            return new string(chars);
        }

        void Paginate(OfficialDialogueLine line)
        {
            string remaining = PreventWesternWordWrap(QuestStory.ConvertFlashRichText(line.Text ?? ""));
            float finalHeight = BodyHeight(line.Choices);
            float pageHeight = ChoiceBottom - store.Layout.Talk.TextY - 12;
            float width = store.Layout.Talk.Width;
            while (remaining.Length > 0 && Measure(remaining, width, 31) > finalHeight)
            {
                int lo = 1, hi = remaining.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (Measure(remaining.Substring(0, mid), width, 31) <= pageHeight) lo = mid;
                    else hi = mid - 1;
                }
                // Never split in the middle of a Unity rich-text tag (<color=...>, </color>, <b>, </b>).
                int lastOpen = remaining.LastIndexOf('<', Math.Min(lo - 1, remaining.Length - 1));
                int lastClose = remaining.LastIndexOf('>', Math.Min(lo - 1, remaining.Length - 1));
                if (lastOpen > lastClose && lastOpen > 0) lo = lastOpen;

                // Preserve the end of the sentence alongside the choices when possible.
                if (lo == remaining.Length && line.Choices.Count > 0)
                {
                    for (int i = lo - 1; i > 0; i--)
                    {
                        if (Measure(remaining.Substring(i), width, 31) > finalHeight) break;
                        lo = i;
                        if ("，。！？；、".IndexOf(remaining[i-1]) >= 0) break;
                    }
                }
                if (lo < remaining.Length && char.IsHighSurrogate(remaining[lo-1])) lo++;
                lines.Add(new OfficialDialogueLine { Speaker = line.Speaker, Npc = line.Npc,
                    Text = remaining.Substring(0, lo) });
                remaining = remaining.Substring(lo);
            }
            lines.Add(new OfficialDialogueLine { Speaker = line.Speaker, Npc = line.Npc,
                Text = remaining, Choices = line.Choices, Comic = line.Comic });
        }

        void BuildChoices(List<OfficialDialogueChoice> options)
        {
            var tm = store.Layout.Talk;
            bool grid = options.Count > 3;
            float y = ChoiceBottom;
            if (!grid) foreach (var option in options) y -= OptionHeight(option.Text);
            for (int i = 0; i < options.Count; i++)
            {
                int index = i;
                float x = tm.ChoiceX;
                float w = tm.Width;
                float h = grid ? RowHeight : OptionHeight(options[i].Text);
                if (grid)
                {
                    bool nav = i >= options.Count - 3;
                    w /= nav ? 3 : 2;
                    x += w * (nav ? i - (options.Count - 3) : i % 2);
                    y = ChoiceBottom - RowHeight * (nav ? 1 : 4 - i / 2);
                }
                var row = store.PlaceHitbox(choicesRoot, "Choice_" + i, x, y, w, h,
                    () => OnChoicePicked(index));
                store.PlaceSpriteAt(row.transform, "choice", 0, (h - 46) / 2, 46, 46, true, false);
                var label = store.Label(row.transform, QuestStory.ConvertFlashRichText(options[i].Text), IconSpace, 0, w - IconSpace - 12,
                    h, 28, QuestAssetStore.Hex(0xffb457), TextAnchor.MiddleLeft, true);
                label.supportRichText = true;
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                y += h;
            }
        }

        void OnChoicePicked(int index)
        {
            if (!open) return;
            var callback = onSelect;
            if (callback == null) { AdvanceToNextLine(); return; }
            Hide();
            callback(index);
        }

        void Hide()
        {
            questPanel.alpha = 1f;
            questPanel.blocksRaycasts = true;
            open = false;
            root.gameObject.SetActive(false);
            onFinished = onCancelled = null;
            onSelect = null;
        }

        public void Cancel()
        {
            if (!open) return;
            var callback = onCancelled;
            Hide();
            callback?.Invoke();
        }

        public void Tick(float deltaTime)
        {
            if (!open || moviePlayer.IsPlaying || lineIndex >= lines.Count) return;
            var full = lines[lineIndex].Text ?? "";
            if (shownVisibleChars >= currentTotalVisibleChars) return;

            typeElapsed += deltaTime;
            int chars = Mathf.Min(currentTotalVisibleChars, Mathf.FloorToInt(typeElapsed * 38f));
            if (chars != shownVisibleChars)
            {
                shownVisibleChars = chars;
                bodyLabel.text = chars >= currentTotalVisibleChars ? full : QuestStory.SliceRichText(full, chars);
            }
            if (shownVisibleChars >= currentTotalVisibleChars && lines[lineIndex].Choices.Count > 0)
                choicesRoot.gameObject.SetActive(true);
        }

        public void Advance()
        {
            if (!open || moviePlayer.IsPlaying || lineIndex >= lines.Count) return;
            var line = lines[lineIndex];
            var full = line.Text ?? "";
            if (shownVisibleChars < currentTotalVisibleChars)
            {
                shownVisibleChars = currentTotalVisibleChars;
                bodyLabel.text = full;
                if (line.Choices.Count > 0) choicesRoot.gameObject.SetActive(true);
                return;
            }
            if (line.Choices.Count > 0) return;
            AdvanceToNextLine();
        }

        void AdvanceToNextLine()
        {
            var line = lines[lineIndex];
            lineIndex++;
            if (!string.IsNullOrEmpty(line.Comic) && moviePlayer != null)
            {
                string movieKey = line.Comic == "1080com1" ? "task1080_cm1" : line.Comic;
                if (store.HasMovie(movieKey))
                {
                    moviePlayer.Play(movieKey, "comicClose", ShowCurrentLine);
                    return;
                }
            }
            ShowCurrentLine();
        }

        public void Finish()
        {
            if (!open) return;
            var cb = onFinished;
            Hide();
            cb?.Invoke();
        }
    }
}
