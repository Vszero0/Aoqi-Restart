using System.IO;
using Aoqi.Runtime.UI;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Reform = Aoqi.Runtime.UI.TalentReformPanelController;
using HuntPanel = Aoqi.Runtime.UI.StarHuntPanelController;

namespace Aoqi.Editor
{
    public static partial class Phase2WorldPanelBuilder
    {
        // === SECTION MAP === Installers & map interactions | shared controls | star hunt | talent reform
        const string ReformArt = PanelsArtRoot + "/TalentReform";
        const string ReformLayout = "Assets/_Project/Configs/talent-reform-layout.json";
        const string HuntArt = PanelsArtRoot + "/StarHunt";
        const string HuntLayout = "Assets/_Project/Configs/starhunt-layout.json";
        const string HuntIcons = ArtUiRoot + "/Icons/StarGods";

        [MenuItem("Aoqi/World Flow/Install Stage 2B-1 (PetCenter + Talent Reform)")]
        public static void InstallStage2B1Interactive() => InstallStage2B(true, false);

        [MenuItem("Aoqi/World Flow/Install Stage 2B-2 (StarGod Hall + Classic Star Hunt)")]
        public static void InstallStage2B2Interactive() => InstallStage2B(false, true);

        [MenuItem("Aoqi/World Flow/Install All Stage 2B Panels (TalentReform + StarHunt)")]
        public static void InstallAllStage2BInteractive() => InstallStage2B(true, true);

        static void InstallStage2B(bool reform, bool hunt)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            AssetDatabase.Refresh();
            if (reform) ConfigureSpritesInFolder(ReformArt, SearchOption.AllDirectories);
            if (hunt) ConfigureSpritesInFolder(HuntIcons, SearchOption.AllDirectories);
            var reformLayout = reform ? JObject.Parse(File.ReadAllText(ReformLayout)) : null;
            var huntLayout = hunt ? JObject.Parse(File.ReadAllText(HuntLayout)) : null;
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontSdfPath);
            var scene = EditorSceneManager.OpenScene(WorldScenePath, OpenSceneMode.Single);
            var hud = Object.FindObjectOfType<MainHudController>(true);
            var stage = hud != null ? hud.transform.Find("FlashStage_1920x1120") as RectTransform : null;
            var cache = hud != null ? hud.GetComponent<PetAssetCache>() : null;
            if (stage == null || cache == null || font == null)
            {
                EditorUtility.DisplayDialog("安装失败", "请检查主界面、Flash 舞台、精灵资源缓存和思源黑体。", "好的");
                return;
            }

            var bindings = new SerializedObject(hud);
            if (reform) InstallPetCenter(stage, reformLayout, cache, font, bindings);
            if (hunt) InstallStarGodHall(stage, huntLayout, cache, font, bindings);
            bindings.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            if (EditorSceneManager.SaveScene(scene))
            {
                string installed = reform && hunt ? "天赋改造阵与星神馆" : reform ? "精灵中心与天赋改造阵" : "星神馆与经典五导师猎星";
                EditorUtility.DisplayDialog("安装完成", installed + "已安装。可从精灵背包进入。", "好的");
            }
        }

        static void InstallPetCenter(RectTransform stage, JObject layout, PetAssetCache cache,
            TMP_FontAsset font, SerializedObject bindings)
        {
            DestroyChildIfExists(stage, "OfficialTalentReformPanel");
            DestroyChildIfExists(stage, "PetCenterInteractLayer");
            DestroyChildIfExists(stage, "HospitalToPetCenter");
            var panel = BuildTalentReform(stage, layout, cache, font);
            var center = CreateLayerGroup("PetCenterInteractLayer", stage);
            center.gameObject.SetActive(false);
            var banner = TravelButton(center, "OpenReform", "精灵中心 · 点击开启「精灵天赋改造阵」", 700, 18, 520, 84);
            var hospital = TravelButton(center, "ToHospital", "前往精灵医院", 1236, 24, 210, 72);
            var machine = CreateImage("MachineHotspot", center, null, Image.Type.Simple);
            machine.color = Color.clear;
            PlaceTopLeft(machine.rectTransform, 140, 40, 480, 420);
            var hotspot = ReformButton(machine);
            var plate = CreamPanel(center, "Nameplate", 240, 86, 260, 44);
            plate.raycastTarget = false;
            ReformLabel(plate.rectTransform, "Label", "精灵天赋改造阵", 22, font);

            // Keep map interactions below the world map, menus and all blocking dialogs.
            var overlay = stage.Find("OfficialWorldMapOverlay");
            center.SetSiblingIndex(overlay != null ? overlay.GetSiblingIndex() : 0);
            Button shortcut = null;
            if (stage.Find("HospitalHealBanner") != null)
            {
                shortcut = TravelButton(stage, "HospitalToPetCenter", "前往精灵中心", 1236, 24, 210, 72);
                shortcut.transform.SetSiblingIndex(center.GetSiblingIndex());
                shortcut.gameObject.SetActive(false);
            }

            bindings.FindProperty("talentReformPanel").objectReferenceValue = panel;
            bindings.FindProperty("petCenterInteractRoot").objectReferenceValue = center.gameObject;
            bindings.FindProperty("petCenterOpenReformBtn").objectReferenceValue = banner;
            bindings.FindProperty("petCenterHotspotBtn").objectReferenceValue = hotspot;
            bindings.FindProperty("petCenterToHospitalBtn").objectReferenceValue = hospital;
            bindings.FindProperty("hospitalToPetCenterBtn").objectReferenceValue = shortcut;

            Button TravelButton(RectTransform parent, string name, string title, int x, int y, int w, int h)
            {
                var face = CreamPanel(parent, name, x, y, w, h);
                ReformLabel(face.rectTransform, "Label", title, 23, font);
                return ReformButton(face);
            }
        }

        internal static void RepairStage2BInteractions(RectTransform stage, TMP_FontAsset font, MainHudController hud)
        {
            var overlay = stage.Find("OfficialWorldMapOverlay");
            using var bindings = new SerializedObject(hud);
            var hall = stage.Find("StarGodHallInteractLayer") as RectTransform;
            if (!hall)
            {
                hall = CreateLayerGroup("StarGodHallInteractLayer", stage);
                hall.gameObject.SetActive(false);
                if (overlay) hall.SetSiblingIndex(overlay.GetSiblingIndex());
                var altar = CreateImage("AltarHotspot", hall, null, Image.Type.Simple);
                altar.color = Color.clear;
                PlaceTopLeft(altar.rectTransform, 460, 152, 530, 540);
                ReformButton(altar);
            }
            var hotspot = hall.Find("AltarHotspot")?.GetComponent<Button>();
            if (!hotspot) throw new System.InvalidOperationException("星神馆入口缺少 AltarHotspot 按钮。");
            bindings.FindProperty("starGodHallInteractRoot").objectReferenceValue = hall.gameObject;
            bindings.FindProperty("starGodHallHotspotBtn").objectReferenceValue = hotspot;
            var center = stage.Find("PetCenterInteractLayer") as RectTransform;
            if (!center)
            {
                center = CreateLayerGroup("PetCenterInteractLayer", stage);
                center.gameObject.SetActive(false);
                if (overlay) center.SetSiblingIndex(overlay.GetSiblingIndex());
                Button Travel(string name, string title, int x, int y, int w, int h)
                {
                    var face = CreamPanel(center, name, x, y, w, h);
                    ReformLabel(face.rectTransform, "Label", title, 23, font);
                    return ReformButton(face);
                }
                Travel("OpenReform", "精灵中心 · 点击开启「精灵天赋改造阵」", 700, 18, 520, 84);
                Travel("ToHospital", "前往精灵医院", 1236, 24, 210, 72);
                var machine = CreateImage("MachineHotspot", center, null, Image.Type.Simple);
                machine.color = Color.clear;
                PlaceTopLeft(machine.rectTransform, 140, 40, 480, 420);
                ReformButton(machine);
                var plate = CreamPanel(center, "Nameplate", 240, 86, 260, 44);
                plate.raycastTarget = false;
                ReformLabel(plate.rectTransform, "Label", "精灵天赋改造阵", 22, font);
            }
            var reform = center.Find("OpenReform")?.GetComponent<Button>();
            var machineButton = center.Find("MachineHotspot")?.GetComponent<Button>();
            var hospital = center.Find("ToHospital")?.GetComponent<Button>();
            if (!reform || !machineButton || !hospital)
                throw new System.InvalidOperationException("精灵中心入口不完整，请检查 PetCenterInteractLayer。");
            bindings.FindProperty("petCenterInteractRoot").objectReferenceValue = center.gameObject;
            bindings.FindProperty("petCenterOpenReformBtn").objectReferenceValue = reform;
            bindings.FindProperty("petCenterHotspotBtn").objectReferenceValue = machineButton;
            bindings.FindProperty("petCenterToHospitalBtn").objectReferenceValue = hospital;
            bindings.ApplyModifiedPropertiesWithoutUndo();
        }

        static void InstallStarGodHall(RectTransform stage, JObject layout, PetAssetCache cache,
            TMP_FontAsset font, SerializedObject bindings)
        {
            DestroyChildIfExists(stage, "OfficialStarHuntPanel");
            DestroyChildIfExists(stage, "StarGodHallInteractLayer");
            var panel = BuildStarHunt(stage, layout, cache, font);
            var hall = CreateLayerGroup("StarGodHallInteractLayer", stage);
            hall.gameObject.SetActive(false);
            var overlay = stage.Find("OfficialWorldMapOverlay");
            hall.SetSiblingIndex(overlay != null ? overlay.GetSiblingIndex() : 0);
            var altar = CreateImage("AltarHotspot", hall, null, Image.Type.Simple);
            altar.color = Color.clear;
            PlaceTopLeft(altar.rectTransform, 460, 152, 530, 540);
            bindings.FindProperty("starHuntPanel").objectReferenceValue = panel;
            bindings.FindProperty("starGodHallInteractRoot").objectReferenceValue = hall.gameObject;
            bindings.FindProperty("starGodHallOpenHuntBtn").objectReferenceValue = null;
            bindings.FindProperty("starGodHallHotspotBtn").objectReferenceValue = ReformButton(altar);
        }

        static Image CreamPanel(RectTransform parent, string name, int x, int y, int w, int h)
        {
            var image = CreateImage(name, parent, LoadCoreSprite("dialog_panel_official.png"), Image.Type.Sliced);
            image.pixelsPerUnitMultiplier = h <= 44 ? 6f : 3f;
            PlaceTopLeft(image.rectTransform, x, y, w, h);
            return image;
        }

        static Button ReformButton(Image image)
        {
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        static TMP_Text ReformLabel(RectTransform parent, string name, string text, int size, TMP_FontAsset font,
            bool light = false)
        {
            var label = CreateText(name, parent, text, size, light ? Color.white : new Color32(58, 31, 10, 255),
                TextAlignmentOptions.Center, font);
            label.fontStyle = FontStyles.Normal;
            label.enableAutoSizing = label.enableWordWrapping = label.raycastTarget = false;
            if (light)
            {
                label.outlineColor = new Color32(87, 48, 14, 255);
                label.outlineWidth = 0.06f;
            }
            StretchFull(label.rectTransform);
            return label;
        }

        static HuntPanel.IdSprite[] LoadStarGodIcons()
        {
            var files = Directory.GetFiles(HuntIcons, "sg_*.png");
            System.Array.Sort(files, System.StringComparer.Ordinal);
            var icons = new HuntPanel.IdSprite[files.Length];
            for (int i = 0; i < files.Length; i++)
            {
                icons[i].Id = int.Parse(Path.GetFileNameWithoutExtension(files[i]).Substring(3));
                icons[i].Sprite = LoadSprite(files[i].Replace('\\', '/'));
                if (icons[i].Sprite == null) throw new FileNotFoundException(files[i]);
            }
            return icons;
        }

        static HuntPanel BuildStarHunt(RectTransform stage, JObject cfg, PetAssetCache cache, TMP_FontAsset font)
        {
            ConfigureSpritesInFolder(HuntArt, SearchOption.AllDirectories);
            var root = CreateLayerGroup("OfficialStarHuntPanel", stage);
            root.gameObject.SetActive(false);
            var frame = CreateLayerGroup("01_Frame_Static", root);
            var core = CreateLayerGroup("02_Core_Classic", root);
            var modern = CreateLayerGroup("03_Modern_Optional", root);
            modern.gameObject.SetActive(false);
            var hunt = CreateLayerGroup("HuntView", core);
            var package = CreateLayerGroup("PackageView", core);
            var modal = CreateLayerGroup("CompoundModal", root);
            frame.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .48f);
            modal.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .58f);

            Sprite Art(string key)
            {
                var sprite = LoadSprite($"{HuntArt}/{key}.png");
                if (sprite == null) throw new FileNotFoundException(key + ".png");
                return sprite;
            }
            Image Picture(RectTransform parent, string key, bool dynamicIcon = false)
            {
                var image = CreateRectImage(key, parent, dynamicIcon ? null : Art(key), cfg[key]);
                image.raycastTarget = false;
                image.preserveAspect = dynamicIcon;
                return image;
            }
            Button Action(RectTransform parent, string key) => ReformButton(Picture(parent, key));
            var ink = new Color32(12, 51, 103, 255);
            TMP_Text Field(RectTransform parent, string key, int size, bool light = true, string text = "")
            {
                var label = ReformLabel(parent, key, text, size, font, light);
                if (!light) label.color = ink;
                PlaceRect(label.rectTransform, cfg[key]);
                return label;
            }
            HuntPanel.Pager Pager(string prefix)
            {
                return new HuntPanel.Pager
                {
                    Prev = ReformButton(CreateRectImage(prefix + "_prev", package, Art("compound_prev"), cfg[prefix + "_prev"])),
                    Next = ReformButton(CreateRectImage(prefix + "_next", package, Art("compound_next"), cfg[prefix + "_next"])),
                    Page = Field(package, prefix + "_page", 22)
                };
            }
            var socket = Art("star_slot_circle");
            var glow = Art("star_selection_circle");
            HuntPanel.Slot[] Slots(RectTransform parent, string key)
            {
                var rects = (JArray)cfg[key];
                var slots = new HuntPanel.Slot[rects.Count];
                bool pet = key == "pkg_pets", gold = key == "compound_slots";
                var sprite = pet ? Art("pkg_slot") : socket;
                var selection = pet ? Art("selection") : glow;
                for (int i = 0; i < slots.Length; i++)
                {
                    var hit = CreateRectImage($"{key}_{i}", parent, null, rects[i]);
                    hit.color = Color.clear;
                    var rt = hit.rectTransform;
                    var face = CreateImage("Frame", rt, sprite, Image.Type.Simple);
                    face.raycastTarget = false;
                    var ring = slots[i].Selection = CreateImage("Selection", rt, selection, Image.Type.Simple);
                    ring.raycastTarget = ring.enabled = false;
                    if (pet)
                    {
                        ring.transform.SetAsFirstSibling();
                        StretchFull(ring.rectTransform, -4, -4);
                        StretchFull(face.rectTransform);
                    }
                    else
                    {
                        PlaceRect(face.rectTransform, cfg["star_slot_circle"]);
                        PlaceRect(ring.rectTransform, cfg["star_selection_circle"]);
                    }
                    slots[i].Button = ReformButton(hit);
                    slots[i].Button.targetGraphic = face;
                    if (key == "hunt_slots") slots[i].Button.transition = Selectable.Transition.None;
                    var icon = slots[i].Icon = CreateImage("Icon", rt, null, Image.Type.Simple);
                    icon.raycastTarget = false;
                    icon.preserveAspect = true;
                    if (pet) StretchFull(icon.rectTransform, 7, 7);
                    else
                    {
                        PlaceRect(icon.rectTransform, cfg["star_slot_icon"]);
                        var label = slots[i].Label = ReformLabel(rt, "Label", "", gold ? 24 : 22, font, true);
                        PlaceRect(label.rectTransform, cfg[gold ? "compound_name" : "star_badge"]);
                        // Keep the name or badge inside the original clickable area.
                        rt.sizeDelta = new Vector2(rt.sizeDelta.x, gold ? 186 : 154);
                    }
                }
                return slots;
            }

            var view = new HuntPanel.View
            {
                HuntGrid = AssetDatabase.LoadAssetAtPath<Texture2D>($"{HuntArt}/hunt_grid.png"),
                BalancePanel = LoadCoreSprite("login_avatar_name.png"),
                BalanceField = LoadSprite($"{PanelsArtRoot}/PetCollectionV1/wild_pet_title.png"),
                StarGodIcons = LoadStarGodIcons(),
                HuntFrame = Picture(frame, "hunt_bg").gameObject,
                PackageFrame = Picture(frame, "pkg_bg").gameObject,
                HuntView = hunt.gameObject,
                PackageView = package.gameObject,
                CompoundModal = modal.gameObject,
                Mentors = new Button[5],
                Glows = new Image[5],
                Costs = new TMP_Text[5],
            };
            Picture(hunt, "fragment_pill");
            for (int i = 0; i < 5; i++)
            {
                if (i > 0) Picture(hunt, $"dim_{i}");
                view.Glows[i] = Picture(hunt, $"glow_{i}");
                view.Mentors[i] = Action(hunt, $"mentor_{i}");
                view.Mentors[i].transition = Selectable.Transition.None;
                var cost = view.Costs[i] = ReformLabel(hunt, $"Cost{i}", "", 24, font, true);
                PlaceRect(cost.rectTransform, cfg["mentor_costs"][i]);
            }
            view.Gold = Field(hunt, "gold_text", 22);
            view.Fragments = Field(hunt, "fragment_text", 24);
            view.Tray = Slots(hunt, "hunt_slots");
            view.Catch = Action(hunt, "btn_catch");
            view.OneKey = Action(hunt, "btn_onekey");
            view.Package = Action(hunt, "btn_package");
            view.Leave = Action(hunt, "btn_leave");
            view.Shortcut = Action(hunt, "btn_compound_shortcut");
            Picture(modern, "btn_quick_hunt");
            Picture(modern, "mc_auto_combine");

            view.Close = Action(package, "pkg_close");
            view.Hunt = Action(package, "pkg_btn_hunt");
            view.Compound = Action(package, "pkg_btn_compound");
            view.AutoFusion = Action(package, "pkg_btn_autofusion");
            view.PetPrev = Action(package, "pkg_btn_l");
            view.PetNext = Action(package, "pkg_btn_r");
            view.Pets = Slots(package, "pkg_pets");
            view.PetName = Field(package, "pkg_pet_name", 32);
            view.PetPower = Field(package, "pkg_pet_power", 26);
            view.Portrait = Picture(package, "pkg_pet_portrait", true);
            view.Wheel = Slots(package, "pkg_wheel");
            Field(package, "pkg_star_title", 32, true, "星神背包");
            Field(package, "pkg_essence_title", 30, true, "星元");
            view.Stars = Slots(package, "pkg_stargod_slots");
            view.Essences = Slots(package, "pkg_essence_slots");
            view.StarPager = Pager("pkg_star");
            view.EssencePager = Pager("pkg_essence");
            view.SelectedIcon = Picture(package, "pkg_detail_icon", true);
            view.Details = Field(package, "pkg_detail_text", 24);
            view.Details.enableWordWrapping = true;
            view.Equip = Action(package, "pkg_action");
            view.EquipText = ReformLabel((RectTransform)view.Equip.transform, "Label", "", 26, font, true);
            view.PackageFrame.SetActive(false);
            view.PackageView.SetActive(false);

            Picture(modal, "compound_bg");
            Field(modal, "compound_title", 30, false, "金色星神");
            view.GoldCells = Slots(modal, "compound_slots");
            var previewSlot = CreateRectImage("compound_preview_slot", modal, socket, cfg["compound_preview_slot"]);
            previewSlot.raycastTarget = false;
            CreateRectImage("Selection", previewSlot.rectTransform, glow, cfg["star_selection_circle"]).raycastTarget = false;
            view.PreviewIcon = Picture(modal, "compound_preview_icon", true);
            view.PreviewName = Field(modal, "compound_preview_name", 28, false);
            view.PreviewDesc = Field(modal, "compound_preview_desc", 22, false);
            view.PreviewDesc.enableWordWrapping = true;
            view.FragmentCount = Field(modal, "compound_frag_text", 26, false);
            view.GoldPager = new HuntPanel.Pager
            {
                Prev = Action(modal, "compound_prev"),
                Next = Action(modal, "compound_next"),
                Page = Field(modal, "compound_page_text", 24)
            };
            view.Exchange = Action(modal, "compound_ok");
            ReformLabel((RectTransform)view.Exchange.transform, "Label", "兑换", 36, font).color =
                new Color32(142, 28, 8, 255);
            view.ModalClose = Action(modal, "compound_close");
            view.CompoundModal.SetActive(false);

            view.Toast = Field(root, "toast_rect", 28);
            view.Toast.enableWordWrapping = true;
            view.Toast.gameObject.SetActive(false);
            var tip = CreateImage("HoverTooltip", root, LoadWhV1Sprite("skill_tip_bg.png"), Image.Type.Sliced);
            tip.raycastTarget = false;
            view.Tooltip = tip.rectTransform;
            PlaceTopLeft(view.Tooltip, 0, 0, 460, 220);
            view.TipText = ReformLabel(view.Tooltip, "Details", "", 24, font, true);
            view.TipText.alignment = TextAlignmentOptions.TopLeft;
            view.TipText.enableWordWrapping = true;
            StretchFull(view.TipText.rectTransform, 24, 24);
            tip.gameObject.SetActive(false);
            var controller = root.gameObject.AddComponent<HuntPanel>();
            controller.Configure(cache, view);
            return controller;
        }

        static Reform BuildTalentReform(RectTransform stage, JObject cfg, PetAssetCache cache, TMP_FontAsset font)
        {
            var root = CreateLayerGroup("OfficialTalentReformPanel", stage);
            root.gameObject.SetActive(false);
            var frame = CreateLayerGroup("01_Frame_Static", root);
            var core = CreateLayerGroup("02_Core_Classic", root);
            var modern = CreateLayerGroup("03_Modern_Optional", root);
            var compare = CreateLayerGroup("CompareModal", root);
            var shared = JObject.Parse(File.ReadAllText(BagLayoutPath))["sprites"];

            Sprite Art(string key)
            {
                var sprite = LoadSprite($"{ReformArt}/{key}.png");
                if (sprite == null) throw new FileNotFoundException(key + ".png");
                return sprite;
            }
            Sprite[] Series(string prefix, int count, int first = 0)
            {
                var sprites = new Sprite[count];
                for (int i = 0; i < count; i++)
                    sprites[i] = LoadSprite("Assets/_Project/" + (string)shared[prefix + (first + i)]);
                return sprites;
            }
            Image Picture(RectTransform parent, string name, JToken rect, Sprite sprite = null)
            {
                var image = CreateRectImage(name, parent, sprite, rect);
                image.raycastTarget = false;
                image.preserveAspect = sprite == null;
                return image;
            }
            Button Action(RectTransform parent, string key, string caption = null, bool light = false)
            {
                var face = Picture(parent, key, cfg[key], Art(key == "btn_replace_new" ? "btn_keep_old" : key));
                if (caption != null) ReformLabel(face.rectTransform, "Label", caption, 27, font, light);
                return ReformButton(face);
            }
            TMP_Text Field(RectTransform parent, string name, JToken rect, int size, bool light = false)
            {
                var label = ReformLabel(parent, name, "", size, font, light);
                PlaceRect(label.rectTransform, rect);
                return label;
            }

            frame.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .48f);
            Picture(frame, "Frame", cfg["frame_bg"], Art("frame_bg"));
            var view = new Reform.View
            {
                Close = Action(core, "btn_close"),
                Prev = Action(core, "btn_left"),
                Next = Action(core, "btn_right"),
                Cultivate = Action(core, "btn_cultivate"),
                Help = Action(modern, "btn_what_is_gift"),
                Elements = Series("elem", 11),
                Roles = Series("role", 6),
                Crests = Series("gift_crest_", 5, 1),
                Up = Art("arrow_up"),
                Down = Art("arrow_down"),
                Same = Art("arrow_same"),
                Portrait = Picture(core, "Portrait", cfg["portrait_rect"]),
                Element = Picture(core, "Element", cfg["attr_rect"]),
                Role = Picture(core, "Role", cfg["job_rect"]),
                Crest = Picture(core, "TierCrest", cfg["gift_crest_rect"]),
                Name = Field(core, "Name", cfg["name_rect"], 26),
                JobName = Field(core, "JobName", cfg["job_text"], 26),
                AttrName = Field(core, "AttrName", cfg["attr_text"], 26),
                Tier = Field(core, "Tier", cfg["gift_tier_rect"], 26),
                Cost = Field(core, "Cost", cfg["cost_rect"], 25),
                Gold = Field(core, "Gold", cfg["gold_rect"], 25),
                Slots = new Button[6],
                Avatars = new Image[6],
                Selections = new Image[6],
                Stars = new Image[40],
                Values = new TMP_Text[8],
                Arrows = new Image[8],
                FinalStats = new TMP_Text[8],
                OldValues = new TMP_Text[8],
                NewValues = new TMP_Text[8]
            };

            var slot = Art("pet_slot_bg");
            var ring = Art("pet_slot_sel");
            for (int i = 0; i < view.Slots.Length; i++)
            {
                var face = Picture(core, $"Slot{i}", cfg["pet_slots"][i], slot);
                view.Slots[i] = ReformButton(face);
                var avatar = view.Avatars[i] = CreateImage("Avatar", face.rectTransform, null, Image.Type.Simple);
                avatar.preserveAspect = true;
                avatar.raycastTarget = false;
                float scale = face.rectTransform.sizeDelta.x / slot.rect.width;
                StretchFull(avatar.rectTransform, 8 * scale, 8 * scale);
                var glow = view.Selections[i] = CreateImage("Selection", face.rectTransform, ring, Image.Type.Simple);
                glow.raycastTarget = false;
                PlaceTopLeft(glow.rectTransform, -scale, -3 * scale, ring.rect.width * scale, ring.rect.height * scale);
            }

            for (int i = 0; i < 8; i++)
            {
                var row = cfg["stat_rows"][i];
                var group = CreateLayerGroup($"Stat{i}", core);
                for (int j = 0; j < 5; j++)
                    view.Stars[i * 5 + j] = Picture(group, $"Star{j}", row["stars"][j]);
                view.Values[i] = Field(group, "Total", row["total_rect"], 29, true);
            }
            view.Toast = ReformLabel(core, "Toast", "", 30, font, true);
            view.Toast.enableWordWrapping = true;
            PlaceTopLeft(view.Toast.rectTransform, 1610, 422, 282, 276);
            view.Toast.gameObject.SetActive(false);

            Action(modern, "btn_extreme").gameObject.SetActive(false);
            var help = CreateLayerGroup("HelpModal", modern);
            help.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .54f);
            var dialog = CreamPanel(help, "Dialog", 500, 400, 920, 320);
            ReformLabel(dialog.rectTransform, "Guide",
                "天赋值决定各项能力的星数，星数越多，能力加成越高。\n"
                + "八项天赋值之和决定天赋等级。\n\n"
                + "一无是处 → 独一无二（十分常见） → 百里挑一\n"
                + "→ 千载难逢 → 万众瞩目 → 王者无敌", 28, font);
            var close = CreateImage("Close", dialog.rectTransform, Art("compare_close"), Image.Type.Simple);
            PlaceTopLeft(close.rectTransform, 848, -8, 72, 72);
            close.preserveAspect = true;
            view.HelpClose = ReformButton(close);
            view.HelpModal = help.gameObject;
            view.HelpModal.SetActive(false);

            compare.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .58f);
            Picture(compare, "Frame", cfg["compare_bg"], Art("compare_bg"));
            view.CompareModal = compare.gameObject;
            view.CompareClose = Action(compare, "compare_close");
            view.ComparePortrait = Picture(compare, "Portrait", cfg["compare_portrait"]);
            view.Power = Field(compare, "Power", cfg["compare_power_delta"], 29);
            view.PreCrest = Picture(compare, "PreCrest", cfg["compare_pre_crest"]);
            view.NextCrest = Picture(compare, "NextCrest", cfg["compare_next_crest"]);
            view.PreTier = Field(compare, "PreTier", cfg["compare_pre_tier"], 40);
            view.NextTier = Field(compare, "NextTier", cfg["compare_next_tier"], 40);
            for (int i = 0; i < 8; i++)
            {
                var row = cfg["compare_rows"][i];
                var group = CreateLayerGroup($"Stat{i}", compare);
                view.FinalStats[i] = Field(group, "StatValue", row["stat_val"], 34);
                view.OldValues[i] = Field(group, "Before", row["old_val"], 34);
                view.Arrows[i] = Picture(group, "Arrow", row["arrow"]);
                view.NewValues[i] = Field(group, "After", row["new_val"], 34);
            }
            view.Keep = Action(compare, "btn_keep_old", "保留旧天赋", true);
            view.Replace = Action(compare, "btn_replace_new", "替换新天赋", true);
            view.CompareModal.SetActive(false);

            var controller = root.gameObject.AddComponent<Reform>();
            controller.Configure(cache, view);
            return controller;
        }
    }
}
