using System;
using System.Collections.Generic;
using AstralOath.Client.Skeletons;
using AstralOath.Client.Summon;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    // Native uieff_char_promotion_star. The common offering owns its foreground surface.
    internal sealed class HeroPromotionStarPlayback : IDisposable
    {
        readonly GameObject root;
        readonly List<ISkeletonPlayer> layers=new List<ISkeletonPlayer>();
        readonly SummonParticles particles;
        readonly RawImage surface;
        readonly Camera camera;
        RenderTexture target;
        double replayedAt=-1;

        public HeroPromotionStarPlayback(HomeHeroArt.PromotionStar art,Transform parent,Shader emission,RawImage surface,Material composite)
        {
            this.surface=surface;
            root=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("uieff_char_promotion_star")){layer=parent.gameObject.layer};
            root.transform.SetParent(parent,false);
            // The portrait camera and the source-light camera share the stage
            // lifetime and layer; separate their small orthographic view volumes.
            root.transform.localPosition=new Vector3(256,0,0);
            try
            {
                camera=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Offering light camera"),typeof(Camera)).GetComponent<Camera>();
                camera.transform.SetParent(root.transform,false);
                camera.transform.localPosition=new Vector3(0,0,-10);
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=Color.clear;
                camera.orthographic=true;
                // Its square covers 600 Cocos units. The source CFX's 2.24x
                // geometry registers its bright star against the 170-unit frame.
                camera.orthographicSize=300f*.01f*2.24f;
                camera.cullingMask=1<<root.layer;
                camera.allowHDR=camera.allowMSAA=false;
                camera.nearClipPlane=.1f;
                camera.farClipPlane=20;
                camera.depth=-101;
                camera.enabled=false;
                surface.material=composite;
                var factory=new SkeletonPlayerFactory();
                foreach(var layer in art.layers)
                {
                    var node=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(layer.source)){layer=root.layer};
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

        void UpdateSurface()
        {
            var pixels=UiRenderSurface.ScreenPixels(surface);
            if(pixels.x<1 || pixels.y<1)return;
            int size=Mathf.Clamp(Mathf.Max(pixels.x,pixels.y),256,UiRenderSurface.MaxDimension);
            if(target && target.width==size)return;
            var next=new RenderTexture(size,size,16,RenderTextureFormat.ARGB32){name="Offering light"};
            if(!next.Create()){UnityEngine.Object.Destroy(next);return;}
            var previous=target;
            target=next;
            camera.targetTexture=next;
            camera.aspect=1;
            camera.enabled=true;
            camera.Render();
            surface.texture=next;
            surface.enabled=true;
            if(previous){previous.Release();UnityEngine.Object.Destroy(previous);}
        }

        public void Replay()
        {
            replayedAt=Time.realtimeSinceStartupAsDouble;
            // Native centre keyframes peak at 1.30–1.33s. The first visible flare
            // peaks 0.08–0.13s after the cue, then recedes while the seal expands.
            const int warmFrames=36;
            const float step=1f/30f;
            foreach(var spine in layers)
            {
                spine.Play("animation",true);
                spine.Seek(warmFrames*step);
            }
            particles.Play();
            // Keep the fire emitter on the same clock without skipping gravity integration.
            for(int frame=0;frame<warmFrames;frame++)particles.Tick(step);
        }

        public void Tick(float delta)
        {
            if(replayedAt>=0)
            {
                delta=Mathf.Min(delta,(float)(Time.realtimeSinceStartupAsDouble-replayedAt));
                replayedAt=-1;
            }
            foreach(var spine in layers)spine.Tick(delta);
            particles.Tick(delta);
            UpdateSurface();
        }

        public void Dispose()
        {
            particles?.Dispose();
            foreach(var layer in layers)layer.Dispose();
            if(surface){surface.enabled=false;surface.material=null;surface.texture=null;}
            if(camera){camera.enabled=false;camera.targetTexture=null;}
            if(target){target.Release();UnityEngine.Object.Destroy(target);}
            if(root)UnityEngine.Object.Destroy(root);
        }
    }
}
