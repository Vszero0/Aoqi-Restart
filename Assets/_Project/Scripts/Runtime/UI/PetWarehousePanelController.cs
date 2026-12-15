using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// 1:1 Official Flash Pet Warehouse Panel ("精灵仓库面板").
    /// Supports 3 tabs (精灵仓库 / 精英仓库 / 放生仓库), 5x5 paging, search + role/element filter,
    /// Put into Bag, Quick Fill Bag, Elite Bookmark, Release, and Restore Released Pet.
    /// </summary>
    public sealed class PetWarehousePanelController : MonoBehaviour
    {
        public const int SlotsPerPage = 25;

        [System.Serializable]
        public sealed class WarehouseSlotRefs
        {
            public Button Button;
            public Image SlotBg;
            public Image AvatarImage;
            public TMP_Text LevelText;
            public TMP_Text EliteBadge;
            public Image SelectionBorder;
        }

        [Header("Root & Chrome")]
        [SerializeField] GameObject panelRoot;
        [SerializeField] Button closeButton;
        [SerializeField] Button goBagButton;
        [SerializeField] TMP_Text headerSummaryText;
        [SerializeField] TMP_Text toastText;
        [SerializeField] PetAssetCache assetCache;

        [Header("Left 3 Warehouse Tabs")]
        [SerializeField] Button tabNormalButton;
        [SerializeField] Button tabEliteButton;
        [SerializeField] Button tabReleasedButton;
        [SerializeField] Image tabNormalImage;
        [SerializeField] Image tabEliteImage;
        [SerializeField] Image tabReleasedImage;
        [SerializeField] Sprite tabNormalOnSprite;
        [SerializeField] Sprite tabNormalOffSprite;
        [SerializeField] Sprite tabEliteOnSprite;
        [SerializeField] Sprite tabEliteOffSprite;
        [SerializeField] Sprite tabReleasedOnSprite;
        [SerializeField] Sprite tabReleasedOffSprite;
        [SerializeField] Sprite eliteBtnOnSprite;
        [SerializeField] Sprite eliteBtnOffSprite;
        [SerializeField] Image previewEliteImage;
        [SerializeField] TMP_Text previewPowerText;
        [SerializeField] Button[] topJobButtons;
        [SerializeField] Button[] rightAttrButtons;

        [Header("Left Selected Pet Preview")]
        [SerializeField] Image previewPortraitImage;
        [SerializeField] TMP_Text previewNameText;
        [SerializeField] TMP_Text previewInfoText;
        [SerializeField] Button previewEliteToggleButton;
        [SerializeField] TMP_Text previewEliteToggleLabel;
        [SerializeField] Button previewReleaseButton;

        [Header("Right 5x5 Grid & Filters")]
        [SerializeField] WarehouseSlotRefs[] gridSlots;
        [SerializeField] Button prevPageButton;
        [SerializeField] Button nextPageButton;
        [SerializeField] TMP_Text pageText;
        [SerializeField] TMP_InputField searchInputField;
        [SerializeField] Button roleFilterButton;
        [SerializeField] TMP_Text roleFilterLabel;
        [SerializeField] Button elementFilterButton;
        [SerializeField] TMP_Text elementFilterLabel;

        [Header("Bottom Official Operation Buttons")]
        [SerializeField] Button toBagButton;
        [SerializeField] Button quickToBagButton;
        [SerializeField] Button restoreButton;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        public event Action OnClosed;
        public event Action OnOpenBagRequested;

        int activeTab; // 0=精灵仓库, 1=精英仓库, 2=放生仓库
        int currentPage;
        int roleFilterIdx; // 0=全部, 1..6 = Role enum
        int elementFilterIdx; // 0=全部, 1..11 = Element enum
        string selectedInstanceId;
        float toastExpireTime;
        readonly List<OwnedPetInstance> filteredList = new();

        static readonly Role[] AllRoles = (Role[])Enum.GetValues(typeof(Role));
        static readonly Element[] AllElements = (Element[])Enum.GetValues(typeof(Element));

        public void Configure(
            GameObject root,
            Button closeBtn,
            Button bagBtn,
            TMP_Text headerTxt,
            TMP_Text toastTxt,
            PetAssetCache cache,
            Button t0Btn,
            Button t1Btn,
            Button t2Btn,
            Image t0Img,
            Image t1Img,
            Image t2Img,
            Image portraitImg,
            TMP_Text nameTxt,
            TMP_Text infoTxt,
            Button eliteBtn,
            TMP_Text eliteLbl,
            Button releaseBtn,
            WarehouseSlotRefs[] slots25,
            Button prevBtn,
            Button nextBtn,
            TMP_Text pageTxt,
            TMP_InputField searchInput,
            Button roleBtn,
            TMP_Text roleLbl,
            Button elemBtn,
            TMP_Text elemLbl,
            Button toBagBtn,
            Button quickBagBtn,
            Button restoreBtn)
        {
            panelRoot = root;
            closeButton = closeBtn;
            goBagButton = bagBtn;
            headerSummaryText = headerTxt;
            toastText = toastTxt;
            assetCache = cache;
            tabNormalButton = t0Btn;
            tabEliteButton = t1Btn;
            tabReleasedButton = t2Btn;
            tabNormalImage = t0Img;
            tabEliteImage = t1Img;
            tabReleasedImage = t2Img;
            previewPortraitImage = portraitImg;
            previewNameText = nameTxt;
            previewInfoText = infoTxt;
            previewEliteToggleButton = eliteBtn;
            previewEliteToggleLabel = eliteLbl;
            previewReleaseButton = releaseBtn;
            gridSlots = slots25;
            prevPageButton = prevBtn;
            nextPageButton = nextBtn;
            pageText = pageTxt;
            searchInputField = searchInput;
            roleFilterButton = roleBtn;
            roleFilterLabel = roleLbl;
            elementFilterButton = elemBtn;
            elementFilterLabel = elemLbl;
            toBagButton = toBagBtn;
            quickToBagButton = quickBagBtn;
            restoreButton = restoreBtn;
        }

        public void ConfigureOfficialStateSprites(
            Sprite t0On, Sprite t0Off,
            Sprite t1On, Sprite t1Off,
            Sprite t2On, Sprite t2Off,
            Sprite eliteOn, Sprite eliteOff,
            Image eliteImg,
            TMP_Text powerTxt,
            Button[] jobBtns,
            Button[] attrBtns)
        {
            tabNormalOnSprite = t0On;
            tabNormalOffSprite = t0Off;
            tabEliteOnSprite = t1On;
            tabEliteOffSprite = t1Off;
            tabReleasedOnSprite = t2On;
            tabReleasedOffSprite = t2Off;
            eliteBtnOnSprite = eliteOn;
            eliteBtnOffSprite = eliteOff;
            previewEliteImage = eliteImg;
            previewPowerText = powerTxt;
            topJobButtons = jobBtns;
            rightAttrButtons = attrBtns;
        }

        bool isBound;

        void Awake()
        {
            EnsureBound();
        }

        void EnsureBound()
        {
            if (isBound) return;
            isBound = true;

            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (goBagButton != null) goBagButton.onClick.AddListener(() => { CloseSilent(); OnOpenBagRequested?.Invoke(); });

            if (tabNormalButton != null) tabNormalButton.onClick.AddListener(() => SwitchTab(0));
            if (tabEliteButton != null) tabEliteButton.onClick.AddListener(() => SwitchTab(1));
            if (tabReleasedButton != null) tabReleasedButton.onClick.AddListener(() => SwitchTab(2));

            if (prevPageButton != null) prevPageButton.onClick.AddListener(() => ChangePage(-1));
            if (nextPageButton != null) nextPageButton.onClick.AddListener(() => ChangePage(1));
            if (searchInputField != null) searchInputField.onValueChanged.AddListener(_ => { currentPage = 0; Refresh(); });

            if (roleFilterButton != null) roleFilterButton.onClick.AddListener(CycleRoleFilter);
            if (elementFilterButton != null) elementFilterButton.onClick.AddListener(CycleElementFilter);

            if (previewEliteToggleButton != null) previewEliteToggleButton.onClick.AddListener(OnToggleElite);
            if (previewReleaseButton != null) previewReleaseButton.onClick.AddListener(OnReleaseSelected);

            if (toBagButton != null) toBagButton.onClick.AddListener(OnMoveToBag);
            if (quickToBagButton != null) quickToBagButton.onClick.AddListener(OnQuickMoveToBag);
            if (restoreButton != null) restoreButton.onClick.AddListener(OnRestoreSelected);

            if (gridSlots != null)
            {
                for (int i = 0; i < gridSlots.Length; i++)
                {
                    int localIndex = i;
                    if (gridSlots[i]?.Button != null)
                        gridSlots[i].Button.onClick.AddListener(() => OnSlotClicked(localIndex));
                }
            }

            if (topJobButtons != null)
            {
                for (int i = 0; i < topJobButtons.Length; i++)
                {
                    int idx = i;
                    if (topJobButtons[i] != null)
                        topJobButtons[i].onClick.AddListener(() => OnTopJobIconClicked(idx));
                }
            }

            if (rightAttrButtons != null)
            {
                for (int i = 0; i < rightAttrButtons.Length; i++)
                {
                    int idx = i;
                    if (rightAttrButtons[i] != null)
                        rightAttrButtons[i].onClick.AddListener(() => OnRightAttrClicked(idx));
                }
            }
        }

        void OnTopJobIconClicked(int iconIndex)
        {
            // Index 0..5 map directly to classic 6 Roles; clicking active role resets to All (0)
            if (iconIndex == 0)
            {
                roleFilterIdx = 0;
                elementFilterIdx = 0;
                ShowToast("已重置筛选：显示全部精灵");
            }
            else if (iconIndex <= AllRoles.Length)
            {
                roleFilterIdx = (roleFilterIdx == iconIndex) ? 0 : iconIndex;
                ShowToast(roleFilterIdx == 0 ? "职业筛选：全部" : $"职业筛选：{AllRoles[roleFilterIdx - 1]}");
            }
            else
            {
                roleFilterIdx = 0;
                ShowToast("已显示全部经典职业精灵（现代特殊职业预留）");
            }
            currentPage = 0;
            Refresh();
        }

        void OnRightAttrClicked(int tabIndex)
        {
            // Right vertical element tabs (0=草, 1=水, 2=火, 3=暗, 4=机械, 5=光, 6=风, 7=电, 8=其他/全部)
            int[] map = { (int)Element.草 + 1, (int)Element.水 + 1, (int)Element.火 + 1, (int)Element.暗 + 1,
                          (int)Element.机械 + 1, (int)Element.光 + 1, (int)Element.风 + 1, (int)Element.电 + 1, 0 };
            int target = tabIndex >= 0 && tabIndex < map.Length ? map[tabIndex] : 0;
            elementFilterIdx = (target != 0 && elementFilterIdx == target) ? 0 : target;
            currentPage = 0;
            Refresh();
            ShowToast(elementFilterIdx == 0 ? "属性筛选：全部" : $"属性筛选：{AllElements[elementFilterIdx - 1]}系");
        }

        GameObject ToastContainer => (toastText != null && toastText.transform.parent != null && toastText.transform.parent.name == "ToastBanner")
            ? toastText.transform.parent.gameObject
            : toastText != null ? toastText.gameObject : null;

        void Update()
        {
            var container = ToastContainer;
            if (container != null && container.activeSelf && Time.unscaledTime > toastExpireTime)
                container.SetActive(false);
        }

        public void Open(int initialTab = 0)
        {
            if (panelRoot == null) return;
            EnsureBound();
            activeTab = Mathf.Clamp(initialTab, 0, 2);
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
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        void SwitchTab(int tab)
        {
            activeTab = Mathf.Clamp(tab, 0, 2);
            currentPage = 0;
            selectedInstanceId = null;
            Refresh();
        }

        void ChangePage(int delta)
        {
            int maxPages = Math.Max(1, (filteredList.Count + SlotsPerPage - 1) / SlotsPerPage);
            currentPage = Mathf.Clamp(currentPage + delta, 0, maxPages - 1);
            Refresh();
        }

        void CycleRoleFilter()
        {
            roleFilterIdx = (roleFilterIdx + 1) % (AllRoles.Length + 1);
            currentPage = 0;
            Refresh();
        }

        void CycleElementFilter()
        {
            elementFilterIdx = (elementFilterIdx + 1) % (AllElements.Length + 1);
            currentPage = 0;
            Refresh();
        }

        void OnSlotClicked(int localIndex)
        {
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
                ? $"【{PetAssetCache.GetPetName(pet)}】已加入精英仓库书签。"
                : $"【{PetAssetCache.GetPetName(pet)}】已取消精英标记。");
        }

        void OnReleaseSelected()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = save?.FindPet(selectedInstanceId);
            if (pet == null || pet.StorageZone == PetStorageZone.Released) return;
            string name = PetAssetCache.GetPetName(pet);
            if (save.ReleasePet(pet.InstanceId))
            {
                flow.SaveActive();
                selectedInstanceId = null;
                Refresh();
                ShowToast($"已将【{name}】放生至放生仓库（图鉴记录永久保留，可随时取回）。");
            }
        }

        void OnMoveToBag()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = save?.FindPet(selectedInstanceId);
            if (pet == null || pet.StorageZone != PetStorageZone.Warehouse) return;

            string name = PetAssetCache.GetPetName(pet);
            if (save.MovePetToBag(pet.InstanceId))
            {
                flow.SaveActive();
                selectedInstanceId = null;
                Refresh();
                ShowToast($"已将【{name}】放入精灵背包！");
            }
            else
            {
                ShowToast($"精灵背包已满（{save.GetBagPets().Count}/{save.BagCapacity}），请先在背包中将精灵入库！");
            }
        }

        void OnQuickMoveToBag()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            int moved = 0;
            foreach (var pet in filteredList.ToList())
            {
                if (save.GetBagPets().Count >= save.BagCapacity) break;
                if (save.MovePetToBag(pet.InstanceId)) moved++;
            }
            if (moved > 0)
            {
                flow.SaveActive();
                selectedInstanceId = null;
                Refresh();
                ShowToast($"快速放入成功！已将 {moved} 只精灵移入背包。");
            }
            else
            {
                ShowToast(save.GetBagPets().Count >= save.BagCapacity
                    ? $"精灵背包已满（{save.GetBagPets().Count}/{save.BagCapacity}）！"
                    : "当前列表没有可放入背包的精灵。");
            }
        }

        void OnRestoreSelected()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = save?.FindPet(selectedInstanceId);
            if (pet == null || pet.StorageZone != PetStorageZone.Released) return;
            string name = PetAssetCache.GetPetName(pet);
            if (save.RestoreReleasedPet(pet.InstanceId))
            {
                flow.SaveActive();
                selectedInstanceId = null;
                Refresh();
                ShowToast($"已取回【{name}】，精灵已放回【精灵仓库】！");
            }
        }

        public void Refresh()
        {
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            var save = flow.ActiveSave;

            // Tab official ON/OFF sprite swap
            ApplyTabVisual(tabNormalImage, activeTab == 0, tabNormalOnSprite, tabNormalOffSprite);
            ApplyTabVisual(tabEliteImage, activeTab == 1, tabEliteOnSprite, tabEliteOffSprite);
            ApplyTabVisual(tabReleasedImage, activeTab == 2, tabReleasedOnSprite, tabReleasedOffSprite);

            if (rightAttrButtons != null)
            {
                int[] map = { (int)Element.草 + 1, (int)Element.水 + 1, (int)Element.火 + 1, (int)Element.暗 + 1,
                              (int)Element.机械 + 1, (int)Element.光 + 1, (int)Element.风 + 1, (int)Element.电 + 1, 0 };
                for (int i = 0; i < rightAttrButtons.Length; i++)
                {
                    if (rightAttrButtons[i]?.targetGraphic == null) continue;
                    bool sel = (i < map.Length && map[i] == elementFilterIdx);
                    rightAttrButtons[i].targetGraphic.color = sel ? Color.white : new Color(0.84f, 0.90f, 0.98f, 0.82f);
                }
            }

            // Filter labels
            if (roleFilterLabel != null)
                roleFilterLabel.text = roleFilterIdx == 0 ? "职业：全部" : $"职业：{AllRoles[roleFilterIdx - 1]}";
            if (elementFilterLabel != null)
                elementFilterLabel.text = elementFilterIdx == 0 ? "属性：全部" : $"属性：{AllElements[elementFilterIdx - 1]}";

            // Source list by active tab
            var source = activeTab switch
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
                if (!string.IsNullOrEmpty(query))
                {
                    string pname = PetAssetCache.GetPetName(pet);
                    if (pname.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        !pet.UnitId.ToString().Contains(query))
                        continue;
                }
                filteredList.Add(pet);
            }

            var selectedPet = filteredList.FirstOrDefault(p => string.Equals(p.InstanceId, selectedInstanceId, StringComparison.Ordinal));
            if (selectedPet == null && filteredList.Count > 0)
            {
                selectedPet = filteredList[0];
                selectedInstanceId = selectedPet.InstanceId;
            }

            int totalPages = Math.Max(1, (filteredList.Count + SlotsPerPage - 1) / SlotsPerPage);
            currentPage = Mathf.Clamp(currentPage, 0, totalPages - 1);
            if (pageText != null) pageText.text = $"{currentPage + 1}/{totalPages}";

            int totalCatalog = flow.FullUnitCatalog?.Count ?? 18;
            if (headerSummaryText != null)
            {
                string tabName = activeTab == 0 ? "精灵仓库" : activeTab == 1 ? "精英仓库" : "放生仓库";
                headerSummaryText.text =
                    $"{tabName}（{filteredList.Count}） · 背包 {save.GetBagPets().Count}/{save.BagCapacity} · 图鉴 {save.CollectedUnitIds.Count}/{totalCatalog}";
            }

            // Render 25 grid slots
            if (gridSlots != null)
            {
                for (int i = 0; i < gridSlots.Length; i++)
                {
                    var s = gridSlots[i];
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
                        if (s.LevelText != null) s.LevelText.text = $"Lv.{pet.Level}";
                        if (s.EliteBadge != null) s.EliteBadge.text = pet.IsElite ? "★" : "";
                        if (s.SelectionBorder != null) s.SelectionBorder.enabled = isSel;
                        if (s.Button != null) s.Button.interactable = true;
                    }
                    else
                    {
                        if (s.AvatarImage != null) s.AvatarImage.enabled = false;
                        if (s.LevelText != null) s.LevelText.text = "";
                        if (s.EliteBadge != null) s.EliteBadge.text = "";
                        if (s.SelectionBorder != null) s.SelectionBorder.enabled = false;
                        if (s.Button != null) s.Button.interactable = false;
                    }
                }
            }

            // Bottom operation visibility by tab
            bool isReleasedTab = activeTab == 2;
            if (toBagButton != null)
            {
                toBagButton.gameObject.SetActive(!isReleasedTab);
                toBagButton.interactable = !isReleasedTab && selectedPet != null;
            }
            if (quickToBagButton != null)
            {
                quickToBagButton.gameObject.SetActive(!isReleasedTab);
                quickToBagButton.interactable = !isReleasedTab && filteredList.Count > 0;
            }
            if (restoreButton != null)
            {
                restoreButton.gameObject.SetActive(isReleasedTab);
                restoreButton.interactable = isReleasedTab && selectedPet != null;
            }

            // Left preview panel
            RenderPreview(selectedPet, isReleasedTab);
        }

        void RenderPreview(OwnedPetInstance pet, bool isReleasedTab)
        {
            if (previewEliteToggleButton != null)
                previewEliteToggleButton.gameObject.SetActive(!isReleasedTab && pet != null);
            if (previewReleaseButton != null)
                previewReleaseButton.gameObject.SetActive(!isReleasedTab && pet != null);

            if (pet == null)
            {
                if (previewPortraitImage != null) previewPortraitImage.enabled = false;
                if (previewPowerText != null) previewPowerText.text = "";
                if (previewNameText != null) previewNameText.text = activeTab == 2 ? "放生仓库为空" : "当前仓库为空";
                if (previewInfoText != null)
                    previewInfoText.text = activeTab == 1
                        ? "在精灵背包或精灵仓库中标记“★ 精英”的精灵会显示在这里。"
                        : activeTab == 2
                            ? "放生后的精灵会暂存在此，可随时点击【取回精灵】恢复，图鉴收集永久保留。"
                            : "可在【精灵背包】点击“入库”，或当背包满 12 只时新获得的精灵会自动存入这里。";
                return;
            }

            var tpl = PetAssetCache.GetTemplate(pet.UnitId);
            string name = PetAssetCache.GetPetName(pet);
            int power = PetAssetCache.ComputeCombatPower(pet);

            if (previewPortraitImage != null)
            {
                var pSp = assetCache != null ? assetCache.GetPortrait(pet.UnitId) : null;
                previewPortraitImage.sprite = pSp;
                previewPortraitImage.enabled = pSp != null;
            }
            if (previewNameText != null)
                previewNameText.text = $"{name}  <size=22><color=#FFD966>Lv.{pet.Level}</color></size>";
            if (previewInfoText != null)
            {
                string elemRole = tpl != null ? $"{tpl.Element}系 · {tpl.Role}" : $"#{pet.UnitId}";
                string extra = isReleasedTab && !string.IsNullOrEmpty(pet.ReleasedUtc)
                    ? $"\n放生时间：{pet.ReleasedUtc}"
                    : $"\n当前血量：{pet.CurrentHp}/{pet.MaxHp}";
                previewInfoText.text =
                    $"{elemRole}  |  天赋：{pet.TalentTier}\n" +
                    $"战斗力：{power:N0}{extra}\n" +
                    (tpl != null ? $"普攻：{tpl.NormalSkill.Name}  /  超杀：{tpl.SuperSkill.Name}" : "");
            }
            if (previewPowerText != null) previewPowerText.text = $"{power:N0}";
            if (previewEliteImage != null && eliteBtnOnSprite != null && eliteBtnOffSprite != null)
                previewEliteImage.sprite = pet.IsElite ? eliteBtnOnSprite : eliteBtnOffSprite;
            if (previewEliteToggleLabel != null)
                previewEliteToggleLabel.text = pet.IsElite ? "★ 取消精英" : "☆ 设为精英";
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
}
