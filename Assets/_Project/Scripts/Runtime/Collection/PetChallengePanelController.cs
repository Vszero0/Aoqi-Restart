using System;
using System.Collections.Generic;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Collection
{
    /// <summary>
    /// Pathway 2: Boss / Pet Challenge controller (Five Kings, Luosa, Xingge, Golden Dragon, etc.).
    /// Uses official challengeguide_main backdrop and reuses Aoqi.Core BattleEngine + RewardService.
    /// </summary>
    public sealed class PetChallengePanelController : MonoBehaviour
    {
        static readonly string[] GroupTabs = { "全部", "初代五王", "人气强宠", "经典Boss" };

        CollectionAssetStore store;
        PetChallengeCatalog challengeCatalog;
        PlayerSaveProfile activeSave;
        Action onSaveChanged;

        RectTransform panelRoot;
        RectTransform staticGroup;
        RectTransform coreGroup;
        RectTransform optionalGroup;

        string activeGroup = "全部";
        int page;
        PetChallengeTopicDef selected;
        static readonly Color Gold = CollectionAssetStore.Hex(0xffdf78);
        string battleFeedback = "";
        uint battleSeedCounter = 3001u;
        bool initialized;

        public bool IsOpen => panelRoot != null && panelRoot.gameObject.activeSelf;
        public event Action OnReturnToDictionary;

        internal void Bind(
            RectTransform stageParent,
            CollectionAssetStore assetStore,
            PetChallengeCatalog catalog,
            PlayerSaveProfile save,
            Action saveChanged)
        {
            store = assetStore;
            challengeCatalog = catalog;
            activeSave = save;
            onSaveChanged = saveChanged;
            EnsureBound(stageParent);
        }

        public void UpdateSave(PlayerSaveProfile save)
        {
            activeSave = save;
            if (IsOpen) Rebuild();
        }

        public void OpenTopic(string topicId = null)
        {
            if (!initialized || challengeCatalog == null) return;
            selected = challengeCatalog.Topics.Find(t => t.Id == topicId);
            activeGroup = GroupTabs[0];
            page = 0;
            battleFeedback = "";
            panelRoot.SetAsLastSibling();
            panelRoot.gameObject.SetActive(true);
            Rebuild();
        }

        public void Close()
        {
            if (panelRoot != null) panelRoot.gameObject.SetActive(false);
        }

        void EnsureBound(RectTransform stageParent)
        {
            if (initialized) return;
            initialized = true;

            panelRoot = CollectionAssetStore.Node(stageParent, "PetChallengePanel", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            staticGroup = CollectionAssetStore.Node(panelRoot, "01_Frame_Static", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            coreGroup = CollectionAssetStore.Node(panelRoot, "02_Core_Classic", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            optionalGroup = CollectionAssetStore.Node(panelRoot, "03_Modern_Optional", 0, 0, CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);

            panelRoot.gameObject.SetActive(false);
        }

        void ReturnToDictionary()
        {
            Close();
            OnReturnToDictionary?.Invoke();
        }

        void Rebuild()
        {
            CollectionAssetStore.ClearChildren(staticGroup);
            CollectionAssetStore.ClearChildren(coreGroup);
            store.PlaceBox(staticGroup, "BackdropDimmer", 0, 0, 1920, 1120, new Color(0, 0, 0, 0.56f), true);
            if (selected == null) BuildHall();
            else BuildTrial(selected);
        }

        void BuildHall()
        {
            store.PlaceSprite(staticGroup, "challenge_panel_bg");
            store.BindClick(store.PlaceSprite(coreGroup, "challenge_btn_close"), ReturnToDictionary);
            store.Tip(coreGroup, "返回精灵图鉴", 74, 158, 210, 50, 22, ReturnToDictionary);
            store.Tip(coreGroup, activeGroup, 1598, 158, 160, 50, 22, gold: true);
            store.BindClick(store.PlaceSprite(coreGroup, "challenge_btn_filter"), () =>
            {
                activeGroup = GroupTabs[(Array.IndexOf(GroupTabs, activeGroup) + 1) % GroupTabs.Length];
                page = 0;
                Rebuild();
            });
            var topics = challengeCatalog.Topics.FindAll(t => activeGroup == GroupTabs[0] || t.Group == activeGroup);
            int pages = Math.Max(1, (topics.Count + 3) / 4);
            void Arrow(string key, int step)
            {
                var button = store.BindClick(store.PlaceSprite(coreGroup, key), () =>
                {
                    page = (page + pages + step) % pages;
                    Rebuild();
                });
                button.interactable = pages > 1;
            }
            Arrow("challenge_btn_prev", -1);
            Arrow("challenge_btn_next", 1);
            store.Label(coreGroup, $"{page + 1} / {pages}", 877, 972, 166, 42, 23, Color.white, bold: true);
            int count = Math.Min(4, topics.Count - page * 4);
            for (int i = 0; i < count; i++)
            {
                var topic = topics[page * 4 + i];
                float x = 790 + (i - (count - 1) / 2f) * 386;
                var card = store.PlaceSpriteAt(coreGroup, "challenge_pet_card", x, 261, 341, 563);
                void OpenTrial()
                {
                    selected = topic;
                    battleFeedback = "";
                    Rebuild();
                }
                store.BindClick(card, OpenTrial);
                var root = card.transform;
                store.Label(root, topic.Name, 22, 11, 278, 38, 24, Color.white, bold: true);
                store.Label(root, topic.Group, 24, 60, 293, 44, 22, Gold, bold: true);
                store.PlacePortraitFit(root, topic.RewardUnitId, 23, 112, 295, 320);
                var progress = CollectionService.GetTopicProgress(activeSave, topic);
                bool owned = activeSave.CollectedUnitIds.Contains(topic.RewardUnitId);
                store.Tip(root, $"试炼 {progress.Cleared}/{progress.Total}" + (owned ? "   已获得 ★" : ""),
                    39, 470, 263, 58, 23, gold: owned);
                var go = store.PlaceSpriteAt(root, "challenge_btn_go", 57, 581, 227, 59);
                store.BindClick(go, OpenTrial);
            }
        }

        void BuildTrial(PetChallengeTopicDef topic)
        {
            // Fit the complete 1939 x 1200 export, including its lower podium.
            var bg = store.Entry("trial_panel_bg");
            float scale = 1120f / bg.H;
            float left = (1920 - bg.W * scale) / 2;
            store.PlaceSpriteAt(staticGroup, bg.Key, left, 0, bg.W * scale, 1120);
            var close = store.Entry("trial_btn_close");
            store.BindClick(store.PlaceSpriteAt(coreGroup, close.Key, left + (close.X - bg.X) * scale,
                (close.Y - bg.Y) * scale, close.W * scale, close.H * scale), ReturnToDictionary);
            store.Tip(coreGroup, "返回全部挑战", 140, 112, 194, 56, 23, () => { selected = null; Rebuild(); });
            store.Tip(coreGroup, topic.Name, 710, 62, 500, 78, 38, gold: true);
            string boss = PetAssetCache.GetTemplate(topic.RewardUnitId)?.Name ?? topic.Name;
            store.Tip(coreGroup, topic.Summary, 420, 158, 1080, 60, 24);
            store.Tip(coreGroup, $"最终首通奖励 · {boss}  Lv.{topic.RewardLevel}", 688, 232, 544, 56, 24, gold: true);
            if (battleFeedback.Length > 0)
                store.Tip(coreGroup, battleFeedback, 280, 300, 1360, 56, 23, gold: true);
            store.PlaceSpriteAt(coreGroup, "stage_circle", 752, 360, 416, 416);
            store.PlacePortraitFit(coreGroup, topic.RewardUnitId, 755, 360, 410, 390, true);
            for (int i = 0; i < topic.Stages.Count; i++) BuildStage(topic, i, boss);
        }

        void BuildStage(PetChallengeTopicDef topic, int index, string boss)
        {
            var stage = topic.Stages[index];
            bool cleared = CollectionService.IsStageCleared(activeSave, stage.StageId);
            bool unlocked = CollectionService.IsStageUnlocked(activeSave, topic, index);
            var root = store.Tip(coreGroup, "", 108 + 576 * index, 770, 552, 292).transform;
            store.Label(root, stage.Title, 12, 9, 528, 42, 26, Gold, bold: true);
            store.Label(root, PetAssetCache.GetFormationName(stage.FormationId) + " · " + stage.Subtitle,
                12, 51, 528, 34, 21, Color.white);
            var enemies = new List<string>();
            for (int k = 0; k < stage.EnemyUnitIds.Count; k++)
            {
                int id = stage.EnemyUnitIds[k];
                if (id <= 0) continue;
                string name = PetAssetCache.GetTemplate(id)?.Name ?? $"#{id}";
                enemies.Add($"{name} Lv.{(k < stage.EnemyLevels.Count ? stage.EnemyLevels[k] : 30)}");
            }
            string lineup = string.Join("    ", enemies);
            if (enemies.Count > 3)
                lineup = string.Join("    ", enemies.GetRange(0, 3)) + "\n" + string.Join("    ", enemies.GetRange(3, enemies.Count - 3));
            store.Label(root, lineup, 12, 86, 528, 60, 19, Color.white);
            store.PlaceSpriteAt(root, stage.FirstClearBallItemId, 22, 155, 38, 38);
            var rewards = new List<string>();
            foreach (var r in CollectionService.BuildStageFirstClearRewards(topic, stage))
                rewards.Add(r.Type == RewardType.Pet ? boss : $"{r.DisplayName}×{r.Amount}");
            var rewardLbl = store.Label(root, (cleared ? "已领 " : "首通 ") + string.Join(" · ", rewards), 64, 152, 464, 44, 19, Gold, bold: true);
            rewardLbl.resizeTextForBestFit = true;
            rewardLbl.resizeTextMinSize = 14;
            rewardLbl.resizeTextMaxSize = 19;
            var button = store.PlaceSpriteAt(root, cleared ? "trial_btn_done" : "trial_btn_conquer", 175, 200, 202, 82);
            if (unlocked) store.BindClick(button, () => RunChallengeStage(topic, stage));
            else
            {
                button.color = Color.gray;
                store.Label(root, "未解锁", 382, 216, 146, 42, 21, Color.white);
            }
        }

        void RunChallengeStage(PetChallengeTopicDef topic, PetChallengeStageDef stage)
        {
            if (activeSave == null) return;
            var flow = GameFlowManager.Instance;
            if (flow == null)
            {
                battleFeedback = "GameFlowManager 未初始化，无法发起挑战。";
                Rebuild();
                return;
            }

            var teamB = new int[PlayerSaveProfile.FormationSlotCount];
            var teamBLv = new int[PlayerSaveProfile.FormationSlotCount];
            for (int i = 0; i < Math.Min(stage.EnemyUnitIds.Count, teamB.Length); i++)
            {
                teamB[i] = stage.EnemyUnitIds[i];
                teamBLv[i] = i < stage.EnemyLevels.Count ? stage.EnemyLevels[i] : 30;
            }

            BattleTransitionRequest req;
            try
            {
                req = flow.CreateBattleRequestFromSave(
                    challengeId: stage.StageId,
                    title: $"{topic.Name} · {stage.Title}",
                    returnMapId: "ares_hall",
                    formationB: stage.FormationId,
                    enemyUnitIds: teamB,
                    enemyLevels: teamBLv,
                    seed: 2013u + battleSeedCounter++,
                    rewardClaimFlagId: "challenge_clear_" + stage.StageId,
                    rewardsOnWin: CollectionService.BuildStageFirstClearRewards(topic, stage));
            }
            catch (Exception ex)
            {
                battleFeedback = "无法开战：" + ex.Message;
                Rebuild();
                return;
            }

            // Execute deterministic Aoqi.Core BattleEngine simulation via BattleSaveBridge!
            var rules = PetAssetCache.ClassicRules;
            var input = BattleSaveBridge.BuildCampaignInput(
                activeSave, flow.FullUnitCatalog, rules, flow.ProgressionConfig,
                req.FormationA, req.FormationB, req.TeamAPetInstanceIds, req.TeamAUnitIds,
                req.TeamBUnitIds, req.TeamBLevels, req.Seed);

            var res = BattleEngine.Run(input);
            bool victory = res.Winner == Winner.A;
            var remHp = BattleSaveBridge.ExtractRemainingHp(res.Events, req.TeamAPetInstanceIds);
            activeSave.SyncPostBattleHp(remHp);

            if (victory)
            {
                int rewardHp = stage.IsFinalBoss ? flow.ResolvePetMaxHp(topic.RewardUnitId, Math.Max(1, topic.RewardLevel)) : 0;
                var grant = RewardService.GrantRewards(
                    activeSave,
                    req.RewardsOnWin,
                    _ => rewardHp,
                    req.RewardClaimFlagId);

                activeSave.MarkChallengeCleared(stage.StageId);
                if (!grant.AlreadyClaimed && grant.Granted.Count > 0)
                {
                    var names = new List<string>();
                    foreach (var g in grant.Granted)
                        names.Add(g.Source.Type == RewardType.Pet ? $"【精灵】{g.Source.DisplayName}" : $"{g.Source.DisplayName}×{g.Source.Amount}");
                    battleFeedback = $"挑战胜利！首通奖励已发放：{string.Join("、", names)}！";
                }
                else
                {
                    battleFeedback = $"再次战胜 {stage.Title}！战后血量已同步至存档。";
                }
            }
            else
            {
                battleFeedback = $"挑战 {stage.Title} 惜败，请调整阵型或先恢复精灵满血后再试！";
            }

            onSaveChanged?.Invoke();
        }
    }
}
