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
            playback.HeroSkillActivated += ShowHero;
            playback.RoundChanged += view.SetRound;
            lines.Clear();
            RefreshLog();
            RefreshControls();
        }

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
                playback.RoundChanged -= view.SetRound;
                playback.HeroSkillActivated -= ShowHero;
            }
            view.ClearHeroes();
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

        internal void Tick(float delta)
        {
            view.Tick(delta);
            if (playback != null && (paused != playback.Paused || audible != audio.Audible)) RefreshControls();
        }
    }
}
