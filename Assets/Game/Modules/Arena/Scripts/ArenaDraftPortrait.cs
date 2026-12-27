using AstralOath.Client.Common;
using System;
using System.Collections.Generic;
using AstralOath.Client.Skeletons;
using AstralOath.Client.BattleScene;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Arena
{
    internal sealed class ArenaDraftPortrait : IDisposable
    {
        private const int PreviewLayer = 30;
        // A pair of portraits overlaps the next pair briefly behind the HDR stamp.
        private const float MaxSurfacePixels = 3840f * 2160f;
        // Unlit gold at the point of the native draft rails (left/right midpoint).
        private static readonly Color GuideRailColor = new Color32(200, 173, 136, 255);
        private static readonly Color GuideRailLinear = GuideRailColor.linear;
        private static readonly HashSet<int> ActiveStages = new HashSet<int>();
        private RawImage output;
        // A cold replacement can measure its destination, but does not own its
        // RawImage until ResumeFormation. Even Clear/Dispose must leave it alone.
        private RawImage measurement;
        private RawImage Surface => output ? output : measurement;
        private readonly bool miniature;
        private readonly bool watching;
        private readonly Vector2? nativeEffectSize;
        private readonly Vector2? effectRightFade;
        private readonly bool blendCardLight, centralBanLight, turnGuide, prebanCell, formationLight;
        private readonly List<Color> guideTints;
        private Mesh guideMesh;
        private RectTransform effectPlacement;
        private float effectScale = 1f;
        private bool BanLight => centralBanLight || effectPlacement != null;
        private Material originalMaterial;
        private readonly ISkeletonPlayerFactory factory = new SkeletonPlayerFactory();

        private SkeletonPlayerSource source;
        private string skin;
        private string animation, completionClip;
        private ISkeletonPlayer player;
        private BattleHeroAssets modelArt;
        private BattlePreviewActor.IdleAttachments idleAttachments;
        private GameObject stage;
        private Camera camera;
        private RenderTexture target;
        private bool renderRequested = true;
        private RawImage fittedMiniature;
        private Vector2 fittedSize, fittedScale;
        private int fittedWidth,fittedHeight;
        private Material material;
        private sealed class ParticleTrack
        {
            internal BattleHudParticles Particles;
            internal GameObject Anchor;
            internal string Bone;
            internal float Delay;
        }
        private readonly List<ParticleTrack> particleTracks = new List<ParticleTrack>();
        private Bounds framingBounds;
        private int stageIndex = -1;
        private bool disposed;
        private bool oneShot, feedbackActive;
        private float feedbackElapsed;
        private Vector2 feedbackOrigin;
        private static readonly int WhiteFlashId = Shader.PropertyToID("_WhiteFlash");
        // Visual feedback parameters; the source CSB does not author the portrait's runtime tween.
        private const float FeedbackDuration = .30f;
        private const float FeedbackRise = .08f;
        private const float FeedbackHeight = 20f;

        private ArenaDraftPortrait() { miniature = true; }

        internal static ArenaDraftPortrait PrepareFormation(RawImage slot) =>
            new ArenaDraftPortrait { measurement = slot };

        internal ArenaDraftPortrait(RawImage output, bool miniature)
            : this(output, miniature, null) { }

        internal ArenaDraftPortrait(RawImage output, bool miniature = false, Vector2? nativeEffectSize = null,
            Vector2? effectRightFade = null, bool blendCardLight = false, bool centralBanLight = false,
            bool turnGuide = false, bool prebanCell = false, bool formationLight = false, bool watching = false)
        {
            this.output = output ? output : throw new ArgumentNullException(nameof(output));
            this.miniature = miniature;
            this.watching = watching;
            if (nativeEffectSize.HasValue && (nativeEffectSize.Value.x <= 0 || nativeEffectSize.Value.y <= 0))
                throw new ArgumentOutOfRangeException(nameof(nativeEffectSize));
            this.nativeEffectSize = nativeEffectSize;
            this.effectRightFade = effectRightFade;
            this.blendCardLight = blendCardLight;
            this.centralBanLight = centralBanLight;
            this.formationLight = formationLight;
            this.turnGuide = turnGuide;
            this.prebanCell = prebanCell;
            if (turnGuide && QualitySettings.activeColorSpace == ColorSpace.Linear)
                guideTints = new List<Color>(16); // Four authored additive quads.
            originalMaterial = output.material;
            output.raycastTarget = false;
            output.enabled = false;
        }

        internal static SkeletonPlayerSource CreateSource(TextAsset skeleton, TextAsset atlas, Texture2D page)
        {
            if (!skeleton || !atlas || !page) return null;
            using var reader = new System.IO.StringReader(atlas.text);
            string name;
            do { name = reader.ReadLine()?.Trim().TrimStart('\uFEFF'); }
            while (name != null && name.Length == 0);
            if (string.IsNullOrEmpty(name)) return null;
            return new SkeletonPlayerSource(skeleton.text, atlas.text,
                new Dictionary<string, Texture2D>(StringComparer.Ordinal) { [name] = page }, premultipliedAlpha: true);
        }

        internal bool Show(SkeletonPlayerSource source, string skin = null, string animation = null)
            => ShowSource(source, skin, animation, null);

        // source 为身体，skin 为指定皮肤，art 是当前席位的待机挂件清单。返回 bool 表示能否展示。
        internal bool ShowModel(SkeletonPlayerSource source, string skin, BattleHeroAssets art)
            => ShowSource(source, skin, null, art);

        // 展示 source 的 skin 和 animation，art 仅供编队使用。返回 bool 表示能否展示。
        private bool ShowSource(SkeletonPlayerSource source, string skin, string animation, BattleHeroAssets art)
        {
            if (disposed || !Surface) return false;
            if (source == null) { Clear(); return false; }
            bool same = !oneShot && ReferenceEquals(this.source, source) && this.skin == skin && this.animation == animation;
            if (same && player != null && modelArt == art) return true;
            modelArt = art;
            oneShot = false;
            completionClip = null;
            effectPlacement = null;
            effectScale = 1f;
            this.source = source;
            this.skin = skin;
            this.animation = animation;
            // The formation presenter schedules creation and the first render together.
            // Finishing several parallel decodes must not allocate every stage in one frame.
            if (measurement) return true;
            if (!Surface.gameObject.activeInHierarchy)
            {
                ReleaseStage();
                return true;
            }
            return StartPlayer();
        }

        internal bool PlayOneShot(SkeletonPlayerSource source, string animation, RectTransform placement = null,
            float scale = 1f, string loopAfter = null)
        {
            if (disposed || !output) return false;
            if (source == null || string.IsNullOrWhiteSpace(animation)) { Clear(); return false; }
            ResetFeedback();
            this.source = source;
            modelArt = null;
            this.skin = null;
            this.animation = animation;
            oneShot = true;
            completionClip = loopAfter;
            effectPlacement = placement;
            effectScale = scale;
            if (!output.gameObject.activeInHierarchy)
            {
                ReleaseStage();
                return true;
            }
            return StartPlayer();
        }

        internal bool IsVisible => output && output.enabled;

        // Publishing a RawImage texture alone does not guarantee that its preview
        // camera has ever drawn the idle pose. Flush before revealing a cold team.
        internal bool DrawFormationFrame()
        {
            if (!miniature || disposed || !Surface || !Surface.gameObject.activeInHierarchy || !renderRequested) return false;
            if (measurement && source != null && player == null && !StartPlayer()) return false;
            if ((output && !output.enabled) || !camera || player == null) return false;
            try
            {
                FrameOutput();
                if (!camera.isActiveAndEnabled || !target || (output && output.texture != target) ||
                    camera.targetTexture != target) return false;
                camera.Render();
                return target && target.IsCreated();
            }
            catch (Exception error)
            {
                Debug.LogException(error, output);
                return false;
            }
        }

        // Ready teams may exchange slots. Leave the last frame with its actor, not
        // with the old slot. Parked stages have no active camera or mesh renderer.
        internal long FormationPixels => target ? (long)target.width * target.height : 0;

        internal bool ParkFormation()
        {
            if (!miniature || (!measurement && !IsVisible) || !target || !stage || !camera || player == null) return false;
            ResetFeedback();
            camera.enabled = false;
            stage.SetActive(false);
            if (output)
            {
                output.enabled = false;
                output.texture = null;
                output.material = originalMaterial;
            }
            measurement = null;
            output = null;
            fittedMiniature=null;
            originalMaterial = null;
            return true;
        }

        internal bool ResumeFormation(RawImage slot)
        {
            if (!miniature || output || !slot || !target || !stage || !camera || player == null) return false;
            output = slot;
            originalMaterial = output.material;
            output.raycastTarget = false;
            stage.SetActive(true);
            FrameOutput(); // Fit the destination slot, including previously empty positions.
            output.texture = target;
            output.material = material;
            output.enabled = true;
            camera.enabled = renderRequested && target;
            return true;
        }

        internal void SetRenderCameraActive(bool active)
        {
            if (renderRequested == active) return;
            renderRequested = active;
            if (!active) ReleaseTarget();
            else if (camera && player != null) FrameOutput();
        }

        internal void AddParticles(TextAsset definition, IReadOnlyDictionary<string, Texture2D> textures,
            float delay, float angle)
        {
            ReleaseParticles();
            AddParticleTrack(definition, textures, delay, angle, 5);
        }

        internal void AddParticleTrack(TextAsset definition, IReadOnlyDictionary<string, Texture2D> textures,
            float delay, float angle, int order, string bone = null)
        {
            if (!definition || !stage) return;
            var particleAnchor = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Draft effect particles")) { layer = PreviewLayer };
            particleAnchor.transform.SetParent(stage.transform, false);
            particleAnchor.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            particleAnchor.transform.localScale = Vector3.one * effectScale;
            var particles = new BattleHudParticles(definition, textures, particleAnchor.transform, Vector2.zero, .01f, order,
                premultiplied: true, sourceColorsSrgb: true);
            var track = new ParticleTrack { Particles = particles, Anchor = particleAnchor, Delay = delay, Bone = bone };
            particleTracks.Add(track);
            PositionTrack(track);
            if (blendCardLight || BanLight || formationLight)
                foreach (var renderer in particleAnchor.GetComponentsInChildren<MeshRenderer>(true))
                    ConfigureEffectLight(renderer, particle: true);
            if (delay == 0f) particles.Play();
        }

        private void PositionTrack(ParticleTrack track)
        {
            if (track.Bone == null || !player.TryGetBoneSkeletonPosition(track.Bone, out var center)) return;
            track.Anchor.transform.position = player.Root.transform.TransformPoint(center);
            if (player.TryGetBonePose(track.Bone, out var pose))
                track.Anchor.transform.localScale = new Vector3(pose.LocalScale.x, pose.LocalScale.y, 1f) * effectScale;
        }

        internal void SetDesaturation(float amount)
        {
            if (material) material.SetFloat("_Desaturation", amount);
        }

        internal void PlaySelectionFeedback()
        {
            if (disposed || !output || !output.enabled || !output.gameObject.activeInHierarchy) return;
            ResetFeedback();
            feedbackOrigin = output.rectTransform.anchoredPosition;
            feedbackElapsed = 0;
            feedbackActive = true;
            if (material) material.SetFloat(WhiteFlashId, 1f);
        }

        internal void ResetFeedback()
        {
            if (feedbackActive && output) output.rectTransform.anchoredPosition = feedbackOrigin;
            feedbackActive = false;
            feedbackElapsed = 0;
            if (material) material.SetFloat(WhiteFlashId, 0f);
        }

        internal void Tick(float unscaledDeltaTime)
        {
            // A manual first render can re-enter willRenderCanvases. The staged camera
            // belongs to the presenter until it is attached to a visible slot.
            if (measurement && !disposed) return;
            if (disposed || !output || !output.gameObject.activeInHierarchy)
            {
                if (stage) ReleaseStage();
                return;
            }
            if (source == null || (player == null && !StartPlayer())) return;
            FrameOutput(reuseMiniatureLayout:true);
            // Formation can load four previews in the frame that starts the ban reveal.
            // Keep the stamp's impact visible instead of consuming its whole clip in that frame.
            if (oneShot && BanLight && !prebanCell) unscaledDeltaTime = Mathf.Min(unscaledDeltaTime, .10f);
            // Mesh and texture allocation can make the first rendered formation frame longer than the flash.
            if (oneShot && formationLight) unscaledDeltaTime = Mathf.Min(unscaledDeltaTime, .067f);
            float before = player.Time;
            if (unscaledDeltaTime > 0)
            {
                player.Tick(unscaledDeltaTime);
                idleAttachments?.Tick(unscaledDeltaTime);
                if (guideMesh) ApplyGuideOpacity();
            }
            foreach (var track in particleTracks)
            {
                PositionTrack(track);
                float activeTime = unscaledDeltaTime;
                if (track.Delay > 0f)
                {
                    activeTime = Mathf.Max(0f, unscaledDeltaTime - track.Delay);
                    track.Delay = Mathf.Max(0f, track.Delay - unscaledDeltaTime);
                    if (track.Delay == 0f) track.Particles.Play();
                }
                if (activeTime > 0f) track.Particles.Tick(activeTime);
            }
            if (oneShot && player.Time >= player.Duration)
            {
                if (completionClip == null)
                {
                    if (formationLight)
                    {
                        foreach (var track in particleTracks) track.Particles.StopEmission();
                        if (particleTracks.Exists(track => track.Particles.HasLiveParticles)) return;
                    }
                    Clear();
                    return;
                }
                // Keep the authored particles and the render target across a requested intro-to-loop handoff.
                float overflow = Mathf.Max(0f, before + unscaledDeltaTime - player.Duration);
                animation = completionClip;
                completionClip = null;
                oneShot = false;
                player.Play(animation, true);
                if (overflow > 0f) player.Tick(overflow);
            }
            if (feedbackActive)
            {
                feedbackElapsed += Mathf.Max(0, unscaledDeltaTime);
                if (feedbackElapsed >= FeedbackDuration) ResetFeedback();
                else
                {
                    float rise = feedbackElapsed / FeedbackRise;
                    float fall = (feedbackElapsed - FeedbackRise) / (FeedbackDuration - FeedbackRise);
                    float height = feedbackElapsed <= FeedbackRise
                        ? Mathf.SmoothStep(0, 1, rise) : 1f - Mathf.SmoothStep(0, 1, fall);
                    output.rectTransform.anchoredPosition = feedbackOrigin + Vector2.up * (FeedbackHeight * height);
                    if (material) material.SetFloat(WhiteFlashId,
                        1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.04f, .18f, feedbackElapsed)));
                }
            }
        }

        internal void Clear()
        {
            source = null;
            modelArt = null;
            skin = null;
            animation = null;
            oneShot = false;
            completionClip = null;
            effectPlacement = null;
            effectScale = 1f;
            ReleaseStage();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Clear();
        }

        // 无参数、无返回值。挂件仍需读取身体姿态，必须先于身体释放。
        private void ReleasePlayer()
        {
            idleAttachments?.Dispose();
            idleAttachments = null;
            player?.Dispose();
            player = null;
        }

        private bool StartPlayer()
        {
            try
            {
                ResetFeedback();
                ReleaseParticles();
                if (!stage) CreateStage();
                material.SetFloat("_PreserveBanLight", BanLight || turnGuide || formationLight ? 1f : 0f);
                ReleasePlayer();
                player = factory.Create(source, stage.transform);
                player.Root.transform.localScale *= effectScale;
                var chosenSkin = skin ?? (miniature || nativeEffectSize.HasValue ? null : "normal");
                if (chosenSkin != null && HasSkin(chosenSkin)) player.SetSkin(chosenSkin);

                string clip = animation ?? (miniature && !HasAnimation("idle") && HasAnimation("b_idle") ? "b_idle" : "idle");
                if (!HasAnimation(clip) && animation == null)
                    foreach (var candidate in player.Animations)
                        if (candidate.Duration > 0)
                        {
                            clip = candidate.Name;
                            break;
                        }

                if (completionClip != null && !HasAnimation(completionClip))
                    throw new ArgumentException("未知骨骼动画 " + completionClip);
                if (HasAnimation(clip)) player.Play(clip, !oneShot);
                else if (animation != null) throw new ArgumentException("未知骨骼动画 " + clip);

                var mesh = player.Root.GetComponent<MeshFilter>().sharedMesh;
                if (!mesh || mesh.vertexCount == 0) throw new InvalidOperationException("骨骼预览没有可见网格。");
                if (blendCardLight || BanLight || turnGuide || formationLight)
                    ConfigureEffectLight(player.Root.GetComponent<MeshRenderer>(), particle: false);
                if (guideTints != null)
                {
                    guideMesh = mesh;
                    ApplyGuideOpacity();
                }
                if (modelArt)
                    idleAttachments = new BattlePreviewActor.IdleAttachments(stage.transform, player, modelArt.skillAssets);
                framingBounds = mesh.bounds;
                FrameOutput();
                if (output)
                {
                    output.material = material;
                    output.enabled = true;
                }
                return true;
            }
            catch (Exception error)
            {
                Debug.LogException(error, output);
                Clear();
                return false;
            }
        }

        private void ApplyGuideOpacity()
        {
            // The source varies additive light intensity in display space. The UI composite
            // applies its node alpha once more after the linear render target.
            float nodeAlpha = output.color.a;
            if (nodeAlpha <= 0f) return;
            guideMesh.GetColors(guideTints);
            // Both source skeletons draw two identical arrow quads over the gold edge,
            // followed by arrow_glow and the wide flash. Display-space addition on the
            // lit rail emits more light than adding the same colours against black.
            for (int i = 0; i < guideTints.Count; i += 4)
            {
                var tint = guideTints[i];
                if (i < 8)
                {
                    float combinedAlpha = 2f * nodeAlpha;
                    // The recorded edge stays cool-white through the 0x47 trough. Match
                    // its measured contrast on gold while retaining the source timing.
                    float pulse = Mathf.InverseLerp(71f / 255f, 1f, tint.a);
                    float lineIntensity = Mathf.Lerp(.40f, .90f, pulse);
                    var litRail = GuideRailColor + tint * (combinedAlpha * lineIntensity);
                    tint = ((litRail.linear - GuideRailLinear) / combinedAlpha).gamma;
                    tint.a = 1f;
                }
                else tint.a = Mathf.GammaToLinearSpace(tint.a * nodeAlpha) / nodeAlpha;
                for (int vertex = i; vertex < i + 4; vertex++) guideTints[vertex] = tint;
            }
            guideMesh.SetColors(guideTints);
        }

        private void ConfigureEffectLight(MeshRenderer renderer, bool particle)
        {
            // Additive RGB must not contribute to the offscreen coverage mask.
            foreach (var layer in renderer.sharedMaterials)
            {
                // Particle vertices already use linear colors. The Spine keys are sRGB.
                if (!particle && QualitySettings.activeColorSpace == ColorSpace.Linear)
                    layer.SetFloat("_SrgbVertexTint", 1f);
                if (layer.GetInt("_DstBlend") != (int)UnityEngine.Rendering.BlendMode.One) continue;
                layer.SetInt("_SrcAlphaBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                layer.SetInt("_DstAlphaBlend", (int)UnityEngine.Rendering.BlendMode.One);
                // Both native additive atlases store emitted intensity in their premultiplied
                // RGB. Unpremultiplying widens the faint light far beyond the floor tile.
                if (turnGuide || formationLight) layer.SetFloat("_PmaSrgb", 0f);
                if (formationLight) continue;
                if (!particle)
                {
                    if (effectPlacement)
                    {
                        // The small card reveal keeps a concentrated flash at the stamp.
                        // Reduce the low-alpha red Spine halo before compositing it over the card.
                        layer.SetFloat("_SoftEmissionFalloff", 1f);
                        layer.SetFloat("_PresentationOpacity", .68f);
                    }
                    continue;
                }
                // ui_pre_banned's additive emitters explicitly author SRC_ALPHA, ONE.
                // Their atlas is premultiplied; the native blend still attenuates the soft edges.
                if (prebanCell)
                    layer.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                // The broad native halo and compact sparks use different textures.
                // Keep the spark cores bright while letting the halo fall away quickly.
                bool banHalo = BanLight && layer.mainTexture && SourceAssetKey.Of(layer.mainTexture) == "pati_03";
                if (!BanLight || banHalo) layer.SetFloat("_SoftEmissionFalloff", 1f);
                if (banHalo) layer.SetFloat("_PresentationOpacity", .34f);
            }
        }

        private bool HasSkin(string name)
        {
            foreach (var value in player.Skins)
                if (value == name) return true;
            return false;
        }

        private bool HasAnimation(string name)
        {
            foreach (var value in player.Animations)
                if (value.Name == name) return true;
            return false;
        }

        private void CreateStage()
        {
            var shader = Resources.Load<Shader>(global::AstralOath.Client.Common.SourceAssetKey.LabelFor("AstralOathArenaDraftPortrait"));
            if (!shader) throw new InvalidOperationException("缺少竞技场预览的透明合成 Shader。");

            stageIndex = 0;
            while (!ActiveStages.Add(stageIndex)) stageIndex++;
            stage = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Arena draft preview")) { layer = PreviewLayer, hideFlags = HideFlags.HideAndDontSave };
            var uiScene=Surface.gameObject.scene;
            if(!uiScene.IsValid()||!uiScene.isLoaded)throw new InvalidOperationException("A preview stage requires its live UI scene.");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(stage,uiScene);
            // Distinct camera frustums also isolate simultaneous preview slots on this layer.
            stage.transform.position = new Vector3(16384 + stageIndex * 256, 16384, stageIndex * 48);
            var cameraObject = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Preview camera"), typeof(Camera)) { hideFlags = HideFlags.HideAndDontSave };
            cameraObject.transform.SetParent(stage.transform, false);
            camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << PreviewLayer;
            camera.orthographic = true;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 20;
            camera.allowHDR = nativeEffectSize.HasValue && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            camera.allowMSAA = false;
            camera.depth = -100;
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            if (nativeEffectSize.HasValue && !turnGuide && !formationLight) material.SetFloat("_SoftEffectEdges", 1f);
            if (blendCardLight) material.SetFloat("_BlendCardLight", 1f);

            if (effectRightFade.HasValue)
            {
                var fade = effectRightFade.Value;
                material.SetVector("_RightFade", new Vector4(fade.x, fade.y, 0f, 0f));
            }
        }

        // bool reuseMiniatureLayout 指示当前是待机更新。返回 void，屏幕、席位尺寸和缩放未变化时沿用上次相机与纹理。
        private void FrameOutput(bool reuseMiniatureLayout=false)
        {
            var rect = Surface.rectTransform.rect;
            if(miniature && !nativeEffectSize.HasValue)
            {
                var surface=Surface.rectTransform;
                var canvas=Surface.canvas;
                // 透视与世界空间的像素大小也受深度影响，仍按原有逻辑重新投影。
                var root=canvas?canvas.rootCanvas:null;
                if(reuseMiniatureLayout && target && target.IsCreated() && camera.enabled && root &&
                   root.renderMode==RenderMode.ScreenSpaceOverlay && fittedMiniature==Surface &&
                   fittedSize==rect.size && fittedScale==(Vector2)surface.lossyScale &&
                   fittedWidth==Screen.width && fittedHeight==Screen.height)return;
                fittedMiniature=Surface;
                fittedSize=rect.size; fittedScale=surface.lossyScale;
                fittedWidth=Screen.width;fittedHeight=Screen.height;
            }
            float aspect = Mathf.Clamp(rect.width / Mathf.Max(rect.height, 1), .1f, 10f);
            camera.aspect = aspect;
            if (nativeEffectSize.HasValue)
            {
                // Effect sources use .01 world units per native pixel and an authored origin.
                var size = nativeEffectSize.Value;
                float halfHeight = Mathf.Max(size.y, size.x / aspect) * .005f;
                camera.orthographicSize = halfHeight;
                var center = new Vector3(0, 0, -10);
                if (effectPlacement && rect.width > 0f && rect.height > 0f)
                {
                    var stamp = effectPlacement.TransformPoint(effectPlacement.rect.center);
                    Vector2 local = (Vector2)output.rectTransform.InverseTransformPoint(stamp) - rect.center;
                    center.x = -local.x / rect.width * halfHeight * 2f * aspect;
                    center.y = -local.y / rect.height * halfHeight * 2f;
                }
                camera.transform.localPosition = center;
            }
            else if (miniature)
            {
                // Enlarge only the model surface about its authored floor point. The input,
                // floor ring and change control stay on the prefab slot. Keeping the wider
                // render area preserves the existing framing allowance for large weapons.
                const float addedScale = .5f;
                const float floorY = 50f / 240f;
                var surface = Surface.rectTransform;
                var min = new Vector2(-addedScale * .5f, -addedScale * floorY);
                var max = new Vector2(1f + addedScale * .5f, 1f + addedScale * (1f - floorY));
                if (surface.anchorMin != min || surface.anchorMax != max || surface.offsetMin != Vector2.zero || surface.offsetMax != Vector2.zero)
                {
                    surface.anchorMin = min;
                    surface.anchorMax = max;
                    surface.offsetMin = surface.offsetMax = Vector2.zero;
                }

                // Size the camera from the initial pose once; subsequent animation cannot zoom or shift the floor.
                float pixelsPerUnit = MiniaturePixelsPerUnit(framingBounds);
                camera.orthographicSize = 120f / pixelsPerUnit;
                camera.transform.localPosition = new Vector3(0, 70f / pixelsPerUnit, -10);
            }
            else if (watching)
            {
                // pvplive_ready_watching: portrait=(640,-457), scale1.3, height720.
                camera.orthographicSize = 720f / (130f * 2f);
                camera.transform.localPosition = new Vector3(0, (360f + 457f) / 130f, -10);
            }
            else
            {
                // pvplive_ready: n_portrait=(500,-375), scale=1.2, visible canvas=998x720.
                // The player uses .01 units/source pixel; retaining this origin preserves
                // each hero's authored face position instead of normalizing their bounds.
                camera.orthographicSize = 3f;
                camera.transform.localPosition = new Vector3(-1f / 120f, 735f / 120f, -10);
            }
            if (renderRequested) FitRenderTarget();
        }

        private void FitRenderTarget()
        {
            var canvas = Surface.canvas;
            if (canvas) canvas = canvas.rootCanvas;
            var uiCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var surface = Surface.rectTransform;
            var rect = surface.rect;
            Vector2 Project(float x, float y) =>
                RectTransformUtility.WorldToScreenPoint(uiCamera, surface.TransformPoint(new Vector3(x, y)));
            var origin = Project(rect.xMin, rect.yMin);
            var width = Mathf.RoundToInt(Vector2.Distance(origin, Project(rect.xMax, rect.yMin)));
            var height = Mathf.RoundToInt(Vector2.Distance(origin, Project(rect.xMin, rect.yMax)));
            if (width <= 0 || height <= 0) { ReleaseTarget(); return; }

            var maxSide = Mathf.Min(4096, SystemInfo.maxTextureSize);
            float scale = Mathf.Min(1f, maxSide / (float)Mathf.Max(width, height));
            scale = Mathf.Min(scale, Mathf.Sqrt(MaxSurfacePixels / ((float)width * height)));
            width = Mathf.Max(1, Mathf.RoundToInt(width * scale));
            height = Mathf.Max(1, Mathf.RoundToInt(height * scale));
            if (target && target.width == width && target.height == height) return;

            ReleaseTarget();
            var format = camera.allowHDR ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            // Skeletons and particles use ordered transparent passes with ZWrite Off.
            target = new RenderTexture(width, height, 0, format)
            {
                name = "Arena draft preview",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            camera.targetTexture = target;
            if (output) output.texture = target;
            camera.enabled = true;
        }

        private void ReleaseTarget()
        {
            if (!target) return;
            if (camera)
            {
                camera.enabled = false;
                camera.targetTexture = null;
            }
            if (output) output.texture = null;
            target.Release();
            DestroyOwned(target);
            target = null;
        }

        private static float MiniaturePixelsPerUnit(Bounds bounds)
        {
            const float nominal = 29f;
            // Eight native pixels of breathing room on all four sides.
            float scale = nominal;
            if (bounds.min.x < 0) scale = Mathf.Min(scale, 112f / -bounds.min.x);
            if (bounds.max.x > 0) scale = Mathf.Min(scale, 112f / bounds.max.x);
            if (bounds.min.y < 0) scale = Mathf.Min(scale, 42f / -bounds.min.y);
            if (bounds.max.y > 0) scale = Mathf.Min(scale, 182f / bounds.max.y);
            return Mathf.Max(.01f, scale);
        }

        private void ReleaseParticles()
        {
            foreach (var track in particleTracks)
            {
                track.Particles.Dispose();
                if (!track.Anchor) continue;
                track.Anchor.SetActive(false);
                DestroyOwned(track.Anchor);
            }
            particleTracks.Clear();
        }

        private void ReleaseStage()
        {
            ResetFeedback();
            ReleaseTarget();
            if (output)
            {
                output.texture = null;
                output.material = originalMaterial;
                output.enabled = false;
            }
            camera = null;
            ReleaseParticles();
            guideMesh = null;
            ReleasePlayer();
            if (stage)
            {
                stage.SetActive(false);
                DestroyOwned(stage);
                stage = null;
            }
            if (stageIndex >= 0)
            {
                ActiveStages.Remove(stageIndex);
                stageIndex = -1;
            }
            if (material)
            {
                DestroyOwned(material);
                material = null;
            }
        }

        private static void DestroyOwned(Object value)
        {
            if (!value) return;
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }
    }
}
