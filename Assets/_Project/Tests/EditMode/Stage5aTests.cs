using System;
using System.IO;
using System.Linq;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class Stage5aTests
    {
        const string Root = "Assets/_Project/";
        static string UI(string name) => File.ReadAllText(Root + "Scripts/Runtime/UI/" + name + ".cs");
        static CultivationV1Catalog Catalog => CultivationV1Catalog.Load(Root + "Configs/cultivation-v1");

        [Test]
        public void DiskMigrationBacksUpOnceAndNeverRewritesOnReload()
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var data = Catalog;
                var path = Path.Combine(dir, "slot_1.json");
                var old = PlayerSaveProfile.CreateNew(1, "迁移");
                File.WriteAllText(path, old.ToJson());
                var report = SaveMigrationV1.Migrate(old, data);
                var pet = SaveMigrationV1.LoadSlot(path, data).OwnedPets.Single();
                Assert.AreEqual(data.Pets[pet.UnitId].RecPotential, pet.BoundPotentialId);
                Assert.AreEqual(report.BackupJson, File.ReadAllText(Directory.GetFiles(dir, "*.bak").Single()));
                var before = File.ReadAllBytes(path);
                File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                var stamp = File.GetLastWriteTimeUtc(path);
                SaveMigrationV1.LoadSlot(path, data);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
                Assert.AreEqual(stamp, File.GetLastWriteTimeUtc(path));
                Assert.AreEqual(2, Directory.GetFiles(dir).Length);
                File.WriteAllText(path, "invalid");
                Assert.Catch(() => SaveMigrationV1.LoadSlot(path, data));
                Assert.AreEqual("invalid", File.ReadAllText(path));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void MigratedStarterCanTrainAndReloadWithoutAnotherBackup()
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var data = Catalog;
                string Config(string file) => File.ReadAllText(Root + "Configs/" + file + ".json");
                var path = Path.Combine(dir, "slot_1.json");
                File.WriteAllText(path, PlayerSaveProfile.CreateNew(1, "培养").ToJson());
                var save = SaveMigrationV1.LoadSlot(path, data);
                var pet = save.OwnedPets.Single();
                var service = new PetCultivationServiceV1(save, data,
                    PetProgressionService.ParseConfig(Config("pet-progression")),
                    CultivationConfigs.Parse(Config("stargod-classic"), Config("cultivation-items")));
                save.AddItem("453", 1);
                Assert.IsTrue(service.FeedFruit(pet, 453));
                Assert.AreEqual(3, data.Pets[pet.UnitId].OpenSlots(pet.Level));
                if (pet.PotentialSuspended)
                    Assert.IsTrue(service.ReselectSuspended(pet, data.Pets[pet.UnitId].RecPotential));
                save.Gold = 500;
                save.AddItem(CultivationEconomyV1.Fruit, 2);
                Assert.AreEqual(1, service.UpgradePotential(pet).After);
                Assert.AreEqual(0, save.Gold);
                save.AddItem("737", 2);
                Assert.IsTrue(service.UseTalentPotion(pet, 737));
                Assert.IsFalse(service.UseTalentPotion(pet, 737));
                SaveMigrationV1.WriteAtomic(path, save.ToJson());
                var loaded = SaveMigrationV1.LoadSlot(path, data);
                var stats = PetStatCalculatorV1.ComputeFromSave(data, loaded, pet.InstanceId);
                Assert.AreEqual(1, stats.PotentialLevel);
                Assert.AreEqual(5, stats.Tier);
                Assert.AreEqual(1, loaded.GetItemCount("737"));
                Assert.AreEqual(1, Directory.GetFiles(dir, "*.bak").Length);
            }
            finally { Directory.Delete(dir, true); }
        }

        // The standalone runner has no Unity native bindings. Check the serialized
        // panel wiring and runtime event routes in addition to transaction tests.
        [Test]
        public void PotionOverlayPreservesPotentialTab()
        {
            string code = UI("PetBagPanelController.Cultivation");
            StringAssert.Contains("OpenModal(Dev.GiftPotionModal)", code);
            StringAssert.DoesNotContain("OptionalLayer.SetActive", code);
            StringAssert.Contains("panel.Root.transform.SetAsLastSibling()", code);
            StringAssert.Contains("451, 329, 737", UI("PetBagPanelController.Potions"));
            StringAssert.Contains("GiftPotionModal", File.ReadAllText(Root+"Prefabs/UI/OfficialPetBagPanel.prefab"));
        }

        [Test]
        public void ThreeSlotsAndDirectPackageRoute()
        {
            foreach (var form in Catalog.Pets.Values)
                CollectionAssert.AreEqual(new[] {1,20,50}, form.StarGodSlotLevels);
            string code = UI("PetBagPanelController.Stars");
            StringAssert.Contains("slot.gameObject.SetActive(i < 3)", code);
            StringAssert.Contains("action.onClick.AddListener(OpenStarPackage)", code);
            StringAssert.Contains("OnOpenStarPackageRequested?.Invoke(selected.InstanceId)", code);
            StringAssert.Contains("OpenStarHall(true, petId)", UI("MainHudController"));
            StringAssert.Contains("starHuntPanel.Open(package, petId)", UI("MainHudController"));
        }

        [Test]
        public void PotentialBindingAndPickerCoverEveryTemplate()
        {
            var catalog = Catalog;
            foreach (var form in catalog.Pets.Values)
            {
                Assert.LessOrEqual(form.SuitPotentials.Length, 4);
                CollectionAssert.Contains(form.SuitPotentials, form.RecPotential);
                foreach (int id in form.SuitPotentials)
                {
                    Assert.IsNotEmpty(catalog.PotentialName(id));
                    for (int lv = 1; lv <= 10; lv++) Assert.IsNotEmpty(catalog.PotentialEffect(id, lv));
                }
            }
            StringAssert.Contains("devTab == 3) RenderPotential()", UI("PetBagPanelController.Cultivation"));
            string code = UI("PetBagPanelController.Potential");
            foreach (string method in new[] {"UpgradePotential", "ChangePotential", "ReselectSuspended"})
                StringAssert.Contains("V1." + method + "(", code);
        }
    }
}
