using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class PaperdollSystemTests
    {
        readonly PaperdollCatalog catalog = new()
        {
            Items =
            {
                new() { Id = 8, AvatarType = 1 },
                new() { Id = 15, AvatarType = 1 },
                new() { Id = 16, AvatarType = 2, CanFly = true }
            },
            Suits = { new() { SuitId = 3, ItemIds = new[] { 15, 16 } } },
            NoFlyMaps = { "pet_hospital" },
            V1Mounts =
            {
                new() { SkinId = 100551, LinkedUnitId = 9001, OfficialPetId = 551 },
                new() { SkinId = 100990, OfficialPetId = 990 }
            },
            QiqiForms = { new() { Id = 30001 }, new() { Id = 30002 } }
        };

        [Test]
        public void AdventureRecordMigratesAndKeepsPeakAndTitleAcrossOutfitChanges()
        {
            var save = PlayerSaveProfile.FromJson("{}");
            var record = save.Adventure;
            Assert.AreEqual("初来奥奇", record.TitleName);
            Assert.AreEqual("0小时00分钟", record.Duration);
            Assert.AreEqual("00:00", record.PlayTime);
            record.PlayedSeconds = 25 * 3600 + 4 * 60 + 59.9;
            record.BattleWins = 10;
            record.Refresh(save, 10500, 1);
            Assert.IsTrue(record.Equip("trainer"));
            Assert.IsFalse(record.Equip("veteran"));
            PaperdollService.UnlockAllDemoShowcase(save, catalog);
            PaperdollService.EquipSuit(save, catalog, 3);
            record.Refresh(save, 100, 0);

            var restored = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual("25:04", restored.Adventure.PlayTime);
            Assert.AreEqual("25小时04分钟", restored.Adventure.Duration);
            Assert.AreEqual(10, restored.Adventure.BattleWins);
            Assert.AreEqual(10500, restored.Adventure.PeakPower);
            Assert.AreEqual("育成达人", restored.Adventure.TitleName);
            Assert.IsTrue(restored.Adventure.Equip(""));
            Assert.IsNull(PlayerSaveProfile.FromJson(restored.ToJson()).Adventure.TitleName);
            var other = PlayerSaveProfile.CreateNew(2, "B").Adventure;
            Assert.AreEqual(0, other.BattleWins);
            Assert.AreEqual(0, other.PeakPower);
            Assert.IsFalse(other.Equip("trainer"));
        }

        [Test]
        public void LegacyHiddenTeamSettingIsIgnoredWithoutLosingAdventureTime()
        {
            var save = PlayerSaveProfile.FromJson("{\"adventure\":{\"hideTeam\":true,\"playedSeconds\":360120}}");
            Assert.AreEqual("100:02", save.Adventure.PlayTime);
            StringAssert.DoesNotContain("hideTeam", save.ToJson());
        }

        [Test]
        public void AdventureTitlesUnlockAtMilestonesOnlyOnce()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            save.PrologueStep = PrologueStep.IntroVision;
            save.CollectedUnitIds = Enumerable.Range(1, 29).ToList();
            var record = save.Adventure;
            record.PlayedSeconds = 3599.9;
            record.BattleWins = 9;
            record.Refresh(save, 9999, 0);
            CollectionAssert.AreEqual(new[] { "rookie" }, record.Titles);
            save.PrologueStep = PrologueStep.Completed;
            save.CollectedUnitIds.Add(30);
            record.AdvanceTime(0.2f);
            Assert.Contains("explorer", record.Titles);
            Assert.AreEqual("1小时00分钟", record.Duration);
            record.BattleWins = 10;
            record.Refresh(save, 10000, 1);
            Assert.Contains("fighter", record.Titles);
            Assert.IsFalse(record.Equip("veteran"));
            record.BattleWins = 100;
            record.Refresh(save, 10000, 1);
            CollectionAssert.AreEquivalent(AdventureRecord.TitleList.Select(t => t.Id), record.Titles);
            Assert.AreEqual("rookie", record.ActiveTitle);
        }

        [Test]
        public void MaxLevelCountsBagAndWarehouseButSkipsReleasedPets()
        {
            var data = CultivationV1Catalog.Load("Assets/_Project/Configs/cultivation-v1");
            var form = data.Pets.First(p => p.Value.MaxLevel > 1);
            int cap = form.Value.MaxLevel;
            var save = PlayerSaveProfile.CreateNew(1, "A");
            save.OwnedPets.Clear();
            void Add(PetStorageZone zone, int level) => save.OwnedPets.Add(new OwnedPetInstance
                { UnitId = form.Key, Level = level, StorageZone = zone });
            Add(PetStorageZone.Bag, cap);
            Add(PetStorageZone.Warehouse, cap);
            Add(PetStorageZone.Warehouse, cap - 1);
            Add(PetStorageZone.Released, cap);
            Assert.AreEqual(2, AdventureRecord.CountMaxLevel(save, data, cap + 1));
            Assert.AreEqual(3, AdventureRecord.CountMaxLevel(save, data, cap - 1));
        }

        [Test]
        public void PrologueGrantsQiqiOnceAndOldSaveGetsStarterOutfit()
        {
            string Config(string name) => File.ReadAllText($"Assets/_Project/Configs/{name}.json");
            var roster = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(),
                Config("world-roster-overlay"), Config("evolution-roster-overlay"));
            var save = PlayerSaveProfile.CreatePrologueSave(1, "A",
                PetProgressionService.ParseConfig(Config("pet-progression")), roster);
            var data = save.Paperdoll;
            CollectionAssert.AreEqual(new[] { 8, 10, 11 }, data.EquippedClothIds);
            Assert.Contains(30001, data.UnlockedQiqiIds);
            Assert.IsFalse(data.QiqiFollowing);
            save.PrologueStep = PrologueStep.HospitalHeal;
            save.MigrateAndNormalize();
            Assert.IsTrue(data.QiqiFollowing);
            data.QiqiFollowing = false;
            Assert.IsFalse(PlayerSaveProfile.FromJson(save.ToJson()).Paperdoll.QiqiFollowing);

            var old = PlayerSaveProfile.FromJson("{\"gender\":1}").Paperdoll;
            CollectionAssert.AreEqual(new[] { 12, 13, 14 }, old.UnlockedClothIds);
            CollectionAssert.AreEqual(old.UnlockedClothIds, old.EquippedClothIds);
            Assert.IsTrue(old.QiqiFollowing && old.QiqiInitialized);
            Assert.AreEqual(30001, old.ActiveQiqiId);
        }

        [Test]
        public void SuitReplacesSlotAndRemovingLastWingLands()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            Assert.IsFalse(PaperdollService.ToggleEquipCloth(save, catalog, 15));
            save.Paperdoll.UnlockedClothIds.AddRange(new[] { 15, 16 });
            PaperdollService.EquipSuit(save, catalog, 3);
            CollectionAssert.AreEquivalent(new[] { 10, 11, 15, 16 }, save.Paperdoll.EquippedClothIds);
            Assert.IsTrue(PaperdollService.TrySetFlying(save, catalog, true, "field", out _));
            PaperdollService.ToggleEquipCloth(save, catalog, 16);
            Assert.IsFalse(save.Paperdoll.IsFlying);
        }

        [Test]
        public void IncompleteOrConflictingSuitCannotPartiallyReplaceClothes()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            var data = save.Paperdoll;
            data.UnlockedClothIds.Add(15);
            data.IsFlying = true;
            Assert.IsFalse(PaperdollService.EquipSuit(save, catalog, 3));
            CollectionAssert.AreEqual(new[] { 8, 10, 11 }, data.EquippedClothIds);
            Assert.IsTrue(data.IsFlying);

            data.UnlockedClothIds.Add(16);
            PaperdollSkinMeta Skin(int id) => new()
            {
                Parts = new[] { new PaperdollSkinPart { Pos = id == 15 || id == 16 ? 35 : id } }
            };
            Assert.IsFalse(PaperdollService.EquipSuit(save, catalog, 3, Skin));
            CollectionAssert.AreEqual(new[] { 8, 10, 11 }, data.EquippedClothIds);
            Assert.IsTrue(data.IsFlying);
        }

        [Test]
        public void LayerConflictsReplaceTheEntireItemButPreserveUnrelatedAccessories()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            PaperdollService.UnlockAllDemoShowcase(save, catalog);
            var data = save.Paperdoll;
            data.EquippedClothIds.Add(16);
            data.IsFlying = true;
            PaperdollSkinMeta Skin(int id) => new()
            {
                Parts = id == 15
                    ? new[] { new PaperdollSkinPart { Pos = 12 }, new PaperdollSkinPart { Pos = 16 } }
                    : new[] { new PaperdollSkinPart { Pos = id } }
            };
            Assert.IsTrue(PaperdollService.ToggleEquipCloth(save, catalog, 15, Skin));
            CollectionAssert.AreEquivalent(new[] { 8, 10, 11, 15 }, data.EquippedClothIds);
            Assert.IsFalse(data.IsFlying);
        }

        [Test]
        public void ClassicWardrobeProtectsBaseAndEquipsEveryCompleteSuit()
        {
            const string root = "ExternalData/packs/base/paperdoll/";
            if (!File.Exists(root + "paperdoll_catalog.json")) return;
            var source = PaperdollCatalogReader.Parse(File.ReadAllText(root + "paperdoll_catalog.json"));
            var save = PlayerSaveProfile.CreateNew(1, "A");
            var data = save.Paperdoll;
            data.UnlockedClothIds.Add(9);
            data.EquippedClothIds.Add(9);
            Assert.IsTrue(PaperdollService.RemoveBaseItems(data, source));
            Assert.IsFalse(PaperdollService.RemoveBaseItems(data, source));
            PaperdollService.UnlockAllDemoShowcase(save, source);
            Assert.IsFalse(data.UnlockedClothIds.Contains(9) || data.EquippedClothIds.Contains(9));
            var skins = new Dictionary<int, PaperdollSkinMeta>();
            PaperdollSkinMeta Skin(int id)
            {
                if (!skins.TryGetValue(id, out var skin))
                    skins[id] = skin = PaperdollCatalogReader.ParseSkinMeta(File.ReadAllText(root + $"skins/a{id:D6}.json"));
                return skin;
            }
            PaperdollService.UnequipAllClothes(save);
            foreach (var suit in source.Suits)
            {
                Assert.IsTrue(PaperdollService.EquipSuit(save, source, suit.SuitId, Skin), suit.Name);
                Assert.IsTrue(suit.ItemIds.All(data.EquippedClothIds.Contains), suit.Name);
                Assert.IsFalse(PaperdollService.EquipSuit(save, source, suit.SuitId, Skin), suit.Name);
                var occupied = new HashSet<int>();
                foreach (int id in data.EquippedClothIds)
                    foreach (var pos in Skin(id).Parts.Select(p => p.Pos).Distinct())
                        Assert.IsTrue(occupied.Add(pos), $"{suit.Name} / {id} / {pos}");
            }
        }

        [Test]
        public void FlightAndRideExcludeEachOtherAndRespectNoFlyMaps()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            PaperdollService.UnlockAllDemoShowcase(save, catalog);
            PaperdollService.ToggleEquipCloth(save, catalog, 16);
            Assert.IsFalse(PaperdollService.TrySetFlying(save, catalog, true, "pet_hospital", out _));
            Assert.IsTrue(PaperdollService.TrySetFlying(save, catalog, true, "field", out _));
            Assert.IsTrue(PaperdollService.TrySetMount(save, catalog, 100551, out _));
            Assert.IsFalse(save.Paperdoll.IsFlying);
            Assert.IsTrue(PaperdollService.TrySetFlying(save, catalog, true, "field", out _));
            Assert.AreEqual(0, save.Paperdoll.ActiveMountSkinId);
        }

        [Test]
        public void LinkedAndCollectedPetsUnlockOnceAndReleaseClearsFollow()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            var pet = save.AddPet(9001);
            save.CollectedUnitIds.Add(990);
            Assert.AreEqual(2, PaperdollService.SyncOwnedPetMounts(save, catalog));
            Assert.AreEqual(0, PaperdollService.SyncOwnedPetMounts(save, catalog));
            Assert.IsTrue(PaperdollService.TryToggleMountByPet(save, catalog, pet, out _));
            Assert.AreEqual(100551, save.Paperdoll.ActiveMountSkinId);
            PaperdollService.TryToggleMountByPet(save, catalog, pet, out _);
            Assert.AreEqual(0, save.Paperdoll.ActiveMountSkinId);
            Assert.IsTrue(PaperdollService.TryToggleFollowPet(save, catalog, pet.InstanceId, out _));
            Assert.AreEqual(pet.InstanceId, save.Paperdoll.FollowPetInstanceId);
            PaperdollService.TryToggleFollowPet(save, catalog, pet.InstanceId, out _);
            Assert.AreEqual("", save.Paperdoll.FollowPetInstanceId);
            PaperdollService.TryToggleFollowPet(save, catalog, pet.InstanceId, out _);
            pet.StorageZone = PetStorageZone.Released;
            save.MigrateAndNormalize();
            Assert.AreEqual("", save.Paperdoll.FollowPetInstanceId);
            Assert.IsFalse(PaperdollService.TryToggleFollowPet(save, catalog, pet.InstanceId, out _));
        }

        [Test]
        public void ShowcaseUnlocksEntireCatalogWithoutDuplicates()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            const string root = "ExternalData/packs/base/paperdoll/";
            string file = root + "paperdoll_catalog.json";
            var source = catalog;
            if (File.Exists(file))
            {
                source = PaperdollCatalogReader.Parse(File.ReadAllText(file));
                Assert.AreEqual(27, source.V1Mounts.Count);
                Assert.AreEqual(10, source.QiqiForms.Count);
                var skin = PaperdollCatalogReader.ParseSkinMeta(File.ReadAllText(root + "skins/a100551.json"));
                CollectionAssert.AreEquivalent(new[] { 10, 58 }, skin.Parts.Select(p => p.Pos));
                Assert.AreEqual(2, skin.Scale);
                var qiqiSkin = PaperdollCatalogReader.ParseSkinMeta(File.ReadAllText(root + "skins/a030001.json"));
                Assert.AreEqual(2, qiqiSkin.Scale);
            }
            PaperdollService.UnlockAllDemoShowcase(save, source);
            PaperdollService.UnlockAllDemoShowcase(save, source);
            CollectionAssert.AreEquivalent(source.Items.Where(i => !i.IsBase).Select(i => i.Id).Union(new[] { 8, 10, 11 }),
                save.Paperdoll.UnlockedClothIds);
            CollectionAssert.AreEquivalent(source.V1Mounts.Select(m => m.SkinId), save.Paperdoll.UnlockedMountSkinIds);
            CollectionAssert.AreEquivalent(source.QiqiForms.Select(q => q.Id), save.Paperdoll.UnlockedQiqiIds);
            CollectionAssert.AreEquivalent(Enumerable.Range(1, 7), save.Paperdoll.UnlockedUserCardSkinIds);
        }

        [Test]
        public void UserCardSkinSelectionAndUnequipAllMaintainInvariants()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            Assert.AreEqual(1, save.Paperdoll.ActiveUserCardSkinId);
            Assert.Contains(1, save.Paperdoll.UnlockedUserCardSkinIds);
            Assert.IsFalse(PaperdollService.TrySetUserCardSkin(save, 2, out _));
            Assert.IsFalse(PaperdollService.TrySetUserCardSkin(save, 99, out _));

            save.Paperdoll.UnlockedUserCardSkinIds.Add(2);
            Assert.IsTrue(PaperdollService.TrySetUserCardSkin(save, 2, out _));
            Assert.AreEqual(2, save.Paperdoll.ActiveUserCardSkinId);

            // Round-trip serialization preserves ActiveUserCardSkinId, and invalid ID falls back to 1
            var reloaded = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(2, reloaded.Paperdoll.ActiveUserCardSkinId);
            reloaded.Paperdoll.ActiveUserCardSkinId = 99;
            reloaded.MigrateAndNormalize();
            Assert.AreEqual(1, reloaded.Paperdoll.ActiveUserCardSkinId);

            // UnequipAllClothes clears equipped clothes and lands flying player
            save.Paperdoll.UnlockedClothIds.Add(16);
            PaperdollService.ToggleEquipCloth(save, catalog, 16);
            Assert.IsTrue(PaperdollService.TrySetFlying(save, catalog, true, "field", out _));
            Assert.IsTrue(PaperdollService.UnequipAllClothes(save));
            Assert.AreEqual(0, save.Paperdoll.EquippedClothIds.Count);
            Assert.IsFalse(save.Paperdoll.IsFlying);
            Assert.IsFalse(PaperdollService.UnequipAllClothes(save));
        }

        [Test]
        public void WorldPathfinderStraightensOpenLinesPullsCornersAndStabilizesFacing()
        {
            var grid = new bool[WorldGridPathfinder.GridW, WorldGridPathfinder.GridH];
            for (int x = 0; x < WorldGridPathfinder.GridW; x++)
                for (int y = 0; y < WorldGridPathfinder.GridH; y++)
                    grid[x, y] = true;

            // 1. Open diagonal click must return a single straight segment (zero grid stair-step)
            var waypoints = new List<WorldPoint>();
            var start = new WorldPoint(-2.0f, 1.5f);
            var goal = new WorldPoint(3.2f, -1.8f);
            WorldGridPathfinder.FindPath(grid, start, goal, waypoints);
            Assert.AreEqual(1, waypoints.Count);
            Assert.Less(WorldPoint.Distance(waypoints[0], goal), 0.001f);

            // 2. Vertical obstacle wall at x=0 forces detour, string-pulled to minimal turns
            int wallX = WorldGridPathfinder.WorldToCell(new WorldPoint(0f, 0f)).X;
            for (int y = 10; y < 50; y++) grid[wallX, y] = false;
            var detourGoal = new WorldPoint(2.5f, 0f);
            WorldGridPathfinder.FindPath(grid, new WorldPoint(-2.5f, 0f), detourGoal, waypoints);
            Assert.GreaterOrEqual(waypoints.Count, 2);
            Assert.LessOrEqual(waypoints.Count, 5);
            Assert.Less(WorldPoint.Distance(waypoints[waypoints.Count - 1], detourGoal), 0.001f);

            // 3. Facing hysteresis: clear down-right locks rd; near-horizontal nudge does not flip Back
            bool right = false, back = true;
            WorldGridPathfinder.ResolveFacing(3.0f, -1.2f, ref right, ref back);
            Assert.IsTrue(right && !back);
            WorldGridPathfinder.ResolveFacing(3.0f, 0.10f, ref right, ref back);
            Assert.IsTrue(right && !back, "Near-horizontal jitter should not flip Back");
            WorldGridPathfinder.ResolveFacing(2.0f, 1.0f, ref right, ref back);
            Assert.IsTrue(right && back);
        }

        [Test]
        public void WorldDepthSortEnforcesOfficialFourLayerBandsAndFollowPetOrdering()
        {
            Assert.Less(WorldDepthSort.BackgroundOrder, WorldDepthSort.BackgroundFxBase);
            Assert.Less(WorldDepthSort.BackgroundFxBase, WorldDepthSort.GroundMarkerOrder);
            Assert.Less(WorldDepthSort.GroundMarkerOrder, WorldDepthSort.EntityMinOrder);
            Assert.Less(WorldDepthSort.EntityMaxOrder, WorldDepthSort.ForegroundOrder);
            Assert.Less(WorldDepthSort.ForegroundOrder, WorldDepthSort.TopMagicFxOrder);
            Assert.Less(WorldDepthSort.TopMagicFxOrder, WorldDepthSort.TopLabelOrder);
            Assert.Less(WorldDepthSort.TopLabelOrder + 10, short.MaxValue);

            // Player at y=-2.2 (below) vs WildPet at y=-1.6 (above):
            // EVERY player layer (+0..+65) must strictly exceed WildPet visual (+20)!
            int playerBase = WorldDepthSort.EntityBaseOrder(-2.2f);
            int wildPetVisual = WorldDepthSort.EntityOrder(-1.6f);
            Assert.Greater(playerBase + WorldDepthSort.ShadowOffset, wildPetVisual);
            Assert.Greater(playerBase + WorldDepthSort.FootRingOffset, wildPetVisual);
            Assert.Greater(playerBase + WorldDepthSort.NameLabelOffset, wildPetVisual);

            // FollowPet above player (higher Y) sorts behind player's lowest layer;
            // FollowPet below player (lower Y) sorts in front of player's shoes AND name!
            int centerBase = WorldDepthSort.EntityBaseOrder(0.0f);
            Assert.Less(WorldDepthSort.EntityOrder(0.8f), centerBase);
            Assert.Greater(WorldDepthSort.EntityOrder(-0.8f), centerBase + WorldDepthSort.NameLabelOffset);

            Assert.AreEqual(0f, WorldDepthSort.StageYToWorldY(560f), 0.001f);
            Assert.AreEqual(5.6f, WorldDepthSort.StageYToWorldY(0f), 0.001f);
            Assert.AreEqual(-5.6f, WorldDepthSort.StageYToWorldY(1120f), 0.001f);
        }
    }
}
