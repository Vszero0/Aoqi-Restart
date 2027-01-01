using System;
using System.Collections.Generic;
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
        readonly Action onBack;
        readonly Queue<PetExpChange> pendingEvolutions = new();

        internal BattleResultPresenter(BattleResultView view, ExternalAssetProvider assets, BattleAudio audio,
            Action rematch, Action back, Action replay)
        {
            this.view = view;
            this.assets = assets;
            this.audio = audio;
            onBack = back;
            view.Rematch += rematch;
            view.Back += HandleBack;
            view.Replay += replay;
        }

        void HandleBack()
        {
            if (pendingEvolutions.Count > 0)
            {
                var evo = pendingEvolutions.Dequeue();
                view.RenderEvolution(assets.Portrait(evo.AfterUnitId, Side.A), evo.AfterName, evo.LevelAfter,
                    evo.BeforeStats8, evo.AfterStats8);
                audio.Play("victory");
                return;
            }
            onBack?.Invoke();
        }

        static string FormatRewards(BattleTransitionResult result)
        {
            if (result?.GrantedRewards?.Granted == null || result.GrantedRewards.Granted.Count == 0)
                return "";
            var parts = result.GrantedRewards.Granted.Select(record => record.Source).Distinct().Select(entry =>
            {
                string label = entry.AssetId == CurrencyIds.Gold ? "金币" : entry.AssetId;
                if (!string.IsNullOrEmpty(entry.DisplayName)) label = entry.DisplayName;
                return $"{label} ×{entry.Amount}";
            });
            return string.Join("  ·  ", parts);
        }

        List<BattleExpCardData> BuildExpCards(BattleTransitionResult transition, out bool hasUnderMaxLevel)
        {
            hasUnderMaxLevel = false;
            var flow = GameFlowManager.Instance;
            var save = flow?.ActiveSave;
            var cfg = flow?.ProgressionConfig;
            int maxLevel = Math.Max(1, cfg?.MaxLevel ?? 100);
            var list = new List<BattleExpCardData>();
            if (transition?.ExpChanges == null || transition.ExpChanges.Count == 0) return list;

            foreach (var ch in transition.ExpChanges)
            {
                if (ch.LevelBefore < maxLevel) hasUnderMaxLevel = true;
                var pet = save?.FindPet(ch.InstanceId);
                int curLevel = pet?.Level ?? ch.LevelAfter;
                long nextNeed = 0;
                if (cfg != null && curLevel < maxLevel && pet != null)
                {
                    long reqNext = PetProgressionService.GetRequiredTotalExp(cfg, pet.UnitId, curLevel + 1);
                    nextNeed = Math.Max(0L, reqNext - pet.Exp);
                }

                bool leveledUp = ch.LevelAfter > ch.LevelBefore;
                string lvText = leveledUp ? $"Lv.{ch.LevelBefore}→{ch.LevelAfter}" : $"Lv.{curLevel}";
                if (ch.Evolved) lvText += " 进化!";

                list.Add(new BattleExpCardData
                {
                    Avatar = assets.Avatar(ch.AfterUnitId, Side.A),
                    Name = ch.AfterName,
                    LevelText = lvText,
                    ExpGainedText = ch.ExpGained > 0 ? "+" + ch.ExpGained : "0",
                    NextLevelExpText = curLevel >= maxLevel ? "已满级" : nextNeed.ToString(),
                    AtMaxLevel = curLevel >= maxLevel,
                    HighlightLevelUp = leveledUp || ch.Evolved
                });
            }
            return list;
        }

        internal void Show(BattleResultSummary result, BattleTransitionResult transition = null, bool canReturnToMap = false)
        {
            pendingEvolutions.Clear();
            bool victory = result.Winner == Winner.A;
            bool campaign = transition != null;

            if (victory && campaign && transition.ExpChanges != null)
            {
                foreach (var ch in transition.ExpChanges)
                    if (ch != null && ch.Evolved && ch.BeforeStats8 != null && ch.AfterStats8 != null)
                        pendingEvolutions.Enqueue(ch);
            }

            // Mode 1: Campaign victory where at least one active pet is under max level -> Official GainExpPanel!
            if (victory && campaign)
            {
                var expCards = BuildExpCards(transition, out bool hasUnderMaxLevel);
                if (hasUnderMaxLevel && expCards.Count > 0)
                {
                    view.RenderExpPanel(expCards, FormatRewards(transition));
                    audio.Play("victory");
                    return;
                }
            }

            // Mode 2 & 3: Max-level victory / Prologue vision victory / Defeat / Free Sandbox
            string subtitle = result.Winner == Winner.Draw ? "回合上限 · 平局" : "";
            var portrait = assets.Portrait(result.MvpTemplateId, result.MvpSide);
            bool showMvpCard = !campaign;
            view.RenderBanner(
                victory,
                subtitle,
                showMvpCard,
                portrait,
                $"MVP: {result.MvpUnitName}",
                $"贡献: {result.MvpDamage}",
                $"回合数: {result.Rounds}\n我方存活: {result.TeamAAlive}/{result.TeamATotal} · 敌方存活: {result.TeamBAlive}/{result.TeamBTotal}\n" +
                $"我方总输出: {result.TeamATotalDamage} · 敌方总输出: {result.TeamBTotalDamage}",
                !campaign ? "再来一局" : "",
                !campaign ? "返回布阵" : canReturnToMap ? "知道了" : "返回沙盒",
                showReplay: !campaign);
            audio.Play(victory ? "victory" : "defeat");
        }
    }
}
