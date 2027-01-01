using System;
using System.Linq;
using System.Text;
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
        Sprite[] detailDemoFrames;
        Image detailDemoView;
        float detailDemoTime, detailDemoFps = 24f;
        bool suppressAutoEvolvePrompt;
        BattleRuleSetV1 rules;
        int rosterPage, targetSlot;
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

            var heartRect = layout["xiuerHeartRect"];
            if (heartRect != null)
            {
                var heartHit = Box(core, "XiuErHeartHit", heartRect);
                Picture(heartHit, null, OnClickHeart).color = Color.clear;
                AttachHover(heartHit, () => ShowHeartTooltip(heartHit));
            }
        }

        void Switch() => OnSwitchToAxiuGet?.Invoke();

        protected override void OnOpened()
        {
            hoverTooltip?.Hide();
            if (!suppressAutoEvolvePrompt && CanEvolve && FindEvolvableAxiu(Save, cfg) != null)
                classicPopup.ShowConfirm("已集齐【修尔之心】！\n是否立刻让阿修进化为暗影之王【修尔】？", Evolve);
        }

        protected override void OnDismissed()
        {
            hoverTooltip?.Hide();
            detailDemoView = null;
        }

        public override void Close()
        {
            hoverTooltip?.Hide();
            detailDemoView = null;
            base.Close();
        }

        void OnDestroy()
        {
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
        }

        protected override void Refresh()
        {
            hoverTooltip?.Hide();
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
            exit.callback.AddListener(_ => hoverTooltip?.Hide());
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
            if (hoverTooltip == null || !flow.FullUnitCatalog.TryGetValue(enemy.UnitId, out var unit)) return;
            PetSnapshotV1 snap = null;
            if (flow.CultivationV1 != null && flow.CultivationV1.Pets.TryGetValue(enemy.UnitId, out var petDef))
            {
                snap = PetStatCalculatorV1.Compute(flow.CultivationV1, new OwnedPetInstance
                {
                    UnitId = enemy.UnitId,
                    Level = enemy.Level,
                    TalentValues = Enumerable.Repeat(15, 8).ToArray(),
                    BoundPotentialId = petDef.RecPotential
                });
            }
            ShowPetTooltip(anchor, unit, enemy.Level, snap);
        }

        void ShowOwnedPetTooltip(RectTransform anchor, OwnedPetInstance pet)
        {
            if (hoverTooltip == null || pet == null || !flow.FullUnitCatalog.TryGetValue(pet.UnitId, out var unit)) return;
            PetSnapshotV1 snap = flow.CultivationV1 != null && flow.CultivationV1.Pets.ContainsKey(pet.UnitId)
                ? PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, pet.InstanceId)
                : null;
            ShowPetTooltip(anchor, unit, pet.Level, snap);
        }

        void ShowPetTooltip(RectTransform anchor, UnitTemplate unit, int level, PetSnapshotV1 snap)
        {
            var normal = ClassicSkillBook.Describe(unit, false);
            var super = ClassicSkillBook.Describe(unit, true);
            string subtitle = snap != null
                ? $"{unit.Element}系 · {unit.Role}    战斗力 {snap.CurrentPower}"
                : $"{unit.Element}系 · {unit.Role}";

            var sb = new StringBuilder();
            if (snap != null)
            {
                bool magic = unit.Role is Role.魔法 or Role.治疗;
                string atkName = magic ? "魔攻" : "物攻";
                int atkVal = magic ? snap.Final[2] : snap.Final[0];
                sb.AppendLine($"生命 {snap.Final[6]}   {atkName} {atkVal}   超攻 {snap.Final[4]}   速度 {snap.Final[7]}");
            }
            if (ClassicSkillBook.Resolve(unit, false).Technique == Technique.UndyingStar)
                sb.AppendLine($"<color=#FFD781>普攻·{normal.Name}</color>\n<color=#FFD781>被动</color>  {normal.LoreDescription}");
            else
                sb.AppendLine($"<color=#FFD781>普攻·{normal.Name}</color>  {normal.LoreDescription}");
            sb.Append($"<color=#FFD781>超杀·{super.Name}</color>  {super.LoreDescription}");

            hoverTooltip.Show(anchor, $"{unit.Name}  Lv.{level}", subtitle, sb.ToString(), 420f);
        }

        void Link(RectTransform rect, string text, Action click)
        {
            var label = Label(rect, text, 26);
            label.color = new Color32(255, 214, 95, 255);
            label.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = label;
            button.onClick.AddListener(click.Invoke);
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
            hoverTooltip?.Hide();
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
            var emblem = layout["fightPrepFormations"][selectedTab];
            Picture(Box(prep, "Formation", emblem), SpriteFor((string)emblem["png"]));
            rules ??= RuleSetFactory.CreateCultivationV1(flow.CultivationV1);
            var bonus = BattleSaveBridge.FormationBonusText(rules, Stage.FormationKey);
            Label(Box(prep, "Bonus", layout["fightPrepDescRect"]), bonus, 26, true).color =
                new Color32(153, 51, 0, 255);
            rosterPage = 0;
            targetSlot = -1;
            RefreshLineup();
        }

        void RefreshLineup()
        {
            hoverTooltip?.Hide();
            if (lineup != null)
            {
                lineup.gameObject.SetActive(false);
                Destroy(lineup.gameObject);
            }
            lineup = Full(prep, "Lineup");
            var grid = Box(lineup, "Board", layout["fightPrepBoardRect"]);
            var roster = Box(lineup, "Roster", layout["fightPrepRosterRect"]);
            string key = Stage.FormationKey;
            var slots = Save.GetFormationSlots(key);
            var cells = rules.Rules.Formations[key].Cells.ToList();
            for (int i = 0; i < 9; i++)
            {
                // Player faces right, so the rightmost column is depth zero.
                int slot = cells.IndexOf(Aoqi.Core.Grid.Cell(i / 3, 2 - i % 3));
                var rect = Node(grid, "Cell" + i, i % 3 * 190 + 8, i / 3 * 190 + 8, 174, 174);
                if (slot < 0)
                {
                    Picture(rect, SpriteFor("cell_empty.png"));
                    continue;
                }
                var pet = Save.FindPet(slots[slot]);
                Picture(rect, SpriteFor("cell_active.png"), () =>
                {
                    targetSlot = slot;
                    if (Save.UndeploySlot(slot, key)) flow.SaveActive();
                    else RefreshLineup();
                });
                if (pet != null) PetCard(rect, pet, false);
                else Label(rect, targetSlot == slot ? "请选择精灵" : (slot + 1).ToString(), 26);
            }

            const int pageSize = 9;
            var bag = Save.GetBagPets().Where(p => p.CurrentHp > 0).ToList();
            int last = Mathf.Max(0, (bag.Count - 1) / pageSize);
            rosterPage = Mathf.Min(rosterPage, last);
            int index = 0;
            foreach (var pet in bag.Skip(rosterPage * pageSize).Take(pageSize))
            {
                var rect = Node(roster, "Pet" + index, index % 3 * 166 + 5, index / 3 * 164 + 4, 156, 156);
                int deployed = Save.GetDeployedSlotIndex(pet.InstanceId, key);
                Picture(rect, SpriteFor("cell_active.png"), () =>
                {
                    if (targetSlot < 0 && deployed >= 0) Save.UndeploySlot(deployed, key);
                    else
                    {
                        int slot = targetSlot >= 0 ? targetSlot : Array.FindIndex(slots, string.IsNullOrEmpty);
                        if (slot < 0) { Message("阵型已满，点击阵中精灵即可下阵并更换。"); return; }
                        Save.DeployPetToSlot(pet.InstanceId, slot, key);
                    }
                    targetSlot = -1;
                    flow.SaveActive();
                });
                PetCard(rect, pet, deployed >= 0);
                index++;
            }
            if (rosterPage > 0)
                Link(Node(roster, "Prev", 0, 500, 110, 48), "上一页", () => { rosterPage--; RefreshLineup(); });
            if (rosterPage < last)
                Link(Node(roster, "Next", 388, 500, 110, 48), "下一页", () => { rosterPage++; RefreshLineup(); });
            Link(Node(roster, "Tactics", 120, 500, 258, 48), "打开战术面板", () =>
            {
                Save.SetFormation(key);
                flow.SaveActive();
                Dismiss();
                hud.OpenTactics();
            });
        }

        void PetCard(RectTransform rect, OwnedPetInstance pet, bool deployed)
        {
            float w = rect.sizeDelta.x;
            Picture(Node(rect, "Avatar", 6, 4, w - 12, w - 36), cache.GetAvatar(pet.UnitId)).preserveAspect = true;
            Label(Node(rect, "Name", 4, w - 36, w - 8, 32), $"{PetAssetCache.GetPetName(pet)} Lv.{pet.Level}", 21);
            if (deployed || pet.CurrentHp == 0)
                Label(Node(rect, "Status", 0, 0, w, 34), deployed ? "已上阵" : "体力耗尽", 22).color = Color.yellow;
            AttachHover(rect, () => ShowOwnedPetTooltip(rect, pet));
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
