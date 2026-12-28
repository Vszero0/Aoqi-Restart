using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Aoqi.Runtime.UI.RewardPagination;

namespace Aoqi.Runtime.UI
{
    internal static class RewardPagination
    {
        // Top-left PNG coordinates, exclusive right/bottom edges. The last title
        // outline pixel is on row 127. Keep the entire name box inside the inset.
        public readonly struct PageLayout
        {
            public const float Scale = 1.6f;
            public const float PanelWidth = 664 * Scale, PanelHeight = 485 * Scale;
            public const float SafeTop = 128 * Scale + 24f, SafeBottom = 344 * Scale;
            public const float CenterX = (29 + 636 - 664) * Scale / 2;
            public const float FrameSize = 112f, IconSize = 96f, CellWidth = 150f;
            public const float NameSize = 22f, AmountSize = 24f;
            public const float NameGap = 4f, NameHeight = 32f;
            public const float CardHeight = FrameSize + NameGap + NameHeight;
            public const float RowPitch = CardHeight + 14f;
            public const float PagerTop = SafeBottom + 22f, PagerHeight = 48f;
            public const float ConfirmTop = PanelHeight - 122f;
            public const int Columns = 6, Capacity = Columns * 2;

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
        RectTransform officialPanelRt;
        RewardGrantResult currentResult;
        int currentPage;
        RectTransform pager;
        Button previousPage, nextPage;
        TextMeshProUGUI pageLabel;
        TextMeshProUGUI titleLabel;
        TextMeshProUGUI overflowNoteLbl;
        readonly List<SlotView> slotViews = new();
        RectTransform tooltipRt;
        TextMeshProUGUI tooltipNameLbl;
        TextMeshProUGUI tooltipOwnedLbl;
        TextMeshProUGUI tooltipDescLbl;
        Sprite panelBgSprite;
        Sprite slotBlueSprite;
        Sprite slotPurpleSprite;
        Sprite slotGoldSprite;
        Sprite tooltipBgSprite;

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
            slotBlueSprite = assetCache?.LoadExternalSprite("ui/reward_modal/slot_blue.png");
            slotPurpleSprite = assetCache?.LoadExternalSprite("ui/reward_modal/slot_purple.png");
            slotGoldSprite = assetCache?.LoadExternalSprite("ui/reward_modal/slot_gold.png");
            tooltipBgSprite = assetCache?.LoadExternalSprite("ui/reward_modal/tooltip_bg.png");

            // Hide legacy flat white box & legacy placeholder cards (preserve confirmButton's "太棒了" sprite!)
            Sprite okSprite = confirmButton != null && confirmButton.targetGraphic is Image okOldImg ? okOldImg.sprite : null;
            for (int i = 0; i < modalRoot.transform.childCount; i++)
                modalRoot.transform.GetChild(i).gameObject.SetActive(false);

            // Build official 1:1 golden reward panel (664x485 at uniform scale)
            var panelGo = new GameObject("OfficialRewardPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            panelGo.transform.SetParent(modalRoot.transform, false);
            officialPanelRt = (RectTransform)panelGo.transform;
            officialPanelRt.anchorMin = officialPanelRt.anchorMax = new Vector2(0.5f, 0.5f);
            officialPanelRt.pivot = new Vector2(0.5f, 0.5f);
            officialPanelRt.anchoredPosition = Vector2.zero;
            officialPanelRt.sizeDelta = new Vector2(PageLayout.PanelWidth, PageLayout.PanelHeight);
            var panelImg = panelGo.GetComponent<Image>();
            if (panelBgSprite != null)
            {
                panelImg.sprite = panelBgSprite;
                panelImg.color = Color.white;
                panelImg.preserveAspect = true;
            }
            else
            {
                panelImg.color = new Color32(255, 225, 139, 255);
                var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
                titleGo.transform.SetParent(officialPanelRt, false);
                titleLabel = titleGo.GetComponent<TextMeshProUGUI>();
                titleLabel.rectTransform.anchorMin = titleLabel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                titleLabel.rectTransform.anchoredPosition = new Vector2(0f, -54f);
                titleLabel.rectTransform.sizeDelta = new Vector2(650f, 50f);
                titleLabel.fontSize = 30f;
                titleLabel.color = new Color32(92, 48, 20, 255);
                titleLabel.alignment = TextAlignmentOptions.Center;
                RuntimeChineseFont.ApplyCrispStyle(titleLabel, useBoldFace: true, withOutline: false, withShadow: false);
            }

            // Proportional hit target aligned to the official baked top-right X button on panel_bg.png.
            var closeGo = new GameObject("CloseHitBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(officialPanelRt, false);
            var closeRt = (RectTransform)closeGo.transform;
            closeRt.anchorMin = new Vector2(558f / 664f, 1f - 53f / 485f);
            closeRt.anchorMax = new Vector2(635f / 664f, 1f);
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
            pager.sizeDelta = new Vector2(244f, PageLayout.PagerHeight);
            pager.anchoredPosition = new Vector2(0f, -PageLayout.PagerTop - PageLayout.PagerHeight / 2);
            previousPage = BuildArrow("left", -1);
            nextPage = BuildArrow("right", 1);
            pageLabel = new GameObject("Page", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            pageLabel.rectTransform.SetParent(pager, false);
            pageLabel.rectTransform.sizeDelta = new Vector2(140f, PageLayout.PagerHeight);
            pageLabel.fontSize = 24f;
            pageLabel.alignment = TextAlignmentOptions.Center;
            pageLabel.color = new Color32(77, 40, 18, 255);
            pageLabel.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(pageLabel, useBoldFace: true, withOutline: false, withShadow: false);

            // Optional compact note for warehouse overflow or extra items
            var noteGo = new GameObject("OverflowNote", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            noteGo.transform.SetParent(officialPanelRt, false);
            var noteRt = (RectTransform)noteGo.transform;
            noteRt.anchorMin = noteRt.anchorMax = new Vector2(0.5f, 1f);
            noteRt.anchoredPosition = new Vector2(0f, -72f * PageLayout.Scale / 2);
            noteRt.sizeDelta = new Vector2(640f, 34f);
            overflowNoteLbl = noteGo.GetComponent<TextMeshProUGUI>();
            overflowNoteLbl.fontSize = 20f;
            overflowNoteLbl.color = new Color32(120, 56, 12, 255);
            overflowNoteLbl.alignment = TextAlignmentOptions.Center;
            overflowNoteLbl.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(overflowNoteLbl, useBoldFace: true, withOutline: false, withShadow: false, sharpness: 0.34f);
            noteGo.SetActive(false);

            // Preserve user's favorite "太棒了" confirmation button!
            var okGo = new GameObject("GreatOkBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            okGo.transform.SetParent(officialPanelRt, false);
            var okRt = (RectTransform)okGo.transform;
            okRt.anchorMin = okRt.anchorMax = new Vector2(0.5f, 1f);
            okRt.pivot = new Vector2(0.5f, 0.5f);
            okRt.anchoredPosition = new Vector2(0f, -PageLayout.ConfirmTop - 46f);
            okRt.sizeDelta = new Vector2(226f, 92f);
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

            BuildHoverTooltip(officialPanelRt);
        }

        Button BuildArrow(string direction, int step)
        {
            var go = new GameObject(direction, typeof(RectTransform), typeof(Image), typeof(Button));
            var image = go.GetComponent<Image>();
            image.rectTransform.SetParent(pager, false);
            image.rectTransform.sizeDelta = new Vector2(48f, PageLayout.PagerHeight);
            image.rectTransform.anchoredPosition = new Vector2(step * 96f, 0f);
            image.sprite = assetCache?.LoadExternalSprite($"ui/geniusreform/btn_{direction}.png");
            image.preserveAspect = true;
            if (image.sprite == null)
            {
                image.color = Color.clear;
                var arrow = CreateTooltipLabel(image.rectTransform, "Arrow", 0, 0, 48, 48, 32, new Color32(77, 40, 18, 255));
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

        void BuildHoverTooltip(RectTransform parent)
        {
            var go = new GameObject("ItemTooltip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            tooltipRt = (RectTransform)go.transform;
            tooltipRt.anchorMin = tooltipRt.anchorMax = new Vector2(0.5f, 0.5f);
            tooltipRt.pivot = new Vector2(0f, 1f);
            tooltipRt.sizeDelta = new Vector2(316f, 150f);

            var bg = go.GetComponent<Image>();
            if (tooltipBgSprite != null)
            {
                bg.sprite = tooltipBgSprite;
                bg.color = new Color(1f, 1f, 1f, 0.96f);
            }
            else
            {
                bg.color = new Color32(34, 72, 108, 240);
            }
            bg.raycastTarget = false;

            tooltipNameLbl = CreateTooltipLabel(tooltipRt, "Name", 16f, 108f, 284f, 34f, 24f, Color.white);
            tooltipOwnedLbl = CreateTooltipLabel(tooltipRt, "Owned", 16f, 70f, 284f, 30f, 21f, new Color32(255, 234, 84, 255));
            tooltipDescLbl = CreateTooltipLabel(tooltipRt, "Desc", 16f, 10f, 284f, 56f, 19f, new Color32(242, 224, 152, 255));
            tooltipDescLbl.enableWordWrapping = true;
            tooltipDescLbl.alignment = TextAlignmentOptions.TopLeft;

            go.SetActive(false);
        }

        static TextMeshProUGUI CreateTooltipLabel(RectTransform parent, string name, float x, float y, float w, float h, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            var lbl = go.GetComponent<TextMeshProUGUI>();
            lbl.fontSize = size;
            lbl.color = color;
            lbl.alignment = TextAlignmentOptions.MidlineLeft;
            lbl.enableWordWrapping = false;
            lbl.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.03f, 0.08f, 0.16f, 0.92f), outlineWidth: 0.12f, withShadow: false);
            return lbl;
        }

        void ShowTooltip(SlotView slot)
        {
            if (tooltipRt == null || slot == null) return;
            tooltipNameLbl.text = slot.TooltipName;
            tooltipOwnedLbl.text = slot.TooltipOwned;
            tooltipDescLbl.text = slot.TooltipDesc;

            Vector2 center = officialPanelRt.InverseTransformPoint(slot.Rect.position);
            Vector2 bound = officialPanelRt.rect.size / 2 - Vector2.one * 16f;
            Vector2 size = tooltipRt.rect.size;
            float offset = PageLayout.FrameSize / 2 + 8f;
            float x = center.x + offset;
            if (x + size.x > bound.x) x = center.x - offset - size.x;
            tooltipRt.anchoredPosition = new Vector2(
                Mathf.Clamp(x, -bound.x, bound.x - size.x),
                Mathf.Clamp(center.y + size.y / 2, -bound.y + size.y, bound.y));
            tooltipRt.SetAsLastSibling();
            tooltipRt.gameObject.SetActive(true);
        }

        void HideTooltip()
        {
            if (tooltipRt != null) tooltipRt.gameObject.SetActive(false);
        }

        public void Show(RewardGrantResult result, string customTitle = "恭喜获得以下奖励！")
        {
            if (modalRoot == null || result == null) return;
            EnsureBound();
            EnsureOfficialView();
            currentResult = result;
            if (titleLabel != null) titleLabel.text = customTitle;
            bool warehouse = false;
            foreach (var reward in result.Granted)
                if (reward.PetDestination == PetStorageZone.Warehouse) { warehouse = true; break; }
            overflowNoteLbl.text = "部分新获得精灵因背包已满，已自动存入【精灵仓库】";
            overflowNoteLbl.gameObject.SetActive(warehouse);
            RenderPage(0);
            modalRoot.transform.SetAsLastSibling();
            modalRoot.SetActive(true);
        }

        void RenderPage(int pageIndex)
        {
            if (currentResult == null) return;
            HideTooltip();
            var layout = ComputePageLayout(currentResult.Granted.Count, pageIndex);
            currentPage = layout.PageIndex;
            pager.gameObject.SetActive(layout.PageCount > 1);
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
                BindSlot(slot, currentResult.Granted[layout.Start + i]);
            }
        }

        void BindSlot(SlotView slot, GrantedRewardRecord rec)
        {
            var src = rec.Source;
            var save = GameFlowManager.Instance?.ActiveSave;
            string name = !string.IsNullOrWhiteSpace(src.DisplayName) ? src.DisplayName : DefaultName(src);
            string amt = src.Type == RewardType.Pet ? $"Lv.{src.Level}" : $"x{FormatAmount(src.Amount)}";
            Sprite icon = ResolveRewardIcon(src);
            Sprite frame = ResolveSlotFrame(src);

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
                return rec.PetDestination == PetStorageZone.Warehouse
                    ? "新伙伴已自动存入【精灵仓库】，可随时调入背包出战。"
                    : "新伙伴已加入你的精灵背包，快去战术面板安排出战吧！";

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
            if (modalRoot != null) modalRoot.SetActive(false);
            OnClosed?.Invoke();
        }
    }
}
