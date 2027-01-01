using System;
using System.Collections.Generic;
using System.Globalization;

namespace Aoqi.Data
{
    public enum RewardType
    {
        Currency = 0,
        Item = 1,
        Pet = 2,
        StarGod = 3,
        Formation = 4,
        Mount = 5,
        Qiqi = 6
    }

    [Serializable]
    public sealed class RewardEntry
    {
        public RewardType Type { get; set; }
        public string AssetId { get; set; } = "";
        public int Amount { get; set; } = 1;
        public int Level { get; set; } = 1;
        public string DisplayName { get; set; } = "";

        public static RewardEntry Currency(string currencyId, int amount, string displayName = "") =>
            new() { Type = RewardType.Currency, AssetId = currencyId, Amount = amount, DisplayName = displayName };

        public static RewardEntry Item(string itemId, int amount, string displayName = "") =>
            new() { Type = RewardType.Item, AssetId = itemId, Amount = amount, DisplayName = displayName };

        public static RewardEntry Pet(int unitId, int level = 1, string displayName = "") =>
            new() { Type = RewardType.Pet, AssetId = unitId.ToString(CultureInfo.InvariantCulture), Amount = 1, Level = level, DisplayName = displayName };

        public static RewardEntry StarGod(int starGodConfigId, int level = 1, string displayName = "") =>
            new() { Type = RewardType.StarGod, AssetId = starGodConfigId.ToString(CultureInfo.InvariantCulture), Amount = 1, Level = level, DisplayName = displayName };

        public static RewardEntry Mount(PaperdollMountDef mount) =>
            new() { Type = RewardType.Mount, AssetId = mount.SkinId.ToString(CultureInfo.InvariantCulture), DisplayName = mount.Name };

        public static RewardEntry Qiqi(PaperdollQiqiDef form) =>
            new() { Type = RewardType.Qiqi, AssetId = form.Id.ToString(CultureInfo.InvariantCulture), DisplayName = form.DisplayName };

        public static RewardEntry Formation(string formationId, string displayName = "") =>
            new() { Type = RewardType.Formation, AssetId = formationId, Amount = 1, DisplayName = displayName };
    }

    public sealed class GrantedRewardRecord
    {
        public RewardEntry Source { get; set; }
        public string CreatedInstanceId { get; set; }
        public PetStorageZone? PetDestination { get; set; }
        public bool IsNewCollection { get; set; }
    }

    public sealed class RewardGrantResult
    {
        public bool AlreadyClaimed { get; set; }
        public string ClaimFlagId { get; set; }
        public List<GrantedRewardRecord> Granted { get; } = new();
    }

    /// <summary>
    /// Universal atomic reward granter shared by quests, challenges, starter grants, and shops.
    /// Produces a structured RewardGrantResult that Phase 2's official Reward Popup consumes directly.
    /// </summary>
    public static class RewardService
    {
        public static IReadOnlyList<RewardEntry> TestSupplies(CultivationConfigs config)
        {
            var entries = new List<RewardEntry>
            {
                RewardEntry.Currency(CurrencyIds.Gold, 100000, "金币"),
                RewardEntry.Currency(CurrencyIds.Diamond, 100, "钻石")
            };
            foreach (var item in config.Items.Values)
                if (item.Kind != CultivationItemKind.Potion || item.Id is 451 or 329 or 737)
                    entries.Add(RewardEntry.Item(item.Id.ToString(CultureInfo.InvariantCulture), 3, item.Name));
            entries.Add(RewardEntry.Item("1098", 100, "潜能果"));
            return entries;
        }

        public static RewardGrantResult GrantRewards(
            PlayerSaveProfile profile,
            IReadOnlyList<RewardEntry> entries,
            Func<int, int> resolvePetMaxHp = null,
            string claimFlagId = null)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));

            var result = new RewardGrantResult { ClaimFlagId = claimFlagId };
            if (!string.IsNullOrWhiteSpace(claimFlagId) && profile.HasClaimedReward(claimFlagId))
            {
                result.AlreadyClaimed = true;
                return result;
            }

            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.AssetId)) continue;
                    int count = Math.Max(1, entry.Amount);

                    switch (entry.Type)
                    {
                        case RewardType.Currency:
                            profile.AddCurrency(entry.AssetId, count);
                            result.Granted.Add(new GrantedRewardRecord { Source = entry });
                            break;

                        case RewardType.Item:
                            profile.AddItem(entry.AssetId, count);
                            result.Granted.Add(new GrantedRewardRecord { Source = entry });
                            break;

                        case RewardType.Pet:
                            if (!int.TryParse(entry.AssetId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int unitId) || unitId <= 0)
                                break;
                            for (int n = 0; n < count; n++)
                            {
                                bool isNew = !profile.CollectedUnitIds.Contains(unitId);
                                int maxHp = resolvePetMaxHp != null ? resolvePetMaxHp(unitId) : ClassicStarterIds.GetDefaultMaxHp(unitId);
                                if (maxHp <= 0) maxHp = 1500;
                                var pet = profile.AddPet(unitId, Math.Max(1, entry.Level), maxHp, maxHp, autoDeployIfEmpty: false);
                                result.Granted.Add(new GrantedRewardRecord
                                {
                                    Source = entry,
                                    CreatedInstanceId = pet.InstanceId,
                                    PetDestination = pet.StorageZone,
                                    IsNewCollection = isNew
                                });
                            }
                            break;

                        case RewardType.StarGod:
                            if (!int.TryParse(entry.AssetId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sgId) || sgId <= 0)
                                break;
                            profile.OwnedStarGods ??= new List<StarGodInstance>();
                            for (int n = 0; n < count; n++)
                            {
                                string sgInstanceId = $"sg_{profile.OwnedStarGods.Count + 1:D4}_{sgId}";
                                profile.OwnedStarGods.Add(new StarGodInstance
                                {
                                    InstanceId = sgInstanceId,
                                    ConfigId = sgId,
                                    Level = Math.Max(1, entry.Level)
                                });
                                result.Granted.Add(new GrantedRewardRecord
                                {
                                    Source = entry,
                                    CreatedInstanceId = sgInstanceId
                                });
                            }
                            break;

                        case RewardType.Mount:
                        case RewardType.Qiqi:
                            if (!int.TryParse(entry.AssetId, NumberStyles.None, CultureInfo.InvariantCulture, out int skinId) || skinId <= 0)
                                break;
                            var unlocked = entry.Type == RewardType.Mount
                                ? profile.Paperdoll.UnlockedMountSkinIds : profile.Paperdoll.UnlockedQiqiIds;
                            if (unlocked.Contains(skinId)) break;
                            unlocked.Add(skinId);
                            result.Granted.Add(new GrantedRewardRecord { Source = entry, IsNewCollection = true });
                            break;

                        case RewardType.Formation:
                            profile.UnlockFormation(entry.AssetId);
                            result.Granted.Add(new GrantedRewardRecord { Source = entry });
                            break;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(claimFlagId))
            {
                profile.ClaimedRewardFlags ??= new List<string>();
                if (!profile.ClaimedRewardFlags.Contains(claimFlagId))
                    profile.ClaimedRewardFlags.Add(claimFlagId);
            }

            return result;
        }
    }
}
