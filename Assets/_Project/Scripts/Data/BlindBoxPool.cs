using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Aoqi.Data
{
    public sealed class BlindBoxDecorDef
    {
        public BlindBoxRewardKind Kind;
        public int Id;
        public string Name, PreviewPath;
    }

    public static partial class CosmeticBlindBoxService
    {
        public const int FeaturedCount = 2;
        public const int LegendaryInterval = 7;
        const int LegendaryChancePercent = 12;

        public static string RoleName(BlindBoxRole role) => role switch
        {
            BlindBoxRole.Grand => "今日大奖",
            BlindBoxRole.Featured => "今日精选",
            BlindBoxRole.Extra => "特别收藏",
            _ => "日常好物"
        };

        public static string RarityName(BlindBoxRarity rarity) => rarity switch
        {
            BlindBoxRarity.Legendary => "传说",
            BlindBoxRarity.Epic => "史诗",
            BlindBoxRarity.Rare => "稀有",
            _ => "普通"
        };

        public static Dictionary<string, BlindBoxRarity> ReadRarities(string json) =>
            StrictJson.Read(json).ToObject<Dictionary<string, BlindBoxRarity>>();

        public static bool IsCollectionComplete(PlayerSaveProfile save, PaperdollCatalog catalog) =>
            Candidates(catalog).All(e => IsOwned(save, catalog, e.Kind, e.TargetId));

        static IEnumerable<BlindBoxPoolEntry> Candidates(PaperdollCatalog catalog)
        {
            var parts = new HashSet<int>();
            foreach (var suit in catalog.Suits)
            {
                if (suit?.ItemIds == null || suit.ItemIds.Length == 0) continue;
                parts.UnionWith(suit.ItemIds);
                yield return CreateSuitEntry(suit);
            }
            foreach (var item in catalog.Items)
                if (item != null && !item.IsBase && item.Id != 9 && !parts.Contains(item.Id))
                    yield return CreateSingleEntry(item);
            foreach (var q in catalog.QiqiForms)
                if (q != null && q.Id != 30001) yield return CreateQiqiEntry(q);
            foreach (var mount in catalog.V1Mounts)
                if (mount != null && !mount.IsPetMount && !mount.AutoUnlockByPet) yield return CreateMountEntry(mount);
            foreach (var d in catalog.Decorations)
            {
                if (d.Id <= 1) continue;
                string label = d.Kind switch
                {
                    BlindBoxRewardKind.UserCardSkin when d.Id <= 7 => "人物面板皮肤",
                    BlindBoxRewardKind.LoadingPoster => "战前加载海报",
                    BlindBoxRewardKind.BattleBackground => "战斗场地背景",
                    _ => null
                };
                if (label == null) continue;
                yield return new BlindBoxPoolEntry
                {
                    EntryKey = EntryKeyOf(d.Kind, d.Id), Kind = d.Kind, TargetId = d.Id,
                    DisplayName = d.Name, Subtitle = label,
                    Rarity = d.Kind == BlindBoxRewardKind.UserCardSkin ? BlindBoxRarity.Epic : BlindBoxRarity.Rare
                };
            }
        }

        static List<BlindBoxPoolEntry> BuildDailyPool(PlayerSaveProfile save, PaperdollCatalog catalog, DateTime today)
        {
            var data = save.CosmeticBlindBox;
            var rng = new DeterministicRng(ComputeSeed(save, LocalDateKey(today)));
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var available = new List<BlindBoxPoolEntry>();
            foreach (var entry in Candidates(catalog))
            {
                if (!keys.Add(entry.EntryKey) || IsOwned(save, catalog, entry.Kind, entry.TargetId)) continue;
                if (catalog.BlindBoxRarities.TryGetValue(entry.EntryKey, out var rarity)) entry.Rarity = rarity;
                available.Add(entry);
            }
            rng.Shuffle(available);
            var picked = new List<BlindBoxPoolEntry>(PoolCapacity);
            var carried = available.Find(e => e.EntryKey == data.LockedEntryKey);
            var previous = data.PoolEntries.Find(e => e.Role == BlindBoxRole.Grand);
            int elapsed = DateTime.TryParseExact(data.PoolDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var last) ? Math.Max(0, (today - last).Days) : 1;
            int drought = data.DaysWithoutLegendary + elapsed;

            void Pick(BlindBoxPoolEntry prize, BlindBoxRole role)
            {
                if (prize == null || !available.Remove(prize)) return;
                prize.Role = role;
                picked.Add(prize);
            }

            // A carried legendary takes today's top slot. An epic can move to featured
            // so that keeping it cannot postpone a guaranteed legendary.
            bool gold = carried?.Rarity == BlindBoxRarity.Legendary ||
                (available.Exists(e => e.Rarity == BlindBoxRarity.Legendary) &&
                 (drought >= LegendaryInterval || !available.Exists(e => e.Rarity == BlindBoxRarity.Epic)
                  || rng.NextInt(100) < LegendaryChancePercent));
            var tier = gold ? BlindBoxRarity.Legendary : BlindBoxRarity.Epic;
            var grand = available.Where(e => e.Rarity == tier)
                .OrderBy(e => e.Kind == previous?.Kind)
                .ThenBy(e => e.EntryKey == previous?.EntryKey)
                .ThenBy(e => e.Kind == BlindBoxRewardKind.Suit &&
                    catalog.Suits.Find(s => s.SuitId == e.TargetId).ItemIds.Any(save.Paperdoll.UnlockedClothIds.Contains))
                .FirstOrDefault();
            if (carried?.Rarity == BlindBoxRarity.Legendary) grand = carried;
            Pick(grand, BlindBoxRole.Grand);
            data.DaysWithoutLegendary = gold ? 0 : Math.Min(LegendaryInterval - 1, drought);

            bool Daily(BlindBoxPoolEntry e) => e.Kind == BlindBoxRewardKind.SingleItem && e.Rarity <= BlindBoxRarity.Rare;
            if (carried != null && carried != grand)
                Pick(carried, Daily(carried) ? BlindBoxRole.Daily : BlindBoxRole.Featured);

            // Prefer distinct categories and leave enough low-tier singles for nine daily slots.
            while (picked.Count(e => e.Role == BlindBoxRole.Featured) < FeaturedCount)
            {
                bool spareSingle = available.Count(Daily) + picked.Count(Daily) > PoolCapacity - 1 - FeaturedCount;
                var next = available.Where(e => e.Rarity is BlindBoxRarity.Rare or BlindBoxRarity.Epic)
                    .OrderBy(e => !spareSingle && Daily(e))
                    .ThenBy(e => picked.Any(p => p.Kind == e.Kind))
                    .FirstOrDefault();
                if (next == null) break;
                Pick(next, BlindBoxRole.Featured);
            }

            // Exhaustion can leave fewer than three headliners or fewer than nine singles.
            // Keep actual rarity; never invent a jackpot or split a suit to fill the grid.
            foreach (var entry in available.OrderBy(e => Daily(e) ? 0 : 1).ThenBy(e => Daily(e) ? 0 : (int)e.Rarity).ToArray())
            {
                if (picked.Count >= PoolCapacity) break;
                Pick(entry, Daily(entry) ? BlindBoxRole.Daily : BlindBoxRole.Extra);
            }

            picked = picked.OrderBy(e => e.Role switch
            {
                BlindBoxRole.Grand => 0, BlindBoxRole.Featured => 1, _ => 2
            }).ThenByDescending(e => e.Rarity).ToList();
            var order = Enumerable.Range(0, picked.Count).ToList();
            rng.Shuffle(order);
            for (int i = 0; i < picked.Count; i++) picked[i].BoxIndex = order[i];
            return picked;
        }
    }
}
