using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public static class QuestService
    {
        public const string IntroSeenFlag = "taskpanelv2_intro_head_seen";

        public static OfficialQuestCatalog ParseCatalog(string json)
        {
            var catalog = JsonConvert.DeserializeObject<OfficialQuestCatalog>(json);
            if (catalog == null || catalog.Regions.Count == 0 || catalog.Quests.Count == 0)
                throw new JsonException("Invalid official-main-quests.json catalog.");
            return catalog;
        }

        public static QuestLayoutCatalog ParseLayout(string json)
        {
            var layout = JsonConvert.DeserializeObject<QuestLayoutCatalog>(json);
            if (layout == null || layout.Assets.Count == 0)
                throw new JsonException("Invalid quest-ui-1to1-layout.json.");
            return layout;
        }

        public static string QuestKey(int questId) => "tpv2_q_" + questId.ToString(CultureInfo.InvariantCulture);
        public static string SideQuestKey(int questId) => "side_q_" + questId.ToString(CultureInfo.InvariantCulture);
        public static string GlobalMilestoneFlag(int index) => "tpv2_gm_" + index.ToString(CultureInfo.InvariantCulture);
        public static string RegionMilestoneFlag(int regionId, int index) => $"tpv2_rm_{regionId}_{index}";

        public static bool IsQuestCompleted(PlayerSaveProfile save, int questId) =>
            save.MainQuest.CompletedQuestIds.Contains(QuestKey(questId));

        public static bool IsSideQuestCompleted(PlayerSaveProfile save, int questId) =>
            save.MainQuest.CompletedQuestIds.Contains(SideQuestKey(questId));

        public static int GetBlockingSidePrerequisiteId(PlayerSaveProfile save, OfficialQuestCatalog catalog, StoryIndexItem item)
        {
            if (item == null) return -1;
            if (IsSideQuestCompleted(save, item.Id)) return 0;
            if (item.Prerequisites == null) return 0;
            foreach (int req in item.Prerequisites)
            {
                if (req <= 1) continue;
                bool isMainReq = catalog != null && catalog.Quests.Any(q => q.Id == req);
                bool done = isMainReq ? IsQuestCompleted(save, req) : IsSideQuestCompleted(save, req);
                if (!done) return req;
            }
            return 0;
        }

        public static QuestStatus GetSideQuestStatus(PlayerSaveProfile save, OfficialQuestCatalog catalog, StoryIndexItem item)
        {
            if (item == null) return QuestStatus.Locked;
            if (IsSideQuestCompleted(save, item.Id)) return QuestStatus.Completed;
            return GetBlockingSidePrerequisiteId(save, catalog, item) > 0 ? QuestStatus.Locked : QuestStatus.Available;
        }

        public static List<OfficialRewardItem> BuildSideRewardDisplay() => new()
        {
            new() { Icon = "coin", Name = "金币", Amount = 1500, Quality = 4 },
            new() { Icon = "exp", Name = "经验果", Amount = 6, Quality = 1 }
        };

        public static List<RewardEntry> BuildSideRewardEntries() => new()
        {
            RewardEntry.Currency(CurrencyIds.Gold, 1500, "金币"),
            RewardEntry.Item("exp", 6, "经验果")
        };

        /// <summary>
        /// Completes a side/archive quest independently using `side_q_{id}` and `side_clear_{id}` flags,
        /// leaving mainline completion counters and milestones completely untouched.
        /// </summary>
        public static RewardGrantResult CompleteSideQuest(PlayerSaveProfile save, StoryIndexItem item,
            Func<int, int> resolvePetMaxHp = null,
            Func<IReadOnlyList<RewardEntry>, string, RewardGrantResult> grantRewards = null)
        {
            if (save == null || item == null) return new RewardGrantResult { AlreadyClaimed = true };
            string key = SideQuestKey(item.Id);
            if (!save.MainQuest.CompletedQuestIds.Contains(key))
            {
                save.MainQuest.CompletedQuestIds.Add(key);
                DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.Quest);
            }
            var entries = BuildSideRewardEntries();
            string flag = "side_clear_" + item.Id.ToString(CultureInfo.InvariantCulture);
            return grantRewards != null
                ? grantRewards(entries, flag)
                : RewardService.GrantRewards(save, entries, resolvePetMaxHp, flag);
        }

        public static int GetBlockingPrerequisiteId(PlayerSaveProfile save, OfficialQuestCatalog catalog, int questId)
        {
            if (IsQuestCompleted(save, questId)) return 0;
            var quest = catalog.Quests.Find(q => q.Id == questId);
            if (quest == null) return -1;
            if (catalog.AlwaysAvailable.Contains(questId)) return 0;

            foreach (int req in quest.Prerequisites)
            {
                if (req <= 1) continue; // Official task 1 (新手任务) is already complete once a save exists.
                if (!IsQuestCompleted(save, req)) return req;
            }

            // Chapter-internal linear progression: in linear chapters, each quest unlocks after the previous one.
            foreach (var region in catalog.Regions)
            {
                foreach (var scene in region.Scenes)
                {
                    foreach (var chapter in scene.Chapters)
                    {
                        if (!chapter.Linear) continue;
                        int idx = chapter.QuestIds.IndexOf(questId);
                        if (idx > 0)
                        {
                            int prevId = chapter.QuestIds[idx - 1];
                            if (!IsQuestCompleted(save, prevId)) return prevId;
                        }
                    }
                }
            }
            return 0;
        }

        public static QuestStatus GetQuestStatus(PlayerSaveProfile save, OfficialQuestCatalog catalog, int questId)
        {
            if (IsQuestCompleted(save, questId)) return QuestStatus.Completed;
            var quest = catalog.Quests.Find(q => q.Id == questId);
            if (quest == null) return QuestStatus.Locked;
            return GetBlockingPrerequisiteId(save, catalog, questId) > 0 ? QuestStatus.Locked : QuestStatus.Available;
        }

        public static OfficialRegionDef FindRegionForQuest(OfficialQuestCatalog catalog, int questId)
        {
            foreach (var region in catalog.Regions)
                foreach (var scene in region.Scenes)
                    foreach (var chapter in scene.Chapters)
                        if (chapter.QuestIds.Contains(questId))
                            return region;
            return null;
        }

        public static MainQuestRecommendation GetRecommendedNextQuest(PlayerSaveProfile save, OfficialQuestCatalog catalog)
        {
            // Phase 1: Official 「小五王故事」 13-quest core mainline chain
            if (catalog.Head.QuestIds.Count > 0)
            {
                int headDone = 0;
                int firstUnfinished = 0;
                int firstAvailable = 0;
                foreach (int qid in catalog.Head.QuestIds)
                {
                    if (IsQuestCompleted(save, qid))
                    {
                        headDone++;
                        continue;
                    }
                    if (firstUnfinished == 0) firstUnfinished = qid;
                    if (firstAvailable == 0 && GetQuestStatus(save, catalog, qid) == QuestStatus.Available)
                        firstAvailable = qid;
                }

                int pick = firstAvailable != 0 ? firstAvailable : firstUnfinished;
                if (pick != 0)
                {
                    var q = catalog.Quests.Find(x => x.Id == pick);
                    var r = FindRegionForQuest(catalog, pick);
                    if (q != null && r != null)
                        return new MainQuestRecommendation(r, q, true, headDone, catalog.Head.QuestIds.Count);
                }
            }

            // Phase 2: Walk regions -> scenes -> chapters in canonical order
            var global = GetGlobalStats(save, catalog);
            OfficialRegionDef fallbackRegion = null;
            OfficialQuestDef fallbackQuest = null;
            foreach (var region in catalog.Regions)
            {
                foreach (int qid in RegionQuestIds(region))
                {
                    if (IsQuestCompleted(save, qid)) continue;
                    var q = catalog.Quests.Find(x => x.Id == qid);
                    if (q == null) continue;
                    if (fallbackQuest == null) { fallbackRegion = region; fallbackQuest = q; }
                    if (GetQuestStatus(save, catalog, qid) == QuestStatus.Available)
                        return new MainQuestRecommendation(region, q, false, global.Completed, global.Total);
                }
            }
            return new MainQuestRecommendation(fallbackRegion, fallbackQuest, false, global.Completed, global.Total);
        }

        public static IEnumerable<int> RegionQuestIds(OfficialRegionDef region) =>
            region.Scenes.SelectMany(s => s.Chapters).SelectMany(c => c.QuestIds).Distinct();

        public static RegionQuestStats GetRegionStats(PlayerSaveProfile save, OfficialQuestCatalog catalog, int regionId)
        {
            var region = catalog.Regions.Find(r => r.Id == regionId);
            if (region == null) return default;
            int total = 0, completed = 0;
            foreach (int id in RegionQuestIds(region))
            {
                total++;
                if (IsQuestCompleted(save, id)) completed++;
            }
            return new RegionQuestStats(completed, total);
        }

        public static RegionQuestStats GetGlobalStats(PlayerSaveProfile save, OfficialQuestCatalog catalog)
        {
            int completed = 0;
            for (int i = 0; i < catalog.Quests.Count; i++)
                if (IsQuestCompleted(save, catalog.Quests[i].Id)) completed++;
            return new RegionQuestStats(completed, catalog.Quests.Count);
        }

        public static bool IsHeadStoryCompleted(PlayerSaveProfile save, OfficialQuestCatalog catalog) =>
            catalog.Head.QuestIds.Count > 0 && catalog.Head.QuestIds.All(id => IsQuestCompleted(save, id));

        public static bool HasSeenIntroMovie(PlayerSaveProfile save) =>
            save.HasClaimedReward(IntroSeenFlag);

        public static void MarkIntroMovieSeen(PlayerSaveProfile save)
        {
            if (!save.HasClaimedReward(IntroSeenFlag))
                save.ClaimedRewardFlags.Add(IntroSeenFlag);
        }

        public static List<RewardEntry> BuildRewardEntries(OfficialQuestDef quest)
        {
            var list = new List<RewardEntry>();
            if (quest.Rewards.Count > 0)
            {
                foreach (var r in quest.Rewards)
                {
                    if (r.Icon == "coin")
                        list.Add(RewardEntry.Currency(CurrencyIds.Gold, Math.Max(1, r.Amount), r.Name));
                    else
                        list.Add(RewardEntry.Item(string.IsNullOrEmpty(r.Icon) ? r.Name : r.Icon, Math.Max(1, r.Amount), r.Name));
                }
                return list;
            }
            list.Add(RewardEntry.Currency(CurrencyIds.Gold, 2000, "金币"));
            list.Add(RewardEntry.Item("exp", 10, "经验果"));
            return list;
        }

        public static RewardGrantResult CompleteQuest(PlayerSaveProfile save, OfficialQuestCatalog catalog, int questId,
            Func<int, int> resolvePetMaxHp = null,
            Func<IReadOnlyList<RewardEntry>, string, RewardGrantResult> grantRewards = null)
        {
            var quest = catalog.Quests.Find(q => q.Id == questId);
            if (quest == null) return new RewardGrantResult { AlreadyClaimed = true };

            string key = QuestKey(questId);
            if (save.MarkQuestCompleted(key, nextSummary: $"已完成 · {quest.Name}"))
                DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.Quest);
            var entries = BuildRewardEntries(quest);
            string flag = "tpv2_clear_" + questId.ToString(CultureInfo.InvariantCulture);
            return grantRewards != null
                ? grantRewards(entries, flag)
                : RewardService.GrantRewards(save, entries, resolvePetMaxHp, flag);
        }

        public static bool CanClaimGlobalMilestone(PlayerSaveProfile save, OfficialQuestCatalog catalog, int index) =>
            index >= 0 && index < catalog.GlobalMilestones.Count
            && GetGlobalStats(save, catalog).Completed >= catalog.GlobalMilestones[index]
            && !save.HasClaimedReward(GlobalMilestoneFlag(index));

        public static RewardGrantResult ClaimGlobalMilestone(PlayerSaveProfile save, OfficialQuestCatalog catalog, int index,
            Func<IReadOnlyList<RewardEntry>, string, RewardGrantResult> grantRewards = null)
        {
            if (!CanClaimGlobalMilestone(save, catalog, index)) return null;
            string label = index < catalog.GlobalRewardLabels.Count ? catalog.GlobalRewardLabels[index] : $"全局里程碑奖励{index + 1}";
            var entries = new List<RewardEntry>
            {
                RewardEntry.Item($"global_medal_{index}", 1, label),
                RewardEntry.Currency(CurrencyIds.Gold, (index + 1) * 10000, "金币")
            };
            string flag = GlobalMilestoneFlag(index);
            return grantRewards != null ? grantRewards(entries, flag) : RewardService.GrantRewards(save, entries, claimFlagId: flag);
        }

        public static bool CanClaimRegionMilestone(PlayerSaveProfile save, OfficialQuestCatalog catalog, int regionId, int index)
        {
            var region = catalog.Regions.Find(r => r.Id == regionId);
            return region != null && index >= 0 && index < region.Milestones.Count
                && GetRegionStats(save, catalog, regionId).Completed >= region.Milestones[index]
                && !save.HasClaimedReward(RegionMilestoneFlag(regionId, index));
        }

        public static RewardGrantResult ClaimRegionMilestone(PlayerSaveProfile save, OfficialQuestCatalog catalog, int regionId, int index,
            Func<IReadOnlyList<RewardEntry>, string, RewardGrantResult> grantRewards = null)
        {
            if (!CanClaimRegionMilestone(save, catalog, regionId, index)) return null;
            var region = catalog.Regions.Find(r => r.Id == regionId);
            string label = index < region.RewardLabels.Count ? region.RewardLabels[index].Trim() : $"{region.Name}剧情奖励";
            var entries = new List<RewardEntry>
            {
                RewardEntry.Item($"region_gift_{regionId}_{index}", 2, label)
            };
            string flag = RegionMilestoneFlag(regionId, index);
            return grantRewards != null ? grantRewards(entries, flag) : RewardService.GrantRewards(save, entries, claimFlagId: flag);
        }

        public static long GetOwnedCount(PlayerSaveProfile save, string assetId, bool isCurrency)
        {
            if (isCurrency) return save.GetCurrency(assetId);
            return save.GetItemCount(assetId);
        }
    }
}
