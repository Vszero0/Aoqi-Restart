using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Motion = Aoqi.Runtime.World.WorldPaperdollView.Motion;
using static Aoqi.Runtime.Collection.CollectionAssetStore;
using static Aoqi.Runtime.UI.PaperdollUi;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// 1:1 Official Multi-Skin UserCard Panel (`usercard_skin_1..7` hot-swappable architecture).
    /// Focuses on three clean single-player semantics:
    ///   1. Top Official Title Header ("个人信息") + Currency Bar (Gold + Diamond with '+' buttons)
    ///   2. Serene High-Definition Standing Paperdoll Stage (official 2x MSAA pure-vector `skinviews/`,
    ///      with seamless fallback to `skins/` when riding V1 mounts or missing a skinview)
    ///   3. 5 Unified Right-Edge Tabs built from pure native chrome + unified TMP text layer:
    ///      信息 (Save Metadata + Official `mcMaxZDL` Bitmap Digits) / 服装 / 坐骑 / 伙伴 / 背包
    /// </summary>
    public sealed class UserCardPanelController : MonoBehaviour
    {
        enum BagCategory { All = 0, General = 1, Cultivation = 2, Hatch = 3, Farm = 4 }

        sealed class BagItemEntry
        {
            public string Key;
            public string Name;
            public string CountLabel;
            public BagCategory Category;
            public string SourceSystem;
            public string Description;
            public Sprite Icon;
        }

        static readonly string[] TabVerticalLabels = { "信\n息", "服\n装", "坐\n骑", "伙\n伴", "背\n包" };
        static readonly string[] ClothCategories = { "全部", "头部", "服装", "鞋靴", "手持", "翅膀(飞)", "豪车" };
        static readonly string[] BagCategoryLabels = { "全部", "通用道具", "精灵养成", "精灵孵化", "农场家园" };

        readonly WorldPaperdollView.Pose fallbackPose = new();
        readonly PaperdollSkinViewMeta[] svMetas = new PaperdollSkinViewMeta[63];
        readonly PaperdollSkinViewPart[] svParts = new PaperdollSkinViewPart[63];
        readonly Image[] stageLayers = new Image[63];
        readonly Image[] headAvatarLayers = new Image[63];
        readonly Sprite[] zdlDigits = new Sprite[10];

        RectTransform root, frameLayer, coreLayer, optionalLayer;
        RectTransform actor, companionActor, drawerLayer, tabsLayer, overlayLayer, headAvatarActor;
        Image qiqiLayer, petLayer, takeOffBtn;
        TMP_Text stageNameText, stageSubText, goldText, diamondText;

        // Cached active skin pack & native chrome tokens
        UserCardSkinPack skin;
        Sprite spSlotOff, spSlotOn, spCheckOff, spCheckOn, spArrowUp, spArrowOver;
        Sprite spFilterBar, spDropdownBg, spDropdownRowUp, spDropdownRowOver;
        Sprite spTabOff, spTabOn, spInfoAvatarFrame, spInfoNameInput;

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
        bool suitMode = true; // 服装页签: true=套装, false=单件
        int clothCategory;    // 0=全部 .. 6=豪车
        BagCategory bagCat = BagCategory.All;
        string selectedBagKey = "";
        int page;
        bool usingHdSkinView;
        Motion stageMotion = Motion.Stand;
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

        void EnsureBound()
        {
            if (ui == null || root) return;
            root = Node(transform, "UserCardPanel", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);
            RebuildSkinChrome(Save?.Paperdoll?.ActiveUserCardSkinId ?? 1);
        }

        void ClearChildren(Transform parent)
        {
            if (!parent) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }

        /// <summary>
        /// Hot-rebuilds the entire panel chrome from `ui/usercard/skins/skin_{skinId}/`.
        /// All adapted single-player tabs, text layers, and layouts switch automatically with zero code edits.
        /// </summary>
        void RebuildSkinChrome(int skinId)
        {
            CloseOverlay();
            ClearChildren(root);
            Array.Clear(stageLayers, 0, stageLayers.Length);
            Array.Clear(headAvatarLayers, 0, headAvatarLayers.Length);
            headAvatarActor = null;
            drawerLayer = tabsLayer = overlayLayer = null;

            skin = UserCardSkinPack.Load(ui.Store, skinId);
            var L = skin.Layout;
            var T = skin.Theme;

            // Load pure native tokens from the active skin pack (with automatic fallback to skin_1)
            spSlotOff = skin.Token("slot_off");
            spSlotOn = skin.Token("slot_on");
            spCheckOff = skin.Token("checkbox_off");
            spCheckOn = skin.Token("checkbox_on");
            spArrowUp = skin.Token("btn_arrow_up");
            spArrowOver = skin.Token("btn_arrow_over") ?? spArrowUp;
            spFilterBar = skin.Token("filter_bar");
            spDropdownBg = skin.Token("dropdown_bg", new Vector4(8, 8, 8, 8));
            spDropdownRowUp = skin.Token("dropdown_row_up");
            spDropdownRowOver = skin.Token("dropdown_row_over") ?? spDropdownRowUp;
            spTabOff = skin.Token("tab_blank_off");
            spTabOn = skin.Token("tab_blank_on");
            spInfoAvatarFrame = skin.Token("info_avatar_frame");
            spInfoNameInput = skin.Token("info_name_input", new Vector4(4, 4, 4, 4));
            for (int d = 0; d < 10; d++) zdlDigits[d] = skin.Token($"zdl_{d}");

            // 3-layer subtraction hierarchy: 01_Frame_Static / 02_Core_Classic / 03_Modern_Optional
            frameLayer = Node(root, "01_Frame_Static", 0, 0, 1920, 1120);
            coreLayer = Node(root, "02_Core_Classic", 0, 0, 1920, 1120);
            optionalLayer = Node(root, "03_Modern_Optional", 0, 0, 1920, 1120);

            // 01_Frame_Static: Full 1920x1120 stage + official top-left "个人信息" header + nameplate capsule + currency pills + frosted drawer
            var bg = ui.Art(frameLayer, skin.Token("stage_bg"), 0, 0, 1920, 1120, false, "StageBg");
            bg.raycastTarget = true;

            var hdr = L.StageTitleHeader;
            var hdrSp = skin.Token("stage_title_header");
            if (hdrSp != null && hdr != null && hdr.Length >= 4)
                ui.Art(frameLayer, hdrSp, hdr[0], hdr[1], hdr[2], hdr[3], false, "StageTitleHeader");

            var sf = L.StageFrame;
            ui.Art(frameLayer, skin.Token("stage_frame"), sf[0], sf[1], sf[2], sf[3], false, "StageFrame");

            var cb = L.CurrencyBar;
            ui.Art(frameLayer, skin.Token("currency_bar"), cb[0], cb[1], cb[2], cb[3], false, "CurrencyBar");

            var dr = L.Drawer;
            ui.Art(frameLayer, skin.Token("drawer_frame"), dr[0], dr[1], dr[2], dr[3], false, "DrawerFrame");

            // 02_Core_Classic: Serene HD paperdoll anchored at official avatarContainer (634, 756)
            companionActor = Node(coreLayer, "CompanionPreview", L.AvatarAnchor[0], L.AvatarAnchor[1], 0, 0);
            petLayer = CreateLayer(companionActor, "FollowPet");

            actor = Node(coreLayer, "AvatarPreview", L.AvatarAnchor[0], L.AvatarAnchor[1], 0, 0);
            for (int i = 62; i >= 0; i--) stageLayers[i] = CreateLayer(actor, $"Part_{i:D2}");

            qiqiLayer = CreateLayer(companionActor, "Qiqi");

            // Top Gold & Diamond currency readouts — centered 0.00px between coin/diamond icon and '+' button!
            var gr = L.GoldTextRect;
            goldText = ui.Text(coreLayer, "0", gr[0], gr[1], gr[2], gr[3], 23, Color.white, TextAlignmentOptions.Center, true);
            goldText.outlineColor = T.NameplateOutline;
            goldText.outlineWidth = 0.18f;

            var dmr = L.DiamondTextRect;
            diamondText = ui.Text(coreLayer, "0", dmr[0], dmr[1], dmr[2], dmr[3], 23, Color.white, TextAlignmentOptions.Center, true);
            diamondText.outlineColor = T.NameplateOutline;
            diamondText.outlineWidth = 0.18f;

            // Clickable '+' hints over official btnAdd0 / btnAdd1
            if (L.GoldAddBtn != null && L.GoldAddBtn.Length >= 4)
            {
                var gAdd = Node(coreLayer, "GoldAddHit", L.GoldAddBtn[0], L.GoldAddBtn[1], L.GoldAddBtn[2], L.GoldAddBtn[3]).gameObject.AddComponent<Image>();
                gAdd.color = Color.clear;
                Click(gAdd, () => popup.Notify("可通过大世界对战、主线任务与挑战奖励获得金币。"));
            }
            if (L.DiamondAddBtn != null && L.DiamondAddBtn.Length >= 4)
            {
                var dAdd = Node(coreLayer, "DiamondAddHit", L.DiamondAddBtn[0], L.DiamondAddBtn[1], L.DiamondAddBtn[2], L.DiamondAddBtn[3]).gameObject.AddComponent<Image>();
                dAdd.color = Color.clear;
                Click(dAdd, () => popup.Notify("可通过图鉴收集、成就里程碑与五王挑战获得钻石。"));
            }

            // Player nickname centered 0.00px INSIDE official bottom blue capsule (mcNameBg)
            var np = L.NameplateRect ?? new[] { 360f, 911f, 480f, 39f };
            stageNameText = ui.Text(coreLayer, "", np[0] + 16f, np[1], np[2] - 32f, np[3], 24, T.InkOnNameplate, TextAlignmentOptions.Center, true);
            stageNameText.outlineColor = T.NameplateOutline;
            stageNameText.outlineWidth = 0.18f;

            stageSubText = ui.Text(coreLayer, "", np[0], np[1] + np[3] + 8f, np[2], 26f, 17, new Color(1f, 1f, 1f, 0.90f), TextAlignmentOptions.Center, false);
            stageSubText.outlineColor = T.NameplateOutline;
            stageSubText.outlineWidth = 0.16f;

            // Official Close button (top-right)
            var cl = L.BtnClose;
            ui.SpriteButton(coreLayer, "BtnClose", skin.Token("btn_close_up"), skin.Token("btn_close_over"),
                cl[0], cl[1], cl[2], cl[3], Close);

            // Official One-Click TakeOff button (shown only on 服装 tab)
            var to = L.BtnTakeOff;
            takeOffBtn = ui.SpriteButton(coreLayer, "BtnTakeOff", skin.Token("btn_takeoff_up"), skin.Token("btn_takeoff_over"),
                to[0], to[1], to[2], to[3], HandleOneKeyTakeOff);

            // 03_Modern_Optional: Official Left-Side「形象卡皮肤」Multi-Skin Switcher Entry (deletable safely in Hierarchy)
            var sk = L.BtnSkinSwitch;
            var skinUp = skin.Token("btn_skin_up");
            var skinOver = skin.Token("btn_skin_over") ?? skinUp;
            if (skinUp != null)
            {
                ui.SpriteButton(optionalLayer, "BtnSkinSwitch", skinUp, skinOver,
                    sk[0], sk[1], sk[2], sk[3], OpenSkinSwitcherModal);
            }
        }

        static Image CreateLayer(Transform parent, string id)
        {
            var img = Node(parent, id, 0, 0, 0, 0).gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.enabled = false;
            return img;
        }

        public void Open()
        {
            EnsureBound();
            int wantSkin = Save?.Paperdoll?.ActiveUserCardSkinId ?? 1;
            if (skin == null || (skin.SkinId != wantSkin && UserCardSkinPack.IsInstalled(ui.Store, wantSkin)))
                RebuildSkinChrome(wantSkin);
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            tab = page = 0;
            CloseOverlay();
            RefreshStageAppearance();
            DrawPage();
        }

        public void Close()
        {
            if (!IsOpen) return;
            CloseOverlay();
            root.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        void Commit()
        {
            flow.SaveActive();
            player.RefreshAppearanceFromSave();
            RefreshStageAppearance();
            DrawPage();
        }

        void RefreshHeader()
        {
            if (goldText) goldText.text = $"{Save.Gold:N0}";
            if (diamondText) diamondText.text = $"{Save.GetCurrency(CurrencyIds.Diamond):N0}";
            if (stageNameText) stageNameText.text = Save.PlayerName;
            if (stageSubText) stageSubText.text = $"存档 {Save.SlotIndex} · {(Save.Gender == 1 ? "经典少女" : "经典少年")}";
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

        /// <summary>
        /// Composes razor-sharp 2x MSAA pure-vector `skinviews/` for the standing character (identical to official Flash
        /// AlbumAvatarProxy — 440px native vector resolution, zero upscaling blur!). Falls back seamlessly to `skins/`
        /// when previewing V1 mounts on the 坐骑 tab or if any item lacks a skinview.
        /// </summary>
        void RefreshStageAppearance()
        {
            elapsed = 0f;
            bool previewMount = tab == 2 && Data.ActiveMountSkinId > 0;
            stageMotion = previewMount ? Motion.Ride : Motion.Stand;

            Array.Clear(svMetas, 0, svMetas.Length);
            Array.Clear(svParts, 0, svParts.Length);
            usingHdSkinView = false;

            if (!previewMount && TryComposeHdSkinView())
            {
                usingHdSkinView = true;
                FitHdSkinViewScale();
            }
            else
            {
                fallbackPose.Compose(ui.Store, new PaperdollSaveData
                {
                    EquippedClothIds = Data.EquippedClothIds,
                    ActiveMountSkinId = previewMount ? Data.ActiveMountSkinId : 0
                });
                previewScale = 3.2f;
                foreach (int id in Data.EquippedClothIds) FitFallbackSkin(id, stageMotion);
                if (previewMount) FitFallbackSkin(Data.ActiveMountSkinId, Motion.Ride);
            }

            qSkin = Data.QiqiFollowing ? ui.Store.Skin(Data.ActiveQiqiId) : null;
            if (tab == 3)
            {
                var owned = Save.FindPet(Data.FollowPetInstanceId);
                var def = owned == null ? null : Catalog.FollowPets.Find(f => f.UnitId == owned.UnitId)
                    ?? Catalog.FollowPets.Find(f => f.OfficialPetId == owned.UnitId);
                pSkin = def != null ? ui.Store.Skin(def.SkinId) : null;
            }
            else
            {
                pSkin = null;
            }
            Animate();
        }

        bool TryComposeHdSkinView()
        {
            bool AddSv(int id)
            {
                if (id == 2) return true; // World shadow not used on UserCard stage
                var sv = ui.Store.SkinView(id);
                if (sv == null || sv.Parts == null || sv.Parts.Length == 0) return false;
                foreach (var p in sv.Parts)
                {
                    svMetas[p.Pos] = sv;
                    svParts[p.Pos] = p;
                }
                return true;
            }

            foreach (int baseId in Catalog.BaseClassic.Values)
                if (!AddSv(baseId)) return false;

            foreach (int clothId in Data.EquippedClothIds)
                if (!AddSv(clothId)) return false;

            return true;
        }

        void FitHdSkinViewScale()
        {
            // Native 1.0f = exact 1:1 2x vector pixels (~440px tall, matching official screenshot!).
            // Never upscale > 1.0f (zero blur); only scale down gently if giant wings/mecha exceed stage bounds.
            previewScale = 1.0f;
            float ax = skin.Layout.AvatarAnchor[0], ay = skin.Layout.AvatarAnchor[1];
            float maxLeft = ax - 150f;    // Leave room for left "形象卡皮肤" button
            float maxRight = 1095f - ax;  // Clear of right frosted drawer (x=1138)
            float maxUp = ay - 108f;      // Clear of top currency bar
            float maxDown = 892f - ay;    // Clear of bottom blue nameplate capsule (y=911)

            for (int pos = 0; pos < 63; pos++)
            {
                var p = svParts[pos];
                if (p == null) continue;
                float x0 = p.Ox * 2f;
                float y0 = p.Oy * 2f;
                float x1 = x0 + p.Rect[2];
                float y1 = y0 + p.Rect[3];
                if (x0 < -1f) previewScale = Mathf.Min(previewScale, maxLeft / -x0);
                if (x1 > 1f) previewScale = Mathf.Min(previewScale, maxRight / x1);
                if (y0 < -1f) previewScale = Mathf.Min(previewScale, maxUp / -y0);
                if (y1 > 1f) previewScale = Mathf.Min(previewScale, maxDown / y1);
            }
            previewScale = Mathf.Clamp(previewScale, 0.55f, 1.0f);
        }

        void FitFallbackSkin(int id, Motion m)
        {
            var s = ui.Store.Skin(id);
            if (s == null) return;
            float invScale = 1f / Mathf.Max(1, s.Scale);
            foreach (var part in s.Parts)
            {
                int row = (int)m * 2;
                if (row >= part.Rows.Length) row = 0;
                foreach (var cell in part.Rows[row])
                {
                    if (cell == null) continue;
                    float w1x = cell[2] * invScale;
                    float h1x = cell[3] * invScale;
                    float halfWidth = Mathf.Max(-cell[4], cell[4] + w1x);
                    float height = -cell[5];
                    previewScale = Mathf.Min(previewScale, 390f / Mathf.Max(1f, halfWidth));
                    previewScale = Mathf.Min(previewScale, 540f / Mathf.Max(1f, height));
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

        static void PlaceFallbackLayer(Image img, Sprite sprite, Vector3 offset)
        {
            if (!img) return;
            img.enabled = sprite != null;
            if (!sprite) return;
            if (img.sprite != sprite)
            {
                img.sprite = sprite;
                img.rectTransform.sizeDelta = sprite.rect.size * (100f / Mathf.Max(1f, sprite.pixelsPerUnit));
            }
            img.rectTransform.anchoredPosition = offset * 100f;
        }

        static void PlaceHdLayer(Image img, Sprite sprite, Vector2 flashOffset)
        {
            if (!img) return;
            img.enabled = sprite != null;
            if (!sprite) return;
            if (img.sprite != sprite)
            {
                img.sprite = sprite;
                img.rectTransform.sizeDelta = sprite.rect.size;
            }
            img.rectTransform.anchoredPosition = flashOffset * 2f;
        }

        void Animate()
        {
            if (!actor) return;
            actor.localScale = new Vector3(previewScale, previewScale, 1f);

            if (usingHdSkinView)
            {
                for (int i = 62; i >= 0; i--)
                {
                    var p = svParts[i];
                    if (p == null)
                    {
                        if (stageLayers[i]) stageLayers[i].enabled = false;
                        if (headAvatarLayers[i]) headAvatarLayers[i].enabled = false;
                        continue;
                    }
                    var sp = ui.Store.SkinViewPart(svMetas[i], p, out var off);
                    PlaceHdLayer(stageLayers[i], sp, off);
                    if (headAvatarActor && headAvatarLayers[i])
                    {
                        // Exclude large back wings/auras (pos >= 55) from the tight head portrait box!
                        bool showInHead = i < 55 && i != 10;
                        PlaceHdLayer(headAvatarLayers[i], showInHead ? sp : null, off);
                    }
                }
            }
            else
            {
                int frame = (int)(elapsed * (stageMotion == Motion.Ride ? 8 : 6));
                for (int i = 62; i >= 0; i--)
                {
                    var sprite = fallbackPose.Sample(i, stageMotion, false, frame, out var offset);
                    PlaceFallbackLayer(stageLayers[i], sprite, offset);
                    if (headAvatarActor && headAvatarLayers[i])
                    {
                        bool showInHead = !fallbackPose.IsShadow(i) && i != 10 && i != 58;
                        PlaceFallbackLayer(headAvatarLayers[i], showInHead ? sprite : null, offset);
                    }
                }
            }

            // Companions live on companionActor at crisp dedicated scale (independent of avatar/wing scale!)
            if (companionActor)
            {
                companionActor.localScale = Vector3.one * 2.15f;
                int step = (int)(elapsed * 8);
                void PlaceFriend(Image img, PaperdollSkinMeta meta, float x, float y, int col)
                {
                    if (!img) return;
                    if (meta == null || meta.Parts.Length == 0) { img.enabled = false; return; }
                    var sprite = ui.Store.Cell(meta, meta.Parts[0], 0, col, out var offset);
                    PlaceFallbackLayer(img, sprite, offset + new Vector3(x, y));
                }
                PlaceFriend(qiqiLayer, qSkin, 1.05f, 1.25f + 0.06f * Mathf.Sin(Time.time * 3f), step % 4);
                PlaceFriend(petLayer, pSkin, -1.10f, -0.04f, 4 + step % 2);
            }
        }

        RectTransform Replace(RectTransform parent, RectTransform old, string name, float x, float y, float w, float h)
        {
            if (old) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            return Node(parent, name, x, y, w, h);
        }

        void CloseOverlay()
        {
            if (overlayLayer) { overlayLayer.gameObject.SetActive(false); Destroy(overlayLayer.gameObject); overlayLayer = null; }
        }

        // ==================== MULTI-SKIN SWITCHER MODAL ====================
        void OpenSkinSwitcherModal()
        {
            CloseOverlay();
            var T = skin.Theme;
            overlayLayer = Node(coreLayer, "SkinSwitcherOverlay", 0, 0, 1920, 1120);

            var dim = Node(overlayLayer, "Dim", 0, 0, 1920, 1120).gameObject.AddComponent<Image>();
            dim.color = new Color32(8, 14, 26, 155);
            Click(dim, CloseOverlay);

            var modal = ui.Art(overlayLayer, skin.Token("drawer_frame"), 480f, 180f, 960f, 760f, false, "SkinModal");
            modal.raycastTarget = true;

            ui.Text(modal.transform, "形象卡主题皮肤", 36f, 26f, 400f, 44f, 30, T.InkPrimary, TextAlignmentOptions.Left, true);
            ui.Text(modal.transform, "所有单机页面布局与文本层均自动适配多套官方皮肤", 36f, 72f, 740f, 28f, 18, T.InkSecondary, TextAlignmentOptions.Left, false);
            ui.SpriteButton(modal.transform, "CloseModal", skin.Token("btn_close_up"), skin.Token("btn_close_over"),
                874f, 16f, 70f, 62f, CloseOverlay);

            var reg = UserCardSkinPack.LoadRegistry(ui.Store);
            for (int i = 0; i < reg.Count && i < 8; i++)
            {
                var entry = reg[i];
                bool installed = UserCardSkinPack.IsInstalled(ui.Store, entry.Id);
                bool unlocked = Data.UnlockedUserCardSkinIds.Contains(entry.Id);
                bool active = skin.SkinId == entry.Id;

                float x = 36f + (i % 4) * 224f;
                float y = 124f + (i / 4) * 290f;
                float w = 210f, h = 264f;

                var card = ui.Art(modal.transform, active ? spSlotOn : spSlotOff, x, y, w, h, false, "Skin_" + entry.Id);
                ui.Text(card.transform, $"主题 {entry.Id}", 14f, 22f, w - 28f, 26f, 18, T.InkSecondary, TextAlignmentOptions.Center, false);
                ui.Text(card.transform, entry.Name, 14f, 58f, w - 28f, 40f, 26, T.InkPrimary, TextAlignmentOptions.Center, true);
                var descLbl = ui.Text(card.transform, entry.Desc, 16f, 108f, w - 32f, 76f, 17, T.InkSecondary, TextAlignmentOptions.Center, false);
                descLbl.enableWordWrapping = true;

                string status = active ? "当前使用" : !installed ? "皮肤包待装配" : unlocked ? "点击切换" : "暂未解锁";
                var band = Node(card.transform, "StatusBg", 14f, h - 54f, w - 28f, 38f).gameObject.AddComponent<Image>();
                band.color = active ? T.AccentPrimary : installed && unlocked ? new Color32(42, 130, 210, 230) : T.CardDarkSurface;
                band.raycastTarget = false;
                ui.Text(band.transform, status, 4f, 0f, w - 36f, 38f, 19, Color.white, TextAlignmentOptions.Center, true);

                if (installed && unlocked && !active)
                {
                    var hit = Node(card.transform, "Hit", 0, 0, w, h).gameObject.AddComponent<Image>();
                    hit.color = Color.clear;
                    int targetId = entry.Id;
                    Click(hit, () =>
                    {
                        if (PaperdollService.TrySetUserCardSkin(Save, targetId, out var msg))
                        {
                            flow.SaveActive();
                            RebuildSkinChrome(targetId);
                            RefreshStageAppearance();
                            DrawPage();
                            popup.Notify($"已切换人物面板主题：{entry.Name}");
                        }
                        else popup.Notify(msg);
                    });
                }
            }
        }

        // ==================== UNIFIED RIGHT-EDGE VERTICAL TABS ====================
        void DrawTabs()
        {
            tabsLayer = Replace(coreLayer, tabsLayer, "RightTabs", 0, 0, 1920, 1120);
            var tl = skin.Layout.Tabs;
            var T = skin.Theme;

            for (int i = 0; i < TabVerticalLabels.Length; i++)
            {
                int idx = i;
                bool active = tab == i;
                var img = ui.Art(tabsLayer, active ? spTabOn : spTabOff, tl.X, tl.Y0 + i * tl.PitchY, tl.W, tl.H, false, "Tab_" + i);
                var lbl = ui.Text(img.transform, TabVerticalLabels[i], 4f, 14f, tl.W - 8f, tl.H - 28f,
                    25, active ? T.InkOnTabOn : T.InkOnTabOff, TextAlignmentOptions.Center, true);
                lbl.enableWordWrapping = true;
                lbl.lineSpacing = -8f;
                lbl.outlineColor = new Color32(10, 26, 54, 180);
                lbl.outlineWidth = active ? 0.16f : 0.12f;

                Click(img, () =>
                {
                    if (tab == idx) return;
                    tab = idx;
                    page = 0;
                    CloseOverlay();
                    RefreshStageAppearance();
                    DrawPage();
                });
            }
        }

        void DrawPage()
        {
            CloseOverlay();
            RefreshHeader();
            if (takeOffBtn) takeOffBtn.gameObject.SetActive(tab == 1);
            DrawTabs();

            headAvatarActor = null;
            Array.Clear(headAvatarLayers, 0, headAvatarLayers.Length);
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
            var T = skin.Theme;
            ui.Text(drawerLayer, title, 1172f, 140f, 280f, 44f, 29, T.InkPrimary, TextAlignmentOptions.Left, true);
            if (!string.IsNullOrEmpty(subtitle))
                ui.Text(drawerLayer, subtitle, 1420f, 144f, 344f, 36f, 20, T.InkSecondary, TextAlignmentOptions.Right, false);
        }

        void DrawSectionHeading(float y, string title, string rightNote = null)
        {
            var T = skin.Theme;
            var bar = Node(drawerLayer, "SecBar_" + title, 1172f, y + 6f, 6f, 24f).gameObject.AddComponent<Image>();
            bar.color = T.SectionAccent;
            bar.raycastTarget = false;
            ui.Text(drawerLayer, title, 1186f, y, 240f, 34f, 23, T.InkPrimary, TextAlignmentOptions.Left, true);
            if (!string.IsNullOrEmpty(rightNote))
                ui.Text(drawerLayer, rightNote, 1410f, y + 3f, 354f, 28f, 18, T.InkSecondary, TextAlignmentOptions.Right, false);
            var rule = Node(drawerLayer, "Rule_" + title, 1172f, y + 36f, 592f, 2f).gameObject.AddComponent<Image>();
            rule.color = T.Divider;
            rule.raycastTarget = false;
        }

        /// <summary>
        /// Renders combat power using official `mcMaxZDL` glossy blue beveled bitmap digits (`zdl_0..9`)
        /// with proportional advance so narrow digits like '1' never leave awkward gaps!
        /// </summary>
        void RenderZdlBitmapNumber(Transform parent, int value, float startX, float topY, float scale = 1.0f)
        {
            string digits = Mathf.Max(0, value).ToString(CultureInfo.InvariantCulture);
            bool hasSprites = zdlDigits[0] != null;
            if (!hasSprites)
            {
                var fallback = ui.Text(parent, value.ToString("N0"), startX, topY, 320f, 60f, 48, skin.Theme.PowerNumber, TextAlignmentOptions.Left, true);
                fallback.outlineColor = new Color32(14, 52, 110, 160);
                fallback.outlineWidth = 0.14f;
                return;
            }

            float cursorX = startX;
            const float spacing = 2f;
            foreach (char ch in digits)
            {
                int d = ch - '0';
                if (d < 0 || d > 9 || zdlDigits[d] == null) continue;
                var sp = zdlDigits[d];
                float w = sp.rect.width * scale;
                float h = sp.rect.height * scale;
                ui.Art(parent, sp, cursorX, topY, w, h, false, "Zdl_" + d);
                cursorX += w + spacing * scale;
            }
        }

        // ==================== TAB 0: 信息 (SINGLE-PLAYER SAVE METADATA) ====================
        int ComputeAdventureDays()
        {
            if (!string.IsNullOrEmpty(Save.CreatedUtc) &&
                DateTime.TryParse(Save.CreatedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt))
            {
                return Mathf.Max(1, (DateTime.UtcNow.Date - dt.Date).Days + 1);
            }
            return 1;
        }

        int ComputeTeamCombatPower()
        {
            int sum = 0;
            foreach (var (_, pet) in Save.GetDeployedPets(Save.Tactics.ActiveFormationId))
                sum += PetAssetCache.ComputeCombatPower(pet);
            return sum;
        }

        void DrawInfoTab()
        {
            var T = skin.Theme;

            // Top Profile Block: Native info_avatar_frame + crisp HD supersampled player head portrait + 4 archive bullets
            var avBox = ui.Art(drawerLayer, spInfoAvatarFrame, 1174f, 148f, 126f, 126f, false, "InfoAvatarFrame");
            var maskNode = Node(avBox.transform, "HeadMask", 6f, 6f, 114f, 114f);
            maskNode.gameObject.AddComponent<RectMask2D>();
            if (usingHdSkinView)
            {
                headAvatarActor = Node(maskNode, "HeadActor", 57f, 215f, 0, 0);
                headAvatarActor.localScale = Vector3.one * 0.54f;
            }
            else
            {
                headAvatarActor = Node(maskNode, "HeadActor", 57f, 174f, 0, 0);
                headAvatarActor.localScale = Vector3.one * 2.25f;
            }
            for (int i = 62; i >= 0; i--)
                headAvatarLayers[i] = CreateLayer(headAvatarActor, $"H_{i:D2}");
            Animate();

            string mapName = maps?.CurrentMap?.Name ?? Save.CurrentMapId;
            string starterName = ClassicStarterIds.GetDisplayName(Save.StarterUnitId);
            int days = ComputeAdventureDays();
            string[] bullets =
            {
                $"◆ 存档槽位：存档 #{Save.SlotIndex}（{(Save.Gender == 1 ? "少女" : "少年")}）",
                $"◆ 冒险天数：第 {days} 天",
                $"◆ 初始伙伴：{starterName}",
                $"◆ 当前场景：{mapName}",
            };
            for (int i = 0; i < bullets.Length; i++)
                ui.Text(drawerLayer, bullets[i], 1318f, 150f + i * 31f, 448f, 28f, 20, T.InkPrimary, TextAlignmentOptions.Left, false);

            // Official Clean Hairline Nameplate Bar ("奥奇名 | [clean input, ZERO dropdown arrow!] [改名]")
            var nameTag = Node(drawerLayer, "NameTag", 1172f, 290f, 94f, 42f).gameObject.AddComponent<Image>();
            nameTag.color = T.CardDarkSurface;
            nameTag.raycastTarget = false;
            ui.Text(nameTag.transform, "奥奇名", 0, 0, 94, 42, 20, Color.white, TextAlignmentOptions.Center, true);

            var box = ui.Art(drawerLayer, spInfoNameInput, 1270f, 290f, 360f, 42f, false, "NameInput");
            if (box.sprite != null) box.type = Image.Type.Sliced;
            else box.color = new Color32(255, 255, 255, 220);
            box.raycastTarget = true;
            box.gameObject.SetActive(false);
            var inputTxt = ui.Text(box.transform, "", 12f, 2f, 336f, 38f, 22, T.InkPrimary, TextAlignmentOptions.Left, true);
            var input = box.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = box.rectTransform;
            input.textComponent = inputTxt;
            input.characterLimit = 12;
            input.richText = false;
            input.text = Save.PlayerName;
            box.gameObject.SetActive(true);

            var renameBtn = Node(drawerLayer, "RenameBtn", 1638f, 290f, 126f, 42f).gameObject.AddComponent<Image>();
            renameBtn.color = T.AccentPrimary;
            ui.Text(renameBtn.transform, "确认改名", 0, 0, 126, 42, 19, Color.white, TextAlignmentOptions.Center, true);
            Click(renameBtn, () =>
            {
                string nextName = input.text.Trim();
                if (nextName.Length == 0 || nextName.Contains('<')) { popup.Notify("请输入有效昵称。"); return; }
                Save.PlayerName = nextName;
                player.ApplyCharacter(nextName, Save.Gender);
                Commit();
            });

            // Official mcMaxZDL Glossy Blue Beveled Bitmap Digits!
            int teamPower = ComputeTeamCombatPower();
            RenderZdlBitmapNumber(drawerLayer, teamPower, 1176f, 344f, 0.94f);
            ui.Text(drawerLayer, $"/ 出战阵容总战力 · 阵型 {Save.Tactics.ActiveFormationId}",
                1474f, 366f, 292f, 34f, 19, T.InkSecondary, TextAlignmentOptions.Right, true);

            // Section 1: 存档元数据
            int activePetCount = Save.OwnedPets.Count(p => p.StorageZone != PetStorageZone.Released);
            int questDone = Save.MainQuest?.CompletedQuestIds?.Count ?? 0;
            DrawSectionHeading(418f, "存档元数据", $"主题：{skin.Name}");

            var metaBg = Node(drawerLayer, "MetaCard", 1172f, 464f, 592f, 292f).gameObject.AddComponent<Image>();
            metaBg.color = T.CardSurface;
            metaBg.raycastTarget = false;

            string questSummary = string.IsNullOrEmpty(Save.MainQuest?.Summary) ? "探索奥奇广场" : Save.MainQuest.Summary;
            ui.Text(metaBg.transform, $"当前主线：{questSummary}", 18f, 12f, 556f, 32f, 20, T.InkPrimary, TextAlignmentOptions.Left, true);

            var div1 = Node(metaBg.transform, "Div", 16f, 50f, 560f, 1.5f).gameObject.AddComponent<Image>();
            div1.color = T.Divider;
            div1.raycastTarget = false;

            var metaPairs = new (string k, string v)[]
            {
                ("已完成任务", $"{questDone} 项"),
                ("已通关挑战", $"{Save.ClearedChallengeIds.Count} 关"),
                ("图鉴收集", $"{Save.CollectedUnitIds.Count} 只"),
                ("拥有精灵", $"{activePetCount} 只"),
                ("衣柜装扮", $"{Data.UnlockedClothIds.Count} 件"),
                ("经典坐骑", $"{Data.UnlockedMountSkinIds.Count} / {Catalog.V1Mounts.Count}"),
                ("奇奇形态", $"{Data.UnlockedQiqiIds.Count} / {Catalog.QiqiForms.Count}"),
                ("共享经验池", PetCultivationService.FormatExpWan(Save.SharedExpPool)),
                ("星元碎片", $"{Save.StarFragments:N0}"),
                ("主线阶段", Save.PrologueStep == PrologueStep.Completed ? "序章已通关" : "序章推进中"),
            };
            for (int i = 0; i < metaPairs.Length; i++)
            {
                float cx = 18f + (i % 2) * 284f;
                float cy = 62f + (i / 2) * 44f;
                ui.Text(metaBg.transform, metaPairs[i].k, cx, cy, 120f, 36f, 18, T.InkSecondary, TextAlignmentOptions.Left, false);
                ui.Text(metaBg.transform, metaPairs[i].v, cx + 118f, cy, 152f, 36f, 20, T.InkPrimary, TextAlignmentOptions.Right, true);
            }

            // Section 2: 当前出战精灵 (5 native slot_off cells in a crisp single row!)
            DrawSectionHeading(774f, "出战精灵", $"阵型 {Save.Tactics.ActiveFormationId}");
            for (int i = 0; i < 5; i++)
            {
                var unit = Save.FindPet(Save.Tactics.SlotPetInstanceIds[i]);
                float tx = 1172f + i * 120f;
                float ty = 824f;
                var slot = ui.Art(drawerLayer, spSlotOff, tx, ty, 112f, 146f, false, "TeamSlot_" + i);
                if (unit != null)
                {
                    ui.Art(slot.transform, cache.GetAvatar(unit.UnitId), 14f, 10f, 84f, 84f, true, "Avatar");
                    DrawSlotCaption(slot.transform, 112f, 146f, PetAssetCache.GetPetName(unit), $"Lv.{unit.Level}", false);
                }
                else
                {
                    ui.Text(slot.transform, "空位", 6f, 102f, 100f, 30f, 18, T.InkSecondary, TextAlignmentOptions.Center, false);
                }
            }
        }

        // ==================== SHARED OFFICIAL SLOT & PAGINATION ====================
        void DrawSlotCaption(Transform slotRoot, float w, float h, string title, string sub, bool highlighted, bool locked = false)
        {
            var T = skin.Theme;
            var band = Node(slotRoot, "CapBg", 5f, h - 44f, w - 10f, 39f).gameObject.AddComponent<Image>();
            band.color = highlighted ? T.AccentPrimary : locked ? T.CardDarkSurface : new Color32(255, 255, 255, 224);
            band.raycastTarget = false;
            var tc = highlighted || locked ? Color.white : T.InkPrimary;
            var sc = highlighted ? new Color32(190, 240, 255, 255) : locked ? new Color32(210, 218, 230, 220) : T.InkSecondary;
            if (string.IsNullOrEmpty(sub))
            {
                ui.Text(band.transform, title, 4f, 4f, w - 18f, 31f, 18, tc, TextAlignmentOptions.Center, true);
            }
            else
            {
                ui.Text(band.transform, title, 4f, 1f, w - 18f, 19f, 16, tc, TextAlignmentOptions.Center, true);
                ui.Text(band.transform, sub, 4f, 19f, w - 18f, 18f, 14, sc, TextAlignmentOptions.Center, false);
            }
        }

        void DrawOfficialSlot(float x, float y, float w, float h, string name, string sub, Sprite icon,
            bool active, bool locked, Action onClick)
        {
            var L = skin.Layout;
            float sw = L.SlotOffSize[0], sh = L.SlotOffSize[1];
            float scaleX = w / sw, scaleY = h / sh;
            float onW = L.SlotOnSize[0] * scaleX, onH = L.SlotOnSize[1] * scaleY;
            float dx = active ? (onW - w) * 0.5f : 0f;
            float dy = active ? (onH - h) * 0.5f : 0f;

            var bg = ui.Art(drawerLayer, active ? spSlotOn : spSlotOff, x - dx, y - dy, active ? onW : w, active ? onH : h, false, "Slot_" + name);
            var content = Node(bg.transform, "Inner", dx, dy, w, h);

            if (icon != null)
            {
                var pic = ui.Art(content, icon, 14f, 10f, w - 28f, h - 58f, true, "Thumb");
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

            var bl = skin.Layout.PageBtnL;
            var br = skin.Layout.PageBtnR;

            var leftBtn = ui.SpriteButton(drawerLayer, "PagePrev", spArrowUp, spArrowOver, bl[0], bl[1], bl[2], bl[3],
                () => { if (page > 0) { page--; DrawPage(); } });
            leftBtn.color = page > 0 ? Color.white : new Color32(255, 255, 255, 95);

            var rightBtn = ui.SpriteButton(drawerLayer, "PageNext", spArrowUp, spArrowOver, br[0], br[1], br[2], br[3],
                () => { if (page + 1 < pages) { page++; DrawPage(); } }, flipX: true);
            rightBtn.color = page + 1 < pages ? Color.white : new Color32(255, 255, 255, 95);

            float textX = bl[0] + bl[2] + 8f;
            float textW = Mathf.Max(60f, br[0] - textX - 8f);
            ui.Text(drawerLayer, $"{page + 1} / {pages}", textX, bl[1] - 2f, textW, bl[3] + 4f,
                24, skin.Theme.InkPrimary, TextAlignmentOptions.Center, true);
        }

        Sprite Thumb(int id, int row = 0)
        {
            // Prefer HD vector SkinView thumbnail for crisp wardrobe slots!
            if (row == 0)
            {
                var sv = ui.Store.SkinView(id);
                if (sv?.Parts != null && sv.Parts.Length > 0)
                {
                    Sprite best = null;
                    foreach (var p in sv.Parts)
                    {
                        var sp = ui.Store.SkinViewPart(sv, p, out _);
                        if (sp && (!best || sp.rect.size.sqrMagnitude > best.rect.size.sqrMagnitude)) best = sp;
                    }
                    if (best != null) return best;
                }
            }
            var s = ui.Store.Skin(id);
            if (s == null) return null;
            Sprite largest = null;
            foreach (var part in s.Parts)
            {
                var sprite = ui.Store.Cell(s, part, row, 0, out _);
                if (sprite && (!largest || sprite.rect.size.sqrMagnitude > largest.rect.size.sqrMagnitude)) largest = sprite;
            }
            return largest;
        }

        // ==================== TAB 1: 服装 ====================
        void DrawClothesTab()
        {
            var L = skin.Layout;
            var T = skin.Theme;
            DrawDrawerTitle("经典服装", $"已解锁 {Data.UnlockedClothIds.Count} 件");

            var fb = L.FilterBar;
            var filterBtn = ui.Art(drawerLayer, spFilterBar, fb[0], fb[1], fb[2], fb[3], false, "FilterBar");
            filterBtn.color = suitMode ? new Color32(225, 232, 240, 195) : Color.white;
            ui.Text(filterBtn.transform, suitMode ? "按部位筛选" : ClothCategories[clothCategory],
                14f, 0f, fb[2] - 46f, fb[3], 20, suitMode ? T.InkSecondary : T.InkPrimary, TextAlignmentOptions.Left, true);
            Click(filterBtn, OpenClothesDropdown);

            void ModeCheckbox(float x, string label, bool checkedState, Action onSelect)
            {
                var hit = Node(drawerLayer, "Mode_" + label, x, fb[1] + 2f, 118f, 36f).gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                ui.Art(hit.transform, checkedState ? spCheckOn : spCheckOff, 0f, 2f, 32f, 32f, true, "Box");
                ui.Text(hit.transform, label, 40f, 0f, 76f, 36f, 22, T.InkPrimary, TextAlignmentOptions.Left, checkedState);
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
                    var gr = L.GridSlots[i];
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
                var gr = L.GridSlots[i];
                bool unlocked = Data.UnlockedClothIds.Contains(item.Id);
                bool worn = Data.EquippedClothIds.Contains(item.Id);
                DrawOfficialSlot(gr[0], gr[1], gr[2], gr[3], item.Name,
                    worn ? "已穿戴" : unlocked ? item.AvatarTypeName : "暂未获取",
                    Thumb(item.Id), worn, !unlocked,
                    unlocked ? () => { if (PaperdollService.ToggleEquipCloth(Save, Catalog, item.Id)) Commit(); } : null);
            }
        }

        void OpenClothesDropdown()
        {
            if (overlayLayer) { CloseOverlay(); return; }
            var fb = skin.Layout.FilterBar;
            var T = skin.Theme;
            overlayLayer = Node(coreLayer, "FilterDropdownOverlay", 0, 0, 1920, 1120);

            var blocker = Node(overlayLayer, "Blocker", 0, 0, 1920, 1120).gameObject.AddComponent<Image>();
            blocker.color = Color.clear;
            Click(blocker, CloseOverlay);

            float rowH = 42f;
            float panelH = ClothCategories.Length * rowH + 14f;
            var bg = ui.Art(overlayLayer, spDropdownBg, fb[0], fb[1] + fb[3] + 2f, fb[2], panelH, false, "DropdownBg");
            if (bg.sprite != null) bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            for (int i = 0; i < ClothCategories.Length; i++)
            {
                int idx = i;
                bool sel = !suitMode && clothCategory == i;
                var row = ui.SpriteButton(bg.transform, "Cat_" + i,
                    sel ? spDropdownRowOver : spDropdownRowUp, spDropdownRowOver,
                    6f, 7f + i * rowH, fb[2] - 12f, rowH - 2f,
                    () => { suitMode = false; clothCategory = idx; page = 0; DrawPage(); });
                ui.Text(row.transform, ClothCategories[i], 14f, 0f, fb[2] - 40f, rowH - 2f,
                    20, sel ? T.AccentHighlight : Color.white, TextAlignmentOptions.Left, sel);
            }
        }

        // ==================== TAB 2: 坐骑 ====================
        void Mount(int id)
        {
            if (player.TryToggleMount(id, out var msg))
            {
                player.RefreshAppearanceFromSave();
                RefreshStageAppearance();
                DrawPage();
            }
            else popup.Notify(msg);
        }

        void DrawMountsTab()
        {
            var L = skin.Layout;
            var T = skin.Theme;
            DrawDrawerTitle("经典坐骑", $"已解锁 {Data.UnlockedMountSkinIds.Count} / {Catalog.V1Mounts.Count}");

            if (Data.ActiveMountSkinId > 0)
            {
                var offBtn = Node(drawerLayer, "BtnUnmount", 1602f, 224f, 152f, 40f).gameObject.AddComponent<Image>();
                offBtn.color = T.AccentPrimary;
                ui.Text(offBtn.transform, "解除骑乘", 0, 0, 152, 40, 19, Color.white, TextAlignmentOptions.Center, true);
                Click(offBtn, () => Mount(0));
            }
            else
            {
                ui.Text(drawerLayer, "点击已解锁坐骑即可在大世界骑乘", 1172f, 232f, 420f, 30f, 18, T.InkSecondary, TextAlignmentOptions.Left, false);
            }

            var list = Catalog.V1Mounts
                .OrderByDescending(m => Data.ActiveMountSkinId == m.SkinId)
                .ThenByDescending(m => Data.UnlockedMountSkinIds.Contains(m.SkinId))
                .ToList();
            DrawPagination(list.Count, 12);
            for (int i = 0; i < 12 && page * 12 + i < list.Count; i++)
            {
                var m = list[page * 12 + i];
                var gr = L.GridSlots[i];
                bool riding = Data.ActiveMountSkinId == m.SkinId;
                bool unlocked = Data.UnlockedMountSkinIds.Contains(m.SkinId);
                DrawOfficialSlot(gr[0], gr[1], gr[2], gr[3], m.Name,
                    riding ? "骑乘中 · 下马" : unlocked ? "点击骑乘" : m.AutoUnlockByPet ? "收服对应精灵解锁" : "暂未获取",
                    Thumb(m.SkinId, 6), riding, !unlocked,
                    unlocked ? () => Mount(m.SkinId) : null);
            }
        }

        // ==================== TAB 3: 伙伴 (身边奇奇 + 大世界跟随精灵) ====================
        void DrawCompanionsTab()
        {
            var T = skin.Theme;
            DrawDrawerTitle("身边伙伴");

            var qHit = Node(drawerLayer, "ToggleQiqi", 1560f, 144f, 206f, 38f).gameObject.AddComponent<Image>();
            qHit.color = Color.clear;
            ui.Art(qHit.transform, Data.QiqiFollowing ? spCheckOn : spCheckOff, 0f, 3f, 32f, 32f, true, "Box");
            ui.Text(qHit.transform, Data.QiqiFollowing ? "奇奇跟随中" : "开启奇奇跟随",
                40f, 0f, 164f, 38f, 20, T.InkPrimary, TextAlignmentOptions.Left, Data.QiqiFollowing);
            Click(qHit, () =>
            {
                Data.QiqiInitialized = true;
                Data.QiqiFollowing = !Data.QiqiFollowing;
                Commit();
            });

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

            DrawSectionHeading(460f, "大世界跟随精灵", "点击设为主角身后跟随");
            var pets = Save.OwnedPets
                .Where(p => p.StorageZone != PetStorageZone.Released)
                .OrderByDescending(p => Data.FollowPetInstanceId == p.InstanceId)
                .ThenByDescending(p => p.Level)
                .ToList();
            DrawPagination(pets.Count, 6);
            if (pets.Count == 0)
            {
                ui.Text(drawerLayer, "暂无可跟随的精灵", 1172f, 680f, 590f, 48f, 22, T.InkSecondary, TextAlignmentOptions.Center, false);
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

        // ==================== TAB 4: 背包 (CROSS-SUBSYSTEM UNIFIED ITEM INSPECTION) ====================
        Sprite ResolveBagItemIcon(string assetKey)
        {
            if (cache == null || string.IsNullOrEmpty(assetKey)) return null;
            return cache.LoadExternalSprite($"ui/cultivation_v1/item_{assetKey}.png")
                ?? cache.LoadExternalSprite($"ui/itemshop/icons/{assetKey}.png")
                ?? cache.LoadExternalSprite($"ui/reward_modal/items/{assetKey}.png");
        }

        List<BagItemEntry> CollectUnifiedBagItems()
        {
            var list = new List<BagItemEntry>();

            foreach (var pair in Save.ItemInventory.OrderBy(p => p.Key))
            {
                if (pair.Value <= 0) continue;
                string key = pair.Key.ToString();
                if (flow.Cultivation.Items.TryGetValue(pair.Key, out var cultItem))
                {
                    list.Add(new BagItemEntry
                    {
                        Key = "num_" + key,
                        Name = cultItem.Name,
                        CountLabel = $"× {pair.Value:N0}",
                        Category = BagCategory.Cultivation,
                        SourceSystem = "精灵养成系统",
                        Description = cultItem.Describe(),
                        Icon = ResolveBagItemIcon(key),
                    });
                }
                else if (pair.Key == 1098)
                {
                    list.Add(new BagItemEntry
                    {
                        Key = "num_1098",
                        Name = "潜能果",
                        CountLabel = $"× {pair.Value:N0}",
                        Category = BagCategory.Cultivation,
                        SourceSystem = "精灵潜能系统",
                        Description = "用于在「精灵背包 - 潜能」中激发或提升精灵的潜能等级。",
                        Icon = ResolveBagItemIcon("1098"),
                    });
                }
                else if (ItemShopService.Catalog.TryGetValue(key, out var shopDef))
                {
                    list.Add(new BagItemEntry
                    {
                        Key = "shop_" + key,
                        Name = shopDef.Name,
                        CountLabel = $"× {pair.Value:N0}",
                        Category = BagCategory.General,
                        SourceSystem = "道具商店",
                        Description = $"道具商店常驻商品（单价 {shopDef.GoldPrice} 金币），可在对应系统中消耗使用。",
                        Icon = ResolveBagItemIcon(key),
                    });
                }
                else
                {
                    list.Add(new BagItemEntry
                    {
                        Key = "num_" + key,
                        Name = $"道具 #{pair.Key}",
                        CountLabel = $"× {pair.Value:N0}",
                        Category = BagCategory.General,
                        SourceSystem = "通用背包",
                        Description = "冒险过程中收集的物品。",
                        Icon = ResolveBagItemIcon(key),
                    });
                }
            }

            void AddNamed(string key, string name, BagCategory cat, string src, string desc)
            {
                int amount = Save.GetItemCount(key);
                if (amount <= 0) return;
                list.Add(new BagItemEntry
                {
                    Key = "named_" + key,
                    Name = name,
                    CountLabel = $"× {amount:N0}",
                    Category = cat,
                    SourceSystem = src,
                    Description = desc,
                    Icon = ResolveBagItemIcon(key),
                });
            }

            for (int i = 1; i <= 4; i++)
            {
                string bkey = $"ball_{i}";
                string bname = i == 3 ? "100%精灵球" : ItemShopService.Catalog[bkey].Name;
                AddNamed(bkey, bname, BagCategory.General, "捕捉 / 道具店", "在大世界野生精灵战斗中使用，用于捕捉野生精灵。");
            }
            AddNamed("exp", "经验果", BagCategory.Cultivation, "精灵养成系统", "在精灵背包中为精灵提供成长经验。");
            AddNamed(CultivationEconomyV1.StableFruit, "稳定潜能果", BagCategory.Cultivation, "精灵潜能系统", "提升潜能等级时保证不会降级。");
            AddNamed(CultivationEconomyV1.Pill, "潜能转换药剂", BagCategory.Cultivation, "精灵潜能系统", "用于在精灵潜能界面重选或转换潜能方向。");

            if (Save.StarFragments > 0)
            {
                list.Add(new BagItemEntry
                {
                    Key = "sys_star_fragments",
                    Name = "星元碎片",
                    CountLabel = $"× {Save.StarFragments:N0}",
                    Category = BagCategory.Cultivation,
                    SourceSystem = "星神猎星系统",
                    Description = "在星神殿猎星或分解星神获得，可用于兑换高级星神。",
                    Icon = cache?.LoadExternalSprite("ui/reward_modal/icon_diamond.png"),
                });
            }
            if (Save.SharedExpPool > 0)
            {
                list.Add(new BagItemEntry
                {
                    Key = "sys_shared_exp",
                    Name = "共享经验池",
                    CountLabel = PetCultivationService.FormatExpWan(Save.SharedExpPool),
                    Category = BagCategory.Cultivation,
                    SourceSystem = "精灵养成系统",
                    Description = "全局累计的精灵共享经验，可在「精灵背包」直接分配给任意出战精灵。",
                    Icon = ResolveBagItemIcon("exp"),
                });
            }

            return list;
        }

        void DrawBagTab()
        {
            var L = skin.Layout;
            var T = skin.Theme;
            var allItems = CollectUnifiedBagItems();
            var filtered = bagCat == BagCategory.All ? allItems : allItems.Where(x => x.Category == bagCat).ToList();

            DrawDrawerTitle("物品总览", $"跨系统共 {allItems.Count} 项");

            float tabW = 118f;
            for (int i = 0; i < BagCategoryLabels.Length; i++)
            {
                var cat = (BagCategory)i;
                bool active = bagCat == cat;
                float tx = 1172f + i * tabW;
                var hit = Node(drawerLayer, "BagCat_" + i, tx, 200f, tabW - 4f, 44f).gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                ui.Text(hit.transform, BagCategoryLabels[i], 0, 0, tabW - 4f, 36f, 20,
                    active ? T.AccentPrimary : T.InkSecondary, TextAlignmentOptions.Center, active);
                if (active)
                {
                    var ul = Node(hit.transform, "Underline", 12f, 38f, tabW - 28f, 4f).gameObject.AddComponent<Image>();
                    ul.color = T.AccentPrimary;
                    ul.raycastTarget = false;
                }
                Click(hit, () => { if (bagCat != cat) { bagCat = cat; page = 0; selectedBagKey = ""; DrawPage(); } });
            }
            var subRule = Node(drawerLayer, "BagSubRule", 1172f, 245f, 592f, 2f).gameObject.AddComponent<Image>();
            subRule.color = T.Divider;
            subRule.raycastTarget = false;

            if (filtered.Count > 0 && !filtered.Exists(x => x.Key == selectedBagKey))
                selectedBagKey = filtered[0].Key;

            DrawPagination(filtered.Count, 9);
            if (filtered.Count == 0)
            {
                string emptyMsg = bagCat switch
                {
                    BagCategory.Hatch => "暂未获得精灵蛋 · 后续接入精灵孵化系统后自动汇总至此",
                    BagCategory.Farm => "暂未获得农场物品 · 后续接入农场家园系统后自动汇总至此",
                    _ => "该分类下暂无物品，去冒险或商店收集吧！",
                };
                var emp = ui.Text(drawerLayer, emptyMsg, 1188f, 480f, 560f, 80f, 21, T.InkSecondary, TextAlignmentOptions.Center, false);
                emp.enableWordWrapping = true;
                return;
            }

            for (int i = 0; i < 9 && page * 9 + i < filtered.Count; i++)
            {
                var entry = filtered[page * 9 + i];
                var gr = L.GridSlots[i];
                bool sel = entry.Key == selectedBagKey;
                DrawOfficialSlot(gr[0], gr[1] - 26f, gr[2], gr[3], entry.Name, entry.CountLabel, entry.Icon, sel, false,
                    () => { selectedBagKey = entry.Key; DrawPage(); });
            }

            var current = filtered.Find(x => x.Key == selectedBagKey) ?? filtered[0];
            var card = Node(drawerLayer, "BagInspectCard", 1172f, 804f, 592f, 162f).gameObject.AddComponent<Image>();
            card.color = T.CardSurface;
            card.raycastTarget = false;

            var accent = Node(card.transform, "Accent", 0f, 0f, 6f, 162f).gameObject.AddComponent<Image>();
            accent.color = T.SectionAccent;
            accent.raycastTarget = false;

            var iconFrame = ui.Art(card.transform, spSlotOff, 18f, 22f, 118f, 118f, false, "InspectIconBg");
            if (current.Icon != null)
                ui.Art(iconFrame.transform, current.Icon, 16f, 16f, 86f, 86f, true, "InspectIcon");

            ui.Text(card.transform, current.Name, 152f, 16f, 260f, 34f, 24, T.InkPrimary, TextAlignmentOptions.Left, true);
            ui.Text(card.transform, current.CountLabel, 412f, 18f, 162f, 30f, 22, T.AccentPrimary, TextAlignmentOptions.Right, true);

            var srcBadge = Node(card.transform, "SrcBadge", 152f, 56f, 180f, 28f).gameObject.AddComponent<Image>();
            srcBadge.color = T.CardDarkSurface;
            srcBadge.raycastTarget = false;
            ui.Text(srcBadge.transform, $"来源：{current.SourceSystem}", 8f, 0f, 164f, 28f, 15, Color.white, TextAlignmentOptions.Center, false);

            var desc = ui.Text(card.transform, current.Description, 152f, 92f, 422f, 60f, 17, T.InkSecondary, TextAlignmentOptions.Left, false);
            desc.enableWordWrapping = true;
            desc.alignment = TextAlignmentOptions.TopLeft;
        }
    }
}
