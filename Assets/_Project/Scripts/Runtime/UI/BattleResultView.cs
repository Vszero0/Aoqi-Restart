using System;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class BattleResultView : PassiveView
    {
        readonly CanvasGroup fade;
        readonly RectTransform content, card, growth;
        readonly Image win, lose, winRibbon, loseRibbon, circle, portrait;
        readonly Text subtitle, name, contribution, stats, fallback, progression, rematch, back;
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

            card = Art(content, "panel_card_bg", 0, -68, 460, 112).rectTransform;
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

            growth = Art(content, "panel_card_bg", 238, -68, 396, 112).rectTransform;
            progression = ui.Label(growth, "", 0, 0, 364, 92, 13, true);
            progression.color = SandboxWidgets.Gold;
            progression.alignment = TextAnchor.MiddleLeft;
            progression.lineSpacing = 1.3f;
            progression.resizeTextForBestFit = true;
            progression.resizeTextMinSize = 10;
            progression.resizeTextMaxSize = 13;
            progression.verticalOverflow = VerticalWrapMode.Truncate;

            rematch = Pill(content, "", true, -85, -163, 154, 46, 17, () => Rematch?.Invoke());
            back = Pill(content, "", false, 85, -163, 154, 46, 17, () => Back?.Invoke());
            var replay = ui.Button(content, "回放本局", 0, -208, 104, 30, () => Replay?.Invoke(), 13, true);
            replay.transform.parent.GetComponent<Image>().color = Color.clear;
            replay.color = SandboxWidgets.Gold;
        }

        internal void Render(bool victory, string caption, Sprite pet, string mvp, string score, string totals,
            string progress, string rematchLabel, string backLabel)
        {
            win.enabled = victory && win.sprite;
            lose.enabled = !victory && lose.sprite;
            winRibbon.enabled = victory && winRibbon.sprite;
            loseRibbon.enabled = !victory && loseRibbon.sprite;
            circle.enabled = victory && circle.sprite;
            fallback.text = win.enabled || lose.enabled ? "" : victory ? "战斗胜利" : "战斗失败";
            subtitle.text = caption;
            portrait.sprite = pet;
            name.text = mvp;
            contribution.text = score;
            stats.text = totals;
            growth.gameObject.SetActive(progress.Length > 0);
            card.anchoredPosition = new Vector2(progress.Length > 0 ? -206 : 0, -68);
            progression.text = progress;
            rematch.text = rematchLabel;
            rematch.transform.parent.gameObject.SetActive(rematchLabel.Length > 0);
            back.text = backLabel;
            ((RectTransform)back.transform.parent).anchoredPosition = new Vector2(rematchLabel.Length > 0 ? 85 : 0, -163);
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
