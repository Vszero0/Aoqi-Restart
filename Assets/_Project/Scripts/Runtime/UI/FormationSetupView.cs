using System;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class FormationSetupView : PassiveView
    {
        readonly Text preset, teamA, teamB, speed, helper, v1Score;
        internal event Action SwitchPreset, RotateA, RotateB, StartBattle;

        internal FormationSetupView(Transform parent, SandboxWidgets ui) : base(parent, ui, "Formation Setup")
        {
            var bar = Art(root, "panel_card_bg", 0, -40, 594, 80).rectTransform;
            SandboxWidgets.Anchor(bar, .5f, 1);
            preset = Pill(bar, "", true, 0, 19, 244, 30, 12, () => SwitchPreset?.Invoke());
            teamA = Pill(bar, "", false, -206, 19, 148, 30, 12, () => RotateA?.Invoke());
            teamB = Pill(bar, "", false, 206, 19, 148, 30, 12, () => RotateB?.Invoke());
            speed = ui.Label(bar, "", 0, -5, 520, 18, 12, true);
            speed.color = SandboxWidgets.Gold;
            v1Score = ui.Label(bar, "", 0, -23, 560, 16, 11, true);
            v1Score.color = new Color(0.62f, 0.86f, 1f, 1f);
            var footer = ui.Box(root, "Launch", 0, 49, 440, 48);
            SandboxWidgets.Anchor(footer, .5f, 0);
            Pill(footer, "开始战斗", true, 0, 0, 176, 46, 19, () => StartBattle?.Invoke());
            helper = ui.Label(footer, "", 0, -33, 460, 20, 12, true);
        }

        internal void Render(string name, string a, string b, string totals, bool debug, string v1Line = null)
        {
            preset.text = name;
            teamA.text = a;
            teamB.text = b;
            speed.text = totals;
            v1Score.text = v1Line ?? "";
            v1Score.gameObject.SetActive(!string.IsNullOrEmpty(v1Line));
            helper.text = "点击阵位切换精灵" + (debug ? " · 左上角「调试」可展开调试器" : "");
        }
    }
}
