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
        readonly RectTransform modernOptionalDanmaku;
        readonly Image portrait;
        readonly Image nextArrow;
        readonly Text speakerLabel;
        readonly Text bodyLabel;
        readonly RectTransform choicesRoot;
        readonly Image danmakuBar;
        readonly Text danmakuToggleText;
        readonly RectTransform danmakuTicker;

        List<OfficialDialogueLine> lines = new();
        int lineIndex;
        float typeElapsed;
        bool open;
        bool danmakuHidden = true;
        Action onFinished;
        Action onCancelled;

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

            nextArrow = store.PlaceSprite(coreGroup, "next", raycast: true);
            if (nextArrow != null) store.BindClick(nextArrow, Advance);

            choicesRoot = QuestAssetStore.Node(coreGroup, "ChoicesContainer", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);

            var skipImg = store.PlaceSprite(coreGroup, "skip", raycast: true);
            if (skipImg != null) store.BindClick(skipImg, Finish);

            // 03_Modern_Optional: official danmaku bar (safe to delete in Unity Hierarchy!)
            modernOptionalDanmaku = QuestAssetStore.Node(root, "03_Modern_Optional", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            danmakuBar = store.PlaceSprite(modernOptionalDanmaku, "danmaku_hidden", raycast: false);
            if (danmakuBar != null)
            {
                danmakuTicker = QuestAssetStore.Node(modernOptionalDanmaku, "DanmakuTicker", 686, 638, 332, 92);
                string[] samples = { "剧情真是太精彩了！", "我要抢在作者君占个赞！", "前方高能！请注意安全！" };
                for (int i = 0; i < samples.Length; i++)
                    store.Label(danmakuTicker, samples[i], 0, 4 + i * 28, 328, 26, 18, QuestAssetStore.Hex(0xffe9a8), TextAnchor.MiddleLeft);

                store.Label(modernOptionalDanmaku, "请评论故事", 1074, 672, 240, 42, 29, Color.white, TextAnchor.MiddleCenter, true);
                // Vertically centered at cy=693.5 matching official mcSwitch (Visual QA Defect #6 fix!)
                danmakuToggleText = store.Label(modernOptionalDanmaku, "不显示", 1592, 672, 144, 43, 25, QuestAssetStore.Hex(0xffff66), TextAnchor.MiddleCenter, true);
                store.PlaceHitbox(modernOptionalDanmaku, "ToggleDanmakuHit", 1545, 668, 196, 52, ToggleDanmaku);
            }

            root.gameObject.SetActive(false);
        }

        public void Open(IReadOnlyList<OfficialDialogueLine> dialogue, Action finished, Action cancelled = null)
        {
            lines = new List<OfficialDialogueLine>(dialogue);
            onFinished = finished;
            onCancelled = cancelled;
            lineIndex = 0;
            open = true;
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            ShowCurrentLine();
        }

        void ToggleDanmaku()
        {
            if (danmakuBar == null) return;
            danmakuHidden = !danmakuHidden;
            danmakuBar.sprite = store.GetSprite(danmakuHidden ? "danmaku_hidden" : "danmaku");
            if (danmakuToggleText != null) danmakuToggleText.text = danmakuHidden ? "不显示" : "显示";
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
                UnityEngine.Object.Destroy(choicesRoot.GetChild(i).gameObject);
        }

        void BuildChoices(List<OfficialDialogueChoice> options)
        {
            var tm = store.Layout.Talk;
            for (int i = 0; i < options.Count; i++)
            {
                var opt = options[i];
                float y = tm.ChoiceY + i * tm.ChoiceStep;
                bool isCancel = string.IsNullOrEmpty(opt.Talk) && string.IsNullOrEmpty(opt.StarterId)
                    && opt.Text.Contains("准备");
                var rowHit = store.PlaceHitbox(choicesRoot, "Choice_" + i, tm.ChoiceX, y - 4, 860, 52,
                    () => OnChoicePicked(isCancel));
                store.PlaceSpriteAt(rowHit.transform, "choice", 0, 4, 48, 47, true, false);
                // Warm official orange #ff820c (Visual QA minor polish!)
                store.Label(rowHit.transform, opt.Text, 56, 2, 790, 48, 28, QuestAssetStore.Hex(0xff820c), TextAnchor.MiddleLeft, true);
            }
        }

        void OnChoicePicked(bool isCancel)
        {
            if (isCancel)
            {
                open = false;
                root.gameObject.SetActive(false);
                var cb = onCancelled;
                onFinished = onCancelled = null;
                cb?.Invoke();
                return;
            }
            AdvanceToNextLine();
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
                if (store.MovieFrames(movieKey).Length > 0)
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
            open = false;
            root.gameObject.SetActive(false);
            var cb = onFinished;
            onFinished = null;
            cb?.Invoke();
        }
    }
}
