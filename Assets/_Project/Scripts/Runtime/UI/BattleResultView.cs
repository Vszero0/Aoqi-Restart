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
        public bool HighlightLevelUp;
    }

    internal sealed class BattleResultView : PassiveView
    {
        readonly CanvasGroup fade;
        readonly RectTransform bannerGroup, expGroup;
        readonly RectTransform card;
        readonly Image win, lose, winRibbon, loseRibbon, portrait;
        readonly Text subtitle, name, contribution, stats, fallback, rematch, back;
        readonly BattleResultConfirm bannerOk;
        readonly GameObject replayBtnObj;

        // 1:1 Official Flash GainExpPanelRes (gainexp_res.swf) + crisp 72px Bold SDF TMP + procedural vector boxes
        const int ExpSlotCount = 6;
        const float ExpPanelScale = 0.93f;
        readonly Image expPanelBg, expTitleImg, expRewardBoxImg;
        readonly TextMeshProUGUI expTitleFallback, expRewardTitle, expRewardText;
        readonly Image[] slotCardImgs = new Image[ExpSlotCount];
        readonly GameObject[] slotContent = new GameObject[ExpSlotCount];
        readonly TextMeshProUGUI[] slotNames = new TextMeshProUGUI[ExpSlotCount];
        readonly Image[] slotAvatars = new Image[ExpSlotCount];
        readonly TextMeshProUGUI[] slotLevels = new TextMeshProUGUI[ExpSlotCount];
        readonly TextMeshProUGUI[] slotGained = new TextMeshProUGUI[ExpSlotCount];
        readonly TextMeshProUGUI[] slotNext = new TextMeshProUGUI[ExpSlotCount];

        readonly Dictionary<string, Material> sdfMaterials = new();
        Sprite cardFilledSprite, cardEmptySprite;
        ActionClip expTitleClip;
        RectTransform activeAnimRoot;
        float activeBaseScale = 1f;
        float age;
        Sprite circleMaskSprite, levelPillSprite, rewardBoxSprite;
        internal event Action Rematch, Back, Replay;

        Material GetSdfMaterial(TMP_FontAsset font, string key, float faceDilate, float outlineWidth, Color32? outlineColor,
            bool underlay = true, float underlayAlpha = 0.75f)
        {
            if (font == null || font.material == null) return null;
            if (sdfMaterials.TryGetValue(key, out var cached) && cached != null) return cached;
            var mat = new Material(font.material);
            mat.SetFloat(ShaderUtilities.ID_FaceDilate, faceDilate);
            if (outlineColor.HasValue && outlineWidth > 0.001f)
            {
                mat.EnableKeyword("OUTLINE_ON");
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, outlineWidth);
                mat.SetColor(ShaderUtilities.ID_OutlineColor, outlineColor.Value);
                mat.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0.02f);
            }
            if (underlay)
            {
                mat.EnableKeyword("UNDERLAY_ON");
                mat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0.08f, 0.02f, 0f, underlayAlpha));
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.45f);
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.55f);
                mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.12f);
                mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.12f);
            }
            sdfMaterials[key] = mat;
            return mat;
        }

        TextMeshProUGUI TmpLabel(Transform parent, string text, float x, float y, float w, float h,
            float size, Color color, string styleKey, float faceDilate, float outlineWidth, Color32? outlineColor,
            bool underlay = true)
        {
            var go = new GameObject("Tmp", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            var font = RuntimeChineseFont.GetBoldUiFont();
            if (font != null)
            {
                tmp.font = font;
                var mat = GetSdfMaterial(font, styleKey, faceDilate, outlineWidth, outlineColor, underlay);
                if (mat != null) tmp.fontSharedMaterial = mat;
            }
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            return tmp;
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
            expTitleFallback = TmpLabel(expGroup, "战斗胜利", 0, 212, 280, 50, 34, new Color32(255, 224, 92, 255),
                "title_fb", faceDilate: 0.14f, outlineWidth: 0.26f, outlineColor: new Color32(102, 24, 4, 255));

            // 6 official vertical yellow pet EXP cards at exact Flash X offsets
            circleMaskSprite = CreateCircleMask();
            levelPillSprite = CreateRoundedRectSprite(164, 40, 18f, 3f, new Color32(88, 24, 6, 248), new Color32(255, 214, 92, 255));
            rewardBoxSprite = CreateRoundedRectSprite(740, 152, 22f, 5f, new Color32(62, 24, 10, 248), new Color32(226, 166, 62, 255));

            float[] slotX = { -317f, -190f, -64f, 63f, 190f, 317f };
            const float cardW = 124f, cardH = 172f;
            for (int i = 0; i < ExpSlotCount; i++)
            {
                var cardImg = ui.Panel(expGroup, Color.white, slotX[i], 54, cardW, cardH);
                cardImg.preserveAspect = true;
                cardImg.raycastTarget = false;
                slotCardImgs[i] = cardImg;

                var content = ui.Box(cardImg.transform, "Content", 0, 0, cardW, cardH);
                slotContent[i] = content.gameObject;

                // Bold high-contrast dark-espresso pet name
                var nm = TmpLabel(content, "", 0, 73, cardW - 14, 24, 15.5f, new Color32(68, 24, 2, 255),
                    "card_dark", faceDilate: 0.10f, outlineWidth: 0f, outlineColor: null, underlay: false);
                nm.enableAutoSizing = true;
                nm.fontSizeMin = 11.5f;
                nm.fontSizeMax = 15.5f;
                slotNames[i] = nm;

                // Circular avatar inside the official orange circle socket
                var avMask = ui.Panel(content, Color.white, 0, 32, 54, 54);
                avMask.sprite = circleMaskSprite;
                avMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                var avImg = ui.Panel(avMask.transform, Color.white, 0, 0, 56, 56);
                avImg.preserveAspect = true;
                avImg.raycastTarget = false;
                slotAvatars[i] = avImg;

                // Crisp vector dark-crimson pill badge for Level (zero white-on-yellow washing out!)
                var lvBg = ui.Panel(content, Color.white, 0, 3, 82, 20);
                lvBg.sprite = levelPillSprite;
                var lv = TmpLabel(lvBg.transform, "", 0, 0, 78, 20, 13.5f, new Color32(255, 244, 178, 255),
                    "card_lv", faceDilate: 0.10f, outlineWidth: 0.18f, outlineColor: new Color32(52, 12, 2, 255));
                lv.enableAutoSizing = true;
                lv.fontSizeMin = 10.5f;
                lv.fontSizeMax = 13.5f;
                slotLevels[i] = lv;

                // Bold dark headings + crisp outlined light numbers inside the 2 brown pills
                TmpLabel(content, "获得经验", 0, -15, cardW - 10, 18, 12.5f, new Color32(74, 26, 4, 255),
                    "card_dark", faceDilate: 0.10f, outlineWidth: 0f, outlineColor: null, underlay: false);
                slotGained[i] = TmpLabel(content, "", 0, -32, cardW - 20, 22, 16f, Color.white,
                    "card_num", faceDilate: 0.12f, outlineWidth: 0.24f, outlineColor: new Color32(68, 22, 2, 255));

                TmpLabel(content, "下次升级需经验", 0, -51, cardW - 6, 18, 12f, new Color32(74, 26, 4, 255),
                    "card_dark", faceDilate: 0.10f, outlineWidth: 0f, outlineColor: null, underlay: false);
                slotNext[i] = TmpLabel(content, "", 0, -68, cardW - 20, 22, 16f, Color.white,
                    "card_num", faceDilate: 0.12f, outlineWidth: 0.24f, outlineColor: new Color32(68, 22, 2, 255));
            }

            // Procedural crisp high-DPI vector rounded-rect reward box centered in the bottom yellow strip
            expRewardBoxImg = ui.Panel(expGroup, Color.white, 0, -88, 370, 76);
            expRewardBoxImg.sprite = rewardBoxSprite;
            expRewardBoxImg.raycastTarget = false;
            expRewardTitle = TmpLabel(expRewardBoxImg.transform, "获得物品", 0, 20, 200, 26, 16f, new Color32(255, 224, 102, 255),
                "rew_title", faceDilate: 0.12f, outlineWidth: 0.22f, outlineColor: new Color32(52, 16, 2, 255));
            expRewardText = TmpLabel(expRewardBoxImg.transform, "没有获得物品", 0, -11, 344, 34, 17.5f, Color.white,
                "rew_body", faceDilate: 0.12f, outlineWidth: 0.22f, outlineColor: new Color32(42, 14, 2, 255));
            expRewardText.enableAutoSizing = true;
            expRewardText.fontSizeMin = 13f;
            expRewardText.fontSizeMax = 17.5f;

            CreateOkButton(expGroup, -168, confirmSheet);

            expGroup.gameObject.SetActive(false);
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

        }

        internal void RenderBanner(bool victory, string caption, bool showMvpCard, Sprite pet, string mvp, string score,
            string totals, string rematchLabel, string backLabel, bool showReplay)
        {
            expGroup.gameObject.SetActive(false);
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
                slotNext[i].text = d.NextLevelExpText ?? "0";
            }

            expRewardText.text = string.IsNullOrEmpty(rewardsSummary) ? "没有获得物品" : rewardsSummary;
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
