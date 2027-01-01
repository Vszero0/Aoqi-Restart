using Aoqi.Runtime.Collection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    // Exact 1:1 twin of PetDockMenu / TacticsDockMenu: ControlBarX hover column for「人物」->「动作」.
    public sealed class UserCardDockMenu : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        const float Width = 124f, Height = 216f, Upper = 114f;
        RectTransform column, backdrop, content;
        CanvasGroup group;
        float progress, closeAt;
        bool inside, overAction;
        Button userCardButton;
        Image icon;
        Sprite normal, over;

        internal void Bind(RectTransform dock, PetAssetCache cache, TMP_FontAsset font,
            WorldActionPopupController popup, MainHudController hud)
        {
            // Anchor behind the original usercard button without inheriting its hover scale.
            var center = dock.anchoredPosition + Vector2.Scale(new Vector2(.5f, .5f) - dock.pivot, dock.sizeDelta);
            column = CollectionAssetStore.Node(dock.parent, "UserCardDockColumn", center.x - Width / 2,
                -center.y + dock.sizeDelta.y / 2 + 7 - Height, Width, Height);
            column.SetSiblingIndex(dock.GetSiblingIndex());
            group = column.gameObject.AddComponent<CanvasGroup>();

            var hit = column.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var bottom = column.gameObject.AddComponent<Button>();
            bottom.targetGraphic = hit;
            bottom.transition = Selectable.Transition.None;
            bottom.navigation = new Navigation { mode = Navigation.Mode.None };
            bottom.onClick.AddListener(() => { Hide(); hud.OpenUserCard(); });

            var region = column.gameObject.AddComponent<SkillHoverTrigger>();
            region.Enter = Enter;
            region.Exit = Leave;

            backdrop = CollectionAssetStore.Node(column, "bgIco3", 0, 0, Width, Height);
            backdrop.anchorMin = backdrop.anchorMax = backdrop.pivot = Vector2.zero;
            backdrop.anchoredPosition = Vector2.zero;
            var panel = backdrop.gameObject.AddComponent<Image>();
            panel.sprite = cache.LoadExternalSprite("ui/world_hud/pet_column.png",
                border: new Vector4(8, 8, 8, 8), maskColor: new Color32(4, 31, 66, 255));
            panel.type = Image.Type.Sliced;
            panel.raycastTarget = false;
            if (panel.sprite == null) panel.color = new Color32(4, 31, 66, 90);

            var top = CollectionAssetStore.Node(column, "ActionEntry", 0, 0, Width, Upper);
            var target = top.gameObject.AddComponent<Image>();
            target.color = Color.clear;
            var button = top.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => { Hide(); popup.ToggleShootPanel(); });

            content = CollectionAssetStore.Node(top, "Icon", 0, 0, 139, 112);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, .5f);
            content.anchoredPosition = Vector2.zero;

            var store = popup.Ui.Store;
            normal = store.Slice("ui/action/action_dock_up.png");
            over = store.Slice("ui/action/action_dock_over.png");
            if (normal == null)
            {
                var label = content.gameObject.AddComponent<TextMeshProUGUI>();
                label.text = "动作";
                label.font = font;
                label.fontSize = 26;
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
            }
            else
            {
                icon = content.gameObject.AddComponent<Image>();
                icon.raycastTarget = false;
                icon.sprite = normal;
                var hover = top.gameObject.AddComponent<SkillHoverTrigger>();
                hover.Enter = () => { overAction = true; icon.sprite = over != null ? over : normal; };
                hover.Exit = () => { overAction = false; icon.sprite = normal; };
            }

            userCardButton = dock.GetComponent<Button>();
            if (userCardButton != null) userCardButton.onClick.AddListener(Hide);
            Hide();
        }

        public void OnPointerEnter(PointerEventData e) => Enter();
        public void OnPointerExit(PointerEventData e) => Leave();

        void Enter()
        {
            if (column == null) return;
            inside = true;
            column.gameObject.SetActive(true);
            group.blocksRaycasts = true;
        }

        void Leave()
        {
            inside = false;
            closeAt = Time.unscaledTime + .08f;
        }

        void Update()
        {
            if (column == null || !column.gameObject.activeSelf) return;
            bool open = inside || Time.unscaledTime < closeAt;
            progress = Mathf.MoveTowards(progress, open ? 1 : 0, Time.unscaledDeltaTime / .14f);
            float t = Mathf.SmoothStep(0, 1, progress);
            group.alpha = t;
            float scale = Mathf.MoveTowards(content.localScale.x, overAction ? 1.1f : 1f, Time.unscaledDeltaTime);
            content.localScale = Vector3.one * scale;
            backdrop.sizeDelta = new Vector2(Width, Height - Upper * (1 - t));
            content.anchoredPosition = new Vector2(0, -Upper * (1 - t));
            if (progress == 0 && !open) Hide();
        }

        void Hide()
        {
            inside = false;
            progress = 0;
            if (column == null) return;
            overAction = false;
            if (icon != null) icon.sprite = normal;
            content.localScale = Vector3.one;
            group.alpha = 0;
            group.blocksRaycasts = false;
            column.gameObject.SetActive(false);
        }

        void OnDisable() => Hide();

        void OnDestroy()
        {
            if (userCardButton != null) userCardButton.onClick.RemoveListener(Hide);
            if (column != null) Destroy(column.gameObject);
        }
    }
}
