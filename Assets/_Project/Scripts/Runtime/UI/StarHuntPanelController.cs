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
    public sealed class StarHuntPanelController : MonoBehaviour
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
        static readonly Color32[] LabelColors =
        {
            new(116, 221, 255, 255), new(234, 156, 255, 255), new(255, 222, 84, 255), new(162, 255, 194, 255)
        };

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
            ((RectTransform)fusion.transform).anchoredPosition = new Vector2(300, -638);
            fusionText = fusion.GetComponentInChildren<TMP_Text>(true);
            fusion.onClick.AddListener(ManualFusion);
            ui.Equip.onClick.AddListener(() => ChangeEquipment(-1));
            ui.AutoFusion.onClick.AddListener(() => Feed(null));
            BindSlots(ui.Tray, null);
            for (int i = 3; i < ui.Wheel.Length; i++) ui.Wheel[i].Button.gameObject.SetActive(false);
            ((RectTransform)ui.Wheel[1].Button.transform).anchoredPosition = new Vector2(119, -486);
            ((RectTransform)ui.Wheel[2].Button.transform).anchoredPosition = new Vector2(509, -486);
            BindSlots(ui.Wheel, i =>
            {
                if (ui.Wheel[i].Star != null) SelectStar(ui.Wheel[i].Star);
                else if (selected != null && !IsEquipped(selected)) ChangeEquipment(i);
                else Toast("请先选择背包中的星神！");
            });
            BindSlots(ui.Stars, i =>
            {
                var candidate = ui.Stars[i].Star;
                if (!choosingFood) { SelectStar(candidate); return; }
                if (candidate == selected || candidate.Locked) { Toast("请选择其他未锁定的星神。"); return; }
                material = candidate;
                fusionText.text = "确认吞噬";
                ui.Details.text = $"{definitions[selected.ConfigId].Name} Lv.{selected.Level} 将吞噬\n{definitions[material.ConfigId].Name} Lv.{material.Level}（消耗后消失）";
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
            pets = Save.GetBagPets();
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
            ui.HuntFrame.SetActive(!package);
            ui.HuntView.SetActive(!package);
            ui.PackageFrame.SetActive(package);
            ui.PackageView.SetActive(package);
            if (package) RefreshPackage();
            else RefreshHunt();
        }

        void ShowModal(bool visible)
        {
            HideTip();
            ui.Toast.gameObject.SetActive(false);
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
            ui.Gold.text = Save.Gold.ToString();
            ui.Fragments.text = $"星神碎片：{Save.StarFragments}";
            for (int i = 0; i < ui.Mentors.Length; i++)
            {
                // Dim mentors remain clickable so the player can see how to light them.
                ui.Mentors[i].image.color = Lit(i) ? Color.white : new Color(.42f, .42f, .48f, 1);
                ui.Glows[i].enabled = Lit(i);
                ui.Costs[i].text = $"{Catalog.HuntGold[i]} 金币";
            }
            for (int i = 0; i < ui.Tray.Length; i++)
                Draw(ref ui.Tray[i], tray.ElementAtOrDefault(i));
        }

        void Hunt(int index)
        {
            if (!Lit(index))
            {
                Toast("请先点击已点亮的星神使猎星，有概率点亮更高级星神使！");
                return;
            }
            int cost = Catalog.HuntGold[index];
            if (Save.Gold < cost) { Toast($"金币不足！需要 {cost} 金币"); return; }
            bool nextWasLit = Lit(index + 1);
            if (tray.Count >= ui.Tray.Length) { Toast("猎星盘已满，请先收取！"); return; }
            var got = cultivation.Hunt(index);
            if (got == null) { RefreshHunt(); Toast("星神碎片已达上限，请先兑换！"); return; }
            Flow.SaveActive();
            tray.Add(got);
            RefreshHunt();
            var def = definitions[got.ConfigId];
            string lit = !nextWasLit && Lit(index + 1) ? $"点亮了「{MentorNames[index + 1]}」！" : "";
            Toast($"获得【{QualityNames[(int)def.Quality]}】{def.Name}！{lit}");
        }

        void Burst()
        {
            if (tray.Count >= ui.Tray.Length) { Toast("猎星盘已满，请先收取！"); return; }
            int limit = Math.Min(10, ui.Tray.Length - tray.Count);
            int before = Save.StarFragments, count = 0;
            int[] totals = new int[4];
            string reason = "";
            while (count < limit)
            {
                int m = Enumerable.Range(0, 5).Last(Lit);
                if (Save.Gold < Catalog.HuntGold[m])
                {
                    reason = m == 0 ? "金币不足！" : $"金币不足，已保留「{MentorNames[m]}」！";
                    break;
                }
                var got = cultivation.Hunt(m);
                if (got == null) { reason = "请先兑换碎片！"; break; }
                tray.Add(got);
                totals[(int)definitions[got.ConfigId].Quality]++;
                count++;
            }
            if (count > 0) Flow.SaveActive();
            RefreshHunt();
            Toast(count == 0 ? reason :
                $"一键猎星 ×{count}：金×{totals[2]} 紫×{totals[1]} 蓝×{totals[0]} 星元×{totals[3]}，星神碎片 +{Save.StarFragments - before}！{reason}");
        }

        void Collect()
        {
            int count = tray.RemoveAll(cultivation.Pickup);
            if (count > 0) Flow.SaveActive();
            RefreshHunt();
            Toast(count == 0 ? "当前猎星盘为空，点击已点亮的星神使开始猎星吧！" : $"已将 {count} 个星神全部收纳至星神背包！");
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
            SetIcon(ui.Portrait, pet == null ? null : cache.GetPortrait(pet.UnitId));
            ui.PetName.text = pet == null ? "暂无精灵" : PetAssetCache.GetPetName(pet);
            ui.PetPower.text = pet == null ? "" : $"战力 {PetStatCalculatorV1.ComputeFromSave(Catalog, Save, pet.InstanceId).CurrentPower}";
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
            SetIcon(ui.SelectedIcon, star == null ? null : icons[star.ConfigId]);
            ui.Equip.interactable = pet != null && star != null;
            ui.EquipText.text = star != null && IsEquipped(star) ? "卸下" : "装备";
            if (star == null)
            {
                ui.Details.text = "选择星神可装备或卸下\n点击星元升级，一键合成仅消耗星元";
                return;
            }
            var def = definitions[star.ConfigId];
            ui.Details.text = $"{def.Name} Lv.{star.Level}  {def.Describe(star.Level)}\n{Exp(star)}";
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
            Toast($"已{(equipped ? "卸下" : "装备")}「{definitions[selected.ConfigId].Name}」！");
        }

        void ManualFusion()
        {
            if (material != null)
            {
                if (!cultivation.Devour(selected, material)) { Toast("无法吞噬所选星神。"); return; }
                Flow.SaveActive();
                RefreshPackage();
                Toast($"融合成功，当前 Lv.{selected.Level}！");
                return;
            }
            if (choosingFood) { SelectStar(selected); return; }
            choosingFood = true;
            fusionText.text = "取消吞噬";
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
            string source = single == null ? $"{consumed} 个星元" : $"「{definitions[single.ConfigId].Name}」";
            Toast($"「{definitions[selected.ConfigId].Name}」吞噬{source}，当前 Lv.{selected.Level}！");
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
                SetIcon(slot.Icon, icons[def.Id]);
                slot.Label.text = def.Name;
                slot.Selection.enabled = def == preview;
            }
            SetIcon(ui.PreviewIcon, icons[preview.Id]);
            ui.PreviewName.text = preview.Name;
            ui.PreviewDesc.text = $"Lv.1：{preview.Describe(1)}\n满级 Lv.6：{preview.Describe(6)}\n满级战力：+{preview.Power[5]}";
            ui.FragmentCount.text = $"碎片：{Save.StarFragments} / {CultivationEconomyV1.Exchange}";
            ui.FragmentCount.color = Save.StarFragments >= CultivationEconomyV1.Exchange ?
                new Color32(15, 111, 42, 255) : new Color32(216, 51, 33, 255);
        }

        void Exchange()
        {
            if (Save.StarFragments < CultivationEconomyV1.Exchange)
            {
                Toast($"星神碎片不足！需要 {CultivationEconomyV1.Exchange} 个碎片");
                return;
            }
            var award = cultivation.ExchangeFragments(preview.Id);
            if (award == null) return;
            Flow.SaveActive();
            selected = award;
            RefreshHunt();
            RefreshPackage();
            RefreshModal();
            Toast($"成功兑换经典金色星神「{preview.Name}」！");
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
            SetIcon(slot.Icon, star == null ? null : icons[star.ConfigId]);
            if (slot.Selection != null) slot.Selection.enabled = star != null && star == selected;
            if (slot.Label == null) return;
            if (star == null) { slot.Label.text = ""; return; }
            var def = slot.Definition;
            slot.Label.color = LabelColors[(int)def.Quality];
            slot.Label.text = def.Quality == StarQuality.Essence ? $"+{def.SupplyExp}" : $"Lv.{star.Level}";
        }

        void ShowTip(Slot slot)
        {
            var def = slot.Definition;
            if (def == null) return;
            int level = slot.Star == null ? 1 : slot.Star.Level;
            string progress = def.Quality == StarQuality.Essence ? "" : slot.Star == null ? $"满级：{def.Describe(6)}" : Exp(slot.Star);
            ui.TipText.text = def.Quality == StarQuality.Essence ?
                $"<color=#FFFFFF>{def.Name}</color>\n<color=#FFCC00>{def.Describe(level)}\n可被星神吞噬以提升等级</color>" :
                $"<color=#FFFFFF>{def.Name}  Lv.{level}  【{QualityNames[(int)def.Quality]}】</color>\n<color=#FFCC00>{def.Describe(level)}\n战力 +{def.Power[level - 1]}\n{progress}</color>";
            var root = (RectTransform)transform;
            var anchor = (RectTransform)slot.Button.transform;
            var center = root.InverseTransformPoint(anchor.TransformPoint(anchor.rect.center));
            var tip = ui.Tooltip;
            float prefH = Mathf.Clamp(ui.TipText.GetPreferredValues(ui.TipText.text, 412f, Mathf.Infinity).y + 52f, 180f, 360f);
            tip.sizeDelta = new Vector2(460f, prefH);
            var bounds = root.rect;
            var rect = tip.rect;
            float edge = anchor.rect.width * .5f + 12;
            float left = center.x + edge;
            if (left + rect.width > bounds.xMax) left = center.x - edge - rect.width;
            float maxTop = (ui.HuntView.activeSelf && !ui.CompoundModal.activeSelf)
                ? bounds.yMax - 722f - rect.yMax
                : bounds.yMax - rect.yMax;
            tip.localPosition = new Vector3(
                Mathf.Clamp(left - rect.xMin, bounds.xMin - rect.xMin, bounds.xMax - rect.xMax),
                Mathf.Clamp(center.y - rect.center.y, bounds.yMin - rect.yMin, maxTop), 0);
            tip.SetAsLastSibling();
            tip.gameObject.SetActive(true);
        }

        void HideTip() => ui.Tooltip.gameObject.SetActive(false);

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
    }
}
