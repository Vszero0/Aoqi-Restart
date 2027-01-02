using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public static class CurrencyIds
    {
        public const string Gold = "gold";
        public const string Diamond = "diamond";
        public const string StarShard = "star_shard";
    }

    public static class ClassicStarterIds
    {
        public const int XiaoBao = 1;
        public const int XiaoKu = 4;
        public const int XiaoLan = 7;

        public static readonly int[] All = { XiaoBao, XiaoKu, XiaoLan };

        public static bool IsValid(int unitId) => unitId == XiaoBao || unitId == XiaoKu || unitId == XiaoLan;

        public static int Normalize(int unitId) => IsValid(unitId) ? unitId : XiaoBao;

        public static string GetDisplayName(int unitId) => unitId switch
        {
            XiaoBao => "小爆",
            XiaoKu => "小酷",
            XiaoLan => "小蓝",
            _ => $"精灵#{unitId}"
        };

        public static int GetDefaultMaxHp(int unitId) => unitId switch
        {
            XiaoBao => 1580,
            XiaoKu => 1860,
            XiaoLan => 1460,
            _ => 1500
        };
    }

    public static class ClassicBossKillerIds
    {
        static readonly int[] DefaultIds =
        {
            954, 955, 956, 957, 962, 963, 964, 965, 978, 1052, 1053, 2007, 2008
        };

        static readonly HashSet<int> Registered = new(DefaultIds);

        public static void RegisterFromCatalog(Aoqi.Core.UnitCatalog catalog)
        {
            if (catalog == null) return;
            foreach (var unit in catalog.Values)
            {
                if (unit != null && string.Equals(unit.Faction, "BOSS克星", StringComparison.Ordinal))
                    Registered.Add(unit.Id);
            }
        }

        public static bool IsBossKiller(int unitId, Aoqi.Core.UnitCatalog catalog = null)
        {
            if (unitId <= 0) return false;
            if (catalog != null && catalog.TryGetValue(unitId, out var unit))
                return string.Equals(unit.Faction, "BOSS克星", StringComparison.Ordinal);
            return Registered.Contains(unitId);
        }
    }

    public enum PrologueStep
    {
        IntroVision, PickStarter, FirstBattleWin, SecondBattleLose, ReceiveQiqi,
        HospitalHeal, ItemshopClaimBalls, CatchPigAndArrange, RematchAndGraduate, Completed
    }

    public enum PetStorageZone
    {
        Bag = 0,
        Warehouse = 1,
        Released = 2,
        BossBag = 3
    }

    [Serializable]
    public sealed class MainQuestProgress
    {
        [JsonProperty("chapterId")] public string ChapterId { get; set; } = "ch0_prologue";
        [JsonProperty("questId")] public string QuestId { get; set; } = "q001_explore_square";
        [JsonProperty("stepIndex")] public int StepIndex { get; set; }
        [JsonProperty("summary")] public string Summary { get; set; } = "序章 · 探索奥奇广场";
        [JsonProperty("storyBookmarks")] public Dictionary<int, StoryBookmark> StoryBookmarks { get; set; } = new();
        [JsonProperty("completedQuestIds")] public List<string> CompletedQuestIds { get; set; } = new();
    }

    [Serializable]
    public sealed class OwnedPetInstance
    {
        [JsonProperty("instanceId")] public string InstanceId { get; set; } = "";
        [JsonProperty("unitId")] public int UnitId { get; set; }
        [JsonProperty("nickname")] public string Nickname { get; set; } = "";
        [JsonProperty("level")] public int Level { get; set; } = 1;
        [JsonProperty("exp")] public long Exp { get; set; }
        [JsonProperty("currentHp")] public int CurrentHp { get; set; }
        [JsonProperty("maxHp")] public int MaxHp { get; set; } = 1500;
        [JsonProperty("storageZone")] public PetStorageZone StorageZone { get; set; } = PetStorageZone.Bag;
        [JsonProperty("isElite")] public bool IsElite { get; set; }
        [JsonIgnore] internal int[] PendingTalent;
        [JsonProperty("boundPotentialId", DefaultValueHandling = DefaultValueHandling.Ignore)] public int BoundPotentialId { get; set; }
        [JsonProperty("potentialLevel", DefaultValueHandling = DefaultValueHandling.Ignore)] public int PotentialLevel { get; set; }
        [JsonProperty("potentialSuspended", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool PotentialSuspended { get; set; }
        [JsonProperty("cultivateCount", DefaultValueHandling = DefaultValueHandling.Ignore)] public int CultivateCount { get; set; }
        [JsonProperty("pendingRecompose", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool PendingRecompose { get; set; }
        [JsonProperty("pendingTalentCandidate", DefaultValueHandling = DefaultValueHandling.Ignore)] public int[] PendingTalentCandidate { get; set; }
        [JsonProperty("cultivationRandomCursor", DefaultValueHandling = DefaultValueHandling.Ignore)] public long CultivationRandomCursor { get; set; }
        [JsonProperty("cultivationRuleVersion", DefaultValueHandling = DefaultValueHandling.Ignore)] public string CultivationRuleVersion { get; set; }
        [JsonProperty("talentValues")] public int[] TalentValues { get; set; }
        [JsonProperty("talentTier")] public string TalentTier { get; set; }
        [JsonProperty("talentBP")] public int TalentBP { get; set; } = 10000;
        [JsonProperty("equippedStarGodIds")] public List<string> EquippedStarGodIds { get; set; } = new();
        [JsonProperty("obtainedUtc")] public string ObtainedUtc { get; set; } = "";
        [JsonProperty("releasedUtc")] public string ReleasedUtc { get; set; }
        [JsonProperty("extensions")] public Dictionary<string, string> Extensions { get; set; } = new();
    }

    [Serializable]
    public sealed class StarGodInstance
    {
        [JsonProperty("instanceId")] public string InstanceId { get; set; } = "";
        [JsonProperty("locked", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Locked { get; set; }
        [JsonProperty("awaitingPickup", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool AwaitingPickup { get; set; }
        [JsonProperty("cultivationQuarantined", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool CultivationQuarantined { get; set; }
        [JsonProperty("configId")] public int ConfigId { get; set; }
        [JsonProperty("level")] public int Level { get; set; } = 1;
        [JsonProperty("exp")] public long Exp { get; set; }
        [JsonProperty("equippedPetInstanceId")] public string EquippedPetInstanceId { get; set; }
    }

    [Serializable]
    public sealed class FormationSaveData
    {
        public const int MinFormationLevel = 1;
        public const int MaxFormationLevel = 10;
        // Dev phase default: all formations start at Lv.10 (+10% team power); switch to 1 when formation-upgrade gameplay lands.
        public const int DefaultFormationLevel = MaxFormationLevel;

        public static readonly string[] ClassicFormationIds = { "P", "M", "G", "C", "E", "H", "D", "S", "W", "Q" };

        [JsonProperty("activeFormationId")] public string ActiveFormationId { get; set; } = "P";
        [JsonProperty("bossActiveFormationId")] public string BossActiveFormationId { get; set; } = "P";
        [JsonProperty("unlockedFormations", ObjectCreationHandling = ObjectCreationHandling.Replace)] public List<string> UnlockedFormations { get; set; } = new(ClassicFormationIds);
        [JsonProperty("slotPetInstanceIds")] public string[] SlotPetInstanceIds { get; set; } = new string[PlayerSaveProfile.FormationSlotCount];
        [JsonProperty("formationSlots")] public Dictionary<string, string[]> FormationSlots { get; set; } = new(StringComparer.Ordinal);
        [JsonProperty("bossFormationSlots")] public Dictionary<string, string[]> BossFormationSlots { get; set; } = new(StringComparer.Ordinal);
        [JsonProperty("formationLevels")] public Dictionary<string, int> FormationLevels { get; set; } = new(StringComparer.Ordinal);
        [JsonProperty("activeHeroPetInstanceId")] public string ActiveHeroPetInstanceId { get; set; }
        [JsonProperty("extraTacticSlots")] public Dictionary<string, string> ExtraTacticSlots { get; set; } = new();
    }

    public sealed class SaveCompletionSummary
    {
        public int CollectedPetCount { get; set; }
        public int TotalPetCount { get; set; }
        public float CollectionRatio => TotalPetCount > 0 ? Math.Min(1f, (float)CollectedPetCount / TotalPetCount) : 0f;

        public int CompletedQuestCount { get; set; }
        public int TotalQuestCount { get; set; }
        public float QuestRatio => TotalQuestCount > 0 ? Math.Min(1f, (float)CompletedQuestCount / TotalQuestCount) : 0f;

        public int ClearedChallengeCount { get; set; }
        public int TotalChallengeCount { get; set; }
        public float ChallengeRatio => TotalChallengeCount > 0 ? Math.Min(1f, (float)ClearedChallengeCount / TotalChallengeCount) : 0f;

        public float OverallRatio
        {
            get
            {
                int parts = 0;
                float sum = 0f;
                if (TotalPetCount > 0) { sum += CollectionRatio; parts++; }
                if (TotalQuestCount > 0) { sum += QuestRatio; parts++; }
                if (TotalChallengeCount > 0) { sum += ChallengeRatio; parts++; }
                return parts > 0 ? sum / parts : 0f;
            }
        }
    }

    [Serializable]
    public sealed class PaperdollSaveData
    {
        public List<int> EquippedClothIds { get; set; } = new();
        public List<int> UnlockedClothIds { get; set; } = new();
        public List<int> UnlockedMountSkinIds { get; set; } = new();
        public List<int> UnlockedQiqiIds { get; set; } = new();
        public List<int> UnlockedUserCardSkinIds { get; set; } = new();
        public List<int> UnlockedPosterIds { get; set; } = new();
        public List<int> UnlockedBackgroundIds { get; set; } = new();
        public int ActivePosterId { get; set; } = 1;
        public int ActiveBackgroundId { get; set; } = 1;
        public bool BattleDecorInitialized { get; set; }

        public bool TryEquipBattleDecor(BlindBoxRewardKind kind, int id)
        {
            if (id < 1) return false;
            if (kind == BlindBoxRewardKind.LoadingPoster && UnlockedPosterIds.Contains(id)) ActivePosterId = id;
            else if (kind == BlindBoxRewardKind.BattleBackground && UnlockedBackgroundIds.Contains(id)) ActiveBackgroundId = id;
            else return false;
            return true;
        }

        // Older versions kept the two equipped styles in machine-wide preferences.
        public void ImportBattleDecor(int poster, int background)
        {
            if (BattleDecorInitialized) return;
            BattleDecorInitialized = true;
            if (poster > 1 && !UnlockedPosterIds.Contains(poster)) UnlockedPosterIds.Add(poster);
            if (background > 1 && !UnlockedBackgroundIds.Contains(background)) UnlockedBackgroundIds.Add(background);
            TryEquipBattleDecor(BlindBoxRewardKind.LoadingPoster, poster);
            TryEquipBattleDecor(BlindBoxRewardKind.BattleBackground, background);
        }

        public int ActiveUserCardSkinId { get; set; } = 1;
        public int ActiveMountSkinId { get; set; }
        public bool IsFlying { get; set; }
        public int FlyForm { get; set; } = 1;
        public int ActiveQiqiId { get; set; } = 30001;
        public bool QiqiFollowing { get; set; }
        public bool QiqiInitialized { get; set; }
        public string FollowPetInstanceId { get; set; } = "";

        internal void Normalize(PlayerSaveProfile save)
        {
            static List<int> Unique(List<int> ids) => ids?.Distinct().ToList() ?? new();
            UnlockedClothIds = Unique(UnlockedClothIds);
            EquippedClothIds = Unique(EquippedClothIds);
            UnlockedMountSkinIds = Unique(UnlockedMountSkinIds);
            UnlockedQiqiIds = Unique(UnlockedQiqiIds);
            UnlockedUserCardSkinIds = Unique(UnlockedUserCardSkinIds);
            UnlockedPosterIds = Unique(UnlockedPosterIds);
            UnlockedBackgroundIds = Unique(UnlockedBackgroundIds);
            if (!UnlockedPosterIds.Contains(1)) UnlockedPosterIds.Insert(0, 1);
            if (!UnlockedBackgroundIds.Contains(1)) UnlockedBackgroundIds.Insert(0, 1);
            if (ActivePosterId < 1 || !UnlockedPosterIds.Contains(ActivePosterId)) ActivePosterId = 1;
            if (ActiveBackgroundId < 1 || !UnlockedBackgroundIds.Contains(ActiveBackgroundId)) ActiveBackgroundId = 1;
            if (!UnlockedUserCardSkinIds.Contains(1)) UnlockedUserCardSkinIds.Insert(0, 1);
            if (ActiveUserCardSkinId < 1 || ActiveUserCardSkinId > 7 || !UnlockedUserCardSkinIds.Contains(ActiveUserCardSkinId))
                ActiveUserCardSkinId = 1;
            if (UnlockedClothIds.Count == 0)
            {
                UnlockedClothIds.AddRange(save.Gender == 1 ? new[] { 12, 13, 14 } : new[] { 8, 10, 11 });
                EquippedClothIds = new(UnlockedClothIds);
            }
            if (!UnlockedQiqiIds.Contains(30001)) UnlockedQiqiIds.Add(30001);
            if (!QiqiInitialized && save.PrologueStep >= PrologueStep.HospitalHeal)
            {
                QiqiFollowing = QiqiInitialized = true;
                ActiveQiqiId = 30001;
            }
            if (ActiveMountSkinId > 0) IsFlying = false;
            var pet = save.FindPet(FollowPetInstanceId);
            if (pet == null || pet.StorageZone == PetStorageZone.Released) FollowPetInstanceId = "";
        }
    }

    [Serializable]
    public sealed class SwimmingPoolSaveData
    {
        [JsonProperty("remainingSeconds")] public int RemainingSeconds { get; set; } = 900;
        [JsonProperty("doubleExpActive")] public bool DoubleExpActive { get; set; }
        [JsonProperty("selectedClothId")] public int SelectedClothId { get; set; }
        [JsonProperty("totalSwimSeconds")] public int TotalSwimSeconds { get; set; }
        [JsonProperty("completedSessions")] public int CompletedSessions { get; set; }

        public void Normalize(int gender)
        {
            if (RemainingSeconds <= 0 || RemainingSeconds > 900)
            {
                RemainingSeconds = 900;
                DoubleExpActive = false;
            }
            if (SelectedClothId != 1 && SelectedClothId != 2)
                SelectedClothId = gender == 1 ? 2 : 1;
            if (TotalSwimSeconds < 0) TotalSwimSeconds = 0;
            if (CompletedSessions < 0) CompletedSessions = 0;
        }
    }

    [Serializable]
    public sealed class PlayerSaveProfile
    {
        [JsonProperty("paperdoll")] public PaperdollSaveData Paperdoll { get; set; } = new();
        [JsonProperty("adventure")] public AdventureRecord Adventure { get; set; } = new();
        [JsonProperty("dailyDiamondTask")] public DailyDiamondTaskSaveData DailyDiamondTask { get; set; } = new();
        [JsonProperty("cosmeticBlindBox")] public CosmeticBlindBoxSaveData CosmeticBlindBox { get; set; } = new();
        [JsonProperty("swimmingPool")] public SwimmingPoolSaveData SwimmingPool { get; set; } = new();
        public const int CurrentSchema = 2;
        public const int BagHealCostPerPetGold = 100;

        // Missing in pre-prologue saves, which already have access to the world.
        [JsonProperty("prologue_step")] public PrologueStep PrologueStep { get; set; } = PrologueStep.Completed;
        public const int BagPageSize = 12;
        public const int BagPageCount = 5;
        public const int MaxBagCapacity = BagPageSize * BagPageCount;
        public const int DefaultBagCapacity = MaxBagCapacity;
        public const int DefaultBossBagCapacity = MaxBagCapacity;
        public const int FormationSlotCount = 5;

        public static bool IsActiveBagZone(PetStorageZone zone) =>
            zone == PetStorageZone.Bag || zone == PetStorageZone.BossBag;

        [JsonProperty("schema")] public int Schema { get; set; }
        [JsonProperty("slotIndex")] public int SlotIndex { get; set; } = 1;
        [JsonProperty("playerName")] public string PlayerName { get; set; } = "小奥奇";
        [JsonProperty("gender")] public int Gender { get; set; } // 0 = boy, 1 = girl
        [JsonProperty("starterUnitId")] public int StarterUnitId { get; set; } = ClassicStarterIds.XiaoBao;
        [JsonProperty("currentMapId")] public string CurrentMapId { get; set; } = "aoqi_square";
        [JsonProperty("createdUtc")] public string CreatedUtc { get; set; } = "";
        [JsonProperty("lastPlayedUtc")] public string LastPlayedUtc { get; set; } = "";

        // Currencies (extensible map)
        [JsonProperty("currencies")] public Dictionary<string, long> Currencies { get; set; } = new();

        // Main quest & progression tracking
        [JsonProperty("mainQuest")] public MainQuestProgress MainQuest { get; set; } = new();
        [JsonProperty("collectedUnitIds")] public List<int> CollectedUnitIds { get; set; } = new();
        [JsonProperty("clearedChallengeIds")] public List<string> ClearedChallengeIds { get; set; } = new();
        [JsonProperty("claimedRewardFlags")] public List<string> ClaimedRewardFlags { get; set; } = new();

        // Bag, boss-killer bag, warehouse, released storage & tactics
        [JsonProperty("bagCapacity")] public int BagCapacity { get; set; } = DefaultBagCapacity;
        [JsonProperty("bossBagCapacity")] public int BossBagCapacity { get; set; } = DefaultBossBagCapacity;
        [JsonProperty("nextPetSeq")] public int NextPetSeq { get; set; } = 1;
        [JsonProperty("ownedPets")] public List<OwnedPetInstance> OwnedPets { get; set; } = new();
        [JsonProperty("bagOrder")] public List<string> BagOrder { get; set; } = new();
        [JsonProperty("bossBagOrder")] public List<string> BossBagOrder { get; set; } = new();
        [JsonProperty("tactics")] public FormationSaveData Tactics { get; set; } = new();

        // Extensible nurturing & inventory containers
        [JsonProperty("sharedExpPool")] public long SharedExpPool { get; set; }
        [JsonProperty("starFragments")]
        public int StarFragments
        {
            get => (int)Math.Clamp(GetCurrency(CurrencyIds.StarShard), 0L, int.MaxValue);
            set => SetCurrency(CurrencyIds.StarShard, value);
        }
        [JsonProperty("cultivationRandomCursor", DefaultValueHandling = DefaultValueHandling.Ignore)] public long CultivationRandomCursor { get; set; }
        [JsonProperty("litMentorMask", DefaultValueHandling = DefaultValueHandling.Ignore)] public int LitMentorMask { get; set; }
        [JsonProperty("activeHuntMentor")] public int ActiveHuntMentor { get; set; }
        [JsonIgnore] public Dictionary<int, int> ItemInventory { get; set; } = new();
        readonly Dictionary<string, int> namedItems = new();

        // Keep existing quest keys and numeric cultivation IDs in the same v2 JSON object.
        [JsonProperty("itemInventory", ObjectCreationHandling = ObjectCreationHandling.Replace)]
        Dictionary<string, int> SavedItems
        {
            get
            {
                var result = new Dictionary<string, int>(namedItems);
                foreach (var pair in ItemInventory) result[pair.Key.ToString()] = pair.Value;
                return result;
            }
            set
            {
                namedItems.Clear();
                ItemInventory = new();
                // Merge retired ginseng fruit into the equivalent 10,000 XP stack on load.
                if (value != null)
                    foreach (var pair in value) AddItem(pair.Key == "327" ? "586" : pair.Key, pair.Value);
            }
        }
        [JsonProperty("ownedStarGods")] public List<StarGodInstance> OwnedStarGods { get; set; } = new();
        [JsonProperty("extData")] public Dictionary<string, string> ExtData { get; set; } = new();

        // Legacy v1 deserialization shims (read-only on load, never re-emitted in v2 JSON)
        long? _legacyGold;
        string _legacyQuestSummary;

        [JsonProperty("gold")]
        private long? LegacyGold
        {
            get => null;
            set => _legacyGold = value;
        }
        public bool ShouldSerializeLegacyGold() => false;

        [JsonProperty("questSummary")]
        private string LegacyQuestSummary
        {
            get => null;
            set => _legacyQuestSummary = value;
        }
        public bool ShouldSerializeLegacyQuestSummary() => false;

        [JsonIgnore]
        public long Gold
        {
            get => GetCurrency(CurrencyIds.Gold);
            set => SetCurrency(CurrencyIds.Gold, value);
        }

        [JsonIgnore]
        public string QuestSummary
        {
            get => MainQuest?.Summary ?? "序章 · 探索奥奇广场";
            set
            {
                MainQuest ??= new MainQuestProgress();
                MainQuest.Summary = value ?? "";
            }
        }

        public static PlayerSaveProfile CreateNew(
            int slotIndex,
            string playerName,
            int gender = 0,
            int starterUnitId = ClassicStarterIds.XiaoBao,
            string defaultMapId = "aoqi_square",
            int? starterMaxHp = null)
        {
            int normalizedStarter = ClassicStarterIds.Normalize(starterUnitId);
            string now = UtcNowString();
            string trimmed = string.IsNullOrWhiteSpace(playerName) ? $"小奥奇{slotIndex}" : playerName.Trim();

            var profile = new PlayerSaveProfile
            {
                Schema = CurrentSchema,
                Paperdoll = new PaperdollSaveData { BattleDecorInitialized = true },
                SlotIndex = Math.Max(1, slotIndex),
                PlayerName = trimmed,
                Gender = gender == 1 ? 1 : 0,
                StarterUnitId = normalizedStarter,
                CurrentMapId = string.IsNullOrWhiteSpace(defaultMapId) ? "aoqi_square" : defaultMapId,
                CreatedUtc = now,
                LastPlayedUtc = now,
                BagCapacity = DefaultBagCapacity,
                NextPetSeq = 1,
                MainQuest = new MainQuestProgress
                {
                    ChapterId = "ch0_prologue",
                    QuestId = "q001_explore_square",
                    StepIndex = 0,
                    Summary = "序章 · 探索奥奇广场"
                }
            };
            profile.Currencies[CurrencyIds.Gold] = 10000;

            int maxHp = starterMaxHp.HasValue && starterMaxHp.Value > 0
                ? starterMaxHp.Value
                : ClassicStarterIds.GetDefaultMaxHp(normalizedStarter);

            profile.AddPet(normalizedStarter, level: 1, maxHp: maxHp, initialHp: maxHp, autoDeployIfEmpty: true);
            profile.MigrateAndNormalize();
            return profile;
        }

        public static PlayerSaveProfile CreatePrologueSave(int slotIndex, string playerName,
            PetProgressionConfig progression, Aoqi.Core.UnitCatalog catalog,
            int gender = 0, int starterUnitId = ClassicStarterIds.XiaoBao)
        {
            const int level = 10;
            int id = ClassicStarterIds.Normalize(starterUnitId);
            int hp = PetProgressionService.ComputeMaxHp(progression, catalog, id, level);
            var profile = CreateNew(slotIndex, playerName, gender, id, "pet_center", hp);
            profile.PrologueStep = PrologueStep.IntroVision;
            profile.Paperdoll.QiqiFollowing = profile.Paperdoll.QiqiInitialized = false;
            profile.Gold = 0;
            profile.OwnedPets[0].Level = level;
            profile.OwnedPets[0].Exp = PetProgressionService.GetRequiredTotalExp(progression, id, level);
            return profile;
        }

        public static PlayerSaveProfile FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            var profile = JsonConvert.DeserializeObject<PlayerSaveProfile>(json);
            if (profile == null) return null;
            profile.MigrateAndNormalize();
            return profile;
        }

        public string ToJson(bool indented = true)
        {
            MigrateAndNormalize();
            return JsonConvert.SerializeObject(this, indented ? Formatting.Indented : Formatting.None);
        }

        public void MigrateAndNormalize()
        {
            bool wasLegacyV1 = Schema < CurrentSchema;

            if (SlotIndex <= 0) SlotIndex = 1;
            if (string.IsNullOrWhiteSpace(PlayerName)) PlayerName = $"小奥奇{SlotIndex}";
            Gender = Gender == 1 ? 1 : 0;
            StarterUnitId = ClassicStarterIds.Normalize(StarterUnitId);
            if (string.IsNullOrWhiteSpace(CurrentMapId)) CurrentMapId = "aoqi_square";
            if (string.IsNullOrEmpty(CreatedUtc)) CreatedUtc = string.IsNullOrEmpty(LastPlayedUtc) ? UtcNowString() : LastPlayedUtc;

            Currencies ??= new Dictionary<string, long>();
            if (_legacyGold.HasValue && !Currencies.ContainsKey(CurrencyIds.Gold))
                Currencies[CurrencyIds.Gold] = Math.Max(0, _legacyGold.Value);
            if (!Currencies.ContainsKey(CurrencyIds.Gold))
                Currencies[CurrencyIds.Gold] = 10000;
            _legacyGold = null;

            Adventure ??= new AdventureRecord();
            DailyDiamondTask ??= new DailyDiamondTaskSaveData();
            DailyDiamondTask.Normalize();
            CosmeticBlindBox ??= new CosmeticBlindBoxSaveData();
            CosmeticBlindBox.Normalize();
            SwimmingPool ??= new SwimmingPoolSaveData();
            SwimmingPool.Normalize(Gender);
            MainQuest ??= new MainQuestProgress();
            MainQuest.StoryBookmarks ??= new();
            MainQuest.CompletedQuestIds ??= new List<string>();
            if (!string.IsNullOrWhiteSpace(_legacyQuestSummary) && (wasLegacyV1 || string.IsNullOrWhiteSpace(MainQuest.Summary)))
                MainQuest.Summary = _legacyQuestSummary;
            if (string.IsNullOrWhiteSpace(MainQuest.Summary))
                MainQuest.Summary = "序章 · 探索奥奇广场";
            _legacyQuestSummary = null;

            CollectedUnitIds ??= new List<int>();
            ClearedChallengeIds ??= new List<string>();
            ClaimedRewardFlags ??= new List<string>();
            OwnedPets ??= new List<OwnedPetInstance>();
            BagOrder ??= new List<string>();
            BossBagOrder ??= new List<string>();
            ItemInventory ??= new();
            SharedExpPool = Math.Max(0, SharedExpPool);
            StarFragments = Math.Max(0, StarFragments);
            if (ActiveHuntMentor < 0 || ActiveHuntMentor > 4) ActiveHuntMentor = 0;
            OwnedStarGods ??= new List<StarGodInstance>();
            ExtData ??= new Dictionary<string, string>();

            // Older saves serialized the former 12/24 limits. Both tabs now have five full pages.
            BagCapacity = DefaultBagCapacity;
            BossBagCapacity = DefaultBossBagCapacity;
            if (NextPetSeq <= 0) NextPetSeq = 1;

            Tactics ??= new FormationSaveData();
            Tactics.UnlockedFormations ??= new List<string>(FormationSaveData.ClassicFormationIds);
            foreach (string fid in FormationSaveData.ClassicFormationIds)
            {
                if (!Tactics.UnlockedFormations.Contains(fid))
                    Tactics.UnlockedFormations.Add(fid);
            }
            if (string.IsNullOrWhiteSpace(Tactics.ActiveFormationId) || !Tactics.UnlockedFormations.Contains(Tactics.ActiveFormationId))
                Tactics.ActiveFormationId = Tactics.UnlockedFormations[0];
            if (string.IsNullOrWhiteSpace(Tactics.BossActiveFormationId) || !Tactics.UnlockedFormations.Contains(Tactics.BossActiveFormationId))
                Tactics.BossActiveFormationId = Tactics.UnlockedFormations[0];
            if (Tactics.SlotPetInstanceIds == null || Tactics.SlotPetInstanceIds.Length != FormationSlotCount)
            {
                var fixedSlots = new string[FormationSlotCount];
                if (Tactics.SlotPetInstanceIds != null)
                    Array.Copy(Tactics.SlotPetInstanceIds, fixedSlots, Math.Min(Tactics.SlotPetInstanceIds.Length, FormationSlotCount));
                Tactics.SlotPetInstanceIds = fixedSlots;
            }
            Tactics.FormationSlots ??= new Dictionary<string, string[]>(StringComparer.Ordinal);
            Tactics.BossFormationSlots ??= new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!Tactics.FormationSlots.ContainsKey(Tactics.ActiveFormationId))
            {
                var copy = new string[FormationSlotCount];
                Array.Copy(Tactics.SlotPetInstanceIds, copy, FormationSlotCount);
                Tactics.FormationSlots[Tactics.ActiveFormationId] = copy;
            }
            Tactics.FormationLevels ??= new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string fid in Tactics.UnlockedFormations)
            {
                if (!Tactics.FormationLevels.TryGetValue(fid, out int lv) || lv <= 0)
                    Tactics.FormationLevels[fid] = FormationSaveData.DefaultFormationLevel;
                else
                    Tactics.FormationLevels[fid] = Math.Clamp(lv, FormationSaveData.MinFormationLevel, FormationSaveData.MaxFormationLevel);
            }
            Tactics.ExtraTacticSlots ??= new Dictionary<string, string>();

            // Normalize individual pet instances & keep collection permanently in sync
            var petById = new Dictionary<string, OwnedPetInstance>(StringComparer.Ordinal);
            foreach (var pet in OwnedPets)
            {
                if (pet == null || pet.UnitId <= 0) continue;
                if (string.IsNullOrWhiteSpace(pet.InstanceId))
                    pet.InstanceId = AllocatePetInstanceId();
                pet.Level = Math.Max(1, Math.Min(100, pet.Level));
                pet.MaxHp = Math.Max(1, pet.MaxHp);
                pet.CurrentHp = Math.Max(0, Math.Min(pet.MaxHp, pet.CurrentHp));
                PetStatCalculator.NormalizeTalent(pet);
                pet.EquippedStarGodIds ??= new List<string>();
                pet.Extensions ??= new Dictionary<string, string>();
                if (pet.StorageZone == PetStorageZone.Released)
                    pet.IsElite = false;
                else if (pet.StorageZone == PetStorageZone.Bag && ClassicBossKillerIds.IsBossKiller(pet.UnitId))
                    pet.StorageZone = PetStorageZone.BossBag;
                else if (pet.StorageZone == PetStorageZone.BossBag && !ClassicBossKillerIds.IsBossKiller(pet.UnitId))
                    pet.StorageZone = PetStorageZone.Bag;
                petById[pet.InstanceId] = pet;
                RecordCollectedUnit(pet.UnitId);
            }

            NormalizeStarGods();

            // Upgrade legacy v1 saves that had zero pets so they immediately receive their classic starter
            if (OwnedPets.Count == 0 && wasLegacyV1)
            {
                int hp = ClassicStarterIds.GetDefaultMaxHp(StarterUnitId);
                var starter = AddPetInternal(StarterUnitId, 1, hp, hp, PetStorageZone.Bag);
                petById[starter.InstanceId] = starter;
                Tactics.SlotPetInstanceIds[0] = starter.InstanceId;
                Tactics.FormationSlots[Tactics.ActiveFormationId][0] = starter.InstanceId;
            }

            // Rebuild canonical BagOrder matching StorageZone == Bag
            var validBag = new List<string>();
            var seenBag = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in BagOrder)
            {
                if (!string.IsNullOrEmpty(id) && seenBag.Add(id) && petById.TryGetValue(id, out var p) && p.StorageZone == PetStorageZone.Bag)
                    validBag.Add(id);
            }
            foreach (var pet in OwnedPets)
            {
                if (pet != null && pet.StorageZone == PetStorageZone.Bag && seenBag.Add(pet.InstanceId))
                    validBag.Add(pet.InstanceId);
            }
            TrimOverflow(validBag, BagCapacity);
            BagOrder = validBag;

            // Rebuild canonical BossBagOrder matching StorageZone == BossBag
            var validBossBag = new List<string>();
            var seenBossBag = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in BossBagOrder)
            {
                if (!string.IsNullOrEmpty(id) && seenBossBag.Add(id) && petById.TryGetValue(id, out var p) && p.StorageZone == PetStorageZone.BossBag)
                    validBossBag.Add(id);
            }
            foreach (var pet in OwnedPets)
            {
                if (pet != null && pet.StorageZone == PetStorageZone.BossBag && seenBossBag.Add(pet.InstanceId))
                    validBossBag.Add(pet.InstanceId);
            }
            TrimOverflow(validBossBag, BossBagCapacity);
            BossBagOrder = validBossBag;

            // Legacy saves allowed up to 84. Prefer both active teams, then saved formations,
            // keeping the original relative order of the pets that remain in the bag.
            void TrimOverflow(List<string> order, int capacity)
            {
                if (order.Count <= capacity) return;
                var active = new HashSet<string>(StringComparer.Ordinal);
                var assigned = new HashSet<string>(StringComparer.Ordinal);
                void Include(Dictionary<string, string[]> formations, string activeId)
                {
                    foreach (var entry in formations)
                    {
                        if (entry.Value == null) continue;
                        assigned.UnionWith(entry.Value);
                        if (entry.Key == activeId) active.UnionWith(entry.Value);
                    }
                }
                Include(Tactics.FormationSlots, Tactics.ActiveFormationId);
                Include(Tactics.BossFormationSlots, Tactics.BossActiveFormationId);
                var overflow = order.OrderByDescending(active.Contains).ThenByDescending(assigned.Contains)
                    .Skip(capacity).ToHashSet(StringComparer.Ordinal);
                foreach (string id in overflow) petById[id].StorageZone = PetStorageZone.Warehouse;
                order.RemoveAll(overflow.Contains);
            }

            // Enforce Tactics invariant across ALL saved formations: only pets currently in Bag/BossBag can be deployed, and each pet at most once per formation
            void NormalizeSlots(string[] slots)
            {
                var seenDeployed = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < FormationSlotCount; i++)
                {
                    string id = slots[i];
                    if (string.IsNullOrEmpty(id)
                        || !seenDeployed.Add(id)
                        || !petById.TryGetValue(id, out var p)
                        || !IsActiveBagZone(p.StorageZone))
                    {
                        slots[i] = null;
                    }
                }
            }

            var normalizedMap = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var kv in Tactics.FormationSlots)
            {
                if (string.IsNullOrWhiteSpace(kv.Key)) continue;
                var fixedArr = new string[FormationSlotCount];
                if (kv.Value != null)
                    Array.Copy(kv.Value, fixedArr, Math.Min(kv.Value.Length, FormationSlotCount));
                NormalizeSlots(fixedArr);
                normalizedMap[kv.Key] = fixedArr;
            }
            if (!normalizedMap.ContainsKey(Tactics.ActiveFormationId))
            {
                var activeCopy = new string[FormationSlotCount];
                Array.Copy(Tactics.SlotPetInstanceIds, activeCopy, FormationSlotCount);
                NormalizeSlots(activeCopy);
                normalizedMap[Tactics.ActiveFormationId] = activeCopy;
            }
            Tactics.FormationSlots = normalizedMap;
            Tactics.SlotPetInstanceIds = Tactics.FormationSlots[Tactics.ActiveFormationId];

            var normalizedBossMap = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var kv in Tactics.BossFormationSlots)
            {
                if (string.IsNullOrWhiteSpace(kv.Key)) continue;
                var fixedArr = new string[FormationSlotCount];
                if (kv.Value != null)
                    Array.Copy(kv.Value, fixedArr, Math.Min(kv.Value.Length, FormationSlotCount));
                NormalizeSlots(fixedArr);
                normalizedBossMap[kv.Key] = fixedArr;
            }
            if (!normalizedBossMap.ContainsKey(Tactics.BossActiveFormationId))
                normalizedBossMap[Tactics.BossActiveFormationId] = new string[FormationSlotCount];
            Tactics.BossFormationSlots = normalizedBossMap;

            // Deduplicate progression lists
            (Paperdoll ??= new()).Normalize(this);
            CollectedUnitIds = CollectedUnitIds.Where(id => id > 0).Distinct().OrderBy(id => id).ToList();
            ClearedChallengeIds = ClearedChallengeIds.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal).ToList();
            Adventure.Normalize(ClearedChallengeIds);
            ClaimedRewardFlags = ClaimedRewardFlags.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal).ToList();
            MainQuest.CompletedQuestIds = MainQuest.CompletedQuestIds.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.Ordinal).ToList();

            Schema = CurrentSchema;
        }

        // --- Currency Helpers ---
        public long GetCurrency(string currencyId)
        {
            if (string.IsNullOrWhiteSpace(currencyId) || Currencies == null) return 0;
            return Currencies.TryGetValue(currencyId, out long v) ? v : 0;
        }

        public void SetCurrency(string currencyId, long value)
        {
            if (string.IsNullOrWhiteSpace(currencyId)) return;
            Currencies ??= new Dictionary<string, long>();
            Currencies[currencyId] = Math.Max(0, value);
        }

        public long AddCurrency(string currencyId, long delta)
        {
            long next = Math.Max(0, GetCurrency(currencyId) + delta);
            SetCurrency(currencyId, next);
            return next;
        }

        // Slot references are authoritative. Repair old saves in pet/slot order.
        void NormalizeStarGods()
        {
            var byId = new Dictionary<string, StarGodInstance>();
            OwnedStarGods.RemoveAll(x => x == null);
            foreach (var star in OwnedStarGods)
            {
                if (string.IsNullOrWhiteSpace(star.InstanceId) || byId.ContainsKey(star.InstanceId))
                    star.InstanceId = Guid.NewGuid().ToString("N");
                byId.Add(star.InstanceId, star);
                star.EquippedPetInstanceId = null;
                star.Level = Math.Clamp(star.Level, 1, 6);
                star.Exp = star.Level == 6 ? 0 : Math.Clamp(star.Exp, 0L, int.MaxValue);
            }
            foreach (var pet in OwnedPets)
            {
                if (pet?.EquippedStarGodIds == null) continue;
                var slots = pet.EquippedStarGodIds;
                int limit = pet.CultivationRuleVersion == CultivationV1Catalog.Version ? 6 : PetCultivationService.MaxStarGodSlots;
                if (slots.Count > limit) slots.RemoveRange(limit, slots.Count - limit);
                var configs = new HashSet<int>();
                for (int i = 0; i < slots.Count; i++)
                {
                    if (slots[i] == null || !byId.TryGetValue(slots[i], out var star)
                        || star.EquippedPetInstanceId != null || star.CultivationQuarantined || star.AwaitingPickup
                        || !CultivationConfigs.Equippable(star.ConfigId)
                        || !configs.Add(star.ConfigId)) slots[i] = null;
                    else star.EquippedPetInstanceId = pet.InstanceId;
                }
            }
        }

        // --- Item Inventory Helpers ---
        public int GetItemCount(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId) || ItemInventory == null) return 0;
            return NumericId(itemId, out int id) ? ItemInventory.GetValueOrDefault(id) : namedItems.GetValueOrDefault(itemId);
        }

        static bool NumericId(string key, out int id) => int.TryParse(key, out id) && id.ToString() == key;

        public int AddItem(string itemId, int delta)
        {
            if (string.IsNullOrWhiteSpace(itemId)) return 0;
            ItemInventory ??= new();
            int next = (int)Math.Min(int.MaxValue, Math.Max(0L, (long)GetItemCount(itemId) + delta));
            if (NumericId(itemId, out int id))
            {
                if (next == 0) ItemInventory.Remove(id);
                else ItemInventory[id] = next;
            }
            else if (next == 0) namedItems.Remove(itemId);
            else namedItems[itemId] = next;
            return next;
        }

        // --- Pet Storage & Collection Operations ---
        public OwnedPetInstance FindPet(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId) || OwnedPets == null) return null;
            for (int i = 0; i < OwnedPets.Count; i++)
            {
                if (string.Equals(OwnedPets[i].InstanceId, instanceId, StringComparison.Ordinal))
                    return OwnedPets[i];
            }
            return null;
        }

        public List<OwnedPetInstance> GetBagPets()
        {
            var result = new List<OwnedPetInstance>();
            if (BagOrder == null) return result;
            foreach (string id in BagOrder)
            {
                var p = FindPet(id);
                if (p != null && p.StorageZone == PetStorageZone.Bag)
                    result.Add(p);
            }
            return result;
        }

        public List<OwnedPetInstance> GetBossBagPets()
        {
            var result = new List<OwnedPetInstance>();
            if (BossBagOrder == null) return result;
            foreach (string id in BossBagOrder)
            {
                var p = FindPet(id);
                if (p != null && p.StorageZone == PetStorageZone.BossBag)
                    result.Add(p);
            }
            return result;
        }

        public List<OwnedPetInstance> GetAllActiveBagPets()
        {
            var result = GetBagPets();
            result.AddRange(GetBossBagPets());
            return result;
        }

        public List<OwnedPetInstance> GetWarehousePets(bool eliteOnly = false)
        {
            var result = new List<OwnedPetInstance>();
            if (OwnedPets == null) return result;
            foreach (var p in OwnedPets)
            {
                if (p == null || p.StorageZone != PetStorageZone.Warehouse) continue;
                if (eliteOnly && !p.IsElite) continue;
                result.Add(p);
            }
            return result;
        }

        public List<OwnedPetInstance> GetReleasedPets()
        {
            var result = new List<OwnedPetInstance>();
            if (OwnedPets == null) return result;
            foreach (var p in OwnedPets)
            {
                if (p != null && p.StorageZone == PetStorageZone.Released)
                    result.Add(p);
            }
            return result;
        }

        public OwnedPetInstance AddPet(
            int unitId,
            int level = 1,
            int maxHp = 1500,
            int? initialHp = null,
            bool autoDeployIfEmpty = false)
        {
            if (unitId <= 0) throw new ArgumentOutOfRangeException(nameof(unitId));
            bool isBossKiller = ClassicBossKillerIds.IsBossKiller(unitId);
            PetStorageZone zone;
            if (isBossKiller)
            {
                BossBagOrder ??= new List<string>();
                zone = BossBagOrder.Count < BossBagCapacity ? PetStorageZone.BossBag : PetStorageZone.Warehouse;
            }
            else
            {
                BagOrder ??= new List<string>();
                zone = BagOrder.Count < BagCapacity ? PetStorageZone.Bag : PetStorageZone.Warehouse;
            }

            var pet = AddPetInternal(unitId, level, maxHp, initialHp ?? maxHp, zone);
            if (zone == PetStorageZone.Bag)
                BagOrder.Add(pet.InstanceId);
            else if (zone == PetStorageZone.BossBag)
                BossBagOrder.Add(pet.InstanceId);

            if (autoDeployIfEmpty && IsActiveBagZone(zone) && GetDeployedPets().Count == 0)
                DeployPetToSlot(pet.InstanceId, 0);

            return pet;
        }

        public bool MovePetToWarehouse(string instanceId)
        {
            var pet = FindPet(instanceId);
            if (pet == null || !IsActiveBagZone(pet.StorageZone)) return false;
            pet.StorageZone = PetStorageZone.Warehouse;
            BagOrder?.Remove(instanceId);
            BossBagOrder?.Remove(instanceId);
            UndeployPet(instanceId);
            return true;
        }

        public bool MovePetToBag(string instanceId)
        {
            var pet = FindPet(instanceId);
            if (pet == null || pet.StorageZone != PetStorageZone.Warehouse) return false;
            if (ClassicBossKillerIds.IsBossKiller(pet.UnitId))
            {
                BossBagOrder ??= new List<string>();
                if (BossBagOrder.Count >= BossBagCapacity) return false;
                pet.StorageZone = PetStorageZone.BossBag;
                if (!BossBagOrder.Contains(instanceId))
                    BossBagOrder.Add(instanceId);
                return true;
            }
            BagOrder ??= new List<string>();
            if (BagOrder.Count >= BagCapacity) return false;
            pet.StorageZone = PetStorageZone.Bag;
            if (!BagOrder.Contains(instanceId))
                BagOrder.Add(instanceId);
            return true;
        }

        public bool ReleasePet(string instanceId)
        {
            var pet = FindPet(instanceId);
            if (pet == null || pet.StorageZone == PetStorageZone.Released) return false;
            pet.StorageZone = PetStorageZone.Released;
            pet.IsElite = false;
            pet.ReleasedUtc = UtcNowString();
            BagOrder?.Remove(instanceId);
            BossBagOrder?.Remove(instanceId);
            UndeployPet(instanceId);
            // Note: CollectedUnitIds is intentionally NOT modified — collection history is permanent.
            return true;
        }

        public bool RestoreReleasedPet(string instanceId)
        {
            var pet = FindPet(instanceId);
            if (pet == null || pet.StorageZone != PetStorageZone.Released) return false;
            pet.StorageZone = PetStorageZone.Warehouse;
            pet.ReleasedUtc = null;
            return true;
        }

        public bool SetPetElite(string instanceId, bool isElite)
        {
            var pet = FindPet(instanceId);
            if (pet == null || pet.StorageZone == PetStorageZone.Released) return false;
            pet.IsElite = isElite;
            return true;
        }

        // --- Out-of-Battle HP Persistence & Healing ---
        public bool HealPet(string instanceId, int amount = -1)
        {
            var pet = FindPet(instanceId);
            if (pet == null || pet.StorageZone == PetStorageZone.Released) return false;
            int target = amount < 0 ? pet.MaxHp : Math.Min(pet.MaxHp, pet.CurrentHp + amount);
            if (target == pet.CurrentHp) return false;
            pet.CurrentHp = Math.Max(0, target);
            return true;
        }

        public int CountInjuredBagPets() => GetAllActiveBagPets().Count(pet => pet.CurrentHp < pet.MaxHp);

        public bool TryHealAllBagPetsPaid(out int healedCount, out int goldCost)
        {
            healedCount = 0;
            goldCost = CountInjuredBagPets() * BagHealCostPerPetGold;
            if (goldCost == 0) return true;
            if (Gold < goldCost) return false;
            Gold -= goldCost;
            healedCount = HealAllBagPets();
            return true;
        }

        public int HealAllBagPets()
        {
            int healedCount = 0;
            foreach (var pet in GetAllActiveBagPets())
            {
                if (pet.CurrentHp < pet.MaxHp)
                {
                    pet.CurrentHp = pet.MaxHp;
                    healedCount++;
                }
            }
            return healedCount;
        }

        public void SyncPostBattleHp(IReadOnlyDictionary<string, int> remainingHpByInstanceId)
        {
            if (remainingHpByInstanceId == null) return;
            foreach (var kv in remainingHpByInstanceId)
            {
                var pet = FindPet(kv.Key);
                if (pet == null) continue;
                pet.CurrentHp = Math.Max(0, Math.Min(pet.MaxHp, kv.Value));
            }
        }

        // --- Tactics / Formation Operations ---
        public string GetActiveFormationId(bool bossTactics = false)
        {
            Tactics ??= new FormationSaveData();
            string fid = bossTactics ? Tactics.BossActiveFormationId : Tactics.ActiveFormationId;
            return string.IsNullOrWhiteSpace(fid) ? "P" : fid;
        }

        public string[] GetFormationSlots(string formationId = null, bool bossTactics = false)
        {
            Tactics ??= new FormationSaveData();
            var map = bossTactics
                ? (Tactics.BossFormationSlots ??= new Dictionary<string, string[]>(StringComparer.Ordinal))
                : (Tactics.FormationSlots ??= new Dictionary<string, string[]>(StringComparer.Ordinal));
            string activeFid = GetActiveFormationId(bossTactics);
            string fid = string.IsNullOrWhiteSpace(formationId) ? activeFid : formationId;
            if (string.IsNullOrWhiteSpace(fid)) fid = "P";

            if (!map.TryGetValue(fid, out var slots) || slots == null || slots.Length != FormationSlotCount)
            {
                var fixedSlots = new string[FormationSlotCount];
                if (slots != null)
                    Array.Copy(slots, fixedSlots, Math.Min(slots.Length, FormationSlotCount));
                else if (!bossTactics && string.Equals(fid, Tactics.ActiveFormationId, StringComparison.Ordinal) && Tactics.SlotPetInstanceIds != null)
                    Array.Copy(Tactics.SlotPetInstanceIds, fixedSlots, Math.Min(Tactics.SlotPetInstanceIds.Length, FormationSlotCount));
                slots = fixedSlots;
                map[fid] = slots;
            }

            if (!bossTactics && string.Equals(fid, Tactics.ActiveFormationId, StringComparison.Ordinal))
                Tactics.SlotPetInstanceIds = slots;

            return slots;
        }

        public bool SetFormation(string formationId, bool bossTactics = false)
        {
            if (string.IsNullOrWhiteSpace(formationId)) return false;
            if (Tactics?.UnlockedFormations == null || !Tactics.UnlockedFormations.Contains(formationId)) return false;
            // Ensure current active formation's slots are preserved before switching
            GetFormationSlots(GetActiveFormationId(bossTactics), bossTactics);
            if (bossTactics)
            {
                Tactics.BossActiveFormationId = formationId;
                GetFormationSlots(formationId, bossTactics: true);
            }
            else
            {
                Tactics.ActiveFormationId = formationId;
                Tactics.SlotPetInstanceIds = GetFormationSlots(formationId, bossTactics: false);
            }
            return true;
        }

        public bool UnlockFormation(string formationId)
        {
            if (string.IsNullOrWhiteSpace(formationId)) return false;
            Tactics ??= new FormationSaveData();
            Tactics.UnlockedFormations ??= new List<string>();
            Tactics.FormationLevels ??= new Dictionary<string, int>(StringComparer.Ordinal);
            if (!Tactics.FormationLevels.ContainsKey(formationId))
                Tactics.FormationLevels[formationId] = FormationSaveData.DefaultFormationLevel;
            if (Tactics.UnlockedFormations.Contains(formationId)) return false;
            Tactics.UnlockedFormations.Add(formationId);
            return true;
        }

        public int GetFormationLevel(string formationId = null)
        {
            Tactics ??= new FormationSaveData();
            string fid = string.IsNullOrWhiteSpace(formationId)
                ? (string.IsNullOrWhiteSpace(Tactics.ActiveFormationId) ? "P" : Tactics.ActiveFormationId)
                : formationId;
            Tactics.FormationLevels ??= new Dictionary<string, int>(StringComparer.Ordinal);
            if (!Tactics.FormationLevels.TryGetValue(fid, out int lv) || lv <= 0)
            {
                lv = FormationSaveData.DefaultFormationLevel;
                Tactics.FormationLevels[fid] = lv;
            }
            return Math.Clamp(lv, FormationSaveData.MinFormationLevel, FormationSaveData.MaxFormationLevel);
        }

        public void SetFormationLevel(string formationId, int level)
        {
            if (string.IsNullOrWhiteSpace(formationId)) return;
            Tactics ??= new FormationSaveData();
            Tactics.FormationLevels ??= new Dictionary<string, int>(StringComparer.Ordinal);
            Tactics.FormationLevels[formationId] = Math.Clamp(level, FormationSaveData.MinFormationLevel, FormationSaveData.MaxFormationLevel);
        }

        public bool DeployPetToSlot(string instanceId, int slotIndex, string formationId = null, bool bossTactics = false)
        {
            if (slotIndex < 0 || slotIndex >= FormationSlotCount) return false;
            var pet = FindPet(instanceId);
            if (pet == null || !IsActiveBagZone(pet.StorageZone)) return false;

            var slots = GetFormationSlots(formationId, bossTactics);
            // Remove from any previous slot in this formation so one pet instance never occupies two slots
            int prevSlot = GetDeployedSlotIndex(instanceId, formationId, bossTactics);
            if (prevSlot == slotIndex) return true;
            if (prevSlot >= 0)
            {
                // Swap with existing occupant if any
                string displaced = slots[slotIndex];
                slots[prevSlot] = displaced;
            }
            slots[slotIndex] = instanceId;
            return true;
        }

        public bool SwapFormationSlots(int slotA, int slotB, string formationId = null, bool bossTactics = false)
        {
            if (slotA < 0 || slotA >= FormationSlotCount || slotB < 0 || slotB >= FormationSlotCount || slotA == slotB)
                return false;
            var slots = GetFormationSlots(formationId, bossTactics);
            string tmp = slots[slotA];
            slots[slotA] = slots[slotB];
            slots[slotB] = tmp;
            return true;
        }

        public void ClearFormationSlots(string formationId = null, bool bossTactics = false)
        {
            var slots = GetFormationSlots(formationId, bossTactics);
            for (int i = 0; i < FormationSlotCount; i++)
                slots[i] = null;
        }

        public bool UndeploySlot(int slotIndex, string formationId = null, bool bossTactics = false)
        {
            if (slotIndex < 0 || slotIndex >= FormationSlotCount) return false;
            var slots = GetFormationSlots(formationId, bossTactics);
            if (string.IsNullOrEmpty(slots[slotIndex])) return false;
            slots[slotIndex] = null;
            return true;
        }

        public bool UndeployPet(string instanceId)
        {
            if (string.IsNullOrEmpty(instanceId) || Tactics == null) return false;
            bool removed = false;
            if (Tactics.SlotPetInstanceIds != null)
            {
                for (int i = 0; i < Tactics.SlotPetInstanceIds.Length; i++)
                {
                    if (string.Equals(Tactics.SlotPetInstanceIds[i], instanceId, StringComparison.Ordinal))
                    {
                        Tactics.SlotPetInstanceIds[i] = null;
                        removed = true;
                    }
                }
            }
            if (Tactics.FormationSlots != null)
            {
                foreach (var slots in Tactics.FormationSlots.Values)
                {
                    if (slots == null) continue;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (string.Equals(slots[i], instanceId, StringComparison.Ordinal))
                        {
                            slots[i] = null;
                            removed = true;
                        }
                    }
                }
            }
            if (Tactics.BossFormationSlots != null)
            {
                foreach (var slots in Tactics.BossFormationSlots.Values)
                {
                    if (slots == null) continue;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (string.Equals(slots[i], instanceId, StringComparison.Ordinal))
                        {
                            slots[i] = null;
                            removed = true;
                        }
                    }
                }
            }
            return removed;
        }

        public int GetDeployedSlotIndex(string instanceId, string formationId = null, bool bossTactics = false)
        {
            if (string.IsNullOrEmpty(instanceId) || Tactics == null) return -1;
            var slots = GetFormationSlots(formationId, bossTactics);
            for (int i = 0; i < slots.Length; i++)
            {
                if (string.Equals(slots[i], instanceId, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }

        public bool IsPetDeployed(string instanceId, string formationId = null, bool bossTactics = false) =>
            GetDeployedSlotIndex(instanceId, formationId, bossTactics) >= 0;

        public List<(int SlotIndex, OwnedPetInstance Pet)> GetDeployedPets(string formationId = null, bool bossTactics = false)
        {
            var list = new List<(int, OwnedPetInstance)>();
            if (Tactics == null) return list;
            var slots = GetFormationSlots(formationId, bossTactics);
            for (int i = 0; i < slots.Length; i++)
            {
                string id = slots[i];
                if (string.IsNullOrEmpty(id)) continue;
                var pet = FindPet(id);
                if (pet != null && IsActiveBagZone(pet.StorageZone))
                    list.Add((i, pet));
            }
            return list;
        }

        public int[] GetTeamUnitIds(string formationId = null, bool bossTactics = false)
        {
            var ids = new int[FormationSlotCount];
            if (Tactics == null) return ids;
            var slots = GetFormationSlots(formationId, bossTactics);
            for (int i = 0; i < FormationSlotCount; i++)
            {
                var pet = FindPet(slots[i]);
                ids[i] = (pet != null && IsActiveBagZone(pet.StorageZone)) ? pet.UnitId : 0;
            }
            return ids;
        }

        // --- Progression & Completion ---
        public bool RecordCollectedUnit(int unitId)
        {
            if (unitId <= 0) return false;
            CollectedUnitIds ??= new List<int>();
            if (CollectedUnitIds.Contains(unitId)) return false;
            CollectedUnitIds.Add(unitId);
            CollectedUnitIds.Sort();
            return true;
        }

        public bool MarkQuestCompleted(string questId, string nextQuestId = null, string nextSummary = null)
        {
            if (string.IsNullOrWhiteSpace(questId)) return false;
            MainQuest ??= new MainQuestProgress();
            MainQuest.StoryBookmarks ??= new();
            MainQuest.CompletedQuestIds ??= new List<string>();
            bool added = false;
            if (!MainQuest.CompletedQuestIds.Contains(questId))
            {
                MainQuest.CompletedQuestIds.Add(questId);
                added = true;
            }
            if (!string.IsNullOrWhiteSpace(nextQuestId))
            {
                MainQuest.QuestId = nextQuestId;
                MainQuest.StepIndex = 0;
            }
            if (!string.IsNullOrWhiteSpace(nextSummary))
                MainQuest.Summary = nextSummary;
            return added;
        }

        public void RecordBattleVictory(string challengeId, bool countsForAdventure)
        {
            // First-clear rewards are unique, but every real victory counts, including rematches.
            if (countsForAdventure)
            {
                Adventure.RecordWin();
                DailyDiamondTaskService.RecordEvent(this, DailyTaskKind.Battle);
            }
            MarkChallengeCleared(challengeId);
        }

        public bool MarkChallengeCleared(string challengeId)
        {
            if (string.IsNullOrWhiteSpace(challengeId)) return false;
            ClearedChallengeIds ??= new List<string>();
            if (ClearedChallengeIds.Contains(challengeId)) return false;
            ClearedChallengeIds.Add(challengeId);
            return true;
        }

        public bool HasClaimedReward(string claimFlagId)
        {
            if (string.IsNullOrWhiteSpace(claimFlagId) || ClaimedRewardFlags == null) return false;
            return ClaimedRewardFlags.Contains(claimFlagId);
        }

        public SaveCompletionSummary ComputeCompletion(int totalCatalogUnits, int totalMainQuests = 0, int totalChallenges = 0)
        {
            return new SaveCompletionSummary
            {
                CollectedPetCount = CollectedUnitIds?.Count ?? 0,
                TotalPetCount = Math.Max(0, totalCatalogUnits),
                CompletedQuestCount = MainQuest?.CompletedQuestIds?.Count ?? 0,
                TotalQuestCount = Math.Max(0, totalMainQuests),
                ClearedChallengeCount = ClearedChallengeIds?.Count ?? 0,
                TotalChallengeCount = Math.Max(0, totalChallenges)
            };
        }

        // --- Internal Helpers ---
        OwnedPetInstance AddPetInternal(int unitId, int level, int maxHp, int initialHp, PetStorageZone zone)
        {
            int clampedMaxHp = Math.Max(1, maxHp);
            var pet = new OwnedPetInstance
            {
                InstanceId = AllocatePetInstanceId(),
                UnitId = unitId,
                Level = Math.Max(1, Math.Min(100, level)),
                Exp = 0,
                MaxHp = clampedMaxHp,
                CurrentHp = Math.Max(0, Math.Min(clampedMaxHp, initialHp)),
                StorageZone = zone,
                IsElite = false,
                ObtainedUtc = UtcNowString()
            };
            PetStatCalculator.NormalizeTalent(pet);
            OwnedPets.Add(pet);
            RecordCollectedUnit(unitId);
            return pet;
        }

        string AllocatePetInstanceId()
        {
            string id;
            do
            {
                id = $"pet_{NextPetSeq:D4}";
                NextPetSeq++;
            } while (FindPet(id) != null);
            return id;
        }

        static string UtcNowString() => DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm");
    }
}
