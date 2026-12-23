using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace Aoqi.Data
{
    public sealed class StoryBookmark
    {
        public string Node = "";
        public int StepsDone;
    }

    public sealed class StoryNode
    {
        public string Kind, Speaker;
        public int Npc;
        public bool SceneEntry;
        public List<string> Children = new();
        public Dictionary<string,string> Attrs = new();
        public string Get(string key) => Attrs.TryGetValue(key, out var value) ? value : "";
    }

    public sealed class StoryIndexItem
    {
        public int Id;
        public string Title, Kind;
        public string OfficialType = "";
        public int OfficialState;
        public string SubCategory = "";
        public string EntryScene = "";
        public int EntryNpc;
        public string EntryNpcName = "";
        public bool HasPoster;
        public int Count;
        public List<int> Prerequisites = new();
    }

    public readonly struct StoryGateInfo
    {
        public string Kind { get; }
        public int MonsterId { get; }
        public string Scene { get; }
        public string Summary { get; }
        public bool IsBattle => Kind == "fight";

        public StoryGateInfo(string kind, string summary, int monsterId = 0, string scene = "")
        {
            Kind = kind ?? "event";
            Summary = summary ?? "";
            MonsterId = monsterId;
            Scene = scene ?? "";
        }
    }

    public sealed class QuestStory
    {
        // === SECTION MAP === Parsing & era filter | AS3 transitions & gates | Next | Flash rich text
        public int Id;
        public string Entry;
        public List<int> Steps = new();
        public Dictionary<string, StoryNode> Nodes = new();
        public Dictionary<string, Dictionary<string,string>> Events = new();

        public static QuestStory Parse(string text, int expectedId)
        {
            var story = JsonConvert.DeserializeObject<QuestStory>(text);
            if (story == null || story.Id != expectedId || string.IsNullOrEmpty(story.Entry)
                || !story.Nodes.ContainsKey(story.Entry))
                throw new JsonException("Invalid story entry " + expectedId);
            return story;
        }

        public static List<StoryIndexItem> Candidates(string text) =>
            JsonConvert.DeserializeObject<List<StoryIndexItem>>(text).FindAll(x => x.Kind == "candidate" || x.Kind == "fragment");

        public static void LimitEra(OfficialQuestCatalog catalog, int lastId)
        {
            catalog.Quests.RemoveAll(q => q.Id > lastId);
            var valid = new HashSet<int>(catalog.Quests.Select(q => q.Id));
            foreach (var region in catalog.Regions)
            {
                foreach (var scene in region.Scenes)
                {
                    foreach (var chapter in scene.Chapters)
                        chapter.QuestIds.RemoveAll(id => !valid.Contains(id));
                    scene.Chapters.RemoveAll(ch => ch.QuestIds.Count == 0);
                }
                region.Scenes.RemoveAll(s => s.Chapters.Count == 0);
            }
            catalog.Regions.RemoveAll(r => r.Scenes.Count == 0);
        }

        // AS3-verified pure dialogue/cutscene/step action transitions (never skips real battles or interactive minigames).
        static readonly Dictionary<string,string> Actions = new()
        {
            // Task 4: 乔乔村的宝藏（上）
            ["4:task2step1"] = "13#4_2#qiqi",
            ["4:task2step2"] = "14#4_3#library",
            ["4:task3step1"] = "14#4_3#aftermovie",
            ["4:task3step2"] = "14#4_3#afterreadnews",
            ["4:choose1"] = "14#4_3#afterchoose1",
            ["4:choose2"] = "14#4_3#afterchoose2",
            ["4:choose3"] = "14#4_3#afterchoose3",
            ["4:findmsg"] = "13#4_3#afterfindmsg",
            ["4:task3step3"] = "2#4_4#itemshop",
            ["4:findlele"] = "13#4_4#qiqitips",
            ["4:tipsover"] = "3#4_5#hospital",
            ["4:gotofind"] = "13#4_5#qiqitalk",
            ["4:qiqiend"] = "8#4_6#windbellcrossing",
            ["4:taskfin"] = "",
            // Task 5: 乔乔村的宝藏（下）
            ["5:onTask5_2Start"] = "32#5_2#childhood",
            ["5:Task5_3ShowTips"] = "13#5_3#childhood2",
            ["5:onTask5_3Movie2"] = "33#5_3#childhood",
            ["5:showPic"] = "13#5_3#afterShowPic",
            ["5:linlinqi"] = "33#5_3#beforeMendRobot",
            ["5:onTask5_3Movie3"] = "13#5_3#afterMoive3",
            ["5:Task5_4showTips"] = "34#5_4#quarrel",
            ["5:onTask5_4Movie2"] = "31#5_5#beforefight",
            ["5:returnBeforeFight"] = "20#5_5#returnBeforeFight",
            ["5:FightWinPanelFin"] = "13#5_6#qianqiancun1",
            ["5:showGoldPic"] = "13#5_6#afterOpenPic",
            ["5:Task5_7showTips"] = "13#5_7#aoqiclass",
            ["5:Task5_8showTips"] = "11#5_8#beforeopen1",
            ["5:llqtalk"] = "2#5_8#beforeopen2",
            ["5:jieluntalk"] = "9#5_8#beforeopen3",
            ["5:leletalk"] = "3#5_8#beforeopen4",
            ["5:Task5_9showTips"] = "12#5_9#xiuluo",
            ["5:onTask5_9Movie"] = "3#5_9#afterMovie",
            ["5:Task5_10showTips"] = "3#5_10#lele1",
            ["5:OpenPaper1"] = "2#5_10#openPaper1_2",
            ["5:OpenPaper2"] = "13#5_10#openPaper2",
            ["5:Task5_11showTips"] = "3#5_11#lele2",
            ["5:OpenPaper3"] = "13#5_11#openPaper3",
            ["5:onTask5_11Movie"] = "13#5_11#afterMovie",
            ["5:Task5_12showTips"] = "3#5_12#lele3",
            ["5:OpenPaper4"] = "11#5_12#OpenPaper4",
            ["5:onTask5_12Movie"] = "",
            // Task 14: 气势与超杀技
            ["14:showLeLeTalk"] = "4#14_1#petcenter",
            ["14:showMovieBaBu"] = "4#14_1#endMovieBaBu",
            ["14:showGotoAcademy"] = "39#14_2#academy",
            ["14:showMovieMiJi"] = "39#14_2#endMovieMiji",
            ["14:showMovieBaBuBianShen"] = "39#14_3#academy",
            ["14:showMovieQiShi"] = "13#14_3#endMovieQiShi",
            ["14:gotoPetcenter"] = "4#14_5#petcenter",
            ["14:showBaBuToLeFei"] = "4#14_5#petBagHasBaBu",
            // Task 49: 仰望星空（上）
            ["49:task49begin"] = "7#49_2#square",
            ["49:weekly"] = "7#49_2#afterweekly",
            ["49:findJL"] = "9#49_3#arena",
            ["49:playswordqueen"] = "13#49_3#afterswordqueen",
            ["49:gotofallingstargrass"] = "50#49_4#lingertalk",
            ["49:petlinger"] = "50#49_5#fallingstargrass",
            ["49:lingermemory"] = "50#49_5#afterlingermemory",
            ["49:swordstonememory"] = "13#49_6#swordstone",
            ["49:storyhugestone"] = "13#49_7#swordstone",
            ["49:auroranight"] = "",
            // Task 51: 仰望星空（下）
            ["51:showMovieShiShiLeave"] = "13#51_1#endMovieShiShiLeave",
            ["51:showClickTips"] = "13#51_1#endMovieShiShiGoToGrass",
            ["51:showGoTips"] = "13#51_2#endMovieShiShiGotoGrassMaze",
            ["51:showGotoGrassMazeTips"] = "57#51_3#endMovieShiShiTalkToXingChen",
            ["51:showFengYinXingChen"] = "13#51_3#endFengYinXingChen",
            ["51:showMovieShiYiShouLeave"] = "58#51_4#grassmaze",
            ["51:gotoScenePartThree"] = "59#51_5#grassmaze",
            ["51:showMovieXingChenWake"] = "13#51_5#endMovieXingChenWake",
            ["51:showMovieShiShiAndXingChen"] = "13#51_6#endMovieShiShiAndXingChen",
            ["51:showMovieSoulBridge"] = "60#51_6#endMovieXingChenJianDing",
            ["51:showXingChenTalk"] = "62#51_7#xingkong",
            ["51:showMovieToConstructStone"] = "13#51_7#endMovieBuildStone",
            ["51:showMovieDingDingDecision"] = "",
            // Task 54: 新生罗恩 (full pure-story chain before & after LuoEn fight #28)
            ["54:talkToLuoEn"] = "56#54_1#formationcenter",
            ["54:giftMovie"] = "56#54_2#formationcenter",
            ["54:blessMovie"] = "13#54_2#nb_luoen",
            ["54:showGoToItemShopDialog"] = "2#54_3#itemshop",
            ["54:luoenComic"] = "2#54_3#afterluoencomic",
            ["54:showGoToFallingstargrassDialog"] = "52#54_4#fallingstargrass",
            ["54:ssAndLeComic"] = "52#54_4#afterssandlecomic",
            ["54:showGoToFormationCenterDialog"] = "5#54_5#formationcenter",
            ["54:showGoToTacticalZone"] = "55#54_6#tacticalzone",
            ["54:showAllStartsTips"] = "55#54_6#aftertips",
            ["54:end"] = "",
            // Task 123: 传说中的精灵(一) (full pure-story chain before & after MingDao fight #42)
            ["123:taskBegin"] = "55#123_1#center",
            ["123:showMovieTheFighting"] = "9#123_1#endMovieTheFighting",
            ["123:showMovieHearTheNews"] = "99#123_1#endMovieHearTheNews",
            ["123:showMovieGetTheBook"] = "55#123_2#endMovieGetTheBook",
            ["123:showComicLuoSa"] = "99#123_2#endComicLuoSa",
            ["123:showMovieXinGe"] = "55#123_2#endMovieXinGe",
            ["123:showMovieTheDetermination"] = "106#123_3#endMovieTheDetermination",
            ["123:showNpcTalk"] = "106#123_4#cryingcliff",
            ["123:showMovieMingDaoFightAnSha"] = "106#123_4#endMovieMingDaoFightAnSha",
            ["123:showMovieMemory"] = "",
            // Task 130: 传说中的精灵(二)
            ["130:taskBegin"] = "106#130_1#cryingcliff",
            ["130:showComicThunderTower"] = "106#130_1#endComicThunderTower",
            ["130:showMovieThunderRoad"] = "55#130_2#thunderroad",
            ["130:showMovieBossComeOut"] = "106#130_3#cryingcliff",
            ["130:showComicXinGeTraining"] = "55#130_3#endComicXinGeTraining",
            ["130:showMovieMagicBox"] = "106#130_3#endMovieMagicBox",
            ["130:showMovieXinGeComeOut"] = "55#130_5#endMovieXinGeComeOut",
            ["130:showNextStepTalk"] = "114#130_6#thundergodroom",
            ["130:showMovieComplaint"] = "114#130_6#endMovieComplaint",
            ["130:showLuoEnTalk"] = "55#130_7#thundergodroom",
            ["130:showMovieThePowerOfTheThunder"] = "55#130_7#endMovieThePowerOfTheThunder",
            ["130:showMovieTheTrick"] = "55#130_7#endMovieTheTrick",
            ["130:showMovieTheTalk"] = "55#130_9#endMovieTheTalk",
            ["130:showMovieLuoSaFightXinGe"] = "55#130_9#endMovieLuoSaFightXinGe",
            ["130:showMovieBeatXiuLuo"] = "12#130_10#endMovieBeatxiuLuo",
            ["130:showMovieCureLuoSa"] = "108#130_10#endMovieCureLuoSa",
            ["130:showMovieTheEnd"] = "",
            // Task 149: 传说中的精灵(三)
            ["149:talk149_1"] = "55#149_1#thundergodroom",
            ["149:showMovieXingGePractice"] = "55#149_1#endMovieXingGePractise",
            ["149:showMovieXingGeSigh"] = "55#149_1#endMovieXingGeSigh",
            ["149:showMovieMingDaoAndAnSha"] = "13#149_1#endMovieMingDaoAndAnSha",
            ["149:finishTask149_1"] = "106#149_2#endMovieMingDaoVSAnSha",
            ["149:showMovieLuoSaCome"] = "55#149_2#endMovieLuoSaCome",
            ["149:finishTask149_2"] = "55#149_3#endMovieConfrontation",
            ["149:showMovieFight"] = "106#149_4#thundergodroom",
            ["149:showMovieXiuLuoCome"] = "12#149_4#endMovieXiuLuoCome",
            ["149:showMovieThreeXingGe"] = "55#149_5#thundergodroom",
            ["149:showMovieXingGeVSXingGe"] = "106#149_5#endMovieXingGeVSXingGe",
            ["149:showMovieProtect"] = "55#149_6#thunderbossroom",
            ["149:showMovieAnShaOpenBox"] = "107#149_6#endMovieAnShaOpenBox",
            ["149:finishTask149_6"] = "106#149_7#thunderbossroom",
            ["149:showMovieXiuLuoComeAgain"] = "13#149_9#endMovieXiuLuoComeAgain",
            ["149:showMovieXingGeCure"] = "108#149_9#endMovieXingGeCure",
            // Task 153: 雷神之匣（上） (up to Karls fight #49 in step 6)
            ["153:talk153_1"] = "114#153_1#square",
            ["153:showMovieThunderBoxDisappear"] = "13#153_2#endMovieThunderBoxDisappear",
            ["153:showMovieDingDingIsThinking"] = "7#153_3#endMovieDingDingIsThinking",
            ["153:showMovieXingGeIsStuck"] = "123#153_4#endMovieXingGeIsStuck",
            ["153:showMovieKarlsAppear"] = "123#153_4#endMovieKarlsAppear",
            ["153:finishTask153_4"] = "124#153_5#endMovieMemoryOfXingGe",
            ["153:finishTask153_5"] = "123#153_6#shenshe",
            ["153:showMovieKarlsLeave"] = "13#153_6#endMovieKarlsLeave",
            ["153:finishTask153_6"] = "124#153_7#shenshe",
            ["153:showMovieForenotice"] = "",
            // Task 155: 雷神之匣（下）
            ["155:comebask"] = "107#155_2#sandcity",
            ["155:playcomebaskmovie"] = "13#155_2#aftercomebackmovie",
            ["155:savexingge"] = "124#155_3#shenshe",
            ["155:playhitlineupmovie"] = "123#155_3#afterhitlineupmovie",
            ["155:playdragonkingmovie"] = "123#155_3#afterdragonkingmovie",
            ["155:playkaersileavemovie"] = "114#155_3#afterkaersileavemovie",
            ["155:resistdragon"] = "48#155_4#shenshe",
            ["155:playdragonfiremovie"] = "13#155_4#afterdragonfiremovie",
            ["155:playbeatbackmovie"] = "9#155_4#afterbeatbackmovie",
            ["155:anyingdadi"] = "13#155_5#afterkaersidialogmovie",
            ["155:sealagain"] = "114#155_6#shadowcliff",
            ["155:playsacrificemovie"] = "127#155_7#shadowcliff",
            ["155:playxinggeluoshamovie"] = "13#155_7#afterxinggeluoshamovie",
            ["155:playlittlexinggeluoshamovie"] = "13#155_7#afterlittlexinggeluoshamovie",
            ["155:playblustermovie"] = "13#155_7#afterblustermovie",
            ["155:direction"] = "13#155_8#shadowcliff",
            ["155:playforenoticemovie"] = "",
            // Task 189: 密码保护大行动 (up to fillininfo password protection form in step 4)
            ["189:gotoacademy"] = "13#189_3#library",
            ["189:playaoqimovie"] = "53#189_3#afteraiqimovie",
            ["189:playstealmovie"] = "54#189_3#afterstealmovie",
            ["189:gotolibrary"] = "14#189_4#library",
            ["189:playpasswordmovie"] = "13#189_4#afterpasswordmovie",
            // Task 279 / 341 / 371 / 395
            ["279:jump"] = "55#279_2#shadowcliff",
            ["341:task341Dialog"] = "247#341_3#taoyuanyabi",
            ["371:371start"] = "261#371_1#lostland",
            ["371:fin"] = "",
            ["395:changeScene395_1"] = "188#395_1#xiaoNuoTalk",
        };

        // AS3-verified finishTask(...) side effects embedded inside action handlers.
        static readonly Dictionary<string, string> ActionStepFinishes = new()
        {
            ["4:task2step2"] = "4_2",
            ["4:task3step3"] = "4_3",
            ["4:tipsover"] = "4_4",
            ["4:qiqiend"] = "4_5",
            ["4:taskfin"] = "4_7",
            ["5:onTask5_2Start"] = "5_1",
            ["5:Task5_3ShowTips"] = "5_2",
            ["5:Task5_4showTips"] = "5_3",
            ["5:onTask5_4Movie2"] = "5_4",
            ["5:FightWinPanelFin"] = "5_5",
            ["5:Task5_7showTips"] = "5_6",
            ["5:Task5_8showTips"] = "5_7",
            ["5:Task5_9showTips"] = "5_8",
            ["5:Task5_10showTips"] = "5_9",
            ["5:Task5_11showTips"] = "5_10",
            ["5:Task5_12showTips"] = "5_11",
            ["5:onTask5_12Movie"] = "5_12",
            ["14:showGotoAcademy"] = "14_1",
            ["14:showMovieBaBuBianShen"] = "14_2",
            ["49:task49begin"] = "49_1",
            ["49:findJL"] = "49_2",
            ["49:gotofallingstargrass"] = "49_3",
            ["49:petlinger"] = "49_4",
            ["49:swordstonememory"] = "49_5",
            ["49:storyhugestone"] = "49_6",
            ["49:auroranight"] = "49_7",
            ["51:showGoTips"] = "51_1",
            ["51:showGotoGrassMazeTips"] = "51_2",
            ["51:showMovieShiYiShouLeave"] = "51_3",
            ["51:gotoScenePartThree"] = "51_4",
            ["51:showMovieDingDingDecision"] = "51_8",
            ["54:giftMovie"] = "54_1",
            ["54:showGoToItemShopDialog"] = "54_2",
            ["54:showGoToFallingstargrassDialog"] = "54_3",
            ["54:showGoToFormationCenterDialog"] = "54_4",
            ["54:showGoToTacticalZone"] = "54_5",
            ["54:end"] = "54_6",
            ["123:showMovieMemory"] = "123_4",
            ["130:showMovieThunderRoad"] = "130_1",
            ["130:showMovieBossComeOut"] = "130_2",
            ["130:showMovieTheEnd"] = "130_10",
            ["149:finishTask149_1"] = "149_1",
            ["149:finishTask149_2"] = "149_2",
            ["149:showMovieFight"] = "149_3",
            ["149:showMovieThreeXingGe"] = "149_4",
            ["149:showMovieProtect"] = "149_5",
            ["149:finishTask149_6"] = "149_6",
            ["153:finishTask153_4"] = "153_4",
            ["153:finishTask153_5"] = "153_5",
            ["153:finishTask153_6"] = "153_6",
            ["153:showMovieForenotice"] = "153_8",
            ["155:comebask"] = "155_1",
            ["155:savexingge"] = "155_2",
            ["155:resistdragon"] = "155_3",
            ["155:anyingdadi"] = "155_4",
            ["155:sealagain"] = "155_5",
            ["155:playsacrificemovie"] = "155_6",
            ["155:direction"] = "155_7",
            ["155:playforenoticemovie"] = "155_9",
            ["189:gotoacademy"] = "189_2",
            ["189:gotolibrary"] = "189_3",
            ["371:fin"] = "371_7",
        };

        // Exact official AS3 gate metadata for battle & interactive minigame stops.
        static readonly Dictionary<string, StoryGateInfo> KnownGates = new()
        {
            ["4:fight"] = new("fight", "接下来需要进入原版任务战斗（风铃渡口 · 怪物组 #4）。战斗桥接尚未接入，已保存进度。", 4, "windbellcrossing"),
            ["5:Task5_2onStartFight"] = new("fight", "接下来需要进入原版任务战斗（童年乔乔村 · 怪物组 #5）。战斗桥接尚未接入，已保存进度。", 5, "childhood"),
            ["5:Task5_5onStartFight"] = new("fight", "接下来需要进入原版任务战斗（童年乔乔村 · 怪物组 #6）。战斗桥接尚未接入，已保存进度。", 6, "childhood"),
            ["14:showGotoTacticalzone"] = new("minigame", "接下来需要前往阵型教学/检查背包中的巴布（原版引导步骤）。教学桥接尚未接入，已保存进度。"),
            ["49:fightwithlinger"] = new("fight", "接下来需要进入原版任务战斗（落星草地 · 挑战灵儿 #25）。战斗桥接尚未接入，已保存进度。", 25, "fallingstargrass"),
            ["51:challengeShiYiShou"] = new("fight", "接下来需要进入原版任务战斗（草之迷宫 · 挑战失忆兽 #26）。战斗桥接尚未接入，已保存进度。", 26, "grassmaze"),
            ["51:challengeTangLang"] = new("fight", "接下来需要进入原版任务战斗（草之迷宫 · 挑战螳螂 #27）。战斗桥接尚未接入，已保存进度。", 27, "grassmaze"),
            ["54:vsLuoEn"] = new("fight", "接下来需要进入原版任务战斗（阵型中心 · 挑战罗恩 #28）。战斗桥接尚未接入，已保存进度。", 28, "formationcenter"),
            ["123:showMovieMingDaoCome"] = new("fight", "接下来需要播放冥刀登场动画并进入原版任务战斗（泣风崖 · 怪物组 #42）。战斗桥接尚未接入，已保存进度。", 42, "cryingcliff"),
            ["130:"] = new("fight", "接下来需要进入雷霆之路原版任务连战（怪物组 #43~#46）。战斗桥接尚未接入，已保存进度。", 43, "thunderroad"),
            ["149:showPanelSupport"] = new("minigame", "接下来需要完成原版互动玩法「为星格加油」面板。互动小游戏尚未接入，已保存进度。"),
            ["153:fightKarls"] = new("fight", "接下来需要进入原版任务战斗（神社 · 挑战卡尔斯 #49）。战斗桥接尚未接入，已保存进度。", 49, "shenshe"),
            ["155:hitkaersi"] = new("fight", "接下来需要进入原版任务战斗（暗影之崖 · 挑战卡尔斯 #50）。战斗桥接尚未接入，已保存进度。", 50, "shadowcliff"),
            ["189:fillininfo"] = new("minigame", "接下来需要完成原版「密码保护设置」引导面板（单机重制版待适配）。已保存进度。"),
            ["281:281fight"] = new("fight", "接下来需要进入原版任务战斗（暗影之崖 · 终极之战 #69）。战斗桥接尚未接入，已保存进度。", 69, "shadowcliff"),
            ["289:playMovie2"] = new("fight", "接下来需要播放动画并进入原版任务战斗（潜龙湾 · 怪物组 #74）。战斗桥接尚未接入，已保存进度。", 74, "divingdragonbay"),
            ["292:enterFight"] = new("fight", "接下来需要进入原版任务战斗（星神界 · 怪物组 #75）。战斗桥接尚未接入，已保存进度。", 75, "stargodspace"),
            ["350:dialog1"] = new("minigame", "接下来需要完成原版《绝境！神秘少年！》互动对话翻页与结局触发。互动面板尚未接入，已保存进度。"),
            ["354:showGetFlowerPanel"] = new("minigame", "接下来需要完成原版「凝聚六灵之力」采花与射击小游戏。互动小游戏尚未接入，已保存进度。"),
            ["370:finStep370_2"] = new("minigame", "接下来需要完成原版「接星星」小游戏与挑战宵夜（怪物组 #79）。互动与战斗尚未接入，已保存进度。", 79, ""),
            ["371:371_2start"] = new("minigame", "接下来需要完成原版光之空间「ClickRight」按键互动及挑战（怪物组 #80）。互动与战斗尚未接入，已保存进度。", 80, "lightspace"),
            ["371:371_6fight"] = new("fight", "接下来需要进入原版任务战斗（光之空间 · 怪物组 #80）。战斗桥接尚未接入，已保存进度。", 80, "lightspace"),
            ["459:showAnswerQuestion"] = new("minigame", "接下来需要完成原版「小空战气三题问答」互动面板。答题面板尚未接入，已保存进度。"),
            ["465:task465Fight"] = new("fight", "接下来需要进入原版任务战斗（混乱圣城 · 怪物组 #94）。战斗桥接尚未接入，已保存进度。", 94, "disorderholycity"),
        };

        public static StoryGateInfo DescribeGate(int questId, string action)
        {
            string key = questId + ":" + (action ?? "");
            if (KnownGates.TryGetValue(key, out var exact)) return exact;
            if (!string.IsNullOrEmpty(action) && action.IndexOf("fight", StringComparison.OrdinalIgnoreCase) >= 0)
                return new StoryGateInfo("fight", "接下来需要进行原版任务战斗。战斗桥接尚未接入，已保留进度。");
            return new StoryGateInfo("event", "下一步需要尚未接入的场景或原版互动事件。当前进度已保存。");
        }

        public string Media(StoryNode node) =>
            node.Get("movie") != "" ? "movie@" + node.Get("movie") :
            node.Get("comic") != "" ? "comic@" + node.Get("comic") : "";

        public const string End = "!complete", Exit = "!exit", Wait = "!wait";

        // Resolve a selected choice or the current line. Never infer completion from a leaf.
        public string Next(StoryNode node, int done, out int advanced) =>
            Next(node, done, out advanced, out _);

        // A movie/comic callback can supply the gate action (e.g. 350_com1 -> dialog1).
        public string Next(StoryNode node, int done, out int advanced, out string action)
        {
            advanced = done;
            action = node.Get("action");
            if (node.Children.Count > 0)
            {
                if (node.Children.Count == 1 && Nodes[node.Children[0]].Kind == "context")
                    return node.Children[0];
                // Official XML typo (e.g. task 371): unclosed <choice> wraps a sibling <choice>; execute own attrs if present.
                bool hasOwnTransition = node.Kind == "choice" && node.Children.All(k => Nodes[k].Kind == "choice")
                    && (!string.IsNullOrEmpty(node.Get("action")) || !string.IsNullOrEmpty(node.Get("starterId")) || !string.IsNullOrEmpty(node.Get("taskKey")));
                if (!hasOwnTransition) return Wait;
            }
            var talk = node.Get("talk");
            var fallbackTalk = talk;
            var task = node.Get("taskKey");
            var scene = node.Get("loadScene");
            var media = Media(node);
            if (media != "")
            {
                if (!Events.TryGetValue(media, out var evt)) return Wait;
                evt.TryGetValue("after", out var after);
                if (string.IsNullOrEmpty(after) && talk == "" && task == "" && action == "") return Wait;
                after ??= "";
                foreach (var token in after.Split(new[] {'|'}, StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = token.Split('@');
                    if (parts.Length != 2) return Wait;
                    switch (parts[0])
                    {
                        case "loadScene": scene = parts[1]; break;
                        case "talk": talk = parts[1]; break;
                        case "taskKey": task = parts[1]; break;
                        case "action": action = parts[1]; break;
                        case "movie":
                        case "comic": talk = token; break;
                        case "taskTips":
                        case "addNpc":
                        case "removeNpc": break;
                        default: return Wait;
                    }
                }
            }
            // If an event's after="talk@..." targets a missing legacy key (e.g. 341mov6 -> afterMov6), fall back to the node's own talk.
            if (!string.IsNullOrEmpty(talk) && !Nodes.ContainsKey(talk)
                && !string.IsNullOrEmpty(fallbackTalk) && Nodes.ContainsKey(fallbackTalk))
                talk = fallbackTalk;

            // NPC visibility changes & post-completion promo popups have no blocking effect in the story overlay.
            if (action.StartsWith("killNpc", StringComparison.OrdinalIgnoreCase)
                || action.StartsWith("removeNpc", StringComparison.OrdinalIgnoreCase)
                || action == "removeAllNpc") action = "";
            switch (Id + ":" + action)
            {
                case "279:removeAxiu": case "311:killendtask311": case "400:killendtask400":
                case "322:kill188": case "322:kill223": case "322:kill224":
                case "279:removeLuoenAndXiaonuo": case "279:removeXiaonuo":
                case "281:removeLuoen": case "281:removeXiaonuo": case "281:removeKals":
                case "354:rn260":
                case "310:showStarTask": case "341:killall":
                case "311:kill123": case "312:kill8":
                case "322:kill222": case "322:kill123": case "322:kill220":
                case "328:killall328": case "372:killall":
                case "273:kill191_6": case "313:kill55": case "342:killall":
                case "377:dis": case "377:end": case "378:end":
                case "404:killTask404": case "405:killTask405":
                case "406:killTask406": case "407:killTask407":
                    action = "";
                    break;
            }
            string actionKey = Id + ":" + action;
            if (action != "" && !Actions.TryGetValue(actionKey, out talk)) return Wait;
            if (action != "" && ActionStepFinishes.TryGetValue(actionKey, out var finishedStep))
                task = finishedStep;
            if (Id == 189 && node.Get("starterId") == "189" && done == 0)
            {
                // Official Task189Initialler.onThisTaskAdd immediately finishes 189_1 and opens 14#189_2#library.
                task = "189_1";
                talk = "14#189_2#library";
            }
            if (task != "")
            {
                if (done < 0 || done >= Steps.Count || task != Id + "_" + Steps[done]) return Wait;
                advanced++;
                if (advanced == Steps.Count && talk == "") return End;
            }
            // Flash also encodes a portrait variant as npcId_iconId in some callback keys.
            if (!Nodes.ContainsKey(talk) && talk.Contains("#"))
            {
                int hash = talk.IndexOf('#');
                int variant = talk.IndexOf('_');
                if (variant > 0 && variant < hash && int.TryParse(talk.Substring(variant + 1, hash - variant - 1), out _))
                    talk = talk.Substring(0,variant) + talk.Substring(hash);
            }
            if (Id == 432 && talk == Entry && node.Get("starterId") == "432") talk = "340#432_1#jianfengzhidi";
            if (talk != "") return Nodes.ContainsKey(talk) ? talk : Wait;
            if (node.Get("starterId") == "" && task == "")
            {
                // Flash returns to the same clickable NPC after these encouragement lines.
                if (Id == 49 && Nodes.TryGetValue("13#49_4#lingerwin/0", out var lostFight) && node == lostFight)
                    return "50#49_4#lingertalk";
                if (Id == 51 && Nodes.TryGetValue("13#51_4#playTugOfWarLose/0", out var lostTug) && node == lostTug)
                    return "58#51_4#grassmaze";
                if (Id == 130 && done == 3 && node.Kind == "choice") return Wait;
                return node.Kind == "choice" && node.Attrs.Keys.All(k => k == "str") ? Exit : Wait;
            }
            if (node.Get("starterId") != "" && node.Get("starterId") != Id.ToString()) return Wait;
            if (Id == 250 && task == "250_1") return "194#250_2#wondericeberg";
            if (Id == 370 && task == "370_3") return "253#370_4#taskStep4";
            if (advanced >= Steps.Count) return Wait;
            string suffix = "#" + Id + "_" + Steps[advanced] + "#";
            var options = Nodes.Keys.Where(k => !k.Contains("/") && k.Contains(suffix)
                && (scene == "" || k.EndsWith("#" + scene, StringComparison.Ordinal))).ToList();
            if (Id == 4 && advanced == 0) return "7#4_2#square";
            var entrances = options.Where(k => Nodes[k].SceneEntry).ToList();
            if (entrances.Count == 1) return entrances[0];
            return options.Count == 1 ? options[0] : Wait;
        }

        static readonly Regex FlashTagRx = new(
            @"<font\s+color=['""]?(#[0-9A-Fa-f]{6})['""]?\s*>|</font\s*>|<br\s*/?>|<(/?[bi])>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly Regex UnityRichTagRx = new(
            @"<color=#[0-9A-Fa-f]{6}>|</color>|<b>|</b>|<i>|</i>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Converts official Flash HTML dialogue tags (e.g. &lt;font color='#FF6600'&gt;&lt;b&gt;...&lt;/b&gt;&lt;/font&gt;&lt;/font&gt;)
        /// into balanced Unity UGUI rich-text tags while preserving non-tag text such as &lt;(￣︶￣)&gt;.
        /// </summary>
        public static string ConvertFlashRichText(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw.IndexOf('<') < 0) return raw ?? "";
            int openColor = 0;
            var sb = new StringBuilder(raw.Length);
            int last = 0;
            foreach (Match m in FlashTagRx.Matches(raw))
            {
                sb.Append(raw, last, m.Index - last);
                last = m.Index + m.Length;
                string v = m.Value;
                if (m.Groups[1].Success)
                {
                    openColor++;
                    sb.Append("<color=").Append(m.Groups[1].Value).Append('>');
                }
                else if (v.StartsWith("</font", StringComparison.OrdinalIgnoreCase))
                {
                    if (openColor > 0)
                    {
                        openColor--;
                        sb.Append("</color>");
                    }
                }
                else if (v.StartsWith("<br", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append('\n');
                }
                else if (m.Groups[2].Success)
                {
                    sb.Append('<').Append(m.Groups[2].Value.ToLowerInvariant()).Append('>');
                }
            }
            sb.Append(raw, last, raw.Length - last);
            while (openColor-- > 0) sb.Append("</color>");
            return sb.ToString();
        }

        public static int CountVisibleRichTextChars(string richText)
        {
            if (string.IsNullOrEmpty(richText)) return 0;
            return UnityRichTagRx.Replace(richText, "").Length;
        }

        /// <summary>
        /// Typewriter-safe rich text prefix slice: counts only visible characters and auto-closes any open tags.
        /// </summary>
        public static string SliceRichText(string richText, int visibleChars)
        {
            if (string.IsNullOrEmpty(richText) || visibleChars <= 0) return "";
            var sb = new StringBuilder(richText.Length);
            var openTags = new Stack<string>();
            int count = 0;
            int pos = 0;
            foreach (Match m in UnityRichTagRx.Matches(richText))
            {
                if (m.Index > pos)
                {
                    int take = Math.Min(m.Index - pos, visibleChars - count);
                    if (take > 0)
                    {
                        sb.Append(richText, pos, take);
                        count += take;
                    }
                    if (count >= visibleChars) break;
                }
                string tag = m.Value;
                sb.Append(tag);
                if (tag.StartsWith("</", StringComparison.Ordinal))
                {
                    if (openTags.Count > 0) openTags.Pop();
                }
                else
                {
                    openTags.Push(tag.StartsWith("<color=", StringComparison.OrdinalIgnoreCase) ? "</color>"
                        : tag.Equals("<b>", StringComparison.OrdinalIgnoreCase) ? "</b>" : "</i>");
                }
                pos = m.Index + m.Length;
            }
            if (count < visibleChars && pos < richText.Length)
            {
                int take = Math.Min(richText.Length - pos, visibleChars - count);
                if (take > 0) sb.Append(richText, pos, take);
            }
            while (openTags.Count > 0) sb.Append(openTags.Pop());
            return sb.ToString();
        }
    }
}
