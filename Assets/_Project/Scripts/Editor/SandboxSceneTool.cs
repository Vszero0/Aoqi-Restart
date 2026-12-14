using System.IO;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Aoqi.Editor
{
    internal static class SandboxSceneTool
    {
        const string ScenePath = "Assets/_Project/Scenes/BattleSandbox.unity";

        [MenuItem("Aoqi/Setup BattleSandbox Scene")]
        static void Setup()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("战斗沙盒", "覆盖已有 BattleSandbox 场景？", "覆盖", "取消")) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0, 0, -10);
            camera.GetComponent<Camera>().orthographic = true;
            new GameObject("BattleSandbox", typeof(BattleSandboxBootstrap));
            BattleSandboxBootstrap.EnsureEventSystem();
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Scenes")) AssetDatabase.CreateFolder("Assets/_Project", "Scenes");
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) return;
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }
                .Concat(EditorBuildSettings.scenes.Where(item => item.path != ScenePath)).ToArray();
            Debug.Log("已将战斗沙盒设为首场景：" + ScenePath);
        }

        [MenuItem("Aoqi/Validate External Base Pack")]
        static void Validate()
        {
            try
            {
                var path = Path.Combine(Application.streamingAssetsPath, "External", "base", "manifest.json");
                var pack = ManifestReader.Parse(File.ReadAllText(path));
                if (pack.Pack != "base") throw new InvalidDataException("资源包标识应为 base");
                Debug.Log($"基础资源清单校验通过：{pack.Files.Count} 个文件");
            }
            catch (System.Exception error) { Debug.LogError("基础资源清单校验失败：" + error.Message); }
        }
    }
}
