using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    // === SECTION MAP: scene construction / timeline / prize browsing / lighting & particles ===
    public sealed class CosmeticBlindBoxRevealOverlay : MonoBehaviour
    {
        enum Phase { Hidden, FlyIn, WaitBreak, Charging, Breaking, Blooming, Showcase }

        sealed class SparkParticle
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Pos, Vel;
            public float Age, Life, BaseScale, Spin, Drag, Gravity;
            public bool Ambient;
        }

        const float HoldDuration = 1.8f;
        const int AmbientStarCount = 34;
        const int BurstSparkCount = 44;

        RectTransform root, shakeRoot, ambientLayer, burstLayer, cardTiltRt, carouselRow;
        RectTransform avatarStageRt, prompt;
        DiamondUi.Price price;
        TMP_Text cancelHint;
        float charge;
        Image backdropImg, radiantBurstImg, whiteFlashImg, cardFoilImg;
        BlindBoxPreview cardPreview;
        BlindBoxStage stage;
        Func<string, Sprite> load;
        readonly List<Image> chips = new();
        readonly List<SparkParticle> sparks = new();

        TMP_Text promptText, rarityBadgeText, itemTitleText, itemSubText, pageCounterText;
        Button backBtn, skipBtn, equipBtn, closeBtn, prevBtn, nextBtn;
        Material radiantMat, holoMat;
        Sprite softCircleSprite, diamondStarSprite;

        PaperdollAssetStore store;
        TMP_FontAsset cnFont;
        Func<BlindBoxDrawOutcome> confirmOpen;
        Func<BlindBoxPoolEntry, bool> onEquipRequested;
        Action onFinished;
        Action<IReadOnlyList<BlindBoxDrawOutcome>> onAccepted;

        Phase phase = Phase.Hidden;
        float phaseTime, totalTime;
        Vector2 startStagePos;
        List<BlindBoxDrawOutcome> outcomes = new();
        int activeIndex;
        bool critTriggered;
        Vector2 currentTilt;

        // Shader property IDs
        static readonly int PropTimeSec = Shader.PropertyToID("_TimeSec");
        static readonly int PropCoreColor = Shader.PropertyToID("_CoreColor");
        static readonly int PropRayColor = Shader.PropertyToID("_RayColor");
        static readonly int PropAccentColor = Shader.PropertyToID("_AccentColor");
        static readonly int PropIntensity = Shader.PropertyToID("_Intensity");
        static readonly int PropBurst = Shader.PropertyToID("_Burst");
        static readonly int PropHaloScale = Shader.PropertyToID("_HaloScale");
        static readonly int PropRarityA = Shader.PropertyToID("_RarityColorA");
        static readonly int PropRarityB = Shader.PropertyToID("_RarityColorB");
        static readonly int PropTilt = Shader.PropertyToID("_Tilt");
        static readonly int PropHoloIntensity = Shader.PropertyToID("_HoloIntensity");

        public bool IsActive => phase != Phase.Hidden;

        internal void Bind(RectTransform parentStage, PaperdollAssetStore assetStore, TMP_FontAsset font,
            Func<string, Sprite> loader, DiamondUi diamonds, Func<BlindBoxPoolEntry, bool> equipHandler,
            Action<IReadOnlyList<BlindBoxDrawOutcome>> accepted, Action finishedCallback)
        {
            store = assetStore;
            cnFont = font;
            load = loader;
            onEquipRequested = equipHandler;
            onFinished = finishedCallback;
            onAccepted = accepted;
            BuildIfNeeded(parentStage, diamonds);
        }

        void OnDestroy()
        {
            if (radiantMat != null) Destroy(radiantMat);
            if (holoMat != null) Destroy(holoMat);
        }

        void BuildIfNeeded(RectTransform parentStage, DiamondUi diamonds)
        {
            if (root != null || parentStage == null) return;
            softCircleSprite = load("glow");
            diamondStarSprite = load("glint");

            var radShader = Resources.Load<Shader>("Shaders/UIRadiantBurst") ?? Shader.Find("Aoqi/UIRadiantBurst");
            if (radShader != null) radiantMat = new Material(radShader);
            var holoShader = Resources.Load<Shader>("Shaders/UIHolographicFoil") ?? Shader.Find("Aoqi/UIHolographicFoil");
            if (holoShader != null) holoMat = new Material(holoShader);

            root = Node(parentStage, "StarlightBlindBoxReveal", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);

            // Block clicks reaching the album. Only the gift itself confirms a draw.
            backdropImg = root.gameObject.AddComponent<Image>();
            backdropImg.sprite = load("sky");
            backdropImg.raycastTarget = true;

            shakeRoot = Node(root, "ShakeRoot", 0, 0, 1920, 1120);
            ambientLayer = Node(shakeRoot, "AmbientStardust", 0, 0, 1920, 1120);

            // Volumetric God Rays + Astrolabe Halo + Shockwave layer
            var radRt = Node(shakeRoot, "RadiantBurst", 960 - 760, 524 - 760, 1520, 1520);
            radiantBurstImg = radRt.gameObject.AddComponent<Image>();
            radiantBurstImg.sprite = softCircleSprite;
            radiantBurstImg.raycastTarget = false;
            if (radiantMat != null) radiantBurstImg.material = radiantMat;

            stage = new BlindBoxStage(shakeRoot, load, StartHold, ReleaseHold, CancelHold);

            // Radial burst sparks layer
            burstLayer = Node(shakeRoot, "BurstSparks", 0, 0, 1920, 1120);
            SpawnParticlePool();

            prompt = Node(shakeRoot, "HoldPrompt", 560, 840, 800, 240);
            diamonds.Plate(prompt, 142, -2, 516, 90);
            promptText = MakeLabel(prompt, "", 146, 0, 508, 86, 55, Color.white, TextAlignmentOptions.Center, true);
            promptText.enableVertexGradient = true;
            var gold = new Color32(255, 211, 104, 255);
            promptText.colorGradient = new VertexGradient(Color.white, Color.white, gold, gold);
            foreach (int x in new[] { 116, 608 })
            {
                var star = Node(prompt, "Glint", x, 5, 76, 76).gameObject.AddComponent<Image>();
                star.sprite = diamondStarSprite;
                star.raycastTarget = false;
            }
            price = new DiamondUi.Price(diamonds, prompt, 400, 93, 223, 61);
            cancelHint = MakeLabel(prompt, "移出盲盒取消", 180, 165, 440, 52, 29,
                new Color32(220, 237, 255, 255), TextAlignmentOptions.Center, false);

            // Act 4: 3D Mouse-Tilting Holographic Foil Showcase Card
            BuildHolographicCard();

            // Full-screen incandescent burst flash overlay
            var flashRt = Node(root, "WhiteFlash", 0, 0, 1920, 1120);
            whiteFlashImg = flashRt.gameObject.AddComponent<Image>();
            whiteFlashImg.color = new Color(1f, 0.98f, 0.88f, 0f);
            whiteFlashImg.raycastTarget = false;

            skipBtn = ActionButton(root, "skip", 1628, 36, 244, SkipToShowcase);
            backBtn = MakeButton(Node(root, "Back", 1791, 44, 96, 96), load("close"), Close);
        }

        Button ActionButton(Transform parent, string key, float x, float y, float width, Action click)
        {
            var rt = Node(parent, key, x, y, width, width * 116f / 314f);
            return MakeButton(rt, load("btn_" + key), click);
        }

        static Button MakeButton(RectTransform rt, Sprite sprite, Action click)
        {
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => click());
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            OfficialUiHoverManager.AttachJuicyButton(button, 1.04f, .96f, 0f, null,
                centerPivot: true, brightOnHover: true, preserveAspect: false);
            return button;
        }

        void Decoration(Transform parent, string key, float x, float y, float w, float h)
        {
            var image = Node(parent, key, x, y, w, h).gameObject.AddComponent<Image>();
            image.sprite = load(key);
            image.raycastTarget = false;
        }

        void BuildHolographicCard()
        {
            // Center-pivoted card for true 3D tilt!
            cardTiltRt = Node(shakeRoot, "HolographicCard", 960 - 270, 106, 540, 720);
            cardTiltRt.pivot = new Vector2(0.5f, 0.5f);
            cardTiltRt.anchoredPosition = new Vector2(960, -466);

            cardFoilImg = cardTiltRt.gameObject.AddComponent<Image>();
            cardFoilImg.color = Color.white;
            cardFoilImg.raycastTarget = true;
            if (holoMat != null) cardFoilImg.material = holoMat;

            Decoration(cardTiltRt, "crest", -12, -48, 564, 130);
            rarityBadgeText = MakeLabel(cardTiltRt, "", 42, 26, 456, 54, 32,
                Color.white, TextAlignmentOptions.Center, true);

            // Inner character showcase viewport (clipped cleanly inside card!)
            var vp = Node(cardTiltRt, "ShowcaseViewport", 30, 86, 480, 492);
            vp.gameObject.AddComponent<RectMask2D>();
            var vpBg = vp.gameObject.AddComponent<Image>();
            vpBg.color = new Color(0.05f, 0.12f, 0.26f, 0.34f);
            vpBg.raycastTarget = false;

            // Soft star pedestal under paperdoll feet
            var ped = Node(vp, "PedestalGlow", 90, 366, 300, 90);
            var pedImg = ped.gameObject.AddComponent<Image>();
            pedImg.sprite = load("pool");
            pedImg.color = new Color(0.72f, 0.92f, 1f, 0.48f);
            pedImg.raycastTarget = false;

            avatarStageRt = Node(vp, "CardAvatarAnchor", 240, 412, 0, 0);
            cardPreview = new BlindBoxPreview(store, avatarStageRt, new Rect(-220, -386, 440, 440));

            // Bottom title plate inside card
            var plate = Node(cardTiltRt, "TitlePlate", 28, 586, 484, 112);
            plate.gameObject.AddComponent<Image>().color = new Color(0.04f, 0.09f, 0.20f, 0.78f);
            itemTitleText = MakeLabel(plate, "装扮名称", 16, 8, 452, 50, 32, Color.white, TextAlignmentOptions.Center, true);
            itemSubText = MakeLabel(plate, "已永久解锁收入衣柜", 16, 58, 452, 42, 21, new Color(0.78f, 0.93f, 1f), TextAlignmentOptions.Center, false);

            // Multi-draw Prev/Next arrows beside the card
            var pRt = Node(shakeRoot, "BtnPrevCard", 560, 424, 78, 86);
            var pImg = pRt.gameObject.AddComponent<Image>();
            pImg.sprite = store.Slice("ui/collections/prev.png");
            pImg.preserveAspect = true;

            prevBtn = pRt.gameObject.AddComponent<Button>();
            prevBtn.targetGraphic = pImg;
            prevBtn.onClick.AddListener(() => ShowCardIndex(activeIndex - 1));

            var nRt = Node(shakeRoot, "BtnNextCard", 1282, 424, 78, 86);
            var nImg = nRt.gameObject.AddComponent<Image>();
            nImg.sprite = store.Slice("ui/collections/next.png");
            nImg.preserveAspect = true;

            nextBtn = nRt.gameObject.AddComponent<Button>();
            nextBtn.targetGraphic = nImg;
            nextBtn.onClick.AddListener(() => ShowCardIndex(activeIndex + 1));

            pageCounterText = MakeLabel(shakeRoot, "", 760, 830, 400, 38, 24, new Color(1f, .94f, .65f), TextAlignmentOptions.Center, true);
            carouselRow = Node(shakeRoot, "CarouselRow", 360, 870, 1200, 92);
            equipBtn = ActionButton(shakeRoot, "equip", 634, 974, 314, OnEquipClicked);
            closeBtn = ActionButton(shakeRoot, "accept", 972, 974, 314, Accept);

            SetShowcaseControlsActive(false);
        }

        void SetShowcaseControlsActive(bool active)
        {
            if (cardTiltRt != null) cardTiltRt.gameObject.SetActive(active);
            if (equipBtn != null) equipBtn.gameObject.SetActive(active);
            if (closeBtn != null) closeBtn.gameObject.SetActive(active);
            bool multi = active && outcomes.Count > 1;
            if (prevBtn != null) prevBtn.gameObject.SetActive(multi);
            if (nextBtn != null) nextBtn.gameObject.SetActive(multi);
            if (pageCounterText != null) pageCounterText.gameObject.SetActive(multi);
            if (carouselRow != null) carouselRow.gameObject.SetActive(multi);
        }

        public void AwaitOpen(Vector2 origin, int cost, Func<BlindBoxDrawOutcome> confirm)
        {
            if (IsActive || confirm == null) return;
            confirmOpen = confirm;
            outcomes = new List<BlindBoxDrawOutcome>(1);
            price.Set(cost, "本次免费");
            promptText.text = "按住盲盒蓄力";
            cancelHint.gameObject.SetActive(false);
            BeginFlyIn(origin);
        }

        // The draw-all dialog has already confirmed and settled its price.
        public void PlayReveal(List<BlindBoxDrawOutcome> drawOutcomes, Vector2 origin)
        {
            if (IsActive || drawOutcomes == null || drawOutcomes.Count == 0) return;
            outcomes = drawOutcomes;
            BeginFlyIn(origin);
        }

        void BeginFlyIn(Vector2 origin)
        {
            activeIndex = 0;
            startStagePos = new Vector2(origin.x, -origin.y);
            phase = Phase.FlyIn;
            phaseTime = 0f;
            totalTime = 0f;
            critTriggered = false;
            currentTilt = Vector2.zero;

            charge = 0;
            root.gameObject.SetActive(true);
            SetShowcaseControlsActive(false);
            prompt.gameObject.SetActive(false);
            backBtn.gameObject.SetActive(confirmOpen != null);
            skipBtn.gameObject.SetActive(confirmOpen == null);
            stage.SetTappable(false);
            whiteFlashImg.color = Color.clear;
            shakeRoot.anchoredPosition = Vector2.zero;
            backdropImg.color = Color.clear;
            ApplyRadiantColors(BlindBoxRarity.Normal, false);
            SetRadiantState(0, 0, .65f);
            stage.Present(0, startStagePos, 0, 0, 0, Color.white);
            ResetAmbientStars();
        }

        public void Close()
        {
            if (phase == Phase.Hidden) return;
            phase = Phase.Hidden;
            confirmOpen = null;
            root.gameObject.SetActive(false);
            onFinished?.Invoke();
        }

        void Accept()
        {
            if (phase != Phase.Showcase) return;
            Close();
            onAccepted?.Invoke(outcomes);
        }

        public bool TryHandleEscape()
        {
            if (!IsActive) return false;
            if (phase == Phase.Showcase) Accept();
            else if (confirmOpen != null) Close();
            else SkipToShowcase();
            return true;
        }

        void Update()
        {
            if (phase == Phase.Hidden) return;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            phaseTime += dt;
            totalTime += dt;

            UpdateParticles(dt);
            if (radiantMat != null) radiantMat.SetFloat(PropTimeSec, totalTime);

            var rarity = outcomes.Count == 0 ? BlindBoxRarity.Normal : outcomes[activeIndex].Entry.Rarity;
            bool premium = rarity >= BlindBoxRarity.Epic;
            var tint = RarityColors(rarity).b;
            switch (phase)
            {
                case Phase.FlyIn:
                {
                    float u = Mathf.Clamp01(phaseTime / .53f);
                    backdropImg.color = new Color(1, 1, 1, Mathf.SmoothStep(0, 1, u));
                    stage.Present(totalTime, startStagePos, u, 0, 0, Color.white);
                    SetRadiantState(.72f * u, 0, .68f + .2f * u);
                    if (u >= 1)
                    {
                        if (confirmOpen == null) BeginBreak();
                        else
                        {
                            phase = Phase.WaitBreak;
                            phaseTime = 0;
                            stage.SetTappable(true);
                            prompt.gameObject.SetActive(true);
                        }
                    }
                    break;
                }
                case Phase.WaitBreak:
                case Phase.Charging:
                {
                    if (phase == Phase.Charging)
                    {
                        charge = Mathf.Clamp01(charge + Time.unscaledDeltaTime / HoldDuration);
                        if (charge >= 1) promptText.text = "松开开启";
                    }
                    else charge = Mathf.MoveTowards(charge, 0, 5 * dt);
                    stage.Present(totalTime, startStagePos, 1, charge, 0, Color.white);
                    SetRadiantState(.70f + .9f * charge + .1f * Mathf.Sin(totalTime * 5), 0, .88f - .32f * charge);
                    break;
                }
                case Phase.Breaking:
                {
                    // A full hold goes straight to the impact beat. Short taps finish the wind-up.
                    bool legendary = rarity == BlindBoxRarity.Legendary;
                    float duration = (1 - charge) * (legendary ? 1.12f : premium ? .86f : rarity == BlindBoxRarity.Rare ? .62f : .48f);
                    float u = duration > 0 ? Mathf.Lerp(charge, 1, phaseTime / duration) : 1;
                    if (!critTriggered && u >= .46f)
                    {
                        critTriggered = true;
                        ApplyRadiantColors(rarity, premium);
                        if (premium) SpawnBurstSparks(rarity, 18);
                    }
                    stage.Present(totalTime, startStagePos, 1, u, 0, critTriggered ? tint : Color.white);
                    // Brief dim before the lid releases.
                    SetRadiantState(.72f + .93f * Mathf.Sin(u * Mathf.PI) - .35f * u, 0, .88f - u * .31f);
                    if (legendary)
                    {
                        float dim = Mathf.SmoothStep(0, 1, (phaseTime - duration) / .18f);
                        whiteFlashImg.color = new Color(.055f, .025f, .12f, .72f * dim);
                    }
                    if (phaseTime >= duration + (legendary ? .22f : .08f))
                    {
                        phase = Phase.Blooming;
                        phaseTime = 0;
                        SpawnBurstSparks(rarity, BurstSparkCount);
                    }
                    break;
                }
                case Phase.Blooming:
                {
                    bool legendary = rarity == BlindBoxRarity.Legendary;
                    float u = Mathf.Clamp01(phaseTime / (legendary ? 1.03f : premium ? .84f : .58f));
                    stage.Present(totalTime, startStagePos, 1, 1, u, tint);
                    float pulse = Mathf.Sin(Mathf.Clamp01((u - .10f) * 1.6f) * Mathf.PI);
                    SetRadiantState(.78f + pulse * 1.22f, u * 1.1f, .6f + .56f * u);
                    whiteFlashImg.color = legendary && u < .1f
                        ? new Color(.055f, .025f, .12f, .72f * (1 - 10 * u))
                        : new Color(1f, .95f, .76f, (legendary ? .62f : .4f) * pulse * pulse);
                    float shake = (legendary ? 12 : premium ? 9 : 4) * pulse * pulse;
                    shakeRoot.anchoredPosition = new Vector2(Mathf.Sin(65 * phaseTime), Mathf.Cos(50 * phaseTime)) * shake;
                    if (u >= 1) EnterShowcase(false);
                    break;
                }
                case Phase.Showcase:
                {
                    float enter = Mathf.Clamp01(phaseTime / (premium ? .62f : .38f));
                    float eased = 1 - Mathf.Pow(1 - enter, 3);
                    stage.Showcase(totalTime, enter, rarity, tint);
                    SetRadiantState(.78f + .1f * Mathf.Sin(totalTime * 2.2f), 0, 1.12f);
                    cardTiltRt.anchoredPosition = new Vector2(960, -466 - 115 * (1 - eased));
                    float scale = .64f + .36f * eased + .055f * Mathf.Sin(enter * Mathf.PI);
                    cardTiltRt.localScale = new Vector3(scale, scale, 1);

                    Vector2 targetTilt = ComputeNormalizedMouseTilt();
                    currentTilt = Vector2.Lerp(currentTilt, targetTilt, dt * 8.5f);
                    cardTiltRt.localEulerAngles = new Vector3(-currentTilt.y * 12f, currentTilt.x * 12f + 77 * (1 - eased), currentTilt.x * -1.8f);
                    if (holoMat != null)
                    {
                        holoMat.SetVector(PropTilt, new Vector4(currentTilt.x, currentTilt.y, 0f, 0f));
                        holoMat.SetFloat(PropTimeSec, totalTime);
                    }
                    // Gentle serene levitation of avatar inside showcase card
                    if (avatarStageRt != null)
                        avatarStageRt.anchoredPosition = new Vector2(240f, -(412f + Mathf.Sin(totalTime * 2.4f) * 5f));
                    break;
                }
            }
        }

        void StartHold()
        {
            if (phase != Phase.WaitBreak || confirmOpen == null) return;
            phase = Phase.Charging;
            phaseTime = charge = 0;
            promptText.text = "松开揭晓惊喜";
            cancelHint.gameObject.SetActive(true);
        }

        void CancelHold()
        {
            if (phase != Phase.Charging) return;
            phase = Phase.WaitBreak;
            phaseTime = 0;
            promptText.text = "按住盲盒蓄力";
            cancelHint.gameObject.SetActive(false);
        }

        void ReleaseHold()
        {
            if (phase != Phase.Charging || confirmOpen == null) return;
            stage.SetTappable(false);
            var confirm = confirmOpen;
            confirmOpen = null;
            var outcome = confirm();
            if (outcome == null) return; // Controller closed the overlay and explained the rejection.
            outcomes.Add(outcome);
            backBtn.gameObject.SetActive(false);
            skipBtn.gameObject.SetActive(true);
            BeginBreak();
        }

        void BeginBreak()
        {
            phase = Phase.Breaking;
            phaseTime = 0f;
            prompt.gameObject.SetActive(false);
        }

        void EnterShowcase(bool skip)
        {
            phase = Phase.Showcase;
            phaseTime = skip ? 1 : 0;
            shakeRoot.anchoredPosition = Vector2.zero;
            prompt.gameObject.SetActive(false);
            skipBtn.gameObject.SetActive(false);
            backdropImg.color = Color.white;
            whiteFlashImg.color = Color.clear;
            SetShowcaseControlsActive(true);
            RebuildCarouselStrip();
            ShowCardIndex(0);
            var rarity = outcomes[0].Entry.Rarity;
            stage.Showcase(totalTime, skip ? 1 : 0, rarity, RarityColors(rarity).b);
            cardTiltRt.localEulerAngles = new Vector3(0, skip ? 0 : 77, 0);
            cardTiltRt.anchoredPosition = new Vector2(960, skip ? -466 : -581);
            cardTiltRt.localScale = Vector3.one * (skip ? 1 : .64f);
            SetRadiantState(.8f, 0, 1.12f);
            if (!skip && rarity >= BlindBoxRarity.Epic) SpawnBurstSparks(rarity, BurstSparkCount);
        }

        void SkipToShowcase()
        {
            if (outcomes.Count > 0 && phase != Phase.Hidden && phase != Phase.Showcase) EnterShowcase(true);
        }

        void ShowCardIndex(int index)
        {
            if (outcomes.Count == 0) return;
            activeIndex = (index % outcomes.Count + outcomes.Count) % outcomes.Count;
            var outcome = outcomes[activeIndex];
            var entry = outcome.Entry;

            var (colA, colB) = RarityColors(entry.Rarity);
            float holoStrength = entry.Rarity switch
            {
                BlindBoxRarity.Legendary => 1.25f, BlindBoxRarity.Epic => 1.05f,
                BlindBoxRarity.Rare => .82f, _ => .52f
            };
            if (holoMat != null)
            {
                holoMat.SetColor(PropRarityA, colA);
                holoMat.SetColor(PropRarityB, colB);
                holoMat.SetFloat(PropHoloIntensity, holoStrength);
            }
            ApplyRadiantColors(entry.Rarity, entry.Rarity >= BlindBoxRarity.Epic);

            rarityBadgeText.text = $"{CosmeticBlindBoxService.RarityName(entry.Rarity)}  ·  {CosmeticBlindBoxService.RoleName(entry.Role)}";
            rarityBadgeText.color = Color.Lerp(colB, Color.white, .55f);
            itemTitleText.text = BlindBoxPreview.NameOf(store.Catalog, entry);
            itemSubText.text = entry.Kind == BlindBoxRewardKind.Suit
                ? $"套装已集齐  ·  新获得 {outcome.NewlyUnlockedClothIds.Count} 件"
                : $"{entry.Subtitle}  ·  已获得";

            pageCounterText.text = $"已获得   {activeIndex + 1} / {outcomes.Count}";
            for (int i = 0; i < chips.Count; i++)
            {
                chips[i].color = i == activeIndex ? Color.white : new Color(.67f, .67f, .8f);
                chips[i].rectTransform.localScale = Vector3.one * (i == activeIndex ? 1.08f : .90f);
            }
            equipBtn.image.sprite = load(entry.Kind switch
            {
                BlindBoxRewardKind.Mount => "btn_ride",
                BlindBoxRewardKind.QiqiForm => "btn_follow",
                _ => "btn_equip"
            });
            equipBtn.interactable = true;

            cardPreview.ShowReward(outcome);
        }

        void RebuildCarouselStrip()
        {
            foreach (var chip in chips) Destroy(chip.gameObject);
            chips.Clear();
            if (outcomes.Count <= 1) return;
            float x = 600 - 48 * outcomes.Count;
            for (int i = 0; i < outcomes.Count; i++)
            {
                int index = i;
                var rt = Node(carouselRow, $"Prize_{i}", 0, 0, 88, 88);
                rt.pivot = Vector2.one * .5f;
                rt.anchoredPosition = new Vector2(x + 48 + i * 96, -46);
                var image = rt.gameObject.AddComponent<Image>();
                image.sprite = load("prize");
                chips.Add(image);
                new BlindBoxPreview(store, rt, new Rect(9, 9, 70, 70)).ShowReward(outcomes[i]);
                var button = rt.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.onClick.AddListener(() => ShowCardIndex(index));
            }
        }

        void OnEquipClicked()
        {
            if (activeIndex < 0 || activeIndex >= outcomes.Count) return;
            var entry = outcomes[activeIndex].Entry;
            if (onEquipRequested != null && onEquipRequested(entry))
            {
                equipBtn.image.sprite = load("btn_used");
                equipBtn.interactable = false;
            }
        }

        Vector2 ComputeNormalizedMouseTilt()
        {
            if (Screen.width <= 0 || Screen.height <= 0) return Vector2.zero;
            float nx = (Input.mousePosition.x / Screen.width - 0.5f) * 2f;
            float ny = (Input.mousePosition.y / Screen.height - 0.5f) * 2f;
            return new Vector2(Mathf.Clamp(nx, -1f, 1f), Mathf.Clamp(ny, -1f, 1f));
        }

        void SetRadiantState(float intensity, float burst, float haloScale)
        {
            if (radiantMat != null)
            {
                radiantMat.SetFloat(PropIntensity, intensity);
                radiantMat.SetFloat(PropBurst, burst);
                radiantMat.SetFloat(PropHaloScale, haloScale);
            }
            radiantBurstImg.color = new Color(1f, 1f, 1f, Mathf.Clamp01(intensity));
        }

        void ApplyRadiantColors(BlindBoxRarity rarity, bool critGold)
        {
            if (radiantMat == null) return;
            var (a, b) = RarityColors(rarity);
            if (critGold && rarity == BlindBoxRarity.Legendary)
            {
                radiantMat.SetColor(PropCoreColor, new Color(1f, 0.98f, 0.84f, 1f));
                radiantMat.SetColor(PropRayColor, new Color(1f, 0.78f, 0.18f, 1f));
                radiantMat.SetColor(PropAccentColor, new Color(1f, 0.48f, 0.82f, 1f));
            }
            else
            {
                radiantMat.SetColor(PropCoreColor, Color.Lerp(Color.white, b, 0.35f));
                radiantMat.SetColor(PropRayColor, a * 1.45f);
                radiantMat.SetColor(PropAccentColor, b);
            }
        }

        static (Color a, Color b) RarityColors(BlindBoxRarity r) => r switch
        {
            BlindBoxRarity.Legendary => (new Color(0.45f, 0.24f, 0.05f), new Color(1.00f, 0.84f, 0.24f)),
            BlindBoxRarity.Epic => (new Color(.72f, .21f, .04f), new Color(1f, .55f, .15f)),
            BlindBoxRarity.Rare => (new Color(0.22f, 0.14f, 0.58f), new Color(0.72f, 0.48f, 1.00f)),
            _ => (new Color(0.10f, 0.26f, 0.56f), new Color(0.42f, 0.84f, 1.00f))
        };

        void SpawnParticlePool()
        {
            for (int i = 0; i < AmbientStarCount; i++)
            {
                var rt = Node(ambientLayer, $"Amb_{i}", 0, 0, 26, 26);
                rt.pivot = new Vector2(0.5f, 0.5f);
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = i % 3 == 0 ? diamondStarSprite : softCircleSprite;
                img.raycastTarget = false;
                sparks.Add(new SparkParticle { Rt = rt, Img = img, Ambient = true });
            }
            for (int i = 0; i < BurstSparkCount; i++)
            {
                var rt = Node(burstLayer, $"Brst_{i}", 0, 0, 34, 34);
                rt.pivot = new Vector2(0.5f, 0.5f);
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = i % 2 == 0 ? diamondStarSprite : load("spark");
                img.color = Color.clear;
                img.raycastTarget = false;
                sparks.Add(new SparkParticle { Rt = rt, Img = img, Ambient = false, Age = 99f, Life = 1f });
            }
        }

        void ResetAmbientStars()
        {
            for (int i = 0; i < sparks.Count; i++)
            {
                var s = sparks[i];
                if (!s.Ambient) { s.Age = 99f; s.Img.color = Color.clear; continue; }
                s.Pos = new Vector2(UnityEngine.Random.Range(80f, 1840f), -UnityEngine.Random.Range(60f, 1080f));
                s.Vel = new Vector2(UnityEngine.Random.Range(-18f, 18f), UnityEngine.Random.Range(28f, 82f));
                s.BaseScale = UnityEngine.Random.Range(0.35f, 1.15f);
                s.Spin = UnityEngine.Random.Range(-90f, 90f);
                s.Age = UnityEngine.Random.Range(0f, 3f);
                s.Life = UnityEngine.Random.Range(2.4f, 5.2f);
            }
        }

        void SpawnBurstSparks(BlindBoxRarity rarity, int count)
        {
            var (_, colB) = RarityColors(rarity);
            int spawned = 0;
            for (int i = 0; i < sparks.Count && spawned < count; i++)
            {
                var s = sparks[i];
                if (s.Ambient) continue;
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float spd = UnityEngine.Random.Range(530f, 1500f);
                s.Pos = new Vector2(960f, -530f);
                s.Vel = new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd);
                s.Drag = UnityEngine.Random.Range(1.0f, 1.75f);
                s.Gravity = UnityEngine.Random.Range(-180f, -420f);
                s.BaseScale = UnityEngine.Random.Range(0.55f, 1.65f);
                s.Spin = UnityEngine.Random.Range(-260f, 260f);
                s.Age = 0f;
                s.Life = UnityEngine.Random.Range(0.75f, 1.55f);
                s.Img.color = Color.Lerp(Color.white, colB, UnityEngine.Random.Range(0.25f, 0.95f));
                spawned++;
            }
        }

        void UpdateParticles(float dt)
        {
            for (int i = 0; i < sparks.Count; i++)
            {
                var s = sparks[i];
                if (s.Ambient)
                {
                    s.Age += dt;
                    s.Pos += s.Vel * dt;
                    if (s.Pos.y > 40f) s.Pos = new Vector2(UnityEngine.Random.Range(80f, 1840f), -1140f);
                    float tw = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(s.Age * 2.2f + i));
                    s.Rt.anchoredPosition = s.Pos;
                    s.Rt.localScale = Vector3.one * (s.BaseScale * (0.7f + 0.3f * tw));
                    s.Rt.localEulerAngles = new Vector3(0, 0, s.Age * s.Spin);
                    s.Img.color = new Color(1f, 0.95f, 0.72f, tw * 0.65f);
                }
                else if (s.Age < s.Life)
                {
                    s.Age += dt;
                    float u = Mathf.Clamp01(s.Age / s.Life);
                    s.Vel *= Mathf.Exp(-s.Drag * dt);
                    s.Vel.y += s.Gravity * dt;
                    s.Pos += s.Vel * dt;
                    s.Rt.anchoredPosition = s.Pos;
                    float sc = s.BaseScale * (1f - u * 0.65f);
                    s.Rt.localScale = new Vector3(sc, sc, 1f);
                    s.Rt.localEulerAngles = new Vector3(0, 0, s.Age * s.Spin);
                    var c = s.Img.color;
                    s.Img.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(1f - u * u));
                }
                else if (s.Img.color.a > 0f)
                {
                    s.Img.color = Color.clear;
                }
            }
        }

        TMP_Text MakeLabel(Transform parent, string text, float x, float y, float w, float h, float size,
            Color color, TextAlignmentOptions align, bool bold)
        {
            var rt = Node(parent, "Text", x, y, w, h);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = cnFont;
            t.text = text;
            t.enableWordWrapping = false;
            t.enableAutoSizing = true;
            t.fontSizeMin = size * .65f;
            t.fontSizeMax = size;
            RuntimeChineseFont.ApplyCrispStyle(t, useBoldFace: bold, withOutline: true,
                outlineColor: new Color32(42, 21, 75, 255), outlineWidth: .065f, withShadow: false);
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            return t;
        }
    }
}
