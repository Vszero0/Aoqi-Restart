using System.IO;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.UI;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Editor
{
    /// <summary>
    /// Non-destructive 1:1 Official Flash UI installer for Phase 2 inside WorldScene.unity:
    /// Reads exact 0px-error pixel coordinates from Assets/_Project/Configs/phase2-ui-layout.json
    /// and builds Pet Bag, Pet Warehouse, Tactics Formation, Reward Modal, and Pet Hospital Heal Banner
    /// using 100% genuine Flash SWF sprites (zero makeshift blue pills).
    /// </summary>
    public static partial class Phase2WorldPanelBuilder
    {
        const string ArtUiRoot = "Assets/_Project/ArtUI";
        const string PanelsArtRoot = ArtUiRoot + "/Panels";
        const string TacticsArtRoot = PanelsArtRoot + "/Tactics";
        const string WarehouseV1ArtRoot = PanelsArtRoot + "/WarehouseV1";
        const string ElementsArtRoot = ArtUiRoot + "/Icons/Elements";
        const string RolesArtRoot = ArtUiRoot + "/Icons/Roles";
        const string FontSdfPath = ArtUiRoot + "/Fonts/SourceHanSansCN_SDF.asset";
        const string LayoutConfigPath = "Assets/_Project/Configs/phase2-ui-layout.json";
        const string TacticsLayoutPath = "Assets/_Project/Configs/tactics-1to1-layout.json";
        const string WarehouseV1LayoutPath = "Assets/_Project/Configs/warehouse-v1-layout.json";
        const string WorldScenePath = "Assets/_Project/Scenes/WorldScene.unity";

        [MenuItem("Aoqi/World Flow/Legacy (Overwrites Scene Panels)/Update Warehouse Panel (1:1 V1 Classic)")]
        public static void UpdateWarehouseV1PanelOnlyInteractive()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(WorldScenePath) || !File.Exists(WarehouseV1LayoutPath))
            {
                EditorUtility.DisplayDialog("缺少必要文件", "请确认 WorldScene.unity 与 warehouse-v1-layout.json 均存在。", "好的");
                return;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            ConfigureSpritesInFolder(WarehouseV1ArtRoot, SearchOption.AllDirectories);
            ConfigureSpritesInFolder(ElementsArtRoot, SearchOption.AllDirectories);
            ConfigureSpritesInFolder(RolesArtRoot, SearchOption.AllDirectories);

            var scene = EditorSceneManager.OpenScene(WorldScenePath, OpenSceneMode.Single);
            var hud = Object.FindObjectOfType<MainHudController>(true);
            if (hud == null)
            {
                EditorUtility.DisplayDialog("更新失败", "WorldScene 中未找到 MainHudController。", "好的");
                return;
            }

            var stageRt = FindStageRoot(hud.transform);
            var cnFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontSdfPath);
            var assetCache = hud.GetComponent<PetAssetCache>() ?? hud.gameObject.AddComponent<PetAssetCache>();

            DestroyChildIfExists(stageRt, "OfficialPetWarehousePanel");
            var whCfg = JObject.Parse(File.ReadAllText(WarehouseV1LayoutPath));
            var whCtrl = BuildPetWarehousePanel(stageRt, whCfg, assetCache, cnFont);
            hud.ConfigureWarehousePanel(whCtrl);
            EditorUtility.SetDirty(hud);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            EditorUtility.DisplayDialog(
                "精灵仓库 (1:1 V1经典胶囊仓) 更新完成",
                "已按 0px 校准配置 warehouse-v1-layout.json 重建【OfficialPetWarehousePanel】，并清晰划分为：\n"
                + "• 01_Frame_Static（胶囊穹顶、展示底座、羊皮纸信息底板、底栏）\n"
                + "• 02_Core_Classic（放入背包/精英/放生·取回、信息/能力/星神/资料 4 页签、6×2 胶囊列表与筛选搜索）\n"
                + "• 03_Modern_Optional（锻炼按钮、潜能页签、类型筛选，可随时删除）\n\n"
                + "请直接 Play 从精灵背包点击【仓库】测试！",
                "好的");
        }

        [MenuItem("Aoqi/World Flow/Legacy (Overwrites Scene Panels)/Update Tactics Panel (1:1 Classic)")]
        public static void UpdateTacticsPanelOnlyInteractive()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(WorldScenePath) || !File.Exists(TacticsLayoutPath))
            {
                EditorUtility.DisplayDialog("缺少必要文件", "请确认 WorldScene.unity 与 tactics-1to1-layout.json 均存在。", "好的");
                return;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            ConfigurePanelSprites();

            var scene = EditorSceneManager.OpenScene(WorldScenePath, OpenSceneMode.Single);
            var hud = Object.FindObjectOfType<MainHudController>(true);
            if (hud == null)
            {
                EditorUtility.DisplayDialog("更新失败", "WorldScene 中未找到 MainHudController。", "好的");
                return;
            }

            var stageRt = FindStageRoot(hud.transform);
            var cnFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontSdfPath);
            var assetCache = hud.GetComponent<PetAssetCache>() ?? hud.gameObject.AddComponent<PetAssetCache>();

            DestroyChildIfExists(stageRt, "OfficialTacticsPanel");
            var tacCfg = JObject.Parse(File.ReadAllText(TacticsLayoutPath));
            var tacCtrl = BuildTacticsPanel(stageRt, tacCfg, assetCache, cnFont);
            hud.ConfigureTacticsPanel(tacCtrl);
            EditorUtility.SetDirty(hud);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            EditorUtility.DisplayDialog(
                "战术面板 (1:1 经典版) 更新完成",
                "已按 0px 校准配置 tactics-1to1-layout.json 重建【OfficialTacticsPanel】，并清晰划分为：\n"
                + "• 01_Frame_Static\n"
                + "• 02_Core_Classic\n"
                + "• 03_Modern_Optional（可安全整体删除精简）\n\n"
                + "请直接 Play 测试【战术】按钮与首次点击！",
                "好的");
        }

        [MenuItem("Aoqi/World Flow/Legacy (Overwrites Scene Panels)/Install Phase 2 Panels into WorldScene")]
        public static void InstallIntoWorldSceneInteractive()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(WorldScenePath))
            {
                EditorUtility.DisplayDialog("找不到 WorldScene", "未找到 Assets/_Project/Scenes/WorldScene.unity。", "好的");
                return;
            }
            if (!File.Exists(LayoutConfigPath))
            {
                EditorUtility.DisplayDialog("缺少布局配置", "未找到 " + LayoutConfigPath, "好的");
                return;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            ConfigurePanelSprites();

            var scene = EditorSceneManager.OpenScene(WorldScenePath, OpenSceneMode.Single);
            var hud = Object.FindObjectOfType<MainHudController>(true);
            if (hud == null)
            {
                EditorUtility.DisplayDialog("安装失败", "WorldScene 中未找到 MainHudController。", "好的");
                return;
            }

            var stageRt = FindStageRoot(hud.transform);
            var cnFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontSdfPath);
            InstallIntoStage(hud, stageRt, cnFont);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            EditorUtility.DisplayDialog(
                "Phase 2 1:1 官方面板更新完成",
                "已按 phase2-ui-layout.json 精确像素坐标无损重建【精灵背包】【精灵仓库】【战术布阵】【获得物品弹窗】及【精灵医院回血】！\n\n已彻底修复首次点击与奖励弹窗不弹出的问题，且保留原有底栏与大地图。",
                "太棒了");
        }

        public static void ConfigurePanelSprites()
        {
            ConfigureSpritesInFolder(PanelsArtRoot, SearchOption.AllDirectories);
            ConfigureSpritesInFolder(ElementsArtRoot, SearchOption.AllDirectories);
            ConfigureSpritesInFolder(ArtUiRoot + "/Icons/Items", SearchOption.AllDirectories);
            ConfigureSpritesInFolder(ArtUiRoot + "/Icons/StarGods", SearchOption.AllDirectories);
            ConfigureSpritesInFolder(RolesArtRoot, SearchOption.AllDirectories);
        }

        static void ConfigureSpritesInFolder(string folder, SearchOption option)
        {
            if (!Directory.Exists(folder)) return;
            foreach (string file in Directory.GetFiles(folder, "*.*", option))
            {
                if (!file.EndsWith(".png") && !file.EndsWith(".jpg")) continue;
                string assetPath = file.Replace('\\', '/');
                if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
                {
                    bool dirty = false;
                    if (importer.textureType != TextureImporterType.Sprite)
                    {
                        importer.textureType = TextureImporterType.Sprite;
                        dirty = true;
                    }
                    if (importer.spriteImportMode != SpriteImportMode.Single)
                    {
                        importer.spriteImportMode = SpriteImportMode.Single;
                        dirty = true;
                    }
                    if (importer.maxTextureSize < 2048)
                    {
                        importer.maxTextureSize = 2048;
                        dirty = true;
                    }
                    if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                    {
                        importer.textureCompression = TextureImporterCompression.Uncompressed;
                        dirty = true;
                    }
                    if (folder == HuntArt && assetPath.EndsWith("_circle.png") &&
                        (importer.mipmapEnabled || importer.filterMode != FilterMode.Bilinear ||
                         importer.wrapMode != TextureWrapMode.Clamp || !importer.alphaIsTransparency))
                    {
                        importer.mipmapEnabled = false;
                        importer.filterMode = FilterMode.Bilinear;
                        importer.wrapMode = TextureWrapMode.Clamp;
                        importer.alphaIsTransparency = true;
                        dirty = true;
                    }
                    if (dirty) importer.SaveAndReimport();
                }
            }
        }

        public static void InstallIntoStage(MainHudController hud, RectTransform stageRt, TMP_FontAsset cnFont)
        {
            ConfigurePanelSprites();
            JObject layout = JObject.Parse(File.ReadAllText(LayoutConfigPath));
            var bagCfg = JObject.Parse(File.ReadAllText(BagLayoutPath));

            var assetCache = hud.GetComponent<PetAssetCache>();
            if (assetCache == null) assetCache = hud.gameObject.AddComponent<PetAssetCache>();
            var qiqi = Object.FindObjectOfType<QiqiAssistantController>(true);

            // Cleanly replace only Phase 2 generated roots
            DestroyChildIfExists(stageRt, "HospitalHealBanner");
            DestroyChildIfExists(stageRt, "OfficialPetBagPanel");
            DestroyChildIfExists(stageRt, "OfficialPetWarehousePanel");
            DestroyChildIfExists(stageRt, "OfficialTacticsPanel");
            DestroyChildIfExists(stageRt, "OfficialRewardModal");

            var (hospitalRoot, hospitalBtn) = BuildHospitalHealBanner(stageRt, cnFont);
            var bagCtrl = BuildPetBagPanel(stageRt, bagCfg, assetCache, cnFont);
            JObject whCfg = File.Exists(WarehouseV1LayoutPath)
                ? JObject.Parse(File.ReadAllText(WarehouseV1LayoutPath))
                : (JObject)layout["warehouse"];
            var whCtrl = BuildPetWarehousePanel(stageRt, whCfg, assetCache, cnFont);
            JObject tacCfg = File.Exists(TacticsLayoutPath)
                ? JObject.Parse(File.ReadAllText(TacticsLayoutPath))
                : (JObject)layout["tactics"];
            var tacCtrl = BuildTacticsPanel(stageRt, tacCfg, assetCache, cnFont);
            var rewardCtrl = BuildRewardModal(stageRt, assetCache, cnFont);
            var demoBtn = EnsureDemoGrantButtonInSystemMenu(stageRt, cnFont);

            hud.ConfigurePhase2Panels(bagCtrl, whCtrl, tacCtrl, rewardCtrl, qiqi, hospitalRoot, hospitalBtn, demoBtn);
            EditorUtility.SetDirty(hud);
        }

        static (GameObject root, Button btn) BuildHospitalHealBanner(RectTransform stageRt, TMP_FontAsset cnFont)
        {
            var bg = CreateImage("HospitalHealBanner", stageRt, LoadCoreSprite("dialog_panel_official.png"), Image.Type.Sliced);
            bg.pixelsPerUnitMultiplier = 2.0f;
            PlaceTopLeft(bg.rectTransform, 700f, 18f, 520f, 84f);
            var btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;

            var icon = CreateImage("HealIcon", bg.rectTransform, LoadPanelSprite("bag_btn_heal.png"), Image.Type.Simple);
            icon.preserveAspect = true;
            PlaceTopLeft(icon.rectTransform, 26f, 14f, 106f, 56f);
            icon.raycastTarget = false;

            var lbl = CreateText("Label", bg.rectTransform, "精灵医院 · 点击免费全队回血", 23, new Color(0.36f, 0.18f, 0.04f, 1f), TextAlignmentOptions.MidlineLeft, cnFont);
            lbl.rectTransform.anchorMin = Vector2.zero;
            lbl.rectTransform.anchorMax = Vector2.one;
            lbl.rectTransform.offsetMin = new Vector2(146f, 6f);
            lbl.rectTransform.offsetMax = new Vector2(-18f, -6f);
            lbl.raycastTarget = false;

            bg.gameObject.SetActive(false);
            return (bg.gameObject, btn);
        }

        const string BagLayoutPath = "Assets/_Project/Configs/petbag-v1-layout.json";

        [MenuItem("Aoqi/World Flow/Legacy (Overwrites Scene Panels)/Update Pet Bag Panel (1:1 V1)")]
        public static void UpdateBagV1Only()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var cfg = JObject.Parse(File.ReadAllText(BagLayoutPath));
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            AssetDatabase.Refresh();
            ConfigureSpritesInFolder(PanelsArtRoot + "/PetBagV1", SearchOption.AllDirectories);
            ConfigureSpritesInFolder(ElementsArtRoot, SearchOption.AllDirectories);
            ConfigureSpritesInFolder(ArtUiRoot + "/Icons/Items", SearchOption.AllDirectories);
            ConfigureSpritesInFolder(ArtUiRoot + "/Icons/StarGods", SearchOption.AllDirectories);
            ConfigureSpritesInFolder(RolesArtRoot, SearchOption.AllDirectories);
            var scene = EditorSceneManager.OpenScene(WorldScenePath, OpenSceneMode.Single);
            var hud = Object.FindObjectOfType<MainHudController>(true);
            if (hud == null) throw new System.InvalidOperationException("WorldScene 缺少 MainHudController");
            var stage = FindStageRoot(hud.transform);
            var old = stage.Find("OfficialPetBagPanel");
            var cache = hud.GetComponent<PetAssetCache>() ?? hud.gameObject.AddComponent<PetAssetCache>();
            var controller = BuildPetBagPanel(stage, cfg, cache, AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontSdfPath));
            // Preserve all other Phase 2 references and the original sibling order.
            var binding = new SerializedObject(hud);
            binding.FindProperty("petBagPanel").objectReferenceValue = controller;
            binding.ApplyModifiedPropertiesWithoutUndo();
            if (old != null)
            {
                controller.transform.SetSiblingIndex(old.GetSiblingIndex());
                Object.DestroyImmediate(old.gameObject);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        static PetBagPanelController BuildPetBagPanel(RectTransform stageRt, JObject cfg, PetAssetCache cache, TMP_FontAsset cnFont)
        {
            var sprites = new System.Collections.Generic.Dictionary<string, Sprite>();
            foreach (var field in ((JObject)cfg["sprites"]).Properties())
            {
                var path = "Assets/_Project/" + (string)field.Value;
                sprites.Add(field.Name, LoadSprite(path) ?? throw new FileNotFoundException(path));
            }
            var areas = cfg["areas"];
            var root = CreateLayerGroup("OfficialPetBagPanel", stageRt);
            root.gameObject.SetActive(false);
            var frame = CreateLayerGroup("01_Frame_Static", root);
            var core = CreateLayerGroup("02_Core_Classic", root);
            var modern = CreateLayerGroup("03_Modern_Optional", root);
            var ui = new PetBagPanelController.View();
            Color ink = new Color32(16, 58, 82, 255);
            Color gold = new Color32(255, 227, 104, 255);

            Image Art(RectTransform parent, string key, string sprite = null)
            {
                var img = CreateRectImage(key, parent, sprites[sprite ?? key], areas[key]);
                img.raycastTarget = false;
                return img;
            }
            Image Fill(RectTransform parent, string key, string sprite)
            {
                var img = Art(parent, key, sprite);
                img.type = Image.Type.Filled;
                img.fillMethod = Image.FillMethod.Horizontal;
                img.fillOrigin = 0;
                return img;
            }
            Image Icon(RectTransform parent, string key)
            {
                var img = CreateRectImage(key, parent, null, areas[key]);
                img.preserveAspect = true;
                img.raycastTarget = false;
                return img;
            }
            Button Btn(RectTransform parent, string key, string sprite = null, string caption = null)
            {
                var img = Art(parent, key, sprite);
                img.raycastTarget = true;
                if (caption != null) img.name = caption;
                var button = img.gameObject.AddComponent<Button>();
                button.targetGraphic = img;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                return button;
            }
            TMP_Text Text(RectTransform parent, string key, int size = 26, string value = "", Color? color = null,
                bool wrap = false, float outline = 0f, bool bold = false)
            {
                var text = CreateText(key, parent, value, size, color ?? Color.white,
                    wrap ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Center, cnFont);
                PlaceRect(text.rectTransform, areas[key]);
                text.enableAutoSizing = true;
                text.fontSizeMin = 16;
                text.fontSizeMax = size;
                text.enableWordWrapping = wrap;
                text.raycastTarget = false;
                text.richText = false;
                text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
                if (outline > 0f && color != ink)
                {
                    text.outlineColor = new Color32(10, 24, 53, 255);
                    text.outlineWidth = outline;
                }
                return text;
            }
            Sprite[] Series(string prefix, int count, int start = 0)
            {
                var result = new Sprite[count];
                for (int i = 0; i < count; i++) result[i] = sprites[prefix + (start+i)];
                return result;
            }
            PetBagPanelController.Switch[] Switches(string prefix, int count)
            {
                var result = new PetBagPanelController.Switch[count];
                for (int i = 0; i < count; i++)
                {
                    result[i] = new PetBagPanelController.Switch
                    {
                        Off = Btn(core, prefix + i + "_1"), On = Btn(core, prefix + i + "_2")
                    };
                    result[i].Show(i == 0);
                }
                return result;
            }

            // Full-bleed opaque dark-navy backdrop so WorldScene never peeks out on any aspect ratio.
            var backdrop = CreateImage("BackdropBleed", frame, null, Image.Type.Simple);
            backdrop.color = new Color32(7, 17, 41, 255);
            backdrop.raycastTarget = true;
            backdrop.rectTransform.anchorMin = Vector2.zero;
            backdrop.rectTransform.anchorMax = Vector2.one;
            backdrop.rectTransform.offsetMin = new Vector2(-800f, -500f);
            backdrop.rectTransform.offsetMax = new Vector2(800f, 500f);

            var stageImg = Art(frame, "stage");
            StretchFull(stageImg.rectTransform);
            stageImg.raycastTarget = true;
            Art(frame, "name");
            Art(frame, "frame");
            Art(frame, "pages");
            ui.Close = Btn(core, "close");
            ui.TopModes = new[]
            {
                new PetBagPanelController.Switch { Off = Btn(core, "top_info_1"), On = Btn(core, "top_info_2") },
                new PetBagPanelController.Switch { Off = Btn(core, "top_dev_1"), On = Btn(core, "top_dev_2") }
            };
            ui.TopModes[0].Show(true);
            ui.TopModes[1].Show(false);
            ui.Tabs = Switches("tab", 3);
            ui.Pages = Switches("page", 5);
            ui.Prev = Btn(core, "btnL");
            ui.Next = Btn(core, "btnR");
            ui.Sort = Btn(core, "btnSort");
            ui.Heal = Btn(core, "btnHeal");
            ui.Tactics = Btn(core, "btnFormation");
            ui.Warehouse = Btn(core, "btnVipPetHouse");
            ui.Summary = Text(core, "summary", 26);
            ui.PageExtra = Text(core, "pageExtra", 24);
            ui.Empty = Text(core, "empty", 34, "背包里还没有精灵").gameObject;
            ui.Empty.SetActive(false);

            var view = CreateLayerGroup("ViewModule", core);
            ui.Showcase = view.gameObject;
            ui.Portrait = Icon(view, "portrait");
            ui.Name = Text(view, "petName", 38, color: Color.white);
            ui.Name.enableAutoSizing = false;
            Art(view, "badges");
            ui.Element = Icon(view, "element");
            ui.Role = Icon(view, "role");
            ui.Elements = Series("elem", 11);
            ui.Roles = Series("role", 6);
            ui.Store = Btn(view, "store");
            ui.Elite = Btn(view, "elite", "btn_elite_off");
            ui.EliteOn = sprites["btn_elite_on"];
            ui.EliteOff = sprites["btn_elite_off"];
            ui.Release = Btn(view, "release", "btn_release");

            var info = CreateLayerGroup("InfoModule", core);
            var ability = CreateLayerGroup("AbilitySubModule", core);
            var detail = CreateLayerGroup("DetailSubModule", core);
            ui.Panels = new[] { info.gameObject, ability.gameObject, detail.gameObject };
            ability.gameObject.SetActive(false);
            detail.gameObject.SetActive(false);
            PetBagPanelController.Number Digits(string key, string prefix, RectTransform parent = null)
            {
                var r = areas[key];
                var cells = new Image[10];
                for (int i = 0; i < cells.Length; i++)
                {
                    cells[i] = Icon(parent ?? info, key);
                    cells[i].enabled = false;
                }
                return new PetBagPanelController.Number
                {
                    Area = new Rect((float)r["x"], (float)r["y"], (float)r["w"], (float)r["h"]),
                    Cells = cells, Glyphs = Series(prefix, 10)
                };
            }
            Art(info, "info");
            Art(info, "power");
            ui.ClassicExp = Text(info, "classicExp", 26, color: ink);
            ui.ClassicExp.gameObject.SetActive(false);
            ui.Power = Digits("powerDigits", "pow");
            ui.LevelText = Text(info, "level", 28, color: ink);
            ui.LevelText.name = "LevelText";
            ui.LevelText.enableAutoSizing = false;
            PlaceTopLeft(ui.LevelText.rectTransform, 1210, 256, 188, 48);
            Art(info, "levelBar");
            Art(info, "giftBar");
            Art(info, "starBar");
            ui.Exp = Fill(info, "levelBar", "expFull");
            ui.Talent = Fill(info, "giftBar", "expFull");
            ui.Stars = Fill(info, "starBar", "expFull");
            ui.Crests = Series("gift_crest_", 5, 1);
            ui.Crest = Icon(info, "crest");
            ui.Gift = Text(info, "gift", 28, color: ink);
            ui.StarCount = Text(info, "stars", 28, color: ink);
            ui.Magic = sprites["skill_card_normal_magic"];
            ui.Physical = sprites["skill_card_normal_phys"];
            ui.NormalCard = Art(info, "normal", "skill_card_normal_magic");
            ui.SuperCard = Art(info, "super", "skill_card_super");
            ui.NormalCard.raycastTarget = ui.SuperCard.raycastTarget = true;
            ui.NormalName = Text(info, "normalName", 26, color: gold, outline: .16f);
            ui.SuperName = Text(info, "superName", 26, color: gold, outline: .16f);

            Art(ability, "ability");
            Text(ability, "talentTitle", 26, "天赋", ink);
            string[] names = { "物攻", "物防", "魔攻", "魔防", "超攻", "超防", "生命", "速度" };
            ui.Values = new TMP_Text[8];
            ui.TalentStars = new Image[40];
            ui.Gold = sprites["talent_gold"];
            ui.Blank = sprites["talent_empty"];
            for (int i = 0; i < names.Length; i++)
            {
                Text(ability, "stat"+i, 25, names[i]);
                ui.Values[i] = Text(ability, "value"+i, 26);
                Text(ability, "bonus"+i, 25, "+0");
                for (int j = 0; j < 5; j++)
                    ui.TalentStars[i*5+j] = Art(ability, $"star{i}_{j}", "talent_empty");
            }

            Art(detail, "detail");
            ui.Id = Text(detail, "number", 26);
            ui.Height = Text(detail, "height", 26);
            ui.Weight = Text(detail, "weight", 26);
            ui.Hobby = Text(detail, "hobby", 26);
            ui.Place = Text(detail, "place", 25, wrap: true);
            var viewport = CreateLayerGroup("StoryViewport", detail);
            PlaceRect(viewport, areas["story"]);
            viewport.gameObject.AddComponent<RectMask2D>();
            ui.Story = viewport.gameObject.AddComponent<ScrollRect>();
            ui.Story.horizontal = false;
            ui.Story.movementType = ScrollRect.MovementType.Clamped;
            ui.Story.viewport = viewport;
            ui.Description = Text(viewport, "story", 25, wrap: true);
            ui.Description.lineSpacing = 4f;
            ui.Description.enableAutoSizing = false;
            ui.Description.raycastTarget = true;
            ui.Story.content = ui.Description.rectTransform;
            ui.Story.content.anchoredPosition = Vector2.zero;

            var list = CreateLayerGroup("ListModule", core);
            ui.NormalSlot = sprites["slot"];
            ui.SelectedSlot = sprites["selected"];
            ui.Slots = new PetBagPanelController.Slot[12];
            for (int i = 0; i < ui.Slots.Length; i++)
            {
                var ball = CreateLayerGroup("ball"+i, list);
                var button = Btn(ball, "slot"+i, "slot");
                var body = CreateLayerGroup("Pet", ball);
                var mask = Art(body, "avatar"+i, "avatarMask");
                mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                var avatar = CreateImage("Avatar", mask.rectTransform, null, Image.Type.Simple);
                StretchFull(avatar.rectTransform);
                avatar.preserveAspect = true;
                avatar.raycastTarget = false;
                Art(body, "hp"+i, "hp");
                var slotNameTxt = Text(body, "slotName"+i, 28);
                slotNameTxt.enableAutoSizing = false;
                var slotLvTxt = Text(body, "lvText"+i, 28, outline: .26f);
                slotLvTxt.enableAutoSizing = false;
                var slotHpTxt = Text(body, "health"+i, 24);
                slotHpTxt.enableAutoSizing = false;
                ui.Slots[i] = new PetBagPanelController.Slot
                {
                    Background = button.image, Button = button, Avatar = avatar, Content = body.gameObject,
                    Hp = Fill(body, "hpFull"+i, "hpFull"), Deployed = Art(body, "deployed"+i, "deployed").gameObject,
                    Name = slotNameTxt, Level = slotLvTxt, Health = slotHpTxt
                };
                body.gameObject.SetActive(false);
            }

            var devLevel = CreateLayerGroup("DevLevelSubModule", core);
            Art(devLevel, "dev_level");
            Art(devLevel, "dev_lv_bar", "dev_bar_bg");
            ui.DevLevelBarFill = Fill(devLevel, "dev_lv_bar", "dev_bar_fill");
            ui.DevLevelPowerText = Text(devLevel, "dev_lv_bar", 22, "0/0", outline: .26f);
            ui.DevLevelPowerText.enableAutoSizing = false;
            ui.DevLevelDigits = Digits("dev_lv_digits", "dev_lv", devLevel);
            var devGift = CreateLayerGroup("DevGiftSubModule", core);
            Art(devGift, "dev_gift");
            Art(devGift, "dev_gf_bar", "dev_bar_bg");
            ui.DevGiftBarFill = Fill(devGift, "dev_gf_bar", "dev_bar_fill");
            ui.DevGiftPowerText = Text(devGift, "dev_gf_bar", 22, "0/0", outline: .26f);
            ui.DevGiftPowerText.enableAutoSizing = false;
            ui.DevGiftTexts = Series("dev_gift_txt", 5);
            ui.DevGiftIcons = Series("dev_gift_ic", 5);
            ui.DevGiftCrest = CreateImage("DevGiftCrest", devGift, ui.DevGiftIcons[1], Image.Type.Simple);
            ui.DevGiftCrest.preserveAspect = true;
            ui.DevGiftCrest.raycastTarget = false;
            PlaceRect(ui.DevGiftCrest.rectTransform, areas["dev_gift_ic"]);
            ui.DevGiftArtText = CreateImage("DevGiftArtText", devGift, ui.DevGiftTexts[1], Image.Type.Simple);
            ui.DevGiftArtText.preserveAspect = true;
            ui.DevGiftArtText.raycastTarget = false;
            PlaceRect(ui.DevGiftArtText.rectTransform, areas["dev_gift_txt"]);
            var devStar = CreateLayerGroup("DevStarGodSubModule", core);
            Art(devStar, "dev_stargod");
            Art(devStar, "dev_sg_bar", "dev_bar_bg");
            ui.DevStarBarFill = Fill(devStar, "dev_sg_bar", "dev_bar_fill");
            ui.DevStarPowerText = Text(devStar, "dev_sg_bar", 22, "0/5", outline: .26f);
            ui.DevStarPowerText.enableAutoSizing = false;
            var devProf = CreateLayerGroup("DevProficientSubModule", modern);
            Art(devProf, "dev_proficient");
            var devProfAct = CreateImage("DevProfAction", devProf, null, Image.Type.Simple);
            devProfAct.color = Color.clear;
            PlaceTopLeft(devProfAct.rectTransform, 1180f, 540f, 500f, 110f);
            var devProfBtn = devProfAct.gameObject.AddComponent<Button>();
            devProfBtn.name = "潜能培养";

            var devItem = CreateLayerGroup("DevItemSubModule", core);
            Art(devItem, "dev_item");
            ui.DevItemPageText = CreateText("DevItemPage", devItem, "1 / 1", 24, Color.white, TextAlignmentOptions.Center, cnFont);
            PlaceTopLeft(ui.DevItemPageText.rectTransform, 1380f, 642f, 100f, 34f);
            ui.DevItemPageText.fontStyle = FontStyles.Normal;
            ui.DevItemPageText.enableAutoSizing = ui.DevItemPageText.raycastTarget = false;
            ui.DevPanels = new[] { devLevel.gameObject, devGift.gameObject, devStar.gameObject, devProf.gameObject, devItem.gameObject };
            foreach (var dp in ui.DevPanels) dp.SetActive(false);

            ui.DevTabs = new[]
            {
                new PetBagPanelController.Switch { Off = Btn(core, "devTab0_1"), On = Btn(core, "devTab0_2") },
                new PetBagPanelController.Switch { Off = Btn(core, "devTab1_1"), On = Btn(core, "devTab1_2") },
                new PetBagPanelController.Switch { Off = Btn(core, "devTab2_1"), On = Btn(core, "devTab2_2") },
                new PetBagPanelController.Switch { Off = Btn(modern, "devTab3_1"), On = Btn(modern, "devTab3_2") },
                new PetBagPanelController.Switch { Off = Btn(core, "devTab4_1"), On = Btn(core, "devTab4_2") }
            };
            foreach (var dt in ui.DevTabs) { dt.Off.gameObject.SetActive(false); dt.On.gameObject.SetActive(false); }

            var extraView = CreateLayerGroup("ViewModule", modern);
            var extraInfo = CreateLayerGroup("InfoModule", modern);
            ui.ModernView = extraView.gameObject;
            ui.ModernInfo = extraInfo.gameObject;
            var optTab3 = Btn(modern, "tab3_1", caption: "评价");
            ui.OptionalInfoTab = optTab3.gameObject;
            var godBtn = Btn(extraInfo, "god", caption: "神属GO");
            var evolveBtn = Btn(extraInfo, "evolve", caption: "神职GO");
            godBtn.gameObject.SetActive(false);
            evolveBtn.gameObject.SetActive(false);
            ui.Optional = new[]
            {
                Btn(extraView, "follow", caption: "跟随"), Btn(extraView, "ride", caption: "坐骑"),
                optTab3, Btn(extraInfo, "perfect", caption: "特惠养成"),
                Btn(extraInfo, "share", caption: "晒一晒"), godBtn, evolveBtn,
                Btn(extraInfo, "default", caption: "默认显示详细信息"),
                Btn(extraInfo, "limit", caption: "极限战斗力"), Btn(extraInfo, "potential", caption: "潜能"),
                devProfBtn
            };
            Art(extraInfo, "potentialBar");
            // The optional potential button has its own baked suffix. Stretch a clean
            // scanline from the same pill vertically to preserve the horizontal gradient.
            var cover = CreateLayerGroup("PotentialValueBackground", extraInfo).gameObject.AddComponent<RawImage>();
            cover.texture = sprites["potential"].texture;
            cover.uvRect = new Rect(210f / 337f, 77f / 81f, 50f / 337f, 1f / 81f);
            cover.raycastTarget = false;
            PlaceTopLeft(cover.rectTransform, 1660, 372, 50, 44);
            var potential = Text(extraInfo, "potentialValue", 23, "—", ink);
            PlaceTopLeft(potential.rectTransform, 1578, 370, 188, 48);
            ui.ExtremePower = Digits("limitDigits", "pow", extraInfo);
            ui.Toast = Text(core, "toast", 24, color: gold, outline: .22f);
            ui.Cultivation = BuildCultivation(root, devLevel, devGift, devStar, devItem, cnFont, sprites, cfg);
            ui.Cultivation.OptionalLayer = modern.gameObject;
            ui.Cultivation.ClassicItemPosition = ((RectTransform)ui.DevTabs[3].Off.transform).anchoredPosition;
            // Place SkillTooltip directly on panel root as the last sibling (after 03_Modern_Optional & modals)
            // so it always renders strictly above both Classic and Modern_Optional layers.
            var tip = Art(root, "tip", "skill_tip_bg");
            tip.name = "SkillTooltip";
            tip.type = Image.Type.Sliced;
            ui.Tip = tip.rectTransform;
            ui.Tag = Art(ui.Tip, "tipTag", "skill_tip_tag_magic");
            ui.Tag.preserveAspect = true;
            ui.Tags = new[] { sprites["skill_tip_tag_phys"], sprites["skill_tip_tag_magic"], sprites["skill_tip_tag_super"] };
            ui.Title = Text(ui.Tip, "tipTitle", 30);
            ui.Title.alignment = TextAlignmentOptions.TopLeft;
            ui.Lore = Text(ui.Tip, "tipText", 25, color: new Color32(255, 204, 0, 255), wrap: true);
            ui.Tip.gameObject.SetActive(false);
            var ctrl = root.gameObject.AddComponent<PetBagPanelController>();
            ctrl.ConfigureV1(cache, ui);
            return ctrl;
        }

        static PetWarehousePanelController BuildPetWarehousePanel(RectTransform stageRt, JObject cfg, PetAssetCache cache, TMP_FontAsset cnFont)
        {
            var rootGo = new GameObject("OfficialPetWarehousePanel", typeof(RectTransform));
            rootGo.transform.SetParent(stageRt, false);
            var rootRt = rootGo.GetComponent<RectTransform>();
            StretchFull(rootRt);

            var gStatic = CreateLayerGroup("01_Frame_Static", rootRt);
            var gCore = CreateLayerGroup("02_Core_Classic", rootRt);
            var gOptional = CreateLayerGroup("03_Modern_Optional", rootRt);

            var staticSec = (JObject)cfg["static"];
            var coreSec = (JObject)cfg["core"];
            var optSec = (JObject)cfg["modern_optional"];

            Rect Bounds(JToken r) => new Rect(r.Value<float>("x"), r.Value<float>("y"), r.Value<float>("w"), r.Value<float>("h"));
            PetWarehousePanelController.StateArt State(Image target, JToken on, JToken off) =>
                new PetWarehousePanelController.StateArt
                {
                    Target = target, On = LoadWhV1Sprite(on.Value<string>("file")), Off = LoadWhV1Sprite(off.Value<string>("file")),
                    Active = Bounds(on), Idle = Bounds(off)
                };

            var art = new PetWarehousePanelController.WarehouseVisuals
            {
                Level = Bounds(coreSec["level_digits"]), Power = Bounds(coreSec["power_digits"]),
                Gold = LoadWhV1Sprite("talent_gold.png"), Empty = LoadWhV1Sprite("talent_empty.png"),
                Tabs = new PetWarehousePanelController.StateArt[8]
            };
            void Fit(TMP_Text text, float min)
            {
                text.fontSizeMax = text.fontSize;
                text.fontSizeMin = min;
                text.enableAutoSizing = true;
                text.enableWordWrapping = false;
                text.raycastTarget = false;
            }

            // === 01_Frame_Static ===
            var dim = CreateImage("BackdropDim", gStatic, null, Image.Type.Simple);
            dim.color = new Color(0f, 0f, 0f, 0.56f);
            StretchFull(dim.rectTransform);

            var panelBg = CreateRectImage("PanelBg", gStatic, LoadWhV1Sprite(staticSec["panel_bg"].Value<string>("file")), staticSec["panel_bg"]);
            panelBg.raycastTarget = true;
            var viewBg = CreateRectImage("ViewBg", gStatic, LoadWhV1Sprite(staticSec["view_bg"].Value<string>("file")), staticSec["view_bg"]);
            viewBg.raycastTarget = false;
            var infoCardBg = CreateRectImage("InfoCardBg", gStatic, LoadWhV1Sprite(staticSec["info_card_bg"].Value<string>("file")), staticSec["info_card_bg"]);
            infoCardBg.raycastTarget = false;
            var listBg = CreateRectImage("ListBg", gStatic, LoadWhV1Sprite(staticSec["list_bg"].Value<string>("file")), staticSec["list_bg"]);
            listBg.raycastTarget = false;

            // === 02_Core_Classic ===
            var closeBtn = CreateRectImage("Btn_Close", gCore, LoadWhV1Sprite(coreSec["btn_close"].Value<string>("file")), coreSec["btn_close"]).gameObject.AddComponent<Button>();

            // Official Element (0..10) & Classic Role (0..5) icon arrays
            var elemFileMap = new[]
            {
                "elem_03.png", "elem_04.png", "elem_02.png", "elem_11.png",
                "elem_08.png", "elem_14.png", "elem_13.png", "elem_05.png",
                "elem_06.png", "elem_07.png", "elem_09.png"
            };
            var elementByEnum = new Sprite[elemFileMap.Length];
            for (int e = 0; e < elemFileMap.Length; e++)
                elementByEnum[e] = LoadElementSprite(elemFileMap[e]);

            // Aoqi.Core.Role enum: { 肉盾=0, 利爪=1, 平衡=2, 治疗=3, 魔法=4, 射击=5 }
            // Official Flash jobtype_res: R1=利爪, R2=魔法, R3=射击, R4=治疗, R5=平衡, R6=肉盾
            var roleFileMap = new[] { "role_06.png", "role_01.png", "role_05.png", "role_04.png", "role_02.png", "role_03.png" };
            var roleByEnum = new Sprite[roleFileMap.Length];
            for (int r = 0; r < roleFileMap.Length; r++)
                roleByEnum[r] = LoadRoleSprite(roleFileMap[r]);

            // --- Left Showcase (ViewModule) ---
            var viewFolder = CreateLayerGroup("Left_ViewModule", gCore);
            var darkBrown = new Color(0x4A / 255f, 0x2A / 255f, 0x0C / 255f, 1f);
            var bodyBrown = new Color(0x3C / 255f, 0x24 / 255f, 0x0E / 255f, 1f);

            var pNameTxt = CreateText("PetName", viewFolder, "精灵仓库为空", 27, darkBrown, TextAlignmentOptions.Center, cnFont);
            pNameTxt.fontStyle = FontStyles.Bold;
            PlaceRect(pNameTxt.rectTransform, coreSec["pet_name_rect"]);
            Fit(pNameTxt, 18);
            pNameTxt.richText = false;

            var pPortrait = CreateImage("PetPortrait", viewFolder, null, Image.Type.Simple);
            pPortrait.preserveAspect = true;
            PlaceRect(pPortrait.rectTransform, coreSec["pet_portrait"]);
            pPortrait.raycastTarget = false;

            var pElemImg = CreateImage("ElemBadge", viewFolder, null, Image.Type.Simple);
            pElemImg.preserveAspect = true;
            PlaceRect(pElemImg.rectTransform, coreSec["pet_elem_badge"]);
            pElemImg.raycastTarget = false;
            pElemImg.enabled = false;

            var pRoleImg = CreateImage("RoleBadge", viewFolder, null, Image.Type.Simple);
            pRoleImg.preserveAspect = true;
            PlaceRect(pRoleImg.rectTransform, coreSec["pet_role_badge"]);
            pRoleImg.raycastTarget = false;
            pRoleImg.enabled = false;

            var toBagBtn = CreateRectImage("Btn_ToBag", viewFolder, LoadWhV1Sprite(coreSec["btn_to_bag"].Value<string>("file")), coreSec["btn_to_bag"]).gameObject.AddComponent<Button>();

            var eliteOffSp = LoadWhV1Sprite(coreSec["btn_elite_off"].Value<string>("file"));
            var eliteOnSp = LoadWhV1Sprite(coreSec["btn_elite_on"].Value<string>("file"));
            var eliteImg = CreateRectImage("Btn_EliteToggle", viewFolder, eliteOffSp, coreSec["btn_elite_off"]);
            var eliteBtn = eliteImg.gameObject.AddComponent<Button>();
            eliteBtn.targetGraphic = eliteImg;

            var relSp = LoadWhV1Sprite(coreSec["btn_release"].Value<string>("file"));
            var restSp = LoadWhV1Sprite(coreSec["btn_restore"].Value<string>("file"));
            var relImg = CreateRectImage("Btn_ReleaseOrRestore", viewFolder, relSp, coreSec["btn_release"]);
            var relBtn = relImg.gameObject.AddComponent<Button>();
            relBtn.targetGraphic = relImg;
            art.Elite = State(eliteImg, coreSec["btn_elite_on"], coreSec["btn_elite_off"]);
            art.Release = State(relImg, coreSec["btn_restore"], coreSec["btn_release"]);

            // Optional: 锻炼 button (03_Modern_Optional)
            var trainBtn = CreateRectImage("Btn_Train", gOptional, LoadWhV1Sprite(optSec["btn_train"].Value<string>("file")), optSec["btn_train"]).gameObject.AddComponent<Button>();

            // --- Top-Right InfoModule (5 Official Classic Tabs) ---
            var infoFolder = CreateLayerGroup("TopRight_InfoModule", gCore);

            // Tab 0 Page: 信息
            var pageInfo = CreateLayerGroup("Page_Info", infoFolder);
            var pageInfoBg = CreateRectImage("Bg", pageInfo, LoadWhV1Sprite(coreSec["page_info_bg"].Value<string>("file")), coreSec["page_info_bg"]);
            pageInfoBg.raycastTarget = false;

            var expBg = CreateRectImage("ExpBarBg", pageInfo, LoadWhV1Sprite(coreSec["expbar_bg"].Value<string>("file")), coreSec["expbar_bg"]);
            expBg.raycastTarget = false;
            var expFillImg = CreateImage("ExpBarFill", expBg.rectTransform, LoadWhV1Sprite(coreSec["expbar_fill"].Value<string>("file")), Image.Type.Simple);
            StretchFull(expFillImg.rectTransform);
            expFillImg.type = Image.Type.Filled;
            expFillImg.fillMethod = Image.FillMethod.Horizontal;
            expFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            expFillImg.raycastTarget = false;

            var expTxt = CreateText("ExpText", pageInfo, "", 21, Color.white, TextAlignmentOptions.Center, cnFont);
            expTxt.fontStyle = FontStyles.Bold;
            PlaceRect(expTxt.rectTransform, coreSec["info_exp_text"]);
            expTxt.outlineColor = new Color32(10, 20, 40, 255);
            expTxt.outlineWidth = 0.4f;
            Fit(expTxt, 13);

            var lvSprites = new Sprite[10];
            var powSprites = new Sprite[10];
            for (int d = 0; d < 10; d++)
            {
                lvSprites[d] = LoadWhV1Sprite($"lv_digit_{d}.png");
                powSprites[d] = LoadWhV1Sprite($"pow_digit_{d}.png");
            }

            Image[] Digits(string key, Sprite zero)
            {
                var images = new Image[coreSec[key].Value<int>("count")];
                for (int i = 0; i < images.Length; i++)
                {
                    var img = CreateRectImage($"{key}_{i}", pageInfo, zero, coreSec[key]);
                    img.raycastTarget = false;
                    img.enabled = false;
                    images[i] = img;
                }
                return images;
            }
            var lvImgs = Digits("level_digits", lvSprites[0]);
            var powImgs = Digits("power_digits", powSprites[0]);

            var giftCrests = new Sprite[5];
            for (int g = 0; g < 5; g++) giftCrests[g] = LoadWhV1Sprite($"gift_crest_{g + 1}.png");
            var giftCrestImg = CreateRectImage("GiftCrest", pageInfo, giftCrests[1], coreSec["gift_crest"]);
            giftCrestImg.preserveAspect = true;
            giftCrestImg.raycastTarget = false;

            var giftTxt = CreateText("GiftTierText", pageInfo, "百里挑一", 24, bodyBrown, TextAlignmentOptions.Center, cnFont);
            giftTxt.fontStyle = FontStyles.Bold;
            PlaceRect(giftTxt.rectTransform, coreSec["info_gift_text"]);
            giftTxt.raycastTarget = false;

            var starPowTxt = CreateText("StarPowerText", pageInfo, "0", 24, bodyBrown, TextAlignmentOptions.MidlineLeft, cnFont);
            starPowTxt.fontStyle = FontStyles.Bold;
            PlaceRect(starPowTxt.rectTransform, coreSec["info_star_text"]);
            starPowTxt.raycastTarget = false;

            var profStaticTxt = CreateText("ProficientPlaceholder", pageInfo, "无", 24, bodyBrown, TextAlignmentOptions.Center, cnFont);
            PlaceRect(profStaticTxt.rectTransform, coreSec["info_potential_text"]);
            profStaticTxt.raycastTarget = false;

            var skillContainer = CreateLayerGroup("skillIconContainer", pageInfo);
            TMP_Text SkillCard(string name, int index)
            {
                var spec = coreSec["skill_cards"][index];
                var card = CreateRectImage(name, skillContainer, LoadWhV1Sprite(spec.Value<string>("file")), spec);
                card.raycastTarget = true;
                card.preserveAspect = true;
                if (index == 0)
                {
                    art.NormalCard = card;
                    art.NormalMagic = card.sprite;
                    art.NormalPhys = LoadWhV1Sprite(spec.Value<string>("physical"));
                }
                else art.SuperCard = card;
                var color = new Color32(255, (byte)(index == 0 ? 204 : 255), 0, 255);
                var label = CreateText("Skill", card.rectTransform, "", 24, color, TextAlignmentOptions.Center, cnFont);
                label.fontStyle = FontStyles.Bold;
                label.outlineColor = new Color32(10, 20, 40, 255);
                label.outlineWidth = .16f;
                Rect plate = Bounds(spec["nameplate"]);
                float scale = spec.Value<float>("scale");
                PlaceTopLeft(label.rectTransform, plate.x * scale, plate.y * scale, plate.width * scale, plate.height * scale);
                Fit(label, 15);
                label.enableWordWrapping = true;
                label.maxVisibleLines = 2;
                return label;
            }
            var skillsTxt = SkillCard("NormalSkillCard", 0);
            art.SuperSkill = SkillCard("SuperSkillCard", 1);
            art.EmptyMessage = CreateText("EmptyMessage", infoFolder, "", 26, bodyBrown, TextAlignmentOptions.Center, cnFont);
            PlaceTopLeft(art.EmptyMessage.rectTransform, 890, 360, 600, 60);
            Fit(art.EmptyMessage, 20);

            // Tab 1 Page: 能力 (8 Classic Stats)
            var pageAbility = CreateLayerGroup("Page_Ability", infoFolder);
            var pageAbBg = CreateRectImage("Bg", pageAbility, LoadWhV1Sprite(coreSec["page_ability_bg"].Value<string>("file")), coreSec["page_ability_bg"]);
            pageAbBg.raycastTarget = false;

            var abFieldMap = (JObject)coreSec["ability_fields"];
            var abSpecs = new (string key, Stat stat)[]
            {
                ("patt", Stat.PAtk), ("pdef", Stat.PDef), ("matt", Stat.MAtk), ("mdef", Stat.MDef),
                ("satt", Stat.SAtk), ("sdef", Stat.SDef), ("hp", Stat.Hp), ("speed", Stat.Speed)
            };
            var abRows = new PetWarehousePanelController.AbilityRowRefs[abSpecs.Length];
            for (int i = 0; i < abSpecs.Length; i++)
            {
                var (key, st) = abSpecs[i];
                var fObj = (JObject)abFieldMap[key];
                var vTxt = CreateText($"Val_{key}", pageAbility, "0", 23, bodyBrown, TextAlignmentOptions.MidlineLeft, cnFont);
                vTxt.fontStyle = FontStyles.Bold;
                PlaceRect(vTxt.rectTransform, fObj["val"]);
                vTxt.raycastTarget = false;

                var sTxt = CreateText($"Star_{key}", pageAbility, "+0", 22, new Color(0.10f, 0.36f, 0.72f, 1f), TextAlignmentOptions.MidlineLeft, cnFont);
                sTxt.fontStyle = FontStyles.Bold;
                PlaceRect(sTxt.rectTransform, fObj["star"]);
                sTxt.raycastTarget = false;

                var stars = new Image[5];
                Rect row = Bounds(fObj["gift"]);
                for (int j = 0; j < stars.Length; j++)
                {
                    stars[j] = CreateImage($"Talent_{key}_{j}", pageAbility, art.Empty, Image.Type.Simple);
                    PlaceTopLeft(stars[j].rectTransform, row.x + 30 * j, row.y, 29, 27);
                    stars[j].raycastTarget = false;
                }

                abRows[i] = new PetWarehousePanelController.AbilityRowRefs
                {
                    StatType = st,
                    ValueText = vTxt,
                    StarBonusText = sTxt,
                    TalentStars = stars
                };
            }
            pageAbility.gameObject.SetActive(false);

            // Tab 2 Page: 星神
            var pageStarGod = CreateLayerGroup("Page_StarGod", infoFolder);
            var pageSgBg = CreateRectImage("Bg", pageStarGod, LoadWhV1Sprite(coreSec["page_stargod_bg"].Value<string>("file")), coreSec["page_stargod_bg"]);
            pageSgBg.raycastTarget = false;
            var sgGoBtn = CreateRectImage("Btn_GotoStarGod", pageStarGod, LoadWhV1Sprite(coreSec["btn_goto_stargod"].Value<string>("file")), coreSec["btn_goto_stargod"]).gameObject.AddComponent<Button>();
            var sgNumTxt = CreateText("StarGodCount", pageStarGod, "0/5", 25, Color.white, TextAlignmentOptions.Center, cnFont);
            sgNumTxt.fontStyle = FontStyles.Bold;
            PlaceRect(sgNumTxt.rectTransform, coreSec["stargod_num_rect"]);
            sgNumTxt.raycastTarget = false;
            art.StarStatus = CreateText("StarStatus", pageStarGod, "", 21, Color.white, TextAlignmentOptions.Center, cnFont);
            PlaceTopLeft(art.StarStatus.rectTransform, 1350, 390, 148, 60);
            art.StarStatus.raycastTarget = false;
            pageStarGod.gameObject.SetActive(false);

            // Tab 3 Page: 潜能 (03_Modern_Optional!)
            var pageProf = CreateLayerGroup("Page_Proficient", gOptional);
            var pageProfBg = CreateRectImage("Bg", pageProf, LoadWhV1Sprite(optSec["page_proficient_bg"].Value<string>("file")), optSec["page_proficient_bg"]);
            pageProfBg.raycastTarget = false;
            var profNote = CreateText("Note", pageProf, "潜能暂未开放", 23, bodyBrown, TextAlignmentOptions.Center, cnFont);
            PlaceRect(profNote.rectTransform, coreSec["potential_note"]);
            profNote.raycastTarget = false;
            pageProf.gameObject.SetActive(false);

            // Tab 4 Page: 资料
            var pageDetail = CreateLayerGroup("Page_Detail", infoFolder);
            var pageDetBg = CreateRectImage("Bg", pageDetail, LoadWhV1Sprite(coreSec["page_detail_bg"].Value<string>("file")), coreSec["page_detail_bg"]);
            pageDetBg.raycastTarget = false;
            var detFields = (JObject)coreSec["detail_fields"];
            var dDid = CreateText("Did", pageDetail, "", 23, bodyBrown, TextAlignmentOptions.MidlineLeft, cnFont);
            PlaceRect(dDid.rectTransform, detFields["did"]);
            var dH = CreateText("Height", pageDetail, "", 23, bodyBrown, TextAlignmentOptions.MidlineLeft, cnFont);
            PlaceRect(dH.rectTransform, detFields["h"]);
            var dW = CreateText("Weight", pageDetail, "", 23, bodyBrown, TextAlignmentOptions.MidlineLeft, cnFont);
            PlaceRect(dW.rectTransform, detFields["w"]);
            var dDist = CreateText("Distribute", pageDetail, "", 20, bodyBrown, TextAlignmentOptions.TopLeft, cnFont);
            PlaceRect(dDist.rectTransform, detFields["distribute"]);
            var dHobby = CreateText("Hobby", pageDetail, "", 23, bodyBrown, TextAlignmentOptions.MidlineLeft, cnFont);
            PlaceRect(dHobby.rectTransform, detFields["hobby"]);
            foreach (var text in new[] { dDid, dH, dW, dHobby }) Fit(text, 15);
            Fit(dDist, 14);
            dDist.enableWordWrapping = true;
            dDist.overflowMode = TextOverflowModes.Ellipsis;
            var viewport = CreateImage("StoryViewport", pageDetail, null, Image.Type.Simple);
            viewport.color = Color.clear;
            PlaceRect(viewport.rectTransform, detFields["desc"]);
            viewport.gameObject.AddComponent<RectMask2D>();
            art.Story = viewport.gameObject.AddComponent<ScrollRect>();
            art.Story.horizontal = false;
            art.Story.movementType = ScrollRect.MovementType.Clamped;
            art.Story.scrollSensitivity = 28;
            art.Story.viewport = viewport.rectTransform;
            var dDesc = CreateText("Desc", viewport.rectTransform, "", 20, new Color32(153, 51, 0, 255), TextAlignmentOptions.TopLeft, cnFont);
            art.StoryIndent = detFields.Value<float>("indent");
            dDesc.richText = true;
            dDesc.lineSpacing = 4f;
            dDesc.raycastTarget = false;
            var storyBounds = Bounds(detFields["desc"]);
            PlaceTopLeft(dDesc.rectTransform, 0, 0, storyBounds.width, storyBounds.height);
            art.Story.content = dDesc.rectTransform;
            pageDetail.gameObject.SetActive(false);

            // 5 Official Info Tabs (4 in 02_Core_Classic, Tab 3 潜能 in 03_Modern_Optional)
            var infoTabBindings = new PetWarehousePanelController.InfoTabBinding[5];
            var tabConfigs = new (int idx, string name, RectTransform parent, JObject sec, string kOn, string kOff, GameObject page)[]
            {
                (0, "Tab_Info",       infoFolder, coreSec, "tab_info_on",       "tab_info_off",       pageInfo.gameObject),
                (1, "Tab_Ability",    infoFolder, coreSec, "tab_ability_on",    "tab_ability_off",    pageAbility.gameObject),
                (2, "Tab_StarGod",    infoFolder, coreSec, "tab_stargod_on",    "tab_stargod_off",    pageStarGod.gameObject),
                (3, "Tab_Proficient", gOptional,  optSec,  "tab_proficient_on", "tab_proficient_off", pageProf.gameObject),
                (4, "Tab_Detail",     infoFolder, coreSec, "tab_detail_on",     "tab_detail_off",     pageDetail.gameObject),
            };
            for (int i = 0; i < tabConfigs.Length; i++)
            {
                var tc = tabConfigs[i];
                var onSp = LoadWhV1Sprite(tc.sec[tc.kOn].Value<string>("file"));
                var offSp = LoadWhV1Sprite(tc.sec[tc.kOff].Value<string>("file"));
                var tImg = CreateRectImage(tc.name, tc.parent, i == 0 ? onSp : offSp, i == 0 ? tc.sec[tc.kOn] : tc.sec[tc.kOff]);
                var tBtn = tImg.gameObject.AddComponent<Button>();
                tBtn.targetGraphic = tImg;
                art.Tabs[i] = State(tImg, tc.sec[tc.kOn], tc.sec[tc.kOff]);
                infoTabBindings[i] = new PetWarehousePanelController.InfoTabBinding
                {
                    TabIndex = tc.idx,
                    Button = tBtn,
                    TabImage = tImg,
                    OnSprite = onSp,
                    OffSprite = offSp,
                    PageRoot = tc.page
                };
            }

            // --- Bottom Capsule List (ListModule) ---
            var listFolder = CreateLayerGroup("Bottom_ListModule", gCore);

            var tPetOn = LoadWhV1Sprite(coreSec["tab_pet_on"].Value<string>("file"));
            var tPetOff = LoadWhV1Sprite(coreSec["tab_pet_off"].Value<string>("file"));
            var tEliteOn = LoadWhV1Sprite(coreSec["tab_elite_on"].Value<string>("file"));
            var tEliteOff = LoadWhV1Sprite(coreSec["tab_elite_off"].Value<string>("file"));
            var tRelOn = LoadWhV1Sprite(coreSec["tab_release_on"].Value<string>("file"));
            var tRelOff = LoadWhV1Sprite(coreSec["tab_release_off"].Value<string>("file"));

            var tPetImg = CreateRectImage("Tab_PetWarehouse", listFolder, tPetOn, coreSec["tab_pet_on"]);
            var tPetBtn = tPetImg.gameObject.AddComponent<Button>();
            var tEliteImg = CreateRectImage("Tab_EliteWarehouse", listFolder, tEliteOff, coreSec["tab_elite_off"]);
            var tEliteBtn = tEliteImg.gameObject.AddComponent<Button>();
            var tRelImg = CreateRectImage("Tab_ReleaseWarehouse", listFolder, tRelOff, coreSec["tab_release_off"]);
            var tRelBtn = tRelImg.gameObject.AddComponent<Button>();

            art.Tabs[5] = State(tPetImg, coreSec["tab_pet_on"], coreSec["tab_pet_off"]);
            art.Tabs[6] = State(tEliteImg, coreSec["tab_elite_on"], coreSec["tab_elite_off"]);
            art.Tabs[7] = State(tRelImg, coreSec["tab_release_on"], coreSec["tab_release_off"]);

            var fAttBtn = CreateRectImage("Btn_FilterAtt", listFolder, LoadWhV1Sprite(coreSec["btn_filter_att"].Value<string>("file")), coreSec["btn_filter_att"]).gameObject.AddComponent<Button>();
            var fJobBtn = CreateRectImage("Btn_FilterJob", listFolder, LoadWhV1Sprite(coreSec["btn_filter_job"].Value<string>("file")), coreSec["btn_filter_job"]).gameObject.AddComponent<Button>();
            var fTypeBtn = CreateRectImage("Btn_FilterType", gOptional, LoadWhV1Sprite(optSec["btn_filter_type"].Value<string>("file")), optSec["btn_filter_type"]).gameObject.AddComponent<Button>();
            var sLvBtn = CreateRectImage("Btn_SortLevel", listFolder, LoadWhV1Sprite(coreSec["btn_sort_lv"].Value<string>("file")), coreSec["btn_sort_lv"]).gameObject.AddComponent<Button>();

            // Official Search Box (seated right inside list_bg's built-in white search input!)
            var searchBg = CreateImage("SearchInput", listFolder, null, Image.Type.Simple);
            searchBg.color = new Color(1f, 1f, 1f, 0.001f);
            PlaceRect(searchBg.rectTransform, coreSec["search_rect"]);
            var searchInput = AttachInputField(searchBg.gameObject, "输入精灵名搜索", 20, bodyBrown, new Color32(97, 83, 67, 255), 8f, 8f, cnFont);
            ((TMP_Text)searchInput.placeholder).alignment = TextAlignmentOptions.Center;
            searchInput.richText = false;

            // 12 Official Capsule PetBalls (6x2)
            var ballNormSp = LoadWhV1Sprite("ball_normal.png");
            var ballSelRingSp = LoadWhV1Sprite("ball_selected_ring.png");
            var ballsArr = (JArray)coreSec["ball_slots"];
            var slots12 = new PetWarehousePanelController.WarehouseSlotRefs[ballsArr.Count];
            var slotsFolder = CreateLayerGroup("CapsuleSlots_6x2", listFolder);

            for (int i = 0; i < ballsArr.Count; i++)
            {
                var tok = (JObject)ballsArr[i];
                float bw = tok.Value<float>("w");
                float bh = tok.Value<float>("h");

                var slotImg = CreateRectImage($"CapsuleSlot_{i}", slotsFolder, ballNormSp, tok);
                var btn = slotImg.gameObject.AddComponent<Button>();
                btn.targetGraphic = slotImg;

                float avSize = Mathf.Min(bw, bh) - 38f;
                var avImg = CreateImage("Avatar", slotImg.rectTransform, null, Image.Type.Simple);
                avImg.preserveAspect = true;
                PlaceTopLeft(avImg.rectTransform, 19f, 19f, avSize, avSize);
                avImg.raycastTarget = false;

                var lvTxt = CreateText("Level", slotImg.rectTransform, "", 22, Color.white, TextAlignmentOptions.MidlineLeft, cnFont);
                lvTxt.fontStyle = FontStyles.Bold;
                lvTxt.outlineWidth = 0.45f;
                lvTxt.outlineColor = new Color32(10, 20, 40, 255);
                PlaceTopLeft(lvTxt.rectTransform, 23f, bh - 54f, 98f, 29f);
                lvTxt.raycastTarget = false;

                var eliteStar = CreateImage("EliteStar", slotImg.rectTransform, art.Gold, Image.Type.Simple);
                PlaceTopLeft(eliteStar.rectTransform, bw - 52f, 19f, 32f, 30f);
                eliteStar.raycastTarget = false;
                eliteStar.enabled = false;

                // Depth-12 official golden selection glow ring ON TOP of avatar!
                var selRing = CreateImage("SelectionRing", slotImg.rectTransform, ballSelRingSp, Image.Type.Simple);
                PlaceTopLeft(selRing.rectTransform,
                    tok.Value<float>("selOffsetX"), tok.Value<float>("selOffsetY"),
                    tok.Value<float>("selW"), tok.Value<float>("selH"));
                selRing.raycastTarget = false;
                selRing.enabled = false;

                slots12[i] = new PetWarehousePanelController.WarehouseSlotRefs
                {
                    Button = btn,
                    SlotBg = slotImg,
                    AvatarImage = avImg,
                    LevelText = lvTxt,
                    EliteBadge = eliteStar,
                    SelectionRing = selRing
                };
            }

            // Pagination (< 1/1 >)
            var prevBtn = CreateRectImage("Btn_PagePrev", listFolder, LoadWhV1Sprite(coreSec["btn_page_l"].Value<string>("file")), coreSec["btn_page_l"]).gameObject.AddComponent<Button>();
            var pageTxt = CreateText("PageText", listFolder, "1/1", 22, Color.white, TextAlignmentOptions.Center, cnFont);
            pageTxt.fontStyle = FontStyles.Bold;
            pageTxt.outlineWidth = 0.25f;
            pageTxt.outlineColor = new Color32(15, 25, 45, 255);
            PlaceRect(pageTxt.rectTransform, coreSec["pager_rect"]);
            pageTxt.raycastTarget = false;
            var nextBtn = CreateRectImage("Btn_PageNext", listFolder, LoadWhV1Sprite(coreSec["btn_page_r"].Value<string>("file")), coreSec["btn_page_r"]).gameObject.AddComponent<Button>();

            // Keep modal input above both modules even if the optional group is deleted.
            gCore.SetAsLastSibling();
            var overlay = CreateLayerGroup("FilterOverlay", gCore);
            var outside = CreateImage("Dismiss", overlay, null, Image.Type.Simple);
            outside.color = Color.clear;
            StretchFull(outside.rectTransform);
            art.Outside = outside.gameObject.AddComponent<Button>();
            art.Outside.transition = Selectable.Transition.None;
            outside.gameObject.SetActive(false);

            PetWarehousePanelController.Picker Picker(string key, Button trigger, Sprite[] icons, bool elements)
            {
                var panel = CreateRectImage(key, overlay, infoCardBg.sprite, coreSec[key]);
                var indicator = CreateImage("ActiveFilter", trigger.GetComponent<RectTransform>(), null, Image.Type.Simple);
                PlaceTopLeft(indicator.rectTransform, 60, -10, 32, 32);
                indicator.preserveAspect = true;
                indicator.raycastTarget = false;
                indicator.enabled = false;
                var options = new Button[icons.Length + 1];
                int cols = coreSec[key].Value<int>("cols");
                float width = (panel.rectTransform.sizeDelta.x - 36) / cols;
                for (int i = 0; i < options.Length; i++)
                {
                    var hit = CreateImage(i == 0 ? "All" : icons[i - 1].name, panel.rectTransform, null, Image.Type.Simple);
                    hit.color = Color.clear;
                    PlaceTopLeft(hit.rectTransform, 18 + (i % cols) * width,
                        (elements ? 12 : 25) + (i / cols) * (elements ? 58 : 66), width, 58);
                    var button = hit.gameObject.AddComponent<Button>();
                    options[i] = button;
                    if (i == 0)
                    {
                        var all = CreateText("All", hit.rectTransform, "全部", 20, bodyBrown, TextAlignmentOptions.Center, cnFont);
                        StretchFull(all.rectTransform);
                        Fit(all, 16);
                        button.targetGraphic = all;
                    }
                    else
                    {
                        var icon = CreateImage("Icon", hit.rectTransform, icons[i - 1], Image.Type.Simple);
                        PlaceTopLeft(icon.rectTransform, (width - 44) / 2, 12, 44, 44);
                        icon.preserveAspect = true;
                        icon.raycastTarget = false;
                        button.targetGraphic = icon;
                    }
                }
                panel.gameObject.SetActive(false);
                return new PetWarehousePanelController.Picker { Panel = panel.gameObject, Options = options, Indicator = indicator };
            }
            art.Elements = Picker("filter_element", fAttBtn, elementByEnum, true);
            art.Roles = Picker("filter_role", fJobBtn, roleByEnum, false);
            var toastBg = CreateLayerGroup("ToastBanner", gCore);
            PlaceTopLeft(toastBg, 360, 22, 1200, 54);
            var toastTxt = CreateText("ToastText", toastBg, "", 24, Color.white, TextAlignmentOptions.Center, cnFont);
            toastTxt.outlineColor = new Color32(10, 20, 40, 255);
            toastTxt.outlineWidth = 0.42f;
            StretchFull(toastTxt.rectTransform);
            Fit(toastTxt, 16);
            toastBg.gameObject.SetActive(false);

            var tip = coreSec["skill_tip"];
            art.Tooltip = CreateLayerGroup("SkillTooltip", gCore);
            PlaceTopLeft(art.Tooltip, 0, 0, 520, 136);
            var bgTip = CreateImage("Bg", art.Tooltip, LoadWhV1Sprite(tip.Value<string>("file")), Image.Type.Sliced);
            StretchFull(bgTip.rectTransform);
            bgTip.raycastTarget = false;
            var tags = new[] { tip["tags"]["phys"], tip["tags"]["magic"], tip["tags"]["super"] };
            art.Tags = System.Array.ConvertAll(tags, t => LoadWhV1Sprite(t.Value<string>("file")));
            art.TagRects = System.Array.ConvertAll(tags, Bounds);
            art.TipTag = CreateRectImage("Tag", art.Tooltip, art.Tags[0], tags[0]);
            art.TipTag.raycastTarget = false;
            art.TipTitle = CreateText("Title", art.Tooltip, "", 24, Color.white, TextAlignmentOptions.TopLeft, cnFont);
            art.TipTitle.fontStyle = FontStyles.Bold;
            art.TipTitle.raycastTarget = false;
            art.TipTitle.outlineColor = new Color32(7, 21, 37, 255);
            art.TipTitle.outlineWidth = 0.20f;
            PlaceTopLeft(art.TipTitle.rectTransform, 24, 16, 390, 36);
            Fit(art.TipTitle, 16);
            art.TipDesc = CreateText("Desc", art.Tooltip, "", 21, new Color32(255, 204, 0, 255), TextAlignmentOptions.TopLeft, cnFont);
            art.TipDesc.raycastTarget = false;
            art.TipDesc.outlineColor = new Color32(7, 21, 37, 255);
            art.TipDesc.outlineWidth = 0.16f;
            art.TipDesc.enableWordWrapping = true;
            PlaceTopLeft(art.TipDesc.rectTransform, 24, 54, 472, 62);
            art.Tooltip.gameObject.SetActive(false);

            var ctrl = rootGo.AddComponent<PetWarehousePanelController>();
            ctrl.ConfigureV1(
                rootGo, closeBtn, toastTxt, cache,
                pNameTxt, pPortrait, pElemImg, pRoleImg,
                toBagBtn, eliteBtn, eliteImg, eliteOnSp, eliteOffSp,
                relBtn, relImg, relSp, restSp, trainBtn,
                infoTabBindings,
                lvImgs, lvSprites, powImgs, powSprites,
                giftCrestImg, giftCrests, giftTxt, starPowTxt,
                expFillImg.rectTransform, expTxt, skillsTxt,
                abRows, sgNumTxt, sgGoBtn,
                dDid, dH, dW, dDist, dHobby, dDesc,
                elementByEnum, roleByEnum,
                tPetBtn, tEliteBtn, tRelBtn, tPetImg, tEliteImg, tRelImg,
                tPetOn, tPetOff, tEliteOn, tEliteOff, tRelOn, tRelOff,
                fAttBtn, fJobBtn, fTypeBtn, sLvBtn,
                searchInput, slots12, prevBtn, nextBtn, pageTxt, art);

            rootGo.SetActive(false);
            return ctrl;
        }

        static Sprite LoadWhV1Sprite(string fileName) => LoadSprite($"{WarehouseV1ArtRoot}/{fileName}");
        static Sprite LoadRoleSprite(string fileName) => LoadSprite($"{RolesArtRoot}/{fileName}");

        static TacticsPanelController BuildTacticsPanel(RectTransform stageRt, JObject cfg, PetAssetCache cache, TMP_FontAsset cnFont)
        {
            var rootGo = new GameObject("OfficialTacticsPanel", typeof(RectTransform));
            rootGo.transform.SetParent(stageRt, false);
            var rootRt = rootGo.GetComponent<RectTransform>();
            StretchFull(rootRt);

            // Hierarchy clearly grouped into 3 folders so user can safely delete 03_Modern_Optional in Editor!
            var gStatic = CreateLayerGroup("01_Frame_Static", rootRt);
            var gCore = CreateLayerGroup("02_Core_Classic", rootRt);
            var gOptional = CreateLayerGroup("03_Modern_Optional", rootRt);

            var staticSec = (JObject)cfg["static"];
            var coreSec = (JObject)cfg["core"];
            var optSec = (JObject)cfg["modern_optional"];

            // === 01_Frame_Static ===
            var dim = CreateImage("BackdropDim", gStatic, null, Image.Type.Simple);
            dim.color = new Color(0f, 0f, 0f, 0.56f);
            StretchFull(dim.rectTransform);

            var panelBg = CreateRectImage("PanelBg", gStatic, LoadTacticsSprite(staticSec["panel_bg"].Value<string>("file")), staticSec["panel_bg"]);
            panelBg.raycastTarget = true;

            // === 02_Core_Classic ===
            // Top active tab & Close button & AutoDeploy button
            var tabArena = CreateRectImage("Tab_ArenaTactics", gCore, LoadTacticsSprite(coreSec["tab_arena_active"].Value<string>("file")), coreSec["tab_arena_active"]);
            tabArena.raycastTarget = false;

            var closeBtn = CreateRectImage("Btn_Close", gCore, LoadTacticsSprite(coreSec["btn_close"].Value<string>("file")), coreSec["btn_close"]).gameObject.AddComponent<Button>();
            var autoBtn = CreateRectImage("Btn_AutoDeploy", gCore, LoadTacticsSprite(coreSec["btn_auto_deploy"].Value<string>("file")), coreSec["btn_auto_deploy"]).gameObject.AddComponent<Button>();

            // Left 10 Official Formation Bars (ALL 10 open under 02_Core_Classic/FormationBars!)
            var barsFolder = CreateLayerGroup("FormationBars", gCore);
            var barOnSp = LoadTacticsSprite("bar_on.png");
            var barOffSp = LoadTacticsSprite("bar_off.png");
            var miniLocal = (JObject)coreSec["bar_mini_local"];
            var barsArr = (JArray)coreSec["formation_bars"];
            var formBtns = new TacticsPanelController.FormationOptionRefs[barsArr.Count];

            for (int i = 0; i < barsArr.Count; i++)
            {
                var tok = (JObject)barsArr[i];
                string code = tok.Value<string>("code");
                int flashId = tok.Value<int>("flashId");
                string dispName = tok.Value<string>("name");
                string bonusDesc = tok.Value<string>("bonus");
                bool isClassic = tok.Value<bool>("classic");

                var barImg = CreateRectImage($"Bar_{code}", barsFolder, i == 1 ? barOnSp : barOffSp, tok);
                var barBtn = barImg.gameObject.AddComponent<Button>();
                barBtn.targetGraphic = barImg;

                var miniImg = CreateRectImage("MiniGrid", barImg.rectTransform, LoadTacticsSprite($"mini_form_{flashId:D2}.png"), miniLocal);
                miniImg.preserveAspect = true;
                miniImg.raycastTarget = false;

                var titleTxt = CreateText("Title", barImg.rectTransform, dispName, 26, new Color(0x4D / 255f, 0x3C / 255f, 0x3C / 255f, 1f), TextAlignmentOptions.Center, cnFont);
                titleTxt.fontStyle = FontStyles.Bold;
                PlaceTopLeft(titleTxt.rectTransform, 88f, 18f, 174f, 34f);
                titleTxt.raycastTarget = false;

                var subTxt = CreateText("BonusSubtitle", barImg.rectTransform, bonusDesc, 19, Color.white, TextAlignmentOptions.Center, cnFont);
                PlaceTopLeft(subTxt.rectTransform, 88f, 41f, 174f, 26f);
                subTxt.raycastTarget = false;
                subTxt.gameObject.SetActive(false);

                formBtns[i] = new TacticsPanelController.FormationOptionRefs
                {
                    FormationId = code,
                    DisplayName = dispName,
                    BonusText = bonusDesc,
                    IsClassic = isClassic,
                    Button = barBtn,
                    BgImage = barImg,
                    TitleText = titleTxt,
                    SubtitleText = subTxt,
                    SubtitleRoot = subTxt.gameObject
                };
            }

            // Element Icons mapped 1:1 to Aoqi.Core.Element enum indices 0..10:
            // { 水=0, 火=1, 草=2, 光=3, 暗=4, 武=5, 机械=6, 风=7, 电=8, 土=9, 龙=10 }
            var elemFileMap = new[]
            {
                "elem_03.png", "elem_04.png", "elem_02.png", "elem_11.png",
                "elem_08.png", "elem_14.png", "elem_13.png", "elem_05.png",
                "elem_06.png", "elem_07.png", "elem_09.png"
            };
            var elementByEnum = new Sprite[elemFileMap.Length];
            for (int e = 0; e < elemFileMap.Length; e++)
                elementByEnum[e] = LoadElementSprite(elemFileMap[e]);

            // Center 3x3 Tactical Grid
            var gridFolder = CreateLayerGroup("Grid_3x3", gCore);
            var activeTileSp = LoadTacticsSprite("grid_tile_active.png");
            var blockTileSp = LoadTacticsSprite("grid_tile_block.png");
            var petFrameSp = LoadTacticsSprite("grid_pet_frame.png");
            var attrRingSp = LoadTacticsSprite("attr_ring.png");
            var orderSprites = new Sprite[5];
            for (int o = 0; o < 5; o++) orderSprites[o] = LoadTacticsSprite($"order_{o + 1}.png");

            var orderLocal = (JObject)coreSec["grid_order_local"];
            var petFrameLocal = (JObject)coreSec["grid_pet_frame_local"];
            var gridAttrLocal = (JObject)coreSec["grid_attr_local"];
            var gridArr = (JArray)coreSec["grid_cells"];
            var cells9 = new TacticsPanelController.GridCellRefs[gridArr.Count];

            for (int i = 0; i < gridArr.Count; i++)
            {
                var tok = (JObject)gridArr[i];
                int r = tok.Value<int>("row");
                int c = tok.Value<int>("screenCol");

                var tileImg = CreateRectImage($"GridCell_R{r}_C{c}", gridFolder, blockTileSp, tok);
                var btn = tileImg.gameObject.AddComponent<Button>();
                btn.targetGraphic = tileImg;

                var ordImg = CreateRectImage("OrderNumber", tileImg.rectTransform, orderSprites[0], orderLocal);
                ordImg.preserveAspect = true;
                ordImg.raycastTarget = false;
                ordImg.enabled = false;

                var occRoot = new GameObject("PetOccupied", typeof(RectTransform));
                occRoot.transform.SetParent(tileImg.rectTransform, false);
                StretchFull(occRoot.GetComponent<RectTransform>());

                var pFrameImg = CreateRectImage("PetFrame", occRoot.transform as RectTransform, petFrameSp, petFrameLocal);
                pFrameImg.raycastTarget = false;

                float avSize = pFrameImg.rectTransform.sizeDelta.x - 14f;
                var avImg = CreateImage("Avatar", pFrameImg.rectTransform, null, Image.Type.Simple);
                avImg.preserveAspect = true;
                PlaceTopLeft(avImg.rectTransform, 7f, 7f, avSize, avSize);
                avImg.raycastTarget = false;

                var gRingImg = CreateRectImage("AttrRing", occRoot.transform as RectTransform, attrRingSp, gridAttrLocal);
                gRingImg.raycastTarget = false;

                var gElemImg = CreateImage("ElementIcon", gRingImg.rectTransform, null, Image.Type.Simple);
                gElemImg.preserveAspect = true;
                StretchFull(gElemImg.rectTransform, 6f, 6f);
                gElemImg.raycastTarget = false;

                var lvTxt = CreateText("Level", pFrameImg.rectTransform, "", 20, Color.white, TextAlignmentOptions.BottomLeft, cnFont);
                lvTxt.fontStyle = FontStyles.Bold;
                lvTxt.outlineWidth = 0.34f;
                lvTxt.outlineColor = new Color32(8, 12, 24, 255);
                PlaceTopLeft(lvTxt.rectTransform, 10f, pFrameImg.rectTransform.sizeDelta.y - 30f, 118f, 26f);
                lvTxt.raycastTarget = false;

                var selBorder = CreateImage("SelectionBorder", tileImg.rectTransform, null, Image.Type.Simple);
                selBorder.color = new Color(0.25f, 0.92f, 1f, 0.42f);
                StretchFull(selBorder.rectTransform, 3f, 3f);
                selBorder.raycastTarget = false;
                selBorder.enabled = false;

                occRoot.SetActive(false);

                cells9[i] = new TacticsPanelController.GridCellRefs
                {
                    Row = r,
                    ScreenCol = c,
                    Button = btn,
                    TileBg = tileImg,
                    OrderNumberImage = ordImg,
                    PetOccupiedRoot = occRoot,
                    PetFrameImage = pFrameImg,
                    AvatarImage = avImg,
                    AttrRingImage = gRingImg,
                    ElementIconImage = gElemImg,
                    LevelText = lvTxt,
                    SelectionBorder = selBorder
                };
            }

            // Fight Power & First-Strike Speed Panel + Official Bitmap Digits
            var powerFolder = CreateLayerGroup("FightPower_Panel", gCore);
            var fpBg = CreateRectImage("FightPowerBg", powerFolder, LoadTacticsSprite(coreSec["fight_power_bg"].Value<string>("file")), coreSec["fight_power_bg"]);
            fpBg.raycastTarget = false;

            var powSprites = new Sprite[10];
            var spdSprites = new Sprite[10];
            for (int d = 0; d < 10; d++)
            {
                powSprites[d] = LoadTacticsSprite($"pow_digit_{d}.png");
                spdSprites[d] = LoadTacticsSprite($"spd_digit_{d}.png");
            }

            var pdCfg = (JObject)coreSec["power_digits"];
            int pdCount = pdCfg.Value<int>("count");
            float pdX = pdCfg.Value<float>("x"), pdY = pdCfg.Value<float>("y"), pdW = pdCfg.Value<float>("w"), pdH = pdCfg.Value<float>("h"), pdStep = pdCfg.Value<float>("stepX");
            var powImgs = new Image[pdCount];
            for (int i = 0; i < pdCount; i++)
            {
                var img = CreateImage($"PowDigit_{i}", powerFolder, powSprites[0], Image.Type.Simple);
                img.preserveAspect = true;
                PlaceTopLeft(img.rectTransform, pdX + i * pdStep, pdY, pdW, pdH);
                img.raycastTarget = false;
                img.enabled = false;
                powImgs[i] = img;
            }

            var sdCfg = (JObject)coreSec["speed_digits"];
            int sdCount = sdCfg.Value<int>("count");
            float sdX = sdCfg.Value<float>("x"), sdY = sdCfg.Value<float>("y"), sdW = sdCfg.Value<float>("w"), sdH = sdCfg.Value<float>("h"), sdStep = sdCfg.Value<float>("stepX");
            var spdImgs = new Image[sdCount];
            for (int i = 0; i < sdCount; i++)
            {
                var img = CreateImage($"SpdDigit_{i}", powerFolder, spdSprites[0], Image.Type.Simple);
                img.preserveAspect = true;
                PlaceTopLeft(img.rectTransform, sdX + i * sdStep, sdY, sdW, sdH);
                img.raycastTarget = false;
                img.enabled = false;
                spdImgs[i] = img;
            }

            // Right 4x4 Pet Candidate List
            var rightFolder = CreateLayerGroup("Right_PetList_4x4", gCore);
            var tabBagImg = CreateRectImage("Tab_BagActive", rightFolder, LoadTacticsSprite(coreSec["tab_bag_on"].Value<string>("file")), coreSec["tab_bag_on"]);
            tabBagImg.raycastTarget = false;

            var sortCandBtn = CreateRectImage("Btn_Sort", rightFolder, LoadTacticsSprite(coreSec["btn_sort"].Value<string>("file")), coreSec["btn_sort"]).gameObject.AddComponent<Button>();

            var bagSlotSp = LoadTacticsSprite("bag_slot_bg.png");
            var fightBadgeSp = LoadTacticsSprite("bag_fight_badge.png");
            var vip1Sp = LoadTacticsSprite("vip_lock_1.png");
            var vip2Sp = LoadTacticsSprite("vip_lock_2.png");
            var fightLocal = (JObject)coreSec["bag_fight_local"];
            var vipLocal = (JObject)coreSec["bag_vip_local"];
            var bagAttrLocal = (JObject)coreSec["bag_attr_local"];
            var slotsArr = (JArray)coreSec["bag_slots"];
            var candSlots = new TacticsPanelController.CandidateSlotRefs[slotsArr.Count];

            for (int i = 0; i < slotsArr.Count; i++)
            {
                var tok = (JObject)slotsArr[i];
                var slotImg = CreateRectImage($"BagSlot_{i}", rightFolder, bagSlotSp, tok);
                var btn = slotImg.gameObject.AddComponent<Button>();
                btn.targetGraphic = slotImg;

                float avSize = slotImg.rectTransform.sizeDelta.x - 14f;
                var avImg = CreateImage("Avatar", slotImg.rectTransform, null, Image.Type.Simple);
                avImg.preserveAspect = true;
                PlaceTopLeft(avImg.rectTransform, 7f, 7f, avSize, avSize);
                avImg.raycastTarget = false;

                var ringImg = CreateRectImage("AttrRing", slotImg.rectTransform, attrRingSp, bagAttrLocal);
                ringImg.raycastTarget = false;

                var elemImg = CreateImage("ElementIcon", ringImg.rectTransform, null, Image.Type.Simple);
                elemImg.preserveAspect = true;
                StretchFull(elemImg.rectTransform, 6f, 6f);
                elemImg.raycastTarget = false;

                var lvTxt = CreateText("Level", slotImg.rectTransform, "", 20, Color.white, TextAlignmentOptions.BottomLeft, cnFont);
                lvTxt.fontStyle = FontStyles.Bold;
                lvTxt.outlineWidth = 0.34f;
                lvTxt.outlineColor = new Color32(8, 12, 24, 255);
                PlaceTopLeft(lvTxt.rectTransform, 10f, slotImg.rectTransform.sizeDelta.y - 30f, 118f, 26f);
                lvTxt.raycastTarget = false;

                var badgeImg = CreateRectImage("FightBadge", slotImg.rectTransform, fightBadgeSp, fightLocal);
                badgeImg.preserveAspect = true;
                badgeImg.raycastTarget = false;
                badgeImg.gameObject.SetActive(false);

                // Selection highlight border when clicked for 2-step click-to-place!
                var candSel = CreateImage("SelectionBorder", slotImg.rectTransform, null, Image.Type.Simple);
                candSel.color = new Color(1f, 0.90f, 0.25f, 0.42f);
                StretchFull(candSel.rectTransform, 3f, 3f);
                candSel.raycastTarget = false;
                candSel.enabled = false;

                // Official VIP 1/2 placeholder badge on bottom row (slots 12..15) when unoccupied!
                GameObject vipObj = null;
                if (i >= 12 && vipLocal != null)
                {
                    var vipSp = i < 14 ? vip1Sp : vip2Sp;
                    var vipImg = CreateRectImage("VipPlaceholder_Optional", slotImg.rectTransform, vipSp, vipLocal);
                    vipImg.preserveAspect = true;
                    vipImg.raycastTarget = false;
                    vipObj = vipImg.gameObject;
                }

                candSlots[i] = new TacticsPanelController.CandidateSlotRefs
                {
                    Button = btn,
                    SlotBg = slotImg,
                    AvatarImage = avImg,
                    AttrRingImage = ringImg,
                    ElementIconImage = elemImg,
                    LevelText = lvTxt,
                    DeployedBadge = badgeImg.gameObject,
                    SelectionBorder = candSel,
                    VipPlaceholderObject = vipObj
                };
            }

            // Bottom Pagination (< 1/1 >)
            var prevBtn = CreateRectImage("Btn_PagePrev", rightFolder, LoadTacticsSprite(coreSec["btn_page_l"].Value<string>("file")), coreSec["btn_page_l"]).gameObject.AddComponent<Button>();
            var pagePill = CreateRectImage("PagePillBg", rightFolder, LoadTacticsSprite(coreSec["page_pill_bg"].Value<string>("file")), coreSec["page_pill_bg"]);
            pagePill.raycastTarget = false;
            var pageTxt = CreateText("PageText", pagePill.rectTransform, "1/1", 24, Color.yellow, TextAlignmentOptions.Center, cnFont);
            pageTxt.fontStyle = FontStyles.Bold;
            StretchFull(pageTxt.rectTransform);
            pageTxt.raycastTarget = false;
            var nextBtn = CreateRectImage("Btn_PageNext", rightFolder, LoadTacticsSprite(coreSec["btn_page_r"].Value<string>("file")), coreSec["btn_page_r"]).gameObject.AddComponent<Button>();

            // === 03_Modern_Optional (Cleanly grouped so user can delete ANY child in Unity Hierarchy!) ===
            var optSpecs = new (string key, string objName, string title, string hint)[]
            {
                ("btn_switch_new", "Btn_SwitchNewVersion", "切换新战术版本", "当前为【经典五王旧版战术面板】（可在 Hierarchy 03_Modern_Optional 删除此按钮）。"),
                ("btn_power_help", "Btn_PowerHelp",        "战力说明",       "全员战力与先手值由上阵的 5 只精灵属性合计（可在 03_Modern_Optional 删除）。"),
                ("tab_borrow_off", "Tab_BorrowPet",        "租借精灵",       "单机初代版本无需租借好友精灵（可在 Hierarchy 03_Modern_Optional 删除）。"),
                ("opt_psychics",   "Dropdown_Psychics",    "通灵技",         "通灵技系统为后期版本玩法，初代五王暂未启用（可在 03_Modern_Optional 删除）。"),
                ("opt_transform",  "Dropdown_Transform",   "元&能",          "元能系统为后期版本玩法，初代五王暂未启用（可在 03_Modern_Optional 删除）。"),
                ("opt_summon",     "Dropdown_Summon",      "契约兽",         "契约兽系统将在后续专题版本探讨（可在 03_Modern_Optional 删除）。"),
                ("opt_hero",       "Dropdown_Hero",        "英雄",           "英雄技系统将在五王后续版本按需开放（可在 03_Modern_Optional 删除）。"),
                ("opt_ride",       "Dropdown_Ride",        "灵骑",           "灵骑助战系统暂未启用（可在 03_Modern_Optional 删除）。"),
            };
            var optBindings = new TacticsPanelController.OptionalFeatureBinding[optSpecs.Length];
            for (int i = 0; i < optSpecs.Length; i++)
            {
                var (key, objName, title, hint) = optSpecs[i];
                var tok = optSec[key];
                var oImg = CreateRectImage(objName, gOptional, LoadTacticsSprite(tok.Value<string>("file")), tok);
                var oBtn = oImg.gameObject.AddComponent<Button>();
                oBtn.targetGraphic = oImg;
                optBindings[i] = new TacticsPanelController.OptionalFeatureBinding
                {
                    Button = oBtn,
                    FeatureTitle = title,
                    HintMessage = hint
                };
            }

            // Toast Banner on Top Layer (generous width so single-line hints never clip!)
            var toastBg = CreateImage("ToastBanner", rootRt, null, Image.Type.Simple);
            toastBg.color = new Color(0.08f, 0.14f, 0.26f, 0.92f);
            PlaceTopLeft(toastBg.rectTransform, 360f, 1026f, 1200f, 48f);
            var toastTxt = CreateText("ToastText", toastBg.rectTransform, "", 19, new Color(1f, 0.94f, 0.58f, 1f), TextAlignmentOptions.Center, cnFont);
            StretchFull(toastTxt.rectTransform, 16f, 4f);
            toastBg.gameObject.SetActive(false);

            var ctrl = rootGo.AddComponent<TacticsPanelController>();
            ctrl.Configure1To1(
                rootGo, closeBtn, toastTxt, cache,
                formBtns, barOnSp, barOffSp,
                cells9, activeTileSp, blockTileSp, orderSprites, elementByEnum,
                powImgs, spdImgs, powSprites, spdSprites,
                candSlots, prevBtn, nextBtn, pageTxt, autoBtn, sortCandBtn,
                optBindings);

            rootGo.SetActive(false);
            return ctrl;
        }

        static RectTransform CreateLayerGroup(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            StretchFull(rt);
            return rt;
        }

        static Sprite LoadTacticsSprite(string fileName) => LoadSprite($"{TacticsArtRoot}/{fileName}");
        static Sprite LoadElementSprite(string fileName) => LoadSprite($"{ElementsArtRoot}/{fileName}");

        static RewardModalController BuildRewardModal(RectTransform stageRt, PetAssetCache cache, TMP_FontAsset cnFont)
        {
            var dim = CreateImage("OfficialRewardModal", stageRt, null, Image.Type.Simple);
            dim.color = new Color(0f, 0f, 0f, 0.65f);
            StretchFull(dim.rectTransform);

            var box = CreateImage("RewardDialogPanel", dim.rectTransform, LoadCoreSprite("dialog_panel_official.png"), Image.Type.Sliced);
            box.pixelsPerUnitMultiplier = 1.35f;
            box.rectTransform.sizeDelta = new Vector2(1020f, 590f);

            var headerTxt = CreateText("HeaderTitle", box.rectTransform, "恭喜获得以下奖励！", 30, new Color(0.38f, 0.20f, 0.04f, 1f), TextAlignmentOptions.Center, cnFont);
            headerTxt.rectTransform.anchorMin = new Vector2(0f, 1f);
            headerTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            headerTxt.rectTransform.pivot = new Vector2(0.5f, 1f);
            headerTxt.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            headerTxt.rectTransform.sizeDelta = new Vector2(-120f, 52f);

            var subTxt = CreateText("Subtitle", box.rectTransform, "奖励已自动存入背包 / 存档。", 20, new Color(0.22f, 0.30f, 0.44f, 1f), TextAlignmentOptions.Center, cnFont);
            subTxt.rectTransform.anchoredPosition = new Vector2(0f, 170f);
            subTxt.rectTransform.sizeDelta = new Vector2(880f, 38f);

            var cardRow = new GameObject("RewardCardsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            cardRow.transform.SetParent(box.rectTransform, false);
            var rowRt = cardRow.GetComponent<RectTransform>();
            rowRt.anchoredPosition = new Vector2(0f, 8f);
            rowRt.sizeDelta = new Vector2(900f, 230f);
            var hlg = cardRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var slotSp = LoadPanelSprite("wh_slot.png");
            var cards = new RewardModalController.RewardCardRefs[6];
            for (int i = 0; i < cards.Length; i++)
            {
                var cRoot = new GameObject($"RewardCard_{i}", typeof(RectTransform));
                cRoot.transform.SetParent(rowRt, false);
                var cRt = cRoot.GetComponent<RectTransform>();
                cRt.sizeDelta = new Vector2(134f, 210f);

                var slotBg = CreateImage("SlotBg", cRt, slotSp, Image.Type.Simple);
                PlaceTopLeft(slotBg.rectTransform, 0f, 0f, 134f, 134f);

                var icon = CreateImage("Icon", slotBg.rectTransform, null, Image.Type.Simple);
                icon.preserveAspect = true;
                PlaceTopLeft(icon.rectTransform, 18f, 18f, 98f, 98f);

                var tag = CreateText("Tag", slotBg.rectTransform, "", 15, new Color(1f, 0.90f, 0.25f, 1f), TextAlignmentOptions.TopRight, cnFont);
                PlaceTopLeft(tag.rectTransform, 6f, 4f, 122f, 24f);

                var amt = CreateText("Amount", slotBg.rectTransform, "", 17, Color.white, TextAlignmentOptions.BottomRight, cnFont);
                PlaceTopLeft(amt.rectTransform, 6f, 102f, 120f, 26f);

                var nm = CreateText("Name", cRt, "", 19, new Color(0.18f, 0.24f, 0.36f, 1f), TextAlignmentOptions.Center, cnFont);
                PlaceTopLeft(nm.rectTransform, -4f, 142f, 142f, 54f);

                cards[i] = new RewardModalController.RewardCardRefs
                {
                    Root = cRoot,
                    IconImage = icon,
                    NameText = nm,
                    AmountText = amt,
                    TagText = tag
                };
            }

            var okImg = CreateImage("BtnConfirmReward", box.rectTransform, LoadPanelSprite("reward_btn_ok.png"), Image.Type.Simple);
            okImg.rectTransform.anchoredPosition = new Vector2(0f, -196f);
            okImg.rectTransform.sizeDelta = new Vector2(203f, 86f);
            var okBtn = okImg.gameObject.AddComponent<Button>();

            var ctrl = dim.gameObject.AddComponent<RewardModalController>();
            ctrl.Configure(
                dim.gameObject, headerTxt, subTxt, okBtn, cards, cache,
                currencySp: LoadCoreSprite("cb_btn_baixing.png"),
                itemSp: LoadCoreSprite("cb_btn_develop.png"));

            dim.gameObject.SetActive(false);
            return ctrl;
        }

        static Button EnsureDemoGrantButtonInSystemMenu(RectTransform stageRt, TMP_FontAsset cnFont)
        {
            var sysMenu = stageRt.Find("OfficialSystemMenu/SystemMenuPanel") as RectTransform;
            if (sysMenu == null) return null;

            sysMenu.sizeDelta = new Vector2(560f, 520f);
            DestroyChildIfExists(sysMenu, "BtnSysDemoGrant");

            if (sysMenu.Find("BtnSysResume") is RectTransform r1) r1.anchoredPosition = new Vector2(0f, 106f);
            if (sysMenu.Find("BtnSysSave") is RectTransform r2) r2.anchoredPosition = new Vector2(0f, 22f);
            if (sysMenu.Find("BtnSysSwitchSave") is RectTransform r3) r3.anchoredPosition = new Vector2(0f, -62f);

            var img = CreateImage("BtnSysDemoGrant", sysMenu, LoadCoreSprite("login_avatar_name.png"), Image.Type.Simple);
            img.rectTransform.anchoredPosition = new Vector2(0f, -148f);
            img.rectTransform.sizeDelta = new Vector2(400f, 66f);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var txt = CreateText("Label", img.rectTransform, "[测试] 领取五王体验包+模拟损血", 20, new Color(1f, 0.92f, 0.50f, 1f), TextAlignmentOptions.Center, cnFont);
            StretchFull(txt.rectTransform, 10f, 4f);
            return btn;
        }

        // --- Layout & Sprite Helpers ---
        static (Button btn, Image iconImg) CreateCircleActionButton(string name, RectTransform parent, Sprite circleSp, Sprite iconSp, JToken rectTok)
        {
            var bg = CreateRectImage(name, parent, circleSp, rectTok);
            var btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            var icon = CreateImage("Icon", bg.rectTransform, iconSp, Image.Type.Simple);
            icon.preserveAspect = true;
            StretchFull(icon.rectTransform, 6f, 6f);
            icon.raycastTarget = false;
            return (btn, icon);
        }

        static TMP_InputField AttachInputField(GameObject host, string placeholderText, float fontSize, Color textColor, Color phColor, float padL, float padR, TMP_FontAsset font)
        {
            var area = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
            area.transform.SetParent(host.transform, false);
            var aRt = area.GetComponent<RectTransform>();
            aRt.anchorMin = Vector2.zero;
            aRt.anchorMax = Vector2.one;
            aRt.offsetMin = new Vector2(padL, 4f);
            aRt.offsetMax = new Vector2(-padR, -4f);

            var ph = CreateText("Placeholder", aRt, placeholderText, fontSize, phColor, TextAlignmentOptions.MidlineLeft, font);
            StretchFull(ph.rectTransform);
            var txt = CreateText("Text", aRt, "", fontSize, textColor, TextAlignmentOptions.MidlineLeft, font);
            StretchFull(txt.rectTransform);

            var input = host.AddComponent<TMP_InputField>();
            input.textViewport = aRt;
            input.textComponent = txt;
            input.placeholder = ph;
            input.characterLimit = 16;
            return input;
        }

        static Image CreateRectImage(string name, RectTransform parent, Sprite sprite, JToken rectTok)
        {
            var img = CreateImage(name, parent, sprite, Image.Type.Simple);
            PlaceRect(img.rectTransform, rectTok);
            return img;
        }

        static void PlaceRect(RectTransform rt, JToken rectTok)
        {
            PlaceTopLeft(rt, rectTok.Value<float>("x"), rectTok.Value<float>("y"), rectTok.Value<float>("w"), rectTok.Value<float>("h"));
        }

        static void FlipHorizontalInPlace(RectTransform rt)
        {
            rt.localScale = new Vector3(-1f, 1f, 1f);
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x + rt.sizeDelta.x, rt.anchoredPosition.y);
        }

        static RectTransform FindStageRoot(Transform root)
        {
            var found = root.Find("FlashStage_1920x1120") as RectTransform;
            return found != null ? found : root.GetComponent<RectTransform>();
        }

        static void DestroyChildIfExists(Transform parent, string childName)
        {
            var existing = parent.Find(childName);
            if (existing != null) Object.DestroyImmediate(existing.gameObject);
        }

        static Sprite LoadPanelSprite(string fileName) => LoadSprite($"{PanelsArtRoot}/{fileName}");
        static Sprite LoadCoreSprite(string fileName) => LoadSprite($"{ArtUiRoot}/{fileName}");

        static Sprite LoadSprite(string path)
        {
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sp == null) Debug.LogWarning("[Phase2WorldPanelBuilder] Missing Sprite at " + path);
            return sp;
        }

        static Image CreateImage(string name, RectTransform parent, Sprite sprite, Image.Type type)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null ? type : Image.Type.Simple;
            return img;
        }

        static TMP_Text CreateText(string name, RectTransform parent, string text, float size, Color color, TextAlignmentOptions align, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.enableWordWrapping = true;
            return tmp;
        }

        static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static void StretchFull(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }
    }
}
