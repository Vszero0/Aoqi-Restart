using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using static Aoqi.Data.ChallengeCoreService;
using static Aoqi.Runtime.Collection.CollectionAssetStore;

namespace Aoqi.Runtime.UI
{
    public sealed class XiaoYanEvolvePanelController : FiveKingPanel
    {
        // === SECTION MAP === Build → RefreshStart → Trial0/1/2/3 → VigourMinigame → BattleLaunch → ResumeAfterBattle → Movie
        protected override string PanelId => "xiaoyanevolve";
        protected override string AssetFolder => "ui/challenges/xiaoyanevolve";

        const float StageW = 1920f, StageH = 1120f;
        const int VigourAttempts = 3;

        Action onOpenGetXiaoYan;
        readonly Image[] startTrialBtns = new Image[4];
        readonly Image[] startPassStamps = new Image[4];
        Image startEvolveBtn;
        TextMeshProUGUI startHintLabel;

        RectTransform trial0Overlay, trial1Overlay, trial2Overlay, trial3Overlay, vigourOverlay, noPetOverlay;
        readonly Image[] t0VicsOn = new Image[4], t0VicsOff = new Image[4], t0Rounds = new Image[3];
        TextMeshProUGUI t0InfoLabel;
        readonly Image[] t1VicsOn = new Image[4];
        TextMeshProUGUI t1InfoLabel;
        readonly Image[] t2SealsOn = new Image[6], t2SealsOff = new Image[6];
        TextMeshProUGUI t2InfoLabel, t3InfoLabel;

        // Trial 1 Vigour timing bar minigame
        RectTransform vigourBarRt;
        readonly TextMeshProUGUI[] vigourScoreLabels = new TextMeshProUGUI[VigourAttempts];
        TextMeshProUGUI vigourHintLabel;
        float vigourMinY, vigourMaxY, vigourY, vigourDir = 1f;
        int vigourAttemptIdx, vigourTotal;
        bool vigourActive;

        // Movie player
        RectTransform movieOverlay;
        RawImage movieImage;
        VideoPlayer moviePlayer;
        RenderTexture movieRT;
        Action movieOnDone;
        bool moviePlaying, moviePreparing;
        float moviePrepareElapsed, movieEndHold;
        readonly HashSet<int> seenTrialMovies = new();
        readonly System.Random rng = new();

        internal void Bind(PetAssetCache assets, TMP_FontAsset font, MainHudController owner,
            GameFlowManager session, OfficialClassicPopupController popup, Action openGetXiaoYan = null)
        {
            onOpenGetXiaoYan = openGetXiaoYan;
            base.Bind(assets, font, owner, session, null, popup);
        }

        protected override void BuildFrame(RectTransform frame) => Art(frame, "start_bg");

        protected override void Build(RectTransform modern)
        {
            Art(core, "start_btn_close", Close);
            Art(core, "start_btn_getxiaoyan", () => { Close(); onOpenGetXiaoYan?.Invoke(); });
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                startTrialBtns[i] = Art(core, $"start_btn_trial_{i}", () => OpenTrial(idx));
                startPassStamps[i] = Art(core, $"start_pass_{i}");
                startPassStamps[i].raycastTarget = false;
            }
            startEvolveBtn = Art(core, "start_btn_evolve", OnClickEvolveLongYan);

            var hintRt = Node(core, "StartHint", 540, 1055, 840, 44);
            startHintLabel = Label(hintRt, "", 24f, dark: false);
            startHintLabel.color = new Color32(255, 236, 150, 255);
            RuntimeChineseFont.ApplyCrispStyle(startHintLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.22f, 0.05f, 0.02f, 1f), outlineWidth: 0.26f, withShadow: false);
        }

        protected override void Refresh()
        {
            if (Save == null) return;
            for (int i = 0; i < 4; i++)
            {
                bool unlocked = IsXiaoYanTrialUnlocked(Save, i);
                bool cleared = IsXiaoYanTrialCleared(Save, i);
                if (startTrialBtns[i] != null)
                    startTrialBtns[i].color = unlocked ? Color.white : new Color(0.45f, 0.45f, 0.45f, 0.9f);
                if (startPassStamps[i] != null)
                    startPassStamps[i].gameObject.SetActive(cleared);
            }
            bool allClear = AreAllXiaoYanTrialsCleared(Save);
            bool evolved = HasEvolvedLongYan(Save);
            if (startEvolveBtn != null)
                startEvolveBtn.color = allClear && !evolved ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f);
            if (startHintLabel != null)
            {
                startHintLabel.text = evolved
                    ? "已完成龙炎战神进化！仍可重温各炼挑战与官方过场动画"
                    : allClear
                        ? "战神四炼全部通过！点击下方【进化龙炎】让小炎觉醒为五王龙炎！"
                        : $"进度：一炼 {GetXiaoYanTrial0Wins(Save)}/4 · 二炼 {GetXiaoYanTrial1Wins(Save)}/4 · 三炼 {GetXiaoYanTrial2Wins(Save)}/6 · 四炼 {(IsXiaoYanTrial3Cleared(Save) ? "1/1" : "0/1")}";
            }
            RefreshActiveTrialUI();
        }

        protected override void OnOpened()
        {
            HideSubOverlays();
            Refresh();
        }

        public override void Close()
        {
            StopMovie(invokeCallback: false);
            vigourActive = false;
            HideSubOverlays();
            base.Close();
        }

        public override bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (moviePlaying) { StopMovie(invokeCallback: true); return true; }
            if (vigourOverlay != null && vigourOverlay.gameObject.activeSelf) { CloseVigourMinigame(); return true; }
            if (noPetOverlay != null && noPetOverlay.gameObject.activeSelf) { noPetOverlay.gameObject.SetActive(false); return true; }
            if (AnyTrialOpen()) { HideSubOverlays(); Refresh(); return true; }
            Close();
            return true;
        }

        bool AnyTrialOpen() =>
            (trial0Overlay != null && trial0Overlay.gameObject.activeSelf)
            || (trial1Overlay != null && trial1Overlay.gameObject.activeSelf)
            || (trial2Overlay != null && trial2Overlay.gameObject.activeSelf)
            || (trial3Overlay != null && trial3Overlay.gameObject.activeSelf);

        void HideSubOverlays()
        {
            if (trial0Overlay != null) trial0Overlay.gameObject.SetActive(false);
            if (trial1Overlay != null) trial1Overlay.gameObject.SetActive(false);
            if (trial2Overlay != null) trial2Overlay.gameObject.SetActive(false);
            if (trial3Overlay != null) trial3Overlay.gameObject.SetActive(false);
            if (vigourOverlay != null) vigourOverlay.gameObject.SetActive(false);
            if (noPetOverlay != null) noPetOverlay.gameObject.SetActive(false);
        }

        // XiaoYanEvolve.onClickSp opens only the current trial directly.
        internal void OpenFromStone(int index)
        {
            Open();
            if (Save != null && !HasEvolvedLongYan(Save) && IsXiaoYanTrialUnlocked(Save, index)
                && !IsXiaoYanTrialCleared(Save, index))
                OpenTrial(index);
        }

        void OpenTrial(int idx, bool skipIntroMovie = false)
        {
            if (Save == null) return;
            if (!IsXiaoYanTrialUnlocked(Save, idx))
            {
                Message($"请先通过第 {idx} 炼，再解锁第 {idx + 1} 炼挑战！");
                return;
            }
            Action show = () =>
            {
                HideSubOverlays();
                RectTransform ov = idx switch
                {
                    0 => EnsureTrial0(),
                    1 => EnsureTrial1(),
                    2 => EnsureTrial2(),
                    _ => EnsureTrial3()
                };
                ov.SetAsLastSibling();
                ov.gameObject.SetActive(true);
                RefreshActiveTrialUI();
            };
            if (!skipIntroMovie && seenTrialMovies.Add(idx))
                PlayMovie(TrialMovieName(idx), show);
            else
                show();
        }

        static string TrialMovieName(int idx) => idx switch
        {
            0 => "FirstlyMovie",
            1 => "SecondMovie",
            2 => "ThirdMovie",
            _ => "FourthMovie"
        };

        // --- Trial 0: 第一炼 · 力量之炼 (免费抽回合 4-7 + 4胜) ---
        RectTransform EnsureTrial0()
        {
            if (trial0Overlay != null) return trial0Overlay;
            trial0Overlay = Overlay("Trial0Overlay", Color.black);
            Art(trial0Overlay, "first_bg");
            Art(trial0Overlay, "first_btn_close", () => { trial0Overlay.gameObject.SetActive(false); Refresh(); });
            Art(trial0Overlay, "first_btn_movie", () => PlayMovie("FirstlyMovie", null));
            for (int i = 0; i < 4; i++)
            {
                t0VicsOff[i] = Art(trial0Overlay, $"first_vic_{i}_off");
                t0VicsOn[i] = Art(trial0Overlay, $"first_vic_{i}_on");
                t0VicsOff[i].raycastTarget = t0VicsOn[i].raycastTarget = false;
            }
            for (int i = 0; i < 3; i++)
            {
                t0Rounds[i] = Art(trial0Overlay, $"first_round_{i}");
                t0Rounds[i].raycastTarget = false;
            }
            // Official mcConfirm frame 2 contains both left ReRoll (重抽) and right Challenge (开始挑战).
            var chalArt = Art(trial0Overlay, "first_btn_challenge");
            chalArt.raycastTarget = false;
            var cn = Nodes["first_btn_challenge"];
            float cx = (float)cn["x"], cy = (float)cn["y"], cw = (float)cn["w"], ch = (float)cn["h"];
            var rollHit = Node(trial0Overlay, "T0RollHit", cx, cy, cw * 0.34f, ch);
            Picture(rollHit, null, () =>
            {
                int rolled = rng.Next(4, 8);
                SetXiaoYanTrial0RolledRounds(Save, rolled);
                flow.SaveActive();
                RefreshActiveTrialUI();
                Message($"免费抽取回合成功：本场限 {rolled} 回合内击败烈焰试炼！");
            }).color = Color.clear;
            var fightHit = Node(trial0Overlay, "T0FightHit", cx + cw * 0.34f, cy, cw * 0.66f, ch);
            Picture(fightHit, null, () => LaunchTrialBattle(0)).color = Color.clear;

            var rt = Node(trial0Overlay, "T0Info", 640, 1020, 680, 48);
            t0InfoLabel = Label(rt, "", 26f, dark: false);
            t0InfoLabel.color = new Color32(255, 232, 110, 255);
            RuntimeChineseFont.ApplyCrispStyle(t0InfoLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.22f, 0.05f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: false);
            return trial0Overlay;
        }

        // --- Trial 1: 第二炼 · 意志之炼 (蓄力小游戏 + 4胜) ---
        RectTransform EnsureTrial1()
        {
            if (trial1Overlay != null) return trial1Overlay;
            trial1Overlay = Overlay("Trial1Overlay", Color.black);
            Art(trial1Overlay, "second_bg");
            Art(trial1Overlay, "second_btn_close", () => { trial1Overlay.gameObject.SetActive(false); Refresh(); });
            Art(trial1Overlay, "second_btn_movie", () => PlayMovie("SecondMovie", null));
            for (int i = 0; i < 4; i++)
            {
                t1VicsOn[i] = Art(trial1Overlay, $"second_vic_{i}_on");
                t1VicsOn[i].raycastTarget = false;
            }
            var vigBtn = Art(trial1Overlay, "second_btn_vigour", OpenVigourMinigame);
            vigBtn.rectTransform.anchoredPosition += new Vector2(-210f, 0f);
            Art(trial1Overlay, "second_btn_challenge", () => LaunchTrialBattle(1));

            var rt = Node(trial1Overlay, "T1Info", 560, 1020, 820, 48);
            t1InfoLabel = Label(rt, "", 26f, dark: false);
            t1InfoLabel.color = new Color32(255, 232, 110, 255);
            RuntimeChineseFont.ApplyCrispStyle(t1InfoLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.22f, 0.05f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: false);
            return trial1Overlay;
        }

        // --- Trial 2: 第三炼 · 勇气之炼 (6胜) ---
        RectTransform EnsureTrial2()
        {
            if (trial2Overlay != null) return trial2Overlay;
            trial2Overlay = Overlay("Trial2Overlay", Color.black);
            Art(trial2Overlay, "third_bg");
            Art(trial2Overlay, "third_btn_close", () => { trial2Overlay.gameObject.SetActive(false); Refresh(); });
            Art(trial2Overlay, "third_btn_movie", () => PlayMovie("ThirdMovie", null));
            for (int i = 0; i < 6; i++)
            {
                t2SealsOff[i] = Art(trial2Overlay, $"third_s{i}_off");
                t2SealsOn[i] = Art(trial2Overlay, $"third_s{i}_on");
                t2SealsOff[i].raycastTarget = t2SealsOn[i].raycastTarget = false;
            }
            Art(trial2Overlay, "third_btn_challenge", () => LaunchTrialBattle(2));
            Art(trial2Overlay, "third_btn_bag", () => hud.OpenPetBag());
            Art(trial2Overlay, "third_btn_formation", () => hud.OpenTactics());
            Art(trial2Overlay, "third_btn_warehouse", () => hud.OpenPetWarehouse());
            Art(trial2Overlay, "third_btn_heal", HealBagPets);

            var rt = Node(trial2Overlay, "T2Info", 640, 26, 660, 48);
            t2InfoLabel = Label(rt, "", 26f, dark: false);
            t2InfoLabel.color = new Color32(255, 232, 110, 255);
            RuntimeChineseFont.ApplyCrispStyle(t2InfoLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.22f, 0.05f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: false);
            return trial2Overlay;
        }

        // --- Trial 3: 第四炼 · 最终之炼 (战神龙炎终极对决) ---
        RectTransform EnsureTrial3()
        {
            if (trial3Overlay != null) return trial3Overlay;
            trial3Overlay = Overlay("Trial3Overlay", Color.black);
            Art(trial3Overlay, "fourth_bg");
            Art(trial3Overlay, "fourth_btn_close", () => { trial3Overlay.gameObject.SetActive(false); Refresh(); });
            Art(trial3Overlay, "fourth_btn_movie", () => PlayMovie("FourthMovie", null));
            Art(trial3Overlay, "fourth_btn_challenge", () => LaunchTrialBattle(3));
            Art(trial3Overlay, "fourth_btn_bag", () => hud.OpenPetBag());
            Art(trial3Overlay, "fourth_btn_formation", () => hud.OpenTactics());
            Art(trial3Overlay, "fourth_btn_warehouse", () => hud.OpenPetWarehouse());
            Art(trial3Overlay, "fourth_btn_heal", HealBagPets);

            var rt = Node(trial3Overlay, "T3Info", 580, 26, 780, 48);
            t3InfoLabel = Label(rt, "", 26f, dark: false);
            t3InfoLabel.color = new Color32(255, 232, 110, 255);
            RuntimeChineseFont.ApplyCrispStyle(t3InfoLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.22f, 0.05f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: false);
            return trial3Overlay;
        }

        void HealBagPets()
        {
            if (Save == null) return;
            foreach (var p in Save.OwnedPets)
                if (PlayerSaveProfile.IsActiveBagZone(p.StorageZone)) p.CurrentHp = p.MaxHp;
            flow.SaveActive();
            Message("背包内所有精灵已免费恢复至满血！");
        }

        void RefreshActiveTrialUI()
        {
            if (Save == null) return;
            if (trial0Overlay != null && trial0Overlay.gameObject.activeSelf)
            {
                int w = GetXiaoYanTrial0Wins(Save);
                int r = GetXiaoYanTrial0RolledRounds(Save);
                for (int i = 0; i < 4; i++)
                {
                    t0VicsOn[i].gameObject.SetActive(i < w);
                    t0VicsOff[i].gameObject.SetActive(i >= w);
                }
                int rIdx = r <= 4 ? 0 : r <= 5 ? 1 : 2;
                for (int i = 0; i < 3; i++) t0Rounds[i].gameObject.SetActive(i == rIdx);
                if (t0InfoLabel != null)
                    t0InfoLabel.text = $"第一炼进度：{w}/{XiaoYanTrial0NeedWins} 胜 · 当前回合上限：{r} 回合（单机无限重抽）";
            }
            if (trial1Overlay != null && trial1Overlay.gameObject.activeSelf)
            {
                int w = GetXiaoYanTrial1Wins(Save);
                int v = GetXiaoYanTrial1Vigour(Save);
                int buff = GetXiaoYanTrial1VigourBuffBp(Save) / 100;
                for (int i = 0; i < 4; i++) t1VicsOn[i].gameObject.SetActive(i < w);
                if (t1InfoLabel != null)
                    t1InfoLabel.text = $"第二炼进度：{w}/{XiaoYanTrial1NeedWins} 胜 · 蓄力斗志：{v}/{XiaoYanTrial1MaxVigour}（出战伤害 +{buff}%）";
            }
            if (trial2Overlay != null && trial2Overlay.gameObject.activeSelf)
            {
                int w = GetXiaoYanTrial2Wins(Save);
                for (int i = 0; i < 6; i++)
                {
                    t2SealsOn[i].gameObject.SetActive(i < w);
                    t2SealsOff[i].gameObject.SetActive(i >= w);
                }
                if (t2InfoLabel != null)
                    t2InfoLabel.text = $"第三炼·勇气之炼进度：{w}/{XiaoYanTrial2NeedWins} 胜（击败 6 轮烈焰守卫解锁最终战神）";
            }
            if (trial3Overlay != null && trial3Overlay.gameObject.activeSelf && t3InfoLabel != null)
            {
                t3InfoLabel.text = IsXiaoYanTrial3Cleared(Save)
                    ? "第四炼已通关！返回主界面即可进化【龙炎】（可无限次重温终极对决）"
                    : "第四炼·最终之炼：击败 Lv.100 战神龙炎（推荐使用 BOSS 阵 / 忍者神喵克星队）！";
            }
        }

        // --- Trial 1 Official Timing-Bar Vigour Minigame ---
        void OpenVigourMinigame()
        {
            if (vigourOverlay == null)
            {
                vigourOverlay = Overlay("VigourOverlay", new Color(0f, 0f, 0f, 0.72f));
                Art(vigourOverlay, "vigour_bg");
                Art(vigourOverlay, "vigour_btn_leave", CloseVigourMinigame);
                var barImg = Art(vigourOverlay, "vigour_bar");
                barImg.raycastTarget = false;
                vigourBarRt = barImg.rectTransform;
                vigourMinY = (float)layout["vigourBarMinY"];
                vigourMaxY = (float)layout["vigourBarMaxY"];

                var boxes = (JArray)layout["vigourNumBoxes"];
                for (int i = 0; i < VigourAttempts; i++)
                {
                    var rt = Box(vigourOverlay, $"VigNum_{i}", boxes[i]);
                    var lbl = Label(rt, "0", 34f, dark: false);
                    lbl.color = new Color32(255, 232, 64, 255);
                    RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                        outlineColor: new Color(0.2f, 0.05f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: false);
                    vigourScoreLabels[i] = lbl;
                }

                // Full-panel click area to stop bar (in addition to Spacebar)
                var hitRt = Node(vigourOverlay, "StopHit", 650, 160, 620, 740);
                Picture(hitRt, null, OnVigourStopPress).color = Color.clear;

                var hRt = Node(vigourOverlay, "VigHint", 540, 960, 840, 52);
                vigourHintLabel = Label(hRt, "按【空格键】或【点击蓄力条】锁定高区斗志（共 3 次，越靠上斗志越高！）", 26f, dark: false);
                vigourHintLabel.color = new Color32(255, 240, 140, 255);
                RuntimeChineseFont.ApplyCrispStyle(vigourHintLabel, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.18f, 0.04f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: false);
            }

            vigourAttemptIdx = 0;
            vigourTotal = 0;
            vigourY = vigourMaxY;
            vigourDir = -1f;
            vigourActive = true;
            for (int i = 0; i < VigourAttempts; i++) vigourScoreLabels[i].text = "-";
            vigourOverlay.SetAsLastSibling();
            vigourOverlay.gameObject.SetActive(true);
        }

        void OnVigourStopPress()
        {
            if (!vigourActive || vigourAttemptIdx >= VigourAttempts) return;
            // Higher on bar (smaller Y) = higher score (20..100 per press)
            float norm = 1f - Mathf.Clamp01((vigourY - vigourMinY) / Mathf.Max(1f, vigourMaxY - vigourMinY));
            int gained = Mathf.Clamp(Mathf.RoundToInt(20f + norm * 80f), 20, 100);
            vigourScoreLabels[vigourAttemptIdx].text = gained.ToString();
            vigourTotal += gained;
            vigourAttemptIdx++;
            if (vigourAttemptIdx >= VigourAttempts)
            {
                vigourActive = false;
                SetXiaoYanTrial1Vigour(Save, vigourTotal);
                flow.SaveActive();
                int buff = GetXiaoYanTrial1VigourBuffBp(Save) / 100;
                Message($"蓄力完成！本次获得 {vigourTotal} 斗志，当前最高增益：伤害 +{buff}%！");
                CloseVigourMinigame();
            }
        }

        void CloseVigourMinigame()
        {
            vigourActive = false;
            if (vigourOverlay != null) vigourOverlay.gameObject.SetActive(false);
            RefreshActiveTrialUI();
        }

        // --- Real BattleEngineV1 Launch & Post-Battle Return ---
        void LaunchTrialBattle(int trialIdx)
        {
            if (Save == null) return;
            int[] enemyUnits;
            int[] enemyLevels;
            bool[] isBoss;
            int[] bossHpBp;
            int[] bossAtkBp;
            string formB;
            string title;
            int roundLimit = 0;
            int extraDmgBp = 0;

            switch (trialIdx)
            {
                case 0:
                {
                    int w = GetXiaoYanTrial0Wins(Save);
                    roundLimit = GetXiaoYanTrial0RolledRounds(Save);
                    title = $"龙炎·第一炼（{w + 1}/{XiaoYanTrial0NeedWins}）";
                    formB = "P";
                    enemyUnits = new[] { 0, 0, XiaoYanUnitId, 0, 0 };
                    enemyLevels = new[] { 0, 0, 80 + w * 4, 0, 0 };
                    isBoss = new[] { false, false, true, false, false };
                    bossHpBp = new[] { 10000, 10000, 22000 + w * 3000, 10000, 10000 };
                    bossAtkBp = new[] { 10000, 10000, 10500, 10000, 10000 };
                    break;
                }
                case 1:
                {
                    int w = GetXiaoYanTrial1Wins(Save);
                    extraDmgBp = GetXiaoYanTrial1VigourBuffBp(Save);
                    title = $"龙炎·第二炼（{w + 1}/{XiaoYanTrial1NeedWins}）";
                    formB = "D";
                    enemyUnits = new[] { 0, 0, XiaoYanUnitId, 0, 0 };
                    enemyLevels = new[] { 0, 0, 86 + w * 3, 0, 0 };
                    isBoss = new[] { false, false, true, false, false };
                    bossHpBp = new[] { 10000, 10000, 28000 + w * 4000, 10000, 10000 };
                    bossAtkBp = new[] { 10000, 10000, 11500, 10000, 10000 };
                    break;
                }
                case 2:
                {
                    int w = GetXiaoYanTrial2Wins(Save);
                    title = $"龙炎·第三炼（{w + 1}/{XiaoYanTrial2NeedWins}）";
                    formB = "G";
                    enemyUnits = new[] { 0, 0, LongYanUnitId, 0, 0 };
                    enemyLevels = new[] { 0, 0, 85 + w * 2, 0, 0 };
                    isBoss = new[] { false, false, true, false, false };
                    bossHpBp = new[] { 10000, 10000, 24000 + w * 2500, 10000, 10000 };
                    bossAtkBp = new[] { 10000, 10000, 11000 + w * 400, 10000, 10000 };
                    break;
                }
                default:
                {
                    title = "龙炎·第四炼（最终战神对决）";
                    formB = "P";
                    enemyUnits = new[] { 0, 0, LongYanUnitId, 0, 0 };
                    enemyLevels = new[] { 0, 0, 100, 0, 0 };
                    isBoss = new[] { false, false, true, false, false };
                    bossHpBp = new[] { 10000, 10000, 32000, 10000, 10000 };
                    bossAtkBp = new[] { 10000, 10000, 12500, 10000, 10000 };
                    break;
                }
            }

            uint seed = (uint)(20130912 + trialIdx * 100 + GetXiaoYanTrial0Wins(Save) + GetXiaoYanTrial1Wins(Save) + GetXiaoYanTrial2Wins(Save));
            var request = flow.CreateBattleRequestFromSave($"xiaoyanevolve_trial_{trialIdx}", title,
                Save.CurrentMapId, formB, enemyUnits, enemyLevels, seed, preferBossTactics: true);
            if (!Array.Exists(request.TeamAUnitIds, id => id != 0))
            {
                Message("出战阵型为空或精灵全员阵亡！请先在战术/精灵背包补血布阵。");
                return;
            }
            request.TeamBIsBoss = isBoss;
            request.TeamBBossHpMultiplierBP = bossHpBp;
            request.TeamBBossAttackMultiplierBP = bossAtkBp;
            request.RoundLimitOverride = roundLimit;
            request.TeamAExtraDamageBp = extraDmgBp;
            request.ReturnSceneName = GameFlowManager.WorldSceneName;
            request.ReturnToPanel = PanelId;
            request.ChallengeTopicId = PanelId;
            request.ChallengeStageIndex = trialIdx;
            request.RewardsOnWin.Add(RewardEntry.Currency(CurrencyIds.Gold, trialIdx == 3 ? 3000 : 1200, "金币"));
            flow.LaunchBattleScene(request);
        }

        public void ResumeAfterBattle(int trialIdx, bool victory)
        {
            Open();
            if (victory && trialIdx is >= 0 and <= 3)
            {
                RecordXiaoYanTrialWin(Save, trialIdx);
                flow.SaveActive();
                Refresh();
                if (IsXiaoYanTrialCleared(Save, trialIdx))
                {
                    Message(trialIdx == 3
                        ? "恭喜通过第四炼！战神四炼全部完成，现在可以进化龙炎！"
                        : $"恭喜通过第 {trialIdx + 1} 炼！已解锁下一炼挑战！");
                    return;
                }
            }
            if (trialIdx is >= 0 and <= 3)
                OpenTrial(trialIdx, skipIntroMovie: true);
            if (!victory)
                Message("本场挑战惜败，可以补血调整 BOSS 克星阵型后继续挑战！");
        }

        void OnClickEvolveLongYan()
        {
            if (Save == null) return;
            if (HasEvolvedLongYan(Save))
            {
                Message("你已经拥有通过战神四炼进化的龙炎了！");
                return;
            }
            if (!AreAllXiaoYanTrialsCleared(Save))
            {
                Message("请先依次通过全部【战神四炼】后再进行龙炎进化！");
                return;
            }
            var targetPet = FindEvolvableXiaoYan(Save);
            if (targetPet == null)
            {
                OpenNoPetModal();
                return;
            }
            var before8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, targetPet.InstanceId).Final;
            if (!TryEvolveXiaoYanToLongYan(Save, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                out var evolved, out var err))
            {
                Message(err ?? "暂无法进化龙炎。");
                return;
            }
            flow.SaveActive();
            Refresh();
            var after8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, evolved.InstanceId).Final;
            PlayMovie("EvolveMovie", () =>
            {
                if (classicPopup != null && evolved != null)
                    classicPopup.ShowPetEvolution(XiaoYanUnitId, LongYanUnitId, evolved.Level, before8, after8, Refresh);
                else Message("恭喜！小炎已进化为初代五王【龙炎】！");
            });
        }

        void OpenNoPetModal()
        {
            if (noPetOverlay == null)
            {
                noPetOverlay = Overlay("NoPetOverlay", new Color(0f, 0f, 0f, 0.68f));
                Art(noPetOverlay, "nopet_bg");
                Art(noPetOverlay, "nopet_btn_close", () => noPetOverlay.gameObject.SetActive(false));
                Art(noPetOverlay, "nopet_btn_get", () => { noPetOverlay.gameObject.SetActive(false); Close(); onOpenGetXiaoYan?.Invoke(); });
                Art(noPetOverlay, "nopet_btn_warehouse", () => { noPetOverlay.gameObject.SetActive(false); hud.OpenPetWarehouse(); });
            }
            noPetOverlay.SetAsLastSibling();
            noPetOverlay.gameObject.SetActive(true);
        }

        void Update()
        {
            UpdateMovie();
            if (!vigourActive || vigourBarRt == null) return;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            float speed = 980f + vigourAttemptIdx * 220f;
            vigourY += vigourDir * speed * dt;
            if (vigourY <= vigourMinY) { vigourY = vigourMinY; vigourDir = 1f; }
            else if (vigourY >= vigourMaxY) { vigourY = vigourMaxY; vigourDir = -1f; }
            vigourBarRt.anchoredPosition = new Vector2(vigourBarRt.anchoredPosition.x, -vigourY);
            if (Input.GetKeyDown(KeyCode.Space))
                OnVigourStopPress();
        }

        // === Embedded 1920x1120 H.264 Cutscene Player ===
        void EnsureMovieOverlay()
        {
            if (movieOverlay != null) return;
            movieOverlay = Overlay("MovieOverlay", Color.black);
            var vidRt = Node(movieOverlay, "VideoFrame", 0, 0, StageW, StageH);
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

            var skipRt = Node(movieOverlay, "SkipMovie", 1740, 4, 178, 86);
            Picture(skipRt, null, () => StopMovie(invokeCallback: true)).color = Color.clear;
            movieOverlay.gameObject.SetActive(false);
        }

        void PlayMovie(string movieName, Action onDone)
        {
            StopMovie(invokeCallback: false);
            string fullPath = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(),
                "ui", "challenges", "xiaoyanevolve", "movies", movieName + ".mp4");
            if (!File.Exists(fullPath)) { onDone?.Invoke(); return; }
            EnsureMovieOverlay();
            if (movieRT == null || !movieRT.IsCreated())
            {
                if (movieRT != null) Destroy(movieRT);
                movieRT = new RenderTexture(1920, 1120, 0, RenderTextureFormat.ARGB32)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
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

        void OnMovieError(VideoPlayer src, string msg) => StopMovie(invokeCallback: true);

        void UpdateMovie()
        {
            if (!moviePlaying) return;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            if (moviePreparing)
            {
                moviePrepareElapsed += dt;
                if (moviePrepareElapsed > 5f) StopMovie(invokeCallback: true);
                return;
            }
            if (movieEndHold >= 0f)
            {
                movieEndHold -= dt;
                if (movieEndHold <= 0f) StopMovie(invokeCallback: true);
            }
        }

        void StopMovie(bool invokeCallback)
        {
            var cb = movieOnDone;
            movieOnDone = null;
            moviePlaying = false;
            moviePreparing = false;
            movieEndHold = -1f;
            if (moviePlayer != null) moviePlayer.Stop();
            if (movieImage != null) movieImage.enabled = false;
            if (movieOverlay != null) movieOverlay.gameObject.SetActive(false);
            if (invokeCallback) cb?.Invoke();
        }

        void OnDestroy()
        {
            if (moviePlayer != null)
            {
                moviePlayer.prepareCompleted -= OnMoviePrepared;
                moviePlayer.loopPointReached -= OnMovieEnded;
                moviePlayer.errorReceived -= OnMovieError;
                moviePlayer.Stop();
            }
            if (movieRT != null) { movieRT.Release(); Destroy(movieRT); movieRT = null; }
        }
    }
}
