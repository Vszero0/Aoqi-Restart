using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class UnitTooltipView : PassiveView
    {
        const float Width = 284;
        const float BarRowHeight = 18;
        const float BarTrackWidth = 222;
        const float BarFillWidth = 218;
        const float BarFillHeight = 14;

        sealed class GaugeBar
        {
            internal readonly RectTransform Row;
            readonly Image track, mask, fill;
            readonly Text value;
            readonly Color fallbackColor;

            internal GaugeBar(Transform parent, SandboxWidgets ui, string caption, Color fallbackColor)
            {
                this.fallbackColor = fallbackColor;
                Row = ui.Box(parent, "Bar_" + caption, 14, 0, Width - 28, BarRowHeight);
                SandboxWidgets.Anchor(Row, 0, 1);
                Row.pivot = new Vector2(0, 1);

                var lbl = ui.Label(Row, caption, 0, 0, 32, BarRowHeight, 11, true);
                SandboxWidgets.Anchor(lbl.rectTransform, 0, 0.5f);
                lbl.rectTransform.pivot = new Vector2(0, 0.5f);
                lbl.alignment = TextAnchor.MiddleLeft;
                lbl.color = new Color(0.95f, 0.97f, 1f, 1f);

                track = ui.Panel(Row, new Color(0.14f, 0.08f, 0.05f, 0.92f), 34, 0, BarTrackWidth, BarRowHeight);
                SandboxWidgets.Anchor(track.rectTransform, 0, 0.5f);
                track.rectTransform.pivot = new Vector2(0, 0.5f);

                mask = ui.Panel(track.transform, Color.white, 2, 0, BarFillWidth, BarFillHeight);
                SandboxWidgets.Anchor(mask.rectTransform, 0, 0.5f);
                mask.rectTransform.pivot = new Vector2(0, 0.5f);
                var maskComp = mask.gameObject.AddComponent<Mask>();
                maskComp.showMaskGraphic = false;

                fill = ui.Panel(mask.transform, fallbackColor, 0, 0, BarFillWidth, BarFillHeight);
                SandboxWidgets.Anchor(fill.rectTransform, 0, 0.5f);
                fill.rectTransform.pivot = new Vector2(0, 0.5f);

                value = ui.Label(track.transform, "", 0, 1, BarTrackWidth, BarRowHeight, 11, true);
                value.color = Color.white;
                var outline = value.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0.06f, 0.03f, 0.01f, 0.92f);
                outline.effectDistance = new Vector2(0.8f, -0.8f);
            }

            internal void ApplySprites(Sprite trackSprite, Sprite maskSprite, Sprite fillSprite)
            {
                if (trackSprite != null) { track.sprite = trackSprite; track.color = Color.white; }
                if (maskSprite != null) { mask.sprite = maskSprite; mask.color = Color.white; }
                if (fillSprite != null) { fill.sprite = fillSprite; fill.color = Color.white; }
                else fill.color = fallbackColor;
            }

            internal void SetVisible(bool visible) => Row.gameObject.SetActive(visible);

            internal void Set(float ratio, string text, float y)
            {
                Row.anchoredPosition = new Vector2(14, -y);
                float clamped = Mathf.Clamp01(ratio);
                fill.enabled = clamped > 0.0001f;
                // Slide the official glossy rounded capsule inside the rounded mask so both ends stay curved.
                fill.rectTransform.anchoredPosition = new Vector2(-BarFillWidth * (1f - clamped), 0f);
                value.text = text;
            }
        }

        readonly RectTransform card;
        readonly Image portrait, element, role, crest;
        readonly GaugeBar shieldBar, hpBar, qiBar;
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
            shieldBar = new GaugeBar(card, ui, "护盾", new Color(0.32f, 0.84f, 1f, 1f));
            hpBar = new GaugeBar(card, ui, "生命", new Color(0.95f, 0.30f, 0.14f, 1f));
            qiBar = new GaugeBar(card, ui, "气势", new Color(1f, 0.80f, 0.08f, 1f));
            shieldBar.SetVisible(false);
            vitals = Row(14, 62, 12, true);
            stats = Row(14, 82, 12);
            statuses = Row(14, 0, 11);
            skills = Row(14, 0, 11);
            hero = Row(32, 0, 11);
            crest = Art(card, "icon_hero", 22, 0, 16, 16);
            SandboxWidgets.Anchor(crest.rectTransform, 0, 1);
            crest.preserveAspect = true;
        }

        internal override void ApplySprites(ExternalAssetProvider assets)
        {
            base.ApplySprites(assets);
            var track = assets.LoadUiSprite("battle/tooltip_bars/bar_track.png");
            var mask = assets.LoadUiSprite("battle/tooltip_bars/bar_mask.png");
            shieldBar.ApplySprites(track, mask, assets.LoadUiSprite("battle/tooltip_bars/bar_shield.png"));
            hpBar.ApplySprites(track, mask, assets.LoadUiSprite("battle/tooltip_bars/bar_hp.png"));
            qiBar.ApplySprites(track, mask, assets.LoadUiSprite("battle/tooltip_bars/bar_qi.png"));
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

        internal void UpdateVitals(int hp, int maxHp, int qi, int shield, string health, string effects)
        {
            vitals.text = health;
            statuses.text = effects;
            float y = 62;
            bool hasShield = shield > 0;
            shieldBar.SetVisible(hasShield);
            if (hasShield)
            {
                shieldBar.Set(maxHp > 0 ? (float)shield / maxHp : 1f, shield.ToString(), y);
                y += BarRowHeight + 3;
            }
            hpBar.Set(maxHp > 0 ? (float)hp / maxHp : 0f, $"{hp}/{maxHp}", y);
            y += BarRowHeight + 3;
            qiBar.Set(qi / 100f, $"{qi}/100", y);
            y += BarRowHeight + 6;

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
