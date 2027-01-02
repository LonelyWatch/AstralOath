using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.BattleScene
{
    // Presentation only. The caller owns the accepted death event and paused battle clock.
    internal sealed class BattleDeathPresentation : IDisposable
    {
        private static readonly int Brightness = Shader.PropertyToID("_PresentationBrightness");
        private static readonly int Opacity = Shader.PropertyToID("_PresentationOpacity");
        private static readonly int Tint = Shader.PropertyToID("_PresentationTint");
        private Vector4[] revivalTints;
        private bool lit;
        private const float SilhouetteBrightness = .014f;
        private const float MaximumBurstOverlap = .075f;
        private readonly Renderer[] renderers;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly float[] originalBrightness, originalOpacity;
        private readonly SpriteRenderer shadow;
        private readonly Color originalShadow;
        private readonly BattleHudParticles particles;
        private readonly GameObject effects;
        private readonly float particleLifetime;
        private float elapsed;
        private bool started, particlesStarted, disposed;
        // Let the authored landing settle before the smoke starts. The result crest
        // overlaps the fading silhouette, so only the pose gates the final transition.
        private const float ResultLeadSeconds = .6f;
        internal const float DefaultDarkenSeconds = .32f;
        internal const float DefaultHoldSeconds = .12f;
        internal const float DefaultFadeSeconds = .44f;
        public float DarkenSeconds { get; private set; } = DefaultDarkenSeconds;
        public float HoldSeconds { get; private set; } = DefaultHoldSeconds;
        public float FadeSeconds { get; private set; } = DefaultFadeSeconds;
        private float BurstStart => DarkenSeconds + HoldSeconds;
        private float BodyEnd => BurstStart + FadeSeconds;
        private float FadeStart => BurstStart + (particles == null ? 0f : Mathf.Min(MaximumBurstOverlap, FadeSeconds * .25f));
        public bool IsRunning => started && !IsComplete;
        internal bool OwnsBody(Renderer body) => body && renderers.Length == 1 && renderers[0] == body;
        public bool BodyComplete => started && elapsed >= BodyEnd;
        public bool ReadyForResult => started && elapsed >= Mathf.Min(BodyEnd, ResultLeadSeconds);
        public float RemainingPoseSeconds => started ? Mathf.Max(0f, BurstStart - elapsed) : 0f;
        public float BodyOpacity => started ? Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(FadeStart, BodyEnd, elapsed)) : 1f;
        public float StatusOpacity => started ? 1f - Mathf.InverseLerp(DarkenSeconds * .65f, DarkenSeconds, elapsed) : 1f;
        internal float RemainingSeconds => Mathf.Max(0f, BurstStart + Mathf.Max(FadeSeconds, particleLifetime) - elapsed);
        public bool IsComplete => started && RemainingSeconds <= 0f;

        public BattleDeathPresentation(Transform visual, TextAsset definition, IReadOnlyDictionary<string, Texture2D> textures)
            : this(visual, definition, textures, null) { }

        public BattleDeathPresentation(Transform visual, TextAsset definition, IReadOnlyDictionary<string, Texture2D> textures, Renderer shadow)
            : this(visual, definition, textures, shadow, null) { }

        public BattleDeathPresentation(Transform visual, TextAsset definition, IReadOnlyDictionary<string, Texture2D> textures,
            Renderer shadow, Renderer body)
        {
            if (!visual) throw new ArgumentNullException(nameof(visual));
            if (body && body.transform != visual && !body.transform.IsChildOf(visual))
                throw new ArgumentException("The presentation body must belong to its visual owner.", nameof(body));
            // Explicit ownership avoids capturing retired or auxiliary renderers during same-frame resurrection.
            renderers = body ? new[] { body } : visual.GetComponentsInChildren<Renderer>(true);
            originalBrightness = new float[renderers.Length]; originalOpacity = new float[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].GetPropertyBlock(block);
                originalBrightness[i] = block.HasFloat(Brightness) ? block.GetFloat(Brightness) : 1f;
                originalOpacity[i] = block.HasFloat(Opacity) ? block.GetFloat(Opacity) : 1f;
            }
            this.shadow = shadow as SpriteRenderer;
            if (this.shadow) originalShadow = this.shadow.color;
            if (definition)
            {
                particleLifetime = Lifetime(definition);
                effects = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Battle death particles")); effects.transform.SetParent(visual, false);
                effects.layer = visual.gameObject.layer;
                int order = 0;
                foreach (var renderer in renderers) order = Mathf.Max(order, renderer.sortingOrder);
                try { particles = new BattleHudParticles(definition, textures, effects.transform, Vector2.zero, .012f,
                    order + 1, premultiplied: true, sourceColorsSrgb: true); }
                catch { Destroy(effects); throw; }
            }
        }

        public void ConfigureTimings(float darken, float hold, float fade)
        {
            if (disposed) throw new ObjectDisposedException(nameof(BattleDeathPresentation));
            if (started) throw new InvalidOperationException("Death timings cannot change after Begin; Reset first.");
            if (!float.IsFinite(darken) || darken <= 0) throw new ArgumentOutOfRangeException(nameof(darken));
            if (!float.IsFinite(hold) || hold < 0) throw new ArgumentOutOfRangeException(nameof(hold));
            if (!float.IsFinite(fade) || fade <= 0) throw new ArgumentOutOfRangeException(nameof(fade));
            DarkenSeconds = darken;
            HoldSeconds = hold;
            FadeSeconds = fade;
        }

        public void Begin()
        {
            if (disposed) throw new ObjectDisposedException(nameof(BattleDeathPresentation));
            if (started) return;
            started = true; elapsed = 0;
            Apply(1f, 1f);
        }
        public void Tick(float delta)
        {
            if (!float.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
            if (disposed || !IsRunning) return;
            float previous = elapsed;
            elapsed += delta;
            Apply(Mathf.SmoothStep(1f, SilhouetteBrightness, elapsed / DarkenSeconds), BodyOpacity);
            if (particles != null && elapsed >= BurstStart)
            {
                if (!particlesStarted)
                {
                    // Sample the finished hit pose so the burst follows the actual silhouette.
                    PositionParticles();
                    particles.Play();
                    particlesStarted = true;
                }
                // The source emits 60 overlapping smoke quads at once. At full alpha
                // they hide the entire fade. Let the plume build as the pose disappears.
                particles.SetOpacity(.025f * Mathf.InverseLerp(BurstStart, BodyEnd, elapsed));
                particles.Tick(Mathf.Max(0f, elapsed - BurstStart) - Mathf.Max(0f, previous - BurstStart));
                if (IsComplete) particles.Stop();
            }
        }
        private void PositionParticles()
        {
            Bounds bounds = default;
            bool found = false;
            foreach (var renderer in renderers)
            {
                if (!renderer) continue;
                if (found) bounds.Encapsulate(renderer.bounds);
                else { bounds = renderer.bounds; found = true; }
            }
            if (found) effects.transform.position = bounds.center;
        }

        // progress 为 float 复活光效进度。返回 void，先显形，暖光退去后还原脚下阴影和本体着色。
        internal void SetRevivalProgress(float progress)
        {
            if (disposed || started) return;
            float opacity = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.34f, .6f, progress));
            float warmth = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.44f, .74f, progress));
            Apply(1f, opacity, opacity > 0f ? warmth : 0f);
        }

        // brightness、opacity 为 float 本体明暗和透明度，warmth 为 float 复活余光强度。返回 void，保留其余材质参数。
        private void Apply(float brightness, float opacity, float warmth = 0f)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i]; if (!renderer) continue;
                renderer.GetPropertyBlock(block);
                block.SetFloat(Brightness, originalBrightness[i] * brightness);
                block.SetFloat(Opacity, originalOpacity[i] * opacity);
                if (warmth > 0f || lit)
                {
                    // 只在本次显形开始时采样，避免每帧叠乘。自然收光、重置和销毁都还原该值。
                    if (!lit)
                    {
                        revivalTints ??= new Vector4[renderers.Length];
                        revivalTints[i] = block.HasVector(Tint) ? block.GetVector(Tint) : Vector4.one;
                    }
                    var light = Vector4.Lerp(Vector4.one, new Vector4(3.8f, 2.25f, .68f, 1f), warmth);
                    block.SetVector(Tint, Vector4.Scale(revivalTints[i], light));
                }
                renderer.SetPropertyBlock(block);
            }
            lit = warmth > 0f;
            if (shadow)
            {
                var color = originalShadow;
                color.a *= opacity * (1f - warmth);
                shadow.color = color;
            }
        }
        public void Reset()
        {
            started = false; particlesStarted = false; elapsed = 0;
            particles?.Stop(); Apply(1f, 1f);
        }
        public void Dispose()
        {
            if (disposed) return;
            Reset(); disposed = true; particles?.Dispose(); if (effects) Destroy(effects);
        }
        private static float Lifetime(TextAsset definition)
        {
            float end = 0;
            foreach (var item in (JArray)JObject.Parse(definition.text)["emitters"])
            {
                if ((bool?)item["disable"] == true) continue;
                float duration = (float?)item["duration"] ?? 0;
                int burning = (int?)item["burningType"] ?? 0;
                if (burning != 1 && duration < 0) throw new FormatException("Death effects require a finite source emitter.");
                float interval = (float?)item["interval"] ?? 0;
                int repeat = interval > 0 ? Mathf.Max(1, (int?)item["repeat"] ?? 1) : 1;
                end = Mathf.Max(end, Mathf.Max(0, (float?)item["startDelay"] ?? 0) +
                    Mathf.Abs((float?)item["startDelayVar"] ?? 0) + interval * (repeat - 1) +
                    (burning == 1 ? 0 : Mathf.Max(0, duration)) +
                    Mathf.Max(.01f, (float?)item["particleLifespan"] ?? 0) + Mathf.Abs((float?)item["particleLifespanVariance"] ?? 0));
            }
            return end;
        }
        private static void Destroy(Object value)
        {
            if (value is GameObject root) { root.SetActive(false); root.transform.SetParent(null, false); }
            if (Application.isPlaying) Object.Destroy(value); else Object.DestroyImmediate(value);
        }
    }
}
