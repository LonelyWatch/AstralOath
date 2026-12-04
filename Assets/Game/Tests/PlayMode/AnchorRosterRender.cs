#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorRosterRender
    {
        const string CardPath="Assets/Game/Common/Res/Prefab/HeroRosterCard.prefab";
        [Serializable] sealed class Node
        {
            public string path;public Vector2[] corners;
        }
        [Serializable] sealed class Frame
        {
            public int width,height;public Rect crop;public string image;public float meanPixelDifference;
            public List<Node> nodes=new List<Node>();public float[] depthAlpha;public Vector3[] cardScale;
        }
        [Serializable] sealed class Receipt
        {
            public string phase,prefabGuid;
            public string method="Actual shared card, FocusedRosterScroll layout/focus and depth presentation rendered in a four-aspect isolated fixture. Expanded grid layout is a separate pending review.";
            public List<Frame> frames=new List<Frame>();
        }

        [UnityTest]
        public IEnumerator SelectedAndTwoPrecedingCardsRetainTheirRecordedBoundsAndPixelsAtFourRatios()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(CardPath);
            var source=prefab.GetComponent<BindingMap>().Require<Image>("role").rectTransform;
            bool converted=source.anchorMin==Vector2.one*.5f&&source.anchorMax==Vector2.one*.5f;
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ROSTER_ANCHOR_QA");
            if(string.IsNullOrWhiteSpace(folder))folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/anchor-review/RosterRender"));
            var baseline=Path.Combine(folder,"Before","Rects.json");Receipt before=null;
            if(converted){Assert.That(File.Exists(baseline),Is.True,"Keep the genuine original-card Before capture.");before=JsonUtility.FromJson<Receipt>(File.ReadAllText(baseline));}
            string output=Path.Combine(folder,converted?"After":"Before");Directory.CreateDirectory(output);
            var receipt=new Receipt{phase=converted?"AfterCanonical":"BeforeFractional",prefabGuid=AssetDatabase.AssetPathToGUID(CardPath)};
            bool runtimeCanonical=true;
            try
            {
                foreach(var resolution in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
                {
                    GameObject canvasObject=null,cameraObject=null;RenderTexture target=null;var owner=new BindingScope(CancellationToken.None);
                    try
                    {
                        target=RenderTexture.GetTemporary(resolution.x,resolution.y,24,RenderTextureFormat.ARGB32);
                        cameraObject=new GameObject("RosterCamera",typeof(Camera));var camera=cameraObject.GetComponent<Camera>();
                        camera.targetTexture=target;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(10,18,32,255);
                        camera.cullingMask=1<<31;camera.nearClipPlane=.1f;camera.farClipPlane=10;
                        canvasObject=new GameObject("RosterCanvas",typeof(RectTransform),typeof(Canvas));var canvas=canvasObject.GetComponent<Canvas>();
                        canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                        canvas.scaleFactor=Mathf.Sqrt(resolution.x/1920f*resolution.y/1080f);
                        var frameRect=Rect(canvasObject.transform,"RosterFrame",new Vector2(500,650));
                        var scroll=frameRect.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Unrestricted;
                        var viewport=Rect(frameRect,"Viewport",Vector2.zero);Fill(viewport);viewport.gameObject.AddComponent<RectMask2D>();scroll.viewport=viewport;
                        var content=Rect(viewport,"Content",Vector2.zero);content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);scroll.content=content;
                        Canvas.ForceUpdateCanvases();var focused=FocusedRosterScroll.Bind(scroll,owner,null,null);
                        float step=focused.LayoutCards(8,720);focused.Focus(2);var cards=new List<BindingMap>();
                        for(int i=0;i<3;i++)
                        {
                            var instance=Object.Instantiate(prefab,content,false);instance.name="Card"+i;
                            var map=instance.GetComponent<BindingMap>();cards.Add(map);
                            var card=new HeroRosterCard(map);
                            card.DisplayPower("拉斯",AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Draft/Heroes/C1001L.png"),
                                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Draft/Filters/IconMenuWarrior.png"),
                                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Tower/GameHudBarFire.png"),6,1234567);
                            card.Mark(i==2,i==2);FocusedRosterPresentation.Place(focused,(RectTransform)instance.transform,i,step);
                        }
                        FocusedRosterScroll.RaiseNearest(3,2,index=>cards[index].transform.SetAsLastSibling());focused.enabled=false;scroll.enabled=false;
                        foreach(var child in canvasObject.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                        Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                        var row=new Frame{width=resolution.x,height=resolution.y,image=Path.Combine(output,resolution.x+"x"+resolution.y+"Roster.png"),
                            depthAlpha=cards.Select(map=>map.Require<Image>("focusShade").color.a).ToArray(),cardScale=cards.Select(map=>map.transform.localScale).ToArray()};
                        Assert.That(row.depthAlpha,Is.EqualTo(new[]{.78f,.10f,0f}).Within(.001f));
                        foreach(var map in cards)
                        {
                            foreach(string key in new[]{"portrait","element","star0","star5","pickedIcon"})
                            {var rect=map.Require<Image>(key).rectTransform;runtimeCanonical&=rect.anchorMin==Vector2.one*.5f&&rect.anchorMax==Vector2.one*.5f;}
                            foreach(var graphic in map.GetComponentsInChildren<Graphic>(true).Where(value=>value.enabled&&value.gameObject.activeInHierarchy))
                                row.nodes.Add(new Node{path=RelativePath(graphic.transform,content),corners=Corners(graphic.rectTransform,camera)});
                        }
                        Frame prior=converted?before.frames.Find(value=>value.width==resolution.x&&value.height==resolution.y):null;
                        if(converted)Assert.That(prior,Is.Not.Null);
                        row.crop=prior!=null?prior.crop:Crop(Corners(viewport,camera),resolution);receipt.frames.Add(row);
                        var pixels=Capture(camera,target,row.crop);
                        try
                        {
                            File.WriteAllBytes(row.image,pixels.EncodeToPNG());
                            if(converted)
                            {
                                Assert.That(row.nodes.Count,Is.EqualTo(prior.nodes.Count));
                                foreach(var node in row.nodes)
                                {
                                    var old=prior.nodes.Find(value=>value.path==node.path);Assert.That(old,Is.Not.Null,node.path);
                                    for(int k=0;k<4;k++)Assert.That(Vector2.Distance(node.corners[k],old.corners[k]),Is.LessThanOrEqualTo(.5f),node.path);
                                }
                                var oldPixels=new Texture2D(2,2,TextureFormat.RGB24,false);
                                try
                                {
                                    Assert.That(oldPixels.LoadImage(File.ReadAllBytes(prior.image)),Is.True);
                                    Assert.That(oldPixels.width,Is.EqualTo(pixels.width));Assert.That(oldPixels.height,Is.EqualTo(pixels.height));
                                    var a=oldPixels.GetPixels32();var b=pixels.GetPixels32();double delta=0;
                                    for(int k=0;k<a.Length;k++)delta+=Math.Abs(a[k].r-b[k].r)+Math.Abs(a[k].g-b[k].g)+Math.Abs(a[k].b-b[k].b);
                                    row.meanPixelDifference=(float)(delta/(a.Length*3));Assert.That(row.meanPixelDifference,Is.LessThanOrEqualTo(1.5f));
                                }
                                finally{Object.DestroyImmediate(oldPixels);}
                            }
                        }
                        finally{Object.DestroyImmediate(pixels);}
                    }
                    finally
                    {
                        owner.Dispose();if(canvasObject)Object.DestroyImmediate(canvasObject);
                        if(cameraObject){cameraObject.GetComponent<Camera>().targetTexture=null;Object.DestroyImmediate(cameraObject);}
                        if(target)RenderTexture.ReleaseTemporary(target);
                    }
                }
            }
            finally{File.WriteAllText(Path.Combine(output,"Rects.json"),JsonUtility.ToJson(receipt,true));}
            Assert.That(converted&&runtimeCanonical,Is.True,"Real old-card captures are saved; generator/runtime still encode fixed card controls in anchor spans.");
        }

        static RectTransform Rect(Transform parent,string name,Vector2 size)
        {
            var rect=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;rect.SetParent(parent,false);
            rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;rect.sizeDelta=size;return rect;
        }
        static void Fill(RectTransform rect){rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;}
        static string RelativePath(Transform node,Transform parent){return node.parent==parent?node.name:RelativePath(node.parent,parent)+"/"+node.name;}
        static Vector2[] Corners(RectTransform rect,Camera camera){var points=new Vector3[4];rect.GetWorldCorners(points);return points.Select(point=>RectTransformUtility.WorldToScreenPoint(camera,point)).ToArray();}
        static Rect Crop(Vector2[] corners,Vector2Int resolution)
        {
            int x=Mathf.Clamp(Mathf.FloorToInt(corners.Min(p=>p.x))-4,0,resolution.x-1),y=Mathf.Clamp(Mathf.FloorToInt(corners.Min(p=>p.y))-4,0,resolution.y-1);
            return new Rect(x,y,Mathf.Clamp(Mathf.CeilToInt(corners.Max(p=>p.x))+4,x+1,resolution.x)-x,Mathf.Clamp(Mathf.CeilToInt(corners.Max(p=>p.y))+4,y+1,resolution.y)-y);
        }
        static Texture2D Capture(Camera camera,RenderTexture target,Rect crop)
        {
            var previous=RenderTexture.active;var pixels=new Texture2D((int)crop.width,(int)crop.height,TextureFormat.RGB24,false);
            try{camera.Render();RenderTexture.active=target;pixels.ReadPixels(crop,0,0);pixels.Apply();return pixels;}
            finally{RenderTexture.active=previous;}
        }
    }
}
#endif
