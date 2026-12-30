using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed partial class StarHuntPanelController
    {
        Sprite tile, shardBadge;
        TMP_Text diamonds;
        PetPowerBanner petPower;
        Image toastPlate;
        Image[] mentorCostPlates;
        Image[] mentorCostIcons;
        readonly Image[] recommendations = new Image[3];
        TMP_Text essencePreview, starHeading, recommendationTitle;

        static readonly Color32 StaticLabelColor = new(198, 222, 248, 255);
        static readonly Color32 DynamicValueColor = new(255, 228, 108, 255);
        static readonly Color32 DynamicAlertColor = new(255, 146, 128, 255);
        static readonly Color32 DarkNavyOutline = new(10, 28, 66, 255);

        static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.up;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static Image Picture(Transform parent, string name, Sprite sprite)
        {
            var image = new GameObject(name, typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.raycastTarget = false;
            image.sprite = sprite;
            return image;
        }

        static void Style(TMP_Text text, float size, Color color, TextAlignmentOptions alignment, Color? outline = null)
        {
            text.raycastTarget = false;
            text.enableWordWrapping = false;
            text.fontSize = text.fontSizeMax = size;
            text.fontSizeMin = 20;
            text.enableAutoSizing = true;
            text.margin = Vector4.zero;
            text.alignment = alignment;
            text.color = color;
            RuntimeChineseFont.ApplyCrispStyle(text as TextMeshProUGUI, outlineColor: outline, outlineWidth: .1f, withShadow: false);
        }

        void BuildHuntLayout()
        {
            // One empty cell from the supplied 712 x 154 reference, shared by all 20 hit areas.
            tile = Sprite.Create(ui.HuntGrid, new Rect(5, 77, 73, 72), Vector2.one * .5f,
                100, 0, SpriteMeshType.FullRect);
            Grid(ui.Tray);
            Grid(ui.Stars);
            Grid(ui.Essences);
            Grid(ui.GoldCells, true);
            var previewSlot = ui.CompoundModal.transform.Find("compound_preview_slot");
            previewSlot.GetComponent<Image>().sprite = tile;
            previewSlot.Find("Selection").gameObject.SetActive(false);

            // Keep the prefab's circular bag frames and matching selection rings.
            // preserveAspect uses the pivot to distribute unused space in the portrait.
            var portrait = ui.Portrait.rectTransform;
            portrait.pivot = Vector2.one * .5f;
            portrait.anchoredPosition = new Vector2(382, -463);
            ui.Portrait.preserveAspect = true;
            Place(ui.PetName.rectTransform, 80, 81, 290, 72);
            Style(ui.PetName, 42, new Color32(255, 240, 151, 255), TextAlignmentOptions.Center,
                new Color32(40, 17, 93, 255));
            Place(ui.PetPower.rectTransform, 380, 81, PetPowerBanner.Width, 72);
            petPower = new PetPowerBanner(ui.PetPower.transform, cache);

            // Hunt bottom-right 4 buttons use P-V2-01 metallic official art with baked lettering.
            SpriteButton(ui.Catch, 1518, 754, 176);
            SpriteButton(ui.Package, 1720, 754, 191);
            SpriteButton(ui.OneKey, 1518, 912, 176);
            SpriteButton(ui.Leave, 1720, 912, 192);
            // Package bottom bar uses P-V1-15 official buttons; AutoFusion uses the blank V1 red-gold plate.
            ActionButton(ui.AutoFusion, "一键吞噬星元", ui.AutoFusion.image.sprite, 1108, 948, 302,
                new Color32(110, 22, 5, 255), 0);
            SpriteButton(ui.Compound, 838, 932, 118);
            SpriteButton(ui.Hunt, 1511, 948, 264);
            BuildPackageControls();
            foreach (var button in new[] { ui.Close, ui.ModalClose, ui.Exchange })
                Hover(button);

            BuildBalances();
            BuildMentorCosts();
            BuildToastBar();
            BuildHuntEffects();
        }

        void BuildPackageControls()
        {
            var parent = ui.PackageView.transform;
            var socket = ((Image)ui.Wheel[0].Button.targetGraphic).sprite;
            recommendationTitle = Instantiate(ui.Gold, parent, false);
            recommendationTitle.name = "RecommendationTitle";
            recommendationTitle.text = "推荐星神";
            Place(recommendationTitle.rectTransform, 199, 661, 132, 68);
            Style(recommendationTitle, 29, Color.white, TextAlignmentOptions.Center);
            for (int i = 0; i < recommendations.Length; i++)
            {
                int index = i;
                var frame = Picture(parent, $"RecommendedStar{i}", socket);
                Place(frame.rectTransform, 345 + 78 * i, 661, 68, 68);
                recommendations[i] = Picture(frame.transform, "Icon", null);
                Place(recommendations[i].rectTransform, 8, 8, 52, 52);
                BindPreview(frame, () => pet == null ? null : definitions[RecommendedId(index)], () => null);
            }

            starHeading = parent.Find("pkg_star_title").GetComponent<TMP_Text>();
            Place(starHeading.rectTransform, 1050, 70, 432, 54);
            var essenceHeading = parent.Find("pkg_essence_title").GetComponent<TMP_Text>();
            Place(essenceHeading.rectTransform, 720, 559, 100, 54);
            essencePreview = Instantiate(ui.Gold, parent, false);
            essencePreview.name = "EssencePreview";
            Place(essencePreview.rectTransform, 836, 559, 692, 54);
            Style(essencePreview, 25, new Color32(152, 255, 239, 255), TextAlignmentOptions.Left);

            Place(ui.SelectedIcon.rectTransform, 730, 460, 76, 76);
            Place(ui.Details.rectTransform, 824, 453, 610, 84);
            Style(ui.Details, 26, Color.white, TextAlignmentOptions.Left);
            ui.Details.richText = true;
            Place((RectTransform)ui.Equip.transform, 1450, 463, 172, 66);
            Place((RectTransform)fusion.transform, 1642, 463, 172, 66);
            Style(fusionText, 28, Color.white, TextAlignmentOptions.Center);
            Style(ui.EquipText, 28, Color.white, TextAlignmentOptions.Center);
            Hover(ui.Equip);
            Hover(fusion);
        }

        int RecommendedId(int index) =>
            StarGodIcon.Recommendation(Catalog.Pets[pet.UnitId].AttackChannel, index);

        void Grid(Slot[] slots, bool names = false)
        {
            foreach (var slot in slots)
            {
                var frame = (Image)slot.Button.targetGraphic;
                frame.sprite = tile;
                Place(frame.rectTransform, 0, 0, 136, 136);
                slot.Selection.sprite = ui.Pets[0].Selection.sprite;
                Place(slot.Selection.rectTransform, -4, -4, 144, 144);
                if (names) continue;
                ((RectTransform)slot.Button.transform).sizeDelta = new Vector2(136, 136);
                Place(slot.Icon.rectTransform, 21, 6, 94, 94);
                Place(slot.Label.rectTransform, 4, 98, 128, 34);
                Style(slot.Label, 24, Color.white, TextAlignmentOptions.Center);
            }
        }

        static void Hover(Button button)
        {
            var effect = button.GetComponent<UiHoverJuicyButton>() ?? button.gameObject.AddComponent<UiHoverJuicyButton>();
            effect.Configure(button, 1.055f, .95f, 4, null, true, true, true);
        }

        void SpriteButton(Button button, float x, float y, float width)
        {
            var face = button.image.sprite;
            float height = face != null ? width * face.rect.height / face.rect.width : 80f;
            Place((RectTransform)button.transform, x, y, width, height);
            button.image.preserveAspect = true;
            Hover(button);
        }

        void ActionButton(Button button, string caption, Sprite face, float x, float y, float width,
            Color? outline = null, float captionOffset = 0)
        {
            float height = width * face.rect.height / face.rect.width;
            Place((RectTransform)button.transform, x, y, width, height);
            button.image.sprite = face;
            var label = Instantiate(ui.Gold, button.transform, false);
            label.name = "Caption";
            label.text = caption;
            Place(label.rectTransform, 22, captionOffset, width - 44, height - 6);
            Style(label, button == ui.AutoFusion ? 31 : 30, Color.white, TextAlignmentOptions.Center,
                outline ?? new Color32(116, 44, 5, 255));
            Hover(button);
        }

        void BuildBalances()
        {
            var parent = ui.HuntView.transform;
            var pill = parent.Find("fragment_pill").GetComponent<Image>();
            pill.gameObject.SetActive(false);
            // Keep the opaque lower half over the baked-in gold counter at y=75..116.
            var panel = Picture(parent, "Balances", ui.BalancePanel ? ui.BalancePanel : pill.sprite).rectTransform;
            Place(panel, 18, 6, 360, 140);
            diamonds = Instantiate(ui.Gold, panel, false);
            diamonds.name = "Diamonds";

            // Reuse the shard emblem above the lettering on the synthesis shortcut.
            var shortcut = ui.Shortcut.image.sprite;
            var rect = shortcut.rect;
            rect.yMin += rect.height * .30f;
            shardBadge = Sprite.Create(shortcut.texture, rect, Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
            Row(8, "钻石", cache.GetIcon("ui/currency/icon_diamond.png"), diamonds);
            Row(51, "金币", cache.GetIcon("ui/currency/icon_gold.png"), ui.Gold);
            Row(94, "金色星神碎片", shardBadge, ui.Fragments);
            Place((RectTransform)ui.Shortcut.transform, 386, 28, 100, 97);
            Hover(ui.Shortcut);

            void Row(int y, string title, Sprite icon, TMP_Text value)
            {
                var badge = Picture(panel, title, icon);
                badge.preserveAspect = true;
                badge.enabled = icon;
                Place(badge.rectTransform, 10, y, 40, 38);
                var label = Instantiate(ui.Gold, panel, false);
                label.name = "CurrencyName";
                label.text = title;
                Style(label, 22, StaticLabelColor, TextAlignmentOptions.Left, DarkNavyOutline);
                Place(label.rectTransform, 54, y, 138, 38);
                var field = Picture(panel, "Amount", ui.BalanceField ? ui.BalanceField : pill.sprite);
                field.type = Image.Type.Sliced;
                Place(field.rectTransform, 196, y, 152, 38);
                value.transform.SetParent(field.transform, false);
                Place(value.rectTransform, 8, 0, 136, 38);
                Style(value, 25, DynamicValueColor, TextAlignmentOptions.Center, DarkNavyOutline);
                value.richText = true;
                value.characterSpacing = 0;
                value.enableKerning = true;
            }
        }

        void BuildMentorCosts()
        {
            if (ui.Costs == null || ui.Costs.Length == 0) return;
            var parent = ui.HuntView.transform;
            var pillSprite = ui.BalanceField
                ? ui.BalanceField
                : parent.Find("fragment_pill")?.GetComponent<Image>()?.sprite;
            var goldIcon = cache.GetIcon("ui/currency/icon_gold.png");
            mentorCostPlates = new Image[ui.Costs.Length];
            mentorCostIcons = new Image[ui.Costs.Length];

            for (int i = 0; i < ui.Costs.Length; i++)
            {
                var costText = ui.Costs[i];
                if (costText == null) continue;
                var origRt = costText.rectTransform;
                float centerX = origRt.anchoredPosition.x + origRt.sizeDelta.x * (0.5f - origRt.pivot.x);
                const float pillW = 158f;
                const float pillH = 42f;

                var plate = Picture(parent, $"MentorCostPill_{i}", pillSprite);
                plate.type = Image.Type.Sliced;
                Place(plate.rectTransform, centerX - pillW * 0.5f, 678f, pillW, pillH);
                mentorCostPlates[i] = plate;

                var coin = Picture(plate.transform, "CoinIcon", goldIcon);
                coin.preserveAspect = true;
                coin.enabled = goldIcon != null;
                Place(coin.rectTransform, 12f, 5f, 32f, 32f);
                mentorCostIcons[i] = coin;

                costText.transform.SetParent(plate.transform, false);
                Place(costText.rectTransform, 46f, 1f, pillW - 56f, pillH - 2f);
                Style(costText, 24, DynamicValueColor, TextAlignmentOptions.Center, DarkNavyOutline);
                costText.richText = true;
                costText.enableKerning = true;
            }
        }

        void BuildToastBar()
        {
            if (ui.Toast == null) return;
            var host = ui.Toast.transform.parent;
            var pillSprite = ui.BalanceField
                ? ui.BalanceField
                : ui.HuntView.transform.Find("fragment_pill")?.GetComponent<Image>()?.sprite;
            toastPlate = Picture(host, "ToastPlate", pillSprite);
            toastPlate.type = Image.Type.Sliced;
            toastPlate.color = new Color(0.75f, 0.86f, 1f, 0.92f);
            toastPlate.transform.SetAsLastSibling();
            ui.Toast.transform.SetParent(toastPlate.transform, false);
            ui.Toast.richText = true;
            Style(ui.Toast, 24, Color.white, TextAlignmentOptions.Center, DarkNavyOutline);
            ui.Toast.enableWordWrapping = true;
            ui.Toast.fontSizeMin = 17;
            PositionToastBar(false);
            toastPlate.gameObject.SetActive(false);
        }

        void PositionToastBar(bool packageMode)
        {
            if (toastPlate == null) return;
            if (packageMode)
            {
                Place(toastPlate.rectTransform, 1130f, 8f, 668f, 56f);
                Place(ui.Toast.rectTransform, 16f, 4f, 636f, 48f);
            }
            else
            {
                Place(toastPlate.rectTransform, 1236f, 18f, 664f, 72f);
                Place(ui.Toast.rectTransform, 18f, 6f, 628f, 60f);
            }
        }

        static string Digits(long value) => value.ToString("N0");

        void RefreshBalances()
        {
            ui.Gold.text = Digits(Save.Gold);
            diamonds.text = Digits(Save.GetCurrency(CurrencyIds.Diamond));
            ui.Fragments.text = Digits(Save.StarFragments);
        }

        void OnDestroy()
        {
            if (tile) Destroy(tile);
            if (shardBadge) Destroy(shardBadge);
        }
    }
}
