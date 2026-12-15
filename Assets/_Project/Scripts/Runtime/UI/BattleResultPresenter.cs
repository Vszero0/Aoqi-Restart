using System;
using Aoqi.Core;

namespace Aoqi.Runtime
{
    internal sealed class BattleResultPresenter
    {
        readonly BattleResultView view;
        readonly ExternalAssetProvider assets;
        readonly BattleAudio audio;

        internal BattleResultPresenter(BattleResultView view, ExternalAssetProvider assets, BattleAudio audio,
            Action rematch, Action back, Action replay)
        {
            this.view = view;
            this.assets = assets;
            this.audio = audio;
            view.Rematch += rematch;
            view.Back += back;
            view.Replay += replay;
        }

        internal void Show(BattleResultSummary result)
        {
            bool victory = result.Winner == Winner.A;
            string subtitle = result.Winner == Winner.Draw ? "回合上限 · 平局" : "";
            var portrait = assets.Portrait(result.MvpTemplateId, result.MvpSide);
            view.Render(victory, subtitle, portrait, $"MVP: {result.MvpUnitName}", $"贡献: {result.MvpDamage}",
                $"回合数: {result.Rounds}\n我方存活: {result.TeamAAlive}/{result.TeamATotal} · 敌方存活: {result.TeamBAlive}/{result.TeamBTotal}\n" +
                $"我方总输出: {result.TeamATotalDamage} · 敌方总输出: {result.TeamBTotalDamage}");
            audio.Play(victory ? "victory" : "defeat");
        }
    }
}
