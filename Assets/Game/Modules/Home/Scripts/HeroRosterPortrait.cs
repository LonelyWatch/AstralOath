using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Home
{
    /// <summary>One isolated source portrait camera. The inventory page owns its lifetime.</summary>
    public sealed class HeroRosterPortrait : IDisposable
    {
        private const int Layer = 30;
        private readonly RawImage output;
        private readonly Material authoredMaterial;
        private readonly int renderSize;
        private readonly int positionOffset;
        private string sourceSkin;
        private readonly bool animated;
        private readonly bool matchSurfaceAspect;
        private readonly bool fitFullBody;
        private readonly bool equipment;
        private CharacterUiArt art;
        private CharacterArtBinding<SkeletonPlayerSource> binding;
        private Action<bool> ready;
        private string displayedId, fallbackId;
        private HeroArtImages fallbackImages;
        private Image fallbackImage;
        private HomeHeroArt.PromotionStar pendingStar;
        private RawImage pendingLight;
        private readonly float framing, headFocus;
        private readonly HomeHeroArt.GrowthCircle growthCircle;
        private readonly Shader promotionRingShader;
        private HeroGrowthCirclePlayback circlePlayer;
        private bool skillFraming, imprintFraming;
        private HeroPromotionStarPlayback promotionPlayer;
        private GameObject stage;
        private Camera camera;
        private RenderTexture target;
        private Material material;
        private ISkeletonPlayer player;
        private SkeletonPlayerSource source;
        private bool visible;
        private int lastFrame = -1;
        private RectTransform authoredStage;
        private float sourceHeight, zoomFrom=1f, zoomSeconds, zoomElapsed;
        private Vector2 stageAnchor, sourceOrigin;
        private float equipmentFrom=1f, equipmentTo=1f, equipmentSeconds, equipmentElapsed;
        private readonly Vector3[] stageCorners=new Vector3[4];

        // layout 为布局 RectTransform，height 为源画布高度，originAnchor、originOffset 为原点锚点与位移。
        // skill 与 imprint 决定法阵取景，不改人物骨骼。无返回值。
        public void FrameToStage(RectTransform layout,float height,Vector2 originAnchor,Vector2 originOffset,bool skill=false,bool imprint=false)
        {
            if(!layout || height<=0)throw new ArgumentException("A source stage with positive height is required.");
            authoredStage=layout;sourceHeight=height;stageAnchor=originAnchor;sourceOrigin=originOffset;
            skillFraming=skill;
            imprintFraming=imprint;
            ApplyStageFrame();
            circlePlayer?.SetSkillFraming(camera,skillFraming,imprintFraming);
        }

        public void BeginZoom(float initialScale,float seconds)
        {
            zoomFrom=Mathf.Max(.01f,initialScale);
            zoomSeconds=Mathf.Max(0,seconds);zoomElapsed=0;
            ApplyStageFrame();
        }

        // Measured from the same hero in the 149.475–149.845s reference transition.
        // These are project camera units fitted to that visible framing, not CSB camera fields.
        public void SetOverview(bool value, bool animate=true)
        {
            if(!equipment)return;
            float target=value ? .64f : 1f;
            if(animate && Mathf.Approximately(equipmentTo,target))return;
            equipmentFrom=animate ? EquipmentScale : target;
            equipmentTo=target;
            equipmentSeconds=animate ? .38f : 0f;
            equipmentElapsed=0f;
            ApplyStageFrame();
        }

        private float EquipmentScale
        {
            get
            {
                float t=equipmentSeconds<=0 ? 1f : Mathf.Clamp01(equipmentElapsed/equipmentSeconds);
                return Mathf.Lerp(equipmentFrom,equipmentTo,1f-Mathf.Pow(1f-t,3f));
            }
        }

        private void ApplyStageFrame()
        {
            if(equipment && !authoredStage)
            {
                if(!camera)return;
                float size=4.5f*EquipmentScale;
                camera.orthographicSize=size;
                camera.transform.localPosition=new Vector3(-.25f,4.5f+(4.5f-size)*.8f,-10f);
                return;
            }
            if(!camera || !authoredStage || authoredStage.rect.height<=0 || !output)return;
            output.rectTransform.GetWorldCorners(stageCorners);
            Vector3 lower=authoredStage.InverseTransformPoint(stageCorners[0]);
            Vector3 upper=authoredStage.InverseTransformPoint(stageCorners[2]);
            var bounds=authoredStage.rect;
            float units=sourceHeight/bounds.height;
            Vector2 origin=bounds.min+Vector2.Scale(bounds.size,stageAnchor)+sourceOrigin/units;
            Vector2 centre=((Vector2)lower+(Vector2)upper)*.5f;
            // The original portrait widget composes 0.8-scale artwork in these Cocos stages.
            const float sourceWorldUnits=.01f/.8f;
            float halfHeight=(upper.y-lower.y)*units*sourceWorldUnits*.5f;
            float t=zoomSeconds<=0?1:Mathf.Clamp01(zoomElapsed/zoomSeconds);
            float scale=Mathf.Lerp(zoomFrom,1f,1f-Mathf.Pow(1f-t,3));
            camera.orthographicSize=halfHeight*scale;
            var position=(centre-origin)*units*sourceWorldUnits;
            // Zoom around the upper torso instead of pulling the feet up from the source origin.
            position.y+=halfHeight*.24f*(1f-scale);
            camera.transform.localPosition=new Vector3(position.x,position.y,-10);
        }

        public HeroRosterPortrait(RawImage equipmentPortrait)
            : this(equipmentPortrait, 768, matchSurfaceAspect: true) { equipment = true; }

        public HeroRosterPortrait(RawImage output, int renderSize, bool animated = true,
            int positionOffset = 0, float framing = 1.07f, float headFocus = 0f, HomeHeroArt.GrowthCircle growthCircle=null,
            bool matchSurfaceAspect=false, bool fitFullBody=false)
            : this(output,renderSize,animated,positionOffset,framing,headFocus,growthCircle,matchSurfaceAspect,null)
        { this.fitFullBody=fitFullBody; }

        internal HeroRosterPortrait(RawImage output,int renderSize,bool animated,int positionOffset,
            float framing,float headFocus,HomeHeroArt.GrowthCircle growthCircle,bool matchSurfaceAspect,Shader promotionRingShader)
        {
            this.output = output;
            authoredMaterial = output && output.material != output.defaultMaterial ? output.material : null;
            this.renderSize = renderSize;
            this.animated = animated;
            this.positionOffset = positionOffset;
            this.framing = framing;
            this.headFocus = headFocus;
            this.growthCircle=growthCircle;
            this.matchSurfaceAspect=matchSurfaceAspect;
            this.promotionRingShader=promotionRingShader;
        }

        public void Attach(CharacterUiArt characterArt, BindingScope owner)
        {
            binding?.Dispose();
            art = characterArt ?? throw new ArgumentNullException(nameof(characterArt));
            binding = new CharacterArtBinding<SkeletonPlayerSource>(owner, next =>
            {
                if (next == null) Clear();
                else { bool shown = ShowSource(next); if(shown) ApplyPromotionStar(); ready?.Invoke(shown); }
            }, Debug.LogException);
        }

        public bool Show(HomeHeroArt.Hero hero, Action<bool> whenReady = null)
        {
            _ = ShowAsync(hero,whenReady);
            return player != null && RenderVisible(true);
        }

        // A prepared portrait transfers its lease to this slot. When the key already
        // matches, the existing display stays alive and the unused lease is released.
        public Task ShowAsync(HomeHeroArt.Hero hero, Action<bool> whenReady = null,
            CharacterArtLease<SkeletonPlayerSource> prepared = null)
        {
            if (binding == null) throw new InvalidOperationException("Attach character art before showing a hero.");
            if (hero == null || !output)
            {
                prepared?.Dispose();
                SetVisible(false);
                whenReady?.Invoke(false);
                return Task.CompletedTask;
            }
            ready = whenReady ?? IgnoreResult;
            bool same = displayedId == hero.id && player != null;
            var slot=binding;
            var work=slot.BindAsync(hero.id, async owner =>
            {
                try
                {
                    var lease = prepared;
                    if (lease == null) lease = await art.AcquireSkeletonAsync(hero.id, CharacterSkeletonUse.Portrait, owner);
                    else
                    {
                        owner.Add(lease.Dispose);
                        prepared = null;
                    }
                    lease.BeforeRelease(() => { if (slot.IsCurrent(owner)) slot.Clear(); });
                    owner.Token.ThrowIfCancellationRequested();
                    displayedId = hero.id;
                    return lease.Value;
                }
                catch when (!owner.Token.IsCancellationRequested)
                {
                    ready?.Invoke(false);
                    throw;
                }
            });
            prepared?.Dispose();
            if (same) whenReady?.Invoke(RenderVisible(true));
            return work;
        }


        static void IgnoreResult(bool _) { }

        public void ShowWithFallback(HomeHeroArt.Hero hero, HeroArtImages images, Image image) =>
            _ = ShowWithFallbackAsync(hero, images, image);

        internal Task ShowWithFallbackAsync(HomeHeroArt.Hero hero, HeroArtImages images, Image image)
        {
            if (fallbackImage != image || fallbackId != hero?.id)
            {
                ReleaseFallback();
                images.Clear(image);
                image.sprite = null;
                image.enabled = false;
            }
            fallbackImage = image;
            fallbackImages = images;
            fallbackId = hero?.id;
            return ShowAsync(hero, rendered =>
            {
                if (!image || hero == null) return;
                if (rendered)
                {
                    images.Clear(image);
                    if (slideDirection != 0 && slideElapsed < 0f)
                    {
                        slideElapsed = 0f;
                        lastFrame = Time.frameCount;
                        MoveSlide(0f);
                    }
                }
                else
                {
                    EndSlide();
                    images.Sprite(image,hero.id,CharacterSpriteUse.Detail);
                }
            });
        }

        // Only the compact hero page asks for a slide. Save the previous rendered
        // frame, never an extra skeleton, camera or art lease. The old pixels stay
        // in place while the next hero loads, including fast taps during a read.
        private RawImage previousFrame;
        private RenderTexture retiredTarget;
        private Material retiredMaterial;
        private Vector2 slideOrigin;
        private int slideDirection;
        private float slideElapsed;
        private const float SlideSeconds = .25f;

        internal void BeginRosterSlide(int direction)
        {
            if (!equipment || !output || direction == 0) return;
            if (slideDirection != 0 && slideElapsed <= 0f)
            {
                // A second tap arrived before the first choice was visible.
                // Keep the original frame instead of flashing the skipped choice.
                slideDirection = direction;
                slideElapsed = -1f;
                return;
            }
            if (!target || !output.isActiveAndEnabled)
            {
                if (slideDirection != 0) slideDirection = direction;
                return;
            }
            EndSlide();
            if (!previousFrame)
            {
                previousFrame = Object.Instantiate(output, output.transform.parent, false);
                previousFrame.name = NodeLabel.Format("Roster prior frame");
                previousFrame.transform.SetSiblingIndex(output.transform.GetSiblingIndex());
                previousFrame.raycastTarget = false;
            }
            slideOrigin = output.rectTransform.anchoredPosition;
            slideDirection = direction;
            slideElapsed = -1f;
            previousFrame.rectTransform.anchoredPosition = slideOrigin;
            previousFrame.canvasRenderer.SetAlpha(1f);
            previousFrame.material = output.material;
            previousFrame.texture = target;
            previousFrame.enabled = true;
        }

        private void MoveSlide(float progress)
        {
            if (progress >= 1f) { EndSlide(); return; }
            // 02-15-36, 129.27–129.76. The new actor travels diagonally up
            // over the receding one. Mirror the horizontal motion for a prior row.
            float height = output.rectTransform.rect.height;
            float fade = Mathf.SmoothStep(0f, 1f, progress);
            var entry = new Vector2(-.15f * slideDirection, -.20f) * height;
            var exit = new Vector2(.18f * slideDirection, -.15f) * height;
            output.rectTransform.anchoredPosition = slideOrigin + entry * (1f - progress);
            previousFrame.rectTransform.anchoredPosition = slideOrigin + exit * progress;
            output.canvasRenderer.SetAlpha(fade);
            previousFrame.canvasRenderer.SetAlpha(1f - fade);
        }

        private void EndSlide()
        {
            if (slideDirection == 0) return;
            slideDirection = 0;
            if (output)
            {
                output.rectTransform.anchoredPosition = slideOrigin;
                output.canvasRenderer.SetAlpha(1f);
            }
            if (previousFrame)
            {
                previousFrame.enabled = false;
                previousFrame.texture = null;
                previousFrame.material = null;
            }
            if (retiredTarget) { retiredTarget.Release(); DestroyOwned(retiredTarget); retiredTarget = null; }
            if (retiredMaterial) { DestroyOwned(retiredMaterial); retiredMaterial = null; }
        }

        private void ReleaseFallback()
        {
            if (fallbackImage) fallbackImages?.Clear(fallbackImage);
            fallbackImage = null;
            fallbackImages = null;
            fallbackId = null;
        }

        public bool ShowSource(SkeletonPlayerSource next)=>ShowSource(next,null);

        public bool ShowSource(SkeletonPlayerSource next,string skin)
        {
            if (ReferenceEquals(next, source) && player != null && sourceSkin==skin)
                return RenderVisible(true);
            Clear();
            if (next == null || !output) return false;
            try
            {
                var skeleton = next;
                var shader = authoredMaterial ? authoredMaterial.shader : Resources.Load<Shader>(global::AstralOath.Client.Common.SourceAssetKey.LabelFor("AstralOathArenaDraftPortrait"));
                if (!shader) return false;
                stage = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Inventory hero portrait")) { layer = Layer, hideFlags = HideFlags.HideAndDontSave };
                // Returning can construct this UI while the old additive battle is still active.
                var uiScene=output.gameObject.scene;
                if(!uiScene.IsValid()||!uiScene.isLoaded)throw new InvalidOperationException("Portrait UI has no loaded owner scene.");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(stage,uiScene);
                stage.transform.position = new Vector3(24000 + positionOffset, 16000, 0);
                player = new SkeletonPlayerFactory().Create(skeleton, stage.transform);
                if (!string.IsNullOrEmpty(skin) && player.Skins.Contains(skin)) player.SetSkin(skin);
                else if (player.Skins.Contains("normal")) player.SetSkin("normal");
                if (player.Animations.Any(item => item.Name == "idle")) player.Play("idle", true);
                else if (player.Animations.Any(item => item.Name == "b_idle")) player.Play("b_idle", true);
                var mesh = player.Root.GetComponent<MeshFilter>().sharedMesh;
                if (!mesh || mesh.vertexCount == 0) { Clear(); return false; }

                camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Portrait camera"), typeof(Camera)).GetComponent<Camera>();
                camera.transform.SetParent(stage.transform, false);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.cullingMask = 1 << Layer;
                camera.orthographic = true;
                camera.nearClipPlane = .1f;
                camera.farClipPlane = 20f;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.depth = -100f;
                if (equipment)
                {
                    // Equipment display: 720 design pixels cover 900 source pixels
                    // (.01 world units each). The model origin is 20 design pixels
                    // to the right of page centre at the bottom of the composition.
                    camera.orthographicSize = 4.5f;
                    camera.transform.localPosition = new Vector3(-.25f, 4.5f, -10f);
                }
                else
                {
                    var bounds = mesh.bounds;
                    var center = bounds.center;
                    camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) * framing;
                    if (fitFullBody)
                    {
                        // Frame the selected skin's posed mesh, including weapons. A narrow
                        // inspection surface needs more vertical room for the same width.
                        var rect = output.rectTransform.rect;
                        float aspect = matchSurfaceAspect && rect.width > 0 && rect.height > 0 ? rect.width / rect.height : 1f;
                        camera.orthographicSize = Mathf.Max(bounds.extents.x / aspect, bounds.extents.y) * framing;
                    }
                    else if (headFocus > 0f && player.TryGetBoneSkeletonPosition("ui_face", out var face) && face.y > 0f)
                    {
                        // Summon crops around the character's authored face point.
                        camera.orthographicSize = face.y * .5f * framing;
                        center.x = face.x;
                        center.y = face.y - camera.orthographicSize * (1f - 2f * headFocus);
                    }
                    camera.transform.localPosition = new Vector3(center.x, center.y, -10f);
                }
                ApplyStageFrame();
                camera.enabled = animated;
                if(growthCircle?.skeleton)
                {
                    circlePlayer=new HeroGrowthCirclePlayback(growthCircle,camera,stage.transform,promotionRingShader);
                    circlePlayer.SetSkillFraming(camera,skillFraming,imprintFraming);
                }
                EnsureTarget();
                if (!authoredMaterial) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                output.material = authoredMaterial ? authoredMaterial : material;
                source = next;
                sourceSkin=skin;
                return RenderVisible(true);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Unable to show owned hero portrait: " + error.GetType().Name);
                Clear();
                return false;
            }
        }

        public bool SetVisible(bool active)
        {
            if (!active) { EndSlide(); ready = null; displayedId = null; pendingStar = null; pendingLight = null; ReleaseFallback(); binding?.Clear(); }
            return RenderVisible(active);
        }

        private bool RenderVisible(bool active)
        {
            visible = active && player != null;
            if(!visible){SetImprintFlash(0);circlePlayer?.EndPromotionSweep();zoomElapsed=zoomSeconds;equipmentElapsed=equipmentSeconds;}
            if (stage) stage.SetActive(visible && output && output.gameObject.activeInHierarchy);
            if (output) output.enabled = visible;
            return visible;
        }

        public void Tick()
        {
            bool active = visible && output && output.isActiveAndEnabled;
            if (stage && stage.activeSelf != active) stage.SetActive(active);
            if (!active || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            if (slideDirection != 0 && slideElapsed >= 0f)
            {
                // Do not include the synchronous cost of a cold skeleton in the tween.
                slideElapsed += Mathf.Min(Time.unscaledDeltaTime, 1f / 24f);
                MoveSlide(slideElapsed / SlideSeconds);
            }
            zoomElapsed=Mathf.Min(zoomSeconds,zoomElapsed+Time.unscaledDeltaTime);
            equipmentElapsed=Mathf.Min(equipmentSeconds,equipmentElapsed+Time.unscaledDeltaTime);
            ApplyStageFrame();
            if (animated) EnsureTarget();
            player?.Tick(Time.unscaledDeltaTime);
            if (imprintFlash != null && player != null)
                imprintFlash.Apply(player, !player.IsPaused && player.CurrentAnimation != null && Time.unscaledDeltaTime > 0);
            circlePlayer?.Tick(Time.unscaledDeltaTime);
            promotionPlayer?.Tick(Time.unscaledDeltaTime);
        }

        // 角色和法阵共用输出贴图。只在刻印光效期间改当前角色网格的双色染色，
        // 每次 Spine 重新生成姿势后读取当帧原色；不修改骨架资源、透明度或法阵。
        private ImprintFlash imprintFlash;

        internal void SetImprintFlash(float strength)
        {
            if (strength > 0)
            {
                imprintFlash ??= new ImprintFlash();
                imprintFlash.Strength = Mathf.Clamp01(strength);
            }
            else
            {
                imprintFlash?.Restore();
                imprintFlash = null;
            }
        }

        private sealed class ImprintFlash
        {
            readonly List<Color> light = new(), lit = new();
            readonly List<Vector4> dark = new(), shade = new();
            Mesh current;
            public float Strength;

            public void Apply(ISkeletonPlayer actor, bool redrawn)
            {
                var mesh = actor.Root.GetComponent<MeshFilter>().sharedMesh;
                if (!mesh || mesh.vertexCount == 0) return;
                if (redrawn || mesh != current || mesh.vertexCount != light.Count)
                {
                    mesh.GetColors(light);
                    mesh.GetUVs(1, dark);
                    current = mesh;
                }
                if (light.Count != mesh.vertexCount || dark.Count != light.Count) return;
                lit.Clear();
                shade.Clear();
                for (int i = 0; i < light.Count; i++)
                {
                    var color = light[i];
                    lit.Add(Color.Lerp(color, new Color(1, 1, 1, color.a), Strength));
                    shade.Add(Vector4.Lerp(dark[i], new Vector4(1, 1, 1, dark[i].w), Strength));
                }
                mesh.SetColors(lit);
                mesh.SetUVs(1, shade);
            }

            public void Restore()
            {
                if (!current || current.vertexCount != light.Count || dark.Count != light.Count) return;
                current.SetColors(light);
                current.SetUVs(1, dark);
            }
        }

        public void ShowPromotionStar(HomeHeroArt.PromotionStar art,RawImage light)
        {
            pendingStar=art; pendingLight=light;
            ApplyPromotionStar();
        }

        private void ApplyPromotionStar()
        {
            if(!stage || !pendingLight || pendingStar==null)
            {
                promotionPlayer?.Dispose();
                promotionPlayer=null;
                return;
            }
            promotionPlayer??=new HeroPromotionStarPlayback(pendingStar,stage.transform,promotionRingShader,pendingLight,output.material);
        }

        // 无参数，返回 void。仅回放刻印法阵，避免再次触发石板入槽时的光效。
        internal void ReplayImprintSweep() => circlePlayer?.PlayImprintSweep();

        public void ReplayPromotionStar()
        {
            circlePlayer?.PlayPromotionSweep();
            promotionPlayer?.Replay();
        }

        private void EnsureTarget()
        {
            int size = renderSize;
            if (animated)
            {
                var display = UiRenderSurface.ScreenPixels(output);
                size = Mathf.Max(size, Mathf.Max(display.x, display.y));
            }
            size = Mathf.Clamp(size, 1, UiRenderSurface.MaxDimension);
            int width=size,height=size;
            if(matchSurfaceAspect)
            {
                var bounds=output.rectTransform.rect;
                if(bounds.width>0 && bounds.height>0)
                {
                    float aspect=bounds.width/bounds.height;
                    if(aspect>=1f)height=Mathf.Max(1,Mathf.RoundToInt(size/aspect));
                    else width=Mathf.Max(1,Mathf.RoundToInt(size*aspect));
                }
            }
            if (target && target.width == width && target.height == height) return;
            var previous = target;
            var replacement = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32) { name = "Owned hero portrait" };
            if (!replacement.Create())
            {
                DestroyOwned(replacement);
                throw new InvalidOperationException("Cannot allocate a hero portrait surface.");
            }
            camera.targetTexture = replacement;
            // Integer render-target dimensions can round the source aspect by a fraction of a pixel.
            // Project to the actual UI rectangle; its UVs will sample the nearest target density.
            var surfaceRect=output.rectTransform.rect;
            camera.aspect=matchSurfaceAspect && surfaceRect.height>0 ? surfaceRect.width/surfaceRect.height : width/(float)height;
            // A canvas resize can arrive after the scene camera has rendered. Draw the
            // source at the new density before publishing, rather than upscaling old pixels.
            try { camera.Render(); }
            catch
            {
                camera.targetTexture = previous;
                replacement.Release();
                DestroyOwned(replacement);
                throw;
            }
            target = replacement;
            output.texture = target;
            output.canvasRenderer.SetTexture(target);
            if (previous) { previous.Release(); DestroyOwned(previous); }
        }

        private void Clear()
        {
            RenderVisible(false);
            circlePlayer?.Dispose();
            circlePlayer=null;
            promotionPlayer?.Dispose();promotionPlayer=null;
            player?.Dispose();
            player = null;
            source = null;
            if (output)
            {
                output.material = authoredMaterial;
                output.texture = null;
            }
            if (camera) { camera.targetTexture = null; camera = null; }
            if (stage) { DestroyOwned(stage); stage = null; }
            if (target && slideDirection != 0 && previousFrame && previousFrame.texture == target)
            {
                retiredTarget = target; target = null;
                retiredMaterial = material; material = null;
            }
            if (target) { target.Release(); DestroyOwned(target); target = null; }
            if (material) { DestroyOwned(material); material = null; }
        }

        private static void DestroyOwned(Object instance)
        {
            if (!instance) return;
            if (Application.isPlaying) Object.Destroy(instance);
            else Object.DestroyImmediate(instance);
        }

        public void Dispose()
        {
            EndSlide();
            if (previousFrame) { DestroyOwned(previousFrame.gameObject); previousFrame = null; }
            ReleaseFallback(); binding?.Dispose(); binding=null; ready=null; Clear();
        }
    }
}
