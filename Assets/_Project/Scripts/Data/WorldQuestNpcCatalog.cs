using System.Collections.Generic;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public enum WorldNpcMarkerKind { None, Exclaim, Question }

    public readonly struct WorldNpcQuestState
    {
        public int QuestId { get; }
        public WorldNpcMarkerKind Marker { get; }
        public bool HasQuest => QuestId > 0;
        public bool HasMarker => QuestId > 0 && Marker != WorldNpcMarkerKind.None;

        public WorldNpcQuestState(int questId, WorldNpcMarkerKind marker)
        {
            QuestId = questId;
            Marker = marker;
        }
    }

    public sealed class WorldQuestNpcDef
    {
        public int NpcId { get; set; }
        public string Name { get; set; }
        public string MapId { get; set; }
        public string FlashScene { get; set; }
        public string BodyKey { get; set; }
        public bool RenderNameplate { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float HitWidth { get; set; }
        public float HitHeight { get; set; }
        [JsonProperty("questIds", Required = Required.DisallowNull)]
        public List<int> QuestIds { get; set; } = new();
    }

    public sealed class WorldQuestNpcCatalog
    {
        [JsonProperty("npcs", Required = Required.Always)]
        public List<WorldQuestNpcDef> Npcs { get; set; } = new();

        public static WorldQuestNpcCatalog Parse(string json)
        {
            var catalog = JsonConvert.DeserializeObject<WorldQuestNpcCatalog>(json,
                new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error })
                ?? throw new JsonException("Missing world quest NPC catalog.");
            foreach (var npc in catalog.Npcs)
                if (npc == null || npc.NpcId <= 0 || string.IsNullOrWhiteSpace(npc.MapId)
                    || string.IsNullOrWhiteSpace(npc.Name))
                    throw new JsonException("World quest NPC requires a positive npcId, mapId and name.");
            return catalog;
        }

        public static string NormalizeToWorldMapId(string sceneOrMapId) => sceneOrMapId switch
        {
            "square" => "aoqi_square",
            "xingshen" => "stargod_hall",
            "petcenter" => "pet_center",
            "hospital" => "pet_hospital",
            _ => sceneOrMapId
        };

        public List<WorldQuestNpcDef> GetNpcsForMap(string mapId)
        {
            string id = NormalizeToWorldMapId(mapId);
            return Npcs.FindAll(npc => npc.MapId == id);
        }

        public WorldQuestNpcDef FindNpcForQuest(int questId) =>
            Npcs.Find(npc => npc.QuestIds.Contains(questId));

        public static WorldNpcQuestState ResolveNpcQuestState(WorldQuestNpcDef npc,
            PlayerSaveProfile save, OfficialQuestCatalog catalog)
        {
            if (save?.MainQuest == null) return default;
            var bookmarks = save.MainQuest.StoryBookmarks;
            WorldNpcQuestState firstAvailable = default;
            foreach (int id in npc.QuestIds)
            {
                if (QuestService.GetQuestStatus(save, catalog, id) != QuestStatus.Available) continue;
                if (bookmarks != null && bookmarks.TryGetValue(id, out var mark) && !string.IsNullOrEmpty(mark?.Node))
                    return new WorldNpcQuestState(id, WorldNpcMarkerKind.Question);
                if (!firstAvailable.HasQuest)
                    firstAvailable = new WorldNpcQuestState(id, WorldNpcMarkerKind.None);
            }
            return firstAvailable;
        }
    }
}
