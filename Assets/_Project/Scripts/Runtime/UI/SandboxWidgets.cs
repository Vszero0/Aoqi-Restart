using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class SandboxWidgets
    {
        internal Font Font { get; }
        internal static readonly Color Ink = new(.025f, .07f, .16f, .91f);
        internal static readonly Color Gold = new(1, .83f, .35f);
        internal Action<Action> Dispatch { get; set; } = action => action();
        internal SandboxWidgets(Font font) => Font = font;

        internal RectTransform Box(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        internal static void Anchor(RectTransform rect, float x, float y) =>
            rect.anchorMin = rect.anchorMax = new Vector2(x, y);

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
        }

        internal Image Panel(Transform parent, Color color, float x, float y, float width, float height)
        {
            var image = Box(parent, "Panel", x, y, width, height).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            return image;
        }

        internal Text Label(Transform parent, string value, float x, float y, float width, float height, int size, bool bold = false)
        {
            var text = Box(parent, "Label", x, y, width, height).gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.text = value;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            if (bold)
            {
                text.fontStyle = FontStyle.Bold;
                var shadow = text.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(.12f, .04f, 0, .9f);
                shadow.effectDistance = new Vector2(1, -1);
            }
            return text;
        }

        internal void Clickable(Image image, Action click)
        {
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => Dispatch(click));
        }

        internal Text Button(Transform parent, string title, float x, float y, float width, float height,
            Action click, int size = 12, bool bold = false)
        {
            var image = Panel(parent, Ink, x, y, width, height);
            Clickable(image, click);
            // Microsoft YaHei UI carries extra top ascent leading in legacy Unity Text; nudge slightly up for optical centering.
            float lift = Mathf.Round(size * .11f);
            return Label(image.transform, title, 0, lift, width - 6, height, size, bold);
        }
    }

    internal abstract class PassiveView
    {
        readonly List<(Image image, string key)> artwork = new();
        protected readonly RectTransform root;
        protected readonly SandboxWidgets ui;

        protected PassiveView(Transform parent, SandboxWidgets ui, string name)
        {
            this.ui = ui;
            root = ui.Box(parent, name, 0, 0, 0, 0);
            SandboxWidgets.Stretch(root);
            SetVisible(false);
        }

        internal void SetVisible(bool visible) => root.gameObject.SetActive(visible);

        protected Image Art(Transform parent, string key, float x, float y, float w, float h)
        {
            var image = ui.Panel(parent, SandboxWidgets.Ink, x, y, w, h);
            artwork.Add((image, key));
            return image;
        }

        protected Text Pill(Transform parent, string title, bool orange, float x, float y,
            float width, float height, int size, Action click)
        {
            var text = ui.Button(parent, title, x, y, width, height, click, size, true);
            artwork.Add((text.transform.parent.GetComponent<Image>(), orange ? "pill_btn_orange" : "pill_btn_blue"));
            return text;
        }

        internal virtual void ApplySprites(ExternalAssetProvider assets)
        {
            foreach (var (image, key) in artwork)
            {
                image.sprite = assets.Hud(key);
                if (!image.sprite) continue;
                image.color = Color.white;
                if (image.sprite.border != Vector4.zero)
                {
                    image.type = Image.Type.Sliced;
                    image.pixelsPerUnitMultiplier = 2f;
                }
            }
        }
    }
}
