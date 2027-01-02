using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using NUnit.Framework;
using static Aoqi.Data.CosmeticBlindBoxService;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class BlindBoxPoolTests
    {
        static readonly DateTime Start = new(2027, 1, 1);
        static PlayerSaveProfile Save()
        {
            var save = PlayerSaveProfile.CreateNew(1, "抽奖测试");
            save.CreatedUtc = "2027-01-01";
            return save;
        }

        static PaperdollCatalog Stock()
        {
            var c = new PaperdollCatalog
            {
                Suits = { new() { SuitId = 6, ItemIds = new[] { 501, 502 }, CanFly = true } },
                QiqiForms = { new() { Id = 30102 }, new() { Id = 30002 } },
                V1Mounts =
                {
                    new() { SkinId = 100420, OfficialPetId = 420 },
                    new() { SkinId = 100423, OfficialPetId = 423 }
                },
                Decorations =
                {
                    new() { Kind = BlindBoxRewardKind.LoadingPoster, Id = 2 },
                    new() { Kind = BlindBoxRewardKind.BattleBackground, Id = 2 },
                    new() { Kind = BlindBoxRewardKind.UserCardSkin, Id = 2 }
                },
                BlindBoxRarities = { ["poster:2"] = BlindBoxRarity.Legendary }
            };
            for (int i = 0; i < 18; i++)
                c.Items.Add(new PaperdollItemDef { Id = 100 + i, CanFly = i < 4 });
            return c;
        }

        [Test]
        public void SevenDayGuaranteePersistsAndDoesNotAffectDrawPricesOrPositions()
        {
            var c = Stock();
            var save = Save();
            int dry = 0;
            BlindBoxPoolEntry last = null;
            for (int i = 0; i < 70; i++)
            {
                var day = Start.AddDays(i);
                var pool = EnsureDailyPool(save, c, day);
                var entries = pool.PoolEntries;
                Assert.AreEqual(12, entries.Count);
                Assert.AreEqual(440, DrawAllCost(pool));
                CollectionAssert.AreEquivalent(Enumerable.Range(0, 12), entries.Select(e => e.BoxIndex));
                Assert.AreEqual(12, entries.Select(e => e.EntryKey).Distinct().Count());
                Assert.IsFalse(entries.Any(e => e.TargetId == 100420));
                var grand = entries.Single(e => e.Role == BlindBoxRole.Grand);
                Assert.AreSame(grand, entries[0]);
                Assert.AreNotEqual(last?.Kind, grand.Kind);
                last = grand;
                Assert.IsTrue(grand.Rarity >= BlindBoxRarity.Epic);
                Assert.IsTrue(entries.Skip(1).Take(2).All(e => e.Role == BlindBoxRole.Featured &&
                    e.Rarity is BlindBoxRarity.Rare or BlindBoxRarity.Epic));
                Assert.IsTrue(entries.Skip(3).All(e => e.Role == BlindBoxRole.Daily &&
                    e.Rarity <= BlindBoxRarity.Rare && e.Kind == BlindBoxRewardKind.SingleItem));
                dry = grand.Rarity == BlindBoxRarity.Legendary ? 0 : dry + 1;
                Assert.Less(dry, 7);
                save = PlayerSaveProfile.FromJson(save.ToJson());
                Assert.AreEqual(dry, EnsureDailyPool(save, c, day).DaysWithoutLegendary);
            }
        }

        [Test]
        public void CarriedEpicMovesToFeaturedOnGuaranteedDayAndSkippedDatesCount()
        {
            var c = Stock();
            var save = Save();
            var pool = EnsureDailyPool(save, c, Start);
            var epic = pool.PoolEntries.First(e => e.Rarity == BlindBoxRarity.Epic);
            Assert.IsTrue(TryToggleLock(save, c, epic.EntryKey, out _, out _, Start));
            pool = EnsureDailyPool(save, c, Start.AddDays(7));
            Assert.AreEqual(BlindBoxRarity.Legendary, pool.PoolEntries[0].Rarity);
            Assert.AreEqual(BlindBoxRole.Featured, pool.PoolEntries.Single(e => e.EntryKey == epic.EntryKey).Role);
            Assert.AreEqual(0, pool.DaysWithoutLegendary);
            Assert.IsEmpty(pool.LockedEntryKey);
        }

        [Test]
        public void LegacyPoolKeepsIndicesAndFreeDrawStateUntilLocalMidnight()
        {
            var save = Save();
            var c = Stock();
            save.CosmeticBlindBox = new CosmeticBlindBoxSaveData
            {
                PoolDate = LocalDateKey(Start), FreeDrawUsed = true,
                LockedEntryKey = "suit:6", LockedSourceDate = LocalDateKey(Start),
                PoolEntries =
                {
                    new() { EntryKey = "suit:6", Kind = BlindBoxRewardKind.Suit, TargetId = 6,
                        Rarity = BlindBoxRarity.Legendary, BoxIndex = 1 },
                    new() { EntryKey = "item:103", TargetId = 103, BoxIndex = 0, Opened = true }
                }
            };
            save.Paperdoll.UnlockedClothIds.Add(103);
            var midnight = Start.AddDays(1);
            var pool = EnsureDailyPool(save, c, midnight.AddSeconds(-1));
            Assert.AreEqual(2, pool.PoolEntries.Count);
            Assert.AreEqual("suit:6", pool.LockedEntryKey);
            Assert.AreEqual(BlindBoxRole.Grand, pool.PoolEntries[0].Role);
            Assert.IsNull(QuoteBox(save, 0));
            var oldQuote = QuoteBox(save, 1);
            Assert.AreEqual(40, oldQuote.DiamondCost);
            save = PlayerSaveProfile.FromJson(save.ToJson());
            pool = EnsureDailyPool(save, c, midnight);
            Assert.AreEqual(12, pool.PoolEntries.Count);
            Assert.AreEqual("suit:6", pool.PoolEntries[0].EntryKey);
            Assert.IsFalse(pool.PoolEntries.Any(e => e.EntryKey == "item:103"));
            Assert.IsEmpty(pool.LockedEntryKey);
            Assert.AreEqual(0, NextSingleDrawCost(pool));
        }

        [Test]
        public void BattleDecorIsOwnedPerSaveAndCannotBeEquippedEarly()
        {
            var c = Stock();
            c.Items.Clear();
            var save = Save();
            var pd = save.Paperdoll;
            Assert.IsFalse(pd.TryEquipBattleDecor(BlindBoxRewardKind.LoadingPoster, 2));
            Assert.IsFalse(pd.TryEquipBattleDecor(BlindBoxRewardKind.BattleBackground, 2));
            save.AddCurrency(CurrencyIds.Diamond, 1000);
            Assert.IsTrue(TryOpenAllRemaining(save, c, out var outcomes, out int cost, out _, Start));
            Assert.AreEqual(7, outcomes.Count);
            Assert.AreEqual(240, cost);
            Assert.AreEqual(1, pd.ActivePosterId);
            Assert.AreEqual(1, pd.ActiveBackgroundId);
            foreach (var result in outcomes.Where(o => o.Entry.Kind >= BlindBoxRewardKind.UserCardSkin))
                Assert.IsTrue(TryEquipOutcome(save, c, result.Entry));
            var loaded = PlayerSaveProfile.FromJson(save.ToJson()).Paperdoll;
            Assert.AreEqual(2, loaded.ActivePosterId);
            Assert.AreEqual(2, loaded.ActiveBackgroundId);
            Assert.AreEqual(2, loaded.ActiveUserCardSkinId);
            Assert.IsFalse(Save().Paperdoll.UnlockedPosterIds.Contains(2));
            Assert.IsTrue(IsCollectionComplete(save, c));
            Assert.AreEqual(0, EnsureDailyPool(save, c, Start.AddDays(1)).PoolEntries.Count);
        }

        [Test]
        public void LegacyBattleChoicesImportOnceAndNewSlotsStartWithDefaults()
        {
            var old = PlayerSaveProfile.FromJson("{}");
            old.Paperdoll.ImportBattleDecor(8, 21);
            var pd = PlayerSaveProfile.FromJson(old.ToJson()).Paperdoll;
            pd.ImportBattleDecor(5, 7);
            Assert.AreEqual(8, pd.ActivePosterId);
            Assert.AreEqual(21, pd.ActiveBackgroundId);
            CollectionAssert.AreEquivalent(new[] { 1, 8 }, pd.UnlockedPosterIds);
            CollectionAssert.AreEquivalent(new[] { 1, 21 }, pd.UnlockedBackgroundIds);
            var fresh = Save().Paperdoll;
            fresh.ImportBattleDecor(8, 21);
            CollectionAssert.AreEqual(new[] { 1 }, fresh.UnlockedPosterIds);
            CollectionAssert.AreEqual(new[] { 1 }, fresh.UnlockedBackgroundIds);
        }

        [Test]
        public void MissingPackDoesNotConsumeADrawAndLowStockNeverInventsAGrandPrize()
        {
            var c = new PaperdollCatalog
            {
                Decorations = { new() { Kind = BlindBoxRewardKind.LoadingPoster, Id = 2 } },
                Items = { new() { Id = 500 } }
            };
            var save = Save();
            save.AddCurrency(CurrencyIds.Diamond, 40);
            var pool = EnsureDailyPool(save, c, Start);
            Assert.AreEqual(2, pool.PoolEntries.Count);
            Assert.IsFalse(pool.PoolEntries.Any(e => e.Role == BlindBoxRole.Grand));
            var quote = QuoteBox(save, pool.PoolEntries.Single(e => e.EntryKey == "poster:2").BoxIndex);
            c.Decorations.Clear();
            Assert.IsFalse(TryOpenBox(save, c, quote, out _, out _, Start));
            Assert.IsFalse(TryOpenAllRemaining(save, c, out _, out _, out _, Start));
            Assert.AreEqual(40, save.GetCurrency(CurrencyIds.Diamond));
            Assert.IsFalse(pool.FreeDrawUsed);
            Assert.AreEqual(2, RemainingUnopenedCount(pool));
        }

        [Test]
        public void InstalledCatalogAndQualityTableCanBeCollectedWithoutPayingForDuplicates()
        {
            var config = ReadRarities(File.ReadAllText("Assets/_Project/Resources/BlindBoxRarities.json"));
            Assert.AreEqual(BlindBoxRarity.Legendary, config["poster:15"]);
            const string path = "ExternalData/packs/base/paperdoll/paperdoll_catalog.json";
            if (!File.Exists(path)) return;
            var c = PaperdollCatalogReader.Parse(File.ReadAllText(path));
            c.BlindBoxRarities = config;
            void Add(BlindBoxRewardKind kind, int count)
            {
                for (int i = 1; i <= count; i++) c.Decorations.Add(new BlindBoxDecorDef { Kind = kind, Id = i });
            }
            Add(BlindBoxRewardKind.LoadingPoster, 15);
            Add(BlindBoxRewardKind.BattleBackground, 27);
            var save = Save();
            save.AddCurrency(CurrencyIds.Diamond, 50000);
            var seen = new HashSet<string>();
            for (int i = 0; i < 100; i++)
            {
                var day = Start.AddDays(i);
                var pool = EnsureDailyPool(save, c, day);
                if (pool.PoolEntries.Count == 0) break;
                foreach (var entry in pool.PoolEntries)
                {
                    Assert.IsTrue(seen.Add(entry.EntryKey), entry.EntryKey);
                    Assert.IsFalse(IsOwned(save, c, entry.Kind, entry.TargetId));
                    if (config.TryGetValue(entry.EntryKey, out var rarity)) Assert.AreEqual(rarity, entry.Rarity);
                }
                Assert.IsTrue(TryOpenAllRemaining(save, c, out _, out _, out _, day));
            }
            Assert.IsTrue(IsCollectionComplete(save, c));
            Assert.AreEqual(15, save.Paperdoll.UnlockedPosterIds.Count);
            Assert.AreEqual(27, save.Paperdoll.UnlockedBackgroundIds.Count);
            CollectionAssert.AreEqual(new[] { 100423 }, save.Paperdoll.UnlockedMountSkinIds);
            CollectionAssert.IsSubsetOf(config.Keys.Where(k => !k.StartsWith("skin:")).ToArray(), seen.ToArray());
        }
    }
}
