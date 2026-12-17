using System;
using System.Collections.Generic;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Collection
{
    /// <summary>
    /// Pathway 1: Wild Pet Capture controller.
    /// Reuses Aoqi.Core BattleEngine + BattleSaveBridge, then opens the official Catch UI
    /// with transparent per-condition bonus breakdown, real-time final capture chance, and all 4 official sprite balls.
    /// </summary>
    public sealed class WildCapturePanelController : MonoBehaviour
    {
        CollectionAssetStore store;
        PetCollectionCatalog collectionCatalog;
        WildEncounterCatalog wildCatalog;
        PlayerSaveProfile activeSave;
        Action onSaveChanged;

        RectTransform panelRoot;
        RectTransform staticGroup;
        RectTransform coreGroup;
        RectTransform optionalGroup;

        WildHabitatDef currentHabitat;
        WildEncounterEntry activeEncounter;
        BattleCaptureSummary activeBattleSummary;
        string selectedBallId = "ball_1";
        CaptureAttemptResult lastAttempt;
        string statusBanner = "";
        uint attemptCounter = 1001u;
        bool initialized;

        public bool IsOpen => panelRoot != null && panelRoot.gameObject.activeSelf;
        public event Action OnReturnToDictionary;

        internal void Bind(
            RectTransform stageParent,
            CollectionAssetStore assetStore,
            PetCollectionCatalog colCatalog,
            WildEncounterCatalog wildCat,
            PlayerSaveProfile save,
            Action saveChanged)
        {
            store = assetStore;
            collectionCatalog = colCatalog;
            wildCatalog = wildCat;
            activeSave = save;
            onSaveChanged = saveChanged;
            EnsureBound(stageParent);
        }

        public void UpdateSave(PlayerSaveProfile save)
        {
            activeSave = save;
            if (IsOpen) Rebuild();
        }

        public void OpenHabitat(string habitatId, int focusUnitId = 0)
        {
            if (!initialized || wildCatalog == null) return;
            currentHabitat = wildCatalog.Habitats.Find(h => h.Id == habitatId)
                ?? (wildCatalog.Habitats.Count > 0 ? wildCatalog.Habitats[0] : null);
            activeEncounter = null;
            activeBattleSummary = null;
            lastAttempt = null;
            var focus = currentHabitat?.Encounters.Find(e => e.UnitId == focusUnitId);
            statusBanner = focus == null ? "" : $"已定位至{currentHabitat.Name} · 点击{focus.Name}发起战斗";
            panelRoot.SetAsLastSibling();
            panelRoot.gameObject.SetActive(true);
            Rebuild();
        }

        public void Close()
        {
            if (panelRoot != null) panelRoot.gameObject.SetActive(false);
        }

        void EnsureBound(RectTransform stageParent)
        {
            if (initialized) return;
            initialized = true;

            panelRoot = CollectionAssetStore.Node(stageParent, "WildCapturePanel", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            staticGroup = CollectionAssetStore.Node(panelRoot, "01_Frame_Static", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            coreGroup = CollectionAssetStore.Node(panelRoot, "02_Core_Classic", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            optionalGroup = CollectionAssetStore.Node(panelRoot, "03_Modern_Optional", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);

            panelRoot.gameObject.SetActive(false);
        }

        void Rebuild()
        {
            CollectionAssetStore.ClearChildren(staticGroup);
            CollectionAssetStore.ClearChildren(coreGroup);
            if (currentHabitat == null) return;
            var map = CollectionAssetStore.Node(staticGroup, "Habitat", 0, 0, 1920, 1120).gameObject.AddComponent<Image>();
            map.sprite = store.LoadExternalMapBg(currentHabitat.MapBgAsset);
            if (!map.sprite) map.color = Color.clear;

            store.Tip(coreGroup, "返回精灵图鉴", 26, 22, 196, 58, 23, () => { Close(); OnReturnToDictionary?.Invoke(); });
            float x = 242;
            foreach (var hab in wildCatalog.Habitats)
            {
                store.Tip(coreGroup, hab.Name, x, 22, 180, 58, 23, () => OpenHabitat(hab.Id), hab == currentHabitat);
                x += 192;
            }
            x = 1070;
            foreach (var ball in collectionCatalog.Balls)
            {
                var counter = store.Tip(coreGroup, "", x, 22, 194, 58);
                store.PlaceSpriteAt(counter.transform, ball.IconKey, 10, 6, 46, 46);
                string name = ball.Name.Replace("精灵球", "");
                store.Label(counter.transform, $"{name} ×{activeSave.GetItemCount(ball.ItemId)}", 56, 0, 132, 58, 21, Color.white);
                x += 208;
            }
            if (activeEncounter != null && activeBattleSummary != null)
            {
                BuildPostBattleCaptureModal();
                return;
            }
            if (statusBanner.Length > 0)
                store.Tip(coreGroup, statusBanner, 480, 86, 960, 42, 21, gold: true);
            foreach (var enc in currentHabitat.Encounters) BuildEncounter(enc);
        }

        void BuildEncounter(WildEncounterEntry enc)
        {
            var hit = store.PlaceBox(coreGroup, enc.Id, enc.SpawnX - 148, enc.SpawnY - 220, 296, 278, Color.clear, true);
            var root = hit.transform;
            var shadow = store.PlaceSpriteAt(root, "ball_1", 72, 206, 152, 28, false);
            shadow.color = new Color(0, 0, 0, 0.26f);
            var body = CollectionAssetStore.Node(root, "Body", 148, 220, 248, 220);
            body.pivot = new Vector2(0.5f, 0);
            var pet = store.PlacePortraitFit(body, enc.UnitId, 0, 0, 248, 220, true);
            bool owned = activeSave.CollectedUnitIds.Contains(enc.UnitId);
            string name = $"{(enc.IsRare ? "[稀有] " : "")}{enc.Name}  Lv.{enc.MinLevel}~{enc.MaxLevel}";
            store.Tip(root, "", 0, 228, 296, 48);
            store.Label(root, name, owned ? 36 : 0, 228, owned ? 256 : 296, 48, 20,
                enc.IsRare ? CollectionAssetStore.Hex(0xffde79) : Color.white, bold: true);
            if (owned) store.PlaceSpriteAt(root, "ball_1", 8, 237, 30, 30);
            store.BindClick(hit, () => StartWildBattle(enc), false);

            var hover = CollectionAssetStore.Node(root, "Hover", 0, 0, 296, 220);
            float head = 220 - (pet ? pet.rectTransform.sizeDelta.y : 220) * 1.08f;
            store.PlaceSpriteAt(hover, "wild_fight_icon", 113, head - 80, 70, 68);
            int shards = activeSave.GetItemCount(CollectionService.PityShardItemId(enc.UnitId));
            int need = wildCatalog.PityShardsRequired;
            store.Tip(hover, $"点击进入野外战斗\n基础捕捉率 {enc.BaseCaptureRatePct}% · 好感印记 {shards}/{need}",
                -46, head - 180, 388, 78, 21);
            if (shards >= need)
            {
                // A child of the hover target, touching the nameplate so pointer travel keeps it open.
                store.Tip(hover, "保底直接领养", 48, 276, 200, 50, 22, () =>
                {
                    var grant = CollectionService.ExchangePityPet(activeSave, enc,
                        uid => GameFlowManager.Instance.ResolvePetMaxHp(uid, enc.MinLevel), need);
                    if (grant.AlreadyClaimed) return;
                    statusBanner = $"领养成功！获得 {enc.Name}";
                    onSaveChanged?.Invoke();
                }, true);
            }
            hover.gameObject.SetActive(false);
            store.BindHover(hit, entered =>
            {
                if (entered) root.SetAsLastSibling();
                body.localScale = Vector3.one * (entered ? 1.08f : 1f);
                hover.gameObject.SetActive(entered);
            });
        }

        void StartWildBattle(WildEncounterEntry enc)
        {
            if (activeSave == null) return;
            var flow = GameFlowManager.Instance;
            if (flow == null)
            {
                statusBanner = "GameFlowManager 未初始化，无法发起战斗。";
                Rebuild();
                return;
            }

            BattleTransitionRequest req;
            try
            {
                int lv = (enc.MinLevel + enc.MaxLevel) / 2;
                var teamB = new int[PlayerSaveProfile.FormationSlotCount];
                var teamBLv = new int[PlayerSaveProfile.FormationSlotCount];
                for (int i = 0; i < Math.Min(enc.EscortUnitIds.Count, teamB.Length); i++)
                {
                    teamB[i] = enc.EscortUnitIds[i];
                    teamBLv[i] = teamB[i] > 0 ? lv : 0;
                }
                if (teamB[0] == 0) { teamB[0] = enc.UnitId; teamBLv[0] = lv; }

                req = flow.CreateBattleRequestFromSave(
                    challengeId: "wild_" + enc.Id,
                    title: $"野外遭遇：{enc.Name}",
                    returnMapId: currentHabitat.Id,
                    formationB: string.IsNullOrEmpty(enc.FormationId) ? "P" : enc.FormationId,
                    enemyUnitIds: teamB,
                    enemyLevels: teamBLv,
                    seed: 2013u + attemptCounter++,
                    rewardsOnWin: new List<RewardEntry> { RewardEntry.Currency(CurrencyIds.Gold, 150, "金币") });
                req.AllowCapture = true;
            }
            catch (Exception ex)
            {
                statusBanner = "无法开战：" + ex.Message;
                Rebuild();
                return;
            }

            // Run real deterministic Aoqi.Core BattleEngine simulation using BattleSaveBridge!
            var rules = PetAssetCache.ClassicRules;
            var input = BattleSaveBridge.BuildCampaignInput(
                activeSave, flow.FullUnitCatalog, rules, flow.ProgressionConfig,
                req.FormationA, req.FormationB, req.TeamAPetInstanceIds, req.TeamAUnitIds,
                req.TeamBUnitIds, req.TeamBLevels, req.Seed);

            var battleResult = BattleEngine.Run(input);
            bool victory = battleResult.Winner == Winner.A;
            var summary = CollectionService.EvaluateBattlePerformance(
                battleResult.Events, victory, flow.FullUnitCatalog, req.TeamAUnitIds, enc.UnitId);

            var remHp = BattleSaveBridge.ExtractRemainingHp(battleResult.Events, req.TeamAPetInstanceIds);
            activeSave.SyncPostBattleHp(remHp);
            if (victory) activeSave.AddCurrency(CurrencyIds.Gold, 150);

            if (!victory)
            {
                statusBanner = $"战斗惜败（{summary.RoundsElapsed}回合）！请提升阵型战力或恢复血量后再次挑战 {enc.Name}。";
                activeEncounter = null;
                activeBattleSummary = null;
            }
            else
            {
                activeEncounter = enc;
                activeBattleSummary = summary;
                lastAttempt = null;
                statusBanner = "";
            }
            onSaveChanged?.Invoke();
        }

        void BuildPostBattleCaptureModal()
        {
            store.PlaceBox(coreGroup, "BackdropDimmer", 0, 0, 1920, 1120, new Color(0, 0, 0, 0.56f), true);
            store.PlaceSpriteAt(coreGroup, "catch_panel_bg", 188, 118, 1544, 864, false);
            store.BindClick(store.PlaceSpriteAt(coreGroup, "catch_btn_close", 1533, 122, 106, 83), ContinueExploring);
            bool success = lastAttempt?.Success == true;
            if (lastAttempt?.BallConsumed == true)
                store.PlaceSpriteAt(coreGroup, success ? "catch_succ_tips" : "catch_fail_tips", 832, 144, 256, 72);
            else
                store.Label(coreGroup, "捕捉野生精灵", 660, 138, 600, 80, 34, CollectionAssetStore.Hex(0x713b12), bold: true);

            var battle = activeBattleSummary;
            var ball = collectionCatalog.Balls.Find(b => b.ItemId == selectedBallId) ?? collectionCatalog.Balls[0];
            var breakdown = CollectionService.ComputeCaptureBreakdown(activeEncounter, battle, ball);
            store.PlaceSpriteAt(coreGroup, "stage_circle", 405, 246, 298, 298);
            store.PlacePortraitFit(coreGroup, activeEncounter.UnitId, 435, 276, 238, 238);
            store.Label(coreGroup, activeEncounter.Name, 274, 544, 560, 42, 28, Color.white, bold: true);
            store.Label(coreGroup, $"{battle.RoundsElapsed}回合胜 · 存活 {battle.AllyAliveCount}/{battle.AllyStartCount}",
                274, 588, 560, 38, 23, CollectionAssetStore.Hex(0xffdf78));

            store.Tip(coreGroup, "", 824, 252, 818, 288);
            float y = breakdown.IsGuaranteed ? 340 : 266;
            foreach (var line in breakdown.Lines)
            {
                var color = CollectionAssetStore.Hex(line.Triggered ? 0x99ffb4 : 0xbecada);
                string delta = line.Label == "基础捕捉率" ? $"{line.DeltaPct}%" : $"+{line.DeltaPct}%";
                store.Label(coreGroup, line.Label, 850, y, 342, 50, 22, color, TextAnchor.MiddleLeft, true);
                store.Label(coreGroup, line.Detail, 1194, y, 328, 50, 20, Color.white, TextAnchor.MiddleLeft);
                store.Label(coreGroup, delta, 1524, y, 92, 50, 24, color, TextAnchor.MiddleRight, true);
                y += 52;
            }
            string chance = $"最终捕捉成功率：{breakdown.FinalChancePct}%" + (breakdown.IsGuaranteed ? $"（{ball.Name} 必中！）" : "");
            store.Tip(coreGroup, chance, 824, 554, 818, 72, 31, gold: true);

            float x = 274;
            foreach (var option in collectionCatalog.Balls)
            {
                bool selected = option == ball;
                var slot = store.PlaceSlicedSpriteAt(coreGroup, "catch_card", x, 652, 260, 154);
                if (selected)
                {
                    var outline = slot.gameObject.AddComponent<Outline>();
                    outline.effectColor = CollectionAssetStore.Hex(0xffc514);
                    outline.effectDistance = new Vector2(5, -5);
                }
                if (!success) store.BindClick(slot, () =>
                {
                    selectedBallId = option.ItemId;
                    lastAttempt = null;
                    Rebuild();
                });
                store.PlaceSpriteAt(slot.transform, option.IconKey, 15, 36, 82, 82);
                var ink = CollectionAssetStore.Hex(0x123561);
                store.Label(slot.transform, option.Name, 96, 20, 152, 40, 22, ink, bold: true);
                store.Label(slot.transform, $"库存 {activeSave.GetItemCount(option.ItemId)}", 96, 58, 152, 36, 21, ink);
                store.Label(slot.transform, option.Guaranteed ? "100% 必中" : $"倍率 ×{option.Multiplier:0.00}", 96, 94, 152, 34, 19, ink);
                x += 278;
            }
            var action = store.PlaceSpriteAt(coreGroup, "catch_btn_pickall", 1392, 684, 267, 90);
            string destination = lastAttempt?.PetDestination == PetStorageZone.Bag ? "背包" : "仓库";
            store.Label(action.transform, success ? $"已入{destination} · 继续探索" : $"投掷 {ball.Name}",
                10, 0, 247, 90, 23, CollectionAssetStore.Hex(0x153f78), bold: true);
            store.BindClick(action, () =>
            {
                if (success) { ContinueExploring(); return; }
                int level = (activeEncounter.MinLevel + activeEncounter.MaxLevel) / 2;
                lastAttempt = CollectionService.TryCaptureWildPet(activeSave, activeEncounter, battle, ball,
                    (uint)DateTime.UtcNow.Ticks ^ attemptCounter++, uid => GameFlowManager.Instance.ResolvePetMaxHp(uid, level),
                    0, wildCatalog.PityShardsRequired);
                onSaveChanged?.Invoke();
            });
            if (lastAttempt != null)
                store.Label(coreGroup, lastAttempt.Message, 300, 820, 1320, 48, 24, Color.white);
        }

        void ContinueExploring()
        {
            OpenHabitat(currentHabitat.Id);
        }
    }
}
