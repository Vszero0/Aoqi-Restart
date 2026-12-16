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
    public sealed class QuestPanelController : MonoBehaviour
    {
        [Header("Serialized Configs & Pre-Bound Official Sprites")]
        [SerializeField] TextAsset officialQuestsJson;
        [SerializeField] TextAsset layoutJson;
        [SerializeField] QuestBoundSprite[] boundSprites;

        public OfficialQuestCatalog Catalog { get; private set; }
        public bool IsOpen => panelRoot != null && panelRoot.gameObject.activeSelf;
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
        int currentPage = 1;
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
            talkView = new QuestTalkView(stageRoot, store, moviePlayer);
            rewardPopup = new QuestRewardPopupView(stageRoot, store);

            panelRoot.gameObject.SetActive(false);
        }

        void BuildHoverTooltip(Transform parent)
        {
            hoverTooltip = QuestAssetStore.Node(parent, "MilestoneHoverTooltip", 0, 0, 326, 114);
            var backing = QuestAssetStore.Node(hoverTooltip, "Backing", 4, 4, 318, 106).gameObject.AddComponent<Image>();
            backing.color = new Color32(8, 22, 42, 232);
            backing.raycastTarget = false;
            var frame = store.PlaceSpriteAt(hoverTooltip, "tooltip", 0, 0, 326, 114, false, false);
            if (frame != null) frame.type = Image.Type.Sliced;
            hoverTitle = store.Label(hoverTooltip, "", 16, 12, 294, 34, 22, QuestAssetStore.Hex(0xffde85), TextAnchor.MiddleLeft, true);
            hoverBody = store.Label(hoverTooltip, "", 16, 48, 294, 54, 20, Color.white, TextAnchor.UpperLeft, false);
            hoverTooltip.gameObject.SetActive(false);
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
            panelRoot.SetAsLastSibling();
            panelRoot.gameObject.SetActive(true);
            regionRoot.gameObject.SetActive(false);
            overviewRoot.gameObject.SetActive(true);
            RebuildOverview();
        }

        public void OpenRegion(int regionId)
        {
            var region = Catalog.Regions.Find(r => r.Id == regionId);
            if (region == null) return;
            hoverTooltip.gameObject.SetActive(false);
            currentRegion = region;
            selectedQuestId = PickDefaultQuest(region);
            regionRoot.gameObject.SetActive(true);
            regionRoot.SetAsLastSibling();
            RebuildRegionPanel();
        }

        public void CloseAll()
        {
            hoverTooltip?.gameObject.SetActive(false);
            if (panelRoot != null) panelRoot.gameObject.SetActive(false);
            if (regionRoot != null) regionRoot.gameObject.SetActive(false);
            worldHost?.SetMovementLocked(false);
        }

        public void UpdateSave(PlayerSaveProfile save)
        {
            activeSave = save;
            if (IsOpen)
            {
                if (currentRegion != null) RebuildRegionPanel();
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

            if (Input.GetKeyDown(KeyCode.Space))
            {
                if (talkView.IsOpen) talkView.Advance();
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (moviePlayer.IsPlaying) moviePlayer.Finish();
                else if (rewardPopup.IsOpen) rewardPopup.Close();
                else if (talkView.IsOpen) talkView.Finish();
                else if (currentRegion != null) ShowOverview();
                else if (IsOpen) CloseAll();
            }
        }

        void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
                Destroy(t.GetChild(i).gameObject);
        }

        void RebuildOverview()
        {
            ClearChildren(overviewStatic);
            ClearChildren(overviewCore);
            ClearChildren(overviewOptional);

            // 01_Frame_Static: exact 1:1 official TaskPanelV2 overview chrome layers
            store.PlaceSprite(overviewStatic, "map_frame");
            store.PlaceSprite(overviewStatic, currentPage == 1 ? "bg_1" : "bg_2");
            store.PlaceSprite(overviewStatic, "map_decoration");
            store.PlaceSprite(overviewStatic, "history_empty");

            // Clipped official history_full progress bar (driven by real global completion / 200 cap)
            var allStats = QuestService.GetGlobalStats(activeSave, Catalog);
            int maxMilestone = Catalog.GlobalMilestones.Count > 0 ? Catalog.GlobalMilestones[Catalog.GlobalMilestones.Count - 1] : 200;
            float fillRatio = Mathf.Clamp01((float)allStats.Completed / Math.Max(1, maxMilestone));
            if (fillRatio > 0f)
            {
                var fullEntry = store.Entry("history_full");
                var clip = QuestAssetStore.Node(overviewStatic, "HistoryFillClip", fullEntry.X, fullEntry.Y, fullEntry.W * fillRatio, fullEntry.H);
                clip.gameObject.AddComponent<RectMask2D>();
                store.PlaceSprite(clip, "history_full", -fullEntry.X, -fullEntry.Y);
            }

            store.PlaceSprite(overviewStatic, "map_milestones");
            store.PlaceSprite(overviewStatic, currentPage == 1 ? "labels_1" : "labels_2");

            // 02_Core_Classic: official controls, region hotspots, bitmap completion numbers, milestones
            var closeImg = store.PlaceSprite(overviewCore, "close", raycast: true);
            if (closeImg != null) store.BindClick(closeImg, CloseAll);

            var replayImg = store.PlaceSprite(overviewCore, "replay", raycast: true);
            if (replayImg != null) store.BindClick(replayImg, () => PlayHeadMovie(firstTime: false));

            var pageImg = store.PlaceSprite(overviewCore, currentPage == 1 ? "page_1" : "page_2", raycast: true);
            if (pageImg != null) store.BindClick(pageImg, () => { currentPage = currentPage == 1 ? 2 : 1; RebuildOverview(); });

            // Official bitmap digits for historical completion (spCurrent / spTotal)
            var dm = store.Layout.Digits;
            store.RenderBitmapNumber(overviewCore, allStats.Completed.ToString(), dm.CurrentX + 32f, dm.GlobalY - 4f);
            store.RenderBitmapNumber(overviewCore, allStats.Total.ToString(), dm.TotalX + 32f, dm.GlobalY - 4f);

            // 5 official global milestones
            for (int i = 0; i < Catalog.GlobalMilestones.Count; i++)
            {
                int idx = i;
                bool claimed = activeSave.HasClaimedReward(QuestService.GlobalMilestoneFlag(idx));
                bool canClaim = QuestService.CanClaimGlobalMilestone(activeSave, Catalog, idx);
                string label = idx < Catalog.GlobalRewardLabels.Count ? Catalog.GlobalRewardLabels[idx] : $"里程碑奖励 {idx + 1}";
                int req = Catalog.GlobalMilestones[idx];

                if (claimed)
                    store.PlaceSprite(overviewCore, "global_spGot_" + idx);
                else if (canClaim)
                {
                    var actionImg = store.PlaceSprite(overviewCore, "global_btnGain_" + idx, raycast: true);
                    if (actionImg != null) store.BindClick(actionImg, () => OnClaimGlobalMilestone(idx));
                }

                // Hover tooltip over each milestone medal / action slot
                var medalEntry = store.Entry("medal" + idx) ?? store.Entry("global_btnGain_" + idx);
                if (medalEntry != null)
                {
                    var hit = store.PlaceHitbox(overviewCore, "GlobalMilestoneHit_" + idx,
                        medalEntry.X - 24, medalEntry.Y - 48, Math.Max(120, medalEntry.W + 48), 110,
                        () => { if (canClaim) OnClaimGlobalMilestone(idx); });
                    var trig = hit.gameObject.AddComponent<QuestRewardHoverTrigger>();
                    string stateStr = claimed ? "状态：已领取" : canClaim ? "状态：可点击领取！" : $"需要完成 {req} 个剧情（当前 {allStats.Completed}）";
                    trig.Bind(
                        () => ShowHoverTip(label, stateStr, medalEntry.X - 60, medalEntry.Y - 132),
                        HideHoverTip);
                }
            }

            // All official regions on current page with exact 0.00px bitmap percentages & clickable hotspots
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
                store.PlaceHitbox(overviewCore, "RegionHit_" + regionId, ro.X - 74, ro.Y - 96, 178, 136,
                    () => OpenRegion(regionId));
            }
        }

        void RebuildRegionPanel()
        {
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
            store.RenderBitmapNumber(regionStatic, stats.Percent.ToString("D3"), 311f, 835f);
            // Official pure white #ffffff progress count (Visual QA minor polish!)
            store.Label(regionStatic, $"{stats.Completed}/{stats.Total}", 520, 811, 160, 36, 26, Color.white,
                TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x56390c));

            // 02_Core_Classic: close button, region milestones, left scrollable menu, right poster
            var closeImg = store.PlaceSprite(regionCore, "region_close", raycast: true);
            if (closeImg != null) store.BindClick(closeImg, ShowOverview);

            // 2 official region milestones with official gift{regionId}_{idx} icon + yellow #ffff00 count
            for (int i = 0; i < currentRegion.Milestones.Count; i++)
            {
                int idx = i;
                int req = currentRegion.Milestones[idx];
                bool claimed = activeSave.HasClaimedReward(QuestService.RegionMilestoneFlag(currentRegion.Id, idx));
                bool canClaim = QuestService.CanClaimRegionMilestone(activeSave, Catalog, currentRegion.Id, idx);
                string rewardName = idx < currentRegion.RewardLabels.Count ? currentRegion.RewardLabels[idx].Trim() : $"{currentRegion.Name}剧情奖励";

                store.Label(regionCore, req.ToString(), 484, 902 + idx * 70, 48, 36, 28, QuestAssetStore.Hex(0xffff00),
                    TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x56390c));

                var giftImg = store.PlaceSprite(regionCore, $"gift{currentRegion.Id}_{idx}", raycast: true);
                if (giftImg != null)
                {
                    var trig = giftImg.gameObject.AddComponent<QuestRewardHoverTrigger>();
                    var ge = store.Entry($"gift{currentRegion.Id}_{idx}");
                    string stateStr = claimed ? "已领取" : canClaim ? "已达成，点击右侧领取！" : $"完成 {req} 个剧情可领取（当前 {stats.Completed}）";
                    trig.Bind(() => ShowHoverTip(rewardName, stateStr, ge.X + 40, ge.Y - 110), HideHoverTip);
                }

                if (claimed)
                    store.PlaceSprite(regionCore, "region_spGot_" + idx);
                else if (canClaim)
                {
                    var gain = store.PlaceSprite(regionCore, "region_btnGain_" + idx, raycast: true);
                    if (gain != null) store.BindClick(gain, () => OnClaimRegionMilestone(currentRegion.Id, idx));
                }
            }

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

                        var rowImg = store.PlaceSprite(content, isSel ? "row_2" : "row_1", 0f, y, raycast: true);
                        int capturedId = qid;
                        if (rowImg != null) store.BindClick(rowImg, () => { selectedQuestId = capturedId; RebuildRegionPanel(); });

                        // Official quest list icon (54px height, Visual QA minor polish!)
                        string iconKey = "icon" + qid;
                        if (store.Has(iconKey))
                        {
                            var ie = store.Entry(iconKey);
                            float iw = ie.H > 0 ? ie.W * (54f / ie.H) : 54f;
                            store.PlaceSpriteAt(content, iconKey, 100.5f - iw * 0.5f, y + 3.5f, iw, 54f, true, false);
                        }

                        // Strict 294px horizontal clip box matching Edit 715 bounds (Visual QA Defect #3 fix!)
                        var titleClip = QuestAssetStore.Node(content, "TitleClip_" + qid, m.TextX, y + 10, 294, 42);
                        titleClip.gameObject.AddComponent<RectMask2D>();
                        var tLbl = store.Label(titleClip, quest.Name, 0, 0, 294, 42, 24, QuestAssetStore.Hex(0x330099), TextAnchor.MiddleLeft);
                        tLbl.horizontalOverflow = HorizontalWrapMode.Overflow;

                        store.PlaceSprite(content, status == QuestStatus.Completed ? "state_3" : "state_1", 0f, y);
                        y += m.RowStep;
                    }
                    y += m.ChapterGap;
                }
            }

            content.sizeDelta = new Vector2(m.Width, Mathf.Max(m.Height, y + 12f));

            // Official scrollbar track + 9-sliced thumb clamped cleanly between btnUp (222) and btnDown (718) (Visual QA Defect #4 fix!)
            var trackImg = store.PlaceSprite(regionCore, "menu");
            var thumbEntry = store.Entry("menu_thumb");
            if (trackImg != null && thumbEntry != null)
            {
                const float trackTop = 222f, trackBot = 718f, trackH = trackBot - trackTop;
                float ratio = Mathf.Clamp01(m.Height / Mathf.Max(m.Height, content.sizeDelta.y));
                float thumbH = Mathf.Max(36f, trackH * ratio);
                var thumb = store.PlaceSpriteAt(regionCore, "menu_thumb", thumbEntry.X, trackTop, thumbEntry.W, thumbH, false, false);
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

            // 2. Official poster board (prefer clean tp<id>Board, fallback to tp<id>, then region's first official board)
            string boardKey = ResolvePosterBoardKey(quest.Id, out string goKey);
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
                // Fallback to official bg1 backdrop + quest title (still 100% official SWF art, zero hand-drawn chrome)
                store.PlaceSprite(regionCore, "bg1");
                store.Label(regionCore, quest.Name, 880, 210, 760, 72, 42, QuestAssetStore.Hex(0xfff0a0),
                    TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x4a2206));
            }

            // 3. Official bottom-right action button: 「现在就去」 (tp*Go) vs 「已完成」 (completed_1)
            var goEntry = store.Entry(goKey) ?? store.Entry("tp1080Go") ?? store.Entry("tp310Go");
            if (completed)
            {
                float dx = goEntry != null ? goEntry.X + goEntry.W * 0.5f - 960f : 570f;
                float dy = goEntry != null ? goEntry.Y + goEntry.H * 0.5f - 560f : 420f;
                var doneImg = store.PlaceSprite(regionCore, "completed_1", dx, dy, raycast: true);
                if (doneImg != null) store.BindClick(doneImg, () => StartQuestPlaythrough(quest, replayOnly: true));
            }
            else if (goEntry != null)
            {
                var goImg = store.PlaceSprite(regionCore, goEntry.Key, raycast: true);
                if (goImg != null) store.BindClick(goImg, () => StartQuestPlaythrough(quest, replayOnly: false));
            }
        }

        string ResolvePosterBoardKey(int questId, out string goKey)
        {
            goKey = "tp" + questId + "Go";
            if (store.Has("tp" + questId + "Board")) return "tp" + questId + "Board";
            if (store.Has("tp" + questId)) return "tp" + questId;

            // Search same region for an exported official poster board if this quest's SWF wasn't downloaded
            foreach (int id in QuestService.RegionQuestIds(currentRegion))
            {
                if (store.Has("tp" + id + "Board"))
                {
                    goKey = "tp" + id + "Go";
                    return "tp" + id + "Board";
                }
            }
            goKey = "tp310Go";
            return null;
        }

        void StartQuestPlaythrough(OfficialQuestDef quest, bool replayOnly)
        {
            hoverTooltip.gameObject.SetActive(false);
            var lines = quest.Dialogue.Count > 0 ? quest.Dialogue : BuildDefaultNarrative(quest);
            talkView.Open(lines, () =>
            {
                if (replayOnly)
                {
                    RebuildRegionPanel();
                    return;
                }
                QuestService.CompleteQuest(activeSave, Catalog, quest.Id, grantRewards: Grant);
                onSaveChanged?.Invoke();

                var displayRewards = quest.Rewards.Count > 0
                    ? quest.Rewards
                    : new List<OfficialRewardItem>
                    {
                        new() { Icon = "coin", Name = "金币", Description = $"{quest.Name} 通关奖励金币", Amount = 2000, Quality = 4 },
                        new() { Icon = "exp", Name = "经验果", Description = $"{quest.Name} 通关经验奖励", Amount = 10, Quality = 1 }
                    };

                rewardPopup.ShowWithTaskFinish(displayRewards, activeSave, () =>
                {
                    RebuildRegionPanel();
                });
            });
        }

        List<OfficialDialogueLine> BuildDefaultNarrative(OfficialQuestDef quest) => new()
        {
            new OfficialDialogueLine
            {
                Speaker = "旁白之书",
                Npc = 1381,
                Text = $"【{currentRegion?.Name} · {quest.Name}】你翻开了冒险之书，属于小奥奇的全新剧情篇章正徐徐展开。"
            },
            new OfficialDialogueLine
            {
                Speaker = "旁白之书",
                Npc = 1381,
                Text = $"是否立即完成「{quest.Name}」的剧情探索并领取官方奖励？",
                Choices = new List<OfficialDialogueChoice>
                {
                    new() { Text = "立即前往探索！", StarterId = quest.Id.ToString() },
                    new() { Text = "等我做好准备再来。" }
                }
            }
        };

        void OnClaimGlobalMilestone(int index)
        {
            var result = QuestService.ClaimGlobalMilestone(activeSave, Catalog, index, Grant);
            if (result == null || result.AlreadyClaimed) return;
            onSaveChanged?.Invoke();
            string label = index < Catalog.GlobalRewardLabels.Count ? Catalog.GlobalRewardLabels[index] : $"全局里程碑 {index + 1}";
            var items = new List<OfficialRewardItem>
            {
                new() { Icon = "medal" + index, Name = label, Description = $"历史完成度达到 {Catalog.GlobalMilestones[index]} 个剧情奖励", Amount = 1, Quality = 5 },
                new() { Icon = "coin", Name = "金币", Description = "历史完成度阶段金币奖励", Amount = (index + 1) * 10000, Quality = 4 }
            };
            rewardPopup.ShowImmediate(items, activeSave, RebuildOverview);
        }

        void OnClaimRegionMilestone(int regionId, int index)
        {
            var result = QuestService.ClaimRegionMilestone(activeSave, Catalog, regionId, index, Grant);
            if (result == null || result.AlreadyClaimed) return;
            onSaveChanged?.Invoke();
            var region = Catalog.Regions.Find(r => r.Id == regionId);
            string label = index < region.RewardLabels.Count ? region.RewardLabels[index].Trim() : $"{region.Name}阶段奖励";
            var items = new List<OfficialRewardItem>
            {
                new() { Icon = $"gift{regionId}_{index}", Name = label, Description = $"{region.Name}完成 {region.Milestones[index]} 个剧情奖励", Amount = 2, Quality = 4 }
            };
            rewardPopup.ShowImmediate(items, activeSave, RebuildRegionPanel);
        }

        RewardGrantResult Grant(IReadOnlyList<RewardEntry> entries, string claimFlagId)
        {
            if (rewardGranter != null) return rewardGranter(entries, claimFlagId);
            return RewardService.GrantRewards(activeSave, entries, claimFlagId: claimFlagId);
        }

        int PickDefaultQuest(OfficialRegionDef region)
        {
            // Prefer an official quest that has a downloaded poster/dialogue (e.g. 1080 or 310 in 星神界!)
            var ids = QuestService.RegionQuestIds(region).ToList();
            if (ids.Contains(1080) && !QuestService.IsQuestCompleted(activeSave, 1080)) return 1080;
            foreach (int id in ids)
                if (!QuestService.IsQuestCompleted(activeSave, id) && store.Has("tp" + id + "Board"))
                    return id;
            foreach (int id in ids)
                if (!QuestService.IsQuestCompleted(activeSave, id))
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
