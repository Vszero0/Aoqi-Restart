using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed partial class TitleScreenController
    {
        // Coordinates are local to the original 1920 x 1120 Flash stage.
        Button displaySettingsButton;
        DisplaySettingsModal displaySettingsModal;

        void PrepareLoginLayout()
        {
            var stage = (RectTransform)loginButton.transform.parent;
            var bg = stage.Find("OfficialLoginBg").GetComponent<Image>();
            var texture = bg.sprite.texture;
            // Reuse clean strips of the same artwork for the baked-in web labels.
            Strip(bg.transform, texture, 75, 121, 164, 44, 75, 167, 164, 8);
            Strip(bg.transform, texture, 845, 11, 215, 33, 831, 11, 10, 33);
            Label(bg.transform, "请选择存档", 952, 26, 260, 48, 32, new Color32(22, 48, 105, 255));

            var corner = new GameObject("Sky", typeof(RectTransform), typeof(TitleCorner)).GetComponent<TitleCorner>();
            corner.transform.SetParent(bg.transform, false);
            Place(corner.rectTransform, 1828, 92, 184, 184);
            corner.texture = texture;
            corner.raycastTarget = false;

            // Keep the stage intact and reclaim some of the empty floor for the footer.
            Strip(bg.transform, texture, 0, 860, 1920, 24, 0, 860, 1920, 70);
            Strip(bg.transform, texture, 0, 884, 1920, 236, 0, 930, 1920, 190);
            // The right edge of the original gold rail ends abruptly. Mirror the complete left cap.
            Strip(bg.transform, texture, 1408, 1033, 512, 87, 478, 1050, -478, 70);
            Strip(bg.transform, texture, 596, 940, 294, 84, 570, 975, 20, 68);
            Strip(bg.transform, texture, 554, 944, 350, 78, 606, 984, 270, 52);

            // Seamless 16:9 side wings (-56..0 and 1920..1976) so 1991x1120 16:9 canvas has zero black bars!
            Strip(bg.transform, texture, -56, 0, 56, 1033, 56, 0, -56, 1033);
            Strip(bg.transform, texture, -56, 1033, 56, 87, 56, 1050, -56, 70);
            Strip(bg.transform, texture, 1920, 0, 56, 184, 1736, 0, -56, 184);
            Strip(bg.transform, texture, 1920, 184, 56, 849, 1920, 184, -56, 849);
            Strip(bg.transform, texture, 1920, 1033, 56, 87, 0, 1050, 56, 70);

            Place(selectedSummaryText.rectTransform, 729, 983, 310, 58);
            Typeset(selectedSummaryText, 32);
            var orange = registerButton.image.sprite.texture;
            displaySettingsButton = Instantiate(registerButton, stage, false);
            displaySettingsButton.name = "Btn_DisplaySettings";

            StyleAction(loginButton, loginButton.image.sprite.texture, "奥奇账号登录", 1134, 983, 392, 86, true);
            StyleAction(registerButton, orange, "退出游戏", 292, 1077, 204, 65);
            StyleAction(displaySettingsButton, orange, "画面设置", 960, 1077, 204, 65);
            StyleAction(switchDeleteButton, orange, "删除存档", 1628, 1077, 204, 65);
            switchDeleteButton.gameObject.AddComponent<CanvasGroup>();

            // Build shared official DisplaySettingsModal using TitleScene's serialized dialog frame & pill button skin.
            var dialogImg = createModalTitle != null ? createModalTitle.transform.parent.GetComponent<Image>() : null;
            Sprite pillSp = pedestals != null && pedestals.Length > 0 && pedestals[0]?.NameText != null
                ? pedestals[0].NameText.transform.parent.GetComponent<Image>()?.sprite
                : null;
            displaySettingsModal = DisplaySettingsModal.Create(
                stage,
                dialogImg != null ? dialogImg.sprite : null,
                dialogImg != null ? dialogImg.pixelsPerUnitMultiplier : 1.35f,
                pillSp,
                selectedSummaryText != null ? selectedSummaryText.font : null);
            displaySettingsButton.onClick.AddListener(OpenDisplaySettings);
            foreach (var p in pedestals)
            {
                var plate = (RectTransform)p.NameText.transform.parent;
                plate.sizeDelta = new Vector2(400, 112);
                plate.anchoredPosition = new Vector2(0, -16);
                Place(p.NameText.rectTransform, 200, 32, 366, 48);
                Place(p.InfoText.rectTransform, 200, 78, 376, 42);
                Typeset(p.NameText, 30);
                Typeset(p.InfoText, 23);
            }
        }

        void PrepareDeleteDialog()
        {
            // The old account form is unused. Keep its gold frame, title and close button.
            createModalRoot.SetActive(false);
            if (createModalRoot.transform is RectTransform modalShadeRt)
            {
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
            Place((RectTransform)cancelDelete.transform, 220, 265, 204, 65);
            Place((RectTransform)confirm.transform, 460, 265, 204, 65);
            cancelDelete.GetComponentInChildren<TMP_Text>(true).text = "取消";
            confirm.GetComponentInChildren<TMP_Text>(true).text = "确认删除";
            cancelDelete.onClick.AddListener(() => CloseDelete(false));
            cancelCreateButton.onClick.AddListener(() => CloseDelete(false));
            confirm.onClick.AddListener(() => CloseDelete(true));
        }

        // Only sample the unlettered edges of each skin. All captions are rendered at display resolution.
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
            label.font = selectedSummaryText.font;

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
