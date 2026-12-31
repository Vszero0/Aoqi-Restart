using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Motion = Aoqi.Runtime.World.WorldPaperdollView.Motion;
using static Aoqi.Runtime.Collection.CollectionAssetStore;
using static Aoqi.Runtime.UI.PaperdollUi;

namespace Aoqi.Runtime.UI
{
    public sealed class UserCardPanelController : MonoBehaviour
    {
        readonly WorldPaperdollView.Pose pose = new();
        readonly Image[] layers = new Image[63];
        readonly string[] tabs = { "档案", "装扮", "坐骑", "伙伴", "背包" };
        readonly string[] filters = { "套装", "全部", "头部", "服装", "鞋靴", "手持", "翅膀(飞)", "豪车" };
        RectTransform root, core, controls, drawer, actor;
        Image qiqi, pet;
        PaperdollSkinMeta qSkin, pSkin;
        PaperdollUi ui;
        WorldActionPopupController popup;
        WorldPlayerController player;
        WorldMapController maps;
        GameFlowManager flow;
        PetAssetCache cache;
        PlayerSaveProfile Save => flow.ActiveSave;
        PaperdollSaveData Data => Save.Paperdoll;
        PaperdollCatalog Catalog => ui.Store.Catalog;
        int tab, filter, page, direction;
        bool showFriends = true;
        Motion motion;
        float elapsed, previewScale;
        public bool IsOpen => root && root.gameObject.activeSelf;
        public event Action OnClosed;

        internal void Bind(WorldActionPopupController actions, WorldPlayerController controller,
            WorldMapController map, PetAssetCache assets)
        {
            popup = actions;
            ui = actions.Ui;
            player = controller;
            maps = map;
            cache = assets;
            flow = GameFlowManager.EnsureInstance();
            EnsureBound();
        }

        void Awake() => EnsureBound();

        void EnsureBound()
        {
            if (ui == null || root) return;
            root = Node(transform, "UserCardPanel", 0, 0, 1920, 1120);
            root.gameObject.SetActive(false);
            var frame = Node(root, "01_Frame_Static", 0, 0, 1920, 1120);
            core = Node(root, "02_Core_Classic", 0, 0, 1920, 1120);
            Node(root, "03_Modern_Optional", 0, 0, 1920, 1120);
            Sprite Skin(string key) => ui.Store.Slice("ui/usercard/" + key + ".png");
            // The full export includes account controls, server text and a placeholder username.
            var backdrop = ui.Store.Slice("ui/usercard/stage_bg.png", new Rect(284, 278, 1632, 952));
            var bg = ui.Art(frame, backdrop, 0, 0, 1920, 1120);
            bg.preserveAspect = false;
            bg.raycastTarget = true;
            var bar = ui.Store.Slice("ui/usercard/stage_top_bar.png", new Rect(920, 100, 790, 109));
            ui.Art(frame, bar, 0, 0, 1920, 109).preserveAspect = false;
            ui.Text(frame, "经典形象", 65, 22, 750, 76, 38, true);
            Click(ui.Art(core, Skin("btn_close"), 1814, 18, 81, 71), Close);
            ui.Box(frame, "Drawer", 875, 113, 900, 965, Pale);
            actor = Node(core, "Preview", 450, 615, 0, 0);
            pet = Layer("FollowPet");
            for (int i = 62; i >= 0; i--) layers[i] = Layer($"Part_{i:D2}");
            qiqi = Layer("Qiqi");
        }

        Image Layer(string id)
        {
            var img = Node(actor, id, 0, 0, 0, 0).gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.enabled = false;
            return img;
        }

        public void Open()
        {
            EnsureBound();
            root.SetAsLastSibling();
            root.gameObject.SetActive(true);
            tab = page = direction = 0;
            SyncMotion();
            DrawPage();
        }

        public void Close()
        {
            if (!IsOpen) return;
            root.gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        void Commit()
        {
            flow.SaveActive();
            player.RefreshAppearanceFromSave();
            SyncMotion();
            DrawPage();
        }

        void SyncMotion() => Preview(Data.IsFlying ? Motion.Fly : Data.ActiveMountSkinId > 0 ? Motion.Ride : Motion.Stand);

        void Preview(Motion next)
        {
            motion = next;
            elapsed = 0;
            int mount = Data.ActiveMountSkinId;
            if (mount == 0) mount = Data.UnlockedMountSkinIds.FirstOrDefault();
            if (mount == 0) mount = Catalog.V1Mounts[0].SkinId;
            pose.Compose(ui.Store, new PaperdollSaveData
            {
                EquippedClothIds = Data.EquippedClothIds,
                ActiveMountSkinId = motion == Motion.Ride ? mount : 0
            });
            // Fit both directions and all frames once, so wide wings and mounts never resize mid-loop.
            previewScale = 3.6f;
            foreach (int id in Data.EquippedClothIds) FitSkin(id);
            if (motion == Motion.Ride) FitSkin(mount);
            qSkin = showFriends && Data.QiqiFollowing ? ui.Store.Skin(Data.ActiveQiqiId) : null;
            var owned = Save.FindPet(Data.FollowPetInstanceId);
            var def = owned == null ? null : Catalog.FollowPets.Find(f => f.UnitId == owned.UnitId)
                ?? Catalog.FollowPets.Find(f => f.OfficialPetId == owned.UnitId);
            pSkin = showFriends && def != null ? ui.Store.Skin(def.SkinId) : null;
            DrawControls();
            Animate();
        }

        void FitSkin(int id)
        {
            var skin = ui.Store.Skin(id);
            if (skin == null) return;
            float invScale = 1f / Mathf.Max(1, skin.Scale);
            foreach (var part in skin.Parts)
            for (int side = 0; side < 2; side++)
            {
                int row = (int)motion * 2 + side;
                if (row >= part.Rows.Length) row = part.Rows.Length == 1 ? 0 : side;
                foreach (var cell in part.Rows[row])
                {
                    if (cell == null) continue;
                    float w1x = cell[2] * invScale;
                    float h1x = cell[3] * invScale;
                    float halfWidth = Mathf.Max(-cell[4], cell[4] + w1x);
                    float height = -cell[5] + (motion == Motion.Fly ? 27 : 0);
                    previewScale = Mathf.Min(previewScale, 415 / Mathf.Max(1, halfWidth));
                    previewScale = Mathf.Min(previewScale, 500 / Mathf.Max(1, height));
                    previewScale = Mathf.Min(previewScale, 150 / Mathf.Max(1, cell[5] + h1x));
                }
            }
        }

        void Update()
        {
            if (!IsOpen) return;
            elapsed += Time.unscaledDeltaTime;
            Animate();
        }

        static void Place(Image img, Sprite sprite, Vector3 offset)
        {
            img.enabled = sprite;
            if (!sprite) return;
            if (img.sprite != sprite)
            {
                img.sprite = sprite;
                img.rectTransform.sizeDelta = sprite.rect.size * (100f / Mathf.Max(1f, sprite.pixelsPerUnit));
            }
            img.rectTransform.anchoredPosition = offset * 100;
        }

        void Animate()
        {
            bool back = direction >= 2;
            actor.localScale = new Vector3(direction % 2 == 1 ? -previewScale : previewScale, previewScale, 1);
            int frame = (int)(elapsed * (motion switch { Motion.Stand => 6, Motion.Walk or Motion.Shoot => 10, _ => 8 }));
            float lift = motion == Motion.Fly ? .22f + .045f * Mathf.Sin(Time.time * 4) : 0;
            for (int i = 62; i >= 0; i--)
            {
                var sprite = pose.Sample(i, motion, back, frame, out var offset);
                if (!pose.IsShadow(i)) offset.y += lift;
                Place(layers[i], sprite, offset);
            }
            void Friend(Image img, PaperdollSkinMeta skin, float x, float y, int col)
            {
                if (skin == null) { img.enabled = false; return; }
                var sprite = ui.Store.Cell(skin, skin.Parts[0], back ? 1 : 0, col, out var offset);
                Place(img, sprite, offset + new Vector3(x, y));
            }
            int step = (int)(elapsed * 8);
            Friend(qiqi, qSkin, .78f, .07f * Mathf.Sin(Time.time * 3), step % 4);
            Friend(pet, pSkin, -.78f, -.08f, motion == Motion.Walk ? step % 4 : 4 + step % 2);
        }

        RectTransform Replace(RectTransform old, string name, int x, int y, int w, int h)
        {
            if (old) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            return Node(core, name, x, y, w, h);
        }

        void DrawControls()
        {
            controls = Replace(controls, "Controls", 65, 775, 750, 288);
            ui.Box(controls, "Plate", 0, 0, 750, 288, Pale);
            string[] arrows = { "↙", "↘", "↖", "↗" };
            for (int i = 0; i < 4; i++)
            {
                int d = i;
                ui.ButtonAt(controls, arrows[i], 140 + i * 120, 16, 108, 64,
                    () => { direction = d; DrawControls(); }, direction == d);
            }
            string[] names = { "站立", "行走", "施法", "骑乘", "飞行" };
            for (int i = 0; i < names.Length; i++)
            {
                var m = (Motion)i;
                ui.ButtonAt(controls, names[i], 20 + i * 144, 98, 134, 66, () => Preview(m), motion == m);
            }
            ui.ButtonAt(controls, Data.IsFlying ? "降落" : "起飞", 20, 192, 154, 68,
                () => { if (popup.ToggleFlying()) { SyncMotion(); DrawPage(); } });
            ui.ButtonAt(controls, "下坐骑", 186, 192, 154, 68, () => Mount(0));
            ui.ButtonAt(controls, (showFriends ? "☑" : "☐") + " 预览奇奇 / 跟随宠", 352, 192, 375, 68,
                () => { showFriends = !showFriends; Preview(motion); }, showFriends);
        }

        void Mount(int id)
        {
            if (player.TryToggleMount(id, out var msg))
            {
                player.RefreshAppearanceFromSave();
                SyncMotion();
                DrawPage();
            }
            else popup.Notify(msg);
        }

        void DrawPage()
        {
            drawer = Replace(drawer, "DrawerContent", 895, 134, 860, 920);
            for (int i = 0; i < tabs.Length; i++)
            {
                int index = i;
                ui.ButtonAt(drawer, tabs[i], 896, 46 + i * 151, 106, 132,
                    () => { tab = index; page = 0; DrawPage(); }, tab == i);
            }
            switch (tab)
            {
                case 0: Info(); break;
                case 1: Clothes(); break;
                case 2: Mounts(); break;
                case 3: Companions(); break;
                case 4: Bag(); break;
            }
        }

        void Info()
        {
            ui.Text(drawer, "人物档案", 0, 12, 860, 72, 40);
            ui.Text(drawer, "昵称", 22, 116, 125, 72);
            var box = ui.Box(drawer, "Name", 150, 116, 464, 72, Color.white, true);
            box.gameObject.SetActive(false);
            var text = ui.Text(box.transform, "", 12, 0, 440, 72, 30);
            var input = box.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = box.rectTransform;
            input.textComponent = text;
            input.characterLimit = 12;
            input.richText = false;
            input.text = Save.PlayerName;
            box.gameObject.SetActive(true);
            ui.ButtonAt(drawer, "确认改名", 632, 116, 190, 72, () =>
            {
                string name = input.text.Trim();
                if (name.Length == 0 || name.Contains('<')) { popup.Notify("请输入有效昵称。"); return; }
                Save.PlayerName = name;
                player.ApplyCharacter(name, Save.Gender);
                Commit();
            });
            void Row(int y, string left, string right)
            {
                ui.Box(drawer, "Row", 28, y, 804, 84, Color.white);
                ui.Text(drawer, left, 38, y, 370, 84, 29);
                ui.Text(drawer, right, 416, y, 404, 84, 29);
            }
            Row(229, Save.Gender == 1 ? "性别   女" : "性别   男", "地图   " + (maps.CurrentMap?.Name ?? Save.CurrentMapId));
            Row(329, $"已解锁装扮   {Data.UnlockedClothIds.Count}", $"已解锁坐骑   {Data.UnlockedMountSkinIds.Count}");
            Row(429, $"图鉴收集   {Save.CollectedUnitIds.Count}", $"钻石   {Save.GetCurrency(CurrencyIds.Diamond)}");
            ui.Text(drawer, $"金币   {Save.Gold:N0}", 0, 525, 860, 78, 32);
            ui.Text(drawer, "出战精灵", 0, 620, 860, 70, 34);
            for (int i = 0; i < 5; i++)
            {
                var unit = Save.FindPet(Save.Tactics.SlotPetInstanceIds[i]);
                int x = 5 + i * 170;
                ui.Box(drawer, "Team", x, 706, 160, 196, Color.white);
                if (unit != null) ui.Art(drawer, cache.GetAvatar(unit.UnitId), x + 20, 718, 120, 120);
                ui.Text(drawer, unit == null ? "空位" : $"{PetAssetCache.GetPetName(unit)} Lv.{unit.Level}", x + 4, 846, 152, 42);
            }
        }

        void Grid<T>(List<T> list, Action<T, int> draw, int count = 16)
        {
            int pages = Mathf.Max(1, (list.Count + count - 1) / count);
            page = Mathf.Min(page, pages - 1);
            for (int i = 0; i < count && page * count + i < list.Count; i++) draw(list[page * count + i], i);
            if (list.Count == 0) ui.Text(drawer, tab == 4 ? "背包空空的，去冒险收集道具吧！" : "暂无可展示的内容", 0, 684, 860, 70);
            if (pages <= 1) return;
            if (page > 0) ui.ButtonAt(drawer, "上一页", 194, 864, 146, 56, () => { page--; DrawPage(); });
            ui.Text(drawer, $"{page + 1} / {pages}", 344, 864, 172, 56);
            if (page + 1 < pages) ui.ButtonAt(drawer, "下一页", 520, 864, 146, 56, () => { page++; DrawPage(); });
        }

        Sprite Thumb(int id, int row = 0)
        {
            var skin = ui.Store.Skin(id);
            if (skin == null) return null;
            Sprite largest = null;
            foreach (var part in skin.Parts)
            {
                var sprite = ui.Store.Cell(skin, part, row, 0, out _);
                if (sprite && (!largest || sprite.rect.size.sqrMagnitude > largest.rect.size.sqrMagnitude)) largest = sprite;
            }
            return largest;
        }

        void Tile(int index, string name, string status, Sprite icon, bool active, Action action, bool small = false)
        {
            int cols = small ? 5 : 4, step = 860 / cols, w = step - 10;
            int y = (small ? 86 : tab == 3 ? 530 : 112) + index / cols * 186;
            var cell = ui.Box(drawer, name, index % cols * step + 5, y, w, 176,
                active ? Gold : action == null ? new Color32(198, 211, 222, 255) : Color.white);
            var image = ui.Art(cell.transform, icon, 8, 5, w - 16, 91);
            if (action == null) image.color = Color.gray;
            else Click(cell, action);
            ui.Text(cell.transform, name, 6, 98, w - 12, 36, 24);
            ui.Text(cell.transform, status, 5, 134, w - 10, 36, 22);
        }

        void Clothes()
        {
            for (int i = 0; i < filters.Length; i++)
            {
                int n = i;
                ui.ButtonAt(drawer, filters[i], 4 + i * 107, 16, 102, 70,
                    () => { filter = n; page = 0; DrawPage(); }, filter == i);
            }
            if (filter == 0)
            {
                Grid(Catalog.Suits, (s, i) =>
                {
                    bool unlocked = s.ItemIds.All(Data.UnlockedClothIds.Contains);
                    bool worn = s.ItemIds.All(Data.EquippedClothIds.Contains);
                    Tile(i, s.Name, worn ? "已穿戴" : unlocked ? "穿戴套装" : "暂未获取",
                        Thumb(s.ItemIds[0]), worn, unlocked ? () =>
                        { if (PaperdollService.EquipSuit(Save, Catalog, s.SuitId)) Commit(); } : null);
                });
                return;
            }
            bool Matches(PaperdollItemDef item) => filter switch
            {
                2 => item.AvatarTypeName.StartsWith("头"),
                3 => item.AvatarTypeName is "服装" or "披风",
                4 => item.AvatarTypeName == "鞋靴",
                5 => item.AvatarTypeName.Contains("手持"),
                6 => item.CanFly,
                7 => item.Cat == "car",
                _ => true
            };
            Grid(Catalog.Items.Where(i => !i.IsBase && Matches(i)).OrderByDescending(i => Data.UnlockedClothIds.Contains(i.Id)).ToList(), (item, i) =>
            {
                bool unlocked = Data.UnlockedClothIds.Contains(item.Id);
                bool worn = Data.EquippedClothIds.Contains(item.Id);
                Tile(i, item.Name, item.AvatarTypeName + (worn ? " · 已穿戴" : unlocked ? " · 穿戴" : " · 暂未获取"),
                    Thumb(item.Id), worn, unlocked ? () =>
                    { if (PaperdollService.ToggleEquipCloth(Save, Catalog, item.Id)) Commit(); } : null);
            });
        }

        void Mounts()
        {
            ui.Text(drawer, $"经典坐骑   {Data.UnlockedMountSkinIds.Count} / {Catalog.V1Mounts.Count}", 0, 12, 860, 76, 36);
            Grid(Catalog.V1Mounts, (m, i) =>
            {
                bool riding = Data.ActiveMountSkinId == m.SkinId;
                bool unlocked = Data.UnlockedMountSkinIds.Contains(m.SkinId);
                Tile(i, m.Name, riding ? "骑乘中 · 下马" : unlocked ? "骑乘" : m.AutoUnlockByPet ? "收服对应精灵解锁" : "暂未获取",
                    Thumb(m.SkinId, 6), riding, unlocked ? () => Mount(m.SkinId) : null);
            });
        }

        void Companions()
        {
            ui.Text(drawer, "身边跟随的奇奇", 15, 8, 460, 66, 32);
            ui.ButtonAt(drawer, Data.QiqiFollowing ? "跟随中" : "已隐藏", 572, 8, 260, 64, () =>
            {
                Data.QiqiInitialized = true;
                Data.QiqiFollowing = !Data.QiqiFollowing;
                Commit();
            }, Data.QiqiFollowing);
            int n = 0;
            foreach (var q in Catalog.QiqiForms)
            {
                bool selected = Data.ActiveQiqiId == q.Id, unlocked = Data.UnlockedQiqiIds.Contains(q.Id);
                Tile(n++, q.Name, selected ? "已选择" : unlocked ? "切换" : "暂未获取", Thumb(q.Id), selected,
                    unlocked ? () => { Data.ActiveQiqiId = q.Id; Data.QiqiInitialized = Data.QiqiFollowing = true; Commit(); } : null, true);
            }
            ui.Text(drawer, "大世界跟随精灵", 0, 458, 860, 64, 32);
            Grid(Save.OwnedPets.Where(p => p.StorageZone != PetStorageZone.Released).ToList(), (p, i) =>
            {
                bool following = Data.FollowPetInstanceId == p.InstanceId;
                Tile(i, $"{PetAssetCache.GetPetName(p)} Lv.{p.Level}", following ? "跟随中 · 取消" : "跟随",
                    cache.GetAvatar(p.UnitId), following, () =>
                    { if (PaperdollService.TryToggleFollowPet(Save, Catalog, p.InstanceId, out _)) Commit(); });
            }, 4);
        }

        void Bag()
        {
            ui.Text(drawer, "我的背包", 0, 16, 860, 70, 36);
            var items = new List<string>();
            foreach (var pair in Save.ItemInventory.OrderBy(p => p.Key))
            {
                string name = flow.Cultivation.Items.TryGetValue(pair.Key, out var item) ? item.Name :
                    pair.Key == 1098 ? "潜能果" : ItemShopService.Catalog.TryGetValue(pair.Key.ToString(), out var def)
                        ? def.Name : $"道具 #{pair.Key}";
                if (pair.Value > 0) items.Add($"{name}  × {pair.Value}");
            }
            void Named(string key, string name)
            {
                int amount = Save.GetItemCount(key);
                if (amount > 0) items.Add($"{name}  × {amount}");
            }
            Named("exp", "经验果");
            Named(CultivationEconomyV1.StableFruit, "稳定潜能果");
            Named(CultivationEconomyV1.Pill, "潜能转换药剂");
            for (int i = 1; i <= 4; i++)
                Named($"ball_{i}", i == 3 ? "100%精灵球" : ItemShopService.Catalog[$"ball_{i}"].Name);
            Grid(items, (label, i) =>
            {
                int x = 8 + i % 2 * 428, y = 104 + i / 2 * 92;
                ui.Box(drawer, "Item", x, y, 414, 80, Color.white);
                ui.Text(drawer, label, x + 10, y, 394, 80);
            });
        }
    }
}
