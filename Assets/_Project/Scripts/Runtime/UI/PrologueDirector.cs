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
using UnityEngine.EventSystems;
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
            [JsonProperty("starterMeetup")] public PrologueStarterMeetup.MeetupScriptConfig StarterMeetup = null;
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
        GameObject captionCurtain;
        GameObject comicViewerPanel;
        GameObject roleCreatePanel;
        GameObject starterPickPanel;
        GameObject arrivalCurtain;
        PrologueStarterMeetup starterMeetup;
        bool busy;
        bool inArrivalSequence;
        bool pendingBeat7FormationDone;
        bool initialized;
        readonly List<UnityEngine.Object> ownedAssets = new();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        RectTransform debugToggleBtn;
        RectTransform debugPanel;
        TextMeshProUGUI debugStatusText;
#endif

        public bool IsActive => flow?.ActiveSave != null && flow.ActiveSave.PrologueStep != PrologueStep.Completed;
        public bool SuppressSceneNameBroadcast =>
            IsActive && (flow.ActiveSave.PrologueStep == PrologueStep.IntroVision || inArrivalSequence);
        public bool HasBlockingOverlay =>
            inArrivalSequence
            || (starterMeetup != null && starterMeetup.gameObject.activeInHierarchy)
            || (captionCurtain != null && captionCurtain.activeSelf)
            || (comicViewerPanel != null && comicViewerPanel.activeSelf)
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
            if (hud != null) hud.OnTacticsClosed += HandleTacticsClosed;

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
            hud?.SetPlayerVisible(true);
            if (hud != null) hud.OnTacticsClosed -= HandleTacticsClosed;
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
            debugToggleBtn = CollectionAssetStore.Node(stageRoot, "PrologueDebugToggleBtn", 1756, 180, 150, 42);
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
            txt.text = "序章调试";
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
            // Leave the toggle clickable to the right and the journey buttons above.
            debugPanel = CollectionAssetStore.Node(stageRoot, "PrologueDebugPanel", 1194, 156, 546, 860);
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
                ("Beat 0 · 字幕+战前漫画 → 决战", "beat0_caption"),
                ("Beat 0 · 直进神属五王幻象战", "beat0_battle"),
                ("Beat 0b · 战后漫画 → 创角 → 传送", "beat0_comeout"),
                ("Beat 1a · 创角 → 光柱传送 → 播报", "beat1_role"),
                ("Beat 1b · 乐飞欢迎+三宠见面会", "beat1"),
                ("Beat 1c · 直开三宠见面会互动", "beat1_meetup_only"),
                ("Beat 1d · 直开三主宠卡片页", "beat1_starter_only"),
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
            inArrivalSequence = false;
            pendingBeat7FormationDone = false;
            hud?.SetPlayerVisible(true);
            script = LoadScript();
            if (captionCurtain != null) captionCurtain.SetActive(false);
            if (comicViewerPanel != null) comicViewerPanel.SetActive(false);
            if (roleCreatePanel != null) roleCreatePanel.SetActive(false);
            if (starterPickPanel != null) starterPickPanel.SetActive(false);
            if (starterMeetup != null) { starterMeetup.CleanupVisuals(); Destroy(starterMeetup.gameObject); starterMeetup = null; }
            if (arrivalCurtain != null) { Destroy(arrivalCurtain); arrivalCurtain = null; }
            var staleFx = overlayRoot != null ? overlayRoot.Find("ComeOutFx") : null;
            if (staleFx != null) Destroy(staleFx.gameObject);
            var staleFlash = overlayRoot != null ? overlayRoot.Find("TeleportFlash") : null;
            if (staleFlash != null) Destroy(staleFlash.gameObject);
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
                    inArrivalSequence = true;
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    SetStep(PrologueStep.IntroVision);
                    OpenRoleCreationPanel(() => StartCoroutine(PlayArrivalInPetCenterThenBeat1()));
                    break;

                case "beat1":
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    SetStep(PrologueStep.PickStarter);
                    RunBeat1PickStarter();
                    break;

                case "beat1_meetup_only":
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    SetStep(PrologueStep.PickStarter);
                    LaunchStarterMeetupStage();
                    break;

                case "beat1_starter_only":
                    if (maps != null && maps.CurrentMap?.Id != "pet_center") maps.LoadMap("pet_center");
                    SetStep(PrologueStep.PickStarter);
                    OpenStarterSelectionPanel(_ =>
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

        public bool TryHandleLinLinQiClick()
        {
            if (!IsActive || busy || flow.ActiveSave.PrologueStep != PrologueStep.ItemshopClaimBalls)
                return false;

            busy = true;
            // Play ONLY Linlinqi's dialogue first; grant the 5 Pokeballs (and show the reward popup) after dialogue closes.
            ShowBeat("beat6ItemshopDone", () =>
            {
                SetStep(PrologueStep.CatchPigAndArrange);
                busy = false;
                flow.ClaimPrologueNoviceBalls();
                RefreshBannerAndHud();
            });
            return true;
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
                    if (hud != null && hud.IsTacticsOpen)
                    {
                        pendingBeat7FormationDone = true;
                        RefreshBannerAndHud();
                        return;
                    }
                    CompleteBeat7Formation();
                    return;
                }
                pendingBeat7FormationDone = false;
            }

            RefreshBannerAndHud();
        }

        void HandleTacticsClosed()
        {
            if (!IsActive || busy || !pendingBeat7FormationDone) return;
            var save = flow?.ActiveSave;
            if (save == null || save.PrologueStep != PrologueStep.CatchPigAndArrange)
            {
                pendingBeat7FormationDone = false;
                return;
            }
            if (!BattleSaveBridge.IsPrologueFormationReady(save))
            {
                pendingBeat7FormationDone = false;
                RefreshBannerAndHud();
                return;
            }
            CompleteBeat7Formation();
        }

        void CompleteBeat7Formation()
        {
            pendingBeat7FormationDone = false;
            busy = true;
            SetStep(PrologueStep.RematchAndGraduate);
            ShowBeat("beat7FormationDone", () => { busy = false; RefreshBannerAndHud(); });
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugToggleBtn != null) debugToggleBtn.SetAsLastSibling();
#endif

            // Wait strictly for player click (never auto-skip abruptly into battle!)
            bool clicked = false;
            var btn = captionCurtain.GetComponent<Button>();
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => clicked = true);

            var cg = captionCurtain.GetComponent<CanvasGroup>();
            if (cg == null) cg = captionCurtain.AddComponent<CanvasGroup>();
            var hintLbl = captionCurtain.transform.Find("Hint")?.GetComponent<TextMeshProUGUI>();
            float elapsed = 0f;
            while (!clicked)
            {
                elapsed += Time.unscaledDeltaTime;
                cg.alpha = Mathf.Clamp01(elapsed / 0.55f);
                if (hintLbl != null)
                {
                    var c = hintLbl.color;
                    c.a = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(elapsed * 2.2f));
                    hintLbl.color = c;
                }
                yield return null;
            }

            captionCurtain.SetActive(false);
            yield return PlayComicSequence(
                new[] { "prologue/comics/comic_pre_1.png", "prologue/comics/comic_pre_2.png" },
                finalButtonLabel: "迎战暗影大帝");

            busy = false;
            LaunchPrologueVisionBattle();
        }

        IEnumerator PlayComicSequence(string[] relativePages, string finalButtonLabel)
        {
            var sprites = new List<Sprite>();
            foreach (var rel in relativePages)
            {
                var sp = assetCache?.LoadExternalSprite(rel);
                if (sp != null) sprites.Add(sp);
            }
            if (sprites.Count == 0) yield break;

            if (comicViewerPanel != null) Destroy(comicViewerPanel);
            var root = CollectionAssetStore.Node(overlayRoot, "PrologueComicViewer", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            comicViewerPanel = root.gameObject;
            root.SetAsLastSibling();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugToggleBtn != null) debugToggleBtn.SetAsLastSibling();
#endif

            // 100% opaque pure-black full-viewport surround (covers letterbox & all aspect ratios, zero background bleed)
            var bg = CreateFullScreenBlackBackdrop(root, "Backdrop", Color.black);
            bg.raycastTarget = true;

            // Display official comic at natural original aspect ratio inside pure-black cinema frame
            var pageRt = CollectionAssetStore.Node(root, "Page", 0, 12, 1920, 1004);
            var pageImg = pageRt.gameObject.AddComponent<Image>();
            pageImg.preserveAspect = true;
            var pageBtn = pageRt.gameObject.AddComponent<Button>();
            pageBtn.targetGraphic = pageImg;
            pageBtn.navigation = new Navigation { mode = Navigation.Mode.None };

            var pageCountLbl = CollectionAssetStore.Node(root, "PageNum", 810, 1034, 300, 56).gameObject.AddComponent<TextMeshProUGUI>();
            ApplyInteractiveBadgeStyle(pageCountLbl, 28f, "", Color.white, new Color(1f, 0.90f, 0.58f, 1f));

            bool finished = false;
            int pageIdx = 0;

            var prevRt = CollectionAssetStore.Node(root, "PrevBtn", 64, 1028, 210, 64);
            var prevImg = prevRt.gameObject.AddComponent<Image>();
            prevImg.sprite = CreateRoundedRectSprite(210, 64, 20f, 3f, new Color32(24, 44, 88, 232), new Color32(138, 210, 255, 220));
            var prevBtn = prevRt.gameObject.AddComponent<Button>();
            prevBtn.targetGraphic = prevImg;
            var prevLbl = CollectionAssetStore.Node(prevRt, "Lbl", 0, 0, 210, 64).gameObject.AddComponent<TextMeshProUGUI>();
            ApplyInteractiveBadgeStyle(prevLbl, 26f, "上一页", Color.white, new Color(0.76f, 0.94f, 1f, 1f));

            var nextRt = CollectionAssetStore.Node(root, "NextBtn", 1600, 1028, 256, 64);
            var nextImg = nextRt.gameObject.AddComponent<Image>();
            nextImg.sprite = CreateRoundedRectSprite(256, 64, 20f, 3.5f, new Color32(214, 114, 24, 246), new Color32(255, 226, 120, 255));
            var nextBtn = nextRt.gameObject.AddComponent<Button>();
            nextBtn.targetGraphic = nextImg;
            var nextLbl = CollectionAssetStore.Node(nextRt, "Lbl", 0, 0, 256, 64).gameObject.AddComponent<TextMeshProUGUI>();
            ApplyInteractiveBadgeStyle(nextLbl, 26f, "下一页", Color.white, new Color(1f, 0.94f, 0.68f, 1f));

            var skipRt = CollectionAssetStore.Node(root, "SkipBtn", 1396, 1036, 168, 50);
            var skipImg = skipRt.gameObject.AddComponent<Image>();
            skipImg.sprite = CreateRoundedRectSprite(168, 50, 16f, 2.5f, new Color32(16, 28, 56, 220), new Color32(160, 192, 236, 200));
            var skipBtn = skipRt.gameObject.AddComponent<Button>();
            skipBtn.targetGraphic = skipImg;
            var skipLbl = CollectionAssetStore.Node(skipRt, "Lbl", 0, 0, 168, 50).gameObject.AddComponent<TextMeshProUGUI>();
            ApplyInteractiveBadgeStyle(skipLbl, 22f, "跳过漫画", Color.white, new Color(0.84f, 0.90f, 1f, 1f));

            void RefreshPage()
            {
                pageImg.sprite = sprites[pageIdx];
                prevRt.gameObject.SetActive(pageIdx > 0);
                bool last = pageIdx >= sprites.Count - 1;
                nextLbl.text = last ? finalButtonLabel : "下一页";
                pageCountLbl.text = $"{pageIdx + 1} / {sprites.Count}";
            }

            void Advance()
            {
                if (pageIdx < sprites.Count - 1) { pageIdx++; RefreshPage(); }
                else finished = true;
            }

            pageBtn.onClick.AddListener(Advance);
            nextBtn.onClick.AddListener(Advance);
            prevBtn.onClick.AddListener(() => { if (pageIdx > 0) { pageIdx--; RefreshPage(); } });
            skipBtn.onClick.AddListener(() => finished = true);
            RefreshPage();

            var cg = root.gameObject.AddComponent<CanvasGroup>();
            float fadeT = 0f;
            while (!finished)
            {
                if (fadeT < 1f) { fadeT = Mathf.Clamp01(fadeT + Time.unscaledDeltaTime * 3.5f); cg.alpha = fadeT; }
                yield return null;
            }

            Destroy(comicViewerPanel);
            comicViewerPanel = null;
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
            inArrivalSequence = true;
            SetHudChromeVisible(false);
            if (bannerRoot != null) bannerRoot.gameObject.SetActive(false);
            if (maps != null && maps.CurrentMap?.Id != "pet_center")
                maps.LoadMap("pet_center");

            yield return PlayComicSequence(
                new[] { "prologue/comics/comic_post_1.png", "prologue/comics/comic_post_2.png", "prologue/comics/comic_post_3.png" },
                finalButtonLabel: "开启冒险");

            // Create character on the sky island BEFORE teleporting down into Pet Center
            busy = false;
            OpenRoleCreationPanel(() => StartCoroutine(PlayArrivalInPetCenterThenBeat1()));
        }

        IEnumerator PlayArrivalInPetCenterThenBeat1()
        {
            busy = true;
            inArrivalSequence = true;
            SetHudChromeVisible(false);
            if (bannerRoot != null) bannerRoot.gameObject.SetActive(false);
            if (maps != null && maps.CurrentMap?.Id != "pet_center")
                maps.LoadMap("pet_center");
            if (flow?.ActiveSave != null)
                hud?.ApplyPlayerCharacter(flow.ActiveSave.PlayerName, flow.ActiveSave.Gender);

            // Hide player until the starlight teleport pillar strikes Pet Center
            hud?.SetPlayerVisible(false);
            hud?.RefreshMovementLock();

            // Smooth dark veil fade-in so Pet Center reveals gently after Role Creation
            if (arrivalCurtain != null) Destroy(arrivalCurtain);
            var veilImg = CreateFullScreenBlackBackdrop(overlayRoot, "ArrivalVeil", Color.black);
            arrivalCurtain = veilImg.gameObject;
            veilImg.raycastTarget = true;
            float fadeDur = 0.65f;
            for (float t = 0f; t < fadeDur; t += Time.unscaledDeltaTime)
            {
                veilImg.color = new Color(0f, 0f, 0f, 1f - Mathf.Clamp01(t / fadeDur));
                yield return null;
            }
            Destroy(arrivalCurtain);
            arrivalCurtain = null;

            // Brief anticipation buffer on the quiet Pet Center before teleport beam strikes
            yield return new WaitForSecondsRealtime(0.45f);

            // Cinematic starlight teleport aligned to player's standing spot, revealing player mid-beam
            yield return PlayComeOutFx(() => hud?.SetPlayerVisible(true));
            hud?.SetPlayerVisible(true);

            // Landing settle buffer so the player sees their new Aoqi standing in Pet Center
            yield return new WaitForSecondsRealtime(0.60f);

            // Now trigger the delayed official "精灵中心" map broadcast right before LeFei speaks
            hud?.PlaySceneNameBroadcast("pet_center");
            yield return new WaitForSecondsRealtime(2.15f);

            inArrivalSequence = false;
            SetStep(PrologueStep.PickStarter);
            busy = false;
            hud?.RefreshMovementLock();
            RunBeat1PickStarter();
        }

        IEnumerator PlayComeOutFx(Action onPlayerReveal = null)
        {
            string baseDir = GameFlowManager.ResolveExternalBasePackDir();
            string jsonPath = Path.Combine(baseDir, "prologue", "come_out_atlas.json");
            string pngPath = Path.Combine(baseDir, "prologue", "come_out_atlas.png");
            if (!File.Exists(jsonPath) || !File.Exists(pngPath))
            {
                onPlayerReveal?.Invoke();
                yield return new WaitForSecondsRealtime(0.55f);
                yield break;
            }

            Texture2D tex = LoadTexture(pngPath);
            if (tex == null)
            {
                onPlayerReveal?.Invoke();
                yield break;
            }

            var meta = JObject.Parse(File.ReadAllText(jsonPath));
            float rawFps = Mathf.Max(1f, meta.Value<float>("fps"));
            // Slow down from 25fps (~0.48s) to ~12fps (~1.0s) for a clear, cushioned teleport beat
            float fps = Mathf.Min(rawFps * 0.48f, 12.5f);
            int revealFrame = meta["playerRevealFrame"] != null ? meta.Value<int>("playerRevealFrame") : 2;
            int canvasW = meta.Value<int>("canvasWidth");
            int canvasH = meta.Value<int>("canvasHeight");
            var cells = (JArray)meta["cells"];
            var seq = (JArray)meta["sequence"];

            Vector2 playerStage = hud != null ? hud.GetPlayerStagePosition() : new Vector2(960f, 700f);
            // Ground impact rings & sparkles sit around y = canvasH - 120 in come_out_atlas;
            // do not clamp fxTop >= 0, otherwise the 954px beam gets pushed ~104px below the player's feet.
            float fxLeft = playerStage.x - canvasW * 0.5f;
            float fxTop = playerStage.y - (canvasH - 120f);

            var fxRt = CollectionAssetStore.Node(overlayRoot, "ComeOutFx", fxLeft, fxTop, canvasW, canvasH);
            var frameRt = CollectionAssetStore.Node(fxRt, "Frame", 0, 0, canvasW, canvasH);
            var img = frameRt.gameObject.AddComponent<Image>();
            img.raycastTarget = false;

            // Soft full-screen starlight flash peaking on player reveal
            var flashRt = CollectionAssetStore.Node(overlayRoot, "TeleportFlash", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            var flashImg = flashRt.gameObject.AddComponent<Image>();
            flashImg.color = new Color(0.76f, 0.92f, 1f, 0f);
            flashImg.raycastTarget = false;

            bool revealed = false;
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
                    // come_out_atlas.json already stores cell y in Unity bottom-up coordinates.
                    var sp = Sprite.Create(tex, new Rect(x, y, w, h), new Vector2(0.5f, 0.5f), 100f);
                    ownedAssets.Add(sp);
                    img.sprite = sp;
                    img.enabled = true;
                    frameRt.anchoredPosition = new Vector2(ox, -oy);
                    frameRt.sizeDelta = new Vector2(w, h);
                }

                if (!revealed && i >= revealFrame)
                {
                    revealed = true;
                    onPlayerReveal?.Invoke();
                }

                float flashAlpha = i == revealFrame ? 0.34f
                    : i == revealFrame + 1 ? 0.22f
                    : i == revealFrame + 2 ? 0.10f
                    : 0f;
                flashImg.color = new Color(0.76f, 0.92f, 1f, flashAlpha);

                yield return new WaitForSecondsRealtime(frameDur);
            }

            if (!revealed) onPlayerReveal?.Invoke();
            Destroy(flashRt.gameObject);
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
                LaunchStarterMeetupStage();
            });
        }

        void LaunchStarterMeetupStage()
        {
            SetHudChromeVisible(false);
            if (overlayRoot != null) overlayRoot.gameObject.SetActive(true);
            if (starterMeetup != null)
            {
                starterMeetup.CleanupVisuals();
                Destroy(starterMeetup.gameObject);
                starterMeetup = null;
            }

            var hostGo = new GameObject("PrologueStarterMeetupHost");
            hostGo.transform.SetParent(transform, false);
            starterMeetup = hostGo.AddComponent<PrologueStarterMeetup>();
            hud?.RefreshMovementLock();

            starterMeetup.Launch(
                overlayRoot,
                assetCache,
                RuntimeChineseFont.GetUiFont() ?? cnFont,
                script?.StarterMeetup,
                initialUnitId =>
                {
                    starterMeetup.SetInteractiveVisible(false);
                    OpenStarterSelectionPanel(
                        chosenId =>
                        {
                            if (starterMeetup != null)
                            {
                                starterMeetup.PlayChoiceCelebration(chosenId, () =>
                                {
                                    if (starterMeetup != null)
                                    {
                                        Destroy(starterMeetup.gameObject);
                                        starterMeetup = null;
                                    }
                                    hud?.RefreshMovementLock();
                                    SetStep(PrologueStep.FirstBattleWin);
                                    RunBeat2FirstBattle();
                                });
                            }
                            else
                            {
                                SetStep(PrologueStep.FirstBattleWin);
                                RunBeat2FirstBattle();
                            }
                        },
                        initialUnitId,
                        onBackToMeetup: () =>
                        {
                            if (starterMeetup != null) starterMeetup.SetInteractiveVisible(true);
                        });
                });
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugToggleBtn != null) debugToggleBtn.SetAsLastSibling();
#endif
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
            var cg = root.gameObject.AddComponent<CanvasGroup>();

            // Official sky-island backdrop with gentle atmospheric breathing
            var bgRt = CollectionAssetStore.Node(root, "Bg", 0, 0, 1920, 1120);
            bgRt.pivot = new Vector2(0.5f, 0.5f);
            bgRt.anchoredPosition = new Vector2(960f, -560f);
            var bgImg = bgRt.gameObject.AddComponent<Image>();
            bgImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/bg.png");
            if (bgImg.sprite == null) bgImg.color = new Color32(14, 34, 76, 255);

            // Soft top vignette so header pops cleanly against bright clouds
            var topGlow = CollectionAssetStore.Node(root, "TopVignette", 0, 0, 1920, 170).gameObject.AddComponent<Image>();
            topGlow.sprite = CreateVerticalGradientSprite(new Color32(8, 22, 54, 155), new Color32(8, 22, 54, 0));
            topGlow.raycastTarget = false;

            // Floating ambient starlight motes layer
            var moteLayer = CollectionAssetStore.Node(root, "StarlightMotes", 0, 0, 1920, 1120);
            var glowDot = CreateSoftGlowSprite(64);
            var motes = new List<RoleCreateAnimator.Mote>(20);
            for (int i = 0; i < 20; i++)
            {
                float sz = UnityEngine.Random.Range(10f, 26f);
                var mrt = CollectionAssetStore.Node(moteLayer, $"Mote_{i}",
                    UnityEngine.Random.Range(80f, 1840f), UnityEngine.Random.Range(60f, 1060f), sz, sz);
                var mimg = mrt.gameObject.AddComponent<Image>();
                mimg.sprite = glowDot;
                mimg.color = (i % 3 == 0) ? new Color(0.68f, 0.94f, 1f, 0.7f) : new Color(1f, 0.92f, 0.58f, 0.75f);
                mimg.raycastTarget = false;
                motes.Add(new RoleCreateAnimator.Mote
                {
                    Rect = mrt,
                    Image = mimg,
                    BaseX = mrt.anchoredPosition.x,
                    SpeedY = UnityEngine.Random.Range(24f, 56f),
                    Phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    Sway = UnityEngine.Random.Range(14f, 36f),
                    MaxAlpha = UnityEngine.Random.Range(0.45f, 0.85f)
                });
            }

            var hdrRt = CollectionAssetStore.Node(root, "Header", 460, 26, 1000, 76);
            var hdr = hdrRt.gameObject.AddComponent<TextMeshProUGUI>();
            ApplyInteractiveBadgeStyle(hdr, 52f, "选择你的小奥奇形象与昵称",
                new Color(1f, 1f, 1f, 1f), new Color(1f, 0.90f, 0.58f, 1f));

            int chosenGender = flow?.ActiveSave?.Gender ?? 0;
            var ringSprite = assetCache?.LoadExternalSprite("prologue/create_role/pedestal_ring.png");

            // Pedestal magic circles (independent of characters — zero vertical stripes!)
            var boyRingRt = CollectionAssetStore.Node(root, "BoyRing", 250, 588, 560, 174);
            boyRingRt.pivot = new Vector2(0.5f, 0.5f);
            boyRingRt.anchoredPosition = new Vector2(530f, -675f);
            var boyRingImg = boyRingRt.gameObject.AddComponent<Image>();
            boyRingImg.sprite = ringSprite;
            boyRingImg.preserveAspect = true;
            boyRingImg.raycastTarget = false;

            var girlRingRt = CollectionAssetStore.Node(root, "GirlRing", 1110, 588, 560, 174);
            girlRingRt.pivot = new Vector2(0.5f, 0.5f);
            girlRingRt.anchoredPosition = new Vector2(1390f, -675f);
            var girlRingImg = girlRingRt.gameObject.AddComponent<Image>();
            girlRingImg.sprite = ringSprite;
            girlRingImg.preserveAspect = true;
            girlRingImg.raycastTarget = false;

            // Expand-fade golden pulse ring played on selection switch
            var pulseRingRt = CollectionAssetStore.Node(root, "SelectPulseRing", 0, 0, 560, 174);
            pulseRingRt.pivot = new Vector2(0.5f, 0.5f);
            var pulseRingImg = pulseRingRt.gameObject.AddComponent<Image>();
            pulseRingImg.sprite = ringSprite ?? glowDot;
            pulseRingImg.preserveAspect = true;
            pulseRingImg.raycastTarget = false;
            pulseRingImg.color = new Color(1f, 0.94f, 0.58f, 0f);

            // Spotless stripe-free Boy & Girl sprites (centered pivots for clean scale/bob/tilt)
            var boyRt = CollectionAssetStore.Node(root, "BoyBtn", 0, 0, 500, 620);
            boyRt.pivot = new Vector2(0.5f, 0.5f);
            boyRt.anchoredPosition = new Vector2(530f, -430f);
            var boyImg = boyRt.gameObject.AddComponent<Image>();
            boyImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/boy.png");
            boyImg.preserveAspect = true;
            var boyBtn = boyRt.gameObject.AddComponent<Button>();
            boyBtn.targetGraphic = boyImg;
            boyBtn.navigation = new Navigation { mode = Navigation.Mode.None };

            var girlRt = CollectionAssetStore.Node(root, "GirlBtn", 0, 0, 500, 620);
            girlRt.pivot = new Vector2(0.5f, 0.5f);
            girlRt.anchoredPosition = new Vector2(1390f, -430f);
            var girlImg = girlRt.gameObject.AddComponent<Image>();
            girlImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/girl.png");
            girlImg.preserveAspect = true;
            var girlBtn = girlRt.gameObject.AddComponent<Button>();
            girlBtn.targetGraphic = girlImg;
            girlBtn.navigation = new Navigation { mode = Navigation.Mode.None };

            var boyLbl = CollectionAssetStore.Node(root, "BoyLabel", 370, 742, 320, 56).gameObject.AddComponent<TextMeshProUGUI>();
            ApplyInteractiveBadgeStyle(boyLbl, 38f, "男小奥奇",
                new Color(1f, 1f, 1f, 1f), new Color(0.62f, 0.94f, 1f, 1f));

            var girlLbl = CollectionAssetStore.Node(root, "GirlLabel", 1230, 742, 320, 56).gameObject.AddComponent<TextMeshProUGUI>();
            ApplyInteractiveBadgeStyle(girlLbl, 38f, "女小奥奇",
                new Color(1f, 1f, 1f, 1f), new Color(1f, 0.72f, 0.88f, 1f));

            // Sleek compact sky-crystal frosted glass dock (harmonizes with sky-island + blue-gold OK button)
            var dockRt = CollectionAssetStore.Node(root, "BottomGlassDock", 580, 846, 760, 168);
            var dockImg = dockRt.gameObject.AddComponent<Image>();
            dockImg.sprite = CreateRoundedRectSprite(760, 168, 28f, 3.5f,
                new Color32(16, 36, 78, 188), new Color32(132, 214, 255, 205));
            dockImg.raycastTarget = false;

            var nickTag = CollectionAssetStore.Node(dockRt, "NickTag", 44, 24, 134, 56).gameObject.AddComponent<TextMeshProUGUI>();
            ApplyInteractiveBadgeStyle(nickTag, 30f, "奥奇名",
                new Color(1f, 1f, 1f, 1f), new Color(0.76f, 0.94f, 1f, 1f));

            // Soft pearl-blue pill input box — created inactive so TMP_InputField.OnEnable wires its caret properly!
            var nameBox = CollectionAssetStore.Node(dockRt, "NameBox", 188, 24, 446, 56);
            nameBox.gameObject.SetActive(false);
            var nameBg = nameBox.gameObject.AddComponent<Image>();
            var inputIdleSp = CreateRoundedRectSprite(446, 56, 18f, 3f,
                new Color32(242, 248, 255, 244), new Color32(118, 192, 255, 235));
            var inputFocusSp = CreateRoundedRectSprite(446, 56, 18f, 3.5f,
                new Color32(252, 254, 255, 255), new Color32(255, 212, 92, 255));
            nameBg.sprite = inputIdleSp;

            var textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            textArea.SetParent(nameBox, false);
            textArea.anchorMin = Vector2.zero;
            textArea.anchorMax = Vector2.one;
            textArea.offsetMin = new Vector2(22f, 6f);
            textArea.offsetMax = new Vector2(-22f, -6f);

            var regularInputFont = RuntimeChineseFont.GetUiFont() ?? cnFont;
            var inputTextGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            inputTextGo.transform.SetParent(textArea, false);
            var inputTextRt = inputTextGo.GetComponent<RectTransform>();
            inputTextRt.anchorMin = Vector2.zero;
            inputTextRt.anchorMax = Vector2.one;
            inputTextRt.offsetMin = Vector2.zero;
            inputTextRt.offsetMax = Vector2.zero;
            var inputText = inputTextGo.GetComponent<TextMeshProUGUI>();
            inputText.font = regularInputFont;
            inputText.fontSize = 27f;
            inputText.fontStyle = FontStyles.Normal;
            inputText.color = new Color32(42, 62, 96, 255);
            inputText.alignment = TextAlignmentOptions.MidlineLeft;
            inputText.enableWordWrapping = false;

            var phGo = new GameObject("Placeholder", typeof(RectTransform), typeof(TextMeshProUGUI));
            phGo.transform.SetParent(textArea, false);
            var phRt = phGo.GetComponent<RectTransform>();
            phRt.anchorMin = Vector2.zero;
            phRt.anchorMax = Vector2.one;
            phRt.offsetMin = Vector2.zero;
            phRt.offsetMax = Vector2.zero;
            var phText = phGo.GetComponent<TextMeshProUGUI>();
            phText.font = regularInputFont;
            phText.fontSize = 25f;
            phText.fontStyle = FontStyles.Normal;
            phText.color = new Color32(132, 152, 184, 210);
            phText.alignment = TextAlignmentOptions.MidlineLeft;
            phText.text = "请输入你的奥奇名";

            var inputField = nameBox.gameObject.AddComponent<TMP_InputField>();
            inputField.textViewport = textArea;
            inputField.textComponent = inputText;
            inputField.placeholder = phText;
            inputField.fontAsset = regularInputFont;
            inputField.pointSize = 27f;
            inputField.caretWidth = 3;
            inputField.caretBlinkRate = 0.85f;
            inputField.customCaretColor = true;
            inputField.caretColor = new Color32(38, 114, 232, 255);
            inputField.selectionColor = new Color32(118, 192, 255, 115);
            inputField.characterLimit = 12;
            inputField.text = string.IsNullOrWhiteSpace(flow?.ActiveSave?.PlayerName) ? "小奥奇" : flow.ActiveSave.PlayerName;
            inputField.onSelect.AddListener(_ => nameBg.sprite = inputFocusSp);
            inputField.onDeselect.AddListener(_ => nameBg.sprite = inputIdleSp);
            nameBox.gameObject.SetActive(true);

            var diceRt = CollectionAssetStore.Node(dockRt, "DiceBtn", 0, 0, 58, 58);
            diceRt.pivot = new Vector2(0.5f, 0.5f);
            diceRt.anchoredPosition = new Vector2(678f, -52f);
            var diceImg = diceRt.gameObject.AddComponent<Image>();
            diceImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/btn_dice.png");
            if (diceImg.sprite == null) diceImg.color = new Color32(240, 184, 54, 255);
            diceImg.preserveAspect = true;
            var diceBtn = diceRt.gameObject.AddComponent<Button>();
            diceBtn.targetGraphic = diceImg;
            diceBtn.navigation = new Navigation { mode = Navigation.Mode.None };

            // Official 「完成」 button straddling the bottom rim cleanly (zero wasted dock gap)
            var okRt = CollectionAssetStore.Node(dockRt, "OkBtn", 0, 0, 260, 96);
            okRt.pivot = new Vector2(0.5f, 0.5f);
            okRt.anchoredPosition = new Vector2(380f, -148f);
            var okImg = okRt.gameObject.AddComponent<Image>();
            okImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/btn_ok.png");
            okImg.preserveAspect = true;
            if (okImg.sprite == null) okImg.color = new Color32(242, 174, 46, 255);
            var okBtn = okRt.gameObject.AddComponent<Button>();
            okBtn.targetGraphic = okImg;
            okBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            OfficialUiHoverManager.AttachJuicyButton(okBtn, 1.07f, 0.95f, 1.5f, null, centerPivot: true, brightOnHover: true, preserveAspect: true);

            // Attach lively RoleCreateAnimator
            var anim = root.gameObject.AddComponent<RoleCreateAnimator>();
            anim.Configure(cg, bgRt, hdrRt, dockRt, boyRt, boyImg, boyRingRt, boyRingImg, boyLbl,
                girlRt, girlImg, girlRingRt, girlRingImg, girlLbl, pulseRingRt, pulseRingImg, diceRt, motes, chosenGender);

            boyBtn.onClick.AddListener(() => { chosenGender = 0; anim.SelectGender(0); });
            girlBtn.onClick.AddListener(() => { chosenGender = 1; anim.SelectGender(1); });
            diceBtn.onClick.AddListener(() =>
            {
                inputField.text = RandomNicknames[UnityEngine.Random.Range(0, RandomNicknames.Length)];
                anim.TriggerDiceSpin();
            });
            okBtn.onClick.AddListener(() =>
            {
                if (flow?.ActiveSave != null)
                {
                    flow.ActiveSave.Gender = chosenGender;
                    string nick = (inputField.text ?? "").Trim();
                    flow.ActiveSave.PlayerName = string.IsNullOrEmpty(nick) ? "小奥奇" : nick;
                    flow.SaveActive();
                    hud?.ApplyPlayerCharacter(flow.ActiveSave.PlayerName, flow.ActiveSave.Gender);
                }
                Destroy(roleCreatePanel);
                roleCreatePanel = null;
                onDone?.Invoke();
            });
        }

        void OpenStarterSelectionPanel(Action<int> onDone, int initialUnitId = 0, Action onBackToMeetup = null)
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
            var cg = root.gameObject.AddComponent<CanvasGroup>();

            // Official sky-island backdrop with gentle breathing zoom
            var bgRt = CollectionAssetStore.Node(root, "Bg", 0, 0, 1920, 1120);
            bgRt.pivot = new Vector2(0.5f, 0.5f);
            bgRt.anchoredPosition = new Vector2(960f, -560f);
            var bgImg = bgRt.gameObject.AddComponent<Image>();
            bgImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/bg.png");
            if (bgImg.sprite == null) bgImg.color = new Color32(14, 34, 76, 255);

            // Soft top & bottom atmospheric vignettes so header & dock pop cleanly
            var topGlow = CollectionAssetStore.Node(root, "TopVignette", 0, 0, 1920, 165).gameObject.AddComponent<Image>();
            topGlow.sprite = CreateVerticalGradientSprite(new Color32(8, 20, 50, 165), new Color32(8, 20, 50, 0));
            topGlow.raycastTarget = false;
            var botGlow = CollectionAssetStore.Node(root, "BotVignette", 0, 920, 1920, 200).gameObject.AddComponent<Image>();
            botGlow.sprite = CreateVerticalGradientSprite(new Color32(8, 20, 50, 0), new Color32(8, 20, 50, 150));
            botGlow.raycastTarget = false;

            // Floating ambient starlight motes
            var moteLayer = CollectionAssetStore.Node(root, "StarlightMotes", 0, 0, 1920, 1120);
            var glowDot = CreateSoftGlowSprite(64);
            var motes = new List<RoleCreateAnimator.Mote>(18);
            for (int i = 0; i < 18; i++)
            {
                float sz = UnityEngine.Random.Range(10f, 24f);
                var mrt = CollectionAssetStore.Node(moteLayer, $"Mote_{i}",
                    UnityEngine.Random.Range(80f, 1840f), UnityEngine.Random.Range(60f, 1060f), sz, sz);
                var mimg = mrt.gameObject.AddComponent<Image>();
                mimg.sprite = glowDot;
                mimg.color = (i % 3 == 0) ? new Color(0.70f, 0.94f, 1f, 0.72f) : new Color(1f, 0.92f, 0.58f, 0.75f);
                mimg.raycastTarget = false;
                motes.Add(new RoleCreateAnimator.Mote
                {
                    Rect = mrt,
                    Image = mimg,
                    BaseX = mrt.anchoredPosition.x,
                    SpeedY = UnityEngine.Random.Range(22f, 52f),
                    Phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    Sway = UnityEngine.Random.Range(14f, 34f),
                    MaxAlpha = UnityEngine.Random.Range(0.42f, 0.82f)
                });
            }

            var hdrRt = CollectionAssetStore.Node(root, "Header", 460, 24, 1000, 74);
            var hdr = hdrRt.gameObject.AddComponent<TextMeshProUGUI>();
            ApplyInteractiveBadgeStyle(hdr, 52f, "挑选你的初代初始伙伴",
                new Color(1f, 1f, 1f, 1f), new Color(1f, 0.90f, 0.58f, 1f));

            var ringSprite = assetCache?.LoadExternalSprite("prologue/create_role/pedestal_ring.png");
            var regularFont = RuntimeChineseFont.GetUiFont() ?? cnFont;

            var starters = new (
                int id, string name, string traitTag, string roleLine, string desc, string quote,
                int[] evoIds, Color32 cardTint, Color32 borderActive, Color32 borderIdle, Color nameBottom)[]
            {
                (ClassicStarterIds.XiaoBao, "小爆", "热血先锋", "火系 · 利爪",
                    "高爆发物理输出，超杀附带灼烧！", "「燃起来了！选我一起冲在最前面吧！」",
                    new[] { 1, 2, 3 },
                    new Color32(46, 22, 30, 214), new Color32(255, 166, 78, 255), new Color32(255, 168, 124, 118),
                    new Color(1f, 0.78f, 0.46f, 1f)),
                (ClassicStarterIds.XiaoKu, "小酷", "沉稳全能", "草系 · 平衡",
                    "攻守兼备稳健全能，超杀附带中毒！", "「哼，眼光不错，以后就由我来掩护你！」",
                    new[] { 4, 5, 6 },
                    new Color32(18, 42, 36, 214), new Color32(104, 238, 146, 255), new Color32(138, 228, 174, 118),
                    new Color(0.68f, 1f, 0.74f, 1f)),
                (ClassicStarterIds.XiaoLan, "小蓝", "灵动狙击", "水系 · 射击",
                    "精准暴击远程射手，超杀附带冻伤！", "「咻咻～放心吧，我的水弹百发百中哦！」",
                    new[] { 7, 8, 9 },
                    new Color32(18, 34, 62, 214), new Color32(102, 206, 255, 255), new Color32(142, 212, 255, 118),
                    new Color(0.66f, 0.90f, 1f, 1f)),
            };

            int pickedIdx = 0;
            int savedId = initialUnitId > 0
                ? ClassicStarterIds.Normalize(initialUnitId)
                : (flow?.ActiveSave != null ? ClassicStarterIds.Normalize(flow.ActiveSave.StarterUnitId) : ClassicStarterIds.XiaoBao);
            for (int i = 0; i < starters.Length; i++)
                if (starters[i].id == savedId) pickedIdx = i;

            var cardSlots = new StarterPickAnimator.CardSlot[3];

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var st = starters[i];
                const float cardW = 500f;
                const float cardH = 748f;
                float centerX = 390f + i * 570f;
                float centerY = -514f;

                var cardRt = CollectionAssetStore.Node(root, $"StarterCard_{st.id}", 0, 0, cardW, cardH);
                cardRt.pivot = new Vector2(0.5f, 0.5f);
                cardRt.anchoredPosition = new Vector2(centerX, centerY);

                var idleBgSp = CreateRoundedRectSprite(500, 748, 34f, 3f, st.cardTint, st.borderIdle);
                var activeTint = new Color32(
                    (byte)Mathf.Min(255, st.cardTint.r + 16),
                    (byte)Mathf.Min(255, st.cardTint.g + 16),
                    (byte)Mathf.Min(255, st.cardTint.b + 18),
                    236);
                var activeBgSp = CreateRoundedRectSprite(500, 748, 34f, 5f, activeTint, st.borderActive);

                var cardImg = cardRt.gameObject.AddComponent<Image>();
                cardImg.sprite = idleBgSp;
                var btn = cardRt.gameObject.AddComponent<Button>();
                btn.targetGraphic = cardImg;
                btn.navigation = new Navigation { mode = Navigation.Mode.None };

                // Subtle element-colored inner radial aura behind starter
                var auraRt = CollectionAssetStore.Node(cardRt, "Aura", 40, 82, 420, 390);
                var auraImg = auraRt.gameObject.AddComponent<Image>();
                auraImg.sprite = glowDot;
                auraImg.color = new Color(st.borderActive.r / 255f, st.borderActive.g / 255f, st.borderActive.b / 255f, 0.42f);
                auraImg.raycastTarget = false;

                // Pedestal magic circle beneath starter feet
                var pRingRt = CollectionAssetStore.Node(cardRt, "PedestalRing", 0, 0, 380, 118);
                pRingRt.pivot = new Vector2(0.5f, 0.5f);
                pRingRt.anchoredPosition = new Vector2(cardW * 0.5f, -388f);
                var pRingImg = pRingRt.gameObject.AddComponent<Image>();
                pRingImg.sprite = ringSprite ?? glowDot;
                pRingImg.preserveAspect = true;
                pRingImg.color = new Color(st.borderActive.r / 255f, st.borderActive.g / 255f, st.borderActive.b / 255f, 0.75f);
                pRingImg.raycastTarget = false;

                // Top header bar inside card: Official Element + Role icons (left) + Personality Pill (right)
                var tpl = PetAssetCache.GetTemplate(st.id);
                if (tpl != null && assetCache != null)
                {
                    var elemRt = CollectionAssetStore.Node(cardRt, "ElemIcon", 24, 20, 52, 52);
                    var eImg = elemRt.gameObject.AddComponent<Image>();
                    eImg.sprite = assetCache.GetElementIcon(tpl.Element);
                    eImg.preserveAspect = true; eImg.raycastTarget = false;

                    var roleRt = CollectionAssetStore.Node(cardRt, "RoleIcon", 84, 20, 52, 52);
                    var rImg = roleRt.gameObject.AddComponent<Image>();
                    rImg.sprite = assetCache.GetRoleIcon(tpl.Role);
                    rImg.preserveAspect = true; rImg.raycastTarget = false;
                }

                var tagRt = CollectionAssetStore.Node(cardRt, "TraitPill", 328, 26, 146, 40);
                var tagImg = tagRt.gameObject.AddComponent<Image>();
                tagImg.sprite = CreateRoundedRectSprite(146, 40, 20f, 2f,
                    new Color32(10, 20, 42, 185), st.borderActive);
                tagImg.raycastTarget = false;
                var tagLbl = CollectionAssetStore.Node(tagRt, "Lbl", 0, 0, 146, 40).gameObject.AddComponent<TextMeshProUGUI>();
                tagLbl.font = regularFont;
                tagLbl.fontSize = 21f;
                tagLbl.fontStyle = FontStyles.Bold;
                tagLbl.color = st.borderActive;
                tagLbl.alignment = TextAlignmentOptions.Center;
                tagLbl.text = st.traitTag;
                tagLbl.raycastTarget = false;

                // Live 2x MSAA animated pet_large showcase!
                var petRt = CollectionAssetStore.Node(cardRt, "PetAnim", 250, 396, 320, 320);
                var petImg = petRt.gameObject.AddComponent<Image>();
                petImg.raycastTarget = false;
                var idleAnim = petRt.gameObject.AddComponent<PetIdleAnimator>();
                idleAnim.Play(petImg, assetCache, st.id, new Vector2(250f, -412f), 2.15f, 380f, 360f);

                // Name + Role + Description
                var nameLbl = CollectionAssetStore.Node(cardRt, "Name", 20, 434, 460, 56).gameObject.AddComponent<TextMeshProUGUI>();
                ApplyInteractiveBadgeStyle(nameLbl, 44f, st.name, Color.white, st.nameBottom);

                var roleLbl = CollectionAssetStore.Node(cardRt, "RoleLine", 24, 494, 452, 34).gameObject.AddComponent<TextMeshProUGUI>();
                roleLbl.font = regularFont;
                roleLbl.fontSize = 22f;
                roleLbl.fontStyle = FontStyles.Bold;
                roleLbl.color = st.borderActive;
                roleLbl.alignment = TextAlignmentOptions.Center;
                roleLbl.text = st.roleLine;
                roleLbl.raycastTarget = false;

                var descLbl = CollectionAssetStore.Node(cardRt, "Desc", 28, 530, 444, 40).gameObject.AddComponent<TextMeshProUGUI>();
                descLbl.font = regularFont;
                descLbl.fontSize = 21f;
                descLbl.color = new Color32(228, 240, 255, 245);
                descLbl.alignment = TextAlignmentOptions.Center;
                descLbl.text = st.desc;
                descLbl.raycastTarget = false;

                // Personality quote pill
                var quoteRt = CollectionAssetStore.Node(cardRt, "QuoteBox", 26, 574, 448, 46);
                var quoteImg = quoteRt.gameObject.AddComponent<Image>();
                quoteImg.sprite = CreateRoundedRectSprite(448, 46, 16f, 1.5f,
                    new Color32(8, 16, 34, 155), new Color32(255, 255, 255, 55));
                quoteImg.raycastTarget = false;
                var quoteLbl = CollectionAssetStore.Node(quoteRt, "Lbl", 10, 0, 428, 46).gameObject.AddComponent<TextMeshProUGUI>();
                quoteLbl.font = regularFont;
                quoteLbl.fontSize = 19f;
                quoteLbl.color = new Color32(255, 242, 198, 250);
                quoteLbl.alignment = TextAlignmentOptions.Center;
                quoteLbl.text = st.quote;
                quoteLbl.raycastTarget = false;

                // Crisp evolution line preview strip (3 official circular HD avatars)
                var evoStrip = CollectionAssetStore.Node(cardRt, "EvoStrip", 36, 634, 428, 92);
                var evoBg = evoStrip.gameObject.AddComponent<Image>();
                evoBg.sprite = CreateRoundedRectSprite(428, 92, 20f, 1.5f,
                    new Color32(8, 18, 38, 130), new Color32(255, 255, 255, 40));
                evoBg.raycastTarget = false;

                var evoCap = CollectionAssetStore.Node(evoStrip, "EvoCap", 14, 24, 62, 44).gameObject.AddComponent<TextMeshProUGUI>();
                evoCap.font = regularFont;
                evoCap.fontSize = 17f;
                evoCap.color = new Color32(182, 204, 236, 225);
                evoCap.alignment = TextAlignmentOptions.Center;
                evoCap.text = "成长\n路线";
                evoCap.raycastTarget = false;

                for (int e = 0; e < st.evoIds.Length; e++)
                {
                    float ex = 88f + e * 116f;
                    var avRt = CollectionAssetStore.Node(evoStrip, $"Evo_{st.evoIds[e]}", ex, 12, 68, 68);
                    var avImg = avRt.gameObject.AddComponent<Image>();
                    avImg.sprite = assetCache?.LoadExternalSprite($"units/{st.evoIds[e]}/avatar.png");
                    avImg.preserveAspect = true;
                    avImg.raycastTarget = false;

                    if (e < st.evoIds.Length - 1)
                    {
                        var arrLbl = CollectionAssetStore.Node(evoStrip, $"Arr_{e}", ex + 72f, 22, 38, 44).gameObject.AddComponent<TextMeshProUGUI>();
                        arrLbl.font = regularFont;
                        arrLbl.fontSize = 24f;
                        arrLbl.color = st.borderActive;
                        arrLbl.alignment = TextAlignmentOptions.Center;
                        arrLbl.text = "→";
                        arrLbl.raycastTarget = false;
                    }
                }

                cardSlots[i] = new StarterPickAnimator.CardSlot
                {
                    Rect = cardRt,
                    CardImage = cardImg,
                    IdleSprite = idleBgSp,
                    ActiveSprite = activeBgSp,
                    AuraImage = auraImg,
                    RingRect = pRingRt,
                    RingImage = pRingImg,
                    QuoteRect = quoteRt,
                    Accent = st.borderActive,
                    HomePos = new Vector2(centerX, centerY)
                };
            }

            // Sleek bottom confirmation dock
            float dockW = onBackToMeetup != null ? 920f : 740f;
            var dockRt = CollectionAssetStore.Node(root, "StarterDock", 0, 0, dockW, 124);
            dockRt.pivot = new Vector2(0.5f, 0.5f);
            dockRt.anchoredPosition = new Vector2(960f, -1012f);
            var dockImg = dockRt.gameObject.AddComponent<Image>();
            dockImg.sprite = CreateRoundedRectSprite((int)dockW, 124, 34f, 3f,
                new Color32(14, 32, 68, 212), new Color32(158, 220, 255, 220));
            dockImg.raycastTarget = false;

            float summaryLeft = 34f;
            if (onBackToMeetup != null)
            {
                var backRt = CollectionAssetStore.Node(dockRt, "BackToMeetupBtn", 0, 0, 168, 58);
                backRt.pivot = new Vector2(0.5f, 0.5f);
                backRt.anchoredPosition = new Vector2(114f, -62f);
                var backImg = backRt.gameObject.AddComponent<Image>();
                backImg.sprite = CreateRoundedRectSprite(168, 58, 20f, 2.5f,
                    new Color32(28, 56, 108, 228), new Color32(142, 208, 255, 220));
                var backBtn = backRt.gameObject.AddComponent<Button>();
                backBtn.targetGraphic = backImg;
                backBtn.navigation = new Navigation { mode = Navigation.Mode.None };
                var backLbl = CollectionAssetStore.Node(backRt, "Lbl", 0, 0, 168, 58).gameObject.AddComponent<TextMeshProUGUI>();
                backLbl.font = regularFont;
                backLbl.fontSize = 21f;
                backLbl.fontStyle = FontStyles.Bold;
                backLbl.color = new Color32(226, 242, 255, 255);
                backLbl.alignment = TextAlignmentOptions.Center;
                backLbl.text = "回去再逗逗";
                backLbl.raycastTarget = false;
                backBtn.onClick.AddListener(() =>
                {
                    Destroy(starterPickPanel);
                    starterPickPanel = null;
                    onBackToMeetup.Invoke();
                });
                summaryLeft = 222f;
            }

            var summaryLbl = CollectionAssetStore.Node(dockRt, "Summary", summaryLeft, 24, 414, 76).gameObject.AddComponent<TextMeshProUGUI>();
            summaryLbl.font = regularFont;
            summaryLbl.fontSize = 24f;
            summaryLbl.color = new Color32(236, 245, 255, 255);
            summaryLbl.alignment = TextAlignmentOptions.MidlineLeft;
            summaryLbl.raycastTarget = false;

            var okRt = CollectionAssetStore.Node(dockRt, "OkBtn", 0, 0, 244, 92);
            okRt.pivot = new Vector2(0.5f, 0.5f);
            // btn_ok.png (444x196) has its visible blue plate in y=2..115 (center 58.5 vs 98) with a bottom drop shadow;
            // offset down by ~18px so the visible button plate sits dead-center vertically inside the 124px dock.
            okRt.anchoredPosition = new Vector2(dockW - 154f, -80f);
            var okImg = okRt.gameObject.AddComponent<Image>();
            okImg.sprite = assetCache?.LoadExternalSprite("prologue/create_role/btn_ok.png");
            okImg.preserveAspect = true;
            if (okImg.sprite == null) okImg.color = new Color32(242, 174, 46, 255);
            var okBtn = okRt.gameObject.AddComponent<Button>();
            okBtn.targetGraphic = okImg;
            okBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            OfficialUiHoverManager.AttachJuicyButton(okBtn, 1.07f, 0.95f, 1.5f, null, centerPivot: true, brightOnHover: true, preserveAspect: true);

            void RefreshSummary()
            {
                var cur = starters[pickedIdx];
                summaryLbl.text = $"已选择初始伙伴：<color=#{ColorUtility.ToHtmlStringRGB(cur.borderActive)}><b>{cur.name}</b></color>\n<size=20><color=#B8D4F6>{cur.roleLine} · {cur.traitTag}</color></size>";
            }

            var pickAnim = root.gameObject.AddComponent<StarterPickAnimator>();
            pickAnim.Configure(cg, bgRt, hdrRt, dockRt, cardSlots, motes, pickedIdx);
            RefreshSummary();

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var btn = cardSlots[i].Rect.GetComponent<Button>();
                btn.onClick.AddListener(() =>
                {
                    pickedIdx = idx;
                    pickAnim.Select(idx);
                    RefreshSummary();
                });
            }

            okBtn.onClick.AddListener(() =>
            {
                int chosenId = starters[pickedIdx].id;
                flow.SwitchPrologueStarter(chosenId);
                Destroy(starterPickPanel);
                starterPickPanel = null;
                onDone?.Invoke(chosenId);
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
                flow.HealAllBagPetsFreeAndSave();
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
                flow.HealAllBagPetsFreeAndSave();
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
                flow.HealAllBagPetsFreeAndSave();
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
            // Play LeFei's full graduation speech FIRST; grant rewards & pop official RewardModal AFTER he finishes!
            ShowBeat("beat8Graduate", () =>
            {
                var rewards = new List<RewardEntry>
                {
                    RewardEntry.Currency(CurrencyIds.Gold, 3000, "金币"),
                    RewardEntry.Item("ball_1", 5, "初级精灵球"),
                    RewardEntry.Item("228", 5, "迷你经验果")
                };
                SetStep(PrologueStep.Completed);
                SetHudChromeVisible(true);
                if (overlayRoot != null) overlayRoot.gameObject.SetActive(false);
                busy = false;

                var granted = flow.GrantRewards(rewards, claimFlagId: GraduationClaimFlag);
                string farewell = TextOf(script.QiqiEvents, "afterGraduate", "恭喜毕业！开启自由探索之旅吧！");
                if (hud != null && granted != null && !granted.AlreadyClaimed && granted.Granted.Count > 0)
                {
                    Action onClosed = null;
                    onClosed = () =>
                    {
                        hud.OnRewardModalClosed -= onClosed;
                        qiqi?.Say(farewell, "happy", 10.0f);
                    };
                    hud.OnRewardModalClosed += onClosed;
                }
                else
                {
                    qiqi?.Say(farewell, "happy", 10.0f);
                }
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
                return;
            }

            var save = flow.ActiveSave;
            var step = save.PrologueStep;
            bool showHud = step >= PrologueStep.ReceiveQiqi;
            SetHudChromeVisible(showHud);

            bool showBanner = step >= PrologueStep.HospitalHeal && step <= PrologueStep.RematchAndGraduate;
            if (bannerRoot != null) bannerRoot.gameObject.SetActive(showBanner);
            if (!showBanner)
                return;

            string text = "";
            string btnLabel = "";
            Action btnAction = null;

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
                        text = pendingBeat7FormationDone
                            ? "阵型已摆好！关闭【战术】面板即可进入下一步"
                            : TextOf(script.Banners, "ArrangeFormation", "序章指引：打开【战术】，把小土猪放前排扛伤、主宠放后排输出");
                        btnLabel = "打开战术";
                        btnAction = () => hud?.OpenTactics();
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
        }

        void SetHudChromeVisible(bool visible)
        {
            if (stageRoot == null) return;
            var bar = stageRoot.Find("OfficialControlBar");
            if (bar != null) bar.gameObject.SetActive(visible);
            var story = stageRoot.Find("StoryJourney");
            if (story != null) story.gameObject.SetActive(visible && !IsActive);
            var kingRoad = stageRoot.Find("KingRoadEntry");
            if (kingRoad != null) kingRoad.gameObject.SetActive(visible && !IsActive);
            var portals = stageRoot.Find("WorldPortalLayer");
            if (portals != null) portals.gameObject.SetActive(visible);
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
                if (raw == null) continue;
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

            // Clean, compact dark-navy frosted rounded guide bar (replaces stretched yellow bubble)
            bannerRoot = CollectionAssetStore.Node(overlayRoot, "PrologueBanner", 440, 18, 1040, 64);
            var bg = bannerRoot.gameObject.AddComponent<Image>();
            bg.sprite = CreateRoundedRectSprite(1040, 64, 28f, 3f,
                new Color32(10, 24, 54, 236), new Color32(255, 216, 114, 242));
            bg.raycastTarget = false;

            var txtRt = CollectionAssetStore.Node(bannerRoot, "Text", 30, 4, 826, 56);
            bannerText = txtRt.gameObject.AddComponent<TextMeshProUGUI>();
            bannerText.fontSize = 24f;
            bannerText.enableAutoSizing = true;
            bannerText.fontSizeMin = 18f;
            bannerText.fontSizeMax = 24f;
            bannerText.color = new Color32(255, 248, 218, 255);
            bannerText.alignment = TextAlignmentOptions.MidlineLeft;
            bannerText.enableWordWrapping = false;
            bannerText.overflowMode = TextOverflowModes.Overflow;
            bannerText.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(bannerText, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.03f, 0.06f, 0.16f, 0.96f), outlineWidth: 0.14f, withShadow: true);

            var actRt = CollectionAssetStore.Node(bannerRoot, "ActionBtn", 868, 10, 156, 44);
            var actImg = actRt.gameObject.AddComponent<Image>();
            actImg.sprite = CreateRoundedRectSprite(156, 44, 18f, 2.5f,
                new Color32(236, 124, 22, 255), new Color32(255, 236, 148, 255));
            bannerActionBtn = actRt.gameObject.AddComponent<Button>();
            bannerActionBtn.targetGraphic = actImg;
            bannerActionBtn.navigation = new Navigation { mode = Navigation.Mode.None };

            var actLblRt = CollectionAssetStore.Node(actRt, "Label", 0, 0, 156, 44);
            bannerActionLabel = actLblRt.gameObject.AddComponent<TextMeshProUGUI>();
            bannerActionLabel.fontSize = 22f;
            bannerActionLabel.color = Color.white;
            bannerActionLabel.alignment = TextAlignmentOptions.Center;
            bannerActionLabel.raycastTarget = false;
            RuntimeChineseFont.ApplyCrispStyle(bannerActionLabel, useBoldFace: true, withOutline: true,
                outlineColor: new Color(0.28f, 0.08f, 0.02f, 0.96f), outlineWidth: 0.16f, withShadow: true);
            bannerRoot.gameObject.SetActive(false);
        }

        static Image CreateFullScreenBlackBackdrop(RectTransform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-2400f, -2400f);
            rt.offsetMax = new Vector2(2400f, 2400f);
            var img = go.GetComponent<Image>();
            img.color = color;
            return img;
        }

        void EnsureCaptionCurtain()
        {
            if (captionCurtain != null) return;
            var rt = CollectionAssetStore.Node(overlayRoot, "IntroVisionCurtain", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            var bgImg = CreateFullScreenBlackBackdrop(rt, "BlackBg", Color.black);
            bgImg.raycastTarget = true;
            rt.gameObject.AddComponent<Button>().targetGraphic = bgImg;
            rt.gameObject.AddComponent<CanvasGroup>();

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

        Material interactiveBadgeMaterial;

        void ApplyInteractiveBadgeStyle(TextMeshProUGUI label, float fontSize, string text, Color topColor, Color bottomColor)
        {
            if (label == null) return;
            var badgeFont = RuntimeChineseFont.GetMapBadgeFont() ?? cnFont;
            if (badgeFont != null) label.font = badgeFont;
            label.text = text;
            label.fontSize = fontSize;
            label.fontStyle = FontStyles.Bold;
            label.characterSpacing = 1.8f;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.color = Color.white;
            label.enableVertexGradient = true;
            label.colorGradient = new VertexGradient(topColor, topColor, bottomColor, bottomColor);
            label.raycastTarget = false;

            if (interactiveBadgeMaterial == null && label.fontSharedMaterial != null)
            {
                interactiveBadgeMaterial = new Material(label.fontSharedMaterial);
                interactiveBadgeMaterial.EnableKeyword("OUTLINE_ON");
                interactiveBadgeMaterial.SetColor("_OutlineColor", new Color(0.03f, 0.08f, 0.22f, 0.98f));
                interactiveBadgeMaterial.SetFloat("_OutlineWidth", 0.22f);
                interactiveBadgeMaterial.EnableKeyword("UNDERLAY_ON");
                interactiveBadgeMaterial.SetColor("_UnderlayColor", new Color(0.00f, 0.03f, 0.12f, 0.88f));
                interactiveBadgeMaterial.SetFloat("_UnderlayOffsetX", 0f);
                interactiveBadgeMaterial.SetFloat("_UnderlayOffsetY", -0.55f);
                interactiveBadgeMaterial.SetFloat("_UnderlayDilate", 0.25f);
                interactiveBadgeMaterial.SetFloat("_UnderlaySoftness", 0.22f);
                ownedAssets.Add(interactiveBadgeMaterial);
            }
            if (interactiveBadgeMaterial != null)
                label.fontSharedMaterial = interactiveBadgeMaterial;
        }

        Sprite CreateRoundedRectSprite(int w, int h, float radius, float border, Color32 fill, Color32 stroke)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            float hw = w * 0.5f, hh = h * 0.5f;
            float bx = hw - radius - 1f, by = hh - radius - 1f;
            for (int y = 0; y < h; y++)
            {
                float dy = Mathf.Abs(y + 0.5f - hh) - by;
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - hw) - bx;
                    float ox = Mathf.Max(dx, 0f), oy = Mathf.Max(dy, 0f);
                    float dist = Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;
                    if (dist >= 0.75f) { pixels[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    float outerAlpha = Mathf.Clamp01(0.5f - dist);
                    float innerBlend = Mathf.Clamp01(0.5f - (dist + border));
                    pixels[y * w + x] = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Lerp(stroke.r, fill.r, innerBlend)),
                        (byte)Mathf.RoundToInt(Mathf.Lerp(stroke.g, fill.g, innerBlend)),
                        (byte)Mathf.RoundToInt(Mathf.Lerp(stroke.b, fill.b, innerBlend)),
                        (byte)Mathf.RoundToInt(Mathf.Lerp(stroke.a, fill.a, innerBlend) * outerAlpha));
                }
            }
            tex.SetPixels32(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply(false, true);
            ownedAssets.Add(tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            ownedAssets.Add(sp);
            return sp;
        }

        Sprite CreateSoftGlowSprite(int sz)
        {
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            var pixels = new Color32[sz * sz];
            float c = (sz - 1) * 0.5f, inv = 1f / c;
            for (int y = 0; y < sz; y++)
                for (int x = 0; x < sz; x++)
                {
                    float d = Mathf.Clamp01(Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) * inv);
                    float a = Mathf.Pow(1f - d, 2.2f);
                    pixels[y * sz + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            ownedAssets.Add(tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            ownedAssets.Add(sp);
            return sp;
        }

        Sprite CreateVerticalGradientSprite(Color32 top, Color32 bottom)
        {
            const int h = 64;
            var tex = new Texture2D(2, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[2 * h];
            for (int y = 0; y < h; y++)
            {
                float t = y / (float)(h - 1);
                var c = Color32.Lerp(bottom, top, t);
                pixels[y * 2] = pixels[y * 2 + 1] = c;
            }
            tex.SetPixels32(pixels);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, true);
            ownedAssets.Add(tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, 2, h), new Vector2(0.5f, 0.5f), 100f);
            ownedAssets.Add(sp);
            return sp;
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

    /// <summary>
    /// Drives lively idle breathing, floating starlight motes, hover preview, selection hop/pulse,
    /// and dice spin animation for the Prologue Role Creation screen.
    /// </summary>
    internal sealed class RoleCreateAnimator : MonoBehaviour
    {
        internal sealed class Mote
        {
            public RectTransform Rect;
            public Image Image;
            public float BaseX, SpeedY, Phase, Sway, MaxAlpha;
        }

        CanvasGroup cg;
        RectTransform bgRt, hdrRt, dockRt, boyRt, girlRt, boyRingRt, girlRingRt, pulseRt, diceRt;
        Image boyImg, girlImg, boyRingImg, girlRingImg, pulseImg;
        TextMeshProUGUI boyLbl, girlLbl;
        List<Mote> motes;
        int selected;
        float elapsed, hopTimer, pulseTimer, diceTimer;
        bool hoverBoy, hoverGirl;
        Vector2 boyHome, girlHome, hdrHome, dockHome;

        internal void Configure(
            CanvasGroup group, RectTransform bg, RectTransform hdr, RectTransform dock,
            RectTransform bRt, Image bImg, RectTransform bRingRt, Image bRingImg, TextMeshProUGUI bLbl,
            RectTransform gRt, Image gImg, RectTransform gRingRt, Image gRingImg, TextMeshProUGUI gLbl,
            RectTransform pRt, Image pImg, RectTransform dRt, List<Mote> moteList, int initialGender)
        {
            cg = group; bgRt = bg; hdrRt = hdr; dockRt = dock;
            boyRt = bRt; boyImg = bImg; boyRingRt = bRingRt; boyRingImg = bRingImg; boyLbl = bLbl;
            girlRt = gRt; girlImg = gImg; girlRingRt = gRingRt; girlRingImg = gRingImg; girlLbl = gLbl;
            pulseRt = pRt; pulseImg = pImg; diceRt = dRt; motes = moteList;
            boyHome = boyRt.anchoredPosition;
            girlHome = girlRt.anchoredPosition;
            hdrHome = hdrRt.anchoredPosition;
            dockHome = dockRt.anchoredPosition;
            AttachHover(boyRt.gameObject, v => hoverBoy = v);
            AttachHover(girlRt.gameObject, v => hoverGirl = v);
            selected = initialGender;
            hopTimer = 0.25f;
            pulseTimer = 0f;
            UpdateVisuals(0f, snap: true);
        }

        static void AttachHover(GameObject go, Action<bool> onHover)
        {
            var trig = go.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => onHover(true));
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => onHover(false));
            trig.triggers.Add(enter);
            trig.triggers.Add(exit);
        }

        internal void SelectGender(int gender)
        {
            selected = gender;
            hopTimer = 0.36f;
            pulseTimer = 0.48f;
            if (pulseRt != null)
                pulseRt.anchoredPosition = (gender == 0 ? boyRingRt : girlRingRt).anchoredPosition;
        }

        internal void TriggerDiceSpin() => diceTimer = 0.42f;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            elapsed += dt;
            UpdateVisuals(dt, snap: false);
        }

        void UpdateVisuals(float dt, bool snap)
        {
            float introT = Mathf.Clamp01(elapsed / 0.42f);
            float introEase = 1f - Mathf.Pow(1f - introT, 3f);
            if (cg != null) cg.alpha = introEase;
            if (hdrRt != null) hdrRt.anchoredPosition = hdrHome + new Vector2(0f, (1f - introEase) * 28f);
            if (dockRt != null) dockRt.anchoredPosition = dockHome + new Vector2(0f, -(1f - introEase) * 44f);

            // Subtle sky-island slow breathing zoom
            if (bgRt != null)
                bgRt.localScale = Vector3.one * (1.016f + 0.016f * Mathf.Sin(elapsed * 0.55f));

            // Floating ambient starlight motes
            if (motes != null)
            {
                for (int i = 0; i < motes.Count; i++)
                {
                    var m = motes[i];
                    var pos = m.Rect.anchoredPosition;
                    pos.y += m.SpeedY * dt;
                    if (pos.y > -40f) pos.y = -1120f;
                    pos.x = m.BaseX + Mathf.Sin(elapsed * 1.1f + m.Phase) * m.Sway;
                    m.Rect.anchoredPosition = pos;
                    var col = m.Image.color;
                    float twinkle = 0.45f + 0.55f * Mathf.Sin(elapsed * 2.4f + m.Phase);
                    col.a = m.MaxAlpha * twinkle * introEase;
                    m.Image.color = col;
                }
            }

            if (hopTimer > 0f) hopTimer = Mathf.Max(0f, hopTimer - dt);
            float hopOffset = hopTimer > 0f ? Mathf.Sin((1f - hopTimer / 0.36f) * Mathf.PI) * 28f : 0f;

            bool isBoy = selected == 0;
            float lerpK = snap ? 1f : Mathf.Clamp01(dt * 10f);

            AnimateHero(boyRt, boyImg, boyRingRt, boyRingImg, boyLbl, boyHome,
                isBoy, hoverBoy, isBoy ? hopOffset : 0f, 0f, -1f, introEase, lerpK);
            AnimateHero(girlRt, girlImg, girlRingRt, girlRingImg, girlLbl, girlHome,
                !isBoy, hoverGirl, !isBoy ? hopOffset : 0f, 1.8f, 1f, introEase, lerpK);

            // Selection expanding golden pulse ring
            if (pulseTimer > 0f && pulseRt != null && pulseImg != null)
            {
                pulseTimer = Mathf.Max(0f, pulseTimer - dt);
                float pt = 1f - pulseTimer / 0.48f;
                pulseRt.localScale = Vector3.one * Mathf.Lerp(0.85f, 1.42f, pt);
                pulseImg.color = new Color(1f, 0.94f, 0.58f, (1f - pt) * 0.85f);
            }
            else if (pulseImg != null)
            {
                pulseImg.color = new Color(1f, 0.94f, 0.58f, 0f);
            }

            // Dice 360-degree spin + pop
            if (diceTimer > 0f && diceRt != null)
            {
                diceTimer = Mathf.Max(0f, diceTimer - dt);
                float dtNorm = 1f - diceTimer / 0.42f;
                float ease = 1f - Mathf.Pow(1f - dtNorm, 3f);
                diceRt.localRotation = Quaternion.Euler(0f, 0f, -360f * ease);
                diceRt.localScale = Vector3.one * (1f + 0.18f * Mathf.Sin(dtNorm * Mathf.PI));
            }
            else if (diceRt != null)
            {
                diceRt.localRotation = Quaternion.identity;
                diceRt.localScale = Vector3.one;
            }
        }

        void AnimateHero(RectTransform rt, Image img, RectTransform ringRt, Image ringImg, TextMeshProUGUI lbl,
            Vector2 home, bool active, bool hovered, float hopY, float phase, float slideDir, float introEase, float lerpK)
        {
            float targetScale = active ? 1.05f : (hovered ? 0.94f : 0.87f);
            float curScale = Mathf.Lerp(rt.localScale.x, targetScale, lerpK);
            rt.localScale = Vector3.one * curScale;

            float bob = active ? Mathf.Sin(elapsed * 2.8f + phase) * 9f : (hovered ? 6f : 0f);
            float slideX = (1f - introEase) * slideDir * 60f;
            rt.anchoredPosition = home + new Vector2(slideX, bob + hopY);

            float tilt = active ? Mathf.Sin(elapsed * 2.1f + phase) * 1.4f : 0f;
            rt.localRotation = Quaternion.Euler(0f, 0f, tilt);

            Color targetTint = active ? Color.white : (hovered ? new Color(0.86f, 0.90f, 0.98f, 0.94f) : new Color(0.62f, 0.68f, 0.82f, 0.78f));
            img.color = Color.Lerp(img.color, targetTint, lerpK);

            if (ringRt != null && ringImg != null)
            {
                float ringPulse = active ? (1.03f + 0.055f * Mathf.Sin(elapsed * 3.2f + phase)) : (hovered ? 0.94f : 0.86f);
                ringRt.localScale = Vector3.Lerp(ringRt.localScale, Vector3.one * ringPulse, lerpK);
                Color ringTint = active ? new Color(1f, 0.96f, 0.74f, 0.96f) : (hovered ? new Color(0.85f, 0.90f, 1f, 0.55f) : new Color(0.60f, 0.70f, 0.86f, 0.30f));
                ringImg.color = Color.Lerp(ringImg.color, ringTint, lerpK);
            }

            if (lbl != null)
            {
                Color targetLbl = active ? Color.white : (hovered ? new Color(0.92f, 0.95f, 1f, 0.95f) : new Color(0.72f, 0.78f, 0.88f, 0.82f));
                lbl.color = Color.Lerp(lbl.color, targetLbl, lerpK);
            }
        }
    }

    sealed class StarterPickAnimator : MonoBehaviour
    {
        public sealed class CardSlot
        {
            public RectTransform Rect;
            public Image CardImage;
            public Sprite IdleSprite;
            public Sprite ActiveSprite;
            public Image AuraImage;
            public RectTransform RingRect;
            public Image RingImage;
            public RectTransform QuoteRect;
            public Color32 Accent;
            public Vector2 HomePos;
            public bool Hovered;
        }

        CanvasGroup rootCg;
        RectTransform bgRt, hdrRt, dockRt;
        CardSlot[] slots;
        List<RoleCreateAnimator.Mote> motes;
        Vector2 hdrHome, dockHome;
        int selected;
        float elapsed;
        float switchPopTimer;

        public void Configure(CanvasGroup cg, RectTransform bg, RectTransform hdr, RectTransform dock,
            CardSlot[] cardSlots, List<RoleCreateAnimator.Mote> starMotes, int initialIdx)
        {
            rootCg = cg;
            bgRt = bg;
            hdrRt = hdr;
            dockRt = dock;
            slots = cardSlots;
            motes = starMotes;
            selected = initialIdx;
            if (hdr != null) hdrHome = hdr.anchoredPosition;
            if (dock != null) dockHome = dock.anchoredPosition;

            for (int i = 0; i < slots.Length; i++)
            {
                int idx = i;
                var trig = slots[i].Rect.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                var enter = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
                enter.callback.AddListener(_ => slots[idx].Hovered = true);
                var exit = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit };
                exit.callback.AddListener(_ => slots[idx].Hovered = false);
                trig.triggers.Add(enter);
                trig.triggers.Add(exit);
            }
            ApplyImmediate();
        }

        public void Select(int idx)
        {
            selected = idx;
            switchPopTimer = 0.32f;
            for (int i = 0; i < slots.Length; i++)
                slots[i].CardImage.sprite = i == selected ? slots[i].ActiveSprite : slots[i].IdleSprite;
        }

        void ApplyImmediate()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].CardImage.sprite = i == selected ? slots[i].ActiveSprite : slots[i].IdleSprite;
                slots[i].Rect.localScale = Vector3.one * (i == selected ? 1.035f : 0.95f);
            }
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            elapsed += dt;
            if (switchPopTimer > 0f) switchPopTimer = Mathf.Max(0f, switchPopTimer - dt);

            float intro = Mathf.Clamp01(elapsed / 0.45f);
            float ease = 1f - Mathf.Pow(1f - intro, 3f);
            if (rootCg != null) rootCg.alpha = ease;
            if (bgRt != null) bgRt.localScale = Vector3.one * (1.015f + 0.01f * Mathf.Sin(elapsed * 0.45f));
            if (hdrRt != null) hdrRt.anchoredPosition = hdrHome + new Vector2(0f, (1f - ease) * 28f);
            if (dockRt != null) dockRt.anchoredPosition = dockHome + new Vector2(0f, -(1f - ease) * 44f);

            if (motes != null)
            {
                for (int i = 0; i < motes.Count; i++)
                {
                    var m = motes[i];
                    var pos = m.Rect.anchoredPosition;
                    pos.y += m.SpeedY * dt;
                    if (pos.y > -40f) pos.y = -1120f;
                    pos.x = m.BaseX + Mathf.Sin(elapsed * 1.1f + m.Phase) * m.Sway;
                    m.Rect.anchoredPosition = pos;
                    var col = m.Image.color;
                    col.a = m.MaxAlpha * (0.45f + 0.55f * Mathf.Sin(elapsed * 2.4f + m.Phase)) * ease;
                    m.Image.color = col;
                }
            }

            float lerpK = Mathf.Clamp01(dt * 11f);
            float pop = switchPopTimer > 0f ? Mathf.Sin((1f - switchPopTimer / 0.32f) * Mathf.PI) * 18f : 0f;

            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                bool active = i == selected;
                float stagger = Mathf.Clamp01((elapsed - i * 0.07f) / 0.38f);
                float cardEase = 1f - Mathf.Pow(1f - stagger, 3f);

                float targetScale = active ? 1.04f : (s.Hovered ? 0.99f : 0.945f);
                float curScale = Mathf.Lerp(s.Rect.localScale.x, targetScale, lerpK);
                s.Rect.localScale = Vector3.one * curScale;

                float liftY = (active ? 14f + pop : (s.Hovered ? 6f : 0f)) - (1f - cardEase) * 54f;
                s.Rect.anchoredPosition = Vector2.Lerp(s.Rect.anchoredPosition, s.HomePos + new Vector2(0f, liftY), lerpK);

                if (s.AuraImage != null)
                {
                    float aAlpha = active ? (0.48f + 0.14f * Mathf.Sin(elapsed * 3.0f + i)) : (s.Hovered ? 0.32f : 0.16f);
                    s.AuraImage.color = new Color(s.Accent.r / 255f, s.Accent.g / 255f, s.Accent.b / 255f, aAlpha);
                }

                if (s.RingRect != null && s.RingImage != null)
                {
                    float rScale = active ? (1.03f + 0.05f * Mathf.Sin(elapsed * 3.2f + i)) : 0.90f;
                    s.RingRect.localScale = Vector3.Lerp(s.RingRect.localScale, Vector3.one * rScale, lerpK);
                    float rAlpha = active ? 0.92f : (s.Hovered ? 0.55f : 0.28f);
                    s.RingImage.color = new Color(s.Accent.r / 255f, s.Accent.g / 255f, s.Accent.b / 255f, rAlpha);
                }

                if (s.QuoteRect != null)
                {
                    float qScale = active && switchPopTimer > 0f ? (1f + 0.06f * Mathf.Sin((1f - switchPopTimer / 0.32f) * Mathf.PI)) : 1f;
                    s.QuoteRect.localScale = Vector3.one * qScale;
                }
            }
        }
    }
}
