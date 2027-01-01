using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    [Serializable]
    public sealed class AdventureRecord
    {
        [JsonProperty("playedSeconds")] public double PlayedSeconds;
        [JsonProperty("battleWins")] public int BattleWins;
        [JsonProperty("peakPower")] public int PeakPower;
        [JsonProperty("titles")] public List<string> Titles = new() { "rookie" };
        [JsonProperty("activeTitle")] public string ActiveTitle = "rookie";

        [JsonProperty("legacyWinsChecked")] bool legacyWinsChecked;

        // Frozen IDs from the pre-counter releases. A clear proves at most one win here.
        // Other clear flags also represent minigames, scripted duels and sandbox runs.
        static readonly HashSet<string> LegacyBattles = new(StringComparer.Ordinal)
        {
            "prologue_battle_1", "prologue_battle_2", "prologue_rematch",
            "wild_yiyeshou", "wild_fendudu", "wild_yayaguan", "wild_xiaoguobao", "wild_xiaotuzhu",
            "wild_ssf_xiexiaoxing", "wild_ssf_xiaowandou", "wild_ssf_fendudu", "wild_ssf_xiexiaoxing2",
            "wild_fsg_xiaoraoshe", "wild_fsg_linger", "wild_fsg_xiaoraoshe2", "wild_fsg_linger2",
            "quest_4_4", "quest_5_5", "quest_5_6", "quest_49_25", "quest_51_26", "quest_51_27",
            "quest_54_28", "quest_123_42", "quest_130_43", "quest_153_49", "quest_155_50",
            "quest_281_69", "quest_289_74", "quest_292_75", "quest_371_80", "quest_465_94",
            "xiuertest_f0_G", "xiuertest_f1_P", "xiuertest_f2_D", "xiuertest_f3_S",
            "xiuertest_f4_M", "xiuertest_f5_C", "xiuertest_f6_E"
        };

        public static readonly (string Id, string Name, string Requirement)[] TitleList =
        {
            ("rookie", "初来奥奇", "开启一段冒险"),
            ("graduate", "乐飞的好学生", "完成序章"),
            ("explorer", "奥奇漫游者", "累计游戏 1 小时"),
            ("fighter", "初露锋芒", "累计获得 10 场胜利"),
            ("collector", "精灵收藏家", "图鉴收集 30 种精灵"),
            ("trainer", "育成达人", "培养出 1 只满级精灵"),
            ("elite", "万战强者", "个人极限战斗力达到 10,000"),
            ("veteran", "百胜勇者", "累计获得 100 场胜利")
        };

        [JsonIgnore] public long Minutes => (long)(PlayedSeconds / 60);
        [JsonIgnore] public string PlayTime => $"{Minutes / 60:D2}:{Minutes % 60:D2}";
        [JsonIgnore] public string Duration => $"{Minutes / 60}小时{Minutes % 60:D2}分钟";
        [JsonIgnore] public string TitleName => TitleList.FirstOrDefault(t => t.Id == ActiveTitle).Name;

        internal void Normalize(List<string> distinctClears)
        {
            if (!(PlayedSeconds >= 0) || double.IsInfinity(PlayedSeconds)) PlayedSeconds = 0;
            BattleWins = Math.Max(0, BattleWins);
            if (!legacyWinsChecked)
            {
                BattleWins = Math.Max(BattleWins, distinctClears.Count(LegacyBattles.Contains));
                legacyWinsChecked = true;
            }
            PeakPower = Math.Max(0, PeakPower);
            Titles ??= new();
            Titles = TitleList.Where(t => t.Id == "rookie" || Titles.Contains(t.Id)).Select(t => t.Id).ToList();
            UnlockWinTitles();
            if (ActiveTitle != "" && !Titles.Contains(ActiveTitle)) ActiveTitle = "rookie";
        }

        public bool Equip(string id)
        {
            if (id != "" && !Titles.Contains(id)) return false;
            ActiveTitle = id;
            return true;
        }

        public static int CountMaxLevel(PlayerSaveProfile save, CultivationV1Catalog catalog, int maxLevel)
        {
            return save.OwnedPets.Count(p => p.StorageZone != PetStorageZone.Released &&
                p.Level >= (catalog != null && catalog.Pets.TryGetValue(p.UnitId, out var form)
                    ? Math.Min(maxLevel, form.MaxLevel) : maxLevel));
        }

        void Unlock(string id, bool earned)
        {
            if (earned && !Titles.Contains(id)) Titles.Add(id);
        }

        const int ExplorerSeconds = 3600;

        public void AdvanceTime(float seconds)
        {
            if (seconds <= 0 || float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
            double previous = PlayedSeconds;
            PlayedSeconds += seconds;
            if (previous < ExplorerSeconds) Unlock("explorer", PlayedSeconds >= ExplorerSeconds);
        }

        public void Refresh(PlayerSaveProfile save, int power, int maxLevelCount)
        {
            PeakPower = Math.Max(PeakPower, power);
            Unlock("graduate", save.PrologueStep == PrologueStep.Completed);
            Unlock("explorer", PlayedSeconds >= ExplorerSeconds);
            UnlockWinTitles();
            Unlock("collector", save.CollectedUnitIds.Count >= 30);
            Unlock("trainer", maxLevelCount > 0);
            Unlock("elite", PeakPower >= 10000);
        }

        internal void RecordWin()
        {
            if (BattleWins < int.MaxValue) BattleWins++;
            UnlockWinTitles();
        }

        void UnlockWinTitles()
        {
            Unlock("fighter", BattleWins >= 10);
            Unlock("veteran", BattleWins >= 100);
        }
    }
}
