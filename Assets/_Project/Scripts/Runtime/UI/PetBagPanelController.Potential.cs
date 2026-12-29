using System;
using System.Linq;
using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Economy = Aoqi.Data.CultivationEconomyV1;

namespace Aoqi.Runtime.UI
{
    public sealed partial class PetBagPanelController
    {
        // Coordinates are local to the original 743 x 532 dev_proficient plate.
        sealed class PotentialView
        {
            public Image Bg, Icon, Meter;
            public TMP_Text Title, Power, Current, Status;
            public Button Intro, Change, Handle;
        }

        PotentialView potential;
        Economy potentialPrices;
        GameObject potentialPicker;
        GameObject everyEffectModal;
        OwnedPetInstance potentialOwner;
        static readonly Color32 DeepSea = new(10, 42, 97, 255);
        static readonly Color32 IceBlue = new(158, 240, 255, 255);
        static readonly Color32 Sun = new(255, 229, 105, 255);
        static readonly Color32 ParchmentInk = new(74, 34, 8, 255);

        Sprite PotentialIcon(int id) => CultIcon($"potential_{id}") ?? ui.Element.sprite;
        Sprite ProfArt(string key) => cache != null ? cache.LoadExternalSprite($"ui/proficient/{key}.png") : null;
        Sprite GoldCoinSprite() => cache != null ? cache.LoadExternalSprite("ui/currency/icon_gold.png") : null;
        static string TabularDigits(string text) => string.IsNullOrEmpty(text) ? "" : $"<mspace=0.58em>{text}</mspace>";

        static RectTransform PotentialRect(Transform parent, string key, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(key, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        static RectTransform CenteredRect(Transform parent, string key, float cx, float cy, float w, float h)
        {
            var rect = (RectTransform)new GameObject(key, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = Vector2.up;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(cx, -cy);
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

        static Image OfficialSprite(Transform parent, string key, Sprite sprite, float cx, float cy, float w, float h)
        {
            var img = CenteredRect(parent, key, cx, cy, w, h).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.enabled = sprite != null;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        static Button OfficialButton(Transform parent, string key, Sprite sprite, float cx, float cy, float w, float h, Action click)
        {
            var img = OfficialSprite(parent, key, sprite, cx, cy, w, h);
            img.raycastTarget = true;
            var btn = img.gameObject.AddComponent<Button>();
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.disabledColor = new Color(.62f, .62f, .62f, .78f);
            btn.colors = colors;
            if (click != null) btn.onClick.AddListener(() => click());
            return btn;
        }

        TMP_Text PotentialText(Transform parent, string text, float x, float y, float w, float h, int size, Color tint)
        {
            var label = PotentialRect(parent, "Label", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = ui.DevGiftPowerText.font;
            label.alignment = TextAlignmentOptions.Center;
            label.color = tint;
            label.raycastTarget = false;
            label.enableAutoSizing = true;
            label.fontSizeMin = 16;
            label.fontSizeMax = size;
            label.text = text;
            return label;
        }

        TMP_Text CrispPotentialText(Transform parent, string text, float x, float y, float w, float h, float size,
            Color tint, TextAlignmentOptions align = TextAlignmentOptions.Center, bool wrap = false, bool outline = false)
        {
            var label = PotentialRect(parent, "Text", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = ui.DevGiftPowerText.font;
            label.fontSize = size;
            label.fontStyle = FontStyles.Normal;
            label.alignment = align;
            label.color = tint;
            label.enableWordWrapping = wrap;
            label.enableAutoSizing = false;
            label.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(label, useBoldFace: true, withOutline: outline,
                outlineColor: new Color32(52, 22, 6, 255), outlineWidth: outline ? .12f : 0f,
                withShadow: false, sharpness: .40f);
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
            // Hide legacy baked dev_proficient placeholder layers so zero "未开启 / 更多潜能果" artifacts remain.
            for (int i = 0; i < root.childCount; i++)
                root.GetChild(i).gameObject.SetActive(false);

            var panel = PotentialRect(root, "PotentialV1", 1066, 154, 743, 532);
            var v = potential = new PotentialView();
            potentialPrices = new Economy(Catalog);

            // 1) Official PetBag circular potential tab plate (tab_bg.png, 743x532).
            v.Bg = PotentialBox(panel, "OfficialTabBg", 0, 0, 743, 532, Color.white);
            v.Bg.sprite = ProfArt("tab_bg");

            // 2) Top official header: 「什么是潜能？」 + power progress bar.
            v.Intro = OfficialButton(panel, "BtnIntro", ProfArt("btn_tab_intro"), 162, 26, 207, 35, null);
            BindDetail(v.Intro, a => ShowDetailTooltip(a, "天生潜能",
                $"每只精灵获得时天生绑定 1 种潜能（初始 Lv.0，激发后生效）。\n" +
                $"Lv.1 至 Lv.8 升级成功时有 {Economy.CriticalPercent}% 概率暴击连升两级；\n" +
                $"Lv.6 起普通升级失败有 {Economy.DropPercent}% 概率降一级，保险升级失败不降级。\n" +
                $"使用「改潜能药」可在候选池内定向更换潜能并保留等级。"));

            var bar = PotentialBox(panel, "PowerBar", 486, 13, 224, 28, DeepSea);
            v.Meter = PotentialBox(bar.transform, "Fill", 1, 1, 222, 26, Color.white);
            v.Meter.sprite = ui.DevGiftBarFill.sprite;
            v.Meter.type = Image.Type.Filled;
            v.Meter.fillMethod = Image.FillMethod.Horizontal;
            v.Power = CrispPotentialText(panel, "", 486, 8, 224, 38, 21f, Color.white, outline: true);

            // 3) Center circular arcane seal content: icon + name/level + concise current effect.
            v.Icon = OfficialSprite(panel, "BoundIcon", null, 371, 200, 146, 146);
            v.Icon.raycastTarget = true;
            BindDetail(v.Icon, a =>
            {
                if (selected == null) return;
                int id = selected.BoundPotentialId;
                int lv = Math.Max(1, selected.PotentialLevel);
                string tag = selected.PotentialSuspended ? "（已挂起 · 需免费重选）"
                    : selected.PotentialLevel == 0 ? "（未激发 · 激发后生效）" : "";
                ShowDetailTooltip(a, $"{Catalog.PotentialName(id)}  Lv.{selected.PotentialLevel}{tag}",
                    Catalog.PotentialEffect(id, lv));
            });
            v.Title = CrispPotentialText(panel, "", 131, 284, 480, 42, 28f, Sun, outline: true);
            v.Status = CrispPotentialText(panel, "", 176, 324, 390, 28, 19f, IceBlue);
            v.Current = CrispPotentialText(panel, "", 146, 350, 450, 38, 19f, Color.white, wrap: true);

            // 4) Bottom official buttons: 「更换」 + 「激发或升级潜能」.
            v.Change = OfficialButton(panel, "BtnChange", ProfArt("btn_tab_change"), 371, 412, 135, 41,
                () => OpenSelectPanel());
            BindDetail(v.Change, a =>
            {
                if (selected == null) return;
                var pool = Catalog.Pets[selected.UnitId].SuitPotentials;
                string desc = selected.PotentialSuspended
                    ? "进化后原潜能不兼容，点击免费重选并保留当前潜能等级。"
                    : pool.Length < 2
                        ? "该精灵天生仅有一种适配潜能，无需更换。"
                        : $"消耗 1 个改潜能药在候选池内定向更换，保留 Lv.{selected.PotentialLevel}。\n当前持有改潜能药 ×{Save.GetItemCount(Economy.Pill)}";
                ShowDetailTooltip(a, "更换潜能", desc);
            });

            v.Handle = OfficialButton(panel, "BtnHandle", ProfArt("btn_tab_handle"), 371, 474, 295, 57,
                OpenPotentialHandleModal);
        }

        void RenderPotential()
        {
            if (potential == null) BuildPotential();
            var v = potential;
            var p = selected;
            if (p == null) return;
            potentialOwner = p;
            var snapshot = SnapshotV1(p);
            int id = p.BoundPotentialId, lv = p.PotentialLevel;
            bool suspended = p.PotentialSuspended;
            var pool = Catalog.Pets[p.UnitId].SuitPotentials;

            v.Power.text = $"战力 {TabularDigits($"{snapshot.PotentialPower}/400")}";
            v.Meter.fillAmount = snapshot.PotentialPower / 400f;
            v.Icon.sprite = PotentialIcon(id);
            v.Icon.enabled = v.Icon.sprite != null;
            v.Icon.color = suspended || lv == 0 ? new Color(1f, 1f, 1f, 0.72f) : Color.white;

            string stateSuffix = suspended ? "（已挂起）" : lv == 0 ? "（未激发）" : $"Lv.{lv}";
            v.Title.text = $"{Catalog.PotentialName(id)}  {stateSuffix}";
            v.Status.text = suspended
                ? "进化后潜能挂起 · 点「更换」免费重选"
                : lv == 0
                    ? $"天生潜能未激发 · 需潜能果×{potentialPrices.Upgrade[0].Fruit} + {potentialPrices.Upgrade[0].Gold}金币"
                    : lv < 10
                        ? $"潜能已激发 · 改潜能药×{Save.GetItemCount(Economy.Pill)}"
                        : "已达最高潜能等级 Lv.10";
            v.Current.text = suspended
                ? "保留原有潜能等级，重选后立即生效"
                : lv == 0
                    ? "激发后效果：" + Catalog.PotentialEffect(id, 1)
                    : Catalog.PotentialEffect(id, lv);

            v.Change.interactable = suspended || pool.Length > 1;
            v.Handle.interactable = true;
        }

        void OpenPotentialHandleModal()
        {
            if (selected == null) return;
            if (selected.PotentialSuspended)
            {
                OpenSelectPanel();
                return;
            }
            if (selected.PotentialLevel <= 0) OpenActivateOrUpgradeModal(isActivate: true);
            else OpenActivateOrUpgradeModal(isActivate: false);
        }

        (PotentialOutcome Outcome, int Before, int After) ExecutePotentialUpgrade(bool stable)
        {
            var result = V1.UpgradePotential(selected, stable);
            if (result.Outcome != PotentialOutcome.Rejected)
            {
                Flow.SaveActive();
                Refresh();
            }
            return result;
        }

        bool ExecutePotentialChange(OwnedPetInstance pet, int targetId, bool free)
        {
            bool success = selected == pet && (free ? V1.ReselectSuspended(pet, targetId) : V1.ChangePotential(pet, targetId));
            Finish(success,
                $"已更换为「{Catalog.PotentialName(targetId)}」，保留 Lv.{pet.PotentialLevel}",
                "更换失败，请检查改潜能药数量或所选潜能。");
            return success;
        }

        bool CloseEveryEffectModal()
        {
            if (everyEffectModal == null) return false;
            everyEffectModal.SetActive(false);
            Destroy(everyEffectModal);
            everyEffectModal = null;
            return true;
        }

        bool ClosePotentialPicker()
        {
            if (CloseEveryEffectModal()) return true;
            if (potentialPicker == null) return false;
            potentialPicker.SetActive(false);
            Destroy(potentialPicker);
            potentialPicker = null;
            HideTip();
            return true;
        }
    }
}
