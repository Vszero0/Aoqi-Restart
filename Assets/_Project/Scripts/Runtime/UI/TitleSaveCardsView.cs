using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// HD Remastered Aoqi Star-Gate Sanctuary Save Select UI (BG1 + E1 + L3 + I1):
    /// - Full-bleed 16:9 HD Star-Gate Sanctuary backdrop with subtle mouse/breathing parallax
    /// - Slowly rotating 8-pointed Aoqi Star Magic Circle & rising celestial starlight motes
    /// - Authentic official 3x3 Nine-Grid glowing crystal pedestals + vertical selection spotlight
    /// - L3 Focus-Hierarchy enlarged smooth glass archive cards (540x310) with strong primary/secondary
    ///   scale & alpha emphasis, strict Static-UI vs Dynamic-Data dual-color stacked KPI cards using
    ///   official Spirit Ball (I1: ball_1.png) & Four-Leaf-Clover Gold Coin (icon_gold.png),
    ///   and REAL deployed 1~5 battle team pet avatars
    /// - Minimalist E1 Star-Wing Hero CTA (100% harmonized with Cover B3)
    /// All dynamically created textures/sprites are tracked and destroyed in OnDestroy().
    /// </summary>
    public sealed class TitleSaveCardsView : MonoBehaviour
    {
        const string LogoRelPath = "ui/cover/cover_aoqi_logo.png";
        const string SaveHeaderRelPath = "ui/cover/save_header_title.png";

        const string SanctuaryBgRelPath = "ui/cover/save_v2/save_stargate_sanctuary_hd.png";
        const string MagicCircleRelPath = "ui/cover/save_v2/save_star_magic_circle.png";
        const string PedestalIdleRelPath = "ui/cover/save_v2/save_pedestal_idle.png";
        const string PedestalSelRelPath = "ui/cover/save_v2/save_pedestal_selected.png";
        const string PedestalEmptyRelPath = "ui/cover/save_v2/save_pedestal_empty.png";
        const string PlaqueIdleRelPath = "ui/cover/save_v2/save_plaque_idle.png";
        const string PlaqueSelRelPath = "ui/cover/save_v2/save_plaque_selected.png";
        const string PlaqueEmptyRelPath = "ui/cover/save_v2/save_plaque_empty.png";
        const string KpiChipRelPath = "ui/cover/save_v2/save_kpi_chip.png";
        const string QuestTagRelPath = "ui/cover/save_v2/save_quest_tag.png";
        const string MapPinRelPath = "ui/cover/save_v2/icon_map_pin.png";
        const string PetSocketRelPath = "ui/cover/save_v2/save_pet_socket.png";
        const string EmptyStarSealRelPath = "ui/cover/save_v2/save_empty_star_seal.png";
        const string GlassBtnRelPath = "ui/cover/save_v2/save_btn_glass.png";
        const string DangerBtnRelPath = "ui/cover/save_v2/save_btn_danger.png";
        const string CtaE1EnterRelPath = "ui/cover/save_v2/save_cta_E1_enter.png";
        const string CtaE1NewRelPath = "ui/cover/save_v2/save_cta_E1_new.png";

        // Official game icons from ExternalData base pack (I1: Classic Spirit Ball + Official Gold Coin)
        const string PetBallIconRelPath = "ui/reward_modal/items/ball_1.png";
        const string GoldCoinIconRelPath = "ui/currency/icon_gold.png";

        sealed class SlotColumnRefs
        {
            public int SlotIndex;
            public RectTransform RootRt;
            public CanvasGroup ColGroup;
            public Image SpotlightBeamImg;
            public Image PedestalGlowImg;
            public Image PedestalImg;
            public Image PlaqueImg;
            public GameObject OccupiedGroup;
            public GameObject EmptyGroup;
            public Image AvatarImg;
            public RectTransform AvatarRt;
            public RectTransform EmptySealRt;
            public TextMeshProUGUI MapBadgeTxt;
            public TextMeshProUGUI PlayerNameTxt;
            public TextMeshProUGUI PetCountValTxt;
            public TextMeshProUGUI GoldValTxt;
            public TextMeshProUGUI QuestTagTxt;
            public TextMeshProUGUI QuestBodyTxt;
            public Image[] PetIcons;
            public GameObject[] PetSlotGos;
            public TextMeshProUGUI[] PetLevelTxts;
            public bool IsHovered;
            public float HoverT;
            public float SelectT;
            public Vector2 BasePos;
            public Vector2 AvatarBasePos;
            public Vector2 SealBasePos;
        }

        sealed class StarMote
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Pos;
            public float SpeedY;
            public float DriftAmp;
            public float DriftFreq;
            public float Phase;
            public float BaseAlpha;
            public Color BaseCol;
        }

        CanvasGroup rootGroup;
        RectTransform sanctuaryBgRt;
        RectTransform magicCircleRt;
        Image magicCircleImg;
        RectTransform contentLiftRt;
        RectTransform logoSheenRt;
        RectTransform enterBtnRt;
        Image enterBtnImg;
        RectTransform enterSheenRt;
        TextMeshProUGUI enterFallbackLabel;
        TextMeshProUGUI muteBtnLabel;
        Button enterWorldBtn;
        Button deleteSaveBtn;
        CanvasGroup deleteBtnGroup;
        Button exitGameBtn;
        Button returnCoverBtn;
        Button displaySettingsBtn;
        Button muteBtn;

        readonly SlotColumnRefs[] columns = new SlotColumnRefs[3];
        readonly List<StarMote> starMotes = new List<StarMote>(36);
        readonly List<UnityEngine.Object> ownedAssets = new List<UnityEngine.Object>();
        readonly Dictionary<int, Sprite> petAvatarCache = new Dictionary<int, Sprite>();

        Sprite boyAvatarSp;
        Sprite girlAvatarSp;
        TMP_FontAsset sharedFont;

        Sprite sanctuaryBgSp;
        Sprite magicCircleSp;
        Sprite pedestalIdleSp;
        Sprite pedestalSelSp;
        Sprite pedestalEmptySp;
        Sprite plaqueIdleSp;
        Sprite plaqueSelSp;
        Sprite plaqueEmptySp;
        Sprite kpiChipSp;
        Sprite questTagSp;
        Sprite mapPinSp;
        Sprite petBallIconSp;
        Sprite goldCoinIconSp;
        Sprite petSocketSp;
        Sprite emptyStarSealSp;
        Sprite glassBtnSp;
        Sprite dangerBtnSp;
        Sprite ctaEnterSp;
        Sprite ctaNewSp;

        Sprite softGlowSp;
        Sprite verticalBeamSp;
        Sprite sheenSp;
        Sprite mapBadgeSp;
        Sprite moteDotSp;

        Action<int> onSelectSlot;
        Action onEnterSelectedSlot;
        Action onRequestDelete;
        Action onReturnCover;
        Action onOpenSettings;
        Action onExitGame;

        int selectedSlot = 1;
        bool isEnterHovered;
        bool isEnterPressed;
        float enterHoverT;
        float elapsed;
        float revealProgress;
        Vector2 smoothedPtr;

        public static TitleSaveCardsView Create(
            Transform titleCanvasRoot,
            TMP_FontAsset cnFont,
            Sprite boySp,
            Sprite girlSp,
            Action<int> selectSlotCb,
            Action enterSlotCb,
            Action deleteCb,
            Action returnCoverCb,
            Action settingsCb,
            Action exitCb)
        {
            var go = new GameObject("TitleSaveCardsView_SanctuaryHD", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(titleCanvasRoot, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var view = go.AddComponent<TitleSaveCardsView>();
            view.sharedFont = cnFont;
            view.boyAvatarSp = boySp;
            view.girlAvatarSp = girlSp;
            view.onSelectSlot = selectSlotCb;
            view.onEnterSelectedSlot = enterSlotCb;
            view.onRequestDelete = deleteCb;
            view.onReturnCover = returnCoverCb;
            view.onOpenSettings = settingsCb;
            view.onExitGame = exitCb;
            view.LoadArtAssets();
            view.BuildLayout();
            view.BindEvents();
            return view;
        }

        void OnDestroy()
        {
            if (WorldBgmPlayer.Instance != null)
                WorldBgmPlayer.Instance.OnMuteChanged -= RefreshMuteLabel;

            for (int i = 0; i < ownedAssets.Count; i++)
            {
                if (ownedAssets[i] != null) Destroy(ownedAssets[i]);
            }
            ownedAssets.Clear();
            petAvatarCache.Clear();
        }

        public void SetRevealProgress(float p)
        {
            revealProgress = Mathf.Clamp01(p);
            if (rootGroup == null) return;

            bool vis = revealProgress > 0.005f;
            if (gameObject.activeSelf != vis) gameObject.SetActive(vis);
            rootGroup.alpha = revealProgress;
            bool interactive = revealProgress >= 0.92f;
            rootGroup.interactable = interactive;
            rootGroup.blocksRaycasts = interactive;

            if (contentLiftRt != null)
            {
                float ease = SmoothStep(revealProgress);
                float liftY = (1f - ease) * -28f;
                contentLiftRt.anchoredPosition = new Vector2(0f, liftY);
                float sc = Mathf.Lerp(0.975f, 1f, ease);
                contentLiftRt.localScale = new Vector3(sc, sc, 1f);
            }
        }

        public void SetInteractable(bool enabled)
        {
            if (rootGroup != null && revealProgress >= 0.92f)
            {
                rootGroup.interactable = enabled;
                rootGroup.blocksRaycasts = enabled;
            }
        }

        public void RefreshSlots(int activeSelectedSlot, Func<string, string> mapNameResolver)
        {
            selectedSlot = activeSelectedSlot;
            var flow = GameFlowManager.EnsureInstance();

            bool selExists = false;
            bool selUnreadable = false;
            SlotColumnRefs selectedCol = null;

            for (int i = 0; i < columns.Length; i++)
            {
                var c = columns[i];
                if (c == null) continue;
                PlayerSaveProfile data = flow.LoadSlot(c.SlotIndex);
                bool exists = data != null;
                bool unreadable = !exists && flow.HasSlotFile(c.SlotIndex);
                bool isSel = c.SlotIndex == selectedSlot;

                if (isSel)
                {
                    selExists = exists;
                    selUnreadable = unreadable;
                    selectedCol = c;
                }

                c.OccupiedGroup.SetActive(exists);
                c.EmptyGroup.SetActive(!exists);

                if (exists)
                {
                    c.PedestalImg.sprite = isSel ? pedestalSelSp : pedestalIdleSp;
                    c.PlaqueImg.sprite = isSel ? plaqueSelSp : plaqueIdleSp;
                    c.AvatarImg.sprite = (data.Gender == 1 && girlAvatarSp != null) ? girlAvatarSp : boyAvatarSp;
                    c.PlayerNameTxt.text = string.IsNullOrWhiteSpace(data.PlayerName) ? $"小奥奇{c.SlotIndex}" : data.PlayerName;
                    c.MapBadgeTxt.text = mapNameResolver != null ? mapNameResolver(data.CurrentMapId) : "奥奇广场";
                    int petCount = data.OwnedPets != null ? data.OwnedPets.Count : 0;
                    c.PetCountValTxt.text = petCount.ToString();
                    c.GoldValTxt.text = data.Gold.ToString("N0");

                    string rawQuest = data.MainQuest != null && !string.IsNullOrWhiteSpace(data.MainQuest.Summary)
                        ? data.MainQuest.Summary.Trim()
                        : "探索奥奇大陆";
                    SplitQuestTag(rawQuest, out string qTag, out string qBody);
                    c.QuestTagTxt.text = qTag;
                    c.QuestBodyTxt.text = qBody;

                    PopulateTeamPets(c, data);
                }
                else
                {
                    c.PedestalImg.sprite = isSel ? pedestalSelSp : pedestalEmptySp;
                    c.PlaqueImg.sprite = isSel ? plaqueSelSp : plaqueEmptySp;
                    var emptyTitle = c.EmptyGroup.transform.Find("EmptyPlaqueInner/EmptyTitle")?.GetComponent<TextMeshProUGUI>();
                    var emptySub = c.EmptyGroup.transform.Find("EmptyPlaqueInner/EmptySub")?.GetComponent<TextMeshProUGUI>();
                    if (emptyTitle != null) emptyTitle.text = unreadable ? $"存档 {c.SlotIndex} 读取异常" : "开启新的冒险";
                    if (emptySub != null) emptySub.text = unreadable ? "存档文件已损坏，无法读取" : $"空存档位 0{c.SlotIndex} · 点击选择后开启旅程";
                }
            }

            // L3: Bring focused slot to the top sibling so its 1.055x zoom always commands priority
            if (selectedCol != null) selectedCol.RootRt.SetAsLastSibling();

            if (enterWorldBtn != null) enterWorldBtn.interactable = !selUnreadable;
            if (enterBtnImg != null)
            {
                Sprite targetCta = selExists ? ctaEnterSp : ctaNewSp;
                if (targetCta != null)
                {
                    enterBtnImg.sprite = targetCta;
                    enterBtnImg.color = selUnreadable ? new Color(1f, 1f, 1f, 0.4f) : Color.white;
                    if (enterFallbackLabel != null) enterFallbackLabel.gameObject.SetActive(false);
                }
                else if (enterFallbackLabel != null)
                {
                    enterFallbackLabel.gameObject.SetActive(true);
                    enterFallbackLabel.text = selExists ? "进入奥奇世界" : "开启新的冒险";
                }
            }

            if (deleteSaveBtn != null) deleteSaveBtn.interactable = selExists;
            if (deleteBtnGroup != null) deleteBtnGroup.alpha = selExists ? 1f : 0.34f;
        }

        static void SplitQuestTag(string raw, out string tag, out string body)
        {
            int dot = raw.IndexOf('·');
            if (dot > 0 && dot <= 4)
            {
                tag = raw.Substring(0, dot).Trim();
                body = raw.Substring(dot + 1).Trim();
                if (!string.IsNullOrEmpty(tag) && !string.IsNullOrEmpty(body)) return;
            }
            tag = "主线";
            body = raw;
        }

        void PopulateTeamPets(SlotColumnRefs col, PlayerSaveProfile data)
        {
            var shown = new List<OwnedPetInstance>(5);
            if (data.OwnedPets != null && data.OwnedPets.Count > 0)
            {
                var byId = new Dictionary<string, OwnedPetInstance>(StringComparer.Ordinal);
                for (int i = 0; i < data.OwnedPets.Count; i++)
                {
                    var p = data.OwnedPets[i];
                    if (p != null && !string.IsNullOrEmpty(p.InstanceId))
                        byId[p.InstanceId] = p;
                }

                // Prefer real deployed battle formation pets first
                if (data.Tactics != null && data.Tactics.SlotPetInstanceIds != null)
                {
                    for (int s = 0; s < data.Tactics.SlotPetInstanceIds.Length && shown.Count < 5; s++)
                    {
                        string pid = data.Tactics.SlotPetInstanceIds[s];
                        if (!string.IsNullOrEmpty(pid) && byId.TryGetValue(pid, out var pet) && !shown.Contains(pet))
                            shown.Add(pet);
                    }
                }

                // Fallback to bag pets when no formation slots assigned yet
                if (shown.Count == 0)
                {
                    for (int i = 0; i < data.OwnedPets.Count && shown.Count < 5; i++)
                    {
                        var p = data.OwnedPets[i];
                        if (p != null && PlayerSaveProfile.IsActiveBagZone(p.StorageZone))
                            shown.Add(p);
                    }
                }
            }

            for (int i = 0; i < col.PetSlotGos.Length; i++)
            {
                bool has = i < shown.Count;
                col.PetSlotGos[i].SetActive(has);
                if (!has) continue;

                var pet = shown[i];
                Sprite av = GetPetAvatarSprite(pet.UnitId);
                col.PetIcons[i].sprite = av;
                col.PetIcons[i].color = av != null ? Color.white : new Color(0.28f, 0.48f, 0.78f, 0.8f);
                col.PetLevelTxts[i].text = "Lv." + pet.Level.ToString();
            }
        }

        Sprite GetPetAvatarSprite(int unitId)
        {
            if (petAvatarCache.TryGetValue(unitId, out var cached)) return cached;

            string baseDir = GameFlowManager.ResolveExternalBasePackDir();
            string full = Path.Combine(baseDir, "units", unitId.ToString(), "avatar.png");
            Sprite sp = null;
            if (File.Exists(full))
            {
                byte[] bytes = File.ReadAllBytes(full);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tex.LoadImage(bytes))
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Bilinear;
                    sp = OwnSprite(tex);
                }
                else
                {
                    Destroy(tex);
                }
            }
            petAvatarCache[unitId] = sp;
            return sp;
        }

        void LoadArtAssets()
        {
            sanctuaryBgSp = LoadExternalSprite(SanctuaryBgRelPath);
            magicCircleSp = LoadExternalSprite(MagicCircleRelPath);
            pedestalIdleSp = LoadExternalSprite(PedestalIdleRelPath);
            pedestalSelSp = LoadExternalSprite(PedestalSelRelPath);
            pedestalEmptySp = LoadExternalSprite(PedestalEmptyRelPath);
            plaqueIdleSp = LoadExternalSprite(PlaqueIdleRelPath);
            plaqueSelSp = LoadExternalSprite(PlaqueSelRelPath);
            plaqueEmptySp = LoadExternalSprite(PlaqueEmptyRelPath);
            kpiChipSp = LoadExternalSprite(KpiChipRelPath);
            questTagSp = LoadExternalSprite(QuestTagRelPath);
            mapPinSp = LoadExternalSprite(MapPinRelPath);
            petBallIconSp = LoadExternalSprite(PetBallIconRelPath);
            goldCoinIconSp = LoadExternalSprite(GoldCoinIconRelPath);
            petSocketSp = LoadExternalSprite(PetSocketRelPath);
            emptyStarSealSp = LoadExternalSprite(EmptyStarSealRelPath);
            glassBtnSp = LoadExternalSprite(GlassBtnRelPath);
            dangerBtnSp = LoadExternalSprite(DangerBtnRelPath);
            ctaEnterSp = LoadExternalSprite(CtaE1EnterRelPath);
            ctaNewSp = LoadExternalSprite(CtaE1NewRelPath);

            softGlowSp = OwnSprite(BuildRadialGlow(96, 2.0f));
            verticalBeamSp = OwnSprite(BuildVerticalSpotlightTexture(96, 160));
            sheenSp = OwnSprite(BuildHorizontalSheen(96, 16));
            moteDotSp = OwnSprite(BuildRadialGlow(32, 2.5f));
            mapBadgeSp = OwnSprite(BuildMapPillTexture(156, 36));
        }

        void BuildLayout()
        {
            rootGroup = GetComponent<CanvasGroup>();
            var rootRt = GetComponent<RectTransform>();

            BuildSanctuaryStage(rootRt);

            contentLiftRt = CreateRect("SaveContentRoot", rootRt);
            StretchFull(contentLiftRt);

            BuildTopBar(contentLiftRt);
            BuildThreePedestalColumns(contentLiftRt);
            BuildBottomActionBar(contentLiftRt);
        }

        void BuildSanctuaryStage(RectTransform parent)
        {
            var clipGo = new GameObject("SanctuaryStageClip", typeof(RectTransform), typeof(RectMask2D));
            clipGo.transform.SetParent(parent, false);
            var clipRt = clipGo.GetComponent<RectTransform>();
            StretchFull(clipRt);

            var baseGo = new GameObject("SanctuaryBaseFill", typeof(RectTransform), typeof(Image));
            baseGo.transform.SetParent(clipRt, false);
            StretchFull(baseGo.GetComponent<RectTransform>());
            var baseImg = baseGo.GetComponent<Image>();
            baseImg.color = new Color(0.03f, 0.08f, 0.20f, 1f);
            baseImg.raycastTarget = false;

            if (sanctuaryBgSp != null)
            {
                var bgGo = new GameObject("SanctuaryBgHD", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
                bgGo.transform.SetParent(clipRt, false);
                sanctuaryBgRt = bgGo.GetComponent<RectTransform>();
                StretchFull(sanctuaryBgRt);
                sanctuaryBgRt.localScale = new Vector3(1.055f, 1.055f, 1f);
                var img = bgGo.GetComponent<Image>();
                img.sprite = sanctuaryBgSp;
                img.preserveAspect = false;
                img.raycastTarget = false;
                var fitter = bgGo.GetComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = (float)sanctuaryBgSp.texture.width / Mathf.Max(1, sanctuaryBgSp.texture.height);
            }

            if (magicCircleSp != null)
            {
                var mcGo = new GameObject("StarGateMagicCircle", typeof(RectTransform), typeof(Image));
                mcGo.transform.SetParent(clipRt, false);
                magicCircleRt = mcGo.GetComponent<RectTransform>();
                magicCircleRt.anchorMin = magicCircleRt.anchorMax = new Vector2(0.5f, 0.5f);
                magicCircleRt.pivot = new Vector2(0.5f, 0.5f);
                magicCircleRt.anchoredPosition = new Vector2(0f, 108f);
                magicCircleRt.sizeDelta = new Vector2(730f, 730f);
                magicCircleImg = mcGo.GetComponent<Image>();
                magicCircleImg.sprite = magicCircleSp;
                magicCircleImg.color = new Color(1f, 1f, 1f, 0.62f);
                magicCircleImg.raycastTarget = false;
            }

            var fxRoot = CreateRect("SanctuaryStarMotes", clipRt);
            StretchFull(fxRoot);
            var rng = new System.Random(20260409);
            for (int i = 0; i < 36; i++)
            {
                var mGo = new GameObject("StarMote_" + i.ToString("D2"), typeof(RectTransform), typeof(Image));
                mGo.transform.SetParent(fxRoot, false);
                var mRt = mGo.GetComponent<RectTransform>();
                mRt.anchorMin = mRt.anchorMax = new Vector2(0.5f, 0.5f);
                float sz = Mathf.Lerp(5f, 18f, (float)rng.NextDouble());
                mRt.sizeDelta = new Vector2(sz, sz);

                var mImg = mGo.GetComponent<Image>();
                mImg.sprite = moteDotSp;
                mImg.raycastTarget = false;
                bool isGold = rng.NextDouble() < 0.36;
                Color col = isGold
                    ? new Color(1f, 0.92f, 0.64f, 1f)
                    : new Color(0.58f, 0.90f, 1f, 1f);

                float px = Mathf.Lerp(-920f, 920f, (float)rng.NextDouble());
                float py = Mathf.Lerp(-520f, 520f, (float)rng.NextDouble());
                mRt.anchoredPosition = new Vector2(px, py);

                starMotes.Add(new StarMote
                {
                    Rt = mRt,
                    Img = mImg,
                    Pos = new Vector2(px, py),
                    SpeedY = Mathf.Lerp(14f, 38f, (float)rng.NextDouble()),
                    DriftAmp = Mathf.Lerp(10f, 34f, (float)rng.NextDouble()),
                    DriftFreq = Mathf.Lerp(0.45f, 1.15f, (float)rng.NextDouble()),
                    Phase = (float)rng.NextDouble() * Mathf.PI * 2f,
                    BaseAlpha = Mathf.Lerp(0.24f, 0.72f, (float)rng.NextDouble()),
                    BaseCol = col
                });
            }
        }

        void BuildTopBar(RectTransform parent)
        {
            Sprite logoSp = LoadExternalSprite(LogoRelPath);
            if (logoSp != null)
            {
                var logoGo = new GameObject("SaveTopLogo", typeof(RectTransform), typeof(Image), typeof(Mask));
                logoGo.transform.SetParent(parent, false);
                var lRt = logoGo.GetComponent<RectTransform>();
                lRt.anchorMin = lRt.anchorMax = new Vector2(0f, 1f);
                lRt.pivot = new Vector2(0f, 1f);
                lRt.anchoredPosition = new Vector2(36f, -18f);
                lRt.sizeDelta = new Vector2(260f, 104f);
                var lImg = logoGo.GetComponent<Image>();
                lImg.sprite = logoSp;
                lImg.preserveAspect = true;
                lImg.raycastTarget = false;
                logoGo.GetComponent<Mask>().showMaskGraphic = true;

                var sheenGo = new GameObject("SaveLogoSheen", typeof(RectTransform), typeof(Image));
                sheenGo.transform.SetParent(lRt, false);
                logoSheenRt = sheenGo.GetComponent<RectTransform>();
                logoSheenRt.anchorMin = logoSheenRt.anchorMax = new Vector2(0.5f, 0.5f);
                logoSheenRt.sizeDelta = new Vector2(90f, 180f);
                logoSheenRt.localRotation = Quaternion.Euler(0f, 0f, -22f);
                var sImg = sheenGo.GetComponent<Image>();
                sImg.sprite = sheenSp;
                sImg.color = new Color(1f, 0.98f, 0.84f, 0.72f);
                sImg.raycastTarget = false;
            }

            Sprite hdrSp = LoadExternalSprite(SaveHeaderRelPath);
            var hdrGo = new GameObject("SaveHeaderTitle", typeof(RectTransform), typeof(Image));
            hdrGo.transform.SetParent(parent, false);
            var hRt = hdrGo.GetComponent<RectTransform>();
            hRt.anchorMin = hRt.anchorMax = new Vector2(0.5f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = new Vector2(0f, -18f);
            hRt.sizeDelta = new Vector2(436f, 78f);
            var hImg = hdrGo.GetComponent<Image>();
            if (hdrSp != null)
            {
                hImg.sprite = hdrSp;
                hImg.preserveAspect = true;
                hImg.raycastTarget = false;
            }
            else
            {
                hImg.color = Color.clear;
                var fb = CreateLabel(hRt, "选择冒险档案", 34, new Color32(255, 244, 198, 255), TextAlignmentOptions.Center);
                StretchFull(fb.rectTransform);
            }

            var bar = CreateRect("SaveTopRightBar", parent);
            bar.anchorMin = bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(1f, 1f);
            bar.anchoredPosition = new Vector2(-34f, -24f);
            bar.sizeDelta = new Vector2(468f, 46f);

            var hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleRight;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            returnCoverBtn = CreateCraftedButton(bar, "Btn_ReturnCover", glassBtnSp, "返回封面", 142f, 44f, 20, new Color32(236, 248, 255, 255), out _);
            displaySettingsBtn = CreateCraftedButton(bar, "Btn_SaveDisplaySettings", glassBtnSp, "画面设置", 142f, 44f, 20, new Color32(236, 248, 255, 255), out _);
            muteBtn = CreateCraftedButton(bar, "Btn_SaveMute", glassBtnSp, "音乐: 开", 142f, 44f, 20, new Color32(236, 248, 255, 255), out muteBtnLabel);
        }

        void BuildThreePedestalColumns(RectTransform parent)
        {
            // L3: Wider 93% safe stage span (1780px) so all 3 save slots are large, clear & commanding!
            var stageRow = CreateRect("SanctuaryPedestalsRow", parent);
            stageRow.anchorMin = stageRow.anchorMax = new Vector2(0.5f, 0.5f);
            stageRow.pivot = new Vector2(0.5f, 0.5f);
            stageRow.anchoredPosition = new Vector2(0f, 22f);
            stageRow.sizeDelta = new Vector2(1780f, 770f);

            float[] xs = { -580f, 0f, 580f };
            for (int i = 0; i < 3; i++)
            {
                columns[i] = BuildSinglePedestalColumn(stageRow, i + 1, xs[i]);
            }
        }

        SlotColumnRefs BuildSinglePedestalColumn(RectTransform parent, int slotIdx, float xPos)
        {
            var colGo = new GameObject("SavePedestalCol_" + slotIdx.ToString("D2"), typeof(RectTransform), typeof(CanvasGroup));
            colGo.transform.SetParent(parent, false);
            var colRoot = colGo.GetComponent<RectTransform>();
            var colGroup = colGo.GetComponent<CanvasGroup>();
            colRoot.anchorMin = colRoot.anchorMax = new Vector2(0.5f, 0.5f);
            colRoot.pivot = new Vector2(0.5f, 0.5f);
            colRoot.anchoredPosition = new Vector2(xPos, 0f);
            colRoot.sizeDelta = new Vector2(552f, 760f);

            // 1. Vertical ethereal spotlight beam behind selected hero
            var beamGo = new GameObject("SelectionSpotlight", typeof(RectTransform), typeof(Image));
            beamGo.transform.SetParent(colRoot, false);
            var beamRt = beamGo.GetComponent<RectTransform>();
            beamRt.anchorMin = beamRt.anchorMax = new Vector2(0.5f, 0.5f);
            beamRt.anchoredPosition = new Vector2(0f, 165f);
            beamRt.sizeDelta = new Vector2(430f, 540f);
            var beamImg = beamGo.GetComponent<Image>();
            beamImg.sprite = verticalBeamSp;
            beamImg.color = new Color(0.75f, 0.94f, 1f, 0f);
            beamImg.raycastTarget = false;

            // 2. Soft golden-cyan floor aura beneath the 3x3 crystal pedestal
            var pGlowGo = new GameObject("PedestalSelectionGlow", typeof(RectTransform), typeof(Image));
            pGlowGo.transform.SetParent(colRoot, false);
            var pgRt = pGlowGo.GetComponent<RectTransform>();
            pgRt.anchorMin = pgRt.anchorMax = new Vector2(0.5f, 0.5f);
            pgRt.anchoredPosition = new Vector2(0f, 12f);
            pgRt.sizeDelta = new Vector2(570f, 236f);
            var pGlowImg = pGlowGo.GetComponent<Image>();
            pGlowImg.sprite = softGlowSp;
            pGlowImg.color = new Color(1f, 0.88f, 0.42f, 0f);
            pGlowImg.raycastTarget = false;

            // 3. Authentic Official 3x3 Nine-Grid Crystal Pedestal (larger L3 scale)
            var pedGo = new GameObject("CrystalPedestal", typeof(RectTransform), typeof(Image));
            pedGo.transform.SetParent(colRoot, false);
            var pedRt = pedGo.GetComponent<RectTransform>();
            pedRt.anchorMin = pedRt.anchorMax = new Vector2(0.5f, 0.5f);
            pedRt.anchoredPosition = new Vector2(0f, 22f);
            pedRt.sizeDelta = new Vector2(536f, 240f);
            var pedImg = pedGo.GetComponent<Image>();
            pedImg.sprite = pedestalIdleSp;
            pedImg.preserveAspect = true;
            pedImg.raycastTarget = false;

            // 4. Open-Air Character / Minimalist Empty '+' Seal Area
            var avGo = new GameObject("CharacterAvatar", typeof(RectTransform), typeof(Image));
            avGo.transform.SetParent(colRoot, false);
            var avRt = avGo.GetComponent<RectTransform>();
            avRt.anchorMin = avRt.anchorMax = new Vector2(0.5f, 0.5f);
            avRt.anchoredPosition = new Vector2(0f, 180f);
            avRt.sizeDelta = new Vector2(284f, 326f);
            var avImg = avGo.GetComponent<Image>();
            avImg.sprite = boyAvatarSp;
            avImg.preserveAspect = true;
            avImg.raycastTarget = false;

            var sealGo = new GameObject("EmptyStarSeal", typeof(RectTransform), typeof(Image));
            sealGo.transform.SetParent(colRoot, false);
            var sealRt = sealGo.GetComponent<RectTransform>();
            sealRt.anchorMin = sealRt.anchorMax = new Vector2(0.5f, 0.5f);
            sealRt.anchoredPosition = new Vector2(0f, 152f);
            sealRt.sizeDelta = new Vector2(132f, 132f);
            var sealImg = sealGo.GetComponent<Image>();
            sealImg.sprite = emptyStarSealSp;
            sealImg.preserveAspect = true;
            sealImg.raycastTarget = false;

            // 5. Enlarged Clean Smooth Rounded Sapphire-Glass Plaque (540x310)
            var plqGo = new GameObject("ArchivePlaque", typeof(RectTransform), typeof(Image));
            plqGo.transform.SetParent(colRoot, false);
            var plqRt = plqGo.GetComponent<RectTransform>();
            plqRt.anchorMin = plqRt.anchorMax = new Vector2(0.5f, 0.5f);
            plqRt.anchoredPosition = new Vector2(0f, -210f);
            plqRt.sizeDelta = new Vector2(540f, 310f);
            var plqImg = plqGo.GetComponent<Image>();
            plqImg.sprite = plaqueIdleSp;
            plqImg.raycastTarget = false;

            // === OCCUPIED SLOT CONTENT ===
            var occGo = new GameObject("OccupiedGroup", typeof(RectTransform));
            occGo.transform.SetParent(colRoot, false);
            var occRt = occGo.GetComponent<RectTransform>();
            StretchFull(occRt);
            avGo.transform.SetParent(occRt, true);

            var occPlq = CreateRect("OccupiedPlaqueInner", occRt);
            occPlq.anchorMin = occPlq.anchorMax = new Vector2(0.5f, 0.5f);
            occPlq.anchoredPosition = plqRt.anchoredPosition;
            occPlq.sizeDelta = plqRt.sizeDelta;

            // Header Row: Large Bold Pure-White Player Name + Clean Map Location Tag
            var nameTxt = CreateLabel(occPlq, "小奥奇", 33, Color.white, TextAlignmentOptions.MidlineLeft);
            RuntimeChineseFont.ApplyCrispStyle(nameTxt, useBoldFace: true, outlineColor: new Color32(6, 18, 46, 245), outlineWidth: 0.10f, withShadow: true, sharpness: 0.48f);
            nameTxt.enableAutoSizing = true;
            nameTxt.fontSizeMin = 20f;
            nameTxt.fontSizeMax = 33f;
            nameTxt.overflowMode = TextOverflowModes.Overflow;
            var nRt = nameTxt.rectTransform;
            nRt.anchorMin = nRt.anchorMax = new Vector2(0f, 1f);
            nRt.pivot = new Vector2(0f, 1f);
            nRt.anchoredPosition = new Vector2(28f, -14f);
            nRt.sizeDelta = new Vector2(314f, 54f);

            var badgeGo = new GameObject("MapBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(occPlq, false);
            var badgeRt = badgeGo.GetComponent<RectTransform>();
            badgeRt.anchorMin = badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.pivot = new Vector2(1f, 1f);
            badgeRt.anchoredPosition = new Vector2(-26f, -22f);
            badgeRt.sizeDelta = new Vector2(156f, 36f);
            var badgeImg = badgeGo.GetComponent<Image>();
            badgeImg.sprite = mapBadgeSp;
            badgeImg.raycastTarget = false;

            if (mapPinSp != null)
            {
                var pinGo = new GameObject("MapPin", typeof(RectTransform), typeof(Image));
                pinGo.transform.SetParent(badgeRt, false);
                var pinRt = pinGo.GetComponent<RectTransform>();
                pinRt.anchorMin = pinRt.anchorMax = new Vector2(0f, 0.5f);
                pinRt.pivot = new Vector2(0f, 0.5f);
                pinRt.anchoredPosition = new Vector2(12f, 0f);
                pinRt.sizeDelta = new Vector2(18f, 18f);
                var pImg = pinGo.GetComponent<Image>();
                pImg.sprite = mapPinSp;
                pImg.preserveAspect = true;
                pImg.raycastTarget = false;
            }

            var mapTxt = CreateLabel(badgeRt, "奥奇广场", 18, new Color32(214, 243, 255, 255), TextAlignmentOptions.Center);
            RuntimeChineseFont.ApplyCrispStyle(mapTxt, outlineColor: new Color32(8, 22, 54, 215), outlineWidth: 0.07f, withShadow: false, sharpness: 0.46f);
            StretchFull(mapTxt.rectTransform);
            mapTxt.rectTransform.offsetMin = new Vector2(22f, 0f);
            mapTxt.rectTransform.offsetMax = new Vector2(-8f, 0f);

            // L3 Stacked KPI Row: Strict Static-Label (muted cool slate) vs Dynamic-Number (big bold colored) Separation!
            var petValTxt = BuildStackedKpiCard(
                occPlq, "Kpi_Pets",
                posX: 26f, posY: -76f, width: 222f, height: 72f,
                iconSp: petBallIconSp,
                staticLabel: "收服精灵",
                valueColor: new Color32(120, 240, 255, 255),
                valueOutline: new Color32(6, 36, 68, 240));

            var goldValTxt = BuildStackedKpiCard(
                occPlq, "Kpi_Gold",
                posX: 258f, posY: -76f, width: 256f, height: 72f,
                iconSp: goldCoinIconSp,
                staticLabel: "持有金币",
                valueColor: new Color32(255, 227, 110, 255),
                valueOutline: new Color32(58, 34, 4, 240));

            // Quest Line Row: Crisp Amber Tag Pill + Readable Quest Summary
            var qTagGo = new GameObject("QuestTagPill", typeof(RectTransform), typeof(Image));
            qTagGo.transform.SetParent(occPlq, false);
            var qtRt = qTagGo.GetComponent<RectTransform>();
            qtRt.anchorMin = qtRt.anchorMax = new Vector2(0f, 1f);
            qtRt.pivot = new Vector2(0f, 1f);
            qtRt.anchoredPosition = new Vector2(26f, -162f);
            qtRt.sizeDelta = new Vector2(58f, 28f);
            var qtImg = qTagGo.GetComponent<Image>();
            qtImg.sprite = questTagSp;
            qtImg.color = questTagSp != null ? Color.white : new Color(1f, 0.88f, 0.48f, 0.22f);
            qtImg.raycastTarget = false;

            var questTagTxt = CreateLabel(qtRt, "主线", 15, new Color32(255, 227, 136, 255), TextAlignmentOptions.Center);
            RuntimeChineseFont.ApplyCrispStyle(questTagTxt, useBoldFace: true, withOutline: false, withShadow: false, sharpness: 0.46f);
            StretchFull(questTagTxt.rectTransform);

            var questBodyTxt = CreateLabel(occPlq, "探索奥奇广场", 18, new Color32(198, 222, 246, 238), TextAlignmentOptions.MidlineLeft);
            RuntimeChineseFont.ApplyCrispStyle(questBodyTxt, useBoldFace: false, withOutline: false, withShadow: false, sharpness: 0.44f);
            questBodyTxt.overflowMode = TextOverflowModes.Overflow;
            var qbRt = questBodyTxt.rectTransform;
            qbRt.anchorMin = qbRt.anchorMax = new Vector2(0f, 1f);
            qbRt.pivot = new Vector2(0f, 1f);
            qbRt.anchoredPosition = new Vector2(94f, -158f);
            qbRt.sizeDelta = new Vector2(420f, 36f);

            // Subtle divider line above pet strip
            var divGo = new GameObject("TeamDivider", typeof(RectTransform), typeof(Image));
            divGo.transform.SetParent(occPlq, false);
            var divRt = divGo.GetComponent<RectTransform>();
            divRt.anchorMin = divRt.anchorMax = new Vector2(0.5f, 0f);
            divRt.pivot = new Vector2(0.5f, 0.5f);
            divRt.anchoredPosition = new Vector2(0f, 112f);
            divRt.sizeDelta = new Vector2(488f, 1f);
            divGo.GetComponent<Image>().color = new Color(0.62f, 0.86f, 1f, 0.20f);
            divGo.GetComponent<Image>().raycastTarget = false;

            // Enlarged Deployed 1~5 Team Pet Portrait Strip (78x78 clean rounded sockets)
            var petRow = CreateRect("TeamPetsRow", occPlq);
            petRow.anchorMin = petRow.anchorMax = new Vector2(0.5f, 0f);
            petRow.pivot = new Vector2(0.5f, 0f);
            petRow.anchoredPosition = new Vector2(0f, 20f);
            petRow.sizeDelta = new Vector2(492f, 82f);
            var phlg = petRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            phlg.spacing = 12f;
            phlg.childAlignment = TextAnchor.MiddleCenter;
            phlg.childControlWidth = false;
            phlg.childControlHeight = false;
            phlg.childForceExpandWidth = false;
            phlg.childForceExpandHeight = false;

            var petIcons = new Image[5];
            var petSlotGos = new GameObject[5];
            var petLvTxts = new TextMeshProUGUI[5];
            for (int k = 0; k < 5; k++)
            {
                var pSlot = new GameObject("PetSlot_" + k.ToString(), typeof(RectTransform), typeof(Image));
                pSlot.transform.SetParent(petRow, false);
                var pRt = pSlot.GetComponent<RectTransform>();
                pRt.sizeDelta = new Vector2(78f, 78f);
                var frameImg = pSlot.GetComponent<Image>();
                frameImg.sprite = petSocketSp;
                frameImg.raycastTarget = false;

                var iconGo = new GameObject("PetIcon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(pRt, false);
                var iRt = iconGo.GetComponent<RectTransform>();
                iRt.anchorMin = Vector2.zero;
                iRt.anchorMax = Vector2.one;
                iRt.offsetMin = new Vector2(6f, 6f);
                iRt.offsetMax = new Vector2(-6f, -6f);
                var iImg = iconGo.GetComponent<Image>();
                iImg.preserveAspect = true;
                iImg.raycastTarget = false;

                var lvBg = new GameObject("LvPill", typeof(RectTransform), typeof(Image));
                lvBg.transform.SetParent(pRt, false);
                var lbRt = lvBg.GetComponent<RectTransform>();
                lbRt.anchorMin = new Vector2(0f, 0f);
                lbRt.anchorMax = new Vector2(1f, 0f);
                lbRt.pivot = new Vector2(0.5f, 0f);
                lbRt.anchoredPosition = new Vector2(0f, 3f);
                lbRt.sizeDelta = new Vector2(-10f, 20f);
                lvBg.GetComponent<Image>().color = new Color(0.03f, 0.08f, 0.22f, 0.88f);
                lvBg.GetComponent<Image>().raycastTarget = false;

                var lvTxt = CreateLabel(lbRt, "Lv.1", 14, new Color32(255, 240, 168, 255), TextAlignmentOptions.Center);
                RuntimeChineseFont.ApplyCrispStyle(lvTxt, useBoldFace: true, withOutline: false, withShadow: false, sharpness: 0.45f);
                StretchFull(lvTxt.rectTransform);

                petSlotGos[k] = pSlot;
                petIcons[k] = iImg;
                petLvTxts[k] = lvTxt;
            }

            // === EMPTY SLOT CONTENT ===
            var empGo = new GameObject("EmptyGroup", typeof(RectTransform));
            empGo.transform.SetParent(colRoot, false);
            var empRt = empGo.GetComponent<RectTransform>();
            StretchFull(empRt);
            sealGo.transform.SetParent(empRt, true);

            var empPlq = CreateRect("EmptyPlaqueInner", empRt);
            empPlq.anchorMin = empPlq.anchorMax = new Vector2(0.5f, 0.5f);
            empPlq.anchoredPosition = plqRt.anchoredPosition;
            empPlq.sizeDelta = plqRt.sizeDelta;

            var empTitle = CreateLabel(empPlq, "开启新的冒险", 32, new Color32(236, 247, 255, 248), TextAlignmentOptions.Center);
            empTitle.gameObject.name = "EmptyTitle";
            RuntimeChineseFont.ApplyCrispStyle(empTitle, outlineColor: new Color32(8, 22, 56, 235), outlineWidth: 0.09f, withShadow: false, sharpness: 0.46f);
            var etRt = empTitle.rectTransform;
            etRt.anchorMin = etRt.anchorMax = new Vector2(0.5f, 0.5f);
            etRt.anchoredPosition = new Vector2(0f, 22f);
            etRt.sizeDelta = new Vector2(440f, 52f);

            var empSub = CreateLabel(empPlq, $"空存档位 0{slotIdx} · 点击选择后开启旅程", 19, new Color32(164, 206, 242, 220), TextAlignmentOptions.Center);
            empSub.gameObject.name = "EmptySub";
            var esRt = empSub.rectTransform;
            esRt.anchorMin = esRt.anchorMax = new Vector2(0.5f, 0.5f);
            esRt.anchoredPosition = new Vector2(0f, -26f);
            esRt.sizeDelta = new Vector2(460f, 34f);

            // 6. Full-column invisible click/hover catcher
            var hitGo = new GameObject("ColumnHitCatcher", typeof(RectTransform), typeof(Image), typeof(Button));
            hitGo.transform.SetParent(colRoot, false);
            var hitRt = hitGo.GetComponent<RectTransform>();
            hitRt.anchorMin = hitRt.anchorMax = new Vector2(0.5f, 0.5f);
            hitRt.anchoredPosition = new Vector2(0f, -4f);
            hitRt.sizeDelta = new Vector2(544f, 736f);
            hitGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            var btn = hitGo.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;

            var colRef = new SlotColumnRefs
            {
                SlotIndex = slotIdx,
                RootRt = colRoot,
                ColGroup = colGroup,
                SpotlightBeamImg = beamImg,
                PedestalGlowImg = pGlowImg,
                PedestalImg = pedImg,
                PlaqueImg = plqImg,
                OccupiedGroup = occGo,
                EmptyGroup = empGo,
                AvatarImg = avImg,
                AvatarRt = avRt,
                EmptySealRt = sealRt,
                MapBadgeTxt = mapTxt,
                PlayerNameTxt = nameTxt,
                PetCountValTxt = petValTxt,
                GoldValTxt = goldValTxt,
                QuestTagTxt = questTagTxt,
                QuestBodyTxt = questBodyTxt,
                PetIcons = petIcons,
                PetSlotGos = petSlotGos,
                PetLevelTxts = petLvTxts,
                BasePos = new Vector2(xPos, 0f),
                AvatarBasePos = avRt.anchoredPosition,
                SealBasePos = sealRt.anchoredPosition
            };

            btn.onClick.AddListener(() => OnColumnClicked(colRef));
            hitGo.AddComponent<HoverPressProxy>().Init(h => colRef.IsHovered = h, null);
            return colRef;
        }

        TextMeshProUGUI BuildStackedKpiCard(
            RectTransform parent,
            string name,
            float posX,
            float posY,
            float width,
            float height,
            Sprite iconSp,
            string staticLabel,
            Color32 valueColor,
            Color32 valueOutline)
        {
            var cardGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(parent, false);
            var cRt = cardGo.GetComponent<RectTransform>();
            cRt.anchorMin = cRt.anchorMax = new Vector2(0f, 1f);
            cRt.pivot = new Vector2(0f, 1f);
            cRt.anchoredPosition = new Vector2(posX, posY);
            cRt.sizeDelta = new Vector2(width, height);
            var cImg = cardGo.GetComponent<Image>();
            cImg.sprite = kpiChipSp;
            cImg.color = kpiChipSp != null ? Color.white : new Color(0.03f, 0.09f, 0.22f, 0.72f);
            cImg.raycastTarget = false;

            if (iconSp != null)
            {
                var icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                icGo.transform.SetParent(cRt, false);
                var icRt = icGo.GetComponent<RectTransform>();
                icRt.anchorMin = icRt.anchorMax = new Vector2(0f, 0.5f);
                icRt.pivot = new Vector2(0f, 0.5f);
                icRt.anchoredPosition = new Vector2(14f, 0f);
                icRt.sizeDelta = new Vector2(40f, 40f);
                var icImg = icGo.GetComponent<Image>();
                icImg.sprite = iconSp;
                icImg.preserveAspect = true;
                icImg.raycastTarget = false;
            }

            // Static UI Label (muted cool slate, smaller non-bold face)
            var lbl = CreateLabel(cRt, staticLabel, 14, new Color32(132, 172, 212, 225), TextAlignmentOptions.MidlineLeft);
            RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: false, withOutline: false, withShadow: false, sharpness: 0.42f);
            lbl.overflowMode = TextOverflowModes.Overflow;
            var lRt = lbl.rectTransform;
            lRt.anchorMin = lRt.anchorMax = new Vector2(0f, 1f);
            lRt.pivot = new Vector2(0f, 1f);
            lRt.anchoredPosition = new Vector2(64f, -6f);
            lRt.sizeDelta = new Vector2(width - 74f, 24f);

            // Dynamic Data Value (large bold high-contrast semantic color; Overflow + AutoSize prevents TMP vertical clipping!)
            var val = CreateLabel(cRt, "0", 29, valueColor, TextAlignmentOptions.MidlineLeft);
            RuntimeChineseFont.ApplyCrispStyle(val, useBoldFace: true, outlineColor: valueOutline, outlineWidth: 0.08f, withShadow: true, sharpness: 0.48f);
            val.enableAutoSizing = true;
            val.fontSizeMin = 18f;
            val.fontSizeMax = 29f;
            val.overflowMode = TextOverflowModes.Overflow;
            var vRt = val.rectTransform;
            vRt.anchorMin = vRt.anchorMax = new Vector2(0f, 1f);
            vRt.pivot = new Vector2(0f, 1f);
            vRt.anchoredPosition = new Vector2(64f, -24f);
            vRt.sizeDelta = new Vector2(width - 74f, 46f);
            return val;
        }

        void BuildBottomActionBar(RectTransform parent)
        {
            var bar = CreateRect("SaveBottomBar", parent);
            bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.anchoredPosition = new Vector2(0f, 12f);
            bar.sizeDelta = new Vector2(1060f, 128f);

            deleteSaveBtn = CreateCraftedButton(bar, "Btn_DeleteSave", dangerBtnSp, "删除当前存档", 176f, 46f, 19, new Color32(255, 220, 216, 255), out _);
            var dRt = (RectTransform)deleteSaveBtn.transform;
            dRt.anchorMin = dRt.anchorMax = new Vector2(0f, 0.5f);
            dRt.pivot = new Vector2(0f, 0.5f);
            dRt.anchoredPosition = new Vector2(16f, 0f);
            deleteBtnGroup = deleteSaveBtn.gameObject.AddComponent<CanvasGroup>();

            // Center: E1 Star-Wing Minimalist Cinema Hero CTA (100% harmonized with Cover B3!)
            var eGo = new GameObject("Btn_EnterWorld_E1", typeof(RectTransform), typeof(Image), typeof(Button), typeof(RectMask2D));
            eGo.transform.SetParent(bar, false);
            enterBtnRt = eGo.GetComponent<RectTransform>();
            enterBtnRt.anchorMin = enterBtnRt.anchorMax = new Vector2(0.5f, 0.5f);
            enterBtnRt.pivot = new Vector2(0.5f, 0.5f);
            enterBtnRt.anchoredPosition = Vector2.zero;
            enterBtnRt.sizeDelta = new Vector2(560f, 126f);

            enterBtnImg = eGo.GetComponent<Image>();
            if (ctaEnterSp != null)
            {
                enterBtnImg.sprite = ctaEnterSp;
                enterBtnImg.preserveAspect = true;
                enterBtnImg.color = Color.white;
            }
            else
            {
                enterBtnImg.color = new Color(0f, 0f, 0f, 0.001f);
            }

            enterWorldBtn = eGo.GetComponent<Button>();
            enterWorldBtn.transition = Selectable.Transition.None;
            eGo.AddComponent<HoverPressProxy>().Init(h => isEnterHovered = h, p => isEnterPressed = p);

            var sheenGo = new GameObject("EnterE1Sheen", typeof(RectTransform), typeof(Image));
            sheenGo.transform.SetParent(enterBtnRt, false);
            enterSheenRt = sheenGo.GetComponent<RectTransform>();
            enterSheenRt.anchorMin = enterSheenRt.anchorMax = new Vector2(0.5f, 0.5f);
            enterSheenRt.sizeDelta = new Vector2(115f, 160f);
            enterSheenRt.localRotation = Quaternion.Euler(0f, 0f, -22f);
            var shImg = sheenGo.GetComponent<Image>();
            shImg.sprite = sheenSp;
            shImg.color = new Color(1f, 0.99f, 0.85f, 0.38f);
            shImg.raycastTarget = false;

            enterFallbackLabel = CreateLabel(enterBtnRt, "进入奥奇世界", 38, new Color32(255, 248, 212, 255), TextAlignmentOptions.Center);
            RuntimeChineseFont.ApplyCrispStyle(enterFallbackLabel, outlineColor: new Color32(10, 32, 82, 250), outlineWidth: 0.12f, withShadow: true, sharpness: 0.50f);
            StretchFull(enterFallbackLabel.rectTransform);
            enterFallbackLabel.gameObject.SetActive(ctaEnterSp == null);

            exitGameBtn = CreateCraftedButton(bar, "Btn_ExitGame", glassBtnSp, "退出游戏", 168f, 46f, 19, new Color32(236, 248, 255, 255), out _);
            var xRt = (RectTransform)exitGameBtn.transform;
            xRt.anchorMin = xRt.anchorMax = new Vector2(1f, 0.5f);
            xRt.pivot = new Vector2(1f, 0.5f);
            xRt.anchoredPosition = new Vector2(-16f, 0f);
        }

        Button CreateCraftedButton(RectTransform parent, string name, Sprite skin, string caption, float w, float h, int fontSize, Color textCol, out TextMeshProUGUI lblOut)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(w, h);
            var img = go.GetComponent<Image>();
            img.sprite = skin;
            img.color = skin != null ? Color.white : new Color(0.08f, 0.22f, 0.48f, 0.82f);

            var btn = go.GetComponent<Button>();
            var cols = btn.colors;
            cols.normalColor = Color.white;
            cols.highlightedColor = new Color(1.18f, 1.24f, 1.35f, 1f);
            cols.pressedColor = new Color(0.84f, 0.90f, 0.98f, 1f);
            btn.colors = cols;

            var lbl = CreateLabel(rt, caption, fontSize, textCol, TextAlignmentOptions.Center);
            RuntimeChineseFont.ApplyCrispStyle(lbl, outlineColor: new Color32(6, 18, 48, 235), outlineWidth: 0.08f, withShadow: false, sharpness: 0.46f);
            StretchFull(lbl.rectTransform);
            lblOut = lbl;
            return btn;
        }

        void BindEvents()
        {
            enterWorldBtn.onClick.AddListener(() => onEnterSelectedSlot?.Invoke());
            deleteSaveBtn.onClick.AddListener(() => onRequestDelete?.Invoke());
            returnCoverBtn.onClick.AddListener(() => onReturnCover?.Invoke());
            displaySettingsBtn.onClick.AddListener(() => onOpenSettings?.Invoke());
            exitGameBtn.onClick.AddListener(() => onExitGame?.Invoke());
            muteBtn.onClick.AddListener(() => WorldBgmPlayer.EnsureInstance().ToggleMute());

            var bgm = WorldBgmPlayer.EnsureInstance();
            bgm.OnMuteChanged -= RefreshMuteLabel;
            bgm.OnMuteChanged += RefreshMuteLabel;
            RefreshMuteLabel(bgm.IsMuted);
        }

        void RefreshMuteLabel(bool muted)
        {
            if (muteBtnLabel == null) return;
            muteBtnLabel.text = muted ? "音乐: 关" : "音乐: 开";
            muteBtnLabel.color = muted ? new Color32(255, 194, 176, 235) : new Color32(236, 248, 255, 255);
        }

        void OnColumnClicked(SlotColumnRefs col)
        {
            // Selecting a save slot only focuses it; entering the game is strictly gated by the bottom Hero CTA button.
            onSelectSlot?.Invoke(col.SlotIndex);
        }

        void Update()
        {
            if (revealProgress <= 0.005f) return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            elapsed += dt;

            Vector2 targetPtr = Vector2.zero;
            if (Screen.width > 0 && Screen.height > 0)
            {
                float nx = Mathf.Clamp((Input.mousePosition.x / Screen.width) * 2f - 1f, -1f, 1f);
                float ny = Mathf.Clamp((Input.mousePosition.y / Screen.height) * 2f - 1f, -1f, 1f);
                targetPtr = new Vector2(nx, ny);
            }
            float driftX = Mathf.Sin(elapsed * 0.28f) * 0.16f;
            float driftY = Mathf.Cos(elapsed * 0.22f) * 0.12f;
            float damp = 1f - Mathf.Exp(-4.2f * dt);
            smoothedPtr = Vector2.Lerp(smoothedPtr, new Vector2(targetPtr.x * 0.65f + driftX, targetPtr.y * 0.55f + driftY), damp);

            if (sanctuaryBgRt != null)
            {
                sanctuaryBgRt.anchoredPosition = new Vector2(-smoothedPtr.x * 18f, -smoothedPtr.y * 9f);
                float sc = 1.055f + Mathf.Sin(elapsed * 0.38f) * 0.007f;
                sanctuaryBgRt.localScale = new Vector3(sc, sc, 1f);
            }

            if (magicCircleRt != null)
            {
                magicCircleRt.anchoredPosition = new Vector2(-smoothedPtr.x * 26f, 108f - smoothedPtr.y * 13f);
                magicCircleRt.localRotation = Quaternion.Euler(0f, 0f, -elapsed * 7.2f);
                float pulse = 1f + Mathf.Sin(elapsed * 1.15f) * 0.018f;
                magicCircleRt.localScale = new Vector3(pulse, pulse, 1f);
                if (magicCircleImg != null)
                {
                    float a = 0.58f + 0.10f * Mathf.Sin(elapsed * 1.45f);
                    magicCircleImg.color = new Color(1f, 1f, 1f, a);
                }
            }

            for (int i = 0; i < starMotes.Count; i++)
            {
                var m = starMotes[i];
                m.Pos.y += m.SpeedY * dt;
                if (m.Pos.y > 560f) m.Pos.y = -560f;
                float xOff = Mathf.Sin(elapsed * m.DriftFreq + m.Phase) * m.DriftAmp;
                m.Rt.anchoredPosition = new Vector2(m.Pos.x + xOff - smoothedPtr.x * 22f, m.Pos.y - smoothedPtr.y * 10f);
                float tw = 0.55f + 0.45f * Mathf.Sin(elapsed * 2.4f + m.Phase);
                float edgeFade = Mathf.Clamp01(1f - Mathf.Abs(m.Pos.y) / 560f);
                Color c = m.BaseCol;
                c.a = m.BaseAlpha * tw * Mathf.Clamp01(edgeFade * 2.4f);
                m.Img.color = c;
            }

            if (logoSheenRt != null)
            {
                float cyc = (elapsed + 1.2f) % 4.4f;
                logoSheenRt.anchoredPosition = cyc < 0.85f
                    ? new Vector2(Mathf.Lerp(-210f, 210f, SmoothStep(cyc / 0.85f)), 0f)
                    : new Vector2(-260f, 0f);
            }

            // L3 Strong Focus Hierarchy: Selected slot enlarges to 1.055x & full brightness;
            // unselected slots gently recede to 0.905x & 0.78 alpha (lifting slightly on hover)!
            for (int i = 0; i < columns.Length; i++)
            {
                var c = columns[i];
                if (c == null) continue;
                bool isSel = c.SlotIndex == selectedSlot;
                c.SelectT = Mathf.MoveTowards(c.SelectT, isSel ? 1f : 0f, dt * 6.5f);
                c.HoverT = Mathf.MoveTowards(c.HoverT, c.IsHovered ? 1f : 0f, dt * 7.5f);

                float selE = SmoothStep(c.SelectT);
                float hovE = SmoothStep(c.HoverT);

                float sc = Mathf.Lerp(0.905f, 1.055f, selE) + hovE * (1f - selE) * 0.030f;
                float lift = Mathf.Lerp(-8f, 14f, selE) + hovE * (1f - selE) * 6f;
                float colAlpha = Mathf.Lerp(0.78f, 1.0f, selE) + hovE * (1f - selE) * 0.14f;

                c.RootRt.anchoredPosition = new Vector2(c.BasePos.x, c.BasePos.y + lift);
                c.RootRt.localScale = new Vector3(sc, sc, 1f);
                if (c.ColGroup != null) c.ColGroup.alpha = Mathf.Clamp01(colAlpha);

                float pulse = 0.86f + 0.14f * Mathf.Sin(elapsed * 2.4f);
                c.SpotlightBeamImg.color = new Color(0.76f, 0.94f, 1f, selE * 0.36f * pulse);
                c.PedestalGlowImg.color = new Color(1f, 0.88f, 0.44f, selE * 0.38f * pulse);

                if (c.OccupiedGroup.activeSelf && c.AvatarRt != null)
                {
                    float bob = isSel ? Mathf.Sin(elapsed * 2.3f) * 5.2f : Mathf.Sin(elapsed * 1.4f + i * 1.5f) * 1.8f;
                    c.AvatarRt.anchoredPosition = c.AvatarBasePos + new Vector2(0f, bob);
                }
                else if (c.EmptyGroup.activeSelf && c.EmptySealRt != null)
                {
                    float sealBob = Mathf.Sin(elapsed * 2.0f + i) * 6.0f;
                    c.EmptySealRt.anchoredPosition = c.SealBasePos + new Vector2(0f, sealBob);
                    float ss = 1f + Mathf.Sin(elapsed * 2.6f) * (isSel ? 0.06f : 0.03f);
                    c.EmptySealRt.localScale = new Vector3(ss, ss, 1f);
                }
            }

            if (enterBtnRt != null)
            {
                enterHoverT = Mathf.MoveTowards(enterHoverT, isEnterHovered ? 1f : 0f, dt * 8f);
                float breath = 1f + Mathf.Sin(elapsed * 2.0f) * 0.012f;
                float hoverSc = Mathf.Lerp(1f, 1.072f, SmoothStep(enterHoverT));
                float pressSc = isEnterPressed ? 0.96f : 1f;
                float fs = breath * hoverSc * pressSc;
                enterBtnRt.localScale = new Vector3(fs, fs, 1f);
            }
            if (enterSheenRt != null)
            {
                float cyc = elapsed % 3.6f;
                enterSheenRt.anchoredPosition = cyc < 0.82f
                    ? new Vector2(Mathf.Lerp(-340f, 340f, SmoothStep(cyc / 0.82f)), 0f)
                    : new Vector2(-420f, 0f);
            }
        }

        // === Asset & Minimal VFX Texture Helpers ===

        Sprite LoadExternalSprite(string relPath)
        {
            string full = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), relPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return null;
            byte[] bytes = File.ReadAllBytes(full);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes)) { Destroy(tex); return null; }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            return OwnSprite(tex);
        }

        Sprite OwnSprite(Texture2D tex)
        {
            ownedAssets.Add(tex);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            ownedAssets.Add(sp);
            return sp;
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

        static Texture2D BuildRadialGlow(int size, float power)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy)), power);
                    cols[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildVerticalSpotlightTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float ty = (float)y / (h - 1);
                float vFade = Mathf.Sin(ty * Mathf.PI) * Mathf.Lerp(1.0f, 0.45f, ty);
                float coneWidth = Mathf.Lerp(0.95f, 0.60f, ty);
                for (int x = 0; x < w; x++)
                {
                    float u = ((float)x / (w - 1)) * 2f - 1f;
                    float hFade = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u) / coneWidth), 1.9f);
                    byte a = (byte)(Mathf.Clamp01(vFade * hFade) * 255f);
                    cols[y * w + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildHorizontalSheen(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            for (int x = 0; x < w; x++)
            {
                float u = ((float)x / (w - 1)) * 2f - 1f;
                float bar = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u)), 2.2f);
                byte a = (byte)(Mathf.Clamp01(bar * 0.88f) * 255f);
                for (int y = 0; y < h; y++) cols[y * w + x] = new Color32(255, 255, 245, a);
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildMapPillTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            float r = h * 0.5f - 1.5f;
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            float bx = cx - r;
            float by = cy - r;
            var fillCol = new Color32(24, 72, 146, 134);
            var rimCol = new Color32(158, 224, 255, 196);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - cx) - bx, 0f);
                    float dy = Mathf.Max(Mathf.Abs(y - cy) - by, 0f);
                    float sdf = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    float alpha = Mathf.Clamp01(0.5f - sdf);
                    if (alpha <= 0.001f) { cols[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    float rim = Mathf.Clamp01(1f - Mathf.Abs(sdf + 0.9f) / 1.15f);
                    Color32 c = Color32.Lerp(fillCol, rimCol, rim);
                    c.a = (byte)(alpha * Mathf.Max(fillCol.a, (byte)(rim * rimCol.a)));
                    cols[y * w + x] = c;
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        sealed class HoverPressProxy : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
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
