using System;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    internal sealed class PaperdollUi
    {
        internal readonly PaperdollAssetStore Store;
        readonly TMP_FontAsset font;
        readonly Sprite rounded;
        internal static readonly Color Blue = new Color32(21, 87, 153, 255);
        internal static readonly Color Gold = new Color32(255, 212, 68, 255);
        internal static readonly Color Pale = new Color32(225, 246, 255, 255);

        internal PaperdollUi(PaperdollAssetStore store, TMP_FontAsset font, Sprite rounded)
        {
            Store = store;
            this.font = font;
            this.rounded = rounded;
        }

        internal Image Box(Transform p, string name, float x, float y, float w, float h, Color color, bool hit = false)
        {
            var img = Node(p, name, x, y, w, h).gameObject.AddComponent<Image>();
            img.sprite = rounded;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = hit;
            return img;
        }

        internal Image Art(Transform p, Sprite sprite, float x, float y, float w, float h)
        {
            var img = Node(p, "Art", x, y, w, h).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.enabled = sprite;
            img.raycastTarget = false;
            return img;
        }

        internal TMP_Text Text(Transform p, string caption, float x, float y, float w, float h, float size = 26, bool white = false)
        {
            var t = Node(p, "Label", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font;
            t.text = caption;
            t.richText = false;
            t.color = white ? Color.white : Blue;
            t.enableAutoSizing = true;
            t.fontSizeMax = size;
            t.fontSizeMin = 14;
            t.enableWordWrapping = false;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        internal static void Click(Image target, Action action)
        {
            target.raycastTarget = true;
            var b = target.gameObject.AddComponent<Button>();
            b.targetGraphic = target;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => action());
        }

        internal Image ButtonAt(Transform p, string caption, float x, float y, float w, float h, Action action, bool selected = false)
        {
            var bg = Box(p, caption, x, y, w, h, selected ? Gold : Blue);
            Text(bg.transform, caption, 4, 0, w - 8, h, 26, !selected);
            Click(bg, action);
            return bg;
        }
    }

    // Observe ESC before the world input handler clears aim. HUD consumes it later in the frame.
    [DefaultExecutionOrder(-50)]
    public sealed class WorldActionPopupController : MonoBehaviour
    {
        WorldPlayerController player;
        GameFlowManager flow;
        RectTransform stage, dock, shoot, moods, target;
        Image toast, fly, form1, form2;
        TMP_Text notice;
        RectTransform hint;
        float hideAt;
        Texture2D corners;
        Sprite rounded;
        internal PaperdollUi Ui { get; private set; }
        internal bool CancelledAim { get; private set; }
        public bool IsOpen => shoot && (shoot.gameObject.activeSelf || moods.gameObject.activeSelf);

        internal void Bind(RectTransform root, RectTransform button, WorldPlayerController controller, TMP_FontAsset font)
        {
            stage = root;
            dock = button;
            player = controller;
            flow = GameFlowManager.EnsureInstance();
            corners = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                    corners.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(16 - new Vector2(x - 15.5f, y - 15.5f).magnitude)));
            corners.Apply(false, true);
            rounded = Sprite.Create(corners, new Rect(0, 0, 32, 32), Vector2.one * .5f, 100, 0,
                SpriteMeshType.FullRect, Vector4.one * 15);
            Ui = new PaperdollUi(player.GetComponent<PaperdollAssetStore>(), font, rounded);
            EnsureBound();
        }

        void Awake() => EnsureBound();

        void EnsureBound()
        {
            if (Ui == null || shoot) return;
            var store = Ui.Store;
            Sprite Icon(string key) => store.Slice("ui/action/" + key + ".png");
            shoot = Ui.Box(stage, "ShootPanel", 0, 0, 580, 398, new Color32(235, 144, 15, 255), true).rectTransform;
            Ui.Box(shoot, "Yellow", 5, 5, 570, 388, new Color32(255, 235, 97, 255));
            Image Control(string key, int x, int y, int w, int h, Action action)
            {
                var rim = Ui.Box(shoot, key, x, y, w, h, Color.clear);
                Ui.Art(rim.transform, Icon(key), 5, 5, w - 10, h - 10);
                PaperdollUi.Click(rim, action);
                return rim;
            }
            fly = Control("btn_fly", 76, 12, 217, 108, ToggleFlight);
            form1 = Control("btn_form1", 315, 10, 123, 54, () => SetForm(1));
            form2 = Control("btn_form2", 315, 65, 123, 54, () => SetForm(2));
            Control("btn_close", 505, 7, 66, 66, Close);
            // Only the center of the exported slot is free of baked number glyphs.
            var slotFace = store.Slice("ui/action/card_slot.png", new Rect(26, 1, 26, 59));
            for (int i = 0; i < 10; i++)
            {
                int id = i + 1;
                int x = 20 + i % 5 * 110, y = 130 + i / 5 * 130;
                var slot = Ui.Box(shoot, "Slot" + id, x, y, 100, 120, Color.white);
                Ui.Art(slot.transform, slotFace, 8, 0, 84, 120).preserveAspect = false;
                var card = store.Catalog.ShootCards.Find(c => c.Id == id);
                if (card == null) continue;
                Ui.Art(slot.transform, Icon("card_" + id), 15, 7, 74, 78);
                Ui.Text(slot.transform, card.Name, 3, 86, 94, 30, 21);
                var key = Ui.Box(slot.transform, "Key", 0, 0, 29, 31, PaperdollUi.Gold);
                Ui.Text(key.transform, card.Key, 0, 0, 29, 31, 23);
                PaperdollUi.Click(slot, () => Aim(id));
            }
            moods = Ui.Box(stage, "MoodBar", 0, 0, 722, 136, PaperdollUi.Blue, true).rectTransform;
            foreach (var mood in store.Catalog.Moods)
            {
                var cell = Ui.Box(moods, mood.Name, 8 + (mood.Id - 1) * 101, 8, 96, 120, PaperdollUi.Pale);
                Ui.Art(cell.transform, store.Frames(mood.Asset)?.At(0), 6, 3, 84, 82);
                Ui.Text(cell.transform, mood.Name, 0, 85, 96, 32, 22);
                PaperdollUi.Click(cell, () => { player.PlayMood(mood.Id); Close(); });
            }
            target = Ui.Art(stage, Icon("target_icon"), 0, 0, 82, 79).rectTransform;
            hint = Ui.Box(target, "Hint", 0, 0, 540, 48, PaperdollUi.Blue).rectTransform;
            Ui.Text(hint, "点击场景任意位置施展魔法（右键 / ESC 取消）", 8, 0, 524, 48, 24, true);
            target.gameObject.SetActive(false);
            toast = Ui.Box(stage, "Notice", 580, 72, 760, 64, PaperdollUi.Blue);
            notice = Ui.Text(toast.transform, "", 12, 0, 736, 64, 26, true);
            toast.gameObject.SetActive(false);
            Close();
        }

        public void ToggleShootPanel() => Toggle(shoot);
        public void ToggleMoodBar() => Toggle(moods);

        void Toggle(RectTransform panel)
        {
            bool open = !panel.gameObject.activeSelf;
            Close();
            player.CancelShootAimMode();
            if (!open) return;
            var pos = stage.InverseTransformPoint(dock.TransformPoint(new Vector3(dock.rect.center.x, dock.rect.yMax)));
            panel.anchoredPosition = new Vector2(Mathf.Clamp(pos.x - stage.rect.xMin - panel.rect.width / 2,
                0, 1920 - panel.rect.width), pos.y - stage.rect.yMax + panel.rect.height + 14);
            panel.SetAsLastSibling();
            panel.gameObject.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            shoot.gameObject.SetActive(false);
            moods.gameObject.SetActive(false);
        }

        void SetForm(int value)
        {
            flow.ActiveSave.Paperdoll.FlyForm = value;
            flow.SaveActive();
            player.RefreshAppearanceFromSave();
            Refresh();
        }

        void Refresh()
        {
            var data = flow.ActiveSave.Paperdoll;
            Color rim = new Color32(255, 153, 0, 255);
            fly.color = data.IsFlying ? rim : Color.clear;
            form1.color = data.FlyForm == 1 ? rim : Color.clear;
            form2.color = data.FlyForm == 2 ? rim : Color.clear;
        }

        internal bool ToggleFlying()
        {
            if (player.TryToggleFlying(out var msg))
            {
                player.RefreshAppearanceFromSave();
                return true;
            }
            Notify(msg);
            return false;
        }

        void ToggleFlight() { ToggleFlying(); Refresh(); }

        internal void Notify(string message)
        {
            notice.text = message;
            toast.transform.SetAsLastSibling();
            toast.gameObject.SetActive(true);
            hideAt = Time.unscaledTime + 2.5f;
        }

        void Aim(int id)
        {
            Close();
            player.EnterShootAimMode(id);
            target.SetAsLastSibling();
        }

        void Update()
        {
            if (!shoot) return;
            CancelledAim = player.IsAimingMagic && Input.GetKeyDown(KeyCode.Escape);
            if (CancelledAim) player.CancelShootAimMode();
            if (!shoot.gameObject.activeSelf) return;
            // Stage 1 handles Alpha1/F exactly once. Only report failed preconditions here.
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.F))
            {
                var save = flow.ActiveSave;
                if (!save.Paperdoll.IsFlying)
                {
                    if (player.Catalog.NoFlyMaps.Contains(save.CurrentMapId)) Notify("当前场景禁止飞行。");
                    else if (!PaperdollService.HasFlyingGear(save, player.Catalog)) Notify("请先在人物面板装备飞行翅膀。");
                }
            }
            for (int id = 1; id <= 4; id++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + id)) Aim(id);
        }

        void LateUpdate()
        {
            if (!shoot) return;
            if (shoot.gameObject.activeSelf) Refresh();
            if (toast.gameObject.activeSelf && Time.unscaledTime >= hideAt) toast.gameObject.SetActive(false);
            target.gameObject.SetActive(player.IsAimingMagic);
            if (!player.IsAimingMagic) return;
            var canvas = stage.GetComponentInParent<Canvas>();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, Input.mousePosition,
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out var p);
            p -= new Vector2(stage.rect.xMin, stage.rect.yMax);
            target.anchoredPosition = p + new Vector2(-41, 40);
            hint.anchoredPosition = new Vector2(Mathf.Clamp(p.x + 42, 0, 1380) - target.anchoredPosition.x,
                p.y < -1020 ? 60 : -84);
        }

        void OnDestroy()
        {
            if (rounded) Destroy(rounded);
            if (corners) Destroy(corners);
        }
    }
}
