using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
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

        [Header("Pet Hospital Scene Interaction")]
        [SerializeField] GameObject hospitalHealBannerRoot;
        [SerializeField] Button hospitalHealButton;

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
            if (hospitalHealBannerRoot != null) hospitalHealBannerRoot.SetActive(false);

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
                sysDemoGrantButton.onClick.AddListener(OnDemoGrantAndDamageClicked);

            if (hospitalHealButton != null)
                hospitalHealButton.onClick.AddListener(OnHospitalHealClicked);

            // Wire Phase 2 cross-panel links
            if (petBagPanel != null)
            {
                petBagPanel.OnClosed += RefreshMovementLock;
                petBagPanel.OnOpenWarehouseRequested += OpenPetWarehouse;
                petBagPanel.OnOpenTacticsRequested += OpenTactics;
            }
            if (petWarehousePanel != null)
            {
                petWarehousePanel.OnClosed += RefreshMovementLock;
                petWarehousePanel.OnOpenBagRequested += OpenPetBag;
            }
            if (tacticsPanel != null)
            {
                tacticsPanel.OnClosed += RefreshMovementLock;
                tacticsPanel.OnOpenBagRequested += OpenPetBag;
            }
            if (rewardModal != null)
            {
                rewardModal.OnClosed += RefreshMovementLock;
            }

            GameFlowManager.EnsureInstance().OnRewardsGranted += HandleRewardsGranted;

            if (featureButtons != null)
            {
                foreach (var entry in featureButtons)
                {
                    if (entry?.Button == null) continue;
                    string title = entry.FeatureTitle;
                    string msg = entry.LockedMessage;
                    if (string.Equals(title, "精灵", StringComparison.Ordinal) && petBagPanel != null)
                    {
                        entry.Button.onClick.AddListener(OpenPetBag);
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
                if (worldMapController.CurrentMap != null)
                    HandleMapChanged(worldMapController.CurrentMap);
            }
        }

        void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape)) return;

            if (rewardModal != null && rewardModal.IsOpen)
            {
                rewardModal.Close();
            }
            else if (modalRoot != null && modalRoot.activeSelf)
            {
                HideModal();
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

        void OnDestroy()
        {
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
            if (result != null && !result.AlreadyClaimed && result.Granted.Count > 0 && rewardModal != null)
                rewardModal.Show(result);
            RefreshMovementLock();
        }

        bool CloseActivePhase2Panels()
        {
            bool closedAny = false;
            if (petBagPanel != null && petBagPanel.IsOpen) { petBagPanel.Close(); closedAny = true; }
            if (petWarehousePanel != null && petWarehousePanel.IsOpen) { petWarehousePanel.Close(); closedAny = true; }
            if (tacticsPanel != null && tacticsPanel.IsOpen) { tacticsPanel.Close(); closedAny = true; }
            return closedAny;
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

        void CloseAuxiliaryOverlays()
        {
            SetSystemMenuOpen(false);
            if (mapOverlayController != null && mapOverlayController.IsOpen)
                mapOverlayController.SetOpen(false);
            if (petBagPanel != null && petBagPanel.IsOpen) petBagPanel.Close();
            if (petWarehousePanel != null && petWarehousePanel.IsOpen) petWarehousePanel.Close();
            if (tacticsPanel != null && tacticsPanel.IsOpen) tacticsPanel.Close();
        }

        void OnHospitalHealClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            int healed = flow.HealAllBagPetsAndSave();
            string line = healed > 0
                ? $"叮咚！精灵医院已免费为背包里 {healed} 只受伤精灵恢复满血啦！"
                : "背包里的所有精灵都生龙活虎、满血状态哦！";
            if (qiqiAssistant != null)
                qiqiAssistant.Say(line, "happy", 5.5f);
            else
                ShowModal("精灵医院", line);
        }

        void OnDemoGrantAndDamageClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            SetSystemMenuOpen(false);

            var entries = new List<RewardEntry>
            {
                RewardEntry.Currency(CurrencyIds.Gold, 5000, "金币"),
                RewardEntry.Pet(1001, 50, "诺亚"),
                RewardEntry.Pet(1002, 50, "修尔"),
                RewardEntry.Pet(1004, 50, "神盾阿瑞斯"),
                RewardEntry.Pet(1005, 50, "龙炎"),
                RewardEntry.Item("exp_fruit_large", 5, "大经验果"),
            };

            // Also simulate battle HP loss on the first Bag pet so the user can test Hospital / Bag Heal right away
            var bag = flow.ActiveSave.GetBagPets();
            if (bag.Count > 0)
            {
                var first = bag[0];
                int woundedHp = Math.Max(1, first.MaxHp / 3);
                flow.ActiveSave.SyncPostBattleHp(new Dictionary<string, int> { [first.InstanceId] = woundedHp });
            }

            flow.GrantRewards(entries, claimFlagId: null);
            if (qiqiAssistant != null)
                qiqiAssistant.Say("已发放测试体验包，并模拟了战后损血！快打开【精灵】【战术】或去【精灵医院】体验吧～", "happy", 6.5f);
        }

        void RefreshMusicVisual(bool muted)
        {
            if (musicToggleButton != null && musicToggleButton.targetGraphic != null)
                musicToggleButton.targetGraphic.color = muted ? new Color(0.5f, 0.5f, 0.5f, 0.65f) : Color.white;
        }

        void HandleMapChanged(WorldMapDef map)
        {
            if (currentMapNameText != null && map != null)
                currentMapNameText.text = map.Name;
            if (hospitalHealBannerRoot != null)
                hospitalHealBannerRoot.SetActive(map != null && string.Equals(map.Id, "pet_hospital", StringComparison.Ordinal));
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
            modalRoot.SetActive(true);
            RefreshMovementLock();
        }

        public void HideModal()
        {
            if (modalRoot != null) modalRoot.SetActive(false);
            RefreshMovementLock();
        }

        void RefreshMovementLock()
        {
            if (playerController == null) return;
            bool blocked = (modalRoot != null && modalRoot.activeSelf)
                        || (systemMenuRoot != null && systemMenuRoot.activeSelf)
                        || (mapOverlayController != null && mapOverlayController.IsOpen)
                        || (petBagPanel != null && petBagPanel.IsOpen)
                        || (petWarehousePanel != null && petWarehousePanel.IsOpen)
                        || (tacticsPanel != null && tacticsPanel.IsOpen)
                        || (rewardModal != null && rewardModal.IsOpen);
            playerController.SetMovementLocked(blocked);
        }
    }
}
