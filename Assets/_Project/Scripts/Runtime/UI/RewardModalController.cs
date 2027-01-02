using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Aoqi.Runtime.UI.RewardPagination;

namespace Aoqi.Runtime.UI
{
    internal static class RewardPagination
    {
        // 5 adaptive native-1:1 official Flash vector tiers (Scale = 1.0f, zero 9-slice distortion):
        //   Tier 0 (1-2 items,  compact 1-row):  panel_bg_1_2.png   ( 600 x 504)
        //   Tier 1 (3-4 items,  medium  1-row):  panel_bg_3_4.png   ( 820 x 504)
        //   Tier 2 (5-6 items,  wide    1-row):  panel_bg_5_6.png   (1060 x 504)
        //   Tier 3 (7-12 items, 2-row no pager): panel_bg_7_12.png  (1060 x 676)
        //   Tier 4 (>12 items,  2-row + pager):  panel_bg.png       (1060 x 740, locked across all pages)
        public readonly struct PageLayout
        {
            public const float Scale = 1f;
            public const float CenterX = 0f;
            public const float ConfirmHeight = 84f;
            public const float FrameSize = 112f, IconSize = 96f, CellWidth = 150f;
            public const float NameSize = 22f, AmountSize = 24f;
            public const float NameGap = 4f, NameHeight = 32f;
            public const float CardHeight = FrameSize + NameGap + NameHeight;
            public const float RowPitch = CardHeight + 14f;
            public const int Columns = 6, Capacity = Columns * 2;

            public readonly int TierIndex;
            public readonly string BgAssetPath;
            public readonly float PanelWidth, PanelHeight, HeaderHeight;
            public readonly float CoreLeft, CoreRight, CoreTop, CoreBottom, TitleBottom;
            public readonly float SafeTop, SafeBottom;
            public readonly float PagerTop, PagerHeight, ConfirmTop, ConfirmAnchorY;
            public readonly int PageCount, PageIndex, Start, Count, Rows;
            public readonly float FirstTop;

            public PageLayout(int totalCount, int pageIndex)
            {
                int total = Math.Max(0, totalCount);
                PageCount = 1 + Math.Max(0, total - 1) / Capacity;
                PageIndex = Math.Max(0, Math.Min(pageIndex, PageCount - 1));
                Start = PageIndex * Capacity;
                Count = Math.Min(Capacity, total - Start);
                Rows = (Count + Columns - 1) / Columns;

                // Tier is determined strictly by totalCount so multi-page rewards (>12) stay locked
                // at 1060x740 across every page (preventing pager & confirm button jump on partial last pages).
                if (total <= 2)
                {
                    TierIndex = 0; BgAssetPath = "ui/reward_modal/panel_bg_1_2.png";
                    PanelWidth = 600f; PanelHeight = 504f; HeaderHeight = 64f;
                    CoreLeft = 24f; CoreRight = 576f; CoreTop = 74f; CoreBottom = 372f; TitleBottom = 135f;
                    SafeTop = 160f; SafeBottom = 352f; PagerTop = 0f; PagerHeight = 0f; ConfirmTop = 396f;
                }
                else if (total <= 4)
                {
                    TierIndex = 1; BgAssetPath = "ui/reward_modal/panel_bg_3_4.png";
                    PanelWidth = 820f; PanelHeight = 504f; HeaderHeight = 64f;
                    CoreLeft = 26f; CoreRight = 794f; CoreTop = 74f; CoreBottom = 372f; TitleBottom = 135f;
                    SafeTop = 160f; SafeBottom = 352f; PagerTop = 0f; PagerHeight = 0f; ConfirmTop = 396f;
                }
                else if (total <= 6)
                {
                    TierIndex = 2; BgAssetPath = "ui/reward_modal/panel_bg_5_6.png";
                    PanelWidth = 1060f; PanelHeight = 504f; HeaderHeight = 64f;
                    CoreLeft = 28f; CoreRight = 1032f; CoreTop = 74f; CoreBottom = 372f; TitleBottom = 135f;
                    SafeTop = 160f; SafeBottom = 352f; PagerTop = 0f; PagerHeight = 0f; ConfirmTop = 396f;
                }
                else if (total <= Capacity)
                {
                    TierIndex = 3; BgAssetPath = "ui/reward_modal/panel_bg_7_12.png";
                    PanelWidth = 1060f; PanelHeight = 676f; HeaderHeight = 68f;
                    CoreLeft = 28f; CoreRight = 1032f; CoreTop = 80f; CoreBottom = 536f; TitleBottom = 141f;
                    SafeTop = 164f; SafeBottom = 516f; PagerTop = 0f; PagerHeight = 0f; ConfirmTop = 564f;
                }
                else
                {
                    TierIndex = 4; BgAssetPath = "ui/reward_modal/panel_bg.png";
                    PanelWidth = 1060f; PanelHeight = 740f; HeaderHeight = 71f;
                    CoreLeft = 28f; CoreRight = 1032f; CoreTop = 83f; CoreBottom = 593f; TitleBottom = 144f;
                    SafeTop = 166f; SafeBottom = 540f; PagerTop = 546f; PagerHeight = 44f; ConfirmTop = 626f;
                }

                ConfirmAnchorY = 1f - (ConfirmTop + ConfirmHeight * .5f) / PanelHeight;
                float height = Rows == 0 ? 0 : CardHeight + (Rows - 1) * RowPitch;
                FirstTop = (SafeTop + SafeBottom - height) / 2;
            }

            public float SlotX(int index)
            {
                int rowCount = Math.Min(Columns, Count - index / Columns * Columns);
                return CenterX + (index % Columns - (rowCount - 1) * 0.5f) * CellWidth;
            }

            public float SlotTop(int index) => FirstTop + index / Columns * RowPitch;
        }

        public static PageLayout ComputePageLayout(int totalCount, int pageIndex) => new(totalCount, pageIndex);
    }

    /// <summary>
    /// Official 1:1 Reward Popup ("获得物品的面板") styled after official unifiedsummarygetpanel1:
    /// - Luminous official golden reward frame + quality slot cards + real HD item icons
    /// - Crisp bottom-right quantity badge (x5 / x3000 / Lv.10)
    /// - Official hover tooltip showing Item Name, Owned Count ("已拥有：X"), and Description
    /// - Preserves the crisp "太棒了" confirmation button!
    /// </summary>
    public sealed class RewardModalController : MonoBehaviour
    {
        [System.Serializable]
        public sealed class RewardCardRefs
        {
            public GameObject Root;
            public Image IconImage;
            public TMP_Text NameText;
            public TMP_Text AmountText;
            public TMP_Text TagText;
        }

        sealed class SlotView
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image FrameBg;
            public Image IconImg;
            public BlindBoxPreview Cosmetic;
            public TMP_Text NameLbl;
            public TextMeshProUGUI AmountLbl;
            public string TooltipName;
            public string TooltipOwned;
            public string TooltipDesc;
        }

        [Header("Core References")]
        [SerializeField] GameObject modalRoot;
        [SerializeField] TMP_Text headerText;
        [SerializeField] TMP_Text subtitleText;
        [SerializeField] Button confirmButton;
        [SerializeField] RewardCardRefs[] rewardCards;
        [SerializeField] PetAssetCache assetCache;
        [SerializeField] Sprite defaultCurrencySprite;
        [SerializeField] Sprite defaultItemSprite;

        public bool IsOpen => modalRoot != null && modalRoot.activeSelf;
        public event Action OnClosed;

        public void Configure(
            GameObject root,
            TMP_Text header,
            TMP_Text subtitle,
            Button okBtn,
            RewardCardRefs[] cards,
            PetAssetCache cache,
            Sprite currencySp = null,
            Sprite itemSp = null)
        {
            modalRoot = root;
            headerText = header;
            subtitleText = subtitle;
            confirmButton = okBtn;
            rewardCards = cards;
            assetCache = cache;
            defaultCurrencySprite = currencySp;
            defaultItemSprite = itemSp;
        }

        bool isBound;
        bool officialViewBuilt;
        RectTransform officialPanelRt, sparkleLayer, haloBackRt, closeRt, okRt, noteRt;
        Image panelImg;
        OfficialCelebrationFxLayer celebrationFx;
        RewardGrantResult currentResult;
        List<BlindBoxPoolEntry> cosmetics;
        PaperdollAssetStore cosmeticStore;
        int currentPage;
        RectTransform pager;
        Button previousPage, nextPage;
        TextMeshProUGUI pageLabel;
        TextMeshProUGUI titleLabel;
        TextMeshProUGUI overflowNoteLbl;
        readonly List<SlotView> slotViews = new();
        ItemHoverTooltip tooltip;
        Sprite panelBgSprite;
        readonly Sprite[] tierBgSprites = new Sprite[5];
        Sprite slotBlueSprite;
        Sprite slotPurpleSprite;
        Sprite slotGoldSprite;

        void Awake()
        {
            EnsureBound();
        }

        void EnsureBound()
        {
            if (isBound) return;
            isBound = true;
            if (confirmButton != null) confirmButton.onClick.AddListener(Close);
        }

        void EnsureOfficialView()
        {
            if (officialViewBuilt || modalRoot == null) return;
            officialViewBuilt = true;

            if (assetCache == null)
                assetCache = GetComponentInParent<PetAssetCache>() ?? FindObjectOfType<PetAssetCache>();

            panelBgSprite = assetCache?.LoadExternalSprite("ui/reward_modal/panel_bg.png");
            tierBgSprites[0] = assetCache?.LoadExternalSprite("ui/reward_modal/panel_bg_1_2.png");
            tierBgSprites[1] = assetCache?.LoadExternalSprite("ui/reward_modal/panel_bg_3_4.png");
            tierBgSprites[2] = assetCache?.LoadExternalSprite("ui/reward_modal/panel_bg_5_6.png");
            tierBgSprites[3] = assetCache?.LoadExternalSprite("ui/reward_modal/panel_bg_7_12.png");
            tierBgSprites[4] = panelBgSprite;
            slotBlueSprite = assetCache?.LoadExternalSprite("ui/reward_modal/slot_blue.png");
            slotPurpleSprite = assetCache?.LoadExternalSprite("ui/reward_modal/slot_purple.png");
            slotGoldSprite = assetCache?.LoadExternalSprite("ui/reward_modal/slot_gold.png");

            // Hide legacy flat white box & legacy placeholder cards (preserve confirmButton's "太棒了" sprite!)
            Sprite okSprite = confirmButton != null && confirmButton.targetGraphic is Image okOldImg ? okOldImg.sprite : null;
            for (int i = 0; i < modalRoot.transform.childCount; i++)
                modalRoot.transform.GetChild(i).gameObject.SetActive(false);

            var defaultLayout = ComputePageLayout(13, 0);

            // Build official 1:1 golden reward panel (dynamically sized per tier in RenderPage)
            var panelGo = new GameObject("OfficialRewardPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            panelGo.transform.SetParent(modalRoot.transform, false);
            officialPanelRt = (RectTransform)panelGo.transform;
            officialPanelRt.anchorMin = officialPanelRt.anchorMax = new Vector2(0.5f, 0.5f);
            officialPanelRt.pivot = new Vector2(0.5f, 0.5f);
            officialPanelRt.anchoredPosition = Vector2.zero;
            officialPanelRt.sizeDelta = new Vector2(defaultLayout.PanelWidth, defaultLayout.PanelHeight);
            panelImg = panelGo.GetComponent<Image>();
            if (panelBgSprite != null)
            {
                panelImg.sprite = panelBgSprite;
                panelImg.color = Color.white;
                panelImg.preserveAspect = false;
            }
            else
            {
                panelImg.color = new Color32(255, 225, 139, 255);
                var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
                titleGo.transform.SetParent(officialPanelRt, false);
                titleLabel = titleGo.GetComponent<TextMeshProUGUI>();
                titleLabel.rectTransform.anchorMin = titleLabel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                titleLabel.rectTransform.anchoredPosition = new Vector2(0f, -54f);
                titleLabel.rectTransform.sizeDelta = new Vector2(560f, 50f);
                titleLabel.fontSize = 30f;
                titleLabel.color = new Color32(92, 48, 20, 255);
                titleLabel.alignment = TextAlignmentOptions.Center;
                RuntimeChineseFont.ApplyCrispStyle(titleLabel, useBoldFace: true, withOutline: false, withShadow: false);
            }

            // Proportional hit target aligned to the official baked top-right X button (updated per tier in RenderPage).
            var closeGo = new GameObject("CloseHitBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(officialPanelRt, false);
            closeRt = (RectTransform)closeGo.transform;
            closeRt.anchorMin = new Vector2((defaultLayout.PanelWidth - 110f) / defaultLayout.PanelWidth, 1f - 56f / defaultLayout.PanelHeight);
            closeRt.anchorMax = new Vector2((defaultLayout.PanelWidth - 27f) / defaultLayout.PanelWidth, 1f);
            closeRt.offsetMin = closeRt.offsetMax = Vector2.zero;
            var closeImg = closeGo.GetComponent<Image>();
            closeImg.color = new Color(1f, 1f, 1f, 0f);
            closeImg.raycastTarget = true;
            var closeBtn = closeGo.GetComponent<Button>();
            closeBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            closeBtn.onClick.AddListener(Close);

            pager = new GameObject("RewardPager", typeof(RectTransform)).GetComponent<RectTransform>();
            pager.SetParent(officialPanelRt, false);
            pager.anchorMin = pager.anchorMax = new Vector2(0.5f, 1f);
            pager.sizeDelta = new Vector2(244f, defaultLayout.PagerHeight);
            pager.anchoredPosition = new Vector2(0f, -defaultLayout.PagerTop - defaultLayout.PagerHeight / 2f);
            previousPage = BuildArrow("left", -1, defaultLayout.PagerHeight);
            nextPage = BuildArrow("right", 1, defaultLayout.PagerHeight);
            pageLabel = new GameObject("Page", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            pageLabel.rectTransform.SetParent(pager, false);
            pageLabel.rectTransform.sizeDelta = new Vector2(140f, defaultLayout.PagerHeight);
            pageLabel.fontSize = 24f;
            pageLabel.alignment = TextAlignmentOptions.Center;
            pageLabel.color = new Color32(77, 40, 18, 255);
            pageLabel.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(pageLabel, useBoldFace: true, withOutline: false, withShadow: false);

            // Optional compact note for warehouse overflow or extra items (centered inside top white header bar)
            var noteGo = new GameObject("OverflowNote", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            noteGo.transform.SetParent(officialPanelRt, false);
            noteRt = (RectTransform)noteGo.transform;
            noteRt.anchorMin = noteRt.anchorMax = new Vector2(0.5f, 1f);
            noteRt.anchoredPosition = new Vector2(-36f, -36f);
            noteRt.sizeDelta = new Vector2(680f, 34f);
            overflowNoteLbl = noteGo.GetComponent<TextMeshProUGUI>();
            overflowNoteLbl.enableAutoSizing = true;
            overflowNoteLbl.fontSizeMin = 14f;
            overflowNoteLbl.fontSizeMax = 20f;
            overflowNoteLbl.color = new Color32(120, 56, 12, 255);
            overflowNoteLbl.alignment = TextAlignmentOptions.Center;
            overflowNoteLbl.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(overflowNoteLbl, useBoldFace: true, withOutline: false, withShadow: false, sharpness: 0.34f);
            noteGo.SetActive(false);

            // Preserve user's favorite "太棒了" confirmation button!
            var okGo = new GameObject("GreatOkBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            okGo.transform.SetParent(officialPanelRt, false);
            okRt = (RectTransform)okGo.transform;
            okRt.pivot = new Vector2(0.5f, 0.5f);
            // UiHoverJuicyButton caches this offset. RenderPage moves the anchor, leaving the offset for hover.
            okRt.anchoredPosition = Vector2.zero;
            okRt.sizeDelta = new Vector2(208f, PageLayout.ConfirmHeight);
            var okImg = okGo.GetComponent<Image>();
            if (okSprite != null)
            {
                okImg.sprite = okSprite;
                okImg.preserveAspect = true;
            }
            else
            {
                okImg.color = new Color32(42, 166, 248, 255);
            }
            var okBtn = okGo.GetComponent<Button>();
            okBtn.targetGraphic = okImg;
            okBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            okBtn.onClick.AddListener(Close);
            OfficialUiHoverManager.AttachJuicyButton(okBtn, 1.07f, 0.95f, 1.5f, null, centerPivot: true, brightOnHover: true, preserveAspect: true);

            // Parent tooltip to full-screen modalRoot so compact 600px tiers never clip or overlap hovered slots!
            tooltip = new ItemHoverTooltip((RectTransform)modalRoot.transform, assetCache);

            // Keep both rotating Halo starburst AND sparkles strictly BEHIND officialPanelRt so celebration FX
            // radiates cleanly from under the opaque panel without overlapping or bleeding onto reward items!
            haloBackRt = (RectTransform)new GameObject("Halo", typeof(RectTransform)).transform;
            haloBackRt.SetParent(modalRoot.transform, false);
            haloBackRt.SetSiblingIndex(officialPanelRt.GetSiblingIndex());
            sparkleLayer = (RectTransform)new GameObject("Sparkles", typeof(RectTransform)).transform;
            sparkleLayer.SetParent(haloBackRt, false);
            celebrationFx = modalRoot.AddComponent<OfficialCelebrationFxLayer>();
            celebrationFx.Mount(haloBackRt, sparkleLayer, Vector2.one * 1680, officialPanelRt.sizeDelta + new Vector2(240, 180));
        }

        Button BuildArrow(string direction, int step, float arrowHeight)
        {
            var go = new GameObject(direction, typeof(RectTransform), typeof(Image), typeof(Button));
            var image = go.GetComponent<Image>();
            image.rectTransform.SetParent(pager, false);
            image.rectTransform.sizeDelta = new Vector2(48f, arrowHeight);
            image.rectTransform.anchoredPosition = new Vector2(step * 96f, 0f);
            image.sprite = assetCache?.LoadExternalSprite($"ui/geniusreform/btn_{direction}.png");
            image.preserveAspect = true;
            if (image.sprite == null)
            {
                image.color = Color.clear;
                var arrow = ItemHoverTooltip.CreateTooltipLabel(image.rectTransform, "Arrow", 0, 0, 48, 48, 32, new Color32(77, 40, 18, 255));
                arrow.text = step < 0 ? "<" : ">";
                arrow.alignment = TextAlignmentOptions.Center;
            }
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => RenderPage(currentPage + step));
            return button;
        }

        SlotView BuildSlotView(RectTransform parent, int index)
        {
            var go = new GameObject($"RewardSlot_{index}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(PageLayout.FrameSize, PageLayout.FrameSize);

            var frameImg = go.GetComponent<Image>();
            frameImg.sprite = slotPurpleSprite ?? slotGoldSprite;
            frameImg.preserveAspect = true;
            frameImg.raycastTarget = true;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            iconGo.transform.SetParent(rt, false);
            var iconRt = (RectTransform)iconGo.transform;
            iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = new Vector2(0f, 3f);
            iconRt.sizeDelta = new Vector2(PageLayout.IconSize, PageLayout.IconSize);
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            var amtGo = new GameObject("Amount", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            amtGo.transform.SetParent(rt, false);
            var amtRt = (RectTransform)amtGo.transform;
            amtRt.anchorMin = new Vector2(0f, 0f);
            amtRt.anchorMax = new Vector2(1f, 0f);
            amtRt.pivot = new Vector2(0.5f, 0f);
            amtRt.offsetMin = new Vector2(6f, 4f);
            amtRt.offsetMax = new Vector2(-7f, 34f);
            var amtLbl = amtGo.GetComponent<TextMeshProUGUI>();
            amtLbl.fontSize = PageLayout.AmountSize;
            amtLbl.color = Color.white;
            amtLbl.alignment = TextAlignmentOptions.BottomRight;
            amtLbl.enableWordWrapping = false;
            amtLbl.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(amtLbl, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.06f, 0.14f, 0.34f, 0.98f), outlineWidth: 0.22f, withShadow: true);

            var caption = new GameObject("Name", typeof(RectTransform), typeof(TextMeshProUGUI))
                .GetComponent<TextMeshProUGUI>();
            var label = caption.rectTransform;
            label.SetParent(rt, false);
            label.anchorMin = label.anchorMax = new Vector2(0.5f, 0f);
            label.anchoredPosition = new Vector2(0f, -PageLayout.NameGap - PageLayout.NameHeight / 2);
            label.sizeDelta = new Vector2(PageLayout.CellWidth - 6f, PageLayout.NameHeight);
            caption.color = new Color32(77, 40, 18, 255);
            caption.fontSize = PageLayout.NameSize;
            caption.enableAutoSizing = false;
            caption.enableWordWrapping = false;
            caption.overflowMode = TextOverflowModes.Ellipsis;
            caption.alignment = TextAlignmentOptions.Center;
            caption.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(caption, useBoldFace: true, withOutline: false, withShadow: false);
            amtLbl.enableAutoSizing = false;
            var slot = new SlotView
            {
                Root = go,
                Rect = rt,
                FrameBg = frameImg,
                IconImg = iconImg,
                NameLbl = caption,
                AmountLbl = amtLbl
            };

            var trig = go.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => ShowTooltip(slot));
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => HideTooltip());
            trig.triggers.Add(enter);
            trig.triggers.Add(exit);
            return slot;
        }

        void ShowTooltip(SlotView slot)
        {
            if (slot != null) tooltip?.Show(slot.Rect, slot.TooltipName, slot.TooltipOwned, slot.TooltipDesc);
        }

        void HideTooltip() => tooltip?.Hide();

        public void Show(RewardGrantResult result, string customTitle = "恭喜获得以下奖励！")
        {
            if (modalRoot == null || result == null) return;
            // Keep the original grant/receipt order intact for the caller.
            currentResult = new RewardGrantResult { ClaimFlagId = result.ClaimFlagId };
            foreach (var r in result.Granted)
                if (r.Source?.Type == RewardType.Currency) currentResult.Granted.Add(r);
            foreach (var r in result.Granted)
                if (r.Source?.Type != RewardType.Currency) currentResult.Granted.Add(r);
            cosmetics = null;
            bool warehouse = false;
            foreach (var reward in result.Granted)
                if (reward.PetDestination == PetStorageZone.Warehouse) { warehouse = true; break; }
            OpenModal(customTitle, warehouse);
        }

        internal void ShowCosmetics(PaperdollAssetStore store, IReadOnlyList<BlindBoxDrawOutcome> draws)
        {
            if (modalRoot == null || store == null) return;
            var receipt = CosmeticBlindBoxService.BuildReceipt(store.Catalog, draws);
            if (receipt.Count == 0) return;
            currentResult = null;
            cosmeticStore = store;
            cosmetics = receipt;
            OpenModal("恭喜获得以下奖励！", false);
        }

        void OpenModal(string customTitle, bool warehouse)
        {
            EnsureBound();
            EnsureOfficialView();
            if (titleLabel != null) titleLabel.text = customTitle;
            overflowNoteLbl.text = "部分新获得精灵因背包已满，已自动存入【精灵仓库】";
            overflowNoteLbl.gameObject.SetActive(warehouse);
            RenderPage(0);
            modalRoot.transform.SetAsLastSibling();
            modalRoot.SetActive(true);
            celebrationFx?.PlayIntro(officialPanelRt, showCelebration: true);
        }

        void RenderPage(int pageIndex)
        {
            if (currentResult == null && cosmetics == null) return;
            HideTooltip();
            var layout = cosmetics == null ? ComputePageLayout(currentResult.Granted.Count, pageIndex)
                : ComputePageLayout(cosmetics.Count, pageIndex);
            currentPage = layout.PageIndex;

            // Apply adaptive tier frame & geometry (locked across pages when totalCount > 12)
            officialPanelRt.sizeDelta = new Vector2(layout.PanelWidth, layout.PanelHeight);
            var tierSprite = tierBgSprites[layout.TierIndex] ?? panelBgSprite;
            if (tierSprite != null) panelImg.sprite = tierSprite;
            if (closeRt != null)
            {
                closeRt.anchorMin = new Vector2((layout.PanelWidth - 110f) / layout.PanelWidth, 1f - 56f / layout.PanelHeight);
                closeRt.anchorMax = new Vector2((layout.PanelWidth - 27f) / layout.PanelWidth, 1f);
                closeRt.offsetMin = closeRt.offsetMax = Vector2.zero;
            }
            if (okRt != null) okRt.anchorMin = okRt.anchorMax = new Vector2(.5f, layout.ConfirmAnchorY);
            if (noteRt != null)
            {
                noteRt.anchoredPosition = new Vector2(-42f, -layout.HeaderHeight * 0.5f);
                noteRt.sizeDelta = new Vector2(Mathf.Max(360f, layout.PanelWidth - 160f), 34f);
            }
            if (haloBackRt != null)
            {
                float haloScale = Mathf.Clamp(Mathf.Max(layout.PanelWidth / 1060f, layout.PanelHeight / 740f), 0.72f, 1f);
                haloBackRt.localScale = Vector3.one * haloScale;
            }

            pager.gameObject.SetActive(layout.PageCount > 1);
            if (layout.PageCount > 1)
            {
                pager.sizeDelta = new Vector2(244f, layout.PagerHeight);
                pager.anchoredPosition = new Vector2(0f, -layout.PagerTop - layout.PagerHeight * 0.5f);
            }
            previousPage.interactable = currentPage > 0;
            nextPage.interactable = currentPage + 1 < layout.PageCount;
            pageLabel.text = $"{currentPage + 1} / {layout.PageCount}";

            while (slotViews.Count < layout.Count)
                slotViews.Add(BuildSlotView(officialPanelRt, slotViews.Count));
            for (int i = 0; i < slotViews.Count; i++)
            {
                var slot = slotViews[i];
                slot.Root.SetActive(i < layout.Count);
                if (i >= layout.Count) continue;
                slot.Rect.anchorMin = slot.Rect.anchorMax = new Vector2(0.5f, 1f);
                slot.Rect.anchoredPosition = new Vector2(layout.SlotX(i), -layout.SlotTop(i) - PageLayout.FrameSize / 2);
                if (cosmetics != null) BindCosmetic(slot, cosmetics[layout.Start + i]);
                else BindSlot(slot, currentResult.Granted[layout.Start + i]);
            }
        }

        void BindCosmetic(SlotView slot, BlindBoxPoolEntry entry)
        {
            slot.FrameBg.sprite = entry.Rarity >= BlindBoxRarity.Epic ? slotGoldSprite :
                entry.Rarity == BlindBoxRarity.Rare ? slotPurpleSprite : slotBlueSprite;
            slot.FrameBg.color = entry.Rarity == BlindBoxRarity.Epic ? new Color32(255, 182, 107, 255) : Color.white;
            slot.IconImg.enabled = false;
            slot.Cosmetic ??= new BlindBoxPreview(cosmeticStore, slot.IconImg.transform,
                new Rect(0, 0, PageLayout.IconSize, PageLayout.IconSize));
            slot.Cosmetic.Show(entry);
            slot.AmountLbl.text = "";
            slot.TooltipName = slot.NameLbl.text = BlindBoxPreview.NameOf(cosmeticStore.Catalog, entry);
            slot.TooltipOwned = "已永久解锁";
            slot.TooltipDesc = $"{CosmeticBlindBoxService.RarityName(entry.Rarity)} · {entry.Subtitle}";
        }

        void BindSlot(SlotView slot, GrantedRewardRecord rec)
        {
            slot.Cosmetic?.Show(null);
            var src = rec.Source;
            var save = GameFlowManager.Instance?.ActiveSave;
            string name = !string.IsNullOrWhiteSpace(src.DisplayName) ? src.DisplayName : DefaultName(src);
            string amt = src.Type == RewardType.Pet ? $"Lv.{src.Level}" : $"x{FormatAmount(src.Amount)}";
            Sprite icon = ResolveRewardIcon(src);
            Sprite frame = ResolveSlotFrame(src);

            slot.FrameBg.color = Color.white;
            slot.FrameBg.sprite = frame ?? slotPurpleSprite ?? slotGoldSprite;
            slot.IconImg.sprite = icon ?? defaultItemSprite;
            slot.IconImg.enabled = slot.IconImg.sprite != null;
            slot.AmountLbl.text = amt;
            slot.NameLbl.text = name;

            slot.TooltipName = name;
            slot.TooltipOwned = ResolveOwnedLine(src, save);
            slot.TooltipDesc = ResolveDescription(src, rec);
        }

        Sprite ResolveSlotFrame(RewardEntry src) => src.Type switch
        {
            RewardType.Currency => slotGoldSprite ?? slotPurpleSprite,
            RewardType.Pet => slotGoldSprite ?? slotPurpleSprite,
            RewardType.Item when src.AssetId == "ball_1" || src.AssetId == "228" => slotPurpleSprite ?? slotBlueSprite,
            _ => slotPurpleSprite ?? slotGoldSprite
        };

        Sprite ResolveRewardIcon(RewardEntry src)
        {
            if (assetCache == null) return src.Type == RewardType.Currency ? defaultCurrencySprite : defaultItemSprite;
            switch (src.Type)
            {
                case RewardType.Currency:
                    if (src.AssetId == CurrencyIds.Gold)
                        return assetCache.LoadExternalSprite("ui/reward_modal/icon_gold.png") ?? defaultCurrencySprite ?? defaultItemSprite;
                    if (string.Equals(src.AssetId, CurrencyIds.Diamond, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(src.AssetId, CurrencyIds.StarShard, StringComparison.OrdinalIgnoreCase))
                        return assetCache.LoadExternalSprite("ui/reward_modal/icon_diamond.png") ?? defaultCurrencySprite ?? defaultItemSprite;
                    return defaultCurrencySprite ?? defaultItemSprite;

                case RewardType.Item:
                    if (!string.IsNullOrEmpty(src.AssetId))
                    {
                        var sp = assetCache.LoadExternalSprite($"ui/cultivation_v1/item_{src.AssetId}.png")
                            ?? assetCache.LoadExternalSprite($"ui/itemshop/icons/{src.AssetId}.png")
                            ?? assetCache.LoadExternalSprite($"ui/reward_modal/items/{src.AssetId}.png");
                        if (sp != null) return sp;
                    }
                    return defaultItemSprite;

                case RewardType.Pet:
                    if (int.TryParse(src.AssetId, out int uid))
                        return assetCache.GetAvatar(uid) ?? assetCache.GetPortrait(uid);
                    return defaultItemSprite;

                default:
                    return defaultItemSprite;
            }
        }

        static string ResolveOwnedLine(RewardEntry src, PlayerSaveProfile save)
        {
            if (save == null) return "";
            switch (src.Type)
            {
                case RewardType.Currency:
                    return $"已拥有：{save.GetCurrency(src.AssetId)}";
                case RewardType.Item:
                    return $"已拥有：{save.GetItemCount(src.AssetId)}";
                case RewardType.Pet:
                    if (int.TryParse(src.AssetId, out int uid))
                    {
                        int cnt = 0;
                        foreach (var p in save.OwnedPets) if (p.UnitId == uid) cnt++;
                        return $"已拥有：{cnt}";
                    }
                    return "";
                default:
                    return "";
            }
        }

        static string ResolveDescription(RewardEntry src, GrantedRewardRecord rec)
        {
            if (src.Type == RewardType.Currency)
            {
                if (src.AssetId == CurrencyIds.Gold)
                    return $"获得 {src.Amount} 金币，可用于购买道具、改造天赋或升级潜能。";
                if (src.AssetId == CurrencyIds.Diamond)
                    return $"获得 {src.Amount} 钻石，计入独立的钻石余额，不能抵扣金币消耗。";
            }

            if (src.Type == RewardType.Item)
            {
                var config = GameFlowManager.Instance?.Cultivation;
                if (config != null && int.TryParse(src.AssetId, out int id) && config.Items.TryGetValue(id, out var item))
                    return item.Describe();

                return src.AssetId switch
                {
                    "ball_1" => "奥奇学院基础捕捉道具，可用于收服野生精灵。",
                    "ball_2" => "捕捉率更高的高级精灵球，适合收服稀有野生精灵。",
                    "ball_4" => "特制高阶精灵球，拥有极高的野生精灵捕捉成功率。",
                    CultivationEconomyV1.Fruit => CultivationEconomyV1.FruitDescription,
                    _ => $"已入库 {src.Amount} 个，物品编号 {src.AssetId}。"
                };
            }

            if (src.Type == RewardType.Pet)
                return rec.PetDestination switch
                {
                    PetStorageZone.Warehouse => "新伙伴已自动存入【精灵仓库】，可随时调入背包出战。",
                    PetStorageZone.BossBag => "新伙伴已存入【BOSS克星专属背包】，快去背包/战术面板查看吧！",
                    _ => "新伙伴已加入你的精灵背包，快去战术面板安排出战吧！"
                };

            if (src.Type == RewardType.Formation)
                return "已解锁全新九宫格阵型，可在【战术】面板中切换使用。";

            return "奖励已自动存入你的背包与存档。";
        }

        static string FormatAmount(int amount) => amount >= 100000 ? $"{amount / 10000}万" : amount.ToString();

        static string DefaultName(RewardEntry src) => src.Type switch
        {
            RewardType.Currency => src.AssetId == CurrencyIds.Gold ? "金币" : src.AssetId == CurrencyIds.Diamond ? "钻石" : src.AssetId,
            RewardType.Formation => PetAssetCache.GetFormationName(src.AssetId),
            _ => src.AssetId
        };

        public void Close()
        {
            HideTooltip();
            currentResult = null;
            cosmetics = null;
            celebrationFx?.StopFx();
            if (modalRoot != null) modalRoot.SetActive(false);
            OnClosed?.Invoke();
        }
    }
}
