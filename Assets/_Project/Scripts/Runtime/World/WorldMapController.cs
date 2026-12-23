using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.World
{
    public sealed class WorldMapController : MonoBehaviour
    {
        [Header("Config")]
        [SerializeField] TextAsset mapCatalogAsset;

        [Header("Scene References")]
        [SerializeField] SpriteRenderer backgroundRenderer;
        [SerializeField] WorldPlayerController player;

        public WorldMapCatalog Catalog { get; private set; }
        public WorldMapDef CurrentMap { get; private set; }
        public WorldPlayerController Player => player;
        public bool IsTransitioning { get; private set; }

        GameObject fadeCanvasGo;
        Image fadeOverlay;
        Coroutine transitionRoutine;

        public event Action<WorldMapDef> OnMapChanged;
        public event Action<string, string> OnLockedInteraction;

        sealed class WorldNpcAtlas
        {
            [JsonProperty("atlasWidth")] public int AtlasWidth { get; set; }
            [JsonProperty("atlasHeight")] public int AtlasHeight { get; set; }
            [JsonProperty("canvasWidth")] public int CanvasWidth { get; set; }
            [JsonProperty("canvasHeight")] public int CanvasHeight { get; set; }
            [JsonProperty("sourceFps")] public float SourceFps { get; set; }
            [JsonProperty("playbackFps")] public float PlaybackFps { get; set; }
            [JsonProperty("stageCenterX")] public float StageCenterX { get; set; }
            [JsonProperty("stageCenterY")] public float StageCenterY { get; set; }
            [JsonProperty("cells")] public WorldNpcCell[] Cells { get; set; }
            [JsonProperty("sequence")] public int[] Sequence { get; set; }
        }

        sealed class WorldNpcCell
        {
            [JsonProperty("x")] public int X { get; set; }
            [JsonProperty("y")] public int Y { get; set; }
            [JsonProperty("w")] public int W { get; set; }
            [JsonProperty("h")] public int H { get; set; }
            [JsonProperty("ox")] public int Ox { get; set; }
            [JsonProperty("oy")] public int Oy { get; set; }
        }

        sealed class SceneFxManifest
        {
            [JsonProperty("effects")] public SceneFxEffectDef[] Effects { get; set; }
        }

        sealed class SceneFxEffectDef
        {
            [JsonProperty("id")] public string Id { get; set; }
            [JsonProperty("stride")] public float Stride { get; set; }
            [JsonProperty("mode")] public string Mode { get; set; }
            [JsonProperty("kind")] public string Kind { get; set; }
            [JsonProperty("atlas")] public string Atlas { get; set; }
            [JsonProperty("atlasWidth")] public int AtlasWidth { get; set; }
            [JsonProperty("atlasHeight")] public int AtlasHeight { get; set; }
            [JsonProperty("data")] public string Data { get; set; }
            [JsonProperty("fps")] public float Fps { get; set; }
            [JsonProperty("layer")] public string Layer { get; set; }
            [JsonProperty("depth")] public int Depth { get; set; }
            [JsonProperty("loop")] public bool Loop { get; set; }
            [JsonProperty("blendMode")] public string BlendMode { get; set; }
            [JsonProperty("offsetX")] public float OffsetX { get; set; }
            [JsonProperty("offsetY")] public float OffsetY { get; set; }
            [JsonProperty("frames")] public SceneFxFrameDef[] Frames { get; set; }
        }

        sealed class SceneSparkleData
        {
            [JsonProperty("texture")] public string Texture { get; set; }
            [JsonProperty("textureWidth")] public int TextureWidth { get; set; }
            [JsonProperty("textureHeight")] public int TextureHeight { get; set; }
            [JsonProperty("frameCount")] public int FrameCount { get; set; }
            [JsonProperty("fps")] public float Fps { get; set; }
            [JsonProperty("frames")] public float[][] Frames { get; set; }
        }

        sealed class SceneSparkleAnim
        {
            public SpriteRenderer[] renderers;
            public float[][] frames;
            public float start;
            public int lastIndex = -1;
        }

        sealed class SceneFxFrameDef
        {
            [JsonProperty("rect")] public int[] Rect { get; set; }
            [JsonProperty("stage")] public float[] Stage { get; set; }
            [JsonProperty("empty")] public bool Empty { get; set; }
        }

        sealed class SceneFxAnim
        {
            public SpriteRenderer renderer;
            public Sprite[] frames;
            public Vector3[] positions;
            public float fps;
            public bool loop;
            public float start;
            public int lastIndex = -1;
        }

        // 官方场景由 sceneservice(DocClass) 以 25fps 宿主舞台播放，子 MC 不按各自 SWF 头帧率走。
        const float SceneFxHostFps = 25f;

        readonly List<UnityEngine.Object> runtimeOwned = new();
        readonly List<SceneFxAnim> sceneFxAnims = new();
        readonly List<SceneSparkleAnim> sceneSparkleAnims = new();
        Material additiveFxMaterial;
        SpriteRenderer hallStar;
        Sprite[] starFrames;
        float starStart;

        sealed class WorldNpcAnim
        {
            public SpriteRenderer renderer;
            public Sprite[] frames;
            public int[] sequence;
            public float fps, start;
        }

        readonly List<WorldNpcAnim> worldNpcAnims = new();

        public void Configure(TextAsset catalogAsset, SpriteRenderer bgRenderer, WorldPlayerController playerCtrl)
        {
            mapCatalogAsset = catalogAsset;
            backgroundRenderer = bgRenderer;
            player = playerCtrl;
        }

        void Start()
        {
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();

            Catalog = mapCatalogAsset != null
                ? WorldConfigReader.ParseMapCatalog(mapCatalogAsset.text)
                : new WorldMapCatalog();

            if (player != null)
                player.ApplyCharacter(flow.ActiveSave.PlayerName, flow.ActiveSave.Gender);

            string startMap = flow.ActiveSave.CurrentMapId;
            var def = Catalog.FindById(startMap);
            if (def == null || !def.Unlocked)
                startMap = Catalog.DefaultMapId;

            LoadMap(startMap);
        }

        void OnDestroy()
        {
            if (fadeCanvasGo != null)
            {
                Destroy(fadeCanvasGo);
                fadeCanvasGo = null;
                fadeOverlay = null;
            }
            ReleaseRuntimeAssets();
        }

        public bool TransitionToMap(string mapId, Vector2? spawnOverride = null, Action onBeforeSwap = null)
        {
            if (IsTransitioning) return false;
            var map = Catalog?.FindById(mapId);
            if (map == null) return false;
            if (!map.Unlocked)
            {
                OnLockedInteraction?.Invoke(map.Name, string.IsNullOrEmpty(map.Description)
                    ? "该片区暂未开放，敬请期待！"
                    : map.Description);
                return false;
            }

            if (transitionRoutine != null) StopCoroutine(transitionRoutine);
            transitionRoutine = StartCoroutine(TransitionRoutine(mapId, spawnOverride, onBeforeSwap));
            return true;
        }

        IEnumerator TransitionRoutine(string mapId, Vector2? spawnOverride, Action onBeforeSwap)
        {
            IsTransitioning = true;
            EnsureFadeOverlay();
            if (player != null) player.SetMovementLocked(true);

            // Smooth fade-out to dark
            yield return AnimateFade(0f, 1f, 0.16f);

            onBeforeSwap?.Invoke();
            LoadMap(mapId, spawnOverride);

            // Absorb the frame spike caused by synchronous PNG texture decode before starting fade-in
            yield return null;
            yield return null;

            // Smooth fade-in to the newly loaded scene
            yield return AnimateFade(1f, 0f, 0.24f);

            if (player != null) player.SetMovementLocked(false);
            IsTransitioning = false;
            transitionRoutine = null;
        }

        IEnumerator AnimateFade(float from, float to, float duration)
        {
            if (fadeOverlay == null) yield break;
            fadeOverlay.enabled = true;
            fadeOverlay.raycastTarget = true;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                // Clamp delta so synchronous disk/texture load spikes can never skip the fade animation
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.04f);
                float t = duration > 0.001f ? Mathf.Clamp01(elapsed / duration) : 1f;
                float smooth = t * t * (3f - 2f * t);
                fadeOverlay.color = new Color(0.03f, 0.05f, 0.10f, Mathf.Lerp(from, to, smooth));
                yield return null;
            }

            fadeOverlay.color = new Color(0.03f, 0.05f, 0.10f, to);
            if (to <= 0.001f)
            {
                fadeOverlay.raycastTarget = false;
                fadeOverlay.enabled = false;
            }
        }

        void EnsureFadeOverlay()
        {
            if (fadeOverlay != null) return;
            fadeCanvasGo = new GameObject("WorldSceneFadeCanvas");
            var canvas = fadeCanvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;
            fadeCanvasGo.AddComponent<GraphicRaycaster>();

            var imgGo = new GameObject("FadeOverlay", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(fadeCanvasGo.transform, false);
            var rt = imgGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            fadeOverlay = imgGo.GetComponent<Image>();
            fadeOverlay.color = new Color(0.03f, 0.05f, 0.10f, 0f);
            fadeOverlay.raycastTarget = false;
            fadeOverlay.enabled = false;
        }

        public bool LoadMap(string mapId) => LoadMap(mapId, null);

        public bool LoadMap(string mapId, Vector2? spawnOverride)
        {
            var map = Catalog?.FindById(mapId);
            if (map == null) return false;

            if (!map.Unlocked)
            {
                OnLockedInteraction?.Invoke(map.Name, string.IsNullOrEmpty(map.Description)
                    ? "该片区暂未开放，敬请期待！"
                    : map.Description);
                return false;
            }

            CurrentMap = map;
            ReleaseRuntimeAssets();

            Texture2D bgTex = TryLoadExternalTexture(map.BgAsset, false);
            if (backgroundRenderer != null && bgTex != null)
            {
                var sp = Sprite.Create(bgTex, new Rect(0, 0, bgTex.width, bgTex.height), new Vector2(0.5f, 0.5f), 100f);
                runtimeOwned.Add(sp);
                backgroundRenderer.sprite = sp;
                backgroundRenderer.color = Color.white;
                // Exact 1920x1120 at PPU 100 -> 19.2 x 11.2 world units matching camera orthoSize=5.6
                backgroundRenderer.transform.localScale = Vector3.one;
                if (map.Id == "stargod_hall")
                {
                    StartHallStar();
                    StartWorldNpcAtlas("npcLongDi", "maps/stargod_longdi", 2);
                }
                else if (map.Id == "aoqi_square")
                {
                    StartSceneEffects("aoqi_square");
                    StartWorldNpcAtlas("npcDingDing", "maps/square_dingding", 10);
                }
                else if (map.Id == "pet_hospital")
                {
                    StartSceneEffects(map.Id);
                    StartWorldNpcAtlas("npcLeLe", "maps/hospital_lele", 10);
                }
                else if (map.Id == "pet_center")
                {
                    StartSceneEffects(map.Id);
                    StartWorldNpcAtlas("npcLeFei", "maps/center_lefei", 10);
                }
                else if (map.Id is "starlight_avenue" or "commercial_street" or "ares_hall" or "summon_sanctuary")
                {
                    StartSceneEffects(map.Id);
                }
            }

            Texture2D obsTex = TryLoadExternalTexture(map.ObsAsset, true);
            if (player != null)
            {
                Vector2 spawn = spawnOverride ?? new Vector2(map.SpawnX, map.SpawnY);
                player.PlaceInScene(spawn, obsTex);
            }

            WorldBgmPlayer.EnsureInstance().PlayBgm(map.BgmAsset);
            GameFlowManager.EnsureInstance().SetCurrentMap(map.Id);
            OnMapChanged?.Invoke(map);
            return true;
        }

        void StartHallStar()
        {
            // The atlas contains the clean scenery under the moving stone. The original
            // static map remains usable by itself when an older pack is installed.
            var tex = TryLoadExternalTexture("maps/stargod_star.png", false);
            if (tex == null || tex.width != 1040 || tex.height != 1045) return;
            starFrames = new Sprite[40];
            for (int i = 0; i < starFrames.Length; i++)
            {
                var rect = new Rect(i % 8 * 130 + 2, (4 - i / 8) * 209 + 2, 126, 205);
                starFrames[i] = Sprite.Create(tex, rect, new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
                runtimeOwned.Add(starFrames[i]);
            }
            hallStar = new GameObject("spStarGod").AddComponent<SpriteRenderer>();
            runtimeOwned.Add(hallStar.gameObject);
            hallStar.transform.SetParent(backgroundRenderer.transform, false);
            hallStar.transform.localPosition = new Vector3((793f - 960f) / 100f, (560f - 435.5f) / 100f);
            hallStar.sortingLayerID = backgroundRenderer.sortingLayerID;
            hallStar.sortingOrder = backgroundRenderer.sortingOrder + 1;
            hallStar.sprite = starFrames[0];
            starStart = Time.time;
        }

        void StartWorldNpcAtlas(string objName, string atlasBasePath, int sortingOffset = 2)
        {
            var tex = TryLoadExternalTexture(atlasBasePath + ".png", false);
            if (tex == null) return;
            string manifestPath = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                atlasBasePath + ".json");
            if (!File.Exists(manifestPath))
            {
                Debug.LogWarning($"[WorldMap] Missing {objName} atlas manifest: {manifestPath}");
                return;
            }
            WorldNpcAtlas atlas;
            try
            {
                atlas = JsonConvert.DeserializeObject<WorldNpcAtlas>(File.ReadAllText(manifestPath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldMap] Failed reading {objName} atlas manifest: {e.Message}");
                return;
            }
            if (atlas == null || atlas.Cells == null || atlas.Cells.Length == 0
                || atlas.Sequence == null || atlas.Sequence.Length == 0
                || atlas.CanvasWidth <= 0 || atlas.CanvasHeight <= 0) return;
            if (tex.width != atlas.AtlasWidth || tex.height != atlas.AtlasHeight)
            {
                Debug.LogWarning($"[WorldMap] {objName} atlas size mismatch: {tex.width}x{tex.height} vs manifest {atlas.AtlasWidth}x{atlas.AtlasHeight}");
                return;
            }
            if (atlas.Sequence.Any(i => i < 0 || i >= atlas.Cells.Length)) return;
            var frames = new Sprite[atlas.Cells.Length];
            for (int i = 0; i < frames.Length; i++)
            {
                var c = atlas.Cells[i];
                if (c.W <= 0 || c.H <= 0) return;
                // Each trimmed cell keeps the full canvas registration via its pivot.
                var pivot = new Vector2(
                    (atlas.CanvasWidth * 0.5f - c.Ox) / c.W,
                    1f - (atlas.CanvasHeight * 0.5f - c.Oy) / c.H);
                frames[i] = Sprite.Create(tex, new Rect(c.X, c.Y, c.W, c.H), pivot, 100f, 0, SpriteMeshType.FullRect);
                runtimeOwned.Add(frames[i]);
            }
            var sr = new GameObject(objName).AddComponent<SpriteRenderer>();
            runtimeOwned.Add(sr.gameObject);
            sr.transform.SetParent(backgroundRenderer.transform, false);
            sr.transform.localPosition = new Vector3(
                (atlas.StageCenterX - 960f) / 100f,
                (560f - atlas.StageCenterY) / 100f);
            sr.sortingLayerID = backgroundRenderer.sortingLayerID;
            sr.sortingOrder = backgroundRenderer.sortingOrder + sortingOffset;
            sr.sprite = frames[atlas.Sequence[0]];
            worldNpcAnims.Add(new WorldNpcAnim
            {
                renderer = sr,
                frames = frames,
                sequence = atlas.Sequence,
                fps = atlas.PlaybackFps > 0f ? atlas.PlaybackFps
                    : atlas.SourceFps > 0f ? atlas.SourceFps * 0.5f : 30f,
                start = Time.time
            });
        }

        void StartSceneEffects(string mapId)
        {
            string fxRoot = $"maps/fx/{mapId}";
            string manifestPath = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                "maps", "fx", mapId, "manifest.json");
            if (!File.Exists(manifestPath))
            {
                Debug.LogWarning($"[WorldMap] Missing scene fx manifest: {manifestPath}");
                return;
            }
            SceneFxManifest manifest;
            try
            {
                manifest = JsonConvert.DeserializeObject<SceneFxManifest>(File.ReadAllText(manifestPath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldMap] Failed reading scene fx manifest: {e.Message}");
                return;
            }
            if (manifest == null || manifest.Effects == null || manifest.Effects.Length == 0) return;

            var effects = manifest.Effects
                .Where(e => e != null && !string.IsNullOrEmpty(e.Atlas)
                    && (e.Kind == "placements" || (e.Frames != null && e.Frames.Length > 0)))
                .ToList();
            var bgEffects = effects.Where(e => e.Layer != "overlap").OrderBy(e => e.Depth).ToList();
            var overlapEffects = effects.Where(e => e.Layer == "overlap").OrderBy(e => e.Depth).ToList();

            float fxStart = Time.time;
            int bgBase = backgroundRenderer.sortingOrder + 1;
            for (int i = 0; i < bgEffects.Count; i++)
                SpawnSceneFx(mapId, fxRoot, bgEffects[i], bgBase + i, fxStart);
            int overlapBase = Mathf.Max(20, backgroundRenderer.sortingOrder) + 1;
            for (int i = 0; i < overlapEffects.Count; i++)
                SpawnSceneFx(mapId, fxRoot, overlapEffects[i], overlapBase + i, fxStart);
        }

        void SpawnSceneFx(string mapId, string fxRoot, SceneFxEffectDef def, int sortingOrder, float startTime)
        {
            if (def.Kind == "placements")
            {
                SpawnPlacementSparkles(mapId, fxRoot, def, sortingOrder, startTime);
                return;
            }
            var tex = TryLoadExternalTexture($"{fxRoot}/{def.Atlas}", false);
            if (tex == null) return;
            if (tex.width != def.AtlasWidth || tex.height != def.AtlasHeight)
            {
                Debug.LogWarning($"[WorldMap] Scene fx atlas size mismatch ({mapId}/{def.Id}): {tex.width}x{tex.height} vs {def.AtlasWidth}x{def.AtlasHeight}");
                return;
            }

            var frames = new Sprite[def.Frames.Length];
            var positions = new Vector3[def.Frames.Length];
            var spriteCache = new Dictionary<string, Sprite>();
            for (int i = 0; i < def.Frames.Length; i++)
            {
                var f = def.Frames[i];
                if (f == null || f.Empty || f.Rect == null || f.Rect.Length < 4
                    || f.Stage == null || f.Stage.Length < 2) continue;
                int x = f.Rect[0], yTop = f.Rect[1], w = f.Rect[2], h = f.Rect[3];
                if (w <= 0 || h <= 0) continue;
                string key = $"{x},{yTop},{w},{h}";
                if (!spriteCache.TryGetValue(key, out var sprite))
                {
                    sprite = Sprite.Create(tex, new Rect(x, tex.height - yTop - h, w, h),
                        new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
                    runtimeOwned.Add(sprite);
                    spriteCache[key] = sprite;
                }
                frames[i] = sprite;
                positions[i] = new Vector3(
                    (f.Stage[0] + w * 0.5f - 960f + def.OffsetX) / 100f,
                    (560f - f.Stage[1] - h * 0.5f - def.OffsetY) / 100f);
            }

            var sr = new GameObject($"fx_{def.Id}").AddComponent<SpriteRenderer>();
            runtimeOwned.Add(sr.gameObject);
            sr.transform.SetParent(backgroundRenderer.transform, false);
            sr.sortingLayerID = backgroundRenderer.sortingLayerID;
            sr.sortingOrder = sortingOrder;
            if (def.BlendMode == "add")
            {
                var mat = GetAdditiveFxMaterial();
                if (mat != null) sr.sharedMaterial = mat;
            }
            float stride = def.Stride > 0.01f ? def.Stride : 1f;
            var anim = new SceneFxAnim
            {
                renderer = sr,
                frames = frames,
                positions = positions,
                fps = SceneFxHostFps / stride,
                loop = def.Loop,
                start = startTime
            };
            // Button states default to the up frame until an interaction selects another state.
            if (def.Mode != "states") sceneFxAnims.Add(anim);
            ApplySceneFxFrame(anim, 0);
        }

        void SpawnPlacementSparkles(string mapId, string fxRoot, SceneFxEffectDef def, int sortingOrder, float startTime)
        {
            if (string.IsNullOrEmpty(def.Data)) return;
            string dataPath = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                "maps", "fx", mapId, def.Data);
            if (!File.Exists(dataPath))
            {
                Debug.LogWarning($"[WorldMap] Missing scene fx placement data: {dataPath}");
                return;
            }
            SceneSparkleData data;
            try
            {
                data = JsonConvert.DeserializeObject<SceneSparkleData>(File.ReadAllText(dataPath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldMap] Failed reading scene fx placement data: {e.Message}");
                return;
            }
            if (data == null || data.Frames == null || data.Frames.Length == 0) return;

            string texName = string.IsNullOrEmpty(data.Texture) ? def.Atlas : data.Texture;
            var tex = TryLoadExternalTexture($"{fxRoot}/{texName}", false);
            if (tex == null) return;
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
            runtimeOwned.Add(sprite);

            int maxStars = data.Frames.Max(f => f == null ? 0 : f.Length / 5);
            var mat = def.BlendMode == "add" ? GetAdditiveFxMaterial() : null;
            var renderers = new SpriteRenderer[maxStars];
            for (int i = 0; i < maxStars; i++)
            {
                var sr = new GameObject($"fx_{def.Id}_{i}").AddComponent<SpriteRenderer>();
                runtimeOwned.Add(sr.gameObject);
                sr.transform.SetParent(backgroundRenderer.transform, false);
                sr.sortingLayerID = backgroundRenderer.sortingLayerID;
                sr.sortingOrder = sortingOrder;
                sr.sprite = sprite;
                if (mat != null) sr.sharedMaterial = mat;
                sr.enabled = false;
                renderers[i] = sr;
            }
            var anim = new SceneSparkleAnim
            {
                renderers = renderers,
                frames = data.Frames,
                start = startTime
            };
            sceneSparkleAnims.Add(anim);
            ApplySparkleFrame(anim, 0);
        }

        void ApplySparkleFrame(SceneSparkleAnim anim, int index)
        {
            anim.lastIndex = index;
            var values = anim.frames[index];
            int count = values == null ? 0 : values.Length / 5;
            for (int i = 0; i < anim.renderers.Length; i++)
            {
                var sr = anim.renderers[i];
                if (i >= count)
                {
                    if (sr.enabled) sr.enabled = false;
                    continue;
                }
                int o = i * 5;
                sr.enabled = true;
                var tr = sr.transform;
                tr.localPosition = new Vector3(values[o], values[o + 1], 0f);
                tr.localRotation = Quaternion.Euler(0f, 0f, values[o + 2]);
                tr.localScale = new Vector3(values[o + 3], values[o + 4], 1f);
            }
        }

        Material GetAdditiveFxMaterial()
        {
            if (additiveFxMaterial != null) return additiveFxMaterial;
            var shader = Resources.Load<Shader>("Shaders/SpriteAdditive");
            if (shader == null)
            {
                Debug.LogWarning("[WorldMap] Missing additive scene fx shader (Resources/Shaders/SpriteAdditive)");
                return null;
            }
            additiveFxMaterial = new Material(shader) { name = "SceneFxAdditive" };
            runtimeOwned.Add(additiveFxMaterial);
            return additiveFxMaterial;
        }

        void ApplySceneFxFrame(SceneFxAnim anim, int index)
        {
            anim.lastIndex = index;
            var sprite = anim.frames[index];
            if (sprite == null)
            {
                anim.renderer.enabled = false;
                return;
            }
            anim.renderer.enabled = true;
            anim.renderer.sprite = sprite;
            anim.renderer.transform.localPosition = anim.positions[index];
        }

        void Update()
        {
            if (hallStar != null)
            {
                int index = Mathf.FloorToInt((Time.time - starStart) * 25f) % starFrames.Length;
                if (hallStar.sprite != starFrames[index]) hallStar.sprite = starFrames[index];
            }
            foreach (var npc in worldNpcAnims)
            {
                int index = Mathf.FloorToInt((Time.time - npc.start) * npc.fps) % npc.sequence.Length;
                var frame = npc.frames[npc.sequence[index]];
                if (npc.renderer.sprite != frame) npc.renderer.sprite = frame;
            }
            for (int i = 0; i < sceneFxAnims.Count; i++)
            {
                var anim = sceneFxAnims[i];
                int count = anim.frames.Length;
                if (count == 0) continue;
                int idx = Mathf.FloorToInt((Time.time - anim.start) * anim.fps);
                idx = anim.loop ? ((idx % count) + count) % count : Mathf.Clamp(idx, 0, count - 1);
                if (idx != anim.lastIndex) ApplySceneFxFrame(anim, idx);
            }
            for (int i = 0; i < sceneSparkleAnims.Count; i++)
            {
                var anim = sceneSparkleAnims[i];
                int count = anim.frames.Length;
                if (count == 0) continue;
                int idx = Mathf.FloorToInt((Time.time - anim.start) * SceneFxHostFps) % count;
                if (idx != anim.lastIndex) ApplySparkleFrame(anim, idx);
            }
        }

        Texture2D TryLoadExternalTexture(string relativePath, bool readable)
        {
            if (string.IsNullOrWhiteSpace(relativePath)) return null;
            string fullPath = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath))
            {
                Debug.LogWarning($"[WorldMap] Missing external scene file: {fullPath}");
                return null;
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(fullPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, !readable))
                {
                    Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = readable ? FilterMode.Point : FilterMode.Bilinear;
                runtimeOwned.Add(tex);
                return tex;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldMap] Failed loading '{fullPath}': {e.Message}");
                return null;
            }
        }

        void ReleaseRuntimeAssets()
        {
            if (hallStar != null) hallStar.enabled = false;
            hallStar = null;
            starFrames = null;
            foreach (var npc in worldNpcAnims)
                if (npc.renderer != null) npc.renderer.enabled = false;
            worldNpcAnims.Clear();
            foreach (var anim in sceneFxAnims)
                if (anim.renderer != null) anim.renderer.enabled = false;
            sceneFxAnims.Clear();
            foreach (var anim in sceneSparkleAnims)
                foreach (var sr in anim.renderers)
                    if (sr != null) sr.enabled = false;
            sceneSparkleAnims.Clear();
            additiveFxMaterial = null;
            for (int i = runtimeOwned.Count - 1; i >= 0; i--)
                if (runtimeOwned[i] != null) Destroy(runtimeOwned[i]);
            runtimeOwned.Clear();
        }
    }
}
