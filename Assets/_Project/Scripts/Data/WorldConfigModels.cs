using System;
using System.Collections.Generic;
using Aoqi.Core;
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
    public sealed class WorldMapPortalDef
    {
        [JsonProperty("targetMapId")] public string TargetMapId { get; set; } = "";
        [JsonProperty("label")] public string Label { get; set; } = "";
        [JsonProperty("x")] public float X { get; set; }
        [JsonProperty("y")] public float Y { get; set; }
        [JsonProperty("direction")] public string Direction { get; set; } = "up";
        [JsonProperty("hasTargetSpawn")] public bool HasTargetSpawn { get; set; }
        [JsonProperty("targetSpawnX")] public float TargetSpawnX { get; set; }
        [JsonProperty("targetSpawnY")] public float TargetSpawnY { get; set; }
    }

    [Serializable]
    public sealed class WorldMapDef
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("region")] public string Region { get; set; } = "";
        [JsonProperty("category")] public string Category { get; set; } = "island";
        [JsonProperty("parentMapId")] public string ParentMapId { get; set; } = "";
        [JsonProperty("unlocked")] public bool Unlocked { get; set; }
        [JsonProperty("bgAsset")] public string BgAsset { get; set; } = "";
        [JsonProperty("obsAsset")] public string ObsAsset { get; set; } = "";
        [JsonProperty("bgmAsset")] public string BgmAsset { get; set; } = "";
        [JsonProperty("description")] public string Description { get; set; } = "";
        [JsonProperty("spawnX")] public float SpawnX { get; set; }
        [JsonProperty("spawnY")] public float SpawnY { get; set; } = -2.0f;
        [JsonProperty("portals")] public List<WorldMapPortalDef> Portals { get; set; } = new();
    }

    public static class WorldConfigReader
    {
        public static WorldMapCatalog ParseMapCatalog(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new WorldMapCatalog();
            return JsonConvert.DeserializeObject<WorldMapCatalog>(json) ?? new WorldMapCatalog();
        }

        public static UnitCatalog ParseCombinedRoster(string baseRosterJson, params string[] overlayJsons)
        {
            var catalog = CatalogReader.Parse(baseRosterJson);
            if (overlayJsons != null)
            {
                for (int i = 0; i < overlayJsons.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(overlayJsons[i]))
                        catalog = CatalogReader.Merge(catalog, overlayJsons[i]);
                }
            }
            return catalog;
        }
    }
}
