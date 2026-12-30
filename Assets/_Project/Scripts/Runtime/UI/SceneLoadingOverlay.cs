using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public enum LoadingTransitionKind
    {
        World = 0,
        Battle = 1
    }

    public struct BattleLoadingContext
    {
        public string Title;
        public int LeftLeadUnitId;
        public int RightLeadUnitId;
        /// <summary>-1 = auto-read from GameFlowManager.Instance.ActiveSave.Gender (0=boy, 1=girl).</summary>
        public int PlayerGenderOverride;
    }

    public sealed class BattleLoadingStyleInfo
    {
        public string StyleId;
        public int Order;
        public string DisplayName;
        public string Subtitle;
        public string ThumbFullPath;
    }

    /// <summary>
    /// Persistent full-screen async scene & battle preload overlay (DontDestroyOnLoad):
    ///   - World Mode (Title <-> World, Intra-World Map Switch, Battle -> World):
    ///       4K P001 Floating Aoqi Sky-City backdrop + Official LoadingSpriteWithoutCancle_Res progress bar
    ///       + 2x MSAA animated Pet XiaoNuo chasing the rolling red apple (18-frame loop gliding 0%->100%).
    ///   - Battle Mode (World -> Battle, In-Sandbox Preload, and ESC-Menu Live Preview):
    ///       100% authentic Official Flash BattleLoadingStyle 4-layer 960x560 stage architecture:
    ///         Layer 1 (depth=1):   mcBackground clean full-stage arena backdrop (zero placeholder text)
    ///         Layer 2 (depth=9/11): spLAvatar (170,395) Player Boy/Girl Aoqi sprite vs spRAvatar (790,395) Enemy/Boss
    ///         Layer 3 (depth=17):  mcVs transparent multi-frame foreground VS explosion animation ON TOP of avatars
    ///         Layer 4 (depth=76+): Style-specific official mcprogress bar + crisp Chinese progress & classic tips
    ///       * Default style: "style_01" (最初的战斗), with all 15 official Flash styles one-click swappable in ESC menu.
    ///       * True single-pass relay: 0%->25% SceneManager.LoadSceneAsync + 25%->100% REAL ExternalAssetProvider.PreloadBattle.
    /// All dynamically created Texture2D/Sprite assets are explicitly tracked and destroyed on reload / OnDestroy().
    /// </summary>
    public sealed class SceneLoadingOverlay : MonoBehaviour
    {
        public const string DefaultBattleStyleId = "style_01";
        const string BattleStylePrefKey = "Aoqi_BattleLoadingStyleId";
        const string WorldPackRelDir = "ui/loading/world_default";
        const string BattlePacksRelRoot = "ui/loading/battle";
        const float FlashStageAspect = 960f / 560f;

        static readonly string[] WorldLoadingTips =
        {
            "小提示：在【战术】面板里合理安排肉盾与输出站位，可以轻松逆转战局哦！",
            "小提示：精灵体力耗尽时，去【精灵医院】即可免费为背包里的全部精灵恢复满体力～",
            "小提示：点击右上角大地图可快速穿梭奥奇城各大主城与野外栖息地！",
            "小提示：不同属性间存在克制关系，针对对手属性调整出战精灵会事半功倍哦～",
            "小提示：收集更多野生精灵不仅能点亮图鉴，还能解锁丰富的冒险奖励！"
        };

        // Classic-era curated official strategy tips from BattleLoadingSprite.as
        static readonly string[] BattleStrategyTips =
        {
            "战斗小贴士：提升精灵等级是提升战斗力最快的方法！",
            "战斗小贴士：肉盾/防御型精灵适合放在前排承伤，保护后排高攻输出。",
            "战斗小贴士：普通攻击与受击都会积累气势，气势达到 100 点即可释放强力超杀技！",
            "战斗小贴士：精灵触发格挡时可以减少 50% 受到的伤害。",
            "战斗小贴士：精灵触发暴击时可以打出双倍伤害，瞬间逆转战局！",
            "战斗小贴士：阵型总速度决定了敌我双方哪一方抢先出手。",
            "战斗小贴士：巧妙利用属性克制关系，能对对手造成更高伤害哦！",
            "战斗小贴士：在战术面板中升级阵型等级，可以为全队带来可观的属性加成！",
            "战斗小贴士：优先击破对手阵中攻击力最高的精灵，往往是取胜的关键。"
        };

        [Serializable]
        sealed class WorldLoadingManifest
        {
            public string styleId = "world_default";
            public string displayName = "浮空奥奇城 · 小诺追苹果";
            public string bgImage = "bg_p001.jpg";
            public string barFrame = "bar_frame.png";
            public string barFill = "bar_fill.png";
            public string runnerAtlas = "xiaonuo_apple_atlas.png";
            public int runnerCols = 6;
            public int runnerRows = 3;
            public int runnerFrames = 18;
            public float runnerFps = 22f;
            public int runnerCellW = 306;
            public int runnerCellH = 140;
        }

        [Serializable]
        public sealed class VsFrameEntry
        {
            public string file = "";
            public float[] rectNorm = { 0f, 0f, 1f, 1f };
        }

        [Serializable]
        public sealed class BattleLoadingStyleManifest
        {
            public string styleId = DefaultBattleStyleId;
            public int order = 1;
            public string displayName = "最初的战斗";
            public string subtitle = "官方默认经典 · 蓝耀星阵与闪电VS";
            public string kind = "flash_hd_frames_v3"; // "flash_hd_frames_v3" | "flash_layered_v2"
            public string bgImage = "bg.jpg";
            public VsFrameEntry[] vsFrameList;
            public string vsAtlas = "";
            public int vsCols = 4;
            public int vsRows = 3;
            public int vsFrames = 12;
            public int vsLoopStartFrame = 6;
            public float vsFps = 14f;
            public bool vsLoop = false;
            public float[] vsRectNorm = { 0f, 0f, 1f, 1f }; // legacy atlas rect
            public string barFrame = "bar_frame.png";
            public string barFill = "bar_fill.png";
            public float[] barRectNorm = { 0.25f, 0.79f, 0.50f, 0.045f }; // [x0, y0, w, h] top-left normalized
            public float[] leftAvatarNorm = { 170f / 960f, 395f / 560f };
            public float[] rightAvatarNorm = { 790f / 960f, 395f / 560f };
            public string thumb = "thumb.jpg";
            public bool showAvatars = true;
            public bool showTips = true;
            public bool showProgressText = true;
        }

        static SceneLoadingOverlay instance;
        public static SceneLoadingOverlay Instance => instance;
        public static bool IsLoading => instance != null && instance.isTransitioning;
        public static bool IsAwaitingBattleRelay => instance != null && instance.isTransitioning && instance.awaitingBattleRelay;
        public static event Action<string> OnBattleStyleChanged;

        public static string ActiveBattleStyleId
        {
            get
            {
                string saved = PlayerPrefs.GetString(BattleStylePrefKey, DefaultBattleStyleId);
                if (string.IsNullOrWhiteSpace(saved) || string.Equals(saved.Trim(), "classic_default", StringComparison.OrdinalIgnoreCase))
                    return DefaultBattleStyleId;
                return saved.Trim();
            }
        }

        /// <summary>
        /// One-click swap hook for official Flash Battle Loading Styles (e.g. "style_01" .. "style_15").
        /// Persists across sessions and hot-reloads cleanly on the next battle transition or preview.
        /// </summary>
        public static void SetBattleLoadingStyleId(string styleId)
        {
            string normalized = string.IsNullOrWhiteSpace(styleId) ? DefaultBattleStyleId : styleId.Trim();
            PlayerPrefs.SetString(BattleStylePrefKey, normalized);
            PlayerPrefs.Save();
            if (instance != null)
                instance.InvalidateBattleStyleCache();
            OnBattleStyleChanged?.Invoke(normalized);
        }

        /// <summary>
        /// Enumerates all installed battle loading styles sorted by official order (style_01 .. style_15).
        /// </summary>
        public static BattleLoadingStyleInfo[] GetInstalledBattleStyles()
        {
            string root = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                BattlePacksRelRoot.Replace('/', Path.DirectorySeparatorChar));
            var list = new List<BattleLoadingStyleInfo>();
            if (Directory.Exists(root))
            {
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string mPath = Path.Combine(dir, "manifest.json");
                    if (!File.Exists(mPath)) continue;
                    var m = LoadJsonOrDefault<BattleLoadingStyleManifest>(mPath);
                    string sid = !string.IsNullOrWhiteSpace(m.styleId) ? m.styleId : Path.GetFileName(dir);
                    string thumbName = !string.IsNullOrWhiteSpace(m.thumb) ? m.thumb : m.bgImage;
                    string thumbFull = !string.IsNullOrWhiteSpace(thumbName) ? Path.Combine(dir, thumbName) : string.Empty;
                    list.Add(new BattleLoadingStyleInfo
                    {
                        StyleId = sid,
                        Order = m.order > 0 ? m.order : 999,
                        DisplayName = !string.IsNullOrWhiteSpace(m.displayName) ? m.displayName : sid,
                        Subtitle = m.subtitle ?? string.Empty,
                        ThumbFullPath = thumbFull
                    });
                }
            }
            list.Sort((a, b) =>
            {
                int cmp = a.Order.CompareTo(b.Order);
                return cmp != 0 ? cmp : string.Compare(a.StyleId, b.StyleId, StringComparison.OrdinalIgnoreCase);
            });
            return list.ToArray();
        }

        public static string[] GetInstalledBattleStyleIds()
        {
            var all = GetInstalledBattleStyles();
            var ids = new string[all.Length];
            for (int i = 0; i < all.Length; i++) ids[i] = all[i].StyleId;
            return ids;
        }

        public static string GetActiveBattleStyleDisplayName()
        {
            string active = ActiveBattleStyleId;
            var all = GetInstalledBattleStyles();
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].StyleId, active, StringComparison.OrdinalIgnoreCase))
                    return all[i].DisplayName;
            }
            return "最初的战斗";
        }

        public static SceneLoadingOverlay EnsureInstance()
        {
            if (instance != null) return instance;
            var go = new GameObject("SceneLoadingOverlay");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SceneLoadingOverlay>();
            instance.InitializeUi();
            return instance;
        }

        // Root UI
        Canvas rootCanvas;
        CanvasGroup rootGroup;
        Image opaqueBackplateImg;

        // World Mode UI
        GameObject worldGroupGo;
        GameObject worldBgClipGo;
        GameObject worldBottomMistGo;
        Image worldBgImg;
        RectTransform worldBgRt;
        Image worldBarFrameImg;
        Image worldBarFillImg;
        RectTransform worldBarTrackRt;
        RawImage worldRunnerImg;
        RectTransform worldRunnerRt;
        TextMeshProUGUI worldStatusTxt;
        TextMeshProUGUI worldPctTxt;
        TextMeshProUGUI worldTipTxt;

        // Battle Mode UI (100% Authentic Official Flash 960x560 4-Layer Stage)
        GameObject battleGroupGo;
        RectTransform battleStageRt;
        Image battleBgImg;
        RectTransform battleBgRt;
        Image battleLeftShadowImg;
        RectTransform battleLeftShadowRt;
        Image battleRightShadowImg;
        RectTransform battleRightShadowRt;
        Image battleLeftAvatarImg;
        RectTransform battleLeftAvatarRt;
        Image battleRightAvatarImg;
        RectTransform battleRightAvatarRt;
        Image battleVsFrameImg;
        RectTransform battleVsFrameRt;
        RawImage battleVsSeqImg;
        RectTransform battleVsSeqRt;
        RectTransform battleBarTrackRt;
        Image battleBarFrameImg;
        Image battleBarFillImg;
        TextMeshProUGUI battleTitleTxt;
        TextMeshProUGUI battlePctTxt;
        TextMeshProUGUI battleTipTxt;
        TextMeshProUGUI battlePreviewHintTxt;

        // Loaded asset caches (explicitly destroyed on reload / OnDestroy)
        readonly List<UnityEngine.Object> worldOwnedAssets = new List<UnityEngine.Object>();
        readonly List<UnityEngine.Object> battleOwnedAssets = new List<UnityEngine.Object>();
        readonly List<UnityEngine.Object> battleAvatarOwnedAssets = new List<UnityEngine.Object>();
        readonly List<UnityEngine.Object> commonOwnedAssets = new List<UnityEngine.Object>();

        bool worldPackLoaded;
        WorldLoadingManifest worldManifest;
        Texture2D worldRunnerTex;

        string loadedBattleStyleId;
        BattleLoadingStyleManifest battleManifest;
        Texture2D battleVsAtlasTex;
        readonly List<Sprite> battleVsFrameSprites = new List<Sprite>();
        readonly List<Vector4> battleVsFrameAnchors = new List<Vector4>(); // (minX, minY, maxX, maxY)
        int lastAppliedVsFrame = -1;

        bool isTransitioning;
        bool awaitingBattleRelay;
        bool battleRelayCompleted;
        bool battleRelayAborted;
        bool battleRelayStandalone;
        float battleRelayTargetProgress;
        BattleLoadingContext activeBattleCtx;
        Vector2 leftAvatarBasePos;
        Vector2 rightAvatarBasePos;

        LoadingTransitionKind activeKind;
        float visualProgress;
        float animElapsed;
        float tipTimer;
        int tipIndex;
        Coroutine activeRoutine;

        void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnDestroy()
        {
            ReleaseAssetList(worldOwnedAssets);
            ReleaseAssetList(battleOwnedAssets);
            ReleaseAssetList(battleAvatarOwnedAssets);
            ReleaseAssetList(commonOwnedAssets);
            if (instance == this) instance = null;
        }

        void InvalidateBattleStyleCache()
        {
            loadedBattleStyleId = null;
            battleManifest = null;
            battleVsAtlasTex = null;
            battleVsFrameSprites.Clear();
            battleVsFrameAnchors.Clear();
            lastAppliedVsFrame = -1;
            if (battleVsFrameImg != null) battleVsFrameImg.sprite = null;
            if (battleVsSeqImg != null) battleVsSeqImg.texture = null;
            if (battleBgImg != null) battleBgImg.sprite = null;
            if (battleBarFrameImg != null) battleBarFrameImg.sprite = null;
            if (battleBarFillImg != null) battleBarFillImg.sprite = null;
            ReleaseAssetList(battleOwnedAssets);
        }

        static void ReleaseAssetList(List<UnityEngine.Object> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null) Destroy(list[i]);
            }
            list.Clear();
        }

        // === Public Transition Entry Points ===

        public void LoadSceneAsync(string targetSceneName, LoadingTransitionKind kind, string statusText = null)
        {
            if (string.IsNullOrEmpty(targetSceneName)) return;
            if (!Application.isPlaying)
            {
                SceneManager.LoadScene(targetSceneName);
                return;
            }
            if (isTransitioning) return;

            if (kind == LoadingTransitionKind.Battle)
            {
                LoadBattleSceneWithRelay(targetSceneName, new BattleLoadingContext
                {
                    Title = statusText,
                    PlayerGenderOverride = -1
                });
                return;
            }
            gameObject.SetActive(true);
            activeRoutine = StartCoroutine(LoadWorldSceneRoutine(targetSceneName, statusText));
        }

        /// <summary>
        /// Single-pass Battle Scene transition + Unit Atlas Preload relay:
        /// 0%->25% loads BattleSandbox scene, then stays seamlessly open while BattleAppCoordinator
        /// feeds 25%->100% REAL ExternalAssetProvider.PreloadBattle progress, then fades out once!
        /// </summary>
        public void LoadBattleSceneWithRelay(string battleSceneName, BattleLoadingContext ctx)
        {
            if (string.IsNullOrEmpty(battleSceneName)) return;
            if (!Application.isPlaying)
            {
                SceneManager.LoadScene(battleSceneName);
                return;
            }
            if (isTransitioning) return;
            if (ctx.PlayerGenderOverride == 0 && GameFlowManager.Instance?.ActiveSave != null)
                ctx.PlayerGenderOverride = GameFlowManager.Instance.ActiveSave.Gender;
            gameObject.SetActive(true);
            activeRoutine = StartCoroutine(LoadBattleRelayRoutine(battleSceneName, ctx, standalone: false));
        }

        /// <summary>
        /// Opens the official Flash Battle Loading screen for an in-scene unit atlas preload.
        /// </summary>
        public void BeginStandaloneBattleLoad(BattleLoadingContext ctx)
        {
            if (!Application.isPlaying) return;
            if (isTransitioning)
            {
                UpdateBattleContextIfMissing(ctx);
                return;
            }
            if (ctx.PlayerGenderOverride == 0 && GameFlowManager.Instance?.ActiveSave != null)
                ctx.PlayerGenderOverride = GameFlowManager.Instance.ActiveSave.Gender;
            gameObject.SetActive(true);
            activeRoutine = StartCoroutine(LoadBattleRelayRoutine(null, ctx, standalone: true));
        }

        /// <summary>
        /// Live 2.2s full-screen preview invoked from ESC Menu Battle Loading Style selector!
        /// Uses the player's actual Boy/Girl Aoqi character vs classic boss Noah (1001).
        /// Click anywhere or press ESC/Space to dismiss early.
        /// </summary>
        public void PreviewBattleStyle(string styleId, int previewEnemyUnitId = 1001)
        {
            if (!Application.isPlaying || isTransitioning) return;
            gameObject.SetActive(true);
            activeRoutine = StartCoroutine(PreviewBattleStyleRoutine(styleId, previewEnemyUnitId));
        }

        public void UpdateBattleContextIfMissing(BattleLoadingContext ctx)
        {
            if (!isTransitioning || activeKind != LoadingTransitionKind.Battle) return;
            bool changed = false;
            if (string.IsNullOrWhiteSpace(activeBattleCtx.Title) && !string.IsNullOrWhiteSpace(ctx.Title))
            {
                activeBattleCtx.Title = ctx.Title;
                if (battleTitleTxt != null) battleTitleTxt.text = ctx.Title;
            }
            if (activeBattleCtx.RightLeadUnitId <= 0 && ctx.RightLeadUnitId > 0)
            {
                activeBattleCtx.RightLeadUnitId = ctx.RightLeadUnitId;
                changed = true;
            }
            if (changed) ApplyBattleShowdownAvatars(activeBattleCtx);
        }

        /// <summary>
        /// Feeds real ExternalAssetProvider.PreloadBattle progress [0..1] into the active Battle Loading bar.
        /// </summary>
        public void ReportBattleRelayProgress(float unitLoadFraction)
        {
            if (!isTransitioning || !awaitingBattleRelay) return;
            float clamped = Mathf.Clamp01(unitLoadFraction);
            float mapped = battleRelayStandalone
                ? clamped * 0.96f
                : 0.25f + clamped * 0.71f;
            battleRelayTargetProgress = Mathf.Max(battleRelayTargetProgress, mapped);
        }

        public void CompleteBattleRelay()
        {
            if (!isTransitioning || !awaitingBattleRelay) return;
            battleRelayTargetProgress = 1f;
            battleRelayCompleted = true;
        }

        public void AbortBattleRelay()
        {
            if (!isTransitioning) return;
            battleRelayAborted = true;
            if (activeRoutine != null)
            {
                StopCoroutine(activeRoutine);
                activeRoutine = null;
            }
            awaitingBattleRelay = false;
            battleRelayCompleted = false;
            isTransitioning = false;
            rootGroup.alpha = 0f;
            rootGroup.blocksRaycasts = false;
            rootGroup.interactable = false;
            gameObject.SetActive(false);
        }

        /// <summary>
        /// Unified intra-world map-switch transition using the full-screen P001 + official XiaoNuo-chasing-apple
        /// loading screen (same visual polish as Title <-> World, with brisk map-switch pacing).
        /// </summary>
        public IEnumerator RunMapTransition(string mapDisplayName, IEnumerator mapLoadWork)
        {
            if (isTransitioning)
            {
                if (mapLoadWork != null)
                    while (mapLoadWork.MoveNext()) yield return mapLoadWork.Current;
                yield break;
            }

            isTransitioning = true;
            activeKind = LoadingTransitionKind.World;
            animElapsed = 0f;
            visualProgress = 0f;
            tipTimer = 0f;

            string label = string.IsNullOrWhiteSpace(mapDisplayName)
                ? "正在切换场景……"
                : $"正在前往「{mapDisplayName}」……";
            PrepareWorldVisual(label);
            gameObject.SetActive(true);
            rootGroup.blocksRaycasts = true;
            rootGroup.interactable = true;

            const float fadeInDur = 0.14f;
            float t = 0f;
            while (t < fadeInDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                t += dt;
                rootGroup.alpha = SmoothStep(t / fadeInDur);
                visualProgress = Mathf.Lerp(0f, 0.28f, t / fadeInDur);
                UpdateLoadingVisuals(dt);
                yield return null;
            }
            rootGroup.alpha = 1f;

            if (mapLoadWork != null)
            {
                while (mapLoadWork.MoveNext())
                {
                    float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                    visualProgress = Mathf.MoveTowards(visualProgress, 0.86f, dt * 1.6f);
                    UpdateLoadingVisuals(dt);
                    yield return mapLoadWork.Current;
                }
            }

            float finT = 0f;
            float startP = visualProgress;
            const float finDur = 0.16f;
            while (finT < finDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                finT += dt;
                visualProgress = Mathf.Lerp(startP, 1f, SmoothStep(finT / finDur));
                UpdateLoadingVisuals(dt);
                yield return null;
            }
            visualProgress = 1f;
            UpdateLoadingVisuals(0.016f);

            rootGroup.blocksRaycasts = false;
            rootGroup.interactable = false;
            const float fadeOutDur = 0.18f;
            float fOut = 0f;
            while (fOut < fadeOutDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                fOut += dt;
                rootGroup.alpha = 1f - SmoothStep(fOut / fadeOutDur);
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            rootGroup.alpha = 0f;
            gameObject.SetActive(false);
            isTransitioning = false;
        }

        // === Internal Async Coroutines ===

        IEnumerator PreviewBattleStyleRoutine(string styleId, int previewEnemyUnitId)
        {
            isTransitioning = true;
            awaitingBattleRelay = false;
            battleRelayCompleted = false;
            battleRelayAborted = false;
            activeKind = LoadingTransitionKind.Battle;
            animElapsed = 0f;
            visualProgress = 0f;
            tipTimer = 0f;

            string targetStyle = string.IsNullOrWhiteSpace(styleId) ? ActiveBattleStyleId : styleId.Trim();
            var ctx = new BattleLoadingContext
            {
                Title = $"样式预览 · {ResolveDisplayName(targetStyle)}",
                LeftLeadUnitId = 1,
                RightLeadUnitId = previewEnemyUnitId > 0 ? previewEnemyUnitId : 1001,
                PlayerGenderOverride = GameFlowManager.Instance?.ActiveSave?.Gender ?? 0
            };
            activeBattleCtx = ctx;

            PrepareBattleVisual(ctx, targetStyle, showPreviewHint: true);
            gameObject.SetActive(true);
            rootGroup.blocksRaycasts = true;
            rootGroup.interactable = true;

            const float fadeInDur = 0.15f;
            float t = 0f;
            while (t < fadeInDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                t += dt;
                rootGroup.alpha = SmoothStep(t / fadeInDur);
                UpdateLoadingVisuals(dt);
                yield return null;
            }
            rootGroup.alpha = 1f;

            const float previewDur = 3.20f;
            float elapsed = 0f;
            while (elapsed < previewDur)
            {
                if (elapsed > 0.30f && (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Space)))
                    break;
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                elapsed += dt;
                visualProgress = Mathf.Clamp01(elapsed / (previewDur * 0.85f));
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            yield return FinishAndFadeOutRoutine(0.10f, 0.12f, 0.22f);
            activeRoutine = null;
        }

        static string ResolveDisplayName(string styleId)
        {
            var all = GetInstalledBattleStyles();
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].StyleId, styleId, StringComparison.OrdinalIgnoreCase))
                    return all[i].DisplayName;
            }
            return styleId;
        }

        IEnumerator LoadWorldSceneRoutine(string targetSceneName, string statusText)
        {
            isTransitioning = true;
            activeKind = LoadingTransitionKind.World;
            animElapsed = 0f;
            visualProgress = 0f;
            tipTimer = 0f;

            PrepareWorldVisual(statusText);
            gameObject.SetActive(true);
            rootGroup.blocksRaycasts = true;
            rootGroup.interactable = true;

            const float fadeInDur = 0.16f;
            float t = 0f;
            while (t < fadeInDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                t += dt;
                rootGroup.alpha = SmoothStep(t / fadeInDur);
                UpdateLoadingVisuals(dt);
                yield return null;
            }
            rootGroup.alpha = 1f;

            AsyncOperation op = SceneManager.LoadSceneAsync(targetSceneName);
            if (op == null)
            {
                AbortBattleRelay();
                yield break;
            }

            op.allowSceneActivation = false;
            const float minPreActivateTime = 0.56f;
            float loadTimer = 0f;

            while (op.progress < 0.9f || loadTimer < minPreActivateTime)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                loadTimer += dt;
                float realRatio = Mathf.Clamp01(op.progress / 0.9f);
                float timedRatio = Mathf.Clamp01(loadTimer / minPreActivateTime);
                float targetP = Mathf.Min(realRatio, timedRatio) * 0.80f;
                visualProgress = Mathf.MoveTowards(visualProgress, targetP, dt * 1.45f);
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            op.allowSceneActivation = true;
            while (!op.isDone)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                visualProgress = Mathf.MoveTowards(visualProgress, 0.92f, dt * 0.9f);
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            for (int settle = 0; settle < 2; settle++)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                visualProgress = Mathf.MoveTowards(visualProgress, 0.96f, dt * 1.2f);
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            yield return FinishAndFadeOutRoutine(0.18f, 0.09f, 0.24f);
            activeRoutine = null;
        }

        IEnumerator LoadBattleRelayRoutine(string battleSceneName, BattleLoadingContext ctx, bool standalone)
        {
            isTransitioning = true;
            awaitingBattleRelay = true;
            battleRelayCompleted = false;
            battleRelayAborted = false;
            battleRelayStandalone = standalone;
            battleRelayTargetProgress = 0f;
            activeBattleCtx = ctx;
            activeKind = LoadingTransitionKind.Battle;
            animElapsed = 0f;
            visualProgress = 0f;
            tipTimer = 0f;

            PrepareBattleVisual(ctx, ActiveBattleStyleId, showPreviewHint: false);
            gameObject.SetActive(true);
            rootGroup.blocksRaycasts = true;
            rootGroup.interactable = true;

            float fadeInDur = standalone ? 0.10f : 0.14f;
            float t = 0f;
            while (t < fadeInDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                t += dt;
                rootGroup.alpha = SmoothStep(t / fadeInDur);
                UpdateLoadingVisuals(dt);
                yield return null;
            }
            rootGroup.alpha = 1f;

            // Phase A (0% -> 25%): Async load BattleSandbox scene
            if (!standalone && !string.IsNullOrEmpty(battleSceneName))
            {
                AsyncOperation op = SceneManager.LoadSceneAsync(battleSceneName);
                if (op == null)
                {
                    AbortBattleRelay();
                    yield break;
                }

                while (!op.isDone)
                {
                    float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                    float sceneP = Mathf.Clamp01(op.progress / 0.9f) * 0.25f;
                    battleRelayTargetProgress = Mathf.Max(battleRelayTargetProgress, sceneP);
                    visualProgress = Mathf.MoveTowards(visualProgress, battleRelayTargetProgress, dt * 1.6f);
                    UpdateLoadingVisuals(dt);
                    yield return null;
                }
                battleRelayTargetProgress = Mathf.Max(battleRelayTargetProgress, 0.25f);
            }

            // Phase B (25% -> 96%): Hold smoothly while BattleAppCoordinator runs REAL PreloadBattle!
            float waitElapsed = 0f;
            const float minBattleShowcase = 1.25f;
            const float maxSafetyTimeout = 18.0f;

            while ((!battleRelayCompleted || animElapsed < minBattleShowcase) && !battleRelayAborted && waitElapsed < maxSafetyTimeout)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                waitElapsed += dt;
                float target = battleRelayCompleted ? 0.96f : battleRelayTargetProgress;
                visualProgress = Mathf.MoveTowards(visualProgress, target, dt * 2.2f);
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            if (battleRelayAborted) yield break;

            yield return null;
            yield return FinishAndFadeOutRoutine(0.16f, 0.12f, 0.24f);
            awaitingBattleRelay = false;
            battleRelayCompleted = false;
            activeRoutine = null;
        }

        IEnumerator FinishAndFadeOutRoutine(float finishDur, float holdDur, float fadeOutDur)
        {
            float finishT = 0f;
            float startP = visualProgress;
            while (finishT < finishDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                finishT += dt;
                visualProgress = Mathf.Lerp(startP, 1f, SmoothStep(finishT / finishDur));
                UpdateLoadingVisuals(dt);
                yield return null;
            }
            visualProgress = 1f;
            UpdateLoadingVisuals(0.016f);

            float holdT = 0f;
            while (holdT < holdDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                holdT += dt;
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            rootGroup.blocksRaycasts = false;
            rootGroup.interactable = false;
            float fOut = 0f;
            while (fOut < fadeOutDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                fOut += dt;
                rootGroup.alpha = 1f - SmoothStep(fOut / fadeOutDur);
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            rootGroup.alpha = 0f;
            gameObject.SetActive(false);
            isTransitioning = false;
        }

        // === Visual Preparation & Frame Updates ===

        void PrepareWorldVisual(string statusText)
        {
            if (opaqueBackplateImg != null)
                opaqueBackplateImg.color = new Color(0.02f, 0.05f, 0.13f, 1f);
            EnsureWorldPackLoaded();
            worldGroupGo.SetActive(true);
            battleGroupGo.SetActive(false);

            if (worldBgClipGo != null) worldBgClipGo.SetActive(true);
            if (worldBottomMistGo != null) worldBottomMistGo.SetActive(true);
            if (worldTipTxt != null)
            {
                worldTipTxt.gameObject.SetActive(true);
                tipIndex = UnityEngine.Random.Range(0, WorldLoadingTips.Length);
                worldTipTxt.text = WorldLoadingTips[tipIndex];
            }

            worldStatusTxt.text = string.IsNullOrWhiteSpace(statusText) ? "正在进入奥奇大陆……" : statusText;
            worldPctTxt.text = "0%";
            if (worldBgRt != null) worldBgRt.localScale = Vector3.one;
            ApplyWorldProgressVisual(0f);
        }

        void PrepareBattleVisual(BattleLoadingContext ctx, string requestedStyleId, bool showPreviewHint)
        {
            if (opaqueBackplateImg != null)
                opaqueBackplateImg.color = new Color(0.02f, 0.05f, 0.13f, 1f);
            EnsureBattleStyleLoaded(requestedStyleId);
            worldGroupGo.SetActive(false);
            battleGroupGo.SetActive(true);

            ApplyBattleStageLayoutFromManifest();
            ApplyBattleShowdownAvatars(ctx);

            battleTitleTxt.text = !string.IsNullOrWhiteSpace(ctx.Title) ? ctx.Title : "正在加载战斗资源……";
            battlePctTxt.text = "0%";
            tipIndex = UnityEngine.Random.Range(0, BattleStrategyTips.Length);
            battleTipTxt.text = (battleManifest == null || battleManifest.showTips) ? BattleStrategyTips[tipIndex] : string.Empty;
            if (battlePctTxt != null)
                battlePctTxt.gameObject.SetActive(battleManifest == null || battleManifest.showProgressText);
            if (battlePreviewHintTxt != null)
                battlePreviewHintTxt.gameObject.SetActive(showPreviewHint);

            if (battleBgRt != null) battleBgRt.localScale = Vector3.one;
            if (battleVsFrameRt != null) battleVsFrameRt.localScale = Vector3.one;
            lastAppliedVsFrame = -1;
            ApplyBattleProgressVisual(0f);
            UpdateBattleLayeredAnimation(0f);
        }

        void ApplyBattleStageLayoutFromManifest()
        {
            if (battleManifest == null) return;

            // Layer 3: Foreground mcVs exact official 960x560 stage rect
            if (battleVsSeqRt != null && battleManifest.vsRectNorm != null && battleManifest.vsRectNorm.Length == 4)
            {
                float x0 = Mathf.Clamp01(battleManifest.vsRectNorm[0]);
                float y0 = Mathf.Clamp01(battleManifest.vsRectNorm[1]);
                float w = Mathf.Clamp01(battleManifest.vsRectNorm[2]);
                float h = Mathf.Clamp01(battleManifest.vsRectNorm[3]);
                battleVsSeqRt.anchorMin = new Vector2(x0, 1f - y0 - h);
                battleVsSeqRt.anchorMax = new Vector2(x0 + w, 1f - y0);
                battleVsSeqRt.offsetMin = Vector2.zero;
                battleVsSeqRt.offsetMax = Vector2.zero;
            }

            // Layer 4: Official mcprogress bar exact 960x560 stage rect
            if (battleBarTrackRt != null && battleManifest.barRectNorm != null && battleManifest.barRectNorm.Length == 4)
            {
                float bx = Mathf.Clamp01(battleManifest.barRectNorm[0]);
                float by = Mathf.Clamp01(battleManifest.barRectNorm[1]);
                float bw = Mathf.Clamp01(battleManifest.barRectNorm[2]);
                float bh = Mathf.Clamp01(battleManifest.barRectNorm[3]);
                battleBarTrackRt.anchorMin = new Vector2(bx, 1f - by - bh);
                battleBarTrackRt.anchorMax = new Vector2(bx + bw, 1f - by);
                battleBarTrackRt.offsetMin = Vector2.zero;
                battleBarTrackRt.offsetMax = Vector2.zero;
            }

            // Layer 2: Official spLAvatar (170, 395) & spRAvatar (790, 395) foot anchors
            float lx = (battleManifest.leftAvatarNorm != null && battleManifest.leftAvatarNorm.Length >= 2)
                ? battleManifest.leftAvatarNorm[0] : (170f / 960f);
            float ly = (battleManifest.leftAvatarNorm != null && battleManifest.leftAvatarNorm.Length >= 2)
                ? battleManifest.leftAvatarNorm[1] : (395f / 560f);
            float rx = (battleManifest.rightAvatarNorm != null && battleManifest.rightAvatarNorm.Length >= 2)
                ? battleManifest.rightAvatarNorm[0] : (790f / 960f);
            float ry = (battleManifest.rightAvatarNorm != null && battleManifest.rightAvatarNorm.Length >= 2)
                ? battleManifest.rightAvatarNorm[1] : (395f / 560f);

            // Place avatars with bottom-center pivot anchored directly on the pedestal surface
            if (battleLeftAvatarRt != null)
            {
                battleLeftAvatarRt.anchorMin = battleLeftAvatarRt.anchorMax = new Vector2(lx, 1f - ly);
                battleLeftAvatarRt.pivot = new Vector2(0.5f, 0.06f);
                leftAvatarBasePos = new Vector2(0f, -18f);
                battleLeftAvatarRt.anchoredPosition = leftAvatarBasePos;
            }
            if (battleLeftShadowRt != null)
            {
                battleLeftShadowRt.anchorMin = battleLeftShadowRt.anchorMax = new Vector2(lx, 1f - ly);
                battleLeftShadowRt.pivot = new Vector2(0.5f, 0.5f);
                battleLeftShadowRt.anchoredPosition = new Vector2(0f, -16f);
            }
            if (battleRightAvatarRt != null)
            {
                battleRightAvatarRt.anchorMin = battleRightAvatarRt.anchorMax = new Vector2(rx, 1f - ry);
                battleRightAvatarRt.pivot = new Vector2(0.5f, 0.06f);
                rightAvatarBasePos = new Vector2(0f, -18f);
                battleRightAvatarRt.anchoredPosition = rightAvatarBasePos;
            }
            if (battleRightShadowRt != null)
            {
                battleRightShadowRt.anchorMin = battleRightShadowRt.anchorMax = new Vector2(rx, 1f - ry);
                battleRightShadowRt.pivot = new Vector2(0.5f, 0.5f);
                battleRightShadowRt.anchoredPosition = new Vector2(0f, -16f);
            }
        }

        void ApplyBattleShowdownAvatars(BattleLoadingContext ctx)
        {
            ReleaseAssetList(battleAvatarOwnedAssets);
            if (battleLeftAvatarImg == null || battleRightAvatarImg == null) return;

            bool show = battleManifest == null || battleManifest.showAvatars;

            // Left: Official Player Boy / Girl Aoqi full sprite (per official Flash DownloadPlayerAvatarCommand!)
            int gender = ctx.PlayerGenderOverride >= 0
                ? ctx.PlayerGenderOverride
                : (GameFlowManager.Instance?.ActiveSave?.Gender ?? 0);
            Sprite leftSp = show ? LoadPlayerAoqiSprite(gender, battleAvatarOwnedAssets) : null;
            if (leftSp == null && show && ctx.LeftLeadUnitId > 0)
                leftSp = LoadUnitPortrait(ctx.LeftLeadUnitId, battleAvatarOwnedAssets);

            // Right: Enemy / Boss Lead unit portrait facing left toward the player
            Sprite rightSp = show && ctx.RightLeadUnitId > 0
                ? LoadUnitPortrait(ctx.RightLeadUnitId, battleAvatarOwnedAssets)
                : null;

            battleLeftAvatarImg.sprite = leftSp;
            battleLeftAvatarImg.gameObject.SetActive(leftSp != null);
            if (battleLeftShadowImg != null) battleLeftShadowImg.gameObject.SetActive(leftSp != null);

            battleRightAvatarImg.sprite = rightSp;
            battleRightAvatarImg.gameObject.SetActive(rightSp != null);
            if (battleRightShadowImg != null) battleRightShadowImg.gameObject.SetActive(rightSp != null);
        }

        static Sprite LoadPlayerAoqiSprite(int gender, List<UnityEngine.Object> owner)
        {
            string baseDir = GameFlowManager.ResolveExternalBasePackDir();
            string primary = Path.Combine(baseDir, "prologue", "create_role", gender == 1 ? "girl.png" : "boy.png");
            string fallback = Path.Combine(baseDir, "prologue", "create_role", "boy.png");
            string target = File.Exists(primary) ? primary : (File.Exists(fallback) ? fallback : null);
            if (string.IsNullOrEmpty(target)) return null;
            return LoadTightTrimmedSpriteFromFile(target, owner);
        }

        static Sprite LoadUnitPortrait(int unitId, List<UnityEngine.Object> owner)
        {
            string unitDir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "units", unitId.ToString());
            string p1 = Path.Combine(unitDir, "portrait.png");
            if (File.Exists(p1)) return LoadTightTrimmedSpriteFromFile(p1, owner);
            string p2 = Path.Combine(unitDir, "avatar.png");
            if (File.Exists(p2)) return LoadTightTrimmedSpriteFromFile(p2, owner);
            return null;
        }

        /// <summary>
        /// Loads a PNG and creates a Sprite cropped strictly to its non-transparent alpha bounding box,
        /// ensuring feet sit crisply on official spLAvatar / spRAvatar pedestals with consistent height.
        /// </summary>
        static Sprite LoadTightTrimmedSpriteFromFile(string fullPath, List<UnityEngine.Object> owner)
        {
            Texture2D tex = LoadTextureFromFile(fullPath, owner);
            if (tex == null) return null;

            Color32[] px = tex.GetPixels32();
            int w = tex.width;
            int h = tex.height;
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    if (px[row + x].a > 12)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            Rect rect = (maxX > minX && maxY > minY)
                ? new Rect(minX, minY, maxX - minX + 1, maxY - minY + 1)
                : new Rect(0f, 0f, w, h);

            var sp = Sprite.Create(tex, rect, new Vector2(0.5f, 0.05f), 100f);
            owner.Add(sp);
            return sp;
        }

        void UpdateLoadingVisuals(float dt)
        {
            animElapsed += dt;
            tipTimer += dt;

            if (activeKind == LoadingTransitionKind.World)
            {
                if (worldBgRt != null)
                {
                    float sc = 1.0f + Mathf.Min(animElapsed * 0.014f, 0.045f);
                    worldBgRt.localScale = new Vector3(sc, sc, 1f);
                }

                if (worldRunnerImg != null && worldRunnerTex != null && worldManifest != null && worldManifest.runnerFrames > 0)
                {
                    int frame = Mathf.FloorToInt(animElapsed * worldManifest.runnerFps) % worldManifest.runnerFrames;
                    worldRunnerImg.uvRect = ComputeGridUvRect(frame, worldManifest.runnerCols, worldManifest.runnerRows);
                }

                ApplyWorldProgressVisual(visualProgress);

                if (tipTimer >= 5.0f)
                {
                    tipTimer = 0f;
                    tipIndex = (tipIndex + 1) % WorldLoadingTips.Length;
                    worldTipTxt.text = WorldLoadingTips[tipIndex];
                }
            }
            else
            {
                UpdateBattleLayeredAnimation(animElapsed);
                ApplyBattleProgressVisual(visualProgress);

                if (tipTimer >= 5.0f && (battleManifest == null || battleManifest.showTips))
                {
                    tipTimer = 0f;
                    tipIndex = (tipIndex + 1) % BattleStrategyTips.Length;
                    battleTipTxt.text = BattleStrategyTips[tipIndex];
                }
            }
        }

        void UpdateBattleLayeredAnimation(float t)
        {
            // Layer 1: Ultra-subtle zoom preserving 1:1 native 1920x1120 crispness
            if (battleBgRt != null)
            {
                float sc = 1.0f + Mathf.Min(t * 0.006f, 0.015f);
                battleBgRt.localScale = new Vector3(sc, sc, 1f);
            }

            // Layer 2: Unhurried 0.45s heroic slide-in onto official pedestals + gentle combat breathing
            float avU = Mathf.Clamp01(t / 0.45f);
            float avEase = 1f - Mathf.Pow(1f - avU, 3f);
            float bob = Mathf.Sin(t * 1.9f) * 3.5f;

            if (battleLeftAvatarRt != null && battleLeftAvatarImg.gameObject.activeSelf)
            {
                float slideX = Mathf.Lerp(-200f, 0f, avEase);
                battleLeftAvatarRt.anchoredPosition = new Vector2(leftAvatarBasePos.x + slideX, leftAvatarBasePos.y + bob);
                battleLeftAvatarImg.color = new Color(1f, 1f, 1f, avEase);
                if (battleLeftShadowImg != null)
                    battleLeftShadowImg.color = new Color(0f, 0f, 0f, avEase * 0.46f);
            }
            if (battleRightAvatarRt != null && battleRightAvatarImg.gameObject.activeSelf)
            {
                float slideX = Mathf.Lerp(200f, 0f, avEase);
                battleRightAvatarRt.anchoredPosition = new Vector2(rightAvatarBasePos.x + slideX, rightAvatarBasePos.y - bob * 0.85f);
                battleRightAvatarImg.color = new Color(1f, 1f, 1f, avEase);
                if (battleRightShadowImg != null)
                    battleRightShadowImg.color = new Color(0f, 0f, 0f, avEase * 0.46f);
            }

            // Layer 3a (HD v3): Native 2x per-frame tightly-cropped mcVs sprites at authentic Flash pacing!
            if (battleVsFrameImg != null && battleVsFrameImg.gameObject.activeSelf && battleVsFrameSprites.Count > 0 && battleManifest != null)
            {
                int total = battleVsFrameSprites.Count;
                float fps = battleManifest.vsFps > 1f ? battleManifest.vsFps : 12f;
                int rawFrame = Mathf.FloorToInt(t * fps);
                int frame = battleManifest.vsLoop ? (rawFrame % total) : Mathf.Min(rawFrame, total - 1);

                if (frame != lastAppliedVsFrame)
                {
                    lastAppliedVsFrame = frame;
                    battleVsFrameImg.sprite = battleVsFrameSprites[frame];
                    Vector4 anc = battleVsFrameAnchors[frame];
                    battleVsFrameRt.anchorMin = new Vector2(anc.x, anc.y);
                    battleVsFrameRt.anchorMax = new Vector2(anc.z, anc.w);
                    battleVsFrameRt.offsetMin = Vector2.zero;
                    battleVsFrameRt.offsetMax = Vector2.zero;
                }

                // Once settled on the final peak frame (official stop()), add a calm subtle heroic breathing pulse
                if (!battleManifest.vsLoop && rawFrame >= total - 1)
                {
                    float settledT = Mathf.Max(0f, t - (total - 1) / fps);
                    float pulse = 1.0f + Mathf.Sin(settledT * 2.2f) * 0.012f;
                    battleVsFrameRt.localScale = new Vector3(pulse, pulse, 1f);
                }
                else
                {
                    battleVsFrameRt.localScale = Vector3.one;
                }
            }
            // Layer 3b (Legacy v2 atlas fallback)
            else if (battleVsSeqImg != null && battleVsSeqImg.gameObject.activeSelf && battleVsAtlasTex != null && battleManifest != null && battleManifest.vsFrames > 0)
            {
                int total = battleManifest.vsFrames;
                float fps = battleManifest.vsFps > 1f ? battleManifest.vsFps : 12f;
                int rawFrame = Mathf.FloorToInt(t * fps);
                int frame = battleManifest.vsLoop ? (rawFrame % total) : Mathf.Min(rawFrame, total - 1);
                battleVsSeqImg.uvRect = ComputeGridUvRect(frame, battleManifest.vsCols, battleManifest.vsRows);
            }
        }

        void ApplyWorldProgressVisual(float p)
        {
            p = Mathf.Clamp01(p);
            if (worldBarFillImg != null) worldBarFillImg.fillAmount = p;
            if (worldPctTxt != null) worldPctTxt.text = Mathf.RoundToInt(p * 100f).ToString() + "%";
            if (worldRunnerRt != null && worldBarTrackRt != null)
            {
                float halfW = worldBarTrackRt.sizeDelta.x * 0.5f;
                float x = Mathf.Lerp(-halfW + 34f, halfW - 34f, p);
                worldRunnerRt.anchoredPosition = new Vector2(x, 62f);
            }
        }

        void ApplyBattleProgressVisual(float p)
        {
            p = Mathf.Clamp01(p);
            if (battleBarFillImg != null) battleBarFillImg.fillAmount = p;
            if (battlePctTxt != null) battlePctTxt.text = Mathf.RoundToInt(p * 100f).ToString() + "%";
        }

        static Rect ComputeGridUvRect(int frameIndex, int cols, int rows)
        {
            cols = Mathf.Max(1, cols);
            rows = Mathf.Max(1, rows);
            int r = frameIndex / cols;
            int c = frameIndex % cols;
            float cw = 1f / cols;
            float ch = 1f / rows;
            float u = c * cw;
            float v = 1f - (r + 1) * ch;
            return new Rect(u, v, cw, ch);
        }

        // === Asset Loading ===

        void EnsureWorldPackLoaded()
        {
            if (worldPackLoaded) return;
            worldPackLoaded = true;

            string dir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), WorldPackRelDir.Replace('/', Path.DirectorySeparatorChar));
            worldManifest = LoadJsonOrDefault<WorldLoadingManifest>(Path.Combine(dir, "manifest.json"));

            Sprite bgSp = LoadSpriteFromFile(Path.Combine(dir, worldManifest.bgImage), worldOwnedAssets);
            if (bgSp != null && worldBgImg != null)
            {
                worldBgImg.sprite = bgSp;
                worldBgImg.color = Color.white;
                var fitter = worldBgImg.GetComponent<AspectRatioFitter>();
                if (fitter != null)
                    fitter.aspectRatio = (float)bgSp.texture.width / Mathf.Max(1, bgSp.texture.height);
            }

            Sprite barFr = LoadSpriteFromFile(Path.Combine(dir, worldManifest.barFrame), worldOwnedAssets);
            Sprite barFl = LoadSpriteFromFile(Path.Combine(dir, worldManifest.barFill), worldOwnedAssets);
            if (barFr != null && worldBarFrameImg != null)
            {
                worldBarFrameImg.sprite = barFr;
                worldBarFrameImg.color = Color.white;
            }
            if (barFl != null && worldBarFillImg != null)
            {
                worldBarFillImg.sprite = barFl;
                worldBarFillImg.color = Color.white;
            }

            worldRunnerTex = LoadTextureFromFile(Path.Combine(dir, worldManifest.runnerAtlas), worldOwnedAssets);
            if (worldRunnerTex != null && worldRunnerImg != null)
            {
                worldRunnerImg.texture = worldRunnerTex;
                worldRunnerImg.color = Color.white;
                float aspect = (float)Mathf.Max(1, worldManifest.runnerCellW) / Mathf.Max(1, worldManifest.runnerCellH);
                float h = 112f;
                worldRunnerRt.sizeDelta = new Vector2(h * aspect, h);
                worldRunnerImg.uvRect = ComputeGridUvRect(0, worldManifest.runnerCols, worldManifest.runnerRows);
            }
        }

        void EnsureBattleStyleLoaded(string requestedStyleId)
        {
            string targetId = string.IsNullOrWhiteSpace(requestedStyleId) ? DefaultBattleStyleId : requestedStyleId.Trim();
            string baseRoot = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), BattlePacksRelRoot.Replace('/', Path.DirectorySeparatorChar));
            string dir = Path.Combine(baseRoot, targetId);
            if (!File.Exists(Path.Combine(dir, "manifest.json")))
            {
                targetId = DefaultBattleStyleId;
                dir = Path.Combine(baseRoot, targetId);
            }

            if (string.Equals(loadedBattleStyleId, targetId, StringComparison.OrdinalIgnoreCase) && battleManifest != null)
                return;

            InvalidateBattleStyleCache();
            loadedBattleStyleId = targetId;
            battleManifest = LoadJsonOrDefault<BattleLoadingStyleManifest>(Path.Combine(dir, "manifest.json"));

            // Layer 1: Clean stage backdrop
            Sprite bgSp = LoadSpriteFromFile(Path.Combine(dir, battleManifest.bgImage), battleOwnedAssets);
            if (bgSp != null && battleBgImg != null)
            {
                battleBgImg.sprite = bgSp;
                battleBgImg.color = Color.white;
            }

            // Layer 3: Prefer HD v3 per-frame native 2x PNGs; fall back cleanly to legacy atlas if present
            bool hasHdFrames = battleManifest.vsFrameList != null && battleManifest.vsFrameList.Length > 0;
            if (hasHdFrames)
            {
                for (int i = 0; i < battleManifest.vsFrameList.Length; i++)
                {
                    var fe = battleManifest.vsFrameList[i];
                    if (fe == null || string.IsNullOrEmpty(fe.file)) continue;
                    string full = Path.Combine(dir, fe.file.Replace('/', Path.DirectorySeparatorChar));
                    Sprite sp = LoadSpriteFromFile(full, battleOwnedAssets);
                    if (sp == null) continue;
                    float x0 = (fe.rectNorm != null && fe.rectNorm.Length == 4) ? Mathf.Clamp01(fe.rectNorm[0]) : 0f;
                    float y0 = (fe.rectNorm != null && fe.rectNorm.Length == 4) ? Mathf.Clamp01(fe.rectNorm[1]) : 0f;
                    float w = (fe.rectNorm != null && fe.rectNorm.Length == 4) ? Mathf.Clamp01(fe.rectNorm[2]) : 1f;
                    float h = (fe.rectNorm != null && fe.rectNorm.Length == 4) ? Mathf.Clamp01(fe.rectNorm[3]) : 1f;
                    battleVsFrameSprites.Add(sp);
                    battleVsFrameAnchors.Add(new Vector4(x0, 1f - y0 - h, x0 + w, 1f - y0));
                }
            }

            bool useHdFrames = battleVsFrameSprites.Count > 0;
            if (battleVsFrameImg != null)
            {
                battleVsFrameImg.gameObject.SetActive(useHdFrames);
                if (useHdFrames)
                {
                    battleVsFrameImg.sprite = battleVsFrameSprites[0];
                    battleVsFrameImg.color = Color.white;
                }
            }

            battleVsAtlasTex = (!useHdFrames && !string.IsNullOrEmpty(battleManifest.vsAtlas))
                ? LoadTextureFromFile(Path.Combine(dir, battleManifest.vsAtlas), battleOwnedAssets)
                : null;
            bool hasAtlasVs = !useHdFrames && battleVsAtlasTex != null && battleManifest.vsFrames > 0;
            if (battleVsSeqImg != null)
            {
                battleVsSeqImg.gameObject.SetActive(hasAtlasVs);
                if (hasAtlasVs)
                {
                    battleVsSeqImg.texture = battleVsAtlasTex;
                    battleVsSeqImg.color = Color.white;
                    battleVsSeqImg.uvRect = ComputeGridUvRect(0, battleManifest.vsCols, battleManifest.vsRows);
                }
            }

            // Layer 4: Style-specific official mcprogress bar
            Sprite bf = LoadSpriteFromFile(Path.Combine(dir, battleManifest.barFrame), battleOwnedAssets);
            Sprite bfl = LoadSpriteFromFile(Path.Combine(dir, battleManifest.barFill), battleOwnedAssets);
            if (bf != null && battleBarFrameImg != null) { battleBarFrameImg.sprite = bf; battleBarFrameImg.color = Color.white; }
            if (bfl != null && battleBarFillImg != null) { battleBarFillImg.sprite = bfl; battleBarFillImg.color = Color.white; }
        }

        static T LoadJsonOrDefault<T>(string path) where T : new()
        {
            if (!File.Exists(path)) return new T();
            try
            {
                var obj = JsonConvert.DeserializeObject<T>(File.ReadAllText(path));
                return obj != null ? obj : new T();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SceneLoadingOverlay] Failed to parse {path}: {e.Message}");
                return new T();
            }
        }

        static Texture2D LoadTextureFromFile(string fullPath, List<UnityEngine.Object> owner)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;
            byte[] bytes = File.ReadAllBytes(fullPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes))
            {
                Destroy(tex);
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            owner.Add(tex);
            return tex;
        }

        static Sprite LoadSpriteFromFile(string fullPath, List<UnityEngine.Object> owner)
        {
            Texture2D tex = LoadTextureFromFile(fullPath, owner);
            if (tex == null) return null;
            var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            owner.Add(sp);
            return sp;
        }

        // === UI Hierarchy Construction ===

        void InitializeUi()
        {
            rootCanvas = gameObject.AddComponent<Canvas>();
            rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            rootCanvas.sortingOrder = 32000;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            gameObject.AddComponent<GraphicRaycaster>();
            rootGroup = gameObject.AddComponent<CanvasGroup>();
            rootGroup.alpha = 0f;
            rootGroup.blocksRaycasts = false;
            rootGroup.interactable = false;

            var rootRt = GetComponent<RectTransform>();

            var backGo = new GameObject("OpaqueSafetyBackplate", typeof(RectTransform), typeof(Image));
            backGo.transform.SetParent(rootRt, false);
            StretchFull(backGo.GetComponent<RectTransform>());
            opaqueBackplateImg = backGo.GetComponent<Image>();
            opaqueBackplateImg.color = new Color(0.02f, 0.05f, 0.13f, 1f);

            Sprite mistSp = CreateBottomMistSprite();
            Sprite shadowSp = CreateSoftFootShadowSprite();
            BuildWorldLoadingGroup(rootRt, mistSp);
            BuildBattleLoadingGroup(rootRt, mistSp, shadowSp);

            gameObject.SetActive(false);
        }

        void BuildWorldLoadingGroup(RectTransform parent, Sprite bottomMistSp)
        {
            worldGroupGo = new GameObject("WorldLoadingGroup", typeof(RectTransform));
            worldGroupGo.transform.SetParent(parent, false);
            var gRt = worldGroupGo.GetComponent<RectTransform>();
            StretchFull(gRt);

            worldBgClipGo = new GameObject("WorldBgClip", typeof(RectTransform), typeof(RectMask2D));
            worldBgClipGo.transform.SetParent(gRt, false);
            var clipRt = worldBgClipGo.GetComponent<RectTransform>();
            StretchFull(clipRt);

            var bgGo = new GameObject("WorldBgP001", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
            bgGo.transform.SetParent(clipRt, false);
            worldBgRt = bgGo.GetComponent<RectTransform>();
            StretchFull(worldBgRt);
            worldBgImg = bgGo.GetComponent<Image>();
            worldBgImg.color = new Color(0.06f, 0.14f, 0.28f, 1f);
            worldBgImg.raycastTarget = false;
            var fitter = bgGo.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 16f / 9f;

            worldBottomMistGo = new GameObject("WorldBottomMist", typeof(RectTransform), typeof(Image));
            worldBottomMistGo.transform.SetParent(gRt, false);
            var mRt = worldBottomMistGo.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0f, 0f);
            mRt.anchorMax = new Vector2(1f, 0f);
            mRt.pivot = new Vector2(0.5f, 0f);
            mRt.anchoredPosition = Vector2.zero;
            mRt.sizeDelta = new Vector2(0f, 340f);
            var mImg = worldBottomMistGo.GetComponent<Image>();
            mImg.sprite = bottomMistSp;
            mImg.raycastTarget = false;

            worldBarTrackRt = CreateRect("WorldBarContainer", gRt);
            worldBarTrackRt.anchorMin = worldBarTrackRt.anchorMax = new Vector2(0.5f, 0f);
            worldBarTrackRt.pivot = new Vector2(0.5f, 0.5f);
            worldBarTrackRt.anchoredPosition = new Vector2(0f, 134f);
            worldBarTrackRt.sizeDelta = new Vector2(820f, 52f);

            var frameGo = new GameObject("OfficialBarFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(worldBarTrackRt, false);
            StretchFull(frameGo.GetComponent<RectTransform>());
            worldBarFrameImg = frameGo.GetComponent<Image>();
            worldBarFrameImg.color = new Color(0.10f, 0.24f, 0.48f, 0.85f);
            worldBarFrameImg.raycastTarget = false;

            var fillGo = new GameObject("OfficialBarFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(worldBarTrackRt, false);
            StretchFull(fillGo.GetComponent<RectTransform>());
            worldBarFillImg = fillGo.GetComponent<Image>();
            worldBarFillImg.type = Image.Type.Filled;
            worldBarFillImg.fillMethod = Image.FillMethod.Horizontal;
            worldBarFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            worldBarFillImg.fillAmount = 0f;
            worldBarFillImg.color = new Color(0.28f, 0.82f, 1f, 1f);
            worldBarFillImg.raycastTarget = false;

            var runGo = new GameObject("XiaoNuoAppleRunner", typeof(RectTransform), typeof(RawImage));
            runGo.transform.SetParent(worldBarTrackRt, false);
            worldRunnerRt = runGo.GetComponent<RectTransform>();
            worldRunnerRt.anchorMin = worldRunnerRt.anchorMax = new Vector2(0.5f, 0.5f);
            worldRunnerRt.pivot = new Vector2(0.5f, 0.5f);
            worldRunnerRt.anchoredPosition = new Vector2(-376f, 62f);
            worldRunnerRt.sizeDelta = new Vector2(264f, 112f);
            worldRunnerImg = runGo.GetComponent<RawImage>();
            worldRunnerImg.color = Color.clear;
            worldRunnerImg.raycastTarget = false;

            worldStatusTxt = CreateCrispLabel(gRt, "正在进入奥奇大陆……", 24, new Color32(246, 251, 255, 255), TextAlignmentOptions.MidlineLeft, true);
            var stRt = worldStatusTxt.rectTransform;
            stRt.anchorMin = stRt.anchorMax = new Vector2(0.5f, 0f);
            stRt.pivot = new Vector2(0f, 0.5f);
            stRt.anchoredPosition = new Vector2(-406f, 84f);
            stRt.sizeDelta = new Vector2(620f, 38f);

            worldPctTxt = CreateCrispLabel(gRt, "0%", 26, new Color32(255, 232, 136, 255), TextAlignmentOptions.MidlineRight, true);
            var pctRt = worldPctTxt.rectTransform;
            pctRt.anchorMin = pctRt.anchorMax = new Vector2(0.5f, 0f);
            pctRt.pivot = new Vector2(1f, 0.5f);
            pctRt.anchoredPosition = new Vector2(406f, 84f);
            pctRt.sizeDelta = new Vector2(180f, 40f);

            worldTipTxt = CreateCrispLabel(gRt, WorldLoadingTips[0], 20, new Color32(204, 230, 255, 235), TextAlignmentOptions.Center, false);
            var tipRt = worldTipTxt.rectTransform;
            tipRt.anchorMin = tipRt.anchorMax = new Vector2(0.5f, 0f);
            tipRt.pivot = new Vector2(0.5f, 0.5f);
            tipRt.anchoredPosition = new Vector2(0f, 36f);
            tipRt.sizeDelta = new Vector2(1380f, 34f);
        }

        void BuildBattleLoadingGroup(RectTransform parent, Sprite bottomMistSp, Sprite shadowSp)
        {
            battleGroupGo = new GameObject("BattleLoadingGroup", typeof(RectTransform));
            battleGroupGo.transform.SetParent(parent, false);
            var gRt = battleGroupGo.GetComponent<RectTransform>();
            StretchFull(gRt);

            var stageClip = new GameObject("BattleStageClip", typeof(RectTransform), typeof(RectMask2D));
            stageClip.transform.SetParent(gRt, false);
            StretchFull(stageClip.GetComponent<RectTransform>());

            // Official 960x560 (12:7) Flash Stage container scaled via EnvelopeParent so every normalized coordinate
            // (spLAvatar, spRAvatar, mcVs, mcprogress) locks pixel-accurately onto the pedestal & arena art!
            var stageGo = new GameObject("OfficialFlashStage960x560", typeof(RectTransform), typeof(AspectRatioFitter));
            stageGo.transform.SetParent(stageClip.transform, false);
            battleStageRt = stageGo.GetComponent<RectTransform>();
            StretchFull(battleStageRt);
            var stageFitter = stageGo.GetComponent<AspectRatioFitter>();
            stageFitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            stageFitter.aspectRatio = FlashStageAspect;

            // Layer 1 (depth=1): Clean mcBackground full-stage backdrop
            var bgGo = new GameObject("Layer1_McBackground", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(battleStageRt, false);
            battleBgRt = bgGo.GetComponent<RectTransform>();
            StretchFull(battleBgRt);
            battleBgImg = bgGo.GetComponent<Image>();
            battleBgImg.color = new Color(0.05f, 0.12f, 0.28f, 1f);
            battleBgImg.raycastTarget = false;

            // Layer 2a: Soft grounded pedestal foot shadows
            var lShGo = new GameObject("Layer2_LeftFootShadow", typeof(RectTransform), typeof(Image));
            lShGo.transform.SetParent(battleStageRt, false);
            battleLeftShadowRt = lShGo.GetComponent<RectTransform>();
            battleLeftShadowRt.sizeDelta = new Vector2(280f, 52f);
            battleLeftShadowImg = lShGo.GetComponent<Image>();
            battleLeftShadowImg.sprite = shadowSp;
            battleLeftShadowImg.color = new Color(0f, 0f, 0f, 0.45f);
            battleLeftShadowImg.raycastTarget = false;

            var rShGo = new GameObject("Layer2_RightFootShadow", typeof(RectTransform), typeof(Image));
            rShGo.transform.SetParent(battleStageRt, false);
            battleRightShadowRt = rShGo.GetComponent<RectTransform>();
            battleRightShadowRt.sizeDelta = new Vector2(300f, 56f);
            battleRightShadowImg = rShGo.GetComponent<Image>();
            battleRightShadowImg.sprite = shadowSp;
            battleRightShadowImg.color = new Color(0f, 0f, 0f, 0.45f);
            battleRightShadowImg.raycastTarget = false;

            // Layer 2b (depth=9): Left spLAvatar (Boy/Girl Aoqi character — 440px fits crisp 708x900 natively)
            var lAvGo = new GameObject("Layer2_SpLAvatar_Aoqi", typeof(RectTransform), typeof(Image));
            lAvGo.transform.SetParent(battleStageRt, false);
            battleLeftAvatarRt = lAvGo.GetComponent<RectTransform>();
            battleLeftAvatarRt.sizeDelta = new Vector2(440f, 440f);
            battleLeftAvatarImg = lAvGo.GetComponent<Image>();
            battleLeftAvatarImg.preserveAspect = true;
            battleLeftAvatarImg.raycastTarget = false;

            // Layer 2c (depth=11): Right spRAvatar (Enemy/Boss unit — 380px keeps 288x352 portraits sharp!)
            var rAvGo = new GameObject("Layer2_SpRAvatar_Enemy", typeof(RectTransform), typeof(Image));
            rAvGo.transform.SetParent(battleStageRt, false);
            battleRightAvatarRt = rAvGo.GetComponent<RectTransform>();
            battleRightAvatarRt.sizeDelta = new Vector2(380f, 380f);
            battleRightAvatarRt.localScale = new Vector3(-1f, 1f, 1f);
            battleRightAvatarImg = rAvGo.GetComponent<Image>();
            battleRightAvatarImg.preserveAspect = true;
            battleRightAvatarImg.raycastTarget = false;

            // Layer 3a (depth=17): HD v3 Native-Resolution Per-Frame mcVs Sprite (ZERO compression blur!)
            var vsHdGo = new GameObject("Layer3_McVsForegroundHD", typeof(RectTransform), typeof(Image));
            vsHdGo.transform.SetParent(battleStageRt, false);
            battleVsFrameRt = vsHdGo.GetComponent<RectTransform>();
            StretchFull(battleVsFrameRt);
            battleVsFrameImg = vsHdGo.GetComponent<Image>();
            battleVsFrameImg.color = Color.white;
            battleVsFrameImg.raycastTarget = false;

            // Layer 3b (Legacy fallback): Atlas-based mcVs
            var vsGo = new GameObject("Layer3_McVsForegroundAtlas", typeof(RectTransform), typeof(RawImage));
            vsGo.transform.SetParent(battleStageRt, false);
            battleVsSeqRt = vsGo.GetComponent<RectTransform>();
            StretchFull(battleVsSeqRt);
            battleVsSeqImg = vsGo.GetComponent<RawImage>();
            battleVsSeqImg.color = Color.white;
            battleVsSeqImg.raycastTarget = false;
            vsGo.SetActive(false);

            // Subtle bottom readability mist (screen-anchored)
            var mistGo = new GameObject("BattleBottomMist", typeof(RectTransform), typeof(Image));
            mistGo.transform.SetParent(gRt, false);
            var mRt = mistGo.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0f, 0f);
            mRt.anchorMax = new Vector2(1f, 0f);
            mRt.pivot = new Vector2(0.5f, 0f);
            mRt.anchoredPosition = Vector2.zero;
            mRt.sizeDelta = new Vector2(0f, 210f);
            var mImg = mistGo.GetComponent<Image>();
            mImg.sprite = bottomMistSp;
            mImg.color = new Color(1f, 1f, 1f, 0.72f);
            mImg.raycastTarget = false;

            // Layer 4 (depth=76): Official style-specific mcprogress bar locked to official barRectNorm inside stage
            battleBarTrackRt = CreateRect("Layer4_McProgressBar", battleStageRt);
            battleBarTrackRt.anchorMin = new Vector2(0.25f, 0.16f);
            battleBarTrackRt.anchorMax = new Vector2(0.75f, 0.21f);
            battleBarTrackRt.offsetMin = Vector2.zero;
            battleBarTrackRt.offsetMax = Vector2.zero;

            var bfGo = new GameObject("BattleBarFrame", typeof(RectTransform), typeof(Image));
            bfGo.transform.SetParent(battleBarTrackRt, false);
            StretchFull(bfGo.GetComponent<RectTransform>());
            battleBarFrameImg = bfGo.GetComponent<Image>();
            battleBarFrameImg.color = new Color(0.08f, 0.18f, 0.38f, 0.85f);
            battleBarFrameImg.raycastTarget = false;

            var bflGo = new GameObject("BattleBarFill", typeof(RectTransform), typeof(Image));
            bflGo.transform.SetParent(battleBarTrackRt, false);
            StretchFull(bflGo.GetComponent<RectTransform>());
            battleBarFillImg = bflGo.GetComponent<Image>();
            battleBarFillImg.type = Image.Type.Filled;
            battleBarFillImg.fillMethod = Image.FillMethod.Horizontal;
            battleBarFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            battleBarFillImg.fillAmount = 0f;
            battleBarFillImg.color = new Color(0.95f, 0.72f, 0.24f, 1f);
            battleBarFillImg.raycastTarget = false;

            // Crisp real Chinese texts (replaces SWF placeholder text cleanly)
            battleTitleTxt = CreateCrispLabel(gRt, "正在加载战斗资源……", 25, new Color32(255, 246, 206, 255), TextAlignmentOptions.MidlineLeft, true);
            var btRt = battleTitleTxt.rectTransform;
            btRt.anchorMin = btRt.anchorMax = new Vector2(0.5f, 0f);
            btRt.pivot = new Vector2(0f, 0.5f);
            btRt.anchoredPosition = new Vector2(-460f, 134f);
            btRt.sizeDelta = new Vector2(740f, 40f);

            battlePctTxt = CreateCrispLabel(gRt, "0%", 26, new Color32(255, 236, 136, 255), TextAlignmentOptions.MidlineRight, true);
            var bpRt = battlePctTxt.rectTransform;
            bpRt.anchorMin = bpRt.anchorMax = new Vector2(0.5f, 0f);
            bpRt.pivot = new Vector2(1f, 0.5f);
            bpRt.anchoredPosition = new Vector2(460f, 134f);
            bpRt.sizeDelta = new Vector2(180f, 40f);

            battleTipTxt = CreateCrispLabel(gRt, BattleStrategyTips[0], 20, new Color32(226, 240, 255, 242), TextAlignmentOptions.Center, false);
            var tipRt = battleTipTxt.rectTransform;
            tipRt.anchorMin = tipRt.anchorMax = new Vector2(0.5f, 0f);
            tipRt.pivot = new Vector2(0.5f, 0.5f);
            tipRt.anchoredPosition = new Vector2(0f, 44f);
            tipRt.sizeDelta = new Vector2(1420f, 36f);

            battlePreviewHintTxt = CreateCrispLabel(gRt, "样式预览模式 · 点击任意处或按 ESC 返回设置", 19, new Color32(255, 236, 160, 235), TextAlignmentOptions.Center, true);
            var phRt = battlePreviewHintTxt.rectTransform;
            phRt.anchorMin = phRt.anchorMax = new Vector2(0.5f, 1f);
            phRt.pivot = new Vector2(0.5f, 1f);
            phRt.anchoredPosition = new Vector2(0f, -26f);
            phRt.sizeDelta = new Vector2(720f, 36f);
            battlePreviewHintTxt.gameObject.SetActive(false);
        }

        Sprite CreateBottomMistSprite()
        {
            const int h = 64;
            var tex = new Texture2D(2, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[2 * h];
            for (int y = 0; y < h; y++)
            {
                float t = (float)y / (h - 1);
                float a = Mathf.Pow(1f - t, 1.55f) * 0.80f;
                var c = new Color32(5, 13, 30, (byte)(a * 255f));
                cols[y * 2] = c;
                cols[y * 2 + 1] = c;
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            commonOwnedAssets.Add(tex);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, 2, h), new Vector2(0.5f, 0.5f), 100f);
            commonOwnedAssets.Add(sp);
            return sp;
        }

        Sprite CreateSoftFootShadowSprite()
        {
            const int w = 128;
            const int h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var cols = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = (y / (float)(h - 1)) * 2f - 1f;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x / (float)(w - 1)) * 2f - 1f;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - d), 1.8f);
                    cols[y * w + x] = new Color32(4, 10, 24, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(false, false);
            commonOwnedAssets.Add(tex);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
            commonOwnedAssets.Add(sp);
            return sp;
        }

        static TextMeshProUGUI CreateCrispLabel(RectTransform parent, string text, int size, Color color, TextAlignmentOptions align, bool bold)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var lbl = go.GetComponent<TextMeshProUGUI>();
            lbl.text = text;
            lbl.fontSize = size;
            lbl.color = color;
            lbl.alignment = align;
            lbl.enableWordWrapping = false;
            lbl.overflowMode = TextOverflowModes.Overflow;
            lbl.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(
                lbl,
                useBoldFace: bold,
                withOutline: true,
                outlineColor: new Color32(6, 16, 40, 235),
                outlineWidth: 0.09f,
                withShadow: true,
                sharpness: 0.46f);
            return lbl;
        }

        static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        static float SmoothStep(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
