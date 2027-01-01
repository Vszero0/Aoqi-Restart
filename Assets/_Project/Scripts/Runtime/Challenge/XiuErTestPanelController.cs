using System;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;
using static Aoqi.Data.ChallengeCoreService;

namespace Aoqi.Runtime.UI
{
    public sealed class XiuErTestPanelController : FiveKingPanel
    {
        protected override string PanelId => "xiuertest";
        public event Action OnSwitchToAxiuGet;
        int selectedTab;
        RectTransform board;
        RectTransform prep, lineup;
        ItemHoverTooltip hoverTooltip;
        FormationPetTooltip petTooltip;
        Sprite[] detailDemoFrames;
        Image detailDemoView;
        float detailDemoTime, detailDemoFps = 24f;
        bool suppressAutoEvolvePrompt;
        BattleRuleSetV1 rules;
        int rosterPage, targetSlot;
        string selectedBagPetId;
        const float PowerAnimDuration = 0.5f;
        FightPowerEffectPlayer prepPowerEft;
        RectTransform prepPowerDigitsRoot;
        TeamV1 prepTeamSnapshot;
        bool prepHasPowerBaseline;
        int prepPowerTarget, prepPowerStart, prepPowerDisplayed;
        float prepPowerAnimElapsed = PowerAnimDuration;
        bool CanEvolve => HasEarnedXiuErHeart(Save, cfg) && !HasEvolvedXiuEr(Save, cfg);
        FormationTrialStageDef Stage => cfg.XiuErTest.Stages[selectedTab];

        protected override void Build(RectTransform modern)
        {
            Art(core, "grid_frame").transform.SetAsFirstSibling();
            Art(core, "btn_fight", Fight);
            Art(core, "btn_bag", hud.OpenPetBag);
            Art(core, "btn_warehouse", hud.OpenPetWarehouse);
            Art(core, "btn_heal", () => Message(flow.HealAllBagPetsFreeAndSave() > 0
                ? "背包精灵已恢复全部体力！" : "背包精灵体力已满。"));
            Art(core, "btn_view_pet", Detail);
            hoverTooltip = new ItemHoverTooltip(core, cache);
            petTooltip = new FormationPetTooltip(core, cache);

            var heartRect = layout["xiuerHeartRect"];
            if (heartRect != null)
            {
                var heartHit = Box(core, "XiuErHeartHit", heartRect);
                Picture(heartHit, null, OnClickHeart).color = Color.clear;
                AttachHover(heartHit, () => ShowHeartTooltip(heartHit));
            }
        }

        void Switch() => OnSwitchToAxiuGet?.Invoke();

        void HideTooltips()
        {
            hoverTooltip?.Hide();
            petTooltip?.Hide();
        }

        protected override void OnOpened()
        {
            HideTooltips();
            if (!suppressAutoEvolvePrompt && CanEvolve && FindEvolvableAxiu(Save, cfg) != null)
                classicPopup.ShowConfirm("已集齐【修尔之心】！\n是否立刻让阿修进化为暗影之王【修尔】？", Evolve);
        }

        protected override void OnDismissed()
        {
            HideTooltips();
            detailDemoView = null;
            prepPowerEft?.Stop();
            prepPowerDigitsRoot = null;
            prepTeamSnapshot = null;
            prepHasPowerBaseline = false;
            prep = null;
            lineup = null;
            targetSlot = -1;
            selectedBagPetId = null;
        }

        public override void Close()
        {
            HideTooltips();
            detailDemoView = null;
            prepPowerEft?.Stop();
            base.Close();
        }

        void OnDestroy()
        {
            prepPowerEft?.Dispose();
            if (detailDemoFrames != null)
            {
                foreach (var s in detailDemoFrames)
                    if (s != null) Destroy(s);
                detailDemoFrames = null;
            }
        }

        void Update()
        {
            if (detailDemoView != null && detailDemoFrames != null && detailDemoFrames.Length > 0)
            {
                detailDemoTime += Time.unscaledDeltaTime * detailDemoFps;
                detailDemoView.sprite = detailDemoFrames[(int)detailDemoTime % detailDemoFrames.Length];
            }
            if (prep != null && prep.gameObject.activeSelf)
            {
                if (prepPowerAnimElapsed < PowerAnimDuration)
                {
                    prepPowerAnimElapsed = Mathf.Min(PowerAnimDuration, prepPowerAnimElapsed + Time.unscaledDeltaTime);
                    int cur = Mathf.RoundToInt(Mathf.Lerp(prepPowerStart, prepPowerTarget, prepPowerAnimElapsed / PowerAnimDuration));
                    if (cur != prepPowerDisplayed)
                    {
                        prepPowerDisplayed = cur;
                        RedrawPrepPowerDigits(cur);
                    }
                }
                prepPowerEft?.Tick(Time.unscaledDeltaTime);
            }
        }

        protected override void Refresh()
        {
            HideTooltips();
            if (board != null)
            {
                board.gameObject.SetActive(false);
                Destroy(board.gameObject);
            }
            board = Full(core, "Formation");
            board.SetSiblingIndex(1);
            foreach (var tab in layout["tabs"])
            {
                int index = (int)tab["index"];
                string state = index == selectedTab ? "on" : "off";
                Picture(Box(board, "Tab" + index, tab[state + "Rect"]), SpriteFor((string)tab[state + "Png"]),
                    () => { selectedTab = index; Refresh(); });
                if (IsTrialStageCleared(Save, cfg, index))
                    Picture(Box(board, "Cleared", layout["succStamps"][index]), SpriteFor("succ_stamp.png"));
            }
            var name = layout["formationNames"][selectedTab];
            Picture(Box(board, "FormationName", name), SpriteFor((string)name["png"]));
            for (int pos = 1; pos <= 9; pos++)
                Cell(pos, Stage.Enemies.FirstOrDefault(x => x.FlashPos == pos));
            Power(ComputeEnemyFormationPower(flow.CultivationV1, Stage));
            int count = GetClearedTrialCount(Save, cfg);
            Label(Box(board, "Count", layout["succCountTextRect"]), count.ToString(), 34);
            if (prep != null && prep.gameObject.activeSelf) RefreshLineup();
        }

        void AttachHover(RectTransform target, Action onEnter)
        {
            var trig = target.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => onEnter());
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => HideTooltips());
            trig.triggers.Add(enter);
            trig.triggers.Add(exit);
        }

        void OnClickHeart()
        {
            hoverTooltip?.Hide();
            if (CanEvolve) { Evolve(); return; }
            if (HasEvolvedXiuEr(Save, cfg))
            {
                Message("阿修已经进化为暗影之王【修尔】啦！");
                return;
            }
            int count = GetClearedTrialCount(Save, cfg);
            Message($"累计使用 {cfg.RequiredTrialClears} 个不同阵型挑战成功，即可获得【修尔之心】！（当前已通过 {count}/{cfg.RequiredTrialClears} 阵）");
        }

        void ShowHeartTooltip(RectTransform anchor)
        {
            if (hoverTooltip == null || Save == null) return;
            int count = GetClearedTrialCount(Save, cfg);
            bool earned = HasEarnedXiuErHeart(Save, cfg);
            bool evolved = HasEvolvedXiuEr(Save, cfg);
            string status = evolved
                ? "状态：已进化为【修尔】"
                : earned ? "状态：已集齐（点击立即进化）" : $"进度：{count}/{cfg.RequiredTrialClears} 阵";
            string desc = evolved
                ? "阿修已使用修尔之心进化为暗影之王【修尔】！"
                : earned
                    ? "已集齐【修尔之心】！点击此处即可让阿修进化为暗影之王【修尔】。"
                    : $"累计使用 {cfg.RequiredTrialClears} 个不同阵型挑战成功，即可获得【修尔之心】，将阿修进化为修尔！";
            hoverTooltip.Show(anchor, "修尔之心", status, desc, 340f);
        }

        void ShowEnemyTooltip(RectTransform anchor, ChallengeUnitSlotDef enemy)
        {
            hoverTooltip?.Hide();
            if (petTooltip == null || !flow.FullUnitCatalog.TryGetValue(enemy.UnitId, out var unit)) return;
            petTooltip.ShowEnemy(anchor, flow.CultivationV1, unit, enemy.Level);
        }

        void ShowOwnedPetTooltip(RectTransform anchor, OwnedPetInstance pet)
        {
            hoverTooltip?.Hide();
            if (petTooltip == null || pet == null || !flow.FullUnitCatalog.TryGetValue(pet.UnitId, out var unit)) return;
            petTooltip.ShowOwned(anchor, flow.CultivationV1, Save, unit, pet);
        }

        void Cell(int pos, ChallengeUnitSlotDef enemy)
        {
            var cell = Box(board, "Cell" + pos, layout["gridCells"][pos - 1]);
            if (enemy == null)
            {
                Picture(cell, SpriteFor("cell_empty.png"));
                return;
            }
            var unit = flow.FullUnitCatalog[enemy.UnitId];
            var cellImg = Picture(cell, SpriteFor("cell_active.png"));
            cellImg.raycastTarget = true;
            AttachHover(cell, () => ShowEnemyTooltip(cell, enemy));
            Picture(CollectionAssetStore.Node(cell, "Avatar", 7, 4, 128, 124),
                cache.GetAvatar(enemy.UnitId)).preserveAspect = true;
            var plate = CollectionAssetStore.Node(cell, "Name", 3, 115, 136, 30);
            Picture(plate, null).color = new Color(.05f, .08f, .16f, .85f);
            Label(plate, $"{unit.Name} Lv.{enemy.Level}", 20);
        }

        void Power(int power)
        {
            var row = layout["powerRowRect"];
            var digits = power.ToString().Select(c => layout["digits"][c.ToString()]).ToArray();
            float overlap = (float)layout["powerDigitOverlapPx"];
            float width = digits.Sum(d => (float)d["w"]) - (digits.Length - 1) * overlap;
            float scale = Mathf.Min(1, (float)row["w"] / width);
            float x = (float)row["x"] + ((float)row["w"] - width * scale) / 2;
            foreach (var digit in digits)
            {
                float w = (float)digit["w"] * scale, h = (float)digit["h"] * scale;
                float y = (float)row["y"] + ((float)row["h"] - h) / 2;
                Picture(CollectionAssetStore.Node(board, "Digit", x, y, w, h), SpriteFor((string)digit["png"]));
                x += w - overlap * scale;
            }
        }

        void Detail()
        {
            HideTooltips();
            var modal = Modal("bg_detail");
            var demo = layout["detailDemo"];
            if (demo != null)
            {
                if (detailDemoFrames == null)
                {
                    var tex = SpriteFor((string)demo["atlas"]).texture;
                    var arr = (JArray)demo["frames"];
                    detailDemoFrames = new Sprite[arr.Count];
                    detailDemoFps = (float)demo["fps"];
                    for (int i = 0; i < arr.Count; i++)
                    {
                        var f = arr[i];
                        var rect = new Rect((int)f["x"], tex.height - (int)f["y"] - (int)f["h"], (int)f["w"], (int)f["h"]);
                        detailDemoFrames[i] = Sprite.Create(tex, rect, Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
                    }
                }
                detailDemoTime = 0f;
                detailDemoView = Picture(Box(modal, "DetailDemo", demo["rect"]), detailDemoFrames[0]);
                detailDemoView.preserveAspect = true;
            }
            if (Nodes["detail_fg_pet"] != null)
                Art(modal, "detail_fg_pet");
            Art(modal, "btn_detail_close", Dismiss);

            var pet = flow.FullUnitCatalog[cfg.EvolvedUnitId];
            var normal = ClassicSkillBook.Describe(pet, false);
            var super = ClassicSkillBook.Describe(pet, true);

            void SkillCard(string nodeKey, string textKey, string kindLabel, Skill skill)
            {
                var cardImg = Art(modal, nodeKey);
                cardImg.raycastTarget = true;
                var cardRt = cardImg.rectTransform;
                var nameBox = Box(modal, textKey, layout["detailTextRects"][textKey]);
                var lbl = Label(nameBox, skill.Name, 26, dark: false);
                lbl.color = Color.white;
                AttachHover(cardRt, () => hoverTooltip?.Show(cardRt, skill.Name, kindLabel, skill.LoreDescription, 380f));
            }
            SkillCard("detail_skill_normal", "normalName", "普攻 · 物攻", normal);
            SkillCard("detail_skill_super", "superName", "超杀技", super);

            if (layout["detailAttrRect"] != null)
            {
                var attrHit = Box(modal, "AttrHover", layout["detailAttrRect"]);
                var img = Picture(attrHit, null);
                img.color = Color.clear;
                img.raycastTarget = true;
                AttachHover(attrHit, () => hoverTooltip?.Show(attrHit, "属性：恶魔系", "初代五王 · 暗影之王",
                    "克制：机械、武、萌\n攻击微弱：龙、超能\n被克制：超能及神属性", 340f));
            }
            if (layout["detailRoleRect"] != null)
            {
                var roleHit = Box(modal, "RoleHover", layout["detailRoleRect"]);
                var img = Picture(roleHit, null);
                img.color = Color.clear;
                img.raycastTarget = true;
                AttachHover(roleHit, () => hoverTooltip?.Show(roleHit, "特长：利爪", "高物攻 · 高速度",
                    "利爪特长精灵拥有出色的物攻与先手速度，擅长快速切入爆发输出。", 340f));
            }
        }

        RectTransform FormationModal(string key)
        {
            var modal = Modal("bg_" + key);
            Picture(Box(modal, "Name", Nodes[key + "_fname_rect"]), SpriteFor($"fname_{selectedTab}.png"));
            return modal;
        }

        void Fight()
        {
            if (CanEvolve)
                classicPopup.ShowConfirm("已获得【修尔之心】！是否先让阿修进化为【修尔】？", Evolve, OpenFightPrepPanel);
            else OpenFightPrepPanel();
        }

        void OpenFightPrepPanel()
        {
            Save.UnlockFormation(Stage.FormationKey);
            prep = Modal("bg_fight_prep");
            Art(prep, "btn_fight_prep_close", Dismiss);
            Art(prep, "btn_fight_prep_back", Dismiss);
            Art(prep, "btn_fight_prep_go", StartChallenge);
            var upgImg = Art(prep, "btn_fight_prep_upgrade", () =>
            {
                Save.SetFormation(Stage.FormationKey);
                flow.SaveActive();
                Dismiss();
                hud.OpenTactics();
            });
            int formLv = Save.GetFormationLevel(Stage.FormationKey);
            AttachHover(upgImg.rectTransform, () =>
            {
                petTooltip?.Hide();
                hoverTooltip?.Show(upgImg.rectTransform, "阵型升级 · 战术面板", $"当前阵型等级：{formLv}级（全员战力 +{formLv}%）",
                    "点击前往战术面板查看全部阵型详情、一键布阵与属性加成。", 360f);
            });

            var emblem = layout["fightPrepFormations"][selectedTab];
            Picture(Box(prep, "Formation", emblem), SpriteFor((string)emblem["png"]));
            RenderFormationLevel(prep, formLv);

            rules ??= RuleSetFactory.CreateCultivationV1(flow.CultivationV1);
            var bonus = BattleSaveBridge.FormationBonusText(rules, Stage.FormationKey);
            var bonusLbl = Label(Box(prep, "Bonus", layout["fightPrepDescRect"]), bonus, 26, true);
            bonusLbl.color = new Color32(153, 51, 0, 255);

            Art(prep, "fight_grid_bg");
            var fpBg = Art(prep, "fight_power_bg");
            fpBg.raycastTarget = true;
            AttachHover(fpBg.rectTransform, () =>
            {
                petTooltip?.Hide();
                string detail = "全员战斗力 = 精灵战斗力 + 英雄技战斗力加成 + 阵型战斗力加成";
                if (prepTeamSnapshot != null)
                {
                    int personal = prepTeamSnapshot.Members.Sum(m => m.Power);
                    int heroInc = prepTeamSnapshot.Members.Sum(m => m.HeroIncrement);
                    int lv = prepTeamSnapshot.FormationLevel;
                    detail = $"精灵个人战力：{personal}\n英雄技战力加成：{heroInc}\n阵型战力加成（{lv}级 +{lv}%）：{prepTeamSnapshot.FormationPowerBonus}\n\n{detail}";
                }
                hoverTooltip?.Show(fpBg.rectTransform, "全员战斗力", $"当前阵容战力：{prepPowerTarget}", detail, 420f);
            });
            prepPowerDigitsRoot = Full(prep, "PrepPowerDigits");
            prepHasPowerBaseline = false;
            prepPowerEft?.Stop();
            rosterPage = 0;
            targetSlot = -1;
            selectedBagPetId = null;
            RefreshLineup();
        }

        void RenderFormationLevel(RectTransform parent, int level)
        {
            var row = layout["fightPrepLevelRowRect"];
            var digitsMap = layout["fightPrepLevelDigits"];
            var suffix = layout["fightPrepLevelSuffix"];
            if (row == null || digitsMap == null || suffix == null) return;
            var digs = level.ToString().Select(c => digitsMap[c.ToString()]).ToArray();
            const float overlap = 4f;
            float totalW = digs.Sum(d => (float)d["w"]) - digs.Length * overlap + (float)suffix["w"];
            float x = (float)row["x"] + ((float)row["w"] - totalW) * 0.5f;
            foreach (var d in digs)
            {
                float w = (float)d["w"], h = (float)d["h"];
                float y = (float)row["y"] + ((float)row["h"] - h) * 0.5f;
                Picture(CollectionAssetStore.Node(parent, "LvDigit", x, y, w, h), SpriteFor((string)d["png"]));
                x += w - overlap;
            }
            float sw = (float)suffix["w"], sh = (float)suffix["h"];
            float sy = (float)row["y"] + ((float)row["h"] - sh) * 0.5f;
            Picture(CollectionAssetStore.Node(parent, "LvSuffix", x, sy, sw, sh), SpriteFor((string)suffix["png"]));
        }

        void UpdatePrepFightPowerDisplay(int power)
        {
            int clamped = Math.Max(0, power);
            if (!prepHasPowerBaseline)
            {
                prepHasPowerBaseline = true;
                prepPowerTarget = prepPowerStart = prepPowerDisplayed = clamped;
                prepPowerAnimElapsed = PowerAnimDuration;
                RedrawPrepPowerDigits(clamped);
                return;
            }
            if (clamped != prepPowerTarget)
            {
                bool isUp = clamped > prepPowerTarget;
                prepPowerStart = prepPowerDisplayed;
                prepPowerTarget = clamped;
                prepPowerAnimElapsed = 0f;
                var row = layout["fightPrepPowerRowRect"];
                if (row != null && prep != null)
                {
                    float rightEdge = ComputePrepPowerRightEdgeX(clamped);
                    float anchorY = (float)row["y"] + (float)row["h"] * 0.5f;
                    prepPowerEft ??= new FightPowerEffectPlayer(cache);
                    prepPowerEft.Play(isUp, prep, rightEdge + 6f, anchorY);
                }
                return;
            }
            if (prepPowerAnimElapsed >= PowerAnimDuration)
                RedrawPrepPowerDigits(prepPowerTarget);
        }

        float ComputePrepPowerRightEdgeX(int value)
        {
            var row = layout["fightPrepPowerRowRect"];
            var digitsMap = layout["fightPrepPowerDigits"];
            if (row == null || digitsMap == null) return 960f;
            var digs = Math.Max(0, value).ToString().Select(c => digitsMap[c.ToString()]).ToArray();
            const float overlap = 12f;
            float totalW = digs.Sum(d => (float)d["w"]) - (digs.Length - 1) * overlap;
            float maxW = (float)row["w"] - 12f;
            float scale = totalW > maxW ? maxW / totalW : 1f;
            return (float)row["x"] + 14f + totalW * scale;
        }

        void RedrawPrepPowerDigits(int value)
        {
            if (prepPowerDigitsRoot == null) return;
            for (int i = prepPowerDigitsRoot.childCount - 1; i >= 0; i--)
                Destroy(prepPowerDigitsRoot.GetChild(i).gameObject);

            var row = layout["fightPrepPowerRowRect"];
            var digitsMap = layout["fightPrepPowerDigits"];
            if (row == null || digitsMap == null) return;
            var digs = Math.Max(0, value).ToString().Select(c => digitsMap[c.ToString()]).ToArray();
            const float overlap = 12f;
            float totalW = digs.Sum(d => (float)d["w"]) - (digs.Length - 1) * overlap;
            float maxW = (float)row["w"] - 12f;
            float scale = totalW > maxW ? maxW / totalW : 1f;
            float x = (float)row["x"] + 14f;
            foreach (var d in digs)
            {
                float w = (float)d["w"] * scale, h = (float)d["h"] * scale;
                float y = (float)row["y"] + ((float)row["h"] - h) * 0.5f;
                Picture(CollectionAssetStore.Node(prepPowerDigitsRoot, "FpDigit", x, y, w, h), SpriteFor((string)d["png"]));
                x += w - overlap * scale;
            }
        }

        void RenderFightPrepHeroBar(RectTransform parent, TeamV1 team)
        {
            HeroSkillV1 hero = null;
            if (team != null && team.HeroId != 0 && flow.CultivationV1 != null)
                flow.CultivationV1.Heroes.TryGetValue(team.HeroId, out hero);

            if (hero == null)
            {
                var emptyImg = Art(parent, "fight_hero_bar_empty");
                emptyImg.raycastTarget = true;
                AttachHover(emptyImg.rectTransform, () =>
                {
                    petTooltip?.Hide();
                    hoverTooltip?.Show(emptyImg.rectTransform, "英雄技", "当前未激活",
                        "上阵拥有英雄技的精灵（如初代五王/英雄职业）即可激活全阵英雄光环加成。", 360f);
                });
                return;
            }

            var barImg = Art(parent, "fight_hero_bar_active");
            barImg.raycastTarget = true;
            var nameLbl = Label(Box(parent, "HeroName", layout["fightPrepHeroNameRect"]), hero.Name, 24, dark: false);
            nameLbl.color = Color.white;
            var descLbl = Label(Box(parent, "HeroDesc", layout["fightPrepHeroDescRect"]), hero.Summary ?? "", 22, dark: false);
            descLbl.color = new Color32(255, 200, 64, 255);
            descLbl.alignment = TextAlignmentOptions.MidlineLeft;

            string leaderName = team.Leader != null ? PetAssetCache.GetPetName(Save.FindPet(team.Leader)) : "英雄队长";
            int heroInc = team.Members.Sum(m => m.HeroIncrement);
            string sub = heroInc > 0 ? $"队长：{leaderName}   战力加成 +{heroInc}" : $"队长：{leaderName}";
            AttachHover(barImg.rectTransform, () =>
            {
                petTooltip?.Hide();
                hoverTooltip?.Show(barImg.rectTransform, $"英雄技 · {hero.Name}", sub, hero.Summary ?? "", 380f);
            });
        }

        void RefreshLineup()
        {
            HideTooltips();
            if (lineup != null)
            {
                lineup.gameObject.SetActive(false);
                Destroy(lineup.gameObject);
            }
            lineup = Full(prep, "Lineup");
            string key = Stage.FormationKey;
            var slots = Save.GetFormationSlots(key);
            var cells = rules.Rules.Formations[key].Cells.ToList();
            var gridCells = (JArray)layout["fightPrepGridCells"];
            var orderRects = (JArray)layout["fightPrepAttackOrderRects"];
            var tileOn = SpriteFor("fight_tile_on.png");
            var tileOff = SpriteFor("fight_tile_off.png");
            var petFrame = SpriteFor("fight_pet_frame.png");
            var fightBadge = SpriteFor("fight_badge_fighting.png");

            // 1. Official 3x3 Tactical Grid (Flash img0..img8: right->left depth, top->bottom row)
            for (int idx = 0; idx < 9; idx++)
            {
                int slot = cells.IndexOf(Aoqi.Core.Grid.Cell(idx % 3, idx / 3));
                var tileBox = Box(lineup, "Tile" + idx, gridCells[idx]);
                if (slot < 0)
                {
                    Picture(tileBox, tileOff);
                    continue;
                }

                var pet = Save.FindPet(slots[slot]);
                var tileImg = Picture(tileBox, tileOn, () => OnClickPrepGridSlot(slot, key));
                if (targetSlot == slot)
                    tileImg.color = new Color32(255, 240, 150, 255);

                if (pet != null)
                {
                    float w = tileBox.sizeDelta.x, h = tileBox.sizeDelta.y;
                    var frameBox = CollectionAssetStore.Node(tileBox, "Frame", 5, 5, w - 10, h - 10);
                    var frameImg = Picture(frameBox, petFrame);
                    if (targetSlot == slot)
                        frameImg.color = new Color32(255, 232, 128, 255);
                    RenderPrepPetVisual(frameBox, pet, levelAtTopLeft: true, deployedBadge: null);
                    AttachHover(tileBox, () => ShowOwnedPetTooltip(tileBox, pet));
                }

                // Official golden circular attack order badge (1..5)
                Picture(Box(lineup, "Order" + slot, orderRects[idx]), SpriteFor($"fight_atk_order_{slot + 1}.png"));
            }

            // 2. Official FightPower & HeroBar (real CultivationV1 team preview)
            TeamV1 team = null;
            if (flow.CultivationV1 != null)
            {
                try { team = BattleSaveBridge.BuildPreviewTeamV1(Save, flow.FullUnitCatalog, rules, key); }
                catch (Exception) { team = null; }
            }
            int totalPower = team?.Power ?? PetStatCalculatorV1.ApplyFormationLevelPower(
                Save.GetDeployedPets(key).Sum(x => PetAssetCache.ComputeCombatPower(x.Pet)), Save.GetFormationLevel(key));
            prepTeamSnapshot = team;
            UpdatePrepFightPowerDisplay(totalPower);
            RenderFightPrepHeroBar(lineup, team);

            // 3. Official Right-Side 3x4 Bag Pet List (12 slots/page) + Official Pagination
            const int pageSize = 12;
            var bag = Save.GetBagPets();
            int last = Mathf.Max(0, (bag.Count - 1) / pageSize);
            rosterPage = Mathf.Clamp(rosterPage, 0, last);
            var pagePets = bag.Skip(rosterPage * pageSize).Take(pageSize).ToList();
            var rosterCells = (JArray)layout["fightPrepRosterCells"];

            for (int i = 0; i < rosterCells.Count; i++)
            {
                var cellBox = Box(lineup, "Roster" + i, rosterCells[i]);
                if (i >= pagePets.Count)
                {
                    Picture(cellBox, petFrame);
                    continue;
                }
                var pet = pagePets[i];
                int deployed = Save.GetDeployedSlotIndex(pet.InstanceId, key);
                var frameImg = Picture(cellBox, petFrame, () => OnClickPrepBagPet(pet, deployed, key));
                if (string.Equals(selectedBagPetId, pet.InstanceId, StringComparison.Ordinal))
                    frameImg.color = new Color32(255, 232, 128, 255);
                RenderPrepPetVisual(cellBox, pet, levelAtTopLeft: false, deployedBadge: deployed >= 0 ? fightBadge : null);
                AttachHover(cellBox, () => ShowOwnedPetTooltip(cellBox, pet));
            }

            var btnL = Art(lineup, "fight_btn_page_l", () =>
            {
                if (rosterPage <= 0) return;
                rosterPage--;
                RefreshLineup();
            });
            btnL.color = rosterPage > 0 ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            btnL.GetComponent<Button>().interactable = rosterPage > 0;

            var btnR = Art(lineup, "fight_btn_page_r", () =>
            {
                if (rosterPage >= last) return;
                rosterPage++;
                RefreshLineup();
            });
            btnR.color = rosterPage < last ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            btnR.GetComponent<Button>().interactable = rosterPage < last;

            var pill = Art(lineup, "fight_page_pill");
            var pageLbl = Label(pill.rectTransform, $"{rosterPage + 1}/{last + 1}", 22, dark: false);
            pageLbl.color = new Color32(255, 248, 224, 255);
            prepPowerDigitsRoot?.SetAsLastSibling();
            prepPowerEft?.BringToFront();
        }

        void OnClickPrepGridSlot(int slot, string key)
        {
            var slots = Save.GetFormationSlots(key);
            bool hasPet = !string.IsNullOrEmpty(slots[slot]);

            if (!string.IsNullOrEmpty(selectedBagPetId))
            {
                Save.DeployPetToSlot(selectedBagPetId, slot, key);
                selectedBagPetId = null;
                targetSlot = -1;
                flow.SaveActive();
                RefreshLineup();
                return;
            }

            if (targetSlot >= 0 && targetSlot != slot)
            {
                bool srcHasPet = !string.IsNullOrEmpty(slots[targetSlot]);
                if (srcHasPet || hasPet)
                {
                    Save.SwapFormationSlots(targetSlot, slot, key);
                    targetSlot = -1;
                    flow.SaveActive();
                    RefreshLineup();
                    return;
                }
            }

            if (targetSlot == slot && hasPet)
            {
                Save.UndeploySlot(slot, key);
                targetSlot = -1;
                flow.SaveActive();
                RefreshLineup();
                return;
            }

            targetSlot = targetSlot == slot ? -1 : slot;
            RefreshLineup();
        }

        void OnClickPrepBagPet(OwnedPetInstance pet, int deployedSlot, string key)
        {
            if (pet.CurrentHp <= 0)
            {
                Message("该精灵体力已耗尽！请先返回主界面点击【补血】或在背包中恢复体力。");
                return;
            }
            var slots = Save.GetFormationSlots(key);
            if (targetSlot >= 0)
            {
                Save.DeployPetToSlot(pet.InstanceId, targetSlot, key);
                targetSlot = -1;
                selectedBagPetId = null;
                flow.SaveActive();
                RefreshLineup();
                return;
            }
            if (deployedSlot >= 0)
            {
                Save.UndeploySlot(deployedSlot, key);
                selectedBagPetId = null;
                flow.SaveActive();
                RefreshLineup();
                return;
            }
            int empty = Array.FindIndex(slots, string.IsNullOrEmpty);
            if (empty >= 0)
            {
                Save.DeployPetToSlot(pet.InstanceId, empty, key);
                selectedBagPetId = null;
                flow.SaveActive();
                RefreshLineup();
                return;
            }
            selectedBagPetId = string.Equals(selectedBagPetId, pet.InstanceId, StringComparison.Ordinal) ? null : pet.InstanceId;
            RefreshLineup();
        }

        void RenderPrepPetVisual(RectTransform frameBox, OwnedPetInstance pet, bool levelAtTopLeft, Sprite deployedBadge)
        {
            float w = frameBox.sizeDelta.x, h = frameBox.sizeDelta.y;
            var av = Picture(CollectionAssetStore.Node(frameBox, "Avatar", 9, 7, w - 18, h - 18), cache.GetAvatar(pet.UnitId));
            av.preserveAspect = true;
            if (pet.CurrentHp <= 0)
                av.color = new Color(0.45f, 0.45f, 0.45f, 1f);

            var lvBox = levelAtTopLeft
                ? CollectionAssetStore.Node(frameBox, "Lv", 8, 5, w - 16, 28)
                : CollectionAssetStore.Node(frameBox, "Lv", 8, h - 33, w - 16, 28);
            var lvLbl = Label(lvBox, $"lv{pet.Level}", 22, dark: false);
            lvLbl.color = Color.white;
            lvLbl.alignment = TextAlignmentOptions.MidlineLeft;

            if (deployedBadge != null)
            {
                var badge = Picture(CollectionAssetStore.Node(frameBox, "Fighting", w - 66, -8, 72, 52), deployedBadge);
                badge.preserveAspect = true;
            }
        }

        void StartChallenge()
        {
            var stage = Stage;
            string key = stage.FormationKey;
            Save.SetFormation(key);
            flow.SaveActive();
            if (!flow.TryValidateActiveFormationForBattle(out string message))
            {
                if (Save.GetDeployedPets(key).Count == 0)
                {
                    var modal = FormationModal("noform");
                    Art(modal, "btn_noform_close", Dismiss);
                    Art(modal, "btn_noform_go", () => { Dismiss(); hud.OpenTactics(); });
                    return;
                }
                GameFlowManager.NotifyQiqi(message);
                Message(message);
                return;
            }
            var enemies = stage.Enemies;
            var request = flow.CreateBattleRequestFromSave(stage.NodeId, stage.Title, Save.CurrentMapId, key,
                Slots(enemies, x => x.UnitId), Slots(enemies, x => x.Level), seed: (uint)(201300 + selectedTab),
                rewardClaimFlagId: "clear_" + stage.NodeId,
                rewardsOnWin: new() { RewardEntry.Currency(CurrencyIds.Gold, stage.FirstClearGold, "金币") });
            request.ChallengeStageIndex = selectedTab;
            if (stage.Kind == ChallengeNodeKind.GiantBoss)
            {
                request.TeamBIsBoss = Slots(enemies, x => x.IsBoss);
                request.TeamBBossHpMultiplierBP = Slots(enemies, x => x.BossHpMultiplierBP);
            }
            Launch(request);
        }

        void Evolve()
        {
            var axiu = FindEvolvableAxiu(Save, cfg);
            if (axiu == null)
            {
                Message("修尔之心已获得！请先领取阿修，再回来进化。\n是否立刻前往【追求更强的阿修】？", Switch);
                return;
            }
            int beforeUnit = axiu.UnitId;
            var before8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, axiu.InstanceId).Final;
            if (!TryEvolveAxiuToXiuEr(Save, cfg, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                out var pet, out var error)) { Message(error); return; }
            flow.SaveActive();
            Refresh();
            var after8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, pet.InstanceId).Final;
            classicPopup.ShowPetEvolution(beforeUnit, pet.UnitId, pet.Level, before8, after8);
        }

        public void ResumeAfterBattle(int stageIndex, bool victory)
        {
            selectedTab = Mathf.Clamp(stageIndex, 0, cfg.XiuErTest.Stages.Length - 1);
            suppressAutoEvolvePrompt = victory;
            try { Open(); }
            finally { suppressAutoEvolvePrompt = false; }
            if (victory) Art(FormationModal("succ"), "btn_succ_ok", () =>
            {
                Dismiss();
                if (CanEvolve)
                    classicPopup.ShowConfirm("恭喜集齐【修尔之心】！\n是否立刻让阿修进化为暗影之王【修尔】？", Evolve);
            });
            else Art(Modal("bg_fail"), "btn_fail_ok", Dismiss);
        }
    }
}
