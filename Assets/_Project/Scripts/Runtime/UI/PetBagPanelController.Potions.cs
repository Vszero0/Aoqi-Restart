using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Aoqi.Data;

namespace Aoqi.Runtime.UI
{
    public sealed partial class PetBagPanelController
    {
        static readonly int[] PotionIds = { 451, 329, 737 };
        int selectedPotionId;
        TMP_Text potionHeader, potionTarget, potionEmpty;
        Image currentBadge, targetBadge, potionArrow;
        Button potionConfirmBtn;
        readonly GameObject[] potionSlots = new GameObject[3];
        readonly Image[] potionWells = new Image[3];
        readonly Image[] potionIcons = new Image[3];
        readonly TMP_Text[] potionCounts = new TMP_Text[3];
        readonly Button[] potionSelectButtons = new Button[3];
        readonly int[] visiblePotionIds = new int[3];

        // 512 is the legacy variant of the same tier-three potion.
        long PotionCount(int id) => (long)Save.GetItemCount(id.ToString()) + (id == 451 ? Save.GetItemCount("512") : 0);
        int PotionKey(int id) => id == 451 && Save.GetItemCount("451") == 0 ? 512 : id;

        void SelectDefaultPotion()
        {
            var owned = PotionIds.Where(id => PotionCount(id) > 0).ToArray();
            if (owned.Length == 0) { selectedPotionId = 0; return; }
            int tier = SnapshotV1(selected).Tier;
            int upgrade = owned.FirstOrDefault(id => Config.Items[id].Value > tier);
            selectedPotionId = upgrade > 0 ? upgrade : owned[0];
        }

        void BuildPotionPanel()
        {
            var root = modal.Root.transform;
            foreach (Transform child in root)
                if (child.name != "Frame" && child != modal.Close.transform && child != modal.Feedback.transform)
                    child.gameObject.SetActive(false);
            var body = PotentialRect(root, "PotionPanel", 401, 166, 1138, 813);
            var field = PotentialBox(body, "Field", 87, 221, 964, 451, new Color32(102, 169, 231, 255));
            field.gameObject.AddComponent<RectMask2D>();
            var magic = PotentialBox(field.transform, "Seal", 187, -69, 590, 590, Color.white);
            magic.sprite = CultIcon("magic");
            magic.preserveAspect = true;
            magic.enabled = magic.sprite != null;

            var navy = new Color32(49, 81, 141, 255);
            var slot = CultIcon("potion_slot");
            var strip = PotentialBox(body, "Tier", 205, 103, 728, 72, navy);
            strip.sprite = CultIcon("tier_strip");
            potionHeader = PotentialText(body, "", 244, 105, 243, 66, 28, Color.white);
            currentBadge = PotentialBox(body, "Current", 490, 111, 56, 56, Color.white);
            currentBadge.preserveAspect = true;
            potionArrow = PotentialBox(body, "Arrow", 557, 119, 80, 40, Sun);
            potionArrow.sprite = CultIcon("tier_arrow");
            potionTarget = PotentialText(body, "", 650, 105, 159, 66, 28, Color.white);
            targetBadge = PotentialBox(body, "Target", 812, 111, 56, 56, Color.white);
            targetBadge.preserveAspect = true;

            potionEmpty = PotentialText(body, "暂无可用天赋药水", 187, 390, 764, 70, 30, Color.white);

            for (int i = 0; i < PotionIds.Length; i++)
            {
                int index = i, x = 166 + 218 * i;
                var group = PotentialRect(body, $"PotionSlot{i}", x, 241, 158, 220);
                potionSlots[i] = group.gameObject;
                var well = potionWells[i] = PotentialBox(group, "Well", 0, 0, 158, 158, slot == null ? DeepSea : Color.white);
                well.sprite = slot;
                well.raycastTarget = true;
                var icon = potionIcons[i] = PotentialBox(well.transform, "Bottle", 24, 22, 110, 110, Color.white);
                icon.preserveAspect = true;
                potionCounts[i] = PotentialText(well.transform, "", 69, 101, 73, 40, 24, Color.white);

                void SelectSlot()
                {
                    if (visiblePotionIds[index] <= 0) return;
                    selectedPotionId = visiblePotionIds[index];
                    RenderModal();
                }

                var wellBtn = well.gameObject.AddComponent<Button>();
                wellBtn.targetGraphic = well;
                wellBtn.onClick.AddListener(SelectSlot);
                BindDetail(well, anchor =>
                {
                    int id = visiblePotionIds[index];
                    if (id > 0 && Config.Items.TryGetValue(id, out var def))
                        ItemDetail(anchor, def);
                });

                var choose = potionSelectButtons[i] = PotentialButton(group, "选择", 30, 163, 98, 46, SelectSlot);
                choose.image.sprite = CultIcon("yellow") ?? choose.image.sprite;
                BindDetail(choose, anchor =>
                {
                    int id = visiblePotionIds[index];
                    if (id > 0 && Config.Items.TryGetValue(id, out var def))
                        ItemDetail(anchor, def);
                });
            }

            // Use the clean textless official yellow button sprite so "确定使用" never overlaps baked text.
            var confirmRt = PotentialRect(body, "ConfirmPotionBtn", 459, 696, 220, 68);
            var confirmImg = confirmRt.gameObject.AddComponent<Image>();
            confirmImg.sprite = CultIcon("yellow") ?? Dev.Feed.image.sprite;
            confirmImg.preserveAspect = false;
            confirmImg.raycastTarget = true;
            potionConfirmBtn = confirmRt.gameObject.AddComponent<Button>();
            potionConfirmBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            potionConfirmBtn.targetGraphic = confirmImg;
            ApplyUnifiedDisabledStyle(potionConfirmBtn);
            PotentialText(confirmRt, "确定使用", 0, 0, 220, 68, 28, DeepSea);
            potionConfirmBtn.onClick.AddListener(() =>
            {
                if (selectedPotionId > 0 && Config.Items.TryGetValue(selectedPotionId, out var def))
                    UseItem(def);
            });

            modal.Feedback.rectTransform.anchoredPosition = new Vector2(170, -858);
            modal.Feedback.color = DeepSea;
        }

        void RenderModal()
        {
            if (potionHeader == null) BuildPotionPanel();
            int tier = SnapshotV1(selected).Tier;
            var owned = PotionIds.Where(id => PotionCount(id) > 0).ToArray();
            if (owned.Length == 0) selectedPotionId = 0;
            else if (!owned.Contains(selectedPotionId)) SelectDefaultPotion();

            potionHeader.text = "天赋    " + PetStatCalculator.TierName(tier);
            currentBadge.sprite = ui.DevGiftIcons[Math.Max(0, tier - 1)];
            bool hasSelection = selectedPotionId > 0 && Config.Items.TryGetValue(selectedPotionId, out _);
            potionArrow.enabled = hasSelection;
            potionTarget.gameObject.SetActive(hasSelection);
            targetBadge.enabled = hasSelection;
            potionEmpty.gameObject.SetActive(owned.Length == 0);

            if (hasSelection)
            {
                var target = Config.Items[selectedPotionId];
                potionTarget.text = PetStatCalculator.TierName(target.Value);
                targetBadge.sprite = ui.DevGiftIcons[target.Value - 1];
            }

            for (int i = 0; i < PotionIds.Length; i++)
            {
                bool show = i < owned.Length;
                potionSlots[i].SetActive(show);
                visiblePotionIds[i] = show ? owned[i] : 0;
                if (!show) continue;
                int id = owned[i];
                bool isSelected = id == selectedPotionId;
                potionIcons[i].sprite = GetItemIcon(id);
                potionCounts[i].text = $"x{PotionCount(id)}";
                potionWells[i].color = isSelected ? new Color32(255, 240, 170, 255) : Color.white;
                var label = potionSelectButtons[i].GetComponentInChildren<TMP_Text>();
                if (label != null) label.text = isSelected ? "已选" : "选择";
            }

            bool canUse = hasSelection
                && PotionCount(selectedPotionId) > 0
                && Config.Items[selectedPotionId].Value > tier
                && selected.PendingTalentCandidate == null;
            potionConfirmBtn.interactable = canUse;
        }
    }
}
