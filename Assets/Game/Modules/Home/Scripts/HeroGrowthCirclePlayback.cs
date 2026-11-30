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
        readonly List<Material> emissiveRings=new List<Material>();
        readonly Shader ringShader;
        readonly float inversePortraitRadius;
        float sweepTime=-1;
        float elapsed;
        bool looping;

        public HeroGrowthCirclePlayback(HomeHeroArt.GrowthCircle art,Camera camera,Transform parent,Shader promotionRingShader)
        {
            ringShader=promotionRingShader;
            inversePortraitRadius=1f/camera.orthographicSize;
            root=new GameObject("hero_enchant_circle"){layer=parent.gameObject.layer};
            root.transform.SetParent(parent,false);
            Vector3 center=camera.transform.localPosition;
            root.transform.localPosition=new Vector3(center.x,center.y+camera.orthographicSize*.035f,1);
            // The outer contour covers about four fifths of the portrait surface at 02:04.
            // The native attachment is wider than its packed atlas region.
            root.transform.localScale=Vector3.one*(camera.orthographicSize/9.75f);
            var native=new SkeletonPlayerSource(art.skeleton.text,art.atlas.text,new Dictionary<string,Texture2D>{
                ["hero_enchant_circle.sct"]=art.page},true,.01f);
            var spine=new GameObject("Original magic circle"){layer=root.layer};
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

        public void PlayPromotionSweep()
        {
            // The original loop scans the whole seal at 5.83s. Its four bright
            // ring slots meet at 6.37–6.57s (recording 02:43.25).
            looping=true;
            skeleton.Play("loop",true);
            skeleton.Seek(5.91f);
            if(ringShader && emissiveRings.Count==0)
            {
                foreach(var layer in skeleton.Root.GetComponent<MeshRenderer>().sharedMaterials.Distinct())
                {
                    if(layer.GetInt("_DstBlend")!=(int)BlendMode.One)continue;
                    var atlas=layer.mainTexture;
                    layer.shader=ringShader;
                    layer.mainTexture=atlas;
                    layer.SetFloat("_SweepCenterY",root.transform.position.y);
                    layer.SetFloat("_SweepInvRadius",inversePortraitRadius);
                    emissiveRings.Add(layer);
                }
            }
            sweepTime=0;
        }

        public void Tick(float delta)
        {
            elapsed+=delta;
            if(!looping && elapsed>=intro)
            {
                looping=true;
                skeleton.Play("loop",true);
                skeleton.Tick(elapsed-intro);
            }
            else skeleton.Tick(delta);
            particles.Tick(delta);
            if(sweepTime>=0)
            {
                sweepTime+=delta;
                float peak=Mathf.SmoothStep(0,1,Mathf.Clamp01((sweepTime-.12f)/.30f))*
                    (1-Mathf.SmoothStep(0,1,Mathf.Clamp01((sweepTime-.68f)/.38f)));
                foreach(var ring in emissiveRings)
                {
                    ring.SetFloat("_Exposure",1+3.1f*peak);
                    ring.SetFloat("_WhitePeak",.70f*peak);
                }
                if(sweepTime>=1.06f)sweepTime=-1;
            }
        }

        public void Dispose()
        {
            particles?.Dispose();skeleton?.Dispose();
            if(root)UnityEngine.Object.Destroy(root);
        }
    }
}
