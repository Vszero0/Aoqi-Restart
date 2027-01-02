using System;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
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
    /// <summary>
    /// 1:1 Official Flash 诺亚传奇试炼 (interactext/nuoyatraining).
    /// - MainPanel (226): faithful radiant 诺亚 on altar + hover official tips skill panel +
    ///   exact official exchange rates (15 传奇光轮→1 诺亚纹章, 15 诺亚纹章→诺亚之心).
    /// - Boss Room (scene/anneallimit + BattleTopBar 651 + live animated Action70496 GiantBoss):
    ///   1,250,000 cumulative HP over 5 fights/round, 7 official damage milestones, gold Bless Lv.0-5.
    /// </summary>
    public sealed class NuoyaTrainingPanelController : FiveKingPanel
    {
        // === SECTION MAP === Build → RefreshMain → ArenaOverlay (anneallimit + Action70496) → Bless/Guide/Stats → LaunchBossBattle → ResumeAfterBattle → Movie
        protected override string PanelId => "nuoyatraining";
        protected override string AssetFolder => "ui/challenges/nuoyatraining";

        const float StageW = 1920f, StageH = 1120f;

        Action onOpenXiaoNuoGet;
        TextMeshProUGUI mainEmblemLabel, mainCrystalLabel;
        Image mainStartBtn, mainContinueBtn, mainExHeartBtn, mainExEmblemBtn;
        Image mainTipsCard;

        // Live GiantBoss Boss Room overlay (scene/anneallimit + official BattleTopBar + animated Action70496)
        RectTransform arenaOverlay, statsOverlay, guideOverlay, blessOverlay, movieOverlay;
        Image arenaBloodFill, arenaDmgFill, arenaBossImg;
        float bloodMaxW, dmgMaxH;
        TextMeshProUGUI arenaHpText, arenaDmgText, arenaFightsText, arenaBlessText;
        TextMeshProUGUI statsDmgLabel, statsEmblemLabel, statsCrystalLabel;
        TextMeshProUGUI blessCurLvLabel, blessCurPerLabel, blessNextLvLabel, blessNextPerLabel, blessCostLabel;

        // Animated Action70496 GiantBoss idle frames (explicitly destroyed in OnDestroy)
        Texture2D giantBossAtlasTex;
        readonly List<Sprite> giantBossIdleFrames = new();
        float giantBossFps = 12f;
        float giantBossAnimTime;

        RawImage movieImage;
        VideoPlayer moviePlayer;
        RenderTexture movieRT;
        Action movieOnDone;
        bool moviePlaying, moviePreparing;
        float moviePrepareElapsed, movieEndHold;
        bool seenIntroMovie;

        internal void Bind(PetAssetCache assets, TMP_FontAsset font, MainHudController owner,
            GameFlowManager session, OfficialClassicPopupController popup, Action openXiaoNuoGet = null)
        {
            onOpenXiaoNuoGet = openXiaoNuoGet;
            base.Bind(assets, font, owner, session, null, popup);
        }

        protected override void BuildFrame(RectTransform frame) => Art(frame, "main_bg");

        protected override void Build(RectTransform modern)
        {
            Art(core, "main_btn_close", Close);
            mainStartBtn = Art(core, "main_btn_start", OpenBossArena);
            mainContinueBtn = Art(core, "main_btn_continue", OpenBossArena);
            mainExEmblemBtn = Art(core, "main_btn_ex_emblem", OnExchangeEmblem);
            mainExHeartBtn = Art(core, "main_btn_ex_heart", OnClickEvolveNuoya);

            var emBox = Box(core, "MainEmblem", layout["mainEmblemText"]);
            mainEmblemLabel = Label(emBox, "0", 28f, dark: false);
            mainEmblemLabel.color = new Color32(255, 232, 64, 255);
            RuntimeChineseFont.ApplyCrispStyle(mainEmblemLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.12f, 0.08f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: false);

            var crBox = Box(core, "MainCrystal", layout["mainCrystalText"]);
            mainCrystalLabel = Label(crBox, "0", 28f, dark: false);
            mainCrystalLabel.color = new Color32(120, 236, 255, 255);
            RuntimeChineseFont.ApplyCrispStyle(mainCrystalLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.05f, 0.12f, 0.26f, 1f), outlineWidth: 0.28f, withShadow: false);

            // Official hover hitbox over 诺亚 standing on the right golden altar -> reveals official `tips` skill panel
            var nuoyaHoverRt = Node(core, "NuoyaAltarHover", 1040, 140, 520, 670);
            var nuoyaHoverImg = nuoyaHoverRt.gameObject.AddComponent<Image>();
            nuoyaHoverImg.color = Color.clear;
            nuoyaHoverImg.raycastTarget = true;

            mainTipsCard = Art(core, "main_tips_card");
            mainTipsCard.raycastTarget = false;
            mainTipsCard.gameObject.SetActive(false);

            var trig = nuoyaHoverRt.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ =>
            {
                if (mainTipsCard != null)
                {
                    mainTipsCard.transform.SetAsLastSibling();
                    mainTipsCard.gameObject.SetActive(true);
                }
            });
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ =>
            {
                if (mainTipsCard != null) mainTipsCard.gameObject.SetActive(false);
            });
            trig.triggers.Add(enter);
            trig.triggers.Add(exit);
        }

        protected override void Refresh()
        {
            if (Save == null) return;
            int emblems = GetNuoyaEmblems(Save);
            int crystals = GetNuoyaCrystals(Save);
            int roundDmg = GetNuoyaRoundDamage(Save);
            bool inProgress = roundDmg > 0 || GetNuoyaRoundFightsUsed(Save) > 0;
            bool evolved = HasEvolvedNuoya(Save);

            if (mainEmblemLabel != null) mainEmblemLabel.text = emblems.ToString();
            if (mainCrystalLabel != null) mainCrystalLabel.text = crystals.ToString();
            if (mainStartBtn != null) mainStartBtn.gameObject.SetActive(!inProgress);
            if (mainContinueBtn != null) mainContinueBtn.gameObject.SetActive(inProgress);
            if (mainExEmblemBtn != null)
                mainExEmblemBtn.color = crystals >= NuoyaCrystalPerEmblem ? Color.white : new Color(0.68f, 0.68f, 0.68f, 1f);
            if (mainExHeartBtn != null)
                mainExHeartBtn.color = !evolved && emblems >= NuoyaEmblemPerHeart ? Color.white : new Color(0.65f, 0.65f, 0.65f, 1f);

            RefreshArenaUI();
        }

        protected override void OnOpened()
        {
            if (mainTipsCard != null) mainTipsCard.gameObject.SetActive(false);
            HideSubOverlays();
            Refresh();
            if (!seenIntroMovie)
            {
                seenIntroMovie = true;
                PlayMovie("IntroduceMv", Refresh);
            }
        }

        public override void Close()
        {
            if (mainTipsCard != null) mainTipsCard.gameObject.SetActive(false);
            StopMovie(invokeCallback: false);
            HideSubOverlays();
            base.Close();
        }

        public override bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (moviePlaying) { StopMovie(invokeCallback: true); return true; }
            if (statsOverlay != null && statsOverlay.gameObject.activeSelf) { OnConfirmSettleRound(); return true; }
            if (blessOverlay != null && blessOverlay.gameObject.activeSelf) { blessOverlay.gameObject.SetActive(false); return true; }
            if (guideOverlay != null && guideOverlay.gameObject.activeSelf) { guideOverlay.gameObject.SetActive(false); return true; }
            if (arenaOverlay != null && arenaOverlay.gameObject.activeSelf) { arenaOverlay.gameObject.SetActive(false); Refresh(); return true; }
            Close();
            return true;
        }

        void HideSubOverlays()
        {
            if (arenaOverlay != null) arenaOverlay.gameObject.SetActive(false);
            if (statsOverlay != null) statsOverlay.gameObject.SetActive(false);
            if (guideOverlay != null) guideOverlay.gameObject.SetActive(false);
            if (blessOverlay != null) blessOverlay.gameObject.SetActive(false);
        }

        void OpenBossArena()
        {
            if (mainTipsCard != null) mainTipsCard.gameObject.SetActive(false);
            EnsureArenaOverlay();
            arenaOverlay.SetAsLastSibling();
            arenaOverlay.gameObject.SetActive(true);
            RefreshArenaUI();
            if (IsNuoyaRoundPendingSettle(Save))
                OpenStatsModal();
        }

        void LoadGiantBossIdleFrames()
        {
            if (giantBossIdleFrames.Count > 0) return;
            string unitDir = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "units", NuoyaGiantBossVisualId.ToString());
            string pngPath = Path.Combine(unitDir, "actions_atlas.png");
            string jsonPath = Path.Combine(unitDir, "actions_atlas.json");
            if (!File.Exists(pngPath) || !File.Exists(jsonPath)) return;
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
                if (!tex.LoadImage(File.ReadAllBytes(pngPath))) { Destroy(tex); return; }
                giantBossAtlasTex = tex;
                var root = JObject.Parse(File.ReadAllText(jsonPath));
                var idle = root["clips"]?["idle"] as JObject;
                if (idle == null) return;
                giantBossFps = Math.Max(6f, (float?)idle["fps"] ?? 12f);
                var frames = idle["frames"] as JArray;
                if (frames == null) return;
                int th = tex.height;
                foreach (var f in frames)
                {
                    var r = f["rect"] as JArray;
                    if (r == null || r.Count < 4) continue;
                    int x = (int)r[0], y = (int)r[1], w = (int)r[2], h = (int)r[3];
                    int unityY = th - y - h;
                    if (x < 0 || unityY < 0 || x + w > tex.width || unityY + h > th) continue;
                    giantBossIdleFrames.Add(Sprite.Create(tex, new Rect(x, unityY, w, h), new Vector2(0.5f, 0f), 100f));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NuoyaTraining] Failed to load Action70496 idle frames: {ex.Message}");
            }
        }

        void EnsureArenaOverlay()
        {
            if (arenaOverlay != null) return;
            arenaOverlay = Overlay("NuoyaArenaOverlay", new Color(0.03f, 0.06f, 0.14f, 1f));

            // Official Boss Trial Room backdrop (scene/anneallimit.swf -> maps/anneallimit.png)
            var bgSprite = cache.LoadExternalSprite("maps/anneallimit.png");
            var bgRt = Node(arenaOverlay, "ArenaBg", 0, 0, StageW, StageH);
            var bgImg = bgRt.gameObject.AddComponent<Image>();
            bgImg.sprite = bgSprite;
            bgImg.raycastTarget = false;

            // Live animated Action70496 GiantBoss standing on the platform (official NuoYaTrainingManager.addBoss: x=619, y=350, rotationY=180)
            LoadGiantBossIdleFrames();
            var bossRt = Node(arenaOverlay, "GiantBossCenter", 820, 210, 580, 680);
            bossRt.pivot = new Vector2(0.5f, 0.5f);
            var fallbackSpr = cache.LoadExternalSprite("units/70496/portrait.png") ?? cache.LoadExternalSprite("units/1001/portrait.png");
            arenaBossImg = Picture(bossRt, giantBossIdleFrames.Count > 0 ? giantBossIdleFrames[0] : fallbackSpr, LaunchGiantBossBattle);
            arenaBossImg.preserveAspect = true;
            // Face left matching official Flash rotationY = 180
            bossRt.localScale = new Vector3(-1f, 1f, 1f);

            // Official BattleTopBar HUD on top
            Art(arenaOverlay, "topbar_bg");
            Art(arenaOverlay, "topbar_btn_bag", () => hud.OpenPetBag());
            Art(arenaOverlay, "topbar_btn_formation", () => hud.OpenTactics());
            Art(arenaOverlay, "topbar_btn_warehouse", () => hud.OpenPetWarehouse());
            Art(arenaOverlay, "topbar_btn_guide", OpenGuideModal);
            Art(arenaOverlay, "topbar_btn_bless", OpenBlessModal);
            Art(arenaOverlay, "topbar_btn_leave", () => { arenaOverlay.gameObject.SetActive(false); Refresh(); });

            // Official Boss Blood Track (`topbar_blood_bar` track border + crisp crimson inner fill)
            var bloodNode = Nodes["topbar_blood_bar"];
            float bx = (float)bloodNode["x"], by = (float)bloodNode["y"], bw = (float)bloodNode["w"], bh = (float)bloodNode["h"];
            var trackImg = Art(arenaOverlay, "topbar_blood_bar");
            trackImg.raycastTarget = false;

            bloodMaxW = Math.Max(4f, bw - 8f);
            var fillRt = Node(arenaOverlay, "BloodFill", bx + 4f, by + 4f, bloodMaxW, Math.Max(4f, bh - 8f));
            arenaBloodFill = fillRt.gameObject.AddComponent<Image>();
            arenaBloodFill.color = new Color32(218, 36, 36, 255);
            arenaBloodFill.raycastTarget = false;

            var hpRt = Node(arenaOverlay, "HpText", bx, by - 4, bw, bh + 8);
            arenaHpText = Label(hpRt, "1,250,000 / 1,250,000", 26f, dark: false);
            arenaHpText.color = Color.white;
            RuntimeChineseFont.ApplyCrispStyle(arenaHpText, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.18f, 0.02f, 0.04f, 1f), outlineWidth: 0.28f, withShadow: false);

            // Vertical 7-milestone damage fill bar
            var dmgNode = Nodes["topbar_dmg_bar"];
            dmgMaxH = (float)dmgNode["h"];
            arenaDmgFill = Art(arenaOverlay, "topbar_dmg_bar");
            arenaDmgFill.raycastTarget = false;

            var dmgRt = Node(arenaOverlay, "DmgTotalTxt", 1490, 96, 400, 62);
            arenaDmgText = Label(dmgRt, "0", 36f, dark: false);
            arenaDmgText.color = new Color32(255, 224, 60, 255);
            RuntimeChineseFont.ApplyCrispStyle(arenaDmgText, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.28f, 0.04f, 0.02f, 1f), outlineWidth: 0.30f, withShadow: true);

            var fRt = Node(arenaOverlay, "FightsLeftTxt", 1630, 882, 230, 72);
            arenaFightsText = Label(fRt, "剩余 5/5 轮", 28f, dark: false);
            arenaFightsText.color = new Color32(255, 236, 110, 255);
            RuntimeChineseFont.ApplyCrispStyle(arenaFightsText, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.15f, 0.06f, 0.02f, 1f), outlineWidth: 0.28f, withShadow: false);

            var bRt = Node(arenaOverlay, "BlessInfoTxt", 520, 1020, 560, 48);
            arenaBlessText = Label(bRt, "传奇祝福 Lv.0（伤害 +0%） · 点击诺亚开战", 24f, dark: false);
            arenaBlessText.color = new Color32(160, 240, 255, 255);
            RuntimeChineseFont.ApplyCrispStyle(arenaBlessText, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.04f, 0.12f, 0.26f, 1f), outlineWidth: 0.26f, withShadow: false);
        }

        void RefreshArenaUI()
        {
            if (Save == null || arenaOverlay == null || !arenaOverlay.gameObject.activeSelf) return;
            int roundDmg = GetNuoyaRoundDamage(Save);
            int remHp = GetNuoyaRemainingBossHp(Save);
            int remFights = GetNuoyaRemainingFights(Save);
            int blessLv = GetNuoyaBlessLevel(Save);

            if (arenaBloodFill != null && bloodMaxW > 1f)
            {
                float r = Mathf.Clamp01((float)remHp / NuoyaBossMaxHp);
                arenaBloodFill.rectTransform.sizeDelta = new Vector2(bloodMaxW * r, arenaBloodFill.rectTransform.sizeDelta.y);
            }
            if (arenaDmgFill != null && dmgMaxH > 1f)
            {
                float r = Mathf.Clamp01((float)roundDmg / NuoyaBossMaxHp);
                arenaDmgFill.rectTransform.sizeDelta = new Vector2(arenaDmgFill.rectTransform.sizeDelta.x, Math.Max(4f, dmgMaxH * r));
            }
            if (arenaHpText != null) arenaHpText.text = $"{remHp:N0} / {NuoyaBossMaxHp:N0}";
            if (arenaDmgText != null) arenaDmgText.text = $"{roundDmg:N0}";
            if (arenaFightsText != null) arenaFightsText.text = $"剩余 {remFights}/{NuoyaMaxFightsPerRound} 轮";
            if (arenaBlessText != null) arenaBlessText.text = $"传奇祝福 Lv.{blessLv}（伤害 +{blessLv * 20}%） · 点击诺亚开战";
        }

        void LaunchGiantBossBattle()
        {
            if (Save == null) return;
            if (IsNuoyaRoundPendingSettle(Save))
            {
                OpenStatsModal();
                return;
            }
            int remHp = Math.Max(1, GetNuoyaRemainingBossHp(Save));
            int fightNo = GetNuoyaRoundFightsUsed(Save) + 1;
            int blessBp = GetNuoyaBlessDamageBp(Save);

            var enemyUnits = new[] { 0, 0, NuoyaUnitId, 0, 0 };
            var enemyLevels = new[] { 0, 0, 100, 0, 0 };
            uint seed = (uint)(20131228 + fightNo * 37 + GetNuoyaFullKills(Save) * 1000);
            var request = flow.CreateBattleRequestFromSave("nuoyatraining_giantboss",
                $"诺亚传奇试炼（第 {fightNo}/{NuoyaMaxFightsPerRound} 轮 · 剩余血量 {remHp:N0}）",
                Save.CurrentMapId, "M", enemyUnits, enemyLevels, seed, preferBossTactics: true);
            if (!Array.Exists(request.TeamAUnitIds, id => id != 0))
            {
                Message("出战阵型为空或精灵全员阵亡！请先补血或调整 BOSS 阵型。");
                return;
            }
            request.TeamBIsBoss = new[] { false, false, true, false, false };
            request.TeamBBossHpMultiplierBP = new[] { 10000, 10000, 10000, 10000, 10000 };
            request.TeamBBossAttackMultiplierBP = new[] { 10000, 10000, 11500, 10000, 10000 };
            request.TeamBFixedMaxHp = new[] { 0, 0, NuoyaBossMaxHp, 0, 0 };
            request.TeamBInitialHp = new[] { 0, 0, remHp, 0, 0 };
            request.TeamBVisualUnitIds = new[] { 0, 0, NuoyaGiantBossVisualId, 0, 0 };
            request.TeamAExtraDamageBp = blessBp;
            request.RoundLimitOverride = 10;
            request.ReturnSceneName = GameFlowManager.WorldSceneName;
            request.ReturnToPanel = PanelId;
            request.ChallengeTopicId = PanelId;
            request.ChallengeStageIndex = fightNo;
            flow.LaunchBattleScene(request);
        }

        public void ResumeAfterBattle(int dealtDamage, bool victory)
        {
            Open();
            var upd = RecordNuoyaTrainingBattle(Save, dealtDamage);
            flow.SaveActive();
            OpenBossArena();
            if (upd.BossDefeated)
            {
                PlayMovie("SuccMv", OpenStatsModal);
            }
            else if (upd.RoundFinished)
            {
                PlayMovie("FailMv", OpenStatsModal);
            }
            else
            {
                Message($"本轮对传奇诺亚造成 {upd.DealtThisFight:N0} 伤害！累计 {upd.RoundTotalDamage:N0} / {NuoyaBossMaxHp:N0}，还剩 {upd.RemainingFights} 轮！");
            }
        }

        void OpenStatsModal()
        {
            if (statsOverlay == null)
            {
                statsOverlay = Overlay("StatsOverlay", new Color(0f, 0f, 0f, 0.68f));
                Art(statsOverlay, "stats_bg");
                Art(statsOverlay, "stats_btn_close", OnConfirmSettleRound);
                Art(statsOverlay, "stats_btn_get", OnConfirmSettleRound);

                var dBox = Box(statsOverlay, "StatsDmg", layout["statsDamageText"]);
                statsDmgLabel = Label(dBox, "0", 42f, dark: false);
                statsDmgLabel.color = new Color32(255, 232, 64, 255);
                RuntimeChineseFont.ApplyCrispStyle(statsDmgLabel, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.22f, 0.04f, 0.02f, 1f), outlineWidth: 0.30f, withShadow: true);

                var eBox = Box(statsOverlay, "StatsEmb", layout["statsEmblemText"]);
                statsEmblemLabel = Label(eBox, "x0", 28f, dark: false);
                statsEmblemLabel.color = new Color32(255, 236, 96, 255);
                RuntimeChineseFont.ApplyCrispStyle(statsEmblemLabel, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.18f, 0.06f, 0.02f, 1f), outlineWidth: 0.26f, withShadow: false);

                var cBox = Box(statsOverlay, "StatsCry", layout["statsCrystalText"]);
                statsCrystalLabel = Label(cBox, "x0", 28f, dark: false);
                statsCrystalLabel.color = new Color32(140, 240, 255, 255);
                RuntimeChineseFont.ApplyCrispStyle(statsCrystalLabel, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.05f, 0.12f, 0.26f, 1f), outlineWidth: 0.26f, withShadow: false);
            }

            int dmg = GetNuoyaRoundDamage(Save);
            var (cr, em) = EvaluateNuoyaMilestoneReward(dmg);
            statsDmgLabel.text = $"{dmg:N0}";
            statsEmblemLabel.text = $"x{em}";
            statsCrystalLabel.text = $"x{cr}";
            statsOverlay.SetAsLastSibling();
            statsOverlay.gameObject.SetActive(true);
        }

        void OnConfirmSettleRound()
        {
            if (statsOverlay != null) statsOverlay.gameObject.SetActive(false);
            var s = SettleNuoyaTrainingRound(Save);
            flow.SaveActive();
            if (arenaOverlay != null) arenaOverlay.gameObject.SetActive(false);
            Refresh();
            Message(s.WasBossDefeated
                ? $"成功击破 125 万血传奇诺亚！获得 诺亚纹章 ×{s.EmblemsAwarded}、传奇光轮 ×{s.CrystalsAwarded}！"
                : $"本轮试炼累计伤害 {s.RoundDamage:N0}，获得 传奇光轮 ×{s.CrystalsAwarded}！（每 15 光轮可兑 1 诺亚纹章）");
        }

        void OpenGuideModal()
        {
            if (guideOverlay == null)
            {
                guideOverlay = Overlay("GuideOverlay", new Color(0f, 0f, 0f, 0.68f));
                Art(guideOverlay, "guide_bg");
                Art(guideOverlay, "guide_btn_close", () => guideOverlay.gameObject.SetActive(false));
            }
            guideOverlay.SetAsLastSibling();
            guideOverlay.gameObject.SetActive(true);
        }

        void OpenBlessModal()
        {
            if (blessOverlay == null)
            {
                blessOverlay = Overlay("BlessOverlay", new Color(0f, 0f, 0f, 0.68f));
                Art(blessOverlay, "bless_bg");
                Art(blessOverlay, "bless_btn_close", () => blessOverlay.gameObject.SetActive(false));
                Art(blessOverlay, "bless_btn_confirm", OnConfirmUpgradeBless);

                blessCurLvLabel = MakeBlessTxt("CurLv", layout["blessCurLvText"], 26f);
                blessCurPerLabel = MakeBlessTxt("CurPer", layout["blessCurPerText"], 26f);
                blessNextLvLabel = MakeBlessTxt("NxtLv", layout["blessNextLvText"], 26f);
                blessNextPerLabel = MakeBlessTxt("NxtPer", layout["blessNextPerText"], 26f);

                var cRt = Node(blessOverlay, "BlessGoldCost", 680, 650, 560, 48);
                blessCostLabel = Label(cRt, "", 24f, dark: false);
                blessCostLabel.color = new Color32(255, 236, 120, 255);
                RuntimeChineseFont.ApplyCrispStyle(blessCostLabel, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.18f, 0.06f, 0.02f, 1f), outlineWidth: 0.26f, withShadow: false);
            }
            RefreshBlessUI();
            blessOverlay.SetAsLastSibling();
            blessOverlay.gameObject.SetActive(true);
        }

        TextMeshProUGUI MakeBlessTxt(string name, JToken tok, float size)
        {
            var box = Box(blessOverlay, name, tok);
            var lbl = Label(box, "", size, dark: false);
            lbl.color = new Color32(255, 232, 64, 255);
            RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.18f, 0.06f, 0.02f, 1f), outlineWidth: 0.26f, withShadow: false);
            return lbl;
        }

        void RefreshBlessUI()
        {
            if (Save == null || blessCurLvLabel == null) return;
            int lv = GetNuoyaBlessLevel(Save);
            int next = Math.Min(NuoyaBlessMaxLevel, lv + 1);
            blessCurLvLabel.text = lv.ToString();
            blessCurPerLabel.text = $"{lv * 20}%";
            blessNextLvLabel.text = next.ToString();
            blessNextPerLabel.text = $"{next * 20}%";
            blessCostLabel.text = lv >= NuoyaBlessMaxLevel
                ? "已达最高级 Lv.5 传奇祝福（+100% 伤害）！"
                : $"单机免钻：花费 {NuoyaBlessGoldCosts[lv]} 金币升级祝福（当前金币 {Save.GetCurrency(CurrencyIds.Gold):N0}）";
        }

        void OnConfirmUpgradeBless()
        {
            if (!TryUpgradeNuoyaBless(Save, out int lv, out var err))
            {
                Message(err ?? "祝福升级失败。");
                return;
            }
            flow.SaveActive();
            RefreshBlessUI();
            RefreshArenaUI();
            Message($"传奇祝福升级至 Lv.{lv}！挑战传奇诺亚伤害提升至 +{lv * 20}%！");
        }

        void OnExchangeEmblem()
        {
            if (!TryExchangeNuoyaCrystalForEmblem(Save, out var err))
            {
                Message(err ?? "兑换失败。");
                return;
            }
            flow.SaveActive();
            Refresh();
            Message($"成功使用 {NuoyaCrystalPerEmblem} 个传奇光轮兑换 1 枚【诺亚纹章】！");
        }

        void OnClickEvolveNuoya()
        {
            if (Save == null) return;
            if (HasEvolvedNuoya(Save))
            {
                Message("你已经拥有诺亚之心并完成诺亚进化了！");
                return;
            }
            var targetPet = FindEvolvableXiaoNuo(Save);
            if (targetPet == null)
            {
                classicPopup.ShowConfirm("背包和仓库中还没有【小诺】，需要先完成【伙伴！给我力量吧！】领取 Lv.10 小诺！\n是否立刻打开【小诺获得】？",
                    () => { Close(); onOpenXiaoNuoGet?.Invoke(); });
                return;
            }
            var before8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, targetPet.InstanceId).Final;
            if (!TryEvolveXiaoNuoToNuoya(Save, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                out var evolved, out var err))
            {
                Message(err ?? "暂无法进化诺亚。");
                return;
            }
            flow.SaveActive();
            Refresh();
            var after8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, evolved.InstanceId).Final;
            PlayMovie("SuccMv", () =>
            {
                if (classicPopup != null && evolved != null)
                    classicPopup.ShowPetEvolution(XiaoNuoUnitId, NuoyaUnitId, evolved.Level, before8, after8, Refresh);
                else Message("恭喜！小诺已觉醒为初代五王【诺亚】！");
            });
        }

        void Update()
        {
            UpdateMovie();
            if (arenaOverlay != null && arenaOverlay.gameObject.activeSelf && arenaBossImg != null && giantBossIdleFrames.Count > 0)
            {
                giantBossAnimTime += Time.unscaledDeltaTime;
                int fi = (int)(giantBossAnimTime * giantBossFps) % giantBossIdleFrames.Count;
                arenaBossImg.sprite = giantBossIdleFrames[fi];
            }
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
                "ui", "challenges", "nuoyatraining", "movies", movieName + ".mp4");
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
            for (int i = 0; i < giantBossIdleFrames.Count; i++)
                if (giantBossIdleFrames[i] != null) Destroy(giantBossIdleFrames[i]);
            giantBossIdleFrames.Clear();
            if (giantBossAtlasTex != null) { Destroy(giantBossAtlasTex); giantBossAtlasTex = null; }
        }
    }
}
