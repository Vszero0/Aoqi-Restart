using System;
using System.Collections;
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
    public sealed class WorldLoopHost : MonoBehaviour, IWorldQuestHost
    {
        [SerializeField] TextAsset officialQuestsJson, questLayoutJson;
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
            BuildBar(stageRoot);

            var route = flow.ConsumePendingReturnRoute();
            if (route == null) return;
            if (route.ReturnToPanel == "wild") OpenWildCapture(route.WildHabitatId);
            else if (route.ReturnToPanel == "challenge") OpenBossChallenge(route.ChallengeTopicId);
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
        void MapChanged(WorldMapDef map) => OnMapEntered?.Invoke(map.Id);
        void IWorldQuestHost.SetMovementLocked(bool locked) => hud.RefreshMovementLock();

        public bool TryNavigateToMap(string mapId)
        {
            if (maps == null || !maps.LoadMap(mapId)) return false;
            questPanel.CloseAll();
            return true;
        }

        void HandleSaveChanged() => flow.SaveActive();

        void HandleExternalSaveUpdated(PlayerSaveProfile save)
        {
            questPanel.UpdateSave(save);
            dictPanel.UpdateSave(save);
            wildPanel.UpdateSave(save);
            challengePanel.UpdateSave(save);
            hud.RefreshMovementLock();
        }

        void OnDestroy()
        {
            if (flow != null) flow.OnSaveUpdated -= HandleExternalSaveUpdated;
            if (maps != null) maps.OnMapChanged -= MapChanged;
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

        void BuildBar(RectTransform stage)
        {
            var bar = CollectionAssetStore.Node(stage, "WorldLoopHudBar", 20, 18, 608, 52);
            var overlay = stage.Find("OfficialWorldMapOverlay");
            bar.SetSiblingIndex(overlay != null ? overlay.GetSiblingIndex() : 0);
            Pill("主线任务", 0, hud.OpenQuest);
            Pill("精灵图鉴", 154, () => hud.OpenPetDictionary());
            Pill("野外捕捉", 308, () => hud.OpenWildCapture());
            Pill("Boss挑战", 462, () => hud.OpenBossChallenge());

            void Pill(string title, int x, UnityEngine.Events.UnityAction click)
            {
                var node = CollectionAssetStore.Node(bar, title, x, 0, 146, 52);
                var image = node.gameObject.AddComponent<Image>();
                image.sprite = creamPillSprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 5f;
                var button = node.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.onClick.AddListener(click);
                var label = CollectionAssetStore.Node(node, "Label", 0, 0, 146, 52).gameObject.AddComponent<TextMeshProUGUI>();
                label.font = cnFont;
                label.fontSize = 22;
                label.fontStyle = FontStyles.Normal;
                label.alignment = TextAlignmentOptions.Center;
                label.color = new Color32(0x3A, 0x1F, 0x0A, 255);
                label.raycastTarget = false;
                label.text = title;
            }
        }
    }
}
