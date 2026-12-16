using System;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Quest
{
    internal sealed class QuestMoviePlayer
    {
        readonly QuestAssetStore store;
        readonly RectTransform root;
        readonly RectTransform frameContainer;
        readonly Image frameImage;
        readonly Button skipButton;

        QuestAssetEntry[] frames = Array.Empty<QuestAssetEntry>();
        float fps = 24f;
        float elapsed;
        int currentIndex = -1;
        bool playing;
        Action onFinished;

        public bool IsPlaying => playing;

        public QuestMoviePlayer(Transform stageParent, QuestAssetStore store)
        {
            this.store = store;
            root = QuestAssetStore.Node(stageParent, "OfficialMovieOverlay", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            var matte = store.PlaceDimmer(root, "CinemaMatte", Color.black, true);
            store.BindClick(matte, StepForward, false);

            frameContainer = QuestAssetStore.Node(root, "FrameClip", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            frameContainer.gameObject.AddComponent<RectMask2D>();
            var imgRt = QuestAssetStore.Node(frameContainer, "MovieFrame", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            frameImage = imgRt.gameObject.AddComponent<Image>();
            frameImage.raycastTarget = false;

            var skipImg = store.PlaceSprite(root, "skipHead", raycast: true);
            if (skipImg != null) skipButton = store.BindClick(skipImg, Finish);
            root.gameObject.SetActive(false);
        }

        public void Play(string movieKey, string skipSpriteKey, Action finished)
        {
            frames = store.MovieFrames(movieKey);
            onFinished = finished;
            if (frames.Length == 0)
            {
                Finish();
                return;
            }

            fps = store.MovieFps(movieKey);
            elapsed = 0f;
            currentIndex = -1;
            playing = true;

            if (skipButton != null && !string.IsNullOrEmpty(skipSpriteKey) && store.Has(skipSpriteKey))
            {
                var entry = store.Entry(skipSpriteKey);
                var img = skipButton.GetComponent<Image>();
                img.sprite = store.GetSprite(skipSpriteKey);
                var rt = img.rectTransform;
                rt.anchoredPosition = new Vector2(entry.X, -entry.Y);
                rt.sizeDelta = new Vector2(entry.W, entry.H);
            }

            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            ShowFrame(0);
        }

        public void Tick(float deltaTime)
        {
            if (!playing || frames.Length == 0) return;
            elapsed += deltaTime;
            int targetFrameNum = Mathf.Max(1, Mathf.FloorToInt(elapsed * fps) + 1);
            int nextIdx = currentIndex;
            while (nextIdx + 1 < frames.Length && ParseFrame(frames[nextIdx + 1].Key) <= targetFrameNum)
                nextIdx++;

            if (nextIdx != currentIndex) ShowFrame(nextIdx);

            int lastFrameNum = ParseFrame(frames[frames.Length - 1].Key);
            if (targetFrameNum > lastFrameNum + Mathf.RoundToInt(fps * 0.45f))
                Finish();
        }

        void StepForward()
        {
            if (!playing) return;
            if (currentIndex + 1 < frames.Length)
            {
                ShowFrame(currentIndex + 1);
                elapsed = (ParseFrame(frames[currentIndex].Key) - 1) / fps;
            }
            else Finish();
        }

        void ShowFrame(int index)
        {
            currentIndex = index;
            var entry = frames[index];
            frameImage.sprite = store.GetSprite(entry.Key);
            frameImage.enabled = frameImage.sprite != null;
            var rt = frameImage.rectTransform;
            rt.anchoredPosition = new Vector2(entry.X, -entry.Y);
            rt.sizeDelta = new Vector2(entry.W, entry.H);
        }

        public void Finish()
        {
            if (!playing && !root.gameObject.activeSelf) return;
            playing = false;
            root.gameObject.SetActive(false);
            var cb = onFinished;
            onFinished = null;
            cb?.Invoke();
        }

        static int ParseFrame(string key)
        {
            int sep = key.LastIndexOf('_');
            return sep >= 0 && int.TryParse(key.Substring(sep + 1), out int n) ? n : 1;
        }
    }
}
