using System;
using System.Collections.Generic;
using AstralOath.Client.Skeletons;
using AstralOath.Client.Summon;
using UnityEngine;

namespace AstralOath.Client.Home
{
    // Native uieff_char_promotion_star, drawn in front of the hero and behind the flower.
    internal sealed class HeroPromotionStarPlayback : IDisposable
    {
        readonly GameObject root;
        readonly List<ISkeletonPlayer> layers=new List<ISkeletonPlayer>();
        readonly SummonParticles particles;

        public HeroPromotionStarPlayback(HomeHeroArt.PromotionStar art,Transform parent,Shader emission)
        {
            root=new GameObject("uieff_char_promotion_star"){layer=parent.gameObject.layer};
            root.transform.SetParent(parent,false);
            try
            {
                var factory=new SkeletonPlayerFactory();
                foreach(var layer in art.layers)
                {
                    var node=new GameObject(layer.source){layer=root.layer};
                    node.transform.SetParent(root.transform,false);
                    node.transform.localScale=new Vector3(layer.xScale,Math.Abs(layer.xScale),1);
                    var source=new SkeletonPlayerSource(layer.skeleton.text,layer.atlas.text,
                        new Dictionary<string,Texture2D>{[layer.source+".sct"]=layer.page},true);
                    var spine=factory.Create(source,node.transform);
                    layers.Add(spine);
                    spine.Play("animation",true);
                    foreach(var renderer in node.GetComponentsInChildren<Renderer>(true))
                    {
                        renderer.gameObject.layer=root.layer;
                        renderer.sortingOrder=5+layers.Count;
                        HeroGrowthCirclePlayback.ConfigureLayers(renderer,true);
                        if(!emission)continue;
                        foreach(var material in renderer.sharedMaterials)
                        {
                            if(material.shader==emission || material.GetInt("_DstBlend")!=(int)UnityEngine.Rendering.BlendMode.One)continue;
                            var atlas=material.mainTexture;
                            material.shader=emission;
                            material.mainTexture=atlas;
                            material.SetFloat("_Exposure",2.25f);
                        }
                    }
                }
                particles=new SummonParticles(art.particles,new Dictionary<string,Texture2D>{["particle/fire.sct"]=art.fire},
                    root.transform,Vector2.zero,.01f,12,false,true);
                particles.Play();
                foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    if(renderer.sortingOrder==12)HeroGrowthCirclePlayback.ConfigureLayers(renderer,false);
            }
            catch{Dispose();throw;}
        }

        public void Place(Vector3 center,float worldWidth)
        {
            root.transform.localPosition=center;
            // 170 original pixels for the golden five-point frame, authored at CFX scale 2.24.
            root.transform.localScale=Vector3.one*(worldWidth/(170*.01f*2.24f));
        }

        public void Replay()
        {
            foreach(var spine in layers)
            {
                spine.Play("animation",true);
                // The native center impact reaches its first white/gold peak at 1.30s.
                // The recording places this peak just after the player's confirmation.
                spine.Seek(1f);
            }
            particles.Play();
        }

        public void Tick(float delta)
        {
            foreach(var spine in layers)spine.Tick(delta);
            particles.Tick(delta);
        }

        public void Dispose()
        {
            particles?.Dispose();
            foreach(var layer in layers)layer.Dispose();
            if(root)UnityEngine.Object.Destroy(root);
        }
    }
}
