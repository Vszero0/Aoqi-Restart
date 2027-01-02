using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public enum DailyTaskKind
    {
        Login = 0,
        BattleWin = 1,
        Capture = 2,
        Minigame = 3,
        Challenge = 4,
        StyleOrBlindBox = 5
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

        internal void Normalize()
        {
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
        public int DiamondsGranted { get; set; }
        public int ActivePointsGranted { get; set; }
        public string Message { get; set; } = "";
    }

    /// <summary>
    /// Classic single-player 「钻石任务」 service: tracks daily gameplay milestones
    /// (login, first battle victory, first wild capture, minigame, boss/KingRoad challenge,
    /// wardrobe/blind-box styling) and grants sustainable daily + weekly Diamonds.
    /// Resets cleanly at local 00:00 (weekly chest every Monday 00:00).
    /// </summary>
    public static class DailyDiamondTaskService
    {
        public const int MaxDailyActiveCap = 100;
        public const int WeeklyChestRequiredPoints = 350;
        public const int WeeklyChestDiamondReward = 200;

        public static readonly DailyTaskDef[] Tasks =
        {
            new("daily_login", DailyTaskKind.Login, "每日奥奇报到", "今天登录奥奇世界，开启冒险旅程", 1, 20, 10, ""),
            new("daily_battle_win", DailyTaskKind.BattleWin, "每日战斗首胜", "在任意正式战斗中取得 1 场胜利", 1, 25, 10, "kingroad"),
            new("daily_capture", DailyTaskKind.Capture, "每日首次捕捉", "在野外成功捕捉 1 只野生精灵", 1, 25, 10, "wild"),
            new("daily_minigame", DailyTaskKind.Minigame, "每日趣味小游戏", "在星树禁地游玩 1 局【小不试炼】", 1, 20, 10, "littlestrong"),
            new("daily_challenge", DailyTaskKind.Challenge, "每日强者试炼", "通关 1 场【王者之路】或【五王试炼】", 1, 25, 10, "kingroad"),
            new("daily_style", DailyTaskKind.StyleOrBlindBox, "每日潮流穿搭", "更换 1 次装扮或开启 1 次【潮流盲盒】", 1, 15, 0, "blindbox"),
        };

        // 4 daily vertical milestones (bottom -> top) matching official sst_main track: 20+30+40+50 = 140 Diamonds/day (+50 direct = 190/day!)
        public static readonly DailyDiamondMilestoneDef[] DailyMilestones =
        {
            new(0, 25, 20, "25 活跃"),
            new(1, 50, 30, "50 活跃"),
            new(2, 75, 40, "75 活跃"),
            new(3, 100, 50, "100 活跃"),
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

        public static DailyDiamondTaskSaveData EnsureCurrentPeriod(PlayerSaveProfile save, DateTime? nowOverride = null)
        {
            if (save == null) return null;
            save.DailyDiamondTask ??= new DailyDiamondTaskSaveData();
            var data = save.DailyDiamondTask;
            data.Normalize();

            var now = nowOverride ?? DateTime.Now;
            string today = LocalDateKey(now);
            string week = LocalWeekKey(now);

            if (!string.Equals(data.LastResetDate, today, StringComparison.Ordinal))
            {
                data.LastResetDate = today;
                data.DailyActivePoints = 0;
                data.TaskProgress.Clear();
                data.ClaimedTaskIds.Clear();
                data.ClaimedDailyMilestones.Clear();
            }

            if (!string.Equals(data.LastWeekKey, week, StringComparison.Ordinal))
            {
                data.LastWeekKey = week;
                data.WeeklyActivePoints = 0;
                data.ClaimedWeeklyChest = false;
            }

            // Daily login auto-completes once the player enters today's session
            if (GetProgress(data, "daily_login") < 1)
                data.TaskProgress["daily_login"] = 1;

            return data;
        }

        public static int GetProgress(DailyDiamondTaskSaveData data, string taskId) =>
            data?.TaskProgress != null && data.TaskProgress.TryGetValue(taskId, out int v) ? Math.Max(0, v) : 0;

        public static bool IsTaskCompleted(DailyDiamondTaskSaveData data, DailyTaskDef def) =>
            def != null && GetProgress(data, def.Id) >= def.TargetCount;

        public static bool IsTaskClaimed(DailyDiamondTaskSaveData data, string taskId) =>
            data?.ClaimedTaskIds != null && data.ClaimedTaskIds.Contains(taskId);

        public static bool RecordEvent(PlayerSaveProfile save, DailyTaskKind kind, int delta = 1, DateTime? nowOverride = null)
        {
            if (save == null || delta <= 0) return false;
            var data = EnsureCurrentPeriod(save, nowOverride);
            bool changed = false;
            foreach (var def in Tasks)
            {
                if (def.Kind != kind) continue;
                int cur = GetProgress(data, def.Id);
                int next = Math.Min(def.TargetCount, cur + delta);
                if (next != cur)
                {
                    data.TaskProgress[def.Id] = next;
                    changed = true;
                }
            }
            return changed;
        }

        public static DailyTaskClaimResult ClaimTask(PlayerSaveProfile save, string taskId, DateTime? nowOverride = null)
        {
            var data = EnsureCurrentPeriod(save, nowOverride);
            var def = Tasks.FirstOrDefault(t => string.Equals(t.Id, taskId, StringComparison.Ordinal));
            if (data == null || def == null)
                return new DailyTaskClaimResult { Success = false, Message = "未找到对应钻石任务。" };
            if (IsTaskClaimed(data, def.Id))
                return new DailyTaskClaimResult { Success = false, Message = "今日该任务奖励已经领取过了。" };
            if (!IsTaskCompleted(data, def))
                return new DailyTaskClaimResult { Success = false, Message = $"尚未达成【{def.Title}】目标。" };

            data.ClaimedTaskIds.Add(def.Id);
            data.DailyActivePoints += def.ActivePoints;
            data.WeeklyActivePoints += def.ActivePoints;
            if (def.DirectDiamonds > 0)
                save.AddCurrency(CurrencyIds.Diamond, def.DirectDiamonds);

            string rewardText = def.DirectDiamonds > 0
                ? $"活跃度 +{def.ActivePoints}、钻石 +{def.DirectDiamonds}"
                : $"活跃度 +{def.ActivePoints}";
            return new DailyTaskClaimResult
            {
                Success = true,
                ActivePointsGranted = def.ActivePoints,
                DiamondsGranted = def.DirectDiamonds,
                Message = $"完成【{def.Title}】！获得 {rewardText}。"
            };
        }

        public static DailyTaskClaimResult ClaimDailyMilestone(PlayerSaveProfile save, int milestoneIndex, DateTime? nowOverride = null)
        {
            var data = EnsureCurrentPeriod(save, nowOverride);
            if (data == null || milestoneIndex < 0 || milestoneIndex >= DailyMilestones.Length)
                return new DailyTaskClaimResult { Success = false, Message = "无效的活跃度宝箱档位。" };
            var def = DailyMilestones[milestoneIndex];
            if (data.ClaimedDailyMilestones.Contains(milestoneIndex))
                return new DailyTaskClaimResult { Success = false, Message = "今日该活跃度宝箱已领取。" };
            if (data.DailyActivePoints < def.RequiredPoints)
                return new DailyTaskClaimResult { Success = false, Message = $"今日活跃度需达到 {def.RequiredPoints} 才可开启（当前 {data.DailyActivePoints}）。" };

            data.ClaimedDailyMilestones.Add(milestoneIndex);
            data.ClaimedDailyMilestones.Sort();
            save.AddCurrency(CurrencyIds.Diamond, def.DiamondReward);
            return new DailyTaskClaimResult
            {
                Success = true,
                DiamondsGranted = def.DiamondReward,
                Message = $"开启 {def.RequiredPoints} 活跃度钻石宝箱！获得钻石 ×{def.DiamondReward}。"
            };
        }

        public static DailyTaskClaimResult ClaimWeeklyChest(PlayerSaveProfile save, DateTime? nowOverride = null)
        {
            var data = EnsureCurrentPeriod(save, nowOverride);
            if (data == null)
                return new DailyTaskClaimResult { Success = false, Message = "存档未就绪。" };
            if (data.ClaimedWeeklyChest)
                return new DailyTaskClaimResult { Success = false, Message = "本周钻石大宝箱已领取，下周一 00:00 重置。" };
            if (data.WeeklyActivePoints < WeeklyChestRequiredPoints)
                return new DailyTaskClaimResult { Success = false, Message = $"本周累计活跃度需达到 {WeeklyChestRequiredPoints}（当前 {data.WeeklyActivePoints}）。" };

            data.ClaimedWeeklyChest = true;
            save.AddCurrency(CurrencyIds.Diamond, WeeklyChestDiamondReward);
            return new DailyTaskClaimResult
            {
                Success = true,
                DiamondsGranted = WeeklyChestDiamondReward,
                Message = $"开启本周钻石大宝箱！获得钻石 ×{WeeklyChestDiamondReward}。"
            };
        }

        public static int CountClaimable(PlayerSaveProfile save, DateTime? nowOverride = null)
        {
            var data = EnsureCurrentPeriod(save, nowOverride);
            if (data == null) return 0;
            int count = 0;
            foreach (var def in Tasks)
                if (IsTaskCompleted(data, def) && !IsTaskClaimed(data, def.Id)) count++;
            foreach (var ms in DailyMilestones)
                if (data.DailyActivePoints >= ms.RequiredPoints && !data.ClaimedDailyMilestones.Contains(ms.Index)) count++;
            if (!data.ClaimedWeeklyChest && data.WeeklyActivePoints >= WeeklyChestRequiredPoints) count++;
            return count;
        }
    }
}
