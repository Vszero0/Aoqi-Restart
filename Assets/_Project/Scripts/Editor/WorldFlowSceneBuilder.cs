using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.UI;
using Aoqi.Runtime.World;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace Aoqi.Editor
{
    public static class WorldFlowSceneBuilder
    {
        const string ArtUiRoot = "Assets/_Project/ArtUI";
        const string FontTtfPath = ArtUiRoot + "/Fonts/NotoSansSC-Bold.otf";
        const string FontSdfPath = ArtUiRoot + "/Fonts/SourceHanSansCN_SDF.asset";
        const string ScenesRoot = "Assets/_Project/Scenes";
        const string TitleScenePath = ScenesRoot + "/TitleScene.unity";
        const string WorldScenePath = ScenesRoot + "/WorldScene.unity";
        const string BattleSandboxPath = ScenesRoot + "/BattleSandbox.unity";
        const string MapConfigPath = "Assets/_Project/Configs/world-maps.json";
        const string LayoutConfigPath = "Assets/_Project/Configs/flash-ui-layout.json";

        const float StageW = 1920f;
        const float StageH = 1120f;

        [MenuItem("Aoqi/World Flow/Update TitleScene (Add Classic Starter Picker)")]
        public static void UpdateTitleOnlyInteractive()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(TitleScenePath) && !EditorUtility.DisplayDialog(
                    "更新 TitleScene",
                    "将重建 TitleScene 以接入初代御三家（小爆/小酷/小蓝）创角选择，并清理 Build Settings 中失效的 SampleScene。\n\nWorldScene 不会被改动。",
                    "更新 TitleScene", "取消"))
                return;

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            ConfigureArtUiSprites();
            TMP_FontAsset cnFont = EnsureChineseTmpFont();
            EnsureFolder(ScenesRoot);
            JObject layout = JObject.Parse(File.ReadAllText(LayoutConfigPath));
            BuildTitleScene(layout, cnFont);
            RegisterBuildScenes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog("Aoqi World Flow", "TitleScene 已更新（已加入初代御三家三选一，WorldScene 未受影响）！", "好的");
        }

        [MenuItem("Aoqi/Tools (Danger - Overwrite)/Rebuild 1:1 Official Title & World Scenes")]
        public static void BuildAllInteractive()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!EditorUtility.DisplayDialog(
                    "警告：覆盖重建场景",
                    "此操作会从零覆盖重建 TitleScene.unity 和 WorldScene.unity，你在 Unity Hierarchy 中手动调整的布局将会丢失！\n\n确定要覆盖重建吗？",
                    "确定覆盖", "取消"))
                return;
            BuildAllCore();
            EditorUtility.DisplayDialog("Aoqi World Flow", "已按官方 Flash 1:1 原图与精确像素坐标重建 TitleScene 与 WorldScene！", "好的");
        }

        public static void BuildAllBatch()
        {
            BuildAllCore();
            AssetDatabase.SaveAssets();
            Debug.Log("[WorldFlowSceneBuilder] 1:1 Official Batch build finished successfully.");
        }

        static void BuildAllCore()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            ConfigureArtUiSprites();
            TMP_FontAsset cnFont = EnsureChineseTmpFont();
            EnsureFolder(ScenesRoot);

            JObject layout = JObject.Parse(File.ReadAllText(LayoutConfigPath));
            BuildTitleScene(layout, cnFont);
            BuildWorldScene(layout, cnFont);
            RegisterBuildScenes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        static void ConfigureArtUiSprites()
        {
            if (!Directory.Exists(ArtUiRoot)) return;
            foreach (string file in Directory.GetFiles(ArtUiRoot))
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
                    string fname = Path.GetFileName(assetPath);
                    if (fname == "avatar_boy_official.png" || fname == "avatar_girl_official.png")
                    {
                        var settings = new TextureImporterSettings();
                        importer.ReadTextureSettings(settings);
                        settings.spriteAlignment = (int)SpriteAlignment.Custom;
                        settings.spritePivot = new Vector2(0.5f, 0.06f);
                        importer.SetTextureSettings(settings);
                        dirty = true;
                    }
                    else if (fname == "dialog_panel_official.png")
                    {
                        var b = new Vector4(90, 86, 90, 110);
                        if (importer.spriteBorder != b)
                        {
                            importer.spriteBorder = b;
                            dirty = true;
                        }
                    }
                    if (dirty) importer.SaveAndReimport();
                }
            }
        }

        static TMP_FontAsset EnsureChineseTmpFont()
        {
            // Ensure TTF has Include Font Data enabled so TMP FontEngine can always load it
            if (AssetImporter.GetAtPath(FontTtfPath) is TrueTypeFontImporter ttfImporter && !ttfImporter.includeFontData)
            {
                ttfImporter.includeFontData = true;
                ttfImporter.SaveAndReimport();
            }

            if (File.Exists(FontSdfPath))
                AssetDatabase.DeleteAsset(FontSdfPath);

            var ttf = AssetDatabase.LoadAssetAtPath<Font>(FontTtfPath);
            if (ttf == null)
            {
                Debug.LogError("[WorldFlowSceneBuilder] Missing TTF font at " + FontTtfPath);
                return null;
            }

            var fontAsset = TMP_FontAsset.CreateFontAsset(
                ttf,
                48,
                6,
                GlyphRenderMode.SDFAA,
                1024,
                1024,
                AtlasPopulationMode.Dynamic,
                true);

            if (fontAsset == null)
            {
                Debug.LogError("[WorldFlowSceneBuilder] TMP_FontAsset.CreateFontAsset returned null!");
                return null;
            }

            // Pre-populate common UI characters BEFORE saving atlas textures so Edit Mode renders Chinese immediately!
            string preloadChars =
                "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz" +
                " ,.:;!?()[]-_·|/%~《》【】（）！：，。、" +
                "奥奇传说重启初代五王时代单机重制版广场商业街星神馆精灵医院战神圣殿召唤圣地星光大道" +
                "存档位开始新冒险创建角色小奥奇昵称进入世界返回标题当前位置金币主线任务探索暂未开放敬请期待" +
                "聊天邮箱联盟排行好友人物战术养成农场百星会员地图音效屏蔽提示知道了确认取消男女空点击片区" +
                "命运长街系冰火迷城雷霆大陆万里龙城奇迹之地师竞技空间清润森林乐园灵界圣域万灵异形天际尽头" +
                "宝石群岛百慕大峡谷领域亚特兰蒂斯虚构国寰之始源天启山麓边界岛正在施工开发中接入战斗已拉取区域子图" +
                "官方资料表后续开放系统界面关闭显示隐藏场景名称新建删除切换账号登录注册其他用户" +
                "菜单按开关继续游戏保存进度成功所在角色到本地奇奇助手欢迎来到点击地图球传" +
                "畅游七大核心穿梭随时静音开启背景音乐嘿戴上红框眼镜是不是看起来很聪明呀方向键" +
                "控制自由走动啦哇以后花金币猎星唤醒强力就在这里呢受伤或进化都可以找医护好霸气" +
                "等接好就能挑战神秘先四处逛逛熟悉一下地形吧闪亮听说必经之路专属于你加油提示" +
                "初始伙伴御三家小爆酷蓝火系利爪草平衡水射击普攻热爪超杀球附带灼烧提防冲击中毒拍暴浪花冻伤" +
                "图鉴背包仓库精英放生回血入库出阵布阵挑战奖励获得物品确定取消选择你的";
            fontAsset.TryAddCharacters(preloadChars, out _);

            fontAsset.name = "SourceHanSansCN_SDF";
            AssetDatabase.CreateAsset(fontAsset, FontSdfPath);

            if (fontAsset.material != null)
            {
                fontAsset.material.name = "SourceHanSansCN_SDF Material";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }
            if (fontAsset.atlasTextures != null)
            {
                for (int i = 0; i < fontAsset.atlasTextures.Length; i++)
                {
                    if (fontAsset.atlasTextures[i] != null)
                    {
                        fontAsset.atlasTextures[i].name = $"SourceHanSansCN_SDF Atlas {i}";
                        AssetDatabase.AddObjectToAsset(fontAsset.atlasTextures[i], fontAsset);
                    }
                }
            }

            // Register in persistent TMP Settings fallback list too
            if (TMP_Settings.instance != null && TMP_Settings.fallbackFontAssets != null)
            {
                TMP_Settings.fallbackFontAssets.RemoveAll(f => f == null || f.name == "SourceHanSansCN_SDF");
                TMP_Settings.fallbackFontAssets.Add(fontAsset);
                EditorUtility.SetDirty(TMP_Settings.instance);
            }

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            Debug.Log("[WorldFlowSceneBuilder] Built persistent Chinese TMP SDF font with preloaded glyphs: " + FontSdfPath);
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontSdfPath);
        }

        static void BuildTitleScene(JObject layout, TMP_FontAsset cnFont)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateMainCamera(5.6f, new Color(0.03f, 0.08f, 0.18f, 1f));
            CreateEventSystem();

            var canvasGo = CreateCanvas("TitleCanvas");
            var canvasRt = CreateStageRoot(canvasGo.GetComponent<RectTransform>());

            // 1. 1:1 Official Flash Login Screen Background (1920x1120)
            var bgImg = CreateImage("OfficialLoginBg", canvasRt, LoadSprite("login_bg_official.png"), Image.Type.Simple);
            StretchFull(bgImg.rectTransform);

            // 2. 3 Official Save Pedestals in center arena (using real login_avatar_base, avatar_boy/girl, login_avatar_name)
            var pedestals = new TitleScreenController.SavePedestalRefs[3];
            var baseSprite = LoadSprite("login_avatar_base.png");
            var nameSprite = LoadSprite("login_avatar_name.png");
            var boySprite = LoadSprite("avatar_boy_official.png");
            var girlSprite = LoadSprite("avatar_girl_official.png");

            float[] pedestalX = { 480f, 960f, 1440f };
            for (int i = 0; i < 3; i++)
            {
                int slotIdx = i + 1;
                var slotRoot = new GameObject($"SavePedestal_{slotIdx}", typeof(RectTransform), typeof(Image), typeof(Button));
                slotRoot.transform.SetParent(canvasRt, false);
                var sRt = slotRoot.GetComponent<RectTransform>();
                PlaceTopLeft(sRt, pedestalX[i] - 210f, 260f, 420f, 580f);
                var hitImg = slotRoot.GetComponent<Image>();
                hitImg.color = new Color(1f, 1f, 1f, 0.001f); // invisible click zone over entire pedestal
                var selBtn = slotRoot.GetComponent<Button>();

                // Official pedestal glow ring
                var pedImg = CreateImage("PedestalBase", sRt, baseSprite, Image.Type.Simple);
                pedImg.rectTransform.anchorMin = new Vector2(0.5f, 0f);
                pedImg.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                pedImg.rectTransform.pivot = new Vector2(0.5f, 0f);
                pedImg.rectTransform.anchoredPosition = new Vector2(0f, 68f);
                pedImg.rectTransform.sizeDelta = new Vector2(380f, 154f);
                pedImg.raycastTarget = false;

                // Official classic 小奥奇 character art standing on pedestal
                var avImg = CreateImage("CharacterAvatar", sRt, boySprite, Image.Type.Simple);
                avImg.preserveAspect = true;
                avImg.rectTransform.anchorMin = new Vector2(0.5f, 0f);
                avImg.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                avImg.rectTransform.pivot = new Vector2(0.5f, 0f);
                avImg.rectTransform.anchoredPosition = new Vector2(0f, 130f);
                avImg.rectTransform.sizeDelta = new Vector2(300f, 380f);
                avImg.raycastTarget = false;

                // Official nameplate bar underneath pedestal
                var nmBg = CreateImage("NamePlate", sRt, nameSprite, Image.Type.Simple);
                nmBg.rectTransform.anchorMin = new Vector2(0.5f, 0f);
                nmBg.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                nmBg.rectTransform.pivot = new Vector2(0.5f, 0f);
                nmBg.rectTransform.anchoredPosition = new Vector2(0f, 0f);
                nmBg.rectTransform.sizeDelta = new Vector2(336f, 96f);
                nmBg.raycastTarget = false;

                var nmTxt = CreateText("PlayerName", nmBg.rectTransform, $"空存档位 {slotIdx}", 24, Color.white, TextAlignmentOptions.Center, cnFont);
                nmTxt.rectTransform.anchoredPosition = new Vector2(0f, 16f);
                nmTxt.rectTransform.sizeDelta = new Vector2(300f, 34f);

                var infoTxt = CreateText("SlotInfo", nmBg.rectTransform, "点击创建新角色", 17, new Color(1f, 0.92f, 0.55f, 1f), TextAlignmentOptions.Center, cnFont);
                infoTxt.rectTransform.anchoredPosition = new Vector2(0f, -18f);
                infoTxt.rectTransform.sizeDelta = new Vector2(300f, 26f);

                pedestals[i] = new TitleScreenController.SavePedestalRefs
                {
                    SlotIndex = slotIdx,
                    SelectButton = selBtn,
                    PedestalHighlight = pedImg,
                    CharacterAvatar = avImg,
                    NameText = nmTxt,
                    InfoText = infoTxt
                };
            }

            // 3. Selected Save Name inside the official bottom login bar white box (exact Flash input box slot)
            var summaryTxt = CreateText("SelectedSlotSummary", canvasRt, "新建存档1", 22, new Color(0.10f, 0.18f, 0.32f, 1f), TextAlignmentOptions.Center, cnFont);
            PlaceTopLeft(summaryTxt.rectTransform, 610f, 986f, 250f, 44f);

            // 4. Official Bottom Login Buttons placed at EXACT 1:1 Flash pixel coordinates!
            var loginBtn = CreateFlashButton("Btn_AQLogin", canvasRt, layout["login"]["btn_aq_login"]);
            var regBtn = CreateFlashButton("Btn_Register", canvasRt, layout["login"]["btn_register"]);
            var otherBtn = CreateFlashButton("Btn_OtherDelete", canvasRt, layout["login"]["btn_other"]);

            // 5. Create Character Modal (official golden-cream dialog + Boy/Girl + Classic 3 Starters + Nickname)
            var modalDim = CreateImage("CreateCharacterModal", canvasRt, null, Image.Type.Simple);
            StretchFull(modalDim.rectTransform);
            modalDim.color = new Color(0f, 0f, 0f, 0.62f);

            var modalBox = CreateImage("DialogPanel", modalDim.rectTransform, LoadSprite("dialog_panel_official.png"), Image.Type.Sliced);
            modalBox.pixelsPerUnitMultiplier = 1.35f;
            modalBox.rectTransform.sizeDelta = new Vector2(860f, 740f);

            var mTitle = CreateText("ModalTitle", modalBox.rectTransform, "创建新小奥奇", 28, new Color(0.38f, 0.20f, 0.04f, 1f), TextAlignmentOptions.Center, cnFont);
            mTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            mTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            mTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            mTitle.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            mTitle.rectTransform.sizeDelta = new Vector2(-120f, 52f);

            // Boy / Girl selector cards
            var boyImg = CreateImage("PickBoyButton", modalBox.rectTransform, boySprite, Image.Type.Simple);
            boyImg.preserveAspect = true;
            boyImg.rectTransform.anchoredPosition = new Vector2(-160f, 152f);
            boyImg.rectTransform.sizeDelta = new Vector2(180f, 210f);
            var boyBtn = boyImg.gameObject.AddComponent<Button>();

            var girlImg = CreateImage("PickGirlButton", modalBox.rectTransform, girlSprite, Image.Type.Simple);
            girlImg.preserveAspect = true;
            girlImg.rectTransform.anchoredPosition = new Vector2(160f, 152f);
            girlImg.rectTransform.sizeDelta = new Vector2(180f, 210f);
            var girlBtn = girlImg.gameObject.AddComponent<Button>();

            // Classic Starter 3-Pick-1 row (1 小爆 / 4 小酷 / 7 小蓝)
            var starterSectionTitle = CreateText("StarterSectionTitle", modalBox.rectTransform, "选择初代初始伙伴（御三家三选一）", 21, new Color(0.36f, 0.22f, 0.08f, 1f), TextAlignmentOptions.Center, cnFont);
            starterSectionTitle.rectTransform.anchoredPosition = new Vector2(0f, 28f);
            starterSectionTitle.rectTransform.sizeDelta = new Vector2(680f, 34f);

            var starterSpecs = new (int unitId, string spriteFile, string label, float posX)[]
            {
                (ClassicStarterIds.XiaoBao, "starter_1.png", "小爆 · 火", -210f),
                (ClassicStarterIds.XiaoKu,  "starter_4.png", "小酷 · 草", 0f),
                (ClassicStarterIds.XiaoLan, "starter_7.png", "小蓝 · 水", 210f),
            };
            var starterOptions = new TitleScreenController.StarterOptionRefs[starterSpecs.Length];
            for (int i = 0; i < starterSpecs.Length; i++)
            {
                var spec = starterSpecs[i];
                var cardBg = CreateImage($"PickStarter_{spec.unitId}", modalBox.rectTransform, nameSprite, Image.Type.Simple);
                cardBg.rectTransform.anchoredPosition = new Vector2(spec.posX, -52f);
                cardBg.rectTransform.sizeDelta = new Vector2(186f, 118f);
                var cardBtn = cardBg.gameObject.AddComponent<Button>();
                cardBtn.targetGraphic = cardBg;

                var portrait = CreateImage("Portrait", cardBg.rectTransform, LoadSprite(spec.spriteFile), Image.Type.Simple);
                portrait.preserveAspect = true;
                portrait.rectTransform.anchoredPosition = new Vector2(0f, 14f);
                portrait.rectTransform.sizeDelta = new Vector2(88f, 88f);
                portrait.raycastTarget = false;

                var lbl = CreateText("Label", cardBg.rectTransform, spec.label, 19, Color.white, TextAlignmentOptions.Center, cnFont);
                lbl.rectTransform.anchoredPosition = new Vector2(0f, -40f);
                lbl.rectTransform.sizeDelta = new Vector2(170f, 28f);
                lbl.raycastTarget = false;

                starterOptions[i] = new TitleScreenController.StarterOptionRefs
                {
                    UnitId = spec.unitId,
                    SelectButton = cardBtn,
                    CardHighlight = cardBg,
                    PortraitImage = portrait,
                    NameLabel = lbl
                };
            }

            var starterHintTxt = CreateText("StarterHint", modalBox.rectTransform, "初始伙伴：小爆（火系·利爪）—— 普攻热爪，超杀火球附带灼烧！", 18, new Color(0.20f, 0.28f, 0.42f, 1f), TextAlignmentOptions.Center, cnFont);
            starterHintTxt.rectTransform.anchoredPosition = new Vector2(0f, -126f);
            starterHintTxt.rectTransform.sizeDelta = new Vector2(740f, 34f);

            // Nickname input field
            var inputBg = CreateImage("NameInputField", modalBox.rectTransform, LoadSprite("login_avatar_name.png"), Image.Type.Simple);
            inputBg.rectTransform.anchoredPosition = new Vector2(0f, -190f);
            inputBg.rectTransform.sizeDelta = new Vector2(420f, 64f);

            var textArea = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(inputBg.rectTransform, false);
            StretchFull(textArea.GetComponent<RectTransform>(), 24f, 10f);

            var placeholder = CreateText("Placeholder", textArea.GetComponent<RectTransform>(), "请输入小奥奇昵称...", 24, new Color(0.8f, 0.88f, 1f, 0.7f), TextAlignmentOptions.Center, cnFont);
            StretchFull(placeholder.rectTransform);
            var inputText = CreateText("Text", textArea.GetComponent<RectTransform>(), "", 26, Color.white, TextAlignmentOptions.Center, cnFont);
            StretchFull(inputText.rectTransform);

            var inputField = inputBg.gameObject.AddComponent<TMP_InputField>();
            inputField.textViewport = textArea.GetComponent<RectTransform>();
            inputField.textComponent = inputText;
            inputField.placeholder = placeholder;
            inputField.characterLimit = 12;

            // Official Flash OK (确定) & Golden Close (×) buttons
            var okImg = CreateImage("BtnConfirmCreate", modalBox.rectTransform, LoadSprite("dialog_btn_ok.png"), Image.Type.Simple);
            okImg.rectTransform.anchoredPosition = new Vector2(0f, -284f);
            okImg.rectTransform.sizeDelta = new Vector2(170f, 80f);
            var confirmBtn = okImg.gameObject.AddComponent<Button>();

            var closeImg = CreateImage("BtnCancelCreate", modalBox.rectTransform, LoadSprite("dialog_btn_close.png"), Image.Type.Simple);
            closeImg.rectTransform.anchorMin = new Vector2(1f, 1f);
            closeImg.rectTransform.anchorMax = new Vector2(1f, 1f);
            closeImg.rectTransform.pivot = new Vector2(1f, 1f);
            closeImg.rectTransform.anchoredPosition = new Vector2(-16f, -10f);
            closeImg.rectTransform.sizeDelta = new Vector2(58f, 58f);
            var cancelBtn = closeImg.gameObject.AddComponent<Button>();

            var controller = canvasGo.AddComponent<TitleScreenController>();
            controller.Configure(
                pedestals, boySprite, girlSprite,
                loginBtn, regBtn, otherBtn, summaryTxt,
                modalDim.gameObject, mTitle, inputField,
                boyBtn, girlBtn, boyImg, girlImg,
                starterOptions, starterHintTxt,
                confirmBtn, cancelBtn);

            modalDim.gameObject.SetActive(false);

            EditorSceneManager.SaveScene(scene, TitleScenePath);
            Debug.Log("[WorldFlowSceneBuilder] Saved 1:1 Official " + TitleScenePath);
        }

        static void BuildWorldScene(JObject layout, TMP_FontAsset cnFont)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Exact 1:1 camera for 1920x1120 at PPU 100 -> half height = 5.6 world units
            CreateMainCamera(5.6f, new Color(0.05f, 0.10f, 0.20f, 1f));
            CreateEventSystem();

            // 1. World Stage (1920x1120 official Flash scenes loaded dynamically from ExternalData)
            var stageRoot = new GameObject("WorldStage");
            var bgGo = new GameObject("MapBackground", typeof(SpriteRenderer));
            bgGo.transform.SetParent(stageRoot.transform, false);
            var bgSr = bgGo.GetComponent<SpriteRenderer>();
            bgSr.sortingOrder = -10;

            // 2. Official Classic 小奥奇 Player Avatar (NO MORE BLUE CIRCLE!)
            var playerGo = new GameObject("WorldPlayer");
            playerGo.transform.SetParent(stageRoot.transform, false);
            playerGo.transform.position = new Vector3(0f, -2.0f, 0f);

            var avatarSr = playerGo.AddComponent<SpriteRenderer>();
            var boySprite = LoadSprite("avatar_boy_official.png");
            var girlSprite = LoadSprite("avatar_girl_official.png");
            avatarSr.sprite = boySprite;
            avatarSr.sortingOrder = 20;
            // Real 2x sprite is ~900px tall -> scale 0.22 makes player ~2.0 world units tall (matches Flash proportion!)
            playerGo.transform.localScale = new Vector3(0.22f, 0.22f, 1f);

            var nameGo = new GameObject("NameLabel");
            nameGo.transform.SetParent(playerGo.transform, false);
            nameGo.transform.localPosition = new Vector3(0f, -0.7f, 0f);
            nameGo.transform.localScale = new Vector3(4.5f, 4.5f, 1f); // compensate parent 0.22 scale
            var nameTmp = nameGo.AddComponent<TextMeshPro>();
            if (cnFont != null) nameTmp.font = cnFont;
            nameTmp.text = "小奥奇";
            nameTmp.fontSize = 3.2f;
            nameTmp.alignment = TextAlignmentOptions.Center;
            nameTmp.color = Color.white;
            nameTmp.outlineWidth = 0.22f;
            nameTmp.outlineColor = new Color32(10, 24, 52, 255);
            nameTmp.sortingOrder = 25;

            var playerCtrl = playerGo.AddComponent<WorldPlayerController>();
            playerCtrl.Configure(avatarSr, boySprite, girlSprite, nameTmp);

            var mapCtrl = stageRoot.AddComponent<WorldMapController>();
            var mapConfigAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(MapConfigPath);
            mapCtrl.Configure(mapConfigAsset, bgSr, playerCtrl);

            // 3. 1:1 Official Flash HUD Canvas (exact 1920x1120 centered stage)
            var canvasGo = CreateCanvas("WorldHudCanvas");
            var canvasRt = CreateStageRoot(canvasGo.GetComponent<RectTransform>());

            // Official ControlBar Container (all 16 official Flash elements at exact 0px-error coordinates!)
            var cbRoot = new GameObject("OfficialControlBar", typeof(RectTransform));
            cbRoot.transform.SetParent(canvasRt, false);
            StretchFull(cbRoot.GetComponent<RectTransform>());
            var cbRt = cbRoot.GetComponent<RectTransform>();
            var cb = (JObject)layout["controlbar"];

            // Dock background bar
            CreateFlashImage("CB_DockBg", cbRt, cb["dock_bg"]);

            var featureBindings = new List<MainHudController.FeatureButtonBinding>();
            var cbSpec = new (string key, string title, string msg)[]
            {
                ("btn_chat",        "聊天",    "单机版暂不开放聊天系统（可直接在 Hierarchy 删除精简）。"),
                ("btn_mail",        "邮箱",    "系统邮件/公告箱暂未开放。"),
                ("btn_league",      "联盟",    "单机版预留入口（可直接在 Hierarchy 删除精简）。"),
                ("btn_rank",        "排行",    "单机版预留入口（可直接在 Hierarchy 删除精简）。"),
                ("btn_friend",      "好友",    "单机版预留入口（可直接在 Hierarchy 删除精简）。"),
                ("btn_hide_player", "屏蔽人物", "场景角色显示设置即将接入。"),
                ("btn_usercard",    "人物",    "小奥奇角色信息与装扮面板将在后续阶段接入。"),
                ("btn_pet",         "精灵",    "精灵背包与 1~1100 图鉴培养界面即将接入。"),
                ("btn_formation",   "战术",    "九宫格布阵与六大阵型面板将在战斗分支合并后接入。"),
                ("btn_develop",     "养成",    "星神、天赋改造与进化系统即将接入。"),
                ("btn_farm",        "农场",    "奥奇农场暂未开放，敬请期待！"),
                ("btn_baixing",     "百星会员", "单机版预留入口（可直接在 Hierarchy 隐藏或删除）。"),
            };

            Button hidePlayerBtn = null;
            foreach (var item in cbSpec)
            {
                var btn = CreateFlashButton($"CB_{item.key}", cbRt, cb[item.key]);
                if (item.key == "btn_hide_player") hidePlayerBtn = btn;
                featureBindings.Add(new MainHudController.FeatureButtonBinding
                {
                    Button = btn,
                    FeatureTitle = item.title,
                    LockedMessage = item.msg
                });
            }

            // Animated Talking Qiqi Assistant + Sleek Translucent Sapphire-Gold Speech Bubble!
            var qiqiBtn = CreateFlashButton("CB_btn_qiqi", cbRt, cb["btn_qiqi"]);
            var qiqiImg = qiqiBtn.GetComponent<Image>();
            qiqiImg.preserveAspect = true;

            var bubbleImg = CreateImage("QiqiSpeechBubble", cbRt, LoadSprite("qiqi_speech_bubble.png"), Image.Type.Simple);
            bubbleImg.preserveAspect = true;
            PlaceTopLeft(bubbleImg.rectTransform, 10f, 748f, 430f, 200f);
            var bubbleDismissBtn = bubbleImg.gameObject.AddComponent<Button>();
            bubbleDismissBtn.transition = Selectable.Transition.None;

            var bubbleTxt = CreateText("BubbleText", bubbleImg.rectTransform, "<color=#FFD966>奇奇：</color>欢迎来到奥奇广场！", 23, new Color(0.99f, 0.98f, 0.95f, 1f), TextAlignmentOptions.TopLeft, cnFont);
            bubbleTxt.lineSpacing = 8f;
            bubbleTxt.rectTransform.anchorMin = Vector2.zero;
            bubbleTxt.rectTransform.anchorMax = Vector2.one;
            bubbleTxt.rectTransform.offsetMin = new Vector2(28f, 48f);
            bubbleTxt.rectTransform.offsetMax = new Vector2(-28f, -26f);

            var qiqiCtrl = qiqiBtn.gameObject.AddComponent<QiqiAssistantController>();
            qiqiCtrl.Configure(qiqiImg, qiqiBtn, bubbleImg.gameObject, bubbleTxt, bubbleDismissBtn, mapCtrl);
            bubbleImg.gameObject.SetActive(false);

            // Official Music Mute/Unmute Toggle Button on ControlBar
            var musicBtn = CreateFlashButton("CB_btn_music", cbRt, cb["btn_music"]);

            // Center Official Map Orb (placed last so it renders cleanly above dock bar)
            var mapOrbBtn = CreateFlashButton("CB_btn_map", cbRt, cb["btn_map"]);
            // Official dark-blue strip (shape 385, depth 207): above the orb, below the map-name label
            var mapStripImg = CreateImage("CB_MapStrip", mapOrbBtn.GetComponent<RectTransform>(), LoadSprite("cb_map_strip.png"), Image.Type.Simple);
            mapStripImg.raycastTarget = false;
            PlaceTopLeft(mapStripImg.rectTransform, 1.6f, 107.1f, 152f, 39f);
            var mapNameTxt = CreateText("CurrentMapName", mapOrbBtn.GetComponent<RectTransform>(), "奥奇广场", 27, Color.white, TextAlignmentOptions.Center, cnFont);
            mapNameTxt.enableWordWrapping = false;
            mapNameTxt.enableAutoSizing = true;
            mapNameTxt.fontSizeMin = 20f;
            mapNameTxt.fontSizeMax = 28f;
            mapNameTxt.fontStyle = FontStyles.Bold;
            mapNameTxt.characterSpacing = 1.5f;
            mapNameTxt.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            mapNameTxt.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            mapNameTxt.rectTransform.pivot = new Vector2(0.5f, 0f);
            mapNameTxt.rectTransform.anchoredPosition = new Vector2(0f, 22f);
            mapNameTxt.rectTransform.sizeDelta = new Vector2(150f, 38f);

            // Official white side discs (sprite 449, depth 236/247) behind the music / hide-player icons
            var discLeft = CreateImage("CB_SideDisc_CB_btn_music", cbRt, LoadSprite("cb_side_disc_left.png"), Image.Type.Simple);
            discLeft.raycastTarget = false;
            PlaceTopLeft(discLeft.rectTransform, 819.3f, 1070.5f, 84f, 53f);
            var discRight = CreateImage("CB_SideDisc_CB_btn_hide_player", cbRt, LoadSprite("cb_side_disc_right.png"), Image.Type.Simple);
            discRight.raycastTarget = false;
            PlaceTopLeft(discRight.rectTransform, 1016.9f, 1070.5f, 84f, 53f);
            // Music / hide-player glyphs were created earlier, so move them above the discs (depth 245 / 256)
            musicBtn.transform.SetAsLastSibling();
            if (hidePlayerBtn != null) hidePlayerBtn.transform.SetAsLastSibling();

            // 4. 1:1 Official Flash World Map Overlay (ZERO user screenshot — 100% layered official SWF art!)
            var mapOverlayRoot = new GameObject("OfficialWorldMapOverlay", typeof(RectTransform));
            mapOverlayRoot.transform.SetParent(canvasRt, false);
            var wmRt = mapOverlayRoot.GetComponent<RectTransform>();
            StretchFull(wmRt);

            // Layer 1: Clean official ocean + islands background (1920x1120)
            var wmBg = CreateImage("WM_Background", wmRt, LoadSprite("wm_bg.png"), Image.Type.Simple);
            StretchFull(wmBg.rectTransform);

            // Layer 2: Official toggleable Flash area names overlay (1920x1120)
            var wmNames = CreateImage("WM_AreaNamesLayer", wmRt, LoadSprite("wm_area_names.png"), Image.Type.Simple);
            StretchFull(wmNames.rectTransform);
            wmNames.raycastTarget = false;

            // Layer 3: Official clean silver-gold frame + Aoqi Logo (NO "91 server" or "收藏" baked in!)
            var wmFrame = CreateImage("WM_Frame", wmRt, LoadSprite("wm_frame.png"), Image.Type.Simple);
            StretchFull(wmFrame.rectTransform);
            wmFrame.raycastTarget = false;

            // Dynamic location text centered inside the official top-left yellow banner of wm_frame.png
            var locTxt = CreateText("WM_CurrentLocation", wmRt, "当前位置：<color=#C43E00>奥奇广场</color>", 32, new Color(0.14f, 0.24f, 0.42f, 1f), TextAlignmentOptions.Center, cnFont);
            locTxt.enableWordWrapping = false;
            locTxt.enableAutoSizing = true;
            locTxt.fontSizeMin = 24f;
            locTxt.fontSizeMax = 34f;
            locTxt.fontStyle = FontStyles.Normal;
            locTxt.characterSpacing = 1.5f;
            PlaceTopLeft(locTxt.rectTransform, 56f, 6f, 384f, 52f);

            // Version completion progress inside the official top-right white pill of wm_frame.png
            var progTxt = CreateText("WM_VersionProgress", wmRt, "当前版本游戏进度：<b><color=#C43E00>35%</color></b>", 27, new Color(0.14f, 0.24f, 0.42f, 1f), TextAlignmentOptions.Center, cnFont);
            progTxt.enableWordWrapping = false;
            progTxt.enableAutoSizing = true;
            progTxt.fontSizeMin = 20f;
            progTxt.fontSizeMax = 28f;
            progTxt.fontStyle = FontStyles.Normal;
            progTxt.characterSpacing = 1.2f;
            PlaceTopLeft(progTxt.rectTransform, 1497f, 9f, 344f, 40f);

            // Layer 4: All 22 Official Island Click Areas (transparent hit rects at exact 1:1 Flash positions!)
            var wmBindings = new List<WorldMapOverlayController.MapButtonBinding>();
            var areasObj = (JObject)layout["worldmap_areas"];
            foreach (var prop in areasObj.Properties())
            {
                var r = (JObject)prop.Value;
                var hitGo = new GameObject($"WM_Island_{prop.Name}", typeof(RectTransform), typeof(Image), typeof(Button));
                hitGo.transform.SetParent(wmRt, false);
                PlaceTopLeft(hitGo.GetComponent<RectTransform>(), r.Value<float>("x"), r.Value<float>("y"), r.Value<float>("w"), r.Value<float>("h"));
                var hitImg = hitGo.GetComponent<Image>();
                hitImg.color = new Color(1f, 1f, 1f, 0.001f); // clickable over the real island art!
                var btn = hitGo.GetComponent<Button>();
                wmBindings.Add(new WorldMapOverlayController.MapButtonBinding { MapId = prop.Name, Button = btn });
            }

            // Layer 5: All 7 Official Bottom Landmark Circular Buttons (exact 1:1 Flash sprites & coords!)
            var coreMapIds = new Dictionary<string, string>
            {
                { "zhaohuanshengdi",   "summon_sanctuary" },
                { "hospital",          "pet_hospital" },
                { "business",          "commercial_street" },
                { "square",            "aoqi_square" },
                { "zhanshenshengdian", "ares_hall" },
                { "xingguangdadao",    "starlight_avenue" },
                { "xingshen",          "stargod_hall" },
            };
            var commonObj = (JObject)layout["worldmap_common"];
            foreach (var kv in coreMapIds)
            {
                var btn = CreateFlashButton($"WM_Core_{kv.Key}", wmRt, commonObj[kv.Key]);
                wmBindings.Add(new WorldMapOverlayController.MapButtonBinding { MapId = kv.Value, Button = btn });
            }

            // Layer 6: Official Close & Show/Hide Scene Name buttons
            var wmObj = (JObject)layout["worldmap"];
            var wmCloseBtn = CreateFlashButton("WM_BtnClose", wmRt, wmObj["btn_close"]);
            var wmToggleBtn = CreateFlashButton("WM_BtnShowNames", wmRt, wmObj["btn_show_names"]);

            // 5. Official Flash Golden-Cream Modal Dialog (from library_res/common_res_dialog.swf!)
            var modalDim = CreateImage("OfficialInfoModal", canvasRt, null, Image.Type.Simple);
            StretchFull(modalDim.rectTransform);
            modalDim.color = new Color(0f, 0f, 0f, 0.55f);

            var modalBox = CreateImage("ModalPanel", modalDim.rectTransform, LoadSprite("dialog_panel_official.png"), Image.Type.Sliced);
            modalBox.pixelsPerUnitMultiplier = 1.35f;
            modalBox.rectTransform.sizeDelta = new Vector2(680f, 420f);

            var modalTitle = CreateText("ModalTitle", modalBox.rectTransform, "提示", 28, new Color(0.38f, 0.20f, 0.04f, 1f), TextAlignmentOptions.Center, cnFont);
            modalTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            modalTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            modalTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            modalTitle.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            modalTitle.rectTransform.sizeDelta = new Vector2(-120f, 52f);

            var modalBody = CreateText("ModalBody", modalBox.rectTransform, "", 24, new Color(0.16f, 0.24f, 0.36f, 1f), TextAlignmentOptions.Center, cnFont);
            modalBody.lineSpacing = 8f;
            modalBody.rectTransform.anchorMin = new Vector2(0f, 0f);
            modalBody.rectTransform.anchorMax = new Vector2(1f, 1f);
            modalBody.rectTransform.offsetMin = new Vector2(54f, 134f);
            modalBody.rectTransform.offsetMax = new Vector2(-54f, -92f);

            var modalOkImg = CreateImage("ModalOkButton", modalBox.rectTransform, LoadSprite("dialog_btn_ok.png"), Image.Type.Simple);
            modalOkImg.rectTransform.anchoredPosition = new Vector2(0f, -124f);
            modalOkImg.rectTransform.sizeDelta = new Vector2(170f, 80f);
            var modalCloseBtn = modalOkImg.gameObject.AddComponent<Button>();

            // 6. ESC System Menu (Official Flash Golden-Cream Dialog: Resume / Save / Switch Save)
            var sysDim = CreateImage("OfficialSystemMenu", canvasRt, null, Image.Type.Simple);
            StretchFull(sysDim.rectTransform);
            sysDim.color = new Color(0f, 0f, 0f, 0.55f);

            var sysBox = CreateImage("SystemMenuPanel", sysDim.rectTransform, LoadSprite("dialog_panel_official.png"), Image.Type.Sliced);
            sysBox.pixelsPerUnitMultiplier = 1.35f;
            sysBox.rectTransform.sizeDelta = new Vector2(540f, 440f);

            var sysTitle = CreateText("SystemMenuTitle", sysBox.rectTransform, "系统菜单（按 ESC 开关）", 26, new Color(0.38f, 0.20f, 0.04f, 1f), TextAlignmentOptions.Center, cnFont);
            sysTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            sysTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            sysTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            sysTitle.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            sysTitle.rectTransform.sizeDelta = new Vector2(-60f, 52f);

            var sysBtnSprite = LoadSprite("login_avatar_name.png");
            var sysResumeBtn = CreateMenuButton("BtnSysResume", sysBox.rectTransform, "继续游戏", sysBtnSprite, new Vector2(0f, 66f), cnFont);
            var sysSaveBtn = CreateMenuButton("BtnSysSave", sysBox.rectTransform, "保存当前进度", sysBtnSprite, new Vector2(0f, -22f), cnFont);
            var sysSwitchBtn = CreateMenuButton("BtnSysSwitchSave", sysBox.rectTransform, "切换存档（返回登录）", sysBtnSprite, new Vector2(0f, -110f), cnFont);

            // Wire controllers
            var hudCtrl = canvasGo.AddComponent<MainHudController>();
            var overlayCtrl = canvasGo.AddComponent<WorldMapOverlayController>();

            overlayCtrl.Configure(
                mapOverlayRoot,
                wmNames.gameObject,
                wmCloseBtn,
                wmToggleBtn,
                locTxt,
                wmBindings.ToArray(),
                mapCtrl,
                hudCtrl,
                playerCtrl);

            hudCtrl.Configure(
                mapCtrl,
                playerCtrl,
                overlayCtrl,
                mapOrbBtn,
                mapNameTxt,
                musicBtn,
                featureBindings.ToArray(),
                modalDim.gameObject,
                modalTitle,
                modalBody,
                modalCloseBtn,
                sysDim.gameObject,
                sysResumeBtn,
                sysSaveBtn,
                sysSwitchBtn);

            mapOverlayRoot.SetActive(false);
            modalDim.gameObject.SetActive(false);
            sysDim.gameObject.SetActive(false);

            Phase2WorldPanelBuilder.InstallIntoStage(hudCtrl, canvasRt, cnFont);

            EditorSceneManager.SaveScene(scene, WorldScenePath);
            Debug.Log("[WorldFlowSceneBuilder] Saved 1:1 Official " + WorldScenePath);
        }

        static Image CreateFlashImage(string name, RectTransform parent, JToken rectToken)
        {
            string file = rectToken.Value<string>("file");
            var img = CreateImage(name, parent, LoadSprite(file), Image.Type.Simple);
            PlaceTopLeft(img.rectTransform, rectToken.Value<float>("x"), rectToken.Value<float>("y"), rectToken.Value<float>("w"), rectToken.Value<float>("h"));
            img.raycastTarget = false;
            return img;
        }

        static Button CreateFlashButton(string name, RectTransform parent, JToken rectToken)
        {
            string file = rectToken.Value<string>("file");
            var img = CreateImage(name, parent, LoadSprite(file), Image.Type.Simple);
            PlaceTopLeft(img.rectTransform, rectToken.Value<float>("x"), rectToken.Value<float>("y"), rectToken.Value<float>("w"), rectToken.Value<float>("h"));
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            return btn;
        }

        static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static void RegisterBuildScenes()
        {
            var desired = new[] { TitleScenePath, WorldScenePath, BattleSandboxPath };
            var existing = EditorBuildSettings.scenes
                .Where(s => !desired.Contains(s.path) && File.Exists(s.path))
                .ToList();

            var merged = new List<EditorBuildSettingsScene>();
            if (File.Exists(TitleScenePath)) merged.Add(new EditorBuildSettingsScene(TitleScenePath, true));
            if (File.Exists(WorldScenePath)) merged.Add(new EditorBuildSettingsScene(WorldScenePath, true));
            if (File.Exists(BattleSandboxPath)) merged.Add(new EditorBuildSettingsScene(BattleSandboxPath, true));
            merged.AddRange(existing);
            EditorBuildSettings.scenes = merged.ToArray();
        }

        static void CreateMainCamera(float orthoSize, Color bgColor)
        {
            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = orthoSize;
            cam.backgroundColor = bgColor;
            cam.clearFlags = CameraClearFlags.SolidColor;
        }

        static void CreateEventSystem()
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        static GameObject CreateCanvas(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(StageW, StageH);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return go;
        }

        static RectTransform CreateStageRoot(RectTransform canvasRt)
        {
            var stageGo = new GameObject("FlashStage_1920x1120", typeof(RectTransform));
            stageGo.transform.SetParent(canvasRt, false);
            var rt = stageGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(StageW, StageH);
            return rt;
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

        static Button CreateMenuButton(string name, RectTransform parent, string label, Sprite bg, Vector2 pos, TMP_FontAsset font)
        {
            var img = CreateImage(name, parent, bg, Image.Type.Simple);
            img.rectTransform.anchoredPosition = pos;
            img.rectTransform.sizeDelta = new Vector2(340f, 70f);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var txt = CreateText("Label", img.rectTransform, label, 23, Color.white, TextAlignmentOptions.Center, font);
            StretchFull(txt.rectTransform, 12f, 4f);
            return btn;
        }

        static Sprite LoadSprite(string fileName)
        {
            string path = $"{ArtUiRoot}/{fileName}";
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sp == null)
                Debug.LogWarning("[WorldFlowSceneBuilder] Missing Sprite at " + path);
            return sp;
        }

        static void StretchFull(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
