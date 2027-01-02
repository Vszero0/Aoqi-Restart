using System;
using System.Collections.Generic;
using System.Linq;

namespace Aoqi.Data
{
    public static class PaperdollService
    {
        public static int SyncOwnedPetMounts(PlayerSaveProfile save, PaperdollCatalog catalog)
        {
            var ids = new HashSet<int>(save.CollectedUnitIds);
            foreach (var pet in save.OwnedPets)
                if (pet.StorageZone != PetStorageZone.Released) ids.Add(pet.UnitId);
            ids.Remove(0);
            var unlocked = save.Paperdoll.UnlockedMountSkinIds;
            int before = unlocked.Count;
            foreach (var mount in catalog.V1Mounts)
                if (ids.Contains(mount.UnlockUnitId) && !unlocked.Contains(mount.SkinId))
                    unlocked.Add(mount.SkinId);
            return unlocked.Count - before;
        }

        public static bool RemoveBaseItems(PaperdollSaveData data, PaperdollCatalog catalog)
        {
            bool removed = false;
            foreach (var item in catalog.Items)
            {
                if (!item.IsBase) continue;
                removed |= data.EquippedClothIds.Remove(item.Id);
                removed |= data.UnlockedClothIds.Remove(item.Id);
            }
            return removed;
        }

        public static bool Conflicts(PaperdollCatalog catalog, int a, int b, Func<int, PaperdollSkinMeta> skin)
        {
            if (a == b) return true;
            // Use world layers, including hidden parts that can be absent in a static HD pose.
            if (skin?.Invoke(a)?.Parts is { Length: > 0 } left && skin(b)?.Parts is { Length: > 0 } right)
                return left.Any(x => right.Any(y => x.Pos == y.Pos));
            return catalog.Items.Find(i => i.Id == a)?.AvatarType == catalog.Items.Find(i => i.Id == b)?.AvatarType;
        }

        public static bool ToggleEquipCloth(PlayerSaveProfile save, PaperdollCatalog catalog, int clothId,
            Func<int, PaperdollSkinMeta> skin = null)
        {
            var data = save.Paperdoll;
            if (!data.UnlockedClothIds.Contains(clothId) || !catalog.Items.Exists(i => i.Id == clothId && !i.IsBase))
                return false;
            if (!data.EquippedClothIds.Remove(clothId))
            {
                data.EquippedClothIds.RemoveAll(id => Conflicts(catalog, clothId, id, skin));
                data.EquippedClothIds.Add(clothId);
            }
            if (!HasFlyingGear(save, catalog)) save.Paperdoll.IsFlying = false;
            DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.Style);
            return true;
        }

        public static bool EquipSuit(PlayerSaveProfile save, PaperdollCatalog catalog, int suitId,
            Func<int, PaperdollSkinMeta> skin = null)
        {
            var ids = catalog.Suits.Find(s => s.SuitId == suitId)?.ItemIds;
            var data = save.Paperdoll;
            if (ids == null || ids.Length == 0 || ids.All(data.EquippedClothIds.Contains)) return false;
            // Check the whole set before touching the old outfit or changing flight state.
            for (int i = 0; i < ids.Length; i++)
            {
                int id = ids[i];
                if (!data.UnlockedClothIds.Contains(id) || !catalog.Items.Exists(x => x.Id == id && !x.IsBase))
                    return false;
                for (int j = 0; j < i; j++)
                    if (Conflicts(catalog, id, ids[j], skin)) return false;
            }
            data.EquippedClothIds.RemoveAll(old => ids.Any(id => Conflicts(catalog, id, old, skin)));
            data.EquippedClothIds.AddRange(ids);
            if (!HasFlyingGear(save, catalog)) data.IsFlying = false;
            DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.Style);
            return true;
        }

        public static bool UnequipAllClothes(PlayerSaveProfile save)
        {
            var data = save.Paperdoll;
            if (data.EquippedClothIds.Count == 0 && !data.IsFlying) return false;
            data.EquippedClothIds.Clear();
            data.IsFlying = false;
            return true;
        }

        public static bool HasFlyingGear(PlayerSaveProfile save, PaperdollCatalog catalog) =>
            catalog.Items.Exists(i => i.CanFly && save.Paperdoll.EquippedClothIds.Contains(i.Id));

        public static int GetWearingDualFlyForm(PlayerSaveProfile save, PaperdollCatalog catalog)
        {
            if (save?.Paperdoll == null || catalog?.Items == null) return 0;
            foreach (var id in save.Paperdoll.EquippedClothIds)
            {
                var item = catalog.Items.Find(i => i.Id == id && i.FlyForm > 0);
                if (item != null) return item.FlyForm;
            }
            return 0;
        }

        public static bool TrySwitchDualFlyForm(PlayerSaveProfile save, PaperdollCatalog catalog, int targetForm,
            Func<int, PaperdollSkinMeta> skin, out string message)
        {
            message = "双形态飞行器专用：穿戴「凌空飞刃6星」或「凌空飞刃翅膀态」后可切换形态。";
            if (save?.Paperdoll == null || catalog?.Items == null || (targetForm != 1 && targetForm != 2))
                return false;

            int currentForm = GetWearingDualFlyForm(save, catalog);
            if (currentForm == 0) return false;
            if (currentForm == targetForm)
            {
                message = $"当前已是形态{targetForm}。";
                return false;
            }

            var targetItem = catalog.Items.Find(i => i.FlyForm == targetForm && !i.IsBase);
            if (targetItem == null)
            {
                message = "未找到对应的双形态飞行器数据。";
                return false;
            }

            var data = save.Paperdoll;
            if (!data.UnlockedClothIds.Contains(targetItem.Id))
                data.UnlockedClothIds.Add(targetItem.Id);
            data.EquippedClothIds.RemoveAll(id => catalog.Items.Exists(i => i.Id == id && i.FlyForm > 0));
            data.EquippedClothIds.RemoveAll(id => Conflicts(catalog, targetItem.Id, id, skin));
            data.EquippedClothIds.Add(targetItem.Id);
            data.FlyForm = targetForm;
            message = $"已切换为形态{targetForm}：{targetItem.Name}";
            return true;
        }

        public static bool TrySetFlying(PlayerSaveProfile save, PaperdollCatalog catalog, bool fly,
            string currentMapId, out string reason)
        {
            reason = "";
            if (fly && catalog.NoFlyMaps.Contains(currentMapId)) reason = "当前场景禁止飞行。";
            else if (fly && !HasFlyingGear(save, catalog)) reason = "请先穿戴可飞行装扮。";
            if (reason.Length > 0) return false;
            save.Paperdoll.IsFlying = fly;
            if (fly) save.Paperdoll.ActiveMountSkinId = 0;
            return true;
        }

        public static bool TrySetMount(PlayerSaveProfile save, PaperdollCatalog catalog, int mountSkinId, out string reason)
        {
            var data = save.Paperdoll;
            reason = "尚未解锁该坐骑。";
            if (mountSkinId != 0 && (!data.UnlockedMountSkinIds.Contains(mountSkinId) ||
                !catalog.V1Mounts.Exists(m => m.SkinId == mountSkinId))) return false;
            if (mountSkinId > 0 && data.ActiveMountSkinId != mountSkinId)
                DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.Mount);
            data.ActiveMountSkinId = mountSkinId;
            if (mountSkinId != 0) data.IsFlying = false;
            reason = "";
            return true;
        }

        public static bool TrySetQiqi(PlayerSaveProfile save, PaperdollCatalog catalog, int id)
        {
            var data = save.Paperdoll;
            if (id != 0 && (!data.UnlockedQiqiIds.Contains(id) || !catalog.QiqiForms.Exists(q => q.Id == id)))
                return false;
            if (id > 0 && data.ActiveQiqiId != id)
                DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.Qiqi);
            data.QiqiInitialized = true;
            data.QiqiFollowing = id != 0;
            if (id != 0) data.ActiveQiqiId = id;
            return true;
        }

        public static bool TryToggleFollowPet(PlayerSaveProfile save, PaperdollCatalog catalog,
            string petInstanceId, out string reason)
        {
            var pet = save.FindPet(petInstanceId);
            reason = "未拥有该精灵。";
            if (pet == null || pet.StorageZone == PetStorageZone.Released) return false;
            var data = save.Paperdoll;
            data.FollowPetInstanceId = data.FollowPetInstanceId == petInstanceId ? "" : petInstanceId;
            if (!string.IsNullOrEmpty(data.FollowPetInstanceId))
                DailyDiamondTaskService.RecordEvent(save, DailyTaskKind.Follow);
            reason = "";
            return true;
        }

        public static bool TryToggleMountByPet(PlayerSaveProfile save, PaperdollCatalog catalog,
            OwnedPetInstance pet, out string reason)
        {
            reason = "未拥有该精灵。";
            if (pet == null || save.FindPet(pet.InstanceId) != pet || pet.StorageZone == PetStorageZone.Released) return false;
            SyncOwnedPetMounts(save, catalog);
            var mount = catalog.V1Mounts.Find(m => m.Matches(pet.UnitId));
            reason = "这只精灵无法骑乘。";
            return mount != null && TrySetMount(save, catalog,
                save.Paperdoll.ActiveMountSkinId == mount.SkinId ? 0 : mount.SkinId, out reason);
        }

        public static bool TrySetUserCardSkin(PlayerSaveProfile save, int skinId, out string reason)
        {
            reason = "尚未解锁该形象卡皮肤。";
            if (skinId < 1 || skinId > 7 || !save.Paperdoll.UnlockedUserCardSkinIds.Contains(skinId))
                return false;
            save.Paperdoll.ActiveUserCardSkinId = skinId;
            reason = "";
            return true;
        }

        public static void UnlockAllDemoShowcase(PlayerSaveProfile save, PaperdollCatalog catalog)
        {
            var data = save.Paperdoll;
            data.UnlockedClothIds = data.UnlockedClothIds.Union(catalog.Items.Where(i => !i.IsBase).Select(i => i.Id)).ToList();
            data.UnlockedMountSkinIds = data.UnlockedMountSkinIds.Union(catalog.V1Mounts.Select(m => m.SkinId)).ToList();
            data.UnlockedQiqiIds = data.UnlockedQiqiIds.Union(catalog.QiqiForms.Select(q => q.Id)).ToList();
            data.UnlockedUserCardSkinIds = data.UnlockedUserCardSkinIds.Union(Enumerable.Range(1, 7)).ToList();
        }
    }
}
