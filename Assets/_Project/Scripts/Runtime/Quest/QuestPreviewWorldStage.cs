using System;
using System.Collections.Generic;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Quest
{
    /// <summary>
    /// Interactive official-style 2D stage for QuestPreview.unity that demonstrates the genuine
    /// Flash quest loop (TaskPanelV2 -> jumpScene -> in-scene NPC with official ! / ? & nameplate ->
    /// click NPC -> dialogue -> loadScene -> movies/comics -> completion & marker cleanup).
    /// Driven by table definitions so additional quests can opt in cleanly without touching WorldScene.
    /// </summary>
    internal sealed class QuestPreviewWorldStage : IQuestSceneStageHost
    {
        readonly struct SceneNpcPlacement
        {
            public readonly int NpcId;
            public readonly string Name;
            public readonly string BodyKey;
            public readonly float X;
            public readonly float Y;
            public readonly int RelatedQuestId;

            public SceneNpcPlacement(int npcId, string name, string bodyKey, float x, float y, int relatedQuestId)
            {
                NpcId = npcId;
                Name = name;
                BodyKey = bodyKey;
                X = x;
                Y = y;
                RelatedQuestId = relatedQuestId;
            }
        }

        // Exact 2x official Flash NpcConfig coordinates for Task 395 (《第五个伙伴阿瑞 / 圣兽迷踪》).
        static readonly Dictionary<string, string> SceneDisplayNames = new(StringComparer.Ordinal)
        {
            ["square"] = "奥奇广场",
            ["lostland"] = "失落之地",
            ["secretforest"] = "神秘森林"
        };

        static readonly Dictionary<string, SceneNpcPlacement[]> SceneNpcs = new(StringComparer.Ordinal)
        {
            ["square"] = new[]
            {
                // Official config_config.swf <s sm="square"><i id="7" v="1" x="700" y="340" type="scene"/>
                new SceneNpcPlacement(7, "叮叮", "world_npc_7_1", 1400f, 680f, 395)
            },
            ["lostland"] = new[]
            {
                // Official config_config.swf <s sm="lostland"><i id="188" v="1" x="500" y="384" type="task"/>
                new SceneNpcPlacement(188, "小诺", "world_npc_188_1", 1000f, 768f, 395)
            },
            ["secretforest"] = new[]
            {
                // Official config_config.swf <s sm="secretforest"><i id="188" v="5" x="444" y="404"/> & <i id="13" v="1" x="430" y="396"/>
                new SceneNpcPlacement(188, "小诺", "world_npc_188_5", 888f, 808f, 395),
                new SceneNpcPlacement(13, "奇奇", "world_npc_13_1", 726f, 780f, 395)
            }
        };

        readonly QuestPanelController panelController;
        readonly QuestAssetStore store;
        readonly PlayerSaveProfile save;
        readonly Image mapBackdrop;
        readonly RectTransform npcLayer;
        readonly RectTransform sceneHudLayer;
        readonly List<RectTransform> animatedMarks = new();
        readonly List<float> markBaseY = new();

        Text sceneTitleLabel;
        Text guideHintLabel;
        GameObject returnSquareBtn;

        string currentScene = "square";
        int highlightedNpcId;
        float highlightTimer;
        int focusedQuestId = 395;

        public string CurrentMapId => currentScene;
        public event Action<string> OnMapEntered;

        public QuestPreviewWorldStage(RectTransform stage, Image backdrop, QuestPanelController controller, PlayerSaveProfile activeSave)
        {
            panelController = controller;
            store = controller.Store;
            save = activeSave;
            mapBackdrop = backdrop;

            npcLayer = QuestAssetStore.Node(stage, "PreviewWorldNpcLayer", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            npcLayer.SetSiblingIndex(1);

            sceneHudLayer = QuestAssetStore.Node(stage, "PreviewSceneHudBar", 0, 0, QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            sceneHudLayer.SetSiblingIndex(2);

            BuildSceneHudBar();
            LoadSceneInternal("square", notify: false);
        }

        public bool SupportsQuestWorldLoop(int questId) => questId == 395;

        public bool TryNavigateToMap(string mapId)
        {
            string normalized = NormalizeSceneId(mapId);
            if (!SceneDisplayNames.ContainsKey(normalized)) return false;
            LoadSceneInternal(normalized, notify: true);
            return true;
        }

        public void SetMovementLocked(bool locked) { }

        public void FocusQuestInWorld(int questId, string targetScene, int targetNpcId, bool isAccepted, bool autoStartDialogue)
        {
            focusedQuestId = questId;
            string scene = NormalizeSceneId(string.IsNullOrEmpty(targetScene) ? "square" : targetScene);
            panelController.CloseAll();
            LoadSceneInternal(scene, notify: true);
            highlightedNpcId = targetNpcId;
            highlightTimer = 2.4f;
            RefreshWorldNpcs();

            if (autoStartDialogue)
                panelController.InteractWithWorldNpc(questId, scene, targetNpcId);
        }

        public void TransitionQuestScene(int questId, string targetScene, Action onSceneReady)
        {
            focusedQuestId = questId;
            string scene = NormalizeSceneId(targetScene);
            LoadSceneInternal(scene, notify: true);
            RefreshWorldNpcs();
            onSceneReady?.Invoke();
        }

        public void RefreshWorldNpcs()
        {
            animatedMarks.Clear();
            markBaseY.Clear();
            for (int i = npcLayer.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(npcLayer.GetChild(i).gameObject);

            if (SceneNpcs.TryGetValue(currentScene, out var placements))
            {
                foreach (var npc in placements)
                    SpawnSceneNpc(npc);
            }
            UpdateSceneHud();
        }

        public void Tick(float deltaTime)
        {
            if (highlightTimer > 0f) highlightTimer = Mathf.Max(0f, highlightTimer - deltaTime);
            float bob = Mathf.Sin(Time.unscaledTime * 4.5f) * 6f;
            for (int i = 0; i < animatedMarks.Count; i++)
            {
                var rt = animatedMarks[i];
                if (rt == null) continue;
                var pos = rt.anchoredPosition;
                rt.anchoredPosition = new Vector2(pos.x, markBaseY[i] + bob);
            }
        }

        void LoadSceneInternal(string sceneId, bool notify)
        {
            currentScene = sceneId;
            Sprite bg = sceneId == "square"
                ? store.LoadExternalMapSprite("aoqi_square")
                : store.StoryBackdrop(sceneId);
            if (mapBackdrop != null)
            {
                mapBackdrop.sprite = bg;
                mapBackdrop.color = bg != null ? Color.white : new Color(0.05f, 0.1f, 0.2f);
            }
            RefreshWorldNpcs();
            if (notify) OnMapEntered?.Invoke(sceneId);
        }

        void SpawnSceneNpc(SceneNpcPlacement npc)
        {
            int qid = npc.RelatedQuestId;
            bool completed = QuestService.IsQuestCompleted(save, qid);
            string activeScene = ResolveTask395ExpectedScene(out bool isAccepted, out int expectedNpc);

            // Official NpcService visibility: task-type NPCs only appear when their quest step is active in this scene.
            bool isTaskOnlyNpc = currentScene != "square";
            if (isTaskOnlyNpc && (completed || !isAccepted || activeScene != currentScene))
                return;

            var entry = store.Entry(npc.BodyKey);
            float bodyW = entry != null ? entry.W : 120f;
            float bodyH = entry != null ? entry.H : 190f;

            // Anchor container so (npc.X, npc.Y) matches Flash foot/bottom-center ground anchor.
            float left = npc.X - bodyW * 0.5f;
            float top = npc.Y - bodyH;
            var root = QuestAssetStore.Node(npcLayer, $"WorldNpc_{npc.NpcId}", left, top, bodyW, bodyH);

            // Soft ground shadow under NPC feet
            var shadowRt = QuestAssetStore.Node(root, "Shadow", bodyW * 0.15f, bodyH - 14f, bodyW * 0.7f, 22f);
            var shadowImg = shadowRt.gameObject.AddComponent<Image>();
            shadowImg.color = new Color(0f, 0f, 0f, 0.32f);
            shadowImg.raycastTarget = false;

            // Official standing NPC sprite
            var bodyImg = store.PlaceSpriteAt(root, npc.BodyKey, 0f, 0f, bodyW, bodyH, preserveAspect: true, raycast: true);
            if (bodyImg != null)
            {
                int capturedNpc = npc.NpcId;
                int capturedQuest = qid;
                string capturedScene = currentScene;
                store.BindClick(bodyImg, () => panelController.InteractWithWorldNpc(capturedQuest, capturedScene, capturedNpc));
                QuestAssetStore.BindHover(bodyImg, hovered =>
                    bodyImg.color = hovered ? new Color(1.08f, 1.08f, 1.08f, 1f) : Color.white);
            }

            // Official seamless blue-white NPC nameplate (mmo.npc.npc.NpcName)
            const float plateW = 148f;
            const float plateH = 38f;
            var plate = store.PlaceSpriteAt(root, "ui_npc_name", (bodyW - plateW) * 0.5f, bodyH + 4f, plateW, plateH, preserveAspect: false, raycast: false);
            if (plate != null) plate.type = Image.Type.Sliced;
            store.Label(root, npc.Name, (bodyW - plateW) * 0.5f, bodyH + 4f, plateW, plateH, 22,
                Color.white, TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x0c2c66));

            // Official head marker: QuestionMark (?) takes priority over ExcalmatoryMark (!) per Npc.as
            string markKey = null;
            if (!completed)
            {
                if (isAccepted && activeScene == currentScene && (expectedNpc == npc.NpcId || (currentScene == "secretforest" && npc.NpcId == 188)))
                    markKey = "ui_mark_question";
                else if (!isAccepted && currentScene == "square" && npc.NpcId == 7)
                    markKey = "ui_mark_exclaim";
            }

            if (markKey != null)
            {
                var me = store.Entry(markKey);
                float mw = me != null ? me.W * 0.82f : 44f;
                float mh = me != null ? me.H * 0.82f : 72f;
                var markImg = store.PlaceSpriteAt(root, markKey, (bodyW - mw) * 0.5f, -mh - 8f, mw, mh, preserveAspect: true, raycast: true);
                if (markImg != null)
                {
                    int capturedNpc = npc.NpcId;
                    int capturedQuest = qid;
                    string capturedScene = currentScene;
                    store.BindClick(markImg, () => panelController.InteractWithWorldNpc(capturedQuest, capturedScene, capturedNpc));
                    animatedMarks.Add(markImg.rectTransform);
                    markBaseY.Add(markImg.rectTransform.anchoredPosition.y);
                }
            }
        }

        void BuildSceneHudBar()
        {
            // Place top scene bar starting at x=368 so it never overlaps the official top-left trigger icon (trigger.png).
            var pill = store.PlaceSpriteAt(sceneHudLayer, "map_phase_badge", 368f, 20f, 300f, 62f, preserveAspect: false, raycast: false);
            if (pill != null) pill.type = Image.Type.Sliced;
            store.PlaceSpriteAt(sceneHudLayer, "ui_menu_icon_pin", 386f, 29f, 32f, 44f, preserveAspect: true, raycast: false);
            sceneTitleLabel = store.Label(sceneHudLayer, "奥奇广场", 426f, 22f, 226f, 58f, 28,
                QuestAssetStore.Hex(0xfff4c2), TextAnchor.MiddleLeft, true, QuestAssetStore.Hex(0x3a1c06));

            // Official blue hex button to return to Aoqi Square when inspecting another scene
            var backImg = store.PlaceSpriteAt(sceneHudLayer, "ui_btn_blue_hex", 682f, 23f, 184f, 56f, preserveAspect: false, raycast: true);
            if (backImg != null)
            {
                backImg.type = Image.Type.Sliced;
                store.BindClick(backImg, () => LoadSceneInternal("square", notify: true));
                store.Label(backImg.transform, "返回广场", 0, 0, 184f, 56f, 24,
                    Color.white, TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x0b2c5c));
                returnSquareBtn = backImg.gameObject;
            }

            // Subtle scene quest guide pill right below the scene title bar (clear of trigger.png)
            var guidePill = store.PlaceSpriteAt(sceneHudLayer, "tooltip", 368f, 88f, 550f, 46f, preserveAspect: false, raycast: false);
            if (guidePill != null) guidePill.type = Image.Type.Sliced;
            guideHintLabel = store.Label(sceneHudLayer, "", 384f, 90f, 518f, 42f, 20,
                QuestAssetStore.Hex(0xfff0b0), TextAnchor.MiddleLeft, true, QuestAssetStore.Hex(0x1b2438));
        }

        void UpdateSceneHud()
        {
            if (sceneTitleLabel != null)
                sceneTitleLabel.text = SceneDisplayNames.TryGetValue(currentScene, out var n) ? n : currentScene;
            if (returnSquareBtn != null)
                returnSquareBtn.SetActive(currentScene != "square");

            if (guideHintLabel != null)
            {
                bool done = QuestService.IsQuestCompleted(save, 395);
                string expected = ResolveTask395ExpectedScene(out bool accepted, out _);
                if (done)
                    guideHintLabel.text = "《第五个伙伴阿瑞》已完成（按 J 或点右上角图标打开任务面板）";
                else if (!accepted)
                    guideHintLabel.text = currentScene == "square"
                        ? "任务 395：点击广场右侧【叮叮】头顶感叹号接取任务"
                        : "任务 395 尚未接取，点击「返回广场」找【叮叮】接取";
                else if (expected == currentScene)
                    guideHintLabel.text = expected == "lostland"
                        ? "任务 395 进行中：点击失落之地【小诺】继续剧情"
                        : "任务 395 进行中：点击神秘森林【小诺】继续剧情";
                else
                    guideHintLabel.text = $"任务 395 正在【{(SceneDisplayNames.TryGetValue(expected, out var en) ? en : expected)}】进行中";
            }
        }

        string ResolveTask395ExpectedScene(out bool isAccepted, out int expectedNpc)
        {
            isAccepted = false;
            expectedNpc = 7;
            if (save?.MainQuest?.StoryBookmarks != null && save.MainQuest.StoryBookmarks.TryGetValue(395, out var mark)
                && mark != null && !string.IsNullOrEmpty(mark.Node))
            {
                isAccepted = true;
                if (mark.Node.Contains("#xiaoNuoTalk") || mark.Node.Contains("#after395Mv2"))
                {
                    expectedNpc = mark.Node.StartsWith("13#", StringComparison.Ordinal) ? 13 : 188;
                    return "secretforest";
                }
                expectedNpc = 188;
                return "lostland";
            }
            return "square";
        }

        static string NormalizeSceneId(string mapId) => mapId switch
        {
            "aoqi_square" => "square",
            "" or null => "square",
            _ => mapId
        };
    }
}
