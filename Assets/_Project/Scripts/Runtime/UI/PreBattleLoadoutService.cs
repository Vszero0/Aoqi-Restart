using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Runtime.Flow;
using Aoqi.Data;
using Newtonsoft.Json;
using UnityEngine;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Persistent 5-slot Pre-Battle Preparation loadout model:
    ///   1. LoadingPosterId    : Dynamic Battle Loading Poster (style_01..style_15, ALL 15 active!)
    ///   2. CardFaceId         : Pre-Battle CardFace ("default_aoqi" Boy/Girl active; extra official cardfaces extensible)
    ///   3. BarrageId / Line   : Pre-Battle Declaration banner (bottom-layer slot ready; visual activation deferred)
    ///   4. BattleBackgroundId : Battleground backdrop (bg_01..bg_27, ALL 27 active!)
    ///   5. ProgressRunnerId   : Loading progress bar runner ("xiaonuo_apple" active; extra runners extensible)
    /// </summary>
    [Serializable]
    public sealed class PreBattleLoadoutData
    {
        public string LoadingPosterId = PreBattleLoadoutService.DefaultPosterId;
        public string CardFaceId = PreBattleLoadoutService.DefaultCardFaceId;
        public string BarrageId = PreBattleLoadoutService.NoBarrageId;
        public int BarrageLineIndex = 0;
        public bool BarrageEnabled = false;
        public bool BarrageVoiceEnabled = true;
        public string BattleBackgroundId = PreBattleLoadoutService.DefaultBattleBgId;
        public string ProgressRunnerId = PreBattleLoadoutService.DefaultRunnerId;

        public PreBattleLoadoutData Clone() => new PreBattleLoadoutData
        {
            LoadingPosterId = LoadingPosterId,
            CardFaceId = CardFaceId,
            BarrageId = BarrageId,
            BarrageLineIndex = BarrageLineIndex,
            BarrageEnabled = BarrageEnabled,
            BarrageVoiceEnabled = BarrageVoiceEnabled,
            BattleBackgroundId = BattleBackgroundId,
            ProgressRunnerId = ProgressRunnerId
        };
    }

    [Serializable]
    public sealed class PreBattlePosterManifest
    {
        public string id = PreBattleLoadoutService.DefaultPosterId;
        public int order = 1;
        public string name = "最初的战斗";
        public string subtitle = "官方默认经典 · 蓝耀星阵与闪电VS";
        public string animNote = "";
        public string videoFile = "poster.mp4";
        public string fallbackImage = "poster_fallback.jpg";
        public string thumb = "thumb.jpg";
        public int width = 1920;
        public int height = 1120;
        public int fps = 25;
        public int frames = 51;
        public float[] leftAvatarNorm = { 170f / 960f, 395f / 560f };
        public float[] rightAvatarNorm = { 790f / 960f, 395f / 560f };

        [JsonIgnore] public string DirectoryFullPath;
        [JsonIgnore] public string VideoFullPath => string.IsNullOrEmpty(DirectoryFullPath) || string.IsNullOrEmpty(videoFile) ? string.Empty : Path.Combine(DirectoryFullPath, videoFile);
        [JsonIgnore] public string FallbackFullPath => string.IsNullOrEmpty(DirectoryFullPath) || string.IsNullOrEmpty(fallbackImage) ? string.Empty : Path.Combine(DirectoryFullPath, fallbackImage);
        [JsonIgnore] public string ThumbFullPath => string.IsNullOrEmpty(DirectoryFullPath) || string.IsNullOrEmpty(thumb) ? string.Empty : Path.Combine(DirectoryFullPath, thumb);
    }

    [Serializable]
    public sealed class PreBattleBackgroundManifest
    {
        public string id = PreBattleLoadoutService.DefaultBattleBgId;
        public int order = 1;
        public string name = "默认战斗背景";
        public string image = "bg.jpg";
        public string thumb = "thumb.jpg";
        public int width = 1920;
        public int height = 1120;

        [JsonIgnore] public string DirectoryFullPath;
        [JsonIgnore] public string ImageFullPath => string.IsNullOrEmpty(DirectoryFullPath) || string.IsNullOrEmpty(image) ? string.Empty : Path.Combine(DirectoryFullPath, image);
        [JsonIgnore] public string ThumbFullPath => string.IsNullOrEmpty(DirectoryFullPath) || string.IsNullOrEmpty(thumb) ? string.Empty : Path.Combine(DirectoryFullPath, thumb);
        [JsonIgnore] public string ImageRelPath => $"ui/prebattle/battlebgs/{id}/{image}";
    }

    [Serializable]
    public sealed class PreBattleCardFaceManifest
    {
        public string id = PreBattleLoadoutService.DefaultCardFaceId;
        public int order = 1;
        public string name = "奥奇当前形象";
        public string subtitle = "根据当前角色性别自动展示男 / 女小奥奇全身立绘";
        public string image = "";
        public string thumb = "";
        public bool isDefaultAvatar = true;

        [JsonIgnore] public string DirectoryFullPath;
        [JsonIgnore] public string ImageFullPath => string.IsNullOrEmpty(DirectoryFullPath) || string.IsNullOrEmpty(image) ? string.Empty : Path.Combine(DirectoryFullPath, image);
    }

    [Serializable]
    public sealed class PreBattleRunnerManifest
    {
        public string id = PreBattleLoadoutService.DefaultRunnerId;
        public int order = 1;
        public string name = "小诺追苹果";
        public string subtitle = "官方 2× MSAA 18 帧经典小诺追红苹果奔跑动画";
        public string atlasFile = "xiaonuo_apple_atlas.png";
        public int cols = 6;
        public int rows = 3;
        public int frames = 18;
        public float fps = 22f;
        public int cellW = 306;
        public int cellH = 140;

        [JsonIgnore] public string DirectoryFullPath;
        [JsonIgnore] public string AtlasFullPath => string.IsNullOrEmpty(DirectoryFullPath) || string.IsNullOrEmpty(atlasFile) ? string.Empty : Path.Combine(DirectoryFullPath, atlasFile);
    }

    [Serializable]
    public sealed class PreBattleBarrageManifest
    {
        public string id = "";
        public int order = 1;
        public string name = "";
        public string[] lines = Array.Empty<string>();
        public bool hasVoice = false;

        [JsonIgnore] public string DirectoryFullPath;
    }

    /// <summary>
    /// Authoritative runtime service managing all 5 Pre-Battle Preparation slots,
    /// Per-save battle decor, shared preferences for the other slots and pack discovery.
    /// </summary>
    public static class PreBattleLoadoutService
    {
        public const string DefaultPosterId = "style_01";
        public const string DefaultCardFaceId = "default_aoqi";
        public const string NoBarrageId = "";
        public const string DefaultBattleBgId = "bg_01";
        public const string DefaultRunnerId = "xiaonuo_apple";

        const string PrefsKey = "Aoqi_PreBattleLoadout_v1";
        const string LegacyPosterPrefKey = "Aoqi_BattleLoadingStyleId";

        const string PostersRelDir = "ui/prebattle/posters";
        const string BattleBgsRelDir = "ui/prebattle/battlebgs";
        const string CardFacesRelDir = "ui/prebattle/cardfaces";
        const string RunnersRelDir = "ui/prebattle/runners";
        const string BarragesRelDir = "ui/prebattle/barrages";
        const string WorldDefaultRelDir = "ui/loading/world_default";

        static PreBattleLoadoutData cached;
        public static event Action<PreBattleLoadoutData> OnLoadoutChanged;

        public static PreBattleLoadoutData Current
        {
            get
            {
                if (cached == null) cached = Load();
                var current = cached.Clone();
                var pd = GameFlowManager.Instance?.ActiveSave?.Paperdoll;
                if (pd != null)
                {
                    current.LoadingPosterId = $"style_{pd.ActivePosterId:D2}";
                    current.BattleBackgroundId = $"bg_{pd.ActiveBackgroundId:D2}";
                }
                return current;
            }
        }

        static PreBattleLoadoutData Load()
        {
            var data = new PreBattleLoadoutData();
            string raw = PlayerPrefs.GetString(PrefsKey, string.Empty);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                try
                {
                    var parsed = JsonConvert.DeserializeObject<PreBattleLoadoutData>(raw);
                    if (parsed != null) data = parsed;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[PreBattleLoadout] Failed to parse saved loadout: {ex.Message}");
                }
            }
            else
            {
                // Smoothly migrate legacy BattleLoadingStyle preference if present
                string legacy = PlayerPrefs.GetString(LegacyPosterPrefKey, string.Empty).Trim();
                if (!string.IsNullOrEmpty(legacy) && legacy.StartsWith("style_", StringComparison.OrdinalIgnoreCase))
                    data.LoadingPosterId = legacy;
            }
            Normalize(data);
            return data;
        }

        static void Normalize(PreBattleLoadoutData data)
        {
            if (string.IsNullOrWhiteSpace(data.LoadingPosterId) ||
                string.Equals(data.LoadingPosterId, "classic_default", StringComparison.OrdinalIgnoreCase))
                data.LoadingPosterId = DefaultPosterId;
            if (string.IsNullOrWhiteSpace(data.CardFaceId))
                data.CardFaceId = DefaultCardFaceId;
            if (string.IsNullOrWhiteSpace(data.BattleBackgroundId))
                data.BattleBackgroundId = DefaultBattleBgId;
            if (string.IsNullOrWhiteSpace(data.ProgressRunnerId))
                data.ProgressRunnerId = DefaultRunnerId;
            if (data.BarrageId == null)
                data.BarrageId = NoBarrageId;
        }

        static void SaveAndNotify()
        {
            if (cached == null) cached = new PreBattleLoadoutData();
            Normalize(cached);
            PlayerPrefs.SetString(PrefsKey, JsonConvert.SerializeObject(cached));
            PlayerPrefs.Save();
            NotifyEquipped();
        }

        // === Mutators for all 5 slots ===

        internal static int StyleNumber(string key, bool poster)
        {
            string prefix = poster ? "style_" : "bg_";
            if (key == null || !key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(key.Substring(prefix.Length), out int id) || id <= 0) return 0;
            return string.Equals(key, $"{prefix}{id:D2}", StringComparison.OrdinalIgnoreCase) ? id : 0;
        }

        internal static void ImportLegacyDecor(PlayerSaveProfile save)
        {
            if (save?.Paperdoll == null || save.Paperdoll.BattleDecorInitialized) return;
            cached ??= Load();
            save.Paperdoll.ImportBattleDecor(StyleNumber(cached.LoadingPosterId, true),
                StyleNumber(cached.BattleBackgroundId, false));
        }

        internal static bool IsUnlocked(string key, bool poster)
        {
            var pd = GameFlowManager.Instance?.ActiveSave?.Paperdoll;
            int id = StyleNumber(key, poster);
            return id == 1 || (pd != null && (poster ? pd.UnlockedPosterIds : pd.UnlockedBackgroundIds).Contains(id));
        }

        internal static void NotifyEquipped() => OnLoadoutChanged?.Invoke(Current);

        static void EquipDecor(string key, bool poster)
        {
            var flow = GameFlowManager.Instance;
            var pd = flow?.ActiveSave?.Paperdoll;
            var kind = poster ? BlindBoxRewardKind.LoadingPoster : BlindBoxRewardKind.BattleBackground;
            int id = string.IsNullOrWhiteSpace(key) ? 1 : StyleNumber(key.Trim(), poster);
            if (pd == null || !pd.TryEquipBattleDecor(kind, id)) return;
            flow.SaveActive();
            NotifyEquipped();
        }

        public static void SetLoadingPoster(string posterId) => EquipDecor(posterId, true);

        public static void SetCardFace(string cardFaceId)
        {
            if (cached == null) cached = Load();
            cached.CardFaceId = string.IsNullOrWhiteSpace(cardFaceId) ? DefaultCardFaceId : cardFaceId.Trim();
            SaveAndNotify();
        }

        public static void SetBattleBackground(string bgId) => EquipDecor(bgId, false);

        public static void SetProgressRunner(string runnerId)
        {
            if (cached == null) cached = Load();
            cached.ProgressRunnerId = string.IsNullOrWhiteSpace(runnerId) ? DefaultRunnerId : runnerId.Trim();
            SaveAndNotify();
        }

        public static void SetBarrage(string barrageId, int lineIndex = 0, bool enabled = true)
        {
            if (cached == null) cached = Load();
            cached.BarrageId = barrageId ?? NoBarrageId;
            cached.BarrageLineIndex = Mathf.Max(0, lineIndex);
            cached.BarrageEnabled = enabled && !string.IsNullOrEmpty(cached.BarrageId);
            SaveAndNotify();
        }

        // === Discovery & Resolution across all 5 slots ===

        static string BasePackDir() => GameFlowManager.ResolveExternalBasePackDir();

        static T ReadManifest<T>(string path) where T : new()
        {
            try
            {
                var obj = JsonConvert.DeserializeObject<T>(File.ReadAllText(path));
                return obj != null ? obj : new T();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PreBattleLoadout] Parse failed for {path}: {ex.Message}");
                return new T();
            }
        }

        public static PreBattlePosterManifest[] GetInstalledPosters()
        {
            string root = Path.Combine(BasePackDir(), PostersRelDir.Replace('/', Path.DirectorySeparatorChar));
            var list = new List<PreBattlePosterManifest>();
            if (Directory.Exists(root))
            {
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string mp = Path.Combine(dir, "manifest.json");
                    if (!File.Exists(mp)) continue;
                    var m = ReadManifest<PreBattlePosterManifest>(mp);
                    if (string.IsNullOrWhiteSpace(m.id)) m.id = Path.GetFileName(dir);
                    m.DirectoryFullPath = dir;
                    list.Add(m);
                }
            }
            list.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : string.Compare(a.id, b.id, StringComparison.OrdinalIgnoreCase));
            return list.ToArray();
        }

        public static PreBattlePosterManifest ResolvePoster(string posterId = null)
        {
            string target = string.IsNullOrWhiteSpace(posterId) ? Current.LoadingPosterId : posterId.Trim();
            var all = GetInstalledPosters();
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].id, target, StringComparison.OrdinalIgnoreCase)) return all[i];
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].id, DefaultPosterId, StringComparison.OrdinalIgnoreCase)) return all[i];
            return all.Length > 0 ? all[0] : new PreBattlePosterManifest();
        }

        public static PreBattleBackgroundManifest[] GetInstalledBattleBackgrounds()
        {
            string root = Path.Combine(BasePackDir(), BattleBgsRelDir.Replace('/', Path.DirectorySeparatorChar));
            var list = new List<PreBattleBackgroundManifest>();
            if (Directory.Exists(root))
            {
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string mp = Path.Combine(dir, "manifest.json");
                    if (!File.Exists(mp)) continue;
                    var m = ReadManifest<PreBattleBackgroundManifest>(mp);
                    if (string.IsNullOrWhiteSpace(m.id)) m.id = Path.GetFileName(dir);
                    m.DirectoryFullPath = dir;
                    list.Add(m);
                }
            }
            list.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : string.Compare(a.id, b.id, StringComparison.OrdinalIgnoreCase));
            return list.ToArray();
        }

        public static PreBattleBackgroundManifest ResolveBattleBackground(string bgId = null)
        {
            string target = string.IsNullOrWhiteSpace(bgId) ? Current.BattleBackgroundId : bgId.Trim();
            var all = GetInstalledBattleBackgrounds();
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].id, target, StringComparison.OrdinalIgnoreCase)) return all[i];
            return all.Length > 0 ? all[0] : new PreBattleBackgroundManifest();
        }

        /// <summary>
        /// Returns the relative external pack path for the active custom battleground (e.g. "ui/prebattle/battlebgs/bg_06/bg.jpg"),
        /// or null when DefaultBattleBgId ("bg_01") is selected so ExternalAssetProvider uses its classic default battlefield cleanly.
        /// </summary>
        public static string ResolveActiveBattleBackgroundRelativePath()
        {
            string activeId = Current.BattleBackgroundId;
            if (string.IsNullOrWhiteSpace(activeId) || string.Equals(activeId, DefaultBattleBgId, StringComparison.OrdinalIgnoreCase))
                return null;
            var bg = ResolveBattleBackground(activeId);
            if (bg == null || string.IsNullOrEmpty(bg.ImageFullPath) || !File.Exists(bg.ImageFullPath))
                return null;
            return bg.ImageRelPath;
        }

        public static PreBattleCardFaceManifest[] GetInstalledCardFaces()
        {
            var list = new List<PreBattleCardFaceManifest>
            {
                new PreBattleCardFaceManifest
                {
                    id = DefaultCardFaceId,
                    order = 1,
                    name = "奥奇当前形象（默认）",
                    subtitle = "实时同步当前存档的男 / 女小奥奇全身形象",
                    isDefaultAvatar = true
                }
            };
            string root = Path.Combine(BasePackDir(), CardFacesRelDir.Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(root))
            {
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string mp = Path.Combine(dir, "manifest.json");
                    if (!File.Exists(mp)) continue;
                    var m = ReadManifest<PreBattleCardFaceManifest>(mp);
                    if (string.IsNullOrWhiteSpace(m.id)) m.id = Path.GetFileName(dir);
                    m.isDefaultAvatar = false;
                    m.DirectoryFullPath = dir;
                    list.Add(m);
                }
            }
            list.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : string.Compare(a.id, b.id, StringComparison.OrdinalIgnoreCase));
            return list.ToArray();
        }

        public static PreBattleCardFaceManifest ResolveCardFace(string cardFaceId = null)
        {
            string target = string.IsNullOrWhiteSpace(cardFaceId) ? Current.CardFaceId : cardFaceId.Trim();
            var all = GetInstalledCardFaces();
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].id, target, StringComparison.OrdinalIgnoreCase)) return all[i];
            return all[0];
        }

        public static PreBattleRunnerManifest[] GetInstalledRunners()
        {
            string worldDir = Path.Combine(BasePackDir(), WorldDefaultRelDir.Replace('/', Path.DirectorySeparatorChar));
            var list = new List<PreBattleRunnerManifest>
            {
                new PreBattleRunnerManifest
                {
                    id = DefaultRunnerId,
                    order = 1,
                    name = "小诺追苹果（官方经典）",
                    subtitle = "复用场景切换加载条 · 2× MSAA 18 帧丝滑奔跑",
                    atlasFile = "xiaonuo_apple_atlas.png",
                    cols = 6,
                    rows = 3,
                    frames = 18,
                    fps = 22f,
                    cellW = 306,
                    cellH = 140,
                    DirectoryFullPath = worldDir
                }
            };
            string root = Path.Combine(BasePackDir(), RunnersRelDir.Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(root))
            {
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string mp = Path.Combine(dir, "manifest.json");
                    if (!File.Exists(mp)) continue;
                    var m = ReadManifest<PreBattleRunnerManifest>(mp);
                    if (string.IsNullOrWhiteSpace(m.id)) m.id = Path.GetFileName(dir);
                    m.DirectoryFullPath = dir;
                    list.Add(m);
                }
            }
            list.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : string.Compare(a.id, b.id, StringComparison.OrdinalIgnoreCase));
            return list.ToArray();
        }

        public static PreBattleRunnerManifest ResolveRunner(string runnerId = null)
        {
            string target = string.IsNullOrWhiteSpace(runnerId) ? Current.ProgressRunnerId : runnerId.Trim();
            var all = GetInstalledRunners();
            for (int i = 0; i < all.Length; i++)
                if (string.Equals(all[i].id, target, StringComparison.OrdinalIgnoreCase)) return all[i];
            return all[0];
        }

        public static PreBattleBarrageManifest[] GetInstalledBarrages()
        {
            string root = Path.Combine(BasePackDir(), BarragesRelDir.Replace('/', Path.DirectorySeparatorChar));
            var list = new List<PreBattleBarrageManifest>();
            if (Directory.Exists(root))
            {
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string mp = Path.Combine(dir, "manifest.json");
                    if (!File.Exists(mp)) continue;
                    var m = ReadManifest<PreBattleBarrageManifest>(mp);
                    if (string.IsNullOrWhiteSpace(m.id)) m.id = Path.GetFileName(dir);
                    m.DirectoryFullPath = dir;
                    list.Add(m);
                }
            }
            list.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : string.Compare(a.id, b.id, StringComparison.OrdinalIgnoreCase));
            return list.ToArray();
        }
    }
}
