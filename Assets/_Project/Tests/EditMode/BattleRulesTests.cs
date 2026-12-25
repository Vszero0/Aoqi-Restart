using System;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    internal static class Fixtures
    {
        internal static Skill Skill(params Effect[] effects) => new Skill("fixture", effects);
        internal static Skill Rest => Skill(new Effect(Primitive.Heal, Target.Self, 10000, stat: Stat.MAtk));
        internal static Skill Strike => Skill(new Effect(Primitive.Damage, Target.Enemy, 10000));

        internal static UnitTemplate Unit(int id, Skill normal = null, Skill super = null, Skill passive = null,
            int hp = 10000, int attack = 100, int defense = 100, int speed = 100, Element element = Element.水,
            Role role = Role.治疗) => new UnitTemplate(id, "unit", element, role,
                new[] { hp, attack, attack, defense, defense, attack, defense, speed }, normal ?? Rest, super ?? Rest, passive);

        internal static TeamSpec Team(string formation, params int[] ids) => new TeamSpec(formation,
            ids.Select((id, index) => new UnitSpec(index + 1, id)).ToArray());

        internal static BattleInput Match(TeamSpec teamA, TeamSpec teamB, params UnitTemplate[] units) =>
            new BattleInput(teamA, teamB, RuleSetFactory.CreateFiveKingsV1(), new UnitCatalog(units), 1);

        internal static BattleEngine Start(BattleInput input)
        {
            var engine = new BattleEngine(input);
            engine.Start();
            return engine;
        }
    }

    [TestFixture]
    public class BattleRulesTests
    {
        [Test]
        public void GridAndFormations()
        {
            var rules = RuleSetFactory.CreateFiveKingsV1();
            int cell = rules.Formations["P"].Cells[0];
            Assert.AreEqual(1, cell);
            Assert.AreEqual((2, 0), Grid.Screen(Side.A, cell));
            Assert.AreEqual((3, 0), Grid.Screen(Side.B, cell));
            for (int number = 1; number <= 9; number++)
            {
                var (row, depth) = Grid.Position(number);
                Assert.AreEqual(number, Grid.Cell(row, depth));
                Assert.AreEqual(5, Grid.Screen(Side.A, number).x + Grid.Screen(Side.B, number).x);
            }
            CollectionAssert.AreEqual(
                new[] { "12569", "12589", "42586", "47283", "42839", "17539", "17286", "14756", "72539", "72836" },
                "PMGCEHDSWQ".Select(key => string.Concat(rules.Formations[key.ToString()].Cells)));
            Assert.Throws<ArgumentOutOfRangeException>(() => Grid.Position(10));
            Assert.Throws<ArgumentOutOfRangeException>(() => Grid.Cell(-1, 0));
        }

        [Test]
        public void SerializedBadgeIndicesStayStable()
        {
            Assert.AreEqual("水 火 草 光 暗 武 机械 风 电 土 龙 普 冰 飞行 美食 超能 幻化 恶魔 萌 战神",
                string.Join(" ", Enum.GetNames(typeof(Element))));
            Assert.AreEqual("肉盾 利爪 平衡 治疗 魔法 射击 英雄物理 英雄魔法 召唤师物理 召唤师魔法",
                string.Join(" ", Enum.GetNames(typeof(Role))));
        }

        [TestCase(Element.水, "火 电", "龙")]
        [TestCase(Element.火, "暗 草", "龙")]
        [TestCase(Element.草, "水", "龙")]
        [TestCase(Element.光, "暗 冰 草", "")]
        [TestCase(Element.暗, "机械 草 水", "")]
        [TestCase(Element.武, "普", "")]
        [TestCase(Element.机械, "美食", "")]
        [TestCase(Element.风, "土", "")]
        [TestCase(Element.电, "超能 飞行", "")]
        [TestCase(Element.土, "水", "")]
        [TestCase(Element.龙, "冰", "")]
        [TestCase(Element.普, "", "")]
        [TestCase(Element.冰, "龙", "")]
        [TestCase(Element.飞行, "武 风", "")]
        [TestCase(Element.美食, "幻化", "龙")]
        [TestCase(Element.超能, "恶魔 武 暗", "龙")]
        [TestCase(Element.幻化, "暗 光", "")]
        [TestCase(Element.恶魔, "萌 机械 武", "龙")]
        [TestCase(Element.萌, "美食", "")]
        [TestCase(Element.战神, "飞行 风", "")]
        public void DirectedElementTable(Element attacker, string strong, string weak)
        {
            var row = RuleSetFactory.CreateFiveKingsV1().ElementMatrix[(int)attacker];
            Assert.AreEqual(20, row.Count);
            foreach (Element defender in Enum.GetValues(typeof(Element)))
            {
                string name = defender.ToString();
                int expected = strong.Split(' ').Contains(name) ? 15000 : weak.Split(' ').Contains(name) ? 5000 : 10000;
                Assert.AreEqual(expected, row[(int)defender], name);
            }
        }

        [Test]
        public void RngGoldenAndZeroMapping()
        {
            var rng = new BattleRng(1);
            CollectionAssert.AreEqual(new[] { 369, 4689, 5461 }, new[] { rng.NextInt(), rng.NextInt(), rng.NextInt() });
            Assert.AreEqual(3, rng.DrawCount);
            var zero = new BattleRng(0);
            var mapped = new BattleRng(0x6D2B79F5u);
            for (int index = 0; index < 100; index++) Assert.AreEqual(mapped.NextInt(), zero.NextInt());
        }

        [Test]
        public void TrainingTalentAndBuffsUseOneFloorAndInputsAreCopied()
        {
            var training = new[] { 255, 255, 0, 0, 0, 0, 0, 0 };
            var member = new UnitSpec(3, 1, training, Stat.PAtk, 1000);
            training[0] = -1;
            var buff = Fixtures.Skill(new Effect(Primitive.AddBuff, Target.Self, 1500, stat: Stat.PAtk, turns: 1));
            var engine = Fixtures.Start(Fixtures.Match(new TeamSpec("P", member), Fixtures.Team("E", 1), Fixtures.Unit(1, buff)));
            var unit = engine.State.TeamA.Units.Single();
            Assert.AreEqual(11020, unit.MaxHp);
            Assert.AreEqual(793, unit.Get(Stat.PAtk));
            Assert.AreEqual(120, unit.Get(Stat.SAtk));
            engine.Step();
            Assert.AreEqual(884, unit.Get(Stat.PAtk));
            engine.Step();
            Assert.IsTrue(engine.Step().Any(item => item.Kind == EventKind.StatusExpired));
            Assert.AreEqual(793, unit.Get(Stat.PAtk));
        }

        [Test]
        public void InvalidTeamsFailBeforeStart()
        {
            var member = new UnitSpec(1, 1);
            foreach (var invalid in new[] { new TeamSpec("P"), new TeamSpec("?", member), new TeamSpec("P", member, member),
                new TeamSpec("P", new UnitSpec(6, 1)), Fixtures.Team("P", 2),
                new TeamSpec("P", new UnitSpec(1, 1, talentBP: 1001)),
                new TeamSpec("P", new UnitSpec(1, 1, new[] { 256, 0, 0, 0, 0, 0, 0, 0 })),
                new TeamSpec("P", new UnitSpec(1, 1, new[] { 255, 255, 1, 0, 0, 0, 0, 0 })) })
                Assert.Throws<ArgumentException>(() => new BattleEngine(Fixtures.Match(invalid, Fixtures.Team("P", 1), Fixtures.Unit(1))));
        }

        [TestCase(false, "A1,B2,A3,B4,A5")]
        [TestCase(true, "A1,B4,A3,A5")]
        public void TiedSpeedSparseQueueAndRevival(bool lethal, string expected)
        {
            var teamA = new TeamSpec("H", new UnitSpec(5, 4), new UnitSpec(1, 1), new UnitSpec(3, 4));
            var teamB = new TeamSpec("E", new UnitSpec(4, 3), new UnitSpec(2, 2));
            var revive = Fixtures.Skill(new Effect(Primitive.Revive, Target.AllyDead, 4000));
            var engine = Fixtures.Start(Fixtures.Match(teamA, teamB,
                Fixtures.Unit(1, lethal ? Fixtures.Strike : Fixtures.Rest, attack: 300),
                Fixtures.Unit(2, hp: 100, speed: 150), Fixtures.Unit(3, revive, speed: 150), Fixtures.Unit(4)));
            Assert.AreEqual(engine.State.TeamA.Speed, engine.State.TeamB.Speed);
            var actors = new System.Collections.Generic.List<string>();
            while (true)
            {
                var events = engine.Step();
                actors.Add(events.Single(item => item.Kind == EventKind.ActionStarted).SourceId);
                if (events.Any(item => item.Kind == EventKind.RoundEnded)) break;
            }
            Assert.AreEqual(expected, string.Join(",", actors));
            if (lethal) Assert.AreEqual(40, engine.State.TeamB.Units[0].Hp);
            var next = (RoundSnapshot)engine.Step()[0].Payload;
            CollectionAssert.Contains(next.TeamB, "B2");
        }

        [Test]
        public void RevivingBeforeQueueHeadReachedDoesNotRestoreTurn()
        {
            var revive = Fixtures.Skill(new Effect(Primitive.Revive, Target.AllyDead, 5000));
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("G", 1), TeamWithBackSlot(),
                Fixtures.Unit(1, Fixtures.Strike, attack: 500, speed: 500), Fixtures.Unit(2, revive), Fixtures.Unit(3, hp: 10)));
            Assert.AreEqual("B4", engine.Step().Single(item => item.Kind == EventKind.Died).TargetId);
            var events = engine.Step();
            Assert.AreEqual("B4", events.Single(item => item.Kind == EventKind.Revived).TargetId);
            Assert.AreEqual(EventKind.RoundEnded, events.Last().Kind);
            Assert.AreEqual(2, engine.State.Action);

            TeamSpec TeamWithBackSlot() => new TeamSpec("P", new UnitSpec(2, 2), new UnitSpec(4, 3));
        }

        [TestCase(false, false, "B1")]
        [TestCase(true, false, "B3")]
        [TestCase(true, true, "B2")]
        public void DistanceRowDepthAndTaunt(bool sameRow, bool taunt, string expected)
        {
            var baseline = RuleSetFactory.CreateFiveKingsV1();
            var formations = baseline.Formations.ToDictionary(pair => pair.Key, pair => pair.Value);
            formations["fixture"] = new Formation(Stat.Hit, 0, 3, 7, 6, 1, 2);
            var rules = new RuleSet("fixture", formations, baseline.Roles.ToDictionary(pair => pair.Key, pair => pair.Value), baseline.ElementMatrix);
            Assert.AreEqual(10000, rules.DamageScaleBP);
            var passive = Fixtures.Skill(new Effect(Primitive.Taunt, Target.Self, turns: 1));
            var catalog = new UnitCatalog(new[] { Fixtures.Unit(1, Fixtures.Strike, speed: 500), Fixtures.Unit(2),
                Fixtures.Unit(3, passive: taunt ? passive : null) });
            var enemies = Fixtures.Team("fixture", sameRow ? new[] { 2, 3, 2 } : new[] { 2, 3 });
            var engine = Fixtures.Start(new BattleInput(Fixtures.Team("G", 1), enemies, rules, catalog, 1));
            Assert.AreEqual(expected, engine.Step().Single(item => item.Kind == EventKind.HitRolled).TargetId);
        }

        [Test]
        public void QiCycleAndNoTargetPayment()
        {
            var revive = Fixtures.Skill(new Effect(Primitive.Revive, Target.AllyDead, 4000));
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("P", 1), Fixtures.Team("P", 1), Fixtures.Unit(1, super: revive)));
            var actor = engine.State.TeamA.Units[0];
            Assert.AreEqual(50, actor.Qi);
            foreach (int expected in new[] { 100, 0, 50, 100 })
            {
                var events = engine.Step();
                Assert.AreEqual(expected, actor.Qi);
                if (expected == 0) Assert.Less(events.Single(item => item.Kind == EventKind.QiChanged).Seq,
                    events.Single(item => item.Kind == EventKind.EffectSkipped).Seq);
                engine.Step();
            }
            Assert.AreEqual(0, engine.DrawCount);
        }

        [TestCase(false, 75)]
        [TestCase(true, 85)]
        public void ShieldedHitsAndBlockQi(bool block, int expected)
        {
            var passive = Fixtures.Skill(new Effect(Primitive.Shield, Target.Self, 10000),
                new Effect(Primitive.AddBuff, Target.Self, block ? 10000 : 1, stat: Stat.Block, turns: 1));
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("H", 1), Fixtures.Team("H", 2),
                Fixtures.Unit(1, Fixtures.Strike), Fixtures.Unit(2, passive: passive)));
            var target = engine.State.TeamB.Units[0];
            engine.Step();
            Assert.AreEqual(expected, target.Qi);
            Assert.AreEqual(target.MaxHp, target.Hp);
            Assert.AreEqual(9999, target.Shield);
            var twice = Fixtures.Skill(Fixtures.Strike.Effects[0], Fixtures.Strike.Effects[0]);
            var second = Fixtures.Start(Fixtures.Match(Fixtures.Team("H", 1), Fixtures.Team("H", 2),
                Fixtures.Unit(1, twice), Fixtures.Unit(2)));
            second.Step();
            Assert.AreEqual(100, second.State.TeamB.Units[0].Qi);
            Assert.AreEqual(6, second.DrawCount);
        }

        [Test]
        public void ThresholdAndCheckedDamage()
        {
            Assert.IsTrue(DamageCalculator.Pass(9499, 9500));
            Assert.IsFalse(DamageCalculator.Pass(9500, 9500));
            var rules = RuleSetFactory.CreateFiveKingsV1();
            Assert.AreEqual(1, DamageCalculator.Calculate(rules, 1, 800, 12000, 5000, false, true));
            Assert.AreEqual(108, DamageCalculator.Calculate(rules, 2000, 800, 12000, 15000, true, true, 10000));
            // Floor after each multiplier: 107 -> 64 -> 96 -> 144 -> 72 -> 86 -> 64.
            Assert.AreEqual(64, DamageCalculator.Calculate(rules, 207, 100, 10000, 15000, true, true,
                reductionBP: 2500, dealModBP: 2000));
            Assert.AreEqual(6, DamageCalculator.Calculate(rules, 100, 0, 10000, 10000, false, false, dealModBP: -10000));
            Assert.Throws<OverflowException>(() => DamageCalculator.Scale(long.MaxValue, 2));
            var critical = Fixtures.Skill(new Effect(Primitive.AddBuff, Target.Self, 10000, stat: Stat.Crit, turns: 1));
            var shield = Fixtures.Skill(new Effect(Primitive.Shield, Target.Self, 4000),
                new Effect(Primitive.AddBuff, Target.Self, 10000, stat: Stat.Block, turns: 1));
            var attack = Fixtures.Skill(new Effect(Primitive.Damage, Target.Enemy, 12000));
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("H", 1), Fixtures.Team("H", 2),
                Fixtures.Unit(1, attack, passive: critical, attack: 2000),
                Fixtures.Unit(2, passive: shield, hp: 750, defense: 800, element: Element.火)));
            var events = engine.Step();
            var damage = (Damage)events.Single(item => item.Kind == EventKind.DamageResolved).Payload;
            Assert.AreEqual((1080L, 300, 750, 0), (damage.Theoretical, damage.Absorbed, damage.Loss, damage.After));
            Assert.AreEqual(Winner.A, engine.Result.Winner);
            var dead = engine.State.TeamB.Units[0];
            Assert.AreEqual(0, dead.Shield + dead.Qi + dead.Statuses.Count);
            Assert.AreEqual(1, ((Death)events.Single(item => item.Kind == EventKind.Died).Payload).Cleared.Count);
        }

        [TestCase(Role.肉盾, 9500, 500, 1700, 10000)]
        [TestCase(Role.利爪, 9500, 1500, 500, 10000)]
        [TestCase(Role.平衡, 9500, 900, 900, 10000)]
        [TestCase(Role.治疗, 9500, 500, 500, 11000)]
        [TestCase(Role.魔法, 10000, 500, 500, 10000)]
        [TestCase(Role.射击, 10300, 500, 500, 10000)]
        [TestCase(Role.英雄物理, 9500, 900, 900, 10000)]
        [TestCase(Role.英雄魔法, 10000, 500, 500, 10000)]
        [TestCase(Role.召唤师物理, 9500, 900, 900, 10000)]
        [TestCase(Role.召唤师魔法, 10000, 500, 500, 10000)]
        public void RoleModifiersApplyOnce(Role role, int hit, int crit, int block, int healing)
        {
            var input = Fixtures.Match(Fixtures.Team("M", 1), Fixtures.Team("P", 1), Fixtures.Unit(1, role: role));
            var unit = Fixtures.Start(input).State.TeamA.Units[0];
            Assert.AreEqual((hit, crit, block, healing), (unit.Get(Stat.Hit), unit.Get(Stat.Crit), unit.Get(Stat.Block), input.Rules.Roles[role].Healing));
            Assert.AreEqual((100, 120, 120), (unit.Get(Stat.PAtk), unit.Get(Stat.MAtk), unit.Get(Stat.SAtk)));
        }

        [Test]
        public void InnateAndEquippedRatesCombineOnceBeforeOpposingRates()
        {
            var template = new UnitTemplate(1, "rates", Element.普, Role.平衡, Fixtures.Unit(1).BaseStats,
                Fixtures.Strike, Fixtures.Rest, innateRatesBP: new RateBonuses(200, 400, 500, 100, 700, 300));
            var member = new UnitSpec(1, 1, rateBonusesBP: new RateBonuses(600, 800, 900, 200, 1000, 400));
            var team = new TeamSpec("P", member);
            var engine = Fixtures.Start(Fixtures.Match(team, team, template));
            var unit = engine.State.TeamA.Units[0];
            Assert.AreEqual((10300, 1200, 2300, 2600),
                (unit.Get(Stat.Hit), unit.Get(Stat.Dodge), unit.Get(Stat.Crit), unit.Get(Stat.Block)));
            var roll = (HitRoll)engine.Step().Single(e => e.Kind == EventKind.HitRolled).Payload;
            Assert.AreEqual((9100, 2000, 1900), (roll.HitBP, roll.CritBP, roll.BlockBP));
        }

        [Test]
        public void BossHpAndZeroDefensesApplyToInstancesOnly()
        {
            var template = Fixtures.Unit(1, hp: 1001, defense: 0);
            var boss = new UnitSpec(1, 1, finalStats: template.BaseStats, isBossEncounter: true, bossHpMultiplierBP: 25000);
            var state = Fixtures.Start(Fixtures.Match(Fixtures.Team("D", 1), new TeamSpec("D", boss), template)).State;
            var player = state.TeamA.Units[0];
            var enemy = state.TeamB.Units[0];
            Assert.IsFalse(player.IsBossEncounter);
            Assert.IsTrue(enemy.IsBossEncounter);
            Assert.AreEqual((1001, 1001, 2502), (template.BaseStats[0], player.MaxHp, enemy.Hp));
            foreach (var stat in new[] { Stat.PDef, Stat.MDef, Stat.SDef })
                Assert.AreEqual((0, 0), (player.Get(stat), enemy.Get(stat)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new UnitSpec(1, 1, bossHpMultiplierBP: 9999));
            Assert.Throws<ArgumentOutOfRangeException>(() => new UnitSpec(1, 1, bossHpMultiplierBP: 1000001));
        }

        [Test]
        public void BossOnlyEffectSpendsItsLimitOnEligibleTargetsPerBattle()
        {
            var attack = Fixtures.Skill(new Effect(Primitive.Damage, Target.EnemyRow, 10000,
                condition: Condition.TargetIsBoss, maxTriggers: 1));
            var enemies = new TeamSpec("P", new UnitSpec(1, 2), new UnitSpec(2, 2, isBossEncounter: true));
            var input = Fixtures.Match(Fixtures.Team("P", 1), enemies,
                Fixtures.Unit(1, attack, attack, speed: 300), Fixtures.Unit(2));
            var engine = Fixtures.Start(input);
            var first = engine.Step();
            Assert.AreEqual("B1", first.Single(e => e.Kind == EventKind.EffectSkipped).TargetId);
            Assert.AreEqual("B2", first.Single(e => e.Kind == EventKind.DamageResolved).TargetId);
            engine.Step();
            engine.Step();
            var second = engine.Step();
            CollectionAssert.AreEqual(new[] { SkipReason.ConditionFailed, SkipReason.ConditionFailed },
                second.Where(e => e.Kind == EventKind.EffectSkipped).Select(e => e.Payload));
            Assert.AreEqual(3, engine.DrawCount);
            Assert.AreEqual(1, Fixtures.Start(input).Step().Count(e => e.Kind == EventKind.HitRolled));
        }

        [Test]
        public void RefreshReplacesBuffAndOnlyTicksOnLaterOwnerActions()
        {
            var passive = Fixtures.Skill(new Effect(Primitive.AddBuff, Target.Self, 1000, stat: Stat.PAtk, turns: 1));
            var refresh = Fixtures.Skill(new Effect(Primitive.Taunt, Target.Self, turns: 2),
                new Effect(Primitive.AddBuff, Target.Self, 2000, stat: Stat.PAtk, turns: 2));
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("M", 1), Fixtures.Team("P", 2),
                Fixtures.Unit(1, refresh, passive: passive), Fixtures.Unit(2)));
            var actor = engine.State.TeamA.Units[0];
            Assert.AreEqual(110, actor.Get(Stat.PAtk));
            engine.Step();
            engine.Step();
            Assert.AreEqual(120, actor.Get(Stat.PAtk));
            Assert.AreEqual(2, actor.Statuses[Stat.PAtk].Turns);
            var ticks = engine.Step().Where(item => item.Kind == EventKind.StatusTicked).Select(item => ((StatusChange)item.Payload).After.Value);
            CollectionAssert.AreEqual(new[] { Stat.PAtk, Stat.Taunt }, ticks.Select(status => status.Key));
            Assert.AreEqual(1, actor.Statuses[Stat.Taunt].Turns);
        }

        [Test]
        public void LatestMissClearsHitAndConsumesAllThreeDraws()
        {
            var strike = Fixtures.Strike.Effects[0];
            var combo = Fixtures.Skill(strike, strike, new Effect(Primitive.ModifyQi, Target.Enemy, -50, condition: Condition.OnHit));
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("P", 1), Fixtures.Team("P", 2),
                Fixtures.Unit(1, combo), Fixtures.Unit(2)));
            var events = engine.Step();
            CollectionAssert.AreEqual(new[] { true, false }, events.Where(item => item.Kind == EventKind.HitRolled)
                .Select(item => ((HitRoll)item.Payload).Hit));
            Assert.AreEqual(6, engine.DrawCount);
            Assert.AreEqual(75, engine.State.TeamB.Units[0].Qi);
            Assert.AreEqual(SkipReason.ConditionFailed, events.Single(item => item.Kind == EventKind.EffectSkipped).Payload);
        }

        [Test]
        public void MultiHitDoesNotSwitchToSurvivingEnemy()
        {
            var strike = Fixtures.Strike.Effects[0];
            var combo = Fixtures.Skill(strike, strike, new Effect(Primitive.ModifyQi, Target.Self, -50, condition: Condition.OnHit));
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("P", 1), Fixtures.Team("P", 2, 2),
                Fixtures.Unit(1, combo, attack: 1000, speed: 300), Fixtures.Unit(2, hp: 10)));
            var events = engine.Step();
            Assert.AreEqual(3, engine.DrawCount);
            Assert.AreEqual(10, engine.State.TeamB.Units[1].Hp);
            CollectionAssert.AreEqual(new[] { SkipReason.Ineligible, SkipReason.ConditionFailed },
                events.Where(item => item.Kind == EventKind.EffectSkipped).Select(item => item.Payload));
        }

        [Test]
        public void AllyLowUsesRatioAndGroupHealUsesTwoFloors()
        {
            var heal = Fixtures.Skill(new Effect(Primitive.Heal, Target.AllyLow, 9500, stat: Stat.MAtk),
                new Effect(Primitive.Heal, Target.AllyAll, 9500, stat: Stat.MAtk));
            var area = Fixtures.Skill(new Effect(Primitive.Damage, Target.EnemyRow, 10000));
            var input = Fixtures.Match(new TeamSpec("P", new UnitSpec(1, 1), new UnitSpec(2, 2)), Fixtures.Team("H", 3),
                Fixtures.Unit(1, heal, hp: 5000, attack: 101), Fixtures.Unit(2, hp: 2000),
                Fixtures.Unit(3, area, attack: 600, speed: 500));
            var engine = Fixtures.Start(input);
            engine.Step();
            var heals = engine.Step().Where(item => item.Kind == EventKind.HealResolved).ToArray();
            CollectionAssert.AreEqual(new[] { "A2", "A1", "A2" }, heals.Select(item => item.TargetId));
            foreach (var item in heals)
            {
                var change = (Change)item.Payload;
                Assert.AreEqual(104, change.After - change.Before);
            }
        }

        [Test]
        public void BlockCountersAfterActionWithoutSpendingTurn()
        {
            var block = Fixtures.Skill(new Effect(Primitive.AddBuff, Target.Self, 10000, stat: Stat.Block, turns: 2));
            var counter = new PassiveDef(PassiveHook.OnBlock, Fixtures.Skill(new Effect(Primitive.Counter, Target.Enemy, 8500)));
            var unit = new UnitTemplate(1, "guard", Element.水, Role.射击, Fixtures.Unit(1).BaseStats,
                Fixtures.Strike, Fixtures.Rest, block, passives: new[] { counter });
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("P", 1), Fixtures.Team("P", 1), unit));
            var events = engine.Step();
            CollectionAssert.AreEqual(new[] { "normal", "normal", "counter", "counter" }, events
                .Where(e => e.Kind == EventKind.ActionStarted || e.Kind == EventKind.ActionEnded).Select(e => e.SkillKey));
            Assert.AreEqual("A1", events.Last(e => e.Kind == EventKind.DamageResolved).TargetId);
            Assert.AreEqual(85, engine.State.TeamB.Units[0].Qi);
            Assert.AreEqual(2, engine.State.TeamB.Units[0].Statuses[Stat.Block].Turns);
        }

        [Test]
        public void BurnTicksBeforeTurn()
        {
            var burn = Fixtures.Skill(new Effect(Primitive.InflictStatus, Target.Enemy, 800, stat: Stat.Burn, turns: 2));
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("P", 1), Fixtures.Team("P", 2),
                Fixtures.Unit(1, burn), Fixtures.Unit(2)));
            engine.Step();
            var events = engine.Step();
            Assert.AreEqual(new DotDamage(Stat.Burn, 10000, 9200), events.First().Payload);
            Assert.AreEqual(1, engine.State.TeamB.Units[0].Statuses[Stat.Burn].Turns);
        }

        [Test]
        public void StunThenSleepSkipAndExpire()
        {
            var control = Fixtures.Skill(new Effect(Primitive.InflictStatus, Target.Self, 1, stat: Stat.Stun, turns: 1),
                new Effect(Primitive.InflictStatus, Target.Self, 1, stat: Stat.Sleep, turns: 2));
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("P", 1), Fixtures.Team("P", 2),
                Fixtures.Unit(1, passive: control), Fixtures.Unit(2)));
            Assert.AreEqual(Stat.Stun, engine.Step().Single(e => e.Kind == EventKind.ActionSkipped).Payload);
            engine.Step();
            Assert.AreEqual(Stat.Sleep, engine.Step().Single(e => e.Kind == EventKind.ActionSkipped).Payload);
            Assert.IsEmpty(engine.State.TeamA.Units[0].Statuses);
        }

        [Test]
        public void ImmunityBlocksDebuffAndStripButAllowsCleanse()
        {
            var guard = Fixtures.Skill(new Effect(Primitive.InflictStatus, Target.Self, 500, stat: Stat.Poison, turns: 2),
                new Effect(Primitive.InflictStatus, Target.Self, 1, stat: Stat.Immune, turns: 2));
            var attack = Fixtures.Skill(new Effect(Primitive.InflictStatus, Target.Enemy, 1, stat: Stat.Sleep, turns: 1),
                new Effect(Primitive.Dispel, Target.Enemy, 1));
            var cleanse = Fixtures.Skill(new Effect(Primitive.Dispel, Target.AllyAll, -1));
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("P", 1), Fixtures.Team("P", 2),
                Fixtures.Unit(1, attack), Fixtures.Unit(2, cleanse, passive: guard)));
            Assert.AreEqual(2, engine.Step().Count(e => e.Kind == EventKind.StatusBlocked));
            Assert.AreEqual(Stat.Poison, ((Status)engine.Step().Single(e => e.Kind == EventKind.StatusDispelled).Payload).Key);
        }

        [Test]
        public void DragonSurvivesOnlyFirstLethalHit()
        {
            var dragon = CatalogReader.Parse(RosterFile.Read())[1005];
            var twice = Fixtures.Skill(Fixtures.Strike.Effects[0], Fixtures.Strike.Effects[0]);
            var engine = Fixtures.Start(Fixtures.Match(Fixtures.Team("P", 1), Fixtures.Team("P", 1005),
                Fixtures.Unit(1, twice, attack: 50000, speed: 1000, role: Role.射击), dragon));
            var events = engine.Step();
            Assert.AreEqual(engine.State.TeamB.Units[0].MaxHp * 15 / 100, events.Single(e => e.Kind == EventKind.LethalPrevented).Payload);
            Assert.AreEqual(Winner.A, engine.Result.Winner);
        }

        [Test]
        public void FirstEligibleHeroBuffsWholeTeamOnce()
        {
            var catalog = CatalogReader.Parse(RosterFile.Read());
            var engine = new BattleEngine(new BattleInput(Fixtures.Team("P", 1001, 1006, 1007), Fixtures.Team("P", 1010),
                RuleSetFactory.CreateFiveKingsV1(), catalog, 1));
            Assert.AreEqual("A2", engine.Start().Single(e => e.Kind == EventKind.HeroSkillActivated).SourceId);
            Assert.IsTrue(engine.State.TeamA.Units.All(u => u.Qi == 75 && u.Get(Stat.DamageReduce) == 1000));
        }

        [Test]
        public void LifecycleAndRoundLimit()
        {
            var engine = new BattleEngine(Fixtures.Match(Fixtures.Team("P", 1), Fixtures.Team("P", 1), Fixtures.Unit(1)));
            Assert.Throws<InvalidOperationException>(() => engine.Step());
            Assert.AreEqual(1, engine.Start().Count);
            Assert.Throws<InvalidOperationException>(() => engine.Start());
            while (!engine.Finished) Assert.AreEqual(1, engine.Step().Count(item => item.Kind == EventKind.ActionStarted));
            Assert.AreEqual(Winner.Draw, engine.Result.Winner);
            Assert.AreEqual(EndReason.RoundLimit, engine.Result.Reason);
            Assert.AreEqual(50, engine.Result.Events.Count(item => item.Kind == EventKind.RoundEnded));
            Assert.AreEqual(1, engine.Result.Events.Count(item => item.Kind == EventKind.BattleEnded));
            Assert.AreEqual(100, engine.State.Action);
            Assert.Throws<InvalidOperationException>(() => engine.Step());
        }
    }
}
