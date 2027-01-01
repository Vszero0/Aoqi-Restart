using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed partial class PetBagPanelController
    {
        [Serializable]
        public struct IdSprite { public int Id; public Sprite Sprite; }

        [Serializable]
        public class SwitchExpSlot
        {
            public GameObject Root;
            public Image Icon;
            public TMP_Text OwnedText, SelectedText;
            public Button Minus, Plus, Max;
            [NonSerialized] public CultivationItem Item;
        }

        [Serializable]
        public class SwitchExpView
        {
            public GameObject Root;
            public TMP_Text MyExpText, GainExpText, Empty, Feedback;
            public Button Close, Previous, Next, SelectAllBtn, ConfirmBtn;
            public SwitchExpSlot[] Slots;
        }

        [Serializable]
        public class CultivationView
        {
            public GameObject OptionalLayer;
            public Vector2 ClassicItemPosition;
            public TMP_Text Pool;
            public Button One, Ten, Max, Fruits, Convert, Reform, Potion, Hunt, Back, Forward;
            public Button[] Wheel, Grid;
            public IdSprite[] ItemIcons, StarGodIcons;
            public Image[] GridIcons, WheelIcons;
            public TMP_Text[] StarNames, Counts;
            public SwitchExpView SwitchExpModal;
            public CultivationModal GiftPotionModal, StarGodDrawer;
            public Button Unequip, Feed;
        }

        [Serializable]
        public class CultivationModal
        {
            public GameObject Root;
            public Button Close, RowTemplate;
            public TMP_Text Header, Empty, Footer, Feedback;
            public ScrollRect List;
            [NonSerialized] public readonly List<Button> Rows = new();
        }

        public event Action<string> OnOpenTalentReformRequested;
        public event Action OnOpenStarHuntRequested;
        OfficialClassicPopupController classicPopup;
        OfficialClassicPopupController Popup => classicPopup != null ? classicPopup : classicPopup = FindObjectOfType<OfficialClassicPopupController>();
        internal void BindClassicPopup(OfficialClassicPopupController popup) => classicPopup = popup;
        CultivationView Dev => ui.Cultivation;
        CultivationModal modal;
        CultivationV1Catalog Catalog => Flow.CultivationV1;
        PetCultivationServiceV1 V1 => new(Save, Catalog, Flow.ProgressionConfig, Config);
        Sprite CultIcon(string name) => cache.GetIcon($"ui/cultivation_v1/{name}.png");
        int itemPage;
        bool followSelection;
        readonly CultivationItem[] visibleItems = new CultivationItem[12];
        GameFlowManager Flow => GameFlowManager.Instance;
        PlayerSaveProfile Save => Flow.ActiveSave;
        CultivationConfigs Config => Flow.Cultivation;

        Dictionary<int, Sprite> itemIcons, starIcons;
        Sprite GetItemIcon(int id) => CultIcon($"item_{id}") ?? (itemIcons ??= Dev.ItemIcons.ToDictionary(x => x.Id, x => x.Sprite)).GetValueOrDefault(id);
        Sprite GetStarIcon(int id) => (starIcons ??= Dev.StarGodIcons.ToDictionary(x => x.Id, x => x.Sprite)).GetValueOrDefault(id);

        static string ExpText(long value) => PetCultivationService.FormatExpWan(value);

        void BindDetail(Component target, Action<RectTransform> show)
        {
            var trigger = target.GetComponent<SkillHoverTrigger>() ?? target.gameObject.AddComponent<SkillHoverTrigger>();
            trigger.Enter = () => show((RectTransform)target.transform);
            trigger.Exit = HideTip;
        }

        void ItemDetail(RectTransform anchor, CultivationItem item, bool converting = false)
        {
            if (item == null) return;
            string effect = item.Describe();
            ShowDetailTooltip(anchor, item.Name, effect + (item.Kind == CultivationItemKind.Potion ? "\n点击选中，再按确定使用。" : converting ? "\n使用下方按钮选择转化数量。" : "\n点击使用一个。"));
        }

        void BindCultivation()
        {
            if (Dev?.SwitchExpModal?.Root == null) return; // Scenes saved before the V1 update.
            if (Dev.OptionalLayer == null && ui.DevTabs.Length > 4)
            {
                // Without 潜能, close the gap using its original Flash anchor.
                ((RectTransform)ui.DevTabs[4].Off.transform).anchoredPosition = Dev.ClassicItemPosition;
                ((RectTransform)ui.DevTabs[4].On.transform).anchoredPosition = Dev.ClassicItemPosition;
            }
            Dev.One.onClick.AddListener(() => Upgrade(1));
            Dev.Ten.onClick.AddListener(() => Upgrade(10));
            Dev.Max.onClick.AddListener(() => Upgrade(Flow.ProgressionConfig.MaxLevel));
            Dev.Fruits.onClick.AddListener(() => { devTab = 4; itemPage = 0; Refresh(); });
            BindSwitchExp();
            Dev.Reform.onClick.AddListener(() => OnOpenTalentReformRequested?.Invoke(selected.InstanceId));
            Dev.Potion.onClick.AddListener(() => OpenModal(Dev.GiftPotionModal));
            BindStarPage();
            Dev.Back.onClick.AddListener(() => { itemPage--; RenderInventory(); });
            Dev.Forward.onClick.AddListener(() => { itemPage++; RenderInventory(); });
            for (int i = 0; i < Dev.Grid.Length; i++)
            {
                int index = i;
                BindDetail(Dev.Grid[i], anchor => ItemDetail(anchor, visibleItems[index]));
                Dev.Grid[i].onClick.AddListener(() => UseItem(visibleItems[index]));
            }
            Dev.GiftPotionModal.Close.onClick.AddListener(() => CloseCultivationModal());
        }

        public bool CloseCultivationModal()
        {
            if (ClosePotentialPicker()) return true;
            if (modal == null && !switchOpen) return false;
            HideTip();
            if (switchOpen)
            {
                ExpView.Root.SetActive(false);
                switchOpen = false;
                quantities.Clear();
            }
            else
            {
                modal.Root.SetActive(false);
                modal = null;
            }
            return true;
        }

        void PrepareModal()
        {
            CloseCultivationModal();
            HideTip();
            // Block input with the foreground modal. DevTabs[3] lives under OptionalLayer.
        }

        void OpenModal(CultivationModal panel)
        {
            PrepareModal();
            modal = panel;
            panel.Feedback.text = "";
            panel.Root.SetActive(true);
            panel.Root.transform.SetAsLastSibling();
            SelectDefaultPotion();
            RenderModal();
        }

        void Finish(bool success, string message, string failure)
        {
            if (success)
            {
                followSelection = true;
                try { Flow.SaveActive(); Refresh(); }
                finally { followSelection = false; }
            }
            if (modal != null) modal.Feedback.text = success ? message : failure;
            else Toast(success ? message : failure);
        }

        void Upgrade(int levels)
        {
            if (selected == null) return;
            var pet = selected;
            string name = PetAssetCache.GetPetName(pet);
            bool capped = pet.Level >= Flow.ProgressionConfig.MaxLevel;
            var beforeSnap = SnapshotV1(pet);
            int beforeUnit = pet.UnitId, beforeLv = pet.Level;
            bool ok = V1.SpendSharedExp(pet, Math.Min(pet.Level + levels, Flow.ProgressionConfig.MaxLevel));
            if (!ok)
            {
                Finish(false, "", capped ? "已经满级。" : "共享经验池不足，请先转化经验果。");
                return;
            }
            SaveAndRefreshKeepingSelection();
            var afterSnap = SnapshotV1(pet);
            var pop = Popup;
            if (pop != null)
            {
                if (pet.UnitId != beforeUnit)
                    pop.ShowPetEvolution(beforeUnit, pet.UnitId, pet.Level, beforeSnap.Final, afterSnap.Final);
                else if (pet.Level > beforeLv)
                    pop.ShowPetLevelUp(pet.UnitId, pet.Level, beforeSnap.Final, afterSnap.Final,
                        afterSnap.CurrentPower, Math.Max(0, afterSnap.CurrentPower - beforeSnap.CurrentPower));
                return;
            }
            Toast($"【{name}】升至 Lv.{pet.Level}！");
        }

        void SaveAndRefreshKeepingSelection()
        {
            followSelection = true;
            try { Flow.SaveActive(); Refresh(); }
            finally { followSelection = false; }
        }

        void UseItem(CultivationItem item)
        {
            if (item == null || selected == null) return;
            var pet = selected;
            if (item.Kind == CultivationItemKind.Potion)
            {
                string name = PetAssetCache.GetPetName(pet);
                bool ok = V1.UseTalentPotion(pet, PotionKey(item.Id));
                Finish(ok, $"【{name}】使用「{item.Name}」，天赋提升至{pet.TalentTier}！",
                    "已有待选天赋或药水无法继续提升，未消耗。");
                return;
            }

            if (pet.Level >= Flow.ProgressionConfig.MaxLevel)
            {
                Toast("已经满级，无需使用经验果。");
                return;
            }

            var pop = Popup;
            int owned = Save.ItemInventory.GetValueOrDefault(item.Id);
            if (pop == null || owned <= 0)
            {
                ExecuteFruitBatch(pet, item, 1);
                return;
            }

            var firstPreview = V1.PreviewFruitBatch(pet, item.Id, 1);
            pop.ShowUseQuantity(
                "使用经验果",
                GetItemIcon(item.Id),
                item.Name,
                owned,
                firstPreview.MaxUsefulCount,
                qty => BuildFruitPreview(pet, item, qty),
                qty => ExecuteFruitBatch(pet, item, qty));
        }

        string BuildFruitPreview(OwnedPetInstance pet, CultivationItem item, int qty)
        {
            var pv = V1.PreviewFruitBatch(pet, item.Id, qty);
            if (pv.TargetUnitId != pet.UnitId)
            {
                string nextName = Flow.FullUnitCatalog.TryGetValue(pv.TargetUnitId, out var u) ? u.Name : $"#{pv.TargetUnitId}";
                return $"预计升至 Lv.{pv.TargetLevel}，进化为【{nextName}】！";
            }
            if (pv.TargetLevel > pet.Level)
                return item.CanConvertToExpPool
                    ? $"预计获得 {ExpText(pv.ExpGain)} 经验（Lv.{pet.Level} → Lv.{pv.TargetLevel}）"
                    : $"预计直升至 Lv.{pv.TargetLevel}";
            return $"预计获得 {ExpText(pv.ExpGain)} 经验";
        }

        void ExecuteFruitBatch(OwnedPetInstance pet, CultivationItem item, int qty)
        {
            var cfg = Flow.ProgressionConfig;
            var beforeSnap = SnapshotV1(pet);
            int beforeUnit = pet.UnitId, beforeLv = pet.Level;
            long beforeExp = pet.Exp;
            float beforeProgress = PetProgressDisplay.Calculate(cfg, pet).Experience;

            int used = V1.FeedFruitBatch(pet, item.Id, qty);
            if (used <= 0)
            {
                Toast("已满级或达到目标等级，未消耗。");
                return;
            }

            SaveAndRefreshKeepingSelection();
            var afterSnap = SnapshotV1(pet);
            var pop = Popup;
            if (pop == null)
            {
                string petName = PetAssetCache.GetPetName(pet);
                Toast($"【{petName}】使用 {used} 个「{item.Name}」，Lv.{pet.Level}！");
                return;
            }

            // Flash shows the original face until the evolution movie reveals the new one.
            // Capture the committed result once. Closing a page only advances the presentation.
            int afterUnit = pet.UnitId, level = pet.Level;
            bool evolved = afterUnit != beforeUnit;
            bool leveled = level > beforeLv;
            long gained = item.Kind == CultivationItemKind.Exp ? (long)item.Value * used : Math.Max(0L, pet.Exp - beforeExp);
            long nextNeed = level >= cfg.MaxLevel ? 0L
                : Math.Max(0L, PetProgressionService.GetRequiredTotalExp(cfg, afterUnit, level + 1) - pet.Exp);
            float progress = PetProgressDisplay.Calculate(cfg, pet).Experience;

            void Evolution() => pop.ShowPetEvolution(beforeUnit, afterUnit, level, beforeSnap.Final, afterSnap.Final);
            void LevelUp() => pop.ShowPetLevelUp(beforeUnit, level, beforeSnap.Final, afterSnap.Final,
                afterSnap.CurrentPower, Math.Max(0, afterSnap.CurrentPower - beforeSnap.CurrentPower),
                evolved ? Evolution : null);

            pop.ShowGainExp(beforeUnit, level, gained, nextNeed, leveled ? 0f : beforeProgress, progress,
                leveled || evolved ? LevelUp : null);
        }

        SwitchExpView ExpView => Dev.SwitchExpModal;
        bool switchOpen;
        int fruitPage;
        readonly Dictionary<int, int> quantities = new();
        CultivationItem[] fruits;
        long PendingExp => fruits.Sum(item => (long)item.Value * quantities.GetValueOrDefault(item.Id));

        void BindSwitchExp()
        {
            Dev.Convert.onClick.AddListener(() =>
            {
                PrepareModal();
                switchOpen = true;
                fruitPage = 0;
                ExpView.Root.SetActive(true);
                ExpView.Root.transform.SetAsLastSibling();
                RefreshFruits();
            });
            ExpView.Close.onClick.AddListener(() => CloseCultivationModal());
            ExpView.Previous.onClick.AddListener(() => { fruitPage--; RenderFruits(); });
            ExpView.Next.onClick.AddListener(() => { fruitPage++; RenderFruits(); });
            ExpView.SelectAllBtn.onClick.AddListener(() =>
            {
                bool clear = fruits.All(x => quantities.GetValueOrDefault(x.Id) == Save.ItemInventory[x.Id]);
                foreach (var item in fruits) quantities[item.Id] = clear ? 0 : Save.ItemInventory[item.Id];
                RenderFruits();
            });
            ExpView.ConfirmBtn.onClick.AddListener(ConfirmConversion);
            ApplyUnifiedDisabledStyle(ExpView.SelectAllBtn);
            ApplyUnifiedDisabledStyle(ExpView.ConfirmBtn);
            foreach (var slot in ExpView.Slots)
            {
                BindDetail(slot.Icon, anchor => ItemDetail(anchor, slot.Item, true));
                slot.Minus.onClick.AddListener(() => Adjust(slot.Item, -1));
                slot.Plus.onClick.AddListener(() => Adjust(slot.Item, 1));
                slot.Max.onClick.AddListener(() => Adjust(slot.Item, 0));
            }
        }

        void Adjust(CultivationItem item, int step)
        {
            int owned = Save.ItemInventory[item.Id];
            long next = (long)quantities.GetValueOrDefault(item.Id) + step;
            quantities[item.Id] = step == 0 ? owned : (int)Math.Min(owned, Math.Max(0, next));
            RenderFruits();
        }

        void RefreshFruits()
        {
            fruits = Config.Items.Values.Where(x => x.CanConvertToExpPool && Save.ItemInventory.GetValueOrDefault(x.Id) > 0).OrderBy(x => x.Value).ToArray();
            RenderFruits();
        }

        void RenderFruits()
        {
            HideTip();
            var view = ExpView;
            view.Feedback.text = "";
            int size = view.Slots.Length;
            int pages = Math.Max(1, (fruits.Length + size - 1) / size);
            fruitPage = Mathf.Clamp(fruitPage, 0, pages - 1);
            view.Previous.gameObject.SetActive(pages > 1);
            view.Next.gameObject.SetActive(pages > 1);
            view.Previous.interactable = fruitPage > 0;
            view.Next.interactable = fruitPage + 1 < pages;
            view.Empty.gameObject.SetActive(fruits.Length == 0);
            view.SelectAllBtn.interactable = fruits.Length > 0;
            view.MyExpText.text = ExpText(Save.SharedExpPool);
            long pending = PendingExp;
            view.GainExpText.text = ExpText(pending);
            view.ConfirmBtn.interactable = pending > 0;
            for (int i = 0; i < size; i++)
            {
                var slot = view.Slots[i];
                var item = slot.Item = fruits.ElementAtOrDefault(fruitPage * size + i);
                slot.Root.SetActive(item != null);
                if (item == null) continue;
                SetIcon(slot.Icon, GetItemIcon(item.Id));
                slot.OwnedText.text = $"x{Save.ItemInventory[item.Id]}";
                slot.SelectedText.text = quantities.GetValueOrDefault(item.Id).ToString();
            }
        }

        void ConfirmConversion()
        {
            long converted = PendingExp;
            if (converted <= 0) return;
            if (converted > long.MaxValue - Save.SharedExpPool ||
                fruits.Any(x => quantities.GetValueOrDefault(x.Id) > Save.ItemInventory.GetValueOrDefault(x.Id)))
            {
                ExpView.Feedback.text = "库存不足或经验池已满。";
                return;
            }
            foreach (var item in fruits)
            {
                int count = quantities.GetValueOrDefault(item.Id);
                if (count > 0) V1.ConvertToExpPool(item.Id, count);
            }
            quantities.Clear();
            Flow.SaveActive();
            Refresh();
            ExpView.Feedback.text = $"成功转化 {ExpText(converted)} 经验！";
        }

        void RenderInventory()
        {
            HideTip();
            var entries = Config.Items.Values
                .Where(x => x.Kind != CultivationItemKind.Potion && Save.ItemInventory.GetValueOrDefault(x.Id) > 0)
                .OrderBy(x => x.Kind).ThenBy(x => x.Value).ToArray();
            int size = visibleItems.Length;
            int pages = Math.Max(1, (entries.Length + size - 1) / size);
            itemPage = Mathf.Clamp(itemPage, 0, pages - 1);
            ui.DevItemPageText.text = $"{itemPage + 1} / {pages}";
            Dev.Back.interactable = itemPage > 0;
            Dev.Forward.interactable = itemPage + 1 < pages;
            for (int i = 0; i < size; i++)
            {
                var item = visibleItems[i] = entries.ElementAtOrDefault(itemPage * size + i);
                Dev.Grid[i].gameObject.SetActive(item != null);
                if (item == null) continue;
                SetIcon(Dev.GridIcons[i], GetItemIcon(item.Id));
                Dev.Counts[i].text = Save.ItemInventory.GetValueOrDefault(item.Id).ToString();
                Dev.Grid[i].interactable = true;
            }
        }

        StarGodInstance Equipped(int index)
        {
            var id = selected.EquippedStarGodIds.ElementAtOrDefault(index);
            return string.IsNullOrEmpty(id) ? null : Save.OwnedStarGods.Find(x => x.InstanceId == id);
        }

        static void ApplyUnifiedDisabledStyle(Button button)
        {
            if (button == null) return;
            button.transition = Selectable.Transition.ColorTint;
            var colors = ColorBlock.defaultColorBlock;
            colors.fadeDuration = 0;
            colors.disabledColor = new Color(.68f, .68f, .68f, .78f);
            button.colors = colors;
        }

        void RenderCultivation()
        {
            if (Dev?.SwitchExpModal?.Root == null) return;
            Dev.Pool.text = ExpText(Save.SharedExpPool);
            if (devTab == 4) RenderInventory();
            if (devTab == 2) RenderStarPage();
            if (devTab == 3) RenderPotential();
            if (switchOpen) RefreshFruits();
            if (modal != null) RenderModal();
        }
    }
}
