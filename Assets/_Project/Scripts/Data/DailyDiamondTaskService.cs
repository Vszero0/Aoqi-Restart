using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public enum DailyTaskKind
    {
        Login, Battle, Capture, Minigame, Style, Mount, Qiqi, Follow, LevelUp, Quest,
        TalkDing, TalkDragon, Visit, Swim
    }

    public sealed class DailyTaskDef
    {
        public string Id { get; }
        public DailyTaskKind Kind { get; }
        public string Title { get; }
        public string Description { get; }
        public int TargetCount { get; }
        public int ActivePoints { get; }
        public int DirectDiamonds { get; }
        public string GoAction { get; }

        public DailyTaskDef(string id, DailyTaskKind kind, string title, string description,
            int targetCount, int activePoints, int directDiamonds, string goAction)
        {
            Id = id;
            Kind = kind;
            Title = title;
            Description = description;
            TargetCount = Math.Max(1, targetCount);
            ActivePoints = Math.Max(0, activePoints);
            DirectDiamonds = Math.Max(0, directDiamonds);
            GoAction = goAction ?? "";
        }
    }

    public sealed class DailyDiamondMilestoneDef
    {
        public int Index { get; }
        public int RequiredPoints { get; }
        public int DiamondReward { get; }
        public string Label { get; }

        public DailyDiamondMilestoneDef(int index, int requiredPoints, int diamondReward, string label)
        {
            Index = index;
            RequiredPoints = requiredPoints;
            DiamondReward = diamondReward;
            Label = label;
        }
    }

    [Serializable]
    public sealed class DailyDiamondTaskSaveData
    {
        [JsonProperty("lastResetDate")] public string LastResetDate { get; set; } = "";
        [JsonProperty("lastWeekKey")] public string LastWeekKey { get; set; } = "";
        [JsonProperty("dailyActivePoints")] public int DailyActivePoints { get; set; }
        [JsonProperty("weeklyActivePoints")] public int WeeklyActivePoints { get; set; }
        [JsonProperty("taskProgress")] public Dictionary<string, int> TaskProgress { get; set; } = new(StringComparer.Ordinal);
        [JsonProperty("claimedTaskIds")] public List<string> ClaimedTaskIds { get; set; } = new();
        [JsonProperty("claimedDailyMilestones")] public List<int> ClaimedDailyMilestones { get; set; } = new();
        [JsonProperty("claimedWeeklyChest")] public bool ClaimedWeeklyChest { get; set; }

        [JsonProperty("todayIds")] public List<string> TodayIds { get; set; } = new();
        [JsonProperty("replaced")] public bool Replaced { get; set; }
        [JsonProperty("pendingWeeks")] public List<string> PendingWeeks { get; set; } = new();
        [JsonProperty("makeupDiamonds")] public int MakeupDiamonds { get; set; }
        [JsonIgnore] public OfficialQuestCatalog Quests;
        [JsonIgnore] public CultivationV1Catalog Cultivation;
        [JsonIgnore] public bool SwimmingAvailable;

        internal void Normalize()
        {
            TodayIds ??= new();
            PendingWeeks ??= new();
            TaskProgress ??= new Dictionary<string, int>(StringComparer.Ordinal);
            ClaimedTaskIds = ClaimedTaskIds?.Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal).ToList() ?? new();
            ClaimedDailyMilestones = ClaimedDailyMilestones?.Where(i => i >= 0 && i < DailyDiamondTaskService.DailyMilestones.Length).Distinct().OrderBy(i => i).ToList() ?? new();
            if (DailyActivePoints < 0) DailyActivePoints = 0;
            if (WeeklyActivePoints < 0) WeeklyActivePoints = 0;
        }
    }

    public sealed class DailyTaskClaimResult
    {
        public bool Success { get; set; }
        public int Bonus { get; set; }
        public RewardGrantResult Supplies { get; set; }
        public int DiamondsGranted { get; set; }
        public int ActivePointsGranted { get; set; }
        public string Message { get; set; } = "";
    }

    public static class DailyDiamondTaskService
    {
        public const int MaxDailyActiveCap = 100;
        public const int WeeklyChestRequiredPoints = 300;
        public const int WeeklyChestDiamondReward = 200;
        public static readonly IReadOnlyList<int> BonusTiers = Array.AsReadOnly(new[] { 24, 48, 66, 99 });
        public const int BoardSize = 6;
        public const int TaskPoints = 20, TaskDiamonds = 10;
        const int FixedCount = 2;

        static DailyTaskDef Task(string id, DailyTaskKind kind, string title, string description, string action) =>
            new("daily_" + id, kind, title, description, 1, TaskPoints, TaskDiamonds, action);

        static readonly DailyTaskDef[] Catalog =
        {
            Task("login", DailyTaskKind.Login, "每日报到", "登录奥奇世界", ""),
            Task("battle", DailyTaskKind.Battle, "实战热身", "完成1场战斗，胜负均可", "wild"),
            Task("capture", DailyTaskKind.Capture, "野外邂逅", "成功捕捉 1 只野生精灵", "wild"),
            Task("minigame", DailyTaskKind.Minigame, "趣味小游戏", "完整游玩 1 局小游戏", "littlestrong"),
            Task("style", DailyTaskKind.Style, "潮流穿搭", "更换 1 次人物装扮", "card"),
            Task("mount", DailyTaskKind.Mount, "骑乘出游", "骑上 1 次坐骑", "card"),
            Task("qiqi", DailyTaskKind.Qiqi, "奇奇变身", "切换 1 次奇奇形态", "card"),
            Task("follow", DailyTaskKind.Follow, "结伴同行", "让 1 只精灵跟随自己", "bag"),
            Task("level", DailyTaskKind.LevelUp, "伙伴成长", "让任意精灵提升 1 级", "bag"),
            Task("quest", DailyTaskKind.Quest, "冒险委托", "完成 1 个剧情或支线任务", "quest"),
            Task("ding", DailyTaskKind.TalkDing, "广场问候", "与奥奇广场的叮叮交谈", "map:aoqi_square"),
            Task("dragon", DailyTaskKind.TalkDragon, "拜访龙迪", "与星神馆的龙迪交谈", "map:stargod_hall"),
            Task("visit", DailyTaskKind.Visit, "医院探访", "前往精灵医院 1 次", "map:pet_hospital"),
            Task("swim", DailyTaskKind.Swim, "畅游海岸", "带跟随精灵在黄金海岸游泳", "map:goldenbeach")
        };
        static readonly Dictionary<string, DailyTaskDef> ById = Catalog.ToDictionary(t => t.Id);
        public static readonly DailyDiamondMilestoneDef[] DailyMilestones =
        {
            new(0, 20, 10, "20 活跃"),
            new(1, 40, 10, "40 活跃"),
            new(2, 80, 20, "80 活跃"),
            new(3, 100, 30, "100 活跃")
        };

        public static string LocalDateKey(DateTime localNow) =>
            localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public static string LocalWeekKey(DateTime localNow)
        {
            var cal = CultureInfo.InvariantCulture.Calendar;
            int day = (int)cal.GetDayOfWeek(localNow);
            // Shift to Thursday of current ISO week so year boundaries stay consistent
            var thursday = localNow.Date.AddDays(day == 0 ? -3 : 4 - day);
            int week = cal.GetWeekOfYear(thursday, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
            return $"{thursday.Year:D4}-W{week:D2}";
        }

        // Use a stable seed independent of runtime string hashing and Unity's global RNG.
        static uint Seed(PlayerSaveProfile save, string key)
        {
            uint value = 2166136261;
            foreach (char c in save.CreatedUtc + "/" + save.SlotIndex + "/" + key)
                value = unchecked((value ^ c) * 16777619);
            return value == 0 ? 1 : value;
        }

        static int Roll(ref uint seed, int limit)
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return (int)(seed % limit);
        }

        static bool Available(PlayerSaveProfile save, DailyTaskKind kind)
        {
            var d = save.DailyDiamondTask;
            return kind switch
            {
                DailyTaskKind.Style => save.Paperdoll?.UnlockedClothIds?.Count > 0,
                DailyTaskKind.Mount => save.Paperdoll?.UnlockedMountSkinIds?.Count > 0,
                DailyTaskKind.Qiqi => save.Paperdoll?.UnlockedQiqiIds?.Count > 1,
                DailyTaskKind.Follow => save.OwnedPets.Any(p => p != null && PlayerSaveProfile.IsActiveBagZone(p.StorageZone)),
                DailyTaskKind.LevelUp => d.Cultivation != null && save.OwnedPets.Any(p => p != null && p.StorageZone != PetStorageZone.Released &&
                    d.Cultivation.Pets.TryGetValue(p.UnitId, out var pet) && p.Level < pet.MaxLevel),
                DailyTaskKind.Quest => d.Quests?.Quests.Any(q =>
                    QuestService.GetQuestStatus(save, d.Quests, q.Id) == QuestStatus.Available) == true,
                DailyTaskKind.Swim => d.SwimmingAvailable && save.OwnedPets.Any(p => p != null && p.StorageZone != PetStorageZone.Released),
                DailyTaskKind.Visit => save.CurrentMapId != "pet_hospital",
                _ => true
            };
        }

        static string Group(DailyTaskDef def) => def.Kind switch
        {
            DailyTaskKind.TalkDragon or DailyTaskKind.TalkDing => "npc",
            _ => def.GoAction
        };

        static string Pick(PlayerSaveProfile save, List<string> chosen, List<string> previous, ref uint seed)
        {
            var groups = new HashSet<string>(chosen.Skip(FixedCount).Select(id => Group(ById[id])));
            var choices = Catalog.Skip(FixedCount).Where(t => !chosen.Contains(t.Id) && Available(save, t.Kind))
                .GroupBy(t => (groups.Contains(Group(t)) ? 2 : 0) + (previous.Contains(t.Id) ? 1 : 0))
                .OrderBy(g => g.Key).FirstOrDefault()?.ToArray();
            return choices == null ? null : choices[Roll(ref seed, choices.Length)].Id;
        }

        static void Generate(PlayerSaveProfile save, DailyDiamondTaskSaveData d)
        {
            var previous = d.TodayIds;
            var ids = Catalog.Take(FixedCount).Select(t => t.Id).ToList();
            uint seed = Seed(save, "daily/" + d.LastResetDate);
            while (ids.Count < BoardSize)
            {
                var next = Pick(save, ids, previous, ref seed);
                if (next == null) break;
                ids.Add(next);
            }
            d.TodayIds = ids;
            d.Replaced = false;
            d.TaskProgress["daily_login"] = 1;
        }

        public static IEnumerable<DailyTaskDef> Today(DailyDiamondTaskSaveData d) =>
            d.TodayIds.Select(id => ById[id]);

        public static bool TryReplace(PlayerSaveProfile save, string id, DateTime? nowOverride = null)
        {
            var d = EnsureCurrentPeriod(save, nowOverride);
            if (d == null || d.Replaced || d.TodayIds.IndexOf(id) < FixedCount ||
                IsTaskCompleted(d, ById[id]) || IsTaskClaimed(d, id)) return false;
            uint seed = Seed(save, "swap/" + d.LastResetDate);
            string next = Pick(save, d.TodayIds, new List<string>(), ref seed);
            if (next == null) return false;
            d.TodayIds[d.TodayIds.IndexOf(id)] = next;
            d.Replaced = true;
            return true;
        }

        public static DailyDiamondTaskSaveData EnsureCurrentPeriod(PlayerSaveProfile save, DateTime? nowOverride = null)
        {
            if (save == null) return null;
            var d = save.DailyDiamondTask ??= new();
            var now = nowOverride ?? DateTime.Now;
            string date = LocalDateKey(now);
            if (d.LastResetDate == date && d.TodayIds?.Count == BoardSize && d.TodayIds.All(ById.ContainsKey)) return d;
            d.Normalize();
            string week = LocalWeekKey(now);
            bool newDay = d.LastResetDate != date;
            // Settle the last played day into its own week, including Sunday. Never simulate missed days.
            if (!string.IsNullOrEmpty(d.LastResetDate) && d.TodayIds.Count == 0)
                MigrateLegacy(save, d, newDay);
            if (newDay)
            {
                if (d.TodayIds.Count > 0) d.MakeupDiamonds += Collect(save, d).DiamondsGranted;
                d.TaskProgress.Clear();
                d.ClaimedTaskIds.Clear();
                d.ClaimedDailyMilestones.Clear();
                d.DailyActivePoints = 0;
                d.LastResetDate = date;
            }
            if (d.LastWeekKey != week)
            {
                if (!string.IsNullOrEmpty(d.LastWeekKey) && CurrentChestReady(d) && !d.PendingWeeks.Contains(d.LastWeekKey))
                    d.PendingWeeks.Add(d.LastWeekKey);
                d.LastWeekKey = week;
                d.WeeklyActivePoints = 0;
                d.ClaimedWeeklyChest = false;
            }
            Generate(save, d);
            return d;
        }

        // Preserve earned payouts on upgrading a save with the old six fixed missions.
        static void MigrateLegacy(PlayerSaveProfile save, DailyDiamondTaskSaveData d, bool newDay)
        {
            string[] ids = { "daily_login", "daily_battle_win", "daily_capture", "daily_minigame", "daily_challenge", "daily_style" };
            int[] points = { 20, 25, 25, 20, 25, 15 };
            int amount = 0;
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                if (GetProgress(d, id) == 0 || d.ClaimedTaskIds.Contains(id)) continue;
                d.ClaimedTaskIds.Add(id);
                d.DailyActivePoints += points[i];
                d.WeeklyActivePoints += points[i];
                if (i != 5) amount += 10;
            }
            for (int i = 0; i < 4; i++)
                if (d.DailyActivePoints >= (i + 1) * 25 && !d.ClaimedDailyMilestones.Contains(i))
                {
                    d.ClaimedDailyMilestones.Add(i);
                    amount += 20 + i * 10;
                }
            if (!newDay && d.ClaimedTaskIds.Contains("daily_battle_win"))
            {
                d.ClaimedTaskIds.Add("daily_battle");
                d.TaskProgress["daily_battle"] = 1;
            }
            d.DailyActivePoints = Math.Min(MaxDailyActiveCap, d.DailyActivePoints);
            if (amount > 0) save.AddCurrency(CurrencyIds.Diamond, amount);
            d.MakeupDiamonds += amount;
        }

        public static int GetProgress(DailyDiamondTaskSaveData data, string taskId) =>
            data != null && data.TaskProgress.TryGetValue(taskId, out int value) ? value : 0;
        public static bool IsTaskCompleted(DailyDiamondTaskSaveData data, DailyTaskDef def) =>
            GetProgress(data, def.Id) >= def.TargetCount;
        public static bool IsTaskClaimed(DailyDiamondTaskSaveData data, string taskId) =>
            data?.ClaimedTaskIds.Contains(taskId) == true;

        public static bool RecordEvent(PlayerSaveProfile save, DailyTaskKind kind, int delta = 1, DateTime? nowOverride = null)
        {
            if (save == null || delta <= 0) return false;
            var d = EnsureCurrentPeriod(save, nowOverride);
            var def = Today(d).FirstOrDefault(t => t.Kind == kind);
            if (def == null || IsTaskCompleted(d, def)) return false;
            d.TaskProgress[def.Id] = Math.Min(def.TargetCount, GetProgress(d, def.Id) + delta);
            return true;
        }

        static DailyTaskClaimResult Collect(PlayerSaveProfile save, DailyDiamondTaskSaveData d,
            string taskId = null, int? milestone = null)
        {
            var result = new DailyTaskClaimResult { Message = "暂无可领取的奖励" };
            if (d == null) return result;
            if (!milestone.HasValue)
                foreach (var task in Today(d))
                {
                    if ((taskId != null && task.Id != taskId) || !IsTaskCompleted(d, task) || IsTaskClaimed(d, task.Id)) continue;
                    d.ClaimedTaskIds.Add(task.Id);
                    int points = Math.Min(task.ActivePoints, MaxDailyActiveCap - d.DailyActivePoints);
                    d.DailyActivePoints += points;
                    d.WeeklyActivePoints += points;
                    result.ActivePointsGranted += points;
                    result.DiamondsGranted += task.DirectDiamonds;
                }
            if (taskId == null)
                foreach (var m in DailyMilestones)
                {
                    if ((milestone.HasValue && milestone.Value != m.Index) || d.DailyActivePoints < m.RequiredPoints ||
                        d.ClaimedDailyMilestones.Contains(m.Index)) continue;
                    d.ClaimedDailyMilestones.Add(m.Index);
                    result.DiamondsGranted += m.DiamondReward;
                }
            if (result.DiamondsGranted == 0) return result;
            save.AddCurrency(CurrencyIds.Diamond, result.DiamondsGranted);
            result.Success = true;
            result.Message = $"钻石 +{result.DiamondsGranted}";
            return result;
        }

        public static DailyTaskClaimResult ClaimTask(PlayerSaveProfile save, string taskId, DateTime? nowOverride = null) =>
            Collect(save, EnsureCurrentPeriod(save, nowOverride), taskId ?? "");
        public static DailyTaskClaimResult ClaimDailyMilestone(PlayerSaveProfile save, int milestoneIndex, DateTime? nowOverride = null) =>
            Collect(save, EnsureCurrentPeriod(save, nowOverride), milestone: milestoneIndex);
        public static DailyTaskClaimResult ClaimAll(PlayerSaveProfile save, DateTime? nowOverride = null) =>
            Collect(save, EnsureCurrentPeriod(save, nowOverride));

        static bool CurrentChestReady(DailyDiamondTaskSaveData d) =>
            !d.ClaimedWeeklyChest && d.WeeklyActivePoints >= WeeklyChestRequiredPoints;

        public static DailyTaskClaimResult ClaimWeeklyChest(PlayerSaveProfile save, DateTime? nowOverride = null)
        {
            var d = EnsureCurrentPeriod(save, nowOverride);
            if (d == null || (d.PendingWeeks.Count == 0 && !CurrentChestReady(d)))
                return new DailyTaskClaimResult { Message = "暂无可开启的周宝箱" };
            bool backlog = d.PendingWeeks.Count > 0;
            string week = backlog ? d.PendingWeeks[0] : d.LastWeekKey;
            uint seed = Seed(save, "weekly/" + week);
            int roll = Roll(ref seed, 100);
            int bonus = BonusTiers[roll < 40 ? 0 : roll < 75 ? 1 : roll < 95 ? 2 : 3];
            var pool = new List<RewardEntry>
            {
                RewardEntry.Item("6", 3, "大经验果"),
                RewardEntry.Item("ball_2", 3, "高级精灵球"),
                RewardEntry.Item("1098", 1, "潜能果"),
                RewardEntry.Currency(CurrencyIds.Gold, 1500, "金币")
            };
            var supplies = new List<RewardEntry>();
            int count = 1 + Roll(ref seed, 2);
            for (int i = 0; i < count; i++)
            {
                int index = Roll(ref seed, pool.Count);
                supplies.Add(pool[index]);
                pool.RemoveAt(index);
            }
            if (backlog) d.PendingWeeks.RemoveAt(0);
            else d.ClaimedWeeklyChest = true;
            int total = WeeklyChestDiamondReward + bonus;
            save.AddCurrency(CurrencyIds.Diamond, total);
            return new DailyTaskClaimResult
            {
                Success = true, DiamondsGranted = total, Bonus = bonus,
                Supplies = RewardService.GrantRewards(save, supplies), Message = $"钻石 +{total}"
            };
        }

        public static int DailyClaimable(DailyDiamondTaskSaveData d) =>
            Today(d).Count(t => IsTaskCompleted(d, t) && !IsTaskClaimed(d, t.Id)) +
            DailyMilestones.Count(m => d.DailyActivePoints >= m.RequiredPoints && !d.ClaimedDailyMilestones.Contains(m.Index));

        public static int CountClaimable(PlayerSaveProfile save, DateTime? nowOverride = null)
        {
            var d = EnsureCurrentPeriod(save, nowOverride);
            return d == null ? 0 : DailyClaimable(d) + d.PendingWeeks.Count + (CurrentChestReady(d) ? 1 : 0);
        }
    }
}
