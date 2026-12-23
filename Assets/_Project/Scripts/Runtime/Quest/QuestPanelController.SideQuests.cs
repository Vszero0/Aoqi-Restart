using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Quest
{
    /// <summary>
    /// Official-styled Side & Archive Quests tab inside TaskPanelV2.
    /// Reuses 100% official TaskPanelV2 chrome (region_frame, row_1/2, menu scrollbar, bg1, tp310Go, completed_1/2)
    /// and official npcservice_res MenuIcons + textless blue hex buttons (zero hand-drawn UI boxes).
    /// Completely isolated from mainline completion rate and regional milestones.
    /// </summary>
    public sealed partial class QuestPanelController
    {
        RectTransform sideRoot;
        RectTransform sideStatic;
        RectTransform sideCore;
        RectTransform sideOptional;

        List<StoryIndexItem> cachedSideQuests;
        string sideCategoryFilter = "all";
        string sideStatusFilter = "all";
        int selectedSideQuestId;
        ScrollRect sideScrollRect;
        float savedSideScrollY;
        bool sidePanelOpen;

        static readonly (string Key, string Label, string IconKey)[] SideCategories =
        {
            ("all", "全部", "ui_menu_icon_quest"),
            ("classic_side", "经典支线", "ui_menu_icon_quest"),
            ("pet_obtain", "精灵获取", "ui_menu_icon_pet"),
            ("guide", "玩法引导", "ui_menu_icon_talk"),
            ("event_archive", "往期活动", "ui_menu_icon_gift"),
        };

        static readonly (string Key, string Label)[] SideStatusFilters =
        {
            ("all", "全部状态"),
            ("available", "可接取"),
            ("doing", "进行中"),
            ("completed", "已完成"),
        };

        void EnsureSideQuestRoot()
        {
            if (sideRoot != null) return;
            sideRoot = QuestAssetStore.Node(panelRoot, "SideQuestArchive", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            sideStatic = QuestAssetStore.Node(sideRoot, "01_Frame_Static", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            sideCore = QuestAssetStore.Node(sideRoot, "02_Core_Classic", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            sideOptional = QuestAssetStore.Node(sideRoot, "03_Modern_Optional", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            sideRoot.gameObject.SetActive(false);
        }

        List<StoryIndexItem> LoadSideCatalog()
        {
            if (cachedSideQuests != null) return cachedSideQuests;
            string path = StoryPath("index");
            if (!File.Exists(path)) return cachedSideQuests = new List<StoryIndexItem>();
            try
            {
                cachedSideQuests = QuestStory.Candidates(File.ReadAllText(path))
                    .OrderBy(x => x.Kind == "candidate" ? 0 : 1)
                    .ThenBy(x => x.Id)
                    .ToList();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Failed loading side quest catalog: {e.Message}");
                cachedSideQuests = new List<StoryIndexItem>();
            }
            return cachedSideQuests;
        }

        /// <summary>
        /// Official-styled Side & Archive Quests entry button on the TaskPanelV2 overview,
        /// placed at top-right symmetrical to the official top-left 「五王守护世界」 button (zero island overlap).
        /// </summary>
        void AddSideQuestOverviewTabButton()
        {
            var items = LoadSideCatalog();
            if (items.Count == 0) return;

            int playableCount = items.Count(x => x.Kind == "candidate");
            int doneCount = items.Count(x => QuestService.IsSideQuestCompleted(activeSave, x.Id));

            // Symmetrical to top-left replay button (y=98), wide enough so icon + text sit 100% inside the blue hex inner frame
            var btnImg = store.PlaceSpriteAt(overviewCore, "ui_btn_blue_hex", 1458f, 98f, 258f, 68f, preserveAspect: false, raycast: true);
            if (btnImg != null)
            {
                btnImg.type = Image.Type.Sliced;
                store.BindClick(btnImg, () => OpenSideQuests());
                store.PlaceSpriteAt(btnImg.transform, "ui_menu_icon_quest", 46f, 18f, 28f, 32f, preserveAspect: true, raycast: false);
                store.Label(btnImg.transform, "支线剧情", 78f, 0f, 134f, 66f, 26,
                    Color.white, TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x0b2c5c));
                QuestAssetStore.BindHover(btnImg, hovered =>
                {
                    if (hovered) ShowHoverTip($"支线与往期剧情  {doneCount}/{playableCount}",
                        $"收录 {items.Count} 条非主线剧情（经典支线/精灵获取/玩法引导/往期活动）\n独立进度与奖励，不影响主线完成率", 1400f, 178f);
                    else HideHoverTip();
                });
            }
            else
            {
                var badge = store.PlaceSpriteAt(overviewCore, "map_phase_badge", 1476f, 98f, 238f, 68f, false, true);
                if (badge != null)
                {
                    badge.type = Image.Type.Sliced;
                    store.BindClick(badge, () => OpenSideQuests());
                    store.Label(badge.transform, "支线剧情", 0, 0, 238f, 68f, 26,
                        QuestAssetStore.Hex(0xfff5c0), TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x4a2408));
                }
            }
        }

        public void OpenSideQuests(int focusQuestId = 0)
        {
            EnsureBound();
            EnsureSideQuestRoot();
            hoverTooltip?.gameObject.SetActive(false);
            currentRegion = null;
            sidePanelOpen = true;
            savedSideScrollY = 0f;
            sideScrollRect = null;
            if (focusQuestId > 0) selectedSideQuestId = focusQuestId;

            panelRoot.SetAsLastSibling();
            panelRoot.gameObject.SetActive(true);
            regionRoot.gameObject.SetActive(false);
            overviewRoot.gameObject.SetActive(true);
            sideRoot.gameObject.SetActive(true);
            sideRoot.SetAsLastSibling();
            RebuildSideQuestPanel();
        }

        void RebuildSideQuestPanel()
        {
            if (!sidePanelOpen || sideRoot == null) return;
            if (sideScrollRect != null && sideScrollRect.content != null)
                savedSideScrollY = sideScrollRect.content.anchoredPosition.y;
            sideScrollRect = null;

            ClearChildren(sideStatic);
            ClearChildren(sideCore);
            ClearChildren(sideOptional);

            var allItems = LoadSideCatalog();
            int totalPlayable = allItems.Count(x => x.Kind == "candidate");
            int totalCompleted = allItems.Count(x => QuestService.IsSideQuestCompleted(activeSave, x.Id));
            int percent = totalPlayable > 0 ? totalCompleted * 100 / totalPlayable : 0;

            // 01_Frame_Static: exact official TaskPanelV2 region_frame + progress track (zero hand-drawn chrome)
            store.PlaceDimmer(sideStatic, "SideBackdrop", new Color(0, 0, 0, 0.45f), true);
            store.PlaceSprite(sideStatic, "region_frame");

            // Official title emblem in top-left header area (icon + text comfortably inside badge inner margins)
            var headerBadge = store.PlaceSpriteAt(sideStatic, "map_phase_badge", 242f, 84f, 444f, 68f, false, false);
            if (headerBadge != null) headerBadge.type = Image.Type.Sliced;
            store.PlaceSpriteAt(sideStatic, "ui_menu_icon_quest", 278f, 100f, 32f, 36f, true, false);
            store.Label(sideStatic, "支线与往期剧情", 318f, 86f, 336f, 64f, 28,
                QuestAssetStore.Hex(0xfff5c0), TextAnchor.MiddleLeft, true, QuestAssetStore.Hex(0x4a2408));

            // Independent side progress bar reusing official region_empty / region_full
            store.PlaceSprite(sideStatic, "region_empty");
            if (totalCompleted > 0 && totalPlayable > 0)
            {
                var rf = store.Entry("region_full");
                float ratio = Mathf.Clamp01((float)totalCompleted / totalPlayable);
                var clip = QuestAssetStore.Node(sideStatic, "SideFillClip", rf.X, rf.Y, rf.W * ratio, rf.H);
                clip.gameObject.AddComponent<RectMask2D>();
                store.PlaceSprite(clip, "region_full", -rf.X, -rf.Y);
            }
            store.PlaceSprite(sideStatic, "region_rate");
            var dg = store.Layout.Digits;
            store.RenderBitmapNumber(sideStatic, percent.ToString("D3"), dg.RegionX, dg.RegionY);
            store.Label(sideStatic, $"{totalCompleted}/{totalPlayable}", 520, dg.ProgressY, 160, 36, 26, Color.white,
                TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x56390c));

            // 02_Core_Classic: official close button, category tabs, status filter pills, left scroll list, right detail board
            var closeImg = store.PlaceSprite(sideCore, "region_close", raycast: true);
            if (closeImg != null) store.BindClick(closeImg, ShowOverview);

            BuildSideFilterBar(allItems);

            var filtered = FilterSideQuests(allItems);
            if (filtered.Count > 0 && !filtered.Any(x => x.Id == selectedSideQuestId))
                selectedSideQuestId = filtered[0].Id;

            BuildSideScrollList(filtered);
            BuildSideQuestDetail(filtered.Find(x => x.Id == selectedSideQuestId));
        }

        void BuildSideFilterBar(List<StoryIndexItem> allItems)
        {
            // Category tabs: native 51px-tall rounded official pills (row_2 gold when selected, ui_npc_name blue capsule when unselected)
            // Never stretches pointy hex buttons; icons & text sit 100% inside the rounded inner frame.
            float tx = 856f;
            const float tabW = 148f;
            const float tabH = 48f;
            const float gap = 6f;
            foreach (var cat in SideCategories)
            {
                bool active = sideCategoryFilter == cat.Key;
                string key = cat.Key;
                var tabImg = store.PlaceSpriteAt(sideCore, active ? "row_2" : "ui_npc_name",
                    tx, 98f, tabW, tabH, false, true);
                if (tabImg != null)
                {
                    tabImg.type = Image.Type.Sliced;
                    tabImg.color = active ? Color.white : new Color(0.92f, 0.96f, 1f, 0.96f);
                    store.BindClick(tabImg, () =>
                    {
                        sideCategoryFilter = key;
                        savedSideScrollY = 0f;
                        RebuildSideQuestPanel();
                    });
                    store.PlaceSpriteAt(tabImg.transform, cat.IconKey, 16f, 11f, 24f, 26f, true, false);
                    store.Label(tabImg.transform, cat.Label, 42f, 0f, tabW - 54f, tabH, 20,
                        active ? QuestAssetStore.Hex(0x4a2206) : Color.white,
                        TextAnchor.MiddleCenter, true,
                        active ? (Color?)null : QuestAssetStore.Hex(0x0b2c5c));
                }
                tx += tabW + gap;
            }

            // Status filter bar: native rounded TaskPanelV2 row_2 (gold active) / row_1 (clean sky-blue inactive) pills
            float sx = 248f;
            const float sw = 132f;
            const float sh = 42f;
            foreach (var st in SideStatusFilters)
            {
                bool active = sideStatusFilter == st.Key;
                string sk = st.Key;
                var stImg = store.PlaceSpriteAt(sideCore, active ? "row_2" : "row_1",
                    sx, 164f, sw, sh, false, true);
                if (stImg != null)
                {
                    stImg.type = Image.Type.Sliced;
                    stImg.color = Color.white;
                    store.BindClick(stImg, () =>
                    {
                        sideStatusFilter = sk;
                        savedSideScrollY = 0f;
                        RebuildSideQuestPanel();
                    });
                    store.Label(stImg.transform, st.Label, 8f, 0f, sw - 16f, sh, 20,
                        active ? QuestAssetStore.Hex(0x4a2206) : QuestAssetStore.Hex(0x1b3f72),
                        TextAnchor.MiddleCenter, true);
                }
                sx += sw + 10f;
            }
        }

        List<StoryIndexItem> FilterSideQuests(List<StoryIndexItem> all)
        {
            var result = new List<StoryIndexItem>();
            foreach (var item in all)
            {
                if (sideCategoryFilter != "all" && item.SubCategory != sideCategoryFilter) continue;
                var status = QuestService.GetSideQuestStatus(activeSave, Catalog, item);
                bool inProgress = status == QuestStatus.Available && activeSave.MainQuest.StoryBookmarks?.ContainsKey(item.Id) == true;
                if (sideStatusFilter == "available" && (status != QuestStatus.Available || inProgress)) continue;
                if (sideStatusFilter == "doing" && !inProgress) continue;
                if (sideStatusFilter == "completed" && status != QuestStatus.Completed) continue;
                result.Add(item);
            }
            return result;
        }

        void BuildSideScrollList(List<StoryIndexItem> items)
        {
            var m = store.Layout.Menu;
            // Offset viewport below the top status filter bar (y=214) while preserving official bottom margin
            float listY = m.Y + 50f;
            float listH = Mathf.Max(420f, m.Height - 50f);
            var viewport = QuestAssetStore.Node(sideCore, "SideMenuViewport", m.X, listY, m.Width, listH);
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

            var content = QuestAssetStore.Node(viewport, "SideMenuContent", 0, 0, m.Width, listH);
            scroll.content = content;

            float y = 10f;
            if (items.Count == 0)
            {
                store.Label(content, "当前筛选条件下暂无支线剧情", 40f, 120f, m.Width - 80f, 60f, 26,
                    QuestAssetStore.Hex(0x3a5472), TextAnchor.MiddleCenter, true);
            }
            else
            {
                foreach (var item in items)
                {
                    var status = QuestService.GetSideQuestStatus(activeSave, Catalog, item);
                    bool isSel = item.Id == selectedSideQuestId;
                    bool isLocked = status == QuestStatus.Locked;
                    bool inProgress = status == QuestStatus.Available && activeSave.MainQuest.StoryBookmarks?.ContainsKey(item.Id) == true;

                    var rowImg = store.PlaceSprite(content, isSel ? "row_2" : "row_1", 0f, y, raycast: true);
                    int capturedId = item.Id;
                    if (rowImg != null)
                    {
                        if (isLocked && !isSel) rowImg.color = new Color(0.84f, 0.87f, 0.92f, 0.82f);
                        store.BindClick(rowImg, () => { selectedSideQuestId = capturedId; RebuildSideQuestPanel(); });
                    }

                    // Official MenuIcon representing the side quest's exact category
                    string iconKey = CategoryIconKey(item.SubCategory);
                    store.PlaceSpriteAt(content, iconKey, 80f, y + 10f, 40f, 42f, true, false);

                    // Clipped title matching TaskPanelV2 row text alignment
                    var titleClip = QuestAssetStore.Node(content, "SideTitleClip_" + item.Id, m.TextX, y + 10f, 294f, 42f);
                    titleClip.gameObject.AddComponent<RectMask2D>();
                    string displayTitle = item.Kind == "fragment" ? $"{item.Title}（片段）" : item.Title;
                    var tLbl = store.Label(titleClip, displayTitle, 0, 0, 294f, 42f, 23,
                        isLocked ? QuestAssetStore.Hex(0x6e7d91) : QuestAssetStore.Hex(0x330099),
                        TextAnchor.MiddleLeft);
                    tLbl.horizontalOverflow = HorizontalWrapMode.Overflow;

                    if (status == QuestStatus.Completed)
                        store.PlaceSprite(content, "state_3", 0f, y);
                    else if (inProgress)
                    {
                        store.PlaceSpriteAt(content, "ui_menu_icon_question", 452f, y + 14f, 22f, 32f, true, false);
                        store.Label(content, "进行中", 476f, y + 10f, 74f, 40f, 20, QuestAssetStore.Hex(0x155f43), TextAnchor.MiddleLeft, true);
                    }
                    else if (item.Kind == "fragment")
                        store.Label(content, "片段", 448f, y + 10f, 96f, 40f, 20, QuestAssetStore.Hex(0x526b8c), TextAnchor.MiddleCenter);
                    else if (status == QuestStatus.Available)
                        store.PlaceSprite(content, "state_1", 0f, y);
                    else
                        store.Label(content, "未解锁", 448f, y + 10f, 96f, 40f, 20, QuestAssetStore.Hex(0x7b8794), TextAnchor.MiddleCenter);

                    y += m.RowStep;
                }
            }

            content.sizeDelta = new Vector2(m.Width, Mathf.Max(listH, y + 16f));
            float maxScrollY = Mathf.Max(0f, content.sizeDelta.y - listH);
            savedSideScrollY = Mathf.Clamp(savedSideScrollY, 0f, maxScrollY);
            content.anchoredPosition = new Vector2(0f, savedSideScrollY);
            sideScrollRect = scroll;

            // Official 9-sliced scrollbar track + thumb aligned to listY..listY+listH
            var trackEntry = store.Entry("menu");
            var thumbEntry = store.Entry("menu_thumb");
            if (trackEntry != null && thumbEntry != null)
            {
                float trackY = trackEntry.Y + 50f;
                float trackFullH = Mathf.Max(160f, listH);
                var trackImg = store.PlaceSpriteAt(sideCore, "menu", trackEntry.X, trackY, trackEntry.W, trackFullH, false, false);
                if (trackImg != null) trackImg.type = Image.Type.Sliced;

                float trackTop = trackY + 37f;
                float trackBot = trackY + trackFullH - 35f;
                float trackH = Mathf.Max(48f, trackBot - trackTop);
                float ratio = Mathf.Clamp01(listH / Mathf.Max(listH, content.sizeDelta.y));
                float thumbH = Mathf.Max(36f, trackH * ratio);
                float initialT = maxScrollY > 0.01f ? Mathf.Clamp01(savedSideScrollY / maxScrollY) : 0f;
                var thumb = store.PlaceSpriteAt(sideCore, "menu_thumb", thumbEntry.X, trackTop + initialT * (trackH - thumbH), thumbEntry.W, thumbH, false, false);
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

        void BuildSideQuestDetail(StoryIndexItem item)
        {
            // Reuse official bg1 cosmic poster backdrop in the exact right-hand poster box
            store.PlaceSprite(sideCore, "bg1");
            var bgEntry = store.Entry("bg1");
            float cx = bgEntry != null ? bgEntry.X + bgEntry.W * 0.5f : 1276f;
            const float cardW = 680f;
            float cardX = cx - cardW * 0.5f;

            if (item == null)
            {
                store.Label(sideCore, "请在左侧选择一条支线或往期剧情", cardX, 460f, cardW, 60f, 30,
                    QuestAssetStore.Hex(0xf5e9cd), TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x162238));
                return;
            }

            var status = QuestService.GetSideQuestStatus(activeSave, Catalog, item);
            bool completed = status == QuestStatus.Completed;
            bool isFragment = item.Kind == "fragment";
            bool inProgress = status == QuestStatus.Available && activeSave.MainQuest.StoryBookmarks?.ContainsKey(item.Id) == true;

            // Top clear [支线] type badge centered over bg1 (icon + text inset well inside golden corners)
            var catBadge = store.PlaceSpriteAt(sideCore, "map_phase_badge", cardX, 206f, cardW, 64f, false, false);
            if (catBadge != null) catBadge.type = Image.Type.Sliced;
            store.PlaceSpriteAt(sideCore, CategoryIconKey(item.SubCategory), cardX + 42f, 220f, 34f, 36f, true, false);
            string tagLine = $"支线 · {CategoryDisplayName(item.SubCategory)}　|　{(isFragment ? "剧情片段回顾" : "完整支线任务")}";
            store.Label(sideCore, tagLine, cardX + 86f, 208f, cardW - 120f, 60f, 25,
                QuestAssetStore.Hex(0xfff5c0), TextAnchor.MiddleLeft, true, QuestAssetStore.Hex(0x4a2408));

            // Quest Title centered over bg1
            store.Label(sideCore, item.Title, cardX - 30f, 304f, cardW + 60f, 84f, 44,
                QuestAssetStore.Hex(0xfff0a0), TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x4a2206));

            // Official metadata summary card centered over bg1
            var infoCard = store.PlaceSpriteAt(sideCore, "tooltip", cardX, 412f, cardW, 210f, false, false);
            if (infoCard != null) infoCard.type = Image.Type.Sliced;

            string npcInfo = !string.IsNullOrEmpty(item.EntryNpcName) ? $"{item.EntryNpcName}（NPC #{item.EntryNpc}）" : $"NPC #{item.EntryNpc}";
            string sceneInfo = string.IsNullOrEmpty(item.EntryScene) ? "剧情场景" : item.EntryScene;
            string statusDesc = completed ? "已完成（可随时重复观看，不重复发奖）"
                : inProgress ? "进行中（已保存断点进度，可继续体验）"
                : isFragment ? "原版残片剧情（开放预览回顾）"
                : status == QuestStatus.Locked ? "未解锁（需先完成前置任务）"
                : "可接取（独立结算，不计入主线完成率）";

            string metaText = $"任务编号：#{item.Id}　　原版节点数：{item.Count}\n" +
                              $"起始位置：{sceneInfo}　·　接取角色：{npcInfo}\n" +
                              $"当前状态：{statusDesc}";
            store.Label(sideCore, metaText, cardX + 34f, 434f, cardW - 68f, 168f, 24,
                QuestAssetStore.Hex(0xf5e9cd), TextAnchor.UpperLeft, false, QuestAssetStore.Hex(0x162238));

            // Independent side reward card centered over bg1
            var rewardCard = store.PlaceSpriteAt(sideCore, "tooltip", cardX, 646f, cardW, 128f, false, false);
            if (rewardCard != null) rewardCard.type = Image.Type.Sliced;
            store.Label(sideCore, isFragment ? "说明：片段剧情仅用于重温原版对白，不发放完成奖励"
                : "支线独立奖励（重制版配置 · 仅首次完成发放）", cardX + 30f, 660f, cardW - 60f, 38f, 22,
                QuestAssetStore.Hex(0xffde85), TextAnchor.MiddleLeft, true, QuestAssetStore.Hex(0x281808));
            if (!isFragment)
            {
                store.Label(sideCore, "金币 × 1500　　　经验果 × 6", cardX + 30f, 708f, cardW - 60f, 46f, 28,
                    Color.white, TextAnchor.MiddleLeft, true, QuestAssetStore.Hex(0x162238));
            }

            // Bottom action buttons centered cleanly over bg1
            var goEntry = store.Entry("tp310Go") ?? store.Entry("tp1080Go");
            if (completed)
            {
                store.PlaceSpriteAt(sideCore, "completed_1", cx - 230f, 822f, 200f, 125f, true, false);
                var replayBtn = store.PlaceSpriteAt(sideCore, "completed_2", cx + 10f, 854f, 230f, 66f, true, true);
                if (replayBtn != null)
                    store.BindClick(replayBtn, () => StartSideQuestPlaythrough(item, replayOnly: true));
            }
            else if (isFragment)
            {
                var replayBtn = store.PlaceSpriteAt(sideCore, "completed_2", cx - 115f, 854f, 230f, 66f, true, true);
                if (replayBtn != null)
                    store.BindClick(replayBtn, () => StartSideQuestPlaythrough(item, replayOnly: true));
            }
            else if (status == QuestStatus.Locked)
            {
                int blockerId = QuestService.GetBlockingSidePrerequisiteId(activeSave, Catalog, item);
                string blockerName = ResolveQuestTitle(blockerId);
                store.Label(sideCore, $"需先完成前置任务：《{blockerName}》（#{blockerId}）",
                    cardX - 30f, 804f, cardW + 60f, 44f, 24, QuestAssetStore.Hex(0xffe082),
                    TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x3a1804));
                if (goEntry != null)
                {
                    var goImg = store.PlaceSpriteAt(sideCore, goEntry.Key, cx - 120f, 854f, 240f, 80f, true, false);
                    if (goImg != null) goImg.color = new Color(0.72f, 0.74f, 0.80f, 0.9f);
                }
            }
            else if (goEntry != null)
            {
                var goImg = store.PlaceSpriteAt(sideCore, goEntry.Key, cx - 120f, 854f, 240f, 80f, true, true);
                if (goImg != null)
                    store.BindClick(goImg, () => StartSideQuestPlaythrough(item, replayOnly: false));
            }
        }

        string ResolveQuestTitle(int qid)
        {
            var main = Catalog?.Quests.Find(q => q.Id == qid);
            if (main != null) return main.Name;
            var side = LoadSideCatalog().Find(x => x.Id == qid);
            return side != null ? side.Title : $"任务 #{qid}";
        }

        static string CategoryIconKey(string subCat) => subCat switch
        {
            "pet_obtain" => "ui_menu_icon_pet",
            "guide" => "ui_menu_icon_talk",
            "event_archive" => "ui_menu_icon_gift",
            _ => "ui_menu_icon_quest"
        };

        static string CategoryDisplayName(string subCat) => subCat switch
        {
            "classic_side" => "经典支线",
            "pet_obtain" => "精灵获取",
            "guide" => "玩法引导",
            "event_archive" => "往期活动",
            _ => "支线剧情"
        };
    }
}
