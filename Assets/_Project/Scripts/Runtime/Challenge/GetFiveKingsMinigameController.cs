using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;
using static Aoqi.Data.ChallengeCoreService;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed class GetFiveKingsMinigameController : FiveKingPanel
    {
        // === SECTION MAP === BuildFrame → OpenSubmitModal → EnterGame → SettleAndExitGame → InitBoard → Update → EnsureMovieOverlay
        protected override string PanelId => "getfivekings";
        protected override string AssetFolder => "ui/challenges/getfivekings";

        const float StageW = 1920f, StageH = 1120f;
        const int Rows = 6;
        const int Cols = 8;
        const int TileTypes = 5;
        const float GameDurationSeconds = 60f;
        const float SwapDuration = 0.14f;
        const float PopDuration = 0.18f;
        const float FallSpeed = 1450f;

        readonly TextMeshProUGUI[] startItemLabels = new TextMeshProUGUI[TileTypes];
        readonly TextMeshProUGUI[] gameItemLabels = new TextMeshProUGUI[TileTypes];
        readonly Sprite[] tileSprites = new Sprite[TileTypes];
        readonly int[] runCleared = new int[TileTypes];
        readonly int[,] board = new int[Rows, Cols];
        readonly Image[,] tileViews = new Image[Rows, Cols];
        readonly float[,] tileCurY = new float[Rows, Cols];
        readonly float[,] tileTargetY = new float[Rows, Cols];
        readonly List<(Image img, float timer)> booms = new();

        Sprite boomSprite;
        Image btnPlayImg, btnClaimImg;
        TextMeshProUGUI startChanceLabel, gameTimeLabel;
        ItemHoverTooltip tooltip;

        RectTransform gameOverlay, boardLayer, selectBox, guideOverlay, exitOverlay, endOverlay, submitOverlay;
        RectTransform movieOverlay;
        RawImage movieImage;
        VideoPlayer moviePlayer;
        RenderTexture movieRT;
        Action movieOnDone;
        bool moviePlaying, moviePreparing;
        float moviePrepareElapsed, movieEndHold;

        float boardX, boardY, cellSize;
        bool inGame, playing, settled, seenGuide;
        float remaining;
        int selRow = -1, selCol = -1;

        enum BoardPhase { Idle, Swapping, SwapBack, Popping, Falling }
        BoardPhase phase = BoardPhase.Idle;
        float phaseTimer;
        int swapR1, swapC1, swapR2, swapC2;
        readonly List<(int r, int c)> pendingMatches = new();
        readonly System.Random rng = new();

        internal void Bind(PetAssetCache assets, TMP_FontAsset font, MainHudController owner,
            GameFlowManager session, OfficialClassicPopupController popup) =>
            base.Bind(assets, font, owner, session, null, popup);

        protected override void BuildFrame(RectTransform frame) => Art(frame, "start_bg");

        protected override void Build(RectTransform modern)
        {
            var b = layout["board"];
            boardX = (float)b["x"];
            boardY = (float)b["y"];
            cellSize = (float)b["cellSize"];
            for (int i = 0; i < TileTypes; i++)
                tileSprites[i] = SpriteFor((string)layout["tiles"][i]);
            boomSprite = SpriteFor((string)layout["boomPng"]);

            btnPlayImg = Art(core, "start_btn_play", EnterGame);
            btnClaimImg = Art(core, "start_btn_claim", OpenSubmitModal);
            Art(core, "start_btn_movie", () => PlayMovie("GetPetMovie4", null));
            Art(core, "start_btn_close", Close);

            var chBox = Box(core, "StartChance", layout["startChanceText"]);
            startChanceLabel = Label(chBox, "今天还可以进入：不限", 30f, dark: true);
            startChanceLabel.color = new Color32(102, 22, 8, 255);
            RuntimeChineseFont.ApplyCrispStyle(startChanceLabel, useBoldFace: true, withOutline: false, withShadow: false);

            tooltip = new ItemHoverTooltip(core, cache);
            var startTexts = (JArray)layout["startItemTexts"];
            for (int i = 0; i < TileTypes; i++)
            {
                int idx = i;
                var box = Box(core, $"StartMat_{i}", startTexts[i]);
                var lbl = Label(box, "0/0", 26f, dark: false);
                lbl.color = new Color32(255, 226, 40, 255);
                RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.18f, 0.08f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: true);
                startItemLabels[i] = lbl;

                var hit = Picture(box, null, () => ShowMatTip(box, idx));
                hit.color = Color.clear;
                var trig = box.gameObject.AddComponent<EventTrigger>();
                var en = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                en.callback.AddListener(_ => ShowMatTip(box, idx));
                var ex = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                ex.callback.AddListener(_ => tooltip?.Hide());
                trig.triggers.Add(en);
                trig.triggers.Add(ex);
            }
        }

        void ShowMatTip(RectTransform anchor, int idx)
        {
            if (tooltip == null || Save == null) return;
            int cur = GetXiaoTianMaterialCount(Save, idx);
            int need = XiaoTianMatNeeds[idx];
            string status = HasClaimedXiaoTian(Save)
                ? $"进度：{need}/{need}（已获得小天）"
                : $"进度：{cur}/{need}";
            string desc = HasClaimedXiaoTian(Save)
                ? $"已领取 Lv.{XiaoTianGrantLevel} 小天！继续游玩单局消除满 {XiaoTianReplayMinCleared} 颗材料，可获大经验果 ×{XiaoTianReplayFruitCount}、金币 ×{XiaoTianReplayGoldAmount}。"
                : "点击【收集印章材料】进入三消小游戏，集齐全部五种材料即可锻造伙伴印章领取 Lv.10 小天！";
            tooltip.Show(anchor, XiaoTianMatNames[idx], status, desc, 340f);
        }

        protected override void Refresh()
        {
            if (Save == null) return;
            bool claimed = HasClaimedXiaoTian(Save);
            bool ready = !claimed && HasCompletedXiaoTianMaterials(Save);
            for (int i = 0; i < TileTypes; i++)
            {
                int need = XiaoTianMatNeeds[i];
                int cur = claimed ? need : GetXiaoTianMaterialCount(Save, i);
                startItemLabels[i].text = $"{cur}/{need}";
            }
            if (btnClaimImg != null) btnClaimImg.gameObject.SetActive(ready);
            if (btnPlayImg != null) btnPlayImg.gameObject.SetActive(!ready);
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
            if (exitOverlay != null && exitOverlay.gameObject.activeSelf) { CancelExit(); return true; }
            if (endOverlay != null && endOverlay.gameObject.activeSelf) { CloseEndModal(); return true; }
            if (guideOverlay != null && guideOverlay.gameObject.activeSelf) { StartPlayNow(); return true; }
            if (submitOverlay != null && submitOverlay.gameObject.activeSelf) { submitOverlay.gameObject.SetActive(false); return true; }
            if (inGame) { OpenExitModal(); return true; }
            Close();
            return true;
        }

        void HideAllOverlays()
        {
            tooltip?.Hide();
            if (gameOverlay != null) gameOverlay.gameObject.SetActive(false);
            if (guideOverlay != null) guideOverlay.gameObject.SetActive(false);
            if (exitOverlay != null) exitOverlay.gameObject.SetActive(false);
            if (endOverlay != null) endOverlay.gameObject.SetActive(false);
            if (submitOverlay != null) submitOverlay.gameObject.SetActive(false);
        }

        void OpenSubmitModal()
        {
            tooltip?.Hide();
            if (submitOverlay == null)
            {
                submitOverlay = Overlay("SubmitOverlay", new Color(0f, 0f, 0f, 0.62f));
                Art(submitOverlay, "submit_bg");
                Art(submitOverlay, "submit_btn_submit", OnConfirmClaimXiaoTian);
                Art(submitOverlay, "submit_btn_close", () => submitOverlay.gameObject.SetActive(false));
            }
            submitOverlay.SetAsLastSibling();
            submitOverlay.gameObject.SetActive(true);
        }

        void OnConfirmClaimXiaoTian()
        {
            if (Save == null) return;
            if (!TryClaimXiaoTian(Save, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                out var pet, out var err))
            {
                Message(err ?? "暂不可领取小天。");
                return;
            }
            flow.SaveActive();
            if (submitOverlay != null) submitOverlay.gameObject.SetActive(false);
            Refresh();
            string storage = pet != null && pet.StorageZone == PetStorageZone.Warehouse
                ? "已放入你的精灵仓库！" : "已放入你的精灵背包！";
            PlayMovie("GetPetMovie4", () =>
            {
                if (classicPopup != null && pet != null)
                    classicPopup.ShowGetPet(XiaoTianUnitId, XiaoTianGrantLevel, storage, Refresh);
                else Message("恭喜获得 Lv.10 小天！");
            });
        }

        void EnterGame()
        {
            tooltip?.Hide();
            EnsureGameOverlay();
            Array.Clear(runCleared, 0, runCleared.Length);
            remaining = GameDurationSeconds;
            settled = false;
            inGame = true;
            playing = false;
            selRow = selCol = -1;
            phase = BoardPhase.Idle;
            if (selectBox != null) selectBox.gameObject.SetActive(false);
            ClearBooms();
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
            gameOverlay = Overlay("GameOverlay", new Color(0.03f, 0.05f, 0.11f, 0.92f));
            Art(gameOverlay, "game_bg");
            Art(gameOverlay, "game_btn_close", OpenExitModal);

            var tb = Nodes["game_time_bar"];
            var timeRt = Node(gameOverlay, "GameTime", (float)tb["x"] - 10f, (float)tb["y"] - 8f,
                (float)tb["w"] + 20f, (float)tb["h"] + 16f);
            gameTimeLabel = Label(timeRt, "60", 42f, dark: false);
            gameTimeLabel.color = new Color32(255, 232, 48, 255);
            RuntimeChineseFont.ApplyCrispStyle(gameTimeLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.2f, 0.05f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: true);

            var gameTexts = (JArray)layout["gameItemTexts"];
            for (int i = 0; i < TileTypes; i++)
            {
                var box = Box(gameOverlay, $"GameHas_{i}", gameTexts[i]);
                var lbl = Label(box, "0/0", 28f, dark: false);
                lbl.color = new Color32(255, 232, 64, 255);
                RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.05f, 0.12f, 0.28f, 1f), outlineWidth: 0.26f, withShadow: false);
                gameItemLabels[i] = lbl;
            }

            boardLayer = Node(gameOverlay, "BoardLayer", 0, 0, StageW, StageH);
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int rr = r, cc = c;
                    var rt = Node(boardLayer, $"Tile_{r}_{c}", boardX + c * cellSize, boardY + r * cellSize, cellSize, cellSize);
                    var img = Picture(rt, tileSprites[0], () => OnClickTile(rr, cc));
                    img.preserveAspect = true;
                    tileViews[r, c] = img;
                }

            var selImg = Art(boardLayer, "game_select");
            selImg.raycastTarget = false;
            selectBox = selImg.rectTransform;
            selectBox.gameObject.SetActive(false);
        }

        void EnsureGuideOverlay()
        {
            if (guideOverlay != null) return;
            guideOverlay = Overlay("GuideOverlay", new Color(0f, 0f, 0f, 0.65f));
            Art(guideOverlay, "guide_bg");
            Art(guideOverlay, "guide_btn_start", StartPlayNow);
        }

        void OpenExitModal()
        {
            if (!inGame || settled) return;
            playing = false;
            if (exitOverlay == null)
            {
                exitOverlay = Overlay("ExitOverlay", new Color(0f, 0f, 0f, 0.62f));
                Art(exitOverlay, "exit_bg");
                Art(exitOverlay, "exit_btn_confirm", () =>
                {
                    exitOverlay.gameObject.SetActive(false);
                    SettleAndExitGame(showEndPopup: false);
                });
                Art(exitOverlay, "exit_btn_close", CancelExit);
            }
            exitOverlay.SetAsLastSibling();
            exitOverlay.gameObject.SetActive(true);
        }

        void CancelExit()
        {
            if (exitOverlay != null) exitOverlay.gameObject.SetActive(false);
            if (inGame && !settled) playing = true;
        }

        void OpenEndModal()
        {
            if (endOverlay == null)
            {
                endOverlay = Overlay("EndOverlay", new Color(0f, 0f, 0f, 0.62f));
                Art(endOverlay, "end_bg");
                Art(endOverlay, "end_btn_close", CloseEndModal);
            }
            endOverlay.SetAsLastSibling();
            endOverlay.gameObject.SetActive(true);
        }

        void CloseEndModal()
        {
            if (endOverlay != null) endOverlay.gameObject.SetActive(false);
            SettleAndExitGame(showEndPopup: false);
        }

        void SettleAndExitGame(bool showEndPopup)
        {
            if (settled) return;
            settled = true;
            playing = false;
            inGame = false;
            if (gameOverlay != null) gameOverlay.gameObject.SetActive(false);
            ClearBooms();

            var res = RecordXiaoTianMatch3Run(Save, runCleared);
            flow.SaveActive();
            Refresh();

            if (res.IsReplayReward)
            {
                var grant = new RewardGrantResult();
                grant.Granted.Add(new GrantedRewardRecord
                {
                    Source = RewardEntry.Item(LittleStrongBigExpFruitItemId, res.ReplayFruitCount, "大经验果")
                });
                grant.Granted.Add(new GrantedRewardRecord
                {
                    Source = RewardEntry.Currency(CurrencyIds.Gold, res.ReplayGoldAmount, "金币")
                });
                hud.ShowRewardModal(grant);
            }
            else if (res.ReadyToClaim)
            {
                OpenSubmitModal();
            }
            else if (res.RunTotal > 0 && showEndPopup)
            {
                Message($"本局收集材料 {res.RunTotal} 颗，已计入小天印章进度！");
            }
        }

        int RandomTile() => rng.Next(100) < 88 ? rng.Next(4) : 4; // 12% XiaoTian seal for crisp single-player pacing

        void InitBoard()
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                    {
                        int t;
                        do { t = RandomTile(); }
                        while ((c >= 2 && board[r, c - 1] == t && board[r, c - 2] == t)
                            || (r >= 2 && board[r - 1, c] == t && board[r - 2, c] == t));
                        board[r, c] = t;
                    }
                if (HasValidMove()) break;
            }
            SyncAllTileVisuals();
        }

        void SyncAllTileVisuals()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    float y = boardY + r * cellSize;
                    tileCurY[r, c] = tileTargetY[r, c] = y;
                    var img = tileViews[r, c];
                    img.sprite = tileSprites[board[r, c]];
                    img.color = Color.white;
                    img.rectTransform.anchoredPosition = new Vector2(boardX + c * cellSize, -y);
                    img.rectTransform.localScale = Vector3.one;
                }
        }

        void OnClickTile(int r, int c)
        {
            if (!playing || phase != BoardPhase.Idle) return;
            if (selRow < 0)
            {
                SelectTile(r, c);
                return;
            }
            if (selRow == r && selCol == c)
            {
                ClearSelection();
                return;
            }
            if (Math.Abs(selRow - r) + Math.Abs(selCol - c) == 1)
            {
                swapR1 = selRow; swapC1 = selCol;
                swapR2 = r; swapC2 = c;
                ClearSelection();
                phase = BoardPhase.Swapping;
                phaseTimer = 0f;
            }
            else
            {
                SelectTile(r, c);
            }
        }

        void SelectTile(int r, int c)
        {
            selRow = r; selCol = c;
            if (selectBox != null)
            {
                selectBox.anchoredPosition = new Vector2(boardX + c * cellSize, -(boardY + r * cellSize));
                selectBox.SetAsLastSibling();
                selectBox.gameObject.SetActive(true);
            }
        }

        void ClearSelection()
        {
            selRow = selCol = -1;
            if (selectBox != null) selectBox.gameObject.SetActive(false);
        }

        bool FindMatches(List<(int r, int c)> outList)
        {
            outList.Clear();
            var mark = new bool[Rows, Cols];
            for (int r = 0; r < Rows; r++)
            {
                int run = 1;
                for (int c = 1; c <= Cols; c++)
                {
                    if (c < Cols && board[r, c] == board[r, c - 1]) run++;
                    else
                    {
                        if (run >= 3) for (int k = c - run; k < c; k++) mark[r, k] = true;
                        run = 1;
                    }
                }
            }
            for (int c = 0; c < Cols; c++)
            {
                int run = 1;
                for (int r = 1; r <= Rows; r++)
                {
                    if (r < Rows && board[r, c] == board[r - 1, c]) run++;
                    else
                    {
                        if (run >= 3) for (int k = r - run; k < r; k++) mark[k, c] = true;
                        run = 1;
                    }
                }
            }
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (mark[r, c]) outList.Add((r, c));
            return outList.Count > 0;
        }

        bool HasValidMove()
        {
            var tmp = new List<(int, int)>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    if (c + 1 < Cols)
                    {
                        (board[r, c], board[r, c + 1]) = (board[r, c + 1], board[r, c]);
                        bool ok = FindMatches(tmp);
                        (board[r, c], board[r, c + 1]) = (board[r, c + 1], board[r, c]);
                        if (ok) return true;
                    }
                    if (r + 1 < Rows)
                    {
                        (board[r, c], board[r + 1, c]) = (board[r + 1, c], board[r, c]);
                        bool ok = FindMatches(tmp);
                        (board[r, c], board[r + 1, c]) = (board[r + 1, c], board[r, c]);
                        if (ok) return true;
                    }
                }
            return false;
        }

        void StartPop()
        {
            foreach (var (r, c) in pendingMatches)
            {
                int t = board[r, c];
                if (t is >= 0 and < TileTypes) runCleared[t]++;
                SpawnBoom(r, c);
            }
            RefreshGameCounters();
            phase = BoardPhase.Popping;
            phaseTimer = 0f;
        }

        void SpawnBoom(int r, int c)
        {
            if (boomSprite == null || boardLayer == null) return;
            var rt = Node(boardLayer, "Boom", boardX + c * cellSize, boardY + r * cellSize, cellSize, cellSize);
            var img = Picture(rt, boomSprite, null);
            img.raycastTarget = false;
            img.preserveAspect = true;
            booms.Add((img, 0f));
        }

        void ClearBooms()
        {
            for (int i = 0; i < booms.Count; i++)
                if (booms[i].img != null) Destroy(booms[i].img.gameObject);
            booms.Clear();
        }

        void ApplyGravityAndRefill()
        {
            var removed = new bool[Rows, Cols];
            foreach (var (r, c) in pendingMatches) removed[r, c] = true;

            for (int c = 0; c < Cols; c++)
            {
                int write = Rows - 1;
                for (int r = Rows - 1; r >= 0; r--)
                {
                    if (removed[r, c]) continue;
                    board[write, c] = board[r, c];
                    tileCurY[write, c] = boardY + r * cellSize;
                    tileTargetY[write, c] = boardY + write * cellSize;
                    write--;
                }
                int spawnOffset = 1;
                for (int r = write; r >= 0; r--)
                {
                    board[r, c] = RandomTile();
                    tileCurY[r, c] = boardY - spawnOffset * cellSize;
                    tileTargetY[r, c] = boardY + r * cellSize;
                    spawnOffset++;
                }
            }

            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    var img = tileViews[r, c];
                    img.sprite = tileSprites[board[r, c]];
                    img.color = Color.white;
                    img.rectTransform.localScale = Vector3.one;
                    img.rectTransform.anchoredPosition = new Vector2(boardX + c * cellSize, -tileCurY[r, c]);
                }

            phase = BoardPhase.Falling;
        }

        void RefreshGameCounters()
        {
            if (Save == null) return;
            bool claimed = HasClaimedXiaoTian(Save);
            for (int i = 0; i < TileTypes; i++)
            {
                int need = XiaoTianMatNeeds[i];
                int cur = claimed ? runCleared[i] : Math.Min(need, GetXiaoTianMaterialCount(Save, i) + runCleared[i]);
                if (gameItemLabels[i] != null)
                    gameItemLabels[i].text = claimed ? $"+{runCleared[i]}" : $"{cur}/{need}";
            }
            if (gameTimeLabel != null)
                gameTimeLabel.text = Mathf.CeilToInt(Mathf.Max(0f, remaining)).ToString();
        }

        void Update()
        {
            UpdateMovie();
            if (!inGame) return;

            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            for (int i = booms.Count - 1; i >= 0; i--)
            {
                var b = booms[i];
                b.timer += dt;
                if (b.timer >= 0.25f)
                {
                    if (b.img != null) Destroy(b.img.gameObject);
                    booms.RemoveAt(i);
                }
                else
                {
                    booms[i] = b;
                    float t = b.timer / 0.25f;
                    b.img.color = new Color(1f, 1f, 1f, 1f - t);
                    b.img.rectTransform.localScale = Vector3.one * (0.85f + 0.45f * t);
                }
            }

            if (!playing) return;

            remaining -= dt;
            if (gameTimeLabel != null)
                gameTimeLabel.text = Mathf.CeilToInt(Mathf.Max(0f, remaining)).ToString();

            if (remaining <= 0f && phase == BoardPhase.Idle)
            {
                playing = false;
                OpenEndModal();
                return;
            }

            switch (phase)
            {
                case BoardPhase.Swapping:
                case BoardPhase.SwapBack:
                {
                    phaseTimer += dt;
                    float k = Mathf.Clamp01(phaseTimer / SwapDuration);
                    float t = phase == BoardPhase.Swapping ? k : (1f - k);
                    var p1 = new Vector2(boardX + swapC1 * cellSize, -(boardY + swapR1 * cellSize));
                    var p2 = new Vector2(boardX + swapC2 * cellSize, -(boardY + swapR2 * cellSize));
                    tileViews[swapR1, swapC1].rectTransform.anchoredPosition = Vector2.Lerp(p1, p2, t);
                    tileViews[swapR2, swapC2].rectTransform.anchoredPosition = Vector2.Lerp(p2, p1, t);
                    if (k >= 1f)
                    {
                        if (phase == BoardPhase.Swapping)
                        {
                            (board[swapR1, swapC1], board[swapR2, swapC2]) = (board[swapR2, swapC2], board[swapR1, swapC1]);
                            if (FindMatches(pendingMatches))
                            {
                                SyncAllTileVisuals();
                                StartPop();
                            }
                            else
                            {
                                (board[swapR1, swapC1], board[swapR2, swapC2]) = (board[swapR2, swapC2], board[swapR1, swapC1]);
                                phase = BoardPhase.SwapBack;
                                phaseTimer = 0f;
                            }
                        }
                        else
                        {
                            SyncAllTileVisuals();
                            phase = BoardPhase.Idle;
                        }
                    }
                    break;
                }
                case BoardPhase.Popping:
                {
                    phaseTimer += dt;
                    float k = Mathf.Clamp01(phaseTimer / PopDuration);
                    foreach (var (r, c) in pendingMatches)
                    {
                        tileViews[r, c].rectTransform.localScale = Vector3.one * (1f - 0.6f * k);
                        tileViews[r, c].color = new Color(1f, 1f, 1f, 1f - k);
                    }
                    if (k >= 1f) ApplyGravityAndRefill();
                    break;
                }
                case BoardPhase.Falling:
                {
                    bool anyMoving = false;
                    for (int r = 0; r < Rows; r++)
                        for (int c = 0; c < Cols; c++)
                        {
                            if (tileCurY[r, c] < tileTargetY[r, c])
                            {
                                tileCurY[r, c] = Mathf.Min(tileTargetY[r, c], tileCurY[r, c] + FallSpeed * dt);
                                tileViews[r, c].rectTransform.anchoredPosition = new Vector2(boardX + c * cellSize, -tileCurY[r, c]);
                                if (tileCurY[r, c] < tileTargetY[r, c]) anyMoving = true;
                            }
                        }
                    if (!anyMoving)
                    {
                        if (FindMatches(pendingMatches)) StartPop();
                        else
                        {
                            if (!HasValidMove()) InitBoard();
                            phase = BoardPhase.Idle;
                        }
                    }
                    break;
                }
            }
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

            // The yellow Flash btnClose is already rendered in the movie.
            var skipRt = Node(movieOverlay, "SkipMovie", 1765, 4, 153, 82);
            Picture(skipRt, null, () => StopMovie(invokeCallback: true)).color = Color.clear;
            movieOverlay.gameObject.SetActive(false);
        }

        void PlayMovie(string movieName, Action onDone)
        {
            StopMovie(invokeCallback: false);
            string fullPath = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(),
                "ui", "challenges", "getfivekings", "movies", movieName + ".mp4");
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

        void OnMovieError(VideoPlayer src, string msg)
        {
            Debug.LogWarning($"[GetFiveKings] Video error: {msg}");
            StopMovie(invokeCallback: true);
        }

        void StopMovie(bool invokeCallback)
        {
            if (!moviePlaying && (movieOverlay == null || !movieOverlay.gameObject.activeSelf)) return;
            moviePlaying = false;
            moviePreparing = false;
            movieEndHold = -1f;
            if (moviePlayer != null) { moviePlayer.Stop(); moviePlayer.targetTexture = null; }
            if (movieImage != null) movieImage.enabled = false;
            if (movieOverlay != null) movieOverlay.gameObject.SetActive(false);
            var cb = movieOnDone;
            movieOnDone = null;
            if (invokeCallback) cb?.Invoke();
        }

        void UpdateMovie()
        {
            if (!moviePlaying) return;
            if (moviePreparing)
            {
                moviePrepareElapsed += Time.unscaledDeltaTime;
                if (moviePrepareElapsed > 4.0f) StopMovie(invokeCallback: true);
            }
            else if (movieEndHold >= 0f)
            {
                movieEndHold -= Time.unscaledDeltaTime;
                if (movieEndHold <= 0f) StopMovie(invokeCallback: true);
            }
        }

        void OnDestroy()
        {
            ClearBooms();
            if (moviePlayer != null)
            {
                moviePlayer.prepareCompleted -= OnMoviePrepared;
                moviePlayer.loopPointReached -= OnMovieEnded;
                moviePlayer.errorReceived -= OnMovieError;
                moviePlayer.Stop();
                moviePlayer.targetTexture = null;
            }
            if (movieRT != null) { movieRT.Release(); Destroy(movieRT); movieRT = null; }
        }
    }
}
