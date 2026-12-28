using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using Aoqi.Data;
using NUnit.Framework;
using static Aoqi.Data.CultivationEconomyV1;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class CultivationEconomySimulationV1
    {
        const string Root = "Assets/_Project/Configs/";
        const int Budget = 100000000;
        readonly CultivationV1Catalog data = CultivationV1Catalog.Load(Root+"cultivation-v1");
        readonly PetProgressionConfig levels = PetProgressionService.ParseConfig(File.ReadAllText(Root+"pet-progression.json"));
        readonly CultivationConfigs items = CultivationConfigs.Parse(File.ReadAllText(Root+"stargod-classic.json"),
            File.ReadAllText(Root+"cultivation-items.json"));
        readonly List<long> rerolls = new(), alternative = new();
        readonly List<long[]>[] rows = {new(),new(),new(),new()};
        static void Check(bool success)
        {
            if (!success) throw new InvalidOperationException("Rejected simulation command");
        }

        void Run(int seed)
        {
            var save = new PlayerSaveProfile { Schema = 2, NextPetSeq = seed, Gold = Budget,
                SharedExpPool = Budget, CultivationRandomCursor = seed * 1000003L };
            save.AddItem(Fruit,Budget);
            save.AddItem(StableFruit,Budget);
            var svc = new PetCultivationServiceV1(save,data,levels,items);
            var p = svc.AcquirePet(1,PetSourceV1.Wild);
            long talent = 0, polish = 0, hunt = 0, draws = 0, exchange = 0, attempts = 0;
            var early = new List<StarGodInstance>();
            var gold = new List<StarGodInstance>();
            var food = new Queue<StarGodInstance>();
            var goldIds = data.Stars.Values.Where(x => x.Quality == "A").Select(x => x.Id).OrderBy(x => x).ToArray();
            void Allocate(StarGodInstance s, bool first)
            {
                string q = data.Stars.TryGetValue(s.ConfigId,out var def) ? def.Quality : "E";
                var team = q == "A" ? gold : early;
                if ((q == "A" || first && q != "E") && team.Count < 3 && team.All(x => x.ConfigId != s.ConfigId))
                    team.Add(s);
                else food.Enqueue(s);
            }
            void Stars(int rank)
            {
                bool first = rank == 3;
                var team = first ? early : gold;
                while (team.Count < 3 || team.Any(x => x.Level < rank))
                {
                    if (team.Count == 3 && food.Count > 0)
                    {
                        Check(svc.Devour(team.First(x => x.Level < rank),food.Dequeue()));
                        continue;
                    }
                    if (save.StarFragments >= Exchange)
                    {
                        int id = goldIds.First(x => gold.All(s => s.ConfigId != x));
                        Allocate(svc.ExchangeFragments(id),first);
                        exchange++;
                        continue;
                    }
                    int stage = Enumerable.Range(0,5).Last(svc.IsLit);
                    var s = svc.Hunt(stage);
                    Check(svc.Pickup(s));
                    Allocate(s,first);
                    draws++;
                    Check(draws < 10000);
                }
            }
            void Potential(int goal, bool stable)
            {
                while (p.PotentialLevel < goal)
                {
                    Check(svc.UpgradePotential(p,stable).Outcome != PotentialOutcome.Rejected);
                    Check(++attempts < 10000);
                }
            }
            void Record(int stage)
            {
                long spent = Budget-save.Gold;
                Check(spent == talent+polish+hunt+attempts*(int)data.Potentials["upgrade"][0]["gold"]);
                rows[stage].Add(new[] {spent,talent,polish,hunt,spent-talent-polish-hunt,
                    Budget-save.GetItemCount(Fruit),Budget-save.GetItemCount(StableFruit),
                    draws,exchange,Budget-save.SharedExpPool,attempts});
            }
            int[] kingValues = null;
            long kingCursor = 0;
            for (int stage = 0; stage < 3; stage++)
            {
                Check(svc.SpendSharedExp(p,new[] {50,80,100}[stage]));
                long before = save.Gold;
                while (PetStatCalculatorV1.Tier(p.TalentValues.Sum()) < 3+stage)
                {
                    Check(svc.RollTalentReform(p));
                    Check(svc.ResolveTalent(p,true));
                }
                talent += before-save.Gold;
                before = save.Gold;
                if (stage == 2)
                {
                    kingValues = p.TalentValues.ToArray();
                    kingCursor = p.CultivationRandomCursor;
                    for (int i=0; i<8; i++)
                        while (p.TalentValues[i] < 62) Check(svc.Polish(p,i));
                }
                polish += before-save.Gold;
                before = save.Gold;
                if (stage == 1) foreach (var s in early) food.Enqueue(s);
                Stars(new[] {3,4,6}[stage]);
                hunt += before-save.Gold;
                if (stage < 2)
                {
                    Potential(stage == 0 ? 3 : 6,false);
                    Record(stage);
                }
            }
            long balance = save.Gold, tries = attempts, cursor = p.CultivationRandomCursor;
            int initial = p.PotentialLevel, fruit = save.GetItemCount(Fruit);
            Potential(10,false);
            Record(2);
            save.Gold = balance;
            save.AddItem(Fruit,fruit-save.GetItemCount(Fruit));
            p.PotentialLevel = initial;
            p.CultivationRandomCursor = cursor;
            attempts = tries;
            Potential(10,true);
            Record(3);

            // Compare the other legal king-tier route from the same pre-polish state.
            p.TalentValues = kingValues;
            p.CultivationRandomCursor = kingCursor;
            save.Gold = balance + polish;
            attempts = tries;
            p.PotentialLevel = initial;
            long start = save.Gold;
            while (p.TalentValues.Sum() < 496)
            {
                Check(svc.RollTalentReform(p,true));
                Check(svc.ResolveTalent(p,p.PendingTalentCandidate.Sum() > p.TalentValues.Sum()));
                Check(start-save.Gold < 10000000);
            }
            rerolls.Add(start-save.Gold);
            Potential(10,false);
            alternative.Add(Budget-save.Gold);
        }

        [Test]
        public void EconomySmoke()
        {
            Run(1);
            Assert.Greater(rows[2].Last()[0],rows[1].Last()[0]);
            Assert.Greater(rows[3].Last()[6],0);
        }

        // Invoke offline from the project root. EditMode never writes to disk.
        public string Report()
        {
            for (int seed=1; seed<=1000; seed++) Run(seed);
            var b = new StringBuilder();
            string[] labels = {"总金币","升档金币","打磨金币","猎星金币","潜能金币","普通果","稳定果","猎星次数","兑换金星数","累计经验","潜能付费次数"};
            for (int i=0; i<4; i++)
            {
                var sample = rows[i].TakeLast(1000).ToArray();
                b.AppendLine("## "+new[] {"前期成型","中期主力","毕业普通","毕业稳定"}[i]);
                b.AppendLine("\n|累计项目|均值|P50|P90|样本最大|金币占比|\n|---|---:|---:|---:|---:|---:|");
                void Stats(string label, IEnumerable<long> input, bool percent)
                {
                    var a = input.OrderBy(x => x).ToArray();
                    string share = percent ? (a.Average()*100/sample.Average(x => x[0])).ToString("F2")+"%" : "—";
                    b.AppendLine($"|{label}|{a.Average():F2}|{a[a.Length/2-1]}|{a[a.Length*9/10-1]}|{a.Last()}|{share}|");
                }
                for (int j=0; j<labels.Length; j++) Stats(labels[j],sample.Select(x => x[j]),j<=4);
                Stats("五宠金币",Enumerable.Range(0,200).Select(k => sample.Skip(k*5).Take(5).Sum(x => x[0])),false);
                if (i == 2)
                {
                    Stats("对照 · 王者重组费用",rerolls.TakeLast(1000),false);
                    Stats("对照 · 重组毕业总价",alternative.TakeLast(1000),false);
                }
                b.AppendLine();
            }
            return b.ToString();
        }
    }
}
