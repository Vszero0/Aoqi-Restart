using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aoqi.Runtime.World
{
    /// <summary>
    /// 1:1 Official Flash Wild Pet Engine (faithful to pet/wildpetservice.swf + pet/wildpetservice_res.swf + skin/a02XXXX.swf):
    /// - Spawns official Windbell Crossing wild pets (10 一叶兽, 25 粉嘟嘟, 137 牙牙罐, 119 小果宝[rare]) + 28 小土猪 on live WorldScene maps.
    /// - Plays official Flash appear VFX (McWildPet 12f smoke / McRarePet 12f sky beam), revealing the pet at frame 4 ("pet").
    /// - Uses official 12-frame 4-direction ScenePetAvatar sheets (ExternalData/packs/base/ui/wildpet/scene_pets/scenepet_{id}.png):
    ///   even frames = front-facing (F0 idle, F2/4/6/8/10 walk), odd frames = back-facing (F1 idle, F3/5/7/9/11 walk), mirrored via flipX for right directions!
    ///   Gracefully falls back to units/{id}/actions_atlas.png idle clip for custom pets without a scenepet_{id}.png sheet.
    /// - Hovering replaces the mouse cursor with the official orange boxing glove (exact WildCapturePanelController / CollectionPreview logic!)
    ///   and shows a high-contrast dark rounded nameplate with warm gold #FFDF78 text ("小土猪 Lv.10").
    /// - Clicking walks the player to the wild pet (CatchPetStrategy), then launches BattleSandbox with AllowCapture=true.
    /// </summary>
    public sealed class WorldWildPetManager : MonoBehaviour
    {
        public static WorldWildPetManager Instance { get; private set; }

        const float StageW = 1920f;
        const float StageH = 1120f;
        const float MinFootY = -4.55f;
        const float MaxFootY = 4.60f;
        const float RoamRadius = 1.00f;       // official WildPetGenerator.RADIUS = 50px @ 1x (100px @ 2x)
        const float RoamSpeed = 0.88f;        // official Movable.DEFAULT_WALK_SPEED(110) * MOVE_SPEED(0.4) = 44px/s @ 1x (88px/s @ 2x)
        const float EngageDistance = 1.35f;   // trigger battle when player walks up to pet
        const float ScenePetWalkFps = 8f;     // official SkinInfoForStandMoviePet: delay=2 on 24fps = 8fps
        const float ScenePetIdleFps = 3f;     // official ScenePetAvatar: standMovie="4444444455555555" (8 ticks/frame @ 24fps = 3fps)

        static readonly int[] DefaultFrontWalkFrames = { 0, 4, 6, 8 };
        static readonly int[] DefaultBackWalkFrames = { 1, 5, 7, 9 };
        static readonly int[] DefaultFrontIdleFrames = { 2, 10 };
        static readonly int[] DefaultBackIdleFrames = { 3, 11 };

        readonly List<WildPetActor> activeActors = new();
        readonly List<UnityEngine.Object> ownedAssets = new();
        readonly Dictionary<string, VfxClip> vfxClips = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, ScenePet12Frames> scenePetCache = new();
        readonly Dictionary<int, UnitIdleClip> fallbackClipCache = new();

        WildEncounterCatalog wildCatalog;
        JObject scenePetsManifest;
        WorldMapController mapCtrl;
        WorldPlayerController playerCtrl;
        TMP_FontAsset worldFont;
        Texture2D activeObsTex;
        Sprite cachedShadowSprite;
        Sprite cachedNameplateBg;
        Transform actorsRoot;

        Canvas fistCursorCanvas;
        RectTransform fistCursorCanvasRect;
        Image fistCursorImage;
        Vector2 fightIconNativeSize = new Vector2(58f, 55f);
        float fistAnimTimer;
        bool fistCursorVisible;

        WildHabitatDef activeHabitat;
        WildPetActor hoveredActor;
        WildPetActor chasingActor;
        bool launchingBattle;
        string lastLoadedMapId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            var go = new GameObject("WorldWildPetManager");
            DontDestroyOnLoad(go);
            go.AddComponent<WorldWildPetManager>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            LoadWildCatalog();
            LoadOfficialWildPetAssets();

            SceneManager.sceneLoaded += OnSceneLoaded;
            StartCoroutine(AttachNextFrame(SceneManager.GetActiveScene()));
        }

        void OnDisable() => RestoreCursor();

        void OnApplicationFocus(bool focused)
        {
            if (!focused) RestoreCursor();
        }

        void OnDestroy()
        {
            RestoreCursor();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            DetachFromMapController();
            ClearActors();
            ClearOwnedAssets();
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            StartCoroutine(AttachNextFrame(scene));
        }

        IEnumerator AttachNextFrame(Scene scene)
        {
            yield return null;
            AttachToScene(scene);
        }

        void AttachToScene(Scene scene)
        {
            RestoreCursor();
            DetachFromMapController();
            ClearActors();
            lastLoadedMapId = null;
            launchingBattle = false;

            if (!scene.IsValid() || scene.name != GameFlowManager.WorldSceneName)
                return;

            mapCtrl = FindObjectOfType<WorldMapController>(true);
            playerCtrl = FindObjectOfType<WorldPlayerController>(true);
            if (mapCtrl == null) return;

            ResolveWorldFont();
            mapCtrl.OnMapChanged += HandleMapChanged;

            if (mapCtrl.CurrentMap != null)
                HandleMapChanged(mapCtrl.CurrentMap);
        }

        void DetachFromMapController()
        {
            if (mapCtrl != null)
                mapCtrl.OnMapChanged -= HandleMapChanged;
            mapCtrl = null;
            playerCtrl = null;
        }

        void ResolveWorldFont()
        {
            if (worldFont != null) return;
            var anyTmp = FindObjectOfType<TMP_Text>(true);
            if (anyTmp != null && anyTmp.font != null)
                worldFont = anyTmp.font;
        }

        void LoadWildCatalog()
        {
            string path = Path.Combine(Application.dataPath, "_Project", "Configs", "wild-encounters.json");
            if (!File.Exists(path)) return;
            try
            {
                wildCatalog = CollectionService.ParseWildHabitats(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldWildPet] Failed to parse wild-encounters.json: {e.Message}");
            }
        }

        void LoadOfficialWildPetAssets()
        {
            string baseDir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "wildpet");

            // 1. Load scenepets_manifest.json (official 12-frame 4-dir walking sheets from skin/a02XXXX.swf!)
            string spManPath = Path.Combine(baseDir, "scenepets_manifest.json");
            if (File.Exists(spManPath))
            {
                try { scenePetsManifest = JObject.Parse(File.ReadAllText(spManPath)); }
                catch (Exception e) { Debug.LogWarning($"[WorldWildPet] Failed to parse scenepets_manifest.json: {e.Message}"); }
            }

            // 2. Load official VFX sheets (appear_normal, appear_rare, disappear, fight_icon)
            string manifestPath = Path.Combine(baseDir, "wildpet_vfx_manifest.json");
            if (!File.Exists(manifestPath)) return;

            try
            {
                var doc = JObject.Parse(File.ReadAllText(manifestPath));
                var effects = doc["effects"] as JObject;
                if (effects == null) return;

                foreach (var prop in effects.Properties())
                {
                    var obj = prop.Value as JObject;
                    if (obj == null) continue;
                    string file = obj.Value<string>("file");
                    int fc = obj.Value<int>("frameCount");
                    int cw = obj.Value<int>("cellW");
                    int ch = obj.Value<int>("cellH");
                    float fps = Mathf.Max(10f, obj.Value<float>("fps"));
                    int reveal = obj.Value<int>("revealFrame");

                    string full = Path.Combine(baseDir, file);
                    if (!File.Exists(full) || fc <= 0 || cw <= 0 || ch <= 0) continue;

                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!tex.LoadImage(File.ReadAllBytes(full), true))
                    {
                        Destroy(tex);
                        continue;
                    }
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Bilinear;
                    ownedAssets.Add(tex);

                    if (prop.Name == "fight_icon")
                        fightIconNativeSize = new Vector2(cw, ch);

                    Vector2 pivot = prop.Name == "appear_rare"
                        ? new Vector2(0.5f, 0.08f)
                        : (prop.Name == "fight_icon" ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 0.45f));
                    var frames = new Sprite[fc];
                    for (int i = 0; i < fc; i++)
                    {
                        var sp = Sprite.Create(tex, new Rect(i * cw, 0, cw, ch), pivot, 100f);
                        ownedAssets.Add(sp);
                        frames[i] = sp;
                    }
                    vfxClips[prop.Name] = new VfxClip
                    {
                        Frames = frames,
                        Fps = fps,
                        RevealFrame = Mathf.Clamp(reveal, 0, fc - 1)
                    };
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldWildPet] Failed to load wildpet VFX manifest: {e.Message}");
            }
        }

        void EnsureFistCursorUi()
        {
            if (fistCursorImage != null && fistCursorCanvasRect != null) return;

            var canvasGo = new GameObject("WildPetFistCursorCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);

            fistCursorCanvas = canvasGo.GetComponent<Canvas>();
            fistCursorCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            fistCursorCanvas.sortingOrder = 999;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(StageW, StageH);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            fistCursorCanvasRect = canvasGo.GetComponent<RectTransform>();

            var imgGo = new GameObject("FistCursorImage", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(canvasGo.transform, false);
            var imgRt = imgGo.GetComponent<RectTransform>();
            imgRt.anchorMin = new Vector2(0.5f, 0.5f);
            imgRt.anchorMax = new Vector2(0.5f, 0.5f);
            imgRt.pivot = new Vector2(0.5f, 0.5f);
            imgRt.sizeDelta = fightIconNativeSize; // exact 1:1 official Flash FightIcon size (29x27 @1x == 58x55 @1920x1120)

            fistCursorImage = imgGo.GetComponent<Image>();
            fistCursorImage.raycastTarget = false;
            fistCursorImage.preserveAspect = true;
            imgGo.SetActive(false);
        }

        void UpdateFistCursorPositionAndFrame(float dt)
        {
            if (!fistCursorVisible) return;
            if (fistCursorImage == null || fistCursorCanvasRect == null ||
                !vfxClips.TryGetValue("fight_icon", out var clip) || clip.Frames == null || clip.Frames.Length == 0)
            {
                RestoreCursor();
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                fistCursorCanvasRect, Input.mousePosition, null, out Vector2 localPt))
            {
                fistCursorImage.rectTransform.anchoredPosition = localPt;
            }

            fistAnimTimer += dt * clip.Fps;
            int idx = Mathf.FloorToInt(fistAnimTimer) % clip.Frames.Length;
            fistCursorImage.sprite = clip.Frames[idx];
        }

        void HandleMapChanged(WorldMapDef map)
        {
            if (map == null) return;
            if (map.Id == lastLoadedMapId && activeActors.Count > 0) return;
            lastLoadedMapId = map.Id;

            RestoreCursor();
            StopAllCoroutines();
            ClearActors();
            launchingBattle = false;

            activeHabitat = FindHabitatForMap(map);
            if (activeHabitat == null || activeHabitat.Encounters == null || activeHabitat.Encounters.Count == 0)
                return;

            LoadObsTexture(map.ObsAsset);
            EnsureActorsRoot();
            StartCoroutine(SpawnHabitatPetsRoutine(activeHabitat));
        }

        WildHabitatDef FindHabitatForMap(WorldMapDef map)
        {
            if (wildCatalog?.Habitats == null || map == null) return null;
            string mapId = map.Id ?? "";
            string mapBgFile = Path.GetFileNameWithoutExtension(map.BgAsset ?? "");

            foreach (var h in wildCatalog.Habitats)
            {
                if (h == null) continue;
                if (string.Equals(mapId, "windbellcrossing", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(h.Id, "habitat_forest", StringComparison.OrdinalIgnoreCase))
                    return h;
                if (!string.IsNullOrEmpty(mapId) &&
                    string.Equals(h.Id, "habitat_" + mapId, StringComparison.OrdinalIgnoreCase))
                    return h;

                string habBgFile = Path.GetFileNameWithoutExtension(h.MapBgAsset ?? "");
                if (!string.IsNullOrEmpty(habBgFile) &&
                    !string.Equals(habBgFile, "plate", StringComparison.OrdinalIgnoreCase) &&
                    (string.Equals(habBgFile, mapId, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(habBgFile, mapBgFile, StringComparison.OrdinalIgnoreCase)))
                    return h;
            }
            return null;
        }

        void LoadObsTexture(string obsAsset)
        {
            if (activeObsTex != null)
            {
                Destroy(activeObsTex);
                activeObsTex = null;
            }
            if (string.IsNullOrEmpty(obsAsset)) return;
            string full = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), obsAsset.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return;

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (tex.LoadImage(File.ReadAllBytes(full), false))
                activeObsTex = tex;
            else
                Destroy(tex);
        }

        void EnsureActorsRoot()
        {
            if (actorsRoot != null) return;
            var go = new GameObject("WorldWildPetsRoot");
            actorsRoot = go.transform;
        }

        IEnumerator SpawnHabitatPetsRoutine(WildHabitatDef habitat)
        {
            yield return new WaitForSeconds(0.28f);

            for (int i = 0; i < habitat.Encounters.Count; i++)
            {
                var enc = habitat.Encounters[i];
                if (enc == null) continue;
                SpawnOneWildPet(enc, i);
                yield return new WaitForSeconds(0.14f);
            }
        }

        void SpawnOneWildPet(WildEncounterEntry enc, int index)
        {
            EnsureActorsRoot();
            Vector2 preferredWorld = StageToWorld(enc.SpawnX, enc.SpawnY);
            Vector2 spawnWorld = SnapToWalkable(preferredWorld);
            int level = (enc.MinLevel + enc.MaxLevel) / 2;

            var officialSheet = GetOrLoadScenePet12Frames(enc.UnitId);
            var fallbackClip = officialSheet == null ? GetOrLoadFallbackUnitClip(enc.UnitId) : null;

            var rootGo = new GameObject($"WildPet_{enc.Id}_{index}");
            rootGo.transform.SetParent(actorsRoot, false);
            rootGo.transform.position = new Vector3(spawnWorld.x, spawnWorld.y, 0f);

            // Official mmo.play_res.Shadow (64x32 @ 2x) directly under feet (+4px X matching ShadowSymbolHelper.as!)
            var shadowGo = new GameObject("Shadow", typeof(SpriteRenderer));
            shadowGo.transform.SetParent(rootGo.transform, false);
            shadowGo.transform.localPosition = new Vector3(0.04f, 0f, 0f);
            shadowGo.transform.localScale = Vector3.one;
            var shadowSr = shadowGo.GetComponent<SpriteRenderer>();
            shadowSr.sprite = GetOrCreateShadowSprite();
            shadowSr.sortingOrder = WorldDepthSort.EntityShadowOrder(spawnWorld.y);

            // Pet animated visual child
            var visGo = new GameObject("Visual", typeof(SpriteRenderer));
            visGo.transform.SetParent(rootGo.transform, false);
            var petSr = visGo.GetComponent<SpriteRenderer>();
            petSr.sortingOrder = WorldDepthSort.EntityOrder(spawnWorld.y);
            float visualHeightUnits = 0.85f;
            if (officialSheet != null && officialSheet.Frames.Length >= 12)
            {
                int firstIdle = officialSheet.FrontIdleFrames.Length > 0 ? officialSheet.FrontIdleFrames[0] : 2;
                petSr.sprite = officialSheet.Frames[firstIdle];
                // Official 12-frame SWF images are at 1x (960x560 stage) -> exact 2.0x scale on our 1920x1120 stage!
                visGo.transform.localScale = new Vector3(2.0f, 2.0f, 1f);
                visualHeightUnits = (officialSheet.CellH * 2.0f) / 100f;
            }
            else if (fallbackClip != null && fallbackClip.Frames.Length > 0)
            {
                petSr.sprite = fallbackClip.Frames[0];
                float targetH = enc.IsRare ? 1.15f : 0.98f;
                float sc = Mathf.Clamp(targetH / Mathf.Max(0.4f, fallbackClip.MaxHeightUnits), 0.50f, 1.0f);
                visGo.transform.localScale = new Vector3(sc, sc, 1f);
                visualHeightUnits = targetH;
            }

            // High-contrast dark rounded nameplate + warm gold #FFDF78 text (matching WildCapturePanelController / PetTitle!)
            string displayLabel = enc.IsRare ? $"★ {enc.Name} Lv.{level}" : $"{enc.Name} Lv.{level}";
            var nameplateGo = new GameObject("HoverNameplate");
            nameplateGo.transform.SetParent(rootGo.transform, false);
            nameplateGo.transform.localPosition = new Vector3(0f, visualHeightUnits + 0.36f, 0f);

            var plateBgGo = new GameObject("PlateBg", typeof(SpriteRenderer));
            plateBgGo.transform.SetParent(nameplateGo.transform, false);
            var plateBgSr = plateBgGo.GetComponent<SpriteRenderer>();
            plateBgSr.sprite = GetOrCreateNameplateBgSprite();
            plateBgSr.sortingOrder = WorldDepthSort.TopLabelOrder;
            float plateW = Mathf.Max(1.65f, displayLabel.Length * 0.21f + 0.38f);
            plateBgGo.transform.localScale = new Vector3(plateW / 1.92f, 0.38f / 0.44f, 1f);

            var labelGo = new GameObject("PlateText");
            labelGo.transform.SetParent(nameplateGo.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 0f, -0.01f);
            var labelTmp = labelGo.AddComponent<TextMeshPro>();
            if (worldFont != null) labelTmp.font = worldFont;
            labelTmp.text = displayLabel;
            labelTmp.fontSize = 2.35f;
            labelTmp.alignment = TextAlignmentOptions.Center;
            labelTmp.color = new Color32(0xFF, 0xDF, 0x78, 0xFF); // exact CollectionPreview warm gold #FFDF78!
            labelTmp.outlineWidth = 0.16f;
            labelTmp.outlineColor = new Color32(10, 16, 28, 255);
            labelTmp.sortingOrder = WorldDepthSort.TopLabelOrder + 1;
            nameplateGo.SetActive(false);

            var actor = new WildPetActor
            {
                Encounter = enc,
                Level = level,
                Root = rootGo.transform,
                Visual = visGo.transform,
                BaseVisualScale = visGo.transform.localScale,
                PetSr = petSr,
                ShadowSr = shadowSr,
                NameplateGo = nameplateGo,
                OfficialSheet = officialSheet,
                FallbackClip = fallbackClip,
                AnchorPos = spawnWorld,
                CurrentPos = spawnWorld,
                RoamTarget = spawnWorld,
                IdleWaitTimer = UnityEngine.Random.Range(1.8f, 4.4f),
                IdleAnimTimer = UnityEngine.Random.Range(0f, 2f),
                FacingBack = false,
                FacingRight = UnityEngine.Random.value > 0.5f,
                IsRevealed = false,
            };
            petSr.flipX = actor.FacingRight;

            visGo.SetActive(false);
            shadowGo.SetActive(false);
            activeActors.Add(actor);

            string vfxKey = enc.IsRare ? "appear_rare" : "appear_normal";
            if (vfxClips.TryGetValue(vfxKey, out var appearClip))
                StartCoroutine(PlayAppearVfxRoutine(actor, appearClip));
            else
                RevealActor(actor);
        }

        IEnumerator PlayAppearVfxRoutine(WildPetActor actor, VfxClip clip)
        {
            if (actor == null || actor.Root == null) yield break;

            var vfxGo = new GameObject("AppearVfx", typeof(SpriteRenderer));
            vfxGo.transform.SetParent(actorsRoot, false);
            vfxGo.transform.position = new Vector3(actor.CurrentPos.x, actor.CurrentPos.y + 0.30f, 0f);
            var sr = vfxGo.GetComponent<SpriteRenderer>();
            sr.sortingOrder = WorldDepthSort.EntityOrder(actor.CurrentPos.y) + 2;

            float frameDur = 1f / clip.Fps;
            for (int i = 0; i < clip.Frames.Length; i++)
            {
                if (actor.Root == null)
                {
                    Destroy(vfxGo);
                    yield break;
                }
                sr.sprite = clip.Frames[i];
                if (i == clip.RevealFrame && !actor.IsRevealed)
                    RevealActor(actor);
                yield return new WaitForSeconds(frameDur);
            }

            if (!actor.IsRevealed && actor.Root != null)
                RevealActor(actor);
            Destroy(vfxGo);
        }

        static void RevealActor(WildPetActor actor)
        {
            if (actor == null || actor.Root == null) return;
            actor.IsRevealed = true;
            actor.Visual.gameObject.SetActive(true);
            actor.ShadowSr.gameObject.SetActive(true);
        }

        void Update()
        {
            if (activeActors.Count == 0 || launchingBattle) return;

            float dt = Time.deltaTime;
            UpdateActors(dt);
            UpdateChaseArrival();
        }

        void LateUpdate()
        {
            if (activeActors.Count == 0 || launchingBattle)
            {
                if (fistCursorVisible) RestoreCursor();
                return;
            }
            UpdateMouseHoverAndClick();
            UpdateFistCursorPositionAndFrame(Time.unscaledDeltaTime);
        }

        void UpdateMouseHoverAndClick()
        {
            if (!Application.isFocused || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
            {
                SetHovered(null);
                return;
            }
            if (playerCtrl == null || playerCtrl.IsAimingMagic)
            {
                SetHovered(null);
                return;
            }
            var cam = Camera.main;
            if (cam == null) return;

            Vector3 mw = cam.ScreenToWorldPoint(Input.mousePosition);
            Vector2 m2 = new Vector2(mw.x, mw.y);

            WildPetActor best = null;
            float bestDist = 0.85f;
            for (int i = 0; i < activeActors.Count; i++)
            {
                var a = activeActors[i];
                if (!a.IsRevealed || a.Root == null) continue;
                Vector2 center = a.CurrentPos + new Vector2(0f, 0.44f);
                float d = Vector2.Distance(m2, center);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = a;
                }
            }

            SetHovered(best);

            if (Input.GetMouseButtonDown(0))
            {
                if (best != null)
                {
                    if (!HasHealthyBattlePet(out var qiqiTip))
                    {
                        chasingActor = null;
                        NotifyViaQiqi(qiqiTip);
                        return;
                    }

                    chasingActor = best;
                    chasingActor.IsWalking = false;
                    chasingActor.IdleWaitTimer = 3.0f;
                    playerCtrl.MoveToAndArrive(chasingActor.CurrentPos, () =>
                    {
                        if (chasingActor == best && !launchingBattle)
                            LaunchWildBattle(best);
                    });
                }
                else if (chasingActor != null)
                {
                    chasingActor = null;
                }
            }
        }

        void SetHovered(WildPetActor next)
        {
            if (hoveredActor == next) return;
            if (hoveredActor != null && hoveredActor.Root != null)
            {
                hoveredActor.NameplateGo.SetActive(false);
                hoveredActor.IsHovered = false;
            }
            hoveredActor = next;
            if (hoveredActor != null && hoveredActor.Root != null)
            {
                hoveredActor.NameplateGo.SetActive(true);
                hoveredActor.IsHovered = true;
                if (vfxClips.TryGetValue("fight_icon", out var fightClip) &&
                    fightClip.Frames != null && fightClip.Frames.Length > 0)
                {
                    EnsureFistCursorUi();
                    fistAnimTimer = 0f;
                    fistCursorImage.sprite = fightClip.Frames[0];
                    fistCursorImage.gameObject.SetActive(true);
                    fistCursorVisible = true;
                    Cursor.visible = false;
                    UpdateFistCursorPositionAndFrame(0f);
                }
            }
            else
            {
                if (fistCursorImage != null) fistCursorImage.gameObject.SetActive(false);
                fistCursorVisible = false;
                fistAnimTimer = 0f;
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                Cursor.visible = true;
            }
        }

        void RestoreCursor()
        {
            if (fistCursorImage != null) fistCursorImage.gameObject.SetActive(false);
            fistCursorVisible = false;
            fistAnimTimer = 0f;
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = true;
            if (hoveredActor != null && hoveredActor.Root != null)
            {
                hoveredActor.NameplateGo.SetActive(false);
                hoveredActor.IsHovered = false;
            }
            hoveredActor = null;
        }

        public bool TryApplyMagicEffect(Vector2 worldPos, string effectKind, Vector2 castOrigin,
            out Vector2 hitPos, out Transform followTarget, out string petName)
        {
            hitPos = default;
            followTarget = null;
            petName = null;
            WildPetActor best = null;
            float bestDist = 1.15f;
            for (int i = 0; i < activeActors.Count; i++)
            {
                var a = activeActors[i];
                if (!a.IsRevealed || a.Root == null) continue;
                float d = Vector2.Distance(worldPos, a.CurrentPos + new Vector2(0f, 0.42f));
                if (d < bestDist)
                {
                    bestDist = d;
                    best = a;
                }
            }
            if (best == null) return false;

            switch (effectKind)
            {
                case "freeze":
                    best.FreezeTimer = 4.0f;
                    best.IsWalking = false;
                    break;
                case "burn":
                    best.FleeTimer = 2.8f;
                    best.FleeFrom = castOrigin;
                    best.IsWalking = false;
                    break;
                case "water":
                case "mummy":
                    best.SlowTimer = 4.0f;
                    break;
                case "shrink":
                    best.ShrinkTimer = 5.0f;
                    break;
                case "slap":
                case "arrow":
                    best.SquashTimer = 1.6f;
                    best.IsWalking = false;
                    best.IdleWaitTimer = Mathf.Max(best.IdleWaitTimer, 1.5f);
                    break;
                case "prank":
                    best.PrankTimer = 3.0f;
                    best.IsWalking = false;
                    break;
                case "cheer":
                case "pumpkin":
                    best.CheerTimer = 2.0f;
                    break;
            }

            hitPos = best.CurrentPos;
            followTarget = best.Root;
            petName = best.Encounter?.Name ?? "野怪";
            return true;
        }

        void UpdateActors(float dt)
        {
            for (int i = 0; i < activeActors.Count; i++)
            {
                var a = activeActors[i];
                if (!a.IsRevealed || a.Root == null) continue;

                // Magic interaction timers
                if (a.FreezeTimer > 0f) a.FreezeTimer = Mathf.Max(0f, a.FreezeTimer - dt);
                if (a.FleeTimer > 0f) a.FleeTimer = Mathf.Max(0f, a.FleeTimer - dt);
                if (a.SlowTimer > 0f) a.SlowTimer = Mathf.Max(0f, a.SlowTimer - dt);
                if (a.ShrinkTimer > 0f) a.ShrinkTimer = Mathf.Max(0f, a.ShrinkTimer - dt);
                if (a.SquashTimer > 0f) a.SquashTimer = Mathf.Max(0f, a.SquashTimer - dt);
                if (a.PrankTimer > 0f) a.PrankTimer = Mathf.Max(0f, a.PrankTimer - dt);
                if (a.CheerTimer > 0f) a.CheerTimer = Mathf.Max(0f, a.CheerTimer - dt);

                // 1. Official RoundPointStrategy roaming AI (4s idle pause -> walk at 0.4x speed within radius!)
                if (a.FreezeTimer > 0f)
                {
                    a.IsWalking = false;
                }
                else if (a.PrankTimer > 0f)
                {
                    a.IsWalking = false;
                    a.FacingRight = ((int)(a.PrankTimer * 8f) % 2) == 0;
                    a.FacingBack = ((int)(a.PrankTimer * 4f) % 2) == 1;
                }
                else if (a.FleeTimer > 0f && chasingActor != a)
                {
                    Vector2 away = a.CurrentPos - a.FleeFrom;
                    if (away.sqrMagnitude < 0.001f) away = Vector2.right;
                    Vector2 dir = away.normalized;
                    Vector2 nextPos = a.CurrentPos + dir * (RoamSpeed * 2.1f * dt);
                    if (IsWorldWalkable(nextPos) && Vector2.Distance(nextPos, a.AnchorPos) <= RoamRadius * 2.4f)
                    {
                        a.CurrentPos = nextPos;
                        a.IsWalking = true;
                        if (Mathf.Abs(dir.x) > 0.05f) a.FacingRight = dir.x > 0f;
                        a.FacingBack = dir.y > 0.15f;
                    }
                    else
                    {
                        a.IsWalking = false;
                    }
                }
                else if (chasingActor == a)
                {
                    a.IsWalking = false;
                    if (playerCtrl != null)
                    {
                        Vector2 toP = (Vector2)playerCtrl.transform.position - a.CurrentPos;
                        if (Mathf.Abs(toP.x) > 0.05f) a.FacingRight = toP.x > 0f;
                        a.FacingBack = toP.y > 0.35f;
                    }
                }
                else if (a.IsWalking)
                {
                    Vector2 delta = a.RoamTarget - a.CurrentPos;
                    float dist = delta.magnitude;
                    float speedScale = a.SlowTimer > 0f ? 0.35f : 1f;
                    float step = RoamSpeed * speedScale * dt;
                    if (dist <= step + 0.04f)
                    {
                        a.CurrentPos = a.RoamTarget;
                        a.IsWalking = false;
                        a.IdleWaitTimer = UnityEngine.Random.Range(3.5f, 4.8f); // official STOP_TIME = 4000ms
                    }
                    else
                    {
                        Vector2 dir = delta / dist;
                        Vector2 nextPos = a.CurrentPos + dir * step;
                        if (IsWorldWalkable(nextPos))
                        {
                            a.CurrentPos = nextPos;
                            if (Mathf.Abs(dir.x) > 0.05f) a.FacingRight = dir.x > 0f;
                            // Official 4-dir facing: walking up -> back frames, walking down -> front frames!
                            a.FacingBack = dir.y > 0.15f;
                        }
                        else
                        {
                            a.IsWalking = false;
                            a.IdleWaitTimer = UnityEngine.Random.Range(1.5f, 3.0f);
                        }
                    }
                }
                else
                {
                    a.IdleWaitTimer -= dt;
                    if (a.IdleWaitTimer <= 0f)
                    {
                        if (TryPickRoamPoint(a.AnchorPos, out var nextTarget))
                        {
                            a.RoamTarget = nextTarget;
                            a.IsWalking = true;
                        }
                        else
                        {
                            a.IdleWaitTimer = 3.0f;
                        }
                    }
                }

                // 2. Apply position + unified official Y-depth sorting (shared stride-80 bands with Player, FollowPet, NPCs, overlap props)
                float hopY = a.CheerTimer > 0f ? Mathf.Abs(Mathf.Sin(a.CheerTimer * 10f)) * 0.28f : 0f;
                a.Root.position = new Vector3(a.CurrentPos.x, a.CurrentPos.y + hopY, 0f);
                float baseScale = a.ShrinkTimer > 0f ? 0.68f : 1f;
                float sxMul = baseScale;
                float syMul = baseScale;
                if (a.SquashTimer > 0f)
                {
                    float w = Mathf.Sin(a.SquashTimer * 18f) * 0.22f * Mathf.Clamp01(a.SquashTimer);
                    sxMul *= 1f + w;
                    syMul *= 1f - w * 0.85f;
                }
                a.Visual.localScale = new Vector3(a.BaseVisualScale.x * sxMul, a.BaseVisualScale.y * syMul, a.BaseVisualScale.z);
                a.PetSr.color = a.FreezeTimer > 0f
                    ? new Color32(155, 222, 255, 255)
                    : a.SlowTimer > 0f ? new Color32(180, 225, 245, 255) : Color.white;
                a.PetSr.sortingOrder = WorldDepthSort.EntityOrder(a.CurrentPos.y);
                a.ShadowSr.sortingOrder = WorldDepthSort.EntityShadowOrder(a.CurrentPos.y);
                a.PetSr.flipX = a.FacingRight;

                // 3. Animate official 12-frame 4-direction ScenePetAvatar (official 4f walk @ 8fps + official 2f standMovie idle @ 3fps + subtle breathing!)
                if (a.OfficialSheet != null && a.OfficialSheet.Frames.Length >= 12)
                {
                    if (a.IsWalking)
                    {
                        a.AnimTimer += dt * ScenePetWalkFps;
                        int[] seq = a.FacingBack ? a.OfficialSheet.BackWalkFrames : a.OfficialSheet.FrontWalkFrames;
                        int frameIdx = seq[Mathf.FloorToInt(a.AnimTimer) % seq.Length];
                        a.PetSr.sprite = a.OfficialSheet.Frames[frameIdx];
                    }
                    else
                    {
                        a.AnimTimer = 0f;
                        a.IdleAnimTimer += dt * ScenePetIdleFps;
                        int[] seq = a.FacingBack ? a.OfficialSheet.BackIdleFrames : a.OfficialSheet.FrontIdleFrames;
                        int frameIdx = seq[Mathf.FloorToInt(a.IdleAnimTimer) % seq.Length];
                        a.PetSr.sprite = a.OfficialSheet.Frames[frameIdx];
                    }
                    // Gentle squash-stretch breathing layered cleanly on top of official 2-frame standMovie idle!
                    float breath = a.IsWalking ? 0f : Mathf.Sin(Time.unscaledTime * 3.0f + a.Encounter.UnitId) * 0.024f;
                    float hoverMul = a.IsHovered ? 1.07f : 1.0f;
                    Vector3 desiredScale = new Vector3(
                        a.BaseVisualScale.x * hoverMul * (1f - breath * 0.5f),
                        a.BaseVisualScale.y * hoverMul * (1f + breath),
                        1f);
                    a.Visual.localScale = Vector3.Lerp(a.Visual.localScale, desiredScale, 1f - Mathf.Exp(-16f * dt));
                }
                else if (a.FallbackClip != null && a.FallbackClip.Frames.Length > 0)
                {
                    float speedMul = a.IsWalking ? 1.35f : 1.0f;
                    a.AnimTimer += dt * a.FallbackClip.Fps * speedMul;
                    int fi = Mathf.FloorToInt(a.AnimTimer) % a.FallbackClip.Frames.Length;
                    a.PetSr.sprite = a.FallbackClip.Frames[fi];

                    if (a.IsWalking)
                    {
                        a.WalkHopPhase += dt * 11.5f;
                        a.Visual.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(a.WalkHopPhase)) * 0.08f, 0f);
                    }
                    else
                    {
                        a.WalkHopPhase = 0f;
                        a.Visual.localPosition = Vector3.Lerp(a.Visual.localPosition, Vector3.zero, 1f - Mathf.Exp(-14f * dt));
                    }
                    Vector3 desiredScale = a.IsHovered ? a.BaseVisualScale * 1.07f : a.BaseVisualScale;
                    a.Visual.localScale = Vector3.Lerp(a.Visual.localScale, desiredScale, 1f - Mathf.Exp(-16f * dt));
                }
            }
        }

        void UpdateChaseArrival()
        {
            if (chasingActor == null || playerCtrl == null || launchingBattle) return;
            if (chasingActor.Root == null)
            {
                chasingActor = null;
                return;
            }
            float dist = Vector2.Distance(playerCtrl.transform.position, chasingActor.CurrentPos);
            if (dist <= EngageDistance)
            {
                var target = chasingActor;
                chasingActor = null;
                playerCtrl.CancelPendingArrival();
                LaunchWildBattle(target);
            }
        }

        static bool HasHealthyBattlePet(out string qiqiTip)
        {
            return GameFlowManager.EnsureInstance().TryValidateActiveFormationForBattle(out qiqiTip);
        }

        void NotifyViaQiqi(string message) => GameFlowManager.NotifyQiqi(message);

        void LaunchWildBattle(WildPetActor actor)
        {
            if (launchingBattle || actor == null || activeHabitat == null) return;
            var enc = actor.Encounter;

            if (!HasHealthyBattlePet(out var qiqiTip))
            {
                NotifyViaQiqi(qiqiTip);
                return;
            }

            // Verify that this pet's battle unit pack exists in ExternalData/packs/base/units/{unitId}/ before launching BattleSandbox!
            string unitAtlas = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "units", enc.UnitId.ToString(), "actions_atlas.json");
            if (!File.Exists(unitAtlas))
            {
                Debug.LogWarning($"[WorldWildPet] {enc.Name} (unitId={enc.UnitId}) 尚无战斗资源包 ({unitAtlas})，暂不拉起战斗。");
                NotifyViaQiqi($"{enc.Name}（编号 #{enc.UnitId}）的战斗资源包（units/{enc.UnitId}/）还没有准备好哦！");
                return;
            }

            launchingBattle = true;
            RestoreCursor();

            try
            {
                var flow = GameFlowManager.EnsureInstance();
                int level = actor.Level;

                var team = new int[PlayerSaveProfile.FormationSlotCount];
                var levels = new int[team.Length];
                if (enc.EscortUnitIds != null)
                    enc.EscortUnitIds.CopyTo(0, team, 0, Math.Min(team.Length, enc.EscortUnitIds.Count));
                team[0] = enc.UnitId;
                for (int i = 0; i < team.Length; i++)
                    if (team[i] > 0) levels[i] = level;

                var req = flow.CreateBattleRequestFromSave(
                    enc.Id,
                    $"野外遭遇：{enc.Name}",
                    activeHabitat.Id,
                    enc.FormationId,
                    team,
                    levels,
                    (uint)UnityEngine.Random.Range(1, int.MaxValue),
                    rewardsOnWin: new List<RewardEntry> { RewardEntry.Currency(CurrencyIds.Gold, 150, "金币") });

                req.AllowCapture = true;
                req.ReturnSceneName = GameFlowManager.WorldSceneName;
                req.ReturnToPanel = "";
                req.WildHabitatId = activeHabitat.Id;
                req.WildEncounterId = enc.Id;
                req.WildUnitId = enc.UnitId;
                req.WildLevel = level;
                flow.LaunchBattleScene(req);
            }
            catch (Exception e)
            {
                launchingBattle = false;
                Debug.LogWarning($"[WorldWildPet] Failed to launch wild battle: {e.Message}");
                NotifyViaQiqi(e.Message);
            }
        }

        bool TryPickRoamPoint(Vector2 anchor, out Vector2 result)
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float rad = UnityEngine.Random.Range(0.35f, RoamRadius);
                Vector2 cand = anchor + new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad * 0.72f);
                if (IsWorldWalkable(cand))
                {
                    result = cand;
                    return true;
                }
            }
            result = anchor;
            return false;
        }

        Vector2 SnapToWalkable(Vector2 preferred)
        {
            if (IsWorldWalkable(preferred)) return preferred;
            for (float r = 0.25f; r <= 3.0f; r += 0.25f)
            {
                for (int a = 0; a < 16; a++)
                {
                    float ang = a * (Mathf.PI * 2f / 16f);
                    Vector2 c = preferred + new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r);
                    if (IsWorldWalkable(c)) return c;
                }
            }
            return preferred;
        }

        bool IsWorldWalkable(Vector2 w)
        {
            if (w.x < -WorldPlayerController.StageHalfW + 0.55f || w.x > WorldPlayerController.StageHalfW - 0.55f)
                return false;
            if (w.y < MinFootY || w.y > MaxFootY)
                return false;
            if (activeObsTex == null) return true;

            float u = Mathf.Clamp01((w.x + WorldPlayerController.StageHalfW) / (WorldPlayerController.StageHalfW * 2f));
            float v = Mathf.Clamp01((w.y + WorldPlayerController.StageHalfH) / (WorldPlayerController.StageHalfH * 2f));
            int px = Mathf.Clamp(Mathf.RoundToInt(u * (activeObsTex.width - 1)), 0, activeObsTex.width - 1);
            int py = Mathf.Clamp(Mathf.RoundToInt(v * (activeObsTex.height - 1)), 0, activeObsTex.height - 1);
            return activeObsTex.GetPixel(px, py).a < 0.35f;
        }

        static Vector2 StageToWorld(float stageX, float stageY)
        {
            float wx = (stageX - StageW * 0.5f) / 100f;
            float wy = (StageH * 0.5f - stageY) / 100f;
            return new Vector2(wx, wy);
        }

        ScenePet12Frames GetOrLoadScenePet12Frames(int unitId)
        {
            if (scenePetCache.TryGetValue(unitId, out var cached))
                return cached;

            var entry = scenePetsManifest?["pets"]?[unitId.ToString()] as JObject;
            if (entry == null) return null;

            string rel = entry.Value<string>("file");
            int fc = entry.Value<int>("frameCount");
            int cw = entry.Value<int>("cellW");
            int ch = entry.Value<int>("cellH");
            float pivotX = entry["pivotX"] != null ? entry.Value<float>("pivotX") : 0.5f;
            float pivotY = entry["pivotY"] != null ? entry.Value<float>("pivotY") : 0.0f;
            string full = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "wildpet", rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full) || fc < 12 || cw <= 0 || ch <= 0) return null;

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(full), true))
            {
                Destroy(tex);
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            ownedAssets.Add(tex);

            var pivot = new Vector2(pivotX, pivotY);
            var frames = new Sprite[fc];
            for (int i = 0; i < fc; i++)
            {
                // Exact official Flash registration pivot so each frame's natural bounce aligns cleanly with official_pet_shadow.png!
                var sp = Sprite.Create(tex, new Rect(i * cw, 0, cw, ch), pivot, 100f, 0, SpriteMeshType.FullRect);
                ownedAssets.Add(sp);
                frames[i] = sp;
            }

            var sheet = new ScenePet12Frames
            {
                Frames = frames,
                CellW = cw,
                CellH = ch,
                FrontWalkFrames = ReadFrameSeq(entry["frontWalkFrames"], DefaultFrontWalkFrames),
                BackWalkFrames = ReadFrameSeq(entry["backWalkFrames"], DefaultBackWalkFrames),
                FrontIdleFrames = ReadFrameSeq(entry["frontIdleFrames"], DefaultFrontIdleFrames),
                BackIdleFrames = ReadFrameSeq(entry["backIdleFrames"], DefaultBackIdleFrames),
            };
            scenePetCache[unitId] = sheet;
            return sheet;
        }

        static int[] ReadFrameSeq(JToken token, int[] fallback)
        {
            if (token is not JArray arr || arr.Count == 0) return fallback;
            var res = new int[arr.Count];
            for (int i = 0; i < arr.Count; i++) res[i] = arr[i].Value<int>();
            return res;
        }

        UnitIdleClip GetOrLoadFallbackUnitClip(int unitId)
        {
            if (fallbackClipCache.TryGetValue(unitId, out var cached))
                return cached;

            string dir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "units", unitId.ToString());
            string atlasJson = Path.Combine(dir, "actions_atlas.json");
            if (!File.Exists(atlasJson)) return null;

            try
            {
                var atlas = AtlasReader.ParseAtlas(File.ReadAllText(atlasJson));
                if (!atlas.Clips.TryGetValue("idle", out var idle) || idle.Frames.Count == 0)
                    return null;

                string imgPath = Path.Combine(dir, atlas.Image);
                if (!File.Exists(imgPath)) return null;

                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(File.ReadAllBytes(imgPath), true))
                {
                    Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                ownedAssets.Add(tex);

                var frames = new Sprite[idle.Frames.Count];
                float maxH = 0f;
                for (int i = 0; i < idle.Frames.Count; i++)
                {
                    var f = idle.Frames[i];
                    var rect = new Rect(f.X, f.Y, f.W, f.H);
                    var pivot = new Vector2(f.PivotX, f.PivotY);
                    frames[i] = Sprite.Create(tex, rect, pivot, 100f, 0, SpriteMeshType.FullRect);
                    ownedAssets.Add(frames[i]);
                    if (f.H / 100f > maxH) maxH = f.H / 100f;
                }

                var clip = new UnitIdleClip
                {
                    Frames = frames,
                    Fps = Mathf.Max(8f, idle.Timing.Fps),
                    MaxHeightUnits = maxH
                };
                fallbackClipCache[unitId] = clip;
                return clip;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldWildPet] Failed to load fallback unit {unitId} atlas: {e.Message}");
                return null;
            }
        }

        Sprite GetOrCreateShadowSprite()
        {
            if (cachedShadowSprite != null) return cachedShadowSprite;

            // Load official Flash mmo.play_res.Shadow (exported 2x from play_res.swf -> 64x32 crisp flat translucent oval!)
            string shadowPath = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "wildpet", "official_pet_shadow.png");
            if (File.Exists(shadowPath))
            {
                var offTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (offTex.LoadImage(File.ReadAllBytes(shadowPath), true))
                {
                    offTex.wrapMode = TextureWrapMode.Clamp;
                    offTex.filterMode = FilterMode.Bilinear;
                    ownedAssets.Add(offTex);
                    cachedShadowSprite = Sprite.Create(offTex, new Rect(0, 0, offTex.width, offTex.height), new Vector2(0.5f, 0.5f), 100f);
                    ownedAssets.Add(cachedShadowSprite);
                    return cachedShadowSprite;
                }
                Destroy(offTex);
            }

            // Crisp flat-alpha fallback matching mmo.play_res.Shadow (64x32, alpha=77/255)
            const int w = 64, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float r = new Vector2((x - (w - 1) * 0.5f) / (w * 0.5f), (y - (h - 1) * 0.5f) / (h * 0.5f)).magnitude;
                float a = r <= 0.94f ? (77f / 255f) : Mathf.Lerp(77f / 255f, 0f, Mathf.Clamp01((r - 0.94f) / 0.06f));
                tex.SetPixel(x, y, new Color(0f, 0f, 0f, a));
            }
            tex.Apply(false, true);
            ownedAssets.Add(tex);
            cachedShadowSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            ownedAssets.Add(cachedShadowSprite);
            return cachedShadowSprite;
        }

        Sprite GetOrCreateNameplateBgSprite()
        {
            if (cachedNameplateBg != null) return cachedNameplateBg;
            // Official PetTitle style: dark rounded translucent pill with subtle rim so #FFDF78 gold text pops cleanly!
            const int w = 192, h = 44, r = 18;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = x < r ? r - x : (x >= w - r ? x - (w - 1 - r) : 0f);
                float dy = y < r ? r - y : (y >= h - r ? y - (h - 1 - r) : 0f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > r)
                {
                    tex.SetPixel(x, y, Color.clear);
                }
                else if (d > r - 2.0f)
                {
                    tex.SetPixel(x, y, new Color(0.55f, 0.78f, 1.0f, 0.80f));
                }
                else
                {
                    tex.SetPixel(x, y, new Color(0.05f, 0.11f, 0.22f, 0.86f));
                }
            }
            tex.Apply(false, true);
            ownedAssets.Add(tex);
            cachedNameplateBg = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            ownedAssets.Add(cachedNameplateBg);
            return cachedNameplateBg;
        }

        void ClearActors()
        {
            hoveredActor = null;
            chasingActor = null;
            for (int i = activeActors.Count - 1; i >= 0; i--)
            {
                if (activeActors[i].Root != null)
                    Destroy(activeActors[i].Root.gameObject);
            }
            activeActors.Clear();
            if (activeObsTex != null)
            {
                Destroy(activeObsTex);
                activeObsTex = null;
            }
        }

        void ClearOwnedAssets()
        {
            if (fistCursorCanvas != null)
            {
                Destroy(fistCursorCanvas.gameObject);
                fistCursorCanvas = null;
                fistCursorCanvasRect = null;
                fistCursorImage = null;
            }
            for (int i = ownedAssets.Count - 1; i >= 0; i--)
                if (ownedAssets[i] != null) Destroy(ownedAssets[i]);
            ownedAssets.Clear();
            vfxClips.Clear();
            scenePetCache.Clear();
            fallbackClipCache.Clear();
            cachedShadowSprite = null;
            cachedNameplateBg = null;
        }

        sealed class VfxClip
        {
            public Sprite[] Frames;
            public float Fps;
            public int RevealFrame;
        }

        sealed class ScenePet12Frames
        {
            public Sprite[] Frames;
            public int CellW;
            public int CellH;
            public int[] FrontWalkFrames;
            public int[] BackWalkFrames;
            public int[] FrontIdleFrames;
            public int[] BackIdleFrames;
        }

        sealed class UnitIdleClip
        {
            public Sprite[] Frames;
            public float Fps;
            public float MaxHeightUnits;
        }

        sealed class WildPetActor
        {
            public WildEncounterEntry Encounter;
            public int Level;
            public Transform Root;
            public Transform Visual;
            public Vector3 BaseVisualScale;
            public SpriteRenderer PetSr;
            public SpriteRenderer ShadowSr;
            public GameObject NameplateGo;
            public ScenePet12Frames OfficialSheet;
            public UnitIdleClip FallbackClip;
            public Vector2 AnchorPos;
            public Vector2 CurrentPos;
            public Vector2 RoamTarget;
            public float IdleWaitTimer;
            public float AnimTimer;
            public float IdleAnimTimer;
            public float WalkHopPhase;
            public bool FacingBack;
            public bool FacingRight;
            public bool IsRevealed;
            public bool IsWalking;
            public bool IsHovered;
            public float FreezeTimer;
            public float FleeTimer;
            public Vector2 FleeFrom;
            public float SlowTimer;
            public float ShrinkTimer;
            public float SquashTimer;
            public float PrankTimer;
            public float CheerTimer;
        }
    }
}
