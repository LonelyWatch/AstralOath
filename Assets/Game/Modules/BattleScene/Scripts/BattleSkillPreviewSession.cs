using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.BattleScene
{
    public sealed class BattleSkillPreviewSession : IDisposable
    {
        private const int PreviewLayer = 29;
        // CUTIN and post-effect overlays use layer 5 in the battle renderer.
        private const int OverlayLayer = 5;
        private static readonly HashSet<int> LiveStages = new();
        private readonly RawImage output;
        private readonly Texture previousTexture;
        private readonly GameObject stage;
        private readonly int stageIndex;
        private readonly List<Renderer> renderers = new();
        private readonly List<Camera> cameras = new();
        private Camera camera;
        private RenderTexture surface;
        private BattlePreviewActor caster;
        private readonly List<BattlePreviewActor> participants = new(3);
        private BattlePreviewActor[] hitTargets;
        private IEnumerator<Task> preparation;
        private SpriteRenderer scenery;
        private Rect sceneryFrame;
        private BattleSkillPresentation playback;
        private float stageDuration;
        private BattleVoice voice;
        private string pendingAudio;
        private int nextHit;
        private bool disposed;

        public float Duration { get; private set; }
        public float Elapsed { get; private set; }
        public bool IsComplete => Elapsed >= Duration;

        internal BattleSkillPreviewSession(BattleSkillPreviewDefinition definition, RawImage output,
            bool captureAudioDiagnostics = false, bool deferAudio = false, bool keepDimStage = false,
            BattleSkillPreviewDefinition.PreviewAudio prepared = null, CancellationToken? preparationToken = null,
            Task<BattleSkillPreviewDefinition.PreviewAudio> loadingAudio = null)
        {
            this.output = output ? output : throw new ArgumentNullException(nameof(output));
            if (!definition.Graph || string.IsNullOrEmpty(definition.GraphId) || (!definition.Backdrop && !definition.Background))
                throw new ArgumentException("The skill preview requires a graph, its source ID and a backdrop.", nameof(definition));
            previousTexture = output.texture;
            while (!LiveStages.Add(stageIndex)) stageIndex++;
            stage = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Offscreen skill preview " + definition.GraphId)) { hideFlags = HideFlags.HideAndDontSave };
            preparation = Build();
            if (!preparationToken.HasValue) PrepareNextFrame();

            IEnumerator<Task> Build()
            {
                bool staged = preparationToken.HasValue;
                var token = preparationToken.GetValueOrDefault();
                token.ThrowIfCancellationRequested();
                // World-space battle cameras look towards +Z. A separate depth band per
                // preview keeps its full-screen planes out of the lobby and sibling previews.
                stage.transform.position = Vector3.back * (4096f + stageIndex * 128f);
                var background = definition.Backdrop
                    ? Child("Preview " + definition.SceneKey, stage.transform).gameObject
                    : Object.Instantiate(definition.Background, stage.transform, false);
                if (definition.Backdrop)
                {
                    scenery = background.AddComponent<SpriteRenderer>();
                    scenery.sprite = definition.Backdrop;
                    scenery.sortingOrder = -500;
                    sceneryFrame = definition.SceneKey == "garden" ? definition.GardenFrame : new Rect(.18f, .065f, .64f, .65f);
                }
                var units = Child("Units", stage.transform);
                var allies = Child("Allies", units);
                var enemies = Child("Enemies", units);
                BattlePreviewActor.SharedSource source = null, slime = null;
                if (staged)
                {
                    async Task<BattlePreviewActor.SharedSource[]> WarmParticipants()
                    {
                        using var workers = new SemaphoreSlim(2);
                        return await Task.WhenAll(
                            BattlePreviewActor.WarmModelAsync(stage.scene, definition.CasterModel, definition.CasterSkin, definition.HeroId, workers, token, preview: true),
                            BattlePreviewActor.WarmModelAsync(stage.scene, definition.TargetModel, definition.TargetSkin, "Slime", workers, token));
                    }
                    var models = WarmParticipants();
                    yield return models;
                    var pair = models.GetAwaiter().GetResult();
                    source = pair[0];
                    slime = pair[1];
                }
                caster = CreateActor(allies, definition, enemy: false, prepared: source);
                if (staged) yield return Task.CompletedTask;
                var frontEnemy = CreateActor(enemies, definition, enemy: true, prepared: slime);
                var recipients = definition.Target switch
                {
                    "one_other_ally" => new[] { CreateActor(allies, definition, enemy: false, lower: true) },
                    "self" or "one_ally" or "one_ally_including_dead" or "all_allies" => new[] { caster },
                    "two_enemies" => new[] { frontEnemy, CreateActor(enemies, definition, enemy: true, lower: true) },
                    _ => new[] { frontEnemy }
                };
                // Support graphs also have an impact time, but never inflict an attack reaction.
                hitTargets = recipients[0] == frontEnemy ? recipients : Array.Empty<BattlePreviewActor>();
                camera = Child("Skill preview camera", stage.transform).gameObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.transform.localPosition = Vector3.back * 10f;
                camera.orthographic = true;
                camera.orthographicSize = 5.4f;
                camera.nearClipPlane = .1f;
                camera.farClipPlane = 40f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(143, 180, 192, 255);
                camera.cullingMask = (1 << PreviewLayer) | (1 << OverlayLayer);
                camera.allowHDR = camera.allowMSAA = false;
                if (staged) yield return Task.CompletedTask;
                FitSurface();
                if (staged) yield return Task.CompletedTask;
                playback = new BattleSkillPresentation(units, new[] { definition.Graph }, definition.SkillAssets,
                    camera, null, background, definition.TimelineOverrides) { KeepDimStage = keepDimStage };
                if (staged)
                {
                    using var steps = playback.PrepareEntrySkill(caster, definition.GraphId, token);
                    while (steps.MoveNext()) yield return steps.Current;
                    yield return Task.CompletedTask;
                }
                stageDuration = playback.Begin(definition.GraphId, caster, recipients[0], recipients).Duration;
                Duration = playback.WallDuration(caster, definition.GraphId, stageDuration);
                if (definition.AudioCatalog)
                {
                    // Bank reads may overlap actor and effect parsing. Audio must
                    // still be ready before exposing the first frame or its cues.
                    if (loadingAudio != null)
                    {
                        yield return loadingAudio;
                        token.ThrowIfCancellationRequested();
                        prepared = loadingAudio.GetAwaiter().GetResult();
                    }
                    voice = prepared?.Take() ?? new BattleVoice(definition.AudioCatalog, definition.AudioBanks,
                        activeHeroIds: new[] { definition.HeroId }, captureDiagnostics: captureAudioDiagnostics,
                        randomSeed: CreateAudioSeed());
                    pendingAudio = definition.GraphId;
                    if (!deferAudio) TickAudio();
                }
                if (staged) yield return Task.CompletedTask;
                Render();
            }
        }

        // Unity allocations and the first render stay on the owning banner's clock.
        // Worker results are consumed only while that banner is still alive.
        public bool PrepareNextFrame()
        {
            if (disposed) throw new ObjectDisposedException(nameof(BattleSkillPreviewSession));
            if (preparation == null) return true;
            if (preparation.Current?.IsCompleted == false) return false;
            try
            {
                if (preparation.MoveNext()) return false;
                preparation.Dispose();
                preparation = null;
                return true;
            }
            catch { Dispose(); throw; }
        }

        internal static uint CreateAudioSeed()
        {
            // Each preview owns a fresh native system; seed its original event playlists once.
            // A local provider is thread-safe by ownership and does not consume Unity's global RNG.
            using var random = RandomNumberGenerator.Create();
            var bytes = new byte[sizeof(uint)];
            uint seed;
            do { random.GetBytes(bytes); seed = BitConverter.ToUInt32(bytes, 0); } while (seed == 0);
            return seed;
        }

        private static Transform Child(string name, Transform parent)
        {
            var child = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name)).transform;
            child.SetParent(parent, false);
            return child;
        }

        private BattlePreviewActor CreateActor(Transform team, BattleSkillPreviewDefinition definition, bool enemy, bool lower = false,
            BattlePreviewActor.SharedSource prepared = null)
        {
            // BattleSceneBuilder.Stage front and lower slots in the 1280x720 design frame.
            var slot = Child(lower ? "02 Lower" : "01 Front", team);
            slot.localPosition = lower ? new Vector3(enemy ? 4.935f : -4.485f, -2.895f)
                : new Vector3(enemy ? 2.805f : -2.805f, -1.995f);
            if (definition.Shadow)
            {
                var shadow = Child("Shadow", slot);
                shadow.localPosition = Vector3.up * .045f;
                var size = definition.Shadow.bounds.size;
                shadow.localScale = new Vector3(1.275f / size.x, .345f / size.y, 1f);
                var sprite = shadow.gameObject.AddComponent<SpriteRenderer>();
                sprite.sprite = definition.Shadow;
                sprite.sortingOrder = -50;
            }
            bool slime = enemy || lower;
            var body = Child(slime ? "Slime" : definition.HeroId, slot);
            body.localScale = Vector3.one * (lower ? .56f : .6f);
            var actor = body.gameObject.AddComponent<BattlePreviewActor>();
            actor.ConfigureOffscreenPreview(slime ? definition.TargetModel : definition.CasterModel,
                slime ? definition.TargetSkin : definition.CasterSkin, body.name, slime ? null : definition.HeroId, prepared);
            participants.Add(actor);
            return actor;
        }

        private void TickAudio()
        {
            if (pendingAudio != null)
            {
                voice.Play(pendingAudio);
                pendingAudio = null;
            }
            voice?.Tick();
        }

        public void Step(float deltaSeconds)
        {
            if (disposed) return;
            if (preparation != null) throw new InvalidOperationException("The skill preview is still preparing.");
            if (!output) { Dispose(); return; }
            if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            TickAudio();
            bool resized = FitSurface();
            float end = Mathf.Min(Duration, Elapsed + deltaSeconds);
            float afterSkill = Mathf.Max(0f, deltaSeconds - (end - Elapsed));
            if (end <= Elapsed && afterSkill <= 0f && !resized) return;
            // Advance simulation clocks without rendering intermediate catch-up frames.
            while (Elapsed < end)
            {
                float dt = Mathf.Min(end - Elapsed, 1f / 120f);
                float before = playback.StageTime;
                playback.TickPlayback(dt);
                // Wall time and stage time accumulate separate rounding errors. Deliver
                // the closing pose and release its layers even if no later Step arrives.
                if (end == Duration && dt == end - Elapsed && playback.StageTime < stageDuration &&
                    playback.CutinRemainingSeconds <= 0f)
                    playback.Tick(stageDuration - playback.StageTime);
                float stageDelta = playback.StageTime - before;
                foreach (var actor in participants) actor.StepPreviewAmbient(stageDelta);
                while (nextHit < playback.HitTimes.Count && playback.HitTimes[nextHit] <= playback.StageTime + .000001f)
                {
                    if (hitTargets.Length != 0) voice?.PlayImpact(nextHit, playback.HitEffect(nextHit));
                    foreach (var target in hitTargets)
                        if (!playback.OwnsNodeAnimationPose(target)) target.PlayBattleAnimation("attacked");
                    nextHit++;
                }
                Elapsed += dt;
            }
            // The action clock ends with choreography. Its surviving emitters and the
            // actors' idle poses still run while the poster covers the battlefield.
            if (afterSkill > 0f)
            {
                playback.Tick(afterSkill);
                foreach (var actor in participants) actor.StepPreviewAmbient(afterSkill);
            }
            Render();
        }

        private bool FitSurface()
        {
            var rect = output.rectTransform;
            var bounds = rect.rect;
            var canvas = output.canvas ? output.canvas.rootCanvas : null;
            var view = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 Project(float x, float y) =>
                RectTransformUtility.WorldToScreenPoint(view, rect.TransformPoint(new Vector3(x, y)));
            var origin = Project(bounds.xMin, bounds.yMin);
            float w = Mathf.Max(1f, Vector2.Distance(origin, Project(bounds.xMax, bounds.yMin)));
            float h = Mathf.Max(1f, Vector2.Distance(origin, Project(bounds.xMin, bounds.yMax)));
            float scale = Mathf.Min(1f, Mathf.Min(4096, SystemInfo.maxTextureSize) / Mathf.Max(w, h));
            scale = Mathf.Min(scale, Mathf.Sqrt(3840f * 2160f / (w * h)));
            int width = Mathf.Max(1, Mathf.RoundToInt(w * scale)), height = Mathf.Max(1, Mathf.RoundToInt(h * scale));
            if (surface && surface.width == width && surface.height == height) return false;
            var replacement = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "Battle skill preview", hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            if (!replacement.Create())
            {
                Object.Destroy(replacement);
                throw new InvalidOperationException("Cannot allocate the battle skill preview.");
            }
            var previous = surface;
            surface = replacement;
            camera.targetTexture = surface;
            camera.aspect = width / (float)height;
            if (scenery)
            {
                var size = scenery.sprite.bounds.size;
                var center = sceneryFrame.center;
                float sceneScale = Mathf.Max(10.8f / (size.y * sceneryFrame.height),
                    10.8f * camera.aspect / (size.x * (2f * Mathf.Min(center.x, 1f - center.x))));
                scenery.transform.localScale = Vector3.one * sceneScale;
                scenery.transform.localPosition = new Vector3((.5f - center.x) * size.x * sceneScale,
                    (.5f - center.y) * size.y * sceneScale, 3f);
            }
            output.texture = surface;
            if (previous) { previous.Release(); Object.Destroy(previous); }
            return true;
        }

        private void Render()
        {
            // New meshes appear throughout authored skills. Keep their world and overlay
            // distinction while excluding gameplay objects from the offscreen camera.
            stage.GetComponentsInChildren(false, renderers);
            foreach (var renderer in renderers)
                if (renderer.gameObject.layer != OverlayLayer && renderer.gameObject.layer != PreviewLayer)
                    renderer.gameObject.layer = PreviewLayer;
            camera.GetComponentsInChildren(false, cameras);
            foreach (var child in cameras)
                if (child != camera && child.targetTexture)
                {
                    child.enabled = false;
                    child.Render();
                }
            camera.Render();
        }

        public void SetPaused(bool paused) => voice?.SetPaused(paused);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                preparation?.Dispose();
                preparation = null;
                voice?.Dispose();
                playback?.Dispose();
            }
            finally
            {
                if (camera) camera.targetTexture = null;
                if (output && output.texture == surface) output.texture = previousTexture;
                if (surface) { surface.Release(); Object.Destroy(surface); }
                if (stage) { stage.SetActive(false); Object.Destroy(stage); }
                LiveStages.Remove(stageIndex);
            }
        }
    }
}
