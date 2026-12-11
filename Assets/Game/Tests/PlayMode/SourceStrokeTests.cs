#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SourceStrokeTests
    {
        const int Width=768,Height=180;
        [UnityTest] public IEnumerator FooterOutlinePreservesTheActualWhiteFace()=>Render(false);
        [UnityTest] public IEnumerator MvpOutlineExpandsOnlyByItsOriginalOnePixelStroke()=>Render(true);

        IEnumerator Render(bool mvp)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)Assert.Ignore("Requires actual GPU pixels.");
            var prefab=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReward.prefab");
            var map=prefab.GetComponent<BindingMap>();
            var source=mvp?map.Require<GameText>("mvpName"):map.Require<BindingMap>("hero0").Require<GameText>("name");
            var root=new GameObject("SourceStrokeProbe",typeof(RectTransform),typeof(Canvas));
            var cameraObject=new GameObject("StrokeProbeCamera",typeof(Camera));
            var target=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=1};
            var baselineMaterial=new Material(source.fontSharedMaterial);Texture2D actual=null,baseline=null;
            var prior=RenderTexture.active;
            try
            {
                root.layer=31;((RectTransform)root.transform).sizeDelta=new Vector2(Width,Height);
                var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
                canvas.additionalShaderChannels|=AdditionalCanvasShaderChannels.TexCoord1;
                var text=Object.Instantiate(source,root.transform,false);text.gameObject.SetActive(true);text.gameObject.layer=31;
                var rect=text.rectTransform;rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                rect.anchoredPosition=Vector2.zero;rect.sizeDelta=new Vector2(Width-20,Height-20);rect.localScale=Vector3.one;
                text.text=mvp?"执行官维德瑞":"拉斯";text.alignment=TextAlignmentOptions.Center;text.enableWordWrapping=false;
                var camera=cameraObject.GetComponent<Camera>();camera.enabled=false;camera.orthographic=true;
                camera.orthographicSize=Height*.5f;camera.aspect=Width/(float)Height;camera.transform.position=new Vector3(0,0,-10);
                camera.nearClipPlane=.1f;camera.farClipPlane=20;camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=Color.black;camera.cullingMask=1<<31;camera.targetTexture=target;
                yield return null;Canvas.ForceUpdateCanvases();text.ForceMeshUpdate();actual=Capture(camera,target);
                baselineMaterial.SetFloat("_OutlineWidth",0);baselineMaterial.SetFloat("_FaceDilate",0);baselineMaterial.DisableKeyword("OUTLINE_ON");
                text.fontSharedMaterial=baselineMaterial;text.UpdateMeshPadding();text.SetAllDirty();text.ForceMeshUpdate();
                yield return null;Canvas.ForceUpdateCanvases();baseline=Capture(camera,target);
                var a=actual.GetPixels32();var b=baseline.GetPixels32();int face=0,retained=0;
                var outsideDistances=new List<int>();
                for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
                {
                    int i=y*Width+x;
                    if(Bright(b[i])){face++;if(Bright(a[i]))retained++;}
                    if(!mvp||!Bright(a[i])||Bright(b[i]))continue;
                    int nearest=100;
                    for(int dy=-6;dy<=6;dy++)for(int dx=-6;dx<=6;dx++)
                    {
                        int nx=x+dx,ny=y+dy;if(nx<0||nx>=Width||ny<0||ny>=Height)continue;
                        if(Bright(b[ny*Width+nx]))nearest=Math.Min(nearest,dx*dx+dy*dy);
                    }
                    outsideDistances.Add(nearest);
                }
                string directory=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/StrokeProbe"));Directory.CreateDirectory(directory);
                string name=mvp?"Mvp":"Footer";
                File.WriteAllBytes(Path.Combine(directory,name+"Actual.png"),actual.EncodeToPNG());
                File.WriteAllBytes(Path.Combine(directory,name+"BaseFace.png"),baseline.EncodeToPNG());
                Assert.That(face,Is.GreaterThan(50),"The actual original font must render a nonempty white face.");
                if(mvp)
                {
                    outsideDistances.Sort();Assert.That(outsideDistances.Count,Is.GreaterThan(20),"The original nonzero white stroke must remain present.");
                    int percentile=outsideDistances[Math.Min(outsideDistances.Count-1,(int)(outsideDistances.Count*.95f))];
                    File.WriteAllText(Path.Combine(directory,name+"Metrics.json"),"{\"outer95Squared\":"+percentile+",\"newInkPixels\":"+outsideDistances.Count+"}");
                    // Source1px*nodeScale1.04*design1.5=1.56 raster pixels.
                    // sqrt8 allows diagonal/AA rounding; the old doubled expansion reaches3+.
                    Assert.That(percentile,Is.LessThanOrEqualTo(8),"White MVP stroke must not expand several pixels beyond the same unoutlined font face.");
                }
                else
                {
                    File.WriteAllText(Path.Combine(directory,name+"Metrics.json"),"{\"baseWhitePixels\":"+face+",\"retainedWhitePixels\":"+retained+"}");
                    Assert.That(retained/(float)face,Is.GreaterThanOrEqualTo(.98f),"An outside Cocos stroke must retain the original white face rather than replace it with black.");
                }
            }
            finally
            {
                RenderTexture.active=prior;
                foreach(var value in new Object[]{root,cameraObject,actual,baseline,baselineMaterial,target})if(value)Object.DestroyImmediate(value);
            }
        }
        static bool Bright(Color32 c)=>c.r>=220&&c.g>=220&&c.b>=220;
        static Texture2D Capture(Camera camera,RenderTexture target)
        {
            camera.Render();RenderTexture.active=target;
            var image=new Texture2D(Width,Height,TextureFormat.RGBA32,false);image.ReadPixels(new Rect(0,0,Width,Height),0,0);image.Apply();return image;
        }
    }
}
#endif
