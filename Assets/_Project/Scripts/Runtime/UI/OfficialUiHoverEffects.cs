using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Automatically enhances TitleScene & WorldScene with 1:1 official Flash hover effects (no synthetic SFX):
    /// - ControlBar center Map Orb (CB_btn_map): real 40-frame official Flash Over animation (glowing orb + additive flash sweep + dual radar ripples + bobbing pin), 1:1 stage-aligned with zero deformation; official dark-blue strip above orb + white side discs behind music/hide-player buttons
    /// - ControlBar & Login buttons: exact official 1.03x~1.05x center-pivot scale, glow highlight, press bounce, official Over sprite swaps (aspect-preserved)
    /// - WorldMap 7 bottom core landmarks (WM_Core_*): real 11-frame official Flash MovieClip (rest on frame 1, hover plays frames 2..6 and holds frame 6, exit plays frames 7..11 back to frame 1)
    /// - WorldMap 21 Page-1 islands: official glowing island Over sprites ABOVE WM_AreaNamesLayer + per-island red label splitting so the hovered island's red name hides cleanly (zero duplicate text)
    /// - Official Show/Hide Scene Names 2-frame toggle sync
    /// Completely non-invasive: requires zero changes to existing .unity scene files.
    /// </summary>
    public sealed class OfficialUiHoverManager : MonoBehaviour
    {
        public static OfficialUiHoverManager Instance { get; private set; }

        readonly Dictionary<string, Sprite> loadedSprites = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Texture2D> loadedTextures = new(StringComparer.OrdinalIgnoreCase);
        readonly List<UnityEngine.Object> ownedAssets = new();

        JObject hoverManifest;
        Sprite[] cachedBtnMapFrames;
        readonly Dictionary<string, Sprite[]> cachedCoreAnimFrames = new(StringComparer.OrdinalIgnoreCase);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            var go = new GameObject("OfficialUiHoverManager");
            DontDestroyOnLoad(go);
            go.AddComponent<OfficialUiHoverManager>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            LoadManifest();

            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplyToActiveScene(SceneManager.GetActiveScene());
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            for (int i = ownedAssets.Count - 1; i >= 0; i--)
                if (ownedAssets[i] != null) Destroy(ownedAssets[i]);
            ownedAssets.Clear();
            loadedSprites.Clear();
            loadedTextures.Clear();
            cachedBtnMapFrames = null;
            cachedCoreAnimFrames.Clear();
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            StartCoroutine(ApplyNextFrame(scene));
        }

        IEnumerator ApplyNextFrame(Scene scene)
        {
            yield return null;
            ApplyToActiveScene(scene);
        }

        void LoadManifest()
        {
            string hoverDir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "hover");
            string manifestPath = Path.Combine(hoverDir, "hover_manifest.json");
            if (!File.Exists(manifestPath)) return;

            try
            {
                hoverManifest = JObject.Parse(File.ReadAllText(manifestPath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OfficialUiHover] Failed to parse hover_manifest.json: {e.Message}");
            }
        }

        Texture2D GetOrLoadHoverTexture(string relPath, bool readable = false)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            string key = readable ? relPath + "|r" : relPath;
            if (loadedTextures.TryGetValue(key, out var cached) && cached != null)
                return cached;

            string full = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "hover", relPath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return null;

            try
            {
                byte[] bytes = File.ReadAllBytes(full);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, !readable))
                {
                    Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                ownedAssets.Add(tex);
                loadedTextures[key] = tex;
                return tex;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OfficialUiHover] Failed to load texture '{full}': {e.Message}");
                return null;
            }
        }

        Sprite GetOrLoadHoverSprite(string relPath, bool readable = false)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            string key = readable ? relPath + "|r" : relPath;
            if (loadedSprites.TryGetValue(key, out var cached) && cached != null)
                return cached;

            var tex = GetOrLoadHoverTexture(relPath, readable);
            if (tex == null) return null;

            var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            ownedAssets.Add(sp);
            loadedSprites[key] = sp;
            return sp;
        }

        Sprite[] GetOrSliceBtnMapFrames(out JObject animSpec)
        {
            animSpec = hoverManifest?["btnMapAnim"] as JObject;
            if (animSpec == null) return null;
            if (cachedBtnMapFrames != null && cachedBtnMapFrames.Length > 0)
                return cachedBtnMapFrames;

            string file = animSpec.Value<string>("file");
            int cellW = animSpec.Value<int>("w");
            int cellH = animSpec.Value<int>("h");
            int cols = animSpec.Value<int>("cols");
            int rows = animSpec.Value<int>("rows");
            int frameCount = animSpec.Value<int>("frameCount");

            var tex = GetOrLoadHoverTexture(file, readable: false);
            if (tex == null || cellW <= 0 || cellH <= 0 || cols <= 0 || rows <= 0 || frameCount <= 0)
                return null;

            var frames = new Sprite[frameCount];
            for (int i = 0; i < frameCount; i++)
            {
                int r = i / cols;
                int c = i % cols;
                // Unity texture Y=0 is at the bottom, whereas our PNG grid puts row 0 at the top!
                float px = c * cellW;
                float py = tex.height - (r + 1) * cellH;
                if (px < 0 || py < 0 || px + cellW > tex.width || py + cellH > tex.height)
                    continue;
                var sp = Sprite.Create(tex, new Rect(px, py, cellW, cellH), new Vector2(0.5f, 0.5f), 100f);
                ownedAssets.Add(sp);
                frames[i] = sp;
            }
            cachedBtnMapFrames = frames;
            return cachedBtnMapFrames;
        }

        Sprite[] GetOrSliceCoreFrames(string key, JObject animSpec)
        {
            if (cachedCoreAnimFrames.TryGetValue(key, out var cached) && cached != null && cached.Length > 0)
                return cached;

            string file = animSpec.Value<string>("file");
            int cellW = animSpec.Value<int>("cellW");
            int cellH = animSpec.Value<int>("cellH");
            int cols = animSpec.Value<int>("cols");
            int rows = animSpec.Value<int>("rows");
            int frameCount = animSpec.Value<int>("frameCount");

            var tex = GetOrLoadHoverTexture(file, readable: false);
            if (tex == null || cellW <= 0 || cellH <= 0 || cols <= 0 || rows <= 0 || frameCount <= 0)
                return null;

            var frames = new Sprite[frameCount];
            for (int i = 0; i < frameCount; i++)
            {
                int r = i / cols;
                int c = i % cols;
                float px = c * cellW;
                float py = tex.height - (r + 1) * cellH;
                if (px < 0 || py < 0 || px + cellW > tex.width || py + cellH > tex.height)
                    continue;
                var sp = Sprite.Create(tex, new Rect(px, py, cellW, cellH), new Vector2(0.5f, 0.5f), 100f);
                ownedAssets.Add(sp);
                frames[i] = sp;
            }
            cachedCoreAnimFrames[key] = frames;
            return frames;
        }

        void ApplyToActiveScene(Scene scene)
        {
            if (!scene.IsValid()) return;
            string sname = scene.name;
            if (sname == GameFlowManager.TitleSceneName)
            {
                EnhanceTitleScene();
            }
            else if (sname == GameFlowManager.WorldSceneName)
            {
                EnhanceWorldScene();
            }
        }

        void EnhanceTitleScene()
        {
            var buttons = FindObjectsOfType<Button>(true);
            foreach (var btn in buttons)
            {
                string nm = btn.gameObject.name;
                if (nm.StartsWith("SavePedestal_", StringComparison.Ordinal))
                {
                    var av = btn.transform.Find("CharacterAvatar") as RectTransform;
                    var ped = btn.transform.Find("PedestalBase")?.GetComponent<Image>();
                    var h = EnsureComponent<SavePedestalHoverEffect>(btn.gameObject);
                    h.Configure(av, ped);
                    continue;
                }

                if (nm == "Btn_AQLogin" || nm == "Btn_Register" || nm == "Btn_OtherDelete")
                {
                    // The title controller sets the final positions and draws live text after scene load.
                    AttachJuicyButton(btn, 1.04f, 0.97f, 0f, null, centerPivot: true, brightOnHover: false, preserveAspect: false);
                }
                else if (nm == "BtnConfirmCreate" || nm == "BtnCancelCreate" || nm == "PickBoyButton" || nm == "PickGirlButton")
                {
                    AttachJuicyButton(btn, 1.06f, 0.96f, 0f, null, centerPivot: false, brightOnHover: true, preserveAspect: false);
                }
            }
        }

        void EnhanceWorldScene()
        {
            var buttons = FindObjectsOfType<Button>(true);
            foreach (var btn in buttons)
            {
                string nm = btn.gameObject.name;

                // Qiqi has her own animated floating controller; only add gentle hover scale without touching pivot/position!
                if (nm == "CB_btn_qiqi")
                {
                    AttachJuicyButton(btn, 1.12f, 0.96f, 0f, null, centerPivot: false, brightOnHover: false, preserveAspect: false);
                    continue;
                }

                // Official Flash Center Map Orb: genuine 40-frame Flash Over animation (glow + sheen + dual radar rings + bobbing pin)
                if (nm == "CB_btn_map")
                {
                    SetupBtnMapOfficialAnimation(btn);
                    continue;
                }

                if (nm == "CB_btn_mail" || nm == "CB_btn_rank")
                {
                    AttachJuicyButton(btn, 1.10f, 0.97f, 3f, null, centerPivot: true, brightOnHover: true, preserveAspect: false);
                }
                else if (nm.StartsWith("CB_btn_", StringComparison.Ordinal))
                {
                    // Chat, League, Friend, Usercard, Pet, Formation, Develop, Farm, BaiXing (official 1.14x!), VIP, Music, HidePlayer
                    AttachJuicyButton(btn, 1.14f, 0.97f, 3f, null, centerPivot: true, brightOnHover: true, preserveAspect: false);
                }
                // Official WorldMap 7 Core Bottom Landmarks: exact 1.00x calibrated F2 glow + official Flash 1.00 -> 1.10 -> 1.00 animation!
                else if (nm.StartsWith("WM_Core_", StringComparison.Ordinal))
                {
                    SetupCoreLandmarkOfficialHover(btn);
                }
                else if (nm == "WM_BtnClose")
                {
                    Sprite overSp = GetButtonOverSprite("WM_BtnClose");
                    AttachJuicyButton(btn, 1.09f, 0.95f, 0f, overSp, centerPivot: true, brightOnHover: false, preserveAspect: true);
                }
                else if (nm == "WM_BtnShowNames")
                {
                    AttachJuicyButton(btn, 1.04f, 0.97f, 0f, null, centerPivot: true, brightOnHover: true, preserveAspect: true);
                    SetupShowNamesTwoFrameToggle(btn);
                }
                else if (nm == "ModalOkButton" || nm.StartsWith("BtnSys", StringComparison.Ordinal))
                {
                    AttachJuicyButton(btn, 1.05f, 0.96f, 0f, null, centerPivot: false, brightOnHover: true, preserveAspect: false);
                }
            }

            SetupWorldMap21GlowingIslands();
            SetupDockExtras(buttons);
        }

        void SetupBtnMapOfficialAnimation(Button btn)
        {
            // Restore official 1:1 stage rect of the map orb (DefineButton2_384 is scaled 1.15 in ControlBar_Res)
            var baseSpec = hoverManifest?["btnMapBase"] as JObject;
            var rt = btn.GetComponent<RectTransform>();
            if (baseSpec != null && rt != null)
            {
                float bx = baseSpec.Value<float>("x");
                float by = baseSpec.Value<float>("y");
                float bw = baseSpec.Value<float>("w");
                float bh = baseSpec.Value<float>("h");
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(bx, -by);
                rt.sizeDelta = new Vector2(bw, bh);

                // Keep CurrentMapName inside the official dark-blue strip (stage y 1090..1118)
                var label = rt.Find("CurrentMapName") as RectTransform;
                if (label != null)
                    label.anchoredPosition = new Vector2(0f, (by + bh) - 1118f);

                // Official z-order: orb (depth 145) < dark-blue strip (207) < white discs (236/247) < music/hide (245/256)
                var musicBtn = FindButtonByName("CB_btn_music");
                if (musicBtn != null && musicBtn.transform.parent == rt.parent
                    && musicBtn.transform.GetSiblingIndex() < rt.GetSiblingIndex())
                    rt.SetSiblingIndex(musicBtn.transform.GetSiblingIndex());

                SetupDockMapStrip(rt, bx, by);
            }

            var frames = GetOrSliceBtnMapFrames(out var animSpec);
            if (frames == null || animSpec == null)
            {
                // Graceful fallback if hover sheet is missing: gentle scale without any sprite distortion
                AttachJuicyButton(btn, 1.05f, 0.97f, 2f, null, centerPivot: true, brightOnHover: true, preserveAspect: true);
                return;
            }

            float animX = animSpec.Value<float>("x");
            float animY = animSpec.Value<float>("y");
            float animW = animSpec.Value<float>("w");
            float animH = animSpec.Value<float>("h");
            float fps = Mathf.Max(12f, animSpec.Value<float>("fps"));

            var anim = EnsureComponent<OfficialBtnMapHoverAnim>(btn.gameObject);
            anim.Configure(btn, rt, frames, animX, animY, animW, animH, fps);
        }

        Button FindButtonByName(string name)
        {
            foreach (var b in FindObjectsOfType<Button>(true))
                if (b.gameObject.name == name) return b;
            return null;
        }

        void SetupDockMapStrip(RectTransform mapRt, float baseX, float baseY)
        {
            var spec = hoverManifest?["dockMapStrip"] as JObject;
            if (spec == null || mapRt == null || mapRt.Find("CB_MapStrip") != null) return;
            Sprite sp = GetOrLoadHoverSprite(spec.Value<string>("file"));
            if (sp == null) return;

            var go = new GameObject("CB_MapStrip", typeof(RectTransform), typeof(Image));
            var t = go.GetComponent<RectTransform>();
            t.SetParent(mapRt, false);
            t.anchorMin = new Vector2(0f, 1f);
            t.anchorMax = new Vector2(0f, 1f);
            t.pivot = new Vector2(0f, 1f);
            t.anchoredPosition = new Vector2(spec.Value<float>("x") - baseX, -(spec.Value<float>("y") - baseY));
            t.sizeDelta = new Vector2(spec.Value<float>("w"), spec.Value<float>("h"));

            var img = go.GetComponent<Image>();
            img.sprite = sp;
            img.raycastTarget = false;
            img.preserveAspect = false;

            // Above the animated orb overlay, below CurrentMapName label
            var label = mapRt.Find("CurrentMapName");
            if (label != null) t.SetSiblingIndex(label.GetSiblingIndex());
            else t.SetAsLastSibling();
        }

        void SetupDockExtras(Button[] buttons)
        {
            var arr = hoverManifest?["dockSideDiscs"] as JArray;
            if (arr == null) return;

            Button mapBtn = null;
            foreach (var b in buttons)
                if (b != null && b.gameObject.name == "CB_btn_map") { mapBtn = b; break; }
            if (mapBtn == null || mapBtn.transform.parent == null) return;

            // Official depth: strip (207) < white discs (236/247) < music/hide buttons (245/256)
            // Insert both discs right after the map orb subtree (which contains the strip overlay) so they render above it.
            var parent = mapBtn.transform.parent;
            int insertIndex = mapBtn.transform.GetSiblingIndex() + 1;
            foreach (var token in arr)
            {
                if (token is not JObject spec) continue;
                string goName = "CB_SideDisc_" + spec.Value<string>("beforeButton");
                if (parent.Find(goName) != null) continue;
                Sprite sp = GetOrLoadHoverSprite(spec.Value<string>("file"));
                if (sp == null) continue;

                var go = new GameObject(goName, typeof(RectTransform), typeof(Image));
                var t = go.GetComponent<RectTransform>();
                t.SetParent(parent, false);
                t.anchorMin = new Vector2(0f, 1f);
                t.anchorMax = new Vector2(0f, 1f);
                t.pivot = new Vector2(0f, 1f);
                t.anchoredPosition = new Vector2(spec.Value<float>("x"), -spec.Value<float>("y"));
                t.sizeDelta = new Vector2(spec.Value<float>("w"), spec.Value<float>("h"));

                var img = go.GetComponent<Image>();
                img.sprite = sp;
                img.raycastTarget = false;
                img.preserveAspect = false;
                t.SetSiblingIndex(insertIndex);
                insertIndex++;
            }

            // Music / hide-player buttons were created before the map orb in the scene, so they render under the discs.
            // Move both right after the discs (official order: music 245 < hide 256).
            int after = mapBtn.transform.GetSiblingIndex() + 1;
            while (after < parent.childCount && parent.GetChild(after).name.StartsWith("CB_SideDisc_", StringComparison.Ordinal))
                after++;
            var music = FindButtonByName("CB_btn_music");
            var hide = FindButtonByName("CB_btn_hide_player");
            if (music != null && music.transform.parent == parent)
                music.transform.SetSiblingIndex(after++);
            if (hide != null && hide.transform.parent == parent)
                hide.transform.SetSiblingIndex(after++);
        }

        void SetupCoreLandmarkOfficialHover(Button btn)
        {
            var animSpec = hoverManifest?["worldmapCoreAnim"]?[btn.gameObject.name] as JObject;
            if (animSpec != null)
            {
                var frames = GetOrSliceCoreFrames(btn.gameObject.name, animSpec);
                if (frames != null && frames.Length > 0)
                {
                    float offsetX = animSpec.Value<float>("offsetX");
                    float offsetY = animSpec.Value<float>("offsetY");
                    float cellW = animSpec.Value<float>("cellW");
                    float cellH = animSpec.Value<float>("cellH");
                    float fps = Mathf.Max(12f, animSpec.Value<float>("fps"));
                    var coreAnim = EnsureComponent<OfficialCoreLandmarkHoverAnim>(btn.gameObject);
                    coreAnim.Configure(btn, frames, cellW, cellH, offsetX, offsetY, fps);
                    return;
                }
            }

            var spec = hoverManifest?["worldmapCoreHover"]?[btn.gameObject.name] as JObject;
            Sprite hoverSp = spec != null ? GetOrLoadHoverSprite(spec.Value<string>("file")) : null;

            float offX = 0f, offY = 0f;
            float hoverW = 0f, hoverH = 0f;
            if (spec != null)
            {
                float hx = spec.Value<float>("x");
                float hy = spec.Value<float>("y");
                hoverW = spec.Value<float>("w");
                hoverH = spec.Value<float>("h");
                float nx = spec.Value<float>("normalX");
                float ny = spec.Value<float>("normalY");
                float nw = spec.Value<float>("normalW");
                float nh = spec.Value<float>("normalH");
                // Center delta in Unity UI space (Y up = -stageY)
                offX = (hx + hoverW * 0.5f) - (nx + nw * 0.5f);
                offY = -((hy + hoverH * 0.5f) - (ny + nh * 0.5f));
            }

            bool warmTintFallback = string.Equals(btn.gameObject.name, "WM_Core_zhanshenshengdian", StringComparison.Ordinal);
            var coreFx = EnsureComponent<OfficialCoreLandmarkHover>(btn.gameObject);
            coreFx.Configure(btn, hoverSp, offX, offY, hoverW, hoverH, warmTintFallback);
        }

        Sprite GetButtonOverSprite(string uiKey)
        {
            var token = hoverManifest?["buttonOver"]?[uiKey];
            if (token == null) return null;
            return GetOrLoadHoverSprite(token.Value<string>("file"));
        }

        void SetupShowNamesTwoFrameToggle(Button btn)
        {
            var toggleObj = hoverManifest?["showNamesToggle"];
            if (toggleObj == null) return;
            Sprite spShow = GetOrLoadHoverSprite(toggleObj["frame1_show"]?.Value<string>("file"));
            Sprite spHide = GetOrLoadHoverSprite(toggleObj["frame2_hide"]?.Value<string>("file"));
            if (spShow == null || spHide == null) return;

            var overlay = FindObjectOfType<WorldMapOverlayController>(true);
            Transform namesLayer = overlay != null ? FindChildRecursive(overlay.transform, "WM_AreaNamesLayer") : null;
            if (namesLayer == null) return;

            var img = btn.GetComponent<Image>();
            if (img != null) img.preserveAspect = true;

            var toggler = EnsureComponent<ShowNamesFrameSync>(btn.gameObject);
            toggler.Configure(img, namesLayer.gameObject, spShow, spHide);
        }

        void SetupWorldMap21GlowingIslands()
        {
            var islandsObj = hoverManifest?["worldmapIslands"] as JObject;
            if (islandsObj == null || islandsObj.Count == 0) return;

            var mapCtrl = FindObjectOfType<WorldMapController>(true);
            var overlayCtrl = FindObjectOfType<WorldMapOverlayController>(true);
            if (overlayCtrl == null) return;

            Transform wmRoot = FindChildRecursive(overlayCtrl.transform, "OfficialWorldMapOverlay");
            if (wmRoot == null) return;

            // Disable any legacy Page-2-only phantom island if built into the scene
            Transform legacyPage2 = wmRoot.Find("WM_Island_area_bianjiezhidao");
            if (legacyPage2 != null)
                legacyPage2.gameObject.SetActive(false);

            Transform existingContainer = wmRoot.Find("WM_IslandsHoverLayer");
            if (existingContainer != null) return; // already built

            // Step A: Split monolithic WM_AreaNamesLayer into 21 individual official red labels as children of WM_AreaNamesLayer!
            // Keeping them under WM_AreaNamesLayer means WM_BtnShowNames (SetActive) automatically toggles all 21 labels together,
            // while hovering island X can cleanly hide ONLY island X's red label (zero duplicate red+blue text!).
            var areaNameLabels = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
            Transform namesLayer = wmRoot.Find("WM_AreaNamesLayer");
            var areaNamesObj = hoverManifest?["worldmapAreaNames"] as JObject;
            if (namesLayer != null && areaNamesObj != null && areaNamesObj.Count > 0)
            {
                int builtLabels = 0;
                foreach (var prop in areaNamesObj.Properties())
                {
                    string areaId = prop.Name;
                    var r = (JObject)prop.Value;
                    Sprite labelSp = GetOrLoadHoverSprite(r.Value<string>("file"));
                    if (labelSp == null) continue;

                    var lblGo = new GameObject($"WM_AreaName_{areaId}", typeof(RectTransform), typeof(Image));
                    lblGo.transform.SetParent(namesLayer, false);
                    var lrt = lblGo.GetComponent<RectTransform>();
                    lrt.anchorMin = new Vector2(0f, 1f);
                    lrt.anchorMax = new Vector2(0f, 1f);
                    lrt.pivot = new Vector2(0.5f, 0.5f);
                    float lx = r.Value<float>("x");
                    float ly = r.Value<float>("y");
                    float lw = r.Value<float>("w");
                    float lh = r.Value<float>("h");
                    lrt.anchoredPosition = new Vector2(lx + lw * 0.5f, -(ly + lh * 0.5f));
                    lrt.sizeDelta = new Vector2(lw, lh);

                    var limg = lblGo.GetComponent<Image>();
                    limg.sprite = labelSp;
                    limg.color = Color.white;
                    limg.raycastTarget = false;

                    areaNameLabels[areaId] = limg;
                    builtLabels++;
                }

                // Disable monolithic static wm_area_names.png once individual per-island labels are mounted
                if (builtLabels > 0)
                {
                    var monoImg = namesLayer.GetComponent<Image>();
                    if (monoImg != null) monoImg.enabled = false;
                }
            }

            // Step B: Place WM_IslandsHoverLayer ABOVE WM_AreaNamesLayer and BELOW WM_Frame / WM_Core_* (matching official Flash depth order!)
            var containerGo = new GameObject("WM_IslandsHoverLayer", typeof(RectTransform));
            containerGo.transform.SetParent(wmRoot, false);
            var cRt = containerGo.GetComponent<RectTransform>();
            cRt.anchorMin = Vector2.zero;
            cRt.anchorMax = Vector2.one;
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;

            if (namesLayer != null)
                containerGo.transform.SetSiblingIndex(namesLayer.GetSiblingIndex() + 1);
            else
                containerGo.transform.SetSiblingIndex(1);

            foreach (var prop in islandsObj.Properties())
            {
                string areaId = prop.Name;
                var r = (JObject)prop.Value;
                string file = r.Value<string>("file");
                float x = r.Value<float>("x");
                float y = r.Value<float>("y");
                float w = r.Value<float>("w");
                float h = r.Value<float>("h");

                // Readable sprite so alphaHitTestMinimumThreshold enables pixel-accurate island hover!
                Sprite glowSp = GetOrLoadHoverSprite(file, readable: true);
                if (glowSp == null) continue;

                areaNameLabels.TryGetValue(areaId, out Image matchingRedLabel);

                // Upgrade existing WM_Island_<areaId> hit object in-place if present so nothing duplicates
                Transform existingIsland = wmRoot.Find($"WM_Island_{areaId}");
                if (existingIsland != null)
                {
                    existingIsland.SetParent(cRt, false);
                    var eRt = existingIsland.GetComponent<RectTransform>();
                    eRt.anchorMin = new Vector2(0f, 1f);
                    eRt.anchorMax = new Vector2(0f, 1f);
                    eRt.pivot = new Vector2(0.5f, 0.5f);
                    eRt.anchoredPosition = new Vector2(x + w * 0.5f, -(y + h * 0.5f));
                    eRt.sizeDelta = new Vector2(w, h);

                    var eImg = existingIsland.GetComponent<Image>();
                    if (eImg != null)
                    {
                        eImg.sprite = glowSp;
                        eImg.color = new Color(1f, 1f, 1f, 0.002f);
                        eImg.alphaHitTestMinimumThreshold = 0.08f;
                    }
                    var eBtn = existingIsland.GetComponent<Button>();
                    if (eBtn != null)
                        eBtn.transition = Selectable.Transition.None;

                    var eGlow = EnsureComponent<WorldMapIslandGlowEffect>(existingIsland.gameObject);
                    eGlow.Configure(eImg, matchingRedLabel);
                    continue;
                }

                var islGo = new GameObject($"WM_IslandGlow_{areaId}", typeof(RectTransform), typeof(Image), typeof(Button));
                islGo.transform.SetParent(cRt, false);

                var rt = islGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(x + w * 0.5f, -(y + h * 0.5f));
                rt.sizeDelta = new Vector2(w, h);

                var img = islGo.GetComponent<Image>();
                img.sprite = glowSp;
                img.color = new Color(1f, 1f, 1f, 0.002f); // invisible until hovered, still raycastable!
                img.alphaHitTestMinimumThreshold = 0.08f;

                var btn = islGo.GetComponent<Button>();
                btn.transition = Selectable.Transition.None;

                var glow = islGo.AddComponent<WorldMapIslandGlowEffect>();
                glow.Configure(img, matchingRedLabel);

                string targetId = areaId;
                btn.onClick.AddListener(() =>
                {
                    if (mapCtrl != null)
                        mapCtrl.TransitionToMap(targetId, null, () => overlayCtrl.SetOpen(false));
                });
            }
        }

        internal static void AttachJuicyButton(Button btn, float hoverScale, float pressScale, float hoverLiftY, Sprite overSprite, bool centerPivot, bool brightOnHover, bool preserveAspect)
        {
            if (btn == null) return;
            var fx = EnsureComponent<UiHoverJuicyButton>(btn.gameObject);
            fx.Configure(btn, hoverScale, pressScale, hoverLiftY, overSprite, centerPivot, brightOnHover, preserveAspect);
        }

        internal static void CenterPivotWithoutMoving(RectTransform rect)
        {
            if (rect == null) return;
            Vector2 oldPivot = rect.pivot;
            if (Vector2.SqrMagnitude(oldPivot - new Vector2(0.5f, 0.5f)) < 0.0001f) return;
            Vector2 size = rect.sizeDelta;
            Vector2 delta = new Vector2(0.5f - oldPivot.x, 0.5f - oldPivot.y);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition += new Vector2(delta.x * size.x, delta.y * size.y);
        }

        static T EnsureComponent<T>(GameObject go) where T : Component
        {
            var existing = go.GetComponent<T>();
            return existing != null ? existing : go.AddComponent<T>();
        }

        static Transform FindChildRecursive(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChildRecursive(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }
    }

    /// <summary>
    /// 1:1 Official Flash ControlBar center Map Orb (DefineButton2_384):
    /// Plays the real 40-frame Over animation (glowing orb + diagonal light sweep + dual expanding radar ripples + bobbing pin)
    /// positioned at exact 1:1 stage pixel alignment underneath the map name label, with zero deformation.
    /// </summary>
    public sealed class OfficialBtnMapHoverAnim : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        RectTransform rt;
        Image baseImg;
        Image animOverlayImg;
        Sprite[] frames;
        float fps = 24f;

        Vector3 baseScale = Vector3.one;
        Color baseColor = Color.white;
        bool initialized;
        bool hovered;
        bool pressed;
        float animTimer;
        int currentFrame = -1;

        public void Configure(Button btn, RectTransform targetRt, Sprite[] overFrames, float animStageX, float animStageY, float animW, float animH, float animFps)
        {
            rt = targetRt;
            frames = overFrames;
            fps = animFps;
            baseImg = btn != null ? btn.targetGraphic as Image : GetComponent<Image>();

            if (!initialized)
            {
                initialized = true;
                OfficialUiHoverManager.CenterPivotWithoutMoving(rt);
                if (rt != null) baseScale = rt.localScale;
                if (baseImg != null) baseColor = baseImg.color;
                if (btn != null && btn.transition == Selectable.Transition.ColorTint)
                    btn.transition = Selectable.Transition.None;

                // Compute exact center offset of the 40-frame Over union rect relative to CB_btn_map's top-left stage rect
                // CB_btn_map's anchoredPosition (after center pivot) has anchorMin/Max = (0, 1), so:
                // btnStageCenterX = rt.anchoredPosition.x, btnStageCenterY = -rt.anchoredPosition.y
                float btnCenterX = rt != null ? rt.anchoredPosition.x : 960f;
                float btnCenterY = rt != null ? -rt.anchoredPosition.y : 1052f;
                float animCenterX = animStageX + animW * 0.5f;
                float animCenterY = animStageY + animH * 0.5f;
                float dx = animCenterX - btnCenterX;
                float dy = -(animCenterY - btnCenterY);

                var ovGo = new GameObject("MapOrbOfficialOverAnim", typeof(RectTransform), typeof(Image));
                ovGo.transform.SetParent(transform, false);
                // Place FIRST so CurrentMapName text stays cleanly ON TOP of the animated map orb!
                ovGo.transform.SetAsFirstSibling();

                var ovRt = ovGo.GetComponent<RectTransform>();
                ovRt.anchorMin = new Vector2(0.5f, 0.5f);
                ovRt.anchorMax = new Vector2(0.5f, 0.5f);
                ovRt.pivot = new Vector2(0.5f, 0.5f);
                ovRt.anchoredPosition = new Vector2(dx, dy);
                ovRt.sizeDelta = new Vector2(animW, animH);

                animOverlayImg = ovGo.GetComponent<Image>();
                animOverlayImg.raycastTarget = false;
                animOverlayImg.preserveAspect = false; // exact 1:1 native pixel sizeDelta = (animW, animH)
                if (frames != null && frames.Length > 0)
                    animOverlayImg.sprite = frames[0];
                ovGo.SetActive(false);
            }
        }

        void OnDisable()
        {
            hovered = false;
            pressed = false;
            animTimer = 0f;
            currentFrame = -1;
            if (!initialized) return;
            if (rt != null) rt.localScale = baseScale;
            if (baseImg != null) baseImg.color = baseColor;
            if (animOverlayImg != null) animOverlayImg.gameObject.SetActive(false);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            animTimer = 0f;
            currentFrame = -1;
            if (animOverlayImg != null && frames != null && frames.Length > 0)
            {
                animOverlayImg.sprite = frames[0];
                currentFrame = 0;
                animOverlayImg.gameObject.SetActive(true);
                // Keep baseImg enabled with tiny alpha so button raycast remains active without double-drawing underneath!
                if (baseImg != null) baseImg.color = new Color(1f, 1f, 1f, 0.002f);
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            pressed = false;
            if (animOverlayImg != null) animOverlayImg.gameObject.SetActive(false);
            if (baseImg != null) baseImg.color = baseColor;
        }

        public void OnPointerDown(PointerEventData eventData) => pressed = true;
        public void OnPointerUp(PointerEventData eventData) => pressed = false;

        void Update()
        {
            if (!initialized || rt == null) return;

            // Official Flash DefineButton2_384 keeps 1.0x scale on hover (the glowing orb + sheen + radar + bobbing pin IS the animation!)
            // Only apply subtle 0.97x press feedback on mouse down.
            float mul = pressed ? 0.97f : 1.0f;
            Vector3 desiredScale = baseScale * mul;
            if (Vector3.SqrMagnitude(rt.localScale - desiredScale) > 0.000001f)
            {
                float t = 1f - Mathf.Exp(-20f * Time.unscaledDeltaTime);
                rt.localScale = Vector3.Lerp(rt.localScale, desiredScale, t);
            }

            if (hovered && animOverlayImg != null && frames != null && frames.Length > 0)
            {
                animTimer += Time.unscaledDeltaTime * fps;
                int idx = Mathf.FloorToInt(animTimer) % frames.Length;
                if (idx != currentFrame && frames[idx] != null)
                {
                    currentFrame = idx;
                    animOverlayImg.sprite = frames[idx];
                }
            }
        }
    }

    /// <summary>
    /// 1:1 Official Flash WorldMap bottom 7 core landmarks (CommonMapSp.as + map_common_icon.swf):
    /// - OnPointerEnter: immediately swaps to exact 1.00x calibrated F2 hover-glow overlay & expands 1.00 -> 1.10 over 5 frames @ 24fps (0.208s)
    /// - OnPointerExit: smoothly shrinks 1.10 -> 1.00 over 5 frames @ 24fps, then restores F1 normal sprite
    /// Zero bounding-box squashing or shrinking!
    /// </summary>
    public sealed class OfficialCoreLandmarkHover : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        const float PeakHoverScale = 1.10f;
        const float FlashAnimDuration = 5f / 24f; // exact 5 frames (F2..F6 / F7..F11) at 24fps

        RectTransform rt;
        Image baseImg;
        Image hoverOverlayImg;
        Color baseColor = Color.white;
        Color hoverTint = Color.white;
        Vector3 baseScale = Vector3.one;

        bool initialized;
        bool hovered;
        bool pressed;
        float animProgress; // 0 = rest (1.00x), 1 = peak hover (1.10x)

        public void Configure(Button btn, Sprite hoverSprite, float offsetX, float offsetY, float hoverW, float hoverH, bool warmTintFallback)
        {
            rt = GetComponent<RectTransform>();
            baseImg = btn != null ? btn.targetGraphic as Image : GetComponent<Image>();
            hoverTint = warmTintFallback ? new Color(1.12f, 1.12f, 1.08f, 1f) : Color.white;

            if (!initialized)
            {
                initialized = true;
                OfficialUiHoverManager.CenterPivotWithoutMoving(rt);
                if (rt != null) baseScale = rt.localScale;
                if (baseImg != null) baseColor = baseImg.color;
                if (btn != null && btn.transition == Selectable.Transition.ColorTint)
                    btn.transition = Selectable.Transition.None;

                if (hoverSprite != null && hoverW > 1f && hoverH > 1f)
                {
                    var ovGo = new GameObject("CoreHoverGlowOverlay", typeof(RectTransform), typeof(Image));
                    ovGo.transform.SetParent(transform, false);
                    var ovRt = ovGo.GetComponent<RectTransform>();
                    ovRt.anchorMin = new Vector2(0.5f, 0.5f);
                    ovRt.anchorMax = new Vector2(0.5f, 0.5f);
                    ovRt.pivot = new Vector2(0.5f, 0.5f);
                    ovRt.anchoredPosition = new Vector2(offsetX, offsetY);
                    ovRt.sizeDelta = new Vector2(hoverW, hoverH);

                    hoverOverlayImg = ovGo.GetComponent<Image>();
                    hoverOverlayImg.sprite = hoverSprite;
                    hoverOverlayImg.color = hoverTint;
                    hoverOverlayImg.raycastTarget = false;
                    ovGo.SetActive(false);
                }
            }
        }

        void OnDisable()
        {
            hovered = false;
            pressed = false;
            animProgress = 0f;
            if (!initialized) return;
            if (rt != null) rt.localScale = baseScale;
            if (baseImg != null) baseImg.color = baseColor;
            if (hoverOverlayImg != null) hoverOverlayImg.gameObject.SetActive(false);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            ShowHoverVisual(true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            pressed = false;
        }

        public void OnPointerDown(PointerEventData eventData) => pressed = true;
        public void OnPointerUp(PointerEventData eventData) => pressed = false;

        void ShowHoverVisual(bool show)
        {
            if (hoverOverlayImg == null) return;
            if (hoverOverlayImg.gameObject.activeSelf != show)
                hoverOverlayImg.gameObject.SetActive(show);
            if (baseImg != null)
                baseImg.color = show ? new Color(1f, 1f, 1f, 0.002f) : baseColor;
        }

        void Update()
        {
            if (!initialized || rt == null) return;

            float step = Time.unscaledDeltaTime / FlashAnimDuration;
            if (hovered)
            {
                animProgress = Mathf.Min(1f, animProgress + step);
                ShowHoverVisual(true);
            }
            else if (animProgress > 0f)
            {
                animProgress = Mathf.Max(0f, animProgress - step);
                if (animProgress <= 0.001f)
                {
                    animProgress = 0f;
                    ShowHoverVisual(false);
                }
            }

            float scaleMul = Mathf.Lerp(1.0f, PeakHoverScale, animProgress);
            if (pressed) scaleMul *= 0.96f;
            Vector3 desired = baseScale * scaleMul;
            if (Vector3.SqrMagnitude(rt.localScale - desired) > 0.000001f)
                rt.localScale = desired;
        }
    }

    /// <summary>
    /// 1:1 Official Flash WorldMap bottom 7 core landmarks (CommonMapSp.as + map_common_icon.swf):
    /// 11-frame MovieClip per icon. Rest on frame 1; PointerEnter plays frames 2..6 and holds frame 6 (stop);
    /// PointerExit plays frames 7..11 and loops back to frame 1 (stop).
    /// </summary>
    public sealed class OfficialCoreLandmarkHoverAnim : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        const int HoverStartFrame = 1; // official frame 2
        const int HoverEndFrame = 5;   // official frame 6 (stop)
        const int ExitStartFrame = 6;  // official frame 7
        const int ExitEndFrame = 10;   // official frame 11 -> loops to frame 1

        Image animImg;
        Sprite[] frames;
        float fps = 39f;

        bool initialized;
        bool hovering;
        bool playing;
        int currentFrame;
        int playEndFrame;
        float frameTimer;

        public void Configure(Button btn, Sprite[] animFrames, float cellW, float cellH, float offsetX, float offsetY, float animFps)
        {
            Image baseImg = btn != null ? btn.targetGraphic as Image : GetComponent<Image>();
            frames = animFrames;
            fps = animFps;

            if (!initialized)
            {
                initialized = true;
                OfficialUiHoverManager.CenterPivotWithoutMoving(GetComponent<RectTransform>());
                if (btn != null && btn.transition == Selectable.Transition.ColorTint)
                    btn.transition = Selectable.Transition.None;

                var ovGo = new GameObject("CoreLandmarkAnimOverlay", typeof(RectTransform), typeof(Image));
                ovGo.transform.SetParent(transform, false);
                var ovRt = ovGo.GetComponent<RectTransform>();
                ovRt.anchorMin = new Vector2(0.5f, 0.5f);
                ovRt.anchorMax = new Vector2(0.5f, 0.5f);
                ovRt.pivot = new Vector2(0.5f, 0.5f);
                ovRt.anchoredPosition = new Vector2(offsetX, offsetY);
                ovRt.sizeDelta = new Vector2(cellW, cellH);

                animImg = ovGo.GetComponent<Image>();
                animImg.raycastTarget = false;
                animImg.preserveAspect = false;
                animImg.color = Color.white;

                // Base image stays raycastable but visually replaced by the official frame overlay
                if (baseImg != null) baseImg.color = new Color(1f, 1f, 1f, 0.002f);
                ApplyFrame(0);
            }
        }

        void OnDisable()
        {
            hovering = false;
            playing = false;
            frameTimer = 0f;
            currentFrame = 0;
            if (initialized) ApplyFrame(0);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovering = true;
            Play(HoverStartFrame, HoverEndFrame);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovering = false;
            Play(ExitStartFrame, ExitEndFrame);
        }

        void Play(int startFrame, int endFrame)
        {
            if (!initialized || frames == null || frames.Length == 0) return;
            playing = true;
            playEndFrame = Mathf.Min(endFrame, frames.Length - 1);
            frameTimer = 0f;
            ApplyFrame(Mathf.Min(startFrame, frames.Length - 1));
        }

        void ApplyFrame(int index)
        {
            if (animImg == null || frames == null || frames.Length == 0) return;
            index = Mathf.Clamp(index, 0, frames.Length - 1);
            currentFrame = index;
            if (frames[index] != null) animImg.sprite = frames[index];
        }

        void Update()
        {
            if (!initialized || !playing || frames == null || frames.Length == 0) return;
            frameTimer += Time.unscaledDeltaTime * fps;
            while (frameTimer >= 1f)
            {
                frameTimer -= 1f;
                if (currentFrame < playEndFrame)
                {
                    ApplyFrame(currentFrame + 1);
                }
                else
                {
                    // Sequence finished: hover holds frame 6, exit loops back to frame 1
                    playing = false;
                    frameTimer = 0f;
                    ApplyFrame(hovering ? HoverEndFrame : 0);
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Official Flash button hover/press feedback: smooth center-pivot scale, subtle lift, and aspect-safe Over-state sprite swap.
    /// </summary>
    public sealed class UiHoverJuicyButton : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        RectTransform rt;
        Image targetImg;
        Sprite normalSprite;
        Sprite overSprite;
        Color baseColor = Color.white;

        float hoverScale = 1.05f;
        float pressScale = 0.97f;
        float hoverLiftY;
        bool brightOnHover = true;
        bool initialized;

        Vector3 baseScale = Vector3.one;
        Vector2 baseAnchoredPos;
        bool isHovered;
        bool isPressed;

        public void Configure(Button btn, float hScale, float pScale, float liftY, Sprite overSp, bool centerPivot, bool bright, bool preserveAspect)
        {
            hoverScale = hScale;
            pressScale = pScale;
            hoverLiftY = liftY;
            overSprite = overSp;
            brightOnHover = bright;

            rt = GetComponent<RectTransform>();
            targetImg = btn != null ? btn.targetGraphic as Image : GetComponent<Image>();

            if (!initialized)
            {
                initialized = true;
                if (centerPivot && rt != null)
                    OfficialUiHoverManager.CenterPivotWithoutMoving(rt);

                if (rt != null)
                {
                    baseScale = rt.localScale;
                    baseAnchoredPos = rt.anchoredPosition;
                }
                if (targetImg != null)
                {
                    normalSprite = targetImg.sprite;
                    baseColor = targetImg.color;
                    if (preserveAspect) targetImg.preserveAspect = true;
                }
                if (btn != null && btn.transition == Selectable.Transition.ColorTint)
                    btn.transition = Selectable.Transition.None;
            }
        }

        void OnDisable()
        {
            isHovered = false;
            isPressed = false;
            if (!initialized) return;
            if (rt != null)
            {
                rt.localScale = baseScale;
                if (Mathf.Abs(hoverLiftY) > 0.01f) rt.anchoredPosition = baseAnchoredPos;
            }
            if (targetImg != null)
            {
                if (overSprite != null && normalSprite != null)
                    targetImg.sprite = normalSprite;
                if (brightOnHover && targetImg.color.r > 0.72f)
                    targetImg.color = baseColor;
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            isHovered = true;
            if (targetImg != null && overSprite != null)
                targetImg.sprite = overSprite;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            isHovered = false;
            isPressed = false;
            if (targetImg != null && overSprite != null && normalSprite != null)
                targetImg.sprite = normalSprite;
        }

        public void OnPointerDown(PointerEventData eventData) => isPressed = true;
        public void OnPointerUp(PointerEventData eventData) => isPressed = false;

        void Update()
        {
            if (!initialized || rt == null) return;
            float t = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);

            float mul = isPressed ? pressScale : (isHovered ? hoverScale : 1f);
            Vector3 desiredScale = baseScale * mul;
            if (Vector3.SqrMagnitude(rt.localScale - desiredScale) > 0.000001f)
                rt.localScale = Vector3.Lerp(rt.localScale, desiredScale, t);

            if (Mathf.Abs(hoverLiftY) > 0.01f)
            {
                Vector2 desiredPos = baseAnchoredPos + new Vector2(0f, (isHovered && !isPressed) ? hoverLiftY : 0f);
                if (Vector2.SqrMagnitude(rt.anchoredPosition - desiredPos) > 0.001f)
                    rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, desiredPos, t);
            }

            if (targetImg != null && brightOnHover)
            {
                Color targetCol = isPressed
                    ? new Color(baseColor.r * 0.90f, baseColor.g * 0.90f, baseColor.b * 0.90f, baseColor.a)
                    : (isHovered
                        ? new Color(Mathf.Min(1.22f, baseColor.r * 1.15f), Mathf.Min(1.22f, baseColor.g * 1.15f), Mathf.Min(1.22f, baseColor.b * 1.15f), baseColor.a)
                        : baseColor);
                if (targetImg.color.r > 0.72f)
                    targetImg.color = Color.Lerp(targetImg.color, targetCol, t);
            }
        }
    }

    /// <summary>
    /// Smoothly fades in/out the official Flash glowing island Over-state highlight sprite when hovering any of the 21 islands,
    /// while simultaneously cross-fading out that island's individual red scene name label so there is never duplicate text!
    /// </summary>
    public sealed class WorldMapIslandGlowEffect : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        Image img;
        Image redLabelImg;
        bool hovered;
        bool pressed;

        public void Configure(Image target, Image matchingRedLabel)
        {
            img = target;
            redLabelImg = matchingRedLabel;
            ApplyState();
        }

        void OnDisable()
        {
            hovered = false;
            pressed = false;
            ApplyState();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            ApplyState();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            pressed = false;
            ApplyState();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            pressed = true;
            ApplyState();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            pressed = false;
            ApplyState();
        }

        // Snap instead of fading: official Flash swaps the area sub-map & red label immediately,
        // so rapid island-to-island movement never leaves overlapping translucent ghosts.
        void ApplyState()
        {
            if (img != null)
            {
                float brightness = hovered && pressed ? 0.90f : 1.0f;
                img.color = new Color(brightness, brightness, brightness, hovered ? 1f : 0.002f);
            }

            if (redLabelImg != null)
            {
                // Hide THIS island's red label instantly while hovered so only the glowing blue official plaque shows.
                redLabelImg.color = new Color(1f, 1f, 1f, hovered ? 0f : 1f);
            }
        }
    }

    /// <summary>
    /// Syncs official Flash Show/Hide Scene Names button between frame 1 (显示场景名称) and frame 2 (隐藏场景名称).
    /// </summary>
    public sealed class ShowNamesFrameSync : MonoBehaviour
    {
        Image targetImg;
        GameObject namesLayer;
        Sprite showSprite;
        Sprite hideSprite;
        bool lastActiveState;
        bool syncedOnce;

        public void Configure(Image img, GameObject layer, Sprite showSp, Sprite hideSp)
        {
            targetImg = img;
            namesLayer = layer;
            showSprite = showSp;
            hideSprite = hideSp;
            syncedOnce = false;
            SyncNow();
        }

        void LateUpdate()
        {
            SyncNow();
        }

        void SyncNow()
        {
            if (targetImg == null || namesLayer == null) return;
            bool visible = namesLayer.activeSelf;
            if (syncedOnce && visible == lastActiveState) return;
            syncedOnce = true;
            lastActiveState = visible;
            // Official Flash MapBase.as: when scene names are visible -> show "隐藏场景名称" (frame 2); when hidden -> show "显示场景名称" (frame 1)
            targetImg.sprite = visible ? hideSprite : showSprite;
        }
    }

    /// <summary>
    /// Gentle hover scale & lift on TitleScene Save Pedestals so choosing a save slot feels alive.
    /// </summary>
    public sealed class SavePedestalHoverEffect : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        RectTransform avatarRt;
        Image pedestalImg;
        Vector3 avatarBaseScale = Vector3.one;
        Vector2 avatarBasePos;
        bool hovered;
        bool ready;

        public void Configure(RectTransform avatar, Image pedestal)
        {
            avatarRt = avatar;
            pedestalImg = pedestal;
            if (!ready && avatarRt != null)
            {
                ready = true;
                avatarBaseScale = avatarRt.localScale;
                avatarBasePos = avatarRt.anchoredPosition;
            }
        }

        void OnDisable()
        {
            hovered = false;
            if (ready && avatarRt != null)
            {
                avatarRt.localScale = avatarBaseScale;
                avatarRt.anchoredPosition = avatarBasePos;
            }
        }

        public void OnPointerEnter(PointerEventData eventData) => hovered = true;
        public void OnPointerExit(PointerEventData eventData) => hovered = false;

        void Update()
        {
            if (!ready || avatarRt == null) return;
            float t = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            Vector3 targetS = hovered ? avatarBaseScale * 1.06f : avatarBaseScale;
            Vector2 targetP = hovered ? avatarBasePos + new Vector2(0f, 8f) : avatarBasePos;
            avatarRt.localScale = Vector3.Lerp(avatarRt.localScale, targetS, t);
            avatarRt.anchoredPosition = Vector2.Lerp(avatarRt.anchoredPosition, targetP, t);
        }
    }
}
