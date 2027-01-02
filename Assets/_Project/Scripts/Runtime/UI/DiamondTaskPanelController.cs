using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// Official 1:1 Classic 「钻石任务」 panel (`dailytask20200724/sst_main` + `dailytaskservice_res` + `OpenBoxPanel_Res`).
    /// Drives sustainable single-player daily/weekly Diamond rewards from real gameplay milestones
    /// (login, battle victory, wild capture, minigame, KingRoad/FiveKing challenge, styling/blind-box).
    /// </summary>
    public sealed class DiamondTaskPanelController : MonoBehaviour
    {
        const string AssetPrefix = "ui/diamond_task/";

        RectTransform root, frameLayer, coreLayer, optionalLayer;
        RectTransform listContent, progressFillRt, openBoxModal;
        TMP_Text diamondHeaderText, dailySummaryText, weeklySummaryText, toastText, openBoxBodyText;
        readonly List<MilestoneSlotWidgets> milestoneSlots = new();
        readonly List<GameObject> taskRowObjects = new();

        PetAssetCache cache;
        TMP_FontAsset cnFont;
        GameFlowManager flow;
        JObject layout;

        Sprite spPanelBg, spBtnClose, spBtnClaim, spStampClaimed, spMilestoneNode;
        Sprite spDiamondIcon, spWeeklyChest, spTaskCardBg, spTaskGo, spTaskDone;
        Sprite spOpenBoxBg, spBtnOpenBox;

        Action<string> onNavigateAction;
        Action onChanged;
        int pendingChestMilestone = -2; // 0..3 = daily milestone, 4 = weekly chest
        float toastTimer;

        sealed class MilestoneSlotWidgets
        {
            public int Index;
            public TMP_Text ReqLabel;
            public TMP_Text AmountLabel;
            public Image ActionImg;
            public Button ActionBtn;
            public TMP_Text ActionCaption;
            public Image StampImg;
            public Image IconImg;
        }

        public bool IsOpen => root != null && root.gameObject.activeSelf;
        public event Action OnClosed;

        PlayerSaveProfile Save => flow?.ActiveSave;

        internal void Bind(RectTransform stageRoot, PetAssetCache assets, TMP_FontAsset font,
            GameFlowManager gameFlow, Action<string> navigateAction, Action changedCallback)
        {
            cache = assets;
            cnFont = font;
            flow = gameFlow;
            onNavigateAction = navigateAction;
            onChanged = changedCallback;
            EnsureBound(stageRoot);
        }

        void Awake()
        {
            if (root != null) root.gameObject.SetActive(false);
        }

        void Update()
        {
            if (!IsOpen) return;
            if (toastTimer > 0f)
            {
                toastTimer -= Time.unscaledDeltaTime;
                if (toastTimer <= 0f && toastText != null)
                    toastText.transform.parent.gameObject.SetActive(false);
            }
            // Gentle pulse on claimable chest icons
            float pulse = 1f + 0.055f * Mathf.Sin(Time.unscaledTime * 5.2f);
            var data = Save != null ? DailyDiamondTaskService.EnsureCurrentPeriod(Save) : null;
            if (data == null) return;
            for (int i = 0; i < milestoneSlots.Count; i++)
            {
                var slot = milestoneSlots[i];
                bool ready = slot.Index == 4
                    ? (!data.ClaimedWeeklyChest && data.WeeklyActivePoints >= DailyDiamondTaskService.WeeklyChestRequiredPoints)
                    : (data.DailyActivePoints >= DailyDiamondTaskService.DailyMilestones[slot.Index].RequiredPoints
                       && !data.ClaimedDailyMilestones.Contains(slot.Index));
                if (slot.ActionBtn != null && slot.ActionBtn.gameObject.activeSelf)
                    slot.ActionBtn.transform.localScale = ready ? new Vector3(pulse, pulse, 1f) : Vector3.one;
            }
        }

        void EnsureBound(RectTransform stageRoot)
        {
            if (root != null || stageRoot == null || cache == null) return;
            LoadAssets();

            root = Node(stageRoot, "DiamondTaskPanel", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);

            // 3-layer subtraction hierarchy
            frameLayer = Node(root, "01_Frame_Static", 0, 0, 1920, 1120);
            coreLayer = Node(root, "02_Core_Classic", 0, 0, 1920, 1120);
            optionalLayer = Node(root, "03_Modern_Optional", 0, 0, 1920, 1120);

            // Full-screen translucent dimmer
            var dim = frameLayer.gameObject.AddComponent<Image>();
            dim.color = new Color(0.03f, 0.07f, 0.14f, 0.72f);
            dim.raycastTarget = true;

            var bgRect = ReadRect("panelBg", 52, 2, 1825, 1106);
            PlaceArt(frameLayer, "PanelBg", spPanelBg, bgRect[0], bgRect[1], bgRect[2], bgRect[3]);

            // Close button (official btn_close)
            var clRect = ReadRect("btnClose", 1761, 131, 67, 67);
            var closeImg = PlaceArt(coreLayer, "BtnClose", spBtnClose, clRect[0], clRect[1], clRect[2], clRect[3]);
            var closeBtn = MakeJuicyBtn(closeImg, Close);
            if (spBtnClose == null)
                MakeLabel(closeImg.rectTransform, "×", 0, 0, clRect[2], clRect[3], 38, Color.white, TextAlignmentOptions.Center, true);

            // Top-right player diamond pill + reset note
            var pill = MakeCardBg(coreLayer, "DiamondBadge", 1226, 132, 480, 56, new Color(0.05f, 0.17f, 0.34f, 0.85f));
            if (spDiamondIcon != null)
                PlaceArt(pill, "Icon", spDiamondIcon, 14, 6, 44, 44, true);
            diamondHeaderText = MakeLabel(pill, "当前钻石：0", 66, 0, 260, 56, 26, new Color(1f, 0.94f, 0.56f), TextAlignmentOptions.MidlineLeft, true);
            MakeLabel(pill, "每日0点重置", 322, 0, 148, 56, 20, new Color(0.72f, 0.89f, 1f), TextAlignmentOptions.MidlineRight, false);

            // Left Scrollable Task List inside official dark-blue viewport
            var vp = ReadRect("listViewport", 170, 240, 1016, 712);
            var scrollRt = Node(coreLayer, "TaskScroll", vp[0], vp[1], vp[2], vp[3]);
            scrollRt.gameObject.AddComponent<RectMask2D>();
            var scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36f;

            listContent = Node(scrollRt, "Content", 0, 0, vp[2], 720);
            listContent.anchorMin = new Vector2(0, 1);
            listContent.anchorMax = new Vector2(0, 1);
            listContent.pivot = new Vector2(0, 1);
            scroll.viewport = scrollRt;
            scroll.content = listContent;

            // Vertical active-point bar (grows upward from bottom milestone to top daily milestone!)
            var track = ReadRect("activeTrack", 1290, 412, 22, 412);
            var trackBg = MakeCardBg(coreLayer, "ActiveTrackBg", track[0], track[1], track[2], track[3], new Color(0.06f, 0.16f, 0.30f, 0.85f));
            progressFillRt = Node(trackBg, "Fill", 3, 3, track[2] - 6, 0);
            progressFillRt.anchorMin = new Vector2(0, 0);
            progressFillRt.anchorMax = new Vector2(1, 0);
            progressFillRt.pivot = new Vector2(0.5f, 0);
            progressFillRt.anchoredPosition = new Vector2(0, 3);
            progressFillRt.sizeDelta = new Vector2(-6, 0);
            var fillImg = progressFillRt.gameObject.AddComponent<Image>();
            fillImg.color = new Color(0.24f, 0.85f, 1f, 1f);

            // Right-side 5 milestone rows (0..3 = Daily 25/50/75/100; 4 = Weekly 350 Big Diamond Chest)
            BuildMilestoneSlots();

            // Bottom-right active-point summary card (replaces old seasonal '暑期' text cleanly)
            var footer = MakeCardBg(coreLayer, "ActiveSummaryCard", 1226, 900, 520, 96, new Color(0.06f, 0.18f, 0.36f, 0.90f));
            dailySummaryText = MakeLabel(footer, "今日活跃度：0 / 100", 20, 8, 300, 40, 24, new Color(1f, 0.93f, 0.48f), TextAlignmentOptions.MidlineLeft, true);
            weeklySummaryText = MakeLabel(footer, "本周累计活跃：0 / 350（周一重置）", 20, 50, 330, 38, 20, new Color(0.76f, 0.92f, 1f), TextAlignmentOptions.MidlineLeft, false);

            // 03_Modern_Optional: Quick jump from Diamond Task -> Cosmetic Blind Box!
            var goBb = MakeCardBg(optionalLayer, "BtnGoBlindBox", 1564, 916, 168, 64, new Color(0.18f, 0.56f, 0.96f, 1f));
            MakeLabel(goBb, "去抽盲盒 →", 0, 0, 168, 64, 23, Color.white, TextAlignmentOptions.Center, true);
            MakeJuicyBtn(goBb.GetComponent<Image>(), () => { Close(); onNavigateAction?.Invoke("blindbox"); });

            // Official OpenBox Chest Claim Modal (hidden until clicking a ready milestone chest)
            BuildOpenBoxModal();

            // Lightweight feedback toast banner
            var toastBg = MakeCardBg(coreLayer, "ToastBanner", 560, 1004, 800, 58, new Color(0.04f, 0.14f, 0.28f, 0.94f));
            toastText = MakeLabel(toastBg, "", 16, 0, 768, 58, 24, new Color(1f, 0.94f, 0.52f), TextAlignmentOptions.Center, true);
            toastBg.gameObject.SetActive(false);
        }

        void BuildMilestoneSlots()
        {
            milestoneSlots.Clear();
            var msArr = layout?["milestones"] as JArray;
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                float nodeX = 1250f, nodeY = 790f - i * 130f;
                float btnX = 1600f, btnY = 846f - i * 130f;
                if (msArr != null && i < msArr.Count)
                {
                    var m = msArr[i];
                    nodeX = (float)m["nodePos"][0];
                    nodeY = (float)m["nodePos"][1];
                    btnX = (float)m["btnPos"][0];
                    btnY = (float)m["btnPos"][1];
                }

                // Node pill on the left of the row
                var nodeImg = PlaceArt(coreLayer, $"MilestoneNode_{idx}", spMilestoneNode, nodeX - 24, nodeY - 12, 92, 62, true);
                string reqTxt = idx == 4 ? "周350" : DailyDiamondTaskService.DailyMilestones[idx].RequiredPoints.ToString();
                var reqLbl = MakeLabel(nodeImg.rectTransform, reqTxt, 0, 0, 92, 62, idx == 4 ? 19 : 22, Color.white, TextAlignmentOptions.Center, true);

                // Reward icon (Diamond for 0..3, Weekly Treasure Chest for 4) + amount label
                Sprite iconSp = idx == 4 ? spWeeklyChest : spDiamondIcon;
                float iw = idx == 4 ? 78f : 56f;
                float ih = idx == 4 ? 64f : 56f;
                var iconImg = PlaceArt(coreLayer, $"MilestoneIcon_{idx}", iconSp, btnX - 188, btnY - ih * 0.5f, iw, ih, true);
                int rewardAmt = idx == 4 ? DailyDiamondTaskService.WeeklyChestDiamondReward : DailyDiamondTaskService.DailyMilestones[idx].DiamondReward;
                var amtLbl = MakeLabel(coreLayer, idx == 4 ? $"周大礼\n×{rewardAmt}" : $"×{rewardAmt}",
                    btnX - 110, btnY - 34, 86, 68, idx == 4 ? 19 : 24, new Color(1f, 0.94f, 0.52f), TextAlignmentOptions.Center, true);

                // Claim action button (official vertical btn_claim)
                var btnImg = PlaceArt(coreLayer, $"BtnClaimMilestone_{idx}", spBtnClaim, btnX - 24, btnY - 52, 64, 104, true);
                var btn = MakeJuicyBtn(btnImg, () => OnMilestoneClicked(idx));
                var cap = spBtnClaim == null
                    ? MakeLabel(btnImg.rectTransform, "领\n取", 0, 0, 64, 104, 22, Color.white, TextAlignmentOptions.Center, true)
                    : null;

                // Official "已获得" seal (shown when claimed)
                var stampImg = PlaceArt(coreLayer, $"StampClaimed_{idx}", spStampClaimed, btnX - 42, btnY - 34, 102, 68, true);
                stampImg.gameObject.SetActive(false);

                milestoneSlots.Add(new MilestoneSlotWidgets
                {
                    Index = idx,
                    ReqLabel = reqLbl,
                    AmountLabel = amtLbl,
                    ActionImg = btnImg,
                    ActionBtn = btn,
                    ActionCaption = cap,
                    StampImg = stampImg,
                    IconImg = iconImg
                });
            }
        }

        void BuildOpenBoxModal()
        {
            openBoxModal = Node(coreLayer, "OpenBoxModal", 0, 0, 1920, 1120);
            var dim = openBoxModal.gameObject.AddComponent<Image>();
            dim.color = new Color(0.02f, 0.05f, 0.12f, 0.68f);
            dim.raycastTarget = true;

            var rBg = ReadRect("openboxBg", 384, 314, 1152, 526);
            PlaceArt(openBoxModal, "OpenBoxBg", spOpenBoxBg, rBg[0], rBg[1], rBg[2], rBg[3]);

            openBoxBodyText = MakeLabel(openBoxModal, "恭喜达成活跃度目标！打开宝箱领取钻石奖励！",
                rBg[0] + 140, rBg[1] + 296, rBg[2] - 280, 76, 28, new Color(1f, 0.96f, 0.72f), TextAlignmentOptions.Center, true);

            var rBtn = ReadRect("btnOpenbox", 878, 694, 181, 96);
            var openImg = PlaceArt(openBoxModal, "BtnConfirmOpenBox", spBtnOpenBox, rBtn[0], rBtn[1], rBtn[2], rBtn[3]);
            MakeJuicyBtn(openImg, ConfirmPendingChest);
            if (spBtnOpenBox == null)
                MakeLabel(openImg.rectTransform, "打 开", 0, 0, rBtn[2], rBtn[3], 30, Color.white, TextAlignmentOptions.Center, true);

            var cl = PlaceArt(openBoxModal, "BtnCloseOpenBox", spBtnClose, rBg[0] + rBg[2] - 110, rBg[1] + 44, 62, 62);
            MakeJuicyBtn(cl, () => openBoxModal.gameObject.SetActive(false));
            openBoxModal.gameObject.SetActive(false);
        }

        public void Open()
        {
            if (root == null) return;
            if (Save != null)
            {
                DailyDiamondTaskService.EnsureCurrentPeriod(Save);
                flow.SaveActive();
            }
            if (openBoxModal != null) openBoxModal.gameObject.SetActive(false);
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen) return;
            if (openBoxModal != null) openBoxModal.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        public bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (openBoxModal != null && openBoxModal.gameObject.activeSelf)
            {
                openBoxModal.gameObject.SetActive(false);
                return true;
            }
            Close();
            return true;
        }

        public void RefreshIfOpen()
        {
            if (IsOpen) Refresh();
        }

        public void Refresh()
        {
            if (root == null || Save == null) return;
            var data = DailyDiamondTaskService.EnsureCurrentPeriod(Save);

            if (diamondHeaderText != null)
                diamondHeaderText.text = $"当前钻石：{Save.GetCurrency(CurrencyIds.Diamond):N0}";
            if (dailySummaryText != null)
                dailySummaryText.text = $"今日活跃度：{data.DailyActivePoints} / {DailyDiamondTaskService.MaxDailyActiveCap}";
            if (weeklySummaryText != null)
                weeklySummaryText.text = $"本周累计：{data.WeeklyActivePoints} / {DailyDiamondTaskService.WeeklyChestRequiredPoints}（周一重置）";

            // Update vertical fill bar
            if (progressFillRt != null)
            {
                float ratio = Mathf.Clamp01(data.DailyActivePoints / (float)DailyDiamondTaskService.MaxDailyActiveCap);
                float trackH = ReadRect("activeTrack", 1290, 412, 22, 412)[3] - 6f;
                progressFillRt.sizeDelta = new Vector2(-6f, Mathf.Max(0f, trackH * ratio));
            }

            // Update 5 milestone slots
            foreach (var slot in milestoneSlots)
            {
                bool claimed = slot.Index == 4
                    ? data.ClaimedWeeklyChest
                    : data.ClaimedDailyMilestones.Contains(slot.Index);
                bool ready = slot.Index == 4
                    ? (!claimed && data.WeeklyActivePoints >= DailyDiamondTaskService.WeeklyChestRequiredPoints)
                    : (!claimed && data.DailyActivePoints >= DailyDiamondTaskService.DailyMilestones[slot.Index].RequiredPoints);

                slot.StampImg.gameObject.SetActive(claimed);
                slot.ActionBtn.gameObject.SetActive(!claimed);
                if (!claimed)
                {
                    slot.ActionImg.color = ready ? Color.white : new Color(0.55f, 0.62f, 0.72f, 0.78f);
                }
            }

            RebuildTaskRows(data);
        }

        void RebuildTaskRows(DailyDiamondTaskSaveData data)
        {
            for (int i = 0; i < taskRowObjects.Count; i++)
                if (taskRowObjects[i] != null) Destroy(taskRowObjects[i]);
            taskRowObjects.Clear();

            // Order: Claimable first -> Incomplete -> Claimed last!
            var ordered = new List<DailyTaskDef>(DailyDiamondTaskService.Tasks);
            ordered.Sort((a, b) =>
            {
                int Rank(DailyTaskDef d)
                {
                    if (DailyDiamondTaskService.IsTaskClaimed(data, d.Id)) return 2;
                    return DailyDiamondTaskService.IsTaskCompleted(data, d) ? 0 : 1;
                }
                int r = Rank(a).CompareTo(Rank(b));
                return r != 0 ? r : Array.IndexOf(DailyDiamondTaskService.Tasks, a).CompareTo(Array.IndexOf(DailyDiamondTaskService.Tasks, b));
            });

            const float rowH = 128f;
            const float gap = 12f;
            float y = 8f;
            for (int i = 0; i < ordered.Count; i++)
            {
                var def = ordered[i];
                int prog = DailyDiamondTaskService.GetProgress(data, def.Id);
                bool completed = prog >= def.TargetCount;
                bool claimed = DailyDiamondTaskService.IsTaskClaimed(data, def.Id);

                var rowRt = Node(listContent, $"TaskRow_{def.Id}", 14, y, 988, rowH);
                taskRowObjects.Add(rowRt.gameObject);

                var bg = rowRt.gameObject.AddComponent<Image>();
                if (spTaskCardBg != null)
                {
                    bg.sprite = spTaskCardBg;
                    bg.type = Image.Type.Simple;
                    bg.color = claimed ? new Color(0.76f, 0.82f, 0.90f, 0.82f) : Color.white;
                }
                else
                {
                    bg.color = claimed ? new Color(0.14f, 0.24f, 0.38f, 0.85f) : new Color(0.12f, 0.36f, 0.64f, 0.95f);
                }

                // Left diamond/emblem badge
                var badge = MakeCardBg(rowRt, "IconBadge", 28, 22, 84, 84,
                    completed ? new Color(0.10f, 0.52f, 0.44f, 0.92f) : new Color(0.08f, 0.24f, 0.48f, 0.92f));
                if (spDiamondIcon != null)
                    PlaceArt(badge, "Gem", spDiamondIcon, 12, 12, 60, 60, true);

                // Title + Description
                MakeLabel(rowRt, def.Title, 134, 16, 440, 42, 27, new Color(0.08f, 0.19f, 0.36f), TextAlignmentOptions.MidlineLeft, true);
                MakeLabel(rowRt, def.Description, 134, 62, 480, 44, 20, new Color(0.16f, 0.30f, 0.48f), TextAlignmentOptions.MidlineLeft, false);

                // Progress & Reward pills
                string rewardTxt = def.DirectDiamonds > 0
                    ? $"+{def.ActivePoints} 活跃  |  💎+{def.DirectDiamonds}"
                    : $"+{def.ActivePoints} 活跃";
                var rewPill = MakeCardBg(rowRt, "RewardPill", 572, 18, 232, 42, new Color(0.07f, 0.22f, 0.42f, 0.90f));
                MakeLabel(rewPill, rewardTxt, 6, 0, 220, 42, 19, new Color(1f, 0.94f, 0.52f), TextAlignmentOptions.Center, true);

                var progPill = MakeCardBg(rowRt, "ProgPill", 572, 68, 232, 40,
                    completed ? new Color(0.10f, 0.54f, 0.32f, 0.92f) : new Color(0.16f, 0.28f, 0.44f, 0.85f));
                MakeLabel(progPill, completed ? $"已达成 ({prog}/{def.TargetCount})" : $"进度 {prog}/{def.TargetCount}",
                    0, 0, 232, 40, 20, Color.white, TextAlignmentOptions.Center, true);

                // Right action slot: Claimed Stamp / Claim Button / Go Button
                if (claimed)
                {
                    if (spTaskDone != null)
                        PlaceArt(rowRt, "DoneStamp", spTaskDone, 834, 14, 124, 100, true);
                    else
                        MakeLabel(rowRt, "已领取", 826, 26, 138, 76, 24, new Color(0.35f, 0.65f, 0.45f), TextAlignmentOptions.Center, true);
                }
                else if (completed)
                {
                    var claimCard = MakeCardBg(rowRt, "BtnClaimTask", 826, 28, 138, 72, new Color(0.98f, 0.58f, 0.12f, 1f));
                    MakeLabel(claimCard, "领取奖励", 0, 0, 138, 72, 24, Color.white, TextAlignmentOptions.Center, true);
                    string tid = def.Id;
                    MakeJuicyBtn(claimCard.GetComponent<Image>(), () => OnClaimTaskClicked(tid));
                }
                else
                {
                    string act = def.GoAction;
                    if (spTaskGo != null)
                    {
                        var goImg = PlaceArt(rowRt, "BtnGoTask", spTaskGo, 838, 12, 114, 104, true);
                        MakeJuicyBtn(goImg, () => { Close(); onNavigateAction?.Invoke(act); });
                    }
                    else
                    {
                        var goCard = MakeCardBg(rowRt, "BtnGoTask", 826, 28, 138, 72, new Color(0.16f, 0.54f, 0.94f, 1f));
                        MakeLabel(goCard, "前 往", 0, 0, 138, 72, 25, Color.white, TextAlignmentOptions.Center, true);
                        MakeJuicyBtn(goCard.GetComponent<Image>(), () => { Close(); onNavigateAction?.Invoke(act); });
                    }
                }

                y += rowH + gap;
            }
            listContent.sizeDelta = new Vector2(listContent.sizeDelta.x, Mathf.Max(712f, y + 12f));
        }

        void OnClaimTaskClicked(string taskId)
        {
            if (Save == null) return;
            var res = DailyDiamondTaskService.ClaimTask(Save, taskId);
            if (!res.Success)
            {
                ShowToast(res.Message);
                return;
            }
            flow.SaveActive();
            ShowToast(res.Message);
            Refresh();
            onChanged?.Invoke();
        }

        void OnMilestoneClicked(int idx)
        {
            if (Save == null) return;
            var data = DailyDiamondTaskService.EnsureCurrentPeriod(Save);
            if (idx == 4)
            {
                if (data.ClaimedWeeklyChest) { ShowToast("本周钻石大宝箱已领取。"); return; }
                if (data.WeeklyActivePoints < DailyDiamondTaskService.WeeklyChestRequiredPoints)
                {
                    ShowToast($"本周累计活跃度还差 {DailyDiamondTaskService.WeeklyChestRequiredPoints - data.WeeklyActivePoints} 点即可开启 200 钻石大宝箱！");
                    return;
                }
                pendingChestMilestone = 4;
                openBoxBodyText.text = $"本周活跃度已达 {DailyDiamondTaskService.WeeklyChestRequiredPoints}！\n点击开启即可领取 钻石 ×{DailyDiamondTaskService.WeeklyChestDiamondReward}";
                openBoxModal.SetAsLastSibling();
                openBoxModal.gameObject.SetActive(true);
                return;
            }

            var def = DailyDiamondTaskService.DailyMilestones[idx];
            if (data.ClaimedDailyMilestones.Contains(idx)) { ShowToast("今日该宝箱已领取。"); return; }
            if (data.DailyActivePoints < def.RequiredPoints)
            {
                ShowToast($"今日活跃度还差 {def.RequiredPoints - data.DailyActivePoints} 点即可领取 钻石 ×{def.DiamondReward}！");
                return;
            }
            pendingChestMilestone = idx;
            openBoxBodyText.text = $"今日活跃度已达 {def.RequiredPoints} 点！\n点击开启即可领取 钻石 ×{def.DiamondReward}";
            openBoxModal.SetAsLastSibling();
            openBoxModal.gameObject.SetActive(true);
        }

        void ConfirmPendingChest()
        {
            if (Save == null || pendingChestMilestone < 0) return;
            DailyTaskClaimResult res = pendingChestMilestone == 4
                ? DailyDiamondTaskService.ClaimWeeklyChest(Save)
                : DailyDiamondTaskService.ClaimDailyMilestone(Save, pendingChestMilestone);
            pendingChestMilestone = -2;
            openBoxModal.gameObject.SetActive(false);
            if (res.Success)
            {
                flow.SaveActive();
                onChanged?.Invoke();
            }
            ShowToast(res.Message);
            Refresh();
        }

        void ShowToast(string msg)
        {
            if (toastText == null || string.IsNullOrEmpty(msg)) return;
            toastText.text = msg;
            toastText.transform.parent.SetAsLastSibling();
            toastText.transform.parent.gameObject.SetActive(true);
            toastTimer = 3.2f;
        }

        void LoadAssets()
        {
            string layoutPath = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "ui", "diamond_task", "layout.json");
            if (File.Exists(layoutPath))
                layout = JObject.Parse(File.ReadAllText(layoutPath));

            spPanelBg = cache.LoadExternalSprite(AssetPrefix + "panel_bg.png");
            spBtnClose = cache.LoadExternalSprite(AssetPrefix + "btn_close.png");
            spBtnClaim = cache.LoadExternalSprite(AssetPrefix + "btn_claim.png");
            spStampClaimed = cache.LoadExternalSprite(AssetPrefix + "stamp_claimed.png");
            spMilestoneNode = cache.LoadExternalSprite(AssetPrefix + "milestone_node.png");
            spDiamondIcon = cache.LoadExternalSprite(AssetPrefix + "diamond_icon.png");
            spWeeklyChest = cache.LoadExternalSprite(AssetPrefix + "weekly_chest.png");
            spTaskCardBg = cache.LoadExternalSprite(AssetPrefix + "task_card_bg.png");
            spTaskGo = cache.LoadExternalSprite(AssetPrefix + "task_state_1.png");
            spTaskDone = cache.LoadExternalSprite(AssetPrefix + "task_state_2.png");
            spOpenBoxBg = cache.LoadExternalSprite(AssetPrefix + "openbox_bg.png");
            spBtnOpenBox = cache.LoadExternalSprite(AssetPrefix + "btn_openbox.png");
        }

        float[] ReadRect(string key, float x, float y, float w, float h)
        {
            if (layout?[key] is JArray arr && arr.Count >= 4)
                return new[] { (float)arr[0], (float)arr[1], (float)arr[2], (float)arr[3] };
            return new[] { x, y, w, h };
        }

        static Image PlaceArt(Transform parent, string name, Sprite sprite, float x, float y, float w, float h, bool preserveAspect = false)
        {
            var rt = Node(parent, name, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = preserveAspect;
            img.color = sprite != null ? Color.white : new Color(0.14f, 0.28f, 0.48f, 0.9f);
            return img;
        }

        static RectTransform MakeCardBg(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var rt = Node(parent, name, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return rt;
        }

        TMP_Text MakeLabel(Transform parent, string text, float x, float y, float w, float h, float size,
            Color color, TextAlignmentOptions align, bool bold)
        {
            var rt = Node(parent, "Text", x, y, w, h);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = cnFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.raycastTarget = false;
            return t;
        }

        static Button MakeJuicyBtn(Image target, Action onClick)
        {
            var btn = target.gameObject.AddComponent<Button>();
            btn.targetGraphic = target;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick?.Invoke());
            OfficialUiHoverManager.AttachJuicyButton(btn, 1.07f, 0.96f, 2f, null,
                centerPivot: true, brightOnHover: true, preserveAspect: target.preserveAspect);
            return btn;
        }
    }
}
