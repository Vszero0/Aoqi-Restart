using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public enum BlindBoxRewardKind
    {
        SingleItem = 0,
        Suit = 1,
        QiqiForm = 2,
        Mount = 3,
        UserCardSkin = 4
    }

    public enum BlindBoxRarity
    {
        Normal = 0,     // 蓝晶 · 常规单品
        Rare = 1,       // 紫曜 · 飞行翅膀 / 豪车 / 法阵
        Epic = 2,       // 幻彩流金 · 奇奇形态 / 典藏坐骑 / 形象卡皮肤
        Legendary = 3   // 极光圣金 · 今日完整套装大奖
    }

    [Serializable]
    public sealed class BlindBoxPoolEntry
    {
        [JsonProperty("boxIndex")] public int BoxIndex { get; set; }
        [JsonProperty("entryKey")] public string EntryKey { get; set; } = "";
        [JsonProperty("kind")] public BlindBoxRewardKind Kind { get; set; }
        [JsonProperty("targetId")] public int TargetId { get; set; }
        [JsonProperty("displayName")] public string DisplayName { get; set; } = "";
        [JsonProperty("subtitle")] public string Subtitle { get; set; } = "";
        [JsonProperty("rarity")] public BlindBoxRarity Rarity { get; set; }
        [JsonProperty("opened")] public bool Opened { get; set; }
    }

    [Serializable]
    public sealed class CosmeticBlindBoxSaveData
    {
        [JsonProperty("poolDate")] public string PoolDate { get; set; } = "";
        [JsonProperty("freeDrawUsed")] public bool FreeDrawUsed { get; set; }
        [JsonProperty("lockedEntryKey")] public string LockedEntryKey { get; set; } = "";
        [JsonProperty("lockedSourceDate")] public string LockedSourceDate { get; set; } = "";
        [JsonProperty("poolEntries")] public List<BlindBoxPoolEntry> PoolEntries { get; set; } = new();

        internal void Normalize()
        {
            PoolEntries ??= new List<BlindBoxPoolEntry>();
            PoolEntries.RemoveAll(e => e == null || string.IsNullOrEmpty(e.EntryKey));
            LockedEntryKey ??= "";
            LockedSourceDate ??= "";
            PoolDate ??= "";
        }
    }

    // Transient snapshot of the box and price shown before the player confirms.
    public sealed class BlindBoxDrawQuote
    {
        internal PlayerSaveProfile Owner { get; }
        internal string PoolDate { get; }
        internal string EntryKey { get; }
        internal int BoxIndex { get; }
        public int DiamondCost { get; }

        internal BlindBoxDrawQuote(PlayerSaveProfile save, BlindBoxPoolEntry entry)
        {
            Owner = save;
            PoolDate = save.CosmeticBlindBox.PoolDate;
            EntryKey = entry.EntryKey;
            BoxIndex = entry.BoxIndex;
            DiamondCost = CosmeticBlindBoxService.NextSingleDrawCost(save.CosmeticBlindBox);
        }
    }

    public sealed class BlindBoxDrawOutcome
    {
        public BlindBoxPoolEntry Entry { get; set; }
        public int DiamondCost { get; set; }
        public bool WasFree { get; set; }
        public List<int> NewlyUnlockedClothIds { get; set; } = new();
    }

    /// <summary>
    /// Nintendo Switch Sports-inspired finite no-duplicate daily cosmetic blind box (「潮流盲盒」):
    /// - Refreshes at local 00:00 independently per save slot (deterministic per save+date).
    /// - Up to 12 slots: 1 Legendary Complete Suit + 1 Epic Qiqi Form + 0..1 Epic Mount/CardSkin
    ///   + Pure Standalone items (suitId==0, never splintering unowned suits!).
    /// - 1 Free draw/day; 40 Diamonds per extra draw; draw-all empties the remaining pool.
    /// - Free lock of 1 unopened item to carry over into tomorrow's pool.
    /// </summary>
    public static class CosmeticBlindBoxService
    {
        public const int PoolCapacity = 12;
        public const int DrawCostDiamonds = 40;

        // Curated non-roster showcase mounts eligible for the Blind Box (never pet-linked mounts like Golden Dragon / Super Mengmeng!)
        static readonly HashSet<int> ShowcaseMountSkinIds = new()
        {
            100423, // 经典骑宠#423 (独立坐骑)
            100420, // 金猪志祥
            100421, // 银猪志祥
            100422, // 土猪志祥
            100607, // 星光萨摩
            101039, // 熊猫酒仙
            101102, // 流光天马
        };

        public static string EntryKeyOf(BlindBoxRewardKind kind, int targetId) => kind switch
        {
            BlindBoxRewardKind.Suit => $"suit:{targetId}",
            BlindBoxRewardKind.QiqiForm => $"qiqi:{targetId}",
            BlindBoxRewardKind.Mount => $"mount:{targetId}",
            BlindBoxRewardKind.UserCardSkin => $"skin:{targetId}",
            _ => $"item:{targetId}"
        };

        public static string LocalDateKey(DateTime localNow) =>
            localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public static TimeSpan TimeUntilMidnight(DateTime? nowOverride = null)
        {
            var now = nowOverride ?? DateTime.Now;
            var next = now.Date.AddDays(1);
            var span = next - now;
            return span < TimeSpan.Zero ? TimeSpan.Zero : span;
        }

        public static bool IsOwned(PlayerSaveProfile save, PaperdollCatalog catalog, BlindBoxRewardKind kind, int targetId)
        {
            if (save?.Paperdoll == null || catalog == null) return false;
            var pd = save.Paperdoll;
            switch (kind)
            {
                case BlindBoxRewardKind.Suit:
                    var suit = catalog.Suits.Find(s => s.SuitId == targetId);
                    return suit == null || suit.ItemIds == null || suit.ItemIds.Length == 0 ||
                           suit.ItemIds.All(pd.UnlockedClothIds.Contains);
                case BlindBoxRewardKind.SingleItem:
                    return pd.UnlockedClothIds.Contains(targetId);
                case BlindBoxRewardKind.QiqiForm:
                    return pd.UnlockedQiqiIds.Contains(targetId);
                case BlindBoxRewardKind.Mount:
                    return pd.UnlockedMountSkinIds.Contains(targetId);
                case BlindBoxRewardKind.UserCardSkin:
                    return pd.UnlockedUserCardSkinIds.Contains(targetId);
                default:
                    return false;
            }
        }

        public static CosmeticBlindBoxSaveData EnsureDailyPool(PlayerSaveProfile save, PaperdollCatalog catalog, DateTime? nowOverride = null)
        {
            if (save == null || catalog == null) return null;
            save.CosmeticBlindBox ??= new CosmeticBlindBoxSaveData();
            var data = save.CosmeticBlindBox;
            data.Normalize();

            var now = nowOverride ?? DateTime.Now;
            string today = LocalDateKey(now);

            if (!string.Equals(data.PoolDate, today, StringComparison.Ordinal))
            {
                string carryLock = !string.IsNullOrEmpty(data.LockedEntryKey) ? data.LockedEntryKey : "";
                data.PoolDate = today;
                data.FreeDrawUsed = false;
                data.LockedEntryKey = "";
                data.LockedSourceDate = "";
                data.PoolEntries = BuildDailyPool(save, catalog, today, carryLock);
            }
            else
            {
                // Sync any external unlocks (e.g. demo grant or pet capture) so opened state never contradicts ownership
                foreach (var e in data.PoolEntries)
                {
                    if (!e.Opened && IsOwned(save, catalog, e.Kind, e.TargetId))
                        e.Opened = true;
                }
                if (!string.IsNullOrEmpty(data.LockedEntryKey))
                {
                    var locked = data.PoolEntries.Find(e => string.Equals(e.EntryKey, data.LockedEntryKey, StringComparison.Ordinal));
                    if (locked == null || locked.Opened)
                    {
                        data.LockedEntryKey = "";
                        data.LockedSourceDate = "";
                    }
                }
            }
            return data;
        }

        static List<BlindBoxPoolEntry> BuildDailyPool(PlayerSaveProfile save, PaperdollCatalog catalog, string today, string carryLockKey)
        {
            var pd = save.Paperdoll;
            uint seed = ComputeSeed(save, today);
            var rng = new DeterministicRng(seed);

            // Identify all item IDs belonging to ANY suit so pure standalone items never splinter full suits!
            var suitItemIds = new HashSet<int>();
            foreach (var s in catalog.Suits)
            {
                if (s?.ItemIds == null) continue;
                foreach (int id in s.ItemIds) suitItemIds.Add(id);
            }

            // Gather unowned candidates by category
            var zeroOwnedSuits = new List<PaperdollSuitDef>();
            var partialOwnedSuits = new List<PaperdollSuitDef>();
            foreach (var s in catalog.Suits)
            {
                if (s == null || s.ItemIds == null || s.ItemIds.Length == 0) continue;
                int ownedCount = s.ItemIds.Count(pd.UnlockedClothIds.Contains);
                if (ownedCount >= s.ItemIds.Length) continue;
                if (ownedCount == 0) zeroOwnedSuits.Add(s);
                else partialOwnedSuits.Add(s);
            }

            var unownedQiqi = catalog.QiqiForms
                .Where(q => q != null && !pd.UnlockedQiqiIds.Contains(q.Id))
                .ToList();

            var unownedMounts = catalog.V1Mounts
                .Where(m => m != null && !m.AutoUnlockByPet && ShowcaseMountSkinIds.Contains(m.SkinId) && !pd.UnlockedMountSkinIds.Contains(m.SkinId))
                .ToList();

            var unownedStandalone = catalog.Items
                .Where(i => i != null && !i.IsBase && i.Id != 9 && !suitItemIds.Contains(i.Id) && !pd.UnlockedClothIds.Contains(i.Id))
                .ToList();

            var picked = new List<BlindBoxPoolEntry>(PoolCapacity);
            var usedKeys = new HashSet<string>(StringComparer.Ordinal);
            bool hasSuit = false, hasQiqi = false, hasMount = false;

            bool TryAdd(BlindBoxPoolEntry entry)
            {
                if (entry == null || picked.Count >= PoolCapacity || !usedKeys.Add(entry.EntryKey))
                    return false;
                picked.Add(entry);
                if (entry.Kind == BlindBoxRewardKind.Suit) hasSuit = true;
                else if (entry.Kind == BlindBoxRewardKind.QiqiForm) hasQiqi = true;
                else if (entry.Kind == BlindBoxRewardKind.Mount) hasMount = true;
                return true;
            }

            // 1. Honor yesterday's carried lock first (if still unowned!)
            if (!string.IsNullOrEmpty(carryLockKey))
            {
                var carried = ResolveEntryByKey(save, catalog, carryLockKey);
                if (carried != null && !IsOwned(save, catalog, carried.Kind, carried.TargetId))
                    TryAdd(carried);
            }

            // 2. Guaranteed 1 Complete Suit Grand Prize (prefer completely unowned suits first)
            if (!hasSuit)
            {
                var suitPool = zeroOwnedSuits.Count > 0 ? zeroOwnedSuits : partialOwnedSuits;
                if (suitPool.Count > 0)
                {
                    var s = suitPool[rng.NextInt(suitPool.Count)];
                    TryAdd(CreateSuitEntry(s));
                }
            }

            // 3. Guaranteed 1 Qiqi Form (until all 10 collected)
            if (!hasQiqi && unownedQiqi.Count > 0)
            {
                var q = unownedQiqi[rng.NextInt(unownedQiqi.Count)];
                TryAdd(CreateQiqiEntry(q));
            }

            // 4. 0..1 Showcase Mount (55% daily appearance rate while unowned mounts remain)
            if (!hasMount && unownedMounts.Count > 0 && rng.NextInt(100) < 55)
            {
                var m = unownedMounts[rng.NextInt(unownedMounts.Count)];
                TryAdd(CreateMountEntry(m));
            }

            // 5. Fill remaining slots with pure standalone items (prefer mixing Rare wings/cars/circles + Normal pieces)
            var rareStandalone = unownedStandalone.Where(IsRareStandalone).ToList();
            var normalStandalone = unownedStandalone.Where(i => !IsRareStandalone(i)).ToList();
            rng.Shuffle(rareStandalone);
            rng.Shuffle(normalStandalone);

            // Guarantee up to 2..3 Rare standalone slots (wings / luxury cars / magic circles) if available
            int rareQuota = Math.Min(3, rareStandalone.Count);
            for (int i = 0; i < rareQuota && picked.Count < PoolCapacity; i++)
                TryAdd(CreateSingleEntry(rareStandalone[i]));

            // Fill with Normal standalone items
            for (int i = 0; i < normalStandalone.Count && picked.Count < PoolCapacity; i++)
                TryAdd(CreateSingleEntry(normalStandalone[i]));

            // Overflow fallback: remaining Rare standalone, then remaining unowned Qiqi/Mounts/Suits if standalone ran dry
            for (int i = rareQuota; i < rareStandalone.Count && picked.Count < PoolCapacity; i++)
                TryAdd(CreateSingleEntry(rareStandalone[i]));
            foreach (var q in unownedQiqi)
                if (picked.Count < PoolCapacity) TryAdd(CreateQiqiEntry(q));
            foreach (var m in unownedMounts)
                if (picked.Count < PoolCapacity) TryAdd(CreateMountEntry(m));
            foreach (var s in zeroOwnedSuits.Concat(partialOwnedSuits))
                if (picked.Count < PoolCapacity) TryAdd(CreateSuitEntry(s));

            // Sort display list by rarity descending (Grand Prize Suit first -> Epic -> Rare -> Normal)
            picked = picked
                .OrderByDescending(e => (int)e.Rarity)
                .ThenBy(e => (int)e.Kind)
                .ThenBy(e => e.TargetId)
                .ToList();

            // Independently shuffle BoxIndex (0..N-1) so center mystery boxes have genuine surprise!
            var boxOrder = Enumerable.Range(0, picked.Count).ToList();
            rng.Shuffle(boxOrder);
            for (int i = 0; i < picked.Count; i++)
                picked[i].BoxIndex = boxOrder[i];

            return picked;
        }

        static bool IsRareStandalone(PaperdollItemDef item) =>
            item != null && (item.CanFly || item.AvatarType == 9 || item.AvatarType == 10 || item.AvatarType == 14);

        static BlindBoxPoolEntry CreateSuitEntry(PaperdollSuitDef s) => new()
        {
            EntryKey = EntryKeyOf(BlindBoxRewardKind.Suit, s.SuitId),
            Kind = BlindBoxRewardKind.Suit,
            TargetId = s.SuitId,
            DisplayName = s.Name,
            Subtitle = s.CanFly ? $"完整飞行套装 · {s.ItemIds.Length}件" : $"今日大奖套装 · {s.ItemIds.Length}件",
            Rarity = BlindBoxRarity.Legendary
        };

        static BlindBoxPoolEntry CreateQiqiEntry(PaperdollQiqiDef q) => new()
        {
            EntryKey = EntryKeyOf(BlindBoxRewardKind.QiqiForm, q.Id),
            Kind = BlindBoxRewardKind.QiqiForm,
            TargetId = q.Id,
            DisplayName = q.Name,
            Subtitle = "典藏奇奇形态",
            Rarity = BlindBoxRarity.Epic
        };

        static BlindBoxPoolEntry CreateMountEntry(PaperdollMountDef m) => new()
        {
            EntryKey = EntryKeyOf(BlindBoxRewardKind.Mount, m.SkinId),
            Kind = BlindBoxRewardKind.Mount,
            TargetId = m.SkinId,
            DisplayName = m.Name,
            Subtitle = "典藏经典坐骑",
            Rarity = BlindBoxRarity.Epic
        };

        static BlindBoxPoolEntry CreateSingleEntry(PaperdollItemDef item) => new()
        {
            EntryKey = EntryKeyOf(BlindBoxRewardKind.SingleItem, item.Id),
            Kind = BlindBoxRewardKind.SingleItem,
            TargetId = item.Id,
            DisplayName = item.Name,
            Subtitle = string.IsNullOrEmpty(item.AvatarTypeName) ? "时尚单品" : item.AvatarTypeName,
            Rarity = IsRareStandalone(item) ? BlindBoxRarity.Rare : BlindBoxRarity.Normal
        };

        static BlindBoxPoolEntry ResolveEntryByKey(PlayerSaveProfile save, PaperdollCatalog catalog, string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            int sep = key.IndexOf(':');
            if (sep <= 0 || !int.TryParse(key.Substring(sep + 1), out int id)) return null;
            string prefix = key.Substring(0, sep);
            switch (prefix)
            {
                case "suit":
                    var s = catalog.Suits.Find(x => x.SuitId == id);
                    return s != null ? CreateSuitEntry(s) : null;
                case "qiqi":
                    var q = catalog.QiqiForms.Find(x => x.Id == id);
                    return q != null ? CreateQiqiEntry(q) : null;
                case "mount":
                    var m = catalog.V1Mounts.Find(x => x.SkinId == id);
                    return m != null ? CreateMountEntry(m) : null;
                case "item":
                    var it = catalog.Items.Find(x => x.Id == id && !x.IsBase);
                    return it != null ? CreateSingleEntry(it) : null;
                default:
                    return null;
            }
        }

        public static int RemainingUnopenedCount(CosmeticBlindBoxSaveData data) =>
            data?.PoolEntries?.Count(e => !e.Opened) ?? 0;

        public static int NextSingleDrawCost(CosmeticBlindBoxSaveData data) =>
            data == null || RemainingUnopenedCount(data) <= 0 ? 0 : (data.FreeDrawUsed ? DrawCostDiamonds : 0);

        public static int DrawAllCost(CosmeticBlindBoxSaveData data)
        {
            int rem = RemainingUnopenedCount(data);
            if (rem <= 0 || data == null) return 0;
            int paid = data.FreeDrawUsed ? rem : Math.Max(0, rem - 1);
            return paid * DrawCostDiamonds;
        }

        public static bool CanFreeDrawToday(PlayerSaveProfile save, PaperdollCatalog catalog, DateTime? nowOverride = null)
        {
            var data = EnsureDailyPool(save, catalog, nowOverride);
            return data != null && !data.FreeDrawUsed && RemainingUnopenedCount(data) > 0;
        }

        public static bool TryToggleLock(PlayerSaveProfile save, PaperdollCatalog catalog, string entryKey,
            out bool isNowLocked, out string error, DateTime? nowOverride = null)
        {
            isNowLocked = false;
            error = "";
            var data = EnsureDailyPool(save, catalog, nowOverride);
            if (data == null || string.IsNullOrEmpty(entryKey))
            {
                error = "无效的奖励条目。";
                return false;
            }
            var entry = data.PoolEntries.Find(e => string.Equals(e.EntryKey, entryKey, StringComparison.Ordinal));
            if (entry == null)
            {
                error = "该奖励不在今日盲盒奖池内。";
                return false;
            }
            if (entry.Opened)
            {
                error = "已获得的奖励无需保留至明日。";
                return false;
            }
            if (string.Equals(data.LockedEntryKey, entryKey, StringComparison.Ordinal))
            {
                data.LockedEntryKey = "";
                data.LockedSourceDate = "";
                isNowLocked = false;
                return true;
            }
            data.LockedEntryKey = entryKey;
            data.LockedSourceDate = data.PoolDate;
            isNowLocked = true;
            return true;
        }

        public static BlindBoxDrawQuote QuoteBox(PlayerSaveProfile save, int boxIndex)
        {
            if (boxIndex < 0) return null;
            var entry = save?.CosmeticBlindBox?.PoolEntries?.Find(e => e.BoxIndex == boxIndex && !e.Opened);
            return entry == null ? null : new BlindBoxDrawQuote(save, entry);
        }

        public static bool TryOpenBox(PlayerSaveProfile save, PaperdollCatalog catalog, BlindBoxDrawQuote quote,
            out BlindBoxDrawOutcome outcome, out string error, DateTime? nowOverride = null)
        {
            outcome = null;
            error = "";
            var now = nowOverride ?? DateTime.Now;
            if (quote == null)
            {
                error = "请先选择一个盲盒";
                return false;
            }
            if (save != quote.Owner || quote.PoolDate != LocalDateKey(now))
            {
                error = "奖池已刷新，请重新选择盲盒";
                return false;
            }
            // Refreshing the pool can clear carry-over locks. Reject stale quotes without mutating it.
            var data = save.CosmeticBlindBox;
            var target = data?.PoolEntries?.Find(e => e.BoxIndex == quote.BoxIndex && e.EntryKey == quote.EntryKey);
            if (target == null || target.Opened || data.PoolDate != quote.PoolDate
                || NextSingleDrawCost(data) != quote.DiamondCost || catalog == null
                || IsOwned(save, catalog, target.Kind, target.TargetId))
            {
                error = "盲盒或价格已更新，请重新确认";
                return false;
            }

            int cost = quote.DiamondCost;
            bool isFree = cost == 0;
            if (cost > 0 && save.GetCurrency(CurrencyIds.Diamond) < cost)
            {
                error = $"钻石不足（需 {cost} 钻石，当前 {save.GetCurrency(CurrencyIds.Diamond)}）。可前往【钻石任务】轻松获取钻石！";
                return false;
            }

            if (cost > 0) save.AddCurrency(CurrencyIds.Diamond, -cost);
            if (isFree) data.FreeDrawUsed = true;

            outcome = UnlockAndMarkOpened(save, catalog, data, target, cost, isFree);
            DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.StyleOrBlindBox, 1, now);
            return true;
        }

        public static bool TryOpenAllRemaining(PlayerSaveProfile save, PaperdollCatalog catalog,
            out List<BlindBoxDrawOutcome> outcomes, out int totalCost, out string error, DateTime? nowOverride = null)
        {
            outcomes = new List<BlindBoxDrawOutcome>();
            totalCost = 0;
            error = "";
            var data = EnsureDailyPool(save, catalog, nowOverride);
            if (data == null)
            {
                error = "潮流盲盒数据未就绪。";
                return false;
            }

            var unopened = data.PoolEntries.Where(e => !e.Opened).OrderBy(e => e.BoxIndex).ToList();
            if (unopened.Count == 0)
            {
                error = "今日奖池已全部抽完！";
                return false;
            }

            totalCost = DrawAllCost(data);
            if (totalCost > 0 && save.GetCurrency(CurrencyIds.Diamond) < totalCost)
            {
                error = $"全部开启共需 {totalCost} 钻石（当前 {save.GetCurrency(CurrencyIds.Diamond)}）。可先单抽或前往【钻石任务】赚取钻石！";
                return false;
            }

            if (totalCost > 0) save.AddCurrency(CurrencyIds.Diamond, -totalCost);
            bool usedFreeOnFirst = !data.FreeDrawUsed;
            data.FreeDrawUsed = true;

            for (int i = 0; i < unopened.Count; i++)
            {
                bool free = usedFreeOnFirst && i == 0;
                int itemCost = free ? 0 : DrawCostDiamonds;
                outcomes.Add(UnlockAndMarkOpened(save, catalog, data, unopened[i], itemCost, free));
            }
            // Sort outcomes so highest rarity lands with maximum impact in the reveal carousel
            outcomes = outcomes.OrderByDescending(o => (int)o.Entry.Rarity).ThenBy(o => o.Entry.BoxIndex).ToList();
            DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.StyleOrBlindBox, 1, nowOverride);
            return true;
        }

        static BlindBoxDrawOutcome UnlockAndMarkOpened(PlayerSaveProfile save, PaperdollCatalog catalog,
            CosmeticBlindBoxSaveData data, BlindBoxPoolEntry target, int cost, bool wasFree)
        {
            target.Opened = true;
            if (string.Equals(data.LockedEntryKey, target.EntryKey, StringComparison.Ordinal))
            {
                data.LockedEntryKey = "";
                data.LockedSourceDate = "";
            }

            var newlyUnlocked = new List<int>();
            var pd = save.Paperdoll;
            switch (target.Kind)
            {
                case BlindBoxRewardKind.Suit:
                    var suit = catalog.Suits.Find(s => s.SuitId == target.TargetId);
                    if (suit?.ItemIds != null)
                    {
                        foreach (int id in suit.ItemIds)
                        {
                            if (!pd.UnlockedClothIds.Contains(id))
                            {
                                pd.UnlockedClothIds.Add(id);
                                newlyUnlocked.Add(id);
                            }
                        }
                    }
                    break;
                case BlindBoxRewardKind.SingleItem:
                    if (!pd.UnlockedClothIds.Contains(target.TargetId))
                    {
                        pd.UnlockedClothIds.Add(target.TargetId);
                        newlyUnlocked.Add(target.TargetId);
                    }
                    break;
                case BlindBoxRewardKind.QiqiForm:
                    if (!pd.UnlockedQiqiIds.Contains(target.TargetId))
                        pd.UnlockedQiqiIds.Add(target.TargetId);
                    break;
                case BlindBoxRewardKind.Mount:
                    if (!pd.UnlockedMountSkinIds.Contains(target.TargetId))
                        pd.UnlockedMountSkinIds.Add(target.TargetId);
                    break;
                case BlindBoxRewardKind.UserCardSkin:
                    if (!pd.UnlockedUserCardSkinIds.Contains(target.TargetId))
                        pd.UnlockedUserCardSkinIds.Add(target.TargetId);
                    break;
            }

            return new BlindBoxDrawOutcome
            {
                Entry = target,
                DiamondCost = cost,
                WasFree = wasFree,
                NewlyUnlockedClothIds = newlyUnlocked
            };
        }

        // The draw already granted these items. A suit occupies one reveal card, but its
        // receipt lists each newly unlocked piece, even if the suit was partially owned.
        public static List<BlindBoxPoolEntry> BuildReceipt(PaperdollCatalog catalog, IReadOnlyList<BlindBoxDrawOutcome> draws)
        {
            var items = new List<BlindBoxPoolEntry>();
            foreach (var draw in draws)
            {
                if (draw.Entry.Kind != BlindBoxRewardKind.Suit)
                {
                    items.Add(draw.Entry);
                    continue;
                }
                foreach (int id in draw.NewlyUnlockedClothIds)
                {
                    var def = catalog.Items.Find(item => item.Id == id);
                    var piece = CreateSingleEntry(def ?? new PaperdollItemDef { Id = id });
                    if (string.IsNullOrWhiteSpace(piece.DisplayName)) piece.DisplayName = $"装扮 {id}";
                    piece.Rarity = draw.Entry.Rarity;
                    if (!string.IsNullOrWhiteSpace(draw.Entry.DisplayName))
                        piece.Subtitle = draw.Entry.DisplayName + " · " + piece.Subtitle;
                    items.Add(piece);
                }
            }
            return items;
        }

        public static bool TryEquipOutcome(PlayerSaveProfile save, PaperdollCatalog catalog,
            BlindBoxPoolEntry entry, Func<int, PaperdollSkinMeta> skinResolver = null)
        {
            if (save == null || catalog == null || entry == null) return false;
            switch (entry.Kind)
            {
                case BlindBoxRewardKind.Suit:
                    return PaperdollService.EquipSuit(save, catalog, entry.TargetId, skinResolver);
                case BlindBoxRewardKind.SingleItem:
                    if (save.Paperdoll.EquippedClothIds.Contains(entry.TargetId)) return true;
                    return PaperdollService.ToggleEquipCloth(save, catalog, entry.TargetId, skinResolver);
                case BlindBoxRewardKind.QiqiForm:
                    return PaperdollService.TrySetQiqi(save, catalog, entry.TargetId);
                case BlindBoxRewardKind.Mount:
                    return PaperdollService.TrySetMount(save, catalog, entry.TargetId, out _);
                case BlindBoxRewardKind.UserCardSkin:
                    return PaperdollService.TrySetUserCardSkin(save, entry.TargetId, out _);
                default:
                    return false;
            }
        }

        static uint ComputeSeed(PlayerSaveProfile save, string today)
        {
            string raw = $"aoqi_bb_v1|{save.SlotIndex}|{save.CreatedUtc}|{today}";
            uint h = 2166136261u;
            foreach (char c in raw)
            {
                h ^= c;
                h *= 16777619u;
            }
            return h == 0 ? 0x9E3779B9u : h;
        }

        sealed class DeterministicRng
        {
            uint state;
            public DeterministicRng(uint seed) => state = seed == 0 ? 0x9E3779B9u : seed;
            public uint NextUInt()
            {
                uint x = state;
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
                state = x;
                return x;
            }
            public int NextInt(int maxExclusive) => maxExclusive <= 1 ? 0 : (int)(NextUInt() % (uint)maxExclusive);
            public void Shuffle<T>(IList<T> list)
            {
                for (int i = list.Count - 1; i > 0; i--)
                {
                    int j = NextInt(i + 1);
                    var tmp = list[i];
                    list[i] = list[j];
                    list[j] = tmp;
                }
            }
        }
    }
}
