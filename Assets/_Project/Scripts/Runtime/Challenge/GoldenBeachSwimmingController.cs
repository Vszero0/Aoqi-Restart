// === SECTION MAP ===
// 1. Constants, Layout & Animation Data Types
// 2. Lifecycle & Binding (Bind, OnMapChanged, RefreshIfSaveUpdated, OnDestroy)
// 3. Water Stage, Foreground Occlusion, Hit-Masks & Ambient + Player Swimmers
// 4. Swimming Loop, 6s EXP Tick, Floating NumberGreen & Proportional Counters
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

        // Exact Unity UI Y-up waterlines measured from Clothes1/Clothes2 (Sprite 39/34) & swim_w2 (Sprite 31)
        const float SwimmerHairTopY = 205f;
        const float PetWaterCenterX = 121.5f;
        const float PetWaterlineY = 36f;
        const float PetFootSubmergeDepth = 24f;
        const float MaxPetDisplayHeight = 116f;

        static readonly (string name, int clothId, int unitId, float minX, float maxX)[] AmbientSwimmersConfig =
        {
            ("晴风", SwimmingPoolService.ClothGirl, ClassicStarterIds.XiaoBao, 580f, 880f),
            ("星语", SwimmingPoolService.ClothBoy, ClassicStarterIds.XiaoKu, 940f, 1240f),
            ("汽水糖", SwimmingPoolService.ClothGirl, ClassicStarterIds.XiaoLan, 1300f, 1580f),
        };

        static readonly string[] AmbientChatter =
        {
            "海风好舒服呀~",
            "带精灵游泳升级真快！",
            "双倍冷饮喝起来！",
            "黄金海岸永远是童年！",
            "游完 15 分钟刚好升级~",
            "水里好凉快呀！",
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
            public Image BodyImg, W1Img, PetLowerImg, PetUpperImg, W2Img, SelfArrowImg;
            public TMP_Text NameText;
            public RectTransform BubbleRt;
            public CanvasGroup BubbleGroup;
            public TextMeshProUGUI SpeechText;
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
            public float SpeechVisibleTimer;
            public float SpeechAge;
            public float AnimTime;
            public float BobPhase;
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
        Sprite goldCoinSprite;
        Sprite foregroundSprite;
        Texture2D waterMaskTex, beachMaskTex;
        readonly List<UnityEngine.Object> ownedObjects = new();

        // Metrics from layout
        float waterMinY = 244f;
        float waterMaxY = 644f;
        float swimSpeed = 60f;
        Vector2 expBubbleOffset = new(110f, -135f);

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
        float nextAmbientChatterIn = 5.5f;

        // Scene UI roots
        RectTransform waterStageRoot;
        RectTransform swimmersContainer;
        RectTransform bubblesContainer;
        GameObject beachExitOverlay;
        RectTransform countdownRoot;
        readonly Image[] countdownDigitImgs = new Image[4];
        Vector2 countdownColonCenter;
        float countdownColonHalfW = 7f;
        TMP_Text countdownDoubleTag;
        RectTransform modalRoot;
        RectTransform modalContent;

        // BathHouse dynamic refs (live-updated while open)
        Image bathCloth1Img, bathCloth2Img, bathPetIconImg, bathDrinkCoinImg;
        readonly Image[] bathDigitImgs = new Image[4];
        Vector2 bathColonCenter = new(1218.5f, 376f);
        float bathColonHalfW = 9f;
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

            if (playerSwimmer != null && playerSwimmer.ClothId != Save.SwimmingPool.SelectedClothId)
                playerSwimmer.ClothId = Save.SwimmingPool.SelectedClothId;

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

        public void CloseAll() => CloseModal();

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

        // === 3. Assets, Water Stage, Foreground Occlusion & Swimmers ===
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
            }

            for (int i = 0; i < 10; i++)
            {
                bhDigits[i] = LoadSprite($"bh_digit_{i}.png");
                cdDigits[i] = LoadSprite($"cd_digit_{i}.png");
                greenDigits[i] = LoadSprite($"num_{i}.png");
            }
            greenPlus = LoadSprite("num_plus.png");
            goldCoinSprite = cache.LoadExternalSprite("ui/currency/icon_gold.png");
            foregroundSprite = cache.LoadExternalSprite("maps/fx/goldenbeach/foreground.png");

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
            waterStageRoot.SetAsFirstSibling();

            // 1. Water hit area (pixel-accurate against water_mask.png)
            var waterHit = Node(waterStageRoot, "WaterHitOverlay", 0, 0, StageW, StageH);
            var waterImg = waterHit.gameObject.AddComponent<Image>();
            waterImg.color = Color.clear;
            waterHit.gameObject.AddComponent<AlphaMaskRaycastFilter>().Init(waterMaskTex);
            var waterClick = waterHit.gameObject.AddComponent<WaterClickHandler>();
            waterClick.OnStageClicked = OnWaterClicked;

            // 2. Beach exit overlay (only active while swimming)
            var beachHit = Node(waterStageRoot, "BeachExitOverlay", 0, 0, StageW, StageH);
            var beachImg = beachHit.gameObject.AddComponent<Image>();
            beachImg.color = Color.clear;
            beachHit.gameObject.AddComponent<AlphaMaskRaycastFilter>().Init(beachMaskTex);
            var beachBtn = beachHit.gameObject.AddComponent<Button>();
            beachBtn.transition = Selectable.Transition.None;
            beachBtn.onClick.AddListener(PromptExitPool);
            beachExitOverlay = beachHit.gameObject;
            beachExitOverlay.SetActive(false);

            // 3. Swimmers container
            swimmersContainer = Node(waterStageRoot, "Swimmers", 0, 0, StageW, StageH);

            // 4. Foreground umbrella/lounge-chair occlusion ABOVE swimmers so swimmers never walk over the umbrella!
            if (foregroundSprite != null)
            {
                var fgNode = Node(waterStageRoot, "ForegroundOcclusion", 0, 0, StageW, StageH);
                var fgImg = fgNode.gameObject.AddComponent<Image>();
                fgImg.sprite = foregroundSprite;
                fgImg.raycastTarget = false;
            }

            // 5. Floating EXP bubbles ABOVE foreground
            bubblesContainer = Node(waterStageRoot, "ExpBubbles", 0, 0, StageW, StageH);

            // 6. Draggable Countdown widget (native 2x (825, 63))
            var cdMeta = layout["assets"]["countdown_bg"];
            var cdRect = (JArray)cdMeta["rect"];
            float cdBaseX = (float)cdRect[0], cdBaseY = (float)cdRect[1];
            countdownRoot = Node(stageRoot, "SwimCountDownWidget",
                cdBaseX, cdBaseY, (float)cdRect[2], (float)cdRect[3]);
            var cdBg = countdownRoot.gameObject.AddComponent<Image>();
            cdBg.sprite = LoadSprite((string)cdMeta["file"]);
            countdownRoot.gameObject.AddComponent<DraggableStageWidget>().Init(stageRoot, countdownRoot);

            // Compute colon center directly from native countdown_digits min0/sec1 slots
            var cdSlots = (JArray)layout["rects"]["countdown_digits"];
            float min0Right = (float)cdSlots[1][0] + (float)cdSlots[1][2] - cdBaseX;
            float sec1Left = (float)cdSlots[2][0] - cdBaseX;
            float cdCenterY = (float)cdSlots[0][1] + (float)cdSlots[0][3] * 0.5f - cdBaseY;
            countdownColonCenter = new Vector2((min0Right + sec1Left) * 0.5f, cdCenterY);
            countdownColonHalfW = Mathf.Max(5f, (sec1Left - min0Right) * 0.5f);

            for (int i = 0; i < 4; i++)
            {
                var dNode = new GameObject($"CdDigit{i}", typeof(RectTransform)).GetComponent<RectTransform>();
                dNode.SetParent(countdownRoot, false);
                dNode.anchorMin = dNode.anchorMax = new Vector2(0f, 1f);
                dNode.pivot = new Vector2(0.5f, 0.5f);
                var img = dNode.gameObject.AddComponent<Image>();
                img.preserveAspect = true;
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
                actor.StagePos = SampleWaterPoint(cfg.minX, cfg.maxX, avoidOthers: true);
                actor.TargetPos = actor.StagePos;
                actor.FacingRight = rng.NextDouble() > 0.5;
                actor.MoveTimer = 2.0f + (float)rng.NextDouble() * 5.0f;
                actor.AnimTime = (float)rng.NextDouble() * 3.0f;
                actor.BobPhase = i * 2.1f;
                ApplySwimmerTransform(actor);
                ApplySwimmerFrames(actor);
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

            // Exact Flash Clothes1/Clothes2 depth order:
            // 1. BodyImg (d=1) -> 2. W1Img (d=3, water waves over waist)
            // 3. PetSubmergedMask (translucent underwater legs below waterline Y=36)
            // 4. PetWaterMask (crisp upper body above waterline Y=36)
            // 5. W2Img (d=7, animated white water ripple wrapping around pet waterline)
            var body = MakeLayer(flip, "Body");
            var w1 = MakeLayer(flip, "W1");

            var subMaskRt = new GameObject("PetSubmergedMask", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            subMaskRt.SetParent(flip, false);
            subMaskRt.anchorMin = subMaskRt.anchorMax = new Vector2(0.5f, 0.5f);
            subMaskRt.pivot = new Vector2(0.5f, 1f); // top edge locked at PetWaterlineY
            subMaskRt.anchoredPosition = new Vector2(PetWaterCenterX, PetWaterlineY);
            subMaskRt.sizeDelta = new Vector2(180f, 90f);
            var petLower = MakeLayer(subMaskRt, "PetLower");
            petLower.color = new Color(0.50f, 0.86f, 1.0f, 0.34f);

            var upperMaskRt = new GameObject("PetWaterMask", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            upperMaskRt.SetParent(flip, false);
            upperMaskRt.anchorMin = upperMaskRt.anchorMax = new Vector2(0.5f, 0.5f);
            upperMaskRt.pivot = new Vector2(0.5f, 0f); // bottom edge locked at PetWaterlineY
            upperMaskRt.anchoredPosition = new Vector2(PetWaterCenterX, PetWaterlineY);
            upperMaskRt.sizeDelta = new Vector2(180f, 180f);
            var petUpper = MakeLayer(upperMaskRt, "PetUpper");

            var w2 = MakeLayer(flip, "W2");

            Image selfArrow = null;
            if (isPlayer)
            {
                selfArrow = MakeLayer(root, "SelfSymbol");
            }

            var nameRt = new GameObject("Name", typeof(RectTransform)).GetComponent<RectTransform>();
            nameRt.SetParent(root, false);
            nameRt.anchorMin = nameRt.anchorMax = new Vector2(0.5f, 0.5f);
            nameRt.pivot = new Vector2(0.5f, 1f);
            nameRt.anchoredPosition = new Vector2(0f, -14f);
            nameRt.sizeDelta = new Vector2(220f, 32f);
            var nameText = CreateText(nameRt, displayName, 21,
                isPlayer ? new Color32(255, 244, 136, 255) : Color.white,
                TextAlignmentOptions.Center, true);

            // Exact Prologue comic talk bubble (WorldMagicBubble / PrologueStarterMeetup cream fill + navy border + tail)
            RectTransform bubbleRt = null;
            CanvasGroup bubbleGroup = null;
            TextMeshProUGUI speechText = null;
            if (!isPlayer)
            {
                var bGo = new GameObject("TalkBubble", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
                bubbleRt = (RectTransform)bGo.transform;
                bubbleRt.SetParent(root, false);
                bubbleRt.anchorMin = bubbleRt.anchorMax = new Vector2(0.5f, 0.5f);
                bubbleRt.pivot = new Vector2(0.5f, 0f);
                bubbleRt.anchoredPosition = new Vector2(0f, SwimmerHairTopY + 28f);
                bubbleRt.sizeDelta = new Vector2(260f, 56f);
                bubbleGroup = bGo.GetComponent<CanvasGroup>();
                bubbleGroup.blocksRaycasts = false;

                var bgImg = bGo.GetComponent<Image>();
                bgImg.sprite = WorldMagicBubble.EnsureTalkBubbleSprite();
                bgImg.type = Image.Type.Sliced;
                bgImg.raycastTarget = false;

                var tailGo = new GameObject("Tail", typeof(RectTransform), typeof(Image));
                var tailRt = (RectTransform)tailGo.transform;
                tailRt.SetParent(bubbleRt, false);
                tailRt.anchorMin = tailRt.anchorMax = new Vector2(0.5f, 0f);
                tailRt.pivot = new Vector2(0.5f, 1f);
                tailRt.anchoredPosition = new Vector2(0f, 2f);
                tailRt.sizeDelta = new Vector2(22f, 13f);
                var tailImg = tailGo.GetComponent<Image>();
                tailImg.sprite = WorldMagicBubble.EnsureTailSprite();
                tailImg.raycastTarget = false;

                var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                var txtRt = (RectTransform)txtGo.transform;
                txtRt.SetParent(bubbleRt, false);
                txtRt.anchorMin = Vector2.zero;
                txtRt.anchorMax = Vector2.one;
                txtRt.offsetMin = new Vector2(18f, 8f);
                txtRt.offsetMax = new Vector2(-18f, -8f);
                speechText = txtGo.GetComponent<TextMeshProUGUI>();
                if (font != null) speechText.font = font;
                speechText.fontSize = 21f;
                speechText.color = new Color32(22, 34, 62, 255);
                speechText.alignment = TextAlignmentOptions.Center;
                speechText.enableWordWrapping = false;
                speechText.raycastTarget = false;
                RuntimeChineseFont.ApplyCrispStyle(speechText, useBoldFace: true, withOutline: false, withShadow: false, sharpness: 0.36f);

                bGo.SetActive(false);
            }

            var actor = new SwimmerActor
            {
                Root = root,
                FlipRoot = flip,
                BodyImg = body,
                W1Img = w1,
                PetLowerImg = petLower,
                PetUpperImg = petUpper,
                W2Img = w2,
                SelfArrowImg = selfArrow,
                NameText = nameText,
                BubbleRt = bubbleRt,
                BubbleGroup = bubbleGroup,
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

        Vector2 SampleWaterPoint(float minX = 560f, float maxX = 1600f, bool avoidOthers = true)
        {
            Vector2 best = new Vector2((minX + maxX) * 0.5f, 460f);
            float bestMinDist = -1f;
            for (int tries = 0; tries < 45; tries++)
            {
                float sx = minX + (float)rng.NextDouble() * (maxX - minX);
                float sy = 320f + (float)rng.NextDouble() * (615f - 320f);
                if (!IsInsideMask(waterMaskTex, sx, sy)) continue;
                var cand = new Vector2(sx, sy);
                if (!avoidOthers) return cand;
                float minDist = NearestSwimmerDist(cand);
                if (minDist >= 240f) return cand;
                if (minDist > bestMinDist)
                {
                    bestMinDist = minDist;
                    best = cand;
                }
            }
            return best;
        }

        float NearestSwimmerDist(Vector2 pt)
        {
            float d = 9999f;
            for (int i = 0; i < ambientSwimmers.Count; i++)
                d = Mathf.Min(d, Vector2.Distance(pt, ambientSwimmers[i].StagePos));
            if (playerSwimmer != null)
                d = Mathf.Min(d, Vector2.Distance(pt, playerSwimmer.StagePos));
            return d;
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

        // === 4. Swimming Loop, 6s EXP Tick & Proportional Counters ===
        void Update()
        {
            if (!onGoldenBeach) return;
            float dt = Time.deltaTime;

            UpdateAmbientChatterScheduler(dt);

            for (int i = 0; i < ambientSwimmers.Count; i++)
                UpdateSwimmerActor(ambientSwimmers[i], dt);

            if (isSwimming && playerSwimmer != null)
            {
                UpdateSwimmerActor(playerSwimmer, dt);
                UpdateSwimmingClock(dt);
            }

            SortSwimmersByDepth();
            UpdateFloatingBubbles(dt);
        }

        void UpdateAmbientChatterScheduler(float dt)
        {
            if (ambientSwimmers.Count == 0) return;
            // Enforce single bubble at a time across the beach (matching PrologueStarterMeetup hygiene)
            bool anyShowing = false;
            for (int i = 0; i < ambientSwimmers.Count; i++)
                if (ambientSwimmers[i].SpeechVisibleTimer > 0f) anyShowing = true;
            if (anyShowing) return;

            nextAmbientChatterIn -= dt;
            if (nextAmbientChatterIn > 0f) return;

            var speaker = ambientSwimmers[rng.Next(ambientSwimmers.Count)];
            string line = AmbientChatter[rng.Next(AmbientChatter.Length)];
            ShowSwimmerTalkBubble(speaker, line, 4.0f);
            nextAmbientChatterIn = 10.0f + (float)rng.NextDouble() * 10.0f;
        }

        void ShowSwimmerTalkBubble(SwimmerActor a, string text, float duration)
        {
            if (a?.BubbleRt == null || a.SpeechText == null) return;
            a.SpeechText.text = text;
            float w = Mathf.Clamp(text.Length * 22f + 46f, 160f, 340f);
            a.BubbleRt.sizeDelta = new Vector2(w, 54f);
            a.BubbleRt.gameObject.SetActive(true);
            a.BubbleGroup.alpha = 1f;
            a.SpeechVisibleTimer = duration;
            a.SpeechAge = 0f;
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
                        a.TargetPos = SampleWaterPoint(560f, 1580f, avoidOthers: true);
                        a.Moving = true;
                        a.FacingRight = a.TargetPos.x > a.StagePos.x;
                    }
                }
                if (a.BubbleRt != null && a.SpeechVisibleTimer > 0f)
                {
                    a.SpeechAge += dt;
                    a.SpeechVisibleTimer -= dt;
                    if (a.SpeechVisibleTimer <= 0f)
                    {
                        a.BubbleRt.gameObject.SetActive(false);
                    }
                    else
                    {
                        float pop = a.SpeechAge < 0.14f
                            ? Mathf.Lerp(0.82f, 1.0f, 1f - Mathf.Pow(1f - a.SpeechAge / 0.14f, 2f))
                            : 1f;
                        float tScale = Mathf.Clamp01((a.StagePos.y - waterMinY) / Mathf.Max(1f, waterMaxY - waterMinY));
                        float bScale = Mathf.Max(0.82f, (tScale + 1f) * 0.5f) * pop;
                        a.BubbleRt.localScale = Vector3.one * bScale;
                        a.BubbleGroup.alpha = a.SpeechVisibleTimer < 0.4f ? Mathf.Clamp01(a.SpeechVisibleTimer / 0.4f) : 1f;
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
                        a.MoveTimer = 3.0f + (float)rng.NextDouble() * 12.0f;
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
            float t = Mathf.Clamp01((a.StagePos.y - waterMinY) / Mathf.Max(1f, waterMaxY - waterMinY));
            float sc = (t + 1f) * 0.5f;
            float waveBob = Mathf.Sin(a.AnimTime * 2.6f + a.BobPhase) * 2.5f * sc;
            a.Root.anchoredPosition = new Vector2(a.StagePos.x, -(a.StagePos.y - waveBob));
            a.FlipRoot.localScale = new Vector3(a.FacingRight ? -sc : sc, sc, 1f);
            a.NameText.rectTransform.localScale = Vector3.one * Mathf.Max(0.76f, sc);
            if (a.SelfArrowImg != null)
            {
                a.SelfArrowImg.rectTransform.localScale = Vector3.one * sc;
            }
            if (a.BubbleRt != null)
                a.BubbleRt.anchoredPosition = new Vector2(0f, (SwimmerHairTopY + 26f) * sc);
        }

        void ApplySwimmerFrames(SwimmerActor a)
        {
            string bodyKey = a.ClothId == SwimmingPoolService.ClothGirl ? "swim_girl" : "swim_boy";
            ApplyAnim(a.BodyImg, anims.GetValueOrDefault(bodyKey), a.AnimTime);
            ApplyAnim(a.W1Img, anims.GetValueOrDefault("swim_w1"), a.AnimTime);
            ApplyAnim(a.W2Img, anims.GetValueOrDefault("swim_w2"), a.AnimTime);

            // Self arrow cleanly hovering ABOVE swimmer's hair top (+205px)
            if (a.SelfArrowImg != null)
            {
                var clip = anims.GetValueOrDefault("self_symbol");
                if (clip != null && clip.Frames != null && clip.Frames.Length > 0)
                {
                    int idx = Mathf.FloorToInt(a.AnimTime * clip.Fps) % clip.Frames.Length;
                    var f = clip.Frames[idx];
                    if (f.Sprite != null)
                    {
                        a.SelfArrowImg.enabled = true;
                        a.SelfArrowImg.sprite = f.Sprite;
                        a.SelfArrowImg.rectTransform.sizeDelta = new Vector2(f.W, f.H);
                        // pivot=(0,1): top at SwimmerHairTopY + f.H + 12, bottom tip hovers 12px cleanly above hair!
                        float t = Mathf.Clamp01((a.StagePos.y - waterMinY) / Mathf.Max(1f, waterMaxY - waterMinY));
                        float sc = (t + 1f) * 0.5f;
                        a.SelfArrowImg.rectTransform.anchoredPosition = new Vector2(-f.W * 0.5f * sc, (SwimmerHairTopY + f.H + 14f) * sc);
                    }
                }
            }

            // Follow pet genuinely submerged inside w2 water ring (upper body above PetWaterlineY, translucent legs below)
            float petBob = Mathf.Sin(a.AnimTime * 3.1f + a.BobPhase + 0.9f) * 3.2f;
            float footY = PetWaterlineY - PetFootSubmergeDepth + petBob;

            if (a.PetSkin != null && paperdollStore != null)
            {
                int col = a.Moving ? ((int)(a.AnimTime * 8f) % 4) : (4 + ((int)(a.AnimTime * 3f) % 2));
                var sp = paperdollStore.Cell(a.PetSkin, a.PetSkin.Parts[0], 0, col, out var off);
                if (sp != null)
                {
                    float scaleFactor = 2f / Mathf.Max(1, a.PetSkin.Scale);
                    float rawW = sp.rect.width * scaleFactor;
                    float rawH = sp.rect.height * scaleFactor;
                    float fit = rawH > MaxPetDisplayHeight ? MaxPetDisplayHeight / rawH : 1f;
                    float w = rawW * fit;
                    float h = rawH * fit;
                    // PaperdollAssetStore.Cell uses Vector2.up (top-left pivot); off is 1x Flash units -> *200 for 2x px
                    float ox2x = off.x * 200f * fit;
                    float oy2x = off.y * 200f * fit;

                    // Coordinates inside PetUpperMask (pivot bottom-center at (PetWaterCenterX, PetWaterlineY))
                    // and PetSubmergedMask (pivot top-center at (PetWaterCenterX, PetWaterlineY))
                    // Both masks have child anchor=(0.5, 0.5):
                    // - UpperMask center is at (PetWaterCenterX, PetWaterlineY + 90)
                    // - LowerMask center is at (PetWaterCenterX, PetWaterlineY - 45)
                    float worldTopY = footY + oy2x;
                    float relX = ox2x;

                    SetPetSlice(a.PetUpperImg, sp, w, h, relX, worldTopY - (PetWaterlineY + 90f));
                    SetPetSlice(a.PetLowerImg, sp, w, h, relX, worldTopY - (PetWaterlineY - 45f));
                    return;
                }
            }

            if (a.FallbackPetSprite != null)
            {
                float w = 88f, h = 88f;
                float worldTopY = footY + h;
                SetPetSlice(a.PetUpperImg, a.FallbackPetSprite, w, h, -w * 0.5f, worldTopY - (PetWaterlineY + 90f), true);
                SetPetSlice(a.PetLowerImg, a.FallbackPetSprite, w, h, -w * 0.5f, worldTopY - (PetWaterlineY - 45f), true);
            }
            else
            {
                if (a.PetUpperImg) a.PetUpperImg.enabled = false;
                if (a.PetLowerImg) a.PetLowerImg.enabled = false;
            }
        }

        static void SetPetSlice(Image img, Sprite sp, float w, float h, float localX, float localY, bool preserveAspect = false)
        {
            if (img == null) return;
            img.enabled = sp != null;
            img.sprite = sp;
            img.preserveAspect = preserveAspect;
            img.rectTransform.sizeDelta = new Vector2(w, h);
            img.rectTransform.anchoredPosition = new Vector2(localX, localY);
        }

        static void ApplyAnim(Image img, AnimClip clip, float time)
        {
            if (img == null || clip == null || clip.Frames == null || clip.Frames.Length == 0) return;
            int idx = Mathf.FloorToInt(time * clip.Fps) % clip.Frames.Length;
            var f = clip.Frames[idx];
            if (f.Sprite == null) { img.enabled = false; return; }
            img.enabled = true;
            img.sprite = f.Sprite;
            img.rectTransform.sizeDelta = new Vector2(f.W, f.H);
            img.rectTransform.anchoredPosition = new Vector2(f.Ox, -f.Oy);
        }

        void SortSwimmersByDepth()
        {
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
                UpdateCounterDigits(countdownDigitImgs, cdDigits, displayRemainingSeconds,
                    countdownColonCenter, countdownColonHalfW, digitGap: 3f, colonGap: 4f);
                if (activeModal == "bath")
                    UpdateCounterDigits(bathDigitImgs, bhDigits, displayRemainingSeconds,
                        bathColonCenter, bathColonHalfW, digitGap: 4f, colonGap: 6f);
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
            UpdateCounterDigits(countdownDigitImgs, cdDigits, displayRemainingSeconds,
                countdownColonCenter, countdownColonHalfW, digitGap: 3f, colonGap: 4f);
            activeSessionExp += tick.ExpGained;
            flow.SaveActive();

            if (tick.ExpGained > 0)
                SpawnNumberGreenBubble(tick.ExpGained, tick.LeveledUp ? tick.LevelAfter : 0);

            if (tick.RoundFinished)
                ExitPoolInternal(showSumUp: true, roundFinishedToast: true);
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
            playerSwimmer.StagePos = SampleWaterPoint(620f, 1480f, avoidOthers: true);
            playerSwimmer.TargetPos = playerSwimmer.StagePos;
            playerSwimmer.BobPhase = 0.5f;
            ApplySwimmerTransform(playerSwimmer);
            ApplySwimmerFrames(playerSwimmer);

            if (countdownRoot != null)
            {
                countdownRoot.gameObject.SetActive(true);
                countdownRoot.SetAsLastSibling();
                UpdateCounterDigits(countdownDigitImgs, cdDigits, displayRemainingSeconds,
                    countdownColonCenter, countdownColonHalfW, digitGap: 3f, colonGap: 4f);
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

            if (showSumUp && (gained > 0 || roundFinishedToast))
                ShowSumUpForPet(petId, gained, startUnit, startStats, roundFinishedToast);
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

            // Center colon and proportional unstretched digits cleanly inside the white timer oval pill
            var timerPill = layout["rects"]?["bath_timer_pill"] as JArray;
            if (timerPill != null && timerPill.Count >= 4)
            {
                bathColonCenter = new Vector2(
                    (float)timerPill[0] + (float)timerPill[2] * 0.5f,
                    (float)timerPill[1] + (float)timerPill[3] * 0.5f);
            }
            var colonSp = LoadSprite("bath_ct_colon.png");
            if (colonSp != null)
            {
                bathColonHalfW = colonSp.rect.width * 0.5f;
                var cNode = new GameObject("BathColon", typeof(RectTransform)).GetComponent<RectTransform>();
                cNode.SetParent(modalContent, false);
                cNode.anchorMin = cNode.anchorMax = new Vector2(0f, 1f);
                cNode.pivot = new Vector2(0.5f, 0.5f);
                cNode.anchoredPosition = new Vector2(bathColonCenter.x, -bathColonCenter.y);
                cNode.sizeDelta = colonSp.rect.size;
                var cImg = cNode.gameObject.AddComponent<Image>();
                cImg.sprite = colonSp;
                cImg.preserveAspect = true;
                cImg.raycastTarget = false;
            }
            for (int i = 0; i < 4; i++)
            {
                var dNode = new GameObject($"BathDigit{i}", typeof(RectTransform)).GetComponent<RectTransform>();
                dNode.SetParent(modalContent, false);
                dNode.anchorMin = dNode.anchorMax = new Vector2(0f, 1f);
                dNode.pivot = new Vector2(0.5f, 0.5f);
                var img = dNode.gameObject.AddComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                bathDigitImgs[i] = img;
            }

            // Follow pet square icon cleanly masked INSIDE the 110x110 yellow rounded box (zero overflow!)
            var petMaskNode = RectNode(modalContent, "BathPetIconMask", layout["rects"]["bath_pet_icon"]);
            petMaskNode.gameObject.AddComponent<RectMask2D>();
            var petIconGo = new GameObject("BathPetIcon", typeof(RectTransform), typeof(Image));
            var petIconRt = (RectTransform)petIconGo.transform;
            petIconRt.SetParent(petMaskNode, false);
            petIconRt.anchorMin = Vector2.zero;
            petIconRt.anchorMax = Vector2.one;
            petIconRt.offsetMin = new Vector2(3f, 3f);
            petIconRt.offsetMax = new Vector2(-3f, -3f);
            bathPetIconImg = petIconGo.GetComponent<Image>();
            bathPetIconImg.preserveAspect = true;
            bathPetIconImg.raycastTarget = false;

            // Estimated EXP centered cleanly beneath "游泳可获得经验"
            var expNode = RectNode(modalContent, "BathExpText", layout["rects"]["bath_exp_text"]);
            bathExpText = CreateText(expNode, "0", 30, new Color32(255, 240, 100, 255), TextAlignmentOptions.Center, true);

            // Drink price pill: clickable dark-blue pill with official Gold Coin icon + bold "1000 金币"
            var priceBox = RectNode(modalContent, "BathDrinkPricePill", layout["rects"]["bath_drink_price"]);
            var pillHit = priceBox.gameObject.AddComponent<Image>();
            pillHit.color = Color.clear;
            var pillBtn = priceBox.gameObject.AddComponent<Button>();
            pillBtn.transition = Selectable.Transition.None;
            pillBtn.onClick.AddListener(OnBathDrinkClicked);

            var rowGo = new GameObject("PriceRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            var rowRt = (RectTransform)rowGo.transform;
            rowRt.SetParent(priceBox, false);
            rowRt.anchorMin = rowRt.anchorMax = rowRt.pivot = new Vector2(0.5f, 0.5f);
            rowRt.anchoredPosition = Vector2.zero;
            var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            var csf = rowGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var coinGo = new GameObject("CoinIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            coinGo.transform.SetParent(rowRt, false);
            ((RectTransform)coinGo.transform).sizeDelta = new Vector2(36f, 36f);
            var coinLe = coinGo.GetComponent<LayoutElement>();
            coinLe.preferredWidth = 36f;
            coinLe.preferredHeight = 36f;
            bathDrinkCoinImg = coinGo.GetComponent<Image>();
            bathDrinkCoinImg.sprite = goldCoinSprite;
            bathDrinkCoinImg.preserveAspect = true;
            bathDrinkCoinImg.raycastTarget = false;

            var priceLblGo = new GameObject("PriceLabel", typeof(RectTransform), typeof(LayoutElement));
            priceLblGo.transform.SetParent(rowRt, false);
            var priceLblRt = (RectTransform)priceLblGo.transform;
            priceLblRt.sizeDelta = new Vector2(146f, 40f);
            bathDrinkPriceText = CreateText(priceLblRt, "", 26, new Color32(255, 236, 108, 255), TextAlignmentOptions.MidlineLeft, true);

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

            UpdateCounterDigits(bathDigitImgs, bhDigits, rem, bathColonCenter, bathColonHalfW, digitGap: 4f, colonGap: 6f);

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
                bathExpText.text = est.ToString("N0");
            }

            if (bathDrinkPriceText != null)
            {
                bool active = pool.DoubleExpActive;
                if (bathDrinkCoinImg != null)
                    bathDrinkCoinImg.gameObject.SetActive(!active && goldCoinSprite != null);
                bathDrinkPriceText.text = active ? "本轮双倍已生效" : $"{SwimmingPoolService.DoubleDrinkCostGold} 金币";
                bathDrinkPriceText.color = active ? new Color32(138, 255, 148, 255) : new Color32(255, 236, 108, 255);
                bathDrinkPriceText.alignment = active ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
                var le = bathDrinkPriceText.GetComponent<LayoutElement>();
                if (le != null)
                {
                    float w = active ? 200f : 138f;
                    le.preferredWidth = w;
                    bathDrinkPriceText.rectTransform.sizeDelta = new Vector2(w, 40f);
                }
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
            if (isSwimming) { CloseModal(); return; }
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
            string body = $"你现在拥有 <color=#C85000>{Save.Gold:N0}</color> 金币\n确定花费 <color=#C85000>{SwimmingPoolService.DoubleDrinkCostGold:N0}</color> 金币购买本轮双倍经验饮料么？";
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
                    classicPopup.ShowPetEvolution(startUnitId, evolvedUnitId, finalLevel, startStats, afterStats);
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
                $"lv {info.Level}", 24, Color.white, TextAlignmentOptions.Center, true);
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
            bathCloth1Img = bathCloth2Img = bathPetIconImg = bathDrinkCoinImg = null;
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
                tmp.outlineWidth = 0.22f;
                tmp.outlineColor = new Color32(14, 28, 56, 255);
            }
            return tmp;
        }

        /// <summary>
        /// Renders MM:SS proportionally around the colon center using each digit sprite's exact native pixel size,
        /// preventing narrow digits like '1' from ever stretching horizontally into a wide block.
        /// </summary>
        static void UpdateCounterDigits(
            Image[] slots,
            Sprite[] digits,
            int totalSeconds,
            Vector2 colonCenter,
            float colonHalfW,
            float digitGap,
            float colonGap)
        {
            if (slots == null || digits == null || slots.Length < 4) return;
            int clamped = Math.Max(0, Math.Min(5999, totalSeconds));
            int min = clamped / 60;
            int sec = clamped % 60;
            int[] vals = { (min / 10) % 10, min % 10, (sec / 10) % 10, sec % 10 };

            var s0 = digits[vals[0]];
            var s1 = digits[vals[1]];
            var s2 = digits[vals[2]];
            var s3 = digits[vals[3]];
            float w0 = s0 != null ? s0.rect.width : 0f;
            float w1 = s1 != null ? s1.rect.width : 0f;
            float w2 = s2 != null ? s2.rect.width : 0f;
            float w3 = s3 != null ? s3.rect.width : 0f;

            float x1 = colonCenter.x - colonHalfW - colonGap - w1 * 0.5f;
            float x0 = x1 - w1 * 0.5f - digitGap - w0 * 0.5f;
            float x2 = colonCenter.x + colonHalfW + colonGap + w2 * 0.5f;
            float x3 = x2 + w2 * 0.5f + digitGap + w3 * 0.5f;
            float[] xs = { x0, x1, x2, x3 };
            Sprite[] sps = { s0, s1, s2, s3 };

            for (int i = 0; i < 4; i++)
            {
                var img = slots[i];
                var sp = sps[i];
                if (img == null) continue;
                img.sprite = sp;
                img.enabled = sp != null;
                if (sp != null)
                {
                    img.rectTransform.sizeDelta = sp.rect.size;
                    img.rectTransform.anchoredPosition = new Vector2(xs[i], -colonCenter.y);
                }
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
