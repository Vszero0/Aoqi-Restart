using System;
using Aoqi.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class BattleHudView : PassiveView
    {
        readonly BattleTurnQueueView turnQueue;
        readonly Text report;
        readonly Image log, collapsedBar;
        readonly CanvasGroup toast;
        readonly Text heroTitle, heroEffect;
        readonly System.Collections.Generic.Queue<(string title, string effect)> banners = new(2);
        float toastTime;
        bool logAllowed = true;
        readonly RectTransform pauseGroup;
        readonly (Image image, Text fallback) pause, speed, skip, audio, back;
        ExternalAssetProvider sprites;
        internal event Action Pause, Speed, Skip, Audio, Back, Fold;

        internal BattleHudView(Transform parent, SandboxWidgets ui) : base(parent, ui, "Battle HUD")
        {
            turnQueue = new BattleTurnQueueView(root, ui);

            var heroStrip = Art(root, "panel_card_bg", 0, -112, 370, 46).rectTransform;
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

            var strip = ui.Box(root, "Controls", -32, 30, 38, 38);
            SandboxWidgets.Anchor(strip, 1, 0);
            // Expand away from the play controls so the resume button never moves.
            pauseGroup = ui.Box(strip, "Pause Controls", -88, 0, 38, 38);
            (Image, Text) Icon(Transform parent, string name, float x, Action action)
            {
                var image = ui.Panel(parent, SandboxWidgets.Ink, x, 0, 38, 38);
                image.name = name;
                ui.Clickable(image, action);
                return (image, ui.Label(image.transform, "", 0, 0, 38, 38, 12, true));
            }
            pause = Icon(pauseGroup, "Pause", 0, () => Pause?.Invoke());
            speed = Icon(strip, "Speed", -44, () => Speed?.Invoke());
            skip = Icon(strip, "Skip", 0, () => Skip?.Invoke());
            audio = Icon(pauseGroup, "Sound", -54, () => Audio?.Invoke());
            back = Icon(pauseGroup, "Back", -98, () => Back?.Invoke());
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
            turnQueue.Tick(delta);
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
            turnQueue.ApplySprites(assets);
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

        internal void BindOpening(Opening opening) => turnQueue.BindOpening(opening);
        internal void SetRound(int value, RoundSnapshot? snapshot = null) => turnQueue.SetRound(value, snapshot);
        internal void SetActiveActor(string actorId) => turnQueue.SetActiveActor(actorId);
        internal void OnUnitDied(string unitId) => turnQueue.OnUnitDied(unitId);

        internal void Controls(bool paused, int rate, bool audible, bool showcase)
        {
            pauseGroup.anchoredPosition = new Vector2(showcase ? -44 : -88, 0);
            speed.image.gameObject.SetActive(!showcase);
            audio.image.gameObject.SetActive(paused);
            back.image.gameObject.SetActive(paused);
            Bind(pause, paused ? "btn_play" : "btn_pause", paused ? "继续" : "暂停");
            Bind(speed, rate == 1 ? "btn_speed_1x" : rate == 2 ? "btn_speed_2x" : "btn_speed_4x", rate + "x");
            Bind(audio, audible ? "btn_audio_on" : "btn_audio_off", audible ? "有声" : "静音");
        }

        internal void Dispose() => turnQueue.Dispose();

        internal void SetLogAllowed(bool allowed)
        {
            logAllowed = allowed;
            if (!allowed)
            {
                log.gameObject.SetActive(false);
                collapsedBar.gameObject.SetActive(false);
            }
        }

        internal void SetLog(bool expanded, string text)
        {
            if (!logAllowed)
            {
                log.gameObject.SetActive(false);
                collapsedBar.gameObject.SetActive(false);
                return;
            }
            log.gameObject.SetActive(expanded);
            collapsedBar.gameObject.SetActive(!expanded);
            report.text = text;
        }
    }
}
