using System;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class BattleHudView : PassiveView
    {
        readonly Text round, teamA, teamB, first, report, arrow;
        readonly Image log;
        readonly (Image image, Text fallback) pause, speed, skip, audio, back;
        ExternalAssetProvider sprites;
        internal event Action Pause, Speed, Skip, Audio, Back, Fold;

        internal BattleHudView(Transform parent, SandboxWidgets ui) : base(parent, ui, "Battle HUD")
        {
            var bar = Art(root, "top_round_bar", 0, -24, 480, 44).rectTransform;
            SandboxWidgets.Anchor(bar, .5f, 1);
            var plaque = Art(bar, "top_plaque", 0, 3, 136, 34);
            round = ui.Label(plaque.transform, "", 0, 0, 130, 32, 16, true);
            round.color = SandboxWidgets.Gold;
            teamA = ui.Label(bar, "", -144, 4, 146, 28, 14, true);
            teamA.color = new Color(.4f, .94f, 1);
            teamB = ui.Label(bar, "", 144, 4, 146, 28, 14, true);
            teamB.color = new Color(1, .68f, .38f);
            first = ui.Label(bar, "", 0, -25, 110, 18, 11, true);

            var drawer = ui.Box(root, "Battle Log", 0, 2, 360, 82);
            SandboxWidgets.Anchor(drawer, .5f, 0);
            drawer.pivot = new Vector2(.5f, 0);
            log = Art(drawer, "flash_log_box", 0, 0, 0, 0);
            SandboxWidgets.Stretch(log.rectTransform);
            report = ui.Label(log.transform, "", 0, 0, 338, 72, 11);
            report.alignment = TextAnchor.LowerLeft;
            report.verticalOverflow = VerticalWrapMode.Truncate;
            var tab = Art(drawer, "pill_btn_orange", 0, 9, 44, 18);
            SandboxWidgets.Anchor(tab.rectTransform, .5f, 1);
            ui.Clickable(tab, () => Fold?.Invoke());
            arrow = ui.Label(tab.transform, "", 0, 0, 44, 18, 11, true);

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
            ((RectTransform)log.transform.parent).sizeDelta = new Vector2(360, expanded ? 82 : 0);
            arrow.text = expanded ? "▼" : "▲";
            report.text = text;
        }
    }
}
