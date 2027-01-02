using System;
using System.IO;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Plays an official 1:1 30-frame Flash wave-bounce notification badge spritesheet
    /// (e.g., "首次免费", "可领奖啦", "有任务啦") exported under ui/world_hud/badges/.
    /// </summary>
    public sealed class OfficialHudWaveBadge : MonoBehaviour
    {
        Image targetImage;
        Texture2D ownedTexture;
        Sprite[] frames;
        float fps = 25f;
        float elapsed;
        int currentFrame = -1;

        public static OfficialHudWaveBadge Attach(RectTransform parent, string badgeStem,
            float topOffsetY = -4f, float scale = 0.96f, float xOffset = 0f)
        {
            if (parent == null || string.IsNullOrWhiteSpace(badgeStem)) return null;

            string baseDir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "world_hud", "badges");
            string pngPath = Path.Combine(baseDir, badgeStem + ".png");
            string jsonPath = Path.Combine(baseDir, badgeStem + ".json");
            if (!File.Exists(pngPath)) return null;

            int frameCount = 30;
            float parsedFps = 25f;
            int cellW = 0;
            int cellH = 0;
            if (File.Exists(jsonPath))
            {
                try
                {
                    var obj = JObject.Parse(File.ReadAllText(jsonPath));
                    frameCount = Math.Max(1, obj.Value<int?>("frames") ?? 30);
                    parsedFps = Math.Max(1f, obj.Value<float?>("fps") ?? 25f);
                    cellW = obj.Value<int?>("cellW") ?? 0;
                    cellH = obj.Value<int?>("cellH") ?? 0;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[OfficialHudWaveBadge] Failed to parse '{jsonPath}': {e.Message}");
                }
            }

            Texture2D tex = null;
            try
            {
                byte[] bytes = File.ReadAllBytes(pngPath);
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, true))
                {
                    Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
            }
            catch (Exception e)
            {
                if (tex != null) Destroy(tex);
                Debug.LogWarning($"[OfficialHudWaveBadge] Failed to load '{pngPath}': {e.Message}");
                return null;
            }

            if (cellW <= 0) cellW = Math.Max(1, tex.width / frameCount);
            if (cellH <= 0) cellH = tex.height;
            frameCount = Math.Max(1, Math.Min(frameCount, tex.width / cellW));

            var sliced = new Sprite[frameCount];
            for (int i = 0; i < frameCount; i++)
            {
                sliced[i] = Sprite.Create(
                    tex,
                    new Rect(i * cellW, 0, cellW, cellH),
                    new Vector2(0.5f, 0.5f),
                    100f,
                    0,
                    SpriteMeshType.FullRect);
            }

            var go = new GameObject($"WaveBadge_{badgeStem}", typeof(RectTransform), typeof(Image), typeof(OfficialHudWaveBadge));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(xOffset, topOffsetY);
            rt.sizeDelta = new Vector2(cellW * scale, cellH * scale);

            var img = go.GetComponent<Image>();
            img.sprite = sliced[0];
            img.preserveAspect = true;
            img.raycastTarget = false;

            var badge = go.GetComponent<OfficialHudWaveBadge>();
            badge.targetImage = img;
            badge.ownedTexture = tex;
            badge.frames = sliced;
            badge.fps = parsedFps;
            badge.currentFrame = 0;
            go.SetActive(false);
            return badge;
        }

        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf == visible) return;
            if (visible)
            {
                elapsed = 0f;
                ApplyFrame(0);
            }
            gameObject.SetActive(visible);
        }

        void Update()
        {
            if (frames == null || frames.Length <= 1 || targetImage == null) return;
            elapsed += Time.unscaledDeltaTime;
            int idx = Mathf.FloorToInt(elapsed * fps) % frames.Length;
            if (idx != currentFrame)
                ApplyFrame(idx);
        }

        void ApplyFrame(int idx)
        {
            if (frames == null || frames.Length == 0 || targetImage == null) return;
            currentFrame = idx % frames.Length;
            targetImage.sprite = frames[currentFrame];
        }

        void OnDestroy()
        {
            if (frames != null)
            {
                for (int i = 0; i < frames.Length; i++)
                    if (frames[i] != null) Destroy(frames[i]);
                frames = null;
            }
            if (ownedTexture != null)
            {
                Destroy(ownedTexture);
                ownedTexture = null;
            }
        }
    }

    /// <summary>
    /// Reusable builder for unified modern slanted dark-glass top-right HUD entries
    /// (official commonhud:peticon_res architecture: separated CardBg + ArtIcon + clipped BottomBar + pure white TMP label + OfficialHudWaveBadge).
    /// </summary>
    public static class TopHudEntryWidget
    {
        struct CardLayout
        {
            public Rect ArtNorm;
            public Rect BarNorm;
        }

        static bool layoutLoaded;
        static CardLayout cachedLayout;

        static CardLayout GetLayout()
        {
            if (layoutLoaded) return cachedLayout;
            layoutLoaded = true;
            // Exact compiled 1:1 defaults aligned with story.png (152x114; bold pop-out ArtNorm + exact Y=[76..104] BarNorm)
            cachedLayout = new CardLayout
            {
                ArtNorm = new Rect(0.0263f, -0.1579f, 0.9605f, 0.8947f),
                BarNorm = new Rect(0.0329f, 0.6667f, 0.8421f, 0.2544f),
            };
            string path = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "world_hud", "top_hud_card_layout.json");
            if (!File.Exists(path)) return cachedLayout;
            try
            {
                var obj = JObject.Parse(File.ReadAllText(path));
                if (obj["artNorm"] is JObject an)
                {
                    cachedLayout.ArtNorm = new Rect(
                        an.Value<float?>("x") ?? cachedLayout.ArtNorm.x,
                        an.Value<float?>("y") ?? cachedLayout.ArtNorm.y,
                        an.Value<float?>("w") ?? cachedLayout.ArtNorm.width,
                        an.Value<float?>("h") ?? cachedLayout.ArtNorm.height);
                }
                if (obj["barNorm"] is JObject bn)
                {
                    cachedLayout.BarNorm = new Rect(
                        bn.Value<float?>("x") ?? cachedLayout.BarNorm.x,
                        bn.Value<float?>("y") ?? cachedLayout.BarNorm.y,
                        bn.Value<float?>("w") ?? cachedLayout.BarNorm.width,
                        bn.Value<float?>("h") ?? cachedLayout.BarNorm.height);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[TopHudEntryWidget] Failed to parse '{path}': {e.Message}");
            }
            return cachedLayout;
        }

        public static (float nextRightX, RectTransform root, OfficialHudWaveBadge badge) MountCardEntry(
            RectTransform stage,
            Transform beforeSibling,
            PetAssetCache cache,
            TMP_FontAsset cnFont,
            Sprite fallbackBg,
            string goName,
            string artRelPath,
            string title,
            string badgeStem,
            float rightX,
            int entryTop,
            int entryHeight,
            int gap,
            Action onClick)
        {
            var cardBg = cache.LoadExternalSprite("ui/world_hud/top_hud_card_bg.png");
            var cardBar = cache.LoadExternalSprite("ui/world_hud/top_hud_card_bar.png");
            var artSp = cache.LoadExternalSprite(artRelPath);
            var layout = GetLayout();

            float w = cardBg != null
                ? Mathf.Round(entryHeight * cardBg.rect.width / Mathf.Max(1f, cardBg.rect.height))
                : Mathf.Round(entryHeight * 152f / 114f);
            float leftX = rightX - w;

            var node = CollectionAssetStore.Node(stage, goName, leftX, entryTop, w, entryHeight);
            if (beforeSibling != null) node.SetSiblingIndex(beforeSibling.GetSiblingIndex());

            // Layer 1: Official slanted dark-glass card background (+ soft drop shadow)
            var bgImg = node.gameObject.AddComponent<Image>();
            bgImg.sprite = cardBg != null ? cardBg : fallbackBg;
            bgImg.type = cardBg != null ? Image.Type.Simple : Image.Type.Sliced;
            bgImg.preserveAspect = false;

            // Layer 2: Separated pure art icon (zero baked text, zero thick white sticker border)
            if (artSp != null)
            {
                var artRt = CreateAnchoredChild(node, "ArtIcon", layout.ArtNorm);
                var artImg = artRt.gameObject.AddComponent<Image>();
                artImg.sprite = artSp;
                artImg.preserveAspect = true;
                artImg.raycastTarget = false;
            }

            // Layer 3: Official slanted bottom dark glass strip (pixel-clipped 100% inside CardBg)
            if (cardBar != null)
            {
                var barRt = CreateFullStretchChild(node, "BottomBar");
                var barImg = barRt.gameObject.AddComponent<Image>();
                barImg.sprite = cardBar;
                barImg.preserveAspect = false;
                barImg.raycastTarget = false;
            }

            // Layer 4: Separated pure-white TMP text matched 1:1 to story.png ("主线-逐梦之途"):
            // - cnFont (SourceHanSansCN_SDF) is baked from NotoSansSC-Bold.otf (m_LineHeight = 1.448 * pt, CJK height = 0.933 * pt).
            // - NEVER enable AutoSizing inside a 29px bar (TMP clamps fontSize to 29 / 1.448 = 20pt!).
            // - Fixed 25.5f renders exact 23.8px CJK glyph height matching story.png's "主线-逐梦之途" 1:1!
            var lblRt = CreateAnchoredChild(node, "Title", layout.BarNorm, padX: 0f, padY: -8f);
            lblRt.anchoredPosition += new Vector2(0f, 1.5f);
            var lbl = lblRt.gameObject.AddComponent<TextMeshProUGUI>();
            lbl.font = cnFont;
            lbl.text = title;
            lbl.fontSize = 25.5f;
            lbl.enableAutoSizing = false;
            lbl.fontStyle = FontStyles.Normal;
            lbl.color = Color.white;
            lbl.alignment = TextAlignmentOptions.Center;
            lbl.enableWordWrapping = false;
            lbl.overflowMode = TextOverflowModes.Overflow;
            lbl.raycastTarget = false;

            var btn = node.gameObject.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick?.Invoke());
            OfficialUiHoverManager.AttachJuicyButton(btn, 1.09f, 0.96f, 2f, null,
                centerPivot: true, brightOnHover: true, preserveAspect: false);

            // Layer 5: Official 30-frame animated wave notification badge (optional)
            OfficialHudWaveBadge badge = null;
            if (!string.IsNullOrWhiteSpace(badgeStem))
                badge = OfficialHudWaveBadge.Attach(node, badgeStem, topOffsetY: 1f, scale: 0.96f, xOffset: 2f);

            return (leftX - gap, node, badge);
        }

        static RectTransform CreateFullStretchChild(RectTransform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        static RectTransform CreateAnchoredChild(RectTransform parent, string name, Rect topDownNorm, float padX = 0f, float padY = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            // Convert top-down normalized coordinates to Unity bottom-up RectTransform anchors
            rt.anchorMin = new Vector2(topDownNorm.x, 1f - (topDownNorm.y + topDownNorm.height));
            rt.anchorMax = new Vector2(topDownNorm.x + topDownNorm.width, 1f - topDownNorm.y);
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
            return rt;
        }
    }
}
