using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json;
using UnityEngine;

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

        public event Action<WorldMapDef> OnMapChanged;
        public event Action<string, string> OnLockedInteraction;

        sealed class HallLongDiAtlas
        {
            [JsonProperty("atlasWidth")] public int AtlasWidth { get; set; }
            [JsonProperty("atlasHeight")] public int AtlasHeight { get; set; }
            [JsonProperty("canvasWidth")] public int CanvasWidth { get; set; }
            [JsonProperty("canvasHeight")] public int CanvasHeight { get; set; }
            [JsonProperty("sourceFps")] public float SourceFps { get; set; }
            [JsonProperty("playbackFps")] public float PlaybackFps { get; set; }
            [JsonProperty("stageCenterX")] public float StageCenterX { get; set; }
            [JsonProperty("stageCenterY")] public float StageCenterY { get; set; }
            [JsonProperty("cells")] public HallLongDiCell[] Cells { get; set; }
            [JsonProperty("sequence")] public int[] Sequence { get; set; }
        }

        sealed class HallLongDiCell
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
            [JsonProperty("atlas")] public string Atlas { get; set; }
            [JsonProperty("atlasWidth")] public int AtlasWidth { get; set; }
            [JsonProperty("atlasHeight")] public int AtlasHeight { get; set; }
            [JsonProperty("fps")] public float Fps { get; set; }
            [JsonProperty("layer")] public string Layer { get; set; }
            [JsonProperty("depth")] public int Depth { get; set; }
            [JsonProperty("loop")] public bool Loop { get; set; }
            [JsonProperty("frames")] public SceneFxFrameDef[] Frames { get; set; }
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

        readonly List<UnityEngine.Object> runtimeOwned = new();
        readonly List<SceneFxAnim> sceneFxAnims = new();
        SpriteRenderer hallStar;
        Sprite[] starFrames;
        float starStart;
        SpriteRenderer hallLongDi;
        Sprite[] longDiFrames;
        int[] longDiSequence;
        float longDiFps = 30f;
        float longDiStart;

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
            ReleaseRuntimeAssets();
        }

        public bool LoadMap(string mapId)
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
                    StartHallLongDi();
                }
                else if (map.Id == "starlight_avenue")
                {
                    StartSceneEffects("starlight_avenue");
                }
            }

            Texture2D obsTex = TryLoadExternalTexture(map.ObsAsset, true);
            if (player != null)
                player.PlaceInScene(new Vector2(map.SpawnX, map.SpawnY), obsTex);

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

        void StartHallLongDi()
        {
            var tex = TryLoadExternalTexture("maps/stargod_longdi.png", false);
            if (tex == null) return;
            string manifestPath = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                "maps", "stargod_longdi.json");
            if (!File.Exists(manifestPath))
            {
                Debug.LogWarning($"[WorldMap] Missing Long Di atlas manifest: {manifestPath}");
                return;
            }
            HallLongDiAtlas atlas;
            try
            {
                atlas = JsonConvert.DeserializeObject<HallLongDiAtlas>(File.ReadAllText(manifestPath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldMap] Failed reading Long Di atlas manifest: {e.Message}");
                return;
            }
            if (atlas == null || atlas.Cells == null || atlas.Cells.Length == 0
                || atlas.Sequence == null || atlas.Sequence.Length == 0
                || atlas.CanvasWidth <= 0 || atlas.CanvasHeight <= 0) return;
            if (tex.width != atlas.AtlasWidth || tex.height != atlas.AtlasHeight)
            {
                Debug.LogWarning($"[WorldMap] Long Di atlas size mismatch: {tex.width}x{tex.height} vs manifest {atlas.AtlasWidth}x{atlas.AtlasHeight}");
                return;
            }
            longDiFrames = new Sprite[atlas.Cells.Length];
            for (int i = 0; i < longDiFrames.Length; i++)
            {
                var c = atlas.Cells[i];
                if (c.W <= 0 || c.H <= 0) return;
                // Each trimmed cell keeps the full 312x542 canvas registration via its pivot.
                var pivot = new Vector2(
                    (atlas.CanvasWidth * 0.5f - c.Ox) / c.W,
                    1f - (atlas.CanvasHeight * 0.5f - c.Oy) / c.H);
                longDiFrames[i] = Sprite.Create(tex, new Rect(c.X, c.Y, c.W, c.H), pivot, 100f, 0, SpriteMeshType.FullRect);
                runtimeOwned.Add(longDiFrames[i]);
            }
            longDiSequence = atlas.Sequence;
            longDiFps = atlas.PlaybackFps > 0f ? atlas.PlaybackFps
                : atlas.SourceFps > 0f ? atlas.SourceFps * 0.5f : 30f;
            hallLongDi = new GameObject("npcLongDi").AddComponent<SpriteRenderer>();
            runtimeOwned.Add(hallLongDi.gameObject);
            hallLongDi.transform.SetParent(backgroundRenderer.transform, false);
            hallLongDi.transform.localPosition = new Vector3(
                (atlas.StageCenterX - 960f) / 100f,
                (560f - atlas.StageCenterY) / 100f);
            hallLongDi.sortingLayerID = backgroundRenderer.sortingLayerID;
            hallLongDi.sortingOrder = backgroundRenderer.sortingOrder + 2;
            hallLongDi.sprite = longDiFrames[longDiSequence[0]];
            longDiStart = Time.time;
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
                .Where(e => e != null && e.Frames != null && e.Frames.Length > 0 && !string.IsNullOrEmpty(e.Atlas))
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
                    (f.Stage[0] + w * 0.5f - 960f) / 100f,
                    (560f - f.Stage[1] - h * 0.5f) / 100f);
            }

            var sr = new GameObject($"fx_{def.Id}").AddComponent<SpriteRenderer>();
            runtimeOwned.Add(sr.gameObject);
            sr.transform.SetParent(backgroundRenderer.transform, false);
            sr.sortingLayerID = backgroundRenderer.sortingLayerID;
            sr.sortingOrder = sortingOrder;
            var anim = new SceneFxAnim
            {
                renderer = sr,
                frames = frames,
                positions = positions,
                fps = def.Fps > 0f ? def.Fps : 30f,
                loop = def.Loop,
                start = startTime
            };
            sceneFxAnims.Add(anim);
            ApplySceneFxFrame(anim, 0);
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
            if (hallLongDi != null && longDiFrames != null && longDiFrames.Length > 0
                && longDiSequence != null && longDiSequence.Length > 0)
            {
                int sourceFrame = Mathf.FloorToInt((Time.time - longDiStart) * longDiFps) % longDiSequence.Length;
                int cell = longDiSequence[sourceFrame];
                if (cell >= 0 && cell < longDiFrames.Length)
                {
                    var frame = longDiFrames[cell];
                    if (hallLongDi.sprite != frame) hallLongDi.sprite = frame;
                }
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
            if (hallLongDi != null) hallLongDi.enabled = false;
            hallLongDi = null;
            longDiFrames = null;
            longDiSequence = null;
            foreach (var anim in sceneFxAnims)
                if (anim.renderer != null) anim.renderer.enabled = false;
            sceneFxAnims.Clear();
            for (int i = runtimeOwned.Count - 1; i >= 0; i--)
                if (runtimeOwned[i] != null) Destroy(runtimeOwned[i]);
            runtimeOwned.Clear();
        }
    }
}
