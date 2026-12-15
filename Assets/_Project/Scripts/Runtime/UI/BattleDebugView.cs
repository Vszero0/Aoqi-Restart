using System;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class BattleDebugView : PassiveView
    {
        readonly GameObject drawer;
        readonly Text toggleLabel, telemetry, bgm, sfx, error;
        readonly InputField seed;
        readonly Image banner;
        internal event Action<string> ApplySeed;
        internal event Action Toggle, Step, Replay, Music, Effects, Skip, Back;

        internal BattleDebugView(Transform parent, SandboxWidgets ui) : base(parent, ui, "Developer Drawer")
        {
            var tab = ui.Panel(root, new Color(.05f, .07f, .12f, .68f), 8, -8, 60, 22);
            SandboxWidgets.Anchor(tab.rectTransform, 0, 1);
            tab.rectTransform.pivot = Vector2.up;
            ui.Clickable(tab, () => Toggle?.Invoke());
            toggleLabel = ui.Label(tab.transform, "调试 ▾", 0, 1, 58, 22, 11, true);
            toggleLabel.color = SandboxWidgets.Gold;

            var panel = ui.Panel(root, new Color(.035f, .045f, .075f, .94f), 8, -34, 300, 240);
            panel.raycastTarget = true;
            drawer = panel.gameObject;
            var box = panel.rectTransform;
            SandboxWidgets.Anchor(box, 0, 1);
            box.pivot = Vector2.up;
            var body = ui.Box(box, "Diagnostics", 0, 0, 300, 240);
            telemetry = ui.Label(body, "", 0, 84, 276, 62, 12);
            telemetry.alignment = TextAnchor.MiddleLeft;
            telemetry.verticalOverflow = VerticalWrapMode.Truncate;
            var input = ui.Panel(body, new Color(.15f,.18f,.23f), -71, 34, 134, 28);
            input.raycastTarget = true;
            seed = input.gameObject.AddComponent<InputField>();
            seed.targetGraphic = input;
            seed.textComponent = ui.Label(input.transform, "", 0, 0, 128, 26, 13);
            seed.characterLimit = 10;
            seed.onValidateInput = (text, position, c) => c >= '0' && c <= '9' ? c : '\0';
            seed.text = "2013";
            ui.Button(body, "应用种子重开", 71, 34, 134, 28, () => ApplySeed?.Invoke(seed.text));
            ui.Button(body, "单步 (Step)", -71, -2, 134, 28, () => Step?.Invoke());
            ui.Button(body, "同种子重播 (Replay)", 71, -2, 134, 28, () => Replay?.Invoke());
            bgm = ui.Button(body, "", -71, -38, 134, 28, () => Music?.Invoke());
            sfx = ui.Button(body, "", 71, -38, 134, 28, () => Effects?.Invoke());
            ui.Button(body, "跳过至结算", -71, -74, 134, 28, () => Skip?.Invoke());
            ui.Button(body, "返回布阵", 71, -74, 134, 28, () => Back?.Invoke());
            ui.Label(body, "点击「调试」或按 ~ / F9 收起", 0, -104, 276, 20, 11).color = SandboxWidgets.Gold;
            banner = ui.Panel(body, new Color(.6f,.04f,.05f,.96f), 0, -154, 300, 60);
            error = ui.Label(banner.transform, "", 0, 0, 284, 54, 12);
            error.verticalOverflow = VerticalWrapMode.Truncate;
            banner.gameObject.SetActive(false);
            SetExpanded(false);
        }

        internal void SetExpanded(bool expanded)
        {
            drawer.SetActive(expanded);
            toggleLabel.text = expanded ? "调试 ▴" : "调试 ▾";
        }

        internal void SetSeed(uint value) => seed.text = value.ToString();

        internal void Render(string info, bool music, bool effects)
        {
            telemetry.text = info;
            bgm.text = music ? "BGM 开" : "BGM 关";
            sfx.text = effects ? "音效 开" : "音效 关";
        }

        internal void SetError(string message)
        {
            error.text = message;
            banner.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }
    }
}
