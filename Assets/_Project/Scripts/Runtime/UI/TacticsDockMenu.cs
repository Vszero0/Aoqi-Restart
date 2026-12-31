using Aoqi.Runtime.Collection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Official ControlBar Tactics hover submenu (twin of PetDockMenu):
    /// Hovering over CB_btn_formation smoothly expands the official bgIco3 vertical column
    /// revealing the official 2x MSAA "战前准备" (btnBattleItem) icon button above Tactics!
    /// Clicking "战前准备" opens PreBattlePrepModal; clicking Tactics opens TacticsPanelController as usual.
    /// </summary>
    public sealed class TacticsDockMenu : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        const float Width = 128f, Height = 222f, Upper = 118f;
        RectTransform column, backdrop, content;
        CanvasGroup group;
        float progress, closeAt;
        bool inside;
        Button tacticsButton;
        Image icon;
        Sprite normal, over;
        bool overPrep;

        internal void Bind(RectTransform tactics, PetAssetCache cache, TMP_FontAsset font, MainHudController hud)
        {
            var center = tactics.anchoredPosition + Vector2.Scale(new Vector2(.5f, .5f) - tactics.pivot, tactics.sizeDelta);
            column = CollectionAssetStore.Node(tactics.parent, "TacticsDockColumn", center.x - Width / 2,
                -center.y + tactics.sizeDelta.y / 2 + 7 - Height, Width, Height);
            column.SetSiblingIndex(tactics.GetSiblingIndex());
            group = column.gameObject.AddComponent<CanvasGroup>();

            var hit = column.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var bottom = column.gameObject.AddComponent<Button>();
            bottom.targetGraphic = hit;
            bottom.transition = Selectable.Transition.None;
            bottom.navigation = new Navigation { mode = Navigation.Mode.None };
            bottom.onClick.AddListener(() => { Hide(); hud.OpenTactics(); });

            var region = column.gameObject.AddComponent<SkillHoverTrigger>();
            region.Enter = Enter;
            region.Exit = Leave;

            backdrop = CollectionAssetStore.Node(column, "bgFormationColumn", 0, 0, Width, Height);
            backdrop.anchorMin = backdrop.anchorMax = backdrop.pivot = Vector2.zero;
            backdrop.anchoredPosition = Vector2.zero;
            var panel = backdrop.gameObject.AddComponent<Image>();
            panel.sprite = cache.LoadExternalSprite("ui/world_hud/pet_column.png",
                border: new Vector4(8, 8, 8, 8), maskColor: new Color32(4, 31, 66, 255));
            panel.type = Image.Type.Sliced;
            panel.raycastTarget = false;
            if (panel.sprite == null) panel.color = new Color32(4, 31, 66, 96);

            var top = CollectionAssetStore.Node(column, "PreBattlePrepEntry", 0, 0, Width, Upper);
            var target = top.gameObject.AddComponent<Image>();
            target.color = Color.clear;
            var button = top.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => { Hide(); hud.OpenPreBattlePrep(); });

            content = CollectionAssetStore.Node(top, "Icon", 0, 0, 146, 134);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, .5f);
            content.anchoredPosition = Vector2.zero;

            normal = cache.LoadExternalSprite("ui/world_hud/prebattle_dock.png");
            if (normal == null)
            {
                var label = content.gameObject.AddComponent<TextMeshProUGUI>();
                label.text = "战前准备";
                label.font = font;
                label.fontSize = 26;
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
            }
            else
            {
                icon = content.gameObject.AddComponent<Image>();
                icon.raycastTarget = false;
                icon.preserveAspect = true;
                icon.sprite = normal;
                over = cache.LoadExternalSprite("ui/world_hud/prebattle_dock_over.png");
                var hover = top.gameObject.AddComponent<SkillHoverTrigger>();
                hover.Enter = () => { overPrep = true; icon.sprite = over != null ? over : normal; };
                hover.Exit = () => { overPrep = false; icon.sprite = normal; };
            }

            tacticsButton = tactics.GetComponent<Button>();
            if (tacticsButton != null) tacticsButton.onClick.AddListener(Hide);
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
            float scale = Mathf.MoveTowards(content.localScale.x, overPrep ? 1.1f : 1f, Time.unscaledDeltaTime * 2f);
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
            overPrep = false;
            if (icon != null) icon.sprite = normal;
            content.localScale = Vector3.one;
            group.alpha = 0;
            group.blocksRaycasts = false;
            column.gameObject.SetActive(false);
        }

        void OnDisable() => Hide();

        void OnDestroy()
        {
            if (tacticsButton != null) tacticsButton.onClick.RemoveListener(Hide);
            if (column != null) Destroy(column.gameObject);
        }
    }
}
