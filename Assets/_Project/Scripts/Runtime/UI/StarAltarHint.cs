using UnityEngine;
using UnityEngine.EventSystems;

namespace Aoqi.Runtime.UI
{
    // The Flash star floats over a tilted disc. Keep the walkway outside the hit area.
    public sealed class StarAltarHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ICanvasRaycastFilter
    {
        RectTransform area, hint;
        CanvasGroup group;
        float enterTime;
        bool hovered;

        static readonly Vector2 Rest = new Vector2(160, -60);

        internal void Configure(RectTransform target)
        {
            area = target;
            area.anchoredPosition = new Vector2(460, -152);
            area.sizeDelta = new Vector2(530, 540);
            var sign = Resources.Load<GameObject>("WorldHoverSign");
            if (sign == null)
            {
                Debug.LogWarning("WorldHoverSign prefab is missing.", this);
                return;
            }
            hint = (RectTransform)Instantiate(sign, area, false).transform;
            hint.anchoredPosition = Rest;
            group = hint.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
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
                hint.anchoredPosition = Rest + Vector2.up * (5 * Mathf.Sin(t * 3.5f));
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
