using Aoqi.Data;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Quest
{
    /// <summary>
    /// Standalone preview host for QuestPreview.unity (1920x1120 = 2x official 960x560 Flash stage).
    /// Hosts the interactive QuestPreviewWorldStage (starting at Aoqi Square with official NPC sprites & ! / ? marks)
    /// alongside the official TaskPanelV2 trigger button, completely isolated from WorldScene's HUD entry.
    /// </summary>
    public sealed class QuestPreviewHost : MonoBehaviour
    {
        [SerializeField] QuestPanelController panelController;

        PlayerSaveProfile previewSave;
        RectTransform stage;
        QuestPreviewWorldStage worldStage;

        void Awake()
        {
            var canvasGo = new GameObject("QuestPreviewCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            scaler.matchWidthOrHeight = 0.5f;

            stage = QuestAssetStore.Node(canvasGo.transform, "Stage_1920x1120", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            stage.anchorMin = stage.anchorMax = stage.pivot = Vector2.one * 0.5f;
            stage.anchoredPosition = Vector2.zero;

            // Isolated in-memory save so preview testing never modifies real slot_1.json
            previewSave = PlayerSaveProfile.CreateNew(1, "小奥奇");
            previewSave.AddCurrency(CurrencyIds.Gold, 10000);
            previewSave.AddItem("starRed", 51);

            if (panelController == null) panelController = GetComponent<QuestPanelController>() ?? gameObject.AddComponent<QuestPanelController>();
            panelController.BindSession(stage, previewSave);

            var store = panelController.Store;
            // Official Aoqi Square map backdrop from ExternalData
            var bgRt = QuestAssetStore.Node(stage, "MapBackdrop", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            var bgImg = bgRt.gameObject.AddComponent<Image>();
            bgImg.sprite = store.LoadExternalMapSprite("aoqi_square");
            bgImg.color = bgImg.sprite != null ? Color.white : new Color(0.05f, 0.1f, 0.2f);
            bgImg.raycastTarget = false;
            bgRt.SetAsFirstSibling();

            // Attach interactive preview world stage (Task 395 square -> lostland -> secretforest loop)
            worldStage = new QuestPreviewWorldStage(stage, bgImg, panelController, previewSave);
            panelController.BindWorldHost(worldStage, worldStage.RefreshWorldNpcs);

            // Official TaskPanelV2 entry icon button (task/taskpanel_icon.swf -> trigger.png)
            var triggerImg = store.PlaceSprite(stage, "trigger", raycast: true);
            if (triggerImg != null)
            {
                store.BindClick(triggerImg, () => panelController.OpenTaskUi());
                triggerImg.transform.SetSiblingIndex(3);
            }
        }

        void Update()
        {
            worldStage?.Tick(Time.unscaledDeltaTime);
            if (Input.GetKeyDown(KeyCode.J) && panelController != null)
            {
                if (panelController.IsOpen) panelController.CloseAll();
                else panelController.OpenTaskUi();
            }
        }
    }
}
