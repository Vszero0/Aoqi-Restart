using System;
using System.Collections.Generic;
using Aoqi.Runtime.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class BattleExpCardData
    {
        public Sprite Avatar;
        public string Name;
        public string LevelText;
        public string ExpGainedText;
        public string NextLevelExpText;
        public bool HighlightLevelUp, AtMaxLevel;
    }

    internal sealed class BattleResultView : PassiveView
    {
        readonly CanvasGroup fade;
        readonly RectTransform bannerGroup, expGroup, evolveGroup;
        readonly RectTransform card;
        readonly Image win, lose, winRibbon, loseRibbon, portrait;
        readonly Text subtitle, name, contribution, stats, fallback, rematch, back;
        readonly BattleResultConfirm bannerOk;
        readonly GameObject replayBtnObj;

        // Official Flash EvolutionPanelRes (battle_gainexp_res / classic_popups/pet_evolve)
        readonly Image evolveBg, evolvePortrait, evolveOkImg;
        readonly TextMeshProUGUI evolveName, evolveLevel;
        readonly TextMeshProUGUI[] evolveOldStats = new TextMeshProUGUI[8];
        readonly TextMeshProUGUI[] evolveNewStats = new TextMeshProUGUI[8];

        // Official Flash GainExpPanelRes and six card slots.
        const int ExpSlotCount = 6;
        const float ExpPanelScale = 0.93f;
        readonly Image expPanelBg, expTitleImg;
        readonly TextMeshProUGUI expTitleFallback, expRewardText;
        readonly Image[] slotCardImgs = new Image[ExpSlotCount];
        readonly GameObject[] slotContent = new GameObject[ExpSlotCount];
        readonly TextMeshProUGUI[] slotNames = new TextMeshProUGUI[ExpSlotCount];
        readonly Image[] slotAvatars = new Image[ExpSlotCount];
        readonly TextMeshProUGUI[] slotLevels = new TextMeshProUGUI[ExpSlotCount];
        readonly TextMeshProUGUI[] slotGained = new TextMeshProUGUI[ExpSlotCount];
        readonly TextMeshProUGUI[] slotNext = new TextMeshProUGUI[ExpSlotCount];

        readonly TextMeshProUGUI[] slotNextLabels = new TextMeshProUGUI[ExpSlotCount];
        Sprite cardFilledSprite, cardEmptySprite;
        ActionClip expTitleClip;
        RectTransform activeAnimRoot;
        float activeBaseScale = 1f;
        float age;
        readonly Sprite circleMaskSprite, levelPillSprite;
        internal event Action Rematch, Back, Replay;

        static TextMeshProUGUI ExpLabel(Transform parent, string text, float y, float width, float height,
            float size, Color32 color, bool bold = false, float minSize = 0, float spacing = 0)
        {
            var go = new GameObject("ExpLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            var label = go.GetComponent<TextMeshProUGUI>();
            label.rectTransform.SetParent(parent, false);
            label.rectTransform.anchoredPosition = new Vector2(0, y);
            label.rectTransform.sizeDelta = new Vector2(width, height);
            var font = bold ? RuntimeChineseFont.GetBoldUiFont() : RuntimeChineseFont.GetUiFont();
            if (font != null) label.font = font;
            // Use the actual font weight. Extra dilation and outlines fill in small Chinese glyphs.
            label.fontStyle = FontStyles.Normal;
            label.text = text;
            label.fontSize = size;
            label.characterSpacing = spacing;
            label.color = color;
            label.alignment = TextAlignmentOptions.Midline;
            label.enableWordWrapping = false;
            label.overflowMode = minSize > 0 ? TextOverflowModes.Ellipsis : TextOverflowModes.Overflow;
            label.raycastTarget = false;
            if (minSize > 0)
            {
                label.fontSizeMin = minSize;
                label.fontSizeMax = size;
                label.enableAutoSizing = true;
            }
            return label;
        }

        BattleResultConfirm CreateOkButton(Transform parent, float y, Texture2D sheet)
        {
            var hitArea = ui.Panel(parent, Color.clear, 0, y, 164, 52);
            hitArea.gameObject.name = "ResultConfirm";
            hitArea.raycastTarget = true;
            var button = hitArea.gameObject.AddComponent<BattleResultConfirm>();
            button.targetGraphic = hitArea;
            button.Initialize(ui, sheet);
            button.onClick.AddListener(() => ui.Dispatch(() => Back?.Invoke()));
            return button;
        }

        internal BattleResultView(Transform parent, SandboxWidgets ui) : base(parent, ui, "Settlement")
        {
            fade = root.gameObject.AddComponent<CanvasGroup>();
            var backdrop = ui.Panel(root, new Color(0, 0, 0, .64f), 0, 0, 0, 0);
            SandboxWidgets.Stretch(backdrop.rectTransform);
            backdrop.raycastTarget = true;

            // --- Group 1: Clean Victory / Defeat Banner ---
            bannerGroup = ui.Box(root, "ResultBanner", 0, 0, 780, 520);
            winRibbon = Art(bannerGroup, "win_ribbon", 0, 71, 780, 148);
            loseRibbon = Art(bannerGroup, "lose_ribbon", 0, 84, 780, 154);
            win = Art(bannerGroup, "win_emblem", 0, 121, 324, 272);
            lose = Art(bannerGroup, "lose_emblem", 0, 127, 336, 190);
            win.preserveAspect = lose.preserveAspect = true;
            fallback = ui.Label(bannerGroup, "", 0, 103, 320, 60, 32, true);
            subtitle = ui.Label(bannerGroup, "", 0, 15, 340, 25, 16, true);
            subtitle.color = fallback.color = SandboxWidgets.Gold;

            card = Art(bannerGroup, "panel_card_bg", 0, -68, 460, 112).rectTransform;
            portrait = ui.Panel(card, Color.white, -177, 0, 72, 72);
            portrait.preserveAspect = true;
            name = ui.Label(card, "", -71, 13, 135, 36, 14, true);
            name.color = SandboxWidgets.Gold;
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 10;
            name.resizeTextMaxSize = 14;
            contribution = ui.Label(card, "", -71, -14, 135, 22, 12);
            stats = ui.Label(card, "", 111, 0, 216, 84, 12);
            name.alignment = contribution.alignment = stats.alignment = TextAnchor.MiddleLeft;
            stats.lineSpacing = 1.45f;
            stats.resizeTextForBestFit = true;
            stats.resizeTextMinSize = 9;
            stats.resizeTextMaxSize = 12;

            rematch = Pill(bannerGroup, "", true, -85, -163, 154, 46, 17, () => Rematch?.Invoke());
            back = Pill(bannerGroup, "", false, 85, -163, 154, 46, 17, () => Back?.Invoke());

            var confirmSheet = Resources.Load<Texture2D>("BattleResultConfirm");
            bannerOk = CreateOkButton(bannerGroup, -78, confirmSheet);
            bannerOk.gameObject.SetActive(false);

            var replay = ui.Button(bannerGroup, "回放本局", 0, -208, 104, 30, () => Replay?.Invoke(), 13, true);
            replayBtnObj = replay.transform.parent.gameObject;
            replayBtnObj.GetComponent<Image>().color = Color.clear;
            replay.color = SandboxWidgets.Gold;

            // --- Group 2: 1:1 Official Flash GainExpPanelRes (shifted down slightly so top shooting stars never clip) ---
            expGroup = ui.Box(root, "GainExpPanel", 0, -26, 820, 488);
            expPanelBg = ui.Panel(expGroup, Color.white, 0, 0, 820, 488);
            expPanelBg.preserveAspect = true;
            expPanelBg.raycastTarget = false;

            // 14-frame official shooting-star 「战斗胜利」 animation — kept fully inside top viewport
            expTitleImg = ui.Panel(expGroup, Color.white, 0, 214, 386, 122);
            expTitleImg.preserveAspect = true;
            expTitleImg.raycastTarget = false;
            expTitleFallback = ExpLabel(expGroup, "战斗胜利", 212, 280, 50, 34, new Color32(255, 224, 92, 255), bold: true);

            circleMaskSprite = CreateCircleMask();
            levelPillSprite = CreateRoundedRectSprite(264, 54, 26, 2, new Color32(100, 37, 14, 255), new Color32(255, 224, 127, 255));

            // One footprint for both Flash sprites (their native widths differ by 20 px).
            const float cardW = 120, cardH = 178, pitch = 126;
            var ink = new Color32(102, 43, 12, 255);
            var cream = new Color32(255, 249, 217, 255);
            for (int i = 0; i < ExpSlotCount; i++)
            {
                float x = (i - (ExpSlotCount - 1) * .5f) * pitch;
                var cardImg = ui.Panel(expGroup, Color.white, x, 66, cardW, cardH);
                slotCardImgs[i] = cardImg;
                var content = ui.Box(cardImg.transform, "Content", 0, 0, cardW, cardH);
                slotContent[i] = content.gameObject;

                slotNames[i] = ExpLabel(content, "", 73, 104, 22, 15, ink, bold: true, minSize: 10.5f, spacing: 3);
                var avMask = ui.Panel(content, Color.white, 0, 33, 54, 54);
                avMask.sprite = circleMaskSprite;
                avMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                var avImg = ui.Panel(avMask.transform, Color.white, 0, 0, 56, 56);
                avImg.preserveAspect = true;
                slotAvatars[i] = avImg;

                var lvBg = ui.Panel(content, Color.white, 0, 5, 88, 18);
                lvBg.sprite = levelPillSprite;
                slotLevels[i] = ExpLabel(lvBg.transform, "", 0, 81, 18, 12.5f, cream, bold: true, minSize: 9);

                // Align the two values to the printed wells at y=246 and 329 on the 372px card.
                ExpLabel(content, "获得经验", -12, 108, 22, 12.5f, ink, bold: true, minSize: 9.5f, spacing: 3);
                slotGained[i] = ExpLabel(content, "", -29, 66, 20, 16, cream, bold: true, minSize: 9);
                slotNextLabels[i] = ExpLabel(content, "升级还需", -48, 108, 22, 12.5f, ink, bold: true, minSize: 9.5f, spacing: 3);
                slotNext[i] = ExpLabel(content, "", -68, 66, 20, 15, cream, bold: true, minSize: 9);
            }

            // Use the gold strip already painted into the panel, with a fine divider on each side.
            var rewards = ui.Box(expGroup, "Rewards", 0, -88, 724, 84);
            var bronze = new Color32(144, 66, 11, 255);
            for (int side = -1; side <= 1; side += 2)
            {
                ui.Panel(rewards, new Color32(164, 86, 17, 155), side * 122, 17, 126, 1);
                var diamond = ui.Panel(rewards, bronze, side * 51, 17, 5, 5);
                diamond.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            }
            ExpLabel(rewards, "获得物品", 17, 94, 24, 16, bronze, bold: true, spacing: 10);
            expRewardText = ExpLabel(rewards, "", -13, 692, 42, 17, ink, bold: true, minSize: 12);
            expRewardText.enableWordWrapping = true;
            expRewardText.maxVisibleLines = 2;

            CreateOkButton(expGroup, -168, confirmSheet);

            expGroup.gameObject.SetActive(false);

            // --- Group 3: 1:1 Official Flash EvolutionPanelRes (pet_evolve_bg.png 878x892 scaled to 960x540) ---
            const float evoScale = 0.5f;
            const float bgX = 520f, bgY = 113f, bgW = 878f, bgH = 892f;
            float evoW = bgW * evoScale, evoH = bgH * evoScale;
            evolveGroup = ui.Box(root, "EvolutionPanel", 0, 0, evoW, evoH);
            evolveBg = ui.Panel(evolveGroup, Color.white, 0, 0, evoW, evoH);
            evolveBg.preserveAspect = true;
            evolveBg.raycastTarget = false;

            Vector2 EvoPos(float x, float y, float w, float h) =>
                new(((x - bgX + w * 0.5f) - bgW * 0.5f) * evoScale,
                    (bgH * 0.5f - (y - bgY + h * 0.5f)) * evoScale);

            var portPos = EvoPos(596f, 408f, 352f, 340f);
            evolvePortrait = ui.Panel(evolveGroup, Color.white, portPos.x, portPos.y, 352f * evoScale, 340f * evoScale);
            evolvePortrait.preserveAspect = true;

            TextMeshProUGUI EvoText(float x, float y, float w, float h, float sz, Color32 col, TextAlignmentOptions align)
            {
                var pos = EvoPos(x, y, w, h);
                var lbl = ExpLabel(evolveGroup, "", pos.y, w * evoScale, h * evoScale, sz, col, bold: true, minSize: 9f);
                lbl.rectTransform.anchoredPosition = pos;
                lbl.alignment = align;
                return lbl;
            }

            evolveName = EvoText(652f, 346f, 244f, 40f, 17f, new Color32(255, 240, 140, 255), TextAlignmentOptions.Center);
            evolveLevel = EvoText(680f, 788f, 184f, 40f, 16f, new Color32(255, 240, 160, 255), TextAlignmentOptions.Center);
            float[] statYs = { 390f, 440f, 492f, 543f, 592f, 643f, 695f, 747f };
            for (int i = 0; i < 8; i++)
            {
                evolveOldStats[i] = EvoText(1044f, statYs[i], 112f, 36f, 14f, new Color32(255, 244, 210, 255), TextAlignmentOptions.Center);
                evolveNewStats[i] = EvoText(1222f, statYs[i], 144f, 36f, 14f, new Color32(124, 255, 91, 255), TextAlignmentOptions.MidlineLeft);
            }

            var okPos = EvoPos(841f, 860f, 235f, 75f);
            evolveOkImg = ui.Panel(evolveGroup, Color.white, okPos.x, okPos.y, 235f * evoScale, 75f * evoScale);
            evolveOkImg.preserveAspect = true;
            evolveOkImg.raycastTarget = true;
            var evoBtn = evolveOkImg.gameObject.AddComponent<Button>();
            evoBtn.targetGraphic = evolveOkImg;
            evoBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            evoBtn.onClick.AddListener(() => ui.Dispatch(() => Back?.Invoke()));
            evolveGroup.gameObject.SetActive(false);
        }

        internal override void ApplySprites(ExternalAssetProvider assets)
        {
            base.ApplySprites(assets);
            var bgSp = assets.LoadUiSprite("battle/settlement/gainexp_panel_bg.png");
            if (bgSp != null) expPanelBg.sprite = bgSp;
            else expPanelBg.color = new Color32(74, 12, 10, 245);

            cardFilledSprite = assets.LoadUiSprite("battle/settlement/gainexp_card_filled.png");
            cardEmptySprite = assets.LoadUiSprite("battle/settlement/gainexp_card_empty.png");

            expTitleClip = assets.LoadUiClip("battle/settlement/gainexp_title_atlas", "play");
            var titleFallbackSp = assets.LoadUiSprite("battle/settlement/gainexp_title.png");
            if (expTitleClip != null || titleFallbackSp != null)
            {
                expTitleImg.sprite = expTitleClip != null ? expTitleClip.FrameAt(0) : titleFallbackSp;
                expTitleImg.enabled = true;
                expTitleFallback.gameObject.SetActive(false);
            }
            else
            {
                expTitleImg.enabled = false;
                expTitleFallback.gameObject.SetActive(true);
            }

            var evoBgSp = assets.LoadUiSprite("classic_popups/pet_evolve_bg.png");
            if (evoBgSp != null) evolveBg.sprite = evoBgSp;
            else evolveBg.color = new Color32(74, 12, 10, 245);
            var evoOkSp = assets.LoadUiSprite("classic_popups/pet_evolve_ok.png");
            if (evoOkSp != null) evolveOkImg.sprite = evoOkSp;
            else evolveOkImg.color = new Color32(42, 166, 248, 255);

        }

        internal void RenderBanner(bool victory, string caption, bool showMvpCard, Sprite pet, string mvp, string score,
            string totals, string rematchLabel, string backLabel, bool showReplay)
        {
            expGroup.gameObject.SetActive(false);
            evolveGroup.gameObject.SetActive(false);
            bannerGroup.gameObject.SetActive(true);
            activeAnimRoot = bannerGroup;
            activeBaseScale = 1f;

            win.enabled = victory && win.sprite;
            lose.enabled = !victory && lose.sprite;
            winRibbon.enabled = victory && winRibbon.sprite;
            loseRibbon.enabled = !victory && loseRibbon.sprite;
            fallback.text = win.enabled || lose.enabled ? "" : victory ? "战斗胜利" : "战斗失败";
            subtitle.text = caption ?? "";
            subtitle.gameObject.SetActive(!string.IsNullOrEmpty(caption));

            card.gameObject.SetActive(showMvpCard);
            if (showMvpCard)
            {
                card.anchoredPosition = new Vector2(0, -68);
                portrait.sprite = pet;
                name.text = mvp;
                contribution.text = score;
                stats.text = totals;
            }

            float btnY = showMvpCard ? -163f : -78f;
            bool useOfficialSingleOk = !showMvpCard && string.IsNullOrEmpty(rematchLabel);
            bannerOk.gameObject.SetActive(useOfficialSingleOk);
            if (useOfficialSingleOk) bannerOk.SetVictory(victory);

            rematch.text = rematchLabel;
            rematch.transform.parent.gameObject.SetActive(!useOfficialSingleOk && rematchLabel.Length > 0);
            ((RectTransform)rematch.transform.parent).anchoredPosition = new Vector2(-85, btnY);
            back.text = backLabel;
            back.transform.parent.gameObject.SetActive(!useOfficialSingleOk);
            ((RectTransform)back.transform.parent).anchoredPosition = new Vector2(rematchLabel.Length > 0 ? 85 : 0, btnY);
            replayBtnObj.SetActive(showReplay);
            if (showReplay) ((RectTransform)replayBtnObj.transform).anchoredPosition = new Vector2(0, btnY - 45f);

            age = 0;
            Tick(0);
        }

        internal void RenderExpPanel(IReadOnlyList<BattleExpCardData> cards, string rewardsSummary)
        {
            bannerGroup.gameObject.SetActive(false);
            evolveGroup.gameObject.SetActive(false);
            expGroup.gameObject.SetActive(true);
            activeAnimRoot = expGroup;
            activeBaseScale = ExpPanelScale;

            for (int i = 0; i < ExpSlotCount; i++)
            {
                bool has = cards != null && i < cards.Count && cards[i] != null;
                slotCardImgs[i].sprite = has ? cardFilledSprite : cardEmptySprite;
                slotCardImgs[i].color = slotCardImgs[i].sprite != null
                    ? Color.white
                    : (has ? new Color32(255, 214, 86, 255) : new Color32(236, 188, 66, 200));
                slotContent[i].SetActive(has);
                if (!has) continue;
                var d = cards[i];
                slotNames[i].text = d.Name ?? "";
                slotAvatars[i].sprite = d.Avatar;
                slotAvatars[i].enabled = d.Avatar != null;
                slotLevels[i].text = d.LevelText ?? "";
                slotLevels[i].color = d.HighlightLevelUp ? new Color32(255, 224, 68, 255) : new Color32(255, 246, 204, 255);
                slotGained[i].text = d.ExpGainedText ?? "0";
                slotNextLabels[i].text = d.AtMaxLevel ? "当前状态" : "升级还需";
                slotNext[i].text = d.NextLevelExpText ?? "0";
            }

            bool empty = string.IsNullOrWhiteSpace(rewardsSummary);
            var rewardFont = empty ? RuntimeChineseFont.GetUiFont() : RuntimeChineseFont.GetBoldUiFont();
            if (rewardFont != null) expRewardText.font = rewardFont;
            expRewardText.fontSizeMax = empty ? 15 : 17;
            expRewardText.text = empty ? "本次未获得物品" : rewardsSummary;
            age = 0;
            Tick(0);
        }

        internal void RenderEvolution(Sprite petPortrait, string petName, int level, int[] beforeStats8, int[] afterStats8)
        {
            bannerGroup.gameObject.SetActive(false);
            expGroup.gameObject.SetActive(false);
            evolveGroup.gameObject.SetActive(true);
            activeAnimRoot = evolveGroup;
            activeBaseScale = 1f;

            evolvePortrait.sprite = petPortrait;
            evolvePortrait.enabled = petPortrait != null;
            evolveName.text = petName ?? "";
            evolveLevel.text = $"Lv.{level}";
            var cream = new Color32(255, 244, 210, 255);
            var green = new Color32(124, 255, 91, 255);
            for (int i = 0; i < 8; i++)
            {
                int oldVal = beforeStats8 != null && i < beforeStats8.Length ? beforeStats8[i] : 0;
                int newVal = afterStats8 != null && i < afterStats8.Length ? afterStats8[i] : 0;
                evolveOldStats[i].text = oldVal.ToString();
                evolveNewStats[i].text = newVal.ToString();
                evolveNewStats[i].color = oldVal == newVal ? cream : green;
            }
            age = 0;
            Tick(0);
        }

        internal void Tick(float delta)
        {
            age += delta;
            float t = Mathf.Clamp01(age / .30f);
            fade.alpha = Mathf.SmoothStep(0, 1, t);
            if (activeAnimRoot != null)
            {
                float mult = t >= 1f ? 1f : (1f - .22f * Mathf.Pow(1f - t, 3f) + .04f * Mathf.Sin(Mathf.PI * t));
                activeAnimRoot.localScale = Vector3.one * (activeBaseScale * mult);
            }
            if (expGroup.gameObject.activeSelf && expTitleClip != null && expTitleClip.Frames.Length > 0)
            {
                int f = Mathf.Min(expTitleClip.Frames.Length - 1, Mathf.FloorToInt(age * expTitleClip.Timing.Fps));
                expTitleImg.sprite = expTitleClip.FrameAt(f);
            }
        }

        internal void Dispose()
        {
            foreach (var sprite in new[] { circleMaskSprite, levelPillSprite })
            {
                if (!sprite) continue;
                UnityEngine.Object.Destroy(sprite.texture);
                UnityEngine.Object.Destroy(sprite);
            }
        }

        static Sprite CreateCircleMask()
        {
            const int sz = 96;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            var pixels = new Color32[sz * sz];
            float c = (sz - 1) * 0.5f, r = sz * 0.5f - 1f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt((r - d + 0.5f) * 255f), 0, 255);
                    pixels[y * sz + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// High-DPI analytical SDF rounded-rectangle vector sprite (zero bitmap stretch blur).
        /// </summary>
        static Sprite CreateRoundedRectSprite(int w, int h, float radius, float border, Color32 fill, Color32 stroke)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            float hw = w * 0.5f, hh = h * 0.5f;
            float bx = hw - radius - 1f, by = hh - radius - 1f;
            for (int y = 0; y < h; y++)
            {
                float dy = Mathf.Abs(y + 0.5f - hh) - by;
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - hw) - bx;
                    float ox = Mathf.Max(dx, 0f), oy = Mathf.Max(dy, 0f);
                    float dist = Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;
                    if (dist >= 0.75f)
                    {
                        pixels[y * w + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    float outerAlpha = Mathf.Clamp01(0.5f - dist);
                    float innerBlend = Mathf.Clamp01(0.5f - (dist + border));
                    byte r = (byte)Mathf.RoundToInt(Mathf.Lerp(stroke.r, fill.r, innerBlend));
                    byte g = (byte)Mathf.RoundToInt(Mathf.Lerp(stroke.g, fill.g, innerBlend));
                    byte b = (byte)Mathf.RoundToInt(Mathf.Lerp(stroke.b, fill.b, innerBlend));
                    byte a = (byte)Mathf.RoundToInt(Mathf.Lerp(stroke.a, fill.a, innerBlend) * outerAlpha);
                    pixels[y * w + x] = new Color32(r, g, b, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
