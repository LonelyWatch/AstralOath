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
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SourceOverlayTests
    {
        const int Width=64, Height=128;
        const string MaterialPath="Assets/Game/Common/Res/Materials/SourceOverlay.mat";
        [Serializable] sealed class Metrics
        {
            public string sample, shader, colorSpace;
            public float meanError, legacyMeanError;
            public int maxError, legacyMaxError;
            public int[] opaqueSourceExpected, opaqueSourceActual;
        }

        [UnityTest] public IEnumerator NativeBlackFeetFadeOverWhiteKeepsTheGammaAuthored51() => Render("white",false,null);
        [UnityTest] public IEnumerator NativeBlackGradientOverBlueRecordsItsBoundedApproximation() => Render("blue",false,null);
        [UnityTest] public IEnumerator DarkSkillInkImprovesAgainstItsIndependentGammaComposite() => Render("blue",true,null);
        [UnityTest] public IEnumerator SourceOverlayRespectsRectMask2D() => Render("white",false,"rect");
        [UnityTest] public IEnumerator SourceOverlayRespectsStencilMask() => Render("white",false,"stencil");

        [UnityTest]
        public IEnumerator ReferencePanelPreservesDarkFillTranslucentRimsAndImageTint()
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) Assert.Ignore("Requires actual GPU pixels.");
            const string panelPath="Assets/Game/Common/Res/Materials/ReferencePanel.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(panelPath);
            var root=new GameObject("PanelProbe",typeof(RectTransform),typeof(Canvas));
            var cameraObject=new GameObject("PanelCamera",typeof(Camera));
            var target=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var strip=new Texture2D(6,1,TextureFormat.RGBA32,false,false){filterMode=FilterMode.Point};
            Sprite sprite=null;
            Texture2D actual=null;
            var prior=RenderTexture.active;
            try
            {
                // CashFrame fill and white border samples, followed by a tint swatch and a shadow.
                strip.SetPixels32(new[]{
                    new Color32(6,13,20,230),new Color32(21,63,115,230),
                    new Color32(255,255,255,34),new Color32(255,255,255,115),
                    new Color32(255,255,255,255),new Color32(0,0,0,128)});
                strip.Apply();
                sprite=Sprite.Create(strip,new Rect(0,0,6,1),Vector2.one*.5f);
                root.layer=31;
                root.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
                ((RectTransform)root.transform).sizeDelta=new Vector2(Width,Height);
                var white=Child(root.transform,"White",new Vector2(8,Height));
                white.anchoredPosition=new Vector2(20,0);
                white.gameObject.AddComponent<Image>();
                var frame=Child(root.transform,"Frame",new Vector2(48,64)).gameObject.AddComponent<Image>();
                var header=Child(root.transform,"Header",new Vector2(48,64)).gameObject.AddComponent<Image>();
                frame.rectTransform.anchoredPosition=new Vector2(0,32);
                header.rectTransform.anchoredPosition=new Vector2(0,-32);
                header.color=new Color32(144,194,255,59);
                frame.sprite=header.sprite=sprite;
                // Exercise the previous material too when reproducing before the panel asset is authored.
                frame.material=header.material=material ? material : AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
                var camera=ConfigureCamera(cameraObject,target);
                yield return null;
                Canvas.ForceUpdateCanvases();
                actual=Capture(camera,target);
                var pixels=actual.GetPixels32();
                // Reference display values over black, plus the last black shadow over white.
                Check(12,96,0,2,6);
                Check(20,96,6,46,95);
                Check(28,96,22,22,22);
                Check(36,96,107,107,107);
                Check(44,32,21,33,48);
                Check(52,96,120,120,120);
                Assert.That(material,Is.Not.Null);
                Assert.That(material.IsKeywordEnabled("REFERENCE_PANEL"),Is.True);

                void Check(int x,int y,byte r,byte g,byte b)
                {
                    var pixel=pixels[y*Width+x];
                    Assert.That(Difference(pixel,new Color32(r,g,b,255)),Is.LessThanOrEqualTo(2),
                        $"Panel ({x},{y}) expected ({r},{g},{b}), received {pixel}");
                }
            }
            finally
            {
                RenderTexture.active=prior;
                foreach(var item in new Object[]{root,cameraObject,sprite,strip,actual,target})
                    if(item)Object.DestroyImmediate(item);
            }
        }

        static Camera ConfigureCamera(GameObject cameraObject,RenderTexture target)
        {
            var camera=cameraObject.GetComponent<Camera>();camera.enabled=false;
            camera.orthographic=true;camera.orthographicSize=Height*.5f;camera.aspect=Width/(float)Height;
            camera.transform.position=new Vector3(0,0,-10);camera.nearClipPlane=.1f;camera.farClipPlane=20;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
            camera.cullingMask=1<<31;camera.targetTexture=target;
            return camera;
        }

        IEnumerator Render(string backgroundKind,bool ink,string clipping)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) Assert.Ignore("Requires actual GPU pixels.");
            Assert.That(QualitySettings.activeColorSpace,Is.EqualTo(ColorSpace.Linear),"This project uses Linear; Gamma fallback is a separate shader branch.");
            var root=new GameObject("SourceOverlayProbe",typeof(RectTransform),typeof(Canvas));
            var cameraObject=new GameObject("OverlayProbeCamera",typeof(Camera));
            var target=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=1,filterMode=FilterMode.Point};
            Texture2D source=null,background=null,actual=null,legacy=null,reference=null,maskTexture=null,maskGuide=null;
            Sprite sourceSprite=null,backgroundSprite=null,maskSprite=null;
            Material fallback=null;
            var prior=RenderTexture.active;
            try
            {
                root.layer=31;
                var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
                ((RectTransform)root.transform).sizeDelta=new Vector2(Width,Height);
                Color32 backgroundColor=backgroundKind=="white"?new Color32(255,255,255,255):new Color32(26,72,156,255);
                background=new Texture2D(1,1,TextureFormat.RGBA32,false,false);
                background.SetPixel(0,0,backgroundColor);background.Apply();
                backgroundSprite=Sprite.Create(background,new Rect(0,0,1,1),Vector2.one*.5f);
                var baseImage=Child(root.transform,"Background",new Vector2(Width,Height)).gameObject.AddComponent<Image>();
                baseImage.sprite=backgroundSprite;

                source=new Texture2D(20,113,TextureFormat.RGBA32,false,false);
                if(ink)
                {
                    var pixels=new Color32[20*113];
                    for(int y=0;y<113;y++)for(int x=0;x<20;x++)pixels[y*20+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(y/112f*255));
                    source.SetPixels32(pixels);source.Apply();
                }
                else
                    Assert.That(source.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath,"Game/Modules/Arena/Res/Textures/LobbyControls/GrowS.png"))),Is.True);
                source.filterMode=FilterMode.Point;source.wrapMode=TextureWrapMode.Clamp;
                sourceSprite=Sprite.Create(source,new Rect(0,0,20,113),Vector2.one*.5f,100);
                Transform parent=root.transform;
                if(clipping!=null)
                {
                    var mask=Child(root.transform,"Mask",new Vector2(12,70));parent=mask;
                    if(clipping=="rect")mask.gameObject.AddComponent<RectMask2D>();
                    else {mask.gameObject.AddComponent<Image>();mask.gameObject.AddComponent<Mask>().showMaskGraphic=false;}
                }
                var image=Child(parent,"OriginalGradient",new Vector2(20,113)).gameObject.AddComponent<Image>();
                image.rectTransform.anchoredPosition=new Vector2(0,-.5f);
                image.sprite=sourceSprite;image.useSpriteMesh=false;
                image.color=ink?new Color32(8,14,23,153):new Color32(255,255,255,204);
                image.raycastTarget=false;
                // Before implementation, render the real legacy pass rather than
                // failing only because the new asset does not yet exist.
                var material=AssetDatabase.LoadAssetAtPath<Material>(ink?
                    "Assets/Game/Common/Res/Materials/SourceSkillInk.mat":MaterialPath);
                if(!material)material=fallback=new Material(Shader.Find("UI/Default"));
                image.material=material;
                var camera=ConfigureCamera(cameraObject,target);
                yield return null;Canvas.ForceUpdateCanvases();
                actual=Capture(camera,target);
                image.material=null;
                yield return null;Canvas.ForceUpdateCanvases();
                legacy=Capture(camera,target);
                Color32[] maskPixels=null;
                if(clipping=="rect")
                {
                    // Measure UGUI's own zero-softness half-pixel edge independently
                    // of this shader. The former hard rectangle reference wrongly
                    // treated its 0.25 corner coverage as fully covered source ink.
                    maskTexture=new Texture2D(1,1,TextureFormat.RGBA32,false,false);
                    maskTexture.SetPixel(0,0,Color.black);maskTexture.Apply();
                    maskSprite=Sprite.Create(maskTexture,new Rect(0,0,1,1),Vector2.one*.5f);
                    image.sprite=maskSprite;image.color=Color.white;image.material=null;
                    yield return null;Canvas.ForceUpdateCanvases();maskGuide=Capture(camera,target);
                    maskPixels=maskGuide.GetPixels32();
                    image.sprite=sourceSprite;image.color=ink?new Color32(8,14,23,153):new Color32(255,255,255,204);
                }
                var sourcePixels=source.GetPixels32();var actualPixels=actual.GetPixels32();var legacyPixels=legacy.GetPixels32();
                var expected=new Color32[Width*Height];
                var metrics=new Metrics{sample=backgroundKind+(ink?"-ink":"-black")+(clipping??""),shader=material.shader.name,colorSpace=QualitySettings.activeColorSpace.ToString()};
                long errorSum=0,legacySum=0;int measured=0;
                var tint=(Color32)image.color;
                for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
                {
                    int index=y*Width+x;
                    bool inside=x>=22&&x<42&&y>=7&&y<120;
                    if(clipping!=null)inside&=x>=26&&x<38&&y>=29&&y<99;
                    var pixel=inside?sourcePixels[(y-7)*20+x-22]:new Color32(0,0,0,0);
                    float alpha=pixel.a/255f*tint.a/255f;
                    if(maskPixels!=null)alpha*=1-Mathf.GammaToLinearSpace(maskPixels[index].r/255f);
                    // Independent original client reference: gamma bytes are
                    // multiplied and alpha-blended directly, before sRGB display.
                    expected[index]=new Color32(Blend(pixel.r,tint.r,backgroundColor.r,alpha),
                        Blend(pixel.g,tint.g,backgroundColor.g,alpha),Blend(pixel.b,tint.b,backgroundColor.b,alpha),255);
                    int difference=Difference(expected[index],actualPixels[index]);
                    int old=Difference(expected[index],legacyPixels[index]);
                    metrics.maxError=Math.Max(metrics.maxError,difference);metrics.legacyMaxError=Math.Max(metrics.legacyMaxError,old);
                    if(inside){errorSum+=Sum(expected[index],actualPixels[index]);legacySum+=Sum(expected[index],legacyPixels[index]);measured+=3;}
                    if(clipping!=null&&!inside)Assert.That(difference,Is.LessThanOrEqualTo(1),"Mask cannot shade outside its source rectangle.");
                }
                metrics.meanError=errorSum/(float)Math.Max(1,measured);metrics.legacyMeanError=legacySum/(float)Math.Max(1,measured);
                int opaque=Width/2+119*Width;
                metrics.opaqueSourceExpected=Rgba(expected[opaque]);metrics.opaqueSourceActual=Rgba(actualPixels[opaque]);
                reference=new Texture2D(Width,Height,TextureFormat.RGBA32,false);reference.SetPixels32(expected);reference.Apply();
                string directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/hero-ui-followup/SourceOverlay"));Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory,metrics.sample+"-actual.png"),actual.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(directory,metrics.sample+"-legacy.png"),legacy.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(directory,metrics.sample+"-gamma-reference.png"),reference.EncodeToPNG());
                if(maskGuide)File.WriteAllBytes(Path.Combine(directory,metrics.sample+"-ugui-mask-coverage.png"),maskGuide.EncodeToPNG());
                File.WriteAllText(Path.Combine(directory,metrics.sample+"-metrics.json"),JsonUtility.ToJson(metrics,true));
                if(ink)
                    Assert.That(metrics.meanError,Is.LessThan(metrics.legacyMeanError*.5f),"Dark source ink must materially improve toward the gamma reference, not become a brighter blue plate.");
                else if(backgroundKind=="white")
                    Assert.That(metrics.maxError,Is.LessThanOrEqualTo(2),"Native alpha204 black over white is gamma51, not linear-composited124.");
                else
                {
                    Assert.That(metrics.meanError,Is.LessThanOrEqualTo(5));
                    Assert.That(metrics.maxError,Is.LessThanOrEqualTo(8),"A fixed blend has a documented dark-blue sRGB toe error; do not call it exact equivalence.");
                }
                Assert.That(material.shader.name,Is.EqualTo("AstralOath/UI/SourceOverlay"));
            }
            finally
            {
                RenderTexture.active=prior;
                foreach(var item in new Object[]{root,cameraObject,sourceSprite,backgroundSprite,source,background,actual,legacy,reference,fallback,target,maskTexture,maskGuide,maskSprite})
                    if(item)Object.DestroyImmediate(item);
            }
        }

        static byte Blend(byte texture,byte tint,byte backdrop,float alpha) => (byte)Mathf.RoundToInt(texture/255f*tint*alpha+backdrop*(1-alpha));
        static int[] Rgba(Color32 c)=>new[]{(int)c.r,c.g,c.b,c.a};
        static int Difference(Color32 a,Color32 b)=>Math.Max(Math.Abs(a.r-b.r),Math.Max(Math.Abs(a.g-b.g),Math.Abs(a.b-b.b)));
        static int Sum(Color32 a,Color32 b)=>Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);
        static RectTransform Child(Transform parent,string name,Vector2 size)
        {
            var go=new GameObject(name,typeof(RectTransform));go.layer=31;go.transform.SetParent(parent,false);
            var rect=(RectTransform)go.transform;rect.sizeDelta=size;return rect;
        }
        static Texture2D Capture(Camera camera,RenderTexture target)
        {
            camera.Render();RenderTexture.active=target;
            var texture=new Texture2D(Width,Height,TextureFormat.RGBA32,false);
            texture.ReadPixels(new Rect(0,0,Width,Height),0,0);texture.Apply();return texture;
        }
    }
}
#endif
