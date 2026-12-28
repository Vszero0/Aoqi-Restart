using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Economy = Aoqi.Data.CultivationEconomyV1;

namespace Aoqi.Runtime.UI
{
    public sealed class TalentReformPanelController : MonoBehaviour
    {
        [Serializable]
        public struct View
        {
            public Button Close, Prev, Next, Cultivate, Help, HelpClose, CompareClose, Keep, Replace;
            public Button[] Slots;
            public Image[] Avatars, Selections, Stars, Arrows;
            public Image Portrait, Element, Role, Crest, ComparePortrait, PreCrest, NextCrest;
            public TMP_Text Name, JobName, AttrName, Tier, Cost, Gold, Toast, Power, PreTier, NextTier;
            public TMP_Text[] Values, FinalStats, OldValues, NewValues;
            public Sprite[] Elements, Roles, Crests;
            public Sprite Up, Down, Same;
            public GameObject CompareModal, HelpModal;
        }

        [SerializeField] View ui;
        [SerializeField] PetAssetCache cache;
        public event Action OnClosed;
        public bool IsOpen => gameObject.activeSelf;

        // Raw talent arrays and v1 snapshots both use chapter-2 row order.
        static readonly string[] RowNames = { "物攻", "物防", "魔攻", "魔防", "超攻", "超防", "生命", "速度" };
        static readonly Color32 NormalValueColor = new(255, 244, 194, 255);
        static readonly Color32 ExcludedValueColor = new(226, 197, 160, 255);
        static readonly Color32 SelectedRowTint = new(255, 229, 105, 72);
        readonly Sprite[] starStates = new Sprite[6];
        float compareStarted;
        TalentTierArrows tierArrows;
        const int PageSize = 6;

        GameFlowManager Flow => GameFlowManager.Instance;
        PlayerSaveProfile Save => Flow.ActiveSave;
        CultivationV1Catalog Catalog => Flow.CultivationV1;
        Economy prices;
        PetCultivationServiceV1 V1 => new(Save, Catalog, Flow.ProgressionConfig, Flow.Cultivation, PersistCandidate);
        List<OwnedPetInstance> pets;
        OwnedPetInstance selected;
        int first;
        int selectedPolishRow = -1;
        bool bound;
        float toastUntil;

        // Official prefab buttons living under 03_Modern_Optional (zero hand-drawn buttons).
        Button extremeBtn;
        readonly Sprite[] powerDigits = new Sprite[10];
        readonly Image[] powerSlots = new Image[10];
        Image powerBanner;
        readonly Image[] rowHighlights = new Image[8];
        readonly TMP_Text[] rowHints = new TMP_Text[8];
        PetSnapshotV1 displayedSnapshot;
        RectTransform rowTooltip;
        TextMeshProUGUI tooltipText;
        readonly Vector2[] arrowBasePos = new Vector2[8];
        readonly int[] arrowDir = new int[8];
        bool arrowPosCaptured;

        public void Configure(PetAssetCache assets, View view)
        {
            cache = assets;
            ui = view;
        }

        bool PersistCandidate(string json)
        {
            try { Flow.SaveActive(); return true; }
            catch (Exception e) { Debug.LogWarning($"[TalentReform] save failed: {e.Message}"); return false; }
        }

        public void RestorePendingRolls()
        {
            if (IsOpen && selected?.PendingTalentCandidate is int[] pending) Compare(pending);
        }

        void Awake() => EnsureBound();

        static void FitFooter(TMP_Text text, TextAlignmentOptions alignment)
        {
            text.alignment = alignment;
            text.margin = new Vector4(8, 0, 8, 0);
            text.enableWordWrapping = false;
            text.enableAutoSizing = true;
            text.fontSizeMin = 14;
            text.fontSizeMax = 25;
            text.overflowMode = TextOverflowModes.Ellipsis;
        }

        void EnsureBound()
        {
            if (bound || ui.Close == null) return;
            bound = true;
            for (int i = 0; i < starStates.Length; i++)
                starStates[i] = cache.LoadExternalSprite($"ui/geniusreform/star_{i}.png");
            ui.Up = cache.LoadExternalSprite("ui/geniusreform/arrow_up.png") ?? ui.Up;
            FitFooter(ui.Cost, TextAlignmentOptions.Left);
            FitFooter(ui.Gold, TextAlignmentOptions.Right);
            ui.Close.onClick.AddListener(Close);
            ui.Prev.onClick.AddListener(() => Select(first - PageSize));
            ui.Next.onClick.AddListener(() => Select(first + PageSize));
            for (int i = 0; i < PageSize; i++)
            {
                int slot = i;
                ui.Slots[i].onClick.AddListener(() => Select(first + slot));
            }
            ui.Cultivate.onClick.AddListener(OnCultivateClicked);
            ui.CompareClose.onClick.AddListener(() => ui.CompareModal.SetActive(false));
            ui.Keep.onClick.AddListener(() => Resolve(false));
            ui.Replace.onClick.AddListener(() => Resolve(true));
            if (ui.Help != null && ui.HelpModal != null && ui.HelpClose != null)
            {
                ui.Help.onClick.AddListener(() => ui.HelpModal.SetActive(true));
                ui.HelpClose.onClick.AddListener(() => ui.HelpModal.SetActive(false));
            }
            BindComparison();
            BindOfficialModernControls();
            BindStatRowSelection();
        }

        void BindOfficialModernControls()
        {
            var modern = transform.Find("03_Modern_Optional");
            if (modern == null) return;

            extremeBtn = FindOfficialButton(modern, "btn_extreme", "ui/geniusreform/btn_extreme.png");
            if (extremeBtn != null)
            {
                extremeBtn.onClick.RemoveAllListeners();
                extremeBtn.onClick.AddListener(PolishSelected);
            }
        }

        Button FindOfficialButton(Transform parent, string childName, string externalSpritePath)
        {
            var node = parent.Find(childName);
            if (node == null) return null;
            var img = node.GetComponent<Image>();
            if (img != null && img.sprite == null && cache != null)
            {
                var sprite = cache.LoadExternalSprite(externalSpritePath);
                if (sprite != null) { img.sprite = sprite; img.preserveAspect = true; }
            }
            var btn = node.GetComponent<Button>();
            if (btn != null)
            {
                var colors = btn.colors;
                colors.disabledColor = new Color(.68f, .68f, .68f, .78f);
                btn.colors = colors;
            }
            return btn;
        }

        void BindStatRowSelection()
        {
            if (ui.Values == null) return;
            for (int i = 0; i < Math.Min(8, ui.Values.Length); i++)
            {
                var val = ui.Values[i];
                if (val == null || val.transform.parent == null) continue;
                int row = i;
                var statGroup = val.transform.parent;
                var hitGo = new GameObject("RowSelectHit", typeof(RectTransform), typeof(Image), typeof(Button));
                hitGo.transform.SetParent(statGroup, false);
                hitGo.transform.SetAsFirstSibling();
                var rt = (RectTransform)hitGo.transform;
                var valRt = val.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
                // Inner edges of the baked row on the 1920 x 1120 stage.
                const float left = 544.65f, right = 1375.355f;
                float centerY = valRt.anchoredPosition.y - valRt.sizeDelta.y / 2f;
                rt.anchoredPosition = new Vector2(left, centerY + 22f);
                rt.sizeDelta = new Vector2(right - left, 44f);

                val.fontSize = 29f;
                val.fontStyle = FontStyles.Normal;
                val.enableAutoSizing = val.raycastTarget = false;
                val.alignment = TextAlignmentOptions.Center;
                RuntimeChineseFont.ApplyCrispStyle(val as TextMeshProUGUI, useBoldFace: true, withOutline: true,
                    outlineColor: new Color32(87, 48, 14, 255), outlineWidth: 0.06f, withShadow: false, sharpness: 0.40f);

                var hint = CreateRowText("RowHint", statGroup);
                rowHints[row] = hint;
                hint.alignment = TextAlignmentOptions.Center;
                var hintRt = hint.rectTransform;
                hintRt.anchorMin = hintRt.anchorMax = hintRt.pivot = new Vector2(0, 1);
                hintRt.anchoredPosition = valRt.anchoredPosition + Vector2.right * (valRt.sizeDelta.x + 10f);
                hintRt.sizeDelta = new Vector2(102f, valRt.sizeDelta.y);

                var hover = hitGo.AddComponent<SkillHoverTrigger>();
                hover.Enter = () => ShowRowTooltip(row);
                hover.Exit = HideRowTooltip;
                var img = hitGo.GetComponent<Image>();
                img.color = Color.clear;
                img.raycastTarget = true;
                rowHighlights[row] = img;
                var btn = hitGo.GetComponent<Button>();
                btn.navigation = new Navigation { mode = Navigation.Mode.None };
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() =>
                {
                    if (selected == null || Snap(selected).Tier != 5) return;
                    selectedPolishRow = row;
                    Refresh();
                });
            }
        }

        static TextMeshProUGUI CreateRowText(string name, Transform parent)
        {
            var label = new GameObject(name, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(parent, false);
            label.fontSize = 22f;
            label.enableAutoSizing = label.enableWordWrapping = label.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(label, useBoldFace: true, withOutline: false,
                withShadow: false, sharpness: 0.36f);
            return label;
        }

        void ShowRowTooltip(int row)
        {
            var snapshot = displayedSnapshot;
            if (selected == null || snapshot == null) return;
            var hit = rowHighlights[row].rectTransform;
            var core = (RectTransform)hit.parent.parent;
            if (rowTooltip == null)
            {
                var card = new GameObject("RowTooltip", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                card.transform.SetParent(core, false);
                card.raycastTarget = false;
                card.color = new Color32(47, 29, 21, 242);
                rowTooltip = card.rectTransform;
                rowTooltip.anchorMin = rowTooltip.anchorMax = rowTooltip.pivot = new Vector2(0, 1);
                tooltipText = CreateRowText("Details", rowTooltip);
                tooltipText.color = Color.white;
                tooltipText.alignment = TextAlignmentOptions.MidlineLeft;
                var rect = tooltipText.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(18, 12);
                rect.offsetMax = -rect.offsetMin;
            }

            int val = selected.TalentValues[row];
            bool excluded = row == snapshot.ExcludedTalent;
            tooltipText.text = $"<color=#FFF4C2><size=25>{RowNames[row]} · {val}/62（{snapshot.TalentStars[row]}星）</size></color>\n"
                + $"天赋面板加成：+{snapshot.TalentBonus[row]}\n"
                + (val >= 62 ? "已达单项上限 62" : $"距单项满值 62 还差 {62 - val}")
                + (excluded ? "\n<color=#E2C5A0>该项参与面板属性与总评价，不计入个人战力。</color>" : "");

            var size = tooltipText.GetPreferredValues(tooltipText.text) + new Vector2(40, 30);
            rowTooltip.sizeDelta = size;
            float x = hit.anchoredPosition.x + hit.sizeDelta.x - size.x;
            float y = -hit.anchoredPosition.y - size.y - 8f;
            if (y < 0) y = -hit.anchoredPosition.y + hit.sizeDelta.y + 8f;
            rowTooltip.anchoredPosition = new Vector2(Mathf.Clamp(x, 0, core.rect.width - size.x),
                -Mathf.Clamp(y, 0, core.rect.height - size.y));
            rowTooltip.gameObject.SetActive(true);
        }

        void HideRowTooltip()
        {
            if (rowTooltip != null) rowTooltip.gameObject.SetActive(false);
        }

        void OnDisable() => HideRowTooltip();

        public void Open(string preferredPetInstanceId = null)
        {
            EnsureBound();
            prices = new Economy(Catalog);
            pets = Save.GetBagPets();
            pets.AddRange(Save.GetWarehousePets());
            gameObject.SetActive(true);
            if (ui.HelpModal != null) ui.HelpModal.SetActive(false);
            Select(Math.Max(0, pets.FindIndex(p => p.InstanceId == preferredPetInstanceId)));
        }

        public void Close()
        {
            if (!IsOpen) return;
            gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        public void HandleEscape()
        {
            if (ui.CompareModal.activeSelf) ui.CompareModal.SetActive(false);
            else if (ui.HelpModal != null && ui.HelpModal.activeSelf) ui.HelpModal.SetActive(false);
            else Close();
        }

        static void Icon(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite != null;
        }

        StarGodInstance[] StarsOf(OwnedPetInstance p) => p.EquippedStarGodIds
            .Take(Catalog.Pets[p.UnitId].OpenSlots(p.Level))
            .Select(id => string.IsNullOrEmpty(id) ? null : Save.OwnedStarGods.Find(x => x.InstanceId == id))
            .ToArray();
        PetSnapshotV1 Snap(OwnedPetInstance p) => PetStatCalculatorV1.Compute(Catalog, p, StarsOf(p));
        Sprite Crest(PetSnapshotV1 snapshot) => snapshot.Tier == 0 ? null : ui.Crests[Math.Min(4, snapshot.Tier - 1)];

        int DefaultPolishRow(OwnedPetInstance pet, PetSnapshotV1 snapshot)
        {
            for (int i = 0; i < 8; i++)
                if (i != snapshot.ExcludedTalent && pet.TalentValues[i] < 62) return i;
            return Array.FindIndex(pet.TalentValues, v => v < 62);
        }

        void Select(int index)
        {
            HideRowTooltip();
            ui.Toast.gameObject.SetActive(false);
            ui.CompareModal.SetActive(false);
            first = index / PageSize * PageSize;
            ui.Prev.interactable = first > 0;
            ui.Next.interactable = first + PageSize < pets.Count;
            for (int slot = 0; slot < PageSize; slot++)
            {
                int i = first + slot;
                bool occupied = i < pets.Count;
                ui.Slots[slot].interactable = occupied;
                Icon(ui.Avatars[slot], occupied ? cache.GetAvatar(pets[i].UnitId) : null);
                if (ui.Selections[slot] != null) ui.Selections[slot].enabled = occupied && i == index;
            }
            selected = pets.Count == 0 ? null : pets[index];
            selectedPolishRow = -1;
            Refresh();
            if (selected?.PendingTalentCandidate is int[] pending) Compare(pending);
        }

        void Refresh()
        {
            bool hasPet = selected != null;
            ui.Gold.text = $"金币 {Save.Gold}";
            var snapshot = hasPet ? Snap(selected) : null;
            displayedSnapshot = snapshot;
            var template = hasPet ? PetAssetCache.GetTemplate(selected.UnitId) : null;
            Icon(ui.Portrait, hasPet ? cache.GetPortrait(selected.UnitId) : null);
            Icon(ui.Element, hasPet ? ui.Elements[(int)template.Element] : null);
            Icon(ui.Role, hasPet ? ui.Roles[(int)template.Role] : null);
            if (ui.JobName != null) ui.JobName.text = hasPet ? template.Role.ToString() : "";
            if (ui.AttrName != null) ui.AttrName.text = hasPet ? template.Element.ToString() : "";
            Icon(ui.Crest, hasPet ? Crest(snapshot) : null);
            ui.Name.text = hasPet ? PetAssetCache.GetPetName(selected) : "暂无精灵";
            ui.Tier.text = hasPet ? PetStatCalculator.TierName(snapshot.Tier) : "";

            bool king = hasPet && snapshot.Tier == 5;
            ui.Cultivate.interactable = hasPet && (!king || selected.PendingTalentCandidate != null);
            if (king && (selectedPolishRow < 0 || selectedPolishRow >= 8 || selected.TalentValues[selectedPolishRow] >= 62))
                selectedPolishRow = DefaultPolishRow(selected, snapshot);

            if (hasPet)
            {
                ui.Cost.text = king
                    ? selectedPolishRow >= 0
                        ? $"点属性选行，再点极品打磨 {Economy.Polish}金币 +1"
                        : "八项天赋已满，无需极品打磨"
                    : $"培养 {prices.Reform[snapshot.Tier]}金币  升档 {prices.Promote[snapshot.Tier, Math.Min(4, selected.CultivateCount)]}%";
            }
            else
            {
                ui.Cost.text = "";
            }

            for (int row = 0; row < 8; row++)
            {
                ui.Values[row].text = hasPet ? selected.TalentValues[row].ToString() : "";
                bool excluded = hasPet && row == snapshot.ExcludedTalent;
                bool polishing = king && row == selectedPolishRow;
                ui.Values[row].color = excluded ? ExcludedValueColor : NormalValueColor;
                if (rowHints[row] != null)
                {
                    rowHints[row].text = excluded ? "不计战力" : polishing ? "◆ 打磨"
                        : king && selected.TalentValues[row] >= 62 ? "已满" : "";
                    rowHints[row].color = polishing && !excluded
                        ? new Color32(185, 97, 20, 255) : new Color32(137, 85, 35, 255);
                }
                int count = hasPet ? snapshot.TalentStars[row] : 0;
                for (int star = 0; star < 5; star++)
                {
                    var img = ui.Stars[row * 5 + star];
                    int state = star >= count ? 0 : count >= 4 ? count : Math.Min(3, star + 1);
                    Icon(img, starStates[state]);
                    img.color = Color.white;
                }
                if (rowHighlights[row] != null)
                    rowHighlights[row].color = polishing ? SelectedRowTint : Color.clear;
            }

            if (extremeBtn != null)
            {
                extremeBtn.gameObject.SetActive(king);
                extremeBtn.interactable = king && selectedPolishRow >= 0;
            }
        }

        void OnCultivateClicked()
        {
            if (selected == null) return;
            if (selected.PendingTalentCandidate is int[] pending) { Compare(pending); return; }
            if (Snap(selected).Tier != 5) Roll();
        }

        void Roll()
        {
            var snapshot = Snap(selected);
            int cost = prices.Reform[snapshot.Tier];
            if (Save.Gold < cost)
            {
                Toast($"金币不足！本次改造需要 {cost} 金币（当前 {Save.Gold} 金币）");
                return;
            }
            if (!V1.RollTalentReform(selected))
            {
                Toast("培养失败：金币不足或已有待选天赋。");
                return;
            }
            Refresh();
            Compare(selected.PendingTalentCandidate);
        }

        void PolishSelected()
        {
            if (selected == null) return;
            int row = selectedPolishRow >= 0 && selectedPolishRow < 8 && selected.TalentValues[selectedPolishRow] < 62
                ? selectedPolishRow
                : DefaultPolishRow(selected, Snap(selected));
            if (row < 0) { Toast("八项天赋均已满 62，无需打磨。"); return; }
            Polish(row);
        }

        void Polish(int row)
        {
            if (selected == null) return;
            if (selected.TalentValues[row] >= 62) { Toast($"{RowNames[row]}已满 62。"); return; }
            if (Save.Gold < Economy.Polish)
            {
                Toast($"金币不足！极品打磨需要 {Economy.Polish} 金币（当前 {Save.Gold} 金币）");
                return;
            }
            if (!V1.Polish(selected, row))
            {
                Toast("打磨失败：仅王者无敌可用，或已有待选天赋。");
                return;
            }
            Flow.SaveActive();
            Refresh();
            Toast($"极品打磨成功：{RowNames[row]} +1（{selected.TalentValues[row]}/62）");
        }

        static void StyleComparison(TMP_Text label, int size, bool caption = false)
        {
            label.fontSize = size;
            label.enableWordWrapping = false;
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = 24;
            label.color = caption ? Color.white : new Color32(63, 28, 9, 255);
            RuntimeChineseFont.ApplyCrispStyle(label as TextMeshProUGUI, useBoldFace: true,
                withOutline: true, outlineColor: caption ? new Color32(5, 49, 101, 255) : new Color32(255, 239, 183, 255),
                outlineWidth: caption ? .11f : .065f, withShadow: false, sharpness: .4f);
        }

        void BindComparison()
        {
            foreach (var button in new[] { ui.Keep, ui.Replace })
                StyleComparison(button.GetComponentInChildren<TextMeshProUGUI>(true), 30, true);
            for (int i = 0; i < 8; i++)
            {
                StyleComparison(ui.FinalStats[i], 34);
                StyleComparison(ui.OldValues[i], 34);
                StyleComparison(ui.NewValues[i], 34);
            }
            StyleComparison(ui.Power, 42);
            StyleComparison(ui.PreTier, 40);
            StyleComparison(ui.NextTier, 40);

            tierArrows = new GameObject("TierArrows", typeof(RectTransform), typeof(TalentTierArrows))
                .GetComponent<TalentTierArrows>();
            tierArrows.raycastTarget = false;
            var rect = tierArrows.rectTransform;
            rect.SetParent(ui.CompareModal.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(992, -320);
            rect.sizeDelta = new Vector2(96, 84);
            for (int i = 0; i < powerDigits.Length; i++)
                powerDigits[i] = cache.LoadExternalSprite($"ui/geniusreform/power_digit_{i}.png");
            powerBanner = PowerImage("PowerBanner", ui.Power.transform, 8, 280, 71);
            Icon(powerBanner, cache.LoadExternalSprite("ui/geniusreform/power_banner.png"));
        }

        static Image PowerImage(string name, Transform parent, float left, float width, float height)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, .5f);
            rect.anchoredPosition = new Vector2(left, 0);
            rect.sizeDelta = new Vector2(width, height);
            image.raycastTarget = false;
            image.preserveAspect = true;
            return image;
        }

        void ShowPower(int power, int delta)
        {
            string digits = power.ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
            bool ready = powerBanner.sprite != null && powerDigits.All(sprite => sprite != null);
            powerBanner.gameObject.SetActive(ready);
            if (ready)
            {
                // Five positions on the original streak. Fit longer totals within the same width.
                float step = 140f / digits.Length;
                for (int i = 0; i < powerSlots.Length; i++)
                {
                    if (i >= digits.Length)
                    {
                        if (powerSlots[i] != null) powerSlots[i].enabled = false;
                        continue;
                    }
                    var slot = powerSlots[i] ??= PowerImage($"Digit{i}", powerBanner.transform, 0, 36, 44);
                    slot.rectTransform.anchoredPosition = new Vector2(119 + i * step, 0);
                    slot.rectTransform.sizeDelta = new Vector2(step * 1.28f, 44);
                    Icon(slot, powerDigits[digits[i] - '0']);
                }
            }
            ui.Power.margin = new Vector4(ready ? 288 : 0, 0, 0, 0);
            ui.Power.text = (ready ? "" : $"战斗力 {power}  ") + delta.ToString("+0;-0;0");
            ui.Power.color = delta > 0 ? new Color32(0, 113, 48, 255)
                : delta < 0 ? new Color32(184, 24, 21, 255) : new Color32(63, 28, 9, 255);
        }

        static Color32 ChangeColor(int delta) => delta > 0 ? new Color32(179, 30, 19, 255) :
            delta < 0 ? new Color32(0, 82, 156, 255) : new Color32(58, 31, 10, 255);

        void Compare(int[] pending)
        {
            if (selected == null || pending == null) return;
            var preview = new OwnedPetInstance
            {
                InstanceId = selected.InstanceId, UnitId = selected.UnitId, Level = selected.Level,
                EquippedStarGodIds = selected.EquippedStarGodIds,
                BoundPotentialId = selected.BoundPotentialId, PotentialLevel = selected.PotentialLevel,
                PotentialSuspended = selected.PotentialSuspended,
                TalentValues = (int[])pending.Clone()
            };
            var before = Snap(selected);
            var after = Snap(preview);
            int delta = after.CurrentPower - before.CurrentPower;
            Icon(ui.ComparePortrait, cache.GetPortrait(selected.UnitId));
            compareStarted = Time.unscaledTime;
            tierArrows.Sample(0);
            ShowPower(after.CurrentPower, delta);
            ui.PreTier.text = PetStatCalculator.TierName(before.Tier);
            ui.NextTier.text = PetStatCalculator.TierName(after.Tier);
            Icon(ui.PreCrest, Crest(before));
            Icon(ui.NextCrest, Crest(after));
            if (!arrowPosCaptured && ui.Arrows != null)
            {
                for (int r = 0; r < Math.Min(8, ui.Arrows.Length); r++)
                    if (ui.Arrows[r] != null) arrowBasePos[r] = ui.Arrows[r].rectTransform.anchoredPosition;
                arrowPosCaptured = true;
            }
            for (int row = 0; row < 8; row++)
            {
                int old = selected.TalentValues[row], next = pending[row];
                ui.FinalStats[row].text = after.Final[row].ToString();
                ui.OldValues[row].text = old.ToString();
                ui.NewValues[row].text = next.ToString();
                ui.NewValues[row].color = ChangeColor(next - old);
                arrowDir[row] = Math.Sign(next - old);
                Icon(ui.Arrows[row], next > old ? ui.Up : next < old ? ui.Down : ui.Same);
                if (arrowPosCaptured && ui.Arrows[row] != null)
                    ui.Arrows[row].rectTransform.anchoredPosition = arrowBasePos[row];
            }
            ui.CompareModal.SetActive(true);
        }

        void Resolve(bool replace)
        {
            if (selected == null || !V1.ResolveTalent(selected, replace)) return;
            Flow.SaveActive();
            ui.CompareModal.SetActive(false);
            Refresh();
            Toast(replace ? $"天赋改造成功！当前天赋：{ui.Tier.text}！" : $"已保留原天赋（{ui.Tier.text}）。");
        }

        void Toast(string message)
        {
            ui.Toast.text = message;
            ui.Toast.gameObject.SetActive(true);
            toastUntil = Time.unscaledTime + 3f;
        }

        void Update()
        {
            if (ui.Toast.gameObject.activeSelf && Time.unscaledTime >= toastUntil)
                ui.Toast.gameObject.SetActive(false);
            if (ui.CompareModal != null && ui.CompareModal.activeSelf && arrowPosCaptured && ui.Arrows != null)
            {
                float elapsed = Time.unscaledTime - compareStarted;
                tierArrows.Sample(elapsed);
                float wave = (1f - Mathf.Cos(elapsed * 6f)) * 3f;
                for (int r = 0; r < Math.Min(8, ui.Arrows.Length); r++)
                {
                    if (ui.Arrows[r] == null || arrowDir[r] == 0) continue;
                    ui.Arrows[r].rectTransform.anchoredPosition = arrowBasePos[r] + new Vector2(0f, arrowDir[r] * wave);
                }
            }
        }
    }
}
