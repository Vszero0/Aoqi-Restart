using System;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;
using static Aoqi.Data.BattleSaveBridge;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class BattleV1Tests
    {
        CultivationV1Catalog data;
        BattleRuleSetV1 rules;

        [OneTimeSetUp]
        public void Load()
        {
            data = CultivationV1Catalog.Load("Assets/_Project/Configs/cultivation-v1");
            rules = RuleSetFactory.CreateCultivationV1(data);
        }

        DeploymentV1 Pet(int id = 3, int cell = 4, int level = 100)
        {
            var saved = new OwnedPetInstance { InstanceId = "p" + id, UnitId = id, Level = level,
                TalentValues = Enumerable.Repeat(level == 100 ? 62 : 31,8).ToArray(),
                BoundPotentialId = data.Pets[id].RecPotential, PotentialLevel = level/10 };
            var stars = new[] { 29,32,51 }.Select(x => new StarGodInstance { ConfigId=x, Level=6 }).ToArray();
            return new DeploymentV1 { Cell=cell, Pet=PetStatCalculatorV1.Compute(data,saved,level == 100 ? stars : null) };
        }

        TeamV1 Team(params DeploymentV1[] pets) => BuildTeamV1(rules,"C",pets);
        static BuffV1 Buff(StatusV1 kind, int value = 1, int turns = 1) =>
            new() { Kind=kind, Id=10+(int)kind, Value=value, Turns=turns };
        static BattleEventV1 First(ResultV1 result, EventV1 kind) => result.Events.First(x => x.Kind == kind);

        [Test]
        public void Matrix()
        {
            const string keys = "普 草 水 火 风 电 土 暗 龙 冰 光 飞行 机械 武 美食 超能 幻化 恶魔 萌 战神";
            string[] names = keys.Split(' ');
            var table = data.ElementMatrix["attackByDefenseBp"];
            int strong=0, neutral=0, weak=0;
            for (int i=0;i<20;i++)
                for (int j=0;j<20;j++)
                {
                    int bp = rules.ElementBp(names[i],names[j]);
                    Assert.AreEqual((int)table[i][j],bp);
                    if (bp == 13000) strong++;
                    if (bp == 10000) neutral++;
                    if (bp == 7000) weak++;
                }
            Assert.AreEqual((32,331,37),(strong,neutral,weak));
            Assert.Throws<ArgumentException>(() => rules.ElementBp("神","火"));
            Assert.Throws<ArgumentException>(() => rules.ElementBp("火","99"));
            StringAssert.Contains(data.DataFingerprint,rules.Rules.Snapshot);
        }

        [TestCase("G","42586",Stat.Block,2000)]
        [TestCase("P","12569",Stat.PAtk,2000)]
        [TestCase("D","17286",Stat.PDef,2000)]
        [TestCase("S","14756",Stat.SAtk,1000)]
        [TestCase("C","47283",Stat.Crit,2000)]
        [TestCase("E","42839",Stat.Dodge,1500)]
        [TestCase("H","17539",Stat.Hit,2000)]
        [TestCase("M","12589",Stat.MAtk,2000)]
        [TestCase("W","72539",Stat.Dodge,1000)]
        [TestCase("Q","72836",Stat.Speed,500)]
        public void Layout(string key,string cells,Stat stat,int bp)
        {
            var f = rules.Rules.Formations[key];
            Assert.AreEqual(cells,string.Concat(f.Cells));
            Assert.AreEqual(bp,f.Modifier(stat));
            for (int cell=1;cell<=9;cell++)
            {
                var row = Pet(3,cell);
                TeamV1 Build() => BuildTeamV1(rules,key,new[] { row });
                if (!f.Cells.Contains(cell)) { Assert.Throws<ArgumentException>(() => Build()); continue; }
                var u = Build().Members.Single();
                var stats = new[] { Stat.PAtk,Stat.PDef,Stat.MAtk,Stat.MDef,Stat.SAtk,Stat.SDef,Stat.Hp,Stat.Speed };
                for (int i=0;i<8;i++)
                    Assert.AreEqual(row.Pet.Final[i]*(10000+(key=="Q" ? 500 : stat==stats[i] ? bp : 0))/10000,u.Panel[i]);
                Assert.AreEqual(400+(key=="C"?2000:key=="W"?1000:0),u.Rates.CritBP);
                Assert.AreEqual(400+(key=="E"?1500:key=="W"?1000:0),u.Rates.DodgeBP);
                Assert.AreEqual(key=="G"?2000:0,u.Rates.BlockBP);
                Assert.AreEqual(key=="H"?2000:0,u.Rates.HitBP);
            }
        }

        [Test]
        public void HiddenRatesAndOverrides()
        {
            var row = Pet(629);
            var template = data.Pets[629];
            int job = template.Job;
            try
            {
                var original = Team(row).Members[0];
                template.Job = 1;
                Assert.AreEqual(800,original.Rates.BlockBP);
                Assert.AreEqual(original.Rates,Team(row).Members[0].Rates);
                row.OverrideQi = 3;
                Assert.Throws<ArgumentException>(() => Team(row));
                row.Encounter = EncounterV1.Boss;
                row.HpScaleBp = 20000;
                Assert.AreEqual(3,Team(row).Members[0].Qi);
                Assert.AreEqual(27068,Team(row).Members[0].Hp);
                Assert.AreEqual(13534,row.Pet.Final[6]);
            }
            finally { template.Job = job; }
            Assert.Throws<ArgumentException>(() => Team(Pet(),Pet(629)));
            Assert.Throws<ArgumentException>(() => Team(Pet(),Pet(3,7)));
        }

        [TestCase(50,7828,8610,26560)]
        [TestCase(100,21964,24160,57352)]
        public void ChapterEleven(int level,int basePower,int power,int hp)
        {
            var rows = new[] { Pet(3,4,level),Pet(567,7,level),Pet(629,2,level),Pet(1149,8,level) };
            var team = Team(rows);
            Assert.AreEqual(10,team.FormationLevel);
            Assert.AreEqual(basePower,team.BasePower);
            Assert.AreEqual(power,team.Power);
            Assert.AreEqual(power - basePower,team.FormationPowerBonus);
            Assert.AreEqual(hp,team.Members.Sum(x => x.Hp));
            Assert.AreEqual(hp-12000,rows.Sum(x => x.Pet.Final[6]));
            Assert.IsTrue(team.Members.All(x => x.HeroIncrement == (level==100 ? 375 : 187)));
            if (level != 100) return;
            var enemy = Team(Pet(629,4),Pet(1149,8));
            var r = rules.Run(team,enemy,1);
            var roll = First(r,EventV1.Roll);
            Assert.IsTrue(roll.Hit && !roll.Critical && !roll.Blocked);
            Assert.AreEqual("B/p629",roll.Target);
            Assert.AreEqual(-4585,First(r,EventV1.Segment).Delta.Hp);
        }

        [Test]
        public void LeaderAndBeneficiaries()
        {
            var rows = new[] { Pet(),Pet(629,2),Pet(1149,8) };
            Assert.Throws<ArgumentException>(() => BuildTeamV1(rules,"C",rows,"p3"));
            var need = new HeroRequirementV1 { Filter = new HeroSkillV1.Rule { Condition="RaceIdEffected", CP="567" } };
            Assert.AreEqual(0,BuildTeamV1(rules,"C",rows,"p1149",need).HeroId);
            var captain = data.Pets[1149];
            try
            {
                captain.HeroSkillId = 301183;
                var team = Team(rows);
                var dragon = team.Members.Single(x => x.PetId == 3);
                Assert.AreEqual(5988*13/10,dragon.Panel[0]);
                Assert.AreEqual(4616*126/1000,dragon.HeroIncrement);
                Assert.AreEqual(0,team.Members.Single(x => x.PetId == 629).HeroIncrement);
                captain.HeroSkillId = 301524;
                rows[1].Tags = new[] { "五圣灵" };
                var mixed = Team(rows);
                Assert.AreEqual(12344,mixed.Members.Single(x => x.PetId == 3).Hp);
                Assert.AreEqual(1500,mixed.Members.Single(x => x.PetId == 629).DamageBp);
                captain.HeroSkillId = 301536;
                Assert.AreEqual(5988*135/100,Team(rows).Members.Single(x => x.PetId == 3).Panel[0]);
            }
            finally { captain.HeroSkillId = 301149; }
            var mid = Pet(3,4,50).Pet;
            Assert.AreEqual(205,PetStatCalculatorV1.HeroIncrement(mid,
                new[] { new HeroSkillV1.Rule { Z1=375,Z2=.0105m } },roundOnce:true));
        }

        [Test]
        public void Deterministic()
        {
            var a = Team(Pet(),Pet(567,7));
            var b = Team(Pet(629),Pet(1149,8));
            var r = rules.Run(a,b,0);
            var replay = rules.Run(a,b,0);
            CollectionAssert.AreEqual(r.Events,replay.Events);
            CollectionAssert.AreEqual(r.Units.Select(x => new ValuesV1(x)),replay.Units.Select(x => new ValuesV1(x)));
            Assert.AreEqual(r.Outcome,replay.Outcome);
            Assert.AreEqual(r.Events.Count(x => x.Kind==EventV1.Roll)*3,r.Outcome.DrawCount);
            Assert.AreEqual(First(r,EventV1.Roll).HitRoll,new BattleRng(0x6D2B79F5).NextInt());
            Assert.IsTrue(r.Events.Select((x,i) => x.Seq==i+1 && (i==0 || x.Parent>0 && x.Parent<x.Seq)).All(x => x));
            a.Members[0].Super.PowerBp++;
            Assert.AreNotEqual(r.Fingerprint,rules.Run(a,b,0).Fingerprint);
        }

        [Test]
        public void MissAndImmunity()
        {
            var b = Pet(629);
            b.Pet.HiddenBp["dodge"]=10000;
            var r = rules.Run(Team(Pet()),Team(b),1);
            Assert.IsFalse(First(r,EventV1.Roll).Hit);
            Assert.AreEqual(3,First(r,EventV1.EndAction).DrawCount);
            b.Pet.HiddenBp["dodge"]=0;
            b.Initial=new[] { Buff(StatusV1.Immunity) };
            r = rules.Run(Team(Pet()),Team(b),1);
            Assert.IsNotNull(First(r,EventV1.Roll).ImmunitySource);
            Assert.IsFalse(r.Events.Any(x => x.Action==1 && x.Kind==EventV1.Segment));
        }

        [Test]
        public void SplitBlockShieldAndCounter()
        {
            var a = Pet();
            var b = Pet(629);
            a.Pet.HiddenBp["crit"]=10000;
            b.Pet.HiddenBp["block"]=10000;
            b.Pet.InitialVigour=0;
            a.Super.Weights=new[] { 3000,3000,4000 };
            b.Shield=1100;
            a.Initial=b.Initial=new[] { Buff(StatusV1.Counter,100) };
            var r = rules.Run(Team(a),Team(b),1);
            var roll = First(r,EventV1.Roll);
            Assert.IsTrue(roll.Blocked && roll.Critical);
            var ev = r.Events.Where(x => x.Action==1).ToArray();
            var parts = ev.Where(x => x.Kind==EventV1.Segment).ToArray();
            CollectionAssert.AreEqual(new long[] {1031,1031,1376},parts.Select(x => x.Amount));
            Assert.AreEqual(0,parts[0].Delta.Hp);
            Assert.AreEqual(-69,parts[1].Delta.Shield);
            Assert.AreEqual(-962,parts[1].Delta.Hp);
            Assert.AreEqual(1,ev.Count(x => x.Kind==EventV1.Counter));
            Assert.AreEqual(35,ev.Last(x => x.Kind==EventV1.Qi).After.Qi);
            Assert.AreEqual(3,ev.Last().DrawCount);
            b.Shield=9999;
            Assert.AreEqual(35,rules.Run(Team(a),Team(b),1).Events.First(x => x.Reason=="block").Delta.Qi);
        }

        [Test]
        public void ControlAndLimit()
        {
            var a=Pet();
            a.Initial=new[] { Buff(StatusV1.Stun,1,50) };
            var r=rules.Run(Team(a),Team(a),1);
            Assert.AreEqual(Side.A,r.First);
            Assert.AreEqual(100,r.Events.Count(x => x.Kind==EventV1.Skip));
            Assert.AreEqual(100,First(r,EventV1.Skip).After.Qi);
            Assert.AreEqual(EndReason.RoundLimit,r.Outcome.Reason);
            Assert.AreEqual(Winner.Draw,r.Outcome.Winner);
            Assert.AreEqual(0,r.Outcome.DrawCount);
        }

        [Test]
        public void SimultaneousDots()
        {
            var row=Pet();
            row.Initial=new[] { Buff(StatusV1.Stun),Buff(StatusV1.Dot,20000),Buff(StatusV1.Regen,10000) };
            var r=rules.Run(Team(row),Team(row),1);
            Assert.AreEqual(Winner.Draw,r.Outcome.Winner);
            Assert.AreEqual(EndReason.Elimination,r.Outcome.Reason);
            Assert.AreEqual(2,r.Events.Count(x => x.Kind==EventV1.Death));
        }

        [Test]
        public void ReplayChangesAndAlternation()
        {
            var a = Pet();
            a.Initial = new[] { Buff(StatusV1.Counter,10,2), Buff(StatusV1.Regen,500,3) };
            var b = Pet(629);
            b.Shield=5000;
            var r = rules.Run(Team(a,Pet(567,7)),Team(b,Pet(1149,8)),1);
            Assert.AreEqual(Side.B,r.First);
            CollectionAssert.AreEqual(new[] {"B/p629","A/p3","B/p1149","A/p567"},
                r.Events.Where(x => x.Kind == EventV1.Action).Take(4).Select(x => x.Source));
            foreach (var unit in r.Units)
            {
                ValuesV1 values = default;
                var active = new System.Collections.Generic.Dictionary<int,int>();
                foreach (var e in r.Events.Where(x => x.Target == unit.Id && !x.IsSummary))
                {
                    Assert.AreEqual(values,e.Before,e.Seq.ToString());
                    values = e.After;
                    if (e.Kind != EventV1.Status) continue;
                    if (e.Reason is "apply" or "tick") active[e.AppliedSeq] = e.Turns;
                    else Assert.IsTrue(active.Remove(e.AppliedSeq));
                }
                Assert.AreEqual(new ValuesV1(unit),values);
                Assert.AreEqual(unit.Statuses.Count,active.Count);
                foreach (var item in unit.Statuses) Assert.AreEqual(item.Buff.Turns,active[item.Sequence]);
            }
        }

        [Test]
        public void HealingAndSupportHaveNoRolls()
        {
            var a = Pet();
            a.Hp = 1;
            a.Super = new SkillV1 { Id="heal",Target=Target.Self,PowerBp=5000,Channel=Channel.Magic };
            a.Normal = new SkillV1 { Id="ward",Target=Target.Self,PowerBp=0,Shield=100 };
            var r=rules.Run(Team(a),Team(a),1);
            Assert.AreEqual(0,r.Outcome.DrawCount);
            Assert.AreEqual(1465,First(r,EventV1.Heal).Delta.Hp);
            Assert.AreEqual(100,First(r,EventV1.Shield).Delta.Shield);
            Assert.AreEqual(50,r.Events.First(x => x.Kind==EventV1.Qi && x.Reason=="normal").Delta.Qi);
        }

        [Test]
        public void LateControlConsumesNextAction()
        {
            var b=Pet(629);
            b.Pet.HiddenBp["hit"]=1000; // Seed 1 rolls 9695 on B's first strike.
            b.Super.Apply=new[] { Buff(StatusV1.Stun) };
            var r=rules.Run(Team(Pet()),Team(b),1);
            Assert.AreEqual(3,First(r,EventV1.Skip).Action);
        }

        [Test]
        public void AdditionalDamageHasNoReactionChain()
        {
            var a=Pet();
            var b=Pet(629);
            a.Super.ExtraDamage=123;
            b.Initial=new[] { Buff(StatusV1.Counter,100) };
            b.Pet.InitialVigour=0;
            var events=rules.Run(Team(a),Team(b),1).Events.Where(x => x.Action==1).ToArray();
            CollectionAssert.AreEqual(new[] { EventV1.Segment,EventV1.Extra,EventV1.Qi,EventV1.Counter },
                events.SkipWhile(x => x.Kind != EventV1.Segment).Take(4).Select(x => x.Kind));
            Assert.AreEqual(-123,events.Single(x => x.Kind==EventV1.Extra).Delta.Hp);
            Assert.AreEqual(25,events.Single(x => x.Kind==EventV1.Qi && x.Target=="B/p629").Delta.Qi);
            Assert.AreEqual(3,events.Last().DrawCount);
        }

        [Test]
        public void RowTargetsHaveIndependentRolls()
        {
            var row=Pet(3,7);
            row.Super.Target=Target.EnemyRow;
            var r=rules.Run(Team(row),Team(Pet(629,7),Pet(1149,8)),1);
            // The faster opposing team acts first. Its second member must still be alive when A acts.
            var hits=r.Events.Where(x => x.Action==2 && x.Kind==EventV1.Roll).ToArray();
            CollectionAssert.AreEqual(new[] {7,8},hits.Select(x => x.TargetCell));
            CollectionAssert.AreEqual(new long[] {6,9},hits.Select(x => x.DrawCount));
        }

        sealed class Probe : IPotentialV1
        {
            public string Version => "probe1";
            public void Resolve(PhaseV1 phase,PotentialContextV1 ctx)
            {
                if (phase != PhaseV1.Entry || ctx.Actor.Side != Side.B) return;
                ctx.SetEntrySpeed(ctx.Actor,1000);
                ctx.ChangeQi(ctx.Actor,-100,5);
                ctx.Chance(5,0);
                ctx.Chance(5,10000);
                ctx.Chance(5,5000);
            }
        }

        [Test]
        public void HookDrawAndInitiative()
        {
            var r=rules.Run(Team(Pet()),Team(Pet(629)),0,new Probe());
            Assert.AreEqual(Side.B,r.First);
            Assert.AreEqual(1,First(r,EventV1.PotentialRoll).DrawCount);
            Assert.AreEqual(4,First(r,EventV1.Roll).DrawCount);
            Assert.AreEqual("normal",First(r,EventV1.Action).Reason);
        }

        sealed class Guard : IPotentialV1
        {
            public string Version => "test";
            public int Calls;
            public void Resolve(PhaseV1 phase, PotentialContextV1 ctx)
            {
                if (phase == PhaseV1.Lethal && ctx.Target.Side==Side.B && Calls++==0 && ctx.Chance(9,10000))
                    ctx.RestoreHp=1;
            }
        }

        [Test]
        public void LethalPriority()
        {
            var a=Pet();
            a.Super.Weights=new[] {2500,2500,2500,2500};
            var b=Pet(629);
            b.Hp=1;
            b.Initial=new[] { Buff(StatusV1.DeathGuard),Buff(StatusV1.Revive) };
            var r=rules.Run(Team(a),Team(b),1,new Guard());
            CollectionAssert.AreEqual(new[] {"skill","potential","skill",null},r.Events
                .Where(x => x.Kind is EventV1.Intercept or EventV1.Revive or EventV1.Death).Select(x => x.Reason));
            Assert.AreEqual(3,r.Outcome.DrawCount);
        }
    }
}
