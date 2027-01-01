using System;
using System.Linq;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.UI;
using Motion = Aoqi.Runtime.World.WorldPaperdollView.Motion;
using static Aoqi.Runtime.Collection.CollectionAssetStore;
using static Aoqi.Runtime.UI.PaperdollUi;

namespace Aoqi.Runtime.UI
{
    public sealed partial class UserCardPanelController
    {
        Sprite CollectionArt(string key, bool locked = false, float ppu = 100) =>
            ui.Store.Slice("ui/collections/" + key + (locked ? "_locked.png" : ".png"), ppu: ppu);

        // Use only the idle cel for each ride layer. Browsing the book should not cache
        // the full movement atlas of every mount in the world asset store.
        Sprite RideLayer(PaperdollSkinMeta meta, PaperdollSkinPart part, int mountId, out Vector3 offset)
        {
            const int row = (int)Motion.Ride * 2;
            var cell = part.Rows[part.Rows.Length > row ? row : 0][0];
            offset = cell == null ? Vector3.zero : new Vector3(cell[4], -cell[5]) * .01f;
            if (cell == null) return null;
            bool locked = meta.Id == mountId && !Data.UnlockedMountSkinIds.Contains(mountId);
            var preview = CollectionArt("ride4x/" + part.No, locked, 400);
            if (preview) return preview;
            // Resource packs built before the larger previews only include separate mount cels.
            return meta.Id == mountId ? CollectionArt(part.No, locked, 100 * meta.Scale)
                : ui.Store.Cell(meta, part, row, 0, out offset);
        }

        RectTransform CollectionModal(string key, int x, int y, int closeX, int closeY)
        {
            var frame = CollectionArt(key);
            if (!frame)
            {
                popup.Notify("缺少收藏面板资源，请更新纸娃娃资源包。");
                return null;
            }
            CloseOverlay();
            overlayLayer = Node(root, key, 0, 0, 1920, 1120);
            var dim = Node(overlayLayer, "Dim", 0, 0, 1920, 1120).gameObject.AddComponent<Image>();
            dim.color = new Color(0, 0, 0, .58f);
            Click(dim, CloseOverlay);
            var stage = Node(overlayLayer, "Stage", (1920 - frame.rect.width) / 2 - x,
                (1120 - frame.rect.height) / 2 - y, 1920, 1120);
            var background = Node(stage, "01_Frame_Static", 0, 0, 1920, 1120);
            ui.Art(background, frame, x, y, frame.rect.width, frame.rect.height).raycastTarget = true;
            var content = Node(stage, "02_Core_Classic", 0, 0, 1920, 1120);
            Node(stage, "03_Modern_Optional", 0, 0, 1920, 1120);
            CollectionButton(content, key + "_close", closeX, closeY, CloseOverlay);
            return content;
        }

        bool CollectionButton(Transform parent, string key, float x, float y, Action action, float scale = 1)
        {
            var art = CollectionArt(key);
            if (!art) return false;
            var image = ui.Art(parent, art, x, y, art.rect.width * scale, art.rect.height * scale, true, key);
            if (action == null) { image.color = Color.gray; return true; }
            var button = Click(image, action);
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.highlightedColor = new Color(1.18f, 1.18f, 1.18f);
            colors.pressedColor = new Color(.77f, .77f, .77f);
            button.colors = colors;
            return true;
        }

        void OpenMounts(Action refreshIcon)
        {
            var mounts = Catalog.V1Mounts.OrderByDescending(m => Data.UnlockedMountSkinIds.Contains(m.SkinId)).ToList();
            if (mounts.Count == 0) return;
            var panel = CollectionModal("ride", 237, 19, 1584, 115);
            if (!panel) return;
            var brown = new Color32(106, 44, 8, 255);
            var cream = new Color32(255, 239, 208, 255);
            ui.Text(panel, $"已获得  {MountCount} / {mounts.Count}", 995, 297, 535, 80, 36, brown, bold: true);
            RectTransform list = null, detail = null;
            const int size = 4;
            void Page(int index)
            {
                list = Replace(panel, list, "MountList", 0, 0, 1920, 1120);
                int first = index / size * size;
                CollectionButton(list, "up", 435, 260, first > 0 ? () => Page(first - size) : null);
                CollectionButton(list, "down", 435, 911, first + size < mounts.Count ? () => Page(first + size) : null);
                ui.Text(list, $"{first / size + 1} / {(mounts.Count + size - 1) / size}", 571, 911, 113, 60, 28, brown, bold: true);
                for (int i = 0; i < size && first + i < mounts.Count; i++)
                {
                    int slot = first + i;
                    int y = 329 + 146 * i;
                    ui.Art(list, CollectionArt("slot"), 420, y, 141, 140);
                    Preview(list, mounts[slot].SkinId, new Rect(432, y + 11, 117, 117));
                    if (mounts[slot].SkinId == Data.ActiveMountSkinId)
                        ui.Art(list, CollectionArt("using"), 464, y + 99, 91, 35);
                    ProfileHit(list, "SelectMount", 420, y, 141, 140, () => Select(slot));
                }
                Select(index);
            }

            void Preview(Transform parent, int id, Rect rect) =>
                DrawWorldPreview(parent, new[] { id }, Motion.Ride, rect, Color.white, id);

            void Select(int index)
            {
                detail = Replace(panel, detail, "MountDetail", 0, 0, 1920, 1120);
                var mount = mounts[index];
                int id = mount.SkinId;
                bool riding = Data.ActiveMountSkinId == id;
                bool owned = Data.UnlockedMountSkinIds.Contains(id);
                ui.Art(detail, CollectionArt("selected"), 419, 328 + 146 * (index % size), 141, 142);
                Preview(detail, id, new Rect(649, 333, 250, 265));
                ui.Text(detail, mount.Name, 669, 610, 209, 39, 24, brown, bold: true);
                ui.Text(detail, mount.IsPetMount ? "精灵坐骑" : "独立坐骑", 600, 680, 376, 29, 22, cream, bold: true);
                string source = !mount.IsPetMount ? "需单独获得" :
                    mount.UnlockUnitId > 0 ? $"获得{mount.Name}后自动解锁" :
                    owned ? $"对应精灵  {mount.Name}" : "本版本暂未收录对应精灵";
                ui.Text(detail, source, 600, 709, 376, 64, 25, cream);
                ui.Text(detail, "当前状态", 600, 773, 376, 30, 22, cream, bold: true);
                ui.Text(detail, riding ? "骑乘中" : owned ? "已获得" : "未获得", 600, 803, 376, 65, 27,
                    riding ? new Color32(184, 255, 95, 255) : cream, bold: riding);
                var ids = Catalog.BaseClassic.Values.Concat(Data.EquippedClothIds).Append(id).ToArray();
                DrawWorldPreview(detail, ids, Motion.Ride, new Rect(1016, 422, 492, 381), Color.white, id);
                if (owned)
                {
                    void Toggle()
                    {
                        if (!player.TryToggleMount(id, out var message)) { popup.Notify(message); return; }
                        refreshIcon();
                        Page(index);
                    }
                    string key = riding ? "ride_off" : "ride_on";
                    if (CollectionButton(detail, key, 1137, 848, Toggle))
                    {
                        ui.Text(detail, riding ? "取消骑乘" : "骑乘", 1161, 866, 202, 62, 36,
                            riding ? new Color32(86, 27, 0, 255) : new Color32(0, 62, 38, 255), bold: true);
                    }
                    else CollectionButton(detail, riding ? "dismount" : "mount", 1164, 858, Toggle, 1.6f);
                }
                else ui.Text(detail, "获得后可骑乘", 995, 862, 535, 68, 28, brown, bold: true);
            }
            Page(Math.Max(0, mounts.FindIndex(m => m.SkinId == Data.ActiveMountSkinId)));
        }

        void OpenQiqi(Action refreshIcon)
        {
            var forms = Catalog.QiqiForms.OrderByDescending(q => Data.UnlockedQiqiIds.Contains(q.Id)).ToList();
            if (forms.Count == 0) return;
            var panel = CollectionModal("qiqi", 141, 35, 1522, 136);
            if (!panel) return;
            const int size = 3;
            int pages = (forms.Count + size - 1) / size;
            RectTransform cards = null;
            void Change(int id, int index)
            {
                if (!PaperdollService.TrySetQiqi(Save, Catalog, id))
                {
                    popup.Notify("尚未获得该奇奇形态。");
                    return;
                }
                flow.SaveActive();
                refreshIcon();
                Page(index);
            }
            void Page(int index)
            {
                cards = Replace(panel, cards, "Forms", 0, 0, 1920, 1120);
                if (Data.QiqiFollowing) CollectionButton(cards, "unfollow", 1487, 698, () => Change(0, index));
                CollectionButton(cards, "prev", 359, 416, index > 0 ? () => Page(index - 1) : null);
                CollectionButton(cards, "next", 1492, 416, index + 1 < pages ? () => Page(index + 1) : null);
                ui.Text(cards, $"{index + 1} / {pages}", 839, 862, 215, 53, 26, Color.white);
                for (int i = 0; i < size && index * size + i < forms.Count; i++)
                {
                    var form = forms[index * size + i];
                    float x = 363.3f * i;
                    bool owned = Data.UnlockedQiqiIds.Contains(form.Id);
                    bool active = owned && Data.QiqiFollowing && Data.ActiveQiqiId == form.Id;
                    ui.Art(cards, CollectionArt(form.Id.ToString(), !owned), 415 + x, 276, 355, 365);
                    ui.Text(cards, form.DisplayName, 443 + x, 570, 290, 44, 24, Color.white);
                    if (active) ui.Art(cards, CollectionArt("using"), 516 + x, 504, 150, 58);
                    else if (owned)
                    {
                        ProfileHit(cards, "ChooseForm", 426 + x, 289, 325, 344, () => Change(form.Id, index));
                        CollectionButton(cards, "change", 457 + x, 736, () => Change(form.Id, index));
                    }
                    else ui.Text(cards, "未获得", 457 + x, 736, 280, 102, 28, new Color32(117, 88, 58, 255), bold: true);
                }
            }
            Page(Math.Max(0, forms.FindIndex(q => q.Id == Data.ActiveQiqiId)) / size);
        }
    }
}
