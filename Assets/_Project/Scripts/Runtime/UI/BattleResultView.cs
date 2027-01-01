using System;
using System.Collections.Generic;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.UI;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Aoqi.Runtime
{
    internal sealed class BattleExpCardData
    {
        public Sprite Avatar;
        public string Name, LevelText, ExpGainedText, NextLevelExpText;
        public bool HighlightLevelUp, AtMaxLevel;
    }

    internal sealed class BattleResultView : PassiveView
    {
        static readonly Color32 Ink = new(100, 35, 19, 255);
        static readonly Color32 Cream = new(255, 244, 172, 255);
        readonly RectTransform stage;
        RectTransform frame, core;
        ExternalAssetProvider assets;
        PetGrowthView evolution;
        Image title;
        ActionClip[] pages;
        int page, lastFrame;
        double pageStart;

        internal event Action Rematch, Back, Replay;

        internal BattleResultView(Transform parent, SandboxWidgets ui) : base(parent, ui, "Settlement")
        {
            var shade = ui.Panel(root, new Color(0, 0, 0, .58f), 0, 0, 0, 0);
            SandboxWidgets.Stretch(shade.rectTransform);
            shade.raycastTarget = true;
            stage = ui.Box(root, "FlashStage_1920x1120", 0, 0, 1920, 1120);
            stage.localScale = Vector3.one * (540f / 1120f);
        }

        internal override void ApplySprites(ExternalAssetProvider provider) => assets = provider;

        // Positions below are centres in 2x Flash stage coordinates, measured from the top left.
        RectTransform Group(string name) => ui.Box(stage, name, 0, 0, 1920, 1120);
        Sprite Art(string key) => assets.Hud("result_" + key);

        Image Picture(Transform parent, string key, float x, float y, float w = 0, float h = 0)
        {
            var sprite = Art(key);
            var image = ui.Panel(parent, Color.white, x - 960, 560 - y,
                w > 0 ? w : sprite ? sprite.rect.width : 0,
                h > 0 ? h : sprite ? sprite.rect.height : 0);
            image.name = key;
            image.sprite = sprite;
            image.enabled = sprite;
            return image;
        }

        TextMeshProUGUI Label(string text, float x, float y, float w, float h, float size, Color color,
            bool outline = false)
        {
            var box = ui.Box(core, "Label", x - 960, 560 - y, w, h);
            var label = box.gameObject.AddComponent<TextMeshProUGUI>();
            RuntimeChineseFont.ApplyCrispStyle(label, withOutline: outline, withShadow: false,
                outlineColor: Ink, outlineWidth: .11f);
            label.raycastTarget = false;
            label.alignment = TextAlignmentOptions.Midline;
            label.enableAutoSizing = true;
            label.fontSizeMin = Mathf.Min(18, size);
            label.fontSizeMax = size;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.color = color;
            label.text = text;
            return label;
        }

        void Begin(string panel, float x, float y)
        {
            pages = null;
            title = null;
            evolution = null;
            for (int i = stage.childCount - 1; i >= 0; i--)
            {
                var child = stage.GetChild(i).gameObject;
                child.SetActive(false);
                Object.Destroy(child);
            }
            frame = Group("01_Frame_Static");
            core = ui.Box(Group("02_Core_Classic"), "ResultPanel", 0, 0, 1920, 1120);
            Group("03_Modern_Optional");
            Picture(frame, panel + "_base", x, y);
        }

        void PlayTitle(string movie, float x, float y)
        {
            pages = assets.LoadResultMovie(movie);
            if (pages.Length == 0)
            {
                Label(movie == "lose" ? "战斗失败" : "战斗胜利", x, y, 660, 100, 76, Cream, true);
                return;
            }
            title = ui.Panel(core, Color.white, x - 960, 560 - y, 0, 0);
            title.name = movie + "_title";
            page = 0;
            lastFrame = -1;
            SetFrame(0);
            // Exclude the synchronous atlas decode from playback, including the next Unity frame's delta.
            pageStart = Time.realtimeSinceStartupAsDouble;
        }

        void SetFrame(int index)
        {
            if (lastFrame == index) return;
            lastFrame = index;
            var sprite = pages[page].FrameAt(index);
            // Each page is tightly packed. The source pivot restores the fixed stage anchor.
            title.rectTransform.pivot = sprite.pivot / sprite.rect.size;
            title.rectTransform.sizeDelta = sprite.rect.size;
            title.sprite = sprite;
        }

        internal void Tick()
        {
            if (pages == null || pages.Length == 0 || !root.gameObject.activeSelf) return;
            double now = Time.realtimeSinceStartupAsDouble;
            while (now - pageStart >= pages[page].Duration)
            {
                if (page == pages.Length - 1)
                {
                    SetFrame(pages[page].Frames.Length - 1);
                    pages = null;
                    return;
                }
                pageStart += pages[page++].Duration;
                lastFrame = -1;
            }
            var clip = pages[page];
            SetFrame(Mathf.Min(clip.Frames.Length - 1, (int)((now - pageStart) * clip.Timing.Fps)));
        }

        void Confirm(string panel, float x, float y)
        {
            var image = Picture(core, panel + "_ok", x, y);
            if (!image.sprite)
            {
                image.sprite = assets.LoadUiSprite("battle/settlement/gainexp_btn_ok.png");
                image.rectTransform.sizeDelta = new Vector2(224, 72);
                image.enabled = true;
                if (!image.sprite)
                {
                    image.color = Color.clear;
                    Label("知道了", x, y, 224, 72, 34, Cream, true);
                }
            }
            ui.Clickable(image, () => Back?.Invoke());
            var button = image.GetComponent<Button>();
            var over = Art(panel + "_over");
            if (!over)
            {
                button.transition = Selectable.Transition.None;
                return;
            }
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { highlightedSprite = over, pressedSprite = Art(panel + "_down") };
        }

        internal void RenderBanner(BattleResultSummary result, bool sandbox)
        {
            bool win = result.Winner == Winner.A;
            string panel = win ? "win" : "lose";
            Begin(panel, win ? 953.5f : 949, win ? 530 : 566);
            if (result.Winner == Winner.Draw)
                Label("回合上限 · 战成平手", 960, 480, 940, 100, 64, Cream, true);
            else
                PlayTitle(panel, 960, 400);

            if (!win && result.Winner != Winner.Draw)
                Label("调整阵型，再接再厉！", 958, 629, 720, 52, 32, Cream);
            if (!sandbox)
            {
                Confirm(panel, win ? 938 : 942, win ? 645 : 736);
                return;
            }

            // The sandbox keeps its replay tools below the original result ribbon.
            int cy = win ? 822 : 894;
            Picture(core, "drop", 960, cy, 920, 192);
            var portrait = ui.Panel(core, Color.white, -350, 560 - cy, 148, 150);
            portrait.sprite = assets.Portrait(result.MvpTemplateId, result.MvpSide);
            portrait.preserveAspect = true;
            portrait.enabled = portrait.sprite;
            Label("MVP  " + result.MvpUnitName, 802, cy - 30, 222, 46, 30, SandboxWidgets.Gold);
            Label($"贡献  {result.MvpDamage}", 802, cy + 24, 222, 44, 26, Color.white);
            Label($"回合数  {result.Rounds}", 1150, cy - 43, 484, 38, 24, Color.white);
            Label($"我方存活 {result.TeamAAlive}/{result.TeamATotal}  ·  敌方存活 {result.TeamBAlive}/{result.TeamBTotal}",
                1150, cy - 1, 484, 38, 23, Color.white);
            Label($"我方总输出 {result.TeamATotalDamage}  ·  敌方总输出 {result.TeamBTotalDamage}",
                1150, cy + 41, 484, 38, 23, Color.white);

            void Option(int x, string key, string text, Action click)
            {
                var image = Picture(core, key, x, cy + 164, 222, 76);
                if (!image.sprite) { image.color = Color.clear; image.enabled = true; }
                ui.Clickable(image, click);
                Label(text, x, cy + 162, 194, 56, 31, Color.white, true);
            }
            Option(710, "gold", "再来一局", Rematch);
            Option(960, "blue", "返回布阵", Back);
            Option(1210, "blue", "回放本局", Replay);
        }

        internal void RenderExpPanel(IReadOnlyList<BattleExpCardData> cards, string rewards)
        {
            Begin("exp", 963.5f, 575.5f);
            PlayTitle("exp", 960, 150);
            // Keep the text readable over the battle scene while an external pack is missing.
            Color text = Art("exp_base") ? Ink : Cream;
            for (int i = 0; i < 6; i++)
                ExpCard(280.7f + i * 273.9f, i < cards.Count ? cards[i] : null, text);

            Label("获得物品", 964, 753, 600, 50, 32, text);
            var items = Label(string.IsNullOrEmpty(rewards) ? "本次未获得物品" : rewards,
                964, 813, 1470, 78, 33, text);
            items.enableWordWrapping = true;
            items.maxVisibleLines = 2;
            Confirm("exp", 986.5f, 924.5f);
        }

        void ExpCard(float x, BattleExpCardData data, Color text)
        {
            // ExpCard.as selects frames 1, 2 and 3 for normal, level/evolution and empty slots.
            if (data == null)
            {
                Picture(core, "empty", x, 463.7f);
                return;
            }
            Picture(core, data.HighlightLevelUp ? "level" : "regular", x, 461.7f);
            Label(data.Name, x, 311, 231, 42, 29, text);
            var socket = Picture(core, "socket", x, 393.6f, 120, 120);
            if (socket.sprite) socket.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var avatar = ui.Panel(socket.transform, Color.white, 0, 0, 120, 120);
            avatar.sprite = data.Avatar;
            avatar.enabled = data.Avatar;
            avatar.preserveAspect = true;
            Label(data.LevelText, x, 439, 224, 40, 26, Cream, true);
            if (data.HighlightLevelUp)
            {
                Label("经验 " + data.ExpGainedText, x, 699, 248, 42, 28, text);
                if (!Art("level")) Label("升级啦！", x, 556, 222, 52, 32, text);
                return;
            }
            Label("获得经验", x, 484, 212, 36, 26, text);
            Label(data.ExpGainedText, x, 523, 146, 39, 28, Cream);
            Label(data.AtMaxLevel ? "当前状态" : "下次升级需经验", x, 565, 222, 36, 26, text);
            Label(data.NextLevelExpText, x, 607, 146, 39, 28, Cream);
        }

        internal void RenderItems(string rewards)
        {
            Begin("item", 878, 562.5f);
            PlayTitle("exp", 1004.9f, 234.6f);
            Picture(core, "drop", 1038, 563, 630, 180);
            Label("获得物品", 1038, 515, 400, 42, 29, SandboxWidgets.Gold);
            var text = Label(rewards, 1038, 590, 580, 94, 32, Color.white);
            text.enableWordWrapping = true;
            text.maxVisibleLines = 3;
            Confirm("item", 1024.5f, 714);
        }

        internal void RenderEvolution(PetExpChange change)
        {
            pages = null;
            frame.gameObject.SetActive(false);
            core.gameObject.SetActive(false);
            if (evolution == null)
            {
                var group = ui.Box(core.parent, "EvolutionPanel", 0, 0, 1920, 1120);
                var layout = JObject.Parse(FiveKingPanel.ReadConfig("classic-popups-1to1-layout.json", "ui/classic_popups"));
                var cache = group.gameObject.AddComponent<PetAssetCache>();
                evolution = group.gameObject.AddComponent<PetGrowthView>();
                evolution.Bind(cache, layout, () => ui.Dispatch(() => Back?.Invoke()), PetGrowthView.Mode.BattleEvolution);
            }
            evolution.Play(change.BeforeUnitId, change.AfterUnitId, change.AfterName, change.LevelAfter,
                change.BeforeStats8, change.AfterStats8);
        }
    }
}
