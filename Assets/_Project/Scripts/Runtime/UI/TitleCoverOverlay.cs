using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Unified full-bleed 16:9 living 2.5D parallax backdrop & Title Cover host.
    /// Supports seamless one-shot cinematic rack-focus between:
    ///   - Cover Mode (sharp P003 4-plane parallax + gleaming Logo + "重启·RESTART" + B3 minimalist star CTA)
    ///   - Save Select Mode (V1: smoothly rack-focused bokeh blur of the living parallax world, with leaves/motes & ms_login continuing!)
    /// </summary>
    public sealed partial class TitleCoverOverlay : MonoBehaviour
    {
        const string BgSkyRelPath = "ui/cover/cover_p003_bg_sky.png";
        const string MidgroundRelPath = "ui/cover/cover_p003_midground.png";
        const string ForegroundRelPath = "ui/cover/cover_p003_fg_foliage.png";
        const string MasterFallbackRelPath = "ui/cover/cover_p003_master.png";
        const string BlurredSaveBgRelPath = "ui/cover/cover_p003_blurred_save_bg.png";
        const string LogoRelPath = "ui/cover/cover_aoqi_logo.png";
        const string RestartSubRelPath = "ui/cover/cover_subtitle_restart.png";
        const string B3CtaRelPath = "ui/cover/cover_btn_enter_b3.png";
        const string ConfirmSfxRelPath = "audio/sfx/ui/confirm.wav";

        static bool hasDismissedCoverThisSession;

        CanvasGroup uiGroup;
        RectTransform stageParallaxRoot;

        RectTransform skyLayerRt;
        RectTransform midLayerRt;
        RectTransform fxLayerRt;
        RectTransform fgLayerRt;
        RectTransform blurBgRt;
        Image blurBgImg;
        Image blurTintOverlay;

        RectTransform logoRootRt;
        RectTransform logoSheenRt;
        RectTransform ctaRootRt;
        RectTransform ctaButtonRt;
        RectTransform ctaSheenRt;
        TextMeshProUGUI ctaHintLabel;
        TMP_Text muteBtnLabel;
        Image transitionFlashImg;
        GameObject pureRestoreHitArea;

        Button enterButton;
        Button muteButton;
        Button pureModeButton;
        Button settingsButton;

        Action onOpenDisplaySettings;
        Func<bool> isExternalModalOpen;
        Action<float> onSaveViewRevealProgress;
        Action<bool> onCoverModeChanged;
        TMP_FontAsset sharedFont;

        AudioSource sfxSource;
        AudioClip confirmClip;
        Coroutine sfxLoadRoutine;
        Coroutine transitionRoutine;

        readonly List<UnityEngine.Object> ownedRuntimeAssets = new List<UnityEngine.Object>();

        Vector2 smoothedPointer;
        float elapsed;
        float ctaHoverT;
        bool isCtaHovered;
        bool isCtaPressed;
        bool isTransitioning;
        bool isPureArtMode;
        float pureUiAlpha = 1f;
        bool isInCoverMode = true;
        float blurAmount; // 0 = sharp cover, 1 = bokeh-blurred V1 save backdrop

        public bool IsInCoverMode => isInCoverMode;
        public bool IsTransitioning => isTransitioning;
        public static bool ShouldShowOnTitleStart => !hasDismissedCoverThisSession;

        public static TitleCoverOverlay Create(
            Transform titleCanvasRoot,
            TMP_FontAsset cnFont,
            Action openDisplaySettingsCallback,
            Func<bool> externalModalOpenPredicate,
            Action<float> saveViewRevealProgressCb,
            Action<bool> coverModeChangedCb,
            bool startInCoverMode)
        {
            var go = new GameObject("TitleCoverOverlay", typeof(RectTransform));
            go.transform.SetParent(titleCanvasRoot, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var ctrl = go.AddComponent<TitleCoverOverlay>();
            ctrl.sharedFont = cnFont;
            ctrl.onOpenDisplaySettings = openDisplaySettingsCallback;
            ctrl.isExternalModalOpen = externalModalOpenPredicate;
            ctrl.onSaveViewRevealProgress = saveViewRevealProgressCb;
            ctrl.onCoverModeChanged = coverModeChangedCb;
            ctrl.BuildHierarchy();
            ctrl.BindEvents();

            if (startInCoverMode)
            {
                ctrl.ShowImmediateWithIntro();
            }
            else
            {
                ctrl.SetSaveModeImmediate();
            }

            return ctrl;
        }

        void OnDestroy()
        {
            if (WorldBgmPlayer.Instance != null)
                WorldBgmPlayer.Instance.OnMuteChanged -= HandleMuteChanged;

            if (sfxLoadRoutine != null) StopCoroutine(sfxLoadRoutine);
            if (transitionRoutine != null) StopCoroutine(transitionRoutine);

            for (int i = 0; i < ownedRuntimeAssets.Count; i++)
            {
                if (ownedRuntimeAssets[i] != null) Destroy(ownedRuntimeAssets[i]);
            }
            ownedRuntimeAssets.Clear();

            if (confirmClip != null)
            {
                Destroy(confirmClip);
                confirmClip = null;
            }
        }

        void BuildHierarchy()
        {
            var rootRt = GetComponent<RectTransform>();
            CreateFullImage("Backdrop", rootRt, new Color(0.18f, 0.44f, 0.72f, 1f), false);

            var clipGo = new GameObject("ParallaxClip", typeof(RectTransform), typeof(RectMask2D));
            clipGo.transform.SetParent(rootRt, false);
            var clipRt = clipGo.GetComponent<RectTransform>();
            StretchFull(clipRt);

            stageParallaxRoot = CreateRect("StageParallaxRoot", clipRt);
            StretchFull(stageParallaxRoot);

            Sprite skySp = LoadExternalSprite(BgSkyRelPath);
            Sprite midSp = LoadExternalSprite(MidgroundRelPath);
            Sprite fgSp = LoadExternalSprite(ForegroundRelPath);
            Sprite fallbackMaster = (skySp == null || midSp == null) ? LoadExternalSprite(MasterFallbackRelPath) : null;
            Sprite blurredSp = LoadExternalSprite(BlurredSaveBgRelPath);

            // Layer 0: Far Summer Sky & Sparkling Coastal Bay
            var skyImg = CreateParallaxLayerImage("Layer0_FarSkyOcean", stageParallaxRoot, skySp != null ? skySp : fallbackMaster, 1.11f);
            skyLayerRt = skyImg.rectTransform;

            // Layer 0.5: Upper-left Sun Corona + Ocean Shimmer Glints
            var farFxRoot = CreateRect("Layer0_5_FarSunAndSeaFx", stageParallaxRoot);
            StretchFull(farFxRoot);
            BuildFarSunAndSeaFx(farFxRoot);

            // Layer 1: Hero Midground (Giant Summer Tree, Picnic Meadow, XiaoNuo & 24 Pets)
            if (midSp != null)
            {
                var midImg = CreateParallaxLayerImage("Layer1_MidTreeAndHeroes", stageParallaxRoot, midSp, 1.075f);
                midLayerRt = midImg.rectTransform;
            }
            else
            {
                midLayerRt = skyLayerRt;
            }

            // Layer 1.8: Pre-baked cinema bokeh-blurred P003 layer for true one-shot rack-focus into V1 Save Screen!
            if (blurredSp != null)
            {
                blurBgImg = CreateParallaxLayerImage("Layer1_8_RackFocusBokehBg", stageParallaxRoot, blurredSp, 1.08f);
                blurBgRt = blurBgImg.rectTransform;
                blurBgImg.color = new Color(1f, 1f, 1f, 0f);
            }
            blurTintOverlay = CreateFullImage("Layer1_9_RackFocusTint", stageParallaxRoot, new Color(0.05f, 0.14f, 0.30f, 0f), false);

            // Layer 2: Volumetric God Rays, Tumbling Summer Leaves, Golden Sunlit Pollen Motes (stays alive in BOTH Cover & Save modes!)
            fxLayerRt = CreateRect("Layer2_AtmosphericVfx", stageParallaxRoot);
            StretchFull(fxLayerRt);
            BuildForegroundAtmosphericFx(fxLayerRt);

            // Layer 3: Near Foreground Sunlit Swaying Canopy Leaves
            if (fgSp != null)
            {
                var fgImg = CreateParallaxLayerImage("Layer3_NearForegroundFoliage", stageParallaxRoot, fgSp, 1.125f);
                fgLayerRt = fgImg.rectTransform;
            }

            // Pure-wallpaper restore click catcher (only active in Cover Pure Art Mode)
            var restoreGo = new GameObject("PureRestoreCatcher", typeof(RectTransform), typeof(Image), typeof(Button));
            restoreGo.transform.SetParent(rootRt, false);
            StretchFull(restoreGo.GetComponent<RectTransform>());
            var restoreImg = restoreGo.GetComponent<Image>();
            restoreImg.color = new Color(0f, 0f, 0f, 0f);
            restoreImg.raycastTarget = true;
            restoreGo.GetComponent<Button>().onClick.AddListener(ExitPureArtMode);
            pureRestoreHitArea = restoreGo;
            pureRestoreHitArea.SetActive(false);

            // Cover UI Overlay Layer (Logo + "重启·RESTART" + B3 Hero CTA + Top-Right Glass Controls)
            var uiGo = new GameObject("CoverUiLayer", typeof(RectTransform), typeof(CanvasGroup));
            uiGo.transform.SetParent(rootRt, false);
            var uiRt = uiGo.GetComponent<RectTransform>();
            StretchFull(uiRt);
            uiGroup = uiGo.GetComponent<CanvasGroup>();

            BuildBottomReadabilityMist(uiRt);
            BuildLogoBlock(uiRt);
            BuildHeroCtaBlock(uiRt);
            BuildTopRightToolbar(uiRt);
            BuildFooterCredits(uiRt);

            transitionFlashImg = CreateFullImage("TransitionFlashVeil", rootRt, new Color(1f, 0.96f, 0.84f, 0f), false);

            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.volume = 0.65f;
            sfxLoadRoutine = StartCoroutine(LoadConfirmSfxRoutine());
        }

        void BuildBottomReadabilityMist(RectTransform parent)
        {
            var mistTex = BuildVerticalGradientTexture(
                new Color32(6, 18, 38, 162),
                new Color32(8, 26, 52, 54),
                new Color32(8, 26, 52, 0));
            var mistSp = CreateOwnedSprite(mistTex);

            var go = new GameObject("BottomAtmosphereMist", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 230f);
            var img = go.GetComponent<Image>();
            img.sprite = mistSp;
            img.raycastTarget = false;
        }

        void BuildLogoBlock(RectTransform parent)
        {
            logoRootRt = CreateRect("LogoBlock", parent);
            logoRootRt.anchorMin = new Vector2(0f, 1f);
            logoRootRt.anchorMax = new Vector2(0f, 1f);
            logoRootRt.pivot = new Vector2(0.5f, 0.5f);
            logoRootRt.anchoredPosition = new Vector2(360f, -178f);
            logoRootRt.sizeDelta = new Vector2(560f, 260f);

            Sprite logoSp = LoadExternalSprite(LogoRelPath);
            if (logoSp != null)
            {
                var auraGo = new GameObject("LogoBackGlow", typeof(RectTransform), typeof(Image));
                auraGo.transform.SetParent(logoRootRt, false);
                var auraRt = auraGo.GetComponent<RectTransform>();
                auraRt.anchorMin = auraRt.anchorMax = new Vector2(0.5f, 0.5f);
                auraRt.anchoredPosition = new Vector2(0f, 12f);
                auraRt.sizeDelta = new Vector2(640f, 300f);
                var auraImg = auraGo.GetComponent<Image>();
                auraImg.sprite = softGlowSprite;
                auraImg.color = new Color(0.10f, 0.34f, 0.72f, 0.32f);
                auraImg.raycastTarget = false;

                var shadowGo = new GameObject("LogoDropShadow", typeof(RectTransform), typeof(Image));
                shadowGo.transform.SetParent(logoRootRt, false);
                var shRt = shadowGo.GetComponent<RectTransform>();
                shRt.anchorMin = shRt.anchorMax = new Vector2(0.5f, 0.5f);
                shRt.anchoredPosition = new Vector2(5f, 16f);
                shRt.sizeDelta = new Vector2(536f, 216f);
                var shImg = shadowGo.GetComponent<Image>();
                shImg.sprite = logoSp;
                shImg.preserveAspect = true;
                shImg.color = new Color(0.03f, 0.10f, 0.28f, 0.50f);
                shImg.raycastTarget = false;

                var logoGo = new GameObject("OfficialAoqiLogo", typeof(RectTransform), typeof(Image), typeof(Mask));
                logoGo.transform.SetParent(logoRootRt, false);
                var lRt = logoGo.GetComponent<RectTransform>();
                lRt.anchorMin = lRt.anchorMax = new Vector2(0.5f, 0.5f);
                lRt.anchoredPosition = new Vector2(0f, 22f);
                lRt.sizeDelta = new Vector2(536f, 216f);
                var lImg = logoGo.GetComponent<Image>();
                lImg.sprite = logoSp;
                lImg.preserveAspect = true;
                lImg.raycastTarget = false;
                logoGo.GetComponent<Mask>().showMaskGraphic = true;

                var sheenGo = new GameObject("LogoSheen", typeof(RectTransform), typeof(Image));
                sheenGo.transform.SetParent(lRt, false);
                logoSheenRt = sheenGo.GetComponent<RectTransform>();
                logoSheenRt.anchorMin = logoSheenRt.anchorMax = new Vector2(0.5f, 0.5f);
                logoSheenRt.sizeDelta = new Vector2(150f, 320f);
                logoSheenRt.localRotation = Quaternion.Euler(0f, 0f, -22f);
                var sImg = sheenGo.GetComponent<Image>();
                sImg.sprite = sheenBandSprite;
                sImg.color = new Color(1f, 0.98f, 0.82f, 0.72f);
                sImg.raycastTarget = false;
            }

            // Crisp 4x->2x pre-baked "重 启 · RESTART" subtitle emblem (ZERO missing-glyph boxes!)
            Sprite subSp = LoadExternalSprite(RestartSubRelPath);
            if (subSp != null)
            {
                var subGo = new GameObject("RestartSubtitleEmblem", typeof(RectTransform), typeof(Image));
                subGo.transform.SetParent(logoRootRt, false);
                var subRt = subGo.GetComponent<RectTransform>();
                subRt.anchorMin = subRt.anchorMax = new Vector2(0.5f, 0f);
                subRt.pivot = new Vector2(0.5f, 0.5f);
                subRt.anchoredPosition = new Vector2(0f, -4f);
                subRt.sizeDelta = new Vector2(410f, 94f);
                var subImg = subGo.GetComponent<Image>();
                subImg.sprite = subSp;
                subImg.preserveAspect = true;
                subImg.raycastTarget = false;
            }
        }

        void BuildHeroCtaBlock(RectTransform parent)
        {
            ctaRootRt = CreateRect("HeroCtaBlock", parent);
            ctaRootRt.anchorMin = new Vector2(0.5f, 0f);
            ctaRootRt.anchorMax = new Vector2(0.5f, 0f);
            ctaRootRt.pivot = new Vector2(0.5f, 0f);
            ctaRootRt.anchoredPosition = new Vector2(0f, 44f);
            ctaRootRt.sizeDelta = new Vector2(600f, 168f);

            // B3 Minimalist Cinema Star CTA ("点击进入游戏" — razor-sharp 2x PNG, zero blurry capsule/box!)
            var btnGo = new GameObject("Btn_EnterGame_B3", typeof(RectTransform), typeof(Image), typeof(Button), typeof(RectMask2D));
            btnGo.transform.SetParent(ctaRootRt, false);
            ctaButtonRt = btnGo.GetComponent<RectTransform>();
            ctaButtonRt.anchorMin = ctaButtonRt.anchorMax = new Vector2(0.5f, 1f);
            ctaButtonRt.pivot = new Vector2(0.5f, 0.5f);
            ctaButtonRt.anchoredPosition = new Vector2(0f, -66f);
            ctaButtonRt.sizeDelta = new Vector2(540f, 135f);

            var btnImg = btnGo.GetComponent<Image>();
            Sprite b3Sp = LoadExternalSprite(B3CtaRelPath);
            if (b3Sp != null)
            {
                btnImg.sprite = b3Sp;
                btnImg.preserveAspect = true;
                btnImg.color = Color.white;
            }
            else
            {
                btnImg.color = new Color(0f, 0f, 0f, 0.001f);
                var fb = CreateLabel(ctaButtonRt, "点击进入游戏", 44, new Color32(255, 248, 210, 255), TextAlignmentOptions.Center);
                RuntimeChineseFont.ApplyCrispStyle(fb, outlineColor: new Color32(14, 38, 76, 255), outlineWidth: 0.12f, withShadow: true);
                StretchFull(fb.rectTransform);
            }

            enterButton = btnGo.GetComponent<Button>();
            enterButton.transition = Selectable.Transition.None;

            var hoverProxy = btnGo.AddComponent<CtaHoverProxy>();
            hoverProxy.Init(hover => isCtaHovered = hover, pressed => isCtaPressed = pressed);

            // Subtle crisp sweeping light gleam across the B3 star lettering
            var sheenGo = new GameObject("CtaSheen", typeof(RectTransform), typeof(Image));
            sheenGo.transform.SetParent(ctaButtonRt, false);
            ctaSheenRt = sheenGo.GetComponent<RectTransform>();
            ctaSheenRt.anchorMin = ctaSheenRt.anchorMax = new Vector2(0.5f, 0.5f);
            ctaSheenRt.sizeDelta = new Vector2(110f, 160f);
            ctaSheenRt.localRotation = Quaternion.Euler(0f, 0f, -22f);
            var sheenImg = sheenGo.GetComponent<Image>();
            sheenImg.sprite = sheenBandSprite;
            sheenImg.color = new Color(1f, 0.99f, 0.85f, 0.34f);
            sheenImg.raycastTarget = false;

            ctaHintLabel = CreateLabel(ctaRootRt, "按 Space / Enter 开启奥奇之旅", 19, new Color32(240, 248, 255, 215), TextAlignmentOptions.Center);
            RuntimeChineseFont.ApplyCrispStyle(ctaHintLabel, outlineColor: new Color32(8, 22, 52, 220), outlineWidth: 0.08f, withShadow: false, sharpness: 0.46f);
            var hRt = ctaHintLabel.rectTransform;
            hRt.anchorMin = hRt.anchorMax = new Vector2(0.5f, 0f);
            hRt.pivot = new Vector2(0.5f, 0.5f);
            hRt.anchoredPosition = new Vector2(0f, 16f);
            hRt.sizeDelta = new Vector2(460f, 32f);
        }

        void BuildTopRightToolbar(RectTransform parent)
        {
            var bar = CreateRect("TopRightToolbar", parent);
            bar.anchorMin = bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(1f, 1f);
            bar.anchoredPosition = new Vector2(-34f, -28f);
            bar.sizeDelta = new Vector2(468f, 46f);

            var hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleRight;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            muteButton = CreateGlassToolbarButton(bar, "Btn_CoverMute", "音乐: 开", 132f, out muteBtnLabel);
            pureModeButton = CreateGlassToolbarButton(bar, "Btn_PureWallpaper", "纯享壁纸", 132f, out _);
            settingsButton = CreateGlassToolbarButton(bar, "Btn_CoverDisplaySettings", "画面设置", 132f, out _);
        }

        Button CreateGlassToolbarButton(RectTransform parent, string name, string caption, float width, out TMP_Text labelOut)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, 44f);
            var img = go.GetComponent<Image>();
            img.sprite = glassPillSprite;
            img.type = Image.Type.Sliced;
            img.color = new Color(0.06f, 0.16f, 0.34f, 0.64f);

            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.18f, 1.24f, 1.35f, 1f);
            colors.pressedColor = new Color(0.86f, 0.90f, 0.98f, 1f);
            btn.colors = colors;

            var lbl = CreateLabel(rt, caption, 21, new Color32(236, 245, 255, 255), TextAlignmentOptions.Center);
            RuntimeChineseFont.ApplyCrispStyle(lbl, outlineColor: new Color32(8, 20, 48, 220), outlineWidth: 0.08f, withShadow: false, sharpness: 0.45f);
            StretchFull(lbl.rectTransform);
            labelOut = lbl;
            return btn;
        }

        void BuildFooterCredits(RectTransform parent)
        {
            var ver = CreateLabel(parent, "《奥奇传说：重启》Aoqi-Restart · 非商用单机同人重制", 16, new Color32(220, 236, 255, 175), TextAlignmentOptions.BottomRight);
            RuntimeChineseFont.ApplyCrispStyle(ver, outlineColor: new Color32(8, 20, 46, 185), outlineWidth: 0.07f, withShadow: false, sharpness: 0.45f);
            var rt = ver.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-28f, 14f);
            rt.sizeDelta = new Vector2(520f, 28f);
        }

        void BindEvents()
        {
            enterButton.onClick.RemoveAllListeners();
            enterButton.onClick.AddListener(TriggerEnterSaveSelect);

            muteButton.onClick.RemoveAllListeners();
            muteButton.onClick.AddListener(() =>
            {
                WorldBgmPlayer.EnsureInstance().ToggleMute();
                RefreshMuteLabel();
            });

            pureModeButton.onClick.RemoveAllListeners();
            pureModeButton.onClick.AddListener(EnterPureArtMode);

            settingsButton.onClick.RemoveAllListeners();
            settingsButton.onClick.AddListener(() => onOpenDisplaySettings?.Invoke());

            var bgm = WorldBgmPlayer.EnsureInstance();
            bgm.OnMuteChanged -= HandleMuteChanged;
            bgm.OnMuteChanged += HandleMuteChanged;
            RefreshMuteLabel();
        }

        void HandleMuteChanged(bool _) => RefreshMuteLabel();

        void RefreshMuteLabel()
        {
            if (muteBtnLabel == null) return;
            bool muted = WorldBgmPlayer.Instance != null && WorldBgmPlayer.Instance.IsMuted;
            muteBtnLabel.text = muted ? "音乐: 关" : "音乐: 开";
            muteBtnLabel.color = muted ? new Color32(255, 194, 176, 235) : new Color32(236, 248, 255, 255);
        }

        public void ShowImmediateWithIntro()
        {
            isInCoverMode = true;
            isTransitioning = false;
            isPureArtMode = false;
            pureUiAlpha = 1f;
            SetBlurVisual(0f);
            if (pureRestoreHitArea != null) pureRestoreHitArea.SetActive(false);
            uiGroup.gameObject.SetActive(true);
            uiGroup.alpha = 1f;
            uiGroup.blocksRaycasts = true;
            uiGroup.interactable = true;
            onSaveViewRevealProgress?.Invoke(0f);
            onCoverModeChanged?.Invoke(true);
            RefreshMuteLabel();

            if (transitionRoutine != null) StopCoroutine(transitionRoutine);
            transitionRoutine = StartCoroutine(IntroRevealRoutine());
        }

        public void SetSaveModeImmediate()
        {
            isInCoverMode = false;
            isTransitioning = false;
            isPureArtMode = false;
            SetBlurVisual(1f);
            if (pureRestoreHitArea != null) pureRestoreHitArea.SetActive(false);
            uiGroup.alpha = 0f;
            uiGroup.blocksRaycasts = false;
            uiGroup.interactable = false;
            uiGroup.gameObject.SetActive(false);
            onSaveViewRevealProgress?.Invoke(1f);
            onCoverModeChanged?.Invoke(false);
            RefreshMuteLabel();
        }

        public void RackFocusToCover()
        {
            if (isTransitioning || isInCoverMode) return;
            isInCoverMode = true;
            isPureArtMode = false;
            pureUiAlpha = 1f;
            if (pureRestoreHitArea != null) pureRestoreHitArea.SetActive(false);
            uiGroup.gameObject.SetActive(true);
            RefreshMuteLabel();
            onCoverModeChanged?.Invoke(true);

            if (transitionRoutine != null) StopCoroutine(transitionRoutine);
            transitionRoutine = StartCoroutine(RackFocusRoutine(toSaveMode: false));
        }

        public void TriggerEnterSaveSelect()
        {
            if (!isInCoverMode || isTransitioning) return;
            if (isExternalModalOpen != null && isExternalModalOpen()) return;
            if (isPureArtMode)
            {
                ExitPureArtMode();
                return;
            }

            hasDismissedCoverThisSession = true;
            PlayConfirmSfx();
            SpawnCtaBurstSparks();

            isInCoverMode = false;
            onCoverModeChanged?.Invoke(false);

            if (transitionRoutine != null) StopCoroutine(transitionRoutine);
            transitionRoutine = StartCoroutine(RackFocusRoutine(toSaveMode: true));
        }

        void EnterPureArtMode()
        {
            if (isTransitioning || !isInCoverMode) return;
            isPureArtMode = true;
            if (pureRestoreHitArea != null) pureRestoreHitArea.SetActive(true);
        }

        public void ExitPureArtMode()
        {
            isPureArtMode = false;
            if (pureRestoreHitArea != null) pureRestoreHitArea.SetActive(false);
        }

        void SetBlurVisual(float t)
        {
            blurAmount = Mathf.Clamp01(t);
            bool showCoverBackdrop = blurAmount < 0.995f;
            if (stageParallaxRoot != null && stageParallaxRoot.gameObject.activeSelf != showCoverBackdrop)
                stageParallaxRoot.gameObject.SetActive(showCoverBackdrop);
            if (stageParallaxRoot != null && showCoverBackdrop)
            {
                float zoom = 1f + blurAmount * 0.045f;
                stageParallaxRoot.localScale = new Vector3(zoom, zoom, 1f);
            }
            if (blurBgImg != null)
                blurBgImg.color = new Color(1f, 1f, 1f, blurAmount * 0.65f);
            if (blurTintOverlay != null)
                blurTintOverlay.color = new Color(0.04f, 0.12f, 0.28f, blurAmount * 0.36f);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            elapsed += dt;

            bool modalOpen = isExternalModalOpen != null && isExternalModalOpen();

            if (isInCoverMode && !isTransitioning && !modalOpen)
            {
                if (isPureArtMode)
                {
                    if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
                        ExitPureArtMode();
                }
                else
                {
                    if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                        TriggerEnterSaveSelect();
                }
            }

            if (isInCoverMode && !isTransitioning)
            {
                float targetUiAlpha = isPureArtMode ? 0f : 1f;
                pureUiAlpha = Mathf.MoveTowards(pureUiAlpha, targetUiAlpha, dt * 3.8f);
                uiGroup.alpha = pureUiAlpha;
                uiGroup.blocksRaycasts = !isPureArtMode;
                uiGroup.interactable = !isPureArtMode;
            }

            if (isInCoverMode || isTransitioning)
            {
                UpdateParallaxAndLogoMotion(dt);
                UpdateCtaAnimation(dt);
                UpdateAtmosphericFx(dt, smoothedPointer);
            }
        }

        void UpdateParallaxAndLogoMotion(float dt)
        {
            Vector2 targetPtr = Vector2.zero;
            if (Screen.width > 0 && Screen.height > 0)
            {
                float nx = Mathf.Clamp((Input.mousePosition.x / Screen.width) * 2f - 1f, -1f, 1f);
                float ny = Mathf.Clamp((Input.mousePosition.y / Screen.height) * 2f - 1f, -1f, 1f);
                targetPtr = new Vector2(nx, ny);
            }

            // Slightly calmer parallax intensity while in Save Select mode so Save Cards feel super grounded!
            float modeWeight = Mathf.Lerp(1.0f, 0.45f, blurAmount);
            float driftX = Mathf.Sin(elapsed * 0.34f) * 0.24f + Mathf.Sin(elapsed * 0.17f + 1.1f) * 0.10f;
            float driftY = Mathf.Cos(elapsed * 0.27f + 0.5f) * 0.18f;
            Vector2 combinedTarget = new Vector2(
                Mathf.Clamp((targetPtr.x * 0.78f + driftX) * modeWeight, -1.12f, 1.12f),
                Mathf.Clamp((targetPtr.y * 0.72f + driftY) * modeWeight, -1.10f, 1.10f));

            float damp = 1f - Mathf.Exp(-4.6f * dt);
            smoothedPointer = Vector2.Lerp(smoothedPointer, combinedTarget, damp);

            float breath = Mathf.Sin(elapsed * 0.42f) * 0.011f;

            if (skyLayerRt != null)
            {
                skyLayerRt.anchoredPosition = new Vector2(-smoothedPointer.x * 16f, -smoothedPointer.y * 7f);
                float s = 1.11f + breath * 0.7f;
                skyLayerRt.localScale = new Vector3(s, s, 1f);
            }

            if (midLayerRt != null && midLayerRt != skyLayerRt)
            {
                midLayerRt.anchoredPosition = new Vector2(-smoothedPointer.x * 46f, -smoothedPointer.y * 19f);
                float s = 1.075f + breath * 1.15f;
                midLayerRt.localScale = new Vector3(s, s, 1f);
            }

            if (blurBgRt != null)
            {
                blurBgRt.anchoredPosition = new Vector2(-smoothedPointer.x * 32f, -smoothedPointer.y * 14f);
                float s = 1.08f + breath * 0.95f;
                blurBgRt.localScale = new Vector3(s, s, 1f);
            }

            if (fgLayerRt != null)
            {
                float windX = Mathf.Sin(elapsed * 1.35f) * 6.5f + Mathf.Sin(elapsed * 2.6f) * 2.2f;
                float windY = Mathf.Cos(elapsed * 1.05f) * 3.5f;
                float windRot = Mathf.Sin(elapsed * 1.18f) * 0.95f;
                fgLayerRt.anchoredPosition = new Vector2(-smoothedPointer.x * 74f + windX, -smoothedPointer.y * 28f + windY);
                fgLayerRt.localRotation = Quaternion.Euler(0f, 0f, windRot);
                float s = 1.125f + breath * 1.4f;
                fgLayerRt.localScale = new Vector3(s, s, 1f);
            }

            if (logoRootRt != null && isInCoverMode)
            {
                float bob = Mathf.Sin(elapsed * 1.45f) * 4.2f;
                logoRootRt.anchoredPosition = new Vector2(
                    360f + smoothedPointer.x * 11f,
                    -178f + smoothedPointer.y * 5f + bob);
            }

            if (logoSheenRt != null && isInCoverMode)
            {
                float cycle = (elapsed + 1.4f) % 4.4f;
                if (cycle < 0.95f)
                {
                    float u = cycle / 0.95f;
                    logoSheenRt.anchoredPosition = new Vector2(Mathf.Lerp(-390f, 390f, SmoothStep(u)), 0f);
                }
                else
                {
                    logoSheenRt.anchoredPosition = new Vector2(-500f, 0f);
                }
            }
        }

        void UpdateCtaAnimation(float dt)
        {
            if (ctaButtonRt == null) return;

            float targetHover = isCtaHovered ? 1f : 0f;
            ctaHoverT = Mathf.MoveTowards(ctaHoverT, targetHover, dt * 7.5f);

            float idleBreath = 1f + Mathf.Sin(elapsed * 2.0f) * 0.012f;
            float hoverScale = Mathf.Lerp(1f, 1.068f, SmoothStep(ctaHoverT));
            float pressScale = isCtaPressed ? 0.96f : 1f;
            float finalScale = idleBreath * hoverScale * pressScale;
            ctaButtonRt.localScale = new Vector3(finalScale, finalScale, 1f);

            if (ctaSheenRt != null)
            {
                float cycle = elapsed % 3.6f;
                if (cycle < 0.85f)
                {
                    float u = cycle / 0.85f;
                    ctaSheenRt.anchoredPosition = new Vector2(Mathf.Lerp(-340f, 340f, SmoothStep(u)), 0f);
                }
                else
                {
                    ctaSheenRt.anchoredPosition = new Vector2(-420f, 0f);
                }
            }

            if (ctaHintLabel != null)
            {
                float a = 0.56f + 0.36f * (0.5f + 0.5f * Mathf.Sin(elapsed * 2.0f));
                var c = ctaHintLabel.color;
                c.a = a;
                ctaHintLabel.color = c;
            }
        }

        IEnumerator IntroRevealRoutine()
        {
            isTransitioning = true;
            transitionFlashImg.color = new Color(0.04f, 0.08f, 0.16f, 1f);
            uiGroup.alpha = 0f;

            Vector2 logoRest = new Vector2(360f, -178f);
            Vector2 ctaRest = new Vector2(0f, 44f);

            const float dur = 0.70f;
            float t = 0f;
            while (t < dur)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float u = Mathf.Clamp01(t / dur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);

                transitionFlashImg.color = new Color(0.04f, 0.08f, 0.16f, 1f - ease);
                float uiU = Mathf.Clamp01((u - 0.18f) / 0.82f);
                float uiEase = 1f - Mathf.Pow(1f - uiU, 3f);
                uiGroup.alpha = uiEase;

                if (logoRootRt != null) logoRootRt.anchoredPosition = logoRest + new Vector2(0f, (1f - uiEase) * 26f);
                if (ctaRootRt != null) ctaRootRt.anchoredPosition = ctaRest + new Vector2(0f, -(1f - uiEase) * 22f);
                yield return null;
            }

            transitionFlashImg.color = new Color(1f, 0.96f, 0.84f, 0f);
            uiGroup.alpha = 1f;
            if (ctaRootRt != null) ctaRootRt.anchoredPosition = ctaRest;
            isTransitioning = false;
            transitionRoutine = null;
        }

        IEnumerator RackFocusRoutine(bool toSaveMode)
        {
            isTransitioning = true;
            uiGroup.interactable = false;
            uiGroup.blocksRaycasts = false;

            float dur = toSaveMode ? 0.44f : 0.36f;
            float t = 0f;
            while (t < dur)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float u = Mathf.Clamp01(t / dur);
                float ease = SmoothStep(u);
                float saveProgress = toSaveMode ? ease : (1f - ease);

                SetBlurVisual(saveProgress);
                uiGroup.alpha = 1f - saveProgress;
                onSaveViewRevealProgress?.Invoke(saveProgress);

                if (toSaveMode)
                {
                    float flashAlpha = Mathf.Sin(Mathf.Clamp01(u / 0.55f) * Mathf.PI) * 0.24f;
                    transitionFlashImg.color = new Color(1f, 0.97f, 0.86f, flashAlpha);
                }
                yield return null;
            }

            transitionFlashImg.color = new Color(1f, 0.96f, 0.84f, 0f);
            if (toSaveMode)
            {
                SetBlurVisual(1f);
                uiGroup.alpha = 0f;
                uiGroup.gameObject.SetActive(false);
                onSaveViewRevealProgress?.Invoke(1f);
            }
            else
            {
                SetBlurVisual(0f);
                uiGroup.gameObject.SetActive(true);
                uiGroup.alpha = 1f;
                uiGroup.interactable = true;
                uiGroup.blocksRaycasts = true;
                onSaveViewRevealProgress?.Invoke(0f);
            }

            isTransitioning = false;
            transitionRoutine = null;
        }

        IEnumerator LoadConfirmSfxRoutine()
        {
            string full = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), ConfirmSfxRelPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) yield break;

            string uri = new Uri(full).AbsoluteUri;
            using (var req = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.WAV))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) yield break;
                confirmClip = DownloadHandlerAudioClip.GetContent(req);
            }
        }

        public void PlayConfirmSfx()
        {
            if (sfxSource == null || confirmClip == null) return;
            if (WorldBgmPlayer.Instance != null && WorldBgmPlayer.Instance.IsMuted) return;
            sfxSource.PlayOneShot(confirmClip, 0.65f);
        }

        Sprite LoadExternalSprite(string relPath)
        {
            string full = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), relPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return null;

            byte[] bytes = File.ReadAllBytes(full);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes)) { Destroy(tex); return null; }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            return CreateOwnedSprite(tex);
        }

        Sprite CreateOwnedSprite(Texture2D tex, Vector4 border = default)
        {
            ownedRuntimeAssets.Add(tex);
            var sp = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0u,
                SpriteMeshType.FullRect,
                border);
            ownedRuntimeAssets.Add(sp);
            return sp;
        }

        Image CreateParallaxLayerImage(string name, RectTransform parent, Sprite sprite, float baseScale)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            StretchFull(rt);
            rt.localScale = new Vector3(baseScale, baseScale, 1f);

            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = false;
            img.raycastTarget = false;

            var fitter = go.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = sprite != null ? (float)sprite.texture.width / Mathf.Max(1, sprite.texture.height) : (16f / 9f);
            return img;
        }

        static Image CreateFullImage(string name, RectTransform parent, Color color, bool raycast)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            StretchFull(go.GetComponent<RectTransform>());
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        TextMeshProUGUI CreateLabel(RectTransform parent, string text, int fontSize, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var lbl = go.GetComponent<TextMeshProUGUI>();
            if (sharedFont != null) lbl.font = sharedFont;
            lbl.text = text;
            lbl.fontSize = fontSize;
            lbl.color = color;
            lbl.alignment = align;
            lbl.enableWordWrapping = false;
            lbl.raycastTarget = false;
            return lbl;
        }

        static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        static float SmoothStep(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        sealed class CtaHoverProxy : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
        {
            Action<bool> onHover;
            Action<bool> onPress;

            public void Init(Action<bool> hoverCb, Action<bool> pressCb) { onHover = hoverCb; onPress = pressCb; }
            public void OnPointerEnter(PointerEventData eventData) => onHover?.Invoke(true);
            public void OnPointerExit(PointerEventData eventData) { onHover?.Invoke(false); onPress?.Invoke(false); }
            public void OnPointerDown(PointerEventData eventData) => onPress?.Invoke(true);
            public void OnPointerUp(PointerEventData eventData) => onPress?.Invoke(false);
        }
    }
}
