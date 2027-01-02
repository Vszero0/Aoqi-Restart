using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class ClassicBattleTests
    {
        UnitCatalog catalog;
        BattleRuleSetV1 rules;
        CultivationV1Catalog data;

        [OneTimeSetUp]
        public void Load()
        {
            const string root = "Assets/_Project/Configs/";
            string Read(string name) => File.ReadAllText(root+name+".json");
            catalog = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(), Read("world-roster-overlay"),
                Read("evolution-roster-overlay"));
            data = CultivationV1Catalog.Load(root+"cultivation-v1");
            rules = RuleSetFactory.CreateCultivationV1(data);
        }

        // Neutral odds, same element, guaranteed first move, no potential.
        TeamV1 Team(bool first, params int[] ids)
        {
            var team = BattleSaveBridge.BuildSandboxTeamV1(catalog,rules,"P",ids);
            foreach (var m in team.Members)
            {
                m.Rates = new RateBonuses(500,0,0,500,0,0);
                m.Element = Element.普;
                m.Panel = new[] {5000,1000,5000,1000,6000,1000,50000,first ? 1000 : 10};
                m.Hp = m.Panel[6];
                m.Qi = first ? 100 : 0;
                m.PotentialLevel = 0;
                if (!first)
                {
                    m.Normal = new SkillV1 { Id="target", PowerBp=1000 };
                    m.Super = m.Normal.Copy();
                }
            }
            return team;
        }

        IReadOnlyList<BattleEvent> Replay(TeamV1 a, TeamV1 b, uint seed=2013)
        {
            TeamSpec Make(TeamV1 team) => new TeamSpec(team.Formation,team.Members.Select(m =>
                new UnitSpec(System.Array.IndexOf(data.FormationCells[team.Formation],m.Cell)+1,m.PetId)).ToArray());
            var input = new BattleInput(Make(a),Make(b),rules.Rules,catalog,seed);
            return BattleV1Compat.Adapt(rules.Run(a,b,seed),input,null);
        }

        [Test]
        public void StarLinesMatchTheLegacyRosterAtLevel100()
        {
            var order = new[] { Stat.PAtk,Stat.PDef,Stat.MAtk,Stat.MDef,Stat.SAtk,Stat.SDef,Stat.Hp,Stat.Speed };
            foreach (int id in new[] { 587,588,589,598,599,600 })
            {
                var pet = new OwnedPetInstance { UnitId=id, Level=100, TalentValues=new int[8] };
                CollectionAssert.AreEqual(order.Select(s => catalog[id].BaseStats[(int)s]),
                    PetStatCalculatorV1.Compute(data,pet).Final,catalog[id].Name);
            }
        }

        [Test]
        public void UndyingStarCapsIndividualPacketsButCannotStopFollowUpsOrExecution()
        {
            var a = Team(true,3);
            var b = Team(true,600);
            var attacker = a.Members.Single();
            attacker.Panel[7] = 2000;
            attacker.Panel[4] = 200000;
            var hit = attacker.Super = new SkillV1 { Id="test", Channel=Channel.Super };
            var target = b.Members.Single();
            BattleEventV1[] FirstHits() => rules.Run(a,b,2013).Events
                .Where(e => e.Action == 1 && e.Kind == EventV1.Segment).ToArray();
            var one = FirstHits().Single();
            Assert.AreEqual((49999L,1), (one.Amount,one.After.Hp));
            Assert.AreEqual(Technique.UndyingStar,one.TriggeredTechnique);
            var pop = Replay(a,b).Single(e => e.Action == 1 && e.Kind == EventKind.TechniqueTriggered);
            Assert.AreEqual(("B1","B1",Technique.UndyingStar),(pop.SourceId,pop.TargetId,(Technique)pop.Payload));
            target.Hp--;
            Assert.Zero(FirstHits().Single().After.Hp);
            target.Hp++;
            hit.Weights = new[] { 5000,5000 };
            CollectionAssert.AreEqual(new[] {1,0}, FirstHits().Select(e => e.After.Hp));
            hit.Weights = new[] { 10000 };
            hit.Technique = Technique.Execute;
            hit.Parameter = 10000;
            Assert.Zero(FirstHits().Single().After.Hp);
            Assert.AreEqual(Technique.None,FirstHits().Single().TriggeredTechnique);
            hit.Technique = Technique.None;
            attacker.Panel[4] = 5000;
            target.Hp = (int)FirstHits().Single().Amount + 1;
            var natural = FirstHits().Single();
            Assert.AreEqual(1,natural.After.Hp);
            Assert.AreEqual(Technique.None,natural.TriggeredTechnique);
        }

        [TestCase(239,Technique.DrainLife)]
        [TestCase(600,Technique.GuardianStarHeal)]
        public void RecoveryCalloutRequiresAnActualGain(int id, Technique technique)
        {
            var a = Team(true,id,597,617);
            var b = Team(false,3);
            int Count() => Replay(a,b).Count(e => e.Action == 1 && e.Kind == EventKind.TechniqueTriggered
                && e.TargetId == "A1" && (Technique)e.Payload == technique);
            Assert.Zero(Count());
            a.Members[0].Hp -= 10000;
            Assert.AreEqual(1,Count());
        }

        [TestCase(598,597,617,620,15000)]
        [TestCase(599,597,617,620,15000)]
        [TestCase(600,597,617,0,15000)]
        [TestCase(600,597,589,0,0)]
        public void FirestormCountsLivingGuardianStarsOnly(int id, int ally, int other, int last, int heal)
        {
            var a = Team(true,id,ally,other,last);
            a.Members[0].Hp = 20000;
            var b = Team(false,3);
            long Recovery() => rules.Run(a,b,2013).Events.Where(e => e.Action == 1 && e.Kind == EventV1.Heal)
                .Sum(e => e.Delta.Hp);
            Assert.AreEqual(heal,Recovery());
            a.Members[1].Hp = 0;
            Assert.Zero(Recovery());
        }

        [TestCase(588,1050,-3000)]
        [TestCase(589,0,-3000)]
        [TestCase(589,525,-5500)]
        [TestCase(589,1050,-8000)]
        public void DragonChillScalesBlockLossOnlyAfterEvolution(int id, int stars, int loss)
        {
            var a = Team(true,id);
            a.Members[0].Qi = 0;
            a.Members[0].StarPower = stars;
            var b = Team(false,3);
            var proc = rules.Run(a,b,2013).Events.First(e => e.Kind == EventV1.Status &&
                e.Attribute == Stat.Block && e.Reason == "apply");
            Assert.AreEqual(loss,proc.Value);
        }

        [Test]
        public void StarHpScalesAtEntryOnlyAndPreservesInjuryRatio()
        {
            var pet = new OwnedPetInstance { InstanceId="star", UnitId=600, Level=30, TalentValues=new int[8] };
            var stars = new[] { 29,51,46 }.Select(id => new StarGodInstance { ConfigId=id, Level=6 }).ToArray();
            foreach (int level in new[] { 30,100 })
            {
                pet.Level = level;
                var snap = PetStatCalculatorV1.Compute(data,pet,stars);
                int personal = snap.Final[6];
                var entry = BattleSaveBridge.BuildTeamV1(rules,"P",new[] {
                    new DeploymentV1 { Cell=data.FormationCells["P"][0], Pet=snap, Hp=personal/2 }
                }).Members.Single();
                Assert.AreEqual(personal + (level == 30 ? 210 : 1050),entry.Panel[6]);
                Assert.AreEqual(personal/2 * entry.Panel[6] / personal,entry.Hp);
                Assert.AreEqual(personal,entry.PersonalMaxHp);
                Assert.AreEqual(snap.CurrentPower,entry.Power);
            }
        }

        [Test]
        public void EveryLiveFormExecutesBothSkillsWithItsDocumentedTargets()
        {
            int checkedSkills = 0;
            foreach (var unit in catalog.Values)
            foreach (bool super in new[] { false,true })
            {
                var a = Team(true,unit.Id);
                var actor = a.Members[0];
                actor.Qi = super ? 100 : 0;
                var kit = super ? actor.Super : actor.Normal;
                string note = unit.Name+"/"+kit.Id;
                var desc = ClassicSkillBook.Describe(unit,super);
                Assert.AreEqual(kit.Id,desc.Name,note);
                Assert.IsNotEmpty(desc.LoreDescription,note);
                Assert.AreEqual(super ? Channel.Super :
                    data.Pets[unit.Id].AttackChannel == "magic" ? Channel.Magic : Channel.Physical,kit.Channel,note);
                var log = Replay(a,Team(false,3,6));
                var start = log.First(e => e.Kind==EventKind.ActionStarted);
                var cast = (Cast)start.Payload;
                Assert.AreEqual(kit.Id,cast.Name,note);
                Assert.AreEqual(super ? "super" : "normal",start.SkillKey,note);
                Assert.AreEqual(kit.Effects.Length,cast.TargetsByEffect.Count,note);
                var action = log.Where(e => e.Action==1).ToArray();
                var triggers = action.Where(e => e.Kind==EventKind.HitRolled || e.Kind==EventKind.HealResolved)
                    .Select(e => e.TargetId).Distinct().ToArray();
                CollectionAssert.IsSubsetOf(cast.TargetsByEffect[0],triggers,note);
                Assert.IsFalse(action.Any(e => e.Payload is StatusChange sc && sc.After?.Key == Stat.AllStats),note);
                Assert.AreEqual(1,action.Count(e => e.Kind==EventKind.ActionEnded),note);
                checkedSkills++;
            }
            Assert.AreEqual(344,checkedSkills);
        }

        [Test]
        public void NoahRoundStacksAndRandomTargetAreIndependentOfFrontRow()
        {
            var a = Team(true,1001);
            var b = Team(false,3,6,9,10,11);
            var castTargets = new HashSet<string>();
            for (uint seed=1; seed<=40; seed++)
            {
                var log = Replay(a,b,seed);
                var cast = (Cast)log.First(e => e.Kind==EventKind.ActionStarted).Payload;
                Assert.AreEqual(1,cast.TargetsByEffect.Single().Count);
                string selected = cast.TargetsByEffect[0][0];
                Assert.AreEqual(log.First(e => e.Kind==EventKind.HitRolled).TargetId,selected);
                castTargets.Add(selected);
            }
            CollectionAssert.AreEquivalent(new[] { "B1","B2","B3","B4","B5" },castTargets);
            var events = Replay(a,b);
            foreach (var stat in new[] { Stat.Hit,Stat.MAtk })
            {
                var stack = events.Where(e => e.Kind==EventKind.StatusSet && e.TargetId=="A1" &&
                    ((StatusChange)e.Payload).After?.Key==stat).ToArray();
                CollectionAssert.AreEqual(new[] {1,2,3},stack.Select(e => e.Round));
                CollectionAssert.AreEqual(new[] {1000,2000,3000},stack.Select(e => ((StatusChange)e.Payload).After.Value.Value));
            }
            Assert.IsFalse(events.Any(e => e.TargetId=="A1" && e.Payload is StatusChange c && c.After?.Key==Stat.PAtk));
            CollectionAssert.AreEqual(events.ToArray(),Replay(a,b).ToArray());
        }

        [Test]
        public void AdjacentBehindRowAndAllHaveDifferentGeometry()
        {
            var b = Team(false,3,6,9,10,11);
            string[] Attacked(int id) => Replay(Team(true,id),b)
                .Where(e => e.Action==1 && e.Kind==EventKind.HitRolled).Select(e => e.TargetId).ToArray();
            foreach (int id in new[] {104,105,106}) CollectionAssert.AreEqual(new[] {"B2"},Attacked(id));
            CollectionAssert.AreEqual(new[] {"B1","B2"},Attacked(1009));
            CollectionAssert.AreEqual(new[] {"B1","B2","B3","B4","B5"},Attacked(89));
            CollectionAssert.AreEqual(new[] {"B1"},Attacked(1010));
            b.Formation="H";
            b.Members=b.Members.Take(2).ToArray();
            b.Members[1].Cell=3;
            CollectionAssert.AreEqual(new[] {"B1"},Attacked(106));
        }

        [Test]
        public void HealingAndShieldStayOnTheSameInjuredAllyAfterOverheal()
        {
            var a = Team(true,1006,3,6);
            a.Members[1].Hp=49000;
            a.Members[2].Hp=49500;
            var log = Replay(a,Team(false,9));
            var cast = (Cast)log.First(e => e.Kind==EventKind.ActionStarted).Payload;
            CollectionAssert.AreEqual(new[] {"A2","A2"},cast.TargetsByEffect.SelectMany(x => x));
            Assert.AreEqual("A2",log.First(e => e.Kind==EventKind.HealResolved).TargetId);
            var shield = log.First(e => e.Kind==EventKind.ShieldChanged);
            Assert.AreEqual("A2",shield.TargetId);
            Assert.AreEqual(10000,((Change)shield.Payload).After);
            Assert.IsFalse(log.Any(e => e.Action==1 && e.Kind==EventKind.HitRolled));
        }

        [Test]
        public void ShieldAbsorptionUsesActualContactAndDotTypeIsPreserved()
        {
            var a = Team(true,3);
            var b = Team(false,9);
            b.Members[0].Shield = 3500;
            var log = Replay(a,b);
            var hit = log.First(e => e.Kind==EventKind.DamageResolved);
            Assert.AreEqual(3000,((Damage)hit.Payload).Absorbed);
            Assert.AreEqual(0,((Damage)hit.Payload).Loss);
            var shield = log.First(e => e.Kind==EventKind.ShieldChanged && e.Action==1);
            Assert.AreEqual(500,((Change)shield.Payload).After);
            Assert.AreEqual(hit.SourceId,shield.SourceId);
            Assert.AreEqual(hit.SkillKey,shield.SkillKey);
            var dot = (DotDamage)log.First(e => e.Kind==EventKind.DotDamageResolved).Payload;
            Assert.AreEqual(Stat.Burn,dot.Kind);
            Assert.AreEqual(4500,dot.Loss);
            var frozen = Replay(Team(true,77),Team(false,3));
            Assert.AreEqual(Stat.Frozen,frozen.First(e=>e.Kind==EventKind.ActionSkipped).Payload);
            var frost = Replay(Team(true,79),Team(false,3));
            Assert.AreEqual(Stat.Freeze,((DotDamage)frost.First(e => e.Kind==EventKind.DotDamageResolved).Payload).Kind);
        }

        [Test]
        public void LifeDrainCounterAndImmunityDoNotAddCastTargets()
        {
            var a = Team(true,239);
            a.Members[0].Hp -= 5000;
            var b = Team(false,3);
            b.Members[0].Initial = new[] { new BuffV1 { Kind=StatusV1.Reflect,Value=20000 } };
            var log = Replay(a,b);
            var cast = (Cast)log.First(e => e.Kind==EventKind.ActionStarted).Payload;
            CollectionAssert.AreEqual(new[] { "B1" },cast.TargetsByEffect.Single());
            var reflected = log.Single(e => e.Action==1 && e.SkillKey=="reflect" && e.Kind==EventKind.DamageResolved);
            Assert.AreEqual("B1",reflected.SourceId);
            Assert.AreEqual("A1",reflected.TargetId);
            Assert.AreEqual(6000,((Damage)reflected.Payload).Loss);
            b.Members[0].Initial = new[] { new BuffV1 { Kind=StatusV1.Immunity,Value=1 } };
            log=Replay(a,b);
            var hit = (HitRoll)log.First(e => e.Kind==EventKind.HitRolled).Payload;
            Assert.IsFalse(hit.Hit);
            Assert.IsTrue(hit.Immune);
            Assert.IsFalse(log.Any(e => e.Action==1 && e.Kind==EventKind.DamageResolved));
        }

        [Test]
        public void EffectIndexFollowsSkillOrderAcrossTargets()
        {
            var row = Replay(Team(true,1009),Team(false,3,6));
            var contact = row.Where(e => e.Action == 1 &&
                (e.Kind == EventKind.HitRolled || e.Kind == EventKind.DamageResolved)).ToArray();
            CollectionAssert.AreEqual(new[] {"B1","B1","B2","B2"},contact.Select(e => e.TargetId));
            Assert.IsTrue(contact.All(e => e.EffectIndex == 0));
            var support = Replay(Team(true,1006),Team(false,3));
            Assert.AreEqual(0,support.First(e => e.Kind == EventKind.HealResolved).EffectIndex);
            Assert.AreEqual(1,support.First(e => e.Kind == EventKind.ShieldChanged).EffectIndex);
            Assert.IsNull(support.First(e => e.Kind == EventKind.ActionEnded).EffectIndex);
        }

        [Test]
        public void CampaignHpRoundTripsFormationBonusAndIncludesFallenPets()
        {
            var a = Team(true,3,6);
            var first = a.Members[0];
            first.PersonalMaxHp = 40000;
            first.Hp = 12345 * 5 / 4;
            var b = Team(false,9);
            b.Members[0].Hp = 1;
            var r = new PreparedBattleV1 { Result=rules.Run(a,b,2013) };
            var saved = r.ExtractCampaignHp();
            Assert.AreEqual(2,saved.Count);
            Assert.AreEqual(12345,saved[first.InstanceId]);
            Assert.AreEqual(a.Members[1].PersonalMaxHp,saved[a.Members[1].InstanceId]);
            first.Hp = 1;
            b.Members[0].Hp = 50000;
            b.Members[0].Normal.PowerBp = 10000;
            r.Result = rules.Run(a,b,2013);
            Assert.AreEqual(0,r.ExtractCampaignHp()[first.InstanceId]);
        }

        [Test]
        public void DrainPairTransfersFlatPointsAndLearnCopiesOnlyBenefits()
        {
            var a = Team(true,1005);
            var b = Team(false,3);
            a.Members[0].Qi = 0;
            var log = Replay(a,b);
            int Delta(string id, Stat key) => ((StatusChange)log.Single(e => e.Action == 1 && e.TargetId == id &&
                e.Kind == EventKind.StatusSet && ((StatusChange)e.Payload).After?.Key == key).Payload).After.Value.Value;
            Assert.AreEqual(-1750,Delta("B1",Stat.PAtkFlat));
            Assert.AreEqual(1750,Delta("A1",Stat.PAtkFlat));
            Assert.AreEqual(-350,Delta("B1",Stat.PDefFlat));
            Assert.AreEqual(350,Delta("A1",Stat.PDefFlat));
            a = Team(true,1003);
            Assert.AreEqual(3600,((Damage)Replay(a,b).First(e => e.Kind == EventKind.DamageResolved).Payload).Loss);
            b.Members[0].Initial = new[]
            {
                new BuffV1 { Kind=StatusV1.Modifier,Attribute=Stat.MAtk,Value=1100 },
                new BuffV1 { Kind=StatusV1.Modifier,Attribute=Stat.Hit,Value=-500 },
                new BuffV1 { Kind=StatusV1.Immunity,Value=1,Dispellable=false,Turns=1 }
            };
            a.Members[0].Qi = 0;
            Assert.IsFalse(Replay(a,b).Any(e => e.Action==1 && e.Kind==EventKind.StatusSet && e.TargetId=="A1"));
            b.Members[0].Initial[2].Kind = StatusV1.Regen;
            log = Replay(a,b);
            Assert.AreEqual(1100,Delta("A1",Stat.MAtk));
            Assert.AreEqual(1,log.Count(e => e.Action==1 && e.Kind==EventKind.StatusSet && e.TargetId=="A1"));
        }

        [Test]
        public void FeastCapsAndDespairBranchesNeverStack()
        {
            var b = Team(false,3);
            var log = Replay(Team(true,1004),b);
            int[] Values(Stat key) => log.Where(e => e.Kind==EventKind.StatusSet && e.TargetId=="A1" &&
                ((StatusChange)e.Payload).After?.Key == key && e.SourceId=="A1")
                .Select(e => ((StatusChange)e.Payload).After.Value.Value).ToArray();
            CollectionAssert.AreEqual(new[] {1,2,3,4},Values(Stat.Drumstick));
            CollectionAssert.AreEqual(new[] {2000,4000,5000},Values(Stat.MDefFlat));
            var outcomes = new HashSet<int>();
            var a = Team(true,1002);
            for (uint seed=1; seed<=40; seed++)
            {
                var action = Replay(a,b,seed).Where(e => e.Action==1).ToArray();
                int loss = ((Damage)action.First(e => e.Kind == EventKind.DamageResolved).Payload).Loss;
                outcomes.Add(loss);
                var pain = action.Where(e => e.Kind==EventKind.StatusSet && ((StatusChange)e.Payload).After?.Key == Stat.Pain);
                Assert.AreEqual(loss == 3000 ? 1 : 0,pain.Count());
                if (loss == 3000) Assert.AreEqual(1000,((StatusChange)pain.Single().Payload).After.Value.Value);
            }
            CollectionAssert.AreEquivalent(new[] {3000,4050},outcomes);
        }

        [Test]
        public void BossOnlyTriggersHavePerBattleBudgets()
        {
            var b = Team(false,3);
            var a = Team(true,955);
            b.Members[0].Hp = b.Members[0].Panel[6] = 200000;
            int Crits() => Replay(a,b).Count(e => e.SourceId=="A1" && e.Kind==EventKind.HitRolled &&
                ((HitRoll)e.Payload).Critical);
            Assert.AreEqual(0,Crits());
            b.Members[0].Encounter = EncounterV1.Boss;
            Assert.AreEqual(3,Crits());
            Assert.AreEqual(3,Crits());
            var log = Replay(Team(true,956),b);
            Assert.AreEqual(2,log.Count(e => e.SourceId=="B1" && e.Kind==EventKind.HitRolled &&
                ((HitRoll)e.Payload).Blocked));
            var supers = log.Where(e => e.SourceId=="A1" && e.SkillKey=="super" &&
                e.Kind==EventKind.DamageResolved).Select(e => ((Damage)e.Payload).Loss).Take(2);
            CollectionAssert.AreEqual(new[] {9000,3000},supers);
            log = Replay(Team(true,964),b);
            Assert.AreEqual(1,log.Count(e => e.SourceId=="B1" && e.Kind==EventKind.HitRolled &&
                ((HitRoll)e.Payload).HitBP==100));
        }

        [Test]
        public void PreviewAndLiveAttributesComeFromTheCastSnapshot()
        {
            var a = Team(true,1001);
            var events = Replay(a,Team(false,3));
            var opening = (Opening)events[0].Payload;
            Assert.AreEqual(5000,opening.Units[0].Panel[(int)Stat.MAtk]);
            foreach (int round in new[]{1,2,3})
            {
                var live = (Snapshot<int>)events.Last(e => e.Kind == EventKind.PanelChanged &&
                    e.Round==round && e.TargetId=="A1").Payload;
                Assert.AreEqual(5000+500*round,live[(int)Stat.MAtk]);
                Assert.AreEqual(10000+1000*round,live[(int)Stat.Hit]);
                Assert.AreEqual(5000,live[(int)Stat.PAtk]);
            }
            var b = Team(false,3);
            b.Members[0].Initial = new[] { new BuffV1 { Kind=StatusV1.StatsUp,Value=2000,Turns=1 } };
            events = Replay(a,b);
            Assert.AreEqual(12,((Opening)events[0].Payload).Units[1].Panel[(int)Stat.Speed]);
            var reset = (Snapshot<int>)events.Last(e => e.Kind == EventKind.PanelChanged && e.TargetId == "B1").Payload;
            Assert.AreEqual(10,reset[(int)Stat.Speed]);
            Assert.AreEqual(5000,reset[(int)Stat.PAtk]);
        }

        [Test]
        public void LiveSandboxReplaysActualNoahCastAndAccountsForEachShield()
        {
            TeamSpec SideOf(string formation, params int[] ids) =>
                new TeamSpec(formation,ids.Select((id,i) => new UnitSpec(i+1,id)).ToArray());
            var input = new BattleInput(SideOf("M",1004,1005,1003,1002,1001),
                SideOf("P",1008,1007,1006,1009,1010),rules.Rules,catalog,2013);
            var prep = BattleSaveBridge.BuildSandboxV1(input,rules);
            var log = prep.Events;
            CollectionAssert.AreEqual(log.ToArray(),BattleSaveBridge.BuildSandboxV1(input,rules).Events.ToArray());
            var start = (Opening)log[0].Payload;
            Assert.IsTrue(start.Units.All(u => u.Qi==50));
            Assert.AreEqual(5,prep.TeamA.Members.Length);
            Assert.AreEqual(5,prep.TeamB.Members.Length);
            var noah = log.First(e=>e.Kind==EventKind.ActionStarted && e.SkillKey=="super" && e.SourceId=="A5");
            Assert.AreEqual(2,noah.Round);
            CollectionAssert.AreEqual(new[] {"B3"},((Cast)noah.Payload).TargetsByEffect.Single());
            var hit = log.Single(e=>e.Action==noah.Action && e.Kind==EventKind.DamageResolved);
            Assert.AreEqual("B3",hit.TargetId);
            var damage = (Damage)hit.Payload;
            Assert.AreEqual(1208,damage.Absorbed);
            Assert.AreEqual(4343,damage.Loss);
            var shields = start.Units.ToDictionary(u=>u.Id,u=>0);
            var hp = start.Units.ToDictionary(u=>u.Id,u=>u.Hp);
            var qi = start.Units.ToDictionary(u=>u.Id,u=>u.Qi);
            foreach (var e in log)
            {
                string id=e.TargetId;
                switch(e.Kind)
                {
                    case EventKind.ShieldChanged:
                        Assert.AreEqual(shields[id],((Change)e.Payload).Before);
                        shields[id]=((Change)e.Payload).After;
                        break;
                    case EventKind.DamageResolved: hp[id]=((Damage)e.Payload).After; break;
                    case EventKind.DotDamageResolved: hp[id]=((DotDamage)e.Payload).After; break;
                    case EventKind.HealResolved:
                    case EventKind.Revived: hp[id]=((Change)e.Payload).After; break;
                    case EventKind.QiChanged: qi[id]=((Change)e.Payload).After; break;
                    case EventKind.LethalPrevented: hp[id]=(int)e.Payload; break;
                    case EventKind.Died: hp[id]=qi[id]=shields[id]=0; break;
                }
            }
            foreach (var u in prep.Result.Units)
            {
                var id=start.Units.Single(x=>x.Cell==u.Cell && x.Id.StartsWith(u.Side.ToString())).Id;
                Assert.AreEqual(u.Hp,hp[id],id);
                Assert.AreEqual(u.Qi,qi[id],id);
                Assert.AreEqual(u.Shield,shields[id],id);
            }
        }

        [Test]
        public void FireCatTransformsOnlyOneBossAndSkipsExactlyOneTurn()
        {
            var a = Team(true,957);
            var b = Team(false,3);
            b.Members[0].Hp = b.Members[0].Panel[6] = 200000;
            Assert.IsFalse(Replay(a,b).Any(e => e.Kind==EventKind.ActionSkipped));
            b.Members[0].Encounter = EncounterV1.Boss;
            var log = Replay(a,b);
            var skipped = log.Single(e => e.Kind==EventKind.ActionSkipped);
            Assert.AreEqual(Stat.RoastFish,skipped.Payload);
            Assert.AreEqual("B1",skipped.TargetId);
            Assert.AreEqual(1,skipped.Round);
            Assert.IsTrue(log.Any(e => e.Kind==EventKind.ActionStarted && e.SourceId=="B1" && e.Round==2));
        }

        [Test]
        public void LastStandTriggersAfterTheSuperAndIsSpentOnTheFirstLethalHit()
        {
            var a = Team(true,1008);
            var b = Team(false,3);
            a.Members[0].Hp = 2;
            b.Members[0].Normal.PowerBp=10000;
            b.Members[0].Super.PowerBp=10000;
            var log = Replay(a,b);
            var stand = log.Single(e => e.Kind==EventKind.LethalPrevented);
            Assert.AreEqual(1,stand.Payload);
            Assert.AreEqual(1,stand.Round);
            var buff = log.Single(e=>e.Kind==EventKind.StatusSet && e.TargetId=="A1" &&
                ((StatusChange)e.Payload).After?.Key==Stat.PAtk);
            Assert.AreEqual(10000,((StatusChange)buff.Payload).After.Value.Value);
            Assert.AreEqual(2,log.Single(e=>e.Kind==EventKind.Died).Round);
            a.Members[0].Qi=0;
            Assert.IsFalse(Replay(a,b).Any(e=>e.Kind==EventKind.LethalPrevented));
        }

        [Test]
        public void PotentialCalloutsIdentifyOwnerAndIgnoreSuspendedOrUnsuccessfulRolls()
        {
            var a = Team(true,1009);
            var b = Team(false,3,6);
            var input = new BattleInput(new TeamSpec("P",new UnitSpec(1,1009)),
                new TeamSpec("P",new UnitSpec(1,3),new UnitSpec(2,6)),rules.Rules,catalog,2013);
            a.Members[0].PotentialId = 33;
            a.Members[0].PotentialLevel = 10;
            b.Members[0].PotentialId = 35;
            b.Members[0].PotentialLevel = 10;
            BattleEvent[] Callouts() => BattleV1Compat.Adapt(rules.RunWithPotentials(a,b,2013),input,null,data.PotentialName)
                .Where(e => e.Action == 1 && e.Kind == EventKind.PotentialTriggered).ToArray();
            var notices = Callouts();
            Assert.AreEqual(2,notices.Length);
            Assert.AreEqual(data.PotentialName(33),notices.Single(e=>e.TargetId=="A1").Payload);
            Assert.AreEqual(data.PotentialName(35),notices.Single(e=>e.TargetId=="B1").Payload);
            a.Members[0].PotentialSuspended = true;
            b.Members[0].PotentialId = 34;
            b.Members[0].PotentialLevel = 1;
            var result = rules.RunWithPotentials(a,b,2013);
            var proc = result.Events.Single(e=>e.Action==1 && e.Kind==EventV1.PotentialRoll);
            Assert.AreEqual(proc.Hit ? 1 : 0,Callouts().Length);
            if (proc.Hit) Assert.AreEqual("B1",Callouts().Single().TargetId);
        }
    }
}
