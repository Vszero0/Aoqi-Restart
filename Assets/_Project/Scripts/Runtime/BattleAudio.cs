using UnityEngine;

namespace Aoqi.Runtime
{
    internal sealed class BattleAudio
    {
        readonly AudioSource music, effects;
        readonly ExternalAssetProvider assets;
        bool musicActive;
        bool restoreMusic = true, restoreEffects = true;
        internal bool Audible => !music.mute || !effects.mute;
        internal bool MusicOn => !music.mute;
        internal bool EffectsOn => !effects.mute;

        internal BattleAudio(ExternalAssetProvider assets, AudioSource music, AudioSource effects)
        {
            this.assets = assets;
            this.music = music;
            this.effects = effects;
            music.loop = true;
            music.volume = .32f;
            effects.volume = .65f;
        }

        // The poster can cover a new battle while the previous track is still playing.
        // Pause the transport independently of the player's mute preferences.
        internal void SetMusicActive(bool active)
        {
            if (musicActive == active) return;
            musicActive = active;
            if (!active)
            {
                music.Pause();
                return;
            }
            if (music.clip)
            {
                music.UnPause();
                return;
            }
            music.clip = assets.Sound("battle");
            if (music.clip) music.Play();
        }

        internal void Play(string key)
        {
            if (effects.mute) return;
            var clip = assets.Sound(key);
            if (clip) effects.PlayOneShot(clip);
        }

        internal void ToggleMusic() => music.mute = !music.mute;
        internal void ToggleEffects() => effects.mute = !effects.mute;

        internal void ToggleMute()
        {
            if (Audible)
            {
                restoreMusic = MusicOn;
                restoreEffects = EffectsOn;
                music.mute = effects.mute = true;
            }
            else
            {
                music.mute = !restoreMusic;
                effects.mute = !restoreEffects;
                restoreMusic = restoreEffects = true;
            }
        }
    }
}
