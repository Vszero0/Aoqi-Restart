using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Aoqi.Data
{
    public static class ItemShopService
    {
        public static IReadOnlyDictionary<string, (string Name, int GoldPrice)> Catalog { get; } =
            new ReadOnlyDictionary<string, (string, int)>(new Dictionary<string, (string, int)>
            {
                ["ball_1"] = ("初级精灵球", 5),
                ["ball_2"] = ("高级精灵球", 10),
                ["ball_4"] = ("VIP精灵球", 50),
                ["228"] = ("迷你经验果", 100),
                ["5"] = ("小经验果", 200)
            });

        public static bool TryBuyItem(PlayerSaveProfile profile, string itemId, int quantity,
            out int totalCost, out string error)
        {
            totalCost = 0;
            error = "商品不存在";
            if (profile == null || itemId == null || !Catalog.TryGetValue(itemId, out var item)) return false;
            error = "购买数量无效";
            if (quantity <= 0 || quantity > int.MaxValue / item.GoldPrice ||
                quantity > int.MaxValue - profile.GetItemCount(itemId)) return false;
            totalCost = quantity * item.GoldPrice;
            error = "金币不足";
            if (profile.Gold < totalCost) return false;

            profile.Gold -= totalCost;
            profile.AddItem(itemId, quantity);
            error = "";
            return true;
        }

        public const string PrologueNoviceBallsFlag = "prologue_novice_balls";

        public static RewardGrantResult ClaimPrologueNoviceBalls(PlayerSaveProfile profile) =>
            RewardService.GrantRewards(profile, new[] { RewardEntry.Item("ball_1", 5, Catalog["ball_1"].Name) },
                claimFlagId: PrologueNoviceBallsFlag);
    }
}
