#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorTokenRender
    {
        const string PrefabPath="Assets/Game/Common/Res/Prefab/TopBarToken.prefab";
        [Serializable] sealed class Frame
        {
            public int width,height;
            public Vector2 iconSize;
            public Vector2[] corners;
            public Rect crop;
            public string image;
            public Vector2 expectedCenter,inkCenter;
        }
        [Serializable] sealed class Receipt
        {
            public string phase,prefabGuid;
            public string method="Actual shared prefab rendered in an isolated UI fixture. Logical Canvas scale models 1920x1080 match=0.5; this is not a Player page capture.";
            public List<Frame> frames=new List<Frame>();
        }

        [UnityTest]
        public IEnumerator PlusMatchesSourceOffsetAndVisibleStrokesAtFourAspectRatios()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ANCHOR_QA");
            if(string.IsNullOrWhiteSpace(folder))folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/anchor-review/Render"));
            var receipt=new Receipt{phase="SourceLayout",prefabGuid=AssetDatabase.AssetPathToGUID(PrefabPath)};
            string output=Path.Combine(folder,"After");Directory.CreateDirectory(output);
            try
            {
                foreach(var resolution in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
                {
                    GameObject canvasObject=null,cameraObject=null;RenderTexture target=null;
                    try
                    {
                        target=RenderTexture.GetTemporary(resolution.x,resolution.y,24,RenderTextureFormat.ARGB32);
                        cameraObject=new GameObject("AnchorCamera",typeof(Camera));var camera=cameraObject.GetComponent<Camera>();
                        camera.targetTexture=target;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
                        camera.cullingMask=1<<31;camera.nearClipPlane=.1f;camera.farClipPlane=10;
                        canvasObject=new GameObject("AnchorCanvas",typeof(RectTransform),typeof(Canvas));canvasObject.layer=31;
                        var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                        // CanvasScaler reads the Editor GameView's Screen size rather than this render target.
                        // Apply the same documented match=0.5 scale explicitly for this controlled viewport.
                        canvas.scaleFactor=Mathf.Sqrt((resolution.x/1920f)*(resolution.y/1080f));
                        var slot=(RectTransform)new GameObject("HeaderSlot",typeof(RectTransform)).transform;
                        slot.SetParent(canvasObject.transform,false);slot.anchorMin=slot.anchorMax=slot.pivot=Vector2.one;
                        slot.sizeDelta=new Vector2(500,80);slot.anchoredPosition=new Vector2(-40,-40);
                        var instance=Object.Instantiate(prefab,slot,false);var instanceRect=(RectTransform)instance.transform;
                        instanceRect.anchorMin=Vector2.zero;instanceRect.anchorMax=Vector2.one;instanceRect.offsetMin=instanceRect.offsetMax=Vector2.zero;
                        foreach(var child in canvasObject.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                        var map=instance.GetComponent<BindingMap>();map.Require<GameText>("value").text="";
                        LayoutRebuilder.ForceRebuildLayoutImmediate(instanceRect);Canvas.ForceUpdateCanvases();yield return null;
                        LayoutRebuilder.ForceRebuildLayoutImmediate(instanceRect);Canvas.ForceUpdateCanvases();
                        // Keep the laid-out icon box but exclude its white placeholder from the stroke measurement.
                        var iconImage=map.Require<Image>("icon");
                        iconImage.color=Color.clear;
                        var icon=iconImage.rectTransform;
                        Assert.That(icon.rect.width,Is.EqualTo(60.48f).Within(.01f),"Use the laid-out icon rectangle, not a detached prefab parent's zero size.");
                        Assert.That(icon.rect.height,Is.EqualTo(60.48f).Within(.01f));
                        var plus=map.Require<GameObject>("plus").GetComponent<RectTransform>();
                        var world=new Vector3[4];plus.GetWorldCorners(world);var corners=new Vector2[4];
                        for(int i=0;i<4;i++)corners[i]=RectTransformUtility.WorldToScreenPoint(camera,world[i]);
                        var iconCenter=RectTransformUtility.WorldToScreenPoint(camera,icon.TransformPoint(icon.rect.center));
                        var expected=iconCenter+new Vector2(15f,19.5f)*canvas.scaleFactor;
                        var crop=Crop(corners,resolution);
                        var frame=new Frame{expectedCenter=expected,width=resolution.x,height=resolution.y,iconSize=icon.rect.size,corners=corners,crop=crop,
                            image=Path.Combine(output,resolution.x+"x"+resolution.y+"Plus.png")};
                        receipt.frames.Add(frame);
                        var pixels=Capture(camera,target,crop);
                        try
                        {
                            File.WriteAllBytes(frame.image,pixels.EncodeToPNG());
                            frame.inkCenter=crop.position+StrokeCenter(pixels,canvas.scaleFactor);
                            Assert.That(Vector2.Distance(frame.inkCenter,expected),Is.LessThanOrEqualTo(1f),resolution.ToString());
                            for(int i=0;i<4;i++)
                            {
                                var corner=expected+new Vector2(i<2?-21:21,i==0||i==3?-21:21)*canvas.scaleFactor;
                                Assert.That(Vector2.Distance(corners[i],corner),Is.LessThanOrEqualTo(.5f),resolution.ToString());
                            }
                        }
                        finally{Object.DestroyImmediate(pixels);}
                    }
                    finally
                    {
                        if(canvasObject)Object.DestroyImmediate(canvasObject);
                        if(cameraObject){cameraObject.GetComponent<Camera>().targetTexture=null;Object.DestroyImmediate(cameraObject);}
                        if(target)RenderTexture.ReleaseTemporary(target);
                    }
                }
            }
            finally{File.WriteAllText(Path.Combine(output,"Rects.json"),JsonUtility.ToJson(receipt,true));}
        }

        static Vector2 StrokeCenter(Texture2D pixels,float scale)
        {
            int left=pixels.width,right=-1,bottom=pixels.height,top=-1;
            var colors=pixels.GetPixels32();
            for(int i=0;i<colors.Length;i++)
            {
                if(colors[i].g<160)continue;
                int x=i%pixels.width,y=i/pixels.width;
                left=Math.Min(left,x);right=Math.Max(right,x);
                bottom=Math.Min(bottom,y);top=Math.Max(top,y);
            }
            // The 28 px sprite has a centered 12 px white cross.
            Assert.That(right-left+1,Is.EqualTo(18f*scale).Within(2f));
            Assert.That(top-bottom+1,Is.EqualTo(18f*scale).Within(2f));
            return new Vector2(left+right+1,bottom+top+1)*.5f;
        }

        static Rect Crop(Vector2[] corners,Vector2Int resolution)
        {
            float left=corners[0].x,right=left,bottom=corners[0].y,top=bottom;
            foreach(var point in corners){left=Mathf.Min(left,point.x);right=Mathf.Max(right,point.x);bottom=Mathf.Min(bottom,point.y);top=Mathf.Max(top,point.y);}
            int x=Mathf.Clamp(Mathf.FloorToInt(left)-4,0,resolution.x-1),y=Mathf.Clamp(Mathf.FloorToInt(bottom)-4,0,resolution.y-1);
            int maxX=Mathf.Clamp(Mathf.CeilToInt(right)+4,x+1,resolution.x),maxY=Mathf.Clamp(Mathf.CeilToInt(top)+4,y+1,resolution.y);
            return new Rect(x,y,maxX-x,maxY-y);
        }

        static Texture2D Capture(Camera camera,RenderTexture target,Rect crop)
        {
            var prior=RenderTexture.active;var pixels=new Texture2D((int)crop.width,(int)crop.height,TextureFormat.RGB24,false);
            try{camera.Render();RenderTexture.active=target;pixels.ReadPixels(crop,0,0);pixels.Apply();return pixels;}
            finally{RenderTexture.active=prior;}
        }
    }
}
#endif
