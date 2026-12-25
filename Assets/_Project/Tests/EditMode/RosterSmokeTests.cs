using System;
using System.IO;
using System.Linq;
using System.Text;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;
using static Aoqi.Tests.EditMode.Fixtures;

namespace Aoqi.Tests.EditMode
{
    internal static class RosterFile
    {
        internal static string Read() => File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(),
            "docs", "design", "mvp-roster.json"), new UTF8Encoding(false, true));
    }

    [TestFixture]
    public class RosterSmokeTests
    {
        private UnitCatalog catalog;
        private RuleSet rules;
        private TeamSpec Kings => Team("P", 1004, 1005, 1002, 1003, 1001);
        private TeamSpec Mixed => Team("M", 1007, 1010, 1009, 1012, 1006);

        [OneTimeSetUp]
        public void Load()
        {
            catalog = CatalogReader.Parse(RosterFile.Read());
            rules = RuleSetFactory.CreateFiveKingsV1();
        }

        [Test]
        public void FiveKingsReplayMatchesEveryStepAndOneHundredRuns()
        {
            var input = new BattleInput(Kings, Mixed, rules, catalog, 1);
            var result = BattleEngine.Run(input);
            var engine = new BattleEngine(input);
            Assert.AreEqual(Side.A, engine.State.FirstSide);
            var opening = engine.Start();
            var shields = opening.Where(item => item.Kind == EventKind.ShieldChanged);
            CollectionAssert.AreEqual(new[] { "A1", "B1" }, shields.Select(item => item.TargetId));
            CollectionAssert.AreEqual(new[] { 468, 452 }, shields.Select(item => ((Change)item.Payload).After));
            Assert.IsTrue(opening.Skip(1).All(item => item.Round == 0 && item.Action == 0));
            var streamed = opening.ToList();
            while (!engine.Finished) streamed.AddRange(engine.Step());
            Assert.IsNull(result.FirstDifference(streamed));
            Assert.AreEqual(result.DrawCount, engine.DrawCount);
            Assert.IsTrue(streamed.Select((item, index) => item.Seq == index).All(valid => valid));
            int randomTargetDraws = streamed.Count(item => item.Kind == EventKind.ActionStarted && item.SourceId == "A5" && item.SkillKey == "super");
            Assert.AreEqual(randomTargetDraws + 3 * streamed.Count(item => item.Kind == EventKind.HitRolled), result.DrawCount);
            for (int iteration = 0; iteration < 100; iteration++)
                Assert.IsNull(result.FirstDifference(BattleEngine.Run(input).Events), "run " + iteration);
            Assert.IsNull(RuleSetFactory.VerifyReplay(result, catalog, RuleSetFactory.CreateFiveKingsV1()));
            Assert.Throws<InvalidOperationException>(() => RuleSetFactory.VerifyReplay(result, CatalogReader.Parse(RosterFile.Read() + " "), rules));
            streamed.RemoveAt(3);
            Assert.AreEqual(3, result.FirstDifference(streamed));
        }

        [Test]
        public void DragonShieldAndExhaustedQueue()
        {
            var result = BattleEngine.Run(new BattleInput(Team("P", 9001), Kings, rules, catalog, 1));
            var firstRound = result.Events.Where(item => item.Round == 1).ToArray();
            CollectionAssert.AreEqual(new[] { "B1", "A1", "B2", "B3", "B4", "A1", "B5" },
                firstRound.Where(item => item.Kind == EventKind.ActionStarted).Select(item => item.SourceId));
            CollectionAssert.AreEqual(new[] { 608, 51, 0 }, firstRound.Where(item => item.Kind == EventKind.ShieldChanged)
                .Select(item => ((Change)item.Payload).After));
            var first = (Damage)firstRound.First(item => item.Kind == EventKind.DamageResolved).Payload;
            Assert.AreEqual((376L, 376, 0), (first.Theoretical, first.Absorbed, first.Loss));
            Assert.IsTrue(result.Events.Any(item => item.TargetId == "B1" && item.Kind == EventKind.DamageResolved && ((Damage)item.Payload).Absorbed == 842));
        }

        [Test]
        public void DoubleStrikeSkipsDeadTargetWithoutAnotherRoll()
        {
            var engine = Start(new BattleInput(Team("P", 9002), Team("G", 1004), rules, catalog, 1));
            engine.Step();
            engine.Step();
            long before = engine.DrawCount;
            var events = engine.Step();
            Assert.AreEqual(3, engine.DrawCount - before);
            Assert.AreEqual(2, events.Single(item => item.Kind == EventKind.DamageResolved).EffectIndex);
            CollectionAssert.AreEqual(new[] { 3, 4 }, events.Where(item => item.Kind == EventKind.EffectSkipped)
                .Select(item => item.EffectIndex));
            Assert.AreEqual(Winner.A, engine.Result.Winner);
        }

        [Test]
        public void DoubleStrikeConsumesTheRemainingShieldInOrder()
        {
            var original = catalog[1004];
            var stats = original.BaseStats.ToArray();
            stats[0] = 30000;
            var fortified = new UnitTemplate(original.Id, original.Name, original.Element, original.Role, stats,
                original.NormalSkill, original.SuperSkill, Skill(new Effect(Primitive.Shield, Target.Self, 10000)));
            var engine = Start(Match(Team("P", 9002), Team("G", 1004), catalog[9002], fortified));
            engine.Step();
            engine.Step();
            long before = engine.DrawCount;
            var events = engine.Step();
            var shields = events.Where(item => item.Kind == EventKind.ShieldChanged).Select(item => (Change)item.Payload).ToArray();
            Assert.AreEqual(2, shields.Length);
            Assert.AreEqual(shields[0].After, shields[1].Before);
            Assert.IsTrue(shields.All(change => change.Before > change.After));
            Assert.AreEqual(6, engine.DrawCount - before);
            Assert.IsTrue(events.Where(item => item.Kind == EventKind.DamageResolved).All(item => ((Damage)item.Payload).Loss == 0));
        }

        [TestCase(1009, "G", "B1,B3,B5")]
        [TestCase(1010, "S", "B1,B2,B3")]
        public void AreaOrderAndPerTargetHitCondition(int id, string formation, string order)
        {
            var dodge = Skill(new Effect(Primitive.AddBuff, Target.Self, 10000, stat: Stat.Dodge, turns: 3));
            var engine = Start(Match(Team("G", id), Team(formation, 1, 1, 2, 1, 1), catalog[id],
                Unit(1, hp: 50000, speed: 1), Unit(2, passive: dodge, hp: 50000, speed: 1)));
            for (int action = 0; action < 6; action++) engine.Step();
            var events = engine.Step();
            Assert.AreEqual(order, string.Join(",", events.Where(item => item.Kind == EventKind.HitRolled).Select(item => item.TargetId)));
            Assert.AreEqual(12, engine.DrawCount);
            if (id != 1009) return;
            CollectionAssert.AreEqual(new[] { "B1", "B5" }, events.Where(item => item.Kind == EventKind.QiChanged && item.EffectIndex == 1)
                .Select(item => item.TargetId));
            CollectionAssert.AreEqual(new[] { (1, "B3", SkipReason.ConditionFailed), (2, "B3", SkipReason.ConditionFailed) },
                events.Where(item => item.Kind == EventKind.EffectSkipped)
                    .Select(item => (item.EffectIndex.Value, item.TargetId, (SkipReason)item.Payload)));
        }

        [Test]
        public void NoahRandomLockUsesOneDrawBeforeRolls()
        {
            var input = Match(Team("P", 1001), Team("P", 1, 1, 1), catalog[1001], Unit(1, hp: 50000, speed: 1));
            var rng = new BattleRng(1);
            for (int draw = 0; draw < 3; draw++) rng.NextInt();
            string expected = "B" + (1 + rng.NextInt(3));
            for (int iteration = 0; iteration < 100; iteration++)
            {
                var engine = Start(input);
                for (int action = 0; action < 4; action++) engine.Step();
                var events = engine.Step();
                Assert.AreEqual(expected, events.Single(item => item.Kind == EventKind.HitRolled).TargetId);
                Assert.AreEqual(7, engine.DrawCount);
            }
        }

        [Test]
        public void RevivalDoesNotRetargetHealOrReplayPassive()
        {
            var passive = Skill(new Effect(Primitive.Shield, Target.Self, 1000));
            var engine = Start(Match(Team("G", 1006, 1), Team("P", 2, 2), catalog[1006],
                Unit(1, passive: passive, hp: 100, speed: 500), Unit(2, Strike, attack: 2000, speed: 1, role: Role.射击)));
            for (int action = 0; action < 3; action++) engine.Step();
            var events = engine.Step();
            var revived = engine.State.TeamA.Units[1];
            Assert.AreEqual((40, 0, 0), (revived.Hp, revived.Qi, revived.Shield));
            Assert.AreEqual("A2", events.Single(item => item.Kind == EventKind.Revived).TargetId);
            Assert.AreEqual("A1", events.Single(item => item.Kind == EventKind.HealResolved).TargetId);
            Assert.AreEqual(25, engine.State.TeamA.Units[0].Qi);
        }
    }
}
