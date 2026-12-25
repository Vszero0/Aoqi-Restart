using System;
using System.Collections.Generic;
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
        readonly GameObject replayBtnObj;

        // Official GainExpPanel (Image 2) widgets
        readonly Image expTitleImg, expOkImg;
        readonly Text expTitleFallback, expRewardText, expOkFallback;
        readonly RectTransform[] slotRoots = new RectTransform[5];
        readonly GameObject[] slotFilled = new GameObject[5];
        readonly GameObject[] slotEmpty = new GameObject[5];
        readonly Text[] slotNames = new Text[5];
        readonly Image[] slotAvatars = new Image[5];
        readonly Text[] slotLevels = new Text[5];
        readonly Text[] slotGained = new Text[5];
        readonly Text[] slotNext = new Text[5];

        RectTransform activeAnimRoot;
        float age;
        Sprite circleMaskSprite;
        internal event Action Rematch, Back, Replay;

        internal BattleResultView(Transform parent, SandboxWidgets ui) : base(parent, ui, "Settlement")
        {
            fade = root.gameObject.AddComponent<CanvasGroup>();
            var backdrop = ui.Panel(root, new Color(0, 0, 0, .64f), 0, 0, 0, 0);
            SandboxWidgets.Stretch(backdrop.rectTransform);
            backdrop.raycastTarget = true;

            // --- Group 1: Clean Victory / Defeat Banner (Full-max-level Victory, Prologue Vision, Defeat, Sandbox) ---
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
            var replay = ui.Button(bannerGroup, "回放本局", 0, -208, 104, 30, () => Replay?.Invoke(), 13, true);
            replayBtnObj = replay.transform.parent.gameObject;
            replayBtnObj.GetComponent<Image>().color = Color.clear;
            replay.color = SandboxWidgets.Gold;

            // --- Group 2: Official GainExp Settlement Panel (Victory with <Lv.100 pets) ---
            expGroup = ui.Box(root, "GainExpPanel", 0, -6, 760, 444);
            var goldFrame = ui.Panel(expGroup, new Color32(238, 190, 62, 255), 0, 0, 760, 444);
            goldFrame.raycastTarget = false;
            var crimsonBg = ui.Panel(expGroup, new Color32(74, 12, 10, 252), 0, 0, 744, 428);
            crimsonBg.raycastTarget = false;

            // Shooting-star 「战斗胜利」 header
            expTitleImg = ui.Panel(expGroup, Color.white, 0, 220, 380, 126);
            expTitleImg.preserveAspect = true;
            expTitleImg.raycastTarget = false;
            expTitleFallback = ui.Label(expGroup, "战斗胜利", 0, 214, 280, 50, 34, true);
            expTitleFallback.color = new Color32(255, 224, 92, 255);

            // 5 vertical golden pet EXP cards
            circleMaskSprite = CreateCircleMask();
            const float cardW = 132f, cardH = 228f, gap = 12f;
            float startX = -((5 * cardW + 4 * gap) * 0.5f) + cardW * 0.5f;
            for (int i = 0; i < 5; i++)
            {
                float cx = startX + i * (cardW + gap);
                var sr = ui.Box(expGroup, $"ExpSlot_{i}", cx, 56, cardW, cardH);
                slotRoots[i] = sr;

                // Empty slot visual
                var emptyBox = ui.Panel(sr, new Color32(236, 188, 66, 210), 0, 0, cardW, cardH);
                var emptyInner = ui.Panel(emptyBox.transform, new Color32(248, 208, 94, 220), 0, 0, cardW - 8, cardH - 8);
                var emptyLbl = ui.Label(emptyInner.transform, "—", 0, 0, 80, 40, 28, true);
                emptyLbl.color = new Color32(196, 144, 38, 160);
                slotEmpty[i] = emptyBox.gameObject;

                // Filled pet EXP card
                var fillBox = ui.Panel(sr, new Color32(255, 224, 104, 255), 0, 0, cardW, cardH);
                var fillInner = ui.Panel(fillBox.transform, new Color32(255, 210, 78, 255), 0, 0, cardW - 6, cardH - 6);
                slotFilled[i] = fillBox.gameObject;

                var nm = ui.Label(fillInner.transform, "", 0, 94, cardW - 12, 26, 14, true);
                nm.color = new Color32(92, 42, 8, 255);
                nm.resizeTextForBestFit = true;
                nm.resizeTextMinSize = 10;
                nm.resizeTextMaxSize = 14;
                slotNames[i] = nm;

                // Circular avatar frame
                var avRim = ui.Panel(fillInner.transform, new Color32(184, 110, 24, 255), 0, 44, 68, 68);
                avRim.sprite = circleMaskSprite;
                var avMask = ui.Panel(avRim.transform, Color.white, 0, 0, 62, 62);
                avMask.sprite = circleMaskSprite;
                avMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                var avImg = ui.Panel(avMask.transform, Color.white, 0, 0, 64, 64);
                avImg.preserveAspect = true;
                avImg.raycastTarget = false;
                slotAvatars[i] = avImg;

                var lv = ui.Label(fillInner.transform, "", 0, 4, cardW - 10, 22, 13, true);
                lv.color = new Color32(146, 46, 12, 255);
                slotLevels[i] = lv;

                var lb1 = ui.Label(fillInner.transform, "获得经验", 0, -22, cardW - 10, 18, 12, true);
                lb1.color = new Color32(118, 56, 12, 255);
                var p1 = ui.Panel(fillInner.transform, new Color32(174, 88, 28, 235), 0, -44, cardW - 22, 24);
                var v1 = ui.Label(p1.transform, "", 0, 0, cardW - 26, 22, 13, true);
                v1.color = new Color32(255, 246, 186, 255);
                slotGained[i] = v1;

                var lb2 = ui.Label(fillInner.transform, "下次升级需经验", 0, -70, cardW - 10, 18, 11, true);
                lb2.color = new Color32(118, 56, 12, 255);
                var p2 = ui.Panel(fillInner.transform, new Color32(174, 88, 28, 235), 0, -92, cardW - 22, 24);
                var v2 = ui.Label(p2.transform, "", 0, 0, cardW - 26, 22, 13, true);
                v2.color = new Color32(255, 246, 186, 255);
                slotNext[i] = v2;
            }

            // Bottom yellow reward strip (clean single-player: omits online VIP/double-time clutter)
            var strip = ui.Panel(expGroup, new Color32(255, 218, 86, 255), 0, -108, 704, 68);
            var rewardBox = ui.Panel(strip.transform, new Color32(72, 28, 16, 235), 0, 0, 676, 52);
            expRewardText = ui.Label(rewardBox.transform, "没有获得物品", 0, 0, 650, 44, 15, true);
            expRewardText.color = new Color32(255, 238, 180, 255);

            // Official 「知道了」 button
            expOkImg = ui.Panel(expGroup, Color.white, 0, -178, 164, 52);
            expOkImg.preserveAspect = true;
            var okBtn = expOkImg.gameObject.AddComponent<Button>();
            okBtn.targetGraphic = expOkImg;
            okBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            okBtn.onClick.AddListener(() => Back?.Invoke());
            expOkFallback = ui.Label(expOkImg.transform, "知道了", 0, 0, 150, 42, 18, true);
            expOkFallback.color = Color.white;

            expGroup.gameObject.SetActive(false);
        }

        internal override void ApplySprites(ExternalAssetProvider assets)
        {
            base.ApplySprites(assets);
            var titleSp = assets.LoadUiSprite("battle/settlement/gainexp_title.png");
            if (titleSp != null)
            {
                expTitleImg.sprite = titleSp;
                expTitleImg.enabled = true;
                expTitleFallback.gameObject.SetActive(false);
            }
            else
            {
                expTitleImg.enabled = false;
                expTitleFallback.gameObject.SetActive(true);
            }

            var okSp = assets.LoadUiSprite("battle/settlement/gainexp_btn_ok.png");
            if (okSp != null)
            {
                expOkImg.sprite = okSp;
                expOkImg.color = Color.white;
                expOkFallback.gameObject.SetActive(false);
            }
            else
            {
                expOkImg.color = new Color32(46, 152, 238, 255);
                expOkFallback.gameObject.SetActive(true);
            }
        }

        internal void RenderBanner(bool victory, string caption, bool showMvpCard, Sprite pet, string mvp, string score,
            string totals, string rematchLabel, string backLabel, bool showReplay)
        {
            expGroup.gameObject.SetActive(false);
            bannerGroup.gameObject.SetActive(true);
            activeAnimRoot = bannerGroup;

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

            float btnY = showMvpCard ? -163f : -72f;
            rematch.text = rematchLabel;
            rematch.transform.parent.gameObject.SetActive(rematchLabel.Length > 0);
            ((RectTransform)rematch.transform.parent).anchoredPosition = new Vector2(-85, btnY);
            back.text = backLabel;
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

            for (int i = 0; i < 5; i++)
            {
                bool has = cards != null && i < cards.Count && cards[i] != null;
                slotFilled[i].SetActive(has);
                slotEmpty[i].SetActive(!has);
                if (!has) continue;
                var d = cards[i];
                slotNames[i].text = d.Name ?? "";
                slotAvatars[i].sprite = d.Avatar;
                slotAvatars[i].enabled = d.Avatar != null;
                slotLevels[i].text = d.LevelText ?? "";
                slotLevels[i].color = d.HighlightLevelUp ? new Color32(216, 36, 18, 255) : new Color32(146, 46, 12, 255);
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
                // Crisp one-shot elastic pop-in that settles completely still (no endless wobble).
                float scale = t >= 1f ? 1f : (1f - .22f * Mathf.Pow(1f - t, 3f) + .04f * Mathf.Sin(Mathf.PI * t));
                activeAnimRoot.localScale = Vector3.one * scale;
            }
        }

        static Sprite CreateCircleMask()
        {
            const int sz = 64;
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
    }
}
