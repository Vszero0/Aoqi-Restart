using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Quest
{
    /// <summary>
    /// Standalone preview host for QuestPreview.unity (1920x1120 = 2x official 960x560 Flash stage).
    /// Hosts the interactive QuestPreviewWorldStage (starting at Aoqi Square with official NPC sprites & ! / ? marks)
    /// alongside the official TaskPanelV2 trigger button, completely isolated from WorldScene's HUD entry.
    /// Also supports real Quest -> BattleSandbox -> QuestPreview round-trips using an isolated in-memory save.
    /// </summary>
    public sealed class QuestPreviewHost : MonoBehaviour
    {
        [SerializeField] QuestPanelController panelController;

        PlayerSaveProfile previewSave;
        RectTransform stage;
        QuestPreviewWorldStage worldStage;
        BattleTransitionRequest pendingBattleReturn;
        bool pendingBattleVictory;
        bool hasBattleReturn;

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

            // Restore in-memory preview save when returning from BattleSandbox; otherwise create a fresh isolated save.
            var flow = GameFlowManager.Instance;
            if (flow != null && flow.PendingReturnRoute != null && flow.PendingReturnRoute.ReturnToPanel == "quest")
            {
                pendingBattleReturn = flow.ConsumePendingReturnRoute();
                pendingBattleVictory = flow.LastBattleResult?.Victory == true;
                hasBattleReturn = true;
                previewSave = flow.ConsumePreviewSessionSave();
            }
            if (previewSave == null)
                previewSave = CreatePreviewSave();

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

        void Start()
        {
            if (hasBattleReturn && pendingBattleReturn != null && panelController != null)
            {
                hasBattleReturn = false;
                var route = pendingBattleReturn;
                pendingBattleReturn = null;
                panelController.ResumeAfterBattle(route.QuestId, route.QuestAction, pendingBattleVictory, route.QuestInWorldLoop);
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

        static PlayerSaveProfile CreatePreviewSave()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", starterUnitId: ClassicStarterIds.XiaoBao,
                starterMaxHp: flow.ResolvePetMaxHp(ClassicStarterIds.XiaoBao, 15));
            save.AddCurrency(CurrencyIds.Gold, 10000);
            save.AddItem("starRed", 51);

            // Equip a balanced 3-starter lv.15 preview squad so quest battles are immediately playable in QuestPreview.
            if (save.OwnedPets.Count > 0)
            {
                var starter = save.OwnedPets[0];
                starter.Level = 15;
                starter.MaxHp = starter.CurrentHp = flow.ResolvePetMaxHp(starter.UnitId, 15);
            }
            var extras = new List<RewardEntry>
            {
                RewardEntry.Pet(ClassicStarterIds.XiaoKu, 15, "小酷"),
                RewardEntry.Pet(ClassicStarterIds.XiaoLan, 15, "小蓝"),
            };
            RewardService.GrantRewards(save, extras, unitId => flow.ResolvePetMaxHp(unitId, 15));
            for (int i = 0; i < save.OwnedPets.Count && i < 3; i++)
            {
                var pet = save.OwnedPets[i];
                pet.MaxHp = pet.CurrentHp = flow.ResolvePetMaxHp(pet.UnitId, pet.Level);
                save.Tactics.SlotPetInstanceIds[i] = pet.InstanceId;
            }
            return save;
        }
    }
}
