using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Data
{
    public static partial class ChallengeCoreService
    {
        // =========================================================================
        // 龙炎线：小炎获得 (interactext/getxiaoyan) + 龙炎进化 · 战神四炼 (interactext/xiaoyanevolve)
        // =========================================================================
        public const int XiaoYanUnitId = 738;
        public const int LongYanUnitId = 1005;
        public const int XiaoYanGrantLevel = 10;
        public const int XiaoYanFragNeed = 10;
        public const int XiaoYanReplayMinPairs = 8;
        public const string XiaoYanClearedNodeId = "getxiaoyan_xiaoyan";
        public const string XiaoYanClaimFlag = "challenge_claim_xiaoyan_738";
        public static readonly string[] XiaoYanFragNames = { "焰火之羽", "金铭之芯", "铁石之芯", "流光之羽", "银光之芯" };
        const string XiaoYanFragKeyPrefix = "getxiaoyan_frag_";

        public const int XiaoYanTrial0NeedWins = 4;
        public const int XiaoYanTrial1NeedWins = 4;
        public const int XiaoYanTrial2NeedWins = 6;
        public const int XiaoYanTrial1MaxVigour = 300;
        public static readonly int[] XiaoYanVigourBuffBp = { 1000, 3000, 4000, 6000, 7000, 9000, 10000 };
        public const string LongYanEvolvedNodeId = "xiaoyanevolve_longyan";
        public const string LongYanEvolveFlag = "challenge_evolve_longyan_1005";
        const string XiaoYanTrial0WinsKey = "xiaoyanevolve_t0_wins";
        const string XiaoYanTrial0RollKey = "xiaoyanevolve_t0_roll";
        const string XiaoYanTrial1WinsKey = "xiaoyanevolve_t1_wins";
        const string XiaoYanTrial1VigourKey = "xiaoyanevolve_t1_vigour";
        const string XiaoYanTrial2WinsKey = "xiaoyanevolve_t2_wins";
        const string XiaoYanTrial3ClearedKey = "xiaoyanevolve_t3_cleared";

        public static bool HasClaimedXiaoYan(PlayerSaveProfile save) =>
            save != null && (save.ClaimedRewardFlags.Contains(XiaoYanClaimFlag)
                || save.ClearedChallengeIds.Contains(XiaoYanClearedNodeId));

        public static int GetXiaoYanFragCount(PlayerSaveProfile save, int index) =>
            index is < 0 or >= 5 ? 0 : ReadExtInt(save, $"{XiaoYanFragKeyPrefix}{index}", XiaoYanFragNeed);

        public static bool HasCompletedXiaoYanFrags(PlayerSaveProfile save)
        {
            if (save == null) return false;
            for (int i = 0; i < 5; i++)
                if (GetXiaoYanFragCount(save, i) < XiaoYanFragNeed) return false;
            return true;
        }

        public struct XiaoYanCardRunResult
        {
            public int RunTotal;
            public bool ReadyToClaim;
            public bool IsReplayReward;
            public int ReplayFruitCount;
            public int ReplayGoldAmount;
        }

        public static XiaoYanCardRunResult RecordXiaoYanCardRun(PlayerSaveProfile save, int[] matched)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            save.ExtData ??= new Dictionary<string, string>();
            int total = 0;
            bool alreadyClaimed = HasClaimedXiaoYan(save);
            for (int i = 0; i < 5; i++)
            {
                int gain = matched != null && i < matched.Length ? Math.Max(0, matched[i]) : 0;
                total += gain;
                if (!alreadyClaimed && gain > 0)
                {
                    int cur = GetXiaoYanFragCount(save, i);
                    save.ExtData[$"{XiaoYanFragKeyPrefix}{i}"] = Math.Min(XiaoYanFragNeed, cur + gain).ToString();
                }
            }
            var res = new XiaoYanCardRunResult
            {
                RunTotal = total,
                ReadyToClaim = !alreadyClaimed && HasCompletedXiaoYanFrags(save)
            };
            if (alreadyClaimed && total >= XiaoYanReplayMinPairs)
            {
                res.IsReplayReward = true;
                res.ReplayFruitCount = LittleStrongReplayFruitCount;
                res.ReplayGoldAmount = LittleStrongReplayGoldAmount;
                save.AddItem(LittleStrongBigExpFruitItemId, res.ReplayFruitCount);
                save.AddCurrency(CurrencyIds.Gold, res.ReplayGoldAmount);
            }
            return res;
        }

        public static bool TryClaimXiaoYan(PlayerSaveProfile save, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg, out OwnedPetInstance granted, out string error)
        {
            granted = null;
            if (save == null) { error = "存档未初始化。"; return false; }
            if (HasClaimedXiaoYan(save)) { error = "已经领取过小炎了。"; return false; }
            if (!HasCompletedXiaoYanFrags(save)) { error = "尚未集齐全部 5 种小炎战神碎片（每种各 10 份）！"; return false; }
            granted = new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg)
                .AcquirePet(XiaoYanUnitId, PetSourceV1.UniqueFirstClear, XiaoYanGrantLevel);
            if (granted == null) { error = "小炎领取失败，请检查精灵配置。"; return false; }
            save.RecordCollectedUnit(XiaoYanUnitId);
            save.MarkChallengeCleared(XiaoYanClearedNodeId);
            save.ClaimedRewardFlags.Add(XiaoYanClaimFlag);
            error = null;
            return true;
        }

        public static bool HasEvolvedLongYan(PlayerSaveProfile save) =>
            save != null && (save.ClaimedRewardFlags.Contains(LongYanEvolveFlag)
                || save.ClearedChallengeIds.Contains(LongYanEvolvedNodeId));

        public static int GetXiaoYanTrial0Wins(PlayerSaveProfile save) => ReadExtInt(save, XiaoYanTrial0WinsKey, XiaoYanTrial0NeedWins);
        public static int GetXiaoYanTrial0RolledRounds(PlayerSaveProfile save) => Math.Clamp(ReadExtInt(save, XiaoYanTrial0RollKey, 7), 4, 7);
        public static int GetXiaoYanTrial1Wins(PlayerSaveProfile save) => ReadExtInt(save, XiaoYanTrial1WinsKey, XiaoYanTrial1NeedWins);
        public static int GetXiaoYanTrial1Vigour(PlayerSaveProfile save) => ReadExtInt(save, XiaoYanTrial1VigourKey, XiaoYanTrial1MaxVigour);
        public static int GetXiaoYanTrial2Wins(PlayerSaveProfile save) => ReadExtInt(save, XiaoYanTrial2WinsKey, XiaoYanTrial2NeedWins);
        public static bool IsXiaoYanTrial3Cleared(PlayerSaveProfile save) => ReadExtInt(save, XiaoYanTrial3ClearedKey, 1) >= 1;

        public static bool IsXiaoYanTrialUnlocked(PlayerSaveProfile save, int trialIndex) => trialIndex switch
        {
            0 => true,
            1 => GetXiaoYanTrial0Wins(save) >= XiaoYanTrial0NeedWins,
            2 => GetXiaoYanTrial1Wins(save) >= XiaoYanTrial1NeedWins,
            3 => GetXiaoYanTrial2Wins(save) >= XiaoYanTrial2NeedWins,
            _ => false
        };

        public static bool IsXiaoYanTrialCleared(PlayerSaveProfile save, int trialIndex) => trialIndex switch
        {
            0 => GetXiaoYanTrial0Wins(save) >= XiaoYanTrial0NeedWins,
            1 => GetXiaoYanTrial1Wins(save) >= XiaoYanTrial1NeedWins,
            2 => GetXiaoYanTrial2Wins(save) >= XiaoYanTrial2NeedWins,
            3 => IsXiaoYanTrial3Cleared(save),
            _ => false
        };

        public static bool AreAllXiaoYanTrialsCleared(PlayerSaveProfile save) =>
            IsXiaoYanTrialCleared(save, 0) && IsXiaoYanTrialCleared(save, 1)
            && IsXiaoYanTrialCleared(save, 2) && IsXiaoYanTrialCleared(save, 3);

        public static void SetXiaoYanTrial0RolledRounds(PlayerSaveProfile save, int rounds)
        {
            if (save == null) return;
            save.ExtData ??= new Dictionary<string, string>();
            save.ExtData[XiaoYanTrial0RollKey] = Math.Clamp(rounds, 4, 7).ToString();
        }

        public static void SetXiaoYanTrial1Vigour(PlayerSaveProfile save, int vigour)
        {
            if (save == null) return;
            save.ExtData ??= new Dictionary<string, string>();
            int next = Math.Clamp(vigour, 0, XiaoYanTrial1MaxVigour);
            int cur = GetXiaoYanTrial1Vigour(save);
            save.ExtData[XiaoYanTrial1VigourKey] = Math.Max(cur, next).ToString();
        }

        public static int GetXiaoYanTrial1VigourBuffBp(PlayerSaveProfile save)
        {
            int v = GetXiaoYanTrial1Vigour(save);
            if (v <= 0) return 0;
            int idx = Math.Clamp(v * (XiaoYanVigourBuffBp.Length - 1) / XiaoYanTrial1MaxVigour, 0, XiaoYanVigourBuffBp.Length - 1);
            return XiaoYanVigourBuffBp[idx];
        }

        public static bool RecordXiaoYanTrialWin(PlayerSaveProfile save, int trialIndex)
        {
            if (save == null || trialIndex is < 0 or > 3) return false;
            save.ExtData ??= new Dictionary<string, string>();
            switch (trialIndex)
            {
                case 0:
                {
                    int cur = GetXiaoYanTrial0Wins(save);
                    int next = Math.Min(XiaoYanTrial0NeedWins, cur + 1);
                    save.ExtData[XiaoYanTrial0WinsKey] = next.ToString();
                    return next > cur;
                }
                case 1:
                {
                    int cur = GetXiaoYanTrial1Wins(save);
                    int next = Math.Min(XiaoYanTrial1NeedWins, cur + 1);
                    save.ExtData[XiaoYanTrial1WinsKey] = next.ToString();
                    return next > cur;
                }
                case 2:
                {
                    int cur = GetXiaoYanTrial2Wins(save);
                    int next = Math.Min(XiaoYanTrial2NeedWins, cur + 1);
                    save.ExtData[XiaoYanTrial2WinsKey] = next.ToString();
                    return next > cur;
                }
                case 3:
                {
                    bool first = !IsXiaoYanTrial3Cleared(save);
                    save.ExtData[XiaoYanTrial3ClearedKey] = "1";
                    return first;
                }
            }
            return false;
        }

        public static OwnedPetInstance FindEvolvableXiaoYan(PlayerSaveProfile save) =>
            save?.OwnedPets?
                .Where(p => p.StorageZone != PetStorageZone.Released && p.UnitId == XiaoYanUnitId)
                .OrderByDescending(p => PlayerSaveProfile.IsActiveBagZone(p.StorageZone))
                .ThenByDescending(p => p.Level)
                .FirstOrDefault();

        public static bool TryEvolveXiaoYanToLongYan(PlayerSaveProfile save, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg, out OwnedPetInstance evolved, out string error)
        {
            evolved = null;
            if (HasEvolvedLongYan(save)) { error = "小炎已经完成过龙炎进化了。"; return false; }
            if (!AreAllXiaoYanTrialsCleared(save)) { error = "请先完成全部战神四炼挑战再进化为龙炎！"; return false; }
            var pet = FindEvolvableXiaoYan(save);
            if (pet == null) { error = "背包或仓库中没有【小炎】，请先通过小炎获得玩法领取！"; return false; }
            if (!new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg).EvolveByChallenge(pet, LongYanUnitId))
            {
                error = "小炎当前无法进化，请检查进化配置。";
                return false;
            }
            evolved = pet;
            save.RecordCollectedUnit(LongYanUnitId);
            save.MarkChallengeCleared(LongYanEvolvedNodeId);
            save.ClaimedRewardFlags.Add(LongYanEvolveFlag);
            error = null;
            return true;
        }

        // =========================================================================
        // 诺亚线：伙伴！给我力量吧！(interactext/xiaonuoget) + 诺亚传奇试炼 (interactext/nuoyatraining)
        // =========================================================================
        public const int XiaoNuoUnitId = 495;
        public const int NuoyaUnitId = 1001;
        public const int NuoyaGiantBossVisualId = 70496;
        public const int XiaoNuoGrantLevel = 10;
        public const int XiaoNuoPartnerCount = 4;
        public static readonly string[] XiaoNuoPowerNames = { "勤奋的力量", "正义的力量", "智慧的力量", "团结的力量" };
        public static readonly string[] XiaoNuoPartnerNames = { "哆哆咔", "武月天", "米淇淋", "泰格" };
        public const int TrainerTrialQuestId = 148;

        // Original guide keys maysky, miqilin and zhongjishilian lead to activities, not wild encounters.
        public static string XiaoNuoPartnerMap(int index) => index switch
        {
            0 or 3 => "trainingcamp",
            1 => "undergroundtemple",
            2 => "windbellcrossing",
            _ => null
        };

        public static int XiaoNuoPartnerIndex(int unitId)
        {
            for (int i = 0; i < XiaoNuoPartnerUnitFamilies.Length; i++)
                if (Array.IndexOf(XiaoNuoPartnerUnitFamilies[i], unitId) >= 0) return i;
            return -1;
        }

        public static readonly int[][] XiaoNuoPartnerUnitFamilies =
        {
            new[] { 976, 977 },           // 0: 哆哆咔 → 翼咔童
            new[] { 365, 1013 },          // 1: 武艺 → 武月天 (oid 366)
            new[] { 252, 253, 254 },      // 2: 小米淇 → 米淇 → 米淇淋
            new[] { 337, 338, 339 },      // 3: 泰吉 → 泰虎 → 泰格
        };
        public const string XiaoNuoClearedNodeId = "xiaonuoget_xiaonuo";
        public const string XiaoNuoClaimFlag = "challenge_claim_xiaonuo_495";
        const string XiaoNuoPowerMaskKey = "xiaonuoget_power_mask";

        // 官方原版 ExchangePanel.as 兑换规则：15 传奇光轮→1 诺亚纹章；15 诺亚纹章→诺亚之心
        public const int NuoyaBossMaxHp = 1_250_000;
        public const int NuoyaMaxFightsPerRound = 5;
        public const int NuoyaBlessMaxLevel = 5;
        public const int NuoyaCrystalPerEmblem = 15;
        public const int NuoyaEmblemPerHeart = 15;
        public static readonly int[] NuoyaBlessGoldCosts = { 1000, 1500, 2000, 2500, 3000 };
        public static readonly (int damage, int crystals, int emblems)[] NuoyaMilestones =
        {
            (10_000, 10, 0),
            (100_000, 20, 0),
            (250_000, 25, 0),
            (500_000, 30, 0),
            (800_000, 35, 0),
            (1_000_000, 40, 0),
            (1_250_000, 40, 1),
        };
        public const string NuoyaEvolvedNodeId = "nuoyatraining_nuoya";
        public const string NuoyaEvolveFlag = "challenge_evolve_nuoya_1001";
        const string NuoyaRoundDamageKey = "nuoyatraining_round_dmg";
        const string NuoyaRoundFightsKey = "nuoyatraining_round_fights";
        const string NuoyaRoundPendingSettleKey = "nuoyatraining_pending_settle";
        const string NuoyaCrystalsKey = "nuoyatraining_crystals";
        const string NuoyaEmblemsKey = "nuoyatraining_emblems";
        const string NuoyaBlessLevelKey = "nuoyatraining_bless_lv";
        const string NuoyaFullKillsKey = "nuoyatraining_full_kills";

        public static bool HasClaimedXiaoNuo(PlayerSaveProfile save) =>
            save != null && (save.ClaimedRewardFlags.Contains(XiaoNuoClaimFlag)
                || save.ClearedChallengeIds.Contains(XiaoNuoClearedNodeId));

        public static bool MeetsXiaoNuoPartnerRequirement(PlayerSaveProfile save, int partnerIndex)
        {
            // XiaonuoGetManager.getPetAndSet checks the trainer quest before consulting either inventory.
            if (partnerIndex == 3)
                return save?.MainQuest?.CompletedQuestIds?.Contains(QuestService.SideQuestKey(TrainerTrialQuestId)) == true;
            if (save?.OwnedPets == null || partnerIndex is < 0 or >= XiaoNuoPartnerCount) return false;
            var family = XiaoNuoPartnerUnitFamilies[partnerIndex];
            for (int i = 0; i < save.OwnedPets.Count; i++)
            {
                var p = save.OwnedPets[i];
                if (p == null || p.StorageZone == PetStorageZone.Released) continue;
                for (int j = 0; j < family.Length; j++)
                    if (p.UnitId == family[j]) return true;
            }
            return false;
        }

        public static int GetXiaoNuoPowerMask(PlayerSaveProfile save) =>
            HasClaimedXiaoNuo(save) ? 0xF : ReadExtInt(save, XiaoNuoPowerMaskKey, 0xF);

        public static bool HasLearnedXiaoNuoPower(PlayerSaveProfile save, int partnerIndex) =>
            partnerIndex is >= 0 and < XiaoNuoPartnerCount
            && ((GetXiaoNuoPowerMask(save) & (1 << partnerIndex)) != 0);

        public static int GetXiaoNuoLearnedCount(PlayerSaveProfile save)
        {
            int m = GetXiaoNuoPowerMask(save), c = 0;
            for (int i = 0; i < XiaoNuoPartnerCount; i++)
                if ((m & (1 << i)) != 0) c++;
            return c;
        }

        public static bool CanClaimXiaoNuo(PlayerSaveProfile save) =>
            save != null && !HasClaimedXiaoNuo(save) && (GetXiaoNuoPowerMask(save) & 0xF) == 0xF;

        public static bool RecordXiaoNuoPowerLearned(PlayerSaveProfile save, int partnerIndex)
        {
            if (save == null || partnerIndex is < 0 or >= XiaoNuoPartnerCount) return false;
            if (!MeetsXiaoNuoPartnerRequirement(save, partnerIndex)) return false;
            save.ExtData ??= new Dictionary<string, string>();
            int prev = GetXiaoNuoPowerMask(save);
            int next = prev | (1 << partnerIndex);
            save.ExtData[XiaoNuoPowerMaskKey] = next.ToString();
            return next != prev;
        }

        public static bool TryClaimXiaoNuo(PlayerSaveProfile save, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg, out OwnedPetInstance grantedPet, out string error)
        {
            grantedPet = null;
            if (save == null) { error = "存档未初始化。"; return false; }
            if (HasClaimedXiaoNuo(save)) { error = "你已经领取过小诺了。"; return false; }
            if ((GetXiaoNuoPowerMask(save) & 0xF) != 0xF)
            {
                error = "领悟完全部 4 种伙伴力量后，即可领取小诺哦！";
                return false;
            }
            grantedPet = new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg)
                .AcquirePet(XiaoNuoUnitId, PetSourceV1.UniqueFirstClear, XiaoNuoGrantLevel);
            if (grantedPet == null) { error = "小诺领取失败，请检查精灵配置。"; return false; }
            save.RecordCollectedUnit(XiaoNuoUnitId);
            save.MarkChallengeCleared(XiaoNuoClearedNodeId);
            save.ClaimedRewardFlags.Add(XiaoNuoClaimFlag);
            error = null;
            return true;
        }

        public static bool HasEvolvedNuoya(PlayerSaveProfile save) =>
            save != null && (save.ClaimedRewardFlags.Contains(NuoyaEvolveFlag)
                || save.ClearedChallengeIds.Contains(NuoyaEvolvedNodeId));

        public static int GetNuoyaRoundDamage(PlayerSaveProfile save) => ReadExtInt(save, NuoyaRoundDamageKey, NuoyaBossMaxHp);
        public static int GetNuoyaRemainingBossHp(PlayerSaveProfile save) => Math.Max(0, NuoyaBossMaxHp - GetNuoyaRoundDamage(save));
        public static int GetNuoyaRoundFightsUsed(PlayerSaveProfile save) => ReadExtInt(save, NuoyaRoundFightsKey, NuoyaMaxFightsPerRound);
        public static int GetNuoyaRemainingFights(PlayerSaveProfile save) => Math.Max(0, NuoyaMaxFightsPerRound - GetNuoyaRoundFightsUsed(save));
        public static bool IsNuoyaRoundPendingSettle(PlayerSaveProfile save) => ReadExtInt(save, NuoyaRoundPendingSettleKey, 1) >= 1;
        public static int GetNuoyaCrystals(PlayerSaveProfile save) => ReadExtInt(save, NuoyaCrystalsKey, 999999);
        public static int GetNuoyaEmblems(PlayerSaveProfile save) => ReadExtInt(save, NuoyaEmblemsKey, 999);
        public static int GetNuoyaBlessLevel(PlayerSaveProfile save) => ReadExtInt(save, NuoyaBlessLevelKey, NuoyaBlessMaxLevel);
        public static int GetNuoyaBlessDamageBp(PlayerSaveProfile save) => GetNuoyaBlessLevel(save) * 2000;
        public static int GetNuoyaFullKills(PlayerSaveProfile save) => ReadExtInt(save, NuoyaFullKillsKey, 999);

        public static (int crystals, int emblems) EvaluateNuoyaMilestoneReward(int roundDamage)
        {
            int c = 0, e = 0;
            for (int i = 0; i < NuoyaMilestones.Length; i++)
                if (roundDamage >= NuoyaMilestones[i].damage)
                { c = NuoyaMilestones[i].crystals; e = NuoyaMilestones[i].emblems; }
            return (c, e);
        }

        public struct NuoyaBattleUpdate
        {
            public int DealtThisFight;
            public int RoundTotalDamage;
            public int RemainingHp;
            public int RemainingFights;
            public bool BossDefeated;
            public bool RoundFinished;
        }

        public static NuoyaBattleUpdate RecordNuoyaTrainingBattle(PlayerSaveProfile save, int dealtDamage)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            save.ExtData ??= new Dictionary<string, string>();
            int dealt = Math.Max(0, dealtDamage);
            int nextDmg = Math.Min(NuoyaBossMaxHp, GetNuoyaRoundDamage(save) + dealt);
            int nextFights = Math.Min(NuoyaMaxFightsPerRound, GetNuoyaRoundFightsUsed(save) + 1);
            bool defeated = nextDmg >= NuoyaBossMaxHp;
            bool finished = defeated || nextFights >= NuoyaMaxFightsPerRound;
            save.ExtData[NuoyaRoundDamageKey] = nextDmg.ToString();
            save.ExtData[NuoyaRoundFightsKey] = nextFights.ToString();
            save.ExtData[NuoyaRoundPendingSettleKey] = finished ? "1" : "0";
            return new NuoyaBattleUpdate
            {
                DealtThisFight = dealt,
                RoundTotalDamage = nextDmg,
                RemainingHp = Math.Max(0, NuoyaBossMaxHp - nextDmg),
                RemainingFights = Math.Max(0, NuoyaMaxFightsPerRound - nextFights),
                BossDefeated = defeated,
                RoundFinished = finished
            };
        }

        public struct NuoyaRoundSettlement
        {
            public int RoundDamage;
            public int CrystalsAwarded;
            public int EmblemsAwarded;
            public bool WasBossDefeated;
        }

        public static NuoyaRoundSettlement SettleNuoyaTrainingRound(PlayerSaveProfile save)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            save.ExtData ??= new Dictionary<string, string>();
            int dmg = GetNuoyaRoundDamage(save);
            bool killed = dmg >= NuoyaBossMaxHp;
            var (crystals, emblems) = EvaluateNuoyaMilestoneReward(dmg);
            if (crystals > 0) save.ExtData[NuoyaCrystalsKey] = (GetNuoyaCrystals(save) + crystals).ToString();
            if (emblems > 0) save.ExtData[NuoyaEmblemsKey] = (GetNuoyaEmblems(save) + emblems).ToString();
            if (killed) save.ExtData[NuoyaFullKillsKey] = (GetNuoyaFullKills(save) + 1).ToString();
            save.ExtData[NuoyaRoundDamageKey] = "0";
            save.ExtData[NuoyaRoundFightsKey] = "0";
            save.ExtData[NuoyaRoundPendingSettleKey] = "0";
            return new NuoyaRoundSettlement
            {
                RoundDamage = dmg,
                CrystalsAwarded = crystals,
                EmblemsAwarded = emblems,
                WasBossDefeated = killed
            };
        }

        public static bool TryUpgradeNuoyaBless(PlayerSaveProfile save, out int newLevel, out string error)
        {
            newLevel = GetNuoyaBlessLevel(save);
            if (save == null) { error = "存档未初始化。"; return false; }
            if (newLevel >= NuoyaBlessMaxLevel) { error = "诺亚祝福已达最高级（+100% 伤害）！"; return false; }
            int cost = NuoyaBlessGoldCosts[newLevel];
            if (save.Gold < cost)
            {
                error = $"金币不足（需要 {cost} 金币升级祝福）！";
                return false;
            }
            save.Gold -= cost;
            newLevel++;
            save.ExtData ??= new Dictionary<string, string>();
            save.ExtData[NuoyaBlessLevelKey] = newLevel.ToString();
            error = null;
            return true;
        }

        public static bool TryExchangeNuoyaCrystalForEmblem(PlayerSaveProfile save, out string error)
        {
            if (save == null) { error = "存档未初始化。"; return false; }
            int cur = GetNuoyaCrystals(save);
            if (cur < NuoyaCrystalPerEmblem)
            {
                error = $"传奇光轮不足（需要 {NuoyaCrystalPerEmblem} 个，当前 {cur} 个）！";
                return false;
            }
            save.ExtData ??= new Dictionary<string, string>();
            save.ExtData[NuoyaCrystalsKey] = (cur - NuoyaCrystalPerEmblem).ToString();
            save.ExtData[NuoyaEmblemsKey] = (GetNuoyaEmblems(save) + 1).ToString();
            error = null;
            return true;
        }

        public static OwnedPetInstance FindEvolvableXiaoNuo(PlayerSaveProfile save) =>
            save?.OwnedPets?
                .Where(p => p.StorageZone != PetStorageZone.Released && p.UnitId == XiaoNuoUnitId)
                .OrderByDescending(p => PlayerSaveProfile.IsActiveBagZone(p.StorageZone))
                .ThenByDescending(p => p.Level)
                .FirstOrDefault();

        public static bool TryEvolveXiaoNuoToNuoya(PlayerSaveProfile save, CultivationV1Catalog v1Data,
            PetProgressionConfig progCfg, CultivationConfigs cultCfg, out OwnedPetInstance evolved, out string error)
        {
            evolved = null;
            if (HasEvolvedNuoya(save)) { error = "小诺已经完成过诺亚进化了。"; return false; }
            int emblems = GetNuoyaEmblems(save);
            if (emblems < NuoyaEmblemPerHeart)
            {
                error = $"你的诺亚纹章不足哦！（需要 {NuoyaEmblemPerHeart} 枚，当前 {emblems} 枚；每 {NuoyaCrystalPerEmblem} 个传奇光轮可兑换 1 枚，击败 125 万血可额外获赠 1 枚）";
                return false;
            }
            var pet = FindEvolvableXiaoNuo(save);
            if (pet == null) { error = "背包或仓库中没有【小诺】，请先通过【伙伴！给我力量吧！】领取！"; return false; }
            if (!new PetCultivationServiceV1(save, v1Data, progCfg, cultCfg).EvolveByChallenge(pet, NuoyaUnitId))
            {
                error = "小诺当前无法进化，请检查进化配置。";
                return false;
            }
            save.ExtData ??= new Dictionary<string, string>();
            save.ExtData[NuoyaEmblemsKey] = (emblems - NuoyaEmblemPerHeart).ToString();
            evolved = pet;
            save.RecordCollectedUnit(NuoyaUnitId);
            save.MarkChallengeCleared(NuoyaEvolvedNodeId);
            save.ClaimedRewardFlags.Add(NuoyaEvolveFlag);
            error = null;
            return true;
        }
    }
}
