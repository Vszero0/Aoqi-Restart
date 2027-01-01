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
                if ((ids.Contains(mount.LinkedUnitId) || ids.Contains(mount.OfficialPetId)) && !unlocked.Contains(mount.SkinId))
                    unlocked.Add(mount.SkinId);
            return unlocked.Count - before;
        }

        static bool Equip(PaperdollSaveData data, PaperdollCatalog catalog, int id, bool toggle)
        {
            var item = catalog.Items.Find(i => i.Id == id);
            if (item == null || item.IsBase || !data.UnlockedClothIds.Contains(id)) return false;
            var worn = data.EquippedClothIds;
            if (toggle && worn.Remove(id)) return true;
            worn.RemoveAll(other => catalog.Items.Find(i => i.Id == other)?.AvatarType == item.AvatarType);
            worn.Add(id);
            return true;
        }

        public static bool ToggleEquipCloth(PlayerSaveProfile save, PaperdollCatalog catalog, int clothId)
        {
            if (!Equip(save.Paperdoll, catalog, clothId, true)) return false;
            if (!HasFlyingGear(save, catalog)) save.Paperdoll.IsFlying = false;
            return true;
        }

        public static bool EquipSuit(PlayerSaveProfile save, PaperdollCatalog catalog, int suitId)
        {
            var suit = catalog.Suits.Find(s => s.SuitId == suitId);
            if (suit == null) return false;
            bool changed = false;
            foreach (int id in suit.ItemIds) changed |= Equip(save.Paperdoll, catalog, id, false);
            if (!HasFlyingGear(save, catalog)) save.Paperdoll.IsFlying = false;
            return changed;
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
            data.ActiveMountSkinId = mountSkinId;
            if (mountSkinId != 0) data.IsFlying = false;
            reason = "";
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
