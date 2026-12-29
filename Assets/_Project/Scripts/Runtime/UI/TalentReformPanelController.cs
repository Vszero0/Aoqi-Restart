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
        static readonly int[] TierArrowTimeline = { 0, 0, 1, 1, 2, 2, 3, 3, 3, 3 };
        // Exact optical vertical centers of the 8 baked Chinese stat rows in compare_bg.png.
        static readonly float[] CompareRowCenterY = { 466f, 522f, 580f, 638f, 694f, 752f, 809f, 866f };
        readonly Sprite[] starStates = new Sprite[6];
        readonly Sprite[] tierArrowFrames = new Sprite[4];
        float compareStarted;
        Image tierArrowImage;
        int lastTierArrowFrame = -1;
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
        bool compareResultOnly;
        Image footerCostCoin, footerWalletCoin;
        TextMeshProUGUI footerCostPrefix, footerCostValue, footerRateText, footerWalletValue;
        Sprite footerPillSprite;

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
            BuildImmersiveFooter();
            ui.Close.onClick.AddListener(Close);
            ui.Prev.onClick.AddListener(() => Select(first - PageSize));
            ui.Next.onClick.AddListener(() => Select(first + PageSize));
            for (int i = 0; i < PageSize; i++)
            {
                int slot = i;
                ui.Slots[i].onClick.AddListener(() => Select(first + slot));
            }
            if (ui.Cultivate != null && ui.Cultivate.targetGraphic is Image cultImg)
            {
                var cultSprite = cache.LoadExternalSprite("ui/geniusreform/btn_cultivate.png");
                if (cultSprite != null) { cultImg.sprite = cultSprite; cultImg.preserveAspect = true; }
            }
            ui.Cultivate.onClick.AddListener(OnCultivateClicked);
            ui.CompareClose.onClick.AddListener(CloseCompareModal);
            ui.Keep.onClick.AddListener(() => Resolve(false));
            ui.Replace.onClick.AddListener(OnCompareConfirmClicked);
            if (ui.Help != null && ui.HelpModal != null && ui.HelpClose != null)
            {
                ui.Help.onClick.AddListener(() => ui.HelpModal.SetActive(true));
                ui.HelpClose.onClick.AddListener(() => ui.HelpModal.SetActive(false));
            }
            BindComparison();
            BindOfficialModernControls();
            BindStatRowSelection();
        }

        void BuildImmersiveFooter()
        {
            if (ui.Cost == null || ui.Gold == null) return;
            var core = ui.Cost.transform.parent;
            var coin = cache != null ? cache.LoadExternalSprite("ui/currency/icon_gold.png") : null;
            footerPillSprite = CreateRoundedPillSprite(64, 44, 20);

            // 1) Left pill: 本次预计花费 + 官方金币图标 + 金额 (x=548..784)
            var costPill = CreateFooterPill(core, "FooterCostPill", 548f, 928f, 236f, 44f,
                new Color32(122, 67, 16, 52), default, false);
            var costRow = AddFooterRow(costPill.rectTransform, 6f);
            footerCostPrefix = CreateFooterText(costRow, "Prefix", "本次花费", 23f, new Color32(88, 43, 11, 255));
            footerCostCoin = CreateFooterIcon(costRow, "Coin", coin, 30f);
            footerCostValue = CreateFooterText(costRow, "Value", "0", 23f, new Color32(74, 32, 6, 255));

            // 2) Middle pill: 本次提升天赋等级概率 / 王者无敌打磨提示 (x=792..1124)
            var ratePill = CreateFooterPill(core, "FooterRatePill", 792f, 928f, 332f, 44f,
                new Color32(122, 67, 16, 52), default, false);
            footerRateText = CreateFooterText(ratePill.rectTransform, "Rate", "", 24f, new Color32(88, 43, 11, 255));
            var rrt = footerRateText.rectTransform;
            rrt.anchorMin = Vector2.zero;
            rrt.anchorMax = Vector2.one;
            rrt.offsetMin = new Vector2(10f, 0f);
            rrt.offsetMax = new Vector2(-10f, 0f);
            footerRateText.alignment = TextAlignmentOptions.Center;
            footerRateText.enableAutoSizing = true;
            footerRateText.fontSizeMin = 20f;
            footerRateText.fontSizeMax = 25f;

            // 3) Right pill: 拥有金币沉浸式货币槽 (x=1132..1366)
            var walletPill = CreateFooterPill(core, "FooterWalletPill", 1132f, 928f, 234f, 44f,
                new Color32(255, 249, 230, 245), new Color32(159, 100, 30, 235), true);
            var walletRow = AddFooterRow(walletPill.rectTransform, 6f);
            footerWalletCoin = CreateFooterIcon(walletRow, "Coin", coin, 30f);
            CreateFooterText(walletRow, "Prefix", "拥有", 23f, new Color32(122, 70, 24, 255));
            footerWalletValue = CreateFooterText(walletRow, "Value", "0", 23f, new Color32(184, 67, 0, 255));

            // Keep raw prefab text fields updated in memory but hidden visually.
            ui.Cost.gameObject.SetActive(false);
            ui.Gold.gameObject.SetActive(false);
        }

        Image CreateFooterPill(Transform parent, string name, float x, float y, float w, float h,
            Color32 fillColor, Color32 borderColor, bool withBorder)
        {
            var outer = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            outer.transform.SetParent(parent, false);
            var rt = outer.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            outer.sprite = footerPillSprite;
            outer.type = Image.Type.Sliced;
            outer.color = withBorder ? borderColor : fillColor;
            outer.raycastTarget = false;
            if (!withBorder) return outer;

            var inner = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            inner.transform.SetParent(rt, false);
            var irt = inner.rectTransform;
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(2f, 2f);
            irt.offsetMax = new Vector2(-2f, -2f);
            inner.sprite = footerPillSprite;
            inner.type = Image.Type.Sliced;
            inner.color = fillColor;
            inner.raycastTarget = false;
            return inner;
        }

        static RectTransform AddFooterRow(RectTransform parent, float spacing)
        {
            var row = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup))
                .GetComponent<RectTransform>();
            row.SetParent(parent, false);
            row.anchorMin = Vector2.zero;
            row.anchorMax = Vector2.one;
            row.offsetMin = new Vector2(10f, 0f);
            row.offsetMax = new Vector2(-10f, 0f);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            return row;
        }

        static Image CreateFooterIcon(RectTransform parent, string name, Sprite sprite, float size)
        {
            var img = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement))
                .GetComponent<Image>();
            img.transform.SetParent(parent, false);
            img.rectTransform.sizeDelta = new Vector2(size, size);
            img.sprite = sprite;
            img.enabled = sprite != null;
            img.preserveAspect = true;
            img.raycastTarget = false;
            var le = img.GetComponent<LayoutElement>();
            le.preferredWidth = size;
            le.preferredHeight = size;
            le.minWidth = size;
            le.minHeight = size;
            return img;
        }

        static TextMeshProUGUI CreateFooterText(RectTransform parent, string name, string text, float size, Color32 color)
        {
            var label = CreateRowText(name, parent);
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.Midline;
            label.rectTransform.sizeDelta = new Vector2(0f, 40f);
            return label;
        }

        static Sprite CreateRoundedPillSprite(int width, int height, int radius)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[width * height];
            float r = radius;
            for (int y = 0; y < height; y++)
            {
                float dy = y < r ? r - (y + 0.5f) : y >= height - r ? (y + 0.5f) - (height - r) : 0f;
                for (int x = 0; x < width; x++)
                {
                    float dx = x < r ? r - (x + 0.5f) : x >= width - r ? (x + 0.5f) - (width - r) : 0f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(r - dist + 0.5f) * 255f);
                    px[y * width + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        void BindOfficialModernControls()
        {
            var modern = transform.Find("03_Modern_Optional");
            if (modern == null) return;

            // Reuse the official centered 金币培养 button for King-tier polish; keep btn_extreme hidden.
            extremeBtn = FindOfficialButton(modern, "btn_extreme", "ui/geniusreform/btn_extreme.png");
            if (extremeBtn != null)
            {
                extremeBtn.onClick.RemoveAllListeners();
                extremeBtn.gameObject.SetActive(false);
            }
        }

        Button FindOfficialButton(Transform parent, string childName, string externalSpritePath)
        {
            var node = parent.Find(childName);
            if (node == null) return null;
            var img = node.GetComponent<Image>();
            if (img != null && cache != null)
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
            if (ui.CompareModal.activeSelf) CloseCompareModal();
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
            CloseCompareModal();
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
            if (footerWalletValue != null)
            {
                footerWalletValue.text = Tabular(Save.Gold.ToString("N0"));
                if (footerWalletCoin != null) footerWalletCoin.gameObject.SetActive(footerWalletCoin.sprite != null);
            }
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
            if (king && (selectedPolishRow < 0 || selectedPolishRow >= 8 || selected.TalentValues[selectedPolishRow] >= 62))
                selectedPolishRow = DefaultPolishRow(selected, snapshot);
            ui.Cultivate.interactable = hasPet && (!king || selected.PendingTalentCandidate != null || selectedPolishRow >= 0);

            if (hasPet)
            {
                int cost = king ? Economy.Polish : prices.Reform[snapshot.Tier];
                int promoteRate = king ? 0 : prices.Promote[snapshot.Tier, Math.Min(4, selected.CultivateCount)];
                bool canAfford = Save.Gold >= cost;
                ui.Cost.text = king
                    ? selectedPolishRow >= 0
                        ? $"点属性选行，再点极品打磨 {Economy.Polish}金币 +1"
                        : "八项天赋已满，无需极品打磨"
                    : $"培养 {cost}金币  升档 {promoteRate}%";
                if (footerCostPrefix != null)
                {
                    if (king && selectedPolishRow < 0)
                    {
                        footerCostPrefix.text = "无需花费";
                        footerCostCoin.gameObject.SetActive(false);
                        footerCostValue.text = "";
                        footerRateText.text = "八项天赋已满，无需打磨";
                    }
                    else
                    {
                        footerCostPrefix.text = king ? "打磨花费" : "本次花费";
                        footerCostCoin.gameObject.SetActive(footerCostCoin.sprite != null);
                        footerCostValue.text = Tabular(cost.ToString("N0"));
                        footerCostValue.color = canAfford
                            ? new Color32(74, 32, 6, 255)
                            : new Color32(201, 30, 20, 255);
                        footerRateText.text = king
                            ? $"点选属性行，金币培养定向 <color=#C43800>+1</color>"
                            : $"提升天赋等级概率 <color=#C43800>{promoteRate}%</color>";
                    }
                }
            }
            else
            {
                ui.Cost.text = "";
                if (footerCostPrefix != null)
                {
                    footerCostPrefix.text = "暂无精灵";
                    footerCostCoin.gameObject.SetActive(false);
                    footerCostValue.text = "";
                    footerRateText.text = "";
                }
            }

            for (int row = 0; row < 8; row++)
            {
                ui.Values[row].text = hasPet ? Tabular(selected.TalentValues[row].ToString()) : "";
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
                extremeBtn.gameObject.SetActive(false);
        }

        static string Tabular(string digits) => string.IsNullOrEmpty(digits) ? "" : $"<mspace=0.58em>{digits}</mspace>";

        void OnCultivateClicked()
        {
            if (selected == null) return;
            if (selected.PendingTalentCandidate is int[] pending) { Compare(pending); return; }
            if (Snap(selected).Tier == 5) PolishSelected();
            else Roll();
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
            var before = Snap(selected);
            var oldTalents = (int[])selected.TalentValues.Clone();
            if (!V1.Polish(selected, row))
            {
                Toast("打磨失败：仅王者无敌可用，或已有待选天赋。");
                return;
            }
            Flow.SaveActive();
            Refresh();
            ShowCompareView(before, oldTalents, Snap(selected), selected.TalentValues, resultOnly: true);
        }

        static void StyleComparisonNumber(TMP_Text label, int size)
        {
            label.fontSize = size;
            label.fontStyle = FontStyles.Normal;
            label.enableWordWrapping = false;
            label.enableAutoSizing = false;
            label.enableVertexGradient = false;
            label.color = new Color32(62, 28, 7, 255);
            // Pure crisp vector SDF numbers: no blurry white halo outline.
            RuntimeChineseFont.ApplyCrispStyle(label as TextMeshProUGUI, useBoldFace: true,
                withOutline: false, withShadow: false, sharpness: .46f);
        }

        static void StyleComparisonButton(Button button, Sprite sprite, Vector2 pos)
        {
            if (button == null) return;
            if (sprite != null && button.targetGraphic is Image img)
            {
                img.sprite = sprite;
                img.color = Color.white;
                img.preserveAspect = true;
            }
            var rt = (RectTransform)button.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(204f, 88f);
            // Pure official Flash buttons (确定 / 取消) carry official art text; hide TMP overlay.
            var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null) label.gameObject.SetActive(false);
        }

        void BindComparison()
        {
            // Load clean compare_bg (without frozen arrows baked into the parchment).
            var bgFrame = ui.CompareModal != null ? ui.CompareModal.transform.Find("Frame")?.GetComponent<Image>() : null;
            var cleanBg = cache.LoadExternalSprite("ui/geniusreform/compare_bg.png");
            if (bgFrame != null && cleanBg != null) bgFrame.sprite = cleanBg;

            // Left = Blue「取消」(keep old), Right = Red「确定」(accept new).
            StyleComparisonButton(ui.Keep,
                cache.LoadExternalSprite("ui/geniusreform/btn_keep_old.png"),
                new Vector2(731f, -903f));
            StyleComparisonButton(ui.Replace,
                cache.LoadExternalSprite("ui/geniusreform/btn_replace_new.png"),
                new Vector2(978f, -903f));

            // Center portrait inside the baked gold square (stage 629..791 x 249..411, center 710, -330).
            // Center pivot is essential so Unity preserveAspect centers non-square pets instead of pinning top-left.
            if (ui.ComparePortrait != null)
            {
                var prt = ui.ComparePortrait.rectTransform;
                prt.anchorMin = prt.anchorMax = new Vector2(0, 1);
                prt.pivot = new Vector2(0.5f, 0.5f);
                prt.anchoredPosition = new Vector2(710f, -330f);
                prt.sizeDelta = new Vector2(126f, 126f);
                ui.ComparePortrait.preserveAspect = true;
            }

            // Right zone spans x = 791..1297 (width 506, exact center x = 1044).
            // Symmetrically center PreCrest -> Official Animated Arrows -> NextCrest around x = 1044.
            CenterImage(ui.PreCrest, new Vector2(918f, -326f), new Vector2(86f, 86f));
            CenterImage(ui.NextCrest, new Vector2(1170f, -326f), new Vector2(86f, 86f));
            PlaceCenteredLabel(ui.PreTier, new Vector2(918f, -374f), new Vector2(184f, 44f));
            PlaceCenteredLabel(ui.NextTier, new Vector2(1170f, -374f), new Vector2(184f, 44f));

            for (int i = 0; i < 8; i++)
            {
                float cy = CompareRowCenterY[i];
                StyleComparisonNumber(ui.FinalStats[i], 32);
                StyleComparisonNumber(ui.OldValues[i], 32);
                StyleComparisonNumber(ui.NewValues[i], 32);
                // Align every number vertically to the baked Chinese label midline and spread comfortably across the pill.
                CenterLabel(ui.FinalStats[i], new Vector2(898f, -cy), new Vector2(148f, 44f));
                CenterLabel(ui.OldValues[i], new Vector2(1104f, -cy), new Vector2(66f, 44f));
                CenterLabel(ui.NewValues[i], new Vector2(1240f, -cy), new Vector2(66f, 44f));
                // Center pivot on arrow images so short horizontal arrow_same (41x12) stays dead-center, not pinned top.
                CenterImage(ui.Arrows[i], new Vector2(1172f, -cy), new Vector2(34f, 38f));
            }
            StyleComparisonNumber(ui.PreTier, 30);
            StyleComparisonNumber(ui.NextTier, 30);

            var powerRt = ui.Power.rectTransform;
            powerRt.anchorMin = powerRt.anchorMax = powerRt.pivot = new Vector2(0, 1);
            powerRt.anchoredPosition = new Vector2(791f, -200f);
            powerRt.sizeDelta = new Vector2(506f, 74f);
            ui.Power.fontSize = 38f;
            ui.Power.fontStyle = FontStyles.Italic;
            ui.Power.enableWordWrapping = false;
            ui.Power.enableAutoSizing = false;
            ui.Power.alignment = TextAlignmentOptions.MidlineLeft;
            RuntimeChineseFont.ApplyCrispStyle(ui.Power as TextMeshProUGUI, useBoldFace: true,
                withOutline: true, outlineColor: new Color32(11, 39, 99, 255), outlineWidth: .14f,
                withShadow: true, sharpness: .44f);

            for (int i = 0; i < tierArrowFrames.Length; i++)
                tierArrowFrames[i] = cache.LoadExternalSprite($"ui/geniusreform/tier_arrow_{i}.png");
            tierArrowImage = new GameObject("TierArrowAnim", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            tierArrowImage.transform.SetParent(ui.CompareModal.transform, false);
            tierArrowImage.raycastTarget = false;
            CenterImage(tierArrowImage, new Vector2(1044f, -326f), new Vector2(96f, 70f));
            Icon(tierArrowImage, tierArrowFrames[0]);

            for (int i = 0; i < powerDigits.Length; i++)
                powerDigits[i] = cache.LoadExternalSprite($"ui/geniusreform/power_digit_{i}.png");
            powerBanner = PowerImage("PowerBanner", ui.Power.transform, 0, 282, 72);
            Icon(powerBanner, cache.LoadExternalSprite("ui/geniusreform/power_banner.png"));
        }

        static void CenterImage(Image img, Vector2 centerPos, Vector2 size)
        {
            if (img == null) return;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = centerPos;
            rt.sizeDelta = size;
            img.preserveAspect = true;
        }

        static void CenterLabel(TMP_Text label, Vector2 centerPos, Vector2 size)
        {
            if (label == null) return;
            var rt = label.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = centerPos;
            rt.sizeDelta = size;
            label.alignment = TextAlignmentOptions.Center;
        }

        static void PlaceCenteredLabel(TMP_Text label, Vector2 topCenterPos, Vector2 size)
        {
            if (label == null) return;
            var rt = label.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = topCenterPos;
            rt.sizeDelta = size;
            label.alignment = TextAlignmentOptions.Center;
        }

        void SampleTierArrow(float elapsed)
        {
            if (tierArrowImage == null) return;
            int idx = TierArrowTimeline[Mathf.FloorToInt(elapsed * 12f) % TierArrowTimeline.Length];
            if (idx == lastTierArrowFrame) return;
            lastTierArrowFrame = idx;
            Icon(tierArrowImage, tierArrowFrames[idx]);
        }

        static Image PowerImage(string name, Transform parent, float left, float width, float height, bool centerX = false)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
            rect.pivot = new Vector2(centerX ? .5f : 0f, .5f);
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
            const float bannerW = 282f;
            const float gap = 12f;
            if (ready)
            {
                // Center-pivot each digit slot so narrow glyphs like '1' stay evenly spaced.
                float step = 144f / digits.Length;
                for (int i = 0; i < powerSlots.Length; i++)
                {
                    if (i >= digits.Length)
                    {
                        if (powerSlots[i] != null) powerSlots[i].enabled = false;
                        continue;
                    }
                    var slot = powerSlots[i] ??= PowerImage($"Digit{i}", powerBanner.transform, 0, 36, 46, centerX: true);
                    slot.rectTransform.anchoredPosition = new Vector2(134f + i * step, 0f);
                    slot.rectTransform.sizeDelta = new Vector2(step * 1.24f, 46f);
                    Icon(slot, powerDigits[digits[i] - '0']);
                }
            }
            string text = delta == 0
                ? (ready ? "" : $"战斗力 {power}")
                : (ready ? "" : $"战斗力 {power}  ") + delta.ToString("+0;-0");
            ui.Power.text = text;
            if (ready)
            {
                float deltaW = string.IsNullOrEmpty(text) ? 0f : ui.Power.GetPreferredValues(text).x;
                float groupW = bannerW + (deltaW > 0f ? gap + deltaW : 0f);
                float startX = Mathf.Max(0f, (506f - groupW) * 0.5f);
                powerBanner.rectTransform.anchoredPosition = new Vector2(startX, 0f);
                ui.Power.margin = new Vector4(startX + bannerW + gap, 0f, 0f, 0f);
            }
            else
            {
                ui.Power.margin = Vector4.zero;
            }
            // Unified color logic matching the 8 rows below: warm fiery red-orange = UP, icy bright blue = DOWN.
            if (delta > 0)
            {
                ui.Power.color = Color.white;
                ui.Power.enableVertexGradient = true;
                ui.Power.colorGradient = new VertexGradient(
                    new Color32(255, 62, 24, 255), new Color32(255, 62, 24, 255),
                    new Color32(255, 168, 28, 255), new Color32(255, 168, 28, 255));
            }
            else if (delta < 0)
            {
                ui.Power.color = Color.white;
                ui.Power.enableVertexGradient = true;
                ui.Power.colorGradient = new VertexGradient(
                    new Color32(82, 218, 255, 255), new Color32(82, 218, 255, 255),
                    new Color32(16, 104, 238, 255), new Color32(16, 104, 238, 255));
            }
            else
            {
                ui.Power.enableVertexGradient = false;
                ui.Power.color = new Color32(62, 28, 7, 255);
            }
        }

        static Color32 ChangeColor(int delta) => delta > 0 ? new Color32(200, 30, 20, 255) :
            delta < 0 ? new Color32(10, 86, 179, 255) : new Color32(62, 28, 7, 255);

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
            ShowCompareView(Snap(selected), selected.TalentValues, Snap(preview), pending, resultOnly: false);
        }

        void ShowCompareView(PetSnapshotV1 before, int[] oldValues, PetSnapshotV1 after, int[] newValues, bool resultOnly)
        {
            compareResultOnly = resultOnly;
            int delta = after.CurrentPower - before.CurrentPower;
            Icon(ui.ComparePortrait, cache.GetPortrait(selected.UnitId));
            compareStarted = Time.unscaledTime;
            lastTierArrowFrame = -1;
            SampleTierArrow(0);
            ShowPower(after.CurrentPower, delta);
            ui.PreTier.text = PetStatCalculator.TierName(before.Tier);
            ui.NextTier.text = PetStatCalculator.TierName(after.Tier);
            Icon(ui.PreCrest, Crest(before));
            Icon(ui.NextCrest, Crest(after));
            if (ui.Keep != null) ui.Keep.gameObject.SetActive(!resultOnly);
            if (ui.Replace != null)
            {
                var rt = (RectTransform)ui.Replace.transform;
                rt.anchoredPosition = resultOnly ? new Vector2(855f, -903f) : new Vector2(978f, -903f);
            }
            if (!arrowPosCaptured && ui.Arrows != null)
            {
                for (int r = 0; r < Math.Min(8, ui.Arrows.Length); r++)
                    if (ui.Arrows[r] != null) arrowBasePos[r] = ui.Arrows[r].rectTransform.anchoredPosition;
                arrowPosCaptured = true;
            }
            for (int row = 0; row < 8; row++)
            {
                int old = oldValues[row], next = newValues[row];
                ui.FinalStats[row].text = Tabular(after.Final[row].ToString());
                ui.OldValues[row].text = Tabular(old.ToString());
                ui.NewValues[row].text = Tabular(next.ToString());
                ui.NewValues[row].color = ChangeColor(next - old);
                arrowDir[row] = Math.Sign(next - old);
                Icon(ui.Arrows[row], next > old ? ui.Up : next < old ? ui.Down : ui.Same);
                if (arrowPosCaptured && ui.Arrows[row] != null)
                    ui.Arrows[row].rectTransform.anchoredPosition = arrowBasePos[row];
            }
            ui.CompareModal.SetActive(true);
        }

        void CloseCompareModal()
        {
            compareResultOnly = false;
            ui.CompareModal.SetActive(false);
        }

        void OnCompareConfirmClicked()
        {
            if (compareResultOnly)
            {
                CloseCompareModal();
                return;
            }
            Resolve(true);
        }

        void Resolve(bool replace)
        {
            if (compareResultOnly) { CloseCompareModal(); return; }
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
                SampleTierArrow(elapsed);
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
