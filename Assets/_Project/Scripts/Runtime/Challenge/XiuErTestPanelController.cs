using System;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using UnityEngine;
using static Aoqi.Data.ChallengeCoreService;

namespace Aoqi.Runtime.UI
{
    public sealed class XiuErTestPanelController : FiveKingPanel
    {
        protected override string PanelId => "xiuertest";
        public event Action OnSwitchToAxiuGet;
        int selectedTab;
        RectTransform board;
        FormationTrialStageDef Stage => cfg.XiuErTest.Stages[selectedTab];

        protected override void Build(RectTransform modern)
        {
            Art(core, "grid_frame").transform.SetAsFirstSibling();
            Art(core, "btn_fight", Fight);
            Art(core, "btn_bag", hud.OpenPetBag);
            Art(core, "btn_warehouse", hud.OpenPetWarehouse);
            Art(core, "btn_heal", () => Notice(flow.HealAllBagPetsFreeAndSave() > 0
                ? "背包精灵已恢复全部体力！" : "背包精灵体力已满。"));
            Art(core, "btn_view_pet", Detail);
            Art(modern, "btn_buy_opt").gameObject.SetActive(false);
            Pill(modern, "← 追求更强的阿修", Switch);
        }

        void Switch() => OnSwitchToAxiuGet?.Invoke();

        protected override void Refresh()
        {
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
            bool earned = HasEarnedXiuErHeart(Save, cfg), evolved = HasEvolvedXiuEr(Save, cfg);
            Label(Box(board, "Hint", layout["hintTextRect"]), evolved ? "阿修已进化为修尔" :
                earned ? "已获得修尔之心" : $"再通过{cfg.RequiredTrialClears - count}阵可获得修尔之心", 27);
            if (earned && !evolved) Pill(board, "使用修尔之心 · 进化修尔", Evolve, 36, 388, 320, 48);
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
            Picture(cell, SpriteFor("cell_active.png"), () =>
                Notice($"{unit.Name} · {unit.Element} · {unit.Role}    普攻 {unit.NormalSkill.Name}    超杀 {unit.SuperSkill.Name}"));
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
            var modal = Modal("bg_detail");
            Art(modal, "btn_detail_close", Dismiss);
            var pet = flow.FullUnitCatalog[cfg.EvolvedUnitId];
            void Field(string key, string text, int size) =>
                Label(Box(modal, key, layout["detailTextRects"][key]), text, size, true);
            Field("normalName", pet.NormalSkill.Name, 22);
            Field("normalDesc", pet.NormalSkill.LoreDescription, 20);
            Field("superName", pet.SuperSkill.Name, 22);
            Field("superDesc", pet.SuperSkill.LoreDescription, 20);
        }

        RectTransform FormationModal(string key)
        {
            var modal = Modal("bg_" + key);
            Picture(Box(modal, "Name", Nodes[key + "_fname_rect"]), SpriteFor($"fname_{selectedTab}.png"));
            return modal;
        }

        void Fight()
        {
            var stage = Stage;
            string key = stage.FormationKey;
            Save.UnlockFormation(key);
            void SelectFormation()
            {
                Save.SetFormation(key);
                flow.SaveActive();
            }
            if (stage.RequireMatchingPlayerFormation && Save.Tactics.ActiveFormationId != key)
            {
                if (!Save.GetDeployedPets(key).Any(x => x.Pet.CurrentHp > 0))
                {
                    var modal = FormationModal("noform");
                    Art(modal, "btn_noform_close", Dismiss);
                    Art(modal, "btn_noform_go", () => { SelectFormation(); Dismiss(); hud.OpenTactics(); });
                    return;
                }
                SelectFormation();
            }
            if (!flow.TryValidateActiveFormationForBattle(out string message))
            {
                GameFlowManager.NotifyQiqi(message);
                Notice(message);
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
            var before8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, axiu.InstanceId).Final;
            if (!TryEvolveAxiuToXiuEr(Save, cfg, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                out var pet, out var error)) { Notice(error); return; }
            flow.SaveActive();
            var after8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, pet.InstanceId).Final;
            classicPopup.ShowPetEvolution(pet.UnitId, pet.Level, before8, after8);
        }

        public void ResumeAfterBattle(int stageIndex, bool victory)
        {
            selectedTab = Mathf.Clamp(stageIndex, 0, cfg.XiuErTest.Stages.Length - 1);
            Open();
            if (victory) Art(FormationModal("succ"), "btn_succ_ok", Dismiss);
            else Art(Modal("bg_fail"), "btn_fail_ok", Dismiss);
        }
    }
}
