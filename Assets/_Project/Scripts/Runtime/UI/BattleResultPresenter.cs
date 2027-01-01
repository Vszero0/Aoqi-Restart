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
                view.RenderEvolution(pendingEvolutions.Dequeue());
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

        List<BattleExpCardData> BuildExpCards(BattleTransitionResult transition, out bool hasExperience)
        {
            hasExperience = false;
            var flow = GameFlowManager.Instance;
            var save = flow?.ActiveSave;
            var cfg = flow?.ProgressionConfig;
            int maxLevel = Math.Max(1, cfg?.MaxLevel ?? 100);
            var list = new List<BattleExpCardData>();
            if (transition?.ExpChanges == null || transition.ExpChanges.Count == 0) return list;

            foreach (var ch in transition.ExpChanges)
            {
                if (ch == null) continue;
                bool earned = ch.LevelBefore < maxLevel && ch.ExpGained > 0;
                hasExperience |= earned;
                var pet = save?.FindPet(ch.InstanceId);
                int curLevel = ch.LevelAfter;
                long nextNeed = 0;
                if (cfg != null && curLevel < maxLevel && pet != null)
                {
                    long reqNext = PetProgressionService.GetRequiredTotalExp(cfg, ch.AfterUnitId, curLevel + 1);
                    nextNeed = Math.Max(0L, reqNext - pet.Exp);
                }

                bool leveledUp = ch.LevelAfter > ch.LevelBefore;
                string lvText = leveledUp ? $"Lv.{ch.LevelBefore}→{ch.LevelAfter}" : $"Lv.{curLevel}";

                list.Add(new BattleExpCardData
                {
                    Avatar = assets.Avatar(ch.Evolved ? ch.BeforeUnitId : ch.AfterUnitId, Side.A),
                    Name = ch.Evolved ? ch.BeforeName : ch.AfterName,
                    LevelText = lvText,
                    ExpGainedText = earned ? "+" + ch.ExpGained : "0",
                    NextLevelExpText = curLevel >= maxLevel ? "已满级" : nextNeed.ToString(),
                    AtMaxLevel = curLevel >= maxLevel,
                    HighlightLevelUp = leveledUp || ch.Evolved
                });
            }
            return list;
        }

        internal void Show(BattleResultSummary result, BattleTransitionResult transition = null)
        {
            pendingEvolutions.Clear();
            bool victory = result.Winner == Winner.A;
            if (victory && transition != null)
            {
                foreach (var ch in transition.ExpChanges ?? Enumerable.Empty<PetExpChange>())
                    if (ch != null && ch.Evolved && ch.BeforeStats8 != null && ch.AfterStats8 != null)
                        pendingEvolutions.Enqueue(ch);
                var cards = BuildExpCards(transition, out bool hasExperience);
                var rewards = FormatRewards(transition);
                if (hasExperience) view.RenderExpPanel(cards, rewards);
                else if (rewards.Length > 0) view.RenderItems(rewards);
                else view.RenderBanner(result, sandbox: false);
            }
            else view.RenderBanner(result, sandbox: transition == null);
            audio.Play(victory ? "victory" : "defeat");
        }
    }
}
