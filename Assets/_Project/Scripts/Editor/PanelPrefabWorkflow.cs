using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Quest;
using Aoqi.Runtime.UI;
using Newtonsoft.Json;
using UnityEngine.UI;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Aoqi.Editor
{
    // Share the existing layout paths and private builders without invoking scene installers.
    public static partial class Phase2WorldPanelBuilder
    {
        internal static Button BuildAresBanner(RectTransform stage, Transform overlay, TMP_FontAsset font)
        {
            DestroyChildIfExists(stage, "AresHallInteractLayer");
            var layer = CreateLayerGroup("AresHallInteractLayer", stage);
            layer.gameObject.SetActive(false);
            layer.SetSiblingIndex(overlay.GetSiblingIndex());
            var face = CreamPanel(layer, "OpenChallenge", 700, 18, 520, 84);
            ReformLabel(face.rectTransform, "Label", "战神圣殿 · 点击开启「五王与经典 Boss 挑战」", 22, font);
            return ReformButton(face);
        }

        internal static Component BuildPrefabPanel(string name, RectTransform stage)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontSdfPath);
            if (!font) throw new FileNotFoundException(FontSdfPath);
            static JObject Read(string path) => JObject.Parse(File.ReadAllText(path));
            return name switch
            {
                "OfficialPetBagPanel" => BuildPetBagPanel(stage, Read(BagLayoutPath), null, font),
                "OfficialPetWarehousePanel" => BuildPetWarehousePanel(stage, Read(WarehouseV1LayoutPath), null, font),
                "OfficialTacticsPanel" => BuildTacticsPanel(stage, Read(TacticsLayoutPath), null, font),
                "OfficialTalentReformPanel" => BuildTalentReform(stage, Read(ReformLayout), null, font),
                "OfficialStarHuntPanel" => BuildStarHunt(stage, Read(HuntLayout), null, font),
                "OfficialRewardModal" => BuildRewardModal(stage, null, font),
                _ => throw new ArgumentException(name)
            };
        }
    }

    public static class PanelPrefabWorkflow
    {
        const string UiPrefabsDir = "Assets/_Project/Prefabs/UI";
        const string WorldPath = "Assets/_Project/Scenes/WorldScene.unity";
        const string HostName = "WorldLoopHost";
        const string HostPath = UiPrefabsDir + "/" + HostName + ".prefab";
        static readonly string[] CoreScenes =
        {
            "Assets/_Project/Scenes/TitleScene.unity", WorldPath, "Assets/_Project/Scenes/BattleSandbox.unity"
        };
        const string RebuildMenu = "Aoqi/Prefabs/Rebuild Single Prefab (Bootstrap Overwrite)/";

        sealed class Panel
        {
            public readonly string Name, HudField, CacheField;
            public readonly Type Controller;
            public string Path => $"{UiPrefabsDir}/{Name}.prefab";

            public Panel(string name, string hudField, Type controller, string cacheField)
            {
                Name = name;
                HudField = hudField;
                Controller = controller;
                CacheField = cacheField;
            }

            public bool Connected(Transform root) => root &&
                PrefabUtility.IsAnyPrefabInstanceRoot(root.gameObject) &&
                PrefabUtility.GetPrefabInstanceStatus(root.gameObject) == PrefabInstanceStatus.Connected &&
                PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root.gameObject) == Path;
        }

        static readonly Panel Bag = new("OfficialPetBagPanel", "petBagPanel", typeof(PetBagPanelController), "cache");
        static readonly Panel Warehouse = new("OfficialPetWarehousePanel", "petWarehousePanel", typeof(PetWarehousePanelController), "assetCache");
        static readonly Panel Tactics = new("OfficialTacticsPanel", "tacticsPanel", typeof(TacticsPanelController), "assetCache");
        static readonly Panel Talent = new("OfficialTalentReformPanel", "talentReformPanel", typeof(TalentReformPanelController), "cache");
        static readonly Panel Hunt = new("OfficialStarHuntPanel", "starHuntPanel", typeof(StarHuntPanelController), "cache");
        static readonly Panel Reward = new("OfficialRewardModal", "rewardModal", typeof(RewardModalController), "assetCache");
        static readonly Panel[] Panels = { Bag, Warehouse, Tactics, Talent, Hunt, Reward };

        static void WithWorld(Action<MainHudController, Transform, PetAssetCache> action)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                EditorUtility.DisplayDialog("无法操作", "请先退出播放模式和 Prefab 编辑模式。", "好的");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try
            {
                var scene = EditorSceneManager.OpenScene(WorldPath, OpenSceneMode.Single);
                var hud = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<MainHudController>(true)).SingleOrDefault();
                var stage = hud ? hud.transform.Find("FlashStage_1920x1120") : null;
                var cache = hud ? hud.GetComponent<PetAssetCache>() : null;
                if (!hud || !stage || !cache)
                    throw new InvalidOperationException("请检查 WorldScene 的 MainHudController、FlashStage_1920x1120 和 PetAssetCache。");
                action(hud, stage, cache);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorUtility.DisplayDialog("操作未完成", ex.Message + "\n请检查控制台及已生成的资源。", "关闭");
            }
        }

        static void EnsureFolders()
        {
            string parent = "Assets/_Project";
            foreach (string name in new[] { "Prefabs", "UI" })
            {
                if (!AssetDatabase.IsValidFolder(parent + "/" + name) &&
                    string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, name)))
                    throw new IOException("无法创建目录 " + parent + "/" + name);
                parent += "/" + name;
            }
        }

        static void SaveWorld(Scene scene)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("WorldScene 保存失败。");
        }

        // Returns whether the reference already matched before any repair.
        static bool Matches(Component target, string field, Object value, bool repair)
        {
            using var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(field);
            if (property == null) throw new MissingFieldException(target.GetType().Name, field);
            if (property.objectReferenceValue == value) return true;
            if (!repair) return false;
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (PrefabUtility.IsPartOfPrefabInstance(target))
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            serialized.Update();
            if (property.objectReferenceValue != value)
                throw new InvalidOperationException($"{target.name}.{field} 绑定失败。");
            return false;
        }

        static bool Bind(Panel panel, Transform root, MainHudController hud, PetAssetCache cache)
        {
            if (!panel.Connected(root)) throw new InvalidOperationException(panel.Name + " 未连接到目标 Prefab。");
            var controller = root.GetComponent(panel.Controller);
            if (!controller) throw new MissingComponentException(panel.Controller.Name);
            bool hudOk = Matches(hud, panel.HudField, controller, true);
            bool cacheOk = Matches(controller, panel.CacheField, cache, true);
            return !hudOk || !cacheOk;
        }

        [MenuItem("Aoqi/Prefabs/1. Convert WorldScene Panels to Prefabs (Safe Slimming)", priority = 10)]
        public static void ConvertWorldScenePanelsToPrefabsInteractive() => WithWorld((hud, stage, cache) =>
            EditorUtility.DisplayDialog("WorldScene 面板转换", ConvertPanels(hud, stage, cache), "好的"));

        static string ConvertPanels(MainHudController hud, Transform stage, PetAssetCache cache)
        {
            EnsureFolders();
            long before = new FileInfo(WorldPath).Length;
            int converted = 0, connected = 0;
            bool repaired = false;
            var issues = new List<string>();
            foreach (var panel in Panels)
            {
                var root = stage.Find(panel.Name);
                if (panel.Connected(root))
                {
                    Debug.Log($"已连接，跳过 {panel.Path}");
                    repaired |= Bind(panel, root, hud, cache);
                    connected++;
                    continue;
                }
                if (!root || !root.GetComponent(panel.Controller))
                    issues.Add(panel.Name + " 缺少面板或控制器");
                else if (PrefabUtility.IsPartOfPrefabInstance(root) || File.Exists(panel.Path) ||
                         AssetDatabase.LoadMainAssetAtPath(panel.Path))
                    issues.Add(panel.Name + " 存在其他连接或同名资源，已跳过以避免覆盖");
                else
                {
                    int index = root.GetSiblingIndex();
                    // Serialize a null cache into the asset, then restore the scene-only override.
                    var controller = root.GetComponent(panel.Controller);
                    using var original = new SerializedObject(controller);
                    var priorCache = original.FindProperty(panel.CacheField).objectReferenceValue;
                    bool saved = false;
                    try
                    {
                        Matches(controller, panel.CacheField, null, true);
                        PrefabUtility.SaveAsPrefabAssetAndConnect(root.gameObject, panel.Path,
                            InteractionMode.AutomatedAction, out saved);
                    }
                    finally
                    {
                        if (root.GetSiblingIndex() != index) root.SetSiblingIndex(index);
                        Matches(root.GetComponent(panel.Controller), panel.CacheField, saved ? cache : priorCache, true);
                    }
                    if (!saved) throw new IOException("创建失败 " + panel.Path);
                    Bind(panel, root, hud, cache);
                    converted++;
                }
            }
            if (converted > 0 || repaired)
            {
                SaveWorld(stage.gameObject.scene);
                AssetDatabase.SaveAssets();
            }
            long after = new FileInfo(WorldPath).Length;
            return $"已转换 {converted} 个，已连接 {connected} 个，异常跳过 {issues.Count} 个。\n" +
                $"WorldScene 从 {before / 1024d:F1} KB 变为 {after / 1024d:F1} KB，减少 {(before - after) / 1024d:F1} KB。\n" +
                string.Join("\n", issues);
        }

        [MenuItem("Aoqi/Prefabs/0. One-Click Setup: Slim Prefabs + 1.0 Closed Loop", priority = 5)]
        public static void OneClickSetupAllInteractive() => WithWorld((hud, stage, cache) =>
        {
            string summary = ConvertPanels(hud, stage, cache);
            Install(hud, stage);
            var errors = Validate(hud, stage, cache);
            Report(errors);
            EditorUtility.DisplayDialog("1.0 世界整合", summary + "\n" +
                (errors.Count == 0 ? "7/7 Prefab 与场景绑定校验通过。可从 TitleScene 开始游戏。"
                    : string.Join("\n", errors)), "好的");
        });

        [MenuItem("Aoqi/Prefabs/2. Install 1.0 Closed-Loop World Integration (Quest + Collection)", priority = 15)]
        public static void InstallWorldLoopIntegrationInteractive() => WithWorld((hud, stage, cache) =>
        {
            Install(hud, stage);
            Debug.Log("WorldLoopHost、战神圣殿入口和构建场景已安装。");
        });

        static T Required<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new FileNotFoundException("缺少资源 " + path);
            return asset;
        }

        static bool ConnectedHost(Transform root) => root && PrefabUtility.IsAnyPrefabInstanceRoot(root.gameObject)
            && PrefabUtility.GetPrefabInstanceStatus(root.gameObject) == PrefabInstanceStatus.Connected
            && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root.gameObject) == HostPath;

        static void Install(MainHudController hud, Transform stage)
        {
            var overlay = stage.Find("OfficialWorldMapOverlay");
            if (!overlay) throw new InvalidOperationException("缺少 OfficialWorldMapOverlay");
            var root = stage.Find(HostName);
            if (root && !ConnectedHost(root))
                throw new InvalidOperationException("WorldLoopHost 已存在且未连接到目标 Prefab，请检查后重试。");
            foreach (string path in CoreScenes) Required<SceneAsset>(path);
            EnsureFolders();
            QuestPanelBuilder.EnsureOfficialSpriteImporters();
            CollectionPanelBuilder.EnsureOfficialSpriteImporters();
            var font = Required<TMP_FontAsset>("Assets/_Project/ArtUI/Fonts/SourceHanSansCN_SDF.asset");
            var prefab = BuildHost(font);
            if (!root) root = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, stage)).transform;
            var banner = Phase2WorldPanelBuilder.BuildAresBanner((RectTransform)stage, overlay, font);
            Matches(hud, "worldLoopHost", root.GetComponent<WorldLoopHost>(), true);
            Matches(hud, "aresHallInteractRoot", banner.transform.parent.gameObject, true);
            Matches(hud, "aresHallOpenChallengeBtn", banner, true);

            var extras = EditorBuildSettings.scenes.Where(s => !CoreScenes.Contains(s.path));
            EditorBuildSettings.scenes = CoreScenes.Select(path => new EditorBuildSettingsScene(path, true))
                .Concat(extras).ToArray();
            SaveWorld(stage.gameObject.scene);
            AssetDatabase.SaveAssets();
        }

        static GameObject BuildHost(TMP_FontAsset font)
        {
            static TextAsset Config(string file) => Required<TextAsset>("Assets/_Project/Configs/" + file + ".json");
            static Sprite Art(string path) => Required<Sprite>("Assets/_Project/" + path.Replace('\\', '/'));
            var quests = Config("quest-ui-1to1-layout");
            var collection = Config("pet-collection-v1-layout");
            var questSprites = QuestService.ParseLayout(quests.text).Assets.Where(a => !a.External)
                .Select(a => new QuestBoundSprite { Key = a.Key, Sprite = Art(a.Path) }).ToArray();
            var collectionSprites = JsonConvert.DeserializeObject<CollectionLayoutFile>(collection.text).Assets
                .Select(a => new CollectionBoundSprite { Key = a.Key, Sprite = Art(a.Path) }).ToArray();

            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(HostName, typeof(RectTransform));
                SceneManager.MoveGameObjectToScene(root, preview);
                root.AddComponent<WorldLoopHost>().ConfigureAssets(Config("official-main-quests"), quests, questSprites,
                    Config("pet-collection-catalog"), Config("wild-encounters"), Config("pet-challenges"),
                    collection, Config("boss-challenge-panels-layout"), collectionSprites,
                    Art("ArtUI/dialog_panel_official.png"), font);
                var asset = PrefabUtility.SaveAsPrefabAsset(root, HostPath, out bool saved);
                if (!saved || !asset) throw new IOException("保存失败 " + HostPath);
                return asset;
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        [MenuItem("Aoqi/Prefabs/Validate All UI Prefabs & WorldScene Bindings", priority = 20)]
        public static void ValidateAll() => WithWorld((hud, stage, cache) => Report(Validate(hud, stage, cache)));

        static List<string> Validate(MainHudController hud, Transform stage, PetAssetCache cache)
        {
            var errors = new List<string>();
            foreach (var panel in Panels)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(panel.Path);
                if (!prefab || !prefab.GetComponent(panel.Controller))
                    errors.Add(panel.Path + " 缺少资源或根控制器");
                else if (!Matches(prefab.GetComponent(panel.Controller), panel.CacheField, null, false))
                    errors.Add(panel.Path + " 的缓存应由场景实例绑定");
                var root = stage.Find(panel.Name);
                if (!panel.Connected(root)) errors.Add(panel.Name + " 未连接到预期资源");
                var controller = root ? root.GetComponent(panel.Controller) : null;
                if (!controller || !Matches(hud, panel.HudField, controller, false))
                    errors.Add("MainHudController." + panel.HudField + " 引用错误");
                if (!controller || !Matches(controller, panel.CacheField, cache, false))
                    errors.Add(panel.Name + "." + panel.CacheField + " 未绑定 HUD 的 PetAssetCache");
            }
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(HostPath);
            var host = asset ? asset.GetComponent<WorldLoopHost>() : null;
            if (!host) errors.Add(HostPath + " 缺少资源或根控制器");
            else
            {
                using var serialized = new SerializedObject(host);
                var field = serialized.GetIterator();
                while (field.NextVisible(true))
                {
                    if (field.propertyType == SerializedPropertyType.ObjectReference && !field.objectReferenceValue)
                        errors.Add("WorldLoopHost 缺少引用 " + field.propertyPath);
                    if (field.isArray && field.propertyType != SerializedPropertyType.String && field.arraySize == 0)
                        errors.Add("WorldLoopHost 空数组 " + field.propertyPath);
                }
            }
            var instance = stage.Find(HostName);
            if (!ConnectedHost(instance) || !instance.GetComponent<WorldLoopHost>()
                || !Matches(hud, "worldLoopHost", instance.GetComponent<WorldLoopHost>(), false))
                errors.Add("MainHudController.worldLoopHost 连接错误");
            var layer = stage.Find("AresHallInteractLayer");
            var overlay = stage.Find("OfficialWorldMapOverlay");
            var banner = layer ? layer.GetComponentInChildren<Button>(true) : null;
            if (!banner || !overlay || layer.GetSiblingIndex() >= overlay.GetSiblingIndex()
                || !Matches(hud, "aresHallInteractRoot", layer.gameObject, false)
                || !Matches(hud, "aresHallOpenChallengeBtn", banner, false))
                errors.Add("AresHallInteractLayer 层级或绑定错误");
            var scenes = EditorBuildSettings.scenes;
            for (int i = 0; i < CoreScenes.Length; i++)
                if (i >= scenes.Length || !scenes[i].enabled || scenes[i].path != CoreScenes[i]
                    || !AssetDatabase.LoadAssetAtPath<SceneAsset>(CoreScenes[i]))
                    errors.Add($"Build Settings 第 {i} 项应启用 {CoreScenes[i]}");
            return errors;
        }

        static void Report(List<string> errors)
        {
            if (errors.Count == 0) Debug.Log("<color=green>7/7 Prefab、HUD、缓存、战神圣殿与构建场景校验通过。</color>");
            else Debug.LogError(string.Join("\n", errors));
        }

        [MenuItem("Aoqi/Prefabs/3. Repair Rebuilt World (Keep Existing Panels)", priority = 20)]
        public static void RepairRebuiltWorldInteractive() => WithWorld((hud, stage, cache) =>
        {
            int kept = 0, added = 0;
            foreach (var panel in Panels)
            {
                var root = stage.Find(panel.Name);
                if (!root)
                {
                    var prefab = Required<GameObject>(panel.Path);
                    if (!prefab.GetComponent(panel.Controller))
                        throw new MissingComponentException(panel.Path + " 缺少控制器");
                    root = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, stage)).transform;
                    added++;
                }
                else kept++;
                var controller = root.GetComponent(panel.Controller);
                if (!controller) throw new MissingComponentException(panel.Name + " 缺少控制器，请检查场景对象。");
                Matches(hud, panel.HudField, controller, true);
                Matches(controller, panel.CacheField, cache, true);
            }
            var font = Required<TMP_FontAsset>("Assets/_Project/ArtUI/Fonts/SourceHanSansCN_SDF.asset");
            Phase2WorldPanelBuilder.RepairStage2BInteractions((RectTransform)stage, font, hud);
            Install(hud, stage);
            EditorUtility.DisplayDialog("世界修复完成", $"保留已有面板 {kept} 个，补入缺失面板 {added} 个。世界入口和面板引用已恢复。", "好的");
        });

        [MenuItem(RebuildMenu + "Pet Bag V1", priority = 100)]
        static void RebuildBag() => Rebuild(Bag);
        [MenuItem(RebuildMenu + "Warehouse V1", priority = 101)]
        static void RebuildWarehouse() => Rebuild(Warehouse);
        [MenuItem(RebuildMenu + "Tactics Classic", priority = 102)]
        static void RebuildTactics() => Rebuild(Tactics);
        [MenuItem(RebuildMenu + "Talent Reform", priority = 103)]
        static void RebuildTalent() => Rebuild(Talent);
        [MenuItem(RebuildMenu + "Star Hunt", priority = 104)]
        static void RebuildHunt() => Rebuild(Hunt);
        [MenuItem(RebuildMenu + "Reward Modal", priority = 105)]
        static void RebuildReward() => Rebuild(Reward);

        static void Rebuild(Panel panel)
        {
            // Enter selects the first button. Only the alternate button may overwrite.
            if (EditorUtility.DisplayDialogComplex("确认重建面板",
                $"此操作会用官方 JSON 骨架重新生成 {panel.Name}.prefab，将覆盖你对该 Prefab 的手工修改。是否继续？" +
                "\n如果场景中仍是内嵌面板，也会替换该面板及其手工修改。", "取消", "关闭", "确认覆盖") != 2) return;

            WithWorld((hud, stage, cache) =>
            {
                var root = stage.Find(panel.Name);
                if (root && PrefabUtility.IsPartOfPrefabInstance(root) && !panel.Connected(root))
                    throw new InvalidOperationException(panel.Name + " 已关联其他或损坏的资源，已停止重建。");
                bool connected = panel.Connected(root);
                EnsureFolders();
                var asset = BuildAsset(panel);
                root = stage.Find(panel.Name);
                bool changed = false;
                if (!connected)
                {
                    var replacement = (GameObject)PrefabUtility.InstantiatePrefab(asset, stage);
                    if (root)
                    {
                        replacement.transform.SetSiblingIndex(root.GetSiblingIndex());
                        Object.DestroyImmediate(root.gameObject);
                    }
                    root = replacement.transform;
                    changed = true;
                }
                if (Bind(panel, root, hud, cache) || changed) SaveWorld(stage.gameObject.scene);
                Debug.Log("重建完成 " + panel.Path, asset);
            });
        }

        static GameObject BuildAsset(Panel panel)
        {
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var host = new GameObject("PrefabBuildStage", typeof(RectTransform));
                SceneManager.MoveGameObjectToScene(host, preview);
                host.hideFlags = HideFlags.HideInHierarchy;
                var stage = (RectTransform)host.transform;
                stage.sizeDelta = new Vector2(1920, 1120);
                var controller = Phase2WorldPanelBuilder.BuildPrefabPanel(panel.Name, stage);
                if (controller.name != panel.Name || controller.GetType() != panel.Controller)
                    throw new InvalidOperationException("生成的面板不匹配 " + panel.Name);
                var asset = PrefabUtility.SaveAsPrefabAsset(controller.gameObject, panel.Path, out bool saved);
                if (!saved || !asset) throw new IOException("保存失败 " + panel.Path);
                return asset;
            }
            finally
            {
                // Closing the preview scene destroys the temporary stage and all children.
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }
    }
}
