using System;
using UnityEngine;

namespace Aoqi.Runtime
{
    // Shared with the offline Asset Hub. Distances use 960x540 stage pixels, +X faces the opponent.
    [Serializable]
    internal sealed class BattleFeedbackLayout
    {
        public int version = 0;
        public int comboX = 96, comboY = 70, titleScale = 54, totalScale = 76, rowGap = 55, comboWidth = 224, holdMs = 1700;
        public int buffX, buffY = 0, buffScale = 100, buffGap = 50;
        public int digitX, digitY, digitScale = 100;
        public int elementX, elementY = 8, elementScale = 100;

        internal static BattleFeedbackLayout Load()
        {
            try
            {
                var asset = Resources.Load<TextAsset>(nameof(BattleFeedbackLayout));
                if (!asset) throw new InvalidOperationException("Missing layout asset");
                var value = new BattleFeedbackLayout();
                JsonUtility.FromJsonOverwrite(asset.text, value);
                if (value.version != 1) throw new ArgumentException("Unsupported layout version");
                value.comboX = Mathf.Clamp(value.comboX, -200, 200);
                value.comboY = Mathf.Clamp(value.comboY, -120, 160);
                value.titleScale = Mathf.Clamp(value.titleScale, 30, 80);
                value.totalScale = Mathf.Clamp(value.totalScale, 40, 110);
                value.rowGap = Mathf.Clamp(value.rowGap, 30, 100);
                value.comboWidth = Mathf.Clamp(value.comboWidth, 140, 320);
                value.holdMs = Mathf.Clamp(value.holdMs, 400, 3500);
                value.buffX = Mathf.Clamp(value.buffX, -150, 150);
                value.buffY = Mathf.Clamp(value.buffY, -120, 120);
                value.buffScale = Mathf.Clamp(value.buffScale, 60, 160);
                value.buffGap = Mathf.Clamp(value.buffGap, 20, 90);
                value.digitX = Mathf.Clamp(value.digitX, -150, 150);
                value.digitY = Mathf.Clamp(value.digitY, -120, 120);
                value.digitScale = Mathf.Clamp(value.digitScale, 60, 160);
                value.elementX = Mathf.Clamp(value.elementX, -150, 150);
                value.elementY = Mathf.Clamp(value.elementY, -120, 120);
                value.elementScale = Mathf.Clamp(value.elementScale, 60, 160);
                return value;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Battle feedback layout: {ex.Message}. Using defaults.");
                return new BattleFeedbackLayout();
            }
        }
    }
}
