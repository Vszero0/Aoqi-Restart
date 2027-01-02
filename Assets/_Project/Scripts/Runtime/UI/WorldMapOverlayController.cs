using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class WorldMapOverlayController : MonoBehaviour
    {
        [System.Serializable]
        public sealed class MapButtonBinding
        {
            public string MapId;
            public Button Button;
        }

        [Header("Official WorldMap Layers")]
        [SerializeField] GameObject overlayRoot;
        [SerializeField] GameObject areaNamesLayer;
        [SerializeField] Button closeButton;
        [SerializeField] Button toggleNamesButton;
        [SerializeField] TMP_Text currentLocationText;
        [SerializeField] TMP_Text versionProgressText;
        [SerializeField, Range(0, 100)] int versionProgressPercent = 35;
        [SerializeField] MapButtonBinding[] mapButtons;

        [Header("Controllers")]
        [SerializeField] WorldMapController worldMapController;
        [SerializeField] MainHudController hudController;
        [SerializeField] WorldPlayerController playerController;

        // Official mmo.map.TouXiang (map/tip_resource.swf): 30 frames, 99x99 @2x, 39fps loop.
        const string MarkerSheetPath = "ui/world_hud/wm_touxiang_sheet.png";
        const int MarkerCols = 10;
        const int MarkerRows = 3;
        const int MarkerCell = 99;
        const float MarkerFps = 39f;

        // Marker Image center relative to each WM_Core_* button center (Unity UI coords, y up).
        // Derived from official CommonIcons_Res placement origins plus the TouXiang canvas origin offset (1.6, -4.7).
        static readonly Dictionary<string, Vector2> MarkerOffsets = new()
        {
            { "WM_Core_zhaohuanshengdi", new Vector2(-9.60f, -7.90f) },
            { "WM_Core_hospital", new Vector2(-4.90f, -7.70f) },
            { "WM_Core_business", new Vector2(-5.30f, -8.80f) },
            { "WM_Core_square", new Vector2(-7.50f, 4.90f) },
            { "WM_Core_zhanshenshengdian", new Vector2(-4.80f, -8.80f) },
            { "WM_Core_xingguangdadao", new Vector2(-5.00f, -8.10f) },
            { "WM_Core_xingshen", new Vector2(-5.20f, -7.90f) },
        };

        Image markerImage;
        Sprite[] markerFrames;
        Texture2D markerTexture;
        float markerTimer;
        int markerFrame = -1;
        string markerButtonName;

        // Official area minimap (map/area/area_resource_*.swf), enhanced with project TMP scene names.
        const string MiniMapRelDir = "ui/world_minimap";
        const string MiniMapManifestName = "world_minimap_manifest.json";
        const float MiniMapAnimDuration = 0.12f; // Official AreaModuleSp tween: floor(25fps * 0.15) = 3 frames
        const float MiniMapStartScale = 0.4f;
        const float MiniMapCurtainAlpha = 0.55f;
        static readonly Color MiniMapCurtainColor = new Color(0.08f, 0.10f, 0.14f, MiniMapCurtainAlpha);

        static readonly Dictionary<string, string> SceneToMapId = new(StringComparer.OrdinalIgnoreCase)
        {
            { "square", "aoqi_square" },
            { "business", "commercial_street" },
            { "xingshen", "stargod_hall" },
            { "hospital", "pet_hospital" },
            { "petcenter", "pet_center" },
            { "zhanshenshengdian", "ares_hall" },
            { "zhaohuanshengdi", "summon_sanctuary" },
            { "xingguangdadao", "starlight_avenue" },
            { "itemshop", "itemshop" },
            { "formationcenter", "formationcenter" },
            { "academy", "academy" },
            { "windbellcrossing", "windbellcrossing" },
            { "goldenbeach", "goldenbeach" },
        };

        sealed class MiniMapSceneDef
        {
            public string SceneId;
            public string DisplayName;
            public string IconFile;
            public Rect Rect;
            public Rect LabelRect;
        }

        sealed class MiniMapAreaDef
        {
            public string AreaKey;
            public string File;
            public Rect ArtRect;
            public Rect BackRect;
            public List<MiniMapSceneDef> Scenes = new();
        }

        JObject miniMapManifest;
        bool miniMapManifestTried;
        readonly Dictionary<string, MiniMapAreaDef> miniMapAreas = new(StringComparer.OrdinalIgnoreCase);

        Texture2D miniMapPlateTexture;
        Sprite miniMapPlateSprite;
        Texture2D miniMapBackUpTexture;
        Texture2D miniMapBackOverTexture;
        Sprite miniMapBackUpSprite;
        Sprite miniMapBackOverSprite;
        bool miniMapSharedLoaded;

        GameObject miniMapLayer;
        Image miniMapCurtainImage;
        RectTransform miniMapAnimRoot;
        CanvasGroup miniMapAnimCanvasGroup;
        GameObject miniMapLabelsLayer;
        Image miniMapMarkerImage;
        Texture2D miniMapAreaTexture;
        Sprite miniMapAreaSprite;
        readonly List<UnityEngine.Object> miniMapSceneOwned = new();
        Coroutine miniMapOpenRoutine;
        Coroutine miniMapCloseRoutine;
        Vector2 miniMapRestoreOffset;
        bool directMiniMapMode;

        public bool IsOpen => (overlayRoot != null && overlayRoot.activeSelf)
                           || (directMiniMapMode && miniMapLayer != null && miniMapLayer.activeSelf);

        public bool OpenAreaMiniMapDirect(string areaId)
        {
            if (overlayRoot == null || string.IsNullOrEmpty(areaId)) return false;
            EnsureMiniMapLayer();
            if (miniMapLayer == null) return false;

            if (overlayRoot.activeSelf) overlayRoot.SetActive(false);
            directMiniMapMode = true;
            if (overlayRoot.transform.parent != null)
                miniMapLayer.transform.SetParent(overlayRoot.transform.parent, false);
            miniMapLayer.transform.SetAsLastSibling();

            if (!TryOpenMiniMap(areaId))
            {
                RestoreMiniMapParent();
                directMiniMapMode = false;
                return false;
            }
            if (playerController != null)
                playerController.SetMovementLocked(true);
            return true;
        }

        void RestoreMiniMapParent()
        {
            if (miniMapLayer != null && overlayRoot != null && miniMapLayer.transform.parent != overlayRoot.transform)
                miniMapLayer.transform.SetParent(overlayRoot.transform, false);
        }

        public void Configure(
            GameObject root,
            GameObject namesLayer,
            Button closeBtn,
            Button toggleBtn,
            TMP_Text locTxt,
            MapButtonBinding[] bindings,
            WorldMapController mapCtrl,
            MainHudController hudCtrl,
            WorldPlayerController playerCtrl)
        {
            overlayRoot = root;
            areaNamesLayer = namesLayer;
            closeButton = closeBtn;
            toggleNamesButton = toggleBtn;
            currentLocationText = locTxt;
            mapButtons = bindings;
            worldMapController = mapCtrl;
            hudController = hudCtrl;
            playerController = playerCtrl;
        }

        void Start()
        {
            if (overlayRoot != null) overlayRoot.SetActive(false);
            ConfigureTopBarLabels();
            if (closeButton != null) closeButton.onClick.AddListener(() => SetOpen(false));
            if (toggleNamesButton != null) toggleNamesButton.onClick.AddListener(ToggleNames);

            if (mapButtons != null)
            {
                foreach (var b in mapButtons)
                {
                    if (b?.Button == null) continue;
                    string targetId = b.MapId;
                    b.Button.onClick.AddListener(() => OnMapClicked(targetId));
                }
            }

            if (worldMapController != null)
                worldMapController.OnMapChanged += HandleMapChanged;
        }

        void OnDestroy()
        {
            if (worldMapController != null)
                worldMapController.OnMapChanged -= HandleMapChanged;
            CloseMiniMapContent();
            DestroySharedMiniMapAssets();
            if (markerFrames != null)
            {
                for (int i = 0; i < markerFrames.Length; i++)
                    if (markerFrames[i] != null) Destroy(markerFrames[i]);
                markerFrames = null;
            }
            if (markerTexture != null)
            {
                Destroy(markerTexture);
                markerTexture = null;
            }
        }

        void HandleMapChanged(WorldMapDef map)
        {
            if (IsOpen) RefreshMarker();
        }

        public void SetOpen(bool open)
        {
            if (overlayRoot == null) return;
            CloseMiniMapContent();
            if (directMiniMapMode)
            {
                directMiniMapMode = false;
                RestoreMiniMapParent();
            }
            overlayRoot.SetActive(open);
            if (playerController != null)
                playerController.SetMovementLocked(open);

            if (open && currentLocationText != null && worldMapController?.CurrentMap != null)
                currentLocationText.text = FormatLocationText(worldMapController.CurrentMap.Name);
            if (open) RefreshVersionProgressText();

            if (open) RefreshMarker();
        }

        static string FormatLocationText(string mapName)
        {
            return $"当前位置：<color=#C43E00>{mapName}</color>";
        }

        public void SetVersionProgress(int percent)
        {
            versionProgressPercent = Mathf.Clamp(percent, 0, 100);
            RefreshVersionProgressText();
        }

        void RefreshVersionProgressText()
        {
            if (versionProgressText == null) return;
            var badgeFont = RuntimeChineseFont.GetMapBadgeFont();
            if (badgeFont != null && versionProgressText.font != badgeFont)
                versionProgressText.font = badgeFont;
            versionProgressText.text = $"当前版本游戏进度：<b><color=#C43E00>{versionProgressPercent}%</color></b>";
        }

        void ConfigureTopBarLabels()
        {
            var badgeFont = RuntimeChineseFont.GetMapBadgeFont();

            if (currentLocationText != null)
            {
                currentLocationText.raycastTarget = false;
                if (badgeFont != null) currentLocationText.font = badgeFont;
                var locRt = currentLocationText.rectTransform;
                locRt.anchorMin = new Vector2(0f, 1f);
                locRt.anchorMax = new Vector2(0f, 1f);
                locRt.pivot = new Vector2(0f, 1f);
                locRt.anchoredPosition = new Vector2(56f, -6f);
                locRt.sizeDelta = new Vector2(384f, 52f);

                currentLocationText.alignment = TextAlignmentOptions.Center;
                currentLocationText.enableWordWrapping = false;
                currentLocationText.overflowMode = TextOverflowModes.Overflow;
                currentLocationText.enableAutoSizing = true;
                currentLocationText.fontSizeMin = 24f;
                currentLocationText.fontSizeMax = 34f;
                currentLocationText.fontSize = 32f;
                currentLocationText.fontStyle = FontStyles.Normal;
                currentLocationText.characterSpacing = 1.5f;
                currentLocationText.color = new Color(0.14f, 0.24f, 0.42f, 1f);
                if (worldMapController?.CurrentMap != null)
                    currentLocationText.text = FormatLocationText(worldMapController.CurrentMap.Name);
            }

            if (versionProgressText == null && overlayRoot != null)
            {
                var existing = overlayRoot.transform.Find("WM_VersionProgress");
                if (existing != null)
                    versionProgressText = existing.GetComponent<TMP_Text>();

                if (versionProgressText == null)
                {
                    var go = new GameObject("WM_VersionProgress", typeof(RectTransform), typeof(TextMeshProUGUI));
                    go.transform.SetParent(overlayRoot.transform, false);
                    versionProgressText = go.GetComponent<TextMeshProUGUI>();
                }
            }

            if (versionProgressText != null)
            {
                versionProgressText.raycastTarget = false;
                if (badgeFont != null) versionProgressText.font = badgeFont;
                var progRt = versionProgressText.rectTransform;
                progRt.anchorMin = new Vector2(0f, 1f);
                progRt.anchorMax = new Vector2(0f, 1f);
                progRt.pivot = new Vector2(0f, 1f);
                // Centered inside the top-right white pill of wm_frame.png (x=1493..1844, y=9..48)
                progRt.anchoredPosition = new Vector2(1497f, -9f);
                progRt.sizeDelta = new Vector2(344f, 40f);

                versionProgressText.alignment = TextAlignmentOptions.Center;
                versionProgressText.enableWordWrapping = false;
                versionProgressText.overflowMode = TextOverflowModes.Overflow;
                versionProgressText.enableAutoSizing = true;
                versionProgressText.fontSizeMin = 20f;
                versionProgressText.fontSizeMax = 28f;
                versionProgressText.fontSize = 27f;
                versionProgressText.fontStyle = FontStyles.Normal;
                versionProgressText.characterSpacing = 1.2f;
                versionProgressText.color = new Color(0.14f, 0.24f, 0.42f, 1f);
                RefreshVersionProgressText();
            }
        }

        void OnMapClicked(string mapId)
        {
            if (TryOpenMiniMap(mapId)) return;
            if (worldMapController == null) return;
            worldMapController.TransitionToMap(mapId, null, () => SetOpen(false));
        }

        void ToggleNames()
        {
            if (areaNamesLayer != null)
                areaNamesLayer.SetActive(!areaNamesLayer.activeSelf);
            if (miniMapLabelsLayer != null)
                miniMapLabelsLayer.SetActive(areaNamesLayer == null || areaNamesLayer.activeSelf);
        }

        Button FindMarkerButton(string mapId)
        {
            if (string.IsNullOrEmpty(mapId) || mapButtons == null) return null;
            for (int i = 0; i < mapButtons.Length; i++)
            {
                var b = mapButtons[i];
                if (b?.Button != null && b.MapId == mapId)
                    return b.Button;
            }
            return null;
        }

        void RefreshMarker()
        {
            var curMap = worldMapController?.CurrentMap;
            string mapId = curMap?.Id;
            Button target = FindMarkerButton(mapId);
            if (target == null && !string.IsNullOrEmpty(curMap?.ParentMapId))
                target = FindMarkerButton(curMap.ParentMapId);

            if (target == null
                || !MarkerOffsets.TryGetValue(target.gameObject.name, out var offset)
                || !EnsureMarkerFrames())
            {
                if (markerImage != null) markerImage.gameObject.SetActive(false);
                markerButtonName = null;
                return;
            }

            if (markerImage == null)
            {
                var go = new GameObject("WM_PlayerMarker", typeof(RectTransform), typeof(Image));
                markerImage = go.GetComponent<Image>();
                markerImage.raycastTarget = false;
                markerImage.preserveAspect = false;
            }

            var parent = (RectTransform)target.transform;
            if (markerImage.transform.parent != parent)
                markerImage.transform.SetParent(parent, false);
            markerImage.transform.SetAsLastSibling();

            var rt = (RectTransform)markerImage.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(MarkerCell, MarkerCell);
            rt.anchoredPosition = offset;

            if (markerButtonName != target.gameObject.name)
            {
                markerButtonName = target.gameObject.name;
                markerTimer = 0f;
                markerFrame = -1;
            }
            markerImage.gameObject.SetActive(true);
            ApplyMarkerFrame(0);
            if (miniMapLayer != null && miniMapLayer.activeSelf)
                markerImage.gameObject.SetActive(false);
        }

        bool EnsureMarkerFrames()
        {
            if (markerFrames != null) return true;
            string path = Path.Combine(
                GameFlowManager.ResolveExternalBasePackDir(),
                MarkerSheetPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) return false;
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(File.ReadAllBytes(path), true))
                {
                    Destroy(tex);
                    return false;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                markerTexture = tex;
                markerFrames = new Sprite[MarkerCols * MarkerRows];
                for (int i = 0; i < markerFrames.Length; i++)
                {
                    int col = i % MarkerCols;
                    int row = i / MarkerCols;
                    var rect = new Rect(col * MarkerCell, (MarkerRows - 1 - row) * MarkerCell, MarkerCell, MarkerCell);
                    markerFrames[i] = Sprite.Create(tex, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldMapOverlay] Failed to load player marker '{path}': {e.Message}");
                return false;
            }
        }

        void ApplyMarkerFrame(int index)
        {
            if (markerFrames == null || markerFrames.Length == 0) return;
            if (markerImage == null && miniMapMarkerImage == null) return;
            index = ((index % markerFrames.Length) + markerFrames.Length) % markerFrames.Length;
            markerFrame = index;
            if (markerImage != null) markerImage.sprite = markerFrames[index];
            if (miniMapMarkerImage != null) miniMapMarkerImage.sprite = markerFrames[index];
        }

        void Update()
        {
            if (!IsOpen) return;
            if (miniMapLabelsLayer != null)
            {
                bool namesVisible = areaNamesLayer == null || areaNamesLayer.activeSelf;
                if (miniMapLabelsLayer.activeSelf != namesVisible)
                    miniMapLabelsLayer.SetActive(namesVisible);
            }
            bool worldMarkerVisible = markerImage != null && markerImage.gameObject.activeSelf;
            bool miniMarkerVisible = miniMapMarkerImage != null && miniMapMarkerImage.gameObject.activeSelf;
            if (markerFrames == null || (!worldMarkerVisible && !miniMarkerVisible)) return;
            markerTimer += Time.unscaledDeltaTime * MarkerFps;
            if (markerTimer < 1f) return;
            int advance = (int)markerTimer;
            markerTimer -= advance;
            ApplyMarkerFrame((markerFrame + advance) % markerFrames.Length);
        }

        // ===================== Official Area Minimap =====================

        bool TryOpenMiniMap(string mapId)
        {
            if (string.IsNullOrEmpty(mapId)) return false;
            EnsureMiniMapManifestLoaded();
            if (miniMapAreas.Count == 0) return false;
            if (!miniMapAreas.TryGetValue(mapId, out var def)) return false;
            if (!EnsureMiniMapSharedAssets()) return false;
            return ShowMiniMap(def);
        }

        void EnsureMiniMapManifestLoaded()
        {
            if (miniMapManifestTried) return;
            miniMapManifestTried = true;
            string dir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), MiniMapRelDir.Replace('/', Path.DirectorySeparatorChar));
            string path = Path.Combine(dir, MiniMapManifestName);
            if (!File.Exists(path))
            {
                Debug.LogWarning($"[WorldMapOverlay] Missing minimap manifest: {path}");
                return;
            }

            try
            {
                miniMapManifest = JObject.Parse(File.ReadAllText(path));
                if (miniMapManifest["areas"] is not JObject areasObj) return;
                foreach (var prop in areasObj.Properties())
                {
                    if (prop.Value is not JObject obj) continue;
                    var def = new MiniMapAreaDef
                    {
                        AreaKey = prop.Name,
                        File = obj.Value<string>("file"),
                        ArtRect = new Rect(obj.Value<float>("x"), obj.Value<float>("y"), obj.Value<float>("w"), obj.Value<float>("h")),
                        BackRect = ParseRectArray(obj["btnBack"]),
                    };
                    if (obj["scenes"] is JArray scenesArr)
                    {
                        foreach (var sTok in scenesArr)
                        {
                            if (sTok is not JObject so) continue;
                            def.Scenes.Add(new MiniMapSceneDef
                            {
                                SceneId = so.Value<string>("scene") ?? string.Empty,
                                DisplayName = so.Value<string>("name") ?? string.Empty,
                                IconFile = so.Value<string>("icon") ?? string.Empty,
                                Rect = ParseRectArray(so["rect"]),
                                LabelRect = ParseRectArray(so["label"]),
                            });
                        }
                    }
                    miniMapAreas[prop.Name] = def;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldMapOverlay] Failed to parse minimap manifest '{path}': {e.Message}");
                miniMapAreas.Clear();
            }
        }

        static Rect ParseRectArray(JToken token)
        {
            if (token is not JArray arr || arr.Count < 4) return new Rect();
            return new Rect(arr[0].Value<float>(), arr[1].Value<float>(), arr[2].Value<float>(), arr[3].Value<float>());
        }

        bool EnsureMiniMapSharedAssets()
        {
            if (miniMapSharedLoaded) return true;
            if (miniMapManifest == null) return false;
            string dir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), MiniMapRelDir.Replace('/', Path.DirectorySeparatorChar));
            string plateFile = miniMapManifest["plate"]?.Value<string>("file") ?? "label_plate.png";
            string upFile = miniMapManifest["btnBack"]?.Value<string>("up") ?? "btn_back_up.png";
            string overFile = miniMapManifest["btnBack"]?.Value<string>("over") ?? "btn_back_over.png";

            miniMapPlateTexture = LoadMiniMapTexture(Path.Combine(dir, plateFile));
            miniMapBackUpTexture = LoadMiniMapTexture(Path.Combine(dir, upFile));
            miniMapBackOverTexture = LoadMiniMapTexture(Path.Combine(dir, overFile));
            if (miniMapPlateTexture == null || miniMapBackUpTexture == null || miniMapBackOverTexture == null)
            {
                DestroySharedMiniMapAssets();
                return false;
            }

            float borderX = Mathf.Min(34f, miniMapPlateTexture.width * 0.25f);
            miniMapPlateSprite = Sprite.Create(miniMapPlateTexture,
                new Rect(0, 0, miniMapPlateTexture.width, miniMapPlateTexture.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(borderX, 0f, borderX, 0f));
            miniMapBackUpSprite = Sprite.Create(miniMapBackUpTexture,
                new Rect(0, 0, miniMapBackUpTexture.width, miniMapBackUpTexture.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            miniMapBackOverSprite = Sprite.Create(miniMapBackOverTexture,
                new Rect(0, 0, miniMapBackOverTexture.width, miniMapBackOverTexture.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            miniMapSharedLoaded = true;
            return true;
        }

        static Texture2D LoadMiniMapTexture(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(File.ReadAllBytes(fullPath), false))
                {
                    Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                return tex;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[WorldMapOverlay] Failed to load minimap texture '{fullPath}': {e.Message}");
                return null;
            }
        }

        void DestroySharedMiniMapAssets()
        {
            if (miniMapPlateSprite != null) Destroy(miniMapPlateSprite);
            if (miniMapBackUpSprite != null) Destroy(miniMapBackUpSprite);
            if (miniMapBackOverSprite != null) Destroy(miniMapBackOverSprite);
            if (miniMapPlateTexture != null) Destroy(miniMapPlateTexture);
            if (miniMapBackUpTexture != null) Destroy(miniMapBackUpTexture);
            if (miniMapBackOverTexture != null) Destroy(miniMapBackOverTexture);
            miniMapPlateSprite = null;
            miniMapBackUpSprite = null;
            miniMapBackOverSprite = null;
            miniMapPlateTexture = null;
            miniMapBackUpTexture = null;
            miniMapBackOverTexture = null;
            miniMapSharedLoaded = false;
        }

        void EnsureMiniMapLayer()
        {
            if (miniMapLayer != null || overlayRoot == null) return;
            miniMapLayer = new GameObject("WM_MiniMapLayer", typeof(RectTransform));
            miniMapLayer.transform.SetParent(overlayRoot.transform, false);
            StretchFull((RectTransform)miniMapLayer.transform);
            // Modal layer above the whole world map (frame, islands, buttons) so the gray curtain covers and blocks everything behind.
            miniMapLayer.transform.SetAsLastSibling();

            // Gray curtain: dims the unclickable world map behind the area map and absorbs all pointer input.
            var blockerGo = new GameObject("WM_MiniMapCurtain", typeof(RectTransform), typeof(Image));
            blockerGo.transform.SetParent(miniMapLayer.transform, false);
            StretchFull((RectTransform)blockerGo.transform);
            miniMapCurtainImage = blockerGo.GetComponent<Image>();
            miniMapCurtainImage.color = new Color(MiniMapCurtainColor.r, MiniMapCurtainColor.g, MiniMapCurtainColor.b, 0f);
            miniMapCurtainImage.raycastTarget = true;

            miniMapLayer.SetActive(false);
        }

        bool ShowMiniMap(MiniMapAreaDef def)
        {
            EnsureMiniMapLayer();
            if (miniMapLayer == null) return false;
            CloseMiniMapContent(preserveDirectMode: true);

            string dir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), MiniMapRelDir.Replace('/', Path.DirectorySeparatorChar));
            miniMapAreaTexture = LoadMiniMapTexture(Path.Combine(dir, def.File));
            if (miniMapAreaTexture == null) return false;
            miniMapAreaSprite = Sprite.Create(miniMapAreaTexture,
                new Rect(0, 0, miniMapAreaTexture.width, miniMapAreaTexture.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);

            var animGo = new GameObject("WM_MiniMapAnim", typeof(RectTransform), typeof(CanvasGroup));
            miniMapAnimRoot = animGo.GetComponent<RectTransform>();
            miniMapAnimCanvasGroup = animGo.GetComponent<CanvasGroup>();
            miniMapAnimCanvasGroup.blocksRaycasts = true;
            miniMapAnimRoot.SetParent(miniMapLayer.transform, false);
            miniMapAnimRoot.anchorMin = new Vector2(0.5f, 0.5f);
            miniMapAnimRoot.anchorMax = new Vector2(0.5f, 0.5f);
            miniMapAnimRoot.pivot = new Vector2(0.5f, 0.5f);
            miniMapAnimRoot.sizeDelta = new Vector2(1920f, 1120f);
            miniMapAnimRoot.anchoredPosition = Vector2.zero;

            var artGo = new GameObject("WM_MiniMapArt", typeof(RectTransform), typeof(Image));
            var artRt = artGo.GetComponent<RectTransform>();
            artRt.SetParent(miniMapAnimRoot, false);
            PlaceMiniMapRect(artRt, def.ArtRect);
            var artImg = artGo.GetComponent<Image>();
            artImg.sprite = miniMapAreaSprite;
            artImg.type = Image.Type.Simple;
            artImg.raycastTarget = false;
            artImg.preserveAspect = false;

            var scenesLayerGo = new GameObject("WM_MiniMapScenes", typeof(RectTransform));
            var scenesLayerRt = scenesLayerGo.GetComponent<RectTransform>();
            scenesLayerRt.SetParent(miniMapAnimRoot, false);
            StretchFull(scenesLayerRt);

            var labelsGo = new GameObject("WM_MiniMapLabels", typeof(RectTransform));
            var labelsRt = labelsGo.GetComponent<RectTransform>();
            labelsRt.SetParent(miniMapAnimRoot, false);
            StretchFull(labelsRt);
            miniMapLabelsLayer = labelsGo;

            TMP_FontAsset labelFont = currentLocationText != null && currentLocationText.font != null
                ? currentLocationText.font
                : TMP_Settings.defaultFontAsset;
            if (labelFont != null && def.Scenes.Count > 0)
            {
                var nameBuilder = new System.Text.StringBuilder();
                foreach (var sc in def.Scenes)
                    if (!string.IsNullOrEmpty(sc.DisplayName)) nameBuilder.Append(sc.DisplayName);
                if (nameBuilder.Length > 0)
                    labelFont.TryAddCharacters(nameBuilder.ToString(), out _);
            }

            foreach (var sc in def.Scenes)
            {
                string sceneId = sc.SceneId;
                string sceneName = string.IsNullOrEmpty(sc.DisplayName) ? sc.SceneId : sc.DisplayName;

                // Official blue label plate + crisp project TMP text (with smooth hover-scale).
                MiniMapNodeHoverScale labelHover = null;
                if (sc.LabelRect.width > 0f && sc.LabelRect.height > 0f)
                {
                    var labelGo = new GameObject($"WM_MiniMapLabel_{sceneId}", typeof(RectTransform), typeof(Image), typeof(Button));
                    var labelRt = labelGo.GetComponent<RectTransform>();
                    labelRt.SetParent(labelsRt, false);
                    PlaceMiniMapRect(labelRt, sc.LabelRect);
                    OfficialUiHoverManager.CenterPivotWithoutMoving(labelRt);
                    var plateImg = labelGo.GetComponent<Image>();
                    plateImg.sprite = miniMapPlateSprite;
                    plateImg.type = Image.Type.Sliced;
                    plateImg.color = Color.white;
                    plateImg.raycastTarget = true;
                    plateImg.preserveAspect = false;
                    var labelBtn = labelGo.GetComponent<Button>();
                    labelBtn.transition = Selectable.Transition.None;
                    labelBtn.targetGraphic = plateImg;
                    labelBtn.onClick.AddListener(() => OnMiniMapSceneClicked(sceneId, sceneName));

                    labelHover = labelGo.AddComponent<MiniMapNodeHoverScale>();
                    labelHover.Configure(labelRt, plateImg, 1.10f, 2f);

                    var txtGo = new GameObject("Name", typeof(RectTransform), typeof(TextMeshProUGUI));
                    var txtRt = txtGo.GetComponent<RectTransform>();
                    txtRt.SetParent(labelRt, false);
                    StretchFull(txtRt, 6f, 0f);
                    var txt = txtGo.GetComponent<TextMeshProUGUI>();
                    if (labelFont != null) txt.font = labelFont;
                    txt.text = sc.DisplayName;
                    txt.color = Color.white;
                    txt.alignment = TextAlignmentOptions.Center;
                    txt.enableAutoSizing = true;
                    txt.fontSizeMin = 12f;
                    txt.fontSizeMax = 27f;
                    txt.fontSize = 26f;
                    txt.enableWordWrapping = false;
                    txt.overflowMode = TextOverflowModes.Overflow;
                    txt.raycastTarget = false;
                }

                // Official scene icon (separate transparent sprite -> BOTH icon and label scale smoothly together!).
                if (sc.Rect.width > 0f && sc.Rect.height > 0f)
                {
                    var hitGo = new GameObject($"WM_MiniMapHit_{sceneId}", typeof(RectTransform), typeof(Image), typeof(Button));
                    var hitRt = hitGo.GetComponent<RectTransform>();
                    hitRt.SetParent(scenesLayerRt, false);
                    PlaceMiniMapRect(hitRt, sc.Rect);
                    OfficialUiHoverManager.CenterPivotWithoutMoving(hitRt);
                    var hitImg = hitGo.GetComponent<Image>();

                    Sprite iconSp = null;
                    if (!string.IsNullOrEmpty(sc.IconFile))
                    {
                        var iconTex = LoadMiniMapTexture(Path.Combine(dir, sc.IconFile.Replace('/', Path.DirectorySeparatorChar)));
                        if (iconTex != null)
                        {
                            miniMapSceneOwned.Add(iconTex);
                            iconSp = Sprite.Create(iconTex, new Rect(0, 0, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 100f);
                            miniMapSceneOwned.Add(iconSp);
                        }
                    }

                    if (iconSp != null)
                    {
                        hitImg.sprite = iconSp;
                        hitImg.color = Color.white;
                        hitImg.preserveAspect = true;
                    }
                    else
                    {
                        hitImg.color = new Color(1f, 1f, 1f, 0.001f);
                    }
                    hitImg.raycastTarget = true;

                    var hitBtn = hitGo.GetComponent<Button>();
                    hitBtn.transition = Selectable.Transition.None;
                    hitBtn.onClick.AddListener(() => OnMiniMapSceneClicked(sceneId, sceneName));

                    if (iconSp != null)
                    {
                        var iconHover = hitGo.AddComponent<MiniMapNodeHoverScale>();
                        iconHover.Configure(hitRt, hitImg, 1.14f, 4f);
                        if (labelHover != null)
                        {
                            iconHover.LinkedPeer = labelHover;
                            labelHover.LinkedPeer = iconHover;
                        }
                    }
                    else if (labelHover != null)
                    {
                        hitGo.AddComponent<MiniMapNodeHoverForwarder>().Target = labelHover;
                    }
                }
            }

            // Official TouXiang marker on the current scene (if the player's current map belongs to this area).
            miniMapMarkerImage = null;
            string currentMapId = worldMapController?.CurrentMap?.Id;
            if (!string.IsNullOrEmpty(currentMapId) && EnsureMarkerFrames())
            {
                foreach (var sc in def.Scenes)
                {
                    if (!SceneToMapId.TryGetValue(sc.SceneId, out string mapped)
                        || !string.Equals(mapped, currentMapId, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var markerGo = new GameObject("WM_MiniMapMarker", typeof(RectTransform), typeof(Image));
                    var markerRt = markerGo.GetComponent<RectTransform>();
                    markerRt.SetParent(miniMapAnimRoot, false);
                    markerRt.anchorMin = markerRt.anchorMax = new Vector2(0f, 1f);
                    markerRt.pivot = new Vector2(0.5f, 0.5f);
                    float cx = sc.Rect.x + sc.Rect.width * 0.5f;
                    float cy = sc.Rect.y + sc.Rect.height * 0.5f;
                    markerRt.anchoredPosition = new Vector2(cx, -cy);
                    markerRt.sizeDelta = new Vector2(MarkerCell, MarkerCell);
                    miniMapMarkerImage = markerGo.GetComponent<Image>();
                    miniMapMarkerImage.raycastTarget = false;
                    miniMapMarkerImage.preserveAspect = false;
                    miniMapMarkerImage.sprite = markerFrames[0];
                    break;
                }
            }

            // Official btnBack (up/over states) positioned from the area SWF root child matrix.
            if (def.BackRect.width > 0f && def.BackRect.height > 0f && miniMapBackUpSprite != null)
            {
                var backGo = new GameObject("WM_MiniMapBtnBack", typeof(RectTransform), typeof(Image), typeof(Button));
                var backRt = backGo.GetComponent<RectTransform>();
                backRt.SetParent(miniMapAnimRoot, false);
                PlaceMiniMapRect(backRt, def.BackRect);
                var backImg = backGo.GetComponent<Image>();
                backImg.sprite = miniMapBackUpSprite;
                backImg.type = Image.Type.Simple;
                backImg.preserveAspect = false;
                backImg.raycastTarget = true;
                var backBtn = backGo.GetComponent<Button>();
                backBtn.transition = Selectable.Transition.SpriteSwap;
                backBtn.targetGraphic = backImg;
                var spriteState = backBtn.spriteState;
                spriteState.highlightedSprite = miniMapBackOverSprite;
                spriteState.pressedSprite = miniMapBackOverSprite;
                spriteState.selectedSprite = miniMapBackUpSprite;
                backBtn.spriteState = spriteState;
                backBtn.onClick.AddListener(HideMiniMap);
            }

            bool namesVisible = areaNamesLayer == null || areaNamesLayer.activeSelf;
            miniMapLabelsLayer.SetActive(namesVisible);

            if (markerImage != null) markerImage.gameObject.SetActive(false);
            miniMapLayer.transform.SetAsLastSibling();
            miniMapLayer.SetActive(true);
            if (miniMapCurtainImage != null)
                miniMapCurtainImage.color = new Color(MiniMapCurtainColor.r, MiniMapCurtainColor.g, MiniMapCurtainColor.b, 0f);

            Vector2 islandCenter = GetIslandStageCenter(def.AreaKey);
            Vector2 startOffset = new Vector2(islandCenter.x - 960f, 560f - islandCenter.y);
            miniMapRestoreOffset = startOffset;
            miniMapAnimRoot.localScale = new Vector3(MiniMapStartScale, MiniMapStartScale, 1f);
            miniMapAnimRoot.anchoredPosition = startOffset;
            if (miniMapOpenRoutine != null) StopCoroutine(miniMapOpenRoutine);
            if (isActiveAndEnabled)
            {
                miniMapOpenRoutine = StartCoroutine(PlayMiniMapOpenAnim());
            }
            else
            {
                miniMapAnimRoot.localScale = Vector3.one;
                miniMapAnimRoot.anchoredPosition = Vector2.zero;
                if (miniMapCurtainImage != null)
                    miniMapCurtainImage.color = MiniMapCurtainColor;
            }
            return true;
        }

        Vector2 GetIslandStageCenter(string areaKey)
        {
            if (mapButtons != null)
            {
                foreach (var b in mapButtons)
                {
                    if (b?.Button == null || !string.Equals(b.MapId, areaKey, StringComparison.OrdinalIgnoreCase)) continue;
                    var rt = b.Button.transform as RectTransform;
                    if (rt != null)
                        return new Vector2(rt.anchoredPosition.x, -rt.anchoredPosition.y);
                }
            }
            return new Vector2(960f, 560f);
        }

        IEnumerator PlayMiniMapOpenAnim()
        {
            Vector2 startOffset = miniMapAnimRoot != null ? miniMapAnimRoot.anchoredPosition : Vector2.zero;
            float t = 0f;
            while (t < MiniMapAnimDuration && miniMapAnimRoot != null)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / MiniMapAnimDuration);
                miniMapAnimRoot.localScale = Vector3.one * Mathf.Lerp(MiniMapStartScale, 1f, k);
                miniMapAnimRoot.anchoredPosition = Vector2.Lerp(startOffset, Vector2.zero, k);
                if (miniMapCurtainImage != null)
                {
                    Color c = MiniMapCurtainColor;
                    c.a = MiniMapCurtainAlpha * k;
                    miniMapCurtainImage.color = c;
                }
                yield return null;
            }
            if (miniMapAnimRoot != null)
            {
                miniMapAnimRoot.localScale = Vector3.one;
                miniMapAnimRoot.anchoredPosition = Vector2.zero;
            }
            if (miniMapCurtainImage != null)
                miniMapCurtainImage.color = MiniMapCurtainColor;
            miniMapOpenRoutine = null;
        }

        IEnumerator PlayMiniMapCloseAnim()
        {
            Vector2 startOffset = miniMapAnimRoot != null ? miniMapAnimRoot.anchoredPosition : Vector2.zero;
            Vector3 startScale = miniMapAnimRoot != null ? miniMapAnimRoot.localScale : Vector3.one;
            float startAlpha = miniMapCurtainImage != null ? miniMapCurtainImage.color.a : MiniMapCurtainAlpha;
            float t = 0f;
            while (t < MiniMapAnimDuration && miniMapAnimRoot != null)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / MiniMapAnimDuration);
                miniMapAnimRoot.localScale = Vector3.Lerp(startScale, new Vector3(MiniMapStartScale, MiniMapStartScale, 1f), k);
                miniMapAnimRoot.anchoredPosition = Vector2.Lerp(startOffset, miniMapRestoreOffset, k);
                if (miniMapCurtainImage != null)
                {
                    Color c = MiniMapCurtainColor;
                    c.a = Mathf.Lerp(startAlpha, 0f, k);
                    miniMapCurtainImage.color = c;
                }
                yield return null;
            }
            miniMapCloseRoutine = null;
            CloseMiniMapContent();
            if (IsOpen) RefreshMarker();
        }

        void OnMiniMapSceneClicked(string sceneId, string sceneName)
        {
            if (worldMapController != null)
            {
                string mapId = SceneToMapId.TryGetValue(sceneId, out var mapped) ? mapped : sceneId;
                var def = worldMapController.Catalog?.FindById(mapId);
                if (def != null && def.Unlocked)
                {
                    worldMapController.TransitionToMap(mapId, null, () => SetOpen(false));
                    return;
                }
            }

            string title = string.IsNullOrEmpty(sceneName) ? sceneId : sceneName;
            if (hudController != null)
                hudController.ShowModal(title, "该场景尚未接入，敬请期待！");
        }

        void HideMiniMap()
        {
            if (miniMapAnimRoot == null || miniMapLayer == null || !miniMapLayer.activeSelf)
            {
                CloseMiniMapContent();
                if (IsOpen) RefreshMarker();
                return;
            }
            if (miniMapCloseRoutine != null) return;
            if (miniMapOpenRoutine != null)
            {
                StopCoroutine(miniMapOpenRoutine);
                miniMapOpenRoutine = null;
            }
            if (miniMapAnimCanvasGroup != null)
                miniMapAnimCanvasGroup.blocksRaycasts = false;
            if (isActiveAndEnabled)
                miniMapCloseRoutine = StartCoroutine(PlayMiniMapCloseAnim());
            else
                CloseMiniMapContent();
        }

        void CloseMiniMapContent(bool preserveDirectMode = false)
        {
            if (miniMapOpenRoutine != null)
            {
                StopCoroutine(miniMapOpenRoutine);
                miniMapOpenRoutine = null;
            }
            if (miniMapCloseRoutine != null)
            {
                StopCoroutine(miniMapCloseRoutine);
                miniMapCloseRoutine = null;
            }
            if (miniMapAnimRoot != null)
            {
                Destroy(miniMapAnimRoot.gameObject);
                miniMapAnimRoot = null;
            }
            miniMapAnimCanvasGroup = null;
            miniMapLabelsLayer = null;
            miniMapMarkerImage = null;
            if (miniMapAreaSprite != null)
            {
                Destroy(miniMapAreaSprite);
                miniMapAreaSprite = null;
            }
            if (miniMapAreaTexture != null)
            {
                Destroy(miniMapAreaTexture);
                miniMapAreaTexture = null;
            }
            for (int i = miniMapSceneOwned.Count - 1; i >= 0; i--)
                if (miniMapSceneOwned[i] != null) Destroy(miniMapSceneOwned[i]);
            miniMapSceneOwned.Clear();
            if (miniMapLayer != null)
                miniMapLayer.SetActive(false);
            if (directMiniMapMode && !preserveDirectMode)
            {
                directMiniMapMode = false;
                RestoreMiniMapParent();
                if (playerController != null)
                    playerController.SetMovementLocked(false);
            }
        }

        static void PlaceMiniMapRect(RectTransform rt, Rect r)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(r.x, -r.y);
            rt.sizeDelta = new Vector2(r.width, r.height);
        }

        static void StretchFull(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        sealed class MiniMapNodeHoverScale : MonoBehaviour,
            UnityEngine.EventSystems.IPointerEnterHandler,
            UnityEngine.EventSystems.IPointerExitHandler
        {
            public MiniMapNodeHoverScale LinkedPeer;

            RectTransform rt;
            Image targetImg;
            Vector2 basePos;
            float hoverScale = 1.12f;
            float liftY = 3f;
            int hoverCount;
            float blend;

            public void Configure(RectTransform targetRt, Image img, float scale, float lift)
            {
                rt = targetRt;
                targetImg = img;
                basePos = targetRt.anchoredPosition;
                hoverScale = scale;
                liftY = lift;
            }

            public void AddHover() => hoverCount++;
            public void RemoveHover() => hoverCount = Mathf.Max(0, hoverCount - 1);

            public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
            {
                AddHover();
                LinkedPeer?.AddHover();
            }

            public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData)
            {
                RemoveHover();
                LinkedPeer?.RemoveHover();
            }

            void OnDisable()
            {
                hoverCount = 0;
                blend = 0f;
                if (rt != null)
                {
                    rt.localScale = Vector3.one;
                    rt.anchoredPosition = basePos;
                }
                if (targetImg != null) targetImg.color = Color.white;
            }

            void Update()
            {
                if (rt == null) return;
                blend = Mathf.MoveTowards(blend, hoverCount > 0 ? 1f : 0f, Time.unscaledDeltaTime * 9f);
                float s = Mathf.Lerp(1f, hoverScale, blend);
                rt.localScale = new Vector3(s, s, 1f);
                rt.anchoredPosition = basePos + new Vector2(0f, liftY * blend);
                if (targetImg != null)
                    targetImg.color = Color.Lerp(Color.white, new Color(1.08f, 1.06f, 0.96f, 1f), blend);
            }
        }

        sealed class MiniMapNodeHoverForwarder : MonoBehaviour,
            UnityEngine.EventSystems.IPointerEnterHandler,
            UnityEngine.EventSystems.IPointerExitHandler
        {
            public MiniMapNodeHoverScale Target;
            public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData) => Target?.AddHover();
            public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData) => Target?.RemoveHover();
        }
    }
}
