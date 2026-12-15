using System;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class BattleResultView : PassiveView
    {
        readonly CanvasGroup fade;
        readonly RectTransform content;
        readonly Image win, lose, winRibbon, loseRibbon, circle, portrait;
        readonly Text subtitle, name, contribution, stats, fallback;
        float age;
        internal event Action Rematch, Back, Replay;

        internal BattleResultView(Transform parent, SandboxWidgets ui) : base(parent, ui, "Settlement")
        {
            fade = root.gameObject.AddComponent<CanvasGroup>();
            var backdrop = ui.Panel(root, new Color(0, 0, 0, .64f), 0, 0, 0, 0);
            SandboxWidgets.Stretch(backdrop.rectTransform);
            backdrop.raycastTarget = true;
            content = ui.Box(root, "Result", 0, 0, 780, 520);
            winRibbon = Art(content, "win_ribbon", 0, 71, 780, 148);
            loseRibbon = Art(content, "lose_ribbon", 0, 84, 780, 154);
            circle = Art(content, "win_magic_circle", 0, 138, 286, 140);
            win = Art(content, "win_emblem", 0, 121, 324, 272);
            lose = Art(content, "lose_emblem", 0, 127, 336, 190);
            win.preserveAspect = lose.preserveAspect = circle.preserveAspect = true;
            fallback = ui.Label(content, "", 0, 103, 320, 60, 32, true);
            subtitle = ui.Label(content, "", 0, 15, 340, 25, 16, true);
            subtitle.color = fallback.color = SandboxWidgets.Gold;

            var card = Art(content, "panel_card_bg", 0, -72, 460, 106).transform;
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

            Pill(content, "再来一局", true, -85, -163, 154, 46, 17, () => Rematch?.Invoke());
            Pill(content, "返回布阵", false, 85, -163, 154, 46, 17, () => Back?.Invoke());
            var replay = ui.Button(content, "回放本局", 0, -208, 104, 30, () => Replay?.Invoke(), 13, true);
            replay.transform.parent.GetComponent<Image>().color = Color.clear;
            replay.color = SandboxWidgets.Gold;
        }

        internal void Render(bool victory, string draw, Sprite pet, string mvp, string score, string totals)
        {
            win.enabled = victory && win.sprite;
            lose.enabled = !victory && lose.sprite;
            winRibbon.enabled = victory && winRibbon.sprite;
            loseRibbon.enabled = !victory && loseRibbon.sprite;
            circle.enabled = victory && circle.sprite;
            fallback.text = win.enabled || lose.enabled ? "" : victory ? "战斗胜利" : "战斗失败";
            subtitle.text = draw;
            portrait.sprite = pet;
            name.text = mvp;
            contribution.text = score;
            stats.text = totals;
            age = 0;
            Tick(0);
        }

        internal void Tick(float delta)
        {
            age += delta;
            float t = Mathf.Clamp01(age / .28f);
            fade.alpha = Mathf.SmoothStep(0, 1, t);
            content.localScale = Vector3.one * (1 - .22f * Mathf.Pow(1 - t, 3) + .035f * Mathf.Sin(Mathf.PI * t));
            if (circle.enabled) circle.rectTransform.localScale = Vector3.one * (1f + .035f * Mathf.Sin(age * 2.6f));
        }
    }
}
