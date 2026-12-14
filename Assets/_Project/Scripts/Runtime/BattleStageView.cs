using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class SandboxWidgets
    {
        readonly Font font;
        internal static readonly Color Ink = new Color(.025f, .07f, .16f, .91f);
        internal static readonly Color Gold = new Color(1, .83f, .35f);
        internal SandboxWidgets(Font font) => this.font = font;

        internal RectTransform Box(Transform parent, string name, float left, float up, float width, float height)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(left, up);
            return rect;
        }

        internal Image Panel(Transform parent, Color color, float left, float up, float width, float height, Sprite sprite = null)
        {
            var image = Box(parent, "Panel", left, up, width, height).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            image.sprite = sprite;
            return image;
        }

        internal Text Label(Transform parent, string value, float left, float up, float width, float height, int size)
        {
            var label = Box(parent, "Label", left, up, width, height).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            label.text = value;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            return label;
        }

        internal Text Button(Transform parent, string title, float left, float up, float width, Action click, bool accent = false)
        {
            var image = Panel(parent, accent ? new Color(.98f,.71f,.24f) : new Color(.12f,.26f,.43f), left, up, width, 48);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => click());
            var text = Label(image.transform, title, 0, 0, width, 48, 22);
            if (accent) text.color = Ink;
            return text;
        }
    }

    internal sealed class BattleStageView
    {
        readonly SandboxWidgets ui;
        readonly ExternalAssetProvider assets;
        readonly RectTransform field;
        readonly Text summary;
        readonly Image banner, portrait;
        readonly Text headline;
        readonly Dictionary<string, UnitActorView> actors = new Dictionary<string, UnitActorView>();
        RectTransform board;
        float bannerTime;
        internal UnitActorView this[string id] => actors[id];
        internal static Color TeamColor(Side side) => side == Side.A ? new Color(.31f,.89f,1) : new Color(1,.56f,.41f);

        internal BattleStageView(Transform root, SandboxWidgets ui, ExternalAssetProvider assets)
        {
            this.ui = ui;
            this.assets = assets;
            var background = ui.Panel(root, assets.Background ? Color.white : new Color(.025f,.06f,.17f), 0, 0, 0, 0, assets.Background);
            background.rectTransform.anchorMin = Vector2.zero;
            background.rectTransform.anchorMax = Vector2.one;
            field = ui.Box(root, "Battlefield", 0, 0, 1920, 1080);
            var strip = ui.Panel(root, SandboxWidgets.Ink, 0, 370, 1920, 44);
            summary = ui.Label(strip.transform, "", 0, 0, 1880, 44, 23);
            banner = ui.Panel(root, SandboxWidgets.Ink, 0, 0, 790, 130);
            portrait = ui.Panel(banner.transform, Color.white, -303, 0, 128, 128);
            portrait.preserveAspect = true;
            headline = ui.Label(banner.transform, "", 0, 0, 590, 90, 42);
            headline.color = SandboxWidgets.Gold;
        }

        internal void Show(Opening opening, RuleSet rules, UnitCatalog catalog, Action<Side,int> change)
        {
            if (board)
            {
                board.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(board.gameObject);
            }
            banner.gameObject.SetActive(false);
            bannerTime = 0;
            actors.Clear();
            board = ui.Box(field, "Grid", 0, 0, 1920, 1080);
            long Speed(char team) => opening.Units.Where(unit => unit.Id[0] == team).Sum(unit => (long)unit.Panel[(int)Stat.Speed]);
            string mode = change == null ? $"种子 {opening.Seed}" : "布阵中 · 点击亮格换宠";
            summary.text = $"A 队   速度 {Speed('A')}       |       {opening.FirstSide} 队先手       ·       {mode}       |       B 队   速度 {Speed('B')}";
            foreach (Side side in new[] { Side.A, Side.B })
            {
                var cells = rules.Formations[side == Side.A ? opening.FormationA : opening.FormationB].Cells.ToList();
                for (int cell = 1; cell <= 9; cell++)
                {
                    var (row, depth) = Aoqi.Core.Grid.Position(cell);
                    int slot = cells.IndexOf(cell) + 1;
                    float center = (side == Side.A ? -1 : 1) * (204 + depth * 292);
                    var tile = ui.Panel(board, new Color(.02f,.06f,.15f, slot == 0 ? .13f : .29f), center, 219 - row * 248, 282, 240);
                    Color tint = slot == 0 ? new Color(1,1,1,.35f) : TeamColor(side);
                    ui.Panel(tile.transform, tint, 0, -118, 282, slot == 0 ? 1 : 4);
                    var tag = ui.Panel(tile.transform, SandboxWidgets.Ink, -105, 99, 70, 35);
                    ui.Label(tag.transform, $"格 {cell}", 0, 0, 70, 35, 19).color = tint;
                    if (slot == 0) continue;
                    var badge = ui.Panel(tile.transform, tint, 99, 99, 82, 35);
                    ui.Label(badge.transform, $"序 {slot}", 0, 0, 82, 35, 20).color = SandboxWidgets.Ink;
                    string id = side.ToString() + slot;
                    var unit = opening.Units.FirstOrDefault(item => item.Id == id);
                    if (unit.Id != null)
                        actors[id] = new UnitActorView(tile.transform, ui, assets, unit, side, catalog[unit.TemplateId].Name);
                    else if (change != null) ui.Label(tile.transform, "+ 上阵", 0, 0, 200, 50, 26).color = tint;
                    if (change == null) continue;
                    tile.raycastTarget = true;
                    var button = tile.gameObject.AddComponent<Button>();
                    button.targetGraphic = tile;
                    button.onClick.AddListener(() => change(side, slot));
                }
            }
        }

        internal void Announce(string text, Sprite art = null)
        {
            banner.gameObject.SetActive(true);
            portrait.enabled = art != null;
            portrait.sprite = art;
            headline.rectTransform.anchoredPosition = new Vector2(art ? 65 : 0, 0);
            headline.text = text;
            bannerTime = art ? .45f : float.PositiveInfinity;
        }

        internal void Tick(float delta)
        {
            foreach (var actor in actors.Values) actor.Tick(delta);
            if (bannerTime > 0 && (bannerTime -= delta) <= 0) banner.gameObject.SetActive(false);
        }
    }
}
