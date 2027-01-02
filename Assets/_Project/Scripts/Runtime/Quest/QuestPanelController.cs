using System;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Quest
{
    /// <summary>
    /// 1:1 Official TaskPanelV2 controller driven strictly by official-main-quests.json
    /// and quest-ui-1to1-layout.json (zero hand-drawn UI chrome).
    /// Organized into 01_Frame_Static / 02_Core_Classic / 03_Modern_Optional hierarchy groups.
    /// </summary>
    public sealed partial class QuestPanelController : MonoBehaviour
    {
        [Header("Serialized Configs & Pre-Bound Official Sprites")]
        [SerializeField] TextAsset officialQuestsJson;
        [SerializeField] TextAsset layoutJson;
        [SerializeField] QuestBoundSprite[] boundSprites;

        public OfficialQuestCatalog Catalog { get; private set; }
        public bool IsOpen => panelRoot != null && panelRoot.gameObject.activeSelf;
        public event Action OnClosed;
        public bool ExternalEscapeHandled { get; set; }
        public bool HasActiveOverlay => IsOpen || (moviePlayer != null && moviePlayer.IsPlaying)
            || (talkView != null && talkView.IsOpen) || (rewardPopup != null && rewardPopup.IsOpen);
        bool closing;
        internal QuestAssetStore Store => store;

        QuestAssetStore store;
        PlayerSaveProfile activeSave;
        Func<IReadOnlyList<RewardEntry>, string, RewardGrantResult> rewardGranter;
        Action onSaveChanged;
        IWorldQuestHost worldHost;

        RectTransform stageRoot;
        RectTransform panelRoot;
        RectTransform overviewRoot;
        RectTransform overviewStatic;
        RectTransform overviewCore;
        RectTransform overviewOptional;
        RectTransform regionRoot;
        RectTransform regionStatic;
        RectTransform regionCore;
        RectTransform regionOptional;
        RectTransform hoverTooltip;
        Text hoverTitle, hoverBody;

        QuestMoviePlayer moviePlayer;
        QuestTalkView talkView;
        QuestRewardPopupView rewardPopup;

        readonly HashSet<string> collapsedChapters = new(StringComparer.Ordinal);
        ScrollRect regionScrollRect;
        RectTransform activeGuideMarker;
        float savedMenuScrollY;
        bool pendingScrollToSelected;
        int currentPage = 1;
        int hoveredRegionId;
        OfficialRegionDef currentRegion;
        int selectedQuestId;
        bool initialized;

        public void ConfigureAssets(TextAsset questsAsset, TextAsset layoutAsset, QuestBoundSprite[] sprites)
        {
            officialQuestsJson = questsAsset;
            layoutJson = layoutAsset;
            boundSprites = sprites;
        }

        public void BindSession(
            Transform stageParent,
            PlayerSaveProfile save,
            IWorldQuestHost host = null,
            Func<IReadOnlyList<RewardEntry>, string, RewardGrantResult> grantRewards = null,
            Action saveChanged = null)
        {
            stageRoot = (RectTransform)stageParent;
            activeSave = save;
            worldHost = host;
            rewardGranter = grantRewards;
            onSaveChanged = saveChanged;
            EnsureBound();
        }

        public void BindWorldHost(IWorldQuestHost host, Action saveChanged = null)
        {
            worldHost = host;
            if (saveChanged != null) onSaveChanged = saveChanged;
        }

        void Awake()
        {
            if (stageRoot != null && activeSave != null) EnsureBound();
        }

        void OnDestroy()
        {
            moviePlayer?.Dispose();
            store?.Dispose();
        }

        void EnsureBound()
        {
            if (initialized) return;
            initialized = true;

            string questsText = officialQuestsJson != null
                ? officialQuestsJson.text
                : System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "_Project", "Configs", "official-main-quests.json"));
            string layoutText = layoutJson != null
                ? layoutJson.text
                : System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "_Project", "Configs", "quest-ui-1to1-layout.json"));

            Catalog = QuestService.ParseCatalog(questsText);
            QuestStory.LimitEra(Catalog, 470);
            store = new QuestAssetStore(QuestService.ParseLayout(layoutText), boundSprites);

            panelRoot = QuestAssetStore.Node(stageRoot, "OfficialTaskPanelV2", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            store.PlaceDimmer(panelRoot, "BackdropDimmer", new Color(0, 0, 0, 0.54f), true);

            overviewRoot = QuestAssetStore.Node(panelRoot, "AdventureOverview", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            overviewStatic = QuestAssetStore.Node(overviewRoot, "01_Frame_Static", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            overviewCore = QuestAssetStore.Node(overviewRoot, "02_Core_Classic", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            overviewOptional = QuestAssetStore.Node(overviewRoot, "03_Modern_Optional", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);

            regionRoot = QuestAssetStore.Node(panelRoot, "RegionDetail", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            regionStatic = QuestAssetStore.Node(regionRoot, "01_Frame_Static", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            regionCore = QuestAssetStore.Node(regionRoot, "02_Core_Classic", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            regionOptional = QuestAssetStore.Node(regionRoot, "03_Modern_Optional", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            regionRoot.gameObject.SetActive(false);

            BuildHoverTooltip(panelRoot);

            moviePlayer = new QuestMoviePlayer(stageRoot, store);
            talkView = new QuestTalkView(stageRoot, store, moviePlayer, panelRoot.gameObject.AddComponent<CanvasGroup>());
            rewardPopup = new QuestRewardPopupView(stageRoot, store);

            panelRoot.gameObject.SetActive(false);
        }

        void BuildHoverTooltip(Transform parent)
        {
            hoverTooltip = QuestAssetStore.Node(parent, "RegionHoverTooltip", 0, 0, 360, 118);
            var backing = QuestAssetStore.Node(hoverTooltip, "Backing", 4, 4, 352, 110).gameObject.AddComponent<Image>();
            backing.color = new Color32(8, 22, 42, 232);
            backing.raycastTarget = false;
            var frame = store.PlaceSpriteAt(hoverTooltip, "tooltip", 0, 0, 360, 118, false, false);
            if (frame != null) frame.type = Image.Type.Sliced;
            hoverTitle = store.Label(hoverTooltip, "", 16, 10, 328, 34, 22, QuestAssetStore.Hex(0xffde85), TextAnchor.MiddleLeft, true);
            hoverBody = store.Label(hoverTooltip, "", 16, 46, 328, 60, 20, Color.white, TextAnchor.UpperLeft, false);
            hoverTooltip.gameObject.SetActive(false);
        }

        void ShowRegionTooltip(OfficialRegionDef region, RegionQuestStats stats, MainQuestRecommendation rec, float anchorX, float anchorY)
        {
            if (hoverTooltip == null || region == null) return;
            hoveredRegionId = region.Id;
            hoverTitle.text = $"{region.Name}  {stats.Completed}/{stats.Total}（{stats.Percent}%）";
            hoverBody.text = rec.HasTarget && rec.Region.Id == region.Id
                ? $"当前主线：《{rec.Quest.Name}》\n点击进入片区剧情"
                : "点击进入片区剧情";

            float w = hoverTooltip.sizeDelta.x;
            float h = hoverTooltip.sizeDelta.y;
            float tx = Mathf.Clamp(anchorX - w * 0.5f, 110f, QuestAssetStore.StageWidth - w - 110f);
            float ty = anchorY - h - 18f;
            if (ty < 86f) ty = anchorY + 64f;
            ty = Mathf.Clamp(ty, 86f, 940f - h);
            hoverTooltip.anchoredPosition = new Vector2(tx, -ty);
            hoverTooltip.SetAsLastSibling();
            hoverTooltip.gameObject.SetActive(true);
        }

        void HideHoverTooltip(int regionId = 0)
        {
            if (regionId != 0 && hoveredRegionId != regionId) return;
            hoveredRegionId = 0;
            if (hoverTooltip != null) hoverTooltip.gameObject.SetActive(false);
        }

        public void OpenTaskUi()
        {
            EnsureBound();
            if (activeSave == null) return;
            worldHost?.SetMovementLocked(true);

            // First time entering Task UI: auto-play official 「五王守护世界」 movie (taskpanel_mv_head)!
            if (!QuestService.HasSeenIntroMovie(activeSave))
            {
                PlayHeadMovie(firstTime: true);
                return;
            }
            ShowOverview();
        }

        public void PlayHeadMovie(bool firstTime = false)
        {
            EnsureBound();
            hoverTooltip.gameObject.SetActive(false);
            string key = QuestService.IsHeadStoryCompleted(activeSave, Catalog)
                ? "taskpanel_mv_headdone"
                : "taskpanel_mv_head";
            if (!store.HasMovie(key)) key = "taskpanel_mv_head";

            moviePlayer.Play(key, "skipHead", () =>
            {
                if (closing) return;
                if (firstTime)
                {
                    QuestService.MarkIntroMovieSeen(activeSave);
                    onSaveChanged?.Invoke();
                }
                ShowOverview();
            });
        }

        public void ShowOverview()
        {
            EnsureBound();
            hoverTooltip.gameObject.SetActive(false);
            currentRegion = null;
            sidePanelOpen = false;
            panelRoot.SetAsLastSibling();
            panelRoot.gameObject.SetActive(true);
            regionRoot.gameObject.SetActive(false);
            if (sideRoot != null) sideRoot.gameObject.SetActive(false);
            overviewRoot.gameObject.SetActive(true);
            RebuildOverview();
        }

        public void OpenRegion(int regionId, int focusQuestId = 0)
        {
            var region = Catalog.Regions.Find(r => r.Id == regionId);
            if (region == null) return;
            hoverTooltip.gameObject.SetActive(false);
            sidePanelOpen = false;
            if (sideRoot != null) sideRoot.gameObject.SetActive(false);
            currentRegion = region;
            savedMenuScrollY = 0f;
            regionScrollRect = null;
            selectedQuestId = focusQuestId > 0 ? focusQuestId : PickDefaultQuest(region);
            EnsureQuestChapterExpanded(region, selectedQuestId);
            pendingScrollToSelected = focusQuestId > 0;
            regionRoot.gameObject.SetActive(true);
            regionRoot.SetAsLastSibling();
            RebuildRegionPanel();
        }

        void EnsureQuestChapterExpanded(OfficialRegionDef region, int questId)
        {
            foreach (var scene in region.Scenes)
                foreach (var chapter in scene.Chapters)
                    if (chapter.QuestIds.Contains(questId))
                        collapsedChapters.Remove($"{region.Id}:{scene.Name}:{chapter.Name}");
        }

        public void CloseAll()
        {
            bool wasOpen = HasActiveOverlay;
            // Finish callbacks normally advance the story. Dismissing the entire UI cancels it.
            closing = true;
            if (moviePlayer != null && moviePlayer.IsPlaying) moviePlayer.Finish();
            if (talkView != null && talkView.IsOpen) talkView.Cancel();
            if (rewardPopup != null && rewardPopup.IsOpen) rewardPopup.Close();
            closing = false;
            currentRegion = null;
            sidePanelOpen = false;
            hoverTooltip?.gameObject.SetActive(false);
            if (panelRoot != null) panelRoot.gameObject.SetActive(false);
            if (regionRoot != null) regionRoot.gameObject.SetActive(false);
            if (sideRoot != null) sideRoot.gameObject.SetActive(false);
            worldHost?.SetMovementLocked(false);
            if (wasOpen) OnClosed?.Invoke();
        }

        public void UpdateSave(PlayerSaveProfile save)
        {
            activeSave = save;
            if (IsOpen)
            {
                if (sidePanelOpen) RebuildSideQuestPanel();
                else if (currentRegion != null) RebuildRegionPanel();
                else RebuildOverview();
            }
        }

        void Update()
        {
            if (!initialized) return;
            float dt = Time.unscaledDeltaTime;
            moviePlayer.Tick(dt);
            talkView.Tick(dt);
            rewardPopup.Tick(dt);

            if (activeGuideMarker != null && overviewRoot != null && overviewRoot.gameObject.activeInHierarchy)
            {
                float s = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 4.5f);
                activeGuideMarker.localScale = new Vector3(s, s, 1f);
            }

            if (Input.GetKeyDown(KeyCode.Space))
            {
                if (talkView.IsOpen) talkView.Advance();
            }
            if (!ExternalEscapeHandled && Input.GetKeyDown(KeyCode.Escape)) HandleEscape();
        }

        internal bool MoviePlaying => moviePlayer?.IsPlaying == true;

        internal void PlaySceneMovie(string name, string path, Rect? closeRect = null, Action finished = null)
        {
            if (HasActiveOverlay) return;
            moviePlayer.Play(name, closeRect.HasValue ? null : "skipHead", () =>
            {
                worldHost?.SetMovementLocked(false);
                if (!closing) finished?.Invoke();
            }, path, closeRect);
            worldHost?.SetMovementLocked(MoviePlaying);
        }

        internal void ShowExternalDialogue(IReadOnlyList<OfficialDialogueLine> lines, Action finished,
            Action cancelled = null, Action<int> select = null, int expression = 1)
        {
            if (talkView == null || lines == null || lines.Count == 0) { finished?.Invoke(); return; }
            talkView.Open(lines, finished, cancelled ?? finished, select, icon: expression);
        }

        public bool HandleEscape()
        {
            if (!initialized) return false;
            if (moviePlayer != null && moviePlayer.IsPlaying) { moviePlayer.Finish(); return true; }
            if (rewardPopup != null && rewardPopup.IsOpen) { rewardPopup.Close(); return true; }
            if (talkView != null && talkView.IsOpen) { talkView.Cancel(); return true; }
            if (sidePanelOpen) { ShowOverview(); return true; }
            if (currentRegion != null) { ShowOverview(); return true; }
            if (IsOpen) { CloseAll(); return true; }
            return false;
        }

        void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
                Destroy(t.GetChild(i).gameObject);
        }

        void RebuildOverview()
        {
            activeGuideMarker = null;
            ClearChildren(overviewStatic);
            ClearChildren(overviewCore);
            ClearChildren(overviewOptional);

            // 01_Frame_Static: exact 1:1 official TaskPanelV2 overview chrome layers
            // Official SWF z-order: bg -> decoration -> milestones -> mcAreas (hover glow) -> mcCompletedRates (labels)
            store.PlaceSprite(overviewStatic, "map_frame");
            store.PlaceSprite(overviewStatic, currentPage == 1 ? "bg_1" : "bg_2");
            store.PlaceSprite(overviewStatic, "map_decoration");
            store.PlaceSprite(overviewStatic, "map_milestones");
            var areaHoverLayer = QuestAssetStore.Node(overviewStatic, "AreaHoverLayer", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            store.PlaceSprite(overviewStatic, currentPage == 1 ? "labels_1" : "labels_2");

            // 02_Core_Classic: official controls, region hotspots, soft-guidance highlight, bottom mainline navigation bar
            var closeImg = store.PlaceSprite(overviewCore, "close", raycast: true);
            if (closeImg != null) store.BindClick(closeImg, CloseAll);

            AddSideQuestOverviewTabButton();
            var replayImg = store.PlaceSprite(overviewCore, "replay", raycast: true);
            if (replayImg != null) store.BindClick(replayImg, () => PlayHeadMovie(firstTime: false));

            var pageImg = store.PlaceSprite(overviewCore, currentPage == 1 ? "page_1" : "page_2", raycast: true);
            if (pageImg != null) store.BindClick(pageImg, () => { currentPage = currentPage == 1 ? 2 : 1; RebuildOverview(); });

            var rec = QuestService.GetRecommendedNextQuest(activeSave, Catalog);
            var allStats = QuestService.GetGlobalStats(activeSave, Catalog);

            // Bottom official golden bar -> Current Mainline Navigation Bar (all elements centered on y=1021)
            if (rec.HasTarget)
            {
                var badgeImg = store.PlaceSpriteAt(overviewCore, "map_phase_badge", 130, 978, 336, 86, false, false);
                if (badgeImg != null) badgeImg.type = Image.Type.Sliced;

                string phaseText = rec.IsHeadPhase
                    ? $"小五王主线  {rec.PhaseCompleted}/{rec.PhaseTotal}"
                    : $"主线进度  {rec.PhaseCompleted}/{rec.PhaseTotal}";
                store.Label(overviewCore, phaseText, 130, 978, 336, 86, 26, QuestAssetStore.Hex(0xfff5c0),
                    TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x4a2408));

                var navTargetHit = store.PlaceHitbox(overviewCore, "MainlineNavHit", 484, 986, 1044, 70,
                    () => OpenRegion(rec.Region.Id, rec.Quest.Id));
                var navLbl = store.Label(navTargetHit.transform, $"当前主线：【{rec.Region.Name}】{rec.Quest.Name}", 0, 0, 1044, 70, 32,
                    Color.white, TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x3a1c06));
                QuestAssetStore.BindHover(navTargetHit, hovered =>
                    navLbl.color = hovered ? QuestAssetStore.Hex(0xfff28c) : Color.white);

                string goSpriteKey = store.Has("tp310Go") ? "tp310Go" : "tp1080Go";
                var goBtnImg = store.PlaceSpriteAt(overviewCore, goSpriteKey, 1548, 984, 218, 74, true, true);
                if (goBtnImg != null) store.BindClick(goBtnImg, () => OpenRegion(rec.Region.Id, rec.Quest.Id));
            }
            else
            {
                store.Label(overviewCore, $"全部主线剧情已完成（{allStats.Completed}/{allStats.Total}），可自由选择任意片区回顾！",
                    160, 986, 1600, 70, 30, QuestAssetStore.Hex(0xfff5c0),
                    TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x4a2408));
            }

            // All official regions on current page:
            // Layer 1 (under labels): official btnArea Over glow sprites + island body hitboxes
            // Layer 2 (over labels): bitmap percentages + label card hitboxes + soft mainline guide marker
            var islandHitLayer = QuestAssetStore.Node(overviewCore, "IslandHitboxes", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            var labelHitLayer = QuestAssetStore.Node(overviewCore, "LabelHitboxes", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            var origin3 = store.Layout.RateOrigins.Find(r => r.Id == 3);
            foreach (var ro in store.Layout.RateOrigins)
            {
                if (ro.Page != currentPage) continue;
                var region = Catalog.Regions.Find(r => r.Id == ro.Id);
                if (region == null) continue;
                var stats = QuestService.GetRegionStats(activeSave, Catalog, ro.Id);
                float dx = ro.X - origin3.X;
                float dy = ro.Y - origin3.Y;
                store.RenderRegionRate(overviewCore, stats.Percent, dx, dy);

                int regionId = ro.Id;
                bool isMainlineRegion = rec.HasTarget && rec.Region.Id == regionId;
                Action openAction = () => OpenRegion(regionId, isMainlineRegion ? rec.Quest.Id : 0);

                // Official SWF btnArea Over glow sprite (exact 0.00px stage registration)
                string hoverKey = "area_hover_" + regionId;
                var hoverEntry = store.Entry(hoverKey);
                Image hoverGlowImg = hoverEntry != null ? store.PlaceSprite(areaHoverLayer, hoverKey) : null;
                if (hoverGlowImg != null) hoverGlowImg.gameObject.SetActive(false);

                bool islandHover = false;
                bool labelHover = false;
                float tipAnchorX = hoverEntry != null ? hoverEntry.X + hoverEntry.W * 0.5f : ro.X + 15f;
                float tipAnchorY = hoverEntry != null ? hoverEntry.Y : ro.Y - 96f;
                void UpdateRegionHover()
                {
                    bool active = islandHover || labelHover;
                    if (hoverGlowImg != null) hoverGlowImg.gameObject.SetActive(active);
                    if (active) ShowRegionTooltip(region, stats, rec, tipAnchorX, tipAnchorY);
                    else HideHoverTooltip(regionId);
                }

                // Island body hitbox (trimmed slightly inside glow halo to avoid overlapping neighbors)
                if (hoverEntry != null)
                {
                    float pad = 14f;
                    var islandBtn = store.PlaceHitbox(islandHitLayer, "IslandHit_" + regionId,
                        hoverEntry.X + pad, hoverEntry.Y + pad,
                        Mathf.Max(64f, hoverEntry.W - pad * 2f), Mathf.Max(64f, hoverEntry.H - pad * 2f),
                        openAction);
                    QuestAssetStore.BindHover(islandBtn, h => { islandHover = h; UpdateRegionHover(); });
                }

                // Nameplate hitbox (always on top of island hitboxes so clicking any nameplate is exact)
                var labelBtn = store.PlaceHitbox(labelHitLayer, "RegionHit_" + regionId,
                    ro.X - 74, ro.Y - 96, 178, 136, openAction);
                QuestAssetStore.BindHover(labelBtn, h => { labelHover = h; UpdateRegionHover(); });

                if (isMainlineRegion)
                {
                    var marker = QuestAssetStore.Node(overviewCore, "MainlineRegionMarker", ro.X - 42, ro.Y - 114, 146, 46);
                    marker.pivot = new Vector2(0.5f, 0.5f);
                    marker.anchoredPosition = new Vector2(ro.X + 31, -(ro.Y - 91));
                    store.PlaceSpriteAt(marker, "state_1", 0, 5, 52, 34, true, false);
                    store.Label(marker, "主线", 46, 2, 94, 40, 26, QuestAssetStore.Hex(0xfff266),
                        TextAnchor.MiddleLeft, true, QuestAssetStore.Hex(0x6b1800));
                    activeGuideMarker = marker;
                }
            }
        }

        void RebuildRegionPanel()
        {
            if (regionScrollRect != null && regionScrollRect.content != null)
                savedMenuScrollY = regionScrollRect.content.anchoredPosition.y;
            regionScrollRect = null;

            ClearChildren(regionStatic);
            ClearChildren(regionCore);
            ClearChildren(regionOptional);
            if (currentRegion == null) return;

            var stats = QuestService.GetRegionStats(activeSave, Catalog, currentRegion.Id);

            // 01_Frame_Static: official dimmed backdrop + region_frame + region_{id} emblem + progress track
            store.PlaceDimmer(regionStatic, "RegionBackdrop", new Color(0, 0, 0, 0.45f), true);
            store.PlaceSprite(regionStatic, "region_frame");
            store.PlaceSprite(regionStatic, "region_" + currentRegion.Id);
            store.PlaceSprite(regionStatic, "region_empty");

            if (stats.Completed > 0 && stats.Total > 0)
            {
                var rf = store.Entry("region_full");
                float ratio = Mathf.Clamp01((float)stats.Completed / stats.Total);
                var clip = QuestAssetStore.Node(regionStatic, "RegionFillClip", rf.X, rf.Y, rf.W * ratio, rf.H);
                clip.gameObject.AddComponent<RectMask2D>();
                store.PlaceSprite(clip, "region_full", -rf.X, -rf.Y);
            }

            store.PlaceSprite(regionStatic, "region_rate");
            var dg = store.Layout.Digits;
            store.RenderBitmapNumber(regionStatic, stats.Percent.ToString("D3"), dg.RegionX, dg.RegionY);
            // Official pure white #ffffff progress count
            store.Label(regionStatic, $"{stats.Completed}/{stats.Total}", 520, dg.ProgressY, 160, 36, 26, Color.white,
                TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x56390c));

            // 02_Core_Classic: close button, extended left scrollable menu, right poster
            var closeImg = store.PlaceSprite(regionCore, "region_close", raycast: true);
            if (closeImg != null) store.BindClick(closeImg, ShowOverview);

            BuildRegionScrollMenu();
            BuildSelectedQuestPoster();
        }

        void BuildRegionScrollMenu()
        {
            var m = store.Layout.Menu;
            var viewport = QuestAssetStore.Node(regionCore, "MenuViewport", m.X, m.Y, m.Width, m.Height);
            viewport.gameObject.AddComponent<RectMask2D>();
            var vpImg = viewport.gameObject.AddComponent<Image>();
            vpImg.color = Color.clear;
            vpImg.raycastTarget = true;

            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 48f;

            var content = QuestAssetStore.Node(viewport, "MenuContent", 0, 0, m.Width, m.Height);
            scroll.content = content;

            float y = 20f;
            float selectedRowY = -1f;
            foreach (var scene in currentRegion.Scenes)
            {
                store.PlaceSprite(content, "scene_2", 0f, y);
                if (store.Layout.SceneTitles.TryGetValue(scene.Name, out string titleKey) && store.Has(titleKey))
                    store.PlaceSprite(content, titleKey, 0f, y);
                else
                    store.Label(content, scene.Name, 100, y + 6, 324, 38, 27, QuestAssetStore.Hex(0x003567), TextAnchor.MiddleCenter, true);
                y += m.ChapterY;

                foreach (var chapter in scene.Chapters)
                {
                    string chKey = $"{currentRegion.Id}:{scene.Name}:{chapter.Name}";
                    bool collapsed = collapsedChapters.Contains(chKey);
                    var chImg = store.PlaceSprite(content, collapsed ? "chapter_1" : "chapter_2", 0f, y, raycast: true);
                    if (chImg != null)
                    {
                        string captured = chKey;
                        store.BindClick(chImg, () =>
                        {
                            if (!collapsedChapters.Add(captured)) collapsedChapters.Remove(captured);
                            RebuildRegionPanel();
                        });
                    }
                    store.Label(content, chapter.Name, m.TextX, y + 10, 320, 40, 24, QuestAssetStore.Hex(0x123c51), TextAnchor.MiddleLeft);
                    y += m.RowY;

                    if (collapsed) continue;

                    foreach (int qid in chapter.QuestIds)
                    {
                        var quest = Catalog.Quests.Find(q => q.Id == qid);
                        if (quest == null) continue;
                        var status = QuestService.GetQuestStatus(activeSave, Catalog, qid);
                        bool isSel = qid == selectedQuestId;
                        bool isLocked = status == QuestStatus.Locked;
                        if (isSel) selectedRowY = y;

                        var rowImg = store.PlaceSprite(content, isSel ? "row_2" : "row_1", 0f, y, raycast: true);
                        int capturedId = qid;
                        if (rowImg != null)
                        {
                            if (isLocked && !isSel) rowImg.color = new Color(0.84f, 0.87f, 0.92f, 0.82f);
                            store.BindClick(rowImg, () => { selectedQuestId = capturedId; RebuildRegionPanel(); });
                        }

                        // Official quest list icon (54px height)
                        string iconKey = "icon" + qid;
                        if (store.Has(iconKey))
                        {
                            var ie = store.Entry(iconKey);
                            float iw = ie.H > 0 ? ie.W * (54f / ie.H) : 54f;
                            var iconImg = store.PlaceSpriteAt(content, iconKey, 100.5f - iw * 0.5f, y + 3.5f, iw, 54f, true, false);
                            if (iconImg != null && isLocked) iconImg.color = new Color(0.72f, 0.74f, 0.80f, 0.85f);
                        }

                        // Strict 294px horizontal clip box matching Edit 715 bounds
                        var titleClip = QuestAssetStore.Node(content, "TitleClip_" + qid, m.TextX, y + 10, 294, 42);
                        titleClip.gameObject.AddComponent<RectMask2D>();
                        var tLbl = store.Label(titleClip, quest.Name, 0, 0, 294, 42, 24,
                            isLocked ? QuestAssetStore.Hex(0x6e7d91) : QuestAssetStore.Hex(0x330099),
                            TextAnchor.MiddleLeft);
                        tLbl.horizontalOverflow = HorizontalWrapMode.Overflow;

                        if (status == QuestStatus.Completed)
                            store.PlaceSprite(content, "state_3", 0f, y);
                        else if (status == QuestStatus.Available && activeSave.MainQuest.StoryBookmarks?.ContainsKey(qid) == true)
                            store.Label(content, "\u7ee7\u7eed", 448, y + 10, 96, 40, 20, QuestAssetStore.Hex(0x155f43), TextAnchor.MiddleCenter, true);
                        else if (status == QuestStatus.Available)
                            store.PlaceSprite(content, "state_1", 0f, y);
                        else
                            store.Label(content, "未解锁", 448, y + 10, 96, 40, 20, QuestAssetStore.Hex(0x7b8794), TextAnchor.MiddleCenter);
                        y += m.RowStep;
                    }
                    y += m.ChapterGap;
                }
            }

            content.sizeDelta = new Vector2(m.Width, Mathf.Max(m.Height, y + 12f));
            float maxScrollY = Mathf.Max(0f, content.sizeDelta.y - m.Height);
            if (pendingScrollToSelected && selectedRowY >= 0f)
                savedMenuScrollY = selectedRowY - m.Height * 0.38f;
            pendingScrollToSelected = false;
            savedMenuScrollY = Mathf.Clamp(savedMenuScrollY, 0f, maxScrollY);
            content.anchoredPosition = new Vector2(0f, savedMenuScrollY);
            regionScrollRect = scroll;

            // Official 9-sliced scrollbar track + thumb stretched cleanly to match extended menu height
            var trackEntry = store.Entry("menu");
            var thumbEntry = store.Entry("menu_thumb");
            if (trackEntry != null && thumbEntry != null)
            {
                float extraH = Mathf.Max(0f, m.Height - 603f);
                var trackImg = store.PlaceSpriteAt(regionCore, "menu", trackEntry.X, trackEntry.Y, trackEntry.W, trackEntry.H + extraH, false, false);
                if (trackImg != null) trackImg.type = Image.Type.Sliced;

                float trackTop = trackEntry.Y + 37f;
                float trackBot = trackEntry.Y + trackEntry.H + extraH - 35f;
                float trackH = Mathf.Max(48f, trackBot - trackTop);
                float ratio = Mathf.Clamp01(m.Height / Mathf.Max(m.Height, content.sizeDelta.y));
                float thumbH = Mathf.Max(36f, trackH * ratio);
                float initialT = maxScrollY > 0.01f ? Mathf.Clamp01(savedMenuScrollY / maxScrollY) : 0f;
                var thumb = store.PlaceSpriteAt(regionCore, "menu_thumb", thumbEntry.X, trackTop + initialT * (trackH - thumbH), thumbEntry.W, thumbH, false, false);
                if (thumb != null)
                {
                    thumb.type = Image.Type.Sliced;
                    scroll.onValueChanged.AddListener(pos =>
                    {
                        float t = 1f - Mathf.Clamp01(pos.y);
                        thumb.rectTransform.anchoredPosition = new Vector2(thumbEntry.X, -(trackTop + t * (trackH - thumbH)));
                    });
                }
            }
        }

        void BuildSelectedQuestPoster()
        {
            var quest = Catalog.Quests.Find(q => q.Id == selectedQuestId);
            if (quest == null) return;
            var status = QuestService.GetQuestStatus(activeSave, Catalog, quest.Id);
            bool completed = status == QuestStatus.Completed;

            // 1. Companion official cosmic/scene bg<id> behind tp<id>Board (Visual QA Defect #1 fix!)
            string bgKey = "bg" + quest.Id;
            if (store.Has(bgKey)) store.PlaceSprite(regionCore, bgKey);

            // 2. Official poster board (prefer clean tp<id>Board, fallback to tp<id>; never show another quest's poster!)
            string boardKey = ResolvePosterBoardKey(quest, out string goKey);
            if (!string.IsNullOrEmpty(boardKey))
            {
                store.PlaceSprite(regionCore, boardKey);
                // Re-composite official starBlue + crisp outlined x1 on tp1080 (Visual QA Defect #2 fix!)
                if (boardKey.StartsWith("tp1080", StringComparison.Ordinal))
                {
                    store.PlaceSprite(regionCore, "starBlue");
                    store.Label(regionCore, "x1", 1260, 984, 74, 40, 28, Color.white,
                        TextAnchor.LowerRight, true, QuestAssetStore.Hex(0x162038));
                }
            }
            else
            {
                // Official bg1 backdrop + exact selected quest title & status (never displays a mismatched quest poster)
                store.PlaceSprite(regionCore, "bg1");
                store.Label(regionCore, quest.Name, 880, 220, 760, 76, 44, QuestAssetStore.Hex(0xfff0a0),
                    TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x4a2206));
                store.Label(regionCore, $"{currentRegion.Name} · 任务 #{quest.Id}\n（该任务官方海报资源尚未下载至本地 ExternalData，可直接点击右下角体验剧情流程）",
                    900, 340, 720, 120, 24, QuestAssetStore.Hex(0xf5e9cd),
                    TextAnchor.UpperCenter, false, QuestAssetStore.Hex(0x1b263b));
            }

            // 3. Official bottom-right action button: 「现在就去」 (Available) / 前置引导 (Locked) / 「已完成」 (Completed)
            var goEntry = store.Entry(goKey) ?? store.Entry("tp1080Go") ?? store.Entry("tp310Go");
            if (completed)
            {
                float dx = goEntry != null ? goEntry.X + goEntry.W * 0.5f - 960f : 570f;
                float dy = goEntry != null ? goEntry.Y + goEntry.H * 0.5f - 560f : 420f;
                var doneImg = store.PlaceSprite(regionCore, "completed_1", dx, dy, raycast: true);
                if (doneImg != null) store.BindClick(doneImg, () => StartQuestPlaythrough(quest, replayOnly: true));
            }
            else if (status == QuestStatus.Locked)
            {
                int blockerId = QuestService.GetBlockingPrerequisiteId(activeSave, Catalog, quest.Id);
                var blocker = Catalog.Quests.Find(q => q.Id == blockerId);
                var blockerRegion = blocker != null ? QuestService.FindRegionForQuest(Catalog, blocker.Id) : null;
                string hintText = blocker != null
                    ? $"需先完成前置剧情：《{blocker.Name}》（点击右下角按钮前往）"
                    : "需先完成前置主线剧情后解锁";
                store.Label(regionCore, hintText, 878, 868, 770, 54, 24, QuestAssetStore.Hex(0xffe082),
                    TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x3a1804));

                if (goEntry != null)
                {
                    var goImg = store.PlaceSprite(regionCore, goEntry.Key, raycast: true);
                    if (goImg != null)
                    {
                        goImg.color = new Color(0.76f, 0.78f, 0.84f, 0.95f);
                        if (blocker != null && blockerRegion != null)
                            store.BindClick(goImg, () => OpenRegion(blockerRegion.Id, blocker.Id));
                    }
                }
            }
            else if (goEntry != null)
            {
                var goImg = store.PlaceSprite(regionCore, goEntry.Key, raycast: true);
                if (goImg != null) store.BindClick(goImg, () => StartQuestPlaythrough(quest, replayOnly: false));
            }
        }

        string ResolvePosterBoardKey(OfficialQuestDef quest, out string goKey)
        {
            string posterBase = !string.IsNullOrEmpty(quest.Poster)
                ? quest.Poster.Substring(quest.Poster.LastIndexOf('/') + 1)
                : "tp" + quest.Id;
            goKey = posterBase + "Go";
            if (store.Has(posterBase + "Board")) return posterBase + "Board";
            if (store.Has(posterBase)) return posterBase;

            string idBase = "tp" + quest.Id;
            goKey = idBase + "Go";
            if (store.Has(idBase + "Board")) return idBase + "Board";
            if (store.Has(idBase)) return idBase;

            goKey = "tp310Go";
            return null;
        }

        RewardGrantResult Grant(IReadOnlyList<RewardEntry> entries, string claimFlagId)
        {
            if (rewardGranter != null) return rewardGranter(entries, claimFlagId);
            return RewardService.GrantRewards(activeSave, entries, claimFlagId: claimFlagId);
        }

        int PickDefaultQuest(OfficialRegionDef region)
        {
            var rec = QuestService.GetRecommendedNextQuest(activeSave, Catalog);
            if (rec.HasTarget && rec.Region.Id == region.Id) return rec.Quest.Id;

            var ids = QuestService.RegionQuestIds(region).ToList();
            foreach (int id in ids)
                if (QuestService.GetQuestStatus(activeSave, Catalog, id) == QuestStatus.Available && store.Has("tp" + id + "Board"))
                    return id;
            foreach (int id in ids)
                if (QuestService.GetQuestStatus(activeSave, Catalog, id) == QuestStatus.Available)
                    return id;
            return ids.Count > 0 ? ids[0] : 0;
        }

        void ShowHoverTip(string title, string body, float x, float y)
        {
            hoverTitle.text = title;
            hoverBody.text = body;
            hoverTooltip.anchoredPosition = new Vector2(Mathf.Clamp(x, 20f, 1570f), -Mathf.Clamp(y, 20f, 980f));
            hoverTooltip.SetAsLastSibling();
            hoverTooltip.gameObject.SetActive(true);
        }

        void HideHoverTip() => hoverTooltip.gameObject.SetActive(false);
    }
}
