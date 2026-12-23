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
    public sealed class WorldLoopHost : MonoBehaviour, IQuestSceneStageHost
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
        readonly Dictionary<string, GameObject> mapNpcNameplates = new();
        bool questWasOpen;
        PetCollectionPanelController dictPanel;
        WildCapturePanelController wildPanel;
        PetChallengePanelController challengePanel;
        CollectionAssetStore store;
        string defaultHabitatId;

        public bool QuestOpen => questPanel != null && questPanel.HasActiveOverlay;
        public bool DictionaryOpen => dictPanel != null && dictPanel.IsOpen;
        public bool HasAnyOpenOverlay => QuestOpen || DictionaryOpen
            || (wildPanel != null && wildPanel.IsOpen) || (challengePanel != null && challengePanel.IsOpen);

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
            npcLayer = new WorldQuestNpcLayer(stageRoot, npcCatalog, questPanel, hud.RefreshMovementLock);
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
            dictPanel.Bind(stageRoot, store, colCat, save);
            wildPanel.Bind(stageRoot, store, colCat, wildCat, save, HandleSaveChanged);
            challengePanel.Bind(stageRoot, store, chalCat, bossLayout, save, HandleSaveChanged);
            dictPanel.OnGoToWildHabitat += OpenWildCapture;
            dictPanel.OnGoToChallenge += OpenBossChallenge;
            wildPanel.OnReturnToDictionary += () => OpenDictionary();
            challengePanel.OnReturnToDictionary += () => OpenDictionary();
            dictPanel.OnClosed += hud.RefreshMovementLock;
            wildPanel.OnClosed += hud.RefreshMovementLock;
            challengePanel.OnClosed += hud.RefreshMovementLock;
            flow.OnSaveUpdated += HandleExternalSaveUpdated;
            BuildHud(stageRoot, cache);
            RefreshMapNameplates();

            var route = flow.ConsumePendingReturnRoute();
            if (route == null) return;
            if (route.ReturnToPanel == "wild") OpenWildCapture(route.WildHabitatId);
            else if (route.ReturnToPanel == "challenge") OpenBossChallenge(route.ChallengeTopicId);
            else if (route.ReturnToPanel == "quest")
            {
                questPanel.ResumeAfterBattle(route.QuestId, route.QuestAction, flow.LastBattleResult?.Victory == true, route.QuestInWorldLoop);
                return;
            }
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
            RefreshWorldNpcs();
            RefreshMapNameplates();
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
            hud.RefreshMovementLock();
        }

        void Update()
        {
            npcLayer?.Tick();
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
            npcLayer?.Dispose();
            store?.Dispose();
        }

        public bool HandleEscape()
        {
            if (questPanel != null && questPanel.HandleEscape()) return true;
            if (wildPanel != null && wildPanel.IsOpen) wildPanel.Close();
            else if (challengePanel != null && challengePanel.IsOpen) challengePanel.Close();
            else if (DictionaryOpen) dictPanel.Close();
            else return false;
            return true;
        }

        public bool CloseAll()
        {
            if (!HasAnyOpenOverlay) return false;
            if (QuestOpen) questPanel.CloseAll();
            if (DictionaryOpen) dictPanel.Close();
            if (wildPanel.IsOpen) wildPanel.Close();
            if (challengePanel.IsOpen) challengePanel.Close();
            return true;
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

        public void OpenBossChallenge(string topicId = null)
        {
            if (DictionaryOpen) dictPanel.Close();
            if (wildPanel.IsOpen) wildPanel.Close();
            challengePanel.OpenTopic(topicId);
            hud.RefreshMovementLock();
        }

        void BuildHud(RectTransform stage, PetAssetCache cache)
        {
            if (cache == null) cache = hud.gameObject.AddComponent<PetAssetCache>();
            var overlay = stage.Find("OfficialWorldMapOverlay");
            var story = CollectionAssetStore.Node(stage, "StoryJourney", 1677, 20, 219, 114);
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
            var pet = stage.Find("OfficialControlBar/CB_btn_pet") as RectTransform;
            if (pet != null)
                pet.gameObject.AddComponent<PetDockMenu>().Bind(pet, cache, cnFont, hud);

            var plates = CollectionAssetStore.Node(stage, "MapNpcNameplates", 0, 0, 1920, 1120);
            if (overlay != null) plates.SetSiblingIndex(overlay.GetSiblingIndex());
            mapNpcNameplates["aoqi_square"] = BuildNpcNameplate(plates, cache,
                "DingDingNameplate", "maps/square_dingding_nameplate.png", 1400f, 680f);
            mapNpcNameplates["pet_hospital"] = BuildNpcNameplate(plates, cache,
                "LeLeNameplate", "maps/hospital_lele_nameplate.png", 1600f, 902f);
            mapNpcNameplates["pet_center"] = BuildNpcNameplate(plates, cache,
                "LeFeiNameplate", "maps/center_lefei_nameplate.png", 504f, 534f);

            var hall = stage.Find("StarGodHallInteractLayer");
            if (hall == null) return;
            // Older WorldScene instances still contain both prototype panels.
            hall.Find("OpenHunt")?.gameObject.SetActive(false);
            hall.Find("Nameplate")?.gameObject.SetActive(false);
            var altar = hall.Find("AltarHotspot") as RectTransform;
            if (altar != null) altar.gameObject.AddComponent<StarAltarHint>().Configure(altar);
            BuildNpcNameplate(hall, cache, "LongDiNameplate", "maps/stargod_longdi_nameplate.png", 1320f, 510f);
        }

        void RefreshMapNameplates()
        {
            foreach (var plate in mapNpcNameplates)
                plate.Value.SetActive(CurrentMapId == plate.Key);
        }

        static GameObject BuildNpcNameplate(Transform parent, PetAssetCache cache, string nodeName,
            string assetPath, float anchorX, float anchorY)
        {
            var existing = parent.Find(nodeName);
            if (existing != null) return existing.gameObject;
            const float plateW = 146f, plateH = 42f;
            // Nameplates sit seven HD stage pixels below the official NpcConfig anchor.
            var rt = CollectionAssetStore.Node(parent, nodeName,
                anchorX - plateW * 0.5f, anchorY + 7f, plateW, plateH);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = cache.LoadExternalSprite(assetPath, null);
            img.enabled = img.sprite != null;
            img.preserveAspect = true;
            img.color = Color.white;
            img.raycastTarget = false;
            return rt.gameObject;
        }
    }
}
