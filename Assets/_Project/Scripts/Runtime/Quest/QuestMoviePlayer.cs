using System;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using Object = UnityEngine.Object;

namespace Aoqi.Runtime.Quest
{
    internal sealed class QuestMoviePlayer : IDisposable
    {
        readonly QuestAssetStore store;
        readonly RectTransform root;
        readonly RectTransform frameContainer;
        readonly Image frameImage;
        readonly RawImage videoImage;
        readonly VideoPlayer videoPlayer;
        readonly Button skipButton;
        Button embeddedClose;

        RenderTexture videoRT;
        QuestAssetEntry[] frames = Array.Empty<QuestAssetEntry>();
        string activeMovieKey = "";
        float fps = 24f;
        float elapsed;
        float prepareElapsed;
        float endHoldRemaining = -1f;
        int currentIndex = -1;
        bool playing;
        bool usingVideo;
        bool videoPreparing;
        Action onFinished;

        public bool IsPlaying => playing;

        public QuestMoviePlayer(Transform stageParent, QuestAssetStore store)
        {
            this.store = store;
            root = QuestAssetStore.Node(stageParent, "OfficialMovieOverlay", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            var matte = store.PlaceDimmer(root, "CinemaMatte", Color.black, true);
            store.BindClick(matte, OnMatteClicked, false);

            frameContainer = QuestAssetStore.Node(root, "FrameClip", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            frameContainer.gameObject.AddComponent<RectMask2D>();

            var vidRt = QuestAssetStore.Node(frameContainer, "MovieVideo", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            videoImage = vidRt.gameObject.AddComponent<RawImage>();
            videoImage.raycastTarget = false;
            videoImage.enabled = false;

            var imgRt = QuestAssetStore.Node(frameContainer, "MovieFrame", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            frameImage = imgRt.gameObject.AddComponent<Image>();
            frameImage.raycastTarget = false;
            frameImage.enabled = false;

            videoPlayer = root.gameObject.AddComponent<VideoPlayer>();
            videoPlayer.playOnAwake = false;
            videoPlayer.isLooping = false;
            videoPlayer.source = VideoSource.Url;
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            videoPlayer.aspectRatio = VideoAspectRatio.Stretch;
            videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
            videoPlayer.waitForFirstFrame = true;
            videoPlayer.skipOnDrop = true;
            videoPlayer.prepareCompleted += OnVideoPrepared;
            videoPlayer.loopPointReached += OnVideoLoopPointReached;
            videoPlayer.errorReceived += OnVideoError;

            var skipImg = store.PlaceSprite(root, "skipHead", raycast: true);
            if (skipImg != null) skipButton = store.BindClick(skipImg, Finish);
            root.gameObject.SetActive(false);
        }

        public void Play(string movieKey, string skipSpriteKey, Action finished, string videoFile = null,
            Rect? embeddedCloseRect = null)
        {
            activeMovieKey = movieKey ?? "";
            onFinished = finished;
            elapsed = 0f;
            prepareElapsed = 0f;
            endHoldRemaining = -1f;
            currentIndex = -1;
            videoPreparing = false;

            if (skipButton != null) skipButton.gameObject.SetActive(!embeddedCloseRect.HasValue);
            if (embeddedCloseRect is Rect bounds)
            {
                // The scene clip already draws its own close button.
                if (embeddedClose == null)
                    embeddedClose = store.PlaceHitbox(root, "MovieClose", 0, 0, 0, 0, Finish);
                var rt = (RectTransform)embeddedClose.transform;
                rt.anchoredPosition = new Vector2(bounds.x, -bounds.y);
                rt.sizeDelta = bounds.size;
            }
            else UpdateSkipButton(skipSpriteKey);
            if (embeddedClose != null) embeddedClose.gameObject.SetActive(embeddedCloseRect.HasValue);

            string videoPath = videoFile ?? store.MovieVideoPath(activeMovieKey);
            if (!string.IsNullOrEmpty(videoPath))
            {
                StartVideoPlayback(videoPath);
                return;
            }

            frames = store.MovieFrames(activeMovieKey);
            if (frames.Length == 0)
            {
                Finish();
                return;
            }

            usingVideo = false;
            fps = store.MovieFps(activeMovieKey);
            playing = true;
            videoImage.enabled = false;
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            ShowFrame(0);
        }

        void UpdateSkipButton(string skipSpriteKey)
        {
            if (skipButton == null || string.IsNullOrEmpty(skipSpriteKey) || !store.Has(skipSpriteKey)) return;
            var entry = store.Entry(skipSpriteKey);
            var img = skipButton.GetComponent<Image>();
            img.sprite = store.GetSprite(skipSpriteKey);
            var rt = img.rectTransform;
            rt.anchoredPosition = new Vector2(entry.X, -entry.Y);
            rt.sizeDelta = new Vector2(entry.W, entry.H);
        }

        void StartVideoPlayback(string fullPath)
        {
            EnsureRenderTexture();
            ClearRenderTexture();

            usingVideo = true;
            playing = true;
            videoPreparing = true;
            frameImage.enabled = false;
            videoImage.texture = videoRT;
            videoImage.enabled = false;

            root.SetAsLastSibling();
            root.gameObject.SetActive(true);

            videoPlayer.Stop();
            videoPlayer.targetTexture = videoRT;
            videoPlayer.url = new Uri(fullPath).AbsoluteUri;
            videoPlayer.Prepare();
        }

        void EnsureRenderTexture()
        {
            if (videoRT != null && videoRT.IsCreated()) return;
            if (videoRT != null) Object.Destroy(videoRT);
            videoRT = new RenderTexture((int)QuestAssetStore.StageWidth, (int)QuestAssetStore.StageHeight, 0, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            videoRT.Create();
        }

        void ClearRenderTexture()
        {
            if (videoRT == null) return;
            var prev = RenderTexture.active;
            RenderTexture.active = videoRT;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = prev;
        }

        void OnVideoPrepared(VideoPlayer source)
        {
            if (!playing || !usingVideo) return;
            videoPreparing = false;
            videoImage.enabled = true;
            source.Play();
        }

        void OnVideoLoopPointReached(VideoPlayer source)
        {
            if (!playing || !usingVideo) return;
            // Hold final card briefly (comic holds slightly longer so player can read it; click skips immediately).
            endHoldRemaining = activeMovieKey == "task1080_cm1" ? 0.85f : 0.35f;
        }

        void OnVideoError(VideoPlayer source, string message)
        {
            Debug.LogWarning($"[QuestMoviePlayer] Video playback error for '{activeMovieKey}': {message}");
            if (!playing) return;
            frames = store.MovieFrames(activeMovieKey);
            if (frames.Length > 0)
            {
                usingVideo = false;
                videoPreparing = false;
                videoImage.enabled = false;
                fps = store.MovieFps(activeMovieKey);
                elapsed = 0f;
                ShowFrame(0);
            }
            else
            {
                Finish();
            }
        }

        public void Tick(float deltaTime)
        {
            if (!playing) return;

            if (usingVideo)
            {
                if (videoPreparing)
                {
                    prepareElapsed += deltaTime;
                    if (prepareElapsed > 5f) OnVideoError(videoPlayer, "Prepare timeout");
                    return;
                }
                if (endHoldRemaining >= 0f)
                {
                    endHoldRemaining -= deltaTime;
                    if (endHoldRemaining <= 0f) Finish();
                }
                return;
            }

            if (frames.Length == 0) return;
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

        void OnMatteClicked()
        {
            if (!playing) return;
            if (usingVideo)
            {
                // Allow clicking anywhere to dismiss once the movie reaches its final hold frame.
                if (endHoldRemaining >= 0f) Finish();
                return;
            }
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
            usingVideo = false;
            videoPreparing = false;
            endHoldRemaining = -1f;
            if (videoPlayer != null && (videoPlayer.isPlaying || videoPlayer.isPrepared))
                videoPlayer.Stop();
            videoImage.enabled = false;
            frameImage.enabled = false;
            root.gameObject.SetActive(false);
            var cb = onFinished;
            onFinished = null;
            cb?.Invoke();
        }

        public void Dispose()
        {
            if (videoPlayer != null)
            {
                videoPlayer.prepareCompleted -= OnVideoPrepared;
                videoPlayer.loopPointReached -= OnVideoLoopPointReached;
                videoPlayer.errorReceived -= OnVideoError;
                if (videoPlayer.isPlaying) videoPlayer.Stop();
                videoPlayer.targetTexture = null;
            }
            if (videoRT != null)
            {
                videoRT.Release();
                Object.Destroy(videoRT);
                videoRT = null;
            }
        }

        static int ParseFrame(string key)
        {
            int sep = key.LastIndexOf('_');
            return sep >= 0 && int.TryParse(key.Substring(sep + 1), out int n) ? n : 1;
        }
    }
}
