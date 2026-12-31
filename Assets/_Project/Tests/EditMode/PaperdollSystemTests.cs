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
            }
            PaperdollService.UnlockAllDemoShowcase(save, source);
            PaperdollService.UnlockAllDemoShowcase(save, source);
            CollectionAssert.AreEquivalent(source.Items.Where(i => !i.IsBase).Select(i => i.Id).Union(new[] { 8, 10, 11 }),
                save.Paperdoll.UnlockedClothIds);
            CollectionAssert.AreEquivalent(source.V1Mounts.Select(m => m.SkinId), save.Paperdoll.UnlockedMountSkinIds);
            CollectionAssert.AreEquivalent(source.QiqiForms.Select(q => q.Id), save.Paperdoll.UnlockedQiqiIds);
        }
    }
}
