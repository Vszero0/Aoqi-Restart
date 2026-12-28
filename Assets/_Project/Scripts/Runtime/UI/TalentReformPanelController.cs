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
            public Sprite Filled, Empty, Up, Down, Same;
            public GameObject CompareModal, HelpModal;
        }

        [SerializeField] View ui;
        [SerializeField] PetAssetCache cache;
        public event Action OnClosed;
        public bool IsOpen => gameObject.activeSelf;

        // Raw talent arrays and v1 snapshots both use chapter-2 row order.
        static readonly string[] RowNames = { "物攻", "物防", "魔攻", "魔防", "超攻", "超防", "生命", "速度" };
        const int PageSize = 6;
        GameFlowManager Flow => GameFlowManager.Instance;
        PlayerSaveProfile Save => Flow.ActiveSave;
        CultivationV1Catalog Catalog => Flow.CultivationV1;
        Economy prices;
        PetCultivationServiceV1 V1 => new(Save, Catalog, Flow.ProgressionConfig, Flow.Cultivation, PersistCandidate);
        List<OwnedPetInstance> pets;
        OwnedPetInstance selected;
        int first;
        bool bound;
        float toastUntil;

        // Dynamic v1 controls live under 03_Modern_Optional so the layer can be deleted safely.
        GameObject optional;
        Button recompose, polish;
        readonly Button[] polishRow = new Button[8];
        TMP_Text info, excludedTag, recomposeCost;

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

        void EnsureBound()
        {
            if (bound || ui.Close == null) return;
            bound = true;
            ui.Close.onClick.AddListener(Close);
            ui.Prev.onClick.AddListener(() => Select(first - PageSize));
            ui.Next.onClick.AddListener(() => Select(first + PageSize));
            for (int i = 0; i < PageSize; i++)
            {
                int slot = i;
                ui.Slots[i].onClick.AddListener(() => Select(first + slot));
            }
            ui.Cultivate.onClick.AddListener(Roll);
            ui.CompareClose.onClick.AddListener(() => ui.CompareModal.SetActive(false));
            ui.Keep.onClick.AddListener(() => Resolve(false));
            ui.Replace.onClick.AddListener(() => Resolve(true));
            if (ui.Help != null && ui.HelpModal != null && ui.HelpClose != null)
            {
                ui.Help.onClick.AddListener(() => ui.HelpModal.SetActive(true));
                ui.HelpClose.onClick.AddListener(() => ui.HelpModal.SetActive(false));
            }
            BuildOptional();
        }

        void BuildOptional()
        {
            if (optional != null) return;
            var layer = transform.Find("03_Modern_Optional");
            optional = new GameObject("V1_Reform", typeof(RectTransform));
            optional.transform.SetParent(layer != null ? layer : transform, false);
            Stretch(optional.GetComponent<RectTransform>());
            var root = optional.transform;
            var font = ui.Name != null ? ui.Name.font : null;

            recompose = ImageButton(root, "Recompose", 600, 985, 207, 64,
                cache.LoadExternalSprite("ui/geniusreform/btn_increase_tab.png"), Recompose);
            recomposeCost = Label(root, "1000金币", 600, 1052, 207, 30, 22, new Color32(58, 31, 10, 255));
            polish = ImageButton(root, "Polish", 1090, 979, 223, 92,
                cache.LoadExternalSprite("ui/geniusreform/btn_extreme.png"), () => PolishFirst());
            for (int i = 0; i < 8; i++)
            {
                int row = i;
                polishRow[i] = TextButton(root, $"+1", 1268, 517 + (int)(53.2f * i), 70, 38, () => Polish(row));
            }
            info = Label(root, "", 814, 392, 560, 34, 22, new Color32(10, 42, 97, 255));
            excludedTag = Label(root, "不计战力", 1268, 0, 110, 30, 20, new Color32(201, 42, 42, 255));

            void Stretch(RectTransform rt)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
            }
            TMP_Text Label(Transform parent, string text, float x, float y, float w, float h, int size, Color32 tint)
            {
                var rt = Rect(parent, "Label", x, y, w, h);
                var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
                label.font = font;
                label.alignment = TextAlignmentOptions.Center;
                label.color = tint;
                label.raycastTarget = false;
                label.enableAutoSizing = true;
                label.fontSizeMin = 14;
                label.fontSizeMax = size;
                label.text = text;
                return label;
            }
            Button ImageButton(Transform parent, string key, float x, float y, float w, float h, Sprite sprite, Action click)
            {
                var rt = Rect(parent, key, x, y, w, h);
                var face = rt.gameObject.AddComponent<Image>();
                face.sprite = sprite;
                face.preserveAspect = true;
                face.raycastTarget = true;
                var button = rt.gameObject.AddComponent<Button>();
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.targetGraphic = face;
                button.onClick.AddListener(() => click());
                return button;
            }
            Button TextButton(Transform parent, string text, float x, float y, float w, float h, Action click)
            {
                var rt = Rect(parent, text, x, y, w, h);
                var face = rt.gameObject.AddComponent<Image>();
                face.color = new Color32(255, 229, 105, 255);
                face.raycastTarget = true;
                var button = rt.gameObject.AddComponent<Button>();
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.targetGraphic = face;
                Label(rt, text, 0, 0, w, h, 24, new Color32(58, 31, 10, 255));
                button.onClick.AddListener(() => click());
                return button;
            }
            RectTransform Rect(Transform parent, string key, float x, float y, float w, float h)
            {
                var rt = (RectTransform)new GameObject(key, typeof(RectTransform)).transform;
                rt.SetParent(parent, false);
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
                rt.anchoredPosition = new Vector2(x, -y);
                rt.sizeDelta = new Vector2(w, h);
                return rt;
            }
        }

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

        void Select(int index)
        {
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
            Refresh();
            if (selected?.PendingTalentCandidate is int[] pending) Compare(pending);
        }

        void Refresh()
        {
            bool hasPet = selected != null;
            ui.Cultivate.interactable = hasPet;
            ui.Gold.text = $"当前金币：{Save.Gold}";
            var snapshot = hasPet ? Snap(selected) : null;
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
            ui.Cost.text = hasPet
                ? king ? $"极品打磨：{Economy.Polish} 金币/次  |  重塑星能：{Economy.Recompose} 金币"
                       : $"本次培养消耗：{prices.Reform[snapshot.Tier]} 金币  |  升阶概率 {prices.Promote[snapshot.Tier, Math.Min(4, selected.CultivateCount)]}%"
                : "";
            for (int row = 0; row < 8; row++)
            {
                ui.Values[row].text = hasPet ? selected.TalentValues[row].ToString() : "";
                int count = hasPet ? snapshot.TalentStars[row] : 0;
                for (int star = 0; star < 5; star++)
                    Icon(ui.Stars[row * 5 + star], star < count ? ui.Filled : ui.Empty);
            }
            if (info != null)
            {
                info.text = hasPet
                    ? $"培养次数 {selected.CultivateCount}    有效天赋 {snapshot.UsefulTalent}/434    {(snapshot.ExcludedTalent == 0 ? "物攻" : "魔攻")}不计战力"
                    : "";
                info.gameObject.SetActive(hasPet);
            }
            if (excludedTag != null)
            {
                excludedTag.gameObject.SetActive(hasPet);
                if (hasPet)
                {
                    var rt = excludedTag.rectTransform;
                    rt.anchoredPosition = new Vector2(1268, -(517 + (int)(53.2f * snapshot.ExcludedTalent)));
                }
            }
            if (recompose != null) recompose.gameObject.SetActive(hasPet);
            if (recomposeCost != null) recomposeCost.gameObject.SetActive(hasPet);
            if (polish != null) polish.gameObject.SetActive(king);
            for (int row = 0; row < 8; row++)
                if (polishRow[row] != null)
                {
                    polishRow[row].gameObject.SetActive(king);
                    polishRow[row].interactable = king && selected.TalentValues[row] < 62;
                }
        }

        void Roll()
        {
            if (selected == null) return;
            if (selected.PendingTalentCandidate is int[] pending) { Compare(pending); return; }
            var snapshot = Snap(selected);
            if (snapshot.Tier == 5)
            {
                Toast("已是王者无敌：点击右侧 +1 定向打磨（20000金币），或重塑星能（1000金币）。");
                return;
            }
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

        void Recompose()
        {
            if (selected == null) return;
            if (selected.PendingTalentCandidate is int[] pending) { Compare(pending); return; }
            if (Save.Gold < Economy.Recompose)
            {
                Toast($"金币不足！重塑星能需要 {Economy.Recompose} 金币（当前 {Save.Gold} 金币）");
                return;
            }
            if (!V1.RollTalentReform(selected, true))
            {
                Toast("重塑失败：金币不足或已有待选天赋。");
                return;
            }
            Refresh();
            Compare(selected.PendingTalentCandidate);
        }

        void PolishFirst()
        {
            if (selected == null) return;
            int row = Array.FindIndex(selected.TalentValues, v => v < 62);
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

        static Color32 ChangeColor(int delta) => delta > 0 ? new Color32(28, 138, 46, 255) :
            delta < 0 ? new Color32(201, 42, 42, 255) : new Color32(58, 31, 10, 255);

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
            int du = after.UsefulTalent - before.UsefulTalent;
            Icon(ui.ComparePortrait, cache.GetPortrait(selected.UnitId));
            ui.Power.text = $"战力 {before.CurrentPower} → {after.CurrentPower} ({delta:+0;-0;0})    有效天赋 ΔU {du:+0;-0;0}";
            ui.Power.color = ChangeColor(delta);
            ui.PreTier.text = PetStatCalculator.TierName(before.Tier);
            ui.NextTier.text = PetStatCalculator.TierName(after.Tier);
            Icon(ui.PreCrest, Crest(before));
            Icon(ui.NextCrest, Crest(after));
            for (int row = 0; row < 8; row++)
            {
                int old = selected.TalentValues[row], next = pending[row];
                ui.FinalStats[row].text = after.Final[row].ToString();
                ui.OldValues[row].text = old.ToString();
                ui.NewValues[row].text = next.ToString();
                ui.NewValues[row].color = ChangeColor(next - old);
                Icon(ui.Arrows[row], next > old ? ui.Up : next < old ? ui.Down : ui.Same);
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
        }

        void OnDestroy()
        {
            if (optional != null) Destroy(optional);
        }
    }
}