using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// 1:1 Official Flash Classic V1 Capsule Pet Warehouse ("精灵仓库" petwarehouse_resource.swf).
    /// Supports 3 warehouse tabs (精灵仓库 / 精英仓库 / 放生仓库), 6x2 (12/page) capsule PetBalls,
    /// 属性/职业/类型/等级 filters & real-time search, left ViewModule showcase (放入背包 / 设为精英 / 放生·取回 / 锻炼),
    /// and top-right 5-tab InfoModule (信息 / 能力 / 星神 / 潜能 / 资料) with official bitmap digits & icons.
    /// </summary>
    public sealed class PetWarehousePanelController : MonoBehaviour
    {
        public const int SlotsPerPage = 12;

        [System.Serializable]
        public sealed class WarehouseSlotRefs
        {
            public Button Button;
            public Image SlotBg;
            public Image AvatarImage;
            public TMP_Text LevelText;
            public Image EliteBadge;
            public Image SelectionRing;
        }

        [System.Serializable]
        public sealed class AbilityRowRefs
        {
            public Stat StatType;
            public TMP_Text ValueText;
            public TMP_Text StarBonusText;
            public Image[] TalentStars;
        }

        [System.Serializable]
        public sealed class InfoTabBinding
        {
            public int TabIndex; // 0=信息, 1=能力, 2=星神, 3=潜能, 4=资料
            public Button Button;
            public Image TabImage;
            public Sprite OnSprite;
            public Sprite OffSprite;
            public GameObject PageRoot;
        }

        [Serializable]
        public sealed class StateArt
        {
            public Image Target;
            public Sprite On, Off;
            public Rect Active, Idle;

            public void Show(bool active)
            {
                if (Target == null) return;
                Rect r = active ? Active : Idle;
                Target.sprite = active ? On : Off;
                Target.rectTransform.anchoredPosition = new Vector2(r.x, -r.y);
                Target.rectTransform.sizeDelta = r.size;
            }
        }

        [Serializable]
        public sealed class Picker
        {
            public GameObject Panel;
            public Button[] Options;
            public Image Indicator;
        }

        [Serializable]
        public sealed class WarehouseVisuals
        {
            public Rect Level, Power;
            public Sprite Gold, Empty;
            public StateArt[] Tabs;
            public StateArt Elite, Release;
            public Picker Elements, Roles;
            public Button Outside;
            public TMP_Text EmptyMessage, SuperSkill, StarStatus;
            public Image NormalCard, SuperCard, TipTag;
            public Sprite NormalMagic, NormalPhys;
            public RectTransform Tooltip;
            public TMP_Text TipTitle, TipDesc;
            public Sprite[] Tags;
            public Rect[] TagRects;
            public float StoryIndent;
            public ScrollRect Story;
        }

        [SerializeField] WarehouseVisuals visuals;
        bool hasSelection, noMatches;

        [Header("Root & Chrome")]
        [SerializeField] GameObject panelRoot;
        [SerializeField] Button closeButton;
        [SerializeField] TMP_Text toastText;
        [SerializeField] PetAssetCache assetCache;

        [Header("Left Showcase (ViewModule)")]
        [SerializeField] TMP_Text previewNameText;
        [SerializeField] Image previewPortraitImage;
        PetIdleAnimator idleAnimator;
        [SerializeField] Image previewElementImage;
        [SerializeField] Image previewRoleImage;
        [SerializeField] Button toBagButton;
        [SerializeField] Button eliteToggleButton;
        [SerializeField] Image eliteToggleImage;
        [SerializeField] Sprite eliteOnSprite;
        [SerializeField] Sprite eliteOffSprite;
        [SerializeField] Button releaseOrRestoreButton;
        [SerializeField] Image releaseOrRestoreImage;
        [SerializeField] Sprite releaseSprite;
        [SerializeField] Sprite restoreSprite;
        [SerializeField] Button trainButton;

        [Header("Top-Right InfoModule (5 Classic Tabs)")]
        [SerializeField] InfoTabBinding[] infoTabs;
        [SerializeField] Image[] levelDigitImages; // 3 digits
        [SerializeField] Sprite[] levelDigitSprites; // 0..9
        [SerializeField] Image[] powerDigitImages; // up to 10 digits
        [SerializeField] Sprite[] powerDigitSprites; // 0..9
        [SerializeField] Image giftCrestImage;
        [SerializeField] Sprite[] giftCrestSprites; // 1..5
        [SerializeField] TMP_Text infoGiftText;
        [SerializeField] TMP_Text infoStarPowerText;
        [SerializeField] RectTransform infoExpFillRect;
        [SerializeField] TMP_Text infoExpText;
        [SerializeField] TMP_Text infoSkillsText;
        [SerializeField] AbilityRowRefs[] abilityRows;
        [SerializeField] TMP_Text starGodCountText;
        [SerializeField] Button gotoStarGodButton;
        [SerializeField] TMP_Text detailDidText;
        [SerializeField] TMP_Text detailHeightText;
        [SerializeField] TMP_Text detailWeightText;
        [SerializeField] TMP_Text detailDistributeText;
        [SerializeField] TMP_Text detailHobbyText;
        [SerializeField] TMP_Text detailDescText;

        [Header("Official Icons")]
        [SerializeField] Sprite[] elementByEnum; // Frozen prefab covers indices 0..10.
        [SerializeField] Sprite[] roleByEnum;    // Frozen prefab covers indices 0..5.

        [Header("Bottom Capsule List (ListModule)")]
        [SerializeField] Button tabPetButton;
        [SerializeField] Button tabEliteButton;
        [SerializeField] Button tabReleaseButton;
        [SerializeField] Image tabPetImage;
        [SerializeField] Image tabEliteImage;
        [SerializeField] Image tabReleaseImage;
        [SerializeField] Sprite tabPetOnSprite;
        [SerializeField] Sprite tabPetOffSprite;
        [SerializeField] Sprite tabEliteOnSprite;
        [SerializeField] Sprite tabEliteOffSprite;
        [SerializeField] Sprite tabReleaseOnSprite;
        [SerializeField] Sprite tabReleaseOffSprite;
        [SerializeField] Button filterAttButton;
        [SerializeField] Button filterJobButton;
        [SerializeField] Button filterTypeButton;
        [SerializeField] Button sortLevelButton;
        [SerializeField] TMP_InputField searchInputField;
        [SerializeField] WarehouseSlotRefs[] capsuleSlots; // 12 (6x2)
        [SerializeField] Button prevPageButton;
        [SerializeField] Button nextPageButton;
        [SerializeField] TMP_Text pageText;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        public event Action OnClosed;
#pragma warning disable CS0067
        public event Action OnOpenBagRequested;
#pragma warning restore CS0067

        int activeWarehouseTab; // 0=精灵仓库, 1=精英仓库, 2=放生仓库
        int activeInfoTab;      // 0=信息, 1=能力, 2=星神, 3=潜能, 4=资料
        int currentPage;
        int roleFilterIdx;      // 0=全部, 1..6
        int elementFilterIdx;   // 0=全部, 1..11
        int typeFilterMode;     // 0=全部, 1=初代五王, 2=初代御三家, 3=BOSS克星
        int sortMode;           // 0=默认, 1=等级降序, 2=战力降序
        string selectedInstanceId;
        float toastExpireTime;
        readonly List<OwnedPetInstance> filteredList = new();
        Sprite bossRibbonSprite;
        Image[] slotBossRibbons;

        static readonly Role[] AllRoles = (Role[])Enum.GetValues(typeof(Role));
        static readonly Element[] AllElements = (Element[])Enum.GetValues(typeof(Element));

        public void ConfigureV1(
            GameObject root,
            Button closeBtn,
            TMP_Text toastTxt,
            PetAssetCache cache,
            TMP_Text nameTxt,
            Image portraitImg,
            Image elemImg,
            Image roleImg,
            Button toBagBtn,
            Button eliteBtn,
            Image eliteImg,
            Sprite eliteOn,
            Sprite eliteOff,
            Button relOrRestBtn,
            Image relOrRestImg,
            Sprite relSp,
            Sprite restSp,
            Button trainBtn,
            InfoTabBinding[] iTabs,
            Image[] lvDigits,
            Sprite[] lvSprites,
            Image[] powDigits,
            Sprite[] powSprites,
            Image giftCrestImg,
            Sprite[] giftCrests,
            TMP_Text giftTxt,
            TMP_Text starPowTxt,
            RectTransform expFillRt,
            TMP_Text expTxt,
            TMP_Text skillsTxt,
            AbilityRowRefs[] abRows,
            TMP_Text sgCountTxt,
            Button sgGoBtn,
            TMP_Text dDid,
            TMP_Text dH,
            TMP_Text dW,
            TMP_Text dDist,
            TMP_Text dHobby,
            TMP_Text dDesc,
            Sprite[] elems,
            Sprite[] roles,
            Button tPetBtn, Button tEliteBtn, Button tRelBtn,
            Image tPetImg, Image tEliteImg, Image tRelImg,
            Sprite tPetOn, Sprite tPetOff,
            Sprite tEliteOn, Sprite tEliteOff,
            Sprite tRelOn, Sprite tRelOff,
            Button fAttBtn, Button fJobBtn, Button fTypeBtn, Button sLvBtn,
            TMP_InputField searchInput,
            WarehouseSlotRefs[] slots12,
            Button prevBtn, Button nextBtn, TMP_Text pgTxt, WarehouseVisuals art)
        {
            visuals = art;
            panelRoot = root;
            closeButton = closeBtn;
            toastText = toastTxt;
            assetCache = cache;
            previewNameText = nameTxt;
            previewPortraitImage = portraitImg;
            previewElementImage = elemImg;
            previewRoleImage = roleImg;
            toBagButton = toBagBtn;
            eliteToggleButton = eliteBtn;
            eliteToggleImage = eliteImg;
            eliteOnSprite = eliteOn;
            eliteOffSprite = eliteOff;
            releaseOrRestoreButton = relOrRestBtn;
            releaseOrRestoreImage = relOrRestImg;
            releaseSprite = relSp;
            restoreSprite = restSp;
            trainButton = trainBtn;
            infoTabs = iTabs;
            levelDigitImages = lvDigits;
            levelDigitSprites = lvSprites;
            powerDigitImages = powDigits;
            powerDigitSprites = powSprites;
            giftCrestImage = giftCrestImg;
            giftCrestSprites = giftCrests;
            infoGiftText = giftTxt;
            infoStarPowerText = starPowTxt;
            infoExpFillRect = expFillRt;
            infoExpText = expTxt;
            infoSkillsText = skillsTxt;
            abilityRows = abRows;
            starGodCountText = sgCountTxt;
            gotoStarGodButton = sgGoBtn;
            detailDidText = dDid;
            detailHeightText = dH;
            detailWeightText = dW;
            detailDistributeText = dDist;
            detailHobbyText = dHobby;
            detailDescText = dDesc;
            elementByEnum = elems;
            roleByEnum = roles;
            tabPetButton = tPetBtn;
            tabEliteButton = tEliteBtn;
            tabReleaseButton = tRelBtn;
            tabPetImage = tPetImg;
            tabEliteImage = tEliteImg;
            tabReleaseImage = tRelImg;
            tabPetOnSprite = tPetOn;
            tabPetOffSprite = tPetOff;
            tabEliteOnSprite = tEliteOn;
            tabEliteOffSprite = tEliteOff;
            tabReleaseOnSprite = tRelOn;
            tabReleaseOffSprite = tRelOff;
            filterAttButton = fAttBtn;
            filterJobButton = fJobBtn;
            filterTypeButton = fTypeBtn;
            sortLevelButton = sLvBtn;
            searchInputField = searchInput;
            capsuleSlots = slots12;
            prevPageButton = prevBtn;
            nextPageButton = nextBtn;
            pageText = pgTxt;
        }

        bool isBound;

        void Awake()
        {
            EnsureBound();
        }

        void EnsureBound()
        {
            if (isBound || panelRoot == null) return;
            isBound = true;
            BindHover(visuals?.NormalCard, false);
            BindHover(visuals?.SuperCard, true);

            if (closeButton != null) closeButton.onClick.AddListener(Close);

            if (tabPetButton != null) tabPetButton.onClick.AddListener(() => SwitchWarehouseTab(0));
            if (tabEliteButton != null) tabEliteButton.onClick.AddListener(() => SwitchWarehouseTab(1));
            if (tabReleaseButton != null) tabReleaseButton.onClick.AddListener(() => SwitchWarehouseTab(2));

            if (visuals?.Outside != null)
            {
                visuals.Outside.onClick.AddListener(HidePickers);
                BindPicker(visuals.Elements, filterAttButton, true);
                BindPicker(visuals.Roles, filterJobButton, false);
            }
            if (filterTypeButton != null) filterTypeButton.onClick.AddListener(CycleTypeFilter);
            if (sortLevelButton != null) sortLevelButton.onClick.AddListener(CycleSortMode);

            if (prevPageButton != null) prevPageButton.onClick.AddListener(() => ChangePage(-1));
            if (nextPageButton != null) nextPageButton.onClick.AddListener(() => ChangePage(1));
            if (searchInputField != null) searchInputField.onValueChanged.AddListener(_ => { currentPage = 0; Refresh(); });

            if (toBagButton != null) toBagButton.onClick.AddListener(OnMoveToBag);
            if (eliteToggleButton != null) eliteToggleButton.onClick.AddListener(OnToggleElite);
            if (releaseOrRestoreButton != null) releaseOrRestoreButton.onClick.AddListener(OnReleaseOrRestoreClicked);
            if (trainButton != null) trainButton.onClick.AddListener(() => ShowToast("精灵锻炼暂未开放。"));
            if (gotoStarGodButton != null) gotoStarGodButton.onClick.AddListener(() => ShowToast("星神猎取与装配暂未开放。"));

            if (infoTabs != null)
            {
                foreach (var tab in infoTabs)
                {
                    if (tab?.Button == null) continue;
                    int idx = tab.TabIndex;
                    tab.Button.onClick.AddListener(() => SwitchInfoTab(idx));
                }
            }

            if (capsuleSlots != null)
            {
                for (int i = 0; i < capsuleSlots.Length; i++)
                {
                    int localIndex = i;
                    if (capsuleSlots[i]?.Button != null)
                        capsuleSlots[i].Button.onClick.AddListener(() => OnSlotClicked(localIndex));
                }
            }

            EnsureBossRibbonOverlay();
        }

        void EnsureBossRibbonOverlay()
        {
            if (assetCache != null)
                bossRibbonSprite = assetCache.LoadExternalSprite("ui/tactics/badge_boss_ribbon.png");
            if (slotBossRibbons != null || capsuleSlots == null) return;
            slotBossRibbons = new Image[capsuleSlots.Length];
            for (int i = 0; i < capsuleSlots.Length; i++)
            {
                var bg = capsuleSlots[i]?.SlotBg;
                if (bg == null) continue;
                var existing = bg.transform.Find("BossKillerRibbon");
                Image img;
                if (existing != null)
                {
                    img = existing.GetComponent<Image>();
                }
                else
                {
                    var go = new GameObject("BossKillerRibbon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    go.transform.SetParent(bg.transform, false);
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
                    rt.anchoredPosition = new Vector2(4f, 4f);
                    rt.sizeDelta = new Vector2(76f, 65f);
                    img = go.GetComponent<Image>();
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    if (capsuleSlots[i].SelectionRing != null)
                        go.transform.SetSiblingIndex(capsuleSlots[i].SelectionRing.transform.GetSiblingIndex());
                }
                if (img != null)
                {
                    img.sprite = bossRibbonSprite;
                    img.gameObject.SetActive(false);
                }
                slotBossRibbons[i] = img;
            }
        }

        GameObject ToastContainer => (toastText != null && toastText.transform.parent != null && toastText.transform.parent.name == "ToastBanner")
            ? toastText.transform.parent.gameObject
            : toastText != null ? toastText.gameObject : null;

        void Update()
        {
            if (activeInfoTab == 3 && infoTabs != null &&
                !infoTabs.Any(t => t != null && t.TabIndex == 3 && t.Button != null && t.PageRoot != null))
                SwitchInfoTab(0);
            if (filterTypeButton == null && typeFilterMode != 0)
            {
                typeFilterMode = 0;
                Refresh();
            }
            var container = ToastContainer;
            if (container != null && container.activeSelf && Time.unscaledTime > toastExpireTime)
                container.SetActive(false);
        }

        public void Open(int initialTab = 0)
        {
            if (panelRoot == null) return;
            EnsureBound();
            HidePickers();
            if (ToastContainer != null) ToastContainer.SetActive(false);
            activeWarehouseTab = Mathf.Clamp(initialTab, 0, 2);
            activeInfoTab = 0;
            currentPage = 0;
            panelRoot.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            CloseSilent();
            OnClosed?.Invoke();
        }

        void CloseSilent()
        {
            if (idleAnimator != null) idleAnimator.StopAndClear(previewPortraitImage);
            HideSkillTooltip();
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        void SwitchWarehouseTab(int tab)
        {
            HideSkillTooltip();
            activeWarehouseTab = Mathf.Clamp(tab, 0, 2);
            currentPage = 0;
            selectedInstanceId = null;
            Refresh();
        }

        void SwitchInfoTab(int idx)
        {
            HideSkillTooltip();
            activeInfoTab = idx;
            RefreshInfoTabsOnly();
        }

        void ChangePage(int delta)
        {
            int maxPages = Math.Max(1, (filteredList.Count + SlotsPerPage - 1) / SlotsPerPage);
            currentPage = Mathf.Clamp(currentPage + delta, 0, maxPages - 1);
            Refresh();
        }

        void HidePickers()
        {
            if (visuals?.Outside == null) return;
            visuals.Outside.gameObject.SetActive(false);
            visuals.Elements.Panel.SetActive(false);
            visuals.Roles.Panel.SetActive(false);
        }

        Sprite ElementIcon(Element element) =>
            elementByEnum != null && (uint)element < elementByEnum.Length && elementByEnum[(int)element] != null
                ? elementByEnum[(int)element] : assetCache?.GetElementIcon(element);

        Sprite RoleIcon(Role role) =>
            roleByEnum != null && (uint)role < roleByEnum.Length && roleByEnum[(int)role] != null
                ? roleByEnum[(int)role] : assetCache?.GetRoleIcon(role);

        void BindPicker(Picker picker, Button trigger, bool element)
        {
            trigger.onClick.AddListener(() =>
            {
                bool open = !picker.Panel.activeSelf;
                HidePickers();
                visuals.Outside.gameObject.SetActive(open);
                picker.Panel.SetActive(open);
            });
            for (int i = 0; i < picker.Options.Length; i++)
            {
                int index = i;
                picker.Options[i].onClick.AddListener(() =>
                {
                    if (element) elementFilterIdx = index;
                    else roleFilterIdx = index;
                    picker.Indicator.enabled = index > 0;
                    if (index > 0)
                        picker.Indicator.sprite = element ? ElementIcon(AllElements[index - 1]) : RoleIcon(AllRoles[index - 1]);
                    HidePickers();
                    currentPage = 0;
                    Refresh();
                });
            }
        }

        void CycleTypeFilter()
        {
            typeFilterMode = (typeFilterMode + 1) % 4;
            currentPage = 0;
            Refresh();
            string lbl = typeFilterMode switch
            {
                1 => "初代五王",
                2 => "初代御三家",
                3 => "BOSS克星",
                _ => "全部精灵"
            };
            ShowToast($"类型筛选：{lbl}");
        }

        void CycleSortMode()
        {
            sortMode = (sortMode + 1) % 3;
            currentPage = 0;
            Refresh();
            string lbl = sortMode == 0 ? "默认入库顺序" : sortMode == 1 ? "等级降序" : "战斗力降序";
            ShowToast($"仓库排序：{lbl}");
        }

        void OnSlotClicked(int localIndex)
        {
            HideSkillTooltip();
            int idx = currentPage * SlotsPerPage + localIndex;
            if (idx < 0 || idx >= filteredList.Count) return;
            selectedInstanceId = filteredList[idx].InstanceId;
            Refresh();
        }

        void OnToggleElite()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = save?.FindPet(selectedInstanceId);
            if (pet == null || pet.StorageZone == PetStorageZone.Released) return;
            save.SetPetElite(pet.InstanceId, !pet.IsElite);
            flow.SaveActive();
            Refresh();
            ShowToast(pet.IsElite
                ? $"【{PetAssetCache.GetPetName(pet)}】已加入精英仓库！"
                : $"【{PetAssetCache.GetPetName(pet)}】已取消精英标记。");
        }

        void OnReleaseOrRestoreClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = save?.FindPet(selectedInstanceId);
            if (pet == null) return;
            string name = PetAssetCache.GetPetName(pet);

            if (activeWarehouseTab == 2 || pet.StorageZone == PetStorageZone.Released)
            {
                if (save.RestoreReleasedPet(pet.InstanceId))
                {
                    flow.SaveActive();
                    selectedInstanceId = null;
                    Refresh();
                    ShowToast($"已取回【{name}】，精灵已放回【精灵仓库】！");
                }
                return;
            }

            if (pet.IsElite)
            {
                ShowToast($"【{name}】已设为精英，请先点击【取消精英】再放生。");
                return;
            }

            if (save.ReleasePet(pet.InstanceId))
            {
                flow.SaveActive();
                selectedInstanceId = null;
                Refresh();
                ShowToast($"已将【{name}】放生至放生仓库（图鉴记录永久保留，随时可取回）。");
            }
        }

        void OnMoveToBag()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = save?.FindPet(selectedInstanceId);
            if (pet == null || pet.StorageZone != PetStorageZone.Warehouse) return;

            string name = PetAssetCache.GetPetName(pet);
            bool isBoss = ClassicBossKillerIds.IsBossKiller(pet.UnitId, flow.FullUnitCatalog);
            if (save.MovePetToBag(pet.InstanceId))
            {
                flow.SaveActive();
                selectedInstanceId = null;
                Refresh();
                ShowToast(isBoss
                    ? $"已将【{name}】放入BOSS克星专属背包！（{save.GetBossBagPets().Count}/{save.BossBagCapacity}）"
                    : $"已将【{name}】放入精灵背包！（背包 {save.GetBagPets().Count}/{save.BagCapacity}）");
            }
            else
            {
                ShowToast(isBoss
                    ? $"BOSS克星背包已满（{save.GetBossBagPets().Count}/{save.BossBagCapacity}），请先在背包中将精灵入库！"
                    : $"精灵背包已满（{save.GetBagPets().Count}/{save.BagCapacity}），请先在背包中将精灵入库！");
            }
        }

        public void Refresh()
        {
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            var save = flow.ActiveSave;

            // 1. Bottom 3 Warehouse Tab visuals
            if (visuals?.Tabs?.Length == 8)
            {
                for (int i = 0; i < 3; i++) visuals.Tabs[5 + i].Show(activeWarehouseTab == i);
            }
            else
            {
                ApplyTabVisual(tabPetImage, activeWarehouseTab == 0, tabPetOnSprite, tabPetOffSprite);
                ApplyTabVisual(tabEliteImage, activeWarehouseTab == 1, tabEliteOnSprite, tabEliteOffSprite);
                ApplyTabVisual(tabReleaseImage, activeWarehouseTab == 2, tabReleaseOnSprite, tabReleaseOffSprite);
            }

            // 2. Build filtered & sorted source list
            var source = activeWarehouseTab switch
            {
                0 => save.GetWarehousePets(eliteOnly: false),
                1 => save.GetWarehousePets(eliteOnly: true),
                _ => save.GetReleasedPets()
            };

            filteredList.Clear();
            string query = searchInputField != null ? searchInputField.text?.Trim() : "";
            foreach (var pet in source)
            {
                var tpl = PetAssetCache.GetTemplate(pet.UnitId);
                if (roleFilterIdx > 0 && (tpl == null || tpl.Role != AllRoles[roleFilterIdx - 1]))
                    continue;
                if (elementFilterIdx > 0 && (tpl == null || tpl.Element != AllElements[elementFilterIdx - 1]))
                    continue;
                if (typeFilterMode == 1 && !(pet.UnitId >= 1001 && pet.UnitId <= 1005))
                    continue;
                if (typeFilterMode == 2 && !ClassicStarterIds.IsValid(pet.UnitId))
                    continue;
                if (typeFilterMode == 3 && !ClassicBossKillerIds.IsBossKiller(pet.UnitId, flow.FullUnitCatalog))
                    continue;
                if (!string.IsNullOrEmpty(query))
                {
                    string pname = PetAssetCache.GetPetName(pet);
                    if (pname.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        !pet.UnitId.ToString().Contains(query))
                        continue;
                }
                filteredList.Add(pet);
            }

            if (sortMode == 1)
                filteredList.Sort((a, b) => b.Level.CompareTo(a.Level));
            else if (sortMode == 2)
                filteredList.Sort((a, b) => PetAssetCache.ComputeCombatPower(b).CompareTo(PetAssetCache.ComputeCombatPower(a)));

            int totalPages = Math.Max(1, (filteredList.Count + SlotsPerPage - 1) / SlotsPerPage);
            currentPage = Mathf.Clamp(currentPage, 0, totalPages - 1);
            int start = currentPage * SlotsPerPage;
            int selected = filteredList.FindIndex(p => p.InstanceId == selectedInstanceId);
            if (selected < start || selected >= start + SlotsPerPage) selected = start;
            var selectedPet = selected < filteredList.Count ? filteredList[selected] : null;
            selectedInstanceId = selectedPet?.InstanceId;
            if (prevPageButton != null) prevPageButton.interactable = currentPage > 0;
            if (nextPageButton != null) nextPageButton.interactable = currentPage + 1 < totalPages;
            noMatches = selectedPet == null && source.Count > 0;
            if (visuals?.EmptyMessage != null)
            {
                visuals.EmptyMessage.gameObject.SetActive(selectedPet == null);
                visuals.EmptyMessage.text = noMatches ? "没有匹配的精灵，请调整筛选或搜索条件" :
                    activeWarehouseTab == 1 ? "在精灵仓库中选择精灵并设为精英" :
                    activeWarehouseTab == 2 ? "放生的精灵可在这里取回" : "可在精灵背包中选择精灵入库";
            }
            if (pageText != null) pageText.text = $"{currentPage + 1}/{totalPages}";

            // 3. Render 12 capsule PetBalls (6x2)
            if (capsuleSlots != null)
            {
                for (int i = 0; i < capsuleSlots.Length; i++)
                {
                    var s = capsuleSlots[i];
                    if (s == null) continue;
                    int idx = currentPage * SlotsPerPage + i;
                    bool hasPet = idx < filteredList.Count;
                    if (hasPet)
                    {
                        var pet = filteredList[idx];
                        bool isSel = selectedPet != null && string.Equals(pet.InstanceId, selectedPet.InstanceId, StringComparison.Ordinal);
                        if (s.AvatarImage != null)
                        {
                            var av = assetCache != null ? assetCache.GetAvatar(pet.UnitId) : null;
                            s.AvatarImage.sprite = av;
                            s.AvatarImage.enabled = av != null;
                        }
                        if (s.LevelText != null) s.LevelText.text = $"lv:{pet.Level}";
                        if (s.EliteBadge != null) s.EliteBadge.enabled = pet.IsElite;
                        if (s.SelectionRing != null) s.SelectionRing.enabled = isSel;
                        if (s.Button != null) s.Button.interactable = true;
                        var ribbon = slotBossRibbons != null && i < slotBossRibbons.Length ? slotBossRibbons[i] : null;
                        if (ribbon != null)
                        {
                            bool showRibbon = bossRibbonSprite != null && ClassicBossKillerIds.IsBossKiller(pet.UnitId, flow.FullUnitCatalog);
                            if (showRibbon) ribbon.sprite = bossRibbonSprite;
                            ribbon.gameObject.SetActive(showRibbon);
                        }
                    }
                    else
                    {
                        if (s.AvatarImage != null) s.AvatarImage.enabled = false;
                        if (s.LevelText != null) s.LevelText.text = "";
                        if (s.EliteBadge != null) s.EliteBadge.enabled = false;
                        if (s.SelectionRing != null) s.SelectionRing.enabled = false;
                        if (s.Button != null) s.Button.interactable = false;
                        var ribbon = slotBossRibbons != null && i < slotBossRibbons.Length ? slotBossRibbons[i] : null;
                        if (ribbon != null) ribbon.gameObject.SetActive(false);
                    }
                }
            }

            // 4. Render Left ViewModule & Top-Right InfoModule
            RenderShowcaseAndInfo(selectedPet, activeWarehouseTab == 2);
            RefreshInfoTabsOnly();
        }

        void RefreshInfoTabsOnly()
        {
            if (infoTabs == null) return;
            // If current active tab was deleted in Hierarchy (e.g. optional 潜能), fall back to 0 (信息)
            bool foundActive = infoTabs.Any(t => t != null && t.Button != null && t.PageRoot != null && t.TabIndex == activeInfoTab);
            if (!foundActive) activeInfoTab = 0;

            foreach (var tab in infoTabs)
            {
                if (tab == null) continue;
                bool isCur = tab.TabIndex == activeInfoTab;
                if (visuals?.Tabs?.Length == 8) visuals.Tabs[tab.TabIndex].Show(isCur);
                else if (tab.TabImage != null) tab.TabImage.sprite = isCur ? tab.OnSprite : tab.OffSprite;
                if (tab.PageRoot != null)
                    tab.PageRoot.SetActive(isCur && hasSelection);
            }
        }

        void RenderShowcaseAndInfo(OwnedPetInstance pet, bool isReleasedTab)
        {
            HideSkillTooltip();
            hasSelection = pet != null;
            if (toBagButton != null) toBagButton.gameObject.SetActive(hasSelection && !isReleasedTab);
            if (eliteToggleButton != null) eliteToggleButton.gameObject.SetActive(hasSelection && !isReleasedTab);
            if (trainButton != null) trainButton.gameObject.SetActive(hasSelection && !isReleasedTab);
            if (releaseOrRestoreButton != null) releaseOrRestoreButton.gameObject.SetActive(hasSelection);
            if (visuals?.Tabs?.Length == 8)
            {
                visuals.Elite.Show(hasSelection && pet.IsElite);
                visuals.Release.Show(isReleasedTab);
            }
            else
            {
                ApplyTabVisual(eliteToggleImage, hasSelection && pet.IsElite, eliteOnSprite, eliteOffSprite);
                ApplyTabVisual(releaseOrRestoreImage, isReleasedTab, restoreSprite, releaseSprite);
            }
            if (!hasSelection)
            {
                if (previewNameText != null)
                    previewNameText.text = noMatches
                        ? "没有匹配的精灵" : activeWarehouseTab == 1 ? "精英仓库为空" :
                          activeWarehouseTab == 2 ? "放生仓库为空" : "精灵仓库为空";
                if (idleAnimator != null) idleAnimator.StopAndClear(previewPortraitImage);
                else if (previewPortraitImage != null) previewPortraitImage.enabled = false;
                if (previewElementImage != null) previewElementImage.enabled = false;
                if (previewRoleImage != null) previewRoleImage.enabled = false;
                return;
            }

            var tpl = PetAssetCache.GetTemplate(pet.UnitId);
            string name = PetAssetCache.GetPetName(pet);
            var snapshot = PetAssetCache.Snapshot(pet);
            int power = snapshot.TotalPower;

            if (previewNameText != null) previewNameText.text = name;
            if (previewPortraitImage != null)
            {
                if (idleAnimator == null) idleAnimator = previewPortraitImage.gameObject.AddComponent<PetIdleAnimator>();
                // Offset the seal center slightly left so even asymmetric frames clear Release at x=729.
                idleAnimator.Play(previewPortraitImage, assetCache, pet.UnitId, new Vector2(590f, -455f), 1.5f, 196f, 256f);
            }
            if (previewElementImage != null)
            {
                Sprite elSp = tpl == null ? null : ElementIcon(tpl.Element);
                previewElementImage.sprite = elSp;
                previewElementImage.enabled = elSp != null;
            }
            if (previewRoleImage != null)
            {
                Sprite rSp = tpl == null ? null : RoleIcon(tpl.Role);
                previewRoleImage.sprite = rSp;
                previewRoleImage.enabled = rSp != null;
            }

            // Tab 0: 信息
            RenderProportionalBitmapNumber(levelDigitImages, levelDigitSprites, pet.Level, visuals?.Tabs?.Length == 8 ? visuals.Level : new Rect(1000,266,96,47));
            RenderProportionalBitmapNumber(powerDigitImages, powerDigitSprites, power, visuals?.Tabs?.Length == 8 ? visuals.Power : new Rect(1204,401,192,45));
            int crestIdx = Math.Max(0, snapshot.TalentTierIndex - 1);
            if (giftCrestImage != null && giftCrestSprites != null && crestIdx < giftCrestSprites.Length)
            {
                giftCrestImage.sprite = giftCrestSprites[crestIdx];
                giftCrestImage.enabled = giftCrestSprites[crestIdx] != null;
            }
            if (infoGiftText != null) infoGiftText.text = snapshot.TalentTier;
            int sgCount = snapshot.StarGodCount;
            if (infoStarPowerText != null) infoStarPowerText.text = snapshot.StarGodPower.ToString();
            var cfg = GameFlowManager.Instance?.ProgressionConfig;
            var progress = PetProgressDisplay.Calculate(cfg, pet);
            if (infoExpFillRect != null)
            {
                float ratio = progress.Experience;
                var fill = infoExpFillRect.GetComponent<Image>();
                if (fill != null && fill.type == Image.Type.Filled) fill.fillAmount = ratio;
                else infoExpFillRect.anchorMax = new Vector2(ratio, 1f);
            }
            if (infoExpText != null) infoExpText.text = progress.Text;
            normalSkill = ClassicSkillBook.Describe(tpl,false);
            superSkill = ClassicSkillBook.Describe(tpl,true);
            if (infoSkillsText != null) infoSkillsText.text = normalSkill?.Name ?? "";
            if (visuals?.SuperSkill != null) visuals.SuperSkill.text = superSkill?.Name ?? "";
            if (visuals?.NormalCard != null)
                visuals.NormalCard.sprite = NormalIsMagic ? visuals.NormalMagic : visuals.NormalPhys;

            if (abilityRows != null)
            {
                foreach (var row in abilityRows)
                {
                    if (row == null) continue;
                    int index = (int)row.StatType;
                    if (row.ValueText != null) row.ValueText.text = tpl == null ? "—" : snapshot.FinalStats[index].ToString();
                    if (row.StarBonusText != null) row.StarBonusText.text = "+" + snapshot.StarGodBonusStats[index];
                    if (row.TalentStars != null && visuals != null)
                        for (int i = 0; i < row.TalentStars.Length; i++)
                            if (row.TalentStars[i] != null)
                                row.TalentStars[i].sprite = i < snapshot.TalentStars[index] ? visuals.Gold : visuals.Empty;
                }
            }

            // Tab 2: 星神
            if (starGodCountText != null) starGodCountText.text = $"{sgCount}/5";

            if (visuals?.StarStatus != null) visuals.StarStatus.text = sgCount == 0 ? "未装备" : "已装备";

            var bio = PetAssetCache.GetPetBio(pet.UnitId, tpl?.OfficialPetId ?? 0);
            if (detailDidText != null) detailDidText.text = $"#{bio?.OfficialPetId ?? tpl?.OfficialPetId ?? pet.UnitId}";
            if (detailHeightText != null) detailHeightText.text = bio?.Height ?? "";
            if (detailWeightText != null) detailWeightText.text = bio?.Weight ?? "";
            if (detailDistributeText != null) detailDistributeText.text = bio?.BirthPlace ?? "";
            if (detailHobbyText != null) detailHobbyText.text = bio?.Favour ?? "";
            if (detailDescText != null)
            {
                // A one-time TMP position preserves Flash's first-line indent across font metrics.
                detailDescText.text = string.IsNullOrEmpty(bio?.Desc) ? "" :
                    $"<line-height=24px><pos={Mathf.RoundToInt(visuals?.StoryIndent ?? 134)}px>{bio.Desc}";
                if (visuals?.Story != null)
                {
                    var content = visuals.Story.content;
                    content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                        detailDescText.GetPreferredValues(detailDescText.text, visuals.Story.viewport.sizeDelta.x, Mathf.Infinity).y + 16f);
                    content.anchoredPosition = Vector2.zero;
                    visuals.Story.StopMovement();
                }
            }
        }

        static string SkillLore(Skill skill) => string.IsNullOrWhiteSpace(skill.LoreDescription)
            ? SkillEffect(skill) : skill.LoreDescription;

        Skill normalSkill, superSkill;
        bool NormalIsMagic => normalSkill?.Effects != null && normalSkill.Effects.Count > 0 &&
            normalSkill.Effects[0].Channel == Channel.Magic;

        void BindHover(Image card, bool super)
        {
            if (card == null) return;
            var trigger = card.GetComponent<SkillHoverTrigger>() ?? card.gameObject.AddComponent<SkillHoverTrigger>();
            trigger.Enter = () => ShowSkillTooltip(card.rectTransform, super);
            trigger.Exit = HideSkillTooltip;
        }

        void HideSkillTooltip()
        {
            if (visuals?.Tooltip != null) visuals.Tooltip.gameObject.SetActive(false);
        }

        void ShowSkillTooltip(RectTransform card, bool super)
        {
            var skill = super ? superSkill : normalSkill;
            if (skill == null || card == null || visuals?.Tooltip == null || visuals.TipTitle == null || visuals.TipDesc == null) return;
            var tip = visuals.Tooltip;
            int index = super ? 2 : NormalIsMagic ? 1 : 0;
            Rect tag = new Rect(447f, -9f, 80f, 78f);
            if (visuals.TipTag != null && visuals.Tags != null && visuals.TagRects != null &&
                index < visuals.Tags.Length && index < visuals.TagRects.Length)
            {
                tag = visuals.TagRects[index];
                visuals.TipTag.sprite = visuals.Tags[index];
                visuals.TipTag.rectTransform.anchoredPosition = new Vector2(tag.x, -tag.y);
                visuals.TipTag.rectTransform.sizeDelta = tag.size;
                visuals.TipTag.enabled = visuals.Tags[index] != null;
            }
            visuals.TipTitle.text = skill.Name;
            var desc = visuals.TipDesc;
            desc.text = SkillLore(skill);
            float height = Mathf.Max(136f, 74f + Mathf.Ceil(desc.GetPreferredValues(desc.text, 472f, Mathf.Infinity).y));
            desc.rectTransform.sizeDelta = new Vector2(472f, height - 74f);
            tip.sizeDelta = new Vector2(520f, height);
            // Both parents fill the stage. Keep the ribbon's overhang inside it too.
            float x = card.anchoredPosition.x + (super ? card.sizeDelta.x - 520f : 0f);
            float y = -card.anchoredPosition.y - height - 12f;
            float maxRight = Mathf.Max(520f, tag.xMax);
            tip.anchoredPosition = new Vector2(Mathf.Clamp(x, 0f, 1920f - maxRight),
                -Mathf.Clamp(y, Mathf.Max(0f, -tag.y), 1120f - height));
            tip.SetAsLastSibling();
            tip.gameObject.SetActive(true);
        }

        static string SkillEffect(Skill skill)
        {
            if (skill == null || skill.Effects == null || skill.Effects.Count == 0)
                return "专属技能";
            var effect = skill.Effects[0];
            string channel = effect.Channel == Channel.Physical ? "物理" : effect.Channel == Channel.Magic ? "魔法" : "超攻";
            return effect.Type switch
            {
                Primitive.Damage => $"{channel}伤害 {effect.Value / 100f:0.##}%",
                Primitive.Heal => "恢复生命",
                Primitive.ModifyQi => effect.Value >= 0 ? "提升气势" : "降低气势",
                Primitive.Shield => "提供护盾",
                Primitive.Revive => "复活队友",
                Primitive.AddBuff => "改变属性",
                Primitive.Taunt => "嘲讽对手",
                Primitive.InflictStatus => "附加状态",
                Primitive.Dispel => "驱散效果",
                Primitive.Counter => "反击",
                _ => "抵挡致命伤害"
            };
        }

        static void RenderProportionalBitmapNumber(Image[] slots, Sprite[] digits, int value, Rect region)
        {
            if (slots == null || slots.Length == 0 || digits == null || digits.Length < 10) return;
            string number = Math.Max(0, value).ToString();
            if (number.Length > slots.Length)
                number = number.Substring(number.Length - slots.Length);
            const float gap = 2f;
            float total = 0f;
            for (int i = 0; i < slots.Length; i++)
            {
                var image = slots[i];
                if (image == null) continue;
                image.enabled = i < number.Length;
                if (!image.enabled) continue;
                image.sprite = digits[number[i] - '0'];
                if (image.sprite == null) { image.enabled = false; continue; }
                var rect = image.sprite.rect;
                total += region.height * rect.width / rect.height;
            }
            float scale = Mathf.Min(1f, (region.width - (number.Length - 1) * gap) / Mathf.Max(1f, total));
            float h = region.height * scale;
            float x = region.x;
            foreach (var image in slots)
            {
                if (image == null || !image.enabled) continue;
                var rect = image.sprite.rect;
                float width = h * rect.width / rect.height;
                image.rectTransform.anchoredPosition = new Vector2(x, -region.center.y + h / 2f);
                image.rectTransform.sizeDelta = new Vector2(width, h);
                x += width + gap;
            }
        }

        static void ApplyTabVisual(Image img, bool active, Sprite onSp, Sprite offSp)
        {
            if (img == null) return;
            if (onSp != null && offSp != null)
            {
                img.sprite = active ? onSp : offSp;
                img.color = Color.white;
            }
            else
            {
                img.color = active ? Color.white : new Color(0.65f, 0.72f, 0.85f, 0.75f);
            }
        }

        void ShowToast(string msg)
        {
            if (toastText == null) return;
            toastText.text = msg;
            var container = ToastContainer;
            if (container != null) container.SetActive(true);
            toastExpireTime = Time.unscaledTime + 3.2f;
        }
    }

    internal sealed class SkillHoverTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal Action Enter, Exit;
        public void OnPointerEnter(PointerEventData eventData) => Enter?.Invoke();
        public void OnPointerExit(PointerEventData eventData) => Exit?.Invoke();
    }
}
