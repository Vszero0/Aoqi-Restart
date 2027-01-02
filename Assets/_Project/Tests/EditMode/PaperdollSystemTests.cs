using System;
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
                new() { SkinId = 100551, LinkedUnitId = 9001, OfficialPetId = 551, AutoUnlockByPet = true },
                new() { SkinId = 100990, OfficialPetId = 990, AutoUnlockByPet = true }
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
        public void LegacyWinFloorIgnoresDuplicatesMinigamesAndSimulations()
        {
            var save = PlayerSaveProfile.FromJson(@"{
                ""adventure"": { ""battleWins"": 0, ""playedSeconds"": 0 },
                ""clearedChallengeIds"": [""prologue_battle_1"", ""wild_xiaotuzhu"", ""prologue_rematch"",
                    ""littlestrong_win_1"", ""wild_xiaotuzhu"", ""axiuget_pk_budisi"", ""debug_starters"",
                    ""prologue_vision"", ""unknown""]
            }");
            Assert.AreEqual(3, save.Adventure.BattleWins);
            Assert.AreEqual(0, save.Adventure.PlayedSeconds);
            Assert.AreEqual(3, PlayerSaveProfile.FromJson(save.ToJson()).Adventure.BattleWins);
            var existing = PlayerSaveProfile.FromJson(@"{
                ""adventure"": { ""battleWins"": 12 }, ""clearedChallengeIds"": [""quest_5_6"", ""xiuertest_f0_G""]
            }");
            Assert.AreEqual(12, existing.Adventure.BattleWins);
            CollectionAssert.Contains(existing.Adventure.Titles, "fighter");
        }

        [Test]
        public void RepeatVictoriesCountPerSettlementAndExcludedClearsStayExcludedAfterReload()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            save.RecordBattleVictory("wild_xiaotuzhu", countsForAdventure: false);
            save = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(0, save.Adventure.BattleWins);
            for (int i = 0; i < 10; i++)
                save.RecordBattleVictory("wild_xiaotuzhu", countsForAdventure: true);
            Assert.AreEqual(1, save.ClearedChallengeIds.Count);
            Assert.AreEqual(10, save.Adventure.BattleWins);
            CollectionAssert.Contains(save.Adventure.Titles, "fighter");
            Assert.AreEqual(10, PlayerSaveProfile.FromJson(save.ToJson()).Adventure.BattleWins);
        }

        [Test]
        public void ShortSessionsCarryFractionalSecondsIntoTheNextMinutePerSlot()
        {
            var save = PlayerSaveProfile.CreateNew(2, "B", gender: 1, starterUnitId: ClassicStarterIds.XiaoLan);
            save.Adventure.AdvanceTime(35.75f);
            Assert.AreEqual("00:00", save.Adventure.PlayTime);
            save = PlayerSaveProfile.FromJson(save.ToJson());
            save.Adventure.AdvanceTime(24.25f);
            Assert.AreEqual("00:01", save.Adventure.PlayTime);
            Assert.AreEqual("0小时01分钟", save.Adventure.Duration);
            Assert.AreEqual(2, save.SlotIndex);
            Assert.AreEqual(1, save.Gender);
            Assert.AreEqual("小蓝", ClassicStarterIds.GetDisplayName(save.StarterUnitId));
            Assert.AreEqual(0, PlayerSaveProfile.CreateNew(1, "A").Adventure.PlayedSeconds);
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
        public void WardrobeGroupsMatchBothParentAndExactChild()
        {
            var menu = WardrobeFilter.Menu;
            var car = new PaperdollItemDef { Id = 724, AvatarType = 10 };
            var back = menu.Single(f => f.Name == "背部");
            Assert.IsTrue(back.Matches(car, false));
            Assert.AreEqual("豪车", back.Children.Single(c => c.Matches(car, false)).Name);
            Assert.IsFalse(menu.Single(f => f.Name == "背景").Matches(car, true));
            Assert.IsFalse(menu.Last().Matches(car, false));
            Assert.IsTrue(menu.Last().Matches(car, true));
            Assert.IsFalse(menu[0].Matches(new PaperdollItemDef { Id = 9, AvatarType = 4 }, true));
            for (int type = 1; type <= 36; type++)
            {
                if (type == 29 || type == 35) continue;
                var item = new PaperdollItemDef { Id = 1000, AvatarType = type };
                Assert.AreEqual(1, menu.Skip(1).Count(f => f.Matches(item, false)), type.ToString());
            }
        }

        [Test]
        public void StageEntranceEndsOnceAndNestedLoopsKeepIndependentTime()
        {
            int[] a = { 0, 1, 2, 3, 4, 5, 6 };
            int[] b = { 1, 1, 2, 3, 4, 5, 6 };
            var clip = new PaperdollMotion
            {
                Intro = 2,
                Tracks = new PaperdollMotion.Track[]
                {
                    new() { Frames = new[] { a, b } },
                    new() { Frames = new[] { b, a } },
                    new() { Frames = new[] { a, null, b } }
                }
            };
            Assert.AreSame(b, clip.FrameAt(0, 1));
            Assert.IsNull(clip.FrameAt(1, 1));
            Assert.IsNull(clip.FrameAt(0, 2));
            Assert.AreSame(b, clip.FrameAt(1, 2));
            Assert.IsNull(clip.FrameAt(2, 3));
            Assert.AreSame(b, clip.FrameAt(1, 4));
            Assert.AreSame(b, clip.FrameAt(2, 4));
            Assert.IsNull(clip.FrameAt(0, 1000));
            clip.Intro = 0;
            Assert.AreSame(a, clip.FrameAt(0, 1000));
        }

        [Test]
        public void InstalledStageClipsMatchHdPartsAndIncludeTheirAtlases()
        {
            const string root = "ExternalData/packs/base/paperdoll/";
            if (!Directory.Exists(root + "skinmotion")) return;
            var files = Directory.GetFiles(root + "skinmotion", "*.json");
            Assert.AreEqual(24, files.Length);
            Assert.AreEqual(22, files.Select(f => Path.GetFileName(f).Split('_')[0]).Distinct().Count());
            foreach (var file in files)
            {
                var key = Path.GetFileNameWithoutExtension(file);
                var parts = key.Split('_');
                var hd = PaperdollCatalogReader.ParseSkinViewMeta(File.ReadAllText(root + "skinviews/" + parts[0] + ".json"));
                Assert.IsTrue(hd.Parts.Any(p => p.No == int.Parse(parts[1])), key);
                var motion = PaperdollMotion.Parse(File.ReadAllText(file));
                foreach (var page in motion.Tracks.SelectMany(t => t.Frames).Where(f => f != null).Select(f => f[0]).Distinct())
                    Assert.IsTrue(File.Exists(root + $"skinmotion/{key}_{page}.png"), key);
                if (motion.Poster != null) Assert.IsTrue(File.Exists(root + $"skinmotion/{key}_pose.png"), key);
            }
            void Check(int id, int intro, params int[] periods)
            {
                var clip = PaperdollMotion.Parse(File.ReadAllText(root + $"skinmotion/a{id:D6}_1.json"));
                Assert.IsNotNull(clip.Poster);
                Assert.AreEqual(intro, clip.Intro);
                CollectionAssert.AreEqual(periods, clip.Tracks.Skip(intro > 0 ? 1 : 0).Select(t => t.Frames.Length));
            }
            Check(724, 0, 80);
            Check(755, 0, 79);
            Check(737, 93, 43, 27, 43);
            Check(783, 83, 8, 27);
            Check(851, 98, 40, 100, 12);
            Check(722, 111, 1, 37, 30);
            Check(734, 89, 37, 41, 60, 12);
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

        [TestCase(396, true)]  // 灵风
        [TestCase(991, true)]  // 奥义形态的超能梦梦
        [TestCase(423, false)]
        public void OfficialMountCategoryDoesNotGrantAnOfflineUnitLink(int officialId, bool isPet)
        {
            var mount = new PaperdollMountDef { OfficialPetId = officialId };
            Assert.AreEqual(isPet, mount.IsPetMount);
            Assert.AreEqual(0, mount.UnlockUnitId);
            Assert.IsFalse(mount.Matches(officialId));
        }

        [Test]
        public void MountRequiresRosterLinkOrSeparateGrantEvenIfArtIdMatches()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            var source = new PaperdollCatalog();
            var mount = new PaperdollMountDef { SkinId = 100024, OfficialPetId = 24, Name = "迈克风" };
            source.V1Mounts.Add(mount);
            source.V1Mounts.Add(catalog.V1Mounts[0]);
            var pet = save.AddPet(24);
            save.CollectedUnitIds.Add(551); // The local unit for Golden Dragon is 9001.
            Assert.AreEqual(0, PaperdollService.SyncOwnedPetMounts(save, source));
            Assert.IsFalse(PaperdollService.TryToggleMountByPet(save, source, pet, out _));
            Assert.IsFalse(PaperdollService.TrySetMount(save, source, mount.SkinId, out _));
            var reward = RewardEntry.Mount(mount);
            Assert.AreEqual(1, RewardService.GrantRewards(save, new[] { reward, reward }).Granted.Count);
            Assert.IsTrue(PaperdollService.TrySetMount(save, source, mount.SkinId, out _));
            Assert.AreEqual(mount.SkinId, PlayerSaveProfile.FromJson(save.ToJson()).Paperdoll.ActiveMountSkinId);
        }

        [Test]
        public void QiqiChangeRequiresOwnershipAndUnfollowPreservesForm()
        {
            var save = PlayerSaveProfile.CreateNew(1, "A");
            Assert.IsFalse(PaperdollService.TrySetQiqi(save, catalog, 30002));
            Assert.AreEqual(30001, save.Paperdoll.ActiveQiqiId);
            var grant = RewardEntry.Qiqi(catalog.QiqiForms[1]);
            Assert.AreEqual("蓝翼奇奇", grant.DisplayName);
            RewardService.GrantRewards(save, new[] { grant });
            Assert.IsTrue(PaperdollService.TrySetQiqi(save, catalog, 30002));
            Assert.IsTrue(save.Paperdoll.QiqiFollowing);
            Assert.IsTrue(PaperdollService.TrySetQiqi(save, catalog, 0));
            save = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.IsFalse(save.Paperdoll.QiqiFollowing);
            Assert.AreEqual(30002, save.Paperdoll.ActiveQiqiId);
            Assert.IsTrue(PaperdollService.TrySetQiqi(save, catalog, 30002));
            Assert.IsTrue(save.Paperdoll.QiqiFollowing);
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
        public void InstalledCollectionHasBothStatesForEveryRideLayerAndQiqi()
        {
            const string root = "ExternalData/packs/base/paperdoll/";
            const string ui = root + "ui/collections/";
            if (!Directory.Exists(ui)) return;
            var source = PaperdollCatalogReader.Parse(File.ReadAllText(root + "paperdoll_catalog.json"));
            void CheckPair(string key)
            {
                Assert.IsTrue(File.Exists(ui + key + ".png"), key);
                Assert.IsTrue(File.Exists(ui + key + "_locked.png"), key);
            }
            bool large = Directory.Exists(ui + "ride4x");
            if (large)
            {
                Assert.IsTrue(File.Exists(ui + "ride_on.png"));
                Assert.IsTrue(File.Exists(ui + "ride_off.png"));
                foreach (var item in source.Items)
                {
                    var skin = PaperdollCatalogReader.ParseSkinMeta(File.ReadAllText(root + "skins/" + item.SkinKey + ".json"));
                    foreach (var part in skin.Parts)
                        if (part.Rows[part.Rows.Length > 6 ? 6 : 0][0] != null)
                            Assert.IsTrue(File.Exists(ui + "ride4x/" + part.No + ".png"), part.No);
                }
            }
            Assert.AreEqual(26, source.V1Mounts.Count(m => m.IsPetMount));
            foreach (var mount in source.V1Mounts)
            {
                var skin = PaperdollCatalogReader.ParseSkinMeta(File.ReadAllText(root + "skins/" + mount.SkinKey + ".json"));
                Assert.AreEqual(mount.SkinId, skin.Id);
                foreach (var part in skin.Parts)
                    if (part.Rows[6][0] != null) CheckPair((large ? "ride4x/" : "") + part.No);
            }
            foreach (var form in source.QiqiForms) CheckPair(form.Id.ToString());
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

        [Test]
        public void DailyBoardPersistsAndAllowsOneUnfinishedRandomReplacement()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");
            var now = new DateTime(2027, 1, 6, 14, 0, 0);
            var data = DailyDiamondTaskService.EnsureCurrentPeriod(save, now);
            var board = DailyDiamondTaskService.Today(data).ToList();
            Assert.AreEqual(6, data.TodayIds.Distinct().Count());
            Assert.AreEqual(DailyTaskKind.Login, board[0].Kind);
            Assert.AreEqual(DailyTaskKind.Battle, board[1].Kind);
            Assert.AreEqual(1, DailyDiamondTaskService.CountClaimable(save, now));
            Assert.IsFalse(DailyDiamondTaskService.TryReplace(save, board[1].Id, now));
            DailyDiamondTaskService.RecordEvent(save, board[2].Kind, 1, now);
            Assert.IsFalse(DailyDiamondTaskService.TryReplace(save, board[2].Id, now));
            Assert.IsTrue(DailyDiamondTaskService.TryReplace(save, board[3].Id, now));
            Assert.IsFalse(data.TodayIds.Contains(board[3].Id));
            Assert.IsFalse(DailyDiamondTaskService.ClaimTask(save, board[3].Id, now).Success);
            var loaded = PlayerSaveProfile.FromJson(save.ToJson());
            CollectionAssert.AreEqual(data.TodayIds, DailyDiamondTaskService.EnsureCurrentPeriod(loaded, now).TodayIds);
            Assert.IsFalse(DailyDiamondTaskService.TryReplace(loaded, board[4].Id, now));
            Assert.IsFalse(DailyDiamondTaskService.EnsureCurrentPeriod(loaded, now.AddDays(1)).Replaced);
        }

        [Test]
        public void DailyClaimsIncludeNewTiersButNeverConsumeWeeklyChest()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");
            var now = new DateTime(2027, 1, 6);
            var data = DailyDiamondTaskService.EnsureCurrentPeriod(save, now);
            data.WeeklyActivePoints = 200;
            long before = save.GetCurrency(CurrencyIds.Diamond);
            var board = DailyDiamondTaskService.Today(data).ToList();
            foreach (var t in board.Take(5))
                DailyDiamondTaskService.RecordEvent(save, t.Kind, 1, now);
            Assert.AreEqual(120, DailyDiamondTaskService.ClaimAll(save, now).DiamondsGranted);
            Assert.IsFalse(DailyDiamondTaskService.ClaimAll(save, now).Success);
            Assert.IsFalse(DailyDiamondTaskService.ClaimDailyMilestone(save, 3, now).Success);
            Assert.IsFalse(DailyDiamondTaskService.ClaimTask(save, board[0].Id, now).Success);
            DailyDiamondTaskService.RecordEvent(save, board[5].Kind, 1, now);
            var extra = DailyDiamondTaskService.ClaimTask(save, board[5].Id, now);
            Assert.AreEqual(0, extra.ActivePointsGranted);
            Assert.AreEqual(10, extra.DiamondsGranted);
            Assert.AreEqual(before + 130, save.GetCurrency(CurrencyIds.Diamond));
            Assert.AreEqual(100, data.DailyActivePoints);
            Assert.AreEqual(300, data.WeeklyActivePoints);
            Assert.AreEqual(1, DailyDiamondTaskService.CountClaimable(save, now));
            Assert.IsFalse(data.ClaimedWeeklyChest);
        }

        [Test]
        public void SundayMakeupUnlocksStoredChestWithoutInventingOfflineDays()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");
            var sunday = new DateTime(2027, 1, 10, 23, 59, 59);
            var data = DailyDiamondTaskService.EnsureCurrentPeriod(save, sunday);
            data.WeeklyActivePoints = 260;
            DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.Battle, 1, sunday);
            Assert.IsFalse(DailyDiamondTaskService.ClaimWeeklyChest(save, sunday).Success);
            var later = sunday.AddDays(15);
            long before = save.GetCurrency(CurrencyIds.Diamond);
            DailyDiamondTaskService.EnsureCurrentPeriod(save, later);
            Assert.AreEqual(40, data.MakeupDiamonds);
            Assert.AreEqual(before + 40, save.GetCurrency(CurrencyIds.Diamond));
            Assert.AreEqual(0, data.WeeklyActivePoints);
            Assert.AreEqual(0, data.DailyActivePoints);
            Assert.AreEqual(1, data.PendingWeeks.Count);
            Assert.AreEqual(2, DailyDiamondTaskService.CountClaimable(save, later));
            var loaded = PlayerSaveProfile.FromJson(save.ToJson());
            var prize = DailyDiamondTaskService.ClaimWeeklyChest(loaded, later);
            Assert.IsTrue(prize.Success);
            Assert.AreEqual(before + 40 + prize.DiamondsGranted, loaded.GetCurrency(CurrencyIds.Diamond));
            Assert.AreEqual(DailyDiamondTaskService.ClaimWeeklyChest(save, later).Bonus, prize.Bonus);
            Assert.IsFalse(loaded.DailyDiamondTask.ClaimedWeeklyChest);
            Assert.IsFalse(DailyDiamondTaskService.ClaimWeeklyChest(PlayerSaveProfile.FromJson(loaded.ToJson()), later).Success);
        }

        [Test]
        public void LegacyDailyBoardSettlesEarnedRewardsOnceOnUpgrade()
        {
            var save = PlayerSaveProfile.CreateNew(1, "旧档");
            var now = new DateTime(2027, 1, 7, 12, 0, 0);
            var data = save.DailyDiamondTask;
            data.LastResetDate = DailyDiamondTaskService.LocalDateKey(now);
            data.LastWeekKey = DailyDiamondTaskService.LocalWeekKey(now);
            data.ClaimedTaskIds.Add("daily_login");
            data.DailyActivePoints = data.WeeklyActivePoints = 20;
            data.TaskProgress["daily_login"] = data.TaskProgress["daily_battle_win"] = 1;
            long before = save.GetCurrency(CurrencyIds.Diamond);
            DailyDiamondTaskService.EnsureCurrentPeriod(save, now);
            Assert.AreEqual(before + 30, save.GetCurrency(CurrencyIds.Diamond));
            Assert.AreEqual(45, data.WeeklyActivePoints);
            Assert.IsFalse(DailyDiamondTaskService.ClaimTask(save, "daily_battle", now).Success);
            Assert.IsFalse(DailyDiamondTaskService.ClaimDailyMilestone(save, 0, now).Success);
            var loaded = PlayerSaveProfile.FromJson(save.ToJson());
            DailyDiamondTaskService.EnsureCurrentPeriod(loaded, now);
            Assert.AreEqual(before + 30, loaded.GetCurrency(CurrencyIds.Diamond));
            Assert.AreEqual(10, DailyDiamondTaskService.ClaimAll(loaded, now).DiamondsGranted);
        }

        [Test]
        public void StoredWeeklyChestsAreIndependentFromCurrentWeekAndOneClick()
        {
            var save = PlayerSaveProfile.CreateNew(1, "探险家");
            var now = new DateTime(2027, 1, 4);
            for (int i = 0; i < 3; i++)
            {
                var data = DailyDiamondTaskService.EnsureCurrentPeriod(save, now.AddDays(7 * i));
                data.WeeklyActivePoints = 300;
            }
            var current = now.AddDays(14);
            var loaded = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(2, loaded.DailyDiamondTask.PendingWeeks.Count);
            Assert.AreEqual(20, DailyDiamondTaskService.ClaimAll(loaded, current).DiamondsGranted);
            for (int count = 3; count > 0; count--)
            {
                Assert.AreEqual(count, DailyDiamondTaskService.CountClaimable(loaded, current));
                Assert.IsTrue(DailyDiamondTaskService.ClaimWeeklyChest(loaded, current).Success);
                loaded = PlayerSaveProfile.FromJson(loaded.ToJson());
            }
            Assert.IsTrue(loaded.DailyDiamondTask.ClaimedWeeklyChest);
            Assert.IsFalse(DailyDiamondTaskService.ClaimWeeklyChest(loaded, current).Success);
        }

        [Test]
        public void DailyPoolSkipsUnavailableSystemsAndDistributesActivities()
        {
            var save = PlayerSaveProfile.CreateNew(1, "冒险家");
            save.CreatedUtc = "2027-01-01";
            var now = new DateTime(2027, 1, 4);
            var seen = new HashSet<DailyTaskKind>();
            for (int i = 0; i < 30; i++)
            {
                var day = DailyDiamondTaskService.EnsureCurrentPeriod(save, now.AddDays(i));
                var tasks = DailyDiamondTaskService.Today(day).ToArray();
                Assert.AreEqual(6, tasks.Length);
                Assert.LessOrEqual(tasks.Count(t => t.Kind is DailyTaskKind.TalkDing or DailyTaskKind.TalkDragon), 1);
                foreach (var task in tasks) seen.Add(task.Kind);
            }
            foreach (var kind in new[] { DailyTaskKind.Mount, DailyTaskKind.Qiqi, DailyTaskKind.Swim,
                DailyTaskKind.Quest, DailyTaskKind.LevelUp })
                Assert.IsFalse(seen.Contains(kind), kind.ToString());
            Assert.IsTrue(seen.Contains(DailyTaskKind.Minigame));
            Assert.IsTrue(seen.Contains(DailyTaskKind.Style), "新手帽子、服装和鞋子可以直接换装");
            save.DailyDiamondTask.SwimmingAvailable = true;
            save.Paperdoll.UnlockedMountSkinIds.Add(101);
            save.Paperdoll.UnlockedClothIds.Add(102);
            save.Paperdoll.UnlockedQiqiIds.Add(30002);
            for (int i = 30; i < 90; i++)
            {
                var day = DailyDiamondTaskService.EnsureCurrentPeriod(save, now.AddDays(i));
                var tasks = DailyDiamondTaskService.Today(day).ToArray();
                Assert.LessOrEqual(tasks.Count(t => t.GoAction == "card"), 1);
                foreach (var task in tasks) seen.Add(task.Kind);
            }
            Assert.IsTrue(seen.Contains(DailyTaskKind.Swim));
            Assert.IsTrue(seen.Contains(DailyTaskKind.Mount));
            Assert.IsTrue(seen.Contains(DailyTaskKind.Qiqi));
        }

        [Test]
        public void WeeklyChestHasFourLuckyTiersAndDistinctPracticalSupplies()
        {
            var bonuses = new HashSet<int>();
            var now = new DateTime(2027, 1, 4);
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");
            save.CreatedUtc = "2027-01-01";
            for (int i = 0; i < 200; i++, now = now.AddDays(7))
            {
                var data = DailyDiamondTaskService.EnsureCurrentPeriod(save, now);
                data.WeeklyActivePoints = 300;
                var prize = DailyDiamondTaskService.ClaimWeeklyChest(save, now);
                Assert.IsTrue(prize.Success);
                Assert.AreEqual(200 + prize.Bonus, prize.DiamondsGranted);
                bonuses.Add(prize.Bonus);
                Assert.That(prize.Supplies.Granted.Count, Is.InRange(1, 2));
                Assert.AreEqual(prize.Supplies.Granted.Count, prize.Supplies.Granted.Select(r => r.Source.AssetId).Distinct().Count());
                Assert.IsFalse(DailyDiamondTaskService.ClaimWeeklyChest(save, now).Success);
            }
            CollectionAssert.AreEquivalent(new[] { 24, 48, 66, 99 }, bonuses);
        }

        [Test]
        public void BlindBoxQuoteIsReadOnlyAndBoundToSaveDaySlotAndPrice()
        {
            var now = new DateTime(2027, 1, 6, 23, 59, 59);
            var save = PlayerSaveProfile.CreateNew(1, "选盒");
            save.AddCurrency(CurrencyIds.Diamond, 80);
            var data = CosmeticBlindBoxService.EnsureDailyPool(save, catalog, now);
            var entry = data.PoolEntries.First();
            Assert.IsTrue(CosmeticBlindBoxService.TryToggleLock(save, catalog, entry.EntryKey, out _, out _, now));
            var before = save.ToJson();
            Assert.IsNull(CosmeticBlindBoxService.QuoteBox(save, -1));
            Assert.IsFalse(CosmeticBlindBoxService.TryOpenBox(save, catalog, null, out _, out _, now));
            var quote = CosmeticBlindBoxService.QuoteBox(save, entry.BoxIndex);
            Assert.AreEqual(0, quote.DiamondCost);
            Assert.AreEqual(before, save.ToJson(), "Leaving without confirmation must not change any save data.");

            var other = PlayerSaveProfile.FromJson(before);
            Assert.IsFalse(CosmeticBlindBoxService.TryOpenBox(other, catalog, quote, out _, out _, now));
            Assert.IsFalse(CosmeticBlindBoxService.TryOpenBox(save, catalog, quote, out _, out _, now.AddSeconds(1)));
            Assert.AreEqual(before, save.ToJson());
            string key = entry.EntryKey;
            entry.EntryKey = "replacement";
            Assert.IsFalse(CosmeticBlindBoxService.TryOpenBox(save, catalog, quote, out _, out _, now));
            entry.EntryKey = key;
            data.FreeDrawUsed = true;
            Assert.IsFalse(CosmeticBlindBoxService.TryOpenBox(save, catalog, quote, out _, out _, now));
            Assert.AreEqual(80, save.GetCurrency(CurrencyIds.Diamond));
            Assert.AreEqual(key, data.LockedEntryKey);
            Assert.IsFalse(entry.Opened);

            var paid = CosmeticBlindBoxService.QuoteBox(save, entry.BoxIndex);
            Assert.AreEqual(40, paid.DiamondCost);
            Assert.IsTrue(CosmeticBlindBoxService.TryOpenBox(save, catalog, paid, out var reward, out _, now));
            Assert.AreSame(entry, reward.Entry);
            Assert.IsNull(CosmeticBlindBoxService.QuoteBox(save, entry.BoxIndex));
            Assert.IsFalse(CosmeticBlindBoxService.TryOpenBox(save, catalog, paid, out _, out _, now));
            Assert.AreEqual(40, save.GetCurrency(CurrencyIds.Diamond));
        }

        [Test]
        public void BlindBoxHoldRequiresMatchingReleaseAndNeverRearmsOnReentry()
        {
            // Like the reward pager, the input gate runs without Unity native bindings.
            var type = Type.GetType("Aoqi.Runtime.UI.BlindBoxHold, Aoqi.Runtime", true);
            int started = 0, released = 0, cancelled = 0;
            var hold = Activator.CreateInstance(type, new Action(() => started++),
                new Action(() => released++), new Action(() => cancelled++));
            void Send(string method, params object[] args) => type.GetMethod(method).Invoke(hold, args);
            Send("Begin", -1);
            Send("Begin", 2);
            Send("End", 2, true);
            Send("Move", -1, true);
            Assert.AreEqual(1, started);
            Assert.AreEqual(0, released);
            Send("Move", -1, false);
            Send("Move", -1, true);
            Send("End", -1, true);
            Assert.AreEqual(1, cancelled);
            Send("Begin", -1);
            Send("Cancel");
            Send("End", -1, true);
            Send("Begin", -1);
            Send("End", -1, false);
            Assert.AreEqual(3, cancelled);
            Assert.AreEqual(0, released);
            Send("Begin", -1);
            Send("End", -1, true);
            Send("End", -1, true);
            Send("Cancel");
            Assert.AreEqual(1, released);
            Assert.AreEqual(3, cancelled);
        }

        [Test]
        public void BlindBoxSuitAwardsOnlyMissingPartsWithoutEquipping()
        {
            var now = new DateTime(2027, 1, 6);
            var save = PlayerSaveProfile.CreateNew(1, "套装");
            save.Paperdoll.UnlockedClothIds.Add(15);
            var equipped = save.Paperdoll.EquippedClothIds.ToArray();
            var pool = CosmeticBlindBoxService.EnsureDailyPool(save, catalog, now);
            var suit = pool.PoolEntries.Single(e => e.Kind == BlindBoxRewardKind.Suit);
            var quote = CosmeticBlindBoxService.QuoteBox(save, suit.BoxIndex);
            Assert.IsTrue(CosmeticBlindBoxService.TryOpenBox(save, catalog, quote, out var reward, out _, now));
            CollectionAssert.AreEqual(new[] { 16 }, reward.NewlyUnlockedClothIds);
            var piece = CosmeticBlindBoxService.BuildReceipt(catalog, new[] { reward }).Single();
            Assert.AreEqual(BlindBoxRewardKind.SingleItem, piece.Kind);
            Assert.AreEqual(16, piece.TargetId);
            Assert.AreEqual(suit.Rarity, piece.Rarity);
            Assert.AreEqual(BlindBoxRewardKind.Suit, reward.Entry.Kind);
            CollectionAssert.AreEqual(equipped, save.Paperdoll.EquippedClothIds);
        }

        [Test]
        public void BlindBoxReceiptExpandsSuitAcrossPagesAndKeepsOtherRewardsInOrder()
        {
            var draws = new List<BlindBoxDrawOutcome>
            {
                new()
                {
                    Entry = new() { Kind = BlindBoxRewardKind.Suit, DisplayName = "星光" },
                    NewlyUnlockedClothIds = new() { 15, 16 }
                },
                new() { Entry = new() { Kind = BlindBoxRewardKind.QiqiForm, TargetId = 30002 } },
                new() { Entry = new() { Kind = BlindBoxRewardKind.Mount, TargetId = 100990 } }
            };
            for (int i = 1; i <= 9; i++)
                draws.Add(new BlindBoxDrawOutcome { Entry = new() { Kind = BlindBoxRewardKind.SingleItem, TargetId = i } });
            var receipt = CosmeticBlindBoxService.BuildReceipt(catalog, draws);
            Assert.AreEqual(13, receipt.Count);
            Assert.AreEqual(15, receipt[0].TargetId);
            Assert.AreEqual(16, receipt[1].TargetId);
            StringAssert.Contains("星光", receipt[0].Subtitle);
            Assert.AreEqual(BlindBoxRewardKind.QiqiForm, receipt[2].Kind);
            Assert.AreEqual(BlindBoxRewardKind.Mount, receipt[3].Kind);
            Assert.AreEqual(9, receipt[12].TargetId);
            Assert.AreEqual(12, draws.Count);
        }

        [Test]
        public void CosmeticBlindBoxGeneratesFiniteNoDuplicatePoolSupportsFreeDrawLockCarryAndDrawAll()
        {
            const string catFile = "ExternalData/packs/base/paperdoll/paperdoll_catalog.json";
            var realCatalog = File.Exists(catFile) ? PaperdollCatalogReader.Parse(File.ReadAllText(catFile)) : catalog;
            if (realCatalog.Items.Count < 30) return;

            var day1 = new DateTime(2027, 1, 6, 12, 0, 0);
            var day2 = new DateTime(2027, 1, 7, 0, 2, 0);

            var saveA = PlayerSaveProfile.CreateNew(1, "小奥奇A");
            saveA.CreatedUtc = "2027-01-01 10:00";
            var saveB = PlayerSaveProfile.CreateNew(2, "小奥奇B");
            saveB.CreatedUtc = "2027-01-02 10:00";

            var poolA = CosmeticBlindBoxService.EnsureDailyPool(saveA, realCatalog, day1);
            var poolB = CosmeticBlindBoxService.EnsureDailyPool(saveB, realCatalog, day1);

            Assert.AreEqual(12, poolA.PoolEntries.Count);
            Assert.AreEqual(1, poolA.PoolEntries.Count(e => e.Role == BlindBoxRole.Grand));
            Assert.AreEqual(2, poolA.PoolEntries.Count(e => e.Role == BlindBoxRole.Featured));
            Assert.AreEqual(9, poolA.PoolEntries.Count(e => e.Role == BlindBoxRole.Daily));
            Assert.AreEqual(12, poolA.PoolEntries.Select(e => e.EntryKey).Distinct().Count());
            Assert.AreEqual(12, poolA.PoolEntries.Select(e => e.BoxIndex).Distinct().Count());

            // Strict suit isolation: no SingleItem slot belongs to any Suit in catalog!
            var allSuitItems = new HashSet<int>(realCatalog.Suits.SelectMany(s => s.ItemIds));
            foreach (var e in poolA.PoolEntries.Where(x => x.Kind == BlindBoxRewardKind.SingleItem))
                Assert.IsFalse(allSuitItems.Contains(e.TargetId), $"SingleItem {e.TargetId} should not splinter a Suit!");

            // Reloading the same day keeps identical pool; different save slot gets independent pool
            var keysA1 = poolA.PoolEntries.Select(e => e.EntryKey).ToList();
            var reloadedA = PlayerSaveProfile.FromJson(saveA.ToJson());
            var keysA2 = CosmeticBlindBoxService.EnsureDailyPool(reloadedA, realCatalog, day1).PoolEntries.Select(e => e.EntryKey).ToList();
            CollectionAssert.AreEqual(keysA1, keysA2);
            CollectionAssert.AreNotEqual(keysA1, poolB.PoolEntries.Select(e => e.EntryKey).ToList());

            // The selected physical slot is independent of catalogue order.
            for (int i = 0; i < poolB.PoolEntries.Count; i++)
                poolB.PoolEntries[i].BoxIndex = poolB.PoolEntries.Count - 1 - i;
            var chosen = CosmeticBlindBoxService.QuoteBox(saveB, 7);
            Assert.IsTrue(CosmeticBlindBoxService.TryOpenBox(saveB, realCatalog, chosen, out var picked, out _, day1));
            Assert.AreEqual(7, picked.Entry.BoxIndex);
            Assert.IsFalse(poolB.PoolEntries.Last().Opened);

            // Lock the featured jackpot regardless of which category it rolled.
            var grand = poolA.PoolEntries.Single(e => e.Role == BlindBoxRole.Grand);
            Assert.IsTrue(CosmeticBlindBoxService.TryToggleLock(saveA, realCatalog, grand.EntryKey, out bool locked, out _, day1));
            Assert.IsTrue(locked);

            // First draw is FREE (0 diamonds), even with 0 diamonds in wallet!
            var nonSuit = poolA.PoolEntries.First(e => e.Role == BlindBoxRole.Daily);
            var free = CosmeticBlindBoxService.QuoteBox(saveA, nonSuit.BoxIndex);
            Assert.IsTrue(CosmeticBlindBoxService.TryOpenBox(saveA, realCatalog, free, out var freeOut, out _, day1));
            Assert.IsTrue(freeOut.WasFree);
            Assert.AreEqual(0, freeOut.DiamondCost);
            Assert.IsTrue(saveA.Paperdoll.UnlockedClothIds.Contains(nonSuit.TargetId));
            Assert.IsTrue(CosmeticBlindBoxService.TryEquipOutcome(saveA, realCatalog, freeOut.Entry));

            // Second draw fails when diamonds < 40, succeeds once funded
            var nextBox = poolA.PoolEntries.First(e => !e.Opened && e.EntryKey != grand.EntryKey);
            var paid = CosmeticBlindBoxService.QuoteBox(saveA, nextBox.BoxIndex);
            Assert.IsFalse(CosmeticBlindBoxService.TryOpenBox(saveA, realCatalog, paid, out _, out string err, day1));
            Assert.IsTrue(err.Contains("钻石任务"));
            saveA.AddCurrency(CurrencyIds.Diamond, 40);
            Assert.IsTrue(CosmeticBlindBoxService.TryOpenBox(saveA, realCatalog, paid, out var paidOut, out _, day1));
            Assert.AreEqual(40, paidOut.DiamondCost);

            // Advance to Day 2 (00:02): locked jackpot MUST carry into Day 2 pool and lock resets!
            var poolDay2 = CosmeticBlindBoxService.EnsureDailyPool(saveA, realCatalog, day2);
            Assert.IsFalse(poolDay2.FreeDrawUsed);
            Assert.IsTrue(string.IsNullOrEmpty(poolDay2.LockedEntryKey));
            Assert.IsTrue(poolDay2.PoolEntries.Any(e => e.EntryKey == grand.EntryKey));

            // Draw All Remaining clears the entire pool in one go with exact cost math!
            int expectedAllCost = CosmeticBlindBoxService.DrawAllCost(poolDay2);
            Assert.AreEqual((poolDay2.PoolEntries.Count - 1) * CosmeticBlindBoxService.DrawCostDiamonds, expectedAllCost);
            saveA.AddCurrency(CurrencyIds.Diamond, expectedAllCost);
            Assert.IsTrue(CosmeticBlindBoxService.TryOpenAllRemaining(saveA, realCatalog, out var allOuts, out int spent, out _, day2));
            Assert.AreEqual(expectedAllCost, spent);
            Assert.AreEqual(poolDay2.PoolEntries.Count, allOuts.Count);
            Assert.AreEqual(0, CosmeticBlindBoxService.RemainingUnopenedCount(poolDay2));
            Assert.IsTrue(CosmeticBlindBoxService.IsOwned(saveA, realCatalog, grand.Kind, grand.TargetId));
            string settled = saveA.ToJson();
            var receipt = CosmeticBlindBoxService.BuildReceipt(realCatalog, allOuts);
            Assert.AreEqual(allOuts.Sum(d => d.Entry.Kind == BlindBoxRewardKind.Suit
                ? d.NewlyUnlockedClothIds.Count : 1), receipt.Count);
            Assert.IsTrue(receipt.All(e => e.Kind != BlindBoxRewardKind.Suit && !string.IsNullOrWhiteSpace(e.DisplayName)));
            Assert.AreEqual(settled, saveA.ToJson());
        }

        [Test]
        public void InstalledDiamondTaskAndBlindBoxAssetsAndShadersExist()
        {
            const string basePack = "ExternalData/packs/base/";
            if (!Directory.Exists(basePack + "ui/diamond_task")) return;

            string[] required =
            {
                "ui/world_hud/top_hud_card_bg.png",
                "ui/world_hud/top_hud_card_bar.png",
                "ui/world_hud/top_hud_card_layout.json",
                "ui/world_hud/story_card_clean.png",
                "ui/world_hud/dock_action_art.png",
                "ui/world_hud/dock_action_art_over.png",
                "ui/world_hud/dock_dictionary_art.png",
                "ui/world_hud/dock_dictionary_art_over.png",
                "ui/world_hud/dock_prebattle_art.png",
                "ui/world_hud/dock_prebattle_art_over.png",
                "ui/world_hud/cosmetic_blindbox_art.png",
                "ui/world_hud/diamond_task_art.png",
                "ui/world_hud/kingroad_art.png",
                "ui/world_hud/badges/badge_shoucimianfei.png",
                "ui/world_hud/badges/badge_shoucimianfei.json",
                "ui/world_hud/badges/badge_kelingjiangla.png",
                "ui/world_hud/badges/badge_kelingjiangla.json",
                "ui/world_hud/badges/badge_yourenwula.png",
                "ui/world_hud/badges/badge_yourenwula.json",
                "ui/diamond_task/panel_bg.png",
                "ui/diamond_task/btn_close.png",
                "ui/diamond_task/btn_claim.png",
                "ui/diamond_task/stamp_claimed.png",
                "ui/diamond_task/milestone_node.png",
                "ui/diamond_task/diamond_icon.png",
                "ui/proficient/pill_navy.png",
                "ui/diamond_task/weekly_chest.png",
                "ui/diamond_task/task_card_bg.png",
                "ui/diamond_task/task_state_1.png",
                "ui/diamond_task/task_state_2.png",
                "ui/diamond_task/openbox_bg.png",
                "ui/diamond_task/btn_openbox.png",
                "ui/diamond_task/layout.json",
                "ui/cosmetic_blindbox/badge_free.png",
                "ui/cosmetic_blindbox/classic/album.png",
                "ui/cosmetic_blindbox/classic/close.png",
                "ui/cosmetic_blindbox/classic/sealed.png",
                "ui/cosmetic_blindbox/classic/chosen.png",
                "ui/cosmetic_blindbox/classic/opened.png",
                "ui/cosmetic_blindbox/classic/slot.png",
                "ui/cosmetic_blindbox/classic/highlight.png",
                "ui/cosmetic_blindbox/classic/heart.png",
                "ui/cosmetic_blindbox/classic/won.png",
                "ui/cosmetic_blindbox/classic/confirm.png",
                "ui/cosmetic_blindbox/classic/btn_single.png",
                "ui/cosmetic_blindbox/classic/btn_all.png",
                "ui/cosmetic_blindbox/classic/btn_tasks.png",
                "ui/cosmetic_blindbox/classic/btn_restore.png",
                "ui/cosmetic_blindbox/classic/btn_keep.png",
                "ui/cosmetic_blindbox/classic/btn_release.png",
                "ui/cosmetic_blindbox/classic/btn_ok.png",
                "ui/cosmetic_blindbox/classic/btn_back.png",
                "ui/cosmetic_blindbox/classic/btn_skip.png",
                "ui/cosmetic_blindbox/classic/btn_equip.png",
                "ui/cosmetic_blindbox/classic/btn_ride.png",
                "ui/cosmetic_blindbox/classic/btn_follow.png",
                "ui/cosmetic_blindbox/classic/btn_accept.png",
                "ui/cosmetic_blindbox/classic/btn_used.png",
                "ui/cosmetic_blindbox/classic/base.png",
                "ui/cosmetic_blindbox/classic/lid.png",
                "ui/cosmetic_blindbox/classic/sky.png",
                "ui/cosmetic_blindbox/classic/dial.png",
                "ui/cosmetic_blindbox/classic/orbit.png",
                "ui/cosmetic_blindbox/classic/wing.png",
                "ui/cosmetic_blindbox/classic/rays.png",
                "ui/cosmetic_blindbox/classic/shine.png",
                "ui/cosmetic_blindbox/classic/spark.png",
                "ui/cosmetic_blindbox/classic/star.png",
                "ui/cosmetic_blindbox/classic/glint.png",
                "ui/cosmetic_blindbox/classic/crest.png",
                "ui/cosmetic_blindbox/classic/pool.png",
                "ui/cosmetic_blindbox/classic/glow.png",
                "ui/cosmetic_blindbox/classic/prize.png",
            };
            foreach (string rel in required)
                Assert.IsTrue(File.Exists(basePack + rel), rel);

            Assert.IsTrue(File.Exists("Assets/_Project/Resources/Shaders/UIHolographicFoil.shader"));
            Assert.IsTrue(File.Exists("Assets/_Project/Resources/Shaders/UIRadiantBurst.shader"));
        }

        [Test]
        public void ActionPanelV2DualFlyFormAndTenShootCardsWorkEndToEnd()
        {
            const string root = "ExternalData/packs/base/paperdoll/";
            if (!File.Exists(root + "paperdoll_catalog.json")) return;
            var catalog = PaperdollCatalogReader.Parse(File.ReadAllText(root + "paperdoll_catalog.json"));

            // 1. All 10 shoot cards + fixed official VFX bindings + dual-state flight button
            Assert.AreEqual(10, catalog.ShootCards.Count);
            Assert.AreEqual("vfx/shoot/shoot_6_beam", catalog.ShootCards.Single(c => c.Id == 3).Beam);
            Assert.AreEqual("vfx/shoot/shoot_6_bump", catalog.ShootCards.Single(c => c.Id == 3).Bump);
            Assert.AreEqual("vfx/shoot/shoot_9_beam", catalog.ShootCards.Single(c => c.Id == 4).Beam);
            Assert.AreEqual("vfx/shoot/shoot_9_bump", catalog.ShootCards.Single(c => c.Id == 4).Bump);
            Assert.IsTrue(File.Exists(root + "ui/action/sp_btn_fly_land.png"));
            Assert.IsTrue(File.Exists(root + "ui/action/slot_empty.png"));
            foreach (var card in catalog.ShootCards)
            {
                Assert.IsTrue(File.Exists(root + card.Icon), card.Icon);
                Assert.IsTrue(File.Exists(root + $"ui/action/qkey_{card.Key}.png"), card.Key);
                Assert.IsTrue(File.Exists(root + card.Beam + ".png"), card.Beam);
                Assert.IsTrue(File.Exists(root + card.Bump + ".png"), card.Bump);
                Assert.IsTrue(File.ReadAllText(root + card.Beam + ".json").Contains("\"frameWidth\""), card.Beam);
                Assert.IsTrue(File.ReadAllText(root + card.Bump + ".json").Contains("\"frameWidth\""), card.Bump);
                Assert.IsFalse(string.IsNullOrEmpty(card.EffectKind), card.Name);
            }

            // 2. Dual-form flyer (722 <-> 734) real switch + disabled when not wearing dual-form
            var save = PlayerSaveProfile.CreateNew(1, "DualFly");
            Assert.AreEqual(0, PaperdollService.GetWearingDualFlyForm(save, catalog));
            Assert.IsFalse(PaperdollService.TrySwitchDualFlyForm(save, catalog, 2, null, out _));

            save.Paperdoll.UnlockedClothIds.Add(722);
            save.Paperdoll.EquippedClothIds.Add(722);
            Assert.AreEqual(1, PaperdollService.GetWearingDualFlyForm(save, catalog));
            Assert.IsFalse(PaperdollService.TrySwitchDualFlyForm(save, catalog, 1, null, out _));
            Assert.IsTrue(PaperdollService.TrySwitchDualFlyForm(save, catalog, 2, null, out _));
            Assert.AreEqual(2, PaperdollService.GetWearingDualFlyForm(save, catalog));
            Assert.IsTrue(save.Paperdoll.EquippedClothIds.Contains(734));
            Assert.IsFalse(save.Paperdoll.EquippedClothIds.Contains(722));

            Assert.IsTrue(PaperdollService.TrySwitchDualFlyForm(save, catalog, 1, null, out _));
            Assert.AreEqual(1, PaperdollService.GetWearingDualFlyForm(save, catalog));
            Assert.IsTrue(save.Paperdoll.EquippedClothIds.Contains(722));
        }
    }
}
