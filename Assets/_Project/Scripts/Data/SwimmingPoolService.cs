using System;
using Aoqi.Core;

namespace Aoqi.Data
{
    public sealed class SwimTickResult
    {
        public bool Applied;
        public string PetInstanceId;
        public int UnitBefore;
        public int UnitAfter;
        public int LevelBefore;
        public int LevelAfter;
        public long ExpGained;
        public bool LeveledUp => LevelAfter > LevelBefore;
        public bool Evolved => UnitAfter != UnitBefore && UnitAfter > 0;
        public bool RoundFinished;
        public int RemainingSecondsAfter;
    }

    public sealed class SwimSumUpInfo
    {
        public string PetInstanceId;
        public int UnitId;
        public string PetName;
        public int Level;
        public long SessionExpGained;
        public long CurLevelExp;
        public long LevelSpanExp;
        public long NextLevelNeed;
        public float ExpFillRatio;
        public bool AtMaxLevel;
    }

    /// <summary>
    /// Classic Golden Coast Swimming Pool pure-logic service (1:1 interactext/swimmingpool rules + standalone polish).
    /// - Round duration: 15 minutes (900s), unlimited rounds (zero daily lock).
    /// - EXP tick: every 6s, official BathHousePanel.as formula: floor(sqrt(level) * 10) * 10 + 900.
    /// - Double EXP Drink: 1,000 Gold for the current 15-minute round (replacing 5 diamonds).
    /// </summary>
    public static class SwimmingPoolService
    {
        public const int RoundDurationSeconds = 900;
        public const int TickIntervalSeconds = 6;
        public const int DoubleDrinkCostGold = 1000;
        public const int ClothBoy = 1;
        public const int ClothGirl = 2;

        public static void EnsureRoundReady(PlayerSaveProfile save)
        {
            if (save == null) return;
            save.SwimmingPool ??= new SwimmingPoolSaveData();
            var pool = save.SwimmingPool;
            if (pool.RemainingSeconds <= 0 || pool.RemainingSeconds > RoundDurationSeconds)
            {
                pool.RemainingSeconds = RoundDurationSeconds;
                pool.DoubleExpActive = false;
            }
            if (pool.SelectedClothId != ClothBoy && pool.SelectedClothId != ClothGirl)
                pool.SelectedClothId = save.Gender == 1 ? ClothGirl : ClothBoy;
        }

        public static OwnedPetInstance GetActiveFollowPet(PlayerSaveProfile save)
        {
            if (save?.Paperdoll == null) return null;
            string id = save.Paperdoll.FollowPetInstanceId;
            if (string.IsNullOrEmpty(id)) return null;
            var pet = save.FindPet(id);
            if (pet == null || pet.StorageZone == PetStorageZone.Released) return null;
            return pet;
        }

        /// <summary>
        /// Official BathHousePanel.as:384 formula: int(Math.sqrt(level) * 10) * 10 + 900 per 6-second tick.
        /// </summary>
        public static long ComputeTickExp(int level, bool doubleExp, int maxLevel = 100)
        {
            if (level >= maxLevel) return 0L;
            int clamped = Math.Max(1, level);
            long baseExp = (long)Math.Floor(Math.Sqrt(clamped) * 10.0) * 10L + 900L;
            return doubleExp ? baseExp * 2L : baseExp;
        }

        public static long EstimateRemainingExp(OwnedPetInstance pet, int remainingSeconds, bool doubleExp, int maxLevel = 100)
        {
            if (pet == null || pet.Level >= maxLevel || remainingSeconds < TickIntervalSeconds)
                return 0L;
            int ticks = remainingSeconds / TickIntervalSeconds;
            return ticks * ComputeTickExp(pet.Level, doubleExp, maxLevel);
        }

        public static bool TrySelectCloth(PlayerSaveProfile save, int clothId)
        {
            if (save == null) return false;
            EnsureRoundReady(save);
            int target = clothId == ClothGirl ? ClothGirl : ClothBoy;
            if (save.SwimmingPool.SelectedClothId == target) return false;
            save.SwimmingPool.SelectedClothId = target;
            return true;
        }

        public static bool TryBuyDoubleDrink(PlayerSaveProfile save, out string message)
        {
            message = "";
            if (save == null) return false;
            EnsureRoundReady(save);
            if (save.SwimmingPool.DoubleExpActive)
            {
                message = "本轮已经购买过双倍经验饮料啦！";
                return false;
            }
            if (save.Gold < DoubleDrinkCostGold)
            {
                message = $"金币不足！购买双倍经验饮料需要 {DoubleDrinkCostGold} 金币。";
                return false;
            }
            save.Gold -= DoubleDrinkCostGold;
            save.SwimmingPool.DoubleExpActive = true;
            message = "购买双倍经验饮料成功！本轮游泳经验翻倍！";
            return true;
        }

        public static bool TryStartSwimming(PlayerSaveProfile save, out OwnedPetInstance followPet, out string failReason)
        {
            followPet = null;
            failReason = "";
            if (save == null) { failReason = "INVALID_SAVE"; return false; }
            EnsureRoundReady(save);
            followPet = GetActiveFollowPet(save);
            if (followPet == null)
            {
                failReason = "NO_FOLLOW_PET";
                return false;
            }
            return true;
        }

        /// <summary>
        /// Applies one 6-second swimming tick (or the final partial seconds) to the active follow pet.
        /// When the 15-minute timer reaches 0, marks RoundFinished=true and immediately refills a fresh 15:00 round
        /// (standalone: zero daily lock).
        /// </summary>
        public static bool ApplySwimTick(
            PlayerSaveProfile save,
            PetProgressionConfig prog,
            UnitCatalog catalog,
            CultivationConfigs cultivation,
            out SwimTickResult result)
        {
            result = new SwimTickResult();
            if (save == null || prog == null || catalog == null) return false;
            EnsureRoundReady(save);
            var pool = save.SwimmingPool;
            var pet = GetActiveFollowPet(save);
            if (pet == null) return false;

            int consumed = Math.Min(TickIntervalSeconds, pool.RemainingSeconds);
            pool.RemainingSeconds -= consumed;
            pool.TotalSwimSeconds += consumed;
            if (consumed > 0) DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.Swim);

            result.Applied = true;
            result.PetInstanceId = pet.InstanceId;
            result.UnitBefore = pet.UnitId;
            result.LevelBefore = pet.Level;

            long gain = ComputeTickExp(pet.Level, pool.DoubleExpActive, prog.MaxLevel);
            if (gain > 0)
            {
                var change = PetProgressionService.GrantExp(save, prog, catalog, pet, gain, cultivation);
                result.ExpGained = change.ExpGained;
                result.LevelAfter = change.LevelAfter;
                result.UnitAfter = pet.UnitId;
            }
            else
            {
                result.ExpGained = 0;
                result.LevelAfter = pet.Level;
                result.UnitAfter = pet.UnitId;
            }

            if (pool.RemainingSeconds <= 0)
            {
                pool.CompletedSessions++;
                pool.RemainingSeconds = RoundDurationSeconds;
                pool.DoubleExpActive = false;
                result.RoundFinished = true;
                result.RemainingSecondsAfter = 0;
            }
            else
            {
                result.RemainingSecondsAfter = pool.RemainingSeconds;
            }

            return true;
        }

        public static SwimSumUpInfo BuildSumUpInfo(
            OwnedPetInstance pet,
            long sessionExpGained,
            PetProgressionConfig prog,
            UnitCatalog catalog)
        {
            if (pet == null || prog == null || catalog == null) return null;
            bool atMax = pet.Level >= prog.MaxLevel;
            long curLvReq = PetProgressionService.GetRequiredTotalExp(prog, pet.UnitId, pet.Level);
            long nextLvReq = atMax ? curLvReq : PetProgressionService.GetRequiredTotalExp(prog, pet.UnitId, pet.Level + 1);
            long totalExp = Math.Max(pet.Exp, curLvReq);
            long span = Math.Max(1L, nextLvReq - curLvReq);
            long inLevel = atMax ? span : Math.Max(0L, Math.Min(span, totalExp - curLvReq));
            long need = atMax ? 0L : Math.Max(0L, nextLvReq - totalExp);
            string name = catalog.TryGetValue(pet.UnitId, out var def) ? def.Name : $"精灵#{pet.UnitId}";
            return new SwimSumUpInfo
            {
                PetInstanceId = pet.InstanceId,
                UnitId = pet.UnitId,
                PetName = name,
                Level = pet.Level,
                SessionExpGained = Math.Max(0L, sessionExpGained),
                CurLevelExp = inLevel,
                LevelSpanExp = span,
                NextLevelNeed = need,
                ExpFillRatio = atMax ? 1f : (float)((double)inLevel / span),
                AtMaxLevel = atMax,
            };
        }
    }
}
