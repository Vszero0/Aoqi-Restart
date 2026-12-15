using System;
using System.IO;
using Aoqi.Data;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Aoqi.Runtime.Flow
{
    /// <summary>
    /// Future integration contract between WorldScene and BattleScene.
    /// Kept decoupled so Battle development can proceed in parallel.
    /// </summary>
    [Serializable]
    public sealed class BattleLaunchContext
    {
        public string ChallengeId;
        public string ReturnMapId;
        public string BattleBgAsset;
    }

    public sealed class GameFlowManager : MonoBehaviour
    {
        public const string TitleSceneName = "TitleScene";
        public const string WorldSceneName = "WorldScene";
        public const int MaxSaveSlots = 3;

        public static GameFlowManager Instance { get; private set; }

        public SaveSlotData ActiveSave { get; private set; }
        public BattleLaunchContext PendingBattle { get; private set; }

        public event Action<SaveSlotData> OnSaveUpdated;

        string SaveDir => Path.Combine(Application.persistentDataPath, "saves");

        public static GameFlowManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("GameFlowManager");
            return go.AddComponent<GameFlowManager>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Directory.CreateDirectory(SaveDir);
        }

        string SlotPath(int slotIndex) => Path.Combine(SaveDir, $"slot_{slotIndex}.json");

        public SaveSlotData LoadSlot(int slotIndex)
        {
            string path = SlotPath(slotIndex);
            if (!File.Exists(path)) return null;
            try
            {
                return JsonConvert.DeserializeObject<SaveSlotData>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GameFlow] Failed to read save slot {slotIndex}: {e.Message}");
                return null;
            }
        }

        public SaveSlotData CreateSlot(int slotIndex, string playerName, int gender = 0, string defaultMapId = "aoqi_square")
        {
            string trimmed = string.IsNullOrWhiteSpace(playerName) ? $"小奥奇{slotIndex}" : playerName.Trim();
            var save = new SaveSlotData
            {
                SlotIndex = slotIndex,
                PlayerName = trimmed,
                Gender = gender,
                CurrentMapId = defaultMapId,
                Gold = 10000,
                QuestSummary = "序章 · 探索奥奇广场",
                LastPlayedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm")
            };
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
            File.WriteAllText(SlotPath(ActiveSave.SlotIndex), JsonConvert.SerializeObject(ActiveSave, Formatting.Indented));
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

        public void EnterWorldWithNewSave(int slotIndex, string playerName, int gender = 0)
        {
            CreateSlot(slotIndex, playerName, gender);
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
            ActiveSave = LoadSlot(1) ?? CreateSlot(1, "小奥奇");
        }

        public void SetCurrentMap(string mapId)
        {
            if (ActiveSave == null || string.IsNullOrEmpty(mapId)) return;
            ActiveSave.CurrentMapId = mapId;
            SaveActive();
        }

        public void RequestBattleStub(BattleLaunchContext context)
        {
            PendingBattle = context;
            Debug.Log($"[GameFlow] Battle stub requested: challenge={context?.ChallengeId}, returnMap={context?.ReturnMapId}");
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
