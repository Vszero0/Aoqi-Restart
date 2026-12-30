using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class UnitTooltipView : PassiveView
    {
        const float Width = 284;
        readonly RectTransform card;
        readonly Image portrait, element, role, crest;
        readonly Text title, affiliation, vitals, stats, statuses, skills, hero;

        internal UnitTooltipView(Transform parent, SandboxWidgets ui) : base(parent, ui, "Pet details")
        {
            card = Art(root, "tooltip_bg", 0, 0, Width, 224).rectTransform;
            card.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            Image Icon(float x, float y, float size)
            {
                var image = ui.Panel(card, Color.white, x, -y, size, size);
                SandboxWidgets.Anchor(image.rectTransform, 0, 1);
                image.preserveAspect = true;
                return image;
            }
            Text Row(float x, float y, int size, bool bold = false)
            {
                var line = ui.Label(card, "", x, -y, Width - x - 14, 20, size, bold);
                SandboxWidgets.Anchor(line.rectTransform, 0, 1);
                line.rectTransform.pivot = new Vector2(0, 1);
                line.alignment = TextAnchor.UpperLeft;
                line.horizontalOverflow = HorizontalWrapMode.Wrap;
                return line;
            }
            portrait = Icon(36, 34, 44);
            title = Row(66, 12, 14, true);
            title.color = SandboxWidgets.Gold;
            element = Icon(76, 45, 20);
            role = Icon(99, 45, 20);
            affiliation = Row(114, 37, 12);
            vitals = Row(14, 62, 12, true);
            stats = Row(14, 82, 12);
            statuses = Row(14, 0, 11);
            skills = Row(14, 0, 11);
            hero = Row(32, 0, 11);
            crest = Art(card, "icon_hero", 22, 0, 16, 16);
            SandboxWidgets.Anchor(crest.rectTransform, 0, 1);
            crest.preserveAspect = true;
        }

        internal void Describe(Sprite pet, Sprite elem, Sprite job, string name, string tags,
            string panel, string abilities, string heroSkill)
        {
            SetVisible(true);
            portrait.sprite = pet;
            element.sprite = elem;
            role.sprite = job;
            title.text = name;
            affiliation.text = tags;
            stats.text = panel;
            skills.text = abilities;
            hero.text = heroSkill;
            crest.enabled = !string.IsNullOrEmpty(heroSkill);
        }

        internal void UpdateVitals(string health, string effects)
        {
            vitals.text = health;
            statuses.text = effects;
            float y = 62;
            void Place(Text line, float gap)
            {
                if (string.IsNullOrEmpty(line.text)) return;
                var rect = line.rectTransform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -y);
                float height = Mathf.Ceil(line.preferredHeight);
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                y += height + gap;
            }
            Place(vitals, 4);
            Place(stats, 5);
            Place(statuses, 5);
            Place(skills, 3);
            crest.rectTransform.anchoredPosition = new Vector2(22, -y - 7);
            Place(hero, 3);
            card.sizeDelta = new Vector2(Width, Mathf.Max(224, y + 11));
        }

        internal void Position(Vector2 screenPos, bool right)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screenPos, null, out var point)) return;
            Rect bounds = root.rect;
            float scale = Mathf.Clamp01(Mathf.Min((bounds.height - 12) / card.sizeDelta.y, (bounds.width - 12) / Width));
            card.localScale = Vector3.one * scale;
            float half = Width * scale / 2;
            float height = card.sizeDelta.y * scale / 2;
            float x = point.x + (right ? 1 : -1) * (half + 32);
            card.anchoredPosition = new Vector2(
                Mathf.Clamp(x, bounds.xMin + half + 6, bounds.xMax - half - 6),
                Mathf.Clamp(point.y, bounds.yMin + height + 6, bounds.yMax - height - 6));
        }
    }
}
