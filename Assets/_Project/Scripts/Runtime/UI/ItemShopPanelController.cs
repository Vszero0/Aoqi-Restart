using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// 1:1 Official Flash BuyPetBallPanel (shoppingpanelres/buyball -> mmo.shoppingpanelres.BuyPetBallPanel).
    /// Loads 2x MSAA slices from ExternalData/packs/base/ui/buyball/ and buys via GameFlowManager.TryBuyItem.
    /// 100% Pet Ball (ball_4) is gift-only and not directly sold here.
    /// </summary>
    public sealed class ItemShopPanelController : MonoBehaviour
    {
        RectTransform stageRoot;
        TMP_FontAsset cnFont;
        GameFlowManager flow;
        Action onSaveChanged, onNotEnoughGold;

        GameObject root;
        TMP_Text goldValueText;
        TMP_Text ball1CountText;
        TMP_Text ball2CountText;
        TMP_Text ball4OwnedText;
        GameObject feedbackPillGo;
        Image feedbackPillBg;
        TMP_Text feedbackText;

        Sprite pillFillSprite;
        Sprite pillRimSprite;

        readonly List<UnityEngine.Object> ownedAssets = new();
        bool built;

        public event Action OnClosed;
        internal event Action<string> Purchased;
        public bool IsOpen => root != null && root.activeSelf;

        public void Bind(RectTransform stage, TMP_FontAsset font, GameFlowManager flowManager, Action saveChanged,
            Action onNotEnoughGold = null)
        {
            stageRoot = stage;
            cnFont = font;
            flow = flowManager;
            onSaveChanged = saveChanged;
            this.onNotEnoughGold = onNotEnoughGold;
        }

        internal Transform OverlayRoot => root.transform;

        public void Open()
        {
            EnsureBuilt();
            if (root == null) return;
            SetFeedback("");
            root.transform.SetAsLastSibling();
            root.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            if (root == null || !root.activeSelf) return;
            root.SetActive(false);
            OnClosed?.Invoke();
        }

        public void Refresh()
        {
            if (!IsOpen || flow == null) return;
            flow.EnsureDefaultDevSave();
            var save = flow.ActiveSave;

            if (goldValueText != null) goldValueText.text = $"<b>{save.Gold:N0}</b>";
            if (ball1CountText != null) ball1CountText.text = $"<b>×{save.GetItemCount("ball_1")}</b>";
            if (ball2CountText != null) ball2CountText.text = $"<b>×{save.GetItemCount("ball_2")}</b>";
            if (ball4OwnedText != null) ball4OwnedText.text = $"系统赠送 · 持有 <b><color=#C43E00>×{save.GetItemCount("ball_4")}</color></b>";
        }

        void EnsureBuilt()
        {
            if (built || stageRoot == null) return;
            built = true;

            string basePack = GameFlowManager.ResolveExternalBasePackDir();
            string buyballDir = Path.Combine(basePack, "ui", "buyball");
            string iconsDir = Path.Combine(basePack, "ui", "itemshop", "icons");
            JObject layout = null;
            string layoutPath = Path.Combine(buyballDir, "layout.json");
            if (File.Exists(layoutPath))
            {
                try { layout = JObject.Parse(File.ReadAllText(layoutPath)); }
                catch (Exception e) { Debug.LogWarning($"[ItemShopPanel] Bad buyball layout.json: {e.Message}"); }
            }

            CreatePillSprites();
            var displayFont = RuntimeChineseFont.GetMapBadgeFont() ?? cnFont;

            float panelW = (float?)layout?["panelWidth"] ?? 1907f;
            float panelH = (float?)layout?["panelHeight"] ?? 1030f;
            float scale = Mathf.Min(1560f / panelW, 880f / panelH);

            var overlayRt = CollectionAssetStore.Node(stageRoot, "OfficialBuyPetBallPanel", 0f, 0f, 1920f, 1120f);
            root = overlayRt.gameObject;
            var dim = root.AddComponent<Image>();
            dim.color = new Color(0.04f, 0.07f, 0.12f, 0.56f);
            dim.raycastTarget = true;

            float scaledW = panelW * scale;
            float scaledH = panelH * scale;
            float px = (1920f - scaledW) * 0.5f;
            float py = (1120f - scaledH) * 0.5f + 16f;
            var panelRt = CollectionAssetStore.Node(overlayRt, "PanelRoot", px, py, panelW, panelH);
            panelRt.localScale = new Vector3(scale, scale, 1f);

            var bgImg = panelRt.gameObject.AddComponent<Image>();
            bgImg.sprite = LoadSprite(Path.Combine(buyballDir, "panel_bg.png"));
            bgImg.color = bgImg.sprite != null ? Color.white : new Color(0.98f, 0.85f, 0.28f, 0.98f);
            bgImg.raycastTarget = true;

            // Official top-right red X close button
            var closeRect = ReadRect(layout?["buttons"]?["btnClose"], 1651f, 49f, 58f, 55f);
            var closeBtn = CreateSpriteButton(panelRt, "BtnClose", closeRect, Path.Combine(buyballDir, "btn_close.png"), "×", Close);
            OfficialUiHoverManager.AttachJuicyButton(closeBtn, 1.12f, 0.94f, 2f, null, centerPivot: true, brightOnHover: true, preserveAspect: true);

            // Official 初级精灵球 (ball_1) orange 购买 button
            var buy1Rect = ReadRect(layout?["buttons"]?["buy_ball_1"], 964f, 479f, 175f, 76f);
            var buy1Btn = CreateSpriteButton(panelRt, "BtnBuyBall1", buy1Rect, Path.Combine(buyballDir, "btn_buy.png"), "购买", () => OnBuyClicked("ball_1"));
            OfficialUiHoverManager.AttachJuicyButton(buy1Btn, 1.07f, 0.95f, 2f, null, centerPivot: true, brightOnHover: true, preserveAspect: true);

            // Official 高级精灵球 (ball_2) orange 购买 button
            var buy2Rect = ReadRect(layout?["buttons"]?["buy_ball_2"], 1378f, 479f, 175f, 76f);
            var buy2Btn = CreateSpriteButton(panelRt, "BtnBuyBall2", buy2Rect, Path.Combine(buyballDir, "btn_buy2.png"), "购买", () => OnBuyClicked("ball_2"));
            OfficialUiHoverManager.AttachJuicyButton(buy2Btn, 1.07f, 0.95f, 2f, null, centerPivot: true, brightOnHover: true, preserveAspect: true);

            // Left 100%精灵球 card: gift-only badge (no purchase action)
            var giftPillRt = CreatePillBox(panelRt, "GiftOnlyPill", 322f, 646f, 352f, 56f,
                new Color(1.00f, 0.97f, 0.86f, 0.96f), new Color(0.88f, 0.68f, 0.22f, 0.95f));
            ball4OwnedText = CreateText(giftPillRt, "Txt", 12f, 0f, 328f, 56f,
                "系统赠送 · 持有 <b><color=#C43E00>×0</color></b>", 27f,
                new Color(0.42f, 0.25f, 0.05f, 1f), TextAlignmentOptions.Center, displayFont);

            // Clicking the 100% ball icon shows a friendly info hint instead of buying
            var ball4InfoRt = CollectionAssetStore.Node(panelRt, "BtnBall4Info", 412f, 444f, 168f, 168f);
            var ball4Hit = ball4InfoRt.gameObject.AddComponent<Image>();
            ball4Hit.color = new Color(1f, 1f, 1f, 0.001f);
            ball4Hit.raycastTarget = true;
            var ball4Btn = ball4InfoRt.gameObject.AddComponent<Button>();
            ball4Btn.targetGraphic = ball4Hit;
            ball4Btn.navigation = new Navigation { mode = Navigation.Mode.None };
            ball4Btn.onClick.AddListener(() => SetFeedback("100%精灵球仅限任务或活动系统赠送，不直接出售哦～", isError: false));

            // Bottom polished pill badges under the golden shelf: Gold | 初级球 | 高级球
            float pillY = 678f;
            float pillH = 60f;
            Sprite goldSprite = LoadSprite(Path.Combine(basePack, "ui", "currency", "icon_gold.png"));
            goldValueText = CreateStatPill(panelRt, "GoldPill", 762f, pillY, 276f, pillH,
                goldSprite, "金币", new Color(0.16f, 0.26f, 0.44f, 1f), new Color(0.77f, 0.24f, 0.00f, 1f), displayFont);

            Sprite ball1Sprite = LoadSprite(Path.Combine(iconsDir, "ball_1.png"));
            ball1CountText = CreateStatPill(panelRt, "Ball1Pill", 1058f, pillY, 276f, pillH,
                ball1Sprite, "初级球", new Color(0.16f, 0.26f, 0.44f, 1f), new Color(0.08f, 0.36f, 0.72f, 1f), displayFont);

            Sprite ball2Sprite = LoadSprite(Path.Combine(iconsDir, "ball_2.png"));
            ball2CountText = CreateStatPill(panelRt, "Ball2Pill", 1354f, pillY, 276f, pillH,
                ball2Sprite, "高级球", new Color(0.16f, 0.26f, 0.44f, 1f), new Color(0.08f, 0.36f, 0.72f, 1f), displayFont);

            // Floating toast pill for purchase feedback (hidden when idle)
            var fbRt = CreatePillBox(panelRt, "FeedbackPill", 690f, 804f, 700f, 54f,
                new Color(0.08f, 0.16f, 0.28f, 0.88f), new Color(0.60f, 0.90f, 1.00f, 0.85f));
            feedbackPillGo = fbRt.gameObject;
            feedbackPillBg = fbRt.GetComponent<Image>();
            feedbackText = CreateText(fbRt, "Txt", 16f, 0f, 668f, 54f,
                "", 26f, Color.white, TextAlignmentOptions.Center, displayFont);
            feedbackPillGo.SetActive(false);

            root.SetActive(false);
        }

        TMP_Text CreateStatPill(RectTransform parent, string name, float x, float y, float w, float h,
            Sprite iconSprite, string label, Color labelColor, Color valueColor, TMP_FontAsset font)
        {
            var pillRt = CreatePillBox(parent, name, x, y, w, h,
                new Color(1.00f, 0.99f, 0.94f, 0.94f), new Color(0.86f, 0.62f, 0.16f, 0.92f));

            float textLeft = 18f;
            if (iconSprite != null)
            {
                var iconRt = CollectionAssetStore.Node(pillRt, "Icon", 14f, (h - 40f) * 0.5f, 40f, 40f);
                var iconImg = iconRt.gameObject.AddComponent<Image>();
                iconImg.sprite = iconSprite;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
                textLeft = 60f;
            }

            CreateText(pillRt, "Label", textLeft, 0f, 104f, h, label, 28f, labelColor, TextAlignmentOptions.MidlineLeft, font);
            var val = CreateText(pillRt, "Value", textLeft + 88f, 0f, w - textLeft - 106f, h, "0", 30f, valueColor, TextAlignmentOptions.MidlineRight, font);
            return val;
        }

        RectTransform CreatePillBox(RectTransform parent, string name, float x, float y, float w, float h, Color fillColor, Color rimColor)
        {
            var rt = CollectionAssetStore.Node(parent, name, x, y, w, h);
            var bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = pillFillSprite;
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 2f;
            bg.color = fillColor;
            bg.raycastTarget = false;

            var rimRt = CollectionAssetStore.Node(rt, "Rim", 0f, 0f, w, h);
            var rim = rimRt.gameObject.AddComponent<Image>();
            rim.sprite = pillRimSprite;
            rim.type = Image.Type.Sliced;
            rim.pixelsPerUnitMultiplier = 2f;
            rim.color = rimColor;
            rim.raycastTarget = false;
            return rt;
        }

        void OnBuyClicked(string itemId)
        {
            if (flow == null) return;
            if (flow.TryBuyItem(itemId, 1, out int cost, out string err))
            {
                string nm = ItemShopService.Catalog.TryGetValue(itemId, out var it) ? it.Name : itemId;
                SetFeedback($"购买成功！花费 {cost} 金币购入 {nm} ×1", isError: false);
                onSaveChanged?.Invoke();
                Refresh();
                Purchased?.Invoke(itemId);
            }
            else if (onNotEnoughGold != null && err?.Contains("金币") == true)
                onNotEnoughGold();
            else
            {
                SetFeedback($"购买失败：{err}", isError: true);
                Refresh();
            }
        }

        void SetFeedback(string msg, bool isError = false)
        {
            if (feedbackText == null || feedbackPillGo == null) return;
            bool show = !string.IsNullOrEmpty(msg);
            feedbackPillGo.SetActive(show);
            if (!show) return;
            feedbackText.text = msg;
            feedbackText.color = isError ? new Color(1.00f, 0.86f, 0.86f, 1f) : new Color(0.95f, 1.00f, 0.92f, 1f);
            if (feedbackPillBg != null)
                feedbackPillBg.color = isError ? new Color(0.56f, 0.12f, 0.14f, 0.92f) : new Color(0.08f, 0.34f, 0.24f, 0.90f);
        }

        Button CreateSpriteButton(RectTransform parent, string name, Rect rect, string pngPath, string fallbackText, Action onClick)
        {
            var rt = CollectionAssetStore.Node(parent, name, rect.x, rect.y, rect.width, rect.height);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = LoadSprite(pngPath);
            img.preserveAspect = true;
            img.color = img.sprite != null ? Color.white : new Color(0.92f, 0.40f, 0.12f, 1f);
            img.raycastTarget = true;
            if (img.sprite == null && !string.IsNullOrEmpty(fallbackText))
                CreateText(rt, "Label", 0f, 0f, rect.width, rect.height, fallbackText, 28f, Color.white, TextAlignmentOptions.Center, cnFont);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        TMP_Text CreateText(RectTransform parent, string name, float x, float y, float w, float h,
            string content, float fontSize, Color color, TextAlignmentOptions align, TMP_FontAsset font)
        {
            var rt = CollectionAssetStore.Node(parent, name, x, y, w, h);
            var txt = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) txt.font = font;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.color = color;
            txt.alignment = align;
            txt.fontStyle = FontStyles.Normal;
            txt.characterSpacing = 1f;
            txt.enableWordWrapping = false;
            txt.overflowMode = TextOverflowModes.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        void CreatePillSprites()
        {
            const int size = 120; // 2x supersampled for height ~60
            var border = new Vector4(58, 58, 58, 58);

            var fillTex = GeneratePillTexture(size, rimOnly: false);
            ownedAssets.Add(fillTex);
            pillFillSprite = Sprite.Create(fillTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            ownedAssets.Add(pillFillSprite);

            var rimTex = GeneratePillTexture(size, rimOnly: true);
            ownedAssets.Add(rimTex);
            pillRimSprite = Sprite.Create(rimTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            ownedAssets.Add(pillRimSprite);
        }

        static Texture2D GeneratePillTexture(int size, bool rimOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float radius = half - 1.5f;
            const float rimThickness = 4.2f;

            for (int y = 0; y < size; y++)
            {
                float dy = y - half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha;
                    if (!rimOnly)
                    {
                        alpha = Mathf.Clamp01(radius - dist + 0.75f);
                    }
                    else
                    {
                        float outer = Mathf.Clamp01(radius - dist + 0.75f);
                        float inner = Mathf.Clamp01(dist - (radius - rimThickness) + 0.75f);
                        alpha = outer * inner;
                    }
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        static Rect ReadRect(JToken token, float dx, float dy, float dw, float dh)
        {
            if (token == null) return new Rect(dx, dy, dw, dh);
            return new Rect(
                (float?)token["x"] ?? dx,
                (float?)token["y"] ?? dy,
                (float?)token["w"] ?? dw,
                (float?)token["h"] ?? dh);
        }

        Sprite LoadSprite(string fullPath)
        {
            if (!File.Exists(fullPath)) return null;
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(File.ReadAllBytes(fullPath), true))
                {
                    Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                ownedAssets.Add(tex);
                var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                ownedAssets.Add(sp);
                return sp;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ItemShopPanel] Failed to load '{fullPath}': {e.Message}");
                return null;
            }
        }

        void OnDestroy()
        {
            for (int i = ownedAssets.Count - 1; i >= 0; i--)
                if (ownedAssets[i] != null) Destroy(ownedAssets[i]);
            ownedAssets.Clear();
        }
    }
}
