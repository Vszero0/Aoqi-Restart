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
        PetCultivationService cultivation;
        int itemPage, starSlot;
        bool followSelection, restoreOptionalLayer;
        readonly CultivationItem[] visibleItems = new CultivationItem[12];
        GameFlowManager Flow => GameFlowManager.Instance;
        PlayerSaveProfile Save => Flow.ActiveSave;
        CultivationConfigs Config => Flow.Cultivation;

        Dictionary<int, Sprite> itemIcons, starIcons;
        Sprite GetItemIcon(int id) => (itemIcons ??= Dev.ItemIcons.ToDictionary(x => x.Id, x => x.Sprite)).GetValueOrDefault(id);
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

        string Progress(StarGodInstance star) => star.Level >= 6 ? "已满级" :
            $"经验 {ExpText(star.Exp)}/{ExpText(Config.UpgradeExp[star.Level - 1])}";

        void StarDetail(RectTransform anchor, StarGodInstance star, bool idle = false)
        {
            if (star == null) return;
            var def = Config.Stars[star.ConfigId];
            ShowDetailTooltip(anchor, $"{def.Name}  Lv.{star.Level}",
                $"{def.Describe(star.Level)}\n星神战力：+{def.Power[star.Level - 1]}\n{Progress(star)}\n" +
                (idle ? "点击装备到当前槽位" : "点击管理装卸与升级"));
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
            Dev.Hunt.onClick.AddListener(() => OnOpenStarHuntRequested?.Invoke());
            Dev.Back.onClick.AddListener(() => { itemPage--; RenderInventory(); });
            Dev.Forward.onClick.AddListener(() => { itemPage++; RenderInventory(); });
            for (int i = 0; i < Dev.Grid.Length; i++)
            {
                int index = i;
                BindDetail(Dev.Grid[i], anchor => ItemDetail(anchor, visibleItems[index]));
                Dev.Grid[i].onClick.AddListener(() => UseItem(visibleItems[index]));
            }
            for (int i = 0; i < Dev.Wheel.Length; i++)
            {
                int index = i;
                BindDetail(Dev.Wheel[i], anchor => StarDetail(anchor, Equipped(index)));
                Dev.Wheel[i].onClick.AddListener(() => { starSlot = index; OpenModal(Dev.StarGodDrawer); });
            }
            Dev.Unequip.onClick.AddListener(() =>
                Finish(cultivation.Unequip(selected, starSlot), "已卸下星神。", "此槽位没有星神。"));
            Dev.Feed.onClick.AddListener(FeedStar);
            foreach (var panel in new[] { Dev.GiftPotionModal, Dev.StarGodDrawer })
                panel.Close.onClick.AddListener(() => CloseCultivationModal());
        }

        public bool CloseCultivationModal()
        {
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
            if (restoreOptionalLayer && Dev.OptionalLayer != null) Dev.OptionalLayer.SetActive(true);
            return true;
        }

        void PrepareModal()
        {
            CloseCultivationModal();
            HideTip();
            restoreOptionalLayer = Dev.OptionalLayer != null && Dev.OptionalLayer.activeSelf;
            if (restoreOptionalLayer) Dev.OptionalLayer.SetActive(false);
        }

        void OpenModal(CultivationModal panel)
        {
            PrepareModal();
            modal = panel;
            panel.Feedback.text = "";
            panel.Root.SetActive(true);
            panel.List.StopMovement();
            panel.List.content.anchoredPosition = Vector2.zero;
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
            bool ok = cultivation.SpendSharedExp(selected, levels);
            Finish(ok, $"【{name}】升至 Lv.{selected.Level}！", capped ? "已经满级。" : "共享经验池不足，请先转化经验果。");
        }

        void UseItem(CultivationItem item)
        {
            if (item == null) return;
            string name = PetAssetCache.GetPetName(selected);
            bool potion = item.Kind == CultivationItemKind.Potion;
            bool ok = potion ? cultivation.UseTalentPotion(selected, item.Id) : cultivation.FeedFruit(selected, item.Id);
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
            fruits = cultivation.OwnedItems(CultivationItemKind.Exp).ToArray();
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
                if (count > 0) cultivation.ConvertToExpPool(item.Id, count);
            }
            quantities.Clear();
            Flow.SaveActive();
            Refresh();
            ExpView.Feedback.text = $"成功转化 {ExpText(converted)} 经验！";
        }

        void RenderInventory()
        {
            HideTip();
            var entries = cultivation.OwnedItems().ToArray();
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
                Dev.Counts[i].text = Save.ItemInventory[item.Id].ToString();
            }
        }

        StarGodInstance Equipped(int index)
        {
            var id = selected.EquippedStarGodIds.ElementAtOrDefault(index);
            return string.IsNullOrEmpty(id) ? null : Save.OwnedStarGods.Find(x => x.InstanceId == id);
        }

        static string QualityColor(StarQuality quality) => quality switch
        {
            StarQuality.Gold => "#FFDF62", StarQuality.Purple => "#E1ADFF", _ => "#8DE3FF"
        };

        string StarLabel(StarGodInstance star)
        {
            var def = Config.Stars[star.ConfigId];
            return $"<color={QualityColor(def.Quality)}>{def.Name}</color> Lv.{star.Level}";
        }

        void RenderCultivation()
        {
            if (Dev?.SwitchExpModal?.Root == null) return;
            cultivation = new PetCultivationService(Save, Flow.FullUnitCatalog, Flow.ProgressionConfig, Config);
            Dev.Pool.text = ExpText(Save.SharedExpPool);
            RenderInventory();
            for (int i = 0; i < Dev.Wheel.Length; i++)
            {
                var star = Equipped(i);
                SetIcon(Dev.WheelIcons[i], star == null ? null : GetStarIcon(star.ConfigId));
                Dev.StarNames[i].text = star == null ? string.Empty : StarLabel(star);
            }
            if (switchOpen) RefreshFruits();
            if (modal != null) RenderModal();
        }

        void RenderModal()
        {
            int count = 0;
            void Row(string text, Sprite icon, Action<RectTransform> hover, UnityEngine.Events.UnityAction click)
            {
                if (count == modal.Rows.Count)
                    modal.Rows.Add(Instantiate(modal.RowTemplate, modal.List.content, false));
                var row = modal.Rows[count++];
                row.gameObject.SetActive(true);
                ((RectTransform)row.transform).anchoredPosition = new Vector2(0, -76 * (count - 1));
                row.transform.Find("Description").GetComponent<TMP_Text>().text = text;
                row.onClick.RemoveAllListeners();
                row.onClick.AddListener(click);
                SetIcon(row.transform.Find("Icon").GetComponent<Image>(), icon);
                BindDetail(row, hover);
            }

            if (modal == Dev.StarGodDrawer)
            {
                RenderStarHeader();
                foreach (var star in FreeStars(false).OrderByDescending(x => Config.Stars[x.ConfigId].Quality).ThenBy(x => x.ConfigId))
                    Row($"{StarLabel(star)}      {Config.Stars[star.ConfigId].Describe(star.Level)}",
                        GetStarIcon(star.ConfigId), anchor => StarDetail(anchor, star, true), () => Equip(star));
            }
            else
            {
                modal.Header.text = $"{PetAssetCache.GetPetName(selected)}    ·    当前天赋  {selected.TalentTier}";
                foreach (var item in cultivation.OwnedItems(CultivationItemKind.Potion))
                    Row($"{item.Name}   ×{Save.ItemInventory[item.Id]}", GetItemIcon(item.Id),
                        anchor => ItemDetail(anchor, item), () => UseItem(item));
            }
            for (int i = count; i < modal.Rows.Count; i++) modal.Rows[i].gameObject.SetActive(false);
            modal.Empty.gameObject.SetActive(count == 0);
            var content = modal.List.content;
            content.sizeDelta = new Vector2(content.sizeDelta.x, count * 76);
            float bottom = Mathf.Max(0, content.sizeDelta.y - modal.List.viewport.rect.height);
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(content.anchoredPosition.y, 0, bottom));
        }

        IEnumerable<StarGodInstance> FreeStars(bool essence) => Save.OwnedStarGods.Where(x =>
            string.IsNullOrEmpty(x.EquippedPetInstanceId) && Config.Stars.TryGetValue(x.ConfigId, out var def)
            && (def.Quality == StarQuality.Essence) == essence);

        StarGodInstance NextEssence() => FreeStars(true).OrderBy(x => Config.Stars[x.ConfigId].SupplyExp).FirstOrDefault();

        void RenderStarHeader()
        {
            var star = Equipped(starSlot);
            Dev.Unequip.gameObject.SetActive(star != null);
            Dev.Feed.gameObject.SetActive(star != null);
            modal.Footer.text = "点击列表装备星神，滚轮或拖动查看更多。";
            modal.Header.text = $"槽位 {starSlot + 1}    ·    空槽位";
            if (star == null) return;
            var def = Config.Stars[star.ConfigId];
            modal.Header.text = $"{def.Name}  Lv.{star.Level}    {def.Describe(star.Level)}    {Progress(star)}";
            var food = NextEssence();
            Dev.Feed.interactable = food != null && star.Level < 6;
            string hint = star.Level >= 6 ? "已满级" : food == null ? "暂无星元" :
                $"下次消耗「{Config.Stars[food.ConfigId].Name}」×1，增加 {ExpText(Config.Stars[food.ConfigId].SupplyExp)} 经验";
            modal.Footer.text = hint + "    ·    更换前请先卸下，滚轮查看更多。";
        }

        void FeedStar()
        {
            var star = Equipped(starSlot);
            if (star == null) return;
            bool ok = cultivation.Devour(star, NextEssence());
            Finish(ok, $"已喂养「{Config.Stars[star.ConfigId].Name}」，当前 Lv.{star.Level}。", "星元不足或星神已满级。");
        }

        void Equip(StarGodInstance star)
        {
            bool duplicate = Save.OwnedStarGods.Any(x => x.ConfigId == star.ConfigId && selected.EquippedStarGodIds.Contains(x.InstanceId));
            Finish(cultivation.Equip(selected, star, starSlot), $"已装备「{Config.Stars[star.ConfigId].Name}」。",
                duplicate ? "同一只精灵不能重复装备相同星神。" : "请先卸下当前槽位的星神。");
        }
    }
}
