using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Motion = Aoqi.Runtime.World.WorldPaperdollView.Motion;
using static Aoqi.Runtime.Collection.CollectionAssetStore;
using static Aoqi.Runtime.UI.PaperdollUi;

namespace Aoqi.Runtime.UI
{
    public sealed class UserCardPanelController : MonoBehaviour
    {
        sealed class TabLayout
        {
            [JsonProperty("x")] public float X = 1818f;
            [JsonProperty("y0")] public float Y0 = 125f;
            [JsonProperty("pitchY")] public float PitchY = 132f;
            [JsonProperty("w")] public float W = 53f;
            [JsonProperty("h")] public float H = 128f;
        }

        sealed class UserCardLayout
        {
            [JsonProperty("avatarAnchor")] public float[] AvatarAnchor = { 634f, 756f };
            [JsonProperty("stageFrame")] public float[] StageFrame = { 32f, 911f, 1827f, 210f };
            [JsonProperty("currencyBar")] public float[] CurrencyBar = { 793f, 16f, 555f, 59f };
            [JsonProperty("goldTextRect")] public float[] GoldTextRect = { 886f, 30f, 165f, 42f };
            [JsonProperty("diamondTextRect")] public float[] DiamondTextRect = { 1174f, 30f, 165f, 42f };
            [JsonProperty("btnClose")] public float[] BtnClose = { 1821f, 15f, 81f, 71f };
            [JsonProperty("btnTakeOff")] public float[] BtnTakeOff = { 1047f, 886f, 68f, 68f };
            [JsonProperty("drawer")] public float[] Drawer = { 1138f, 116f, 659f, 985f };
            [JsonProperty("filterBar")] public float[] FilterBar = { 1173f, 235f, 252f, 39f };
            [JsonProperty("tabs")] public TabLayout Tabs = new();
            [JsonProperty("slotOffSize")] public float[] SlotOffSize = { 161f, 159f };
            [JsonProperty("slotOnSize")] public float[] SlotOnSize = { 173f, 174f };
            [JsonProperty("gridSlots")] public List<float[]> GridSlots = new();
            [JsonProperty("pageBtnL")] public float[] PageBtnL = { 1334f, 992f, 35f, 35f };
            [JsonProperty("pageBtnR")] public float[] PageBtnR = { 1546f, 992f, 34f, 35f };
        }

        static readonly string[] ClothCategories = { "全部", "头部", "服装", "鞋靴", "手持", "翅膀(飞)", "豪车" };
        static readonly string[] MotionNames = { "站立", "行走", "施法", "骑乘", "飞行" };

        readonly WorldPaperdollView.Pose pose = new();
        readonly Image[] layers = new Image[63];

        RectTransform root, frameLayer, coreLayer, optionalLayer;
        RectTransform actor, stageControls, drawerLayer, tabsLayer, dropdownLayer;
        Image qiqi, pet, takeOffBtn;
        TMP_Text stageNameText, goldText, diamondText;

        Sprite spSlotOff, spSlotOn, spCheckOff, spCheckOn, spArrowUp, spArrowOver;
        Sprite spFilterBar, spDropdownBg, spDropdownRowUp, spDropdownRowOver;
        Sprite spTabInfoOff, spTabInfoOn, spTabClothesOff, spTabClothesOn;
        Sprite spTabBlankOff, spTabBlankOn, spTabBagOff, spTabBagOn;

        UserCardLayout layout;
        PaperdollSkinMeta qSkin, pSkin;
        PaperdollUi ui;
        WorldActionPopupController popup;
        WorldPlayerController player;
        WorldMapController maps;
        GameFlowManager flow;
        PetAssetCache cache;

        PlayerSaveProfile Save => flow.ActiveSave;
        PaperdollSaveData Data => Save.Paperdoll;
        PaperdollCatalog Catalog => ui.Store.Catalog;

        int tab;              // 0=信息, 1=服装, 2=坐骑, 3=伙伴, 4=背包
        bool suitMode = true; // 服装页签：true=套装, false=单件
        int clothCategory;    // 0=全部 .. 6=豪车
        bool dropdownOpen;
        int page, direction;
        bool showFriends = true;
        Motion motion;
        float elapsed, previewScale;

        public bool IsOpen => root && root.gameObject.activeSelf;
        public event Action OnClosed;

        internal void Bind(WorldActionPopupController actions, WorldPlayerController controller,
            WorldMapController map, PetAssetCache assets)
        {
            popup = actions;
            ui = actions.Ui;
            player = controller;
            maps = map;
            cache = assets;
            flow = GameFlowManager.EnsureInstance();
            EnsureBound();
        }

        void Awake() => EnsureBound();

        UserCardLayout LoadLayout()
        {
            string raw = ui.Store.ReadText("ui/usercard/usercard_layout.json");
            if (!string.IsNullOrEmpty(raw))
            {
                try
                {
                    var parsed = JsonConvert.DeserializeObject<UserCardLayout>(raw);
                    if (parsed != null && parsed.GridSlots != null && parsed.GridSlots.Count >= 12) return parsed;
                }
                catch { }
            }
            var def = new UserCardLayout();
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 3; c++)
                    def.GridSlots.Add(new[] { 1180f + c * 193.5f, 297f + r * 171.3f, 161f, 159f });
            return def;
        }

        Sprite Skin(string key, Vector4? border = null) => ui.Store.Slice("ui/usercard/" + key + ".png", border: border);

        void EnsureBound()
        {
            if (ui == null || root) return;
            layout = LoadLayout();

            // Cache all official usercard_skin_1 sprites (100% Flash SWF, zero hand-drawn chrome)
            spSlotOff = Skin("slot_off");
            spSlotOn = Skin("slot_on");
            spCheckOff = Skin("checkbox_off");
            spCheckOn = Skin("checkbox_on");
            spArrowUp = Skin("btn_arrow_up");
            spArrowOver = Skin("btn_arrow_over") ?? spArrowUp;
            spFilterBar = Skin("filter_bar");
            spDropdownBg = Skin("dropdown_bg", new Vector4(8, 8, 8, 8));
            spDropdownRowUp = Skin("dropdown_row_up");
            spDropdownRowOver = Skin("dropdown_row_over") ?? spDropdownRowUp;

            spTabInfoOff = Skin("tab_info_off");
            spTabInfoOn = Skin("tab_info_on");
            spTabClothesOff = Skin("tab_clothes_off");
            spTabClothesOn = Skin("tab_clothes_on");
            spTabBlankOff = Skin("tab_blank_off");
            spTabBlankOn = Skin("tab_blank_on");
            spTabBagOff = Skin("tab_bag_off");
            spTabBagOn = Skin("tab_bag_on");

            // 3-layer subtraction hierarchy: 01_Frame_Static / 02_Core_Classic / 03_Modern_Optional
            root = Node(transform, "UserCardPanel", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);
            frameLayer = Node(root, "01_Frame_Static", 0, 0, 1920, 1120);
            coreLayer = Node(root, "02_Core_Classic", 0, 0, 1920, 1120);
            optionalLayer = Node(root, "03_Modern_Optional", 0, 0, 1920, 1120);

            // 01_Frame_Static: Full official 1920x1120 Avatar_1 stage + bottom nameplate capsule + currency pills + frosted drawer
            var bg = ui.Art(frameLayer, Skin("stage_bg"), 0, 0, 1920, 1120, false, "StageBg");
            bg.raycastTarget = true;

            var sf = layout.StageFrame;
            ui.Art(frameLayer, Skin("stage_frame"), sf[0], sf[1], sf[2], sf[3], false, "StageFrame");

            var cb = layout.CurrencyBar;
            ui.Art(frameLayer, Skin("currency_bar"), cb[0], cb[1], cb[2], cb[3], false, "CurrencyBar");

            var dr = layout.Drawer;
            ui.Art(frameLayer, Skin("drawer_frame"), dr[0], dr[1], dr[2], dr[3], false, "DrawerFrame");

            // 02_Core_Classic: Live character preview anchored at official avatarContainer (634, 756)
            actor = Node(coreLayer, "AvatarPreview", layout.AvatarAnchor[0], layout.AvatarAnchor[1], 0, 0);
            pet = CreateAvatarLayer("FollowPet");
            for (int i = 62; i >= 0; i--) layers[i] = CreateAvatarLayer($"Part_{i:D2}");
            qiqi = CreateAvatarLayer("Qiqi");

            // Top Gold & Diamond readouts directly inside official ChangeNamePen_1 pills
            var gr = layout.GoldTextRect;
            goldText = ui.Text(coreLayer, "0", gr[0], gr[1], gr[2], gr[3], 24, Color.white, TextAlignmentOptions.Left, true);
            goldText.outlineColor = new Color32(15, 25, 42, 220);
            goldText.outlineWidth = 0.22f;

            var dmr = layout.DiamondTextRect;
            diamondText = ui.Text(coreLayer, "0", dmr[0], dmr[1], dmr[2], dmr[3], 24, Color.white, TextAlignmentOptions.Left, true);
            diamondText.outlineColor = new Color32(15, 25, 42, 220);
            diamondText.outlineWidth = 0.22f;

            // Player nickname centered inside the official mcNameBg bottom blue capsule
            stageNameText = ui.Text(coreLayer, "", 384f, 958f, 500f, 50f, 32, Color.white, TextAlignmentOptions.Center, true);
            stageNameText.outlineColor = new Color32(10, 42, 92, 230);
            stageNameText.outlineWidth = 0.24f;

            // Official Close button (BTN#993 UP/OVER)
            var cl = layout.BtnClose;
            ui.SpriteButton(coreLayer, "BtnClose", Skin("btn_close_up"), Skin("btn_close_over"),
                cl[0], cl[1], cl[2], cl[3], Close);

            // Official One-Click TakeOff button (BTN#487 UP/OVER, shown only on 服装 tab!)
            var to = layout.BtnTakeOff;
            takeOffBtn = ui.SpriteButton(coreLayer, "BtnTakeOff", Skin("btn_takeoff_up"), Skin("btn_takeoff_over"),
                to[0], to[1], to[2], to[3], HandleOneKeyTakeOff);

            // Left/Right official rotation chevrons flanking the runway pedestal
            ui.SpriteButton(optionalLayer, "TurnLeft", spArrowUp, spArrowOver, 252f, 706f, 40f, 40f,
                () => { direction = (direction + 3) % 4; Animate(); });
            ui.SpriteButton(optionalLayer, "TurnRight", spArrowUp, spArrowOver, 976f, 706f, 40f, 40f,
                () => { direction = (direction + 1) % 4; Animate(); }, flipX: true);
        }

        Image CreateAvatarLayer(string id)
        {
            var img = Node(actor, id, 0, 0, 0, 0).gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.enabled = false;
            return img;
        }

        public void Open()
        {
            EnsureBound();
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            tab = page = direction = 0;
            dropdownOpen = false;
            SyncMotion();
            RefreshHeader();
            DrawPage();
        }

        public void Close()
        {
            if (!IsOpen) return;
            CloseDropdown();
            root.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        void Commit()
        {
            flow.SaveActive();
            player.RefreshAppearanceFromSave();
            RefreshHeader();
            SyncMotion();
            DrawPage();
        }

        void RefreshHeader()
        {
            if (goldText) goldText.text = $"{Save.Gold:N0}";
            if (diamondText) diamondText.text = $"{Save.GetCurrency(CurrencyIds.Diamond):N0}";
            if (stageNameText) stageNameText.text = Save.PlayerName;
        }

        void HandleOneKeyTakeOff()
        {
            if (PaperdollService.UnequipAllClothes(Save))
            {
                popup.Notify("已一键脱下当前装扮。");
                Commit();
            }
            else
            {
                popup.Notify("当前已是素体状态。");
            }
        }

        void SyncMotion() => Preview(Data.IsFlying ? Motion.Fly : Data.ActiveMountSkinId > 0 ? Motion.Ride : Motion.Stand);

        void Preview(Motion next)
        {
            motion = next;
            elapsed = 0f;
            int mount = Data.ActiveMountSkinId;
            if (mount == 0) mount = Data.UnlockedMountSkinIds.FirstOrDefault();
            if (mount == 0 && Catalog.V1Mounts.Count > 0) mount = Catalog.V1Mounts[0].SkinId;
            pose.Compose(ui.Store, new PaperdollSaveData
            {
                EquippedClothIds = Data.EquippedClothIds,
                ActiveMountSkinId = motion == Motion.Ride ? mount : 0
            });
            previewScale = 3.5f;
            foreach (int id in Data.EquippedClothIds) FitSkin(id);
            if (motion == Motion.Ride && mount > 0) FitSkin(mount);

            qSkin = showFriends && Data.QiqiFollowing ? ui.Store.Skin(Data.ActiveQiqiId) : null;
            var owned = Save.FindPet(Data.FollowPetInstanceId);
            var def = owned == null ? null : Catalog.FollowPets.Find(f => f.UnitId == owned.UnitId)
                ?? Catalog.FollowPets.Find(f => f.OfficialPetId == owned.UnitId);
            pSkin = showFriends && def != null ? ui.Store.Skin(def.SkinId) : null;
            DrawStageControls();
            Animate();
        }

        void FitSkin(int id)
        {
            var skin = ui.Store.Skin(id);
            if (skin == null) return;
            float invScale = 1f / Mathf.Max(1, skin.Scale);
            foreach (var part in skin.Parts)
            for (int side = 0; side < 2; side++)
            {
                int row = (int)motion * 2 + side;
                if (row >= part.Rows.Length) row = part.Rows.Length == 1 ? 0 : side;
                foreach (var cell in part.Rows[row])
                {
                    if (cell == null) continue;
                    float w1x = cell[2] * invScale;
                    float h1x = cell[3] * invScale;
                    float halfWidth = Mathf.Max(-cell[4], cell[4] + w1x);
                    float height = -cell[5] + (motion == Motion.Fly ? 27 : 0);
                    previewScale = Mathf.Min(previewScale, 390f / Mathf.Max(1f, halfWidth));
                    previewScale = Mathf.Min(previewScale, 520f / Mathf.Max(1f, height));
                    previewScale = Mathf.Min(previewScale, 150f / Mathf.Max(1f, cell[5] + h1x));
                }
            }
        }

        void Update()
        {
            if (!IsOpen) return;
            elapsed += Time.unscaledDeltaTime;
            Animate();
        }

        static void Place(Image img, Sprite sprite, Vector3 offset)
        {
            img.enabled = sprite != null;
            if (!sprite) return;
            if (img.sprite != sprite)
            {
                img.sprite = sprite;
                img.rectTransform.sizeDelta = sprite.rect.size * (100f / Mathf.Max(1f, sprite.pixelsPerUnit));
            }
            img.rectTransform.anchoredPosition = offset * 100f;
        }

        void Animate()
        {
            bool back = direction >= 2;
            actor.localScale = new Vector3(direction % 2 == 1 ? -previewScale : previewScale, previewScale, 1f);
            int frame = (int)(elapsed * (motion switch { Motion.Stand => 6, Motion.Walk or Motion.Shoot => 10, _ => 8 }));
            float lift = motion == Motion.Fly ? .22f + .045f * Mathf.Sin(Time.time * 4f) : 0f;
            for (int i = 62; i >= 0; i--)
            {
                var sprite = pose.Sample(i, motion, back, frame, out var offset);
                if (!pose.IsShadow(i)) offset.y += lift;
                Place(layers[i], sprite, offset);
            }
            void Friend(Image img, PaperdollSkinMeta skin, float x, float y, int col)
            {
                if (skin == null || skin.Parts.Length == 0) { img.enabled = false; return; }
                var sprite = ui.Store.Cell(skin, skin.Parts[0], back ? 1 : 0, col, out var offset);
                Place(img, sprite, offset + new Vector3(x, y));
            }
            int step = (int)(elapsed * 8);
            Friend(qiqi, qSkin, .82f, .07f * Mathf.Sin(Time.time * 3f), step % 4);
            Friend(pet, pSkin, -.82f, -.08f, motion == Motion.Walk ? step % 4 : 4 + step % 2);
        }

        RectTransform Replace(RectTransform parent, RectTransform old, string name, float x, float y, float w, float h)
        {
            if (old) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            return Node(parent, name, x, y, w, h);
        }

        // Sleek minimal dark-glass bar tucked at the very bottom left so the official scenic runway stays unobstructed
        void DrawStageControls()
        {
            stageControls = Replace(optionalLayer, stageControls, "StageControls", 92f, 1046f, 960f, 48f);
            ui.Plate(stageControls, "BarBg", 0, 0, 960, 48, new Color32(255, 255, 255, 210));

            for (int i = 0; i < MotionNames.Length; i++)
            {
                var m = (Motion)i;
                bool active = motion == m;
                float x = 14f + i * 94f;
                var pill = ui.Plate(stageControls, "M_" + MotionNames[i], x, 6f, 86f, 36f,
                    active ? new Color32(0, 110, 235, 255) : new Color32(255, 255, 255, 70), true);
                if (active) pill.sprite = null;
                ui.Text(pill.transform, MotionNames[i], 0, 0, 86, 36, 20, Color.white, TextAlignmentOptions.Center, active);
                Click(pill, () => Preview(m));
            }

            var flyBtn = ui.Plate(stageControls, "ToggleFly", 500f, 6f, 98f, 36f,
                Data.IsFlying ? AccentBlue : new Color32(255, 255, 255, 90), true);
            if (Data.IsFlying) flyBtn.sprite = null;
            ui.Text(flyBtn.transform, Data.IsFlying ? "降落" : "起飞", 0, 0, 98, 36, 20, Color.white, TextAlignmentOptions.Center, true);
            Click(flyBtn, () => { if (popup.ToggleFlying()) { RefreshHeader(); SyncMotion(); DrawPage(); } });

            var unmountBtn = ui.Plate(stageControls, "Unmount", 608f, 6f, 98f, 36f,
                Data.ActiveMountSkinId > 0 ? new Color32(34, 152, 208, 255) : new Color32(255, 255, 255, 55), true);
            if (Data.ActiveMountSkinId > 0) unmountBtn.sprite = null;
            ui.Text(unmountBtn.transform, "下坐骑", 0, 0, 98, 36, 20,
                Data.ActiveMountSkinId > 0 ? Color.white : new Color32(190, 202, 218, 200), TextAlignmentOptions.Center, true);
            Click(unmountBtn, () => Mount(0));

            // Official checkbox toggle for Qiqi + FollowPet preview
            var chkHit = Node(stageControls, "PreviewFriends", 726f, 6f, 220f, 36f).gameObject.AddComponent<Image>();
            chkHit.color = Color.clear;
            ui.Art(chkHit.transform, showFriends ? spCheckOn : spCheckOff, 4f, 4f, 28f, 28f, true, "Chk");
            ui.Text(chkHit.transform, "预览奇奇 / 跟随宠", 38f, 0f, 178f, 36f, 20, Color.white, TextAlignmentOptions.Left, false);
            Click(chkHit, () => { showFriends = !showFriends; Preview(motion); });
        }

        void Mount(int id)
        {
            if (player.TryToggleMount(id, out var msg))
            {
                player.RefreshAppearanceFromSave();
                RefreshHeader();
                SyncMotion();
                DrawPage();
            }
            else popup.Notify(msg);
        }

        void CloseDropdown()
        {
            dropdownOpen = false;
            if (dropdownLayer) { dropdownLayer.gameObject.SetActive(false); Destroy(dropdownLayer.gameObject); dropdownLayer = null; }
        }

        void DrawTabs()
        {
            tabsLayer = Replace(coreLayer, tabsLayer, "RightTabs", 0, 0, 1920, 1120);
            var tl = layout.Tabs;
            var specs = new (Sprite off, Sprite on, string verticalText)[]
            {
                (spTabInfoOff, spTabInfoOn, null),
                (spTabClothesOff, spTabClothesOn, null),
                (spTabBlankOff, spTabBlankOn, "坐\n骑"),
                (spTabBlankOff, spTabBlankOn, "伙\n伴"),
                (spTabBagOff, spTabBagOn, null),
            };
            for (int i = 0; i < specs.Length; i++)
            {
                int idx = i;
                bool active = tab == i;
                var sp = active ? specs[i].on : specs[i].off;
                var img = ui.Art(tabsLayer, sp, tl.X, tl.Y0 + i * tl.PitchY, tl.W, tl.H, false, "Tab_" + i);
                Click(img, () =>
                {
                    if (tab == idx) return;
                    tab = idx;
                    page = 0;
                    CloseDropdown();
                    DrawPage();
                });
                if (!string.IsNullOrEmpty(specs[i].verticalText))
                {
                    var lbl = ui.Text(img.transform, specs[i].verticalText, 4f, 14f, tl.W - 8f, tl.H - 28f,
                        25, Color.white, TextAlignmentOptions.Center, true);
                    lbl.enableWordWrapping = true;
                    lbl.lineSpacing = -8f;
                }
            }
        }

        void DrawPage()
        {
            CloseDropdown();
            RefreshHeader();
            if (takeOffBtn) takeOffBtn.gameObject.SetActive(tab == 1);
            DrawTabs();

            drawerLayer = Replace(coreLayer, drawerLayer, "DrawerContent", 0, 0, 1920, 1120);
            switch (tab)
            {
                case 0: DrawInfoTab(); break;
                case 1: DrawClothesTab(); break;
                case 2: DrawMountsTab(); break;
                case 3: DrawCompanionsTab(); break;
                case 4: DrawBagTab(); break;
            }
        }

        void DrawDrawerTitle(string title, string subtitle = null)
        {
            ui.Text(drawerLayer, title, 1172f, 142f, 280f, 44f, 30, InkDark, TextAlignmentOptions.Left, true);
            if (!string.IsNullOrEmpty(subtitle))
                ui.Text(drawerLayer, subtitle, 1440f, 146f, 326f, 38f, 22, InkMuted, TextAlignmentOptions.Right, false);
        }

        void DrawInfoTab()
        {
            DrawDrawerTitle("个人档案", Save.Gender == 1 ? "经典少女魔模" : "经典少年魔模");

            // Nickname bar framed in official hairline filter_bar.png + sleek royal-blue confirm button
            ui.Text(drawerLayer, "昵称", 1172f, 206f, 70f, 44f, 24, InkMuted, TextAlignmentOptions.Left, true);
            var box = ui.Art(drawerLayer, spFilterBar, 1244f, 204f, 360f, 46f, false, "NameInput");
            box.raycastTarget = true;
            box.gameObject.SetActive(false);
            var text = ui.Text(box.transform, "", 14f, 2f, 332f, 42f, 24, InkDark, TextAlignmentOptions.Left, true);
            var input = box.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = box.rectTransform;
            input.textComponent = text;
            input.characterLimit = 12;
            input.richText = false;
            input.text = Save.PlayerName;
            box.gameObject.SetActive(true);

            var confirmBtn = ui.Plate(drawerLayer, "ConfirmName", 1618f, 204f, 148f, 46f, AccentBlue, true);
            confirmBtn.sprite = null;
            ui.Text(confirmBtn.transform, "确认改名", 0, 0, 148, 46, 22, Color.white, TextAlignmentOptions.Center, true);
            Click(confirmBtn, () =>
            {
                string nextName = input.text.Trim();
                if (nextName.Length == 0 || nextName.Contains('<')) { popup.Notify("请输入有效昵称。"); return; }
                Save.PlayerName = nextName;
                player.ApplyCharacter(nextName, Save.Gender);
                Commit();
            });

            // Clean frosted info cards (harmonizing with spSkin frosted glass)
            void InfoRow(float y, string k1, string v1, string k2, string v2)
            {
                void Card(float x, string k, string v)
                {
                    var card = Node(drawerLayer, "Card_" + k, x, y, 290f, 78f).gameObject.AddComponent<Image>();
                    card.color = new Color32(255, 255, 255, 195);
                    card.raycastTarget = false;
                    ui.Text(card.transform, k, 16f, 8f, 258f, 26f, 18, InkMuted, TextAlignmentOptions.Left, false);
                    ui.Text(card.transform, v, 16f, 36f, 258f, 34f, 24, InkDark, TextAlignmentOptions.Left, true);
                }
                Card(1172f, k1, v1);
                Card(1476f, k2, v2);
            }

            InfoRow(272f, "角色性别", Save.Gender == 1 ? "女" : "男", "所在场景", maps.CurrentMap?.Name ?? Save.CurrentMapId);
            InfoRow(362f, "已解锁装扮", $"{Data.UnlockedClothIds.Count} 件", "经典坐骑", $"{Data.UnlockedMountSkinIds.Count} / {Catalog.V1Mounts.Count}");
            InfoRow(452f, "图鉴收集", $"{Save.CollectedUnitIds.Count} 只", "身边奇奇", Data.QiqiFollowing ? "跟随中" : "已隐藏");

            ui.Text(drawerLayer, "当前出战精灵", 1172f, 554f, 300f, 40f, 26, InkDark, TextAlignmentOptions.Left, true);

            // 5 official slot_off cells (3 top + 2 bottom centered)
            var teamPos = new (float x, float y)[]
            {
                (1180f, 608f), (1373f, 608f), (1567f, 608f),
                (1276f, 792f), (1470f, 792f),
            };
            for (int i = 0; i < 5; i++)
            {
                var unit = Save.FindPet(Save.Tactics.SlotPetInstanceIds[i]);
                var (tx, ty) = teamPos[i];
                var slot = ui.Art(drawerLayer, spSlotOff, tx, ty, 161f, 159f, false, "TeamSlot_" + i);
                if (unit != null)
                {
                    ui.Art(slot.transform, cache.GetAvatar(unit.UnitId), 26f, 12f, 108f, 102f, true, "Avatar");
                    DrawSlotCaption(slot.transform, 161f, 159f, PetAssetCache.GetPetName(unit), $"Lv.{unit.Level}", false);
                }
                else
                {
                    ui.Text(slot.transform, "空位", 10f, 114f, 141f, 32f, 20, InkMuted, TextAlignmentOptions.Center, false);
                }
            }
        }

        void DrawSlotCaption(Transform slotRoot, float w, float h, string title, string sub, bool highlighted, bool locked = false)
        {
            var band = Node(slotRoot, "CapBg", 6f, h - 46f, w - 12f, 40f).gameObject.AddComponent<Image>();
            band.color = highlighted ? new Color32(0, 81, 192, 224) : locked ? new Color32(42, 48, 58, 175) : new Color32(255, 255, 255, 218);
            band.raycastTarget = false;
            var tc = highlighted || locked ? Color.white : InkDark;
            var sc = highlighted ? new Color32(190, 240, 255, 255) : locked ? new Color32(210, 218, 230, 220) : InkMuted;
            if (string.IsNullOrEmpty(sub))
            {
                ui.Text(band.transform, title, 4f, 4f, w - 20f, 32f, 19, tc, TextAlignmentOptions.Center, true);
            }
            else
            {
                ui.Text(band.transform, title, 4f, 1f, w - 20f, 20f, 17, tc, TextAlignmentOptions.Center, true);
                ui.Text(band.transform, sub, 4f, 20f, w - 20f, 18f, 14, sc, TextAlignmentOptions.Center, false);
            }
        }

        void DrawOfficialSlot(float x, float y, float w, float h, string name, string sub, Sprite icon,
            bool active, bool locked, Action onClick)
        {
            float sw = layout.SlotOffSize[0], sh = layout.SlotOffSize[1];
            float scaleX = w / sw, scaleY = h / sh;
            float onW = layout.SlotOnSize[0] * scaleX, onH = layout.SlotOnSize[1] * scaleY;
            float dx = active ? (onW - w) * 0.5f : 0f;
            float dy = active ? (onH - h) * 0.5f : 0f;

            var bg = ui.Art(drawerLayer, active ? spSlotOn : spSlotOff, x - dx, y - dy, active ? onW : w, active ? onH : h, false, "Slot_" + name);
            var content = Node(bg.transform, "Inner", dx, dy, w, h);

            if (icon != null)
            {
                var pic = ui.Art(content, icon, 14f, 10f, w - 28f, h - 60f, true, "Thumb");
                if (locked) pic.color = new Color32(130, 136, 146, 215);
            }

            DrawSlotCaption(content, w, h, name, sub, active, locked);

            if (onClick != null)
            {
                var hit = Node(content, "Hit", 0, 0, w, h).gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                Click(hit, onClick);
                var hover = hit.gameObject.AddComponent<SkillHoverTrigger>();
                hover.Enter = () => { if (bg) bg.rectTransform.localScale = Vector3.one * 1.03f; };
                hover.Exit = () => { if (bg) bg.rectTransform.localScale = Vector3.one; };
            }
        }

        void DrawPagination(int totalCount, int perPage)
        {
            int pages = Mathf.Max(1, (totalCount + perPage - 1) / perPage);
            page = Mathf.Clamp(page, 0, pages - 1);

            var bl = layout.PageBtnL;
            var br = layout.PageBtnR;

            var leftBtn = ui.SpriteButton(drawerLayer, "PagePrev", spArrowUp, spArrowOver, bl[0], bl[1], bl[2], bl[3],
                () => { if (page > 0) { page--; DrawPage(); } });
            leftBtn.color = page > 0 ? Color.white : new Color32(255, 255, 255, 95);

            var rightBtn = ui.SpriteButton(drawerLayer, "PageNext", spArrowUp, spArrowOver, br[0], br[1], br[2], br[3],
                () => { if (page + 1 < pages) { page++; DrawPage(); } }, flipX: true);
            rightBtn.color = page + 1 < pages ? Color.white : new Color32(255, 255, 255, 95);

            float textX = bl[0] + bl[2] + 8f;
            float textW = Mathf.Max(60f, br[0] - textX - 8f);
            ui.Text(drawerLayer, $"{page + 1} / {pages}", textX, bl[1] - 2f, textW, bl[3] + 4f,
                24, InkDark, TextAlignmentOptions.Center, true);
        }

        Sprite Thumb(int id, int row = 0)
        {
            var skin = ui.Store.Skin(id);
            if (skin == null) return null;
            Sprite largest = null;
            foreach (var part in skin.Parts)
            {
                var sprite = ui.Store.Cell(skin, part, row, 0, out _);
                if (sprite && (!largest || sprite.rect.size.sqrMagnitude > largest.rect.size.sqrMagnitude)) largest = sprite;
            }
            return largest;
        }

        void DrawClothesTab()
        {
            DrawDrawerTitle("经典服装", $"已解锁 {Data.UnlockedClothIds.Count} 件");

            // Exact official filter_bar (SPR#1069) + real popup dropdown + official mcSelectBox_0/1 checkboxes!
            var fb = layout.FilterBar;
            var filterBtn = ui.Art(drawerLayer, spFilterBar, fb[0], fb[1], fb[2], fb[3], false, "FilterBar");
            filterBtn.color = suitMode ? new Color32(225, 232, 240, 195) : Color.white;
            ui.Text(filterBtn.transform, suitMode ? "按部位筛选" : ClothCategories[clothCategory],
                14f, 0f, fb[2] - 46f, fb[3], 21, suitMode ? InkMuted : InkDark, TextAlignmentOptions.Left, true);
            Click(filterBtn, ToggleFilterDropdown);

            void ModeCheckbox(float x, string label, bool checkedState, Action onSelect)
            {
                var hit = Node(drawerLayer, "Mode_" + label, x, fb[1] + 2f, 118f, 36f).gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                ui.Art(hit.transform, checkedState ? spCheckOn : spCheckOff, 0f, 2f, 32f, 32f, true, "Box");
                ui.Text(hit.transform, label, 40f, 0f, 76f, 36f, 22, InkDark, TextAlignmentOptions.Left, checkedState);
                Click(hit, onSelect);
            }

            ModeCheckbox(1450f, "套装", suitMode, () => { if (!suitMode) { suitMode = true; page = 0; DrawPage(); } });
            ModeCheckbox(1588f, "单件", !suitMode, () => { if (suitMode) { suitMode = false; page = 0; DrawPage(); } });

            if (suitMode)
            {
                var list = Catalog.Suits
                    .OrderByDescending(s => s.ItemIds.All(Data.UnlockedClothIds.Contains))
                    .ToList();
                DrawPagination(list.Count, 12);
                for (int i = 0; i < 12 && page * 12 + i < list.Count; i++)
                {
                    var s = list[page * 12 + i];
                    var gr = layout.GridSlots[i];
                    bool unlocked = s.ItemIds.All(Data.UnlockedClothIds.Contains);
                    bool worn = s.ItemIds.All(Data.EquippedClothIds.Contains);
                    DrawOfficialSlot(gr[0], gr[1], gr[2], gr[3], s.Name,
                        worn ? "已穿戴" : unlocked ? "点击穿戴" : "暂未获取",
                        Thumb(s.ItemIds[0]), worn, !unlocked,
                        unlocked ? () => { if (PaperdollService.EquipSuit(Save, Catalog, s.SuitId)) Commit(); } : null);
                }
                return;
            }

            bool Matches(PaperdollItemDef item) => clothCategory switch
            {
                1 => item.AvatarTypeName.StartsWith("头"),
                2 => item.AvatarTypeName is "服装" or "披风",
                3 => item.AvatarTypeName == "鞋靴",
                4 => item.AvatarTypeName.Contains("手持"),
                5 => item.CanFly,
                6 => item.Cat == "car",
                _ => true
            };

            var items = Catalog.Items
                .Where(i => !i.IsBase && Matches(i))
                .OrderByDescending(i => Data.EquippedClothIds.Contains(i.Id))
                .ThenByDescending(i => Data.UnlockedClothIds.Contains(i.Id))
                .ToList();
            DrawPagination(items.Count, 12);
            for (int i = 0; i < 12 && page * 12 + i < items.Count; i++)
            {
                var item = items[page * 12 + i];
                var gr = layout.GridSlots[i];
                bool unlocked = Data.UnlockedClothIds.Contains(item.Id);
                bool worn = Data.EquippedClothIds.Contains(item.Id);
                DrawOfficialSlot(gr[0], gr[1], gr[2], gr[3], item.Name,
                    worn ? "已穿戴" : unlocked ? item.AvatarTypeName : "暂未获取",
                    Thumb(item.Id), worn, !unlocked,
                    unlocked ? () => { if (PaperdollService.ToggleEquipCloth(Save, Catalog, item.Id)) Commit(); } : null);
            }
        }

        void ToggleFilterDropdown()
        {
            if (dropdownOpen) { CloseDropdown(); return; }
            dropdownOpen = true;
            var fb = layout.FilterBar;
            dropdownLayer = Node(coreLayer, "FilterDropdownOverlay", 0, 0, 1920, 1120);

            // Full-stage invisible blocker to dismiss dropdown on outside click
            var blocker = Node(dropdownLayer, "Blocker", 0, 0, 1920, 1120).gameObject.AddComponent<Image>();
            blocker.color = Color.clear;
            Click(blocker, CloseDropdown);

            float rowH = 42f;
            float panelH = ClothCategories.Length * rowH + 14f;
            var bg = ui.Art(dropdownLayer, spDropdownBg, fb[0], fb[1] + fb[3] + 2f, fb[2], panelH, false, "DropdownBg");
            if (bg.sprite != null) bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            for (int i = 0; i < ClothCategories.Length; i++)
            {
                int idx = i;
                bool sel = !suitMode && clothCategory == i;
                var row = ui.SpriteButton(bg.transform, "Cat_" + i,
                    sel ? spDropdownRowOver : spDropdownRowUp, spDropdownRowOver,
                    6f, 7f + i * rowH, fb[2] - 12f, rowH - 2f,
                    () =>
                    {
                        suitMode = false;
                        clothCategory = idx;
                        page = 0;
                        DrawPage();
                    });
                ui.Text(row.transform, ClothCategories[i], 14f, 0f, fb[2] - 40f, rowH - 2f,
                    21, sel ? AccentCyan : Color.white, TextAlignmentOptions.Left, sel);
            }
        }

        void DrawMountsTab()
        {
            DrawDrawerTitle("经典坐骑", $"已解锁 {Data.UnlockedMountSkinIds.Count} / {Catalog.V1Mounts.Count}");
            if (Data.ActiveMountSkinId > 0)
            {
                var offBtn = ui.Plate(drawerLayer, "BtnUnmountTop", 1598f, 224f, 152f, 42f, AccentBlue, true);
                offBtn.sprite = null;
                ui.Text(offBtn.transform, "解除骑乘", 0, 0, 152, 42, 20, Color.white, TextAlignmentOptions.Center, true);
                Click(offBtn, () => Mount(0));
            }

            var list = Catalog.V1Mounts
                .OrderByDescending(m => Data.ActiveMountSkinId == m.SkinId)
                .ThenByDescending(m => Data.UnlockedMountSkinIds.Contains(m.SkinId))
                .ToList();
            DrawPagination(list.Count, 12);
            for (int i = 0; i < 12 && page * 12 + i < list.Count; i++)
            {
                var m = list[page * 12 + i];
                var gr = layout.GridSlots[i];
                bool riding = Data.ActiveMountSkinId == m.SkinId;
                bool unlocked = Data.UnlockedMountSkinIds.Contains(m.SkinId);
                DrawOfficialSlot(gr[0], gr[1], gr[2], gr[3], m.Name,
                    riding ? "骑乘中 · 下马" : unlocked ? "点击骑乘" : m.AutoUnlockByPet ? "收服对应精灵解锁" : "暂未获取",
                    Thumb(m.SkinId, 6), riding, !unlocked,
                    unlocked ? () => Mount(m.SkinId) : null);
            }
        }

        void DrawCompanionsTab()
        {
            DrawDrawerTitle("身边伙伴");

            // Qiqi follow checkbox toggle (official checkbox_off/on.png)
            var qHit = Node(drawerLayer, "ToggleQiqi", 1564f, 146f, 200f, 38f).gameObject.AddComponent<Image>();
            qHit.color = Color.clear;
            ui.Art(qHit.transform, Data.QiqiFollowing ? spCheckOn : spCheckOff, 0f, 3f, 32f, 32f, true, "Box");
            ui.Text(qHit.transform, Data.QiqiFollowing ? "奇奇跟随中" : "开启奇奇跟随",
                40f, 0f, 160f, 38f, 21, InkDark, TextAlignmentOptions.Left, Data.QiqiFollowing);
            Click(qHit, () =>
            {
                Data.QiqiInitialized = true;
                Data.QiqiFollowing = !Data.QiqiFollowing;
                Commit();
            });

            // 5x2 compact official slot grid for all 10 Qiqi forms
            for (int i = 0; i < Catalog.QiqiForms.Count && i < 10; i++)
            {
                var q = Catalog.QiqiForms[i];
                bool selected = Data.ActiveQiqiId == q.Id;
                bool unlocked = Data.UnlockedQiqiIds.Contains(q.Id);
                float x = 1170f + (i % 5) * 120f;
                float y = 198f + (i / 5) * 122f;
                DrawOfficialSlot(x, y, 114f, 112f, q.Name,
                    selected ? "已选用" : unlocked ? "切换" : "未解锁",
                    Thumb(q.Id), selected, !unlocked,
                    unlocked ? () =>
                    {
                        Data.ActiveQiqiId = q.Id;
                        Data.QiqiInitialized = Data.QiqiFollowing = true;
                        Commit();
                    } : null);
            }

            // Bottom section: Owned Follow Pets (2x3 = 6 official full-size slots/page + official pagination)
            ui.Text(drawerLayer, "大世界跟随精灵", 1172f, 464f, 320f, 40f, 26, InkDark, TextAlignmentOptions.Left, true);
            var pets = Save.OwnedPets
                .Where(p => p.StorageZone != PetStorageZone.Released)
                .OrderByDescending(p => Data.FollowPetInstanceId == p.InstanceId)
                .ThenByDescending(p => p.Level)
                .ToList();
            DrawPagination(pets.Count, 6);
            if (pets.Count == 0)
            {
                ui.Text(drawerLayer, "暂无可跟随的精灵", 1172f, 680f, 590f, 48f, 24, InkMuted, TextAlignmentOptions.Center, false);
                return;
            }
            for (int i = 0; i < 6 && page * 6 + i < pets.Count; i++)
            {
                var p = pets[page * 6 + i];
                bool following = Data.FollowPetInstanceId == p.InstanceId;
                float x = 1180f + (i % 3) * 193.5f;
                float y = 524f + (i / 3) * 196f;
                DrawOfficialSlot(x, y, 161f, 159f, PetAssetCache.GetPetName(p),
                    following ? $"Lv.{p.Level} · 跟随中" : $"Lv.{p.Level} · 设为跟随",
                    cache.GetAvatar(p.UnitId), following, false,
                    () => { if (PaperdollService.TryToggleFollowPet(Save, Catalog, p.InstanceId, out _)) Commit(); });
            }
        }

        Sprite ResolveBagItemIcon(string assetKey)
        {
            if (cache == null || string.IsNullOrEmpty(assetKey)) return null;
            return cache.LoadExternalSprite($"ui/cultivation_v1/item_{assetKey}.png")
                ?? cache.LoadExternalSprite($"ui/itemshop/icons/{assetKey}.png")
                ?? cache.LoadExternalSprite($"ui/reward_modal/items/{assetKey}.png");
        }

        void DrawBagTab()
        {
            var items = new List<(string name, int count, Sprite icon)>();
            foreach (var pair in Save.ItemInventory.OrderBy(p => p.Key))
            {
                if (pair.Value <= 0) continue;
                string name = flow.Cultivation.Items.TryGetValue(pair.Key, out var item) ? item.Name :
                    pair.Key == 1098 ? "潜能果" : ItemShopService.Catalog.TryGetValue(pair.Key.ToString(), out var def)
                        ? def.Name : $"道具 #{pair.Key}";
                items.Add((name, pair.Value, ResolveBagItemIcon(pair.Key.ToString())));
            }
            void Named(string key, string name)
            {
                int amount = Save.GetItemCount(key);
                if (amount > 0) items.Add((name, amount, ResolveBagItemIcon(key)));
            }
            Named("exp", "经验果");
            Named(CultivationEconomyV1.StableFruit, "稳定潜能果");
            Named(CultivationEconomyV1.Pill, "潜能转换药剂");
            for (int i = 1; i <= 4; i++)
                Named($"ball_{i}", i == 3 ? "100%精灵球" : ItemShopService.Catalog[$"ball_{i}"].Name);

            DrawDrawerTitle("我的背包", $"共 {items.Count} 种道具");
            DrawPagination(items.Count, 12);
            if (items.Count == 0)
            {
                ui.Text(drawerLayer, "背包空空的，去冒险收集道具吧！", 1172f, 540f, 590f, 50f, 24, InkMuted, TextAlignmentOptions.Center, false);
                return;
            }
            for (int i = 0; i < 12 && page * 12 + i < items.Count; i++)
            {
                var (name, count, icon) = items[page * 12 + i];
                var gr = layout.GridSlots[i];
                DrawOfficialSlot(gr[0], gr[1], gr[2], gr[3], name, $"数量 × {count}", icon, false, false, null);
            }
        }
    }
}
