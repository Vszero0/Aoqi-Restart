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
    /// 1:1 Official Flash Tactics Formation Panel ("战术面板").
    /// Right-facing 3x3 grid matching Aoqi.Core.Grid.Screen(Side.A, cell), 6 classic formations (P/M/G/C/E/H),
    /// strictly synced with Bag pets (only Bag pets appear as candidates).
    /// </summary>
    public sealed class TacticsPanelController : MonoBehaviour
    {
        public const int CandidatesPerPage = 9;

        [System.Serializable]
        public sealed class GridCellRefs
        {
            public int Row;       // 0=top, 1=mid, 2=bot
            public int ScreenCol; // 0=left(back), 1=mid, 2=right(front)
            public Button Button;
            public Image TileBg;
            public Image AvatarImage;
            public TMP_Text OrderBadgeText;
            public TMP_Text NameText;
            public TMP_Text BlockedText;
            public Image SelectionBorder;
        }

        [System.Serializable]
        public sealed class FormationOptionRefs
        {
            public string FormationId;
            public Button Button;
            public Image BgImage;
            public TMP_Text LabelText;
        }

        [System.Serializable]
        public sealed class CandidateSlotRefs
        {
            public Button Button;
            public Image SlotBg;
            public Image AvatarImage;
            public TMP_Text NameText;
            public TMP_Text LevelText;
            public GameObject DeployedBadge;
        }

        [Header("Root & Chrome")]
        [SerializeField] GameObject panelRoot;
        [SerializeField] Button closeButton;
        [SerializeField] TMP_Text totalPowerText;
        [SerializeField] TMP_Text totalSpeedText;
        [SerializeField] TMP_Text formationBonusText;
        [SerializeField] TMP_Text toastText;
        [SerializeField] PetAssetCache assetCache;

        [Header("Left 6-Formation Bar")]
        [SerializeField] FormationOptionRefs[] formationButtons;
        [SerializeField] Sprite formPillOnSprite;
        [SerializeField] Sprite formPillOffSprite;

        [Header("Center 3x3 Tactical Grid (9 cells)")]
        [SerializeField] GridCellRefs[] gridCells;

        [Header("Right Bag Candidate List")]
        [SerializeField] CandidateSlotRefs[] candidateSlots;
        [SerializeField] Button prevPageButton;
        [SerializeField] Button nextPageButton;
        [SerializeField] TMP_Text pageText;
        [SerializeField] Button autoDeployButton;
        [SerializeField] Button openBagButton;
        [SerializeField] Button sortCandidatesButton;

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        public event Action OnClosed;
        public event Action OnOpenBagRequested;

        int selectedSlotOrder = -1; // 0..4 active order slot
        int currentPage;
        int candidateSortMode; // 0=默认, 1=战力, 2=等级
        float toastExpireTime;
        readonly List<OwnedPetInstance> bagCandidates = new();

        public void ConfigureOfficialStateSprites(Sprite pillOn, Sprite pillOff, Button sortBtn)
        {
            formPillOnSprite = pillOn;
            formPillOffSprite = pillOff;
            sortCandidatesButton = sortBtn;
        }

        public void Configure(
            GameObject root,
            Button closeBtn,
            TMP_Text powerTxt,
            TMP_Text speedTxt,
            TMP_Text bonusTxt,
            TMP_Text toastTxt,
            PetAssetCache cache,
            FormationOptionRefs[] formBtns,
            GridCellRefs[] cells9,
            CandidateSlotRefs[] candSlots,
            Button prevBtn,
            Button nextBtn,
            TMP_Text pageTxt,
            Button autoBtn,
            Button bagBtn)
        {
            panelRoot = root;
            closeButton = closeBtn;
            totalPowerText = powerTxt;
            totalSpeedText = speedTxt;
            formationBonusText = bonusTxt;
            toastText = toastTxt;
            assetCache = cache;
            formationButtons = formBtns;
            gridCells = cells9;
            candidateSlots = candSlots;
            prevPageButton = prevBtn;
            nextPageButton = nextBtn;
            pageText = pageTxt;
            autoDeployButton = autoBtn;
            openBagButton = bagBtn;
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
            if (openBagButton != null) openBagButton.onClick.AddListener(() => { CloseSilent(); OnOpenBagRequested?.Invoke(); });
            if (sortCandidatesButton != null) sortCandidatesButton.onClick.AddListener(OnSortCandidatesClicked);

            if (formationButtons != null)
            {
                foreach (var fb in formationButtons)
                {
                    if (fb?.Button == null) continue;
                    string fid = fb.FormationId;
                    fb.Button.onClick.AddListener(() => OnSelectFormation(fid));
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
            Refresh();
        }

        void OnSelectFormation(string formationId)
        {
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            if (save == null) return;
            if (save.SetFormation(formationId))
            {
                flow.SaveActive();
                selectedSlotOrder = -1;
                Refresh();
                ShowToast($"已切换为【{PetAssetCache.GetFormationName(formationId)}】（{PetAssetCache.GetFormationBonusDesc(formationId)}）");
            }
            else
            {
                ShowToast($"阵型【{PetAssetCache.GetFormationName(formationId)}】尚未解锁。");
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

            // If user already selected another active slot and clicks this slot -> swap them!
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
                    ShowToast($"已交换 {order + 1} 号位阵型站位！");
                    return;
                }
            }

            // Clicking the already-selected occupied slot undeploys it
            if (selectedSlotOrder == order && !string.IsNullOrEmpty(occupant))
            {
                var pet = save.FindPet(occupant);
                save.UndeploySlot(order);
                flow.SaveActive();
                selectedSlotOrder = -1;
                Refresh();
                ShowToast($"已将【{PetAssetCache.GetPetName(pet)}】从 {order + 1} 号位下阵。");
                return;
            }

            selectedSlotOrder = order;
            Refresh();
            ShowToast(!string.IsNullOrEmpty(occupant)
                ? $"已选中 {order + 1} 号位：点击其他阵位可换位，再次点击可下阵，或点击右侧背包精灵替换。"
                : $"已选中空闲 {order + 1} 号位：请点击右侧背包中的精灵上阵。");
        }

        void OnCandidateClicked(int localIdx)
        {
            int idx = currentPage * CandidatesPerPage + localIdx;
            if (idx < 0 || idx >= bagCandidates.Count) return;

            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            var pet = bagCandidates[idx];
            string name = PetAssetCache.GetPetName(pet);
            int curSlot = save.GetDeployedSlotIndex(pet.InstanceId);

            if (curSlot >= 0)
            {
                if (selectedSlotOrder >= 0 && selectedSlotOrder != curSlot)
                {
                    save.DeployPetToSlot(pet.InstanceId, selectedSlotOrder);
                    flow.SaveActive();
                    int dst = selectedSlotOrder;
                    selectedSlotOrder = -1;
                    Refresh();
                    ShowToast($"已将【{name}】调整至 {dst + 1} 号位。");
                }
                else
                {
                    save.UndeployPet(pet.InstanceId);
                    flow.SaveActive();
                    selectedSlotOrder = -1;
                    Refresh();
                    ShowToast($"已将【{name}】下阵。");
                }
                return;
            }

            // Undeployed Bag pet -> place in selected slot, or first empty slot, or replace slot 4
            int targetSlot = selectedSlotOrder;
            if (targetSlot < 0)
            {
                for (int i = 0; i < PlayerSaveProfile.FormationSlotCount; i++)
                {
                    if (string.IsNullOrEmpty(save.Tactics.SlotPetInstanceIds[i]))
                    {
                        targetSlot = i;
                        break;
                    }
                }
                if (targetSlot < 0) targetSlot = PlayerSaveProfile.FormationSlotCount - 1;
            }

            if (save.DeployPetToSlot(pet.InstanceId, targetSlot))
            {
                flow.SaveActive();
                selectedSlotOrder = -1;
                Refresh();
                ShowToast($"【{name}】已上阵至 {targetSlot + 1} 号位！");
            }
        }

        void OnSortCandidatesClicked()
        {
            candidateSortMode = (candidateSortMode + 1) % 3;
            currentPage = 0;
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

            // Clear current slots and deploy top 5 by combat power (preferring alive pets first)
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
            Refresh();
            ShowToast($"一键布阵完成！已按战力上阵 {ranked.Count} 只背包精灵。");
        }

        public void Refresh()
        {
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            var save = flow.ActiveSave;
            string activeFid = save.Tactics.ActiveFormationId;

            // 1. Header totals (derived from active deployed Bag pets)
            var deployed = save.GetDeployedPets();
            int totalPower = 0;
            int totalSpeed = 0;
            foreach (var (_, pet) in deployed)
            {
                totalPower += PetAssetCache.ComputeCombatPower(pet);
                totalSpeed += PetAssetCache.ComputeSpeed(pet);
            }
            if (totalPowerText != null) totalPowerText.text = $"{totalPower:N0}";
            if (totalSpeedText != null) totalSpeedText.text = $"先手值 {totalSpeed:N0} · 出战 {deployed.Count}/5";
            if (formationBonusText != null)
                formationBonusText.text = $"{PetAssetCache.GetFormationName(activeFid)}（{PetAssetCache.GetFormationBonusDesc(activeFid)}） · 右侧为前排";

            // 2. Left 6-formation buttons (genuine official ON/OFF pill sprites!)
            if (formationButtons != null)
            {
                foreach (var fb in formationButtons)
                {
                    if (fb == null) continue;
                    bool isCur = string.Equals(fb.FormationId, activeFid, StringComparison.Ordinal);
                    if (fb.BgImage != null)
                    {
                        if (formPillOnSprite != null && formPillOffSprite != null)
                        {
                            fb.BgImage.sprite = isCur ? formPillOnSprite : formPillOffSprite;
                            fb.BgImage.color = Color.white;
                        }
                        else
                        {
                            fb.BgImage.color = isCur ? new Color(1f, 0.90f, 0.45f, 1f) : new Color(0.75f, 0.80f, 0.90f, 0.85f);
                        }
                    }
                    if (fb.LabelText != null)
                    {
                        fb.LabelText.text = PetAssetCache.GetFormationName(fb.FormationId);
                        fb.LabelText.color = isCur ? new Color(0.32f, 0.16f, 0.02f, 1f) : new Color(0.18f, 0.22f, 0.28f, 1f);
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
                    if (cell.BlockedText != null) cell.BlockedText.gameObject.SetActive(!active);

                    if (!active)
                    {
                        if (cell.TileBg != null) cell.TileBg.color = new Color(0.35f, 0.38f, 0.46f, 0.55f);
                        if (cell.AvatarImage != null) cell.AvatarImage.enabled = false;
                        if (cell.OrderBadgeText != null) cell.OrderBadgeText.text = "";
                        if (cell.NameText != null) cell.NameText.text = "";
                        if (cell.SelectionBorder != null) cell.SelectionBorder.enabled = false;
                        continue;
                    }

                    string occupantId = save.Tactics.SlotPetInstanceIds[order];
                    var pet = save.FindPet(occupantId);
                    bool hasPet = pet != null && pet.StorageZone == PetStorageZone.Bag;

                    if (cell.TileBg != null) cell.TileBg.color = Color.white;
                    if (cell.OrderBadgeText != null) cell.OrderBadgeText.text = (order + 1).ToString();
                    if (cell.SelectionBorder != null) cell.SelectionBorder.enabled = (selectedSlotOrder == order);

                    if (hasPet)
                    {
                        if (cell.AvatarImage != null)
                        {
                            var av = assetCache != null ? assetCache.GetAvatar(pet.UnitId) : null;
                            cell.AvatarImage.sprite = av;
                            cell.AvatarImage.enabled = av != null;
                        }
                        if (cell.NameText != null)
                        {
                            string hpWarn = pet.CurrentHp <= 0 ? " <color=#FF6B6B>(濒危)</color>" : "";
                            cell.NameText.text = $"{PetAssetCache.GetPetName(pet)}{hpWarn}";
                        }
                    }
                    else
                    {
                        if (cell.AvatarImage != null) cell.AvatarImage.enabled = false;
                        if (cell.NameText != null) cell.NameText.text = "点击布阵";
                    }
                }
            }

            // 4. Right candidate list (strictly Bag pets only!)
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
                        if (s.NameText != null) s.NameText.text = PetAssetCache.GetPetName(pet);
                        if (s.LevelText != null) s.LevelText.text = $"Lv.{pet.Level}";
                        if (s.DeployedBadge != null) s.DeployedBadge.SetActive(save.IsPetDeployed(pet.InstanceId));
                        if (s.Button != null) s.Button.interactable = true;
                    }
                    else
                    {
                        if (s.AvatarImage != null) s.AvatarImage.enabled = false;
                        if (s.NameText != null) s.NameText.text = "";
                        if (s.LevelText != null) s.LevelText.text = "";
                        if (s.DeployedBadge != null) s.DeployedBadge.SetActive(false);
                        if (s.Button != null) s.Button.interactable = false;
                    }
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
