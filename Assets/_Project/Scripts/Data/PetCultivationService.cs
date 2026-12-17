using System;
using System.Linq;
using System.Collections.Generic;
using Aoqi.Core;
using static Aoqi.Data.PetProgressionService;

namespace Aoqi.Data
{
    public sealed class PetCultivationService
    {
        public const int MaxStarGodSlots = 5;
        public static string FormatExpWan(long value)
        {
            if (value <= 0) return "0";
            if (value < 10000) return value.ToString();
            long wan = value / 10000, rem = value % 10000;
            return rem == 0 ? $"{wan}万" : $"{wan}万{rem:D4}";
        }

        readonly PlayerSaveProfile save;
        readonly UnitCatalog catalog;
        readonly PetProgressionConfig progression;
        readonly CultivationConfigs config;
        readonly Random random;

        public PetCultivationService(PlayerSaveProfile save, UnitCatalog catalog, PetProgressionConfig progression,
            CultivationConfigs config, Random random = null)
        {
            this.save = save;
            this.catalog = catalog;
            this.progression = progression;
            this.config = config;
            this.random = random ?? new Random();
        }

        public IEnumerable<CultivationItem> OwnedItems(CultivationItemKind? kind = null) =>
            config.Items.Values.Where(item => save.ItemInventory.GetValueOrDefault(item.Id) > 0 &&
                (!kind.HasValue || (kind == CultivationItemKind.Exp ? item.CanConvertToExpPool : item.Kind == kind)))
                .OrderBy(item => item.Kind).ThenBy(item => item.Value).ThenBy(item => item.Id);

        // Keep the original repeatable demo rewards separate from this one-time starter kit.
        public void GrantDemoKit()
        {
            const string flag = "demo.cultivation.v1";
            if (save.HasClaimedReward(flag)) return;
            bool items = !OwnedItems().Any();
            bool stars = save.OwnedStarGods.Count == 0;
            if (!items && !stars) return;

            save.SharedExpPool = Math.Min(long.MaxValue - 500_000, save.SharedExpPool) + 500_000;
            save.Gold = Math.Min(long.MaxValue - 200_000, save.Gold) + 200_000;
            if (items)
            {
                foreach (var item in config.Items.Values.OrderBy(x => x.Id))
                {
                    int count = item.Id switch
                    {
                        223 => 3, 453 or 329 or 737 => 1, 451 => 2,
                        _ => item.CanConvertToExpPool ? 5 : 0
                    };
                    if (count > 0) save.AddItem(item.Id.ToString(), count);
                }
            }
            if (stars)
            {
                int index = 0;
                foreach (int id in new[] { 51, 29, 30, 31, 32, 45, 34, 33, 53, 56, 26,
                    43, 43, 43, 43, 43, 44, 44, 44 })
                    save.OwnedStarGods.Add(new StarGodInstance { ConfigId = id, InstanceId = $"demo-star-{index++:D2}" });
            }
            save.ClaimedRewardFlags.Add(flag);
        }

        bool Owned(OwnedPetInstance pet) => pet != null && save.FindPet(pet.InstanceId) == pet
            && pet.StorageZone != PetStorageZone.Released && catalog.ContainsKey(pet.UnitId);

        public ComputedPetSnapshot Snapshot(OwnedPetInstance pet) =>
            PetStatCalculator.Compute(save, pet, catalog, progression, config);

        public void RefreshHp(OwnedPetInstance pet)
        {
            if (pet != null && catalog.ContainsKey(pet.UnitId))
                PetStatCalculator.UpdateHp(pet, Snapshot(pet).FinalStats[(int)Stat.Hp]);
        }

        long Required(OwnedPetInstance pet, int target) =>
            GetRequiredTotalExp(progression, pet.UnitId, target) -
            Math.Max(pet.Exp, GetRequiredTotalExp(progression, pet.UnitId, pet.Level));

        void Grant(OwnedPetInstance pet, long amount) =>
            GrantExp(save, progression, catalog, pet, amount, config);

        public bool SpendSharedExp(OwnedPetInstance pet, int levels)
        {
            if (!Owned(pet) || (levels != 1 && levels != 10 && levels != progression.MaxLevel)) return false;
            long amount = Required(pet, Math.Min(progression.MaxLevel, pet.Level + levels));
            if (amount <= 0 || amount > save.SharedExpPool) return false;
            Grant(pet, amount);
            save.SharedExpPool -= amount;
            return true;
        }

        public bool SpendSharedExpToMax(OwnedPetInstance pet) => SpendSharedExp(pet, progression.MaxLevel);

        public bool ConvertToExpPool(int id, int count = 1)
        {
            if (!config.Items.TryGetValue(id, out var item) || !item.CanConvertToExpPool ||
                count <= 0 || save.ItemInventory.GetValueOrDefault(id) < count) return false;
            long amount = (long)item.Value * count;
            if (long.MaxValue - save.SharedExpPool < amount) return false;
            save.SharedExpPool += amount;
            save.AddItem(id.ToString(), -count);
            return true;
        }

        public bool FeedFruit(OwnedPetInstance pet, int id)
        {
            if (!Owned(pet) || !config.Items.TryGetValue(id, out var item) ||
                save.ItemInventory.GetValueOrDefault(id) < 1 || pet.Level >= progression.MaxLevel) return false;
            long amount = item.Kind switch
            {
                CultivationItemKind.Exp => item.Value,
                CultivationItemKind.Level => Required(pet, pet.Level + item.Value),
                CultivationItemKind.Target => Required(pet, item.Value),
                _ => 0
            };
            if (amount <= 0 || pet.Exp > long.MaxValue - amount) return false;
            Grant(pet, amount);
            save.AddItem(id.ToString(), -1);
            return true;
        }

        public int[] RollTalentReform(OwnedPetInstance pet)
        {
            if (!Owned(pet) || pet.PendingTalent != null) return null;
            int cost = config.ReformGold[Snapshot(pet).TalentTierIndex];
            if (save.Gold < cost) return null;
            var candidate = Enumerable.Range(0, 8).Select(_ => random.Next(63)).ToArray();
            save.Gold -= cost;
            pet.PendingTalent = candidate;
            return (int[])candidate.Clone();
        }

        public bool AcceptTalentReform(OwnedPetInstance pet)
        {
            if (!Owned(pet) || pet.PendingTalent == null) return false;
            pet.TalentValues = pet.PendingTalent;
            pet.PendingTalent = null;
            PetStatCalculator.NormalizeTalent(pet);
            RefreshHp(pet);
            return true;
        }

        public bool DiscardTalentReform(OwnedPetInstance pet)
        {
            if (!Owned(pet) || pet.PendingTalent == null) return false;
            pet.PendingTalent = null;
            return true;
        }

        public bool UseTalentPotion(OwnedPetInstance pet, int id)
        {
            if (!Owned(pet) || pet.PendingTalent != null || save.ItemInventory.GetValueOrDefault(id) < 1 ||
                !config.Items.TryGetValue(id, out var item) || item.Kind != CultivationItemKind.Potion) return false;
            int floor = PetStatCalculator.PotionFloor(item.Value);
            PetStatCalculator.NormalizeTalent(pet);
            if (pet.TalentValues.All(v => v >= floor)) return false;
            pet.TalentValues = pet.TalentValues.Select(v => Math.Max(floor, v)).ToArray();
            PetStatCalculator.NormalizeTalent(pet);
            save.AddItem(id.ToString(), -1);
            RefreshHp(pet);
            return true;
        }

        StarGodInstance Award(int id)
        {
            var star = new StarGodInstance { InstanceId = Guid.NewGuid().ToString("N"), ConfigId = id };
            save.OwnedStarGods.Add(star);
            return star;
        }

        public StarGodInstance Hunt(int index)
        {
            if (index < 0 || index >= config.Mentors.Count || index != 0 && save.ActiveHuntMentor != index) return null;
            var mentor = config.Mentors[index];
            if (save.Gold < mentor.Gold || save.StarFragments > int.MaxValue - mentor.Fragments) return null;
            int roll = random.Next(10000);
            var quality = roll < mentor.GoldBP ? StarQuality.Gold :
                roll < mentor.GoldBP + mentor.PurpleBP ? StarQuality.Purple :
                roll < mentor.GoldBP + mentor.PurpleBP + mentor.EssenceBP ? StarQuality.Essence : StarQuality.Blue;
            var pool = config.Stars.Values.Where(x => x.Quality == quality).OrderBy(x => x.Id).ToArray();
            int id = pool[random.Next(pool.Length)].Id;
            save.Gold -= mentor.Gold;
            save.StarFragments += mentor.Fragments;
            if (index > 0) save.ActiveHuntMentor = 0;
            if (index < 4 && random.Next(10000) < mentor.LightBP)
                save.ActiveHuntMentor = Math.Max(save.ActiveHuntMentor, index + 1);
            return Award(id);
        }

        public StarGodInstance ExchangeFragments(int id)
        {
            if (!config.Stars.TryGetValue(id, out var star) || star.Quality != StarQuality.Gold ||
                save.StarFragments < config.ExchangeFragments) return null;
            save.StarFragments -= config.ExchangeFragments;
            return Award(id);
        }

        bool Free(StarGodInstance star) => string.IsNullOrEmpty(star.EquippedPetInstanceId)
            && !save.OwnedPets.Any(p => p.EquippedStarGodIds.Contains(star.InstanceId));

        public bool Equip(OwnedPetInstance pet, StarGodInstance star, int slot)
        {
            if (!Owned(pet) || slot < 0 || slot >= MaxStarGodSlots || star == null ||
                string.IsNullOrWhiteSpace(star.InstanceId) || save.OwnedStarGods.Find(x => x.InstanceId == star.InstanceId) != star ||
                !Free(star) ||
                !config.Stars.TryGetValue(star.ConfigId, out var def) || def.Quality == StarQuality.Essence) return false;
            var slots = pet.EquippedStarGodIds;
            if (slot < slots.Count && !string.IsNullOrEmpty(slots[slot]) ||
                save.OwnedStarGods.Any(x => x.ConfigId == star.ConfigId && slots.Contains(x.InstanceId))) return false;
            while (slots.Count <= slot) slots.Add(null);
            slots[slot] = star.InstanceId;
            star.EquippedPetInstanceId = pet.InstanceId;
            RefreshHp(pet);
            return true;
        }

        public bool Unequip(OwnedPetInstance pet, int slot)
        {
            if (!Owned(pet) || slot < 0 || slot >= pet.EquippedStarGodIds.Count) return false;
            var id = pet.EquippedStarGodIds[slot];
            if (string.IsNullOrEmpty(id)) return false;
            var star = save.OwnedStarGods.Find(x => x.InstanceId == id);
            if (star != null) star.EquippedPetInstanceId = null;
            pet.EquippedStarGodIds[slot] = null;
            RefreshHp(pet);
            return true;
        }

        public bool Devour(StarGodInstance target, StarGodInstance food)
        {
            if (target == null || food == null || target == food || target.Level is < 1 or >= 6 ||
                !save.OwnedStarGods.Contains(target) || !save.OwnedStarGods.Contains(food) || !Free(food) ||
                !config.Stars.TryGetValue(target.ConfigId, out var def) || def.Quality == StarQuality.Essence ||
                !config.Stars.TryGetValue(food.ConfigId, out var source)) return false;
            long exp = target.Exp + source.SupplyExp + food.Exp + config.UpgradeExp.Take(food.Level - 1).Sum();
            while (target.Level < 6 && exp >= config.UpgradeExp[target.Level - 1])
            {
                exp -= config.UpgradeExp[target.Level - 1];
                target.Level++;
            }
            target.Exp = target.Level == 6 ? 0 : exp;
            save.OwnedStarGods.Remove(food);
            RefreshHp(save.FindPet(target.EquippedPetInstanceId));
            return true;
        }
    }
}
