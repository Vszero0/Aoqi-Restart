using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
using Aoqi.Data;
using Aoqi.Runtime.Flow;
using UnityEngine;
using UnityEngine.UI;

namespace Aoqi.Runtime
{
    internal sealed class BattleAppCoordinator
    {
        readonly MonoBehaviour host;
        readonly ExternalAssetProvider assets;
        readonly BattleSession session;
        readonly BattleStageView stage;
        readonly BattleAudio audio;
        readonly FormationSetupView formationView;
        readonly UnitTooltipView tooltipView;
        readonly UnitTooltipPresenter tooltip;
        readonly BattleHudView hudView;
        readonly BattleResultView resultView;
        readonly BattleDebugView debugView;
        readonly FormationSetupPresenter formation;
        readonly BattleHudPresenter hud;
        readonly BattleResultPresenter result;
        readonly BattleDebugPresenter debug;
        readonly Collection.PetTrialReportView trialReport;
        readonly Image loading, progress;
        readonly Text loadingText;
        BattlePlaybackController playback;
        bool initialized, failed;
        bool pendingPlaybackStart, pendingSingle, pendingSkip;
        int lastClick = -1;

        internal BattleAppCoordinator(MonoBehaviour host, Transform root, SandboxWidgets ui,
            ExternalAssetProvider assets, AudioSource music, AudioSource effects)
        {
            this.host = host;
            this.assets = assets;
            session = new BattleSession(assets.LoadCatalog(), GameFlowManager.EnsureInstance().CultivationV1);
            audio = new BattleAudio(assets, music, effects);
            ui.Dispatch = Dispatch;

            formationView = new FormationSetupView(root, ui);
            hudView = new BattleHudView(root, ui);
            // Flash FightingTop sits above the controls but below tips and dialogs.
            stage = new BattleStageView(root, ui, assets);
            tooltipView = new UnitTooltipView(root, ui);
            tooltip = new UnitTooltipPresenter(tooltipView, stage, assets);
            resultView = new BattleResultView(root, ui);
            loading = ui.Panel(root, SandboxWidgets.Ink, 0, 0, 0, 0);
            SandboxWidgets.Stretch(loading.rectTransform);
            loading.raycastTarget = true;
            loadingText = ui.Label(loading.transform, "", 0, 18, 360, 30, 16);
            var track = ui.Panel(loading.transform, Color.black, 0, -12, 320, 7);
            progress = ui.Panel(track.transform, SandboxWidgets.Gold, -160, 0, 320, 7);
            progress.rectTransform.pivot = new Vector2(0, .5f);
            if (!assets.HasBasePack)
            {
                var notice = ui.Label(root, "未检测到 ExternalData/packs/base，当前为占位模式", 0, -79, 460, 22, 12, true);
                SandboxWidgets.Anchor(notice.rectTransform, .5f, 1);
                notice.color = SandboxWidgets.Gold;
            }
            debugView = new BattleDebugView(root, ui);
            formation = new FormationSetupPresenter(formationView, session, stage, Prepare, () => Launch());
            hud = new BattleHudPresenter(hudView, audio, Back);
            result = new BattleResultPresenter(resultView, assets, audio, Rematch, Back, Replay);
            debug = new BattleDebugPresenter(debugView, session, assets, audio,
                seed => Launch(seed), Step, Replay, Skip, Back, SimulateBattle);
            var flow = GameFlowManager.Instance;
            if (flow.ActiveTrial != null)
            {
                var request = flow.ActiveTrial;
                trialReport = new Collection.PetTrialReportView(root, assets,
                    () => Dispatch(Replay), () => Dispatch(Rematch),
                    () => Dispatch(() => flow.ReturnFromTrial(true)), () => Dispatch(Back));
                assets.TrialBackground = Collection.PetTrialArt.Background(request.Scenario);
                stage.TrialFocus = PetTrialService.FocusId(request, session.Catalog);
                var input = session.StartTrial(request, flow.ActiveSave);
                debug.RefreshVisibility();
                Play(input);
            }
            else if (flow.PendingBattle != null) StartCampaignBattle(flow.PendingBattle);
            else Prepare();
        }

        void Dispatch(Action action)
        {
            if (session.State == BattleFlowState.Loading && !failed) return;
            lastClick = Time.frameCount;
            try
            {
                audio.Play("confirm");
                action();
            }
            catch (Exception error) { ShowError(error); }
        }

        void SetState(BattleFlowState state)
        {
            tooltip.Hide();
            session.State = state;
            // Normal Loading is rendered exclusively by the unified official Flash SceneLoadingOverlay (zero old black debug bar!)
            loading.gameObject.SetActive(false);
            formationView.SetVisible(state == BattleFlowState.FormationSetup);
            hudView.SetVisible(state == BattleFlowState.InBattle && !pendingPlaybackStart);
            resultView.SetVisible(state == BattleFlowState.Settlement && trialReport == null);
            if (state != BattleFlowState.Settlement) trialReport?.Hide();
        }

        void Prepare()
        {
            var input = session.BuildBattleInput();
            WithAssets(input, () =>
            {
                formation.Show(input);
                SetState(BattleFlowState.FormationSetup);
            });
        }

        void StartCampaignBattle(BattleTransitionRequest request)
        {
            var flow = GameFlowManager.Instance;
            var input = session.StartCampaign(request);
            if (flow.PendingBattle != request) flow.RequestBattleTransition(request);
            debugView.SetCampaign(true, request.IsSimulatedInSandbox);
            debug.RefreshVisibility();
            Play(input);
        }

        void SimulateBattle()
        {
            var flow = GameFlowManager.EnsureInstance();
            flow.EnsureDefaultDevSave();
            var save = flow.ActiveSave;
            var team = flow.GetBattlePets();
            if (team.All(slot => slot.Pet.CurrentHp == 0))
                flow.HealAllBagPetsAndSave();
            int level = Math.Max(1, team.Sum(slot => slot.Pet.Level) / Math.Max(1, team.Count));
            int[] enemies = team.Count <= 1 ? new[] { 4 } : new[] { 4, 7 };
            int[] enemyLevels = enemies.Length == 1 ? new[] { level } : new[] { level, level };
            StartCampaignBattle(flow.CreateBattleRequestFromSave("debug_starters", "御三家模拟战", save.CurrentMapId,
                "P", enemies, enemyLevels,
                rewardsOnWin: new() { RewardEntry.Currency(CurrencyIds.Gold, 300, "金币") }, simulatedInSandbox: true));
        }

        void Back()
        {
            if (trialReport != null)
            {
                GameFlowManager.Instance.ReturnFromTrial(false);
                return;
            }
            if (session.IsCampaign)
            {
                var request = session.ActiveTransition;
                var flow = GameFlowManager.Instance;
                flow.CancelBattleTransition();
                if (!request.IsSimulatedInSandbox)
                {
                    flow.ReturnToWorldMap(request.ReturnMapId);
                    return;
                }
                session.EndCampaign();
                debugView.SetCampaign(false, false);
                debug.RefreshVisibility();
            }
            Prepare();
        }

        void Rematch()
        {
            uint seed = unchecked(session.Current.Seed + 1);
            if (session.Trial != null)
            {
                session.Trial.Seed = seed;
                Play(session.StartTrial(session.Trial, GameFlowManager.Instance.ActiveSave));
                return;
            }
            if (!session.IsCampaign)
            {
                Launch(seed);
                return;
            }
            var flow = GameFlowManager.Instance;
            var previous = session.ActiveTransition;
            for (int i = 0; i < previous.TeamAPetInstanceIds.Length && !previous.IsTrialDuel; i++)
            {
                var pet = flow.ActiveSave.FindPet(previous.TeamAPetInstanceIds[i]);
                if (pet == null) continue;
                int restore = i < previous.TeamAInitialHp.Length && previous.TeamAInitialHp[i] > 0
                    ? previous.TeamAInitialHp[i]
                    : pet.MaxHp;
                pet.CurrentHp = Math.Min(pet.MaxHp, Math.Max(1, restore));
            }
            var retry = previous.IsTrialDuel
                ? flow.CreateTrialDuelRequest(previous.ChallengeId, previous.Title, previous.ReturnMapId,
                    previous.FormationA, previous.FormationB, previous.TeamAUnitIds, previous.TeamALevels,
                    previous.TeamBUnitIds, previous.TeamBLevels, seed)
                : flow.CreateBattleRequestFromSave(previous.ChallengeId, previous.Title, previous.ReturnMapId,
                    previous.FormationB, previous.TeamBUnitIds, previous.TeamBLevels, seed,
                    simulatedInSandbox: previous.IsSimulatedInSandbox);
            retry.RewardClaimFlagId = previous.RewardClaimFlagId;
            retry.RewardsOnWin = previous.RewardsOnWin;
            retry.BattleBgAsset = previous.BattleBgAsset;
            retry.AllowCapture = previous.AllowCapture;
            retry.CopyRouteFrom(previous);
            StartCampaignBattle(retry);
        }

        void Replay()
        {
            if (session.IsCampaign || session.Trial != null)
            {
                Play(session.LastLaunchedInput);
                return;
            }
            session.RestoreLastLaunched();
            Launch(replay: true);
        }

        void Step()
        {
            if (session.State == BattleFlowState.InBattle) playback.Step();
            else if (!session.IsCampaign) Launch(single: true);
        }

        void Skip()
        {
            if (session.State == BattleFlowState.InBattle) playback.SkipToEnd();
            else if (session.State == BattleFlowState.FormationSetup) Launch(skip: true);
        }

        void Launch(uint? seed = null, bool single = false, bool replay = false, bool skip = false)
        {
            if (!replay && session.Current.Mode == BattleMode.Replay) session.Current.Mode = BattleMode.CustomSandbox;
            Play(replay ? session.LastLaunchedInput : session.BuildBattleInput(seed), single, skip);
        }

        void Play(BattleInput input, bool single = false, bool skip = false)
        {
            WithAssets(input, () =>
            {
                bool showcase = session.IsCampaign && session.ActiveTransition?.IsPrologueVision == true;
                stage.TeamBVisualUnitIds = session.IsCampaign ? session.ActiveTransition?.TeamBVisualUnitIds : null;
                playback = session.TryGetPrepared(input, out var prep)
                    ? new BattlePlaybackController(prep.Events, input.Rules, input.Catalog, stage, hud.Log, audio.Play) { Showcase = showcase }
                    : new BattlePlaybackController(input, stage, hud.Log, audio.Play) { Showcase = showcase };
                session.RecordLaunch(input);
                debugView.SetSeed(input.Seed);
                hud.Bind(playback, session.Current, session.IsCampaign, showcase);
                playback.BattleEnded += OnBattleEnded;
                if (UI.SceneLoadingOverlay.IsLoading)
                {
                    // Keep Battle HUD (including top turn-order queue) hidden & defer Round 1 start
                    // until the full dynamic pre-battle loading poster finishes playing and fades out!
                    pendingPlaybackStart = true;
                    pendingSingle = single;
                    pendingSkip = skip;
                    SetState(BattleFlowState.InBattle);
                }
                else
                {
                    pendingPlaybackStart = false;
                    SetState(BattleFlowState.InBattle);
                    if (single) playback.Step();
                    if (skip) playback.SkipToEnd();
                    else playback.Start();
                }
            });
        }

        void OnBattleEnded(Outcome outcome)
        {
            if (trialReport != null)
            {
                stage.Settle();
                SetState(BattleFlowState.Settlement);
                session.TryGetPrepared(session.LastLaunchedInput, out var trial);
                trialReport.Show(session.Trial, trial);
                audio.Play(outcome.Winner == Winner.A ? "victory" : "defeat");
                return;
            }
            var summary = session.ComputeSummary(session.LastLaunchedInput, playback.Events);
            if (session.IsCampaign)
            {
                var flow = GameFlowManager.Instance;
                var request = session.ActiveTransition;
                // Replays keep the original input and display the already settled result.
                bool isReplay = flow.PendingBattle != request;
                if (!isReplay)
                {
                    bool hasPrep = session.TryGetPrepared(session.LastLaunchedInput, out var battle);
                    int enemyDmg = hasPrep
                        ? battle.Result.Units.Where(u => u.Side == Side.B).Sum(u => Math.Max(0, u.Entry.Hp - u.Hp))
                        : 0;
                    flow.CompleteBattleTransition(new BattleTransitionResult
                    {
                        ChallengeId = request.ChallengeId, Victory = outcome.Winner == Winner.A,
                        TotalDamageToEnemies = enemyDmg,
                        SummaryText = summary.PresetName,
                        RemainingHpByInstanceId = request.IsTrialDuel ? null : hasPrep
                            ? battle.ExtractCampaignHp()
                            : BattleSaveBridge.ExtractRemainingHp(playback.Events, request.TeamAPetInstanceIds)
                    });
                }
                if (!isReplay && request.AllowCapture && outcome.Winner == Winner.A)
                {
                    var performance = CollectionService.EvaluateBattlePerformance(playback.Events, true,
                        flow.FullUnitCatalog, request.TeamAUnitIds, request.WildUnitId);
                    var opening = (Opening)playback.Events[0].Payload;
                    var target = opening.Units.First(u => u.Id.StartsWith("B") && u.TemplateId == request.WildUnitId);
                    var wildActor = stage[target.Id];
                    stage.Settle();
                    wildActor.ShowForCapture();
                    SetState(BattleFlowState.Settlement);
                    resultView.SetVisible(false);
                    Collection.BattleCaptureOverlayController.Show(request, performance, wildActor.Home, wildActor.SetCaptureAlpha,
                        () =>
                        {
                            // Capture hid the settlement root while the session stayed in Settlement.
                            result.Show(summary, flow.LastBattleResult);
                            resultView.SetVisible(true);
                        });
                    return;
                }
                result.Show(summary, flow.LastBattleResult);
            }
            else result.Show(summary);
            SetState(BattleFlowState.Settlement);
        }

        void WithAssets(BattleInput input, Action begin)
        {
            failed = false;
            debugView.SetError(null);
            if (playback != null) playback.BattleEnded -= OnBattleEnded;
            hud.Unbind();
            playback = null;
            pendingPlaybackStart = false;
            tooltip.Hide();
            stage.Clear();
            var ids = new HashSet<int>(input.TeamA.Members.Concat(input.TeamB.Members).Select(member => member.UnitId));
            if (session.IsCampaign && session.ActiveTransition?.TeamBVisualUnitIds != null)
                foreach (int vid in session.ActiveTransition.TeamBVisualUnitIds)
                    if (vid > 0) ids.Add(vid);
            assets.UnloadUnusedUnits(ids);
            var loadingCtx = BuildBattleLoadingContext(input);
            bool ready = assets.Ready(ids);
            if (!ready || UI.SceneLoadingOverlay.IsLoading) audio.SetMusicActive(false);
            if (ready)
            {
                begin();
                if (UI.SceneLoadingOverlay.IsAwaitingBattleRelay)
                    UI.SceneLoadingOverlay.Instance?.CompleteBattleRelay();
            }
            else
            {
                SetState(BattleFlowState.Loading);
                if (Application.isPlaying)
                {
                    var overlay = UI.SceneLoadingOverlay.EnsureInstance();
                    if (UI.SceneLoadingOverlay.IsAwaitingBattleRelay)
                        overlay.UpdateBattleContextIfMissing(loadingCtx);
                    else
                        overlay.BeginStandaloneBattleLoad(loadingCtx);
                }
                Progress(0, $"正在预载精灵合图 0/{ids.Count}...");
                host.StartCoroutine(Load(ids, begin));
            }
        }

        UI.BattleLoadingContext BuildBattleLoadingContext(BattleInput input)
        {
            int leftId = input.TeamA?.Members != null && input.TeamA.Members.Count > 0 ? input.TeamA.Members[0].UnitId : 0;
            int rightId = 0;
            var bossFlags = session.ActiveTransition?.TeamBIsBoss;
            var enemyIds = session.ActiveTransition?.TeamBUnitIds;
            if (bossFlags != null && enemyIds != null)
            {
                for (int i = 0; i < bossFlags.Length && i < enemyIds.Length; i++)
                {
                    if (bossFlags[i] && enemyIds[i] > 0) { rightId = enemyIds[i]; break; }
                }
            }
            if (rightId <= 0 && input.TeamB?.Members != null && input.TeamB.Members.Count > 0)
                rightId = input.TeamB.Members[0].UnitId;
            string title = session.ActiveTransition?.Title;
            if (string.IsNullOrWhiteSpace(title))
                title = trialReport != null ? "精灵试用战斗" : "战斗准备中……";
            return new UI.BattleLoadingContext
            {
                Title = title,
                LeftLeadUnitId = leftId,
                RightLeadUnitId = rightId
            };
        }

        void Progress(float amount, string message)
        {
            loadingText.text = message;
            progress.rectTransform.localScale = new Vector3(amount, 1, 1);
            UI.SceneLoadingOverlay.Instance?.ReportBattleRelayProgress(amount);
        }

        IEnumerator Load(HashSet<int> ids, Action begin)
        {
            yield return null;
            var loader = assets.PreloadBattle(ids, Progress);
            using var scope = loader as IDisposable;
            while (true)
            {
                try
                {
                    if (!loader.MoveNext())
                    {
                        if (!initialized)
                        {
                            formationView.ApplySprites(assets);
                            hudView.ApplySprites(assets);
                            tooltipView.ApplySprites(assets);
                            resultView.ApplySprites(assets);
                            debugView.ApplySprites(assets);
                            initialized = true;
                        }
                        begin();
                        UI.SceneLoadingOverlay.Instance?.CompleteBattleRelay();
                        yield break;
                    }
                }
                catch (Exception error)
                {
                    UI.SceneLoadingOverlay.Instance?.AbortBattleRelay();
                    ShowError(error);
                    yield break;
                }
                yield return loader.Current;
            }
        }

        internal void ShowError(Exception error)
        {
            Debug.LogException(error);
            failed = true;
            UI.SceneLoadingOverlay.Instance?.AbortBattleRelay();
            loading.gameObject.SetActive(false);
            if (trialReport != null)
            {
                loading.gameObject.SetActive(true);
                loadingText.text = "试用资源加载失败，请按 Esc 返回图鉴";
            }
            else debug.Error(error.GetType().Name + ": " + error.Message);
        }

        internal void Dispose()
        {
            trialReport?.Dispose();
            hudView?.Dispose();
        }

        internal void Tick(float delta)
        {
            // The async scene can be ready while the transition still covers the first action.
            bool covered = UI.SceneLoadingOverlay.IsLoading;
            audio.SetMusicActive(initialized && !failed && !covered && session.State != BattleFlowState.Loading);
            if (covered) return;
            if (pendingPlaybackStart && session.State == BattleFlowState.InBattle && playback != null)
            {
                pendingPlaybackStart = false;
                hudView.SetVisible(!stage.IsCutinActive);
                if (pendingSingle) playback.Step();
                if (pendingSkip) playback.SkipToEnd();
                else playback.Start();
            }
            if (trialReport != null)
            {
                if (UnityEngine.Input.GetKeyDown(KeyCode.Escape)) { Back(); return; }
            }
            else if (UnityEngine.Input.GetKeyDown(KeyCode.F1)
                || UnityEngine.Input.GetKeyDown(KeyCode.F9)
                || UnityEngine.Input.GetKeyDown(KeyCode.BackQuote))
                debug.Toggle();
            if (trialReport == null) debug.Tick(delta, playback);
            if (failed) return;
            stage.Layout();
            switch (session.State)
            {
                case BattleFlowState.FormationSetup:
                    if (lastClick != Time.frameCount && UnityEngine.Input.GetMouseButtonDown(0)
                        && stage.TryClickCell(UnityEngine.Input.mousePosition)) audio.Play("confirm");
                    stage.Tick(delta);
                    break;
                case BattleFlowState.InBattle:
                    bool wasCutin = stage.IsCutinActive;
                    playback.Tick(delta, hud.Rate);
                    // Settlement can take ownership of the UI inside playback.Tick.
                    if (session.State != BattleFlowState.InBattle) break;
                    bool cutin = stage.IsCutinActive;
                    if (cutin != wasCutin) hudView.SetVisible(!cutin);
                    if (!cutin) hud.Tick(delta);
                    break;
                case BattleFlowState.Settlement:
                    stage.Tick(delta);
                    if (trialReport == null) resultView.Tick();
                    break;
            }
            if (session.State is BattleFlowState.FormationSetup or BattleFlowState.InBattle)
            {
                if (stage.IsCutinActive) tooltip.Hide();
                else tooltip.Tick(UnityEngine.Input.mousePosition);
            }
        }
    }
}
