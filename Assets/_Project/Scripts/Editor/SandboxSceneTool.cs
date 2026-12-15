using System.IO;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Aoqi.Editor
{
    internal sealed class SandboxRosterBuild : BuildPlayerProcessor
    {
        public override void PrepareForBuild(BuildPlayerContext context)
        {
            string source = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "design", "mvp-roster.json"));
            context.AddAdditionalPathToStreamingAssets(source, "mvp-roster.json");
        }
    }

    internal static class SandboxSceneTool
    {
        const string ScenePath = "Assets/_Project/Scenes/BattleSandbox.unity";
        static string ExternalRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ExternalData"));

        [MenuItem("Aoqi/Open ExternalData Folder")]
        static void OpenFolder() => EditorUtility.RevealInFinder(ExternalRoot);

        [MenuItem("Aoqi/Setup Permanent BattleSandbox Scene")]
        static void Setup()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("战斗沙盒", "覆盖已有 BattleSandbox 场景？（手调内容将被重置）", "覆盖", "取消")) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0, 0, -10);
            camera.GetComponent<Camera>().orthographic = true;
            camera.GetComponent<Camera>().orthographicSize = 2.7f;
            new GameObject("BattleSandbox", typeof(BattleSandboxBootstrap));
            BattleSandboxBootstrap.EnsureEventSystem();
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Scenes")) AssetDatabase.CreateFolder("Assets/_Project", "Scenes");
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) return;

            // Keep TitleScene (0) -> WorldScene (1) -> BattleSandbox (2), and remove stale deleted scenes (e.g. SampleScene).
            var existing = EditorBuildSettings.scenes
                .Where(item => item.path != ScenePath && File.Exists(item.path))
                .ToList();
            existing.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = existing.ToArray();
            Debug.Log("已生成常驻战斗沙盒场景并加入 Build Settings（保留 TitleScene 为首场景）：" + ScenePath);
        }

        [MenuItem("Aoqi/Validate External Base Pack")]
        static void Validate()
        {
            try
            {
                var order = AtlasReader.ParseLoadOrder(File.ReadAllText(Path.Combine(ExternalRoot, "load_order.json")));
                if (!order.Packs.Contains("base")) throw new InvalidDataException("加载顺序缺少 base");
                string folder = Path.Combine(ExternalRoot, "packs", "base");
                var pack = AtlasReader.ParsePack(File.ReadAllText(Path.Combine(folder, "pack.json")));
                if (pack.Id != "base" || pack.Kind != "base") throw new InvalidDataException("资源包标识应为 base");
                var paths = Directory.GetFiles(folder, "*_atlas.json", SearchOption.AllDirectories)
                    .Where(p => !p.EndsWith("qiqi_anim_atlas.json", System.StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                if (paths.Length == 0) throw new InvalidDataException("未发现合图");
                foreach (string path in paths)
                {
                    try
                    {
                        var atlas = AtlasReader.ParseAtlas(File.ReadAllText(path));
                        if (!File.Exists(Path.Combine(Path.GetDirectoryName(path), atlas.Image)))
                            throw new FileNotFoundException("缺少图片 " + atlas.Image);
                    }
                    catch (System.Exception error) { throw new InvalidDataException(path + ": " + error.Message, error); }
                }
                Debug.Log($"基础资源清单校验通过：{paths.Length} 个合图");
            }
            catch (System.Exception error) { Debug.LogError("基础资源清单校验失败：" + error.Message); }
        }
    }
}
