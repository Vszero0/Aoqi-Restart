using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class SwimmingPoolServiceTests
    {
        const string Root = "Assets/_Project/Configs/";
        static string Config(string file) => File.ReadAllText(Root + file + ".json");

        static (UnitCatalog catalog, PetProgressionConfig prog, CultivationConfigs cult) LoadConfigs()
        {
            var catalog = WorldConfigReader.ParseCombinedRoster(
                RosterFile.Read(),
                Config("world-roster-overlay"),
                Config("evolution-roster-overlay"));
            var prog = PetProgressionService.ParseConfig(Config("pet-progression"));
            var cult = CultivationConfigs.Parse(Config("stargod-classic"), Config("cultivation-items"));
            return (catalog, prog, cult);
        }

        [Test]
        public void GoldenBeachMapAndSwimmingLayout_AreConfigured()
        {
            var maps = JObject.Parse(Config("world-maps"))["maps"].ToDictionary(m => (string)m["id"]);
            Assert.IsTrue(maps.ContainsKey("goldenbeach"));
            Assert.IsTrue((bool)maps["goldenbeach"]["unlocked"]);
            Assert.AreEqual("area_islands", (string)maps["goldenbeach"]["parentMapId"]);
            Assert.IsTrue((bool)maps["area_islands"]["unlocked"]);

            var layout = JObject.Parse(Config("swimmingpool-1to1-layout"));
            foreach (var key in new[]
            {
                "bath_bg", "bath_btn_close", "bath_btn_enter", "bath_btn_exit", "bath_btn_package",
                "bath_btn_drink", "bath_cloth1_off", "bath_cloth1_on", "bath_cloth2_off", "bath_cloth2_on",
                "notice_bg", "notice_btn_close", "notice_btn_bath",
                "sumup_bg", "sumup_exp_fill", "sumup_btn_close", "sumup_btn_ok",
                "nopet_bg", "nopet_btn_close", "nopet_btn_set",
                "buydrink_bg", "buydrink_btn_ok", "buydrink_btn_cancel", "buydrink_btn_close",
                "countdown_bg", "num_plus", "num_0", "num_9"
            })
            {
                Assert.IsNotNull(layout["assets"]?[key], key);
            }
            foreach (var anim in new[] { "swim_boy", "swim_girl", "swim_w1", "swim_w2", "self_symbol" })
            {
                Assert.IsTrue(layout["animations"]?[anim]?["frames"]?.Any() == true, anim);
            }
        }

        [Test]
        public void ComputeTickExp_MatchesOfficialBathHouseFormula_AndDoubleDrink()
        {
            // BathHousePanel.as:384 -> floor(sqrt(lv) * 10) * 10 + 900
            Assert.AreEqual(1000L, SwimmingPoolService.ComputeTickExp(1, false));
            Assert.AreEqual(2000L, SwimmingPoolService.ComputeTickExp(1, true));
            Assert.AreEqual(1440L, SwimmingPoolService.ComputeTickExp(30, false));
            Assert.AreEqual(2880L, SwimmingPoolService.ComputeTickExp(30, true));
            Assert.AreEqual(1600L, SwimmingPoolService.ComputeTickExp(50, false));
            Assert.AreEqual(1790L, SwimmingPoolService.ComputeTickExp(80, false));
            Assert.AreEqual(0L, SwimmingPoolService.ComputeTickExp(100, false));
            Assert.AreEqual(0L, SwimmingPoolService.ComputeTickExp(100, true));
        }

        [Test]
        public void TryBuyDoubleDrink_Costs1000Gold_AndPreventsDoublePurchaseInSameRound()
        {
            var save = PlayerSaveProfile.CreateNew(1, "测试泳客", 0);
            save.Gold = 1500;
            SwimmingPoolService.EnsureRoundReady(save);

            Assert.IsTrue(SwimmingPoolService.TryBuyDoubleDrink(save, out _));
            Assert.AreEqual(500L, save.Gold);
            Assert.IsTrue(save.SwimmingPool.DoubleExpActive);

            // Second buy in same round blocked
            Assert.IsFalse(SwimmingPoolService.TryBuyDoubleDrink(save, out string msg));
            Assert.IsTrue(msg.Contains("已经购买"));
            Assert.AreEqual(500L, save.Gold);

            // Insufficient gold blocked on fresh round
            save.SwimmingPool.DoubleExpActive = false;
            Assert.IsFalse(SwimmingPoolService.TryBuyDoubleDrink(save, out string lowMsg));
            Assert.IsTrue(lowMsg.Contains("金币不足"));
            Assert.AreEqual(500L, save.Gold);
        }

        [Test]
        public void TryStartSwimming_RequiresActiveFollowPet()
        {
            var save = PlayerSaveProfile.CreateNew(1, "测试泳客", 0);
            save.Paperdoll.FollowPetInstanceId = "";

            Assert.IsFalse(SwimmingPoolService.TryStartSwimming(save, out _, out string reason));
            Assert.AreEqual("NO_FOLLOW_PET", reason);

            var starter = save.OwnedPets[0];
            save.Paperdoll.FollowPetInstanceId = starter.InstanceId;
            Assert.IsTrue(SwimmingPoolService.TryStartSwimming(save, out var follow, out _));
            Assert.AreEqual(starter.InstanceId, follow.InstanceId);
        }

        [Test]
        public void ApplySwimTick_GrantsExp_LevelsUp_AndRefillsRoundWithoutDailyLock()
        {
            var (catalog, prog, cult) = LoadConfigs();
            var save = PlayerSaveProfile.CreateNew(1, "测试泳客", 0);
            var pet = save.OwnedPets[0];
            pet.Level = 1;
            pet.Exp = 0;
            save.Paperdoll.FollowPetInstanceId = pet.InstanceId;
            save.Gold = 2000;
            SwimmingPoolService.TryBuyDoubleDrink(save, out _);

            // Simulate last tick of the 15-minute round
            save.SwimmingPool.RemainingSeconds = SwimmingPoolService.TickIntervalSeconds;
            Assert.IsTrue(SwimmingPoolService.ApplySwimTick(save, prog, catalog, cult, out var tick));
            Assert.IsTrue(tick.Applied);
            Assert.AreEqual(2000L, tick.ExpGained);
            Assert.Greater(tick.LevelAfter, 1);
            Assert.IsTrue(tick.RoundFinished);
            Assert.AreEqual(0, tick.RemainingSecondsAfter);

            // Standalone: immediately refilled for next round and double drink cleared
            Assert.AreEqual(SwimmingPoolService.RoundDurationSeconds, save.SwimmingPool.RemainingSeconds);
            Assert.IsFalse(save.SwimmingPool.DoubleExpActive);
            Assert.AreEqual(1, save.SwimmingPool.CompletedSessions);
            Assert.AreEqual(SwimmingPoolService.TickIntervalSeconds, save.SwimmingPool.TotalSwimSeconds);

            var sumUp = SwimmingPoolService.BuildSumUpInfo(pet, tick.ExpGained, prog, catalog);
            Assert.IsNotNull(sumUp);
            Assert.AreEqual(pet.Level, sumUp.Level);
            Assert.AreEqual(2000L, sumUp.SessionExpGained);
            Assert.Greater(sumUp.NextLevelNeed, 0L);
        }
    }
}
