using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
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

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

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
            overlayRoot.SetActive(open);
            if (playerController != null)
                playerController.SetMovementLocked(open);

            if (open && currentLocationText != null && worldMapController?.CurrentMap != null)
                currentLocationText.text = $"当前位置：{worldMapController.CurrentMap.Name}";

            if (open) RefreshMarker();
        }

        void OnMapClicked(string mapId)
        {
            if (worldMapController == null) return;
            if (worldMapController.LoadMap(mapId))
                SetOpen(false);
        }

        void ToggleNames()
        {
            if (areaNamesLayer != null)
                areaNamesLayer.SetActive(!areaNamesLayer.activeSelf);
        }

        void RefreshMarker()
        {
            string mapId = worldMapController?.CurrentMap?.Id;
            Button target = null;
            if (!string.IsNullOrEmpty(mapId) && mapButtons != null)
            {
                foreach (var b in mapButtons)
                {
                    if (b?.Button == null || b.MapId != mapId) continue;
                    target = b.Button;
                    break;
                }
            }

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
            if (markerImage == null || markerFrames == null || markerFrames.Length == 0) return;
            index = ((index % markerFrames.Length) + markerFrames.Length) % markerFrames.Length;
            markerFrame = index;
            markerImage.sprite = markerFrames[index];
        }

        void Update()
        {
            if (!IsOpen || markerImage == null || markerFrames == null) return;
            markerTimer += Time.unscaledDeltaTime * MarkerFps;
            if (markerTimer < 1f) return;
            int advance = (int)markerTimer;
            markerTimer -= advance;
            ApplyMarkerFrame((markerFrame + advance) % markerFrames.Length);
        }
    }
}
