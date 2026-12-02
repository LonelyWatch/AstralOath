#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ResultBannerPixels
    {
        const int Width=256,Height=410;
        [Serializable] sealed class Metrics
        {
            public string shader,colorSpace;
            public int originalBand17,originalBand58,actualBand17,actualBand58,maxRuleError;
            public float meanRuleError;
        }
        [Serializable] sealed class FractionMetrics
        {
            public string material,reference="Original gamma-premultiplied texels, then bilinear filtering over black";
            public int maxError,worstX,worstY;
            public float meanError;
        }

        [UnityTest]
        public IEnumerator FractionalScaleMatchesGammaPremultipliedSourceFiltering()
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)Assert.Ignore("Requires actual GPU rendering.");
            const int width=32,height=1200;const float scale=5f/3f,plateHeight=580*scale,border=30*scale;
            const float plateBottom=height*.5f-scale-plateHeight*.5f;
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/RewardNotice.prefab");
            var production=prefab.GetComponent<BindingMap>().Require<Image>("banner");
            var root=new GameObject("FractionalBanner",typeof(RectTransform),typeof(Canvas));root.layer=31;
            var cameraObject=new GameObject("FractionalCamera",typeof(Camera));
            var rt=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=1};
            Texture2D input=null,actual=null,expected=null;var prior=RenderTexture.active;
            try
            {
                root.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
                ((RectTransform)root.transform).sizeDelta=new Vector2(width,height);
                var child=new GameObject("OriginalSourceSlice",typeof(RectTransform),typeof(Image));child.layer=31;
                var rect=(RectTransform)child.transform;rect.SetParent(root.transform,false);
                rect.sizeDelta=new Vector2(width,plateHeight);rect.anchoredPosition=new Vector2(0,-scale);
                var image=child.GetComponent<Image>();image.sprite=production.sprite;image.material=production.material;
                image.type=Image.Type.Sliced;image.pixelsPerUnitMultiplier=1/scale;image.color=Color.white;
                var camera=cameraObject.GetComponent<Camera>();camera.enabled=false;camera.orthographic=true;
                camera.orthographicSize=height*.5f;camera.aspect=width/(float)height;
                camera.transform.position=new Vector3(0,0,-10);camera.nearClipPlane=.1f;camera.farClipPlane=20;
                camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.cullingMask=1<<31;camera.targetTexture=rt;
                yield return null;Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=rt;
                actual=new Texture2D(width,height,TextureFormat.RGBA32,false);actual.ReadPixels(new Rect(0,0,width,height),0,0);actual.Apply();
                input=new Texture2D(2,2,TextureFormat.RGBA32,false);
                Assert.That(input.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath,"Game/Common/Res/RewardNotice/RewardBanner.png"))),Is.True);
                var source=input.GetPixels32();var pixels=actual.GetPixels32();var reference=new Color32[width*height];
                var metrics=new FractionMetrics{material=production.material.name};long total=0;int measured=0;
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                {
                    float local=y+.5f-plateBottom;Vector3 target=Vector3.zero;
                    if(local>=0&&local<=plateHeight)
                    {
                        float sy=local<border?local/scale:local>plateHeight-border?
                            Height-(plateHeight-local)/scale:30+(local-border)/(plateHeight-2*border)*(Height-60);
                        // Pixel-center UV and native cap geometry are independent of
                        // the shader; premultiply original gamma bytes before filtering.
                        target=PremultipliedBilinear(source,(x+.5f)/width*Width-.5f,sy-.5f)*255;
                    }
                    var desired=new Color32((byte)Mathf.RoundToInt(target.x),(byte)Mathf.RoundToInt(target.y),(byte)Mathf.RoundToInt(target.z),255);
                    reference[y*width+x]=desired;var observed=pixels[y*width+x];
                    int error=Math.Max(Math.Abs(observed.r-desired.r),Math.Max(Math.Abs(observed.g-desired.g),Math.Abs(observed.b-desired.b)));
                    if(x<3||x>=width-3)continue;
                    if(error>metrics.maxError){metrics.maxError=error;metrics.worstX=x;metrics.worstY=y;}
                    total+=error;measured++;
                }
                metrics.meanError=total/(float)measured;
                expected=new Texture2D(width,height,TextureFormat.RGBA32,false);expected.SetPixels32(reference);expected.Apply();
                string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../entry-filter-review/ResultBannerPixels"));Directory.CreateDirectory(folder);
                string tag=production.material.name;
                File.WriteAllBytes(Path.Combine(folder,"fractional-"+tag+".png"),actual.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(folder,"fractional-gamma-reference.png"),expected.EncodeToPNG());
                File.WriteAllText(Path.Combine(folder,"fractional-"+tag+".json"),JsonUtility.ToJson(metrics,true));
                Assert.That(metrics.maxError,Is.LessThanOrEqualTo(2),"Fractional caps must filter original gamma-premultiplied texels before composing the faint rules.");
            }
            finally
            {
                RenderTexture.active=prior;
                foreach(var item in new Object[]{root,cameraObject,rt,input,actual,expected})if(item)Object.DestroyImmediate(item);
            }
        }

        static Vector3 PremultipliedBilinear(Color32[] pixels,float x,float y)
        {
            int left=Mathf.FloorToInt(x),bottom=Mathf.FloorToInt(y);float tx=x-left,ty=y-bottom;
            Vector3 Pixel(int px,int py)
            {
                var p=pixels[Mathf.Clamp(py,0,Height-1)*Width+Mathf.Clamp(px,0,Width-1)];
                return new Vector3(p.r/255f,p.g/255f,p.b/255f)*(p.a/255f);
            }
            return Vector3.Lerp(Vector3.Lerp(Pixel(left,bottom),Pixel(left+1,bottom),tx),
                Vector3.Lerp(Pixel(left,bottom+1),Pixel(left+1,bottom+1),tx),ty);
        }

        [UnityTest]
        public IEnumerator OriginalWhiteRulesKeepTheirFaintSourcePixelIntensity()
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)Assert.Ignore("Requires actual GPU rendering.");
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/RewardNotice.prefab");
            var sourceImage=prefab.GetComponent<BindingMap>().Require<Image>("banner");
            var root=new GameObject("BannerPixelProbe",typeof(RectTransform),typeof(Canvas));root.layer=31;
            var cameraObject=new GameObject("BannerPixelCamera",typeof(Camera));
            var rt=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=1};
            Texture2D source=null,actual=null,expected=null;
            var prior=RenderTexture.active;
            try
            {
                var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
                ((RectTransform)root.transform).sizeDelta=new Vector2(Width,Height);
                var imageObject=new GameObject("NativeAlphaBanner",typeof(RectTransform),typeof(Image));imageObject.layer=31;
                var rect=(RectTransform)imageObject.transform;rect.SetParent(root.transform,false);rect.sizeDelta=new Vector2(Width,Height);
                var image=imageObject.GetComponent<Image>();image.sprite=sourceImage.sprite;image.color=sourceImage.color;
                image.material=sourceImage.material;image.raycastTarget=false;
                // This native-resolution probe measures the real production material, without
                // reslicing UVs. Instance slice/geometry contracts are checked separately.
                image.type=Image.Type.Simple;image.useSpriteMesh=false;
                var camera=cameraObject.GetComponent<Camera>();camera.enabled=false;camera.orthographic=true;
                camera.orthographicSize=Height*.5f;camera.aspect=Width/(float)Height;
                camera.transform.position=new Vector3(0,0,-10);camera.nearClipPlane=.1f;camera.farClipPlane=20;
                camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.cullingMask=1<<31;camera.targetTexture=rt;
                yield return null;Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=rt;
                actual=new Texture2D(Width,Height,TextureFormat.RGBA32,false);actual.ReadPixels(new Rect(0,0,Width,Height),0,0);actual.Apply();
                source=new Texture2D(2,2,TextureFormat.RGBA32,false);
                Assert.That(source.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath,"Game/Common/Res/RewardNotice/RewardBanner.png"))),Is.True);
                var input=source.GetPixels32();var output=actual.GetPixels32();var reference=new Color32[input.Length];
                var metrics=new Metrics{shader=image.material.shader.name,colorSpace=QualitySettings.activeColorSpace.ToString(),originalBand17=17,originalBand58=58};
                long total=0;int measured=0;
                for(int i=0;i<input.Length;i++)
                {
                    var pixel=input[i];float a=pixel.a/255f;
                    reference[i]=new Color32((byte)Mathf.RoundToInt(pixel.r*a),(byte)Mathf.RoundToInt(pixel.g*a),(byte)Mathf.RoundToInt(pixel.b*a),255);
                    int y=i/Width;
                    // Ignore the outer texel and side filtering; the original 17/58-alpha
                    // white bands are measured directly against gamma-authored PNG values.
                    if(i%Width<10||i%Width>=Width-10||!(y>=Height-8&&y<=Height-2))continue;
                    int error=Math.Max(Math.Abs(output[i].r-reference[i].r),Math.Max(Math.Abs(output[i].g-reference[i].g),Math.Abs(output[i].b-reference[i].b)));
                    metrics.maxRuleError=Math.Max(metrics.maxRuleError,error);total+=error;measured++;
                }
                metrics.meanRuleError=total/(float)measured;
                metrics.actualBand17=output[(Height-1-1)*Width+Width/2].r;
                metrics.actualBand58=output[(Height-1-5)*Width+Width/2].r;
                expected=new Texture2D(Width,Height,TextureFormat.RGBA32,false);expected.SetPixels32(reference);expected.Apply();
                string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../entry-filter-review/ResultBannerPixels"));Directory.CreateDirectory(folder);
                string phase=image.material.shader.name=="AstralOath/UI/SourceOverlay"?"source":"legacy";
                File.WriteAllBytes(Path.Combine(folder,"pop-material-"+phase+".png"),actual.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(folder,"source-gamma-over-black.png"),expected.EncodeToPNG());
                File.WriteAllText(Path.Combine(folder,"rule-"+phase+"-metrics.json"),JsonUtility.ToJson(metrics,true));
                Assert.That(metrics.maxRuleError,Is.LessThanOrEqualTo(2),"Original faint 17/58-alpha rules must not turn into bright 73/131-level white bars.");
            }
            finally
            {
                RenderTexture.active=prior;
                foreach(var item in new Object[]{root,cameraObject,rt,source,actual,expected})if(item)Object.DestroyImmediate(item);
            }
        }
    }
}
#endif
