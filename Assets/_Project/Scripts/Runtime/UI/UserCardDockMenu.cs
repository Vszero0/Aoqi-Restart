using Aoqi.Runtime.Collection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class UserCardDockMenu : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        RectTransform column, content;
        CanvasGroup group;
        bool inside;
        float progress, closeAt;

        internal void Bind(RectTransform dock, PetAssetCache cache, WorldActionPopupController popup)
        {
            var ui = popup.Ui;
            var center = dock.anchoredPosition + Vector2.Scale(Vector2.one * .5f - dock.pivot, dock.sizeDelta);
            column = CollectionAssetStore.Node(dock.parent, "UserCardDockColumn", center.x - 62,
                -center.y + dock.sizeDelta.y / 2 + 7 - 330, 124, 330);
            column.SetSiblingIndex(dock.GetSiblingIndex());
            group = column.gameObject.AddComponent<CanvasGroup>();
            var bg = column.gameObject.AddComponent<Image>();
            bg.sprite = cache.LoadExternalSprite("ui/world_hud/pet_column.png",
                border: Vector4.one * 8, maskColor: new Color32(4, 31, 66, 255));
            bg.type = Image.Type.Sliced;
            var region = column.gameObject.AddComponent<SkillHoverTrigger>();
            region.Enter = Enter;
            region.Exit = Leave;
            content = CollectionAssetStore.Node(column, "Items", 0, 0, 124, 224);
            void Entry(int y, string name, Sprite icon, System.Action action)
            {
                var hit = ui.Box(content, name, 0, y, 124, 112, Color.clear);
                ui.Art(hit.transform, icon, 24, 6, 76, 68);
                var t = ui.Text(hit.transform, name, 0, 74, 124, 36, 28, true);
                t.outlineColor = PaperdollUi.Blue;
                t.outlineWidth = .22f;
                PaperdollUi.Click(hit, () => { Hide(); action(); });
            }
            Entry(0, "动作", ui.Store.Slice("ui/action/btn_action_glove.png", new Rect(0, 0, 67, 49)), popup.ToggleShootPanel);
            Entry(112, "表情", ui.Store.Frames("vfx/mood/mood_1")?.At(0), popup.ToggleMoodBar);
            dock.GetComponent<Button>().onClick.AddListener(Hide);
            Hide();
        }

        public void OnPointerEnter(PointerEventData e) => Enter();
        public void OnPointerExit(PointerEventData e) => Leave();
        void Enter()
        {
            inside = true;
            column.gameObject.SetActive(true);
        }
        void Leave()
        {
            inside = false;
            closeAt = Time.unscaledTime + .08f;
        }
        void Update()
        {
            if (!column.gameObject.activeSelf) return;
            bool open = inside || Time.unscaledTime < closeAt;
            progress = Mathf.MoveTowards(progress, open ? 1 : 0, Time.unscaledDeltaTime / .14f);
            float t = group.alpha = Mathf.SmoothStep(0, 1, progress);
            column.offsetMax = new Vector2(column.offsetMax.x, column.offsetMin.y + 106 + 224 * t);
            if (!open && progress == 0) Hide();
        }
        void Hide()
        {
            inside = false;
            group.alpha = progress = 0;
            column.gameObject.SetActive(false);
        }
        void OnDisable() { if (column) Hide(); }
        void OnDestroy() { if (column) Destroy(column.gameObject); }
    }
}
