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
        readonly Image[] recommendations = new Image[3];
        TMP_Text essencePreview, starHeading, recommendationTitle;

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

            var blue = cache.GetIcon("ui/minimaps/ui/official_pill_normal.png") ?? ui.Exchange.image.sprite;
            var gold = cache.GetIcon("ui/kingroad/button.png") ?? ui.Exchange.image.sprite;
            var navy = new Color32(11, 44, 137, 255);
            // The blue plate has a glint above the rim. Align the faces with the two tray rows.
            ActionButton(ui.Catch, "全部拾取", blue, 1519, 763, 176, navy, 6);
            ActionButton(ui.Package, "星神背包", blue, 1719, 763, 176, navy, 6);
            ActionButton(ui.OneKey, "一键猎星", gold, 1519, 926, 176);
            ActionButton(ui.Leave, "离开", blue, 1719, 921, 176, navy, 6);
            // The recess on pkg_bg is centered at (1232, 979), plus the frame offset (27, 10).
            var batch = cache.GetIcon("ui/geniusreform/btn_extreme.png") ?? gold;
            ActionButton(ui.AutoFusion, "一键吞噬星元", batch, 1158, 952, 202);
            ActionButton(ui.Compound, "碎片合成", blue, 845, 945, 188, navy, 7);
            ActionButton(ui.Hunt, "前往猎星", blue, 1499, 945, 188, navy, 7);
            BuildPackageControls();
            foreach (var button in new[] { ui.Close, ui.ModalClose, ui.Exchange })
                Hover(button);

            BuildBalances();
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

        void ActionButton(Button button, string caption, Sprite face, float x, float y, float width,
            Color? outline = null, float captionOffset = 0)
        {
            float height = width * face.rect.height / face.rect.width;
            Place((RectTransform)button.transform, x, y, width, height);
            button.image.sprite = face;
            var label = Instantiate(ui.Gold, button.transform, false);
            label.name = "Caption";
            label.text = caption;
            Place(label.rectTransform, 8, captionOffset, width - 16, height - 3);
            Style(label, button == ui.AutoFusion ? 28 : 30, Color.white, TextAlignmentOptions.Center,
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
            Place(panel, 18, 6, 350, 140);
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
            Place((RectTransform)ui.Shortcut.transform, 378, 28, 100, 97);
            Hover(ui.Shortcut);
            Place(ui.Toast.rectTransform, 486, 0, 1380, 80);

            void Row(int y, string title, Sprite icon, TMP_Text value)
            {
                var badge = Picture(panel, title, icon);
                badge.preserveAspect = true;
                badge.enabled = icon;
                Place(badge.rectTransform, 10, y, 40, 38);
                var label = Instantiate(ui.Gold, panel, false);
                label.name = "CurrencyName";
                label.text = title;
                Style(label, 23, Color.white, TextAlignmentOptions.Left);
                Place(label.rectTransform, 54, y, 144, 38);
                var field = Picture(panel, "Amount", ui.BalanceField ? ui.BalanceField : pill.sprite);
                field.type = Image.Type.Sliced;
                Place(field.rectTransform, 200, y, 140, 38);
                value.transform.SetParent(field.transform, false);
                Place(value.rectTransform, 6, 0, 128, 38);
                Style(value, 26, new Color32(137, 255, 255, 255), TextAlignmentOptions.Center);
                value.richText = true;
                value.characterSpacing = 0;
                value.enableKerning = false;
            }
        }

        static string Digits(long value) => $"<mspace=0.66em>{value}</mspace>";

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
