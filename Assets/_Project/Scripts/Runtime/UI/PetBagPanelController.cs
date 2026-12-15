using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// 1:1 Official Flash Pet Bag Panel ("精灵背包面板").
    /// Reads/writes PlayerSaveProfile directly via GameFlowManager and keeps Tactics/Warehouse synchronized.
    /// </summary>
    public sealed class PetBagPanelController : MonoBehaviour
    {
        public const int SlotsPerPage = 12;

        [System.Serializable]
        public sealed class BagSlotRefs
        {
            public Button Button;
            public Image CardBg;
            public Image AvatarImage;
            public TMP_Text NameText;
            public TMP_Text LevelText;
            public TMP_Text HpText;
            public Image HpFillImage;
            public GameObject HpBarRoot;
            public GameObject DeployedBadge;
        }

        [System.Serializable]
        public sealed class LockedFeatureButton
        {
            public Button Button;
            public string FeatureName;
            public string HintMessage;
        }

        [Header("Root & Chrome")]
        [SerializeField] GameObject panelRoot;
        [SerializeField] Button closeButton;
        [SerializeField] TMP_Text statusToastText;
        [SerializeField] TMP_Text headerSummaryText;
        [SerializeField] PetAssetCache assetCache;

        [Header("Sprites")]
        [SerializeField] Sprite slotNormalSprite;
        [SerializeField] Sprite slotSelectedSprite;
        [SerializeField] Sprite slotEmptySprite;
        [SerializeField] Sprite tabInfoOnSprite;
        [SerializeField] Sprite tabInfoOffSprite;
        [SerializeField] Sprite tabDevOnSprite;
        [SerializeField] Sprite tabDevOffSprite;
        [SerializeField] Sprite eliteOnSprite;
        [SerializeField] Sprite eliteOffSprite;
        [SerializeField] Image toggleEliteImage;

        [Header("Bottom 12-Slot Dock")]
        [SerializeField] BagSlotRefs[] slots;
        [SerializeField] Button prevPageButton;
        [SerializeField] Button nextPageButton;
        [SerializeField] TMP_Text pageText;
        [SerializeField] TMP_InputField searchInputField;
        [SerializeField] Button healAllButton;
        [SerializeField] Button openTacticsButton;
        [SerializeField] Button openWarehouseButton;
        [SerializeField] Button sortButton;
        [SerializeField] TMP_Text sortModeText;

        [Header("Center Pet Stage")]
        [SerializeField] Image selectedPortraitImage;
        [SerializeField] TMP_Text selectedNameText;
        [SerializeField] TMP_Text selectedMetaText;
        [SerializeField] TMP_Text selectedPowerText;
        [SerializeField] TMP_Text selectedHpText;
        [SerializeField] Button toWarehouseButton;
        [SerializeField] Button toggleEliteButton;
        [SerializeField] TMP_Text toggleEliteLabel;
        [SerializeField] Button releaseButton;
        [SerializeField] TMP_Text releaseLabel;
        [SerializeField] LockedFeatureButton[] lockedSideButtons;

        [Header("Right Info / Develop Tabs")]
        [SerializeField] Button tabInfoButton;
        [SerializeField] Button tabDevelopButton;
        [SerializeField] Image tabInfoImage;
        [SerializeField] Image tabDevelopImage;
        [SerializeField] GameObject infoPageRoot;
        [SerializeField] GameObject developPageRoot;
        [SerializeField] TMP_Text statsBodyText;
        [SerializeField] TMP_Text skillsBodyText;
        [SerializeField] TMP_Text developSummaryText;
        [SerializeField] LockedFeatureButton[] developFeatureButtons;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        public event Action OnClosed;
        public event Action OnOpenWarehouseRequested;
        public event Action OnOpenTacticsRequested;

        int currentPage;
        int sortMode; // 0=默认, 1=战力, 2=等级, 3=编号
        int activeRightTab; // 0=精灵信息, 1=精灵强化
        string selectedInstanceId;
        string pendingReleaseConfirmId;
        float toastExpireTime;
        readonly List<OwnedPetInstance> filteredBag = new();

        static readonly string[] SortLabels = { "默认顺序", "战力降序", "等级降序", "图鉴编号" };

        public void Configure(
            GameObject root,
            Button closeBtn,
            TMP_Text toastTxt,
            TMP_Text headerTxt,
            PetAssetCache cache,
            Sprite normalSp,
            Sprite selectedSp,
            Sprite emptySp,
            BagSlotRefs[] bagSlots,
            Button prevBtn,
            Button nextBtn,
            TMP_Text pageTxt,
            TMP_InputField searchInput,
            Button healBtn,
            Button tacticsBtn,
            Button warehouseBtn,
            Button sortBtn,
            TMP_Text sortTxt,
            Image portraitImg,
            TMP_Text nameTxt,
            TMP_Text metaTxt,
            TMP_Text powerTxt,
            TMP_Text hpTxt,
            Button toWhBtn,
            Button eliteBtn,
            TMP_Text eliteLbl,
            Button relBtn,
            TMP_Text relLbl,
            LockedFeatureButton[] sideLocked,
            Button infoTabBtn,
            Button devTabBtn,
            Image infoTabImg,
            Image devTabImg,
            GameObject infoRoot,
            GameObject devRoot,
            TMP_Text statsTxt,
            TMP_Text skillsTxt,
            TMP_Text devSummaryTxt,
            LockedFeatureButton[] devLocked)
        {
            panelRoot = root;
            closeButton = closeBtn;
            statusToastText = toastTxt;
            headerSummaryText = headerTxt;
            assetCache = cache;
            slotNormalSprite = normalSp;
            slotSelectedSprite = selectedSp;
            slotEmptySprite = emptySp;
            slots = bagSlots;
            prevPageButton = prevBtn;
            nextPageButton = nextBtn;
            pageText = pageTxt;
            searchInputField = searchInput;
            healAllButton = healBtn;
            openTacticsButton = tacticsBtn;
            openWarehouseButton = warehouseBtn;
            sortButton = sortBtn;
            sortModeText = sortTxt;
            selectedPortraitImage = portraitImg;
            selectedNameText = nameTxt;
            selectedMetaText = metaTxt;
            selectedPowerText = powerTxt;
            selectedHpText = hpTxt;
            toWarehouseButton = toWhBtn;
            toggleEliteButton = eliteBtn;
            toggleEliteLabel = eliteLbl;
            releaseButton = relBtn;
            releaseLabel = relLbl;
            lockedSideButtons = sideLocked;
            tabInfoButton = infoTabBtn;
            tabDevelopButton = devTabBtn;
            tabInfoImage = infoTabImg;
            tabDevelopImage = devTabImg;
            infoPageRoot = infoRoot;
            developPageRoot = devRoot;
            statsBodyText = statsTxt;
            skillsBodyText = skillsTxt;
            developSummaryText = devSummaryTxt;
            developFeatureButtons = devLocked;
        }

        bool isBound;

        public void ConfigureOfficialStateSprites(
            Sprite infoOn, Sprite infoOff,
            Sprite devOn, Sprite devOff,
            Sprite eliteOn, Sprite eliteOff,
            Image eliteImg)
        {
            tabInfoOnSprite = infoOn;
            tabInfoOffSprite = infoOff;
            tabDevOnSprite = devOn;
            tabDevOffSprite = devOff;
            eliteOnSprite = eliteOn;
            eliteOffSprite = eliteOff;
            toggleEliteImage = eliteImg;
        }

        void Awake()
        {
            EnsureBound();
        }

        void EnsureBound()
        {
            if (isBound) return;
            isBound = true;

            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (prevPageButton != null) prevPageButton.onClick.AddListener(() => ChangePage(-1));
            if (nextPageButton != null) nextPageButton.onClick.AddListener(() => ChangePage(1));
            if (searchInputField != null) searchInputField.onValueChanged.AddListener(_ => { currentPage = 0; Refresh(); });

            if (healAllButton != null) healAllButton.onClick.AddListener(OnHealAllClicked);
            if (openTacticsButton != null) openTacticsButton.onClick.AddListener(() => { CloseSilent(); OnOpenTacticsRequested?.Invoke(); });
            if (openWarehouseButton != null) openWarehouseButton.onClick.AddListener(() => { CloseSilent(); OnOpenWarehouseRequested?.Invoke(); });
            if (sortButton != null) sortButton.onClick.AddListener(OnSortClicked);

            if (toWarehouseButton != null) toWarehouseButton.onClick.AddListener(OnMoveToWarehouseClicked);
            if (toggleEliteButton != null) toggleEliteButton.onClick.AddListener(OnToggleEliteClicked);
            if (releaseButton != null) releaseButton.onClick.AddListener(OnReleaseClicked);

            if (tabInfoButton != null) tabInfoButton.onClick.AddListener(() => SetRightTab(0));
            if (tabDevelopButton != null) tabDevelopButton.onClick.AddListener(() => SetRightTab(1));

            if (slots != null)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    int localIndex = i;
                    if (slots[i]?.Button != null)
                        slots[i].Button.onClick.AddListener(() => OnSlotClicked(localIndex));
                }
            }

            BindLockedButtons(lockedSideButtons);
            BindLockedButtons(developFeatureButtons);
        }

        GameObject ToastContainer => (statusToastText != null && statusToastText.transform.parent != null && statusToastText.transform.parent.name == "ToastBanner")
            ? statusToastText.transform.parent.gameObject
            : statusToastText != null ? statusToastText.gameObject : null;

        void Update()
        {
            var container = ToastContainer;
            if (container != null && container.activeSelf && Time.unscaledTime > toastExpireTime)
                container.SetActive(false);
        }

        void BindLockedButtons(LockedFeatureButton[] list)
        {
            if (list == null) return;
            foreach (var item in list)
            {
                if (item?.Button == null) continue;
                string msg = string.IsNullOrWhiteSpace(item.HintMessage)
                    ? $"【{item.FeatureName}】将在后续版本开放（可在 Hierarchy 自由精简）。"
                    : item.HintMessage;
                item.Button.onClick.AddListener(() => ShowToast(msg));
            }
        }

        public void Open()
        {
            if (panelRoot == null) return;
            EnsureBound();
            pendingReleaseConfirmId = null;
            currentPage = 0;
            panelRoot.SetActive(true);
            SetRightTab(activeRightTab);
            Refresh();
        }

        public void Close()
        {
            CloseSilent();
            OnClosed?.Invoke();
        }

        void CloseSilent()
        {
            pendingReleaseConfirmId = null;
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        void SetRightTab(int tab)
        {
            activeRightTab = tab == 1 ? 1 : 0;
            if (infoPageRoot != null) infoPageRoot.SetActive(activeRightTab == 0);
            if (developPageRoot != null) developPageRoot.SetActive(activeRightTab == 1);
            if (tabInfoImage != null)
            {
                if (tabInfoOnSprite != null && tabInfoOffSprite != null)
                {
                    tabInfoImage.sprite = activeRightTab == 0 ? tabInfoOnSprite : tabInfoOffSprite;
                    tabInfoImage.color = Color.white;
                }
                else
                {
                    tabInfoImage.color = activeRightTab == 0 ? Color.white : new Color(0.72f, 0.80f, 0.92f, 0.85f);
                }
            }
            if (tabDevelopImage != null)
            {
                if (tabDevOnSprite != null && tabDevOffSprite != null)
                {
                    tabDevelopImage.sprite = activeRightTab == 1 ? tabDevOnSprite : tabDevOffSprite;
                    tabDevelopImage.color = Color.white;
                }
                else
                {
                    tabDevelopImage.color = activeRightTab == 1 ? Color.white : new Color(0.72f, 0.80f, 0.92f, 0.85f);
                }
            }
        }

        void ChangePage(int delta)
        {
            int maxPages = Math.Max(1, (filteredBag.Count + SlotsPerPage - 1) / SlotsPerPage);
            currentPage = Mathf.Clamp(currentPage + delta, 0, maxPages - 1);
            Refresh();
        }

        void OnSortClicked()
        {
            sortMode = (sortMode + 1) % SortLabels.Length;
            currentPage = 0;
            Refresh();
            ShowToast($"背包排序方式已切换为：{SortLabels[sortMode]}");
        }

        void OnSlotClicked(int localIndex)
        {
            int idx = currentPage * SlotsPerPage + localIndex;
            if (idx < 0 || idx >= filteredBag.Count) return;
            selectedInstanceId = filteredBag[idx].InstanceId;
            pendingReleaseConfirmId = null;
            Refresh();
        }

        void OnHealAllClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            int healed = flow.HealAllBagPetsAndSave();
            Refresh();
            ShowToast(healed > 0
                ? $"回血成功！已为背包中 {healed} 只精灵恢复满血！"
                : "背包里的所有精灵目前都是满血状态哦！");
        }

        void OnMoveToWarehouseClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = save?.FindPet(selectedInstanceId);
            if (pet == null) return;

            bool wasDeployed = save.IsPetDeployed(pet.InstanceId);
            string name = PetAssetCache.GetPetName(pet);
            if (save.MovePetToWarehouse(pet.InstanceId))
            {
                flow.SaveActive();
                selectedInstanceId = null;
                pendingReleaseConfirmId = null;
                Refresh();
                ShowToast(wasDeployed
                    ? $"已将【{name}】移入精灵仓库，并自动从当前阵型中下阵。"
                    : $"已将【{name}】移入精灵仓库。");
            }
        }

        void OnToggleEliteClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = save?.FindPet(selectedInstanceId);
            if (pet == null) return;

            bool next = !pet.IsElite;
            save.SetPetElite(pet.InstanceId, next);
            flow.SaveActive();
            Refresh();
            ShowToast(next
                ? $"已将【{PetAssetCache.GetPetName(pet)}】标记为精英精灵（精英仓库可见）。"
                : $"已取消【{PetAssetCache.GetPetName(pet)}】的精英标记。");
        }

        void OnReleaseClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = save?.FindPet(selectedInstanceId);
            if (pet == null) return;

            if (!string.Equals(pendingReleaseConfirmId, pet.InstanceId, StringComparison.Ordinal))
            {
                pendingReleaseConfirmId = pet.InstanceId;
                if (releaseLabel != null) releaseLabel.text = "确认放生?";
                ShowToast($"再次点击“确认放生”可将【{PetAssetCache.GetPetName(pet)}】放生至放生仓库（图鉴记录永久保留）。");
                return;
            }

            string name = PetAssetCache.GetPetName(pet);
            if (save.ReleasePet(pet.InstanceId))
            {
                flow.SaveActive();
                selectedInstanceId = null;
                pendingReleaseConfirmId = null;
                Refresh();
                ShowToast($"已将【{name}】放入放生仓库，可随时在仓库中取回。");
            }
        }

        public void Refresh()
        {
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            var save = flow.ActiveSave;

            // 1. Build filtered & sorted bag list
            filteredBag.Clear();
            string query = searchInputField != null ? searchInputField.text?.Trim() : "";
            foreach (var pet in save.GetBagPets())
            {
                if (!string.IsNullOrEmpty(query))
                {
                    string pname = PetAssetCache.GetPetName(pet);
                    if (pname.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        !pet.UnitId.ToString().Contains(query))
                        continue;
                }
                filteredBag.Add(pet);
            }

            switch (sortMode)
            {
                case 1:
                    filteredBag.Sort((a, b) => PetAssetCache.ComputeCombatPower(b).CompareTo(PetAssetCache.ComputeCombatPower(a)));
                    break;
                case 2:
                    filteredBag.Sort((a, b) => b.Level.CompareTo(a.Level));
                    break;
                case 3:
                    filteredBag.Sort((a, b) => a.UnitId.CompareTo(b.UnitId));
                    break;
            }

            // Ensure valid selection
            var selectedPet = filteredBag.FirstOrDefault(p => string.Equals(p.InstanceId, selectedInstanceId, StringComparison.Ordinal));
            if (selectedPet == null && filteredBag.Count > 0)
            {
                selectedPet = filteredBag[0];
                selectedInstanceId = selectedPet.InstanceId;
            }

            int totalPages = Math.Max(1, (filteredBag.Count + SlotsPerPage - 1) / SlotsPerPage);
            currentPage = Mathf.Clamp(currentPage, 0, totalPages - 1);

            if (pageText != null) pageText.text = $"{currentPage + 1}/{totalPages}";
            if (sortModeText != null) sortModeText.text = SortLabels[sortMode];

            int totalCatalog = flow.FullUnitCatalog?.Count ?? 18;
            if (headerSummaryText != null)
            {
                headerSummaryText.text =
                    $"背包 {save.GetBagPets().Count}/{save.BagCapacity}  ·  仓库 {save.GetWarehousePets().Count}  ·  图鉴收集 {save.CollectedUnitIds.Count}/{totalCatalog}  ·  金币 {save.Gold:N0}";
            }

            // 2. Render 12 bag slots
            if (slots != null)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    var s = slots[i];
                    if (s == null) continue;
                    int idx = currentPage * SlotsPerPage + i;
                    bool hasPet = idx < filteredBag.Count;
                    if (hasPet)
                    {
                        var pet = filteredBag[idx];
                        bool isSel = selectedPet != null && string.Equals(pet.InstanceId, selectedPet.InstanceId, StringComparison.Ordinal);
                        if (s.CardBg != null) s.CardBg.sprite = isSel ? slotSelectedSprite : slotNormalSprite;
                        if (s.AvatarImage != null)
                        {
                            var av = assetCache != null ? assetCache.GetAvatar(pet.UnitId) : null;
                            s.AvatarImage.sprite = av;
                            s.AvatarImage.enabled = av != null;
                        }
                        if (s.NameText != null) s.NameText.text = PetAssetCache.GetPetName(pet);
                        if (s.LevelText != null) s.LevelText.text = $"Lv.{pet.Level}";
                        if (s.HpText != null) s.HpText.text = $"{pet.CurrentHp}/{pet.MaxHp}";
                        if (s.HpBarRoot != null) s.HpBarRoot.SetActive(true);
                        if (s.HpFillImage != null)
                        {
                            float ratio = pet.MaxHp > 0 ? Mathf.Clamp01((float)pet.CurrentHp / pet.MaxHp) : 0f;
                            var rt = s.HpFillImage.rectTransform;
                            rt.anchorMin = Vector2.zero;
                            rt.anchorMax = new Vector2(ratio, 1f);
                            rt.offsetMin = Vector2.zero;
                            rt.offsetMax = Vector2.zero;
                            s.HpFillImage.color = ratio > 0.5f
                                ? new Color(0.24f, 0.86f, 0.36f, 1f)
                                : ratio > 0.2f ? new Color(0.98f, 0.78f, 0.20f, 1f) : new Color(0.92f, 0.24f, 0.24f, 1f);
                        }
                        if (s.DeployedBadge != null) s.DeployedBadge.SetActive(save.IsPetDeployed(pet.InstanceId));
                        if (s.Button != null) s.Button.interactable = true;
                    }
                    else
                    {
                        if (s.CardBg != null) s.CardBg.sprite = slotEmptySprite;
                        if (s.AvatarImage != null) s.AvatarImage.enabled = false;
                        if (s.NameText != null) s.NameText.text = "";
                        if (s.LevelText != null) s.LevelText.text = "";
                        if (s.HpText != null) s.HpText.text = "";
                        if (s.HpBarRoot != null) s.HpBarRoot.SetActive(false);
                        if (s.DeployedBadge != null) s.DeployedBadge.SetActive(false);
                        if (s.Button != null) s.Button.interactable = false;
                    }
                }
            }

            // 3. Render selected pet center stage & right info/develop tabs
            RenderSelectedPet(save, selectedPet);
        }

        void RenderSelectedPet(PlayerSaveProfile save, OwnedPetInstance pet)
        {
            bool hasPet = pet != null;
            if (toWarehouseButton != null) toWarehouseButton.interactable = hasPet;
            if (toggleEliteButton != null) toggleEliteButton.interactable = hasPet;
            if (releaseButton != null) releaseButton.interactable = hasPet;

            if (!hasPet)
            {
                if (selectedPortraitImage != null) selectedPortraitImage.enabled = false;
                if (selectedNameText != null) selectedNameText.text = "背包暂无精灵";
                if (selectedMetaText != null) selectedMetaText.text = "可点击右下角【仓库】放入精灵，或通过主线/挑战获取新精灵。";
                if (selectedPowerText != null) selectedPowerText.text = "";
                if (selectedHpText != null) selectedHpText.text = "";
                if (statsBodyText != null) statsBodyText.text = "请先在下方选择一只精灵。";
                if (skillsBodyText != null) skillsBodyText.text = "";
                if (developSummaryText != null) developSummaryText.text = "";
                return;
            }

            var tpl = PetAssetCache.GetTemplate(pet.UnitId);
            string name = PetAssetCache.GetPetName(pet);
            int power = PetAssetCache.ComputeCombatPower(pet);
            int deploySlot = save.GetDeployedSlotIndex(pet.InstanceId);

            if (selectedPortraitImage != null)
            {
                var pSp = assetCache != null ? assetCache.GetPortrait(pet.UnitId) : null;
                selectedPortraitImage.sprite = pSp;
                selectedPortraitImage.enabled = pSp != null;
            }
            if (selectedNameText != null)
                selectedNameText.text = $"{name}  <size=24><color=#FFD966>Lv.{pet.Level}</color></size>";
            if (selectedMetaText != null)
            {
                string elem = tpl != null ? $"{tpl.Element}系 · {tpl.Role}" : $"编号 #{pet.UnitId}";
                string deployStr = deploySlot >= 0 ? $"<color=#7CFF9B>已出阵（{PetAssetCache.GetFormationName(save.Tactics.ActiveFormationId)} #{deploySlot + 1}）</color>" : "待命中";
                selectedMetaText.text = $"{elem}  |  天赋：{pet.TalentTier}  |  {deployStr}";
            }
            if (selectedPowerText != null) selectedPowerText.text = $"战斗力：{power:N0}";
            if (selectedHpText != null) selectedHpText.text = $"当前血量：{pet.CurrentHp} / {pet.MaxHp}";

            if (toggleEliteImage != null && eliteOnSprite != null && eliteOffSprite != null)
                toggleEliteImage.sprite = pet.IsElite ? eliteOnSprite : eliteOffSprite;
            if (toggleEliteLabel != null) toggleEliteLabel.text = pet.IsElite ? "★ 精英" : "☆ 精英";
            if (releaseLabel != null)
                releaseLabel.text = string.Equals(pendingReleaseConfirmId, pet.InstanceId, StringComparison.Ordinal) ? "确认放生?" : "放生";

            // Stats & Skills text
            if (statsBodyText != null)
            {
                if (tpl != null)
                {
                    statsBodyText.text =
                        $"<b>基础属性（满级基准）</b>\n" +
                        $"生命：{tpl.BaseStats[(int)Stat.Hp],-6}  速度：{tpl.BaseStats[(int)Stat.Speed]}\n" +
                        $"物攻：{tpl.BaseStats[(int)Stat.PAtk],-6}  魔攻：{tpl.BaseStats[(int)Stat.MAtk]}\n" +
                        $"物防：{tpl.BaseStats[(int)Stat.PDef],-6}  魔防：{tpl.BaseStats[(int)Stat.MDef]}\n" +
                        $"超攻：{tpl.BaseStats[(int)Stat.SAtk],-6}  超防：{tpl.BaseStats[(int)Stat.SDef]}\n" +
                        $"<color=#B8D4F4>时代：{tpl.Era}  |  官方编号：#{tpl.OfficialPetId ?? tpl.Id}</color>";
                }
                else
                {
                    statsBodyText.text = $"编号：#{pet.UnitId}\n生命：{pet.CurrentHp}/{pet.MaxHp}\n天赋：{pet.TalentTier}";
                }
            }

            if (skillsBodyText != null)
            {
                var sb = new StringBuilder();
                if (tpl != null)
                {
                    sb.AppendLine($"<color=#FFD966><b>【普攻】{tpl.NormalSkill.Name}</b></color>");
                    sb.AppendLine(tpl.NormalSkill.LoreDescription ?? "常规攻击。");
                    sb.AppendLine();
                    sb.AppendLine($"<color=#FF9E66><b>【超杀】{tpl.SuperSkill.Name}</b></color>");
                    sb.AppendLine(tpl.SuperSkill.LoreDescription ?? "满气势释放强力超杀。");
                    if (tpl.Passives != null && tpl.Passives.Count > 0)
                    {
                        sb.AppendLine();
                        foreach (var pa in tpl.Passives)
                        {
                            if (!string.IsNullOrWhiteSpace(pa.Skill?.Name))
                                sb.AppendLine($"<color=#8BE9FD><b>【被动】{pa.Skill.Name}</b></color>：{pa.Skill.LoreDescription}");
                        }
                    }
                    if (tpl.HeroSkill != null)
                    {
                        sb.AppendLine();
                        sb.AppendLine($"<color=#C792EA><b>【英雄技】{tpl.HeroSkill.Skill.Name}</b></color>：{tpl.HeroSkill.Skill.LoreDescription}");
                    }
                }
                else
                {
                    sb.Append("暂无技能描述。");
                }
                skillsBodyText.text = sb.ToString().TrimEnd();
            }

            if (developSummaryText != null)
            {
                developSummaryText.text =
                    $"<b>{name} 养成概览（初代五王经典体系）</b>\n" +
                    $"• 当前等级：Lv.{pet.Level} / 100（经验 {pet.Exp}）\n" +
                    $"• 天赋评级：{pet.TalentTier}（商业街·天赋改造屋后续开放）\n" +
                    $"• 星神装配：{pet.EquippedStarGodIds.Count} / 5（星神馆·猎星后续开放）\n" +
                    $"<color=#B8D4F4>以下按钮按官方 1:1 预留，可在 Unity Hierarchy 自由裁剪不需要的现代养成入口。</color>";
            }
        }

        void ShowToast(string msg)
        {
            if (statusToastText == null) return;
            statusToastText.text = msg;
            var container = ToastContainer;
            if (container != null) container.SetActive(true);
            toastExpireTime = Time.unscaledTime + 3.2f;
        }
    }
}
