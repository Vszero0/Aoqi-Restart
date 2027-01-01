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
    public sealed partial class StarHuntPanelController : MonoBehaviour
    {
        // === SECTION MAP ===
        // View & bindings → Open / ShowPackage → RefreshHunt → RefreshPackage
        // → ChangeEquipment / Feed → RefreshModal / Exchange → Draw / ShowTip
        [Serializable]
        public struct IdSprite { public int Id; public Sprite Sprite; }

        [Serializable]
        public struct Slot
        {
            public Button Button;
            public Image Icon, Selection;
            public TMP_Text Label;
            [NonSerialized] public StarGodDefinition Definition;
            [NonSerialized] public StarGodInstance Star;
        }

        [Serializable]
        public struct Pager
        {
            public Button Prev, Next;
            public TMP_Text Page;
        }

        [Serializable]
        public struct View
        {
            public Texture2D HuntGrid;
            public Sprite BalancePanel, BalanceField;
            public IdSprite[] StarGodIcons;
            public GameObject HuntFrame, PackageFrame, HuntView, PackageView, CompoundModal;
            public Button[] Mentors;
            public Image[] Glows;
            public TMP_Text[] Costs;
            public Slot[] Tray, Pets, Wheel, Stars, Essences, GoldCells;
            public Pager StarPager, EssencePager, GoldPager;
            public Button Catch, OneKey, Package, Leave, Shortcut, Close, Hunt, Compound, AutoFusion,
                PetPrev, PetNext, Equip, ModalClose, Exchange;
            public Image Portrait, SelectedIcon, PreviewIcon;
            public TMP_Text Gold, Fragments, Toast, PetName, PetPower, Details, EquipText,
                PreviewName, PreviewDesc, FragmentCount, TipText;
            public RectTransform Tooltip;
        }

        [SerializeField] View ui;
        [SerializeField] PetAssetCache cache;
        public event Action OnClosed;
        public bool IsOpen => gameObject.activeSelf;
        GameFlowManager Flow => GameFlowManager.Instance;
        PlayerSaveProfile Save => Flow.ActiveSave;
        CultivationConfigs Config => Flow.Cultivation;
        CultivationV1Catalog Catalog => Flow.CultivationV1;
        PetCultivationServiceV1 cultivation;
        Dictionary<int, StarGodDefinition> definitions;
        ItemHoverTooltip starTooltip;
        Dictionary<int, Sprite> icons;
        readonly List<StarGodInstance> tray = new();
        List<OwnedPetInstance> pets;
        OwnedPetInstance pet;
        StarGodInstance selected, material;
        Button fusion;
        TMP_Text fusionText;
        bool choosingFood;
        StarGodInstance[] stars, essences;
        StarGodDefinition[] golds;
        StarGodDefinition preview;
        int firstPet, starPage, essencePage, goldPage;
        bool bound;
        float toastUntil;
        static readonly string[] MentorNames = { "天之境界", "空之境界", "幻之境界", "光之境界", "神之境界" };
        static readonly string[] QualityNames = { "蓝色星神", "紫色星神", "金色星神", "星元" };
        static readonly string[] QualityHexes = { "#74DDFF", "#EA9CFF", "#FFDE54", "#A2FFC2" };
        static readonly Color32[] LabelColors =
        {
            new(116, 221, 255, 255), new(234, 156, 255, 255), new(255, 222, 84, 255), new(162, 255, 194, 255)
        };

        static string ColoredStar(StarGodDefinition def, bool withQualityTag = false)
        {
            string hex = QualityHexes[(int)def.Quality];
            return withQualityTag
                ? $"<color={hex}>【{QualityNames[(int)def.Quality]}】{def.Name}</color>"
                : $"<color={hex}>「{def.Name}」</color>";
        }

        public void Configure(PetAssetCache assets, View view)
        {
            cache = assets;
            ui = view;
        }

        void Awake() => EnsureBound();

        void EnsureBound()
        {
            if (bound || ui.Leave == null) return;
            bound = true;
            starTooltip = new ItemHoverTooltip((RectTransform)transform, cache);
            ui.Tooltip.gameObject.SetActive(false);
            BindPreview(ui.SelectedIcon, () => selected == null ? null : definitions[selected.ConfigId], () => selected);
            BindPreview(ui.PreviewIcon, () => preview, () => null);
            icons = ui.StarGodIcons.ToDictionary(x => x.Id, x => x.Sprite);
            for (int i = 0; i < ui.Mentors.Length; i++)
            {
                int index = i;
                ui.Mentors[i].onClick.AddListener(() => Hunt(index));
            }
            ui.Leave.onClick.AddListener(Close);
            ui.Close.onClick.AddListener(Close);
            ui.Catch.onClick.AddListener(Collect);
            ui.OneKey.onClick.AddListener(Burst);
            ui.Package.onClick.AddListener(() => ShowPackage(true));
            ui.Hunt.onClick.AddListener(() => ShowPackage(false));
            ui.Shortcut.onClick.AddListener(() => ShowModal(true));
            ui.Compound.onClick.AddListener(() => ShowModal(true));
            ui.ModalClose.onClick.AddListener(() => ShowModal(false));
            ui.Exchange.onClick.AddListener(Exchange);
            ui.PetPrev.onClick.AddListener(() => SelectPet(firstPet - ui.Pets.Length));
            ui.PetNext.onClick.AddListener(() => SelectPet(firstPet + ui.Pets.Length));
            for (int i = 0; i < ui.Pets.Length; i++)
            {
                int index = i;
                ui.Pets[i].Button.onClick.AddListener(() => SelectPet(firstPet + index));
            }
            fusion = Instantiate(ui.Equip, ui.Equip.transform.parent, false);
            fusion.name = "ManualFusion";
            fusionText = fusion.GetComponentInChildren<TMP_Text>(true);
            fusion.onClick.AddListener(ManualFusion);
            ui.Equip.onClick.AddListener(() =>
            {
                if (choosingFood) SelectStar(selected);
                else ChangeEquipment(-1);
            });
            ui.AutoFusion.onClick.AddListener(() => Feed(null));
            BuildHuntLayout();
            BindSlots(ui.Tray, null);
            for (int i = 3; i < ui.Wheel.Length; i++) ui.Wheel[i].Button.gameObject.SetActive(false);
            ((RectTransform)ui.Wheel[1].Button.transform).anchoredPosition = new Vector2(119, -486);
            ((RectTransform)ui.Wheel[2].Button.transform).anchoredPosition = new Vector2(509, -486);
            BindSlots(ui.Wheel, i =>
            {
                if (choosingFood) { Toast("请先确认或取消吞噬。"); return; }
                if (ui.Wheel[i].Star != null) SelectStar(ui.Wheel[i].Star);
                else if (selected != null && !IsEquipped(selected)) ChangeEquipment(i);
                else Toast("请先选择背包中的星神！");
            });
            BindSlots(ui.Stars, i =>
            {
                var candidate = ui.Stars[i].Star;
                if (!choosingFood) { SelectStar(candidate); return; }
                if (candidate == selected || candidate.Locked) { Toast("请选择其他未锁定的星神。"); return; }
                var result = cultivation.PreviewDevour(selected, new[] { candidate });
                if (result.Count == 0) { Toast("该星神不可作为材料。"); return; }
                material = candidate;
                fusion.interactable = true;
                fusionText.text = "确认吞噬";
                ui.Details.text = $"{definitions[selected.ConfigId].Name}  Lv.{selected.Level} → Lv.{result.Level}    经验 +{result.Gain}\n" +
                    $"<color=#FFDA83>将消耗 {definitions[material.ConfigId].Name} Lv.{material.Level}，无法恢复</color>";
            });
            BindSlots(ui.Essences, i => Feed(ui.Essences[i].Star));
            BindSlots(ui.GoldCells, i => { preview = ui.GoldCells[i].Definition; RefreshModal(); });
            BindPager(ui.StarPager, delta => { starPage += delta; RefreshGrids(); });
            BindPager(ui.EssencePager, delta => { essencePage += delta; RefreshGrids(); });
            BindPager(ui.GoldPager, delta =>
            {
                goldPage += delta;
                preview = golds[goldPage * ui.GoldCells.Length];
                RefreshModal();
            });
        }

        void BindSlots(Slot[] slots, Action<int> clicked)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                int index = i;
                var button = slots[i].Button;
                if (clicked != null) button.onClick.AddListener(() => clicked(index));
                if (!button.TryGetComponent<SkillHoverTrigger>(out var hover))
                    hover = button.gameObject.AddComponent<SkillHoverTrigger>();
                hover.Enter = () => ShowTip(slots[index]);
                hover.Exit = HideTip;
            }
        }

        static void BindPager(Pager pager, Action<int> move)
        {
            pager.Prev.onClick.AddListener(() => move(-1));
            pager.Next.onClick.AddListener(() => move(1));
        }

        public void Open(bool startInPackage = false, string petId = null)
        {
            EnsureBound();
            cultivation = new PetCultivationServiceV1(Save, Catalog, Flow.ProgressionConfig, Config);
            definitions = Catalog.Stars.Values.ToDictionary(x => x.Id, x => Present(x, Config));
            var essence = new CultivationEconomyV1(Catalog).Essence;
            for (int i = 0; i < essence.Length; i++)
            {
                int id = 41 + i;
                definitions[id] = new StarGodDefinition { Id = id, Name = Config.Stars[id].Name,
                    Quality = StarQuality.Essence, SupplyExp = essence[i] };
            }
            pets = Save.GetAllActiveBagPets();
            pets.AddRange(Save.GetWarehousePets());
            pet = pets.Find(x => x.InstanceId == petId) ?? pets.FirstOrDefault();
            selected = null;
            tray.Clear();
            tray.AddRange(Save.OwnedStarGods.Where(x => x.AwaitingPickup && !x.CultivationQuarantined && definitions.ContainsKey(x.ConfigId)));
            firstPet = pet == null ? 0 : pets.IndexOf(pet) / ui.Pets.Length * ui.Pets.Length;
            starPage = essencePage = goldPage = 0;
            golds = definitions.Values.Where(x => x.Quality == StarQuality.Gold).OrderBy(x => x.Id).ToArray();
            preview = golds[0];
            gameObject.SetActive(true);
            ShowPackage(startInPackage);
        }

        public void HandleEscape()
        {
            if (ui.CompoundModal.activeSelf) ShowModal(false);
            else Close();
        }

        public void Close()
        {
            if (!IsOpen) return;
            HideTip();
            gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        void ShowPackage(bool package)
        {
            ShowModal(false);
            FinishFlights();
            ui.HuntFrame.SetActive(!package);
            ui.HuntView.SetActive(!package);
            ui.PackageFrame.SetActive(package);
            ui.PackageView.SetActive(package);
            PositionToastBar(package);
            if (package) RefreshPackage();
            else RefreshHunt();
        }

        void ShowModal(bool visible)
        {
            HideTip();
            SetToastVisible(false);
            ui.CompoundModal.SetActive(visible);
            if (visible) RefreshModal();
        }

        // Only the localized labels come from the frozen panel's catalog.
        internal static StarGodDefinition Present(StarGodV1 star, CultivationConfigs labels)
        {
            var label = labels.Stars[star.Id];
            return new StarGodDefinition
            {
                Id = star.Id, Name = label.Name, Stat = label.Stat, Percent = star.ValueKind == "percentBp",
                Quality = star.Quality switch { "A" => StarQuality.Gold, "B" => StarQuality.Purple, _ => StarQuality.Blue },
                SupplyExp = star.SupplyExp, Power = star.Levels.Select(x => x.BattlePower).ToArray(),
                Values = star.Levels.Select(x => x.Value).ToArray()
            };
        }

        bool Lit(int i) => cultivation.IsLit(i);

        void RefreshHunt()
        {
            HideTip();
            RefreshBalances();
            for (int i = 0; i < ui.Mentors.Length; i++)
            {
                bool lit = Lit(i);
                int cost = Catalog.HuntGold[i];
                bool affordable = Save.Gold >= cost;
                // Dim mentors remain clickable so the player can see how to light them.
                ui.Mentors[i].image.color = lit ? Color.white : new Color(.42f, .42f, .48f, 1);
                mentorHalos[i].enabled = lit;
                if (ui.Glows != null && i < ui.Glows.Length && ui.Glows[i] != null)
                    ui.Glows[i].gameObject.SetActive(lit);
                ui.Costs[i].text = Digits(cost);
                ui.Costs[i].color = affordable
                    ? (lit ? DynamicValueColor : new Color32(218, 198, 128, 255))
                    : DynamicAlertColor;
                if (mentorCostPlates != null && i < mentorCostPlates.Length && mentorCostPlates[i] != null)
                    mentorCostPlates[i].color = lit ? Color.white : new Color(0.70f, 0.74f, 0.84f, 0.85f);
                if (mentorCostIcons != null && i < mentorCostIcons.Length && mentorCostIcons[i] != null)
                    mentorCostIcons[i].color = lit ? Color.white : new Color(0.76f, 0.76f, 0.82f, 0.90f);
            }
            for (int i = 0; i < ui.Tray.Length; i++)
                Draw(ref ui.Tray[i], tray.ElementAtOrDefault(i));
        }

        void Hunt(int index)
        {
            if (!Lit(index))
            {
                Toast("请先点击已点亮的<color=#FFE46C>星神使</color>猎星，有概率点亮更高级境界！");
                return;
            }
            int cost = Catalog.HuntGold[index];
            if (Save.Gold < cost) { Toast($"<color=#FF9680>金币不足！</color>需要 <color=#FFE46C>{Digits(cost)}</color> 金币"); return; }
            bool nextWasLit = Lit(index + 1);
            if (tray.Count >= ui.Tray.Length) { Toast("<color=#FF9680>猎星盘已满</color>，请先拾取全部星神！"); return; }
            var got = cultivation.Hunt(index);
            if (got == null) { RefreshHunt(); Toast("<color=#FF9680>星神碎片已达上限</color>，请先前往兑换！"); return; }
            Flow.SaveActive();
            tray.Add(got);
            RefreshHunt();
            LaunchStar(tray.Count - 1, index);
            var def = definitions[got.ConfigId];
            string lit = !nextWasLit && Lit(index + 1) ? $" 点亮了<color=#FFE46C>「{MentorNames[index + 1]}」</color>！" : "";
            Toast($"获得 {ColoredStar(def, true)}！{lit}");
        }

        void Burst()
        {
            if (tray.Count >= ui.Tray.Length) { Toast("<color=#FF9680>猎星盘已满</color>，请先拾取全部星神！"); return; }
            int limit = Math.Min(10, ui.Tray.Length - tray.Count);
            int before = Save.StarFragments, count = 0;
            int[] origins = new int[limit];
            int[] totals = new int[4];
            string reason = "";
            while (count < limit)
            {
                int m = Enumerable.Range(0, 5).Last(Lit);
                if (Save.Gold < Catalog.HuntGold[m])
                {
                    reason = m == 0 ? "<color=#FF9680>金币不足！</color>" : $"<color=#FF9680>金币不足</color>，已保留<color=#FFE46C>「{MentorNames[m]}」</color>";
                    break;
                }
                var got = cultivation.Hunt(m);
                if (got == null) { reason = "<color=#FF9680>请先兑换碎片！</color>"; break; }
                tray.Add(got);
                origins[count] = m;
                totals[(int)definitions[got.ConfigId].Quality]++;
                count++;
            }
            if (count > 0) Flow.SaveActive();
            RefreshHunt();
            for (int i = 0; i < count; i++) LaunchStar(tray.Count - count + i, origins[i], i * .065f);
            int gainedFragments = Save.StarFragments - before;
            string fragPart = gainedFragments > 0 ? $"  碎片<color=#FFE46C>+{Digits(gainedFragments)}</color>" : "";
            string suffix = string.IsNullOrEmpty(reason) ? "" : $"  {reason}";
            Toast(count == 0 ? reason :
                $"一键猎星<color=#FFE46C>×{count}</color>：<color=#FFDE54>金×{totals[2]}</color> <color=#EA9CFF>紫×{totals[1]}</color> <color=#74DDFF>蓝×{totals[0]}</color> <color=#A2FFC2>星元×{totals[3]}</color>{fragPart}{suffix}");
        }

        void Collect()
        {
            FinishFlights();
            int count = tray.RemoveAll(cultivation.Pickup);
            if (count > 0) Flow.SaveActive();
            RefreshHunt();
            Toast(count == 0
                ? "当前猎星盘为空，点击已点亮的<color=#FFE46C>星神使</color>开始猎星吧！"
                : $"已将 <color=#FFE46C>{count}</color> 个星神全部收纳至<color=#74DDFF>星神背包</color>！");
        }

        static bool IsEquipped(StarGodInstance star) => !string.IsNullOrEmpty(star.EquippedPetInstanceId);

        void RefreshPackage()
        {
            var idle = Save.OwnedStarGods.Where(x => !x.AwaitingPickup && !x.CultivationQuarantined && !IsEquipped(x) && definitions.ContainsKey(x.ConfigId));
            stars = idle.Where(x => definitions[x.ConfigId].Quality != StarQuality.Essence)
                .OrderByDescending(x => definitions[x.ConfigId].Quality).ThenByDescending(x => x.Level).ToArray();
            essences = idle.Where(x => definitions[x.ConfigId].Quality == StarQuality.Essence)
                .OrderByDescending(x => definitions[x.ConfigId].SupplyExp).ToArray();
            if (selected != null && !IsEquipped(selected))
                starPage = Array.IndexOf(stars, selected) / ui.Stars.Length;
            starHeading.text = $"星神背包  ({stars.Length})";
            RefreshPet();
            RefreshGrids();
        }

        void SelectPet(int index)
        {
            if (selected != null && IsEquipped(selected)) selected = null;
            firstPet = index / ui.Pets.Length * ui.Pets.Length;
            pet = pets[index];
            RefreshPet();
        }

        void RefreshPet()
        {
            HideTip();
            ui.PetPrev.interactable = firstPet > 0;
            ui.PetNext.interactable = firstPet + ui.Pets.Length < pets.Count;
            for (int i = 0; i < ui.Pets.Length; i++)
            {
                var entry = pets.ElementAtOrDefault(firstPet + i);
                var slot = ui.Pets[i];
                slot.Button.interactable = entry != null;
                SetIcon(slot.Icon, entry == null ? null : cache.GetAvatar(entry.UnitId));
                if (slot.Selection != null) slot.Selection.enabled = entry != null && entry == pet;
            }
            recommendationTitle.gameObject.SetActive(pet != null);
            for (int i = 0; i < recommendations.Length; i++)
            {
                recommendations[i].transform.parent.gameObject.SetActive(pet != null);
                if (pet != null) SetStar(recommendations[i], RecommendedId(i));
            }
            SetIcon(ui.Portrait, pet == null ? null : cache.GetPortrait(pet.UnitId));
            ui.PetName.text = pet == null ? "暂无精灵" : PetAssetCache.GetPetName(pet);
            ui.PetPower.gameObject.SetActive(pet != null);
            if (pet != null)
            {
                int power = PetStatCalculatorV1.ComputeFromSave(Catalog, Save, pet.InstanceId).CurrentPower;
                ui.PetPower.text = petPower.Show(power) ? "" : $"战力 {power}";
            }
            var template = pet == null ? null : Catalog.Pets[pet.UnitId];
            int open = template?.OpenSlots(pet.Level) ?? 0;
            for (int i = 0; i < 3; i++)
            {
                string id = pet?.EquippedStarGodIds.ElementAtOrDefault(i);
                var star = id == null ? null : Save.OwnedStarGods.Find(x => x.InstanceId == id);
                Draw(ref ui.Wheel[i], star);
                ui.Wheel[i].Button.interactable = i < open;
                if (template != null && i >= open)
                {
                    ui.Wheel[i].Label.color = Color.white;
                    ui.Wheel[i].Label.text = $"{template.StarGodSlotLevels[i]}级解锁";
                }
            }
            SelectStar(selected);
        }

        void RefreshGrids()
        {
            HideTip();
            FillGrid(stars, ui.Stars, ui.StarPager, ref starPage);
            FillGrid(essences, ui.Essences, ui.EssencePager, ref essencePage);
        }

        void FillGrid(StarGodInstance[] list, Slot[] slots, Pager pager, ref int page)
        {
            int pages = Math.Max(1, (list.Length + slots.Length - 1) / slots.Length);
            page = Math.Clamp(page, 0, pages - 1);
            UpdatePager(pager, page, pages);
            for (int i = 0; i < slots.Length; i++)
                Draw(ref slots[i], list.ElementAtOrDefault(page * slots.Length + i));
        }

        static void UpdatePager(Pager pager, int index, int count)
        {
            pager.Prev.interactable = index > 0;
            pager.Next.interactable = index + 1 < count;
            pager.Page.text = $"{index + 1} / {count}";
        }

        string Exp(StarGodInstance star) => star.Level == 6 ? "已满级" :
            $"EXP {star.Exp}/{Catalog.Stars[star.ConfigId].Levels[star.Level].Exp}";

        void SelectStar(StarGodInstance star)
        {
            selected = star;
            choosingFood = false;
            material = null;
            fusion.interactable = selected != null && selected.Level < 6;
            fusionText.text = "吞噬星神";
            foreach (var slot in ui.Stars.Concat(ui.Wheel))
                if (slot.Selection != null) slot.Selection.enabled = star != null && slot.Star == star;
            SetStar(ui.SelectedIcon, star?.ConfigId);
            bool equipped = star != null && IsEquipped(star);
            ui.EquipText.text = equipped ? "卸下" : "装备";
            ui.Equip.interactable = false;
            ui.AutoFusion.interactable = false;
            if (star == null)
            {
                ui.Details.text = "选择星神，查看装备与升级效果";
                long available = essences.Where(x => !x.Locked).Sum(x => (long)definitions[x.ConfigId].SupplyExp);
                essencePreview.text = $"可用经验 {available}    选择星神后预览升级结果";
                return;
            }

            var def = definitions[star.ConfigId];
            string status;
            if (equipped)
            {
                status = $"已装备 · {PetAssetCache.GetPetName(pet)}";
                ui.Equip.interactable = true;
            }
            else if (pet == null) status = "暂无精灵";
            else if (ui.Wheel.Take(3).Any(x => x.Star?.ConfigId == star.ConfigId)) status = "已装备同名星神";
            else if (!ui.Wheel.Take(3).Any(x => x.Button.interactable && x.Star == null)) status = "暂无空槽";
            else
            {
                status = $"装备战力 +{def.Power[star.Level - 1]}";
                ui.Equip.interactable = true;
            }
            string heading = $"{def.Name} Lv.{star.Level}    <color=#FFDF83>{status}</color>";
            if (star.Level >= 6)
            {
                ui.Details.text = $"{heading}\n已满级";
                essencePreview.text = "当前星神已满级";
                return;
            }
            long need = Catalog.Stars[star.ConfigId].Levels[star.Level].Exp - star.Exp;
            ui.Details.text = $"{heading}\n{def.Describe(star.Level)} → <color=#96FFE4>{def.Describe(star.Level + 1)}</color>    还需 {need} 经验";
            var batch = cultivation.PreviewDevour(star, essences);
            ui.AutoFusion.interactable = batch.Count > 0;
            essencePreview.text = batch.Count == 0 ? "暂无可用星元" :
                $"消耗 {batch.Count} 个星元    经验 +{batch.Gain}    预计 Lv.{batch.Level}";
        }

        void ChangeEquipment(int slot)
        {
            if (selected == null || pet == null) return;
            bool equipped = IsEquipped(selected);
            if (equipped)
            {
                slot = pet.EquippedStarGodIds.IndexOf(selected.InstanceId);
                if (!cultivation.Unequip(pet, slot)) { Toast("无法卸下该星神！"); return; }
            }
            else
            {
                if (slot < 0) slot = Array.FindIndex(ui.Wheel, 0, 3, x => x.Button.interactable && x.Star == null);
                if (slot < 0) { Toast("已解锁星神槽已满，请先卸下一颗星神！"); return; }
                if (!cultivation.Equip(pet, selected, slot)) { Toast("同一精灵不能重复装备相同星神！"); return; }
            }
            Flow.SaveActive();
            RefreshPackage();
            Toast($"已{(equipped ? "卸下" : "装备")}{ColoredStar(definitions[selected.ConfigId])}！");
        }

        void ManualFusion()
        {
            if (material != null)
            {
                if (!cultivation.Devour(selected, material)) { Toast("<color=#FF9680>无法吞噬所选星神。</color>"); return; }
                Flow.SaveActive();
                RefreshPackage();
                Toast($"融合成功，{ColoredStar(definitions[selected.ConfigId])} 当前 <color=#FFE46C>Lv.{selected.Level}</color>！");
                return;
            }
            if (choosingFood) return;
            choosingFood = true;
            ui.Equip.interactable = true;
            ui.EquipText.text = "取消吞噬";
            fusion.interactable = false;
            fusionText.text = "确认吞噬";
            ui.AutoFusion.interactable = false;
            essencePreview.text = "手动吞噬中，请从上方选择材料星神";
            ui.Details.text = "请选择背包中的星神作为材料，确认后材料将消失。";
        }

        // The batch iterates a snapshot filtered to idle essences, even as Devour removes inventory entries.
        void Feed(StarGodInstance single)
        {
            if (choosingFood) { Toast("请先完成或取消吞噬星神。"); return; }
            if (selected == null) { Toast("请先选择要升级的星神！"); return; }
            if (selected.Level >= 6) { Toast("该星神已满级！"); return; }
            int consumed = 0;
            foreach (var food in single == null ? essences : new[] { single })
            {
                if (selected.Level == 6) break;
                if (definitions[food.ConfigId].Quality != StarQuality.Essence || !cultivation.Devour(selected, food)) continue;
                tray.Remove(food);
                consumed++;
            }
            if (consumed == 0) { Toast("暂无可用星元！"); return; }
            Flow.SaveActive();
            RefreshPackage();
            string source = single == null ? $"<color=#A2FFC2>{consumed} 个星元</color>" : ColoredStar(definitions[single.ConfigId]);
            Toast($"{ColoredStar(definitions[selected.ConfigId])} 吞噬{source}，当前 <color=#FFE46C>Lv.{selected.Level}</color>！");
        }

        void RefreshModal()
        {
            HideTip();
            int size = ui.GoldCells.Length;
            UpdatePager(ui.GoldPager, goldPage, (golds.Length + size - 1) / size);
            for (int i = 0; i < size; i++)
            {
                var def = golds.ElementAtOrDefault(goldPage * size + i);
                ref var slot = ref ui.GoldCells[i];
                slot.Definition = def;
                slot.Button.gameObject.SetActive(def != null);
                if (def == null) continue;
                SetStar(slot.Icon, def.Id);
                slot.Label.text = def.Name;
                slot.Selection.enabled = def == preview;
            }
            SetStar(ui.PreviewIcon, preview.Id);
            ui.PreviewName.text = preview.Name;
            ui.PreviewDesc.text = $"Lv.1：{preview.Describe(1)}\n满级 Lv.6：{preview.Describe(6)}\n满级战力：+{Digits(preview.Power[5])}";
            ui.FragmentCount.richText = true;
            string numHex = Save.StarFragments >= CultivationEconomyV1.Exchange ? "#0F6F2A" : "#D83321";
            ui.FragmentCount.color = new Color32(18, 52, 102, 255);
            ui.FragmentCount.text = $"金色星神碎片  <color={numHex}>{Digits(Save.StarFragments)} / {Digits(CultivationEconomyV1.Exchange)}</color>";
        }

        void Exchange()
        {
            if (Save.StarFragments < CultivationEconomyV1.Exchange)
            {
                Toast($"<color=#FF9680>星神碎片不足！</color>需要 <color=#FFE46C>{Digits(CultivationEconomyV1.Exchange)}</color> 个碎片");
                return;
            }
            var award = cultivation.ExchangeFragments(preview.Id);
            if (award == null) return;
            Flow.SaveActive();
            selected = award;
            RefreshHunt();
            RefreshPackage();
            RefreshModal();
            Toast($"成功兑换经典金色星神 {ColoredStar(preview)}！");
        }

        static void SetIcon(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite != null;
        }

        void Draw(ref Slot slot, StarGodInstance star)
        {
            slot.Star = star;
            slot.Definition = star == null ? null : definitions[star.ConfigId];
            slot.Button.interactable = star != null;
            SetStar(slot.Icon, star?.ConfigId);
            if (slot.Selection != null) slot.Selection.enabled = star != null && star == selected;
            if (slot.Label == null) return;
            if (star == null) { slot.Label.text = ""; return; }
            var def = slot.Definition;
            slot.Label.color = LabelColors[(int)def.Quality];
            slot.Label.text = def.Quality == StarQuality.Essence ? $"+{def.SupplyExp}" : $"Lv.{star.Level}";
        }

        void SetStar(Image image, int? id) =>
            StarGodIcon.Bind(image, cache, id ?? 0, id.HasValue ? icons[id.Value] : null);

        void BindPreview(Image image, Func<StarGodDefinition> definition, Func<StarGodInstance> instance)
        {
            image.raycastTarget = true;
            var hover = image.GetComponent<SkillHoverTrigger>() ?? image.gameObject.AddComponent<SkillHoverTrigger>();
            hover.Enter = () => ShowStar(image.rectTransform, definition(), instance());
            hover.Exit = HideTip;
        }

        void ShowTip(Slot slot) => ShowStar((RectTransform)slot.Button.transform, slot.Definition, slot.Star);

        void ShowStar(RectTransform anchor, StarGodDefinition def, StarGodInstance star)
        {
            if (def == null) return;
            string progress = star != null && def.Quality != StarQuality.Essence ? Exp(star) : null;
            starTooltip.ShowStar(anchor, Save, def, star, progress);
        }

        void HideTip() => starTooltip?.Hide();

        void SetToastVisible(bool visible)
        {
            if (toastPlate != null) toastPlate.gameObject.SetActive(visible);
            if (ui.Toast != null) ui.Toast.gameObject.SetActive(visible);
        }

        void Toast(string message)
        {
            ui.Toast.text = message;
            SetToastVisible(true);
            toastUntil = Time.unscaledTime + 3.2f;
        }

        void Update()
        {
            if (bound && ui.HuntView.activeSelf && !ui.CompoundModal.activeSelf) AnimateHunt();
            bool showing = toastPlate != null ? toastPlate.gameObject.activeSelf : ui.Toast.gameObject.activeSelf;
            if (showing && Time.unscaledTime >= toastUntil)
                SetToastVisible(false);
        }
    }
}
