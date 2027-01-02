using System;
using System.IO;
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
using UnityEngine.Video;
using static Aoqi.Data.ChallengeCoreService;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed class LifeKingPanelController : FiveKingPanel
    {
        protected override string PanelId => "lifeking";
        protected override string AssetFolder => "ui/challenges/lifeking";

        public event Action OnGoToAruiGet;

        LifeKingChainConfig lkCfg;
        Image barFill, btnEvolveImg, btnChallengeImg;
        TextMeshProUGUI comprehendLbl;
        readonly Image[] btnComprehend = new Image[4];
        readonly Image[] btnMov = new Image[4];
        readonly Image[] spFin = new Image[4];
        readonly Sprite[] powerDigits = new Sprite[10];
        ItemHoverTooltip hoverTooltip;
        FormationPetTooltip petTooltip;

        // Animated pet showcase in PetInfo0/1
        PetAssetCache.IdleAnimClip infoAnim;
        Image infoAnimView;
        float infoAnimTime;

        // Embedded 1920x1120 H.264 cutscene player for BeginMov / Comprehend1..4 / Evolution1..2
        RectTransform movieOverlay;
        RawImage movieImage;
        VideoPlayer moviePlayer;
        RenderTexture movieRT;
        Action movieOnDone;
        bool moviePlaying, moviePreparing;
        float moviePrepareElapsed, movieEndHold;

        bool suppressBeginMovie;
        int activeTruthModal; // 0=none, 1..4=ComprehendPanel
        int selectedTruth1Stage;
        RectTransform truth1Dynamic;

        internal void Bind(PetAssetCache assets, TMP_FontAsset cnFont, MainHudController owner,
            GameFlowManager session, LifeKingChainConfig config, OfficialClassicPopupController popup)
        {
            lkCfg = config;
            base.Bind(assets, cnFont, owner, session, null, popup);
        }

        internal static LifeKingChainConfig LoadLifeKingChain() =>
            ParseLifeKingChain(ReadConfig("challenges/lifeking-chain.json", "challenges"));

        protected override void BuildFrame(RectTransform frame) => Art(frame, "main_bg");

        protected override void Build(RectTransform modern)
        {
            for (int i = 0; i < 10; i++)
                powerDigits[i] = SpriteFor((string)layout["powerDigits"][i]);

            Art(core, "main_bar_empty");
            barFill = Art(core, "main_bar_full");
            barFill.type = Image.Type.Filled;
            barFill.fillMethod = Image.FillMethod.Vertical;
            barFill.fillOrigin = (int)Image.OriginVertical.Bottom;
            barFill.fillAmount = 0f;

            var txtRect = layout["mainComprehendTextRect"];
            var txtBox = Node(core, "TxtComprehend", (float)txtRect["x"] - 10f, (float)txtRect["y"] - 4f,
                (float)txtRect["w"] + 20f, (float)txtRect["h"] + 12f);
            comprehendLbl = Label(txtBox, "0/1500", 28f, dark: false);
            comprehendLbl.color = new Color32(255, 224, 0, 255);
            RuntimeChineseFont.ApplyCrispStyle(comprehendLbl, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.05f, 0.12f, 0.04f, 1f), outlineWidth: 0.22f, withShadow: false);

            Art(core, "main_btn_close", Close);
            btnEvolveImg = Art(core, "main_btn_evolve", OnClickEvolve);
            btnChallengeImg = Art(core, "main_btn_challenge", () => StartLifeKingBattle(0, 0));

            hoverTooltip = new ItemHoverTooltip(core, cache);
            petTooltip = new FormationPetTooltip(core, cache);

            AttachHover(btnEvolveImg.rectTransform, ShowEvolveTooltip);
            AttachHover(btnChallengeImg.rectTransform, () => hoverTooltip?.Show(btnChallengeImg.rectTransform,
                "挑战阿瑞（切磋）", $"每次胜利 +{lkCfg.DailyDuelPowerGain} 点领悟之力",
                "挑战 Lv.60 阿瑞，不限每日次数，可作为蓄满 1500 点领悟之力的保底补充途径。", 360f));

            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                int truthId = i + 1;
                btnComprehend[i] = Art(core, $"main_btn_comprehend_{i}", () => OnClickTruth(truthId));
                spFin[i] = Art(core, $"main_sp_fin_{i}");
                btnMov[i] = Art(core, $"main_btn_mov_{i}", () => PlayMovie($"Comprehend{truthId}", null));
                AttachHover(btnComprehend[i].rectTransform, () => ShowTruthTooltip(btnComprehend[idx].rectTransform, truthId));
                AttachHover(btnMov[i].rectTransform, () => hoverTooltip?.Show(btnMov[idx].rectTransform,
                    $"回看真谛 {truthId} 过场动画", "已领悟", "点击再次观看原版 Flash 过场剧情动画。", 320f));
            }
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

        void HideTooltips()
        {
            hoverTooltip?.Hide();
            petTooltip?.Hide();
        }

        void ShowEvolveTooltip()
        {
            if (hoverTooltip == null || Save == null || lkCfg == null) return;
            int power = GetLifeKingPower(Save, lkCfg);
            if (HasEvolvedLifeKing(Save, lkCfg))
            {
                string formName = GetLifeKingEvolveType(Save) == 1 ? "神拳阿瑞斯" : "神盾阿瑞斯";
                hoverTooltip.Show(btnEvolveImg.rectTransform, "生命之王蜕变", $"已完成进化（{formName}）",
                    "阿瑞已完成生命之王进化！后续阶段将开放【生命之王转换器】实现神拳/神盾互转。", 360f);
                return;
            }
            string status = power >= lkCfg.TotalComprehendPower
                ? "状态：已蓄满（点击选择进化方向！）"
                : $"领悟之力：{power}/{lkCfg.TotalComprehendPower}";
            hoverTooltip.Show(btnEvolveImg.rectTransform, "进化为神盾 / 神拳阿瑞斯", status,
                "蓄满 1500 点领悟之力，即可任选将【阿瑞】进化为神拳阿瑞斯（草·利爪）或神盾阿瑞斯（草·肉盾），完整保留等级、天赋、星神与潜能！", 380f);
        }

        void ShowTruthTooltip(RectTransform anchor, int truthId)
        {
            if (hoverTooltip == null || Save == null || lkCfg == null) return;
            bool unlocked = IsLifeKingTruthUnlocked(Save, lkCfg, truthId);
            bool cleared = IsLifeKingTruthCleared(Save, lkCfg, truthId);
            (string title, string gain, string desc) = truthId switch
            {
                1 => ("真谛一：适时而变", "+100 领悟之力", "连续通关 3 套官方经典 5v5 阵型（Lv.50 / Lv.65 / Lv.80），即可领悟适时而变。"),
                2 => ("真谛二：攻", "+300 领悟之力", "限 5 回合内击败单体 BOSS【神盾阿瑞斯】，推荐使用 BOSS 克星队高爆发通关。"),
                3 => ("真谛三：守", "+300 领悟之力", "抵挡高攻单体 BOSS【神拳阿瑞斯】并坚持存活 8 回合即胜！推荐闪避阵、星·不死星与肉盾队。"),
                _ => ("最终真谛：何为生命之王？", "+800 领悟之力", "同时迎战【神盾阿瑞斯 + 神拳阿瑞斯】双 BOSS 联手，全歼即获 800 点领悟之力！")
            };
            string status = cleared ? "已领悟" : unlocked ? $"可挑战 · {gain}" : $"未解锁 · 领悟真谛 {truthId - 1} 后开启！";
            hoverTooltip.Show(anchor, title, status, desc, 380f);
        }

        protected override void Refresh()
        {
            HideTooltips();
            if (Save == null || lkCfg == null) return;
            int power = GetLifeKingPower(Save, lkCfg);
            barFill.fillAmount = Mathf.Clamp01((float)power / lkCfg.TotalComprehendPower);
            comprehendLbl.text = $"{power}/{lkCfg.TotalComprehendPower}";

            bool canEvo = CanEvolveLifeKing(Save, lkCfg);
            btnEvolveImg.color = canEvo ? Color.white : new Color(0.55f, 0.55f, 0.55f, 1f);

            for (int i = 0; i < 4; i++)
            {
                int truthId = i + 1;
                bool cleared = IsLifeKingTruthCleared(Save, lkCfg, truthId);
                bool unlocked = IsLifeKingTruthUnlocked(Save, lkCfg, truthId);
                spFin[i].gameObject.SetActive(cleared);
                btnMov[i].gameObject.SetActive(cleared);
                btnComprehend[i].gameObject.SetActive(!cleared);
                btnComprehend[i].color = unlocked ? Color.white : new Color(0.55f, 0.55f, 0.55f, 1f);
            }
        }

        protected override void OnOpened()
        {
            HideTooltips();
            if (!suppressBeginMovie && Save != null && lkCfg != null && !Save.HasClaimedReward(lkCfg.SeenBeginMovieFlagId))
            {
                Save.ClaimedRewardFlags.Add(lkCfg.SeenBeginMovieFlagId);
                flow.SaveActive();
                PlayMovie("BeginMov", null);
            }
        }

        protected override void OnDismissed()
        {
            HideTooltips();
            activeTruthModal = 0;
            truth1Dynamic = null;
            infoAnim = null;
            infoAnimView = null;
        }

        public override void Close()
        {
            StopMovie(invokeCallback: false);
            HideTooltips();
            base.Close();
        }

        void OnDisable()
        {
            StopMovie(invokeCallback: false);
            HideTooltips();
        }

        public override bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (moviePlaying)
            {
                StopMovie(invokeCallback: true);
                return true;
            }
            return base.TryHandleEscape();
        }

        void OnClickTruth(int truthId)
        {
            HideTooltips();
            if (!IsLifeKingTruthUnlocked(Save, lkCfg, truthId))
            {
                Message($"领悟真谛 {truthId - 1} 后开启！");
                return;
            }
            OpenComprehendPanel(truthId);
        }

        void OnClickEvolve()
        {
            HideTooltips();
            if (HasEvolvedLifeKing(Save, lkCfg))
            {
                string formName = GetLifeKingEvolveType(Save) == 1 ? "神拳阿瑞斯" : "神盾阿瑞斯";
                Message($"阿瑞已完成生命之王进化（{formName}）！\n后续阶段将开放【生命之王转换器】支持神拳/神盾互转。");
                return;
            }
            if (GetLifeKingPower(Save, lkCfg) < lkCfg.TotalComprehendPower)
            {
                Message($"蓄满 {lkCfg.TotalComprehendPower} 点领悟之力才可进化哦！（当前 {GetLifeKingPower(Save, lkCfg)}/{lkCfg.TotalComprehendPower}）");
                return;
            }
            OpenChoosePanel();
        }

        void OpenComprehendPanel(int truthId)
        {
            HideTooltips();
            activeTruthModal = truthId;
            var modal = Modal($"comp_f{truthId}_bg");
            string closeKey = truthId == 4 ? "comp_btn_close_f4" : "comp_btn_close_f1";
            string sideSuffix = truthId == 3 ? "f3" : truthId == 4 ? "f4" : "f1";
            string chalKey = truthId == 1 ? "comp_btn_challenge_f1" : truthId == 4 ? "comp_btn_challenge_f4" : "comp_btn_challenge_f2";

            Art(modal, closeKey, Dismiss);
            Art(modal, $"comp_btn_bag_{sideSuffix}", hud.OpenPetBag);
            Art(modal, $"comp_btn_formation_{sideSuffix}", hud.OpenTactics);
            Art(modal, $"comp_btn_warehouse_{sideSuffix}", hud.OpenPetWarehouse);
            Art(modal, $"comp_btn_heal_{sideSuffix}", () => Message(flow.HealAllBagPetsFreeAndSave() > 0
                ? "背包精灵已恢复全部体力！" : "背包精灵体力已满。"));

            if (truthId == 2 || truthId == 4)
            {
                var teamBtn = Art(modal, truthId == 2 ? "comp_btn_team_f2" : "comp_btn_team_f4", hud.OpenTactics);
                AttachHover(teamBtn.rectTransform, () => hoverTooltip?.Show(teamBtn.rectTransform,
                    "推荐团队 · BOSS 克星队", "点击打开战术面板",
                    "挑战单体/双 BOSS 时，若在战术面板【BOSS阵型】中布有健康精灵，开战将自动优先派出 BOSS 克星阵型！", 360f));
            }

            if (truthId == 1)
            {
                selectedTruth1Stage = GetNextLifeKingTruth1StageIndex(Save, lkCfg);
                // Allow clicking the 3 left-side medallions to inspect any of the 3 official formations.
                float[] medallionY = { 295f, 535f, 785f };
                for (int i = 0; i < 3; i++)
                {
                    int idx = i;
                    var hit = Node(modal, $"StageTab_{i}", 390f, medallionY[i], 230f, 195f);
                    Picture(hit, null, () =>
                    {
                        selectedTruth1Stage = idx;
                        RebuildTruth1Dynamic(modal);
                    }).color = Color.clear;
                }
                for (int i = 0; i < 3; i++)
                {
                    var stamp = Art(modal, $"comp_sp_fin_{i}");
                    stamp.gameObject.SetActive(IsLifeKingTruth1StageCleared(Save, lkCfg, i));
                }
                RebuildTruth1Dynamic(modal);
                if (!IsLifeKingTruthCleared(Save, lkCfg, 1))
                    Art(modal, chalKey, () => StartLifeKingBattle(1, selectedTruth1Stage));
            }
            else
            {
                Art(modal, chalKey, () => StartLifeKingBattle(truthId, 0));
            }
        }

        void RebuildTruth1Dynamic(RectTransform modal)
        {
            HideTooltips();
            if (truth1Dynamic != null)
            {
                truth1Dynamic.gameObject.SetActive(false);
                Destroy(truth1Dynamic.gameObject);
            }
            truth1Dynamic = Full(modal, "Truth1Dynamic");
            var stage = lkCfg.Truth1Stages[selectedTruth1Stage];

            // Official 5-digit power readout (right-aligned across powerDigitCenters 0..4)
            int power = ComputeEnemyFormationPower(flow.CultivationV1, stage);
            string digitsStr = Mathf.Clamp(power, 0, 99999).ToString();
            var centers = (JArray)layout["powerDigitCenters"];
            int offset = 5 - digitsStr.Length;
            for (int i = 0; i < digitsStr.Length; i++)
            {
                int d = digitsStr[i] - '0';
                var sp = powerDigits[d];
                var slot = centers[offset + i];
                var rt = Node(truth1Dynamic, $"Pow_{i}", (float)slot["x"], (float)slot["y"], sp.rect.width, sp.rect.height);
                rt.pivot = new Vector2(0.5f, 0.5f);
                Picture(rt, sp);
            }

            // 3x3 official formation preview grid inside compFormationRect (703, 390, 526x526)
            var box = layout["compFormationRect"];
            float bx = (float)box["x"], by = (float)box["y"], bw = (float)box["w"], bh = (float)box["h"];
            var header = Node(truth1Dynamic, "FormHeader", bx, by - 2f, bw, 36f);
            var hLbl = Label(header, $"第 {selectedTruth1Stage + 1} 阵 · {stage.FormationName}（{stage.TeamLabel}）", 24f, dark: false);
            hLbl.color = new Color32(255, 232, 130, 255);

            const float cellSize = 152f, gap = 10f;
            float gridW = cellSize * 3f + gap * 2f;
            float startX = bx + (bw - gridW) * 0.5f;
            float startY = by + 38f + ((bh - 38f) - gridW) * 0.5f;
            var activeSprite = cache.LoadExternalSprite("ui/challenges/xiuertest/cell_active.png");
            var emptySprite = cache.LoadExternalSprite("ui/challenges/xiuertest/cell_empty.png");

            for (int flashPos = 1; flashPos <= 9; flashPos++)
            {
                int col = (flashPos - 1) / 3;
                int row = (flashPos - 1) % 3;
                // Enemy faces left: col 0 is front (left-most on enemy preview matching Flash right-to-left or XiuErTest left-to-right).
                // Match XiuErTest gridCells layout: col 0..2 left-to-right, row 0..2 top-to-bottom.
                float cx = startX + col * (cellSize + gap);
                float cy = startY + row * (cellSize + gap);
                var cell = Node(truth1Dynamic, $"Cell_{flashPos}", cx, cy, cellSize, cellSize);
                var enemy = stage.Enemies.FirstOrDefault(e => e.FlashPos == flashPos);
                if (enemy == null)
                {
                    Picture(cell, emptySprite);
                    continue;
                }
                var unit = flow.FullUnitCatalog[enemy.UnitId];
                var bg = Picture(cell, activeSprite);
                bg.raycastTarget = true;
                var capturedEnemy = enemy;
                AttachHover(cell, () =>
                {
                    hoverTooltip?.Hide();
                    petTooltip?.ShowEnemy(cell, flow.CultivationV1, unit, capturedEnemy.Level);
                });
                var av = Picture(Node(cell, "Avatar", 8f, 6f, cellSize - 16f, cellSize - 20f), cache.GetAvatar(enemy.UnitId));
                av.preserveAspect = true;
                var plate = Node(cell, "Name", 4f, cellSize - 32f, cellSize - 8f, 28f);
                Picture(plate, null).color = new Color(0.05f, 0.08f, 0.16f, 0.86f);
                Label(plate, $"{unit.Name} Lv.{enemy.Level}", 19f);
            }
        }

        void StartLifeKingBattle(int truthId, int stageIdx)
        {
            HideTooltips();
            FormationTrialStageDef stage;
            if (truthId == 0) stage = lkCfg.DailyDuel;
            else if (truthId == 1) stage = lkCfg.Truth1Stages[Mathf.Clamp(stageIdx, 0, lkCfg.Truth1Stages.Length - 1)];
            else stage = lkCfg.TruthBosses.First(b => b.TruthId == truthId).Stage;

            bool preferBoss = stage.Kind == ChallengeNodeKind.GiantBoss;
            bool useBossTactics = preferBoss && flow.HasLivingBossTacticsTeam();
            if (!flow.TryValidateActiveFormationForBattle(out string error, useBossTactics))
            {
                classicPopup.ShowConfirm($"{error}\n是否立刻打开【战术】面板布阵？", hud.OpenTactics);
                return;
            }

            var enemies = stage.Enemies;
            var rewards = stage.FirstClearGold > 0
                ? new System.Collections.Generic.List<RewardEntry> { RewardEntry.Currency(CurrencyIds.Gold, stage.FirstClearGold, "金币") }
                : new System.Collections.Generic.List<RewardEntry>();
            uint seed = unchecked((uint)(20131000 + truthId * 100 + stageIdx + (Save.ClearedChallengeIds.Count * 17) + GetLifeKingPower(Save, lkCfg)));
            var request = flow.CreateBattleRequestFromSave(
                stage.NodeId, stage.Title, Save.CurrentMapId, stage.FormationKey,
                Slots(enemies, x => x.UnitId), Slots(enemies, x => x.Level),
                seed: seed,
                rewardClaimFlagId: stage.FirstClearGold > 0 ? "clear_" + stage.NodeId : null,
                rewardsOnWin: rewards,
                preferBossTactics: preferBoss);
            request.ChallengeStageIndex = truthId * 10 + stageIdx;
            request.RoundLimitOverride = stage.RoundLimitOverride;
            request.SurviveWinOnRoundLimit = stage.SurviveWinOnRoundLimit;
            if (stage.Kind == ChallengeNodeKind.GiantBoss)
            {
                request.TeamBIsBoss = Slots(enemies, x => x.IsBoss);
                request.TeamBBossHpMultiplierBP = Slots(enemies, x => x.BossHpMultiplierBP);
                request.TeamBBossAttackMultiplierBP = Slots(enemies, x => x.BossAttackMultiplierBP);
            }
            request.ReturnSceneName = GameFlowManager.WorldSceneName;
            request.ReturnToPanel = PanelId;
            request.ChallengeTopicId = lkCfg.TopicId;
            flow.LaunchBattleScene(request);
        }

        public void ResumeAfterBattle(int encodedStageIndex, bool victory)
        {
            int truthId = encodedStageIndex / 10;
            int stageIdx = encodedStageIndex % 10;
            suppressBeginMovie = true;
            try { Open(); }
            finally { suppressBeginMovie = false; }

            if (!victory)
            {
                if (truthId >= 1 && truthId <= 4) OpenComprehendPanel(truthId);
                string tip = truthId switch
                {
                    2 => "未能于 5 回合内击败【神盾阿瑞斯】！建议在战术面板切换 BOSS 克星队或强化高爆发输出精灵后再战。",
                    3 => "未能在高攻【神拳阿瑞斯】手下坚持满 8 回合！推荐使用闪避阵、星·不死星或高防肉盾阵容再战。",
                    4 => "双 BOSS 挑战失败！建议调整前排肉盾与 BOSS 克星输出站位，先稳住阵线再逐个击破。",
                    _ => "挑战失败！别灰心，点击【补血】恢复体力或调整阵型后再来挑战吧！"
                };
                Message(tip);
                return;
            }

            var outcome = RecordLifeKingVictory(Save, lkCfg, truthId, stageIdx);
            flow.SaveActive();
            Refresh();

            if (outcome.NewlyClearedTruthId > 0)
            {
                int cleared = outcome.NewlyClearedTruthId;
                PlayMovie($"Comprehend{cleared}", () =>
                {
                    Refresh();
                    if (CanEvolveLifeKing(Save, lkCfg))
                    {
                        classicPopup.ShowConfirm(
                            $"恭喜领悟真谛 {cleared}，领悟之力已蓄满 {lkCfg.TotalComprehendPower}/{lkCfg.TotalComprehendPower}！\n是否立刻选择将【阿瑞】进化为神拳或神盾阿瑞斯？",
                            OpenChoosePanel);
                    }
                    else
                    {
                        Message($"成功领悟真谛 {cleared}，获得 +{outcome.PowerGained} 点领悟之力！（当前 {outcome.NewPower}/{lkCfg.TotalComprehendPower}）");
                    }
                });
                return;
            }

            if (truthId == 1 && !IsLifeKingTruthCleared(Save, lkCfg, 1))
            {
                OpenComprehendPanel(1);
                Notice($"已突破第 {stageIdx + 1} 阵！继续迎战下一阵！");
                return;
            }

            if (truthId == 0)
            {
                if (CanEvolveLifeKing(Save, lkCfg))
                    classicPopup.ShowConfirm("切磋胜利，领悟之力已蓄满 1500/1500！\n是否立刻选择进化方向？", OpenChoosePanel);
                else
                    Message($"切磋阿瑞胜利！获得 +{outcome.PowerGained} 点领悟之力（当前 {outcome.NewPower}/{lkCfg.TotalComprehendPower}）。");
            }
        }

        void OpenChoosePanel()
        {
            HideTooltips();
            var modal = Modal("choose_bg");
            Art(modal, "choose_btn_close", Dismiss);
            var evo1 = Art(modal, "choose_btn_evolve_1", () => OnPickEvolution(1));
            var evo2 = Art(modal, "choose_btn_evolve_2", () => OnPickEvolution(2));
            Art(modal, "choose_btn_detail_0", () => OpenPetInfo(0));
            Art(modal, "choose_btn_detail_1", () => OpenPetInfo(1));
            AttachHover(evo1.rectTransform, () => hoverTooltip?.Show(evo1.rectTransform,
                "神拳阿瑞斯（草 · 利爪）", "点击选择进化",
                "攻击型生命之王！每回合吃大力丸叠物攻超攻，超杀防转攻并 80% 概率击晕对手。", 360f));
            AttachHover(evo2.rectTransform, () => hoverTooltip?.Show(evo2.rectTransform,
                "神盾阿瑞斯（草 · 肉盾）", "点击选择进化",
                "铁壁型生命之王！每回合吃鸡腿叠物防魔防，超杀攻转防铸就铜墙铁壁。", 360f));
        }

        void OpenPetInfo(int idx)
        {
            HideTooltips();
            bool isFist = idx == 0;
            int unitId = isFist ? lkCfg.FistUnitId : lkCfg.ShieldUnitId;
            var modal = Modal(isFist ? "petinfo_fist_bg" : "petinfo_shield_bg");
            Art(modal, "petinfo_btn_close", OpenChoosePanel);

            var unit = flow.FullUnitCatalog[unitId];
            var normal = ClassicSkillBook.Describe(unit, false);
            var super = ClassicSkillBook.Describe(unit, true);

            void BindSkill(string rectKey, string kindLabel, Skill sk)
            {
                var hit = Box(modal, rectKey, layout[rectKey]);
                var img = Picture(hit, null);
                img.color = Color.clear;
                img.raycastTarget = true;
                AttachHover(hit, () => hoverTooltip?.Show(hit, sk.Name, kindLabel, sk.LoreDescription, 380f));
            }
            BindSkill("petInfoSkill1Rect", "普攻 · 物攻", normal);
            BindSkill("petInfoSkill2Rect", "超杀技", super);

            // Render official skill descriptions cleanly inside the dark showcase panel space below the skill headers
            var descBox = Node(modal, "SkillSummary", 830f, 445f, 650f, 220f);
            var descLbl = Label(descBox,
                $"<color=#FFE066>【普攻 · {normal.Name}】</color>\n{normal.LoreDescription}\n\n<color=#FFE066>【超杀 · {super.Name}】</color>\n{super.LoreDescription}",
                24f, dark: false);
            descLbl.alignment = TextAlignmentOptions.TopLeft;
            descLbl.enableWordWrapping = true;
            descLbl.enableAutoSizing = false;
            descLbl.color = new Color32(246, 240, 220, 255);

            // Live 25fps Flash pet_large animation inside official showcase pedestal
            infoAnim = cache.GetIdleAnimation(unitId);
            if (infoAnim != null && infoAnim.Frames != null && infoAnim.Frames.Length > 0)
            {
                var dRect = layout[isFist ? "petInfoFistDemoRect" : "petInfoShieldDemoRect"];
                float cx = (float)dRect["x"] + (float)dRect["w"] * 0.5f;
                float cy = (float)dRect["y"] + (float)dRect["h"] * 0.5f;
                var rt = Node(modal, "PetDemo", cx, cy, 320f, 320f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                infoAnimView = Picture(rt, infoAnim.Frames[0]);
                infoAnimView.preserveAspect = true;
                infoAnimTime = 0f;
            }
        }

        void OnPickEvolution(int evolveType)
        {
            HideTooltips();
            if (FindEvolvableArui(Save, lkCfg) == null)
            {
                var nopet = Modal("other_nopet_bg");
                Art(nopet, "other_btn_close", OpenChoosePanel);
                Art(nopet, "other_nopet_btn_ok", () => { Close(); hud.OpenPetWarehouse(); });
                Art(nopet, "other_nopet_btn_get", () => { Close(); OnGoToAruiGet?.Invoke(); });
                Art(nopet, "other_nopet_btn_cancel", OpenChoosePanel);
                return;
            }

            var confirm = Modal(evolveType == 1 ? "other_confirm1_bg" : "other_confirm2_bg");
            Art(confirm, "other_btn_close", OpenChoosePanel);
            Art(confirm, "other_btn_cancel", OpenChoosePanel);
            Art(confirm, "other_btn_ok", () => ExecuteEvolution(evolveType));
        }

        void ExecuteEvolution(int evolveType)
        {
            var arui = FindEvolvableArui(Save, lkCfg);
            if (arui == null) { OnPickEvolution(evolveType); return; }
            int beforeUnit = arui.UnitId;
            var before8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, arui.InstanceId).Final;
            if (!TryEvolveAruiToLifeKing(Save, lkCfg, evolveType, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                out var evolved, out var error))
            {
                Message(error);
                return;
            }
            flow.SaveActive();
            Dismiss();
            Refresh();
            var after8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, evolved.InstanceId).Final;
            PlayMovie($"Evolution{evolveType}", () =>
                classicPopup.ShowPetEvolution(beforeUnit, evolved.UnitId, evolved.Level, before8, after8, Refresh));
        }

        // === Official Flash Cutscene Player (1920x1120 H.264 .mp4 via Unity VideoPlayer) ===
        void EnsureMovieOverlay()
        {
            if (movieOverlay != null) return;
            movieOverlay = Full(core, "LifeKingMovieOverlay");
            movieOverlay.gameObject.AddComponent<Image>().color = Color.black;
            var vidRt = Full(movieOverlay, "MovieVideo");
            movieImage = vidRt.gameObject.AddComponent<RawImage>();
            movieImage.raycastTarget = false;
            movieImage.enabled = false;

            moviePlayer = movieOverlay.gameObject.AddComponent<VideoPlayer>();
            moviePlayer.playOnAwake = false;
            moviePlayer.isLooping = false;
            moviePlayer.source = VideoSource.Url;
            moviePlayer.renderMode = VideoRenderMode.RenderTexture;
            moviePlayer.aspectRatio = VideoAspectRatio.Stretch;
            moviePlayer.audioOutputMode = VideoAudioOutputMode.None;
            moviePlayer.waitForFirstFrame = true;
            moviePlayer.skipOnDrop = true;
            moviePlayer.prepareCompleted += OnMoviePrepared;
            moviePlayer.loopPointReached += OnMovieEnded;
            moviePlayer.errorReceived += OnMovieError;

            // Official top-right skip button (reusing main_btn_close sprite)
            var skipRt = Node(movieOverlay, "SkipMovie", 1812f, 26f, 79f, 71f);
            var skipImg = Picture(skipRt, SpriteFor("main_btn_close.png"), () => StopMovie(invokeCallback: true));
            OfficialUiHoverManager.AttachJuicyButton(skipImg.GetComponent<Button>(), 1.08f, 0.95f, 1.5f, null,
                centerPivot: true, brightOnHover: true, preserveAspect: true);
            movieOverlay.gameObject.SetActive(false);
        }

        void PlayMovie(string movieName, Action onDone)
        {
            StopMovie(invokeCallback: false);
            string fullPath = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(),
                ((string)layout["moviePrefix"] + movieName + ".mp4").Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(fullPath))
            {
                onDone?.Invoke();
                return;
            }
            EnsureMovieOverlay();
            if (movieRT == null || !movieRT.IsCreated())
            {
                if (movieRT != null) Destroy(movieRT);
                movieRT = new RenderTexture(1920, 1120, 0, RenderTextureFormat.ARGB32)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                movieRT.Create();
            }
            var prev = RenderTexture.active;
            RenderTexture.active = movieRT;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = prev;

            movieOnDone = onDone;
            moviePlaying = true;
            moviePreparing = true;
            moviePrepareElapsed = 0f;
            movieEndHold = -1f;
            movieImage.texture = movieRT;
            movieImage.enabled = false;
            movieOverlay.SetAsLastSibling();
            movieOverlay.gameObject.SetActive(true);
            moviePlayer.Stop();
            moviePlayer.targetTexture = movieRT;
            moviePlayer.url = new Uri(fullPath).AbsoluteUri;
            moviePlayer.Prepare();
        }

        void OnMoviePrepared(VideoPlayer src)
        {
            if (!moviePlaying) return;
            moviePreparing = false;
            movieImage.enabled = true;
            src.Play();
        }

        void OnMovieEnded(VideoPlayer src)
        {
            if (!moviePlaying) return;
            movieEndHold = 0.35f;
        }

        void OnMovieError(VideoPlayer src, string msg)
        {
            Debug.LogWarning($"[LifeKingPanel] Video error: {msg}");
            StopMovie(invokeCallback: true);
        }

        void StopMovie(bool invokeCallback)
        {
            if (!moviePlaying && (movieOverlay == null || !movieOverlay.gameObject.activeSelf)) return;
            moviePlaying = false;
            moviePreparing = false;
            movieEndHold = -1f;
            if (moviePlayer != null)
            {
                moviePlayer.Stop();
                moviePlayer.targetTexture = null;
            }
            if (movieImage != null) movieImage.enabled = false;
            if (movieOverlay != null) movieOverlay.gameObject.SetActive(false);
            var cb = movieOnDone;
            movieOnDone = null;
            if (invokeCallback) cb?.Invoke();
        }

        void Update()
        {
            if (infoAnimView != null && infoAnim != null && infoAnim.Frames != null && infoAnim.Frames.Length > 0)
            {
                infoAnimTime += Time.unscaledDeltaTime * (infoAnim.Fps > 0f ? infoAnim.Fps : 25f);
                infoAnimView.sprite = infoAnim.Frames[(int)infoAnimTime % infoAnim.Frames.Length];
            }
            if (!moviePlaying) return;
            if (moviePreparing)
            {
                moviePrepareElapsed += Time.unscaledDeltaTime;
                if (moviePrepareElapsed > 4.0f) StopMovie(invokeCallback: true);
            }
            else if (movieEndHold >= 0f)
            {
                movieEndHold -= Time.unscaledDeltaTime;
                if (movieEndHold <= 0f) StopMovie(invokeCallback: true);
            }
        }

        void OnDestroy()
        {
            if (moviePlayer != null)
            {
                moviePlayer.prepareCompleted -= OnMoviePrepared;
                moviePlayer.loopPointReached -= OnMovieEnded;
                moviePlayer.errorReceived -= OnMovieError;
                moviePlayer.Stop();
                moviePlayer.targetTexture = null;
            }
            if (movieRT != null)
            {
                movieRT.Release();
                Destroy(movieRT);
                movieRT = null;
            }
        }
    }
}
