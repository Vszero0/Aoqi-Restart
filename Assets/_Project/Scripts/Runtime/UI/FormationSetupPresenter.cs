using System;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;

namespace Aoqi.Runtime
{
    internal sealed class FormationSetupPresenter
    {
        readonly FormationSetupView view;
        readonly BattleSession session;
        readonly BattleStageView stage;
        readonly Action refresh;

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
            if (!session.TryGetPrepared(input,out var prep)) throw new InvalidOperationException("Missing sandbox snapshot");
            var opening = (Opening)prep.Events[0].Payload;
            stage.Show(opening, input.Rules, input.Catalog, OnCellClicked);
            long Speed(char side) => opening.Units.Where(u => u.Id[0] == side).Sum(u => (long)u.Panel[(int)Stat.Speed]);
            var config = session.Current;
            string Formation(Side side, int index) => $"{side}·{BattleSession.FormationNames[index]} " +
                BattleSaveBridge.FormationBonusText(prep.Rules,BattleSession.FormationCodes[index]);
            string Score(TeamV1 team)
            {
                int bonus = team.Members.Sum(m => m.HeroIncrement);
                return team.Power + (bonus == 0 ? "" : $"（含英雄加成 {bonus}）");
            }
            string v1Line = $"A队战力 {Score(prep.TeamA)}   ·   B队战力 {Score(prep.TeamB)}";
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