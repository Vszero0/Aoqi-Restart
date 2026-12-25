using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Clean, minimalist, 100% Official-UI Region Minimap for WorldScene:
    /// - Does NOT touch or modify OfficialWorldMapOverlay (leaves WorldMap's existing TouXiang indicator 100% intact).
    /// - No WorldMap background or wm_frame wrapper: renders cleanly over a soft dark dim directly on top of the live scene,
    ///   with ONLY the official Flash "返回" button (from area_resource_park.swf) to close back to the scene (+ ESC key).
    /// - Uses large, crisp official scene medallions + official blue-gold name pills + Unity TMP Chinese text + official TouXiang current-location marker.
    /// - Clicking non-interactive areas never accidentally closes the minimap.
    /// </summary>
    public sealed class OfficialRegionMinimapController : MonoBehaviour
    {
        public static OfficialRegionMinimapController Instance { get; private set; }

        readonly Dictionary<string, Sprite> loadedSprites = new(StringComparer.OrdinalIgnoreCase);
        readonly List<UnityEngine.Object> ownedAssets = new();

        JObject minimapConfig;
        WorldMapController mapCtrl;
        WorldPlayerController playerCtrl;
        WorldMapOverlayController worldMapOverlay;
        TMP_FontAsset uiFont;

        GameObject overlayRoot;
        Image mapDisplayImg;
        RectTransform mapDisplayRt;
        RectTransform nodesContainerRt;
        RectTransform minimapTouXiangRt;
        Vector2 minimapTouXiangBasePos;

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
            if (minimapTouXiangRt != null && minimapTouXiangRt.gameObject.activeSelf)
            {
                float bobY = Mathf.Sin(Time.unscaledTime * 4.5f) * 6f;
                minimapTouXiangRt.anchoredPosition = minimapTouXiangBasePos + new Vector2(0f, bobY);
            }
        }

        void LoadConfig()
        {
            string cfgPath = Path.Combine(Application.dataPath, "_Project", "Configs", "area-minimaps.json");
            if (!File.Exists(cfgPath)) return;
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
                minimapTouXiangRt = null;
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

            string iconRel = minimapConfig.Value<string>("minimapIcon");
            Sprite iconSp = GetOrLoadMinimapSprite(iconRel);
            var img = targetBtn.GetComponent<Image>();
            if (img != null && iconSp != null)
            {
                img.sprite = iconSp;
                img.preserveAspect = true;
                var rt = targetBtn.GetComponent<RectTransform>();
                if (rt != null) rt.sizeDelta = new Vector2(28f, 28f);
            }

            targetBtn.onClick.RemoveAllListeners();
            targetBtn.onClick.AddListener(ToggleCurrentRegionMinimap);
        }

        void EnsureOverlayBuilt()
        {
            if (overlayRoot != null) return;
            Transform stageRoot = FindStageRoot();
            if (stageRoot == null) return;

            Sprite officialBackUp = GetOfficialUiSprite("btnBackUp");
            Sprite officialBackOver = GetOfficialUiSprite("btnBackOver");
            Sprite officialTouXiang = GetOfficialUiSprite("touxiang");

            // Clean semi-transparent dark scrim directly over the live scene (NO wm_bg, NO wm_frame, NO background-click close!)
            overlayRoot = new GameObject("OfficialRegionMinimapOverlay", typeof(RectTransform), typeof(Image));
            overlayRoot.transform.SetParent(stageRoot, false);
            var rootRt = overlayRoot.GetComponent<RectTransform>();
            StretchFull(rootRt);

            var scrimImg = overlayRoot.GetComponent<Image>();
            scrimImg.color = new Color(0.02f, 0.06f, 0.12f, 0.62f);
            scrimImg.raycastTarget = true;

            Transform sysMenu = stageRoot.Find("OfficialSystemMenu");
            if (sysMenu != null)
                overlayRoot.transform.SetSiblingIndex(sysMenu.GetSiblingIndex());

            // Large centered region map container (uses full screen generously!)
            var mapImgGo = new GameObject("RegionMapCanvas", typeof(RectTransform), typeof(Image));
            mapImgGo.transform.SetParent(rootRt, false);
            mapDisplayRt = mapImgGo.GetComponent<RectTransform>();
            mapDisplayRt.anchorMin = new Vector2(0.5f, 0.5f);
            mapDisplayRt.anchorMax = new Vector2(0.5f, 0.5f);
            mapDisplayRt.pivot = new Vector2(0.5f, 0.5f);
            mapDisplayRt.anchoredPosition = Vector2.zero;
            mapDisplayRt.sizeDelta = new Vector2(1780f, 1014f);

            mapDisplayImg = mapImgGo.GetComponent<Image>();
            mapDisplayImg.raycastTarget = false;

            // Interactive official scene medallions + official name pills
            var nodesGo = new GameObject("InteractiveNodesLayer", typeof(RectTransform));
            nodesGo.transform.SetParent(mapDisplayRt, false);
            nodesContainerRt = nodesGo.GetComponent<RectTransform>();
            StretchFull(nodesContainerRt);

            // Official WorldMap TouXiang current-location marker (reused ONLY on this minimap, same visual size & centered style!)
            if (officialTouXiang != null)
            {
                var txGo = new GameObject("MinimapOfficialTouXiang", typeof(RectTransform), typeof(Image));
                txGo.transform.SetParent(mapDisplayRt, false);
                minimapTouXiangRt = txGo.GetComponent<RectTransform>();
                minimapTouXiangRt.anchorMin = new Vector2(0f, 1f);
                minimapTouXiangRt.anchorMax = new Vector2(0f, 1f);
                minimapTouXiangRt.pivot = new Vector2(0.5f, 0.5f);
                minimapTouXiangRt.sizeDelta = new Vector2(82f, 82f);
                var txImg = txGo.GetComponent<Image>();
                txImg.sprite = officialTouXiang;
                txImg.preserveAspect = true;
                txImg.raycastTarget = false;
                txGo.SetActive(false);
            }

            // ONLY ONE CONTROL BUTTON: official Flash AreaMap "返回" button (top-right, closes minimap cleanly!)
            if (officialBackUp != null)
            {
                var backGo = new GameObject("RM_BtnBack", typeof(RectTransform), typeof(Image), typeof(Button));
                backGo.transform.SetParent(rootRt, false);
                PlaceTopLeft(backGo.GetComponent<RectTransform>(), 1712f, 28f, 172f, 78f);
                var bImg = backGo.GetComponent<Image>();
                bImg.sprite = officialBackUp;
                bImg.preserveAspect = true;
                var bBtn = backGo.GetComponent<Button>();
                bBtn.transition = Selectable.Transition.None;
                bBtn.onClick.AddListener(() => SetOpen(false));
                var bFx = backGo.AddComponent<UiHoverJuicyButton>();
                bFx.Configure(bBtn, 1.06f, 0.96f, 0f, officialBackOver, centerPivot: true, bright: false, preserveAspect: true);
            }

            overlayRoot.SetActive(false);
        }

        public void ToggleCurrentRegionMinimap()
        {
            if (IsOpen)
            {
                SetOpen(false);
                return;
            }
            if (worldMapOverlay != null && worldMapOverlay.IsOpen)
            {
                worldMapOverlay.SetOpen(false);
                return;
            }

            OpenRegion(ResolveCurrentRegionId());
        }

        public void OpenRegion(string regionId)
        {
            // For all 18 official external areas (e.g. area_forest), delegate directly to WorldMapOverlayController's
            // official area minimap (single official Back button, all labels, interactive scene icons, TouXiang marker).
            if (!string.IsNullOrEmpty(regionId)
                && !string.Equals(regionId, "aoqi_city", StringComparison.OrdinalIgnoreCase)
                && worldMapOverlay != null
                && worldMapOverlay.OpenAreaMiniMapDirect(regionId))
            {
                return;
            }

            EnsureOverlayBuilt();
            if (overlayRoot == null || minimapConfig == null) return;

            var regions = minimapConfig["regions"] as JObject;
            var regionObj = regions?[regionId] as JObject ?? regions?["aoqi_city"] as JObject;
            if (regionObj == null) return;

            string imgRel = regionObj.Value<string>("image");
            float natW = Mathf.Max(1f, regionObj.Value<float>("width"));
            float natH = Mathf.Max(1f, regionObj.Value<float>("height"));

            // Fill screen cleanly with generous size (up to 1800 x 1030 on 1920 x 1120 stage)
            const float maxW = 1800f;
            const float maxH = 1030f;
            float scale = Mathf.Min(maxW / natW, maxH / natH);
            float fitW = natW * scale;
            float fitH = natH * scale;
            mapDisplayRt.sizeDelta = new Vector2(fitW, fitH);

            Sprite bgSp = GetOrLoadMinimapSprite(imgRel);
            mapDisplayImg.sprite = bgSp;
            mapDisplayImg.color = Color.white;

            string curMapId = mapCtrl?.CurrentMap != null ? mapCtrl.CurrentMap.Id : "aoqi_square";
            RebuildOfficialNodes(regionObj["nodes"] as JArray, fitW, fitH, curMapId);
            SetOpen(true);
        }

        void RebuildOfficialNodes(JArray nodesArr, float mapW, float mapH, string curMapId)
        {
            for (int i = nodesContainerRt.childCount - 1; i >= 0; i--)
                Destroy(nodesContainerRt.GetChild(i).gameObject);

            if (minimapTouXiangRt != null)
                minimapTouXiangRt.gameObject.SetActive(false);

            if (nodesArr == null || nodesArr.Count == 0) return;

            Sprite officialPillSp = GetOfficialUiSprite("pillNormal");

            for (int i = 0; i < nodesArr.Count; i++)
            {
                var n = nodesArr[i] as JObject;
                if (n == null) continue;

                string id = n.Value<string>("id");
                string displayName = n.Value<string>("name") ?? id;
                string tier = n.Value<string>("tier") ?? "sub";
                string iconRel = n.Value<string>("icon");
                float nx = n.Value<float>("nx");
                float ny = n.Value<float>("ny");
                bool isCurrent = string.Equals(id, curMapId, StringComparison.OrdinalIgnoreCase);

                float px = nx * mapW;
                float py = -ny * mapH;
                // Generous, official-scale circular medallions matching wm_core_*.png presence!
                float iconW = tier == "hub" ? 168f : (tier == "core" ? 150f : (tier == "main" ? 138f : 126f));
                float iconH = iconW * (140f / 159f);

                var nodeGo = new GameObject($"RM_Node_{id}", typeof(RectTransform), typeof(Image), typeof(Button));
                nodeGo.transform.SetParent(nodesContainerRt, false);
                var nRt = nodeGo.GetComponent<RectTransform>();
                nRt.anchorMin = new Vector2(0f, 1f);
                nRt.anchorMax = new Vector2(0f, 1f);
                nRt.pivot = new Vector2(0.5f, 0.5f);
                nRt.anchoredPosition = new Vector2(px, py);
                nRt.sizeDelta = new Vector2(iconW, iconH);

                var iconImg = nodeGo.GetComponent<Image>();
                iconImg.sprite = GetOrLoadMinimapSprite(iconRel);
                iconImg.preserveAspect = true;

                // Official Flash blue-gold name pill anchored cleanly across the bottom of the dome!
                var pillGo = new GameObject("OfficialNamePill", typeof(RectTransform), typeof(Image));
                pillGo.transform.SetParent(nRt, false);
                var pillRt = pillGo.GetComponent<RectTransform>();
                pillRt.anchorMin = new Vector2(0.5f, 0f);
                pillRt.anchorMax = new Vector2(0.5f, 0f);
                pillRt.pivot = new Vector2(0.5f, 0.5f);
                pillRt.anchoredPosition = new Vector2(0f, 16f);
                float pillW = Mathf.Max(iconW * 0.94f, displayName.Length * 22f + 34f);
                float pillH = 42f;
                pillRt.sizeDelta = new Vector2(pillW, pillH);

                var pillImg = pillGo.GetComponent<Image>();
                pillImg.sprite = officialPillSp;
                pillImg.color = Color.white;
                pillImg.raycastTarget = true;

                var lblTxt = CreateTmp("NameText", pillRt, displayName, 21, Color.white, TextAlignmentOptions.Center);
                lblTxt.raycastTarget = false;
                StretchFull(lblTxt.rectTransform, 6f, 2f);

                // Reuse official TouXiang centered right on the current scene medallion (exact WorldMap look!)
                if (isCurrent && minimapTouXiangRt != null)
                {
                    minimapTouXiangBasePos = new Vector2(px, py + 8f);
                    minimapTouXiangRt.anchoredPosition = minimapTouXiangBasePos;
                    minimapTouXiangRt.SetAsLastSibling();
                    minimapTouXiangRt.gameObject.SetActive(true);
                }

                var btn = nodeGo.GetComponent<Button>();
                btn.transition = Selectable.Transition.None;

                string targetId = id;
                btn.onClick.AddListener(() => OnNodeClicked(targetId, isCurrent));

                var fx = nodeGo.AddComponent<UiHoverJuicyButton>();
                fx.Configure(btn, 1.10f, 0.96f, 4f, null, centerPivot: true, bright: true, preserveAspect: true);
            }
        }

        void OnNodeClicked(string targetMapId, bool isCurrent)
        {
            if (isCurrent)
            {
                SetOpen(false);
                return;
            }
            if (mapCtrl != null)
                mapCtrl.TransitionToMap(targetMapId, null, () => SetOpen(false));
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
            string parentId = mapCtrl.CurrentMap.ParentMapId ?? "";

            var regions = minimapConfig?["regions"] as JObject;
            // If this sub-scene belongs to an external area (e.g. windbellcrossing -> area_forest), open that official area minimap!
            if (regions != null && !string.IsNullOrEmpty(parentId) && parentId.StartsWith("area_", StringComparison.OrdinalIgnoreCase) && regions[parentId] != null)
                return parentId;

            if (cat == "core" || cat == "city_sub")
                return "aoqi_city";

            if (regions != null)
            {
                if (regions[id] != null) return id;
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

        Sprite GetOfficialUiSprite(string key)
        {
            string rel = minimapConfig?["officialUi"]?[key]?.Value<string>();
            return GetOrLoadMinimapSprite(rel);
        }

        Sprite GetOrLoadMinimapSprite(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            return LoadExternalSprite(Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "minimaps", relPath.Replace('/', Path.DirectorySeparatorChar)));
        }

        Sprite LoadExternalSprite(string fullPath)
        {
            if (loadedSprites.TryGetValue(fullPath, out var cached) && cached != null)
                return cached;
            if (!File.Exists(fullPath)) return null;

            try
            {
                byte[] bytes = File.ReadAllBytes(fullPath);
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
                loadedSprites[fullPath] = sp;
                return sp;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[RegionMinimap] Failed to load '{fullPath}': {e.Message}");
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

        static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static void StretchFull(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }
    }
}
