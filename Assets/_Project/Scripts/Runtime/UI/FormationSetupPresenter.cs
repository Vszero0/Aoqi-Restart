using System;
using System.Linq;
using Aoqi.Core;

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
            var opening = (Opening)new BattleEngine(input).Start()[0].Payload;
            stage.Show(opening, input.Rules, input.Catalog, OnCellClicked);
            long Speed(char side) => opening.Units.Where(u => u.Id[0] == side).Sum(u => (long)u.Panel[(int)Stat.Speed]);
            string Formation(Side side, int index)
            {
                int bonus = session.Rules.Formations[BattleSession.FormationCodes[index]].BonusBP;
                return $"{side}·{BattleSession.FormationNames[index]} +{bonus / 100}%";
            }
            var config = session.Current;
            view.Render("切换 · " + session.PresetName, Formation(Side.A, config.FormationA), Formation(Side.B, config.FormationB),
                $"A总速 {Speed('A')}  ·  {opening.FirstSide}先手  ·  B总速 {Speed('B')}", config.EnableDebugTools);
        }

        void OnCellClicked(Side side, int slot)
        {
            session.CycleSlot(side, slot);
            refresh();
        }
    }
}
