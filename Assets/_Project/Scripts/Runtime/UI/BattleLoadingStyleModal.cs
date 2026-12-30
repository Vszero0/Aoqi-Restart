using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Official-styled one-click Battle Loading Style selector opened from the ESC System Menu.
    /// Displays all installed official Flash Battle Loading Styles (style_01 最初的战斗 .. style_15 神铸之刻)
    /// in a crisp 5x3 thumbnail grid with instant click-to-equip and live full-screen preview!
    /// All dynamically created thumbnail Texture2D/Sprite assets are destroyed in OnDestroy().
    /// </summary>
    public sealed class BattleLoadingStyleModal : MonoBehaviour
    {
        static readonly Color32 TitleInk = new(88, 42, 10, 255);
        static readonly Color32 SubInk = new(118, 60, 18, 255);
        static readonly Color32 ActiveGoldText = new(255, 244, 152, 255);
        static readonly Color32 IdleText = new(238, 244, 255, 255);
        static readonly Color ActiveBtnTint = new(1.00f, 0.96f, 0.82f, 1.00f);
        static readonly Color IdleBtnTint = new(0.84f, 0.90f, 1.00f, 0.94f);

        static readonly Color CardBorderSelected = new(1.00f, 0.84f, 0.24f, 1.00f);
        static readonly Color CardBorderIdle = new(0.28f, 0.36f, 0.52f, 0.78f);
        static readonly Color CardBgSelected = new(0.20f, 0.14f, 0.04f, 0.96f);
        static readonly Color CardBgIdle = new(0.08f, 0.13f, 0.24f, 0.92f);

        sealed class CardSlot
        {
            public string StyleId;
            public string DisplayName;
            public string Subtitle;
            public Image BorderImg;
            public Image BgImg;
            public TMP_Text NameTmp;
            public GameObject ActiveBadgeGo;
        }

        GameObject rootGo;
        TMP_Text currentStatusText;
        readonly List<CardSlot> cards = new List<CardSlot>();
        readonly List<UnityEngine.Object> ownedAssets = new List<UnityEngine.Object>();
        Action onClosedCallback;

        public bool IsOpen => rootGo != null && rootGo.activeSelf;

        public static BattleLoadingStyleModal Create(
            RectTransform stageParent,
            Sprite panelSprite,
            float panelPpuMultiplier,
            Sprite pillButtonSprite,
            TMP_FontAsset font,
            Action onClosed = null)
        {
            var existing = stageParent.Find("OfficialBattleLoadingStyleModal");
            if (existing != null)
            {
                var found = existing.GetComponent<BattleLoadingStyleModal>();
                if (found != null)
                {
                    found.onClosedCallback = onClosed;
                    return found;
                }
            }

            var shadeGo = new GameObject("OfficialBattleLoadingStyleModal", typeof(RectTransform), typeof(Image), typeof(Button));
            shadeGo.transform.SetParent(stageParent, false);
            var shadeRt = shadeGo.GetComponent<RectTransform>();
            shadeRt.anchorMin = Vector2.zero;
            shadeRt.anchorMax = Vector2.one;
            shadeRt.offsetMin = new Vector2(-160f, -90f);
            shadeRt.offsetMax = new Vector2(160f, 90f);

            var shadeImg = shadeGo.GetComponent<Image>();
            shadeImg.color = new Color(0.02f, 0.05f, 0.12f, 0.66f);
            shadeImg.raycastTarget = true;

            var modal = shadeGo.AddComponent<BattleLoadingStyleModal>();
            modal.rootGo = shadeGo;
            modal.onClosedCallback = onClosed;

            var shadeBtn = shadeGo.GetComponent<Button>();
            shadeBtn.transition = Selectable.Transition.None;
            shadeBtn.onClick.AddListener(modal.Close);

            // Spacious official 9-sliced golden-cream dialog frame (1120 x 736) fitting all 15 skins cleanly on 1 page
            var boxGo = new GameObject("DialogPanel", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(shadeRt, false);
            var boxRt = boxGo.GetComponent<RectTransform>();
            boxRt.anchorMin = boxRt.anchorMax = boxRt.pivot = new Vector2(0.5f, 0.5f);
            boxRt.anchoredPosition = Vector2.zero;
            boxRt.sizeDelta = new Vector2(1120f, 736f);

            var boxImg = boxGo.GetComponent<Image>();
            boxImg.sprite = panelSprite;
            boxImg.type = panelSprite != null && panelSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            boxImg.pixelsPerUnitMultiplier = panelPpuMultiplier > 0f ? panelPpuMultiplier : 1.35f;
            boxImg.raycastTarget = true;

            CreateLabel(boxRt, "Title", "战斗加载样式切换（官方 Flash 经典典藏）", 0f, 322f, 960f, 46f, 29f, TitleInk, font, outline: false);
            modal.currentStatusText = CreateLabel(boxRt, "StatusLine", "", 0f, 280f, 980f, 32f, 19.5f, SubInk, font, outline: false, minAutoSize: 15f);

            modal.BuildStyleGrid(boxRt, font);

            // Bottom buttons: Preview + Done
            var (previewBtn, previewLbl) = CreateOptionButton(
                boxRt, "BtnPreviewStyle", pillButtonSprite, font, -156f, -314f, 268f, 60f,
                "立即预览效果", () =>
                {
                    string curId = SceneLoadingOverlay.ActiveBattleStyleId;
                    SceneLoadingOverlay.EnsureInstance().PreviewBattleStyle(curId, 1001);
                });
            previewBtn.image.color = IdleBtnTint;
            previewLbl.color = IdleText;

            var (doneBtn, doneLbl) = CreateOptionButton(
                boxRt, "BtnDone", pillButtonSprite, font, 156f, -314f, 236f, 60f,
                "完成", modal.Close);
            doneBtn.image.color = ActiveBtnTint;
            doneLbl.color = ActiveGoldText;

            SceneLoadingOverlay.OnBattleStyleChanged += modal.OnExternalStyleChanged;
            shadeGo.SetActive(false);
            return modal;
        }

        void OnDestroy()
        {
            SceneLoadingOverlay.OnBattleStyleChanged -= OnExternalStyleChanged;
            for (int i = 0; i < ownedAssets.Count; i++)
            {
                if (ownedAssets[i] != null) Destroy(ownedAssets[i]);
            }
            ownedAssets.Clear();
        }

        void OnExternalStyleChanged(string _)
        {
            if (IsOpen) RefreshState();
        }

        public void Open()
        {
            if (rootGo == null) return;
            rootGo.transform.SetAsLastSibling();
            rootGo.SetActive(true);
            RefreshState();
        }

        public void Close()
        {
            if (rootGo == null || !rootGo.activeSelf) return;
            rootGo.SetActive(false);
            onClosedCallback?.Invoke();
        }

        void BuildStyleGrid(RectTransform boxRt, TMP_FontAsset font)
        {
            var styles = SceneLoadingOverlay.GetInstalledBattleStyles();
            const int cols = 5;
            const float cardW = 192f;
            const float cardH = 148f;
            const float gapX = 14f;
            const float gapY = 14f;

            float totalW = cols * cardW + (cols - 1) * gapX;
            float startX = -totalW * 0.5f + cardW * 0.5f;
            float startY = 178f;

            int count = Mathf.Min(styles.Length, 15);
            for (int i = 0; i < count; i++)
            {
                var info = styles[i];
                int r = i / cols;
                int c = i % cols;
                float cx = startX + c * (cardW + gapX);
                float cy = startY - r * (cardH + gapY);

                // Outer border / button frame
                var cardGo = new GameObject($"StyleCard_{info.StyleId}", typeof(RectTransform), typeof(Image), typeof(Button));
                cardGo.transform.SetParent(boxRt, false);
                var cardRt = cardGo.GetComponent<RectTransform>();
                cardRt.anchorMin = cardRt.anchorMax = cardRt.pivot = new Vector2(0.5f, 0.5f);
                cardRt.anchoredPosition = new Vector2(cx, cy);
                cardRt.sizeDelta = new Vector2(cardW, cardH);

                var borderImg = cardGo.GetComponent<Image>();
                borderImg.color = CardBorderIdle;
                borderImg.raycastTarget = true;

                // Inner card fill (3px inset to show crisp golden/slate highlight border)
                var bgGo = new GameObject("InnerBg", typeof(RectTransform), typeof(Image));
                bgGo.transform.SetParent(cardRt, false);
                var bgRt = bgGo.GetComponent<RectTransform>();
                bgRt.anchorMin = Vector2.zero;
                bgRt.anchorMax = Vector2.one;
                bgRt.offsetMin = new Vector2(3f, 3f);
                bgRt.offsetMax = new Vector2(-3f, -3f);
                var bgImg = bgGo.GetComponent<Image>();
                bgImg.color = CardBgIdle;
                bgImg.raycastTarget = false;

                // Preview thumbnail (180 x 105, crisp 12:7 aspect)
                var thGo = new GameObject("Thumb", typeof(RectTransform), typeof(Image));
                thGo.transform.SetParent(bgRt, false);
                var thRt = thGo.GetComponent<RectTransform>();
                thRt.anchorMin = thRt.anchorMax = new Vector2(0.5f, 1f);
                thRt.pivot = new Vector2(0.5f, 1f);
                thRt.anchoredPosition = new Vector2(0f, -4f);
                thRt.sizeDelta = new Vector2(cardW - 14f, 102f);
                var thImg = thGo.GetComponent<Image>();
                thImg.raycastTarget = false;
                Sprite thSp = LoadThumbSprite(info.ThumbFullPath);
                if (thSp != null)
                {
                    thImg.sprite = thSp;
                    thImg.color = Color.white;
                }
                else
                {
                    thImg.color = new Color(0.12f, 0.22f, 0.42f, 1f);
                }

                // Active top-right badge ("使用中")
                var badgeGo = new GameObject("ActiveBadge", typeof(RectTransform), typeof(Image));
                badgeGo.transform.SetParent(thRt, false);
                var badgeRt = badgeGo.GetComponent<RectTransform>();
                badgeRt.anchorMin = badgeRt.anchorMax = new Vector2(1f, 1f);
                badgeRt.pivot = new Vector2(1f, 1f);
                badgeRt.anchoredPosition = new Vector2(-4f, -4f);
                badgeRt.sizeDelta = new Vector2(58f, 22f);
                var badgeImg = badgeGo.GetComponent<Image>();
                badgeImg.color = new Color(0.95f, 0.70f, 0.10f, 0.96f);
                badgeImg.raycastTarget = false;
                CreateLabel(badgeRt, "BadgeTxt", "使用中", 0f, 0f, 56f, 22f, 13.5f, new Color32(42, 20, 4, 255), font, outline: false);
                badgeGo.SetActive(false);

                // Style label at bottom of card
                string orderTag = info.Order <= 99 ? $"{info.Order:00} " : "";
                var nameTmp = CreateLabel(bgRt, "Name", $"{orderTag}{info.DisplayName}", 0f, -54f, cardW - 14f, 30f, 16.5f, IdleText, font, outline: true, minAutoSize: 13f);

                string capturedId = info.StyleId;
                var btn = cardGo.GetComponent<Button>();
                btn.targetGraphic = borderImg;
                btn.navigation = new Navigation { mode = Navigation.Mode.None };
                btn.onClick.AddListener(() =>
                {
                    SceneLoadingOverlay.SetBattleLoadingStyleId(capturedId);
                    RefreshState();
                });

                cards.Add(new CardSlot
                {
                    StyleId = info.StyleId,
                    DisplayName = info.DisplayName,
                    Subtitle = info.Subtitle,
                    BorderImg = borderImg,
                    BgImg = bgImg,
                    NameTmp = nameTmp,
                    ActiveBadgeGo = badgeGo
                });
            }
        }

        public void RefreshState()
        {
            string activeId = SceneLoadingOverlay.ActiveBattleStyleId;
            string activeName = "最初的战斗";
            string activeSub = string.Empty;

            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i];
                bool selected = string.Equals(c.StyleId, activeId, StringComparison.OrdinalIgnoreCase);
                if (selected)
                {
                    activeName = c.DisplayName;
                    activeSub = c.Subtitle;
                }
                c.BorderImg.color = selected ? CardBorderSelected : CardBorderIdle;
                c.BgImg.color = selected ? CardBgSelected : CardBgIdle;
                c.NameTmp.color = selected ? ActiveGoldText : IdleText;
                if (c.ActiveBadgeGo != null) c.ActiveBadgeGo.SetActive(selected);
            }

            if (currentStatusText != null)
            {
                string detail = string.IsNullOrWhiteSpace(activeSub) ? "点击任意样式一键切换，立即生效" : activeSub;
                currentStatusText.text = $"当前使用：【{activeName}】  ·  {detail}";
            }
        }

        Sprite LoadThumbSprite(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;
            byte[] bytes = File.ReadAllBytes(fullPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes))
            {
                Destroy(tex);
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            ownedAssets.Add(tex);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            ownedAssets.Add(sp);
            return sp;
        }

        static TMP_Text CreateLabel(
            RectTransform parent, string name, string text,
            float cx, float cy, float w, float h, float size,
            Color color, TMP_FontAsset font, bool outline, float minAutoSize = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.sizeDelta = new Vector2(w, h);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.enableAutoSizing = minAutoSize > 0f;
            if (minAutoSize > 0f)
            {
                tmp.fontSizeMin = minAutoSize;
                tmp.fontSizeMax = size;
            }
            RuntimeChineseFont.ApplyCrispStyle(tmp, useBoldFace: true, withOutline: outline,
                outlineColor: new Color32(14, 24, 52, 245), outlineWidth: outline ? 0.12f : 0f,
                withShadow: false, sharpness: 0.42f);
            return tmp;
        }

        static (Button Btn, TMP_Text Title) CreateOptionButton(
            RectTransform parent, string name, Sprite skin, TMP_FontAsset font,
            float cx, float cy, float w, float h,
            string title, Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.sizeDelta = new Vector2(w, h);

            var img = go.GetComponent<Image>();
            img.sprite = skin;
            img.type = skin != null && skin.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.color = IdleBtnTint;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var titleTmp = CreateLabel(rt, "Title", title, 0f, 0f, w - 24f, h - 8f, 23f, IdleText, font, outline: true, minAutoSize: 17f);
            return (btn, titleTmp);
        }
    }
}
