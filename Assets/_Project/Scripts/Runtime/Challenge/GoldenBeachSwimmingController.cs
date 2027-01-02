// === SECTION MAP ===
// 1. Constants, Layout & Animation Data Types
// 2. Lifecycle & Binding (Bind, OnMapChanged, RefreshIfSaveUpdated, OnDestroy)
// 3. Water Stage, Hit-Masks & Ambient + Player Swimmers
// 4. Swimming Loop, 6s EXP Tick, Floating NumberGreen & Draggable Countdown
// 5. Official 1:1 Modals (BathHouse, NoticeBoard, BuyDrinkConfirm, NoPetFollow, SumUp)
// 6. Mask Raycast Filter & Draggable Countdown Helper

using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed class GoldenBeachSwimmingController : MonoBehaviour
    {
        // === 1. Constants, Layout & Animation Data Types ===
        const string AssetFolder = "ui/minigames/swimmingpool";
        const string LayoutFileName = "swimmingpool-1to1-layout.json";
        const float StageW = 1920f;
        const float StageH = 1120f;

        static readonly (string name, int clothId, int unitId, int officialId)[] AmbientSwimmersConfig =
        {
            ("阿奇", SwimmingPoolService.ClothBoy, 1, 1),
            ("小蓝", SwimmingPoolService.ClothGirl, 4, 4),
            ("诺诺", SwimmingPoolService.ClothBoy, 495, 495),
            ("乐宝", SwimmingPoolService.ClothGirl, 511, 511),
        };

        static readonly string[] AmbientChatter =
        {
            "海风好舒服呀~",
            "带精灵游泳升级真快！",
            "双倍冷饮喝起来！",
            "黄金海岸永远是童年！",
            "游完 15 分钟刚好升级~",
            "大家一起来游泳呀！",
        };

        sealed class AnimFrame
        {
            public Sprite Sprite;
            public float Ox, Oy, W, H;
        }

        sealed class AnimClip
        {
            public float Fps = 12.5f;
            public AnimFrame[] Frames;
        }

        sealed class SwimmerActor
        {
            public RectTransform Root;
            public RectTransform FlipRoot;
            public Image W1Img, BodyImg, PetImg, W2Img, SelfArrowImg;
            public TMP_Text NameText;
            public GameObject SpeechBubble;
            public TMP_Text SpeechText;
            public bool IsPlayer;
            public int ClothId;
            public int PetUnitId;
            public PaperdollSkinMeta PetSkin;
            public Sprite FallbackPetSprite;
            public Vector2 StagePos;
            public Vector2 TargetPos;
            public bool Moving;
            public bool FacingRight;
            public float MoveTimer;
            public float SpeechTimer;
            public float SpeechVisibleTimer;
            public float AnimTime;
        }

        sealed class FloatingBubble
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public float Age;
            public float Duration;
            public Vector2 StartPos;
        }

        // Dependencies
        RectTransform stageRoot;
        PetAssetCache cache;
        PaperdollAssetStore paperdollStore;
        TMP_FontAsset font;
        MainHudController hud;
        GameFlowManager flow;
        OfficialClassicPopupController classicPopup;

        // Loaded layout & assets
        JObject layout;
        bool assetsLoaded;
        readonly Dictionary<string, AnimClip> anims = new();
        readonly Sprite[] bhDigits = new Sprite[10];
        readonly Sprite[] cdDigits = new Sprite[10];
        readonly Sprite[] greenDigits = new Sprite[10];
        Sprite greenPlus;
        Texture2D waterMaskTex, beachMaskTex;
        readonly List<UnityEngine.Object> ownedObjects = new();

        // Metrics from layout
        float waterMinY = 244f;
        float waterMaxY = 644f;
        float swimSpeed = 60f;
        Vector2 petOffset = new(120f, -6f);
        float selfSymbolOffsetY = -132f;
        Vector2 expBubbleOffset = new(110f, -110f);

        // Scene & runtime state
        bool onGoldenBeach;
        bool isSwimming;
        string activeModal; // "bath", "notice", "buydrink", "nopet", "sumup", or null
        string activeSwimPetInstanceId;
        int activeSwimStartUnitId;
        int[] activeSwimStartStats;
        long activeSessionExp;
        float tickAccumulator;
        float secAccumulator;
        int displayRemainingSeconds;
        bool pendingExitPrompt;

        // Scene UI roots
        RectTransform waterStageRoot;
        RectTransform swimmersContainer;
        RectTransform bubblesContainer;
        GameObject beachExitOverlay;
        RectTransform countdownRoot;
        readonly Image[] countdownDigitImgs = new Image[4];
        TMP_Text countdownDoubleTag;
        RectTransform modalRoot;
        RectTransform modalContent;

        // BathHouse dynamic refs (live-updated while open)
        Image bathCloth1Img, bathCloth2Img, bathPetIconImg;
        readonly Image[] bathDigitImgs = new Image[4];
        TMP_Text bathExpText, bathDrinkPriceText;

        // Active swimmers & floating bubbles
        readonly List<SwimmerActor> ambientSwimmers = new();
        SwimmerActor playerSwimmer;
        readonly List<FloatingBubble> floatingBubbles = new();
        readonly System.Random rng = new();

        public bool IsSwimming => isSwimming;
        public bool HasOpenModal => !string.IsNullOrEmpty(activeModal) || pendingExitPrompt;
        public bool IsOpen => HasOpenModal;

        public event Action OnStateChanged;

        PlayerSaveProfile Save => flow?.ActiveSave;

        // === 2. Lifecycle & Binding ===
        internal void Bind(
            RectTransform stage,
            PetAssetCache assetCache,
            PaperdollAssetStore dollStore,
            TMP_FontAsset cnFont,
            MainHudController mainHud,
            GameFlowManager gameFlow,
            OfficialClassicPopupController popup)
        {
            stageRoot = stage;
            cache = assetCache;
            paperdollStore = dollStore;
            font = cnFont;
            hud = mainHud;
            flow = gameFlow;
            classicPopup = popup;
        }

        internal void OnMapChanged(string mapId)
        {
            bool nowBeach = string.Equals(mapId, "goldenbeach", StringComparison.Ordinal);
            if (onGoldenBeach && !nowBeach)
            {
                // Leaving Golden Coast while swimming: restore land avatar & show SumUp if EXP was earned (SwimSumUpManager parity)
                if (isSwimming)
                {
                    string prevPetId = activeSwimPetInstanceId;
                    long prevExp = activeSessionExp;
                    int startUnit = activeSwimStartUnitId;
                    int[] startStats = activeSwimStartStats;
                    ExitPoolInternal(showSumUp: false);
                    CloseModal();
                    if (prevExp > 0)
                        ShowSumUpForPet(prevPetId, prevExp, startUnit, startStats);
                }
                else
                {
                    CloseModal();
                }
                SetWaterStageActive(false);
            }

            onGoldenBeach = nowBeach;
            if (nowBeach)
            {
                EnsureAssetsLoaded();
                EnsureWaterStageBuilt();
                SetWaterStageActive(true);
                EnsureAmbientSwimmers();
            }
        }

        internal void RefreshIfSaveUpdated()
        {
            if (Save == null) return;
            if (activeModal == "bath")
                RefreshBathHouseUi();

            if (!isSwimming) return;

            // Live swimsuit sync
            if (playerSwimmer != null && playerSwimmer.ClothId != Save.SwimmingPool.SelectedClothId)
                playerSwimmer.ClothId = Save.SwimmingPool.SelectedClothId;

            // Live follow-pet switch while swimming (SwimSumUpManager.onPetFollowUpdate parity)
            var currentFollow = SwimmingPoolService.GetActiveFollowPet(Save);
            string curId = currentFollow?.InstanceId ?? "";
            if (!string.Equals(curId, activeSwimPetInstanceId, StringComparison.Ordinal))
            {
                string prevId = activeSwimPetInstanceId;
                long prevExp = activeSessionExp;
                int startUnit = activeSwimStartUnitId;
                int[] startStats = activeSwimStartStats;

                if (currentFollow == null)
                {
                    ExitPoolInternal(showSumUp: false);
                    if (prevExp > 0)
                        ShowSumUpForPet(prevId, prevExp, startUnit, startStats);
                }
                else
                {
                    activeSwimPetInstanceId = currentFollow.InstanceId;
                    activeSwimStartUnitId = currentFollow.UnitId;
                    activeSwimStartStats = CaptureStats(currentFollow);
                    activeSessionExp = 0;
                    AssignSwimmerPetVisual(playerSwimmer, currentFollow.UnitId);
                    if (prevExp > 0)
                        ShowSumUpForPet(prevId, prevExp, startUnit, startStats);
                }
            }
        }

        public bool TryHandleEscape()
        {
            if (pendingExitPrompt) return false;
            if (!string.IsNullOrEmpty(activeModal))
            {
                CloseModal();
                return true;
            }
            if (isSwimming)
            {
                PromptExitPool();
                return true;
            }
            return false;
        }

        public void CloseAll()
        {
            CloseModal();
        }

        void OnDestroy()
        {
            if (isSwimming && hud != null)
                hud.SetPlayerVisible(true);
            for (int i = 0; i < ownedObjects.Count; i++)
                if (ownedObjects[i] != null) Destroy(ownedObjects[i]);
            ownedObjects.Clear();
            if (waterStageRoot != null) Destroy(waterStageRoot.gameObject);
            if (countdownRoot != null) Destroy(countdownRoot.gameObject);
            if (modalRoot != null) Destroy(modalRoot.gameObject);
        }

        // === 3. Assets, Water Stage & Swimmers ===
        void EnsureAssetsLoaded()
        {
            if (assetsLoaded) return;
            assetsLoaded = true;

            string cfgPath = Path.Combine(Application.dataPath, "_Project", "Configs", LayoutFileName);
            layout = JObject.Parse(File.ReadAllText(cfgPath));

            var metrics = layout["swimmerMetrics"];
            if (metrics != null)
            {
                waterMinY = (float?)metrics["waterMinY"] ?? 244f;
                waterMaxY = (float?)metrics["waterMaxY"] ?? 644f;
                swimSpeed = (float?)metrics["speedPxPerSec"] ?? 60f;
                var po = metrics["petOffset"] as JArray;
                if (po != null && po.Count >= 2) petOffset = new Vector2((float)po[0], (float)po[1]);
                selfSymbolOffsetY = (float?)metrics["selfSymbolOffsetY"] ?? -132f;
                var eo = metrics["expBubbleOffset"] as JArray;
                if (eo != null && eo.Count >= 2) expBubbleOffset = new Vector2((float)eo[0], (float)eo[1]);
            }

            for (int i = 0; i < 10; i++)
            {
                bhDigits[i] = LoadSprite($"bh_digit_{i}.png");
                cdDigits[i] = LoadSprite($"cd_digit_{i}.png");
                greenDigits[i] = LoadSprite($"num_{i}.png");
            }
            greenPlus = LoadSprite("num_plus.png");

            waterMaskTex = LoadReadableMask("water_mask.png");
            beachMaskTex = LoadReadableMask("beach_mask.png");

            var animObj = layout["animations"] as JObject;
            if (animObj != null)
            {
                foreach (var prop in animObj.Properties())
                    anims[prop.Name] = BuildAnimClip((JObject)prop.Value);
            }
        }

        Sprite LoadSprite(string file) => cache.LoadExternalSprite($"{AssetFolder}/{file}");

        Texture2D LoadReadableMask(string file)
        {
            string full = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), AssetFolder, file);
            if (!File.Exists(full)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(full), false);
            ownedObjects.Add(tex);
            return tex;
        }

        AnimClip BuildAnimClip(JObject meta)
        {
            string atlasFile = (string)meta["atlas"];
            var atlasSprite = LoadSprite(atlasFile);
            if (atlasSprite == null) return null;
            var tex = atlasSprite.texture;
            var framesArr = (JArray)meta["frames"];
            var frames = new AnimFrame[framesArr.Count];
            for (int i = 0; i < framesArr.Count; i++)
            {
                var f = framesArr[i];
                int x = (int)f["x"], y = (int)f["y"], w = (int)f["w"], h = (int)f["h"];
                Sprite sp = null;
                if (w > 0 && h > 0)
                {
                    var rect = new Rect(x, tex.height - y - h, w, h);
                    sp = Sprite.Create(tex, rect, new Vector2(0f, 1f), 100f, 0, SpriteMeshType.FullRect);
                    ownedObjects.Add(sp);
                }
                frames[i] = new AnimFrame
                {
                    Sprite = sp,
                    Ox = (float)f["ox"],
                    Oy = (float)f["oy"],
                    W = w,
                    H = h,
                };
            }
            return new AnimClip { Fps = (float?)meta["fps"] ?? 12.5f, Frames = frames };
        }

        void EnsureWaterStageBuilt()
        {
            if (waterStageRoot != null) return;
            waterStageRoot = Node(stageRoot, "GoldenBeachWaterLayer", 0, 0, StageW, StageH);
            // Place at bottom of FlashStage UI so WorldHoverSign, ControlBar, and all modals render cleanly above
            waterStageRoot.SetAsFirstSibling();

            // 1. Water hit area (pixel-accurate against water_mask.png)
            var waterHit = Node(waterStageRoot, "WaterHitOverlay", 0, 0, StageW, StageH);
            var waterImg = waterHit.gameObject.AddComponent<Image>();
            waterImg.color = Color.clear;
            waterHit.gameObject.AddComponent<AlphaMaskRaycastFilter>().Init(waterMaskTex);
            var waterClick = waterHit.gameObject.AddComponent<WaterClickHandler>();
            waterClick.OnStageClicked = OnWaterClicked;

            // 2. Beach exit overlay (only active while swimming; pixel-accurate against beach_mask.png)
            var beachHit = Node(waterStageRoot, "BeachExitOverlay", 0, 0, StageW, StageH);
            var beachImg = beachHit.gameObject.AddComponent<Image>();
            beachImg.color = Color.clear;
            beachHit.gameObject.AddComponent<AlphaMaskRaycastFilter>().Init(beachMaskTex);
            var beachBtn = beachHit.gameObject.AddComponent<Button>();
            beachBtn.transition = Selectable.Transition.None;
            beachBtn.onClick.AddListener(PromptExitPool);
            beachExitOverlay = beachHit.gameObject;
            beachExitOverlay.SetActive(false);

            // 3. Swimmers container + floating EXP bubble container
            swimmersContainer = Node(waterStageRoot, "Swimmers", 0, 0, StageW, StageH);
            bubblesContainer = Node(waterStageRoot, "ExpBubbles", 0, 0, StageW, StageH);

            // 4. Draggable Countdown widget (native 1x (415, 34) -> 2x (830, 68))
            var cdMeta = layout["assets"]["countdown_bg"];
            var cdRect = (JArray)cdMeta["rect"];
            countdownRoot = Node(stageRoot, "SwimCountDownWidget",
                (float)cdRect[0], (float)cdRect[1], (float)cdRect[2], (float)cdRect[3]);
            var cdBg = countdownRoot.gameObject.AddComponent<Image>();
            cdBg.sprite = LoadSprite((string)cdMeta["file"]);
            countdownRoot.gameObject.AddComponent<DraggableStageWidget>().Init(stageRoot, countdownRoot);

            float cdBaseX = (float)cdRect[0], cdBaseY = (float)cdRect[1];
            var cdSlots = (JArray)layout["rects"]["countdown_digits"];
            for (int i = 0; i < 4; i++)
            {
                var r = (JArray)cdSlots[i];
                var dNode = Node(countdownRoot, $"CdDigit{i}",
                    (float)r[0] - cdBaseX, (float)r[1] - cdBaseY, (float)r[2], (float)r[3]);
                var img = dNode.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                countdownDigitImgs[i] = img;
            }
            var tagNode = Node(countdownRoot, "DoubleTag", -30, (float)cdRect[3] + 4, (float)cdRect[2] + 60, 32);
            countdownDoubleTag = CreateText(tagNode, "双倍经验中", 20, new Color32(255, 232, 92, 255), TextAlignmentOptions.Center, true);
            countdownDoubleTag.gameObject.SetActive(false);
            countdownRoot.gameObject.SetActive(false);
        }

        void SetWaterStageActive(bool active)
        {
            if (waterStageRoot != null) waterStageRoot.gameObject.SetActive(active);
            if (!active && countdownRoot != null) countdownRoot.gameObject.SetActive(false);
        }

        void EnsureAmbientSwimmers()
        {
            if (ambientSwimmers.Count > 0) return;
            for (int i = 0; i < AmbientSwimmersConfig.Length; i++)
            {
                var cfg = AmbientSwimmersConfig[i];
                var actor = CreateSwimmerActor(isPlayer: false, cfg.name, cfg.clothId, cfg.unitId);
                actor.StagePos = SampleWaterPoint();
                actor.TargetPos = actor.StagePos;
                actor.MoveTimer = 1.5f + (float)rng.NextDouble() * 5.0f;
                actor.SpeechTimer = 6.0f + (float)rng.NextDouble() * 14.0f;
                actor.AnimTime = (float)rng.NextDouble() * 3.0f;
                ApplySwimmerTransform(actor);
                ambientSwimmers.Add(actor);
            }
        }

        SwimmerActor CreateSwimmerActor(bool isPlayer, string displayName, int clothId, int petUnitId)
        {
            var root = Node(swimmersContainer, isPlayer ? "PlayerSwimmer" : $"NpcSwimmer_{displayName}", 0, 0, 2, 2);
            root.pivot = new Vector2(0.5f, 0.5f);

            var flip = new GameObject("FlipRoot", typeof(RectTransform)).GetComponent<RectTransform>();
            flip.SetParent(root, false);
            flip.anchorMin = flip.anchorMax = flip.pivot = new Vector2(0.5f, 0.5f);
            flip.sizeDelta = Vector2.zero;

            static Image MakeLayer(RectTransform parent, string n)
            {
                var rt = new GameObject(n, typeof(RectTransform)).GetComponent<RectTransform>();
                rt.SetParent(parent, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0f, 1f);
                var img = rt.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                return img;
            }

            // Exact Flash Clothes1/Clothes2 depth order: w1(3) -> body(1, placed over w1 center) -> pc/pet(5) -> w2(7)
            var w1 = MakeLayer(flip, "W1");
            var body = MakeLayer(flip, "Body");
            var pet = MakeLayer(flip, "FollowPet");
            pet.rectTransform.pivot = new Vector2(0.5f, 0f); // bottom-center foot pivot for official follow pets
            pet.rectTransform.anchoredPosition = new Vector2(petOffset.x, -petOffset.y);
            var w2 = MakeLayer(flip, "W2");

            Image selfArrow = null;
            if (isPlayer)
            {
                selfArrow = MakeLayer(root, "SelfSymbol");
                selfArrow.rectTransform.anchoredPosition = new Vector2(0f, -selfSymbolOffsetY);
            }

            var nameRt = new GameObject("Name", typeof(RectTransform)).GetComponent<RectTransform>();
            nameRt.SetParent(root, false);
            nameRt.anchorMin = nameRt.anchorMax = new Vector2(0.5f, 0.5f);
            nameRt.pivot = new Vector2(0.5f, 1f);
            nameRt.anchoredPosition = new Vector2(0f, -14f);
            nameRt.sizeDelta = new Vector2(220f, 32f);
            var nameText = CreateText(nameRt, displayName, 22,
                isPlayer ? new Color32(255, 245, 140, 255) : Color.white,
                TextAlignmentOptions.Center, true);

            GameObject bubbleObj = null;
            TMP_Text speechText = null;
            if (!isPlayer)
            {
                var bRt = new GameObject("Bubble", typeof(RectTransform)).GetComponent<RectTransform>();
                bRt.SetParent(root, false);
                bRt.anchorMin = bRt.anchorMax = new Vector2(0.5f, 0.5f);
                bRt.pivot = new Vector2(0.5f, 0f);
                bRt.anchoredPosition = new Vector2(0f, 108f);
                bRt.sizeDelta = new Vector2(220f, 40f);
                var bBg = bRt.gameObject.AddComponent<Image>();
                bBg.color = new Color(1f, 1f, 1f, 0.90f);
                bBg.raycastTarget = false;
                var txtRt = new GameObject("Text", typeof(RectTransform)).GetComponent<RectTransform>();
                txtRt.SetParent(bRt, false);
                txtRt.anchorMin = Vector2.zero;
                txtRt.anchorMax = Vector2.one;
                txtRt.offsetMin = new Vector2(8, 2);
                txtRt.offsetMax = new Vector2(-8, -2);
                speechText = CreateText(txtRt, "", 18, new Color32(30, 50, 82, 255), TextAlignmentOptions.Center, false);
                bubbleObj = bRt.gameObject;
                bubbleObj.SetActive(false);
            }

            var actor = new SwimmerActor
            {
                Root = root,
                FlipRoot = flip,
                W1Img = w1,
                BodyImg = body,
                PetImg = pet,
                W2Img = w2,
                SelfArrowImg = selfArrow,
                NameText = nameText,
                SpeechBubble = bubbleObj,
                SpeechText = speechText,
                IsPlayer = isPlayer,
                ClothId = clothId,
                PetUnitId = petUnitId,
            };
            AssignSwimmerPetVisual(actor, petUnitId);
            return actor;
        }

        void AssignSwimmerPetVisual(SwimmerActor actor, int unitId)
        {
            if (actor == null) return;
            actor.PetUnitId = unitId;
            actor.PetSkin = null;
            actor.FallbackPetSprite = null;
            if (paperdollStore?.Catalog != null)
            {
                var def = paperdollStore.Catalog.FollowPets.Find(p => p.UnitId == unitId)
                    ?? paperdollStore.Catalog.FollowPets.Find(p => p.OfficialPetId == unitId);
                if (def != null)
                    actor.PetSkin = paperdollStore.Skin(def.SkinId);
            }
            if (actor.PetSkin == null)
                actor.FallbackPetSprite = cache?.GetPortrait(unitId) ?? cache?.GetAvatar(unitId);
        }

        Vector2 SampleWaterPoint()
        {
            // Official SwimAvatarHelper.getRandomPoint inside water_mask.png (264..921, 150..326 at 1x -> x2 at 2x)
            for (int tries = 0; tries < 40; tries++)
            {
                float sx = 540f + (float)rng.NextDouble() * (1820f - 540f);
                float sy = 310f + (float)rng.NextDouble() * (640f - 310f);
                if (IsInsideMask(waterMaskTex, sx, sy))
                    return new Vector2(sx, sy);
            }
            return new Vector2(1180f, 470f);
        }

        static bool IsInsideMask(Texture2D mask, float stageX, float stageY)
        {
            if (mask == null) return true;
            float u = Mathf.Clamp01(stageX / StageW);
            float v = Mathf.Clamp01(1f - stageY / StageH);
            int px = Mathf.Clamp(Mathf.RoundToInt(u * (mask.width - 1)), 0, mask.width - 1);
            int py = Mathf.Clamp(Mathf.RoundToInt(v * (mask.height - 1)), 0, mask.height - 1);
            return mask.GetPixel(px, py).a > 0.25f;
        }

        void OnWaterClicked(Vector2 stagePos)
        {
            if (!onGoldenBeach || HasOpenModal) return;
            if (!isSwimming)
            {
                OpenBathHouse();
                return;
            }
            if (playerSwimmer == null) return;
            if (!IsInsideMask(waterMaskTex, stagePos.x, stagePos.y)) return;
            playerSwimmer.TargetPos = stagePos;
            playerSwimmer.Moving = true;
            playerSwimmer.FacingRight = stagePos.x > playerSwimmer.StagePos.x;
        }

        // === 4. Swimming Loop, 6s EXP Tick & Countdown ===
        void Update()
        {
            if (!onGoldenBeach) return;
            float dt = Time.deltaTime;

            // Animate & roam ambient swimmers
            for (int i = 0; i < ambientSwimmers.Count; i++)
                UpdateSwimmerActor(ambientSwimmers[i], dt);

            // Animate & move player swimmer + run official 6s EXP tick & 1s countdown
            if (isSwimming && playerSwimmer != null)
            {
                UpdateSwimmerActor(playerSwimmer, dt);
                UpdateSwimmingClock(dt);
            }

            // Depth-sort all swimmers by StagePos.y (deeper/smaller y renders behind)
            SortSwimmersByDepth();

            // Update floating NumberGreen & level-up bubbles
            UpdateFloatingBubbles(dt);
        }

        void UpdateSwimmerActor(SwimmerActor a, float dt)
        {
            a.AnimTime += dt;

            if (!a.IsPlayer)
            {
                if (!a.Moving)
                {
                    a.MoveTimer -= dt;
                    if (a.MoveTimer <= 0f)
                    {
                        a.TargetPos = SampleWaterPoint();
                        a.Moving = true;
                        a.FacingRight = a.TargetPos.x > a.StagePos.x;
                    }
                }
                if (a.SpeechBubble != null)
                {
                    if (a.SpeechVisibleTimer > 0f)
                    {
                        a.SpeechVisibleTimer -= dt;
                        if (a.SpeechVisibleTimer <= 0f)
                            a.SpeechBubble.SetActive(false);
                    }
                    else
                    {
                        a.SpeechTimer -= dt;
                        if (a.SpeechTimer <= 0f)
                        {
                            a.SpeechText.text = AmbientChatter[rng.Next(AmbientChatter.Length)];
                            a.SpeechBubble.SetActive(true);
                            a.SpeechVisibleTimer = 3.8f;
                            a.SpeechTimer = 14f + (float)rng.NextDouble() * 18f;
                        }
                    }
                }
            }

            if (a.Moving)
            {
                Vector2 delta = a.TargetPos - a.StagePos;
                float dist = delta.magnitude;
                float step = swimSpeed * dt;
                if (dist <= step)
                {
                    a.StagePos = a.TargetPos;
                    a.Moving = false;
                    if (!a.IsPlayer)
                        a.MoveTimer = 2.0f + (float)rng.NextDouble() * 13.0f; // SwimAvatarHelper 2s..15s
                }
                else
                {
                    a.StagePos += delta / dist * step;
                }
            }

            ApplySwimmerTransform(a);
            ApplySwimmerFrames(a);
        }

        void ApplySwimmerTransform(SwimmerActor a)
        {
            // Exact SwimmingAvatar.as perspective scale: ((y - WATER_MIN_Y) / (WATER_MAX_Y - WATER_MIN_Y) + 1) / 2
            float t = Mathf.Clamp01((a.StagePos.y - waterMinY) / Mathf.Max(1f, waterMaxY - waterMinY));
            float sc = (t + 1f) * 0.5f;
            a.Root.anchoredPosition = new Vector2(a.StagePos.x, -a.StagePos.y);
            a.FlipRoot.localScale = new Vector3(a.FacingRight ? -sc : sc, sc, 1f);
            a.NameText.rectTransform.localScale = Vector3.one * sc;
            if (a.SelfArrowImg != null)
                a.SelfArrowImg.rectTransform.localScale = Vector3.one * sc;
            if (a.SpeechBubble != null)
                a.SpeechBubble.transform.localScale = Vector3.one * Mathf.Max(0.75f, sc);
        }

        void ApplySwimmerFrames(SwimmerActor a)
        {
            ApplyAnim(a.W1Img, anims.GetValueOrDefault("swim_w1"), a.AnimTime);
            string bodyKey = a.ClothId == SwimmingPoolService.ClothGirl ? "swim_girl" : "swim_boy";
            ApplyAnim(a.BodyImg, anims.GetValueOrDefault(bodyKey), a.AnimTime);
            ApplyAnim(a.W2Img, anims.GetValueOrDefault("swim_w2"), a.AnimTime);
            if (a.SelfArrowImg != null)
                ApplyAnim(a.SelfArrowImg, anims.GetValueOrDefault("self_symbol"), a.AnimTime, centerX: true);

            // Follow pet inside w2 water ripple
            if (a.PetSkin != null && paperdollStore != null)
            {
                int col = a.Moving ? ((int)(a.AnimTime * 8f) % 4) : (4 + ((int)(a.AnimTime * 3f) % 2));
                var sp = paperdollStore.Cell(a.PetSkin, a.PetSkin.Parts[0], 0, col, out var off);
                if (sp != null)
                {
                    a.PetImg.enabled = true;
                    a.PetImg.sprite = sp;
                    // Official 2x stage pixel scale: PPU 100 -> 1 world unit = 100 px; match WorldCompanionLayer 2x scale
                    float w = sp.rect.width * 1.45f;
                    float h = sp.rect.height * 1.45f;
                    a.PetImg.rectTransform.sizeDelta = new Vector2(w, h);
                    a.PetImg.rectTransform.anchoredPosition = new Vector2(petOffset.x + off.x * 145f, -petOffset.y + off.y * 145f - 8f);
                }
            }
            else if (a.FallbackPetSprite != null)
            {
                a.PetImg.enabled = true;
                a.PetImg.sprite = a.FallbackPetSprite;
                a.PetImg.preserveAspect = true;
                a.PetImg.rectTransform.sizeDelta = new Vector2(96f, 96f);
                a.PetImg.rectTransform.anchoredPosition = new Vector2(petOffset.x, -petOffset.y);
            }
            else
            {
                a.PetImg.enabled = false;
            }
        }

        static void ApplyAnim(Image img, AnimClip clip, float time, bool centerX = false)
        {
            if (img == null || clip == null || clip.Frames == null || clip.Frames.Length == 0) return;
            int idx = Mathf.FloorToInt(time * clip.Fps) % clip.Frames.Length;
            var f = clip.Frames[idx];
            if (f.Sprite == null) { img.enabled = false; return; }
            img.enabled = true;
            img.sprite = f.Sprite;
            img.rectTransform.sizeDelta = new Vector2(f.W, f.H);
            if (centerX)
                img.rectTransform.anchoredPosition = new Vector2(-f.W * 0.5f, 132f);
            else
                img.rectTransform.anchoredPosition = new Vector2(f.Ox, -f.Oy);
        }

        void SortSwimmersByDepth()
        {
            // Insertion-sort sibling order by StagePos.y (small y = far back = lower sibling index)
            var list = new List<SwimmerActor>(ambientSwimmers.Count + 1);
            list.AddRange(ambientSwimmers);
            if (playerSwimmer != null) list.Add(playerSwimmer);
            list.Sort((a, b) => a.StagePos.y.CompareTo(b.StagePos.y));
            for (int i = 0; i < list.Count; i++)
                list[i].Root.SetSiblingIndex(i);
        }

        void UpdateSwimmingClock(float dt)
        {
            secAccumulator += dt;
            if (secAccumulator >= 1f)
            {
                int secs = Mathf.FloorToInt(secAccumulator);
                secAccumulator -= secs;
                displayRemainingSeconds = Math.Max(0, displayRemainingSeconds - secs);
                UpdateCounterDigits(countdownDigitImgs, cdDigits, displayRemainingSeconds);
                if (activeModal == "bath")
                    UpdateCounterDigits(bathDigitImgs, bhDigits, displayRemainingSeconds);
            }

            tickAccumulator += dt;
            if (tickAccumulator < SwimmingPoolService.TickIntervalSeconds) return;
            tickAccumulator -= SwimmingPoolService.TickIntervalSeconds;

            if (!SwimmingPoolService.ApplySwimTick(Save, flow.ProgressionConfig, flow.FullUnitCatalog, flow.Cultivation, out var tick))
            {
                ExitPoolInternal(showSumUp: true);
                return;
            }

            displayRemainingSeconds = tick.RemainingSecondsAfter;
            UpdateCounterDigits(countdownDigitImgs, cdDigits, displayRemainingSeconds);
            activeSessionExp += tick.ExpGained;
            flow.SaveActive();

            if (tick.ExpGained > 0)
                SpawnNumberGreenBubble(tick.ExpGained, tick.LeveledUp ? tick.LevelAfter : 0);

            if (tick.RoundFinished)
            {
                ExitPoolInternal(showSumUp: true, roundFinishedToast: true);
            }
        }

        void SpawnNumberGreenBubble(long expGain, int newLevel)
        {
            if (playerSwimmer == null || bubblesContainer == null) return;
            float t = Mathf.Clamp01((playerSwimmer.StagePos.y - waterMinY) / Mathf.Max(1f, waterMaxY - waterMinY));
            float sc = (t + 1f) * 0.5f;
            float side = playerSwimmer.FacingRight ? -1f : 1f;
            Vector2 start = new Vector2(
                playerSwimmer.StagePos.x + expBubbleOffset.x * side * sc,
                playerSwimmer.StagePos.y + expBubbleOffset.y * sc);

            var rt = Node(bubblesContainer, "ExpFloat", start.x, start.y, 10, 10);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var cg = rt.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;

            string numStr = expGain.ToString();
            var sprites = new List<Sprite>(numStr.Length + 1);
            if (greenPlus != null) sprites.Add(greenPlus);
            for (int i = 0; i < numStr.Length; i++)
            {
                int d = numStr[i] - '0';
                if (d >= 0 && d <= 9 && greenDigits[d] != null)
                    sprites.Add(greenDigits[d]);
            }
            float totalW = 0f;
            for (int i = 0; i < sprites.Count; i++) totalW += sprites[i].rect.width + 4f;
            float cx = -totalW * 0.5f;
            for (int i = 0; i < sprites.Count; i++)
            {
                var sp = sprites[i];
                var dRt = new GameObject($"D{i}", typeof(RectTransform)).GetComponent<RectTransform>();
                dRt.SetParent(rt, false);
                dRt.anchorMin = dRt.anchorMax = new Vector2(0.5f, 0.5f);
                dRt.pivot = new Vector2(0f, 0.5f);
                dRt.anchoredPosition = new Vector2(cx, 0f);
                dRt.sizeDelta = new Vector2(sp.rect.width, sp.rect.height);
                var img = dRt.gameObject.AddComponent<Image>();
                img.sprite = sp;
                img.raycastTarget = false;
                cx += sp.rect.width + 4f;
            }

            if (newLevel > 0)
            {
                var lvRt = new GameObject("LvUp", typeof(RectTransform)).GetComponent<RectTransform>();
                lvRt.SetParent(rt, false);
                lvRt.anchorMin = lvRt.anchorMax = new Vector2(0.5f, 0.5f);
                lvRt.pivot = new Vector2(0.5f, 0f);
                lvRt.anchoredPosition = new Vector2(0f, 34f);
                lvRt.sizeDelta = new Vector2(220f, 36f);
                CreateText(lvRt, $"升级 Lv.{newLevel}!", 26, new Color32(255, 232, 86, 255), TextAlignmentOptions.Center, true);
            }

            floatingBubbles.Add(new FloatingBubble
            {
                Root = rt,
                Group = cg,
                Age = 0f,
                Duration = 2.0f,
                StartPos = start,
            });
        }

        void UpdateFloatingBubbles(float dt)
        {
            for (int i = floatingBubbles.Count - 1; i >= 0; i--)
            {
                var b = floatingBubbles[i];
                b.Age += dt;
                if (b.Age >= b.Duration)
                {
                    if (b.Root != null) Destroy(b.Root.gameObject);
                    floatingBubbles.RemoveAt(i);
                    continue;
                }
                // Exact SwimmingAvatar.showBubble: float up 40px in 1s, then up 10px & fade to 0.1 in next 1s
                float yOff = b.Age < 1f ? Mathf.Lerp(0f, 40f, b.Age) : Mathf.Lerp(40f, 50f, b.Age - 1f);
                b.Root.anchoredPosition = new Vector2(b.StartPos.x, -(b.StartPos.y - yOff));
                b.Group.alpha = b.Age < 1f ? 1f : Mathf.Lerp(1f, 0.08f, b.Age - 1f);
            }
        }

        void EnterPool()
        {
            if (Save == null) return;
            if (!SwimmingPoolService.TryStartSwimming(Save, out var followPet, out string reason))
            {
                if (reason == "NO_FOLLOW_PET") OpenNoPetFollow();
                return;
            }
            CloseModal();
            if (isSwimming) return;

            isSwimming = true;
            activeSwimPetInstanceId = followPet.InstanceId;
            activeSwimStartUnitId = followPet.UnitId;
            activeSwimStartStats = CaptureStats(followPet);
            activeSessionExp = 0;
            tickAccumulator = 0f;
            secAccumulator = 0f;
            displayRemainingSeconds = Save.SwimmingPool.RemainingSeconds;

            hud?.SetPlayerVisible(false);
            if (beachExitOverlay != null) beachExitOverlay.SetActive(true);

            playerSwimmer = CreateSwimmerActor(
                isPlayer: true,
                string.IsNullOrWhiteSpace(Save.PlayerName) ? "小奥奇" : Save.PlayerName,
                Save.SwimmingPool.SelectedClothId,
                followPet.UnitId);
            playerSwimmer.StagePos = SampleWaterPoint();
            playerSwimmer.TargetPos = playerSwimmer.StagePos;
            ApplySwimmerTransform(playerSwimmer);
            ApplySwimmerFrames(playerSwimmer);

            if (countdownRoot != null)
            {
                countdownRoot.gameObject.SetActive(true);
                countdownRoot.SetAsLastSibling();
                UpdateCounterDigits(countdownDigitImgs, cdDigits, displayRemainingSeconds);
                if (countdownDoubleTag != null)
                    countdownDoubleTag.gameObject.SetActive(Save.SwimmingPool.DoubleExpActive);
            }

            hud?.RefreshMovementLock();
            OnStateChanged?.Invoke();
        }

        void PromptExitPool()
        {
            if (!isSwimming || pendingExitPrompt) return;
            pendingExitPrompt = true;
            hud?.RefreshMovementLock();
            classicPopup.ShowConfirm(
                "你确定要离开游泳区吗？",
                onConfirm: () =>
                {
                    pendingExitPrompt = false;
                    ExitPoolInternal(showSumUp: true);
                },
                onCancel: () =>
                {
                    pendingExitPrompt = false;
                    hud?.RefreshMovementLock();
                });
        }

        void ExitPoolInternal(bool showSumUp, bool roundFinishedToast = false)
        {
            if (!isSwimming) return;
            string petId = activeSwimPetInstanceId;
            long gained = activeSessionExp;
            int startUnit = activeSwimStartUnitId;
            int[] startStats = activeSwimStartStats;

            // Persist any remaining partial seconds down to nearest second when exiting early
            if (Save != null && displayRemainingSeconds > 0 && displayRemainingSeconds < Save.SwimmingPool.RemainingSeconds)
            {
                Save.SwimmingPool.RemainingSeconds = displayRemainingSeconds;
                flow.SaveActive();
            }

            isSwimming = false;
            activeSwimPetInstanceId = null;
            activeSessionExp = 0;
            activeSwimStartUnitId = 0;
            activeSwimStartStats = null;

            if (playerSwimmer != null)
            {
                if (playerSwimmer.Root != null) Destroy(playerSwimmer.Root.gameObject);
                playerSwimmer = null;
            }
            if (beachExitOverlay != null) beachExitOverlay.SetActive(false);
            if (countdownRoot != null) countdownRoot.gameObject.SetActive(false);
            hud?.SetPlayerVisible(true);
            hud?.RefreshMovementLock();
            OnStateChanged?.Invoke();

            if (showSumUp)
            {
                if (gained > 0 || roundFinishedToast)
                    ShowSumUpForPet(petId, gained, startUnit, startStats, roundFinishedToast);
            }
        }

        int[] CaptureStats(OwnedPetInstance pet)
        {
            if (pet == null || flow?.CultivationV1 == null || Save == null) return null;
            try
            {
                return PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, pet.InstanceId).Final;
            }
            catch { return null; }
        }

        // === 5. Official 1:1 Modals ===
        public void OpenBathHouse()
        {
            if (Save == null) return;
            EnsureAssetsLoaded();
            SwimmingPoolService.EnsureRoundReady(Save);
            OpenModalBase("bath");

            PlaceAsset(modalContent, "bath_bg");
            PlaceButton(modalContent, "bath_btn_close", CloseModal);
            PlaceButton(modalContent, "bath_btn_exit", CloseModal);
            PlaceButton(modalContent, "bath_btn_enter", OnBathEnterClicked);
            PlaceButton(modalContent, "bath_btn_package", () =>
            {
                CloseModal();
                hud?.OpenPetBag();
            });
            PlaceButton(modalContent, "bath_btn_drink", OnBathDrinkClicked);

            bathCloth1Img = PlaceButton(modalContent, "bath_cloth1_off", () => OnSelectCloth(SwimmingPoolService.ClothBoy));
            bathCloth2Img = PlaceButton(modalContent, "bath_cloth2_off", () => OnSelectCloth(SwimmingPoolService.ClothGirl));
            PlaceAsset(modalContent, "bath_ct_colon");

            var ctSlots = (JArray)layout["rects"]["bath_counter_digits"];
            for (int i = 0; i < 4; i++)
            {
                var r = (JArray)ctSlots[i];
                var dNode = Node(modalContent, $"BathDigit{i}", (float)r[0], (float)r[1], (float)r[2], (float)r[3]);
                var img = dNode.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                bathDigitImgs[i] = img;
            }

            var petNode = RectNode(modalContent, "BathPetIcon", layout["rects"]["bath_pet_icon"]);
            bathPetIconImg = petNode.gameObject.AddComponent<Image>();
            bathPetIconImg.preserveAspect = true;
            bathPetIconImg.raycastTarget = false;

            var expNode = RectNode(modalContent, "BathExpText", layout["rects"]["bath_exp_text"]);
            expNode.sizeDelta = new Vector2(Mathf.Max(expNode.sizeDelta.x, 180f), Mathf.Max(expNode.sizeDelta.y, 40f));
            bathExpText = CreateText(expNode, "0", 26, new Color32(255, 255, 110, 255), TextAlignmentOptions.Left, true);

            var priceNode = RectNode(modalContent, "BathDrinkPrice", layout["rects"]["bath_drink_price"]);
            bathDrinkPriceText = CreateText(priceNode, "", 24, new Color32(255, 238, 120, 255), TextAlignmentOptions.Center, true);

            RefreshBathHouseUi();
        }

        void RefreshBathHouseUi()
        {
            if (Save == null || activeModal != "bath") return;
            SwimmingPoolService.EnsureRoundReady(Save);
            var pool = Save.SwimmingPool;
            int rem = isSwimming ? displayRemainingSeconds : pool.RemainingSeconds;

            if (bathCloth1Img != null)
                bathCloth1Img.sprite = LoadSprite(pool.SelectedClothId == SwimmingPoolService.ClothBoy ? "bath_cloth1_on.png" : "bath_cloth1_off.png");
            if (bathCloth2Img != null)
                bathCloth2Img.sprite = LoadSprite(pool.SelectedClothId == SwimmingPoolService.ClothGirl ? "bath_cloth2_on.png" : "bath_cloth2_off.png");

            UpdateCounterDigits(bathDigitImgs, bhDigits, rem);

            var follow = SwimmingPoolService.GetActiveFollowPet(Save);
            if (bathPetIconImg != null)
            {
                if (follow != null)
                {
                    bathPetIconImg.enabled = true;
                    bathPetIconImg.sprite = cache.GetAvatar(follow.UnitId);
                }
                else
                {
                    bathPetIconImg.enabled = false;
                }
            }

            if (bathExpText != null)
            {
                long est = SwimmingPoolService.EstimateRemainingExp(follow, rem, pool.DoubleExpActive, flow.ProgressionConfig.MaxLevel);
                bathExpText.text = est.ToString();
            }

            if (bathDrinkPriceText != null)
            {
                bathDrinkPriceText.text = pool.DoubleExpActive ? "本轮双倍已生效" : $"{SwimmingPoolService.DoubleDrinkCostGold} 金币";
                bathDrinkPriceText.color = pool.DoubleExpActive ? new Color32(120, 255, 140, 255) : new Color32(255, 238, 120, 255);
            }
        }

        void OnSelectCloth(int clothId)
        {
            if (Save == null) return;
            if (SwimmingPoolService.TrySelectCloth(Save, clothId))
            {
                flow.SaveActive();
                if (isSwimming && playerSwimmer != null)
                    playerSwimmer.ClothId = clothId;
                RefreshBathHouseUi();
            }
        }

        void OnBathEnterClicked()
        {
            if (isSwimming)
            {
                CloseModal();
                return;
            }
            EnterPool();
        }

        void OnBathDrinkClicked()
        {
            if (Save == null) return;
            SwimmingPoolService.EnsureRoundReady(Save);
            if (Save.SwimmingPool.DoubleExpActive)
            {
                classicPopup.ShowConfirm("本轮已经购买过双倍经验饮料啦！快去畅游大海吧！", singleButton: true);
                return;
            }
            OpenBuyDrinkConfirm();
        }

        public void OpenNoticeBoard()
        {
            EnsureAssetsLoaded();
            OpenModalBase("notice");
            PlaceAsset(modalContent, "notice_bg");
            PlaceButton(modalContent, "notice_btn_close", CloseModal);
            PlaceButton(modalContent, "notice_btn_bath", OpenBathHouse);
        }

        void OpenBuyDrinkConfirm()
        {
            EnsureAssetsLoaded();
            OpenModalBase("buydrink");
            PlaceAsset(modalContent, "buydrink_bg");
            PlaceButton(modalContent, "buydrink_btn_close", OpenBathHouse);
            PlaceButton(modalContent, "buydrink_btn_cancel", OpenBathHouse);
            PlaceButton(modalContent, "buydrink_btn_ok", () =>
            {
                if (SwimmingPoolService.TryBuyDoubleDrink(Save, out string msg))
                {
                    flow.SaveActive();
                    if (isSwimming && countdownDoubleTag != null)
                        countdownDoubleTag.gameObject.SetActive(true);
                    CloseModal();
                    classicPopup.ShowConfirm(msg, () => { if (!isSwimming) OpenBathHouse(); }, singleButton: true);
                }
                else
                {
                    CloseModal();
                    classicPopup.ShowConfirm(msg, OpenBathHouse, singleButton: true);
                }
            });

            var txtNode = RectNode(modalContent, "BuyDrinkText", layout["rects"]["buydrink_text"]);
            string body = $"你现在拥有 <color=#C85000>{Save.Gold}</color> 金币\n确定花费 <color=#C85000>{SwimmingPoolService.DoubleDrinkCostGold}</color> 金币购买本轮双倍经验饮料么？";
            var txt = CreateText(txtNode, body, 26, new Color32(28, 44, 78, 255), TextAlignmentOptions.Center, false);
            txt.enableWordWrapping = true;
        }

        void OpenNoPetFollow()
        {
            EnsureAssetsLoaded();
            OpenModalBase("nopet");
            PlaceAsset(modalContent, "nopet_bg");
            PlaceButton(modalContent, "nopet_btn_close", CloseModal);
            PlaceButton(modalContent, "nopet_btn_set", () =>
            {
                CloseModal();
                hud?.OpenPetBag();
            });
        }

        void ShowSumUpForPet(string petInstanceId, long sessionExp, int startUnitId, int[] startStats, bool roundFinished = false)
        {
            if (Save == null) return;
            var pet = Save.FindPet(petInstanceId);
            if (pet == null) return;
            var info = SwimmingPoolService.BuildSumUpInfo(pet, sessionExp, flow.ProgressionConfig, flow.FullUnitCatalog);
            if (info == null) return;

            bool evolved = startUnitId > 0 && pet.UnitId != startUnitId;
            int evolvedUnitId = pet.UnitId;
            int finalLevel = pet.Level;
            int[] afterStats = evolved ? CaptureStats(pet) : null;

            Action onDone = () =>
            {
                CloseModal();
                if (evolved && startStats != null && afterStats != null && classicPopup != null)
                {
                    classicPopup.ShowPetEvolution(startUnitId, evolvedUnitId, finalLevel, startStats, afterStats);
                }
            };

            EnsureAssetsLoaded();
            OpenModalBase("sumup");
            PlaceAsset(modalContent, "sumup_bg");
            PlaceButton(modalContent, "sumup_btn_close", onDone);
            PlaceButton(modalContent, "sumup_btn_ok", onDone);

            var fill = PlaceAsset(modalContent, "sumup_exp_fill");
            if (fill != null)
            {
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                fill.fillAmount = Mathf.Clamp01(info.ExpFillRatio);
            }

            // Pet LARGE portrait inside left magic circle (vc)
            var vc = RectNode(modalContent, "SumUpPet", layout["rects"]["sumup_pet_vc"]);
            var petImg = vc.gameObject.AddComponent<Image>();
            petImg.sprite = cache.GetPortrait(info.UnitId) ?? cache.GetAvatar(info.UnitId);
            petImg.preserveAspect = true;
            petImg.raycastTarget = false;

            static RectTransform Expand(RectTransform rt, float minW, float minH)
            {
                rt.sizeDelta = new Vector2(Mathf.Max(rt.sizeDelta.x, minW), Mathf.Max(rt.sizeDelta.y, minH));
                return rt;
            }

            CreateText(Expand(RectNode(modalContent, "PetName", layout["rects"]["sumup_petname"]), 180, 38),
                info.PetName, 24, new Color32(25, 38, 86, 255), TextAlignmentOptions.Center, false);
            CreateText(Expand(RectNode(modalContent, "Lv", layout["rects"]["sumup_lv"]), 120, 38),
                $"lv {info.Level}", 24, new Color32(255, 255, 255, 255), TextAlignmentOptions.Center, true);
            CreateText(Expand(RectNode(modalContent, "Exp", layout["rects"]["sumup_exp"]), 220, 32),
                info.AtMaxLevel ? "MAX" : $"{info.CurLevelExp}/{info.LevelSpanExp}", 20, Color.white, TextAlignmentOptions.Center, true);
            CreateText(Expand(RectNode(modalContent, "GainExp", layout["rects"]["sumup_gainexp"]), 160, 38),
                info.SessionExpGained.ToString(), 24, new Color32(220, 36, 36, 255), TextAlignmentOptions.Left, false);
            CreateText(Expand(RectNode(modalContent, "NextExp", layout["rects"]["sumup_nextexp"]), 140, 38),
                info.NextLevelNeed.ToString(), 24, new Color32(220, 36, 36, 255), TextAlignmentOptions.Center, false);

            if (roundFinished)
            {
                var sub = Node(modalContent, "RoundDoneHint", 540, 860, 840, 40);
                CreateText(sub, "本轮 15 分钟游泳已完成！随时可再次进入更衣室畅游新一轮~", 24,
                    new Color32(255, 236, 130, 255), TextAlignmentOptions.Center, true);
            }
        }

        void OpenModalBase(string modalId)
        {
            CloseModal();
            activeModal = modalId;
            if (modalRoot == null)
            {
                modalRoot = Node(stageRoot, "GoldenBeachSwimModalRoot", 0, 0, StageW, StageH);
                var scrim = modalRoot.gameObject.AddComponent<Image>();
                scrim.color = new Color(0f, 0f, 0f, 0.45f);
            }
            modalRoot.gameObject.SetActive(true);
            modalRoot.SetAsLastSibling();
            modalContent = Node(modalRoot, "Content", 0, 0, StageW, StageH);
            hud?.RefreshMovementLock();
            OnStateChanged?.Invoke();
        }

        public void CloseModal()
        {
            activeModal = null;
            bathCloth1Img = bathCloth2Img = bathPetIconImg = null;
            bathExpText = bathDrinkPriceText = null;
            if (modalContent != null)
            {
                Destroy(modalContent.gameObject);
                modalContent = null;
            }
            if (modalRoot != null) modalRoot.gameObject.SetActive(false);
            hud?.RefreshMovementLock();
            OnStateChanged?.Invoke();
        }

        Image PlaceAsset(RectTransform parent, string key)
        {
            var meta = layout["assets"]?[key];
            if (meta == null) return null;
            var r = (JArray)meta["rect"];
            var node = Node(parent, key, (float)r[0], (float)r[1], (float)r[2], (float)r[3]);
            var img = node.gameObject.AddComponent<Image>();
            img.sprite = LoadSprite((string)meta["file"]);
            img.raycastTarget = false;
            return img;
        }

        Image PlaceButton(RectTransform parent, string key, Action onClick)
        {
            var img = PlaceAsset(parent, key);
            if (img == null) return null;
            img.raycastTarget = true;
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());
            return img;
        }

        static RectTransform RectNode(RectTransform parent, string name, JToken arrToken)
        {
            var r = (JArray)arrToken;
            return Node(parent, name, (float)r[0], (float)r[1], (float)r[2], (float)r[3]);
        }

        TMP_Text CreateText(RectTransform parent, string text, float size, Color color, TextAlignmentOptions align, bool outline)
        {
            var tmp = parent.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.enableWordWrapping = false;
            if (outline)
            {
                tmp.fontStyle = FontStyles.Bold;
                tmp.outlineWidth = 0.24f;
                tmp.outlineColor = new Color32(14, 28, 56, 255);
            }
            return tmp;
        }

        static void UpdateCounterDigits(Image[] slots, Sprite[] digits, int totalSeconds)
        {
            if (slots == null || digits == null || slots.Length < 4) return;
            int clamped = Math.Max(0, Math.Min(5999, totalSeconds));
            int min = clamped / 60;
            int sec = clamped % 60;
            int[] vals = { (min / 10) % 10, min % 10, (sec / 10) % 10, sec % 10 };
            for (int i = 0; i < 4; i++)
            {
                if (slots[i] == null) continue;
                var sp = digits[vals[i]];
                slots[i].sprite = sp;
                slots[i].enabled = sp != null;
            }
        }

        // === 6. Helper Components ===
        sealed class AlphaMaskRaycastFilter : MonoBehaviour, ICanvasRaycastFilter
        {
            Texture2D mask;
            RectTransform rt;

            public void Init(Texture2D maskTex)
            {
                mask = maskTex;
                rt = (RectTransform)transform;
            }

            public bool IsRaycastLocationValid(Vector2 sp, Camera eventCamera)
            {
                if (mask == null || rt == null) return false;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, sp, eventCamera, out var local))
                    return false;
                var rect = rt.rect;
                float u = (local.x - rect.x) / Mathf.Max(1f, rect.width);
                float v = (local.y - rect.y) / Mathf.Max(1f, rect.height);
                if (u < 0f || u > 1f || v < 0f || v > 1f) return false;
                int px = Mathf.Clamp(Mathf.RoundToInt(u * (mask.width - 1)), 0, mask.width - 1);
                int py = Mathf.Clamp(Mathf.RoundToInt(v * (mask.height - 1)), 0, mask.height - 1);
                return mask.GetPixel(px, py).a > 0.25f;
            }
        }

        sealed class WaterClickHandler : MonoBehaviour, IPointerClickHandler
        {
            public Action<Vector2> OnStageClicked;

            public void OnPointerClick(PointerEventData eventData)
            {
                var rt = (RectTransform)transform;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out var local))
                    return;
                // rt is 1920x1120 top-left pivoted: local.x in [0..1920], local.y in [-1120..0]
                OnStageClicked?.Invoke(new Vector2(local.x, -local.y));
            }
        }

        sealed class DraggableStageWidget : MonoBehaviour, IBeginDragHandler, IDragHandler
        {
            RectTransform stage, target;
            Vector2 dragOffset;

            public void Init(RectTransform stageRt, RectTransform targetRt)
            {
                stage = stageRt;
                target = targetRt;
            }

            public void OnBeginDrag(PointerEventData eventData)
            {
                if (stage == null || target == null) return;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, eventData.position, eventData.pressEventCamera, out var p))
                    dragOffset = target.anchoredPosition - p;
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (stage == null || target == null) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, eventData.position, eventData.pressEventCamera, out var p))
                    return;
                Vector2 next = p + dragOffset;
                float w = target.sizeDelta.x, h = target.sizeDelta.y;
                next.x = Mathf.Clamp(next.x, 12f, StageW - w - 12f);
                next.y = Mathf.Clamp(next.y, -(StageH - h - 140f), -12f);
                target.anchoredPosition = next;
            }
        }
    }
}
