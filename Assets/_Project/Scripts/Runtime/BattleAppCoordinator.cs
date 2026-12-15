using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Aoqi.Core;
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
        readonly Image loading, progress;
        readonly Text loadingText;
        BattlePlaybackController playback;
        bool initialized, failed;
        int lastClick = -1;

        internal BattleAppCoordinator(MonoBehaviour host, Transform root, SandboxWidgets ui,
            ExternalAssetProvider assets, AudioSource music, AudioSource effects)
        {
            this.host = host;
            this.assets = assets;
            session = new BattleSession(assets.LoadCatalog());
            audio = new BattleAudio(assets, music, effects);
            stage = new BattleStageView(root, ui, assets);
            ui.Dispatch = Dispatch;

            formationView = new FormationSetupView(root, ui);
            hudView = new BattleHudView(root, ui);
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
            hud = new BattleHudPresenter(hudView, audio, Prepare);
            result = new BattleResultPresenter(resultView, assets, audio,
                () => Launch(unchecked(session.Current.Seed + 1)), Prepare, Replay);
            debug = new BattleDebugPresenter(debugView, session, assets, audio,
                seed => Launch(seed), Step, Replay, Skip, Prepare);
            Prepare();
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
            loading.gameObject.SetActive(state == BattleFlowState.Loading);
            formationView.SetVisible(state == BattleFlowState.FormationSetup);
            hudView.SetVisible(state == BattleFlowState.InBattle);
            resultView.SetVisible(state == BattleFlowState.Settlement);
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

        void Replay()
        {
            session.RestoreLastLaunched();
            Launch(replay: true);
        }

        void Step()
        {
            if (session.State == BattleFlowState.InBattle) playback.Step();
            else Launch(single: true);
        }

        void Skip()
        {
            if (session.State == BattleFlowState.InBattle) playback.SkipToEnd();
            else if (session.State == BattleFlowState.FormationSetup) Launch(skip: true);
        }

        void Launch(uint? seed = null, bool single = false, bool replay = false, bool skip = false)
        {
            if (!replay && session.Current.Mode == BattleMode.Replay) session.Current.Mode = BattleMode.CustomSandbox;
            var input = session.BuildBattleInput(seed);
            WithAssets(input, () =>
            {
                playback = new BattlePlaybackController(input, stage, hud.Log, audio.Play);
                session.RecordLaunch(input);
                debugView.SetSeed(input.Seed);
                hud.Bind(playback, session.Current);
                playback.BattleEnded += OnBattleEnded;
                SetState(BattleFlowState.InBattle);
                if (single) playback.Step();
                if (skip) playback.SkipToEnd();
                else playback.Start();
            });
        }

        void OnBattleEnded(Outcome outcome)
        {
            var summary = session.ComputeSummary(session.LastLaunchedInput, playback.Events);
            result.Show(summary);
            SetState(BattleFlowState.Settlement);
        }

        void WithAssets(BattleInput input, Action begin)
        {
            failed = false;
            debugView.SetError(null);
            if (playback != null) playback.BattleEnded -= OnBattleEnded;
            hud.Unbind();
            playback = null;
            tooltip.Hide();
            stage.Clear();
            var ids = new HashSet<int>(input.TeamA.Members.Concat(input.TeamB.Members).Select(member => member.UnitId));
            assets.UnloadUnusedUnits(ids);
            if (assets.Ready(ids)) begin();
            else
            {
                SetState(BattleFlowState.Loading);
                Progress(0, $"正在预载精灵合图 0/{ids.Count}...");
                host.StartCoroutine(Load(ids, begin));
            }
        }

        void Progress(float amount, string message)
        {
            loadingText.text = message;
            progress.rectTransform.localScale = new Vector3(amount, 1, 1);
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
                            audio.StartMusic();
                            initialized = true;
                        }
                        begin();
                        yield break;
                    }
                }
                catch (Exception error)
                {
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
            loading.gameObject.SetActive(false);
            debug.Error(error.GetType().Name + ": " + error.Message);
        }

        internal void Tick(float delta)
        {
            if (UnityEngine.Input.GetKeyDown(KeyCode.F1)
                || UnityEngine.Input.GetKeyDown(KeyCode.F9)
                || UnityEngine.Input.GetKeyDown(KeyCode.BackQuote))
                debug.Toggle();
            debug.Tick(delta, playback);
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
                    playback.Tick(delta, hud.Rate);
                    hud.Tick(delta);
                    break;
                case BattleFlowState.Settlement:
                    stage.Tick(delta);
                    resultView.Tick(delta);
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
