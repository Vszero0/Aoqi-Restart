using System;
using System.Collections.Generic;
using System.IO;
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

        readonly List<UnityEngine.Object> runtimeOwned = new();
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
            for (int i = runtimeOwned.Count - 1; i >= 0; i--)
                if (runtimeOwned[i] != null) Destroy(runtimeOwned[i]);
            runtimeOwned.Clear();
        }
    }
}
