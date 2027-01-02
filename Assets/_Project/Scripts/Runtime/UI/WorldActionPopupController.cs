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
        Button form1Btn, form2Btn;
        TMP_Text notice, hoverTipText;
        Sprite flyUp, flyLand, form1Up, form1Over, form2Up, form2Over;
        bool form1Enabled, form2Enabled;
        readonly List<(Image hl, Image icon)> slotVisuals = new();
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
                    ["btn_form1"] = new[] { 215f, 9f, 92f, 38f },
                    ["btn_form2"] = new[] { 215f, 49f, 92f, 38f },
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
            flyUp = Act("sp_btn_fly");
            flyLand = Act("sp_btn_fly_land") ?? flyUp;
            fly = Ui.Art(shoot, flyUp, rFly[0], rFly[1], rFly[2], rFly[3], false, "BtnFly");
            PaperdollUi.Click(fly, ToggleFlight);
            var flyHover = fly.gameObject.AddComponent<SkillHoverTrigger>();
            flyHover.Enter = () =>
            {
                if (fly) fly.rectTransform.localScale = Vector3.one * 1.04f;
                bool flyingNow = flow?.ActiveSave?.Paperdoll?.IsFlying ?? false;
                ShowSlotTip(flyingNow ? "[1] 点击降落" : "[1] 点击起飞", rFly[0] + rFly[2] * 0.5f, rFly[1] - 32f);
            };
            flyHover.Exit = () =>
            {
                if (fly) fly.rectTransform.localScale = Vector3.one;
                HideSlotTip();
            };

            var rF1 = RectOf("btn_form1", new[] { 216f, 9f, 92f, 38f });
            form1Up = Act("sp_btn_form1_up") ?? Act("sp_btn_form1");
            form1Over = Act("sp_btn_form1_over") ?? form1Up;
            form1 = Ui.Art(shoot, form1Up, rF1[0], rF1[1], rF1[2], rF1[3], false, "BtnForm1");
            form1Btn = PaperdollUi.Click(form1, () => SetForm(1));
            var f1Hover = form1.gameObject.AddComponent<SkillHoverTrigger>();
            f1Hover.Enter = () =>
            {
                if (form1 && form1Enabled) form1.sprite = form1Over;
                ShowSlotTip(BuildFormTip(1), rF1[0] + rF1[2] * 0.5f, rF1[1] - 32f);
            };
            f1Hover.Exit = () =>
            {
                if (form1) form1.sprite = form1Up;
                HideSlotTip();
            };

            var rF2 = RectOf("btn_form2", new[] { 213f, 48f, 95f, 39f });
            form2Up = Act("sp_btn_form2_up") ?? Act("sp_btn_form2");
            form2Over = Act("sp_btn_form2_over") ?? form2Up;
            form2 = Ui.Art(shoot, form2Up, rF2[0], rF2[1], rF2[2], rF2[3], false, "BtnForm2");
            form2Btn = PaperdollUi.Click(form2, () => SetForm(2));
            var f2Hover = form2.gameObject.AddComponent<SkillHoverTrigger>();
            f2Hover.Enter = () =>
            {
                if (form2 && form2Enabled) form2.sprite = form2Over;
                ShowSlotTip(BuildFormTip(2), rF2[0] + rF2[2] * 0.5f, rF2[1] - 32f);
            };
            f2Hover.Exit = () =>
            {
                if (form2) form2.sprite = form2Up;
                HideSlotTip();
            };

            var rClose = RectOf("btn_close", new[] { 329f, 7f, 50f, 49f });
            var closeUp = Act("sp_btn_close_up") ?? Act("sp_btn_close");
            var closeOver = Act("sp_btn_close_over") ?? closeUp;
            Ui.SpriteButton(shoot, "BtnClose", closeUp, closeOver, rClose[0], rClose[1], rClose[2], rClose[3], Close);

            var rPg = RectOf("pg_bar", new[] { 133f, 240f, 113f, 32f });
            var pgText = Ui.Text(shoot, "1/1", rPg[0] + 24f, rPg[1] + 2f, rPg[2] - 48f, rPg[3] - 4f, 17, Color.white, TextAlignmentOptions.Center, true);
            pgText.outlineColor = new Color32(45, 22, 6, 255);
            pgText.outlineWidth = 0.2f;

            var selectMask = Act("select_mask");
            var slotEmpty = Act("slot_empty") ?? selectMask;
            for (int i = 0; i < layout.Slots.Count && i < 10; i++)
            {
                var sr = layout.Slots[i];
                int id = i + 1;
                var card = store.Catalog.ShootCards.Find(c => c.Id == id);
                var slotNode = Node(shoot, "Slot" + id, sr[0], sr[1], sr[2], sr[3]);
                if (card == null)
                {
                    if (slotEmpty != null)
                        Ui.Art(slotNode, slotEmpty, 0f, 0f, sr[2], sr[3], false, "EmptySlot");
                    continue;
                }

                var hitImg = slotNode.gameObject.AddComponent<Image>();
                hitImg.color = Color.clear;
                PaperdollUi.Click(hitImg, () => Aim(id));

                // Official CardView.as rule: filled card fills the entire slot edge-to-edge (ZERO white rim!)
                var icon = Ui.Art(slotNode, Act("card_" + id), 0f, 0f, sr[2], sr[3], false, "CardIcon");
                // Official mcQuickKey bitmap digit/letter (2..9, A, B)
                var qk = Act("qkey_" + card.Key);
                if (qk != null)
                    Ui.Art(slotNode, qk, 1f, 1f, qk.rect.width, qk.rect.height, true, "QuickKey");

                var hl = Ui.Art(slotNode, selectMask, 0f, 0f, sr[2], sr[3], false, "HoverMask");
                hl.color = new Color32(255, 255, 255, 90);
                hl.enabled = false;
                slotVisuals.Add((hl, icon));

                string tipLabel = $"[{card.Key}] {card.Name}";
                var hover = slotNode.gameObject.AddComponent<SkillHoverTrigger>();
                hover.Enter = () =>
                {
                    if (hl) hl.enabled = true;
                    if (icon) icon.rectTransform.localScale = Vector3.one * 1.05f;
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
            float w = Mathf.Clamp(text.Length * 16f + 28f, 120f, 360f);
            float x = Mathf.Clamp(centerX - w * 0.5f, 4f, shoot.rect.width - w - 4f);
            hoverTipBg.rectTransform.anchoredPosition = new Vector2(x, -topY);
            hoverTipBg.rectTransform.sizeDelta = new Vector2(w, 28f);
            hoverTipText.rectTransform.sizeDelta = new Vector2(w - 12f, 28f);
            hoverTipBg.transform.SetAsLastSibling();
            hoverTipBg.gameObject.SetActive(true);
        }

        string BuildFormTip(int targetForm)
        {
            int cur = PaperdollService.GetWearingDualFlyForm(flow?.ActiveSave, player?.Catalog);
            if (cur == 0) return "双形态飞行器专用：凌空飞刃6星 / 凌空飞刃翅膀态";
            if (cur == targetForm) return targetForm == 1 ? "当前形态1：凌空飞刃6星" : "当前形态2：凌空飞刃翅膀态";
            return targetForm == 1 ? "切换为形态1：凌空飞刃6星" : "切换为形态2：凌空飞刃翅膀态";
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

        void ResetVisualStates()
        {
            HideSlotTip();
            if (fly) fly.rectTransform.localScale = Vector3.one;
            if (form1 && form1Up) form1.sprite = form1Up;
            if (form2 && form2Up) form2.sprite = form2Up;
            for (int i = 0; i < slotVisuals.Count; i++)
            {
                var (hl, icon) = slotVisuals[i];
                if (hl) hl.enabled = false;
                if (icon) icon.rectTransform.localScale = Vector3.one;
            }
        }

        public void Close()
        {
            ResetVisualStates();
            if (shoot) shoot.gameObject.SetActive(false);
        }

        void SetForm(int value)
        {
            if (PaperdollService.TrySwitchDualFlyForm(flow.ActiveSave, player.Catalog, value, Ui.Store.Skin, out var msg))
            {
                flow.SaveActive();
                player.RefreshAppearanceFromSave();
                Notify(msg);
                Refresh();
                return;
            }
            Notify(msg);
            Refresh();
        }

        void Refresh()
        {
            var data = flow.ActiveSave.Paperdoll;
            if (fly != null)
            {
                fly.sprite = data.IsFlying ? flyLand : flyUp;
                fly.color = Color.white;
            }
            int dualForm = PaperdollService.GetWearingDualFlyForm(flow.ActiveSave, player.Catalog);
            form1Enabled = dualForm == 2;
            form2Enabled = dualForm == 1;
            var grayTint = new Color32(142, 148, 158, 225);
            if (form1 != null) form1.color = form1Enabled ? PaperdollUi.ActiveTint : grayTint;
            if (form2 != null) form2.color = form2Enabled ? PaperdollUi.ActiveTint : grayTint;
            if (form1Btn != null) form1Btn.interactable = form1Enabled;
            if (form2Btn != null) form2Btn.interactable = form2Enabled;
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
            for (int id = 1; id <= 8; id++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + id)) Aim(id);
            if (Input.GetKeyDown(KeyCode.A)) Aim(9);
            if (Input.GetKeyDown(KeyCode.B)) Aim(10);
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
