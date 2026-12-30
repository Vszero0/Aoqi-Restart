using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed partial class TitleScreenController
    {
        DisplaySettingsModal displaySettingsModal;
        Texture legacyOrangeBtnTexture;

        void PrepareLoginLayout()
        {
            var stage = (RectTransform)loginButton.transform.parent;
            var modalHost = (stage.parent as RectTransform) ?? stage;

            // Capture official orange button skin before hiding legacy 2012 login UI so Delete Dialog stays official-styled!
            if (registerButton != null && registerButton.image != null && registerButton.image.sprite != null)
                legacyOrangeBtnTexture = registerButton.image.sprite.texture;

            // Build shared official DisplaySettingsModal on TitleCanvas so it cleanly overlays both Cover & V1 Save screens.
            var dialogImg = createModalTitle != null ? createModalTitle.transform.parent.GetComponent<Image>() : null;
            Sprite pillSp = pedestals != null && pedestals.Length > 0 && pedestals[0]?.NameText != null
                ? pedestals[0].NameText.transform.parent.GetComponent<Image>()?.sprite
                : null;
            displaySettingsModal = DisplaySettingsModal.Create(
                modalHost,
                dialogImg != null ? dialogImg.sprite : null,
                dialogImg != null ? dialogImg.pixelsPerUnitMultiplier : 1.35f,
                pillSp,
                selectedSummaryText != null ? selectedSummaryText.font : null);
        }

        void PrepareDeleteDialog()
        {
            var stage = (RectTransform)loginButton.transform.parent;
            var canvasRoot = stage.parent != null ? stage.parent : stage;

            // Re-parent Delete Confirmation Dialog onto TitleCanvas so it renders cleanly ABOVE V1 SaveCardsView!
            createModalRoot.transform.SetParent(canvasRoot, false);
            createModalRoot.SetActive(false);
            if (createModalRoot.transform is RectTransform modalShadeRt)
            {
                modalShadeRt.anchorMin = Vector2.zero;
                modalShadeRt.anchorMax = Vector2.one;
                modalShadeRt.offsetMin = new Vector2(-160f, -90f);
                modalShadeRt.offsetMax = new Vector2(160f, 90f);
            }

            var panel = (RectTransform)createModalTitle.transform.parent;
            foreach (Transform child in panel)
                child.gameObject.SetActive(child == createModalTitle.transform || child == cancelCreateButton.transform);

            panel.sizeDelta = new Vector2(680, 344);
            createModalTitle.text = "删除存档";
            Typeset(createModalTitle, 32);
            deleteMessage = Label(panel, "", 340, 135, 610, 60, 29, new Color32(45, 63, 96, 255));
            Label(panel, "删除后，所有游戏进度将永久丢失，无法恢复！", 340, 190, 610, 50, 25,
                new Color32(183, 56, 26, 255));

            cancelDelete = Instantiate(registerButton, panel, false);
            var confirm = Instantiate(registerButton, panel, false);
            if (legacyOrangeBtnTexture != null)
            {
                StyleAction(cancelDelete, legacyOrangeBtnTexture, "取消", 220, 265, 204, 65);
                StyleAction(confirm, legacyOrangeBtnTexture, "确认删除", 460, 265, 204, 65);
            }
            else
            {
                Place((RectTransform)cancelDelete.transform, 220, 265, 204, 65);
                Place((RectTransform)confirm.transform, 460, 265, 204, 65);
                cancelDelete.GetComponentInChildren<TMP_Text>(true).text = "取消";
                confirm.GetComponentInChildren<TMP_Text>(true).text = "确认删除";
            }

            cancelDelete.onClick.AddListener(() => CloseDelete(false));
            cancelCreateButton.onClick.AddListener(() => CloseDelete(false));
            confirm.onClick.AddListener(() => CloseDelete(true));
        }

        void PrepareCoverAndSaveViews()
        {
            var stage = (RectTransform)loginButton.transform.parent;
            var canvasRoot = stage.parent != null ? stage.parent : stage;
            var cnFont = selectedSummaryText != null ? selectedSummaryText.font : null;

            // Hide legacy blurry 2012 login backdrop & old pedestals cleanly (keep scene serialized refs intact!)
            stage.gameObject.SetActive(false);

            // 1. Mount V1 Modern Frosted-Crystal Adventure Cards view (controlled by rack-focus progress)
            saveCardsView = TitleSaveCardsView.Create(
                canvasRoot,
                cnFont,
                boyAvatarSprite,
                girlAvatarSprite,
                OnPedestalClicked,
                OnLoginClicked,
                RequestDelete,
                ReturnToCover,
                OpenDisplaySettings,
                ExitGame);

            // 2. Mount unified living 2.5D parallax Cover & Rack-Focus host underneath SaveCardsView
            coverOverlay = TitleCoverOverlay.Create(
                canvasRoot,
                cnFont,
                OpenDisplaySettings,
                () => pendingDeleteSlot != 0 || (displaySettingsModal != null && displaySettingsModal.IsOpen),
                progress => saveCardsView.SetRevealProgress(progress),
                inCover => { if (!inCover) RefreshAll(); },
                TitleCoverOverlay.ShouldShowOnTitleStart);

            // Enforce clean z-order on TitleCanvas:
            //   TitleCoverOverlay (living parallax + rack-focus bokeh) -> TitleSaveCardsView_V1 -> DeleteModal -> DisplaySettingsModal
            coverOverlay.transform.SetAsFirstSibling();
            saveCardsView.transform.SetSiblingIndex(coverOverlay.transform.GetSiblingIndex() + 1);
            if (createModalRoot != null) createModalRoot.transform.SetAsLastSibling();
            if (displaySettingsModal != null) displaySettingsModal.transform.SetAsLastSibling();
        }

        void StyleAction(Button button, Texture skin, string caption, float x, float y, float w, float h, bool primary = false)
        {
            Place((RectTransform)button.transform, x, y, w, h);
            button.image.sprite = null;
            button.image.color = Color.clear;
            float edge = primary ? 36 : 11;
            float cap = primary ? 46 : 16;
            Strip(button.transform, skin, 0, 0, cap, h, 0, 0, edge, skin.height);
            Strip(button.transform, skin, w - cap, 0, cap, h, edge, 0, -edge, skin.height);
            Strip(button.transform, skin, cap, 0, w - cap * 2, h, edge - 2, 0, 2, skin.height);
            var text = Label(button.transform, caption, w / 2, h / 2 - 2, w - 24, h,
                primary ? 46 : 34, primary ? new Color32(255, 244, 95, 255) : Color.white);
            RuntimeChineseFont.ApplyCrispStyle((TextMeshProUGUI)text, outlineColor: primary
                ? new Color32(14, 65, 155, 255) : new Color32(149, 56, 3, 255),
                outlineWidth: 0.10f, withShadow: false, sharpness: 0.45f);
        }

        TMP_Text Label(Transform parent, string text, float x, float y, float w, float h, int size, Color color)
        {
            var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI))
                .GetComponent<TextMeshProUGUI>();
            label.transform.SetParent(parent, false);
            Place(label.rectTransform, x, y, w, h);
            if (selectedSummaryText != null) label.font = selectedSummaryText.font;

            label.alignment = TextAlignmentOptions.Center;
            label.color = color;
            label.text = text;
            label.raycastTarget = false;
            Typeset(label, size);
            return label;
        }

        static void Typeset(TMP_Text label, int size)
        {
            RuntimeChineseFont.ApplyCrispStyle((TextMeshProUGUI)label, withOutline: false, withShadow: false, sharpness: 0.45f);
            label.fontSize = size;
            label.richText = false;
            label.enableWordWrapping = false;
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = 18;
            label.enableAutoSizing = true;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        static RawImage Strip(Transform parent, Texture texture, float x, float y, float w, float h,
            float sx, float sy, float sw, float sh)
        {
            var image = new GameObject("Trim", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(parent, false);
            Place(image.rectTransform, x + w / 2, y + h / 2, w, h);
            image.texture = texture;
            image.uvRect = new Rect(sx / texture.width, 1 - (sy + sh) / texture.height,
                sw / texture.width, sh / texture.height);
            image.raycastTarget = false;
            return image;
        }

        static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = Vector2.up;
            rt.pivot = Vector2.one * 0.5f;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
