using System;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class BattleHudView : PassiveView
    {
        readonly Text round, teamA, teamB, first, report;
        readonly Image log, collapsedBar;
        readonly CanvasGroup toast;
        readonly Text heroTitle, heroEffect;
        readonly System.Collections.Generic.Queue<(string title, string effect)> banners = new(2);
        float toastTime;
        readonly (Image image, Text fallback) pause, speed, skip, audio, back;
        ExternalAssetProvider sprites;
        internal event Action Pause, Speed, Skip, Audio, Back, Fold;

        internal BattleHudView(Transform parent, SandboxWidgets ui) : base(parent, ui, "Battle HUD")
        {
            var bar = Art(root, "top_round_bar", 0, 2, 480, 44).rectTransform;
            SandboxWidgets.Anchor(bar, .5f, 1);
            bar.pivot = new Vector2(.5f, 1);
            var plaque = Art(bar, "top_plaque", 0, 4, 136, 34);
            round = ui.Label(plaque.transform, "", 0, 2, 130, 32, 16, true);
            round.color = SandboxWidgets.Gold;
            teamA = ui.Label(bar, "", -144, 5, 146, 28, 14, true);
            teamA.color = new Color(.4f, .94f, 1);
            teamB = ui.Label(bar, "", 144, 5, 146, 28, 14, true);
            teamB.color = new Color(1, .68f, .38f);
            first = ui.Label(bar, "", 0, -27, 110, 18, 11, true);

            var heroStrip = Art(root, "panel_card_bg", 0, -80, 370, 46).rectTransform;
            SandboxWidgets.Anchor(heroStrip, .5f, 1);
            toast = heroStrip.gameObject.AddComponent<CanvasGroup>();
            toast.blocksRaycasts = toast.interactable = false;
            Art(heroStrip, "icon_hero", -159, 0, 32, 32).preserveAspect = true;
            Art(heroStrip, "callout_hero", -116, 0, 48, 26).preserveAspect = true;
            heroTitle = ui.Label(heroStrip, "", 44, 9, 266, 19, 14, true);
            heroTitle.color = SandboxWidgets.Gold;
            heroEffect = ui.Label(heroStrip, "", 44, -9, 266, 17, 11);
            heroEffect.resizeTextForBestFit = true;
            heroEffect.resizeTextMinSize = 9;
            heroEffect.resizeTextMaxSize = 11;
            ClearHeroes();

            var drawer = ui.Box(root, "Battle Log", 0, 2, 360, 82);
            SandboxWidgets.Anchor(drawer, .5f, 0);
            drawer.pivot = new Vector2(.5f, 0);
            log = Art(drawer, "flash_log_box", 0, 0, 0, 0);
            SandboxWidgets.Stretch(log.rectTransform);
            report = ui.Label(log.transform, "", -8, 0, 322, 70, 11);
            report.alignment = TextAnchor.LowerLeft;
            report.verticalOverflow = VerticalWrapMode.Truncate;
            var foldIn = ui.Panel(log.transform, new Color(0, 0, 0, 0), -15, -11, 24, 18);
            SandboxWidgets.Anchor(foldIn.rectTransform, 1, 1);
            ui.Clickable(foldIn, () => Fold?.Invoke());
            var foldGlyph = ui.Label(foldIn.transform, "▾", 0, 1, 24, 18, 13, true);
            foldGlyph.color = SandboxWidgets.Gold;

            collapsedBar = Art(root, "top_plaque", 0, 0, 82, 20);
            SandboxWidgets.Anchor(collapsedBar.rectTransform, .5f, 0);
            collapsedBar.rectTransform.pivot = new Vector2(.5f, 0);
            ui.Clickable(collapsedBar, () => Fold?.Invoke());
            var expandGlyph = ui.Label(collapsedBar.transform, "战报 ▴", 0, 1, 80, 20, 11, true);
            expandGlyph.color = SandboxWidgets.Gold;
            collapsedBar.gameObject.SetActive(false);

            var strip = ui.Box(root, "Controls", -124, 30, 222, 38);
            SandboxWidgets.Anchor(strip, 1, 0);
            (Image, Text) Icon(int slot, Action action)
            {
                var image = ui.Panel(strip, SandboxWidgets.Ink, slot * 46, 0, 38, 38);
                ui.Clickable(image, action);
                return (image, ui.Label(image.transform, "", 0, 0, 38, 38, 12, true));
            }
            pause = Icon(-2, () => Pause?.Invoke());
            speed = Icon(-1, () => Speed?.Invoke());
            skip = Icon(0, () => Skip?.Invoke());
            audio = Icon(1, () => Audio?.Invoke());
            back = Icon(2, () => Back?.Invoke());
        }

        internal void ClearHeroes()
        {
            banners.Clear();
            toast.gameObject.SetActive(false);
            toastTime = 0;
        }

        internal void EnqueueHero(string title, string effect)
        {
            if (banners.Count < 2) banners.Enqueue((title, effect));
        }

        internal void Tick(float delta)
        {
            if (banners.Count == 0) return;
            if (!toast.gameObject.activeSelf)
            {
                var banner = banners.Peek();
                heroTitle.text = banner.title;
                heroEffect.text = banner.effect;
                toast.gameObject.SetActive(true);
            }
            toastTime += delta;
            toast.alpha = Mathf.SmoothStep(0, 1, Mathf.Min(toastTime / .2f, (3.3f - toastTime) / .3f));
            if (toastTime < 3.3f) return;
            banners.Dequeue();
            toast.gameObject.SetActive(false);
            toastTime = 0;
        }

        internal override void ApplySprites(ExternalAssetProvider assets)
        {
            base.ApplySprites(assets);
            sprites = assets;
            Bind(skip, "btn_skip", "跳过");
            Bind(back, "btn_back", "返回");
        }

        void Bind((Image image, Text fallback) icon, string key, string text)
        {
            icon.image.sprite = sprites?.Hud(key);
            icon.image.color = icon.image.sprite ? Color.white : SandboxWidgets.Ink;
            icon.fallback.enabled = !icon.image.sprite;
            icon.fallback.text = text;
        }

        internal void Header(string a, string b, string initiative)
        {
            teamA.text = a;
            teamB.text = b;
            first.text = initiative;
        }

        internal void SetRound(int value) => round.text = $"第 {value} 回合";

        internal void Controls(bool paused, int rate, bool audible)
        {
            Bind(pause, paused ? "btn_play" : "btn_pause", paused ? "继续" : "暂停");
            Bind(speed, rate == 1 ? "btn_speed_1x" : rate == 2 ? "btn_speed_2x" : "btn_speed_4x", rate + "x");
            Bind(audio, audible ? "btn_audio_on" : "btn_audio_off", audible ? "有声" : "静音");
        }

        internal void SetLog(bool expanded, string text)
        {
            log.gameObject.SetActive(expanded);
            collapsedBar.gameObject.SetActive(!expanded);
            report.text = text;
        }
    }
}
