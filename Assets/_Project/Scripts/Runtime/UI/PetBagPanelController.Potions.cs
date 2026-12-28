using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Aoqi.Data;

namespace Aoqi.Runtime.UI
{
    public sealed partial class PetBagPanelController
    {
        static readonly int[] PotionIds = { 451, 329, 737 };
        int potionIndex;
        TMP_Text potionHeader, potionTarget, potionTip;
        Image currentBadge, targetBadge;
        readonly TMP_Text[] potionCounts = new TMP_Text[3];
        readonly Button[] potionButtons = new Button[3];

        // 512 is the legacy variant of the same tier-three potion.
        long PotionCount(int id) => (long)Save.GetItemCount(id.ToString()) + (id == 451 ? Save.GetItemCount("512") : 0);
        int PotionKey(int id) => id == 451 && Save.GetItemCount("451") == 0 ? 512 : id;

        void BuildPotionPanel()
        {
            var root = modal.Root.transform;
            foreach (Transform child in root)
                if (child.name != "Frame" && child != modal.Close.transform && child != modal.Feedback.transform)
                    child.gameObject.SetActive(false);
            var body = PotentialRect(root, "PotionPanel", 401, 166, 1138, 813);
            var field = PotentialBox(body, "Field", 87, 221, 964, 451, new Color32(102,169,231,255));
            field.gameObject.AddComponent<RectMask2D>();
            var magic = PotentialBox(field.transform, "Seal", 187, -69, 590, 590, Color.white);
            magic.sprite = CultIcon("magic");
            magic.preserveAspect = true;
            magic.enabled = magic.sprite != null;

            var navy = new Color32(49,81,141,255);
            var slot = CultIcon("potion_slot");
            var strip = PotentialBox(body, "Tier", 205, 103, 728, 72, navy);
            strip.sprite = CultIcon("tier_strip");
            potionHeader = PotentialText(body, "", 244, 105, 243, 66, 28, Color.white);
            currentBadge = PotentialBox(body, "Current", 490, 111, 56, 56, Color.white);
            currentBadge.preserveAspect = true;
            PotentialBox(body, "Arrow", 557, 119, 80, 40, Sun).sprite = CultIcon("tier_arrow");
            potionTarget = PotentialText(body, "", 650, 105, 159, 66, 28, Color.white);
            targetBadge = PotentialBox(body, "Target", 812, 111, 56, 56, Color.white);
            targetBadge.preserveAspect = true;
            for (int i = 0; i < PotionIds.Length; i++)
            {
                int index = i, x = 166 + 218*i;
                var well = PotentialBox(body, "Potion", x, 241, 158, 158, slot == null ? DeepSea : Color.white);
                well.sprite = slot;
                well.raycastTarget = true;
                var icon = PotentialBox(well.transform, "Bottle", 24, 22, 110, 110, Color.white);
                icon.preserveAspect = true;
                icon.sprite = GetItemIcon(PotionIds[i]);
                potionCounts[i] = PotentialText(well.transform, "", 69, 101, 73, 40, 24, Color.white);
                void Preview() { potionIndex = index; RenderModal(); }
                var preview = well.gameObject.AddComponent<Button>();
                preview.targetGraphic = well;
                preview.onClick.AddListener(Preview);
                well.gameObject.AddComponent<SkillHoverTrigger>().Enter = Preview;
                var choose = potionButtons[i] = PotentialButton(body, "选择", x+30, 404, 98, 46, () =>
                {
                    Preview();
                    UseItem(Config.Items[PotionIds[index]]);
                });
                choose.image.sprite = CultIcon("yellow") ?? choose.image.sprite;
                choose.gameObject.AddComponent<SkillHoverTrigger>().Enter = Preview;
            }
            var tip = PotentialBox(body, "Description", 0, 463, 389, 163, new Color32(13,49,95,214));
            potionTip = PotentialText(tip.transform, "", 15, 6, 359, 151, 25, Sun);
            potionTip.alignment = TextAlignmentOptions.MidlineLeft;
            modal.Feedback.rectTransform.anchoredPosition = new Vector2(170, -858);
            modal.Feedback.color = DeepSea;
        }

        void RenderModal()
        {
            if (potionHeader == null) BuildPotionPanel();
            int tier = SnapshotV1(selected).Tier;
            var item = Config.Items[PotionIds[potionIndex]];
            potionHeader.text = "天赋    " + PetStatCalculator.TierName(tier);
            potionTarget.text = PetStatCalculator.TierName(item.Value);
            currentBadge.sprite = ui.DevGiftIcons[Math.Max(0, tier-1)];
            targetBadge.sprite = ui.DevGiftIcons[item.Value-1];
            for (int i = 0; i < PotionIds.Length; i++)
            {
                long count = PotionCount(PotionIds[i]);
                potionCounts[i].text = $"x{count}";
                potionButtons[i].interactable = count > 0 && Config.Items[PotionIds[i]].Value > tier
                    && selected.PendingTalentCandidate == null;
            }
            potionTip.transform.parent.GetComponent<RectTransform>().anchoredPosition =
                new Vector2(196 + 218*potionIndex, -463);
            string hint = selected.PendingTalentCandidate != null ? "请先处理待选天赋" :
                tier >= item.Value ? "当前天赋已达此档或更高" : $"可将天赋提升至{potionTarget.text}";
            potionTip.text = $"<color=#FFFFFF>{item.Name}</color>\n已拥有   {PotionCount(item.Id)}\n{hint}";
        }
    }
}
