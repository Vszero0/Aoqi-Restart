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

    /// <summary>
    /// Persistent full-screen async scene loading overlay (DontDestroyOnLoad) masking scene-switch stalls:
    ///   - World Mode (Title <-> World, Battle -> World):
    ///       4K P001 Floating Aoqi Sky-City backdrop + Official LoadingSpriteWithoutCancle_Res progress bar
    ///       + 2x MSAA animated Pet XiaoNuo chasing the rolling red apple (18-frame loop gliding 0%->100%).
    ///   - Battle Mode (World -> Battle) — Pluggable Official Style Architecture:
    ///       Loads any style skin from ExternalData/packs/base/ui/loading/battle/<styleId>/manifest.json
    ///       (default "classic_default" = Official BattleLoadingSprite_Res animated blue/red clash + VS burst + tips).
    ///       Future paid/unlockable styles (style_1..style_15) drop in as data folders with zero C# changes!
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
            public int runnerCellW = 282;
            public int runnerCellH = 120;
        }

        [Serializable]
        public sealed class BattleLoadingStyleManifest
        {
            public string styleId = DefaultBattleStyleId;
            public string displayName = "经典蓝红闪电 VS";
            public string kind = "layered_fx"; // "layered_fx" | "sequence_atlas" | "static_bg"
            public string bgImage = "";
            public string bgAtlas = "bg_clash_atlas.png";
            public int bgCols = 4;
            public int bgRows = 4;
            public int bgFrames = 16;
            public float bgFps = 20f;
            public string emblemAtlas = "vs_emblem_atlas.png";
            public int emblemCols = 4;
            public int emblemRows = 4;
            public int emblemFrames = 16;
            public float emblemFps = 20f;
            public string barFrame = "battle_bar_frame.png";
            public string barFill = "battle_bar_fill.png";
            public bool showTips = true;
            public bool showProgressText = true;
        }

        static SceneLoadingOverlay instance;
        public static SceneLoadingOverlay Instance => instance;
        public static bool IsLoading => instance != null && instance.isTransitioning;

        public static string ActiveBattleStyleId
        {
            get
            {
                string saved = PlayerPrefs.GetString(BattleStylePrefKey, DefaultBattleStyleId);
                return string.IsNullOrWhiteSpace(saved) ? DefaultBattleStyleId : saved.Trim();
            }
        }

        /// <summary>
        /// One-click swap hook for Battle Loading Style skins (e.g., "classic_default", "style_01".."style_15").
        /// Persists across sessions and hot-reloads on the next battle transition.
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

        // Battle Mode UI (pluggable style renderer)
        GameObject battleGroupGo;
        RawImage battleBgSeqImg;
        RectTransform battleBgSeqRt;
        Image battleBgStaticImg;
        RawImage battleEmblemSeqImg;
        RectTransform battleEmblemRt;
        Image battleBarFrameImg;
        Image battleBarFillImg;
        TextMeshProUGUI battleTitleTxt;
        TextMeshProUGUI battlePctTxt;
        TextMeshProUGUI battleTipTxt;

        // Loaded asset caches (explicitly destroyed on reload / OnDestroy)
        readonly List<UnityEngine.Object> worldOwnedAssets = new List<UnityEngine.Object>();
        readonly List<UnityEngine.Object> battleOwnedAssets = new List<UnityEngine.Object>();
        readonly List<UnityEngine.Object> commonOwnedAssets = new List<UnityEngine.Object>();

        bool worldPackLoaded;
        WorldLoadingManifest worldManifest;
        Texture2D worldRunnerTex;

        string loadedBattleStyleId;
        BattleLoadingStyleManifest battleManifest;
        Texture2D battleBgAtlasTex;
        Texture2D battleEmblemAtlasTex;

        bool isTransitioning;
        LoadingTransitionKind activeKind;
        float visualProgress;
        float animElapsed;
        float tipTimer;
        int tipIndex;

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
            ReleaseAssetList(commonOwnedAssets);
            if (instance == this) instance = null;
        }

        void InvalidateBattleStyleCache()
        {
            loadedBattleStyleId = null;
            battleManifest = null;
            battleBgAtlasTex = null;
            battleEmblemAtlasTex = null;
            if (battleBgSeqImg != null) battleBgSeqImg.texture = null;
            if (battleEmblemSeqImg != null) battleEmblemSeqImg.texture = null;
            if (battleBgStaticImg != null) battleBgStaticImg.sprite = null;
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

        /// <summary>
        /// Transitions smoothly to targetSceneName using either World (P001 + XiaoNuo chasing apple)
        /// or Battle (pluggable BattleLoadingStyle) animated async loading screen.
        /// </summary>
        public void LoadSceneAsync(string targetSceneName, LoadingTransitionKind kind, string statusText = null)
        {
            if (string.IsNullOrEmpty(targetSceneName)) return;
            if (!Application.isPlaying)
            {
                SceneManager.LoadScene(targetSceneName);
                return;
            }
            if (isTransitioning) return;
            gameObject.SetActive(true);
            StartCoroutine(LoadSceneRoutine(targetSceneName, kind, statusText));
        }

        IEnumerator LoadSceneRoutine(string targetSceneName, LoadingTransitionKind kind, string statusText)
        {
            isTransitioning = true;
            activeKind = kind;
            animElapsed = 0f;
            visualProgress = 0f;
            tipTimer = 0f;

            PrepareVisualMode(kind, statusText);
            rootGroup.blocksRaycasts = true;
            rootGroup.interactable = true;

            // 1. Crisp fade-in BEFORE scene load starts so player immediately sees the loading screen (zero frozen click!)
            const float fadeInDur = 0.16f;
            float t = 0f;
            while (t < fadeInDur)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                rootGroup.alpha = SmoothStep(t / fadeInDur);
                UpdateLoadingVisuals(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
                yield return null;
            }
            rootGroup.alpha = 1f;

            // 2. Start true async scene loading with controlled activation so XiaoNuo / VS animation runs smoothly
            AsyncOperation op = SceneManager.LoadSceneAsync(targetSceneName);
            if (op == null)
            {
                rootGroup.alpha = 0f;
                rootGroup.blocksRaycasts = false;
                gameObject.SetActive(false);
                isTransitioning = false;
                yield break;
            }

            op.allowSceneActivation = false;
            float minPreActivateTime = (kind == LoadingTransitionKind.Battle) ? 0.62f : 0.56f;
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

            // 3. Activate scene and wait 2 frames behind opaque loading screen so Start() texture loads finish stutter-free!
            op.allowSceneActivation = true;
            while (!op.isDone)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                visualProgress = Mathf.MoveTowards(visualProgress, 0.92f, dt * 0.9f);
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            // Let new scene's Start() / first layout frame settle completely behind the loading veil
            for (int settle = 0; settle < 2; settle++)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                visualProgress = Mathf.MoveTowards(visualProgress, 0.96f, dt * 1.2f);
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            // 4. Smoothly glide bar to 100% (XiaoNuo reaches the apple / VS reaches peak)
            float finishT = 0f;
            float startP = visualProgress;
            const float finishDur = 0.20f;
            while (finishT < finishDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                finishT += dt;
                visualProgress = Mathf.Lerp(startP, 1f, SmoothStep(finishT / finishDur));
                UpdateLoadingVisuals(dt);
                yield return null;
            }
            visualProgress = 1f;
            UpdateLoadingVisuals(0.016f);

            // Brief crisp beat at 100%
            float holdT = 0f;
            while (holdT < 0.10f)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                holdT += dt;
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            // 5. Silky fade-out onto the fully initialized target scene
            rootGroup.blocksRaycasts = false;
            rootGroup.interactable = false;
            const float fadeOutDur = 0.24f;
            float fOut = 0f;
            while (fOut < fadeOutDur)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                fOut += dt;
                rootGroup.alpha = 1f - SmoothStep(fOut / fadeOutDur);
                UpdateLoadingVisuals(dt);
                yield return null;
            }

            rootGroup.alpha = 0f;
            gameObject.SetActive(false);
            isTransitioning = false;
        }

        void PrepareVisualMode(LoadingTransitionKind kind, string statusText)
        {
            if (kind == LoadingTransitionKind.World)
            {
                EnsureWorldPackLoaded();
                worldGroupGo.SetActive(true);
                battleGroupGo.SetActive(false);

                worldStatusTxt.text = string.IsNullOrWhiteSpace(statusText) ? "正在进入奥奇大陆……" : statusText;
                worldPctTxt.text = "0%";
                tipIndex = UnityEngine.Random.Range(0, WorldLoadingTips.Length);
                worldTipTxt.text = WorldLoadingTips[tipIndex];
                if (worldBgRt != null) worldBgRt.localScale = Vector3.one;
                ApplyWorldProgressVisual(0f);
            }
            else
            {
                EnsureBattleStyleLoaded(ActiveBattleStyleId);
                worldGroupGo.SetActive(false);
                battleGroupGo.SetActive(true);

                string title = !string.IsNullOrWhiteSpace(statusText)
                    ? statusText
                    : "正在进入战斗……";
                battleTitleTxt.text = title;
                battlePctTxt.text = "0%";
                tipIndex = UnityEngine.Random.Range(0, BattleStrategyTips.Length);
                battleTipTxt.text = (battleManifest == null || battleManifest.showTips) ? BattleStrategyTips[tipIndex] : string.Empty;
                if (battlePctTxt != null)
                    battlePctTxt.gameObject.SetActive(battleManifest == null || battleManifest.showProgressText);
                ApplyBattleProgressVisual(0f);
            }
        }

        void UpdateLoadingVisuals(float dt)
        {
            animElapsed += dt;
            tipTimer += dt;

            if (activeKind == LoadingTransitionKind.World)
            {
                // Gentle cinematic push-in on P001 4K Floating Sky-City
                if (worldBgRt != null)
                {
                    float sc = 1.0f + Mathf.Min(animElapsed * 0.014f, 0.045f);
                    worldBgRt.localScale = new Vector3(sc, sc, 1f);
                }

                // Animate 2x MSAA XiaoNuo chasing rolling red apple @ 22fps (zero GC!)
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
                    if (battleEmblemSeqImg != null && battleEmblemSeqImg.gameObject.activeSelf && battleEmblemAtlasTex != null && battleManifest.emblemFrames > 0)
                    {
                        int emF = Mathf.FloorToInt(animElapsed * battleManifest.emblemFps) % battleManifest.emblemFrames;
                        battleEmblemSeqImg.uvRect = ComputeGridUvRect(emF, battleManifest.emblemCols, battleManifest.emblemRows);
                        float pulse = 1.0f + Mathf.Sin(animElapsed * 4.5f) * 0.025f;
                        battleEmblemRt.localScale = new Vector3(pulse, pulse, 1f);
                    }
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

        void ApplyWorldProgressVisual(float p)
        {
            p = Mathf.Clamp01(p);
            if (worldBarFillImg != null) worldBarFillImg.fillAmount = p;
            if (worldPctTxt != null) worldPctTxt.text = Mathf.RoundToInt(p * 100f).ToString() + "%";
            if (worldRunnerRt != null && worldBarTrackRt != null)
            {
                float halfW = worldBarTrackRt.sizeDelta.x * 0.5f;
                // Keep XiaoNuo + rolling apple centered nicely above the glowing progress tip from left edge to right edge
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
            // Unity texture V=0 is bottom; PNG atlas row 0 is top -> flip row index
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

            bool isStatic = string.Equals(battleManifest.kind, "static_bg", StringComparison.OrdinalIgnoreCase);
            bool hasEmblem = string.Equals(battleManifest.kind, "layered_fx", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(battleManifest.emblemAtlas);

            battleBgSeqImg.gameObject.SetActive(!isStatic);
            battleBgStaticImg.gameObject.SetActive(isStatic);
            battleEmblemSeqImg.gameObject.SetActive(hasEmblem);

            if (isStatic)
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
            else
            {
                battleBgAtlasTex = LoadTextureFromFile(Path.Combine(dir, battleManifest.bgAtlas), battleOwnedAssets);
                if (battleBgAtlasTex != null)
                {
                    battleBgSeqImg.texture = battleBgAtlasTex;
                    battleBgSeqImg.color = Color.white;
                    battleBgSeqImg.uvRect = ComputeGridUvRect(0, battleManifest.bgCols, battleManifest.bgRows);
                }
            }

            if (hasEmblem)
            {
                battleEmblemAtlasTex = LoadTextureFromFile(Path.Combine(dir, battleManifest.emblemAtlas), battleOwnedAssets);
                if (battleEmblemAtlasTex != null)
                {
                    battleEmblemSeqImg.texture = battleEmblemAtlasTex;
                    battleEmblemSeqImg.color = Color.white;
                    battleEmblemSeqImg.uvRect = ComputeGridUvRect(0, battleManifest.emblemCols, battleManifest.emblemRows);
                }
            }

            Sprite bf = LoadSpriteFromFile(Path.Combine(dir, battleManifest.barFrame), battleOwnedAssets);
            Sprite bfl = LoadSpriteFromFile(Path.Combine(dir, battleManifest.barFill), battleOwnedAssets);
            if (bf != null)
            {
                battleBarFrameImg.sprite = bf;
                battleBarFrameImg.color = Color.white;
            }
            if (bfl != null)
            {
                battleBarFillImg.sprite = bfl;
                battleBarFillImg.color = Color.white;
            }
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
            rootCanvas.sortingOrder = 9500;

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

            // Solid deep-sapphire backplate prevents any 1-frame transparency leak between scenes
            var backGo = new GameObject("OpaqueSafetyBackplate", typeof(RectTransform), typeof(Image));
            backGo.transform.SetParent(rootRt, false);
            StretchFull(backGo.GetComponent<RectTransform>());
            backGo.GetComponent<Image>().color = new Color(0.02f, 0.05f, 0.13f, 1f);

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

            // Clipped full-bleed P001 4K Floating Aoqi Sky-City backdrop
            var clipGo = new GameObject("WorldBgClip", typeof(RectTransform), typeof(RectMask2D));
            clipGo.transform.SetParent(gRt, false);
            var clipRt = clipGo.GetComponent<RectTransform>();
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

            // Smooth bottom readability mist so official XiaoNuo bar & tips read crisply over sunny meadow
            var mistGo = new GameObject("WorldBottomMist", typeof(RectTransform), typeof(Image));
            mistGo.transform.SetParent(gRt, false);
            var mRt = mistGo.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0f, 0f);
            mRt.anchorMax = new Vector2(1f, 0f);
            mRt.pivot = new Vector2(0.5f, 0f);
            mRt.anchoredPosition = Vector2.zero;
            mRt.sizeDelta = new Vector2(0f, 340f);
            var mImg = mistGo.GetComponent<Image>();
            mImg.sprite = bottomMistSp;
            mImg.raycastTarget = false;

            // Official LoadingSpriteWithoutCancle_Res Progress Bar Container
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

            // 2x MSAA Animated Pet XiaoNuo Chasing Rolling Red Apple (gliding 0% -> 100% along bar!)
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

            // Status & Percentage Row directly below progress bar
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

            // Rotating Adventure Tip at bottom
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

            // Pluggable animated sequence background (e.g., BattleLoadingSprite_Res blue/red lightning clash)
            var bgSeqGo = new GameObject("BattleBgSequence", typeof(RectTransform), typeof(RawImage));
            bgSeqGo.transform.SetParent(gRt, false);
            battleBgSeqRt = bgSeqGo.GetComponent<RectTransform>();
            StretchFull(battleBgSeqRt);
            battleBgSeqImg = bgSeqGo.GetComponent<RawImage>();
            battleBgSeqImg.color = new Color(0.05f, 0.10f, 0.24f, 1f);
            battleBgSeqImg.raycastTarget = false;

            // Optional static full-bleed background for future static battle loading styles
            var bgStatGo = new GameObject("BattleBgStatic", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
            bgStatGo.transform.SetParent(gRt, false);
            StretchFull(bgStatGo.GetComponent<RectTransform>());
            battleBgStaticImg = bgStatGo.GetComponent<Image>();
            battleBgStaticImg.raycastTarget = false;
            var sFit = bgStatGo.GetComponent<AspectRatioFitter>();
            sFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            sFit.aspectRatio = 16f / 9f;
            bgStatGo.SetActive(false);

            // Animated Central VS Emblem Burst (classic_default Sprite#339)
            var emGo = new GameObject("BattleVsEmblemSeq", typeof(RectTransform), typeof(RawImage));
            emGo.transform.SetParent(gRt, false);
            battleEmblemRt = emGo.GetComponent<RectTransform>();
            battleEmblemRt.anchorMin = battleEmblemRt.anchorMax = new Vector2(0.5f, 0.5f);
            battleEmblemRt.pivot = new Vector2(0.5f, 0.5f);
            battleEmblemRt.anchoredPosition = new Vector2(0f, 44f);
            battleEmblemRt.sizeDelta = new Vector2(920f, 600f);
            battleEmblemSeqImg = emGo.GetComponent<RawImage>();
            battleEmblemSeqImg.color = Color.clear;
            battleEmblemSeqImg.raycastTarget = false;

            // Subtle lower mist behind battle progress bar & strategy tip
            var mistGo = new GameObject("BattleBottomMist", typeof(RectTransform), typeof(Image));
            mistGo.transform.SetParent(gRt, false);
            var mRt = mistGo.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0f, 0f);
            mRt.anchorMax = new Vector2(1f, 0f);
            mRt.pivot = new Vector2(0.5f, 0f);
            mRt.anchoredPosition = Vector2.zero;
            mRt.sizeDelta = new Vector2(0f, 260f);
            var mImg = mistGo.GetComponent<Image>();
            mImg.sprite = bottomMistSp;
            mImg.raycastTarget = false;

            // Battle Title Banner above bar
            battleTitleTxt = CreateCrispLabel(gRt, "正在进入战斗……", 28, new Color32(255, 246, 206, 255), TextAlignmentOptions.Center, true);
            var btRt = battleTitleTxt.rectTransform;
            btRt.anchorMin = btRt.anchorMax = new Vector2(0.5f, 0f);
            btRt.pivot = new Vector2(0.5f, 0.5f);
            btRt.anchoredPosition = new Vector2(0f, 168f);
            btRt.sizeDelta = new Vector2(960f, 44f);

            // Official BattleLoadingSprite_Res Progress Bar (907x26 -> 980x32)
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

            // Percentage centered directly on/below bar
            battlePctTxt = CreateCrispLabel(gRt, "0%", 24, new Color32(255, 236, 152, 255), TextAlignmentOptions.Center, true);
            var bpRt = battlePctTxt.rectTransform;
            bpRt.anchorMin = bpRt.anchorMax = new Vector2(0.5f, 0f);
            bpRt.pivot = new Vector2(0.5f, 0.5f);
            bpRt.anchoredPosition = new Vector2(0f, 78f);
            bpRt.sizeDelta = new Vector2(200f, 36f);

            // Official Battle Strategy Tip (txtStrategy)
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
                float t = (float)y / (h - 1); // 0 = bottom, 1 = top
                float a = Mathf.Pow(1f - t, 1.55f) * 0.82f;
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
