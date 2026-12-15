using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    [Serializable]
    public sealed class WorldMapCatalog
    {
        [JsonProperty("schema")] public int Schema { get; set; } = 2;
        [JsonProperty("defaultMapId")] public string DefaultMapId { get; set; } = "aoqi_square";
        [JsonProperty("maps")] public List<WorldMapDef> Maps { get; set; } = new();

        public WorldMapDef FindById(string mapId)
        {
            if (string.IsNullOrEmpty(mapId) || Maps == null) return null;
            for (int i = 0; i < Maps.Count; i++)
            {
                if (string.Equals(Maps[i].Id, mapId, StringComparison.Ordinal))
                    return Maps[i];
            }
            return null;
        }
    }

    [Serializable]
    public sealed class WorldMapDef
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("region")] public string Region { get; set; } = "";
        [JsonProperty("category")] public string Category { get; set; } = "island";
        [JsonProperty("unlocked")] public bool Unlocked { get; set; }
        [JsonProperty("bgAsset")] public string BgAsset { get; set; } = "";
        [JsonProperty("obsAsset")] public string ObsAsset { get; set; } = "";
        [JsonProperty("bgmAsset")] public string BgmAsset { get; set; } = "";
        [JsonProperty("description")] public string Description { get; set; } = "";
        [JsonProperty("spawnX")] public float SpawnX { get; set; }
        [JsonProperty("spawnY")] public float SpawnY { get; set; } = -2.0f;
    }

    [Serializable]
    public sealed class SaveSlotData
    {
        [JsonProperty("slotIndex")] public int SlotIndex { get; set; }
        [JsonProperty("playerName")] public string PlayerName { get; set; } = "小奥奇";
        [JsonProperty("gender")] public int Gender { get; set; } // 0 = boy, 1 = girl
        [JsonProperty("currentMapId")] public string CurrentMapId { get; set; } = "aoqi_square";
        [JsonProperty("gold")] public int Gold { get; set; } = 10000;
        [JsonProperty("questSummary")] public string QuestSummary { get; set; } = "序章 · 探索奥奇广场";
        [JsonProperty("lastPlayedUtc")] public string LastPlayedUtc { get; set; } = "";
    }

    public static class WorldConfigReader
    {
        public static WorldMapCatalog ParseMapCatalog(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new WorldMapCatalog();
            return JsonConvert.DeserializeObject<WorldMapCatalog>(json) ?? new WorldMapCatalog();
        }
    }
}
