using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed partial class TitleScreenController : MonoBehaviour
    {
        [System.Serializable]
        public sealed class SavePedestalRefs
        {
            public int SlotIndex;
            public Button SelectButton;
            public Image PedestalHighlight;
            public Image CharacterAvatar;
            public TMP_Text NameText;
            public TMP_Text InfoText;
        }

        [System.Serializable]
        public sealed class StarterOptionRefs
        {
            public int UnitId;
            public Button SelectButton;
            public Image CardHighlight;
            public Image PortraitImage;
            public TMP_Text NameLabel;
        }

        [Header("Save Pedestals (1..3)")]
        [SerializeField] SavePedestalRefs[] pedestals;
        [SerializeField] Sprite boyAvatarSprite;
        [SerializeField] Sprite girlAvatarSprite;

        [Header("Official Bottom Login Bar Buttons")]
        [SerializeField] Button loginButton;
        [SerializeField] Button registerButton;
        [SerializeField] Button switchDeleteButton;
        [SerializeField] TMP_Text selectedSummaryText;

        [Header("Create Character Modal")]
        [SerializeField] GameObject createModalRoot;
        [SerializeField] TMP_Text createModalTitle;
        [SerializeField] TMP_InputField nameInputField;
        [SerializeField] Button pickBoyButton;
        [SerializeField] Button pickGirlButton;
        [SerializeField] Image boyHighlight;
        [SerializeField] Image girlHighlight;
        [SerializeField] StarterOptionRefs[] starterOptions;
        [SerializeField] TMP_Text starterHintText;
        [SerializeField] Button confirmCreateButton;
        [SerializeField] Button cancelCreateButton;

        int selectedSlot = 1;
        int pendingDeleteSlot;
        Button cancelDelete;
        TMP_Text deleteMessage;

        public void Configure(
            SavePedestalRefs[] slotPedestals,
            Sprite boySp,
            Sprite girlSp,
            Button aqLoginBtn,
            Button regBtn,
            Button otherBtn,
            TMP_Text summaryTxt,
            GameObject modalRoot,
            TMP_Text modalTitle,
            TMP_InputField inputField,
            Button boyBtn,
            Button girlBtn,
            Image boyHl,
            Image girlHl,
            StarterOptionRefs[] starters,
            TMP_Text starterHint,
            Button confirmBtn,
            Button cancelBtn)
        {
            pedestals = slotPedestals;
            boyAvatarSprite = boySp;
            girlAvatarSprite = girlSp;
            loginButton = aqLoginBtn;
            registerButton = regBtn;
            switchDeleteButton = otherBtn;
            selectedSummaryText = summaryTxt;
            createModalRoot = modalRoot;
            createModalTitle = modalTitle;
            nameInputField = inputField;
            pickBoyButton = boyBtn;
            pickGirlButton = girlBtn;
            boyHighlight = boyHl;
            girlHighlight = girlHl;
            starterOptions = starters;
            starterHintText = starterHint;
            confirmCreateButton = confirmBtn;
            cancelCreateButton = cancelBtn;
        }

        void Start()
        {
            selectedSlot = GameFlowManager.EnsureInstance().GetLastPlayedSlotIndex();
            if (WorldBgmPlayer.Instance != null) WorldBgmPlayer.Instance.StopBgm();
            PrepareLoginLayout();
            PrepareDeleteDialog();

            if (pedestals != null)
            {
                foreach (var p in pedestals)
                {
                    if (p?.SelectButton == null) continue;
                    int idx = p.SlotIndex;
                    p.SelectButton.onClick.AddListener(() => OnPedestalClicked(idx));
                }
            }

            loginButton.onClick.AddListener(OnLoginClicked);
            registerButton.onClick.AddListener(ExitGame);
            switchDeleteButton.onClick.AddListener(RequestDelete);
            RefreshAll();
        }

        void OnPedestalClicked(int slotIndex)
        {
            if (pendingDeleteSlot != 0 || (displaySettingsModal != null && displaySettingsModal.IsOpen)) return;
            selectedSlot = slotIndex;
            RefreshAll();
        }

        void OnLoginClicked()
        {
            if (pendingDeleteSlot != 0 || (displaySettingsModal != null && displaySettingsModal.IsOpen)) return;
            var flow = GameFlowManager.EnsureInstance();
            if (flow.HasSlotFile(selectedSlot))
                flow.EnterWorldWithSlot(selectedSlot);
            else
                flow.EnterWorldWithNewSave(selectedSlot, $"小奥奇{selectedSlot}", 0, ClassicStarterIds.XiaoBao);
        }

        void ExitGame()
        {
            if (pendingDeleteSlot != 0 || (displaySettingsModal != null && displaySettingsModal.IsOpen)) return;
            Application.Quit();
        }

        void OpenDisplaySettings()
        {
            if (pendingDeleteSlot != 0 || displaySettingsModal == null) return;
            displaySettingsModal.Open();
        }

        void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape)) return;
            if (displaySettingsModal != null && displaySettingsModal.IsOpen)
                displaySettingsModal.Close();
            else if (pendingDeleteSlot != 0)
                CloseDelete(false);
        }

        void RequestDelete()
        {
            if (pendingDeleteSlot != 0 || (displaySettingsModal != null && displaySettingsModal.IsOpen)) return;
            var save = GameFlowManager.EnsureInstance().LoadSlot(selectedSlot);
            if (save == null) return;
            pendingDeleteSlot = selectedSlot;
            deleteMessage.text = $"确定要删除存档 {selectedSlot}「{save.PlayerName}」吗？";
            SetMenuEnabled(false);
            createModalRoot.SetActive(true);
            cancelDelete.Select();
        }

        void CloseDelete(bool confirm)
        {
            if (pendingDeleteSlot == 0) return;
            int slot = pendingDeleteSlot;
            pendingDeleteSlot = 0;
            createModalRoot.SetActive(false);
            SetMenuEnabled(true);
            if (confirm)
            {
                try { GameFlowManager.EnsureInstance().DeleteSlot(slot); }
                catch (System.IO.IOException e) { Debug.LogWarning(e.Message); }
                catch (System.UnauthorizedAccessException e) { Debug.LogWarning(e.Message); }
            }
            RefreshAll();
            if (switchDeleteButton.interactable) switchDeleteButton.Select();
            else UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        }

        void SetMenuEnabled(bool enabled)
        {
            foreach (var p in pedestals) p.SelectButton.interactable = enabled;
            loginButton.interactable = registerButton.interactable = switchDeleteButton.interactable = enabled;
            if (displaySettingsButton != null) displaySettingsButton.interactable = enabled;
        }

        void RefreshAll()
        {
            var flow = GameFlowManager.EnsureInstance();
            if (pedestals != null)
            {
                foreach (var p in pedestals)
                {
                    if (p == null) continue;
                    PlayerSaveProfile data = flow.LoadSlot(p.SlotIndex);
                    bool exists = data != null;
                    bool unreadable = !exists && flow.HasSlotFile(p.SlotIndex);
                    bool isSel = p.SlotIndex == selectedSlot;

                    if (p.PedestalHighlight != null)
                        p.PedestalHighlight.color = isSel ? Color.white : new Color(0.72f, 0.78f, 0.88f, 0.85f);

                    if (p.CharacterAvatar != null)
                    {
                        p.CharacterAvatar.sprite = (exists && data.Gender == 1) ? girlAvatarSprite : boyAvatarSprite;
                        p.CharacterAvatar.color = exists ? Color.white : new Color(0.3f, 0.45f, 0.65f, 0.55f);
                    }

                    if (p.NameText != null)
                        p.NameText.text = exists ? data.PlayerName : unreadable ? $"存档 {p.SlotIndex}" : $"空存档位 {p.SlotIndex}";

                    if (p.InfoText != null)
                        p.InfoText.text = exists
                            ? $"{MapName(data.CurrentMapId)} · 精灵 {data.OwnedPets.Count} · 金币 {data.Gold}"
                            : unreadable ? "存档读取失败" : "开启新的冒险";

                    if (!isSel) continue;
                    selectedSummaryText.text = exists ? data.PlayerName : unreadable ? "存档读取失败" : "新建存档";
                    loginButton.interactable = !unreadable;
                    switchDeleteButton.interactable = exists;
                    switchDeleteButton.GetComponent<CanvasGroup>().alpha = exists ? 1f : 0.45f;
                }
            }
        }

        static string MapName(string mapId) => mapId switch
        {
            "aoqi_square" => "奥奇广场",
            "commercial_street" => "商业街",
            "stargod_hall" => "星神馆",
            "pet_hospital" => "精灵医院",
            "pet_center" => "精灵中心",
            "ares_hall" => "战神圣殿",
            "summon_sanctuary" => "召唤圣地",
            "starlight_avenue" => "星光大道",
            "center" => "中心大道",
            "itemshop" => "道具店",
            "clothesshop" => "服装店",
            "bank" => "奥奇银行",
            "academy" => "奥奇学院",
            "formationcenter" => "战术教室",
            "library" => "图书馆",
            "bazaar" => "妙妙集市",
            "materialhouse" => "炼金工坊",
            "mijing" => "星神秘境",
            "windbellcrossing" => "风铃路口",
            "shengshouforest" => "圣兽森林",
            "fallingstargrass" => "流星草原",
            "area_destinystreet" => "命运长街",
            "area_galaxy" => "星神系",
            "area_icefirecity" => "冰火迷城",
            "area_cliff" => "雷霆大陆",
            "area_dragoncity" => "万里龙城",
            "area_sacredheaven" => "奇迹之地",
            "area_callmaster" => "召唤师大陆",
            "area_arena" => "竞技空间",
            "area_forest" => "清涧森林",
            "area_park" => "精灵乐园",
            "area_holyarea" => "灵界圣域",
            "area_spiritsworld" => "万灵世界",
            "area_yixingzhijie" => "异形之界",
            "area_skyend" => "天际尽头",
            "area_islands" => "宝石群岛",
            "area_valley" => "百慕大峡谷",
            "area_wonderfield" => "奇迹领域",
            "area_atlantis" => "亚特兰蒂斯",
            "area_xugoushenguo" => "虚构神国",
            "area_huanzhishiyuan" => "寰之始源",
            "area_oraclemountain" => "天启山麓",
            "area_bianjiezhidao" => "边界之岛",
            _ => "未知区域"
        };
    }
}
