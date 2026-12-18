using System;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        public IAssetService LevelVoiceAssets { private get; set; }
        BindingScope levelVoiceOwner;
        string levelVoiceHero;
        AudioClip levelClip;
        UiAudioPlayback levelPlayback;
        double? pendingLevelVoiceUntil;

        bool JapaneseVoice => string.Equals(locale.VoiceLocale, "ja", StringComparison.OrdinalIgnoreCase);

        void PrepareLevelVoice(string heroId)
        {
            ReleaseLevelVoice();
            if (LevelVoiceAssets == null || screen == null || screen.Token.IsCancellationRequested ||
                !JapaneseVoice || string.IsNullOrEmpty(heroId)) return;

            levelVoiceHero = heroId;
            levelVoiceOwner = new BindingScope(screen.Token);
            _ = LoadLevelVoiceAsync(heroId, levelVoiceOwner);
        }

        async Task LoadLevelVoiceAsync(string heroId, BindingScope owner)
        {
            try
            {
                var address = UiAudioPlayback.ClipAddress("LevelJa" + heroId);
                var clip = await LevelVoiceAssets.LoadAsync<AudioClip>(address, owner);
                if (owner != levelVoiceOwner || owner.Token.IsCancellationRequested) return;
                levelClip = clip;
                if (levelClip && pendingLevelVoiceUntil >= Time.realtimeSinceStartupAsDouble)
                    PlayLevelVoice(heroId);
            }
            catch (OperationCanceledException) when (owner.Token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (owner == levelVoiceOwner)
                    Debug.LogWarning("Level voice load " + heroId + ": " + error.Message);
            }
        }

        void PlayLevelVoice(string heroId)
        {
            StopLevelVoice();
            if (levelVoiceOwner == null || levelVoiceOwner.Token.IsCancellationRequested ||
                levelVoiceHero != heroId || !JapaneseVoice) return;
            if (!levelClip)
            {
                // A late download must not start a line after the result has passed.
                pendingLevelVoiceUntil = Time.realtimeSinceStartupAsDouble + .25;
                return;
            }
            try { levelPlayback = UiAudioPlayback.Play(G<AudioSource>("growthAudio"), levelClip, AudioBus.Voice); }
            catch (Exception error) { Debug.LogWarning("Level voice playback " + heroId + ": " + error.Message); }
        }

        void StopLevelVoice()
        {
            pendingLevelVoiceUntil = null;
            UiAudioPlayback.End(ref levelPlayback);
        }

        void ReleaseLevelVoice()
        {
            StopLevelVoice();
            levelVoiceOwner?.Dispose();
            levelVoiceOwner = null;
            levelClip = null;
            levelVoiceHero = null;
        }
    }
}
