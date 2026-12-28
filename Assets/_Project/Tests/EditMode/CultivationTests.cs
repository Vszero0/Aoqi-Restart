using System;
using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public class CultivationTests
    {
        [Test]
        public void InstalledLargePetIcons_HaveStableCanvasAndAnimatedFrames()
        {
            const string root = "ExternalData/packs/base/units";
            if (!Directory.Exists(root)) return;
            foreach (var path in Directory.GetFiles(root, "pet_large.json", SearchOption.AllDirectories))
            {
                var atlas = AtlasReader.ParseAtlas(File.ReadAllText(path));
                Assert.AreEqual("pet_large.png", atlas.Image, path);
                Assert.IsTrue(File.Exists(Path.Combine(Path.GetDirectoryName(path), atlas.Image)), path);
                var clip = atlas.Clips["idle"];
                Assert.AreEqual(25, clip.Timing.Fps, path);
                var first = clip.Frames[0];
                Assert.IsTrue(clip.Frames.Any(f => f.X != first.X || f.Y != first.Y), path);
                Assert.IsTrue(clip.Frames.All(f => f.W == first.W && f.H == first.H &&
                    f.PivotX == 0.5f && f.PivotY == 0f), path);
            }
        }

        [Test]
        public void InstalledHdIdles_MatchLegacyTimingAndDoubleFrameSize()
        {
            const string root = "ExternalData/packs/base/units";
            if (!Directory.Exists(root)) return;
            foreach (var path in Directory.GetFiles(root, "idle_hd.json", SearchOption.AllDirectories))
            {
                var atlas = AtlasReader.ParseAtlas(File.ReadAllText(path));
                Assert.AreEqual("idle_hd.png", atlas.Image, path);
                Assert.IsTrue(File.Exists(Path.Combine(Path.GetDirectoryName(path), atlas.Image)), path);
                var hd = atlas.Clips["idle"];
                var legacy = AtlasReader.ParseAtlas(File.ReadAllText(
                    Path.Combine(Path.GetDirectoryName(path), "actions_atlas.json"))).Clips["idle"];
                Assert.AreEqual(legacy.Timing.Fps, hd.Timing.Fps, path);
                Assert.AreEqual(legacy.Frames.Count, hd.Frames.Count, path);
                Assert.GreaterOrEqual(hd.Frames.Count, 2, path);
                for (int i = 0; i < hd.Frames.Count; i++)
                {
                    // Re-rasterizing a cropped, previously size-capped sprite shifts its alpha edges.
                    Assert.That(hd.Frames[i].W, Is.EqualTo(2 * legacy.Frames[i].W).Within(12), path);
                    Assert.That(hd.Frames[i].H, Is.EqualTo(2 * legacy.Frames[i].H).Within(12), path);
                }
            }
        }

        [TestCase(-1L, "0")]
        [TestCase(0L, "0")]
        [TestCase(500L, "500")]
        [TestCase(9999L, "9999")]
        [TestCase(10000L, "1万")]
        [TestCase(10005L, "1万0005")]
        [TestCase(500000L, "50万")]
        [TestCase(501234L, "50万1234")]
        [TestCase(15890000L, "1589万")]
        [TestCase(long.MaxValue, "922337203685477万5807")]
        public void FormatExpWan_GroupsByTenThousand(long value, string expected) =>
            Assert.AreEqual(expected, PetCultivationService.FormatExpWan(value));

        sealed class ZeroRandom : Random
        {
            public override int Next(int maxValue) => 0;
        }

        static string Read(string name) => File.ReadAllText("Assets/_Project/Configs/" + name + ".json");
        UnitCatalog catalog;
        PetProgressionConfig levels;
        CultivationConfigs cfg;
        PlayerSaveProfile save;
        OwnedPetInstance pet;
        PetCultivationService service;

        [OneTimeSetUp]
        public void Load()
        {
            catalog = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(), Read("world-roster-overlay"), Read("evolution-roster-overlay"));
            levels = PetProgressionService.ParseConfig(Read("pet-progression"));
            cfg = CultivationConfigs.Parse(Read("stargod-classic"), Read("cultivation-items"));
        }

        [SetUp]
        public void Reset()
        {
            save = PlayerSaveProfile.CreateNew(1, "测试");
            pet = save.OwnedPets[0];
            service = new PetCultivationService(save, catalog, levels, cfg, new ZeroRandom());
            service.RefreshHp(pet);
        }

        [Test]
        public void PetProgressSeparatesLevelFromExperienceWithinLevel()
        {
            // EditMode's asmdef does not directly reference Runtime.
            var calculate = Type.GetType("Aoqi.Runtime.UI.PetProgressDisplay, Aoqi.Runtime", true)
                .GetMethod("Calculate");
            var config = PetProgressionService.ParseConfig(Read("pet-progression"));
            // Use an even interval so an integer EXP value can hit exactly 50%.
            var table = config.ExpTables[config.DefaultExpType];
            config.Units.Clear();
            table[3] = table[2] + 200;
            (float, float, string) Progress(int level, long exp)
            {
                pet.Level = level;
                pet.Exp = exp;
                return ((float, float, string))calculate.Invoke(null, new object[] { config, pet });
            }
            Assert.AreEqual((0.03f, 0f, "经验 0/200"), Progress(3, table[2]));
            Assert.AreEqual((0.03f, 0.5f, "经验 100/200"), Progress(3, table[2] + 100));
            Assert.AreEqual((1f, 1f, "已满级"), Progress(config.MaxLevel, table[config.MaxLevel - 1]));
        }

        [Test]
        public void DemoKitPersistsOnceAndSupportsEquippedDevour()
        {
            long gold = save.Gold;
            service.GrantDemoKit();
            service.GrantDemoKit();
            var loaded = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(gold + 200_000, loaded.Gold);
            Assert.AreEqual(500_000, loaded.SharedExpPool);
            Assert.AreEqual(3, loaded.ItemInventory[223]);
            Assert.AreEqual(2, loaded.ItemInventory[451]);
            Assert.AreEqual(19, loaded.OwnedStarGods.Select(x => x.InstanceId).Distinct().Count());
            CollectionAssert.AreEquivalent(new[] { 51, 29, 30, 31, 32, 45, 34, 33, 53, 56, 26,
                43, 43, 43, 43, 43, 44, 44, 44 }, loaded.OwnedStarGods.Select(x => x.ConfigId));
            foreach (var item in cfg.Items.Values.Where(x => x.CanConvertToExpPool))
                Assert.AreEqual(5, loaded.ItemInventory[item.Id]);
            foreach (int id in new[] { 453, 329, 737 }) Assert.AreEqual(1, loaded.ItemInventory[id]);
            var star = save.OwnedStarGods.First(x => x.ConfigId == 51);
            Assert.IsTrue(service.Equip(pet, star, 4));
            Assert.IsTrue(service.Devour(star, save.OwnedStarGods.First(x => x.ConfigId == 44)));
            Assert.AreEqual(6, star.Level);
            Assert.AreEqual(star.InstanceId, pet.EquippedStarGodIds[4]);
        }

        [Test]
        public void DemoKitOnlyFillsMissingCollections()
        {
            save.AddItem("223", 7);
            service.GrantDemoKit();
            Assert.AreEqual(7, save.ItemInventory[223]);
            Assert.AreEqual(1, save.ItemInventory.Count);
            Assert.AreEqual(19, save.OwnedStarGods.Count);
        }

        [TestCase(51, 1, "初始气势 +10")]
        [TestCase(29, 1, "生命 +360")]
        [TestCase(45, 6, "暴击 +25%")]
        [TestCase(56, 1, "物攻 +3.6%")]
        [TestCase(43, 1, "经验 +500")]
        public void StarDescriptionUsesConfiguredLevelAndUnits(int id, int level, string expected) =>
            Assert.AreEqual(expected, cfg.Stars[id].Describe(level));

        [Test]
        public void InventoryUsesOwnedClassicItemsAndKeepsDirectFruitsOutOfConversion()
        {
            foreach (int id in cfg.Items.Keys.Reverse()) save.AddItem(id.ToString(), 1);
            save.AddItem("999999", 1);
            Assert.AreEqual(15, service.OwnedItems().Count());
            Assert.AreEqual(737, service.OwnedItems().Skip(14).Single().Id);
            Assert.AreEqual(4, service.OwnedItems(CultivationItemKind.Potion).Count());
            CollectionAssert.AreEqual(new[] { 228, 5, 6, 7, 586, 90001, 974, 177 },
                service.OwnedItems(CultivationItemKind.Exp).Select(x => x.Id));
            Assert.IsTrue(service.ConvertToExpPool(228));
            Assert.AreEqual(14, service.OwnedItems().Count());
            Assert.AreEqual(7, service.OwnedItems(CultivationItemKind.Exp).Count());
        }

        StarGodInstance Add(int id, int level = 6)
        {
            var star = new StarGodInstance { ConfigId = id, Level = level, InstanceId = Guid.NewGuid().ToString("N") };
            save.OwnedStarGods.Add(star);
            return star;
        }

        [Test]
        public void SharedPoolPaysOnlyMissingCumulativeExpAndEvolves()
        {
            pet.Exp = 17;
            Assert.IsFalse(service.SpendSharedExp(pet, 1));
            save.SharedExpPool = 5000000;
            foreach (int n in new[] { 1, 10, 100 })
            {
                int target = Math.Min(100, pet.Level + n);
                long required = PetProgressionService.GetRequiredTotalExp(levels, pet.UnitId, target);
                long expected = save.SharedExpPool - required + pet.Exp;
                Assert.IsTrue(n == 100 ? service.SpendSharedExpToMax(pet) : service.SpendSharedExp(pet,n));
                Assert.AreEqual(expected, save.SharedExpPool);
                Assert.AreEqual(target, pet.Level);
                Assert.AreEqual(required, pet.Exp);
            }
            Assert.AreEqual(3, pet.UnitId);
            Assert.AreEqual(service.Snapshot(pet).FinalStats[(int)Stat.Hp], pet.CurrentHp);
            Assert.IsFalse(service.SpendSharedExpToMax(pet));
        }

        [Test]
        public void CultivationTooltipsMatchGameplay()
        {
            foreach (var item in cfg.Items.Values.Where(x => x.Kind != CultivationItemKind.Potion))
                StringAssert.Contains(item.Value.ToString(), item.Describe(), item.Name);
            StringAssert.Contains("240～319", cfg.Items[451].Describe());
            StringAssert.Contains("320～407", cfg.Items[329].Describe());
            StringAssert.Contains("408～496", cfg.Items[737].Describe());
            StringAssert.Contains("10 级", CultivationEconomyV1.FruitDescription);
        }

        [Test]
        public void NumericFruitFeedsOrConvertsOneToOne()
        {
            var fruit = cfg.Items.Values.Where(x => x.CanConvertToExpPool).OrderBy(x => x.Value).ToArray();
            CollectionAssert.AreEqual(new[] {500,1000,3000,5000,10000,50000,100000,200000}, fruit.Select(x => x.Value));
            foreach (var item in fruit)
            {
                save.ItemInventory[item.Id] = 3;
                long before = save.SharedExpPool, exp = pet.Exp;
                Assert.IsTrue(service.ConvertToExpPool(item.Id,2));
                Assert.AreEqual(before + 2*item.Value, save.SharedExpPool);
                Assert.IsTrue(service.FeedFruit(pet,item.Id));
                Assert.AreEqual(exp + item.Value, pet.Exp);
                Assert.IsFalse(service.ConvertToExpPool(item.Id));
            }
        }

        [TestCase(223,2)]
        [TestCase(453,50)]
        [TestCase(1197,100)]
        public void DirectFruitCannotConvert(int id, int target)
        {
            save.ItemInventory[id] = 1;
            Assert.IsFalse(cfg.Items[id].CanConvertToExpPool);
            Assert.IsFalse(service.ConvertToExpPool(id));
            Assert.AreEqual(0,save.SharedExpPool);
            Assert.AreEqual(1,save.ItemInventory[id]);
            Assert.IsTrue(service.FeedFruit(pet,id));
            Assert.AreEqual(target,pet.Level);
            Assert.AreEqual(0,save.GetItemCount(id.ToString()));
        }

        [Test]
        public void FailedUseDoesNotSpend()
        {
            save.SharedExpPool = long.MaxValue;
            save.ItemInventory[228] = save.ItemInventory[453] = 1;
            Assert.IsFalse(service.ConvertToExpPool(228));
            pet.Level = 50;
            Assert.IsFalse(service.FeedFruit(pet,453));
            Assert.AreEqual(2,save.ItemInventory.Values.Sum());
        }

        [Test]
        public void LegacySaveAndMixedInventoryRoundTrip()
        {
            pet.TalentValues = null;
            pet.TalentTier = "王者无敌";
            save.AddItem("quest_key",3);
            save.AddItem("228",2);
            save.AddItem("327",2);
            save.AddItem("586",3);
            save.SharedExpPool = 5000000000L;
            save.ActiveHuntMentor = 4;
            save.StarFragments = 79;
            var loaded = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(3,loaded.GetItemCount("quest_key"));
            Assert.AreEqual(2,loaded.ItemInventory[228]);
            Assert.AreEqual(0, loaded.GetItemCount("327"));
            Assert.AreEqual(5, loaded.GetItemCount("586"));
            Assert.AreEqual(5, PlayerSaveProfile.FromJson(loaded.ToJson()).GetItemCount("586"));
            Assert.AreEqual(save.SharedExpPool,loaded.SharedExpPool);
            Assert.AreEqual(4,loaded.ActiveHuntMentor);
            Assert.AreEqual(79,loaded.StarFragments);
            Assert.AreEqual(440, loaded.OwnedPets[0].TalentValues.Sum());
            Assert.AreEqual(8, loaded.OwnedPets[0].TalentValues.Distinct().Count());
            pet.TalentTier = "";
            pet.TalentValues = null;
            pet.TalentBP = 10800;
            save.MigrateAndNormalize();
            Assert.AreEqual("万众瞩目",pet.TalentTier);
        }

        [Test]
        public void MissingTalentTierUsesLegacyBPAndCurrencyRewards()
        {
            var loaded = PlayerSaveProfile.FromJson(@"{""schema"":2,""ownedPets"":[{""unitId"":1,""talentBP"":11500}],
                ""currencies"":{""star_shard"":40}}");
            Assert.AreEqual("王者无敌",loaded.OwnedPets[0].TalentTier);
            Assert.AreEqual(40,loaded.StarFragments);
            loaded.AddCurrency(CurrencyIds.StarShard,5);
            Assert.AreEqual(45,loaded.StarFragments);
        }

        [Test]
        public void BattleExpOnlyReachesBagAndFaintedPetsStayDown()
        {
            pet.StorageZone = PetStorageZone.Warehouse;
            pet.CurrentHp = 0;
            save.ItemInventory[453] = 1;
            Assert.IsTrue(service.FeedFruit(pet,453));
            var ids = new[] { pet.InstanceId };
            Assert.IsEmpty(PetProgressionService.ApplyBattleExpAndEvolution(save,levels,catalog,ids,500,cfg));
            pet.StorageZone = PetStorageZone.Bag;
            service.Equip(pet,Add(29),0);
            PetProgressionService.ApplyBattleExpAndEvolution(save,levels,catalog,ids,500,cfg);
            Assert.AreEqual(service.Snapshot(pet).FinalStats[0],pet.MaxHp);
            Assert.AreEqual(0,pet.CurrentHp);
        }

        [Test]
        public void TalentBoundariesAndIndependentStats()
        {
            var limits = new[] {0,11,21,31,51};
            for (int v = 0; v <= 62; v++)
                Assert.AreEqual(limits.Count(x => x <= v),PetStatCalculator.Stars(v));
            pet.TalentValues = new[] {0,11,21,31,51,62,10,20};
            var s = service.Snapshot(pet);
            var stats = new[] {Stat.PAtk,Stat.PDef,Stat.MAtk,Stat.MDef,Stat.SAtk,Stat.SDef,Stat.Hp,Stat.Speed};
            int[] bp = {400,800,1200,1800,2500,2500,400,800};
            for (int row = 0; row < 8; row++)
            {
                int i = (int)stats[row];
                Assert.AreEqual(s.BaseLevelStats[i]*bp[row]/10000,s.TalentBonusStats[i]);
                Assert.AreEqual(s.BaseLevelStats[i]+s.TalentBonusStats[i],s.FinalStats[i]);
            }
        }

        [Test]
        public void SixTiersAndReformCosts()
        {
            int[] floors = {0,80,160,240,320,408};
            int[] costs = {1000,2500,5000,10000,15000,20000};
            for (int i = 0; i < 6; i++)
            {
                Assert.AreEqual(i,PetStatCalculator.Tier(floors[i]));
                if (i > 0) Assert.AreEqual(i-1,PetStatCalculator.Tier(floors[i]-1));
                pet.TalentValues = Enumerable.Repeat(floors[i]/8,8).ToArray();
                save.Gold = costs[i]-1;
                Assert.IsNull(service.RollTalentReform(pet));
                save.Gold++;
                Assert.IsNotNull(service.RollTalentReform(pet));
                Assert.AreEqual(0,save.Gold);
                Assert.IsTrue(service.DiscardTalentReform(pet));
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PaidRollSurvivesReloadUntilResolved(bool replace)
        {
            // EditMode has no assembly reference to Runtime. Exercise its engine-free save adapter.
            var adapter = Type.GetType("Aoqi.Runtime.UI.PendingReform, Aoqi.Runtime", true);
            var old = pet.TalentValues.ToArray();
            var candidate = service.RollTalentReform(pet);
            adapter.GetMethod("Store").Invoke(null, new object[] { pet, candidate });
            var loaded = PlayerSaveProfile.FromJson(save.ToJson());
            var restored = loaded.FindPet(pet.InstanceId);
            adapter.GetMethod("Restore").Invoke(null, new object[] { loaded });
            var resumed = new PetCultivationService(loaded, catalog, levels, cfg);
            Assert.IsNull(resumed.RollTalentReform(restored));
            Assert.IsTrue(replace ? resumed.AcceptTalentReform(restored) : resumed.DiscardTalentReform(restored));
            adapter.GetMethod("Clear").Invoke(null, new object[] { restored });
            var final = PlayerSaveProfile.FromJson(loaded.ToJson());
            adapter.GetMethod("Restore").Invoke(null, new object[] { final });
            var resolved = final.FindPet(pet.InstanceId);
            CollectionAssert.AreEqual(replace ? candidate : old, resolved.TalentValues);
            Assert.AreEqual(save.Gold, final.Gold);
            Assert.IsNull(adapter.GetMethod("Get").Invoke(null, new object[] { resolved }));
        }

        [Test]
        public void RollIsPendingAndProtectedFromMutation()
        {
            var old = pet.TalentValues.ToArray();
            var candidate = service.RollTalentReform(pet);
            CollectionAssert.AreEqual(old,pet.TalentValues);
            Assert.IsNull(service.RollTalentReform(pet));
            Assert.IsTrue(service.DiscardTalentReform(pet));
            CollectionAssert.AreEqual(old,pet.TalentValues);
            Assert.AreEqual(5000,save.Gold);
            candidate = service.RollTalentReform(pet);
            candidate[0] = 62;
            Assert.IsTrue(service.AcceptTalentReform(pet));
            CollectionAssert.AreEqual(new int[8],pet.TalentValues);
            Assert.IsFalse(service.AcceptTalentReform(pet));
        }

        [TestCase(90002,2)]
        [TestCase(451,3)]
        [TestCase(329,4)]
        [TestCase(737,5)]
        public void PotionPreservesStrongerStats(int id,int tier)
        {
            pet.TalentValues = new int[8];
            pet.TalentValues[3] = 62;
            save.ItemInventory[id] = 2;
            Assert.IsTrue(service.UseTalentPotion(pet,id));
            Assert.AreEqual(62,pet.TalentValues[3]);
            Assert.GreaterOrEqual(service.Snapshot(pet).TalentTierIndex,tier);
            Assert.IsFalse(service.UseTalentPotion(pet,id));
            Assert.AreEqual(1,save.ItemInventory[id]);
        }

        [Test]
        public void OnlyClassicStarsAndIncreasingCurves()
        {
            string json = Read("stargod-classic");
            foreach (var banned in new[] {"超物攻","超物防","超魔攻","超魔防","强化之力","抵抗之力","#"})
                StringAssert.DoesNotContain(banned,json);
            Assert.AreEqual(53,cfg.Stars.Count);
            Assert.IsTrue(cfg.Stars.Keys.All(id => id >= 4 && id <= 60 && !new[]{28,36,50,58}.Contains(id)));
            int[] targets = {1800,900,900,900,3000,2500,2000,2500,750,750,750,3000,50,3000,1800,2000,2000,1800,2000,1200,1400};
            CollectionAssert.AreEqual(targets,cfg.Stars.Values.Where(x => x.Quality == StarQuality.Gold)
                .OrderBy(x => x.Id).Select(x => x.Values[5]));
            foreach (var x in cfg.Stars.Values.Where(x => x.Quality != StarQuality.Essence))
            {
                Assert.AreEqual(6,x.Values.Length);
                for (int i = 1; i < 6; i++)
                {
                    Assert.Greater(x.Values[i],x.Values[i-1]);
                    Assert.Greater(x.Power[i],x.Power[i-1]);
                }
            }
            Assert.AreEqual(30,cfg.Stars[26].Values[5]);
            Assert.Throws<FormatException>(() => CultivationConfigs.Parse(json.Replace("\"id\": 60", "\"id\": 61"),Read("cultivation-items")));
            Assert.Throws<FormatException>(() => CultivationConfigs.Parse(json,Read("cultivation-items").Replace("false","true")));
        }

        [Test]
        public void SlotsDevourAndPercentBase()
        {
            var hp = Add(29,1);
            Assert.IsTrue(service.Equip(pet,hp,4));
            Assert.IsFalse(service.Equip(pet,Add(29),2));
            Assert.IsFalse(service.Equip(pet,Add(30),5));
            var food = Add(44,1);
            Assert.IsFalse(service.Equip(pet,food,0));
            Assert.IsFalse(service.Devour(Add(31,1),hp));
            Assert.IsTrue(service.Devour(hp,food));
            Assert.IsFalse(save.OwnedStarGods.Contains(food));
            Assert.AreEqual(6,hp.Level);
            Assert.IsTrue(service.Equip(pet,Add(54),1));
            var s = service.Snapshot(pet);
            Assert.AreEqual(1800+s.BaseLevelStats[0]/5,s.StarGodBonusStats[0]);
            Assert.AreEqual(s.FinalStats[0],pet.MaxHp);
            Assert.IsTrue(service.Unequip(pet,4));
            Assert.IsNull(hp.EquippedPetInstanceId);
            Assert.IsTrue(service.Equip(pet,hp,0));
        }

        [Test]
        public void MentorChainAndGoldExchange()
        {
            save.Gold = 37000;
            Assert.IsNull(service.Hunt(1));
            for (int i = 0; i < 5; i++)
            {
                Assert.IsNotNull(service.Hunt(i));
                Assert.AreEqual((i+1)%5,save.ActiveHuntMentor);
                if (i > 0) Assert.IsNull(service.Hunt(i));
            }
            Assert.AreEqual(0,save.Gold);
            Assert.AreEqual(15,save.StarFragments);
            Assert.IsNull(service.ExchangeFragments(51));
            save.StarFragments = cfg.ExchangeFragments;
            Assert.IsNull(service.ExchangeFragments(26));
            Assert.AreEqual(51,service.ExchangeFragments(51).ConfigId);
            Assert.AreEqual(0,save.StarFragments);
        }

        [Test]
        public void LevelPowerUsesOfficialBudgetOrScaledStatSumForSyntheticUnits()
        {
            pet.UnitId = 1001;
            pet.Level = 50;
            var noah = service.Snapshot(pet);
            Assert.AreEqual((3986, 2192), (noah.MaxLevelPower, noah.LevelPower));
            Assert.AreEqual(0, noah.FinalStats[(int)Stat.SDef]);
            Assert.AreEqual(default(RateBonuses), noah.RateBonusesBP);

            pet.UnitId = 1;
            var synthetic = new UnitCatalog(new[] { Fixtures.Unit(1) });
            var fallback = PetStatCalculator.Compute(save, pet, synthetic, levels, cfg);
            Assert.AreEqual((1258, 692), (fallback.MaxLevelPower, fallback.LevelPower));
        }

        [Test]
        public void FiveKingsPowerBudget()
        {
            int[] ids = {29,30,31,51,60};
            for (int i = 0; i < 5; i++) Assert.IsTrue(service.Equip(pet,Add(ids[i]),i));
            pet.TalentValues = Enumerable.Repeat(51,8).ToArray();
            pet.Level = 100;
            for (int id = 1001; id <= 1005; id++)
            {
                pet.UnitId = id;
                var s = service.Snapshot(pet);
                Assert.AreEqual(1000,s.TalentPower);
                Assert.AreEqual(1500,s.StarGodPower);
                Assert.AreEqual(s.LevelPower+s.TalentPower+s.StarGodPower,s.TotalPower);
                Assert.AreEqual(s.MaxLevelPower+s.MaxTalentPower+s.MaxStarGodPower,s.ExtremePower);
                Assert.AreEqual(s.ExtremePower,s.TotalPower);
                Assert.That(s.TotalPower,Is.InRange(6300,7000));
            }
        }

        [Test]
        public void SaveRepairsDuplicateEquipmentWithoutLosingInventory()
        {
            var a = Add(29);
            var b = Add(29);
            var c = Add(51);
            c.InstanceId = a.InstanceId;
            pet.EquippedStarGodIds.AddRange(new[] { a.InstanceId, b.InstanceId, "missing" });
            save.MigrateAndNormalize();
            Assert.AreEqual(3,save.OwnedStarGods.Select(x => x.InstanceId).Distinct().Count());
            Assert.AreEqual(1,service.Snapshot(pet).StarGodCount);
            Assert.IsNull(pet.EquippedStarGodIds[1]);
            Assert.IsNull(pet.EquippedStarGodIds[2]);
            Assert.IsTrue(service.Equip(pet,c,1));
        }

        [Test]
        public void BattleRatesSubtractOpposingResistances()
        {
            var rules = RuleSetFactory.CreateFiveKingsV1();
            var a = new UnitSpec(1,1,rateBonusesBP: new RateBonuses(1000,0,3000,0,0,1300));
            var b = new UnitSpec(1,4,rateBonusesBP: new RateBonuses(0,2000,0,1200,2500,0));
            var input = new BattleInput(new TeamSpec("P",a),new TeamSpec("P",b),rules,catalog,2013);
            var engine = new BattleEngine(input);
            var actor = engine.State.TeamA.Units[0];
            var target = engine.State.TeamB.Units[0];
            var expectedHit = DamageCalculator.Threshold(actor.Get(Stat.Hit) - target.Get(Stat.Dodge));
            var expectedCrit = DamageCalculator.Threshold(actor.Get(Stat.Crit) - 1200);
            var expectedBlock = DamageCalculator.Threshold(target.Get(Stat.Block) - 1300);
            var roll = (HitRoll)BattleEngine.Run(input).Events.First(x => x.SourceId == "A1" && x.Kind == EventKind.HitRolled).Payload;
            Assert.AreEqual(expectedHit,roll.HitBP);
            Assert.AreEqual(expectedCrit,roll.CritBP);
            Assert.AreEqual(expectedBlock,roll.BlockBP);
        }

        [Test]
        public void CampaignOpeningUsesSnapshotAndCapsMomentum()
        {
            pet.TalentValues[6] = 62;
            int[] ids = {51,29,33,45,52};
            for (int i = 0; i < ids.Length; i++) Assert.IsTrue(service.Equip(pet,Add(ids[i]),i));
            var s = service.Snapshot(pet);
            var rules = RuleSetFactory.CreateFiveKingsV1();
            var input = BattleSaveBridge.BuildCampaignInput(save,catalog,rules,levels,"G","G",
                new[]{pet.InstanceId},new[]{pet.UnitId},new[]{4},null,2013,cfg);
            var engine = new BattleEngine(input);
            var opening = ((Opening)engine.Start()[0].Payload).Units.First(x => x.Id == "A1");
            Assert.AreEqual(100,opening.Qi);
            Assert.AreEqual("super",BattleEngine.Run(input).Events.First(x => x.SourceId == "A1" && x.Kind == EventKind.ActionStarted).SkillKey);
            Assert.AreEqual(s.BaseLevelStats[0]+s.BaseLevelStats[0]/4+1800,opening.Hp);
            Assert.AreEqual(s.FinalStats[(int)Stat.Hp],opening.Hp);
            Assert.AreEqual(3000,input.TeamA.Members[0].RateBonusesBP.HitBP);
            Assert.AreEqual(2500,input.TeamA.Members[0].RateBonusesBP.CritBP);
            Assert.AreEqual(3000,input.TeamA.Members[0].RateBonusesBP.BreakBP);
        }
    }
}
