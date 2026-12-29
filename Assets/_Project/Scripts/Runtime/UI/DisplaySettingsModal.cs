using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Shared official-styled Display & Resolution Settings modal used identically by TitleScene and ESC System Menu.
    /// Uses the scene's serialized official 9-sliced golden-cream dialog frame and official pill button skin.
    /// </summary>
    public sealed class DisplaySettingsModal : MonoBehaviour
    {
        static readonly Color32 TitleInk = new(88, 42, 10, 255);
        static readonly Color32 SectionInk = new(112, 56, 16, 255);
        static readonly Color32 NoteInk = new(134, 72, 24, 255);
        static readonly Color32 ActiveGoldText = new(255, 244, 152, 255);
        static readonly Color32 IdleText = new(238, 244, 255, 255);
        static readonly Color32 DisabledText = new(182, 186, 196, 190);
        static readonly Color ActiveBtnTint = new(1.00f, 0.96f, 0.82f, 1.00f);
        static readonly Color IdleBtnTint = new(0.84f, 0.90f, 1.00f, 0.94f);
        static readonly Color DisabledBtnTint = new(0.55f, 0.58f, 0.64f, 0.62f);

        GameObject rootGo;
        Button windowedBtn;
        Button fullscreenBtn;
        TMP_Text windowedLabel;
        TMP_Text fullscreenLabel;

        readonly Button[] presetBtns = new Button[4];
        readonly TMP_Text[] presetTitles = new TMP_Text[4];
        readonly TMP_Text[] presetSubs = new TMP_Text[4];
        TMP_Text statusText;
        Action onClosedCallback;

        public bool IsOpen => rootGo != null && rootGo.activeSelf;

        public static DisplaySettingsModal Create(
            RectTransform stageParent,
            Sprite panelSprite,
            float panelPpuMultiplier,
            Sprite pillButtonSprite,
            TMP_FontAsset font,
            Action onClosed = null)
        {
            var existing = stageParent.Find("OfficialDisplaySettingsModal");
            if (existing != null)
            {
                var found = existing.GetComponent<DisplaySettingsModal>();
                if (found != null)
                {
                    found.onClosedCallback = onClosed;
                    return found;
                }
            }

            // Full-screen translucent dimmer extending past 1920x1120 so 16:9 (1991x1120) has zero undimmed side edges.
            var shadeGo = new GameObject("OfficialDisplaySettingsModal", typeof(RectTransform), typeof(Image), typeof(Button));
            shadeGo.transform.SetParent(stageParent, false);
            var shadeRt = shadeGo.GetComponent<RectTransform>();
            shadeRt.anchorMin = Vector2.zero;
            shadeRt.anchorMax = Vector2.one;
            shadeRt.offsetMin = new Vector2(-160f, -90f);
            shadeRt.offsetMax = new Vector2(160f, 90f);

            var shadeImg = shadeGo.GetComponent<Image>();
            shadeImg.color = new Color(0.02f, 0.05f, 0.12f, 0.62f);
            shadeImg.raycastTarget = true;

            var modal = shadeGo.AddComponent<DisplaySettingsModal>();
            modal.rootGo = shadeGo;
            modal.onClosedCallback = onClosed;

            var shadeBtn = shadeGo.GetComponent<Button>();
            shadeBtn.transition = Selectable.Transition.None;
            shadeBtn.onClick.AddListener(modal.Close);

            // Official 9-sliced golden-cream dialog frame (820 x 596)
            var boxGo = new GameObject("DialogPanel", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(shadeRt, false);
            var boxRt = boxGo.GetComponent<RectTransform>();
            boxRt.anchorMin = boxRt.anchorMax = boxRt.pivot = new Vector2(0.5f, 0.5f);
            boxRt.anchoredPosition = Vector2.zero;
            boxRt.sizeDelta = new Vector2(820f, 596f);

            var boxImg = boxGo.GetComponent<Image>();
            boxImg.sprite = panelSprite;
            boxImg.type = panelSprite != null && panelSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            boxImg.pixelsPerUnitMultiplier = panelPpuMultiplier > 0f ? panelPpuMultiplier : 1.35f;
            boxImg.raycastTarget = true;

            // Title
            CreateLabel(boxRt, "Title", "画面与分辨率设置", 0f, 254f, 680f, 50f, 30f, TitleInk, font, outline: false);

            // Section 1: Display Mode
            CreateLabel(boxRt, "ModeHeader", "显示模式（快捷键 Alt + Enter 可随时切换全屏）",
                0f, 194f, 700f, 34f, 21f, SectionInk, font, outline: false);

            (modal.windowedBtn, modal.windowedLabel, _) = CreateOptionButton(
                boxRt, "BtnModeWindowed", pillButtonSprite, font, -162f, 134f, 296f, 66f,
                "窗口模式", null, () => DisplaySettingsService.SetFullscreen(false));

            (modal.fullscreenBtn, modal.fullscreenLabel, _) = CreateOptionButton(
                boxRt, "BtnModeFullscreen", pillButtonSprite, font, 162f, 134f, 296f, 66f,
                "无边框全屏", null, () => DisplaySettingsService.SetFullscreen(true));

            // Section 2: 4 Pure 16:9 Windowed Presets (2 x 2 symmetrical grid)
            CreateLabel(boxRt, "ResHeader", "窗口分辨率（标准 16:9 原生无黑边）",
                0f, 62f, 700f, 34f, 21f, SectionInk, font, outline: false);

            Vector2[] slots =
            {
                new(-162f, 0f),
                new(162f, 0f),
                new(-162f, -86f),
                new(162f, -86f),
            };

            for (int i = 0; i < DisplaySettingsService.Presets.Length; i++)
            {
                int idx = i;
                var preset = DisplaySettingsService.Presets[i];
                var (btn, titleTmp, subTmp) = CreateOptionButton(
                    boxRt, $"BtnPreset_{preset.Width}x{preset.Height}", pillButtonSprite, font,
                    slots[i].x, slots[i].y, 296f, 72f,
                    preset.Title, preset.Subtitle,
                    () => DisplaySettingsService.SetWindowedPreset(idx));
                modal.presetBtns[i] = btn;
                modal.presetTitles[i] = titleTmp;
                modal.presetSubs[i] = subTmp;
            }

            // Status & 1080p native clarity recommendation note
            modal.statusText = CreateLabel(boxRt, "StatusLine", "", 0f, -156f, 730f, 32f, 20f, TitleInk, font, outline: false);
            CreateLabel(boxRt, "QualityHint",
                "注：本游戏原生高清贴图基准为 1920×1080，2K 及以上屏幕推荐 1920×1080 窗口模式以获得最佳锐度",
                0f, -190f, 748f, 30f, 17.5f, NoteInk, font, outline: false, minAutoSize: 14f);

            // Bottom Confirm/Close Button
            var (doneBtn, doneLbl, _) = CreateOptionButton(
                boxRt, "BtnDone", pillButtonSprite, font, 0f, -246f, 236f, 62f,
                "完成", null, modal.Close);
            doneBtn.image.color = ActiveBtnTint;
            doneLbl.color = ActiveGoldText;

            DisplaySettingsService.OnSettingsChanged += modal.OnSettingsUpdated;
            shadeGo.SetActive(false);
            return modal;
        }

        void OnDestroy()
        {
            DisplaySettingsService.OnSettingsChanged -= OnSettingsUpdated;
        }

        void OnSettingsUpdated(DisplaySettingsData _)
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

        public void RefreshState()
        {
            var cur = DisplaySettingsService.Current;
            var (dw, dh) = DisplaySettingsService.GetDesktopResolution();
            bool isFull = cur.Fullscreen;

            ApplyModeVisual(windowedBtn, windowedLabel, "窗口模式", !isFull);
            ApplyModeVisual(fullscreenBtn, fullscreenLabel, "无边框全屏", isFull);

            for (int i = 0; i < DisplaySettingsService.Presets.Length; i++)
            {
                var p = DisplaySettingsService.Presets[i];
                bool supported = Application.isEditor || DisplaySettingsService.IsWindowPresetSupported(p.Width, p.Height, dw, dh);
                bool active = !isFull && cur.Width == p.Width && cur.Height == p.Height;

                presetBtns[i].interactable = supported;
                presetBtns[i].image.color = !supported ? DisabledBtnTint : active ? ActiveBtnTint : IdleBtnTint;
                presetTitles[i].text = active ? $"●  {p.Title}" : p.Title;
                presetTitles[i].color = !supported ? DisabledText : active ? ActiveGoldText : IdleText;

                if (presetSubs[i] != null)
                {
                    presetSubs[i].text = !supported ? "当前屏幕请用无边框全屏" : active ? $"{p.Subtitle} · 当前使用" : p.Subtitle;
                    presetSubs[i].color = !supported ? DisabledText : active ? ActiveGoldText : new Color32(212, 228, 255, 235);
                }
            }

            string modeDesc = isFull
                ? $"无边框全屏（{dw} × {dh}）"
                : $"{cur.Width} × {cur.Height}（窗口模式）";
            if (Application.isEditor)
                modeDesc += " · 编辑器预览已保存";
            statusText.text = $"当前设置：{modeDesc}   |   当前显示器：{dw} × {dh}";
        }

        static void ApplyModeVisual(Button btn, TMP_Text label, string caption, bool selected)
        {
            if (btn == null || label == null) return;
            btn.image.color = selected ? ActiveBtnTint : IdleBtnTint;
            label.text = selected ? $"●  {caption}" : caption;
            label.color = selected ? ActiveGoldText : IdleText;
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
            tmp.raycastTarget = false;
            tmp.enableAutoSizing = minAutoSize > 0f;
            if (minAutoSize > 0f)
            {
                tmp.fontSizeMin = minAutoSize;
                tmp.fontSizeMax = size;
            }
            RuntimeChineseFont.ApplyCrispStyle(tmp, useBoldFace: true, withOutline: outline,
                outlineColor: new Color32(18, 34, 68, 255), outlineWidth: outline ? 0.14f : 0f,
                withShadow: false, sharpness: 0.42f);
            return tmp;
        }

        static (Button Btn, TMP_Text Title, TMP_Text Subtitle) CreateOptionButton(
            RectTransform parent, string name, Sprite skin, TMP_FontAsset font,
            float cx, float cy, float w, float h,
            string title, string subtitle, Action onClick)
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

            bool hasSub = !string.IsNullOrEmpty(subtitle);
            var titleTmp = CreateLabel(rt, "Title", title, 0f, hasSub ? 11f : 0f, w - 24f, hasSub ? 34f : h - 8f,
                hasSub ? 23f : 24f, IdleText, font, outline: true, minAutoSize: 18f);

            TMP_Text subTmp = null;
            if (hasSub)
                subTmp = CreateLabel(rt, "Subtitle", subtitle, 0f, -15f, w - 20f, 24f, 16.5f,
                    new Color32(212, 228, 255, 235), font, outline: true, minAutoSize: 13f);

            return (btn, titleTmp, subTmp);
        }
    }
}
