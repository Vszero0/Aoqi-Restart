using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;
using static Aoqi.Tests.EditMode.Fixtures;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public class SaveProfileTests
    {
        static string ReadOverlayRoster() => File.ReadAllText(
            Path.Combine(Directory.GetCurrentDirectory(), "Assets", "_Project", "Configs", "world-roster-overlay.json"),
            new UTF8Encoding(false, true));

        [Test]
        public void CombinedRosterIncludesThreeClassicStartersAndBattlesDeterministically()
        {
            var catalog = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(), ReadOverlayRoster());
            Assert.AreEqual(63, catalog.Count);
            Assert.AreEqual("小爆", catalog[1].Name);
            Assert.AreEqual(Element.火, catalog[1].Element);
            Assert.AreEqual("小酷", catalog[4].Name);
            Assert.AreEqual(Element.草, catalog[4].Element);
            Assert.AreEqual("小蓝", catalog[7].Name);
            Assert.AreEqual(Element.水, catalog[7].Element);
            Assert.AreEqual("诺亚", catalog[1001].Name);

            var rules = RuleSetFactory.CreateFiveKingsV1();
            var teamA = Team("P", 1, 4, 7);
            var teamB = Team("P", 7, 1, 4);
            var result = BattleEngine.Run(new BattleInput(teamA, teamB, rules, catalog, 2012));
            Assert.IsNotNull(result);
            Assert.Greater(result.Events.Count, 5);
        }

        [TestCase(ClassicStarterIds.XiaoBao, 1580)]
        [TestCase(ClassicStarterIds.XiaoKu, 1860)]
        [TestCase(ClassicStarterIds.XiaoLan, 1460)]
        public void CreateNewProfileInitializesClassicStarterInBagTacticsAndCollection(int starterId, int expectedHp)
        {
            var save = PlayerSaveProfile.CreateNew(1, "测试奥奇", gender: 1, starterUnitId: starterId);

            Assert.AreEqual(PlayerSaveProfile.CurrentSchema, save.Schema);
            Assert.AreEqual(10000, save.Gold);
            Assert.AreEqual(starterId, save.StarterUnitId);
            Assert.AreEqual(1, save.OwnedPets.Count);
            Assert.AreEqual(1, save.GetBagPets().Count);

            var pet = save.GetBagPets()[0];
            Assert.AreEqual(starterId, pet.UnitId);
            Assert.AreEqual(expectedHp, pet.MaxHp);
            Assert.AreEqual(expectedHp, pet.CurrentHp);
            Assert.AreEqual(PetStorageZone.Bag, pet.StorageZone);
            Assert.IsTrue(save.IsPetDeployed(pet.InstanceId));
            Assert.AreEqual(0, save.GetDeployedSlotIndex(pet.InstanceId));
            CollectionAssert.AreEqual(new[] { starterId, 0, 0, 0, 0 }, save.GetTeamUnitIds());
            CollectionAssert.Contains(save.CollectedUnitIds, starterId);
        }

        [Test]
        public void MigratesLegacyV1SaveJsonLosslessly()
        {
            const string v1Json = @"{
                ""slotIndex"": 2,
                ""playerName"": ""老玩家"",
                ""gender"": 1,
                ""currentMapId"": ""commercial_street"",
                ""gold"": 23456,
                ""questSummary"": ""旧存档主线"",
                ""lastPlayedUtc"": ""2026-12-15 10:00""
            }";

            var migrated = PlayerSaveProfile.FromJson(v1Json);
            Assert.IsNotNull(migrated);
            Assert.AreEqual(PlayerSaveProfile.CurrentSchema, migrated.Schema);
            Assert.AreEqual(2, migrated.SlotIndex);
            Assert.AreEqual("老玩家", migrated.PlayerName);
            Assert.AreEqual(1, migrated.Gender);
            Assert.AreEqual("commercial_street", migrated.CurrentMapId);
            Assert.AreEqual(23456, migrated.Gold);
            Assert.AreEqual(23456, migrated.Currencies[CurrencyIds.Gold]);
            Assert.AreEqual("旧存档主线", migrated.QuestSummary);
            Assert.AreEqual(1, migrated.GetBagPets().Count);
            Assert.AreEqual(ClassicStarterIds.XiaoBao, migrated.GetBagPets()[0].UnitId);
            Assert.IsTrue(migrated.IsPetDeployed(migrated.GetBagPets()[0].InstanceId));

            string reserialized = migrated.ToJson(indented: false);
            StringAssert.DoesNotContain("\"questSummary\":", reserialized);
            var roundtrip = PlayerSaveProfile.FromJson(reserialized);
            Assert.AreEqual(23456, roundtrip.Gold);
            Assert.AreEqual("旧存档主线", roundtrip.QuestSummary);
            Assert.AreEqual(1, roundtrip.GetBagPets().Count);
        }

        [Test]
        public void BothBagsHaveFiveIndependentPagesIncludingOnLegacySaves()
        {
            var save = PlayerSaveProfile.CreateNew(1, "训练师");
            Assert.AreEqual(12, PlayerSaveProfile.BagPageSize);
            Assert.AreEqual(5, PlayerSaveProfile.BagPageCount);
            Assert.AreEqual((60, 60), (save.BagCapacity, save.BossBagCapacity));
            var old = Newtonsoft.Json.Linq.JObject.Parse(save.ToJson());
            old["bagCapacity"] = 12;
            old["bossBagCapacity"] = 24;
            save = PlayerSaveProfile.FromJson(old.ToString());
            Assert.AreEqual((60, 60), (save.BagCapacity, save.BossBagCapacity));

            for (int i = 1; i < 60; i++) save.AddPet(1001);
            Assert.AreEqual(PetStorageZone.Warehouse, save.AddPet(1001).StorageZone);
            for (int i = 0; i < 60; i++) save.AddPet(954);
            Assert.AreEqual(PetStorageZone.Warehouse, save.AddPet(954).StorageZone);
            Assert.AreEqual((60, 60), (save.BagOrder.Count, save.BossBagOrder.Count));
            Assert.True(save.DeployPetToSlot(save.BagOrder[59], 1));
            Assert.True(save.DeployPetToSlot(save.BossBagOrder[59], 1, bossTactics: true));
            var loaded = PlayerSaveProfile.FromJson(save.ToJson());
            CollectionAssert.AreEqual(save.BagOrder, loaded.BagOrder);
            CollectionAssert.AreEqual(save.BossBagOrder, loaded.BossBagOrder);
            Assert.AreEqual(loaded.BagOrder[59], loaded.GetFormationSlots("P")[1]);
            Assert.AreEqual(loaded.BossBagOrder[59], loaded.GetFormationSlots("P", true)[1]);
            Assert.AreEqual(2, loaded.GetWarehousePets().Count);
        }

        [Test]
        public void LegacyOversizedBagsKeepDeployedPetsAndStoreOnlyTheExcess()
        {
            var save = PlayerSaveProfile.CreateNew(1, "训练师");
            save.BagCapacity = save.BossBagCapacity = 84;
            for (int i = 0; i < 61; i++)
            {
                save.AddPet(1001);
                save.AddPet(954);
            }
            string arena = save.BagOrder[61], boss = save.BossBagOrder[60];
            save.DeployPetToSlot(arena, 1);
            save.DeployPetToSlot(boss, 1, bossTactics: true);
            var loaded = PlayerSaveProfile.FromJson(Newtonsoft.Json.JsonConvert.SerializeObject(save));
            Assert.AreEqual((60, 60), (loaded.BagOrder.Count, loaded.BossBagOrder.Count));
            Assert.AreEqual(arena, loaded.GetFormationSlots("P")[1]);
            Assert.AreEqual(boss, loaded.GetFormationSlots("P", true)[1]);
            Assert.AreEqual(3, loaded.GetWarehousePets().Count);
            Assert.AreEqual(123, loaded.OwnedPets.Count);
        }

        [Test]
        public void BagCapacityOverflowRoutesNewPetsToWarehouse()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇");
            save.BagCapacity = 2;

            var second = save.AddPet(1001, level: 20, maxHp: 3250);
            var third = save.AddPet(1002, level: 20, maxHp: 3180);

            Assert.AreEqual(PetStorageZone.Bag, second.StorageZone);
            Assert.AreEqual(PetStorageZone.Warehouse, third.StorageZone);
            Assert.AreEqual(2, save.GetBagPets().Count);
            Assert.AreEqual(1, save.GetWarehousePets().Count);
            Assert.IsFalse(save.MovePetToBag(third.InstanceId));

            Assert.IsTrue(save.MovePetToWarehouse(second.InstanceId));
            Assert.IsTrue(save.MovePetToBag(third.InstanceId));
            Assert.AreEqual(PetStorageZone.Bag, third.StorageZone);
            Assert.AreEqual(PetStorageZone.Warehouse, second.StorageZone);
        }

        [Test]
        public void MovingDeployedPetToWarehouseAutoUndeploysAndPreventsWarehouseDeploy()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", starterUnitId: ClassicStarterIds.XiaoBao);
            var starter = save.GetBagPets()[0];
            var second = save.AddPet(1001, level: 50, maxHp: 3250);

            Assert.IsTrue(save.DeployPetToSlot(second.InstanceId, 2));
            Assert.IsTrue(save.IsPetDeployed(starter.InstanceId));
            Assert.IsTrue(save.IsPetDeployed(second.InstanceId));

            // Swap starter from slot 0 -> slot 2 (should swap with second without duplicating)
            Assert.IsTrue(save.DeployPetToSlot(starter.InstanceId, 2));
            Assert.AreEqual(2, save.GetDeployedSlotIndex(starter.InstanceId));
            Assert.AreEqual(0, save.GetDeployedSlotIndex(second.InstanceId));

            // Move deployed pet to warehouse -> auto-undeploys
            Assert.IsTrue(save.MovePetToWarehouse(starter.InstanceId));
            Assert.IsFalse(save.IsPetDeployed(starter.InstanceId));
            Assert.IsNull(save.Tactics.SlotPetInstanceIds[2]);

            // Cannot deploy a pet sitting in Warehouse
            Assert.IsFalse(save.DeployPetToSlot(starter.InstanceId, 1));
        }

        [Test]
        public void ReleaseSoftDeletesAutoUndeploysAndPreservesCollectionHistory()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", starterUnitId: ClassicStarterIds.XiaoKu);
            var pet = save.GetBagPets()[0];
            Assert.IsTrue(save.SetPetElite(pet.InstanceId, true));
            Assert.IsTrue(pet.IsElite);

            Assert.IsTrue(save.ReleasePet(pet.InstanceId));
            Assert.AreEqual(PetStorageZone.Released, pet.StorageZone);
            Assert.IsFalse(pet.IsElite);
            Assert.IsFalse(save.IsPetDeployed(pet.InstanceId));
            Assert.AreEqual(0, save.GetBagPets().Count);
            Assert.AreEqual(1, save.GetReleasedPets().Count);
            Assert.IsFalse(string.IsNullOrEmpty(pet.ReleasedUtc));

            // Collection record stays permanently recorded even after release
            CollectionAssert.Contains(save.CollectedUnitIds, ClassicStarterIds.XiaoKu);

            // Soft-deleted pet can be restored back to Warehouse
            Assert.IsTrue(save.RestoreReleasedPet(pet.InstanceId));
            Assert.AreEqual(PetStorageZone.Warehouse, pet.StorageZone);
            Assert.IsNull(pet.ReleasedUtc);
        }

        [Test]
        public void OutOfBattleHpPersistsAcrossJsonRoundTripAndHealsCleanly()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", starterUnitId: ClassicStarterIds.XiaoLan);
            var starter = save.GetBagPets()[0];
            var teammate = save.AddPet(1004, level: 30, maxHp: 4680);

            save.SyncPostBattleHp(new Dictionary<string, int>
            {
                [starter.InstanceId] = 0,
                [teammate.InstanceId] = 1200
            });

            var reloaded = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(0, reloaded.FindPet(starter.InstanceId).CurrentHp);
            Assert.AreEqual(1200, reloaded.FindPet(teammate.InstanceId).CurrentHp);

            Assert.IsTrue(reloaded.HealPet(teammate.InstanceId, 500));
            Assert.AreEqual(1700, reloaded.FindPet(teammate.InstanceId).CurrentHp);

            int healedCount = reloaded.HealAllBagPets();
            Assert.AreEqual(2, healedCount);
            Assert.AreEqual(starter.MaxHp, reloaded.FindPet(starter.InstanceId).CurrentHp);
            Assert.AreEqual(teammate.MaxHp, reloaded.FindPet(teammate.InstanceId).CurrentHp);
        }

        [Test]
        public void RewardServiceGrantsAllRewardTypesIdempotently()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", starterUnitId: ClassicStarterIds.XiaoBao);
            var rewards = new List<RewardEntry>
            {
                RewardEntry.Currency(CurrencyIds.Gold, 5000, "金币"),
                RewardEntry.Item("exp_fruit_small", 10, "小经验果"),
                RewardEntry.Pet(1001, level: 25, displayName: "诺亚"),
                RewardEntry.StarGod(101, level: 1, displayName: "气吞山河"),
                RewardEntry.Formation("X", "自定义阵")
            };

            var first = RewardService.GrantRewards(save, rewards, uid => uid == 1001 ? 3250 : 1500, claimFlagId: "challenge_nuoya_first");
            Assert.IsFalse(first.AlreadyClaimed);
            Assert.AreEqual(5, first.Granted.Count);
            Assert.AreEqual(15000, save.Gold);
            Assert.AreEqual(10, save.GetItemCount("exp_fruit_small"));
            Assert.AreEqual(2, save.GetBagPets().Count);
            Assert.AreEqual(3250, save.GetBagPets()[1].MaxHp);
            Assert.IsTrue(first.Granted[2].IsNewCollection);
            Assert.AreEqual(PetStorageZone.Bag, first.Granted[2].PetDestination);
            Assert.AreEqual(1, save.OwnedStarGods.Count);
            CollectionAssert.Contains(save.Tactics.UnlockedFormations, "X");
            CollectionAssert.Contains(save.CollectedUnitIds, 1001);

            // Second call with identical claim flag must be a strict no-op
            var duplicate = RewardService.GrantRewards(save, rewards, uid => 3250, claimFlagId: "challenge_nuoya_first");
            Assert.IsTrue(duplicate.AlreadyClaimed);
            Assert.AreEqual(0, duplicate.Granted.Count);
            Assert.AreEqual(15000, save.Gold);
            Assert.AreEqual(2, save.GetBagPets().Count);
        }

        [Test]
        public void CompletionSummaryTracksCollectionQuestsAndChallenges()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", starterUnitId: ClassicStarterIds.XiaoBao);
            save.AddPet(1001, 50, 3250);
            save.AddPet(1002, 50, 3180);
            save.MarkQuestCompleted("q001_explore_square", "q002_first_challenge", "第一章 · 初试身手");
            save.MarkChallengeCleared("challenge_nuoya");

            var summary = save.ComputeCompletion(totalCatalogUnits: 18, totalMainQuests: 4, totalChallenges: 2);
            Assert.AreEqual(3, summary.CollectedPetCount);
            Assert.AreEqual(3f / 18f, summary.CollectionRatio, 1e-4f);
            Assert.AreEqual(1, summary.CompletedQuestCount);
            Assert.AreEqual(0.25f, summary.QuestRatio, 1e-4f);
            Assert.AreEqual(1, summary.ClearedChallengeCount);
            Assert.AreEqual(0.5f, summary.ChallengeRatio, 1e-4f);
            Assert.AreEqual("第一章 · 初试身手", save.QuestSummary);
        }

        static PetProgressionConfig Progression() => PetProgressionService.ParseConfig(
            File.ReadAllText("Assets/_Project/Configs/pet-progression.json"));

        static UnitCatalog CampaignCatalog() => WorldConfigReader.ParseCombinedRoster(RosterFile.Read(),
            ReadOverlayRoster(), File.ReadAllText("Assets/_Project/Configs/evolution-roster-overlay.json"));

        [Test]
        public void InstalledLegacyStarterPackCannotReplaceLevel100Stats()
        {
            const string path = "ExternalData/packs/base/data/roster.json";
            if (!File.Exists(path)) return;
            string json = File.ReadAllText(path).Replace("\r\n", "\n").Trim();
            // Only the original shipped file is a fixture. Local mods may replace it.
            if (json == "[]" || CatalogReader.Parse(json).Fingerprint !=
                "7bd00a75bcbbe0b8f319e045a325f14308d47895acdb7ba26f2cfe2e974dd95b") return;
            var catalog = CampaignCatalog();
            var merged = CatalogReader.Merge(catalog, json);
            foreach (int id in ClassicStarterIds.All)
                Assert.AreEqual(2930, merged[id].BasicPower);
            var edited = CatalogReader.Merge(catalog, json.Replace("小爆", "自定义小爆"));
            Assert.AreEqual("自定义小爆", edited[1].Name);
        }

        [Test]
        public void CampaignUsesOfficialTablesAndReferenceStats()
        {
            var cfg = Progression();
            var catalog = CampaignCatalog();
            Assert.AreEqual(146, catalog.Count);
            Assert.AreEqual(3116374, PetProgressionService.GetRequiredTotalExp(cfg, 1, 100));
            Assert.AreEqual(80, PetProgressionService.GetRequiredTotalExp(cfg, 1002, 2));
            Assert.AreEqual(95, PetProgressionService.GetRequiredTotalExp(cfg, 1001, 2));
            Assert.AreEqual(7, PetProgressionService.GetFallbackVisualUnitId(cfg, 9));
            foreach (var (level, expected) in new[] { (1, 1090), (10, 1900), (50, 5500), (100, 10000) })
                foreach (int id in catalog.Keys)
                    Assert.AreEqual(expected, PetProgressionService.ComputeStatScaleBP(cfg, id, level), $"unit {id} L{level}");
            Assert.AreEqual(1277, PetProgressionService.ComputeMaxHp(cfg, catalog, 2, 20));
        }

        [Test]
        public void BattleExpUsesBossAndDefeatRatiosAndSkipsEmptySlots()
        {
            var cfg = Progression();
            var catalog = CampaignCatalog();
            var enemies = new[] { 4, 0, 7 };
            var levels = new[] { 3, 0, 3 };
            Assert.AreEqual(630, PetProgressionService.ComputeBattleExp(cfg, catalog, enemies, levels, true));
            Assert.AreEqual(157, PetProgressionService.ComputeBattleExp(cfg, catalog, enemies, levels, false));
            Assert.AreEqual(16550, PetProgressionService.ComputeBattleExp(cfg, catalog, new[] { 9001 }, null, true));
        }

        [Test]
        public void ExpStartsAtLevelFloorAndRecordsBothEvolutionsOnce()
        {
            var save = PlayerSaveProfile.CreateNew(1, "训练师");
            var pet = save.OwnedPets[0];
            pet.Level = 19;
            pet.CurrentHp -= 100;
            var changes = PetProgressionService.ApplyBattleExpAndEvolution(save, Progression(), CampaignCatalog(),
                new[] { pet.InstanceId, null, pet.InstanceId }, 240718 - 15983);
            Assert.AreEqual(1, changes.Count);
            Assert.IsTrue(changes[0].Evolved);
            Assert.AreEqual("爆爆龙", changes[0].AfterName);
            Assert.AreEqual(50, pet.Level);
            Assert.AreEqual(2775, pet.CurrentHp);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, save.CollectedUnitIds);
        }

        [Test]
        public void CampaignPreservesWoundedOpeningAndSettlesSparseSlots()
        {
            var save = PlayerSaveProfile.CreateNew(1, "训练师");
            var pet = save.OwnedPets[0];
            pet.Level = 3;
            pet.CurrentHp = 1;
            save.DeployPetToSlot(pet.InstanceId, 3);
            var ids = save.Tactics.SlotPetInstanceIds;
            var input = BattleSaveBridge.BuildCampaignInput(save, CampaignCatalog(), RuleSetFactory.CreateFiveKingsV1(),
                Progression(), "P", "G", ids, save.GetTeamUnitIds(), new[] { 0, 9001 }, new[] { 0, 0 }, 2013);
            Assert.AreEqual(1270, input.TeamA.Members[0].StatScaleBP);
            Assert.IsFalse(input.TeamB.Members[0].IsBossEncounter);
            Assert.AreEqual(10000, input.TeamB.Members[0].BossHpMultiplierBP);
            Assert.AreEqual(10000, input.TeamB.Members[0].StatScaleBP);
            var engine = new BattleEngine(input);
            Assert.AreEqual(1, BattleSaveBridge.ExtractRemainingHp(engine.Start(), ids)[pet.InstanceId]);
            while (!engine.Finished) engine.Step();
            var hp = BattleSaveBridge.ExtractRemainingHp(engine.Result.Events, ids);
            Assert.AreEqual(engine.State.TeamA.Units[0].Hp, hp[pet.InstanceId]);
            save.SyncPostBattleHp(hp);
            PetProgressionService.ApplyBattleExpAndEvolution(save, Progression(), input.Catalog, ids, 1000);
            Assert.AreEqual(0, pet.CurrentHp);
        }

        [Test]
        public void CampaignBossOverrideFollowsSparseEnemySlotAfterLevelScaling()
        {
            var save = PlayerSaveProfile.CreateNew(1, "训练师");
            var input = BattleSaveBridge.BuildCampaignInput(save, CampaignCatalog(), RuleSetFactory.CreateFiveKingsV1(),
                Progression(), "P", "G", save.Tactics.SlotPetInstanceIds, save.GetTeamUnitIds(),
                new[] { 9001, 0, 9001 }, new[] { 50, 0, 50 }, 2013,
                teamBIsBoss: new[] { false, false, true }, teamBBossHpMultiplierBP: new[] { 10000, 0, 25000 });
            var enemies = new BattleEngine(input).State.TeamB.Units;
            Assert.AreEqual((1, false, 5238), (enemies[0].Slot, enemies[0].IsBossEncounter, enemies[0].MaxHp));
            Assert.AreEqual((3, true, 13095), (enemies[1].Slot, enemies[1].IsBossEncounter, enemies[1].MaxHp));
        }

        [Test]
        public void BossKillerUnitTriggersTargetIsBossBonusOnlyAgainstBossEncounter()
        {
            var catalog = CampaignCatalog();
            Assert.IsTrue(catalog.ContainsKey(2007));
            Assert.IsTrue(catalog.ContainsKey(956));
            var rules = RuleSetFactory.CreateFiveKingsV1();
            (int damage, int hits) RunFirstTurn(bool targetIsBoss)
            {
                var teamA = new TeamSpec("P", new[] { new UnitSpec(1, 2007) });
                var teamB = new TeamSpec("G", new[] { new UnitSpec(1, 28, isBossEncounter: targetIsBoss, bossHpMultiplierBP: 50000) });
                var engine = new BattleEngine(new BattleInput(teamA, teamB, rules, catalog, 2014));
                engine.Start();
                int totalDamage = 0, hitCount = 0;
                while (!engine.Finished)
                {
                    var evs = engine.Step();
                    foreach (var e in evs)
                        if (e.Kind == EventKind.DamageResolved && e.SourceId == "A1")
                        {
                            totalDamage += ((Damage)e.Payload).Loss;
                            hitCount++;
                        }
                    if (hitCount > 0) break;
                }
                return (totalDamage, hitCount);
            }
            var vsBoss = RunFirstTurn(true);
            var vsNormal = RunFirstTurn(false);
            Assert.AreEqual(2, vsBoss.hits, "2007 短剑机甲 should resolve both base and targetIsBoss bonus hits against Boss.");
            Assert.AreEqual(1, vsNormal.hits, "2007 短剑机甲 should skip its targetIsBoss bonus hit against non-Boss.");
            Assert.Greater(vsBoss.damage, vsNormal.damage);
        }

        [Test]
        public void PerFormationSlotsPersistIndependentlyAndCleanUpOnWarehouseMove()
        {
            var save = PlayerSaveProfile.CreateNew(1, "训练师");
            var starter = save.OwnedPets[0];
            var second = save.AddPet(1001, level: 5);

            // Default active formation is "P" with starter in slot 0.
            Assert.AreEqual("P", save.Tactics.ActiveFormationId);
            Assert.AreEqual(starter.InstanceId, save.GetFormationSlots("P")[0]);

            // Edit "G" without changing ActiveFormationId.
            Assert.IsTrue(save.DeployPetToSlot(second.InstanceId, 2, "G"));
            Assert.AreEqual("P", save.Tactics.ActiveFormationId);
            Assert.AreEqual(starter.InstanceId, save.GetFormationSlots("P")[0]);
            Assert.IsNull(save.GetFormationSlots("P")[2]);
            Assert.AreEqual(second.InstanceId, save.GetFormationSlots("G")[2]);

            // Switch active formation to "G" -> "P" remains preserved, "G" becomes active.
            Assert.IsTrue(save.SetFormation("G"));
            Assert.AreEqual("G", save.Tactics.ActiveFormationId);
            Assert.AreEqual(second.InstanceId, save.Tactics.SlotPetInstanceIds[2]);
            Assert.AreEqual(starter.InstanceId, save.GetFormationSlots("P")[0]);

            // JSON round-trip preserves both formations.
            var reloaded = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual("G", reloaded.Tactics.ActiveFormationId);
            Assert.AreEqual(second.InstanceId, reloaded.GetFormationSlots("G")[2]);
            Assert.AreEqual(starter.InstanceId, reloaded.GetFormationSlots("P")[0]);

            // Moving starter to warehouse removes it from saved non-active formation "P" too.
            Assert.IsTrue(reloaded.MovePetToWarehouse(starter.InstanceId));
            Assert.IsNull(reloaded.GetFormationSlots("P")[0]);
            Assert.AreEqual(second.InstanceId, reloaded.GetFormationSlots("G")[2]);
        }

        [Test]
        public void BossKillerRoutesToDedicatedBossBagIndependentOfArenaBag()
        {
            var save = PlayerSaveProfile.CreateNew(1, "训练师");
            save.BagCapacity = 1; // Arena bag already full with starter
            save.BossBagCapacity = 2;

            var ninja = save.AddPet(954, level: 20, maxHp: 1800, initialHp: 900);
            var dagger = save.AddPet(2007, level: 25, maxHp: 2000, initialHp: 2000);
            var cannon = save.AddPet(1053, level: 30, maxHp: 2400, initialHp: 2400);

            Assert.AreEqual(PetStorageZone.BossBag, ninja.StorageZone);
            Assert.AreEqual(PetStorageZone.BossBag, dagger.StorageZone);
            Assert.AreEqual(PetStorageZone.Warehouse, cannon.StorageZone);
            Assert.AreEqual(1, save.GetBagPets().Count);
            Assert.AreEqual(2, save.GetBossBagPets().Count);

            // Deploy Boss Killer from BossBag alongside Arena starter and verify round-trip
            Assert.IsTrue(save.DeployPetToSlot(ninja.InstanceId, 1));
            Assert.AreEqual(2, save.GetDeployedPets().Count);
            Assert.AreEqual(954, save.GetTeamUnitIds()[1]);

            // Healing includes injured BossBag pets
            Assert.AreEqual(1, save.CountInjuredBagPets());
            Assert.AreEqual(1, save.HealAllBagPets());
            Assert.AreEqual(ninja.MaxHp, ninja.CurrentHp);

            var reloaded = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(2, reloaded.GetBossBagPets().Count);
            Assert.AreEqual(954, reloaded.GetTeamUnitIds()[1]);

            // Move to Warehouse undeploys and frees a BossBag slot for cannon
            Assert.IsTrue(reloaded.MovePetToWarehouse(ninja.InstanceId));
            Assert.AreEqual(0, reloaded.GetTeamUnitIds()[1]);
            Assert.IsTrue(reloaded.MovePetToBag(cannon.InstanceId));
            Assert.AreEqual(PetStorageZone.BossBag, reloaded.FindPet(cannon.InstanceId).StorageZone);
            Assert.AreEqual(2, reloaded.GetBossBagPets().Count);
        }

        [Test]
        public void LegacySaveMigratesBossKillersFromBagToBossBagPreservingDeployment()
        {
            var save = PlayerSaveProfile.CreateNew(1, "老玩家");
            var legacyBoss = new OwnedPetInstance
            {
                InstanceId = "pet_0099",
                UnitId = 955, // 雷冥喵 (BOSS克星)
                Level = 40,
                MaxHp = 2200,
                CurrentHp = 2200,
                StorageZone = PetStorageZone.Bag
            };
            save.OwnedPets.Add(legacyBoss);
            save.BagOrder.Add(legacyBoss.InstanceId);
            save.GetFormationSlots("P")[2] = legacyBoss.InstanceId;

            var migrated = PlayerSaveProfile.FromJson(save.ToJson());
            var moved = migrated.FindPet("pet_0099");
            Assert.AreEqual(PetStorageZone.BossBag, moved.StorageZone);
            Assert.IsFalse(migrated.BagOrder.Contains("pet_0099"));
            Assert.IsTrue(migrated.BossBagOrder.Contains("pet_0099"));
            Assert.AreEqual("pet_0099", migrated.GetFormationSlots("P")[2]);
        }

        [Test]
        public void BossTacticsFormationsPersistIndependentlyFromArenaTactics()
        {
            var save = PlayerSaveProfile.CreateNew(1, "训练师");
            var starter = save.OwnedPets[0];
            var ninja = save.AddPet(954, level: 30);

            Assert.IsTrue(save.SetFormation("G", bossTactics: true));
            Assert.IsTrue(save.DeployPetToSlot(ninja.InstanceId, 0, "G", bossTactics: true));
            Assert.AreEqual("P", save.GetActiveFormationId(bossTactics: false));
            Assert.AreEqual("G", save.GetActiveFormationId(bossTactics: true));
            Assert.AreEqual(starter.InstanceId, save.GetFormationSlots("P", bossTactics: false)[0]);
            Assert.AreEqual(ninja.InstanceId, save.GetFormationSlots("G", bossTactics: true)[0]);
            Assert.IsNull(save.GetFormationSlots("G", bossTactics: false)[0]);

            var reloaded = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual("P", reloaded.GetActiveFormationId(bossTactics: false));
            Assert.AreEqual("G", reloaded.GetActiveFormationId(bossTactics: true));
            Assert.AreEqual(ninja.InstanceId, reloaded.GetFormationSlots("G", bossTactics: true)[0]);

            // Moving to warehouse cleans up BOSS战术 deployment too
            Assert.IsTrue(reloaded.MovePetToWarehouse(ninja.InstanceId));
            Assert.IsNull(reloaded.GetFormationSlots("G", bossTactics: true)[0]);
        }
    }
}
