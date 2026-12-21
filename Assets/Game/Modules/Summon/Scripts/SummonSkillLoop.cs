using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Summon
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "AstralOath.Client.Summon", "AstralOath.Client.Home", "SummonSkillLoop")]
    public sealed class SummonSkillLoop : ScriptableObject
    {
        public const string Address = "summon/iseria-skill";
        [SerializeField] private BattleSkillPreviewDefinition preview;
        [SerializeField] private AudioClip originalAudio;
        public string HeroId => preview ? preview.HeroId : null;
        public string GraphId => preview ? preview.GraphId : null;

        private const double PosterSeconds = 3.25d;
        private const double PosterFade = .375d;
        // At 6.420 the poster is gone. There is already a faint silhouette at 6.503,
        // and the cast is fully exposed at 6.956. Preparing the live stage must not
        // add a cold load to this interval.
        private const double PrepareAt = .375d;
        private const double BlackHold = .05d;
        private const double SkillFade = .536d - BlackHold;
        private const double HeroReturn = 1.10d;
        private const double HeroHold = 2.65d;
        private const double ExitFade = .5d;
        private const double PosterReturn = .65d;

        public void Configure(BattleSkillPreviewDefinition preview, AudioClip originalAudio)
        {
            this.preview = preview ? preview : throw new ArgumentNullException(nameof(preview));
            this.originalAudio = originalAudio;
        }

        public Player CreatePlayer(RawImage output, AudioSource audio, BindingScope owner,
            CanvasGroup scenery, CanvasGroup hero, CanvasGroup offer)
        {
            owner.Token.ThrowIfCancellationRequested();
            if (!preview) throw new InvalidOperationException("Summon banner has no battle skill preview.");
            var player = new Player(this, output, audio, scenery, hero, offer);
            owner.Add(player.Dispose);
            return player;
        }

        public sealed class Player : IDisposable
        {
            private readonly SummonSkillLoop clip;
            private readonly RawImage output;
            private readonly AudioSource audio;
            private readonly CanvasGroup scenery, hero, offer;
            private readonly Color originalColor;
            private readonly Texture savedTexture;
            private readonly Rect savedUv;
            private readonly bool savedEnabled, savedRaycast;
            private UiAudioPlayback sound;
            private int resumeSample = -1;
            private bool selected, paused, disposed, casting;
            internal bool KeepDimStage { get; set; }
            private double elapsed, lastTime;
            private BattleSkillPreviewSession battle;
            private CancellationTokenSource warmup;
            private Task<BattleSkillPreviewDefinition.PreviewAudio> warmAudio;
            private int lastRenderedFrame = -1;
            private double skillSeconds;
            public bool RotateAtBlack { get; set; }
            public bool ReadyForNext { get; private set; }
            internal bool LeavingPoster { get; set; }
            private double entranceSeconds;
            // Explicit preview replays this banner once from the start of its
            // cast. Simply dismissing a modal never seeks the live timeline.
            internal void ReplayCast()
            {
                if (disposed || !selected || paused) return;
                HideSkill();
                ReadyForNext = false;
                elapsed = PosterSeconds;
                lastTime = Time.realtimeSinceStartupAsDouble;
            }

            public void FadeInPoster(bool fromResult = false)
            {
                // Back from gacha_summary fades the poster under the persistent
                // header from 42.84 s to 43.20 s. A banner rotation is slower.
                if (fromResult)
                {
                    HideSkill();
                    ReadyForNext = false;
                }
                entranceSeconds = fromResult ? .36d : PosterReturn;
                elapsed = -entranceSeconds;
                scenery.alpha = hero.alpha = offer.alpha = 0f;
            }

            internal Player(SummonSkillLoop clip, RawImage output, AudioSource audio, CanvasGroup scenery, CanvasGroup hero, CanvasGroup offer)
            {
                this.clip = clip;
                this.output = output ? output : throw new ArgumentNullException(nameof(output));
                this.audio = audio;
                this.scenery = scenery;
                this.hero = hero;
                this.offer = offer;
                originalColor = output.color;
                savedTexture = output.texture;
                savedUv = output.uvRect;
                savedEnabled = output.enabled;
                savedRaycast = output.raycastTarget;
                output.enabled = false;
                output.raycastTarget = false;
                Canvas.willRenderCanvases += Tick;
            }

            public void SetState(bool showFeaturedBanner, bool pause)
            {
                if (disposed) return;
                if (selected == showFeaturedBanner && paused == pause) return;
                lastTime = Time.realtimeSinceStartupAsDouble;
                if (selected != showFeaturedBanner)
                {
                    elapsed = 0;
                    HideSkill();
                }
                else if (audio && clip.originalAudio && casting)
                {
                    if (pause)
                    {
                        resumeSample = sound ? sound.SamplePosition : -1;
                        UiAudioPlayback.End(ref sound);
                    }
                    else if (resumeSample >= 0)
                    {
                        sound = UiAudioPlayback.Play(audio, clip.originalAudio, AudioBus.Battle, startSample: resumeSample);
                        resumeSample = -1;
                    }
                }
                if (casting && !clip.originalAudio) battle.SetPaused(pause);
                selected = showFeaturedBanner;
                paused = pause;
            }

            private void Tick()
            {
                if (disposed || !selected || paused || !output || lastRenderedFrame == Time.frameCount) return;
                lastRenderedFrame = Time.frameCount;
                try { Advance(); }
                catch (Exception error)
                {
                    // Allow the page to remain usable if the local preview could not be rendered.
                    selected = false;
                    HideSkill();
                    ReadyForNext = RotateAtBlack;
                    Debug.LogWarning("Could not play summon preview: " + error.Message);
                }
            }

            private void Advance()
            {
                double now = Time.realtimeSinceStartupAsDouble;
                double frameSeconds = Math.Max(0d, now - lastTime);
                elapsed += frameSeconds;
                lastTime = now;

                if (elapsed < 0d)
                {
                    scenery.alpha = hero.alpha = offer.alpha = Ramp(1d + elapsed / entranceSeconds);
                    return;
                }
                if (LeavingPoster && !casting)
                {
                    // Keep the outgoing animated portrait visible without competing
                    // with its replacement for bank loads or skeleton preparation.
                    if (warmup != null) HideSkill();
                    elapsed = Math.Min(elapsed, PosterSeconds);
                    return;
                }
                double skillStart = PosterSeconds + PosterFade;
                if (battle == null && warmup == null && elapsed >= .25d && clip.preview.AudioCatalog)
                {
                    warmup = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    warmAudio = clip.preview.PrepareAudioAsync(new[] { clip.HeroId }, warmup.Token);
                }
                if (battle == null && elapsed >= PrepareAt)
                {
                    warmup ??= new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    // Build the offscreen target, actors and effects while the poster
                    // covers them. Neither the live action nor its audio has started yet.
                    battle = clip.preview.BeginBanner(output, KeepDimStage, warmAudio, warmup.Token);
                }
                if (battle != null && skillSeconds <= 0d)
                {
                    if (!battle.PrepareNextFrame())
                    {
                        elapsed = Math.Min(elapsed, PosterSeconds);
                        return;
                    }
                    warmup.CancelAfter(Timeout.Infinite);
                    skillSeconds = battle.Duration;
                }
                double skillTime = elapsed - skillStart;
                if (skillTime < 0)
                {
                    scenery.alpha = hero.alpha = offer.alpha = Ramp(-skillTime / PosterFade);
                    return;
                }
                if (!casting)
                {
                    casting = true;
                    output.enabled = true;
                    sound = UiAudioPlayback.Play(audio, clip.originalAudio, AudioBus.Battle);
                    // Only the part of this frame after the cut belongs to the action.
                    frameSeconds = skillTime;
                }
                double exitTime = skillTime - skillSeconds - HeroHold;
                if (RotateAtBlack && exitTime >= ExitFade)
                {
                    ReadyForNext = true;
                    output.enabled = false;
                    scenery.alpha = hero.alpha = offer.alpha = 0f;
                    return;
                }
                if (exitTime >= ExitFade + PosterReturn)
                {
                    elapsed = 0d;
                    HideSkill();
                    return;
                }

                if (exitTime >= ExitFade)
                {
                    scenery.alpha = hero.alpha = offer.alpha = Ramp((exitTime - ExitFade) / PosterReturn);
                    output.enabled = false;
                    return;
                }

                float exitOpacity = 1f - Ramp(exitTime / ExitFade);
                scenery.alpha = offer.alpha = 0f;
                hero.alpha = Ramp((skillTime - skillSeconds + HeroReturn) / HeroReturn) * exitOpacity;
                var tint = originalColor;
                tint.a *= Ramp((skillTime - BlackHold) / SkillFade) * exitOpacity;
                output.color = tint;
                battle.Step((float)frameSeconds);
            }

            private static float Ramp(double value) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((float)value));

            private void HideSkill()
            {
                casting = false;
                UiAudioPlayback.End(ref sound);
                resumeSample = -1;
                warmup?.Cancel();
                if (battle != null)
                {
                    battle.Dispose();
                    battle = null;
                }
                warmup?.Dispose();
                warmup = null;
                if (warmAudio?.Status == TaskStatus.RanToCompletion) warmAudio.Result?.Dispose();
                warmAudio = null;
                skillSeconds = 0;
                if (output) { output.enabled = false; output.color = originalColor; }
                if (scenery) scenery.alpha = 1f;
                if (hero) hero.alpha = 1f;
                if (offer) offer.alpha = 1f;
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                Canvas.willRenderCanvases -= Tick;
                HideSkill();
                if (output)
                {
                    output.texture = savedTexture;
                    output.uvRect = savedUv;
                    output.enabled = savedEnabled;
                    output.raycastTarget = savedRaycast;
                }
            }
        }
    }
}
