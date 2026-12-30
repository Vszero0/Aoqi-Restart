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
    }

    /// <summary>
    /// Persistent full-screen async scene & battle preload overlay (DontDestroyOnLoad):
    ///   - World Mode (Title <-> World, Intra-World Map Switch, Battle -> World):
    ///       4K P001 Floating Aoqi Sky-City backdrop + Official LoadingSpriteWithoutCancle_Res progress bar
    ///       + 2x MSAA animated Pet XiaoNuo chasing the rolling red apple (18-frame loop gliding 0%->100%).
    ///   - Battle Mode (World -> Battle & In-Sandbox Preload) — Authentic Official Flash Pluggable Style Architecture:
    ///       * True single-pass relay: 0%->25% SceneManager.LoadSceneAsync("BattleSandbox") +
    ///         25%->100% REAL ExternalAssetProvider.PreloadBattle unit atlas decoding, completely replacing
    ///         the legacy black debug "正在预载精灵合图" panel!
    ///       * Default style "classic_default": 100% authentic official Flash BattleLoadingSprite_Res
    ///         (original 223.png blue Star-Arena + rotating 2x MSAA cyan star rune + slamming official metallic
    ///         V & S + Left Player Lead vs Right Enemy/Boss Lead portraits + official battle bar + strategy tips).
    ///       * One-click swappable style skins under ExternalData/packs/base/ui/loading/battle/<styleId>/manifest.json!
    /// All dynamically created Texture2D/Sprite assets are explicitly tracked and destroyed in OnDestroy().
    /// </summary>
    public sealed class SceneLoadingOverlay : MonoBehaviour
    {
        public const string DefaultBattleStyleId = "classic_default";
        const string BattleStylePrefKey = "Aoqi_BattleLoadingStyleId";
        const string WorldPackRelDir = "ui/loading/world_default";
        const string BattlePacksRelRoot = "ui/loading/battle";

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
        public sealed class BattleLoadingStyleManifest
        {
            public string styleId = DefaultBattleStyleId;
            public string displayName = "经典星门对决 VS (官方 Flash 默认)";
            public string kind = "flash_classic_vs"; // "flash_classic_vs" | "sequence_atlas" | "static_bg"
            public string bgImage = "bg_arena_official.jpg";
            public string starRune = "star_rune_official.png";
            public string letterV = "vs_letter_v.png";
            public string letterS = "vs_letter_s.png";
            public string bgAtlas = "";
            public int bgCols = 4;
            public int bgRows = 4;
            public int bgFrames = 16;
            public float bgFps = 20f;
            public string emblemAtlas = "vs_emblem_atlas.png";
            public int emblemCols = 4;
            public int emblemRows = 4;
            public int emblemFrames = 16;
            public float emblemFps = 22f;
            public string barFrame = "battle_bar_frame.png";
            public string barFill = "battle_bar_fill.png";
            public bool showAvatars = true;
            public bool showTips = true;
            public bool showProgressText = true;
        }

        static SceneLoadingOverlay instance;
        public static SceneLoadingOverlay Instance => instance;
        public static bool IsLoading => instance != null && instance.isTransitioning;
        public static bool IsAwaitingBattleRelay => instance != null && instance.isTransitioning && instance.awaitingBattleRelay;

        public static string ActiveBattleStyleId
        {
            get
            {
                string saved = PlayerPrefs.GetString(BattleStylePrefKey, DefaultBattleStyleId);
                return string.IsNullOrWhiteSpace(saved) ? DefaultBattleStyleId : saved.Trim();
            }
        }

        /// <summary>
        /// One-click swap hook for official Flash Battle Loading Styles (e.g. "classic_default", "style_11", ...).
        /// Persists across sessions and hot-reloads cleanly on the next battle transition.
        /// </summary>
        public static void SetBattleLoadingStyleId(string styleId)
        {
            string normalized = string.IsNullOrWhiteSpace(styleId) ? DefaultBattleStyleId : styleId.Trim();
            PlayerPrefs.SetString(BattleStylePrefKey, normalized);
            PlayerPrefs.Save();
            if (instance != null)
                instance.InvalidateBattleStyleCache();
        }

        /// <summary>
        /// Enumerates all installed battle loading style IDs under ExternalData/packs/base/ui/loading/battle/.
        /// </summary>
        public static string[] GetInstalledBattleStyleIds()
        {
            string root = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                BattlePacksRelRoot.Replace('/', Path.DirectorySeparatorChar));
            var list = new List<string>();
            if (Directory.Exists(root))
            {
                foreach (string dir in Directory.GetDirectories(root))
                {
                    if (File.Exists(Path.Combine(dir, "manifest.json")))
                        list.Add(Path.GetFileName(dir));
                }
            }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list.ToArray();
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

        // Battle Mode UI (pluggable official Flash style renderer)
        GameObject battleGroupGo;
        Image battleBgStaticImg;
        RectTransform battleBgStaticRt;
        RawImage battleBgSeqImg;
        Image battleStarRuneImg;
        RectTransform battleStarRuneRt;
        Image battleLeftAvatarImg;
        RectTransform battleLeftAvatarRt;
        Image battleRightAvatarImg;
        RectTransform battleRightAvatarRt;
        Image battleLetterVImg;
        RectTransform battleLetterVRt;
        Image battleLetterSImg;
        RectTransform battleLetterSRt;
        RawImage battleSparkSeqImg;
        RectTransform battleSparkRt;
        Image battleBarFrameImg;
        Image battleBarFillImg;
        TextMeshProUGUI battleTitleTxt;
        TextMeshProUGUI battlePctTxt;
        TextMeshProUGUI battleTipTxt;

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
        Texture2D battleBgAtlasTex;
        Texture2D battleSparkAtlasTex;

        bool isTransitioning;
        bool awaitingBattleRelay;
        bool battleRelayCompleted;
        bool battleRelayAborted;
        bool battleRelayStandalone;
        float battleRelayTargetProgress;
        BattleLoadingContext activeBattleCtx;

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
            battleBgAtlasTex = null;
            battleSparkAtlasTex = null;
            if (battleBgSeqImg != null) battleBgSeqImg.texture = null;
            if (battleSparkSeqImg != null) battleSparkSeqImg.texture = null;
            if (battleBgStaticImg != null) battleBgStaticImg.sprite = null;
            if (battleStarRuneImg != null) battleStarRuneImg.sprite = null;
            if (battleLetterVImg != null) battleLetterVImg.sprite = null;
            if (battleLetterSImg != null) battleLetterSImg.sprite = null;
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
                LoadBattleSceneWithRelay(targetSceneName, new BattleLoadingContext { Title = statusText });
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
            gameObject.SetActive(true);
            activeRoutine = StartCoroutine(LoadBattleRelayRoutine(battleSceneName, ctx, standalone: false));
        }

        /// <summary>
        /// Opens the official Flash Battle Loading screen for an in-scene unit atlas preload
        /// (e.g., pressing Play directly in BattleSandbox.unity or changing formation/rematching with new units).
        /// </summary>
        public void BeginStandaloneBattleLoad(BattleLoadingContext ctx)
        {
            if (!Application.isPlaying) return;
            if (isTransitioning)
            {
                UpdateBattleContextIfMissing(ctx);
                return;
            }
            gameObject.SetActive(true);
            activeRoutine = StartCoroutine(LoadBattleRelayRoutine(null, ctx, standalone: true));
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
            if (activeBattleCtx.LeftLeadUnitId <= 0 && ctx.LeftLeadUnitId > 0)
            {
                activeBattleCtx.LeftLeadUnitId = ctx.LeftLeadUnitId;
                changed = true;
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

            PrepareBattleVisual(ctx);
            gameObject.SetActive(true);
            rootGroup.blocksRaycasts = true;
            rootGroup.interactable = true;

            // 1. Snappy fade-in (0.14s) so Flash Star-Arena + L/R avatars + V/S slam start immediately
            float fadeInDur = standalone ? 0.10f : 0.15f;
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

            // 2. Phase A (0% -> 25%): Async load BattleSandbox scene (skipped in standalone in-scene preload)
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

            // 3. Phase B (25% -> 96%): Hold smoothly while BattleAppCoordinator runs REAL PreloadBattle!
            float waitElapsed = 0f;
            const float minBattleShowcase = 0.58f;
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

            // Let 1 final frame settle so all spawned battle actors have laid out cleanly behind the overlay
            yield return null;

            // 4. Phase C: Glide smoothly to 100% & fade out directly onto live battlefield!
            yield return FinishAndFadeOutRoutine(0.16f, 0.10f, 0.24f);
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

        void PrepareBattleVisual(BattleLoadingContext ctx)
        {
            if (opaqueBackplateImg != null)
                opaqueBackplateImg.color = new Color(0.02f, 0.05f, 0.13f, 1f);
            EnsureBattleStyleLoaded(ActiveBattleStyleId);
            worldGroupGo.SetActive(false);
            battleGroupGo.SetActive(true);

            ApplyBattleShowdownAvatars(ctx);

            battleTitleTxt.text = !string.IsNullOrWhiteSpace(ctx.Title) ? ctx.Title : "正在进入战斗……";
            battlePctTxt.text = "0%";
            tipIndex = UnityEngine.Random.Range(0, BattleStrategyTips.Length);
            battleTipTxt.text = (battleManifest == null || battleManifest.showTips) ? BattleStrategyTips[tipIndex] : string.Empty;
            if (battlePctTxt != null)
                battlePctTxt.gameObject.SetActive(battleManifest == null || battleManifest.showProgressText);

            ApplyBattleProgressVisual(0f);
            UpdateBattleClassicEntrance(0f);
        }

        void ApplyBattleShowdownAvatars(BattleLoadingContext ctx)
        {
            ReleaseAssetList(battleAvatarOwnedAssets);
            if (battleLeftAvatarImg == null || battleRightAvatarImg == null) return;

            bool show = battleManifest == null || battleManifest.showAvatars;
            Sprite leftSp = show && ctx.LeftLeadUnitId > 0 ? LoadUnitPortrait(ctx.LeftLeadUnitId, battleAvatarOwnedAssets) : null;
            Sprite rightSp = show && ctx.RightLeadUnitId > 0 ? LoadUnitPortrait(ctx.RightLeadUnitId, battleAvatarOwnedAssets) : null;

            battleLeftAvatarImg.sprite = leftSp;
            battleLeftAvatarImg.gameObject.SetActive(leftSp != null);
            battleRightAvatarImg.sprite = rightSp;
            battleRightAvatarImg.gameObject.SetActive(rightSp != null);
        }

        static Sprite LoadUnitPortrait(int unitId, List<UnityEngine.Object> owner)
        {
            string unitDir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "units", unitId.ToString());
            string p1 = Path.Combine(unitDir, "portrait.png");
            if (File.Exists(p1)) return LoadSpriteFromFile(p1, owner);
            string p2 = Path.Combine(unitDir, "avatar.png");
            if (File.Exists(p2)) return LoadSpriteFromFile(p2, owner);
            return null;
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
                if (battleManifest != null)
                {
                    if (battleBgSeqImg != null && battleBgSeqImg.gameObject.activeSelf && battleBgAtlasTex != null && battleManifest.bgFrames > 0)
                    {
                        int bgF = Mathf.FloorToInt(animElapsed * battleManifest.bgFps) % battleManifest.bgFrames;
                        battleBgSeqImg.uvRect = ComputeGridUvRect(bgF, battleManifest.bgCols, battleManifest.bgRows);
                    }
                    if (battleBgStaticRt != null && battleBgStaticImg.gameObject.activeSelf)
                    {
                        float sc = 1.0f + Mathf.Min(animElapsed * 0.012f, 0.035f);
                        battleBgStaticRt.localScale = new Vector3(sc, sc, 1f);
                    }
                    if (battleStarRuneRt != null && battleStarRuneImg.gameObject.activeSelf)
                    {
                        battleStarRuneRt.localRotation = Quaternion.Euler(0f, 0f, -animElapsed * 22f);
                        float sp = 1.0f + Mathf.Sin(animElapsed * 2.8f) * 0.035f;
                        battleStarRuneRt.localScale = new Vector3(sp, sp, 1f);
                    }
                    UpdateBattleClassicEntrance(animElapsed);
                }

                ApplyBattleProgressVisual(visualProgress);

                if (tipTimer >= 5.0f && (battleManifest == null || battleManifest.showTips))
                {
                    tipTimer = 0f;
                    tipIndex = (tipIndex + 1) % BattleStrategyTips.Length;
                    battleTipTxt.text = BattleStrategyTips[tipIndex];
                }
            }
        }

        void UpdateBattleClassicEntrance(float t)
        {
            // Authentic official Flash BattleLoadingSprite_Res entrance:
            // L/R portraits slide in from flanks (0..0.30s) + official metallic V & S slam together at center (0..0.24s) + spark burst!
            float avU = Mathf.Clamp01(t / 0.30f);
            float avEase = 1f - Mathf.Pow(1f - avU, 3f);
            float bob = Mathf.Sin(t * 2.6f) * 7f;

            if (battleLeftAvatarRt != null && battleLeftAvatarImg.gameObject.activeSelf)
            {
                float lx = Mathf.Lerp(-860f, -500f, avEase);
                battleLeftAvatarRt.anchoredPosition = new Vector2(lx, 26f + bob);
                battleLeftAvatarImg.color = new Color(1f, 1f, 1f, avEase);
            }
            if (battleRightAvatarRt != null && battleRightAvatarImg.gameObject.activeSelf)
            {
                float rx = Mathf.Lerp(860f, 500f, avEase);
                battleRightAvatarRt.anchoredPosition = new Vector2(rx, 26f - bob);
                battleRightAvatarImg.color = new Color(1f, 1f, 1f, avEase);
            }

            float vsU = Mathf.Clamp01(t / 0.24f);
            float vsEase = 1f - Mathf.Pow(1f - vsU, 3f);
            float punch = vsU >= 1f ? (1f + Mathf.Exp(-(t - 0.24f) * 9f) * 0.16f) : Mathf.Lerp(1.22f, 1f, vsEase);

            if (battleLetterVRt != null && battleLetterVImg.gameObject.activeSelf)
            {
                float vx = Mathf.Lerp(-440f, -124f, vsEase);
                battleLetterVRt.anchoredPosition = new Vector2(vx, 58f);
                battleLetterVRt.localScale = new Vector3(punch, punch, 1f);
            }
            if (battleLetterSRt != null && battleLetterSImg.gameObject.activeSelf)
            {
                float sx = Mathf.Lerp(440f, 128f, vsEase);
                battleLetterSRt.anchoredPosition = new Vector2(sx, 48f);
                battleLetterSRt.localScale = new Vector3(punch, punch, 1f);
            }

            if (battleSparkSeqImg != null && battleSparkSeqImg.gameObject.activeSelf && battleSparkAtlasTex != null && battleManifest != null && battleManifest.emblemFrames > 0)
            {
                float sparkTime = Mathf.Max(0f, t - 0.18f);
                int f = Mathf.FloorToInt(sparkTime * battleManifest.emblemFps) % battleManifest.emblemFrames;
                battleSparkSeqImg.uvRect = ComputeGridUvRect(f, battleManifest.emblemCols, battleManifest.emblemRows);
                float sa = t < 0.18f ? 0f : Mathf.Clamp01((t - 0.18f) / 0.08f) * 0.55f;
                battleSparkSeqImg.color = new Color(1f, 1f, 1f, sa);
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

            bool isSeqBg = string.Equals(battleManifest.kind, "sequence_atlas", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(battleManifest.bgAtlas);
            bool isClassicVs = string.Equals(battleManifest.kind, "flash_classic_vs", StringComparison.OrdinalIgnoreCase);

            battleBgSeqImg.gameObject.SetActive(isSeqBg);
            battleBgStaticImg.gameObject.SetActive(!isSeqBg);
            battleStarRuneImg.gameObject.SetActive(isClassicVs && !string.IsNullOrEmpty(battleManifest.starRune));
            battleLetterVImg.gameObject.SetActive(isClassicVs && !string.IsNullOrEmpty(battleManifest.letterV));
            battleLetterSImg.gameObject.SetActive(isClassicVs && !string.IsNullOrEmpty(battleManifest.letterS));
            battleSparkSeqImg.gameObject.SetActive(isClassicVs && !string.IsNullOrEmpty(battleManifest.emblemAtlas));

            if (isSeqBg)
            {
                battleBgAtlasTex = LoadTextureFromFile(Path.Combine(dir, battleManifest.bgAtlas), battleOwnedAssets);
                if (battleBgAtlasTex != null)
                {
                    battleBgSeqImg.texture = battleBgAtlasTex;
                    battleBgSeqImg.color = Color.white;
                    battleBgSeqImg.uvRect = ComputeGridUvRect(0, battleManifest.bgCols, battleManifest.bgRows);
                }
            }
            else
            {
                Sprite stSp = LoadSpriteFromFile(Path.Combine(dir, battleManifest.bgImage), battleOwnedAssets);
                if (stSp != null)
                {
                    battleBgStaticImg.sprite = stSp;
                    battleBgStaticImg.color = Color.white;
                    var fitter = battleBgStaticImg.GetComponent<AspectRatioFitter>();
                    if (fitter != null)
                        fitter.aspectRatio = (float)stSp.texture.width / Mathf.Max(1, stSp.texture.height);
                }
            }

            if (isClassicVs)
            {
                Sprite starSp = LoadSpriteFromFile(Path.Combine(dir, battleManifest.starRune), battleOwnedAssets);
                if (starSp != null) { battleStarRuneImg.sprite = starSp; battleStarRuneImg.color = new Color(1f, 1f, 1f, 0.86f); }

                Sprite vSp = LoadSpriteFromFile(Path.Combine(dir, battleManifest.letterV), battleOwnedAssets);
                if (vSp != null) { battleLetterVImg.sprite = vSp; battleLetterVImg.color = Color.white; }

                Sprite sSp = LoadSpriteFromFile(Path.Combine(dir, battleManifest.letterS), battleOwnedAssets);
                if (sSp != null) { battleLetterSImg.sprite = sSp; battleLetterSImg.color = Color.white; }

                battleSparkAtlasTex = LoadTextureFromFile(Path.Combine(dir, battleManifest.emblemAtlas), battleOwnedAssets);
                if (battleSparkAtlasTex != null)
                {
                    battleSparkSeqImg.texture = battleSparkAtlasTex;
                    battleSparkSeqImg.uvRect = ComputeGridUvRect(0, battleManifest.emblemCols, battleManifest.emblemRows);
                }
            }

            Sprite bf = LoadSpriteFromFile(Path.Combine(dir, battleManifest.barFrame), battleOwnedAssets);
            Sprite bfl = LoadSpriteFromFile(Path.Combine(dir, battleManifest.barFill), battleOwnedAssets);
            if (bf != null) { battleBarFrameImg.sprite = bf; battleBarFrameImg.color = Color.white; }
            if (bfl != null) { battleBarFillImg.sprite = bfl; battleBarFillImg.color = Color.white; }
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
            BuildWorldLoadingGroup(rootRt, mistSp);
            BuildBattleLoadingGroup(rootRt, mistSp);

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

        void BuildBattleLoadingGroup(RectTransform parent, Sprite bottomMistSp)
        {
            battleGroupGo = new GameObject("BattleLoadingGroup", typeof(RectTransform));
            battleGroupGo.transform.SetParent(parent, false);
            var gRt = battleGroupGo.GetComponent<RectTransform>();
            StretchFull(gRt);

            var bgClip = new GameObject("BattleBgClip", typeof(RectTransform), typeof(RectMask2D));
            bgClip.transform.SetParent(gRt, false);
            StretchFull(bgClip.GetComponent<RectTransform>());

            // Authentic Official Flash Arena Backdrop (223.png / style_11.jpg / etc.)
            var bgStatGo = new GameObject("BattleBgStatic", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
            bgStatGo.transform.SetParent(bgClip.transform, false);
            battleBgStaticRt = bgStatGo.GetComponent<RectTransform>();
            StretchFull(battleBgStaticRt);
            battleBgStaticImg = bgStatGo.GetComponent<Image>();
            battleBgStaticImg.color = new Color(0.05f, 0.12f, 0.28f, 1f);
            battleBgStaticImg.raycastTarget = false;
            var sFit = bgStatGo.GetComponent<AspectRatioFitter>();
            sFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            sFit.aspectRatio = 16f / 9f;

            // Optional full-screen animated sequence background for future sequence_atlas paid styles
            var bgSeqGo = new GameObject("BattleBgSequence", typeof(RectTransform), typeof(RawImage));
            bgSeqGo.transform.SetParent(bgClip.transform, false);
            StretchFull(bgSeqGo.GetComponent<RectTransform>());
            battleBgSeqImg = bgSeqGo.GetComponent<RawImage>();
            battleBgSeqImg.raycastTarget = false;
            bgSeqGo.SetActive(false);

            // Rotating 2x MSAA Official Cyan Star Rune (Sprite#246)
            var starGo = new GameObject("BattleStarRune", typeof(RectTransform), typeof(Image));
            starGo.transform.SetParent(gRt, false);
            battleStarRuneRt = starGo.GetComponent<RectTransform>();
            battleStarRuneRt.anchorMin = battleStarRuneRt.anchorMax = new Vector2(0.5f, 0.5f);
            battleStarRuneRt.anchoredPosition = new Vector2(0f, 52f);
            battleStarRuneRt.sizeDelta = new Vector2(540f, 540f);
            battleStarRuneImg = starGo.GetComponent<Image>();
            battleStarRuneImg.preserveAspect = true;
            battleStarRuneImg.raycastTarget = false;

            // Left (Player Lead Unit) vs Right (Enemy/Boss Lead Unit) Confrontation Showdown
            var lAvGo = new GameObject("BattleLeftLeadAvatar", typeof(RectTransform), typeof(Image));
            lAvGo.transform.SetParent(gRt, false);
            battleLeftAvatarRt = lAvGo.GetComponent<RectTransform>();
            battleLeftAvatarRt.anchorMin = battleLeftAvatarRt.anchorMax = new Vector2(0.5f, 0.5f);
            battleLeftAvatarRt.anchoredPosition = new Vector2(-500f, 26f);
            battleLeftAvatarRt.sizeDelta = new Vector2(500f, 500f);
            battleLeftAvatarImg = lAvGo.GetComponent<Image>();
            battleLeftAvatarImg.preserveAspect = true;
            battleLeftAvatarImg.raycastTarget = false;
            lAvGo.SetActive(false);

            var rAvGo = new GameObject("BattleRightLeadAvatar", typeof(RectTransform), typeof(Image));
            rAvGo.transform.SetParent(gRt, false);
            battleRightAvatarRt = rAvGo.GetComponent<RectTransform>();
            battleRightAvatarRt.anchorMin = battleRightAvatarRt.anchorMax = new Vector2(0.5f, 0.5f);
            battleRightAvatarRt.anchoredPosition = new Vector2(500f, 26f);
            battleRightAvatarRt.sizeDelta = new Vector2(500f, 500f);
            battleRightAvatarRt.localScale = new Vector3(-1f, 1f, 1f); // face left toward player!
            battleRightAvatarImg = rAvGo.GetComponent<Image>();
            battleRightAvatarImg.preserveAspect = true;
            battleRightAvatarImg.raycastTarget = false;
            rAvGo.SetActive(false);

            // Spark Burst behind slamming V & S
            var spGo = new GameObject("BattleVsSparks", typeof(RectTransform), typeof(RawImage));
            spGo.transform.SetParent(gRt, false);
            battleSparkRt = spGo.GetComponent<RectTransform>();
            battleSparkRt.anchorMin = battleSparkRt.anchorMax = new Vector2(0.5f, 0.5f);
            battleSparkRt.anchoredPosition = new Vector2(0f, 52f);
            battleSparkRt.sizeDelta = new Vector2(680f, 440f);
            battleSparkSeqImg = spGo.GetComponent<RawImage>();
            battleSparkSeqImg.color = Color.clear;
            battleSparkSeqImg.raycastTarget = false;

            // Authentic Official Metallic 'V' & 'S' from loader_ext.swf
            var vGo = new GameObject("OfficialLetterV", typeof(RectTransform), typeof(Image));
            vGo.transform.SetParent(gRt, false);
            battleLetterVRt = vGo.GetComponent<RectTransform>();
            battleLetterVRt.anchorMin = battleLetterVRt.anchorMax = new Vector2(0.5f, 0.5f);
            battleLetterVRt.anchoredPosition = new Vector2(-128f, 52f);
            battleLetterVRt.sizeDelta = new Vector2(340f, 206f);
            battleLetterVImg = vGo.GetComponent<Image>();
            battleLetterVImg.preserveAspect = true;
            battleLetterVImg.raycastTarget = false;

            var sGo = new GameObject("OfficialLetterS", typeof(RectTransform), typeof(Image));
            sGo.transform.SetParent(gRt, false);
            battleLetterSRt = sGo.GetComponent<RectTransform>();
            battleLetterSRt.anchorMin = battleLetterSRt.anchorMax = new Vector2(0.5f, 0.5f);
            battleLetterSRt.anchoredPosition = new Vector2(124f, 52f);
            battleLetterSRt.sizeDelta = new Vector2(310f, 146f);
            battleLetterSImg = sGo.GetComponent<Image>();
            battleLetterSImg.preserveAspect = true;
            battleLetterSImg.raycastTarget = false;

            // Subtle bottom mist for crisp bar & strategy tip readability
            var mistGo = new GameObject("BattleBottomMist", typeof(RectTransform), typeof(Image));
            mistGo.transform.SetParent(gRt, false);
            var mRt = mistGo.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0f, 0f);
            mRt.anchorMax = new Vector2(1f, 0f);
            mRt.pivot = new Vector2(0.5f, 0f);
            mRt.anchoredPosition = Vector2.zero;
            mRt.sizeDelta = new Vector2(0f, 250f);
            var mImg = mistGo.GetComponent<Image>();
            mImg.sprite = bottomMistSp;
            mImg.raycastTarget = false;

            battleTitleTxt = CreateCrispLabel(gRt, "正在进入战斗……", 28, new Color32(255, 246, 206, 255), TextAlignmentOptions.Center, true);
            var btRt = battleTitleTxt.rectTransform;
            btRt.anchorMin = btRt.anchorMax = new Vector2(0.5f, 0f);
            btRt.pivot = new Vector2(0.5f, 0.5f);
            btRt.anchoredPosition = new Vector2(0f, 166f);
            btRt.sizeDelta = new Vector2(960f, 44f);

            var barRt = CreateRect("BattleBarContainer", gRt);
            barRt.anchorMin = barRt.anchorMax = new Vector2(0.5f, 0f);
            barRt.pivot = new Vector2(0.5f, 0.5f);
            barRt.anchoredPosition = new Vector2(0f, 118f);
            barRt.sizeDelta = new Vector2(980f, 34f);

            var bfGo = new GameObject("BattleBarFrame", typeof(RectTransform), typeof(Image));
            bfGo.transform.SetParent(barRt, false);
            StretchFull(bfGo.GetComponent<RectTransform>());
            battleBarFrameImg = bfGo.GetComponent<Image>();
            battleBarFrameImg.color = new Color(0.08f, 0.18f, 0.38f, 0.85f);
            battleBarFrameImg.raycastTarget = false;

            var bflGo = new GameObject("BattleBarFill", typeof(RectTransform), typeof(Image));
            bflGo.transform.SetParent(barRt, false);
            StretchFull(bflGo.GetComponent<RectTransform>());
            battleBarFillImg = bflGo.GetComponent<Image>();
            battleBarFillImg.type = Image.Type.Filled;
            battleBarFillImg.fillMethod = Image.FillMethod.Horizontal;
            battleBarFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            battleBarFillImg.fillAmount = 0f;
            battleBarFillImg.color = new Color(0.95f, 0.72f, 0.24f, 1f);
            battleBarFillImg.raycastTarget = false;

            battlePctTxt = CreateCrispLabel(gRt, "0%", 24, new Color32(255, 236, 152, 255), TextAlignmentOptions.Center, true);
            var bpRt = battlePctTxt.rectTransform;
            bpRt.anchorMin = bpRt.anchorMax = new Vector2(0.5f, 0f);
            bpRt.pivot = new Vector2(0.5f, 0.5f);
            bpRt.anchoredPosition = new Vector2(0f, 78f);
            bpRt.sizeDelta = new Vector2(200f, 36f);

            battleTipTxt = CreateCrispLabel(gRt, BattleStrategyTips[0], 21, new Color32(226, 240, 255, 242), TextAlignmentOptions.Center, false);
            var tipRt = battleTipTxt.rectTransform;
            tipRt.anchorMin = tipRt.anchorMax = new Vector2(0.5f, 0f);
            tipRt.pivot = new Vector2(0.5f, 0.5f);
            tipRt.anchoredPosition = new Vector2(0f, 34f);
            tipRt.sizeDelta = new Vector2(1420f, 36f);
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
