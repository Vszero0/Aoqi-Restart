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

        [Header("Official ControlBar Active Controls")]
        [SerializeField] Button openMapButton;
        [SerializeField] TMP_Text currentMapNameText;
        [SerializeField] Button musicToggleButton;
        [SerializeField] FeatureButtonBinding[] featureButtons;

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

        void Start()
        {
            if (modalRoot != null) modalRoot.SetActive(false);
            if (systemMenuRoot != null) systemMenuRoot.SetActive(false);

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
                    ShowModal("存档成功", "当前所在地图与角色进度已保存到本地存档。");
                });

            if (sysSwitchSaveButton != null)
                sysSwitchSaveButton.onClick.AddListener(() => GameFlowManager.EnsureInstance().ReturnToTitle());

            if (featureButtons != null)
            {
                foreach (var entry in featureButtons)
                {
                    if (entry?.Button == null) continue;
                    string title = entry.FeatureTitle;
                    string msg = entry.LockedMessage;
                    entry.Button.onClick.AddListener(() => ShowModal(title, msg));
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

            if (modalRoot != null && modalRoot.activeSelf)
            {
                HideModal();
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
        }

        void ToggleWorldMap()
        {
            if (mapOverlayController == null) return;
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
                        || (mapOverlayController != null && mapOverlayController.IsOpen);
            playerController.SetMovementLocked(blocked);
        }
    }
}
