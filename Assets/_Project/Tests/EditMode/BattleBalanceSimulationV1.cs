using System;
using System.IO;
using System.Linq;
using System.Text;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;
using static System.FormattableString;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class BattleBalanceSimulationV1
    {
        internal static TeamV1 Lineup(CultivationV1Catalog data, BattleRuleSetV1 rules, int level,
            bool six=false, bool full=true)
        {
            DeploymentV1 Deploy(int id,int cell)
            {
                var pet=new OwnedPetInstance { InstanceId="p"+id, UnitId=id, Level=100,
                    TalentValues=Enumerable.Repeat(62,8).ToArray(), BoundPotentialId=data.Pets[id].RecPotential,
                    PotentialLevel=level };
                int[] ids=six ? new[] {29,32,51,34,45,48} : full ? new[] {29,32,51} : new[] {29,32};
                var stars=ids.Select(x => new StarGodInstance { ConfigId=x, Level=6 }).ToArray();
                var template=data.Pets[id];
                var slots=template.StarGodSlotLevels;
                try
                {
                    if (six) template.StarGodSlotLevels=new[] {1,20,50,70,90,100};
                    var snapshot=PetStatCalculatorV1.Compute(data,pet,stars);
                    Assert.AreEqual(350*ids.Length,snapshot.StarPower);
                    return new DeploymentV1 { Cell=cell, Pet=snapshot };
                }
                finally { template.StarGodSlotLevels=slots; }
            }
            return BattleSaveBridge.BuildTeamV1(rules,"C",new[] {
                Deploy(3,4),Deploy(629,7),Deploy(567,2),Deploy(1149,8) });
        }

        [Test]
        public void PairedBattles()
        {
            var data=CultivationV1Catalog.Load("Assets/_Project/Configs/cultivation-v1");
            var rules=RuleSetFactory.CreateCultivationV1(data);
            var baseline=Lineup(data,rules,0);
            var full=Lineup(data,rules,10);
            var report=new StringBuilder();
            report.AppendLine("# Stage 4b 战斗平衡试验")
                .AppendLine("规则指纹 `"+rules.Fingerprint+"`。在项目根目录设置环境变量 AOQI_STAGE4B_REPORT=1 后运行 EditMode 的 BattleBalanceSimulationV1.PairedBattles 即可重新生成。")
                .AppendLine()
                .AppendLine("每行使用种子 1–200，各换边一次，共 400 场。C 阵按格 4/7/2/8 放爆爆龙、光明狮王、维纳斯、空皇，100 级八项 62，空皇领队。双方速度相同，A 先手。普攻和超杀均采用单体 10000 BP 测试技能，保留属性、隐藏值、阵型和英雄效果。")
                .AppendLine()
                .AppendLine("左列为实验组，默认双方金六星神 29/32/51、满气、无潜能。推荐满级为 15/9/22/18。六槽用独立测试名册临时开放后三槽，追加 34 格挡、45 暴击、48 超防。50 气组只卸下 51。专项仅替换实验方首位爆爆龙的潜能，绕过候选池以隔离效果，不代表合法配装。")
                .AppendLine()
                .AppendLine("胜率分母含平局。先/后手列分别为实验组在 A/B 侧的胜率，全场先手胜率为 A 胜场占比。首杀按首轮至少发生一次死亡计，另列实验组首轮造成死亡的场次占比。控制覆盖为对照方被跳过或改向的行动数除以其行动机会。P90 取升序第 360 场。除轮数外均为百分比。")
                .AppendLine()
                .AppendLine("|实验组 vs 对照|胜率|对照胜率|实验先手|实验后手|全场先手|首轮首杀|实验首轮击杀|平均轮|P90|50轮平|总平|控制覆盖|")
                .AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
            (double win,double mean,double first,double control) Row(string name,TeamV1 experiment,TeamV1 reference)
            {
                int left=0,right=0,first=0,kills=0,own=0,limit=0,draw=0,controlled=0,actions=0;
                int[] rounds=new int[400];
                for (int i=0;i<rounds.Length;i++)
                {
                    bool swap=i%2==1;
                    var result=rules.RunWithPotentials(swap?reference:experiment,swap?experiment:reference,(uint)(1+i/2));
                    Assert.AreEqual(Side.A,result.First);
                    var winner=result.Outcome.Winner;
                    if (winner==Winner.A) first++;
                    if (winner==Winner.Draw) draw++;
                    if (!swap && winner==Winner.A) left++;
                    if (swap && winner==Winner.B) right++;
                    if (result.Outcome.Reason==EndReason.RoundLimit && winner==Winner.Draw) limit++;
                    string enemy=swap?"A/":"B/";
                    bool death=false,enemyDeath=false;
                    foreach (var e in result.Events)
                    {
                        if (e.Kind==EventV1.Round) rounds[i]++;
                        if (e.Kind==EventV1.Death && e.Round==1)
                        {
                            death=true;
                            if (e.Target.StartsWith(enemy,StringComparison.Ordinal)) enemyDeath=true;
                        }
                        if (e.Kind is EventV1.Action or EventV1.Skip && e.Source.StartsWith(enemy,StringComparison.Ordinal))
                        {
                            actions++;
                            if (e.Kind==EventV1.Skip || e.Reason=="confusion") controlled++;
                        }
                    }
                    if (death) kills++;
                    if (enemyDeath) own++;
                }
                Array.Sort(rounds);
                double win=(left+right)/4d, coverage=100d*controlled/actions;
                report.AppendLine(Invariant($"|{name}|{win:F2}|{(400-left-right-draw)/4d:F2}|{left/2d:F1}|{right/2d:F1}|{first/4d:F2}|{kills/4d:F2}|{own/4d:F2}|{rounds.Average():F2}|{rounds[359]}|{limit/4d:F2}|{draw/4d:F2}|{coverage:F2}|"));
                return (win,rounds.Average(),first/4d,coverage);
            }
            var mirror=Row("无潜镜像",baseline,baseline.Copy());
            Row("满潜镜像",full,full.Copy());
            var pot=Row("推荐满级 vs 无潜",full,baseline);
            var slots=Row("六槽 vs 三槽",Lineup(data,rules,0,true),baseline);
            var qi=Row("100 气 vs 50 气",baseline,Lineup(data,rules,0,full:false));
            var cold=Lineup(data,rules,0,full:false);
            Row("50 气镜像",cold,cold.Copy());
            foreach (int id in new[] {18,24,31,36,16,19})
            {
                var team=baseline.Copy();
                var carrier=team.Members.Single(x => x.PetId==3);
                carrier.PotentialId=id;
                carrier.PotentialLevel=10;
                Row(id+" 号 vs 无潜",team,baseline);
            }
            report.AppendLine().AppendLine("## Stage 5 决策参考").AppendLine()
                .AppendLine(Invariant($"- 无潜镜像的先手胜率为 {mirror.first:F2}%。同种子镜像换边是同一轨迹的复核，不能当作 400 个独立样本。"))
                .AppendLine(Invariant($"- 相对无潜镜像，推荐满级的胜率变化为 {pot.win-mirror.win:+0.00;-0.00;0} 个百分点，平均轮数变化为 {pot.mean-mirror.mean:+0.00;-0.00;0}。该组合同时包含附伤、复活、减伤和控制。"))
                .AppendLine(Invariant($"- 六槽胜率 {slots.win:F2}%，满气对半气胜率 {qi.win:F2}%。应结合后手列判断装备能否抵消先手，开放六槽前需复测不同星神组合。"))
                .AppendLine("- 必控仅对命中存活目标有效，睡眠可能提前唤醒。DOT 每跳按最大生命计算，两跳理论合计 70%，提前死亡会截断。建议先在真实技能和多阵容下复测，再决定是否调整控制持续时间、持续伤害和开局气势。")
                .AppendLine("- 此处为固定阵容的配对压力测试，未覆盖治疗技能、群攻及完整候选池分布，不能推断全服胜率。");
            if (Environment.GetEnvironmentVariable("AOQI_STAGE4B_REPORT")=="1")
            {
                const string path="LocalAssets/work/m2_stage4b";
                Directory.CreateDirectory(path);
                File.WriteAllText(path+"/battle-balance-report.md",report.ToString(),new UTF8Encoding(false));
            }
        }
    }
}
