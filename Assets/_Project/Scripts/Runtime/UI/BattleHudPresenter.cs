using System;
using System.Collections.Generic;
using Aoqi.Core;

namespace Aoqi.Runtime
{
    internal sealed class BattleHudPresenter
    {
        readonly BattleHudView view;
        readonly BattleAudio audio;
        readonly Queue<string> lines = new();
        BattlePlaybackController playback;
        bool expanded, logAllowed = true, paused, audible;
        internal int Rate { get; private set; } = 1;

        internal BattleHudPresenter(BattleHudView view, BattleAudio audio, Action back)
        {
            this.view = view;
            this.audio = audio;
            view.Pause += () => playback?.Toggle();
            view.Speed += () => { Rate = Rate == 4 ? 1 : Rate * 2; RefreshControls(); };
            view.Skip += () => playback?.SkipToEnd();
            view.Audio += audio.ToggleMute;
            view.Back += back;
            view.Fold += () => { expanded = !expanded; RefreshLog(); };
        }

        internal void Bind(BattlePlaybackController controller, BattleLaunchConfig config, bool isCampaign)
        {
            playback = controller;
            logAllowed = !isCampaign;
            expanded = false;
            view.SetLogAllowed(logAllowed);
            var opening = (Opening)controller.Events[0].Payload;
            view.BindOpening(opening);
            view.SetRound(1);
            playback.HeroSkillActivated += ShowHero;
            playback.RoundSnapshotChanged += OnRoundSnapshot;
            playback.ActionActorStarted += view.SetActiveActor;
            playback.UnitDied += view.OnUnitDied;
            lines.Clear();
            RefreshLog();
            RefreshControls();
        }

        void OnRoundSnapshot(int round, RoundSnapshot? snapshot) => view.SetRound(round, snapshot);

        void ShowHero(HeroActivation hero)
        {
            string effect = hero.Description ?? "";
            int split = effect.IndexOf('，');
            if (effect.StartsWith("至少") && split >= 0) effect = effect.Substring(split + 1);
            effect = effect.Replace("增加", "+").Replace("提升", "+").TrimEnd('。');
            view.EnqueueHero($"{hero.Side}队 · {hero.Name}", effect);
        }

        internal void Unbind()
        {
            if (playback != null)
            {
                playback.RoundSnapshotChanged -= OnRoundSnapshot;
                playback.ActionActorStarted -= view.SetActiveActor;
                playback.UnitDied -= view.OnUnitDied;
                playback.HeroSkillActivated -= ShowHero;
            }
            view.ClearHeroes();
            playback = null;
        }

        internal void Log(string line)
        {
            if (!logAllowed) return;
            lines.Enqueue(line);
            while (lines.Count > 5) lines.Dequeue();
            if (expanded) RefreshLog();
        }

        void RefreshLog() => view.SetLog(expanded, expanded && logAllowed ? string.Join("\n", lines) : "");

        void RefreshControls()
        {
            paused = playback?.Paused ?? false;
            audible = audio.Audible;
            view.Controls(paused, Rate, audible);
        }

        internal void Tick(float delta)
        {
            view.Tick(delta);
            if (playback != null && (paused != playback.Paused || audible != audio.Audible)) RefreshControls();
        }
    }
}
