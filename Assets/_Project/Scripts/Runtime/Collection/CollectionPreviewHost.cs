using System;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.UI;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Collection
{
    /// <summary>
    /// Standalone preview host for CollectionPreview.unity:
    /// Boots a 1920x1120 1:1 Flash stage (aspect-fitted inside 16:9), opens the classic V1 Pet Dictionary,
    /// and wires unified Go-To routing into Wild Capture and Boss Challenge panels.
    /// </summary>
    public sealed class CollectionPreviewHost : MonoBehaviour
    {
        [SerializeField] TextAsset collectionCatalogJson;
        [SerializeField] TextAsset wildEncountersJson;
        [SerializeField] TextAsset petChallengesJson;
        [SerializeField] TextAsset layoutJson;
        [SerializeField] TextAsset bossChallengeLayoutJson;
        [SerializeField] CollectionBoundSprite[] boundSprites;

        PetCollectionPanelController dictPanel;
        WildCapturePanelController wildPanel;
        PetChallengePanelController challengePanel;
        CollectionAssetStore assetStore;
        PetAssetCache petCache;
        PlayerSaveProfile activeSave;

        public void ConfigureAssets(
            TextAsset colAsset,
            TextAsset wildAsset,
            TextAsset challengeAsset,
            TextAsset layoutAsset,
            CollectionBoundSprite[] sprites,
            TextAsset bossLayoutAsset = null)
        {
            collectionCatalogJson = colAsset;
            wildEncountersJson = wildAsset;
            petChallengesJson = challengeAsset;
            layoutJson = layoutAsset;
            bossChallengeLayoutJson = bossLayoutAsset;
            boundSprites = sprites;
        }

        void Start()
        {
            var flow = GameFlowManager.Instance;
            if (flow != null)
            {
                flow.EnsureDefaultDevSave();
                activeSave = flow.ActiveSave;
            }
            else
            {
                activeSave = PlayerSaveProfile.CreateNew(1, "预览奥奇", 0, ClassicStarterIds.XiaoBao);
            }

            CollectionService.EnsureStarterCaptureBalls(activeSave);
            var route = flow?.ConsumePendingReturnRoute();
            if (route == null) EnsurePreviewBattleTeam();

            var colCat = CollectionService.ParseCatalog(LoadText(collectionCatalogJson, "pet-collection-catalog.json"));
            var wildCat = CollectionService.ParseWildHabitats(LoadText(wildEncountersJson, "wild-encounters.json"));
            var chalCat = CollectionService.ParseChallenges(LoadText(petChallengesJson, "pet-challenges.json"));
            var layout = JsonConvert.DeserializeObject<CollectionLayoutFile>(LoadText(layoutJson, "pet-collection-v1-layout.json"));
            var bossLayout = CollectionService.ParseBossChallengeLayouts(
                LoadText(bossChallengeLayoutJson, "boss-challenge-panels-layout.json"));

            var canvasGo = new GameObject("CollectionPreviewCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            // 1920x1120 1:1 official Flash stage centered inside 16:9 canvas with AspectRatioFitter
            var stageGo = new GameObject("FlashStage_1920x1120", typeof(RectTransform), typeof(AspectRatioFitter));
            stageGo.transform.SetParent(canvasGo.transform, false);
            var stageRt = (RectTransform)stageGo.transform;
            stageRt.anchorMin = Vector2.zero;
            stageRt.anchorMax = Vector2.one;
            stageRt.offsetMin = stageRt.offsetMax = Vector2.zero;
            var fitter = stageGo.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = CollectionAssetStore.StageWidth / CollectionAssetStore.StageHeight;

            // Scale inner logical 1920x1120 container cleanly to match stageRt
            var innerStage = CollectionAssetStore.Node(stageRt, "StageRoot", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            innerStage.anchorMin = innerStage.anchorMax = innerStage.pivot = new Vector2(0.5f, 0.5f);
            innerStage.anchoredPosition = Vector2.zero;
            float fitScale = Mathf.Min(1920f / CollectionAssetStore.StageWidth, 1080f / CollectionAssetStore.StageHeight);
            innerStage.localScale = new Vector3(fitScale, fitScale, 1f);

            petCache = gameObject.AddComponent<PetAssetCache>();
            assetStore = new CollectionAssetStore(layout, petCache, boundSprites);
            // Retain only imported sprites and parsed data across the single-scene transition.
            BattleCaptureOverlayController.Configure(layout, boundSprites, colCat, wildCat);

            dictPanel = gameObject.AddComponent<PetCollectionPanelController>();
            wildPanel = gameObject.AddComponent<WildCapturePanelController>();
            challengePanel = gameObject.AddComponent<PetChallengePanelController>();

            dictPanel.Bind(innerStage, assetStore, colCat, activeSave);
            wildPanel.Bind(innerStage, assetStore, colCat, wildCat, activeSave, HandleSaveChanged);
            challengePanel.Bind(innerStage, assetStore, chalCat, bossLayout, activeSave, HandleSaveChanged);

            dictPanel.OnGoToWildHabitat += (habId, unitId) =>
            {
                dictPanel.Close();
                challengePanel.Close();
                wildPanel.OpenHabitat(habId, unitId);
            };
            dictPanel.OnGoToChallenge += topicId =>
            {
                dictPanel.Close();
                wildPanel.Close();
                challengePanel.OpenTopic(topicId);
            };
            var toolbar = BuildQuickToolbar(innerStage);
            void OpenDictionary()
            {
                dictPanel.Open();
                toolbar.SetAsLastSibling();
            }
            wildPanel.OnReturnToDictionary += OpenDictionary;
            challengePanel.OnReturnToDictionary += OpenDictionary;
            if (route?.ReturnToPanel == "wild") wildPanel.OpenHabitat(route.WildHabitatId);
            else if (route?.ReturnToPanel == "challenge") challengePanel.OpenTopic(route.ChallengeTopicId);
            else OpenDictionary();
        }

        RectTransform BuildQuickToolbar(RectTransform stage)
        {
            var bar = CollectionAssetStore.Node(stage, "PreviewToolbar", 20, 1070, 760, 42);
            AddQuickBtn(bar, "精灵图鉴(V1)", 0, 165, () => { wildPanel.Close(); challengePanel.Close(); dictPanel.Open(); bar.SetAsLastSibling(); });
            AddQuickBtn(bar, "一键全队满血", 175, 165, () =>
            {
                activeSave.HealAllBagPets();
                HandleSaveChanged();
            });
            AddQuickBtn(bar, "补充4种精灵球", 350, 175, () =>
            {
                activeSave.AddItem("ball_1", 10);
                activeSave.AddItem("ball_2", 5);
                activeSave.AddItem("ball_4", 3);
                activeSave.AddItem("ball_3", 2);
                HandleSaveChanged();
            });
            AddQuickBtn(bar, "满级体验队", 535, 150, () =>
            {
                GrantDemoPowerTeam();
                HandleSaveChanged();
            });
            return bar;
        }

        void AddQuickBtn(Transform parent, string label, float x, float w, Action onClick)
        {
            assetStore.Tip(parent, label, x, 0, w, 38, 19, onClick);
        }

        void HandleSaveChanged()
        {
            GameFlowManager.Instance?.SaveActive();
            dictPanel?.UpdateSave(activeSave);
            wildPanel?.UpdateSave(activeSave);
            challengePanel?.UpdateSave(activeSave);
        }

        void EnsurePreviewBattleTeam()
        {
            activeSave.MigrateAndNormalize();
            bool needsTeam = !activeSave.GetDeployedPets().Exists(slot => slot.Pet.CurrentHp > 0);
            if (activeSave.OwnedPets.FindAll(p => p.StorageZone != PetStorageZone.Released).Count < 3)
                GrantDemoPowerTeam();
            if (needsTeam)
            {
                foreach (var pet in activeSave.OwnedPets)
                {
                    if (activeSave.BagOrder.Count >= 3) break;
                    if (pet.StorageZone == PetStorageZone.Warehouse) activeSave.MovePetToBag(pet.InstanceId);
                }
                foreach (var pet in activeSave.GetBagPets())
                {
                    if (activeSave.GetDeployedPets().Count >= 3) break;
                    if (activeSave.IsPetDeployed(pet.InstanceId)) continue;
                    int slot = Array.FindIndex(activeSave.Tactics.SlotPetInstanceIds, string.IsNullOrEmpty);
                    if (slot >= 0) activeSave.DeployPetToSlot(pet.InstanceId, slot);
                }
            }
            activeSave.HealAllBagPets();
        }

        void GrantDemoPowerTeam()
        {
            var flow = GameFlowManager.Instance;
            int[] demoUnits = { 3, 6, 9, 1006, 1008 };
            for (int i = 0; i < demoUnits.Length; i++)
            {
                int uid = demoUnits[i];
                var existing = activeSave.OwnedPets.Find(p => p.UnitId == uid && p.StorageZone != PetStorageZone.Released);
                if (existing == null)
                {
                    int lv = 55;
                    int maxHp = flow != null ? flow.ResolvePetMaxHp(uid, lv) : 3500;
                    existing = activeSave.AddPet(uid, lv, maxHp, maxHp, autoDeployIfEmpty: false);
                }
                else
                {
                    existing.Level = Mathf.Max(existing.Level, 55);
                    existing.MaxHp = flow != null ? flow.ResolvePetMaxHp(uid, existing.Level) : Math.Max(existing.MaxHp, 3500);
                    existing.CurrentHp = existing.MaxHp;
                }
                if (existing.StorageZone == PetStorageZone.Bag)
                    activeSave.DeployPetToSlot(existing.InstanceId, i);
            }
        }

        static string LoadText(TextAsset asset, string fileName) =>
            asset != null
                ? asset.text
                : File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Configs", fileName));

        void OnDestroy()
        {
            assetStore?.Dispose();
        }
    }
}
