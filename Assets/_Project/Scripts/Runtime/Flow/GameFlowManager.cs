using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Core;
using Aoqi.Data;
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
        public string ReturnMapId;
        public string BattleBgAsset;
        public string FormationA = "P";
        public string FormationB = "P";
        public string[] TeamAPetInstanceIds = new string[PlayerSaveProfile.FormationSlotCount];
        public int[] TeamAUnitIds = new int[PlayerSaveProfile.FormationSlotCount];
        public int[] TeamAInitialHp = new int[PlayerSaveProfile.FormationSlotCount];
        public int[] TeamBUnitIds = new int[PlayerSaveProfile.FormationSlotCount];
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
        public Dictionary<string, int> RemainingHpByInstanceId = new();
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

        void LoadUnitCatalog()
        {
            try
            {
                string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string basePath = Path.Combine(projectRoot, "docs", "design", "mvp-roster.json");
                if (!File.Exists(basePath))
                    basePath = Path.Combine(Application.streamingAssetsPath, "mvp-roster.json");
                if (!File.Exists(basePath)) return;

                var overlays = new List<string>();
                string projectOverlay = Path.Combine(Application.dataPath, "_Project", "Configs", "world-roster-overlay.json");
                if (File.Exists(projectOverlay))
                    overlays.Add(File.ReadAllText(projectOverlay));

                string extOverlay = Path.Combine(ResolveExternalBasePackDir(), "data", "roster.json");
                if (File.Exists(extOverlay))
                    overlays.Add(File.ReadAllText(extOverlay));

                FullUnitCatalog = WorldConfigReader.ParseCombinedRoster(File.ReadAllText(basePath), overlays.ToArray());
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GameFlow] Failed loading combined unit catalog: {e.Message}");
            }
        }

        public int ResolvePetMaxHp(int unitId)
        {
            if (FullUnitCatalog != null && FullUnitCatalog.TryGetValue(unitId, out var unit))
                return unit.BaseStats[(int)Stat.Hp];
            return ClassicStarterIds.GetDefaultMaxHp(unitId);
        }

        string SlotPath(int slotIndex) => Path.Combine(SaveDir, $"slot_{slotIndex}.json");

        public PlayerSaveProfile LoadSlot(int slotIndex)
        {
            string path = SlotPath(slotIndex);
            if (!File.Exists(path)) return null;
            try
            {
                string raw = File.ReadAllText(path);
                return PlayerSaveProfile.FromJson(raw);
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

        public void SaveActive()
        {
            if (ActiveSave == null) return;
            Directory.CreateDirectory(SaveDir);
            ActiveSave.LastPlayedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm");
            File.WriteAllText(SlotPath(ActiveSave.SlotIndex), ActiveSave.ToJson(indented: true));
            OnSaveUpdated?.Invoke(ActiveSave);
        }

        public void EnterWorldWithSlot(int slotIndex)
        {
            var save = LoadSlot(slotIndex);
            if (save == null) return;
            ActiveSave = save;
            SaveActive();
            SceneManager.LoadScene(WorldSceneName);
        }

        public void EnterWorldWithNewSave(
            int slotIndex,
            string playerName,
            int gender = 0,
            int starterUnitId = ClassicStarterIds.XiaoBao)
        {
            CreateSlot(slotIndex, playerName, gender, starterUnitId);
            SceneManager.LoadScene(WorldSceneName);
        }

        public void ReturnToTitle()
        {
            SaveActive();
            SceneManager.LoadScene(TitleSceneName);
        }

        public void EnsureDefaultDevSave()
        {
            if (ActiveSave != null) return;
            ActiveSave = LoadSlot(1) ?? CreateSlot(1, "小奥奇", 0, ClassicStarterIds.XiaoBao);
        }

        public void SetCurrentMap(string mapId)
        {
            if (ActiveSave == null || string.IsNullOrEmpty(mapId)) return;
            ActiveSave.CurrentMapId = mapId;
            SaveActive();
        }

        public RewardGrantResult GrantRewards(IReadOnlyList<RewardEntry> entries, string claimFlagId = null)
        {
            EnsureDefaultDevSave();
            var result = RewardService.GrantRewards(ActiveSave, entries, ResolvePetMaxHp, claimFlagId);
            if (!result.AlreadyClaimed)
            {
                SaveActive();
                OnRewardsGranted?.Invoke(result);
            }
            return result;
        }

        public int HealAllBagPetsAndSave()
        {
            EnsureDefaultDevSave();
            int healed = ActiveSave.HealAllBagPets();
            if (healed > 0) SaveActive();
            return healed;
        }

        public void RequestBattleTransition(BattleTransitionRequest request)
        {
            PendingBattle = request;
            LastBattleResult = null;
            SaveActive();
            Debug.Log($"[GameFlow] Battle transition queued: challenge={request?.ChallengeId}, returnMap={request?.ReturnMapId}");
        }

        public RewardGrantResult CompleteBattleTransition(BattleTransitionResult result)
        {
            EnsureDefaultDevSave();
            LastBattleResult = result;
            if (result?.RemainingHpByInstanceId != null)
                ActiveSave.SyncPostBattleHp(result.RemainingHpByInstanceId);

            RewardGrantResult granted = null;
            if (result != null && result.Victory)
            {
                if (!string.IsNullOrWhiteSpace(result.ChallengeId))
                    ActiveSave.MarkChallengeCleared(result.ChallengeId);
                if (PendingBattle?.RewardsOnWin != null && PendingBattle.RewardsOnWin.Count > 0)
                    granted = RewardService.GrantRewards(ActiveSave, PendingBattle.RewardsOnWin, ResolvePetMaxHp, PendingBattle.RewardClaimFlagId);
            }

            PendingBattle = null;
            SaveActive();
            if (granted != null && !granted.AlreadyClaimed)
                OnRewardsGranted?.Invoke(granted);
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
