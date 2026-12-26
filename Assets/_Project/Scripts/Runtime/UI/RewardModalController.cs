using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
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

            // Build official 1:1 golden reward panel (664x485 scaled cleanly to 760x555)
            var panelGo = new GameObject("OfficialRewardPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            panelGo.transform.SetParent(modalRoot.transform, false);
            officialPanelRt = (RectTransform)panelGo.transform;
            officialPanelRt.anchorMin = officialPanelRt.anchorMax = new Vector2(0.5f, 0.5f);
            officialPanelRt.pivot = new Vector2(0.5f, 0.5f);
            officialPanelRt.anchoredPosition = Vector2.zero;
            officialPanelRt.sizeDelta = new Vector2(760f, 555f);
            var panelImg = panelGo.GetComponent<Image>();
            if (panelBgSprite != null)
            {
                panelImg.sprite = panelBgSprite;
                panelImg.color = Color.white;
            }
            else
            {
                panelImg.color = new Color32(255, 224, 118, 250);
            }

            // Invisible hit area over the official top-right 'X' button inside panel_bg.png
            var closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(officialPanelRt, false);
            var closeRt = (RectTransform)closeGo.transform;
            closeRt.anchorMin = closeRt.anchorMax = new Vector2(1f, 1f);
            closeRt.pivot = new Vector2(1f, 1f);
            closeRt.anchoredPosition = new Vector2(-18f, -10f);
            closeRt.sizeDelta = new Vector2(84f, 68f);
            var closeImg = closeGo.GetComponent<Image>();
            closeImg.color = new Color(1f, 1f, 1f, 0f);
            var closeBtn = closeGo.GetComponent<Button>();
            closeBtn.targetGraphic = closeImg;
            closeBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            closeBtn.onClick.AddListener(Close);

            // Create up to 6 official luminous item slots
            for (int i = 0; i < 6; i++)
            {
                var slot = BuildSlotView(officialPanelRt, i);
                slot.Root.SetActive(false);
                slotViews.Add(slot);
            }

            // Optional compact note for warehouse overflow or extra items
            var noteGo = new GameObject("OverflowNote", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            noteGo.transform.SetParent(officialPanelRt, false);
            var noteRt = (RectTransform)noteGo.transform;
            noteRt.anchorMin = noteRt.anchorMax = new Vector2(0.5f, 0.5f);
            noteRt.anchoredPosition = new Vector2(0f, -110f);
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
            okRt.anchorMin = okRt.anchorMax = new Vector2(0.5f, 0f);
            okRt.pivot = new Vector2(0.5f, 0.5f);
            okRt.anchoredPosition = new Vector2(0f, 76f);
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

        SlotView BuildSlotView(RectTransform parent, int index)
        {
            var go = new GameObject($"RewardSlot_{index}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(138f, 138f);

            var frameImg = go.GetComponent<Image>();
            frameImg.sprite = slotPurpleSprite ?? slotGoldSprite;
            frameImg.preserveAspect = true;
            frameImg.raycastTarget = true;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            iconGo.transform.SetParent(rt, false);
            var iconRt = (RectTransform)iconGo.transform;
            iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = new Vector2(0f, 4f);
            iconRt.sizeDelta = new Vector2(96f, 96f);
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            var amtGo = new GameObject("Amount", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            amtGo.transform.SetParent(rt, false);
            var amtRt = (RectTransform)amtGo.transform;
            amtRt.anchorMin = new Vector2(0f, 0f);
            amtRt.anchorMax = new Vector2(1f, 0f);
            amtRt.pivot = new Vector2(0.5f, 0f);
            amtRt.offsetMin = new Vector2(8f, 6f);
            amtRt.offsetMax = new Vector2(-10f, 42f);
            var amtLbl = amtGo.GetComponent<TextMeshProUGUI>();
            amtLbl.fontSize = 27f;
            amtLbl.color = Color.white;
            amtLbl.alignment = TextAlignmentOptions.BottomRight;
            amtLbl.enableWordWrapping = false;
            amtLbl.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(amtLbl, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.06f, 0.14f, 0.34f, 0.98f), outlineWidth: 0.20f, withShadow: true);

            var slot = new SlotView
            {
                Root = go,
                Rect = rt,
                FrameBg = frameImg,
                IconImg = iconImg,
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

            // Position cleanly to the bottom-right of the hovered icon (flips left if near right edge)
            Vector2 pos = slot.Rect.anchoredPosition + new Vector2(36f, -12f);
            if (pos.x + tooltipRt.sizeDelta.x > 365f)
                pos.x = slot.Rect.anchoredPosition.x - tooltipRt.sizeDelta.x - 16f;
            tooltipRt.anchoredPosition = pos;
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
            HideTooltip();

            int count = Mathf.Min(result.Granted.Count, slotViews.Count);
            bool anyWarehouseOverflow = false;
            float pitch = count <= 3 ? 174f : 148f;
            float cardSize = count <= 4 ? 138f : 122f;

            for (int i = 0; i < slotViews.Count; i++)
            {
                var sv = slotViews[i];
                if (i < count)
                {
                    var rec = result.Granted[i];
                    sv.Root.SetActive(true);
                    float x = (i - (count - 1) * 0.5f) * pitch;
                    sv.Rect.anchoredPosition = new Vector2(x, 12f);
                    sv.Rect.sizeDelta = new Vector2(cardSize, cardSize);
                    BindSlot(sv, rec);
                    if (rec.PetDestination == PetStorageZone.Warehouse)
                        anyWarehouseOverflow = true;
                }
                else
                {
                    sv.Root.SetActive(false);
                }
            }

            if (overflowNoteLbl != null)
            {
                string note = "";
                if (anyWarehouseOverflow) note = "部分新获得精灵因背包已满，已自动存入【精灵仓库】";
                else if (result.Granted.Count > count) note = $"另有 {result.Granted.Count - count} 项奖励已自动存入背包";
                overflowNoteLbl.text = note;
                overflowNoteLbl.gameObject.SetActive(!string.IsNullOrEmpty(note));
            }

            modalRoot.transform.SetAsLastSibling();
            modalRoot.SetActive(true);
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
                    if (string.Equals(src.AssetId, "diamond", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(src.AssetId, CurrencyIds.StarShard, StringComparison.OrdinalIgnoreCase))
                        return assetCache.LoadExternalSprite("ui/reward_modal/icon_diamond.png") ?? defaultCurrencySprite ?? defaultItemSprite;
                    return defaultCurrencySprite ?? defaultItemSprite;

                case RewardType.Item:
                    if (!string.IsNullOrEmpty(src.AssetId))
                    {
                        var sp = assetCache.LoadExternalSprite($"ui/itemshop/icons/{src.AssetId}.png")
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
                    return src.AssetId == CurrencyIds.Gold ? $"已拥有：{save.Gold}" : "";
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
            if (src.Type == RewardType.Currency && src.AssetId == CurrencyIds.Gold)
                return "奥奇世界的通用货币，可在道具店购买精灵球与养成道具。";

            if (src.Type == RewardType.Item)
            {
                return src.AssetId switch
                {
                    "ball_1" => "奥奇学院基础捕捉道具，可用于收服野生精灵。",
                    "ball_2" => "捕捉率更高的高级精灵球，适合收服稀有野生精灵。",
                    "ball_4" => "特制高阶精灵球，拥有极高的野生精灵捕捉成功率。",
                    "228" => "使用后可为精灵增加500点经验值，助力快速成长。",
                    "5" => "使用后可为精灵增加1000点经验值，适合前期升级。",
                    "7" => "蕴含丰沛能量的经验果，使用后增加5000点经验值。",
                    "327" => "珍贵人参经验果，使用后可增加10000点经验值。",
                    "223" => "神奇升级果，使用后可直接提升精灵1级。",
                    _ => "可在精灵背包或大世界冒险中使用的实用道具。"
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
            RewardType.Currency => src.AssetId == CurrencyIds.Gold ? "金币" : src.AssetId,
            RewardType.Formation => PetAssetCache.GetFormationName(src.AssetId),
            _ => src.AssetId
        };

        public void Close()
        {
            HideTooltip();
            if (modalRoot != null) modalRoot.SetActive(false);
            OnClosed?.Invoke();
        }
    }
}
