using System;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;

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

        static string Progression(BattleTransitionResult result)
        {
            var lines = result.ExpChanges.Select(change =>
            {
                string level = $"Lv.{change.LevelBefore}";
                if (change.LevelAfter != change.LevelBefore) level += $"→Lv.{change.LevelAfter}";
                string evolution = change.Evolved ? $"  ★进化为{change.AfterName}" : "";
                return $"{change.BeforeName}  +{change.ExpGained} EXP  {level}{evolution}";
            }).ToList();
            if (result.GrantedRewards?.Granted.Count > 0)
            {
                var rewards = result.GrantedRewards.Granted.Select(record => record.Source).Distinct().Select(entry =>
                {
                    string label = entry.AssetId == CurrencyIds.Gold ? "金币" : entry.AssetId;
                    if (!string.IsNullOrEmpty(entry.DisplayName)) label = entry.DisplayName;
                    return $"{label}×{entry.Amount}";
                });
                lines.Add("奖励  " + string.Join(" · ", rewards));
            }
            return string.Join("\n", lines);
        }

        internal void Show(BattleResultSummary result, BattleTransitionResult transition = null, bool canReturnToMap = false)
        {
            bool victory = result.Winner == Winner.A;
            bool campaign = transition != null;
            string subtitle = result.Winner == Winner.Draw ? "回合上限 · 平局" : "";
            if (campaign && subtitle.Length == 0) subtitle = result.PresetName;
            var portrait = assets.Portrait(result.MvpTemplateId, result.MvpSide);
            view.Render(victory, subtitle, portrait, $"MVP: {result.MvpUnitName}", $"贡献: {result.MvpDamage}",
                $"回合数: {result.Rounds}\n我方存活: {result.TeamAAlive}/{result.TeamATotal} · 敌方存活: {result.TeamBAlive}/{result.TeamBTotal}\n" +
                $"我方总输出: {result.TeamATotalDamage} · 敌方总输出: {result.TeamBTotalDamage}",
                campaign ? Progression(transition) : "",
                !campaign ? "再来一局" : victory ? "" : "再战一次",
                !campaign ? "返回布阵" : canReturnToMap ? "返回地图" : "返回沙盒");
            audio.Play(victory ? "victory" : "defeat");
        }
    }
}
