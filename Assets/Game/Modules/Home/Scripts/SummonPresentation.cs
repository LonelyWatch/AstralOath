using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using AstralOath.Client.Skeletons;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Summon
{
    // Receipt opening selects the highest grade, with star count before colour.
    public enum SummonEffectGrade { Blue, Gold, Violet, GoldStars, VioletStars }
    /// <summary>Original summon scene layers and rendered native FMOD events.</summary>
    public sealed class SummonPresentation : ScriptableObject
    {
        public const string Address = "summon/presentation";
        // 三人组合召唤的界面资源，仅在编辑器生成引用，运行时不再按文件名查找。
        public Sprite groupBeach;
        public Sprite groupCoin;
        public Sprite groupDivider;
        public Sprite groupPowder;
        public Sprite groupAccessoryCharm;
        public Sprite groupEquipCharm;
        public Sprite groupGold;
        public Sprite conversionSilver;
        public Sprite conversionFlower1;
        public Sprite conversionFlower2;
        public Sprite groupLeaf;
        public Sprite groupRule;
        public Sprite groupPopup;
        public Sprite groupFrame;
        public BindingMap groupConfirm;
        public Sprite groupGreen;
        public Sprite groupBlue;
        public Sprite groupBrown;
        public Sprite groupBlack;
        public Sprite groupWhite;
        public Sprite groupBalloon;
        public Sprite groupArrow;
        public Sprite groupStar;
        public Sprite groupLight;
        public Sprite groupSelect;
        public Sprite groupLock;
        public Sprite groupZoom;
        public Sprite groupRibbon;
        public Sprite groupShadow;
        // 选择页只持有已收集资源的引用，头像和神器使用召唤窗口内的通用模板。
        public BindingMap selectionSkill;
        public Sprite selectionFrame, selectionRibbon, selectionSss;
        public Sprite pairSlot, pairBackdrop, pairVignette, limitedBadge, contentTag, expeditionTag;
        public string[] expeditionHeroes;
        private const float PixelScale = .01f;
        private const int RenderLayer = 30;

        [Serializable]
        public sealed class Layer
        {
            public string animation;
            public TextAsset skeleton, atlas, particle;
            public string[] pageNames;
            public Texture2D[] pages;
            public float x, y, delay, rotate, speed, scale;
            public bool loop;
        }

        [Serializable]
        public sealed class Phase
        {
            public string id;
            public Layer[] parts;
        }

        [Serializable]
        public sealed class Cue
        {
            public string id;
            public AudioClip clip;
        }

        [SerializeField] private Phase[] phases;
        [SerializeField] private Cue[] cues;
        [SerializeField] private Shader composite;

        // 由召唤演出生成器绑定，所有结果卡共用，随演出资源一同释放。
        public Texture2D resultOrb, resultStar;
        public Material resultAdditive;

        /// <summary>从月光召唤的独立待机组中读取左、右引导员。</summary>
        /// <param name="left">bool，左侧传 true，右侧传 false。</param>
        /// <returns>Layer，原演出中对应的只读资源引用。</returns>
        public Layer Guide(bool left)
        {
            return phases.First(phase => phase.id == "moon_guides").parts[left ? 0 : 1];
        }

        /// <summary>提供与召唤演出相同的透明合成方式。</summary>
        /// <value>Shader，负责合成预乘透明度的相机画面。</value>
        public Shader Composite => composite;

        public void Configure(Phase[] source, Cue[] audio, Shader shader)
        {
            phases = source;
            cues = audio;
            composite = shader;
        }

        public Player CreatePlayer(RawImage output, AudioSource audio) => new Player(this, output, audio);

        public sealed class Player : IDisposable
        {
            private sealed class Part
            {
                internal ISkeletonPlayer skeleton;
                internal SummonParticles particles;
                internal GameObject stage;
                internal string id;
                internal int order;
                internal string[] clips;
                internal float delay, speed, introLength;
                internal bool hold, started, looping;
            }

            private readonly RawImage output;
            private readonly AudioSource audio;
            private readonly List<UiAudioPlayback> effects = new List<UiAudioPlayback>();
            private AudioSource musicSettings;
            private AudioClip themeClip;
            private UiAudioPlayback voice, soundtrack;
            private readonly GameObject scene;
            private readonly Camera camera;
            private readonly Material canvasMaterial;
            private readonly Material previousMaterial;
            private readonly Dictionary<string, Phase> phases = new Dictionary<string, Phase>(StringComparer.Ordinal);
            private readonly Dictionary<string, AudioClip> cues = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
            private readonly Dictionary<TextAsset, SkeletonPlayerSource> sources = new Dictionary<TextAsset, SkeletonPlayerSource>();
            private readonly SkeletonPlayerFactory factory = new SkeletonPlayerFactory();
            private readonly List<Part> active = new List<Part>();
            private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
            private CancellationTokenSource playback;
            private RenderTexture target;
            private ISkeletonPlayer rewardMiniature;
            private MeshFilter miniatureMesh;
            private Part miniatureTrack;
            private Vector2 miniatureRest;
            private Vector3 miniatureRestInScene;
            private Vector2 miniatureGround;
            private float miniatureSize;
            private RectTransform rewardArt;
            private Part rewardTrack;
            private string rewardBone;
            private Vector2 rewardOrigin, rewardRest;
            private float elapsed;
            private int lastTick = -1;
            private bool disposed;

            internal Player(SummonPresentation assets, RawImage output, AudioSource audio)
            {
                if (!output || !audio || !assets.composite)
                    throw new ArgumentException("Summon scene requires its own display surface, audio and composite.");
                this.output = output;
                this.audio = audio;
                foreach (Phase phase in assets.phases) phases.Add(phase.id, phase);
                foreach (Cue cue in assets.cues) cues.Add(cue.id, cue.clip);

                scene = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Native summon scene")) { layer = RenderLayer, hideFlags = HideFlags.HideAndDontSave };
                scene.transform.position = new Vector3(32000, 20000, 0);
                camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Summon scene camera")).AddComponent<Camera>();
                camera.transform.SetParent(scene.transform, false);
                camera.transform.localPosition = new Vector3(0, 0, -10f);
                camera.nearClipPlane = .1f;
                camera.farClipPlane = 20f;
                camera.cullingMask = 1 << RenderLayer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.orthographic = true;
                camera.orthographicSize = 720f * PixelScale;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.depth = -110;
                camera.enabled = false;
                canvasMaterial = new Material(assets.composite) { hideFlags = HideFlags.HideAndDontSave };
                previousMaterial = output.material;
                output.material = canvasMaterial;
                output.enabled = false;
                Canvas.willRenderCanvases += Update;
            }

            public Task PlayOpeningAsync(int rarity, CancellationToken token) =>
                PlayOpeningAsync(rarity >= 5 ? SummonEffectGrade.GoldStars : rarity == 4 ? SummonEffectGrade.Gold : SummonEffectGrade.Blue, token);

            public async Task PlayOpeningAsync(SummonEffectGrade grade, CancellationToken token)
            {
                var operation = StartOperation(token);
                try
                {
                    string opening = grade switch
                    {
                        SummonEffectGrade.VioletStars => "1_violet2",
                        SummonEffectGrade.GoldStars => "1_yellow2",
                        SummonEffectGrade.Violet => "1_violet1",
                        SummonEffectGrade.Gold => "1_yellow1",
                        _ => "1_blue"
                    };
                    SetScenes(opening);
                    camera.Render();
                    Play(grade is SummonEffectGrade.Violet or SummonEffectGrade.VioletStars
                        ? "OpenViolet" : grade != SummonEffectGrade.Blue ? "OpenGold" : "OpenBlue");
                    await WaitUntilAsync(.97f, operation.Token);
                    Play("Hall");
                    await WaitUntilAsync(4.1333f, operation.Token);
                }
                finally { FinishOperation(operation); }
            }

            public async Task PlayRevealAsync(int rarity, bool artifact, CancellationToken token, Action revealReady = null, RectTransform artwork = null, string heroClass = null, Action<float> captionOpacity = null, bool moonlight = false)
            {
                var operation = StartOperation(token);
                try
                {
                    bool violet = rarity >= 4 && !artifact && moonlight;
                    string grade = violet ? "violet" : rarity >= 4 ? "yellow" : "blue";
                    SetHallScene(grade, artifact ? "artifact" : heroClass, rarity >= 5);
                    camera.Render();
                    Play("Figure");
                    await WaitUntilAsync(2.36f, operation.Token);
                    Play(violet ? "BurstViolet" : rarity >= 4 ? "BurstGold" : "BurstBlue");
                    // Cut at the flash plateau (3.667 to 3.80). The foreground scene
                    // starts white and fades out, so waiting for the first fade causes a second flash.
                    await WaitUntilAsync(3.7f, operation.Token);
                    if (artifact)
                    {
                        SetScenes("3_b", "3_artifact_bone", "3_f");
                        Play("ArtifactReveal");
                    }
                    else SetScenes("3_b", "3_character_bone", "3_portrait_bone", "3_f");
                    AttachReward(artwork, artifact);
                    revealReady?.Invoke();
                    captionOpacity?.Invoke(0f);
                    operation.Token.ThrowIfCancellationRequested();
                    camera.Render();
                    // The hall settles into its loop at 2.4s, but the next button is
                    // available when the caption has faded in. Idle playback continues.
                    await WaitUntilAsync(.8f, operation.Token, captionOpacity);
                    captionOpacity?.Invoke(1f);
                }
                finally { FinishOperation(operation); }
            }

            public void PlayTheme(AudioSource music, bool ceremony)
            {
                ThrowIfDisposed();
                if (!music || music == audio) throw new ArgumentException("Summon theme requires its own audio source.", nameof(music));
                var requested = cues[ceremony ? "Ceremony" : "Theme"];
                if (musicSettings == music && themeClip == requested && soundtrack && soundtrack.IsPlaying) return;
                UiAudioPlayback.End(ref soundtrack);
                musicSettings = music;
                themeClip = requested;
                soundtrack = UiAudioPlayback.Play(musicSettings, themeClip, AudioBus.Music, loop: true);
            }

            // Use while presenting the card overview. Reveal and NEW are separate original bank events.
            public void PlayCardFlip(bool rare, bool isNew)
            {
                ThrowIfDisposed();
                Play(rare ? "FlipRare" : "FlipCommon");
                if (isNew) Play("New");
            }

            public void PlaySummary(bool playCue = true)
            {
                ThrowIfDisposed();
                StopEffects();
                StopHeroVoice();
                if (!soundtrack || !soundtrack.IsPlaying)
                    soundtrack = UiAudioPlayback.Play(musicSettings, themeClip, AudioBus.Music, loop: true);
                SetScenes("3_b");
                Advance(2.4f);
                camera.Render();
                if (playCue) Play("Summary");
            }

            public void ShowRewardDetail(bool artifact, RectTransform artwork)
            {
                ThrowIfDisposed();
                if (artifact) SetScenes("3_b", "3_artifact_bone", "3_f");
                else SetScenes("3_b", "3_character_bone", "3_portrait_bone", "3_f");
                AttachReward(artwork, artifact);
                Advance(2.4f);
                // A detail can open after this camera rendered. Publish the final hall and actor together.
                camera.Render();
            }

            public void PlayHeroVoice(string heroId)
            {
                ThrowIfDisposed();
                StopHeroVoice();
                if (cues.TryGetValue("Voice_" + heroId, out var clip) && clip)
                    voice = UiAudioPlayback.Play(audio, clip, AudioBus.Voice);
            }

            public void StopHeroVoice()
            {
                UiAudioPlayback.End(ref voice);
            }

            public void PlayCardReady()
            {
                ThrowIfDisposed();
                Play("FlipReady");
            }

            public void Stop()
            {
                var pending = playback;
                playback = null;
                if (pending != null) pending.Cancel();
                StopSequence();
                UiAudioPlayback.End(ref soundtrack);
                if (output) output.enabled = false;
            }

            private void StopSequence()
            {
                StopEffects();
                StopHeroVoice();
                ClearScene();
                if (camera) camera.enabled = false;
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                Canvas.willRenderCanvases -= Update;
                lifetime.Cancel();
                Stop();
                lifetime.Dispose();
                if (output)
                {
                    output.texture = null;
                    output.material = previousMaterial;
                }
                if (camera) camera.targetTexture = null;
                if (target) target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(canvasMaterial);
                UnityEngine.Object.Destroy(scene);
            }

            private CancellationTokenSource StartOperation(CancellationToken token)
            {
                ThrowIfDisposed();
                token.ThrowIfCancellationRequested();
                if (playback != null)
                {
                    playback.Cancel();
                    StopEffects();
                    StopHeroVoice();
                }
                var next = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
                playback = next;
                return next;
            }

            private void FinishOperation(CancellationTokenSource operation)
            {
                if (ReferenceEquals(playback, operation))
                {
                    playback = null;
                    // Skip transitions within the same ceremony. Preserve the music
                    // and the last rendered image until the summary replaces it.
                    if (operation.IsCancellationRequested) StopSequence();
                }
                operation.Dispose();
            }

            private void ThrowIfDisposed()
            {
                if (disposed) throw new ObjectDisposedException(nameof(Player));
            }

            private void Play(string id)
            {
                if (!cues.TryGetValue(id, out var clip)) return;
                var sound = UiAudioPlayback.Play(audio, clip);
                if (!sound) return;
                effects.RemoveAll(item => !item);
                effects.Add(sound);
            }

            private void StopEffects()
            {
                foreach (var sound in effects)
                    if (sound) sound.FadeOut();
                effects.Clear();
            }

            private void SetHallScene(string grade, string heroClass, bool stars)
            {
                string animation = heroClass switch
                {
                    "artifact" => "artifact",
                    "thief" or "assassin" => "assassin",
                    "soul_weaver" or "manauser" => "manauser",
                    "mage" or "knight" or "ranger" or "warrior" => heroClass,
                    _ => "warrior",
                };
                SetSceneLayers(stars ? new[] { "2_b_" + grade, "2_class", "2_" + grade, "2_" + grade + "_pat" }
                    : new[] { "2_b_" + grade, "2_class", "2_" + grade }, animation);
            }

            private void SetScenes(params string[] names) => SetSceneLayers(names, null);

            private void SetSceneLayers(string[] names, string statueAnimation)
            {
                ClearScene();
                int order = 0;
                try
                {
                    foreach (string name in names)
                    {
                        foreach (Layer source in phases[name].parts)
                            AddLayer(name, source, ++order, name == "2_class" ? statueAnimation : null);
                    }
                    EnsureTarget();
                    camera.enabled = output.enabled = true;
                    elapsed = 0;
                    // This frame's delta belonged to the previous scene.
                    lastTick = Time.frameCount;
                    Advance(0);
                }
                catch
                {
                    Stop();
                    throw;
                }
            }

            private void AddLayer(string phase, Layer layer, int order, string animation)
            {
                var stage = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(layer.particle ? layer.particle.name : layer.skeleton.name)) { layer = RenderLayer };
                stage.transform.SetParent(scene.transform, false);
                var part = new Part { id = phase, order = order, stage = stage, speed = layer.speed, delay = layer.delay / 1000f,
                    clips = (animation ?? layer.animation ?? "").Split(','), hold = layer.loop };
                active.Add(part);
                stage.transform.localPosition = new Vector3(layer.x, layer.y, 0) * PixelScale;
                stage.transform.localScale = Vector3.one * layer.scale;
                stage.transform.localRotation = Quaternion.Euler(0, 0, -layer.rotate);
                if (layer.particle)
                {
                    var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
                    for (int index = 0; index < layer.pages.Length; ++index) textures.Add(layer.pageNames[index], layer.pages[index]);
                    part.particles = new SummonParticles(layer.particle, textures, stage.transform, Vector2.zero, PixelScale, order, false, true);
                    stage.SetActive(false);
                    return;
                }
                if (!sources.TryGetValue(layer.skeleton, out var source))
                {
                    var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
                    for (int index = 0; index < layer.pages.Length; ++index) textures.Add(layer.pageNames[index], layer.pages[index]);
                    source = new SkeletonPlayerSource(layer.skeleton.text, layer.atlas.text, textures, true, PixelScale);
                    sources.Add(layer.skeleton, source);
                }
                part.skeleton = factory.Create(source, stage.transform);
                foreach (Renderer renderer in stage.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.gameObject.layer = RenderLayer;
                    renderer.sortingOrder = order;
                }
                foreach (var clip in part.skeleton.Animations)
                    if (clip.Name == part.clips[0]) part.introLength = clip.Duration;
                stage.SetActive(false);
            }

            public void ShowHeroMiniature(SkeletonPlayerSource source)
            {
                ThrowIfDisposed();
                if (source == null) { ClearMiniature(); return; }
                if (rewardMiniature != null) return;
                miniatureTrack = active.Find(candidate => candidate.id == "3_character_bone");
                if (miniatureTrack == null) return;

                rewardMiniature = factory.Create(source, scene.transform);
                if (rewardMiniature.Skins.Contains("normal")) rewardMiniature.SetSkin("normal");
                if (rewardMiniature.Animations.Any(clip => clip.Name == "idle")) rewardMiniature.Play("idle", true);
                foreach (Renderer renderer in rewardMiniature.Root.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.gameObject.layer = RenderLayer;
                    renderer.sortingOrder = miniatureTrack.order;
                }
                miniatureMesh = rewardMiniature.Root.GetComponent<MeshFilter>();
                var mesh = miniatureMesh.sharedMesh;
                if (!mesh || mesh.bounds.size.y <= 0 ||
                    !TryGetRestPosition(miniatureTrack, "character_small", out miniatureRest))
                {
                    rewardMiniature.Dispose();
                    rewardMiniature = null;
                    return;
                }

                // Keep the authored ground point and a fixed idle-pose size. Moving weapons
                // must not lift the character by changing the mesh's bounds every frame.
                if (!rewardMiniature.TryGetBoneSkeletonPosition("shadow", out miniatureGround))
                    miniatureGround = new Vector2(mesh.bounds.center.x, mesh.bounds.min.y);
                miniatureRestInScene = scene.transform.InverseTransformPoint(
                    miniatureTrack.stage.transform.TransformPoint(miniatureRest));
                miniatureSize = camera.orthographicSize * .78f / mesh.bounds.size.y;
                rewardMiniature.Root.transform.localScale = miniatureSize * Vector3.one;
                UpdateHeroMiniature(0f);
            }

            private void UpdateHeroMiniature(float tick)
            {
                if (rewardMiniature == null ||
                    !miniatureTrack.skeleton.TryGetBoneSkeletonPosition("character_small", out Vector2 position)) return;
                rewardMiniature.Tick(tick);

                Vector3 offset = miniatureTrack.looping
                    ? Vector3.zero
                    : scene.transform.InverseTransformVector(miniatureTrack.stage.transform.TransformVector(position - miniatureRest));
                rewardMiniature.Root.transform.localPosition = miniatureRestInScene + offset -
                    miniatureSize * new Vector3(miniatureGround.x, miniatureGround.y, 0);
            }

            private static bool TryGetRestPosition(Part part, string bone, out Vector2 position)
            {
                float begin = part.skeleton.Time;
                part.skeleton.Seek(part.introLength);
                bool found = part.skeleton.TryGetBoneSkeletonPosition(bone, out position);
                part.skeleton.Seek(begin);
                return found;
            }

            private void AttachReward(RectTransform artwork, bool artifact)
            {
                if (!artwork) return;
                string phase = artifact ? "3_artifact_bone" : "3_portrait_bone";
                string bone = artifact ? "portrait" : "character_big";
                Part part = active.Find(candidate => candidate.id == phase);
                if (part == null) throw new InvalidDataException("Missing native summon attachment " + phase);

                if (!TryGetRestPosition(part, bone, out rewardRest))
                    throw new InvalidDataException("Missing native summon bone " + bone);
                rewardArt = artwork;
                rewardTrack = part;
                rewardBone = bone;
                rewardOrigin = artwork.anchoredPosition;
                UpdateRewardPosition();
            }

            private void UpdateRewardPosition()
            {
                if (!rewardArt || !rewardTrack.skeleton.TryGetBoneSkeletonPosition(rewardBone, out Vector2 position))
                    return;

                // The authored UI anchor positions the artwork once the native entry has finished.
                // The native loop keeps the end anchor. Its sparse keys omit the intro's pivot setup.
                Vector3 relative = rewardTrack.looping
                    ? Vector3.zero
                    : rewardTrack.stage.transform.TransformVector(position - rewardRest);
                Rect rect = output.rectTransform.rect;
                float sceneHeight = camera.orthographicSize * 2f;
                Vector2 canvasOffset = new Vector2(relative.x * rect.width / (sceneHeight * camera.aspect),
                    relative.y * rect.height / sceneHeight);
                Vector3 worldOffset = output.rectTransform.TransformVector(canvasOffset);
                rewardArt.anchoredPosition = rewardOrigin + (Vector2)rewardArt.parent.InverseTransformVector(worldOffset);
            }

            private void ClearMiniature()
            {
                rewardMiniature?.Dispose();
                rewardMiniature = null;
                miniatureMesh = null;
                miniatureTrack = null;
            }

            private void ClearScene()
            {
                ClearMiniature();
                if (rewardArt) rewardArt.anchoredPosition = rewardOrigin;
                rewardArt = null;
                rewardTrack = null;
                rewardBone = null;
                foreach (Part part in active)
                {
                    part.stage.SetActive(false);
                    part.skeleton?.Dispose();
                    part.particles?.Dispose();
                    UnityEngine.Object.Destroy(part.stage);
                }
                active.Clear();
            }

            private void EnsureTarget()
            {
                var pixels = UiRenderSurface.ScreenPixels(output);
                float ratio = pixels.x > 0 && pixels.y > 0 ? Mathf.Clamp((float)pixels.x / pixels.y, 1f, 3f) : 16f / 9f;
                float desiredHeight = Mathf.Min(Mathf.Max(720, pixels.y), UiRenderSurface.MaxDimension / ratio);
                int height = Mathf.Max(1, Mathf.RoundToInt(desiredHeight));
                int width = Mathf.Max(1, Mathf.RoundToInt(desiredHeight * ratio));
                if (target && target.width == width && target.height == height) return;
                var previous = target;
                var replacement = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32) { name = "Original summon canvas" };
                // Canvas can resize after the scene camera has rendered this frame. Seed the replacement
                // before publishing it so the UI always samples a completed frame while dragging.
                var priorActive = RenderTexture.active;
                try
                {
                    if (previous && previous.IsCreated()) Graphics.Blit(previous, replacement);
                    else
                    {
                        RenderTexture.active = replacement;
                        GL.Clear(true, true, Color.black);
                    }
                }
                finally { RenderTexture.active = priorActive; }
                target = replacement;
                camera.targetTexture = replacement;
                camera.aspect = (float)width / replacement.height;
                output.texture = replacement;
                // This can run after Graphic.UpdateMaterial in willRenderCanvases. The current batch
                // needs the same texture as RawImage, and an already submitted batch can still use the old one.
                output.canvasRenderer.SetTexture(replacement);
                if (previous) UnityEngine.Object.Destroy(previous);
            }

            private void Update()
            {
                if (disposed || active.Count == 0 || lastTick == Time.frameCount) return;
                lastTick = Time.frameCount;
                EnsureTarget();
                Advance(Time.unscaledDeltaTime);
            }

            private void Advance(float tick)
            {
                float previous = elapsed;
                elapsed += tick;
                foreach (Part part in active)
                {
                    if (elapsed < part.delay) continue;
                    float now = (elapsed - part.delay) * part.speed;
                    float before = Mathf.Max(0, previous - part.delay) * part.speed;
                    if (part.particles != null)
                    {
                        if (!part.started) { part.stage.SetActive(true); part.started = true; part.particles.Play(); }
                        part.particles.Tick(now - before);
                        continue;
                    }
                    if (!part.started)
                    {
                        part.stage.SetActive(true);
                        part.started = true;
                        part.skeleton.Play(part.clips[0], part.hold && part.clips.Length == 1);
                    }
                    if (!part.looping && part.clips.Length > 1 && now >= part.introLength)
                    {
                        part.looping = true;
                        part.skeleton.Play(part.clips[1], part.hold);
                        part.skeleton.Tick(now - part.introLength);
                    }
                    else part.skeleton.Tick(now - before);
                }
                UpdateRewardPosition();
                UpdateHeroMiniature(tick);
            }

            private async Task WaitUntilAsync(float seconds, CancellationToken token, Action<float> captionOpacity = null)
            {
                while (elapsed < seconds)
                {
                    token.ThrowIfCancellationRequested();
                    if (!output || !output.gameObject.activeInHierarchy)
                        throw new OperationCanceledException("The summon presentation was closed.", token);
                    Update();
                    captionOpacity?.Invoke(Mathf.InverseLerp(.45f, .80f, elapsed));
                    if (elapsed < seconds) await Task.Yield();
                }
                token.ThrowIfCancellationRequested();
            }
        }
    }
}
