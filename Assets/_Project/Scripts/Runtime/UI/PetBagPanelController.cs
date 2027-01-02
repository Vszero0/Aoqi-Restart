using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    internal static class PetProgressDisplay
    {
        public static (float Level, float Experience, string Text) Calculate(PetProgressionConfig cfg, OwnedPetInstance pet)
        {
            int maxLevel = Math.Max(1, cfg?.MaxLevel ?? 100);
            float level = Math.Clamp((float)pet.Level / maxLevel, 0f, 1f);
            if (pet.Level >= maxLevel) return (level, 1f, "已满级");
            if (cfg == null) return (level, 0f, "经验 —");

            long start = PetProgressionService.GetRequiredTotalExp(cfg, pet.UnitId, pet.Level);
            long next = PetProgressionService.GetRequiredTotalExp(cfg, pet.UnitId, pet.Level + 1);
            long current = Math.Max(0L, pet.Exp - start);
            long needed = Math.Max(1L, next - start);
            return (level, Math.Min(1f, (float)current / needed), $"经验 {current}/{needed}");
        }
    }

    public sealed partial class PetBagPanelController : MonoBehaviour
    {
        [Serializable]
        public class Slot
        {
            public Button Button;
            public Image Background, Avatar, Hp;
            public GameObject Content, Deployed;
            public TMP_Text Name, Level, Health;
        }

        [Serializable]
        public class Switch
        {
            public Button Off, On;
            public void Bind(UnityEngine.Events.UnityAction click)
            {
                Off.onClick.AddListener(click);
                On.onClick.AddListener(click);
            }
            public void Show(bool active)
            {
                Off.gameObject.SetActive(!active);
                On.gameObject.SetActive(active);
            }
        }

        [Serializable]
        public class Number
        {
            public Rect Area;
            public Sprite[] Glyphs;
            public Image[] Cells;

            public void Render(int value, bool center = false)
            {
                string text = Math.Max(0, value).ToString();
                float total = 0;
                for (int i = 0; i < Cells.Length; i++)
                {
                    var cell = Cells[i];
                    cell.enabled = i < text.Length;
                    if (!cell.enabled) continue;
                    cell.sprite = Glyphs[text[i] - '0'];
                    total += cell.sprite.rect.width / cell.sprite.rect.height;
                }
                float spacing = 2f;
                float h = Mathf.Min(Area.height, (Area.width - spacing * Math.Max(0, text.Length - 1)) / Math.Max(0.01f, total));
                float renderedWidth = h * total + spacing * Math.Max(0, text.Length - 1);
                float x = center ? Area.x + (Area.width - renderedWidth) * 0.5f : Area.x;
                foreach (var cell in Cells)
                {
                    if (!cell.enabled) break;
                    var r = cell.sprite.rect;
                    float w = h * r.width / r.height;
                    cell.rectTransform.anchoredPosition = new Vector2(x, -Area.y - (Area.height - h) / 2);
                    cell.rectTransform.sizeDelta = new Vector2(w, h);
                    x += w + spacing;
                }
            }
        }

        [Serializable]
        public class View
        {
            public CultivationView Cultivation;
            public Button Close, Prev, Next, Sort, Heal, Warehouse, Tactics, Store, Elite, Release;
            public Button[] Optional;
            public GameObject Showcase, ModernView, ModernInfo, Empty, OptionalInfoTab;
            public GameObject[] Panels, DevPanels;
            public Switch[] TopModes, Tabs, DevTabs, Pages;
            public Slot[] Slots;
            public Sprite NormalSlot, SelectedSlot, EliteOn, EliteOff, Magic, Physical, Gold, Blank;
            public Sprite[] Elements, Roles, Crests, Tags, DevGiftTexts, DevGiftIcons;
            public Image Portrait, Element, Role, Crest, Exp, Talent, Stars, NormalCard, SuperCard, Tag;
            public Image DevGiftCrest, DevGiftArtText, DevLevelBarFill, DevGiftBarFill, DevStarBarFill;
            public Number Power, Level, ExtremePower, DevLevelDigits;
            public TMP_Text LevelText;
            public TMP_Text ClassicExp, Toast, Summary, PageExtra, Name, Gift, StarCount, NormalName, SuperName;
            public TMP_Text Id, Height, Weight, Place, Hobby, Description, Title, Lore;
            public TMP_Text DevLevelPowerText, DevGiftPowerText, DevStarPowerText, DevItemPageText;
            public TMP_Text[] Values;
            public Image[] TalentStars;
            public ScrollRect Story;
            public RectTransform Tip;
        }

        [SerializeField] View ui;
        [SerializeField] PetAssetCache cache;
        PetIdleAnimator idleAnimator;
        public event Action OnClosed, OnOpenWarehouseRequested, OnOpenTacticsRequested;
        public bool IsOpen => gameObject.activeSelf;
        static readonly string[] Sorts = { "默认", "战力", "等级", "图鉴编号" };
        static readonly Stat[] Stats = { Stat.PAtk, Stat.PDef, Stat.MAtk, Stat.MDef, Stat.SAtk, Stat.SDef, Stat.Hp, Stat.Speed };
        List<OwnedPetInstance> pets = new();
        OwnedPetInstance selected;
        Skill normal, super;
        int mode, tab, devTab, sort, bagTab;
        readonly int[] bagPages = new int[2];
        int CurrentPage { get => bagPages[bagTab]; set => bagPages[bagTab] = value; }
        bool bound;
        string pending;
        float toastUntil;
        const int Size = PlayerSaveProfile.BagPageSize;
        Button arenaBagTabBtn, bossBagTabBtn;
        Image arenaBagTabImg, bossBagTabImg;
        Sprite tabArenaOn, tabArenaOff, tabBossOn, tabBossOff, bossRibbonSprite;
        Image[] slotBossRibbons;

        public void ConfigureV1(PetAssetCache assets, View view)
        {
            cache = assets;
            ui = view;
        }

        void Awake() => EnsureBound();

        void EnsureBound()
        {
            if (bound || ui?.Close == null) return;
            bound = true;
            BindCultivation();
            ui.Close.onClick.AddListener(Close);
            ui.Prev.onClick.AddListener(() => Page(CurrentPage - 1));
            ui.Next.onClick.AddListener(() => Page(CurrentPage + 1));
            ui.Warehouse.onClick.AddListener(() => { Hide(); OnOpenWarehouseRequested?.Invoke(); });
            ui.Tactics.onClick.AddListener(() => { Hide(); OnOpenTacticsRequested?.Invoke(); });
            ui.Sort.onClick.AddListener(() =>
            {
                sort = (sort + 1) % Sorts.Length;
                Page(0);
                Toast("排序 · " + Sorts[sort]);
            });
            ui.Heal.onClick.AddListener(() =>
            {
                if (!GameFlowManager.EnsureInstance().TryHealAllBagPetsPaidAndSave(out int healedCount, out int goldCost))
                {
                    Toast($"金币不足（需 {goldCost} 金币），可前往精灵医院免费恢复！");
                    return;
                }
                Refresh();
                Toast(healedCount > 0 ? $"消耗 {goldCost} 金币，已为 {healedCount} 只精灵恢复满血！" : "没有需要回血的精灵。");
            });
            ui.Store.onClick.AddListener(() => ChangePet(false));
            ui.Release.onClick.AddListener(() => ChangePet(true));
            ui.Elite.onClick.AddListener(() =>
            {
                if (selected == null) return;
                var flow = GameFlowManager.EnsureInstance();
                bool elite = !selected.IsElite;
                if (!flow.ActiveSave.SetPetElite(selected.InstanceId, elite)) return;
                flow.SaveActive();
                Refresh();
                Toast(elite ? "已设为精英。" : "已取消精英标记。");
            });
            for (int i = 0; i < Size; i++)
            {
                int local = i;
                ui.Slots[i].Button.onClick.AddListener(() =>
                {
                    int index = CurrentPage * Size + local;
                    if (index >= pets.Count) return;
                    selected = pets[index];
                    Refresh();
                });
            }
            for (int i = 0; i < ui.Pages.Length; i++)
            {
                int local = i;
                ui.Pages[i].Bind(() => Page(local));
            }
            if (ui.TopModes != null)
            {
                for (int i = 0; i < ui.TopModes.Length; i++)
                {
                    int local = i;
                    if (ui.TopModes[i]?.Off != null && ui.TopModes[i]?.On != null)
                        ui.TopModes[i].Bind(() => { mode = local; Refresh(); });
                }
            }
            for (int i = 0; i < ui.Tabs.Length; i++)
            {
                int local = i;
                ui.Tabs[i].Bind(() => { mode = 0; tab = local; Refresh(); });
            }
            if (ui.DevTabs != null)
            {
                for (int i = 0; i < ui.DevTabs.Length; i++)
                {
                    int local = i;
                    if (ui.DevTabs[i]?.Off != null && ui.DevTabs[i]?.On != null)
                        ui.DevTabs[i].Bind(() => { mode = 1; devTab = local; Refresh(); });
                }
            }
            ui.Optional.ElementAtOrDefault(0)?.onClick.AddListener(() => ToggleCompanion(false));
            ui.Optional.ElementAtOrDefault(1)?.onClick.AddListener(() => ToggleCompanion(true));
            foreach (var button in ui.Optional.Skip(2))
                if (button != null)
                    button.onClick.AddListener(() =>
                    {
                        pending = null;
                        if (ui.Optional.Length > 6 && button == ui.Optional[6] && ui.DevPanels[3] != null)
                        {
                            mode = 1;
                            devTab = 3;
                            Refresh();
                            return;
                        }
                        Toast($"「{button.name}」暂未开放，敬请期待！");
                    });
            BindHover(ui.NormalCard, false);
            BindHover(ui.SuperCard, true);
            EnsureBossBagUi();
        }

        void EnsureBossBagUi()
        {
            if (cache != null)
            {
                tabArenaOn = cache.LoadExternalSprite("ui/tactics/tab_arena_on.png");
                tabArenaOff = cache.LoadExternalSprite("ui/tactics/tab_arena_off.png");
                tabBossOn = cache.LoadExternalSprite("ui/tactics/tab_boss_on.png");
                tabBossOff = cache.LoadExternalSprite("ui/tactics/tab_boss_off.png");
                bossRibbonSprite = cache.LoadExternalSprite("ui/tactics/badge_boss_ribbon.png");
            }

            var tabParent = (ui.Heal != null ? ui.Heal.transform.parent : transform) as RectTransform;
            if (tabParent != null && arenaBagTabBtn == null)
            {
                (arenaBagTabBtn, arenaBagTabImg) = CreateBagTabButton(tabParent, "Tab_BagArena", new Vector2(376f, -778f), new Vector2(188f, 56f), () => SwitchBagTab(0));
                (bossBagTabBtn, bossBagTabImg) = CreateBagTabButton(tabParent, "Tab_BagBoss", new Vector2(574f, -778f), new Vector2(188f, 57f), () => SwitchBagTab(1));
                if (ui.PageExtra != null) ui.PageExtra.gameObject.SetActive(false);
                if (ui.Summary != null)
                {
                    ui.Summary.rectTransform.anchoredPosition = new Vector2(972f, -766f);
                    ui.Summary.rectTransform.sizeDelta = new Vector2(296f, 55f);
                }
            }

            if (slotBossRibbons == null && ui.Slots != null)
            {
                slotBossRibbons = new Image[ui.Slots.Length];
                for (int i = 0; i < ui.Slots.Length; i++)
                {
                    var bg = ui.Slots[i]?.Background;
                    if (bg == null) continue;
                    var existing = bg.transform.Find("BossKillerRibbon");
                    Image img;
                    if (existing != null)
                    {
                        img = existing.GetComponent<Image>();
                    }
                    else
                    {
                        var go = new GameObject("BossKillerRibbon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                        go.transform.SetParent(bg.transform, false);
                        var rt = go.GetComponent<RectTransform>();
                        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
                        rt.anchoredPosition = new Vector2(2f, 2f);
                        rt.sizeDelta = new Vector2(68f, 58f);
                        img = go.GetComponent<Image>();
                        img.preserveAspect = true;
                        img.raycastTarget = false;
                    }
                    if (img != null)
                    {
                        img.sprite = bossRibbonSprite;
                        img.gameObject.SetActive(false);
                    }
                    slotBossRibbons[i] = img;
                }
            }

            UpdateBagTabVisuals();
        }

        static (Button btn, Image img) CreateBagTabButton(RectTransform parent, string name, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var existing = parent.Find(name);
            GameObject go = existing != null
                ? existing.gameObject
                : new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            if (existing == null) go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>() ?? go.AddComponent<Image>();
            img.raycastTarget = true;
            var btn = go.GetComponent<Button>() ?? go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(onClick);
            return (btn, img);
        }

        void SwitchBagTab(int next)
        {
            int target = next == 1 ? 1 : 0;
            if (bagTab == target) return;
            bagTab = target;
            Page(CurrentPage);
        }

        void UpdateBagTabVisuals()
        {
            bool bossMode = bagTab == 1;
            if (arenaBagTabImg != null)
            {
                var sp = bossMode ? tabArenaOff : tabArenaOn;
                if (sp != null) arenaBagTabImg.sprite = sp;
                arenaBagTabImg.rectTransform.sizeDelta = new Vector2(188f, bossMode ? 57f : 56f);
            }
            if (bossBagTabImg != null)
            {
                var sp = bossMode ? tabBossOn : tabBossOff;
                if (sp != null) bossBagTabImg.sprite = sp;
                bossBagTabImg.rectTransform.sizeDelta = new Vector2(188f, bossMode ? 56f : 57f);
            }
        }

        internal void OpenForPet(OwnedPetInstance pet)
        {
            Open(0, pet?.StorageZone == PetStorageZone.BossBag ? 1 : 0);
            if (!bound) return;
            selected = pet;
            followSelection = true;
            try { Refresh(); }
            finally { followSelection = false; }
        }

        public void Open() => Open(0, 0);

        public void Open(int initialMode) => Open(initialMode, 0);

        public void Open(int initialMode, int initialBagTab)
        {
            EnsureBound();
            if (!bound) { Debug.LogWarning("请先在 World Flow 菜单更新精灵背包 V1。"); return; }
            gameObject.SetActive(true);
            mode = Mathf.Clamp(initialMode, 0, 1);
            bagTab = initialBagTab == 1 ? 1 : 0;
            Array.Clear(bagPages, 0, bagPages.Length);
            tab = 0;
            devTab = itemPage = 0;
            Page(0);
        }

        public void Close() { Hide(); OnClosed?.Invoke(); }
        void Hide()
        {
            if (idleAnimator != null) idleAnimator.StopAndClear(ui.Portrait);
            CloseCultivationModal();
            if (bound) HideTip();
            pending = null;
            gameObject.SetActive(false);
        }

        WorldPlayerController worldPlayer;

        void ToggleCompanion(bool ride)
        {
            pending = null;
            if (selected == null) { Toast("请先选择精灵。"); return; }
            var catalog = worldPlayer ? worldPlayer.Catalog : null;
            if (catalog == null) { Toast("纸片人资源未就绪。"); return; }
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            string reason;
            bool ok = ride
                ? PaperdollService.TryToggleMountByPet(save, catalog, selected, out reason)
                : PaperdollService.TryToggleFollowPet(save, catalog, selected.InstanceId, out reason);
            if (!ok) { Toast(reason); return; }
            flow.SaveActive();
            Refresh();
            Toast(ride ? (save.Paperdoll.ActiveMountSkinId > 0 ? "已骑乘。" : "已下马。")
                : (save.Paperdoll.FollowPetInstanceId != "" ? "已设为跟随精灵。" : "已取消跟随。"));
        }

        void HighlightCompanion(int index, bool active)
        {
            var button = ui.Optional.ElementAtOrDefault(index);
            if (!button) return;
            // Never tint the official Flash button sprite green; keep original colors intact
            // and show a clean compact active pill badge instead.
            if (button.targetGraphic)
                button.targetGraphic.color = Color.white;
            var rt = button.transform as RectTransform;
            if (!rt) return;
            var existing = rt.Find("ActiveStateBadge");
            if (!active)
            {
                if (existing) existing.gameObject.SetActive(false);
                return;
            }
            GameObject badgeGo;
            if (existing)
            {
                badgeGo = existing.gameObject;
            }
            else
            {
                badgeGo = new GameObject("ActiveStateBadge", typeof(RectTransform), typeof(Image));
                var brt = (RectTransform)badgeGo.transform;
                brt.SetParent(rt, false);
                brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0f);
                brt.pivot = new Vector2(0.5f, 0.5f);
                brt.anchoredPosition = new Vector2(0f, -6f);
                brt.sizeDelta = new Vector2(80f, 26f);
                var bg = badgeGo.GetComponent<Image>();
                bg.color = new Color32(16, 36, 76, 235);
                bg.raycastTarget = false;
                var lblGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                var lrt = (RectTransform)lblGo.transform;
                lrt.SetParent(brt, false);
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = lrt.offsetMax = Vector2.zero;
                var tmp = lblGo.GetComponent<TextMeshProUGUI>();
                if (ui.Summary != null && ui.Summary.font != null) tmp.font = ui.Summary.font;
                tmp.text = index == 1 ? "骑乘中" : "跟随中";
                tmp.fontSize = 18f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.color = new Color32(255, 234, 112, 255);
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.raycastTarget = false;
            }
            badgeGo.SetActive(true);
        }

        void Toast(string message)
        {
            ui.Toast.text = message;
            toastUntil = Time.unscaledTime + 3.2f;
        }

        void Update()
        {
            if (bound && Time.unscaledTime >= toastUntil && !string.IsNullOrEmpty(ui.Toast.text))
            {
                ui.Toast.text = "";
                pending = null;
            }
        }

        void ChangePet(bool release)
        {
            if (selected == null) return;
            var flow = GameFlowManager.EnsureInstance();
            var save = flow.ActiveSave;
            string id = selected.InstanceId;
            string petName = PetAssetCache.GetPetName(selected);
            if (release && selected.IsElite) { Toast("请先取消精英标记，再放生。"); return; }
            if (release && (pending != id || Time.unscaledTime >= toastUntil))
            {
                pending = id;
                Toast($"再次点击放生，将【{petName}】移至放生仓库。");
                return;
            }
            if (!(release ? save.ReleasePet(id) : save.MovePetToWarehouse(id))) return;
            flow.SaveActive();
            selected = null;
            Refresh();
            Toast($"【{petName}】已移至{(release ? "放生仓库" : "精灵仓库")}。");
        }

        void Page(int index)
        {
            CurrentPage = Mathf.Clamp(index, 0, PlayerSaveProfile.BagPageCount - 1);
            selected = null;
            Refresh();
        }

        static int OfficialId(OwnedPetInstance p) => PetAssetCache.GetTemplate(p.UnitId)?.OfficialPetId ?? p.UnitId;

        public void Refresh()
        {
            if (ui?.Close == null) return;
            HideTip();
            pending = null;
            ui.Toast.text = "";
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            var save = flow.ActiveSave;
            UpdateBagTabVisuals();
            bool bossMode = bagTab == 1;
            pets = bossMode ? save.GetBossBagPets() : save.GetBagPets();
            pets = sort switch
            {
                1 => pets.OrderByDescending(p => SnapshotV1(p).CurrentPower).ToList(),
                2 => pets.OrderByDescending(p => p.Level).ToList(),
                3 => pets.OrderBy(OfficialId).ToList(),
                _ => pets
            };
            if (followSelection && selected != null)
            {
                int index = pets.FindIndex(p => p.InstanceId == selected.InstanceId);
                if (index >= 0) CurrentPage = index / Size;
            }
            int capacity = bossMode ? save.BossBagCapacity : save.BagCapacity;
            int page = CurrentPage;
            int first = page * Size;
            var visible = pets.Skip(first).Take(Size);
            selected = visible.FirstOrDefault(p => p.InstanceId == selected?.InstanceId) ?? visible.FirstOrDefault();
            if (!worldPlayer) worldPlayer = FindObjectOfType<WorldPlayerController>();
            var doll = save.Paperdoll;
            HighlightCompanion(0, selected != null && doll.FollowPetInstanceId == selected.InstanceId);
            HighlightCompanion(1, selected != null && worldPlayer && doll.ActiveMountSkinId > 0 &&
                worldPlayer.Catalog?.V1Mounts.Exists(m => m.SkinId == doll.ActiveMountSkinId && m.Matches(selected.UnitId)) == true);
            ui.Summary.text = bossMode ? $"BOSS克星 {pets.Count} / {capacity}" : $"背包 {pets.Count} / {capacity}";
            ui.Prev.interactable = page > 0;
            ui.Next.interactable = page < PlayerSaveProfile.BagPageCount - 1;
            for (int i = 0; i < ui.Pages.Length; i++)
                ui.Pages[i].Show(i == page);
            for (int i = 0; i < Size; i++)
            {
                var slot = ui.Slots[i];
                var pet = first + i < pets.Count ? pets[first+i] : null;
                bool isSel = pet != null && pet == selected;
                slot.Background.sprite = isSel ? ui.SelectedSlot : ui.NormalSlot;
                slot.Content.SetActive(pet != null);
                var ribbon = slotBossRibbons != null && i < slotBossRibbons.Length ? slotBossRibbons[i] : null;
                if (ribbon != null)
                {
                    bool showRibbon = pet != null && bossRibbonSprite != null
                        && ClassicBossKillerIds.IsBossKiller(pet.UnitId, flow.FullUnitCatalog);
                    if (showRibbon) ribbon.sprite = bossRibbonSprite;
                    ribbon.gameObject.SetActive(showRibbon);
                    if (showRibbon) ribbon.transform.SetAsLastSibling();
                }
                if (pet == null) continue;
                SetIcon(slot.Avatar, cache.GetAvatar(pet.UnitId));
                slot.Name.text = PetAssetCache.GetPetName(pet);
                slot.Name.color = isSel ? new Color32(255, 252, 214, 255) : Color.white;
                slot.Level.text = $"lv:{pet.Level}";
                int maxHp = SnapshotV1(pet).Final[6];
                // Until combat switches to v1 the stored HP may use a legacy maximum.
                int displayHp = pet.CurrentHp <= 0 ? 0 :
                    (int)Math.Clamp((long)pet.CurrentHp * maxHp / Math.Max(1, pet.MaxHp), 1L, maxHp);
                slot.Health.text = $"{displayHp}/{maxHp}";
                slot.Health.color = isSel ? new Color32(42, 24, 92, 255) : new Color32(230, 242, 255, 255);
                slot.Hp.fillAmount = Mathf.Clamp01((float)displayHp / Math.Max(1, maxHp));
                slot.Deployed.SetActive(save.IsPetDeployed(pet.InstanceId));
            }
            bool hasPet = selected != null;
            if (!hasPet && ui.Empty.TryGetComponent<TMP_Text>(out var emptyText))
                emptyText.text = pets.Count == 0 ? "背包里还没有精灵" : "本页还没有精灵";
            ui.Empty.SetActive(!hasPet);
            ui.Showcase.SetActive(hasPet);
            if (ui.ModernView != null) ui.ModernView.SetActive(hasPet);
            bool infoMode = mode == 0;
            if (ui.TopModes != null)
            {
                for (int i = 0; i < ui.TopModes.Length; i++)
                {
                    if (ui.TopModes[i]?.Off != null && ui.TopModes[i]?.On != null)
                        ui.TopModes[i].Show(mode == i);
                }
            }
            if (ui.OptionalInfoTab != null) ui.OptionalInfoTab.SetActive(hasPet && infoMode);
            if (ui.ModernInfo != null) ui.ModernInfo.SetActive(hasPet && infoMode && tab == 0);
            for (int i = 0; i < ui.Tabs.Length; i++)
            {
                bool showTab = hasPet && infoMode;
                ui.Tabs[i].Off.gameObject.SetActive(showTab && tab != i);
                ui.Tabs[i].On.gameObject.SetActive(showTab && tab == i);
                ui.Panels[i].SetActive(showTab && tab == i);
            }
            if (ui.DevTabs != null && ui.DevPanels != null)
            {
                // If user deleted an optional DevPanel (e.g. 潜能 under 03_Modern_Optional), fall back to 等级(0).
                if (!infoMode && ((uint)devTab >= ui.DevPanels.Length || ui.DevPanels[devTab] == null))
                    devTab = 0;
                for (int i = 0; i < ui.DevTabs.Length; i++)
                {
                    bool showDev = hasPet && !infoMode;
                    if (ui.DevTabs[i]?.Off != null) ui.DevTabs[i].Off.gameObject.SetActive(showDev && devTab != i);
                    if (ui.DevTabs[i]?.On != null) ui.DevTabs[i].On.gameObject.SetActive(showDev && devTab == i);
                    if (i < ui.DevPanels.Length && ui.DevPanels[i] != null)
                        ui.DevPanels[i].SetActive(showDev && devTab == i);
                }
            }
            if (hasPet) Render(selected);
            else if (idleAnimator != null) idleAnimator.StopAndClear(ui.Portrait);
        }

        static void SetIcon(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite != null;
        }

        static Sprite Icon(Sprite[] icons, int index) =>
            icons != null && (uint)index < icons.Length && icons[index] != null ? icons[index] : null;

        PetSnapshotV1 SnapshotV1(OwnedPetInstance pet) =>
            PetStatCalculatorV1.ComputeFromSave(Catalog, Save, pet.InstanceId);

        void Render(OwnedPetInstance pet)
        {
            var tpl = PetAssetCache.GetTemplate(pet.UnitId);
            ui.Name.text = PetAssetCache.GetPetName(pet);
            if (ui.Portrait != null)
            {
                if (idleAnimator == null) idleAnimator = ui.Portrait.gameObject.AddComponent<PetIdleAnimator>();
                idleAnimator.Play(ui.Portrait, cache, pet.UnitId, new Vector2(590f, -708f), 2f, 640f, 500f);
            }
            SetIcon(ui.Element, tpl == null ? null : Icon(ui.Elements, (int)tpl.Element) ?? cache.GetElementIcon(tpl.Element));
            SetIcon(ui.Role, tpl == null ? null : Icon(ui.Roles, (int)tpl.Role) ?? cache.GetRoleIcon(tpl.Role));
            ui.Elite.image.sprite = pet.IsElite ? ui.EliteOn : ui.EliteOff;
            var cfg = GameFlowManager.Instance.ProgressionConfig;
            var snapshot = SnapshotV1(pet);
            // Five existing Flash crests share the first sprite between the two lowest tiers.
            int grade = Math.Max(0, snapshot.Tier - 1);
            ui.Power.Render(snapshot.CurrentPower);
            if (ui.ModernInfo != null && ui.ExtremePower?.Cells?.Length > 0)
                ui.ExtremePower.Render(snapshot.ExtremePower);
            if (mode == 1)
            {
                // Official giant 2x orange-gold level digits centered in the white pill
                if (ui.DevLevelDigits != null && ui.DevLevelDigits.Cells != null && ui.DevLevelDigits.Cells.Length > 0)
                    ui.DevLevelDigits.Render(pet.Level, center: true);

                if (ui.DevLevelBarFill != null) ui.DevLevelBarFill.fillAmount = (float)snapshot.LevelPower / Math.Max(1, snapshot.MaxLevelPower);
                if (ui.DevLevelPowerText != null) ui.DevLevelPowerText.text = $"{snapshot.LevelPower}/{snapshot.MaxLevelPower}";
                if (ui.DevGiftBarFill != null) ui.DevGiftBarFill.fillAmount = (float)snapshot.TalentPower / snapshot.MaxTalentPower;
                if (ui.DevGiftPowerText != null) ui.DevGiftPowerText.text = $"{snapshot.TalentPower}/{snapshot.MaxTalentPower}";

                // Official 4.0x vector Gift Crest + official Gift Tier Art Text at exact native sizes
                if (ui.DevGiftArtText != null && ui.DevGiftTexts != null && (uint)grade < ui.DevGiftTexts.Length)
                {
                    var tsp = ui.DevGiftTexts[grade];
                    ui.DevGiftArtText.sprite = tsp;
                    if (tsp != null)
                    {
                        var rt = ui.DevGiftArtText.rectTransform;
                        rt.sizeDelta = new Vector2(tsp.rect.width, tsp.rect.height);
                        rt.anchoredPosition = new Vector2(1434f - tsp.rect.width * 0.5f, -296f);
                    }
                }
                if (ui.DevGiftCrest != null && ui.DevGiftIcons != null && (uint)grade < ui.DevGiftIcons.Length)
                {
                    var isp = ui.DevGiftIcons[grade];
                    ui.DevGiftCrest.sprite = isp;
                    if (isp != null)
                    {
                        var rt = ui.DevGiftCrest.rectTransform;
                        rt.sizeDelta = new Vector2(isp.rect.width, isp.rect.height);
                        rt.anchoredPosition = new Vector2(1438f - isp.rect.width * 0.5f, -(420f - isp.rect.height * 0.5f));
                    }
                }

                if (ui.DevStarBarFill != null) ui.DevStarBarFill.fillAmount = (float)snapshot.StarPower / 1050;
                if (ui.DevStarPowerText != null) ui.DevStarPowerText.text = $"{snapshot.StarPower}/1050";
                RenderAbility(tpl != null, snapshot);
                RenderCultivation();
                return;
            }
            if (tab == 0)
            {
                if (ui.LevelText != null)
                {
                    ui.LevelText.text = $"{pet.Level}级";
                    if (ui.Level?.Cells != null)
                        foreach (var cell in ui.Level.Cells)
                            if (cell != null) cell.enabled = false;
                }
                else if (ui.Level?.Cells != null) ui.Level.Render(pet.Level);
                var progress = PetProgressDisplay.Calculate(cfg, pet);
                ui.Exp.fillAmount = progress.Level;
                ui.ClassicExp.gameObject.SetActive(ui.ModernInfo == null || !ui.ModernInfo.activeSelf);
                ui.ClassicExp.text = progress.Text;
                if (ui.ModernInfo != null)
                {
                    var value = ui.ModernInfo.transform.Find("potentialValue")?.GetComponent<TMP_Text>();
                    if (value != null) value.text = pet.PotentialSuspended ? "待重选" :
                        $"{Catalog.PotentialName(pet.BoundPotentialId)} Lv.{pet.PotentialLevel}";
                }
                ui.Gift.text = PetStatCalculator.TierName(snapshot.Tier);
                ui.Crest.sprite = ui.Crests[grade];
                ui.Talent.fillAmount = (float)snapshot.TalentPower / snapshot.MaxTalentPower;
                int count = snapshot.StarCount;
                ui.StarCount.text = $"{count}/3";
                ui.Stars.fillAmount = count / 3f;
                normal = ClassicSkillBook.Describe(tpl,false);
                super = ClassicSkillBook.Describe(tpl,true);
                ui.NormalName.text = normal?.Name ?? "";
                ui.SuperName.text = super?.Name ?? "";
                ui.NormalCard.sprite = Magic ? ui.Magic : ui.Physical;
            }
            else if (tab == 1)
            {
                RenderAbility(tpl != null, snapshot);
            }
            else
            {
                var bio = PetAssetCache.GetPetBio(pet.UnitId, tpl?.OfficialPetId ?? 0);
                ui.Id.text = (bio?.OfficialPetId ?? OfficialId(pet)).ToString();
                ui.Height.text = bio?.Height ?? "";
                ui.Weight.text = bio?.Weight ?? "";
                ui.Place.text = bio?.BirthPlace ?? "";
                ui.Hobby.text = bio?.Favour ?? "";
                ui.Description.text = bio?.Desc ?? "";
                ui.Story.StopMovement();
                var size = ui.Story.viewport.sizeDelta;
                float height = ui.Description.GetPreferredValues(ui.Description.text, size.x, Mathf.Infinity).y;
                ui.Story.content.sizeDelta = new Vector2(size.x, Mathf.Max(size.y, height + 8));
                ui.Story.content.anchoredPosition = Vector2.zero;
            }
        }

        void RenderAbility(bool hasTemplate, PetSnapshotV1 snapshot)
        {
            for (int i = 0; i < Stats.Length; i++)
            {
                bool effective = i != snapshot.ExcludedTalent;
                ui.Values[i].text = !hasTemplate ? "—" : snapshot.Final[i].ToString();
                var bonus = ui.Values[i].transform.parent.Find("bonus" + i)?.GetComponent<TMP_Text>();
                if (bonus != null) bonus.text = "+" + snapshot.StarBonus[i];
                for (int j = 0; j < 5; j++)
                {
                    ui.TalentStars[i*5+j].color = effective ? Color.white : new Color(.5f,.5f,.5f,.65f);
                    ui.TalentStars[i*5+j].sprite = j < snapshot.TalentStars[i] ? ui.Gold : ui.Blank;
                }
            }
        }

        internal static bool UsesMagicCard(Skill skill) =>
            skill?.Effects?.Count > 0 && skill.Effects[0]?.Channel == Channel.Magic;

        bool Magic => UsesMagicCard(normal);

        void BindHover(Image card, bool special)
        {
            var trigger = card.GetComponent<SkillHoverTrigger>() ?? card.gameObject.AddComponent<SkillHoverTrigger>();
            trigger.Exit = HideTip;
            trigger.Enter = () =>
            {
                Skill skill = special ? super : normal;
                if (skill == null || selected == null || mode != 0 || tab != 0) return;
                var effect = skill.Effects?.Count > 0 ? skill.Effects[0] : null;
                string body = !string.IsNullOrWhiteSpace(skill.LoreDescription) ? skill.LoreDescription :
                    effect?.Type == Primitive.Damage ? $"造成 {effect.Value / 100f:0.##}% 伤害" : "暂无技能说明";
                SetIcon(ui.Tag, Icon(ui.Tags, special ? 2 : Magic ? 1 : 0));
                ShowTooltip(card.rectTransform, skill.Name ?? "", body, true);
            };
        }

        internal void ShowDetailTooltip(RectTransform anchor, string title, string body) =>
            ShowTooltip(anchor, title, body, false);

        void ShowTooltip(RectTransform anchor, string title, string body, bool skill)
        {
            float width = ui.Tip.sizeDelta.x;
            ui.Tag.gameObject.SetActive(skill);
            ui.Title.rectTransform.anchoredPosition = new Vector2(skill ? 24 : 22, -10);
            ui.Title.rectTransform.sizeDelta = new Vector2(skill ? 395 : width - 44, 48);
            ui.Title.color = Color.white;
            ui.Title.text = title;
            ui.Lore.color = new Color32(255, 204, 0, 255);
            ui.Lore.enableAutoSizing = false;
            ui.Lore.fontSize = skill ? 25 : 24;
            ui.Lore.enableWordWrapping = true;
            ui.Lore.text = body;
            float height = Mathf.Clamp(ui.Lore.GetPreferredValues(body, width - 48, Mathf.Infinity).y + 84, 166, 1088);
            ui.Lore.rectTransform.sizeDelta = new Vector2(width - 48, height - 76);
            ui.Tip.sizeDelta = new Vector2(width, height);

            var root = (RectTransform)ui.Tip.parent;
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(root, anchor);
            float left = bounds.min.x - root.rect.xMin, right = bounds.max.x - root.rect.xMin;
            float top = root.rect.yMax - bounds.max.y, bottom = root.rect.yMax - bounds.min.y;
            float x = left, y = top - height - 14;
            if (!skill && left >= width + 30)
            {
                x = left - width - 14;
                y = top;
            }
            else if (y < 16)
            {
                if (bottom + 14 + height <= 1104) y = bottom + 14;
                else
                {
                    x = left >= width + 30 ? left - width - 14 : right + 14;
                    y = top;
                }
            }
            ui.Tip.anchoredPosition = new Vector2(Mathf.Clamp(x, 16, 1904 - width),
                -Mathf.Clamp(y, 16, 1104 - height));
            ui.Tip.SetAsLastSibling();
            ui.Tip.gameObject.SetActive(true);
        }

        void HideTip()
        {
            starTooltip?.Hide();
            ui.Tip.gameObject.SetActive(false);
        }
    }
}
