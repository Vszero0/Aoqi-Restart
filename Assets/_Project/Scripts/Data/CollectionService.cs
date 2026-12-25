using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    /// <summary>
    /// Pure C# rules & queries for the Pet Collection framework:
    /// 1) Classic V1 Pet Dictionary filtering & Go-To routing
    /// 2) Transparent Wild Capture bonus calculation & deterministic ball-throw resolution
    /// 3) Multi-stage Boss Challenge progression (Five Kings, Luosa, Xingge, etc.)
    /// </summary>
    public static class CollectionService
    {
        public const string StarterBallsClaimFlag = "collection_starter_balls_v1";

        public static PetCollectionCatalog ParseCatalog(string json) =>
            JsonConvert.DeserializeObject<PetCollectionCatalog>(json) ?? new PetCollectionCatalog();

        public static WildEncounterCatalog ParseWildHabitats(string json) =>
            JsonConvert.DeserializeObject<WildEncounterCatalog>(json) ?? new WildEncounterCatalog();

        public static PetChallengeCatalog ParseChallenges(string json) =>
            JsonConvert.DeserializeObject<PetChallengeCatalog>(json) ?? new PetChallengeCatalog();

        public static BossChallengePanelsLayoutFile ParseBossChallengeLayouts(string json) =>
            JsonConvert.DeserializeObject<BossChallengePanelsLayoutFile>(json) ?? new BossChallengePanelsLayoutFile();

        public static string PityShardItemId(int unitId) => $"capture_shard_{unitId}";

        public static RewardGrantResult EnsureStarterCaptureBalls(PlayerSaveProfile save)
        {
            if (save == null) return new RewardGrantResult { AlreadyClaimed = true };
            var entries = new List<RewardEntry>
            {
                RewardEntry.Item("ball_1", 10, "初级精灵球"),
                RewardEntry.Item("ball_2", 5, "高级精灵球"),
                RewardEntry.Item("ball_4", 2, "VIP精灵球"),
                RewardEntry.Item("ball_3", 1, "100%精灵球")
            };
            return RewardService.GrantRewards(save, entries, null, StarterBallsClaimFlag);
        }

        public static List<PetCollectionEntry> FilterCatalog(
            PetCollectionCatalog catalog,
            PlayerSaveProfile save,
            string elementFilter = null,
            string roleFilter = null,
            string acquireFilter = null,
            string keyword = null,
            bool onlyCollected = false)
        {
            var result = new List<PetCollectionEntry>();
            if (catalog?.Entries == null) return result;

            string kw = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();
            foreach (var e in catalog.Entries)
            {
                if (!string.IsNullOrEmpty(elementFilter) && elementFilter != "全部" &&
                    !string.Equals(e.Element, elementFilter, StringComparison.Ordinal))
                    continue;
                if (!string.IsNullOrEmpty(roleFilter) && roleFilter != "全部" &&
                    !string.Equals(e.Role, roleFilter, StringComparison.Ordinal))
                    continue;
                if (!string.IsNullOrEmpty(acquireFilter) && acquireFilter != "全部")
                {
                    if (acquireFilter == "野外捕捉" && e.AcquireMode != PetAcquireMode.WildCapture) continue;
                    if (acquireFilter == "精灵挑战" && e.AcquireMode != PetAcquireMode.BossChallenge) continue;
                    if (acquireFilter == "BOSS克星" && !e.IsBossKiller) continue;
                    if (acquireFilter == "初始/进化" && e.AcquireMode != PetAcquireMode.Starter && e.AcquireMode != PetAcquireMode.Evolution) continue;
                }
                if (onlyCollected && (save == null || !save.CollectedUnitIds.Contains(e.UnitId)))
                    continue;
                if (kw != null)
                {
                    bool hit = (e.Name != null && e.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                        || e.OfficialPetId.ToString().Contains(kw)
                        || (e.Category != null && e.Category.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!hit) continue;
                }
                result.Add(e);
            }
            return result;
        }

        public static (int Collected, int Total) GetCollectionProgress(PetCollectionCatalog catalog, PlayerSaveProfile save)
        {
            if (catalog?.Entries == null || catalog.Entries.Count == 0) return (0, 0);
            int collected = 0;
            if (save != null)
            {
                foreach (var e in catalog.Entries)
                    if (save.CollectedUnitIds.Contains(e.UnitId)) collected++;
            }
            return (collected, catalog.Entries.Count);
        }

        public static BattleCaptureSummary EvaluateBattlePerformance(
            IReadOnlyList<BattleEvent> events,
            bool victory,
            UnitCatalog unitCatalog,
            IReadOnlyList<int> teamAUnitIds,
            int wildUnitId)
        {
            var summary = new BattleCaptureSummary { Victory = victory };
            if (events == null || events.Count == 0) return summary;

            int maxRound = 1;
            var allyHp = new Dictionary<string, (int cur, int max)>();
            if (events[0].Payload is Opening opening)
            {
                foreach (var u in opening.Units)
                {
                    if (u.Id != null && u.Id.Length > 0 && u.Id[0] == 'A')
                        allyHp[u.Id] = (u.Hp, Math.Max(1, u.Hp));
                }
            }

            foreach (var ev in events)
            {
                if (ev.Round > maxRound) maxRound = ev.Round;
                if (ev.TargetId != null && ev.TargetId.Length > 0 && ev.TargetId[0] == 'A' && allyHp.TryGetValue(ev.TargetId, out var hp))
                {
                    switch (ev.Kind)
                    {
                        case EventKind.DamageResolved:
                            allyHp[ev.TargetId] = (((Damage)ev.Payload).After, hp.max);
                            break;
                        case EventKind.DotDamageResolved:
                            allyHp[ev.TargetId] = (((DotDamage)ev.Payload).After, hp.max);
                            break;
                        case EventKind.HealResolved:
                        case EventKind.Revived:
                            allyHp[ev.TargetId] = (((Change)ev.Payload).After, hp.max);
                            break;
                        case EventKind.LethalPrevented:
                            allyHp[ev.TargetId] = ((int)ev.Payload, hp.max);
                            break;
                        case EventKind.Died:
                            allyHp[ev.TargetId] = (0, hp.max);
                            break;
                    }
                }
            }

            summary.RoundsElapsed = maxRound;
            summary.AllyStartCount = allyHp.Count;
            int alive = 0;
            int hpPctSum = 0;
            foreach (var kv in allyHp.Values)
            {
                if (kv.cur > 0) alive++;
                hpPctSum += (int)Math.Round(100.0 * Math.Max(0, kv.cur) / kv.max);
            }
            summary.AllyAliveCount = alive;
            summary.AverageAllyHpPct = allyHp.Count > 0 ? hpPctSum / allyHp.Count : 100;

            if (unitCatalog != null && teamAUnitIds != null && unitCatalog.TryGetValue(wildUnitId, out var wildUnit))
            {
                foreach (int aid in teamAUnitIds)
                {
                    if (aid <= 0 || !unitCatalog.TryGetValue(aid, out var allyUnit)) continue;
                    if (HasElementAdvantage(allyUnit.Element, wildUnit.Element))
                    {
                        summary.HasElementAdvantage = true;
                        summary.AdvantageElementName = allyUnit.Element.ToString();
                        break;
                    }
                }
            }

            return summary;
        }

        static bool HasElementAdvantage(Element attacker, Element defender)
        {
            // Classic Aoqi elemental triangle + Light/Dark mutual restraint
            return (attacker == Element.火 && (defender == Element.草 || defender == Element.机械))
                || (attacker == Element.水 && defender == Element.火)
                || (attacker == Element.草 && (defender == Element.水 || defender == Element.土))
                || (attacker == Element.电 && (defender == Element.水 || defender == Element.风))
                || (attacker == Element.风 && (defender == Element.草 || defender == Element.武))
                || (attacker == Element.土 && (defender == Element.电 || defender == Element.火))
                || (attacker == Element.武 && (defender == Element.机械 || defender == Element.暗))
                || (attacker == Element.机械 && (defender == Element.风 || defender == Element.龙))
                || (attacker == Element.龙 && (defender == Element.火 || defender == Element.水 || defender == Element.草))
                || (attacker == Element.光 && defender == Element.暗)
                || (attacker == Element.暗 && defender == Element.光);
        }

        /// <summary>
        /// Computes a fully transparent capture probability breakdown so UI can display
        /// every condition bonus and the final capture chance clearly.
        /// </summary>
        public static CaptureRateBreakdown ComputeCaptureBreakdown(
            WildEncounterEntry encounter,
            BattleCaptureSummary battleSummary,
            CaptureBallDef ball,
            int timingBonusPct = 0, PlayerSaveProfile save = null)
        {
            int baseRate = encounter != null ? Math.Max(5, Math.Min(95, encounter.BaseCaptureRatePct)) : 35;
            var bd = new CaptureRateBreakdown
            {
                BaseRatePct = baseRate,
                BallName = ball?.Name ?? "初级精灵球"
            };

            bd.Lines.Add(new CaptureBonusLine
            {
                Label = "基础捕捉率",
                Detail = encounter != null && encounter.IsRare ? "稀有野生精灵基础概率" : "野生精灵基础概率",
                DeltaPct = baseRate,
                Triggered = true
            });

            int total = baseRate;
            bool fastWin = battleSummary != null && battleSummary.Victory && battleSummary.RoundsElapsed <= 3;
            int fastDelta = fastWin ? 15 : 0;
            total += fastDelta;
            bd.Lines.Add(new CaptureBonusLine
            {
                Label = "速战压制（≤3回合）",
                Detail = battleSummary != null ? $"本场用时 {battleSummary.RoundsElapsed} 回合" : "未触发",
                DeltaPct = fastDelta,
                Triggered = fastWin
            });

            bool noDeath = battleSummary != null && battleSummary.Victory && battleSummary.AllyStartCount > 0 && battleSummary.AllyAliveCount == battleSummary.AllyStartCount;
            int noDeathDelta = noDeath ? 12 : 0;
            total += noDeathDelta;
            bd.Lines.Add(new CaptureBonusLine
            {
                Label = "全员存活（无阵亡）",
                Detail = battleSummary != null ? $"存活 {battleSummary.AllyAliveCount}/{battleSummary.AllyStartCount}" : "未触发",
                DeltaPct = noDeathDelta,
                Triggered = noDeath
            });

            bool elemAdv = battleSummary != null && battleSummary.HasElementAdvantage;
            int elemDelta = elemAdv ? 10 : 0;
            total += elemDelta;
            bd.Lines.Add(new CaptureBonusLine
            {
                Label = "属性克制上阵",
                Detail = elemAdv ? $"已携克制属性（{battleSummary.AdvantageElementName}）" : "未携带克制属性精灵",
                DeltaPct = elemDelta,
                Triggered = elemAdv
            });

            bool firstPig = save?.PrologueStep == PrologueStep.CatchPigAndArrange &&
                encounter?.UnitId == 28 && !save.CollectedUnitIds.Contains(28);
            if (firstPig || ball?.Guaranteed == true)
            {
                bd.IsGuaranteed = true;
                bd.Lines.Add(new CaptureBonusLine
                {
                    Label = firstPig ? "序章必中保底" : $"精灵球加成（{ball.Name}）", Detail = "必定成功",
                    DeltaPct = Math.Max(0, 100 - total), Triggered = true
                });
                bd.FinalChancePct = 100;
                return bd;
            }

            if (ball != null)
            {
                int scaled = (int)Math.Round(total * Math.Max(1f, ball.Multiplier)) + ball.FlatBonusPct;
                int ballDelta = Math.Max(0, scaled - total);
                total = scaled;
                bd.Lines.Add(new CaptureBonusLine
                {
                    Label = $"精灵球加成（{ball.Name}）",
                    Detail = ball.Multiplier > 1.01f
                        ? $"倍率 ×{ball.Multiplier:0.00}" + (ball.FlatBonusPct > 0 ? $"，附加 +{ball.FlatBonusPct}%" : "")
                        : "标准捕捉倍率 ×1.00",
                    DeltaPct = ballDelta,
                    Triggered = ballDelta > 0
                });
            }

            if (timingBonusPct > 0)
            {
                int clampedTiming = Math.Min(15, timingBonusPct);
                total += clampedTiming;
                bd.Lines.Add(new CaptureBonusLine
                {
                    Label = "精准投球时机",
                    Detail = $"命中黄金区间 +{clampedTiming}%",
                    DeltaPct = clampedTiming,
                    Triggered = true
                });
            }

            bd.FinalChancePct = Math.Max(5, Math.Min(98, total));
            return bd;
        }

        public static CaptureAttemptResult TryCaptureWildPet(
            PlayerSaveProfile save,
            WildEncounterEntry encounter,
            BattleCaptureSummary battleSummary,
            CaptureBallDef ball,
            uint rngSeed,
            Func<int, int> resolvePetMaxHp = null,
            int timingBonusPct = 0,
            int pityShardsRequired = 10,
            bool deferPickup = false, int wildLevel = 0)
        {
            var res = new CaptureAttemptResult { PityShardsRequired = Math.Max(1, pityShardsRequired) };
            if (save == null || encounter == null || ball == null)
            {
                res.Message = "捕捉参数无效";
                return res;
            }

            int ownedBalls = save.GetItemCount(ball.ItemId);
            if (ownedBalls <= 0)
            {
                res.OutOfBalls = true;
                res.Message = $"{ball.Name} 数量不足";
                return res;
            }

            var breakdown = ComputeCaptureBreakdown(encounter, battleSummary, ball, timingBonusPct, save);
            res.FinalChancePct = breakdown.FinalChancePct;

            save.AddItem(ball.ItemId, -1);
            res.BallConsumed = true;

            // Deterministic xorshift32 roll in [1..100]
            uint x = rngSeed == 0 ? 0x9E3779B9u : rngSeed;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            int roll = (int)(x % 100u) + 1;
            res.RollValue = roll;

            bool success = breakdown.IsGuaranteed || roll <= breakdown.FinalChancePct;
            res.Success = success;

            if (success)
            {
                int level = wildLevel > 0 ? wildLevel : Math.Max(1, (encounter.MinLevel + encounter.MaxLevel) / 2);
                res.PendingOwner = save;
                res.UnitId = encounter.UnitId;
                res.Level = level;
                res.PetName = encounter.Name;
                // Local preview tiers use the same thresholds as the classic bag.
                (res.TalentTier, res.TalentBP) = ((x >> 16) % 4) switch
                {
                    0 => ("远近闻名", 9000),
                    1 => ("百里挑一", 10000),
                    2 => ("千载难逢", 10200),
                    _ => ("万众瞩目", 10800)
                };
                if (!deferPickup) PickupWildPet(save, res, resolvePetMaxHp);
                res.PityShardsAfter = save.GetItemCount(PityShardItemId(encounter.UnitId));
                res.Message = deferPickup ? $"捕捉成功！请拾取{encounter.Name}（Lv.{level}）"
                    : $"捕捉成功！获得 {encounter.Name}（Lv.{level}）";
            }
            else
            {
                string shardId = PityShardItemId(encounter.UnitId);
                save.AddItem(shardId, 2);
                res.PityShardsAfter = save.GetItemCount(shardId);
                res.Message = $"捕捉失败，获得 2 枚【{encounter.Name}好感印记】（{res.PityShardsAfter}/{res.PityShardsRequired}）";
            }

            return res;
        }

        public static bool PickupWildPet(PlayerSaveProfile save, CaptureAttemptResult result,
            Func<int, int> resolvePetMaxHp = null)
        {
            if (save == null || result?.PendingOwner != save || !result.Success) return false;
            var grant = RewardService.GrantRewards(save,
                new[] { RewardEntry.Pet(result.UnitId, result.Level, result.PetName) }, resolvePetMaxHp);
            if (grant.Granted.Count == 0) return false;
            result.PendingOwner = null;
            var rec = grant.Granted[0];
            result.CreatedInstanceId = rec.CreatedInstanceId;
            result.PetDestination = rec.PetDestination;
            result.IsNewCollection = rec.IsNewCollection;
            var pet = save.FindPet(rec.CreatedInstanceId);
            pet.TalentTier = result.TalentTier;
            pet.TalentBP = result.TalentBP;
            return true;
        }

        public static bool CanExchangePityPet(PlayerSaveProfile save, int unitId, int pityShardsRequired = 10) =>
            save != null && save.GetItemCount(PityShardItemId(unitId)) >= Math.Max(1, pityShardsRequired);

        public static RewardGrantResult ExchangePityPet(
            PlayerSaveProfile save,
            WildEncounterEntry encounter,
            Func<int, int> resolvePetMaxHp = null,
            int pityShardsRequired = 10)
        {
            if (save == null || encounter == null || !CanExchangePityPet(save, encounter.UnitId, pityShardsRequired))
                return new RewardGrantResult { AlreadyClaimed = true };

            save.AddItem(PityShardItemId(encounter.UnitId), -Math.Max(1, pityShardsRequired));
            int level = Math.Max(1, encounter.MinLevel);
            return RewardService.GrantRewards(
                save,
                new[] { RewardEntry.Pet(encounter.UnitId, level, encounter.Name) },
                resolvePetMaxHp);
        }

        public static bool IsStageCleared(PlayerSaveProfile save, string stageId) =>
            save != null && !string.IsNullOrEmpty(stageId) && save.ClearedChallengeIds != null && save.ClearedChallengeIds.Contains(stageId);

        public static bool IsStageUnlocked(PlayerSaveProfile save, PetChallengeTopicDef topic, int stageIndex)
        {
            if (topic == null || stageIndex < 0 || stageIndex >= topic.Stages.Count) return false;
            if (stageIndex == 0) return true;
            return IsStageCleared(save, topic.Stages[stageIndex - 1].StageId);
        }

        public static (int Cleared, int Total) GetTopicProgress(PlayerSaveProfile save, PetChallengeTopicDef topic)
        {
            if (topic?.Stages == null || topic.Stages.Count == 0) return (0, 0);
            int cleared = 0;
            foreach (var st in topic.Stages)
                if (IsStageCleared(save, st.StageId)) cleared++;
            return (cleared, topic.Stages.Count);
        }

        public static List<RewardEntry> BuildStageFirstClearRewards(PetChallengeTopicDef topic, PetChallengeStageDef stage)
        {
            var rewards = new List<RewardEntry>();
            if (stage == null) return rewards;
            if (stage.FirstClearGold > 0)
                rewards.Add(RewardEntry.Currency(CurrencyIds.Gold, stage.FirstClearGold, "金币"));
            if (!string.IsNullOrEmpty(stage.FirstClearBallItemId) && stage.FirstClearBallAmount > 0)
                rewards.Add(RewardEntry.Item(stage.FirstClearBallItemId, stage.FirstClearBallAmount, ResolveBallDisplayName(stage.FirstClearBallItemId)));
            if (stage.IsFinalBoss && topic != null && topic.RewardUnitId > 0)
                rewards.Add(RewardEntry.Pet(topic.RewardUnitId, Math.Max(1, topic.RewardLevel), topic.Name));
            return rewards;
        }

        static string ResolveBallDisplayName(string itemId) => itemId switch
        {
            "ball_1" => "初级精灵球",
            "ball_2" => "高级精灵球",
            "ball_3" => "100%精灵球",
            "ball_4" => "VIP精灵球",
            _ => itemId
        };
    }
}
