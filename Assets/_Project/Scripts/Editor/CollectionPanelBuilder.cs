using System;
using System.Collections.Generic;
using Aoqi.Runtime.Collection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Aoqi.Editor
{
    /// <summary>
    /// Non-destructive builder for Assets/_Project/Scenes/CollectionPreview.unity.
    /// Synchronizes official PetCollectionV1 sprite importers and pre-binds all 2x Flash sprites.
    /// </summary>
    public static class CollectionPanelBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/CollectionPreview.unity";
        const string SpriteFolder = "Assets/_Project/ArtUI/Panels/PetCollectionV1";
        const string CollectionConfigPath = "Assets/_Project/Configs/pet-collection-catalog.json";
        const string WildConfigPath = "Assets/_Project/Configs/wild-encounters.json";
        const string ChallengeConfigPath = "Assets/_Project/Configs/pet-challenges.json";
        const string LayoutConfigPath = "Assets/_Project/Configs/pet-collection-v1-layout.json";
        const string BossChallengeLayoutConfigPath = "Assets/_Project/Configs/boss-challenge-panels-layout.json";

        [MenuItem("Aoqi/World Flow/Update Collection Preview Scene (1:1 Official)")]
        public static void UpdateCollectionPreviewScene()
        {
            EnsureOfficialSpriteImporters();

            var colAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(CollectionConfigPath);
            var wildAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(WildConfigPath);
            var chalAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(ChallengeConfigPath);
            var layoutAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(LayoutConfigPath);
            var bossLayoutAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(BossChallengeLayoutConfigPath);
            if (colAsset == null || wildAsset == null || chalAsset == null || layoutAsset == null || bossLayoutAsset == null)
            {
                Debug.LogError("[CollectionPanelBuilder] Missing one or more collection JSON configs.");
                return;
            }

            var layout = JsonConvert.DeserializeObject<CollectionLayoutFile>(layoutAsset.text);
            var bound = new List<CollectionBoundSprite>();
            if (layout?.Assets != null)
            {
                foreach (var a in layout.Assets)
                {
                    string assetPath = "Assets/_Project/" + a.Path.Replace('\\', '/');
                    var sp = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                    if (sp == null) throw new InvalidOperationException($"Missing collection sprite {assetPath}");
                    bound.Add(new CollectionBoundSprite { Key = a.Key, Sprite = sp });
                }
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0, 0, -10);
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 2.7f;
            cam.backgroundColor = new Color(0.05f, 0.08f, 0.14f, 1f);

            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var rootGo = new GameObject("CollectionPreviewRoot", typeof(CollectionPreviewHost));
            var host = rootGo.GetComponent<CollectionPreviewHost>();
            host.ConfigureAssets(colAsset, wildAsset, chalAsset, layoutAsset, bound.ToArray(), bossLayoutAsset);
            EditorUtility.SetDirty(host);

            if (!AssetDatabase.IsValidFolder("Assets/_Project/Scenes"))
                AssetDatabase.CreateFolder("Assets/_Project", "Scenes");

            EditorSceneManager.SaveScene(scene, ScenePath);
            EnsureBattleScenes();
            AssetDatabase.SaveAssets();
            Debug.Log($"[CollectionPanelBuilder] Updated {ScenePath} with {bound.Count} pre-bound official Flash 2x sprites.");
        }

        [InitializeOnLoadMethod]
        static void RegisterPreviewPlayMode()
        {
            EditorApplication.playModeStateChanged -= BeforePlay;
            EditorApplication.playModeStateChanged += BeforePlay;
        }

        static void BeforePlay(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == ScenePath)
                EnsureBattleScenes();
        }

        static void EnsureBattleScenes()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool changed = false;
            foreach (string path in new[] { ScenePath, "Assets/_Project/Scenes/BattleSandbox.unity" })
            {
                var existing = scenes.Find(sceneEntry => sceneEntry.path == path);
                if (existing != null && existing.enabled) continue;
                if (existing == null) scenes.Add(new EditorBuildSettingsScene(path, true));
                else existing.enabled = true;
                changed = true;
            }
            if (changed) EditorBuildSettings.scenes = scenes.ToArray();
        }

        internal static void EnsureOfficialSpriteImporters()
        {
            if (!AssetDatabase.IsValidFolder(SpriteFolder)) return;
            int updated = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { SpriteFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter ti) continue;
                var border = CollectionAssetEntry.Border(System.IO.Path.GetFileNameWithoutExtension(path));
                bool dirty = ti.textureType != TextureImporterType.Sprite
                    || ti.spriteImportMode != SpriteImportMode.Single
                    || ti.textureCompression != TextureImporterCompression.Uncompressed
                    || ti.maxTextureSize < 2048
                    || ti.mipmapEnabled || !ti.alphaIsTransparency
                    || ti.spriteBorder != border;
                if (!dirty) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.maxTextureSize = Math.Max(2048, ti.maxTextureSize);
                ti.spriteBorder = border;
                ti.mipmapEnabled = false;
                ti.alphaIsTransparency = true;
                ti.SaveAndReimport();
                updated++;
            }
            if (updated > 0)
                Debug.Log($"[CollectionPanelBuilder] Synchronized {updated} official PetCollectionV1 Sprite importers.");
        }
    }
}
