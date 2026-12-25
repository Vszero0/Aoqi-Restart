using System;
using System.Collections.Generic;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using Aoqi.Runtime.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime.Collection
{
    /// <summary>
    /// Pathway 2 (Decision 3A): 1:1 Official Per-Boss Classic Challenge Panels.
    /// Each classic boss renders its own genuine Flash challenge panel SWF export
    /// (loaded from boss-challenge-panels-layout.json + ExternalData/packs/base/collection/boss_panels/)
    /// and launches real BattleSandbox.unity combat via GameFlowManager.LaunchBattleScene.
    /// </summary>
    public sealed class PetChallengePanelController : MonoBehaviour
    {
        static readonly Color Gold = CollectionAssetStore.Hex(0xffdf78);
        static readonly Color Muted = CollectionAssetStore.Hex(0xb8c2d4);
        static readonly Color PlateInk = CollectionAssetStore.Hex(0x442414);
        static readonly Color PlateLockedInk = CollectionAssetStore.Hex(0x3a3f4a);
        static readonly Color DarkOutline = new Color(0.05f, 0.08f, 0.14f, 0.92f);
        static readonly Color LockedTint = new Color(0.58f, 0.62f, 0.70f, 0.92f);

        CollectionAssetStore store;
        PetChallengeCatalog challengeCatalog;
        readonly Dictionary<string, BossChallengePanelLayout> panelLayouts = new(StringComparer.Ordinal);
        PlayerSaveProfile activeSave;
        Action onSaveChanged;

        RectTransform panelRoot;
        RectTransform staticGroup;
        RectTransform coreGroup;
        RectTransform optionalGroup;
        RectTransform tooltipRoot;

        PetChallengeTopicDef selected;
        bool initialized;
        bool launching;

        public bool IsOpen => panelRoot != null && panelRoot.gameObject.activeSelf;
        public event Action OnClosed;
        public event Action OnReturnToDictionary;

        internal void Bind(
            RectTransform stageParent,
            CollectionAssetStore assetStore,
            PetChallengeCatalog catalog,
            BossChallengePanelsLayoutFile layoutFile,
            PlayerSaveProfile save,
            Action saveChanged)
        {
            store = assetStore;
            challengeCatalog = catalog;
            activeSave = save;
            onSaveChanged = saveChanged;

            panelLayouts.Clear();
            if (layoutFile?.Topics != null)
            {
                foreach (var item in layoutFile.Topics)
                    if (!string.IsNullOrEmpty(item?.Id))
                        panelLayouts[item.Id] = item;
            }

            EnsureBound(stageParent);
        }

        public void UpdateSave(PlayerSaveProfile save)
        {
            activeSave = save;
            if (IsOpen) Rebuild();
        }

        public void OpenTopic(string topicId = null)
        {
            if (!initialized || challengeCatalog == null || challengeCatalog.Topics.Count == 0) return;
            selected = !string.IsNullOrEmpty(topicId)
                ? challengeCatalog.Topics.Find(t => string.Equals(t.Id, topicId, StringComparison.Ordinal))
                : null;
            selected ??= challengeCatalog.Topics[0];
            launching = false;
            panelRoot.SetAsLastSibling();
            panelRoot.gameObject.SetActive(true);
            Rebuild();
        }

        public void Close()
        {
            bool wasOpen = IsOpen;
            launching = false;
            if (panelRoot != null) panelRoot.gameObject.SetActive(false);
            if (wasOpen) OnClosed?.Invoke();
        }

        void EnsureBound(RectTransform stageParent)
        {
            if (initialized) return;
            initialized = true;

            panelRoot = CollectionAssetStore.Node(stageParent, "PetChallengePanel", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            staticGroup = CollectionAssetStore.Node(panelRoot, "01_Frame_Static", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            coreGroup = CollectionAssetStore.Node(panelRoot, "02_Core_Classic", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            optionalGroup = CollectionAssetStore.Node(panelRoot, "03_Modern_Optional", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);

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
            CollectionAssetStore.ClearChildren(optionalGroup);
            tooltipRoot = null;

            store.PlaceBox(staticGroup, "BackdropDimmer", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight, new Color(0, 0, 0, 0.62f), true);

            if (selected == null) return;
            if (!panelLayouts.TryGetValue(selected.Id, out var layout) || layout.PanelBg == null)
            {
                ShowMissingPanelFallback(selected, layout?.MissingSource);
                return;
            }

            string bossName = PetAssetCache.GetTemplate(selected.RewardUnitId)?.Name ?? selected.Name;
            var progress = CollectionService.GetTopicProgress(activeSave, selected);
            bool owned = activeSave != null && activeSave.CollectedUnitIds.Contains(selected.RewardUnitId);

            // 01_Frame_Static: 1:1 official boss challenge backdrop (+ official portrait where SWF stage has empty boss pedestal)
            var bg = layout.PanelBg;
            store.PlaceExternalSpriteAt(staticGroup, "BossPanelBg", bg.Path, bg.X, bg.Y, bg.W, bg.H);
            if (layout.BossPortraitRect != null && layout.BossPortraitRect.W > 0 && layout.BossPortraitRect.H > 0)
            {
                var pr = layout.BossPortraitRect;
                store.PlacePortraitFit(staticGroup, selected.RewardUnitId, pr.X, pr.Y, pr.W, pr.H, false);
            }

            // 02_Core_Classic: Official close button + status badge + 3 interactive official stage nodes
            if (layout.CloseBtn != null && !string.IsNullOrEmpty(layout.CloseBtn.Path))
            {
                var cb = layout.CloseBtn;
                var closeImg = store.PlaceExternalSpriteAt(coreGroup, "BossCloseBtn", cb.Path, cb.X, cb.Y, cb.W, cb.H, false, true);
                if (closeImg != null) store.BindClick(closeImg, ReturnToDictionary);
            }
            else
            {
                store.Tip(coreGroup, "返回图鉴", 1710, 32, 170, 52, 22, ReturnToDictionary, gold: true);
            }

            // bosstest_res uses dynamic title text cleared at compile time
            if (string.Equals(selected.Id, "challenge_suikong", StringComparison.Ordinal))
            {
                store.Label(coreGroup, selected.Name, 665, 65, 600, 62, 40, Gold, bold: true, outlineColor: DarkOutline);
            }

            if (layout.StatusAnchor != null)
            {
                var sa = layout.StatusAnchor;
                string statusText = $"{selected.Name}   {progress.Cleared}/{progress.Total}   " +
                    (owned ? "已获得 ★" : $"通关获得 {bossName}");
                store.Tip(coreGroup, statusText, sa.X, sa.Y, sa.W, sa.H, 25, gold: true);
            }

            int stageCount = Math.Min(selected.Stages.Count, layout.Stages.Count);
            for (int i = 0; i < stageCount; i++)
            {
                BuildStageNode(selected, selected.Stages[i], layout.Stages[i], layout.TipAnchor, i, bossName);
            }

            // 03_Modern_Optional: Dynamic hover tooltip (hidden until pointer enters a stage node)
            tooltipRoot = CollectionAssetStore.Node(optionalGroup, "StageTooltipRoot", 0, 0,
                CollectionAssetStore.StageWidth, CollectionAssetStore.StageHeight);
            tooltipRoot.gameObject.SetActive(false);
        }

        void BuildStageNode(
            PetChallengeTopicDef topic,
            PetChallengeStageDef stage,
            BossStageButtonLayout nodeLayout,
            BossPanelRect tipAnchor,
            int index,
            string bossName)
        {
            bool cleared = CollectionService.IsStageCleared(activeSave, stage.StageId);
            bool unlocked = CollectionService.IsStageUnlocked(activeSave, topic, index);

            var img = store.PlaceExternalSpriteAt(coreGroup, $"StageBtn_{index}", nodeLayout.BtnPath,
                nodeLayout.X, nodeLayout.Y, nodeLayout.W, nodeLayout.H, false, true);
            if (img == null) return;
            var rt = img.rectTransform;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(nodeLayout.X + nodeLayout.W * 0.5f, -(nodeLayout.Y + nodeLayout.H * 0.5f));

            if (!unlocked)
            {
                img.color = LockedTint;
            }
            else
            {
                store.BindClick(img, () => LaunchChallengeBattle(topic, stage));
            }

            if (!string.IsNullOrEmpty(nodeLayout.Caption))
            {
                float lw = nodeLayout.LabelW > 0 ? nodeLayout.LabelW : nodeLayout.W;
                float lh = nodeLayout.LabelH > 0 ? nodeLayout.LabelH : nodeLayout.H;
                float lx = nodeLayout.LabelX - nodeLayout.X;
                float ly = nodeLayout.LabelY - nodeLayout.Y;
                bool lightText = string.Equals(topic.Id, "challenge_goldendragon", StringComparison.Ordinal);
                Color textColor = lightText
                    ? (unlocked ? Gold : Muted)
                    : (unlocked ? PlateInk : PlateLockedInk);
                store.Label(img.transform, nodeLayout.Caption, lx, ly, lw, lh, 30,
                    textColor, bold: true, outlineColor: lightText ? DarkOutline : (Color?)null);
            }

            if (cleared)
            {
                var badge = store.Tip(coreGroup, "已通关", nodeLayout.BadgeX, nodeLayout.BadgeY, 128, 38, 20, gold: true);
                if (badge != null) badge.raycastTarget = false;
            }

            store.BindHover(img, entered =>
            {
                if (img != null && unlocked)
                    img.rectTransform.localScale = entered ? Vector3.one * 1.04f : Vector3.one;
                if (entered) ShowStageTooltip(topic, stage, tipAnchor, cleared, unlocked, bossName);
                else HideStageTooltip();
            });
        }

        void ShowStageTooltip(
            PetChallengeTopicDef topic,
            PetChallengeStageDef stage,
            BossPanelRect tipAnchor,
            bool cleared,
            bool unlocked,
            string bossName)
        {
            if (tooltipRoot == null || tipAnchor == null) return;
            CollectionAssetStore.ClearChildren(tooltipRoot);
            tooltipRoot.gameObject.SetActive(true);
            tooltipRoot.SetAsLastSibling();

            float x = tipAnchor.X;
            float y = tipAnchor.Y;
            float w = tipAnchor.W > 0 ? tipAnchor.W : 680f;
            float h = tipAnchor.H > 0 ? tipAnchor.H : 284f;

            // Stack official_tip_box twice so text remains crisp over bright boss artwork.
            store.PlaceSlicedSpriteAt(tooltipRoot, "official_tip_box", x, y, w, h, raycast: false);
            var box = store.PlaceSlicedSpriteAt(tooltipRoot, "official_tip_box", x, y, w, h, raycast: false);
            Transform root = box != null ? box.transform : tooltipRoot;

            var enemies = new List<string>();
            for (int k = 0; k < stage.EnemyUnitIds.Count; k++)
            {
                int id = stage.EnemyUnitIds[k];
                if (id <= 0) continue;
                string name = PetAssetCache.GetTemplate(id)?.Name ?? $"#{id}";
                int lv = k < stage.EnemyLevels.Count && stage.EnemyLevels[k] > 0 ? stage.EnemyLevels[k] : 30;
                enemies.Add($"{name} Lv.{lv}");
            }

            string row1 = enemies.Count > 0 ? string.Join("   ", enemies.GetRange(0, Math.Min(3, enemies.Count))) : "";
            string row2 = enemies.Count > 3
                ? string.Join("   ", enemies.GetRange(3, enemies.Count - 3))
                : $"推荐战力 {topic.RecommendedPower}";

            var rewardParts = new List<string>();
            foreach (var r in CollectionService.BuildStageFirstClearRewards(topic, stage))
            {
                rewardParts.Add(r.Type == RewardType.Pet
                    ? $"【精灵】{bossName}"
                    : $"{r.DisplayName}×{r.Amount}");
            }
            string rewardLine = (cleared ? "已首通领奖  " : "首通  ") + string.Join(" + ", rewardParts);
            string statusLine = cleared
                ? "已首通 · 点击再次挑战"
                : (unlocked ? "点击开始实战" : "需先通关上一关");

            string[] lines =
            {
                $"{stage.Title}  ·  {stage.Subtitle}",
                PetAssetCache.GetFormationName(stage.FormationId),
                row1,
                row2,
                rewardLine,
                statusLine
            };

            for (int z = 0; z < lines.Length; z++)
            {
                Color color = z == 0 ? Gold : (z == 5 ? (unlocked ? Gold : Muted) : Color.white);
                bool bold = z == 0 || z == 5;
                var lbl = store.Label(root, lines[z], 18, 16 + 42 * z, w - 36, 40, z == 0 ? 25 : 23, color, bold: bold);
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 16;
                lbl.resizeTextMaxSize = z == 0 ? 25 : 23;
                lbl.verticalOverflow = VerticalWrapMode.Truncate;
            }
        }

        void HideStageTooltip()
        {
            if (tooltipRoot != null) tooltipRoot.gameObject.SetActive(false);
        }

        void ShowMissingPanelFallback(PetChallengeTopicDef topic, string missingSource)
        {
            string msg = string.IsNullOrEmpty(missingSource)
                ? $"{topic.Name} · 缺少官方挑战面板资源"
                : $"{topic.Name} · 缺少官方挑战面板资源（{missingSource}）";
            store.Tip(coreGroup, msg, 420, 480, 1080, 96, 28, gold: true);
            store.Tip(coreGroup, "返回精灵图鉴", 840, 600, 240, 64, 24, ReturnToDictionary, gold: true);
        }

        void LaunchChallengeBattle(PetChallengeTopicDef topic, PetChallengeStageDef stage)
        {
            if (launching || activeSave == null) return;
            var flow = GameFlowManager.Instance;
            if (flow == null)
            {
                ShowToast("GameFlowManager 未初始化，无法发起实战挑战。");
                return;
            }

            if (!flow.TryValidateActiveFormationForBattle(out var qiqiTip))
            {
                GameFlowManager.NotifyQiqi(qiqiTip);
                ShowToast(qiqiTip);
                return;
            }

            launching = true;
            HideStageTooltip();

            try
            {
                var teamB = new int[PlayerSaveProfile.FormationSlotCount];
                var teamBLv = new int[PlayerSaveProfile.FormationSlotCount];
                for (int i = 0; i < Math.Min(stage.EnemyUnitIds.Count, teamB.Length); i++)
                {
                    teamB[i] = stage.EnemyUnitIds[i];
                    teamBLv[i] = i < stage.EnemyLevels.Count ? stage.EnemyLevels[i] : 30;
                }

                var req = flow.CreateBattleRequestFromSave(
                    challengeId: stage.StageId,
                    title: $"{topic.Name} · {stage.Title}",
                    returnMapId: "ares_hall",
                    formationB: stage.FormationId,
                    enemyUnitIds: teamB,
                    enemyLevels: teamBLv,
                    seed: (uint)UnityEngine.Random.Range(1, int.MaxValue),
                    rewardClaimFlagId: "challenge_clear_" + stage.StageId,
                    rewardsOnWin: CollectionService.BuildStageFirstClearRewards(topic, stage));

                if (stage.IsFinalBoss && topic.RewardUnitId > 0)
                {
                    int bossSlot = Array.IndexOf(teamB, topic.RewardUnitId);
                    if (bossSlot < 0) throw new InvalidOperationException("最终关阵容缺少挑战精灵。");
                    req.TeamBIsBoss = new bool[teamB.Length];
                    req.TeamBBossHpMultiplierBP = new int[teamB.Length];
                    req.TeamBIsBoss[bossSlot] = true;
                    req.TeamBBossHpMultiplierBP[bossSlot] = stage.BossHpMultiplierBP;
                }
                req.AllowCapture = false;
                string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                req.ReturnSceneName = string.IsNullOrEmpty(activeScene) ? "CollectionPreview" : activeScene;
                req.ReturnToPanel = "challenge";
                req.ChallengeTopicId = topic.Id;

                onSaveChanged?.Invoke();
                flow.LaunchBattleScene(req);
            }
            catch (Exception ex)
            {
                launching = false;
                ShowToast("无法开战：" + ex.Message);
            }
        }

        void ShowToast(string message)
        {
            var toast = store.Tip(optionalGroup, message, 460, 104, 1000, 64, 23, gold: true);
            if (toast != null)
            {
                toast.raycastTarget = false;
                Destroy(toast.gameObject, 4f);
            }
        }
    }
}
