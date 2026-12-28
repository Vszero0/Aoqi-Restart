using System;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class PotentialBattleV1Tests
    {
        CultivationV1Catalog data;
        BattleRuleSetV1 rules;

        [OneTimeSetUp]
        public void Load()
        {
            data = CultivationV1Catalog.Load("Assets/_Project/Configs/cultivation-v1");
            rules = RuleSetFactory.CreateCultivationV1(data);
        }

        static EntryV1 Unit(int id = 0) => new()
        {
            InstanceId="u", Cell=4, Job=1, Element=Element.普, PotentialId=id, PotentialLevel=id == 0 ? 0 : 10,
            Panel=new[] { 6000,1000,6000,1000,6000,1000,30000,100 }, Hp=30000, Qi=100,
            Normal=new SkillV1 { Id="n" }, Super=new SkillV1 { Id="s" },
            Rates=new RateBonuses(500,0,0,500,0,0), Initial=Array.Empty<BuffV1>()
        };

        static TeamV1 Team(params EntryV1[] units) => new() { Formation="C", Members=units };
        ResultV1 Run(EntryV1 a, EntryV1 b, uint seed=1) => rules.RunWithPotentials(Team(a),Team(b),seed);
        static BuffV1 Buff(StatusV1 k) => new() { Kind=k, Id=900+(int)k, Turns=3, Value=1 };

        static uint Success(int draw)
        {
            for (uint seed=1;;seed++)
            {
                var rng = new BattleRng(seed);
                for (int i=1;i<draw;i++) rng.NextInt();
                if (rng.NextInt()<200) return seed;
            }
        }

        [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)] [TestCase(5)] [TestCase(6)]
        [TestCase(7)] [TestCase(8)] [TestCase(9)] [TestCase(10)] [TestCase(11)] [TestCase(12)]
        [TestCase(13)] [TestCase(14)] [TestCase(15)] [TestCase(16)] [TestCase(17)] [TestCase(18)]
        [TestCase(19)] [TestCase(20)] [TestCase(21)] [TestCase(22)] [TestCase(23)] [TestCase(24)]
        [TestCase(25)] [TestCase(26)] [TestCase(27)] [TestCase(28)] [TestCase(29)] [TestCase(30)]
        [TestCase(31)] [TestCase(32)] [TestCase(33)] [TestCase(34)] [TestCase(35)] [TestCase(36)]
        public void FrozenCurveAndReplay(int id)
        {
            var a=Unit();
            var b=Unit();
            var owner=id is 2 or 8 or 9 or 12 or 22 or 27 or 29 or 34 or 35 ? b : a;
            owner.PotentialId=id;
            if (id is 3 or 14) a.Hp=10000;
            if (id==5) a.Qi=50;
            if (id==9) b.Hp=1;
            if (id==10) b.Initial=new[] { Buff(StatusV1.Counter),Buff(StatusV1.Regen),Buff(StatusV1.Dot) };
            if (id is 8 or 13 or 26) a.Normal=new SkillV1 { Id="wait", Target=Target.Self, PowerBp=0 };
            uint seed=Success(id==5 ? 1 : 4);
            var rows=data.Potentials["items"].Single(x => (int)x["id"]==id)["levels"];
            foreach (var row in rows)
            {
                owner.PotentialLevel=(int)row["level"];
                int bp=(int)(row["chanceBp"] ?? row["effectBp"]);
                int buff=(int)row["baseBuffId"];
                var result=Run(a,b,seed);
                var events=result.Events.Where(x => x.Action==(id==5 ? 0 : 1)).ToArray();
                var effects=events.Where(x => x.PotentialId==id).ToArray();
                Assert.IsTrue(effects.Length>0 && effects.All(x => x.BuffId==buff),row.ToString());
                if (row["chanceBp"]!=null && bp<10000)
                    Assert.AreEqual(bp,effects.Single(x => x.Kind==EventV1.PotentialRoll && x.Hit).HitBp);
                else Assert.IsFalse(effects.Any(x => x.Kind==EventV1.PotentialRoll));
                var effect=effects.Last();
                long Damage() => events.Single(x => x.Kind==EventV1.Segment).Amount;
                switch (id)
                {
                    case 1: case 15: case 17: Assert.AreEqual((EventV1.Extra,3000L*bp/10000),(effect.Kind,effect.Amount)); break;
                    case 2: Assert.AreEqual(3*bp,effect.Amount); break;
                    case 3: Assert.AreEqual(a.Panel[6],effect.After.Hp); break;
                    case 4: case 5: Assert.AreEqual(100,effect.After.Qi); break;
                    case 6: case 11: Assert.AreEqual(id==6?40:0,effect.After.Qi); break;
                    case 9: Assert.AreEqual((EventV1.Revive,30000,0),(effect.Kind,effect.After.Hp,effect.After.Qi)); break;
                    case 10:
                        Assert.AreEqual(2,events.Count(x => x.Kind==EventV1.Status && x.Reason=="dispel"));
                        Assert.IsTrue(result.Events.Any(x => x.Kind==EventV1.Dot));
                        break;
                    case 14: Assert.AreEqual(3000*bp/10000,effect.Delta.Hp); break;
                    case 16: case 19:
                        var dots=result.Events.Where(x => x.Kind==EventV1.Dot && x.AppliedSeq==effect.Seq).ToArray();
                        CollectionAssert.AreEqual(new[] {1,2},dots.Select(x => x.Round));
                        Assert.IsTrue(dots.All(x => x.Amount==3*bp && x.Delta.Qi==0));
                        Assert.IsFalse(result.Events.Any(x => x.Kind==EventV1.Qi && dots.Any(y => y.Seq==x.Parent)));
                        break;
                    case 18: case 24: case 31: case 32: case 36:
                        var skip=result.Events.Single(x => x.Kind==EventV1.Skip && x.Action==2);
                        Assert.AreEqual((id,100,0),(skip.PotentialId,skip.After.Qi,skip.Delta.Qi));
                        Assert.IsTrue(result.Events.Any(x => x.Parent==skip.Seq && x.Reason=="consumed"));
                        break;
                    case 22: Assert.AreEqual(3000*(10000-bp)/10000,Damage()); break;
                    case 23: Assert.AreEqual(3000*(10000+bp)/10000,Damage()); break;
                    case 29: case 30: Assert.AreEqual(id==29?1800:4200,Damage()); break;
                    case 33: Assert.AreEqual((6000-1000*(10000-bp)/10000)*6/10,Damage()); break;
                    case 34:
                        Assert.IsNotNull(effect.ImmunitySource);
                        Assert.IsFalse(events.Any(x => x.Kind==EventV1.Segment || x.Target=="B/u" && x.Kind==EventV1.Qi));
                        break;
                    case 35: Assert.AreEqual((6000*(10000-bp)/10000-1000)*6/10,Damage()); break;
                    default:
                        if (id==12) Assert.AreEqual(3000*(10000-bp)/10000,Damage());
                        var applied=effects.Where(x => x.Kind==EventV1.Status && x.Reason=="apply").ToArray();
                        Assert.AreEqual(id==13?2:1,applied.Length);
                        foreach (var status in applied)
                        {
                            var expected=id switch {
                                7 or 8 => StatusV1.StatsDown, 13 when status.Target=="B/u" => StatusV1.StatsDown,
                                20 or 21 => StatusV1.Blind, 25 => StatusV1.Vulnerability,
                                28 => StatusV1.DodgeDown, _ => StatusV1.StatsUp };
                            Assert.AreEqual((expected,bp,1,1),(status.Status.Value,status.Value,status.Stacks,status.Turns));
                            Assert.AreEqual(status.Target=="A/u"?3:2,result.Events.Single(x =>
                                x.Kind==EventV1.Status && x.AppliedSeq==status.Seq && x.Reason=="expired").Action);
                        }
                        break;
                }
                if (owner.PotentialLevel!=10) continue;
                var replay=Run(a,b,seed);
                CollectionAssert.AreEqual(result.Events,replay.Events);
                Assert.AreEqual(result.Outcome,replay.Outcome);
                Assert.AreEqual(result.Fingerprint,replay.Fingerprint);
                static object State(FighterV1 u) => (u.Id,new ValuesV1(u),u.Speed,
                    string.Join(",",u.Statuses.Select(x => (x.Sequence,x.Buff.Id,x.Buff.Value,x.Buff.Turns))));
                CollectionAssert.AreEqual(result.Units.Select(State),replay.Units.Select(State));
            }
            owner.PotentialLevel=0;
            var inactive=Run(a,b,seed);
            Assert.IsFalse(inactive.Events.Any(x => x.PotentialId!=0));
            owner.PotentialSuspended=true;
            owner.PotentialLevel=10;
            CollectionAssert.AreEqual(inactive.Events.Skip(1),Run(a,b,seed).Events.Skip(1));
        }

        [Test]
        public void TriggerGates()
        {
            foreach (int id in Enumerable.Range(1,36))
            {
                var a=Unit(id);
                var b=Unit(id);
                b.Rates=new RateBonuses(0,10000,0,500,0,0);
                var miss=Run(a,b,Success(4)).Events.Where(x => x.Action==1).ToArray();
                Assert.IsFalse(miss.Single(x => x.Kind==EventV1.Roll).Hit);
                if (id is 3 or 4)
                    Assert.AreEqual(1,miss.Count(x => x.Kind==EventV1.PotentialRoll && x.Reason=="CastEnd"));
                else Assert.IsFalse(miss.Any(x => x.PotentialId!=0),id.ToString());

                if (id is 3 or 4 or 14 or 16 or 18 or 19 or 21 or 24 or 31 or 32 or 36 or 22 or 23)
                {
                    a.Qi=0;
                    b=Unit(id);
                    a.Hp=b.Hp=20000;
                    Assert.IsFalse(Run(a,b,Success(4)).Events.Any(x => x.Action==1 && x.PotentialId!=0));
                }
            }
        }

        [Test]
        public void ImmunitySuppressesSkillAndAttackChains()
        {
            var a=Unit(30);
            var b=Unit(34);
            a.Super.ExtraDamage=200;
            a.Super.Apply=new[] { Buff(StatusV1.Dot) };
            b.Initial=new[] { Buff(StatusV1.Counter) };
            var events=Run(a,b,Success(4)).Events.Where(x => x.Action==1).ToArray();
            CollectionAssert.AreEqual(new[] {34},events.Where(x => x.Kind==EventV1.PotentialRoll).Select(x => x.PotentialId));
            Assert.IsFalse(events.Any(x => x.Kind is EventV1.Extra or EventV1.Counter or EventV1.Dot or EventV1.Segment));
        }

        [Test]
        public void DispelKeepsAuraAndNegativeEffects()
        {
            var b=Unit();
            var aura=Buff(StatusV1.DamageUp);
            aura.Dispellable=false;
            b.Initial=new[] {aura,Buff(StatusV1.Blind),Buff(StatusV1.StatsUp),Buff(StatusV1.Reduction)};
            var events=Run(Unit(10),b,Success(4)).Events;
            CollectionAssert.AreEquivalent(new[] {StatusV1.StatsUp,StatusV1.Reduction},events.Where(x =>
                x.Action==1 && x.Kind==EventV1.Status && x.Reason=="dispel").Select(x => x.Status.Value));
        }

        [Test]
        public void RefreshKeepsStrongerAndEndsOnNextAction()
        {
            var a=Unit(7);
            var b=Unit();
            b.Initial=new[] { new BuffV1 { Kind=StatusV1.StatsDown, Id=100084, PotentialId=7, Value=2000 } };
            a.PotentialLevel=1;
            var events=Run(a,b).Events;
            Assert.AreEqual(1,events.Count(x => x.Action==1 && x.Reason=="refresh"));
            Assert.AreEqual(80,events.Last(x => x.Action==1 && x.Kind==EventV1.Speed).Amount);
            Assert.AreEqual(2280,events.Single(x => x.Action==2 && x.Kind==EventV1.Segment).Amount);
            Assert.AreEqual(100,events.Single(x => x.Action==2 && x.Kind==EventV1.Speed).Amount);
        }

        [Test]
        public void SleepWakesAndControlDoesNotStack()
        {
            var a=Unit(31);
            var b=Unit();
            b.Initial=new[] { Buff(StatusV1.Stun) };
            var events=Run(a,b).Events;
            Assert.AreEqual(1,events.Count(x => x.Action==1 && x.Reason=="refresh"));
            Assert.AreEqual(EventV1.Action,events.First(x => x.Action==4).Kind);
            b.Initial=new[] { Buff(StatusV1.Sleep) };
            events=Run(Unit(),b).Events;
            Assert.IsTrue(events.Any(x => x.Action==1 && x.Reason=="wake"));
            Assert.IsTrue(events.Any(x => x.Action==2 && x.Kind==EventV1.Action));
        }

        [TestCase(629,4585,917,5502)]
        [TestCase(567,4999,999,5998)]
        public void ChapterEleven(int target,int main,int extra,int total)
        {
            var a=BattleBalanceSimulationV1.Lineup(data,rules,10);
            var b=a.Copy();
            a.Members=new[] { a.Members.Single(x => x.PetId==3) };
            b.Members=new[] { b.Members.Single(x => x.PetId==target) };
            var events=rules.RunWithPotentials(a,b,1).Events.Where(x => x.Action==1).ToArray();
            var hit=events.Single(x => x.Kind==EventV1.Segment);
            var fire=events.Single(x => x.Kind==EventV1.Extra);
            Assert.AreEqual((main,extra,total),(-hit.Delta.Hp,-fire.Delta.Hp,hit.Before.Hp-fire.After.Hp));
        }

        [Test]
        public void LethalOrderAndCleanse()
        {
            var a=Unit();
            a.Super.PowerBp=500000;
            a.Super.Weights=new[] {2500,2500,2500,2500};
            var b=Unit(9);
            b.Initial=new[] { Buff(StatusV1.DeathGuard),Buff(StatusV1.Revive),Buff(StatusV1.Dot) };
            var events=Run(a,b,Success(4)).Events;
            CollectionAssert.AreEqual(new[] {"skill","potential","skill",null},events.Where(x =>
                x.Kind is EventV1.Revive or EventV1.Intercept or EventV1.Death).Select(x => x.Reason));
            Assert.AreEqual(1,events.Count(x => x.Kind==EventV1.PotentialRoll));
            Assert.IsTrue(events.Any(x => x.Status==StatusV1.Dot && x.Reason=="revive"));
        }

        [Test]
        public void HealingCapAndSecondaryDamage()
        {
            var b=Unit(2);
            b.Shield=3000;
            b.Initial=new[] { Buff(StatusV1.Counter) };
            var events=Run(Unit(15),b).Events;
            Assert.AreEqual(3,events.Count(x => x.Kind==EventV1.Heal));
            Assert.IsFalse(events.Any(x => x.Action==1 && x.Kind is EventV1.Heal or EventV1.Extra));
            Assert.AreEqual(1,events.Count(x => x.Action==3 && x.Kind==EventV1.Heal));
        }

        [Test]
        public void ConfusionAndMultiTarget()
        {
            var a=Unit(32);
            a.Cell=7;
            a.Panel[7]=300;
            a.Super.Target=Target.EnemyRow;
            var b=Unit();
            b.Cell=7;
            var ally=Unit();
            ally.Cell=8;
            ally.InstanceId="ally";
            var events=rules.RunWithPotentials(Team(a),Team(b,ally),Success(4)).Events;
            Assert.AreEqual(1,events.Count(x => x.Action==1 && x.Kind==EventV1.PotentialRoll));
            Assert.AreEqual("B/ally",events.Single(x => x.Action==2 && x.Kind==EventV1.Roll).Target);
            Assert.AreEqual("n",events.Single(x => x.Reason=="confusion" && x.Action==2).Skill);
            Assert.IsFalse(events.Any(x => x.Action==2 && x.Delta.Qi<0));
        }
    }
}
