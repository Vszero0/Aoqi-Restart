using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Aoqi.Data.ChallengeCoreService;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed class AruiPrevolveMinigameController : FiveKingPanel
    {
        protected override string PanelId => "aruiprevolve";
        protected override string AssetFolder => "ui/minigames/aruiprevolve";
        public event Action OnOpenLifeKing;

        const float PlayfieldHeight = 1012f;
        const float TreeX = 238f;
        const float TreeWrapHeight = 1120f;
        const float BaseGameSpeed = 300f;
        const float SpeedStepPerFiveFruits = 50f;
        const float BirdSpeedX = 360f;
        const float SpawnInterval = 1.5f;
        const float ItemSpawnY = -160f;
        const float ItemCullY = 1120f;
        const float InvulnGraceSeconds = 1.0f;
        static readonly int[] Rate1 = { 0, 30, 60, 80, 100 };
        static readonly int[] Rate2 = { 0, 20, 40, 70, 100 };

        readonly Dictionary<string, Clip> clips = new();
        readonly List<FallingItem> items = new();
        readonly TextMeshProUGUI[] mainFruitLabels = new TextMeshProUGUI[4];
        readonly Sprite[] timeDigits = new Sprite[10];
        readonly Sprite[] fruitDigits = new Sprite[10];
        readonly Image[] timeSlots = new Image[3];
        readonly Image[,] fruitSlots = new Image[4, 2];
        readonly int[] runFruits = new int[4];
        float[] vineX = { 360f, 960f, 1560f };
        float playerY = 700f;

        ItemHoverTooltip fruitTooltip;
        Sprite lifeFullSprite, lifeEmptySprite;
        RectTransform playfield, actorsLayer, treesRt, ruleOverlay, exitOverlay, resultOverlay;
        Image life0, life1, playerView;
        Clip playerClip;
        string playerState;
        float playerClipElapsed;
        int playerLane, targetLane, jumpDir;
        float playerX, invulnTimer;
        int life;
        float remaining, spawnTimer, treeStageY, gameSpeed;
        int[] activeRate;
        bool inGame, playing, settled;

        internal void Bind(PetAssetCache cache, TMP_FontAsset font, MainHudController hud,
            GameFlowManager flow, OfficialClassicPopupController classicPopup) =>
            base.Bind(cache, font, hud, flow, null, classicPopup);

        protected override void BuildFrame(RectTransform frame) => Art(frame, "main_bg");

        protected override void Build(RectTransform modern)
        {
            vineX = ((JArray)layout["vineX"]).ToObject<float[]>();
            playerY = (float)layout["playerY"];
            lifeFullSprite = SpriteFor((string)Nodes["life_0"]["png"]);
            lifeEmptySprite = SpriteFor((string)Nodes["life_empty_ref"]["png"]);
            for (int i = 0; i < 10; i++)
            {
                timeDigits[i] = SpriteFor((string)layout["timeDigits"][i]);
                fruitDigits[i] = SpriteFor((string)layout["fruitDigits"][i]);
            }

            Art(core, "main_btn_close", Close);
            Art(core, "main_btn_enter", EnterGame);
            Art(core, "main_btn_evolve", () =>
            {
                Close();
                if (OnOpenLifeKing != null) OnOpenLifeKing.Invoke();
                else Message("阿瑞进化面板尚未绑定。");
            });

            fruitTooltip = new ItemHoverTooltip(core, cache);
            var textRects = (JArray)layout["mainFruitTextRects"];
            var hitRects = (JArray)layout["mainFruitHitRects"];
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var lbl = Label(Box(core, $"FruitCount_{i}", textRects[i]), "0/0", 30f);
                mainFruitLabels[i] = lbl;

                var hit = Box(core, $"FruitHit_{i}", hitRects[i]);
                Picture(hit, null, () => ShowFruitTooltip(hit, idx)).color = Color.clear;
                var trig = hit.gameObject.AddComponent<EventTrigger>();
                var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enter.callback.AddListener(_ => ShowFruitTooltip(hit, idx));
                var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exit.callback.AddListener(_ => fruitTooltip?.Hide());
                trig.triggers.Add(enter);
                trig.triggers.Add(exit);
            }
        }

        void ShowFruitTooltip(RectTransform anchor, int idx)
        {
            if (fruitTooltip == null || Save == null) return;
            int cur = GetAruiFruitCount(Save, idx);
            int need = AruiFruitNeeds[idx];
            string title = AruiFruitNames[idx];
            string status = HasClaimedArui(Save)
                ? $"进度：{need}/{need}（已获得阿瑞）"
                : cur >= need ? $"进度：{cur}/{need}（已集满）" : $"进度：{cur}/{need}";
            string desc = HasClaimedArui(Save)
                ? $"已成功获得生命之王阿瑞！继续游玩单局接满 {AruiReplayMinFruits} 个果实，每次可获大经验果 ×{AruiReplayFruitCount}、金币 ×{AruiReplayGoldAmount}。"
                : "点击【开始游戏】帮阿瑞爬藤接果子，集齐全部四种果实即可直接获得 Lv.10 阿瑞！";
            fruitTooltip.Show(anchor, title, status, desc);
        }

        protected override void Refresh()
        {
            if (Save == null) return;
            bool claimed = HasClaimedArui(Save);
            for (int i = 0; i < 4; i++)
            {
                int need = AruiFruitNeeds[i];
                int cur = claimed ? need : GetAruiFruitCount(Save, i);
                mainFruitLabels[i].text = $"{cur}/{need}";
                mainFruitLabels[i].color = cur >= need
                    ? new Color32(140, 255, 107, 255)
                    : new Color32(255, 245, 205, 255);
            }
        }

        protected override void OnOpened()
        {
            fruitTooltip?.Hide();
            if (HasCompletedAruiFruits(Save) && !HasClaimedArui(Save) &&
                TryClaimAruiPet(Save, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation, out var pet, out _))
            {
                flow.SaveActive();
                Refresh();
                ShowGetPetModal(pet);
            }
        }

        public override void Close()
        {
            fruitTooltip?.Hide();
            ResetGameState();
            base.Close();
        }

        void OnDisable()
        {
            fruitTooltip?.Hide();
            playing = false;
        }

        public override bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (resultOverlay != null && resultOverlay.gameObject.activeSelf) { SettleAndClose(); return true; }
            if (exitOverlay != null && exitOverlay.gameObject.activeSelf) { CancelExitConfirm(); return true; }
            if (ruleOverlay != null && ruleOverlay.gameObject.activeSelf) { ReturnToMain(); return true; }
            if (inGame) { ShowExitConfirm(); return true; }
            return base.TryHandleEscape();
        }

        void EnterGame()
        {
            fruitTooltip?.Hide();
            ResetGameState();
            inGame = true;
            settled = false;
            Array.Clear(runFruits, 0, runFruits.Length);
            life = 2;
            remaining = AruiRunDurationSeconds;
            spawnTimer = SpawnInterval;
            gameSpeed = BaseGameSpeed;
            treeStageY = -TreeWrapHeight;
            activeRate = UnityEngine.Random.value < 0.5f ? Rate1 : Rate2;

            var game = Modal("game_bg");
            playfield = Node(game, "Playfield", 0, 0, 1920, PlayfieldHeight);
            playfield.gameObject.AddComponent<RectMask2D>();
            var treesImg = Art(playfield, "game_trees");
            treesRt = treesImg.rectTransform;
            treesRt.anchoredPosition = new Vector2(TreeX, -treeStageY);
            actorsLayer = Node(playfield, "Actors", 0, 0, 1920, PlayfieldHeight);

            var playerNode = Node(actorsLayer, "Player", vineX[1], playerY, 0, 0);
            playerView = Picture(playerNode, null);
            ResetPlayerToCenter(false);

            Art(game, "game_hud");
            Art(game, "game_btn_close", ShowExitConfirm);
            life0 = Art(game, "life_0");
            life1 = Art(game, "life_1");

            var timeCenters = (JArray)layout["timeDigitCenters"];
            for (int i = 0; i < 3; i++)
            {
                var rt = Node(game, $"TimeDigit_{i}", (float)timeCenters[i]["x"], (float)timeCenters[i]["y"], 0, 0);
                rt.pivot = new Vector2(0.5f, 0.5f);
                timeSlots[i] = Picture(rt, timeDigits[0]);
            }

            var fSlots = (JArray)layout["fruitDigitSlots"];
            for (int f = 0; f < 4; f++)
            {
                for (int d = 0; d < 2; d++)
                {
                    var rt = Node(game, $"FruitDigit_{f}_{d}", (float)fSlots[f][d]["x"], (float)fSlots[f][d]["y"], 0, 0);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    fruitSlots[f, d] = Picture(rt, fruitDigits[0]);
                }
            }

            UpdateLifeHud(life);
            UpdateScoreHud();

            ruleOverlay = Full(game, "RuleOverlay");
            ruleOverlay.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.45f);
            Art(ruleOverlay, "rule_bg");
            Art(ruleOverlay, "rule_btn_ok", () =>
            {
                ruleOverlay.gameObject.SetActive(false);
                playing = true;
            });
            Art(ruleOverlay, "rule_btn_cancel", ReturnToMain);
        }

        void ResetGameState()
        {
            inGame = false;
            playing = false;
            items.Clear();
            playfield = actorsLayer = treesRt = ruleOverlay = exitOverlay = resultOverlay = null;
            playerView = life0 = life1 = null;
        }

        void ReturnToMain()
        {
            ResetGameState();
            Dismiss();
            Refresh();
        }

        void ShowExitConfirm()
        {
            if (!inGame || resultOverlay != null) return;
            if (ruleOverlay != null && ruleOverlay.gameObject.activeSelf) { ReturnToMain(); return; }
            if (exitOverlay != null && exitOverlay.gameObject.activeSelf) return;
            playing = false;
            exitOverlay = Full(playfield.parent, "ExitConfirmOverlay");
            exitOverlay.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.45f);
            Art(exitOverlay, "tips_exit_bg");
            Art(exitOverlay, "tips_btn_close", CancelExitConfirm);
            Art(exitOverlay, "tips_exit_btn_cancel", CancelExitConfirm);
            Art(exitOverlay, "tips_exit_btn_ok", SettleAndClose);
        }

        void CancelExitConfirm()
        {
            if (exitOverlay != null)
            {
                Destroy(exitOverlay.gameObject);
                exitOverlay = null;
            }
            if (inGame && resultOverlay == null) playing = true;
        }

        void ShowResultOverlay()
        {
            if (!inGame || resultOverlay != null) return;
            playing = false;
            if (exitOverlay != null)
            {
                Destroy(exitOverlay.gameObject);
                exitOverlay = null;
            }
            resultOverlay = Full(playfield.parent, "ResultOverlay");
            resultOverlay.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.45f);
            Art(resultOverlay, "tips_result_bg");
            var rects = (JArray)layout["tipsResultTextRects"];
            for (int i = 0; i < 4; i++)
            {
                var lbl = Label(Box(resultOverlay, $"ResultFruit_{i}", rects[i]), runFruits[i].ToString(), 36f, dark: false);
                lbl.color = new Color32(255, 224, 0, 255); // Official Flash #FFE000
                lbl.overflowMode = TextOverflowModes.Overflow;
                lbl.enableAutoSizing = false;
                lbl.fontSize = 36f;
                RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.04f, 0.10f, 0.04f, 1f), outlineWidth: 0.24f, withShadow: true);
            }
            Art(resultOverlay, "tips_btn_close", SettleAndClose);
            Art(resultOverlay, "tips_result_btn_ok", SettleAndClose);
        }

        void SettleAndClose()
        {
            if (settled) return;
            settled = true;
            var snapshot = new int[4];
            Array.Copy(runFruits, snapshot, 4);
            var res = RecordAruiFruitRun(Save, snapshot, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation);
            flow.SaveActive();
            ReturnToMain();

            if (res.GrantedPet && res.Pet != null)
            {
                ShowGetPetModal(res.Pet);
                return;
            }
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
        }

        void ShowGetPetModal(OwnedPetInstance pet)
        {
            var get = Modal("get_bg");
            void ConfirmPet()
            {
                Dismiss();
                string storage = pet.StorageZone == PetStorageZone.Warehouse
                    ? "已放入你的精灵仓库！" : "已放入你的精灵背包！";
                classicPopup.ShowGetPet(AruiPetUnitId, AruiPetLevel, storage, Refresh);
            }
            Art(get, "get_btn_ok", ConfirmPet);
        }

        void Update()
        {
            if (!playing || !IsOpen || classicPopup.IsOpen) return;
            float dt = Mathf.Min(0.1f, Time.unscaledDeltaTime);

            remaining = Mathf.Max(0f, remaining - dt);
            treeStageY += gameSpeed * dt;
            if (treeStageY > 0f) treeStageY -= TreeWrapHeight;
            treesRt.anchoredPosition = new Vector2(TreeX, -treeStageY);

            if (invulnTimer > 0f)
            {
                invulnTimer = Mathf.Max(0f, invulnTimer - dt);
                playerView.color = invulnTimer > 0f
                    ? new Color(1f, 1f, 1f, Mathf.Repeat(invulnTimer * 12f, 1f) < 0.5f ? 0.45f : 1f)
                    : Color.white;
            }

            HandleInput();
            AdvancePlayer(dt);

            if ((spawnTimer -= dt) <= 0f)
            {
                spawnTimer += SpawnInterval;
                SpawnItem();
            }

            AdvanceItems(dt);
            CheckCollisions();
            UpdateScoreHud();

            if (remaining <= 0f && life > 0 && playerState != "player_hit")
                ShowResultOverlay();
        }

        void HandleInput()
        {
            if (playerState == "player_jump" || playerState == "player_hit") return;
            int dir = 0;
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) dir = -1;
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) dir = 1;
            else if (Input.GetMouseButtonDown(0) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(playfield, Input.mousePosition,
                    playerView.canvas.worldCamera, out var pt) &&
                pt.x >= 0f && pt.x <= 1920f && pt.y <= 0f && pt.y >= -PlayfieldHeight)
            {
                // Ignore clicks near the top-right close button.
                if (!(pt.x >= 1750f && pt.y >= -180f))
                {
                    float dx = pt.x - playerX;
                    if (Mathf.Abs(dx) >= 120f) dir = dx < 0f ? -1 : 1;
                }
            }
            if (dir == 0) return;
            int nextLane = playerLane + dir;
            if (nextLane < 0 || nextLane >= vineX.Length) return;
            targetLane = nextLane;
            jumpDir = dir;
            PlayPlayerClip("player_jump", 1f);
        }

        void ResetPlayerToCenter(bool withInvuln)
        {
            playerLane = targetLane = 1;
            playerX = vineX[playerLane];
            invulnTimer = withInvuln ? InvulnGraceSeconds : 0f;
            playerView.color = Color.white;
            PlayPlayerClip("player_climb", 1f);
        }

        void PlayPlayerClip(string key, float scaleX)
        {
            playerState = key;
            playerClip = LoadClip(key);
            playerClipElapsed = 0f;
            var rt = playerView.rectTransform;
            rt.pivot = playerClip.Pivot;
            rt.anchoredPosition = new Vector2(playerX, -playerY);
            rt.localScale = new Vector3(scaleX, 1f, 1f);
            ApplyClipFrame(playerView, playerClip, 0);
        }

        void AdvancePlayer(float dt)
        {
            playerClipElapsed += dt;
            int frame = (int)(playerClipElapsed * playerClip.Fps);
            if (playerState == "player_climb")
            {
                ApplyClipFrame(playerView, playerClip, frame % playerClip.Frames.Length);
                return;
            }
            if (playerState == "player_jump")
            {
                if (frame >= playerClip.Frames.Length)
                {
                    playerLane = targetLane;
                    playerX = vineX[playerLane];
                    PlayPlayerClip("player_climb", 1f);
                    return;
                }
                playerView.rectTransform.localScale = new Vector3(frame >= 4 ? jumpDir : 1f, 1f, 1f);
                ApplyClipFrame(playerView, playerClip, frame);
                return;
            }
            if (playerState == "player_eat")
            {
                if (frame >= playerClip.Frames.Length)
                {
                    PlayPlayerClip("player_climb", 1f);
                    return;
                }
                ApplyClipFrame(playerView, playerClip, frame);
                return;
            }
            if (playerState == "player_hit")
            {
                if (frame >= playerClip.Frames.Length)
                {
                    life = Mathf.Max(0, life - 1);
                    UpdateLifeHud(life);
                    if (life <= 0) ShowResultOverlay();
                    else ResetPlayerToCenter(true);
                    return;
                }
                ApplyClipFrame(playerView, playerClip, frame);
            }
        }

        void SpawnItem()
        {
            int itemKind;
            int roll = UnityEngine.Random.Range(1, 101);
            if (roll < 15)
            {
                itemKind = UnityEngine.Random.value < 0.5f ? 4 : 5; // 4=snail, 5=bird
            }
            else
            {
                int fruitRoll = UnityEngine.Random.Range(0, 100);
                itemKind = 0;
                for (int i = 0; i < 4; i++)
                {
                    if (fruitRoll >= activeRate[i] && fruitRoll < activeRate[i + 1])
                    {
                        itemKind = i;
                        break;
                    }
                }
            }

            string clipKey = itemKind switch
            {
                4 => "item_snail",
                5 => "item_bird",
                _ => $"item_fruit_{itemKind}"
            };
            var clip = LoadClip(clipKey);
            float sx = vineX[UnityEngine.Random.Range(0, vineX.Length)];
            var rt = Node(actorsLayer, clipKey, sx, ItemSpawnY, 0, 0);
            rt.pivot = clip.Pivot;
            int dir = itemKind == 5 ? (UnityEngine.Random.value < 0.5f ? 1 : -1) : 1;
            rt.localScale = new Vector3(dir, 1f, 1f);
            var view = Picture(rt, clip.Frames[0]);
            view.rectTransform.sizeDelta = clip.Size;
            // Keep player rendered above falling items.
            playerView.transform.SetAsLastSibling();

            items.Add(new FallingItem
            {
                Kind = itemKind,
                Clip = clip,
                View = view,
                X = sx,
                Y = ItemSpawnY,
                Dir = dir
            });
        }

        void AdvanceItems(float dt)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                item.Y += gameSpeed * dt;
                if (item.Kind == 5) // bird: Dir=+1 flies left (scaleX=+1), Dir=-1 flies right (scaleX=-1)
                {
                    item.X += (item.Dir == 1 ? -BirdSpeedX : BirdSpeedX) * dt;
                    if (item.X < vineX[0]) { item.X = vineX[0]; item.Dir = -1; item.View.rectTransform.localScale = new Vector3(-1f, 1f, 1f); }
                    else if (item.X > vineX[vineX.Length - 1]) { item.X = vineX[vineX.Length - 1]; item.Dir = 1; item.View.rectTransform.localScale = new Vector3(1f, 1f, 1f); }
                    item.Elapsed += dt;
                    int f = (int)(item.Elapsed * item.Clip.Fps) % item.Clip.Frames.Length;
                    ApplyClipFrame(item.View, item.Clip, f);
                }
                if (item.Y >= ItemCullY)
                {
                    Destroy(item.View.gameObject);
                    items.RemoveAt(i);
                    continue;
                }
                item.View.rectTransform.anchoredPosition = new Vector2(item.X, -item.Y);
            }
        }

        void CheckCollisions()
        {
            if (invulnTimer > 0f || playerState == "player_jump" || playerState == "player_hit" || life <= 0)
                return;
            var climb = LoadClip("player_climb");
            var playerBox = StageBox(playerX, playerY, climb, 1f, 0.72f);

            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                float shrink = item.Kind < 4 ? 0.85f : (item.Kind == 5 ? 0.58f : 0.72f);
                var itemBox = StageBox(item.X, item.Y, item.Clip, item.Dir, shrink);
                if (!playerBox.Overlaps(itemBox)) continue;

                Destroy(item.View.gameObject);
                items.RemoveAt(i);
                if (item.Kind < 4)
                {
                    runFruits[item.Kind]++;
                    int total = runFruits[0] + runFruits[1] + runFruits[2] + runFruits[3];
                    gameSpeed = BaseGameSpeed + (total / 5) * SpeedStepPerFiveFruits;
                    PlayPlayerClip("player_eat", 1f);
                }
                else
                {
                    UpdateLifeHud(Mathf.Max(0, life - 1));
                    PlayPlayerClip("player_hit", 1f);
                }
                break;
            }
        }

        static Rect StageBox(float x, float y, Clip clip, float scaleX, float shrink)
        {
            float left = scaleX >= 0f ? x - clip.PivotPx.x : x - (clip.Size.x - clip.PivotPx.x);
            float top = y - clip.PivotPx.y;
            float w = clip.Size.x * shrink;
            float h = clip.Size.y * shrink;
            return new Rect(left + (clip.Size.x - w) * 0.5f, top + (clip.Size.y - h) * 0.5f, w, h);
        }

        void UpdateLifeHud(int displayLife)
        {
            if (life0 == null || life1 == null) return;
            life0.sprite = displayLife >= 1 ? lifeFullSprite : lifeEmptySprite;
            life1.sprite = displayLife >= 2 ? lifeFullSprite : lifeEmptySprite;
        }

        void UpdateScoreHud()
        {
            int secs = Mathf.Clamp(Mathf.CeilToInt(remaining), 0, 999);
            int h = secs / 100;
            int t = (secs / 10) % 10;
            int o = secs % 10;
            SetDigit(timeSlots[0], timeDigits[h], secs >= 100);
            SetDigit(timeSlots[1], timeDigits[t], secs >= 10);
            SetDigit(timeSlots[2], timeDigits[o], true);

            for (int f = 0; f < 4; f++)
            {
                int val = Mathf.Clamp(runFruits[f], 0, 99);
                SetDigit(fruitSlots[f, 0], fruitDigits[val / 10], val >= 10);
                SetDigit(fruitSlots[f, 1], fruitDigits[val % 10], true);
            }
        }

        static void SetDigit(Image slot, Sprite sprite, bool visible)
        {
            slot.gameObject.SetActive(visible);
            if (!visible || sprite == null) return;
            slot.sprite = sprite;
            slot.rectTransform.sizeDelta = sprite.rect.size;
        }

        static void ApplyClipFrame(Image view, Clip clip, int index)
        {
            var sp = clip.Frames[index];
            view.sprite = sp;
            view.rectTransform.sizeDelta = clip.Size;
        }

        Clip LoadClip(string key)
        {
            if (clips.TryGetValue(key, out var existing)) return existing;
            var node = layout["actors"][key];
            var frameNames = (JArray)node["frames"];
            var frames = new Sprite[frameNames.Count];
            for (int i = 0; i < frameNames.Count; i++)
                frames[i] = SpriteFor((string)frameNames[i]);
            float w = (float)node["w"];
            float h = (float)node["h"];
            float px = (float)node["pivotX"];
            float py = (float)node["pivotY"];
            var clip = new Clip
            {
                Fps = (float)node["fps"],
                Size = new Vector2(w, h),
                PivotPx = new Vector2(px, py),
                Pivot = new Vector2(px / w, 1f - py / h),
                Frames = frames
            };
            clips[key] = clip;
            return clip;
        }

        sealed class Clip
        {
            public float Fps;
            public Vector2 Size;
            public Vector2 PivotPx;
            public Vector2 Pivot;
            public Sprite[] Frames;
        }

        sealed class FallingItem
        {
            public int Kind;
            public Clip Clip;
            public Image View;
            public float X, Y, Elapsed;
            public int Dir;
        }
    }
}
