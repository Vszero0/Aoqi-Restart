using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Universal 1:1 official Reward Popup ("获得物品的面板").
    /// Automatically listens to GameFlowManager.OnRewardsGranted and renders Currency / Item / Pet / StarGod / Formation cards.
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

        public void Show(RewardGrantResult result, string customTitle = "恭喜获得以下奖励！")
        {
            if (modalRoot == null || result == null) return;
            EnsureBound();
            if (headerText != null) headerText.text = customTitle;

            bool anyWarehouseOverflow = false;
            int shown = 0;
            if (rewardCards != null)
            {
                for (int i = 0; i < rewardCards.Length; i++)
                {
                    var card = rewardCards[i];
                    if (card?.Root == null) continue;
                    if (i < result.Granted.Count)
                    {
                        var rec = result.Granted[i];
                        card.Root.SetActive(true);
                        BindCard(card, rec);
                        if (rec.PetDestination == PetStorageZone.Warehouse)
                            anyWarehouseOverflow = true;
                        shown++;
                    }
                    else
                    {
                        card.Root.SetActive(false);
                    }
                }
            }

            if (subtitleText != null)
            {
                string extra = result.Granted.Count > shown ? $"（另有 {result.Granted.Count - shown} 项奖励已入账）" : "";
                subtitleText.text = anyWarehouseOverflow
                    ? "部分新获得精灵因背包已满，已自动存入【精灵仓库】！" + extra
                    : "奖励已自动存入背包 / 存档。" + extra;
            }

            modalRoot.SetActive(true);
        }

        void BindCard(RewardCardRefs card, GrantedRewardRecord rec)
        {
            var src = rec.Source;
            string name = !string.IsNullOrWhiteSpace(src.DisplayName) ? src.DisplayName : DefaultName(src);
            string amt = src.Type == RewardType.Pet ? $"Lv.{src.Level}" : $"x{src.Amount}";
            string tag = "";
            Sprite icon = defaultItemSprite;

            switch (src.Type)
            {
                case RewardType.Currency:
                    icon = defaultCurrencySprite ?? defaultItemSprite;
                    tag = "货币";
                    break;
                case RewardType.Item:
                    icon = defaultItemSprite;
                    tag = "道具";
                    break;
                case RewardType.Pet:
                    if (int.TryParse(src.AssetId, out int uid))
                    {
                        icon = assetCache != null ? assetCache.GetAvatar(uid) : null;
                        if (string.IsNullOrWhiteSpace(src.DisplayName))
                        {
                            var tpl = PetAssetCache.GetTemplate(uid);
                            name = tpl != null ? tpl.Name : ClassicStarterIds.GetDisplayName(uid);
                        }
                    }
                    if (rec.IsNewCollection && rec.PetDestination == PetStorageZone.Warehouse)
                        tag = "新图鉴·入库";
                    else if (rec.IsNewCollection)
                        tag = "新图鉴!";
                    else if (rec.PetDestination == PetStorageZone.Warehouse)
                        tag = "已入仓库";
                    else
                        tag = "已入背包";
                    break;
                case RewardType.StarGod:
                    tag = "星神";
                    break;
                case RewardType.Formation:
                    name = PetAssetCache.GetFormationName(src.AssetId);
                    tag = "新阵型";
                    break;
            }

            if (card.IconImage != null)
            {
                card.IconImage.sprite = icon;
                card.IconImage.enabled = icon != null;
            }
            if (card.NameText != null) card.NameText.text = name;
            if (card.AmountText != null) card.AmountText.text = amt;
            if (card.TagText != null) card.TagText.text = tag;
        }

        static string DefaultName(RewardEntry src) => src.Type switch
        {
            RewardType.Currency => src.AssetId == CurrencyIds.Gold ? "金币" : src.AssetId,
            RewardType.Formation => PetAssetCache.GetFormationName(src.AssetId),
            _ => src.AssetId
        };

        public void Close()
        {
            if (modalRoot != null) modalRoot.SetActive(false);
            OnClosed?.Invoke();
        }
    }
}
