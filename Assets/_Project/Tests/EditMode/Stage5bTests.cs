using System;
using System.IO;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using NUnit.Framework;
using static Aoqi.Tests.EditMode.Fixtures;

namespace Aoqi.Tests.EditMode
{
    [TestFixture]
    public sealed class Stage5bTests
    {
        const string Root = "Assets/_Project/";
        static string Config(string file) => File.ReadAllText(Root + "Configs/" + file + ".json");
        static string UI(string name) => File.ReadAllText(Root + "Scripts/Runtime/UI/" + name + ".cs");
        static string Runtime(string rel) => File.ReadAllText(Root + "Scripts/Runtime/" + rel + ".cs");
        static CultivationV1Catalog Data => CultivationV1Catalog.Load(Root + "Configs/cultivation-v1");
        static PetProgressionConfig Levels => PetProgressionService.ParseConfig(Config("pet-progression"));
        static CultivationConfigs Items => CultivationConfigs.Parse(Config("stargod-classic"), Config("cultivation-items"));
        static UnitCatalog CampaignCatalog() => WorldConfigReader.ParseCombinedRoster(
            RosterFile.Read(), Config("world-roster-overlay"), Config("evolution-roster-overlay"));

        static int[] SharedIds(CultivationV1Catalog data, UnitCatalog catalog) =>
            data.Pets.Keys.Where(id => catalog.ContainsKey(id)).OrderBy(id => id).ToArray();

        // Seed whose first BattleRng draw lands below 200, forcing a low-bp Entry potential roll to hit.
        static uint FirstDrawHit()
        {
            for (uint seed = 1; ; seed++)
                if (new BattleRng(seed).NextInt() < 200) return seed;
        }

        [Test]
        public void EscSuppliesGrantAllItemsWithoutPetsOrDamageAndShowRewardModal()
        {
            var save = PlayerSaveProfile.CreateNew(1, "Supply");
            var first = save.OwnedPets.Single();
            int hp = first.CurrentHp;
            long gold = save.Gold, diamonds = save.GetCurrency(CurrencyIds.Diamond);
            var entries = RewardService.TestSupplies(Items);
            Assert.IsTrue(entries.All(r => r.Type != RewardType.Pet && !string.IsNullOrWhiteSpace(r.DisplayName)));
            var result = RewardService.GrantRewards(save, entries);
            Assert.AreEqual(17, result.Granted.Count);
            Assert.AreEqual(gold + 100000, save.Gold);
            Assert.AreEqual(diamonds + 100, save.GetCurrency(CurrencyIds.Diamond));
            foreach (int id in new[] { 228, 5, 6, 7, 586, 90001, 974, 177, 223, 453, 1197, 451, 329, 737, 1098 })
            {
                Assert.AreEqual(id == 1098 ? 100 : 3, save.GetItemCount(id.ToString()));
                const string art = "ExternalData/packs/base/ui/";
                if (Directory.Exists(art))
                    Assert.True(File.Exists($"{art}cultivation_v1/item_{id}.png"), id.ToString());
            }
            Assert.AreEqual(hp, save.OwnedPets.Single().CurrentHp);
            Assert.DoesNotThrow(() => SaveMigrationV1.Migrate(PlayerSaveProfile.FromJson(save.ToJson()), Data));
            string flow = Runtime("Flow/GameFlowManager");
            StringAssert.Contains("GrantRewards(RewardService.TestSupplies(Cultivation))", flow);
            StringAssert.Contains("OnRewardsGranted?.Invoke(result)", flow);
            StringAssert.Contains("OnRewardsGranted += HandleRewardsGranted", UI("MainHudController"));
            StringAssert.Contains("rewardModal.Show(result)", UI("MainHudController"));
            StringAssert.Contains("ComputePageLayout(currentResult.Granted.Count, pageIndex)", UI("RewardModalController"));
            StringAssert.Contains("pager.gameObject.SetActive(layout.PageCount > 1)", UI("RewardModalController"));
            StringAssert.Contains("panelImg.sprite = panelBgSprite", UI("RewardModalController"));
            StringAssert.Contains("ui/cultivation_v1/item_", UI("RewardModalController"));
        }

        [TestCase(1, 0, 1, 0, 1, 1, 0, 600f, 504f)]
        [TestCase(2, 0, 1, 0, 2, 1, 0, 600f, 504f)]
        [TestCase(3, 0, 1, 0, 3, 1, 1, 820f, 504f)]
        [TestCase(4, 0, 1, 0, 4, 1, 1, 820f, 504f)]
        [TestCase(5, 0, 1, 0, 5, 1, 2, 1060f, 504f)]
        [TestCase(6, 0, 1, 0, 6, 1, 2, 1060f, 504f)]
        [TestCase(7, 0, 1, 0, 7, 2, 3, 1060f, 676f)]
        [TestCase(11, 0, 1, 0, 11, 2, 3, 1060f, 676f)]
        [TestCase(12, 0, 1, 0, 12, 2, 3, 1060f, 676f)]
        [TestCase(17, 0, 2, 0, 12, 2, 4, 1060f, 740f)]
        [TestCase(17, 1, 2, 12, 5, 1, 4, 1060f, 740f)]
        [TestCase(25, 8, 3, 24, 1, 1, 4, 1060f, 740f)]
        public void RewardPagesKeepFixedSizesAndClearBakedTitleAndControls(
            int total, int page, int pages, int start, int count, int rows,
            int expectedTier, float expectedWidth, float expectedHeight)
        {
            // EditMode asmdef deliberately has no Runtime reference.
            var pagination = Type.GetType("Aoqi.Runtime.UI.RewardPagination, Aoqi.Runtime", true);
            var layout = pagination.GetMethod("ComputePageLayout").Invoke(null, new object[] { total, page });
            var type = layout.GetType();
            float Size(string key) => (float)type.GetField(key).GetValue(layout);
            int Value(string key) => (int)type.GetField(key).GetValue(layout);
            string Text(string key) => (string)type.GetField(key).GetValue(layout);
            float Position(string key, int i) => (float)type.GetMethod(key).Invoke(layout, new object[] { i });

            Assert.AreEqual(pages, Value("PageCount"));
            Assert.AreEqual(start / 12, Value("PageIndex"));
            Assert.AreEqual(start, Value("Start"));
            Assert.AreEqual(count, Value("Count"));
            Assert.AreEqual(rows, Value("Rows"));
            Assert.AreEqual(expectedTier, Value("TierIndex"));
            Assert.AreEqual(expectedWidth, Size("PanelWidth"));
            Assert.AreEqual(expectedHeight, Size("PanelHeight"));
            Assert.AreEqual(112f, Size("FrameSize"));
            Assert.AreEqual(96f, Size("IconSize"));
            Assert.AreEqual(22f, Size("NameSize"));
            Assert.AreEqual(24f, Size("AmountSize"));
            Assert.AreEqual(150f, Size("CellWidth"));

            const string extBase = "ExternalData/packs/base/";
            if (Directory.Exists(extBase))
                Assert.True(File.Exists(extBase + Text("BgAssetPath")), Text("BgAssetPath"));

            float top = Position("SlotTop", 0);
            float height = Size("FrameSize") + Size("NameGap") + Size("NameHeight");
            float bottom = Position("SlotTop", count - 1) + height;
            Assert.GreaterOrEqual(top - Size("TitleBottom"), 20f);
            Assert.LessOrEqual(bottom, Size("SafeBottom"));
            Assert.LessOrEqual(bottom, Size("CoreBottom") - 16f);
            Assert.AreEqual((Size("SafeTop") + Size("SafeBottom")) / 2f, (top + bottom) / 2f, 0.001f);
            Assert.GreaterOrEqual(Size("ConfirmTop") - bottom, 20f);
            // The hover effect restores a zero offset, even after switching from a paged reward to graduation.
            float confirmCenter = (1f - Size("ConfirmAnchorY")) * expectedHeight;
            float halfButton = Size("ConfirmHeight") / 2f;
            Assert.AreEqual(Size("ConfirmTop"), confirmCenter - halfButton, .001f);
            Assert.Greater(confirmCenter - 1.5f - halfButton * 1.07f, Size("CoreBottom"));
            Assert.Less(confirmCenter + halfButton * 1.07f, expectedHeight);
            if (pages > 1)
            {
                Assert.GreaterOrEqual(Size("PagerTop") - bottom, 20f);
                Assert.LessOrEqual(Size("PagerTop") + Size("PagerHeight"), Size("CoreBottom"));
                Assert.Less(Size("PagerTop") + Size("PagerHeight"), Size("ConfirmTop"));
            }
            for (int i = 0; i < count; i++)
            {
                int inRow = Math.Min(6, count - i / 6 * 6);
                float x = Position("SlotX", i) + Size("PanelWidth") / 2f;
                Assert.AreEqual(Size("PanelWidth") / 2f + (i % 6 - (inRow - 1) / 2f) * 150f, x, 0.001f);
                Assert.GreaterOrEqual(x - 75f, Size("CoreLeft"));
                Assert.LessOrEqual(x + 75f, Size("CoreRight"));
                Assert.AreEqual(Position("SlotTop", i / 6 * 6), Position("SlotTop", i));
                if (i >= 6) Assert.Greater(Position("SlotTop", i), top + height);
            }
        }

        [Test]
        public void LegacyFlatTalentPreservesTotalsAndIsStableByInstance()
        {
            var save = PlayerSaveProfile.CreateNew(1, "Talent");
            var first = save.OwnedPets.Single();
            var second = save.AddPet(first.UnitId, 1);
            CollectionAssert.AreNotEqual(first.TalentValues, second.TalentValues);
            for (int mean = 1; mean <= 62; mean++)
            {
                first.TalentValues = Enumerable.Repeat(mean, 8).ToArray();
                var loaded = PlayerSaveProfile.FromJson(save.ToJson());
                var values = loaded.OwnedPets[0].TalentValues;
                Assert.AreEqual(mean * 8, values.Sum());
                Assert.True(values.All(v => v >= 0 && v <= 62));
                if (mean < 62) Assert.Greater(values.Distinct().Count(), 1);
                if (mean >= 4 && mean <= 58) Assert.AreEqual(8, values.Distinct().Count());
                if (mean >= 4 && mean <= 57)
                    Assert.Greater(values.Select(PetStatCalculator.Stars).Distinct().Count(), 1);
                CollectionAssert.AreEqual(values, PlayerSaveProfile.FromJson(loaded.ToJson()).OwnedPets[0].TalentValues);
            }
        }

        [Test]
        public void ReformTotalsAndHintsUseWarmCrispTypeAndRespectExcludedRows()
        {
            string code = UI("TalentReformPanelController");
            StringAssert.Contains("val.fontSize = 29f", code);
            StringAssert.Contains("val.fontStyle = FontStyles.Normal", code);
            StringAssert.Contains("ApplyCrispStyle(val as TextMeshProUGUI, useBoldFace: true, withOutline: true", code);
            StringAssert.Contains("new Color32(87, 48, 14, 255), outlineWidth: 0.06f, withShadow: false, sharpness: 0.40f", code);
            StringAssert.Contains("NormalValueColor = new(255, 244, 194, 255)", code);
            StringAssert.Contains("ExcludedValueColor = new(226, 197, 160, 255)", code);
            StringAssert.Contains("ui.Values[row].color = excluded ? ExcludedValueColor : NormalValueColor", code);
            StringAssert.Contains("new Vector2(102f, valRt.sizeDelta.y)", code);
            StringAssert.Contains("excluded ? \"不计战力\" : polishing ? \"◆ 打磨\"", code);
            StringAssert.Contains("king && selected.TalentValues[row] >= 62 ? \"已满\" : \"\"", code);
            StringAssert.Contains("polishing ? SelectedRowTint : Color.clear", code);
            string builder = File.ReadAllText(Root + "Scripts/Editor/Phase2WorldPanelBuilder.Stage2B.cs");
            StringAssert.DoesNotContain("outlineWidth = .34f", builder);
            StringAssert.Contains("outlineWidth = 0.06f", builder);
        }

        [Test]
        public void ReformFullRowHoverShowsActualTalentBenefitAndCap()
        {
            string code = UI("TalentReformPanelController");
            StringAssert.Contains("left = 544.65f, right = 1375.355f", code);
            StringAssert.Contains("rt.sizeDelta = new Vector2(right - left, 44f)", code);
            StringAssert.Contains("hitGo.AddComponent<SkillHoverTrigger>()", code);
            StringAssert.Contains("hover.Enter = () => ShowRowTooltip(row)", code);
            StringAssert.Contains("hover.Exit = HideRowTooltip", code);
            StringAssert.Contains("void OnDisable() => HideRowTooltip()", code);
            StringAssert.Contains("card.raycastTarget = false", code);
            StringAssert.Contains("{RowNames[row]} · {val}/62（{snapshot.TalentStars[row]}星）", code);
            StringAssert.Contains("天赋面板加成：+{snapshot.TalentBonus[row]}", code);
            StringAssert.Contains("距单项满值 62 还差 {62 - val}", code);
            StringAssert.Contains("已达单项上限 62", code);
            StringAssert.Contains("该项参与面板属性与总评价，不计入个人战力。", code);
        }

        [Test]
        public void ReformFooterUsesSeparateBoundedColumnsAndNativeStarFrames()
        {
            string code = UI("TalentReformPanelController");
            StringAssert.Contains("FitFooter(ui.Cost, TextAlignmentOptions.Left)", code);
            StringAssert.Contains("FitFooter(ui.Gold, TextAlignmentOptions.Right)", code);
            StringAssert.Contains("text.overflowMode = TextOverflowModes.Ellipsis", code);
            StringAssert.Contains("text.enableAutoSizing = true", code);
            StringAssert.DoesNotContain("本次培养消耗", code);
            StringAssert.Contains("ui/geniusreform/star_{i}.png", code);
            StringAssert.DoesNotContain("StarLowColors", code);
            string layout = Config("talent-reform-layout");
            double Field(string key, string axis)
            {
                string block = layout.Split(new[] { key }, StringSplitOptions.None)[1].Split('}')[0];
                string value = block.Split(new[] { "\"" + axis + "\"" }, StringSplitOptions.None)[1].Split(':')[1].Split(',')[0];
                return double.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
            }
            Assert.LessOrEqual(Field("cost_rect", "x") + Field("cost_rect", "w"), Field("gold_rect", "x") + .001);
            Assert.Greater(Field("gold_rect", "w"), 16 + 14 * (3 + long.MaxValue.ToString().Length * .65));
        }

        [Test]
        public void PotionSelectionWaitsForConfirmationAndKeepsPotentialTab()
        {
            var potion = UI("PetBagPanelController.Potions");
            var bag = UI("PetBagPanelController.Cultivation");
            StringAssert.Contains("PotionIds.Where(id => PotionCount(id) > 0)", potion);
            StringAssert.Contains("potionSlots[i].SetActive(show)", potion);
            StringAssert.Contains("BindDetail(well", potion);
            StringAssert.Contains("ItemDetail(anchor, def)", potion);
            StringAssert.Contains("wellBtn.onClick.AddListener(SelectSlot)", potion);
            StringAssert.Contains("confirmImg.sprite = CultIcon(\"yellow\")", potion);
            StringAssert.Contains("PotentialText(confirmRt, \"确定使用\"", potion);
            Assert.Greater(potion.IndexOf("UseItem(def)", StringComparison.Ordinal),
                potion.IndexOf("potionConfirmBtn.onClick.AddListener", StringComparison.Ordinal));
            StringAssert.DoesNotContain("OptionalLayer.SetActive(false)", bag);
            StringAssert.Contains("ApplyUnifiedDisabledStyle(ExpView.SelectAllBtn)", bag);
            StringAssert.Contains("ApplyUnifiedDisabledStyle(ExpView.ConfirmBtn)", bag);
        }

        // === Deliverable 1: talent reform panel v1 wiring + official art ===
        [Test]
        public void TalentReformPanelUsesV1ServiceAndOfficialArt()
        {
            string code = UI("TalentReformPanelController");
            StringAssert.Contains("PetCultivationServiceV1", code);
            StringAssert.Contains("RollTalentReform(selected)", code);
            StringAssert.DoesNotContain("RollTalentReform(selected, true)", code);
            StringAssert.Contains("V1.Polish(selected, row)", code);
            StringAssert.Contains("V1.ResolveTalent(selected, replace)", code);
            StringAssert.Contains("PendingTalentCandidate", code);
            StringAssert.Contains("RestorePendingRolls", code);
            StringAssert.Contains("03_Modern_Optional", code);
            StringAssert.Contains("ExcludedTalent", code);
            StringAssert.DoesNotContain("Recompose", code);
            StringAssert.DoesNotContain("重塑星能", code);
            StringAssert.Contains("点属性选行，再点极品打磨", code);
            StringAssert.Contains("ShowPower(after.CurrentPower, delta)", code);
            string banner = File.ReadAllText(Root + "Scripts/Runtime/UI/PetPowerBanner.cs");
            string huntLayout = File.ReadAllText(Root + "Scripts/Runtime/UI/StarHuntPanelController.Layout.cs");
            StringAssert.Contains("new PetPowerBanner(ui.Power.transform, cache)", code);
            StringAssert.Contains("new PetPowerBanner(ui.PetPower.transform, cache)", huntLayout);
            StringAssert.Contains("ui/geniusreform/power_banner.png", banner);
            StringAssert.Contains("ui/geniusreform/power_digit_{i}.png", banner);
            StringAssert.Contains("ui/geniusreform/btn_extreme.png", code);
            StringAssert.DoesNotContain("PendingReform", code);
            string pack = File.ReadAllText(".agents/skills/aoqi-asset-pipeline/scripts/pack_genius_reform.py");
            StringAssert.Contains("geniusreform", pack);
            string builder = File.ReadAllText(Root + "Scripts/Editor/Phase2WorldPanelBuilder.Stage2B.cs");
            string prefab = File.ReadAllText(Root + "Prefabs/UI/OfficialTalentReformPanel.prefab");
            foreach (string source in new[] { code, builder, prefab, pack, Config("talent-reform-layout") })
                StringAssert.DoesNotContain("btn_increase_tab", source);
            string ButtonSprite(string name) => prefab.Substring(prefab.IndexOf("m_Name: " + name, StringComparison.Ordinal))
                .Split('\n').First(line => line.Contains("m_Sprite:"));
            StringAssert.Contains("guid:", ButtonSprite("btn_keep_old"));
            Assert.AreEqual(ButtonSprite("btn_keep_old"), ButtonSprite("btn_replace_new"));
            StringAssert.Contains("power_banner", pack);
            StringAssert.Contains("power_digit_", pack);
            StringAssert.Contains("btn_extreme", pack);
            const string art = "ExternalData/packs/base/ui/geniusreform/";
            if (Directory.Exists(art))
            {
                Assert.IsTrue(File.Exists(art + "btn_cultivate.png"));
                Assert.IsTrue(File.Exists(art + "power_banner.png"));
                Assert.AreEqual(10, Enumerable.Range(0, 10).Select(i =>
                    Convert.ToBase64String(File.ReadAllBytes(art + $"power_digit_{i}.png"))).Distinct().Count());
                Assert.IsTrue(File.Exists(art + "btn_keep_old.png"));
                Assert.IsTrue(File.Exists(art + "btn_replace_new.png"));
                Assert.IsTrue(File.Exists(art + "btn_extreme.png"));
                StringAssert.Contains("ui/geniusreform/btn_keep_old.png", code);
                StringAssert.Contains("ui/geniusreform/btn_replace_new.png", code);
                StringAssert.Contains("withOutline: false", code);
                StringAssert.Contains("enableVertexGradient = true", code);
            }
        }

        [Test]
        public void KingTierPolishAndRecomposeStateFlow()
        {
            var data = Data;
            var save = new PlayerSaveProfile { Schema = 2, Gold = 10000000 };
            var svc = new PetCultivationServiceV1(save, data, Levels, Items);
            var pet = svc.AcquirePet(1, PetSourceV1.Gift, 100, new int[8]);
            save.AddItem("737", 1);
            Assert.IsTrue(svc.UseTalentPotion(pet, 737));
            Assert.AreEqual(5, PetStatCalculatorV1.Compute(data, pet).Tier);

            // Verify Tier 4 -> Tier 5 promotion always produces a valid pending candidate without mutating live talents first.
            var tier4Pet = svc.AcquirePet(1, PetSourceV1.Gift, 100, new[] { 45, 45, 45, 45, 45, 45, 45, 45 });
            Assert.AreEqual(4, PetStatCalculatorV1.Compute(data, tier4Pet).Tier);
            bool promotedToKing = false;
            for (int tries = 0; tries < 60 && !promotedToKing; tries++)
            {
                Assert.IsTrue(svc.RollTalentReform(tier4Pet));
                Assert.IsNotNull(tier4Pet.PendingTalentCandidate);
                Assert.AreEqual(4, PetStatCalculatorV1.Compute(data, tier4Pet).Tier);
                int candTier = PetStatCalculatorV1.Tier(tier4Pet.PendingTalentCandidate.Sum());
                promotedToKing = candTier == 5;
                Assert.IsTrue(svc.ResolveTalent(tier4Pet, promotedToKing));
            }
            Assert.IsTrue(promotedToKing, "Tier 4 gold reform must promote to Tier 5 King via pending compare flow.");
            Assert.AreEqual(5, PetStatCalculatorV1.Compute(data, tier4Pet).Tier);

            // King tier: ordinary gold cultivation is blocked, same-tier recompose is allowed.
            Assert.IsFalse(svc.RollTalentReform(pet));
            Assert.IsTrue(svc.RollTalentReform(pet, true));
            int[] candidate = pet.PendingTalentCandidate;
            Assert.IsNotNull(candidate);

            // Pending candidate survives a reload and blocks repeat payment.
            string instanceId = pet.InstanceId;
            save = PlayerSaveProfile.FromJson(save.ToJson());
            svc = new PetCultivationServiceV1(save, data, Levels, Items);
            pet = save.FindPet(instanceId);
            CollectionAssert.AreEqual(candidate, pet.PendingTalentCandidate);
            Assert.IsFalse(svc.RollTalentReform(pet, true));
            Assert.IsFalse(svc.RollTalentReform(pet));
            Assert.IsTrue(svc.ResolveTalent(pet, true));
            Assert.IsNull(pet.PendingTalentCandidate);

            // Targeted polish raises each unfilled row by +1 up to 62, then refuses further polish.
            pet.TalentValues = Enumerable.Repeat(61, 8).ToArray();
            Assert.AreEqual(5, PetStatCalculatorV1.Compute(data, pet).Tier);
            for (int i = 0; i < 8; i++)
            {
                Assert.IsTrue(svc.Polish(pet, i), $"row {i}");
                Assert.AreEqual(62, pet.TalentValues[i]);
                Assert.IsFalse(svc.Polish(pet, i));
            }
            Assert.AreEqual(496, pet.TalentValues.Sum());
            Assert.IsFalse(svc.RollTalentReform(pet));
            Assert.IsTrue(svc.RollTalentReform(pet, true));
        }

        // === Deliverable 2: formation multi-dim bonuses + hero total score consistency ===
        [Test]
        public void PreviewTeamPowerConsistentAcrossTenFormations()
        {
            var data = Data;
            var catalog = CampaignCatalog();
            var v1 = RuleSetFactory.CreateCultivationV1(data);
            var save = new PlayerSaveProfile { Schema = 2, Gold = 10000000 };
            var svc = new PetCultivationServiceV1(save, data, Levels, Items);
            var ids = SharedIds(data, catalog).Take(5).ToArray();
            Assert.AreEqual(5, ids.Length);
            var pets = ids.Select(id => svc.AcquirePet(id, PetSourceV1.Gift, 50, Enumerable.Repeat(20, 8).ToArray())).ToArray();
            Assert.IsTrue(pets.All(p => p != null && p.StorageZone == PetStorageZone.Bag));

            foreach (string fid in new[] { "P", "M", "G", "C", "E", "H", "D", "S", "W", "Q" })
            {
                save.UnlockFormation(fid);
                save.ClearFormationSlots(fid);
                for (int i = 0; i < 5; i++)
                    Assert.IsTrue(save.DeployPetToSlot(pets[i].InstanceId, i, fid), $"{fid} slot {i}");
                var team = BattleSaveBridge.BuildPreviewTeamV1(save, catalog, v1, fid);
                Assert.IsNotNull(team, fid);
                Assert.AreEqual(5, team.Members.Length, fid);
                Assert.AreEqual(FormationSaveData.DefaultFormationLevel, team.FormationLevel, fid);
                Assert.AreEqual(team.Members.Sum(m => m.Power + m.HeroIncrement), team.BasePower, fid);
                Assert.AreEqual(PetStatCalculatorV1.ApplyFormationLevelPower(team.BasePower, team.FormationLevel), team.Power, fid);
                Assert.IsTrue(team.Members.All(m => m.Panel[7] > 0), fid);
                Assert.IsNotEmpty(BattleSaveBridge.FormationBonusText(v1, fid), fid);
            }

            // Per-formation level persistence & exact ×(100 + Lv)/100 scaling (prepares for future Lv.1 upgrade gameplay)
            save.SetFormationLevel("G", 1);
            var reloaded = PlayerSaveProfile.FromJson(save.ToJson());
            Assert.AreEqual(1, reloaded.GetFormationLevel("G"));
            Assert.AreEqual(10, reloaded.GetFormationLevel("P"));
            var gTeam = BattleSaveBridge.BuildPreviewTeamV1(reloaded, catalog, v1, "G");
            Assert.AreEqual(1, gTeam.FormationLevel);
            Assert.AreEqual(PetStatCalculatorV1.ApplyFormationLevelPower(gTeam.BasePower, 1), gTeam.Power);
        }

        [Test]
        public void SandboxPreviewExposesHeroLeaderAndTotal()
        {
            var data = Data;
            var catalog = CampaignCatalog();
            var v1 = RuleSetFactory.CreateCultivationV1(data);
            var ids = SharedIds(data, catalog).Take(5).ToArray();
            var team = BattleSaveBridge.BuildSandboxTeamV1(catalog, v1, "P", ids, 50);
            Assert.IsNotNull(team);
            Assert.AreEqual(5, team.Members.Length);
            Assert.AreEqual(FormationSaveData.DefaultFormationLevel, team.FormationLevel);
            Assert.AreEqual(team.Members.Sum(m => m.Power + m.HeroIncrement), team.BasePower);
            Assert.AreEqual(PetStatCalculatorV1.ApplyFormationLevelPower(team.BasePower, team.FormationLevel), team.Power);
            if (team.HeroId != 0)
            {
                Assert.IsNotNull(team.Leader);
                Assert.Contains(team.Leader, team.Members.Select(m => m.InstanceId).ToArray());
            }
        }

        [Test]
        public void HeroIncrementAddsToPersonalPower()
        {
            var data = Data;
            var hero = data.Heroes.Values.First(h => h.Rules.Length > 0);
            var pet = new OwnedPetInstance
            {
                InstanceId = "h", UnitId = data.Pets.Keys.OrderBy(x => x).First(), Level = 50,
                TalentValues = Enumerable.Repeat(20, 8).ToArray()
            };
            var snap = PetStatCalculatorV1.Compute(data, pet);
            int inc = PetStatCalculatorV1.HeroIncrement(snap, hero.Rules, roundOnce: true);
            Assert.GreaterOrEqual(inc, 0);
            int team = PetStatCalculatorV1.TeamPower(new[] { (snap, hero.Rules) });
            Assert.AreEqual(PetStatCalculatorV1.ApplyFormationLevelPower(snap.CurrentPower + inc, FormationSaveData.DefaultFormationLevel), team);
            Assert.AreEqual(snap.CurrentPower + inc, PetStatCalculatorV1.TeamPower(new[] { (snap, hero.Rules) }, formationLevel: 0));
        }

        // === Deliverable 3: default battle entry runs v1 with potentials, adapts for legacy playback ===
        [Test]
        public void DefaultCampaignEntryRunsV1WithPotentialsAndAdaptsForPlayback()
        {
            var data = Data;
            var catalog = CampaignCatalog();
            var v1 = RuleSetFactory.CreateCultivationV1(data);
            var save = new PlayerSaveProfile { Schema = 2, Gold = 10000000 };
            var svc = new PetCultivationServiceV1(save, data, Levels, Items);
            var shared = SharedIds(data, catalog);
            Assert.GreaterOrEqual(shared.Length, 7);
            // Lead with a pet whose RecPotential is 5 (Entry qi roll, chanceBp 400 at level 1) so the
            // first engine RNG draw is a potential roll that emits PotentialRoll; the rest fill the lineup.
            int lead = shared.First(id => data.Pets[id].RecPotential == 5);
            var aIds = new[] { lead }.Concat(shared.Where(id => id != lead).Take(4)).ToArray();
            var bIds = shared.Where(id => !aIds.Contains(id)).Take(2).ToArray();
            var aPets = aIds.Select(id => svc.AcquirePet(id, PetSourceV1.Gift, 50, Enumerable.Repeat(20, 8).ToArray())).ToArray();
            aPets[0].PotentialLevel = 1;
            var aInst = aPets.Select(p => p.InstanceId).ToArray();

            Assert.IsTrue(BattleSaveBridge.CanRunV1(save, data, catalog, aIds, bIds), "CanRunV1");
            var prep = BattleSaveBridge.BuildCampaignV1(save, catalog, v1, Levels, "P", "P",
                aInst, aIds, bIds, new[] { 50, 50 }, FirstDrawHit());

            Assert.AreEqual("CultivationV1", prep.Carrier.Rules.Version);
            Assert.AreEqual(EventKind.BattleStarted, prep.Events[0].Kind);
            var opening = (Opening)prep.Events[0].Payload;
            Assert.AreEqual(7, opening.Units.Count);
            Assert.AreEqual(EventKind.BattleEnded, prep.Events[prep.Events.Count - 1].Kind);

            // The 36 potentials are active in the authoritative v1 result.
            Assert.IsTrue(prep.Result.Events.Any(e => e.Kind is EventV1.Potential or EventV1.PotentialRoll),
                "potentials active: " + string.Join(",", prep.Result.Events.Select(e => e.Kind).Distinct()));
            Assert.IsTrue(prep.Result.Events.Any(e => e.Kind == EventV1.PotentialRoll && e.PotentialId == 5 && e.Reason == "Entry"),
                "Entry potential 5 rolled");

            // The adapted stream stays consumable by the legacy settlement HP extraction.
            var remaining = BattleSaveBridge.ExtractRemainingHp(prep.Events, aInst);
            Assert.AreEqual(5, remaining.Count);
            Assert.IsTrue(remaining.Values.All(hp => hp >= 0), "hp>=0: " + string.Join(",", remaining.Values));
            CollectionAssert.AreEquivalent(aInst, remaining.Keys);
        }

        [Test]
        public void OldRuleSetsAndTutorialStayOnLegacyPath()
        {
            Assert.IsFalse(BattleSaveBridge.CanRunV1(null, null, null, new[] { 1 }, new[] { 2 }));
            var data = Data;
            var catalog = CampaignCatalog();
            var tutorial = new PlayerSaveProfile { Schema = 2, PrologueStep = PrologueStep.FirstBattleWin };
            Assert.IsFalse(BattleSaveBridge.CanRunV1(tutorial, data, catalog, new[] { 1 }, new[] { 2 }));

            var legacy = CatalogReader.Parse(RosterFile.Read());
            var input = new BattleInput(Team("P", 1004, 1005, 1002, 1003, 1001), Team("P", 1010),
                RuleSetFactory.CreateFiveKingsV1(), legacy, 7);
            var events = new BattleEngine(input).Start();
            Assert.AreEqual(EventKind.BattleStarted, events[0].Kind);
            Assert.IsInstanceOf<Opening>(events[0].Payload);
        }

        // === Serialized wiring of the v1 routes (standalone runner has no Unity native bindings) ===
        [Test]
        public void TacticsFormationAndBattleEntryWireV1()
        {
            string tac = UI("TacticsPanelController");
            StringAssert.Contains("BuildPreviewTeamV1", tac);
            StringAssert.Contains("team.Power", tac);
            StringAssert.Contains("HeroIncrement", tac);
            StringAssert.Contains("个人战力和", tac);
            StringAssert.Contains("英雄技增量", tac);
            StringAssert.Contains("阵容总战力", tac);
            StringAssert.Contains("FormationBonusText", tac);
            StringAssert.Contains("HideLegacyToastBanner", tac);
            StringAssert.Contains("TacticsDragRelay", tac);
            StringAssert.Contains("ShowNotice", tac);
            StringAssert.Contains("tab_boss_on.png", tac);
            StringAssert.Contains("top_tab_boss_on.png", tac);
            StringAssert.Contains("Tab_ArenaTactics", tac);
            StringAssert.Contains("badge_boss_ribbon.png", tac);
            StringAssert.Contains("GetBossBagPets", tac);
            StringAssert.Contains("Btn_SwitchNewVersion", tac);
            StringAssert.DoesNotContain("ShowToast(", tac);
            StringAssert.Contains("03_Modern_Optional", tac);

            string bag = UI("PetBagPanelController");
            StringAssert.Contains("GetBossBagPets", bag);
            StringAssert.Contains("tab_boss_on.png", bag);
            StringAssert.Contains("badge_boss_ribbon.png", bag);

            string wh = UI("PetWarehousePanelController");
            StringAssert.Contains("badge_boss_ribbon.png", wh);
            StringAssert.Contains("BOSS克星专属背包", wh);

            string pres = UI("FormationSetupPresenter");
            StringAssert.Contains("prep.TeamA", pres);
            StringAssert.Contains("prep.TeamB", pres);
            StringAssert.DoesNotContain("BuildSandboxTeamV1", pres);
            StringAssert.Contains("FormationBonusText", pres);
            StringAssert.Contains("HeroIncrement", pres);
            StringAssert.Contains("v1Score", UI("FormationSetupView"));

            string session = Runtime("Session/BattleSession");
            StringAssert.Contains("CanRunV1", session);
            StringAssert.Contains("BuildCampaignV1", session);
            StringAssert.Contains("TryGetPrepared", session);
            string coord = Runtime("BattleAppCoordinator");
            StringAssert.Contains("TryGetPrepared", coord);
            StringAssert.Contains("prep.Events", coord);
            string flow = Runtime("Flow/GameFlowManager");
            StringAssert.Contains("CanRunV1", flow);
            StringAssert.Contains("GrantBattleExp", flow);
        }
    }
}