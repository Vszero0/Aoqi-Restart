using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Quest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Aoqi.Editor
{
    /// <summary>
    /// 1:1 Official TaskPanelV2 scene builder and Sprite importer synchronizer.
    /// Creates/updates Assets/_Project/Scenes/QuestPreview.unity without modifying existing scenes.
    /// </summary>
    public static class QuestPanelBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/QuestPreview.unity";
        const string QuestsConfigPath = "Assets/_Project/Configs/official-main-quests.json";
        const string LayoutConfigPath = "Assets/_Project/Configs/quest-ui-1to1-layout.json";

        static readonly string[] PanelFolders =
        {
            "Assets/_Project/ArtUI/Panels/TaskPanelV2",
            "Assets/_Project/ArtUI/Panels/QuestTalk",
            "Assets/_Project/ArtUI/Panels/QuestReward"
        };

        [MenuItem("Aoqi/World Flow/Update Quest Preview Scene (1:1 Official)")]
        public static void UpdateQuestPreviewScene()
        {
            EnsureOfficialSpriteImporters();

            var questsAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(QuestsConfigPath);
            var layoutAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(LayoutConfigPath);
            if (questsAsset == null || layoutAsset == null)
            {
                Debug.LogError("[QuestPanelBuilder] Missing official-main-quests.json or quest-ui-1to1-layout.json.");
                return;
            }

            var layout = QuestService.ParseLayout(layoutAsset.text);
            var bound = new List<QuestBoundSprite>();
            foreach (var asset in layout.Assets)
            {
                if (asset.External) continue;
                string assetPath = "Assets/_Project/" + asset.Path.Replace('\\', '/');
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null)
                    bound.Add(new QuestBoundSprite { Key = asset.Key, Sprite = sprite });
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0, 0, -10);
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 2.7f;
            cam.backgroundColor = new Color(0.05f, 0.09f, 0.17f, 1f);

            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var rootGo = new GameObject("QuestPreviewRoot", typeof(QuestPreviewHost), typeof(QuestPanelController));
            var controller = rootGo.GetComponent<QuestPanelController>();
            controller.ConfigureAssets(questsAsset, layoutAsset, bound.ToArray());
            EditorUtility.SetDirty(controller);

            var host = rootGo.GetComponent<QuestPreviewHost>();
            var so = new SerializedObject(host);
            so.FindProperty("panelController").objectReferenceValue = controller;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(host);

            if (!AssetDatabase.IsValidFolder("Assets/_Project/Scenes"))
                AssetDatabase.CreateFolder("Assets/_Project", "Scenes");

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[QuestPanelBuilder] Updated {ScenePath} with {bound.Count} pre-bound official Flash 2x sprites.");
        }

        internal static void EnsureOfficialSpriteImporters()
        {
            int updated = 0;
            foreach (string folder in PanelFolders)
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (AssetImporter.GetAtPath(path) is not TextureImporter ti) continue;

                    Vector4 targetBorder = GetTargetBorder(Path.GetFileNameWithoutExtension(path));
                    bool dirty = ti.textureType != TextureImporterType.Sprite
                        || ti.spriteImportMode != SpriteImportMode.Single
                        || ti.textureCompression != TextureImporterCompression.Uncompressed
                        || ti.maxTextureSize < 2048
                        || ti.mipmapEnabled
                        || (targetBorder != Vector4.zero && ti.spriteBorder != targetBorder);

                    if (!dirty) continue;
                    ti.textureType = TextureImporterType.Sprite;
                    ti.spriteImportMode = SpriteImportMode.Single;
                    ti.textureCompression = TextureImporterCompression.Uncompressed;
                    ti.maxTextureSize = Math.Max(2048, ti.maxTextureSize);
                    ti.mipmapEnabled = false;
                    ti.alphaIsTransparency = true;
                    if (targetBorder != Vector4.zero) ti.spriteBorder = targetBorder;
                    ti.SaveAndReimport();
                    updated++;
                }
            }
            if (updated > 0)
                Debug.Log($"[QuestPanelBuilder] Synchronized {updated} official UI Sprite importers.");
        }

        static Vector4 GetTargetBorder(string name) => name switch
        {
            "tooltip" => new Vector4(18, 18, 18, 18),
            "menu" => new Vector4(0, 42, 0, 42),
            "menu_thumb" => new Vector4(6, 14, 6, 14),
            "map_phase_badge" => new Vector4(36, 16, 36, 16),
            _ => Vector4.zero
        };
    }
}
