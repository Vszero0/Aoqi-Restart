using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Aoqi.Data;
using Aoqi.Runtime.Collection;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.Quest;
using Aoqi.Runtime.World;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    /// <summary>
    /// 9-beat novice tutorial director (Beat 0 IntroVision -> Beat 8 RematchAndGraduate).
    /// All dialogue, captions, choices, banners, and Qiqi hints load from Assets/_Project/Configs/prologue-script.json
    /// so writers can freely edit text/humor/expressions without touching C#.
    /// </summary>
    public sealed class PrologueDirector : MonoBehaviour
    {
        const string GraduationClaimFlag = "prologue_graduated";
        const string VisionChallengeId = "prologue_vision";
        const string Battle1ChallengeId = "prologue_battle_1";
        const string Battle2ChallengeId = "prologue_battle_2";
        const string RematchChallengeId = "prologue_rematch";

        [Serializable]
        sealed class PrologueScriptFile
        {
            [JsonProperty("introCaption")] public string IntroCaption = "圣光指引而来的奥奇，欢迎你来到奥奇世界。";
            [JsonProperty("introHint")] public string IntroHint = "（点击屏幕进入五王星光试炼幻象）";
            [JsonProperty("visionBattleTitle")] public string VisionBattleTitle = "序章 · 神属五王 vs 暗影大帝";
            [JsonProperty("battle1Title")] public string Battle1Title = "序章 · 乐飞热身切磋";
            [JsonProperty("battle2Title")] public string Battle2Title = "序章 · 逆属性实战体验";
            [JsonProperty("rematchTitle")] public string RematchTitle = "序章 · 再战乐飞毕业考核";
            [JsonProperty("starterChoices")] public List<string> StarterChoices = new();
            [JsonProperty("beats")] public Dictionary<string, BeatScript> Beats = new();
            [JsonProperty("qiqiEvents")] public Dictionary<string, string> QiqiEvents = new();
            [JsonProperty("qiqiHints")] public Dictionary<string, string> QiqiHints = new();
            [JsonProperty("banners")] public Dictionary<string, string> Banners = new();
        }

        [Serializable]
        sealed class BeatScript
        {
            [JsonProperty("expression")] public int Expression = 1;
            [JsonProperty("lines")] public List<BeatLine> Lines = new();
        }

        [Serializable]
        sealed class BeatLine
        {
            [JsonProperty("speaker")] public string Speaker { get; set; } = "";
            [JsonProperty("npc")] public int Npc { get; set; }
            [JsonProperty("text")] public string Text { get; set; } = "";
            [JsonProperty("useStarterChoices")] public bool UseStarterChoices { get; set; }
            [JsonProperty("choices")] public List<string> Choices { get; set; }
        }

        RectTransform stageRoot;
        MainHudController hud;
        WorldMapController maps;
        QuestPanelController questPanel;
        QiqiAssistantController qiqi;
        PetAssetCache assetCache;
        TMP_FontAsset cnFont;
        GameFlowManager flow;
        PrologueScriptFile script;

        RectTransform overlayRoot;
        RectTransform bannerRoot;
        TextMeshProUGUI bannerText;
        Button bannerActionBtn;
        TextMeshProUGUI bannerActionLabel;
        Image guideFrameImg;
        GameObject captionCurtain;
        bool busy;
        bool initialized;
        readonly List<UnityEngine.Object> ownedAssets = new();

        public bool IsActive => flow?.ActiveSave != null && flow.ActiveSave.PrologueStep != PrologueStep.Completed;
        public bool HasBlockingOverlay => captionCurtain != null && captionCurtain.activeSelf;

        public void Initialize(
            RectTransform stage,
            MainHudController hudController,
            WorldMapController mapController,
            QuestPanelController questController,
            QiqiAssistantController qiqiController,
            PetAssetCache cache,
            TMP_FontAsset font)
        {
            if (initialized) return;
            initialized = true;
            stageRoot = stage;
            hud = hudController;
            maps = mapController;
            questPanel = questController;
            qiqi = qiqiController;
            assetCache = cache;
            cnFont = font;
            flow = GameFlowManager.EnsureInstance();
            script = LoadScript();

            if (qiqi != null) qiqi.PrologueHintProvider = GetCurrentQiqiHint;
            flow.OnSaveUpdated += HandleSaveUpdated;
            if (maps != null) maps.OnMapChanged += HandleMapChanged;

            BuildOverlay();
            RefreshUiAndResume(flow.LastBattleResult);
        }

        static PrologueScriptFile LoadScript()
        {
            try
            {
                string path = Path.Combine(Application.dataPath, "_Project", "Configs", "prologue-script.json");
                if (File.Exists(path))
                    return JsonConvert.DeserializeObject<PrologueScriptFile>(File.ReadAllText(path)) ?? new PrologueScriptFile();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PrologueDirector] Failed to parse prologue-script.json: {e.Message}");
            }
            return new PrologueScriptFile();
        }

        void OnDestroy()
        {
            if (flow != null) flow.OnSaveUpdated -= HandleSaveUpdated;
            if (maps != null) maps.OnMapChanged -= HandleMapChanged;
            if (qiqi != null && qiqi.PrologueHintProvider == GetCurrentQiqiHint)
                qiqi.PrologueHintProvider = null;
            for (int i = ownedAssets.Count - 1; i >= 0; i--)
                if (ownedAssets[i] != null) Destroy(ownedAssets[i]);
            ownedAssets.Clear();
        }

        public bool TryHandleLeFeiClick()
        {
            if (!IsActive || busy) return false;
            switch (flow.ActiveSave.PrologueStep)
            {
                case PrologueStep.PickStarter: RunBeat1PickStarter(); return true;
                case PrologueStep.FirstBattleWin: RunBeat2FirstBattle(); return true;
                case PrologueStep.SecondBattleLose: RunBeat3SecondBattle(); return true;
                case PrologueStep.RematchAndGraduate: RunBeat8Rematch(); return true;
                default: return false;
            }
        }

        void HandleMapChanged(WorldMapDef map)
        {
            if (!IsActive) return;
            RefreshBannerAndHud();
            if (map == null) return;
            var step = flow.ActiveSave.PrologueStep;
            if (step == PrologueStep.HospitalHeal && map.Id == "pet_hospital")
                qiqi?.Say(TextOf(script.QiqiEvents, "enterHospital", "精灵医院到啦！快点击魔术之泉或找乐乐免费治疗吧～"), "happy", 6.5f);
            else if (step == PrologueStep.ItemshopClaimBalls && map.Id == "itemshop")
                qiqi?.Say(TextOf(script.QiqiEvents, "enterItemshop", "道具店到啦！快找林林奇领新生精灵球吧！"), "happy", 6.5f);
            else if (step == PrologueStep.CatchPigAndArrange && map.Id == "windbellcrossing")
                qiqi?.Say(TextOf(script.QiqiEvents, "enterForest", "风铃路口到啦！找到地面上的小土猪迎战捕捉吧！"), "happy", 6.5f);
        }

        void HandleSaveUpdated(PlayerSaveProfile save)
        {
            if (!IsActive || busy || save == null) return;
            if (save.PrologueStep == PrologueStep.HospitalHeal)
            {
                var starter = FindStarter(save);
                if (starter != null && starter.CurrentHp >= starter.MaxHp)
                {
                    busy = true;
                    SetStep(PrologueStep.ItemshopClaimBalls);
                    ShowBeat("beat5HospitalDone", () => { busy = false; RefreshBannerAndHud(); });
                    return;
                }
            }
            else if (save.PrologueStep == PrologueStep.ItemshopClaimBalls)
            {
                if (save.ClaimedRewardFlags.Contains(ItemShopService.PrologueNoviceBallsFlag))
                {
                    busy = true;
                    SetStep(PrologueStep.CatchPigAndArrange);
                    ShowBeat("beat6ItemshopDone", () => { busy = false; RefreshBannerAndHud(); });
                    return;
                }
            }
            else if (save.PrologueStep == PrologueStep.CatchPigAndArrange)
            {
                if (BattleSaveBridge.IsPrologueFormationReady(save))
                {
                    busy = true;
                    SetStep(PrologueStep.RematchAndGraduate);
                    ShowBeat("beat7FormationDone", () => { busy = false; RefreshBannerAndHud(); });
                    return;
                }
            }

            RefreshBannerAndHud();
        }

        void RefreshUiAndResume(BattleTransitionResult lastResult)
        {
            if (!IsActive)
            {
                SetHudChromeVisible(true);
                if (overlayRoot != null) overlayRoot.gameObject.SetActive(false);
                return;
            }

            if (overlayRoot != null) overlayRoot.gameObject.SetActive(true);
            var save = flow.ActiveSave;
            RefreshBannerAndHud();

            switch (save.PrologueStep)
            {
                case PrologueStep.IntroVision:
                    if (lastResult != null && lastResult.ChallengeId == VisionChallengeId)
                        StartCoroutine(PlayComeOutThenBeat1());
                    else
                        StartCoroutine(PlayBeat0IntroCaption());
                    break;

                case PrologueStep.PickStarter:
                    RunBeat1PickStarter();
                    break;

                case PrologueStep.FirstBattleWin:
                    if (lastResult != null && lastResult.ChallengeId == Battle1ChallengeId && lastResult.Victory)
                    {
                        flow.HealAllBagPetsFreeAndSave();
                        SetStep(PrologueStep.SecondBattleLose);
                        RunBeat3SecondBattle();
                    }
                    else
                    {
                        RunBeat2FirstBattle();
                    }
                    break;

                case PrologueStep.SecondBattleLose:
                    if (lastResult != null && lastResult.ChallengeId == Battle2ChallengeId)
                        RunBeat3DebriefAndBeat4Qiqi();
                    else
                        RunBeat3SecondBattle();
                    break;

                case PrologueStep.ReceiveQiqi:
                    RunBeat4ReceiveQiqi();
                    break;

                case PrologueStep.RematchAndGraduate:
                    if (lastResult != null && lastResult.ChallengeId == RematchChallengeId && lastResult.Victory)
                        RunBeat8Graduate();
                    break;
            }
        }

        IEnumerator PlayBeat0IntroCaption()
        {
            if (busy) yield break;
            busy = true;
            SetHudChromeVisible(false);
            if (bannerRoot != null) bannerRoot.gameObject.SetActive(false);
            EnsureCaptionCurtain();
            captionCurtain.SetActive(true);
            captionCurtain.transform.SetAsLastSibling();

            bool clicked = false;
            var btn = captionCurtain.GetComponent<Button>();
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => clicked = true);

            float elapsed = 0f;
            while (elapsed < 4.5f && !clicked)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            captionCurtain.SetActive(false);
            busy = false;
            LaunchPrologueVisionBattle();
        }

        void LaunchPrologueVisionBattle()
        {
            var req = new BattleTransitionRequest
            {
                ChallengeId = VisionChallengeId,
                Title = script.VisionBattleTitle,
                ReturnMapId = "pet_center",
                ReturnSceneName = GameFlowManager.WorldSceneName,
                ReturnToPanel = "prologue",
                FormationA = "P",
                FormationB = "G",
                Seed = 20120427,
                IsPrologueVision = true
            };
            flow.LaunchBattleScene(req);
        }

        IEnumerator PlayComeOutThenBeat1()
        {
            busy = true;
            SetHudChromeVisible(false);
            if (bannerRoot != null) bannerRoot.gameObject.SetActive(false);
            if (maps != null && maps.CurrentMap?.Id != "pet_center")
                maps.LoadMap("pet_center");

            yield return PlayComeOutFx();

            SetStep(PrologueStep.PickStarter);
            busy = false;
            RunBeat1PickStarter();
        }

        IEnumerator PlayComeOutFx()
        {
            string baseDir = GameFlowManager.ResolveExternalBasePackDir();
            string jsonPath = Path.Combine(baseDir, "prologue", "come_out_atlas.json");
            string pngPath = Path.Combine(baseDir, "prologue", "come_out_atlas.png");
            if (!File.Exists(jsonPath) || !File.Exists(pngPath))
            {
                yield return new WaitForSecondsRealtime(0.4f);
                yield break;
            }

            Texture2D tex = LoadTexture(pngPath);
            if (tex == null) yield break;

            var meta = JObject.Parse(File.ReadAllText(jsonPath));
            float fps = Mathf.Max(1f, meta.Value<float>("fps"));
            int canvasW = meta.Value<int>("canvasWidth");
            int canvasH = meta.Value<int>("canvasHeight");
            var cells = (JArray)meta["cells"];
            var seq = (JArray)meta["sequence"];

            var fxRt = CollectionAssetStore.Node(overlayRoot, "ComeOutFx",
                (CollectionAssetStore.StageWidth - canvasW) * 0.5f,
                (CollectionAssetStore.StageHeight - canvasH) * 0.5f,
                canvasW, canvasH);
            var frameRt = CollectionAssetStore.Node(fxRt, "Frame", 0, 0, canvasW, canvasH);
            var img = frameRt.gameObject.AddComponent<Image>();
            img.raycastTarget = false;

            float frameDur = 1f / fps;
            for (int i = 0; i < seq.Count; i++)
            {
                int idx = seq[i].Value<int>();
                if (idx < 0 || idx >= cells.Count)
                {
                    img.enabled = false;
                }
                else
                {
                    var c = (JObject)cells[idx];
                    int x = c.Value<int>("x"), y = c.Value<int>("y");
                    int w = c.Value<int>("w"), h = c.Value<int>("h");
                    int ox = c.Value<int>("ox"), oy = c.Value<int>("oy");
                    var sp = Sprite.Create(tex, new Rect(x, tex.height - y - h, w, h), new Vector2(0.5f, 0.5f), 100f);
                    ownedAssets.Add(sp);
                    img.sprite = sp;
                    img.enabled = true;
                    frameRt.anchoredPosition = new Vector2(ox, -oy);
                    frameRt.sizeDelta = new Vector2(w, h);
                }
                yield return new WaitForSecondsRealtime(frameDur);
            }

            Destroy(fxRt.gameObject);
        }

        void RunBeat1PickStarter()
        {
            if (busy) return;
            busy = true;
            SetHudChromeVisible(false);
            ShowBeat("beat1PickStarter", () =>
            {
                busy = false;
                SetStep(PrologueStep.FirstBattleWin);
                RunBeat2FirstBattle();
            }, select: idx =>
            {
                int picked = idx == 1 ? ClassicStarterIds.XiaoKu : idx == 2 ? ClassicStarterIds.XiaoLan : ClassicStarterIds.XiaoBao;
                flow.SwitchPrologueStarter(picked);
            });
        }

        void RunBeat2FirstBattle()
        {
            if (busy) return;
            busy = true;
            SetHudChromeVisible(false);
            var save = flow.ActiveSave;
            var (practiceId, _) = BattleSaveBridge.GetPrologueMatchup(save.StarterUnitId);
            ShowBeat("beat2FirstBattle", () =>
            {
                busy = false;
                EnsureStarterDeployedOnly(save);
                var req = flow.CreateBattleRequestFromSave(
                    Battle1ChallengeId, script.Battle1Title, "pet_center",
                    "G", new[] { practiceId }, new[] { 8 }, seed: 20120427);
                req.ReturnSceneName = GameFlowManager.WorldSceneName;
                req.ReturnToPanel = "prologue";
                flow.LaunchBattleScene(req);
            });
        }

        void RunBeat3SecondBattle()
        {
            if (busy) return;
            busy = true;
            SetHudChromeVisible(false);
            var save = flow.ActiveSave;
            var (_, counterId) = BattleSaveBridge.GetPrologueMatchup(save.StarterUnitId);
            ShowBeat("beat3SecondBattle", () =>
            {
                busy = false;
                EnsureStarterDeployedOnly(save);
                var req = flow.CreateBattleRequestFromSave(
                    Battle2ChallengeId, script.Battle2Title, "pet_center",
                    "P", new[] { counterId }, new[] { 12 }, seed: 20120428);
                req.ReturnSceneName = GameFlowManager.WorldSceneName;
                req.ReturnToPanel = "prologue";
                flow.LaunchBattleScene(req);
            });
        }

        void RunBeat3DebriefAndBeat4Qiqi()
        {
            if (busy) return;
            busy = true;
            SetHudChromeVisible(false);
            ShowBeat("beat3Debrief", () =>
            {
                busy = false;
                SetStep(PrologueStep.ReceiveQiqi);
                RunBeat4ReceiveQiqi();
            });
        }

        void RunBeat4ReceiveQiqi()
        {
            if (busy) return;
            busy = true;
            SetHudChromeVisible(true);
            ShowBeat("beat4ReceiveQiqi", () =>
            {
                busy = false;
                SetStep(PrologueStep.HospitalHeal);
                RefreshBannerAndHud();
                qiqi?.Say(TextOf(script.QiqiEvents, "afterBeat4", "先去隔壁【精灵医院】找乐乐免费恢复体力吧！"), "happy", 7.0f);
            });
        }

        void RunBeat8Rematch()
        {
            if (busy) return;
            busy = true;
            var save = flow.ActiveSave;
            var (_, counterId) = BattleSaveBridge.GetPrologueMatchup(save.StarterUnitId);
            ShowBeat("beat8Rematch", () =>
            {
                busy = false;
                var req = flow.CreateBattleRequestFromSave(
                    RematchChallengeId, script.RematchTitle, "pet_center",
                    "P", new[] { counterId }, new[] { 12 }, seed: 20120428);
                req.ReturnSceneName = GameFlowManager.WorldSceneName;
                req.ReturnToPanel = "prologue";
                flow.LaunchBattleScene(req);
            });
        }

        void RunBeat8Graduate()
        {
            if (busy) return;
            busy = true;
            var rewards = new List<RewardEntry>
            {
                RewardEntry.Currency(CurrencyIds.Gold, 3000, "金币"),
                RewardEntry.Item("ball_1", 5, "初级精灵球"),
                RewardEntry.Item("228", 5, "迷你经验果")
            };
            flow.GrantRewards(rewards, claimFlagId: GraduationClaimFlag);
            SetStep(PrologueStep.Completed);
            SetHudChromeVisible(true);
            if (overlayRoot != null) overlayRoot.gameObject.SetActive(false);

            ShowBeat("beat8Graduate", () =>
            {
                busy = false;
                qiqi?.Say(TextOf(script.QiqiEvents, "afterGraduate", "恭喜毕业！开启自由探索之旅吧！"), "happy", 9.0f);
            });
        }

        void EnsureStarterDeployedOnly(PlayerSaveProfile save)
        {
            var starter = FindStarter(save);
            if (starter == null) return;
            save.SetFormation("P");
            Array.Clear(save.Tactics.SlotPetInstanceIds, 0, save.Tactics.SlotPetInstanceIds.Length);
            save.DeployPetToSlot(starter.InstanceId, 0, "P");
            flow.SaveActive();
        }

        static OwnedPetInstance FindStarter(PlayerSaveProfile save) =>
            save?.OwnedPets?.Find(p => p.UnitId == save.StarterUnitId || ClassicStarterIds.IsValid(p.UnitId));

        void SetStep(PrologueStep next)
        {
            if (flow?.ActiveSave == null) return;
            flow.ActiveSave.PrologueStep = next;
            flow.SaveActive();
        }

        string GetCurrentQiqiHint()
        {
            if (!IsActive) return null;
            var save = flow.ActiveSave;
            switch (save.PrologueStep)
            {
                case PrologueStep.HospitalHeal:
                    return TextOf(script.QiqiHints, "HospitalHeal", "快去精灵医院找乐乐免费回血吧！");
                case PrologueStep.ItemshopClaimBalls:
                    return TextOf(script.QiqiHints, "ItemshopClaimBalls", "去道具店找林林奇领 5 颗初级精灵球吧！");
                case PrologueStep.CatchPigAndArrange:
                    bool hasPig = save.OwnedPets.Exists(p => p.UnitId == 28);
                    if (!hasPig)
                    {
                        if (save.GetItemCount("ball_1") < 1)
                        {
                            save.AddItem("ball_1", 3);
                            flow.SaveActive();
                            return TextOf(script.QiqiHints, "CatchPigNoBalls", "已补发 3 颗初级精灵球，快去风铃路口抓小土猪吧！");
                        }
                        return TextOf(script.QiqiHints, "CatchPig", "去风铃路口捕捉肉盾小土猪吧！");
                    }
                    return TextOf(script.QiqiHints, "ArrangeFormation", "点底栏【战术】把小土猪放前排、主宠放后排吧！");
                case PrologueStep.RematchAndGraduate:
                    return TextOf(script.QiqiHints, "RematchAndGraduate", "回精灵中心找乐飞再战赢取毕业大礼吧！");
                default:
                    return TextOf(script.QiqiHints, "Default", "在精灵中心点击乐飞即可继续序章指引哦！");
            }
        }

        void RefreshBannerAndHud()
        {
            if (!IsActive)
            {
                SetHudChromeVisible(true);
                if (bannerRoot != null) bannerRoot.gameObject.SetActive(false);
                if (guideFrameImg != null) guideFrameImg.gameObject.SetActive(false);
                return;
            }

            var save = flow.ActiveSave;
            var step = save.PrologueStep;
            bool showHud = step >= PrologueStep.ReceiveQiqi;
            SetHudChromeVisible(showHud);

            bool showBanner = step >= PrologueStep.HospitalHeal && step <= PrologueStep.RematchAndGraduate;
            if (bannerRoot != null) bannerRoot.gameObject.SetActive(showBanner);
            if (!showBanner)
            {
                if (guideFrameImg != null) guideFrameImg.gameObject.SetActive(false);
                return;
            }

            string text = "";
            string btnLabel = "";
            Action btnAction = null;
            bool highlightTactics = false;

            switch (step)
            {
                case PrologueStep.HospitalHeal:
                    text = TextOf(script.Banners, "HospitalHeal", "前往精灵医院免费恢复主宠体力");
                    btnLabel = maps?.CurrentMap?.Id == "pet_hospital" ? "点击泉水" : "前往医院";
                    btnAction = () =>
                    {
                        if (maps?.CurrentMap?.Id != "pet_hospital") maps?.LoadMap("pet_hospital");
                        else hud?.OnHospitalHealClicked();
                    };
                    break;

                case PrologueStep.ItemshopClaimBalls:
                    text = TextOf(script.Banners, "ItemshopClaimBalls", "前往道具店找林林奇领 5 颗初级精灵球");
                    btnLabel = maps?.CurrentMap?.Id == "itemshop" ? "问奇奇" : "前往道具店";
                    btnAction = () =>
                    {
                        if (maps?.CurrentMap?.Id != "itemshop") maps?.LoadMap("itemshop");
                        else qiqi?.Say(TextOf(script.QiqiEvents, "enterItemshop", "点击柜台前的林林奇领取精灵球！"), "happy", 5f);
                    };
                    break;

                case PrologueStep.CatchPigAndArrange:
                    bool hasPig = save.OwnedPets.Exists(p => p.UnitId == 28);
                    if (!hasPig)
                    {
                        text = TextOf(script.Banners, "CatchPig", "前往风铃路口捕捉肉盾小土猪");
                        btnLabel = maps?.CurrentMap?.Id == "windbellcrossing" ? "寻找小土猪" : "前往风铃路口";
                        btnAction = () =>
                        {
                            if (maps?.CurrentMap?.Id != "windbellcrossing") maps?.LoadMap("windbellcrossing");
                            else qiqi?.Say(TextOf(script.QiqiEvents, "enterForest", "点击草地上的小土猪迎战捕捉！"), "happy", 5f);
                        };
                    }
                    else
                    {
                        text = TextOf(script.Banners, "ArrangeFormation", "打开战术将小土猪放前排、主宠放后排");
                        btnLabel = "打开战术";
                        btnAction = () => hud?.OpenTactics();
                        highlightTactics = true;
                    }
                    break;

                case PrologueStep.RematchAndGraduate:
                    text = TextOf(script.Banners, "RematchAndGraduate", "回精灵中心找乐飞再战赢取毕业奖励");
                    btnLabel = maps?.CurrentMap?.Id == "pet_center" ? "挑战乐飞" : "回精灵中心";
                    btnAction = () =>
                    {
                        if (maps?.CurrentMap?.Id != "pet_center") maps?.LoadMap("pet_center");
                        else RunBeat8Rematch();
                    };
                    break;
            }

            if (bannerText != null) bannerText.text = text;
            if (bannerActionLabel != null) bannerActionLabel.text = btnLabel;
            if (bannerActionBtn != null)
            {
                bannerActionBtn.onClick.RemoveAllListeners();
                if (btnAction != null) bannerActionBtn.onClick.AddListener(() => btnAction());
            }

            if (guideFrameImg != null)
            {
                guideFrameImg.gameObject.SetActive(highlightTactics);
                if (highlightTactics) PositionGuideFrameOnTactics();
            }
        }

        void PositionGuideFrameOnTactics()
        {
            var tacticsBtn = stageRoot.Find("OfficialControlBar/CB_btn_tactics") as RectTransform
                ?? stageRoot.Find("OfficialControlBar/CB_btn_pet") as RectTransform;
            if (tacticsBtn == null || guideFrameImg == null) return;
            var rt = guideFrameImg.rectTransform;
            rt.position = tacticsBtn.position;
            rt.sizeDelta = new Vector2(138f, 138f);
        }

        void SetHudChromeVisible(bool visible)
        {
            if (stageRoot == null) return;
            var bar = stageRoot.Find("OfficialControlBar");
            if (bar != null) bar.gameObject.SetActive(visible);
            var story = stageRoot.Find("StoryJourney");
            if (story != null) story.gameObject.SetActive(visible && !IsActive);
        }

        void ShowBeat(string beatKey, Action finished, Action<int> select = null)
        {
            if (questPanel == null || script?.Beats == null || !script.Beats.TryGetValue(beatKey, out var beat) || beat?.Lines == null || beat.Lines.Count == 0)
            {
                finished?.Invoke();
                return;
            }

            var save = flow.ActiveSave;
            int starterId = save != null ? save.StarterUnitId : ClassicStarterIds.XiaoBao;
            var (practiceId, counterId) = BattleSaveBridge.GetPrologueMatchup(starterId);
            string starterName = ClassicStarterIds.GetDisplayName(starterId);
            string practiceName = ClassicStarterIds.GetDisplayName(practiceId);
            string counterName = flow.FullUnitCatalog != null && flow.FullUnitCatalog.TryGetValue(counterId, out var u)
                ? u.Name : $"精灵#{counterId}";

            var lines = new List<OfficialDialogueLine>(beat.Lines.Count);
            foreach (var raw in beat.Lines)
            {
                string body = (raw.Text ?? "")
                    .Replace("{starterName}", starterName)
                    .Replace("{practiceName}", practiceName)
                    .Replace("{counterName}", counterName);
                var line = new OfficialDialogueLine { Speaker = raw.Speaker ?? "", Npc = raw.Npc, Text = body };
                IReadOnlyList<string> choices = raw.UseStarterChoices ? script.StarterChoices : raw.Choices;
                if (choices != null)
                {
                    foreach (var c in choices)
                        line.Choices.Add(new OfficialDialogueChoice { Text = c });
                }
                lines.Add(line);
            }
            questPanel.ShowExternalDialogue(lines, finished, finished, select, beat.Expression);
        }

        static string TextOf(Dictionary<string, string> dict, string key, string fallback) =>
            dict != null && dict.TryGetValue(key, out var val) && !string.IsNullOrEmpty(val) ? val : fallback;

        void BuildOverlay()
        {
            overlayRoot = CollectionAssetStore.Node(stageRoot, "PrologueOverlay", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            overlayRoot.SetAsLastSibling();

            bannerRoot = CollectionAssetStore.Node(overlayRoot, "PrologueBanner", 420, 14, 1080, 68);
            var bg = bannerRoot.gameObject.AddComponent<Image>();
            bg.sprite = assetCache?.LoadExternalSprite("prologue/guide_tip_bg.png");
            if (bg.sprite == null) bg.color = new Color32(28, 42, 78, 224);
            bg.raycastTarget = false;

            var txtRt = CollectionAssetStore.Node(bannerRoot, "Text", 26, 6, 860, 56);
            bannerText = txtRt.gameObject.AddComponent<TextMeshProUGUI>();
            bannerText.font = cnFont;
            bannerText.fontSize = 23;
            bannerText.color = new Color32(255, 245, 200, 255);
            bannerText.alignment = TextAlignmentOptions.MidlineLeft;
            bannerText.outlineWidth = 0.2f;
            bannerText.outlineColor = new Color32(24, 16, 8, 255);
            bannerText.raycastTarget = false;

            var actRt = CollectionAssetStore.Node(bannerRoot, "ActionBtn", 900, 11, 160, 46);
            var actImg = actRt.gameObject.AddComponent<Image>();
            actImg.color = new Color32(242, 174, 46, 255);
            bannerActionBtn = actRt.gameObject.AddComponent<Button>();
            bannerActionBtn.targetGraphic = actImg;
            bannerActionBtn.navigation = new Navigation { mode = Navigation.Mode.None };

            var actLblRt = CollectionAssetStore.Node(actRt, "Label", 0, 0, 160, 46);
            bannerActionLabel = actLblRt.gameObject.AddComponent<TextMeshProUGUI>();
            bannerActionLabel.font = cnFont;
            bannerActionLabel.fontSize = 22;
            bannerActionLabel.color = new Color32(58, 26, 4, 255);
            bannerActionLabel.fontStyle = FontStyles.Bold;
            bannerActionLabel.alignment = TextAlignmentOptions.Center;
            bannerActionLabel.raycastTarget = false;
            bannerRoot.gameObject.SetActive(false);

            var gfRt = CollectionAssetStore.Node(overlayRoot, "GuideFrame", 0, 0, 138, 138);
            guideFrameImg = gfRt.gameObject.AddComponent<Image>();
            guideFrameImg.sprite = assetCache?.LoadExternalSprite("prologue/guide_frame.png");
            guideFrameImg.preserveAspect = true;
            guideFrameImg.raycastTarget = false;
            guideFrameImg.gameObject.SetActive(false);
        }

        void EnsureCaptionCurtain()
        {
            if (captionCurtain != null) return;
            var rt = CollectionAssetStore.Node(overlayRoot, "IntroVisionCurtain", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Color.black;
            rt.gameObject.AddComponent<Button>().targetGraphic = img;

            var lblRt = CollectionAssetStore.Node(rt, "Caption", 200, 460, 1520, 140);
            var lbl = lblRt.gameObject.AddComponent<TextMeshProUGUI>();
            lbl.font = cnFont;
            lbl.fontSize = 44;
            lbl.color = Color.white;
            lbl.alignment = TextAlignmentOptions.Center;
            lbl.text = script.IntroCaption;
            lbl.raycastTarget = false;

            var subRt = CollectionAssetStore.Node(rt, "Hint", 200, 620, 1520, 50);
            var sub = subRt.gameObject.AddComponent<TextMeshProUGUI>();
            sub.font = cnFont;
            sub.fontSize = 24;
            sub.color = new Color32(255, 224, 140, 210);
            sub.alignment = TextAlignmentOptions.Center;
            sub.text = script.IntroHint;
            sub.raycastTarget = false;

            captionCurtain = rt.gameObject;
        }

        Texture2D LoadTexture(string path)
        {
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(File.ReadAllBytes(path), true))
                {
                    Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                ownedAssets.Add(tex);
                return tex;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PrologueDirector] Failed to load '{path}': {e.Message}");
                return null;
            }
        }
    }
}
