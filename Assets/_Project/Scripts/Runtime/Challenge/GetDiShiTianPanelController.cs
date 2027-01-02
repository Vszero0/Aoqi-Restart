using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    public sealed class GetDiShiTianPanelController : FiveKingPanel
    {
        // === SECTION MAP === BuildFrame → OnOpened → RefreshEvoView → RefreshStrengthenStartView → EnsureFlightView → EnsureMovieOverlay
        protected override string PanelId => "getdishitian";
        protected override string AssetFolder => "ui/challenges/getdishitian";

        const float StageW = 1920f, StageH = 1120f;
        public event Action OnGoToXiaoTianGet;

        // Top-level sub-views
        RectTransform evoStartView, evoView, choosePetModal, explainModal;
        RectTransform strStartView, strView, chooseSkillModal;
        RectTransform gameView, gameGuideModal, endGameModal, exitGameModal;
        RectTransform notMeetModal, noFollowModal, promoteModal;
        RectTransform movieOverlay;

        // EvolutionPanel refs
        Image evoBarStr, evoBarWis, evoBtnEvolve;
        Image evoBtnStrSelect, evoBtnStrInject, evoBtnWisSelect, evoBtnWisInject;
        TextMeshProUGUI evoTxtStr, evoTxtWis;
        Image strBallAvatar, wisBallAvatar;
        TextMeshProUGUI strBallLabel, wisBallLabel;
        string stagedStrInstanceId, stagedWisInstanceId;

        // ChoosePetModal refs
        bool choosingStrength;
        int chosenBallIdx = -1;
        readonly List<OwnedPetInstance> chooseCandidates = new();
        readonly Image[] chooseBallBgs = new Image[12];
        readonly Image[] chooseBallAvatars = new Image[12];
        readonly TextMeshProUGUI[] chooseBallLabels = new TextMeshProUGUI[12];
        Image chooseTipStr, chooseTipWis;
        Sprite ballOffSprite, ballOnSprite;

        // StrengthenStartPanel & ChooseSkillModal refs
        readonly Image[] strStartLearnTags = new Image[3];
        readonly Image[] strStartDoneTags = new Image[3];
        readonly Image[] chooseSkillNames = new Image[3];
        readonly TextMeshProUGUI[] chooseSkillDescs = new TextMeshProUGUI[3];
        int pendingSkillChoice = 1;

        // StrengthenPanel refs
        Image strBarInsp, strFinish1, strFinish2;
        readonly Image[] strSkill1Icons = new Image[3];
        readonly Image[] strSkill2Icons = new Image[3];
        TextMeshProUGUI strTxtSmall, strTxtMid, strTxtLarge, strTxtInsp;

        // Tips modal refs
        readonly Image[] notMeetTips = new Image[3];
        readonly Image[] noFollowTips = new Image[2];
        readonly Image[] promoteTips = new Image[2];
        TextMeshProUGUI endTxtS, endTxtM, endTxtL, exitTxtS, exitTxtM, exitTxtL;

        // Flying minigame state (1:1 GameMainPanel + GameConfig + GamePlayer)
        const float FlightDuration = 60f;
        const float PlayerSpeed = 750f; // 15px/frame @ 25fps * 2x
        const float LeftLimit = 72f, RightLimit = 1860f, UpLimit = 90f, DownLimit = 854f;
        const int MaxBlood = 7, MaxPower = 15;

        RectTransform flightItemsLayer, flightFxLayer;
        Image flightPlayerImg, flightBloodBar, flightPowerBar;
        TextMeshProUGUI flightTxtS, flightTxtM, flightTxtL;
        Sprite spPlayerRight, spPlayerLeft, spPlayerShield, spPlayerHit, spPlayerStop, spLightning;
        readonly Dictionary<int, Sprite> itemSprites = new();
        readonly List<FlightItem> flightItems = new();
        readonly List<(Image img, float timer)> lightnings = new();

        bool inFlight, flightPlaying, flightSettled, seenFlightGuide;
        float flightRemaining, playerX, playerY, shieldTimer, stopTimer, hitTimer;
        bool facingRight = true;
        int flightBlood, flightPower, runSmall, runMid, runLarge, chipPowerMod;
        readonly float[] spawnTimers = new float[8];
        readonly System.Random rng = new();

        sealed class FlightItem
        {
            public int Kind; // 1=small, 2=mid, 3=large, 4=shield, 5=stop, 6=stone, 7=bird
            public Image Img;
            public float X, Y, SpeedY, HalfW, HalfH;
        }

        // Embedded H.264 cutscene player
        RawImage movieImage;
        VideoPlayer moviePlayer;
        RenderTexture movieRT;
        Action movieOnDone;
        bool moviePlaying, moviePreparing;
        float moviePrepareElapsed, movieEndHold;

        ItemHoverTooltip tooltip;

        internal void Bind(PetAssetCache assets, TMP_FontAsset font, MainHudController owner,
            GameFlowManager session, OfficialClassicPopupController popup) =>
            base.Bind(assets, font, owner, session, null, popup);

        protected override void BuildFrame(RectTransform frame)
        {
            frame.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.10f, 0.88f);
        }

        protected override void Build(RectTransform modern)
        {
            tooltip = new ItemHoverTooltip(core, cache);
            ballOffSprite = SpriteFor((string)Nodes["choosepet_ball_off"]["png"]);
            ballOnSprite = SpriteFor((string)Nodes["choosepet_ball_on"]["png"]);

            BuildEvoStartView();
            BuildEvoView();
            BuildStrengthenStartView();
            BuildStrengthenView();
            BuildChoosePetModal();
            BuildExplainModal();
            BuildChooseSkillModal();
            BuildTipsModals();
        }

        void BuildEvoStartView()
        {
            evoStartView = Node(core, "EvoStartView", 0, 0, StageW, StageH);
            Art(evoStartView, "evostart_bg");
            Art(evoStartView, "evostart_btn_close", Close);
            Art(evoStartView, "evostart_btn_get", () =>
            {
                Close();
                OnGoToXiaoTianGet?.Invoke();
            });
            Art(evoStartView, "evostart_btn_evolve", OnClickEnterEvolution);
            evoStartView.gameObject.SetActive(false);
        }

        void BuildEvoView()
        {
            evoView = Node(core, "EvoView", 0, 0, StageW, StageH);
            Art(evoView, "evo_bg");
            Art(evoView, "evo_btn_close", Close);
            Art(evoView, "evo_btn_explain", () =>
            {
                explainModal.SetAsLastSibling();
                explainModal.gameObject.SetActive(true);
            });

            evoBarStr = Art(evoView, "evo_bar_strength");
            evoBarStr.type = Image.Type.Filled;
            evoBarStr.fillMethod = Image.FillMethod.Vertical;
            evoBarStr.fillOrigin = (int)Image.OriginVertical.Bottom;
            evoBarStr.fillAmount = 0f;

            evoBarWis = Art(evoView, "evo_bar_wisdom");
            evoBarWis.type = Image.Type.Filled;
            evoBarWis.fillMethod = Image.FillMethod.Vertical;
            evoBarWis.fillOrigin = (int)Image.OriginVertical.Bottom;
            evoBarWis.fillAmount = 0f;

            evoTxtStr = StyledLabel(Box(evoView, "TxtStr", layout["texts"]["evo_strength"]), "0/500", 26f);
            evoTxtWis = StyledLabel(Box(evoView, "TxtWis", layout["texts"]["evo_wisdom"]), "0/500", 26f);

            var strBallImg = Art(evoView, "evo_ball_strength", () => OpenChoosePet(true));
            (strBallAvatar, strBallLabel) = BuildBallContent(strBallImg.rectTransform);
            var wisBallImg = Art(evoView, "evo_ball_wisdom", () => OpenChoosePet(false));
            (wisBallAvatar, wisBallLabel) = BuildBallContent(wisBallImg.rectTransform);

            evoBtnStrSelect = Art(evoView, "evo_btn_str_select", () => OpenChoosePet(true));
            evoBtnStrInject = Art(evoView, "evo_btn_str_inject", () => OnConfirmInjectPower(true));
            evoBtnWisSelect = Art(evoView, "evo_btn_wis_select", () => OpenChoosePet(false));
            evoBtnWisInject = Art(evoView, "evo_btn_wis_inject", () => OnConfirmInjectPower(false));

            evoBtnEvolve = Art(evoView, "evo_btn_evolve", OnClickPerformEvolve);
            AttachHover(evoBtnEvolve.rectTransform, ShowEvoButtonTip);
            AttachHover(evoBtnStrSelect.rectTransform, () => tooltip?.Show(evoBtnStrSelect.rectTransform,
                "传递力量（单机减负）", $"进度：{GetDiShiTianStrength(Save)}/{DiShiTianMaxStrength}",
                "选择任意 Lv.15 以上闲置/主力精灵免费传递一次力量，不会降低等级！等级越高传递力量越多。", 360f));
            AttachHover(evoBtnWisSelect.rectTransform, () => tooltip?.Show(evoBtnWisSelect.rectTransform,
                "传递智慧（单机减负）", $"进度：{GetDiShiTianWisdom(Save)}/{DiShiTianMaxWisdom}",
                "选择任意拥有天赋的精灵免费传递一次智慧，不会清空天赋！天赋总值越高传递智慧越多。", 360f));
            evoView.gameObject.SetActive(false);
        }

        (Image avatar, TextMeshProUGUI lbl) BuildBallContent(RectTransform ballRt)
        {
            float bw = ballRt.sizeDelta.x, bh = ballRt.sizeDelta.y;
            var avRt = Node(ballRt, "Avatar", bw * 0.18f, bh * 0.08f, bw * 0.64f, bh * 0.56f);
            var av = Picture(avRt, null, null);
            av.raycastTarget = false;
            av.preserveAspect = true;
            av.enabled = false;

            var lblRt = Node(ballRt, "Info", 6f, bh * 0.62f, bw - 12f, bh * 0.36f);
            var lbl = StyledLabel(lblRt, "", 20f);
            lbl.raycastTarget = false;
            return (av, lbl);
        }

        void BuildChoosePetModal()
        {
            choosePetModal = Overlay("ChoosePetModal", new Color(0f, 0f, 0f, 0.62f));
            Art(choosePetModal, "choosepet_bg");
            chooseTipStr = Art(choosePetModal, "choosepet_tip_str");
            chooseTipWis = Art(choosePetModal, "choosepet_tip_wis");
            Art(choosePetModal, "choosepet_btn_close", () => choosePetModal.gameObject.SetActive(false));
            Art(choosePetModal, "choosepet_btn_confirm", OnConfirmChoosePet);

            var balls = (JArray)layout["choosePetBalls"];
            for (int i = 0; i < 12 && i < balls.Count; i++)
            {
                int idx = i;
                var rt = Box(choosePetModal, $"Ball_{i}", balls[i]);
                var bg = Picture(rt, ballOffSprite, () => SelectChooseBall(idx));
                bg.preserveAspect = true;
                chooseBallBgs[i] = bg;
                (chooseBallAvatars[i], chooseBallLabels[i]) = BuildBallContent(rt);
            }
            choosePetModal.gameObject.SetActive(false);
        }

        void BuildExplainModal()
        {
            explainModal = Overlay("ExplainModal", new Color(0f, 0f, 0f, 0.62f));
            Art(explainModal, "explain_bg");
            Art(explainModal, "explain_btn_close", () => explainModal.gameObject.SetActive(false));
            explainModal.gameObject.SetActive(false);
        }

        void BuildStrengthenStartView()
        {
            strStartView = Node(core, "StrStartView", 0, 0, StageW, StageH);
            Art(strStartView, "strstart_bg");
            Art(strStartView, "strstart_btn_close", Close);
            for (int i = 0; i < 3; i++)
            {
                int skillId = i + 1;
                var btn = Art(strStartView, $"strstart_btn_skill{skillId}", () => OpenChooseSkillModal(skillId));
                strStartLearnTags[i] = Art(strStartView, $"strstart_tag{skillId}_learn");
                strStartDoneTags[i] = Art(strStartView, $"strstart_tag{skillId}_done");
                strStartLearnTags[i].raycastTarget = false;
                strStartDoneTags[i].raycastTarget = false;
                AttachHover(btn.rectTransform, () => ShowSkillCardTip(btn.rectTransform, skillId));
            }
            strStartView.gameObject.SetActive(false);
        }

        void BuildChooseSkillModal()
        {
            chooseSkillModal = Overlay("ChooseSkillModal", new Color(0f, 0f, 0f, 0.62f));
            Art(chooseSkillModal, "chooseskill_bg");
            Art(chooseSkillModal, "chooseskill_btn_x", () => chooseSkillModal.gameObject.SetActive(false));
            Art(chooseSkillModal, "chooseskill_btn_cancel", () => chooseSkillModal.gameObject.SetActive(false));
            Art(chooseSkillModal, "chooseskill_btn_confirm", OnConfirmChooseSkill);
            for (int i = 0; i < 3; i++)
            {
                chooseSkillNames[i] = Art(chooseSkillModal, $"chooseskill_name{i + 1}");
                chooseSkillDescs[i] = StyledLabel(Box(chooseSkillModal, $"SkillDesc_{i}", layout["texts"][$"chooseskill_d{i + 1}"]), "", 24f, dark: true);
                chooseSkillDescs[i].alignment = TextAlignmentOptions.Left;
            }
            chooseSkillModal.gameObject.SetActive(false);
        }

        void BuildStrengthenView()
        {
            strView = Node(core, "StrView", 0, 0, StageW, StageH);
            Art(strView, "str_bg");
            Art(strView, "str_btn_close", ShowStrengthenStartView);

            strBarInsp = Art(strView, "str_bar_insp");
            strBarInsp.type = Image.Type.Filled;
            strBarInsp.fillMethod = Image.FillMethod.Vertical;
            strBarInsp.fillOrigin = (int)Image.OriginVertical.Bottom;
            strBarInsp.fillAmount = 0f;

            for (int i = 0; i < 3; i++)
            {
                strSkill1Icons[i] = Art(strView, $"str_skill1_s{i + 1}");
                strSkill2Icons[i] = Art(strView, $"str_skill2_s{i + 1}");
            }
            strFinish1 = Art(strView, "str_finish1");
            strFinish2 = Art(strView, "str_finish2");

            Art(strView, "str_btn_inject1", () => OnClickInjectChip(0));
            Art(strView, "str_btn_inject2", () => OnClickInjectChip(1));
            Art(strView, "str_btn_inject3", () => OnClickInjectChip(2));
            Art(strView, "str_btn_play", EnterFlightGame);

            strTxtSmall = StyledLabel(Box(strView, "StrSmall", layout["texts"]["str_small"]), "持有: 0", 24f);
            strTxtMid = StyledLabel(Box(strView, "StrMid", layout["texts"]["str_mid"]), "持有: 0", 24f);
            strTxtLarge = StyledLabel(Box(strView, "StrLarge", layout["texts"]["str_large"]), "持有: 0", 24f);
            strTxtInsp = StyledLabel(Box(strView, "StrInsp", layout["texts"]["str_insp"]), "0/1000", 26f);
            StyledLabel(Box(strView, "StrCount", layout["texts"]["str_playcount"]), "不限", 24f);
            strView.gameObject.SetActive(false);
        }

        void BuildTipsModals()
        {
            notMeetModal = Overlay("NotMeetModal", new Color(0f, 0f, 0f, 0.58f));
            Art(notMeetModal, "notmeet_bg");
            for (int i = 0; i < 3; i++) notMeetTips[i] = Art(notMeetModal, $"notmeet_tip{i + 1}");
            Art(notMeetModal, "notmeet_btn_close", () => notMeetModal.gameObject.SetActive(false));
            notMeetModal.gameObject.SetActive(false);

            noFollowModal = Overlay("NoFollowModal", new Color(0f, 0f, 0f, 0.58f));
            Art(noFollowModal, "nofollow_bg");
            for (int i = 0; i < 2; i++) noFollowTips[i] = Art(noFollowModal, $"nofollow_tip{i + 1}");
            Art(noFollowModal, "nofollow_btn_close", () => noFollowModal.gameObject.SetActive(false));
            Art(noFollowModal, "nofollow_btn_pet", () =>
            {
                noFollowModal.gameObject.SetActive(false);
                Close();
                OnGoToXiaoTianGet?.Invoke();
            });
            noFollowModal.gameObject.SetActive(false);

            promoteModal = Overlay("PromoteModal", new Color(0f, 0f, 0f, 0.58f));
            Art(promoteModal, "promote_bg");
            for (int i = 0; i < 2; i++) promoteTips[i] = Art(promoteModal, $"promote_tip{i + 1}");
            Art(promoteModal, "promote_btn_close", () => promoteModal.gameObject.SetActive(false));
            promoteModal.gameObject.SetActive(false);
        }

        TextMeshProUGUI StyledLabel(RectTransform parent, string text, float size, bool dark = false)
        {
            var lbl = Label(parent, text, size, dark: dark);
            if (!dark)
            {
                lbl.color = new Color32(255, 232, 48, 255);
                RuntimeChineseFont.ApplyCrispStyle(lbl, useBoldFace: true, withOutline: true,
                    outlineColor: new Color(0.06f, 0.12f, 0.28f, 1f), outlineWidth: 0.25f, withShadow: false);
            }
            return lbl;
        }

        void AttachHover(RectTransform target, Action onEnter)
        {
            var trig = target.gameObject.AddComponent<EventTrigger>();
            var en = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            en.callback.AddListener(_ => onEnter());
            var ex = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            ex.callback.AddListener(_ => tooltip?.Hide());
            trig.triggers.Add(en);
            trig.triggers.Add(ex);
        }

        void ShowEvoButtonTip()
        {
            if (tooltip == null || Save == null) return;
            int s = GetDiShiTianStrength(Save), w = GetDiShiTianWisdom(Save);
            var xt = FindEvolvableXiaoTian(Save);
            string xtStatus = xt == null ? "未持有小天" : $"小天 Lv.{xt.Level}（需 Lv.{DiShiTianEvolveMinLevel}）";
            tooltip.Show(evoBtnEvolve.rectTransform, "小天进化为帝释天", $"力量 {s}/500 · 智慧 {w}/500",
                $"蓄满力量 500、智慧 500 且拥有 Lv.{DiShiTianEvolveMinLevel}+ 小天（{xtStatus}），即可进化为光系五王【帝释天】并解锁专属神技强化！", 390f);
        }

        void ShowSkillCardTip(RectTransform anchor, int skillId)
        {
            if (tooltip == null || Save == null) return;
            int tier = GetDiShiTianSkillTier(Save, skillId);
            int insp = GetDiShiTianSkillInspiration(Save, skillId);
            bool active = GetDiShiTianActiveSkill(Save) == skillId;
            string tierName = tier == 3 ? "高级（满级）" : tier == 2 ? "中级" : tier == 1 ? "初级" : "未学习";
            string status = active ? $"当前装备 · {tierName}（灵感 {insp}/1000）" : $"{tierName}（灵感 {insp}/1000）";
            var d = DiShiTianSkillDescs[skillId];
            tooltip.Show(anchor, DiShiTianSkillNames[skillId], status,
                $"初级：{d[0]}\n中级（600灵感）：{d[1]}\n高级（1000灵感）：{d[2]}\n战斗中帝释天自动生效当前装备的专属神技！", 370f);
        }

        // === Navigation & Lifecycle ===
        protected override void OnOpened()
        {
            HideAllSubViews();
            if (Save == null) return;
            if (!Save.HasClaimedReward(DiShiTianSeenIntroFlag))
            {
                Save.ClaimedRewardFlags.Add(DiShiTianSeenIntroFlag);
                flow.SaveActive();
                PlayMovie("OneOffMovie", RouteToEntryView);
                return;
            }
            RouteToEntryView();
        }

        void RouteToEntryView()
        {
            if (Save != null && (HasEvolvedDiShiTian(Save) || HasAnyDiShiTian(Save)))
                ShowStrengthenStartView();
            else
                ShowEvoStartView();
        }

        void HideAllSubViews()
        {
            tooltip?.Hide();
            if (evoStartView != null) evoStartView.gameObject.SetActive(false);
            if (evoView != null) evoView.gameObject.SetActive(false);
            if (choosePetModal != null) choosePetModal.gameObject.SetActive(false);
            if (explainModal != null) explainModal.gameObject.SetActive(false);
            if (strStartView != null) strStartView.gameObject.SetActive(false);
            if (strView != null) strView.gameObject.SetActive(false);
            if (chooseSkillModal != null) chooseSkillModal.gameObject.SetActive(false);
            if (gameView != null) gameView.gameObject.SetActive(false);
            if (gameGuideModal != null) gameGuideModal.gameObject.SetActive(false);
            if (endGameModal != null) endGameModal.gameObject.SetActive(false);
            if (exitGameModal != null) exitGameModal.gameObject.SetActive(false);
            if (notMeetModal != null) notMeetModal.gameObject.SetActive(false);
            if (noFollowModal != null) noFollowModal.gameObject.SetActive(false);
            if (promoteModal != null) promoteModal.gameObject.SetActive(false);
        }

        void ShowEvoStartView()
        {
            HideAllSubViews();
            evoStartView.SetAsLastSibling();
            evoStartView.gameObject.SetActive(true);
        }

        void OnClickEnterEvolution()
        {
            if (Save == null) return;
            if (FindEvolvableXiaoTian(Save) == null)
            {
                ShowNoFollow(1);
                return;
            }
            if (!Save.HasClaimedReward(DiShiTianSeenEvoMovFlag))
            {
                Save.ClaimedRewardFlags.Add(DiShiTianSeenEvoMovFlag);
                flow.SaveActive();
                PlayMovie("EvolutionMovie", ShowEvoView);
                return;
            }
            ShowEvoView();
        }

        void ShowEvoView()
        {
            HideAllSubViews();
            stagedStrInstanceId = null;
            stagedWisInstanceId = null;
            evoView.SetAsLastSibling();
            evoView.gameObject.SetActive(true);
            RefreshEvoView();
        }

        void ShowStrengthenStartView()
        {
            HideAllSubViews();
            strStartView.SetAsLastSibling();
            strStartView.gameObject.SetActive(true);
            RefreshStrengthenStartView();
        }

        void ShowStrengthenView()
        {
            HideAllSubViews();
            strView.SetAsLastSibling();
            strView.gameObject.SetActive(true);
            RefreshStrengthenView();
        }

        public override void Close()
        {
            StopMovie(invokeCallback: false);
            inFlight = false;
            flightPlaying = false;
            ClearFlightActors();
            HideAllSubViews();
            base.Close();
        }

        public override bool TryHandleEscape()
        {
            if (!IsOpen) return false;
            if (moviePlaying) { StopMovie(invokeCallback: true); return true; }
            if (exitGameModal != null && exitGameModal.gameObject.activeSelf) { CancelExitFlight(); return true; }
            if (endGameModal != null && endGameModal.gameObject.activeSelf) { CloseEndFlightModal(); return true; }
            if (gameGuideModal != null && gameGuideModal.gameObject.activeSelf) { StartFlightNow(); return true; }
            if (inFlight) { OpenExitFlightModal(); return true; }
            if (notMeetModal != null && notMeetModal.gameObject.activeSelf) { notMeetModal.gameObject.SetActive(false); return true; }
            if (noFollowModal != null && noFollowModal.gameObject.activeSelf) { noFollowModal.gameObject.SetActive(false); return true; }
            if (promoteModal != null && promoteModal.gameObject.activeSelf) { promoteModal.gameObject.SetActive(false); return true; }
            if (explainModal != null && explainModal.gameObject.activeSelf) { explainModal.gameObject.SetActive(false); return true; }
            if (choosePetModal != null && choosePetModal.gameObject.activeSelf) { choosePetModal.gameObject.SetActive(false); return true; }
            if (chooseSkillModal != null && chooseSkillModal.gameObject.activeSelf) { chooseSkillModal.gameObject.SetActive(false); return true; }
            if (strView != null && strView.gameObject.activeSelf) { ShowStrengthenStartView(); return true; }
            Close();
            return true;
        }

        protected override void Refresh()
        {
            if (evoView != null && evoView.gameObject.activeSelf) RefreshEvoView();
            if (strStartView != null && strStartView.gameObject.activeSelf) RefreshStrengthenStartView();
            if (strView != null && strView.gameObject.activeSelf) RefreshStrengthenView();
        }

        // === Evolution Flow ===
        void RefreshEvoView()
        {
            if (Save == null) return;
            int s = GetDiShiTianStrength(Save);
            int w = GetDiShiTianWisdom(Save);
            evoBarStr.fillAmount = Mathf.Clamp01((float)s / DiShiTianMaxStrength);
            evoBarWis.fillAmount = Mathf.Clamp01((float)w / DiShiTianMaxWisdom);
            evoTxtStr.text = $"{s}/{DiShiTianMaxStrength}";
            evoTxtWis.text = $"{w}/{DiShiTianMaxWisdom}";

            bool sFull = s >= DiShiTianMaxStrength;
            bool wFull = w >= DiShiTianMaxWisdom;
            if (sFull) stagedStrInstanceId = null;
            if (wFull) stagedWisInstanceId = null;

            UpdateStagedBall(stagedStrInstanceId, true, strBallAvatar, strBallLabel);
            UpdateStagedBall(stagedWisInstanceId, false, wisBallAvatar, wisBallLabel);

            evoBtnStrSelect.gameObject.SetActive(!sFull && string.IsNullOrEmpty(stagedStrInstanceId));
            evoBtnStrInject.gameObject.SetActive(!sFull && !string.IsNullOrEmpty(stagedStrInstanceId));
            evoBtnWisSelect.gameObject.SetActive(!wFull && string.IsNullOrEmpty(stagedWisInstanceId));
            evoBtnWisInject.gameObject.SetActive(!wFull && !string.IsNullOrEmpty(stagedWisInstanceId));

            bool canEvo = sFull && wFull && !HasEvolvedDiShiTian(Save);
            evoBtnEvolve.color = canEvo ? Color.white : new Color(0.65f, 0.65f, 0.65f, 1f);
        }

        void UpdateStagedBall(string instanceId, bool isStrength, Image av, TextMeshProUGUI lbl)
        {
            var pet = string.IsNullOrEmpty(instanceId) ? null : Save?.FindPet(instanceId);
            if (pet == null)
            {
                av.enabled = false;
                lbl.text = (isStrength ? GetDiShiTianStrength(Save) >= DiShiTianMaxStrength : GetDiShiTianWisdom(Save) >= DiShiTianMaxWisdom)
                    ? "已蓄满" : "点击选宠";
                return;
            }
            var sp = cache?.GetAvatar(pet.UnitId);
            av.sprite = sp;
            av.enabled = sp != null;
            int gain = isStrength ? ComputeDiShiTianStrengthGain(pet) : ComputeDiShiTianWisdomGain(pet);
            string nm = flow.FullUnitCatalog != null && flow.FullUnitCatalog.TryGetValue(pet.UnitId, out var u) ? u.Name : $"#{pet.UnitId}";
            lbl.text = $"Lv.{pet.Level} {nm}\n+{(isStrength ? "力量" : "智慧")} {gain}";
        }

        void OpenChoosePet(bool isStrength)
        {
            if (Save == null) return;
            if (isStrength ? GetDiShiTianStrength(Save) >= DiShiTianMaxStrength : GetDiShiTianWisdom(Save) >= DiShiTianMaxWisdom)
            {
                Message(isStrength ? "力量值已经蓄满！" : "智慧值已经蓄满！");
                return;
            }
            choosingStrength = isStrength;
            chosenBallIdx = -1;
            chooseCandidates.Clear();
            var eligible = Save.OwnedPets
                .Where(p => CanInjectDiShiTianPower(Save, p, isStrength, out _))
                .OrderByDescending(p => isStrength ? ComputeDiShiTianStrengthGain(p) : ComputeDiShiTianWisdomGain(p))
                .Take(12)
                .ToList();
            chooseCandidates.AddRange(eligible);

            if (chooseCandidates.Count == 0)
            {
                ShowNotMeet(isStrength ? 2 : 3);
                return;
            }

            chooseTipStr.gameObject.SetActive(isStrength);
            chooseTipWis.gameObject.SetActive(!isStrength);
            for (int i = 0; i < 12; i++)
            {
                bool has = i < chooseCandidates.Count;
                chooseBallBgs[i].gameObject.SetActive(has);
                if (!has) continue;
                var p = chooseCandidates[i];
                chooseBallBgs[i].sprite = ballOffSprite;
                var sp = cache?.GetAvatar(p.UnitId);
                chooseBallAvatars[i].sprite = sp;
                chooseBallAvatars[i].enabled = sp != null;
                int gain = isStrength ? ComputeDiShiTianStrengthGain(p) : ComputeDiShiTianWisdomGain(p);
                string nm = flow.FullUnitCatalog != null && flow.FullUnitCatalog.TryGetValue(p.UnitId, out var u) ? u.Name : $"#{p.UnitId}";
                chooseBallLabels[i].text = $"Lv.{p.Level} {nm}\n+{gain}";
            }
            SelectChooseBall(0);
            choosePetModal.SetAsLastSibling();
            choosePetModal.gameObject.SetActive(true);
        }

        void SelectChooseBall(int idx)
        {
            if (idx < 0 || idx >= chooseCandidates.Count) return;
            chosenBallIdx = idx;
            for (int i = 0; i < chooseCandidates.Count; i++)
                chooseBallBgs[i].sprite = i == chosenBallIdx ? ballOnSprite : ballOffSprite;
        }

        void OnConfirmChoosePet()
        {
            if (chosenBallIdx < 0 || chosenBallIdx >= chooseCandidates.Count) return;
            string id = chooseCandidates[chosenBallIdx].InstanceId;
            if (choosingStrength) stagedStrInstanceId = id;
            else stagedWisInstanceId = id;
            choosePetModal.gameObject.SetActive(false);
            RefreshEvoView();
        }

        void OnConfirmInjectPower(bool isStrength)
        {
            string id = isStrength ? stagedStrInstanceId : stagedWisInstanceId;
            if (string.IsNullOrEmpty(id)) { OpenChoosePet(isStrength); return; }
            if (!TryInjectDiShiTianPower(Save, id, isStrength, out int gained, out int total, out var err))
            {
                Message(err ?? "传递失败。");
                return;
            }
            flow.SaveActive();
            if (isStrength) stagedStrInstanceId = null;
            else stagedWisInstanceId = null;
            RefreshEvoView();
            Message($"传递成功！{(isStrength ? "力量" : "智慧")} +{gained}（当前 {total}/500，精灵等级与天赋已完整保留）");
        }

        void OnClickPerformEvolve()
        {
            if (Save == null) return;
            if (GetDiShiTianStrength(Save) < DiShiTianMaxStrength || GetDiShiTianWisdom(Save) < DiShiTianMaxWisdom)
            {
                Message($"请先蓄满 500 力量与 500 智慧！（当前力量 {GetDiShiTianStrength(Save)}/500，智慧 {GetDiShiTianWisdom(Save)}/500）");
                return;
            }
            var xt = FindEvolvableXiaoTian(Save);
            if (xt == null) { ShowNoFollow(1); return; }
            if (xt.Level < DiShiTianEvolveMinLevel)
            {
                ShowNotMeet(1);
                Message($"小天需达到 Lv.{DiShiTianEvolveMinLevel} 才能进化为帝释天（当前 Lv.{xt.Level}）！");
                return;
            }
            var before8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, xt.InstanceId).Final;
            if (!TryEvolveXiaoTianToDiShiTian(Save, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation,
                out var evolved, out var err))
            {
                Message(err ?? "进化失败。");
                return;
            }
            flow.SaveActive();
            var after8 = PetStatCalculatorV1.ComputeFromSave(flow.CultivationV1, Save, evolved.InstanceId).Final;
            PlayMovie("EvolutionMovie", () =>
            {
                ShowStrengthenStartView();
                if (classicPopup != null && evolved != null)
                    classicPopup.ShowPetEvolution(XiaoTianUnitId, evolved.UnitId, evolved.Level, before8, after8, ShowStrengthenStartView);
                else
                    Message("恭喜小天成功进化为【帝释天】！");
            });
        }

        void ShowNotMeet(int tipId)
        {
            for (int i = 0; i < 3; i++) notMeetTips[i].gameObject.SetActive(i == tipId - 1);
            notMeetModal.SetAsLastSibling();
            notMeetModal.gameObject.SetActive(true);
        }

        void ShowNoFollow(int tipId)
        {
            for (int i = 0; i < 2; i++) noFollowTips[i].gameObject.SetActive(i == tipId - 1);
            noFollowModal.SetAsLastSibling();
            noFollowModal.gameObject.SetActive(true);
        }

        // === Strengthen & Skill Selection ===
        void RefreshStrengthenStartView()
        {
            if (Save == null) return;
            int active = GetDiShiTianActiveSkill(Save);
            for (int i = 0; i < 3; i++)
            {
                int sid = i + 1;
                int tier = GetDiShiTianSkillTier(Save, sid);
                bool done = tier >= 3;
                bool learning = !done && (active == sid || tier > 0);
                strStartDoneTags[i].gameObject.SetActive(done);
                strStartLearnTags[i].gameObject.SetActive(learning);
            }
        }

        void OpenChooseSkillModal(int skillId)
        {
            pendingSkillChoice = skillId;
            for (int i = 0; i < 3; i++)
            {
                chooseSkillNames[i].gameObject.SetActive(i == skillId - 1);
                string prefix = i == 0 ? "初级：" : i == 1 ? "中级：" : "高级：";
                chooseSkillDescs[i].text = prefix + DiShiTianSkillDescs[skillId][i];
            }
            chooseSkillModal.SetAsLastSibling();
            chooseSkillModal.gameObject.SetActive(true);
        }

        void OnConfirmChooseSkill()
        {
            if (Save == null) return;
            SelectDiShiTianSkill(Save, pendingSkillChoice);
            flow.SaveActive();
            chooseSkillModal.gameObject.SetActive(false);
            ShowStrengthenView();
        }

        void RefreshStrengthenView()
        {
            if (Save == null) return;
            int sid = GetDiShiTianActiveSkill(Save);
            if (sid is < 1 or > 3) sid = 1;
            int insp = GetDiShiTianSkillInspiration(Save, sid);
            int[] chips = GetDiShiTianChipCounts(Save);

            strBarInsp.fillAmount = Mathf.Clamp01((float)insp / DiShiTianHighInspiration);
            strTxtInsp.text = $"{insp}/{DiShiTianHighInspiration}";
            strTxtSmall.text = $"持有：{chips[0]}";
            strTxtMid.text = $"持有：{chips[1]}";
            strTxtLarge.text = $"持有：{chips[2]}";

            for (int i = 0; i < 3; i++)
            {
                strSkill1Icons[i].gameObject.SetActive(i == sid - 1);
                strSkill2Icons[i].gameObject.SetActive(i == sid - 1);
            }
            strFinish1.gameObject.SetActive(insp >= DiShiTianMidInspiration);
            strFinish2.gameObject.SetActive(insp >= DiShiTianHighInspiration);
        }

        void OnClickInjectChip(int chipType)
        {
            if (Save == null) return;
            int[] chips = GetDiShiTianChipCounts(Save);
            int have = chips[chipType];
            if (have <= 0)
            {
                Message("星神界碎片不足，点击下方【收集碎片】进入飞行小游戏获取吧！");
                return;
            }
            int batch = chipType == 2 ? Math.Min(have, 5) : Math.Min(have, 20);
            if (!TryInjectDiShiTianChips(Save, chipType, batch, out int gained, out int newInsp,
                out int oldTier, out int newTier, out var err))
            {
                Message(err ?? "注入失败。");
                return;
            }
            flow.SaveActive();
            RefreshStrengthenView();
            if (newTier > oldTier)
            {
                PlayMovie("StrengthenMovie", () =>
                {
                    int idx = newTier >= 3 ? 1 : 0;
                    for (int i = 0; i < 2; i++) promoteTips[i].gameObject.SetActive(i == idx);
                    promoteModal.SetAsLastSibling();
                    promoteModal.gameObject.SetActive(true);
                });
            }
            else
            {
                Message($"注入成功！灵感 +{gained}（当前 {newInsp}/{DiShiTianHighInspiration}）");
            }
        }

        // === Flying Minigame (1:1 GameMainPanel) ===
        void EnsureFlightView()
        {
            if (gameView != null) return;
            var ents = layout["entities"];
            spPlayerRight = SpriteFor((string)ents["player_right"]["png"]);
            spPlayerLeft = SpriteFor((string)ents["player_left"]["png"]);
            spPlayerShield = SpriteFor((string)ents["player_shield"]["png"]);
            spPlayerHit = SpriteFor((string)ents["player_hit"]["png"]);
            spPlayerStop = SpriteFor((string)ents["player_stop"]["png"]);
            spLightning = SpriteFor((string)ents["lightning"]["png"]);
            itemSprites[1] = SpriteFor((string)ents["chip_small"]["png"]);
            itemSprites[2] = SpriteFor((string)ents["chip_mid"]["png"]);
            itemSprites[3] = SpriteFor((string)ents["chip_large"]["png"]);
            itemSprites[4] = SpriteFor((string)ents["protect_ball"]["png"]);
            itemSprites[5] = SpriteFor((string)ents["stop_card"]["png"]);
            itemSprites[6] = SpriteFor((string)ents["stone"]["png"]);
            itemSprites[7] = SpriteFor((string)ents["bulb_bird"]["png"]);

            gameView = Overlay("FlightGameView", Color.black);
            Art(gameView, "game_bg");
            flightItemsLayer = Node(gameView, "FlightItems", 0, 0, StageW, StageH);
            flightFxLayer = Node(gameView, "FlightFx", 0, 0, StageW, StageH);

            var pRt = Node(gameView, "FlightPlayer", 890f, 490f, 142f, 143f);
            flightPlayerImg = Picture(pRt, spPlayerRight, null);
            flightPlayerImg.raycastTarget = false;
            flightPlayerImg.preserveAspect = true;

            flightBloodBar = Art(gameView, "game_bar_blood");
            flightBloodBar.type = Image.Type.Filled;
            flightBloodBar.fillMethod = Image.FillMethod.Horizontal;
            flightBloodBar.fillOrigin = (int)Image.OriginHorizontal.Left;

            flightPowerBar = Art(gameView, "game_bar_power", TryCastLightning);
            flightPowerBar.type = Image.Type.Filled;
            flightPowerBar.fillMethod = Image.FillMethod.Horizontal;
            flightPowerBar.fillOrigin = (int)Image.OriginHorizontal.Left;

            flightTxtS = StyledLabel(Box(gameView, "FlightS", layout["texts"]["game_small"]), "×0", 28f);
            flightTxtM = StyledLabel(Box(gameView, "FlightM", layout["texts"]["game_mid"]), "×0", 28f);
            flightTxtL = StyledLabel(Box(gameView, "FlightL", layout["texts"]["game_large"]), "×0", 28f);
            Art(gameView, "game_btn_close", OpenExitFlightModal);

            gameGuideModal = Overlay("FlightGuide", new Color(0f, 0f, 0f, 0.62f));
            Art(gameGuideModal, "gameguide_bg");
            Art(gameGuideModal, "gameguide_btn_close", StartFlightNow);
            Art(gameGuideModal, "gameguide_btn_start", StartFlightNow);
            gameGuideModal.gameObject.SetActive(false);

            endGameModal = Overlay("FlightEnd", new Color(0f, 0f, 0f, 0.62f));
            Art(endGameModal, "endgame_bg");
            endTxtS = StyledLabel(Box(endGameModal, "EndS", layout["texts"]["endgame_small"]), "×0", 30f);
            endTxtM = StyledLabel(Box(endGameModal, "EndM", layout["texts"]["endgame_mid"]), "×0", 30f);
            endTxtL = StyledLabel(Box(endGameModal, "EndL", layout["texts"]["endgame_large"]), "×0", 30f);
            Art(endGameModal, "endgame_btn_close", CloseEndFlightModal);
            endGameModal.gameObject.SetActive(false);

            exitGameModal = Overlay("FlightExit", new Color(0f, 0f, 0f, 0.62f));
            Art(exitGameModal, "exitgame_bg");
            exitTxtS = StyledLabel(Box(exitGameModal, "ExitS", layout["texts"]["exitgame_small"]), "×0", 30f);
            exitTxtM = StyledLabel(Box(exitGameModal, "ExitM", layout["texts"]["exitgame_mid"]), "×0", 30f);
            exitTxtL = StyledLabel(Box(exitGameModal, "ExitL", layout["texts"]["exitgame_large"]), "×0", 30f);
            Art(exitGameModal, "exitgame_btn_confirm", () =>
            {
                exitGameModal.gameObject.SetActive(false);
                SettleFlightRun();
            });
            Art(exitGameModal, "exitgame_btn_close", CancelExitFlight);
            exitGameModal.gameObject.SetActive(false);
            gameView.gameObject.SetActive(false);
        }

        void EnterFlightGame()
        {
            EnsureFlightView();
            ClearFlightActors();
            flightRemaining = FlightDuration;
            flightBlood = MaxBlood;
            flightPower = 3; // start with 3 lightning charges for responsive fun
            runSmall = runMid = runLarge = chipPowerMod = 0;
            playerX = 960f; playerY = 560f;
            shieldTimer = stopTimer = hitTimer = 0f;
            facingRight = true;
            flightSettled = false;
            inFlight = true;
            flightPlaying = false;
            Array.Clear(spawnTimers, 0, spawnTimers.Length);
            SyncFlightHud();
            UpdatePlayerVisual();

            gameView.SetAsLastSibling();
            gameView.gameObject.SetActive(true);
            if (!seenFlightGuide)
            {
                seenFlightGuide = true;
                gameGuideModal.SetAsLastSibling();
                gameGuideModal.gameObject.SetActive(true);
            }
            else flightPlaying = true;
        }

        void StartFlightNow()
        {
            if (gameGuideModal != null) gameGuideModal.gameObject.SetActive(false);
            flightPlaying = true;
        }

        void OpenExitFlightModal()
        {
            if (!inFlight || flightSettled) return;
            flightPlaying = false;
            exitTxtS.text = $"×{runSmall}";
            exitTxtM.text = $"×{runMid}";
            exitTxtL.text = $"×{runLarge}";
            exitGameModal.SetAsLastSibling();
            exitGameModal.gameObject.SetActive(true);
        }

        void CancelExitFlight()
        {
            if (exitGameModal != null) exitGameModal.gameObject.SetActive(false);
            if (inFlight && !flightSettled) flightPlaying = true;
        }

        void OpenEndFlightModal()
        {
            flightPlaying = false;
            endTxtS.text = $"×{runSmall}";
            endTxtM.text = $"×{runMid}";
            endTxtL.text = $"×{runLarge}";
            endGameModal.SetAsLastSibling();
            endGameModal.gameObject.SetActive(true);
        }

        void CloseEndFlightModal()
        {
            if (endGameModal != null) endGameModal.gameObject.SetActive(false);
            SettleFlightRun();
        }

        void SettleFlightRun()
        {
            if (flightSettled) return;
            flightSettled = true;
            flightPlaying = false;
            inFlight = false;
            ClearFlightActors();
            if (gameView != null) gameView.gameObject.SetActive(false);

            var res = RecordDiShiTianFlightRun(Save, runSmall, runMid, runLarge);
            flow.SaveActive();
            ShowStrengthenView();
            if (res.IsReplayReward)
            {
                var grant = new RewardGrantResult();
                grant.Granted.Add(new GrantedRewardRecord
                {
                    Source = RewardEntry.Item(LittleStrongBigExpFruitItemId, res.ReplayFruitCount, "大经验果")
                });
                grant.Granted.Add(new GrantedRewardRecord
                {
                    Source = RewardEntry.Currency(CurrencyIds.Gold, res.ReplayGoldAmount, "金币")
                });
                hud.ShowRewardModal(grant);
            }
        }

        void ClearFlightActors()
        {
            foreach (var it in flightItems) if (it.Img != null) Destroy(it.Img.gameObject);
            flightItems.Clear();
            foreach (var (img, _) in lightnings) if (img != null) Destroy(img.gameObject);
            lightnings.Clear();
        }

        void SyncFlightHud()
        {
            if (flightBloodBar != null) flightBloodBar.fillAmount = Mathf.Clamp01((float)flightBlood / MaxBlood);
            if (flightPowerBar != null) flightPowerBar.fillAmount = Mathf.Clamp01((float)flightPower / MaxPower);
            if (flightTxtS != null) flightTxtS.text = $"×{runSmall}";
            if (flightTxtM != null) flightTxtM.text = $"×{runMid}";
            if (flightTxtL != null) flightTxtL.text = $"×{runLarge}";
        }

        void UpdatePlayerVisual()
        {
            if (flightPlayerImg == null) return;
            Sprite sp = stopTimer > 0f ? spPlayerStop
                : hitTimer > 0f ? spPlayerHit
                : shieldTimer > 0f ? spPlayerShield
                : facingRight ? spPlayerRight : spPlayerLeft;
            flightPlayerImg.sprite = sp;
            var rt = flightPlayerImg.rectTransform;
            rt.anchoredPosition = new Vector2(playerX - rt.sizeDelta.x * 0.5f, -(playerY - rt.sizeDelta.y * 0.5f));
        }

        void TryCastLightning()
        {
            if (!flightPlaying || flightPower <= 0 || stopTimer > 0f) return;
            flightPower--;
            SyncFlightHud();
            if (spLightning != null && flightFxLayer != null)
            {
                var rt = Node(flightFxLayer, "Lightning", playerX - 180f, playerY - 180f, 360f, 360f);
                var img = Picture(rt, spLightning, null);
                img.raycastTarget = false;
                img.preserveAspect = true;
                lightnings.Add((img, 0f));
            }
            for (int i = flightItems.Count - 1; i >= 0; i--)
            {
                var it = flightItems[i];
                if (it.Kind is 6 or 7 && Vector2.Distance(new Vector2(it.X, it.Y), new Vector2(playerX, playerY)) <= 420f)
                {
                    if (it.Img != null) Destroy(it.Img.gameObject);
                    flightItems.RemoveAt(i);
                }
            }
        }

        static readonly float[] SpawnIntervals = { 0f, 0.9f, 3.2f, 7.5f, 16f, 20f, 2.2f, 2.8f };
        static readonly float[] ItemSpeeds = { 0f, 360f, 330f, 270f, 220f, 260f, 440f, 480f };

        void SpawnFlightItem(int kind)
        {
            if (!itemSprites.TryGetValue(kind, out var sp) || sp == null || flightItemsLayer == null) return;
            float w = sp.rect.width, h = sp.rect.height;
            float x = LeftLimit + (float)rng.NextDouble() * (RightLimit - LeftLimit);
            float y = -h * 0.6f;
            var rt = Node(flightItemsLayer, $"Item_{kind}", x - w * 0.5f, y - h * 0.5f, w, h);
            var img = Picture(rt, sp, null);
            img.raycastTarget = false;
            img.preserveAspect = true;
            flightItems.Add(new FlightItem
            {
                Kind = kind, Img = img, X = x, Y = y, SpeedY = ItemSpeeds[kind],
                HalfW = w * 0.36f, HalfH = h * 0.36f
            });
        }

        void Update()
        {
            UpdateMovie();
            if (!inFlight || !flightPlaying) return;

            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            flightRemaining -= dt;
            if (shieldTimer > 0f) shieldTimer = Mathf.Max(0f, shieldTimer - dt);
            if (stopTimer > 0f) stopTimer = Mathf.Max(0f, stopTimer - dt);
            if (hitTimer > 0f) hitTimer = Mathf.Max(0f, hitTimer - dt);

            for (int i = lightnings.Count - 1; i >= 0; i--)
            {
                var l = lightnings[i];
                l.timer += dt;
                if (l.timer >= 0.30f)
                {
                    if (l.img != null) Destroy(l.img.gameObject);
                    lightnings.RemoveAt(i);
                }
                else
                {
                    lightnings[i] = l;
                    l.img.color = new Color(1f, 1f, 1f, 1f - l.timer / 0.30f);
                }
            }

            if (stopTimer <= 0f)
            {
                float dx = 0f, dy = 0f;
                if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) dx -= 1f;
                if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) dx += 1f;
                if (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W)) dy -= 1f;
                if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S)) dy += 1f;
                if (dx < 0f) facingRight = false;
                else if (dx > 0f) facingRight = true;
                playerX = Mathf.Clamp(playerX + dx * PlayerSpeed * dt, LeftLimit, RightLimit);
                playerY = Mathf.Clamp(playerY + dy * PlayerSpeed * dt, UpLimit, DownLimit);
            }
            if (Input.GetKeyDown(KeyCode.Space)) TryCastLightning();
            UpdatePlayerVisual();

            for (int k = 1; k <= 7; k++)
            {
                spawnTimers[k] += dt;
                if (spawnTimers[k] >= SpawnIntervals[k])
                {
                    spawnTimers[k] = 0f;
                    int count = k == 1 ? rng.Next(1, 3) : 1;
                    for (int n = 0; n < count; n++) SpawnFlightItem(k);
                }
            }

            for (int i = flightItems.Count - 1; i >= 0; i--)
            {
                var it = flightItems[i];
                it.Y += it.SpeedY * dt;
                it.Img.rectTransform.anchoredPosition = new Vector2(
                    it.X - it.Img.rectTransform.sizeDelta.x * 0.5f,
                    -(it.Y - it.Img.rectTransform.sizeDelta.y * 0.5f));

                if (it.Y > 960f)
                {
                    Destroy(it.Img.gameObject);
                    flightItems.RemoveAt(i);
                    continue;
                }

                if (Mathf.Abs(it.X - playerX) < it.HalfW + 52f && Mathf.Abs(it.Y - playerY) < it.HalfH + 52f)
                {
                    Destroy(it.Img.gameObject);
                    flightItems.RemoveAt(i);
                    HandleFlightCollision(it.Kind);
                    if (flightBlood <= 0) { OpenEndFlightModal(); return; }
                }
            }

            if (flightRemaining <= 0f) OpenEndFlightModal();
        }

        void HandleFlightCollision(int kind)
        {
            switch (kind)
            {
                case 1: runSmall++; GainChipPower(); break;
                case 2: runMid++; GainChipPower(); break;
                case 3: runLarge++; GainChipPower(); break;
                case 4: shieldTimer = 4.0f; break;
                case 5: if (shieldTimer <= 0f) stopTimer = 2.0f; break;
                case 6:
                case 7:
                    if (shieldTimer <= 0f && hitTimer <= 0f)
                    {
                        flightBlood = Math.Max(0, flightBlood - 1);
                        hitTimer = 0.75f;
                    }
                    break;
            }
            SyncFlightHud();
        }

        void GainChipPower()
        {
            chipPowerMod++;
            if (chipPowerMod % 2 == 0 && flightPower < MaxPower) flightPower++;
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

            // The yellow Flash btnClose is already rendered in the movie.
            var skipRt = Node(movieOverlay, "SkipMovie", 1761, 13, 153, 82);
            Picture(skipRt, null, () => StopMovie(invokeCallback: true)).color = Color.clear;
            movieOverlay.gameObject.SetActive(false);
        }

        void PlayMovie(string movieName, Action onDone)
        {
            StopMovie(invokeCallback: false);
            string fullPath = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(),
                "ui", "challenges", "getdishitian", "movies", movieName + ".mp4");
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

        void OnMovieError(VideoPlayer src, string msg)
        {
            Debug.LogWarning($"[GetDiShiTian] Video error: {msg}");
            StopMovie(invokeCallback: true);
        }

        void StopMovie(bool invokeCallback)
        {
            if (!moviePlaying && (movieOverlay == null || !movieOverlay.gameObject.activeSelf)) return;
            moviePlaying = false;
            moviePreparing = false;
            movieEndHold = -1f;
            if (moviePlayer != null) { moviePlayer.Stop(); moviePlayer.targetTexture = null; }
            if (movieImage != null) movieImage.enabled = false;
            if (movieOverlay != null) movieOverlay.gameObject.SetActive(false);
            var cb = movieOnDone;
            movieOnDone = null;
            if (invokeCallback) cb?.Invoke();
        }

        void UpdateMovie()
        {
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
            ClearFlightActors();
            if (moviePlayer != null)
            {
                moviePlayer.prepareCompleted -= OnMoviePrepared;
                moviePlayer.loopPointReached -= OnMovieEnded;
                moviePlayer.errorReceived -= OnMovieError;
                moviePlayer.Stop();
                moviePlayer.targetTexture = null;
            }
            if (movieRT != null) { movieRT.Release(); Destroy(movieRT); movieRT = null; }
        }
    }
}
