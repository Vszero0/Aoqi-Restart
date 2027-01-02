using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Honor-of-Kings 珍品无双-inspired 4-Act Starlight Blind Box Cinematic & 3D Holographic Foil Showcase Overlay:
    ///   Act 1: Velvet starfield + astrolabe volumetric God Rays + clicked box flies into center stage.
    ///   Act 2: Interactive swipe/click seal break + dramatic Gold Crit Color-Shift fakeout for Epic/Legendary prizes!
    ///   Act 3: 4-petal radiant box bloom + expanding chromatic shockwave + radial spark cascade + camera micro-shake.
    ///   Act 4: 3D mouse-tilting iridescent Holographic Foil Showcase Card displaying the player's own live HD
    ///          `skinviews/` paperdoll wearing the won cosmetic + one-click 「✨ 立即换装」 + multi-draw carousel.
    /// </summary>
    public sealed class CosmeticBlindBoxRevealOverlay : MonoBehaviour
    {
        enum Phase { Hidden, FlyIn, WaitBreak, Breaking, Blooming, Showcase }

        sealed class SparkParticle
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Pos, Vel;
            public float Age, Life, BaseScale, Spin, Drag, Gravity;
            public bool Ambient;
        }

        const int AmbientStarCount = 34;
        const int BurstSparkCount = 44;

        RectTransform root, shakeRoot, ambientLayer, burstLayer, petalsLayer, boxStageRt, cardTiltRt, carouselRow;
        RectTransform avatarStageRt;
        Image backdropImg, radiantBurstImg, whiteFlashImg, flyingBoxImg, swipeHintGlowImg, cardFoilImg, qiqiOrMountImg;
        readonly Image[] avatarLayers = new Image[63];
        readonly RectTransform[] petals = new RectTransform[4];
        readonly Image[] petalImgs = new Image[4];
        readonly List<SparkParticle> sparks = new();

        TMP_Text promptText, critBannerText, rarityBadgeText, itemTitleText, itemSubText, equipBtnText, pageCounterText;
        Button skipBtn, equipBtn, closeBtn, prevBtn, nextBtn;
        Material radiantMat, holoMat;
        Sprite softCircleSprite, diamondStarSprite, boxClosedSprite;

        PaperdollAssetStore store;
        TMP_FontAsset cnFont;
        Func<PlayerSaveProfile> getSave;
        Func<BlindBoxPoolEntry, bool> onEquipRequested;
        Action onFinished;

        Phase phase = Phase.Hidden;
        float phaseTime, totalTime;
        Vector2 startStagePos;
        List<BlindBoxDrawOutcome> outcomes = new();
        int activeIndex;
        bool critTriggered, swiping;
        Vector2 swipeStart;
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
            Sprite boxClosed, Func<PlayerSaveProfile> saveGetter, Func<BlindBoxPoolEntry, bool> equipHandler,
            Action finishedCallback)
        {
            store = assetStore;
            cnFont = font;
            boxClosedSprite = boxClosed;
            getSave = saveGetter;
            onEquipRequested = equipHandler;
            onFinished = finishedCallback;
            BuildIfNeeded(parentStage);
        }

        void OnDestroy()
        {
            if (radiantMat != null) Destroy(radiantMat);
            if (holoMat != null) Destroy(holoMat);
            if (softCircleSprite != null) { Destroy(softCircleSprite.texture); Destroy(softCircleSprite); }
            if (diamondStarSprite != null) { Destroy(diamondStarSprite.texture); Destroy(diamondStarSprite); }
        }

        void BuildIfNeeded(RectTransform parentStage)
        {
            if (root != null || parentStage == null) return;
            BuildProceduralSprites();

            var radShader = Resources.Load<Shader>("Shaders/UIRadiantBurst") ?? Shader.Find("Aoqi/UIRadiantBurst");
            if (radShader != null) radiantMat = new Material(radShader);
            var holoShader = Resources.Load<Shader>("Shaders/UIHolographicFoil") ?? Shader.Find("Aoqi/UIHolographicFoil");
            if (holoShader != null) holoMat = new Material(holoShader);

            root = Node(parentStage, "StarlightBlindBoxReveal", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);

            // Click/swipe interceptor covers full screen
            backdropImg = root.gameObject.AddComponent<Image>();
            backdropImg.color = new Color(0.02f, 0.04f, 0.11f, 0f);
            backdropImg.raycastTarget = true;

            var trig = root.gameObject.AddComponent<EventTrigger>();
            AddTrigger(trig, EventTriggerType.PointerDown, d => OnStagePointerDown((PointerEventData)d));
            AddTrigger(trig, EventTriggerType.Drag, d => OnStageDrag((PointerEventData)d));
            AddTrigger(trig, EventTriggerType.PointerUp, d => OnStagePointerUp((PointerEventData)d));

            shakeRoot = Node(root, "ShakeRoot", 0, 0, 1920, 1120);
            ambientLayer = Node(shakeRoot, "AmbientStardust", 0, 0, 1920, 1120);

            // Volumetric God Rays + Astrolabe Halo + Shockwave layer
            var radRt = Node(shakeRoot, "RadiantBurst", 960 - 760, 560 - 760, 1520, 1520);
            radiantBurstImg = radRt.gameObject.AddComponent<Image>();
            radiantBurstImg.sprite = softCircleSprite;
            radiantBurstImg.raycastTarget = false;
            if (radiantMat != null) radiantBurstImg.material = radiantMat;

            // 4-Petal Box Bloom Shards
            petalsLayer = Node(shakeRoot, "BoxPetals", 0, 0, 1920, 1120);
            for (int i = 0; i < 4; i++)
            {
                var prt = Node(petalsLayer, $"Petal_{i}", 960 - 80, 560 - 80, 160, 160);
                prt.pivot = new Vector2(0.5f, 0.5f);
                var pimg = prt.gameObject.AddComponent<Image>();
                pimg.sprite = diamondStarSprite;
                pimg.color = Color.clear;
                pimg.raycastTarget = false;
                petals[i] = prt;
                petalImgs[i] = pimg;
            }

            // Flying Mystery Box stage
            boxStageRt = Node(shakeRoot, "FlyingBox", 960 - 90, 560 - 90, 180, 180);
            boxStageRt.pivot = new Vector2(0.5f, 0.5f);
            flyingBoxImg = boxStageRt.gameObject.AddComponent<Image>();
            flyingBoxImg.sprite = boxClosedSprite;
            flyingBoxImg.preserveAspect = true;
            flyingBoxImg.raycastTarget = false;

            // Golden ribbon seal glow line across box during WaitBreak
            var ribbonRt = Node(boxStageRt, "SwipeRibbonGlow", -30, 82, 240, 18);
            swipeHintGlowImg = ribbonRt.gameObject.AddComponent<Image>();
            swipeHintGlowImg.sprite = softCircleSprite;
            swipeHintGlowImg.color = new Color(1f, 0.92f, 0.52f, 0f);
            swipeHintGlowImg.raycastTarget = false;

            // Radial burst sparks layer
            burstLayer = Node(shakeRoot, "BurstSparks", 0, 0, 1920, 1120);
            SpawnParticlePool();

            // Dramatic Gold Crit Banner ("★ 珍品降临 · 金光暴击 ★")
            critBannerText = MakeLabel(shakeRoot, "★ 珍品降临 · 金光暴击 ★", 410, 152, 1100, 96, 54,
                new Color(1f, 0.94f, 0.55f), TextAlignmentOptions.Center, true);
            critBannerText.outlineColor = new Color32(138, 62, 0, 255);
            critBannerText.outlineWidth = 0.28f;
            critBannerText.gameObject.SetActive(false);

            // Interactive swipe/click prompt
            promptText = MakeLabel(shakeRoot, "✦ 横划盲盒封条 或 点击屏幕 破封开启 ✦", 460, 845, 1000, 64, 30,
                new Color(1f, 0.95f, 0.72f), TextAlignmentOptions.Center, true);
            promptText.outlineColor = new Color32(18, 28, 56, 255);
            promptText.outlineWidth = 0.22f;

            // Act 4: 3D Mouse-Tilting Holographic Foil Showcase Card
            BuildHolographicCard();

            // Full-screen incandescent burst flash overlay
            var flashRt = Node(root, "WhiteFlash", 0, 0, 1920, 1120);
            whiteFlashImg = flashRt.gameObject.AddComponent<Image>();
            whiteFlashImg.color = new Color(1f, 0.98f, 0.88f, 0f);
            whiteFlashImg.raycastTarget = false;

            // Top-right Skip button (always available during Acts 1-3!)
            var skipRt = Node(root, "BtnSkip", 1684, 36, 194, 62);
            var skipBg = skipRt.gameObject.AddComponent<Image>();
            skipBg.color = new Color(0.08f, 0.14f, 0.26f, 0.78f);
            MakeLabel(skipRt, "跳过演出 ≫", 0, 0, 194, 62, 24, new Color(0.92f, 0.96f, 1f), TextAlignmentOptions.Center, true);
            skipBtn = skipRt.gameObject.AddComponent<Button>();
            skipBtn.targetGraphic = skipBg;
            skipBtn.onClick.AddListener(SkipToShowcase);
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

            // Top rarity crown ribbon inside card
            var crownBg = Node(cardTiltRt, "RarityCrown", 60, 26, 420, 52);
            crownBg.gameObject.AddComponent<Image>().color = new Color(0.04f, 0.09f, 0.22f, 0.72f);
            rarityBadgeText = MakeLabel(crownBg, "★ 珍品传世 · 完整套装 ★", 0, 0, 420, 52, 26,
                new Color(1f, 0.92f, 0.45f), TextAlignmentOptions.Center, true);

            // Inner character showcase viewport (clipped cleanly inside card!)
            var vp = Node(cardTiltRt, "ShowcaseViewport", 30, 86, 480, 492);
            vp.gameObject.AddComponent<RectMask2D>();
            var vpBg = vp.gameObject.AddComponent<Image>();
            vpBg.color = new Color(0.05f, 0.12f, 0.26f, 0.34f);
            vpBg.raycastTarget = false;

            // Soft star pedestal under paperdoll feet
            var ped = Node(vp, "PedestalGlow", 90, 366, 300, 90);
            var pedImg = ped.gameObject.AddComponent<Image>();
            pedImg.sprite = softCircleSprite;
            pedImg.color = new Color(0.72f, 0.92f, 1f, 0.48f);
            pedImg.raycastTarget = false;

            // Live HD 2x MSAA vector paperdoll container (foot anchor centered at (240, 412))
            avatarStageRt = Node(vp, "CardAvatarAnchor", 240, 412, 0, 0);
            for (int pos = 62; pos >= 0; pos--)
            {
                var lrt = Node(avatarStageRt, $"L_{pos:D2}", 0, 0, 0, 0);
                lrt.pivot = new Vector2(0f, 1f);
                var limg = lrt.gameObject.AddComponent<Image>();
                limg.raycastTarget = false;
                limg.enabled = false;
                avatarLayers[pos] = limg;
            }

            // Dedicated image for standalone Qiqi/Mount card preview when appropriate
            var qmRt = Node(vp, "QiqiOrMountArt", 60, 46, 360, 390);
            qiqiOrMountImg = qmRt.gameObject.AddComponent<Image>();
            qiqiOrMountImg.preserveAspect = true;
            qiqiOrMountImg.raycastTarget = false;
            qiqiOrMountImg.enabled = false;

            // Bottom title plate inside card
            var plate = Node(cardTiltRt, "TitlePlate", 28, 586, 484, 112);
            plate.gameObject.AddComponent<Image>().color = new Color(0.04f, 0.09f, 0.20f, 0.78f);
            itemTitleText = MakeLabel(plate, "装扮名称", 16, 8, 452, 50, 32, Color.white, TextAlignmentOptions.Center, true);
            itemSubText = MakeLabel(plate, "已永久解锁收入衣柜", 16, 58, 452, 42, 21, new Color(0.78f, 0.93f, 1f), TextAlignmentOptions.Center, false);

            // Multi-draw Prev/Next arrows beside the card
            var pRt = Node(shakeRoot, "BtnPrevCard", 560, 424, 78, 86);
            var pImg = pRt.gameObject.AddComponent<Image>();
            pImg.color = new Color(0.09f, 0.19f, 0.38f, 0.85f);
            MakeLabel(pRt, "‹", 0, 0, 78, 86, 54, Color.white, TextAlignmentOptions.Center, true);
            prevBtn = pRt.gameObject.AddComponent<Button>();
            prevBtn.targetGraphic = pImg;
            prevBtn.onClick.AddListener(() => ShowCardIndex(activeIndex - 1));

            var nRt = Node(shakeRoot, "BtnNextCard", 1282, 424, 78, 86);
            var nImg = nRt.gameObject.AddComponent<Image>();
            nImg.color = new Color(0.09f, 0.19f, 0.38f, 0.85f);
            MakeLabel(nRt, "›", 0, 0, 78, 86, 54, Color.white, TextAlignmentOptions.Center, true);
            nextBtn = nRt.gameObject.AddComponent<Button>();
            nextBtn.targetGraphic = nImg;
            nextBtn.onClick.AddListener(() => ShowCardIndex(activeIndex + 1));

            // Multi-draw pill strip (bottom)
            pageCounterText = MakeLabel(shakeRoot, "", 760, 840, 400, 38, 22, new Color(1f, 0.94f, 0.65f), TextAlignmentOptions.Center, true);
            carouselRow = Node(shakeRoot, "CarouselRow", 360, 882, 1200, 68);

            // Action buttons beneath the card: 「✨ 立即换装」 & 「收下奖励」
            var eqRt = Node(shakeRoot, "BtnEquipNow", 666, 974, 274, 74);
            var eqImg = eqRt.gameObject.AddComponent<Image>();
            eqImg.color = new Color(0.96f, 0.62f, 0.10f, 1f);
            equipBtnText = MakeLabel(eqRt, "✨ 立即换装", 0, 0, 274, 74, 28, Color.white, TextAlignmentOptions.Center, true);
            equipBtn = eqRt.gameObject.AddComponent<Button>();
            equipBtn.targetGraphic = eqImg;
            equipBtn.onClick.AddListener(OnEquipClicked);
            OfficialUiHoverManager.AttachJuicyButton(equipBtn, 1.07f, 0.96f, 2f, null, centerPivot: true, brightOnHover: true, preserveAspect: false);

            var clRt = Node(shakeRoot, "BtnAcceptClose", 980, 974, 274, 74);
            var clImg = clRt.gameObject.AddComponent<Image>();
            clImg.color = new Color(0.18f, 0.56f, 0.96f, 1f);
            MakeLabel(clRt, "收下奖励", 0, 0, 274, 74, 28, Color.white, TextAlignmentOptions.Center, true);
            closeBtn = clRt.gameObject.AddComponent<Button>();
            closeBtn.targetGraphic = clImg;
            closeBtn.onClick.AddListener(Close);
            OfficialUiHoverManager.AttachJuicyButton(closeBtn, 1.07f, 0.96f, 2f, null, centerPivot: true, brightOnHover: true, preserveAspect: false);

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

        public void PlayReveal(List<BlindBoxDrawOutcome> drawOutcomes, Vector2 boxStartStageTopLeft)
        {
            if (root == null || drawOutcomes == null || drawOutcomes.Count == 0) return;
            outcomes = drawOutcomes;
            activeIndex = 0;
            startStagePos = new Vector2(boxStartStageTopLeft.x, -boxStartStageTopLeft.y);
            phase = Phase.FlyIn;
            phaseTime = 0f;
            totalTime = 0f;
            critTriggered = false;
            currentTilt = Vector2.zero;

            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            SetShowcaseControlsActive(false);
            critBannerText.gameObject.SetActive(false);
            promptText.gameObject.SetActive(false);
            skipBtn.gameObject.SetActive(true);
            boxStageRt.gameObject.SetActive(true);
            boxStageRt.anchoredPosition = startStagePos;
            boxStageRt.localScale = Vector3.one;
            boxStageRt.localEulerAngles = Vector3.zero;
            flyingBoxImg.color = Color.white;
            swipeHintGlowImg.color = new Color(1f, 0.92f, 0.52f, 0f);
            whiteFlashImg.color = new Color(1f, 0.98f, 0.88f, 0f);
            shakeRoot.anchoredPosition = Vector2.zero;
            for (int i = 0; i < 4; i++) petalImgs[i].color = Color.clear;

            // Start with cool sapphire-amethyst anticipation colors (so Epic/Legendary Gold Crit hits hard!)
            ApplyRadiantColors(BlindBoxRarity.Normal, false);
            ResetAmbientStars();
        }

        public void Close()
        {
            if (phase == Phase.Hidden) return;
            phase = Phase.Hidden;
            root.gameObject.SetActive(false);
            onFinished?.Invoke();
        }

        public bool TryHandleEscape()
        {
            if (!IsActive) return false;
            if (phase == Phase.Showcase) Close();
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

            var topRarity = outcomes[0].Entry.Rarity;
            bool hasGoldCrit = topRarity >= BlindBoxRarity.Epic;

            switch (phase)
            {
                case Phase.FlyIn:
                {
                    float u = Mathf.Clamp01(phaseTime / 0.56f);
                    float ease = 1f - Mathf.Pow(1f - u, 3f);
                    backdropImg.color = new Color(0.02f, 0.04f, 0.11f, Mathf.Lerp(0f, 0.88f, ease));
                    var target = new Vector2(960f, -530f);
                    Vector2 pos = Vector2.Lerp(startStagePos, target, ease);
                    pos.y += Mathf.Sin(u * Mathf.PI) * 90f; // Graceful parabolic loft
                    boxStageRt.anchoredPosition = pos;
                    float sc = Mathf.Lerp(1.0f, 2.35f, ease);
                    boxStageRt.localScale = new Vector3(sc, sc, 1f);
                    boxStageRt.localEulerAngles = new Vector3(0, 0, Mathf.Sin(u * Mathf.PI) * -10f);
                    SetRadiantState(Mathf.Lerp(0.05f, 0.72f, ease), 0f, Mathf.Lerp(0.45f, 0.85f, ease));
                    if (u >= 1f)
                    {
                        phase = Phase.WaitBreak;
                        phaseTime = 0f;
                        promptText.gameObject.SetActive(true);
                    }
                    break;
                }
                case Phase.WaitBreak:
                {
                    float bob = Mathf.Sin(totalTime * 3.4f) * 10f;
                    boxStageRt.anchoredPosition = new Vector2(960f, -530f + bob);
                    float pulse = 2.35f + 0.06f * Mathf.Sin(totalTime * 4.5f);
                    boxStageRt.localScale = new Vector3(pulse, pulse, 1f);
                    boxStageRt.localEulerAngles = new Vector3(0, 0, Mathf.Sin(totalTime * 2.2f) * 3.5f);
                    swipeHintGlowImg.color = new Color(1f, 0.94f, 0.58f, 0.35f + 0.40f * Mathf.Sin(totalTime * 5.0f));
                    promptText.alpha = 0.65f + 0.35f * Mathf.Sin(totalTime * 4.0f);
                    SetRadiantState(0.75f + 0.15f * Mathf.Sin(totalTime * 3.0f), 0f, 0.88f);
                    break;
                }
                case Phase.Breaking:
                {
                    // 0..0.42s: sapphire/violet charge tremble; 0.42s: GOLD CRIT FAKEOUT if Epic/Legendary!
                    float dur = hasGoldCrit ? 0.96f : 0.62f;
                    float u = Mathf.Clamp01(phaseTime / dur);
                    if (hasGoldCrit && !critTriggered && phaseTime >= 0.40f)
                    {
                        critTriggered = true;
                        ApplyRadiantColors(topRarity, true);
                        critBannerText.text = topRarity == BlindBoxRarity.Legendary
                            ? "★ 珍品传世 · 极光圣金降临 ★"
                            : "◆ 典藏稀世 · 幻彩流金暴击 ◆";
                        critBannerText.gameObject.SetActive(true);
                        whiteFlashImg.color = new Color(1f, 0.94f, 0.58f, 0.58f);
                        SpawnBurstSparks(topRarity, 20);
                    }
                    else if (!hasGoldCrit && phaseTime >= 0.25f)
                    {
                        ApplyRadiantColors(topRarity, false);
                    }

                    // Fade any crit flash quickly
                    if (whiteFlashImg.color.a > 0f)
                        whiteFlashImg.color = new Color(1f, 0.95f, 0.68f, Mathf.Max(0f, whiteFlashImg.color.a - dt * 2.8f));

                    // High-frequency energy vibration + scale compression before explosion
                    float shakeMag = Mathf.Lerp(4f, 22f, u);
                    boxStageRt.anchoredPosition = new Vector2(960f + Mathf.Sin(phaseTime * 72f) * shakeMag, -530f + Mathf.Cos(phaseTime * 64f) * shakeMag * 0.6f);
                    float sc = Mathf.Lerp(2.35f, 2.75f, u) - Mathf.Sin(u * Mathf.PI) * 0.18f;
                    boxStageRt.localScale = new Vector3(sc, sc, 1f);
                    SetRadiantState(Mathf.Lerp(0.85f, 2.15f, u), 0f, Mathf.Lerp(0.9f, 1.35f, u));
                    if (critBannerText.gameObject.activeSelf)
                    {
                        float bSc = 1.0f + 0.08f * Mathf.Sin(phaseTime * 16f);
                        critBannerText.transform.localScale = new Vector3(bSc, bSc, 1f);
                    }

                    if (u >= 1f) EnterBlooming();
                    break;
                }
                case Phase.Blooming:
                {
                    float u = Mathf.Clamp01(phaseTime / 0.62f);
                    // Expanding chromatic shockwave + white-gold bloom wash
                    SetRadiantState(Mathf.Lerp(2.3f, 1.25f, u), u * 1.18f, Mathf.Lerp(1.35f, 1.10f, u));
                    float flashAlpha = u < 0.25f ? Mathf.Lerp(0.92f, 0.72f, u / 0.25f) : Mathf.Lerp(0.72f, 0f, (u - 0.25f) / 0.75f);
                    whiteFlashImg.color = new Color(1f, 0.97f, 0.84f, flashAlpha);

                    // Camera micro-shake decaying rapidly
                    float camShake = (1f - u) * (1f - u) * (hasGoldCrit ? 22f : 11f);
                    shakeRoot.anchoredPosition = new Vector2(Mathf.Sin(phaseTime * 88f) * camShake, Mathf.Cos(phaseTime * 74f) * camShake);

                    // 4 glowing petals unfurl diagonally outward
                    Vector2[] dirs = { new(-1, 1), new(1, 1), new(-1, -1), new(1, -1) };
                    for (int i = 0; i < 4; i++)
                    {
                        float ease = 1f - Mathf.Pow(1f - u, 3f);
                        petals[i].anchoredPosition = new Vector2(960f, -530f) + dirs[i] * (ease * 420f);
                        petals[i].localEulerAngles = new Vector3(0, 0, ease * (i % 2 == 0 ? 145f : -145f));
                        float psc = Mathf.Lerp(0.8f, 2.2f, ease);
                        petals[i].localScale = new Vector3(psc, psc, 1f);
                        var pc = petalImgs[i].color;
                        petalImgs[i].color = new Color(pc.r, pc.g, pc.b, Mathf.Clamp01(1f - u * 1.15f));
                    }

                    if (u >= 1f) EnterShowcase();
                    break;
                }
                case Phase.Showcase:
                {
                    shakeRoot.anchoredPosition = Vector2.zero;
                    whiteFlashImg.color = new Color(1f, 0.97f, 0.84f, Mathf.Max(0f, whiteFlashImg.color.a - dt * 3f));
                    SetRadiantState(0.92f + 0.16f * Mathf.Sin(totalTime * 2.2f), 0f, 1.12f);

                    // Smooth card entrance pop + live 3D mouse-tracking holographic tilt!
                    float pop = Mathf.Clamp01(phaseTime / 0.34f);
                    float popEase = 1f - Mathf.Pow(1f - pop, 3f);
                    float cardScale = Mathf.Lerp(0.76f, 1.0f, popEase);
                    cardTiltRt.localScale = new Vector3(cardScale, cardScale, 1f);

                    Vector2 targetTilt = ComputeNormalizedMouseTilt();
                    currentTilt = Vector2.Lerp(currentTilt, targetTilt, dt * 8.5f);
                    cardTiltRt.localEulerAngles = new Vector3(-currentTilt.y * 12f, currentTilt.x * 14f, currentTilt.x * -1.8f);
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

        void TriggerBreak()
        {
            if (phase != Phase.WaitBreak) return;
            phase = Phase.Breaking;
            phaseTime = 0f;
            promptText.gameObject.SetActive(false);
            swipeHintGlowImg.color = Color.clear;
        }

        void EnterBlooming()
        {
            phase = Phase.Blooming;
            phaseTime = 0f;
            boxStageRt.gameObject.SetActive(false);
            var topRarity = outcomes[0].Entry.Rarity;
            Color petalTint = RarityColors(topRarity).b;
            for (int i = 0; i < 4; i++)
            {
                petals[i].anchoredPosition = new Vector2(960f, -530f);
                petalImgs[i].color = petalTint;
            }
            SpawnBurstSparks(topRarity, BurstSparkCount);
        }

        void EnterShowcase()
        {
            phase = Phase.Showcase;
            phaseTime = 0f;
            boxStageRt.gameObject.SetActive(false);
            promptText.gameObject.SetActive(false);
            critBannerText.gameObject.SetActive(false);
            skipBtn.gameObject.SetActive(false);
            backdropImg.color = new Color(0.02f, 0.04f, 0.11f, 0.90f);
            SetShowcaseControlsActive(true);
            RebuildCarouselStrip();
            ShowCardIndex(0);
        }

        void SkipToShowcase()
        {
            if (phase == Phase.Hidden || phase == Phase.Showcase) return;
            ApplyRadiantColors(outcomes[0].Entry.Rarity, outcomes[0].Entry.Rarity >= BlindBoxRarity.Epic);
            whiteFlashImg.color = new Color(1f, 0.98f, 0.88f, 0.35f);
            EnterShowcase();
        }

        void ShowCardIndex(int index)
        {
            if (outcomes.Count == 0) return;
            activeIndex = (index % outcomes.Count + outcomes.Count) % outcomes.Count;
            var outcome = outcomes[activeIndex];
            var entry = outcome.Entry;

            var (colA, colB, holoStrength, crownLabel) = RarityStyle(entry.Rarity, entry.Kind);
            if (holoMat != null)
            {
                holoMat.SetColor(PropRarityA, colA);
                holoMat.SetColor(PropRarityB, colB);
                holoMat.SetFloat(PropHoloIntensity, holoStrength);
            }
            ApplyRadiantColors(entry.Rarity, entry.Rarity >= BlindBoxRarity.Epic);

            rarityBadgeText.text = crownLabel;
            rarityBadgeText.color = colB;
            itemTitleText.text = entry.DisplayName;
            itemSubText.text = $"{entry.Subtitle}  ·  已永久解锁收入衣柜";

            if (pageCounterText != null)
                pageCounterText.text = $"第 {activeIndex + 1} / {outcomes.Count} 件获得奖励";

            equipBtnText.text = "✨ 立即换装";
            equipBtn.interactable = true;

            RenderEntryInsideCard(entry);
        }

        void RenderEntryInsideCard(BlindBoxPoolEntry entry)
        {
            for (int i = 0; i < 63; i++) avatarLayers[i].enabled = false;
            qiqiOrMountImg.enabled = false;

            var save = getSave?.Invoke();
            var catalog = store?.Catalog;
            if (save == null || catalog == null) return;

            if (entry.Kind == BlindBoxRewardKind.QiqiForm)
            {
                var sp = store.Slice($"ui/collections/{entry.TargetId}.png");
                if (sp != null)
                {
                    qiqiOrMountImg.sprite = sp;
                    qiqiOrMountImg.enabled = true;
                    return;
                }
            }
            else if (entry.Kind == BlindBoxRewardKind.Mount)
            {
                var mount = catalog.V1Mounts.Find(m => m.SkinId == entry.TargetId);
                var skin = mount != null ? store.Skin(mount.SkinId) : null;
                var firstPart = skin?.Parts?.FirstOrDefault();
                var sp = firstPart != null ? store.Slice($"ui/collections/ride4x/{firstPart.No}.png") : null;
                if (sp != null)
                {
                    qiqiOrMountImg.sprite = sp;
                    qiqiOrMountImg.enabled = true;
                    return;
                }
            }

            // Suit or SingleItem -> live HD 2x MSAA pure-vector paperdoll wearing the newly won cosmetic!
            var previewClothIds = BuildPreviewOutfitIds(save, catalog, entry);
            RenderHdPaperdollToLayers(store, catalog, previewClothIds, avatarLayers, 440f, 440f);
        }

        internal static List<int> BuildPreviewOutfitIds(PlayerSaveProfile save, PaperdollCatalog catalog, BlindBoxPoolEntry entry)
        {
            var equipped = new List<int>(save.Paperdoll.EquippedClothIds);
            if (entry == null) return equipped;
            if (entry.Kind == BlindBoxRewardKind.Suit)
            {
                var suit = catalog.Suits.Find(s => s.SuitId == entry.TargetId);
                if (suit?.ItemIds != null)
                {
                    var ids = suit.ItemIds;
                    equipped.RemoveAll(old => ids.Any(nid => AvatarSlotConflicts(catalog, nid, old)));
                    foreach (int id in ids)
                        if (!equipped.Contains(id)) equipped.Add(id);
                }
            }
            else if (entry.Kind == BlindBoxRewardKind.SingleItem)
            {
                equipped.RemoveAll(old => AvatarSlotConflicts(catalog, entry.TargetId, old));
                if (!equipped.Contains(entry.TargetId)) equipped.Add(entry.TargetId);
            }
            return equipped;
        }

        static bool AvatarSlotConflicts(PaperdollCatalog catalog, int a, int b)
        {
            if (a == b) return true;
            var ia = catalog.Items.Find(i => i.Id == a);
            var ib = catalog.Items.Find(i => i.Id == b);
            return ia != null && ib != null && ia.AvatarType == ib.AvatarType;
        }

        internal static void RenderHdPaperdollToLayers(PaperdollAssetStore store, PaperdollCatalog catalog,
            IEnumerable<int> clothIds, Image[] layers, float maxWidth, float maxHeight)
        {
            for (int i = 0; i < 63; i++) layers[i].enabled = false;
            if (store == null || catalog == null) return;

            var svMetas = new PaperdollSkinViewMeta[63];
            var svParts = new PaperdollSkinViewPart[63];
            foreach (int id in catalog.BaseClassic.Values.Concat(clothIds))
            {
                if (id == 2) continue;
                var sv = store.SkinView(id);
                if (sv?.Parts == null) continue;
                foreach (var p in sv.Parts)
                {
                    if (p.Pos >= 0 && p.Pos < 63)
                    {
                        svMetas[p.Pos] = sv;
                        svParts[p.Pos] = p;
                    }
                }
            }

            float minX = -60f, maxX = 60f, minY = -280f, maxY = 20f;
            for (int pos = 0; pos < 63; pos++)
            {
                var p = svParts[pos];
                if (p == null) continue;
                var sp = store.SkinViewPart(svMetas[pos], p, out var off);
                if (sp == null) continue;
                float x0 = off.x * 2f;
                float y0 = -off.y * 2f;
                minX = Mathf.Min(minX, x0);
                maxX = Mathf.Max(maxX, x0 + sp.rect.width);
                minY = Mathf.Min(minY, y0);
                maxY = Mathf.Max(maxY, y0 + sp.rect.height);
            }
            float wSpan = Mathf.Max(1f, maxX - minX);
            float hSpan = Mathf.Max(1f, maxY - minY);
            float scale = Mathf.Clamp(Mathf.Min(maxWidth / wSpan, maxHeight / hSpan), 0.42f, 1.0f);

            for (int pos = 0; pos < 63; pos++)
            {
                var p = svParts[pos];
                if (p == null) continue;
                var sp = store.SkinViewPart(svMetas[pos], p, out var off);
                if (sp == null) continue;
                var img = layers[pos];
                img.sprite = sp;
                img.enabled = true;
                img.rectTransform.sizeDelta = sp.rect.size * scale;
                img.rectTransform.anchoredPosition = off * (2f * scale);
            }
        }

        void RebuildCarouselStrip()
        {
            for (int i = carouselRow.childCount - 1; i >= 0; i--)
                Destroy(carouselRow.GetChild(i).gameObject);
            if (outcomes.Count <= 1) return;

            int n = outcomes.Count;
            float pillW = Mathf.Min(126f, 1140f / n - 8f);
            float totalW = n * (pillW + 8f) - 8f;
            float startX = (1200f - totalW) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                var e = outcomes[i].Entry;
                var (_, colB, _, _) = RarityStyle(e.Rarity, e.Kind);
                var rt = Node(carouselRow, $"Chip_{i}", startX + i * (pillW + 8f), 6, pillW, 54);
                var img = rt.gameObject.AddComponent<Image>();
                img.color = new Color(colB.r * 0.35f, colB.g * 0.35f, colB.b * 0.35f, 0.90f);
                string shortNm = e.DisplayName.Length > 5 ? e.DisplayName.Substring(0, 5) + "…" : e.DisplayName;
                MakeLabel(rt, shortNm, 4, 0, pillW - 8, 54, 17, Color.white, TextAlignmentOptions.Center, true);
                var btn = rt.gameObject.AddComponent<Button>();
                btn.targetGraphic = img;
                btn.onClick.AddListener(() => ShowCardIndex(idx));
            }
        }

        void OnEquipClicked()
        {
            if (activeIndex < 0 || activeIndex >= outcomes.Count) return;
            var entry = outcomes[activeIndex].Entry;
            if (onEquipRequested != null && onEquipRequested(entry))
            {
                equipBtnText.text = "✓ 已穿戴生效";
                equipBtn.interactable = false;
            }
        }

        void OnStagePointerDown(PointerEventData data)
        {
            if (phase == Phase.WaitBreak)
            {
                swiping = true;
                swipeStart = data.position;
            }
        }

        void OnStageDrag(PointerEventData data)
        {
            if (phase == Phase.WaitBreak && swiping && Vector2.Distance(data.position, swipeStart) > 48f)
            {
                swiping = false;
                TriggerBreak();
            }
        }

        void OnStagePointerUp(PointerEventData data)
        {
            if (phase == Phase.WaitBreak && swiping)
            {
                swiping = false;
                TriggerBreak();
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
            BlindBoxRarity.Epic => (new Color(0.40f, 0.14f, 0.56f), new Color(1.00f, 0.56f, 0.92f)),
            BlindBoxRarity.Rare => (new Color(0.22f, 0.14f, 0.58f), new Color(0.72f, 0.48f, 1.00f)),
            _ => (new Color(0.10f, 0.26f, 0.56f), new Color(0.42f, 0.84f, 1.00f))
        };

        static (Color a, Color b, float holo, string label) RarityStyle(BlindBoxRarity r, BlindBoxRewardKind k)
        {
            var (a, b) = RarityColors(r);
            return r switch
            {
                BlindBoxRarity.Legendary => (a, b, 1.25f, "★ 珍品传世 · 完整套装大奖 ★"),
                BlindBoxRarity.Epic => (a, b, 1.05f, k == BlindBoxRewardKind.QiqiForm ? "◆ 典藏稀世 · 奇奇形态 ◆" : "◆ 典藏稀世 · 经典坐骑 ◆"),
                BlindBoxRarity.Rare => (a, b, 0.82f, "◇ 臻彩稀有 · 飞行 / 载具 / 法阵 ◇"),
                _ => (a, b, 0.52f, "· 潮流精选 · 时尚单品 ·")
            };
        }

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
                img.sprite = i % 2 == 0 ? diamondStarSprite : softCircleSprite;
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
                float spd = UnityEngine.Random.Range(280f, 980f);
                s.Pos = new Vector2(960f, -530f);
                s.Vel = new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd);
                s.Drag = UnityEngine.Random.Range(1.4f, 2.8f);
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

        void BuildProceduralSprites()
        {
            // 1. Soft radial glow circle (64x64)
            var t1 = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var px1 = new Color[64 * 64];
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float dx = (x - 31.5f) / 31.5f, dy = (y - 31.5f) / 31.5f;
                float a = Mathf.Exp(-(dx * dx + dy * dy) * 3.8f) * Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                px1[y * 64 + x] = new Color(1f, 1f, 1f, a);
            }
            t1.SetPixels(px1); t1.Apply();
            softCircleSprite = Sprite.Create(t1, new Rect(0, 0, 64, 64), Vector2.one * 0.5f, 100f);

            // 2. Crisp 4-point diamond star sparkle (64x64)
            var t2 = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var px2 = new Color[64 * 64];
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float dx = Mathf.Abs(x - 31.5f) / 31.5f, dy = Mathf.Abs(y - 31.5f) / 31.5f;
                float cross = Mathf.Exp(-dx * 12f) * Mathf.Exp(-dy * 2.2f) + Mathf.Exp(-dy * 12f) * Mathf.Exp(-dx * 2.2f);
                float core = Mathf.Exp(-(dx * dx + dy * dy) * 14f);
                px2[y * 64 + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(cross * 0.85f + core));
            }
            t2.SetPixels(px2); t2.Apply();
            diamondStarSprite = Sprite.Create(t2, new Rect(0, 0, 64, 64), Vector2.one * 0.5f, 100f);
        }

        static void AddTrigger(EventTrigger trig, EventTriggerType type, Action<BaseEventData> cb)
        {
            var e = new EventTrigger.Entry { eventID = type };
            e.callback.AddListener(d => cb(d));
            trig.triggers.Add(e);
        }

        TMP_Text MakeLabel(Transform parent, string text, float x, float y, float w, float h, float size,
            Color color, TextAlignmentOptions align, bool bold)
        {
            var rt = Node(parent, "Text", x, y, w, h);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = cnFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.raycastTarget = false;
            return t;
        }
    }
}
