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
        bool expanded = true, paused, audible;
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

        internal void Bind(BattlePlaybackController controller, BattleLaunchConfig config)
        {
            playback = controller;
            var opening = (Opening)controller.Events[0].Payload;
            view.Header("A 队 · " + BattleSession.FormationNames[config.FormationA],
                "B 队 · " + BattleSession.FormationNames[config.FormationB], opening.FirstSide + " 先手");
            view.SetRound(1);
            playback.RoundChanged += view.SetRound;
            lines.Clear();
            RefreshLog();
            RefreshControls();
        }

        internal void Unbind()
        {
            if (playback != null) playback.RoundChanged -= view.SetRound;
            playback = null;
        }

        internal void Log(string line)
        {
            lines.Enqueue(line);
            while (lines.Count > 5) lines.Dequeue();
            if (expanded) RefreshLog();
        }

        void RefreshLog() => view.SetLog(expanded, expanded ? string.Join("\n", lines) : "");

        void RefreshControls()
        {
            paused = playback?.Paused ?? false;
            audible = audio.Audible;
            view.Controls(paused, Rate, audible);
        }

        internal void Tick()
        {
            if (playback != null && (paused != playback.Paused || audible != audio.Audible)) RefreshControls();
        }
    }
}
