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
            string effect = item.Kind switch
            {
                CultivationItemKind.Exp => $"每个可得 {ExpText(item.Value)} 经验，可转入经验池。",
                CultivationItemKind.Level => $"精灵提升 {item.Value} 级，不可转入经验池。",
                CultivationItemKind.Target => $"精灵直升至 {item.Value} 级，不可转入经验池。",
                _ => "提升精灵天赋。天赋没有提升时不消耗药水。"
            };
            ShowDetailTooltip(anchor, item.Name, effect + (converting ? "\n使用下方按钮选择转化数量。" : "\n点击使用一个。"));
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
            BindFruitTray();
            talentSummary = PotentialText(ui.DevPanels[1].transform, "", 1110, 536, 648, 46, 24, DeepSea);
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
            potionIndex = Array.FindIndex(PotionIds, id => Config.Items[id].Value > SnapshotV1(selected).Tier
                && PotionCount(id) > 0);
            if (potionIndex < 0) potionIndex = 0;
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
            string name = PetAssetCache.GetPetName(selected);
            bool capped = selected.Level >= Flow.ProgressionConfig.MaxLevel;
            bool ok = V1.SpendSharedExp(selected, Math.Min(selected.Level + levels, Flow.ProgressionConfig.MaxLevel));
            Finish(ok, $"【{name}】升至 Lv.{selected.Level}！", capped ? "已经满级。" : "共享经验池不足，请先转化经验果。");
        }

        void UseItem(CultivationItem item)
        {
            if (item == null) return;
            string name = PetAssetCache.GetPetName(selected);
            bool potion = item.Kind == CultivationItemKind.Potion;
            bool ok = potion ? V1.UseTalentPotion(selected, PotionKey(item.Id)) : V1.FeedFruit(selected, item.Id);
            string result = potion ? $"天赋提升至{selected.TalentTier}" :
                item.CanConvertToExpPool ? $"获得 {ExpText(item.Value)} 经验，Lv.{selected.Level}" : $"直升至 Lv.{selected.Level}";
            Finish(ok, $"【{name}】使用「{item.Name}」，{result}！",
                potion ? "已有待选天赋或药水无法继续提升，未消耗。"
                       : "已满级或达到目标等级，未消耗。");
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
            var entries = Config.Items.Values.Where(x => x.Kind != CultivationItemKind.Potion).OrderBy(x => x.Kind).ThenBy(x => x.Value).ToArray();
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
                Dev.Grid[i].interactable = Save.ItemInventory.GetValueOrDefault(item.Id) > 0;
            }
        }

        StarGodInstance Equipped(int index)
        {
            var id = selected.EquippedStarGodIds.ElementAtOrDefault(index);
            return string.IsNullOrEmpty(id) ? null : Save.OwnedStarGods.Find(x => x.InstanceId == id);
        }

        TMP_Text talentSummary;
        readonly List<(CultivationItem item, Button button, TMP_Text count)> fruitTray = new();

        void BindFruitTray()
        {
            foreach (var item in Config.Items.Values.Where(x => x.Kind != CultivationItemKind.Potion)
                .OrderBy(x => x.Kind).ThenBy(x => x.Value))
            {
                var tile = PotentialBox(ui.DevPanels[0].transform, item.Name, 1093 + 64*fruitTray.Count,
                    511, 61, 78, new Color32(16, 67, 137, 194));
                tile.raycastTarget = true;
                var icon = PotentialBox(tile.transform, "Fruit", 4, 0, 53, 53, Color.white);
                icon.sprite = GetItemIcon(item.Id);
                icon.preserveAspect = true;
                var button = tile.gameObject.AddComponent<Button>();
                button.targetGraphic = icon;
                button.onClick.AddListener(() => UseItem(item));
                BindDetail(tile, anchor => ItemDetail(anchor, item));
                fruitTray.Add((item, button, PotentialText(tile.transform, "", 0, 50, 61, 26, 21, Color.white)));
            }
        }

        void RenderCultivation()
        {
            if (Dev?.SwitchExpModal?.Root == null) return;
            Dev.Pool.text = ExpText(Save.SharedExpPool);
            if (devTab == 4) RenderInventory();
            if (devTab == 0)
                foreach (var tile in fruitTray)
                {
                    int count = Save.GetItemCount(tile.item.Id.ToString());
                    tile.count.text = $"×{count}";
                    tile.button.interactable = count > 0 && selected.Level < Flow.ProgressionConfig.MaxLevel;
                }
            if (devTab == 1)
            {
                var snapshot = SnapshotV1(selected);
                string excluded = snapshot.ExcludedTalent == 0 ? "物攻" : "魔攻";
                talentSummary.text = $"{PetStatCalculator.TierName(snapshot.Tier)}    有效天赋 {snapshot.UsefulTalent}/434    {excluded}不计入战力";
            }
            if (devTab == 2) RenderStarPage();
            if (devTab == 3) RenderPotential();
            if (switchOpen) RefreshFruits();
            if (modal != null) RenderModal();
        }
    }
}
