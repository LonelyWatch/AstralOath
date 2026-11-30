using System;
using System.Collections.Generic;
using System.Linq;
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
        private readonly bool animated;
        private readonly bool matchSurfaceAspect;
        private readonly bool equipment;
        private readonly HeroPortraitSources sources;
        private readonly float framing, headFocus;
        private readonly HomeHeroArt.GrowthCircle growthCircle;
        private readonly Shader promotionRingShader;
        private HeroGrowthCirclePlayback circlePlayer;
        private HeroPromotionStarPlayback promotionPlayer;
        private RectTransform promotionAnchor;
        private GameObject stage;
        private Camera camera;
        private RenderTexture target;
        private Material material;
        private Mesh litActor;
        private readonly List<Vector3> actorVertices=new List<Vector3>();
        private readonly List<Color> actorColors=new List<Color>();
        private ISkeletonPlayer player;
        private HomeHeroArt.Hero source;
        private bool visible;
        private int lastFrame = -1;

        public HeroRosterPortrait(RawImage equipmentPortrait, HeroPortraitSources sources = null)
            : this(equipmentPortrait, 768) { equipment = true; this.sources = sources; }

        public HeroRosterPortrait(RawImage output, int renderSize, bool animated = true,
            int positionOffset = 0, float framing = 1.07f, float headFocus = 0f, HomeHeroArt.GrowthCircle growthCircle=null,
            bool matchSurfaceAspect=false)
            : this(output,renderSize,animated,positionOffset,framing,headFocus,growthCircle,matchSurfaceAspect,null) { }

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

        public bool Show(HomeHeroArt.Hero next)
        {
            if (ReferenceEquals(next, source) && player != null)
                return SetVisible(true);
            Clear();
            if (next == null || !next.skeleton || !next.atlas || !next.page || !output)
                return false;
            try
            {
                var skeleton = sources == null ? HeroPortraitSources.Create(next) : sources.Get(next);
                if (skeleton == null) return false;
                var shader = authoredMaterial ? authoredMaterial.shader : Resources.Load<Shader>("AstralOathArenaDraftPortrait");
                if (!shader) return false;
                stage = new GameObject("Inventory hero portrait") { layer = Layer, hideFlags = HideFlags.HideAndDontSave };
                stage.transform.position = new Vector3(24000 + positionOffset, 16000, 0);
                player = new SkeletonPlayerFactory().Create(skeleton, stage.transform);
                if (player.Skins.Contains("normal")) player.SetSkin("normal");
                if (player.Animations.Any(item => item.Name == "idle")) player.Play("idle", true);
                var mesh = player.Root.GetComponent<MeshFilter>().sharedMesh;
                if (!mesh || mesh.vertexCount == 0) { Clear(); return false; }

                camera = new GameObject("Portrait camera", typeof(Camera)).GetComponent<Camera>();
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
                    if (headFocus > 0f && player.TryGetBoneSkeletonPosition("ui_face", out var face) && face.y > 0f)
                    {
                        // Summon crops around the character's authored face point.
                        camera.orthographicSize = face.y * .5f * framing;
                        center.x = face.x;
                        center.y = face.y - camera.orthographicSize * (1f - 2f * headFocus);
                    }
                    camera.transform.localPosition = new Vector3(center.x, center.y, -10f);
                }
                camera.enabled = animated;
                if(growthCircle?.skeleton)
                {
                    litActor=mesh;
                    circlePlayer=new HeroGrowthCirclePlayback(growthCircle,camera,stage.transform,promotionRingShader);
                    ShadeGrowthActor();
                }
                EnsureTarget();
                if (!authoredMaterial) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                output.material = authoredMaterial ? authoredMaterial : material;
                source = next;
                return SetVisible(true);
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
            visible = active && player != null;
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
            if (animated) EnsureTarget();
            player?.Tick(Time.unscaledDeltaTime);
            if(player!=null && !player.IsPaused && player.CurrentAnimation!=null && Time.unscaledDeltaTime>0)ShadeGrowthActor();
            circlePlayer?.Tick(Time.unscaledDeltaTime);
            if(promotionPlayer!=null && promotionAnchor)PlacePromotionStar();
            promotionPlayer?.Tick(Time.unscaledDeltaTime);
        }

        void ShadeGrowthActor()
        {
            if(!litActor || !camera)return;
            // The flower, experience rail and gold frame are composited over a
            // shadowed waist. Apply the vertical falloff only to the hero mesh.
            litActor.GetVertices(actorVertices);
            litActor.GetColors(actorColors);
            for(int i=0;i<actorColors.Count;i++)
            {
                float y=.5f+(actorVertices[i].y-camera.transform.localPosition.y)/(2*camera.orthographicSize);
                float brightness=Mathf.Lerp(.11f,1f,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.48f,.77f,y)));
                var color=actorColors[i];
                actorColors[i]=new Color(color.r*brightness,color.g*brightness,color.b*brightness,color.a);
            }
            litActor.SetColors(actorColors);
        }

        public void ShowPromotionStar(HomeHeroArt.PromotionStar art,RectTransform flower)
        {
            if(!stage || !flower || art==null)
            {
                promotionPlayer?.Dispose();
                promotionPlayer=null;
                promotionAnchor=null;
                return;
            }
            promotionAnchor=flower;
            promotionPlayer??=new HeroPromotionStarPlayback(art,stage.transform,promotionRingShader);
            PlacePromotionStar();
        }

        void PlacePromotionStar()
        {
            var surface=output.rectTransform;
            if(surface.rect.width<=0 || surface.rect.height<=0)return;
            var flower=promotionAnchor;
            var center=surface.InverseTransformPoint(flower.TransformPoint(flower.rect.center));
            var right=surface.InverseTransformPoint(flower.TransformPoint(flower.rect.center+Vector2.right*flower.rect.width*.5f));
            float diameter=2*camera.orthographicSize;
            var uv=Rect.PointToNormalized(surface.rect,center);
            float width=diameter*camera.aspect;
            var point=camera.transform.localPosition+new Vector3((uv.x-.5f)*width,(uv.y-.5f)*diameter,9.85f);
            promotionPlayer.Place(point,(right.x-center.x)*2/surface.rect.width*width*1.44f);
        }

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
                Object.Destroy(replacement);
                throw new InvalidOperationException("Cannot allocate a hero portrait surface.");
            }
            camera.targetTexture = replacement;
            camera.aspect=width/(float)height;
            // A canvas resize can arrive after the scene camera has rendered. Draw the
            // source at the new density before publishing, rather than upscaling old pixels.
            try { camera.Render(); }
            catch
            {
                camera.targetTexture = previous;
                replacement.Release();
                Object.Destroy(replacement);
                throw;
            }
            target = replacement;
            output.texture = target;
            output.canvasRenderer.SetTexture(target);
            if (previous) { previous.Release(); Object.Destroy(previous); }
        }

        private void Clear()
        {
            SetVisible(false);
            circlePlayer?.Dispose();
            circlePlayer=null;
            litActor=null;
            promotionPlayer?.Dispose();promotionPlayer=null;promotionAnchor=null;
            player?.Dispose();
            player = null;
            source = null;
            if (output)
            {
                output.material = authoredMaterial;
                output.texture = null;
            }
            if (camera) { camera.targetTexture = null; camera = null; }
            if (stage) { Object.Destroy(stage); stage = null; }
            if (target) { target.Release(); Object.Destroy(target); target = null; }
            if (material) { Object.Destroy(material); material = null; }
        }

        public void Dispose() => Clear();
    }
}
