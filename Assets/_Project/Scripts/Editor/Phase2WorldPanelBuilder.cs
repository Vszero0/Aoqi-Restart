using System.IO;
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
    public static class Phase2WorldPanelBuilder
    {
        const string ArtUiRoot = "Assets/_Project/ArtUI";
        const string PanelsArtRoot = ArtUiRoot + "/Panels";
        const string TacticsArtRoot = PanelsArtRoot + "/Tactics";
        const string ElementsArtRoot = ArtUiRoot + "/Icons/Elements";
        const string FontSdfPath = ArtUiRoot + "/Fonts/SourceHanSansCN_SDF.asset";
        const string LayoutConfigPath = "Assets/_Project/Configs/phase2-ui-layout.json";
        const string TacticsLayoutPath = "Assets/_Project/Configs/tactics-1to1-layout.json";
        const string WorldScenePath = "Assets/_Project/Scenes/WorldScene.unity";

        [MenuItem("Aoqi/World Flow/Update Tactics Panel (1:1 Classic)")]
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

        [MenuItem("Aoqi/World Flow/Install Phase 2 Panels into WorldScene")]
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
                    if (dirty) importer.SaveAndReimport();
                }
            }
        }

        public static void InstallIntoStage(MainHudController hud, RectTransform stageRt, TMP_FontAsset cnFont)
        {
            ConfigurePanelSprites();
            JObject layout = JObject.Parse(File.ReadAllText(LayoutConfigPath));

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
            var bagCtrl = BuildPetBagPanel(stageRt, (JObject)layout["bag"], assetCache, cnFont);
            var whCtrl = BuildPetWarehousePanel(stageRt, (JObject)layout["warehouse"], assetCache, cnFont);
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

        static PetBagPanelController BuildPetBagPanel(RectTransform stageRt, JObject cfg, PetAssetCache cache, TMP_FontAsset cnFont)
        {
            var rootGo = new GameObject("OfficialPetBagPanel", typeof(RectTransform));
            rootGo.transform.SetParent(stageRt, false);
            var rootRt = rootGo.GetComponent<RectTransform>();
            StretchFull(rootRt);

            // 1. Official Full Background
            var bg = CreateImage("BagBackground", rootRt, LoadPanelSprite("bag_bg.png"), Image.Type.Simple);
            StretchFull(bg.rectTransform);

            // Top summary bar & official Close button
            var headerTxt = CreateText("HeaderSummary", rootRt, "背包 1/12 · 仓库 0 · 图鉴收集 1/18", 21, new Color(0.90f, 0.96f, 1f, 1f), TextAlignmentOptions.MidlineLeft, cnFont);
            PlaceTopLeft(headerTxt.rectTransform, 38f, 18f, 1280f, 40f);

            var closeImg = CreateRectImage("BtnClose", rootRt, LoadPanelSprite("bag_btn_close.png"), cfg["close"]);
            var closeBtn = closeImg.gameObject.AddComponent<Button>();

            // Toast banner (sleek translucent glass matching bag palette)
            var toastBg = CreateImage("ToastBanner", rootRt, null, Image.Type.Simple);
            toastBg.color = new Color(0.04f, 0.12f, 0.28f, 0.88f);
            PlaceTopLeft(toastBg.rectTransform, 510f, 62f, 900f, 42f);
            var toastTxt = CreateText("ToastText", toastBg.rectTransform, "", 20, new Color(1f, 0.94f, 0.58f, 1f), TextAlignmentOptions.Center, cnFont);
            StretchFull(toastTxt.rectTransform, 14f, 4f);
            toastBg.gameObject.SetActive(false);

            // 2. Left Vertical Circular Official Buttons (exact 1:1 Flash glass circles!)
            var circleSp = LoadPanelSprite("bag_side_circle.png");
            var sideObj = (JObject)cfg["side_actions"];

            var (toWhBtn, _) = CreateCircleActionButton("BtnToWarehouse", rootRt, circleSp, LoadPanelSprite("bag_btn_to_warehouse.png"), sideObj["warehouse"]);
            var eliteOffSp = LoadPanelSprite("wh_btn_elite_off.png");
            var eliteOnSp = LoadPanelSprite("wh_btn_elite_on.png");
            var (eliteBtn, eliteIconImg) = CreateCircleActionButton("BtnToggleElite", rootRt, circleSp, eliteOffSp, sideObj["elite"]);
            var (followBtn, _) = CreateCircleActionButton("BtnLocked_Follow", rootRt, circleSp, LoadPanelSprite("bag_btn_follow.png"), sideObj["follow"]);
            var (effectBtn, _) = CreateCircleActionButton("BtnLocked_Effect", rootRt, circleSp, LoadPanelSprite("bag_btn_effect.png"), sideObj["effect"]);

            // Release circular glass button matching the exact same 84x84 glass circle style
            var relBg = CreateRectImage("BtnReleasePet", rootRt, circleSp, sideObj["release"]);
            var relBtn = relBg.gameObject.AddComponent<Button>();
            relBtn.targetGraphic = relBg;
            var relLbl = CreateText("Label", relBg.rectTransform, "放生", 20, new Color(1f, 0.78f, 0.72f, 1f), TextAlignmentOptions.Center, cnFont);
            StretchFull(relLbl.rectTransform, 6f, 6f);
            relLbl.raycastTarget = false;

            var sideLocked = new[]
            {
                new PetBagPanelController.LockedFeatureButton { Button = followBtn, FeatureName = "跟随", HintMessage = "精灵跟随功能将在后续开放（可在 Hierarchy 删除 BtnLocked_Follow 精简）。" },
                new PetBagPanelController.LockedFeatureButton { Button = effectBtn, FeatureName = "特效", HintMessage = "精灵外观特效预留入口（可在 Hierarchy 删除 BtnLocked_Effect 精简）。" },
            };

            // 3. Center Pet Showcase
            var selNameTxt = CreateText("SelectedPetName", rootRt, "小爆", 36, Color.white, TextAlignmentOptions.Center, cnFont);
            PlaceTopLeft(selNameTxt.rectTransform, 180f, 94f, 740f, 52f);

            var selMetaTxt = CreateText("SelectedPetMeta", rootRt, "火系 · 利爪 | 天赋：百里挑一", 20, new Color(0.84f, 0.94f, 1f, 1f), TextAlignmentOptions.Center, cnFont);
            PlaceTopLeft(selMetaTxt.rectTransform, 180f, 148f, 740f, 34f);

            var selPortrait = CreateImage("SelectedPetPortrait", rootRt, null, Image.Type.Simple);
            selPortrait.preserveAspect = true;
            PlaceTopLeft(selPortrait.rectTransform, 360f, 196f, 380f, 380f);
            selPortrait.raycastTarget = false;

            var selPowerTxt = CreateText("SelectedPetPower", rootRt, "战斗力：2,930", 28, new Color(1f, 0.88f, 0.34f, 1f), TextAlignmentOptions.Center, cnFont);
            PlaceTopLeft(selPowerTxt.rectTransform, 220f, 596f, 660f, 40f);

            var selHpTxt = CreateText("SelectedPetHp", rootRt, "当前血量：1580 / 1580", 22, new Color(0.62f, 1f, 0.72f, 1f), TextAlignmentOptions.Center, cnFont);
            PlaceTopLeft(selHpTxt.rectTransform, 220f, 640f, 660f, 34f);

            // 4. Right Official Info / Develop Glass Panel (high-contrast dark-navy glass + genuine ON/OFF tabs!)
            var infoBg = CreateRectImage("RightInfoPanelBg", rootRt, LoadPanelSprite("bag_info_bg.png"), cfg["info_bg"]);
            infoBg.raycastTarget = false;

            var tabInfoOn = LoadPanelSprite("bag_tab_info_on.png");
            var tabInfoOff = LoadPanelSprite("bag_tab_info_off.png");
            var tabDevOn = LoadPanelSprite("bag_tab_dev_on.png");
            var tabDevOff = LoadPanelSprite("bag_tab_dev_off.png");

            var tabInfoImg = CreateRectImage("Tab_PetInfo", rootRt, tabInfoOn, cfg["tab_info"]);
            var tabInfoBtn = tabInfoImg.gameObject.AddComponent<Button>();

            var tabDevImg = CreateRectImage("Tab_PetDevelop", rootRt, tabDevOff, cfg["tab_develop"]);
            var tabDevBtn = tabDevImg.gameObject.AddComponent<Button>();

            var infoPage = new GameObject("Page_PetInfo", typeof(RectTransform));
            infoPage.transform.SetParent(rootRt, false);
            var infoPageRt = infoPage.GetComponent<RectTransform>();
            PlaceTopLeft(infoPageRt, 1034f, 174f, 792f, 588f);

            var statsTxt = CreateText("StatsBody", infoPageRt, "", 22, Color.white, TextAlignmentOptions.TopLeft, cnFont);
            statsTxt.lineSpacing = 7f;
            PlaceTopLeft(statsTxt.rectTransform, 14f, 6f, 764f, 220f);

            var skillsTxt = CreateText("SkillsBody", infoPageRt, "", 20, new Color(0.92f, 0.96f, 1f, 1f), TextAlignmentOptions.TopLeft, cnFont);
            skillsTxt.lineSpacing = 6f;
            PlaceTopLeft(skillsTxt.rectTransform, 14f, 232f, 764f, 348f);

            var devPage = new GameObject("Page_PetDevelop", typeof(RectTransform));
            devPage.transform.SetParent(rootRt, false);
            var devPageRt = devPage.GetComponent<RectTransform>();
            PlaceTopLeft(devPageRt, 1034f, 174f, 792f, 588f);

            var devSummaryTxt = CreateText("DevelopSummary", devPageRt, "", 21, Color.white, TextAlignmentOptions.TopLeft, cnFont);
            devSummaryTxt.lineSpacing = 8f;
            PlaceTopLeft(devSummaryTxt.rectTransform, 14f, 8f, 764f, 210f);

            var devSpecs = new (string objName, string title, string hint)[]
            {
                ("BtnDev_Level",       "等级提升", "后续可通过主线/经验果升级（初代核心保留）。"),
                ("BtnDev_Talent",      "天赋改造", "商业街·天赋改造屋花金币改造天赋（初代核心保留）。"),
                ("BtnDev_StarGod",     "星神装配", "星神馆·花金币猎星并装配星神（初代核心保留）。"),
                ("BtnDev_Study",       "学习力(预留)", "现代养成预留入口，可在 Hierarchy 直接删除精简。"),
                ("BtnDev_Equip",       "装备(预留)", "现代养成预留入口，可在 Hierarchy 直接删除精简。"),
                ("BtnDev_LegendStone", "传说石(预留)", "现代养成预留入口，可在 Hierarchy 直接删除精简。"),
            };
            var devLocked = new PetBagPanelController.LockedFeatureButton[devSpecs.Length];
            var slotNormSp = LoadPanelSprite("bag_slot_normal.png");
            for (int i = 0; i < devSpecs.Length; i++)
            {
                int row = i / 3;
                int col = i % 3;
                var cardImg = CreateImage(devSpecs[i].objName, devPageRt, slotNormSp, Image.Type.Simple);
                PlaceTopLeft(cardImg.rectTransform, 16f + col * 256f, 244f + row * 100f, 240f, 76f);
                var dBtn = cardImg.gameObject.AddComponent<Button>();
                dBtn.targetGraphic = cardImg;
                var dTxt = CreateText("Label", cardImg.rectTransform, devSpecs[i].title, 21, Color.white, TextAlignmentOptions.Center, cnFont);
                StretchFull(dTxt.rectTransform, 8f, 4f);
                dTxt.raycastTarget = false;
                devLocked[i] = new PetBagPanelController.LockedFeatureButton
                {
                    Button = dBtn,
                    FeatureName = devSpecs[i].title,
                    HintMessage = devSpecs[i].hint
                };
            }
            devPage.SetActive(false);

            // 5. Bottom Official Pet Dock (100% genuine Flash dock + page bar + search bar + action icons!)
            var dockBg = CreateRectImage("BottomDockBg", rootRt, LoadPanelSprite("bag_dock_bg.png"), cfg["dock_bg"]);
            dockBg.raycastTarget = false;

            var pageBarBg = CreateRectImage("PageSelectorBg", rootRt, LoadPanelSprite("bag_page_bg.png"), cfg["page_bg"]);
            pageBarBg.raycastTarget = false;
            var pageTxt = CreateText("PageIndicator", pageBarBg.rectTransform, "1/1", 21, new Color(0.10f, 0.20f, 0.36f, 1f), TextAlignmentOptions.MidlineLeft, cnFont);
            PlaceTopLeft(pageTxt.rectTransform, 24f, 4f, 110f, 38f);
            var sortModeTxt = CreateText("SortModeLabel", pageBarBg.rectTransform, "默认顺序", 18, new Color(0.14f, 0.26f, 0.44f, 1f), TextAlignmentOptions.MidlineRight, cnFont);
            PlaceTopLeft(sortModeTxt.rectTransform, 140f, 4f, 158f, 38f);

            // Genuine official Flash search bar (shape 1695 + magnifying glass 1698)
            var searchBg = CreateRectImage("BagSearchInput", rootRt, LoadPanelSprite("bag_search_bg.png"), cfg["search_bg"]);
            var searchIcon = CreateImage("SearchIcon", searchBg.rectTransform, LoadPanelSprite("bag_search_icon.png"), Image.Type.Simple);
            PlaceTopLeft(searchIcon.rectTransform, 210f, 8f, 26f, 26f);
            searchIcon.raycastTarget = false;
            var searchInput = AttachInputField(searchBg.gameObject, "搜索精灵名...", 18, Color.white, new Color(0.84f, 0.92f, 1f, 0.72f), 16f, 44f, cnFont);

            // Official Bottom Action Buttons
            var healBtn = CreateRectImage("BtnHealAll", rootRt, LoadPanelSprite("bag_btn_heal.png"), cfg["btn_heal"]).gameObject.AddComponent<Button>();
            var tacBtn = CreateRectImage("BtnOpenTactics", rootRt, LoadPanelSprite("bag_btn_tactics.png"), cfg["btn_tactics"]).gameObject.AddComponent<Button>();
            var whBtn = CreateRectImage("BtnOpenWarehouse", rootRt, LoadPanelSprite("bag_btn_warehouse.png"), cfg["btn_warehouse"]).gameObject.AddComponent<Button>();
            var sortBtn = CreateRectImage("BtnSortBag", rootRt, LoadPanelSprite("bag_btn_sort.png"), cfg["btn_sort"]).gameObject.AddComponent<Button>();

            // Page arrows
            var arrSprite = LoadPanelSprite("bag_btn_arrow.png");
            var prevBtn = CreateRectImage("BtnPrevPage", rootRt, arrSprite, cfg["btn_prev"]).gameObject.AddComponent<Button>();
            var nextImg = CreateRectImage("BtnNextPage", rootRt, arrSprite, cfg["btn_next"]);
            FlipHorizontalInPlace(nextImg.rectTransform);
            var nextBtn = nextImg.gameObject.AddComponent<Button>();

            // 12 Official Bag Pet Slots
            var slotNormal = LoadPanelSprite("bag_slot_normal.png");
            var slotSelected = LoadPanelSprite("bag_slot_selected.png");
            var slotEmpty = LoadPanelSprite("bag_slot_empty.png");
            var deployedBadgeSp = LoadPanelSprite("bag_badge_deployed.png");

            var slotsArr = (JArray)cfg["slots"];
            var bagSlots = new PetBagPanelController.BagSlotRefs[slotsArr.Count];
            for (int i = 0; i < slotsArr.Count; i++)
            {
                var sTok = slotsArr[i];
                var cardImg = CreateRectImage($"BagSlot_{i}", rootRt, slotNormal, sTok);
                var btn = cardImg.gameObject.AddComponent<Button>();
                btn.targetGraphic = cardImg;

                var avImg = CreateImage("Avatar", cardImg.rectTransform, null, Image.Type.Simple);
                avImg.preserveAspect = true;
                PlaceTopLeft(avImg.rectTransform, 13f, 12f, 70f, 70f);
                avImg.raycastTarget = false;

                var nmTxt = CreateText("PetName", cardImg.rectTransform, "", 20, Color.white, TextAlignmentOptions.MidlineLeft, cnFont);
                PlaceTopLeft(nmTxt.rectTransform, 96f, 8f, 124f, 30f);
                nmTxt.raycastTarget = false;

                var lvTxt = CreateText("Level", cardImg.rectTransform, "", 16, new Color(1f, 0.94f, 0.56f, 1f), TextAlignmentOptions.MidlineRight, cnFont);
                PlaceTopLeft(lvTxt.rectTransform, 220f, 10f, 60f, 26f);
                lvTxt.raycastTarget = false;

                var hpBarBg = CreateImage("HpBarBg", cardImg.rectTransform, null, Image.Type.Simple);
                hpBarBg.color = new Color(0.06f, 0.10f, 0.18f, 0.85f);
                PlaceTopLeft(hpBarBg.rectTransform, 96f, 42f, 184f, 14f);
                hpBarBg.raycastTarget = false;

                var hpFill = CreateImage("HpFill", hpBarBg.rectTransform, null, Image.Type.Simple);
                hpFill.color = new Color(0.24f, 0.86f, 0.36f, 1f);
                StretchFull(hpFill.rectTransform);
                hpFill.raycastTarget = false;

                var hpTxt = CreateText("HpText", cardImg.rectTransform, "", 15, new Color(0.94f, 0.98f, 1f, 1f), TextAlignmentOptions.MidlineLeft, cnFont);
                PlaceTopLeft(hpTxt.rectTransform, 96f, 60f, 118f, 24f);
                hpTxt.raycastTarget = false;

                // Official '出阵' badge neatly at bottom-right (zero overlap with Lv.50!)
                var badgeImg = CreateImage("DeployedBadge", cardImg.rectTransform, deployedBadgeSp, Image.Type.Simple);
                PlaceTopLeft(badgeImg.rectTransform, 214f, 60f, 65f, 27f);
                badgeImg.raycastTarget = false;
                badgeImg.gameObject.SetActive(false);

                bagSlots[i] = new PetBagPanelController.BagSlotRefs
                {
                    Button = btn,
                    CardBg = cardImg,
                    AvatarImage = avImg,
                    NameText = nmTxt,
                    LevelText = lvTxt,
                    HpText = hpTxt,
                    HpFillImage = hpFill,
                    HpBarRoot = hpBarBg.gameObject,
                    DeployedBadge = badgeImg.gameObject
                };
            }

            var ctrl = rootGo.AddComponent<PetBagPanelController>();
            ctrl.Configure(
                rootGo, closeBtn, toastTxt, headerTxt, cache,
                slotNormal, slotSelected, slotEmpty,
                bagSlots, prevBtn, nextBtn, pageTxt, searchInput,
                healBtn, tacBtn, whBtn, sortBtn, sortModeTxt,
                selPortrait, selNameTxt, selMetaTxt, selPowerTxt, selHpTxt,
                toWhBtn, eliteBtn, null, relBtn, relLbl, sideLocked,
                tabInfoBtn, tabDevBtn, tabInfoImg, tabDevImg,
                infoPage, devPage, statsTxt, skillsTxt, devSummaryTxt, devLocked);
            ctrl.ConfigureOfficialStateSprites(tabInfoOn, tabInfoOff, tabDevOn, tabDevOff, eliteOnSp, eliteOffSp, eliteIconImg);

            rootGo.SetActive(false);
            return ctrl;
        }

        static PetWarehousePanelController BuildPetWarehousePanel(RectTransform stageRt, JObject cfg, PetAssetCache cache, TMP_FontAsset cnFont)
        {
            var rootGo = new GameObject("OfficialPetWarehousePanel", typeof(RectTransform));
            rootGo.transform.SetParent(stageRt, false);
            var rootRt = rootGo.GetComponent<RectTransform>();
            StretchFull(rootRt);

            // 1. Official 1920x1120 Warehouse Background (0px origin = (0,0)!)
            var bg = CreateImage("WarehouseBg", rootRt, LoadPanelSprite("wh_bg.png"), Image.Type.Simple);
            StretchFull(bg.rectTransform);

            // Top summary cleanly placed next to '仓库 STOREHOUSE' logo + official Close button
            var headerTxt = CreateText("HeaderSummary", rootRt, "精灵仓库（0） · 背包 1/12 · 图鉴 1/18", 22, Color.white, TextAlignmentOptions.MidlineLeft, cnFont);
            PlaceTopLeft(headerTxt.rectTransform, 210f, 22f, 760f, 42f);

            // Clean unobtrusive top-left "返回背包" link right beside header (no blue login pill!)
            var goBagGo = new GameObject("BtnGoBag", typeof(RectTransform), typeof(Image), typeof(Button));
            goBagGo.transform.SetParent(rootRt, false);
            PlaceTopLeft(goBagGo.GetComponent<RectTransform>(), 868f, 22f, 146f, 40f);
            goBagGo.GetComponent<Image>().color = new Color(0.10f, 0.32f, 0.62f, 0.72f);
            var goBagBtn = goBagGo.GetComponent<Button>();
            var goBagLbl = CreateText("Label", goBagGo.GetComponent<RectTransform>(), "‹ 返回背包", 19, new Color(0.95f, 0.98f, 1f, 1f), TextAlignmentOptions.Center, cnFont);
            StretchFull(goBagLbl.rectTransform);
            goBagLbl.raycastTarget = false;

            var closeBtn = CreateRectImage("BtnClose", rootRt, LoadPanelSprite("wh_btn_close.png"), cfg["close"]).gameObject.AddComponent<Button>();

            var toastBg = CreateImage("ToastBanner", rootRt, null, Image.Type.Simple);
            toastBg.color = new Color(0.04f, 0.14f, 0.30f, 0.88f);
            PlaceTopLeft(toastBg.rectTransform, 212f, 74f, 740f, 42f);
            var toastTxt = CreateText("ToastText", toastBg.rectTransform, "", 19, new Color(1f, 0.95f, 0.60f, 1f), TextAlignmentOptions.Center, cnFont);
            StretchFull(toastTxt.rectTransform, 14f, 4f);
            toastBg.gameObject.SetActive(false);

            // 2. Left 3 Official Vertical Warehouse Tabs (genuine ON gold / OFF dark-blue sprites!)
            var t0On = LoadPanelSprite("wh_tab_normal_on.png");
            var t0Off = LoadPanelSprite("wh_tab_normal_off.png");
            var t1On = LoadPanelSprite("wh_tab_elite_on.png");
            var t1Off = LoadPanelSprite("wh_tab_elite_off.png");
            var t2On = LoadPanelSprite("wh_tab_released_on.png");
            var t2Off = LoadPanelSprite("wh_tab_released_off.png");

            var t0Img = CreateRectImage("Tab_NormalWarehouse", rootRt, t0On, cfg["tab_0"]);
            var t0Btn = t0Img.gameObject.AddComponent<Button>();
            var t1Img = CreateRectImage("Tab_EliteWarehouse", rootRt, t1Off, cfg["tab_1"]);
            var t1Btn = t1Img.gameObject.AddComponent<Button>();
            var t2Img = CreateRectImage("Tab_ReleasedWarehouse", rootRt, t2Off, cfg["tab_2"]);
            var t2Btn = t2Img.gameObject.AddComponent<Button>();

            // 3. Left Showcase Official Buttons & Clean Power Ribbon
            var eliteOffSp = LoadPanelSprite("wh_btn_elite_off.png");
            var eliteOnSp = LoadPanelSprite("wh_btn_elite_on.png");
            var pEliteImg = CreateRectImage("BtnPreviewElite", rootRt, eliteOffSp, cfg["btn_elite"]);
            var pEliteBtn = pEliteImg.gameObject.AddComponent<Button>();

            var pRelImg = CreateRectImage("BtnPreviewRelease", rootRt, LoadPanelSprite("wh_btn_detail.png"), cfg["btn_release"]);
            var pRelBtn = pRelImg.gameObject.AddComponent<Button>();
            var pRelSub = CreateText("SubLabel", pRelImg.rectTransform, "放生", 15, new Color(1f, 0.82f, 0.72f, 1f), TextAlignmentOptions.Bottom, cnFont);
            PlaceTopLeft(pRelSub.rectTransform, 0f, 70f, 88f, 22f);
            pRelSub.raycastTarget = false;

            var pNameTxt = CreateText("PreviewName", rootRt, "当前仓库为空", 34, Color.white, TextAlignmentOptions.Center, cnFont);
            PlaceTopLeft(pNameTxt.rectTransform, 280f, 134f, 640f, 52f);

            var pPortrait = CreateImage("PreviewPortrait", rootRt, null, Image.Type.Simple);
            pPortrait.preserveAspect = true;
            PlaceTopLeft(pPortrait.rectTransform, 390f, 214f, 380f, 380f);
            pPortrait.raycastTarget = false;

            var pInfoTxt = CreateText("PreviewInfo", rootRt, "", 21, new Color(0.10f, 0.22f, 0.38f, 1f), TextAlignmentOptions.Center, cnFont);
            pInfoTxt.lineSpacing = 8f;
            PlaceTopLeft(pInfoTxt.rectTransform, 250f, 634f, 680f, 176f);

            // Genuine official clean power ribbon (00000 stripped!)
            var powerRibbon = CreateRectImage("PowerRibbon", rootRt, LoadPanelSprite("wh_power_ribbon.png"), cfg["power_ribbon"]);
            powerRibbon.preserveAspect = true;
            powerRibbon.raycastTarget = false;
            var pPowerTxt = CreateText("PowerValue", powerRibbon.rectTransform, "", 32, new Color(1f, 0.90f, 0.30f, 1f), TextAlignmentOptions.MidlineLeft, cnFont);
            PlaceTopLeft(pPowerTxt.rectTransform, 176f, 36f, 220f, 56f);
            pPowerTxt.raycastTarget = false;

            // 4. Top-Right 11 Official Job Icon Hitboxes (directly over icons baked in wh_bg.png — ZERO overlay clutter!)
            var jobCfg = (JObject)cfg["job_icons_bar"];
            int jobCount = jobCfg.Value<int>("count");
            float jx0 = jobCfg.Value<float>("x");
            float jy0 = jobCfg.Value<float>("y");
            float jw = jobCfg.Value<float>("w") / jobCount;
            float jh = jobCfg.Value<float>("h");
            var jobBtns = new Button[jobCount];
            for (int i = 0; i < jobCount; i++)
            {
                var hit = CreateImage($"TopJobFilter_{i}", rootRt, null, Image.Type.Simple);
                hit.color = new Color(1f, 1f, 1f, 0.001f);
                PlaceTopLeft(hit.rectTransform, jx0 + i * jw, jy0, jw, jh);
                jobBtns[i] = hit.gameObject.AddComponent<Button>();
            }

            // 5. Right-Edge 9 Official Vertical Attribute Filter Tabs (wh_attr_0..8.png at exact Flash x=1790!)
            var attrsArr = (JArray)cfg["attrs"];
            var attrBtns = new Button[attrsArr.Count];
            for (int i = 0; i < attrsArr.Count; i++)
            {
                var aTok = (JObject)attrsArr[i];
                var aImg = CreateRectImage($"RightAttrTab_{i}", rootRt, LoadPanelSprite(aTok.Value<string>("file")), aTok);
                var aBtn = aImg.gameObject.AddComponent<Button>();
                aBtn.targetGraphic = aImg;
                attrBtns[i] = aBtn;
            }

            // 6. Right 5x5 Official Grid at 0px-Exact Sprite 742 Coords
            var whSlotSp = LoadPanelSprite("wh_slot.png");
            var slotsArr = (JArray)cfg["slots"];
            var slots25 = new PetWarehousePanelController.WarehouseSlotRefs[slotsArr.Count];
            for (int i = 0; i < slotsArr.Count; i++)
            {
                var slotBg = CreateRectImage($"WhSlot_{i}", rootRt, whSlotSp, slotsArr[i]);
                var btn = slotBg.gameObject.AddComponent<Button>();
                btn.targetGraphic = slotBg;

                var selBorder = CreateImage("SelectionBorder", slotBg.rectTransform, null, Image.Type.Simple);
                selBorder.color = new Color(1f, 0.84f, 0.20f, 0.36f);
                StretchFull(selBorder.rectTransform, 2f, 2f);
                selBorder.raycastTarget = false;
                selBorder.enabled = false;

                var avImg = CreateImage("Avatar", slotBg.rectTransform, null, Image.Type.Simple);
                avImg.preserveAspect = true;
                PlaceTopLeft(avImg.rectTransform, 16f, 12f, 94f, 90f);
                avImg.raycastTarget = false;

                var lvTxt = CreateText("Level", slotBg.rectTransform, "", 16, Color.white, TextAlignmentOptions.MidlineLeft, cnFont);
                PlaceTopLeft(lvTxt.rectTransform, 8f, 98f, 76f, 24f);
                lvTxt.raycastTarget = false;

                var eliteBadge = CreateText("EliteStar", slotBg.rectTransform, "", 20, new Color(1f, 0.88f, 0.20f, 1f), TextAlignmentOptions.MidlineRight, cnFont);
                PlaceTopLeft(eliteBadge.rectTransform, 88f, 6f, 32f, 26f);
                eliteBadge.raycastTarget = false;

                slots25[i] = new PetWarehousePanelController.WarehouseSlotRefs
                {
                    Button = btn,
                    SlotBg = slotBg,
                    AvatarImage = avImg,
                    LevelText = lvTxt,
                    EliteBadge = eliteBadge,
                    SelectionBorder = selBorder
                };
            }

            // 7. Bottom Paging & Search Input seated EXACTLY inside wh_bg.png's built-in bottom bar!
            var whArr = LoadPanelSprite("wh_btn_arrow.png");
            var prevImg = CreateRectImage("BtnPrevPage", rootRt, whArr, cfg["btn_prev"]);
            FlipHorizontalInPlace(prevImg.rectTransform);
            var prevBtn = prevImg.gameObject.AddComponent<Button>();

            var pageTxt = CreateText("PageText", rootRt, "1/1", 20, new Color(0.14f, 0.24f, 0.38f, 1f), TextAlignmentOptions.Center, cnFont);
            PlaceRect(pageTxt.rectTransform, cfg["page_text"]);

            var nextBtn = CreateRectImage("BtnNextPage", rootRt, whArr, cfg["btn_next"]).gameObject.AddComponent<Button>();

            var searchBg = CreateImage("WarehouseSearchInput", rootRt, null, Image.Type.Simple);
            searchBg.color = new Color(1f, 1f, 1f, 0.001f); // transparent overlay inside official wh_bg search bar!
            PlaceRect(searchBg.rectTransform, cfg["search_box"]);
            var searchInput = AttachInputField(searchBg.gameObject, "输入精灵名搜索", 18, new Color(0.12f, 0.22f, 0.36f, 1f), new Color(0.38f, 0.48f, 0.62f, 0.85f), 10f, 12f, cnFont);

            // 8. Official Bottom Operation Buttons (放入背包 / 快速放入 / 取回精灵)
            var toBagBtn = CreateRectImage("BtnToBag", rootRt, LoadPanelSprite("wh_btn_to_bag.png"), cfg["btn_to_bag"]).gameObject.AddComponent<Button>();
            var quickBagBtn = CreateRectImage("BtnQuickToBag", rootRt, LoadPanelSprite("wh_btn_quick_bag.png"), cfg["btn_quick_bag"]).gameObject.AddComponent<Button>();
            var restoreImg = CreateRectImage("BtnRestorePet", rootRt, LoadPanelSprite("wh_btn_restore.png"), cfg["btn_restore"]);
            var restoreBtn = restoreImg.gameObject.AddComponent<Button>();
            restoreImg.gameObject.SetActive(false);

            var ctrl = rootGo.AddComponent<PetWarehousePanelController>();
            ctrl.Configure(
                rootGo, closeBtn, goBagBtn, headerTxt, toastTxt, cache,
                t0Btn, t1Btn, t2Btn, t0Img, t1Img, t2Img,
                pPortrait, pNameTxt, pInfoTxt, pEliteBtn, null, pRelBtn,
                slots25, prevBtn, nextBtn, pageTxt, searchInput,
                null, null, null, null,
                toBagBtn, quickBagBtn, restoreBtn);
            ctrl.ConfigureOfficialStateSprites(
                t0On, t0Off, t1On, t1Off, t2On, t2Off,
                eliteOnSp, eliteOffSp, pEliteImg, pPowerTxt,
                jobBtns, attrBtns);

            rootGo.SetActive(false);
            return ctrl;
        }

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
