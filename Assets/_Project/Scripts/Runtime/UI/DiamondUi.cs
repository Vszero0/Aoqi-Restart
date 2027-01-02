using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    // Shared Flash plates, icon and type for the task ledger and blind-box album.
    internal sealed class DiamondUi
    {
        readonly Sprite navy, light, diamond, glint;
        readonly TMP_FontAsset font;

        public DiamondUi(PetAssetCache cache, TMP_FontAsset font)
        {
            this.font = font;
            const string path = "ui/proficient/pill_navy.png";
            var border = new Vector4(21, 0, 21, 0);
            navy = cache.LoadExternalSprite(path, border: border);
            light = cache.LoadExternalSprite(path, border: border, maskColor: new Color32(255, 255, 255, 255));
            diamond = cache.LoadExternalSprite("ui/diamond_task/diamond_icon.png");
            glint = cache.LoadExternalSprite("ui/cosmetic_blindbox/classic/glint.png");
        }

        static Image Art(RectTransform rt, Sprite sprite)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        public RectTransform Plate(Transform parent, float x, float y, float w, float h, Color? tint = null)
        {
            var rt = Node(parent, "Pill", x, y, w, h);
            var bg = Art(rt, tint.HasValue ? light : navy);
            bg.color = tint ?? Color.white;
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 38f / h;
            return rt;
        }

        TextMeshProUGUI Number(Transform parent, float x, float w, float h, float size)
        {
            var t = Node(parent, "Amount", x, 0, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font;
            RuntimeChineseFont.ApplyCrispStyle(t, withOutline: false, withShadow: false);
            t.alignment = TextAlignmentOptions.Center;
            t.enableWordWrapping = false;
            t.enableAutoSizing = true;
            t.fontSizeMax = t.fontSize = size;
            t.fontSizeMin = 17;
            t.raycastTarget = false;
            return t;
        }

        public sealed class Price
        {
            readonly Image bg, icon;
            readonly TMP_Text value;
            readonly float width;

            public Price(DiamondUi ui, Transform parent, float center, float y, float w, float h)
            {
                width = w;
                var rt = ui.Plate(parent, center - w / 2, y, w, h, Color.white);
                bg = rt.GetComponent<Image>();
                icon = Art(Node(rt, "Diamond", 0, 0, h, h), ui.diamond);
                value = ui.Number(rt, 0, w, h, h * .63f);
            }

            public void Set(long amount, string freeLabel = null)
            {
                bool free = amount == 0 && freeLabel != null;
                icon.enabled = !free;
                bg.color = free ? new Color32(255, 235, 153, 255) : new Color32(214, 230, 255, 255);
                value.color = free ? new Color32(143, 66, 6, 255) : new Color32(56, 43, 122, 255);
                value.text = free ? freeLabel : amount.ToString("N0");
                float size = free ? 0 : icon.rectTransform.sizeDelta.x;
                float textWidth = Mathf.Min(width - size - 24, value.GetPreferredValues(value.text).x + 6);
                float x = (width - size - textWidth) / 2;
                icon.rectTransform.anchoredPosition = new Vector2(x, 0);
                value.rectTransform.anchoredPosition = new Vector2(x + size, 0);
                value.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, textWidth);
            }
        }

        public Wallet CreateWallet(RectTransform parent, float x, float y)
        {
            var rt = Plate(parent, x, y, 270, 68);
            OfficialUiHoverManager.CenterPivotWithoutMoving(rt);
            var wallet = rt.gameObject.AddComponent<Wallet>();
            wallet.Init(this, rt);
            return wallet;
        }

        public sealed class Wallet : MonoBehaviour
        {
            RectTransform plate;
            Image flying, shine;
            TMP_Text digits;
            Vector2 home, start;
            long from, target, shown;
            const float FlightDuration = .55f;
            const float GainDuration = .85f;
            float elapsed, warning;

            internal void Init(DiamondUi ui, RectTransform rt)
            {
                plate = rt;
                home = rt.anchoredPosition;
                Art(Node(rt, "Diamond", -14, -14, 92, 92), ui.diamond);
                digits = ui.Number(rt, 72, 172, 68, 44);
                digits.enableVertexGradient = true;
                var ice = new Color32(102, 230, 255, 255);
                digits.colorGradient = new VertexGradient(Color.white, Color.white, ice, ice);
                shine = Art(Node(rt, "Shine", 22, -24, 68, 68), ui.glint);
                flying = Art(Node(rt, "Earnings", 0, 0, 74, 74), ui.diamond);
                OfficialUiHoverManager.CenterPivotWithoutMoving(shine.rectTransform);
                OfficialUiHoverManager.CenterPivotWithoutMoving(flying.rectTransform);
                flying.enabled = shine.enabled = false;
            }

            public void Set(long amount, bool instant = false)
            {
                if (target == amount && !instant) return;
                from = shown;
                target = amount;
                elapsed = warning = 0;
                plate.anchoredPosition = home;
                plate.localScale = Vector3.one;
                digits.color = Color.white;
                flying.enabled = shine.enabled = false;
                if (instant)
                {
                    shown = target;
                    digits.text = target.ToString("N0");
                }
                enabled = !instant;
            }

            // Origin and home both use stage coordinates, before task rows are reordered.
            public void FlyFrom(Vector2 origin)
            {
                start = origin - home + plate.sizeDelta * new Vector2(.5f, -.5f);
                flying.rectTransform.anchoredPosition = start;
                flying.enabled = true;
                enabled = true;
            }

            public void Insufficient()
            {
                warning = .36f;
                enabled = true;
            }

            void Update()
            {
                float dt = Time.unscaledDeltaTime;
                elapsed += dt;
                bool gain = target > from;
                if (flying.enabled)
                {
                    float u = Mathf.Clamp01(elapsed / FlightDuration);
                    flying.rectTransform.anchoredPosition = Vector2.Lerp(start, new Vector2(32, -32), u)
                        + Vector2.up * (110 * Mathf.Sin(u * Mathf.PI));
                    flying.enabled = u < 1;
                }
                float t = Mathf.Clamp01(gain ? (elapsed - FlightDuration) / GainDuration : elapsed / .24f);
                long current = t >= 1 ? target : from + (long)Math.Round((target - from) * (double)(t * (2 - t)));
                if (shown != current) digits.text = (shown = current).ToString("N0");
                float pulse = Mathf.Sin(t * Mathf.PI);
                plate.localScale = Vector3.one * (1 + (gain ? .09f : -.075f) * pulse);
                shine.enabled = gain && t > 0 && t < 1;
                if (shine.enabled)
                {
                    shine.rectTransform.localScale = Vector3.one * pulse;
                    shine.rectTransform.localEulerAngles = Vector3.forward * (150 * t);
                }
                warning = Mathf.Max(0, warning - dt);
                plate.anchoredPosition = home + Vector2.right * (warning * 35 * Mathf.Sin(warning * 82));
                digits.color = warning > 0 ? new Color32(255, 98, 119, 255) : Color.white;
                if (t >= 1 && warning <= 0) enabled = false;
            }
        }
    }
}
