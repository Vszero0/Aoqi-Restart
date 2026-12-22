using Aoqi.Runtime.Collection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    // The Flash star floats over a tilted disc. Keep the walkway outside the hit area.
    public sealed class StarAltarHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ICanvasRaycastFilter
    {
        RectTransform area, hint;
        CanvasGroup group;
        float enterTime;
        bool hovered;

        internal void Configure(RectTransform target, Sprite plate, TMP_FontAsset font)
        {
            area = target;
            area.anchoredPosition = new Vector2(460, -152);
            area.sizeDelta = new Vector2(530, 540);
            hint = CollectionAssetStore.Node(area, "StarHint", 245, 76, 176, 58);
            group = hint.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            var bg = hint.gameObject.AddComponent<Image>();
            bg.sprite = plate;
            bg.color = plate != null ? new Color(1, 1, 1, .94f) : new Color(.04f, .2f, .4f, .95f);
            bg.raycastTarget = false;
            var title = CollectionAssetStore.Node(hint, "Label", 0, 0, 176, 58).gameObject.AddComponent<TextMeshProUGUI>();
            title.font = font;
            title.text = "星神";
            title.fontSize = 32;
            title.fontStyle = FontStyles.Bold;
            title.alignment = TextAlignmentOptions.Center;
            title.color = new Color32(255, 235, 155, 255);
            title.raycastTarget = false;
            // A small two-tone diamond connects the tip to the stone.
            var gem = CollectionAssetStore.Node(hint, "Crystal", 78, 48, 20, 20);
            gem.pivot = new Vector2(.5f,.5f);
            gem.anchoredPosition = new Vector2(88,-58);
            gem.localRotation = Quaternion.Euler(0,0,45);
            var rim = gem.gameObject.AddComponent<Image>();
            rim.color = new Color32(255, 229, 135, 255);
            rim.raycastTarget = false;
            var core = CollectionAssetStore.Node(gem, "Core", 3, 3, 14, 14).gameObject.AddComponent<Image>();
            core.color = new Color32(43, 207, 255, 255);
            core.raycastTarget = false;
        }

        void OnEnable()
        {
            hovered = false;
            enterTime = Time.unscaledTime;
            if (group != null) group.alpha = 1;
        }

        void Update()
        {
            if (group == null) return;
            float t = Time.unscaledTime - enterTime;
            float target = hovered || t < 3f ? 1 : 0;
            group.alpha = Mathf.MoveTowards(group.alpha, target, 6 * Time.unscaledDeltaTime);
            if (group.alpha > 0)
                hint.anchoredPosition = new Vector2(245, -76 + 5 * Mathf.Sin(t * 3.5f));
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (area == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    area, screenPoint, eventCamera, out var point)) return false;
            float y = -point.y - 294;
            float x = point.x - 249 - y * .42f;
            return x * x / (212 * 212) + y * y / (242 * 242) <= 1 ||
                (point.x >= 265 && point.x <= 405 && -point.y >= 177 && -point.y <= 390);
        }

        public void OnPointerEnter(PointerEventData e) => hovered = true;
        public void OnPointerExit(PointerEventData e) => hovered = false;
    }
}
