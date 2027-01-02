using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    // The Button owns input. Its floating child never participates in raycasts.
    public sealed class WorldHoverSignTrigger : MonoBehaviour, IPointerEnterHandler,
        IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ICanvasRaycastFilter
    {
        RectTransform hint;
        CanvasGroup group;
        Vector2 rest;
        bool hovered;
        bool pressed;
        // Flash SimpleButton states in atlas order (up, over, down).
        internal int ButtonState => !isActiveAndEnabled || !hovered ? 0 : pressed ? 2 : 1;
        float enterTime;
        Func<Vector2, bool> hitTest;

        internal void Configure(Sprite labelSprite, Sprite iconSprite, float plateWidth,
            Vector2 restOffset, Func<Vector2, bool> filter = null)
        {
            hitTest = filter;
            rest = restOffset;
            var prefab = Resources.Load<GameObject>("WorldHoverSign");
            if (prefab == null || labelSprite == null || iconSprite == null)
            {
                Debug.LogWarning($"Missing WorldHoverSign art for {name}", this);
                return;
            }

            hint = (RectTransform)Instantiate(prefab, transform, false).transform;
            hint.sizeDelta = new Vector2(plateWidth, 98);
            hint.anchoredPosition = rest;
            group = hint.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            var plate = hint.Find("Plate").GetComponent<Image>();
            plate.preserveAspect = false;
            plate.rectTransform.sizeDelta = new Vector2(plateWidth, 63);
            var label = hint.Find("Label").GetComponent<Image>();
            label.sprite = labelSprite;
            label.rectTransform.sizeDelta = new Vector2(plateWidth - 114, 52);
            float badgeX = plateWidth - 88;
            ((RectTransform)hint.Find("Badge")).anchoredPosition = new Vector2(badgeX, 0);
            var icon = hint.Find("Icon").GetComponent<Image>();
            icon.sprite = iconSprite;
            icon.rectTransform.anchoredPosition = new Vector2(badgeX + 15, -16);
        }

        void OnEnable() => ResumeIntro(Time.unscaledTime);

        // Quest refreshes recreate the hitbox, even when the player never left the map.
        internal void ResumeIntro(float startedAt)
        {
            hovered = pressed = false;
            enterTime = startedAt;
            if (group == null) return;
            group.alpha = Mathf.Clamp01(1 - 6 * (Time.unscaledTime - startedAt - 3));
            hint.anchoredPosition = rest;
        }

        void Update()
        {
            if (group == null) return;
            float t = Time.unscaledTime - enterTime;
            float target = hovered || t < 3f ? 1 : 0;
            group.alpha = Mathf.MoveTowards(group.alpha, target, 6 * Time.unscaledDeltaTime);
            if (group.alpha > 0)
                hint.anchoredPosition = rest + Vector2.up * (5 * Mathf.Sin(t * 3.5f));
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (hitTest == null) return true;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(
                (RectTransform)transform, screenPoint, eventCamera, out var point)
                && hitTest(new Vector2(point.x, -point.y));
        }

        public void OnPointerEnter(PointerEventData e) => hovered = true;
        public void OnPointerExit(PointerEventData e) => hovered = false;
        public void OnPointerDown(PointerEventData e) => pressed = e.button == PointerEventData.InputButton.Left;
        public void OnPointerUp(PointerEventData e) => pressed = false;
    }
}
