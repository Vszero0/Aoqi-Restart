using System;

namespace Aoqi.Runtime
{
    internal sealed class BattleDebugPresenter
    {
        readonly BattleDebugView view;
        readonly BattleSession session;
        readonly ExternalAssetProvider assets;
        readonly BattleAudio audio;
        bool visible, refresh;
        int frames;
        float elapsed;
        string lastAssetError;

        internal BattleDebugPresenter(BattleDebugView view, BattleSession session, ExternalAssetProvider assets,
            BattleAudio audio, Action<uint> restart, Action step, Action replay, Action skip, Action back, Action simulate)
        {
            this.view = view;
            this.session = session;
            this.assets = assets;
            this.audio = audio;
            view.SetVisible(!session.IsCampaign && session.Current.EnableDebugTools);
            view.SetExpanded(false);
            view.Toggle += Toggle;
            view.ApplySeed += text =>
            {
                if (uint.TryParse(text, out uint seed)) restart(seed);
                else view.SetSeed(session.Current.Seed);
            };
            view.Step += step;
            view.Replay += replay;
            view.Music += () => { audio.ToggleMusic(); refresh = true; };
            view.Effects += () => { audio.ToggleEffects(); refresh = true; };
            view.Skip += skip;
            view.Back += back;
            view.Simulate += () => { SetVisible(false); simulate(); };
        }

        internal void RefreshVisibility()
        {
            bool showTab = !session.IsCampaign && session.Current.EnableDebugTools;
            if (!showTab && visible) visible = false;
            view.SetVisible(showTab || visible);
            view.SetExpanded(visible);
        }

        internal void Toggle()
        {
            if (session.Current.EnableDebugTools) SetVisible(!visible);
        }

        void SetVisible(bool value)
        {
            visible = value;
            refresh = value;
            bool showTab = !session.IsCampaign && session.Current.EnableDebugTools;
            view.SetVisible(showTab || value);
            view.SetExpanded(value);
            frames = 0;
            elapsed = 0;
        }

        internal void Error(string message)
        {
            view.SetError(message);
            SetVisible(true);
        }

        internal void Tick(float delta, BattlePlaybackController playback)
        {
            if (assets.Error != lastAssetError)
            {
                lastAssetError = assets.Error;
                Error(lastAssetError);
            }
            if (!visible) return;
            elapsed += delta;
            frames++;
            if (!refresh && elapsed < .25f) return;
            refresh = false;
            string phase = playback?.CurrentPhase ?? (session.State == BattleFlowState.Loading ? "预载中" : "布阵");
            view.Render($"FPS {frames / Math.Max(.001f, elapsed):0}  ·  显存 {assets.TotalVramBytes / 1048576f:0} MB\n" +
                $"事件 {playback?.Cursor ?? 0}/{playback?.EventCount ?? 0}  ·  R{playback?.CurrentRound ?? 0}  ·  {phase}\n" +
                $"资源包 {assets.LoadedPacks}", audio.MusicOn, audio.EffectsOn);
            elapsed = 0;
            frames = 0;
        }
    }
}
