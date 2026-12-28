using System;
using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Economy = Aoqi.Data.CultivationEconomyV1;

namespace Aoqi.Runtime.UI
{
    public sealed partial class PetBagPanelController
    {
        // Coordinates are local to the original 742 x 532 dev_proficient plate.
        sealed class PotentialView
        {
            public Image Icon, Fruit, Meter;
            public TMP_Text Title, Power, Current, Next, Cost, Odds;
            public Button Upgrade, Change, Method;
            public Button[] Pool = new Button[4];
        }

        PotentialView potential;
        Economy potentialPrices;
        GameObject potentialPicker;
        OwnedPetInstance potentialOwner;
        bool stablePotential;
        static readonly Color32 DeepSea = new(10, 42, 97, 255);
        static readonly Color32 IceBlue = new(158, 240, 255, 255);
        static readonly Color32 Sun = new(255, 229, 105, 255);

        Sprite PotentialIcon(int id) => CultIcon($"potential_{id}") ?? ui.Element.sprite;

        static RectTransform PotentialRect(Transform parent, string key, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(key, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        static Image PotentialBox(Transform parent, string key, float x, float y, float w, float h, Color tint)
        {
            var image = PotentialRect(parent, key, x, y, w, h).gameObject.AddComponent<Image>();
            image.color = tint;
            image.raycastTarget = false;
            return image;
        }

        TMP_Text PotentialText(Transform parent, string text, float x, float y, float w, float h, int size, Color tint)
        {
            var label = PotentialRect(parent, "Label", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = ui.DevGiftPowerText.font;
            label.alignment = TextAlignmentOptions.Center;
            label.color = tint;
            label.raycastTarget = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 18;
            label.fontSizeMax = size;
            label.text = text;
            return label;
        }

        Button PotentialButton(Transform parent, string text, float x, float y, float w, float h, Action click)
        {
            var face = PotentialBox(parent, text, x, y, w, h, Color.white);
            face.sprite = Dev.Feed.image.sprite;
            var button = face.gameObject.AddComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.targetGraphic = face;
            face.raycastTarget = true;
            PotentialText(face.transform, text, 8, 0, w - 16, h - 6, 25, DeepSea);
            button.onClick.AddListener(() => click());
            return button;
        }

        void BuildPotential()
        {
            var root = ui.DevPanels[3].transform;
            var placeholder = root.Find("潜能培养");
            if (placeholder != null) placeholder.gameObject.SetActive(false);
            var panel = PotentialRect(root, "PotentialV1", 1066, 154, 742, 532);
            var v = potential = new PotentialView();
            potentialPrices = new Economy(Catalog);
            var help = PotentialBox(panel, "Help", 8, 6, 305, 46, Color.clear);
            help.raycastTarget = true;
            BindDetail(help, a => ShowDetailTooltip(a, "天生潜能",
                $"激发后生效，战力随精灵等级提高。\nLv.1 至 Lv.8 升级成功时有 {Economy.CriticalPercent}% 概率连升两级。\n升级失败仍消耗材料。"));
            var bar = PotentialBox(panel, "Power", 486, 13, 228, 30, DeepSea);
            v.Meter = PotentialBox(bar.transform, "Fill", 1, 1, 226, 28, Color.white);
            v.Meter.sprite = ui.DevGiftBarFill.sprite;
            v.Meter.type = Image.Type.Filled;
            v.Meter.fillMethod = Image.FillMethod.Horizontal;
            v.Power = PotentialText(panel, "", 486, 8, 228, 39, 22, Color.white);

            PotentialBox(panel, "Binding", 22, 71, 698, 179, DeepSea);
            v.Icon = PotentialBox(panel, "Icon", 36, 94, 132, 132, Color.white);
            v.Icon.preserveAspect = true;
            v.Title = PotentialText(panel, "", 175, 75, 531, 44, 30, Sun);
            v.Current = PotentialText(panel, "", 175, 118, 531, 60, 24, Color.white);
            v.Next = PotentialText(panel, "", 175, 181, 531, 60, 24, IceBlue);

            PotentialBox(panel, "Candidates", 22, 250, 698, 68, new Color32(30, 86, 152, 255));
            PotentialText(panel, "候选潜能", 26, 254, 125, 55, 24, IceBlue);
            for (int i = 0; i < v.Pool.Length; i++)
            {
                int index = i;
                var slot = v.Pool[i] = PotentialButton(panel, "候选", 155 + i * 140, 260, 136, 51, () => OpenPotentialPicker(index));
                BindDetail(slot, a =>
                {
                    int id = Catalog.Pets[selected.UnitId].SuitPotentials[index];
                    int lv = Math.Max(1, selected.PotentialLevel);
                    ShowDetailTooltip(a, $"{Catalog.PotentialName(id)}  Lv.{lv}", Catalog.PotentialEffect(id, lv));
                });
            }
            PotentialBox(panel, "Training", 22, 318, 698, 190, DeepSea);
            v.Fruit = PotentialBox(panel, "Fruit", 40, 325, 55, 55, Color.white);
            v.Fruit.preserveAspect = true;
            v.Cost = PotentialText(panel, "", 98, 324, 605, 52, 25, Color.white);
            v.Odds = PotentialText(panel, "", 31, 377, 680, 42, 23, IceBlue);
            v.Change = PotentialButton(panel, "改潜能药", 39, 432, 195, 65, () => OpenPotentialPicker(-1));
            v.Method = PotentialButton(panel, "普通升级", 256, 432, 217, 65, () =>
            {
                stablePotential = !stablePotential;
                RenderPotential();
            });
            v.Upgrade = PotentialButton(panel, "升级", 496, 432, 205, 65, UpgradeBoundPotential);
        }

        void RenderPotential()
        {
            if (potential == null) BuildPotential();
            var v = potential;
            var p = selected;
            if (potentialOwner != p) stablePotential = false;
            potentialOwner = p;
            var snapshot = SnapshotV1(p);
            int id = p.BoundPotentialId, lv = p.PotentialLevel;
            bool suspended = p.PotentialSuspended;
            var pool = Catalog.Pets[p.UnitId].SuitPotentials;
            v.Power.text = $"战力  {snapshot.PotentialPower} / 400";
            v.Meter.fillAmount = snapshot.PotentialPower / 400f;
            v.Icon.sprite = PotentialIcon(id);
            v.Icon.enabled = v.Icon.sprite != null;
            v.Title.text = $"{Catalog.PotentialName(id)}    Lv.{lv}  " + (suspended ? "已挂起" : lv == 0 ? "未激发" : "");
            v.Current.text = suspended ? "进化后暂不生效，重选可继承等级" :
                lv == 0 ? "激发后可在战斗中生效" : "当前  " + Catalog.PotentialEffect(id, lv);
            v.Next.text = suspended ? "请从下方候选中免费重选" :
                lv < 10 ? "下一级  " + Catalog.PotentialEffect(id, lv + 1) : "已达最高等级";
            for (int i = 0; i < v.Pool.Length; i++)
            {
                var slot = v.Pool[i];
                slot.gameObject.SetActive(i < pool.Length);
                if (i >= pool.Length) continue;
                slot.GetComponentInChildren<TMP_Text>().text = Catalog.PotentialName(pool[i]);
                slot.image.color = pool[i] == id ? Color.white : new Color32(171, 237, 255, 255);
                slot.interactable = pool[i] != id && (suspended || pool.Length > 1);
            }
            v.Change.interactable = suspended || pool.Length > 1;
            v.Change.GetComponentInChildren<TMP_Text>().text = suspended ? "免费重选" :
                pool.Length == 1 ? "仅一种潜能" : $"改潜能药 ×{Save.GetItemCount(Economy.Pill)}";
            var price = lv < 10 && !suspended ? potentialPrices.Upgrade[lv] : null;
            bool canSwitch = price?.StableFruit != null;
            stablePotential &= canSwitch;
            v.Method.gameObject.SetActive(canSwitch);
            v.Upgrade.gameObject.SetActive(price != null);
            v.Fruit.enabled = false;
            if (price == null)
            {
                v.Cost.text = suspended ? "保留等级，重选无需改潜能药" : "潜能已满级";
                v.Odds.text = "";
                return;
            }
            string key = stablePotential ? Economy.StableFruit : Economy.Fruit;
            int count = stablePotential ? price.StableFruit.Value : price.Fruit;
            int have = Save.GetItemCount(key);
            v.Fruit.sprite = CultIcon("item_" + key) ?? CultIcon("item_" + Economy.Fruit);
            v.Fruit.enabled = v.Fruit.sprite != null;
            v.Fruit.raycastTarget = true;
            BindDetail(v.Fruit, a => ShowDetailTooltip(a, stablePotential ? "稳定潜能果" : "潜能果",
                (stablePotential ? "潜能升级失败时不会降级。" : Economy.FruitDescription) +
                $"\n本次消耗 {count} 个和 {price.Gold} 金币。"));
            v.Cost.text = $"{(stablePotential ? "稳定" : "")}潜能果  {have}/{count}     金币  {Save.Gold}/{price.Gold}";
            v.Odds.text = $"成功率 {price.DisplaySuccessBp / 100f:0.##}%    " +
                (stablePotential ? "稳定升级失败不降级" : canSwitch ? $"普通升级失败后有 {Economy.DropPercent}% 概率降级" : lv == 0 ? "首次激发" : "失败不降级");
            v.Method.GetComponentInChildren<TMP_Text>(true).text = stablePotential ? "切换普通升级" : "切换稳定升级";
            v.Upgrade.GetComponentInChildren<TMP_Text>().text = lv == 0 ? "激发潜能" : stablePotential ? "稳定升级" : "普通升级";
        }

        void UpgradeBoundPotential()
        {
            var result = V1.UpgradePotential(selected, stablePotential);
            string outcome = result.Outcome switch
            {
                PotentialOutcome.Critical => "暴击连升两级！",
                PotentialOutcome.Unchanged => "升级失败，等级不变",
                PotentialOutcome.Downgrade => "升级失败，降低一级",
                _ => result.Before == 0 ? "激发成功" : "升级成功"
            };
            Finish(result.Outcome != PotentialOutcome.Rejected, $"{outcome}  Lv.{result.Before} → Lv.{result.After}", "潜能果或金币不足，无法升级。");
        }

        bool ClosePotentialPicker()
        {
            if (potentialPicker == null) return false;
            potentialPicker.SetActive(false);
            Destroy(potentialPicker);
            potentialPicker = null;
            HideTip();
            return true;
        }

        void OpenPotentialPicker(int initial)
        {
            var pet = selected;
            bool free = pet.PotentialSuspended;
            var pool = Catalog.Pets[pet.UnitId].SuitPotentials;
            if (!free && pool.Length < 2) return;
            PrepareModal();
            var shade = PotentialBox(ui.Tip.parent, "PotentialPicker", 0, 0, 1920, 1120, new Color32(1, 11, 52, 168));
            shade.raycastTarget = true;
            potentialPicker = shade.gameObject;
            var frame = PotentialBox(shade.transform, "Frame", 498, 308, 924, 504, IceBlue);
            var panel = PotentialBox(frame.transform, "Choices", 4, 4, 916, 496, DeepSea).transform;
            int pills = Save.GetItemCount(Economy.Pill);
            string title = free ? "免费重选" : $"改潜能药   拥有 {pills} 个";
            PotentialText(panel, $"{title}      保留 Lv.{pet.PotentialLevel}", 70, 12, 776, 54, 32, Sun);
            PotentialButton(panel, "×", 841, 12, 60, 54, () => ClosePotentialPicker());

            int target = 0;
            var summary = PotentialText(panel, "", 22, 277, 872, 108, 26, Color.white);
            var confirm = PotentialButton(panel, free ? "免费重选" : pills > 0 ? "消耗 1 个并更换" : "改潜能药不足",
                303, 401, 310, 70, () =>
                {
                    ClosePotentialPicker();
                    bool success = selected == pet && (free ? V1.ReselectSuspended(pet, target) : V1.ChangePotential(pet, target));
                    Finish(success, $"已更换为{Catalog.PotentialName(target)}，保留 Lv.{pet.PotentialLevel}", "更换失败，请检查潜能和道具数量。");
                });
            var buttons = new Button[pool.Length];
            void Preview(int id)
            {
                target = id;
                for (int i = 0; i < buttons.Length; i++)
                    buttons[i].image.color = pool[i] == id ? Color.white : new Color32(145, 214, 255, 255);
                int rank = Math.Max(1, pet.PotentialLevel);
                summary.text = $"{Catalog.PotentialName(id)}   Lv.{rank}" + (pet.PotentialLevel == 0 ? "（激发后）" : "") +
                    "\n" + Catalog.PotentialEffect(id, rank);
                confirm.interactable = id != pet.BoundPotentialId && (free || pills > 0);
            }
            for (int i = 0; i < pool.Length; i++)
            {
                int id = pool[i];
                int x = 458 - pool.Length * 108 + 216 * i;
                var mark = PotentialBox(panel, "Potential", x + 48, 79, 120, 120, Color.white);
                mark.sprite = PotentialIcon(id);
                mark.enabled = mark.sprite != null;
                mark.preserveAspect = true;
                string label = Catalog.PotentialName(id) + (id == pet.BoundPotentialId ? " (当前)" : "");
                buttons[i] = PotentialButton(panel, label, x + 10, 209, 196, 58, () => Preview(id));
            }
            Preview(initial >= 0 ? pool[initial] : Array.Find(pool, id => id != pet.BoundPotentialId));
        }
    }
}
