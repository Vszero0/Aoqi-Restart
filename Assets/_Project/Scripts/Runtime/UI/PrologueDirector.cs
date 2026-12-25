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
        GameObject roleCreatePanel;
        GameObject starterPickPanel;
        bool busy;
        bool initialized;
        readonly List<UnityEngine.Object> ownedAssets = new();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        RectTransform debugToggleBtn;
        RectTransform debugPanel;
        TextMeshProUGUI debugStatusText;
#endif

        public bool IsActive => flow?.ActiveSave != null && flow.ActiveSave.PrologueStep != PrologueStep.Completed;
        public bool HasBlockingOverlay =>
            (captionCurtain != null && captionCurtain.activeSelf)
            || (roleCreatePanel != null && roleCreatePanel.activeSelf)
            || (starterPickPanel != null && starterPickPanel.activeSelf);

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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            BuildDebugToggleButton();
#endif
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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void BuildDebugToggleButton()
        {
            if (debugToggleBtn != null || stageRoot == null) return;
            debugToggleBtn = CollectionAssetStore.Node(stageRoot, "PrologueDebugToggleBtn", 1756, 14, 150, 42);
            var img = debugToggleBtn.gameObject.AddComponent<Image>();
            img.color = new Color32(28, 52, 98, 224);
            var btn = debugToggleBtn.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(ToggleDebugPanel);

            var lrt = CollectionAssetStore.Node(debugToggleBtn, "Lbl", 0, 0, 150, 42);
            var txt = lrt.gameObject.AddComponent<TextMeshProUGUI>();
            txt.font = cnFont;
            txt.fontSize = 20;
            txt.fontStyle = FontStyles.Bold;
            txt.color = new Color32(255, 220, 110, 255);
            txt.alignment = TextAlignmentOptions.Center;
            txt.text = "序章调试 ▾";
            txt.raycastTarget = false;
            debugToggleBtn.SetAsLastSibling();
        }

        void ToggleDebugPanel()
        {
            if (debugPanel == null) BuildDebugPanel();
            bool next = !debugPanel.gameObject.activeSelf;
            debugPanel.gameObject.SetActive(next);
            if (next)
            {
                debugPanel.SetAsLastSibling();
                if (debugToggleBtn != null) debugToggleBtn.SetAsLastSibling();
                RefreshDebugStatus();
            }
        }

        void RefreshDebugStatus()
        {
            if (debugStatusText == null || flow?.ActiveSave == null) return;
            var s = flow.ActiveSave;
            string starter = ClassicStarterIds.GetDisplayName(s.StarterUnitId);
            string sex = s.Gender == 1 ? "女" : "男";
            debugStatusText.text = $"状态：{s.PrologueStep} | 地图：{maps?.CurrentMap?.Id ?? s.CurrentMapId} | {s.PlayerName}({sex}) | {starter}";
        }

        void BuildDebugPanel()
        {
            debugPanel = CollectionAssetStore.Node(stageRoot, "PrologueDebugPanel", 1360, 66, 546, 860);
            var bg = debugPanel.gameObject.AddComponent<Image>();
            bg.color = new Color32(14, 22, 42, 242);

            var titleRt = CollectionAssetStore.Node(debugPanel, "Title", 18, 12, 420, 38);
            var title = titleRt.gameObject.AddComponent<TextMeshProUGUI>();
            title.font = cnFont;
            title.fontSize = 24;
            title.fontStyle = FontStyles.Bold;
            title.color = new Color32(255, 214, 102, 255);
            title.text = "序章单步调试台（纯鼠标点击）";

            AddDebugBtn(debugPanel, "×", 492, 10, 40, 36, new Color32(150, 48, 48, 255), () => debugPanel.gameObject.SetActive(false));

            var stRt = CollectionAssetStore.Node(debugPanel, "Status", 18, 52, 510, 46);
            debugStatusText = stRt.gameObject.AddComponent<TextMeshProUGUI>();
            debugStatusText.font = cnFont;
            debugStatusText.fontSize = 18;
            debugStatusText.color = new Color32(200, 225, 255, 255);
            debugStatusText.enableWordWrapping = true;

            AddDebugBtn(debugPanel, "热重载文案 JSON", 18, 108, 248, 42, new Color32(46, 126, 86, 255), () =>
            {
                script = LoadScript();
                if (captionCurtain != null) { Destroy(captionCurtain); captionCurtain = null; }
                RefreshBannerAndHud();
                RefreshDebugStatus();
                qiqi?.Say("已热重载 prologue-script.json！新文案立刻生效～", "happy", 4f);
            });
            AddDebugBtn(debugPanel, "退出序章(自由态)", 280, 108, 248, 42, new Color32(118, 66, 150, 255), () => DebugJump("completed"));

            AddDebugBtn(debugPanel, "主宠:小爆", 18, 160, 162, 38, new Color32(168, 68, 46, 255), () => DebugSwitchStarter(ClassicStarterIds.XiaoBao));
            AddDebugBtn(debugPanel, "主宠:小酷", 192, 160, 162, 38, new Color32(52, 134, 68, 255), () => DebugSwitchStarter(ClassicStarterIds.XiaoKu));
            AddDebugBtn(debugPanel, "主宠:小蓝", 366, 160, 162, 38, new Color32(46, 108, 174, 255), () => DebugSwitchStarter(ClassicStarterIds.XiaoLan));

            var items = new (string label, string key)[]
            {
                ("Beat 0 · 黑屏字幕 → 幻象战", "beat0_caption"),
                ("Beat 0 · 直进神属五王幻象战", "beat0_battle"),
                ("Beat 0b · 蓝色光柱落地", "beat0_comeout"),
                ("Beat 1a · 官方选性别+昵称", "beat1_role"),
                ("Beat 1b · 乐飞欢迎+选三主宠", "beat1"),
                ("Beat 1c · 直开三主宠展示", "beat1_starter_only"),
                ("Beat 2 · 乐飞热身首战(赢)", "beat2"),
                ("Beat 3 · 逆属性次战(输)", "beat3"),
                ("Beat 3b · 乐飞抱小土猪复盘", "beat3_debrief"),
                ("Beat 4 · 领奇奇解锁底栏", "beat4"),
                ("Beat 5 · 精灵医院免费回血", "beat5"),
                ("Beat 6 · 道具店林林奇领球", "beat6"),
                ("Beat 7a · 风铃路口抓小土猪", "beat7_catch"),
                ("Beat 7b · 战术面板布阵指引", "beat7_arrange"),
                ("Beat 8 · 精灵中心再战乐飞", "beat8_rematch"),
                ("Beat 8b · 毕业发奖与寄语", "beat8_graduate"),
            };

            float y = 212f;
            for (int i = 0; i < items.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                string key = items[i].key;
                AddDebugBtn(debugPanel, items[i].label, 18 + col * 260, y + row * 50, 250, 42,
                    new Color32(42, 66, 110, 255), () => DebugJump(key));
            }
            debugPanel.gameObject.SetActive(false);
        }

        void AddDebugBtn(RectTransform parent, string label, float x, float y, float w, float h, Color32 bgCol, Action onClick)
        {
            var rt = CollectionAssetStore.Node(parent, "Btn_" + label, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = bgCol;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => onClick?.Invoke());

            var lrt = CollectionAssetStore.Node(rt, "Lbl", 4, 0, w - 8, h);
            var txt = lrt.gameObject.AddComponent<TextMeshProUGUI>();
            txt.font = cnFont;
            txt.fontSize = 19;
            txt.color = Color.white;
            txt.alignment = TextAlignmentOptions.Center;
            txt.text = label;
            txt.raycastTarget = false;
        }

        void DebugSwitchStarter(int starterId)
        {
            flow.SwitchPrologueStarter(starterId);
            RefreshDebugStatus();
            qiqi?.Say($"已切换序章主宠为【{ClassicStarterIds.GetDisplayName(starterId)}】(Lv.10)！", "happy", 3.5f);
        }

        void DebugJump(string key)
        {
            StopAllCoroutines();
            busy = false;
            script = LoadScript();
            if (captionCurtain != null) captionCurtain.SetActive(false);
            if (roleCreatePanel != null) roleCreatePanel.SetActive(false);
            if (starterPickPanel != null) starterPickPanel.SetActive(false);
            if (overlayRoot != null) overlayRoot.gameObject.SetActive(true);
            if (debugPanel != null) debugPanel.gameObject.SetActive(false);
            var save = flow.ActiveSave;
            if (save == null) return;

            var starter = FindStarter(save);
            if (starter == null)
            {
                int hp = flow.ResolvePetMaxHp(save.StarterUnitId, 10);
                starter = save.AddPet(save.StarterUnitId, 10, hp);
            }

            switch (key)
            {
                case "completed":
                    SetStep(PrologueStep.Completed);
                    SetHudChromeVisible(true);
                    if (overlayRoot != null) overlayRoot.gameObject.SetActive(false);
                    break;

                case "beat0_caption":
                    SetStep(PrologueStep.IntroVision);
                    StartCoroutine(PlayBeat0IntroCaption());
                    break;

                case "beat0_battle":
                    SetStep(PrologueStep.IntroVision);
                    LaunchPrologueVisionBattle();
                    break;

                case "beat0_comeout":
                    SetStep(PrologueStep.IntroVision);
                    StartCoroutine(PlayComeOutThenBeat1());
                    break;

                case "beat1_role":
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    SetStep(PrologueStep.PickStarter);
                    OpenRoleCreationPanel(() => RunBeat1PickStarter());
                    break;

                case "beat1":
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    SetStep(PrologueStep.PickStarter);
                    RunBeat1PickStarter();
                    break;

                case "beat1_starter_only":
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    SetStep(PrologueStep.PickStarter);
                    OpenStarterSelectionPanel(() =>
                    {
                        SetStep(PrologueStep.FirstBattleWin);
                        RunBeat2FirstBattle();
                    });
                    break;

                case "beat2":
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    starter.CurrentHp = starter.MaxHp;
                    save.Gold = 0;
                    SetStep(PrologueStep.FirstBattleWin);
                    RunBeat2FirstBattle();
                    break;

                case "beat3":
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    starter.CurrentHp = starter.MaxHp;
                    save.Gold = 0;
                    SetStep(PrologueStep.SecondBattleLose);
                    RunBeat3SecondBattle();
                    break;

                case "beat3_debrief":
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    starter.CurrentHp = 0;
                    save.Gold = 0;
                    SetStep(PrologueStep.SecondBattleLose);
                    RunBeat3DebriefAndBeat4Qiqi();
                    break;

                case "beat4":
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    starter.CurrentHp = 0;
                    save.Gold = 0;
                    SetStep(PrologueStep.ReceiveQiqi);
                    RunBeat4ReceiveQiqi();
                    break;

                case "beat5":
                    starter.CurrentHp = 0;
                    save.Gold = 0;
                    SetStep(PrologueStep.HospitalHeal);
                    if (maps != null && maps.CurrentMap?.Id != "pet_hospital") maps.LoadMap("pet_hospital");
                    RefreshBannerAndHud();
                    break;

                case "beat6":
                    starter.CurrentHp = starter.MaxHp;
                    save.ClaimedRewardFlags.Remove(ItemShopService.PrologueNoviceBallsFlag);
                    SetStep(PrologueStep.ItemshopClaimBalls);
                    if (maps != null && maps.CurrentMap?.Id != "itemshop") maps.LoadMap("itemshop");
                    RefreshBannerAndHud();
                    break;

                case "beat7_catch":
                    starter.CurrentHp = starter.MaxHp;
                    save.OwnedPets.RemoveAll(p => p.UnitId == 28);
                    if (save.GetItemCount("ball_1") < 5) save.AddItem("ball_1", 5);
                    SetStep(PrologueStep.CatchPigAndArrange);
                    if (maps != null && maps.CurrentMap?.Id != "windbellcrossing") maps.LoadMap("windbellcrossing");
                    RefreshBannerAndHud();
                    break;

                case "beat7_arrange":
                    starter.CurrentHp = starter.MaxHp;
                    if (!save.OwnedPets.Exists(p => p.UnitId == 28))
                        save.AddPet(28, 10, flow.ResolvePetMaxHp(28, 10));
                    EnsureStarterDeployedOnly(save);
                    SetStep(PrologueStep.CatchPigAndArrange);
                    RefreshBannerAndHud();
                    break;

                case "beat8_rematch":
                    starter.CurrentHp = starter.MaxHp;
                    var pig = save.OwnedPets.Find(p => p.UnitId == 28)
                        ?? save.AddPet(28, 10, flow.ResolvePetMaxHp(28, 10));
                    pig.CurrentHp = pig.MaxHp;
                    save.SetFormation("P");
                    Array.Clear(save.Tactics.SlotPetInstanceIds, 0, save.Tactics.SlotPetInstanceIds.Length);
                    save.DeployPetToSlot(pig.InstanceId, 0, "P");
                    save.DeployPetToSlot(starter.InstanceId, 3, "P");
                    SetStep(PrologueStep.RematchAndGraduate);
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    RefreshBannerAndHud();
                    break;

                case "beat8_graduate":
                    save.ClaimedRewardFlags.Remove(GraduationClaimFlag);
                    SetStep(PrologueStep.RematchAndGraduate);
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    RunBeat8Graduate();
                    break;
            }
            RefreshDebugStatus();
        }
#endif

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
            OpenRoleCreationPanel(() => RunBeat1PickStarter());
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
                OpenStarterSelectionPanel(() =>
                {
                    SetStep(PrologueStep.FirstBattleWin);
                    RunBeat2FirstBattle();
                });
            });
        }

        static readonly string[] RandomNicknames =
        {
            "星光小奥奇", "烈焰追风者", "清涧游侠", "神宠大师", "奇迹少年",
            "奥奇学院新生", "时空旅人", "银河训练师", "五王见证者", "风铃守护者"
        };

        void OpenRoleCreationPanel(Action onDone)
        {
            if (roleCreatePanel != null) Destroy(roleCreatePanel);
            SetHudChromeVisible(false);
            if (overlayRoot != null) overlayRoot.gameObject.SetActive(true);

            var root = CollectionAssetStore.Node(overlayRoot, "OfficialRoleCreatePanel", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            roleCreatePanel = root.gameObject;
            root.SetAsLastSibling();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugToggleBtn != null) debugToggleBtn.SetAsLastSibling();
#endif

            // Official blue sci-fi magic-circle stage backdrop from login/activate_res.swf
            var bgImg = CollectionAssetStore.Node(root, "Bg", 0, 0, 1920, 1120).gameObject.AddComponent<Image>();
            bgImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/bg.png");
            if (bgImg.sprite == null) bgImg.color = new Color32(14, 34, 76, 255);

            var hdr = CollectionAssetStore.Node(root, "Header", 560, 34, 800, 68).gameObject.AddComponent<TextMeshProUGUI>();
            hdr.font = cnFont;
            hdr.fontSize = 42;
            hdr.fontStyle = FontStyles.Bold;
            hdr.color = new Color32(255, 224, 110, 255);
            hdr.outlineWidth = 0.25f;
            hdr.outlineColor = new Color32(12, 28, 66, 255);
            hdr.alignment = TextAlignmentOptions.Center;
            hdr.text = "选择你的小奥奇形象与昵称";
            hdr.raycastTarget = false;

            int chosenGender = flow?.ActiveSave?.Gender ?? 0;

            var boyRt = CollectionAssetStore.Node(root, "BoyBtn", 260, 130, 620, 680);
            var boyImg = boyRt.gameObject.AddComponent<Image>();
            boyImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/boy.png");
            boyImg.preserveAspect = true;
            var boyBtn = boyRt.gameObject.AddComponent<Button>();
            boyBtn.targetGraphic = boyImg;

            var girlRt = CollectionAssetStore.Node(root, "GirlBtn", 1040, 130, 620, 680);
            var girlImg = girlRt.gameObject.AddComponent<Image>();
            girlImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/girl.png");
            girlImg.preserveAspect = true;
            var girlBtn = girlRt.gameObject.AddComponent<Button>();
            girlBtn.targetGraphic = girlImg;

            var boyLbl = CollectionAssetStore.Node(root, "BoyLabel", 440, 816, 260, 48).gameObject.AddComponent<TextMeshProUGUI>();
            boyLbl.font = cnFont; boyLbl.fontSize = 32; boyLbl.fontStyle = FontStyles.Bold;
            boyLbl.alignment = TextAlignmentOptions.Center; boyLbl.text = "♂ 男小奥奇"; boyLbl.raycastTarget = false;

            var girlLbl = CollectionAssetStore.Node(root, "GirlLabel", 1220, 816, 260, 48).gameObject.AddComponent<TextMeshProUGUI>();
            girlLbl.font = cnFont; girlLbl.fontSize = 32; girlLbl.fontStyle = FontStyles.Bold;
            girlLbl.alignment = TextAlignmentOptions.Center; girlLbl.text = "♀ 女小奥奇"; girlLbl.raycastTarget = false;

            void RefreshGenderVisual()
            {
                bool isBoy = chosenGender == 0;
                boyImg.color = isBoy ? Color.white : new Color(0.55f, 0.62f, 0.78f, 0.78f);
                boyRt.localScale = isBoy ? Vector3.one : Vector3.one * 0.90f;
                boyLbl.color = isBoy ? new Color32(110, 232, 255, 255) : new Color32(150, 170, 200, 200);

                girlImg.color = !isBoy ? Color.white : new Color(0.55f, 0.62f, 0.78f, 0.78f);
                girlRt.localScale = !isBoy ? Vector3.one : Vector3.one * 0.90f;
                girlLbl.color = !isBoy ? new Color32(255, 160, 218, 255) : new Color32(150, 170, 200, 200);
            }
            boyBtn.onClick.AddListener(() => { chosenGender = 0; RefreshGenderVisual(); });
            girlBtn.onClick.AddListener(() => { chosenGender = 1; RefreshGenderVisual(); });
            RefreshGenderVisual();

            // Nickname input + official dice button
            var nameBox = CollectionAssetStore.Node(root, "NameBox", 660, 884, 510, 64);
            var nameBg = nameBox.gameObject.AddComponent<Image>();
            nameBg.color = new Color32(250, 248, 238, 248);

            var textArea = CollectionAssetStore.Node(nameBox, "TextArea", 18, 6, 474, 52);
            textArea.gameObject.AddComponent<RectMask2D>();
            var inputText = CollectionAssetStore.Node(textArea, "Text", 0, 0, 474, 52).gameObject.AddComponent<TextMeshProUGUI>();
            inputText.font = cnFont; inputText.fontSize = 28; inputText.color = new Color32(36, 24, 14, 255);
            inputText.alignment = TextAlignmentOptions.MidlineLeft;
            var phText = CollectionAssetStore.Node(textArea, "Placeholder", 0, 0, 474, 52).gameObject.AddComponent<TextMeshProUGUI>();
            phText.font = cnFont; phText.fontSize = 26; phText.color = new Color32(140, 130, 118, 200);
            phText.alignment = TextAlignmentOptions.MidlineLeft; phText.text = "请输入你的奥奇名";

            var inputField = nameBox.gameObject.AddComponent<TMP_InputField>();
            inputField.textViewport = textArea;
            inputField.textComponent = inputText;
            inputField.placeholder = phText;
            inputField.characterLimit = 12;
            inputField.text = string.IsNullOrWhiteSpace(flow?.ActiveSave?.PlayerName) ? "小奥奇" : flow.ActiveSave.PlayerName;

            var diceRt = CollectionAssetStore.Node(root, "DiceBtn", 1184, 880, 72, 72);
            var diceImg = diceRt.gameObject.AddComponent<Image>();
            diceImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/btn_dice.png");
            if (diceImg.sprite == null) diceImg.color = new Color32(240, 184, 54, 255);
            diceImg.preserveAspect = true;
            var diceBtn = diceRt.gameObject.AddComponent<Button>();
            diceBtn.targetGraphic = diceImg;
            diceBtn.onClick.AddListener(() =>
            {
                inputField.text = RandomNicknames[UnityEngine.Random.Range(0, RandomNicknames.Length)];
            });

            // Official 「完成」 button
            var okRt = CollectionAssetStore.Node(root, "OkBtn", 810, 974, 300, 112);
            var okImg = okRt.gameObject.AddComponent<Image>();
            okImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/btn_ok.png");
            okImg.preserveAspect = true;
            if (okImg.sprite == null) okImg.color = new Color32(242, 174, 46, 255);
            var okBtn = okRt.gameObject.AddComponent<Button>();
            okBtn.targetGraphic = okImg;
            okBtn.onClick.AddListener(() =>
            {
                if (flow?.ActiveSave != null)
                {
                    flow.ActiveSave.Gender = chosenGender;
                    string nick = (inputField.text ?? "").Trim();
                    flow.ActiveSave.PlayerName = string.IsNullOrEmpty(nick) ? "小奥奇" : nick;
                    flow.SaveActive();
                }
                Destroy(roleCreatePanel);
                roleCreatePanel = null;
                onDone?.Invoke();
            });
        }

        void OpenStarterSelectionPanel(Action onDone)
        {
            if (starterPickPanel != null) Destroy(starterPickPanel);
            SetHudChromeVisible(false);
            if (overlayRoot != null) overlayRoot.gameObject.SetActive(true);

            var root = CollectionAssetStore.Node(overlayRoot, "OfficialStarterPickPanel", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            starterPickPanel = root.gameObject;
            root.SetAsLastSibling();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugToggleBtn != null) debugToggleBtn.SetAsLastSibling();
#endif

            var bgImg = CollectionAssetStore.Node(root, "Bg", 0, 0, 1920, 1120).gameObject.AddComponent<Image>();
            bgImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/bg.png");
            if (bgImg.sprite == null) bgImg.color = new Color32(14, 34, 76, 255);

            var hdr = CollectionAssetStore.Node(root, "Header", 460, 42, 1000, 70).gameObject.AddComponent<TextMeshProUGUI>();
            hdr.font = cnFont; hdr.fontSize = 44; hdr.fontStyle = FontStyles.Bold;
            hdr.color = new Color32(255, 224, 110, 255);
            hdr.outlineWidth = 0.25f; hdr.outlineColor = new Color32(12, 28, 66, 255);
            hdr.alignment = TextAlignmentOptions.Center;
            hdr.text = "挑选你的初代初始伙伴";
            hdr.raycastTarget = false;

            var starters = new (int id, string name, string desc, Color32 accent)[]
            {
                (ClassicStarterIds.XiaoBao, "小爆", "火系 · 利爪\n高爆发物理输出，超杀附带灼烧！", new Color32(255, 116, 66, 255)),
                (ClassicStarterIds.XiaoKu,  "小酷", "草系 · 平衡\n攻守兼备稳健全能，超杀附带中毒！", new Color32(82, 220, 110, 255)),
                (ClassicStarterIds.XiaoLan, "小蓝", "水系 · 射击\n精准暴击远程射手，超杀附带冻伤！", new Color32(76, 178, 255, 255)),
            };

            int pickedId = flow?.ActiveSave != null ? ClassicStarterIds.Normalize(flow.ActiveSave.StarterUnitId) : ClassicStarterIds.XiaoBao;
            var borders = new Image[3];
            var cards = new RectTransform[3];

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var st = starters[i];
                float cx = 180 + i * 540;

                var borderRt = CollectionAssetStore.Node(root, $"StarterBorder_{st.id}", cx - 6, 154, 492, 742);
                var borderImg = borderRt.gameObject.AddComponent<Image>();
                borderImg.color = st.accent;
                borders[i] = borderImg;

                var cardRt = CollectionAssetStore.Node(root, $"StarterCard_{st.id}", cx, 160, 480, 730);
                cards[i] = cardRt;
                var cardImg = cardRt.gameObject.AddComponent<Image>();
                cardImg.color = new Color32(18, 34, 68, 232);
                var btn = cardRt.gameObject.AddComponent<Button>();
                btn.targetGraphic = cardImg;
                btn.onClick.AddListener(() =>
                {
                    pickedId = st.id;
                    RefreshStarterCards();
                });

                // Live 2x MSAA animated pet_large showcase!
                var petRt = CollectionAssetStore.Node(cardRt, "PetAnim", 240, 420, 320, 320);
                var petImg = petRt.gameObject.AddComponent<Image>();
                petImg.raycastTarget = false;
                var anim = petRt.gameObject.AddComponent<PetIdleAnimator>();
                anim.Play(petImg, assetCache, st.id, new Vector2(240f, -450f), 2.1f, 380f, 360f);

                // Official element + role icons
                var tpl = PetAssetCache.GetTemplate(st.id);
                if (tpl != null && assetCache != null)
                {
                    var elemRt = CollectionAssetStore.Node(cardRt, "ElemIcon", 24, 22, 54, 54);
                    var eImg = elemRt.gameObject.AddComponent<Image>();
                    eImg.sprite = assetCache.GetElementIcon(tpl.Element);
                    eImg.preserveAspect = true; eImg.raycastTarget = false;

                    var roleRt = CollectionAssetStore.Node(cardRt, "RoleIcon", 88, 22, 54, 54);
                    var rImg = roleRt.gameObject.AddComponent<Image>();
                    rImg.sprite = assetCache.GetRoleIcon(tpl.Role);
                    rImg.preserveAspect = true; rImg.raycastTarget = false;
                }

                var nameLbl = CollectionAssetStore.Node(cardRt, "Name", 20, 476, 440, 56).gameObject.AddComponent<TextMeshProUGUI>();
                nameLbl.font = cnFont; nameLbl.fontSize = 38; nameLbl.fontStyle = FontStyles.Bold;
                nameLbl.color = Color.white; nameLbl.alignment = TextAlignmentOptions.Center;
                nameLbl.text = st.name; nameLbl.raycastTarget = false;

                var descLbl = CollectionAssetStore.Node(cardRt, "Desc", 28, 544, 424, 150).gameObject.AddComponent<TextMeshProUGUI>();
                descLbl.font = cnFont; descLbl.fontSize = 24;
                descLbl.color = new Color32(226, 238, 255, 255); descLbl.alignment = TextAlignmentOptions.Top;
                descLbl.text = st.desc; descLbl.raycastTarget = false;
            }

            void RefreshStarterCards()
            {
                for (int i = 0; i < 3; i++)
                {
                    bool sel = starters[i].id == pickedId;
                    borders[i].color = sel ? new Color32(255, 222, 92, 255) : new Color32(68, 96, 146, 140);
                    cards[i].localScale = sel ? Vector3.one * 1.03f : Vector3.one * 0.96f;
                }
            }
            RefreshStarterCards();

            var okRt = CollectionAssetStore.Node(root, "OkBtn", 810, 948, 300, 112);
            var okImg = okRt.gameObject.AddComponent<Image>();
            okImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/btn_ok.png");
            okImg.preserveAspect = true;
            if (okImg.sprite == null) okImg.color = new Color32(242, 174, 46, 255);
            var okBtn = okRt.gameObject.AddComponent<Button>();
            okBtn.targetGraphic = okImg;
            okBtn.onClick.AddListener(() =>
            {
                flow.SwitchPrologueStarter(pickedId);
                Destroy(starterPickPanel);
                starterPickPanel = null;
                onDone?.Invoke();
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
