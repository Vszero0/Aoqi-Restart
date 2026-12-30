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
    /// V1 Redesigned Save Select UI:
    /// Floats cleanly over the live bokeh-blurred P003 parallax world with 3 modern Frosted-Crystal Adventure Cards,
    /// showcasing each slot's character portrait, map badge, quest progress, and REAL deployed 1~5 battle team pet avatars!
    /// All dynamically created textures/sprites are tracked and destroyed in OnDestroy().
    /// </summary>
    public sealed class TitleSaveCardsView : MonoBehaviour
    {
        const string LogoRelPath = "ui/cover/cover_aoqi_logo.png";
        const string SaveHeaderRelPath = "ui/cover/save_header_title.png";

        sealed class SlotCardRefs
        {
            public int SlotIndex;
            public RectTransform RootRt;
            public Image CardBgImg;
            public Image SelectionGlowImg;
            public GameObject OccupiedGroup;
            public GameObject EmptyGroup;
            public Image AvatarImg;
            public RectTransform AvatarRt;
            public TextMeshProUGUI MapBadgeTxt;
            public TextMeshProUGUI PlayerNameTxt;
            public TextMeshProUGUI StatsTxt;
            public TextMeshProUGUI QuestTxt;
            public Image[] PetIcons;
            public GameObject[] PetSlotGos;
            public TextMeshProUGUI[] PetLevelTxts;
            public bool IsHovered;
            public float HoverT;
            public float SelectT;
            public Vector2 AvatarBasePos;
            public float LastClickTime;
        }

        CanvasGroup rootGroup;
        RectTransform contentLiftRt;
        RectTransform logoSheenRt;
        RectTransform enterBtnRt;
        RectTransform enterSheenRt;
        TextMeshProUGUI enterBtnLabel;
        TextMeshProUGUI muteBtnLabel;
        Button enterWorldBtn;
        Button deleteSaveBtn;
        CanvasGroup deleteBtnGroup;
        Button exitGameBtn;
        Button returnCoverBtn;
        Button displaySettingsBtn;
        Button muteBtn;

        readonly SlotCardRefs[] cards = new SlotCardRefs[3];
        readonly List<UnityEngine.Object> ownedAssets = new List<UnityEngine.Object>();
        readonly Dictionary<int, Sprite> petAvatarCache = new Dictionary<int, Sprite>();

        Sprite boyAvatarSp;
        Sprite girlAvatarSp;
        TMP_FontAsset sharedFont;

        Sprite cardIdleSp;
        Sprite cardSelectedSp;
        Sprite cardEmptySp;
        Sprite cardEmptySelSp;
        Sprite softGlowSp;
        Sprite sheenSp;
        Sprite mapBadgeSp;
        Sprite petFrameSp;
        Sprite glassPillSp;
        Sprite dangerPillSp;
        Sprite primaryBtnSp;
        Sprite plusCircleSp;

        Action<int> onSelectSlot;
        Action onEnterSelectedSlot;
        Action onRequestDelete;
        Action onReturnCover;
        Action onOpenSettings;
        Action onExitGame;

        int selectedSlot = 1;
        bool isEnterHovered;
        float enterHoverT;
        float elapsed;
        float revealProgress;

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
            var go = new GameObject("TitleSaveCardsView_V1", typeof(RectTransform), typeof(CanvasGroup));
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
            view.BuildProceduralSkins();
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
                float liftY = (1f - revealProgress) * -42f;
                contentLiftRt.anchoredPosition = new Vector2(0f, liftY);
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

            for (int i = 0; i < cards.Length; i++)
            {
                var c = cards[i];
                if (c == null) continue;
                PlayerSaveProfile data = flow.LoadSlot(c.SlotIndex);
                bool exists = data != null;
                bool unreadable = !exists && flow.HasSlotFile(c.SlotIndex);
                bool isSel = c.SlotIndex == selectedSlot;

                if (isSel)
                {
                    selExists = exists;
                    selUnreadable = unreadable;
                }

                c.OccupiedGroup.SetActive(exists);
                c.EmptyGroup.SetActive(!exists);

                if (exists)
                {
                    c.CardBgImg.sprite = isSel ? cardSelectedSp : cardIdleSp;
                    c.AvatarImg.sprite = (data.Gender == 1 && girlAvatarSp != null) ? girlAvatarSp : boyAvatarSp;
                    c.PlayerNameTxt.text = string.IsNullOrWhiteSpace(data.PlayerName) ? $"小奥奇{c.SlotIndex}" : data.PlayerName;
                    c.MapBadgeTxt.text = mapNameResolver != null ? mapNameResolver(data.CurrentMapId) : "奥奇广场";
                    int petCount = data.OwnedPets != null ? data.OwnedPets.Count : 0;
                    c.StatsTxt.text = $"已收服 {petCount} 只精灵  ·  金币 {data.Gold:N0}";
                    string qSum = data.MainQuest != null && !string.IsNullOrWhiteSpace(data.MainQuest.Summary)
                        ? data.MainQuest.Summary
                        : "奥奇大陆自由冒险中";
                    c.QuestTxt.text = qSum;
                    PopulateTeamPets(c, data);
                }
                else
                {
                    c.CardBgImg.sprite = isSel ? cardEmptySelSp : cardEmptySp;
                    var emptyTitle = c.EmptyGroup.transform.Find("EmptyTitle")?.GetComponent<TextMeshProUGUI>();
                    var emptySub = c.EmptyGroup.transform.Find("EmptySub")?.GetComponent<TextMeshProUGUI>();
                    if (emptyTitle != null) emptyTitle.text = unreadable ? $"存档 {c.SlotIndex} 读取异常" : "开启新的冒险";
                    if (emptySub != null) emptySub.text = unreadable ? "存档文件已损坏，无法读取" : "空存档位 · 点击选择后开启旅程";
                }
            }

            if (enterWorldBtn != null) enterWorldBtn.interactable = !selUnreadable;
            if (enterBtnLabel != null) enterBtnLabel.text = selExists ? "进入奥奇世界" : "开启新的冒险";
            if (deleteSaveBtn != null) deleteSaveBtn.interactable = selExists;
            if (deleteBtnGroup != null) deleteBtnGroup.alpha = selExists ? 1f : 0.36f;
        }

        void PopulateTeamPets(SlotCardRefs card, PlayerSaveProfile data)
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

                // Prefer real deployed formation pets first!
                if (data.Tactics != null && data.Tactics.SlotPetInstanceIds != null)
                {
                    for (int s = 0; s < data.Tactics.SlotPetInstanceIds.Length && shown.Count < 5; s++)
                    {
                        string pid = data.Tactics.SlotPetInstanceIds[s];
                        if (!string.IsNullOrEmpty(pid) && byId.TryGetValue(pid, out var pet) && !shown.Contains(pet))
                            shown.Add(pet);
                    }
                }

                // Fallback: fill remaining slots with bag pets if formation has fewer than 5
                if (shown.Count == 0)
                {
                    for (int i = 0; i < data.OwnedPets.Count && shown.Count < 5; i++)
                    {
                        var p = data.OwnedPets[i];
                        if (p != null && p.StorageZone == PetStorageZone.Bag)
                            shown.Add(p);
                    }
                }
            }

            for (int i = 0; i < card.PetSlotGos.Length; i++)
            {
                bool has = i < shown.Count;
                card.PetSlotGos[i].SetActive(has);
                if (!has) continue;

                var pet = shown[i];
                Sprite av = GetPetAvatarSprite(pet.UnitId);
                card.PetIcons[i].sprite = av;
                card.PetIcons[i].color = av != null ? Color.white : new Color(0.28f, 0.45f, 0.72f, 0.8f);
                card.PetLevelTxts[i].text = "Lv." + pet.Level.ToString();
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

        void BuildProceduralSkins()
        {
            softGlowSp = OwnSprite(BuildRadialGlow(96, 2.0f));
            sheenSp = OwnSprite(BuildHorizontalSheen(96, 16));
            cardIdleSp = OwnSprite(BuildCardTexture(436, 560, 26f,
                new Color32(16, 42, 90, 206), new Color32(8, 22, 54, 228),
                new Color32(130, 206, 255, 160), 2.2f, false));
            cardSelectedSp = OwnSprite(BuildCardTexture(436, 560, 26f,
                new Color32(24, 62, 132, 228), new Color32(10, 28, 70, 242),
                new Color32(255, 222, 114, 255), 3.4f, false));
            cardEmptySp = OwnSprite(BuildCardTexture(436, 560, 26f,
                new Color32(12, 30, 66, 142), new Color32(8, 20, 46, 168),
                new Color32(148, 212, 255, 155), 2.2f, true));
            cardEmptySelSp = OwnSprite(BuildCardTexture(436, 560, 26f,
                new Color32(20, 50, 104, 182), new Color32(10, 28, 66, 206),
                new Color32(255, 224, 122, 248), 3.2f, true));
            mapBadgeSp = OwnSprite(BuildPillTexture(148, 36, 17f,
                new Color32(255, 216, 98, 56), new Color32(235, 168, 42, 48),
                new Color32(255, 224, 128, 210), 1.8f));
            petFrameSp = OwnSprite(BuildCardTexture(66, 66, 12f,
                new Color32(10, 26, 60, 232), new Color32(6, 16, 40, 244),
                new Color32(255, 222, 120, 215), 2.0f, false));
            glassPillSp = OwnSprite(BuildPillTexture(168, 46, 22f,
                new Color32(18, 48, 102, 198), new Color32(10, 28, 66, 216),
                new Color32(148, 216, 255, 195), 1.8f));
            dangerPillSp = OwnSprite(BuildPillTexture(180, 48, 23f,
                new Color32(88, 30, 52, 204), new Color32(52, 16, 32, 222),
                new Color32(255, 152, 146, 205), 1.8f));
            primaryBtnSp = OwnSprite(BuildGoldCtaPillTexture(360, 74));
            plusCircleSp = OwnSprite(BuildPlusCircleTexture(96));
        }

        void BuildLayout()
        {
            rootGroup = GetComponent<CanvasGroup>();
            var rootRt = GetComponent<RectTransform>();

            contentLiftRt = CreateRect("SaveContentRoot", rootRt);
            StretchFull(contentLiftRt);

            BuildTopBar(contentLiftRt);
            BuildThreeAdventureCards(contentLiftRt);
            BuildBottomActionBar(contentLiftRt);
        }

        void BuildTopBar(RectTransform parent)
        {
            // Left: Compact gleaming Official Logo
            Sprite logoSp = LoadExternalSprite(LogoRelPath);
            if (logoSp != null)
            {
                var logoGo = new GameObject("SaveTopLogo", typeof(RectTransform), typeof(Image), typeof(Mask));
                logoGo.transform.SetParent(parent, false);
                var lRt = logoGo.GetComponent<RectTransform>();
                lRt.anchorMin = lRt.anchorMax = new Vector2(0f, 1f);
                lRt.pivot = new Vector2(0f, 1f);
                lRt.anchoredPosition = new Vector2(40f, -22f);
                lRt.sizeDelta = new Vector2(268f, 108f);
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

            // Center: Pre-baked crisp calligraphic "选择冒险档案" (ZERO tofu boxes!)
            Sprite hdrSp = LoadExternalSprite(SaveHeaderRelPath);
            var hdrGo = new GameObject("SaveHeaderTitle", typeof(RectTransform), typeof(Image));
            hdrGo.transform.SetParent(parent, false);
            var hRt = hdrGo.GetComponent<RectTransform>();
            hRt.anchorMin = hRt.anchorMax = new Vector2(0.5f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = new Vector2(0f, -26f);
            hRt.sizeDelta = new Vector2(430f, 78f);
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

            // Right: Sleek glass toolbar ("返回封面" · "画面设置" · "音乐: 开")
            var bar = CreateRect("SaveTopRightBar", parent);
            bar.anchorMin = bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(1f, 1f);
            bar.anchoredPosition = new Vector2(-36f, -30f);
            bar.sizeDelta = new Vector2(456f, 46f);

            var hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleRight;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            returnCoverBtn = CreatePillButton(bar, "Btn_ReturnCover", glassPillSp, "返回封面", 136f, 44f, 20, new Color32(236, 248, 255, 255), out _);
            displaySettingsBtn = CreatePillButton(bar, "Btn_SaveDisplaySettings", glassPillSp, "画面设置", 136f, 44f, 20, new Color32(236, 248, 255, 255), out _);
            muteBtn = CreatePillButton(bar, "Btn_SaveMute", glassPillSp, "音乐: 开", 136f, 44f, 20, new Color32(236, 248, 255, 255), out muteBtnLabel);
        }

        void BuildThreeAdventureCards(RectTransform parent)
        {
            var row = CreateRect("AdventureCardsRow", parent);
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 0.5f);
            row.pivot = new Vector2(0.5f, 0.5f);
            row.anchoredPosition = new Vector2(0f, -8f);
            row.sizeDelta = new Vector2(1420f, 590f);

            float[] xs = { -472f, 0f, 472f };
            for (int i = 0; i < 3; i++)
            {
                int slotIdx = i + 1;
                cards[i] = BuildSingleCard(row, slotIdx, xs[i]);
            }
        }

        SlotCardRefs BuildSingleCard(RectTransform parent, int slotIdx, float xPos)
        {
            var slotRoot = CreateRect("AdventureCard_" + slotIdx.ToString("D2"), parent);
            slotRoot.anchorMin = slotRoot.anchorMax = new Vector2(0.5f, 0.5f);
            slotRoot.pivot = new Vector2(0.5f, 0.5f);
            slotRoot.anchoredPosition = new Vector2(xPos, 0f);
            slotRoot.sizeDelta = new Vector2(432f, 560f);

            // Soft golden halo behind selected card
            var glowGo = new GameObject("SelectionBackGlow", typeof(RectTransform), typeof(Image));
            glowGo.transform.SetParent(slotRoot, false);
            var glowRt = glowGo.GetComponent<RectTransform>();
            glowRt.anchorMin = glowRt.anchorMax = new Vector2(0.5f, 0.5f);
            glowRt.sizeDelta = new Vector2(510f, 636f);
            var glowImg = glowGo.GetComponent<Image>();
            glowImg.sprite = softGlowSp;
            glowImg.color = new Color(1f, 0.86f, 0.36f, 0f);
            glowImg.raycastTarget = false;

            // Main frosted-crystal card surface + click button
            var bgGo = new GameObject("CardSurface", typeof(RectTransform), typeof(Image), typeof(Button));
            bgGo.transform.SetParent(slotRoot, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            StretchFull(bgRt);
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = cardIdleSp;
            var btn = bgGo.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;

            // Top-left slot number tag ("ARCHIVE 01")
            var tagTxt = CreateLabel(bgRt, "ARCHIVE 0" + slotIdx.ToString(), 15, new Color32(158, 212, 255, 215), TextAlignmentOptions.TopLeft);
            var tagRt = tagTxt.rectTransform;
            tagRt.anchorMin = tagRt.anchorMax = new Vector2(0f, 1f);
            tagRt.pivot = new Vector2(0f, 1f);
            tagRt.anchoredPosition = new Vector2(22f, -18f);
            tagRt.sizeDelta = new Vector2(160f, 24f);

            // === OCCUPIED CONTENT ===
            var occGo = new GameObject("OccupiedGroup", typeof(RectTransform));
            occGo.transform.SetParent(bgRt, false);
            var occRt = occGo.GetComponent<RectTransform>();
            StretchFull(occRt);

            // Top-right golden Map Badge
            var badgeGo = new GameObject("MapBadge", typeof(RectTransform), typeof(Image));
            badgeGo.transform.SetParent(occRt, false);
            var badgeRt = badgeGo.GetComponent<RectTransform>();
            badgeRt.anchorMin = badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.pivot = new Vector2(1f, 1f);
            badgeRt.anchoredPosition = new Vector2(-18f, -14f);
            badgeRt.sizeDelta = new Vector2(138f, 34f);
            var badgeImg = badgeGo.GetComponent<Image>();
            badgeImg.sprite = mapBadgeSp;
            badgeImg.raycastTarget = false;
            var mapTxt = CreateLabel(badgeRt, "奥奇广场", 17, new Color32(255, 236, 162, 255), TextAlignmentOptions.Center);
            RuntimeChineseFont.ApplyCrispStyle(mapTxt, outlineColor: new Color32(12, 28, 62, 220), outlineWidth: 0.08f, withShadow: false, sharpness: 0.46f);
            StretchFull(mapTxt.rectTransform);

            // Soft cyan pedestal halo under avatar
            var pedGlowGo = new GameObject("CharPedestalGlow", typeof(RectTransform), typeof(Image));
            pedGlowGo.transform.SetParent(occRt, false);
            var pgRt = pedGlowGo.GetComponent<RectTransform>();
            pgRt.anchorMin = pgRt.anchorMax = new Vector2(0.5f, 1f);
            pgRt.pivot = new Vector2(0.5f, 0.5f);
            pgRt.anchoredPosition = new Vector2(0f, -276f);
            pgRt.sizeDelta = new Vector2(240f, 66f);
            var pgImg = pedGlowGo.GetComponent<Image>();
            pgImg.sprite = softGlowSp;
            pgImg.color = new Color(0.36f, 0.88f, 1f, 0.52f);
            pgImg.raycastTarget = false;

            // Official character portrait (小奥奇)
            var avGo = new GameObject("CharacterAvatar", typeof(RectTransform), typeof(Image));
            avGo.transform.SetParent(occRt, false);
            var avRt = avGo.GetComponent<RectTransform>();
            avRt.anchorMin = avRt.anchorMax = new Vector2(0.5f, 1f);
            avRt.pivot = new Vector2(0.5f, 0.5f);
            avRt.anchoredPosition = new Vector2(0f, -172f);
            avRt.sizeDelta = new Vector2(214f, 248f);
            var avImg = avGo.GetComponent<Image>();
            avImg.sprite = boyAvatarSp;
            avImg.preserveAspect = true;
            avImg.raycastTarget = false;

            // Player Name
            var nameTxt = CreateLabel(occRt, "小奥奇", 30, Color.white, TextAlignmentOptions.Center);
            RuntimeChineseFont.ApplyCrispStyle(nameTxt, outlineColor: new Color32(8, 22, 54, 240), outlineWidth: 0.10f, withShadow: false, sharpness: 0.48f);
            var nRt = nameTxt.rectTransform;
            nRt.anchorMin = nRt.anchorMax = new Vector2(0.5f, 1f);
            nRt.pivot = new Vector2(0.5f, 0.5f);
            nRt.anchoredPosition = new Vector2(0f, -330f);
            nRt.sizeDelta = new Vector2(380f, 44f);

            // Stats (Pets count & Gold)
            var statsTxt = CreateLabel(occRt, "已收服 6 只精灵  ·  金币 0", 19, new Color32(198, 228, 255, 240), TextAlignmentOptions.Center);
            var stRt = statsTxt.rectTransform;
            stRt.anchorMin = stRt.anchorMax = new Vector2(0.5f, 1f);
            stRt.pivot = new Vector2(0.5f, 0.5f);
            stRt.anchoredPosition = new Vector2(0f, -368f);
            stRt.sizeDelta = new Vector2(390f, 30f);

            // Current Quest Summary
            var questTxt = CreateLabel(occRt, "序章 · 探索奥奇广场", 16, new Color32(255, 232, 166, 215), TextAlignmentOptions.Center);
            questTxt.overflowMode = TextOverflowModes.Ellipsis;
            var qRt = questTxt.rectTransform;
            qRt.anchorMin = qRt.anchorMax = new Vector2(0.5f, 1f);
            qRt.pivot = new Vector2(0.5f, 0.5f);
            qRt.anchoredPosition = new Vector2(0f, -400f);
            qRt.sizeDelta = new Vector2(380f, 26f);

            // Subtle divider line above Team Pet Strip
            var divGo = new GameObject("TeamDivider", typeof(RectTransform), typeof(Image));
            divGo.transform.SetParent(occRt, false);
            var divRt = divGo.GetComponent<RectTransform>();
            divRt.anchorMin = divRt.anchorMax = new Vector2(0.5f, 0f);
            divRt.pivot = new Vector2(0.5f, 0.5f);
            divRt.anchoredPosition = new Vector2(0f, 128f);
            divRt.sizeDelta = new Vector2(356f, 2f);
            divGo.GetComponent<Image>().color = new Color(0.65f, 0.86f, 1f, 0.22f);
            divGo.GetComponent<Image>().raycastTarget = false;

            var teamLbl = CreateLabel(occRt, "出战精灵阵容", 14, new Color32(168, 208, 248, 205), TextAlignmentOptions.Center);
            var tlRt = teamLbl.rectTransform;
            tlRt.anchorMin = tlRt.anchorMax = new Vector2(0.5f, 0f);
            tlRt.pivot = new Vector2(0.5f, 0.5f);
            tlRt.anchoredPosition = new Vector2(0f, 108f);
            tlRt.sizeDelta = new Vector2(200f, 22f);

            // Real Deployed 1~5 Pet Portrait Row!
            var petRow = CreateRect("TeamPetsRow", occRt);
            petRow.anchorMin = petRow.anchorMax = new Vector2(0.5f, 0f);
            petRow.pivot = new Vector2(0.5f, 0f);
            petRow.anchoredPosition = new Vector2(0f, 24f);
            petRow.sizeDelta = new Vector2(384f, 70f);
            var phlg = petRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            phlg.spacing = 10f;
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
                pRt.sizeDelta = new Vector2(66f, 66f);
                var frameImg = pSlot.GetComponent<Image>();
                frameImg.sprite = petFrameSp;
                frameImg.raycastTarget = false;

                var iconGo = new GameObject("PetIcon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(pRt, false);
                var iRt = iconGo.GetComponent<RectTransform>();
                iRt.anchorMin = Vector2.zero;
                iRt.anchorMax = Vector2.one;
                iRt.offsetMin = new Vector2(5f, 5f);
                iRt.offsetMax = new Vector2(-5f, -5f);
                var iImg = iconGo.GetComponent<Image>();
                iImg.preserveAspect = true;
                iImg.raycastTarget = false;

                var lvBg = new GameObject("LvPill", typeof(RectTransform), typeof(Image));
                lvBg.transform.SetParent(pRt, false);
                var lbRt = lvBg.GetComponent<RectTransform>();
                lbRt.anchorMin = new Vector2(0f, 0f);
                lbRt.anchorMax = new Vector2(1f, 0f);
                lbRt.pivot = new Vector2(0.5f, 0f);
                lbRt.anchoredPosition = new Vector2(0f, 2f);
                lbRt.sizeDelta = new Vector2(-6f, 18f);
                lvBg.GetComponent<Image>().color = new Color(0.03f, 0.08f, 0.20f, 0.82f);
                lvBg.GetComponent<Image>().raycastTarget = false;

                var lvTxt = CreateLabel(lbRt, "Lv.1", 12, new Color32(255, 240, 168, 255), TextAlignmentOptions.Center);
                StretchFull(lvTxt.rectTransform);

                petSlotGos[k] = pSlot;
                petIcons[k] = iImg;
                petLvTxts[k] = lvTxt;
            }

            // === EMPTY SLOT CONTENT (Clean, Inviting Crystal Card — No Creepy Ghost Silhouette!) ===
            var empGo = new GameObject("EmptyGroup", typeof(RectTransform));
            empGo.transform.SetParent(bgRt, false);
            var empRt = empGo.GetComponent<RectTransform>();
            StretchFull(empRt);

            var plusGo = new GameObject("PlusCircle", typeof(RectTransform), typeof(Image));
            plusGo.transform.SetParent(empRt, false);
            var plusRt = plusGo.GetComponent<RectTransform>();
            plusRt.anchorMin = plusRt.anchorMax = new Vector2(0.5f, 0.5f);
            plusRt.anchoredPosition = new Vector2(0f, 44f);
            plusRt.sizeDelta = new Vector2(96f, 96f);
            var plusImg = plusGo.GetComponent<Image>();
            plusImg.sprite = plusCircleSp;
            plusImg.raycastTarget = false;

            var empTitle = CreateLabel(empRt, "开启新的冒险", 28, new Color32(226, 244, 255, 245), TextAlignmentOptions.Center);
            empTitle.gameObject.name = "EmptyTitle";
            RuntimeChineseFont.ApplyCrispStyle(empTitle, outlineColor: new Color32(10, 26, 60, 225), outlineWidth: 0.09f, withShadow: false, sharpness: 0.46f);
            var etRt = empTitle.rectTransform;
            etRt.anchorMin = etRt.anchorMax = new Vector2(0.5f, 0.5f);
            etRt.anchoredPosition = new Vector2(0f, -38f);
            etRt.sizeDelta = new Vector2(360f, 44f);

            var empSub = CreateLabel(empRt, "空存档位 · 点击选择后开启旅程", 17, new Color32(174, 208, 242, 210), TextAlignmentOptions.Center);
            empSub.gameObject.name = "EmptySub";
            var esRt = empSub.rectTransform;
            esRt.anchorMin = esRt.anchorMax = new Vector2(0.5f, 0.5f);
            esRt.anchoredPosition = new Vector2(0f, -82f);
            esRt.sizeDelta = new Vector2(360f, 30f);

            var cardRef = new SlotCardRefs
            {
                SlotIndex = slotIdx,
                RootRt = slotRoot,
                CardBgImg = bgImg,
                SelectionGlowImg = glowImg,
                OccupiedGroup = occGo,
                EmptyGroup = empGo,
                AvatarImg = avImg,
                AvatarRt = avRt,
                MapBadgeTxt = mapTxt,
                PlayerNameTxt = nameTxt,
                StatsTxt = statsTxt,
                QuestTxt = questTxt,
                PetIcons = petIcons,
                PetSlotGos = petSlotGos,
                PetLevelTxts = petLvTxts,
                AvatarBasePos = avRt.anchoredPosition
            };

            btn.onClick.AddListener(() => OnCardClicked(cardRef));
            var hover = bgGo.AddComponent<CardHoverProxy>();
            hover.Init(h => cardRef.IsHovered = h);
            return cardRef;
        }

        void BuildBottomActionBar(RectTransform parent)
        {
            var bar = CreateRect("SaveBottomBar", parent);
            bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.anchoredPosition = new Vector2(0f, 44f);
            bar.sizeDelta = new Vector2(860f, 84f);

            deleteSaveBtn = CreatePillButton(bar, "Btn_DeleteSave", dangerPillSp, "删除当前存档", 180f, 48f, 20, new Color32(255, 218, 214, 255), out _);
            var dRt = (RectTransform)deleteSaveBtn.transform;
            dRt.anchorMin = dRt.anchorMax = new Vector2(0f, 0.5f);
            dRt.pivot = new Vector2(0f, 0.5f);
            dRt.anchoredPosition = new Vector2(18f, 0f);
            deleteBtnGroup = deleteSaveBtn.gameObject.AddComponent<CanvasGroup>();

            // Center Primary Gold-Amber Hero Button ("进入奥奇世界" / "开启新的冒险")
            var eGo = new GameObject("Btn_EnterWorldHero", typeof(RectTransform), typeof(Image), typeof(Button), typeof(RectMask2D));
            eGo.transform.SetParent(bar, false);
            enterBtnRt = eGo.GetComponent<RectTransform>();
            enterBtnRt.anchorMin = enterBtnRt.anchorMax = new Vector2(0.5f, 0.5f);
            enterBtnRt.pivot = new Vector2(0.5f, 0.5f);
            enterBtnRt.anchoredPosition = Vector2.zero;
            enterBtnRt.sizeDelta = new Vector2(360f, 74f);
            var eImg = eGo.GetComponent<Image>();
            eImg.sprite = primaryBtnSp;
            enterWorldBtn = eGo.GetComponent<Button>();
            enterWorldBtn.transition = Selectable.Transition.None;
            eGo.AddComponent<CardHoverProxy>().Init(h => isEnterHovered = h);

            var sheenGo = new GameObject("EnterSheen", typeof(RectTransform), typeof(Image));
            sheenGo.transform.SetParent(enterBtnRt, false);
            enterSheenRt = sheenGo.GetComponent<RectTransform>();
            enterSheenRt.anchorMin = enterSheenRt.anchorMax = new Vector2(0.5f, 0.5f);
            enterSheenRt.sizeDelta = new Vector2(96f, 150f);
            enterSheenRt.localRotation = Quaternion.Euler(0f, 0f, -24f);
            var shImg = sheenGo.GetComponent<Image>();
            shImg.sprite = sheenSp;
            shImg.color = new Color(1f, 0.99f, 0.86f, 0.56f);
            shImg.raycastTarget = false;

            enterBtnLabel = CreateLabel(enterBtnRt, "进入奥奇世界", 32, new Color32(255, 253, 232, 255), TextAlignmentOptions.Center);
            RuntimeChineseFont.ApplyCrispStyle(enterBtnLabel, outlineColor: new Color32(126, 48, 4, 255), outlineWidth: 0.12f, withShadow: true, sharpness: 0.50f);
            StretchFull(enterBtnLabel.rectTransform);
            enterBtnLabel.rectTransform.offsetMin = new Vector2(0f, 2f);

            exitGameBtn = CreatePillButton(bar, "Btn_ExitGame", glassPillSp, "退出游戏", 168f, 48f, 20, new Color32(236, 246, 255, 255), out _);
            var xRt = (RectTransform)exitGameBtn.transform;
            xRt.anchorMin = xRt.anchorMax = new Vector2(1f, 0.5f);
            xRt.pivot = new Vector2(1f, 0.5f);
            xRt.anchoredPosition = new Vector2(-18f, 0f);
        }

        Button CreatePillButton(RectTransform parent, string name, Sprite skin, string caption, float w, float h, int fontSize, Color textCol, out TextMeshProUGUI lblOut)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(w, h);
            var img = go.GetComponent<Image>();
            img.sprite = skin;

            var btn = go.GetComponent<Button>();
            var cols = btn.colors;
            cols.normalColor = Color.white;
            cols.highlightedColor = new Color(1.16f, 1.22f, 1.32f, 1f);
            cols.pressedColor = new Color(0.85f, 0.90f, 0.96f, 1f);
            btn.colors = cols;

            var lbl = CreateLabel(rt, caption, fontSize, textCol, TextAlignmentOptions.Center);
            RuntimeChineseFont.ApplyCrispStyle(lbl, outlineColor: new Color32(8, 22, 54, 230), outlineWidth: 0.08f, withShadow: false, sharpness: 0.46f);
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

        void OnCardClicked(SlotCardRefs card)
        {
            float now = Time.unscaledTime;
            bool isDoubleClick = (card.SlotIndex == selectedSlot) && (now - card.LastClickTime < 0.36f);
            card.LastClickTime = now;

            onSelectSlot?.Invoke(card.SlotIndex);
            if (isDoubleClick)
                onEnterSelectedSlot?.Invoke();
        }

        void Update()
        {
            if (revealProgress <= 0.01f) return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            elapsed += dt;

            // Periodic sheen on top-left save logo
            if (logoSheenRt != null)
            {
                float cyc = (elapsed + 1.2f) % 4.4f;
                logoSheenRt.anchoredPosition = cyc < 0.85f
                    ? new Vector2(Mathf.Lerp(-210f, 210f, SmoothStep(cyc / 0.85f)), 0f)
                    : new Vector2(-260f, 0f);
            }

            // Smooth lift, scale, glow & character breathing on each Adventure Card
            for (int i = 0; i < cards.Length; i++)
            {
                var c = cards[i];
                if (c == null) continue;
                bool isSel = c.SlotIndex == selectedSlot;
                c.SelectT = Mathf.MoveTowards(c.SelectT, isSel ? 1f : 0f, dt * 6.5f);
                c.HoverT = Mathf.MoveTowards(c.HoverT, c.IsHovered ? 1f : 0f, dt * 7.5f);

                float lift = SmoothStep(c.SelectT) * 14f + SmoothStep(c.HoverT) * 6f;
                float sc = 1f + SmoothStep(c.SelectT) * 0.036f + SmoothStep(c.HoverT) * 0.014f;
                Vector2 pos = c.RootRt.anchoredPosition;
                pos.y = lift;
                c.RootRt.anchoredPosition = pos;
                c.RootRt.localScale = new Vector3(sc, sc, 1f);

                float glowAlpha = SmoothStep(c.SelectT) * (0.28f + 0.10f * Mathf.Sin(elapsed * 2.4f));
                c.SelectionGlowImg.color = new Color(1f, 0.86f, 0.36f, glowAlpha);

                if (c.OccupiedGroup.activeSelf && c.AvatarRt != null)
                {
                    float bob = isSel ? Mathf.Sin(elapsed * 2.2f) * 4.5f : Mathf.Sin(elapsed * 1.3f + i * 1.4f) * 1.6f;
                    c.AvatarRt.anchoredPosition = c.AvatarBasePos + new Vector2(0f, bob);
                }
            }

            // Hero enter button hover spring & sweeping sheen
            if (enterBtnRt != null)
            {
                enterHoverT = Mathf.MoveTowards(enterHoverT, isEnterHovered ? 1f : 0f, dt * 8f);
                float es = 1f + SmoothStep(enterHoverT) * 0.055f;
                enterBtnRt.localScale = new Vector3(es, es, 1f);
            }
            if (enterSheenRt != null)
            {
                float cyc = elapsed % 3.5f;
                enterSheenRt.anchoredPosition = cyc < 0.78f
                    ? new Vector2(Mathf.Lerp(-240f, 240f, SmoothStep(cyc / 0.78f)), 0f)
                    : new Vector2(-300f, 0f);
            }
        }

        // === Asset & Procedural Helpers ===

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

        static Texture2D BuildCardTexture(int w, int h, float radius, Color32 topFill, Color32 botFill, Color32 borderCol, float borderPx, bool dashed)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            float r = Mathf.Min(radius, Mathf.Min(w, h) * 0.5f - 2f);
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            float bx = cx - r;
            float by = cy - r;

            for (int y = 0; y < h; y++)
            {
                float ty = (float)y / (h - 1);
                Color32 fill = Color32.Lerp(botFill, topFill, ty);
                // Delicate top-edge glass sheen highlight
                float topGlass = ty > 0.86f ? Mathf.Pow((ty - 0.86f) / 0.14f, 1.5f) * 0.16f : 0f;
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - cx) - bx, 0f);
                    float dy = Mathf.Max(Mathf.Abs(y - cy) - by, 0f);
                    float sdf = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    float alpha = Mathf.Clamp01(0.5f - sdf);
                    if (alpha <= 0.001f) { cols[y * w + x] = new Color32(0, 0, 0, 0); continue; }

                    Color32 c = Color32.Lerp(fill, new Color32(220, 242, 255, fill.a), topGlass);
                    float borderBand = Mathf.Clamp01(1f - Mathf.Abs(sdf + borderPx * 0.55f) / (borderPx * 0.72f));
                    if (dashed && borderBand > 0.05f)
                    {
                        float perim = (x + y) % 24;
                        if (perim > 13) borderBand = 0f;
                    }
                    c = Color32.Lerp(c, borderCol, borderBand * 0.94f);
                    c.a = (byte)(alpha * Mathf.Max(c.a, (byte)(borderBand * borderCol.a)));
                    cols[y * w + x] = c;
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildPillTexture(int w, int h, float radius, Color32 topFill, Color32 botFill, Color32 borderCol, float borderPx)
        {
            return BuildCardTexture(w, h, radius, topFill, botFill, borderCol, borderPx, false);
        }

        static Texture2D BuildGoldCtaPillTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            float r = h * 0.5f - 2f;
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            float bx = cx - r;
            float by = cy - r;

            var deepGold = new Color32(226, 122, 16, 255);
            var warmGold = new Color32(255, 190, 44, 255);
            var sunTop = new Color32(255, 236, 122, 255);
            var ivoryRim = new Color32(255, 252, 224, 255);
            var bronzeEdge = new Color32(142, 60, 6, 255);

            for (int y = 0; y < h; y++)
            {
                float ty = (float)y / (h - 1);
                Color32 body = ty < 0.5f
                    ? Color32.Lerp(deepGold, warmGold, ty / 0.5f)
                    : Color32.Lerp(warmGold, sunTop, (ty - 0.5f) / 0.5f);
                float gloss = ty > 0.56f ? Mathf.Pow((ty - 0.56f) / 0.44f, 1.5f) * 0.28f : 0f;
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - cx) - bx, 0f);
                    float dy = Mathf.Max(Mathf.Abs(y - cy) - by, 0f);
                    float sdf = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    float alpha = Mathf.Clamp01(0.5f - sdf);
                    if (alpha <= 0.001f) { cols[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    Color32 c = Color32.Lerp(body, ivoryRim, gloss);
                    if (sdf > -5.5f && sdf < -2.0f)
                        c = Color32.Lerp(c, ivoryRim, 0.80f);
                    else if (sdf >= -2.0f)
                        c = Color32.Lerp(c, bronzeEdge, 0.88f);
                    c.a = (byte)(alpha * 255f);
                    cols[y * w + x] = c;
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildPlusCircleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float ringR = size * 0.44f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = Mathf.Exp(-Mathf.Pow((r - ringR) / 2.2f, 2f));
                    float fill = r < ringR ? 0.14f : 0f;
                    float barH = (Mathf.Abs(dy) < 3.2f && Mathf.Abs(dx) < size * 0.21f) ? 1f : 0f;
                    float barV = (Mathf.Abs(dx) < 3.2f && Mathf.Abs(dy) < size * 0.21f) ? 1f : 0f;
                    float plus = Mathf.Max(barH, barV);
                    float a = Mathf.Clamp01(fill + ring * 0.85f + plus * 0.95f);
                    cols[y * size + x] = new Color32(186, 228, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            return tex;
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

        sealed class CardHoverProxy : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            Action<bool> cb;
            public void Init(Action<bool> callback) => cb = callback;
            public void OnPointerEnter(PointerEventData eventData) => cb?.Invoke(true);
            public void OnPointerExit(PointerEventData eventData) => cb?.Invoke(false);
        }
    }
}
