using System;
using System.IO;
using System.Linq;
using Aoqi.Data;
using NUnit.Framework;
using static Aoqi.Data.CultivationEconomyV1;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class CultivationTransactionsV1Tests
    {
        const string Root = "Assets/_Project/Configs/";
        PlayerSaveProfile save;
        CultivationV1Catalog data;
        PetProgressionConfig levels;
        CultivationConfigs items;
        PetCultivationServiceV1 service;
        OwnedPetInstance pet;

        [SetUp]
        public void Setup()
        {
            data = CultivationV1Catalog.Load(Root+"cultivation-v1");
            levels = PetProgressionService.ParseConfig(File.ReadAllText(Root+"pet-progression.json"));
            items = CultivationConfigs.Parse(File.ReadAllText(Root+"stargod-classic.json"),
                File.ReadAllText(Root+"cultivation-items.json"));
            save = new PlayerSaveProfile {Schema = 2, Gold = 10000000};
            service = new PetCultivationServiceV1(save,data,levels,items);
            pet = service.AcquirePet(1,PetSourceV1.Gift,1,new int[8]);
        }

        void Reload()
        {
            save = PlayerSaveProfile.FromJson(save.ToJson());
            service = new PetCultivationServiceV1(save,data,levels,items);
            pet = save.FindPet(pet.InstanceId);
        }

        StarGodInstance Star(int id)
        {
            var s = new StarGodInstance {ConfigId = id, InstanceId = "s"+save.OwnedStarGods.Count};
            save.OwnedStarGods.Add(s);
            return s;
        }

        [Test]
        public void SameRoleEvolutionDoesNotLoseBaseStatsOrPower()
        {
            foreach (var edge in levels.Evolutions)
            {
                var before = data.Pets[edge.FromUnitId];
                var after = data.Pets[edge.ToUnitId];
                if (before.Job != after.Job || before.AttackChannel != after.AttackChannel) continue;
                string note = $"{edge.FromUnitId} -> {edge.ToUnitId}";
                for (int i=0; i<8; i++)
                    Assert.GreaterOrEqual(after.BaseStats8[i],before.BaseStats8[i],$"{note} stat {i}");
                Assert.GreaterOrEqual(after.BasicPower,before.BasicPower,note);
            }
        }

        [Test]
        public void StarUnlockRequiresConfiguredEdgeAndNeverDisplacesEquippedStars()
        {
            for (int i=0; i<5; i++) ChallengeCoreService.RecordLittleStrongWin(save,data,levels,items);
            var p = save.OwnedPets.Single(x => x.UnitId == 598);
            save.SharedExpPool = 1000000;
            Assert.True(service.SpendSharedExp(p,30));
            Assert.True(service.Equip(p,Star(29),0));
            Assert.True(service.Equip(p,Star(51),1));
            var slots = p.EquippedStarGodIds.ToArray();
            var before = PetStatCalculatorV1.ComputeFromSave(data,save,p.InstanceId);
            bool Unlock() => ChallengeCoreService.TryUnlockLittleStrongStarSkill(save,data,levels,items,out _,out _);
            var edge = levels.Evolutions.Single(e => e.FromUnitId == 599);
            edge.RequiredLevel++;
            Assert.False(Unlock());
            Assert.AreEqual(599,p.UnitId);
            Assert.AreEqual(2,save.OwnedStarGods.Count);
            edge.RequiredLevel--;
            Assert.True(Unlock());
            Assert.False(Unlock());
            CollectionAssert.AreEqual(slots,p.EquippedStarGodIds);
            var after = PetStatCalculatorV1.ComputeFromSave(data,save,p.InstanceId);
            CollectionAssert.AreEqual(before.Final,after.Final);
            Assert.AreEqual(45,after.CurrentPower-before.CurrentPower);
            Assert.IsNull(save.OwnedStarGods.Single(s => s.ConfigId == 18).EquippedPetInstanceId);
        }

        [Test]
        public void OldStarFormsRefreshHpAndReceiveTheUnlockGiftOnlyOnce()
        {
            var star = service.AcquirePet(600,PetSourceV1.Gift,100,new int[8]);
            var dragon = service.AcquirePet(589,PetSourceV1.Gift,100,new int[8]);
            save.ClaimedRewardFlags.Add(ChallengeCoreService.LittleStrongSkillFlag);
            star.CurrentHp = star.MaxHp = 8276;
            dragon.MaxHp = 4964;
            dragon.CurrentHp = 2482;
            Assert.True(SaveMigrationV1.Initialize(save,data,null).Changed);
            Assert.AreEqual((8830,8830),(star.CurrentHp,star.MaxHp));
            Assert.AreEqual((2488,4976),(dragon.CurrentHp,dragon.MaxHp));
            var gift = save.OwnedStarGods.Single();
            Assert.AreEqual((18,star.InstanceId),(gift.ConfigId,gift.EquippedPetInstanceId));
            Assert.True(service.Unequip(star,0));
            Reload();
            Assert.False(SaveMigrationV1.Initialize(save,data,null).Changed);
            Assert.IsNull(save.OwnedStarGods.Single().EquippedPetInstanceId);
        }

        [Test]
        public void ExperienceAndFruit()
        {
            var e = levels.ExpTables[1];
            save.AddItem("228",3);
            save.AddItem("223",2);
            Assert.True(service.ConvertToExpPool(228,2));
            Assert.AreEqual(1000,save.SharedExpPool);
            Assert.False(service.ConvertToExpPool(228,2));
            Assert.True(service.FeedFruit(pet,228));
            Assert.AreEqual(500,pet.Exp);
            int l = pet.Level;
            Assert.True(service.FeedFruit(pet,223));
            Assert.AreEqual(e[l],pet.Exp);
            save.SharedExpPool = e[99] - pet.Exp - 1;
            Assert.False(service.SpendSharedExp(pet,100));
            Assert.False(service.SpendSharedExp(pet,101));
            Assert.AreEqual(e[99]-e[l]-1,save.SharedExpPool);
            save.SharedExpPool++;
            Assert.True(service.SpendSharedExp(pet,100));
            Assert.AreEqual(3,pet.UnitId);
            Assert.True(save.CollectedUnitIds.Contains(2));
            Assert.AreEqual(0,save.SharedExpPool);
            save.AddItem("228",1);
            Assert.False(service.FeedFruit(pet,228));
            Assert.False(service.FeedFruit(pet,223));
            Assert.AreEqual(1,save.GetItemCount("223"));
            Assert.AreEqual(1,save.GetItemCount("228"));
            Assert.True(service.GrantBattleExp(pet,777));
            Assert.AreEqual(777,save.SharedExpPool);
        }

        [Test]
        public void InvalidFutureLinkBlocksEvenFirstStep()
        {
            save.SharedExpPool = 10000000;
            var before = save.ToJson();
            levels.Units[3].ExpType = 2;
            Assert.False(service.SpendSharedExp(pet,2));
            levels.Units[3].ExpType = 1;
            levels.Evolutions.Single(x => x.FromUnitId == 2).ToUnitId = 1;
            Assert.False(service.SpendSharedExp(pet,20));
            Assert.AreEqual(before,save.ToJson());
        }

        [Test]
        public void EvolutionReturnsSixthSlotAndSuspendsUntilFreeChoice()
        {
            data.Pets[1].StarGodSlotLevels = new[] {1,20,50,70,90,100};
            data.Pets[3].SuitPotentials = new[] {22};
            pet.Level = 100;
            pet.Exp = levels.ExpTables[1][99]+3;
            pet.PotentialLevel = 8;
            pet.CultivateCount = 4;
            var star = Star(7);
            Assert.True(service.Equip(pet,star,5));
            Reload();
            Assert.AreEqual(6,pet.EquippedStarGodIds.Count);
            int max = pet.MaxHp;
            int hp = pet.CurrentHp = max/3;
            Assert.True(service.Evolve(pet));
            Assert.AreEqual(3,pet.UnitId);
            Assert.AreEqual(100,pet.Level);
            Assert.AreEqual(levels.ExpTables[1][99]+3,pet.Exp);
            Assert.AreEqual(4,pet.CultivateCount);
            CollectionAssert.AreEqual(new int[8],pet.TalentValues);
            Assert.AreEqual((long)hp*pet.MaxHp/max,pet.CurrentHp);
            Assert.IsNull(save.OwnedStarGods.Single().EquippedPetInstanceId);
            Assert.True(pet.PotentialSuspended);
            save.AddItem(Fruit,100);
            Assert.AreEqual(PotentialOutcome.Rejected,service.UpgradePotential(pet).Outcome);
            Assert.False(service.ReselectSuspended(pet,23));
            Assert.True(service.ReselectSuspended(pet,22));
            Assert.False(service.ReselectSuspended(pet,22));
            Assert.False(pet.PotentialSuspended);
            Assert.AreEqual(8,pet.PotentialLevel);
            Assert.AreEqual(100,save.GetItemCount(Fruit));
        }

        [Test]
        public void CompatibleEvolutionKeepsBindingAndDeath()
        {
            int original = pet.BoundPotentialId;
            data.Pets[2].SuitPotentials = new[] {original};
            pet.CurrentHp = 0;
            pet.PotentialLevel = 4;
            save.SharedExpPool = levels.ExpTables[1][19];
            Assert.True(service.SpendSharedExp(pet,20));
            Assert.AreEqual(original,pet.BoundPotentialId);
            Assert.False(pet.PotentialSuspended);
            Assert.AreEqual(4,pet.PotentialLevel);
            Assert.AreEqual(0,pet.CurrentHp);
        }

        [Test]
        public void FailedCheckpointRollsBackPaymentAndCursor()
        {
            string before = save.ToJson();
            var failed = new PetCultivationServiceV1(save,data,levels,items,json => false);
            Assert.False(failed.RollTalentReform(pet,true));
            Assert.AreEqual(before,save.ToJson());
            string checkpoint = null;
            var ok = new PetCultivationServiceV1(save,data,levels,items,json => { checkpoint = json; return true; });
            Assert.True(ok.RollTalentReform(pet));
            var loaded = PlayerSaveProfile.FromJson(checkpoint);
            Assert.AreEqual(save.Gold,loaded.Gold);
            CollectionAssert.AreEqual(pet.PendingTalentCandidate,loaded.OwnedPets.Single().PendingTalentCandidate);
        }

        [Test]
        public void EveryFrozenFormCanReachCap()
        {
            foreach (int unitId in data.Pets.Keys)
            {
                var p = service.AcquirePet(unitId,PetSourceV1.Story);
                save.SharedExpPool = 100000000;
                Assert.True(service.SpendSharedExp(p,100),unitId.ToString());
                Assert.AreEqual(100,p.Level);
            }
        }

        [Test]
        public void PendingReplaysAndBlocksRepayment()
        {
            pet.CultivateCount = 3;
            string start = save.ToJson();
            Assert.True(service.RollTalentReform(pet));
            int[] candidate = pet.PendingTalentCandidate;
            long cursor = pet.CultivationRandomCursor;
            Reload();
            CollectionAssert.AreEqual(candidate,pet.PendingTalentCandidate);
            Assert.False(service.RollTalentReform(pet));
            Assert.False(service.RollTalentReform(pet,true));
            save.AddItem("737",1);
            Assert.False(service.UseTalentPotion(pet,737));
            Assert.AreEqual(cursor,pet.CultivationRandomCursor);
            Assert.True(service.ResolveTalent(pet,false));
            Assert.AreEqual(3,pet.CultivateCount);
            Assert.AreEqual(9999000,save.Gold);
            Assert.AreEqual(0,pet.TalentValues.Sum());
            save = PlayerSaveProfile.FromJson(start);
            Reload();
            Assert.True(service.RollTalentReform(pet));
            CollectionAssert.AreEqual(candidate,pet.PendingTalentCandidate);
            Assert.True(service.ResolveTalent(pet,true));
            Assert.AreEqual(0,pet.CultivateCount);
            Assert.False(service.ResolveTalent(pet,true));
        }

        [Test]
        public void FailureAndRecomposeCounts()
        {
            pet.TalentValues = Enumerable.Repeat(40,8).ToArray();
            for (int i = 0; i < 50 && pet.CultivateCount == 0; i++)
            {
                Assert.True(service.RollTalentReform(pet));
                Assert.True(service.ResolveTalent(pet,pet.PendingTalentCandidate.Sum() < 408));
            }
            Assert.AreEqual(1,pet.CultivateCount);
            long gold = save.Gold;
            Assert.True(service.RollTalentReform(pet,true));
            Reload();
            Assert.True(service.ResolveTalent(pet,true));
            Assert.AreEqual(gold-1000,save.Gold);
            Assert.AreEqual(1,pet.CultivateCount);
        }

        [Test]
        public void PotionAndPolish()
        {
            pet.CultivateCount = 4;
            foreach (int id in new[] {451,329,737})
            {
                save.AddItem(id.ToString(),2);
                Assert.True(service.UseTalentPotion(pet,id));
                Assert.AreEqual(0,pet.CultivateCount);
                Assert.False(service.UseTalentPotion(pet,id));
            }
            Assert.False(service.UseTalentPotion(pet,451));
            Assert.AreEqual(1,save.GetItemCount("451"));
            Assert.False(service.RollTalentReform(pet));
            pet.TalentValues = Enumerable.Repeat(62,8).ToArray();
            pet.TalentValues[6]--;
            Assert.False(service.Polish(pet,8));
            Assert.True(service.Polish(pet,6));
            Assert.False(service.Polish(pet,6));
            Assert.AreEqual(496,pet.TalentValues.Sum());
            Assert.AreEqual(9980000,save.Gold);
        }

        [Test]
        public void SlotBoundariesAndOwnership()
        {
            data.Pets[1].StarGodSlotLevels = new[] {1,20,50,70,90,100};
            int slot = 0;
            foreach (int level in data.Pets[1].StarGodSlotLevels)
            {
                var s = Star(7+slot);
                pet.Level = level-1;
                Assert.False(service.Equip(pet,s,slot));
                pet.Level++;
                s.CultivationQuarantined = true;
                Assert.False(service.Equip(pet,s,slot));
                s.CultivationQuarantined = false;
                Assert.True(service.Equip(pet,s,slot++));
                Assert.False(service.Sell(s));
            }
            Assert.True(service.Unequip(pet,1));
            Assert.IsNull(save.OwnedStarGods[1].EquippedPetInstanceId);
            Assert.False(service.Equip(pet,Star(7),1));
            Assert.False(service.Equip(pet,Star(41),1));
        }

        [Test]
        public void DevourPreviewMatchesConsumptionAndLeavesInventoryUntouched()
        {
            var target = Star(7);
            var locked = Star(44);
            locked.Locked = true;
            var food = Star(7);
            food.Level = 2;
            food.Exp = 7;
            var inputs = new[] { locked, food, food }.Concat(Enumerable.Range(0, 12).Select(_ => Star(44))).ToArray();
            int before = save.OwnedStarGods.Count;
            var one = service.PreviewDevour(target, new[] { locked, food, food });
            Assert.AreEqual(307, one.Gain);
            Assert.AreEqual(1, one.Count);
            var batch = service.PreviewDevour(target, inputs);
            Assert.AreEqual(before, save.OwnedStarGods.Count);
            Assert.AreEqual(1, target.Level);
            Assert.AreEqual(0, target.Exp);
            Assert.True(service.Devour(target, food));
            Assert.AreEqual(one.Level, target.Level);
            Assert.AreEqual(one.Exp, target.Exp);
            foreach (var item in inputs) service.Devour(target, item);
            Assert.AreEqual(6, batch.Level);
            Assert.AreEqual(batch.Level, target.Level);
            Assert.AreEqual(batch.Exp, target.Exp);
            Assert.AreEqual(before - save.OwnedStarGods.Count, batch.Count);
            Assert.Contains(locked, save.OwnedStarGods);
            Assert.Contains(inputs.Last(), save.OwnedStarGods);
        }

        [Test]
        public void FusionUsesInvestedXpAndAllRanks()
        {
            foreach (var def in data.Stars.Values)
            {
                var target = Star(def.Id);
                var food = Star(7);
                food.Level = 2;
                food.Exp = 7;
                food.Locked = true;
                Assert.False(service.Devour(target,food));
                food.Locked = false;
                Assert.True(service.Devour(target,food));
                Assert.AreEqual(307,target.Exp + def.Levels.Take(target.Level).Sum(x => x.Exp));
                for (int i=0; i<8 && target.Level<6; i++) Assert.True(service.Devour(target,Star(44)));
                Assert.AreEqual(6,target.Level);
                Assert.AreEqual(0,target.Exp);
                var extra = Star(41);
                Assert.False(service.Devour(target,extra));
                Assert.Contains(extra,save.OwnedStarGods);
            }
        }

        [Test]
        public void HuntPickupSaleExchangeAndReload()
        {
            Assert.IsNull(service.Hunt(1));
            save.LitMentorMask = 31;
            int[] costs = {250,300,500,800,1000};
            for (int i=4; i>=0; i--)
            {
                long before = save.Gold;
                var s = service.Hunt(i);
                Assert.AreEqual(before-costs[i],save.Gold);
                Assert.False(service.Equip(pet,s,0));
                Reload();
                s = save.OwnedStarGods.Single();
                Assert.True(service.Pickup(s));
                Assert.False(service.Pickup(s));
                Assert.True(service.Sell(s));
                Assert.False(service.Sell(s));
            }
            Assert.AreEqual(15,save.StarFragments);
            Assert.IsNull(service.ExchangeFragments(29));
            save.StarFragments = 100;
            Assert.IsNull(service.ExchangeFragments(7));
            Assert.AreEqual(29,service.ExchangeFragments(29).ConfigId);
            Assert.AreEqual(0,save.StarFragments);
        }

        [Test]
        public void HuntSequenceSurvivesReloadAndKeepsOtherLights()
        {
            save.ActiveHuntMentor = 4;
            var before = save.ToJson();
            var first = service.Hunt(0);
            Assert.True(service.IsLit(4));
            var next = service.Hunt(4);
            Assert.False(service.IsLit(4));
            save = PlayerSaveProfile.FromJson(before);
            Reload();
            Assert.AreEqual(first.ConfigId,service.Hunt(0).ConfigId);
            Reload();
            Assert.AreEqual(next.ConfigId,service.Hunt(4).ConfigId);
            Assert.AreEqual(6,save.CultivationRandomCursor);
        }

        [Test]
        public void EquippedFoodAndLockedSalesAreRejected()
        {
            var target = Star(29);
            var food = Star(7);
            Assert.True(service.Equip(pet,food,0));
            Assert.False(service.Devour(target,food));
            Assert.False(service.Devour(target,target));
            Assert.True(service.Unequip(pet,0));
            food.Locked = true;
            Assert.False(service.Sell(food));
            food.Locked = false;
            Assert.True(service.Equip(pet,target,0));
            Assert.True(service.Devour(target,Star(44)));
            Assert.AreEqual(3,target.Level);
            Assert.AreEqual(960,target.Exp);
        }

        [Test]
        public void AllPetsBornBound()
        {
            foreach (var pair in data.Pets)
            {
                var form = pair.Value;
                var gift = service.AcquirePet(pair.Key,PetSourceV1.UniqueFirstClear);
                Assert.AreEqual(form.RecPotential,gift.BoundPotentialId);
                Assert.AreEqual(0,gift.PotentialLevel);
                var wild = service.AcquirePet(pair.Key,PetSourceV1.Wild);
                Assert.Contains(wild.BoundPotentialId,form.SuitPotentials);
                Assert.AreEqual(0,wild.PotentialLevel);
                foreach (var born in new[] { gift, wild })
                {
                    Assert.AreEqual(8, born.TalentValues.Distinct().Count());
                    Assert.Greater(born.TalentValues.Select(PetStatCalculator.Stars).Distinct().Count(), 1);
                }
                Assert.True(wild.TalentValues.All(x => x >= 0 && x <= 30));
            }
        }

        [Test]
        public void MaterialAndCashShortagesAreAtomic()
        {
            save.Gold = 0;
            save.AddItem(Fruit,2);
            string before = save.ToJson();
            Assert.IsNull(service.Hunt(0));
            Assert.False(service.RollTalentReform(pet));
            Assert.AreEqual(PotentialOutcome.Rejected,service.UpgradePotential(pet).Outcome);
            Assert.AreEqual(before,save.ToJson());
            save.Gold = 1000;
            Assert.AreEqual(PotentialOutcome.Rejected,service.UpgradePotential(pet,true).Outcome);
            Assert.AreEqual(PotentialOutcome.Success,service.UpgradePotential(pet).Outcome);
            Assert.AreEqual(1,pet.PotentialLevel);
            Assert.AreEqual(0,save.GetItemCount(Fruit));
            Assert.AreEqual(PotentialOutcome.Rejected,service.UpgradePotential(pet).Outcome);
            Assert.AreEqual(500,save.Gold);
        }

        [Test]
        public void ForcedBranchesByCursor()
        {
            save.AddItem(Fruit,50000);
            save.AddItem(StableFruit,50000);
            var seen = new System.Collections.Generic.HashSet<PotentialOutcome>();
            for (int i=0; i<500; i++)
            {
                pet.PotentialLevel = 8;
                pet.CultivationRandomCursor = i;
                var r = service.UpgradePotential(pet);
                seen.Add(r.Outcome);
                Assert.AreEqual(8,r.Before);
                Assert.AreEqual(r.Outcome switch { PotentialOutcome.Success => 9, PotentialOutcome.Critical => 10,
                    PotentialOutcome.Downgrade => 7, _ => 8 },r.After);
                pet.PotentialLevel = 8;
                pet.CultivationRandomCursor = i;
                var stable = service.UpgradePotential(pet,true);
                Assert.AreEqual(Math.Max(8,r.After),stable.After);
                pet.PotentialLevel = 9;
                Assert.LessOrEqual(service.UpgradePotential(pet).After,10);
            }
            Assert.AreEqual(4,seen.Count);
            Assert.False(seen.Contains(PotentialOutcome.Rejected));
            pet.PotentialLevel = 10;
            Assert.AreEqual(PotentialOutcome.Rejected,service.UpgradePotential(pet).Outcome);
        }

        [Test]
        public void PillIsTargetedAndKeepsLevel()
        {
            save.AddItem(Pill,2);
            pet.PotentialLevel = 9;
            Assert.False(service.ChangePotential(pet,pet.BoundPotentialId));
            Assert.False(service.ChangePotential(pet,0));
            Assert.True(service.ChangePotential(pet,9));
            Assert.AreEqual(9,pet.BoundPotentialId);
            Assert.AreEqual(9,pet.PotentialLevel);
            data.Pets[1].SuitPotentials = new[] {9};
            Assert.False(service.ChangePotential(pet,9));
            Assert.False(service.ChangePotential(pet,15));
            Assert.AreEqual(1,save.GetItemCount(Pill));
        }
    }
}
