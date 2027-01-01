using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using Newtonsoft.Json;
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
        internal static readonly Color InkDark = new Color32(24, 34, 52, 255);
        internal static readonly Color InkMuted = new Color32(78, 92, 114, 255);
        internal static readonly Color AccentBlue = new Color32(0, 81, 192, 255);
        internal static readonly Color AccentCyan = new Color32(40, 210, 246, 255);
        internal static readonly Color DimGlass = new Color32(255, 255, 255, 196);
        internal static readonly Color ActiveTint = new Color32(255, 255, 255, 255);
        internal static readonly Color InactiveTint = new Color32(190, 200, 215, 235);

        internal PaperdollUi(PaperdollAssetStore store, TMP_FontAsset font)
        {
            Store = store;
            this.font = font;
        }

        internal Sprite DarkPlate() =>
            Store.Slice("ui/usercard/skins/skin_1/dropdown_bg.png", border: new Vector4(8, 8, 8, 8))
            ?? Store.Slice("ui/usercard/dropdown_bg.png", border: new Vector4(8, 8, 8, 8));

        internal Image Plate(Transform p, string name, float x, float y, float w, float h, Color tint, bool hit = false)
        {
            var img = Node(p, name, x, y, w, h).gameObject.AddComponent<Image>();
            var sp = DarkPlate();
            if (sp != null) { img.sprite = sp; img.type = Image.Type.Sliced; }
            img.color = tint;
            img.raycastTarget = hit;
            return img;
        }

        internal Image Art(Transform p, Sprite sprite, float x, float y, float w, float h, bool preserveAspect = true, string name = "Art")
        {
            var img = Node(p, name, x, y, w, h).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = preserveAspect;
            img.enabled = sprite != null;
            img.raycastTarget = false;
            return img;
        }

        internal TMP_Text Text(Transform p, string caption, float x, float y, float w, float h,
            float size = 24, Color? color = null, TextAlignmentOptions align = TextAlignmentOptions.Center, bool bold = false)
        {
            var t = Node(p, "Label", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font;
            t.text = caption;
            t.richText = false;
            t.color = color ?? InkDark;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.enableAutoSizing = true;
            t.fontSizeMax = size;
            t.fontSizeMin = 12;
            t.enableWordWrapping = false;
            t.alignment = align;
            t.raycastTarget = false;
            return t;
        }

        internal static Button Click(Image target, Action action)
        {
            target.raycastTarget = true;
            var b = target.gameObject.AddComponent<Button>();
            b.targetGraphic = target;
            b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => action());
            return b;
        }

        internal Image SpriteButton(Transform p, string name, Sprite up, Sprite over, float x, float y, float w, float h,
            Action action, bool flipX = false, bool preserveAspect = false)
        {
            var img = Art(p, up, x, y, w, h, preserveAspect, name);
            if (flipX) img.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            Click(img, action);
            if (over != null && over != up)
            {
                var hover = img.gameObject.AddComponent<SkillHoverTrigger>();
                hover.Enter = () => { if (img) img.sprite = over; };
                hover.Exit = () => { if (img) img.sprite = up; };
            }
            return img;
        }
    }

    // Observe ESC before the world input handler clears aim. HUD consumes it later in the frame.
    [DefaultExecutionOrder(-50)]
    public sealed class WorldActionPopupController : MonoBehaviour
    {
        sealed class ShootLayout
        {
            [JsonProperty("panelWidth")] public float PanelWidth = 385f;
            [JsonProperty("panelHeight")] public float PanelHeight = 281f;
            [JsonProperty("controls")] public Dictionary<string, float[]> Controls = new();
            [JsonProperty("slots")] public List<float[]> Slots = new();
        }

        WorldPlayerController player;
        GameFlowManager flow;
        RectTransform stage, dock, shoot, target, hint;
        Image toast, fly, form1, form2, hoverTipBg;
        TMP_Text notice, hoverTipText;
        Sprite form1Up, form1Over, form2Up, form2Over;
        float hideAt;
        internal PaperdollUi Ui { get; private set; }
        internal bool CancelledAim { get; private set; }
        public bool IsOpen => shoot && shoot.gameObject.activeSelf;

        internal void Bind(RectTransform root, RectTransform button, WorldPlayerController controller, TMP_FontAsset font)
        {
            stage = root;
            dock = button;
            player = controller;
            flow = GameFlowManager.EnsureInstance();
            Ui = new PaperdollUi(player.GetComponent<PaperdollAssetStore>(), font);
            EnsureBound();
        }

        void Awake() => EnsureBound();

        ShootLayout LoadLayout()
        {
            string raw = Ui.Store.ReadText("ui/action/shoot_layout.json");
            if (!string.IsNullOrEmpty(raw))
            {
                try
                {
                    var parsed = JsonConvert.DeserializeObject<ShootLayout>(raw);
                    if (parsed != null && parsed.Slots != null && parsed.Slots.Count > 0) return parsed;
                }
                catch { }
            }
            return new ShootLayout
            {
                PanelWidth = 385f,
                PanelHeight = 281f,
                Controls = new Dictionary<string, float[]>
                {
                    ["btn_fly"] = new[] { 61f, 14f, 147f, 69f },
                    ["btn_form1"] = new[] { 216f, 9f, 92f, 38f },
                    ["btn_form2"] = new[] { 213f, 48f, 95f, 39f },
                    ["btn_close"] = new[] { 329f, 7f, 50f, 49f },
                    ["pg_bar"] = new[] { 133f, 240f, 113f, 32f },
                },
                Slots = new List<float[]>
                {
                    new[] { 17f, 92f, 62f, 63f }, new[] { 87f, 92f, 63f, 63f }, new[] { 157f, 92f, 63f, 63f },
                    new[] { 229f, 92f, 62f, 63f }, new[] { 299f, 92f, 63f, 63f },
                    new[] { 17f, 162f, 62f, 63f }, new[] { 87f, 162f, 63f, 63f }, new[] { 157f, 162f, 63f, 63f },
                    new[] { 229f, 162f, 62f, 63f }, new[] { 299f, 162f, 63f, 63f },
                }
            };
        }

        void EnsureBound()
        {
            if (Ui == null || shoot) return;
            var store = Ui.Store;
            Sprite Act(string key) => store.Slice("ui/action/" + key + ".png");
            var layout = LoadLayout();

            // 1:1 Official ShootPanel_Res (shoot_res.swf SPR#53, ScalingGrid stripped, 10 white slots + < [1/1] > bar!)
            var bg = Ui.Art(stage, Act("shoot_panel_bg"), 0, 0, layout.PanelWidth, layout.PanelHeight, false, "ShootPanel");
            bg.raycastTarget = true;
            shoot = bg.rectTransform;

            float[] RectOf(string key, float[] fallback) =>
                layout.Controls.TryGetValue(key, out var r) && r != null && r.Length >= 4 ? r : fallback;

            var rFly = RectOf("btn_fly", new[] { 61f, 14f, 147f, 69f });
            fly = Ui.Art(shoot, Act("sp_btn_fly"), rFly[0], rFly[1], rFly[2], rFly[3], false, "BtnFly");
            PaperdollUi.Click(fly, ToggleFlight);
            var flyHover = fly.gameObject.AddComponent<SkillHoverTrigger>();
            flyHover.Enter = () => { if (fly) fly.rectTransform.localScale = Vector3.one * 1.04f; };
            flyHover.Exit = () => { if (fly) fly.rectTransform.localScale = Vector3.one; };

            var rF1 = RectOf("btn_form1", new[] { 216f, 9f, 92f, 38f });
            form1Up = Act("sp_btn_form1_up") ?? Act("sp_btn_form1");
            form1Over = Act("sp_btn_form1_over") ?? form1Up;
            form1 = Ui.SpriteButton(shoot, "BtnForm1", form1Up, form1Over, rF1[0], rF1[1], rF1[2], rF1[3], () => SetForm(1));

            var rF2 = RectOf("btn_form2", new[] { 213f, 48f, 95f, 39f });
            form2Up = Act("sp_btn_form2_up") ?? Act("sp_btn_form2");
            form2Over = Act("sp_btn_form2_over") ?? form2Up;
            form2 = Ui.SpriteButton(shoot, "BtnForm2", form2Up, form2Over, rF2[0], rF2[1], rF2[2], rF2[3], () => SetForm(2));

            var rClose = RectOf("btn_close", new[] { 329f, 7f, 50f, 49f });
            var closeUp = Act("sp_btn_close_up") ?? Act("sp_btn_close");
            var closeOver = Act("sp_btn_close_over") ?? closeUp;
            Ui.SpriteButton(shoot, "BtnClose", closeUp, closeOver, rClose[0], rClose[1], rClose[2], rClose[3], Close);

            var rPg = RectOf("pg_bar", new[] { 133f, 240f, 113f, 32f });
            var pgText = Ui.Text(shoot, "1/1", rPg[0] + 24f, rPg[1] + 2f, rPg[2] - 48f, rPg[3] - 4f, 17, Color.white, TextAlignmentOptions.Center, true);
            pgText.outlineColor = new Color32(45, 22, 6, 255);
            pgText.outlineWidth = 0.2f;

            var selectMask = Act("select_mask");
            for (int i = 0; i < layout.Slots.Count && i < 10; i++)
            {
                var sr = layout.Slots[i];
                int id = i + 1;
                var card = store.Catalog.ShootCards.Find(c => c.Id == id);
                if (card == null) continue;

                var slotNode = Node(shoot, "Slot" + id, sr[0], sr[1], sr[2], sr[3]);
                var hitImg = slotNode.gameObject.AddComponent<Image>();
                hitImg.color = Color.clear;
                PaperdollUi.Click(hitImg, () => Aim(id));

                // Official starter spell icon cleanly inset inside the baked white rounded slot
                var icon = Ui.Art(slotNode, Act("card_" + id), 2f, 2f, sr[2] - 4f, sr[3] - 4f, true, "CardIcon");
                // Official mcQuickKey bitmap digit (2, 3, 4, 5)
                var qk = Act("qkey_" + card.Key);
                if (qk != null)
                    Ui.Art(slotNode, qk, 1f, 1f, qk.rect.width, qk.rect.height, true, "QuickKey");

                var hl = Ui.Art(slotNode, selectMask, 0f, 0f, sr[2], sr[3], false, "HoverMask");
                hl.color = new Color32(255, 255, 255, 110);
                hl.enabled = false;

                string tipLabel = $"[{card.Key}] {card.Name}";
                var hover = slotNode.gameObject.AddComponent<SkillHoverTrigger>();
                hover.Enter = () =>
                {
                    if (hl) hl.enabled = true;
                    if (icon) icon.rectTransform.localScale = Vector3.one * 1.06f;
                    ShowSlotTip(tipLabel, sr[0] + sr[2] * 0.5f, sr[1] - 32f);
                };
                hover.Exit = () =>
                {
                    if (hl) hl.enabled = false;
                    if (icon) icon.rectTransform.localScale = Vector3.one;
                    HideSlotTip();
                };
            }

            // Clean official dark translucent hover tooltip pill on top of ShootPanel
            hoverTipBg = Ui.Plate(shoot, "SlotTip", 0, -34, 150, 28, new Color32(255, 255, 255, 240));
            hoverTipText = Ui.Text(hoverTipBg.transform, "", 6, 0, 138, 28, 16, Color.white, TextAlignmentOptions.Center, true);
            hoverTipBg.gameObject.SetActive(false);

            // Official aiming cursor (target_icon.png) + sleek dark translucent hint bar
            target = Ui.Art(stage, Act("target_icon"), 0, 0, 82, 79, true, "ShootTarget").rectTransform;
            hint = Ui.Plate(target, "Hint", 0, 0, 480, 42, new Color32(255, 255, 255, 235)).rectTransform;
            Ui.Text(hint, "点击场景任意位置施展魔法（右键 / ESC 取消）", 10, 0, 460, 42, 20, Color.white, TextAlignmentOptions.Center, true);
            target.gameObject.SetActive(false);

            // Clean dark translucent notification banner
            toast = Ui.Plate(stage, "Notice", 600, 74, 720, 56, new Color32(255, 255, 255, 238));
            notice = Ui.Text(toast.transform, "", 16, 0, 688, 56, 24, Color.white, TextAlignmentOptions.Center, true);
            toast.gameObject.SetActive(false);
            Close();
        }

        void ShowSlotTip(string text, float centerX, float topY)
        {
            if (!hoverTipBg || !hoverTipText) return;
            hoverTipText.text = text;
            float w = Mathf.Clamp(text.Length * 18f + 24f, 110f, 200f);
            float x = Mathf.Clamp(centerX - w * 0.5f, 4f, shoot.rect.width - w - 4f);
            hoverTipBg.rectTransform.anchoredPosition = new Vector2(x, -topY);
            hoverTipBg.rectTransform.sizeDelta = new Vector2(w, 28f);
            hoverTipText.rectTransform.sizeDelta = new Vector2(w - 12f, 28f);
            hoverTipBg.transform.SetAsLastSibling();
            hoverTipBg.gameObject.SetActive(true);
        }

        void HideSlotTip()
        {
            if (hoverTipBg) hoverTipBg.gameObject.SetActive(false);
        }

        public void ToggleShootPanel()
        {
            bool open = !shoot.gameObject.activeSelf;
            Close();
            player.CancelShootAimMode();
            if (!open) return;
            var pos = stage.InverseTransformPoint(dock.TransformPoint(new Vector3(dock.rect.center.x, dock.rect.yMax)));
            shoot.anchoredPosition = new Vector2(
                Mathf.Clamp(pos.x - stage.rect.xMin - shoot.rect.width * 0.5f, 8f, 1912f - shoot.rect.width),
                pos.y - stage.rect.yMax + shoot.rect.height + 16f);
            shoot.SetAsLastSibling();
            shoot.gameObject.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            HideSlotTip();
            if (shoot) shoot.gameObject.SetActive(false);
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
            fly.color = data.IsFlying ? new Color32(255, 255, 255, 255) : new Color32(236, 240, 248, 255);
            form1.color = data.FlyForm == 1 ? PaperdollUi.ActiveTint : PaperdollUi.InactiveTint;
            form2.color = data.FlyForm == 2 ? PaperdollUi.ActiveTint : PaperdollUi.InactiveTint;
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
            hint.anchoredPosition = new Vector2(Mathf.Clamp(p.x + 42, 0, 1420) - target.anchoredPosition.x,
                p.y < -1020 ? 60 : -80);
        }
    }
}
