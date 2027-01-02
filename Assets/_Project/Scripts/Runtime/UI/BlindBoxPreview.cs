using System.Collections.Generic;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.World;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    // All three views use the same fitted pose. Reuse the layers as the player browses.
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
            if (entry?.Kind == BlindBoxRewardKind.Mount || entry?.Kind == BlindBoxRewardKind.QiqiForm)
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
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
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
                layer.rectTransform.sizeDelta = part.size;
                layer.rectTransform.anchoredPosition = part.position;
                min = Vector2.Min(min, part.position - Vector2.up * part.size.y);
                max = Vector2.Max(max, part.position + Vector2.right * part.size.x);
            }
            for (; index < layers.Count; index++) layers[index].enabled = false;
            if (pose.Count == 0) return;
            var extent = max - min;
            float scale = Mathf.Min(area.width / extent.x, area.height / extent.y);
            group.localScale = new Vector3(scale, scale, 1);
            group.anchoredPosition = new Vector2(area.center.x, -area.center.y) - (min + max) * (.5f * scale);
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
