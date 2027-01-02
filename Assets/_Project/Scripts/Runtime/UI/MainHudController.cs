using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Aoqi.Runtime.UI
{
    // Restore battle routes after the initial map load and Qiqi's map greeting.
    [DefaultExecutionOrder(100)]
    public sealed class MainHudController : MonoBehaviour
    {
        [System.Serializable]
        public sealed class FeatureButtonBinding
        {
            public Button Button;
            public string FeatureTitle;
            public string LockedMessage;
        }

        [Header("Core Controllers")]
        [SerializeField] WorldMapController worldMapController;
        [SerializeField] WorldPlayerController playerController;
        [SerializeField] WorldMapOverlayController mapOverlayController;
        [SerializeField] QiqiAssistantController qiqiAssistant;

        [Header("Official ControlBar Active Controls")]
        [SerializeField] Button openMapButton;
        [SerializeField] TMP_Text currentMapNameText;
        [SerializeField] Button musicToggleButton;
        [SerializeField] FeatureButtonBinding[] featureButtons;

        [Header("Phase 2 Official Panels")]
        [SerializeField] PetBagPanelController petBagPanel;
        [SerializeField] PetWarehousePanelController petWarehousePanel;
        [SerializeField] TacticsPanelController tacticsPanel;
        [SerializeField] RewardModalController rewardModal;
        [SerializeField] TalentReformPanelController talentReformPanel = null;
        [SerializeField] StarHuntPanelController starHuntPanel = null;

        [Header("1.0 Closed-Loop World Integration")]
        [SerializeField] WorldLoopHost worldLoopHost = null;
        [SerializeField] GameObject aresHallInteractRoot = null;
        [SerializeField] Button aresHallOpenChallengeBtn = null;
        SceneNameBroadcastController sceneNameBroadcast = null;
        WorldPortalLayer portalLayer = null;
        Material mapNameBadgeMaterial = null;

        [Header("Pet Hospital Scene Interaction")]
        [SerializeField] GameObject hospitalHealBannerRoot;
        [SerializeField] Button hospitalHealButton;
        [SerializeField] Button hospitalToPetCenterBtn = null;

        [Header("Pet Center Scene Interaction")]
        [SerializeField] GameObject petCenterInteractRoot = null;
        [SerializeField] Button petCenterOpenReformBtn = null;
        [SerializeField] Button petCenterHotspotBtn = null;
        [SerializeField] Button petCenterToHospitalBtn = null;

        [Header("Star God Hall Scene Interaction")]
        [SerializeField] GameObject starGodHallInteractRoot = null;
        [SerializeField] Button starGodHallOpenHuntBtn = null;
        [SerializeField] Button starGodHallHotspotBtn = null;

        [Header("Official Modal Dialog")]
        [SerializeField] GameObject modalRoot;
        [SerializeField] TMP_Text modalTitleText;
        [SerializeField] TMP_Text modalBodyText;
        [SerializeField] Button modalCloseButton;

        [Header("ESC System Menu")]
        [SerializeField] GameObject systemMenuRoot;
        [SerializeField] Button sysResumeButton;
        [SerializeField] Button sysSaveButton;
        [SerializeField] Button sysSwitchSaveButton;
        [SerializeField] Button sysDemoGrantButton;
        DisplaySettingsModal displaySettingsModal;
        PreBattlePrepModal preBattlePrepModal;
        RectTransform cachedStageRt;

        internal bool IsTacticsOpen => tacticsPanel != null && tacticsPanel.IsOpen;
        internal event Action OnTacticsClosed;
        internal event Action OnRewardModalClosed;
        internal CurrencyEffects Currency { get; set; }

        public void Configure(
            WorldMapController mapCtrl,
            WorldPlayerController playerCtrl,
            WorldMapOverlayController overlayCtrl,
            Button mapBtn,
            TMP_Text mapNameTxt,
            Button musicBtn,
            FeatureButtonBinding[] buttons,
            GameObject modal,
            TMP_Text mTitle,
            TMP_Text mBody,
            Button mClose,
            GameObject sysMenu,
            Button resumeBtn,
            Button saveBtn,
            Button switchSaveBtn)
        {
            worldMapController = mapCtrl;
            playerController = playerCtrl;
            mapOverlayController = overlayCtrl;
            openMapButton = mapBtn;
            currentMapNameText = mapNameTxt;
            musicToggleButton = musicBtn;
            featureButtons = buttons;
            modalRoot = modal;
            modalTitleText = mTitle;
            modalBodyText = mBody;
            modalCloseButton = mClose;
            systemMenuRoot = sysMenu;
            sysResumeButton = resumeBtn;
            sysSaveButton = saveBtn;
            sysSwitchSaveButton = switchSaveBtn;
        }

        public void ConfigurePhase2Panels(
            PetBagPanelController bag,
            PetWarehousePanelController warehouse,
            TacticsPanelController tactics,
            RewardModalController reward,
            QiqiAssistantController qiqi,
            GameObject hospitalRoot,
            Button hospitalBtn,
            Button demoGrantBtn = null)
        {
            petBagPanel = bag;
            petWarehousePanel = warehouse;
            tacticsPanel = tactics;
            rewardModal = reward;
            qiqiAssistant = qiqi;
            hospitalHealBannerRoot = hospitalRoot;
            hospitalHealButton = hospitalBtn;
            if (demoGrantBtn != null) sysDemoGrantButton = demoGrantBtn;
        }

        public void ConfigureTacticsPanel(TacticsPanelController tactics)
        {
            tacticsPanel = tactics;
        }

        public void ConfigureWarehousePanel(PetWarehousePanelController warehouse)
        {
            petWarehousePanel = warehouse;
        }

        void Start()
        {
            if (modalRoot != null) modalRoot.SetActive(false);
            if (systemMenuRoot != null) systemMenuRoot.SetActive(false);

            if (qiqiAssistant == null)
                qiqiAssistant = FindObjectOfType<QiqiAssistantController>(true);

            if (openMapButton != null)
                openMapButton.onClick.AddListener(ToggleWorldMap);

            if (musicToggleButton != null)
            {
                musicToggleButton.onClick.AddListener(() => WorldBgmPlayer.EnsureInstance().ToggleMute());
                WorldBgmPlayer.EnsureInstance().OnMuteChanged += RefreshMusicVisual;
                RefreshMusicVisual(WorldBgmPlayer.EnsureInstance().IsMuted);
            }

            if (modalCloseButton != null)
                modalCloseButton.onClick.AddListener(HideModal);

            if (sysResumeButton != null)
                sysResumeButton.onClick.AddListener(() => SetSystemMenuOpen(false));

            if (sysSaveButton != null)
                sysSaveButton.onClick.AddListener(() =>
                {
                    GameFlowManager.EnsureInstance().SaveActive();
                    SetSystemMenuOpen(false);
                    ShowModal("存档成功", "当前所在地图、精灵背包、仓库与阵型进度已保存到本地存档。");
                });

            if (sysSwitchSaveButton != null)
                sysSwitchSaveButton.onClick.AddListener(() => GameFlowManager.EnsureInstance().ReturnToTitle());

            if (sysDemoGrantButton != null)
            {
                var label = sysDemoGrantButton.GetComponentInChildren<TMPro.TMP_Text>(true);
                if (label != null) label.text = "领取测试补给包";
                sysDemoGrantButton.onClick.AddListener(OnTestSuppliesClicked);
            }

            if (hospitalHealButton != null)
                hospitalHealButton.onClick.AddListener(OnHospitalHealClicked);
            if (hospitalToPetCenterBtn != null)
                hospitalToPetCenterBtn.onClick.AddListener(() => worldMapController.LoadMap("pet_center"));
            if (petCenterToHospitalBtn != null)
                petCenterToHospitalBtn.onClick.AddListener(() => worldMapController.LoadMap("pet_hospital"));
            if (petCenterOpenReformBtn != null)
                petCenterOpenReformBtn.onClick.AddListener(() => ShowTalentReform(null));
            if (petCenterHotspotBtn != null)
                petCenterHotspotBtn.onClick.AddListener(() => ShowTalentReform(null));
            if (starGodHallOpenHuntBtn != null)
                starGodHallOpenHuntBtn.onClick.AddListener(ShowStarHunt);
            if (starGodHallHotspotBtn != null)
                starGodHallHotspotBtn.onClick.AddListener(ShowStarHunt);

            if (aresHallOpenChallengeBtn != null)
                aresHallOpenChallengeBtn.onClick.AddListener(() => OpenBossChallenge());

            // Wire Phase 2 cross-panel links
            if (petBagPanel != null)
            {
                petBagPanel.OnClosed += RefreshMovementLock;
                petBagPanel.OnOpenWarehouseRequested += OpenPetWarehouse;
                petBagPanel.OnOpenTacticsRequested += OpenTactics;
                petBagPanel.OnOpenTalentReformRequested += ShowTalentReform;
                petBagPanel.OnOpenStarHuntRequested += ShowStarHunt;
                petBagPanel.OnOpenStarPackageRequested += ShowStarPackage;
            }
            if (petWarehousePanel != null)
            {
                petWarehousePanel.OnClosed += RefreshMovementLock;
                petWarehousePanel.OnOpenBagRequested += OpenPetBag;
            }
            if (tacticsPanel != null)
            {
                tacticsPanel.OnClosed += HandleTacticsClosed;
                tacticsPanel.OnOpenBagRequested += OpenPetBag;
            }
            if (rewardModal != null)
            {
                rewardModal.OnClosed += HandleRewardModalClosed;
            }

            if (talentReformPanel != null)
            {
                talentReformPanel.OnClosed += RefreshMovementLock;
                talentReformPanel.RestorePendingRolls();
            }

            if (starHuntPanel != null)
                starHuntPanel.OnClosed += RefreshMovementLock;

            GameFlowManager.EnsureInstance().OnRewardsGranted += HandleRewardsGranted;

            if (featureButtons != null)
            {
                foreach (var entry in featureButtons)
                {
                    if (entry?.Button == null) continue;
                    string title = entry.FeatureTitle;
                    string msg = entry.LockedMessage;
                    if (title == "人物") entry.Button.onClick.AddListener(OpenUserCard);
                    else if (string.Equals(title, "精灵", StringComparison.Ordinal) && petBagPanel != null)
                    {
                        entry.Button.onClick.AddListener(OpenPetBag);
                    }
                    else if (string.Equals(title, "养成", StringComparison.Ordinal) && petBagPanel != null)
                    {
                        entry.Button.onClick.AddListener(OpenPetBagDevelop);
                    }
                    else if (string.Equals(title, "战术", StringComparison.Ordinal) && tacticsPanel != null)
                    {
                        entry.Button.onClick.AddListener(OpenTactics);
                    }
                    else
                    {
                        entry.Button.onClick.AddListener(() => ShowModal(title, msg));
                    }
                }
            }

            if (worldMapController != null)
            {
                worldMapController.OnMapChanged += HandleMapChanged;
                worldMapController.OnLockedInteraction += ShowModal;
            }
            var stageRt = transform.Find("FlashStage_1920x1120") as RectTransform;
            cachedStageRt = stageRt;
            UpgradeSystemMenuAndDisplaySettings(stageRt);
            Expand16By9Overlays(stageRt);
            StageAspectLock.OnViewportChanged += SyncWorldHotspotProjection;
            SyncWorldHotspotProjection();

            if (worldLoopHost != null)
            {
                var assetCache = GetComponent<PetAssetCache>();
                worldLoopHost.Initialize(stageRt, this, worldMapController, playerController, assetCache, qiqiAssistant);
            }
            if (stageRt != null)
            {
                sceneNameBroadcast = SceneNameBroadcastController.Create(stageRt);
                portalLayer = WorldPortalLayer.Create(stageRt, worldMapController, playerController);
            }
            StyleCurrentMapNameBadge();
            HandleMapChanged(worldMapController != null ? worldMapController.CurrentMap : null);
        }

        void StyleCurrentMapNameBadge()
        {
            if (currentMapNameText == null) return;

            var badgeFont = RuntimeChineseFont.GetMapBadgeFont();
            if (badgeFont != null)
                currentMapNameText.font = badgeFont;

            var rt = currentMapNameText.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 22f);
            rt.sizeDelta = new Vector2(150f, 38f);

            currentMapNameText.alignment = TextAlignmentOptions.Center;
            currentMapNameText.enableWordWrapping = false;
            currentMapNameText.overflowMode = TextOverflowModes.Overflow;
            currentMapNameText.enableAutoSizing = true;
            currentMapNameText.fontSizeMin = 20f;
            currentMapNameText.fontSizeMax = 28f;
            currentMapNameText.fontSize = 27f;
            currentMapNameText.fontStyle = FontStyles.Bold;
            currentMapNameText.characterSpacing = 1.5f;
            currentMapNameText.color = Color.white;
            currentMapNameText.enableVertexGradient = true;
            currentMapNameText.colorGradient = new VertexGradient(
                new Color(1.00f, 1.00f, 1.00f, 1f),
                new Color(1.00f, 1.00f, 1.00f, 1f),
                new Color(1.00f, 0.90f, 0.58f, 1f),
                new Color(1.00f, 0.90f, 0.58f, 1f));

            var sharedMat = currentMapNameText.fontSharedMaterial;
            if (sharedMat != null)
            {
                if (mapNameBadgeMaterial != null)
                    Destroy(mapNameBadgeMaterial);
                mapNameBadgeMaterial = new Material(sharedMat);
                mapNameBadgeMaterial.EnableKeyword("OUTLINE_ON");
                mapNameBadgeMaterial.SetColor("_OutlineColor", new Color(0.03f, 0.08f, 0.22f, 0.98f));
                mapNameBadgeMaterial.SetFloat("_OutlineWidth", 0.22f);
                mapNameBadgeMaterial.EnableKeyword("UNDERLAY_ON");
                mapNameBadgeMaterial.SetColor("_UnderlayColor", new Color(0.00f, 0.03f, 0.12f, 0.88f));
                mapNameBadgeMaterial.SetFloat("_UnderlayOffsetX", 0f);
                mapNameBadgeMaterial.SetFloat("_UnderlayOffsetY", -0.55f);
                mapNameBadgeMaterial.SetFloat("_UnderlayDilate", 0.25f);
                mapNameBadgeMaterial.SetFloat("_UnderlaySoftness", 0.22f);
                currentMapNameText.fontMaterial = mapNameBadgeMaterial;
            }
        }

        void Update()
        {
            if (SceneLoadingOverlay.IsLoading) return;
            bool escape = Input.GetKeyDown(KeyCode.Escape);
            if (escape)
            {
                if (worldActions && worldActions.CancelledAim) return;
                if (playerController && playerController.IsAimingMagic) { playerController.CancelShootAimMode(); return; }
                if (worldActions && worldActions.IsOpen) { worldActions.Close(); return; }
                if (userCardPanel && userCardPanel.IsOpen) { userCardPanel.HandleEscape(); return; }
            }
            if (userCardPanel && userCardPanel.IsOpen) return;
            if (!escape)
            {
                if (worldLoopHost == null || (systemMenuRoot != null && systemMenuRoot.activeSelf)
                    || (displaySettingsModal != null && displaySettingsModal.IsOpen)
                    || (preBattlePrepModal != null && preBattlePrepModal.IsOpen)
                    || (modalRoot != null && modalRoot.activeSelf) || (rewardModal != null && rewardModal.IsOpen)) return;
                bool quest = Input.GetKeyDown(KeyCode.J);
                if (!quest && !Input.GetKeyDown(KeyCode.P)) return;
                var selected = EventSystem.current?.currentSelectedGameObject;
                if (selected != null && (selected.GetComponent<TMP_InputField>() != null
                    || selected.GetComponent<InputField>() != null)) return;
                if (quest ? worldLoopHost.QuestOpen : worldLoopHost.DictionaryOpen)
                {
                    worldLoopHost.CloseAll();
                    RefreshMovementLock();
                }
                else if (quest) OpenQuest();
                else OpenPetDictionary();
                return;
            }

            if (preBattlePrepModal != null && preBattlePrepModal.IsOpen)
            {
                preBattlePrepModal.Close();
            }
            else if (displaySettingsModal != null && displaySettingsModal.IsOpen)
            {
                displaySettingsModal.Close();
            }
            else if (rewardModal != null && rewardModal.IsOpen)
            {
                rewardModal.Close();
            }
            else if (modalRoot != null && modalRoot.activeSelf)
            {
                HideModal();
            }
            else if (worldLoopHost != null && worldLoopHost.HandleEscape())
            {
                RefreshMovementLock();
                return;
            }
            else if (petBagPanel != null && petBagPanel.CloseCultivationModal()) return;
            else if (talentReformPanel != null && talentReformPanel.IsOpen)
            {
                talentReformPanel.HandleEscape();
                RefreshMovementLock();
            }
            else if (starHuntPanel != null && starHuntPanel.IsOpen)
            {
                starHuntPanel.HandleEscape();
                RefreshMovementLock();
            }
            else if (CloseActivePhase2Panels())
            {
                RefreshMovementLock();
            }
            else if (mapOverlayController != null && mapOverlayController.IsOpen)
            {
                mapOverlayController.SetOpen(false);
                RefreshMovementLock();
            }
            else
            {
                bool nextOpen = systemMenuRoot != null && !systemMenuRoot.activeSelf;
                SetSystemMenuOpen(nextOpen);
            }
        }

        void ShowTalentReform(string petInstanceId)
        {
            if (talentReformPanel == null) return;
            if (worldMapController != null && worldMapController.CurrentMap?.Id != "pet_center")
                worldMapController.LoadMap("pet_center");
            CloseAuxiliaryOverlays();
            talentReformPanel.Open(petInstanceId);
            RefreshMovementLock();
        }

        void ShowStarHunt() => OpenStarHall(false, null);

        void ShowStarPackage(string petId) => OpenStarHall(true, petId);

        void OpenStarHall(bool package, string petId)
        {
            if (starHuntPanel == null)
            {
                ShowModal("获得星神", "请先在编辑器中安装 Stage 2B-2 星神馆面板。");
                return;
            }
            if (worldMapController != null && worldMapController.CurrentMap?.Id != "stargod_hall"
                && !worldMapController.LoadMap("stargod_hall")) return;
            CloseAuxiliaryOverlays();
            starHuntPanel.Open(package, petId);
            RefreshMovementLock();
        }

        void OnDestroy()
        {
            StageAspectLock.OnViewportChanged -= SyncWorldHotspotProjection;
            if (mapNameBadgeMaterial != null)
            {
                Destroy(mapNameBadgeMaterial);
                mapNameBadgeMaterial = null;
            }
            if (talentReformPanel != null)
                talentReformPanel.OnClosed -= RefreshMovementLock;
            if (starHuntPanel != null)
                starHuntPanel.OnClosed -= RefreshMovementLock;
            if (starGodHallOpenHuntBtn != null)
                starGodHallOpenHuntBtn.onClick.RemoveListener(ShowStarHunt);
            if (starGodHallHotspotBtn != null)
                starGodHallHotspotBtn.onClick.RemoveListener(ShowStarHunt);
            if (petBagPanel != null)
            {
                petBagPanel.OnOpenTalentReformRequested -= ShowTalentReform;
                petBagPanel.OnOpenStarHuntRequested -= ShowStarHunt;
                petBagPanel.OnOpenStarPackageRequested -= ShowStarPackage;
            }
            if (worldMapController != null)
            {
                worldMapController.OnMapChanged -= HandleMapChanged;
                worldMapController.OnLockedInteraction -= ShowModal;
            }
            if (WorldBgmPlayer.Instance != null)
                WorldBgmPlayer.Instance.OnMuteChanged -= RefreshMusicVisual;
            if (GameFlowManager.Instance != null)
                GameFlowManager.Instance.OnRewardsGranted -= HandleRewardsGranted;
        }

        void HandleRewardsGranted(RewardGrantResult result)
        {
            // The task finish animation owns its reward popup and consumes its own ESC.
            if (worldLoopHost != null && worldLoopHost.QuestOpen) return;
            ShowRewardModal(result);
        }

        internal void ShowRewardModal(RewardGrantResult result)
        {
            if (result != null && !result.AlreadyClaimed && result.Granted.Count > 0 &&
                Currency?.TryShowMoney(result, HandleRewardModalClosed) != true && rewardModal != null)
                rewardModal.Show(result);
            RefreshMovementLock();
        }

        internal void ShowBlindBoxReceipt(PaperdollAssetStore store, IReadOnlyList<BlindBoxDrawOutcome> draws)
        {
            rewardModal?.ShowCosmetics(store, draws);
            RefreshMovementLock();
        }

        internal void BindClassicPopup(OfficialClassicPopupController popup)
        {
            petBagPanel?.BindClassicPopup(popup);
            tacticsPanel?.BindClassicPopup(popup);
        }

        bool CloseActivePhase2Panels()
        {
            bool closedAny = false;
            if (userCardPanel && userCardPanel.IsOpen) { userCardPanel.Close(); closedAny = true; }
            if (worldActions && worldActions.IsOpen) { worldActions.Close(); closedAny = true; }
            if (playerController && playerController.IsAimingMagic) playerController.CancelShootAimMode();
            if (petBagPanel != null && petBagPanel.IsOpen) { petBagPanel.Close(); closedAny = true; }
            if (petWarehousePanel != null && petWarehousePanel.IsOpen) { petWarehousePanel.Close(); closedAny = true; }
            if (tacticsPanel != null && tacticsPanel.IsOpen) { tacticsPanel.Close(); closedAny = true; }
            if (talentReformPanel != null && talentReformPanel.IsOpen) { talentReformPanel.Close(); closedAny = true; }
            if (starHuntPanel != null && starHuntPanel.IsOpen) { starHuntPanel.Close(); closedAny = true; }
            if (worldLoopHost != null && worldLoopHost.CloseAll()) closedAny = true;
            return closedAny;
        }

        UserCardPanelController userCardPanel;
        WorldActionPopupController worldActions;

        internal void BindUserCard(UserCardPanelController card, WorldActionPopupController actions)
        {
            userCardPanel = card;
            worldActions = actions;
            card.OnClosed += RefreshMovementLock;
        }

        public void OpenUserCard()
        {
            CloseAuxiliaryOverlays();
            if (!userCardPanel) { ShowModal("人物", "纸片人资源未就绪。"); return; }
            userCardPanel.Open();
            RefreshMovementLock();
        }

        void UnlockPaperdollDemo()
        {
            SetSystemMenuOpen(false);
            if (!worldActions) { ShowModal("人物", "纸片人资源未就绪。"); return; }
            var flow = GameFlowManager.EnsureInstance();
            PaperdollService.UnlockAllDemoShowcase(flow.ActiveSave, worldActions.Ui.Store.Catalog);
            flow.SaveActive();
            playerController.RefreshAppearanceFromSave();
            ShowModal("解锁成功", "已解锁全部 33 套经典装扮、18 款飞行翅膀、5 款豪车、27 只 V1 经典坐骑与 10 种奇奇形态！点底栏【人物】即可自由体验。");
        }

        public void OpenPetBagDevelop()
        {
            if (petBagPanel == null) return;
            CloseAuxiliaryOverlays();
            petBagPanel.Open(1);
            RefreshMovementLock();
        }

        public void OpenQuest()
        {
            if (worldLoopHost == null) return;
            CloseAuxiliaryOverlays();
            worldLoopHost.OpenQuest();
            RefreshMovementLock();
        }

        public void OpenPetDictionary(int focusUnitId = 0)
        {
            if (worldLoopHost == null) return;
            CloseAuxiliaryOverlays();
            worldLoopHost.OpenDictionary(focusUnitId);
            RefreshMovementLock();
        }

        public void OpenWildCapture(string habitatId = null)
        {
            if (worldLoopHost == null) return;
            CloseAuxiliaryOverlays();
            worldLoopHost.OpenWildCapture(habitatId);
            RefreshMovementLock();
        }

        public void OpenBossChallenge(string topicId = null)
        {
            if (worldLoopHost == null) return;
            CloseAuxiliaryOverlays();
            worldLoopHost.OpenBossChallenge(topicId);
            RefreshMovementLock();
        }

        internal void OpenPetDetails(OwnedPetInstance pet)
        {
            if (!petBagPanel) return;
            CloseAuxiliaryOverlays();
            petBagPanel.OpenForPet(pet);
            RefreshMovementLock();
        }

        public void OpenPetBag()
        {
            if (petBagPanel == null) return;
            CloseAuxiliaryOverlays();
            petBagPanel.Open();
            RefreshMovementLock();
        }

        public void OpenPetWarehouse()
        {
            if (petWarehousePanel == null) return;
            CloseAuxiliaryOverlays();
            petWarehousePanel.Open(0);
            RefreshMovementLock();
        }

        public void OpenTactics()
        {
            if (tacticsPanel == null) return;
            CloseAuxiliaryOverlays();
            tacticsPanel.Open();
            RefreshMovementLock();
        }

        public void OpenPreBattlePrep()
        {
            if (preBattlePrepModal == null) return;
            CloseAuxiliaryOverlays();
            preBattlePrepModal.Open();
            RefreshMovementLock();
        }

        void CloseAuxiliaryOverlays()
        {
            SetSystemMenuOpen(false);
            if (displaySettingsModal != null && displaySettingsModal.IsOpen)
                displaySettingsModal.Close();
            if (preBattlePrepModal != null && preBattlePrepModal.IsOpen)
                preBattlePrepModal.Close();
            if (mapOverlayController != null && mapOverlayController.IsOpen)
                mapOverlayController.SetOpen(false);
            CloseActivePhase2Panels();
        }

        internal void OnHospitalHealClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            int healed = flow.HealAllBagPetsFreeAndSave();
            string line = healed > 0
                ? $"叮咚！精灵医院已免费为背包里 {healed} 只受伤精灵恢复满血啦！"
                : "背包里的所有精灵都生龙活虎、满血状态哦！";
            HospitalMessage(line);
        }

        internal void HospitalMessage(string line)
        {
            if (qiqiAssistant != null)
                qiqiAssistant.Say(line, "happy", 5.5f);
            else
                ShowModal("精灵医院", line);
        }

        void OnTestSuppliesClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            SetSystemMenuOpen(false);

            flow.GrantDemoExperiencePackage();
        }

        void RefreshMusicVisual(bool muted)
        {
            if (musicToggleButton != null && musicToggleButton.targetGraphic != null)
                musicToggleButton.targetGraphic.color = muted ? new Color(0.5f, 0.5f, 0.5f, 0.65f) : Color.white;
        }

        void HandleTacticsClosed()
        {
            RefreshMovementLock();
            OnTacticsClosed?.Invoke();
        }

        void HandleRewardModalClosed()
        {
            RefreshMovementLock();
            OnRewardModalClosed?.Invoke();
        }

        internal void PlaySceneNameBroadcast(string mapId)
        {
            if (sceneNameBroadcast != null && !string.IsNullOrEmpty(mapId))
                sceneNameBroadcast.Play(mapId);
        }

        internal void SetPlayerVisible(bool visible)
        {
            if (playerController != null)
                playerController.SetAvatarVisible(visible);
        }

        internal void ApplyPlayerCharacter(string displayName, int gender)
        {
            if (playerController != null)
                playerController.ApplyCharacter(displayName, gender);
        }

        internal Vector2 GetPlayerStagePosition()
        {
            if (playerController == null)
                return new Vector2(960f, 700f);
            Vector3 p = playerController.transform.position;
            var cam = Camera.main;
            if (cam != null && cachedStageRt != null)
            {
                Vector3 sp = cam.WorldToScreenPoint(p);
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(cachedStageRt, sp, null, out var local))
                    return new Vector2(local.x + 960f, 560f - local.y);
            }
            float sx = (p.x + WorldPlayerController.StageHalfW) * 100f;
            float sy = (WorldPlayerController.StageHalfH - p.y) * 100f;
            return new Vector2(sx, sy);
        }

        void SyncWorldHotspotProjection()
        {
            var cam = Camera.main;
            float scale = cam != null && cam.orthographic
                ? WorldPlayerController.StageHalfH / Mathf.Max(0.01f, cam.orthographicSize)
                : 1f;
            var s = new Vector3(scale, scale, 1f);
            if (petCenterInteractRoot != null) petCenterInteractRoot.transform.localScale = s;
            if (starGodHallInteractRoot != null) starGodHallInteractRoot.transform.localScale = s;
            if (aresHallInteractRoot != null) aresHallInteractRoot.transform.localScale = s;
        }

        void Expand16By9Overlays(RectTransform stageRt)
        {
            if (systemMenuRoot != null && systemMenuRoot.transform is RectTransform sysShade)
            {
                sysShade.offsetMin = new Vector2(-160f, -90f);
                sysShade.offsetMax = new Vector2(160f, 90f);
            }
            if (modalRoot != null && modalRoot.transform is RectTransform modShade)
            {
                modShade.offsetMin = new Vector2(-160f, -90f);
                modShade.offsetMax = new Vector2(160f, 90f);
            }
            if (stageRt != null && stageRt.Find("OfficialWorldMapOverlay/WM_Background") is RectTransform wmBgRt)
            {
                // Extend ocean edge slightly so 16:9 (1991x1120) has seamless ocean water edge-to-edge.
                wmBgRt.offsetMin = new Vector2(-48f, -20f);
                wmBgRt.offsetMax = new Vector2(48f, 20f);
            }
        }

        void UpgradeSystemMenuAndDisplaySettings(RectTransform stageRt)
        {
            if (stageRt == null || systemMenuRoot == null || sysResumeButton == null) return;
            var sysPanel = systemMenuRoot.transform.Find("SystemMenuPanel") as RectTransform;
            if (sysPanel == null) return;

            var panelImg = sysPanel.GetComponent<Image>();
            var pillSp = sysResumeButton.image != null ? sysResumeButton.image.sprite : null;
            var sampleTxt = sysResumeButton.GetComponentInChildren<TMP_Text>(true);
            var font = sampleTxt != null ? sampleTxt.font : (modalTitleText != null ? modalTitleText.font : null);

            displaySettingsModal = DisplaySettingsModal.Create(
                stageRt,
                panelImg != null ? panelImg.sprite : null,
                panelImg != null ? panelImg.pixelsPerUnitMultiplier : 1.35f,
                pillSp,
                font,
                RefreshMovementLock);

            preBattlePrepModal = PreBattlePrepModal.Create(
                stageRt,
                panelImg != null ? panelImg.sprite : null,
                panelImg != null ? panelImg.pixelsPerUnitMultiplier : 1.35f,
                pillSp,
                font,
                RefreshMovementLock);

            Button CloneSysButton(string name, string caption, UnityEngine.Events.UnityAction action)
            {
                var existing = sysPanel.Find(name);
                Button btn = existing != null ? existing.GetComponent<Button>() : null;
                if (btn == null)
                {
                    btn = Instantiate(sysResumeButton, sysPanel, false);
                    btn.name = name;
                }
                btn.onClick.RemoveAllListeners();
                btn.onClick.AddListener(action);
                var lbl = btn.GetComponentInChildren<TMP_Text>(true);
                if (lbl != null) lbl.text = caption;
                return btn;
            }

            // Clean up legacy ESC battle-loading button if serialized or cached; entry now lives in Tactics hover submenu!
            var legacyBattleBtn = sysPanel.Find("BtnSysBattleLoadingStyle");
            if (legacyBattleBtn != null) Destroy(legacyBattleBtn.gameObject);

            var displayBtn = CloneSysButton("BtnSysDisplaySettings", "画面设置", () =>
            {
                SetSystemMenuOpen(false);
                displaySettingsModal?.Open();
                RefreshMovementLock();
            });

            var quitBtn = CloneSysButton("BtnSysQuitGame", "退出游戏", () => Application.Quit());

            var ordered = new List<Button> { sysResumeButton, displayBtn, sysSaveButton };
            if (sysDemoGrantButton != null) ordered.Add(sysDemoGrantButton);
            var demo = CloneSysButton("BtnSysPaperdoll", "解锁演示装扮/坐骑/奇奇", UnlockPaperdollDemo);
            var caption = demo.GetComponentInChildren<TMP_Text>(true);
            if (caption) { caption.enableAutoSizing = true; caption.fontSizeMin = 18; caption.fontSizeMax = 28; }
            ordered.Add(demo);
            if (sysSwitchSaveButton != null) ordered.Add(sysSwitchSaveButton);
            ordered.Add(quitBtn);

            float step = 76f;
            float panelH = 192f + ordered.Count * step;
            sysPanel.sizeDelta = new Vector2(560f, panelH);
            float startY = (ordered.Count - 1) * step * 0.5f - 22f;
            for (int i = 0; i < ordered.Count; i++)
            {
                if (ordered[i] != null && ordered[i].transform is RectTransform rt)
                {
                    rt.sizeDelta = new Vector2(400f, 64f);
                    rt.anchoredPosition = new Vector2(0f, startY - i * step);
                }
            }
        }

        void HandleMapChanged(WorldMapDef map)
        {
            if (currentMapNameText != null && map != null)
                currentMapNameText.text = map.Name;
            bool suppressBroadcast = worldLoopHost != null && worldLoopHost.SuppressSceneNameBroadcast;
            if (sceneNameBroadcast != null && map != null && !suppressBroadcast)
                sceneNameBroadcast.Play(map.Id);
            if (aresHallInteractRoot != null)
                aresHallInteractRoot.SetActive(map != null && string.Equals(map.Id, "ares_hall", StringComparison.Ordinal));
            bool atHospital = worldLoopHost == null && map?.Id == "pet_hospital";
            if (hospitalHealBannerRoot != null) hospitalHealBannerRoot.SetActive(atHospital);
            // Replaced by data-driven Scheme A doorway portals in WorldPortalLayer
            if (hospitalToPetCenterBtn != null) hospitalToPetCenterBtn.gameObject.SetActive(false);
            if (petCenterToHospitalBtn != null) petCenterToHospitalBtn.gameObject.SetActive(false);
            if (petCenterInteractRoot != null) petCenterInteractRoot.SetActive(map?.Id == "pet_center");
            if (starGodHallInteractRoot != null) starGodHallInteractRoot.SetActive(map?.Id == "stargod_hall");
        }

        void ToggleWorldMap()
        {
            if (mapOverlayController == null) return;
            CloseActivePhase2Panels();
            SetSystemMenuOpen(false);
            bool nextOpen = !mapOverlayController.IsOpen;
            mapOverlayController.SetOpen(nextOpen);
            RefreshMovementLock();
        }

        void SetSystemMenuOpen(bool open)
        {
            if (systemMenuRoot != null) systemMenuRoot.SetActive(open);
            RefreshMovementLock();
        }

        public void ShowModal(string title, string body)
        {
            if (modalRoot == null) return;
            if (modalTitleText != null) modalTitleText.text = title;
            if (modalBodyText != null) modalBodyText.text = body;
            modalRoot.transform.SetAsLastSibling();
            modalRoot.SetActive(true);
            RefreshMovementLock();
        }

        public void HideModal()
        {
            if (modalRoot != null) modalRoot.SetActive(false);
            RefreshMovementLock();
        }

        internal void RefreshMovementLock()
        {
            if (playerController == null) return;
            bool blocked = (worldLoopHost != null && (worldLoopHost.HasAnyOpenOverlay || worldLoopHost.IsSwimmingActive))
                        || (userCardPanel && userCardPanel.IsOpen)
                        || (displaySettingsModal != null && displaySettingsModal.IsOpen)
                        || (preBattlePrepModal != null && preBattlePrepModal.IsOpen)
                        || (modalRoot != null && modalRoot.activeSelf)
                        || (systemMenuRoot != null && systemMenuRoot.activeSelf)
                        || (mapOverlayController != null && mapOverlayController.IsOpen)
                        || (petBagPanel != null && petBagPanel.IsOpen)
                        || (petWarehousePanel != null && petWarehousePanel.IsOpen)
                        || (tacticsPanel != null && tacticsPanel.IsOpen)
                        || (talentReformPanel != null && talentReformPanel.IsOpen)
                        || (starHuntPanel != null && starHuntPanel.IsOpen)
                        || (rewardModal != null && rewardModal.IsOpen);
            if (blocked)
            {
                if (worldActions && worldActions.IsOpen) worldActions.Close();
                if (playerController.IsAimingMagic) playerController.CancelShootAimMode();
            }
            playerController.SetMovementLocked(blocked);
        }
    }
}
