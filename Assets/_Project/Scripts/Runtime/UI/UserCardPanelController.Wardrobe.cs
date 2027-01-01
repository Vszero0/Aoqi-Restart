using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Motion = Aoqi.Runtime.World.WorldPaperdollView.Motion;
using static Aoqi.Runtime.Collection.CollectionAssetStore;
using static Aoqi.Runtime.UI.PaperdollUi;

namespace Aoqi.Runtime.UI
{
    public sealed partial class UserCardPanelController
    {
        bool suitMode = true;
        int clothCategory;

        // The catalogue groups wearable parts by avatar type. Wings, cars and capes are back items.
        static readonly (string Name, int[] Types)[] ClothCategories =
        {
            ("全部单件", null), ("当前穿戴", null), ("头部", new[] { 1, 2, 3 }),
            ("服装", new[] { 4 }), ("足部", new[] { 5 }), ("手部", new[] { 6, 7, 8, 33, 34 }),
            ("背部", new[] { 9, 10, 11, 12, 13 }), ("配饰", new[] { 14, 15, 16, 17, 18, 19, 20 }),
            ("翅膀", new[] { 9 }), ("豪车", new[] { 10 }), ("披风", new[] { 13 })
        };

        bool OwnsSuit(PaperdollSuitDef suit) => suit.ItemIds.All(Data.UnlockedClothIds.Contains);
        bool WearsSuit(PaperdollSuitDef suit) => suit.ItemIds.All(Data.EquippedClothIds.Contains);
        List<PaperdollSuitDef> OrderedSuits() => Catalog.Suits.Where(s => s.ItemIds?.Length > 0)
            .OrderByDescending(OwnsSuit).ToList();
        int WornSuitPage() => Math.Max(0, OrderedSuits().FindIndex(WearsSuit));

        void DrawClothesTab()
        {
            var T = skin.Theme;
            var fb = skin.Layout.FilterBar;
            var suits = suitMode ? OrderedSuits() : null;
            if (suitMode) DrawPagination(suits.Count, 1);
            var suit = suitMode && suits.Count > 0 ? suits[page] : null;
            DrawDrawerTitle("基础形象", suitMode
                ? $"已集齐  {suits.Count(OwnsSuit)} / {suits.Count} 套"
                : $"已拥有  {Data.UnlockedClothIds.Count} 件");

            var filter = ui.Art(drawerLayer, spFilterBar, fb[0], fb[1], fb[2], fb[3], false, "FilterBar");
            ui.Text(filter.transform, suitMode ? suit?.Name ?? "暂无套装" : ClothCategories[clothCategory].Name,
                14, 0, fb[2] - 48, fb[3], 20, T.InkPrimary, TextAlignmentOptions.Left, true);
            if (!suitMode || suit != null) Click(filter, () => OpenClothesDropdown(suits));

            void Mode(float x, string label, bool showSuits)
            {
                bool selected = suitMode == showSuits;
                var hit = Node(drawerLayer, "Mode_" + label, x, fb[1] + 2, 118, 36).gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                ui.Art(hit.transform, selected ? spCheckOn : spCheckOff, 0, 2, 32, 32, true, "Box");
                ui.Text(hit.transform, label, 40, 0, 76, 36, 22, T.InkPrimary, TextAlignmentOptions.Left, selected);
                if (!selected) Click(hit, () =>
                {
                    suitMode = showSuits;
                    page = suitMode ? WornSuitPage() : 0;
                    DrawPage();
                });
            }
            Mode(1450, "套装", true);
            Mode(1588, "单件", false);

            if (!suitMode) DrawSeparateClothes();
            else if (suit != null) DrawSuit(suit);
        }

        void DrawSuit(PaperdollSuitDef suit)
        {
            var T = skin.Theme;
            int owned = suit.ItemIds.Count(Data.UnlockedClothIds.Contains);
            bool worn = WearsSuit(suit);
            bool complete = OwnsSuit(suit);
            var drawer = skin.Layout.Drawer;
            float cx = drawer[0] + drawer[2] * 0.5f;
            var preview = Node(drawerLayer, "Suit_" + suit.SuitId, cx - 286, 292, 572, 438);
            // Sets without a hairstyle (e.g. 校园明星装) keep the player's hair when equipped.
            bool IsHair(int id) => Catalog.Items.Exists(i => i.Id == id && i.AvatarType == 1);
            IEnumerable<int> layers = Catalog.BaseClassic.Values;
            if (!suit.ItemIds.Any(IsHair)) layers = layers.Concat(Data.EquippedClothIds.Where(IsHair));
            DrawWardrobePreview(preview, layers.Concat(suit.ItemIds).ToArray(), new Rect(4, 4, 564, 430), Color.white);

            DrawSectionHeading(740, "套装部件", $"已收集  {owned} / {suit.ItemIds.Length}");
            float pitch = Mathf.Min(98, 588f / suit.ItemIds.Length);
            for (int i = 0; i < suit.ItemIds.Length; i++)
            {
                int id = suit.ItemIds[i];
                var item = Catalog.Items.Find(x => x.Id == id);
                if (item == null) continue;
                bool unlocked = Data.UnlockedClothIds.Contains(id);
                float x = cx + (i - suit.ItemIds.Length * 0.5f) * pitch;
                var slot = ui.Art(drawerLayer, spSlotOff, x + 4, 789, pitch - 8, 90, false, item.Name);
                DrawWardrobePreview(slot.transform, new[] { id }, new Rect(5, 4, pitch - 18, 61),
                    unlocked ? Color.white : (Color)new Color32(145, 149, 157, 185));
                ui.Text(slot.transform, unlocked ? item.AvatarTypeName : "未获得", 3, 66, pitch - 14, 21,
                    15, Color.white, TextAlignmentOptions.Center, true);
                Click(slot, () => popup.Notify(item.Name + (unlocked ? "" : "（未获得）")));
            }

            var button = Node(drawerLayer, "WearSuit", cx - 132, 896, 264, 50).gameObject.AddComponent<Image>();
            button.color = worn || !complete ? T.CardSurface : T.AccentPrimary;
            ui.Text(button.transform, worn ? "已整套穿戴" : complete ? "整套穿戴" : $"还差 {suit.ItemIds.Length - owned} 件",
                0, 0, 264, 50, 23, worn ? T.AccentPrimary : complete ? Color.white : T.InkSecondary,
                TextAlignmentOptions.Center, true);
            ui.Text(drawerLayer, "穿戴时保留不冲突的装扮", cx - 250, 950, 500, 28, 17, T.InkSecondary);
            if (!complete || worn) return;

            void Wear()
            {
                if (PaperdollService.EquipSuit(Save, Catalog, suit.SuitId, ui.Store.Skin)) Commit();
                else popup.Notify("套装部件不完整或有冲突，已保留原搭配。");
            }
            Click(button, Wear);
            var hit = preview.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            Click(hit, Wear);
        }

        void DrawSeparateClothes()
        {
            var types = ClothCategories[clothCategory].Types;
            var items = Catalog.Items.Where(i => !i.IsBase && (types == null || types.Contains(i.AvatarType)))
                .Where(i => clothCategory != 1 || Data.EquippedClothIds.Contains(i.Id))
                // Preserve catalogue order within each ownership group, even after changing outfits.
                .OrderByDescending(i => Data.UnlockedClothIds.Contains(i.Id)).ToList();
            DrawPagination(items.Count, 12);
            if (items.Count == 0)
                ui.Text(drawerLayer, "当前没有符合条件的装扮", 1172, 550, 592, 48, 23, skin.Theme.InkSecondary);
            ItemHoverTooltip tooltip = null;
            for (int i = 0; i < 12 && page * 12 + i < items.Count; i++)
            {
                var item = items[page * 12 + i];
                var gr = skin.Layout.GridSlots[i];
                float w = gr[2], h = gr[3];
                bool unlocked = Data.UnlockedClothIds.Contains(item.Id);
                bool worn = Data.EquippedClothIds.Contains(item.Id);
                var content = CreateSlotContent(gr[0], gr[1], w, h, item.Name, worn, out _);
                DrawWardrobePreview(content, new[] { item.Id }, new Rect(14, 10, w - 28, h - 58),
                    unlocked ? Color.white : (Color)new Color32(130, 136, 146, 215));
                DrawSlotCaption(content, w, h, item.Name, null, worn, !unlocked);
                if (worn) ui.Art(content, spCheckOn, w - 36, 6, 30, 30, true, "Worn");

                var hit = Node(content, "Hit", 0, 0, w, h).gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                if (unlocked) Click(hit, () =>
                {
                    if (PaperdollService.ToggleEquipCloth(Save, Catalog, item.Id, ui.Store.Skin)) Commit();
                });
                var hover = hit.gameObject.AddComponent<SkillHoverTrigger>();
                hover.Enter = () =>
                {
                    tooltip ??= new ItemHoverTooltip(drawerLayer, cache);
                    var suit = Catalog.Suits.Find(s => s.SuitId == item.SuitId);
                    string action = !unlocked ? "暂未获得" : worn ? "已穿戴 · 点击脱下" : "点击穿戴";
                    tooltip.Show(content, item.Name, item.AvatarTypeName, suit == null ? action : $"{suit.Name}\n{action}");
                };
                hover.Exit = () => tooltip?.Hide();
            }
        }

        void OpenClothesDropdown(List<PaperdollSuitDef> suits)
        {
            if (overlayLayer) { CloseOverlay(); return; }
            var fb = skin.Layout.FilterBar;
            overlayLayer = Node(coreLayer, "FilterDropdownOverlay", 0, 0, 1920, 1120);
            var blocker = Node(overlayLayer, "Blocker", 0, 0, 1920, 1120).gameObject.AddComponent<Image>();
            blocker.color = Color.clear;
            Click(blocker, CloseOverlay);

            int count = suitMode ? suits.Count : ClothCategories.Length;
            int selected = suitMode ? page : clothCategory;
            const int visible = 12;
            const float rowH = 44;
            float height = Mathf.Min(visible, count) * rowH;
            var bg = ui.Art(overlayLayer, spDropdownBg, fb[0], fb[1] + fb[3] + 2, fb[2], height + 14, false, "DropdownBg");
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;
            var viewport = Node(bg.transform, "Viewport", 6, 7, fb[2] - 12, height);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = Node(viewport, "Options", 0, 0, fb[2] - 12, count * rowH);
            if (count > visible)
            {
                var scroll = bg.gameObject.AddComponent<ScrollRect>();
                scroll.horizontal = false;
                scroll.viewport = viewport;
                scroll.content = content;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = rowH;
                content.anchoredPosition = Vector2.up * (Mathf.Clamp(selected - visible / 2, 0, count - visible) * rowH);
            }
            for (int i = 0; i < count; i++)
            {
                int idx = i;
                bool sel = selected == i;
                var row = ui.SpriteButton(content, "Option_" + i, sel ? spDropdownRowOver : spDropdownRowUp,
                    spDropdownRowOver, 0, i * rowH, fb[2] - 12, rowH - 2, () =>
                    {
                        if (suitMode) page = idx;
                        else { clothCategory = idx; page = 0; }
                        DrawPage();
                    });
                ui.Text(row.transform, suitMode ? suits[i].Name : ClothCategories[i].Name, 12, 0, fb[2] - 36, rowH - 2,
                    19, sel ? skin.Theme.AccentHighlight : Color.white, TextAlignmentOptions.Left, sel);
            }
        }

        void DrawWardrobePreview(Transform parent, int[] ids, Rect area, Color tint)
        {
            var metas = new PaperdollSkinViewMeta[63];
            var parts = new PaperdollSkinViewPart[63];
            if (!TryComposeHdSkinView(ids, metas, parts))
            {
                DrawWorldPreview(parent, ids, Motion.Stand, area, tint);
                return;
            }

            var group = Node(parent, "Preview", 0, 0, 0, 0);
            for (int i = 62; i >= 0; i--)
            {
                if (parts[i] == null) continue;
                var sprite = ui.Store.SkinViewPart(metas[i], parts[i], out var offset);
                if (!sprite) continue;
                var layer = CreateLayer(group, "Part_" + i);
                PlaceHdLayer(layer, sprite, offset);
                layer.color = tint;
            }
            FitPreview(group, area);
        }

        void DrawWorldPreview(Transform parent, int[] ids, Motion motion, Rect area, Color tint)
        {
            var group = Node(parent, "Preview", 0, 0, 0, 0);
            var layers = new SortedDictionary<int, (PaperdollSkinMeta skin, PaperdollSkinPart part)>();
            foreach (int id in ids)
            {
                var meta = ui.Store.Skin(id);
                if (id == 2 || meta == null) continue;
                foreach (var part in meta.Parts) layers[part.Pos] = (meta, part);
            }
            foreach (var layer in layers.Values.Reverse())
            {
                var sprite = ui.Store.Cell(layer.skin, layer.part, (int)motion * 2, 0, out var offset);
                if (!sprite) continue;
                var img = CreateLayer(group, layer.part.No);
                PlaceFallbackLayer(img, sprite, offset);
                img.color = tint;
            }
            FitPreview(group, area);
        }

        // Children use top-left pivots with Unity's upward-positive Y. Scale the entire pose once.
        static void FitPreview(RectTransform group, Rect area)
        {
            if (group.childCount == 0) return;
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            foreach (RectTransform child in group)
            {
                var p = child.anchoredPosition;
                min = Vector2.Min(min, new Vector2(p.x, p.y - child.sizeDelta.y));
                max = Vector2.Max(max, new Vector2(p.x + child.sizeDelta.x, p.y));
            }
            var extent = max - min;
            float scale = Mathf.Min(area.width / extent.x, area.height / extent.y);
            group.localScale = new Vector3(scale, scale, 1);
            group.anchoredPosition = new Vector2(area.center.x, -area.center.y) - (min + max) * (0.5f * scale);
        }
    }
}
