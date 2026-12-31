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
using UnityEngine.Video;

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

    /// <summary>
    /// Persistent full-screen async scene & battle preload overlay (DontDestroyOnLoad):
    ///   - World Mode (Title <-> World, Intra-World Map Switch, Battle -> World):
    ///       4K P001 Floating Aoqi Sky-City backdrop + Official LoadingSpriteWithoutCancle_Res progress bar
    ///       + 2x MSAA animated runner (default: Pet XiaoNuo chasing rolling red apple 0%->100%).
    ///   - Battle Mode (World -> Battle, In-Sandbox Preload, and Pre-Battle Prep Live Preview):
    ///       Powered by the unified 5-slot PreBattleLoadoutService:
    ///         1. Dynamic Battle Loading Poster (ALL 15 official styles as native hardware-decoded 25fps H.264 MP4!
    ///            All nested Flash animations alive & smooth, crisp fallback frame eliminates black flash.)
    ///         2. Pre-Battle CardFace slot (currently active: current Boy/Girl Aoqi sprite at official spLAvatar (170,395);
    ///            right pedestal spRAvatar (790,395) displays enemy/boss lead unit; extensible to custom official cardfaces.)
    ///         3. Unified decoupled Progress Bar & Runner slot (reuses the polished world loading progress bar +
    ///            active ProgressRunnerId — currently 2x MSAA XiaoNuo chasing apple — gliding cleanly 0%->100%!)
    ///       * True single-pass relay: 0%->25% SceneManager.LoadSceneAsync + 25%->100% REAL ExternalAssetProvider.PreloadBattle.
    /// All dynamically created RenderTexture / Texture2D / Sprite assets are explicitly released in OnDestroy().
    /// </summary>
    public sealed class SceneLoadingOverlay : MonoBehaviour
    {
        public const string DefaultBattleStyleId = PreBattleLoadoutService.DefaultPosterId;
        const string WorldPackRelDir = "ui/loading/world_default";
        const float FlashStageAspect = 960f / 560f;

        static readonly string[] WorldLoadingTips =
        {
            "小提示：在【战术】面板里合理安排肉盾与输出站位，可以轻松逆转战局哦！",
            "小提示：精灵体力耗尽时，去【精灵医院】即可免费为背包里的全部精灵恢复满体力～",
            "小提示：点击右上角大地图可快速穿梭奥奇城各大主城与野外栖息地！",
            "小提示：不同属性间存在克制关系，针对对手属性调整出战精灵会事半功倍哦～",
            "小提示：悬停右下角【战术】按钮打开【战前准备】，可以自由切换 15 套动态海报与 27 套战斗场地！"
        };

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
            "战斗小贴士：悬停底栏【战术】进入【战前准备】，可随心更换动态战前海报与战斗场地背景！"
        };

        [Serializable]
        sealed class WorldLoadingManifest
        {
            public string styleId = "world_default";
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

        static SceneLoadingOverlay instance;
        public static SceneLoadingOverlay Instance => instance;
        public static bool IsLoading => instance != null && instance.isTransitioning;
        public static bool IsAwaitingBattleRelay => instance != null && instance.isTransitioning && instance.awaitingBattleRelay;

        // Backward-compatible forwarding helpers
        public static string ActiveBattleStyleId => PreBattleLoadoutService.Current.LoadingPosterId;
        public static void SetBattleLoadingStyleId(string styleId) => PreBattleLoadoutService.SetLoadingPoster(styleId);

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

        // Battle Mode UI (Hardware-Decoded Dynamic Poster + L/R CardFace/Aoqi + Decoupled Shared Progress Bar & Runner)
        GameObject battleGroupGo;
        RectTransform battleStageRt;
        Image battlePosterFallbackImg;
        RawImage battlePosterVideoImg;
        VideoPlayer battleVideoPlayer;
        RenderTexture battleVideoRt;
        int battleVideoRtW, battleVideoRtH;

        Image battleLeftShadowImg;
        RectTransform battleLeftShadowRt;
        Image battleRightShadowImg;
        RectTransform battleRightShadowRt;
        Image battleLeftAvatarImg;
        RectTransform battleLeftAvatarRt;
        Image battleRightAvatarImg;
        RectTransform battleRightAvatarRt;

        // Decoupled unified progress bar + runner (reuses polished world loading bar & XiaoNuo runner!)
        RectTransform battleBarTrackRt;
        Image battleBarFrameImg;
        Image battleBarFillImg;
        RawImage battleRunnerImg;
        RectTransform battleRunnerRt;
        TextMeshProUGUI battleTitleTxt;
        TextMeshProUGUI battlePctTxt;
        TextMeshProUGUI battleTipTxt;
        TextMeshProUGUI battlePreviewHintTxt;

        // Owned asset tracking (strictly destroyed on reload / OnDestroy)
        readonly List<UnityEngine.Object> worldOwnedAssets = new List<UnityEngine.Object>();
        readonly List<UnityEngine.Object> battlePosterOwnedAssets = new List<UnityEngine.Object>();
        readonly List<UnityEngine.Object> battleAvatarOwnedAssets = new List<UnityEngine.Object>();
        readonly List<UnityEngine.Object> runnerOwnedAssets = new List<UnityEngine.Object>();
        readonly List<UnityEngine.Object> commonOwnedAssets = new List<UnityEngine.Object>();

        bool worldPackLoaded;
        WorldLoadingManifest worldManifest;
        Sprite sharedBarFrameSp;
        Sprite sharedBarFillSp;

        string loadedRunnerId;
        PreBattleRunnerManifest activeRunner;
        Texture2D activeRunnerTex;

        string loadedPosterId;
        PreBattlePosterManifest activePoster;
        bool battleVideoShowing;
        float battleVideoElapsed;
        bool battleVideoCycleCompleted;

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
            StopAndClearBattleVideo();
            if (battleVideoRt != null)
            {
                battleVideoRt.Release();
                Destroy(battleVideoRt);
                battleVideoRt = null;
            }
            ReleaseAssetList(worldOwnedAssets);
            ReleaseAssetList(battlePosterOwnedAssets);
            ReleaseAssetList(battleAvatarOwnedAssets);
            ReleaseAssetList(runnerOwnedAssets);
            ReleaseAssetList(commonOwnedAssets);
            if (instance == this) instance = null;
        }

        static void ReleaseAssetList(List<UnityEngine.Object> list)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null) Destroy(list[i]);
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
        /// Live 3.8s full-screen dynamic preview invoked from the official "战前准备" panel!
        /// Plays the hardware-decoded 25fps MP4 poster + player's Boy/Girl Aoqi + XiaoNuo progress bar.
        /// Click anywhere or press ESC / Space to exit preview immediately.
        /// </summary>
        public void PreviewPreBattleLoadout(string posterIdOverride = null, int previewEnemyUnitId = 1001)
        {
            if (!Application.isPlaying || isTransitioning) return;
            gameObject.SetActive(true);
            activeRoutine = StartCoroutine(PreviewPreBattleRoutine(posterIdOverride, previewEnemyUnitId));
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
            StopAndClearBattleVideo();
            awaitingBattleRelay = false;
            battleRelayCompleted = false;
            isTransitioning = false;
            rootGroup.alpha = 0f;
            rootGroup.blocksRaycasts = false;
            rootGroup.interactable = false;
            gameObject.SetActive(false);
        }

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

            yield return FinishAndFadeOutRoutine(0.16f, 0.06f, 0.18f);
        }

        // === Internal Async Coroutines ===

        IEnumerator PreviewPreBattleRoutine(string posterIdOverride, int previewEnemyUnitId)
        {
            isTransitioning = true;
            awaitingBattleRelay = false;
            battleRelayCompleted = false;
            battleRelayAborted = false;
            activeKind = LoadingTransitionKind.Battle;
            animElapsed = 0f;
            visualProgress = 0f;
            tipTimer = 0f;

            var loadout = PreBattleLoadoutService.Current;
            string posterId = string.IsNullOrWhiteSpace(posterIdOverride) ? loadout.LoadingPosterId : posterIdOverride.Trim();
            var posterInfo = PreBattleLoadoutService.ResolvePoster(posterId);
            var ctx = new BattleLoadingContext
            {
                Title = $"战前准备预览 · {posterInfo.name}",
                LeftLeadUnitId = 1,
                RightLeadUnitId = previewEnemyUnitId > 0 ? previewEnemyUnitId : 1001,
                PlayerGenderOverride = GameFlowManager.Instance?.ActiveSave?.Gender ?? 0
            };
            activeBattleCtx = ctx;

            PrepareBattleVisual(ctx, posterId, showPreviewHint: true);
            gameObject.SetActive(true);
            rootGroup.blocksRaycasts = true;
            rootGroup.interactable = true;

            const float fadeInDur = 0.16f;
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

            const float previewDur = 3.80f;
            float elapsed = 0f;
            while (elapsed < previewDur)
            {
                if (elapsed > 0.30f && (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Space)))
                    break;
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                elapsed += dt;
                visualProgress = Mathf.Clamp01(elapsed / (previewDur * 0.86f));
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            yield return FinishAndFadeOutRoutine(0.10f, 0.10f, 0.22f);
            activeRoutine = null;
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

            PrepareBattleVisual(ctx, PreBattleLoadoutService.Current.LoadingPosterId, showPreviewHint: false);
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

            // Phase B (25% -> 96%): Hold cleanly until BOTH real PreloadBattle finishes AND the
            // 25fps dynamic MP4 poster completes 1 full cycle (zero premature cutoff!).
            float posterDur = (activePoster != null && activePoster.frames > 0 && activePoster.fps > 0)
                ? Mathf.Clamp((float)activePoster.frames / activePoster.fps, 1.95f, 3.65f)
                : 2.10f;
            float maxFallbackShowcase = posterDur + 0.55f;
            const float maxSafetyTimeout = 18.0f;
            float waitElapsed = 0f;

            while (!battleRelayAborted && waitElapsed < maxSafetyTimeout)
            {
                bool posterReadyToExit = battleVideoShowing
                    ? (battleVideoCycleCompleted || battleVideoElapsed >= posterDur)
                    : (animElapsed >= maxFallbackShowcase);
                if (battleRelayCompleted && posterReadyToExit)
                    break;

                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                waitElapsed += dt;

                float timeRatio = battleVideoShowing
                    ? Mathf.Clamp01(battleVideoElapsed / Mathf.Max(0.1f, posterDur))
                    : Mathf.Clamp01(animElapsed / Mathf.Max(0.1f, maxFallbackShowcase));
                float baseP = standalone ? 0f : 0.25f;
                float assetCap = battleRelayCompleted ? 0.96f : Mathf.Max(battleRelayTargetProgress, baseP);
                float pacedTarget = battleRelayCompleted
                    ? Mathf.Lerp(baseP, 0.96f, timeRatio)
                    : Mathf.Min(assetCap, Mathf.Lerp(baseP, 0.92f, timeRatio));
                visualProgress = Mathf.MoveTowards(visualProgress, Mathf.Max(visualProgress, pacedTarget), dt * 1.45f);
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            if (battleRelayAborted) yield break;

            // Freeze on the poster's final climax frame during the brief fade-out so it never snaps back to frame 0 mid-fade!
            if (battleVideoPlayer != null && battleVideoPlayer.isPlaying)
                battleVideoPlayer.Pause();

            yield return null;
            yield return FinishAndFadeOutRoutine(0.14f, 0.08f, 0.22f);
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
            StopAndClearBattleVideo();
            gameObject.SetActive(false);
            isTransitioning = false;
        }

        // === Visual Preparation & Hardware Video Management ===

        void PrepareWorldVisual(string statusText)
        {
            StopAndClearBattleVideo();
            EnsureWorldPackAndSharedBarLoaded();
            EnsureActiveRunnerLoaded();

            worldGroupGo.SetActive(true);
            battleGroupGo.SetActive(false);

            if (worldTipTxt != null)
            {
                tipIndex = UnityEngine.Random.Range(0, WorldLoadingTips.Length);
                worldTipTxt.text = WorldLoadingTips[tipIndex];
            }
            worldStatusTxt.text = string.IsNullOrWhiteSpace(statusText) ? "正在进入奥奇大陆……" : statusText;
            worldPctTxt.text = "0%";
            if (worldBgRt != null) worldBgRt.localScale = Vector3.one;
            ApplySharedRunnerTo(worldRunnerImg, worldRunnerRt);
            ApplyProgressAndRunner(worldBarFillImg, worldPctTxt, worldRunnerRt, worldBarTrackRt, 0f, 62f);
        }

        void PrepareBattleVisual(BattleLoadingContext ctx, string requestedPosterId, bool showPreviewHint)
        {
            EnsureWorldPackAndSharedBarLoaded();
            EnsureActiveRunnerLoaded();
            EnsureBattlePosterLoaded(requestedPosterId);

            worldGroupGo.SetActive(false);
            battleGroupGo.SetActive(true);

            ApplyBattleAvatarAnchorsFromPoster();
            ApplyBattleShowdownAvatars(ctx);
            StartBattlePosterVideo();

            // Bind unified polished world bar + active runner (currently XiaoNuo chasing apple!)
            if (sharedBarFrameSp != null && battleBarFrameImg != null)
            {
                battleBarFrameImg.sprite = sharedBarFrameSp;
                battleBarFrameImg.color = Color.white;
            }
            if (sharedBarFillSp != null && battleBarFillImg != null)
            {
                battleBarFillImg.sprite = sharedBarFillSp;
                battleBarFillImg.color = Color.white;
            }
            ApplySharedRunnerTo(battleRunnerImg, battleRunnerRt);

            battleTitleTxt.text = !string.IsNullOrWhiteSpace(ctx.Title) ? ctx.Title : "正在进入战斗……";
            battlePctTxt.text = "0%";
            tipIndex = UnityEngine.Random.Range(0, BattleStrategyTips.Length);
            battleTipTxt.text = BattleStrategyTips[tipIndex];
            if (battlePreviewHintTxt != null)
                battlePreviewHintTxt.gameObject.SetActive(showPreviewHint);

            ApplyProgressAndRunner(battleBarFillImg, battlePctTxt, battleRunnerRt, battleBarTrackRt, 0f, 58f);
            UpdateBattleAvatarsEntrance(0f);
        }

        void StartBattlePosterVideo()
        {
            StopAndClearBattleVideo();
            battleVideoShowing = false;
            battleVideoElapsed = 0f;
            battleVideoCycleCompleted = false;
            if (battlePosterVideoImg != null) battlePosterVideoImg.color = Color.clear;

            if (activePoster == null || battleVideoPlayer == null) return;
            string videoPath = activePoster.VideoFullPath;
            if (string.IsNullOrEmpty(videoPath) || !File.Exists(videoPath)) return;

            int vw = Mathf.Clamp(activePoster.width > 0 ? activePoster.width : 1440, 640, 1920);
            int vh = Mathf.Clamp(activePoster.height > 0 ? activePoster.height : 840, 360, 1120);
            if (battleVideoRt == null || battleVideoRtW != vw || battleVideoRtH != vh)
            {
                if (battleVideoRt != null)
                {
                    battleVideoRt.Release();
                    Destroy(battleVideoRt);
                }
                battleVideoRt = new RenderTexture(vw, vh, 0, RenderTextureFormat.ARGB32);
                battleVideoRt.filterMode = FilterMode.Bilinear;
                battleVideoRt.Create();
                battleVideoRtW = vw;
                battleVideoRtH = vh;
            }

            ClearRenderTexture(battleVideoRt);
            battleVideoPlayer.targetTexture = battleVideoRt;
            if (battlePosterVideoImg != null) battlePosterVideoImg.texture = battleVideoRt;
            battleVideoPlayer.url = new Uri(videoPath).AbsoluteUri;
            battleVideoPlayer.isLooping = true;
            battleVideoPlayer.Play();
        }

        void StopAndClearBattleVideo()
        {
            battleVideoShowing = false;
            battleVideoElapsed = 0f;
            battleVideoCycleCompleted = false;
            if (battleVideoPlayer != null)
            {
                battleVideoPlayer.Stop();
                battleVideoPlayer.targetTexture = null;
            }
            if (battleVideoRt != null) ClearRenderTexture(battleVideoRt);
            if (battlePosterVideoImg != null) battlePosterVideoImg.color = Color.clear;
        }

        static void ClearRenderTexture(RenderTexture rt)
        {
            if (rt == null) return;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(true, true, Color.clear);
            RenderTexture.active = prev;
        }

        void ApplyBattleAvatarAnchorsFromPoster()
        {
            float lx = (activePoster?.leftAvatarNorm != null && activePoster.leftAvatarNorm.Length >= 2)
                ? activePoster.leftAvatarNorm[0] : (170f / 960f);
            float ly = (activePoster?.leftAvatarNorm != null && activePoster.leftAvatarNorm.Length >= 2)
                ? activePoster.leftAvatarNorm[1] : (395f / 560f);
            float rx = (activePoster?.rightAvatarNorm != null && activePoster.rightAvatarNorm.Length >= 2)
                ? activePoster.rightAvatarNorm[0] : (790f / 960f);
            float ry = (activePoster?.rightAvatarNorm != null && activePoster.rightAvatarNorm.Length >= 2)
                ? activePoster.rightAvatarNorm[1] : (395f / 560f);

            if (battleLeftAvatarRt != null)
            {
                battleLeftAvatarRt.anchorMin = battleLeftAvatarRt.anchorMax = new Vector2(lx, 1f - ly);
                battleLeftAvatarRt.pivot = new Vector2(0.5f, 0.06f);
                leftAvatarBasePos = new Vector2(0f, -14f);
                battleLeftAvatarRt.anchoredPosition = leftAvatarBasePos;
            }
            if (battleLeftShadowRt != null)
            {
                battleLeftShadowRt.anchorMin = battleLeftShadowRt.anchorMax = new Vector2(lx, 1f - ly);
                battleLeftShadowRt.pivot = new Vector2(0.5f, 0.5f);
                battleLeftShadowRt.anchoredPosition = new Vector2(0f, -14f);
            }
            if (battleRightAvatarRt != null)
            {
                battleRightAvatarRt.anchorMin = battleRightAvatarRt.anchorMax = new Vector2(rx, 1f - ry);
                battleRightAvatarRt.pivot = new Vector2(0.5f, 0.06f);
                rightAvatarBasePos = new Vector2(0f, -14f);
                battleRightAvatarRt.anchoredPosition = rightAvatarBasePos;
            }
            if (battleRightShadowRt != null)
            {
                battleRightShadowRt.anchorMin = battleRightShadowRt.anchorMax = new Vector2(rx, 1f - ry);
                battleRightShadowRt.pivot = new Vector2(0.5f, 0.5f);
                battleRightShadowRt.anchoredPosition = new Vector2(0f, -14f);
            }
        }

        void ApplyBattleShowdownAvatars(BattleLoadingContext ctx)
        {
            ReleaseAssetList(battleAvatarOwnedAssets);
            if (battleLeftAvatarImg == null || battleRightAvatarImg == null) return;

            // CardFace slot (5-slot architecture):
            // Default = current Boy/Girl Aoqi character; future custom CardFace packs plug in directly via CardFaceId!
            var cardFace = PreBattleLoadoutService.ResolveCardFace();
            Sprite leftSp = null;
            if (!cardFace.isDefaultAvatar && !string.IsNullOrEmpty(cardFace.ImageFullPath) && File.Exists(cardFace.ImageFullPath))
            {
                leftSp = LoadTightTrimmedSpriteFromFile(cardFace.ImageFullPath, battleAvatarOwnedAssets);
            }
            if (leftSp == null)
            {
                int gender = ctx.PlayerGenderOverride >= 0
                    ? ctx.PlayerGenderOverride
                    : (GameFlowManager.Instance?.ActiveSave?.Gender ?? 0);
                leftSp = LoadPlayerAoqiSprite(gender, battleAvatarOwnedAssets);
            }
            if (leftSp == null && ctx.LeftLeadUnitId > 0)
                leftSp = LoadUnitPortrait(ctx.LeftLeadUnitId, battleAvatarOwnedAssets);

            Sprite rightSp = ctx.RightLeadUnitId > 0
                ? LoadUnitPortrait(ctx.RightLeadUnitId, battleAvatarOwnedAssets)
                : null;

            battleLeftAvatarImg.sprite = leftSp;
            battleLeftAvatarImg.gameObject.SetActive(leftSp != null);
            if (battleLeftShadowImg != null) battleLeftShadowImg.gameObject.SetActive(leftSp != null);

            battleRightAvatarImg.sprite = rightSp;
            battleRightAvatarImg.gameObject.SetActive(rightSp != null);
            if (battleRightShadowImg != null) battleRightShadowImg.gameObject.SetActive(rightSp != null);
        }

        void UpdateLoadingVisuals(float dt)
        {
            animElapsed += dt;
            tipTimer += dt;

            // Advance active runner sprite sheet (shared by both World & Battle progress bars!)
            if (activeRunnerTex != null && activeRunner != null && activeRunner.frames > 0)
            {
                int frame = Mathf.FloorToInt(animElapsed * activeRunner.fps) % activeRunner.frames;
                Rect uv = ComputeGridUvRect(frame, activeRunner.cols, activeRunner.rows);
                if (activeKind == LoadingTransitionKind.World && worldRunnerImg != null)
                    worldRunnerImg.uvRect = uv;
                else if (activeKind == LoadingTransitionKind.Battle && battleRunnerImg != null)
                    battleRunnerImg.uvRect = uv;
            }

            if (activeKind == LoadingTransitionKind.World)
            {
                if (worldBgRt != null)
                {
                    float sc = 1.0f + Mathf.Min(animElapsed * 0.014f, 0.045f);
                    worldBgRt.localScale = new Vector3(sc, sc, 1f);
                }
                ApplyProgressAndRunner(worldBarFillImg, worldPctTxt, worldRunnerRt, worldBarTrackRt, visualProgress, 62f);

                if (tipTimer >= 5.0f)
                {
                    tipTimer = 0f;
                    tipIndex = (tipIndex + 1) % WorldLoadingTips.Length;
                    worldTipTxt.text = WorldLoadingTips[tipIndex];
                }
            }
            else
            {
                // Seamless reveal of hardware-decoded video once first real frame is ready (zero black flash!)
                if (!battleVideoShowing && battleVideoPlayer != null && battleVideoPlayer.isPlaying && battleVideoPlayer.frame >= 0)
                {
                    battleVideoShowing = true;
                    battleVideoElapsed = 0f;
                    battleVideoCycleCompleted = false;
                    if (battlePosterVideoImg != null) battlePosterVideoImg.color = Color.white;
                }
                if (battleVideoShowing && battleVideoPlayer != null && battleVideoPlayer.isPlaying)
                {
                    battleVideoElapsed += dt;
                    if (activePoster != null && activePoster.frames > 0 && activePoster.fps > 0)
                    {
                        float clipDur = (float)activePoster.frames / activePoster.fps;
                        if (battleVideoElapsed >= clipDur - 0.04f ||
                            battleVideoPlayer.frame >= activePoster.frames - 2)
                        {
                            battleVideoCycleCompleted = true;
                        }
                    }
                }

                UpdateBattleAvatarsEntrance(animElapsed);
                ApplyProgressAndRunner(battleBarFillImg, battlePctTxt, battleRunnerRt, battleBarTrackRt, visualProgress, 58f);

                if (tipTimer >= 5.0f)
                {
                    tipTimer = 0f;
                    tipIndex = (tipIndex + 1) % BattleStrategyTips.Length;
                    battleTipTxt.text = BattleStrategyTips[tipIndex];
                }
            }
        }

        void UpdateBattleAvatarsEntrance(float t)
        {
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
        }

        static void ApplyProgressAndRunner(Image fillImg, TextMeshProUGUI pctTxt, RectTransform runnerRt, RectTransform trackRt, float p, float runnerY)
        {
            p = Mathf.Clamp01(p);
            if (fillImg != null) fillImg.fillAmount = p;
            if (pctTxt != null) pctTxt.text = Mathf.RoundToInt(p * 100f).ToString() + "%";
            if (runnerRt != null && trackRt != null)
            {
                float halfW = trackRt.sizeDelta.x * 0.5f;
                float x = Mathf.Lerp(-halfW + 34f, halfW - 34f, p);
                runnerRt.anchoredPosition = new Vector2(x, runnerY);
            }
        }

        void ApplySharedRunnerTo(RawImage img, RectTransform rt)
        {
            if (img == null || rt == null) return;
            if (activeRunnerTex != null && activeRunner != null)
            {
                img.texture = activeRunnerTex;
                img.color = Color.white;
                float aspect = (float)Mathf.Max(1, activeRunner.cellW) / Mathf.Max(1, activeRunner.cellH);
                float h = 108f;
                rt.sizeDelta = new Vector2(h * aspect, h);
                img.uvRect = ComputeGridUvRect(0, activeRunner.cols, activeRunner.rows);
            }
            else
            {
                img.color = Color.clear;
            }
        }

        static Rect ComputeGridUvRect(int frameIndex, int cols, int rows)
        {
            cols = Mathf.Max(1, cols);
            rows = Mathf.Max(1, rows);
            int r = frameIndex / cols;
            int c = frameIndex % cols;
            float cw = 1f / cols;
            float ch = 1f / rows;
            return new Rect(c * cw, 1f - (r + 1) * ch, cw, ch);
        }

        // === Asset Loading ===

        void EnsureWorldPackAndSharedBarLoaded()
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

            sharedBarFrameSp = LoadSpriteFromFile(Path.Combine(dir, worldManifest.barFrame), worldOwnedAssets);
            sharedBarFillSp = LoadSpriteFromFile(Path.Combine(dir, worldManifest.barFill), worldOwnedAssets);
            if (sharedBarFrameSp != null && worldBarFrameImg != null)
            {
                worldBarFrameImg.sprite = sharedBarFrameSp;
                worldBarFrameImg.color = Color.white;
            }
            if (sharedBarFillSp != null && worldBarFillImg != null)
            {
                worldBarFillImg.sprite = sharedBarFillSp;
                worldBarFillImg.color = Color.white;
            }
        }

        void EnsureActiveRunnerLoaded()
        {
            var resolved = PreBattleLoadoutService.ResolveRunner();
            if (string.Equals(loadedRunnerId, resolved.id, StringComparison.OrdinalIgnoreCase) && activeRunnerTex != null)
                return;

            ReleaseAssetList(runnerOwnedAssets);
            loadedRunnerId = resolved.id;
            activeRunner = resolved;
            activeRunnerTex = LoadTextureFromFile(resolved.AtlasFullPath, runnerOwnedAssets);
        }

        void EnsureBattlePosterLoaded(string requestedPosterId)
        {
            var resolved = PreBattleLoadoutService.ResolvePoster(requestedPosterId);
            if (string.Equals(loadedPosterId, resolved.id, StringComparison.OrdinalIgnoreCase) && activePoster != null)
                return;

            if (battlePosterFallbackImg != null) battlePosterFallbackImg.sprite = null;
            ReleaseAssetList(battlePosterOwnedAssets);
            loadedPosterId = resolved.id;
            activePoster = resolved;

            Sprite fbSp = LoadSpriteFromFile(resolved.FallbackFullPath, battlePosterOwnedAssets);
            if (fbSp != null && battlePosterFallbackImg != null)
            {
                battlePosterFallbackImg.sprite = fbSp;
                battlePosterFallbackImg.color = Color.white;
            }
        }

        static Sprite LoadPlayerAoqiSprite(int gender, List<UnityEngine.Object> owner)
        {
            string baseDir = GameFlowManager.ResolveExternalBasePackDir();
            string primary = Path.Combine(baseDir, "prologue", "create_role", gender == 1 ? "girl.png" : "boy.png");
            string fallback = Path.Combine(baseDir, "prologue", "create_role", "boy.png");
            string target = File.Exists(primary) ? primary : (File.Exists(fallback) ? fallback : null);
            return string.IsNullOrEmpty(target) ? null : LoadTightTrimmedSpriteFromFile(target, owner);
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

        static Sprite LoadTightTrimmedSpriteFromFile(string fullPath, List<UnityEngine.Object> owner)
        {
            Texture2D tex = LoadTextureFromFile(fullPath, owner);
            if (tex == null) return null;

            Color32[] px = tex.GetPixels32();
            int w = tex.width, h = tex.height;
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

            var bgClip = new GameObject("WorldBgClip", typeof(RectTransform), typeof(RectMask2D));
            bgClip.transform.SetParent(gRt, false);
            StretchFull(bgClip.GetComponent<RectTransform>());

            var bgGo = new GameObject("WorldBgP001", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
            bgGo.transform.SetParent(bgClip.transform, false);
            worldBgRt = bgGo.GetComponent<RectTransform>();
            StretchFull(worldBgRt);
            worldBgImg = bgGo.GetComponent<Image>();
            worldBgImg.color = new Color(0.06f, 0.14f, 0.28f, 1f);
            worldBgImg.raycastTarget = false;
            var fitter = bgGo.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 16f / 9f;

            BuildBottomMist(gRt, bottomMistSp, 340f, 1f);

            (worldBarTrackRt, worldBarFrameImg, worldBarFillImg, worldRunnerRt, worldRunnerImg) =
                BuildSharedProgressBarAndRunner(gRt, "WorldBarContainer", 134f, 820f, 52f, 62f);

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

            // Official 960x560 (12:7) Flash Stage container scaled cleanly edge-to-edge via EnvelopeParent
            var stageGo = new GameObject("OfficialFlashStage960x560", typeof(RectTransform), typeof(AspectRatioFitter));
            stageGo.transform.SetParent(stageClip.transform, false);
            battleStageRt = stageGo.GetComponent<RectTransform>();
            StretchFull(battleStageRt);
            var stageFitter = stageGo.GetComponent<AspectRatioFitter>();
            stageFitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            stageFitter.aspectRatio = FlashStageAspect;

            // Layer 1a: Instant zero-flicker poster fallback backdrop while VideoPlayer prepares frame 0
            var fbGo = new GameObject("Layer1_PosterFallback", typeof(RectTransform), typeof(Image));
            fbGo.transform.SetParent(battleStageRt, false);
            StretchFull(fbGo.GetComponent<RectTransform>());
            battlePosterFallbackImg = fbGo.GetComponent<Image>();
            battlePosterFallbackImg.color = new Color(0.05f, 0.12f, 0.28f, 1f);
            battlePosterFallbackImg.raycastTarget = false;

            // Layer 1b: Hardware-decoded 25fps H.264 dynamic poster video (ALL nested Flash animations alive!)
            var vidGo = new GameObject("Layer1_PosterDynamicVideo", typeof(RectTransform), typeof(RawImage), typeof(VideoPlayer));
            vidGo.transform.SetParent(battleStageRt, false);
            StretchFull(vidGo.GetComponent<RectTransform>());
            battlePosterVideoImg = vidGo.GetComponent<RawImage>();
            battlePosterVideoImg.color = Color.clear;
            battlePosterVideoImg.raycastTarget = false;

            battleVideoPlayer = vidGo.GetComponent<VideoPlayer>();
            battleVideoPlayer.playOnAwake = false;
            battleVideoPlayer.isLooping = true;
            battleVideoPlayer.renderMode = VideoRenderMode.RenderTexture;
            battleVideoPlayer.audioOutputMode = VideoAudioOutputMode.None;
            battleVideoPlayer.skipOnDrop = true;
            battleVideoPlayer.source = VideoSource.Url;

            // Layer 2a: Soft grounded pedestal foot shadows
            var lShGo = new GameObject("Layer2_LeftFootShadow", typeof(RectTransform), typeof(Image));
            lShGo.transform.SetParent(battleStageRt, false);
            battleLeftShadowRt = lShGo.GetComponent<RectTransform>();
            battleLeftShadowRt.sizeDelta = new Vector2(270f, 50f);
            battleLeftShadowImg = lShGo.GetComponent<Image>();
            battleLeftShadowImg.sprite = shadowSp;
            battleLeftShadowImg.color = new Color(0f, 0f, 0f, 0.44f);
            battleLeftShadowImg.raycastTarget = false;

            var rShGo = new GameObject("Layer2_RightFootShadow", typeof(RectTransform), typeof(Image));
            rShGo.transform.SetParent(battleStageRt, false);
            battleRightShadowRt = rShGo.GetComponent<RectTransform>();
            battleRightShadowRt.sizeDelta = new Vector2(280f, 52f);
            battleRightShadowImg = rShGo.GetComponent<Image>();
            battleRightShadowImg.sprite = shadowSp;
            battleRightShadowImg.color = new Color(0f, 0f, 0f, 0.44f);
            battleRightShadowImg.raycastTarget = false;

            // Layer 2b: Left CardFace / Player Boy/Girl Aoqi sprite
            var lAvGo = new GameObject("Layer2_SpLAvatar_Aoqi", typeof(RectTransform), typeof(Image));
            lAvGo.transform.SetParent(battleStageRt, false);
            battleLeftAvatarRt = lAvGo.GetComponent<RectTransform>();
            battleLeftAvatarRt.sizeDelta = new Vector2(440f, 440f);
            battleLeftAvatarImg = lAvGo.GetComponent<Image>();
            battleLeftAvatarImg.preserveAspect = true;
            battleLeftAvatarImg.raycastTarget = false;

            // Layer 2c: Right Enemy/Boss lead portrait facing left
            var rAvGo = new GameObject("Layer2_SpRAvatar_Enemy", typeof(RectTransform), typeof(Image));
            rAvGo.transform.SetParent(battleStageRt, false);
            battleRightAvatarRt = rAvGo.GetComponent<RectTransform>();
            battleRightAvatarRt.sizeDelta = new Vector2(380f, 380f);
            battleRightAvatarRt.localScale = new Vector3(-1f, 1f, 1f);
            battleRightAvatarImg = rAvGo.GetComponent<Image>();
            battleRightAvatarImg.preserveAspect = true;
            battleRightAvatarImg.raycastTarget = false;

            // Subtle bottom gradient mist for crisp bar & tips readability
            BuildBottomMist(gRt, bottomMistSp, 250f, 0.80f);

            // Layer 3: Unified decoupled progress bar + active Runner (XiaoNuo chasing apple!)
            (battleBarTrackRt, battleBarFrameImg, battleBarFillImg, battleRunnerRt, battleRunnerImg) =
                BuildSharedProgressBarAndRunner(gRt, "BattleUnifiedBarContainer", 122f, 820f, 48f, 58f);

            battleTitleTxt = CreateCrispLabel(gRt, "正在进入战斗……", 23, new Color32(255, 246, 206, 255), TextAlignmentOptions.MidlineLeft, true);
            var btRt = battleTitleTxt.rectTransform;
            btRt.anchorMin = btRt.anchorMax = new Vector2(0.5f, 0f);
            btRt.pivot = new Vector2(0f, 0.5f);
            btRt.anchoredPosition = new Vector2(-406f, 76f);
            btRt.sizeDelta = new Vector2(640f, 36f);

            battlePctTxt = CreateCrispLabel(gRt, "0%", 25, new Color32(255, 236, 136, 255), TextAlignmentOptions.MidlineRight, true);
            var bpRt = battlePctTxt.rectTransform;
            bpRt.anchorMin = bpRt.anchorMax = new Vector2(0.5f, 0f);
            bpRt.pivot = new Vector2(1f, 0.5f);
            bpRt.anchoredPosition = new Vector2(406f, 76f);
            bpRt.sizeDelta = new Vector2(180f, 36f);

            battleTipTxt = CreateCrispLabel(gRt, BattleStrategyTips[0], 20, new Color32(226, 240, 255, 242), TextAlignmentOptions.Center, false);
            var tipRt = battleTipTxt.rectTransform;
            tipRt.anchorMin = tipRt.anchorMax = new Vector2(0.5f, 0f);
            tipRt.pivot = new Vector2(0.5f, 0.5f);
            tipRt.anchoredPosition = new Vector2(0f, 34f);
            tipRt.sizeDelta = new Vector2(1420f, 34f);

            battlePreviewHintTxt = CreateCrispLabel(gRt, "战前准备动态预览 · 点击任意处或按 ESC 返回面板", 19, new Color32(255, 236, 160, 238), TextAlignmentOptions.Center, true);
            var phRt = battlePreviewHintTxt.rectTransform;
            phRt.anchorMin = phRt.anchorMax = new Vector2(0.5f, 1f);
            phRt.pivot = new Vector2(0.5f, 1f);
            phRt.anchoredPosition = new Vector2(0f, -24f);
            phRt.sizeDelta = new Vector2(760f, 36f);
            battlePreviewHintTxt.gameObject.SetActive(false);
        }

        static void BuildBottomMist(RectTransform parent, Sprite mistSp, float height, float alpha)
        {
            var mistGo = new GameObject("BottomMist", typeof(RectTransform), typeof(Image));
            mistGo.transform.SetParent(parent, false);
            var mRt = mistGo.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0f, 0f);
            mRt.anchorMax = new Vector2(1f, 0f);
            mRt.pivot = new Vector2(0.5f, 0f);
            mRt.anchoredPosition = Vector2.zero;
            mRt.sizeDelta = new Vector2(0f, height);
            var mImg = mistGo.GetComponent<Image>();
            mImg.sprite = mistSp;
            mImg.color = new Color(1f, 1f, 1f, alpha);
            mImg.raycastTarget = false;
        }

        static (RectTransform TrackRt, Image FrameImg, Image FillImg, RectTransform RunnerRt, RawImage RunnerImg)
            BuildSharedProgressBarAndRunner(RectTransform parent, string name, float bottomY, float barW, float barH, float runnerY)
        {
            var trackRt = CreateRect(name, parent);
            trackRt.anchorMin = trackRt.anchorMax = new Vector2(0.5f, 0f);
            trackRt.pivot = new Vector2(0.5f, 0.5f);
            trackRt.anchoredPosition = new Vector2(0f, bottomY);
            trackRt.sizeDelta = new Vector2(barW, barH);

            var frameGo = new GameObject("OfficialBarFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(trackRt, false);
            StretchFull(frameGo.GetComponent<RectTransform>());
            var frameImg = frameGo.GetComponent<Image>();
            frameImg.color = new Color(0.10f, 0.24f, 0.48f, 0.85f);
            frameImg.raycastTarget = false;

            var fillGo = new GameObject("OfficialBarFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackRt, false);
            StretchFull(fillGo.GetComponent<RectTransform>());
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImg.fillAmount = 0f;
            fillImg.color = new Color(0.28f, 0.82f, 1f, 1f);
            fillImg.raycastTarget = false;

            var runGo = new GameObject("ProgressBarRunner", typeof(RectTransform), typeof(RawImage));
            runGo.transform.SetParent(trackRt, false);
            var runnerRt = runGo.GetComponent<RectTransform>();
            runnerRt.anchorMin = runnerRt.anchorMax = new Vector2(0.5f, 0.5f);
            runnerRt.pivot = new Vector2(0.5f, 0.5f);
            runnerRt.anchoredPosition = new Vector2(-barW * 0.5f + 34f, runnerY);
            runnerRt.sizeDelta = new Vector2(240f, 108f);
            var runnerImg = runGo.GetComponent<RawImage>();
            runnerImg.color = Color.clear;
            runnerImg.raycastTarget = false;

            return (trackRt, frameImg, fillImg, runnerRt, runnerImg);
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
            const int w = 128, h = 32;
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
