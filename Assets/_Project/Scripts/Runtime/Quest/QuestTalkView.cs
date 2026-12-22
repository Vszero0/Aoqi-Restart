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
        readonly Image portrait;
        readonly Image nextArrow;
        readonly Text speakerLabel;
        readonly Text bodyLabel;
        readonly RectTransform choicesRoot;

        List<OfficialDialogueLine> lines = new();
        int lineIndex;
        float typeElapsed;
        bool open;
        Action onFinished;
        Action onCancelled;
        Action<int> onSelect;

        public bool IsOpen => open;

        public QuestTalkView(Transform stageParent, QuestAssetStore store, QuestMoviePlayer moviePlayer)
        {
            this.store = store;
            this.moviePlayer = moviePlayer;

            root = QuestAssetStore.Node(stageParent, "OfficialTalkOverlay", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            var dimmer = store.PlaceDimmer(root, "TalkDimmer", new Color(0, 0, 0, 0.25f), true);
            store.BindClick(dimmer, Advance, false);

            // 01_Frame_Static: official dialogue box from npcservice_res
            var frameGroup = QuestAssetStore.Node(root, "01_Frame_Static", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            var dlgBg = store.PlaceSprite(frameGroup, "dialogue", raycast: true);
            if (dlgBg != null) store.BindClick(dlgBg, Advance, false);

            // 02_Core_Classic: official npc1381 旁白之书, speaker text, body text, next arrow, choices, skip
            var coreGroup = QuestAssetStore.Node(root, "02_Core_Classic", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            portrait = store.PlaceSprite(coreGroup, "book");
            var tm = store.Layout.Talk;
            speakerLabel = store.Label(coreGroup, "", tm.NameX, tm.NameY, 520, 44, 32, QuestAssetStore.Hex(0xffb000), TextAnchor.MiddleLeft, true);
            bodyLabel = store.Label(coreGroup, "", tm.TextX, tm.TextY, tm.Width, 160, 31, QuestAssetStore.Hex(0xf5e9cd), TextAnchor.UpperLeft, false);
            bodyLabel.lineSpacing = 1.22f;
            bodyLabel.resizeTextForBestFit = true;
            bodyLabel.resizeTextMinSize = 21;
            bodyLabel.resizeTextMaxSize = 31;

            nextArrow = store.PlaceSprite(coreGroup, "next", raycast: true);
            if (nextArrow != null) store.BindClick(nextArrow, Advance);

            choicesRoot = QuestAssetStore.Node(coreGroup, "ChoicesContainer", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);

            var skipImg = store.PlaceSprite(coreGroup, "skip", raycast: true);
            if (skipImg != null) store.BindClick(skipImg, Cancel);

            // 03_Modern_Optional: reserved empty group (online danmaku bar omitted for single-player)
            QuestAssetStore.Node(root, "03_Modern_Optional", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);

            root.gameObject.SetActive(false);
        }

        public void Open(IReadOnlyList<OfficialDialogueLine> dialogue, Action finished, Action cancelled = null, Action<int> select = null)
        {
            lines = new List<OfficialDialogueLine>(dialogue);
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
            speakerLabel.text = string.IsNullOrEmpty(line.Speaker) ? "旁白之书" : line.Speaker;
            bodyLabel.text = "";

            if (portrait != null)
            {
                portrait.sprite = store.GetSprite("book");
                portrait.enabled = (line.Npc == 0 || line.Npc == 1381) && portrait.sprite != null;
            }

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

        void BuildChoices(List<OfficialDialogueChoice> options)
        {
            var tm = store.Layout.Talk;
            for (int i = 0; i < options.Count; i++)
            {
                var opt = options[i];
                int index = i;
                float y = tm.ChoiceY - 155 - (options.Count - i) * tm.ChoiceStep;
                var rowHit = store.PlaceHitbox(choicesRoot, "Choice_" + i, tm.ChoiceX, y - 4, 860, 52,
                    () => OnChoicePicked(index));
                rowHit.image.color = new Color(.09f,.06f,.04f,.92f);
                store.PlaceSpriteAt(rowHit.transform, "choice", 0, 4, 48, 47, true, false);
                // Warm official orange #ff820c (Visual QA minor polish!)
                var label = store.Label(rowHit.transform, opt.Text, 56, 2, 790, 48, 28,
                    QuestAssetStore.Hex(0xffb457), TextAnchor.MiddleLeft, true);
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 16;
                label.resizeTextMaxSize = 28;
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
            if (bodyLabel.text.Length >= full.Length) return;

            typeElapsed += deltaTime;
            int chars = Mathf.Min(full.Length, Mathf.FloorToInt(typeElapsed * 38f));
            if (chars != bodyLabel.text.Length) bodyLabel.text = full.Substring(0, chars);
            if (chars >= full.Length && lines[lineIndex].Choices.Count > 0)
                choicesRoot.gameObject.SetActive(true);
        }

        public void Advance()
        {
            if (!open || moviePlayer.IsPlaying || lineIndex >= lines.Count) return;
            var line = lines[lineIndex];
            var full = line.Text ?? "";
            if (bodyLabel.text.Length < full.Length)
            {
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
