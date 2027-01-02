using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public enum PetAcquireMode
    {
        WildCapture = 0,
        BossChallenge = 1,
        Starter = 2,
        Evolution = 3
    }

    public sealed class CaptureBallDef
    {
        [JsonProperty("itemId")] public string ItemId { get; set; } = "";
        [JsonProperty("officialItemId")] public int OfficialItemId { get; set; }
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("description")] public string Description { get; set; } = "";
        [JsonProperty("multiplier")] public float Multiplier { get; set; } = 1f;
        [JsonProperty("flatBonusPct")] public int FlatBonusPct { get; set; }
        [JsonProperty("guaranteed")] public bool Guaranteed { get; set; }
        [JsonProperty("goldPrice")] public int GoldPrice { get; set; }
        [JsonProperty("iconKey")] public string IconKey { get; set; } = "";
    }

    public sealed class PetCollectionCatalog
    {
        [JsonProperty("schema")] public int Schema { get; set; } = 1;
        [JsonProperty("balls")] public List<CaptureBallDef> Balls { get; set; } = new();
        [JsonProperty("entries")] public List<PetCollectionEntry> Entries { get; set; } = new();
    }

    public sealed class PetCollectionEntry
    {
        [JsonProperty("unitId")] public int UnitId { get; set; }
        [JsonProperty("officialPetId")] public int OfficialPetId { get; set; }
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("element")] public string Element { get; set; } = "";
        [JsonProperty("role")] public string Role { get; set; } = "";
        [JsonProperty("category")] public string Category { get; set; } = "";
        [JsonProperty("isBossKiller")] public bool IsBossKiller { get; set; }
        [JsonProperty("acquireMode")] public string AcquireModeRaw { get; set; } = "WildCapture";
        [JsonProperty("acquireLabel")] public string AcquireLabel { get; set; } = "";
        [JsonProperty("targetId")] public string TargetId { get; set; } = "";
        [JsonProperty("baseCaptureRatePct")] public int BaseCaptureRatePct { get; set; } = 40;
        [JsonProperty("recommendedPower")] public int RecommendedPower { get; set; } = 3000;
        [JsonProperty("recommendStudy")] public string RecommendStudy { get; set; } = "";
        [JsonProperty("recommendStarGods")] public string RecommendStarGods { get; set; } = "";

        [JsonIgnore]
        public PetAcquireMode AcquireMode => AcquireModeRaw switch
        {
            "BossChallenge" => PetAcquireMode.BossChallenge,
            "Starter" => PetAcquireMode.Starter,
            "Evolution" => PetAcquireMode.Evolution,
            _ => PetAcquireMode.WildCapture
        };
    }

    public sealed class WildEncounterCatalog
    {
        [JsonProperty("schema")] public int Schema { get; set; } = 1;
        [JsonProperty("pityShardsRequired")] public int PityShardsRequired { get; set; } = 10;
        [JsonProperty("habitats")] public List<WildHabitatDef> Habitats { get; set; } = new();
    }

    public sealed class WildHabitatDef
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("region")] public string Region { get; set; } = "";
        [JsonProperty("mapBgAsset")] public string MapBgAsset { get; set; } = "";
        [JsonProperty("description")] public string Description { get; set; } = "";
        [JsonProperty("encounters")] public List<WildEncounterEntry> Encounters { get; set; } = new();
    }

    public sealed class WildEncounterEntry
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("unitId")] public int UnitId { get; set; }
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("element")] public string Element { get; set; } = "";
        [JsonProperty("role")] public string Role { get; set; } = "";
        [JsonProperty("spawnX")] public int SpawnX { get; set; }
        [JsonProperty("spawnY")] public int SpawnY { get; set; }
        [JsonProperty("minLevel")] public int MinLevel { get; set; } = 10;
        [JsonProperty("maxLevel")] public int MaxLevel { get; set; } = 20;
        [JsonProperty("baseCaptureRatePct")] public int BaseCaptureRatePct { get; set; } = 40;
        [JsonProperty("isRare")] public bool IsRare { get; set; }
        [JsonProperty("formationId")] public string FormationId { get; set; } = "P";
        [JsonProperty("escortUnitIds")] public List<int> EscortUnitIds { get; set; } = new();
    }

    public sealed class PetChallengeCatalog
    {
        [JsonProperty("schema")] public int Schema { get; set; } = 1;
        [JsonProperty("topics")] public List<PetChallengeTopicDef> Topics { get; set; } = new();
    }

    public sealed class PetChallengeTopicDef
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("group")] public string Group { get; set; } = "";
        [JsonProperty("rewardUnitId")] public int RewardUnitId { get; set; }
        [JsonProperty("rewardLevel")] public int RewardLevel { get; set; } = 1;
        [JsonProperty("recommendedPower")] public int RecommendedPower { get; set; } = 4000;
        [JsonProperty("summary")] public string Summary { get; set; } = "";
        [JsonProperty("stages")] public List<PetChallengeStageDef> Stages { get; set; } = new();
    }

    public sealed class PetChallengeStageDef
    {
        [JsonProperty("stageId")] public string StageId { get; set; } = "";
        [JsonProperty("title")] public string Title { get; set; } = "";
        [JsonProperty("subtitle")] public string Subtitle { get; set; } = "";
        [JsonProperty("formationId")] public string FormationId { get; set; } = "P";
        [JsonProperty("enemyUnitIds")] public List<int> EnemyUnitIds { get; set; } = new();
        [JsonProperty("enemyLevels")] public List<int> EnemyLevels { get; set; } = new();
        [JsonProperty("isFinalBoss")] public bool IsFinalBoss { get; set; }
        [JsonProperty("bossHpMultiplierBP")] public int BossHpMultiplierBP { get; set; } = 10000;
        [JsonProperty("firstClearGold")] public int FirstClearGold { get; set; } = 1000;
        [JsonProperty("firstClearBallItemId")] public string FirstClearBallItemId { get; set; } = "";
        [JsonProperty("firstClearBallAmount")] public int FirstClearBallAmount { get; set; }
    }

    public sealed class BattleCaptureSummary
    {
        public bool Victory { get; set; }
        public int RoundsElapsed { get; set; }
        public int AllyStartCount { get; set; }
        public int AllyAliveCount { get; set; }
        public bool HasElementAdvantage { get; set; }
        public string AdvantageElementName { get; set; } = "";
        public int AverageAllyHpPct { get; set; } = 100;
    }

    public sealed class CaptureBonusLine
    {
        public string Label { get; set; } = "";
        public string Detail { get; set; } = "";
        public int DeltaPct { get; set; }
        public bool Triggered { get; set; }
    }

    public sealed class CaptureRateBreakdown
    {
        public int BaseRatePct { get; set; }
        public List<CaptureBonusLine> Lines { get; } = new();
        public int FinalChancePct { get; set; }
        public bool IsGuaranteed { get; set; }
        public string BallName { get; set; } = "";
    }

    public sealed class CaptureAttemptResult
    {
        internal PlayerSaveProfile PendingOwner;
        internal string WonEncounterId;
        public int UnitId { get; internal set; }
        public int Level { get; internal set; }
        public string PetName { get; internal set; }
        public string TalentTier { get; internal set; }
        internal int TalentBP;
        public bool Success { get; set; }
        public bool BallConsumed { get; set; }
        public bool OutOfBalls { get; set; }
        public bool IsNewCollection { get; set; }
        public string CreatedInstanceId { get; set; } = "";
        public PetStorageZone? PetDestination { get; set; }
        public int RollValue { get; set; }
        public int FinalChancePct { get; set; }
        public int PityShardsAfter { get; set; }
        public int PityShardsRequired { get; set; } = 10;
        public string Message { get; set; } = "";
    }

    public sealed class BossChallengePanelsLayoutFile
    {
        [JsonProperty("topics")] public List<BossChallengePanelLayout> Topics { get; set; } = new();
    }

    public sealed class BossChallengePanelLayout
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("missingSource")] public string MissingSource { get; set; }
        [JsonProperty("panelBg")] public BossPanelPart PanelBg { get; set; }
        [JsonProperty("closeBtn")] public BossPanelPart CloseBtn { get; set; }
        [JsonProperty("bossPortraitRect")] public BossPanelRect BossPortraitRect { get; set; }
        [JsonProperty("statusAnchor")] public BossPanelRect StatusAnchor { get; set; }
        [JsonProperty("tipAnchor")] public BossPanelRect TipAnchor { get; set; }
        [JsonProperty("stages")] public List<BossStageButtonLayout> Stages { get; set; } = new();
    }

    public sealed class BossPanelRect
    {
        [JsonProperty("x")] public float X { get; set; }
        [JsonProperty("y")] public float Y { get; set; }
        [JsonProperty("w")] public float W { get; set; }
        [JsonProperty("h")] public float H { get; set; }
    }

    public sealed class BossPanelPart
    {
        [JsonProperty("path")] public string Path { get; set; } = "";
        [JsonProperty("x")] public float X { get; set; }
        [JsonProperty("y")] public float Y { get; set; }
        [JsonProperty("w")] public float W { get; set; }
        [JsonProperty("h")] public float H { get; set; }
    }

    public sealed class BossStageButtonLayout
    {
        [JsonProperty("stageIndex")] public int StageIndex { get; set; }
        [JsonProperty("stageId")] public string StageId { get; set; } = "";
        [JsonProperty("btnPath")] public string BtnPath { get; set; } = "";
        [JsonProperty("x")] public float X { get; set; }
        [JsonProperty("y")] public float Y { get; set; }
        [JsonProperty("w")] public float W { get; set; }
        [JsonProperty("h")] public float H { get; set; }
        [JsonProperty("labelX")] public float LabelX { get; set; }
        [JsonProperty("labelY")] public float LabelY { get; set; }
        [JsonProperty("labelW")] public float LabelW { get; set; }
        [JsonProperty("labelH")] public float LabelH { get; set; }
        [JsonProperty("caption")] public string Caption { get; set; } = "";
        [JsonProperty("badgeX")] public float BadgeX { get; set; }
        [JsonProperty("badgeY")] public float BadgeY { get; set; }
    }
}
