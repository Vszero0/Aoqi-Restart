using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    /// <summary>Flash sst_main stage, illustrated DiamondTaskItem cards and OpenBoxPanel.</summary>
    public sealed partial class DiamondTaskPanelController : MonoBehaviour
    {
        const string AssetPrefix = "ui/diamond_task/";
        const float RowStep = 158f, ViewHeight = 782f, TrackBottom = 922f;
        // Daily trays, bottom to top. The separate weekly chest is never a fill target.
        static readonly float[] DailyCenters = { 841f, 712f, 584f, 454f };
        static readonly Color Blue = new Color32(0, 70, 179, 255);
        static readonly Color Yellow = new Color32(255, 252, 51, 255);

        RectTransform root, coreLayer, openBoxModal;
        ScrollRect scroll;
        Button up, down, collectAll;
        TMP_Text weeklyLabel;
        CurrencyEffects currency;
        Action<RewardGrantResult> receipt;
        Image progressFill;
        TMP_Text claimedCount, toastText, openBoxBodyText;
        Image[] todayDigits, weekDigits;
        readonly Sprite[] orange = new Sprite[10], aqua = new Sprite[10];
        readonly List<TaskRow> rows = new();
        readonly List<RewardSlot> rewards = new();
        Sprite card, goldCard, diamond;
        PetAssetCache cache;
        TMP_FontAsset cnFont;
        GameFlowManager flow;
        Action<string> onNavigateAction;
        Action onChanged;
        DateTime displayedDay;
        float toastTimer;
        RewardSlot pendingChest;
        DiamondUi.Wallet wallet;

        sealed class TaskRow
        {
            public DailyTaskDef Def;
            public Image Card, Scene, TitleArt;
            public TMP_Text Progress, Description, Title;
            public GameObject Replace, Points;
            public TMP_Text Capped;
            public GameObject Go, Claim, Done;
        }

        sealed class RewardSlot
        {
            public int Index, Required, Amount;
            public bool Weekly;
            public Image Icon;
            public GameObject Locked, Ready, Stamp;

            public int Points(DailyDiamondTaskSaveData data) =>
                Weekly ? (data.PendingWeeks.Count > 0 ? Required : data.WeeklyActivePoints) : data.DailyActivePoints;

            public bool Claimed(DailyDiamondTaskSaveData data) =>
                Weekly ? data.PendingWeeks.Count == 0 && data.ClaimedWeeklyChest : data.ClaimedDailyMilestones.Contains(Index);
        }

        public bool IsOpen => root != null && root.gameObject.activeSelf;
        public event Action OnClosed;
        PlayerSaveProfile Save => flow?.ActiveSave;

        internal void Bind(RectTransform stageRoot, PetAssetCache assets, TMP_FontAsset font,
            GameFlowManager gameFlow, Action<string> navigateAction, Action changedCallback, DiamondUi diamonds,
            CurrencyEffects effects, Action<RewardGrantResult> showReceipt)
        {
            currency = effects;
            receipt = showReceipt;
            cache = assets;
            cnFont = font;
            flow = gameFlow;
            onNavigateAction = navigateAction;
            onChanged = changedCallback;
            if (root != null || stageRoot == null || cache == null) return;

            root = Node(stageRoot, "DiamondTaskPanel", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);
            var frame = Node(root, "01_Frame_Static", 0, 0, 1920, 1120);
            coreLayer = Node(root, "02_Core_Classic", 0, 0, 1920, 1120);
            Node(root, "03_Modern_Optional", 0, 0, 1920, 1120);
            frame.gameObject.AddComponent<Image>().color = new Color32(4, 21, 56, 153);

            Art(frame, "Panel", Load("classic/panel"), 0, 0, 1920, 1120);
            var close = Load("btn_close");
            Clickable(Art(coreLayer, "Close", close, 1761, 131, 67, 67), Close);
            Label(coreLayer, "每日 00:00 重置", 1226, 141, 360, 46, 28, Yellow);
            diamond = Load("diamond_icon");
            for (int i = 0; i < 10; i++)
            {
                orange[i] = Load($"classic/orange_{i}");
                aqua[i] = Load($"classic/aqua_{i}");
            }

            BuildList();
            BuildRewards();
            wallet = diamonds.CreateWallet(coreLayer, 183, 126);
            var claimAll = Load("classic/claim_all");
            var collect = Art(coreLayer, "ClaimAll", claimAll ?? cache.LoadExternalSprite("ui/kingroad/button.png"),
                472, 127, 178, 66);
            if (claimAll == null)
                Label(collect.transform, "一键领取", 0, 0, 178, 66, 32, Color.white, new Color32(153, 58, 8, 255));
            collectAll = Clickable(collect, ClaimAll);
            BuildOpenBox(close);
            BuildReveal();
            var toast = diamonds.Plate(coreLayer, 100, 26, 400, 65);
            toastText = Label(toast, "", 16, 0, 368, 65, 28, Color.white);
            toastText.transform.parent.gameObject.SetActive(false);
        }

        void BuildList()
        {
            var view = Node(coreLayer, "TaskScroll", 173.5f, 237, 806, ViewHeight);
            view.gameObject.AddComponent<Image>().color = Color.clear;
            view.gameObject.AddComponent<RectMask2D>();
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 52f;
            scroll.viewport = view;
            float height = Mathf.Max(ViewHeight, DailyDiamondTaskService.BoardSize * RowStep - 8);
            scroll.content = Node(view, "Content", 0, 0, 806, height);

            card = Load("task_card_bg");
            goldCard = Load("classic/task_gold");
            var points = Load("classic/points");
            var go = Load("task_state_1");
            var claim = Load("classic/task_claim");
            var done = Load("task_state_2");
            var replace = Load("classic/replace");
            var replaceButton = replace ?? cache.LoadExternalSprite("ui/proficient/round_blue.png")
                ?? cache.LoadExternalSprite("ui/kingroad/button.png");
            for (int i = 0; i < DailyDiamondTaskService.BoardSize; i++)
            {
                var bg = Art(scroll.content, "Task" + i, card, 0, rows.Count * RowStep, 806, 152);
                var rt = bg.rectTransform;
                var row = new TaskRow
                {
                    Card = bg,
                    Scene = Art(rt, "Scene", Load("classic/daily_login"), 0, 1, 300, 150),
                    TitleArt = Art(rt, "Title", null, 10, 95, 276, 56),
                    Title = Label(rt, "", 5, 95, 284, 52, 32, new Color32(255, 222, 80, 255), new Color32(75, 34, 10, 255)),
                    Description = Label(rt, "", 304, 20, 282, 68, 27, Color.white, new Color32(16, 33, 68, 255)),
                    Progress = Label(rt, "", 583, 12, 76, 72, 23, Color.white, new Color32(20, 38, 94, 255))
                };
                row.Scene.fillMethod = Image.FillMethod.Vertical;
                row.Scene.fillOrigin = (int)Image.OriginVertical.Top;
                row.Title.fontStyle = FontStyles.Bold;
                row.Description.fontSizeMin = 19;
                var swap = Art(rt, "Replace", replaceButton, 5, 6, 98, 46);
                if (replace == null)
                    Label(swap.transform, "换一项", 0, 0, 98, 46, 22, Color.white, Blue);
                Clickable(swap, () => Replace(row.Def.Id));
                row.Replace = swap.gameObject;

                var pointsGroup = Node(rt, "Points", 0, 0, 806, 152);
                row.Points = pointsGroup.gameObject;
                Number(pointsGroup, orange, 329, 99, 74, 35, DailyDiamondTaskService.TaskPoints);
                Art(pointsGroup, "ActiveLabel", points, 404, 99, 130, 34);
                row.Capped = Label(rt, "今日活跃已满", 306, 96, 243, 43, 25, Yellow, Blue);
                Art(rt, "Diamond", diamond, 561, 88, 54, 54);
                Label(rt, $"×{DailyDiamondTaskService.TaskDiamonds}", 607, 94, 60, 45, 26, Yellow, Blue);
                var goImage = Art(rt, "Go", go, 678, 18, 115, 115);
                var claimImage = Art(rt, "Claim", claim, 678, 18, 115, 115);
                Clickable(goImage, () => Navigate(row.Def.GoAction));
                Clickable(claimImage, () => ClaimTask(row.Def.Id));
                row.Go = goImage.gameObject;
                row.Claim = claimImage.gameObject;
                row.Done = Art(rt, "Done", done, 670, 19, 130, 111, true).gameObject;
                rows.Add(row);
            }

            up = ScrollButton("up", 527, 1);
            down = ScrollButton("down", 658, -1);
            scroll.onValueChanged.AddListener(_ => UpdateArrows());
            Label(coreLayer, "每日免费换一项", 305, 196, 390, 32, 22, Blue);
            Label(coreLayer, "已领", 1011, 584, 105, 32, 23, Blue);
            claimedCount = Label(coreLayer, "", 1011, 615, 105, 34, 26, Blue);
        }

        Button ScrollButton(string name, float y, int direction)
        {
            var sp = cache.LoadExternalSprite($"paperdoll/ui/collections/{name}.png");
            var arrow = Art(coreLayer, name, sp, 1019, y, 88, 56, true);
            var button = Clickable(arrow, () =>
            {
                float range = scroll.content.rect.height - ViewHeight;
                if (range <= 0) return;
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + direction * RowStep / range);
                UpdateArrows();
            }, false);
            var colors = button.colors;
            colors.disabledColor = new Color(0.45f, 0.6f, 0.7f, 0.45f);
            button.colors = colors;
            return button;
        }

        void UpdateArrows()
        {
            float offset = scroll.content.anchoredPosition.y;
            up.interactable = offset > 0.5f;
            down.interactable = offset < scroll.content.rect.height - ViewHeight - 0.5f;
        }

        void BuildRewards()
        {
            progressFill = Art(coreLayer, "DailyFill", Load("classic/active_fill"),
                1283.4f, DailyCenters[^1], 14, TrackBottom - DailyCenters[^1]);
            progressFill.type = Image.Type.Filled;
            progressFill.fillMethod = Image.FillMethod.Vertical;
            progressFill.fillOrigin = (int)Image.OriginVertical.Bottom;

            var node = Load("classic/node");
            var ready = Load("classic/claim_ready");
            var locked = Load("classic/claim_locked");
            var seal = Load("stamp_claimed");
            foreach (var milestone in DailyDiamondTaskService.DailyMilestones)
                rewards.Add(new RewardSlot { Index = milestone.Index, Required = milestone.RequiredPoints, Amount = milestone.DiamondReward });
            rewards.Add(new RewardSlot
            {
                Weekly = true, Required = DailyDiamondTaskService.WeeklyChestRequiredPoints,
                Amount = DailyDiamondTaskService.WeeklyChestDiamondReward
            });

            foreach (var slot in rewards)
            {
                float y = slot.Weekly ? 320 : DailyCenters[slot.Index];
                if (slot.Weekly)
                {
                    Clickable(Art(coreLayer, "WeeklyChest", Load("weekly_chest"), 1207, 256, 132, 117, true),
                        () => ShowChest(slot));
                    weeklyLabel = Label(coreLayer, "每周宝箱", 1164, 358, 217, 36, 26, Color.white, Blue);
                }
                else
                {
                    Art(coreLayer, "Node", node, 1248, y - 42, 85, 85);
                    Number(coreLayer, orange, 1247, y - 17, 86, 34, slot.Required);
                }
                slot.Icon = Art(coreLayer, "Diamond", diamond, 1367, y - 56, 97, 97);
                Clickable(slot.Icon, () => ShowChest(slot), false);
                Label(coreLayer, slot.Weekly ? $"×{slot.Amount}+" : $"×{slot.Amount}", 1450, y - 26, 94, 55, slot.Weekly ? 32 : 35, Yellow);
                var grey = Art(coreLayer, "Locked", locked, 1574, y - 52, 63, 105);
                var glow = Art(coreLayer, "Ready", ready, 1564, y - 62, 83, 125);
                Clickable(grey, () => ShowChest(slot), false);
                Clickable(glow, () => ShowChest(slot));
                slot.Locked = grey.gameObject;
                slot.Ready = glow.gameObject;
                slot.Stamp = Art(coreLayer, "Claimed", seal, 1549, y - 60, 104, 119, true).gameObject;
            }
            Label(coreLayer, "本周活跃值", 1310, 899, 156, 46, 25, Blue);
            weekDigits = Number(coreLayer, orange, 1475, 905, 80, 33, 0);
            Label(coreLayer, "/", 1557, 898, 22, 46, 29, Blue);
            Number(coreLayer, orange, 1580, 905, 80, 33, DailyDiamondTaskService.WeeklyChestRequiredPoints);
            todayDigits = Number(coreLayer, aqua, 1480, 974, 110, 43, 0);
            Number(coreLayer, aqua, 1611, 974, 102, 43, DailyDiamondTaskService.MaxDailyActiveCap);
        }

        void BuildOpenBox(Sprite close)
        {
            openBoxModal = Node(coreLayer, "OpenBoxModal", 0, 0, 1920, 1120);
            openBoxModal.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.05f, 0.12f, 0.68f);
            Art(openBoxModal, "OpenBoxBg", Load("openbox_bg"), 384, 314, 1152, 526);
            openBoxBodyText = Label(openBoxModal, "", 660, 660, 600, 35, 24, Color.white, Blue);
            Clickable(Art(openBoxModal, "Confirm", Load("btn_openbox"), 878, 694, 181, 96), ConfirmChest);
            Clickable(Art(openBoxModal, "Cancel", close, 1284, 330, 62, 62), HideChest);
            HideChest();
        }

        public void Open()
        {
            if (root == null || Save == null) return;
            HideChest();
            toastText.transform.parent.gameObject.SetActive(false);
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            wallet.Set(Save.GetCurrency(CurrencyIds.Diamond), true);
            Refresh();
            flow.SaveActive();
            ScrollToTop();
        }

        void ScrollToTop()
        {
            scroll.StopMovement();
            scroll.content.anchoredPosition = Vector2.zero;
            UpdateArrows();
        }

        public void Close()
        {
            if (!IsOpen) return;
            if (opening != null) { FinishReveal(); return; }
            HideChest();
            root.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        bool RefreshIfDayChanged()
        {
            if (DateTime.Today == displayedDay) return false;
            HideChest();
            toastText.transform.parent.gameObject.SetActive(false);
            Refresh();
            flow.SaveActive();
            ScrollToTop();
            onChanged?.Invoke();
            return true;
        }

        void Update()
        {
            if (!IsOpen || Save == null) return;
            if (opening != null) { if (reveal.gameObject.activeSelf) TickReveal(); return; }
            if (RefreshIfDayChanged()) return;
            if (toastTimer > 0 && (toastTimer -= Time.unscaledDeltaTime) <= 0)
                toastText.transform.parent.gameObject.SetActive(false);
        }

        void Navigate(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            Close();
            onNavigateAction?.Invoke(action);
        }

        public bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (opening != null) FinishReveal();
            else if (openBoxModal.gameObject.activeSelf) HideChest();
            else Close();
            return true;
        }

        public void RefreshIfOpen()
        {
            if (IsOpen && opening == null && !RefreshIfDayChanged()) Refresh();
        }

        public void Refresh()
        {
            if (root == null || Save == null) return;
            var now = DateTime.Now;
            displayedDay = now.Date;
            var data = DailyDiamondTaskService.EnsureCurrentPeriod(Save, now);
            wallet.Set(Save.GetCurrency(CurrencyIds.Diamond));
            weeklyLabel.text = data.PendingWeeks.Count == 0 ? "每周宝箱" : $"往期宝箱 ×{data.PendingWeeks.Count}";
            collectAll.interactable = DailyDiamondTaskService.DailyClaimable(data) > 0;
            collectAll.image.color = collectAll.interactable ? Color.white : new Color(.62f, .65f, .72f);
            int index = 0;
            foreach (var def in DailyDiamondTaskService.Today(data))
            {
                var row = rows[index++];
                if (row.Def == def) continue;
                row.Def = def;
                // Titles follow the task, even when multiple tasks share one scene.
                row.TitleArt.sprite = Load($"classic/{def.Id}_title");
                row.TitleArt.enabled = row.TitleArt.sprite != null;
                row.Title.enabled = !row.TitleArt.enabled;
                row.Title.text = def.Title;
                row.Description.text = def.Description;
                string art = def.Kind switch
                {
                    DailyTaskKind.Battle => "daily_battle_win",
                    DailyTaskKind.TalkDing or DailyTaskKind.TalkDragon => "daily_chat",
                    _ => def.Id
                };
                var scene = Load($"classic/{art}_art");
                // Legacy packs include the old title in the lower third of the image.
                row.Scene.type = scene != null ? Image.Type.Simple : Image.Type.Filled;
                row.Scene.fillAmount = scene != null ? 1f : .635f;
                row.Scene.sprite = scene ?? Load($"classic/{art}") ?? Load("classic/daily_login");
            }
            SetDigits(todayDigits, aqua, data.DailyActivePoints);
            SetDigits(weekDigits, orange, data.WeeklyActivePoints);
            progressFill.fillAmount = FillAt(data.DailyActivePoints);
            foreach (var slot in rewards)
            {
                bool claimed = slot.Claimed(data);
                bool ready = slot.Points(data) >= slot.Required;
                slot.Icon.color = ready && !claimed ? Color.white : new Color(.6f, .67f, .8f);
                slot.Stamp.SetActive(claimed);
                slot.Ready.SetActive(!claimed && ready);
                slot.Locked.SetActive(!claimed && !ready);
            }

            // Keep the same six rows and listeners. Stable order within each state.
            int claimedTasks = 0, position = 0;
            for (int rank = 0; rank < 3; rank++)
            {
                foreach (var row in rows)
                {
                    var def = row.Def;
                    bool claimed = DailyDiamondTaskService.IsTaskClaimed(data, def.Id);
                    bool complete = DailyDiamondTaskService.IsTaskCompleted(data, def);
                    if (rank != (claimed ? 2 : complete ? 0 : 1)) continue;
                    if (claimed) claimedTasks++;
                    row.Card.rectTransform.anchoredPosition = new Vector2(0, 1 - position++ * RowStep);
                    row.Card.sprite = complete && !claimed ? goldCard : card;
                    row.Replace.SetActive(!complete && !claimed && !data.Replaced &&
                        def.Kind != DailyTaskKind.Login && def.Kind != DailyTaskKind.Battle);
                    bool capped = !claimed && data.DailyActivePoints >= DailyDiamondTaskService.MaxDailyActiveCap;
                    row.Points.SetActive(!capped);
                    row.Capped.gameObject.SetActive(capped);
                    row.Go.SetActive(!complete && !claimed);
                    row.Claim.SetActive(complete && !claimed);
                    row.Done.SetActive(claimed);
                    row.Progress.text = $"({DailyDiamondTaskService.GetProgress(data, def.Id)}/{def.TargetCount})";
                }
            }
            claimedCount.text = $"{claimedTasks} / {rows.Count}";
            UpdateArrows();
        }

        // The first segment is shorter than the others. Interpolate between actual node centers.
        static float FillAt(int points)
        {
            int previous = 0;
            float start = TrackBottom;
            foreach (var milestone in DailyDiamondTaskService.DailyMilestones)
            {
                float end = DailyCenters[milestone.Index];
                if (points <= milestone.RequiredPoints)
                {
                    float t = Mathf.InverseLerp(previous, milestone.RequiredPoints, points);
                    return (TrackBottom - Mathf.Lerp(start, end, t)) / (TrackBottom - DailyCenters[^1]);
                }
                previous = milestone.RequiredPoints;
                start = end;
            }
            return 1f;
        }

        void Replace(string id)
        {
            if (Save == null || RefreshIfDayChanged()) return;
            if (!DailyDiamondTaskService.TryReplace(Save, id)) { ShowToast("暂无可更换的任务"); return; }
            flow.SaveActive();
            Refresh();
            ShowToast("已更换，明日可再换一次");
        }

        void ClaimAll()
        {
            if (Save == null || RefreshIfDayChanged()) return;
            FinishClaim(DailyDiamondTaskService.ClaimAll(Save), new Vector2(570, -162));
            ScrollToTop();
        }

        void ClaimTask(string id)
        {
            if (Save == null || RefreshIfDayChanged()) return;
            var row = rows.Find(r => r.Def.Id == id);
            var origin = coreLayer.InverseTransformPoint(row.Card.rectTransform.TransformPoint(new Vector3(588, -115, 0)));
            FinishClaim(DailyDiamondTaskService.ClaimTask(Save, id), origin);
        }

        void ShowChest(RewardSlot slot)
        {
            if (Save == null || RefreshIfDayChanged()) return;
            var data = DailyDiamondTaskService.EnsureCurrentPeriod(Save);
            if (slot.Claimed(data)) return;
            int missing = slot.Required - slot.Points(data);
            string period = slot.Weekly ? "本周" : "今日";
            if (missing > 0)
            {
                ShowToast($"{period}还差 {missing} 点活跃值可领钻石 ×{slot.Amount}");
                return;
            }
            if (!slot.Weekly)
            {
                FinishClaim(DailyDiamondTaskService.ClaimDailyMilestone(Save, slot.Index),
                    new Vector2(1415, -DailyCenters[slot.Index]));
                return;
            }
            pendingChest = slot;
            openBoxBodyText.text = $"{slot.Amount} 钻 + 幸运加赠（{string.Join("/", DailyDiamondTaskService.BonusTiers)}）+ 物资";
            openBoxModal.SetAsLastSibling();
            openBoxModal.gameObject.SetActive(true);
        }

        void HideChest()
        {
            pendingChest = null;
            openBoxModal.gameObject.SetActive(false);
        }

        void ConfirmChest()
        {
            if (Save == null || RefreshIfDayChanged() || pendingChest == null) return;
            HideChest();
            var result = DailyDiamondTaskService.ClaimWeeklyChest(Save);
            if (!result.Success) { ShowToast(result.Message); return; }
            opening = result;
            flow.SaveActive();
            StartReveal();
        }

        void FinishClaim(DailyTaskClaimResult result, Vector2 origin)
        {
            if (result.Success) flow.SaveActive();
            Refresh();
            if (result.Success)
            {
                wallet.FlyFrom(origin);
                currency.Play(CurrencyIds.Diamond, result.DiamondsGranted);
                if (result.ActivePointsGranted > 0) ShowToast($"活跃值 +{result.ActivePointsGranted}");
            }
            else ShowToast(result.Message);
            onChanged?.Invoke();
        }

        void ShowToast(string message)
        {
            toastText.text = message;
            toastText.transform.parent.gameObject.SetActive(true);
            toastTimer = 2.5f;
        }

        // Each counter is at most three digits (100/day, 700/week).
        static Image[] Number(Transform parent, Sprite[] font, float x, float y, float w, float h, int value)
        {
            var holder = Node(parent, "Number", x, y, w, h);
            var digits = new Image[3];
            for (int i = 0; i < digits.Length; i++)
                digits[i] = Art(holder, "Digit", font[0], 0, 0, h * .78f, h, true);
            SetDigits(digits, font, value);
            return digits;
        }

        static void SetDigits(Image[] digits, Sprite[] font, int value)
        {
            string text = Mathf.Clamp(value, 0, 999).ToString();
            float width = ((RectTransform)digits[0].transform.parent).rect.width;
            float step = digits[0].rectTransform.sizeDelta.x;
            float start = (width - step * text.Length) * .5f;
            for (int i = 0; i < digits.Length; i++)
            {
                digits[i].gameObject.SetActive(i < text.Length);
                if (i >= text.Length) continue;
                digits[i].sprite = font[text[i] - '0'];
                digits[i].rectTransform.anchoredPosition = new Vector2(start + step * i, 0);
            }
        }

        Sprite Load(string name) => cache.LoadExternalSprite(AssetPrefix + name + ".png");

        static Image Art(Transform parent, string name, Sprite sprite, float x, float y, float w, float h, bool fit = false)
        {
            var image = Node(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = fit;
            image.raycastTarget = false;
            image.enabled = sprite != null;
            return image;
        }

        TMP_Text Label(Transform parent, string text, float x, float y, float w, float h,
            float size, Color color, Color? outline = null)
        {
            var label = Node(parent, "Text", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = cnFont;
            RuntimeChineseFont.ApplyCrispStyle(label, withOutline: outline.HasValue,
                outlineColor: outline, withShadow: outline.HasValue);
            label.text = text;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = size;
            label.enableWordWrapping = false;
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = size * .7f;
            label.raycastTarget = false;
            return label;
        }

        static Button Clickable(Image target, Action action, bool animate = true)
        {
            target.raycastTarget = true;
            var button = target.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => action());
            if (animate)
                OfficialUiHoverManager.AttachJuicyButton(button, 1.07f, 0.96f, 2f, null,
                    centerPivot: true, brightOnHover: true, preserveAspect: target.preserveAspect);
            return button;
        }
    }
}
