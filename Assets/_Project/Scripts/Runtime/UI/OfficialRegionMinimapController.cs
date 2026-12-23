using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Data-driven Region Minimap system for WorldScene:
    /// - Repurposes the right-side button next to the center Map Orb (CB_btn_hide_player) into a "Current Region Minimap" button
    ///   with a crisp folded-map HUD icon.
    /// - When inside Aoqi City (all 18 unlocked core/city_sub scenes), opens the custom Aoqi City minimap using a zero-text base image
    ///   (ExternalData/packs/base/ui/minimaps/aoqicity_minimap_notext.png) with 100% Unity-rendered interactive nodes, bold CJK labels,
    ///   hover feedback, current-location pulsing indicator, and click-to-travel.
    /// - When outside Aoqi City, automatically reuses the official Flash area minimap (areas/area_*.png) configured in area-minimaps.json.
    /// Completely non-invasive: requires zero changes to existing .unity scene files.
    /// </summary>
    public sealed class OfficialRegionMinimapController : MonoBehaviour
    {
        public static OfficialRegionMinimapController Instance { get; private set; }

        readonly Dictionary<string, Sprite> loadedSprites = new(StringComparer.OrdinalIgnoreCase);
        readonly List<UnityEngine.Object> ownedAssets = new();
        readonly List<MinimapNodeView> activeNodeViews = new();

        JObject minimapConfig;
        WorldMapController mapCtrl;
        WorldPlayerController playerCtrl;
        WorldMapOverlayController worldMapOverlay;
        TMP_FontAsset uiFont;

        GameObject overlayRoot;
        Image mapDisplayImg;
        RectTransform mapDisplayRt;
        RectTransform nodesContainerRt;
        TMP_Text headerTitleTxt;
        TMP_Text headerLocationTxt;
        TMP_Text footerHintTxt;
        string currentRegionId;
        string currentRegionTitle;

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            var go = new GameObject("OfficialRegionMinimapController");
            DontDestroyOnLoad(go);
            go.AddComponent<OfficialRegionMinimapController>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            LoadConfig();

            SceneManager.sceneLoaded += OnSceneLoaded;
            StartCoroutine(AttachNextFrame(SceneManager.GetActiveScene()));
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            for (int i = ownedAssets.Count - 1; i >= 0; i--)
                if (ownedAssets[i] != null) Destroy(ownedAssets[i]);
            ownedAssets.Clear();
            loadedSprites.Clear();
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            StartCoroutine(AttachNextFrame(scene));
        }

        IEnumerator AttachNextFrame(Scene scene)
        {
            // Wait 1 frame so MainHudController.Start() finishes wiring its default listeners before we cleanly repurpose CB_btn_hide_player
            yield return null;
            TryAttachToScene(scene);
        }

        void Update()
        {
            if (!IsOpen) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                SetOpen(false);
                return;
            }
            // Gentle pulsing ring on the current-location node
            float pulse = 1f + 0.14f * Mathf.Sin(Time.unscaledTime * 5.2f);
            for (int i = 0; i < activeNodeViews.Count; i++)
            {
                var nv = activeNodeViews[i];
                if (nv.IsCurrent && nv.PulseRingRt != null)
                    nv.PulseRingRt.localScale = new Vector3(pulse, pulse, 1f);
            }
        }

        void LoadConfig()
        {
            string cfgPath = Path.Combine(Application.dataPath, "_Project", "Configs", "area-minimaps.json");
            if (!File.Exists(cfgPath))
            {
                Debug.LogWarning($"[RegionMinimap] Config not found at {cfgPath}");
                return;
            }
            try
            {
                minimapConfig = JObject.Parse(File.ReadAllText(cfgPath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[RegionMinimap] Failed to parse area-minimaps.json: {e.Message}");
            }
        }

        void TryAttachToScene(Scene scene)
        {
            if (!scene.IsValid() || scene.name != GameFlowManager.WorldSceneName)
            {
                overlayRoot = null;
                activeNodeViews.Clear();
                return;
            }
            if (minimapConfig == null) LoadConfig();
            if (minimapConfig == null) return;

            mapCtrl = FindObjectOfType<WorldMapController>(true);
            playerCtrl = FindObjectOfType<WorldPlayerController>(true);
            worldMapOverlay = FindObjectOfType<WorldMapOverlayController>(true);

            ResolveUiFont();
            RepurposeBottomRightButton();
            EnsureOverlayBuilt();
        }

        void ResolveUiFont()
        {
            if (uiFont != null) return;
            var anyTmp = FindObjectOfType<TMP_Text>(true);
            if (anyTmp != null && anyTmp.font != null)
                uiFont = anyTmp.font;
        }

        void RepurposeBottomRightButton()
        {
            var buttons = FindObjectsOfType<Button>(true);
            Button targetBtn = null;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] != null && buttons[i].gameObject.name == "CB_btn_hide_player")
                {
                    targetBtn = buttons[i];
                    break;
                }
            }
            if (targetBtn == null) return;

            // Replace the old eye icon with our crisp folded-map + pin HUD glyph
            string iconRel = minimapConfig.Value<string>("minimapIcon");
            Sprite iconSp = GetOrLoadMinimapSprite(iconRel);
            var img = targetBtn.GetComponent<Image>();
            if (img != null && iconSp != null)
            {
                img.sprite = iconSp;
                img.preserveAspect = true;
                var rt = targetBtn.GetComponent<RectTransform>();
                if (rt != null)
                {
                    // Keep exact center inside the white circular badge on cb_dock_bg (was 37x22 -> 30x30 square!)
                    rt.sizeDelta = new Vector2(30f, 30f);
                }
            }

            // Override legacy "屏蔽人物" locked modal listener with Current Region Minimap toggle
            targetBtn.onClick.RemoveAllListeners();
            targetBtn.onClick.AddListener(ToggleCurrentRegionMinimap);
        }

        void EnsureOverlayBuilt()
        {
            if (overlayRoot != null) return;
            Transform stageRoot = FindStageRoot();
            if (stageRoot == null) return;

            // Root full-stage dim overlay (absorbs background clicks without accidentally closing the minimap)
            overlayRoot = new GameObject("OfficialRegionMinimapOverlay", typeof(RectTransform), typeof(Image));
            overlayRoot.transform.SetParent(stageRoot, false);
            var rootRt = overlayRoot.GetComponent<RectTransform>();
            StretchFull(rootRt);

            var dimImg = overlayRoot.GetComponent<Image>();
            dimImg.color = new Color(0.03f, 0.07f, 0.14f, 0.78f);
            dimImg.raycastTarget = true;

            // Place cleanly above OfficialControlBar & OfficialWorldMapOverlay, below ESC System Menu / Modal
            Transform sysMenu = stageRoot.Find("OfficialSystemMenu");
            if (sysMenu != null)
                overlayRoot.transform.SetSiblingIndex(sysMenu.GetSiblingIndex());

            // Main translucent sapphire frame container (1680 x 980 centered inside 1920 x 1120 stage)
            var panelGo = new GameObject("MinimapPanel", typeof(RectTransform), typeof(Image));
            panelGo.transform.SetParent(overlayRoot.transform, false);
            var panelRt = panelGo.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.anchoredPosition = new Vector2(0f, 8f);
            panelRt.sizeDelta = new Vector2(1680f, 990f);

            var panelImg = panelGo.GetComponent<Image>();
            panelImg.color = new Color(0.05f, 0.11f, 0.22f, 0.92f);
            panelImg.raycastTarget = true; // swallows clicks inside the panel so background close doesn't fire

            // Subtle luminous cyan border outline
            var outline = panelGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.38f, 0.78f, 1f, 0.65f);
            outline.effectDistance = new Vector2(3f, -3f);

            // Header bar (height 68)
            var headerGo = new GameObject("HeaderBar", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(panelRt, false);
            var headerRt = headerGo.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.anchoredPosition = Vector2.zero;
            headerRt.sizeDelta = new Vector2(0f, 68f);
            headerGo.GetComponent<Image>().color = new Color(0.08f, 0.18f, 0.34f, 0.96f);

            headerTitleTxt = CreateTmp("HeaderTitle", headerRt, "奥奇城 · 区域小地图", 28, new Color(1f, 0.89f, 0.48f, 1f), TextAlignmentOptions.MidlineLeft);
            headerTitleTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            headerTitleTxt.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            headerTitleTxt.rectTransform.offsetMin = new Vector2(28f, 0f);
            headerTitleTxt.rectTransform.offsetMax = new Vector2(0f, 0f);

            headerLocationTxt = CreateTmp("HeaderLocation", headerRt, "当前位置：奥奇广场", 22, new Color(0.84f, 0.95f, 1f, 1f), TextAlignmentOptions.MidlineRight);
            headerLocationTxt.rectTransform.anchorMin = new Vector2(0.45f, 0f);
            headerLocationTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            headerLocationTxt.rectTransform.offsetMin = new Vector2(0f, 0f);
            headerLocationTxt.rectTransform.offsetMax = new Vector2(-240f, 0f);

            // Quick "世界地图" button in header
            var worldBtnGo = new GameObject("BtnOpenWorldMap", typeof(RectTransform), typeof(Image), typeof(Button));
            worldBtnGo.transform.SetParent(headerRt, false);
            var wbRt = worldBtnGo.GetComponent<RectTransform>();
            wbRt.anchorMin = new Vector2(1f, 0.5f);
            wbRt.anchorMax = new Vector2(1f, 0.5f);
            wbRt.pivot = new Vector2(1f, 0.5f);
            wbRt.anchoredPosition = new Vector2(-78f, 0f);
            wbRt.sizeDelta = new Vector2(138f, 44f);
            worldBtnGo.GetComponent<Image>().color = new Color(0.16f, 0.45f, 0.78f, 0.95f);
            var wbTxt = CreateTmp("Label", wbRt, "世界地图", 20, Color.white, TextAlignmentOptions.Center);
            StretchFull(wbTxt.rectTransform);
            var wb = worldBtnGo.GetComponent<Button>();
            wb.onClick.AddListener(() =>
            {
                SetOpen(false);
                if (worldMapOverlay != null) worldMapOverlay.SetOpen(true);
            });

            // Close button (top-right)
            var closeGo = new GameObject("BtnCloseMinimap", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(headerRt, false);
            var clRt = closeGo.GetComponent<RectTransform>();
            clRt.anchorMin = new Vector2(1f, 0.5f);
            clRt.anchorMax = new Vector2(1f, 0.5f);
            clRt.pivot = new Vector2(1f, 0.5f);
            clRt.anchoredPosition = new Vector2(-14f, 0f);
            clRt.sizeDelta = new Vector2(48f, 48f);
            var clImg = closeGo.GetComponent<Image>();
            clImg.color = new Color(0.75f, 0.22f, 0.24f, 0.95f);
            var clTxt = CreateTmp("X", clRt, "×", 30, Color.white, TextAlignmentOptions.Center);
            StretchFull(clTxt.rectTransform);
            closeGo.GetComponent<Button>().onClick.AddListener(() => SetOpen(false));

            // Map viewport area (1600 x 850)
            var mapViewportGo = new GameObject("MapViewport", typeof(RectTransform));
            mapViewportGo.transform.SetParent(panelRt, false);
            var vpRt = mapViewportGo.GetComponent<RectTransform>();
            vpRt.anchorMin = new Vector2(0f, 0f);
            vpRt.anchorMax = new Vector2(1f, 1f);
            vpRt.offsetMin = new Vector2(24f, 56f);
            vpRt.offsetMax = new Vector2(-24f, -76f);

            // Base map image (fitted cleanly inside viewport while preserving native aspect!)
            var mapImgGo = new GameObject("RegionMapImage", typeof(RectTransform), typeof(Image));
            mapImgGo.transform.SetParent(vpRt, false);
            mapDisplayRt = mapImgGo.GetComponent<RectTransform>();
            mapDisplayRt.anchorMin = new Vector2(0.5f, 0.5f);
            mapDisplayRt.anchorMax = new Vector2(0.5f, 0.5f);
            mapDisplayRt.pivot = new Vector2(0.5f, 0.5f);
            mapDisplayRt.anchoredPosition = Vector2.zero;
            mapDisplayRt.sizeDelta = new Vector2(1560f, 848f);

            mapDisplayImg = mapImgGo.GetComponent<Image>();
            mapDisplayImg.raycastTarget = false;
            mapDisplayImg.preserveAspect = false; // we explicitly compute exact fitted sizeDelta so normalized node coords align 1:1!

            // Interactive Unity Nodes & Text Labels container (exact child of RegionMapImage so normalized (nx, ny) is 100% pixel-locked!)
            var nodesGo = new GameObject("InteractiveNodesLayer", typeof(RectTransform));
            nodesGo.transform.SetParent(mapDisplayRt, false);
            nodesContainerRt = nodesGo.GetComponent<RectTransform>();
            StretchFull(nodesContainerRt);

            // Footer hint bar (height 48)
            var footerGo = new GameObject("FooterBar", typeof(RectTransform), typeof(Image));
            footerGo.transform.SetParent(panelRt, false);
            var footerRt = footerGo.GetComponent<RectTransform>();
            footerRt.anchorMin = new Vector2(0f, 0f);
            footerRt.anchorMax = new Vector2(1f, 0f);
            footerRt.pivot = new Vector2(0.5f, 0f);
            footerRt.anchoredPosition = Vector2.zero;
            footerRt.sizeDelta = new Vector2(0f, 48f);
            footerGo.GetComponent<Image>().color = new Color(0.06f, 0.14f, 0.27f, 0.96f);

            footerHintTxt = CreateTmp("FooterHint", footerRt, "点击地图上的任意地点即可快速传送（按 ESC 或右上角关闭）", 20, new Color(0.76f, 0.89f, 1f, 1f), TextAlignmentOptions.Center);
            StretchFull(footerHintTxt.rectTransform, 16f, 0f);

            overlayRoot.SetActive(false);
        }

        public void ToggleCurrentRegionMinimap()
        {
            if (IsOpen)
            {
                SetOpen(false);
                return;
            }
            // Close WorldMap if it was open
            if (worldMapOverlay != null && worldMapOverlay.IsOpen)
                worldMapOverlay.SetOpen(false);

            string regionId = ResolveCurrentRegionId();
            OpenRegion(regionId);
        }

        public void OpenRegion(string regionId)
        {
            EnsureOverlayBuilt();
            if (overlayRoot == null || minimapConfig == null) return;

            var regions = minimapConfig["regions"] as JObject;
            var regionObj = regions?[regionId] as JObject ?? regions?["aoqi_city"] as JObject;
            if (regionObj == null) return;

            currentRegionId = regionObj.Value<string>("id") ?? regionId;
            currentRegionTitle = regionObj.Value<string>("name") ?? currentRegionId;
            string imgRel = regionObj.Value<string>("image");
            float natW = Mathf.Max(1f, regionObj.Value<float>("width"));
            float natH = Mathf.Max(1f, regionObj.Value<float>("height"));

            // Fit base map image proportionally inside 1620 x 850 viewport
            const float maxW = 1620f;
            const float maxH = 850f;
            float scale = Mathf.Min(maxW / natW, maxH / natH);
            float fitW = natW * scale;
            float fitH = natH * scale;
            mapDisplayRt.sizeDelta = new Vector2(fitW, fitH);

            Sprite bgSp = GetOrLoadMinimapSprite(imgRel);
            mapDisplayImg.sprite = bgSp;
            mapDisplayImg.color = bgSp != null ? Color.white : new Color(0.10f, 0.18f, 0.30f, 1f);

            string curMapName = mapCtrl?.CurrentMap != null ? mapCtrl.CurrentMap.Name : "奥奇广场";
            string curMapId = mapCtrl?.CurrentMap != null ? mapCtrl.CurrentMap.Id : "aoqi_square";

            if (headerTitleTxt != null)
                headerTitleTxt.text = $"{currentRegionTitle} · 区域小地图";
            if (headerLocationTxt != null)
                headerLocationTxt.text = $"当前位置：{curMapName}";

            RebuildNodes(regionObj["nodes"] as JArray, fitW, fitH, curMapId);

            bool hasNodes = activeNodeViews.Count > 0;
            if (footerHintTxt != null)
            {
                footerHintTxt.text = hasNodes
                    ? $"共 {activeNodeViews.Count} 个可前往地点 — 点击任意节点即可快速传送（ESC 关闭）"
                    : $"{currentRegionTitle}（官方区域小地图预览 — 该片区子场景即将接入）";
            }

            SetOpen(true);
        }

        void RebuildNodes(JArray nodesArr, float mapW, float mapH, string curMapId)
        {
            for (int i = nodesContainerRt.childCount - 1; i >= 0; i--)
                Destroy(nodesContainerRt.GetChild(i).gameObject);
            activeNodeViews.Clear();

            if (nodesArr == null || nodesArr.Count == 0) return;

            for (int i = 0; i < nodesArr.Count; i++)
            {
                var n = nodesArr[i] as JObject;
                if (n == null) continue;

                string id = n.Value<string>("id");
                string displayName = n.Value<string>("name") ?? id;
                string desc = n.Value<string>("desc") ?? "";
                string tier = n.Value<string>("tier") ?? "sub";
                float nx = n.Value<float>("nx");
                float ny = n.Value<float>("ny");
                bool isCurrent = string.Equals(id, curMapId, StringComparison.OrdinalIgnoreCase);

                float px = nx * mapW;
                float py = -ny * mapH;
                float dotSize = tier == "hub" ? 56f : (tier == "core" ? 46f : (tier == "main" ? 40f : 34f));

                var nodeGo = new GameObject($"MinimapNode_{id}", typeof(RectTransform), typeof(Image), typeof(Button));
                nodeGo.transform.SetParent(nodesContainerRt, false);
                var nRt = nodeGo.GetComponent<RectTransform>();
                nRt.anchorMin = new Vector2(0f, 1f);
                nRt.anchorMax = new Vector2(0f, 1f);
                nRt.pivot = new Vector2(0.5f, 0.5f);
                nRt.anchoredPosition = new Vector2(px, py);
                nRt.sizeDelta = new Vector2(dotSize, dotSize);

                // Invisible-but-raycastable hit circle (visuals are our crisp ring + Unity TMP pill so zero ugly boxes!)
                var hitImg = nodeGo.GetComponent<Image>();
                hitImg.color = isCurrent
                    ? new Color(1f, 0.85f, 0.25f, 0.92f)
                    : (tier == "hub"
                        ? new Color(1f, 0.78f, 0.28f, 0.75f)
                        : (tier == "core"
                            ? new Color(0.24f, 0.76f, 1f, 0.78f)
                            : new Color(0.45f, 0.88f, 0.65f, 0.72f)));

                // Pulsing outer ring if player is currently here
                RectTransform pulseRt = null;
                if (isCurrent)
                {
                    var pulseGo = new GameObject("CurrentPulse", typeof(RectTransform), typeof(Image));
                    pulseGo.transform.SetParent(nRt, false);
                    pulseGo.transform.SetAsFirstSibling();
                    pulseRt = pulseGo.GetComponent<RectTransform>();
                    pulseRt.anchorMin = new Vector2(0.5f, 0.5f);
                    pulseRt.anchorMax = new Vector2(0.5f, 0.5f);
                    pulseRt.pivot = new Vector2(0.5f, 0.5f);
                    pulseRt.sizeDelta = new Vector2(dotSize + 20f, dotSize + 20f);
                    var pImg = pulseGo.GetComponent<Image>();
                    pImg.color = new Color(1f, 0.88f, 0.22f, 0.42f);
                    pImg.raycastTarget = false;
                }

                // Pure Unity TMP scene name pill anchored cleanly below the node!
                var pillGo = new GameObject("LabelPill", typeof(RectTransform), typeof(Image));
                pillGo.transform.SetParent(nRt, false);
                var pillRt = pillGo.GetComponent<RectTransform>();
                pillRt.anchorMin = new Vector2(0.5f, 0f);
                pillRt.anchorMax = new Vector2(0.5f, 0f);
                pillRt.pivot = new Vector2(0.5f, 1f);
                pillRt.anchoredPosition = new Vector2(0f, -4f);
                float pillW = Mathf.Max(88f, displayName.Length * 22f + 22f);
                pillRt.sizeDelta = new Vector2(pillW, 30f);

                var pillImg = pillGo.GetComponent<Image>();
                pillImg.color = isCurrent
                    ? new Color(0.86f, 0.54f, 0.06f, 0.95f)
                    : new Color(0.06f, 0.14f, 0.28f, 0.90f);
                pillImg.raycastTarget = true; // clicking the text label also teleports!

                var pillOut = pillGo.AddComponent<Outline>();
                pillOut.effectColor = isCurrent
                    ? new Color(1f, 0.95f, 0.65f, 0.95f)
                    : new Color(0.45f, 0.82f, 1f, 0.72f);
                pillOut.effectDistance = new Vector2(1.5f, -1.5f);

                string labelText = isCurrent ? $"★{displayName}" : displayName;
                var lblTxt = CreateTmp("NameText", pillRt, labelText, 18, isCurrent ? new Color(1f, 0.99f, 0.85f, 1f) : Color.white, TextAlignmentOptions.Center);
                lblTxt.raycastTarget = false;
                StretchFull(lblTxt.rectTransform, 4f, 0f);

                var btn = nodeGo.GetComponent<Button>();
                btn.transition = Selectable.Transition.None;

                string targetId = id;
                string targetName = displayName;
                string targetDesc = desc;
                btn.onClick.AddListener(() => OnNodeClicked(targetId, isCurrent));

                var hoverFx = nodeGo.AddComponent<MinimapNodeHover>();
                hoverFx.Configure(nRt, pillImg, isCurrent, () =>
                {
                    if (footerHintTxt != null)
                        footerHintTxt.text = isCurrent
                            ? $"【当前所在】{targetName} — {targetDesc}"
                            : $"{targetName} — {targetDesc}（点击立即传送）";
                }, () =>
                {
                    if (footerHintTxt != null)
                        footerHintTxt.text = $"共 {activeNodeViews.Count} 个可前往地点 — 点击任意节点即可快速传送（ESC 关闭）";
                });

                activeNodeViews.Add(new MinimapNodeView
                {
                    MapId = id,
                    IsCurrent = isCurrent,
                    PulseRingRt = pulseRt,
                });
            }
        }

        void OnNodeClicked(string targetMapId, bool isCurrent)
        {
            if (isCurrent)
            {
                SetOpen(false);
                return;
            }
            if (mapCtrl != null && mapCtrl.LoadMap(targetMapId))
                SetOpen(false);
        }

        public void SetOpen(bool open)
        {
            if (overlayRoot == null) return;
            overlayRoot.SetActive(open);
            if (playerCtrl != null)
                playerCtrl.SetMovementLocked(open);
        }

        string ResolveCurrentRegionId()
        {
            if (mapCtrl?.CurrentMap == null) return "aoqi_city";
            string id = mapCtrl.CurrentMap.Id ?? "";
            string cat = mapCtrl.CurrentMap.Category ?? "";

            if (cat == "core" || cat == "city_sub")
                return "aoqi_city";

            // Check if the current map matches any configured external region directly
            var regions = minimapConfig?["regions"] as JObject;
            if (regions != null)
            {
                if (regions[id] != null) return id;
                // Check if any region lists this map inside its nodes
                foreach (var prop in regions.Properties())
                {
                    var nodes = prop.Value["nodes"] as JArray;
                    if (nodes == null) continue;
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        if (string.Equals(nodes[i]?.Value<string>("id"), id, StringComparison.OrdinalIgnoreCase))
                            return prop.Name;
                    }
                }
            }
            return "aoqi_city";
        }

        Sprite GetOrLoadMinimapSprite(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            if (loadedSprites.TryGetValue(relPath, out var cached) && cached != null)
                return cached;

            string full = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "minimaps", relPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return null;

            try
            {
                byte[] bytes = File.ReadAllBytes(full);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, true))
                {
                    Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                ownedAssets.Add(tex);
                ownedAssets.Add(sp);
                loadedSprites[relPath] = sp;
                return sp;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[RegionMinimap] Failed to load '{full}': {e.Message}");
                return null;
            }
        }

        Transform FindStageRoot()
        {
            var go = GameObject.Find("FlashStage_1920x1120");
            if (go != null) return go.transform;
            if (worldMapOverlay != null) return worldMapOverlay.transform.parent;
            return null;
        }

        TMP_Text CreateTmp(string name, RectTransform parent, string text, float size, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (uiFont != null) tmp.font = uiFont;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.enableWordWrapping = false;
            return tmp;
        }

        static void StretchFull(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        sealed class MinimapNodeView
        {
            public string MapId;
            public bool IsCurrent;
            public RectTransform PulseRingRt;
        }
    }

    /// <summary>
    /// Crisp hover scale & highlight on each Unity-rendered minimap node.
    /// </summary>
    public sealed class MinimapNodeHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        RectTransform rt;
        Image pillImg;
        Color basePillColor;
        Color hoverPillColor;
        Action onEnter;
        Action onExit;
        bool hovered;

        public void Configure(RectTransform nodeRt, Image pill, bool isCurrent, Action enterCb, Action exitCb)
        {
            rt = nodeRt;
            pillImg = pill;
            basePillColor = pill != null ? pill.color : Color.black;
            hoverPillColor = isCurrent
                ? new Color(0.98f, 0.66f, 0.12f, 1f)
                : new Color(0.14f, 0.44f, 0.80f, 0.98f);
            onEnter = enterCb;
            onExit = exitCb;
        }

        void OnDisable()
        {
            hovered = false;
            if (rt != null) rt.localScale = Vector3.one;
            if (pillImg != null) pillImg.color = basePillColor;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            if (pillImg != null) pillImg.color = hoverPillColor;
            onEnter?.Invoke();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            if (pillImg != null) pillImg.color = basePillColor;
            onExit?.Invoke();
        }

        void Update()
        {
            if (rt == null) return;
            Vector3 target = hovered ? new Vector3(1.14f, 1.14f, 1f) : Vector3.one;
            if (Vector3.SqrMagnitude(rt.localScale - target) > 0.00001f)
            {
                float t = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
                rt.localScale = Vector3.Lerp(rt.localScale, target, t);
            }
        }
    }
}
