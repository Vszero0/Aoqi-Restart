using System;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;

namespace Aoqi.Runtime
{
    internal sealed class FormationSetupPresenter
    {
        readonly FormationSetupView view;
        readonly BattleSession session;
        readonly BattleStageView stage;
        readonly Action refresh;
        BattleRuleSetV1 v1;
        CultivationV1Catalog v1Data;

        internal FormationSetupPresenter(FormationSetupView view, BattleSession session, BattleStageView stage,
            Action refresh, Action start)
        {
            this.view = view;
            this.session = session;
            this.stage = stage;
            this.refresh = refresh;
            view.SwitchPreset += () => { session.CyclePreset(); refresh(); };
            view.RotateA += () => { session.RotateFormation(Side.A); refresh(); };
            view.RotateB += () => { session.RotateFormation(Side.B); refresh(); };
            view.StartBattle += start;
        }

        internal void Show(BattleInput input)
        {
            var opening = (Opening)new BattleEngine(input).Start()[0].Payload;
            stage.Show(opening, input.Rules, input.Catalog, OnCellClicked);
            long Speed(char side) => opening.Units.Where(u => u.Id[0] == side).Sum(u => (long)u.Panel[(int)Stat.Speed]);
            string Formation(Side side, int index)
            {
                int bonus = session.Rules.Formations[BattleSession.FormationCodes[index]].BonusBP;
                return $"{side}·{BattleSession.FormationNames[index]} +{bonus / 100}%";
            }

            var flow = GameFlowManager.Instance;
            var data = flow?.CultivationV1;
            if (data != null && !ReferenceEquals(data, v1Data))
            {
                v1Data = data;
                v1 = RuleSetFactory.CreateCultivationV1(data);
            }
            var config = session.Current;
            string v1Line = null;
            if (v1 != null)
            {
                string codeA = BattleSession.FormationCodes[config.FormationA];
                var teamA = BattleSaveBridge.BuildSandboxTeamV1(input.Catalog, v1, codeA, config.TeamA, 50);
                if (teamA != null)
                {
                    int personal = teamA.Members.Sum(m => m.Power);
                    int hero = teamA.Members.Sum(m => m.HeroIncrement);
                    string leader = teamA.Leader != null
                        ? input.Catalog[teamA.Members.First(m => m.InstanceId == teamA.Leader).PetId].Name : "无";
                    string bonusA = BattleSaveBridge.FormationBonusText(v1, codeA);
                    v1Line = $"A v1[{bonusA}] 个人{personal}+英雄{hero}={teamA.Power} 队长{leader} (Lv50预览)";
                }
            }
            view.Render("切换 · " + session.PresetName, Formation(Side.A, config.FormationA), Formation(Side.B, config.FormationB),
                $"A总速 {Speed('A')}  ·  {opening.FirstSide}先手  ·  B总速 {Speed('B')}", config.EnableDebugTools, v1Line);
        }

        void OnCellClicked(Side side, int slot)
        {
            session.CycleSlot(side, slot);
            refresh();
        }
    }
}