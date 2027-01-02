using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using static Aoqi.Data.ChallengeCoreService;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed class XiaoNuoCollectGoldController : FiveKingPanel
    {
        // === SECTION MAP === Build → Refresh → StartSkyFlyer → UpdateSkyFlyer → FinishStage → Movie
        protected override string PanelId => "xiaonuocollectgold";
        protected override string AssetFolder => "ui/challenges/xiaonuocollectgold";

        const float StageW = 1920f, StageH = 1120f;
        const float PlayMinX = 90f, PlayMaxX = 1830f, FloorY = 1020f;
        const float Gravity = 3100f;
        const float JumpVel = -1680f;
        const float BounceVel = -1380f;
        const float MagnetClimbSpeed = -920f;
        const float BigClimbSpeed = -1350f;

        readonly Image[] powerBtns = new Image[XiaoNuoMaxStage];
        readonly Image[] powerDones = new Image[XiaoNuoMaxStage];
        Image btnClaimImg;
        TextMeshProUGUI statusLabel;

        // SkyFlyer minigame overlay
        RectTransform gameOverlay, pauseOverlay, movieOverlay;
        RectTransform entityLayer, playerRt;
        Image playerImg, life1Img, life2Img;
        Sprite sprJump, sprLight, sprBig, sprBomb, sprCloud, sprMagnet, sprBigItem, sprBombItem;
        Sprite sprLifeFull, sprLifeEmpty;
        TextMeshProUGUI scoreLabel, stageGoalLabel, startPromptLabel;

        enum PickKind { Coin, Magnet, Big, Bomb }
        sealed class SkyItem
        {
            public RectTransform Rt;
            public Image Img;
            public PickKind Kind;
            public float X, Y, Radius;
        }
        readonly List<SkyItem> skyItems = new();
        readonly System.Random rng = new();

        int activeStage = 1;
        int curGold, targetGold, lives;
        float playerX, playerY, playerVy;
        float magnetTimer, bigTimer, bombFlashTimer, spawnAccelTimer;
        bool inGame, playing, paused, launched, hasPickedFirst;

        // Movie player
        RawImage movieImage;
        VideoPlayer moviePlayer;
        RenderTexture movieRT;
        Action movieOnDone;
        bool moviePlaying, moviePreparing;
        float moviePrepareElapsed, movieEndHold;

        internal void Bind(PetAssetCache assets, TMP_FontAsset font, MainHudController owner,
            GameFlowManager session, OfficialClassicPopupController popup) =>
            base.Bind(assets, font, owner, session, null, popup);

        protected override void BuildFrame(RectTransform frame) => Art(frame, "main_bg");

        protected override void Build(RectTransform modern)
        {
            sprJump = SpriteFor((string)layout["entities"]["player_jump"]["png"]);
            sprLight = SpriteFor((string)layout["entities"]["player_light"]["png"]);
            sprBig = SpriteFor((string)layout["entities"]["player_big"]["png"]);
            sprBomb = SpriteFor((string)layout["entities"]["player_bomb"]["png"]);
            sprCloud = SpriteFor((string)layout["entities"]["cloud_coin"]["png"]);
            sprMagnet = SpriteFor((string)layout["entities"]["acc_magnet"]["png"]);
            sprBigItem = SpriteFor((string)layout["entities"]["acc_big"]["png"]);
            sprBombItem = SpriteFor((string)layout["entities"]["acc_bomb"]["png"]);
            sprLifeFull = SpriteFor((string)Nodes["life_full"]["png"]);
            sprLifeEmpty = SpriteFor((string)Nodes["life_empty"]["png"]);

            Art(core, "main_btn_close", Close);
            Art(core, "main_btn_story", () => PlayMovie("StartMovie", null));
            btnClaimImg = Art(core, "main_btn_claim", OnClickClaimOrGuide);
            for (int i = 0; i < XiaoNuoMaxStage; i++)
            {
                int stage1 = i + 1;
                powerBtns[i] = Art(core, $"main_btn_p{i}", () => StartStage(stage1));
                powerDones[i] = Art(core, $"main_done_p{i}");
                powerDones[i].raycastTarget = false;
            }

            var stRt = Node(core, "XNStatus", 420, 1062, 1080, 44);
            statusLabel = Label(stRt, "", 24f, dark: false);
            statusLabel.color = new Color32(255, 240, 150, 255);
            RuntimeChineseFont.ApplyCrispStyle(statusLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.12f, 0.16f, 0.36f, 1f), outlineWidth: 0.26f, withShadow: false);
        }

        protected override void Refresh()
        {
            if (Save == null) return;
            bool claimed = HasClaimedXiaoNuo(Save);
            int cleared = GetXiaoNuoClearedStage(Save);
            for (int i = 0; i < XiaoNuoMaxStage; i++)
            {
                bool done = claimed || i < cleared;
                if (powerDones[i] != null) powerDones[i].gameObject.SetActive(done);
                if (powerBtns[i] != null)
                {
                    bool canPlay = claimed || i <= cleared;
                    powerBtns[i].color = canPlay ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.9f);
                }
            }
            if (btnClaimImg != null)
                btnClaimImg.color = claimed ? new Color(0.65f, 0.65f, 0.65f, 1f) : Color.white;
            if (statusLabel != null)
                statusLabel.text = claimed
                    ? $"已获得 Lv.{XiaoNuoGrantLevel} 小诺！任选力量可无限重温弹跳接金币（通关赠大经验果×1 + 金币×150）"
                    : $"已领悟 {cleared}/{XiaoNuoMaxStage} 种伙伴力量 · 依次完成 4 关【小诺弹跳接金币】立刻获得 Lv.10 小诺！";
        }

        protected override void OnOpened()
        {
            HideOverlays();
            Refresh();
        }

        public override void Close()
        {
            StopMovie(invokeCallback: false);
            ClearSkyItems();
            inGame = playing = paused = false;
            HideOverlays();
            base.Close();
        }

        public override bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (moviePlaying) { StopMovie(invokeCallback: true); return true; }
            if (pauseOverlay != null && pauseOverlay.gameObject.activeSelf) { ResumeGame(); return true; }
            if (inGame) { OpenPauseModal(); return true; }
            Close();
            return true;
        }

        void HideOverlays()
        {
            if (gameOverlay != null) gameOverlay.gameObject.SetActive(false);
            if (pauseOverlay != null) pauseOverlay.gameObject.SetActive(false);
        }

        void OnClickClaimOrGuide()
        {
            if (Save == null) return;
            if (HasClaimedXiaoNuo(Save))
            {
                Message("你已经领取过 Lv.10 小诺啦！可以前往右侧诺亚圣坛开启【诺亚极限试炼】！");
                return;
            }
            int next = Math.Clamp(GetXiaoNuoClearedStage(Save) + 1, 1, XiaoNuoMaxStage);
            StartStage(next);
        }

        void StartStage(int stage1Based)
        {
            if (Save == null) return;
            bool claimed = HasClaimedXiaoNuo(Save);
            int cleared = GetXiaoNuoClearedStage(Save);
            if (!claimed && stage1Based > cleared + 1)
            {
                Message($"请先领悟【{XiaoNuoPowerNames[cleared]}】（第 {cleared + 1} 关）！");
                return;
            }
            activeStage = Math.Clamp(stage1Based, 1, XiaoNuoMaxStage);
            targetGold = XiaoNuoStageTargetScores[activeStage - 1];
            curGold = 0;
            lives = 2;
            playerX = StageW * 0.5f;
            playerY = FloorY;
            playerVy = 0f;
            magnetTimer = bigTimer = bombFlashTimer = spawnAccelTimer = 0f;
            launched = false;
            hasPickedFirst = false;
            paused = false;

            EnsureGameOverlay();
            ClearSkyItems();
            SpawnInitialSkyField();
            SyncGameHud();
            SyncPlayerVisual();
            if (startPromptLabel != null) startPromptLabel.gameObject.SetActive(true);

            inGame = true;
            playing = true;
            gameOverlay.SetAsLastSibling();
            gameOverlay.gameObject.SetActive(true);
        }

        void EnsureGameOverlay()
        {
            if (gameOverlay != null) return;
            gameOverlay = Overlay("SkyFlyerOverlay", new Color(0.05f, 0.08f, 0.16f, 1f));
            Art(gameOverlay, "game_bg");
            entityLayer = Node(gameOverlay, "EntityLayer", 0, 0, StageW, StageH);

            // Click anywhere on sky to launch first jump
            var clickRt = Node(gameOverlay, "LaunchHit", 0, 100, StageW, StageH - 100);
            Picture(clickRt, null, TryLaunchJump).color = Color.clear;

            var pRt = Node(entityLayer, "Player", 0, 0, 150, 140);
            pRt.anchorMin = pRt.anchorMax = new Vector2(0, 1);
            pRt.pivot = new Vector2(0.5f, 0.5f);
            playerImg = pRt.gameObject.AddComponent<Image>();
            playerImg.sprite = sprJump;
            playerImg.preserveAspect = true;
            playerImg.raycastTarget = false;
            playerRt = pRt;

            life1Img = Art(gameOverlay, "life_full");
            life1Img.raycastTarget = false;
            var life2Rt = Node(gameOverlay, "Life2", (float)Nodes["life_full"]["x"] + 76f, (float)Nodes["life_full"]["y"],
                (float)Nodes["life_full"]["w"], (float)Nodes["life_full"]["h"]);
            life2Img = life2Rt.gameObject.AddComponent<Image>();
            life2Img.sprite = sprLifeFull;
            life2Img.raycastTarget = false;

            Art(gameOverlay, "game_btn_close", OpenPauseModal);

            var scoreBox = Box(gameOverlay, "ScoreTxt", layout["gameScoreText"]);
            scoreLabel = Label(scoreBox, "0 / 1200", 30f, dark: false);
            scoreLabel.color = new Color32(255, 232, 64, 255);
            RuntimeChineseFont.ApplyCrispStyle(scoreLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.12f, 0.06f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: false);

            var goalRt = Node(gameOverlay, "StageGoal", 40, 26, 480, 46);
            stageGoalLabel = Label(goalRt, "", 26f, dark: false);
            stageGoalLabel.alignment = TextAlignmentOptions.MidlineLeft;
            stageGoalLabel.color = new Color32(180, 236, 255, 255);
            RuntimeChineseFont.ApplyCrispStyle(stageGoalLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.05f, 0.09f, 0.22f, 1f), outlineWidth: 0.26f, withShadow: false);

            var prRt = Node(gameOverlay, "StartPrompt", 460, 520, 1000, 74);
            startPromptLabel = Label(prRt, "点击画面或按【空格】起跳！移动鼠标 / A·D 接住金币与道具，避开炸弹！", 30f, dark: false);
            startPromptLabel.color = new Color32(255, 240, 130, 255);
            RuntimeChineseFont.ApplyCrispStyle(startPromptLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.08f, 0.12f, 0.26f, 1f), outlineWidth: 0.30f, withShadow: true);
        }

        void TryLaunchJump()
        {
            if (!inGame || !playing || paused || launched) return;
            launched = true;
            playerVy = JumpVel;
            if (startPromptLabel != null) startPromptLabel.gameObject.SetActive(false);
        }

        void OpenPauseModal()
        {
            if (!inGame) return;
            paused = true;
            if (pauseOverlay == null)
            {
                pauseOverlay = Overlay("PauseOverlay", new Color(0f, 0f, 0f, 0.62f));
                Art(pauseOverlay, "pause_bg");
                Art(pauseOverlay, "pause_btn_ok", () =>
                {
                    pauseOverlay.gameObject.SetActive(false);
                    ExitSkyFlyer(won: false);
                });
                Art(pauseOverlay, "pause_btn_close", ResumeGame);
            }
            pauseOverlay.SetAsLastSibling();
            pauseOverlay.gameObject.SetActive(true);
        }

        void ResumeGame()
        {
            if (pauseOverlay != null) pauseOverlay.gameObject.SetActive(false);
            paused = false;
        }

        void ClearSkyItems()
        {
            for (int i = 0; i < skyItems.Count; i++)
                if (skyItems[i].Rt != null) Destroy(skyItems[i].Rt.gameObject);
            skyItems.Clear();
        }

        void SpawnItem(PickKind kind, float x, float y)
        {
            var rt = Node(entityLayer, "Sky_" + kind, 0, 0, 88, 88);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = kind switch
            {
                PickKind.Magnet => sprMagnet,
                PickKind.Big => sprBigItem,
                PickKind.Bomb => sprBombItem,
                _ => sprCloud
            };
            img.preserveAspect = true;
            img.raycastTarget = false;
            var item = new SkyItem { Rt = rt, Img = img, Kind = kind, X = x, Y = y, Radius = kind == PickKind.Coin ? 56f : 50f };
            rt.anchoredPosition = new Vector2(x, -y);
            skyItems.Add(item);
        }

        void SpawnInitialSkyField()
        {
            // Guarantee an inviting column of reachable golden coins right above XiaoNuo!
            float lastX = StageW * 0.5f;
            for (int i = 0; i < 12; i++)
            {
                float y = 840f - i * 110f;
                float x = Mathf.Clamp(lastX + rng.Next(-260, 261), 160f, StageW - 160f);
                lastX = x;
                SpawnItem(PickKind.Coin, x, y);
                if (i % 2 == 1)
                    SpawnItem(PickKind.Coin, Mathf.Clamp(x + (x > 960 ? -340 : 340), 160f, StageW - 160f), y - 35f);
            }
        }

        void SpawnTopRow()
        {
            float baseX = rng.Next(180, (int)StageW - 180);
            SpawnItem(PickKind.Coin, baseX, -50f);
            float secondX = Mathf.Clamp(baseX + (baseX > 960 ? -rng.Next(260, 520) : rng.Next(260, 520)), 180f, StageW - 180f);
            SpawnItem(PickKind.Coin, secondX, -100f);
        }

        void SyncGameHud()
        {
            if (scoreLabel != null) scoreLabel.text = $"{curGold}/{targetGold}";
            if (stageGoalLabel != null)
                stageGoalLabel.text = $"第 {activeStage} 关 · {XiaoNuoPowerNames[activeStage - 1]}";
            if (life1Img != null) life1Img.sprite = lives >= 1 ? sprLifeFull : sprLifeEmpty;
            if (life2Img != null) life2Img.sprite = lives >= 2 ? sprLifeFull : sprLifeEmpty;
        }

        void SyncPlayerVisual()
        {
            if (playerRt == null) return;
            playerRt.anchoredPosition = new Vector2(playerX, -playerY);
            if (playerImg != null)
                playerImg.sprite = bombFlashTimer > 0f ? sprBomb
                    : bigTimer > 0f ? sprBig
                    : magnetTimer > 0f ? sprLight
                    : sprJump;
        }

        void ExitSkyFlyer(bool won)
        {
            inGame = playing = paused = false;
            ClearSkyItems();
            if (gameOverlay != null) gameOverlay.gameObject.SetActive(false);
            if (pauseOverlay != null) pauseOverlay.gameObject.SetActive(false);

            if (!won)
            {
                Refresh();
                Message("本局未达到目标金币，再跳一次一定能过关！");
                return;
            }

            var res = RecordXiaoNuoStageClear(Save, activeStage, flow.CultivationV1,
                flow.ProgressionConfig, flow.Cultivation, out var pet);
            flow.SaveActive();
            Refresh();

            if (res.GrantedXiaoNuo)
            {
                string storage = pet != null && pet.StorageZone == PetStorageZone.Warehouse
                    ? "已放入你的精灵仓库！" : "已放入你的精灵背包！";
                PlayMovie("StartMovie", () =>
                {
                    if (classicPopup != null && pet != null)
                        classicPopup.ShowGetPet(XiaoNuoUnitId, XiaoNuoGrantLevel, storage, Refresh);
                    else Message("恭喜领悟全部 4 种伙伴力量，获得 Lv.10 小诺！");
                });
            }
            else if (res.IsReplayReward)
            {
                var grant = new RewardGrantResult();
                grant.Granted.Add(new GrantedRewardRecord { Source = RewardEntry.Item(LittleStrongBigExpFruitItemId, res.ReplayFruitCount, "大经验果") });
                grant.Granted.Add(new GrantedRewardRecord { Source = RewardEntry.Currency(CurrencyIds.Gold, res.ReplayGoldAmount, "金币") });
                hud.ShowRewardModal(grant);
            }
            else
            {
                Message($"恭喜领悟【{XiaoNuoPowerNames[activeStage - 1]}】！" +
                    (res.GoldAwarded > 0 ? $" 获得金币 ×{res.GoldAwarded}！" : ""));
            }
        }

        void Update()
        {
            UpdateMovie();
            if (!inGame || !playing || paused) return;

            float dt = Mathf.Min(0.04f, Time.unscaledDeltaTime);
            if (!launched)
            {
                if (Input.GetKeyDown(KeyCode.Space)) TryLaunchJump();
                return;
            }

            // Horizontal control: keyboard A/D or arrows, or mouse position mapped onto 1920x1120 stage
            float kb = 0f;
            if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) kb -= 1f;
            if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) kb += 1f;
            if (Mathf.Abs(kb) > 0.01f)
            {
                playerX = Mathf.Clamp(playerX + kb * 1250f * dt, PlayMinX, PlayMaxX);
                playerRt.localScale = new Vector3(kb >= 0 ? 1f : -1f, 1f, 1f);
            }
            else if (RectTransformUtility.ScreenPointToLocalPointInRectangle(entityLayer, Input.mousePosition, null, out var lp))
            {
                float targetX = Mathf.Clamp(lp.x, PlayMinX, PlayMaxX);
                float dx = targetX - playerX;
                if (Mathf.Abs(dx) > 4f)
                {
                    playerX += dx * Mathf.Min(1f, dt * 11f);
                    playerRt.localScale = new Vector3(dx >= 0 ? 1f : -1f, 1f, 1f);
                }
            }

            if (magnetTimer > 0f) magnetTimer = Mathf.Max(0f, magnetTimer - dt);
            if (bigTimer > 0f) bigTimer = Mathf.Max(0f, bigTimer - dt);
            if (bombFlashTimer > 0f) bombFlashTimer = Mathf.Max(0f, bombFlashTimer - dt);

            // Vertical physics + camera scroll when XiaoNuo climbs above mid-screen
            if (bigTimer > 0f) playerVy = BigClimbSpeed;
            else if (magnetTimer > 0f) playerVy = MagnetClimbSpeed;
            else playerVy += Gravity * dt;

            playerY += playerVy * dt;
            float scrollDown = 0f;
            if (playerY < 500f)
            {
                scrollDown = 500f - playerY;
                playerY = 500f;
            }

            // Spawn powerups / bombs periodically
            spawnAccelTimer += dt;
            if (spawnAccelTimer >= 3.2f)
            {
                spawnAccelTimer = 0f;
                int roll = rng.Next(100);
                var kind = roll < 38 ? PickKind.Magnet : roll < 68 ? PickKind.Big : PickKind.Bomb;
                SpawnItem(kind, rng.Next(180, (int)StageW - 180), -60f);
            }

            // Update sky items & collisions
            float highestY = StageH;
            float catchRadius = magnetTimer > 0f ? 290f : 96f;
            for (int i = skyItems.Count - 1; i >= 0; i--)
            {
                var it = skyItems[i];
                it.Y += scrollDown + 110f * dt;
                if (it.Kind == PickKind.Coin && magnetTimer > 0f)
                {
                    float dx = playerX - it.X, dy = playerY - it.Y;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d < 420f && d > 1f) { it.X += dx / d * 780f * dt; it.Y += dy / d * 780f * dt; }
                }
                it.Rt.anchoredPosition = new Vector2(it.X, -it.Y);
                if (it.Y < highestY) highestY = it.Y;

                float distSq = (it.X - playerX) * (it.X - playerX) + (it.Y - playerY) * (it.Y - playerY);
                float hitR = (it.Kind == PickKind.Coin ? catchRadius : 92f);
                if (distSq <= hitR * hitR)
                {
                    Destroy(it.Rt.gameObject);
                    skyItems.RemoveAt(i);
                    hasPickedFirst = true;
                    switch (it.Kind)
                    {
                        case PickKind.Coin:
                            curGold += 100;
                            if (bigTimer <= 0f && magnetTimer <= 0f) playerVy = BounceVel;
                            break;
                        case PickKind.Magnet:
                            magnetTimer = 4.5f;
                            curGold += 120;
                            break;
                        case PickKind.Big:
                            bigTimer = 3.2f;
                            curGold += 150;
                            break;
                        case PickKind.Bomb:
                            if (bigTimer <= 0f)
                            {
                                lives--;
                                bombFlashTimer = 0.6f;
                                playerVy = BounceVel * 0.75f;
                                if (lives <= 0) { SyncGameHud(); ExitSkyFlyer(won: false); return; }
                            }
                            break;
                    }
                    SyncGameHud();
                    if (curGold >= targetGold) { ExitSkyFlyer(won: true); return; }
                    continue;
                }

                if (it.Y > StageH + 100f)
                {
                    Destroy(it.Rt.gameObject);
                    skyItems.RemoveAt(i);
                }
            }

            if (highestY > 95f) SpawnTopRow();

            if (playerY >= FloorY)
            {
                if (hasPickedFirst)
                {
                    ExitSkyFlyer(won: false);
                    return;
                }
                playerY = FloorY;
                playerVy = JumpVel;
            }
            SyncPlayerVisual();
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
                "ui", "challenges", "xiaonuocollectgold", "movies", movieName + ".mp4");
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
