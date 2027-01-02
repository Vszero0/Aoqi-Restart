using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.World;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed partial class WorldLoopHost
    {
        const string TrainerFolder = "ui/challenges/task148";
        JObject trainerLayout;
        readonly Dictionary<string, Sprite> trainerSprites = new();
        RectTransform trainerLayer, trainerPage, trainerCore;
        WorldPlayerController trainerPlayer;
        Image trainerTip, trainerActor;
        Vector2 tipPosition;
        float powerStarted = -1;
        bool awaitingTeam, restocking;
        Image buyHelp;
        TrainerStep TrainerPhase => TrainerTrial.Step(flow.ActiveSave);
        bool TrainerPageOpen => trainerPage && trainerPage.gameObject.activeSelf;

        void BindTrainer(RectTransform stage, WorldPlayerController player)
        {
            trainerLayout = JObject.Parse(FiveKingPanel.ReadConfig("task148-1to1-layout.json", TrainerFolder));
            trainerPlayer = player;
            if (player) player.MagicLanded += OnTrainerMagic;
            shopPanel.Purchased += OnTrainerPurchase;
            shopPanel.OnClosed += ClearBuyHelp;
            hud.OnTacticsClosed += TrainerTeamClosed;
            trainerLayer = Node(stage, "TrainerTrial", 0, 0, 1920, 1120);
            // World targets belong behind the permanent HUD and all modal panels.
            trainerLayer.SetAsFirstSibling();
            trainerPage = Node(stage, "Task148", 0, 0, 1920, 1120);
            var frame = Node(trainerPage, "01_Frame_Static", 0, 0, 1920, 1120);
            questPanel.Store.PlaceDimmer(frame, "Matte", new Color(0, 0, 0, .6f));
            trainerCore = Node(trainerPage, "02_Core_Classic", 0, 0, 1920, 1120);
            Node(trainerPage, "03_Modern_Optional", 0, 0, 1920, 1120);
            trainerPage.gameObject.SetActive(false);
            RefreshTrainerScene();
        }

        void UnbindTrainer()
        {
            if (trainerPlayer) trainerPlayer.MagicLanded -= OnTrainerMagic;
            if (shopPanel)
            {
                shopPanel.Purchased -= OnTrainerPurchase;
                shopPanel.OnClosed -= ClearBuyHelp;
            }
            if (hud) hud.OnTacticsClosed -= TrainerTeamClosed;
        }

        static void ClearTrainer(RectTransform parent)
        {
            foreach (Transform child in parent)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }

        void DrawTrainer(Image img, JToken rect, Vector2 offset = default)
        {
            string png = (string)rect["png"];
            if (!trainerSprites.TryGetValue(png, out var sprite))
                trainerSprites[png] = sprite = signCache.LoadExternalSprite(TrainerFolder + "/" + png);
            img.sprite = sprite;
            img.rectTransform.anchoredPosition = new Vector2((float)rect["x"] + offset.x, -(float)rect["y"] - offset.y);
            img.rectTransform.sizeDelta = new Vector2((float)rect["w"], (float)rect["h"]);
        }

        Image TrainerArt(Transform parent, string key, Action click = null, int index = -1)
        {
            var img = Node(parent, key, 0, 0, 0, 0).gameObject.AddComponent<Image>();
            img.raycastTarget = click != null;
            if (click != null) store.BindClick(img, click, false);
            DrawTrainer(img, index < 0 ? trainerLayout["nodes"][key] : trainerLayout["clips"][key][index]);
            return img;
        }

        void TrainerHint(float x, float y)
        {
            tipPosition = new Vector2(x, y);
            trainerTip = TrainerArt(trainerLayer, "t_tip", index: 0);
            DrawTrainer(trainerTip, trainerLayout["clips"]["t_tip"][0], tipPosition);
        }

        void RefreshTrainerScene()
        {
            if (!trainerLayer) return;
            if (TrainerPageOpen) CloseTrainerPage();
            ClearTrainer(trainerLayer);
            trainerTip = trainerActor = null;
            powerStarted = -1;
            awaitingTeam = false;
            trainerLayer.gameObject.SetActive(true);
            if (CurrentMapId == "trainingcamp")
            {
                Hotspot(trainerLayer, "npc_swordmaster", 1198, 469, 1438, 752, 1210, 361, GoToTrainer);
                return;
            }
            if (CurrentMapId == "itemshop" && TrainerPhase == TrainerStep.Shop)
            {
                TrainerArt(trainerLayer, "t_machine");
                return;
            }
            if (CurrentMapId != "practiceroom") return;
            switch (TrainerPhase)
            {
                case TrainerStep.Heart:
                    TrainerArt(trainerLayer, "t_heart", () => TrainerGuide(3, () =>
                    {
                        if (NextTrainer(TrainerStep.Heart)) GoToTrainer();
                    }));
                    TrainerHint(1252, 210);
                    break;
                case TrainerStep.Capture:
                    trainerActor = TrainerArt(trainerLayer, "t_spark", LaunchTrainerBattle, 0);
                    if (TrainerTrial.Equipped(flow.ActiveSave) != null) TrainerArt(trainerLayer, "t_clickpet");
                    else TrainerHint(940, 621);
                    break;
                case TrainerStep.Power:
                    TrainerArt(trainerLayer, "t_red", () => TrainerGuide(4, () =>
                    {
                        if (NextTrainer(TrainerStep.Power)) trainerPlayer?.EnterShootAimMode(1);
                    }));
                    TrainerHint(326, 346);
                    break;
                case TrainerStep.Shoot:
                    TrainerArt(trainerLayer, "t_lock");
                    TrainerHint(1440, 394);
                    break;
                case TrainerStep.Wisdom:
                case TrainerStep.Formation:
                    TrainerArt(trainerLayer, "t_green", CheckTrainerTeam);
                    TrainerHint(1572, 327);
                    break;
                case TrainerStep.Wolf:
                    trainerActor = TrainerArt(trainerLayer, "t_wolf", LaunchTrainerBattle, 0);
                    TrainerHint(916, 464);
                    break;
                case TrainerStep.Victory:
                case TrainerStep.Reward:
                    TrainerArt(trainerLayer, "t_green", GoToTrainer);
                    TrainerHint(1572, 327);
                    break;
            }
        }

        void TickTrainer()
        {
            if (trainerTip)
            {
                var frames = trainerLayout["clips"]["t_tip"];
                DrawTrainer(trainerTip, frames[(int)(Time.unscaledTime * 30) % ((JArray)frames).Count], tipPosition);
            }
            if (!trainerActor) return;
            if (powerStarted >= 0)
            {
                int i = (int)((Time.unscaledTime - powerStarted) * 30);
                if (i < 16) DrawTrainer(trainerActor, trainerLayout["clips"]["t_power"][i]);
                else
                {
                    RefreshTrainerScene();
                    TrainerTalk("13#148_3#talk1", null);
                }
            }
            else
            {
                var frames = (JArray)trainerLayout["clips"][trainerActor.name];
                DrawTrainer(trainerActor, frames[(int)(Time.unscaledTime * 30) % frames.Count]);
            }
        }

        void OnTrainerMagic(int card, Vector2 target)
        {
            if (CurrentMapId != "practiceroom" || TrainerPhase != TrainerStep.Shoot) return;
            var point = new Vector2(960 + target.x * 100, 560 - target.y * 100);
            var r = trainerLayout["nodes"]["t_lock"];
            if (!new Rect((float)r["x"], (float)r["y"], (float)r["w"], (float)r["h"]).Contains(point)
                || !TrainerTrial.HitCrystal(flow.ActiveSave, card))
            {
                classicPopup.ShowConfirm("请用火球射击智慧水晶吧！", () => trainerPlayer.EnterShootAimMode(1), singleButton: true);
                return;
            }
            flow.SaveActive();
            ClearTrainer(trainerLayer);
            trainerTip = null;
            trainerActor = TrainerArt(trainerLayer, "t_power", index: 0);
            powerStarted = Time.unscaledTime;
        }

        void GoToTrainer()
        {
            string map = TrainerTrial.Destination(flow.ActiveSave);
            if (CurrentMapId != map && !TryNavigateToMap(map)) return;
            switch (TrainerPhase)
            {
                case TrainerStep.Swordmaster:
                    TrainerTalk("30#148_0#trainingcamp", () => TrainerComic(0));
                    break;
                case TrainerStep.Heart:
                    TrainerTalk("13#148_1#practiceroom", null);
                    break;
                case TrainerStep.Shop: TrainerShop(); break;
                case TrainerStep.Shoot: trainerPlayer?.EnterShootAimMode(1); break;
                case TrainerStep.Formation: CheckTrainerTeam(); break;
                case TrainerStep.Victory:
                    TrainerMovie("t_victory", () => TrainerMovie("t_hero", () =>
                    {
                        var svc = new PetCultivationServiceV1(flow.ActiveSave, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation);
                        if (svc.ClaimTrainerTiger() == null) return;
                        flow.SaveActive();
                        RefreshTrainerScene();
                        GoToTrainer();
                    }));
                    break;
                case TrainerStep.Reward:
                    TrainerPage("t_win", new Rect(815, 849, 250, 111), OpenTrainerTeam);
                    break;
                case TrainerStep.Report:
                    TrainerTalk("30#148_6#trainingcamp", () => TrainerMovie("t_final", () => NextTrainer(TrainerStep.Report)));
                    break;
                case TrainerStep.Done:
                    classicPopup.ShowConfirm("你已完成初级精灵师试炼。要前往奥奇试炼场吗？",
                        () => TryNavigateToMap("aoqipracticeroom"));
                    break;
            }
        }

        bool NextTrainer(TrainerStep step)
        {
            if (!TrainerTrial.Advance(flow.ActiveSave, step)) return false;
            flow.SaveActive();
            RefreshTrainerScene();
            return true;
        }

        void TrainerTalk(string key, Action done)
        {
            var lines = new List<OfficialDialogueLine>();
            int npc = key.StartsWith("30#") ? 30 : key.StartsWith("2#") ? 2 : 13;
            foreach (var row in trainerLayout["talk"][key])
            {
                string text = (string)row["text"];
                if ((bool)row["choice"])
                    lines[lines.Count - 1].Choices.Add(new OfficialDialogueChoice { Text = text });
                else
                    lines.Add(new OfficialDialogueLine { Npc = npc, Speaker = npc == 30 ? "剑圣" : npc == 2 ? "林林奇" : "奇奇", Text = text });
            }
            questPanel.ShowExternalDialogue(lines, done, hud.RefreshMovementLock);
            hud.RefreshMovementLock();
        }

        void TrainerMovie(string key, Action done) => questPanel.PlaySceneMovie(key,
            Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), TrainerFolder, key + ".mp4"), finished: done);

        void CloseTrainerPage()
        {
            trainerPage.gameObject.SetActive(false);
            ClearTrainer(trainerCore);
            hud.RefreshMovementLock();
        }

        void TrainerPage(string key, Rect button, Action done, int frame = -1)
        {
            ClearTrainer(trainerCore);
            trainerPage.SetAsLastSibling();
            trainerPage.gameObject.SetActive(true);
            TrainerArt(trainerCore, key, index: frame);
            questPanel.Store.PlaceHitbox(trainerCore, "Next", button.x, button.y, button.width, button.height,
                () => { CloseTrainerPage(); done(); });
            hud.RefreshMovementLock();
        }

        void TrainerComic(int page)
        {
            TrainerPage("t_comic", new Rect(1610, 991, 198, 108), () =>
            {
                if (page < 2) { TrainerComic(page + 1); return; }
                TrainerTalk("30#148_0#talk0", () => TrainerPage("t_pet", new Rect(815, 849, 250, 111),
                    () => TrainerTalk("30#148_0#talk1", () => TrainerMovie("t_intro", () =>
                    {
                        if (NextTrainer(TrainerStep.Swordmaster)) GoToTrainer();
                    }))));
            }, page);
            if (page > 0) questPanel.Store.PlaceHitbox(trainerCore, "Previous", 206, 991, 199, 108, () => TrainerComic(page - 1));
        }

        void TrainerGuide(int guide, Action done) => TrainerPage("t_guide" + guide,
            new Rect(guide == 5 ? 1092 : 822, 696, 285, 126), done);

        void TrainerShop() => TrainerTalk("2#148_1#itemshop", null);

        void ShowBuyHelp()
        {
            if (!buyHelp) buyHelp = TrainerArt(shopPanel.OverlayRoot, "t_ball");
        }

        void ClearBuyHelp()
        {
            if (buyHelp) Destroy(buyHelp.gameObject);
            buyHelp = null;
            restocking = false;
        }

        void OnTrainerPurchase(string item)
        {
            if (CurrentMapId != "itemshop") return;
            if (!TrainerTrial.Purchased(flow.ActiveSave, item) &&
                !(restocking && TrainerPhase == TrainerStep.Capture && item is "ball_1" or "ball_2")) return;
            flow.SaveActive();
            shopPanel.Close();
            GoToTrainer();
        }

        void CheckTrainerTeam()
        {
            if (TrainerPhase == TrainerStep.Wisdom)
            {
                TrainerGuide(5, () => { if (NextTrainer(TrainerStep.Wisdom)) CheckTrainerTeam(); });
                return;
            }
            if (!TrainerTrial.HasTeam(flow.ActiveSave)) { OpenTrainerTeam(); return; }
            TrainerMovie("t_wise", () => NextTrainer(TrainerStep.Formation));
        }

        void OpenTrainerTeam()
        {
            awaitingTeam = true;
            trainerLayer.gameObject.SetActive(false);
            hud.OpenTactics();
        }

        void TrainerTeamClosed()
        {
            if (!awaitingTeam) return;
            trainerLayer.gameObject.SetActive(true);
            awaitingTeam = false;
            if (TrainerPhase == TrainerStep.Reward)
            {
                if (NextTrainer(TrainerStep.Reward)) GoToTrainer();
            }
            else if (TrainerPhase == TrainerStep.Formation)
            {
                if (TrainerTrial.HasTeam(flow.ActiveSave)) CheckTrainerTeam();
                else classicPopup.ShowConfirm("在你的阵型中，放入四只精灵吧！", OpenTrainerTeam);
            }
        }

        // The standalone client uses its capture cards for battle items. Equip never consumes a ball.
        void EquipTrainerBall()
        {
            trainerPage.SetAsLastSibling();
            trainerPage.gameObject.SetActive(true);
            hud.RefreshMovementLock();
            var strip = Node(trainerCore, "BattleItems", 128, 394, 1664, 332);
            const string dir = "ui/collection/capture/";
            store.PlaceExternalSpriteAt(strip, "Frame", dir + "frame.png", 0, 0, 1664, 332);
            store.Label(strip, "选择要装备的精灵球", 500, 10, 640, 60, 32, Hex(0x743300), bold: true);
            var equip = store.PlaceExternalSpriteAt(strip, "Equip", "ui/battle/settlement/settlement_btn_plate.png",
                1280, 152, 300, 88);
            store.Label(equip.transform, "装备", 0, 0, 300, 88, 34, Color.white, bold: true);
            var close = store.PlaceSpriteAt(strip, "catch_btn_close", 1550, 5, 68, 68);
            store.BindClick(close, CloseTrainerPage);
            var idle = store.LoadExternalMapBg(dir + "idle.png");
            var active = store.LoadExternalMapBg(dir + "selected.png");
            Image selected = null;
            string item = null;
            var hint = TrainerArt(trainerCore, "t_tutorial", index: 2);
            for (int i = 1; i <= 2; i++)
            {
                string id = "ball_" + i;
                int count = flow.ActiveSave.GetItemCount(id);
                int left = 255 + 200 * i;
                var card = store.PlaceExternalSpriteAt(strip, id, dir + "idle.png", left, 88, 180, 216);
                store.PlaceSpriteAt(card.transform, id, 34, 12, 112, 104);
                store.Label(card.transform, (i == 1 ? "初级" : "高级") + "精灵球\n× " + count,
                    4, 114, 172, 88, 25, Color.white, bold: true, outlineColor: Hex(0x153861));
                store.BindClick(card, () =>
                {
                    if (selected) selected.sprite = idle;
                    selected = card;
                    card.sprite = active;
                    item = id;
                    DrawTrainer(hint, trainerLayout["clips"]["t_tutorial"][3]);
                    hint.rectTransform.anchoredPosition = new Vector2(1364, -468);
                }).interactable = count > 0;
            }
            hint.rectTransform.anchoredPosition = new Vector2(flow.ActiveSave.GetItemCount("ball_1") > 0 ? 486 : 686, -294);
            store.BindClick(equip, () =>
            {
                if (!TrainerTrial.Equip(flow.ActiveSave, item)) return;
                flow.SaveActive();
                CloseTrainerPage();
                RefreshTrainerScene();
            });
        }

        void LaunchTrainerBattle()
        {
            bool capture = TrainerPhase == TrainerStep.Capture;
            if (!capture && TrainerPhase != TrainerStep.Wolf) return;
            if (capture && flow.ActiveSave.GetItemCount("ball_1") + flow.ActiveSave.GetItemCount("ball_2") == 0)
            {
                classicPopup.ShowConfirm("精灵球用完了，去道具店补充吗？", () =>
                {
                    if (!TryNavigateToMap("itemshop")) return;
                    restocking = true;
                    OpenItemShop();
                });
                return;
            }
            if (capture && TrainerTrial.Equipped(flow.ActiveSave) == null)
            {
                EquipTrainerBall();
                return;
            }
            if (!flow.TryValidateActiveFormationForBattle(out string reason)) { GameFlowManager.NotifyQiqi(reason); return; }
            var spark = TrainerTrial.Spark;
            int id = capture ? spark.UnitId : 89, level = capture ? spark.MinLevel : 30;
            var req = flow.CreateBattleRequestFromSave(capture ? TrainerTrial.CaptureBattle : TrainerTrial.WolfBattle,
                capture ? "捕捉小斯巴克" : "狼王萨尔斯", CurrentMapId, "P", new[] { id }, new[] { level },
                (uint)UnityEngine.Random.Range(1, int.MaxValue));
            req.ReturnSceneName = GameFlowManager.WorldSceneName;
            req.ReturnToPanel = TrainerTrial.Route;
            req.AllowCapture = capture;
            if (capture)
            {
                req.WildUnitId = id;
                req.WildLevel = level;
                req.WildEncounterId = spark.Id;
            }
            flow.LaunchBattleScene(req);
        }

        System.Collections.IEnumerator ResumeTrainerBattle(BattleTransitionRequest route)
        {
            // WorldMapController.Start may run after the HUD consumes the return route.
            if (maps.CurrentMap == null) yield return null;
            if (route.ChallengeId == TrainerTrial.CaptureBattle)
            {
                if (TrainerPhase == TrainerStep.Power) TrainerTalk("13#148_2#talk1", null);
                yield break;
            }
            if (TrainerTrial.WonBattle(flow.ActiveSave, route.ChallengeId, flow.LastBattleResult?.Victory == true))
            {
                flow.SaveActive();
                RefreshTrainerScene();
                GoToTrainer();
            }
            else if (TrainerPhase == TrainerStep.Wolf) TrainerTalk("119#148_5#practiceroom", null);
        }
    }
}
