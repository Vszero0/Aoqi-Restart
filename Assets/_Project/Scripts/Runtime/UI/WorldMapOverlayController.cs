using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class WorldMapOverlayController : MonoBehaviour
    {
        [System.Serializable]
        public sealed class MapButtonBinding
        {
            public string MapId;
            public Button Button;
        }

        [Header("Official WorldMap Layers")]
        [SerializeField] GameObject overlayRoot;
        [SerializeField] GameObject areaNamesLayer;
        [SerializeField] Button closeButton;
        [SerializeField] Button toggleNamesButton;
        [SerializeField] TMP_Text currentLocationText;
        [SerializeField] MapButtonBinding[] mapButtons;

        [Header("Controllers")]
        [SerializeField] WorldMapController worldMapController;
        [SerializeField] MainHudController hudController;
        [SerializeField] WorldPlayerController playerController;

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        public void Configure(
            GameObject root,
            GameObject namesLayer,
            Button closeBtn,
            Button toggleBtn,
            TMP_Text locTxt,
            MapButtonBinding[] bindings,
            WorldMapController mapCtrl,
            MainHudController hudCtrl,
            WorldPlayerController playerCtrl)
        {
            overlayRoot = root;
            areaNamesLayer = namesLayer;
            closeButton = closeBtn;
            toggleNamesButton = toggleBtn;
            currentLocationText = locTxt;
            mapButtons = bindings;
            worldMapController = mapCtrl;
            hudController = hudCtrl;
            playerController = playerCtrl;
        }

        void Start()
        {
            if (overlayRoot != null) overlayRoot.SetActive(false);
            if (closeButton != null) closeButton.onClick.AddListener(() => SetOpen(false));
            if (toggleNamesButton != null) toggleNamesButton.onClick.AddListener(ToggleNames);

            if (mapButtons != null)
            {
                foreach (var b in mapButtons)
                {
                    if (b?.Button == null) continue;
                    string targetId = b.MapId;
                    b.Button.onClick.AddListener(() => OnMapClicked(targetId));
                }
            }
        }

        public void SetOpen(bool open)
        {
            if (overlayRoot == null) return;
            overlayRoot.SetActive(open);
            if (playerController != null)
                playerController.SetMovementLocked(open);

            if (open && currentLocationText != null && worldMapController?.CurrentMap != null)
                currentLocationText.text = $"当前位置：{worldMapController.CurrentMap.Name}";
        }

        void OnMapClicked(string mapId)
        {
            if (worldMapController == null) return;
            if (worldMapController.LoadMap(mapId))
                SetOpen(false);
        }

        void ToggleNames()
        {
            if (areaNamesLayer != null)
                areaNamesLayer.SetActive(!areaNamesLayer.activeSelf);
        }
    }
}
