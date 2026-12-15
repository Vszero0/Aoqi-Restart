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
    /// 1:1 Official Flash Classic Tactics Formation Panel ("战术面板" FormationMainPanelV2).
    /// Features exact Flash AS3 layout, 16 slots/page (4x4), genuine official element icons,
    /// fiery/green bitmap art digits, large grey 1..5 empty tile indices, and 10 official formation bars
    /// (6 Classic Five-Kings active + 4 Modern Optional cleanly isolated under 03_Modern_Optional).
    /// </summary>
    public sealed class TacticsPanelController : MonoBehaviour
    {
        public const int CandidatesPerPage = 16;

        [System.Serializable]
        public sealed class GridCellRefs
        {
            public int Row;       // 0=top, 1=mid, 2=bot
            public int ScreenCol; // 0=left(back), 1=mid, 2=right(front)
            public Button Button;
            public Image TileBg;
            public Image OrderNumberImage;
            public GameObject PetOccupiedRoot;
            public Image PetFrameImage;
            public Image AvatarImage;
            public Image AttrRingImage;
            public Image ElementIconImage;
            public TMP_Text LevelText;
            public Image SelectionBorder;
        }

        [System.Serializable]
        public sealed class FormationOptionRefs
        {
            public string FormationId;
            public string DisplayName;
            public string BonusText;
            public bool IsClassic;
            public Button Button;
            public Image BgImage;
            public TMP_Text TitleText;
            public TMP_Text SubtitleText;
            public GameObject SubtitleRoot;
        }

        [System.Serializable]
        public sealed class CandidateSlotRefs
        {
            public Button Button;
            public Image SlotBg;
            public Image AvatarImage;
            public Image AttrRingImage;
            public Image ElementIconImage;
            public TMP_Text LevelText;
            public GameObject DeployedBadge;
            public Image SelectionBorder;
            public GameObject VipPlaceholderObject;
        }

        [System.Serializable]
        public sealed class OptionalFeatureBinding
        {
            public Button Button;
            public string FeatureTitle;
            public string HintMessage;
        }

        [Header("Root & Chrome")]
        [SerializeField] GameObject panelRoot;
        [SerializeField] Button closeButton;
        [SerializeField] TMP_Text toastText;
        [SerializeField] PetAssetCache assetCache;

        [Header("Bitmap Digits (Power & Speed)")]
        [SerializeField] Image[] powerDigitImages; // 6 digits
        [SerializeField] Image[] speedDigitImages; // 5 digits
        [SerializeField] Sprite[] powerDigitSprites; // 0..9
        [SerializeField] Sprite[] speedDigitSprites; // 0..9

        [Header("Left 10-Formation Bars")]
        [SerializeField] FormationOptionRefs[] formationButtons;
        [SerializeField] Sprite barOnSprite;
        [SerializeField] Sprite barOffSprite;

        [Header("Center 3x3 Tactical Grid (9 cells)")]
        [SerializeField] GridCellRefs[] gridCells;
        [SerializeField] Sprite tileActiveSprite;
        [SerializeField] Sprite tileBlockedSprite;
        [SerializeField] Sprite[] orderSprites; // index 0..4 => order 1..5

        [Header("Element Icons (indexed by (int)Aoqi.Core.Element 0..10)")]
        [SerializeField] Sprite[] elementIconSprites;

        [Header("Right 4x4 Bag Candidate List")]
        [SerializeField] CandidateSlotRefs[] candidateSlots;
        [SerializeField] Button prevPageButton;
        [SerializeField] Button nextPageButton;
        [SerializeField] TMP_Text pageText;
        [SerializeField] Button autoDeployButton;
        [SerializeField] Button sortCandidatesButton;

        [Header("Optional Modern Controls (Safely Deletable in Hierarchy)")]
        [SerializeField] OptionalFeatureBinding[] optionalButtons;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        public event Action OnClosed;
#pragma warning disable CS0067
        public event Action OnOpenBagRequested;
#pragma warning restore CS0067

        int selectedSlotOrder = -1; // 0..4 active order slot
        string selectedCandidateInstanceId; // right-side pet selected for click-to-place
        int currentPage;
        int candidateSortMode; // 0=默认, 1=战力, 2=等级
        float toastExpireTime;
        readonly List<OwnedPetInstance> bagCandidates = new();

        public void Configure1To1(
            GameObject root,
            Button closeBtn,
            TMP_Text toastTxt,
            PetAssetCache cache,
            FormationOptionRefs[] formBtns,
            Sprite barOn,
            Sprite barOff,
            GridCellRefs[] cells9,
            Sprite activeTile,
            Sprite blockedTile,
            Sprite[] orders1To5,
            Sprite[] elementByEnum,
            Image[] powDigits,
            Image[] spdDigits,
            Sprite[] powSprites0To9,
            Sprite[] spdSprites0To9,
            CandidateSlotRefs[] candSlots16,
            Button prevBtn,
            Button nextBtn,
            TMP_Text pageTxt,
            Button autoBtn,
            Button sortBtn,
            OptionalFeatureBinding[] optBtns)
        {
            panelRoot = root;
            closeButton = closeBtn;
            toastText = toastTxt;
            assetCache = cache;
            formationButtons = formBtns;
            barOnSprite = barOn;
            barOffSprite = barOff;
            gridCells = cells9;
            tileActiveSprite = activeTile;
            tileBlockedSprite = blockedTile;
            orderSprites = orders1To5;
            elementIconSprites = elementByEnum;
            powerDigitImages = powDigits;
            speedDigitImages = spdDigits;
            powerDigitSprites = powSprites0To9;
            speedDigitSprites = spdSprites0To9;
            candidateSlots = candSlots16;
            prevPageButton = prevBtn;
            nextPageButton = nextBtn;
            pageText = pageTxt;
            autoDeployButton = autoBtn;
            sortCandidatesButton = sortBtn;
            optionalButtons = optBtns;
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
            if (prevPageButton != null) prevPageButton.onClick.AddListener(() => ChangePage(-1));
            if (nextPageButton != null) nextPageButton.onClick.AddListener(() => ChangePage(1));
            if (autoDeployButton != null) autoDeployButton.onClick.AddListener(OnAutoDeployClicked);
            if (sortCandidatesButton != null) sortCandidatesButton.onClick.AddListener(OnSortCandidatesClicked);

            if (formationButtons != null)
            {
                foreach (var fb in formationButtons)
                {
                    if (fb?.Button == null) continue;
                    var localFb = fb;
                    fb.Button.onClick.AddListener(() => OnSelectFormation(localFb));
                }
            }

            if (gridCells != null)
            {
                foreach (var cell in gridCells)
                {
                    if (cell?.Button == null) continue;
                    int r = cell.Row;
                    int c = cell.ScreenCol;
                    cell.Button.onClick.AddListener(() => OnGridCellClicked(r, c));
                }
            }

            if (candidateSlots != null)
            {
                for (int i = 0; i < candidateSlots.Length; i++)
                {
                    int localIdx = i;
                    if (candidateSlots[i]?.Button != null)
                        candidateSlots[i].Button.onClick.AddListener(() => OnCandidateClicked(localIdx));
                }
            }

            if (optionalButtons != null)
            {
                foreach (var opt in optionalButtons)
                {
                    if (opt?.Button == null) continue;
                    string msg = opt.HintMessage;
                    opt.Button.onClick.AddListener(() => ShowToast(msg));
                }
            }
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

        public void Open()
        {
            if (panelRoot == null) return;
            EnsureBound();
            selectedSlotOrder = -1;
            selectedCandidateInstanceId = null;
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

        void ChangePage(int delta)
        {
            int maxPages = Math.Max(1, (bagCandidates.Count + CandidatesPerPage - 1) / CandidatesPerPage);
            currentPage = Mathf.Clamp(currentPage + delta, 0, maxPages - 1);
            selectedCandidateInstanceId = null;
            Refresh();
        }

        void OnSelectFormation(FormationOptionRefs fb)
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            if (save == null) return;
            // Ensure all 10 standard formations are unlocked for the player
            save.UnlockFormation(fb.FormationId);
            if (save.SetFormation(fb.FormationId))
            {
                flow.SaveActive();
                selectedSlotOrder = -1;
                selectedCandidateInstanceId = null;
                Refresh();
                ShowToast($"已切换为【{fb.DisplayName}】（{fb.BonusText}）");
            }
            else
            {
                ShowToast($"阵型【{fb.DisplayName}】切换失败。");
            }
        }

        int FindSlotOrderForScreenPos(string formationId, int row, int screenCol)
        {
            var rules = PetAssetCache.ClassicRules;
            if (!rules.Formations.TryGetValue(formationId, out var form))
                form = rules.Formations["P"];
            int depth = 2 - screenCol; // right column (2) = depth 0 (front)
            int cellId = Aoqi.Core.Grid.Cell(row, depth);
            for (int order = 0; order < form.Cells.Count; order++)
            {
                if (form.Cells[order] == cellId)
                    return order;
            }
            return -1;
        }

        void OnGridCellClicked(int row, int screenCol)
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            if (save == null) return;

            int order = FindSlotOrderForScreenPos(save.Tactics.ActiveFormationId, row, screenCol);
            if (order < 0) return;

            string occupant = save.Tactics.SlotPetInstanceIds[order];

            // Case 1: User already picked a candidate pet on the right -> place/replace/swap into this grid cell!
            if (!string.IsNullOrEmpty(selectedCandidateInstanceId))
            {
                var chosenPet = save.FindPet(selectedCandidateInstanceId);
                string chosenName = PetAssetCache.GetPetName(chosenPet);
                if (chosenPet == null || chosenPet.StorageZone != PetStorageZone.Bag)
                {
                    selectedCandidateInstanceId = null;
                    Refresh();
                    return;
                }

                // Clicking the exact same cell where this chosen pet already stands -> undeploy it cleanly
                if (string.Equals(occupant, selectedCandidateInstanceId, StringComparison.Ordinal))
                {
                    save.UndeploySlot(order);
                    flow.SaveActive();
                    selectedCandidateInstanceId = null;
                    selectedSlotOrder = -1;
                    Refresh();
                    ShowToast($"已将【{chosenName}】从 {order + 1} 号位下阵。");
                    return;
                }

                bool hadOccupant = !string.IsNullOrEmpty(occupant);
                string prevName = hadOccupant ? PetAssetCache.GetPetName(save.FindPet(occupant)) : "";
                if (save.DeployPetToSlot(selectedCandidateInstanceId, order))
                {
                    flow.SaveActive();
                    selectedCandidateInstanceId = null;
                    selectedSlotOrder = -1;
                    Refresh();
                    ShowToast(hadOccupant
                        ? $"已将【{chosenName}】放入 {order + 1} 号位（替换【{prevName}】）！"
                        : $"【{chosenName}】已上阵至 {order + 1} 号位！");
                }
                return;
            }

            // Case 2: User already selected another active grid cell -> swap them!
            if (selectedSlotOrder >= 0 && selectedSlotOrder != order)
            {
                string prevOccupant = save.Tactics.SlotPetInstanceIds[selectedSlotOrder];
                if (!string.IsNullOrEmpty(prevOccupant) || !string.IsNullOrEmpty(occupant))
                {
                    save.Tactics.SlotPetInstanceIds[selectedSlotOrder] = occupant;
                    save.Tactics.SlotPetInstanceIds[order] = prevOccupant;
                    flow.SaveActive();
                    selectedSlotOrder = -1;
                    Refresh();
                    ShowToast($"已交换至 {order + 1} 号位！");
                    return;
                }
            }

            // Case 3: Clicking the already-selected occupied grid cell again -> undeploy it
            if (selectedSlotOrder == order)
            {
                if (!string.IsNullOrEmpty(occupant))
                {
                    var pet = save.FindPet(occupant);
                    save.UndeploySlot(order);
                    flow.SaveActive();
                    selectedSlotOrder = -1;
                    Refresh();
                    ShowToast($"已将【{PetAssetCache.GetPetName(pet)}】从 {order + 1} 号位下阵。");
                }
                else
                {
                    selectedSlotOrder = -1;
                    Refresh();
                }
                return;
            }

            // Case 4: Select this grid cell
            selectedSlotOrder = order;
            selectedCandidateInstanceId = null;
            Refresh();
            ShowToast(!string.IsNullOrEmpty(occupant)
                ? $"已选中 {order + 1} 号位【{PetAssetCache.GetPetName(save.FindPet(occupant))}】：点其他阵位可换位，再点一次下阵，或点右侧精灵替换。"
                : $"已选中空闲 {order + 1} 号位：请点击右侧精灵放入此位置。");
        }

        void OnCandidateClicked(int localIdx)
        {
            int idx = currentPage * CandidatesPerPage + localIdx;
            if (idx < 0 || idx >= bagCandidates.Count)
            {
                // Empty slot (e.g. VIP 1/2 placeholder on bottom row)
                if (localIdx >= 12)
                    ShowToast("背包基础容量为 12 只，底行 4 格为官方 VIP 扩展槽位占位。");
                return;
            }

            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = bagCandidates[idx];
            string name = PetAssetCache.GetPetName(pet);

            // If user ALREADY picked a grid cell first -> place this pet directly into that chosen grid cell!
            if (selectedSlotOrder >= 0)
            {
                int targetSlot = selectedSlotOrder;
                string existingId = save.Tactics.SlotPetInstanceIds[targetSlot];
                if (string.Equals(existingId, pet.InstanceId, StringComparison.Ordinal))
                {
                    save.UndeploySlot(targetSlot);
                    flow.SaveActive();
                    selectedSlotOrder = -1;
                    selectedCandidateInstanceId = null;
                    Refresh();
                    ShowToast($"已将【{name}】从 {targetSlot + 1} 号位下阵。");
                    return;
                }

                if (save.DeployPetToSlot(pet.InstanceId, targetSlot))
                {
                    flow.SaveActive();
                    selectedSlotOrder = -1;
                    selectedCandidateInstanceId = null;
                    Refresh();
                    ShowToast($"【{name}】已上阵至 {targetSlot + 1} 号位！");
                }
                return;
            }

            // Standard click-to-select -> click-to-place workflow:
            // Clicking the same selected candidate cancels selection; otherwise highlights this pet for placement.
            if (string.Equals(selectedCandidateInstanceId, pet.InstanceId, StringComparison.Ordinal))
            {
                selectedCandidateInstanceId = null;
                Refresh();
                ShowToast($"已取消选中【{name}】。");
                return;
            }

            selectedCandidateInstanceId = pet.InstanceId;
            selectedSlotOrder = -1;
            Refresh();
            int curSlot = save.GetDeployedSlotIndex(pet.InstanceId);
            ShowToast(curSlot >= 0
                ? $"已选中【{name}】（当前在 {curSlot + 1} 号位）：点击阵内任意格可换位，点它自己所在格可下阵。"
                : $"已选中【{name}】：请点击左侧 3×3 阵型中的任意位置（空格或已有精灵）放上去！");
        }

        void OnSortCandidatesClicked()
        {
            candidateSortMode = (candidateSortMode + 1) % 3;
            currentPage = 0;
            selectedCandidateInstanceId = null;
            Refresh();
            string label = candidateSortMode == 0 ? "默认顺序" : candidateSortMode == 1 ? "战力降序" : "等级降序";
            ShowToast($"右侧候选精灵已按【{label}】排序");
        }

        void OnAutoDeployClicked()
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var bag = save.GetBagPets();
            if (bag.Count == 0)
            {
                ShowToast("精灵背包为空，请先从精灵仓库放入精灵！");
                return;
            }

            for (int i = 0; i < PlayerSaveProfile.FormationSlotCount; i++)
                save.Tactics.SlotPetInstanceIds[i] = null;

            var ranked = bag
                .OrderByDescending(p => p.CurrentHp > 0 ? 1 : 0)
                .ThenByDescending(PetAssetCache.ComputeCombatPower)
                .Take(PlayerSaveProfile.FormationSlotCount)
                .ToList();

            for (int i = 0; i < ranked.Count; i++)
                save.DeployPetToSlot(ranked[i].InstanceId, i);

            flow.SaveActive();
            selectedSlotOrder = -1;
            selectedCandidateInstanceId = null;
            Refresh();
            ShowToast($"一键布阵完成！已按战力上阵 {ranked.Count} 只背包精灵。");
        }

        public void Refresh()
        {
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            var save = flow.ActiveSave;
            string activeFid = save.Tactics.ActiveFormationId;

            // 1. Official Fiery/Green Bitmap Digits for Total Combat Power & First-Strike Speed
            var deployed = save.GetDeployedPets();
            int totalPower = 0;
            int totalSpeed = 0;
            foreach (var (_, pet) in deployed)
            {
                totalPower += PetAssetCache.ComputeCombatPower(pet);
                totalSpeed += PetAssetCache.ComputeSpeed(pet);
            }
            RenderBitmapNumber(powerDigitImages, powerDigitSprites, totalPower);
            RenderBitmapNumber(speedDigitImages, speedDigitSprites, totalSpeed);

            // 2. Left 10 Official Formation Bars (ALL 10 unlocked & playable!)
            if (formationButtons != null)
            {
                foreach (var fb in formationButtons)
                {
                    if (fb == null) continue;
                    bool isCur = string.Equals(fb.FormationId, activeFid, StringComparison.Ordinal);
                    if (fb.BgImage != null)
                    {
                        if (barOnSprite != null && barOffSprite != null)
                        {
                            fb.BgImage.sprite = isCur ? barOnSprite : barOffSprite;
                            fb.BgImage.color = Color.white;
                        }
                    }
                    if (fb.TitleText != null)
                    {
                        fb.TitleText.text = fb.DisplayName;
                        fb.TitleText.color = isCur ? Color.white : new Color(0x4D / 255f, 0x3C / 255f, 0x3C / 255f, 1f);
                        // Selected bar has title raised to make room for bonus subtitle below
                        var rt = fb.TitleText.rectTransform;
                        rt.anchoredPosition = isCur ? new Vector2(88f, -4f) : new Vector2(88f, -18f);
                    }
                    if (fb.SubtitleText != null)
                    {
                        fb.SubtitleText.text = fb.BonusText;
                    }
                    if (fb.SubtitleRoot != null)
                    {
                        fb.SubtitleRoot.SetActive(isCur);
                    }
                }
            }

            // 3. Center 3x3 right-facing tactical grid
            if (gridCells != null)
            {
                foreach (var cell in gridCells)
                {
                    if (cell == null) continue;
                    int order = FindSlotOrderForScreenPos(activeFid, cell.Row, cell.ScreenCol);
                    bool active = order >= 0;

                    if (cell.Button != null) cell.Button.interactable = active;
                    if (cell.TileBg != null)
                    {
                        cell.TileBg.sprite = active ? tileActiveSprite : tileBlockedSprite;
                        cell.TileBg.color = Color.white;
                    }

                    if (!active)
                    {
                        if (cell.OrderNumberImage != null) cell.OrderNumberImage.enabled = false;
                        if (cell.PetOccupiedRoot != null) cell.PetOccupiedRoot.SetActive(false);
                        if (cell.SelectionBorder != null) cell.SelectionBorder.enabled = false;
                        continue;
                    }

                    string occupantId = save.Tactics.SlotPetInstanceIds[order];
                    var pet = save.FindPet(occupantId);
                    bool hasPet = pet != null && pet.StorageZone == PetStorageZone.Bag;

                    if (cell.SelectionBorder != null) cell.SelectionBorder.enabled = (selectedSlotOrder == order);

                    if (hasPet)
                    {
                        if (cell.OrderNumberImage != null) cell.OrderNumberImage.enabled = false;
                        if (cell.PetOccupiedRoot != null) cell.PetOccupiedRoot.SetActive(true);
                        if (cell.AvatarImage != null)
                        {
                            var av = assetCache != null ? assetCache.GetAvatar(pet.UnitId) : null;
                            cell.AvatarImage.sprite = av;
                            cell.AvatarImage.enabled = av != null;
                            cell.AvatarImage.color = pet.CurrentHp <= 0 ? new Color(1f, 0.55f, 0.55f, 1f) : Color.white;
                        }
                        if (cell.ElementIconImage != null)
                        {
                            var elSp = GetElementSprite(pet.UnitId);
                            cell.ElementIconImage.sprite = elSp;
                            cell.ElementIconImage.enabled = elSp != null;
                            if (cell.AttrRingImage != null) cell.AttrRingImage.enabled = elSp != null;
                        }
                        if (cell.LevelText != null)
                        {
                            cell.LevelText.text = pet.CurrentHp <= 0 ? $"lv{pet.Level}(伤)" : $"lv{pet.Level}";
                        }
                    }
                    else
                    {
                        if (cell.PetOccupiedRoot != null) cell.PetOccupiedRoot.SetActive(false);
                        if (cell.OrderNumberImage != null && orderSprites != null && order < orderSprites.Length && orderSprites[order] != null)
                        {
                            cell.OrderNumberImage.sprite = orderSprites[order];
                            cell.OrderNumberImage.enabled = true;
                        }
                        else if (cell.OrderNumberImage != null)
                        {
                            cell.OrderNumberImage.enabled = false;
                        }
                    }
                }
            }

            // 4. Right 4x4 candidate list (strictly Bag pets only!)
            bagCandidates.Clear();
            bagCandidates.AddRange(save.GetBagPets());
            if (candidateSortMode == 1)
                bagCandidates.Sort((a, b) => PetAssetCache.ComputeCombatPower(b).CompareTo(PetAssetCache.ComputeCombatPower(a)));
            else if (candidateSortMode == 2)
                bagCandidates.Sort((a, b) => b.Level.CompareTo(a.Level));

            int totalPages = Math.Max(1, (bagCandidates.Count + CandidatesPerPage - 1) / CandidatesPerPage);
            currentPage = Mathf.Clamp(currentPage, 0, totalPages - 1);
            if (pageText != null) pageText.text = $"{currentPage + 1}/{totalPages}";

            if (candidateSlots != null)
            {
                for (int i = 0; i < candidateSlots.Length; i++)
                {
                    var s = candidateSlots[i];
                    if (s == null) continue;
                    int idx = currentPage * CandidatesPerPage + i;
                    bool hasPet = idx < bagCandidates.Count;
                    if (hasPet)
                    {
                        var pet = bagCandidates[idx];
                        if (s.AvatarImage != null)
                        {
                            var av = assetCache != null ? assetCache.GetAvatar(pet.UnitId) : null;
                            s.AvatarImage.sprite = av;
                            s.AvatarImage.enabled = av != null;
                        }
                        if (s.ElementIconImage != null)
                        {
                            var elSp = GetElementSprite(pet.UnitId);
                            s.ElementIconImage.sprite = elSp;
                            s.ElementIconImage.enabled = elSp != null;
                            if (s.AttrRingImage != null) s.AttrRingImage.enabled = elSp != null;
                        }
                        if (s.LevelText != null) s.LevelText.text = $"lv{pet.Level}";
                        if (s.DeployedBadge != null) s.DeployedBadge.SetActive(save.IsPetDeployed(pet.InstanceId));
                        if (s.SelectionBorder != null)
                            s.SelectionBorder.enabled = string.Equals(selectedCandidateInstanceId, pet.InstanceId, StringComparison.Ordinal);
                        if (s.VipPlaceholderObject != null) s.VipPlaceholderObject.SetActive(false);
                        if (s.Button != null) s.Button.interactable = true;
                    }
                    else
                    {
                        if (s.AvatarImage != null) s.AvatarImage.enabled = false;
                        if (s.AttrRingImage != null) s.AttrRingImage.enabled = false;
                        if (s.ElementIconImage != null) s.ElementIconImage.enabled = false;
                        if (s.LevelText != null) s.LevelText.text = "";
                        if (s.DeployedBadge != null) s.DeployedBadge.SetActive(false);
                        if (s.SelectionBorder != null) s.SelectionBorder.enabled = false;
                        bool showVipPlaceholder = currentPage == 0 && i >= 12 && s.VipPlaceholderObject != null;
                        if (s.VipPlaceholderObject != null) s.VipPlaceholderObject.SetActive(showVipPlaceholder);
                        if (s.Button != null) s.Button.interactable = showVipPlaceholder;
                    }
                }
            }
        }

        Sprite GetElementSprite(int unitId)
        {
            if (elementIconSprites == null || elementIconSprites.Length == 0) return null;
            var tpl = PetAssetCache.GetTemplate(unitId);
            if (tpl == null) return null;
            int idx = (int)tpl.Element;
            return idx >= 0 && idx < elementIconSprites.Length ? elementIconSprites[idx] : null;
        }

        static void RenderBitmapNumber(Image[] slots, Sprite[] digits0To9, int value)
        {
            if (slots == null || slots.Length == 0 || digits0To9 == null || digits0To9.Length < 10) return;
            int clamped = Math.Max(0, value);
            string s = clamped.ToString();
            // Left-align value cleanly across available bitmap digit slots (matching official FightPower style without overlapping '?')
            if (s.Length > slots.Length)
                s = s.Substring(s.Length - slots.Length);
            for (int i = 0; i < slots.Length; i++)
            {
                var img = slots[i];
                if (img == null) continue;
                if (i < s.Length)
                {
                    int d = s[i] - '0';
                    if (d >= 0 && d <= 9 && digits0To9[d] != null)
                    {
                        img.sprite = digits0To9[d];
                        img.enabled = true;
                    }
                    else
                    {
                        img.enabled = false;
                    }
                }
                else
                {
                    img.enabled = false;
                }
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
