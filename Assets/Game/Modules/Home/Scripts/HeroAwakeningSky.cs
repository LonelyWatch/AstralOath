using System;
using System.Collections.Generic;
using AstralOath.Client.Summon;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Home
{
    internal sealed class HeroAwakeningSky : IDisposable
    {
        readonly RawImage surface;
        readonly RenderTexture texture;
        readonly GameObject stage;
        readonly Camera camera;
        readonly SummonParticles stars;
        int lastFrame = -1;

        public HeroAwakeningSky(RawImage surface,TextAsset emitters,Texture2D sparkle,Texture2D glow)
        {
            this.surface=surface;
            stage=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Awakening sky")){layer=30,hideFlags=HideFlags.HideAndDontSave};
            stage.transform.position=new Vector3(72000,16000,0);
            camera=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Awakening sky camera")).AddComponent<Camera>();
            camera.transform.SetParent(stage.transform,false);
            camera.transform.localPosition=new Vector3(0,0,-10);
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color32(4,6,22,255);
            camera.cullingMask=1<<stage.layer;
            camera.orthographic=true;
            camera.orthographicSize=4.8f;
            camera.nearClipPlane=.1f;
            camera.farClipPlane=20;
            camera.allowHDR=false;
            camera.allowMSAA=false;
            texture=new RenderTexture(1280,640,0){name="Awakening starfield"};
            try
            {
                texture.Create();
                camera.targetTexture=texture;
                stars=new SummonParticles(emitters,new Dictionary<string,Texture2D>{
                    ["particle/zodiac_star1.sct"]=sparkle,["particle/pati_01.sct"]=glow},stage.transform,Vector2.zero,.01f,0,false,true);
                stars.Play();
                // Entry settles on an already populated sky in the reference. The source
                // emitters have 0.6–0.8 second startup delays and long stellar lifetimes.
                for(int i=0;i<90;i++)stars.Tick(1f/30f);
                surface.texture=texture;
            }
            catch { Dispose();throw; }
        }

        public void Tick(bool visible)
        {
            if(stage.activeSelf!=visible)stage.SetActive(visible);
            if(!visible || Time.frameCount==lastFrame)return;
            lastFrame=Time.frameCount;
            var rect=surface.rectTransform.rect;
            if(rect.height>0)camera.aspect=rect.width/rect.height;
            stars.Tick(Time.unscaledDeltaTime);
        }

        public void Dispose()
        {
            stars?.Dispose();
            if(camera)camera.targetTexture=null;
            if(surface)surface.texture=null;
            if(texture){texture.Release();Object.Destroy(texture);}
            if(stage)Object.Destroy(stage);
        }
    }
}
