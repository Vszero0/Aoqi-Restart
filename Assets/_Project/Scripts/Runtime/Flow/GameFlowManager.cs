using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Collection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Aoqi.Runtime.Flow
{
    /// <summary>
    /// Transition contract passed from WorldScene into BattleSandbox / BattleScene.
    /// Carries real Bag pet instance IDs, persisted out-of-battle HP, and victory rewards.
    /// </summary>
    [Serializable]
    public sealed class BattleTransitionRequest
    {
        public string ChallengeId;
        public string Title;
        public string ReturnMapId;
        public string BattleBgAsset;
        public string FormationA = "P";
        public string FormationB = "P";
        public string[] TeamAPetInstanceIds = new string[PlayerSaveProfile.FormationSlotCount];
        public int[] TeamAUnitIds = new int[PlayerSaveProfile.FormationSlotCount];
        public int[] TeamAInitialHp = new int[PlayerSaveProfile.FormationSlotCount];
        public int[] TeamBUnitIds = new int[PlayerSaveProfile.FormationSlotCount];
        public int[] TeamBLevels = new int[PlayerSaveProfile.FormationSlotCount];
        public bool[] TeamBIsBoss;
        public int[] TeamBBossHpMultiplierBP;
        public int[] TeamBBossAttackMultiplierBP;
        public int[] TeamBFixedMaxHp;
        public int[] TeamBInitialHp;
        public int[] TeamBVisualUnitIds;
        public int TeamAExtraDamageBp;
        public int RoundLimitOverride;
        public bool SurviveWinOnRoundLimit;
        public bool AllowCapture;
        public string ReturnSceneName, ReturnToPanel, WildHabitatId, WildEncounterId, ChallengeTopicId;
        public int WildUnitId, WildLevel;
        public int QuestId;
        public string QuestAction;
        public bool QuestInWorldLoop;
        public bool IsPreviewSession;
        public bool IsPrologueVision;
        public bool IsTrialDuel;
        public int[] TeamALevels = new int[PlayerSaveProfile.FormationSlotCount];
        public int ChallengeStageIndex = -1;

        internal void CopyRouteFrom(BattleTransitionRequest source)
        {
            IsTrialDuel = source.IsTrialDuel;
            TeamALevels = (int[])source.TeamALevels.Clone();
            ChallengeStageIndex = source.ChallengeStageIndex;
            TeamBIsBoss = source.TeamBIsBoss;
            TeamBBossHpMultiplierBP = source.TeamBBossHpMultiplierBP;
            TeamBBossAttackMultiplierBP = source.TeamBBossAttackMultiplierBP;
            TeamBFixedMaxHp = source.TeamBFixedMaxHp;
            TeamBInitialHp = source.TeamBInitialHp;
            TeamBVisualUnitIds = source.TeamBVisualUnitIds;
            TeamAExtraDamageBp = source.TeamAExtraDamageBp;
            RoundLimitOverride = source.RoundLimitOverride;
            SurviveWinOnRoundLimit = source.SurviveWinOnRoundLimit;
            ReturnSceneName = source.ReturnSceneName;
            ReturnToPanel = source.ReturnToPanel;
            WildHabitatId = source.WildHabitatId;
            WildEncounterId = source.WildEncounterId;
            WildUnitId = source.WildUnitId;
            WildLevel = source.WildLevel;
            ChallengeTopicId = source.ChallengeTopicId;
            QuestId = source.QuestId;
            QuestAction = source.QuestAction;
            QuestInWorldLoop = source.QuestInWorldLoop;
            IsPreviewSession = source.IsPreviewSession;
            IsPrologueVision = source.IsPrologueVision;
        }
        public bool IsSimulatedInSandbox;
        internal bool CountsForAdventure => !IsSimulatedInSandbox && !IsTrialDuel && !IsPreviewSession && !IsPrologueVision;
        public uint Seed = 2013;
        public string RewardClaimFlagId;
        public List<RewardEntry> RewardsOnWin = new();
    }

    /// <summary>
    /// Settlement payload returned from Battle back to WorldScene.
    /// </summary>
    [Serializable]
    public sealed class BattleTransitionResult
    {
        public string ChallengeId;
        public bool Victory;
        public int TotalDamageToEnemies;
        public Dictionary<string, int> RemainingHpByInstanceId = new();
        public List<PetExpChange> ExpChanges = new();
        public RewardGrantResult GrantedRewards;
        public string SummaryText;
    }

    /// <summary>
    /// Persistent session manager auto-bootstrapped before any scene loads.
    /// Pressing Play directly in TitleScene, WorldScene, or BattleSandbox works with zero null references.
    /// </summary>
    public sealed class GameFlowManager : MonoBehaviour
    {
        public const string TitleSceneName = "TitleScene";
        public const string WorldSceneName = "WorldScene";
        public const string BattleSceneName = "BattleSandbox";
        public const int MaxSaveSlots = 3;

        public static GameFlowManager Instance { get; private set; }

        public PlayerSaveProfile ActiveSave { get; private set; }
        public UnitCatalog FullUnitCatalog { get; private set; }
        public CultivationV1Catalog CultivationV1 { get; private set; }
        public CultivationConfigs Cultivation { get; private set; }
        public PetProgressionConfig ProgressionConfig { get; private set; }
        public BattleTransitionRequest PendingBattle { get; private set; }
        public BattleTransitionResult LastBattleResult { get; private set; }

        public event Action<PlayerSaveProfile> OnSaveUpdated;
        public event Action<RewardGrantResult> OnRewardsGranted;

        string SaveDir => Path.Combine(Application.persistentDataPath, "saves");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BootstrapBeforeSceneLoad()
        {
            EnsureInstance();
        }

        public static GameFlowManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            var existing = FindObjectOfType<GameFlowManager>();
            if (existing != null)
            {
                Instance = existing;
                DontDestroyOnLoad(existing.gameObject);
                existing.InitializeIfNeeded();
                return existing;
            }
            var go = new GameObject("GameFlowManager");
            var mgr = go.AddComponent<GameFlowManager>();
            mgr.InitializeIfNeeded();
            return mgr;
        }

        bool initialized;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            InitializeIfNeeded();
        }

        void InitializeIfNeeded()
        {
            if (initialized) return;
            initialized = true;
            Directory.CreateDirectory(SaveDir);
            ProgressionConfig = LoadProgression();
            CultivationV1 = CultivationV1Catalog.Load(ConfigPath("cultivation-v1"));
            Cultivation = CultivationConfigs.Parse(File.ReadAllText(ConfigPath("stargod-classic.json")),
                File.ReadAllText(ConfigPath("cultivation-items.json")));
            LoadUnitCatalog();
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        void OnDestroy()
        {
            if (Instance == this)
                SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // When pressing Play directly on WorldScene in Editor, guarantee a valid ActiveSave.
            if (string.Equals(scene.name, WorldSceneName, StringComparison.Ordinal))
                EnsureDefaultDevSave();
        }

        Scene clockScene;
        bool inWorld, inBattle, clockPaused, skipClockFrame;
        PlayerSaveProfile unsavedTime;
        BattleRuleSetV1 adventureRules;

        void Update()
        {
            if (skipClockFrame) { skipClockFrame = false; return; }
            if (ActiveSave == null || clockPaused || Time.timeScale <= 0f ||
                (!Application.isEditor && !Application.isFocused) || Aoqi.Runtime.UI.SceneLoadingOverlay.IsLoading ||
                IsPreviewBattleActive || ActiveTrial != null || PendingBattle?.CountsForAdventure == false) return;

            // Direct Play and additive loads need not produce a Single sceneLoaded callback.
            // Read the name only on a change, since Unity allocates a string for it.
            var scene = SceneManager.GetActiveScene();
            if (scene != clockScene)
            {
                clockScene = scene;
                string name = scene.name;
                inWorld = name == WorldSceneName;
                inBattle = name == BattleSceneName;
            }
            if (!inWorld && !(inBattle && PendingBattle != null)) return;

            var record = ActiveSave.Adventure;
            long previousMinute = record.Minutes;
            record.AdvanceTime(Time.unscaledDeltaTime);
            unsavedTime = ActiveSave;
            if (inWorld && PendingBattle == null && record.Minutes != previousMinute)
                SaveClock();
        }

        void SaveClock()
        {
            // Do not rebuild world panels for a timer checkpoint or write a different slot on exit.
            if (unsavedTime != null && ReferenceEquals(unsavedTime, ActiveSave) && !IsPreviewBattleActive)
                SaveActive(notify: false);
        }

        void OnApplicationFocus(bool focused)
        {
            skipClockFrame = true;
            if (!focused && !Application.isEditor) SaveClock();
        }

        void OnApplicationPause(bool paused)
        {
            clockPaused = paused;
            skipClockFrame = true;
            if (paused) SaveClock();
        }

        void OnApplicationQuit() => SaveClock();

        // Use the active formation only. Browsing another formation must never set a record.
        internal (int Power, int MaxLevel, TeamV1 Team) RefreshAdventure()
        {
            var save = ActiveSave;
            TeamV1 team = null;
            int power = 0;
            try
            {
                adventureRules ??= RuleSetFactory.CreateCultivationV1(CultivationV1);
                team = BattleSaveBridge.BuildPreviewTeamV1(save, FullUnitCatalog, adventureRules, save.Tactics.ActiveFormationId);
                power = team?.Power ?? save.GetDeployedPets().Sum(p =>
                    PetStatCalculator.Compute(save, p.Pet, FullUnitCatalog, ProgressionConfig, Cultivation).TotalPower);
            }
            catch (Exception e) { Debug.LogWarning($"[Adventure] 阵容预览失败：{e.Message}"); }
            int maxLevel = AdventureRecord.CountMaxLevel(save, CultivationV1, ProgressionConfig.MaxLevel);
            save.Adventure.Refresh(save, power, maxLevel);
            return (power, maxLevel, team);
        }

        static string ConfigPath(string name) => Path.Combine(Application.dataPath, "_Project", "Configs", name);

        internal static PetProgressionConfig LoadProgression() =>
            PetProgressionService.ParseConfig(File.ReadAllText(ConfigPath("pet-progression.json")));

        internal static UnitCatalog LoadProjectCatalog()
        {
            string path = Path.Combine(Application.dataPath, "..", "docs", "design", "mvp-roster.json");
            if (!File.Exists(path)) path = Path.Combine(Application.streamingAssetsPath, "mvp-roster.json");
            var catalog = CatalogReader.Parse(File.ReadAllText(path));
            foreach (string name in new[] { "world-roster-overlay.json", "evolution-roster-overlay.json" })
            {
                string overlay = ConfigPath(name);
                if (File.Exists(overlay)) catalog = CatalogReader.Merge(catalog, File.ReadAllText(overlay));
            }
            return catalog;
        }

        void LoadUnitCatalog()
        {
            try
            {
                FullUnitCatalog = LoadProjectCatalog();
                string extOverlay = Path.Combine(ResolveExternalBasePackDir(), "data", "roster.json");
                if (File.Exists(extOverlay))
                    FullUnitCatalog = CatalogReader.Merge(FullUnitCatalog, File.ReadAllText(extOverlay));
                ClassicBossKillerIds.RegisterFromCatalog(FullUnitCatalog);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GameFlow] Failed loading combined unit catalog: {e.Message}");
            }
        }

        int CalculatedHp(OwnedPetInstance pet)
        {
            if (CultivationV1 != null && CultivationV1.Pets.ContainsKey(pet.UnitId))
            {
                var snapshot = ActiveSave != null && !string.IsNullOrEmpty(pet.InstanceId) && ActiveSave.FindPet(pet.InstanceId) != null
                    ? PetStatCalculatorV1.ComputeFromSave(CultivationV1, ActiveSave, pet.InstanceId)
                    : PetStatCalculatorV1.Compute(CultivationV1, pet);
                return snapshot.Final[6];
            }
            return PetStatCalculator.Compute(ActiveSave, pet, FullUnitCatalog, ProgressionConfig, Cultivation).FinalStats[(int)Stat.Hp];
        }

        public int ResolvePetMaxHp(int unitId) => ResolvePetMaxHp(unitId, 1);

        public int ResolvePetMaxHp(int unitId, int level)
        {
            if (FullUnitCatalog != null && FullUnitCatalog.ContainsKey(unitId))
            {
                var preview = new OwnedPetInstance { UnitId = unitId, Level = level };
                PetStatCalculator.NormalizeTalent(preview);
                return CalculatedHp(preview);
            }
            return ClassicStarterIds.GetDefaultMaxHp(unitId);
        }

        string SlotPath(int slotIndex) => Path.Combine(SaveDir, $"slot_{slotIndex}.json");

        public bool HasSlotFile(int slotIndex) => File.Exists(SlotPath(slotIndex));

        public PlayerSaveProfile LoadSlot(int slotIndex)
        {
            string path = SlotPath(slotIndex);
            if (!File.Exists(path)) return null;
            try
            {
                return SaveMigrationV1.LoadSlot(path, CultivationV1);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GameFlow] Failed to read save slot {slotIndex}: {e.Message}");
                return null;
            }
        }

        public PlayerSaveProfile CreateSlot(
            int slotIndex,
            string playerName,
            int gender = 0,
            int starterUnitId = ClassicStarterIds.XiaoBao,
            string defaultMapId = "aoqi_square")
        {
            int normalizedStarter = ClassicStarterIds.Normalize(starterUnitId);
            int starterHp = ResolvePetMaxHp(normalizedStarter);
            var save = PlayerSaveProfile.CreateNew(slotIndex, playerName, gender, normalizedStarter, defaultMapId, starterHp);
            ActiveSave = save;
            SaveActive();
            return save;
        }

        public void DeleteSlot(int slotIndex)
        {
            string path = SlotPath(slotIndex);
            if (File.Exists(path)) File.Delete(path);
            if (ActiveSave != null && ActiveSave.SlotIndex == slotIndex)
                ActiveSave = null;
        }

        public void SaveActive() => SaveActive(notify: true);

        void SaveActive(bool notify)
        {
            if (ActiveSave == null) return;
            // Preview-only in-memory battles (e.g. from QuestPreview.unity) must never overwrite real disk saves.
            if (IsPreviewBattleActive)
            {
                OnSaveUpdated?.Invoke(ActiveSave);
                return;
            }
            Directory.CreateDirectory(SaveDir);
            SaveMigrationV1.Initialize(ActiveSave, CultivationV1, SlotPath(ActiveSave.SlotIndex));
            RefreshAdventure();
            ActiveSave.LastPlayedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm");
            SaveMigrationV1.WriteAtomic(SlotPath(ActiveSave.SlotIndex), ActiveSave.ToJson(indented: true));
            File.WriteAllText(Path.Combine(SaveDir, "last_slot.txt"), ActiveSave.SlotIndex.ToString());
            unsavedTime = null;
            if (notify) OnSaveUpdated?.Invoke(ActiveSave);
        }

        PlayerSaveProfile stashedRealSave;
        PlayerSaveProfile previewSessionSave;
        bool IsPreviewBattleActive => previewSessionSave != null && ReferenceEquals(ActiveSave, previewSessionSave);

        public void LaunchPreviewBattleScene(PlayerSaveProfile previewSave, BattleTransitionRequest request)
        {
            if (previewSave == null || request == null) return;
            if (!ReferenceEquals(ActiveSave, previewSave)) stashedRealSave = ActiveSave;
            previewSessionSave = previewSave;
            ActiveSave = previewSave;
            request.IsPreviewSession = true;
            LaunchBattleScene(request);
        }

        public PlayerSaveProfile ConsumePreviewSessionSave()
        {
            var save = previewSessionSave;
            previewSessionSave = null;
            if (stashedRealSave != null)
            {
                ActiveSave = stashedRealSave;
                stashedRealSave = null;
            }
            else if (ReferenceEquals(ActiveSave, save))
            {
                ActiveSave = null;
            }
            return save;
        }

        void TransitionToScene(string sceneName, Aoqi.Runtime.UI.LoadingTransitionKind kind, string statusText = null)
        {
            if (!Application.isPlaying)
            {
                SceneManager.LoadScene(sceneName);
                return;
            }
            Aoqi.Runtime.UI.SceneLoadingOverlay.EnsureInstance().LoadSceneAsync(sceneName, kind, statusText);
        }

        public void EnterWorldWithSlot(int slotIndex)
        {
            if (Aoqi.Runtime.UI.SceneLoadingOverlay.IsLoading) return;
            var save = LoadSlot(slotIndex);
            if (save == null) return;
            ActiveSave = save;
            SaveActive();
            TransitionToScene(WorldSceneName, Aoqi.Runtime.UI.LoadingTransitionKind.World, "正在进入奥奇大陆……");
        }

        public PlayerSaveProfile CreatePrologueSlot(
            int slotIndex,
            string playerName,
            int gender = 0,
            int starterUnitId = ClassicStarterIds.XiaoBao)
        {
            int normalizedStarter = ClassicStarterIds.Normalize(starterUnitId);
            var save = PlayerSaveProfile.CreatePrologueSave(slotIndex, playerName, ProgressionConfig, FullUnitCatalog, gender, normalizedStarter);
            ActiveSave = save;
            SaveActive();
            return save;
        }

        public void SwitchPrologueStarter(int starterUnitId)
        {
            if (ActiveSave == null) return;
            int normalized = ClassicStarterIds.Normalize(starterUnitId);
            var pet = ActiveSave.OwnedPets.Find(p => p.UnitId == ActiveSave.StarterUnitId || ClassicStarterIds.IsValid(p.UnitId));
            ActiveSave.StarterUnitId = normalized;
            if (pet != null)
            {
                pet.UnitId = normalized;
                pet.BoundPotentialId = CultivationV1.Pets[normalized].RecPotential;
                pet.Level = 10;
                pet.Exp = PetProgressionService.GetRequiredTotalExp(ProgressionConfig, normalized, 10);
                pet.CurrentHp = pet.MaxHp = CalculatedHp(pet);
            }
            ActiveSave.CollectedUnitIds.Clear();
            ActiveSave.CollectedUnitIds.Add(normalized);
            SaveActive();
        }

        public void EnterWorldWithNewSave(
            int slotIndex,
            string playerName,
            int gender = 0,
            int starterUnitId = ClassicStarterIds.XiaoBao)
        {
            if (Aoqi.Runtime.UI.SceneLoadingOverlay.IsLoading) return;
            CreatePrologueSlot(slotIndex, playerName, gender, starterUnitId);
            TransitionToScene(WorldSceneName, Aoqi.Runtime.UI.LoadingTransitionKind.World, "正在开启新的奥奇冒险……");
        }

        public void ReturnToTitle()
        {
            if (Aoqi.Runtime.UI.SceneLoadingOverlay.IsLoading) return;
            SaveActive();
            TransitionToScene(TitleSceneName, Aoqi.Runtime.UI.LoadingTransitionKind.World, "正在返回冒险档案……");
        }

        public int GetLastPlayedSlotIndex()
        {
            string marker = Path.Combine(SaveDir, "last_slot.txt");
            if (File.Exists(marker) && int.TryParse(File.ReadAllText(marker).Trim(), out int saved)
                && saved >= 1 && saved <= MaxSaveSlots && File.Exists(SlotPath(saved)))
                return saved;

            int bestSlot = 1;
            DateTime bestTime = DateTime.MinValue;
            for (int i = 1; i <= MaxSaveSlots; i++)
            {
                string path = SlotPath(i);
                if (!File.Exists(path)) continue;
                var t = File.GetLastWriteTimeUtc(path);
                if (t > bestTime) { bestTime = t; bestSlot = i; }
            }
            return bestSlot;
        }

        public void EnsureDefaultDevSave()
        {
            if (ActiveSave != null) return;
            int slot = GetLastPlayedSlotIndex();
            ActiveSave = LoadSlot(slot) ?? LoadSlot(1);
            if (ActiveSave == null)
            {
                if (HasSlotFile(slot) || HasSlotFile(1))
                    throw new InvalidDataException("Cannot initialize save. Existing slot preserved.");
                CreateSlot(1, "小奥奇", 0, ClassicStarterIds.XiaoBao);
            }
            else RefreshAdventure();
        }

        public void SetCurrentMap(string mapId)
        {
            if (ActiveSave == null || string.IsNullOrEmpty(mapId)) return;
            if (ActiveSave.CurrentMapId == mapId) return;
            ActiveSave.CurrentMapId = mapId;
            SaveActive();
        }

        RewardGrantResult GrantToActiveSave(IReadOnlyList<RewardEntry> entries, string claimFlagId)
        {
            var result = RewardService.GrantRewards(ActiveSave, entries, claimFlagId: claimFlagId);
            foreach (var record in result.Granted)
            {
                if (record.Source.Type != RewardType.Pet) continue;
                var pet = ActiveSave.FindPet(record.CreatedInstanceId);
                pet.CurrentHp = pet.MaxHp = CalculatedHp(pet);
            }
            return result;
        }

        public RewardGrantResult GrantRewards(IReadOnlyList<RewardEntry> entries, string claimFlagId = null)
        {
            EnsureDefaultDevSave();
            var result = GrantToActiveSave(entries, claimFlagId);
            if (!result.AlreadyClaimed)
            {
                SaveActive();
                OnRewardsGranted?.Invoke(result);
            }
            return result;
        }

        public void GrantDemoExperiencePackage()
        {
            EnsureDefaultDevSave();
            GrantRewards(RewardService.TestSupplies(Cultivation));
        }

        public bool TryBuyItem(string itemId, int quantity, out int totalCost, out string error)
        {
            EnsureDefaultDevSave();
            if (!ItemShopService.TryBuyItem(ActiveSave, itemId, quantity, out totalCost, out error)) return false;
            SaveActive();
            return true;
        }

        public RewardGrantResult ClaimPrologueNoviceBalls()
        {
            EnsureDefaultDevSave();
            var result = ItemShopService.ClaimPrologueNoviceBalls(ActiveSave);
            if (!result.AlreadyClaimed)
            {
                SaveActive();
                OnRewardsGranted?.Invoke(result);
            }
            return result;
        }

        public bool TryHealAllBagPetsPaidAndSave(out int healedCount, out int goldCost)
        {
            EnsureDefaultDevSave();
            if (!ActiveSave.TryHealAllBagPetsPaid(out healedCount, out goldCost)) return false;
            if (healedCount > 0) SaveActive();
            return true;
        }

        public int HealAllBagPetsAndSave() => HealAllBagPetsFreeAndSave();

        public int HealAllBagPetsFreeAndSave()
        {
            EnsureDefaultDevSave();
            int healed = ActiveSave.HealAllBagPets();
            if (healed > 0) SaveActive();
            return healed;
        }

        internal List<(int SlotIndex, OwnedPetInstance Pet)> GetBattlePets(bool bossTactics = false)
        {
            if (ActiveSave == null) return new List<(int, OwnedPetInstance)>();
            return ActiveSave.GetDeployedPets(bossTactics: bossTactics);
        }

        internal bool HasLivingBossTacticsTeam()
        {
            if (ActiveSave == null) return false;
            foreach (var (_, pet) in ActiveSave.GetDeployedPets(bossTactics: true))
                if (pet != null && pet.CurrentHp > 0) return true;
            return false;
        }

        public bool TryValidateActiveFormationForBattle(out string qiqiMessage, bool bossTactics = false)
        {
            qiqiMessage = null;
            EnsureDefaultDevSave();
            if (ActiveSave == null) return true;

            string formName = Aoqi.Runtime.UI.PetAssetCache.GetFormationName(ActiveSave.GetActiveFormationId(bossTactics));
            var pets = GetBattlePets(bossTactics);
            if (pets.Count == 0)
            {
                qiqiMessage = $"当前出战阵型【{formName}】里还没有放入精灵哦！先点击右下角【战术】放入精灵并设为出战阵型再来战斗吧～";
                return false;
            }

            for (int i = 0; i < pets.Count; i++)
            {
                if (pets[i].Pet != null && pets[i].Pet.CurrentHp > 0)
                    return true;
            }

            qiqiMessage = $"当前出战阵型【{formName}】里的精灵体力都已经耗尽啦！快去【精灵医院】免费恢复体力，或在【战术】里换上健康精灵再来挑战吧～";
            return false;
        }

        public static void NotifyQiqi(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            var qiqi = UnityEngine.Object.FindObjectOfType<Aoqi.Runtime.UI.QiqiAssistantController>(true);
            if (qiqi != null)
            {
                qiqi.Say(message, "wink", 6.5f);
                return;
            }
            var hud = UnityEngine.Object.FindObjectOfType<Aoqi.Runtime.UI.MainHudController>(true);
            if (hud != null)
                hud.ShowModal("奇奇提示", message);
        }

        public BattleTransitionRequest CreateTrialDuelRequest(string challengeId, string title, string returnMapId,
            string formationA, string formationB, int[] trialTeamAUnitIds, int[] trialTeamALevels,
            int[] enemyUnitIds, int[] enemyLevels, uint seed = 2013)
        {
            var request = new BattleTransitionRequest
            {
                ChallengeId = challengeId, Title = title, ReturnMapId = returnMapId,
                FormationA = formationA, FormationB = formationB, Seed = seed, IsTrialDuel = true
            };
            trialTeamAUnitIds.CopyTo(request.TeamAUnitIds, 0);
            trialTeamALevels.CopyTo(request.TeamALevels, 0);
            enemyUnitIds.CopyTo(request.TeamBUnitIds, 0);
            enemyLevels.CopyTo(request.TeamBLevels, 0);
            return request;
        }

        public BattleTransitionRequest CreateBattleRequestFromSave(string challengeId, string title, string returnMapId,
            string formationB, int[] enemyUnitIds, int[] enemyLevels = null, uint seed = 2013, string rewardClaimFlagId = null,
            List<RewardEntry> rewardsOnWin = null, bool simulatedInSandbox = false, bool preferBossTactics = false)
        {
            EnsureDefaultDevSave();
            bool useBossTactics = preferBossTactics && HasLivingBossTacticsTeam();
            if (!TryValidateActiveFormationForBattle(out string errorMessage, useBossTactics))
                throw new InvalidOperationException(errorMessage);
            var request = new BattleTransitionRequest
            {
                ChallengeId = challengeId, Title = title, ReturnMapId = returnMapId,
                FormationA = ActiveSave.GetActiveFormationId(useBossTactics), FormationB = formationB, Seed = seed,
                RewardClaimFlagId = rewardClaimFlagId, RewardsOnWin = rewardsOnWin ?? new(),
                IsSimulatedInSandbox = simulatedInSandbox
            };
            enemyUnitIds.CopyTo(request.TeamBUnitIds, 0);
            enemyLevels?.CopyTo(request.TeamBLevels, 0);
            foreach (var (slot, pet) in GetBattlePets(useBossTactics))
            {
                if (pet.CurrentHp == 0) continue;
                request.TeamAPetInstanceIds[slot] = pet.InstanceId;
                request.TeamAUnitIds[slot] = pet.UnitId;
                request.TeamAInitialHp[slot] = pet.CurrentHp;
            }
            if (!Array.Exists(request.TeamAUnitIds, id => id != 0))
                throw new InvalidOperationException("当前出战阵型没有可出战的健康精灵，请先布阵或恢复体力。");
            return request;
        }

        // Trials have no campaign request, return rewards, or post-battle save.
        internal PetTrialRequest ActiveTrial { get; private set; }
        internal PetCollectionPanelController.Bookmark TrialBookmark { get; private set; }
        internal bool ReopenTrialSelector { get; private set; }
        internal Vector2? TrialReturnPosition { get; private set; }

        internal void LaunchTrial(PetTrialRequest request, PetCollectionPanelController.Bookmark bookmark,
            Vector2? worldPosition)
        {
            if (ActiveTrial != null || PendingBattle != null || Aoqi.Runtime.UI.SceneLoadingOverlay.IsLoading) return;
            ActiveTrial = request;
            TrialBookmark = bookmark;
            TrialReturnPosition = worldPosition;
            if (!Application.isPlaying)
            {
                SceneManager.LoadScene(BattleSceneName);
                return;
            }
            var ctx = new Aoqi.Runtime.UI.BattleLoadingContext
            {
                Title = "精灵试用战斗",
                LeftLeadUnitId = request != null ? request.UnitId : 0,
                RightLeadUnitId = 0,
                PlayerGenderOverride = ActiveSave != null ? ActiveSave.Gender : 0
            };
            Aoqi.Runtime.UI.SceneLoadingOverlay.EnsureInstance().LoadBattleSceneWithRelay(BattleSceneName, ctx);
        }

        internal void ReturnFromTrial(bool select)
        {
            if (Aoqi.Runtime.UI.SceneLoadingOverlay.IsLoading) return;
            ReopenTrialSelector = select;
            TransitionToScene(WorldSceneName, Aoqi.Runtime.UI.LoadingTransitionKind.World, "正在返回奥奇世界……");
        }

        internal void ResumeCollection(PetCollectionPanelController panel)
        {
            var bookmark = TrialBookmark;
            var selector = ReopenTrialSelector ? ActiveTrial : null;
            ActiveTrial = null;
            TrialBookmark = null;
            ReopenTrialSelector = false;
            panel.RestoreBookmark(bookmark, selector);
        }

        internal Vector2? ConsumeTrialPosition()
        {
            var position = TrialReturnPosition;
            TrialReturnPosition = null;
            return position;
        }

        public void LaunchBattleScene(BattleTransitionRequest request)
        {
            if (Aoqi.Runtime.UI.SceneLoadingOverlay.IsLoading) return;
            RequestBattleTransition(request);
            if (!Application.isPlaying)
            {
                SceneManager.LoadScene(BattleSceneName);
                return;
            }
            var ctx = new Aoqi.Runtime.UI.BattleLoadingContext
            {
                Title = !string.IsNullOrWhiteSpace(request?.Title) ? request.Title : "战斗准备中……",
                LeftLeadUnitId = FirstNonZeroUnit(request?.TeamAUnitIds, null),
                RightLeadUnitId = FirstNonZeroUnit(request?.TeamBUnitIds, request?.TeamBIsBoss),
                PlayerGenderOverride = ActiveSave != null ? ActiveSave.Gender : 0
            };
            Aoqi.Runtime.UI.SceneLoadingOverlay.EnsureInstance().LoadBattleSceneWithRelay(BattleSceneName, ctx);
        }

        static int FirstNonZeroUnit(int[] ids, bool[] bossFlags)
        {
            if (ids == null) return 0;
            if (bossFlags != null)
            {
                for (int i = 0; i < ids.Length && i < bossFlags.Length; i++)
                    if (bossFlags[i] && ids[i] > 0) return ids[i];
            }
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] > 0) return ids[i];
            return 0;
        }

        public BattleTransitionRequest PendingReturnRoute { get; private set; }

        public BattleTransitionRequest ConsumePendingReturnRoute()
        {
            var route = PendingReturnRoute;
            PendingReturnRoute = null;
            return route;
        }

        public void ReturnToWorldMap(string mapId = null)
        {
            if (Aoqi.Runtime.UI.SceneLoadingOverlay.IsLoading) return;
            if (PendingReturnRoute != null)
            {
                SaveActive();
                TransitionToScene(PendingReturnRoute.ReturnSceneName, Aoqi.Runtime.UI.LoadingTransitionKind.World, "正在返回奥奇世界……");
                return;
            }
            if (ActiveSave != null && !string.IsNullOrEmpty(mapId)) ActiveSave.CurrentMapId = mapId;
            SaveActive();
            TransitionToScene(WorldSceneName, Aoqi.Runtime.UI.LoadingTransitionKind.World, "正在返回奥奇世界……");
        }

        public void RequestBattleTransition(BattleTransitionRequest request)
        {
            EnsureDefaultDevSave();
            PendingBattle = request;
            PendingReturnRoute = string.IsNullOrEmpty(request?.ReturnSceneName) ? null : request;
            LastBattleResult = null;
            SaveActive();
            Debug.Log($"[GameFlow] Battle transition queued: challenge={request?.ChallengeId}, returnMap={request?.ReturnMapId}");
        }

        internal void CancelBattleTransition() => PendingBattle = null;

        public RewardGrantResult CompleteBattleTransition(BattleTransitionResult result)
        {
            EnsureDefaultDevSave();
            LastBattleResult = result;
            var request = PendingBattle;
            if (request?.IsPrologueVision == true)
            {
                if (result != null) result.ChallengeId ??= request.ChallengeId;
                PendingBattle = null;
                return null;
            }
            if (request?.IsTrialDuel != true && result?.RemainingHpByInstanceId != null)
            {
                // Older saves can still carry the template HP instead of the battle's level-scaled cap.
                foreach (string id in result.RemainingHpByInstanceId.Keys)
                {
                    var pet = ActiveSave.FindPet(id);
                    if (pet != null) pet.MaxHp = CalculatedHp(pet);
                }
                ActiveSave.SyncPostBattleHp(result.RemainingHpByInstanceId);
            }

            if (result != null) result.ChallengeId ??= request?.ChallengeId;
            if (result != null && request != null && !request.IsTrialDuel)
            {
                long exp = PetProgressionService.ComputeBattleExp(ProgressionConfig, FullUnitCatalog,
                    request.TeamBUnitIds, request.TeamBLevels, result.Victory);
                if (BattleSaveBridge.CanRunV1(ActiveSave, CultivationV1, FullUnitCatalog, request.TeamAUnitIds, request.TeamBUnitIds))
                {
                    var service = new PetCultivationServiceV1(ActiveSave, CultivationV1, ProgressionConfig, Cultivation);
                    var changes = new List<PetExpChange>();
                    foreach (string id in request.TeamAPetInstanceIds.Distinct())
                    {
                        var pet = ActiveSave.FindPet(id);
                        if (pet == null || !PlayerSaveProfile.IsActiveBagZone(pet.StorageZone)) continue;
                        int before = pet.UnitId, level = pet.Level;
                        int[] before8 = PetStatCalculatorV1.ComputeFromSave(CultivationV1, ActiveSave, pet.InstanceId).Final;
                        service.GrantBattleExp(pet, exp);
                        int[] after8 = PetStatCalculatorV1.ComputeFromSave(CultivationV1, ActiveSave, pet.InstanceId).Final;
                        changes.Add(new PetExpChange
                        {
                            InstanceId = pet.InstanceId, BeforeUnitId = before, AfterUnitId = pet.UnitId,
                            BeforeName = FullUnitCatalog[before].Name, AfterName = FullUnitCatalog[pet.UnitId].Name,
                            ExpGained = exp, LevelBefore = level, LevelAfter = pet.Level,
                            BeforeStats8 = before8, AfterStats8 = after8
                        });
                    }
                    result.ExpChanges = changes;
                }
                else
                    result.ExpChanges = PetProgressionService.ApplyBattleExpAndEvolution(ActiveSave, ProgressionConfig,
                        FullUnitCatalog, request.TeamAPetInstanceIds, exp, Cultivation);
            }
            RewardGrantResult granted = null;
            if (result?.Victory == true)
            {
                ActiveSave.RecordBattleVictory(result.ChallengeId,
                    request?.CountsForAdventure == true && !IsPreviewBattleActive);
                if (request?.RewardsOnWin?.Count > 0)
                    granted = GrantToActiveSave(request.RewardsOnWin, request.RewardClaimFlagId);
                result.GrantedRewards = granted;
            }

            PendingBattle = null;
            SaveActive();
            if (granted is { AlreadyClaimed: false }) OnRewardsGranted?.Invoke(granted);
            return granted;
        }

        /// <summary>
        /// Resolves ExternalData root (respecting external_root.txt for git worktrees).
        /// </summary>
        public static string ResolveExternalBasePackDir()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string root = Path.Combine(projectRoot, "ExternalData");
            string overrideFile = Path.Combine(projectRoot, "external_root.txt");
            if (File.Exists(overrideFile))
            {
                string raw = File.ReadAllText(overrideFile).Trim();
                if (!string.IsNullOrEmpty(raw))
                {
                    string candidate = Path.GetFullPath(Path.Combine(projectRoot, raw));
                    if (Directory.Exists(candidate)) root = candidate;
                }
            }
            return Path.Combine(root, "packs", "base");
        }
    }
}
