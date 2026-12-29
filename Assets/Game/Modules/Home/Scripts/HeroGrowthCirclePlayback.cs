using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Skeletons;
using AstralOath.Client.Summon;
using UnityEngine;
using UnityEngine.Rendering;

namespace AstralOath.Client.Home
{
    // The growth circle shares the hero portrait's camera, resolution and lifetime.
    internal sealed class HeroGrowthCirclePlayback : IDisposable
    {
        readonly GameObject root;
        readonly ISkeletonPlayer skeleton;
        readonly SummonParticles particles;
        readonly float intro;
        readonly Dictionary<Material,Shader> promotionMaterials=new Dictionary<Material,Shader>();
        readonly Shader ringShader;
        readonly float inversePortraitRadius;
        Vector3 previewCenter;
        readonly Vector3 previewScale;
        bool skillFraming, imprintFraming;
        double sweepStarted=-1;
        float elapsed;
        bool looping;

        public HeroGrowthCirclePlayback(HomeHeroArt.GrowthCircle art,Camera camera,Transform parent,Shader promotionRingShader)
        {
            ringShader=promotionRingShader;
            inversePortraitRadius=1f/camera.orthographicSize;
            root=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("hero_enchant_circle")){layer=parent.gameObject.layer};
            root.transform.SetParent(parent,false);
            Vector3 center=camera.transform.localPosition;
            root.transform.localPosition=new Vector3(center.x,center.y+camera.orthographicSize*.035f,1);
            // The outer contour covers about four fifths of the portrait surface at 02:04.
            // The native attachment is wider than its packed atlas region.
            root.transform.localScale=Vector3.one*(camera.orthographicSize/9.75f);
            previewCenter=root.transform.localPosition;
            previewScale=root.transform.localScale;
            var native=new SkeletonPlayerSource(art.skeleton.text,art.atlas.text,new Dictionary<string,Texture2D>{
                ["hero_enchant_circle.sct"]=art.page},true,.01f);
            var spine=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Original magic circle")){layer=root.layer};
            spine.transform.SetParent(root.transform,false);
            spine.transform.localScale=Vector3.one*1.48f;
            try
            {
                skeleton=new SkeletonPlayerFactory().Create(native,spine.transform);
                foreach(var renderer in spine.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.gameObject.layer=root.layer;
                    renderer.sortingOrder=-4;
                    ConfigureLayers(renderer,true);
                }
                intro=skeleton.Animations.First(a=>a.Name=="intro").Duration;
                skeleton.Play("intro",false);
                particles=new SummonParticles(art.particles,new Dictionary<string,Texture2D>{
                    ["particle/pati_01.sct"]=art.particleTexture},root.transform,Vector2.zero,.01f,-3,false,true);
                particles.Play();
                foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    if(renderer.sortingOrder==-3) ConfigureLayers(renderer,false);
                Tick(0f);
            }
            catch{Dispose();throw;}
        }

        internal static void ConfigureLayers(Renderer renderer,bool spine)
        {
            foreach(var layer in renderer.sharedMaterials)
            {
                if(spine && QualitySettings.activeColorSpace==ColorSpace.Linear)
                    layer.SetFloat("_SrgbVertexTint",1);
                if(layer.GetInt("_DstBlend")!=(int)BlendMode.One) continue;
                // Additive light carries RGB only. Accumulating its source alpha on a
                // portrait target would give soft glows an opaque rectangular backdrop.
                layer.SetInt("_SrcAlphaBlend",(int)BlendMode.Zero);
                layer.SetInt("_DstAlphaBlend",(int)BlendMode.One);
                layer.SetFloat("_PmaSrgb",0);
            }
        }

        // On the skill page the outer orbit centres on (819, 654) at radius
        // 551 in a 2348x1320 capture. It does not follow the portrait offset.
        // camera 是立绘相机，skill 与 imprint 分别表示技能和刻印取景。按相机高度校准法阵并支持回切，无返回值。
        public void SetSkillFraming(Camera camera,bool skill,bool imprint)
        {
            if(!skill && !skillFraming && !imprint && !imprintFraming)return;
            skillFraming=skill;
            imprintFraming=imprint;
            var centre=camera.transform.localPosition;
            float radius=camera.orthographicSize;
            if(imprint)
            {
                root.transform.localPosition=new Vector3(centre.x,centre.y+radius*.146f,1);
                root.transform.localScale=previewScale*1.066f;
            }
            else if(skill)
            {
                root.transform.localPosition=new Vector3(centre.x-radius*.016f,centre.y+radius*.015f,1);
                root.transform.localScale=previewScale*1.161f;
            }
            else
            {
                previewCenter=new Vector3(centre.x,centre.y+radius*.035f,1);
                root.transform.localPosition=previewCenter;
                root.transform.localScale=previewScale;
            }
        }

        // 无参数，返回 void。刻印使用法阵自身的 0.83 秒展开及淡出，结束后接回待机。
        // 升星会额外保持高亮并放大法阵，两种演出分开计时。
        internal void PlayImprintSweep()
        {
            EndPromotionSweep();
            elapsed = 0;
            looping = false;
            skeleton.Play("intro", false);
        }

        public void PlayPromotionSweep()
        {
            // In the recording the engraved seal expands while the dotted
            // orbit contracts. Only intro animates these two source bones in
            // opposite directions (circle1 at .433s, circle2 at .500s).
            skeleton.Play("intro",false);
            if(ringShader)
            {
                foreach(var layer in skeleton.Root.GetComponent<MeshRenderer>().sharedMaterials.Distinct())
                {
                    if(promotionMaterials.ContainsKey(layer))continue;
                    bool additive=layer.GetInt("_DstBlend")==(int)BlendMode.One;
                    var atlas=layer.mainTexture;
                    promotionMaterials.Add(layer,layer.shader);
                    layer.shader=ringShader;
                    layer.mainTexture=atlas;
                    layer.SetFloat("_CircleAtlas",1);
                    layer.SetFloat("_NormalLayer",additive?0:1);
                    layer.SetInt("_DstBlend",(int)(additive?BlendMode.One:BlendMode.OneMinusSrcAlpha));
                    layer.SetInt("_SrcAlphaBlend",(int)(additive?BlendMode.Zero:BlendMode.One));
                    layer.SetInt("_DstAlphaBlend",(int)(additive?BlendMode.One:BlendMode.OneMinusSrcAlpha));
                }
            }
            sweepStarted=Time.realtimeSinceStartupAsDouble;
            ApplyPromotionFraming(0);
        }

        public void Tick(float delta)
        {
            particles.Tick(delta);
            if(sweepStarted>=0)
            {
                float age=(float)(Time.realtimeSinceStartupAsDouble-sweepStarted);
                // Keep both engraved contours at their intersection while
                // the independently animated offering and particles continue.
                // Align both contours to the measured sound-relative video phase
                // by one 30 Hz authored step; leave their source tracks unchanged.
                float pose=Mathf.Min(Mathf.Max(0,age-1f/30f),.47f);
                skeleton.Tick(Mathf.Max(0,pose-skeleton.Time));
                ApplyPromotionFraming(age);
                if(age>=1.75f)EndPromotionSweep();
                return;
            }
            elapsed+=delta;
            if(!looping && elapsed>=intro)
            {
                looping=true;
                skeleton.Play("loop",true);
                skeleton.Tick(elapsed-intro);
            }
            else skeleton.Tick(delta);
        }

        void ApplyPromotionFraming(float age)
        {
            // At full size the source plate is 646 px wide at scale 1.2.
            // The 02:43.25 drawing measures 474 px on the 1232 x 600 frame.
            const float scale=1.164f;
            root.transform.localScale=previewScale*scale;
            root.transform.localPosition=previewCenter+new Vector3(.026f,-.020f,0)/inversePortraitRadius;
            float peak=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.36f,age));
            // Convert the original moving circle1 bone and its 646px
            // attachment to the portrait camera's normalized radius.
            float plateRadius=skeleton.TryGetBonePose("circle1",out var bone)
                ? Math.Abs(bone.LocalScale.x)*(323f*.01f*1.03f*1.48f/9.75f) : .65f;
            foreach(var ring in promotionMaterials.Keys)
            {
                ring.SetFloat("_SweepCenterX",root.transform.position.x);
                ring.SetFloat("_SweepCenterY",root.transform.position.y);
                ring.SetFloat("_SweepInvRadius",inversePortraitRadius/scale);
                ring.SetFloat("_PlateRadius",plateRadius);
                ring.SetFloat("_WhitePeak",peak);
            }
        }

        public void EndPromotionSweep()
        {
            if(sweepStarted<0)return;
            sweepStarted=-1;
            root.transform.localScale=previewScale;
            root.transform.localPosition=previewCenter;
            foreach(var entry in promotionMaterials)entry.Key.shader=entry.Value;
            promotionMaterials.Clear();
            looping=true;
            skeleton.Play("loop",true);
        }

        public void Dispose()
        {
            particles?.Dispose();skeleton?.Dispose();
            if(root)UnityEngine.Object.Destroy(root);
        }
    }
}
