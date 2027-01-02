using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Official-styled "战前准备 (Pre-Battle Preparation)" 5-slot modal opened from the Tactics hover submenu.
    /// Architecture implements all 5 official slots cleanly:
    ///   Tab 0: 战前加载海报 (ALL 15 dynamic MP4 official posters — active, 3x3 paged + live full-screen preview)
    ///   Tab 1: 战斗场地背景 (ALL 27 official HD battlegrounds — active, 3x3 paged, live swap in battle)
    ///   Tab 2: 战前卡面     (Default current Boy/Girl Aoqi active; extra official cardfaces slot reserved)
    ///   Tab 3: 进度条小人   (XiaoNuo chasing apple active with live animation; extra runners slot reserved)
    ///   Tab 4: 战前宣言     (Bottom-layer slot ready; visual/CV activation deferred)
    /// All dynamically created Texture2D/Sprite assets are destroyed in OnDestroy().
    /// </summary>
    public sealed class PreBattlePrepModal : MonoBehaviour
    {
        enum PrepTab { Posters = 0, BattleBgs = 1, CardFaces = 2, Runners = 3, Barrages = 4 }

        static readonly Color32 TitleInk = new(88, 42, 10, 255);
        static readonly Color32 SubInk = new(118, 60, 18, 255);
        static readonly Color32 ActiveGoldText = new(255, 244, 152, 255);
        static readonly Color32 IdleText = new(238, 244, 255, 255);
        static readonly Color32 MutedText = new(196, 206, 224, 210);
        static readonly Color ActiveBtnTint = new(1.00f, 0.96f, 0.80f, 1.00f);
        static readonly Color IdleBtnTint = new(0.82f, 0.89f, 1.00f, 0.94f);
        static readonly Color CardBorderSelected = new(1.00f, 0.82f, 0.20f, 1.00f);
        static readonly Color CardBorderIdle = new(0.30f, 0.40f, 0.58f, 0.82f);
        static readonly Color CardBgSelected = new(0.22f, 0.15f, 0.04f, 0.96f);
        static readonly Color CardBgIdle = new(0.08f, 0.13f, 0.24f, 0.92f);

        const int GridPageSize = 9; // Authentic official 3x3 gallery layout!

        sealed class GridCell
        {
            public GameObject RootGo;
            public Button Button;
            public Image BorderImg;
            public Image BgImg;
            public Image ThumbImg;
            public TMP_Text TitleTmp;
            public TMP_Text SubTmp;
            public GameObject ActiveBadgeGo;
            public string ItemId;
        }

        GameObject rootGo;
        TMP_Text statusText;
        TMP_Text pageText;
        Button prevPageBtn;
        Button nextPageBtn;
        Button previewBtn;
        GameObject gridContainerGo;
        GameObject singleSlotContainerGo;

        // Single-slot showcase controls (for CardFace / Runner / Barrage tabs)
        Image singleAvatarPreviewImg;
        RawImage singleRunnerAnimImg;
        TMP_Text singleCardTitleTmp;
        TMP_Text singleCardDescTmp;
        TMP_Text singleReservedNoticeTmp;
        GameObject singleActiveBadgeGo;

        readonly Button[] tabBtns = new Button[5];
        readonly TMP_Text[] tabLabels = new TMP_Text[5];
        readonly List<GridCell> gridCells = new List<GridCell>(GridPageSize);

        readonly Dictionary<string, Sprite> thumbCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        readonly List<UnityEngine.Object> ownedAssets = new List<UnityEngine.Object>();

        PreBattlePosterManifest[] posters = Array.Empty<PreBattlePosterManifest>();
        PreBattleBackgroundManifest[] battleBgs = Array.Empty<PreBattleBackgroundManifest>();
        PreBattleRunnerManifest activeRunnerManifest;
        Texture2D runnerAtlasTex;
        Sprite boyAvatarSp, girlAvatarSp;

        PrepTab activeTab = PrepTab.Posters;
        int currentPage;
        float runnerAnimTime;
        Action onClosedCallback;

        public bool IsOpen => rootGo != null && rootGo.activeSelf;

        public static PreBattlePrepModal Create(
            RectTransform stageParent,
            Sprite panelSprite,
            float panelPpuMultiplier,
            Sprite pillButtonSprite,
            TMP_FontAsset font,
            Action onClosed = null)
        {
            var existing = stageParent.Find("OfficialPreBattlePrepModal");
            if (existing != null)
            {
                var found = existing.GetComponent<PreBattlePrepModal>();
                if (found != null)
                {
                    found.onClosedCallback = onClosed;
                    return found;
                }
            }

            var shadeGo = new GameObject("OfficialPreBattlePrepModal", typeof(RectTransform), typeof(Image), typeof(Button));
            shadeGo.transform.SetParent(stageParent, false);
            var shadeRt = shadeGo.GetComponent<RectTransform>();
            shadeRt.anchorMin = Vector2.zero;
            shadeRt.anchorMax = Vector2.one;
            shadeRt.offsetMin = new Vector2(-160f, -90f);
            shadeRt.offsetMax = new Vector2(160f, 90f);

            var shadeImg = shadeGo.GetComponent<Image>();
            shadeImg.color = new Color(0.02f, 0.05f, 0.12f, 0.66f);
            shadeImg.raycastTarget = true;

            var modal = shadeGo.AddComponent<PreBattlePrepModal>();
            modal.rootGo = shadeGo;
            modal.onClosedCallback = onClosed;

            var shadeBtn = shadeGo.GetComponent<Button>();
            shadeBtn.transition = Selectable.Transition.None;
            shadeBtn.onClick.AddListener(modal.Close);

            // Official 9-sliced golden-cream panel (1140 x 768) mirroring official BattleBackgroundPanel / Gallery
            var boxGo = new GameObject("DialogPanel", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(shadeRt, false);
            var boxRt = boxGo.GetComponent<RectTransform>();
            boxRt.anchorMin = boxRt.anchorMax = boxRt.pivot = new Vector2(0.5f, 0.5f);
            boxRt.anchoredPosition = Vector2.zero;
            boxRt.sizeDelta = new Vector2(1140f, 768f);

            var boxImg = boxGo.GetComponent<Image>();
            boxImg.sprite = panelSprite;
            boxImg.type = panelSprite != null && panelSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            boxImg.pixelsPerUnitMultiplier = panelPpuMultiplier > 0f ? panelPpuMultiplier : 1.35f;
            boxImg.raycastTarget = true;

            CreateLabel(boxRt, "Title", "战前准备", 0f, 340f, 520f, 44f, 31f, TitleInk, font, outline: false);

            // 5 Official Pre-Battle Slot Tabs
            string[] tabTitles = { "战前加载海报", "战斗场地背景", "战前卡面", "加载奔跑小人", "战前宣言" };
            const float tabW = 196f, tabH = 44f, tabGap = 12f;
            float tabsTotalW = tabTitles.Length * tabW + (tabTitles.Length - 1) * tabGap;
            float tabStartX = -tabsTotalW * 0.5f + tabW * 0.5f;
            for (int i = 0; i < 5; i++)
            {
                int captured = i;
                var (tb, tl) = CreatePillButton(
                    boxRt, $"Tab_{i}", pillButtonSprite, font,
                    tabStartX + i * (tabW + tabGap), 282f, tabW, tabH,
                    tabTitles[i], 19f, () => modal.SwitchTab((PrepTab)captured));
                modal.tabBtns[i] = tb;
                modal.tabLabels[i] = tl;
            }

            modal.statusText = CreateLabel(boxRt, "StatusLine", "", 0f, 236f, 1020f, 30f, 18.5f, SubInk, font, outline: false, minAutoSize: 14f);

            // Container A: Official 3x3 Gallery Grid (Posters & BattleBgs)
            modal.BuildGalleryGrid(boxRt, font);

            // Container B: Single-Slot Showcase (CardFaces / Runners / Barrages)
            modal.BuildSingleSlotShowcase(boxRt, font);

            // Bottom Pagination + Live Dynamic Preview + Done Controls
            (modal.prevPageBtn, _) = CreatePillButton(boxRt, "BtnPrevPage", pillButtonSprite, font, -380f, -326f, 118f, 48f, "◀ 上一页", 18f, () => modal.ChangePage(-1));
            modal.pageText = CreateLabel(boxRt, "PageTxt", "1 / 2", -252f, -326f, 120f, 36f, 21f, TitleInk, font, outline: false);
            (modal.nextPageBtn, _) = CreatePillButton(boxRt, "BtnNextPage", pillButtonSprite, font, -124f, -326f, 118f, 48f, "下一页 ▶", 18f, () => modal.ChangePage(1));

            (modal.previewBtn, _) = CreatePillButton(boxRt, "BtnPreviewLoadout", pillButtonSprite, font, 160f, -326f, 256f, 54f, "▶ 全屏预览动态效果", 20f, modal.OnPreviewClicked);
            var (doneBtn, doneLbl) = CreatePillButton(boxRt, "BtnDone", pillButtonSprite, font, 412f, -326f, 186f, 54f, "完成", 22f, modal.Close);
            doneBtn.image.color = ActiveBtnTint;
            doneLbl.color = ActiveGoldText;

            PreBattleLoadoutService.OnLoadoutChanged += modal.OnLoadoutExternalChanged;
            shadeGo.SetActive(false);
            return modal;
        }

        void BuildGalleryGrid(RectTransform boxRt, TMP_FontAsset font)
        {
            gridContainerGo = new GameObject("GalleryGrid3x3", typeof(RectTransform));
            gridContainerGo.transform.SetParent(boxRt, false);
            var grt = gridContainerGo.GetComponent<RectTransform>();
            grt.anchorMin = grt.anchorMax = new Vector2(0.5f, 0.5f);
            grt.anchoredPosition = new Vector2(0f, -34f);
            grt.sizeDelta = new Vector2(1040f, 500f);

            const int cols = 3;
            const float cellW = 326f, cellH = 158f, gapX = 18f, gapY = 14f;
            float totalW = cols * cellW + (cols - 1) * gapX;
            float totalH = 3 * cellH + 2 * gapY;
            float startX = -totalW * 0.5f + cellW * 0.5f;
            float startY = totalH * 0.5f - cellH * 0.5f;

            for (int i = 0; i < GridPageSize; i++)
            {
                int r = i / cols;
                int c = i % cols;
                float cx = startX + c * (cellW + gapX);
                float cy = startY - r * (cellH + gapY);

                var go = new GameObject($"Cell_{i}", typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(grt, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(cx, cy);
                rt.sizeDelta = new Vector2(cellW, cellH);

                var borderImg = go.GetComponent<Image>();
                borderImg.color = CardBorderIdle;
                borderImg.raycastTarget = true;

                var bgGo = new GameObject("InnerBg", typeof(RectTransform), typeof(Image));
                bgGo.transform.SetParent(rt, false);
                var bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = new Vector2(3f, 3f);
                bgRt.offsetMax = new Vector2(-3f, -3f);
                var bgImg = bgGo.GetComponent<Image>();
                bgImg.color = CardBgIdle;
                bgImg.raycastTarget = false;

                // Clean crisp 16:9 / 12:7 thumbnail strip on top
                var thGo = new GameObject("Thumb", typeof(RectTransform), typeof(Image));
                thGo.transform.SetParent(bgRt, false);
                var thRt = thGo.GetComponent<RectTransform>();
                thRt.anchorMin = thRt.anchorMax = new Vector2(0.5f, 1f);
                thRt.pivot = new Vector2(0.5f, 1f);
                thRt.anchoredPosition = new Vector2(0f, -4f);
                thRt.sizeDelta = new Vector2(cellW - 14f, 114f);
                var thImg = thGo.GetComponent<Image>();
                thImg.raycastTarget = false;

                // Top-right golden "使用中" badge
                var badgeGo = new GameObject("ActiveBadge", typeof(RectTransform), typeof(Image));
                badgeGo.transform.SetParent(thRt, false);
                var badgeRt = badgeGo.GetComponent<RectTransform>();
                badgeRt.anchorMin = badgeRt.anchorMax = new Vector2(1f, 1f);
                badgeRt.pivot = new Vector2(1f, 1f);
                badgeRt.anchoredPosition = new Vector2(-5f, -5f);
                badgeRt.sizeDelta = new Vector2(72f, 24f);
                var badgeImg = badgeGo.GetComponent<Image>();
                badgeImg.color = new Color(0.98f, 0.74f, 0.12f, 0.96f);
                badgeImg.raycastTarget = false;
                CreateLabel(badgeRt, "BadgeTxt", "✓ 使用中", 0f, 0f, 70f, 24f, 13.5f, new Color32(42, 20, 4, 255), font, outline: false);
                badgeGo.SetActive(false);

                var titleTmp = CreateLabel(bgRt, "Name", "", -8f, -58f, cellW - 22f, 28f, 17f, IdleText, font, outline: true, minAutoSize: 13.5f);
                titleTmp.alignment = TextAlignmentOptions.MidlineLeft;
                titleTmp.rectTransform.anchoredPosition = new Vector2(4f, -58f);

                var subTmp = CreateLabel(bgRt, "Tag", "", 0f, -58f, 120f, 24f, 13.5f, new Color32(138, 224, 180, 240), font, outline: false);
                subTmp.alignment = TextAlignmentOptions.MidlineRight;
                subTmp.rectTransform.anchoredPosition = new Vector2(cellW * 0.5f - 68f, -58f);

                int cellIndex = i;
                var btn = go.GetComponent<Button>();
                btn.targetGraphic = borderImg;
                btn.navigation = new Navigation { mode = Navigation.Mode.None };
                btn.onClick.AddListener(() => OnGridCellClicked(cellIndex));

                gridCells.Add(new GridCell
                {
                    RootGo = go,
                    Button = btn,
                    BorderImg = borderImg,
                    BgImg = bgImg,
                    ThumbImg = thImg,
                    TitleTmp = titleTmp,
                    SubTmp = subTmp,
                    ActiveBadgeGo = badgeGo
                });
            }
        }

        void BuildSingleSlotShowcase(RectTransform boxRt, TMP_FontAsset font)
        {
            singleSlotContainerGo = new GameObject("SingleSlotShowcase", typeof(RectTransform));
            singleSlotContainerGo.transform.SetParent(boxRt, false);
            var srt = singleSlotContainerGo.GetComponent<RectTransform>();
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
            srt.anchoredPosition = new Vector2(0f, -34f);
            srt.sizeDelta = new Vector2(1020f, 490f);

            // Left active equipped showcase card
            var leftCard = new GameObject("ActiveSlotCard", typeof(RectTransform), typeof(Image));
            leftCard.transform.SetParent(srt, false);
            var lrt = leftCard.GetComponent<RectTransform>();
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 0.5f);
            lrt.anchoredPosition = new Vector2(-210f, 0f);
            lrt.sizeDelta = new Vector2(450f, 440f);
            leftCard.GetComponent<Image>().color = CardBgSelected;

            // Golden outline ring inside
            var frameTop = new GameObject("GoldRim", typeof(RectTransform), typeof(Image));
            frameTop.transform.SetParent(lrt, false);
            var frt = frameTop.GetComponent<RectTransform>();
            frt.anchorMin = new Vector2(0f, 1f);
            frt.anchorMax = new Vector2(1f, 1f);
            frt.pivot = new Vector2(0.5f, 1f);
            frt.sizeDelta = new Vector2(0f, 5f);
            frameTop.GetComponent<Image>().color = CardBorderSelected;

            singleActiveBadgeGo = new GameObject("EquippedBadge", typeof(RectTransform), typeof(Image));
            singleActiveBadgeGo.transform.SetParent(lrt, false);
            var brt = singleActiveBadgeGo.GetComponent<RectTransform>();
            brt.anchorMin = brt.anchorMax = new Vector2(1f, 1f);
            brt.pivot = new Vector2(1f, 1f);
            brt.anchoredPosition = new Vector2(-14f, -14f);
            brt.sizeDelta = new Vector2(96f, 28f);
            singleActiveBadgeGo.GetComponent<Image>().color = CardBorderSelected;
            CreateLabel(brt, "Txt", "✓ 使用中", 0f, 0f, 92f, 26f, 15f, new Color32(42, 20, 4, 255), font, outline: false);

            var avGo = new GameObject("AvatarPreview", typeof(RectTransform), typeof(Image));
            avGo.transform.SetParent(lrt, false);
            var avRt = avGo.GetComponent<RectTransform>();
            avRt.anchorMin = avRt.anchorMax = new Vector2(0.5f, 0.5f);
            avRt.anchoredPosition = new Vector2(0f, 42f);
            avRt.sizeDelta = new Vector2(260f, 280f);
            singleAvatarPreviewImg = avGo.GetComponent<Image>();
            singleAvatarPreviewImg.preserveAspect = true;
            singleAvatarPreviewImg.raycastTarget = false;

            var rnGo = new GameObject("RunnerAnimPreview", typeof(RectTransform), typeof(RawImage));
            rnGo.transform.SetParent(lrt, false);
            var rnRt = rnGo.GetComponent<RectTransform>();
            rnRt.anchorMin = rnRt.anchorMax = new Vector2(0.5f, 0.5f);
            rnRt.anchoredPosition = new Vector2(0f, 42f);
            rnRt.sizeDelta = new Vector2(320f, 146f);
            singleRunnerAnimImg = rnGo.GetComponent<RawImage>();
            singleRunnerAnimImg.raycastTarget = false;

            singleCardTitleTmp = CreateLabel(lrt, "CardTitle", "", 0f, -138f, 410f, 36f, 23f, ActiveGoldText, font, outline: true);
            singleCardDescTmp = CreateLabel(lrt, "CardDesc", "", 0f, -180f, 410f, 48f, 16f, IdleText, font, outline: false);
            singleCardDescTmp.enableWordWrapping = true;

            // Right reserved extension card
            var rightCard = new GameObject("ReservedExtCard", typeof(RectTransform), typeof(Image));
            rightCard.transform.SetParent(srt, false);
            var rrt = rightCard.GetComponent<RectTransform>();
            rrt.anchorMin = rrt.anchorMax = new Vector2(0.5f, 0.5f);
            rrt.anchoredPosition = new Vector2(250f, 0f);
            rrt.sizeDelta = new Vector2(430f, 440f);
            rightCard.GetComponent<Image>().color = CardBgIdle;

            singleReservedNoticeTmp = CreateLabel(rrt, "ReservedNotice", "", 0f, 0f, 370f, 320f, 18.5f, MutedText, font, outline: false);
            singleReservedNoticeTmp.enableWordWrapping = true;
            singleReservedNoticeTmp.alignment = TextAlignmentOptions.Center;

            singleSlotContainerGo.SetActive(false);
        }

        void OnDestroy()
        {
            PreBattleLoadoutService.OnLoadoutChanged -= OnLoadoutExternalChanged;
            for (int i = 0; i < ownedAssets.Count; i++)
                if (ownedAssets[i] != null) Destroy(ownedAssets[i]);
            ownedAssets.Clear();
            thumbCache.Clear();
        }

        void OnLoadoutExternalChanged(PreBattleLoadoutData _)
        {
            if (IsOpen) RefreshCurrentView();
        }

        public void Open()
        {
            if (rootGo == null) return;
            posters = PreBattleLoadoutService.GetInstalledPosters();
            battleBgs = PreBattleLoadoutService.GetInstalledBattleBackgrounds();
            activeRunnerManifest = PreBattleLoadoutService.ResolveRunner();
            EnsureSingleSlotPreviewAssetsLoaded();

            rootGo.transform.SetAsLastSibling();
            rootGo.SetActive(true);
            RefreshCurrentView();
        }

        public void Close()
        {
            if (rootGo == null || !rootGo.activeSelf) return;
            rootGo.SetActive(false);
            onClosedCallback?.Invoke();
        }

        void SwitchTab(PrepTab tab)
        {
            if (activeTab == tab) return;
            activeTab = tab;
            currentPage = 0;
            RefreshCurrentView();
        }

        void ChangePage(int delta)
        {
            int totalItems = activeTab == PrepTab.Posters ? posters.Length : (activeTab == PrepTab.BattleBgs ? battleBgs.Length : 1);
            int totalPages = Mathf.Max(1, Mathf.CeilToInt(totalItems / (float)GridPageSize));
            currentPage = Mathf.Clamp(currentPage + delta, 0, totalPages - 1);
            RefreshCurrentView();
        }

        void OnGridCellClicked(int cellIndex)
        {
            if (cellIndex < 0 || cellIndex >= gridCells.Count) return;
            string itemId = gridCells[cellIndex].ItemId;
            if (string.IsNullOrEmpty(itemId)) return;
            if (!PreBattleLoadoutService.IsUnlocked(itemId, activeTab == PrepTab.Posters))
            {
                statusText.text = "尚未获得，可在潮流盲盒中解锁。";
                return;
            }

            if (activeTab == PrepTab.Posters)
                PreBattleLoadoutService.SetLoadingPoster(itemId);
            else if (activeTab == PrepTab.BattleBgs)
                PreBattleLoadoutService.SetBattleBackground(itemId);

            RefreshCurrentView();
        }

        void OnPreviewClicked()
        {
            var cur = PreBattleLoadoutService.Current;
            SceneLoadingOverlay.EnsureInstance().PreviewPreBattleLoadout(cur.LoadingPosterId);
        }

        void Update()
        {
            if (!IsOpen || activeTab != PrepTab.Runners) return;
            if (singleRunnerAnimImg == null || runnerAtlasTex == null || activeRunnerManifest == null) return;
            runnerAnimTime += Time.unscaledDeltaTime;
            int total = Mathf.Max(1, activeRunnerManifest.frames);
            int frame = Mathf.FloorToInt(runnerAnimTime * activeRunnerManifest.fps) % total;
            int cols = Mathf.Max(1, activeRunnerManifest.cols);
            int rows = Mathf.Max(1, activeRunnerManifest.rows);
            int r = frame / cols;
            int c = frame % cols;
            float cw = 1f / cols;
            float ch = 1f / rows;
            singleRunnerAnimImg.uvRect = new Rect(c * cw, 1f - (r + 1) * ch, cw, ch);
        }

        void RefreshCurrentView()
        {
            var cur = PreBattleLoadoutService.Current;
            for (int i = 0; i < 5; i++)
            {
                bool on = (int)activeTab == i;
                tabBtns[i].image.color = on ? ActiveBtnTint : IdleBtnTint;
                tabLabels[i].color = on ? ActiveGoldText : IdleText;
            }

            bool isGrid = activeTab == PrepTab.Posters || activeTab == PrepTab.BattleBgs;
            gridContainerGo.SetActive(isGrid);
            singleSlotContainerGo.SetActive(!isGrid);
            prevPageBtn.gameObject.SetActive(isGrid);
            nextPageBtn.gameObject.SetActive(isGrid);
            pageText.gameObject.SetActive(isGrid);
            previewBtn.gameObject.SetActive(activeTab != PrepTab.Barrages);

            if (activeTab == PrepTab.Posters)
            {
                var activeP = PreBattleLoadoutService.ResolvePoster(cur.LoadingPosterId);
                int owned = Array.FindAll(posters, p => PreBattleLoadoutService.IsUnlocked(p.id, true)).Length;
                statusText.text = $"当前海报【{activeP.name}】    已收集 {owned} / {posters.Length}    点击已获得的海报切换";
                RenderPosterGrid(cur.LoadingPosterId);
            }
            else if (activeTab == PrepTab.BattleBgs)
            {
                var activeBg = PreBattleLoadoutService.ResolveBattleBackground(cur.BattleBackgroundId);
                int owned = Array.FindAll(battleBgs, b => PreBattleLoadoutService.IsUnlocked(b.id, false)).Length;
                statusText.text = $"当前场地【{activeBg.name}】    已收集 {owned} / {battleBgs.Length}    装备后下次战斗生效";
                RenderBattleBgGrid(cur.BattleBackgroundId);
            }
            else if (activeTab == PrepTab.CardFaces)
            {
                int gender = GameFlowManager.Instance?.ActiveSave?.Gender ?? 0;
                string sex = gender == 1 ? "女小奥奇" : "男小奥奇";
                statusText.text = $"当前战前卡面：【奥奇当前形象 · {sex}】  ·  战前卡面底层槽位已就绪";
                singleActiveBadgeGo.SetActive(true);
                singleAvatarPreviewImg.gameObject.SetActive(true);
                singleRunnerAnimImg.gameObject.SetActive(false);
                singleAvatarPreviewImg.sprite = (gender == 1 && girlAvatarSp != null) ? girlAvatarSp : boyAvatarSp;
                singleCardTitleTmp.text = $"奥奇当前形象（{sex}）";
                singleCardDescTmp.text = "自动同步当前存档的小奥奇全身形象，站在战前加载海报左侧擂台迎战！";
                singleReservedNoticeTmp.text = "官方扩展战前卡面\n（逐宇星骰 · 时间怪盗 · 绝命准星 等 9 套）\n\n底层卡面槽位与替换接口已完整实现，\n当前版本暂不实装额外卡面，\n后续解锁后将直接在此一键替换小奥奇形象！";
            }
            else if (activeTab == PrepTab.Runners)
            {
                statusText.text = "当前加载进度条奔跑小人：【小诺追苹果】  ·  战斗加载与场景切换统一复用精致进度条";
                singleActiveBadgeGo.SetActive(true);
                singleAvatarPreviewImg.gameObject.SetActive(false);
                singleRunnerAnimImg.gameObject.SetActive(true);
                singleRunnerAnimImg.texture = runnerAtlasTex;
                singleCardTitleTmp.text = "小诺追苹果（官方经典）";
                singleCardDescTmp.text = "官方 2× MSAA 18 帧经典小诺追红苹果奔跑动画，丝滑沿进度条从 0% 跑到 100%！";
                singleReservedNoticeTmp.text = "扩展进度条奔跑小人\n（小诺开飞车 · 经典萌宠奔跑 等）\n\n底层奔跑小人槽位已解耦实现，\n当前版本默认实装「小诺追苹果」，\n后续新增载具/萌宠小人可在此随心切换！";
            }
            else
            {
                statusText.text = "战前宣言（入场弹幕横幅与专属语音） · 底层数据槽位已预留，当前版本暂未实装";
                singleActiveBadgeGo.SetActive(false);
                singleAvatarPreviewImg.gameObject.SetActive(false);
                singleRunnerAnimImg.gameObject.SetActive(false);
                singleCardTitleTmp.text = "战前宣言 · 暂未实装";
                singleCardDescTmp.text = "底层已完整预留 BarrageId / 台词索引 / 语音开关配置与事件钩子。";
                singleReservedNoticeTmp.text = "官方战前宣言体系\n（无极神耀 · 竞技之王 · 秩序女神语音 等 14 套）\n\n已整理入资产总控台「战前准备」专题页，\n当前版本暂不实装进战斗，\n后续一键即可接入开场滑入与配音！";
            }
        }

        void RenderPosterGrid(string activeId)
        {
            int totalPages = Mathf.Max(1, Mathf.CeilToInt(posters.Length / (float)GridPageSize));
            currentPage = Mathf.Clamp(currentPage, 0, totalPages - 1);
            pageText.text = $"{currentPage + 1} / {totalPages}";
            prevPageBtn.interactable = currentPage > 0;
            nextPageBtn.interactable = currentPage < totalPages - 1;

            int start = currentPage * GridPageSize;
            for (int i = 0; i < GridPageSize; i++)
            {
                var cell = gridCells[i];
                int idx = start + i;
                if (idx >= posters.Length)
                {
                    cell.RootGo.SetActive(false);
                    cell.ItemId = null;
                    continue;
                }
                var item = posters[idx];
                bool unlocked = PreBattleLoadoutService.IsUnlocked(item.id, true);
                bool selected = string.Equals(item.id, activeId, StringComparison.OrdinalIgnoreCase);
                cell.RootGo.SetActive(true);
                cell.ItemId = item.id;
                cell.ThumbImg.sprite = GetCachedThumb(item.ThumbFullPath);
                cell.ThumbImg.color = unlocked ? Color.white : new Color(.42f, .43f, .5f, 1f);
                cell.TitleTmp.text = $"{item.order:00} {item.name}";
                cell.TitleTmp.color = selected ? ActiveGoldText : IdleText;
                cell.SubTmp.text = unlocked ? "动态海报" : "潮流盲盒解锁";
                cell.BorderImg.color = selected ? CardBorderSelected : CardBorderIdle;
                cell.BgImg.color = selected ? CardBgSelected : CardBgIdle;
                cell.ActiveBadgeGo.SetActive(selected);
            }
        }

        void RenderBattleBgGrid(string activeId)
        {
            int totalPages = Mathf.Max(1, Mathf.CeilToInt(battleBgs.Length / (float)GridPageSize));
            currentPage = Mathf.Clamp(currentPage, 0, totalPages - 1);
            pageText.text = $"{currentPage + 1} / {totalPages}";
            prevPageBtn.interactable = currentPage > 0;
            nextPageBtn.interactable = currentPage < totalPages - 1;

            int start = currentPage * GridPageSize;
            for (int i = 0; i < GridPageSize; i++)
            {
                var cell = gridCells[i];
                int idx = start + i;
                if (idx >= battleBgs.Length)
                {
                    cell.RootGo.SetActive(false);
                    cell.ItemId = null;
                    continue;
                }
                var item = battleBgs[idx];
                bool unlocked = PreBattleLoadoutService.IsUnlocked(item.id, false);
                bool selected = string.Equals(item.id, activeId, StringComparison.OrdinalIgnoreCase);
                cell.RootGo.SetActive(true);
                cell.ItemId = item.id;
                cell.ThumbImg.sprite = GetCachedThumb(item.ThumbFullPath);
                cell.ThumbImg.color = unlocked ? Color.white : new Color(.42f, .43f, .5f, 1f);
                cell.TitleTmp.text = $"{item.order:00} {item.name}";
                cell.TitleTmp.color = selected ? ActiveGoldText : IdleText;
                cell.SubTmp.text = !unlocked ? "潮流盲盒解锁" : item.order == 1 ? "经典默认" : "高清场地";
                cell.BorderImg.color = selected ? CardBorderSelected : CardBorderIdle;
                cell.BgImg.color = selected ? CardBgSelected : CardBgIdle;
                cell.ActiveBadgeGo.SetActive(selected);
            }
        }

        void EnsureSingleSlotPreviewAssetsLoaded()
        {
            string baseDir = GameFlowManager.ResolveExternalBasePackDir();
            if (boyAvatarSp == null)
                boyAvatarSp = GetCachedThumb(Path.Combine(baseDir, "prologue", "create_role", "boy.png"));
            if (girlAvatarSp == null)
                girlAvatarSp = GetCachedThumb(Path.Combine(baseDir, "prologue", "create_role", "girl.png"));
            if (runnerAtlasTex == null && activeRunnerManifest != null && File.Exists(activeRunnerManifest.AtlasFullPath))
            {
                byte[] bytes = File.ReadAllBytes(activeRunnerManifest.AtlasFullPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tex.LoadImage(bytes))
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Bilinear;
                    ownedAssets.Add(tex);
                    runnerAtlasTex = tex;
                }
                else
                {
                    Destroy(tex);
                }
            }
        }

        Sprite GetCachedThumb(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;
            if (thumbCache.TryGetValue(fullPath, out var sp)) return sp;
            byte[] bytes = File.ReadAllBytes(fullPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes))
            {
                Destroy(tex);
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            ownedAssets.Add(tex);
            sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            ownedAssets.Add(sp);
            thumbCache[fullPath] = sp;
            return sp;
        }

        static TMP_Text CreateLabel(
            RectTransform parent, string name, string text,
            float cx, float cy, float w, float h, float size,
            Color color, TMP_FontAsset font, bool outline, float minAutoSize = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.sizeDelta = new Vector2(w, h);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.enableAutoSizing = minAutoSize > 0f;
            if (minAutoSize > 0f)
            {
                tmp.fontSizeMin = minAutoSize;
                tmp.fontSizeMax = size;
            }
            RuntimeChineseFont.ApplyCrispStyle(tmp, useBoldFace: true, withOutline: outline,
                outlineColor: new Color32(14, 24, 52, 245), outlineWidth: outline ? 0.12f : 0f,
                withShadow: false, sharpness: 0.42f);
            return tmp;
        }

        static (Button Btn, TMP_Text Title) CreatePillButton(
            RectTransform parent, string name, Sprite skin, TMP_FontAsset font,
            float cx, float cy, float w, float h,
            string title, float fontSize, Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.sizeDelta = new Vector2(w, h);

            var img = go.GetComponent<Image>();
            img.sprite = skin;
            img.type = skin != null && skin.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.color = IdleBtnTint;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var titleTmp = CreateLabel(rt, "Title", title, 0f, 0f, w - 18f, h - 6f, fontSize, IdleText, font, outline: true, minAutoSize: 13.5f);
            return (btn, titleTmp);
        }
    }
}
