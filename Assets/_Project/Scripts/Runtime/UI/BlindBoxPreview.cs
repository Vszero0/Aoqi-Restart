using System.Collections.Generic;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.World;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    // Reuse the same fitted sprite layers for try-on, catalogue and reward views.
    internal sealed class BlindBoxPreview
    {
        readonly PaperdollAssetStore store;
        readonly RectTransform group;
        readonly Rect area;
        readonly List<Image> layers = new();
        readonly SortedDictionary<int, (Sprite sprite, Vector2 position, Vector2 size)> pose = new();

        public BlindBoxPreview(PaperdollAssetStore store, Transform parent, Rect area)
        {
            this.store = store;
            this.area = area;
            group = Node(parent, "Preview", 0, 0, 0, 0);
        }

        public static string NameOf(PaperdollCatalog catalog, BlindBoxPoolEntry entry) =>
            entry.Kind == BlindBoxRewardKind.QiqiForm
                ? catalog.QiqiForms.Find(q => q.Id == entry.TargetId)?.DisplayName ?? entry.DisplayName
                : entry.DisplayName;

        public void Show(BlindBoxPoolEntry entry, PlayerSaveProfile wearer = null)
        {
            pose.Clear();
            var catalog = store.Catalog;
            if (entry?.Kind is BlindBoxRewardKind.LoadingPoster or BlindBoxRewardKind.BattleBackground or BlindBoxRewardKind.UserCardSkin)
            {
                var decor = catalog.Decorations.Find(d => d.Kind == entry.Kind && d.Id == entry.TargetId);
                var art = decor == null ? null : store.Slice(decor.PreviewPath);
                if (art) pose[0] = (art, Vector2.zero, art.rect.size);
            }
            else if (entry?.Kind == BlindBoxRewardKind.Mount || entry?.Kind == BlindBoxRewardKind.QiqiForm)
            {
                AddWorldSkin(entry.TargetId, entry.Kind == BlindBoxRewardKind.Mount);
            }
            else if (wearer != null)
            {
                AddOutfit(catalog.BaseClassic.Values.Concat(BuildPreviewOutfitIds(wearer, catalog, entry)));
            }
            else if (entry?.Kind == BlindBoxRewardKind.Suit)
            {
                var suit = catalog.Suits.Find(s => s.SuitId == entry.TargetId);
                if (suit != null) AddOutfit(catalog.BaseClassic.Values.Concat(suit.ItemIds));
            }
            else if (entry != null) AddOutfit(new[] { entry.TargetId });

            int index = 0;
            DrawPose(area, ref index);
            HideUnused(index);
        }

        public void ShowReward(BlindBoxDrawOutcome outcome)
        {
            if (outcome.Entry.Kind != BlindBoxRewardKind.Suit)
            {
                Show(outcome.Entry);
                return;
            }

            // Keep the suit on one card, without a mannequin or previously owned pieces.
            var ids = outcome.NewlyUnlockedClothIds;
            int columns = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(ids.Count)));
            int rows = Mathf.CeilToInt((float)ids.Count / columns);
            float cell = Mathf.Min(area.width / columns, area.height / Mathf.Max(rows, 1));
            float size = cell * .9f;
            int index = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                int row = i / columns;
                int inRow = Mathf.Min(columns, ids.Count - row * columns);
                float x = area.center.x + (i % columns - (inRow - 1) * .5f) * cell;
                float y = area.center.y + (row - (rows - 1) * .5f) * cell;
                pose.Clear();
                AddOutfit(new[] { ids[i] });
                DrawPose(new Rect(x - size * .5f, y - size * .5f, size, size), ref index);
            }
            HideUnused(index);
        }

        void HideUnused(int index)
        {
            for (; index < layers.Count; index++) layers[index].enabled = false;
        }

        void DrawPose(Rect bounds, ref int index)
        {
            if (pose.Count == 0) return;
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            foreach (var part in pose.Values)
            {
                min = Vector2.Min(min, part.position - Vector2.up * part.size.y);
                max = Vector2.Max(max, part.position + Vector2.right * part.size.x);
            }
            var extent = max - min;
            float scale = Mathf.Min(bounds.width / extent.x, bounds.height / extent.y);
            var offset = new Vector2(bounds.center.x, -bounds.center.y) - (min + max) * (.5f * scale);
            foreach (var part in pose.Values.Reverse())
            {
                if (index == layers.Count)
                {
                    var image = Node(group, "Part", 0, 0, 0, 0).gameObject.AddComponent<Image>();
                    image.raycastTarget = false;
                    layers.Add(image);
                }
                var layer = layers[index++];
                layer.enabled = true;
                layer.sprite = part.sprite;
                layer.rectTransform.sizeDelta = part.size * scale;
                layer.rectTransform.anchoredPosition = offset + part.position * scale;
            }
        }

        void AddOutfit(IEnumerable<int> ids)
        {
            foreach (int id in ids)
            {
                if (id == 2) continue;
                var skin = store.SkinView(id);
                if (skin?.Parts == null) continue;
                foreach (var part in skin.Parts)
                {
                    var sprite = store.SkinViewPart(skin, part, out var offset);
                    if (sprite) pose[part.Pos] = (sprite, offset * 2f, sprite.rect.size);
                }
            }
        }

        void AddWorldSkin(int id, bool mount)
        {
            var skin = store.Skin(id);
            if (skin?.Parts == null) return;
            int row = mount ? (int)WorldPaperdollView.Motion.Ride * 2 : 0;
            foreach (var part in skin.Parts)
            {
                var cell = part.Rows[part.Rows.Length > row ? row : 0][0];
                if (cell == null) continue;
                var sprite = mount ? store.Slice($"ui/collections/ride4x/{part.No}.png", ppu: 400) : null;
                if (!sprite) sprite = store.Cell(skin, part, row, 0, out _);
                if (sprite) pose[part.Pos] = (sprite, new Vector2(cell[4], -cell[5]),
                    sprite.rect.size * (100f / sprite.pixelsPerUnit));
            }
        }

        List<int> BuildPreviewOutfitIds(PlayerSaveProfile save, PaperdollCatalog catalog, BlindBoxPoolEntry entry)
        {
            var equipped = new List<int>(save.Paperdoll.EquippedClothIds);
            if (entry == null) return equipped;
            var ids = entry.Kind == BlindBoxRewardKind.Suit
                ? catalog.Suits.Find(s => s.SuitId == entry.TargetId)?.ItemIds
                : new[] { entry.TargetId };
            if (ids != null)
            {
                equipped.RemoveAll(old => ids.Any(id => PaperdollService.Conflicts(catalog, id, old, store.Skin)));
                equipped.AddRange(ids);
            }
            return equipped;
        }
    }
}
