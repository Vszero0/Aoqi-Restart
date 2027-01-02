using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class ChallengeAndGodElementTests
    {
        const string Root = "Assets/_Project/Configs/";
        static string Config(string file) => File.ReadAllText(Root + file + ".json");
        FiveKingChainConfig cfg;
        UnitCatalog catalog;
        CultivationV1Catalog data;
        BattleRuleSetV1 rules;
        PetProgressionConfig levels;
        CultivationConfigs items;

        [Test]
        public void ClassicPopupsLayout_HasAllOfficialPopupsAndChevronFrames()
        {
            var layout = JObject.Parse(Config("classic-popups-1to1-layout"));
            var popups = layout["popups"];
            foreach (var key in new[] { "pet_get", "pet_egg", "pet_evolve", "pet_hatch", "no_gold", "confirm", "pet_levelup", "pet_gainexp", "use_qty" })
                Assert.IsNotNull(popups[key], key);
            Assert.AreEqual(8, popups["pet_evolve"]["oldStatRects"].Count());
            Assert.AreEqual(8, popups["pet_evolve"]["newStatRects"].Count());
            Assert.AreEqual(8, popups["pet_levelup"]["oldStatRects"].Count());
            Assert.AreEqual(8, popups["pet_levelup"]["newStatRects"].Count());
            CollectionAssert.AreEqual(Enumerable.Range(0, 10).Select(i => $"levelup_bp_{i}.png"),
                popups["pet_levelup"]["bpDigits"].Values<string>());
            CollectionAssert.AreEqual(Enumerable.Range(0, 10).Select(i => $"chevron_{i:D2}.png"),
                layout["chevronFrames"].Values<string>());
        }

        [Test]
        public void EvolutionPanel_UsesFlashAnchorAndRevealsUnderTheSpinningCard()
        {
            var panel = JObject.Parse(Config("classic-popups-1to1-layout"))["popups"]["pet_evolve"];
            var pet = panel["petPortraitRect"];
            var card = panel["spin"];
            double CenterX(JToken rect) => (double)rect["x"] + (double)rect["w"] / 2;
            Assert.AreEqual(CenterX(card), CenterX(pet), 2);

            var spin = (JArray)card["frames"];
            int reveal = (int)panel["revealIndex"];
            Assert.AreEqual(40, spin.Count);
            Assert.AreEqual(25, reveal);
            Assert.AreEqual(JTokenType.Null, spin[0].Type);
            Assert.AreEqual("evolution/spin_26.png", (string)spin[reveal]);
            Assert.AreEqual(JTokenType.Null, spin.Last.Type);
        }

        [TestCase("pet_levelup", "levelup", 240)]
        [TestCase("pet_evolve", "evolution", 260)]
        public void PetGrowthPanels_UseTheirOwnFlashStageAndArrowCycle(string key, string folder, int width)
        {
            var panel = JObject.Parse(Config("classic-popups-1to1-layout"))["popups"][key];
            Assert.AreEqual(width, (int)panel["petPortraitRect"]["w"]);
            Assert.AreEqual(240, (int)panel["petPortraitRect"]["h"]);
            Assert.AreEqual($"{folder}/base.png", (string)panel["bg"]["png"]);
            Assert.AreEqual(25, (int)panel["fps"]);
            CollectionAssert.AreEqual(new[] { 1, 4, 7 }.SelectMany(n => Enumerable.Repeat($"{folder}/arrow_{n}.png", 3)),
                panel["arrows"]["frames"].Values<string>());
        }

        [Test]
        public void FruitBatchPreviewAndFeed_PredictsLevelUpEvolutionAndStopsAtCap()
        {
            var save = new PlayerSaveProfile { Schema = 2 };
            var svc = new PetCultivationServiceV1(save, data, levels, items);
            var pet = svc.AcquirePet(598, PetSourceV1.UniqueFirstClear, 10);
            save.AddItem("6", 30); // 大经验果 (3000 exp each)
            save.AddItem("974", 5); // 十万经验果 (100000 exp each)

            // 1 big fruit at Lv.10: preview matches actual feed
            var pv1 = svc.PreviewFruitBatch(pet, 6, 1);
            Assert.AreEqual(3000, pv1.ExpGain);
            Assert.Greater(pv1.MaxUsefulCount, 1);
            Assert.AreEqual(1, svc.FeedFruitBatch(pet, 6, 1));
            Assert.AreEqual(pv1.TargetLevel, pet.Level);
            Assert.AreEqual(pv1.TargetUnitId, pet.UnitId);

            // Feed 100k fruit to cross Lv.30 -> evolves #598 小不 to #599 不死星
            var pvEvo = svc.PreviewFruitBatch(pet, 974, 1);
            Assert.GreaterOrEqual(pvEvo.TargetLevel, 30);
            Assert.AreEqual(599, pvEvo.TargetUnitId);
            Assert.AreEqual(1, svc.FeedFruitBatch(pet, 974, 1));
            Assert.AreEqual(599, pet.UnitId);
            Assert.AreEqual(pvEvo.TargetLevel, pet.Level);

            // Full-level fruit stops at cap and never wastes extra fruits in batch
            save.AddItem("1197", 3);
            var pvCap = svc.PreviewFruitBatch(pet, 1197, 3);
            Assert.AreEqual(1, pvCap.MaxUsefulCount);
            Assert.AreEqual(100, pvCap.TargetLevel);
            Assert.AreEqual(1, svc.FeedFruitBatch(pet, 1197, 3));
            Assert.AreEqual(100, pet.Level);
            Assert.AreEqual(2, save.GetItemCount("1197"));
        }

        [Test]
        public void FiveKingsMaps_HaveBidirectionalPortalsFromAoqiSquareToAxiuTower()
        {
            var maps = JObject.Parse(Config("world-maps"))["maps"].ToDictionary(m => (string)m["id"]);
            foreach (var id in new[] { "wuwangsquare", "axiutower" })
                Assert.IsTrue((bool)maps[id]["unlocked"], id);
            void Check(string from, string to) =>
                Assert.IsTrue(maps[from]["portals"].Any(p => (string)p["targetMapId"] == to), $"{from} -> {to}");
            Check("aoqi_square", "wuwangsquare");
            Check("wuwangsquare", "aoqi_square");
            Check("wuwangsquare", "axiutower");
            Check("axiutower", "wuwangsquare");
        }

        [Test]
        public void OfficialLoopAssets_XingShenJieJinDiAndAllNewLayoutsAreValid()
        {
            var maps = JObject.Parse(Config("world-maps"))["maps"].ToDictionary(m => (string)m["id"]);
            const string tree = "xingshenjiejindi";
            Assert.True(maps["mijing"]["portals"].Any(p => (string)p["targetMapId"] == tree));
            Assert.True(maps[tree]["portals"].Any(p => (string)p["targetMapId"] == "mijing"));

            static JObject Layout(string name, params string[] nodes)
            {
                var layout = JObject.Parse(Config(name + "-1to1-layout"));
                foreach (string key in nodes)
                    Assert.AreEqual(key + ".png", (string)layout["nodes"][key]?["png"], key);
                return layout;
            }
            Layout("axiuget", "comic2_p1", "comic2_p2", "comic2_p3", "comic2_btn_next", "comic2_btn_prev",
                "comic2_btn_close", "bg_next_task", "btn_next_task_ok");
            var fight = Layout("xiuertest", "bg_fight_prep", "btn_fight_prep_go", "btn_fight_prep_back", "btn_fight_prep_close",
                "btn_fight_prep_upgrade", "fight_grid_bg", "fight_power_bg", "fight_hero_bar_empty", "fight_hero_bar_active",
                "fight_btn_page_l", "fight_btn_page_r", "fight_page_pill",
                "bg_detail", "detail_fg_pet", "detail_skill_normal", "detail_skill_super");
            Assert.IsNull(fight["hintTextRect"], "Custom hintTextRect should be removed from XiuErTest main panel");
            Assert.IsNotNull(fight["xiuerHeartRect"]);
            Assert.IsNotNull(fight["detailAttrRect"]);
            Assert.IsNotNull(fight["detailRoleRect"]);
            Assert.AreEqual(61, fight["detailDemo"]?["frames"]?.Count());
            Assert.AreEqual(9, fight["fightPrepGridCells"]?.Count());
            Assert.AreEqual(9, fight["fightPrepAttackOrderRects"]?.Count());
            Assert.AreEqual(12, fight["fightPrepRosterCells"]?.Count());
            for (int d = 0; d < 10; d++)
            {
                Assert.AreEqual($"fight_fp_digit_{d}.png", (string)fight["fightPrepPowerDigits"][d.ToString()]["png"]);
                Assert.AreEqual($"fight_lv_{d}.png", (string)fight["fightPrepLevelDigits"][d.ToString()]["png"]);
            }
            CollectionAssert.AreEqual(Enumerable.Range(0, 7).Select(i => $"fight_form_{i}.png"),
                fight["fightPrepFormations"].Select(f => (string)f["png"]));
            foreach (string rect in new[] { "fightPrepDescRect", "fightPrepBoardRect", "fightPrepRosterRect", "fightPrepLevelRowRect", "fightPrepPowerRowRect", "fightPrepHeroNameRect", "fightPrepHeroDescRect" })
                Assert.True((int)fight[rect]["w"] > 0 && (int)fight[rect]["h"] > 0, rect);

            Assert.AreEqual("格挡率+20%", BattleSaveBridge.FormationBonusText(rules, "G"));
            Assert.AreEqual("暴击率+20%", BattleSaveBridge.FormationBonusText(rules, "C"));
            Assert.AreEqual("闪避率+15%", BattleSaveBridge.FormationBonusText(rules, "E"));
            Assert.AreEqual("命中率+20%", BattleSaveBridge.FormationBonusText(rules, "H"));
            Assert.AreEqual("物攻+20%", BattleSaveBridge.FormationBonusText(rules, "P"));
            Assert.AreEqual("暴击/闪避+10%", BattleSaveBridge.FormationBonusText(rules, "W"));
            Assert.AreEqual("全属性+5%", BattleSaveBridge.FormationBonusText(rules, "Q"));

            var xiuerNormal = ClassicSkillBook.Describe(catalog[1002], false);
            var xiuerSuper = ClassicSkillBook.Describe(catalog[1002], true);
            Assert.AreEqual("暗刃破袭", xiuerNormal.Name);
            Assert.AreEqual("末日天星落", xiuerSuper.Name);
            StringAssert.DoesNotContain("MVP", xiuerNormal.LoreDescription);
            StringAssert.DoesNotContain("沉睡", xiuerSuper.LoreDescription);

            var game = Layout("littlestrong", "main_bg", "main_btn_enter", "get_bg", "skill_bg", "game_bg",
                "game_start_bg", "game_start_btn_ok", "game_blood_fill", "game_power_fill", "game_power_full",
                "game_use_ult", "res_win_bg", "res_lose_bg", "res_done_bg");
            Assert.AreEqual(6, game["winProgress"].Count());
            Assert.AreEqual(5, game["milestones"].Count());
            for (int i = 0; i < 10; i++)
                Assert.AreEqual($"digit_{i}.png", (string)game["digits"][i.ToString()]["png"]);
            foreach (string actor in new[] { "littlestrong", "monster0", "monster1", "monster2" })
            {
                var clips = game["actors"][actor]["clips"];
                foreach (string key in actor == "littlestrong" ? new[] { "idle", "attack", "hurt", "ult" }
                    : new[] { "walk", "attack", "hurt", "dead" })
                    Assert.True(clips[key]["frames"].Any(), actor + "/" + key);
            }
        }

        [Test]
        public void AxiuGet_OfficialFlow_RequiresOwnedBusixingAndUnlocksViaComic()
        {
            var save = new PlayerSaveProfile { Schema = 2 };
            var pet = save.AddPet(600, 10);
            Assert.True(ChallengeCoreService.HasOwnedBusixing(save));
            save.ReleasePet(pet.InstanceId);
            Assert.False(ChallengeCoreService.TryCompleteAxiuPkComic(save, cfg, out var error));
            Assert.AreEqual("需要背包或仓库中拥有星·不死星！", error);
            Assert.False(ChallengeCoreService.HasClearedAxiuPk(save, cfg));
            pet = save.AddPet(1584, 10);
            save.MovePetToWarehouse(pet.InstanceId);
            foreach (int id in new[] { 1584, 1818, 1819 })
            {
                pet.UnitId = id;
                Assert.True(ChallengeCoreService.HasOwnedBusixing(save));
            }
            Assert.False(ChallengeCoreService.CanClaimAxiu(save, cfg));
            Assert.True(ChallengeCoreService.TryCompleteAxiuPkComic(save, cfg, out error), error);
            Assert.True(ChallengeCoreService.CanClaimAxiu(save, cfg));
        }

        [Test]
        public void LittleStrong_OfficialMilestones_GrantBusixingOnThirdWin()
        {
            var save = new PlayerSaveProfile { Schema = 2 };
            long gold = save.Gold;
            ChallengeCoreService.LittleStrongWinReward Win() =>
                ChallengeCoreService.RecordLittleStrongWin(save, data, levels, items);
            Assert.AreEqual(1, Win().FruitCount);
            Assert.AreEqual(2, Win().FruitCount);
            Assert.False(ChallengeCoreService.HasOwnedBusixing(save));
            var third = Win();
            Assert.True(third.GrantedPet);
            Assert.AreEqual((3, 598, 10), (third.NewWinCount, third.Pet.UnitId, third.Pet.Level));
            CollectionAssert.Contains(save.CollectedUnitIds, 598);
            CollectionAssert.Contains(save.ClaimedRewardFlags, "littlestrong_claim_pet_598");
            Assert.False(ChallengeCoreService.HasOwnedBusixing(save));
            var fourth = Win();
            Assert.AreEqual((2, 100), (fourth.FruitCount, fourth.GoldAmount));
            Assert.False(ChallengeCoreService.HasLittleStrongStarSkill(save));
            Assert.True(Win().UnlockedStarSkill);
            var replayBeforeUnlock = Win();
            Assert.True(replayBeforeUnlock.IsReplayReward);
            Assert.AreEqual((5, 1, 150), (replayBeforeUnlock.NewWinCount, replayBeforeUnlock.FruitCount, replayBeforeUnlock.GoldAmount));
            Assert.False(replayBeforeUnlock.UnlockedStarSkill);
            // Still #598 XiaoBu -> cannot unlock star skill until evolved to #599 BuSiXing at Lv.30!
            Assert.False(ChallengeCoreService.TryUnlockLittleStrongStarSkill(save, data, levels, items, out _, out var err598));
            StringAssert.Contains("30", err598);
            save.SharedExpPool = 10000000;
            var svc = new PetCultivationServiceV1(save, data, levels, items);
            Assert.True(svc.SpendSharedExp(third.Pet, 30));
            Assert.AreEqual(599, third.Pet.UnitId);
            Assert.True(ChallengeCoreService.TryUnlockLittleStrongStarSkill(save, data, levels, items, out var starPet, out var err599), err599);
            Assert.AreEqual(600, starPet.UnitId);
            Assert.True(ChallengeCoreService.HasLittleStrongStarSkill(save));
            Assert.True(ChallengeCoreService.HasOwnedBusixing(save));
            var replayAfterUnlock = Win();
            Assert.True(replayAfterUnlock.IsReplayReward);
            Assert.AreEqual((5, 1, 150), (replayAfterUnlock.NewWinCount, replayAfterUnlock.FruitCount, replayAfterUnlock.GoldAmount));
            Assert.False(replayAfterUnlock.UnlockedStarSkill);
            Assert.False(replayAfterUnlock.GrantedPet);
            Assert.AreEqual(1, save.OwnedPets.Count);
            Assert.AreEqual(7, save.GetItemCount(ChallengeCoreService.LittleStrongBigExpFruitItemId));
            Assert.AreEqual(gold + 400, save.Gold);
        }

        [OneTimeSetUp]
        public void Load()
        {
            cfg = ChallengeCoreService.ParseFiveKingChain(Config("challenges/xiuer-chain"));
            catalog = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(), Config("world-roster-overlay"),
                Config("evolution-roster-overlay"));
            data = CultivationV1Catalog.Load(Root + "cultivation-v1");
            rules = RuleSetFactory.CreateCultivationV1(data);
            levels = PetProgressionService.ParseConfig(Config("pet-progression"));
            items = CultivationConfigs.Parse(Config("stargod-classic"), Config("cultivation-items"));
        }

        [Test]
        public void GodAttributes_25x25MatrixMatchesOfficialRules()
        {
            var legacy = RuleSetFactory.CreateFiveKingsV1();
            int[,] gods =
            {
                { 10000, 15000, 5000, 10000, 10000 },
                { 5000, 10000, 15000, 10000, 10000 },
                { 15000, 5000, 10000, 10000, 10000 },
                { 10000, 10000, 10000, 10000, 15000 },
                { 10000, 10000, 10000, 15000, 10000 }
            };
            for (int a = 0; a < 25; a++)
            for (int b = 0; b < 25; b++)
            {
                if (a < 20 && b < 20) continue; // The two base-era tables have distinct coefficients.
                int expected = a < 20 ? 10000
                    : b < 20 ? 13000 : gods[a - 20, b - 20];
                Assert.AreEqual(expected, legacy.ElementMatrix[a][b]);
                Assert.AreEqual(expected, rules.ElementBp(((Element)a).ToString(), ((Element)b).ToString()));
            }
        }

        [Test]
        public void XiuErChain_AllStagesAndTrialDuelRunInBattleV1()
        {
            var save = new PlayerSaveProfile { Schema = 2 };
            var duel = cfg.AxiuGet;
            var a = duel.TrialTeamA.Single();
            var b = duel.EnemyTeamB.Single();
            ResultV1 Duel() => BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                duel.FormationA, duel.FormationB, null, new[] { a.UnitId }, new[] { b.UnitId },
                new[] { b.Level }, 2013, teamALevels: new[] { a.Level }, isTrialDuel: true).Result;
            var result = Duel();
            CollectionAssert.AreEquivalent(new[] { (511, 60), (600, 50) },
                result.Units.Select(x => (x.Entry.PetId, x.Entry.Level)));
            Assert.AreEqual(Winner.A, result.Outcome.Winner);
            static void SameReplay(ResultV1 first, ResultV1 second)
            {
                static System.Collections.IEnumerable Trace(ResultV1 battle) => battle.Events
                    .Select(e => (e.Kind, e.Source, e.Target, e.Amount, e.After, e.DrawCount));
                CollectionAssert.AreEqual(Trace(first), Trace(second));
            }
            SameReplay(result, Duel());
            var stages = cfg.XiuErTest.Stages;
            Assert.AreEqual(7, stages.Length);
            Assert.True(stages[4].Enemies.Any(x => x.UnitId == 1243 && catalog[x.UnitId].Element == Element.神草));
            var service = new PetCultivationServiceV1(save, data, levels, items);
            var ids = new[] { 1001, 1002, 1003, 1004, 1005 };
            var team = ids.Select(id => service.AcquirePet(id, PetSourceV1.Gift, 100).InstanceId).ToArray();
            foreach (var stage in stages)
            {
                ResultV1 Fight() => BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                    stage.FormationKey, stage.FormationKey, team, ids, stage.Enemies.Select(x => x.UnitId).ToArray(),
                    stage.Enemies.Select(x => x.Level).ToArray(), (uint)(201300 + stage.TabIndex)).Result;
                var fight = Fight();
                Assert.AreEqual(10, fight.Units.Count);
                SameReplay(fight, Fight());
            }
        }

        [Test]
        public void AxiuToXiuEr_ProgressionAndChallengeEvolutionPreserveCultivation()
        {
            var save = new PlayerSaveProfile { Schema = 2, SharedExpPool = 1000000000 };
            save.MarkChallengeCleared(cfg.AxiuGet.NodeId);
            Assert.True(ChallengeCoreService.TryClaimAxiu(save, cfg, data, levels, items, out var pet, out var error), error);
            Assert.AreEqual((511, 30), (pet.UnitId, pet.Level));
            Assert.False(ChallengeCoreService.TryClaimAxiu(save, cfg, data, levels, items, out _, out _));
            var service = new PetCultivationServiceV1(save, data, levels, items);
            Assert.True(service.SpendSharedExp(pet, 100));
            Assert.AreEqual(511, pet.UnitId);
            var star = new StarGodInstance { ConfigId = 7, InstanceId = "star" };
            save.OwnedStarGods.Add(star);
            Assert.True(service.Equip(pet, star, 0));
            pet.PotentialLevel = 3;
            var before = (pet.InstanceId, pet.Level, pet.Exp, pet.PotentialLevel, pet.CultivateCount);
            var talents = pet.TalentValues.ToArray();
            foreach (var stage in cfg.XiuErTest.Stages.Take(3)) save.MarkChallengeCleared(stage.NodeId);
            Assert.False(ChallengeCoreService.HasEarnedXiuErHeart(save, cfg));
            save.MarkChallengeCleared(cfg.XiuErTest.Stages[3].NodeId);
            Assert.True(ChallengeCoreService.HasEarnedXiuErHeart(save, cfg));
            Assert.True(ChallengeCoreService.TryEvolveAxiuToXiuEr(save, cfg, data, levels, items, out var p, out error), error);
            Assert.AreEqual(1002, p.UnitId);
            Assert.AreEqual(before, (p.InstanceId, p.Level, p.Exp, p.PotentialLevel, p.CultivateCount));
            CollectionAssert.AreEqual(talents, p.TalentValues);
            Assert.AreEqual(star.InstanceId, p.EquippedStarGodIds[0]);
            Assert.AreEqual(p.InstanceId, star.EquippedPetInstanceId);
            Assert.True(ChallengeCoreService.HasEvolvedXiuEr(save, cfg));
        }

        [Test]
        public void TempleOfLife_AndAruiPrevolve_LayoutSkillsAndProgressionFlow()
        {
            var maps = JObject.Parse(Config("world-maps"))["maps"].ToDictionary(m => (string)m["id"]);
            Assert.IsTrue((bool)maps["templeoflife"]["unlocked"]);
            Assert.IsTrue(maps["wuwangsquare"]["portals"].Any(p => (string)p["targetMapId"] == "templeoflife"));
            Assert.IsTrue(maps["templeoflife"]["portals"].Any(p => (string)p["targetMapId"] == "wuwangsquare"));

            var layout = JObject.Parse(Config("aruiprevolve-1to1-layout"));
            Assert.AreEqual((1920, 1120), ((int)layout["stageWidth"], (int)layout["stageHeight"]));
            foreach (string key in new[]
            {
                "main_bg", "main_btn_enter", "main_btn_evolve", "main_btn_close", "get_bg", "get_btn_ok",
                "game_bg", "game_hud", "game_btn_close", "game_trees", "rule_bg", "rule_btn_ok", "rule_btn_cancel",
                "tips_exit_bg", "tips_btn_close", "tips_exit_btn_ok", "tips_exit_btn_cancel",
                "tips_result_bg", "tips_result_btn_ok", "life_0", "life_1", "life_empty_ref"
            })
                Assert.IsFalse(string.IsNullOrEmpty((string)layout["nodes"][key]?["png"]), key);
            Assert.AreEqual(4, layout["mainFruitTextRects"].Count());
            Assert.AreEqual(4, layout["mainFruitHitRects"].Count());
            Assert.AreEqual(4, layout["tipsResultTextRects"].Count());
            Assert.AreEqual(10, layout["timeDigits"].Count());
            Assert.AreEqual(3, layout["timeDigitCenters"].Count());
            Assert.AreEqual(10, layout["fruitDigits"].Count());
            Assert.AreEqual(4, layout["fruitDigitSlots"].Count());
            Assert.AreEqual(3, layout["vineX"].Count());
            var expectedActors = new (string key, int frames)[]
            {
                ("player_climb", 8), ("player_jump", 6), ("player_hit", 33), ("player_eat", 8),
                ("item_fruit_0", 1), ("item_fruit_1", 1), ("item_fruit_2", 1), ("item_fruit_3", 1),
                ("item_snail", 1), ("item_bird", 16)
            };
            foreach (var (key, count) in expectedActors)
                Assert.AreEqual(count, layout["actors"][key]["frames"].Count(), key);

            Assert.AreEqual("阿瑞", catalog[856].Name);
            Assert.AreEqual(856, data.Pets[856].OfficialPetId);
            Assert.AreEqual("绿藤拳", ClassicSkillBook.Describe(catalog[856], false).Name);
            Assert.AreEqual("无极叶旋", ClassicSkillBook.Describe(catalog[856], true).Name);

            var save = new PlayerSaveProfile { Schema = 2 };
            // Run 1: partial progress, capped per fruit, no pet granted yet.
            var run1 = ChallengeCoreService.RecordAruiFruitRun(save, new[] { 35, 10, 20, 15 }, data, levels, items);
            Assert.False(run1.GrantedPet);
            Assert.False(run1.IsReplayReward);
            CollectionAssert.AreEqual(new[] { 30, 10, 20, 15 }, run1.TotalFruits);
            Assert.False(ChallengeCoreService.HasCompletedAruiFruits(save));
            Assert.False(ChallengeCoreService.HasClaimedArui(save));

            // Save JSON round-trip preserves partial progress cleanly in ExtData.
            var reloaded = PlayerSaveProfile.FromJson(save.ToJson());
            long startGold = reloaded.Gold;
            CollectionAssert.AreEqual(new[] { 30, 10, 20, 15 }, ChallengeCoreService.GetAruiFruitCounts(reloaded));

            // Run 2: completes all 4 fruits -> grants Lv.10 Arui (#856) once.
            var run2 = ChallengeCoreService.RecordAruiFruitRun(reloaded, new[] { 5, 20, 12, 10 }, data, levels, items);
            Assert.True(run2.GrantedPet);
            Assert.NotNull(run2.Pet);
            Assert.AreEqual((856, 10), (run2.Pet.UnitId, run2.Pet.Level));
            Assert.True(ChallengeCoreService.HasClaimedArui(reloaded));
            CollectionAssert.Contains(reloaded.CollectedUnitIds, 856);
            CollectionAssert.Contains(reloaded.ClearedChallengeIds, ChallengeCoreService.AruiClearedNodeId);
            CollectionAssert.Contains(reloaded.ClaimedRewardFlags, ChallengeCoreService.AruiClaimPetFlag);
            Assert.False(ChallengeCoreService.TryClaimAruiPet(reloaded, data, levels, items, out _, out _));

            // Post-claim replay below threshold (<15) -> no reward, no duplicate pet.
            var replayLow = ChallengeCoreService.RecordAruiFruitRun(reloaded, new[] { 4, 4, 3, 3 }, data, levels, items);
            Assert.False(replayLow.GrantedPet);
            Assert.False(replayLow.IsReplayReward);
            Assert.AreEqual(14, replayLow.RunTotalFruits);
            Assert.AreEqual(0, reloaded.GetItemCount(ChallengeCoreService.LittleStrongBigExpFruitItemId));
            Assert.AreEqual(startGold, reloaded.Gold);

            // Post-claim replay at/above threshold (>=15) -> big exp fruit x1 + gold 150, still only 1 Arui.
            var replayOk = ChallengeCoreService.RecordAruiFruitRun(reloaded, new[] { 4, 4, 4, 3 }, data, levels, items);
            Assert.False(replayOk.GrantedPet);
            Assert.True(replayOk.IsReplayReward);
            Assert.AreEqual((1, 150), (replayOk.ReplayFruitCount, replayOk.ReplayGoldAmount));
            Assert.AreEqual(1, reloaded.OwnedPets.Count);
            Assert.AreEqual(1, reloaded.GetItemCount(ChallengeCoreService.LittleStrongBigExpFruitItemId));
            Assert.AreEqual(startGold + 150, reloaded.Gold);

            // BattleV1 smoke with newly obtained Arui #856.
            var battle = BattleSaveBridge.BuildCampaignV1(reloaded, catalog, rules, levels,
                "G", "G", new[] { run2.Pet.InstanceId }, new[] { 856 }, new[] { 600 }, new[] { 10 }, 20130856).Result;
            Assert.AreEqual(2, battle.Units.Count);
            Assert.True(battle.Units.Any(u => u.Entry.PetId == 856));
        }

        [Test]
        public void LifeKing_ChainTurnRulesFistSkillsAndChoiceEvolution()
        {
            var lk = ChallengeCoreService.ParseLifeKingChain(Config("challenges/lifeking-chain"));
            Assert.AreEqual(1500, lk.TotalComprehendPower);
            Assert.AreEqual(3, lk.Truth1Stages.Length);
            Assert.AreEqual(3, lk.TruthBosses.Length);
            Assert.AreEqual((5, false), (lk.TruthBosses[0].Stage.RoundLimitOverride, lk.TruthBosses[0].Stage.SurviveWinOnRoundLimit));
            Assert.AreEqual((8, true), (lk.TruthBosses[1].Stage.RoundLimitOverride, lk.TruthBosses[1].Stage.SurviveWinOnRoundLimit));

            // Layout integrity
            var layout = JObject.Parse(Config("lifeking-1to1-layout"));
            Assert.AreEqual((1920, 1120), ((int)layout["stageWidth"], (int)layout["stageHeight"]));
            foreach (string key in new[]
            {
                "main_bg", "main_btn_close", "main_btn_evolve", "main_btn_challenge", "main_bar_empty", "main_bar_full",
                "main_btn_comprehend_0", "main_btn_mov_0", "main_sp_fin_0",
                "comp_f1_bg", "comp_f2_bg", "comp_f3_bg", "comp_f4_bg",
                "comp_btn_close_f1", "comp_btn_close_f4", "comp_btn_challenge_f1", "comp_btn_challenge_f2", "comp_btn_challenge_f4",
                "choose_bg", "choose_btn_close", "choose_btn_evolve_1", "choose_btn_evolve_2", "choose_btn_detail_0", "choose_btn_detail_1",
                "other_confirm1_bg", "other_confirm2_bg", "other_nopet_bg", "other_btn_ok", "other_btn_cancel",
                "petinfo_fist_bg", "petinfo_shield_bg", "petinfo_btn_close"
            })
                Assert.IsFalse(string.IsNullOrEmpty((string)layout["nodes"][key]?["png"]), key);
            Assert.AreEqual(10, layout["powerDigits"].Count());
            Assert.AreEqual(5, layout["powerDigitCenters"].Count());

            // 1014 神拳阿瑞斯 skill book & PowerPill + ConvertAttack determinism
            Assert.AreEqual("神拳阿瑞斯", catalog[1014].Name);
            Assert.AreEqual(1014, data.Pets[1014].OfficialPetId);
            Assert.AreEqual("爆裂神拳", ClassicSkillBook.Describe(catalog[1014], false).Name);
            Assert.AreEqual("森罗神裂拳", ClassicSkillBook.Describe(catalog[1014], true).Name);

            var save = new PlayerSaveProfile { Schema = 2, SharedExpPool = 1000000000 };
            var svc = new PetCultivationServiceV1(save, data, levels, items);
            var teamIds = new[] { 1001, 1002, 1003, 1004, 1005 };
            var teamInst = teamIds.Select(id => svc.AcquirePet(id, PetSourceV1.Gift, 100).InstanceId).ToArray();

            static void SameReplay(ResultV1 a, ResultV1 b)
            {
                static System.Collections.IEnumerable Trace(ResultV1 r) =>
                    r.Events.Select(e => (e.Kind, e.Source, e.Target, e.Amount, e.After, e.DrawCount));
                CollectionAssert.AreEqual(Trace(a), Trace(b));
            }

            // All 3 official Truth-1 5v5 formations run deterministically in BattleV1
            foreach (var stage in lk.Truth1Stages)
            {
                ResultV1 Fight() => BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                    "P", stage.FormationKey, teamInst, teamIds,
                    stage.Enemies.Select(x => x.UnitId).ToArray(),
                    stage.Enemies.Select(x => x.Level).ToArray(),
                    (uint)(201310 + stage.TabIndex)).Result;
                var r = Fight();
                Assert.AreEqual(10, r.Units.Count);
                SameReplay(r, Fight());
            }

            // Verify 1014 PowerPill status triggers in round 1 & scales by level; 856 small Arui uses lower Feast scale
            var fistPet = svc.AcquirePet(1014, PetSourceV1.Gift, 100);
            var fistFight = BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                "G", "G", new[] { fistPet.InstanceId }, new[] { 1014 }, new[] { 1004 }, new[] { 100 }, 20131014,
                teamBIsBoss: new[] { true }, teamBBossHpMultiplierBP: new[] { 50000 }).Result;
            Assert.True(fistFight.Events.Any(e => e.Kind == EventV1.Status && e.Status == StatusV1.PowerPill));

            var smallArui = svc.AcquirePet(856, PetSourceV1.Gift, 60);
            var aruiDuel = BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                "G", "G", new[] { smallArui.InstanceId }, new[] { 856 }, new[] { 856 }, new[] { 60 }, 20130856).Result;
            int[] aruiMDef = aruiDuel.Events.Where(e => e.Kind == EventV1.Status && e.Target == "A/" + smallArui.InstanceId &&
                    e.Attribute == Stat.MDefFlat && e.Reason == "apply")
                .Select(e => e.Value).ToArray();
            CollectionAssert.AreEqual(new[] { 300, 600, 750 }, aruiMDef);
            // CultivationV1 10% pierce floor prevents tank-vs-tank/high-def hits from collapsing to 1 damage
            Assert.AreEqual(1000, rules.Rules.PierceFloorBP);
            Assert.AreEqual(120, DamageCalculator.Calculate(rules.Rules, 2000, 5000, 10000, 10000, false, false));
            Assert.AreEqual(1, DamageCalculator.Calculate(RuleSetFactory.CreateFiveKingsV1(), 2000, 5000, 10000, 10000, false, false));
            Assert.AreEqual(1800, DamageCalculator.Calculate(rules.Rules, 5000, 2000, 10000, 10000, false, false));

            // Verify BattleOptionsV1: Truth 2 (5-round timeout = Draw, NOT Win) vs Truth 3 (8-round survive = Winner.A)
            var tankPet = svc.AcquirePet(1004, PetSourceV1.Gift, 100);
            var t2Timeout = BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                "G", "G", new[] { tankPet.InstanceId }, new[] { 1004 }, new[] { 1004 }, new[] { 100 }, 20130002,
                teamBIsBoss: new[] { true }, teamBBossHpMultiplierBP: new[] { 200000 },
                options: new BattleOptionsV1 { RoundLimitOverride = 5, SurviveWinOnRoundLimit = false }).Result;
            Assert.AreEqual((Winner.Draw, EndReason.RoundLimit), (t2Timeout.Outcome.Winner, t2Timeout.Outcome.Reason));

            var t3Survive = BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                "G", "G", new[] { tankPet.InstanceId }, new[] { 1004 }, new[] { 1004 }, new[] { 100 }, 20130003,
                teamBIsBoss: new[] { true }, teamBBossHpMultiplierBP: new[] { 200000 },
                options: new BattleOptionsV1 { RoundLimitOverride = 8, SurviveWinOnRoundLimit = true }).Result;
            Assert.AreEqual((Winner.A, EndReason.RoundLimit), (t3Survive.Outcome.Winner, t3Survive.Outcome.Reason));

            // Full progression state machine (sequential unlock, first-clear gold dedupe, 1500 power, choice evolution)
            var progSave = PlayerSaveProfile.FromJson(new PlayerSaveProfile { Schema = 2 }.ToJson());
            long baseGold = progSave.Gold;
            Assert.True(ChallengeCoreService.IsLifeKingTruthUnlocked(progSave, lk, 1));
            Assert.False(ChallengeCoreService.IsLifeKingTruthUnlocked(progSave, lk, 2));
            Assert.AreEqual(0, ChallengeCoreService.RecordLifeKingVictory(progSave, lk, 1, 0).NewlyClearedTruthId);
            Assert.AreEqual(0, ChallengeCoreService.RecordLifeKingVictory(progSave, lk, 1, 1).NewlyClearedTruthId);
            var t1Clear = ChallengeCoreService.RecordLifeKingVictory(progSave, lk, 1, 2);
            Assert.AreEqual((1, 100, 100), (t1Clear.NewlyClearedTruthId, t1Clear.PowerGained, t1Clear.NewPower));
            Assert.True(ChallengeCoreService.IsLifeKingTruthUnlocked(progSave, lk, 2));
            // Re-clearing stage 0 awards no extra gold or power
            Assert.AreEqual((0, 0), (ChallengeCoreService.RecordLifeKingVictory(progSave, lk, 1, 0).GoldAwarded,
                ChallengeCoreService.RecordLifeKingVictory(progSave, lk, 1, 0).PowerGained));

            Assert.AreEqual((2, 300, 400), (ChallengeCoreService.RecordLifeKingVictory(progSave, lk, 2).NewlyClearedTruthId, 300, ChallengeCoreService.GetLifeKingPower(progSave, lk)));
            Assert.AreEqual((3, 700), (ChallengeCoreService.RecordLifeKingVictory(progSave, lk, 3).NewlyClearedTruthId, ChallengeCoreService.GetLifeKingPower(progSave, lk)));
            var t4Clear = ChallengeCoreService.RecordLifeKingVictory(progSave, lk, 4);
            Assert.AreEqual((4, 800, 1500), (t4Clear.NewlyClearedTruthId, t4Clear.PowerGained, t4Clear.NewPower));
            // Daily duel caps cleanly at 1500
            Assert.AreEqual(0, ChallengeCoreService.RecordLifeKingVictory(progSave, lk, 0).PowerGained);
            Assert.AreEqual(baseGold + 9000, progSave.Gold); // 3*1000 + 1500 + 1500 + 3000

            // Missing Arui 856 blocks evolution cleanly
            Assert.False(ChallengeCoreService.TryEvolveAruiToLifeKing(progSave, lk, 1, data, levels, items, out _, out var noPetErr));
            StringAssert.Contains("阿瑞", noPetErr);

            // Evolve Arui 856 -> 神拳阿瑞斯 (1014) preserving cultivation
            var progSvc = new PetCultivationServiceV1(progSave, data, levels, items);
            var arui = progSvc.AcquirePet(856, PetSourceV1.UniqueFirstClear, 50);
            arui.PotentialLevel = 4;
            var star = new StarGodInstance { ConfigId = 7, InstanceId = "lk_star" };
            progSave.OwnedStarGods.Add(star);
            Assert.True(progSvc.Equip(arui, star, 0));
            var talents = arui.TalentValues.ToArray();

            Assert.True(ChallengeCoreService.TryEvolveAruiToLifeKing(progSave, lk, 1, data, levels, items, out var evolved, out var evoErr), evoErr);
            Assert.AreEqual(1014, evolved.UnitId);
            Assert.AreEqual(arui.InstanceId, evolved.InstanceId);
            Assert.AreEqual((50, 4), (evolved.Level, evolved.PotentialLevel));
            CollectionAssert.AreEqual(talents, evolved.TalentValues);
            Assert.AreEqual(star.InstanceId, evolved.EquippedStarGodIds[0]);
            Assert.True(ChallengeCoreService.HasEvolvedLifeKing(progSave, lk));
            Assert.AreEqual(1, ChallengeCoreService.GetLifeKingEvolveType(progSave));
            // Second evolution blocked
            Assert.False(ChallengeCoreService.TryEvolveAruiToLifeKing(progSave, lk, 2, data, levels, items, out _, out _));

            // Save JSON round-trip preserves power, cleared truths, and evolveType
            var roundTrip = PlayerSaveProfile.FromJson(progSave.ToJson());
            Assert.AreEqual(1500, ChallengeCoreService.GetLifeKingPower(roundTrip, lk));
            Assert.True(ChallengeCoreService.HasEvolvedLifeKing(roundTrip, lk));
            Assert.AreEqual(1, ChallengeCoreService.GetLifeKingEvolveType(roundTrip));

            // Also verify branch 2: Arui 856 -> 神盾阿瑞斯 (1004)
            var shieldSave = new PlayerSaveProfile { Schema = 2 };
            ChallengeCoreService.RecordLifeKingVictory(shieldSave, lk, 1, 0);
            ChallengeCoreService.RecordLifeKingVictory(shieldSave, lk, 1, 1);
            ChallengeCoreService.RecordLifeKingVictory(shieldSave, lk, 1, 2);
            ChallengeCoreService.RecordLifeKingVictory(shieldSave, lk, 2);
            ChallengeCoreService.RecordLifeKingVictory(shieldSave, lk, 3);
            ChallengeCoreService.RecordLifeKingVictory(shieldSave, lk, 4);
            new PetCultivationServiceV1(shieldSave, data, levels, items).AcquirePet(856, PetSourceV1.UniqueFirstClear, 30);
            Assert.True(ChallengeCoreService.TryEvolveAruiToLifeKing(shieldSave, lk, 2, data, levels, items, out var shieldPet, out var sErr), sErr);
            Assert.AreEqual((1004, 2), (shieldPet.UnitId, ChallengeCoreService.GetLifeKingEvolveType(shieldSave)));
        }

        [Test]
        public void DiShiTian_XiaoTianMatch3EvolutionAndStrengthenSkillBonus()
        {
            // 1. Verify bidirectional wuwangsquare <-> dishitianjinhua portals & both 1:1 layout configs
            var maps = JObject.Parse(Config("world-maps"))["maps"].ToDictionary(m => (string)m["id"]);
            Assert.IsTrue((bool)maps["dishitianjinhua"]["unlocked"]);
            Assert.IsTrue(maps["wuwangsquare"]["portals"].Any(p => (string)p["targetMapId"] == "dishitianjinhua"));
            Assert.IsTrue(maps["dishitianjinhua"]["portals"].Any(p => (string)p["targetMapId"] == "wuwangsquare"));

            var gfkLayout = JObject.Parse(Config("getfivekings-1to1-layout"));
            Assert.AreEqual("ui/challenges/getfivekings/", (string)gfkLayout["assetPrefix"]);
            Assert.AreEqual(5, gfkLayout["tiles"].Count());
            foreach (var key in new[] { "start_bg", "start_btn_play", "start_btn_claim", "submit_bg", "game_bg", "game_select" })
                Assert.IsFalse(string.IsNullOrEmpty((string)gfkLayout["nodes"][key]?["png"]), key);

            var dstLayout = JObject.Parse(Config("getdishitian-1to1-layout"));
            Assert.AreEqual("ui/challenges/getdishitian/", (string)dstLayout["assetPrefix"]);
            Assert.AreEqual(12, dstLayout["choosePetBalls"].Count());
            foreach (var key in new[] { "evostart_bg", "evo_bg", "evo_bar_strength", "evo_bar_wisdom", "strstart_bg", "str_bg", "game_bg" })
                Assert.IsFalse(string.IsNullOrEmpty((string)dstLayout["nodes"][key]?["png"]), key);

            // 2. Pet 713 (小天) skill book & GetFiveKings Match-3 claim + replay reward
            Assert.AreEqual("小天", catalog[713].Name);
            Assert.AreEqual(713, data.Pets[713].OfficialPetId);
            Assert.AreEqual("潜能爆发", ClassicSkillBook.Describe(catalog[713], false).Name);

            var save = new PlayerSaveProfile { Schema = 2, SharedExpPool = 1000000000 };
            var run1 = ChallengeCoreService.RecordXiaoTianMatch3Run(save, new[] { 60, 60, 60, 60, 15 });
            Assert.False(run1.ReadyToClaim);
            Assert.False(ChallengeCoreService.TryClaimXiaoTian(save, data, levels, items, out _, out _));

            var run2 = ChallengeCoreService.RecordXiaoTianMatch3Run(save, new[] { 50, 50, 50, 50, 20 });
            Assert.True(run2.ReadyToClaim);
            Assert.True(ChallengeCoreService.TryClaimXiaoTian(save, data, levels, items, out var xt, out var xtErr), xtErr);
            Assert.AreEqual((713, 10), (xt.UnitId, xt.Level));
            Assert.True(ChallengeCoreService.HasClaimedXiaoTian(save));
            Assert.False(ChallengeCoreService.TryClaimXiaoTian(save, data, levels, items, out _, out _));

            // Replay after claiming awards A-class reward when >= 30 cleared
            long goldBefore = save.Gold;
            int fruitBefore = save.GetItemCount(ChallengeCoreService.LittleStrongBigExpFruitItemId);
            var replay = ChallengeCoreService.RecordXiaoTianMatch3Run(save, new[] { 10, 10, 10, 5, 2 });
            Assert.True(replay.IsReplayReward);
            Assert.AreEqual(goldBefore + 150, save.Gold);
            Assert.AreEqual(fruitBefore + 1, save.GetItemCount(ChallengeCoreService.LittleStrongBigExpFruitItemId));

            // 3. Single-player free Strength/Wisdom injection (no level/talent sacrifice, one injection per pet per sphere)
            var svc = new PetCultivationServiceV1(save, data, levels, items);
            var helper1 = svc.AcquirePet(1001, PetSourceV1.Gift, 100);
            var helper2 = svc.AcquirePet(1002, PetSourceV1.Gift, 100);
            helper1.TalentValues = new[] { 31, 31, 31, 31, 31, 31, 31, 31 };
            helper2.TalentValues = new[] { 31, 31, 31, 31, 31, 31, 31, 31 };
            var h1TalentsBefore = helper1.TalentValues.ToArray();

            // Self-injection by XiaoTian blocked
            Assert.False(ChallengeCoreService.TryInjectDiShiTianPower(save, xt.InstanceId, true, out _, out _, out _));
            // Free Strength injection preserves helper1 level
            Assert.True(ChallengeCoreService.TryInjectDiShiTianPower(save, helper1.InstanceId, true, out int g1, out int tot1, out _));
            Assert.AreEqual(100, helper1.Level);
            Assert.AreEqual((300, 300), (g1, tot1));
            // Duplicate Strength injection by same pet blocked
            Assert.False(ChallengeCoreService.TryInjectDiShiTianPower(save, helper1.InstanceId, true, out _, out _, out _));
            Assert.True(ChallengeCoreService.TryInjectDiShiTianPower(save, helper2.InstanceId, true, out _, out int tot2, out _));
            Assert.AreEqual(500, tot2);

            // Free Wisdom injection preserves helper1 talents
            Assert.True(ChallengeCoreService.TryInjectDiShiTianPower(save, helper1.InstanceId, false, out int wg1, out int wtot1, out _));
            CollectionAssert.AreEqual(h1TalentsBefore, helper1.TalentValues);
            Assert.AreEqual((350, 350), (wg1, wtot1));
            Assert.True(ChallengeCoreService.TryInjectDiShiTianPower(save, helper2.InstanceId, false, out _, out int wtot2, out _));
            Assert.AreEqual(500, wtot2);

            // 4. Evolution requires Lv.70+ XiaoTian, then transforms 713 -> 1003 preserving cultivation
            Assert.False(ChallengeCoreService.TryEvolveXiaoTianToDiShiTian(save, data, levels, items, out _, out var lvErr));
            StringAssert.Contains("70", lvErr);
            xt.Level = 70;
            Assert.True(ChallengeCoreService.TryEvolveXiaoTianToDiShiTian(save, data, levels, items, out var dst, out var dstErr), dstErr);
            Assert.AreEqual((1003, 70), (dst.UnitId, dst.Level));
            Assert.True(ChallengeCoreService.HasEvolvedDiShiTian(save));

            // 5. Strengthen flight game, chip injection to Mid(600)/High(1000), and real BattleV1 crit/dodge/damage bonus
            ChallengeCoreService.SelectDiShiTianSkill(save, 1); // 天神幻灭冲 (crit)
            Assert.AreEqual((1500, 0, 0), ChallengeCoreService.GetDiShiTianBattleSkillBonus(save));
            ChallengeCoreService.RecordDiShiTianFlightRun(save, 50, 25, 40); // 100 + 100 + 800 = 1000 insp available
            Assert.True(ChallengeCoreService.TryInjectDiShiTianChips(save, 2, 30, out _, out int insp1, out int oldT1, out int newT1, out _));
            Assert.AreEqual((600, 1, 2), (insp1, oldT1, newT1));
            Assert.AreEqual((3500, 0, 0), ChallengeCoreService.GetDiShiTianBattleSkillBonus(save));
            Assert.True(ChallengeCoreService.TryInjectDiShiTianChips(save, 2, 10, out _, out _, out _, out _, out _));
            Assert.True(ChallengeCoreService.TryInjectDiShiTianChips(save, 1, 25, out _, out _, out _, out _, out _));
            Assert.True(ChallengeCoreService.TryInjectDiShiTianChips(save, 0, 50, out _, out int insp2, out int oldT2, out int newT2, out _));
            Assert.AreEqual((1000, 2, 3), (insp2, oldT2, newT2));
            Assert.AreEqual((6000, 0, 0), ChallengeCoreService.GetDiShiTianBattleSkillBonus(save));

            // Verify real BattleV1 deployment applies DiShiTian's +6000 critBP!
            var prep = BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                "G", "G", new[] { dst.InstanceId }, new[] { 1003 }, new[] { 856 }, new[] { 60 }, 20130714);
            Assert.AreEqual(data.Pets[1003].InnateHiddenBp["crit"] + 6000, prep.TeamA.Members[0].Rates.CritBP);

            // Round-trip save check
            var rt = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(1000, ChallengeCoreService.GetDiShiTianSkillInspiration(rt, 1));
            Assert.AreEqual((6000, 0, 0), ChallengeCoreService.GetDiShiTianBattleSkillBonus(rt));
        }

        [Test]
        public void LongYan_XiaoYanCardFlipAndFourTrialsEvolution()
        {
            var maps = JObject.Parse(Config("world-maps"))["maps"].ToDictionary(m => (string)m["id"]);
            Assert.IsTrue((bool)maps["yanspace"]["unlocked"]);
            CollectionAssert.AreEquivalent(
                new[] { "aoqi_square", "axiutower", "templeoflife", "dishitianjinhua", "yanspace", "annealplatform" },
                maps["wuwangsquare"]["portals"].Select(p => (string)p["targetMapId"]));
            Assert.IsTrue(maps["yanspace"]["portals"].Any(p => (string)p["targetMapId"] == "wuwangsquare"));

            var gxyLayout = JObject.Parse(Config("getxiaoyan-1to1-layout"));
            Assert.AreEqual("ui/challenges/getxiaoyan/", (string)gxyLayout["assetPrefix"]);
            Assert.AreEqual(5, gxyLayout["cardFronts"].Count());
            var xyeLayout = JObject.Parse(Config("xiaoyanevolve-1to1-layout"));
            Assert.AreEqual("ui/challenges/xiaoyanevolve/", (string)xyeLayout["assetPrefix"]);

            var catalog = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(), Config("world-roster-overlay"), Config("evolution-roster-overlay"));
            var data = CultivationV1Catalog.Load("Assets/_Project/Configs/cultivation-v1");
            var rules = RuleSetFactory.CreateCultivationV1(data);
            var levels = PetProgressionService.ParseConfig(Config("pet-progression"));
            var items = CultivationConfigs.Parse(Config("stargod-classic"), Config("cultivation-items"));

            Assert.AreEqual("小炎", catalog[738].Name);
            Assert.AreEqual("火炎爆", ClassicSkillBook.Describe(catalog[738], false).Name);
            Assert.AreEqual("炎灭火舞", ClassicSkillBook.Describe(catalog[738], true).Name);

            // 1. Card-flip fragment collection -> Lv.10 XiaoYan claim -> replay reward
            var save = new PlayerSaveProfile { Schema = 2, Gold = 10000 };
            var run1 = ChallengeCoreService.RecordXiaoYanCardRun(save, new[] { 10, 10, 10, 10, 9 });
            Assert.False(run1.ReadyToClaim);
            Assert.False(ChallengeCoreService.TryClaimXiaoYan(save, data, levels, items, out _, out _));
            var run2 = ChallengeCoreService.RecordXiaoYanCardRun(save, new[] { 0, 0, 0, 0, 1 });
            Assert.True(run2.ReadyToClaim);
            Assert.True(ChallengeCoreService.TryClaimXiaoYan(save, data, levels, items, out var xy, out var err), err);
            Assert.AreEqual((738, 10), (xy.UnitId, xy.Level));
            Assert.True(ChallengeCoreService.HasClaimedXiaoYan(save));
            // Replay >= 8 pairs gives A-class reward
            var rep = ChallengeCoreService.RecordXiaoYanCardRun(save, new[] { 2, 2, 2, 1, 1 });
            Assert.True(rep.IsReplayReward);
            Assert.AreEqual((1, 150), (rep.ReplayFruitCount, rep.ReplayGoldAmount));

            // 2. Four sequential trials + Trial 1 Vigour damage buff in real BattleV1
            Assert.True(ChallengeCoreService.IsXiaoYanTrialUnlocked(save, 0));
            Assert.False(ChallengeCoreService.IsXiaoYanTrialUnlocked(save, 1));
            for (int i = 0; i < 4; i++) ChallengeCoreService.RecordXiaoYanTrialWin(save, 0);
            Assert.True(ChallengeCoreService.IsXiaoYanTrialUnlocked(save, 1));
            ChallengeCoreService.SetXiaoYanTrial1Vigour(save, 300);
            Assert.AreEqual(10000, ChallengeCoreService.GetXiaoYanTrial1VigourBuffBp(save));
            var prepBuff = BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                "P", "P", new[] { xy.InstanceId }, new[] { 738 }, new[] { 738 }, new[] { 10 }, 20130738,
                teamAExtraDamageBp: ChallengeCoreService.GetXiaoYanTrial1VigourBuffBp(save));
            Assert.AreEqual(10000, prepBuff.TeamA.Members[0].DamageBp);

            for (int i = 0; i < 4; i++) ChallengeCoreService.RecordXiaoYanTrialWin(save, 1);
            for (int i = 0; i < 6; i++) ChallengeCoreService.RecordXiaoYanTrialWin(save, 2);
            Assert.True(ChallengeCoreService.IsXiaoYanTrialUnlocked(save, 3));
            Assert.False(ChallengeCoreService.TryEvolveXiaoYanToLongYan(save, data, levels, items, out _, out _));
            ChallengeCoreService.RecordXiaoYanTrialWin(save, 3);
            Assert.True(ChallengeCoreService.AreAllXiaoYanTrialsCleared(save));

            // 3. Evolve 738 -> 1005 (龙炎) preserving cultivation + round-trip save
            xy.Level = 65;
            Assert.True(ChallengeCoreService.TryEvolveXiaoYanToLongYan(save, data, levels, items, out var ly, out var evoErr), evoErr);
            Assert.AreEqual((1005, 65), (ly.UnitId, ly.Level));
            Assert.True(ChallengeCoreService.HasEvolvedLongYan(save));
            var rt = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.True(ChallengeCoreService.HasEvolvedLongYan(rt));
            Assert.True(ChallengeCoreService.AreAllXiaoYanTrialsCleared(rt));
        }

        [TestCase(365, 1013, "undergroundtemple", "wuyuetian")]
        [TestCase(252, 254, "windbellcrossing", "miqilin")]
        public void PartnerGuide_UsesTheSameSceneAndPanelForBothForms(int first, int last, string scene, string activity)
        {
            int index = ChallengeCoreService.XiaoNuoPartnerIndex(first);
            Assert.AreEqual(index, ChallengeCoreService.XiaoNuoPartnerIndex(last));
            Assert.AreEqual(scene, ChallengeCoreService.XiaoNuoPartnerMap(index));
            var maps = WorldConfigReader.ParseMapCatalog(Config("world-maps"));
            Assert.IsTrue(maps.FindById(scene).Unlocked);
            var entry = CollectionService.ParseCatalog(Config("pet-collection-catalog")).Entries.Single(e => e.UnitId == first);
            Assert.AreEqual(activity, entry.TargetId);
            var layout = JObject.Parse(Config(entry.TargetId + "-1to1-layout"));
            Assert.AreEqual($"ui/challenges/{activity}/", (string)layout["assetPrefix"]);
            foreach (var key in new[] { "clean", "start", "close", "progress" })
                Assert.IsNotNull(layout["nodes"][key], key);
        }

        [Test]
        public void WuYueTrial_RequiresKeyUpAndCommitsOnlyOnceOnExitOrTimeout()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", 0, ClassicStarterIds.XiaoBao);
            var first = new WuYueTrial(save, 3);
            Assert.AreEqual(3, first.Letters.Select(x => x.X).Distinct().Count());
            Assert.NotNull(first.KeyDown(first.Letters[0].Key));
            Assert.IsNull(first.KeyDown(first.Letters[1].Key));
            first.SetPaused(true);
            for (int i = 0; i < 100; i++) first.Step();
            Assert.AreEqual(60, first.SecondsLeft);
            Assert.IsNull(first.KeyDown(first.Letters[1].Key));
            Assert.True(first.Finish());
            Assert.False(first.Finish());
            save = PlayerSaveProfile.FromJson(save.ToJson());

            // Playing every wave clears 30 + 40 + 30 targets per full minute.
            for (int round = 0; round < 2; round++)
            {
                var game = new WuYueTrial(save, round);
                for (int i = 0; i < 60 * WuYueTrial.FramesPerSecond && !game.Finished; i++)
                {
                    foreach (var letter in game.Letters)
                    {
                        if (letter.FadeFrames > 0 || game.Finished) continue;
                        Assert.AreSame(letter, game.KeyDown(letter.Key));
                        game.KeyUp();
                    }
                    game.Step();
                }
                Assert.True(game.Finished);
                Assert.AreEqual(round == 1, game.Won);
                Assert.True(game.Finish());
                Assert.AreEqual(round == 0 ? 101 : 200, ChallengeCoreService.WuYueHits(save));
            }
            Assert.True(new WuYueTrial(save, 7).Finished);
            Assert.False(ChallengeCoreService.RecordXiaoNuoPowerLearned(save, 1));
            var svc = new PetCultivationServiceV1(save, data, levels, items);
            var pet = svc.ClaimWuYi();
            Assert.AreEqual(365, pet.UnitId);
            Assert.IsNull(svc.ClaimWuYi());
            Assert.IsNull(ChallengeCoreService.WuYueFollower(save));
            save.Paperdoll.FollowPetInstanceId = pet.InstanceId;
            Assert.AreSame(pet, ChallengeCoreService.WuYueFollower(save));
            Assert.IsNull(svc.CompleteWuYueTraining());
            save.ExtData["wuyuetian_train_hits"] = "200";
            Assert.AreEqual(20, svc.CompleteWuYueTraining().Level);
            Assert.IsNull(svc.CompleteWuYueTraining());
            save.ExtData["wuyuetian_train_hits"] = "200";
            Assert.AreEqual(1013, svc.CompleteWuYueTraining().UnitId);
            pet.StorageZone = PetStorageZone.Released;
            Assert.IsNull(ChallengeCoreService.WuYueFollower(save));
        }

        [Test]
        public void MiQiLinTrial_ProtectsAfterHitsAndNeverCountsFailureOrCancel()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", 0, ClassicStarterIds.XiaoBao);
            var game = new MiQiLinTrial(save, 15, 480);
            void Tick() => game.Step(470, (fruit, fork) => false, fruit => true);
            Tick();
            Tick();
            Assert.AreEqual(2, game.Lives);
            Assert.True(game.Hurt);
            game.SetPaused(true);
            for (int i = 0; i < 48; i++) Tick();
            Assert.True(game.Hurt);
            game.SetPaused(false);
            for (int i = 0; i < 12; i++) Tick();
            Assert.True(game.Protected);
            Assert.False(game.Hurt);
            for (int i = 0; i < 36; i++) Tick();
            Assert.AreEqual(0, game.Lives);
            Assert.False(game.Finish());
            var cancelled = new MiQiLinTrial(save, 17, 480);
            Assert.False(cancelled.Finish());
            var idle = new MiQiLinTrial(save, 18, 480);
            for (int i = 0; i < 60 * MiQiLinTrial.FramesPerSecond; i++)
                idle.Step(470, (fruit, fork) => false, fruit => false);
            Assert.True(idle.Finished);
            Assert.False(idle.Finish());
            Assert.AreEqual(0, ChallengeCoreService.MiQiLinWins(save));
        }

        [Test]
        public void MiQiLinTrial_FourFruitGoalsAndThreeDistinctWins()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", 0, ClassicStarterIds.XiaoBao);
            Assert.AreEqual((7, 7, 8, 2), ChallengeCoreService.MiQiLinTarget(29));
            Assert.AreEqual((9, 8, 10, 3), ChallengeCoreService.MiQiLinTarget(30));
            Assert.AreEqual((7, 11, 12, 3), ChallengeCoreService.MiQiLinTarget(55));
            Assert.AreEqual((8, 10, 10, 4), ChallengeCoreService.MiQiLinTarget(75));
            Assert.AreEqual((12, 12, 14, 4), ChallengeCoreService.MiQiLinTarget(90));
            for (int round = 0; round < 4; round++)
            {
                var game = new MiQiLinTrial(save, round, 480);
                // Supply perfect fork contacts independently of the missing spHitArea artwork.
                int melonHits = 0, splits = 0;
                for (int i = 0; i < 60 * MiQiLinTrial.FramesPerSecond && !game.Finished; i++)
                {
                    game.Aim(480, true);
                    game.Step(470, (fruit, fork) =>
                    {
                        if (fruit.Type == MiQiLinTrial.Kind.Watermelon) melonHits++;
                        if (fruit.Type == MiQiLinTrial.Kind.BigDurian) splits++;
                        return true;
                    }, fruit => false);
                }
                Assert.True(game.Won);
                Assert.GreaterOrEqual(melonHits, 4 * game.Goal.watermelons);
                Assert.GreaterOrEqual(2 * splits, game.Goal.smallDurians);
                Assert.AreEqual(round < 3, game.Finish());
                Assert.False(game.Finish());
                save = PlayerSaveProfile.FromJson(save.ToJson());
            }
            Assert.AreEqual(3, ChallengeCoreService.MiQiLinWins(save));
            Assert.False(ChallengeCoreService.RecordXiaoNuoPowerLearned(save, 2));
            var svc = new PetCultivationServiceV1(save, data, levels, items);
            Assert.AreEqual(1, save.GetItemCount(ChallengeCoreService.MiQiLinEgg));
            Assert.AreEqual(252, svc.HatchMiQiLin().UnitId);
            Assert.AreEqual(0, save.GetItemCount(ChallengeCoreService.MiQiLinEgg));
            Assert.IsNull(svc.HatchMiQiLin());
        }

        [Test]
        public void TrainerTrial_ShopPickupMagicTeamAndWolfAreSeparateSaveBoundaries()
        {
            var save = PlayerSaveProfile.CreateNew(1, "小奥奇", 0, ClassicStarterIds.XiaoBao);
            Assert.AreEqual("trainingcamp", TrainerTrial.Destination(save));
            Assert.True(TrainerTrial.Advance(save, TrainerStep.Swordmaster));
            Assert.AreEqual("practiceroom", TrainerTrial.Destination(save));
            save.AddItem("ball_1", 1);
            Assert.False(TrainerTrial.Purchased(save, "ball_1"));
            Assert.True(TrainerTrial.Advance(save, TrainerStep.Heart));
            Assert.AreEqual("itemshop", TrainerTrial.Destination(save));
            Assert.False(TrainerTrial.Purchased(save, "exp"));
            Assert.False(TrainerTrial.Advance(save, TrainerStep.Shop));
            Assert.True(TrainerTrial.Purchased(save, "ball_1"));
            save = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual("practiceroom", TrainerTrial.Destination(save));
            Assert.False(TrainerTrial.WonBattle(save, TrainerTrial.CaptureBattle, true));
            var svc = new PetCultivationServiceV1(save, data, levels, items);
            Assert.False(TrainerTrial.Equip(save, "ball_2"));
            Assert.True(TrainerTrial.Equip(save, "ball_1"));
            Assert.AreEqual("ball_1", TrainerTrial.Equipped(PlayerSaveProfile.FromJson(save.ToJson())));
            Assert.AreEqual(1, save.GetItemCount("ball_1"));
            var ball = CollectionService.ParseCatalog(Config("pet-collection-catalog")).Balls.Single(b => b.ItemId == "ball_1");
            var attempt = CollectionService.TryCaptureWildPet(save, TrainerTrial.Spark, new BattleCaptureSummary { Victory = true },
                ball, 2u, deferPickup: true, wildLevel: 10);
            Assert.True(attempt.Success);
            Assert.IsNull(TrainerTrial.Equipped(save));
            Assert.AreEqual(TrainerStep.Capture, TrainerTrial.Step(save));
            Assert.True(CollectionService.PickupWildPet(save, attempt));
            Assert.False(CollectionService.PickupWildPet(save, attempt));
            save = PlayerSaveProfile.FromJson(save.ToJson());
            svc = new PetCultivationServiceV1(save, data, levels, items);
            var spark = save.FindPet(attempt.CreatedInstanceId);
            Assert.AreEqual(170, spark.UnitId);
            Assert.AreEqual(TrainerStep.Power, TrainerTrial.Step(save));
            Assert.True(TrainerTrial.Advance(save, TrainerStep.Power));
            Assert.False(TrainerTrial.HitCrystal(save, 2));
            Assert.True(TrainerTrial.HitCrystal(save, 1));
            Assert.True(TrainerTrial.Advance(save, TrainerStep.Wisdom));
            var slots = save.GetFormationSlots();
            for (int i = 0; i < slots.Length; i++) slots[i] = spark.InstanceId;
            Assert.False(TrainerTrial.Advance(save, TrainerStep.Formation));
            for (int i = 1; i < 4; i++) slots[i] = svc.AcquirePet(i, PetSourceV1.Gift, 10).InstanceId;
            Assert.True(TrainerTrial.Advance(save, TrainerStep.Formation));
            Assert.IsNull(svc.ClaimTrainerTiger());
            Assert.False(TrainerTrial.WonBattle(save, TrainerTrial.CaptureBattle, true));
            Assert.False(TrainerTrial.WonBattle(save, TrainerTrial.WolfBattle, false));
            Assert.True(TrainerTrial.WonBattle(save, TrainerTrial.WolfBattle, true));
            save = PlayerSaveProfile.FromJson(save.ToJson());
            svc = new PetCultivationServiceV1(save, data, levels, items);
            var pet = svc.ClaimTrainerTiger();
            Assert.AreEqual((339, 50, "王者无敌"), (pet.UnitId, pet.Level, pet.TalentTier));
            Assert.IsNull(svc.ClaimTrainerTiger());
            Assert.True(TrainerTrial.Advance(save, TrainerStep.Reward));
            Assert.AreEqual("trainingcamp", TrainerTrial.Destination(save));
            Assert.False(ChallengeCoreService.RecordXiaoNuoPowerLearned(save, 3));
            Assert.True(TrainerTrial.Advance(save, TrainerStep.Report));
            Assert.False(TrainerTrial.Advance(save, TrainerStep.Report));
            save = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(TrainerStep.Done, TrainerTrial.Step(save));
            Assert.True(ChallengeCoreService.RecordXiaoNuoPowerLearned(save, 3));
        }

        [Test]
        public void Nuoya_XiaoNuoPartnerComicsAndGiantBossCumulativeHpEvolution()
        {
            var maps = JObject.Parse(Config("world-maps"))["maps"].ToDictionary(m => (string)m["id"]);
            Assert.IsTrue((bool)maps["annealplatform"]["unlocked"]);
            Assert.IsTrue(maps["wuwangsquare"]["portals"].Any(p => (string)p["targetMapId"] == "annealplatform"));
            Assert.IsTrue(maps["annealplatform"]["portals"].Any(p => (string)p["targetMapId"] == "wuwangsquare"));

            var xnLayout = JObject.Parse(Config("xiaonuoget-1to1-layout"));
            Assert.AreEqual("ui/challenges/xiaonuoget/", (string)xnLayout["assetPrefix"]);
            Assert.AreEqual(4, ((JObject)xnLayout["comics"]).Count);
            var ntLayout = JObject.Parse(Config("nuoyatraining-1to1-layout"));
            Assert.AreEqual("ui/challenges/nuoyatraining/", (string)ntLayout["assetPrefix"]);
            Assert.NotNull(ntLayout["nodes"]["main_tips_card"]);

            var catalog = WorldConfigReader.ParseCombinedRoster(RosterFile.Read(), Config("world-roster-overlay"), Config("evolution-roster-overlay"));
            var data = CultivationV1Catalog.Load("Assets/_Project/Configs/cultivation-v1");
            var rules = RuleSetFactory.CreateCultivationV1(data);
            var levels = PetProgressionService.ParseConfig(Config("pet-progression"));
            var items = CultivationConfigs.Parse(Config("stargod-classic"), Config("cultivation-items"));

            Assert.AreEqual("小诺", catalog[495].Name);
            Assert.AreEqual("哆哆咔", catalog[976].Name);
            Assert.AreEqual("翼咔童", catalog[977].Name);
            Assert.AreEqual("武艺", catalog[365].Name);
            Assert.AreEqual("小米淇", catalog[252].Name);
            Assert.AreEqual("米淇淋", catalog[254].Name);
            Assert.AreEqual("泰吉", catalog[337].Name);
            Assert.AreEqual("泰格", catalog[339].Name);
            Assert.AreEqual("流光破晓", ClassicSkillBook.Describe(catalog[495], false).Name);
            Assert.AreEqual("传奇星印", ClassicSkillBook.Describe(catalog[495], true).Name);

            // The first three comics require pets. The fourth checks the swordmaster's quest.
            var save = new PlayerSaveProfile { Schema = 2, Gold = 20000 };
            Assert.False(ChallengeCoreService.RecordXiaoNuoPowerLearned(save, 0));
            Assert.False(ChallengeCoreService.TryClaimXiaoNuo(save, data, levels, items, out _, out _));

            var svc = new PetCultivationServiceV1(save, data, levels, items);
            svc.AcquirePet(976, PetSourceV1.Gift, 12); // 哆哆咔 (勤奋)
            svc.AcquirePet(365, PetSourceV1.Gift, 10); // 武艺 (正义)
            svc.AcquirePet(252, PetSourceV1.Gift, 6);  // 小米淇 (智慧)
            var taiji = svc.AcquirePet(337, PetSourceV1.Gift, 12);
            Assert.False(ChallengeCoreService.RecordXiaoNuoPowerLearned(save, 3), "持有泰吉不能替代剑圣任务");
            taiji.StorageZone = PetStorageZone.Released;
            save.MainQuest.CompletedQuestIds.Add(QuestService.SideQuestKey(148));

            for (int i = 0; i < 4; i++)
            {
                Assert.True(ChallengeCoreService.MeetsXiaoNuoPartnerRequirement(save, i));
                Assert.True(ChallengeCoreService.RecordXiaoNuoPowerLearned(save, i));
            }
            Assert.True(ChallengeCoreService.CanClaimXiaoNuo(save));
            Assert.True(ChallengeCoreService.TryClaimXiaoNuo(save, data, levels, items, out var xn, out var xnErr), xnErr);
            Assert.NotNull(xn);
            Assert.AreEqual((495, 10), (xn.UnitId, xn.Level));
            Assert.True(ChallengeCoreService.HasClaimedXiaoNuo(save));

            // 2. NuoyaTraining 1,250,000 HP GiantBoss real BattleV1 + Bless + cumulative HP + official 15:1 / 15:1 exchange
            Assert.True(ChallengeCoreService.TryUpgradeNuoyaBless(save, out int blv, out _));
            Assert.AreEqual((1, 2000), (blv, ChallengeCoreService.GetNuoyaBlessDamageBp(save)));

            var striker = svc.AcquirePet(1005, PetSourceV1.Gift, 100);
            var fight1 = BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                "P", "M", new[] { striker.InstanceId }, new[] { 1005 }, new[] { 1001 }, new[] { 100 }, 20131228,
                teamBIsBoss: new[] { true }, teamBBossHpMultiplierBP: new[] { 10000 },
                options: new BattleOptionsV1 { RoundLimitOverride = 5 },
                teamAExtraDamageBp: ChallengeCoreService.GetNuoyaBlessDamageBp(save),
                teamBFixedMaxHp: new[] { ChallengeCoreService.NuoyaBossMaxHp },
                teamBInitialHp: new[] { ChallengeCoreService.NuoyaBossMaxHp });
            Assert.AreEqual(1250000, fight1.TeamB.Members[0].Panel[6]);
            Assert.AreEqual(1250000, fight1.TeamB.Members[0].Hp);
            int dealt1 = fight1.Result.Units.Where(u => u.Side == Aoqi.Core.Side.B).Sum(u => System.Math.Max(0, u.Entry.Hp - u.Hp));
            Assert.Greater(dealt1, 0);

            var u1 = ChallengeCoreService.RecordNuoyaTrainingBattle(save, dealt1);
            Assert.AreEqual(1250000 - dealt1, u1.RemainingHp);
            Assert.False(u1.RoundFinished);

            // Second battle starts at exact remaining cumulative HP!
            var fight2 = BattleSaveBridge.BuildCampaignV1(save, catalog, rules, levels,
                "P", "M", new[] { striker.InstanceId }, new[] { 1005 }, new[] { 1001 }, new[] { 100 }, 20131229,
                teamBIsBoss: new[] { true }, teamBBossHpMultiplierBP: new[] { 10000 },
                options: new BattleOptionsV1 { RoundLimitOverride = 3 },
                teamBFixedMaxHp: new[] { ChallengeCoreService.NuoyaBossMaxHp },
                teamBInitialHp: new[] { u1.RemainingHp });
            Assert.AreEqual(1250000, fight2.TeamB.Members[0].Panel[6]);
            Assert.AreEqual(u1.RemainingHp, fight2.TeamB.Members[0].Hp);

            // Full 1.25M kill -> 40 crystals + 1 emblem; official 15 crystals -> 1 emblem; 15 emblems -> Nuoya Heart!
            var uKill = ChallengeCoreService.RecordNuoyaTrainingBattle(save, ChallengeCoreService.NuoyaBossMaxHp);
            Assert.True(uKill.BossDefeated && uKill.RoundFinished);
            var settled = ChallengeCoreService.SettleNuoyaTrainingRound(save);
            Assert.AreEqual((40, 1, true), (settled.CrystalsAwarded, settled.EmblemsAwarded, settled.WasBossDefeated));
            Assert.AreEqual((0, 5), (ChallengeCoreService.GetNuoyaRoundDamage(save), ChallengeCoreService.GetNuoyaRemainingFights(save)));
            // 40 crystals -> exchange 2 emblems (cost 30, 10 left) -> total 3 emblems, still < 15 so evolve fails
            Assert.True(ChallengeCoreService.TryExchangeNuoyaCrystalForEmblem(save, out _));
            Assert.True(ChallengeCoreService.TryExchangeNuoyaCrystalForEmblem(save, out _));
            Assert.False(ChallengeCoreService.TryExchangeNuoyaCrystalForEmblem(save, out _));
            Assert.AreEqual((10, 3), (ChallengeCoreService.GetNuoyaCrystals(save), ChallengeCoreService.GetNuoyaEmblems(save)));
            Assert.False(ChallengeCoreService.TryEvolveXiaoNuoToNuoya(save, data, levels, items, out _, out _));

            // Clear 4 more full rounds (+160 crystals, +4 emblems -> 170 crystals, 7 emblems; exchange 8 more -> 15 emblems)
            for (int r = 0; r < 4; r++)
            {
                ChallengeCoreService.RecordNuoyaTrainingBattle(save, ChallengeCoreService.NuoyaBossMaxHp);
                ChallengeCoreService.SettleNuoyaTrainingRound(save);
            }
            for (int e = 0; e < 8; e++)
                Assert.True(ChallengeCoreService.TryExchangeNuoyaCrystalForEmblem(save, out _));
            Assert.AreEqual(15, ChallengeCoreService.GetNuoyaEmblems(save));

            xn.Level = 72;
            Assert.True(ChallengeCoreService.TryEvolveXiaoNuoToNuoya(save, data, levels, items, out var ny, out var nyErr), nyErr);
            Assert.AreEqual((1001, 72), (ny.UnitId, ny.Level));
            Assert.AreEqual(0, ChallengeCoreService.GetNuoyaEmblems(save));
            Assert.True(ChallengeCoreService.HasEvolvedNuoya(save));

            var rt = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.True(ChallengeCoreService.HasEvolvedNuoya(rt));
            Assert.AreEqual(5, ChallengeCoreService.GetNuoyaFullKills(rt));
        }
    }
}
