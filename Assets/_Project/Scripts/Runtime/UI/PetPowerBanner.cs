using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    internal sealed class PetPowerBanner
    {
        public const float Width = 282f;
        readonly Sprite[] powerDigits = new Sprite[10];
        readonly Image[] powerSlots = new Image[10];
        readonly Image powerBanner;

        public PetPowerBanner(Transform parent, PetAssetCache cache)
        {
            for (int i = 0; i < powerDigits.Length; i++)
                powerDigits[i] = cache.GetIcon($"ui/geniusreform/power_digit_{i}.png");
            powerBanner = PowerImage("PowerBanner", parent, 0, Width, 72);
            powerBanner.sprite = cache.GetIcon("ui/geniusreform/power_banner.png");
            powerBanner.gameObject.SetActive(false);
        }

        public void SetLeft(float x) => powerBanner.rectTransform.anchoredPosition = new Vector2(x, 0);

        static Image PowerImage(string name, Transform parent, float left, float width, float height, bool centerX = false)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
            rect.pivot = new Vector2(centerX ? .5f : 0f, .5f);
            rect.anchoredPosition = new Vector2(left, 0);
            rect.sizeDelta = new Vector2(width, height);
            image.raycastTarget = false;
            image.preserveAspect = true;
            return image;
        }

        public bool Show(int power)
        {
            string digits = power.ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
            bool ready = powerBanner.sprite != null && powerDigits.All(sprite => sprite != null);
            powerBanner.gameObject.SetActive(ready);
            if (ready)
            {
                // Center-pivot each digit slot so narrow glyphs like '1' stay evenly spaced.
                float step = 144f / digits.Length;
                for (int i = 0; i < powerSlots.Length; i++)
                {
                    if (i >= digits.Length)
                    {
                        if (powerSlots[i] != null) powerSlots[i].enabled = false;
                        continue;
                    }
                    var slot = powerSlots[i] ??= PowerImage($"Digit{i}", powerBanner.transform, 0, 36, 46, centerX: true);
                    slot.rectTransform.anchoredPosition = new Vector2(134f + i * step, 0f);
                    slot.rectTransform.sizeDelta = new Vector2(step * 1.24f, 46f);
                    slot.sprite = powerDigits[digits[i] - '0'];
                    slot.enabled = true;
                }
            }
            return ready;
        }
    }
}
