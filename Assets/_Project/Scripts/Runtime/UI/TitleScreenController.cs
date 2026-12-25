using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed class TitleScreenController : MonoBehaviour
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
        int chosenGender = 0;
        int chosenStarterId = ClassicStarterIds.XiaoBao;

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
            WorldBgmPlayer.EnsureInstance().PlayBgm("audio/bgm/bgm_home.mp3");
            if (createModalRoot != null) createModalRoot.SetActive(false);

            if (pedestals != null)
            {
                foreach (var p in pedestals)
                {
                    if (p?.SelectButton == null) continue;
                    int idx = p.SlotIndex;
                    p.SelectButton.onClick.AddListener(() => OnPedestalClicked(idx));
                }
            }

            if (starterOptions != null)
            {
                foreach (var opt in starterOptions)
                {
                    if (opt?.SelectButton == null) continue;
                    int uid = opt.UnitId;
                    opt.SelectButton.onClick.AddListener(() => SetStarter(uid));
                }
            }

            if (loginButton != null) loginButton.onClick.AddListener(OnLoginClicked);
            if (registerButton != null) registerButton.onClick.AddListener(OpenCreateForSelectedSlot);
            if (switchDeleteButton != null) switchDeleteButton.onClick.AddListener(OnDeleteSelectedSlot);

            if (pickBoyButton != null) pickBoyButton.onClick.AddListener(() => SetGender(0));
            if (pickGirlButton != null) pickGirlButton.onClick.AddListener(() => SetGender(1));
            if (confirmCreateButton != null) confirmCreateButton.onClick.AddListener(OnConfirmCreate);
            if (cancelCreateButton != null) cancelCreateButton.onClick.AddListener(() => SetCreateModal(false));

            RefreshAll();
        }

        void OnPedestalClicked(int slotIndex)
        {
            selectedSlot = slotIndex;
            RefreshAll();
            var existing = GameFlowManager.EnsureInstance().LoadSlot(slotIndex);
            if (existing == null)
                StartNewPrologueSlot(slotIndex);
        }

        void OnLoginClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            if (flow.LoadSlot(selectedSlot) != null)
                flow.EnterWorldWithSlot(selectedSlot);
            else
                StartNewPrologueSlot(selectedSlot);
        }

        void OpenCreateForSelectedSlot()
        {
            StartNewPrologueSlot(selectedSlot);
        }

        void StartNewPrologueSlot(int slotIndex)
        {
            SetCreateModal(false);
            GameFlowManager.EnsureInstance().EnterWorldWithNewSave(
                slotIndex, $"小奥奇{slotIndex}", 0, ClassicStarterIds.XiaoBao);
        }

        void OnDeleteSelectedSlot()
        {
            var flow = GameFlowManager.EnsureInstance();
            if (flow.LoadSlot(selectedSlot) != null)
            {
                flow.DeleteSlot(selectedSlot);
                RefreshAll();
            }
            else
            {
                OpenCreateForSelectedSlot();
            }
        }

        void SetGender(int gender)
        {
            chosenGender = gender;
            if (boyHighlight != null) boyHighlight.color = gender == 0 ? Color.white : new Color(0.65f, 0.7f, 0.8f, 0.65f);
            if (girlHighlight != null) girlHighlight.color = gender == 1 ? Color.white : new Color(0.65f, 0.7f, 0.8f, 0.65f);
        }

        void SetStarter(int unitId)
        {
            chosenStarterId = ClassicStarterIds.Normalize(unitId);
            if (starterOptions != null)
            {
                foreach (var opt in starterOptions)
                {
                    if (opt == null) continue;
                    bool sel = opt.UnitId == chosenStarterId;
                    if (opt.CardHighlight != null)
                        opt.CardHighlight.color = sel ? new Color(1f, 0.92f, 0.55f, 1f) : new Color(0.68f, 0.76f, 0.88f, 0.75f);
                    if (opt.PortraitImage != null)
                        opt.PortraitImage.color = sel ? Color.white : new Color(0.75f, 0.8f, 0.88f, 0.85f);
                }
            }

            if (starterHintText != null)
            {
                starterHintText.text = chosenStarterId switch
                {
                    ClassicStarterIds.XiaoBao => "初始伙伴：小爆（火系·利爪）—— 普攻热爪，超杀火球附带灼烧！",
                    ClassicStarterIds.XiaoKu => "初始伙伴：小酷（草系·平衡）—— 普攻草击提防，超杀冲击附带中毒！",
                    ClassicStarterIds.XiaoLan => "初始伙伴：小蓝（水系·射击）—— 普攻拍水提暴，超杀浪花附带冻伤！",
                    _ => "请选择你的初代初始伙伴"
                };
            }
        }

        void OnConfirmCreate()
        {
            string nick = nameInputField != null ? nameInputField.text : $"小奥奇{selectedSlot}";
            SetCreateModal(false);
            GameFlowManager.EnsureInstance().EnterWorldWithNewSave(selectedSlot, nick, chosenGender, chosenStarterId);
        }

        void SetCreateModal(bool visible)
        {
            if (createModalRoot != null) createModalRoot.SetActive(visible);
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
                    bool isSel = p.SlotIndex == selectedSlot;

                    if (p.PedestalHighlight != null)
                        p.PedestalHighlight.color = isSel ? Color.white : new Color(0.72f, 0.78f, 0.88f, 0.85f);

                    if (p.CharacterAvatar != null)
                    {
                        p.CharacterAvatar.sprite = (exists && data.Gender == 1) ? girlAvatarSprite : boyAvatarSprite;
                        p.CharacterAvatar.color = exists ? Color.white : new Color(0.3f, 0.45f, 0.65f, 0.55f);
                    }

                    if (p.NameText != null)
                        p.NameText.text = exists ? data.PlayerName : $"空存档位 {p.SlotIndex}";

                    if (p.InfoText != null)
                        p.InfoText.text = exists
                            ? $"{MapName(data.CurrentMapId)} · 精灵 {data.OwnedPets.Count} · 金币 {data.Gold}"
                            : "点击创建新角色";
                }
            }

            if (selectedSummaryText != null)
            {
                var cur = flow.LoadSlot(selectedSlot);
                selectedSummaryText.text = cur != null ? cur.PlayerName : $"新建存档{selectedSlot}";
            }
        }

        static string MapName(string mapId) => mapId switch
        {
            "aoqi_square" => "奥奇广场",
            "commercial_street" => "商业街",
            "stargod_hall" => "星神馆",
            "pet_hospital" => "精灵医院",
            "ares_hall" => "战神圣殿",
            "summon_sanctuary" => "召唤圣地",
            "starlight_avenue" => "星光大道",
            _ => mapId
        };
    }
}
