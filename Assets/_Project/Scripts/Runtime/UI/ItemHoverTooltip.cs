using System.Linq;
using Aoqi.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    internal sealed class ItemHoverTooltip
    {
        readonly RectTransform parent;
        readonly RectTransform tooltipRt;
        readonly TextMeshProUGUI tooltipNameLbl;
        readonly TextMeshProUGUI tooltipOwnedLbl;
        readonly TextMeshProUGUI tooltipDescLbl;

        internal ItemHoverTooltip(RectTransform parent, PetAssetCache cache)
        {
            this.parent = parent;
            var tooltipBgSprite = cache?.LoadExternalSprite("ui/reward_modal/tooltip_bg.png");
            var go = new GameObject("ItemTooltip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            tooltipRt = (RectTransform)go.transform;
            tooltipRt.anchorMin = tooltipRt.anchorMax = new Vector2(0.5f, 0.5f);
            tooltipRt.pivot = new Vector2(0f, 1f);
            tooltipRt.sizeDelta = new Vector2(316f, 150f);

            var bg = go.GetComponent<Image>();
            if (tooltipBgSprite != null)
            {
                bg.sprite = tooltipBgSprite;
                bg.color = Color.white;
            }
            else
            {
                bg.color = new Color32(34, 72, 108, 240);
            }
            bg.raycastTarget = false;

            tooltipNameLbl = CreateTooltipLabel(tooltipRt, "Name", 16f, 108f, 284f, 34f, 24f, Color.white);
            tooltipOwnedLbl = CreateTooltipLabel(tooltipRt, "Owned", 16f, 70f, 284f, 30f, 21f, new Color32(255, 234, 84, 255));
            tooltipDescLbl = CreateTooltipLabel(tooltipRt, "Desc", 16f, 10f, 284f, 56f, 19f, new Color32(242, 224, 152, 255));
            tooltipDescLbl.enableWordWrapping = true;
            tooltipDescLbl.alignment = TextAlignmentOptions.TopLeft;

            go.SetActive(false);
        }

        internal static TextMeshProUGUI CreateTooltipLabel(RectTransform parent, string name, float x, float y, float w, float h, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            var lbl = go.GetComponent<TextMeshProUGUI>();
            lbl.fontSize = size;
            lbl.color = color;
            lbl.alignment = TextAlignmentOptions.MidlineLeft;
            lbl.enableWordWrapping = false;
            lbl.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.03f, 0.08f, 0.16f, 0.92f), outlineWidth: 0.12f, withShadow: false);
            return lbl;
        }

        internal void ShowStar(RectTransform anchor, PlayerSaveProfile save, StarGodDefinition def,
            StarGodInstance star = null, string progress = null)
        {
            int owned = save.OwnedStarGods.Count(x => x.ConfigId == def.Id &&
                !x.AwaitingPickup && !x.CultivationQuarantined);
            int level = star?.Level ?? 6;
            string details = def.Quality == StarQuality.Essence
                ? $"{def.Describe(1)}\n可被星神吞噬以提升等级"
                : $"{(star == null ? "满级" : $"Lv.{level}")}  {def.Describe(level)}\n战力 +{def.Power[level - 1]}";
            if (!string.IsNullOrEmpty(progress)) details += $"   {progress}";
            Show(anchor, def.Name, $"已拥有：{owned}", details);
        }

        internal void Show(RectTransform anchor, string name, string owned, string details, float width = 316f)
        {
            float innerW = Mathf.Max(180f, width - 32f);
            tooltipNameLbl.text = name;
            tooltipOwnedLbl.text = owned;
            tooltipDescLbl.text = details;
            float h = Mathf.Max(56, tooltipDescLbl.GetPreferredValues(details, innerW, Mathf.Infinity).y + 4);
            tooltipDescLbl.rectTransform.sizeDelta = new Vector2(innerW, h);
            tooltipOwnedLbl.rectTransform.sizeDelta = new Vector2(innerW, 30f);
            tooltipNameLbl.rectTransform.sizeDelta = new Vector2(innerW, 34f);
            tooltipOwnedLbl.rectTransform.anchoredPosition = new Vector2(16, h + 14);
            tooltipNameLbl.rectTransform.anchoredPosition = new Vector2(16, h + 52);
            tooltipRt.sizeDelta = new Vector2(innerW + 32f, h + 94);

            var center = parent.InverseTransformPoint(anchor.TransformPoint(anchor.rect.center));
            var bounds = parent.rect;
            var size = tooltipRt.rect.size;
            float offset = anchor.rect.width * .5f + 8;
            float x = center.x + offset;
            if (x + size.x > bounds.xMax - 16) x = center.x - offset - size.x;
            tooltipRt.localPosition = new Vector3(
                Mathf.Clamp(x, bounds.xMin + 16, bounds.xMax - size.x - 16),
                Mathf.Clamp(center.y + size.y / 2, bounds.yMin + size.y + 16, bounds.yMax - 16), 0);
            tooltipRt.SetAsLastSibling();
            tooltipRt.gameObject.SetActive(true);
        }

        internal void Hide() => tooltipRt.gameObject.SetActive(false);
    }
}
