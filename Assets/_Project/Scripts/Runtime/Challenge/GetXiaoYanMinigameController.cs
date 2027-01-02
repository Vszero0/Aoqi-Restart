using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using static Aoqi.Data.ChallengeCoreService;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed class GetXiaoYanMinigameController : FiveKingPanel
    {
        // === SECTION MAP === Build → Refresh → EnterGame → OnClickCard → PushRowUp → Update → Movie
        protected override string PanelId => "getxiaoyan";
        protected override string AssetFolder => "ui/challenges/getxiaoyan";

        const float StageW = 1920f, StageH = 1120f;
        const int Rows = 6;
        const int Cols = 8;
        const int FragTypes = 5;
        const float PeekDuration = 1.1f;
        const float MismatchHold = 0.48f;
        const float RowPushInterval = 10f;

        readonly TextMeshProUGUI[] mainFragLabels = new TextMeshProUGUI[FragTypes];
        readonly TextMeshProUGUI[] gameFragLabels = new TextMeshProUGUI[FragTypes];
        readonly TextMeshProUGUI[] itemGetLabels = new TextMeshProUGUI[FragTypes];
        readonly Sprite[] cardFronts = new Sprite[FragTypes];
        Sprite cardBack;

        // Board cell state: -1 empty, 0..4 fragment type
        readonly int[,] grid = new int[Rows, Cols];
        readonly bool[,] faceUp = new bool[Rows, Cols];
        readonly float[,] peekTimers = new float[Rows, Cols];
        readonly Image[,] cardViews = new Image[Rows, Cols];
        readonly int[] runMatched = new int[FragTypes];

        Action onOpenEvolve;
        TextMeshProUGUI medalLabel, statusLabel;
        Image btnCombineImg, btnGetImg;

        RectTransform gameOverlay, guideOverlay, itemGetOverlay, movieOverlay;
        Image progressBarImg;
        float progressBaseWidth;
        RawImage movieImage;
        VideoPlayer moviePlayer;
        RenderTexture movieRT;
        Action movieOnDone;
        bool moviePlaying, moviePreparing;
        float moviePrepareElapsed, movieEndHold;

        float boardX, boardY, cellW, cellH;
        bool inGame, playing, settled, seenGuide;
        float elapsedSeconds, rowPushTimer, limitTimer, limitMax;
        int firstR = -1, firstC = -1, secondR = -1, secondC = -1;
        float mismatchTimer;
        readonly System.Random rng = new();

        internal void Bind(PetAssetCache assets, TMP_FontAsset font, MainHudController owner,
            GameFlowManager session, OfficialClassicPopupController popup, Action openEvolve = null)
        {
            onOpenEvolve = openEvolve;
            base.Bind(assets, font, owner, session, null, popup);
        }

        protected override void BuildFrame(RectTransform frame) => Art(frame, "main_bg");

        protected override void Build(RectTransform modern)
        {
            var b = layout["board"];
            boardX = (float)b["x"];
            boardY = (float)b["y"];
            cellW = (float)b["cellW"];
            cellH = (float)b["cellH"];
            for (int i = 0; i < FragTypes; i++)
                cardFronts[i] = SpriteFor((string)layout["cardFronts"][i]);
            cardBack = SpriteFor((string)layout["cardBack"]);

            Art(core, "main_btn_close", Close);
            Art(core, "main_btn_start", EnterGame);
            btnCombineImg = Art(core, "main_btn_combine", OnClickClaimXiaoYan);
            btnGetImg = Art(core, "main_btn_get", OnClickClaimXiaoYan);
            Art(core, "main_btn_evolve", () => { Close(); onOpenEvolve?.Invoke(); });

            var medalBox = Box(core, "MedalTxt", layout["medalText"]);
            medalLabel = Label(medalBox, "0/1", 28f, dark: false);
            medalLabel.color = new Color32(255, 232, 64, 255);
            RuntimeChineseFont.ApplyCrispStyle(medalLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.22f, 0.06f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: true);

            var mainTexts = (JArray)layout["mainFragTexts"];
            for (int i = 0; i < FragTypes; i++)
            {
                var box = Box(core, $"MainFrag_{i}", mainTexts[i]);
                var lbl = Label(box, "0/10", 24f, dark: false);
                lbl.color = new Color32(255, 236, 96, 255);
                RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.18f, 0.05f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: true);
                mainFragLabels[i] = lbl;
            }

            var stRt = Node(core, "MainStatus", 620, 965, 680, 48);
            statusLabel = Label(stRt, "单机无限次翻牌 · 集齐 5 种战神碎片各 10 份即可领取 Lv.10 小炎", 24f, dark: false);
            statusLabel.color = new Color32(255, 240, 180, 255);
            RuntimeChineseFont.ApplyCrispStyle(statusLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.18f, 0.06f, 0.02f, 1f), outlineWidth: 0.24f, withShadow: false);
        }

        protected override void Refresh()
        {
            if (Save == null) return;
            bool claimed = HasClaimedXiaoYan(Save);
            bool ready = !claimed && HasCompletedXiaoYanFrags(Save);
            for (int i = 0; i < FragTypes; i++)
            {
                int cur = claimed ? XiaoYanFragNeed : GetXiaoYanFragCount(Save, i);
                mainFragLabels[i].text = $"{cur}/{XiaoYanFragNeed}";
            }
            if (medalLabel != null)
                medalLabel.text = claimed || ready ? "1/1" : "0/1";
            if (btnCombineImg != null) btnCombineImg.color = ready ? Color.white : new Color(0.75f, 0.75f, 0.75f, 1f);
            if (btnGetImg != null) btnGetImg.color = ready ? Color.white : new Color(0.75f, 0.75f, 0.75f, 1f);
            if (statusLabel != null)
                statusLabel.text = claimed
                    ? $"已领取 Lv.{XiaoYanGrantLevel} 小炎！继续翻牌单局配对 ≥{XiaoYanReplayMinPairs} 对可得大经验果×1 + 金币×150"
                    : ready
                        ? "全部战神碎片已集齐！点击【合成】或【领取小炎】立刻获得 Lv.10 小炎！"
                        : "单机无限次翻牌 · 集齐 5 种战神碎片各 10 份即可领取 Lv.10 小炎";
        }

        protected override void OnOpened()
        {
            HideAllOverlays();
            Refresh();
        }

        public override void Close()
        {
            StopMovie(invokeCallback: false);
            HideAllOverlays();
            inGame = false;
            playing = false;
            base.Close();
        }

        public override bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (moviePlaying) { StopMovie(invokeCallback: true); return true; }
            if (itemGetOverlay != null && itemGetOverlay.gameObject.activeSelf) { CloseItemGetModal(); return true; }
            if (guideOverlay != null && guideOverlay.gameObject.activeSelf) { StartPlayNow(); return true; }
            if (inGame) { SettleAndExitGame(); return true; }
            Close();
            return true;
        }

        void HideAllOverlays()
        {
            if (gameOverlay != null) gameOverlay.gameObject.SetActive(false);
            if (guideOverlay != null) guideOverlay.gameObject.SetActive(false);
            if (itemGetOverlay != null) itemGetOverlay.gameObject.SetActive(false);
        }

        void OnClickClaimXiaoYan()
        {
            if (Save == null) return;
            if (HasClaimedXiaoYan(Save))
            {
                Message("你已经领取过小炎了，可以前往【龙炎进化】开启战神四炼！");
                return;
            }
            if (!TryClaimXiaoYan(Save, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                out var pet, out var err))
            {
                Message(err ?? "尚未集齐全部战神碎片。");
                return;
            }
            flow.SaveActive();
            Refresh();
            string storage = pet != null && pet.StorageZone == PetStorageZone.Warehouse
                ? "已放入你的精灵仓库！" : "已放入你的精灵背包！";
            PlayMovie("CombineMv", () =>
            {
                if (classicPopup != null && pet != null)
                    classicPopup.ShowGetPet(XiaoYanUnitId, XiaoYanGrantLevel, storage, Refresh);
                else Message("恭喜获得 Lv.10 小炎！");
            });
        }

        void EnterGame()
        {
            EnsureGameOverlay();
            Array.Clear(runMatched, 0, runMatched.Length);
            elapsedSeconds = 0f;
            rowPushTimer = 0f;
            limitMax = 15f;
            limitTimer = limitMax;
            firstR = firstC = secondR = secondC = -1;
            mismatchTimer = 0f;
            settled = false;
            inGame = true;
            playing = false;
            InitBoard();
            RefreshGameCounters();
            gameOverlay.SetAsLastSibling();
            gameOverlay.gameObject.SetActive(true);

            if (!seenGuide)
            {
                seenGuide = true;
                EnsureGuideOverlay();
                guideOverlay.SetAsLastSibling();
                guideOverlay.gameObject.SetActive(true);
            }
            else
            {
                playing = true;
            }
        }

        void StartPlayNow()
        {
            if (guideOverlay != null) guideOverlay.gameObject.SetActive(false);
            playing = true;
        }

        void EnsureGameOverlay()
        {
            if (gameOverlay != null) return;
            gameOverlay = Overlay("GameOverlay", new Color(0.05f, 0.02f, 0.02f, 0.92f));
            Art(gameOverlay, "game_bg");
            Art(gameOverlay, "game_btn_close", SettleAndExitGame);
            progressBarImg = Art(gameOverlay, "game_progress_full");
            progressBaseWidth = progressBarImg.rectTransform.sizeDelta.x;
            progressBarImg.raycastTarget = false;

            var gameTexts = (JArray)layout["gameFragTexts"];
            for (int i = 0; i < FragTypes; i++)
            {
                var box = Box(gameOverlay, $"GameFrag_{i}", gameTexts[i]);
                var lbl = Label(box, "0", 26f, dark: false);
                lbl.color = new Color32(255, 232, 72, 255);
                RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.18f, 0.05f, 0.02f, 1f), outlineWidth: 0.26f, withShadow: false);
                gameFragLabels[i] = lbl;
            }

            var boardLayer = Node(gameOverlay, "BoardLayer", 0, 0, StageW, StageH);
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int rr = r, cc = c;
                    var rt = Node(boardLayer, $"Card_{r}_{c}", boardX + c * cellW, boardY + r * cellH, cellW, cellH);
                    var img = Picture(rt, cardBack, () => OnClickCard(rr, cc));
                    img.preserveAspect = true;
                    cardViews[r, c] = img;
                }
        }

        void EnsureGuideOverlay()
        {
            if (guideOverlay != null) return;
            guideOverlay = Overlay("GuideOverlay", new Color(0f, 0f, 0f, 0.65f));
            Art(guideOverlay, "guide_bg");
            Art(guideOverlay, "guide_btn_ok", StartPlayNow);
            Art(guideOverlay, "guide_btn_close", StartPlayNow);
        }

        void OpenItemGetModal()
        {
            if (itemGetOverlay == null)
            {
                itemGetOverlay = Overlay("ItemGetOverlay", new Color(0f, 0f, 0f, 0.65f));
                Art(itemGetOverlay, "itemget_bg");
                Art(itemGetOverlay, "itemget_btn_ok", CloseItemGetModal);
                var igTexts = (JArray)layout["itemGetTexts"];
                for (int i = 0; i < FragTypes; i++)
                {
                    var box = Box(itemGetOverlay, $"IG_{i}", igTexts[i]);
                    var lbl = Label(box, "0", 26f, dark: true);
                    lbl.color = new Color32(120, 32, 8, 255);
                    itemGetLabels[i] = lbl;
                }
            }
            for (int i = 0; i < FragTypes; i++)
                if (itemGetLabels[i] != null) itemGetLabels[i].text = runMatched[i].ToString();
            itemGetOverlay.SetAsLastSibling();
            itemGetOverlay.gameObject.SetActive(true);
        }

        void CloseItemGetModal()
        {
            if (itemGetOverlay != null) itemGetOverlay.gameObject.SetActive(false);
            FinishSettlement();
        }

        int RandomFragType()
        {
            // Gently weight uncompleted fragments so single-player collection never stalls on the last piece.
            if (Save != null && !HasClaimedXiaoYan(Save))
            {
                var needed = new List<int>();
                for (int i = 0; i < FragTypes; i++)
                    if (GetXiaoYanFragCount(Save, i) + runMatched[i] < XiaoYanFragNeed) needed.Add(i);
                if (needed.Count > 0 && rng.Next(100) < 70)
                    return needed[rng.Next(needed.Count)];
            }
            return rng.Next(FragTypes);
        }

        void FillRowPaired(int r)
        {
            // Guarantee solvable pairs on every row for smooth memory-matching feel.
            var vals = new int[Cols];
            for (int i = 0; i < Cols; i += 2)
            {
                int t = RandomFragType();
                vals[i] = t;
                vals[i + 1] = t;
            }
            for (int i = Cols - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (vals[i], vals[j]) = (vals[j], vals[i]);
            }
            for (int c = 0; c < Cols; c++)
            {
                grid[r, c] = vals[c];
                faceUp[r, c] = true;
                peekTimers[r, c] = PeekDuration;
            }
        }

        void InitBoard()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                { grid[r, c] = -1; faceUp[r, c] = false; peekTimers[r, c] = 0f; }

            // Official GetXiaoYanGameMap initial layout: 4 corner cards on rows 2-3 + full rows 4 & 5.
            int p1 = RandomFragType(), p2 = RandomFragType();
            grid[2, 0] = p1; grid[2, 7] = p1;
            grid[3, 0] = p2; grid[3, 7] = p2;
            foreach (var (r, c) in new[] { (2, 0), (2, 7), (3, 0), (3, 7) })
            { faceUp[r, c] = true; peekTimers[r, c] = PeekDuration; }
            FillRowPaired(4);
            FillRowPaired(5);
            SyncCardVisuals();
        }

        void PushRowUp()
        {
            // Clear pending selection if shifted off top
            if (firstR == 0 || secondR == 0) { firstR = firstC = secondR = secondC = -1; mismatchTimer = 0f; }
            else
            {
                if (firstR > 0) firstR--;
                if (secondR > 0) secondR--;
            }
            for (int r = 0; r < Rows - 1; r++)
                for (int c = 0; c < Cols; c++)
                {
                    grid[r, c] = grid[r + 1, c];
                    faceUp[r, c] = faceUp[r + 1, c];
                    peekTimers[r, c] = peekTimers[r + 1, c];
                }
            FillRowPaired(Rows - 1);
            SyncCardVisuals();
        }

        void SyncCardVisuals()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var img = cardViews[r, c];
                    if (img == null) continue;
                    int t = grid[r, c];
                    if (t < 0)
                    {
                        img.gameObject.SetActive(false);
                        continue;
                    }
                    img.gameObject.SetActive(true);
                    bool show = faceUp[r, c] || peekTimers[r, c] > 0f;
                    img.sprite = show ? cardFronts[t] : cardBack;
                    bool sel = (r == firstR && c == firstC) || (r == secondR && c == secondC);
                    img.color = sel ? new Color(1f, 0.96f, 0.72f, 1f) : Color.white;
                }
        }

        void OnClickCard(int r, int c)
        {
            if (!playing || mismatchTimer > 0f) return;
            if (grid[r, c] < 0 || peekTimers[r, c] > 0f) return;
            if (r == firstR && c == firstC) return;

            faceUp[r, c] = true;
            if (firstR < 0)
            {
                firstR = r; firstC = c;
                SyncCardVisuals();
                return;
            }

            secondR = r; secondC = c;
            if (grid[firstR, firstC] == grid[secondR, secondC])
            {
                int matchedType = grid[firstR, firstC];
                runMatched[matchedType]++;
                grid[firstR, firstC] = -1;
                grid[secondR, secondC] = -1;
                faceUp[firstR, firstC] = false;
                faceUp[secondR, secondC] = false;
                firstR = firstC = secondR = secondC = -1;
                limitTimer = limitMax;
                RefreshGameCounters();
                // If board cleared, immediately push a fresh pair row so the player never runs dry.
                if (IsBoardEmpty()) { FillRowPaired(4); FillRowPaired(5); }
                SyncCardVisuals();
            }
            else
            {
                mismatchTimer = MismatchHold;
                SyncCardVisuals();
            }
        }

        bool IsBoardEmpty()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (grid[r, c] >= 0) return false;
            return true;
        }

        void RefreshGameCounters()
        {
            for (int i = 0; i < FragTypes; i++)
                if (gameFragLabels[i] != null) gameFragLabels[i].text = runMatched[i].ToString();
        }

        void SettleAndExitGame()
        {
            if (settled) return;
            playing = false;
            inGame = false;
            if (gameOverlay != null) gameOverlay.gameObject.SetActive(false);
            int total = 0;
            for (int i = 0; i < FragTypes; i++) total += runMatched[i];
            if (total > 0) OpenItemGetModal();
            else FinishSettlement();
        }

        void FinishSettlement()
        {
            if (settled) return;
            settled = true;
            var res = RecordXiaoYanCardRun(Save, runMatched);
            flow.SaveActive();
            Refresh();
            if (res.IsReplayReward)
            {
                var grant = new RewardGrantResult();
                grant.Granted.Add(new GrantedRewardRecord { Source = RewardEntry.Item(LittleStrongBigExpFruitItemId, res.ReplayFruitCount, "大经验果") });
                grant.Granted.Add(new GrantedRewardRecord { Source = RewardEntry.Currency(CurrencyIds.Gold, res.ReplayGoldAmount, "金币") });
                hud.ShowRewardModal(grant);
            }
            else if (res.ReadyToClaim)
            {
                Message("5 种战神碎片已全部集齐！点击【合成】或【领取小炎】立刻获得 Lv.10 小炎！");
            }
        }

        void Update()
        {
            UpdateMovie();
            if (!inGame || !playing) return;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);

            bool dirty = false;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (peekTimers[r, c] > 0f)
                    {
                        peekTimers[r, c] -= dt;
                        if (peekTimers[r, c] <= 0f)
                        {
                            peekTimers[r, c] = 0f;
                            if (!(r == firstR && c == firstC) && !(r == secondR && c == secondC))
                                faceUp[r, c] = false;
                            dirty = true;
                        }
                    }

            if (mismatchTimer > 0f)
            {
                mismatchTimer -= dt;
                if (mismatchTimer <= 0f)
                {
                    mismatchTimer = 0f;
                    if (firstR >= 0) faceUp[firstR, firstC] = false;
                    if (secondR >= 0) faceUp[secondR, secondC] = false;
                    firstR = firstC = secondR = secondC = -1;
                    dirty = true;
                }
            }
            if (dirty) SyncCardVisuals();

            elapsedSeconds += dt;
            limitMax = elapsedSeconds <= 30f ? 15f : elapsedSeconds <= 60f ? 12f : elapsedSeconds <= 120f ? 8f : 5f;

            rowPushTimer += dt;
            if (rowPushTimer >= RowPushInterval)
            {
                rowPushTimer -= RowPushInterval;
                PushRowUp();
            }

            limitTimer -= dt;
            if (progressBarImg != null && progressBaseWidth > 1f)
            {
                float ratio = Mathf.Clamp01(limitTimer / limitMax);
                progressBarImg.rectTransform.sizeDelta = new Vector2(progressBaseWidth * ratio, progressBarImg.rectTransform.sizeDelta.y);
            }
            if (limitTimer <= 0f)
                SettleAndExitGame();
        }

        // === Embedded 1920x1120 H.264 Cutscene Player ===
        void EnsureMovieOverlay()
        {
            if (movieOverlay != null) return;
            movieOverlay = Overlay("MovieOverlay", Color.black);
            var vidRt = Node(movieOverlay, "VideoFrame", 0, 0, StageW, StageH);
            movieImage = vidRt.gameObject.AddComponent<RawImage>();
            movieImage.raycastTarget = false;
            movieImage.enabled = false;

            moviePlayer = movieOverlay.gameObject.AddComponent<VideoPlayer>();
            moviePlayer.playOnAwake = false;
            moviePlayer.isLooping = false;
            moviePlayer.source = VideoSource.Url;
            moviePlayer.renderMode = VideoRenderMode.RenderTexture;
            moviePlayer.aspectRatio = VideoAspectRatio.Stretch;
            moviePlayer.audioOutputMode = VideoAudioOutputMode.None;
            moviePlayer.waitForFirstFrame = true;
            moviePlayer.skipOnDrop = true;
            moviePlayer.prepareCompleted += OnMoviePrepared;
            moviePlayer.loopPointReached += OnMovieEnded;
            moviePlayer.errorReceived += OnMovieError;

            var skipRt = Node(movieOverlay, "SkipMovie", 1740, 4, 178, 86);
            Picture(skipRt, null, () => StopMovie(invokeCallback: true)).color = Color.clear;
            movieOverlay.gameObject.SetActive(false);
        }

        void PlayMovie(string movieName, Action onDone)
        {
            StopMovie(invokeCallback: false);
            string fullPath = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(),
                "ui", "challenges", "getxiaoyan", "movies", movieName + ".mp4");
            if (!File.Exists(fullPath)) { onDone?.Invoke(); return; }
            EnsureMovieOverlay();
            if (movieRT == null || !movieRT.IsCreated())
            {
                if (movieRT != null) Destroy(movieRT);
                movieRT = new RenderTexture(1920, 1120, 0, RenderTextureFormat.ARGB32)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                movieRT.Create();
            }
            var prev = RenderTexture.active;
            RenderTexture.active = movieRT;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = prev;

            movieOnDone = onDone;
            moviePlaying = true;
            moviePreparing = true;
            moviePrepareElapsed = 0f;
            movieEndHold = -1f;
            movieImage.texture = movieRT;
            movieImage.enabled = false;
            movieOverlay.SetAsLastSibling();
            movieOverlay.gameObject.SetActive(true);
            moviePlayer.Stop();
            moviePlayer.targetTexture = movieRT;
            moviePlayer.url = new Uri(fullPath).AbsoluteUri;
            moviePlayer.Prepare();
        }

        void OnMoviePrepared(VideoPlayer src)
        {
            if (!moviePlaying) return;
            moviePreparing = false;
            movieImage.enabled = true;
            src.Play();
        }

        void OnMovieEnded(VideoPlayer src)
        {
            if (!moviePlaying) return;
            movieEndHold = 0.35f;
        }

        void OnMovieError(VideoPlayer src, string msg) => StopMovie(invokeCallback: true);

        void UpdateMovie()
        {
            if (!moviePlaying) return;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            if (moviePreparing)
            {
                moviePrepareElapsed += dt;
                if (moviePrepareElapsed > 5f) StopMovie(invokeCallback: true);
                return;
            }
            if (movieEndHold >= 0f)
            {
                movieEndHold -= dt;
                if (movieEndHold <= 0f) StopMovie(invokeCallback: true);
            }
        }

        void StopMovie(bool invokeCallback)
        {
            var cb = movieOnDone;
            movieOnDone = null;
            moviePlaying = false;
            moviePreparing = false;
            movieEndHold = -1f;
            if (moviePlayer != null) moviePlayer.Stop();
            if (movieImage != null) movieImage.enabled = false;
            if (movieOverlay != null) movieOverlay.gameObject.SetActive(false);
            if (invokeCallback) cb?.Invoke();
        }

        void OnDestroy()
        {
            if (moviePlayer != null)
            {
                moviePlayer.prepareCompleted -= OnMoviePrepared;
                moviePlayer.loopPointReached -= OnMovieEnded;
                moviePlayer.errorReceived -= OnMovieError;
                moviePlayer.Stop();
            }
            if (movieRT != null) { movieRT.Release(); Destroy(movieRT); movieRT = null; }
        }
    }
}
