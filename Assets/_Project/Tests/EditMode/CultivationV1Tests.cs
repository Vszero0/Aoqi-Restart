using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Aoqi.Data;
using Newtonsoft.Json;
using NUnit.Framework;
using static Aoqi.Data.PetStatCalculatorV1;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class CultivationV1Tests
    {
        const string Root = "Assets/_Project/Configs/cultivation-v1";
        CultivationV1Catalog data;

        [OneTimeSetUp]
        public void Load() => data = CultivationV1Catalog.Load(Root);

        [Test]
        public void FrozenPackage()
        {
            Assert.AreEqual(162, data.Pets.Count);
            Assert.AreEqual(46, data.Stars.Count);
            Assert.AreEqual(36, data.Potentials["items"].Count());
            Assert.AreEqual(53, data.Heroes.Count);
            Assert.AreEqual(10, data.FormationBp.Count);
            Assert.AreEqual(625, data.ElementMatrix["attackByDefenseBp"].Sum(x => x.Count()));
            var files = Directory.GetFiles(Root, "*.json");
            Assert.AreEqual(7, files.Length);
            foreach (string path in files)
            {
                string target = Path.GetFileName(path);
                Assert.Throws<InvalidDataException>(() => CultivationV1Catalog.Load(name =>
                {
                    var bytes = File.ReadAllBytes(Path.Combine(Root, name));
                    return name == target ? bytes.Append((byte)' ').ToArray() : bytes;
                }), target);
            }
            Assert.Throws<InvalidDataException>(() => CultivationV1Catalog.Load(name => name == "pets-v1.json"
                ? null : File.ReadAllBytes(Path.Combine(Root, name))));
            Assert.Throws<InvalidDataException>(() => CultivationV1Catalog.Load(name =>
                System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(Path.Combine(Root, name))
                    .Replace(CultivationV1Catalog.Fingerprint, "bad"))));
        }

        OwnedPetInstance Pet(int id, int level, int talent, int potential) => new()
        {
            UnitId = id, Level = level, TalentValues = Enumerable.Repeat(talent, 8).ToArray(),
            BoundPotentialId = data.Pets[id].RecPotential, PotentialLevel = potential
        };

        static StarGodInstance Star(int id) => new() { ConfigId = id, Level = 6 };

        [TestCase(50)]
        [TestCase(100)]
        public void Chapter11(int level)
        {
            int[][] panels =
            {
                new[] {2808,424,1232,566,6618,558,2893,123},
                new[] {1186,300,3597,1523,7314,1938,2995,100},
                new[] {1854,1524,1232,761,4824,3672,4738,111},
                new[] {2340,938,1232,926,5622,2238,3934,116},
                new[] {5988,1220,2930,1644,16102,2232,9844,275},
                new[] {2744,972,7660,3558,17494,4992,10048,229},
                new[] {4080,3420,2930,2035,12514,8460,13534,251},
                new[] {5052,2248,2930,2365,14110,5592,11926,260}
            };
            int[][] scores =
            {
                new[] {1257,163,0,100,1520,4616,187,1707,5893},
                new[] {1557,163,0,100,1820,5216,187,2007,5995},
                new[] {1557,163,0,100,1820,5216,187,2007,7738},
                new[] {1657,163,0,100,1920,5416,187,2107,6934},
                new[] {2515,651,1050,400,4616,4616,375,4991,12844},
                new[] {3115,651,1050,400,5216,5216,375,5591,13048},
                new[] {3115,651,1050,400,5216,5216,375,5591,16534},
                new[] {3315,651,1050,400,5416,5416,375,5791,14926}
            };
            bool full = level == 100;
            var hero = data.Heroes[data.Pets[1149].HeroSkillId.Value];
            Assert.AreEqual("all", hero.Rules.Single().Condition);
            Assert.AreEqual(2000, data.FormationBp["C"]["crit"]);
            var team = new List<PetSnapshotV1>();
            int EntryHp(PetSnapshotV1 x) => EntryStat(x.Final[6], hero.FixedBonus["hp"], 0, 0);
            foreach (int id in new[] {3,567,629,1149})
            {
                int row = team.Count + (full ? 4 : 0);
                var x = Compute(data, Pet(id, level, full ? 62 : 31, level / 10),
                    full ? new[] {Star(29), Star(32), Star(51)} : null);
                team.Add(x);
                int bonus = HeroIncrement(x, hero.Rules);
                Assert.AreEqual(full ? 100 : 50, x.InitialVigour);
                Assert.AreEqual(full ? 434 : 217, x.UsefulTalent);
                CollectionAssert.AreEqual(panels[row], x.Final, $"panel {id}");
                for (int i = 0; i < 8; i++)
                    Assert.AreEqual(x.Final[i], x.Base[i] + x.TalentBonus[i] + x.StarBonus[i]);
                CollectionAssert.AreEqual(scores[row], new[] {x.LevelPower, x.TalentPower, x.StarPower,
                    x.PotentialPower, x.CurrentPower, x.ExtremePower, bonus, x.CurrentPower + bonus, EntryHp(x)}, $"power {id}");
            }
            CollectionAssert.AreEqual(full ? new[] {20464,1500,24160,1015,45352,57352}
                : new[] {7080,748,8610,450,14560,26560}, new[] {team.Sum(x => x.CurrentPower),
                team.Sum(x => HeroIncrement(x, hero.Rules)), TeamPower(team.Select(x => (x, hero.Rules))),
                team.Sum(x => x.Final[7]), team.Sum(x => x.Final[6]), team.Sum(EntryHp)});
            Assert.AreEqual(full ? 21964 : 7828, TeamPower(team.Select(x => (x, hero.Rules)), formationLevel: 0));
            Assert.AreEqual(full ? 22183 : 7906, TeamPower(team.Select(x => (x, hero.Rules)), formationLevel: 1));
        }

        [Test]
        public void RoundingAndBoundaries()
        {
            Assert.AreEqual((26,25,1), JointPower(1,5030,57));
            CollectionAssert.AreEqual(new[] {1,1,2,2,3,3,4,4,5,5},
                new[] {0,10,11,20,21,30,31,50,51,62}.Select(Stars));
            CollectionAssert.AreEqual(new[] {0,0,1,1,2,2,3,3,4,4,5,5},
                new[] {0,79,80,159,160,239,240,319,320,407,408,496}.Select(Tier));
            var x = Compute(data, Pet(3,50,31,5));
            Assert.AreEqual(204, HeroIncrement(x, new HeroSkillV1.Rule { Z1 = 375, Z2 = .0105m }));
            CollectionAssert.AreEqual(new[] {1,2,2,3}, new[] {19,20,49,50}.Select(data.Pets[3].OpenSlots));
        }

        [Test]
        public void AllFormsAndSixSlotException()
        {
            foreach (var pair in data.Pets)
            {
                var p = pair.Value;
                var pet = Pet(pair.Key, p.MaxLevel, 0, 0);
                int initial = Compute(data, pet).CurrentPower;
                pet.TalentValues[p.AttackChannel == "physical" ? 2 : 0] = 62;
                Assert.AreEqual(initial, Compute(data, pet).CurrentPower);
                pet.TalentValues[4] = 62;
                Assert.AreEqual(62, Compute(data, pet).UsefulTalent);
                pet.PotentialLevel = 10;
                pet.TalentValues = Enumerable.Repeat(62,8).ToArray();
                var stars = new[] {29,30,31,32,33,34}.Select(Star).ToArray();
                for (int l = 1; l <= p.MaxLevel; l++)
                {
                    pet.Level = l;
                    var x = Compute(data, pet, stars);
                    Assert.That(x.CurrentPower, Is.InRange(0,x.ExtremePower));
                    if (l == p.MaxLevel) Assert.AreEqual(x.ExtremePower, x.CurrentPower);
                }
            }
            var special = CultivationV1Catalog.Load(Root);
            var form = special.Pets[3];
            form.StarGodSlotLevels = new[] {1,20,50,70,90,100};
            CollectionAssert.AreEqual(new[] {3,4,4,5,5,6}, new[] {69,70,89,90,99,100}.Select(form.OpenSlots));
            var max = Compute(special, Pet(3,100,62,10), new[] {29,30,31,32,33,34}.Select(Star).ToArray());
            Assert.AreEqual(5666, max.ExtremePower);
            Assert.AreEqual(max.ExtremePower, max.CurrentPower);
        }

        [Test]
        public void StarRanksAndHiddenStats()
        {
            var pet = Pet(3,50,31,5);
            foreach (var star in data.Stars.Values)
                for (int i = 1; i <= 6; i++)
                {
                    var item = Star(star.Id);
                    item.Level = i;
                    Assert.AreEqual(star.Levels[i-1].BattlePower, Compute(data, pet, new[] {item}).StarPower);
                }
            pet.PotentialSuspended = true;
            var x = Compute(data, pet, new[] {Star(45),Star(29),Star(54)}, -80);
            Assert.AreEqual(0, x.PotentialPower);
            Assert.AreEqual(0, x.InitialVigour);
            Assert.AreEqual(3400, x.HiddenBp["crit"]);
            Assert.AreEqual(400, x.HiddenBp["dodge"]);
            Assert.AreEqual(7671, x.Final[6]);
            Assert.AreEqual(100, Compute(data, pet, new[] {Star(51)}, 5).InitialVigour);
        }

        [Test]
        public void InvalidTemplateAbortsBeforeCommit()
        {
            var save = new PlayerSaveProfile();
            save.AddPet(3);
            save.AddPet(99999);
            string before = JsonConvert.SerializeObject(save);
            Assert.Throws<InvalidDataException>(() => SaveMigrationV1.Migrate(save, data));
            Assert.AreEqual(before, JsonConvert.SerializeObject(save));
        }

        [Test]
        public void ConflictingReferencesAndOverflowAreReportedOnce()
        {
            var save = new PlayerSaveProfile();
            var a = save.AddPet(3, 50);
            var b = save.AddPet(567, 50);
            a.Level = 101;
            a.EquippedStarGodIds.AddRange(new[] {"gold", "overflow", "missing"});
            b.EquippedStarGodIds.Add("gold");
            save.OwnedStarGods.Add(new StarGodInstance { InstanceId = "gold", ConfigId = 29 });
            save.OwnedStarGods.Add(new StarGodInstance
                { InstanceId = "overflow", ConfigId = 32, Level = 7, Exp = 9876 });
            var report = SaveMigrationV1.Migrate(save, data);
            CollectionAssert.AreEquivalent(new[] {a.InstanceId, "overflow"}, report.CompensationReview);
            Assert.AreEqual(101, a.Level);
            Assert.AreEqual(9876, save.OwnedStarGods[1].Exp);
            Assert.AreEqual(a.InstanceId, save.OwnedStarGods[0].EquippedPetInstanceId);
            Assert.IsNull(b.EquippedStarGodIds[0]);
            Assert.AreEqual("overflow", report.Returned.Single());
            StringAssert.Contains("missing", report.Quarantined.Single());
            Assert.IsFalse(SaveMigrationV1.Migrate(save, data).Changed);
        }

        [Test]
        public void LosslessAndIdempotent()
        {
            var save = new PlayerSaveProfile { SharedExpPool = 987 };
            var p = save.AddPet(3,50);
            p.Exp = 123456;
            p.TalentValues = new[] {0,1,11,21,31,41,51,62};
            var q = save.AddPet(567,19);
            q.TalentValues = null;
            q.TalentTier = "千载难逢";
            foreach (int id in new[] {29,29,4,32,51,45,99999})
            {
                string key = "s" + save.OwnedStarGods.Count;
                var owner = save.OwnedStarGods.Count < 5 ? p : q;
                owner.EquippedStarGodIds.Add(key);
                save.OwnedStarGods.Add(new StarGodInstance { InstanceId = key, ConfigId = id,
                    EquippedPetInstanceId = owner.InstanceId, Level = 3, Exp = 123 });
            }
            string before = JsonConvert.SerializeObject(save);
            var report = SaveMigrationV1.Migrate(save,data);
            Assert.AreEqual(before, report.BackupJson);
            CollectionAssert.AreEquivalent(new[] {"s1","s2","s3","s4","s6"}, report.Returned);
            Assert.AreEqual(1, report.Quarantined.Count);
            Assert.IsTrue(save.OwnedStarGods.Last().CultivationQuarantined);
            Assert.AreEqual(7, save.OwnedStarGods.Count);
            Assert.IsTrue(save.OwnedStarGods.All(s => s.Level == 3 && s.Exp == 123));
            CollectionAssert.AreEqual(new[] {"s0",null,null}, p.EquippedStarGodIds);
            CollectionAssert.AreEqual(new[] {"s5"}, q.EquippedStarGodIds);
            var snapshot = ComputeFromSave(data, save, p.InstanceId);
            Assert.AreEqual(data.Stars[29].Levels[2].BattlePower, snapshot.StarPower);
            Assert.AreEqual(0, snapshot.PotentialPower);
            CollectionAssert.AreEqual(new[] {0,1,11,21,31,41,51,62}, p.TalentValues);
            Assert.AreEqual(280, q.TalentValues.Sum());
            Assert.AreEqual(8, q.TalentValues.Distinct().Count());
            Assert.AreEqual((50,123456L,987L), (p.Level,p.Exp,save.SharedExpPool));
            foreach (var pet in save.OwnedPets)
            {
                Assert.AreEqual(data.Pets[pet.UnitId].RecPotential, pet.BoundPotentialId);
                Assert.AreEqual(0, pet.PotentialLevel);
                Assert.IsFalse(pet.PotentialSuspended);
            }
            p.BoundPotentialId = 9;
            p.PotentialLevel = 7;
            p.CultivationRandomCursor = 123;
            p.PendingTalentCandidate = q.TalentValues;
            var loaded = JsonConvert.DeserializeObject<PlayerSaveProfile>(JsonConvert.SerializeObject(save));
            string migrated = JsonConvert.SerializeObject(loaded);
            var again = SaveMigrationV1.Migrate(loaded,data);
            Assert.IsFalse(again.Changed);
            Assert.IsEmpty(again.Returned);
            Assert.IsEmpty(again.CompensationReview);
            Assert.AreEqual(migrated, JsonConvert.SerializeObject(loaded));
            Assert.AreEqual(7, loaded.OwnedPets[0].PotentialLevel);
        }
    }
}
