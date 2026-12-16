using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public enum QuestStatus { Locked, Available, Completed }

    public sealed class OfficialQuestCatalog
    {
        [JsonProperty("source")] public string Source { get; set; } = "";
        [JsonProperty("regions")] public List<OfficialRegionDef> Regions { get; set; } = new();
        [JsonProperty("quests")] public List<OfficialQuestDef> Quests { get; set; } = new();
        [JsonProperty("globalMilestones")] public List<int> GlobalMilestones { get; set; } = new();
        [JsonProperty("globalFrames")] public List<int> GlobalFrames { get; set; } = new();
        [JsonProperty("globalRewardLabels")] public List<string> GlobalRewardLabels { get; set; } = new();
        [JsonProperty("head")] public OfficialHeadConfig Head { get; set; } = new();
        [JsonProperty("alwaysAvailable")] public List<int> AlwaysAvailable { get; set; } = new();
    }

    public sealed class OfficialHeadConfig
    {
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("questIds")] public List<int> QuestIds { get; set; } = new();
        [JsonProperty("movie")] public string Movie { get; set; } = "";
        [JsonProperty("completedMovie")] public string CompletedMovie { get; set; } = "";
    }

    public sealed class OfficialRegionDef
    {
        [JsonProperty("id")] public int Id { get; set; }
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("milestones")] public List<int> Milestones { get; set; } = new();
        [JsonProperty("rewardLabels")] public List<string> RewardLabels { get; set; } = new();
        [JsonProperty("scenes")] public List<OfficialSceneDef> Scenes { get; set; } = new();
    }

    public sealed class OfficialSceneDef
    {
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("chapters")] public List<OfficialChapterDef> Chapters { get; set; } = new();
    }

    public sealed class OfficialChapterDef
    {
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("linear")] public bool Linear { get; set; }
        [JsonProperty("questIds")] public List<int> QuestIds { get; set; } = new();
    }

    public sealed class OfficialQuestDef
    {
        [JsonProperty("id")] public int Id { get; set; }
        [JsonProperty("definedTaskId")] public int DefinedTaskId { get; set; }
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("prerequisites")] public List<int> Prerequisites { get; set; } = new();
        [JsonProperty("poster")] public string Poster { get; set; } = "";
        [JsonProperty("icon")] public string Icon { get; set; } = "";
        [JsonProperty("showBonus")] public bool ShowBonus { get; set; }
        [JsonProperty("showFinishMovie")] public bool ShowFinishMovie { get; set; }
        [JsonProperty("dialogue")] public List<OfficialDialogueLine> Dialogue { get; set; } = new();
        [JsonProperty("rewards")] public List<OfficialRewardItem> Rewards { get; set; } = new();
    }

    public sealed class OfficialDialogueChoice
    {
        [JsonProperty("str")] public string Text { get; set; } = "";
        [JsonProperty("starterId")] public string StarterId { get; set; } = "";
        [JsonProperty("taskKey")] public string TaskKey { get; set; } = "";
        [JsonProperty("talk")] public string Talk { get; set; } = "";
    }

    public sealed class OfficialDialogueLine
    {
        [JsonProperty("speaker")] public string Speaker { get; set; } = "";
        [JsonProperty("npc")] public int Npc { get; set; }
        [JsonProperty("text")] public string Text { get; set; } = "";
        [JsonProperty("choices")] public List<OfficialDialogueChoice> Choices { get; set; } = new();
        [JsonProperty("comic")] public string Comic { get; set; }
    }

    public sealed class OfficialRewardItem
    {
        [JsonProperty("icon")] public string Icon { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("description")] public string Description { get; set; } = "";
        [JsonProperty("amount")] public int Amount { get; set; } = 1;
        [JsonProperty("quality")] public int Quality { get; set; } = 1;
    }

    public sealed class QuestLayoutCatalog
    {
        [JsonProperty("width")] public int Width { get; set; } = 1920;
        [JsonProperty("height")] public int Height { get; set; } = 1120;
        [JsonProperty("assets")] public List<QuestAssetEntry> Assets { get; set; } = new();
        [JsonProperty("rateOrigins")] public List<QuestRateOrigin> RateOrigins { get; set; } = new();
        [JsonProperty("sceneTitles")] public Dictionary<string, string> SceneTitles { get; set; } = new();
        [JsonProperty("movieSources")] public List<QuestMovieSource> MovieSources { get; set; } = new();
        [JsonProperty("slots")] public List<List<QuestSlotPos>> Slots { get; set; } = new();
        [JsonProperty("menu")] public QuestMenuMetrics Menu { get; set; } = new();
        [JsonProperty("talk")] public QuestTalkMetrics Talk { get; set; } = new();
        [JsonProperty("digits")] public QuestDigitMetrics Digits { get; set; } = new();
        [JsonProperty("posterOrigin")] public float[] PosterOrigin { get; set; } = { 856f, 166f };
    }

    public sealed class QuestAssetEntry
    {
        [JsonProperty("key")] public string Key { get; set; } = "";
        [JsonProperty("path")] public string Path { get; set; } = "";
        [JsonProperty("external")] public bool External { get; set; }
        [JsonProperty("source")] public string Source { get; set; } = "";
        [JsonProperty("x")] public float X { get; set; }
        [JsonProperty("y")] public float Y { get; set; }
        [JsonProperty("w")] public int W { get; set; }
        [JsonProperty("h")] public int H { get; set; }
        [JsonProperty("frame")] public int Frame { get; set; }
    }

    public sealed class QuestRateOrigin
    {
        [JsonProperty("id")] public int Id { get; set; }
        [JsonProperty("page")] public int Page { get; set; } = 1;
        [JsonProperty("x")] public float X { get; set; }
        [JsonProperty("y")] public float Y { get; set; }
    }

    public sealed class QuestMovieSource
    {
        [JsonProperty("source")] public string Source { get; set; } = "";
        [JsonProperty("frameCount")] public int FrameCount { get; set; }
        [JsonProperty("fps")] public float Fps { get; set; } = 24f;
        [JsonProperty("videoPath")] public string VideoPath { get; set; } = "";
    }

    public sealed class QuestSlotPos
    {
        [JsonProperty("x")] public float X { get; set; }
        [JsonProperty("y")] public float Y { get; set; }
    }

    public sealed class QuestMenuMetrics
    {
        [JsonProperty("x")] public float X { get; set; } = 237.3f;
        [JsonProperty("y")] public float Y { get; set; } = 165.3f;
        [JsonProperty("width")] public float Width { get; set; } = 587.7f;
        [JsonProperty("height")] public float Height { get; set; } = 603f;
        [JsonProperty("sceneY")] public float SceneY { get; set; } = 20f;
        [JsonProperty("chapterY")] public float ChapterY { get; set; } = 64.9f;
        [JsonProperty("rowY")] public float RowY { get; set; } = 62.4f;
        [JsonProperty("rowStep")] public float RowStep { get; set; } = 59.9f;
        [JsonProperty("chapterGap")] public float ChapterGap { get; set; } = 12f;
        [JsonProperty("iconX")] public float IconX { get; set; } = 100.5f;
        [JsonProperty("iconY")] public float IconY { get; set; } = 30.9f;
        [JsonProperty("textX")] public float TextX { get; set; } = 141f;
        [JsonProperty("textY")] public float TextY { get; set; } = 18.9f;
    }

    public sealed class QuestTalkMetrics
    {
        [JsonProperty("nameX")] public float NameX { get; set; } = 497.1f;
        [JsonProperty("nameY")] public float NameY { get; set; } = 812f;
        [JsonProperty("textX")] public float TextX { get; set; } = 530.7f;
        [JsonProperty("textY")] public float TextY { get; set; } = 866f;
        [JsonProperty("width")] public float Width { get; set; } = 1207.8f;
        [JsonProperty("choiceX")] public float ChoiceX { get; set; } = 532f;
        [JsonProperty("choiceY")] public float ChoiceY { get; set; } = 950f;
        [JsonProperty("choiceStep")] public float ChoiceStep { get; set; } = 60f;
    }

    public sealed class QuestDigitMetrics
    {
        [JsonProperty("currentX")] public float CurrentX { get; set; } = 194.7f;
        [JsonProperty("totalX")] public float TotalX { get; set; } = 284.3f;
        [JsonProperty("globalY")] public float GlobalY { get; set; } = 1027f;
        [JsonProperty("regionX")] public float RegionX { get; set; } = 311.3f;
        [JsonProperty("regionY")] public float RegionY { get; set; } = 834f;
        [JsonProperty("progressX")] public float ProgressX { get; set; } = 560.7f;
        [JsonProperty("progressY")] public float ProgressY { get; set; } = 810.5f;
        [JsonProperty("needX")] public float NeedX { get; set; } = 489.1f;
        [JsonProperty("needY")] public float NeedY { get; set; } = 898.7f;
        [JsonProperty("needStep")] public float NeedStep { get; set; } = 70f;
    }

    public readonly struct RegionQuestStats
    {
        public int Completed { get; }
        public int Total { get; }
        public int Percent => Total <= 0 ? 0 : Completed * 100 / Total;

        public RegionQuestStats(int completed, int total) => (Completed, Total) = (completed, total);
    }

    public readonly struct MainQuestRecommendation
    {
        public OfficialRegionDef Region { get; }
        public OfficialQuestDef Quest { get; }
        public bool IsHeadPhase { get; }
        public int PhaseCompleted { get; }
        public int PhaseTotal { get; }
        public bool HasTarget => Region != null && Quest != null;

        public MainQuestRecommendation(OfficialRegionDef region, OfficialQuestDef quest, bool isHeadPhase, int phaseCompleted, int phaseTotal)
        {
            Region = region;
            Quest = quest;
            IsHeadPhase = isHeadPhase;
            PhaseCompleted = phaseCompleted;
            PhaseTotal = phaseTotal;
        }
    }
}
