using System;
using System.Collections.Generic;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.Quest
{
    internal sealed class QuestRewardHoverTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        Action onEnter, onExit;

        public void Bind(Action enter, Action exit)
        {
            onEnter = enter;
            onExit = exit;
        }

        public void OnPointerEnter(PointerEventData eventData) => onEnter?.Invoke();
        public void OnPointerExit(PointerEventData eventData) => onExit?.Invoke();
    }

    internal sealed class QuestRewardPopupView
    {
        readonly QuestAssetStore store;
        readonly RectTransform root;
        readonly RectTransform bannerRoot;
        readonly Image bannerImage;
        readonly RectTransform modalRoot;
        readonly RectTransform tooltipRoot;
        readonly Text tooltipTitle, tooltipOwned, tooltipDesc;

        QuestAssetEntry[] finishFrames;
        float finishElapsed;
        bool playingFinish;
        Action pendingAfterFinish;
        Action onClosed;

        public bool IsOpen => root.gameObject.activeSelf;

        public QuestRewardPopupView(Transform stageParent, QuestAssetStore store)
        {
            this.store = store;
            finishFrames = store.MovieFrames("taskfinish");

            root = QuestAssetStore.Node(stageParent, "OfficialRewardRoot", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            store.PlaceDimmer(root, "RewardDimmer", new Color(0, 0, 0, 0.56f), true);

            // Animated official 「完成任务」 banner (task/taskfinish.swf)
            bannerRoot = QuestAssetStore.Node(root, "TaskFinishBanner", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            var brt = QuestAssetStore.Node(bannerRoot, "FinishSprite", 727, 414, 458, 170);
            bannerImage = brt.gameObject.AddComponent<Image>();
            bannerImage.raycastTarget = false;
            bannerRoot.gameObject.SetActive(false);

            // Official UnifiedSummaryGetPanel container
            modalRoot = QuestAssetStore.Node(root, "RewardModalHost", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);

            // Official 9-sliced Hover Tooltip (QuestReward/tooltip.png)
            tooltipRoot = QuestAssetStore.Node(root, "OfficialHoverTooltip", 952, 510, 326, 134);
            var tipBacking = QuestAssetStore.Node(tooltipRoot, "TooltipContrastBacking", 4, 4, 318, 126).gameObject.AddComponent<Image>();
            tipBacking.color = new Color32(8, 22, 42, 232);
            tipBacking.raycastTarget = false;
            var tipFrame = store.PlaceSpriteAt(tooltipRoot, "tooltip", 0, 0, 326, 134, false, false);
            if (tipFrame != null) tipFrame.type = Image.Type.Sliced;

            tooltipTitle = store.Label(tooltipRoot, "", 16, 10, 294, 32, 22, QuestAssetStore.Hex(0xffde85), TextAnchor.MiddleLeft, true);
            tooltipOwned = store.Label(tooltipRoot, "", 16, 46, 294, 30, 21, QuestAssetStore.Hex(0xffe966), TextAnchor.MiddleLeft, false);
            tooltipDesc = store.Label(tooltipRoot, "", 16, 80, 294, 46, 20, Color.white, TextAnchor.UpperLeft, false);
            tooltipRoot.gameObject.SetActive(false);

            root.gameObject.SetActive(false);
        }

        public void ShowWithTaskFinish(IReadOnlyList<OfficialRewardItem> rewards, PlayerSaveProfile save, Action closed)
        {
            onClosed = closed;
            ClearModal();
            tooltipRoot.gameObject.SetActive(false);
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);

            if (finishFrames.Length > 0)
            {
                playingFinish = true;
                finishElapsed = 0f;
                bannerRoot.gameObject.SetActive(true);
                pendingAfterFinish = () => BuildModal(rewards, save);
                UpdateFinishFrame(0);
            }
            else
            {
                BuildModal(rewards, save);
            }
        }

        public void ShowImmediate(IReadOnlyList<OfficialRewardItem> rewards, PlayerSaveProfile save, Action closed)
        {
            onClosed = closed;
            playingFinish = false;
            bannerRoot.gameObject.SetActive(false);
            tooltipRoot.gameObject.SetActive(false);
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            BuildModal(rewards, save);
        }

        public void Tick(float deltaTime)
        {
            if (!playingFinish) return;
            finishElapsed += deltaTime;
            int idx = Mathf.FloorToInt(finishElapsed * 14f);
            if (idx < finishFrames.Length)
            {
                UpdateFinishFrame(idx);
                return;
            }
            if (finishElapsed < 1.05f) return;

            playingFinish = false;
            bannerRoot.gameObject.SetActive(false);
            var next = pendingAfterFinish;
            pendingAfterFinish = null;
            next?.Invoke();
        }

        void UpdateFinishFrame(int index)
        {
            var e = finishFrames[index];
            bannerImage.sprite = store.GetSprite(e.Key);
            var rt = bannerImage.rectTransform;
            rt.anchoredPosition = new Vector2(e.X, -e.Y);
            rt.sizeDelta = new Vector2(e.W, e.H);
        }

        void ClearModal()
        {
            for (int i = modalRoot.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(modalRoot.GetChild(i).gameObject);
        }

        void BuildModal(IReadOnlyList<OfficialRewardItem> rewards, PlayerSaveProfile save)
        {
            ClearModal();
            int count = Math.Max(1, Math.Min(rewards.Count, 10));
            int variant = count <= 5 ? count : 6;
            string panelKey = store.Has("unifiedsummarygetpanel" + variant) ? "unifiedsummarygetpanel" + variant : "summarygetpanel" + variant;
            var bgImg = store.PlaceSprite(modalRoot, panelKey, raycast: true);
            float panelRight = bgImg != null ? store.Entry(panelKey).X + store.Entry(panelKey).W : 1338f;

            // Top-right close X hitbox over official panel close corner
            if (bgImg != null)
            {
                var pe = store.Entry(panelKey);
                store.PlaceHitbox(modalRoot, "ModalCloseHit", pe.X + pe.W - 88, pe.Y + 6, 78, 62, Close);
            }

            string okKey = store.Has("unifiedsummarygetpanelOk") ? "unifiedsummarygetpanelOk" : "summarygetpanelOk";
            var okImg = store.PlaceSprite(modalRoot, okKey, raycast: true);
            if (okImg != null)
            {
                if (variant == 6) okImg.rectTransform.anchoredPosition = new Vector2(store.Entry(okKey).X, -764f);
                store.BindClick(okImg, Close);
            }

            var slotLayout = store.Layout.Slots[Math.Min(variant - 1, store.Layout.Slots.Count - 1)];
            for (int i = 0; i < Math.Min(count, slotLayout.Count); i++)
            {
                var item = rewards[i];
                var slot = slotLayout[i];
                var slotRt = QuestAssetStore.Node(modalRoot, "RewardSlot_" + i, slot.X - 70, slot.Y - 70, 140, 140);

                string qKey = "quality" + Math.Max(1, Math.Min(8, item.Quality));
                var frame = store.PlaceSpriteAt(slotRt, store.Has(qKey) ? qKey : "summarygetpanelSlot", 0, 0, 140, 140, true, true);

                // Fit reward icon cleanly inside 94x94 inner recessed area (Visual QA Defect #5 fix!)
                string iconKey = store.Has(item.Icon) ? item.Icon : "coin";
                store.PlaceSpriteAt(slotRt, iconKey, 23, 23, 94, 94, true, false);

                // Crisp outlined quantity text inset inside bottom-right of slot
                store.Label(slotRt, "×" + Math.Max(1, item.Amount), 16, 86, 108, 40, 25, Color.white,
                    TextAnchor.LowerRight, true, QuestAssetStore.Hex(0x2a1806));

                if (frame != null)
                {
                    var captured = item;
                    var capturedSlot = slot;
                    var trigger = frame.gameObject.AddComponent<QuestRewardHoverTrigger>();
                    trigger.Bind(
                        () => ShowTooltip(captured, save, capturedSlot.X, capturedSlot.Y, panelRight),
                        HideTooltip);
                }
            }
            tooltipRoot.SetAsLastSibling();
        }

        void ShowTooltip(OfficialRewardItem item, PlayerSaveProfile save, float slotX, float slotY, float panelRight)
        {
            bool isGold = item.Icon == "coin";
            string assetKey = isGold ? CurrencyIds.Gold : (string.IsNullOrEmpty(item.Icon) ? item.Name : item.Icon);
            long owned = save != null ? QuestService.GetOwnedCount(save, assetKey, isGold) : 0;

            tooltipTitle.text = item.Name;
            tooltipOwned.text = $"已拥有：{owned}";
            tooltipDesc.text = string.IsNullOrEmpty(item.Description) ? "剧情探索奖励物品" : item.Description;

            // Clamp tooltip cleanly inside official modal right edge (Visual QA Defect #5 fix!)
            float x = Mathf.Min(slotX + 12f, panelRight - 344f);
            float y = Mathf.Clamp(slotY + 8f, 280f, 620f);
            tooltipRoot.anchoredPosition = new Vector2(x, -y);
            tooltipRoot.SetAsLastSibling();
            tooltipRoot.gameObject.SetActive(true);
        }

        void HideTooltip() => tooltipRoot.gameObject.SetActive(false);

        public void Close()
        {
            playingFinish = false;
            bannerRoot.gameObject.SetActive(false);
            tooltipRoot.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
            var cb = onClosed;
            onClosed = null;
            cb?.Invoke();
        }
    }
}
