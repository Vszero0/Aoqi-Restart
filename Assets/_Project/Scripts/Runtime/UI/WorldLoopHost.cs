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
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.UI
{
    public sealed partial class WorldLoopHost : MonoBehaviour, IQuestSceneStageHost
    {
        [SerializeField] TextAsset officialQuestsJson, questLayoutJson;
        [SerializeField] TextAsset worldQuestNpcsJson = null;
        [SerializeField] QuestBoundSprite[] questBoundSprites;
        [SerializeField] TextAsset collectionCatalogJson, wildEncountersJson, petChallengesJson;
        [SerializeField] TextAsset collectionLayoutJson, bossChallengeLayoutJson;
        [SerializeField] CollectionBoundSprite[] collectionBoundSprites;
        [SerializeField] Sprite creamPillSprite;
        [SerializeField] TMP_FontAsset cnFont;

        MainHudController hud;
        WorldMapController maps;
        GameFlowManager flow;
        QuestPanelController questPanel;
        WorldQuestNpcCatalog npcCatalog;
        WorldQuestNpcLayer npcLayer;
        readonly Dictionary<string, (Sprite label, Sprite icon)> signs = new();
        PetAssetCache signCache;
        RectTransform hospital;
        RectTransform itemshop;
        RectTransform windbellLayer, axiuTowerLayer, xingTreeLayer, templeOfLifeLayer, diShiTianLayer, yanSpaceLayer, annealPlatformLayer;
        Button practiceBook;
        OfficialClassicPopupController classicPopup;
        float mapEnteredAt;
        bool questWasOpen;
        PetCollectionPanelController dictPanel;
        WildCapturePanelController wildPanel;
        PetChallengePanelController challengePanel;
        ItemShopPanelController shopPanel;
        KingRoadPanelController kingRoadPanel;
        AxiuGetPanelController axiuGetPanel;
        LittleStrongMinigameController littleStrongPanel;
        AruiPrevolveMinigameController aruiPrevolvePanel;
        LifeKingPanelController lifeKingPanel;
        GetFiveKingsMinigameController getFiveKingsPanel;
        GetDiShiTianPanelController diShiTianPanel;
        GetXiaoYanMinigameController getXiaoYanPanel;
        XiaoYanEvolvePanelController xiaoYanEvolvePanel;
        XiaoNuoGetPanelController xiaoNuoGetPanel;
        PartnerActivityPanel wuYuePanel, miqiPanel;
        NuoyaTrainingPanelController nuoyaTrainingPanel;
        XiuErTestPanelController xiuErTestPanel;
        FiveKingChainConfig chain;
        LifeKingChainConfig lifeKingChain;
        PrologueDirector prologueDirector;
        CollectionAssetStore store;
        string defaultHabitatId;

        public bool QuestOpen => questPanel != null && questPanel.HasActiveOverlay;
        public bool DictionaryOpen => dictPanel != null && dictPanel.IsOpen;
        public bool HasAnyOpenOverlay => QuestOpen || DictionaryOpen
            || (classicPopup != null && classicPopup.IsOpen)
            || (wildPanel != null && wildPanel.IsOpen) || (challengePanel != null && challengePanel.IsOpen)
            || TrainerPageOpen || (shopPanel != null && shopPanel.IsOpen)
            || (kingRoadPanel != null && kingRoadPanel.IsOpen)
            || (axiuGetPanel != null && axiuGetPanel.IsOpen)
            || (littleStrongPanel != null && littleStrongPanel.IsOpen)
            || (aruiPrevolvePanel != null && aruiPrevolvePanel.IsOpen)
            || (lifeKingPanel != null && lifeKingPanel.IsOpen)
            || (getFiveKingsPanel != null && getFiveKingsPanel.IsOpen)
            || (diShiTianPanel != null && diShiTianPanel.IsOpen)
            || (getXiaoYanPanel != null && getXiaoYanPanel.IsOpen)
            || (xiaoYanEvolvePanel != null && xiaoYanEvolvePanel.IsOpen)
            || wuYuePanel?.IsOpen == true || miqiPanel?.IsOpen == true
            || (xiaoNuoGetPanel != null && xiaoNuoGetPanel.IsOpen)
            || (nuoyaTrainingPanel != null && nuoyaTrainingPanel.IsOpen)
            || (xiuErTestPanel != null && xiuErTestPanel.IsOpen)
            || (prologueDirector != null && prologueDirector.HasBlockingOverlay);
        public bool SuppressSceneNameBroadcast => DictionaryOpen ||
            (prologueDirector != null && prologueDirector.SuppressSceneNameBroadcast);

        public void ConfigureAssets(TextAsset quests, TextAsset questLayout, QuestBoundSprite[] questSprites,
            TextAsset collection, TextAsset wild, TextAsset challenges, TextAsset layout, TextAsset bossLayout,
            CollectionBoundSprite[] collectionSprites, Sprite pill, TMP_FontAsset font)
        {
            officialQuestsJson = quests;
            questLayoutJson = questLayout;
            questBoundSprites = questSprites;
            collectionCatalogJson = collection;
            wildEncountersJson = wild;
            petChallengesJson = challenges;
            collectionLayoutJson = layout;
            bossChallengeLayoutJson = bossLayout;
            collectionBoundSprites = collectionSprites;
            creamPillSprite = pill;
            cnFont = font;
        }

        public void Initialize(RectTransform stageRoot, MainHudController hud, WorldMapController mapCtrl,
            WorldPlayerController playerCtrl, PetAssetCache cache, QiqiAssistantController qiqi)
        {
            if (questPanel != null) return;
            this.hud = hud;
            maps = mapCtrl;
            if (maps != null) maps.OnMapChanged += MapChanged;
            flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            var save = flow.ActiveSave;
            if (!CollectionService.EnsureStarterCaptureBalls(save).AlreadyClaimed) flow.SaveActive();

            questPanel = stageRoot.gameObject.AddComponent<QuestPanelController>();
            questPanel.ConfigureAssets(officialQuestsJson, questLayoutJson, questBoundSprites);
            questPanel.ExternalEscapeHandled = true;
            questPanel.BindSession(stageRoot, save, this, flow.GrantRewards, HandleSaveChanged);
            questPanel.OnClosed += hud.RefreshMovementLock;

            static string Read(TextAsset asset, string file) => asset != null ? asset.text :
                File.ReadAllText(Path.Combine(Application.dataPath, "_Project", "Configs", file));
            npcCatalog = WorldQuestNpcCatalog.Parse(Read(worldQuestNpcsJson, "world-quest-npcs.json"));
            if (cache == null) cache = hud.gameObject.AddComponent<PetAssetCache>();
            signCache = cache;
            mapEnteredAt = Time.unscaledTime;
            npcLayer = new WorldQuestNpcLayer(stageRoot, npcCatalog, questPanel, hud.RefreshMovementLock, BindNpcSign);
            RefreshWorldNpcs();

            var colCat = CollectionService.ParseCatalog(Read(collectionCatalogJson, "pet-collection-catalog.json"));
            var wildCat = CollectionService.ParseWildHabitats(Read(wildEncountersJson, "wild-encounters.json"));
            // The fallingstargrass background belongs to habitat_forest in the current catalog.
            defaultHabitatId = wildCat.Habitats[0].Id;
            var chalCat = CollectionService.ParseChallenges(Read(petChallengesJson, "pet-challenges.json"));
            var layout = JsonConvert.DeserializeObject<CollectionLayoutFile>(Read(collectionLayoutJson, "pet-collection-v1-layout.json"));
            var bossLayout = CollectionService.ParseBossChallengeLayouts(Read(bossChallengeLayoutJson, "boss-challenge-panels-layout.json"));
            store = new CollectionAssetStore(layout, cache, collectionBoundSprites);
            BattleCaptureOverlayController.Configure(layout, collectionBoundSprites, colCat, wildCat);

            dictPanel = stageRoot.gameObject.AddComponent<PetCollectionPanelController>();
            wildPanel = stageRoot.gameObject.AddComponent<WildCapturePanelController>();
            challengePanel = stageRoot.gameObject.AddComponent<PetChallengePanelController>();
            shopPanel = stageRoot.gameObject.AddComponent<ItemShopPanelController>();
            dictPanel.Bind(stageRoot, store, colCat, save);
            wildPanel.Bind(stageRoot, store, colCat, wildCat, save, HandleSaveChanged);
            challengePanel.Bind(stageRoot, store, chalCat, bossLayout, save, HandleSaveChanged);
            classicPopup = stageRoot.gameObject.AddComponent<OfficialClassicPopupController>();
            classicPopup.Bind(cache, cnFont, flow, hud);
            classicPopup.OnClosed += hud.RefreshMovementLock;
            hud.BindClassicPopup(classicPopup);
            shopPanel.Bind(stageRoot, cnFont, flow, HandleSaveChanged, () =>
                classicPopup.ShowNotEnoughGold(() => classicPopup.ShowConfirm(
                    "挑战【王者之路】、完成主线任务或首通五王考验均可获得大量金币！\n是否立刻打开【王者之路】？",
                    () => { shopPanel?.Close(); OpenKingRoad(); })));
            wildPanel.OnReturnToDictionary += () => OpenDictionary();
            challengePanel.OnReturnToDictionary += () => OpenDictionary();
            dictPanel.TrialRequested += request => flow.LaunchTrial(request, dictPanel.CaptureBookmark(),
                playerCtrl != null ? (Vector2?)playerCtrl.transform.position : null);
            dictPanel.OnClosed += hud.RefreshMovementLock;
            wildPanel.OnClosed += hud.RefreshMovementLock;
            challengePanel.OnClosed += hud.RefreshMovementLock;
            shopPanel.OnClosed += hud.RefreshMovementLock;
            kingRoadPanel = stageRoot.gameObject.AddComponent<KingRoadPanelController>();
            kingRoadPanel.Bind(cache, cnFont, hud, flow);
            kingRoadPanel.OnClosed += hud.RefreshMovementLock;
            kingRoadPanel.OnOpenTacticsRequested += hud.OpenTactics;
            chain = FiveKingPanel.LoadChain();
            lifeKingChain = LifeKingPanelController.LoadLifeKingChain();
            axiuGetPanel = stageRoot.gameObject.AddComponent<AxiuGetPanelController>();
            xiuErTestPanel = stageRoot.gameObject.AddComponent<XiuErTestPanelController>();
            littleStrongPanel = stageRoot.gameObject.AddComponent<LittleStrongMinigameController>();
            aruiPrevolvePanel = stageRoot.gameObject.AddComponent<AruiPrevolveMinigameController>();
            lifeKingPanel = stageRoot.gameObject.AddComponent<LifeKingPanelController>();
            getFiveKingsPanel = stageRoot.gameObject.AddComponent<GetFiveKingsMinigameController>();
            diShiTianPanel = stageRoot.gameObject.AddComponent<GetDiShiTianPanelController>();
            getXiaoYanPanel = stageRoot.gameObject.AddComponent<GetXiaoYanMinigameController>();
            xiaoYanEvolvePanel = stageRoot.gameObject.AddComponent<XiaoYanEvolvePanelController>();
            xiaoNuoGetPanel = stageRoot.gameObject.AddComponent<XiaoNuoGetPanelController>();
            nuoyaTrainingPanel = stageRoot.gameObject.AddComponent<NuoyaTrainingPanelController>();
            axiuGetPanel.Bind(cache, cnFont, hud, flow, chain, classicPopup);
            xiuErTestPanel.Bind(cache, cnFont, hud, flow, chain, classicPopup);
            littleStrongPanel.Bind(cache, cnFont, hud, flow, classicPopup);
            aruiPrevolvePanel.Bind(cache, cnFont, hud, flow, classicPopup);
            lifeKingPanel.Bind(cache, cnFont, hud, flow, lifeKingChain, classicPopup);
            getFiveKingsPanel.Bind(cache, cnFont, hud, flow, classicPopup);
            diShiTianPanel.Bind(cache, cnFont, hud, flow, classicPopup);
            getXiaoYanPanel.Bind(cache, cnFont, hud, flow, classicPopup, () => OpenBossChallenge("xiaoyanevolve"));
            xiaoYanEvolvePanel.Bind(cache, cnFont, hud, flow, classicPopup, () => OpenBossChallenge("getxiaoyan"));
            PartnerActivityPanel PartnerPanel(string id)
            {
                var panel = stageRoot.gameObject.AddComponent<PartnerActivityPanel>();
                panel.BindActivity(id, cache, cnFont, hud, flow, classicPopup, questPanel);
                panel.OnClosed += hud.RefreshMovementLock;
                return panel;
            }
            wuYuePanel = PartnerPanel("wuyuetian");
            miqiPanel = PartnerPanel("miqilin");
            dictPanel.OpenPartner = OpenPartner;
            xiaoNuoGetPanel.Bind(cache, cnFont, hud, flow, classicPopup, OpenPartner);
            nuoyaTrainingPanel.Bind(cache, cnFont, hud, flow, classicPopup, () => OpenBossChallenge("xiaonuoget"));
            littleStrongPanel.OnClosed += hud.RefreshMovementLock;
            aruiPrevolvePanel.OnClosed += hud.RefreshMovementLock;
            lifeKingPanel.OnClosed += hud.RefreshMovementLock;
            getFiveKingsPanel.OnClosed += hud.RefreshMovementLock;
            diShiTianPanel.OnClosed += hud.RefreshMovementLock;
            getXiaoYanPanel.OnClosed += hud.RefreshMovementLock;
            xiaoYanEvolvePanel.OnClosed += hud.RefreshMovementLock;
            xiaoNuoGetPanel.OnClosed += hud.RefreshMovementLock;
            nuoyaTrainingPanel.OnClosed += hud.RefreshMovementLock;
            axiuGetPanel.OnClosed += hud.RefreshMovementLock;
            xiuErTestPanel.OnClosed += hud.RefreshMovementLock;
            axiuGetPanel.OnSwitchToXiuErTest += () => OpenBossChallenge("xiuertest");
            axiuGetPanel.OnGoToBusixing += () => TryNavigateToMap("xingshenjiejindi");
            xiuErTestPanel.OnSwitchToAxiuGet += () => OpenBossChallenge("axiuget");
            aruiPrevolvePanel.OnOpenLifeKing += () => OpenBossChallenge("lifeking");
            lifeKingPanel.OnGoToAruiGet += () => OpenBossChallenge("aruiprevolve");
            diShiTianPanel.OnGoToXiaoTianGet += () => OpenBossChallenge("getfivekings");
            flow.OnSaveUpdated += HandleExternalSaveUpdated;
            BuildHud(stageRoot, cache);
            BindTrainer(stageRoot, playerCtrl);
            var dock = stageRoot.Find("OfficialControlBar/CB_btn_usercard") as RectTransform;
            if (dock && playerCtrl && playerCtrl.Catalog != null)
            {
                var actions = stageRoot.gameObject.AddComponent<WorldActionPopupController>();
                actions.Bind(stageRoot, dock, playerCtrl, cnFont);
                var card = stageRoot.gameObject.AddComponent<UserCardPanelController>();
                card.Bind(actions, playerCtrl, maps, cache, hud, colCat, questPanel.Catalog, chain);
                dock.gameObject.AddComponent<UserCardDockMenu>().Bind(dock, cache, cnFont, actions, hud);
                hud.BindUserCard(card, actions);
            }

            var route = flow.ConsumePendingReturnRoute();
            prologueDirector = stageRoot.gameObject.AddComponent<PrologueDirector>();
            prologueDirector.Initialize(stageRoot, hud, maps, questPanel, qiqi, cache, cnFont);
            if (flow.ActiveTrial != null)
            {
                flow.ResumeCollection(dictPanel);
                hud.RefreshMovementLock();
                return;
            }
            if (route == null || route.ReturnToPanel == "prologue") return;
            if (route.ReturnToPanel == TrainerTrial.Route) { StartCoroutine(ResumeTrainerBattle(route)); return; }
            if (route.ReturnToPanel == "wild") OpenWildCapture(route.WildHabitatId);
            else if (route.ReturnToPanel == "xiuertest")
                xiuErTestPanel.ResumeAfterBattle(route.ChallengeStageIndex, flow.LastBattleResult?.Victory == true);
            else if (route.ReturnToPanel == "lifeking")
                lifeKingPanel.ResumeAfterBattle(route.ChallengeStageIndex, flow.LastBattleResult?.Victory == true);
            else if (route.ReturnToPanel == "xiaoyanevolve")
                xiaoYanEvolvePanel.ResumeAfterBattle(route.ChallengeStageIndex, flow.LastBattleResult?.Victory == true);
            else if (route.ReturnToPanel == "nuoyatraining")
                nuoyaTrainingPanel.ResumeAfterBattle(flow.LastBattleResult?.TotalDamageToEnemies ?? 0, flow.LastBattleResult?.Victory == true);
            else if (route.ReturnToPanel == "challenge") OpenBossChallenge(route.ChallengeTopicId);
            else if (route.ReturnToPanel == "quest")
            {
                questPanel.ResumeAfterBattle(route.QuestId, route.QuestAction, flow.LastBattleResult?.Victory == true, route.QuestInWorldLoop);
                return;
            }
            if (route.IsTrialDuel || route.ReturnToPanel is "xiuertest" or "lifeking" or "xiaoyanevolve" or "nuoyatraining") return;
            if (qiqi != null && flow.LastBattleResult != null)
            {
                qiqi.Say(flow.LastBattleResult.Victory ? "太棒啦！战斗胜利，奖励与经验已存入存档！"
                    : "别灰心，回精灵医院补满血或去背包强化精灵后再来挑战吧！");
                var bubble = stageRoot.Find("OfficialControlBar/QiqiSpeechBubble");
                if (bubble != null) StartCoroutine(ShowReturnBubble(stageRoot, bubble));
            }
        }

        // The restored full-screen panel covers the control bar. Raise only the greeting.
        IEnumerator ShowReturnBubble(RectTransform stage, Transform bubble)
        {
            var parent = bubble.parent;
            int index = bubble.GetSiblingIndex();
            bubble.SetParent(stage, true);
            while (bubble.gameObject.activeSelf && (wildPanel.IsOpen || challengePanel.IsOpen))
                yield return null;
            bubble.SetParent(parent, true);
            bubble.SetSiblingIndex(index);
        }

        public string CurrentMapId => maps?.CurrentMap?.Id;
        public event Action<string> OnMapEntered;
        void MapChanged(WorldMapDef map)
        {
            mapEnteredAt = Time.unscaledTime;
            RefreshWorldNpcs();
            windbellLayer.gameObject.SetActive(map.Id == "windbellcrossing");
            practiceBook.gameObject.SetActive(map.Id == "practiceroom");
            axiuTowerLayer.gameObject.SetActive(map.Id == "axiutower");
            xingTreeLayer.gameObject.SetActive(map.Id == "xingshenjiejindi");
            templeOfLifeLayer.gameObject.SetActive(map.Id == "templeoflife");
            diShiTianLayer.gameObject.SetActive(map.Id == "dishitianjinhua");
            yanSpaceLayer.gameObject.SetActive(map.Id == "yanspace");
            annealPlatformLayer.gameObject.SetActive(map.Id == "annealplatform");
            hospital.gameObject.SetActive(map.Id == "pet_hospital");
            if (itemshop != null) itemshop.gameObject.SetActive(map.Id == "itemshop");
            RefreshTrainerScene();
            OnMapEntered?.Invoke(map.Id);
        }

        public bool SupportsQuestWorldLoop(int questId) => npcCatalog?.FindNpcForQuest(questId) != null;

        public void FocusQuestInWorld(int questId, string targetScene, int targetNpcId,
            bool isAccepted, bool autoStartDialogue)
        {
            questPanel.CloseAll();
            var npc = npcCatalog?.FindNpcForQuest(questId);
            string destMap = npc?.MapId ?? WorldQuestNpcCatalog.NormalizeToWorldMapId(targetScene);
            if (maps != null && !string.Equals(CurrentMapId, destMap, StringComparison.Ordinal))
                maps.LoadMap(destMap);
            RefreshWorldNpcs();
            hud.RefreshMovementLock();
            if (!autoStartDialogue) return;
            targetNpcId = npc?.NpcId ?? targetNpcId;
            questPanel.InteractWithWorldNpc(questId, CurrentMapId, targetNpcId);
            hud.RefreshMovementLock();
        }

        public void TransitionQuestScene(int questId, string targetScene, Action onSceneReady)
        {
            string destMap = WorldQuestNpcCatalog.NormalizeToWorldMapId(targetScene);
            if (maps?.Catalog?.FindById(destMap)?.Unlocked == true
                && !string.Equals(CurrentMapId, destMap, StringComparison.Ordinal))
                maps.LoadMap(destMap);
            RefreshWorldNpcs();
            onSceneReady?.Invoke();
        }

        public void RefreshWorldNpcs() => npcLayer?.Refresh(CurrentMapId, flow?.ActiveSave);

        void IWorldQuestHost.SetMovementLocked(bool locked) => hud.RefreshMovementLock();

        public bool TryNavigateToMap(string mapId)
        {
            if (maps == null || !maps.LoadMap(mapId)) return false;
            questPanel.CloseAll();
            return true;
        }

        void HandleSaveChanged()
        {
            flow.SaveActive();
            RefreshWorldNpcs();
        }

        void HandleExternalSaveUpdated(PlayerSaveProfile save)
        {
            questPanel.UpdateSave(save);
            RefreshWorldNpcs();
            dictPanel.UpdateSave(save);
            wildPanel.UpdateSave(save);
            challengePanel.UpdateSave(save);
            axiuGetPanel?.RefreshIfOpen();
            littleStrongPanel?.RefreshIfOpen();
            aruiPrevolvePanel?.RefreshIfOpen();
            lifeKingPanel?.RefreshIfOpen();
            getFiveKingsPanel?.RefreshIfOpen();
            diShiTianPanel?.RefreshIfOpen();
            getXiaoYanPanel?.RefreshIfOpen();
            xiaoYanEvolvePanel?.RefreshIfOpen();
            xiaoNuoGetPanel?.RefreshIfOpen();
            nuoyaTrainingPanel?.RefreshIfOpen();
            xiuErTestPanel?.RefreshIfOpen();
            shopPanel?.Refresh();
            hud.RefreshMovementLock();
        }

        void Update()
        {
            npcLayer?.Tick();
            TickTrainer();
            // Standalone NPC dialogue can finish without closing the task panel.
            bool open = QuestOpen;
            if (open == questWasOpen) return;
            questWasOpen = open;
            hud.RefreshMovementLock();
        }

        void OnDestroy()
        {
            if (flow != null) flow.OnSaveUpdated -= HandleExternalSaveUpdated;
            if (maps != null) maps.OnMapChanged -= MapChanged;
            UnbindTrainer();
            npcLayer?.Dispose();
            store?.Dispose();
        }

        public bool HandleEscape()
        {
            if (classicPopup != null && classicPopup.TryHandleEscape()) return true;
            if (TrainerPageOpen) { CloseTrainerPage(); return true; }
            if (questPanel?.MoviePlaying == true) return questPanel.HandleEscape();
            if (littleStrongPanel?.TryHandleEscape() == true) return true;
            if (aruiPrevolvePanel?.TryHandleEscape() == true) return true;
            if (lifeKingPanel?.TryHandleEscape() == true) return true;
            if (getFiveKingsPanel?.TryHandleEscape() == true) return true;
            if (diShiTianPanel?.TryHandleEscape() == true) return true;
            if (getXiaoYanPanel?.TryHandleEscape() == true) return true;
            if (xiaoYanEvolvePanel?.TryHandleEscape() == true) return true;
            if (wuYuePanel?.TryHandleEscape() == true || miqiPanel?.TryHandleEscape() == true) return true;
            if (xiaoNuoGetPanel?.TryHandleEscape() == true) return true;
            if (nuoyaTrainingPanel?.TryHandleEscape() == true) return true;
            if (axiuGetPanel?.TryHandleEscape() == true || xiuErTestPanel?.TryHandleEscape() == true) return true;
            if (kingRoadPanel != null && kingRoadPanel.TryHandleEscape()) return true;
            if (questPanel != null && questPanel.HandleEscape()) return true;
            if (shopPanel != null && shopPanel.IsOpen) shopPanel.Close();
            else if (wildPanel != null && wildPanel.IsOpen) wildPanel.Close();
            else if (challengePanel != null && challengePanel.IsOpen) challengePanel.Close();
            else if (DictionaryOpen) dictPanel.HandleEscape();
            else return false;
            return true;
        }

        public bool CloseAll()
        {
            if (!HasAnyOpenOverlay) return false;
            classicPopup?.Close();
            axiuGetPanel?.Close();
            littleStrongPanel?.Close();
            aruiPrevolvePanel?.Close();
            lifeKingPanel?.Close();
            getFiveKingsPanel?.Close();
            diShiTianPanel?.Close();
            getXiaoYanPanel?.Close();
            xiaoYanEvolvePanel?.Close();
            wuYuePanel?.Close();
            miqiPanel?.Close();
            xiaoNuoGetPanel?.Close();
            nuoyaTrainingPanel?.Close();
            xiuErTestPanel?.Close();
            if (kingRoadPanel != null && kingRoadPanel.IsOpen) kingRoadPanel.Close();
            if (QuestOpen) questPanel.CloseAll();
            if (shopPanel != null && shopPanel.IsOpen) shopPanel.Close();
            if (DictionaryOpen) dictPanel.Close();
            if (wildPanel.IsOpen) wildPanel.Close();
            if (challengePanel.IsOpen) challengePanel.Close();
            return true;
        }

        public void OpenKingRoad()
        {
            kingRoadPanel.Open();
            hud.RefreshMovementLock();
        }

        void HatchEgg()
        {
            if (flow.ActiveSave.GetItemCount(ChallengeCoreService.MiQiLinEgg) <= 0)
            {
                hud.HospitalMessage("还没有米淇淋蛋，去风铃路口帮米淇淋收集水果吧！");
                return;
            }
            classicPopup.ShowConfirm("要孵化米淇淋蛋吗？", () =>
            {
                var pets = new PetCultivationServiceV1(flow.ActiveSave, flow.CultivationV1, flow.ProgressionConfig, flow.Cultivation);
                var pet = pets.HatchMiQiLin();
                if (pet == null) return;
                flow.SaveActive();
                classicPopup.ShowHatchResult(pet.UnitId, pet.TalentTier,
                    pet.StorageZone == PetStorageZone.Warehouse ? "已放入你的精灵仓库！" : "已放入你的精灵背包！");
            });
        }

        public void OpenItemShop()
        {
            if (DictionaryOpen) dictPanel.Close();
            if (wildPanel != null && wildPanel.IsOpen) wildPanel.Close();
            if (challengePanel != null && challengePanel.IsOpen) challengePanel.Close();
            shopPanel?.Open();
            if (shopPanel?.IsOpen == true && CurrentMapId == "itemshop" && TrainerPhase == TrainerStep.Shop)
                ShowBuyHelp();
            hud.RefreshMovementLock();
        }

        public void OpenQuest()
        {
            questPanel.OpenTaskUi();
            hud.RefreshMovementLock();
        }

        public void OpenDictionary(int focusUnitId = 0)
        {
            dictPanel.Open(focusUnitId);
            hud.RefreshMovementLock();
        }

        public void OpenWildCapture(string habitatId = null, int focusUnitId = 0)
        {
            if (DictionaryOpen) dictPanel.Close();
            if (challengePanel.IsOpen) challengePanel.Close();
            wildPanel.OpenHabitat(string.IsNullOrEmpty(habitatId) ? defaultHabitatId : habitatId, focusUnitId);
            hud.RefreshMovementLock();
        }

        void OpenPartner(int index)
        {
            string destination = ChallengeCoreService.XiaoNuoPartnerMap(index);
            if (index == 3)
            {
                GoToTrainer();
                return;
            }
            if (index is not (1 or 2)) return;
            if (CurrentMapId != destination && !TryNavigateToMap(destination)) return;
            (index == 1 ? wuYuePanel : miqiPanel).Open();
        }

        public void OpenBossChallenge(string topicId = null)
        {
            if (topicId == TrainerTrial.Route) { GoToTrainer(); return; }
            if (topicId is "wuyuetian" or "miqilin")
            {
                OpenPartner(topicId == "wuyuetian" ? 1 : 2);
                return;
            }
            if (topicId == "aruiprevolve")
            {
                lifeKingPanel?.Close();
                aruiPrevolvePanel.Open();
                return;
            }
            if (topicId == "lifeking" || topicId == "lifeking_chain")
            {
                aruiPrevolvePanel?.Close();
                lifeKingPanel.Open();
                return;
            }
            if (topicId == "getfivekings" || topicId == "xiaotian_get")
            {
                diShiTianPanel?.Close();
                getFiveKingsPanel.Open();
                return;
            }
            if (topicId == "getdishitian" || topicId == "dishitian_evolve")
            {
                getFiveKingsPanel?.Close();
                diShiTianPanel.Open();
                return;
            }
            if (topicId == "getxiaoyan" || topicId == "xiaoyan_get")
            {
                xiaoYanEvolvePanel?.Close();
                getXiaoYanPanel.Open();
                return;
            }
            if (topicId == "xiaoyanevolve" || topicId == "longyan_evolve")
            {
                getXiaoYanPanel?.Close();
                xiaoYanEvolvePanel.Open();
                return;
            }
            if (topicId == "xiaonuoget" || topicId == "xiaonuo_get" || topicId == "xiaonuocollectgold")
            {
                nuoyaTrainingPanel?.Close();
                xiaoNuoGetPanel.Open();
                return;
            }
            if (topicId == "nuoyatraining" || topicId == "nuoya_training")
            {
                xiaoNuoGetPanel?.Close();
                nuoyaTrainingPanel.Open();
                return;
            }
            var save = flow.ActiveSave;
            bool axiu = topicId == "axiuget" || (topicId != "xiuertest" &&
                !ChallengeCoreService.HasClaimedAxiu(save, chain) &&
                !save.OwnedPets.Exists(p => p.StorageZone != PetStorageZone.Released &&
                    (p.UnitId == chain.SmallKingUnitId || p.UnitId == chain.EvolvedUnitId)));
            if (axiu)
            {
                xiuErTestPanel.Close();
                axiuGetPanel.Open();
            }
            else
            {
                axiuGetPanel.Close();
                xiuErTestPanel.Open();
            }
        }

        void BuildHud(RectTransform stage, PetAssetCache cache)
        {
            var overlay = stage.Find("OfficialWorldMapOverlay");
            const int storyX = 1677, entryTop = 20, entryWidth = 219, entryHeight = 114, gap = 16;
            var story = CollectionAssetStore.Node(stage, "StoryJourney", storyX, entryTop, entryWidth, entryHeight);
            if (overlay != null) story.SetSiblingIndex(overlay.GetSiblingIndex());
            var face = story.gameObject.AddComponent<Image>();
            face.sprite = cache.LoadExternalSprite("ui/world_hud/story.png", new Rect(68, 15, 219, 114));
            if (face.sprite == null)
            {
                face.sprite = creamPillSprite;
                face.type = Image.Type.Sliced;
                var label = CollectionAssetStore.Node(story, "Title", 0, 0, 219, 114).gameObject.AddComponent<TextMeshProUGUI>();
                label.font = cnFont;
                label.text = "主线任务";
                label.fontSize = 26;
                label.color = Color.black;
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
            }
            var quest = story.gameObject.AddComponent<Button>();
            quest.targetGraphic = face;
            quest.navigation = new Navigation { mode = Navigation.Mode.None };
            quest.onClick.AddListener(hud.OpenQuest);

            // This button is created after the static HUD scan on some scene loads.
            OfficialUiHoverManager.AttachJuicyButton(quest, 1.12f, .97f, 2f, null,
                centerPivot: true, brightOnHover: true, preserveAspect: true);
            // kingroad_icon.swf, symbol 18 frame 1 at 2x. Trim transparent margins only.
            const string roadPath = "ui/world_hud/kingroad_icon.png";
            var icon = cache.LoadExternalSprite(roadPath, new Rect(10, 6, 106, 94));
            if (icon == null)
            {
                Debug.LogWarning($"Missing King Road HUD sprite: {roadPath}", this);
            }
            else
            {
                // Match the visible artwork height, keeping the label and emblem proportional.
                float roadWidth = entryHeight * icon.rect.width / icon.rect.height;
                var road = CollectionAssetStore.Node(stage, "KingRoadEntry",
                    storyX - gap - roadWidth, entryTop, roadWidth, entryHeight);
                if (overlay != null) road.SetSiblingIndex(overlay.GetSiblingIndex());
                var roadFace = road.gameObject.AddComponent<Image>();
                roadFace.sprite = icon;
                roadFace.preserveAspect = true;
                var roadButton = road.gameObject.AddComponent<Button>();
                roadButton.targetGraphic = roadFace;
                roadButton.navigation = new Navigation { mode = Navigation.Mode.None };
                roadButton.onClick.AddListener(OpenKingRoad);
                OfficialUiHoverManager.AttachJuicyButton(roadButton, 1.12f, .97f, 2f, null,
                    centerPivot: true, brightOnHover: true, preserveAspect: true);
            }

            var pet = stage.Find("OfficialControlBar/CB_btn_pet") as RectTransform;
            if (pet != null)
                pet.gameObject.AddComponent<PetDockMenu>().Bind(pet, cache, cnFont, hud);

            var tactics = stage.Find("OfficialControlBar/CB_btn_formation") as RectTransform;
            if (tactics != null)
                tactics.gameObject.AddComponent<TacticsDockMenu>().Bind(tactics, cache, cnFont, hud);

            var hall = stage.Find("StarGodHallInteractLayer");
            hall?.Find("OpenHunt")?.gameObject.SetActive(false);
            hall?.Find("Nameplate")?.gameObject.SetActive(false);
            var altar = hall?.Find("AltarHotspot") as RectTransform;
            if (altar != null) altar.gameObject.AddComponent<StarAltarHint>().Configure(altar);

            var center = stage.Find("PetCenterInteractLayer");
            if (center != null)
            {
                foreach (string name in new[] { "OpenReform", "Nameplate", "ToHospital" })
                    center.Find(name)?.gameObject.SetActive(false);
                var machine = (RectTransform)center.Find("MachineHotspot");
                machine.anchoredPosition = new Vector2(458, -64);
                machine.sizeDelta = new Vector2(554, 472);
                MountSign(machine, "talent", 600, 32, TalentHit);
                var reform = machine.GetComponent<Button>();
                Hotspot(center, "npc_lefei", 374, 238, 633, 534, 222, 204, () =>
                {
                    if (prologueDirector != null && prologueDirector.TryHandleLeFeiClick()) return;
                    string line = flow.ActiveSave?.PrologueStep switch
                    {
                        PrologueStep.HospitalHeal => "主宠体力耗尽啦！先去隔壁【精灵医院】找乐乐或魔术之泉免费恢复体力吧！",
                        PrologueStep.ItemshopClaimBalls => "去商业街的【道具店】找林林奇领5颗新生初级精灵球，再去清涧森林抓小土猪吧！",
                        PrologueStep.CatchPigAndArrange => "快去【风铃路口】抓一只肉盾小土猪，然后在底栏【战术】里把小土猪放到主宠身前，摆好阵型就来找我再战！",
                        _ => "欢迎回到精灵中心！想提升精灵实力的话，可以试试旁边发光的【天赋改造阵】，或者点右侧的【精灵图鉴】查看伙伴资料哦～"
                    };
                    var lines = new List<OfficialDialogueLine>
                    {
                        new() { Speaker = "乐飞", Npc = 4, Text = line }
                    };
                    questPanel.ShowExternalDialogue(lines, null, null, null, 1);
                });
                Hotspot(center, "pokedex", 1574, 390, 1850, 616, 1573, 280, () => hud.OpenPetDictionary());
            }

            var arena = stage.Find("AresHallInteractLayer");
            if (arena != null)
            {
                arena.Find("OpenChallenge")?.gameObject.SetActive(false);
                Hotspot(arena, "ares", 704, 40, 1216, 480, 821, 366, () =>
                    classicPopup.ShowConfirm("经典五王挑战已独立迁移至【五王圣殿 → 阿修塔】！\n是否立刻前往【五王圣殿】？",
                        () => TryNavigateToMap("wuwangsquare")));
            }

            windbellLayer = CollectionAssetStore.Node(stage, "WindbellHotspots", 0, 0, 1920, 1120);
            windbellLayer.SetAsFirstSibling();
            windbellLayer.gameObject.SetActive(CurrentMapId == "windbellcrossing");
            questPanel.Store.PlaceHitbox(windbellLayer, "miqilin", 1179, 163, 203, 231, miqiPanel.Open);

            practiceBook = questPanel.Store.PlaceHitbox(stage, "showMv", 1640, 666, 231, 198, () =>
            {
                string video = Path.Combine(GameFlowManager.ResolveExternalBasePackDir(), "maps/fx/practiceroom/capture.mp4");
                if (File.Exists(video))
                    questPanel.PlaySceneMovie("practiceroom_capture", video, new Rect(1750, 44, 104, 104));
            });
            practiceBook.transform.SetAsFirstSibling();
            practiceBook.gameObject.SetActive(CurrentMapId == "practiceroom");

            axiuTowerLayer = CollectionAssetStore.Node(stage, "AxiuTowerHotspots", 0, 0, 1920, 1120);
            axiuTowerLayer.SetAsFirstSibling();
            axiuTowerLayer.gameObject.SetActive(CurrentMapId == "axiutower");
            // Share one sign between the slanted mcChaXiuer arrow and the door below it.
            Hotspot(axiuTowerLayer, "xiuer_test", 478, 167, 1160, 577, 1180, 230,
                () => OpenBossChallenge("xiuertest"),
                p => p.x >= 282 || Mathf.Abs(p.y - 52 - p.x * .268f) <= 66);
            var gift = Hotspot(axiuTowerLayer, "axiu_get", 1332, 620, 1550, 813, 1290, 470,
                () => OpenBossChallenge("axiuget"));
            maps?.BindSceneButton("axiu_get", gift);

            templeOfLifeLayer = CollectionAssetStore.Node(stage, "TempleOfLifeHotspots", 0, 0, 1920, 1120);
            templeOfLifeLayer.SetAsFirstSibling();
            templeOfLifeLayer.gameObject.SetActive(CurrentMapId == "templeoflife");
            Hotspot(templeOfLifeLayer, "arui_get", 340, 270, 530, 520, 300, 175, aruiPrevolvePanel.Open);
            Hotspot(templeOfLifeLayer, "arui_evolve", 620, 60, 1190, 445, 1195, 145, lifeKingPanel.Open);

            diShiTianLayer = CollectionAssetStore.Node(stage, "DiShiTianHotspots", 0, 0, 1920, 1120);
            diShiTianLayer.SetAsFirstSibling();
            diShiTianLayer.gameObject.SetActive(CurrentMapId == "dishitianjinhua");
            // Match the Flash SceneIcon bounds, excluding the animated glow and shadow.
            Hotspot(diShiTianLayer, "xiaotian_get", 432, 451, 828, 669, 490, 342, getFiveKingsPanel.Open);
            Hotspot(diShiTianLayer, "dishitian_evolve", 935, 39, 1515, 639, 1420, 170, diShiTianPanel.Open);

            yanSpaceLayer = CollectionAssetStore.Node(stage, "YanSpaceHotspots", 0, 0, 1920, 1120);
            yanSpaceLayer.SetAsFirstSibling();
            yanSpaceLayer.gameObject.SetActive(CurrentMapId == "yanspace");
            // The title and the four labels are already part of the Flash scene.
            questPanel.Store.PlaceHitbox(yanSpaceLayer, "xiaoyan_get", 171, 181, 306, 303, getXiaoYanPanel.Open);
            Hotspot(yanSpaceLayer, "longyan_evolve", 1112, 0, 1520, 553, 1072, 568, xiaoYanEvolvePanel.Open);
            void Stone(string name, int index, int x, int y, int w, int h) =>
                questPanel.Store.PlaceHitbox(yanSpaceLayer, name, x, y, w, h, () => xiaoYanEvolvePanel.OpenFromStone(index));
            Stone("spFirst", 0, 816, 298, 236, 197);
            Stone("spSecond", 1, 1596, 312, 204, 212);
            Stone("spThird", 2, 900, 103, 212, 195);
            Stone("spFourth", 3, 1520, 125, 194, 162);

            annealPlatformLayer = CollectionAssetStore.Node(stage, "AnnealPlatformHotspots", 0, 0, 1920, 1120);
            annealPlatformLayer.SetAsFirstSibling();
            annealPlatformLayer.gameObject.SetActive(CurrentMapId == "annealplatform");
            Hotspot(annealPlatformLayer, "xiaonuo_get", 1383, 687, 1603, 979, 1342, 577, xiaoNuoGetPanel.Open);
            Hotspot(annealPlatformLayer, "nuoya_training", 762, 10, 1122, 415, 1132, 120, nuoyaTrainingPanel.Open);

            xingTreeLayer = CollectionAssetStore.Node(stage, "XingShenJieJinDiHotspots", 0, 0, 1920, 1120);
            xingTreeLayer.SetAsFirstSibling();
            xingTreeLayer.gameObject.SetActive(CurrentMapId == "xingshenjiejindi");
            // SceneItem already carries the full 不死星获得 title throughout its loop.
            questPanel.Store.PlaceHitbox(xingTreeLayer, "littlestrong", 410, 114, 250, 273, littleStrongPanel.Open);

            hospital = CollectionAssetStore.Node(stage, "HospitalHotspots", 0, 0, 1920, 1120);
            hospital.SetAsFirstSibling();
            hospital.gameObject.SetActive(CurrentMapId == "pet_hospital");
            Hotspot(hospital, "heal", 920, 220, 1480, 580, 1061, 125, hud.OnHospitalHealClicked);
            Hotspot(hospital, "pokedex", 1546, 252, 1713, 402, 1490, 142, () => hud.OpenPetDictionary());
            Hotspot(hospital, "hatcher", 416, 229, 708, 500, 438, 119,
                HatchEgg);
            Hotspot(hospital, "npc_lele", 1518, 662, 1682, 902, 1660, 558, () =>
            {
                flow.HealAllBagPetsFreeAndSave();
                hud.HospitalMessage("乐乐：欢迎来到精灵医院！已经帮你把背包里的精灵都治好啦～");
            });

            itemshop = CollectionAssetStore.Node(stage, "ItemShopHotspots", 0, 0, 1920, 1120);
            itemshop.SetAsFirstSibling();
            itemshop.gameObject.SetActive(CurrentMapId == "itemshop");
            // Unified WorldHoverSignTrigger matching DingDing / LeLe / LeFei standard.
            Hotspot(itemshop, "npc_linlinqi", 931, 214, 1103, 434, 1017, 175, () =>
            {
                if (prologueDirector != null && prologueDirector.TryHandleLinLinQiClick())
                    return;

                if (TrainerPhase == TrainerStep.Shop) { TrainerShop(); return; }
                bool alreadyClaimed = flow.ActiveSave.ClaimedRewardFlags.Contains(ItemShopService.PrologueNoviceBallsFlag);
                int balls = flow.ActiveSave.GetItemCount("ball_1");
                string line = alreadyClaimed
                    ? $"欢迎光临道具店！你当前拥有{balls}颗初级精灵球，点击左侧的【精灵球商店】机器可以购买更多精灵球与经验果哦～"
                    : "欢迎来到道具店！这5颗初级精灵球是送给奥奇学院新生的见面礼，收下后快去清涧森林试试吧！";
                var lines = new List<OfficialDialogueLine>
                {
                    new() { Speaker = "林林奇", Npc = 2, Text = line }
                };
                questPanel.ShowExternalDialogue(lines, () =>
                {
                    if (!alreadyClaimed) flow.ClaimPrologueNoviceBalls();
                }, null, null, 14);
            });
            // Official btnBuyBall capsule machine on the left (exact 2x stage bbox 354,250..663,569).
            Hotspot(itemshop, "itemshop", 354, 250, 663, 569, 458, 198, OpenItemShop);
        }

        // Stage bounds of the outer disc are (458,330)..(1012,536).
        // Include the suspended cube and rings, reserving LeFei's entire left-hand hitbox.
        static bool TalentHit(Vector2 p)
        {
            if (p.x <= 175 && p.y >= 174) return false;
            float x = (p.x - 277) / 277;
            float y = (p.y - 369) / 103;
            return x*x + y*y <= 1 || (p.y <= 332 && Mathf.Abs(p.x - 277) <= (p.y < 142 ? 138 : 226));
        }

        WorldHoverSignTrigger Hotspot(Transform parent, string key, int left, int top, int right, int bottom,
            int signX, int signY, Action click, Func<Vector2, bool> filter = null)
        {
            var button = questPanel.Store.PlaceHitbox(parent, key, left, top, right-left, bottom-top, click);
            return MountSign((RectTransform)button.transform, key, signX, signY, filter);
        }

        void BindNpcSign(int id, RectTransform button)
        {
            if (id == 7) MountSign(button, "npc_dingding", 1480, 425).ResumeIntro(mapEnteredAt);
            if (id == 21) MountSign(button, "npc_longdi", 1440, 256).ResumeIntro(mapEnteredAt);
        }

        WorldHoverSignTrigger MountSign(RectTransform area, string key, int x, int y, Func<Vector2, bool> filter = null)
        {
            // PetAssetCache owns the textures, but LoadExternalSprite decodes on every call.
            if (!signs.TryGetValue(key, out var art))
            {
                string path = $"maps/signs/sign_{key}";
                art = (signCache.LoadExternalSprite(path + "_label.png"),
                    signCache.LoadExternalSprite(path + "_icon.png"));
                signs.Add(key, art);
            }
            float width = art.label != null ? art.label.rect.width / 2 + 114 : 218;
            var offset = new Vector2(x, -y) - area.anchoredPosition;
            var trigger = area.gameObject.AddComponent<WorldHoverSignTrigger>();
            trigger.Configure(art.label, art.icon, width, offset, filter);
            return trigger;
        }
    }
}
