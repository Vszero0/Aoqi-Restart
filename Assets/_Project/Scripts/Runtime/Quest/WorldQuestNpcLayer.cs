using System;
using System.Collections.Generic;
using Aoqi.Data;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Aoqi.Runtime.Quest
{
    internal sealed class WorldQuestNpcLayer : IDisposable
    {
        readonly RectTransform layer;
        readonly WorldQuestNpcCatalog catalog;
        readonly QuestPanelController panel;
        readonly Action onInteractionOpened;
        readonly Action saveProgress;
        readonly Action<int, RectTransform> bindSign;
        readonly List<(RectTransform rect, Vector2 origin)> markers = new();

        public WorldQuestNpcLayer(RectTransform stageRoot, WorldQuestNpcCatalog catalog,
            QuestPanelController panel, Action onInteractionOpened, Action<int, RectTransform> bindSign, Action saveProgress)
        {
            this.saveProgress = saveProgress;
            this.catalog = catalog;
            this.bindSign = bindSign;
            this.panel = panel;
            this.onInteractionOpened = onInteractionOpened;
            layer = QuestAssetStore.Node(stageRoot, "WorldQuestNpcLayer", 0, 0,
                QuestAssetStore.StageWidth, QuestAssetStore.StageHeight);
            layer.SetAsFirstSibling();
        }

        public void Refresh(string mapId, PlayerSaveProfile save)
        {
            markers.Clear();
            foreach (Transform child in layer)
            {
                if (!child.gameObject.activeSelf) continue;
                child.gameObject.SetActive(false);
                Object.Destroy(child.gameObject);
            }

            foreach (var npc in catalog.GetNpcsForMap(mapId))
            {
                var state = WorldQuestNpcCatalog.ResolveNpcQuestState(npc, save, panel.Catalog);
                bool permanent = npc.NpcId == 7 || npc.NpcId == 21;
                if (!permanent && !state.HasQuest && string.IsNullOrEmpty(npc.BodyKey)) continue;
                Spawn(npc, state, () =>
                {
                    int id = state.HasQuest ? state.QuestId : LatestCompleted(npc, save);
                    if (id > 0) panel.InteractWithWorldNpc(id, mapId, npc.NpcId);
                    else panel.GreetWorldNpc(npc.NpcId == 21 ? "龙迪" : npc.Name);
                    if (permanent && DailyDiamondTaskService.RecordEvent(save,
                        npc.NpcId == 7 ? DailyTaskKind.TalkDing : DailyTaskKind.TalkDragon))
                        saveProgress?.Invoke();
                    onInteractionOpened?.Invoke();
                });
            }
        }

        static int LatestCompleted(WorldQuestNpcDef npc, PlayerSaveProfile save)
        {
            var completed = save?.MainQuest?.CompletedQuestIds;
            if (completed == null) return 0;
            int latest = -1, questId = 0;
            foreach (int id in npc.QuestIds)
            {
                int index = completed.LastIndexOf(QuestService.QuestKey(id));
                if (index <= latest) continue;
                latest = index;
                questId = id;
            }
            return questId;
        }

        void Spawn(WorldQuestNpcDef npc, WorldNpcQuestState state, Action click)
        {
            var store = panel.Store;
            bool hasBody = !string.IsNullOrEmpty(npc.BodyKey);
            var body = hasBody ? store.Entry(npc.BodyKey) : null;
            float w = body?.W ?? npc.HitWidth;
            float h = body?.H ?? npc.HitHeight;
            var root = QuestAssetStore.Node(layer, $"WorldNpc_{npc.NpcId}", npc.X - w / 2, npc.Y - h, w, h);
            if (hasBody)
            {
                // Flatten the standing sprite's alpha silhouette at the foot anchor.
                var shadow = store.PlaceSpriteAt(root, npc.BodyKey, w * .15f, h - 14, w * .7f, 22, preserveAspect: false);
                if (shadow != null) shadow.color = new Color(0, 0, 0, .22f);
                var image = store.PlaceSpriteAt(root, npc.BodyKey, 0, 0, w, h, raycast: true);
                if (image != null) store.BindClick(image, click);
                if (npc.RenderNameplate)
                {
                    float left = (w - 148) / 2;
                    var plate = store.PlaceSpriteAt(root, "ui_npc_name", left, h + 4, 148, 38, preserveAspect: false);
                    if (plate != null) plate.type = Image.Type.Sliced;
                    store.Label(root, npc.Name, left, h + 4, 148, 38, 22, Color.white,
                        TextAnchor.MiddleCenter, true, QuestAssetStore.Hex(0x0c2c66));
                }
            }
            else
            {
                store.PlaceHitbox(root, "NpcHitbox", 0, 0, w, h, click);
                // Pointer enter/exit bubbles to the common parent of the hitbox and marker.
                bindSign(npc.NpcId, root);
            }

            if (!state.HasMarker) return;
            string key = state.Marker == WorldNpcMarkerKind.Question ? "ui_mark_question" : "ui_mark_exclaim";
            var entry = store.Entry(key);
            if (entry == null) return;
            float mw = entry.W * .82f, mh = entry.H * .82f;
            var mark = store.PlaceSpriteAt(root, key, (w - mw) / 2, -mh - 8, mw, mh, raycast: true);
            if (mark == null) return;
            store.BindClick(mark, click);
            markers.Add((mark.rectTransform, mark.rectTransform.anchoredPosition));
        }

        public void Tick()
        {
            float offset = Mathf.Sin(Time.unscaledTime * 4.5f) * 6f;
            foreach (var (rect, origin) in markers)
                rect.anchoredPosition = origin + Vector2.up * offset;
        }

        public void Dispose()
        {
            if (layer != null) Object.Destroy(layer.gameObject);
        }
    }
}
